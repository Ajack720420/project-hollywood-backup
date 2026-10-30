using ProjectHollywood.Audio;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using Unity.Netcode;
using UnityEngine;

namespace ProjectHollywood.Player
{
    // The guests' evade (EvadeRules). The owner sends the stick, the camera's yaw and when they pressed it; the host picks
    // the dodge (a side evade or the dive roll toward the stick; with the stick at rest, across Diddy's line), checks role,
    // stamina and state, measures how far the capsule can go (a capsule cast), and moves it with the character controller
    // along the clip's travel, so walls and players still stop it. The axe passes through a dodge while it is committed
    // (ResolveMeleeContactServer) and nothing else does. Its recovery gives way to moving, swinging or another dodge, and a
    // press that comes a moment early (mid-dodge, mid-swing) is kept and played the moment it can be.
    // A guest on a client doesn't wait for the host: their dodge starts on their own screen at once and is stepped one
    // movement command at a time (EvadeRules.DodgeTick); the host steps it again on the same commands as they arrive, so
    // both agree where it ends without a round trip (see "stepped on the guest's client" below).
    public partial class NetworkPlayerCharacter
    {
        private double _dodgeReadyAt, _dodgeBufferedUntil = -1, _dodgeBufferedPressedAt;
        private Vector3 _dodgeDirection;
        private float _dodgeDistance, _dodgeTravelled, _dodgeBufferedYaw;
        private Vector2 _dodgeBufferedMove;
        private DodgeEnvelope _dodgeEnvelope;
        private enum DodgeAnswer : byte { Started, Busy, Refused }

        public float DodgeAllowedDistance => _dodgeDistance;
        private DodgeEnvelope CurrentDodgeEnvelope => EvadeRules.Envelope(EvadeRules.KindOf(BodyAction.Value.variant));
        /// <summary>The committed part of a dodge: Diddy's axe passes through it (every peer can tell from BodyAction).</summary>
        public bool DodgeEvading => IsDodging && EvadeRules.Evading(CurrentDodgeEnvelope, BodyActionElapsed);
        /// <summary>A dodge in its recovery: moving, swinging or dodging again ends it.</summary>
        public bool DodgeRecovering => IsDodging && EvadeRules.Recovering(CurrentDodgeEnvelope, BodyActionElapsed);

        /// <summary>The owner's dodge: the stick (relative to <paramref name="yaw"/>, the camera) and their clock when pressed.</summary>
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void RequestDodgeRpc(Vector2 move, float yaw, double pressedAt) => RequestDodgeServer(move, yaw, pressedAt);

        /// <summary>Server: a player's dodge. One pressed a moment too early (mid-dodge, mid-swing) is kept until it can go.</summary>
        public void RequestDodgeServer(Vector2 move, float yaw, double pressedAt)
        {
            if (!IsServer || !GameplayPhysics.IsFinite(move) || !GameplayPhysics.IsFinite(yaw)) return;
            var answer = DodgeFromStickServer(Vector2.ClampMagnitude(move, 1f), yaw, pressedAt);
            _dodgeBufferedUntil = -1;
            if (answer != DodgeAnswer.Busy) return;
            _dodgeBufferedMove = Vector2.ClampMagnitude(move, 1f); _dodgeBufferedYaw = yaw; _dodgeBufferedPressedAt = pressedAt;
            _dodgeBufferedUntil = PresentationTime + EvadeRules.BufferSeconds;
        }

        /// <summary>Host: a dodge in a body-relative direction (bots, probes and tests). False when it was refused.</summary>
        public bool PerformDodgeServer(DodgeDirection direction)
        {
            if (!IsServer || direction > DodgeDirection.Right) return false;
            return StartDodgeServer(EvadeRules.Facing(direction, transform.eulerAngles.y), PresentationTime) == DodgeAnswer.Started;
        }

        /// <summary>Host: a dodge from a stick and camera yaw, as a player asks for one. False when it was refused.</summary>
        public bool PerformDodgeServer(Vector2 move, float yaw) => IsServer && DodgeFromStickServer(move, yaw, double.NaN) == DodgeAnswer.Started;

        private DodgeAnswer DodgeFromStickServer(Vector2 move, float yaw, double pressedAt)
        {
            if (!IsServer) return DodgeAnswer.Refused;
            return StartDodgeServer(PlanDodge(move, yaw), EvadeRules.StartTime(PresentationTime, pressedAt));
        }

        // The dodge a stick asks for (EvadeRules.Plan); at rest with Diddy close, across his line, whichever way has more room.
        private DodgePlan PlanDodge(Vector2 move, float yaw)
        {
            if (move.sqrMagnitude >= EvadeRules.StickRest * EvadeRules.StickRest || !NearestThreat(out var threat)) return EvadeRules.Plan(move, yaw);
            EvadeRules.EvadeThreat(transform.position, yaw, threat, out var first, out var second);
            return ClearDodgeDistance(EvadeRules.TravelVector(second), EvadeRules.Envelope(second.kind).distance) >
                   ClearDodgeDistance(EvadeRules.TravelVector(first), EvadeRules.Envelope(first.kind).distance) + .3f ? second : first;
        }

        // The nearest opponent standing within EvadeRules.ThreatRange, if any.
        private bool NearestThreat(out Vector3 position)
        {
            position = default; float best = EvadeRules.ThreatRange * EvadeRules.ThreatRange;
            var opponent = Role.Value == PlayerRole.Survivor ? PlayerRole.Hunter : PlayerRole.Survivor;
            foreach (var other in MechanicsActors)
            {
                if (other == null || other == this || !other.IsSpawned || other.Role.Value != opponent || !other.IsAlive.Value || other.IsHidden.Value) continue;
                float d = (other.transform.position - transform.position).sqrMagnitude;
                if (d < best) { best = d; position = other.transform.position; }
            }
            return best < EvadeRules.ThreatRange * EvadeRules.ThreatRange;
        }

        // stepped: a guest's client-stepped dodge, starting on the command it names (see below). Its recovery and readiness are
        // counted in their commands, as their client counts them, and it keeps the movement epoch: nothing to resynchronise.
        private DodgeAnswer StartDodgeServer(DodgePlan plan, double started, bool stepped = false)
        {
            var tuning = MechanicsTuning.Instance;
            if (!MechanicsRules.CanRoleDodge(Role.Value, tuning) || !CanActServer || IsHidden.Value || IsSwimming) return DodgeAnswer.Refused;
            if (Hold.Value.kind == HoldKind.Seat) { MechanicsNoticeServer("STAND UP FIRST"); return DodgeAnswer.Refused; }
            if (Hold.Value.kind != HoldKind.None) { MechanicsNoticeServer("YOUR HANDS ARE FULL"); return DodgeAnswer.Refused; }
            // Vaults, oil pulls, rushes and a swing up to its blow keep their own motion; a dodge never interrupts them.
            if ((ActionBusy && !SwingSpent) || _vaultTimer > 0 || IsOilSliding.Value || OilRushRemaining.Value > 0 || SwitchActive.Value || IsFrozenForMechanics)
                return DodgeAnswer.Busy;
            if (_ownerDodgeActive ? !EvadeRules.ReadyAfter(_dodgeEnvelope, _ownerDodgeTicks, Time.fixedDeltaTime, tuning.dodgeCooldown)
                : IsDodging ? !DodgeRecovering : BodyActionLocksInteraction) return DodgeAnswer.Busy;
            if (_cc == null || !_cc.enabled || (!_cc.isGrounded && _verticalVelocity > .5f)) return DodgeAnswer.Busy;
            if (!_ownerDodgeActive && PresentationTime < _dodgeReadyAt) return DodgeAnswer.Busy;
            if (_stamina < tuning.dodgeStaminaCost) { MechanicsNoticeServer("TOO WINDED TO DODGE"); return DodgeAnswer.Refused; }
            if (BodyActionBusy && !IsDodging)
            {
                // Emotes, reactions, a pocket pat and a shelf search end; a soda keeps its cup if not yet drunk.
                if (!IsSoftBodyAction && !IsBodyAction(BodyActionKind.Search) && !IsBodyAction(BodyActionKind.Drink)) return DodgeAnswer.Refused;
                CancelBodyActionServer();
            }
            if (ActionBusy) CancelCombatServer();   // the swing already landed (or missed): its follow-through gives way
            var envelope = EvadeRules.Envelope(plan.kind);
            _stamina -= tuning.dodgeStaminaCost; _sinceStaminaSpend = 0;
            _dodgeReadyAt = stepped ? 0 : started + envelope.cancelSeconds + tuning.dodgeCooldown;
            _dodgeDirection = EvadeRules.TravelVector(plan); _dodgeEnvelope = envelope; _dodgeTravelled = 0;
            // A client-stepped dodge starts where the guest's own screen started it (the commands before it already put
            // them there; this only takes up a small difference, and never through a wall).
            Vector3 gap = stepped ? _ownerDodgeFrom - transform.position : Vector3.zero;
            if (gap.sqrMagnitude > 1e-4f && gap.sqrMagnitude < OwnerDodgeTolerance * OwnerDodgeTolerance) { if (!_cc.enabled) _cc.enabled = true; _cc.Move(gap); }
            transform.rotation = Quaternion.Euler(0, plan.bodyYaw, 0);
            _dodgeDistance = ClearDodgeDistance(_dodgeDirection, envelope.distance);
            IsCrouching.Value = false;
            BodyAction.Value = new BodyActionState { kind = BodyActionKind.Dodge, variant = (byte)((byte)plan.kind | (stepped ? EvadeRules.PredictedVariant : 0)),
                sequence = BodyAction.Value.sequence + 1, started = started, duration = envelope.seconds };
            _dodgeBufferedUntil = -1;
            SyncedPosition.Value = transform.position; SyncedYaw.Value = plan.bodyYaw;
            if (stepped)
            {
                _ownerDodgeActive = true; _ownerDodgeTicks = 0; _ownerDodgeStartedAt = PresentationTime;
                DodgeSoundRpc(transform.position);   // the guest heard their own already
            }
            else
            {
                ResetMovementEpochServer();
                SendMovementSnapshot(true, true);
                PlaySoundClientRpc(SoundCue.MeleeSwing, transform.position);
            }
            return DodgeAnswer.Started;
        }

        // A melee swing whose blow has been dealt (hit or miss): its follow-through can be dodged out of.
        private bool SwingSpent => ActionBusy && _pendingContact == null && (ActionState.Value.kind == CharacterAction.Bat || ActionState.Value.kind == CharacterAction.Axe) &&
            ActionElapsed >= (ActionState.Value.kind == CharacterAction.Axe ? CombatTimeline.AxeContact : CombatTimeline.BatContact);

        // Host tick: a press kept from a moment ago goes as soon as it can.
        private void TickDodgeBufferServer()
        {
            TickOwnerDodgeWatchServer();
            if (_dodgeBufferedUntil < 0) return;
            if (PresentationTime > _dodgeBufferedUntil) { _dodgeBufferedUntil = -1; return; }
            if (DodgeFromStickServer(_dodgeBufferedMove, _dodgeBufferedYaw, double.NaN) != DodgeAnswer.Busy) _dodgeBufferedUntil = -1;
        }

        /// <summary>Server: the guest is pushing the stick (or a bot is driving) while their dodge recovers.</summary>
        private bool WantsToLeaveDodge => DodgeRecovering && _serverMoveInput.sqrMagnitude > .04f;

        private void EndDodgeServer()
        {
            EndBodyActionServer(); ResetMovementEpochServer(); SendMovementSnapshot(true, true);
        }

        private bool IsFrozenForMechanics => FrozenRemaining.Value > 0;

        // How far the capsule can travel before touching anything (other players included), minus a small skin.
        private float ClearDodgeDistance(Vector3 direction, float wanted)
        {
            float radius = CapsuleRadius - .02f, height = _cc != null ? _cc.height : 1.8f;
            Vector3 bottom = transform.position + Vector3.up * (radius + .25f), top = transform.position + Vector3.up * (height - radius - .02f);
            int n = Physics.CapsuleCastNonAlloc(bottom, top, radius, direction, DodgeHits, wanted + .1f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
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

        // One physics step of a dodge. False when it ended here (the guest ran out of its recovery): this step is on foot.
        private bool TickDodgeServer(float dt)
        {
            if (WantsToLeaveDodge) { EndDodgeServer(); return false; }
            float t = BodyActionElapsed / Mathf.Max(.01f, BodyAction.Value.duration);
            StepDodgeCapsule(_dodgeDirection, EvadeRules.Progress(_dodgeEnvelope, t) * _dodgeDistance, ref _dodgeDistance, ref _dodgeTravelled, ref _verticalVelocity, dt);
            _serverJumpRequested = false; IsSprinting.Value = false;
            SyncedPosition.Value = transform.position; SyncedYaw.Value = transform.eulerAngles.y;
            return true;
        }

        // Moves the capsule on to <paramref name="target"/> metres along a dodge with the controller, so walls and players stop
        // it; something stepping into the path ends its travel there (the clip still finishes in place). Returns the move.
        private Vector3 StepDodgeCapsule(Vector3 direction, float target, ref float distance, ref float travelled, ref float vertical, float dt)
        {
            float step = Mathf.Max(0, target - travelled);
            if (!_cc.enabled) _cc.enabled = true;
            vertical = _cc.isGrounded ? -2f : vertical + (Config.GameConfig.Instance != null ? Config.GameConfig.Instance.gravity : -22f) * dt;
            Vector3 before = transform.position;
            _cc.Move(direction * step + Vector3.up * vertical * dt);
            Vector3 moved = transform.position - before, flat = moved; flat.y = 0;
            if (step > .005f && flat.magnitude < step * .4f) distance = travelled;
            else travelled = Mathf.Min(target, travelled + flat.magnitude);
            return moved;
        }

        // ---------------------------------------------------------------- stepped on the guest's client
        // The owner presses: if their client can tell the dodge will go, it starts there at once (PressDodge), tells the host
        // which of its movement commands it starts on (RequestSteppedDodgeRpc), and steps it one command at a time
        // (StepOwnDodge). The host starts it when that command comes up and steps it on the same commands with the same
        // decisions (TickOwnerDodgeServer), so it never has to correct the guest. A dodge the host refuses after all is
        // undone on the client (DodgeRefusedRpc) and the next movement snapshot puts them back.
        private const float OwnerDodgeTolerance = .6f;
        private const int OwnerDodgeMaxLate = 15;

        // Host side.
        private bool _ownerDodgePending, _ownerDodgeActive, _inputConsumed;
        private uint _ownerDodgeSequence;
        private int _ownerDodgeTicks;
        private DodgePlan _ownerDodgePlan;
        private Vector3 _ownerDodgeFrom;
        private double _ownerDodgeAskedAt, _ownerDodgeStartedAt, _ownerDodgePressedAt;

        // Owner side.
        private bool _ownDodge;
        private int _ownDodgeTicks;
        private uint _ownDodgeStartSequence, _ownDodgeShownSequence = 0x80000000u;   // apart from the host's sequence numbers
        private DodgeEnvelope _ownDodgeEnvelope;
        private Vector3 _ownDodgeDirection;
        private float _ownDodgeDistance, _ownDodgeTravelled, _ownStaminaGuess, _ownStaminaGuessUntil;
        private BodyActionState _ownDodgeShown;

        /// <summary>Owner client: dodges started on this screen ahead of the host (for probes and tests).</summary>
        public int OwnDodgesPredicted { get; private set; }

        /// <summary>Owner: the dodge button, with the stick and the camera's yaw. On a client whose dodge can go it starts here
        /// at once and the host follows command for command; anything else is asked of the host.</summary>
        public void PressDodge(Vector2 move, float cameraYaw)
        {
            if (!IsOwner || !GameplayPhysics.IsFinite(move) || !GameplayPhysics.IsFinite(cameraYaw)) return;
            move = Vector2.ClampMagnitude(move, 1f);
            if (!OwnDodgeCanStart(out float stamina)) { RequestDodgeRpc(move, cameraYaw, PresentationTime); return; }
            var plan = PlanDodge(move, cameraYaw);
            var envelope = EvadeRules.Envelope(plan.kind);
            uint start = _localSequence + 1; if (start == 0) start = 1;
            _ownDodge = true; _ownDodgeTicks = 0; _ownDodgeEnvelope = envelope; _ownDodgeTravelled = 0; _ownDodgeStartSequence = start;
            _ownDodgeDirection = EvadeRules.TravelVector(plan);
            transform.rotation = Quaternion.Euler(0, plan.bodyYaw, 0);
            _ownDodgeDistance = ClearDodgeDistance(_ownDodgeDirection, envelope.distance);
            _ownDodgeShown = new BodyActionState { kind = BodyActionKind.Dodge, variant = (byte)plan.kind, sequence = ++_ownDodgeShownSequence,
                started = PresentationTime, duration = envelope.seconds };
            _ownStaminaGuess = stamina - MechanicsTuning.Instance.dodgeStaminaCost; _ownStaminaGuessUntil = Time.time + 1.5f;
            OwnDodgesPredicted++;
            RequestSteppedDodgeRpc(plan.kind, plan.travelYaw, plan.bodyYaw, start, transform.position, _localEpoch, PresentationTime);
            var audio = AudioManager.Instance;
            if (audio != null) audio.Play3D(SoundCue.MeleeSwing, transform.position);
        }

        // Owner client: what the host will check, as far as this client can see it (stamina counts what its own dodges spent
        // before the host's figure catches up). When in doubt it says no and the host decides (the ordinary request).
        private bool OwnDodgeCanStart(out float stamina)
        {
            var tuning = MechanicsTuning.Instance;
            stamina = StaminaPercent.Value / 100f * tuning.staminaMax;
            if (Time.time < _ownStaminaGuessUntil) stamina = Mathf.Min(stamina, _ownStaminaGuess);
            if (IsServer || !IsOwner || IsBot.Value || IsRecoveryProxy.Value || !_predictionInitialized || !_localInputAvailable || _serverMovementMode != 0) return false;
            if (!MechanicsRules.CanRoleDodge(Role.Value, tuning) || !IsAlive.Value || IsStunned.Value || IsDealt || IsHidden.Value || IsSwimming) return false;
            if (Hold.Value.kind != HoldKind.None || ActionBusy || VaultPresentation.Value || IsOilSliding.Value || OilRushRemaining.Value > 0 ||
                SwitchActive.Value || FrozenRemaining.Value > 0) return false;
            if (_ownDodge) { if (!EvadeRules.ReadyAfter(_ownDodgeEnvelope, _ownDodgeTicks, Time.fixedDeltaTime, tuning.dodgeCooldown)) return false; }
            else if (!HostDodgeIsOurs && (BodyActionLocksInteraction || (BodyActionBusy && !IsSoftBodyAction && !IsBodyAction(BodyActionKind.Search) && !IsBodyAction(BodyActionKind.Drink))))
                return false;
            if (stamina < tuning.dodgeStaminaCost + 1f) return false;
            return _cc != null && _cc.enabled && (_cc.isGrounded || _predictedVertical <= .5f);
        }

        // The host's BodyAction is the copy of a dodge this client stepped itself (already drawn here, over by our commands).
        private bool HostDodgeIsOurs => BodyAction.Value.kind == BodyActionKind.Dodge && (BodyAction.Value.variant & EvadeRules.PredictedVariant) != 0;

        // Owner client, one movement command (TickOwnerMovement): a step of our own dodge. False when this command is on foot.
        private bool StepOwnDodge(float dt)
        {
            if (!_ownDodge) return false;
            _predictedJumpWindow = default;
            _ownDodgeTicks++;
            if (!EvadeRules.DodgeTick(_ownDodgeEnvelope, _ownDodgeTicks, dt, _latestLocal.move, out float progress)) { EndOwnDodge(); return false; }
            EnsurePredictedController();
            Vector3 moved = StepDodgeCapsule(_ownDodgeDirection, progress * _ownDodgeDistance, ref _ownDodgeDistance, ref _ownDodgeTravelled, ref _predictedVertical, dt);
            _prediction.Add(new PredictedFrame { input = _latestLocal, position = transform.position, vertical = _predictedVertical, dodging = true, dodgeStep = moved });
            if (_prediction.Count > MovementProtocol.HistoryLimit) _prediction.RemoveAt(0);
            return true;
        }

        private void EndOwnDodge()
        {
            if (!_ownDodge) return;
            _ownDodge = false;
            _ownDodgeShown.duration = Mathf.Min(_ownDodgeShown.duration, Mathf.Max(0f, (float)(PresentationTime - _ownDodgeShown.started)));
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void RequestSteppedDodgeRpc(DodgeDirection kind, float travelYaw, float bodyYaw, uint startSequence, Vector3 from, uint epoch, double pressedAt)
        {
            var plan = new DodgePlan { kind = kind, travelYaw = travelYaw, bodyYaw = bodyYaw };
            if (IsOwner || IsBot.Value || startSequence == 0 || !EvadeRules.Valid(plan) || !GameplayPhysics.IsFinite(from) || epoch != MovementEpoch.Value)
            { DodgeRefusedRpc(startSequence); return; }
            if (_ownerDodgePending) DodgeRefusedRpc(_ownerDodgeSequence);   // superseded before its command came up
            _ownerDodgePending = true; _ownerDodgeSequence = startSequence; _ownerDodgePlan = plan; _ownerDodgeFrom = from; _ownerDodgeAskedAt = PresentationTime;
            _ownerDodgePressedAt = pressedAt;
            // The request travels apart from the movement stream: its first command may already have been simulated.
            if (_processedSequence == startSequence || MovementProtocol.Newer(_processedSequence, startSequence))
                BeginOwnerDodgeServer((int)(_processedSequence - startSequence) + 1);
        }

        // Host: the command the guest's dodge starts on has come up (UseServerInput). <paramref name="already"/> of its commands
        // were simulated before that; they become its first steps, taken at once.
        private void BeginOwnerDodgeServer(int already)
        {
            _ownerDodgePending = false;
            // Its clip and evade window are dated back to the press, as the guest saw it (EvadeRules.StartTime); its movement
            // goes by their commands.
            double started = System.Math.Min(EvadeRules.StartTime(PresentationTime, _ownerDodgePressedAt), PresentationTime - already * Time.fixedDeltaTime);
            if (already > OwnerDodgeMaxLate || StartDodgeServer(_ownerDodgePlan, started, true) != DodgeAnswer.Started)
            { DodgeRefusedRpc(_ownerDodgeSequence); return; }
            if (already <= 0) return;
            _ownerDodgeTicks = already;
            EvadeRules.DodgeTick(_dodgeEnvelope, already, Time.fixedDeltaTime, Vector2.zero, out float progress);
            StepDodgeCapsule(_dodgeDirection, progress * _dodgeDistance, ref _dodgeDistance, ref _dodgeTravelled, ref _verticalVelocity, Time.fixedDeltaTime);
            SyncedPosition.Value = transform.position;
        }

        // Host, one physics step of a guest's client-stepped dodge: one of their commands, decided as their client decided it.
        // A command that hasn't arrived holds them where they are, as on foot. False when this command is on foot.
        private bool TickOwnerDodgeServer(float dt)
        {
            if (!_inputConsumed) { SyncedPosition.Value = transform.position; return true; }
            _ownerDodgeTicks++;
            if (!EvadeRules.DodgeTick(_dodgeEnvelope, _ownerDodgeTicks, dt, _serverMoveInput, out float progress)) { EndOwnerDodgeServer(); return false; }
            StepDodgeCapsule(_dodgeDirection, progress * _dodgeDistance, ref _dodgeDistance, ref _dodgeTravelled, ref _verticalVelocity, dt);
            _serverJumpRequested = false; IsSprinting.Value = false;
            SyncedPosition.Value = transform.position; SyncedYaw.Value = transform.eulerAngles.y;
            return true;
        }

        private void EndOwnerDodgeServer()
        {
            _ownerDodgeActive = false;
            if (IsDodging && HostDodgeIsOurs) EndBodyActionServer();
        }

        // Host tick: a request whose command never comes, or a dodge whose commands stopped, is given up and resynchronised.
        private void TickOwnerDodgeWatchServer()
        {
            if (_ownerDodgePending && PresentationTime - _ownerDodgeAskedAt > 1.5)
            { _ownerDodgePending = false; DodgeRefusedRpc(_ownerDodgeSequence); }
            if (_ownerDodgeActive && PresentationTime - _ownerDodgeStartedAt > _dodgeEnvelope.seconds + 2.5)
            { EndOwnerDodgeServer(); ResetMovementEpochServer(); SendMovementSnapshot(true); }
        }

        [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
        private void DodgeRefusedRpc(uint startSequence)
        {
            if (IsServer || !IsOwner) return;
            if (_ownDodge && _ownDodgeStartSequence == startSequence) { EndOwnDodge(); _ownDodgeShown.duration = 0; }
            _ownStaminaGuessUntil = 0;
            // To the host those commands were on foot: a replay must walk them, and the next snapshot puts the guest back.
            for (int i = 0; i < _prediction.Count; i++)
                if (_prediction[i].dodging && !MovementProtocol.Newer(startSequence, _prediction[i].input.sequence))
                { var frame = _prediction[i]; frame.dodging = false; _prediction[i] = frame; }
        }

        [Rpc(SendTo.NotOwner, InvokePermission = RpcInvokePermission.Server)]
        private void DodgeSoundRpc(Vector3 at)
        {
            var audio = AudioManager.Instance;
            if (audio != null) audio.Play3D(SoundCue.MeleeSwing, at);
        }

        // ---------------------------------------------------------------- what this peer draws
        // The host's BodyAction, except on a guest's own client while a dodge of theirs runs ahead of the host; the host's
        // later copy of that dodge, already seen there, isn't drawn again.
        public BodyActionState ShownBodyAction
        {
            get
            {
                if (!IsOwner || IsServer) return BodyAction.Value;
                if (_ownDodge || PresentationTime - _ownDodgeShown.started < _ownDodgeShown.duration) return _ownDodgeShown;
                return HostDodgeIsOurs ? default : BodyAction.Value;
            }
        }
        public float ShownBodyActionElapsed => Mathf.Max(0, (float)(PresentationTime - ShownBodyAction.started));
        public bool ShownBodyActionBusy
        {
            get { var shown = ShownBodyAction; return shown.kind != BodyActionKind.None && Mathf.Max(0, (float)(PresentationTime - shown.started)) < shown.duration; }
        }
        public bool ShownDodging => ShownBodyActionBusy && ShownBodyAction.kind == BodyActionKind.Dodge;

        // ---------------------------------------------------------------- the axe passing through a dodge

        private uint _evadedSwing;
        private NetworkPlayerCharacter _evadedBy;

        /// <summary>Server: this guest already went through <paramref name="attacker"/>'s current swing; it can't catch them now.</summary>
        public bool HasEvadedSwing(NetworkPlayerCharacter attacker) => attacker != null && _evadedBy == attacker && _evadedSwing == attacker.ActionState.Value.sequence;

        /// <summary>
        /// Server: this guest's dodge took them through <paramref name="attacker"/>'s swing. Once per swing: stamina back, a
        /// close call on the stats, "DODGED" for both, and when it is the solo player's own dodge a beat of slow motion.
        /// </summary>
        public void EvadedSwingServer(NetworkPlayerCharacter attacker)
        {
            if (!IsServer || attacker == null) return;
            if (HasEvadedSwing(attacker)) return;
            _evadedBy = attacker; _evadedSwing = attacker.ActionState.Value.sequence;
            _stamina = Mathf.Min(MechanicsTuning.Instance.staminaMax, _stamina + EvadeRules.EvadeRefund);
            MatchStateNetwork.Instance?.NoteCloseCallServer(this);
            PresentCombatFeedbackRpc(CombatFeedbackKind.Dodged, attacker.transform.position, 0);
            attacker.PresentCombatFeedbackRpc(CombatFeedbackKind.Dodged, transform.position, 0);
            DodgedFeelRpc(transform.position);
        }

        [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
        private void DodgedFeelRpc(Vector3 at)
        {
            var audio = AudioManager.Instance;
            if (audio != null) audio.Play3D(SoundCue.MeleeSwing, at, 18f, 1.25f);
            // Only the player's own read gets the slow motion: an AI guest dodging the solo Diddy's swing shouldn't slow his game.
            if (IsOwner && !IsBot.Value) SoloMatch.SlowMotion(.45f, .28f);
        }
    }
}
