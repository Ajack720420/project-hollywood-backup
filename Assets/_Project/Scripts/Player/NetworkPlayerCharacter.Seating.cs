using ProjectHollywood.Audio;
using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using ProjectHollywood.Networking;
using Unity.Netcode;
using UnityEngine;

namespace ProjectHollywood.Player
{
    // Combover seats and sodas. The host reserves the seat, slides the capsule from the approach point onto it while
    // the sit-down plays, keeps it parked (controller enabled, never moved, so the hunter can still hit a sitter), and
    // stands the player up onto a collision-checked exit. Sodas are poured at the fountain and drunk standing (upper
    // body) or seated; the cup is spent and the benefit lands exactly once, at the consume point.
    public partial class NetworkPlayerCharacter
    {
        private Vector3 _seatFrom, _seatExitTo;
        private float _seatFromYaw;
        private bool _drinkPending;
        private uint _drinkSequence;
        private double _nextSodaPourAt;

        public SeatInteractable CurrentSeat => Hold.Value.kind == HoldKind.Seat ? SeatInteractable.ById(Hold.Value.id) : null;
        private float CapsuleRadius => _cc != null ? _cc.radius : .38f;

        public bool TrySitServer(SeatInteractable seat)
        {
            if (!IsServer || seat == null || seat.npcOnly || !CanActServer || IsHidden.Value) return false;
            if (Hold.Value.kind != HoldKind.None) { MechanicsNoticeServer("YOUR HANDS ARE FULL"); return false; }
            if (ActionBusy || _vaultTimer > 0 || IsOilSliding.Value || OilRushRemaining.Value > 0 || BodyActionLocksInteraction || SwitchActive.Value) return false;
            if (BodyActionBusy && !IsSoftBodyAction) return false;
            if ((transform.position - seat.ApproachPoint).sqrMagnitude > 2.4f * 2.4f) return false;
            if (seat.BlockedByOtherPlayer(this) || !SeatInteractable.TryReserveServer(seat, this)) { MechanicsNoticeServer("THAT SEAT IS TAKEN"); return false; }
            if (BodyActionBusy) CancelBodyActionServer();
            _seatFrom = transform.position; _seatFromYaw = transform.eulerAngles.y; _standIntent = 0;
            IsCrouching.Value = false; IsSprinting.Value = false;
            Hold.Value = new HoldState { kind = HoldKind.Seat, id = (short)seat.seatId, since = PresentationTime };
            BeginBodyActionServer(BodyActionKind.SeatEnter, 0, MechanicsRules.SeatEnterSeconds);
            ResetMovementEpochServer(); SendMovementSnapshot(true);
            return true;
        }

        private void TickSeatServer(float dt)
        {
            var seat = CurrentSeat;
            if (seat == null) { ForceStandServer(); return; }
            float seatYaw = seat.FacingYaw; Vector3 seated = seat.SeatFeet;
            Vector3 position; float yaw;
            if (IsBodyAction(BodyActionKind.SeatEnter))
            {
                // Step onto the approach point while turning round, then sink back onto the seat as the pelvis drops.
                float t = BodyActionElapsed / Mathf.Max(.01f, BodyAction.Value.duration);
                Vector3 approach = Vector3.Lerp(_seatFrom, seat.ApproachPoint, Mathf.SmoothStep(0, 1, Mathf.Clamp01(t / MechanicsRules.SeatSlideStart)));
                position = Vector3.Lerp(approach, seated, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(MechanicsRules.SeatSlideStart, MechanicsRules.SeatSlideEnd, t)));
                yaw = Mathf.LerpAngle(_seatFromYaw, seatYaw, Mathf.SmoothStep(0, 1, Mathf.Clamp01(t / MechanicsRules.SeatSlideStart)));
            }
            else if (IsBodyAction(BodyActionKind.SeatExit))
            {
                float t = BodyActionElapsed / Mathf.Max(.01f, BodyAction.Value.duration);
                position = Vector3.Lerp(seated, _seatExitTo, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.15f, .7f, t)));
                yaw = seatYaw;
            }
            else
            {
                position = seated; yaw = seatYaw;
                // Holding a direction (or pressing jump) for a moment also stands up, so leaving never hinges on one key.
                bool wantsUp = _serverMoveInput.sqrMagnitude > .25f || _serverJumpRequested;
                _standIntent = wantsUp ? _standIntent + dt : 0;
                if (_standIntent >= MechanicsTuning.Instance.standUpHoldSeconds) { _standIntent = 0; TryStandServer(); }
            }
            _serverJumpRequested = false; IsSprinting.Value = false; _verticalVelocity = 0;
            // Parked, not moved: the controller stays enabled for hits but is never asked to resolve the chair overlap.
            if (_cc != null) _cc.enabled = false;
            transform.SetPositionAndRotation(position, Quaternion.Euler(0, yaw, 0));
            if (_cc != null) _cc.enabled = IsAlive.Value && !IsHidden.Value;
            SyncedPosition.Value = position; SyncedYaw.Value = yaw;
        }

        public bool TryStandServer()
        {
            var seat = CurrentSeat;
            if (seat == null) { ForceStandServer(); return true; }
            if (IsBodyAction(BodyActionKind.SeatEnter) || IsBodyAction(BodyActionKind.SeatExit)) return false;
            if (!seat.TryFindExit(this, CapsuleRadius, out _seatExitTo)) { MechanicsNoticeServer("NO ROOM TO STAND UP — SOMEONE IS IN THE WAY"); return false; }
            if (BodyActionBusy) CancelBodyActionServer();
            BeginBodyActionServer(BodyActionKind.SeatExit, 0, MechanicsRules.SeatExitSeconds);
            return true;
        }

        private void FinishStandingUpServer()
        {
            var seat = CurrentSeat;
            Vector3 exit = _seatExitTo;
            if (seat != null && !GameplayPhysics.CanOccupy(exit, 1.8f, CapsuleRadius, transform)) exit = seat.FallbackExit(this, CapsuleRadius);
            SeatInteractable.ReleaseServer(this);
            Hold.Value = new HoldState { since = PresentationTime };
            EndBodyActionServer();
            PlaceOnFootServer(exit, seat != null ? seat.FacingYaw : transform.eulerAngles.y);
        }

        // Interruptions (a hit, a pull, elimination, round end) stand the sitter up at once onto the best free spot.
        private void ForceStandServer()
        {
            var seat = CurrentSeat;
            Vector3 exit = seat != null ? seat.FallbackExit(this, CapsuleRadius) : transform.position;
            bool transition = IsBodyAction(BodyActionKind.SeatEnter) || IsBodyAction(BodyActionKind.SeatExit) || IsBodyAction(BodyActionKind.Drink);
            SeatInteractable.ReleaseServer(this);
            Hold.Value = new HoldState { since = PresentationTime };
            if (transition) CancelBodyActionServer();
            PlaceOnFootServer(exit, transform.eulerAngles.y);
        }

        private void PlaceOnFootServer(Vector3 position, float yaw)
        {
            if (_cc != null) _cc.enabled = false;
            transform.SetPositionAndRotation(position, Quaternion.Euler(0, yaw, 0));
            if (_cc != null) _cc.enabled = IsAlive.Value && !IsHidden.Value && Role.Value != PlayerRole.Spectator && _vaultTimer <= 0;
            _verticalVelocity = 0;
            SyncedPosition.Value = position; SyncedYaw.Value = yaw;
            ResetMovementEpochServer(); SendMovementSnapshot(true);
        }

        // ---------------------------------------------------------------- sodas
        public bool TryPourSodaServer(SodaFountainInteractable fountain)
        {
            if (!IsServer || fountain == null || !CanActServer || IsHidden.Value || Role.Value != PlayerRole.Survivor) return false;
            var tuning = MechanicsTuning.Instance;
            if (Hold.Value.kind != HoldKind.None) { MechanicsNoticeServer("YOUR HANDS ARE FULL"); return false; }
            if (SodaCount.Value >= tuning.sodaCarryLimit) { MechanicsNoticeServer("YOU ALREADY HAVE A SODA — DRINK IT FIRST"); return false; }
            if (PresentationTime < _nextSodaPourAt) { MechanicsNoticeServer($"THE FOUNTAIN IS STILL FIZZING ({Mathf.CeilToInt((float)(_nextSodaPourAt - PresentationTime))}s)"); return false; }
            if (ActionBusy || BodyActionLocksInteraction || (BodyActionBusy && !IsSoftBodyAction)) return false;
            if ((transform.position - fountain.transform.position).sqrMagnitude > 2.8f * 2.8f) return false;
            if (BodyActionBusy) CancelBodyActionServer();
            SodaCount.Value = (byte)(SodaCount.Value + 1);
            _nextSodaPourAt = PresentationTime + tuning.sodaPourCooldown;
            PresentInteractionServer(InteractionKind.Pickup);
            PlaySoundClientRpc(SoundCue.ItemPickup, fountain.transform.position);
            MechanicsNoticeServer($"COMBOVER SODA — DRINK FOR +{Mathf.RoundToInt(tuning.sodaHeal)} HEALTH AND FULL STAMINA");
            return true;
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void RequestDrinkRpc() => PerformDrinkServer();

        public bool PerformDrinkServer()
        {
            if (!IsServer || !CanActServer || IsHidden.Value || Role.Value != PlayerRole.Survivor) return false;
            if (SodaCount.Value == 0) { PatPocketsServer(); return false; }
            if (Hold.Value.kind == HoldKind.Carton || Hold.Value.kind == HoldKind.Cart) { MechanicsNoticeServer("YOUR HANDS ARE FULL"); return false; }
            if (ActionBusy || BodyActionLocksInteraction || IsOilSliding.Value || _vaultTimer > 0) return false;
            if (IsBodyAction(BodyActionKind.Drink)) return false;
            if (BodyActionBusy) { if (!IsSoftBodyAction) return false; CancelBodyActionServer(); }
            bool seated = Hold.Value.kind == HoldKind.Seat;
            BeginBodyActionServer(BodyActionKind.Drink, (byte)(seated ? 1 : 0), MechanicsRules.DrinkSeconds(seated));
            _drinkPending = true; _drinkSequence = BodyAction.Value.sequence;
            return true;
        }

        private void ConsumeSodaServer()
        {
            _drinkPending = false;
            if (SodaCount.Value == 0 || !IsAlive.Value) return;
            var tuning = MechanicsTuning.Instance;
            SodaCount.Value = (byte)(SodaCount.Value - 1);
            int max = GameConfig.Instance != null ? GameConfig.Instance.survivorMaxHealth : 100;
            int before = Health.Value;
            Health.Value = Mathf.Min(max, Health.Value + Mathf.RoundToInt(tuning.sodaHeal));
            _stamina = tuning.staminaMax; _sinceStaminaSpend = tuning.staminaRegenDelay;
            if (Health.Value > before) PresentCombatFeedbackRpc(CombatFeedbackKind.Heal, transform.position, Health.Value - before);
            PlaySoundClientRpc(SoundCue.HealUse, transform.position);
            MatchStateNetwork.Instance?.SyncPlayerStatsServer(this);
        }

        // Reaching for a soda that is not there pats down the pockets (the actor's own pockets, never a world container).
        private void PatPocketsServer()
        {
            MechanicsNoticeServer("NO SODA ON YOU — POUR ONE AT THE COMBOVER FOUNTAIN");
            if (PresentationTime < _nextPocketsAt || ActionBusy || Hold.Value.kind != HoldKind.None || (BodyActionBusy && !IsSoftBodyAction)) return;
            _nextPocketsAt = PresentationTime + 4f;
            BeginBodyActionServer(BodyActionKind.Search, (byte)SearchKind.Pockets, MechanicsRules.PocketSearchSeconds);
        }
    }
}
