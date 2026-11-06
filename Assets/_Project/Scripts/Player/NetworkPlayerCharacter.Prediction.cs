using System.Collections.Generic;
using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using Unity.Netcode;
using UnityEngine;

namespace ProjectHollywood.Player
{
    public partial class NetworkPlayerCharacter
    {
        public NetworkVariable<uint> MovementEpoch = new NetworkVariable<uint>(0,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        // dodging: this command was a step of the guest's own dodge (StepOwnDodge), which a replay repeats as dodgeStep.
        private struct PredictedFrame { public MovementCommand input; public Vector3 position; public float vertical; public bool dodging; public Vector3 dodgeStep; public JumpWindowState jumpState; }
        private readonly List<PredictedFrame> _prediction = new List<PredictedFrame>(MovementProtocol.HistoryLimit);
        private readonly MovementInputBuffer _movementInputs = new MovementInputBuffer();
        private MovementCommand _latestLocal, _previousLocal, _olderLocal;
        private Vector2 _capturedMove;
        private float _capturedYaw;
        private bool _capturedSprint, _capturedJumpCancelled, _serverJumpCancelled;
        private JumpWindowState _serverJumpWindow, _predictedJumpWindow;
        private uint _localSequence, _localEpoch, _acceptedSequence, _processedSequence, _reconciledSequence;
        private uint _snapshotSerial;
        private MovementSnapshotOrder _snapshotOrder;
        private bool _batchedInput, _predictionInitialized, _localInputAvailable, _queuedJump;
        // Host: this tick's remote input is late (hold the player still), and this tick ended in plain on-foot movement.
        private bool _holdOnFoot, _steppedOnFoot;
        private float _predictedVertical;
        private byte _serverMovementMode;
        private int _snapshotTicks;
        private Vector3 _predictionCameraOffset;
        public int PredictionCorrections { get; private set; }
        public int PredictionPendingInputs => _prediction.Count;
        public uint LastAcknowledgedInput => _reconciledSequence;
        public float LastPredictionError { get; private set; }
        public uint LastAcceptedSnapshot => _snapshotOrder.Serial;
        public byte PredictionMovementMode => _serverMovementMode;
        public int RejectedSnapshotModeChanges { get; private set; }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private bool _reviewPredictionInput;
        private float _reviewSnapshotSilenceUntil;
        public void SetReviewPredictionInput(Vector2 move, float yaw, bool sprint, bool jump)
        {
            if (!IsOwner) return;
            _reviewPredictionInput = true; QueueLocalMovement(move, yaw, sprint, jump);
        }
#endif

        private void QueueLocalMovement(Vector2 move, float yaw, bool sprint, bool jump)
        {
            _capturedMove = Vector2.ClampMagnitude(move, 1);
            _capturedYaw = yaw; _capturedSprint = sprint;
            _capturedJumpCancelled = false;
            _queuedJump |= jump; _localInputAvailable = true;
        }

        private void TickOwnerMovement(float dt)
        {
            if (!IsOwner || IsBot.Value) return;
            if (IsServer && Role.Value == PlayerRole.Hunter && HunterBotController.BotMatchRequested)
            { _localInputAvailable = false; _queuedJump = false; return; }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (PortReviewProbe.ControlsLocalInput && !_reviewPredictionInput) return;
#endif
            if (!_localInputAvailable) return;
            if (IsServer)
            {
                _serverMoveInput = _capturedMove; _serverLookYaw = _capturedYaw;
                _serverSprintInput = _capturedSprint; _serverJumpRequested |= _queuedJump;
                _serverJumpCancelled = _capturedJumpCancelled;
                _queuedJump = false; _lastMovementInputTime = Time.unscaledTime;
                return;
            }
            if (!_predictionInitialized) return;
            _olderLocal = _previousLocal; _previousLocal = _latestLocal;
            if (++_localSequence == 0) ++_localSequence;
            // Keep sent frames immutable so packet-loss redundancy retransmits the
            // original command even if render-frame input has since changed.
            _latestLocal = new MovementCommand { sequence = _localSequence, epoch = _localEpoch,
                move = _capturedMove, yaw = _capturedYaw, sprint = _capturedSprint, jump = _queuedJump, cancelJump = _capturedJumpCancelled };
            _queuedJump = false;
            if (StepOwnDodge(dt)) { }
            else if (_serverMovementMode == 0)
            {
                EnsurePredictedController();
                SimulateOnFoot(_latestLocal.move, _latestLocal.yaw, _latestLocal.sprint,
                    _latestLocal.jump, ref _predictedVertical, dt, false, _latestLocal.cancelJump);
                _prediction.Add(new PredictedFrame { input = _latestLocal, position = transform.position, vertical = _predictedVertical, jumpState = _predictedJumpWindow });
                if (_prediction.Count > MovementProtocol.HistoryLimit) _prediction.RemoveAt(0);
            }
            else _predictedJumpWindow = default;
            SubmitMovementBatchRpc(_olderLocal, _previousLocal, _latestLocal);
        }

        [Rpc(SendTo.Server, Delivery = RpcDelivery.Unreliable, InvokePermission = RpcInvokePermission.Owner)]
        private void SubmitMovementBatchRpc(MovementCommand oldest, MovementCommand previous, MovementCommand current)
        {
            if (IsBot.Value) return;
            AcceptMovement(oldest); AcceptMovement(previous); AcceptMovement(current);
        }

        private void AcceptMovement(MovementCommand command)
        {
            if (!MovementProtocol.Valid(command) || command.epoch != MovementEpoch.Value
                || !MovementProtocol.Newer(command.sequence, _acceptedSequence)) return;
            command.move = Vector2.ClampMagnitude(command.move, 1);
            command.yaw = Mathf.Repeat(command.yaw, 360);
            _batchedInput = true; _acceptedSequence = command.sequence;
            _movementInputs.Add(command, Time.realtimeSinceStartupAsDouble); _lastMovementInputTime = Time.unscaledTime;
        }

        // One input per host physics tick. A late one holds the player still until it comes, and a backlog is worked off
        // in CatchUpServerMovement (MovementInputBuffer).
        private void PrepareServerMovement()
        {
            _holdOnFoot = false; _inputConsumed = false;
            if (!_batchedInput || IsOwner || IsBot.Value) return;
            _serverMoveInput = Vector2.zero; _serverSprintInput = _serverJumpRequested = false;
            var tick = _movementInputs.BeginTick(Time.realtimeSinceStartupAsDouble, Time.fixedDeltaTime, out var input);
            if (tick == MovementTick.Simulate) UseServerInput(input);
            else _holdOnFoot = tick == MovementTick.Hold;
        }

        private void UseServerInput(MovementCommand input)
        {
            _serverMoveInput = input.move; _serverLookYaw = input.yaw;
            _serverSprintInput = input.sprint; _serverJumpRequested = input.jump;
            _serverJumpCancelled = input.cancelJump;
            _processedSequence = input.sequence;
            // A waiting input being worked off is input too: TickServerMovement's idle check mustn't zero it.
            _lastMovementInputTime = Time.unscaledTime;
            _inputConsumed = true;
            // The command a guest's own dodge started on (RequestSteppedDodgeRpc): from here it is stepped as theirs was.
            if (_ownerDodgePending && !MovementProtocol.Newer(_ownerDodgeSequence, input.sequence))
                BeginOwnerDodgeServer((int)(input.sequence - _ownerDodgeSequence));
        }

        // After late packets or a host stall: one more waiting input this tick, on foot only, within the buffer's budget.
        private void CatchUpServerMovement(float dt)
        {
            if (!_steppedOnFoot || IsOwner || IsBot.Value || ServerMovementMode != 0
                || !_movementInputs.TryCatchUp(out var input)) return;
            UseServerInput(input);
            if (_ownerDodgeActive) { TickMechanicsMovementServer(dt); return; }   // the guest's dodge started on this command
            SyncedYaw.Value = _serverLookYaw;
            StepOnFootServer(dt);
        }

        private byte ServerMovementMode => (byte)((!IsAlive.Value || IsHidden.Value || Role.Value == PlayerRole.Spectator
            || IsStunned.Value) ? 1 : _vaultTimer > 0 ? 2 : IsOilSliding.Value ? 3 : OilRushRemaining.Value > 0 ? 4 : MechanicsMovementLocked && !_ownerDodgeActive ? 5 : 0);

        // cameraYaw: send the guest's own look yaw, not the body's, where a dodge has turned the body away from the camera
        // (a reset makes their camera adopt the snapshot's yaw).
        private void SendMovementSnapshot(bool force = false, bool cameraYaw = false)
        {
            if (!IsSpawned || IsBot.Value || IsOwner) return;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (Time.unscaledTime < _reviewSnapshotSilenceUntil) return;
#endif
            if (!force && ++_snapshotTicks % 2 != 0) return;
            if (++_snapshotSerial == 0) ++_snapshotSerial;
            MovementSnapshotRpc(new MovementSnapshot
            {
                serial = _snapshotSerial, sequence = _processedSequence, epoch = MovementEpoch.Value, position = transform.position,
                yaw = cameraYaw ? _serverLookYaw : transform.eulerAngles.y, vertical = _verticalVelocity, mode = ServerMovementMode, jumpState = _serverJumpWindow
            });
        }

        [Rpc(SendTo.Owner, Delivery = RpcDelivery.Unreliable, InvokePermission = RpcInvokePermission.Server)]
        private void MovementSnapshotRpc(MovementSnapshot state)
        {
            if (IsServer || IsBot.Value || !IsOwner) return;
            SessionController.Instance?.Diagnostics?.HeardFromHost();
            if (_predictionInitialized && state.epoch != _localEpoch && !MovementProtocol.Newer(state.epoch, _localEpoch)) return;
            // Input acknowledgements can stay equal while gravity or a movement mode
            // changes. Order snapshots independently before touching prediction state.
            if (!_snapshotOrder.TryAccept(state.serial))
            { if (state.mode != _serverMovementMode) RejectedSnapshotModeChanges++; return; }
            bool reset = !_predictionInitialized || state.epoch != _localEpoch || state.mode != _serverMovementMode;
            _predictionInitialized = true;
            if (state.epoch != _localEpoch) { _localSequence = 0; _queuedJump = false; _latestLocal.sequence = _previousLocal.sequence = _olderLocal.sequence = 0; }
            _localEpoch = state.epoch; _serverMovementMode = state.mode;
            if (reset) EndOwnDodge();   // the host changed something itself (a hit, a teleport): its word goes
            int anchor = _prediction.FindIndex(p => p.input.sequence == state.sequence);
            LastPredictionError = anchor >= 0 ? Vector3.Distance(_prediction[anchor].position, state.position) : 0;
            bool correct = reset || anchor < 0 || MovementProtocol.NeedsCorrection(_prediction[anchor].position, state.position)
                || !JumpRules.SameState(_prediction[anchor].jumpState, state.jumpState);
            _reconciledSequence = state.sequence;
            if (reset) _prediction.Clear();
            else _prediction.RemoveAll(p => !MovementProtocol.Newer(p.input.sequence, state.sequence));
            if (!correct) return;
            Vector3 before = transform.position;
            if (_cc != null) _cc.enabled = false;
            transform.SetPositionAndRotation(state.position, Quaternion.Euler(0, state.yaw, 0));
            _predictedVertical = state.vertical;
            _predictedJumpWindow = state.mode == 0 ? state.jumpState : default;
            if (_serverMovementMode == 0)
            {
                EnsurePredictedController();
                for (int i = 0; i < _prediction.Count; i++)
                {
                    var frame = _prediction[i]; var input = frame.input;
                    if (frame.dodging) { _predictedJumpWindow = default; _cc.Move(frame.dodgeStep); }
                    else SimulateOnFoot(input.move, input.yaw, input.sprint, input.jump, ref _predictedVertical, Time.fixedDeltaTime, false, input.cancelJump);
                    frame.position = transform.position; frame.vertical = _predictedVertical; frame.jumpState = _predictedJumpWindow; _prediction[i] = frame;
                }
            }
            if (reset || Vector3.Distance(before, transform.position) > 3)
            {
                _predictionCameraOffset = Vector3.zero;
                if (state.epoch != 0 && reset) _localCameraYaw = state.yaw;
            }
            else _predictionCameraOffset += Vector3.ClampMagnitude(before - transform.position, 1.5f);
            PredictionCorrections++;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public System.Collections.IEnumerator ReviewSnapshotOrdering()
        {
            if (!IsServer || IsOwner) yield break;
            _reviewSnapshotSilenceUntil = Time.unscaledTime + 2.2f;
            if (++_snapshotSerial == 0) ++_snapshotSerial;
            var state = new MovementSnapshot { serial = _snapshotSerial, sequence = _processedSequence,
                epoch = MovementEpoch.Value, position = transform.position, yaw = transform.eulerAngles.y,
                vertical = _verticalVelocity, mode = 1 };
            for (int i = 0; i < 3; i++) { MovementSnapshotRpc(state); yield return new WaitForSecondsRealtime(.025f); }
            yield return new WaitForSecondsRealtime(.525f);
            var stale = state; stale.serial--; stale.sequence--; stale.mode = 0;
            for (int i = 0; i < 3; i++) { MovementSnapshotRpc(stale); yield return new WaitForSecondsRealtime(.025f); }
            yield return new WaitForSecondsRealtime(.525f);
            state.serial = ++_snapshotSerial; state.mode = 0;
            for (int i = 0; i < 3; i++) { MovementSnapshotRpc(state); yield return new WaitForSecondsRealtime(.025f); }
        }
#endif

        private void EnsurePredictedController()
        {
            if (_cc == null) return;
            ApplyCapsuleShape();
            _cc.enabled = true;
        }

        private void UpdateOwnerPrediction()
        {
            _predictionCameraOffset *= Mathf.Exp(-12 * Time.unscaledDeltaTime);
            if (!_predictionInitialized || _serverMovementMode != 0)
            {
                if (_cc != null) _cc.enabled = false;
                transform.position = Vector3.Lerp(transform.position, SyncedPosition.Value, 1 - Mathf.Exp(-20 * Time.deltaTime));
                transform.rotation = Quaternion.Euler(0, SyncedYaw.Value, 0);
            }
        }

        private void ResetMovementEpochServer()
        {
            MovementEpoch.Value++;
            _movementInputs.Clear(); _acceptedSequence = _processedSequence = 0;
            _serverMoveInput = Vector2.zero; _serverJumpRequested = false;
            _serverJumpWindow = default; _serverJumpCancelled = false;
            // A client-stepped dodge lives on the commands of one epoch; the guest's client drops its own on the new one.
            _ownerDodgeActive = _ownerDodgePending = false;
        }

        // The axe's lunge onto the swing's target (MeleeAssistRules): it follows them until they dodge, then keeps its last
        // line, and stops at striking distance. The host and the owner's prediction both step it.
        private Vector3 _lungeDirection;
        private uint _lungeSequence;

        private Vector3 LungeOnto(NetworkPlayerCharacter target, float factor, float dt)
        {
            if (_lungeSequence != ActionState.Value.sequence) { _lungeSequence = ActionState.Value.sequence; _lungeDirection = transform.forward; }
            Vector3 to = target.transform.position - transform.position; to.y = 0;
            if (!target.IsDodging && to.sqrMagnitude > .01f) _lungeDirection = to.normalized;
            return Gameplay.MeleeAssistRules.LungeStep(transform.position, target.transform.position, _lungeDirection,
                Gameplay.MeleeAssistRules.TargetLungeSpeed * factor, dt) / dt;
        }

        private void SimulateOnFoot(Vector2 move, float yaw, bool sprint, bool jump, ref float vertical, float dt, bool server, bool cancelJump = false)
        {
            transform.rotation = Quaternion.Euler(0, yaw, 0);
            var cfg = GameConfig.Instance;
            bool swimming = IsSwimming;
            bool sprinting = Role.Value == PlayerRole.Hunter && sprint && move.sqrMagnitude > .01f && !swimming;
            if (server) IsSprinting.Value = sprinting;
            float speed = Role.Value == PlayerRole.Hunter ? (sprinting ? cfg.hunterSprintSpeed : cfg.hunterWalkSpeed)
                : IsOilSlowed.Value ? cfg.survivorOilSlowSpeed : IsCrouching.Value ? cfg.survivorCrouchSpeed : cfg.survivorMoveSpeed;
            speed *= ArsenalSpeedFactor() * ReceiptSpeedFactor() * ItemSpeedFactor() * MechanicsSpeedFactor() * DealSpeedFactor() * PowerSpeedFactor() * SwimSpeedFactor() * GroundSpeedFactor();
            Vector3 velocity = (transform.right * move.x + transform.forward * move.y) * speed;
            // Entry is checked on the host from deliberate running input, before an axe lunge can add its own velocity.
            if (server) TryAutoOpenNearbyDoorServer(velocity);
            // Axe wind-up: a committed lunge forward (replicated ActionState, so the owner predicts it too).
            if (Role.Value == PlayerRole.Hunter && ActionBusy && Gameplay.CombatAimRules.Lunging(ActionState.Value.kind, ActionElapsed))
            {
                float factor = ArsenalSpeedFactor() * ReceiptSpeedFactor();
                var aimed = SwingTarget;
                if (aimed != null && dt > 1e-5f) velocity = LungeOnto(aimed, factor, dt);
                else
                {
                    Vector2 lunge = Gameplay.CombatAimRules.LungeMove(move, speed, factor);
                    velocity = transform.right * lunge.x + transform.forward * lunge.y;
                }
            }
            // Automatic bot matches drive the host's ordinary owner avatar without setting IsBot.
            if (server && (IsBot.Value || (IsOwner && Role.Value == PlayerRole.Hunter && HunterBotController.BotMatchRequested)))
                velocity = BotTravelLimit.Step(velocity, dt, ref _botTravelRemaining);
            if (_cc != null && _cc.enabled)
            {
                ref var jumpState = ref (server ? ref _serverJumpWindow : ref _predictedJumpWindow);
                bool grounded = _cc.isGrounded && vertical <= 0f;
                bool canJump = !cancelJump && IsAlive.Value && !IsHidden.Value && !IsStunned.Value && !IsDowned && !swimming &&
                    !IsDealt && !IsRecoveryProxy.Value && !MechanicsMovementLocked && !IsDodging;
                bool launch = JumpRules.Step(ref jumpState, grounded, jump, canJump, dt);
                if (grounded) vertical = -2;
                else vertical += cfg.gravity * dt;
                if (launch)
                {
                    if (server && Role.Value == PlayerRole.Survivor && TryTriggerForwardVaultServer()) return;
                    vertical = Mathf.Sqrt(cfg.jumpHeight * -2 * cfg.gravity);
                }
                velocity.y = vertical;
                var collisions = _cc.Move(velocity * dt);
                // Hitting a low ceiling ends the upward push immediately instead of scraping it for the rest of the jump.
                if ((collisions & CollisionFlags.Above) != 0 && vertical > 0f) { vertical = 0f; jumpState = default; }
            }
        }
    }
}
