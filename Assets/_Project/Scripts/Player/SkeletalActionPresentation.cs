using System.Collections.Generic;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Motion;
using UnityEngine;

namespace ProjectHollywood.Player
{
    // Authored skeletal curves on the supplied rigs, sampled from replicated server time.
    // Upper-body actions take priority over locomotion; no event here can cause damage.
    [DefaultExecutionOrder(150)]
    public sealed class SkeletalActionPresentation : MonoBehaviour
    {
        private sealed class Rig
        {
            public GameObject root;
            public readonly Dictionary<CharacterAction, AnimationClip> clips = new Dictionary<CharacterAction, AnimationClip>();
            public AnimationClip stun, hit;
        }
        private NetworkPlayerCharacter _actor;
        private Rig _hunter, _survivor;
        private RecoveredCharacterAnimation _sourceHunter;
        private Transform[] _sourceBones;
        private Vector3[] _sourcePositions, _sourceScales;
        private Quaternion[] _sourceRotations;
        private Transform _sourceSpine;
        // Baked clip layer (locomotion, vault, death, hit, bat/throw/fire). Null when no motion pack ships, which keeps the procedural poses below.
        private MotionDriver _motion;
        private BodyRagdoll _ragdoll;
        public BodyRagdoll Ragdoll => _ragdoll;
        public MotionDriver Motion => _motion;
        // The drawn body's yaw about the capsule (locomotion plan phase 2); takes over what TurnBody did.
        private BodyFacing _facing;
        public BodyFacing Facing => _facing;
        /// <summary>Drawn body yaw minus the capsule's (the look's), degrees. 0 when nothing turns it.</summary>
        public float BodyYawOffset => _facing != null ? _facing.Offset : 0f;
        public static void Attach(NetworkPlayerCharacter actor)
        {
            if (actor.GetComponent<SkeletalActionPresentation>()) return;
            actor.gameObject.AddComponent<SkeletalActionPresentation>().Build(actor);
        }
        private void Build(NetworkPlayerCharacter actor)
        {
            _actor = actor; _hunter = BuildRig(actor.hunterVisualRoot); _survivor = BuildRig(actor.survivorVisualRoot);
            _motion = MotionDriver.Create(actor);
            _facing = new BodyFacing(actor);
            if (_motion != null) { _grounding = new FootGrounding(actor); _hands = new VaultHands(actor); }
            _ragdoll = new BodyRagdoll(actor);
            foreach (var animation in actor.hunterVisualRoot.GetComponentsInChildren<RecoveredCharacterAnimation>(true))
                if (animation.axeAttack) { _sourceHunter = animation; break; }
            if (_sourceHunter)
            {
                _sourceSpine = Bone(_sourceHunter.gameObject, "spine_01", "cc_base_spine01");
                _sourceBones = _sourceHunter.GetComponentsInChildren<Transform>(true);
                _sourcePositions = new Vector3[_sourceBones.Length]; _sourceScales = new Vector3[_sourceBones.Length];
                _sourceRotations = new Quaternion[_sourceBones.Length];
            }
        }
        private static Transform Bone(GameObject root, params string[] names)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                foreach (var name in names) if (t.name.ToLowerInvariant() == name) return t;
            return null;
        }
        private static string Path(Transform bone, Transform root)
        {
            string path = bone.name;
            while (bone.parent && bone.parent != root) { bone = bone.parent; path = bone.name + "/" + path; }
            return path;
        }
        private static void Rotate(AnimationClip clip, Transform bone, Transform root, float[] times, Vector3[] angles)
        {
            if (!bone) return;
            var curves = new[] { new AnimationCurve(), new AnimationCurve(), new AnimationCurve(), new AnimationCurve() };
            Quaternion previous = bone.localRotation;
            for (int i = 0; i < times.Length; i++)
            {
                Quaternion q = bone.localRotation * Quaternion.Euler(angles[i]);
                if (Quaternion.Dot(previous, q) < 0) q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
                curves[0].AddKey(times[i], q.x); curves[1].AddKey(times[i], q.y); curves[2].AddKey(times[i], q.z); curves[3].AddKey(times[i], q.w); previous = q;
            }
            string path = Path(bone, root);
            for (int i = 0; i < 4; i++) clip.SetCurve(path, typeof(Transform), "localRotation." + "xyzw"[i], curves[i]);
        }
        private static Rig BuildRig(GameObject root)
        {
            var rig = new Rig { root = root }; if (!root) return rig;
            Transform spine = Bone(root, "spine_02", "cc_base_spine02", "torso");
            Transform shoulder = Bone(root, "clavicle_r", "cc_base_r_clavicle");
            Transform upper = Bone(root, "upperarm_r", "cc_base_r_upperarm");
            Transform forearm = Bone(root, "lowerarm_r", "cc_base_r_forearm");
            Transform left = Bone(root, "upperarm_l", "cc_base_l_upperarm");
            Transform leftForearm = Bone(root, "lowerarm_l", "cc_base_l_forearm");
            Transform pelvis = Bone(root, "pelvis", "cc_base_hip");
            foreach (CharacterAction action in new[] { CharacterAction.Axe, CharacterAction.Bat, CharacterAction.Fire, CharacterAction.Throw, CharacterAction.Equip, CharacterAction.Eliminate })
            {
                var clip = new AnimationClip { name = "Authored " + action, legacy = true, wrapMode = WrapMode.ClampForever };
                float contact = action == CharacterAction.Bat ? CombatTimeline.BatContact : action == CharacterAction.Throw ? CombatTimeline.ThrowContact :
                    action == CharacterAction.Fire ? CombatTimeline.FireContact : CombatTimeline.AxeContact;
                float end = action == CharacterAction.Axe ? CombatTimeline.AxeDuration : action == CharacterAction.Bat ? CombatTimeline.BatDuration :
                    action == CharacterAction.Fire ? CombatTimeline.FireDuration : action == CharacterAction.Throw ? CombatTimeline.ThrowDuration : action == CharacterAction.Eliminate ? 1.4f : .2f;
                float[] times = { 0, Mathf.Min(contact * .65f, end * .3f), Mathf.Min(contact, end * .55f), end * .78f, end };
                bool swing = action == CharacterAction.Axe || action == CharacterAction.Bat;
                Vector3[] torso = swing ? new[] { Vector3.zero, new Vector3(-8,-28,-6), new Vector3(16,32,8), new Vector3(8,18,3), Vector3.zero } :
                    action == CharacterAction.Eliminate ? new[] { Vector3.zero, new Vector3(18,0,8), new Vector3(35,0,18), new Vector3(65,0,28), new Vector3(65,0,28) } :
                    new[] { Vector3.zero, new Vector3(-4,-8,0), new Vector3(7,12,0), new Vector3(3,5,0), Vector3.zero };
                Vector3[] arm = swing ? new[] { Vector3.zero, new Vector3(-85,-30,-38), new Vector3(42,28,-65), new Vector3(30,10,-35), Vector3.zero } :
                    action == CharacterAction.Throw ? new[] { Vector3.zero, new Vector3(-95,-25,-35), new Vector3(35,0,-75), new Vector3(20,0,-30), Vector3.zero } :
                    action == CharacterAction.Fire ? new[] { new Vector3(-45,0,-65), new Vector3(-48,0,-65), new Vector3(-60,0,-65), new Vector3(-45,0,-65), new Vector3(-45,0,-65) } :
                    new[] { Vector3.zero, new Vector3(10,0,-25), new Vector3(20,0,-35), new Vector3(10,0,-20), Vector3.zero };
                Rotate(clip, spine, root.transform, times, torso);
                Rotate(clip, shoulder, root.transform, times, new[] { Vector3.zero, new Vector3(-10,0,-15), new Vector3(12,0,10), new Vector3(5,0,5), Vector3.zero });
                Rotate(clip, upper, root.transform, times, arm);
                Rotate(clip, forearm, root.transform, times, new[] { Vector3.zero, new Vector3(0,-75,0), new Vector3(0,-25,0), new Vector3(0,-40,0), Vector3.zero });
                Rotate(clip, left, root.transform, times, new[] { Vector3.zero, new Vector3(-15,10,25), new Vector3(10,-15,35), new Vector3(5,0,15), Vector3.zero });
                Rotate(clip, leftForearm, root.transform, times, new[] { Vector3.zero, new Vector3(0,35,0), new Vector3(0,45,0), new Vector3(0,20,0), Vector3.zero });
                if (action == CharacterAction.Eliminate)
                    Rotate(clip, pelvis, root.transform, times, new[] { Vector3.zero, new Vector3(5,0,12), new Vector3(12,0,30), new Vector3(15,0,72), new Vector3(15,0,78) });
                clip.EnsureQuaternionContinuity(); rig.clips[action] = clip;
            }
            rig.stun = new AnimationClip { name = "Staggered hold", legacy = true, wrapMode = WrapMode.ClampForever };
            Rotate(rig.stun, spine, root.transform, new[] { 0f, .5f, 1f }, new[] { new Vector3(24,0,8), new Vector3(28,3,-4), new Vector3(24,0,8) });
            Rotate(rig.stun, upper, root.transform, new[] { 0f, 1f }, new[] { new Vector3(25,-10,-20), new Vector3(25,-10,-20) });
            Rotate(rig.stun, left, root.transform, new[] { 0f, 1f }, new[] { new Vector3(25,10,20), new Vector3(25,10,20) });
            rig.hit = new AnimationClip { name = "Confirmed hit recoil", legacy = true, wrapMode = WrapMode.ClampForever };
            Rotate(rig.hit, spine, root.transform, new[] { 0f, .07f, .24f }, new[] { Vector3.zero, new Vector3(-18,12,-8), Vector3.zero });
            return rig;
        }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// <summary>Time spent posing characters here and how many times it ran (stopwatch ticks), for the locomotion gym's cost numbers.</summary>
        public static long PoseTicks;
        public static int PoseCalls;
#endif
        private void LateUpdate()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            long started = System.Diagnostics.Stopwatch.GetTimestamp();
            Pose();
            Ground();
            PoseTicks += System.Diagnostics.Stopwatch.GetTimestamp() - started; PoseCalls++;
#else
            Pose();
            Ground();
#endif
        }

        // Feet on the ground (FootGrounding), after every pose write above, so the presenters from order 160 up see the final hips.
        private FootGrounding _grounding;
        public FootGrounding Grounding => _grounding;
        private void Ground()
        {
            if (_grounding == null || !_actor || !_actor.IsSpawned) return;
            var rig = _actor.Role.Value == Networking.PlayerRole.Hunter ? _hunter : _survivor;
            if (!rig.root || !rig.root.activeInHierarchy) return;
            _grounding.Step(rig.root, _motion, _ragdoll.Active || _ragdoll.Blending, Time.deltaTime);
            if (!_ragdoll.Active && !_ragdoll.Blending) _hands?.Step(_motion);
        }
        // Hands on a tall vault's top (VaultHands), after the feet.
        private VaultHands _hands;
        public VaultHands Hands => _hands;
        private void Pose()
        {
            if (!_actor || !_actor.IsSpawned) return;
            var rig = _actor.Role.Value == Networking.PlayerRole.Hunter ? _hunter : _survivor;
            if (!rig.root || !rig.root.activeInHierarchy) return;
            // A guest slipped on baby oil flops as a physics ragdoll; the baked layers stay off the rig until the get-up.
            if (_ragdoll.Tick(rig.root, Time.deltaTime)) return;
            // The drawn body's facing first (travel or strafe stance, swing square-ups, dodge pivots): the driver reads the
            // travel against it and turns the chest back toward the look.
            _facing.Step(rig.root, _motion, Time.deltaTime);
            if (_motion != null) { _motion.BodyYawOffset = _facing.Offset; _motion.ChestToLook = _facing.ChestWeight; }
            _motion?.Apply(Time.deltaTime);
            _ragdoll.BlendBack(Time.deltaTime);
            if (_actor.IsStunned.Value)
            {
                if (_motion == null || !_motion.HandlesStun) rig.stun.SampleAnimation(rig.root, Mathf.Repeat((float)_actor.PresentationTime, 1));
                return;
            }
            var state = _actor.ActionState.Value;
            // The motion driver plays Diddy's swing from his pack (k_axe, on the upper body with a soft waist) when it has it;
            // this whole-skeleton sample of the recovered clip is the fallback, and PH_LOCOMOTION=legacy's before picture.
            if (_actor.ActionBusy && state.kind == CharacterAction.Axe && _sourceHunter && rig == _hunter && (_motion == null || !_motion.HandlesAction(CharacterAction.Axe)))
            {
                // The recovered first strike reaches maximum hand/upper-arm velocity at frame 13.
                // Map its contact (13 / 29.7863 s) to the authoritative .28 s contact point.
                float contact = 13f / 29.78632f;
                float elapsed = _actor.ActionElapsed;
                float sample = elapsed <= CombatTimeline.AxeContact ? elapsed / CombatTimeline.AxeContact * contact :
                    Mathf.Lerp(contact, _sourceHunter.axeAttack.length, (elapsed - CombatTimeline.AxeContact) / (CombatTimeline.AxeDuration - CombatTimeline.AxeContact));
                for (int i = 0; i < _sourceBones.Length; i++)
                {
                    _sourcePositions[i] = _sourceBones[i].localPosition;
                    _sourceRotations[i] = _sourceBones[i].localRotation;
                    _sourceScales[i] = _sourceBones[i].localScale;
                }
                _sourceHunter.axeAttack.SampleAnimation(_sourceHunter.gameObject, sample);
                float blend = Mathf.SmoothStep(0, 1, Mathf.Min(elapsed / .06f, (CombatTimeline.AxeDuration - elapsed) / .12f));
                for (int i = 0; i < _sourceBones.Length; i++)
                {
                    var bone = _sourceBones[i];
                    // Preserve locomotion in hips/legs while the attack owns spine, shoulders and arms.
                    float weight = _sourceSpine && (bone == _sourceSpine || bone.IsChildOf(_sourceSpine)) ? blend : 0;
                    bone.localPosition = Vector3.Lerp(_sourcePositions[i], bone.localPosition, weight);
                    bone.localRotation = Quaternion.Slerp(_sourceRotations[i], bone.localRotation, weight);
                    bone.localScale = Vector3.Lerp(_sourceScales[i], bone.localScale, weight);
                }
            }
            else if (_actor.ActionBusy && rig.clips.TryGetValue(state.kind, out var clip))
            {
                bool handled = _motion != null && (state.kind == CharacterAction.Eliminate ? _motion.HandlesElimination : _motion.HandlesAction(state.kind));
                if (!handled) clip.SampleAnimation(rig.root, _actor.ActionElapsed);
            }
            else if (_motion == null || !_motion.HandlesHit)
            {
                float sinceHit = (float)(_actor.PresentationTime - _actor.HitReactionAt.Value);
                if (sinceHit >= 0 && sinceHit < .24f) rig.hit.SampleAnimation(rig.root, sinceHit);
            }
        }
        // Switched off mid-fall: the rig goes back on the character.
        private void OnDisable() { _ragdoll?.Abort(); }
        private void OnDestroy()
        {
            _ragdoll?.Dispose();
            _grounding?.Dispose();
            foreach (var rig in new[] { _hunter, _survivor }) if (rig != null)
            { foreach (var clip in rig.clips.Values) if (clip) Destroy(clip); if (rig.stun) Destroy(rig.stun); if (rig.hit) Destroy(rig.hit); }
        }
    }
}
