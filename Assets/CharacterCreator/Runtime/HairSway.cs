using System;
using System.Collections.Generic;
using UnityEngine;

namespace SlopCreator.Characters
{
    /// <summary>
    /// True multi-chain, multi-segment secondary hair physics for long hairstyles (braids, locs, twists, silk press, waves, ponytails).
    /// Runs 5 independent anatomical chains — Front-Left (0), Front-Right (1), Back-Left (2), Back-Center (3), Back-Right (4) — each
    /// with 3 coupled dynamic segments (upper-mid, lower-mid, tip = 15 dynamic nodes total). Anchors follow the posed Head, UpperChest,
    /// and Left/Right shoulders so head turns, torso counter-twist, vertical stride bounce, forward sprint lean, and world-space air drag
    /// all produce distinct per-chain swings and genuine root-to-tip S-curve wave propagation. Per-chain CPU keep-out plus posed chest-ellipse
    /// GPU keep-out in <c>HairInput.hlsl</c> (<c>HairSwayWS</c>) prevent inward torso/jacket clipping. Runs after animation and after a game
    /// copying a pose onto the character (Project Hollywood's CreatorSurvivor runs at 32000).
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(32100)]
    [AddComponentMenu("Slop Creator/Hair Sway")]
    public class HairSway : MonoBehaviour
    {
        public const int ChainCount = 5;    // 0=FL, 1=FR, 2=BL, 3=BC, 4=BR
        public const int SegmentCount = 3;  // 0=upper-mid, 1=lower-mid, 2=tip

        [Tooltip("Base swing frequency (Hz): braids and locs are heavy (~1.5), silky card hair auto-lifts slightly")]
        public float frequency = 1.5f;
        [Tooltip("Damping ratio (0 = swings forever, 1 = no overshoot)")]
        [Range(0f, 1f)] public float damping = 0.36f;
        [Tooltip("How strongly linear and rotational body accelerations swing the hair")]
        public float inertia = 1.05f;
        [Tooltip("Lever (m) of the hanging hair when the torso tilts: how far the tips stay plumb")]
        public float lean = 0.28f;
        [Tooltip("Largest offset of a tip (m)")]
        public float maxOffset = 0.075f;
        [Tooltip("Vertical stride-bounce transfer (0 = flat, 1 = full vertical inertia)")]
        [Range(0f, 1.5f)] public float verticalBounce = 0.80f;
        [Tooltip("Aerodynamic trailing drag per m/s of world-space horizontal speed")]
        [Range(0f, 0.04f)] public float airDrag = 0.011f;
        [Tooltip("Per-strand phase and flutter breakup driven by vertex color B (0 = uniform sheet)")]
        [Range(0f, 0.5f)] public float strandSpread = 0.22f;

        const float MaxKick = 3.2f;     // m/s: largest single-frame anchor velocity change passed to the chain
        const float Teleport = 0.5f;    // m in one frame: a cut or teleport, reset cleanly
        const float MaxSubstepDt = 1f / 180f;

        static readonly int SwayId = Shader.PropertyToID("_HairSway");
        static readonly int AxisId = Shader.PropertyToID("_HairSwayAxis");
        static readonly int FrameXId = Shader.PropertyToID("_HairSwayFrameX");
        static readonly int FrameZId = Shader.PropertyToID("_HairSwayFrameZ");
        // Last frame's values (the MotionVectors pass sways last frame's position with them; 2026-12-06, SlopMotionVectors.hlsl)
        static readonly int SwayPrevId = Shader.PropertyToID("_HairSwayPrev");
        static readonly int AxisPrevId = Shader.PropertyToID("_HairSwayAxisPrev");
        static readonly int FrameXPrevId = Shader.PropertyToID("_HairSwayFrameXPrev");
        static readonly int FrameZPrevId = Shader.PropertyToID("_HairSwayFrameZPrev");
        static readonly int[,] ChainPrevIds =
        {
            { Shader.PropertyToID("_HairCh0APrev"), Shader.PropertyToID("_HairCh0BPrev"), Shader.PropertyToID("_HairCh0CPrev") },
            { Shader.PropertyToID("_HairCh1APrev"), Shader.PropertyToID("_HairCh1BPrev"), Shader.PropertyToID("_HairCh1CPrev") },
            { Shader.PropertyToID("_HairCh2APrev"), Shader.PropertyToID("_HairCh2BPrev"), Shader.PropertyToID("_HairCh2CPrev") },
            { Shader.PropertyToID("_HairCh3APrev"), Shader.PropertyToID("_HairCh3BPrev"), Shader.PropertyToID("_HairCh3CPrev") },
            { Shader.PropertyToID("_HairCh4APrev"), Shader.PropertyToID("_HairCh4BPrev"), Shader.PropertyToID("_HairCh4CPrev") },
        };
        bool _noMotion = true;   // the next write starts over (first frame, reset, cut): last frame's values = this frame's

        static readonly int[,] ChainIds =
        {
            { Shader.PropertyToID("_HairCh0A"), Shader.PropertyToID("_HairCh0B"), Shader.PropertyToID("_HairCh0C") },
            { Shader.PropertyToID("_HairCh1A"), Shader.PropertyToID("_HairCh1B"), Shader.PropertyToID("_HairCh1C") },
            { Shader.PropertyToID("_HairCh2A"), Shader.PropertyToID("_HairCh2B"), Shader.PropertyToID("_HairCh2C") },
            { Shader.PropertyToID("_HairCh3A"), Shader.PropertyToID("_HairCh3B"), Shader.PropertyToID("_HairCh3C") },
            { Shader.PropertyToID("_HairCh4A"), Shader.PropertyToID("_HairCh4B"), Shader.PropertyToID("_HairCh4C") },
        };

        // Per-chain anatomical configuration in posed (Head/UpperChest) coordinates:
        // localOffset = (right, up-lerp-head-to-chest, forward) in metres;
        // headWeight = share of Head rotation vs UpperChest rotation (so head turns whip hair cleanly);
        // shoulderSide = -1 left shoulder, +1 right shoulder, 0 spine/nape;
        // freqScale = natural per-section mass/frequency variation so L/R/center never lock into a robotic mirror.
        struct ChainConfig
        {
            public Vector3 localAnchor;     // x = right, y = head->chest blend (0=head, 1=chest), z = forward
            public Vector2 outDirXZ;        // normalized outward normal in chest (right, forward) plane
            public float headRotWeight;     // how much Head yaw/pitch drives this anchor vs UpperChest
            public int shoulderSide;        // -1 = LeftShoulder, +1 = RightShoulder, 0 = none
            public float shoulderBlend;     // how much ipsilateral arm/shoulder pump drives this chain
            public float freqScale;         // natural frequency multiplier
            public float dampingScale;      // damping multiplier (front settles calmly; back flows freely)
            public float inertiaScale;      // relative responsiveness (front kept subtle; back prominent)
            public float verticalScale;     // vertical bounce transfer multiplier
            public float maxScale;          // max displacement cap multiplier
            public float leanScale;         // plumb lean lever multiplier
            public float flareScale;        // dynamic strand fan/flare multiplier
        }

        static readonly ChainConfig[] Configs =
        {
            // 0: Front-Left (drapes over left collarbone / chest: calm & framed face-to-face during walking)
            new ChainConfig
            {
                localAnchor = new Vector3(-0.085f, 0.34f, 0.085f),
                outDirXZ = new Vector2(-0.52f, 0.854f),
                headRotWeight = 0.50f,
                shoulderSide = -1,
                shoulderBlend = 0.06f,
                freqScale = 1.10f,
                dampingScale = 1.45f,
                inertiaScale = 0.35f,
                verticalScale = 0.28f,
                maxScale = 0.48f,
                leanScale = 0.60f,
                flareScale = 0.25f,
            },
            // 1: Front-Right (drapes over right collarbone / chest: calm & framed face-to-face during walking)
            new ChainConfig
            {
                localAnchor = new Vector3(0.085f, 0.34f, 0.085f),
                outDirXZ = new Vector2(0.52f, 0.854f),
                headRotWeight = 0.50f,
                shoulderSide = 1,
                shoulderBlend = 0.06f,
                freqScale = 1.05f,
                dampingScale = 1.45f,
                inertiaScale = 0.33f,
                verticalScale = 0.28f,
                maxScale = 0.48f,
                leanScale = 0.60f,
                flareScale = 0.25f,
            },
            // 2: Back-Left (outer-left back braids/waves behind left scapula: full expressive bounce & wave)
            new ChainConfig
            {
                localAnchor = new Vector3(-0.105f, 0.36f, -0.105f),
                outDirXZ = new Vector2(-0.56f, -0.828f),
                headRotWeight = 0.45f,
                shoulderSide = -1,
                shoulderBlend = 0.24f,
                freqScale = 0.96f,
                dampingScale = 0.96f,
                inertiaScale = 1.02f,
                verticalScale = 1.00f,
                maxScale = 1.00f,
                leanScale = 1.00f,
                flareScale = 1.00f,
            },
            // 3: Back-Center (nape spine mass / center back / ponytail: primary hanging mass, richest swing)
            new ChainConfig
            {
                localAnchor = new Vector3(0.0f, 0.28f, -0.125f),
                outDirXZ = new Vector2(0.0f, -1.0f),
                headRotWeight = 0.65f,
                shoulderSide = 0,
                shoulderBlend = 0.0f,
                freqScale = 0.92f,
                dampingScale = 0.95f,
                inertiaScale = 1.08f,
                verticalScale = 1.00f,
                maxScale = 1.00f,
                leanScale = 1.00f,
                flareScale = 1.00f,
            },
            // 4: Back-Right (outer-right back braids/waves behind right scapula: full expressive bounce & wave)
            new ChainConfig
            {
                localAnchor = new Vector3(0.105f, 0.36f, -0.105f),
                outDirXZ = new Vector2(0.56f, -0.828f),
                headRotWeight = 0.45f,
                shoulderSide = 1,
                shoulderBlend = 0.24f,
                freqScale = 1.00f,
                dampingScale = 0.96f,
                inertiaScale = 1.02f,
                verticalScale = 1.00f,
                maxScale = 1.00f,
                leanScale = 1.00f,
                flareScale = 1.00f,
            },
        };

        // Per-segment scaling along each 3-node chain (0 = upper-mid, 1 = lower-mid, 2 = tip)
        static readonly float[] SegKickScale = { 0.34f, 0.78f, 1.12f };
        static readonly float[] SegRestScale = { 0.22f, 0.60f, 1.00f };
        static readonly float[] SegMaxScale  = { 0.34f, 0.76f, 1.00f };
        static readonly float[] SegDownFloor = { -0.006f, -0.015f, -0.024f };
        static readonly float[] SegArcLen    = { 0.14f, 0.25f, 0.36f };

        struct ChainState
        {
            public Vector3 prevAnchor;
            public Vector3 prevVel;
            public Vector3 s0, s1, s2;   // world-space segment displacements (m)
            public Vector3 v0, v1, v2;   // world-space segment velocities (m/s)
            public float flare;          // dynamic outward/per-strand fan (m), 0 at rest
        }

        Transform _chest, _head, _leftShoulder, _rightShoulder;
        bool _hasBindAxes;
        Vector3 _chestLocalR, _chestLocalU, _chestLocalF;
        Vector3 _headLocalR, _headLocalU, _headLocalF;

        readonly ChainState[] _chains = new ChainState[ChainCount];
        Vector3 _restUpLocal;       // standing chest->head up in character-root local space (survives world turns!)
        Vector3 _prevChestPos;
        Vector3 _offset;            // mean tip offset across the 5 chains (compat for Offset / _HairSway)
        float _styleFreqMult = 1f;  // silky card styles auto-lift slightly; braids/locs stay heavier
        float _styleSpreadMult = 1f;
        int _frames;
        float _nextScan;
        struct HairEntry
        {
            public SkinnedMeshRenderer smr;
            public int ruffShapeIdx;
            public int collarShapeIdx;
            public int hoodShapeIdx;
        }

        readonly List<HairEntry> _hair = new List<HairEntry>();
        MaterialPropertyBlock _mpb;

        /// <summary>The mean tip offset written last (world, m): tests and tools read it.</summary>
        public Vector3 Offset => _offset;

        /// <summary>World-space displacement of a specific chain (0=FL, 1=FR, 2=BL, 3=BC, 4=BR) and segment (0=upper, 1=mid, 2=tip).</summary>
        public Vector3 ChainOffset(int chain, int segment = 2)
        {
            if (chain < 0 || chain >= ChainCount) return Vector3.zero;
            ref var st = ref _chains[chain];
            return segment switch { 0 => st.s0, 1 => st.s1, _ => st.s2 };
        }

        void OnEnable()
        {
            ClearChains();
            _frames = 0;
            _noMotion = true; // re-enabled: last frame's chains are from before it was off (one frame of false motion vectors)
        }

        void OnDisable() => WriteZero();

        void ClearChains()
        {
            for (int c = 0; c < ChainCount; c++)
                _chains[c] = default;
            _offset = Vector3.zero;
        }

        bool Bones()
        {
            if (_chest != null && _head != null) return true;
            var anim = GetComponent<Animator>();
            if (anim == null || anim.avatar == null || !anim.avatar.isHuman) return false;
            _chest = anim.GetBoneTransform(HumanBodyBones.UpperChest);
            if (_chest == null) _chest = anim.GetBoneTransform(HumanBodyBones.Chest);
            _head = anim.GetBoneTransform(HumanBodyBones.Head);
            _leftShoulder = anim.GetBoneTransform(HumanBodyBones.LeftUpperArm) ?? anim.GetBoneTransform(HumanBodyBones.LeftShoulder);
            _rightShoulder = anim.GetBoneTransform(HumanBodyBones.RightUpperArm) ?? anim.GetBoneTransform(HumanBodyBones.RightShoulder);
            BindFrameAxes();
            return _chest != null && _head != null;
        }

        void BindFrameAxes()
        {
            _hasBindAxes = false;
            var body = BodyBind.BodyRenderer(gameObject);
            if (body == null || body.sharedMesh == null || _chest == null || _head == null) return;
            var bind = BodyBind.Of(body);
            int ci = Array.IndexOf(body.bones, _chest);
            int hi = Array.IndexOf(body.bones, _head);
            if (ci < 0 || hi < 0) return;

            var invMeshToBody = bind.meshToBody.inverse;
            var chestM = body.sharedMesh.bindposes[ci] * invMeshToBody;
            _chestLocalR = chestM.MultiplyVector(Vector3.right).normalized;
            _chestLocalU = chestM.MultiplyVector(Vector3.up).normalized;
            _chestLocalF = chestM.MultiplyVector(Vector3.forward).normalized;

            var headM = body.sharedMesh.bindposes[hi] * invMeshToBody;
            _headLocalR = headM.MultiplyVector(Vector3.right).normalized;
            _headLocalU = headM.MultiplyVector(Vector3.up).normalized;
            _headLocalF = headM.MultiplyVector(Vector3.forward).normalized;
            _hasBindAxes = _chestLocalR.sqrMagnitude > 0.5f && _headLocalR.sqrMagnitude > 0.5f;
        }

        void SampleFrames(out Vector3 chestR, out Vector3 chestU, out Vector3 chestF,
                          out Vector3 headR, out Vector3 headU, out Vector3 headF)
        {
            if (_hasBindAxes)
            {
                chestR = _chest.TransformDirection(_chestLocalR).normalized;
                chestU = _chest.TransformDirection(_chestLocalU).normalized;
                chestF = _chest.TransformDirection(_chestLocalF).normalized;
                headR = _head.TransformDirection(_headLocalR).normalized;
                headU = _head.TransformDirection(_headLocalU).normalized;
                headF = _head.TransformDirection(_headLocalF).normalized;
                return;
            }
            // Fallback for synthetic/test rigs without a BodyBind renderer
            chestU = _head.position - _chest.position;
            chestU = chestU.sqrMagnitude > 1e-6f ? chestU.normalized : transform.up;
            Vector3 rawR = (_leftShoulder != null && _rightShoulder != null)
                ? (_rightShoulder.position - _leftShoulder.position)
                : transform.right;
            chestR = Vector3.ProjectOnPlane(rawR, chestU);
            chestR = chestR.sqrMagnitude > 1e-6f ? chestR.normalized : transform.right;
            chestF = Vector3.Cross(chestR, chestU).normalized;
            headR = chestR;
            headU = chestU;
            headF = chestF;
        }

        Vector3 ComputeAnchor(int c, Vector3 chestR, Vector3 chestF, Vector3 headR, Vector3 headF)
        {
            ref readonly var cfg = ref Configs[c];
            Vector3 basePos = Vector3.Lerp(_head.position, _chest.position, cfg.localAnchor.y);
            Vector3 rAxis = Vector3.Lerp(chestR, headR, cfg.headRotWeight).normalized;
            Vector3 fAxis = Vector3.Lerp(chestF, headF, cfg.headRotWeight).normalized;
            Vector3 p = basePos + rAxis * cfg.localAnchor.x + fAxis * cfg.localAnchor.z;

            // Blend a share of the ipsilateral shoulder joint's motion (subtle in front, full counter-drive in back)
            if (cfg.shoulderBlend > 1e-4f)
            {
                if (cfg.shoulderSide < 0 && _leftShoulder != null)
                    p = Vector3.Lerp(p, _leftShoulder.position + fAxis * cfg.localAnchor.z, cfg.shoulderBlend);
                else if (cfg.shoulderSide > 0 && _rightShoulder != null)
                    p = Vector3.Lerp(p, _rightShoulder.position + fAxis * cfg.localAnchor.z, cfg.shoulderBlend);
            }
            return p;
        }

        void ScanHair()
        {
            _hair.Clear();
            bool hasAlphaCards = false;
            bool hasSolidStrands = false;
            foreach (var r in GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (!r.name.StartsWith("Hair:")) continue;
                var mesh = r.sharedMesh;
                _hair.Add(new HairEntry
                {
                    smr = r,
                    ruffShapeIdx = ShapeIndex(mesh, HairClothPush.RuffShape),
                    collarShapeIdx = ShapeIndex(mesh, HairClothPush.CollarShape),
                    hoodShapeIdx = ShapeIndex(mesh, HairClothPush.HoodShape),
                });
                var mats = r.sharedMaterials;
                if (mats == null) continue;
                foreach (var m in mats)
                {
                    if (m == null) continue;
                    if (m.IsKeywordEnabled("_ALPHATEST_ON") && !m.IsKeywordEnabled("_HAIR_BLEND") && !m.IsKeywordEnabled("_SHELL_BLEND"))
                        hasAlphaCards = true;
                    else if (!m.name.Contains("Cap") && !m.name.Contains("Tie"))
                        hasSolidStrands = true;
                }
            }
            // Silky/wavy alpha-card hair (silk press, body wave, sew-in, long curls) is slightly lighter & airier than heavy braids/locs
            bool cardStyle = hasAlphaCards && !hasSolidStrands;
            _styleFreqMult = cardStyle ? 1.12f : 1.00f;
            _styleSpreadMult = cardStyle ? 1.32f : 0.92f;
        }

        // by the clean name, like CharacterBlendshapes (an importer's "Key 1." prefix)
        static int ShapeIndex(Mesh mesh, string shape)
        {
            if (mesh == null) return -1;
            for (int s = 0; s < mesh.blendShapeCount; s++)
                if (CharacterBlendshapes.CleanName(mesh.GetBlendShapeName(s)) == shape) return s;
            return -1;
        }

        /// <summary>0..1 bulk of any thick collar, hood, or fur ruff currently worn under the hair (from HairClothPush blendshapes).</summary>
        float CollarBulk()
        {
            float bulk = 0f;
            for (int i = 0; i < _hair.Count; i++)
            {
                var e = _hair[i];
                if (e.smr == null) continue;
                // the mesh may have been swapped since the scan (a fitted or mirrored copy): an index past its shapes reads nothing
                int count = e.smr.sharedMesh != null ? e.smr.sharedMesh.blendShapeCount : 0;
                if (e.ruffShapeIdx >= count || e.collarShapeIdx >= count || e.hoodShapeIdx >= count) continue;
                if (e.ruffShapeIdx >= 0) bulk = Mathf.Max(bulk, e.smr.GetBlendShapeWeight(e.ruffShapeIdx) * 0.01f);
                if (e.collarShapeIdx >= 0) bulk = Mathf.Max(bulk, e.smr.GetBlendShapeWeight(e.collarShapeIdx) * 0.006f);
                if (e.hoodShapeIdx >= 0) bulk = Mathf.Max(bulk, e.smr.GetBlendShapeWeight(e.hoodShapeIdx) * 0.006f);
            }
            return Mathf.Clamp01(bulk);
        }

        // The game's frame: strand hair steps at the rate its distance level calls for (HairStrandLod.SimEvery); Step(dt) from filming
        // tools (MotionPreview) steps it every call.
        void LateUpdate() => StepCore(Time.deltaTime, 0);

        /// <summary>Start over from rest (a cut, a new pose to film from). The standing angle is measured again on the next step.</summary>
        public void ResetState()
        {
            ClearChains();
            _frames = 0;
            _nextScan = 0f;
            _noMotion = true;
            if (TryGetComponent<HairStrandRenderer>(out var strands) && strands.IsStrandEngineActive)
                strands.ResetPhysicsState();
        }

        /// <summary>Advance the multi-chain physics by <paramref name="dt"/> seconds from the bones' pose now and write to the hair.
        /// LateUpdate calls this every frame; offline filming tools (MotionPreview) call it per frame.</summary>
        public void Step(float dt) => StepCore(dt, 1);

        /// <summary>As <see cref="Step(float)"/>, with the strand hair's physics stepping only every <paramref name="simEvery"/>-th call
        /// and carried with the head in between (look-dev: MotionPreview <c>-motionSimEvery</c> films the off-screen rate up close);
        /// <paramref name="strandSubsteps"/>: of each strand step (1..3; the far levels' fewer substeps, MotionPreview <c>-motionSimSubsteps</c>);
        /// <paramref name="guideStride"/>: every n-th strand guide simulated, the rest following (MotionPreview <c>-motionSimGuides</c>).</summary>
        public void Step(float dt, int simEvery, int strandSubsteps = HairStrandSim.DefaultSubsteps, int guideStride = 1) => StepCore(dt, Mathf.Max(1, simEvery), strandSubsteps, guideStride);

        /// <summary>simEvery 0 = by the strand hair's distance level (the game's frame), 1 = a step every call, n = every n-th call.</summary>
        void StepCore(float dt, int simEvery, int strandSubsteps = HairStrandSim.DefaultSubsteps, int guideStride = 1)
        {
            if (TryGetComponent<HairStrandRenderer>(out var strands) && strands.IsStrandEngineActive)
            {
                if (simEvery <= 0) strands.StepPhysicsByLevel(dt);
                else if (simEvery == 1 && strandSubsteps >= HairStrandSim.DefaultSubsteps && guideStride <= 1) strands.StepPhysics(dt);
                else strands.StepPhysicsAtRate(dt, simEvery, strandSubsteps, guideStride);
            }
            if (!Bones()) return;
            if (Time.unscaledTime >= _nextScan || _hair.Count == 0)
            {
                _nextScan = Time.unscaledTime + 0.5f;
                ScanHair();
            }
            if (_hair.Count == 0) return;

            SampleFrames(out var chestR, out var chestU, out var chestF, out var headR, out var headU, out var headF);
            // Kinematic neck-extension clearance: during forward-leaning runs/sprints where Head looks ahead while UpperChest pitches
            // forward, linear blend skinning across Head -> UpperChest chord-shortens back hair into the C7/T1 hump, shirt collar, or
            // fur puffer ruff. Strictly 0 when standing upright; scales up smoothly when a thick fur ruff/collar is worn.
            float neckExt = Mathf.Max(0f, Vector3.Dot(headU, -chestF) - 0.04f);
            float torsoFwdLean = Mathf.Max(0f, Vector3.Dot(Vector3.up, -chestF) - 0.08f);
            float ruffBoost = 1f + 0.65f * CollarBulk();
            float napeClear = Mathf.Clamp((neckExt * 0.062f + torsoFwdLean * 0.042f) * ruffBoost, 0f, 0.044f * ruffBoost);
            float headSpan = Mathf.Max(0.10f, Vector3.Dot(_head.position - _chest.position, chestU));

            Vector3 up = (_head.position - _chest.position);
            up = up.sqrMagnitude > 1e-6f ? up.normalized : chestU;
            Vector3 chestPos = _chest.position;

            if (_frames < 2 || dt <= 1e-5f)
            {
                if (_frames == 0) _restUpLocal = transform.InverseTransformDirection(up).normalized;
                for (int c = 0; c < ChainCount; c++)
                {
                    Vector3 anchor = ComputeAnchor(c, chestR, chestF, headR, headF);
                    _chains[c].prevVel = _frames == 0 ? Vector3.zero : (dt > 1e-5f ? (anchor - _chains[c].prevAnchor) / dt : _chains[c].prevVel);
                    _chains[c].prevAnchor = anchor;
                }
                _prevChestPos = chestPos;
                _frames++;
                WriteChains(chestR, chestF, napeClear, headSpan, true);
                return;
            }

            if ((chestPos - _prevChestPos).sqrMagnitude > Teleport * Teleport)
            {
                // Cut or teleport: restart without a jolt
                ClearChains();
                _noMotion = true;
                for (int c = 0; c < ChainCount; c++)
                    _chains[c].prevAnchor = ComputeAnchor(c, chestR, chestF, headR, headF);
                _prevChestPos = chestPos;
                _frames = 1;
                WriteChains(chestR, chestF, napeClear, headSpan, true);
                return;
            }

            float stepDt = Mathf.Min(dt, 0.05f);
            Vector3 chestVel = (chestPos - _prevChestPos) / dt;
            _prevChestPos = chestPos;

            // World-space horizontal air drag (streams hair smoothly behind a running character; zero when stationary)
            Vector3 horizVel = new Vector3(chestVel.x, 0f, chestVel.z);
            Vector3 dragTarget = -airDrag * Vector3.ClampMagnitude(horizVel, 8f);
            dragTarget = Vector3.ClampMagnitude(dragTarget, maxOffset * 0.55f);

            // Gravity-plumb rest target when the torso tilts from standing (evaluated in current facing orientation)
            Vector3 restUpWorld = transform.TransformDirection(_restUpLocal).normalized;
            Vector3 plumbRest = lean * (up - restUpWorld);
            plumbRest.y = 0f;

            int substeps = Mathf.Clamp(Mathf.CeilToInt(stepDt / MaxSubstepDt), 1, 12);
            float h = stepDt / substeps;
            float baseFreq = Mathf.Max(0.15f, frequency) * _styleFreqMult;
            float baseDamp = Mathf.Clamp(damping, 0.05f, 1f);

            Vector3 tipSum = Vector3.zero;
            for (int c = 0; c < ChainCount; c++)
            {
                ref readonly var cfg = ref Configs[c];
                ref var st = ref _chains[c];

                Vector3 anchor = ComputeAnchor(c, chestR, chestF, headR, headF);
                Vector3 v = (anchor - st.prevAnchor) / dt;
                // Frame-rate-independent velocity impulse (integral of anchor acceleration)
                Vector3 kick = v - st.prevVel;
                st.prevAnchor = anchor;
                st.prevVel = v;

                if (kick.sqrMagnitude > MaxKick * MaxKick) kick = kick.normalized * MaxKick;
                kick.y *= verticalBounce * cfg.verticalScale;

                Vector3 outDir = (cfg.outDirXZ.x * chestR + cfg.outDirXZ.y * chestF).normalized;

                // Apply scaled inertial kick along the 3 coupled segments (root-adjacent moves less, tip lags most)
                float gain = inertia * cfg.inertiaScale;
                st.v0 -= (gain * SegKickScale[0]) * kick;
                st.v1 -= (gain * SegKickScale[1]) * kick;
                st.v2 -= (gain * SegKickScale[2]) * kick;

                // Per-chain rest target: plumb tilt + aerodynamic drag (calmer in front, full in back)
                Vector3 restTip = plumbRest * cfg.leanScale + dragTarget * cfg.maxScale;
                Vector3 r0 = restTip * SegRestScale[0];
                Vector3 r1 = restTip * SegRestScale[1];
                Vector3 r2 = restTip * SegRestScale[2];

                // Coupled 3-segment angular frequencies (stiffer near root, softer at tip -> real root-to-tip S-curve wave)
                float w = 2f * Mathf.PI * baseFreq * cfg.freqScale;
                float chainDamp = Mathf.Clamp(baseDamp * cfg.dampingScale, 0.08f, 0.96f);
                float w0 = 1.65f * w;
                float w1Link = 1.38f * w, w1Grav = 0.78f * w;
                float w2Link = 1.08f * w, w2Grav = 0.68f * w;

                float k0 = w0 * w0, c0 = 2f * Mathf.Clamp(chainDamp * 1.15f, 0.20f, 0.98f) * w0;
                float k1L = w1Link * w1Link, c1L = 2f * Mathf.Clamp(chainDamp * 1.02f, 0.18f, 0.96f) * w1Link;
                float k1G = w1Grav * w1Grav, c1G = 2f * Mathf.Clamp(chainDamp * 0.65f, 0.12f, 0.90f) * w1Grav;
                float k2L = w2Link * w2Link, c2L = 2f * Mathf.Clamp(chainDamp * 0.90f, 0.16f, 0.94f) * w2Link;
                float k2G = w2Grav * w2Grav, c2G = 2f * Mathf.Clamp(chainDamp * 0.60f, 0.12f, 0.88f) * w2Grav;

                float chainMax = maxOffset * cfg.maxScale;
                float loftGain = cfg.verticalScale;

                for (int i = 0; i < substeps; i++)
                {
                    Vector3 e0 = st.s0 - r0;
                    Vector3 e1 = (st.s1 - r1) - e0;
                    Vector3 e2 = (st.s2 - r2) - (st.s1 - r1);

                    // Force transmitted between consecutive links (with light upward reaction so lower mass pulls parent naturally)
                    Vector3 f01 = k1L * e1 + c1L * (st.v1 - st.v0);
                    Vector3 f12 = k2L * e2 + c2L * (st.v2 - st.v1);

                    Vector3 a0 = -k0 * e0 - c0 * st.v0 + 0.18f * f01;
                    Vector3 a1 = -f01 - k1G * (st.s1 - r1) - c1G * st.v1 + 0.15f * f12;
                    Vector3 a2 = -f12 - k2G * (st.s2 - r2) - c2G * st.v2;

                    // Stride-rebound outward loft: upward hair bounce naturally lifts slightly outward off the back/shoulders
                    if (st.s1.y > 0.002f) a1 += outDir * (st.s1.y * 16f * loftGain);
                    if (st.s2.y > 0.002f) a2 += outDir * (st.s2.y * 26f * loftGain);

                    // Symplectic Euler integration (unconditionally stable at 180 Hz)
                    st.v0 += a0 * h; st.s0 += st.v0 * h;
                    st.v1 += a1 * h; st.s1 += st.v1 * h;
                    st.v2 += a2 * h; st.s2 += st.v2 * h;

                    // Per-segment torso keep-out & shoulder floor (prevents inward torso/puffer/collarbone penetration)
                    ConstrainSegment(ref st.s0, ref st.v0, outDir, chainMax * SegMaxScale[0], SegDownFloor[0] * cfg.maxScale);
                    ConstrainSegment(ref st.s1, ref st.v1, outDir, chainMax * SegMaxScale[1], SegDownFloor[1] * cfg.maxScale);
                    ConstrainSegment(ref st.s2, ref st.v2, outDir, chainMax * SegMaxScale[2], SegDownFloor[2] * cfg.maxScale);

                    // Consecutive-segment stretch guard (XPBD-style relative distance clamp prevents sharp kinks)
                    float maxLink = chainMax * 0.58f;
                    ClampLink(st.s0, ref st.s1, ref st.v1, maxLink);
                    ClampLink(st.s1, ref st.s2, ref st.v2, maxLink);
                }

                // Dynamic outward strand flare from instantaneous bounce & tip speed (strictly 0 at rest)
                float dynSpeed = st.v2.magnitude;
                float bounceUp = Mathf.Max(0f, st.s2.y);
                float targetFlare = Mathf.Clamp((dynSpeed * 0.0065f + bounceUp * 0.28f) * cfg.flareScale, 0f, chainMax * 0.19f);
                st.flare = Mathf.Lerp(st.flare, targetFlare, 1f - Mathf.Exp(-14f * stepDt));
                if (st.flare < 1e-4f && dynSpeed < 1e-3f) st.flare = 0f;

                tipSum += st.s2;
            }

            _offset = tipSum * (1f / ChainCount);
            if (_offset.magnitude > maxOffset) _offset = _offset.normalized * maxOffset;

            WriteChains(chestR, chestF, napeClear, headSpan, true);
        }

        static void ConstrainSegment(ref Vector3 s, ref Vector3 v, Vector3 outDir, float maxDist, float minY)
        {
            // Keep-out against torso plane: allow tangential glide & outward lift, block inward penetration
            float inward = Vector3.Dot(s, outDir);
            if (inward < 0f)
            {
                s -= outDir * inward;
                float vin = Vector3.Dot(v, outDir);
                if (vin < 0f) v -= outDir * (vin * 1.05f);
            }

            // Shoulder/collarbone vertical shelf: downward hair bounce cannot sink deeply into shoulders;
            // slight outward splay redirects vertical landing energy naturally
            if (s.y < minY)
            {
                float over = minY - s.y;
                s.y = minY;
                s += outDir * (over * 0.25f);
                if (v.y < 0f) v.y *= -0.10f;
            }

            // Hard safety radius clamp
            float sq = s.sqrMagnitude;
            if (sq > maxDist * maxDist)
            {
                s *= maxDist / Mathf.Sqrt(sq);
                v *= 0.65f;
            }
        }

        static void ClampLink(Vector3 parent, ref Vector3 child, ref Vector3 childVel, float maxDelta)
        {
            Vector3 d = child - parent;
            float sq = d.sqrMagnitude;
            if (sq > maxDelta * maxDelta)
            {
                float len = Mathf.Sqrt(sq);
                Vector3 dir = d / len;
                child = parent + dir * maxDelta;
                float vOut = Vector3.Dot(childVel, dir);
                if (vOut > 0f) childVel -= dir * (vOut * 0.5f);
            }
        }

        static Vector3 WithPendulumArc(Vector3 s, float segLen)
        {
            // Swinging sideways along an arc lifts the hanging strand slightly upward rather than stretching it downward
            float horizSq = s.x * s.x + s.z * s.z;
            float arcLift = Mathf.Min(0.42f * horizSq / Mathf.Max(0.08f, segLen), 0.018f);
            return new Vector3(s.x, s.y + arcLift, s.z);
        }

        void WriteChains(Vector3 chestR, Vector3 chestF, float napeClear, float headSpan, bool on)
        {
            if (_hair.Count == 0 || _chest == null || _head == null) return;
            _mpb ??= new MaterialPropertyBlock();

            var swayVec = new Vector4(_offset.x, _offset.y, _offset.z, on ? 1f : 0f);
            var axisVec = new Vector4(_chest.position.x, _chest.position.y, _chest.position.z, _head.position.y);
            var frameX = new Vector4(chestR.x, chestR.y, chestR.z, Mathf.Clamp01(strandSpread * _styleSpreadMult));
            var frameZ = new Vector4(chestF.x, chestF.y, chestF.z, on ? napeClear : 0f);

            foreach (var entry in _hair)
            {
                var r = entry.smr;
                if (r == null) continue;
                r.GetPropertyBlock(_mpb);
                bool fresh = KeepLastFrame(_mpb, _noMotion);
                _mpb.SetVector(SwayId, swayVec);
                _mpb.SetVector(AxisId, axisVec);
                _mpb.SetVector(FrameXId, frameX);
                _mpb.SetVector(FrameZId, frameZ);
                for (int c = 0; c < ChainCount; c++)
                {
                    ref var st = ref _chains[c];
                    Vector3 a = on ? WithPendulumArc(st.s0, SegArcLen[0]) : Vector3.zero;
                    Vector3 b = on ? WithPendulumArc(st.s1, SegArcLen[1]) : Vector3.zero;
                    Vector3 tip = on ? WithPendulumArc(st.s2, SegArcLen[2]) : Vector3.zero;
                    _mpb.SetVector(ChainIds[c, 0], new Vector4(a.x, a.y, a.z, c == 0 ? headSpan : 0f));
                    _mpb.SetVector(ChainIds[c, 1], new Vector4(b.x, b.y, b.z, 0f));
                    _mpb.SetVector(ChainIds[c, 2], new Vector4(tip.x, tip.y, tip.z, on ? st.flare : 0f));
                }
                if (fresh) CopyToPrev(_mpb);
                r.SetPropertyBlock(_mpb);
            }
            _noMotion = false;
        }

        /// <summary>Before this frame's sway values go into a hair renderer's block: copies the ones it holds (last frame's) to the
        /// *Prev properties the MotionVectors pass reads. True = nothing to copy (a block that never had them) or a fresh start
        /// (<paramref name="startOver">): call <see cref="CopyToPrev"/> after the write instead (no motion this frame).</summary>
        static bool KeepLastFrame(MaterialPropertyBlock mpb, bool startOver)
        {
            if (startOver || !mpb.HasVector(SwayId)) return true;
            CopyToPrev(mpb);
            return false;
        }

        static void CopyToPrev(MaterialPropertyBlock mpb)
        {
            mpb.SetVector(SwayPrevId, mpb.GetVector(SwayId));
            mpb.SetVector(AxisPrevId, mpb.GetVector(AxisId));
            mpb.SetVector(FrameXPrevId, mpb.GetVector(FrameXId));
            mpb.SetVector(FrameZPrevId, mpb.GetVector(FrameZId));
            for (int c = 0; c < ChainCount; c++)
                for (int s = 0; s < SegmentCount; s++)
                    mpb.SetVector(ChainPrevIds[c, s], mpb.GetVector(ChainIds[c, s]));
        }

        void WriteZero()
        {
            _offset = Vector3.zero;
            if (_hair.Count == 0) return;
            _mpb ??= new MaterialPropertyBlock();
            foreach (var entry in _hair)
            {
                var r = entry.smr;
                if (r == null) continue;
                r.GetPropertyBlock(_mpb);
                _mpb.SetVector(SwayId, Vector4.zero);
                _mpb.SetVector(FrameXId, Vector4.zero);
                _mpb.SetVector(FrameZId, Vector4.zero);
                for (int c = 0; c < ChainCount; c++)
                    for (int s = 0; s < SegmentCount; s++)
                        _mpb.SetVector(ChainIds[c, s], Vector4.zero);
                CopyToPrev(_mpb);   // sway off and nothing written after it (OnDisable): no motion from the sway from here on
                r.SetPropertyBlock(_mpb);
            }
        }
    }
}
