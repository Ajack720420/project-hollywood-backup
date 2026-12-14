using System;
using System.Collections.Generic;
using UnityEngine;

namespace SlopCreator.Characters
{
    /// <summary>
    /// Real per-strand XPBD (Extended Position Based Dynamics) hair physics simulator.
    /// Simulates every extracted guide strand independently (typically 80-220 guides x 10 nodes = 800-2,200 particles)
    /// in tight, zero-GC flat arrays with:
    /// <list type="bullet">
    /// <item>Exact root pinning to the live posed <c>Head</c> bone;</item>
    /// <item>Equilibrium-balanced gravity, true bone-motion inertia, aerodynamic drag, and per-strand organic flutter;</item>
    /// <item>Root-to-tip Cosserat bending / shape compliance so styles preserve their silhouette at rest while flowing freely in motion;</item>
    /// <item>Inextensible XPBD distance constraints (zero rubber stretching);</item>
    /// <item>Live skeleton-bound 3D collision capsules (Skull, Face, Neck/Collar/Ruff, UpperChest ellipsoid, Spine/Torso, Left/Right Shoulders &amp; UpperArms);</item>
    /// <item>Guide-to-guide volume repulsion and twist-free Bishop parallel-transport frames uploaded directly to GPU.</item>
    /// </list>
    /// Runs deterministically in PlayMode, EditMode, and offline <c>MotionPreview</c>.
    /// </summary>
    public sealed class HairStrandSim
    {
        const int N = HairStrandSystem.NodesPerGuide;
        /// <summary>Substeps per step as built.</summary>
        public const int DefaultSubsteps = 3;
        int _substeps = DefaultSubsteps;
        /// <summary>Substeps of the next steps (1..3; far away the distance levels take fewer, <see cref="HairStrandLod.Level.substeps"/>).</summary>
        public int Substeps { get => _substeps; set => _substeps = Mathf.Clamp(value, 1, DefaultSubsteps); }
        const float MaxFrameDt = 1f / 20f;
        /// <summary>A head that moves farther than this in one frame is a cut or a teleport: the hair snaps to the pose.</summary>
        public const float TeleportDist = 0.45f;

        // Flat particle arrays (length = _guideCount * N)
        int _guideCount;
        Vector3[] _pos;
        Vector3[] _prevPos;
        Vector3[] _vel;
        Vector3[] _restLocal;
        float[] _restLen;
        float[] _radii;
        float[] _thicknesses;
        float[] _stiffness;
        float[] _invMass;

        // Per-guide metadata (length = _guideCount)
        Vector3[] _rootNormalLocal;
        HairStrandKind[] _guideKind;
        float[] _guideDrag;
        float[] _guidePhase;
        bool[] _guideFront;
        float[] _guideBaseRestLen;
        Vector3[] _diagOffsets;

        // GPU frame upload array (length = _guideCount * N)
        GuideNodeGpu[] _gpuNodes;

        // This frame's rest targets and stiffness pulls (length = _guideCount * N; the same in every substep) and the root normals in
        // world space (length = _guideCount; Transform calls stay on the main thread)
        Vector3[] _restWS;
        float[] _stiffPow;
        Vector3[] _rootNormalWS;

        // The frame's inputs for the guide workers (SimulateGuides): stored values, never a local's (see Step)
        float _stepDt;
        Matrix4x4 _stepHeadToWorld;
        Vector3 _stepHeadVel, _stepTiltGravity;
        int _stepPushes;
        readonly Action<int> _simulateGuides, _buildFrames, _carryGuides;

        // The head the nodes were last worked out for (Step, ResetToPose, Initialize) and the rigid move StepCarried puts them through
        Matrix4x4 _steppedHeadToWorld = Matrix4x4.identity;
        Matrix4x4 _carry;

        /// <summary>Guides per work item on the thread pool.</summary>
        const int GuidesPerChunk = 16;
        /// <summary>The switch: false = every guide on the calling thread, one after the other (the same results either way).</summary>
        public static bool Threaded = true;

        public HairStrandSim()
        {
            _simulateGuides = SimulateGuides;
            _buildFrames = BuildGpuFrames;
            _carryGuides = CarryGuides;
            _followGuides = FollowGuides;
        }

        // Fewer guides far away (HairStrandLod.Level.guideStride, 2026-12-06, work/strand_sim): every stride-th guide of each kind and
        // side is simulated (a leader); every other guide (a follower) takes its nearest leader's swing, an offset from the rest shape
        // in head space, eased in over a few frames, then one length pass and a collision pass of its own. 1 = every guide (as built).
        int _guideStride = 1;
        bool _following;                 // this step simulates leaders only (stride > 1); read by the workers
        bool _anyFollowed;
        int[] _leaderOf;                 // the current stride's map: g -> its leader (a leader -> itself)
        readonly Dictionary<int, int[]> _leaderMaps = new Dictionary<int, int[]>();
        Vector3[] _followOff;            // a follower's offset from its rest shape, head space (length = _guideCount * N)
        bool[] _followedLast;            // the guide followed in the last step (its _followOff holds)
        Matrix4x4 _stepWorldToHead;
        readonly Action<int> _followGuides;
        /// <summary>The largest <see cref="GuideStride"/>.</summary>
        public const int MaxGuideStride = 8;
        /// <summary>Every GuideStride-th guide of each kind and side is simulated, the rest follow their nearest simulated one (1 = every
        /// guide, as built; the far levels take 2 / 4, <see cref="HairStrandLod.GuideStrideAt"/>).</summary>
        public int GuideStride { get => _guideStride; set => _guideStride = Mathf.Clamp(value, 1, MaxGuideStride); }
        /// <summary>Guides simulated in the last step (all of them at stride 1).</summary>
        public int LastSimulatedGuides { get; private set; }
        /// <summary>The switch for the followers' own collision pass (look-dev, cost probes).</summary>
        public static bool FollowerCollisions = true;
        /// <summary>With fewer guides (far levels) the GPU frames turn each node's normal by Rodrigues' formula instead of an
        /// angle-axis quaternion (the same rotation to the rounding, cheaper); false = the quaternion everywhere (probes).</summary>
        public static bool FastFarFrames = true;

        /// <summary>The head's local-to-world matrix the nodes were last worked out for (the last step, reset or start). Between the
        /// steps of a slow physics rate the renderer draws the nodes moved from this head to the head now (<c>_GuideCarry</c>).</summary>
        public Matrix4x4 SteppedHeadToWorld => _steppedHeadToWorld;

        // Bound skeleton transforms & head anatomical frame
        GameObject _character;
        HairStrandExtractor.HeadFrame _headFrame;
        Transform _head, _neck, _upperChest, _chest, _spine;
        Transform _lUpperArm, _lLowerArm, _rUpperArm, _rLowerArm;
        CharacterBlendshapes _shapes;
        Vector3 _prevHeadPos;
        bool _hasPrevHead;
        float _simTime;

        // Live 3D body colliders rebuilt from Animator bones each step
        struct CapsuleCol { public Vector3 a, b; public float r; }
        struct SphereCol { public Vector3 c; public float r; }
        SphereCol _skullSphere;
        SphereCol _faceSphere;
        CapsuleCol _neckCap;
        CapsuleCol _upperChestCap;
        CapsuleCol _midTorsoCap;
        SphereCol _lShoulderSphere, _rShoulderSphere;
        CapsuleCol _lArmCap, _rArmCap;
        Vector3 _chestCenter, _chestRight, _chestUp, _chestFwd;
        float _chestRx, _chestRz, _chestHalfH;
        bool _hasChestEllipsoid;

        // Diagnostics for PlayMode tests & telemetry
        public int GuideCount => _guideCount;
        public int SimulatedNodeCount => _guideCount * N;
        public GuideNodeGpu[] GpuNodes => _gpuNodes;
        public float LastMaxTipOffset { get; private set; }
        public float LastTipDispersion { get; private set; }
        public int LastColliderPushCount { get; private set; }

        /// <summary>Opt-in timing (probes, look-dev): every <see cref="Step"/> appends (part, ms) of its parts; null = off.</summary>
        public static List<(string part, double ms)> Timings;

        internal static void Mark(string part, ref long t)
        {
            if (Timings == null) return;
            long now = System.Diagnostics.Stopwatch.GetTimestamp();
            Timings.Add((part, (now - t) * 1000.0 / System.Diagnostics.Stopwatch.Frequency));
            t = now;
        }

        /// <summary>Initialize simulation buffers from an extracted groom.</summary>
        public void Initialize(GameObject character, HairStrandExtractor.HeadFrame headFrame, IReadOnlyList<ExtractedGuide> guides)
        {
            _character = character;
            _headFrame = headFrame;
            _head = headFrame.headBone;
            _shapes = character != null ? character.GetComponent<CharacterBlendshapes>() : null;
            BindSkeleton(character);

            _guideCount = guides != null ? guides.Count : 0;
            int total = _guideCount * N;
            if (total == 0)
            {
                _gpuNodes = Array.Empty<GuideNodeGpu>();
                return;
            }

            if (_pos == null || _pos.Length != total || _gpuNodes == null || _gpuNodes.Length != total)
            {
                _pos = new Vector3[total];
                _prevPos = new Vector3[total];
                _vel = new Vector3[total];
                _restLocal = new Vector3[total];
                _restLen = new float[total];
                _radii = new float[total];
                _thicknesses = new float[total];
                _stiffness = new float[total];
                _invMass = new float[total];
                _gpuNodes = new GuideNodeGpu[total];
            }
            if (_restWS == null || _restWS.Length != total)
            {
                _restWS = new Vector3[total];
                _stiffPow = new float[total];
                _followOff = new Vector3[total];
            }
            if (_followedLast == null || _followedLast.Length != _guideCount) _followedLast = new bool[_guideCount];
            else Array.Clear(_followedLast, 0, _guideCount);
            _anyFollowed = false;
            _leaderMaps.Clear();
            _leaderOf = null;

            if (_rootNormalLocal == null || _rootNormalLocal.Length != _guideCount)
            {
                _rootNormalLocal = new Vector3[_guideCount];
                _guideKind = new HairStrandKind[_guideCount];
                _guideDrag = new float[_guideCount];
                _guidePhase = new float[_guideCount];
                _guideFront = new bool[_guideCount];
                _guideBaseRestLen = new float[_guideCount];
                _diagOffsets = new Vector3[_guideCount];
            }
            if (_rootNormalWS == null || _rootNormalWS.Length != _guideCount) _rootNormalWS = new Vector3[_guideCount];

            for (int g = 0; g < _guideCount; g++)
            {
                var src = guides[g];
                int baseIdx = g * N;
                _rootNormalLocal[g] = src.rootNormalLocal.sqrMagnitude > 1e-5f ? src.rootNormalLocal.normalized : Vector3.right;
                _guideKind[g] = src.kind;
                _guideDrag[g] = src.dragScale;
                _guidePhase[g] = src.phaseSeed * Mathf.PI * 2f;
                _guideFront[g] = src.isFrontSide;

                bool isAfro = src.kind == HairStrandKind.AfroCoil;
                bool isFly = src.kind == HairStrandKind.Flyaway;
                float totalLen = 0f;
                for (int k = 1; k < N; k++)
                    totalLen += Mathf.Max(0.0008f, (src.restLocal[k] - src.restLocal[k - 1]).magnitude);
                // Short hair (<= 6.5 cm: s-curl, broccoli cut, edgar, flat top, sponge twists, afros) is structurally springy/rigid
                // and must stay locked to the scalp instead of wriggling/flopping like waist-length hair!
                float shortK = 1f - Mathf.InverseLerp(0.065f, 0.16f, totalLen);

                for (int k = 0; k < N; k++)
                {
                    int idx = baseIdx + k;
                    float t = k / (float)(N - 1);
                    _restLocal[idx] = src.restLocal[k];
                    _pos[idx] = src.initWorld[k];
                    _prevPos[idx] = src.initWorld[k];
                    _vel[idx] = Vector3.zero;
                    _radii[idx] = src.radii[k];
                    _thicknesses[idx] = src.thicknesses[k];

                    if (k == 0)
                    {
                        _restLen[idx] = 0f;
                        _invMass[idx] = 0f; // root strictly pinned to Head bone!
                        _stiffness[idx] = 1f;
                    }
                    else
                    {
                        float seg = (_restLocal[idx] - _restLocal[idx - 1]).magnitude;
                        _restLen[idx] = Mathf.Max(0.0008f, seg);
                        _invMass[idx] = Mathf.Lerp(0.35f, 1.0f, t);

                        // Root-to-tip shape stiffness: locked near scalp/crown, supple & fluid at mid-length and tips for long hair,
                        // firm and springy for short cuts & 4C afro coils so they never crawl or flop while standing/walking.
                        float rawStiff;
                        if (isAfro)
                            rawStiff = Mathf.Lerp(0.985f, 0.945f, t);
                        else if (isFly)
                            rawStiff = Mathf.Lerp(Mathf.Lerp(0.42f, 0.025f, Mathf.Pow(t, 0.65f)), Mathf.Lerp(0.96f, 0.85f, t), shortK);
                        else
                        {
                            float frontMult = src.isFrontSide ? 1.35f : 1.0f;
                            float decay = Mathf.Pow(1f - t, 1.85f);
                            float longStiff = Mathf.Clamp((0.035f + 0.56f * decay) * src.stiffnessScale * frontMult, 0.02f, 0.85f);
                            float shortStiff = Mathf.Lerp(0.985f, 0.92f, t);
                            rawStiff = Mathf.Lerp(longStiff, shortStiff, shortK);
                        }
                        _stiffness[idx] = rawStiff;
                    }
                }
                _guideBaseRestLen[g] = totalLen;
            }

            _hasPrevHead = _head != null;
            if (_head != null) _prevHeadPos = _head.position;
            _steppedHeadToWorld = _head != null ? _head.localToWorldMatrix : Matrix4x4.identity;
            _simTime = 0f;
            UpdateColliders();
            BuildGpuFrames();
        }

        void BindSkeleton(GameObject character)
        {
            _neck = _upperChest = _chest = _spine = null;
            _lUpperArm = _lLowerArm = _rUpperArm = _rLowerArm = null;
            if (character == null) return;
            var anim = character.GetComponent<Animator>();
            if (anim == null || anim.avatar == null || !anim.avatar.isHuman) return;
            _neck = anim.GetBoneTransform(HumanBodyBones.Neck);
            _upperChest = anim.GetBoneTransform(HumanBodyBones.UpperChest);
            _chest = anim.GetBoneTransform(HumanBodyBones.Chest);
            _spine = anim.GetBoneTransform(HumanBodyBones.Spine);
            _lUpperArm = anim.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            _lLowerArm = anim.GetBoneTransform(HumanBodyBones.LeftLowerArm);
            _rUpperArm = anim.GetBoneTransform(HumanBodyBones.RightUpperArm);
            _rLowerArm = anim.GetBoneTransform(HumanBodyBones.RightLowerArm);
        }

        /// <summary>Snap all simulated particles cleanly to the current posed Head/body rest state (zero velocity, zero penetration).</summary>
        public void ResetToPose()
        {
            if (_guideCount == 0 || _head == null) return;
            UpdateColliders();
            Matrix4x4 headToWorld = _head.localToWorldMatrix;
            _steppedHeadToWorld = headToWorld;

            for (int g = 0; g < _guideCount; g++)
            {
                int baseIdx = g * N;
                for (int k = 0; k < N; k++)
                {
                    int idx = baseIdx + k;
                    Vector3 w = headToWorld.MultiplyPoint3x4(_restLocal[idx]);
                    _pos[idx] = w;
                    _prevPos[idx] = w;
                    _vel[idx] = Vector3.zero;
                }
            }
            if (_anyFollowed)
            {
                Array.Clear(_followedLast, 0, _guideCount);   // followers start again from their own (rest) pose
                _anyFollowed = false;
            }

            // Light static pose collision projection only for hanging mid/tip nodes if pose bent torso/shoulders into rest hair
            int pushes = 0;
            int startK = Mathf.Max(3, N / 4);
            for (int iter = 0; iter < 2; iter++)
            {
                for (int g = 0; g < _guideCount; g++)
                {
                    if (_guideKind[g] == HairStrandKind.AfroCoil || _guideBaseRestLen[g] < 0.085f) continue;
                    int baseIdx = g * N;
                    for (int k = startK; k < N; k++)
                    {
                        int idx = baseIdx + k;
                        if (ResolveNodeCollisions(ref _pos[idx], _radii[idx] * 0.4f, isStaticSnap: true))
                            pushes++;
                    }
                    EnforceDistanceConstraints(baseIdx);
                }
            }
            for (int i = 0; i < _guideCount * N; i++) _prevPos[i] = _pos[i];

            _prevHeadPos = _head.position;
            _hasPrevHead = true;
            LastMaxTipOffset = 0f;
            LastTipDispersion = 0f;
            LastColliderPushCount = pushes;
            BuildGpuFrames();
        }

        /// <summary>Advance real per-strand XPBD physics by <paramref name="dt"/> seconds and pack fresh GPU guide frames.</summary>
        public void Step(float dt)
        {
            if (_guideCount == 0 || _head == null) return;
            if (dt <= 1e-6f)
            {
                BuildGpuFrames();
                return;
            }

            // Detect camera cut / character teleport / respawn
            if (!_hasPrevHead || (_head.position - _prevHeadPos).sqrMagnitude > TeleportDist * TeleportDist)
            {
                ResetToPose();
                return;
            }

            long tMark = Timings != null ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
            float clampedDt = Mathf.Min(dt, MaxFrameDt);
            Vector3 headVel = (_head.position - _prevHeadPos) / Mathf.Max(clampedDt, 1e-4f);
            _prevHeadPos = _head.position;
            _simTime += clampedDt;

            UpdateColliders();
            Mark("colliders", ref tMark);

            Matrix4x4 headToWorld = _head.localToWorldMatrix;
            _steppedHeadToWorld = headToWorld;
            // World-space down vs current head-local "down" (measures how far the character's head/torso is tilted from upright!)
            Vector3 headUpWS = _head.TransformDirection(_headFrame.upLocal).normalized;
            Vector3 headTiltGravity = (Vector3.down + headUpWS) * 9.81f; // zero when upright, pulls plumb toward world down when leaning/tilting!

            // Guides only meet in the repulsion after the last substep, so each guide runs its three substeps on its own, on every core
            // (SimulateGuides, 2026-12-06: the same results as one guide after the other, substep by substep). The workers read this
            // frame's inputs from fields and work out subDt, damping and subTime again with the same statements: Mono keeps float
            // locals at double precision and rounds a field, so handing them a copy of a local like subDt would change the results.
            _stepDt = dt;
            _stepHeadToWorld = headToWorld;
            _stepHeadVel = headVel;
            _stepTiltGravity = headTiltGravity;
            _stepPushes = 0;
            // far away: only the leaders are simulated (GuideStride); at 1 every guide, as built
            _following = _guideStride > 1 && _guideCount > 1;
            if (_following) _leaderOf = LeaderMap(_guideStride);
            else if (_anyFollowed)
            {
                Array.Clear(_followedLast, 0, _guideCount);
                _anyFollowed = false;
            }
            RunGuides(_simulateGuides);
            int totalPushes = _stepPushes;
            Mark("substeps", ref tMark);

            // 6. Lightweight guide-to-guide volume repulsion on lower nodes (after the last substep, one guide after the other)
            if (_guideCount > 1 && _guideCount <= 380)
                ResolveGuideRepulsion();
            Mark("repulsion", ref tMark);

            if (_following)
            {
                _stepWorldToHead = headToWorld.inverse;
                _followSimulated = 0;
                RunGuides(_followGuides);
                _anyFollowed = true;
                totalPushes = _stepPushes;
                LastSimulatedGuides = _followSimulated;
                Mark("followers", ref tMark);
            }
            else LastSimulatedGuides = _guideCount;

            // Compute telemetry metrics (tip offset & per-strand independent dispersion for verification/tests)
            ComputeDiagnostics(headToWorld, totalPushes);
            Mark("diagnostics", ref tMark);

            // Compute twist-free Bishop parallel-transport frames and pack for GPU upload
            BuildGpuFrames();
            Mark("gpu frames", ref tMark);
        }

        /// <summary>One step after <paramref name="frames"/> frames without one (a far or off-screen character, <see cref="HairStrandLod.SimEvery"/>),
        /// <paramref name="dt"/> = their time together. Those frames drew the last step's hair carried rigidly with the head
        /// (<c>_GuideCarry</c>), so the nodes are moved the same way first (positions and velocities) and the step goes on from
        /// what was on screen; the head's velocity is its average over the frames (the step itself takes at most 1/20 s, as always).
        /// A head that moved more than a teleport per frame snaps the hair to the pose like <see cref="Step"/> does. With one frame
        /// it is <see cref="Step"/>.</summary>
        public void StepCarried(float dt, int frames)
        {
            if (_guideCount == 0 || _head == null) return;
            if (frames <= 1 || dt <= 1e-6f || !_hasPrevHead)
            {
                Step(dt);
                return;
            }
            Vector3 moved = _head.position - _prevHeadPos;
            float reach = TeleportDist * frames;
            if (moved.sqrMagnitude > reach * reach)
            {
                ResetToPose();
                return;
            }
            _carry = _head.localToWorldMatrix * _steppedHeadToWorld.inverse;
            RunGuides(_carryGuides);
            float clampedDt = Mathf.Min(dt, MaxFrameDt);
            _prevHeadPos = _head.position - moved * (Mathf.Max(clampedDt, 1e-4f) / dt);   // Step's head velocity = moved / dt
            Step(dt);
        }

        /// <summary>One chunk of guides moved by <see cref="_carry"/> (rigid: the head then -> the head now).</summary>
        void CarryGuides(int chunk)
        {
            int i0 = chunk * GuidesPerChunk * N, i1 = Mathf.Min(_guideCount, (chunk + 1) * GuidesPerChunk) * N;
            Matrix4x4 m = _carry;
            for (int i = i0; i < i1; i++)
            {
                _pos[i] = m.MultiplyPoint3x4(_pos[i]);
                _vel[i] = m.MultiplyVector(_vel[i]);
            }
        }

        /// <summary>The leader of every guide at <paramref name="stride"/> (made once per groom and stride, main thread): every
        /// stride-th guide of each kind and side (front / back) in groom order leads (the groom's guides are binned over the head, so
        /// they spread out), every other guide follows the leader of its kind and side nearest in rest shape (root, middle and tip in
        /// head space).</summary>
        int[] LeaderMap(int stride)
        {
            if (_leaderMaps.TryGetValue(stride, out var map) && map.Length == _guideCount) return map;
            map = new int[_guideCount];
            var seen = new Dictionary<int, int>();
            var leaders = new Dictionary<int, List<int>>();
            for (int g = 0; g < _guideCount; g++)
            {
                int key = (int)_guideKind[g] * 2 + (_guideFront[g] ? 1 : 0);
                seen.TryGetValue(key, out int c);
                seen[key] = c + 1;
                if (c % stride != 0)
                {
                    map[g] = -1;
                    continue;
                }
                map[g] = g;
                if (!leaders.TryGetValue(key, out var list)) leaders[key] = list = new List<int>();
                list.Add(g);
            }
            int mid = N / 2, tip = N - 1;
            for (int g = 0; g < _guideCount; g++)
            {
                if (map[g] >= 0) continue;
                var list = leaders[(int)_guideKind[g] * 2 + (_guideFront[g] ? 1 : 0)];
                int b = g * N, best = list[0];
                float bestD = float.MaxValue;
                foreach (int l in list)
                {
                    int lb = l * N;
                    float d = (_restLocal[b] - _restLocal[lb]).sqrMagnitude + (_restLocal[b + mid] - _restLocal[lb + mid]).sqrMagnitude
                              + (_restLocal[b + tip] - _restLocal[lb + tip]).sqrMagnitude;
                    if (d < bestD)
                    {
                        bestD = d;
                        best = l;
                    }
                }
                map[g] = best;
            }
            _leaderMaps[stride] = map;
            return map;
        }

        /// <summary>One chunk of followers (<see cref="GuideStride"/> &gt; 1) after the leaders' step: each node goes to its own rest
        /// target plus its leader's offset from the leader's rest target (in head space, so it turns and travels with the head),
        /// eased from the follower's last offset (half a frame's way at 60 fps: no pop when a guide starts or stops following or
        /// changes leader), the leader's velocities; then one length pass and a collision pass with a second length pass.</summary>
        void FollowGuides(int chunk)
        {
            int g0 = chunk * GuidesPerChunk, g1 = Mathf.Min(_guideCount, g0 + GuidesPerChunk);
            float clampedDt = Mathf.Min(_stepDt, MaxFrameDt);
            float ease = 1f - Mathf.Pow(0.5f, clampedDt * 60f);
            Matrix4x4 h2w = _stepHeadToWorld, w2h = _stepWorldToHead;
            int colStart = Mathf.Max(2, N / 5);
            bool collide = FollowerCollisions;
            int pushes = 0, simulated = 0;
            for (int g = g0; g < g1; g++)
            {
                int lead = _leaderOf[g];
                if (lead == g)
                {
                    _followedLast[g] = false;
                    simulated++;
                    continue;
                }
                int b = g * N, lb = lead * N;
                bool had = _followedLast[g];
                for (int k = 0; k < N; k++)
                {
                    int idx = b + k;
                    Vector3 rest = h2w.MultiplyPoint3x4(_restLocal[idx]);
                    _restWS[idx] = rest;
                    Vector3 off = Vector3.zero;
                    if (k > 0)
                    {
                        Vector3 target = w2h.MultiplyVector(_pos[lb + k] - _restWS[lb + k]);
                        Vector3 from = had ? _followOff[idx] : w2h.MultiplyVector(_pos[idx] - rest);
                        off = Vector3.LerpUnclamped(from, target, ease);
                    }
                    _followOff[idx] = off;
                    Vector3 p = rest + h2w.MultiplyVector(off);
                    _pos[idx] = p;
                    _prevPos[idx] = p;
                    _vel[idx] = _vel[lb + k];
                }
                _followedLast[g] = true;
                EnforceDistanceConstraints(b);
                if (collide && _guideKind[g] != HairStrandKind.AfroCoil && _guideBaseRestLen[g] >= 0.085f)
                {
                    float rPad = _guideKind[g] == HairStrandKind.Flyaway ? 0.002f : Mathf.Min(0.005f, _radii[b + (N / 2)] * 0.45f);
                    for (int k = colStart; k < N; k++)
                        if (ResolveNodeCollisions(ref _pos[b + k], rPad, isStaticSnap: false)) pushes++;
                    EnforceDistanceConstraints(b);
                }
            }
            if (pushes != 0) System.Threading.Interlocked.Add(ref _stepPushes, pushes);
            System.Threading.Interlocked.Add(ref _followSimulated, simulated);
        }
        int _followSimulated;

        /// <summary>Runs <paramref name="work"/> over the guides in chunks of <see cref="GuidesPerChunk"/>: on the thread pool when
        /// <see cref="Threaded"/>, else here one after the other. Each chunk touches only its own guides' nodes.</summary>
        void RunGuides(Action<int> work)
        {
            int chunks = (_guideCount + GuidesPerChunk - 1) / GuidesPerChunk;
            if (!Threaded || chunks <= 1)
            {
                for (int c = 0; c < chunks; c++) work(c);
                return;
            }
            System.Threading.Tasks.Parallel.For(0, chunks, work);
        }

        /// <summary>One chunk of guides through the frame's three substeps (steps 1-5 of the solver; the old per-guide body).</summary>
        void SimulateGuides(int chunk)
        {
            int g0 = chunk * GuidesPerChunk, g1 = Mathf.Min(_guideCount, g0 + GuidesPerChunk);
            float dt = _stepDt;
            float clampedDt = Mathf.Min(dt, MaxFrameDt);
            Matrix4x4 headToWorld = _stepHeadToWorld;
            Vector3 headVel = _stepHeadVel;
            Vector3 headTiltGravity = _stepTiltGravity;
            float subDt = clampedDt / _substeps;
            float dampPerSubstep = Mathf.Pow(0.08f, subDt); // smooth exponential energy dissipation (~0.92 per 1/30s)
            int totalPushes = 0;

            for (int g = g0; g < g1; g++)
            {
                if (_following && _leaderOf[g] != g) continue;   // a follower: FollowGuides after the leaders
                // This frame's rest targets and stiffness pulls: the same in every substep, worked out once
                int gBase = g * N;
                for (int k = 0; k < N; k++) _restWS[gBase + k] = headToWorld.MultiplyPoint3x4(_restLocal[gBase + k]);
                for (int k = 1; k < N; k++) _stiffPow[gBase + k] = Mathf.Pow(1f - _stiffness[gBase + k], subDt * 38f);

                for (int step = 0; step < _substeps; step++)
                {
                    float subTime = _simTime - clampedDt + (step + 1) * subDt;

                    int baseIdx = g * N;
                    HairStrandKind kind = _guideKind[g];
                    bool isAfro = kind == HairStrandKind.AfroCoil;
                    bool isFly = kind == HairStrandKind.Flyaway;
                    float guideLen = _guideBaseRestLen[g];
                    float longScale = Mathf.InverseLerp(0.065f, 0.16f, guideLen); // 0 for short hair <= 6.5cm, 1 for long hair >= 16cm
                    float dragCoeff = 1.6f * _guideDrag[g];
                    float phase = _guidePhase[g];

                    // Pin root k=0 strictly to live Head bone
                    Vector3 rootWS = _restWS[baseIdx];
                    _pos[baseIdx] = rootWS;
                    _prevPos[baseIdx] = rootWS;
                    _vel[baseIdx] = headVel;

                    // 1. Predict particle positions under inertia + gravity tilt + quadratic air drag + organic turbulent flutter
                    for (int k = 1; k < N; k++)
                    {
                        int idx = baseIdx + k;
                        float t = k / (float)(N - 1);
                        Vector3 p = _pos[idx];
                        Vector3 v = _vel[idx];

                        // Velocity relative to still air (includes character movement + hair swing)
                        float speed = v.magnitude;
                        Vector3 accel = Vector3.zero;

                        if (!isAfro && longScale > 0.01f)
                        {
                            // Plumb gravity response when torso/head tilts + gentle natural downward settle (long/medium hair only;
                            // short scalp-hugging curls never sag into the skull sphere)
                            float gravWeight = (isFly ? 0.55f : 0.85f) * longScale;
                            accel += headTiltGravity * (gravWeight * t);
                            accel.y -= (isFly ? 1.2f : 2.1f) * longScale * t;
                        }

                        // Quadratic aerodynamic drag
                        if (speed > 1e-4f)
                        {
                            float dragMag = Mathf.Min(dragCoeff * speed, 18f);
                            accel -= v * dragMag;
                        }

                        // Organic micro-turbulence flutter only on medium/long hair during real movement (never during idle breathing
                        // and never on short curly/afro hair, which made short curls writhe like live worms)
                        float motionAmp = Mathf.Clamp(speed + headVel.magnitude * 0.6f, 0f, 4.5f);
                        if (!isAfro && longScale > 0.05f && motionAmp > 0.45f)
                        {
                            float ramp = Mathf.InverseLerp(0.45f, 1.8f, motionAmp);
                            float flutterScale = (isFly ? 2.0f : 0.55f) * motionAmp * ramp * longScale * t;
                            float w = subTime * (isFly ? 9.5f : 6.2f) + phase + k * 0.65f;
                            accel.x += Mathf.Sin(w) * flutterScale;
                            accel.z += Mathf.Cos(w * 1.23f + phase) * flutterScale;
                            accel.y += Mathf.Sin(w * 0.77f + 1.3f) * (flutterScale * 0.45f);
                        }

                        _prevPos[idx] = p;
                        Vector3 vNew = (v + accel * subDt) * dampPerSubstep;
                        // Safety velocity clamp for unconditional stability
                        float vSq = vNew.sqrMagnitude;
                        if (vSq > 64f) vNew *= 8f / Mathf.Sqrt(vSq);
                        _pos[idx] = p + vNew * subDt;
                    }

                    // 2. Local Cosserat / shape-matching bending compliance toward posed Head-frame rest shape
                    // Keeps styles recognizable at rest while letting lower strands swing, twist, and whip freely!
                    for (int k = 1; k < N; k++)
                    {
                        int idx = baseIdx + k;
                        Vector3 targetWS = _restWS[idx];
                        // Framerate-independent compliance pull: 1 - (1 - k)^(subDt * 60)
                        float kStep = 1f - _stiffPow[idx];
                        _pos[idx] = Vector3.Lerp(_pos[idx], targetWS, kStep);
                    }

                    // 3. Inextensible XPBD distance constraints (2 passes root -> tip)
                    EnforceDistanceConstraints(baseIdx);
                    EnforceDistanceConstraints(baseIdx);

                    // 4. Live skeleton 3D capsule & ellipsoid collisions (skip scalp roots, afro coils, and short scalp-hugging cuts)
                    if (!isAfro && guideLen >= 0.085f)
                    {
                        float rPad = isFly ? 0.002f : Mathf.Min(0.005f, _radii[baseIdx + (N / 2)] * 0.45f);
                        int colStart = Mathf.Max(2, N / 5);
                        for (int k = colStart; k < N; k++)
                        {
                            int idx = baseIdx + k;
                            if (ResolveNodeCollisions(ref _pos[idx], rPad, isStaticSnap: false))
                                totalPushes++;
                        }
                        // Re-enforce segment lengths after collision push-out so hair glides without stretching!
                        EnforceDistanceConstraints(baseIdx);
                    }

                    // 5. Derive XPBD velocities from constrained position updates
                    float invSubDt = 1f / subDt;
                    for (int k = 1; k < N; k++)
                    {
                        int idx = baseIdx + k;
                        Vector3 vDerived = (_pos[idx] - _prevPos[idx]) * invSubDt;
                        // Damp high-frequency bounce after hard collision push
                        float vSq = vDerived.sqrMagnitude;
                        if (vSq > 49f) vDerived *= 7f / Mathf.Sqrt(vSq);
                        _vel[idx] = vDerived;
                    }
                }
            }
            if (totalPushes != 0) System.Threading.Interlocked.Add(ref _stepPushes, totalPushes);
        }

        void EnforceDistanceConstraints(int baseIdx)
        {
            for (int k = 1; k < N; k++)
            {
                int idx = baseIdx + k;
                Vector3 parent = _pos[idx - 1];
                Vector3 child = _pos[idx];
                Vector3 d = child - parent;
                float len = d.magnitude;
                float rest = _restLen[idx];
                if (len > 1e-6f)
                {
                    // Root k=0 has invMass=0; subsequent nodes share correction slightly for smooth wave propagation
                    float w0 = _invMass[idx - 1];
                    float w1 = _invMass[idx];
                    float wSum = w0 + w1;
                    if (wSum > 1e-6f)
                    {
                        Vector3 corr = d * ((len - rest) / len);
                        if (w0 > 0f) _pos[idx - 1] += corr * (w0 / wSum * 0.25f);
                        _pos[idx] -= corr * (1f - (w0 > 0f ? (w0 / wSum * 0.25f) : 0f));
                    }
                }
            }
        }

        void ResolveGuideRepulsion()
        {
            // Check tip and lower-mid nodes against immediate neighbor guides to preserve volumetric fullness
            int[] checkNodes = { (N * 2) / 3, N - 1 };
            for (int ci = 0; ci < checkNodes.Length; ci++)
            {
                int k = checkNodes[ci];
                for (int a = 0; a < _guideCount; a++)
                {
                    if (_guideKind[a] == HairStrandKind.AfroCoil || _guideKind[a] == HairStrandKind.Flyaway || _guideBaseRestLen[a] < 0.085f) continue;
                    if (_following && _leaderOf[a] != a) continue;   // followers take their leader's place afterwards
                    int idxA = a * N + k;
                    Vector3 pA = _pos[idxA];
                    float rA = Mathf.Min(_radii[idxA], 0.008f);

                    // Strided local pair checks (O(40 * G) for <= 0.08 ms on Ryzen Z1)
                    int step = Mathf.Max(1, _guideCount / 40);
                    for (int b = a + 1; b < _guideCount; b += step)
                    {
                        if (_guideKind[b] == HairStrandKind.AfroCoil || _guideKind[b] == HairStrandKind.Flyaway || _guideBaseRestLen[b] < 0.085f) continue;
                        if (_following && _leaderOf[b] != b) continue;
                        int idxB = b * N + k;
                        Vector3 d = _pos[idxB] - pA;
                        float minDist = (rA + Mathf.Min(_radii[idxB], 0.008f)) * 0.85f;
                        float sq = d.sqrMagnitude;
                        if (sq > 1e-8f && sq < minDist * minDist)
                        {
                            float dist = Mathf.Sqrt(sq);
                            Vector3 push = d * ((minDist - dist) / dist * 0.22f);
                            _pos[idxA] -= push;
                            _pos[idxB] += push;
                            pA = _pos[idxA];
                        }
                    }
                }
            }
        }

        // ------------------------------------------------------------------ live skeleton 3D colliders

        void UpdateColliders()
        {
            if (_head == null) return;
            float charScale = _character != null ? Mathf.Max(0.5f, _character.transform.lossyScale.y) : 1f;

            Vector3 headR = _head.TransformDirection(_headFrame.rightLocal).normalized;
            Vector3 headU = _head.TransformDirection(_headFrame.upLocal).normalized;
            Vector3 headF = _head.TransformDirection(_headFrame.fwdLocal).normalized;
            Vector3 skullC = _head.TransformPoint(_headFrame.AnatToHeadLocal(_headFrame.skullCenterAnat));

            // 1. Skull cranium sphere (slightly inset so roots never fight it)
            _skullSphere = new SphereCol
            {
                c = skullC,
                r = 0.072f * charScale,
            };

            // 2. Face keep-out sphere (nose/cheeks/eyes front volume so front strands sweep around the face cleanly)
            _faceSphere = new SphereCol
            {
                c = skullC + headF * (0.044f * charScale) - headU * (0.028f * charScale),
                r = 0.068f * charScale,
            };

            // Read clothing standoff blendshapes so colliders automatically respect thick collars, hoodies, and fur ruffs!
            float clothStand = 0f, collarStand = 0f;
            if (_shapes != null)
            {
                float wCloth = _shapes.Get(HairClothPush.Shape);
                float wHood = _shapes.Get(HairClothPush.HoodShape);
                float wCollar = _shapes.Get(HairClothPush.CollarShape);
                float wRuff = _shapes.Get(HairClothPush.RuffShape);
                clothStand = Mathf.Clamp(wCloth * HairClothPush.Unit + wHood * HairClothPush.HoodLift + wRuff * 0.035f, 0f, 0.055f) * charScale;
                collarStand = Mathf.Clamp(wCollar * HairClothPush.CollarUnit + wHood * 0.032f + wRuff * 0.048f, 0f, 0.065f) * charScale;
            }

            // 3. Neck / Collar / Fur-Ruff capsule
            Vector3 neckBot = _neck != null ? _neck.position - headU * (0.025f * charScale) : _head.position - headU * (0.10f * charScale);
            Vector3 neckTop = _head.position - headU * (0.015f * charScale);
            _neckCap = new CapsuleCol
            {
                a = neckBot,
                b = neckTop,
                r = (0.052f * charScale) + collarStand * 0.85f,
            };

            // 4. Upper Chest anatomical ellipsoid + torso capsules
            Transform torsoTop = _upperChest != null ? _upperChest : _chest;
            Transform torsoMid = _chest != null ? _chest : _spine;
            _hasChestEllipsoid = torsoTop != null;
            if (_hasChestEllipsoid)
            {
                Vector3 up = (_head.position - torsoTop.position);
                _chestUp = up.sqrMagnitude > 1e-5f ? up.normalized : Vector3.up;
                Vector3 rawR = (_lUpperArm != null && _rUpperArm != null)
                    ? (_rUpperArm.position - _lUpperArm.position)
                    : headR;
                _chestRight = Vector3.ProjectOnPlane(rawR, _chestUp);
                _chestRight = _chestRight.sqrMagnitude > 1e-5f ? _chestRight.normalized : headR;
                _chestFwd = Vector3.Cross(_chestRight, _chestUp).normalized;

                // Ensure chestFwd faces the same hemisphere as headF
                if (Vector3.Dot(_chestFwd, headF) < 0f)
                {
                    _chestRight = -_chestRight;
                    _chestFwd = -_chestFwd;
                }

                float shoulderHalfSpan = (_lUpperArm != null && _rUpperArm != null)
                    ? Mathf.Clamp((_rUpperArm.position - _lUpperArm.position).magnitude * 0.5f, 0.12f, 0.22f)
                    : 0.155f * charScale;

                _chestCenter = torsoTop.position - _chestUp * (0.045f * charScale);
                _chestRx = (shoulderHalfSpan * 0.88f) + clothStand * 0.70f;
                _chestRz = (0.095f * charScale) + clothStand * 0.85f;
                _chestHalfH = 0.16f * charScale;

                Vector3 chestBot = _spine != null ? _spine.position : torsoTop.position - _chestUp * (0.24f * charScale);
                _upperChestCap = new CapsuleCol
                {
                    a = chestBot,
                    b = torsoTop.position + _chestUp * (0.02f * charScale),
                    r = (0.105f * charScale) + clothStand * 0.75f,
                };
                _midTorsoCap = new CapsuleCol
                {
                    a = chestBot - _chestUp * (0.10f * charScale),
                    b = torsoMid != null ? torsoMid.position : torsoTop.position - _chestUp * (0.08f * charScale),
                    r = (0.100f * charScale) + clothStand * 0.70f,
                };
            }

            // 5. Left & Right Shoulder spheres + UpperArm capsules
            float armRad = (0.046f * charScale) + clothStand * 0.60f;
            if (_lUpperArm != null)
            {
                _lShoulderSphere = new SphereCol { c = _lUpperArm.position, r = (0.056f * charScale) + clothStand * 0.65f };
                Vector3 endL = _lLowerArm != null ? _lLowerArm.position : _lUpperArm.position - Vector3.up * (0.26f * charScale);
                _lArmCap = new CapsuleCol { a = _lUpperArm.position, b = endL, r = armRad };
            }
            if (_rUpperArm != null)
            {
                _rShoulderSphere = new SphereCol { c = _rUpperArm.position, r = (0.056f * charScale) + clothStand * 0.65f };
                Vector3 endR = _rLowerArm != null ? _rLowerArm.position : _rUpperArm.position - Vector3.up * (0.26f * charScale);
                _rArmCap = new CapsuleCol { a = _rUpperArm.position, b = endR, r = armRad };
            }
        }

        bool ResolveNodeCollisions(ref Vector3 p, float pad, bool isStaticSnap)
        {
            bool pushed = false;
            pushed |= PushSphere(ref p, _skullSphere.c, _skullSphere.r + pad);
            // Skip face keep-out during static rest snap: baked hair meshes already clear the face cleanly,
            // and pushing cheek-framing strands radially off a front sphere can shove them forward across the eyes!
            if (!isStaticSnap)
                pushed |= PushSphere(ref p, _faceSphere.c, _faceSphere.r + pad);
            pushed |= PushCapsule(ref p, _neckCap.a, _neckCap.b, _neckCap.r + pad);

            if (_hasChestEllipsoid)
            {
                // Elliptical torso cylinder matches human ribcage width vs depth cleanly (never pushes chest hair awkwardly far forward!)
                Vector3 rel = p - _chestCenter;
                float ly = Vector3.Dot(rel, _chestUp);
                if (ly >= -_chestHalfH && ly <= _chestHalfH)
                {
                    float lx = Vector3.Dot(rel, _chestRight);
                    float lz = Vector3.Dot(rel, _chestFwd);
                    float rx = _chestRx + pad;
                    float rz = _chestRz + pad;
                    float nx = lx / rx;
                    float nz = lz / rz;
                    float ellSq = nx * nx + nz * nz;
                    if (ellSq < 1.0f && ellSq > 1e-6f)
                    {
                        float ell = Mathf.Sqrt(ellSq);
                        float scale = 1.0f / ell;
                        float dx = lx * (scale - 1.0f);
                        float dz = lz * (scale - 1.0f);
                        p += _chestRight * dx + _chestFwd * dz;
                        pushed = true;
                    }
                }
                if (!isStaticSnap)
                {
                    pushed |= PushCapsule(ref p, _midTorsoCap.a, _midTorsoCap.b, _midTorsoCap.r + pad);
                }
            }

            if (_lUpperArm != null)
            {
                pushed |= PushSphere(ref p, _lShoulderSphere.c, _lShoulderSphere.r + pad);
                if (!isStaticSnap) pushed |= PushCapsule(ref p, _lArmCap.a, _lArmCap.b, _lArmCap.r + pad);
            }
            if (_rUpperArm != null)
            {
                pushed |= PushSphere(ref p, _rShoulderSphere.c, _rShoulderSphere.r + pad);
                if (!isStaticSnap) pushed |= PushCapsule(ref p, _rArmCap.a, _rArmCap.b, _rArmCap.r + pad);
            }
            return pushed;
        }

        static bool PushSphere(ref Vector3 p, Vector3 c, float r)
        {
            Vector3 d = p - c;
            float sq = d.sqrMagnitude;
            if (sq >= r * r || sq < 1e-10f) return false;
            float dist = Mathf.Sqrt(sq);
            p = c + d * (r / dist);
            return true;
        }

        static bool PushCapsule(ref Vector3 p, Vector3 a, Vector3 b, float r)
        {
            Vector3 ab = b - a;
            float abSq = ab.sqrMagnitude;
            float t = abSq > 1e-8f ? Mathf.Clamp01(Vector3.Dot(p - a, ab) / abSq) : 0f;
            Vector3 closest = a + ab * t;
            return PushSphere(ref p, closest, r);
        }

        /// <summary>Look-dev (probes): the nodes the collision pass looks at that lie more than <paramref name="over"/> m inside the
        /// body's colliders now (the last step's colliders), their mean and worst depth (m); <paramref name="followersOnly"/>: only
        /// guides that followed a leader in the last step.</summary>
        public (int inside, float mean, float worst) BodyDepth(float over = 0.002f, bool followersOnly = false)
        {
            int inside = 0;
            double sum = 0;
            float worst = 0f;
            int colStart = Mathf.Max(2, N / 5);
            for (int g = 0; g < _guideCount; g++)
            {
                if (_guideKind[g] == HairStrandKind.AfroCoil) continue;
                if (followersOnly && (_followedLast == null || !_followedLast[g])) continue;
                for (int k = colStart; k < N; k++)
                {
                    Vector3 p = _pos[g * N + k], q = p;
                    ResolveNodeCollisions(ref q, 0f, isStaticSnap: false);
                    float d = (q - p).magnitude;
                    if (d <= over) continue;
                    inside++;
                    sum += d;
                    if (d > worst) worst = d;
                }
            }
            return (inside, inside > 0 ? (float)(sum / inside) : 0f, worst);
        }

        // ------------------------------------------------------------------ parallel-transport GPU packing & diagnostics

        void ComputeDiagnostics(Matrix4x4 headToWorld, int pushCount)
        {
            LastColliderPushCount = pushCount;
            if (_guideCount == 0)
            {
                LastMaxTipOffset = 0f;
                LastTipDispersion = 0f;
                return;
            }

            float maxOff = 0f;
            Vector3 meanOff = Vector3.zero;
            for (int g = 0; g < _guideCount; g++)
            {
                int tipIdx = g * N + (N - 1);
                Vector3 restWS = headToWorld.MultiplyPoint3x4(_restLocal[tipIdx]);
                Vector3 off = _pos[tipIdx] - restWS;
                _diagOffsets[g] = off;
                meanOff += off;
                float m = off.magnitude;
                if (m > maxOff) maxOff = m;
            }
            meanOff /= _guideCount;

            float varSum = 0f;
            for (int g = 0; g < _guideCount; g++)
                varSum += (_diagOffsets[g] - meanOff).sqrMagnitude;

            LastMaxTipOffset = maxOff;
            LastTipDispersion = Mathf.Sqrt(varSum / _guideCount);
        }

        void BuildGpuFrames()
        {
            if (_guideCount == 0 || _head == null) return;
            for (int g = 0; g < _guideCount; g++) _rootNormalWS[g] = _head.TransformDirection(_rootNormalLocal[g]);   // main thread only
            RunGuides(_buildFrames);
        }

        /// <summary>Twist-free frames of one chunk of guides, packed for the GPU.</summary>
        void BuildGpuFrames(int chunk)
        {
            int g0 = chunk * GuidesPerChunk, g1 = Mathf.Min(_guideCount, g0 + GuidesPerChunk);
            bool fast = _following && FastFarFrames;
            for (int g = g0; g < g1; g++)
            {
                int baseIdx = g * N;
                Vector3 nWorld = _rootNormalWS[g];
                Vector3 prevT = Vector3.down;
                Vector3 prevN = nWorld.sqrMagnitude > 1e-5f ? nWorld.normalized : Vector3.right;

                for (int k = 0; k < N; k++)
                {
                    int idx = baseIdx + k;
                    Vector3 tan;
                    if (k == 0) tan = _pos[idx + 1] - _pos[idx];
                    else if (k == N - 1) tan = _pos[idx] - _pos[idx - 1];
                    else tan = _pos[idx + 1] - _pos[idx - 1];

                    tan = tan.sqrMagnitude > 1e-8f ? tan.normalized : prevT;

                    // Twist-free Bishop parallel transport of N from prevT -> tan
                    Vector3 n;
                    if (k == 0)
                    {
                        n = prevN - tan * Vector3.Dot(prevN, tan);
                    }
                    else
                    {
                        Vector3 rotAxis = Vector3.Cross(prevT, tan);
                        float sinA = rotAxis.magnitude;
                        if (sinA > 1e-5f && fast)
                        {
                            // the same rotation by Rodrigues' formula from the sine and cosine at hand (no atan2, no quaternion; equal
                            // to the rounding): far levels only, where the bits of the close-up path don't matter
                            float cosA = Mathf.Clamp(Vector3.Dot(prevT, tan), -1f, 1f);
                            Vector3 ax = rotAxis / sinA;
                            n = prevN * cosA + Vector3.Cross(ax, prevN) * sinA + ax * (Vector3.Dot(ax, prevN) * (1f - cosA));
                            n = n - tan * Vector3.Dot(n, tan);
                        }
                        else if (sinA > 1e-5f)
                        {
                            float cosA = Mathf.Clamp(Vector3.Dot(prevT, tan), -1f, 1f);
                            Quaternion q = Quaternion.AngleAxis(Mathf.Atan2(sinA, cosA) * Mathf.Rad2Deg, rotAxis / sinA);
                            n = q * prevN;
                            n = n - tan * Vector3.Dot(n, tan);
                        }
                        else
                        {
                            n = prevN - tan * Vector3.Dot(prevN, tan);
                        }
                    }

                    if (n.sqrMagnitude < 1e-6f)
                    {
                        Vector3 refV = Mathf.Abs(tan.y) < 0.9f ? Vector3.up : Vector3.right;
                        n = Vector3.Cross(tan, refV);
                    }
                    n.Normalize();

                    prevT = tan;
                    prevN = n;

                    float tNorm = k / (float)(N - 1);
                    _gpuNodes[idx] = new GuideNodeGpu
                    {
                        posRad = new Vector4(_pos[idx].x, _pos[idx].y, _pos[idx].z, _radii[idx]),
                        tanAux = new Vector4(tan.x, tan.y, tan.z, tNorm),
                        normAux = new Vector4(n.x, n.y, n.z, _thicknesses[idx]),
                    };
                }
            }
        }
    }
}
