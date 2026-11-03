using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;

namespace ProjectHollywood.Motion
{
    // Presentation-only motion layer. It reads replicated character state (role, crouch, stun, health, action,
    // movement) and poses the character with baked clips from the active rig's MotionPack:
    //   base layer    - 8-way locomotion, crouch, injured, oil-slowed, airborne, vault, stun, death
    //   action layer  - bat swing / throw / oil-gun recoil on the upper body, timed to CombatTimeline
    //   hit layer     - flinch on the upper body when a confirmed hit lands
    // The hunter keeps the original recovered idle/walk/run for forward movement; the driver fades itself
    // out there. Nothing here moves the controller or can cause damage.
    public sealed class MotionDriver
    {
        private sealed class Rig
        {
            public MotionRigBinding binding;
            public MotionPack pack;
            public GameObject root;
            public Quaternion[] poseA, poseB, layer;
        }

        private readonly NetworkPlayerCharacter _actor;
        private readonly Rig _hunter;
        private Rig _survivor;
        private Rig _active;

        // Observed movement.
        private Vector3 _lastPosition; private bool _hasLast;
        private Vector3 _planarVelocity; private float _speed; private bool _moving;
        private float _verticalVelocity;
        private float _airTime, _airTopY, _landTimer = 99, _vaultTime, _slideTime;
        private bool _slideWasActive;
        private float _phoneWeight, _phoneTime;
        private bool _grounded = true, _tookOffRising, _vaultWasActive;
        private AirPose _airPose;
        private int _sector;

        // Base channel with a cross-fade from the previous clip.
        private MotionClipData _cur, _prev;
        private float _curTime, _prevTime, _blend = 1, _playSpeed = 1;
        private float _baseWeight; private bool _initialised;

        // Death presentation.
        private uint _deathSequence; private string _deathKey = "death_back";

        // Animation mechanics (MechanicsRules): a blend time forced by the current mechanic transition, and the
        // upper-body hold layers (carry, cart push) with their own weights and clocks.
        private float _blendOverride, _carryWeight, _pushWeight, _carryTime, _pushTime;
        // The dodge last seen, and a request to blend into the same clip again from the start (a chained dodge).
        private uint _dodgeSequence;
        private bool _restartClip;

        private static readonly RaycastHit[] Hits = new RaycastHit[8];
        private static readonly string[] HitKeys = { "hit_a", "hit_b", "hit_c", "hit_d" };
        public bool Ready => _hunter != null || _survivor != null;
        // Clip key the base layer is playing ("legacy" while the original recovered animation is in charge). For tests and diagnostics.
        public string CurrentKey { get; private set; } = "none";
        public float BaseWeight => _baseWeight;
        // Which hand interaction layer is currently drawn ("none" when idle). For tests and diagnostics.
        public string InteractionKey { get; private set; } = "none";
        // Which mechanic upper-body layer is drawn (carry, push, drink, reaction...), "none" when idle. For tests.
        public string MechanicsLayerKey { get; private set; } = "none";
        // How far the pelvis was moved onto the authored seat this frame (metres). For tests and diagnostics.
        public float SeatAlignment { get; private set; }
        public float AirTime => _airTime;
        public float Speed => _speed;

        public static MotionDriver Create(NetworkPlayerCharacter actor)
        {
            var driver = new MotionDriver(actor);
            return driver.Ready ? driver : null;
        }

        private MotionDriver(NetworkPlayerCharacter actor)
        {
            _actor = actor;
            _hunter = BuildRig(actor.hunterVisualRoot, "Hunter");
            _survivor = BuildRig(actor.survivorVisualRoot,
                actor.survivorVisualRoot && actor.survivorVisualRoot.TryGetComponent<SurvivorLooks>(out var looks) ? looks.PackName : "Survivor");
        }

        /// <summary>The survivor body changed character (SurvivorLooks): drive the same bones with that character's pack.</summary>
        public void UseSurvivorPack(string packName)
        {
            var rig = BuildRig(_actor.survivorVisualRoot, packName);
            if (rig == null) return;
            if (_active == _survivor) _active = null;
            _survivor = rig;
        }

        private static Rig BuildRig(GameObject root, string packName)
        {
            if (!root) return null;
            var pack = MotionPack.Load(packName);
            var binding = MotionRigBinding.Bind(root, pack);
            if (binding == null) return null;
            int n = pack.bones.Length;
            return new Rig { binding = binding, pack = pack, root = root, poseA = new Quaternion[n], poseB = new Quaternion[n], layer = new Quaternion[n] };
        }

        // Whether this driver animates the given situation for the currently active rig (otherwise the procedural fallback runs).
        public bool HandlesStun => _active != null && _active.pack.Get("idle_stun") != null;
        public bool HandlesHit => _active != null && _active.pack.Get("hit_a") != null;
        public bool HandlesElimination => _active != null && _active.pack.Get("death_back") != null;
        public bool HandlesAction(CharacterAction kind) => _active != null && ActionKey(kind) != null && _active.pack.Get(ActionKey(kind)) != null;
        private static string ActionKey(CharacterAction kind) =>
            kind == CharacterAction.Bat ? "bat_swing" : kind == CharacterAction.Throw ? "throw" : kind == CharacterAction.Fire ? "fire" : null;

        // A one-shot full-body clip another presenter plays over the base pose (Diddy's door kick). Call after Apply in the same
        // frame. Returns false when the active pack has no such clip; contact is the clip's key moment in seconds.
        public bool OverlayFullBody(string key, float time, float weight, out float duration, out float contact)
        {
            duration = contact = 0;
            var rig = _active;
            var clip = rig != null ? rig.pack.Get(key) : null;
            if (clip == null) return false;
            duration = clip.duration; contact = clip.contact > 0 ? clip.contact : clip.duration * 0.4f;
            if (weight <= 0.001f) return true;
            rig.pack.Sample(clip, Mathf.Clamp(time, 0f, clip.duration), rig.layer, out var pelvis);
            rig.binding.Apply(rig.layer, pelvis, weight);
            return true;
        }

        public void Apply(float dt)
        {
            var role = _actor.Role.Value;
            var rig = role == PlayerRole.Hunter ? _hunter : role == PlayerRole.Survivor ? _survivor : null;
            if (rig == null || !rig.root || !rig.root.activeInHierarchy) { _active = null; _hasLast = false; CurrentKey = "inactive"; return; }
            if (rig != _active) { _active = rig; ResetChannels(); }
            dt = Mathf.Clamp(dt, 0.00001f, 0.1f);
            Observe(dt);

            string key = SelectBase(rig, dt, out bool legacy, out float drivenTime, out bool driven);
            var clip = legacy ? null : rig.pack.Get(key);
            if (clip == null) legacy = true;
            CurrentKey = legacy ? "legacy" : key;
            float weightTarget = legacy ? 0 : 1;
            if (!_initialised) { _baseWeight = weightTarget; _initialised = true; }
            _baseWeight = Mathf.MoveTowards(_baseWeight, weightTarget, dt / (clip != null && clip.key.StartsWith("death") ? 0.06f : 0.15f));

            if (clip != null) AdvanceBase(clip, dt, driven, drivenTime);
            if (_baseWeight > 0.001f && _cur != null)
            {
                SampleBase(rig, out var pelvis);
                rig.binding.Apply(rig.poseA, pelvis, _baseWeight);
                AlignPelvisToSeat(rig);
                SinkIntoWater(rig, dt);
            }
            else _swimSink = 0;

            InteractionKey = "none";
            MechanicsLayerKey = "none";
            if (_actor.IsAlive.Value && !_vaultWasActive)
            {
                // Afloat, the upper-body layers (carrying, reactions, hand interactions) would fold a swimmer's body; only
                // combat (swings, flinches) still shows, and only while treading upright.
                bool afloat = _cur != null && (_cur.key == "swim" || _cur.key == "swim_idle");
                if (!afloat) { ApplyMechanicsLayers(rig, dt); ApplyInteractionLayer(rig, dt); }
                if (!_actor.IsKnockedDown && !_actor.ShownDodging && !(afloat && _cur.key == "swim")) { ApplyActionLayer(rig); ApplyHitLayer(rig); }
            }
            if (rig == _hunter) RelaxHunterArms(rig);
        }

        // Diddy's recovered idle/walk/run hold his arms well out from his sides with the elbows flared. While an arm hangs
        // down, pull it in toward his side; raised arms (swings, throws, aiming the oil gun) are left as they are.
        private const float ArmRestOutward = 6f, UpperArmPull = .65f, ForearmPull = .4f;
        private Transform[] _hunterArm;
        private readonly Quaternion[] _armWritten = new Quaternion[4];

        private void RelaxHunterArms(Rig rig)
        {
            if (_hunterArm == null)
            {
                _hunterArm = new Transform[6];
                string[] names = { "upperarm_l", "lowerarm_l", "hand_l", "upperarm_r", "lowerarm_r", "hand_r" };
                foreach (var t in rig.root.GetComponentsInChildren<Transform>(true))
                {
                    int i = System.Array.IndexOf(names, t.name);
                    if (i >= 0 && !_hunterArm[i]) _hunterArm[i] = t;
                }
            }
            for (int side = 0; side < 2; side++)
            {
                Transform upper = _hunterArm[side * 3], lower = _hunterArm[side * 3 + 1], hand = _hunterArm[side * 3 + 2];
                if (!upper || !lower || !hand) continue;
                // Nothing rewrote the arm since our last correction (an off-screen legacy clip): don't stack another one.
                if (upper.localRotation == _armWritten[side * 2]) continue;
                Vector3 outward = side == 0 ? -_actor.transform.right : _actor.transform.right;
                PullIn(upper, hand.position, outward, UpperArmPull, side * 2);
                PullIn(lower, hand.position, outward, ForearmPull, side * 2 + 1);
                SwivelElbow(upper, lower, hand, outward, side * 2);
            }
        }

        // Hands resting near the hips (doors, strafing, the shout) left the elbows sticking straight out to the side.
        // Turn the arm about the shoulder-to-hand line so the elbow points back instead; the hand stays where it was.
        private const float ElbowSwivel = .6f;

        private void SwivelElbow(Transform upper, Transform lower, Transform hand, Vector3 outward, int slot)
        {
            Vector3 s = upper.position, axis = hand.position - s;
            float length = axis.magnitude;
            if (length < .1f) return;
            axis /= length;
            if (-axis.y < .35f) return;
            Vector3 elbow = Vector3.ProjectOnPlane(lower.position - s, axis);
            Vector3 back = Vector3.ProjectOnPlane(-_actor.transform.forward * .9f + outward * .3f, axis);
            if (elbow.sqrMagnitude < 1e-4f || back.sqrMagnitude < 1e-4f || Vector3.Dot(elbow.normalized, outward) < .35f) return;
            upper.rotation = Quaternion.AngleAxis(Vector3.SignedAngle(elbow, back, axis) * ElbowSwivel, axis) * upper.rotation;
            _armWritten[slot] = upper.localRotation;
        }

        private void PullIn(Transform bone, Vector3 end, Vector3 outward, float pull, int slot)
        {
            Vector3 d = end - bone.position; float length = d.magnitude;
            if (length < .05f) return;
            d /= length;
            float hanging = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.55f, .85f, -d.y));
            float excess = Vector3.Dot(d, outward) - Mathf.Sin(ArmRestOutward * Mathf.Deg2Rad);
            if (hanging <= 0f || excess <= 0f) { _armWritten[slot] = bone.localRotation; return; }
            Vector3 target = (d - outward * (excess * pull * hanging)).normalized;
            bone.rotation = Quaternion.FromToRotation(d, target) * bone.rotation;
            _armWritten[slot] = bone.localRotation;
        }

        private void ResetChannels() { _cur = _prev = null; _blend = 1; _baseWeight = 0; _initialised = false; _hasLast = false; _airTime = 0; _landTimer = 99; _airPose = AirPose.None; }

        // ---------------------------------------------------------------- observation
        private void Observe(float dt)
        {
            Vector3 pos = _actor.transform.position;
            if (_hasLast)
            {
                Vector3 delta = pos - _lastPosition;
                if (delta.magnitude > 3f) delta = Vector3.zero;   // teleport / respawn
                Vector3 v = delta / dt;
                _verticalVelocity = Mathf.Lerp(_verticalVelocity, v.y, 1 - Mathf.Exp(-20 * dt));
                v.y = 0;
                _planarVelocity = Vector3.Lerp(_planarVelocity, v, 1 - Mathf.Exp(-14 * dt));
            }
            else { _planarVelocity = Vector3.zero; _verticalVelocity = 0; }
            _lastPosition = pos; _hasLast = true;
            _speed = _planarVelocity.magnitude;
            _moving = _moving ? _speed > 0.25f : _speed > 0.5f;

            bool groundedNow = ProbeGround(pos);
            if (groundedNow) { if (!_grounded && AirMotionRules.HardLanding(_airTopY - pos.y)) { _landTimer = 0; } _airTime = 0; }
            else
            {
                if (_airTime <= 0.001f) { _tookOffRising = _verticalVelocity > 1.2f; _airTopY = pos.y; }
                _airTopY = Mathf.Max(_airTopY, pos.y);
                _airTime += dt; _landTimer = 99;
            }
            _grounded = groundedNow || _airTime < 0.12f;
            _airPose = AirMotionRules.Pose(_airTime, _tookOffRising);
            _landTimer += dt;

            bool vaulting = _actor.VaultPresentation.Value || _actor.IsVaulting;
            if (vaulting) { if (!_vaultWasActive) _vaultTime = 0; _vaultTime += dt; }
            _vaultWasActive = vaulting;

            bool sliding = _actor.IsOilSliding.Value;
            if (sliding) { if (!_slideWasActive) _slideTime = 0; _slideTime += dt; }
            _slideWasActive = sliding;
        }

        private bool ProbeGround(Vector3 pos)
        {
            Vector3 origin = pos + Vector3.up * 0.3f;
            int count = Physics.RaycastNonAlloc(origin, Vector3.down, Hits, 0.3f + 0.4f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var hit = Hits[i];
                if (hit.collider.transform.IsChildOf(_actor.transform)) continue;
                if (hit.collider.GetComponentInParent<NetworkPlayerCharacter>() != null) continue;
                return true;
            }
            return false;
        }

        // ---------------------------------------------------------------- base selection
        private string SelectBase(Rig rig, float dt, out bool legacy, out float drivenTime, out bool driven)
        {
            legacy = false; drivenTime = 0; driven = false; _playSpeed = 1; _blendOverride = 0;
            bool hunter = rig == _hunter;

            if (_actor.EliminationVisible && rig.pack.Get("death_back") != null)
            {
                var state = _actor.ActionState.Value;
                if (state.sequence != _deathSequence) { _deathSequence = state.sequence; _deathKey = PickDeath(); }
                var clip = rig.pack.Get(_deathKey);
                driven = true; drivenTime = _actor.ActionElapsed * clip.duration / Mathf.Max(0.3f, state.duration);
                return _deathKey;
            }
            if (!_actor.IsAlive.Value) { legacy = true; return null; }
            string deal = SelectDealBase(rig, out bool dealDriven, out float dealTime);
            if (deal != null) { driven = dealDriven; drivenTime = dealTime; return deal; }

            if (_vaultWasActive && rig.pack.Get("vault") != null)
            {
                var clip = rig.pack.Get("vault");
                float vaultSeconds = GameConfig.Instance != null ? Mathf.Max(0.2f, GameConfig.Instance.vaultDurationSeconds) : 0.45f;
                driven = true; drivenTime = _vaultTime * clip.duration / vaultSeconds;
                return "vault";
            }
            if (_slideWasActive && rig.pack.Get("oil_slide") != null)
            {
                // Dragged along the floor by the oil gun: drop into the slide pose and hold it for the whole pull.
                driven = true; drivenTime = _slideTime;
                return "oil_slide";
            }
            // Afloat, the swim clips win over reactions, emotes and the like (they are all standing poses).
            if (_actor.IsSwimming && rig.pack.Get("swim_idle") != null)
            {
                var stroke = rig.pack.Get("swim");
                if (!_moving || stroke == null) return "swim_idle";
                if (stroke.nominalSpeed > 0.2f) _playSpeed = Mathf.Clamp(_speed / stroke.nominalSpeed, 0.8f, 2.2f);
                return "swim";
            }
            string mechanic = SelectMechanicsBase(rig, out bool mechanicDriven, out float mechanicTime);
            if (mechanic != null) { driven = mechanicDriven; drivenTime = mechanicTime; return mechanic; }
            // AirMotionRules: a jump plays its take-off and holds it on the way down; short drops keep the
            // walk/run going; only long falls get the falling loop.
            if (_airPose == AirPose.Fall) return "air";
            if (_airPose == AirPose.Jump)
            {
                var jump = rig.pack.Get("jump");
                if (jump != null) { driven = true; drivenTime = AirMotionRules.JumpClipTime(_airTime, jump.duration); return "jump"; }
            }
            var land = rig.pack.Get("land");
            if (land != null && _landTimer < land.duration / 1.5f && _speed < 3.2f && !_actor.IsStunned.Value)
            { driven = true; drivenTime = _landTimer * 1.5f; return "land"; }

            if (_actor.IsStunned.Value) return "idle_stun";

            bool crouching = _actor.IsCrouching.Value, slowed = _actor.IsOilSlowed.Value;
            var cfg = GameConfig.Instance;
            bool injured = !hunter && cfg != null && _actor.Health.Value <= cfg.survivorMaxHealth * 0.5f;

            if (!_moving)
            {
                string idle = crouching ? "idle_crouch" : slowed ? "idle_drunk" : injured ? "idle_injured" : "idle";
                if (hunter && idle == "idle") legacy = true;
                return idle;
            }

            // Direction of travel relative to facing, with hysteresis so diagonals do not flicker.
            Vector3 local = Quaternion.Inverse(_actor.transform.rotation) * _planarVelocity;
            float angle = Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg;
            int target = Mathf.RoundToInt(angle / 45f); if (target < 0) target += 8; target %= 8;
            float centre = _sector * 45f; if (centre > 180) centre -= 360;
            if (Mathf.Abs(Mathf.DeltaAngle(angle, centre)) > 29f) _sector = target;
            bool forwardish = _sector == 0 || _sector == 1 || _sector == 7;

            if (hunter && !crouching && forwardish) { legacy = true; return null; }   // original killer walk / run

            string result;
            if (crouching)
                result = _sector == 2 ? "crouch_r" : _sector == 6 ? "crouch_l" : forwardish ? "crouch_f" : "crouch_b";
            else if (slowed) result = "drunk_walk";
            else if (forwardish)
            {
                if (_sector == 0)
                    result = _speed < 2.3f ? (injured ? "injured_walk" : "walk_f") : _speed < 4.3f ? (injured ? "injured_run" : "run_f") : (injured ? "injured_run" : "sprint_f");
                else
                    result = _speed < 2.3f ? (injured ? "injured_walk" : "walk_f") : (_sector == 1 ? "run_fb" : "run_fa");
            }
            else
                result = _sector == 2 ? "run_r" : _sector == 6 ? "run_l" : _sector == 4 ? "run_b" : _sector == 3 ? "run_ba" : "run_bb";

            var chosen = rig.pack.Get(result);
            if (chosen != null && chosen.nominalSpeed > 0.2f) _playSpeed = Mathf.Clamp(_speed / chosen.nominalSpeed, 0.55f, result == "sprint_f" ? 1.3f : 1.75f);
            return result;
        }

        private string PickDeath()
        {
            // Fall away from whoever struck the blow: nearest living hunter.
            NetworkPlayerCharacter killer = null; float best = float.MaxValue;
            foreach (var other in Object.FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None))
            {
                if (other == _actor || other.Role.Value != PlayerRole.Hunter) continue;
                float d = (other.transform.position - _actor.transform.position).sqrMagnitude;
                if (d < best) { best = d; killer = other; }
            }
            if (killer == null) return "death_back";
            Vector3 local = Quaternion.Inverse(_actor.transform.rotation) * (killer.transform.position - _actor.transform.position);
            if (Mathf.Abs(local.z) >= Mathf.Abs(local.x)) return local.z >= 0 ? "death_back" : "death_fwd";
            return local.x >= 0 ? "death_left" : "death_right";
        }

        // ---------------------------------------------------------------- base channel
        private void AdvanceBase(MotionClipData clip, float dt, bool driven, float drivenTime)
        {
            if (clip != _cur || _restartClip)
            {
                _restartClip = false;
                float phase = 0;
                if (_cur != null && _cur.loop && clip.loop && !driven && FamilyOf(_cur.key) == FamilyOf(clip.key)) phase = _curTime / _cur.duration;
                _prev = _cur; _prevTime = _curTime; _blend = _prev == null ? 1 : 0;
                _cur = clip; _curTime = phase * clip.duration;
            }
            float blendTime = _blendOverride > 0 ? _blendOverride : driven ? 0.08f : 0.18f;
            _blend = Mathf.MoveTowards(_blend, 1, dt / blendTime);
            if (driven) _curTime = Mathf.Min(drivenTime, clip.duration);
            else _curTime += dt * _playSpeed;
            if (_prev != null) { _prevTime += dt * (_prev.loop ? _playSpeed : 1); if (_blend >= 1) _prev = null; }
        }

        private static string FamilyOf(string key) { int i = key.IndexOf('_'); return i < 0 ? key : key.Substring(0, i); }

        private void SampleBase(Rig rig, out Vector3 pelvis)
        {
            rig.pack.Sample(_cur, _curTime, rig.poseA, out pelvis);
            if (_prev != null && _blend < 1)
            {
                rig.pack.Sample(_prev, _prevTime, rig.poseB, out var prevPelvis);
                float t = Mathf.SmoothStep(0, 1, _blend);
                for (int i = 0; i < rig.poseA.Length; i++) rig.poseA[i] = Quaternion.Slerp(rig.poseB[i], rig.poseA[i], t);
                pelvis = Vector3.Lerp(prevPelvis, pelvis, t);
            }
        }

        // ---------------------------------------------------------------- upper-body layers
        private static string InteractionClipKey(InteractionKind kind)
        {
            switch (kind)
            {
                case InteractionKind.Door: return "interact_door";
                case InteractionKind.Pickup: case InteractionKind.Shred: return "interact_pickup";
                case InteractionKind.Heal: return "interact_heal";
                case InteractionKind.Shout: return "interact_shout";
                default: return null;
            }
        }

        // Hand interactions (doors, pickups, healing, shouting, the payphone leak) play on the upper body, so the
        // character can keep moving while doing them. Timing comes from the replicated InteractionState.
        private void ApplyInteractionLayer(Rig rig, float dt)
        {
            // Sending at the uplink, or lining up a photo of the evidence: the phone is up.
            bool phone = (_actor.UploadProgress.Value > 0f || _actor.PhotoProgress.Value > 0f) && !_actor.ActionBusy;
            _phoneWeight = Mathf.MoveTowards(_phoneWeight, phone ? 1 : 0, dt / 0.25f);
            var phoneClip = _phoneWeight > 0.001f ? rig.pack.Get("interact_phone") : null;
            if (phoneClip != null)
            {
                _phoneTime += dt;
                rig.pack.Sample(phoneClip, _phoneTime, rig.layer, out _);
                rig.binding.Apply(rig.layer, Vector3.zero, Mathf.SmoothStep(0, 1, _phoneWeight), rig.binding.upperBody);
                InteractionKey = "interact_phone";
            }
            else if (!phone) _phoneTime = 0;

            if (!_actor.InteractionBusy) return;
            var state = _actor.Interaction.Value;
            string key = InteractionClipKey(state.kind);
            var clip = key != null ? rig.pack.Get(key) : null;
            if (clip == null) return;
            float e = _actor.InteractionElapsed, d = Mathf.Max(0.2f, state.duration);
            float weight = Mathf.SmoothStep(0, 1, Mathf.Clamp01(Mathf.Min(e / 0.12f, (d - e) / 0.22f)));
            rig.pack.Sample(clip, Mathf.Min(e / d * clip.duration, clip.duration), rig.layer, out _);
            rig.binding.Apply(rig.layer, Vector3.zero, weight, rig.binding.upperBody);
            InteractionKey = key;
        }

        private void ApplyActionLayer(Rig rig)
        {
            if (!_actor.ActionBusy) return;
            var state = _actor.ActionState.Value;
            string key = ActionKey(state.kind);
            var clip = key != null ? rig.pack.Get(key) : null;
            if (clip == null) return;
            float contact, duration;
            switch (state.kind)
            {
                case CharacterAction.Bat: contact = CombatTimeline.BatContact; duration = CombatTimeline.BatDuration; break;
                case CharacterAction.Throw: contact = CombatTimeline.ThrowContact; duration = CombatTimeline.ThrowDuration; break;
                default: contact = CombatTimeline.FireContact; duration = CombatTimeline.FireDuration; break;
            }
            float e = _actor.ActionElapsed, clipContact = clip.contact > 0 ? clip.contact : clip.duration * 0.4f;
            // Map the authoritative strike moment onto the clip's own strike moment.
            float t = e <= contact ? e / contact * clipContact : clipContact + (e - contact) / Mathf.Max(0.01f, duration - contact) * (clip.duration - clipContact);
            float weight = Mathf.SmoothStep(0, 1, Mathf.Clamp01(Mathf.Min(e / 0.07f, (duration - e) / 0.14f)));
            rig.pack.Sample(clip, Mathf.Min(t, clip.duration), rig.layer, out _);
            rig.binding.Apply(rig.layer, Vector3.zero, weight, rig.binding.upperBody);
        }

        private void ApplyHitLayer(Rig rig)
        {
            float since = (float)(_actor.PresentationTime - _actor.HitReactionAt.Value);
            if (since < 0 || since > 1.2f) return;
            int variant = (int)(System.Math.Abs(_actor.HitReactionAt.Value) * 1000) % 4;
            var clip = rig.pack.Get(HitKeys[variant]);
            if (clip == null) return;
            const float speed = 1.35f;
            float t = since * speed;
            if (t >= clip.duration) return;
            float weight = Mathf.SmoothStep(0, 1, Mathf.Clamp01(Mathf.Min(t / 0.05f, (clip.duration - t) / 0.30f))) * 0.85f;
            rig.pack.Sample(clip, t, rig.layer, out _);
            rig.binding.Apply(rig.layer, Vector3.zero, weight, rig.binding.upperBody);
        }

        // ---------------------------------------------------------------- animation mechanics
        public static string EmoteClipKey(EmoteId id) => MechanicsRules.TryGetEmote(id, out var e) ? e.clip : null;

        // Maps a timed action's elapsed time onto its clip: one-shots are stretched to the replicated duration, loops run
        // at recorded speed. Every peer derives the same pose from server time, so a late joiner sees the right phase.
        private static float Fit(MotionClipData clip, float elapsed, float duration) =>
            clip == null ? 0 : clip.loop ? elapsed : Mathf.Min(clip.duration, elapsed / Mathf.Max(.01f, duration) * clip.duration);

        // The 360 Deal (DealRules), guests only: the forward fall and then the prone crawl while down (barely moving when
        // they lie still), sat in Diddy's arms, writing at the signing table, and the get-up once back on their feet.
        private string SelectDealBase(Rig rig, out bool driven, out float time)
        {
            driven = false; time = 0;
            if (rig != _survivor) return null;
            var deal = _actor.Deal.Value;
            switch (deal.stage)
            {
                case DealStage.Downed:
                    var fall = rig.pack.Get("death_fwd");
                    float since = _actor.DealSince;
                    if (fall != null && since < DealRules.FallSeconds) { driven = true; time = Mathf.Min(fall.duration, since / DealRules.FallSeconds * fall.duration); return "death_fwd"; }
                    var crawl = rig.pack.Get("deal_crawl");
                    if (crawl == null) return null;
                    _blendOverride = .45f;
                    _playSpeed = _moving && crawl.nominalSpeed > .05f ? Mathf.Clamp(_speed / crawl.nominalSpeed, .5f, 2f) : .12f;
                    return "deal_crawl";
                case DealStage.Carried:
                    _blendOverride = .3f;
                    return rig.pack.Get("seat_idle") != null ? "seat_idle" : null;
                case DealStage.Tabled:
                    _blendOverride = .3f;
                    return rig.pack.Get("deal_sign") != null ? "deal_sign" : null;
            }
            var up = rig.pack.Get("oil_get_up");
            if (_actor.DealRising && up != null)
            {
                driven = true; _blendOverride = .3f;
                time = Mathf.Min(up.duration, (float)(_actor.PresentationTime - deal.risen) / DealRules.GetUpSeconds * up.duration);
                return "oil_get_up";
            }
            return null;
        }

        // Full-body mechanic clips from the replicated BodyAction/Hold (ShownBodyAction: on a guest's own client, a dodge of
        // theirs that runs ahead of the host). Null falls through to airborne/stun/locomotion.
        private string SelectMechanicsBase(Rig rig, out bool driven, out float time)
        {
            driven = true; time = 0;
            var state = _actor.ShownBodyAction; bool busy = _actor.ShownBodyActionBusy; float e = _actor.ShownBodyActionElapsed;
            if (busy && state.kind == BodyActionKind.OilKnockdown)
            {
                var phase = MechanicsRules.Knockdown(state.variant, e, out float phaseTime);
                string fall = state.variant == MechanicsRules.StumbleKnockdown ? "oil_stumble_back" : "oil_slip";
                // The fall's end pose eases into the get-up's first frame across the "down" window.
                _blendOverride = MechanicsRules.KnockdownDown(state.variant);
                if (phase == MechanicsRules.KnockdownPhase.Falling)
                { time = Fit(rig.pack.Get(fall), phaseTime, MechanicsRules.KnockdownFall(state.variant)); return fall; }
                time = phase == MechanicsRules.KnockdownPhase.GettingUp ? Fit(rig.pack.Get("oil_get_up"), phaseTime, MechanicsRules.KnockdownGetUpSeconds(state.variant)) : 0;
                return "oil_get_up";
            }
            if (busy && state.kind == BodyActionKind.Dodge)
            {
                var kind = EvadeRules.KindOf(state.variant);
                string key = kind == DodgeDirection.Left ? "dodge_left" : kind == DodgeDirection.Right ? "dodge_right" : "dodge_forward";
                // Through the same warp the host moves the capsule along (EvadeRules): wind-up skipped, burst first.
                var clip = rig.pack.Get(key);
                time = clip != null ? clip.duration * EvadeRules.ClipPhase(EvadeRules.Envelope(kind), e / Mathf.Max(.01f, state.duration)) : 0;
                // A dodge chained out of another one of the same kind starts its clip again from a blend, not a pop.
                if (state.sequence != _dodgeSequence) { _dodgeSequence = state.sequence; _restartClip = _cur != null && _cur.key == key; }
                return key;
            }
            if (_actor.Hold.Value.kind == HoldKind.Seat)
            {
                string key = busy && state.kind == BodyActionKind.SeatEnter ? "seat_enter" : busy && state.kind == BodyActionKind.SeatExit ? "seat_exit"
                    : busy && state.kind == BodyActionKind.Drink ? "seat_drink" : "seat_idle";
                if (key == "seat_idle") { driven = false; return key; }
                _blendOverride = .25f;
                time = Fit(rig.pack.Get(key), e, state.duration);
                return key;
            }
            if (!busy || _actor.Hold.Value.kind != HoldKind.None) return null;
            string standing = null; float span = state.duration;
            switch (state.kind)
            {
                // The host ends emotes and shelf searches as soon as the player moves, so they are always full-body here;
                // reactions and the stagger can happen on the run and drop to the upper body then.
                case BodyActionKind.Emote: standing = EmoteClipKey((EmoteId)state.variant); break;
                case BodyActionKind.Search: if (state.variant == (byte)SearchKind.Shelf) standing = "store_search_high"; break;
                // Kneeling beside a downed teammate; bent over the desk ripping up a teammate's contract.
                case BodyActionKind.DealHelp: standing = "deal_kneel"; break;
                case BodyActionKind.DealFree: standing = "interact_pickup"; break;
                case BodyActionKind.Reaction: if (!_moving) standing = state.variant == (byte)ReactionKind.Fear ? "react_fear" : "react_disappointed"; break;
                case BodyActionKind.OilStumble: if (!_moving) { standing = "oil_stumble_back"; span = state.duration * (rig.pack.Get("oil_stumble_back")?.duration ?? 1) / MechanicsRules.StumbleClipSeconds; } break;
            }
            if (standing == null || rig.pack.Get(standing) == null) return null;
            _blendOverride = .2f;
            time = Fit(rig.pack.Get(standing), e, span);
            return standing;
        }

        // Swimming: sinks the posed body into the pool (presentation only) so a treading head, or a stroking back, sits at
        // the waterline. The sink follows its target slowly so the clips keep their own bob, and the feet never go
        // through the sloping pool floor. Sinking in and climbing out blend over SwimRules.BlendSeconds.
        private float _swimWeight, _swimSink, _swimStroke;
        private Transform _swimHead;
        public float SwimSink => _swimSink * Mathf.SmoothStep(0, 1, _swimWeight);

        private void SinkIntoWater(Rig rig, float dt)
        {
            var water = _actor.IsSwimming ? SwimWater.At(_actor.transform.position) : null;
            _swimWeight = Mathf.MoveTowards(_swimWeight, water != null ? 1f : 0f, dt / SwimRules.BlendSeconds);
            if (_swimWeight <= 0f) { _swimSink = 0; return; }
            var pelvis = rig.binding.pelvis;
            if (water != null)
            {
                if (_swimHead == null || !_swimHead.IsChildOf(rig.root.transform))
                    foreach (var bone in rig.binding.bones) if (bone != null && bone.name == "head") { _swimHead = bone; break; }
                bool stroking = _cur != null && _cur.key == "swim";
                _swimStroke = Mathf.MoveTowards(_swimStroke, stroking ? 1f : 0f, dt / .25f);
                if (_swimHead != null && _swimStroke > 0f)
                {
                    // Level the stroke: turn the whole posed body about the pelvis so the head rides just above it.
                    float level = SwimRules.LevelCorrection(_swimHead.position - pelvis.position, _actor.transform.forward) * _swimStroke * _swimWeight;
                    pelvis.rotation = Quaternion.AngleAxis(-level, _actor.transform.right) * pelvis.rotation;
                }
                float headY = _swimHead != null ? _swimHead.position.y : pelvis.position.y + .5f;
                float wanted = Mathf.Lerp(SwimRules.WantedSink(false, pelvis.position.y, headY, water.waterline),
                    SwimRules.WantedSink(true, pelvis.position.y, headY, water.waterline), _swimStroke);
                wanted = SwimRules.ClampToFloor(wanted, pelvis.position.y, water.FloorAt(_actor.transform.position));
                _swimSink = _swimSink <= 0f ? wanted : Mathf.Lerp(_swimSink, wanted, 1 - Mathf.Exp(-SwimRules.SinkFollow * dt));
            }
            pelvis.position += Vector3.down * SwimSink;
        }

        // Moves the posed pelvis onto the seat's authored pelvis target (presentation only): fully while seated or
        // sipping, phased in as the sit-down lands and out as the stand-up lifts off.
        private void AlignPelvisToSeat(Rig rig)
        {
            SeatAlignment = 0;
            if (_actor.Hold.Value.kind != HoldKind.Seat || rig.binding.pelvis == null || _cur == null) return;
            var seat = ProjectHollywood.Interaction.SeatInteractable.ById(_actor.Hold.Value.id);
            if (seat == null) return;
            float t = _actor.BodyActionBusy ? _actor.BodyActionElapsed / Mathf.Max(.01f, _actor.BodyAction.Value.duration) : 1;
            float weight = _cur.key == "seat_enter" ? Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.45f, .85f, t))
                : _cur.key == "seat_exit" ? 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.1f, .5f, t))
                : _cur.key == "seat_idle" || _cur.key == "seat_drink" ? 1 : 0;
            weight *= _baseWeight;
            if (weight <= 0.001f) return;
            Vector3 delta = Vector3.ClampMagnitude(seat.PelvisTarget - rig.binding.pelvis.position, .35f) * weight;
            rig.binding.pelvis.position += delta;
            SeatAlignment = delta.magnitude;
        }

        private void ApplyUpper(Rig rig, string key, float time, float weight)
        {
            var clip = rig.pack.Get(key);
            if (clip == null || weight <= 0.001f) return;
            rig.pack.Sample(clip, time, rig.layer, out _);
            rig.binding.Apply(rig.layer, Vector3.zero, weight, rig.binding.upperBody);
            MechanicsLayerKey = key;
        }

        // Upper-body mechanic layers over locomotion: carrying a carton, pushing the cart (legs keep walking), a
        // standing sip, patting pockets, and emotes/reactions caught while moving.
        private void ApplyMechanicsLayers(Rig rig, float dt)
        {
            var hold = _actor.Hold.Value.kind; var state = _actor.BodyAction.Value; bool busy = _actor.BodyActionBusy; float e = _actor.BodyActionElapsed;

            // A carton, or (Diddy) a guest carried in his arms.
            _carryWeight = Mathf.MoveTowards(_carryWeight, hold == HoldKind.Carton || _actor.IsCarryingGuest ? 1 : 0, dt / .2f);
            if (_carryWeight > 0.001f) { _carryTime += dt; ApplyUpper(rig, "store_carry", _carryTime, Mathf.SmoothStep(0, 1, _carryWeight)); }
            else _carryTime = 0;

            bool pushing = hold == HoldKind.Cart;
            _pushWeight = Mathf.MoveTowards(_pushWeight, pushing ? 1 : 0, dt / .25f);
            if (pushing && busy && state.kind == BodyActionKind.PushEnter)
                ApplyUpper(rig, "store_push_enter", Fit(rig.pack.Get("store_push_enter"), e, state.duration), Mathf.SmoothStep(0, 1, Mathf.Clamp01(e / .2f)));
            else if (pushing && busy && state.kind == BodyActionKind.PushExit)
                ApplyUpper(rig, "store_push_exit", Fit(rig.pack.Get("store_push_exit"), e, state.duration), 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.6f, 1f, e / Mathf.Max(.01f, state.duration))));
            else if (_pushWeight > 0.001f)
            {
                var loop = rig.pack.Get("store_push_loop");
                float rate = loop != null && loop.nominalSpeed > .05f ? Mathf.Clamp(_speed / loop.nominalSpeed, .25f, 2.5f) : 1;
                _pushTime += dt * rate;
                ApplyUpper(rig, "store_push_loop", _pushTime, Mathf.SmoothStep(0, 1, _pushWeight));
            }
            else _pushTime = 0;

            if (!busy || hold == HoldKind.Seat) return;
            float fade = Mathf.SmoothStep(0, 1, Mathf.Clamp01(Mathf.Min(e / .15f, (state.duration - e) / .3f)));
            switch (state.kind)
            {
                case BodyActionKind.Drink:
                    ApplyUpper(rig, "interact_heal", Fit(rig.pack.Get("interact_heal"), e, state.duration), fade); break;
                case BodyActionKind.Search when state.variant == (byte)SearchKind.Pockets:
                    ApplyUpper(rig, "store_search_pockets", Fit(rig.pack.Get("store_search_pockets"), e, state.duration), fade); break;
                case BodyActionKind.Reaction when _moving:
                    ApplyUpper(rig, state.variant == (byte)ReactionKind.Fear ? "react_fear" : "react_disappointed",
                        Fit(rig.pack.Get(state.variant == (byte)ReactionKind.Fear ? "react_fear" : "react_disappointed"), e, state.duration), fade * .85f); break;
                case BodyActionKind.OilStumble when _moving:
                    var stumble = rig.pack.Get("oil_stumble_back");
                    if (stumble != null) ApplyUpper(rig, "oil_stumble_back", Mathf.Min(MechanicsRules.StumbleClipSeconds, e / Mathf.Max(.01f, state.duration) * MechanicsRules.StumbleClipSeconds), fade); break;
            }
        }
    }
}
