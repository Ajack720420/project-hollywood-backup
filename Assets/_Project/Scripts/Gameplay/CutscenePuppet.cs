using System.Collections.Generic;
using Flint.WorldBuilder;
using ProjectHollywood.Motion;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// A character in the pre-match scene: a copy of a player's body taken from the player prefab, so it has no network, no collider
    /// and nothing the match can see, playing the same baked clips the characters play in a match. Its pose is worked out from the
    /// scene's time alone, nothing carried from frame to frame, so a hitch or a late start can't put it out of step with the camera.
    /// </summary>
    public sealed class CutscenePuppet
    {
        private sealed class Entry
        {
            public float at, blend, speed, offset;
            public MotionClipData clip;
            /// <summary>Set for a walk or a run: the feet follow the distance this appearance has really covered.</summary>
            public FlintCinematicActor walker;
        }

        public readonly Transform root;
        private readonly GameObject _visual;
        private readonly MotionPack _pack;
        private readonly MotionRigBinding _binding;
        private readonly Quaternion[] _pose, _from;
        private readonly List<Entry> _clips = new List<Entry>();
        private readonly List<float> _axeSwings = new List<float>();
        private readonly List<Renderer> _renderers = new List<Renderer>();
        private readonly List<Material> _owned = new List<Material>();
        private readonly Transform _head, _neck, _handL, _handR, _upperR, _lowerR, _upperL, _lowerL;
        private bool _visible = true;
        private Transform _phone, _axe;
        private TrailRenderer _axeTrail;
        private MaterialPropertyBlock _ghostBlock;

        // Diddy's recovered axe swing (the same clip and timing as the match's, SkeletalActionPresentation).
        private readonly RecoveredCharacterAnimation _axeSource;
        private readonly Transform[] _axeBones;
        private readonly Vector3[] _axePositions, _axeScales;
        private readonly Quaternion[] _axeRotations;
        private readonly Transform _axeSpine;
        private const float AxeContactInClip = 13f / 29.78632f;

        private FlintCinematicSequence _sequence;

        public bool Valid => _binding != null;
        public Vector3 Chest => root.position + Vector3.up * 1.2f;
        public Vector3 HandPosition => _handR != null ? _handR.position : Chest;

        public static NetworkPlayerCharacter PlayerPrefab()
        {
            var manager = Unity.Netcode.NetworkManager.Singleton;
            var prefab = manager != null ? manager.NetworkConfig.PlayerPrefab : null;
            return prefab != null ? prefab.GetComponent<NetworkPlayerCharacter>() : null;
        }

        private static GameObject VisualOf(NetworkPlayerCharacter prefab, bool hunter)
        {
            var visual = hunter ? prefab.hunterVisualRoot : prefab.survivorVisualRoot;
            if (visual != null) return visual;
            var found = prefab.transform.Find(hunter ? "HunterVisual" : "SurvivorVisual");
            return found != null ? found.gameObject : null;
        }

        public static CutscenePuppet Diddy(Transform parent, string name)
        {
            var prefab = PlayerPrefab();
            var source = prefab != null ? VisualOf(prefab, true) : null;
            return source != null ? new CutscenePuppet(source, parent, name, -1) : null;
        }

        public static CutscenePuppet Guest(Transform parent, string name, int look)
        {
            var prefab = PlayerPrefab();
            var source = prefab != null ? VisualOf(prefab, false) : null;
            return source != null ? new CutscenePuppet(source, parent, name, look) : null;
        }

        private CutscenePuppet(GameObject source, Transform parent, string name, int look)
        {
            var holder = new GameObject(name);
            holder.SetActive(false);   // so nothing on the copy wakes up before it's been stripped down
            holder.transform.SetParent(parent, false);
            root = holder.transform;
            _visual = Object.Instantiate(source, root, false);
            _visual.name = "Visual";
            _visual.transform.localPosition = source.transform.localPosition;
            _visual.transform.localRotation = source.transform.localRotation;
            _visual.transform.localScale = source.transform.localScale;
            _visual.SetActive(true);
            bool hunter = look < 0;
            string packName = "Hunter";
            if (!hunter && _visual.TryGetComponent<SurvivorLooks>(out var looks))
            {
                looks.Apply(look, true);
                packName = looks.PackName;
            }
            foreach (var behaviour in _visual.GetComponentsInChildren<Behaviour>(true))
                if (behaviour is Animation || behaviour is Animator || behaviour is RecoveredCharacterAnimation) behaviour.enabled = false;
            foreach (var collider in _visual.GetComponentsInChildren<Collider>(true)) Object.Destroy(collider);
            foreach (var body in _visual.GetComponentsInChildren<Rigidbody>(true)) Object.Destroy(body);
            var bat = _visual.transform.Find("EquippedBaseballBat");
            if (bat != null) Object.DestroyImmediate(bat.gameObject);
            if (hunter)
            {
                RecoveredHunterWeights.Ensure(_visual);
                var stub = _visual.transform.Find("EquippedWeaponAndOil");
                if (stub != null) Object.DestroyImmediate(stub.gameObject);
                // His original axe is baked into a skinned material slot; he holds the match's axe instead (OilArsenalPresentation).
                foreach (var info in _visual.GetComponentsInChildren<RecoveredModelInfo>(true))
                {
                    var renderer = info.GetComponent<SkinnedMeshRenderer>();
                    if (renderer == null || info.materialSlots == null) continue;
                    var materials = renderer.sharedMaterials;
                    for (int i = 0; i < materials.Length && i < info.materialSlots.Length; i++)
                        if (info.materialSlots[i] == "Axe") materials[i] = WeaponModelFactory.Material("Hidden");
                    renderer.sharedMaterials = materials;
                }
                _axe = WeaponModelFactory.Axe(_visual.transform);
                _axeTrail = WeaponFx.SwingTrail(_axe, new Vector3(.35f, .56f, 0f), true);
            }
            foreach (var skin in _visual.GetComponentsInChildren<SkinnedMeshRenderer>(true)) skin.updateWhenOffscreen = true;
            _renderers.AddRange(_visual.GetComponentsInChildren<Renderer>(true));

            _pack = MotionPack.Load(packName);
            _binding = MotionRigBinding.Bind(_visual, _pack);
            if (_binding != null)
            {
                _pose = new Quaternion[_pack.bones.Length];
                _from = new Quaternion[_pack.bones.Length];
            }
            foreach (var t in _visual.GetComponentsInChildren<Transform>(true))
            {
                switch (t.name)
                {
                    case "head": _head = t; break;
                    case "neck_01": _neck = t; break;
                    case "hand_l": _handL = t; break;
                    case "hand_r": _handR = t; break;
                    case "upperarm_r": _upperR = t; break;
                    case "lowerarm_r": _lowerR = t; break;
                    case "upperarm_l": _upperL = t; break;
                    case "lowerarm_l": _lowerL = t; break;
                }
            }
            if (hunter)
            {
                foreach (var animation in _visual.GetComponentsInChildren<RecoveredCharacterAnimation>(true))
                    if (animation.axeAttack != null) { _axeSource = animation; break; }
                if (_axeSource != null)
                {
                    _axeBones = _axeSource.GetComponentsInChildren<Transform>(true);
                    _axePositions = new Vector3[_axeBones.Length]; _axeScales = new Vector3[_axeBones.Length]; _axeRotations = new Quaternion[_axeBones.Length];
                    foreach (var bone in _axeBones)
                    {
                        string lower = bone.name.ToLowerInvariant();
                        if (lower == "spine_01" || lower == "cc_base_spine01") { _axeSpine = bone; break; }
                    }
                }
            }
            holder.SetActive(true);
            if (hunter) HunterCharacter.Dress(_visual);
        }

        /// <summary>Reads this character's clips out of the scene (see CutsceneStoryboard's clip cues).</summary>
        public void Learn(FlintCinematicSequence sequence, string actorPrefix)
        {
            _sequence = sequence;
            if (!Valid) return;
            _clips.Clear(); _axeSwings.Clear();
            foreach (var cue in sequence.cues)
            {
                if (cue.kind != FlintCinematicCueKind.Event || string.IsNullOrEmpty(cue.actorId) || !cue.actorId.StartsWith(actorPrefix + ".")) continue;
                float at = FlintCinematicEvaluation.CueTime(sequence, cue);
                if (cue.value == CutsceneStoryboard.AxeCue) { _axeSwings.Add(at); continue; }
                if (!cue.value.StartsWith(CutsceneStoryboard.ClipPrefix)) continue;
                var clip = _pack.Get(cue.value.Substring(CutsceneStoryboard.ClipPrefix.Length));
                if (clip == null) { Debug.LogWarning("Cutscene clip not in the pack: " + cue.value); continue; }
                _clips.Add(new Entry
                {
                    at = at, blend = cue.blendSeconds, offset = cue.offsetSeconds, speed = 1f, clip = clip,
                    walker = cue.durationSeconds > 0f && clip.nominalSpeed > .1f ? FlintCinematicEvaluation.FindActor(sequence, cue.actorId) : null,
                });
            }
            _clips.Sort((a, b) => a.at.CompareTo(b.at));
        }

        public void SetVisible(bool visible)
        {
            if (_visible == visible) return;
            _visible = visible;
            _visual.SetActive(visible);
            if (_phone != null && !visible) _phone.gameObject.SetActive(false);
        }

        public void Place(Vector3 position, Quaternion rotation) => root.SetPositionAndRotation(position, rotation);

        /// <summary>Puts the phone in their hand for the rest of the scene (EvidenceModels.BuildPhone).</summary>
        public void GivePhone()
        {
            if (_phone == null) _phone = EvidenceModels.BuildPhone(root);
        }

        private float ClipTime(Entry entry, float t)
        {
            if (entry.walker != null && _sequence != null)
            {
                Vector3 a = FlintCinematicEvaluation.ActorPosition(_sequence, entry.walker, entry.at), b = FlintCinematicEvaluation.ActorPosition(_sequence, entry.walker, t);
                a.y = b.y = 0f;
                return entry.offset + Vector3.Distance(a, b) / entry.clip.nominalSpeed;
            }
            return entry.offset + Mathf.Max(0f, t - entry.at);
        }

        /// <summary>The pose at this moment of the scene.</summary>
        public void Pose(float t, bool phoneUp)
        {
            if (!Valid || _clips.Count == 0) return;
            int index = -1;
            for (int i = 0; i < _clips.Count; i++) { if (_clips[i].at <= t) index = i; else break; }
            if (index < 0) index = 0;
            var entry = _clips[index];
            _pack.Sample(entry.clip, ClipTime(entry, t), _pose, out Vector3 pelvis);
            float since = t - entry.at;
            if (index > 0 && entry.blend > 0f && since < entry.blend)
            {
                var previous = _clips[index - 1];
                _pack.Sample(previous.clip, ClipTime(previous, t), _from, out Vector3 fromPelvis);
                float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(since / entry.blend));
                for (int i = 0; i < _pose.Length; i++) _pose[i] = Quaternion.Slerp(_from[i], _pose[i], k);
                pelvis = Vector3.Lerp(fromPelvis, pelvis, k);
            }
            _binding.Apply(_pose, pelvis, 1f);
            AxeOverlay(t);
            if (_axe != null)
            {
                WeaponGrip.Follow(_axe, _handR, root, new Vector3(.32f, 1.05f, .25f), new Vector3(.02f, 0f, 0f), AxeGrip, .8f);
                bool swinging = false;
                foreach (float at in _axeSwings) if (t - at > CombatTimeline.AxeContact - .1f && t - at < CombatTimeline.AxeContact + .12f) swinging = true;
                if (_axeTrail != null) { if (swinging && !_axeTrail.emitting) _axeTrail.Clear(); _axeTrail.emitting = swinging; }
            }
            if (_phone != null) HoldPhone(phoneUp);
        }

        private static readonly Vector3 AxeGrip = new Vector3(0f, 90f, -90f);

        // The swing owns the spine, shoulders and arms; the legs keep walking (as in SkeletalActionPresentation).
        private void AxeOverlay(float t)
        {
            if (_axeSource == null || _axeSwings.Count == 0) return;
            float elapsed = -1f;
            foreach (float at in _axeSwings) if (t >= at && t - at < CombatTimeline.AxeDuration) elapsed = t - at;
            if (elapsed < 0f) return;
            for (int i = 0; i < _axeBones.Length; i++)
            {
                _axePositions[i] = _axeBones[i].localPosition;
                _axeRotations[i] = _axeBones[i].localRotation;
                _axeScales[i] = _axeBones[i].localScale;
            }
            float sample = elapsed <= CombatTimeline.AxeContact ? elapsed / CombatTimeline.AxeContact * AxeContactInClip :
                Mathf.Lerp(AxeContactInClip, _axeSource.axeAttack.length, (elapsed - CombatTimeline.AxeContact) / (CombatTimeline.AxeDuration - CombatTimeline.AxeContact));
            _axeSource.axeAttack.SampleAnimation(_axeSource.gameObject, sample);
            float blend = Mathf.SmoothStep(0f, 1f, Mathf.Min(elapsed / .06f, (CombatTimeline.AxeDuration - elapsed) / .12f));
            for (int i = 0; i < _axeBones.Length; i++)
            {
                var bone = _axeBones[i];
                float weight = _axeSpine != null && (bone == _axeSpine || bone.IsChildOf(_axeSpine)) ? blend : 0f;
                bone.localPosition = Vector3.Lerp(_axePositions[i], bone.localPosition, weight);
                bone.localRotation = Quaternion.Slerp(_axeRotations[i], bone.localRotation, weight);
                bone.localScale = Vector3.Lerp(_axeScales[i], bone.localScale, weight);
            }
        }

        private void HoldPhone(bool phoneUp)
        {
            if (_handR == null || _head == null) return;
            _phone.gameObject.SetActive(true);
            Vector3 forward = root.forward;
            if (phoneUp)
            {
                // Held out in both hands at eye level, the screen towards them and the lens at what they're shooting.
                Vector3 at = _head.position + forward * .38f + root.right * .03f - Vector3.up * .04f;
                _phone.SetPositionAndRotation(at, Quaternion.LookRotation(-forward, Vector3.up));
                Vector3 down = Vector3.down + root.right * .55f - forward * .2f;
                ArmTo(_upperR, _lowerR, _handR, at + root.right * .05f - forward * .02f - Vector3.up * .05f, down);
                Vector3 downLeft = Vector3.down - root.right * .55f - forward * .2f;
                ArmTo(_upperL, _lowerL, _handL, at - root.right * .05f - forward * .02f - Vector3.up * .05f, downLeft);
            }
            else
            {
                Vector3 toHead = _head.position - _handR.position;
                Vector3 flat = Vector3.ProjectOnPlane(toHead, Vector3.up);
                _phone.SetPositionAndRotation(_handR.position + toHead * .12f, Quaternion.LookRotation(flat.sqrMagnitude > .0001f ? flat.normalized : forward, Vector3.up));
            }
        }

        // Two-bone reach: lays the elbow out towards a pole direction, then points the forearm at the target.
        private static void ArmTo(Transform upper, Transform lower, Transform hand, Vector3 target, Vector3 pole)
        {
            if (upper == null || lower == null || hand == null) return;
            Vector3 a = upper.position;
            float la = Vector3.Distance(a, lower.position), lb = Vector3.Distance(lower.position, hand.position);
            Vector3 to = target - a;
            float lt = Mathf.Clamp(to.magnitude, Mathf.Abs(la - lb) + .01f, la + lb - .002f);
            Vector3 dir = to.normalized;
            float along = (la * la - lb * lb + lt * lt) / (2f * lt);
            float rise = Mathf.Sqrt(Mathf.Max(0f, la * la - along * along));
            Vector3 up = Vector3.ProjectOnPlane(pole, dir);
            up = up.sqrMagnitude > 1e-4f ? up.normalized : Vector3.down;
            Vector3 elbow = a + dir * along + up * rise;
            upper.rotation = Quaternion.FromToRotation(lower.position - a, elbow - a) * upper.rotation;
            lower.rotation = Quaternion.FromToRotation(hand.position - lower.position, (a + dir * lt) - lower.position) * lower.rotation;
        }

        /// <summary>Turns the head towards a point, shared between neck and head and held to what a neck can do.</summary>
        public void Look(Vector3 point, float weight)
        {
            if (_head == null || _neck == null || weight <= .001f || !_visible) return;
            Vector3 to = point - _head.position;
            Vector3 flat = Vector3.ProjectOnPlane(to, Vector3.up);
            if (flat.sqrMagnitude < .01f) return;
            float yaw = Mathf.Clamp(Vector3.SignedAngle(Vector3.ProjectOnPlane(root.forward, Vector3.up), flat, Vector3.up), -70f, 70f) * weight;
            float pitch = Mathf.Clamp(-Mathf.Atan2(to.y, flat.magnitude) * Mathf.Rad2Deg, -28f, 38f) * weight;
            Vector3 side = Quaternion.AngleAxis(yaw, Vector3.up) * root.right;
            _neck.rotation = Quaternion.AngleAxis(yaw * .4f, Vector3.up) * Quaternion.AngleAxis(pitch * .4f, side) * _neck.rotation;
            _head.rotation = Quaternion.AngleAxis(yaw * .6f, Vector3.up) * Quaternion.AngleAxis(pitch * .6f, side) * _head.rotation;
        }

        /// <summary>Drawn as a glowing figure through walls, the way Diddy's X-ray shows a guest in a match.</summary>
        public void BecomeGhost(Material material)
        {
            if (material == null) return;
            foreach (var renderer in _renderers)
            {
                if (renderer == null) continue;
                var slots = new Material[renderer.sharedMaterials.Length];
                for (int i = 0; i < slots.Length; i++) slots[i] = material;
                renderer.sharedMaterials = slots;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        public void GhostStrength(int colorId, int strengthId, Color color, float strength)
        {
            _ghostBlock ??= new MaterialPropertyBlock();
            _ghostBlock.SetColor(colorId, color);
            _ghostBlock.SetFloat(strengthId, strength);
            foreach (var renderer in _renderers) if (renderer != null) renderer.SetPropertyBlock(_ghostBlock);
        }

        public void Destroy()
        {
            foreach (var material in _owned) if (material != null) Object.Destroy(material);
            if (root != null) Object.Destroy(root.gameObject);
        }
    }
}
