using System.Collections.Generic;
using System.Linq;
using SlopCreator.Characters;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectHollywood.Player
{
    /// <summary>
    /// Plays a Slop Creator character (SlopCharacters) as a survivor. The survivor body (SurvivorLooks) keeps doing everything:
    /// the motion driver, IK, head look, ragdoll, held items and every presenter still pose its bones (pelvis, spine_01, hand_r...).
    /// Its meshes are only hidden (forceRenderingOff), and after all of that, every frame, its pose is copied onto the creator
    /// character through Unity's Humanoid retargeting: an avatar built at runtime for the survivor skeleton (the mannequin
    /// names, the same map as the creator's MotionImport) in a T-pose made from the shown look's rest pose, and the creator
    /// body's own avatar (T-pose bind). The creator character lives outside the player's hierarchy, so nothing that looks bones up
    /// by name under the visual ever finds it; it follows the visual's transform and active state.
    /// Not carried over: the effects drawn on the survivor's own renderers (oil coating, cover shade, X-ray tint, blood decals).
    /// Held items hang from the survivor's hands, which sit where the survivor's proportions put them (a few cm off on a body
    /// much taller or shorter than the look).
    /// Diddy's body (HunterCharacter) is worn the same way: a single skinned mesh instead of SurvivorLooks, its rest pose read from
    /// the mesh's bind pose, and only that mesh is hidden (the axe, the gun and the bottles stay).
    /// </summary>
    [DefaultExecutionOrder(32000)]
    public sealed class CreatorSurvivor : MonoBehaviour
    {
        // Humanoid bone -> mannequin bone (SlopCreator.Characters.Editor.MotionImport.Map, runtime copy).
        private static readonly (string human, string bone)[] Center =
        {
            ("Hips", "pelvis"), ("Spine", "spine_01"), ("Chest", "spine_02"), ("UpperChest", "spine_03"), ("Neck", "neck_01"), ("Head", "head"),
        };
        private static readonly (string human, string bone)[] Sided =
        {
            ("{0}Shoulder", "clavicle_{1}"), ("{0}UpperArm", "upperarm_{1}"), ("{0}LowerArm", "lowerarm_{1}"), ("{0}Hand", "hand_{1}"),
            ("{0}UpperLeg", "thigh_{1}"), ("{0}LowerLeg", "calf_{1}"), ("{0}Foot", "foot_{1}"), ("{0}Toes", "ball_{1}"),
            ("{0} Thumb Proximal", "thumb_01_{1}"), ("{0} Thumb Intermediate", "thumb_02_{1}"), ("{0} Thumb Distal", "thumb_03_{1}"),
            ("{0} Index Proximal", "index_01_{1}"), ("{0} Index Intermediate", "index_02_{1}"), ("{0} Index Distal", "index_03_{1}"),
            ("{0} Middle Proximal", "middle_01_{1}"), ("{0} Middle Intermediate", "middle_02_{1}"), ("{0} Middle Distal", "middle_03_{1}"),
            ("{0} Ring Proximal", "ring_01_{1}"), ("{0} Ring Intermediate", "ring_02_{1}"), ("{0} Ring Distal", "ring_03_{1}"),
            ("{0} Little Proximal", "pinky_01_{1}"), ("{0} Little Intermediate", "pinky_02_{1}"), ("{0} Little Distal", "pinky_03_{1}"),
        };

        public static IEnumerable<(string human, string bone)> HumanMap()
        {
            foreach (var p in Center) yield return p;
            foreach (var (h, b) in Sided)
            {
                yield return (string.Format(h, "Left"), b.Replace("{1}", "l"));
                yield return (string.Format(h, "Right"), b.Replace("{1}", "r"));
            }
        }

        /// <summary>The creator character drawn in the survivor's place.</summary>
        public GameObject Character { get; private set; }
        public CharacterRecipe Recipe { get; private set; }
        /// <summary>The survivor visual it follows.</summary>
        public GameObject Visual { get; private set; }
        /// <summary>Whether the survivor skeleton's avatar built (false = the character stands in its bind pose).</summary>
        public bool Retargeting => _srcHandler != null && _dstHandler != null;

        private SurvivorLooks _looks;               // a survivor body; null for Diddy's
        private SkinnedMeshRenderer _single;        // Diddy's one body mesh; null for a survivor's
        private Transform[] _bones;                 // the body's own bones
        // Which way the body faces in its visual's space. The Humanoid copy drops it (Diddy's faces +X: his chest came out turned a quarter
        // left over his feet), so the copied skeleton is turned back to +Z and the character stands turned by it instead.
        private Quaternion _turn = Quaternion.identity;
        private Transform _proxyRoot;
        private Transform[] _real, _proxy;          // the survivor's bones (and the transforms between them and the visual) and their copies
        private Avatar _srcAvatar;
        private HumanPoseHandler _srcHandler, _dstHandler;
        private HumanPose _pose;
        private int _builtFor = int.MinValue;
        private readonly List<Renderer> _hidden = new List<Renderer>();

        /// <summary>
        /// Draw <paramref name="recipe"/> in place of the survivor <paramref name="visual"/> (the GameObject with SurvivorLooks).
        /// The returned component sits on a new scene object; Remove() (or destroying the visual's owner) takes it away again.
        /// </summary>
        public static CreatorSurvivor Wear(GameObject visual, CharacterRecipe recipe)
        {
            if (!visual || recipe == null) return null;
            var looks = visual.GetComponent<SurvivorLooks>();
            var single = looks ? null : visual.GetComponent<SkinnedMeshRenderer>();
            var bones = looks ? looks.bones : single && single.sharedMesh ? single.bones : null;
            if (bones == null || bones.Length == 0) { Debug.LogWarning("[CreatorSurvivor] no SurvivorLooks or skinned body on " + visual.name); return null; }
            var character = SlopCharacters.Spawn(recipe, visual.transform.position, visual.transform.rotation);
            if (!character) return null;
            character.name = "Creator survivor: " + recipe.displayName;
            // Players are carried across scene loads (a character left in the scene that was active at spawn was destroyed by the
            // lobby's load), so it outlives them all and goes when the survivor body does (Drive) or on Remove.
            if (Application.isPlaying) DontDestroyOnLoad(character);
            var host = character.AddComponent<CreatorSurvivor>();
            host.Visual = visual; host._looks = looks; host._single = single; host._bones = bones; host.Character = character; host.Recipe = recipe;
            host.Setup();
            return host;
        }

        /// <summary>Take the creator character away and show the survivor's own look again.</summary>
        public void Remove()
        {
            // At once, not when the object dies at the end of the frame: another look may be drawn (or worn) before that.
            ShowSurvivorMeshes();
            if (Character) { Character.SetActive(false); Kill(Character); }
        }

        private void Setup()
        {
            var animator = Character.GetComponent<Animator>();
            if (animator && animator.avatar && animator.avatar.isHuman)
            {
                _dstHandler = new HumanPoseHandler(animator.avatar, Character.transform);
                MeasureOurs(animator);   // (still in the bind pose: nothing has posed it yet)
                animator.enabled = false;       // the pose comes from the survivor; an Animator left on would write its own
            }
            else Debug.LogWarning("[CreatorSurvivor] the creator body has no Humanoid avatar: it will stand in its bind pose");
            // the survivor's renderers' layer (cameras and lights may cull by it)
            var any = _single ? _single : _looks.looks?.SelectMany(l => l.lod0 ?? new Renderer[0]).FirstOrDefault(r => r);
            if (any) foreach (var t in Character.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = any.gameObject.layer;
            if (_single)
            {
                var binds = _single.sharedMesh.bindposes;
                int l = System.Array.FindIndex(_bones, b => b && b.name == "upperarm_l"), r = System.Array.FindIndex(_bones, b => b && b.name == "upperarm_r");
                if (l >= 0 && r >= 0)
                {
                    var forward = Vector3.ProjectOnPlane(Vector3.Cross(binds[r].inverse.GetPosition() - binds[l].inverse.GetPosition(), Vector3.up), Vector3.up);
                    if (forward.sqrMagnitude > 1e-6f) _turn = Quaternion.LookRotation(forward, Vector3.up);
                }
            }
            BuildProxy();
            Follow();
            Drive();
        }

        // A bare copy of the survivor skeleton outside the visual (the avatar builder needs unique names and is fed a T-pose).
        private void BuildProxy()
        {
            var root = Visual.transform;
            var chain = new List<Transform>();
            var seen = new HashSet<Transform>();
            foreach (var bone in _bones)
            {
                if (!bone || !bone.IsChildOf(root) || bone == root) continue;
                var up = new List<Transform>();
                for (var t = bone; t && t != root; t = t.parent) up.Add(t);
                for (int i = up.Count - 1; i >= 0; i--) if (seen.Add(up[i])) chain.Add(up[i]);
            }
            _proxyRoot = new GameObject("Creator survivor skeleton").transform;
            _proxyRoot.SetParent(transform, false);   // destroyed with the character; posed in its own frame
            var copies = new Dictionary<Transform, Transform>();
            _real = chain.ToArray(); _proxy = new Transform[_real.Length];
            for (int i = 0; i < _real.Length; i++)
            {
                var copy = new GameObject(_real[i].name).transform;
                copy.SetParent(copies.TryGetValue(_real[i].parent, out var p) ? p : _proxyRoot, false);
                copies[_real[i]] = copy; _proxy[i] = copy;
            }
        }

        // The avatar of the survivor skeleton for the look shown now: its rest pose, arms and legs straightened into a T-pose.
        private void BuildSource()
        {
            _builtFor = LookShown;
            _srcHandler?.Dispose(); _srcHandler = null;
            if (_srcAvatar) Kill(_srcAvatar);
            var look = _looks ? _looks.Active : null;
            var restOf = new Dictionary<Transform, int>();
            for (int b = 0; b < _bones.Length; b++) if (_bones[b]) restOf[_bones[b]] = b;
            var binds = _single ? _single.sharedMesh.bindposes : null;
            var bound = new Dictionary<Transform, Matrix4x4>();   // Diddy: each bone's bind pose in the visual's space, parents first
            for (int i = 0; i < _real.Length; i++)
            {
                var r = _real[i]; var p = _proxy[i];
                if (look != null && look.hasRest != null && restOf.TryGetValue(r, out int b) && b < look.hasRest.Length && look.hasRest[b])
                { p.localPosition = look.restPositions[b]; p.localRotation = look.restRotations[b]; p.localScale = look.restScales[b]; }
                else if (binds != null)
                {
                    var parent = bound.TryGetValue(r.parent, out var pm) ? pm : Matrix4x4.identity;
                    var mine = restOf.TryGetValue(r, out int n) && n < binds.Length ? binds[n].inverse : parent * Matrix4x4.TRS(r.localPosition, r.localRotation, r.localScale);
                    bound[r] = mine;
                    var local = parent.inverse * mine;
                    p.localPosition = local.GetPosition(); p.localRotation = local.rotation; p.localScale = local.lossyScale;
                }
                else { p.localPosition = r.localPosition; p.localRotation = r.localRotation; p.localScale = r.localScale; }
            }
            TurnProxy();
            _proxyRoot.localPosition = Vector3.zero; _proxyRoot.localRotation = Quaternion.identity; _proxyRoot.localScale = Vector3.one;
            var byName = new Dictionary<string, Transform>();
            foreach (var p in _proxy) byName[p.name] = p;
            Transform P(string n) => byName.TryGetValue(n, out var t) ? t : null;
            var up = _proxyRoot.up;
            var right = P("upperarm_r") && P("upperarm_l") ? Vector3.ProjectOnPlane(P("upperarm_r").position - P("upperarm_l").position, up).normalized : _proxyRoot.right;
            var invRoot = Quaternion.Inverse(_proxyRoot.rotation);
            var restFeet = new Quaternion[2];
            for (int i = 0; i < 2; i++)
            {
                var foot = P(SourceEnds[i]);
                if (!foot) continue;
                restFeet[i] = invRoot * foot.rotation;                                   // standing rest: flat on the ground
                _ankleTheirs[i] = _proxyRoot.InverseTransformPoint(foot.position).y;     // (its visual's origin is its ground)
            }
            var rightL = _proxyRoot.InverseTransformDirection(right).normalized;
            _facing = Quaternion.LookRotation(Vector3.Cross(rightL, Vector3.up), Vector3.up);
            foreach (var (s, sign) in new[] { ("l", -1f), ("r", 1f) })
            {
                Align(P("upperarm_" + s), P("lowerarm_" + s), sign * right);
                Align(P("lowerarm_" + s), P("hand_" + s), sign * right);
                Align(P("hand_" + s), P("middle_01_" + s), sign * right);
                Align(P("thigh_" + s), P("calf_" + s), -up);
                Align(P("calf_" + s), P("foot_" + s), -up);
            }
            _grounded = _oursOk;
            if (_grounded) MeasureTheirs(P, restFeet);
            var skeleton = new List<SkeletonBone> { Bone(_proxyRoot) };
            skeleton.AddRange(_proxy.Select(Bone));
            var human = HumanMap().Where(m => byName.ContainsKey(m.bone))
                .Select(m => new HumanBone { humanName = m.human, boneName = m.bone, limit = new HumanLimit { useDefaultValues = true } }).ToArray();
            var description = new HumanDescription
            {
                human = human, skeleton = skeleton.ToArray(),
                upperArmTwist = .5f, lowerArmTwist = .5f, upperLegTwist = .5f, lowerLegTwist = .5f,
                armStretch = .05f, legStretch = .05f, feetSpacing = 0f, hasTranslationDoF = false,
            };
            _srcAvatar = AvatarBuilder.BuildHumanAvatar(_proxyRoot.gameObject, description);
            if (_srcAvatar && _srcAvatar.isValid && _srcAvatar.isHuman)
            {
                _srcAvatar.name = "Survivor skeleton (runtime)";
                _srcHandler = new HumanPoseHandler(_srcAvatar, _proxyRoot);
            }
            else Debug.LogWarning($"[CreatorSurvivor] could not build a Humanoid avatar for the survivor skeleton ({human.Length} bones mapped)");
            HideSurvivorMeshes();
        }

        private static SkeletonBone Bone(Transform t) =>
            new SkeletonBone { name = t.name, position = t.localPosition, rotation = t.localRotation, scale = t.localScale };

        private static void Align(Transform from, Transform to, Vector3 direction)
        {
            if (!from || !to) return;
            var current = to.position - from.position;
            if (current.sqrMagnitude < 1e-10f) return;
            from.rotation = Quaternion.FromToRotation(current, direction) * from.rotation;
        }


        // The survivor's own meshes are switched off by Renderer.enabled, which nothing else in the game touches on them: fog
        // culling, the close camera and cutscenes hide bodies with forceRenderingOff / ShadowsOnly, and that state is copied
        // from the shown look onto the creator character every frame (MirrorHiding).
        private void HideSurvivorMeshes()
        {
            ShowSurvivorMeshes();
            if (_single) { _single.enabled = false; _hidden.Add(_single); return; }   // (added even if already off: a copy of a hidden Diddy)
            if (_looks.looks == null) return;
            foreach (var look in _looks.looks)
            {
                if (look?.group == null) continue;
                foreach (var r in look.group.GetComponentsInChildren<Renderer>(true))
                    if (r.enabled) { r.enabled = false; _hidden.Add(r); }
            }
        }

        private void ShowSurvivorMeshes()
        {
            foreach (var r in _hidden) if (r) r.enabled = true;
            _hidden.Clear();
        }

        private void TurnProxy()
        {
            if (_turn == Quaternion.identity) return;
            var back = Quaternion.Inverse(_turn);
            foreach (var p in _proxy)
                if (p.parent == _proxyRoot) { p.localPosition = back * p.localPosition; p.localRotation = back * p.localRotation; }
        }

        private void Follow()
        {
            var v = Visual.transform;
            transform.SetPositionAndRotation(v.position, v.rotation * _turn);
            transform.localScale = v.lossyScale * _height;   // (the recipe's height lives in the root's scale: CharacterAppearance.ApplyHeight)
        }

        private int LookShown => _looks ? _looks.Current : 0;

        private void OnEnable() => All.Add(this);
        private void OnDisable() => All.Remove(this);
        private static readonly List<CreatorSurvivor> All = new List<CreatorSurvivor>();

        /// <summary>The creator character drawn in place of this body, or null.</summary>
        public static CreatorSurvivor On(GameObject visual)
        {
            foreach (var c in All) if (c && c.Visual == visual) return c;
            return null;
        }

        /// <summary>Whether a camera saw the character last frame (its body mesh; the hidden body's own is never seen).</summary>
        public bool Seen
        {
            get { foreach (var (r, _) in _own) if (r is SkinnedMeshRenderer && r.isVisible) return true; return false; }
        }

        private void LateUpdate() => Drive();

        /// <summary>Copy the survivor's pose now (LateUpdate does it every frame; edit-mode previews call it themselves).</summary>
        public void Drive()
        {
            if (!Visual) { Kill(gameObject); return; }
            if (!_looks && !_single) return;
            if (!Visual.activeInHierarchy) { MirrorHiding(true, false); return; }   // (deactivating the character would stop this LateUpdate)
            if (LookShown != _builtFor) BuildSource();
            var shown = _single ? _single : _looks.Active?.lod0?.FirstOrDefault(r => r);
            MirrorHiding(shown && shown.forceRenderingOff, shown && shown.shadowCastingMode == ShadowCastingMode.ShadowsOnly);
            Follow();
            if (!Retargeting) return;
            for (int i = 0; i < _real.Length; i++)
            {
                var r = _real[i]; if (!r) continue;
                var p = _proxy[i];
                p.localPosition = r.localPosition; p.localRotation = r.localRotation; p.localScale = r.localScale;
            }
            TurnProxy();
            _srcHandler.GetHumanPose(ref _pose);
            _dstHandler.SetHumanPose(ref _pose);
            if (Grounding && _grounded) Ground();
        }

        // ------------------------------------------------------------------ grounding
        // The Humanoid copy carries the pose, not where the feet are: the survivor's feet are planted by the game's own foot IK
        // (FootGrounding) on its own leg lengths, so on a body with other proportions they floated above or sank into the ground and slid.
        // After the pose is copied, each foot is put back where the survivor's is (its sole on the same spot: the ankle raised by the
        // difference in ankle height) with the survivor foot's own world rotation (slopes, stairs, toe-off), the hips go down when a leg
        // can't reach, and the hands go onto the survivor's hands, which is where the game holds the bat, the gun, a door handle or a box.

        /// <summary>Put the creator character's feet and hands on the survivor's (on by default; tests and look-dev switch it off).</summary>
        public static bool Grounding = true;
        /// <summary>How far the feet were from the survivor's before the IK last frame (m, the larger foot): what grounding corrects.</summary>
        public float FootErrorBeforeIK { get; private set; }
        /// <summary>How far the hips were lowered last frame so the legs reach (m).</summary>
        public float HipsDrop { get; private set; }

        private bool _grounded, _oursOk;
        private float _height = 1f;
        private Transform _hips;
        private readonly Transform[] _a = new Transform[4], _b = new Transform[4], _c = new Transform[4];   // feet L R, hands L R: upper, lower, end
        private readonly Transform[] _src = new Transform[4];                    // the survivor's foot_l, foot_r, hand_l, hand_r
        private readonly Quaternion[] _endBind = new Quaternion[4];              // our end bones in the T-pose, in the character's space
        private readonly float[] _ankleOurs = new float[2];                      // our ankle heights over the ground in the T-pose (m)
        private readonly Quaternion[] _endOffset = new Quaternion[4];            // survivor end bone world rotation -> ours
        private readonly float[] _ankleTheirs = new float[2];                    // the survivor's ankle heights over its ground at rest (its space)
        private Quaternion _facing = Quaternion.identity;                        // which way the survivor faces in its visual's space
        private readonly Vector3[] _targets = new Vector3[2];

        private static readonly HumanBodyBones[,] Limbs =
        {
            { HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot },
            { HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot },
            { HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand },
            { HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand },
        };
        private static readonly string[] SourceEnds = { "foot_l", "foot_r", "hand_l", "hand_r" };

        // Our side, measured once in the bind pose (T-pose, standing on the character's origin).
        private void MeasureOurs(Animator animator)
        {
            _height = Character.transform.localScale.y;
            _hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            var root = Character.transform;
            bool ok = _hips;
            for (int i = 0; i < 4; i++)
            {
                _a[i] = animator.GetBoneTransform(Limbs[i, 0]); _b[i] = animator.GetBoneTransform(Limbs[i, 1]); _c[i] = animator.GetBoneTransform(Limbs[i, 2]);
                ok &= _a[i] && _b[i] && _c[i];
                if (_c[i]) _endBind[i] = Quaternion.Inverse(root.rotation) * _c[i].rotation;
                if (i < 2 && _c[i]) _ankleOurs[i] = Vector3.Dot(_c[i].position - root.position, root.up);
            }
            _oursOk = _grounded = ok;
        }

        // The survivor's side, for the look shown: its ankle heights standing at rest, its facing, and the T-pose rest rotations of its
        // feet (standing rest: flat on the ground) and hands (arms straightened into the T-pose), all in its visual's space.
        private void MeasureTheirs(System.Func<string, Transform> proxy, Quaternion[] restFeet)
        {
            for (int i = 0; i < 4; i++) _src[i] = System.Array.Find(_bones, b => b && b.name == SourceEnds[i]);
            var inv = Quaternion.Inverse(_proxyRoot.rotation);
            for (int i = 0; i < 4; i++)
            {
                var p = proxy(SourceEnds[i]);
                if (!p || !_src[i]) { _grounded = false; return; }
                var restTheirs = i < 2 ? restFeet[i] : inv * p.rotation;
                _endOffset[i] = Quaternion.Inverse(restTheirs) * _facing * _endBind[i];
            }
        }

        private void Ground()
        {
            var up = Visual.transform.up;
            float scale = Visual.transform.lossyScale.y;
            var target = _targets;
            float error = 0f;
            for (int i = 0; i < 2; i++)
            {
                // the survivor's sole is (its ankle height) under its ankle; ours goes on the same spot
                target[i] = _src[i].position + up * (_ankleOurs[i] - _ankleTheirs[i] * scale);
                error = Mathf.Max(error, (_c[i].position - target[i]).magnitude);
            }
            FootErrorBeforeIK = error;
            float drop = HipsNeeded(target, up);
            HipsDrop = drop;
            if (drop > 0f) _hips.position -= up * Mathf.Min(drop, 0.25f);
            for (int i = 0; i < 2; i++)
            {
                TwoBone(_a[i], _b[i], _c[i], target[i]);
                _c[i].rotation = _src[i].rotation * _endOffset[i];
            }
            for (int i = 2; i < 4; i++)
            {
                TwoBone(_a[i], _b[i], _c[i], _src[i].position);
                _c[i].rotation = _src[i].rotation * _endOffset[i];
            }
        }

        // How far the hips must come down so both legs reach their targets: for each leg the d >= 0 with |t - (hip - up d)| = reach.
        private float HipsNeeded(Vector3[] target, Vector3 up)
        {
            float drop = 0f;
            for (int i = 0; i < 2; i++)
            {
                float reach = ((_b[i].position - _a[i].position).magnitude + (_c[i].position - _b[i].position).magnitude) * 0.998f;
                var v = target[i] - _a[i].position;                  // hip -> target; lowering the hip by d makes it v + up d
                if (v.sqrMagnitude <= reach * reach) continue;
                float vu = Vector3.Dot(v, up), disc = vu * vu - (v.sqrMagnitude - reach * reach);
                if (disc < 0f) continue;                             // (out of reach sideways: no drop helps; the IK reaches as far as it can)
                float d = -vu - Mathf.Sqrt(disc);                    // the smaller root: the least drop that brings it in reach
                if (d < 0f) d = -vu + Mathf.Sqrt(disc);
                drop = Mathf.Max(drop, Mathf.Max(0f, d));
            }
            return drop;
        }

        // Two-bone IK in world space: bend the middle joint to the target distance about the limb's own bend axis, swing the chain onto
        // the target, then twist it about the hip / shoulder -> target line so the knee / elbow points where it did (the pose's own bend).
        private static void TwoBone(Transform a, Transform b, Transform c, Vector3 t)
        {
            Vector3 pa = a.position, pb = b.position, pc = c.position;
            float lab = (pb - pa).magnitude, lcb = (pc - pb).magnitude;
            if (lab < 1e-4f || lcb < 1e-4f) return;
            Vector3 bendBefore = pb - Vector3.Lerp(pa, pc, lab / (lab + lcb));     // where the knee / elbow points now
            float lat = Mathf.Clamp((t - pa).magnitude, Mathf.Abs(lab - lcb) + 1e-3f, lab + lcb - 1e-3f);
            float ac_ab_0 = Mathf.Acos(Mathf.Clamp(Vector3.Dot((pc - pa).normalized, (pb - pa).normalized), -1f, 1f));
            float ba_bc_0 = Mathf.Acos(Mathf.Clamp(Vector3.Dot((pa - pb).normalized, (pc - pb).normalized), -1f, 1f));
            float ac_ab_1 = Mathf.Acos(Mathf.Clamp((lcb * lcb - lab * lab - lat * lat) / (-2f * lab * lat), -1f, 1f));
            float ba_bc_1 = Mathf.Acos(Mathf.Clamp((lat * lat - lab * lab - lcb * lcb) / (-2f * lab * lcb), -1f, 1f));
            Vector3 axis = Vector3.Cross(pc - pa, pb - pa);
            if (axis.sqrMagnitude < 1e-10f) return;                                  // (a dead straight limb: leave it)
            axis.Normalize();
            Quaternion aG = a.rotation, bG = b.rotation;
            var r0 = Quaternion.AngleAxis((ac_ab_1 - ac_ab_0) * Mathf.Rad2Deg, axis);
            var r1 = Quaternion.AngleAxis((ba_bc_1 - ba_bc_0) * Mathf.Rad2Deg, axis);
            a.rotation = r0 * aG;
            b.rotation = r1 * r0 * bG;
            // swing the bent chain onto the target
            Vector3 toC = c.position - pa, toT = t - pa;
            if (toC.sqrMagnitude > 1e-10f && toT.sqrMagnitude > 1e-10f) a.rotation = Quaternion.FromToRotation(toC, toT) * a.rotation;
            // keep the knee / elbow pointing the way it did
            Vector3 line = (c.position - pa).normalized;
            Vector3 now = Vector3.ProjectOnPlane(b.position - pa, line), want = Vector3.ProjectOnPlane(bendBefore, line);
            if (now.sqrMagnitude > 1e-8f && want.sqrMagnitude > 1e-8f)
                a.rotation = Quaternion.AngleAxis(Vector3.SignedAngle(now, want, line), line) * a.rotation;
        }

        /// <summary>Whether the creator character is drawn now (follows the survivor body's visibility).</summary>
        public bool Drawn => !_off;

        private bool _off, _shadowOnly;
        private readonly List<(Renderer renderer, ShadowCastingMode shadows)> _own = new List<(Renderer, ShadowCastingMode)>();
        private int _ownCount = -1;
        private readonly List<Renderer> _scratch = new List<Renderer>();
        private void MirrorHiding(bool off, bool shadowsOnly)
        {
            // parts attached later (a hairstyle, a hat) are picked up when the count of renderers changes
            _scratch.Clear(); if (Character) Character.GetComponentsInChildren(true, _scratch);
            int count = _scratch.Count;
            if (off == _off && shadowsOnly == _shadowOnly && count == _ownCount) return;
            if (count != _ownCount)
            {
                foreach (var (r, s) in _own) if (r) { r.forceRenderingOff = false; r.shadowCastingMode = s; }
                _own.Clear();
                foreach (var r in _scratch) _own.Add((r, r.shadowCastingMode));
                _ownCount = count;
            }
            _off = off; _shadowOnly = shadowsOnly;
            foreach (var (r, s) in _own)
            {
                if (!r) continue;
                r.forceRenderingOff = off || (shadowsOnly && s == ShadowCastingMode.Off);
                r.shadowCastingMode = shadowsOnly && s != ShadowCastingMode.Off ? ShadowCastingMode.ShadowsOnly : s;
            }
        }

        private void OnDestroy()
        {
            ShowSurvivorMeshes();
            _srcHandler?.Dispose(); _dstHandler?.Dispose();
            if (_srcAvatar) Kill(_srcAvatar);
        }

        private static void Kill(Object o) { if (Application.isPlaying) Destroy(o); else DestroyImmediate(o); }
    }
}
