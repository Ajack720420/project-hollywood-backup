using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SlopCreator.Characters
{
    /// <summary>
    /// The character's last pose step (2026-12-07, work/anim_ready/STATUS.md). Runs after everything that moves the skeleton: the Animator
    /// and its IK, a game's pose copy (Hollywood's CreatorSurvivor, 32000), LipSyncPlayer's head turns (32050).
    /// <list type="bullet">
    /// <item><b>Twist bones.</b> The skin of each upper arm, forearm, thigh and shin is weighted to the limb bone and to a twist bone
    /// (export_character.py: Auto-Rig Pro's c_arm_twist_offset, forearm_twist, thigh_twist, leg_twist), the twist bone's share ramping
    /// along the segment: upper arm and thigh 0.97 at the shoulder / hip down to 0 at the elbow / knee, forearm and shin 0 at the elbow /
    /// knee up to 0.95 at the wrist / ankle. They are not Humanoid bones, so no clip moves them, and until now they kept their bind pose:
    /// every roll of a hand twisted the skin in a narrow ring at the wrist and every roll of an upper arm right at the shoulder (the
    /// "candy wrapper"). Here the upper arm's and thigh's twist bones take half of the limb's roll back off (they keep its swing), and
    /// the forearm's and shin's take half of the hand's / foot's roll about the limb. With the avatar's share of each roll
    /// (CharacterImportPostprocessor: two thirds of the arm's / thigh's roll on the UpperArm / UpperLeg, a third of the forearm's / shin's
    /// on the LowerArm / LowerLeg, two thirds on the Hand / Foot) a roll R of the forearm turns the skin R/3 at the elbow, R/3 along the
    /// forearm and R/3 at the wrist, and an arm roll R/3 at the shoulder, R/3 along the upper arm and R/3 at the elbow: skin blended between two bones
    /// whose roll differs by d shrinks to cos(d/2) of its width, so the largest step decides how thin a limb gets (a 90 degree roll
    /// in one step 0.71, in halves 0.92, in thirds 0.97).</item>
    /// <item><b>Hat / glasses hair</b> (<see cref="HatHairClip"/>): the head matrix the tuck is drawn with, taken from the final head
    /// (from CharacterOutfit's LateUpdate it was the head before the late pose writers: a frame behind in Hollywood).</item>
    /// </list>
    /// <see cref="GarmentPose"/> samples the limbs right after this (<see cref="GarmentPose"/>'s order).
    /// </summary>
    [DefaultExecutionOrder(ExecutionOrder), DisallowMultipleComponent]
    public sealed class CharacterRig : MonoBehaviour
    {
        /// <summary>After CreatorSurvivor (32000) and LipSyncPlayer (32050), before GarmentPose (32065) and HairSway (32100).</summary>
        public const int ExecutionOrder = 32060;

        /// <summary>Look-dev / comparisons: false = the twist bones stay in their bind pose (the old behaviour).</summary>
        public static bool TwistEnabled = true;
        /// <summary>Look-dev / comparisons: false = disable the pose-space shoulder/armpit correctives.</summary>
        public static bool ShoulderCorrectiveEnabled = true;

        /// <summary>Pose-space shoulder &amp; armpit corrective blendshapes on Body (shoulder_correctives.py),
        /// driven live from each arm's downward angle so LBS never pinches the armpit or squares the deltoid.</summary>
        public const string PoseArmDownL = "PoseArmDownL", PoseArmDownR = "PoseArmDownR";

        /// <summary>True for body corrective blendshapes this rig drives at runtime (CharacterBaker keeps them).</summary>
        public static bool Drives(string name) => name == PoseArmDownL || name == PoseArmDownR;

        // Shares go with the avatar's twist settings (CharacterImportPostprocessor: 2/3, 1/3, 2/3, 1/3): change them together.
        [Tooltip("Share of the upper arm's roll the shoulder end does NOT follow (1 = Auto-Rig Pro's arm_twist; 0.5 with the avatar's upper arm twist 2/3 = a third of an arm roll at the shoulder, along the arm and at the elbow).")]
        [Range(0f, 1f)] public float upperArmTwist = 0.5f;
        [Tooltip("Share of the hand's roll about the forearm the wrist end takes (0.5 with the avatar's lower arm twist 1/3 = a third of a forearm roll at the elbow, along the forearm and at the wrist).")]
        [Range(0f, 1f)] public float lowerArmTwist = 0.5f;
        [Tooltip("Share of the thigh's roll the hip end does NOT follow.")]
        [Range(0f, 1f)] public float upperLegTwist = 0.5f;
        [Tooltip("Share of the foot's roll about the shin the ankle end takes.")]
        [Range(0f, 1f)] public float lowerLegTwist = 0.5f;

        /// <summary>The counter twist fades out between these swings of the limb away from its bind direction (degrees): near 180
        /// degrees the swing-only frame has no defined roll and would flip.</summary>
        public const float CounterFadeStart = 120f, CounterFadeEnd = 150f;

        enum Kind { UpperArm, LowerArm, UpperLeg, LowerLeg }

        struct Link
        {
            public Kind kind;
            public bool counter;          // keeps the swing of `main`, not its roll; else takes `driver`'s roll about the limb
            public Transform twist, main, driver;
            public Quaternion twistRest, mainRest, driverRest;   // local rotations in the bind pose
            public Vector3 axis;          // the limb's direction in main's local frame (main's head -> the next joint)
            public float lastAngle;       // QA: the roll put on the twist bone last frame, degrees
        }

        readonly List<Link> _links = new List<Link>();
        bool _bound, _wroteTwist, _wroteShoulder;
        int _drivenFrame = -1;
        CharacterOutfit _outfit;
        SkinnedMeshRenderer _body;
        int _armDownIdxL = -1, _armDownIdxR = -1;
        Transform _upperChest, _upperArmL, _lowerArmL, _upperArmR, _lowerArmR;
        Vector3 _chestUpLocal = Vector3.up;
        float _lastShoulderL, _lastShoulderR;

        /// <summary>Set by the LipSync assembly (<c>FaceRig</c>, which this assembly cannot see): adds the face rig to a character.</summary>
        public static System.Action<GameObject> FaceRigFactory;

        /// <summary>Give a character its animation components (this rig and the face rig) if it lacks them: characters spawned from
        /// prefabs made before them, or built from the models directly. <see cref="CharacterRecipeApplier.Apply"/> calls it.</summary>
        public static void Ensure(GameObject character)
        {
            if (character == null || BodyBind.BodyRenderer(character) == null) return;
            if (!character.TryGetComponent<CharacterRig>(out _)) character.AddComponent<CharacterRig>();
            FaceRigFactory?.Invoke(character);
        }

        // ------------------------------------------------------------------ renders outside the player loop

        static readonly List<CharacterRig> Active = new List<CharacterRig>();
        static bool _hooked;

        /// <summary>Editor batch renders pose a character and render it by hand (MotionPreview, the clip scan, the sheets): no LateUpdate
        /// runs, so every rig finishes its pose when a frame is rendered. In play mode only the rigs LateUpdate missed this frame.</summary>
        static void BeforeRender(ScriptableRenderContext context, List<Camera> cameras)
        {
            for (int i = Active.Count - 1; i >= 0; i--)
            {
                var rig = Active[i];
                if (rig == null)
                {
                    Active.RemoveAt(i);
                    continue;
                }
                if (Application.isPlaying && rig._drivenFrame == Time.frameCount) continue;
                rig.FinishPose();
            }
        }

        /// <summary>The twist bones this rig drives (0 on a skeleton without them).</summary>
        public int TwistBoneCount { get { Bind(); return _links.Count; } }

        /// <summary>QA: the roll each twist bone got last frame, degrees (+ = about the limb toward the next joint, right-handed).</summary>
        public float TwistAngle(string twistBone)
        {
            foreach (var l in _links)
                if (l.twist != null && l.twist.name == twistBone) return l.lastAngle;
            return 0f;
        }

        /// <summary>QA: the shoulder/armpit corrective weight (0..1) applied last frame on the left or right arm.</summary>
        public float ShoulderCorrectiveWeight(bool left) => left ? _lastShoulderL : _lastShoulderR;

        void OnEnable()
        {
            _bound = false;
            if (!Active.Contains(this)) Active.Add(this);
            if (!_hooked)
            {
                RenderPipelineManager.beginContextRendering += BeforeRender;
                _hooked = true;
            }
        }

        void OnDisable()
        {
            Active.Remove(this);
            RestoreTwist();
            RestoreShoulderCorrectives();
        }

        /// <summary>The twist bones back to their bind pose (nothing else ever moves them).</summary>
        void RestoreTwist()
        {
            if (!_wroteTwist) return;
            foreach (var l in _links)
                if (l.twist != null) l.twist.localRotation = l.twistRest;
            _wroteTwist = false;
        }

        void RestoreShoulderCorrectives()
        {
            if (!_wroteShoulder || _body == null || _body.sharedMesh == null) return;
            if (_armDownIdxL >= 0 && _armDownIdxL < _body.sharedMesh.blendShapeCount) _body.SetBlendShapeWeight(_armDownIdxL, 0f);
            if (_armDownIdxR >= 0 && _armDownIdxR < _body.sharedMesh.blendShapeCount) _body.SetBlendShapeWeight(_armDownIdxR, 0f);
            _lastShoulderL = _lastShoulderR = 0f;
            _wroteShoulder = false;
        }

        void LateUpdate() => FinishPose();

        /// <summary>Twist bones, pose-space shoulder/armpit correctives, and hat hair from the pose the skeleton has now.
        /// LateUpdate calls it; editor batch renders (no LateUpdate) call it after posing.</summary>
        public void FinishPose()
        {
            _drivenFrame = Time.frameCount;
            DriveTwist();
            DriveShoulderCorrectives();
            if (_outfit == null) TryGetComponent(out _outfit);
            if (_outfit != null && _outfit.FitsHairToHeadwear) HatHairClip.UpdatePose(gameObject);
        }

        /// <summary>Drive <see cref="PoseArmDownL"/> / <see cref="PoseArmDownR"/> from each upper arm's downward angle
        /// relative to the torso (0 when horizontal or raised, 1 when down at the side).</summary>
        public void DriveShoulderCorrectives()
        {
            Bind();
            if (_body == null || _body.sharedMesh == null || (_armDownIdxL < 0 && _armDownIdxR < 0)) return;
            if (!ShoulderCorrectiveEnabled)
            {
                RestoreShoulderCorrectives();
                return;
            }
            if (_upperChest == null) return;
            Vector3 chestDown = -_upperChest.TransformDirection(_chestUpLocal).normalized;

            float EvalArm(Transform upper, Transform lower, int idx)
            {
                if (upper == null || lower == null || idx < 0 || idx >= _body.sharedMesh.blendShapeCount) return 0f;
                Vector3 dir = lower.position - upper.position;
                if (dir.sqrMagnitude < 1e-8f) return 0f;
                float sinDown = Mathf.Clamp(Vector3.Dot(dir.normalized, chestDown), -1f, 1f);
                float deg = Mathf.Asin(sinDown) * Mathf.Rad2Deg;
                float w = Smooth(12f, 67f, deg);
                if (_wroteShoulder || w > 1e-4f)
                {
                    _body.SetBlendShapeWeight(idx, w * 100f);
                    if (w > 1e-4f) _wroteShoulder = true;
                }
                return w;
            }

            _lastShoulderL = EvalArm(_upperArmL, _lowerArmL, _armDownIdxL);
            _lastShoulderR = EvalArm(_upperArmR, _lowerArmR, _armDownIdxR);
        }

        /// <summary>Set every twist bone from the limbs' current rotations.</summary>
        public void DriveTwist()
        {
            Bind();
            if (_links.Count == 0) return;
            if (!TwistEnabled)
            {
                RestoreTwist();
                return;
            }
            for (int i = 0; i < _links.Count; i++)
            {
                var l = _links[i];
                if (l.twist == null || l.main == null || l.driver == null) continue;
                float share = Share(l.kind);
                float angle;
                if (l.counter)
                {
                    // the limb's rotation from its bind pose, in its own bind frame: keep the swing, take the roll back off
                    var q = Quaternion.Inverse(l.mainRest) * l.main.localRotation;
                    float roll = Roll(q, l.axis);
                    float swing = Vector3.Angle(l.axis, q * l.axis);
                    share *= 1f - Smooth(CounterFadeStart, CounterFadeEnd, swing);
                    angle = -share * roll;
                }
                else
                {
                    // the hand's / foot's rotation from its bind pose, in the limb's frame: its roll about the limb
                    var d = l.driver.localRotation * Quaternion.Inverse(l.driverRest);
                    angle = share * Roll(d, l.axis);
                }
                l.lastAngle = angle;
                _links[i] = l;
                // a character standing as bound (a prefab in the editor, the scene builder): leave the bones untouched
                if (!_wroteTwist && Mathf.Abs(angle) < 1e-4f) continue;
                l.twist.localRotation = Quaternion.AngleAxis(angle, l.axis) * l.twistRest;
                _wroteTwist = true;
            }
        }

        float Share(Kind k) => Mathf.Clamp01(k == Kind.UpperArm ? upperArmTwist : k == Kind.LowerArm ? lowerArmTwist
                                                 : k == Kind.UpperLeg ? upperLegTwist : lowerLegTwist);

        /// <summary>Signed roll of <paramref name="q"/> about the unit <paramref name="axis"/> (swing-twist decomposition), degrees in -180..180.</summary>
        public static float Roll(Quaternion q, Vector3 axis)
        {
            float p = q.x * axis.x + q.y * axis.y + q.z * axis.z;
            float a = 2f * Mathf.Atan2(p, q.w) * Mathf.Rad2Deg;
            if (a > 180f) a -= 360f;
            else if (a < -180f) a += 360f;
            return a;
        }

        static float Smooth(float from, float to, float v)
        {
            float t = Mathf.Clamp01((v - from) / (to - from));
            return t * t * (3f - 2f * t);
        }

        // ------------------------------------------------------------------ binding

        /// <summary>Find the twist bones and read their bind pose from the body's bind poses (not from the transforms: the rig may be
        /// added to a character that is already animated).</summary>
        void Bind()
        {
            if (_bound) return;
            _bound = true;
            _links.Clear();
            _body = BodyBind.BodyRenderer(gameObject);
            _armDownIdxL = _armDownIdxR = -1;
            _upperChest = _upperArmL = _lowerArmL = _upperArmR = _lowerArmR = null;
            _chestUpLocal = Vector3.up;
            var body = _body;
            if (body == null || body.sharedMesh == null) return;
            var mesh = body.sharedMesh;
            for (int i = 0; i < mesh.blendShapeCount; i++)
            {
                string cn = CharacterBlendshapes.CleanName(mesh.GetBlendShapeName(i));
                if (cn == PoseArmDownL) _armDownIdxL = i;
                else if (cn == PoseArmDownR) _armDownIdxR = i;
            }
            var bones = body.bones;
            var binds = mesh.bindposes;
            var rest = new Dictionary<Transform, Matrix4x4>();   // bone -> its bind pose in the body's mesh space
            for (int i = 0; i < bones.Length && i < binds.Length; i++)
                if (bones[i] != null && !rest.ContainsKey(bones[i])) rest[bones[i]] = binds[i].inverse;
            var byName = new Dictionary<string, Transform>();
            foreach (var t in rest.Keys) byName[t.name] = t;

            byName.TryGetValue("UpperChest", out _upperChest);
            if (_upperChest == null) byName.TryGetValue("Chest", out _upperChest);
            byName.TryGetValue("LeftUpperArm", out _upperArmL);
            byName.TryGetValue("LeftLowerArm", out _lowerArmL);
            byName.TryGetValue("RightUpperArm", out _upperArmR);
            byName.TryGetValue("RightLowerArm", out _lowerArmR);
            if (_upperChest != null && byName.TryGetValue("Neck", out var neckT) && rest.ContainsKey(_upperChest) && rest.ContainsKey(neckT))
            {
                Vector3 upMesh = (Vector3)rest[neckT].GetColumn(3) - (Vector3)rest[_upperChest].GetColumn(3);
                if (upMesh.sqrMagnitude > 1e-8f)
                    _chestUpLocal = rest[_upperChest].inverse.MultiplyVector(upMesh).normalized;
            }

            foreach (var side in new[] { "Left", "Right" })
            {
                Add(Kind.UpperArm, true, side + "UpperArmTwist", side + "UpperArm", side + "UpperArm", side + "LowerArm");
                Add(Kind.LowerArm, false, side + "LowerArmTwist", side + "LowerArm", side + "Hand", side + "Hand");
                Add(Kind.UpperLeg, true, side + "UpperLegTwist", side + "UpperLeg", side + "UpperLeg", side + "LowerLeg");
                Add(Kind.LowerLeg, false, side + "LowerLegTwist", side + "LowerLeg", side + "Foot", side + "Foot");
            }

            void Add(Kind kind, bool counter, string twistName, string mainName, string driverName, string jointName)
            {
                if (!byName.TryGetValue(twistName, out var twist) || !byName.TryGetValue(mainName, out var main) ||
                    !byName.TryGetValue(driverName, out var driver) || !byName.TryGetValue(jointName, out var joint)) return;
                if (twist.parent != main || (!counter && driver.parent != main)) return;   // not the layout this was written for
                var mainRest = rest[main];
                var mainParent = main.parent != null && rest.TryGetValue(main.parent, out var p) ? p : (Matrix4x4?)null;
                Quaternion Local(Transform t, Matrix4x4 parentRest) => (parentRest.inverse * rest[t]).rotation;
                var l = new Link
                {
                    kind = kind,
                    counter = counter,
                    twist = twist,
                    main = main,
                    driver = driver,
                    twistRest = Local(twist, mainRest),
                    driverRest = counter ? Quaternion.identity : Local(driver, mainRest),
                    // the main bone's own bind local rotation: from its parent's bind pose, else the transform (a skeleton root)
                    mainRest = mainParent.HasValue ? Local(main, mainParent.Value) : main.localRotation,
                };
                var toJoint = mainRest.inverse.MultiplyVector(rest[joint].GetColumn(3) - mainRest.GetColumn(3));
                if (toJoint.sqrMagnitude < 1e-10f) return;
                l.axis = toJoint.normalized;
                _links.Add(l);
            }
        }
    }
}
