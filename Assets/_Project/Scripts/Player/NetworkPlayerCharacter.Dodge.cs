using ProjectHollywood.Audio;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using Unity.Netcode;
using UnityEngine;

namespace ProjectHollywood.Player
{
    // Forward dive roll and standing side evades. The owner only asks for a direction; the host checks role, stamina,
    // cooldown and state, measures how far the capsule can actually go (a capsule cast), and then moves it with the
    // character controller along the clip's measured travel curve, so walls and players still stop it. No i-frames.
    public partial class NetworkPlayerCharacter
    {
        private double _dodgeReadyAt;
        private Vector3 _dodgeDirection;
        private float _dodgeDistance, _dodgeTravelled;
        private MechanicsRules.DodgeEnvelope _dodgeEnvelope;

        public float DodgeAllowedDistance => _dodgeDistance;

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void RequestDodgeRpc(DodgeDirection direction) => PerformDodgeServer(direction);

        public bool PerformDodgeServer(DodgeDirection direction)
        {
            if (!IsServer || direction > DodgeDirection.Right) return false;
            var tuning = MechanicsTuning.Instance;
            if (!MechanicsRules.CanRoleDodge(Role.Value, tuning) || !CanActServer || IsHidden.Value) return false;
            if (IsSwimming) return false;
            if (Hold.Value.kind == HoldKind.Seat) { MechanicsNoticeServer("STAND UP FIRST"); return false; }
            if (Hold.Value.kind != HoldKind.None) { MechanicsNoticeServer("YOUR HANDS ARE FULL"); return false; }
            // Attacks, vaults, oil pulls and rushes keep their own motion; a dodge never interrupts them.
            if (ActionBusy || _vaultTimer > 0 || IsOilSliding.Value || OilRushRemaining.Value > 0 || BodyActionLocksInteraction || SwitchActive.Value || IsFrozenForMechanics) return false;
            if (_cc == null || !_cc.enabled || (!_cc.isGrounded && _verticalVelocity > .5f)) return false;
            if (PresentationTime < _dodgeReadyAt) return false;
            if (_stamina < tuning.dodgeStaminaCost) { MechanicsNoticeServer("TOO WINDED TO DODGE"); return false; }
            if (BodyActionBusy)
            {
                // Emotes, reactions, a pocket pat and a shelf search end; a soda keeps its cup if not yet drunk.
                if (!IsSoftBodyAction && !IsBodyAction(BodyActionKind.Search) && !IsBodyAction(BodyActionKind.Drink)) return false;
                CancelBodyActionServer();
            }
            var envelope = MechanicsRules.Envelope(direction);
            Vector3 vector = MechanicsRules.DodgeVector(direction, Quaternion.Euler(0, transform.eulerAngles.y, 0));
            _stamina -= tuning.dodgeStaminaCost; _sinceStaminaSpend = 0;
            _dodgeReadyAt = PresentationTime + envelope.seconds + tuning.dodgeCooldown;
            _dodgeDirection = vector; _dodgeEnvelope = envelope; _dodgeTravelled = 0;
            _dodgeDistance = ClearDodgeDistance(vector, envelope.distance);
            IsCrouching.Value = false;
            BeginBodyActionServer(BodyActionKind.Dodge, (byte)direction, envelope.seconds);
            ResetMovementEpochServer(); SendMovementSnapshot(true);
            PlaySoundClientRpc(SoundCue.MeleeSwing, transform.position);
            return true;
        }

        private bool IsFrozenForMechanics => FrozenRemaining.Value > 0;

        // How far the capsule can travel before touching anything (other players included), minus a small skin.
        private float ClearDodgeDistance(Vector3 direction, float wanted)
        {
            float radius = CapsuleRadius - .02f, height = _cc != null ? _cc.height : 1.8f;
            Vector3 bottom = transform.position + Vector3.up * (radius + .25f), top = transform.position + Vector3.up * (height - radius - .02f);
            int n = Physics.CapsuleCastNonAlloc(bottom, top, radius, direction, DodgeHits, wanted + .1f, ~0, QueryTriggerInteraction.Ignore);
            float allowed = wanted;
            for (int i = 0; i < n; i++)
            {
                var hit = DodgeHits[i];
                if (hit.transform.IsChildOf(transform)) continue;
                if (hit.distance <= 0) continue;   // already touching: let the controller resolve it step by step
                allowed = Mathf.Min(allowed, Mathf.Max(0, hit.distance - .08f));
            }
            return allowed;
        }
        private static readonly RaycastHit[] DodgeHits = new RaycastHit[16];

        private void TickDodgeServer(float dt)
        {
            float t = BodyActionElapsed / Mathf.Max(.01f, BodyAction.Value.duration);
            float target = MechanicsRules.DodgeProgress(_dodgeEnvelope, t) * _dodgeDistance;
            float step = Mathf.Max(0, target - _dodgeTravelled);
            if (!_cc.enabled) _cc.enabled = true;
            _verticalVelocity = _cc.isGrounded ? -2f : _verticalVelocity + (Config.GameConfig.Instance != null ? Config.GameConfig.Instance.gravity : -22f) * dt;
            Vector3 before = transform.position;
            _cc.Move(_dodgeDirection * step + Vector3.up * _verticalVelocity * dt);
            Vector3 moved = transform.position - before; moved.y = 0;
            // Something stepped into the path: stop travelling there (the clip still finishes in place).
            if (step > .005f && moved.magnitude < step * .4f) _dodgeDistance = _dodgeTravelled;
            else _dodgeTravelled = Mathf.Min(target, _dodgeTravelled + moved.magnitude);
            _serverJumpRequested = false; IsSprinting.Value = false;
            SyncedPosition.Value = transform.position; SyncedYaw.Value = transform.eulerAngles.y;
        }
    }
}
