using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;

namespace ProjectHollywood.Motion
{
    /// <summary>
    /// The drawn body's yaw (locomotion plan phase 2): it turns the character's visual root about the capsule. Running, the
    /// body faces where it goes and the motion driver plays the forward gait, while the chest and head turn toward the look
    /// (FacingRules: travel or strafe stance, standing still while the look moves). It also does what TurnBody did: the body
    /// squares up to a swing's target and eases round out of a dodge. Only the visual root turns; the capsule's yaw (the look),
    /// every hit check and every swing are the host's. Every peer works it out from replicated values: the position stream,
    /// the capsule's yaw, the action and dodge state and the owner's cosmetic PresentationFlags.
    /// </summary>
    public sealed class BodyFacing
    {
        /// <summary>PH_FACING=look: the body always faces the look, as before phase 2 (for comparison footage).</summary>
        public static readonly bool LookStyle = System.Environment.GetEnvironmentVariable("PH_FACING") == "look";
        /// <summary>After a swing, a dodge or any other action the body stays square to the look this long.</summary>
        public const float SquareLinger = .45f;

        private readonly NetworkPlayerCharacter _actor;
        private FacingRules.State _state;
        private Transform _root;
        private Quaternion _rest;
        private float _turnLinger, _squareLinger, _chest, _standVelocity;
        private Vector3 _lastPosition;
        private bool _hasLast;

        public BodyFacing(NetworkPlayerCharacter actor) { _actor = actor; }

        /// <summary>Drawn body yaw minus the capsule's (the look's), degrees, -180..180.</summary>
        public float Offset { get; private set; }
        /// <summary>The turn clip a stepping turn on the spot is playing, or null. For tests.</summary>
        public string SteppingKey => _turnKey;
        /// <summary>PH_STEPTURNS=off keeps the smooth standing turn (before/after footage).</summary>
        public static bool SteppingTurns = System.Environment.GetEnvironmentVariable("PH_STEPTURNS") != "off";
        private string _turnKey;
        private float _turnTime, _turnFrom, _turnScale;
        /// <summary>How much the chest and head should turn back toward the look (0 while a swing or dodge owns the facing).</summary>
        public float ChestWeight => _chest;
        public bool Strafing => _state.strafing;

        /// <summary>Square to the look at once, next frame (the locomotion gym's segment start; a teleport does it by itself).</summary>
        public void Snap() { _state = default; _turnLinger = _squareLinger = 0f; _turnKey = null; _turnTime = 0f; }

        private void StartTurn(MotionDriver motion, float angle)
        {
            if (motion == null) return;
            MotionClipData l45 = motion.Clip("turn_l45"), r45 = motion.Clip("turn_r45"), l90 = motion.Clip("turn_l90"), r90 = motion.Clip("turn_r90");
            bool right = angle > 0f;
            MotionClipData c45 = right ? r45 : l45, c90 = right ? r90 : l90;
            float t45 = Total(c45), t90 = Total(c90);
            if (!FacingRules.PlanStepTurn(angle, t45, t90, out bool use90, out float scale)) return;
            _turnKey = use90 ? c90.key : c45.key; _turnScale = scale; _turnTime = 0f; _turnFrom = _state.bodyYaw;
            _state.realigning = false; _state.yawVelocity = 0f;
        }

        private void StepTurn(MotionDriver motion, float dt)
        {
            var clip = motion != null ? motion.Clip(_turnKey) : null;
            if (clip == null || clip.yawCurve == null) { EndTurn(false); return; }
            _turnTime += dt;
            _state.bodyYaw = Mathf.Repeat(_turnFrom + Curve(clip, _turnTime) * _turnScale, 360f);
            if (_turnTime >= clip.duration) EndTurn(true);
        }

        private void EndTurn(bool finished)
        {
            _turnKey = null; _turnTime = 0f;
            if (finished) { _state.square = true; _state.realigning = false; _state.yawVelocity = 0f; }
        }

        private static float Total(MotionClipData clip) => clip != null && clip.yawCurve != null && clip.yawCurve.Length > 0 ? clip.yawCurve[clip.yawCurve.Length - 1] : 0f;

        // A clip's yaw curve at a time (one value a frame).
        private static float Curve(MotionClipData clip, float time)
        {
            var curve = clip.yawCurve;
            float f = Mathf.Clamp(time, 0f, clip.duration) * clip.fps;
            int a = Mathf.Clamp((int)f, 0, curve.Length - 1), b = Mathf.Min(a + 1, curve.Length - 1);
            return Mathf.Lerp(curve[a], curve[b], f - a);
        }

        /// <summary>The visual root is about to change hands (a role change): put it back as found.</summary>
        public void Release()
        {
            if (_root) _root.localRotation = _rest;
            _root = null; _state = default; Offset = 0f;
        }

        public void Step(GameObject rigRoot, MotionDriver motion, float dt)
        {
            var root = rigRoot.transform;
            if (root != _root)
            {
                if (_root) _root.localRotation = _rest;
                _root = root; _rest = root.localRotation; _state = default; _turnLinger = _squareLinger = 0f; _hasLast = false; _turnKey = null; _turnTime = 0f;
            }
            float look = _actor.transform.eulerAngles.y;
            Vector3 position = _actor.transform.position;
            // A teleport or respawn: start square to the look.
            if (_hasLast && (position - _lastPosition).sqrMagnitude > 9f) { _state = default; _turnKey = null; _turnTime = 0f; }
            _lastPosition = position; _hasLast = true;

            // Swinging at someone: square up to them (MeleeAssistRules.Turn), as TurnBody did.
            var action = _actor.ActionState.Value;
            bool swing = false; float wanted = look;
            if (_actor.ActionBusy && (action.kind == CharacterAction.Axe || action.kind == CharacterAction.Bat) &&
                _actor.ActionElapsed < (action.kind == CharacterAction.Axe ? CombatTimeline.AxeContact : CombatTimeline.BatContact) + .2f)
            {
                var target = _actor.SwingTarget;
                if (target != null) { wanted = LockOnRules.YawTo(_actor.transform.position, target.transform.position); swing = true; }
            }
            if (swing || _actor.ShownDodging) _turnLinger = SquareLinger;
            else if (_turnLinger > 0f) _turnLinger -= dt;
            if (_actor.ActionBusy || _actor.ShownDodging) _squareLinger = SquareLinger;
            else if (_squareLinger > 0f) _squareLinger -= dt;

            bool standDown = !_actor.IsAlive.Value || _actor.IsSwimming || _actor.IsSeated || _actor.IsRidingScooter || _actor.IsRidingVehicle ||
                _actor.IsDealt || _actor.IsKnockedDown || _actor.VaultPresentation.Value || _actor.IsVaulting || _actor.IsHidden.Value ||
                (_actor.ShownBodyActionBusy && !_actor.ShownDodging);
            float chestTarget = 1f;
            if (!_state.started) { _state.bodyYaw = look; _state.started = true; _state.square = true; }
            if (_turnLinger > 0f)
            {
                // Into a roll and round to the camera after it (EvadeRules.EaseTurn), or squaring up to the swing's target.
                _state.bodyYaw = swing ? MeleeAssistRules.Turn(_state.bodyYaw, wanted, dt) : EvadeRules.EaseTurn(_state.bodyYaw, wanted, dt);
                _state.yawVelocity = 0f; _state.realigning = false; _state.square = !swing; _state.still = 0f;
                chestTarget = 0f;
            }
            else if (standDown)
            {
                // Swimming, seated, carried, downed, vaulting, hidden, in a full-body clip: the body faces the capsule, as the
                // clip and the seat or the swim direction expect.
                _state.bodyYaw = Mathf.Repeat(FacingRules.TurnToward(_state.bodyYaw, look, ref _standVelocity, .06f, 900f, dt), 360f);
                _state.yawVelocity = 0f; _state.realigning = false; _state.square = true; _state.still = 0f;
                chestTarget = 0f;
            }
            else
            {
                bool hunter = _actor.Role.Value == PlayerRole.Hunter;
                bool squareUp = LookStyle || _squareLinger > 0f || _actor.ShownAiming || _actor.ShownLockedOn || _actor.IsPushingCart || _actor.IsCarryingCarton;
                float maxTurn = FacingRules.MaxTurn(hunter, squareUp, _actor.IsFlashlightOn.Value);
                Vector3 velocity = motion != null ? motion.PlanarVelocity : Vector3.zero;
                bool moving = motion != null && motion.Moving;
                float travel = velocity.sqrMagnitude > 1e-4f ? Mathf.Atan2(velocity.x, velocity.z) * Mathf.Rad2Deg : look;
                // A stepping turn on the spot runs to its end unless the player moves, aims or crouches.
                if (_turnKey != null && (moving || maxTurn <= 0f || _actor.IsCrouching.Value)) EndTurn(false);
                if (_turnKey != null) StepTurn(motion, dt);
                else
                {
                    bool wasRealigning = _state.realigning;
                    FacingRules.Step(ref _state, look, moving, travel, velocity.magnitude, maxTurn, dt);
                    if (!wasRealigning && _state.realigning && !moving && SteppingTurns && !_actor.IsCrouching.Value)
                        StartTurn(motion, Mathf.DeltaAngle(_state.bodyYaw, look));
                }
            }
            if (chestTarget <= 0f && _turnKey != null) EndTurn(false);
            if (motion != null) { motion.SteppingKey = _turnKey; motion.SteppingTime = _turnTime; }
            _chest = Mathf.MoveTowards(_chest, chestTarget, dt / (chestTarget > _chest ? .25f : .08f));
            Offset = Mathf.DeltaAngle(look, _state.bodyYaw);
            root.localRotation = Mathf.Abs(Offset) < .01f ? _rest : Quaternion.Euler(0f, Offset, 0f) * _rest;
        }
    }
}
