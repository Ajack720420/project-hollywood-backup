using System;
using System.Collections.Generic;
using SlopCreator.Characters;
using UnityEngine;

namespace SlopCreator.LipSync
{
    /// <summary>
    /// What a game's face animation needs from a creator character (2026-12-07, work/anim_ready/STATUS.md). On every body prefab and
    /// every baked prefab; runs after the Animator, its IK and a pose copy (Hollywood's CreatorSurvivor, 32000), before
    /// <see cref="LipSyncPlayer"/> (32050).
    /// <list type="bullet">
    /// <item><b>Eye bones become eye-look shapes.</b> Humanoid look-at IK (SetLookAtWeight with eyes), eye muscle curves, a pose copy or a
    /// script turn the LeftEye / RightEye bones. Turned as bones the eyeballs swing about the bones' heads, which sit 4-6 mm off the
    /// eyeballs' centres (and the face sliders move the eyeballs another 0-6 mm): the eye slides in its socket and the lids stay
    /// put. Here each bone's turn is read off, the bone is put back where it was bound, and the turn is shown with the eyeLook shapes
    /// (the eyeballs turn about their own centres and the lids follow, as with <see cref="FaceLife"/>'s gaze), through the
    /// <see cref="LipSyncPlayer"/> (the face's only writer: a layer here). A turn past the shapes' range (~12-15 degrees) is put on
    /// the bone again, turned about the eyeball's own centre (where the shapes have it now). The bone gets back what the game
    /// gave it at the start of the next frame (<see cref="Update"/>), so whoever turns it sees their own value.</item>
    /// <item><b>Face clips move every part.</b> An Animator / Timeline clip with blendshape curves animates the renderer its curves
    /// name (the Body). The teeth, tongue, eyes, brows, lashes and beard carry the same ARKit and Anim* shapes and must move with
    /// it (<see cref="CharacterBlendshapes"/> does that for everything set through it): what the Body shows of those shapes is
    /// copied to them whenever it changes, and the lid-aperture sliders fade with the Body's blink.</item>
    /// </list>
    /// </summary>
    [DefaultExecutionOrder(ExecutionOrder), DisallowMultipleComponent]
    public sealed class FaceRig : MonoBehaviour, IFaceLayer
    {
        /// <summary>After CreatorSurvivor (32000), before LipSyncPlayer (32050) and CharacterRig (32060).</summary>
        public const int ExecutionOrder = 32040;

        /// <summary>Look-dev / comparisons: false = the eye bones turn the eyeballs as bound and face clips move only the Body (the
        /// old behaviour).</summary>
        public static bool Enabled = true;

        [Tooltip("Show eye-bone turns (look-at IK, eye curves) with the eye-look shapes: eyeballs turn about their own centres, lids follow.")]
        public bool eyeBonesToShapes = true;
        [Tooltip("Copy face-clip blendshape curves (ARKit, Anim*) from the Body to the teeth, tongue, eyes, brows, lashes and beard.")]
        public bool syncFaceParts = true;

        /// <summary>Seconds without an eye-bone turn after which the layer leaves the player (a player with no layer and no line
        /// costs nothing).</summary>
        public const float QuietSeconds = 1f;

        /// <summary>The 52 ARKit shapes (lip sync, face capture).</summary>
        public static readonly HashSet<string> ArkitShapes = new HashSet<string>(StringComparer.Ordinal)
        {
            "browDownLeft", "browDownRight", "browInnerUp", "browOuterUpLeft", "browOuterUpRight",
            "cheekPuff", "cheekSquintLeft", "cheekSquintRight",
            "eyeBlinkLeft", "eyeBlinkRight", "eyeLookDownLeft", "eyeLookDownRight",
            "eyeLookInLeft", "eyeLookInRight", "eyeLookOutLeft", "eyeLookOutRight",
            "eyeLookUpLeft", "eyeLookUpRight", "eyeSquintLeft", "eyeSquintRight",
            "eyeWideLeft", "eyeWideRight",
            "jawForward", "jawLeft", "jawOpen", "jawRight",
            "mouthClose", "mouthDimpleLeft", "mouthDimpleRight", "mouthFrownLeft", "mouthFrownRight",
            "mouthFunnel", "mouthLeft", "mouthLowerDownLeft", "mouthLowerDownRight",
            "mouthPressLeft", "mouthPressRight", "mouthPucker", "mouthRight",
            "mouthRollLower", "mouthRollUpper", "mouthShrugLower", "mouthShrugUpper",
            "mouthSmileLeft", "mouthSmileRight", "mouthStretchLeft", "mouthStretchRight",
            "mouthUpperUpLeft", "mouthUpperUpRight",
            "noseSneerLeft", "noseSneerRight", "tongueOut",
        };

        /// <summary>Shapes face animation drives (kept by Bake Prefab, synced to the parts here): ARKit, and the Anim* emotion presets.</summary>
        public static bool IsFaceAnimationShape(string cleanName, bool withExpressions = true) =>
            ArkitShapes.Contains(cleanName) || (withExpressions && cleanName.StartsWith("Anim", StringComparison.Ordinal));

        // the eyeLook shapes in FaceLife's order (per eye: In, Out, Up, Down)
        static readonly string[] LookShapes =
        {
            "eyeLookInLeft", "eyeLookOutLeft", "eyeLookUpLeft", "eyeLookDownLeft",
            "eyeLookInRight", "eyeLookOutRight", "eyeLookUpRight", "eyeLookDownRight",
        };

        CharacterBlendshapes _shapes;
        LipSyncPlayer _player;
        bool _layered;
        float _quietTime;

        // CharacterRig.Ensure (CharacterRecipeApplier.Apply) adds this rig too: the Characters assembly cannot name it
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void RegisterFactory() => CharacterRig.FaceRigFactory = AddTo;
#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
        static void RegisterInEditor() => CharacterRig.FaceRigFactory = AddTo;
#endif

        static void AddTo(GameObject character)
        {
            if (character != null && !character.TryGetComponent<FaceRig>(out _)) character.AddComponent<FaceRig>();
        }

        void OnEnable()
        {
            _eyesBound = false;
            _syncVersion = -1;
        }

        void OnDisable()
        {
            RestoreEyes();
            _gaze[0] = _gaze[1] = Vector2.zero;
            _hasGaze = false;
            if (_layered && _player) _player.RemoveLayer(this);
            _layered = false;
            if (_shapes) _shapes.Changed -= OnShapesChanged;
            _subscribed = false;
        }

        /// <summary>Give the eye bones back what the game gave them last frame, unless something turned them since (an Update
        /// before this one): the Animator and pose copies then write over it, and <see cref="LateUpdate"/> reads the game's value.</summary>
        void Update()
        {
            if (_eyesWritten) RestoreEyes();
        }

        void LateUpdate() => FinishPose();

        /// <summary>This frame's face from the pose the skeleton has now: parts synced to the Body, eye-bone turns into shapes.
        /// LateUpdate calls it; editor batch renders (no LateUpdate) call it after posing, then <see cref="LipSyncPlayer.EndBlend()"/>
        /// / <see cref="LipSyncPlayer.ApplyHead"/> as usual.</summary>
        public void FinishPose()
        {
            if (!Enabled)
            {
                if (_eyesWritten) RestoreEyes();
                SetGaze(Vector2.zero, Vector2.zero);
                return;
            }
            if (syncFaceParts) SyncParts();
            if (eyeBonesToShapes) EyeBones();
            else if (_eyesWritten)
            {
                RestoreEyes();
                SetGaze(Vector2.zero, Vector2.zero);
            }
        }

        // ================================================================== face clips -> parts

        struct Sync
        {
            public int bodyIndex;
            public float last;
            public SkinnedMeshRenderer[] renderers;
            public int[] indices;
            public bool blink;
        }

        readonly List<Sync> _sync = new List<Sync>();
        SkinnedMeshRenderer _body;
        Mesh _bodyMesh;
        int _syncVersion = -1;
        int _blinkLeft = -1, _blinkRight = -1;   // the Body's shape indices
        bool _subscribed, _apertureDirty;

        /// <summary>How many face shapes are copied from the Body (QA).</summary>
        public int SyncedShapeCount
        {
            get
            {
                if (EnsureShapes() && (_syncVersion != _shapes.BuildVersion || _body == null || _body.sharedMesh != _bodyMesh)) BuildSync();
                return _sync.Count;
            }
        }

        bool EnsureShapes()
        {
            if (!_shapes && !TryGetComponent(out _shapes)) return false;
            if (!_subscribed)
            {
                _shapes.Changed += OnShapesChanged;
                _subscribed = true;
            }
            return true;
        }

        void OnShapesChanged(string name)
        {
            if (name == null || CharacterBlendshapes.LidAperture.Contains(name)) _apertureDirty = true;
        }

        void SyncParts()
        {
            if (!EnsureShapes()) return;
            if (_syncVersion != _shapes.BuildVersion || _body == null || _body.sharedMesh != _bodyMesh) BuildSync();
            if (_body == null) return;
            bool blinkChanged = false;
            for (int i = 0; i < _sync.Count; i++)
            {
                var s = _sync[i];
                float w = _body.GetBlendShapeWeight(s.bodyIndex);
                if (w == s.last) continue;
                s.last = w;
                _sync[i] = s;
                for (int k = 0; k < s.renderers.Length; k++)
                {
                    var r = s.renderers[k];
                    if (r && s.indices[k] < r.sharedMesh.blendShapeCount) r.SetBlendShapeWeight(s.indices[k], w);
                }
                if (s.blink) blinkChanged = true;
            }
            if ((blinkChanged || _apertureDirty) && _blinkLeft >= 0 && _blinkRight >= 0)
            {
                // the Body's lids are what a clip or the player shows: the lid sliders fade with that blink
                _apertureDirty = false;
                _shapes.ApplyLidAperture(_body.GetBlendShapeWeight(_blinkLeft) / 100f, _body.GetBlendShapeWeight(_blinkRight) / 100f);
            }
        }

        void BuildSync()
        {
            _sync.Clear();
            _blinkLeft = _blinkRight = -1;
            _syncVersion = _shapes.BuildVersion;
            _body = BodyBind.BodyRenderer(gameObject);
            _bodyMesh = _body ? _body.sharedMesh : null;
            if (_bodyMesh == null) return;
            var parts = new List<(SkinnedMeshRenderer r, Dictionary<string, int> names)>();
            foreach (var smr in GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (smr == _body || smr.sharedMesh == null || smr.sharedMesh.blendShapeCount == 0) continue;
                var names = new Dictionary<string, int>(StringComparer.Ordinal);
                var m = smr.sharedMesh;
                for (int i = 0; i < m.blendShapeCount; i++)
                {
                    var n = CharacterBlendshapes.CleanName(m.GetBlendShapeName(i));
                    if (IsFaceAnimationShape(n) && !names.ContainsKey(n)) names[n] = i;
                }
                if (names.Count > 0) parts.Add((smr, names));
            }
            var rs = new List<SkinnedMeshRenderer>();
            var ix = new List<int>();
            for (int i = 0; i < _bodyMesh.blendShapeCount; i++)
            {
                var n = CharacterBlendshapes.CleanName(_bodyMesh.GetBlendShapeName(i));
                if (!IsFaceAnimationShape(n)) continue;
                if (n == "eyeBlinkLeft") _blinkLeft = i;
                else if (n == "eyeBlinkRight") _blinkRight = i;
                rs.Clear();
                ix.Clear();
                foreach (var (r, names) in parts)
                    if (names.TryGetValue(n, out int k))
                    {
                        rs.Add(r);
                        ix.Add(k);
                    }
                if (rs.Count == 0) continue;
                _sync.Add(new Sync
                {
                    bodyIndex = i,
                    last = float.NaN,
                    renderers = rs.ToArray(),
                    indices = ix.ToArray(),
                    blink = n.StartsWith("eyeBlink", StringComparison.Ordinal),
                });
            }
            _apertureDirty = true;
        }

        // ================================================================== eye bones -> eye-look shapes

        sealed class EyeModel
        {
            public readonly float[] degrees = new float[8];            // per look shape at 1 (LookShapes order)
            public readonly Vector3[] centre = new Vector3[2];         // eyeball centre, eye-bone local space, bind
            public readonly int[][] shapeIndex = new int[2][];         // shapes that move that eye's centre
            public readonly Vector3[][] shapeShift = new Vector3[2][]; // its centre's move at the shape's last frame (eye-bone local)
            public readonly float[][] shapeFrameWeight = new float[2][];
            public bool ok;
        }

        static readonly Dictionary<Mesh, EyeModel> Models = new Dictionary<Mesh, EyeModel>();

        readonly Transform[] _eye = new Transform[2];
        readonly Quaternion[] _restRot = new Quaternion[2];
        readonly Vector3[] _restPos = new Vector3[2];
        readonly Quaternion[] _inputRot = new Quaternion[2], _writtenRot = new Quaternion[2];
        readonly Vector3[] _inputPos = new Vector3[2], _writtenPos = new Vector3[2];
        readonly Vector3[] _rightP = new Vector3[2], _upP = new Vector3[2], _fwdP = new Vector3[2];   // character axes, eye's parent frame
        readonly Vector2[] _gaze = new Vector2[2];
        readonly Vector2[] _remainder = new Vector2[2];   // degrees put on the bone (QA)
        readonly bool[] _wroteEye = new bool[2];
        SkinnedMeshRenderer _eyesRenderer;
        int[] _eyeBoneIndex = new int[2];                 // index of each eye bone in the Eyes renderer
        EyeModel _model;
        bool _eyesBound, _eyesOk, _eyesWritten, _hasGaze;

        /// <summary>QA: this frame's eye-bone turn shown as eyeLook amounts (x + = toward the character's right, y + = up).</summary>
        public Vector2 GazeLeft => _gaze[0];
        public Vector2 GazeRight => _gaze[1];
        /// <summary>QA: degrees past the shapes' range turned on the bone about the eyeball centre (yaw, pitch).</summary>
        public Vector2 RemainderLeft => _remainder[0];
        public Vector2 RemainderRight => _remainder[1];
        /// <summary>QA: false when the eye bones, their bind poses or the Eyes mesh were not found (nothing is changed then).</summary>
        public bool EyesReady
        {
            get
            {
                BindEyes();
                return _eyesOk;
            }
        }

        /// <summary>QA: the eyeball centre of one eye (0 = left) in world space, as the shapes have it now.</summary>
        public Vector3 EyeCentreWorld(int eye)
        {
            BindEyes();
            if (!_eyesOk) return Vector3.zero;
            var parent = _eye[eye].parent;
            var c = CentreInParent(eye);
            return parent ? parent.TransformPoint(c) : c;
        }

        /// <summary>QA: degrees one eyeLook shape turns its eyeball at 1 (FaceLife's order: In, Out, Up, Down; left then right).</summary>
        public float LookDegrees(int index)
        {
            BindEyes();
            return _eyesOk ? _model.degrees[index] : 0f;
        }

        void EyeBones()
        {
            BindEyes();
            if (!_eyesOk) return;
            if (_eyesRenderer && _eyesRenderer.sharedMesh != null && (!Models.TryGetValue(_eyesRenderer.sharedMesh, out var m) || m != _model))
            {
                // the Eyes mesh was swapped (personal face, anime face): measure the copy
                _eyesBound = false;
                BindEyes();
                if (!_eyesOk) return;
            }
            if (_eyesWritten) RestoreEyes();   // Update did not run (editor batch): the game's value comes back first
            var gl = Vector2.zero;
            var gr = Vector2.zero;
            for (int e = 0; e < 2; e++)
            {
                var t = _eye[e];
                _inputRot[e] = t.localRotation;
                _inputPos[e] = t.localPosition;
                var units = ToUnits(e, t.localRotation * Quaternion.Inverse(_restRot[e]), out var remainder);
                if (e == 0) gl = units;
                else gr = units;
                _remainder[e] = remainder;
                if (units == Vector2.zero && remainder == Vector2.zero) continue;   // not turned: the bone stays as it is
                // the eye bone where it was bound, plus what the shapes cannot show turned about the eyeball's centre
                Quaternion rot = _restRot[e];
                Vector3 pos = _restPos[e];
                if (remainder != Vector2.zero)
                {
                    var turn = Quaternion.AngleAxis(remainder.x, _upP[e]) * Quaternion.AngleAxis(-remainder.y, _rightP[e]);
                    var c = CentreInParent(e);
                    rot = turn * rot;
                    pos = c + turn * (pos - c);
                }
                t.localRotation = rot;
                t.localPosition = pos;
                _writtenRot[e] = t.localRotation;
                _writtenPos[e] = t.localPosition;
                _wroteEye[e] = true;
                _eyesWritten = true;
            }
            SetGaze(gl, gr);
        }

        /// <summary>The eye bones get back what the game gave them, if nothing turned them since this rig did.</summary>
        void RestoreEyes()
        {
            if (!_eyesWritten) return;
            _eyesWritten = false;
            for (int e = 0; e < 2; e++)
            {
                var t = _eye[e];
                if (!t || !_wroteEye[e]) continue;
                _wroteEye[e] = false;
                if (!Same(t.localRotation, _writtenRot[e]) || t.localPosition != _writtenPos[e]) continue;   // turned since: theirs
                t.localRotation = _inputRot[e];
                t.localPosition = _inputPos[e];
            }
        }

        static bool Same(Quaternion a, Quaternion b) => a.x == b.x && a.y == b.y && a.z == b.z && a.w == b.w;

        /// <summary>A turn of an eye bone (its parent's frame, from the bind pose) as eyeLook amounts, clamped to the shapes' range;
        /// the rest in degrees (yaw + = right, pitch + = up).</summary>
        Vector2 ToUnits(int e, Quaternion turn, out Vector2 remainder)
        {
            remainder = Vector2.zero;
            var dir = turn * _fwdP[e];
            float x = Vector3.Dot(dir, _rightP[e]), y = Vector3.Dot(dir, _upP[e]), z = Vector3.Dot(dir, _fwdP[e]);
            float yaw = Mathf.Atan2(x, z) * Mathf.Rad2Deg;
            float pitch = Mathf.Atan2(y, Mathf.Sqrt(x * x + z * z)) * Mathf.Rad2Deg;
            if (Mathf.Abs(yaw) < 1e-3f && Mathf.Abs(pitch) < 1e-3f) return Vector2.zero;
            var d = _model.degrees;
            int o = e * 4;
            // left eye: looking right = In, left = Out; right eye: looking right = Out, left = In (FaceLife.ToUnits)
            float right = e == 0 ? d[o + 0] : d[o + 1], left = e == 0 ? d[o + 1] : d[o + 0];
            float perX = yaw >= 0f ? right : left;
            float perY = pitch >= 0f ? d[o + 2] : d[o + 3];
            float ux = Mathf.Clamp(yaw / perX, -1f, 1f), uy = Mathf.Clamp(pitch / perY, -1f, 1f);
            remainder = new Vector2(yaw - ux * perX, pitch - uy * perY);
            if (Mathf.Abs(remainder.x) < 1e-3f) remainder.x = 0f;
            if (Mathf.Abs(remainder.y) < 1e-3f) remainder.y = 0f;
            return new Vector2(ux, uy);
        }

        /// <summary>The eyeball's centre in the eye bone's parent frame, where the shapes the eye wears now have moved it.</summary>
        Vector3 CentreInParent(int e)
        {
            var c = _model.centre[e];
            var idx = _model.shapeIndex[e];
            if (_eyesRenderer && idx != null)
            {
                var shift = _model.shapeShift[e];
                var fw = _model.shapeFrameWeight[e];
                int count = _eyesRenderer.sharedMesh ? _eyesRenderer.sharedMesh.blendShapeCount : 0;
                for (int i = 0; i < idx.Length; i++)
                {
                    if (idx[i] >= count) continue;
                    float w = _eyesRenderer.GetBlendShapeWeight(idx[i]);
                    if (w != 0f) c += shift[i] * (w / fw[i]);
                }
            }
            return _restPos[e] + _restRot[e] * c;
        }

        void SetGaze(Vector2 left, Vector2 right)
        {
            bool changed = left != _gaze[0] || right != _gaze[1];
            _gaze[0] = left;
            _gaze[1] = right;
            _hasGaze = left != Vector2.zero || right != Vector2.zero;
            if (_hasGaze)
            {
                _quietTime = 0f;
                if (!_layered)
                {
                    if (!_player && !TryGetComponent(out _player)) _player = gameObject.AddComponent<LipSyncPlayer>();
                    _player.AddLayer(this);
                    _layered = true;
                }
            }
            else if (_layered)
            {
                _quietTime += Application.isPlaying ? Time.unscaledDeltaTime : QuietSeconds;
                if (_quietTime >= QuietSeconds && _player)
                {
                    _player.RemoveLayer(this);
                    _layered = false;
                }
            }
            // a line was written in Update, before the Animator turned the eyes: merge this frame's gaze into it now
            if (changed && _layered && _player) _player.RemergeLayers();
        }

        /// <summary>The player asks for this frame's gaze: the eye bones' turn (the eye-look shapes carry the lids), a little widening looking up.</summary>
        public void Evaluate(FaceFrame frame)
        {
            if (!_hasGaze) return;
            frame.gazeLeft += _gaze[0];
            frame.gazeRight += _gaze[1];
            for (int e = 0; e < 2; e++)
            {
                float up = _gaze[e].y;
                string side = e == 0 ? "Left" : "Right";
                // no extra blink looking down: the eyeLookDown shapes lower the upper lid themselves, and FaceLife's lid follow on top
                // (0.35 x the turn, made for its small idle glances) all but shut the eyes at a full look down (2026-12-08 shots)
                if (up > 0f) frame.Add("eyeWide" + side, FaceLife.WidenUp * up);
            }
        }

        // ------------------------------------------------------------------ binding

        void BindEyes()
        {
            if (_eyesBound) return;
            _eyesBound = true;
            _eyesOk = false;
            var anim = GetComponent<Animator>();
            if (!anim) anim = GetComponentInChildren<Animator>();
            for (int e = 0; e < 2; e++)
            {
                string bone = e == 0 ? "LeftEye" : "RightEye";
                _eye[e] = anim && anim.avatar && anim.isHuman ? anim.GetBoneTransform(e == 0 ? HumanBodyBones.LeftEye : HumanBodyBones.RightEye) : null;
                if (!_eye[e]) _eye[e] = FindDeep(transform, bone);
                if (!_eye[e] || !_eye[e].parent) return;
            }
            _eyesRenderer = null;
            var renderers = GetComponentsInChildren<SkinnedMeshRenderer>(true);
            foreach (var smr in renderers)
                if (smr.name == "Eyes" && smr.sharedMesh) _eyesRenderer = smr;
            if (!_eyesRenderer) return;
            var body = BodyBind.BodyRenderer(gameObject);
            var frame = BodyBind.Of(body);
            if (frame == null) return;
            for (int e = 0; e < 2; e++)
            {
                if (!RestLocal(renderers, body, _eye[e], out _restRot[e], out _restPos[e])) return;
                // the character's axes (body frame rows, Body mesh space) in the eye's parent frame at bind
                if (!BindMatrix(body, _eye[e].parent, out var parentBind)) return;
                Vector3 Axis(int row) => parentBind.inverse.MultiplyVector(((Vector3)frame.meshToBody.GetRow(row)).normalized).normalized;
                _rightP[e] = Axis(0);
                _upP[e] = Axis(1);
                _fwdP[e] = Axis(2);
            }
            var bones = _eyesRenderer.bones;
            for (int e = 0; e < 2; e++)
            {
                _eyeBoneIndex[e] = Array.IndexOf(bones, _eye[e]);
                if (_eyeBoneIndex[e] < 0) return;   // the Eyes mesh is not skinned to the eye bones: bone turns never moved it
            }
            _model = Model(_eyesRenderer.sharedMesh, _eyeBoneIndex);
            _eyesOk = _model != null && _model.ok;
        }

        /// <summary>A bone's bind pose in its parent's frame, from a renderer bound to both (the Body first: one mesh space).</summary>
        static bool RestLocal(SkinnedMeshRenderer[] renderers, SkinnedMeshRenderer body, Transform bone, out Quaternion rot, out Vector3 pos)
        {
            rot = Quaternion.identity;
            pos = Vector3.zero;
            foreach (var r in Prefer(renderers, body))
            {
                if (!BindMatrix(r, bone, out var child) || !BindMatrix(r, bone.parent, out var parent)) continue;
                var local = parent.inverse * child;
                rot = local.rotation;
                pos = local.GetColumn(3);
                return true;
            }
            return false;
        }

        static IEnumerable<SkinnedMeshRenderer> Prefer(SkinnedMeshRenderer[] all, SkinnedMeshRenderer first)
        {
            if (first) yield return first;
            foreach (var r in all) if (r != first) yield return r;
        }

        /// <summary>Where a bone sat in the renderer's mesh space when it was bound.</summary>
        static bool BindMatrix(SkinnedMeshRenderer r, Transform bone, out Matrix4x4 m)
        {
            m = Matrix4x4.identity;
            if (!r || !r.sharedMesh || !bone) return false;
            int i = Array.IndexOf(r.bones, bone);
            var binds = r.sharedMesh.bindposes;
            if (i < 0 || i >= binds.Length) return false;
            m = binds[i].inverse;
            return true;
        }

        static Transform FindDeep(Transform t, string n)
        {
            if (t.name == n) return t;
            for (int i = 0; i < t.childCount; i++)
            {
                var found = FindDeep(t.GetChild(i), n);
                if (found) return found;
            }
            return null;
        }

        // ------------------------------------------------------------------ the Eyes mesh

        /// <summary>Measure an Eyes mesh once: how far each eyeLook shape turns its eyeball, each eyeball's centre (sphere fit) and how
        /// every shape moves it.</summary>
        static EyeModel Model(Mesh mesh, int[] eyeBone)
        {
            if (Models.TryGetValue(mesh, out var known)) return known;
            if (Models.Count >= 32)
            {
                // per-character Eyes copies (personal face, anime face) come and go
                var gone = new List<Mesh>();
                foreach (var k in Models.Keys) if (!k) gone.Add(k);
                foreach (var k in gone) Models.Remove(k);
                if (Models.Count >= 256) Models.Clear();
            }
            var model = new EyeModel();
            Models[mesh] = model;
            if (!mesh.isReadable) return model;
            try
            {
                var verts = mesh.vertices;
                var weights = mesh.boneWeights;
                var binds = mesh.bindposes;
                var dv = new Vector3[verts.Length];
                for (int k = 0; k < 8; k++)
                {
                    model.degrees[k] = 0f;
                    int idx = ShapeIndex(mesh, LookShapes[k]);
                    if (idx < 0) return model;
                    int frame = mesh.GetBlendShapeFrameCount(idx) - 1;
                    float weight = mesh.GetBlendShapeFrameWeight(idx, frame) / 100f;
                    mesh.GetBlendShapeFrameVertices(idx, frame, dv, null, null);
                    float angle = FaceLife.TurnAngle(verts, dv) / Mathf.Max(0.01f, weight);
                    if (angle < 3f || angle > 80f) return model;   // not a turn of the eyeball: leave the bones alone
                    model.degrees[k] = angle;
                }
                for (int e = 0; e < 2; e++)
                {
                    // that eye's vertices in its bone's frame
                    var pts = new List<Vector3>();
                    var ids = new List<int>();
                    var toBone = binds[eyeBone[e]];
                    for (int i = 0; i < verts.Length && i < weights.Length; i++)
                        if (weights[i].boneIndex0 == eyeBone[e] && weights[i].weight0 > 0.5f)
                        {
                            pts.Add(toBone.MultiplyPoint3x4(verts[i]));
                            ids.Add(i);
                        }
                    if (pts.Count < 20) return model;
                    if (!SphereCentre(pts, out var centre, out var a)) return model;
                    model.centre[e] = centre;
                    // every shape's move of that centre: its deltas' best affine fit, evaluated at the centre (exact for moves, turns, scales)
                    var shapes = new List<int>();
                    var shifts = new List<Vector3>();
                    var fws = new List<float>();
                    for (int s = 0; s < mesh.blendShapeCount; s++)
                    {
                        int frame = mesh.GetBlendShapeFrameCount(s) - 1;
                        mesh.GetBlendShapeFrameVertices(s, frame, dv, null, null);
                        var shift = Vector3.zero;
                        for (int j = 0; j < ids.Count; j++)
                        {
                            var d = dv[ids[j]];
                            if (d.x != 0f || d.y != 0f || d.z != 0f) shift += (float)a[j] * toBone.MultiplyVector(d);
                        }
                        if (shift.sqrMagnitude < 1e-12f) continue;   // under a micron
                        shapes.Add(s);
                        shifts.Add(shift);
                        fws.Add(Mathf.Max(1e-3f, mesh.GetBlendShapeFrameWeight(s, frame)));
                    }
                    model.shapeIndex[e] = shapes.ToArray();
                    model.shapeShift[e] = shifts.ToArray();
                    model.shapeFrameWeight[e] = fws.ToArray();
                }
                model.ok = true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[FaceRig] could not measure the eyes of {mesh.name} ({ex.Message}): eye bones left as they are");
            }
            return model;
        }

        /// <summary>Least-squares sphere through the points (one refit without the worst tenth: the flat cornea), and per point the
        /// weight a_i with sum_i a_i d_i = the affine fit of a displacement field d evaluated at the centre.</summary>
        static bool SphereCentre(List<Vector3> pts, out Vector3 centre, out double[] a)
        {
            centre = Vector3.zero;
            a = null;
            int n = pts.Count;
            var mean = Vector3.zero;
            foreach (var p in pts) mean += p;
            mean /= n;
            double scale = 0;
            foreach (var p in pts) scale = Math.Max(scale, (p - mean).magnitude);
            if (scale < 1e-6) return false;
            var q = new double[n, 3];
            for (int i = 0; i < n; i++)
            {
                var d = pts[i] - mean;
                q[i, 0] = d.x / scale;
                q[i, 1] = d.y / scale;
                q[i, 2] = d.z / scale;
            }
            var use = new bool[n];
            for (int i = 0; i < n; i++) use[i] = true;
            double cx = 0, cy = 0, cz = 0, r = 0;
            for (int pass = 0; pass < 2; pass++)
            {
                // |q|^2 = 2 c.q + k
                var m = new double[4, 4];
                var b = new double[4];
                for (int i = 0; i < n; i++)
                {
                    if (!use[i]) continue;
                    double x = q[i, 0], y = q[i, 1], z = q[i, 2];
                    double[] row = { 2 * x, 2 * y, 2 * z, 1 };
                    double f = x * x + y * y + z * z;
                    for (int u = 0; u < 4; u++)
                    {
                        b[u] += row[u] * f;
                        for (int v = 0; v < 4; v++) m[u, v] += row[u] * row[v];
                    }
                }
                var sol = Solve4(m, b);
                if (sol == null) return false;
                cx = sol[0];
                cy = sol[1];
                cz = sol[2];
                r = Math.Sqrt(Math.Max(0, sol[3] + cx * cx + cy * cy + cz * cz));
                if (pass == 1) break;
                var res = new double[n];
                for (int i = 0; i < n; i++)
                {
                    double dx = q[i, 0] - cx, dy = q[i, 1] - cy, dz = q[i, 2] - cz;
                    res[i] = Math.Abs(Math.Sqrt(dx * dx + dy * dy + dz * dz) - r);
                }
                var sorted = (double[])res.Clone();
                Array.Sort(sorted);
                double cut = sorted[Math.Min(n - 1, (int)(0.9 * n))];
                for (int i = 0; i < n; i++) use[i] = res[i] <= cut;
            }
            centre = mean + new Vector3((float)(cx * scale), (float)(cy * scale), (float)(cz * scale));
            // affine fit over all the eye's points: coefficients = (X^T X)^-1 X^T D, value at c = [c,1] (X^T X)^-1 X^T D
            var xtx = new double[4, 4];
            for (int i = 0; i < n; i++)
            {
                double[] row = { q[i, 0], q[i, 1], q[i, 2], 1 };
                for (int u = 0; u < 4; u++)
                    for (int v = 0; v < 4; v++) xtx[u, v] += row[u] * row[v];
            }
            var w = Solve4(xtx, new[] { cx, cy, cz, 1 });
            if (w == null) return false;
            a = new double[n];
            for (int i = 0; i < n; i++) a[i] = q[i, 0] * w[0] + q[i, 1] * w[1] + q[i, 2] * w[2] + w[3];
            return true;
        }

        /// <summary>Solve a 4x4 system (Gaussian elimination, partial pivoting); null if singular.</summary>
        static double[] Solve4(double[,] m, double[] b)
        {
            var a = new double[4, 5];
            for (int i = 0; i < 4; i++)
            {
                for (int j = 0; j < 4; j++) a[i, j] = m[i, j];
                a[i, 4] = b[i];
            }
            for (int c = 0; c < 4; c++)
            {
                int p = c;
                for (int i = c + 1; i < 4; i++) if (Math.Abs(a[i, c]) > Math.Abs(a[p, c])) p = i;
                if (Math.Abs(a[p, c]) < 1e-12) return null;
                if (p != c)
                    for (int j = 0; j < 5; j++) (a[p, j], a[c, j]) = (a[c, j], a[p, j]);
                for (int i = 0; i < 4; i++)
                {
                    if (i == c) continue;
                    double f = a[i, c] / a[c, c];
                    for (int j = c; j < 5; j++) a[i, j] -= f * a[c, j];
                }
            }
            var x = new double[4];
            for (int i = 0; i < 4; i++) x[i] = a[i, 4] / a[i, i];
            return x;
        }

        static int ShapeIndex(Mesh mesh, string clean)
        {
            for (int i = 0; i < mesh.blendShapeCount; i++)
                if (CharacterBlendshapes.CleanName(mesh.GetBlendShapeName(i)) == clean) return i;
            return -1;
        }
    }
}
