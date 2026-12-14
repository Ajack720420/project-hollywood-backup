using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using ProjectHollywood.Audio;
using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using ProjectHollywood.Networking;
using ProjectHollywood.UI;

namespace ProjectHollywood.Player
{
    /// <summary>
    /// Networked player/bot character controller ported from Bp_Survivor, Bp_MasterKiller, and Bp_ClownKiller.
    /// Enforces server-authoritative movement, role speed limits, melee damage, baseball bat stuns,
    /// baby oil slow debuffs, medkit healing, hiding spot occupancy, vaulting, and spectator camera cycling.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public partial class NetworkPlayerCharacter : NetworkBehaviour
    {
        public static NetworkPlayerCharacter LocalPlayer { get; private set; }

        public event System.Action<CombatFeedback> CombatFeedbackReceived;

        [Header("Visual Roots")]
        public GameObject hunterVisualRoot;
        public GameObject survivorVisualRoot;
        public GameObject equippedBatVisual;
        public GameObject equippedOilVisual;
        public GameObject revealBeaconVisual;

        public NetworkVariable<PlayerRole> Role = new NetworkVariable<PlayerRole>(
            PlayerRole.Survivor,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<FixedString64Bytes> PlayerNameNet = new NetworkVariable<FixedString64Bytes>(
            "Player",
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<bool> IsBot = new NetworkVariable<bool>(
            false,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<int> Health = new NetworkVariable<int>(
            100,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<bool> IsAlive = new NetworkVariable<bool>(
            true,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<bool> IsHidden = new NetworkVariable<bool>(
            false,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<bool> IsCrouching = new NetworkVariable<bool>(
            false,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<bool> IsSprinting = new NetworkVariable<bool>(
            false,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<bool> IsStunned = new NetworkVariable<bool>(
            false,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<float> StunRemaining = new NetworkVariable<float>(
            0f,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<bool> IsOilSlowed = new NetworkVariable<bool>(
            false,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<float> OilSlowRemaining = new NetworkVariable<float>(
            0f,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<bool> IsCloaked = new NetworkVariable<bool>(
            false,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<float> CloakRemaining = new NetworkVariable<float>(
            0f,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<bool> IsSeeActive = new NetworkVariable<bool>(
            false,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<float> SeeRemaining = new NetworkVariable<float>(
            0f,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<bool> IsFlashlightOn = new NetworkVariable<bool>(
            false,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        private Light _flashlightSpot;

        public NetworkVariable<int> MedkitCount = new NetworkVariable<int>(
            1,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<int> BabyOilCount = new NetworkVariable<int>(
            0,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<int> BatDurability = new NetworkVariable<int>(
            0,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<Vector3> SyncedPosition = new NetworkVariable<Vector3>(
            Vector3.zero,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<float> SyncedYaw = new NetworkVariable<float>(
            0f,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        private CharacterController _cc;
        private Vector2 _serverMoveInput;
        private float _serverLookYaw;
        private bool _serverSprintInput;
        private bool _serverJumpRequested;
        private float _verticalVelocity;

        private float _meleeCooldownTimer;
        private float _seeCooldownTimer;
        private float _cloakCooldownTimer;
        private float _vaultTimer;
        private Vector3 _vaultTargetPos;
        private Vector3 _vaultStartPos;
        private float _vaultDuration;
        private Transform _vaultObstacle;
        private float _lastMovementInputTime;
        private bool _spawnAsBot;
        private string _botName;
        private uint _nextOilShotId;

        public bool CanActServer => IsServer && IsSpawned && IsAlive.Value && !IsRecoveryProxy.Value && !IsStunned.Value && !IsDealt &&
            Role.Value != PlayerRole.Spectator && MatchStateNetwork.Instance != null &&
            MatchStateNetwork.Instance.IsSpawned && MatchStateNetwork.Instance.Phase.Value == MatchPhase.Playing;

        private HidingSpotInteractable _currentHidingSpot;

        // Local camera & interaction state
        private float _localCameraYaw;
        private float _localCameraPitch = 16f;
        private bool _cursorLocked;
        public string CurrentInteractionPrompt { get; private set; } = string.Empty;
        /// <summary>The door, closet, seat or item the interact button would use right now (owner only; InteractionHighlight
        /// glows it). Null when the prompt is about something else (a downed guest, hiding, spectating) or there is none.</summary>
        public Component CurrentInteractableTarget { get; private set; }

        private void Awake()
        {
            _cc = GetComponent<CharacterController>();
            EnsureVisualHierarchy();
        }

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            if (IsServer)
            {
                InitializeRecoveryProxy();
                if (!IsRecoveryProxy.Value && SessionController.Instance != null && SessionController.Instance.TryGetAdmission(OwnerClientId, out var admission))
                    PlayerNameNet.Value = admission.name;
            }

            if (IsServer && _spawnAsBot)
            {
                IsBot.Value = true;
                PlayerNameNet.Value = _botName;
            }

            if (IsOwner && !IsBot.Value && !IsRecoveryProxy.Value)
            {
                LocalPlayer = this;
                _localCameraYaw = transform.eulerAngles.y;
                if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                {
                    ProjectHollywood.UI.CombatFeedbackHud.Attach(this);
                    ProjectHollywood.UI.ScreenEffectsDirector.Attach(this);
                    ProjectHollywood.UI.ChasePresentation.Attach(this);
                    ProjectHollywood.UI.BloodScreenOverlay.Attach(this);
                    ProjectHollywood.UI.EvidencePickupCard.Attach(this);
                }

                string desiredName = SessionController.Instance != null ? SessionController.Instance.localPlayerName : $"Player_{OwnerClientId}";
                PlayerRole desiredPref = SessionController.Instance != null ? SessionController.Instance.preferredRole : PlayerRole.None;
                RegisterPlayerIdentityServerRpc(desiredName, desiredPref);
                // Only an unlocked character is ever asked for (a pick saved before it was locked falls back).
                RequestSurvivorCharacterRpc((byte)ProjectHollywood.Progression.PlayerProgress.PlayableSurvivor);
            }

            if (IsServer)
            {
                SyncedPosition.Value = transform.position;
                SyncedYaw.Value = transform.eulerAngles.y;
                if (MatchStateNetwork.Instance != null)
                {
                    if (!IsRecoveryProxy.Value) MatchStateNetwork.Instance.RegisterSpawnedCharacterServer(this);
                }
            }

            // The survivor character goes on before anything attaches to the body (motion, held items, sockets).
            ApplySurvivorLook();
            SurvivorLook.OnValueChanged += (_, _) => ApplySurvivorLook();
            Role.OnValueChanged += (_, _) => RefreshVisualState();
            IsAlive.OnValueChanged += (_, _) => RefreshVisualState();
            IsHidden.OnValueChanged += (_, _) => RefreshVisualState();
            // Diddy's screen draws the X-ray (XRayVision decides whose screen from the local player).
            XRayRemaining.OnValueChanged += (was, now) =>
            {
                if (now <= 0f) return;
                XRayVision.Ensure();
                if (was <= 0f) XRayVision.Pulse(transform.position);
            };
            IsCloaked.OnValueChanged += (_, _) => RefreshVisualState();
            BatDurability.OnValueChanged += (_, _) => RefreshVisualState();
            BabyOilCount.OnValueChanged += (_, _) => RefreshVisualState();
            IsFlashlightOn.OnValueChanged += (_, _) => RefreshVisualState();
            IsCrouching.OnValueChanged += (_, _) => ApplyCapsuleShape();
            Deal.OnValueChanged += (_, _) => ApplyCapsuleShape();

            RefreshVisualState();
            if (IsServer)
            {
                if (!GetComponent<BotPathFollower>()) gameObject.AddComponent<BotPathFollower>();
                if (!GetComponent<HunterBotController>()) gameObject.AddComponent<HunterBotController>();
            }
            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                SurvivorWardrobe.Attach(this);
                SkeletalActionPresentation.Attach(this);
                BloodPresenter.Attach(this);
                SwimPresentation.Attach(this);
            }
            InitializeOilPresentation();
            StealthAudioDirector.Register(this);
            RegisterChaseActor();
            InitializeYNArsenalPresentation();
            InitializeUniqueItemPresentation();
            InitializeMechanics();
            InitializeVoice();
            InitializeGameplayAssists();
            InitializeCreatorLook();
            if (IsOwner && !IsBot.Value && !IsRecoveryProxy.Value) UI.TouchControlsHud.Attach(this);
            EquippedSurvivorWeapon.OnValueChanged += (_, _) => RefreshVisualState();
        }

        public override void OnNetworkDespawn()
        {
            ShutdownCreatorLook();
            ShutdownGameplayAssists();
            ResetOrbitPresentation();
            // The recovery capture below must still see the deal this guest is leaving (down, carried, at a table).
            if (IsServer) { _dealAtDeparture = Deal.Value; ClearDealServer(); }
            ShutdownMechanics();
            ShutdownVoice();
            StealthAudioDirector.Unregister(this);
            UnregisterChaseActor();
            if (IsServer && _currentHidingSpot != null)
            {
                _currentHidingSpot.ForceReleaseServer();
                _currentHidingSpot = null;
            }
            if (IsServer) DismountScooterIfRidingServer();
            if (IsServer) MatchStateNetwork.Instance?.ReleaseDepartingCarrierServer(this);

            if (IsServer && !IsBot.Value && !IsRecoveryProxy.Value)
            {
                SessionController.Instance?.CacheRecoveryState(this);
                SessionController.Instance?.CaptureFinalDeparture(this);
            }

            if (LocalPlayer == this)
            {
                LocalPlayer = null;
            }
            base.OnNetworkDespawn();
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void RegisterPlayerIdentityServerRpc(FixedString64Bytes playerName, PlayerRole preferredRole)
        {
            if (MatchStateNetwork.Instance != null && MatchStateNetwork.Instance.Phase.Value != MatchPhase.WaitingForPlayers) return;
            if (preferredRole != PlayerRole.Hunter && preferredRole != PlayerRole.Survivor) preferredRole = PlayerRole.None;
            // The roster feeds the scoreboard and the host's kick buttons, so it gets the cleaned name too, never the
            // raw client text (which could carry rich-text tags or invisible characters).
            string cleanName = JoinTicket.CleanName(playerName.ToString());
            PlayerNameNet.Value = cleanName;
            if (MatchStateNetwork.Instance != null)
            {
                MatchStateNetwork.Instance.UpdatePlayerPreferenceServer(OwnerClientId, cleanName, preferredRole);
            }
        }

        private void Update()
        {
            if (!IsSpawned) return;

            if (IsOwner && !IsBot.Value && !IsRecoveryProxy.Value)
            {
                GatherAndSendLocalInput();
                UpdateLocalInteractionPrompt();
            }

            if (IsServer)
            {
                TickServerTimers(Time.deltaTime);
                TickSwimmingServer();
            }
            else if (IsOwner && !IsBot.Value && !IsRecoveryProxy.Value)
            {
                UpdateOwnerPrediction();
            }
            else
            {
                // Smoothly interpolate non-server authority transforms from server SyncedPosition/Yaw
                if (_cc != null) _cc.enabled = false;
                transform.position = RemoteMotionRules.Step(ref _remoteTrack, transform.position, SyncedPosition.Value, Time.time, Time.deltaTime);
                Quaternion targetRot = Quaternion.Euler(0f, SyncedYaw.Value, 0f);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, Time.deltaTime * 16f);
            }

            RefreshRevealBeaconVisibility();
            if (!IsAlive.Value) RefreshVisualState();
        }

        private void FixedUpdate()
        {
            if (!IsSpawned) return;
            TickOwnerMovement(Time.fixedDeltaTime);
            if (IsServer)
            {
                PrepareServerMovement();
                TickServerMovement(Time.fixedDeltaTime);
                CatchUpServerMovement(Time.fixedDeltaTime);
                TickAutoPickupServer();
                SessionController.Instance?.CacheRecoveryState(this);
                SendMovementSnapshot();
            }
        }

        public void ConfigureBotBeforeSpawn(string botName)
        {
            _spawnAsBot = true;
            _botName = botName;
        }

        private void LateUpdate()
        {
            UpdateFlashlightPresentation();
            UpdatePresentationFlags();
            if (IsOwner && !IsBot.Value && !IsRecoveryProxy.Value)
            {
                UpdateLocalThirdPersonCamera();
            }
        }

        private void GatherAndSendLocalInput()
        {
            if (PlayerMenuUI.BlocksGameplay)
            {
                StopLocalInputForMenu();
                return;
            }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (PortReviewProbe.ControlsLocalInput) return;
#endif
            var mouse = Mouse.current;

            // Automated smoke-run movement verification when launched with -smokeSeconds
            if (SessionController.Instance != null && SessionController.Instance.IsAutomatedSmokeRun)
            {
                float t = Time.time;
                Vector2 autoMove = new Vector2(Mathf.Sin(t * 0.9f), Mathf.Cos(t * 0.9f));
                _localCameraYaw = (t * 35f) % 360f;
                QueueLocalMovement(autoMove, _localCameraYaw, true, false);
                return;
            }
            if (!PlayerMenuUI.HasInputFocus) { StopLocalInputForMenu(); return; }

            var match = MatchStateNetwork.Instance;
            bool playing = match != null && match.IsSpawned && match.Phase.Value == MatchPhase.Playing;
            if (!playing)
            {
                StopLocalInputForMenu();
                SetCursorLocked(false);
                _wheelUseSet = false;
                ResetLockOn();
                return;
            }

            var selected = UnityEngine.EventSystems.EventSystem.current?.currentSelectedGameObject;
            if (selected != null && selected.TryGetComponent<UnityEngine.UI.InputField>(out var field) && field.isFocused)
            { StopLocalInputForMenu(); return; }

            bool lookActive = _cursorLocked || (mouse != null && mouse.rightButton.isPressed);
            if (GameControls.UsingController) Cursor.visible = false;
            var input = GameControls.Read(RuntimePlayerSettings.Data, Time.deltaTime, lookActive);
            // Aiming down a hangout gun (left trigger / right mouse): the look slows as the view zooms, and slows more on a target.
            _adsHeld = HangoutOn ? ReadHangoutAimHeld() : ReadMatchAimHeld(input);
            if (_adsHeld || _adsBlend > 0f) input.look *= HangoutAimRules.LookMultiplier(_adsBlend, _adsHeld && HangoutOn && HangoutAimOnTarget());
            else if (HangoutOn && HangoutAimOnTarget()) input.look *= HangoutAimRules.FrictionScale;
            PreprocessMechanicsInput(ref input);
            PreprocessWeaponWheel(ref input);
            if (SoloMatch.Practice) UI.PracticeHud.Report(input);
            ApplyLockOn(ref input);
            if (input.look.sqrMagnitude > 1e-4f) _spectateLookAt = Time.unscaledTime;   // a spectator's own look holds their view (Camera.cs)
            _localCameraYaw = Mathf.Repeat(_localCameraYaw + input.look.x, 360f);
            _localCameraPitch = Mathf.Clamp(_localCameraPitch - input.look.y, -25f, 60f);
            if (!IsAlive.Value || Role.Value == PlayerRole.Spectator)
            {
                StopLocalInputForMenu();
                if (input.spectate) _spectateAdvance = true;
                return;
            }

            TickStuckHint(input.move);
            if (IsRidingVehicle) QueueLocalMovement(Vector2.zero, _localCameraYaw, false, false);   // the car does the moving
            else if (!(IsServer && Role.Value == PlayerRole.Hunter && HunterBotController.BotMatchRequested))
                QueueLocalMovement(input.move, _localCameraYaw, input.sprint, input.jump);
            // A hangout has its own guns (NetworkPlayerCharacter.Guns); a match has the arsenal.
            if (HangoutOn) { if (!_mechanicsSwallowsDigits && !IsRidingVehicle) GatherHangoutGunInput(); }
            else if (!_mechanicsSwallowsDigits) GatherYNArsenalInput(ref input);
            if (input.crouch) ToggleCrouchServerRpc();
            if (input.interact) RequestInteractServerRpc();

            // Primary Attack: Left Mouse Button (when not clicking UI) or V key
            bool pointerOverUi = UnityEngine.EventSystems.EventSystem.current != null &&
                                 UnityEngine.EventSystems.EventSystem.current.IsPointerOverGameObject();
            bool attackPressed = !_mechanicsSwallowsClick && (input.attack ||
                                 (mouse != null && mouse.leftButton.wasPressedThisFrame && !pointerOverUi));
            if (mouse != null && mouse.leftButton.wasPressedThisFrame && !pointerOverUi && !_cursorLocked && !_mechanicsSwallowsClick)
            {
                SetCursorLocked(true);
                attackPressed = false;
            }
            if (IsRidingVehicle) { GatherVehicleInput(input, attackPressed); return; }
            if (IsRidingScooter)
            {
                bool ringBell = GameControls.UsingController
                    ? GameControls.Pressed(Gamepad.current?.rightShoulder) || input.padFire
                    : attackPressed;
                if (ringBell) RequestScooterBellRpc();
                if (input.flashlight) ToggleFlashlightServerRpc();
                HandlePingInput(input);
                return;
            }
            // To the weapon in hand, or the one the empty-weapon fallback switches to (NetworkPlayerCharacter.WeaponFallback).
            // At a hangout the attack button is the slap, the gun in hand, or in a car the horn (NetworkPlayerCharacter.Guns / Vehicles).
            // A pad's swing is a slap there, whatever's in hand; its fire button shoots, or slaps with empty hands.
            if (HangoutOn)
            {
                if (input.padSwing) RequestPrimaryAttackServerRpc();
                HangoutAttack(attackPressed || input.padFire, pointerOverUi);
            }
            else
            {
                if (attackPressed) SendAttackPress();
                if (input.padSwing) SendPadSwing();
                if (input.padFire) SendPadFire();
            }
            if (!HangoutOn) TickWeaponFallback();

            // Oil gun and match-unlocked moves; B retains the original oil bottle.
            // (At a hangout the left trigger aims the gun in hand instead.)
            if (input.oilGun && !(HangoutOn && HangoutGunHeld != HangoutGun.Fists))
            {
                if (Role.Value == PlayerRole.Hunter) RequestQuickOilGunAtRpc(OilAimPoint(), PadAim);
                else RequestSurvivorRayAtRpc(false, CrosshairAimPoint());
            }
            if (input.spray) RequestOilGunAtRpc(OilAimPoint(), true, PadAim);
            if (input.rush) RequestOilRushRpc();
            // A pad's bumper is Diddy's bottle and a guest's dodge (PadLayout.Item).
            if (Role.Value == PlayerRole.Hunter) { input.oilBottle |= input.padItem; input.oilBottleHeld |= input.padItemHeld; HandleHunterBottleInput(input); }
            else if (Role.Value == PlayerRole.Survivor) { input.dodge |= input.padItem; if (HangoutOn) input.drink |= input.decoy; }
            if (input.heal) RequestHealServerRpc();
            // Diddy's Reveal is his X-ray (XRayRules); a guest's still lights a beacon over him.
            if (input.reveal) { if (Role.Value == PlayerRole.Hunter) RequestXRayRpc(); else RequestSeeAbilityServerRpc(); }
            if (input.cloak) RequestCloakAbilityServerRpc();
            if (input.shout && Role.Value == PlayerRole.Hunter) RequestShoutRpc();
            // A guest's decoy burner (X / D-pad up) goes where they're aiming; Diddy's boost is H / Y.
            if (input.decoy && Role.Value == PlayerRole.Survivor && Decoys.Value > 0) RequestDecoyRpc(CrosshairAimPoint());
            if (input.boost && Role.Value == PlayerRole.Hunter) RequestPinkRpc();
            // A guest's item button uses the gadget in hand, or tips out the cooking oil when there isn't one; B always spills.
            if (input.gadget && Role.Value == PlayerRole.Survivor)
            {
                if (HeldGadget.Value == Gadget.None && GreaseCharges.Value > 0) RequestCookingOilRpc();
                else RequestUseGadgetAtRpc(CrosshairAimPoint());
            }
            else if (input.oilBottle && Role.Value == PlayerRole.Survivor && (GreaseCharges.Value > 0 || IsTraitor.Value)) RequestCookingOilRpc();
            if (input.flashlight) ToggleFlashlightServerRpc();
            HandlePingInput(input);
            SendMechanicsInput(input);
        }

        public void StopLocalInputForMenu()
            => StopLocalInput(true);

        /// <summary>Clear old touch commands when a controller takes over, without cancelling its clicked sprint.</summary>
        public void StopLocalInputForControllerHandoff()
            => StopLocalInput(false);

        private void StopLocalInput(bool resetSprint)
        {
            // Cancelling a hold for a menu/interruption is not a release-to-throw when play resumes.
            CancelHeldBottleInput();
            CloseWeaponWheel();
            if (resetSprint) GameControls.ResetSprintToggle();
            QueueLocalMovement(Vector2.zero, _localCameraYaw, false, false);
            _queuedJump = false;
            _capturedJumpCancelled = true; _predictedJumpWindow = default;
            if (!IsServer) return;
            _serverMoveInput = Vector2.zero;
            _serverSprintInput = false;
            _serverJumpRequested = false;
            _serverJumpWindow = default; _serverJumpCancelled = true;
        }

        public void CancelHeldBottleInput()
        {
            _bottleDownAt = -1f;
            _bottlePoured = false;
        }

        public void SetCursorLocked(bool locked)
        {
            _cursorLocked = locked;
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        // Horizontal metres the current bot input may still move this bot (BotTravelLimit).
        private float _botTravelRemaining = BotTravelLimit.Unlimited;

        /// <summary>
        /// Bot steering, applied on every physics step until the next call. <paramref name="travel"/> caps how far this
        /// input may move the bot, so a slow frame's many physics steps cannot carry it past its target.
        /// </summary>
        public void SetBotInputServer(Vector2 move, float yaw, bool sprint, float travel = BotTravelLimit.Unlimited)
        {
            if (!IsServer || !GameplayPhysics.IsFinite(move) || !GameplayPhysics.IsFinite(yaw)) return;
            _serverMoveInput = Vector2.ClampMagnitude(move, 1f);
            _serverLookYaw = yaw;
            _serverSprintInput = sprint;
            _botTravelRemaining = BotTravelLimit.Sanitize(travel);
            _lastMovementInputTime = Time.unscaledTime;
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void SubmitMovementInputServerRpc(Vector2 move, float yaw, bool sprint, bool jump)
        {
            if (!GameplayPhysics.IsFinite(move) || !GameplayPhysics.IsFinite(yaw)) return;
            _batchedInput = false; _movementInputs.Clear();
            _serverJumpCancelled = false;
            _serverMoveInput = Vector2.ClampMagnitude(move, 1f);
            _serverLookYaw = Mathf.Repeat(yaw, 360f);
            _serverSprintInput = sprint;
            _lastMovementInputTime = Time.unscaledTime;
            if (jump) _serverJumpRequested = true;
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void ToggleCrouchServerRpc() => SetCrouchServer(!IsCrouching.Value);

        /// <summary>Server: crouch or stand (bots call this directly). Standing up needs headroom.</summary>
        public void SetCrouchServer(bool crouch)
        {
            if (!IsServer || IsCrouching.Value == crouch) return;
            if (!CanActServer || IsHidden.Value || Role.Value != PlayerRole.Survivor || MechanicsMovementLocked || IsRidingScooter) return;
            if (crouch && IsSwimming) return;
            if (!crouch && !GameplayPhysics.CanOccupy(transform.position, 1.8f, _cc.radius, transform)) return;
            IsCrouching.Value = crouch;
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void RequestInteractServerRpc()
        {
            PerformInteractServer();
        }

        public void PerformInteractServer()
        {
            if (!CanActServer || IsRidingTrain) return;
            if (IsRidingVehicle) { RidingVehicle.ExitServer(this); return; }
            if (TryScooterInteractServer()) return;
            if (TryDealInteractServer()) return;
            if (TryMechanicsInteractServer()) return;

            // If currently inside a hiding spot, pressing F exits that hiding spot
            if (IsHidden.Value && _currentHidingSpot != null)
            {
                _currentHidingSpot.LeaveServer(this);
                return;
            }

            IInteractable best = FindBestInteractable(out _);
            if (best != null)
            {
                best.InteractServer(this);
            }
        }

        // Shared query buffers: the prompt runs this every frame, so it must not allocate (main thread only).
        private static Collider[] _interactHits = new Collider[128];
        private static readonly List<MonoBehaviour> _interactParents = new List<MonoBehaviour>(16);

        private IInteractable FindBestInteractable(out float bestDist)
        {
            bestDist = GameConfig.Instance != null ? GameConfig.Instance.interactDistance : 2.6f;
            float reach = bestDist, bestScore = float.MaxValue;
            IInteractable best = null;
            bool bestAvailable = false;
            Vector3 forward = transform.forward; forward.y = 0f; forward = forward.sqrMagnitude > .001f ? forward.normalized : Vector3.forward;

            Vector3 centre = transform.position + Vector3.up * 0.9f;
            int count = Physics.OverlapSphereNonAlloc(centre, bestDist, _interactHits);
            if (count == _interactHits.Length)
            {
                _interactHits = new Collider[_interactHits.Length * 2];
                count = Physics.OverlapSphereNonAlloc(centre, bestDist, _interactHits);
            }
            Collider[] hits = _interactHits;
            for (int i = 0; i < count; i++)
            {
                hits[i].GetComponentsInParent(false, _interactParents);
                var interactables = _interactParents;
                for (int j = 0; j < interactables.Count; j++)
                {
                    if (interactables[j] is IInteractable candidate && candidate.CanInteract(this))
                    {
                        float d = Vector3.Distance(transform.position, interactables[j].transform.position);
                        Vector3 eye = transform.position + Vector3.up * 0.9f;
                        Vector3 target = hits[i].ClosestPoint(eye);
                        // Nearest wins, but what you're facing counts for most of a metre: a door and a window side by
                        // side, the one in front of you is the one the prompt is about.
                        Vector3 toward = target - transform.position; toward.y = 0f;
                        float facing = toward.sqrMagnitude > .0001f ? Mathf.Clamp01(Vector3.Dot(forward, toward.normalized)) : 1f;
                        float score = d - .8f * facing;
                        bool available = !(candidate is IInteractionAvailability state) || state.HasAvailableAction(this);
                        if (d <= reach && (best == null || InteractionSelectionRules.Prefer(available, score, bestAvailable, bestScore)) &&
                            GameplayPhysics.HasLineOfSight(eye, target, transform, interactables[j].transform))
                        {
                            bestScore = score; bestDist = d; bestAvailable = available;
                            best = candidate;
                        }
                    }
                }
            }
            return best;
        }

        private void UpdateLocalInteractionPrompt()
        {
            CurrentInteractableTarget = null;
            if (!IsAlive.Value || Role.Value == PlayerRole.Spectator)
            {
                CurrentInteractionPrompt = $"SPECTATING — Press [{GameControls.SpectateLabel}] to cycle living players";
                return;
            }

            if (IsHidden.Value)
            {
                CurrentInteractionPrompt = IsRidingTrain ? RidePrompt() : IsRidingVehicle ? VehiclePrompt() : $"[{GameControls.InteractLabel}] Exit Hiding Spot";
                return;
            }

            if (TryScooterPrompt(out string scooterPrompt)) { CurrentInteractionPrompt = scooterPrompt; return; }
            if (TryDealPrompt(out string dealPrompt)) { CurrentInteractionPrompt = dealPrompt; return; }
            if (TryMechanicsPrompt(out string mechanicsPrompt)) { CurrentInteractionPrompt = mechanicsPrompt; return; }

            IInteractable best = FindBestInteractable(out _);
            CurrentInteractionPrompt = best != null ? InteractionSelectionRules.BindPrompt(best.GetPromptText(this), GameControls.InteractLabel,
                GameControls.Hint(GameControls.South, "JUMP", "Space")) : string.Empty;
            if (best != null && CurrentInteractionPrompt.Length > 0) CurrentInteractableTarget = best as Component;
            if (best == null && TryStealthPrompt(out string stealthPrompt)) CurrentInteractionPrompt = stealthPrompt;
        }

        private void TickServerTimers(float dt)
        {
            TickCharacterActionServer();
            TickChaseServer(dt);
            TickYNArsenalServer(dt);
            TickOilArsenalServer(dt);
            TickReceiptServer(dt);
            TickUniqueItemsServer(dt);
            TickDealServer(dt);
            TickCoverServer();
            TickPowersServer(dt);
            TickXRayServer(dt);
            TickMechanicsServer(dt);
            TickVoiceServer();
            if (_meleeCooldownTimer > 0f) _meleeCooldownTimer -= dt;
            if (_seeCooldownTimer > 0f) _seeCooldownTimer -= dt;
            if (_cloakCooldownTimer > 0f) _cloakCooldownTimer -= dt;

            if (IsStunned.Value)
            {
                StunRemaining.Value = Mathf.Max(0f, StunRemaining.Value - dt);
                if (StunRemaining.Value <= 0f)
                {
                    IsStunned.Value = false;
                }
            }

            if (IsOilSlowed.Value)
            {
                OilSlowRemaining.Value = Mathf.Max(0f, OilSlowRemaining.Value - dt);
                if (OilSlowRemaining.Value <= 0f)
                {
                    IsOilSlowed.Value = false;
                }
            }

            if (IsSeeActive.Value)
            {
                SeeRemaining.Value = Mathf.Max(0f, SeeRemaining.Value - dt);
                if (SeeRemaining.Value <= 0f)
                {
                    IsSeeActive.Value = false;
                }
            }

            if (IsCloaked.Value)
            {
                CloakRemaining.Value = Mathf.Max(0f, CloakRemaining.Value - dt);
                if (CloakRemaining.Value <= 0f)
                {
                    IsCloaked.Value = false;
                }
            }
        }

        private void TickServerMovement(float dt)
        {
            _steppedOnFoot = false;
            if (ServerMovementMode != 0 || IsDodging) _serverJumpWindow = default;
            if (!IsBot.Value && Time.unscaledTime - _lastMovementInputTime > MovementInputBuffer.HoldSeconds)
            {
                _serverMoveInput = Vector2.zero;
                _serverSprintInput = false;
                _serverJumpRequested = false;
            }
            if (!IsAlive.Value || Role.Value == PlayerRole.Spectator || IsHidden.Value)
            {
                if (!IsAlive.Value && Role.Value == PlayerRole.Survivor && !IsHidden.Value) SettleFallenBodyServer(dt);
                if (IsHidden.Value && IsAlive.Value) FollowVehicleServer();   // a rider's body goes where the car goes
                SyncedPosition.Value = transform.position;
                SyncedYaw.Value = transform.eulerAngles.y;
                return;
            }

            if (CatchFallenServer()) return;   // dropped out of the world: back where they last stood (Unstuck.cs)
            if (TickDealMovementServer(dt)) return;
            if (TickOilMovementServer(dt)) return;
            if (TickMechanicsMovementServer(dt)) return;

            // A window dive cut short (frozen, pulled, teleported) must never leave anyone inside the wall: finish it.
            if (_vaultThroughWall && _vaultTimer <= 0f)
            {
                _vaultThroughWall = false; _vaultArc = 0f;
                if (Vector3.Distance(transform.position, _vaultTargetPos) < 4f) transform.position = _vaultTargetPos;
                CarryOutOfVaultServer();
                RefreshVisualState();
            }
            if (_vaultTimer > 0f)
            {
                _vaultTimer -= dt;
                // Eased along the same line and arc in the same time (VaultRules.Ease), so the body slows into the hands and out.
                float t = VaultLineShare(Mathf.Clamp01(1f - _vaultTimer / _vaultDuration));
                Vector3 next = Vector3.Lerp(_vaultStartPos, _vaultTargetPos, t) + Vector3.up * (Mathf.Sin(t * Mathf.PI) * (_vaultArc > 0f ? _vaultArc : 0.8f));
                if (!_vaultThroughWall && !GameplayPhysics.CanOccupy(next, _cc.height, _cc.radius, transform, _vaultObstacle))
                {
                    _vaultTimer = 0;
                }
                else transform.position = next;
                if (_vaultTimer <= 0f) { _vaultArc = 0f; _vaultThroughWall = false; CarryOutOfVaultServer(); RefreshVisualState(); }
                SyncedPosition.Value = transform.position;
                return;
            }

            transform.rotation = Quaternion.Euler(0f, _serverLookYaw, 0f);
            SyncedYaw.Value = _serverLookYaw;

            if (IsStunned.Value)
            {
                // No control while stunned, but gravity still applies: a hunter stunned mid-jump drops instead of hanging in the air.
                SimulateOnFoot(Vector2.zero, _serverLookYaw, false, false, ref _verticalVelocity, dt, true);
                IsSprinting.Value = false;
                SyncedPosition.Value = transform.position;
                return;
            }

            // A remote player's next input is late: they wait where they are instead of stopping or falling.
            if (_holdOnFoot)
            {
                SyncedPosition.Value = transform.position;
                return;
            }

            StepOnFootServer(dt);
        }

        private void StepOnFootServer(float dt)
        {
            SimulateOnFoot(_serverMoveInput, _serverLookYaw, _serverSprintInput,
                _serverJumpRequested, ref _verticalVelocity, dt, true, _serverJumpCancelled);
            _serverJumpRequested = false;

            SyncedPosition.Value = transform.position;
            _steppedOnFoot = true;
            TrackFootholdServer();
        }

        private readonly RaycastHit[] _bodyGroundHits = new RaycastHit[8];

        // An eliminated survivor's controller is off, so a body killed mid-jump or mid-fall is dropped to the floor here.
        private void SettleFallenBodyServer(float dt)
        {
            int hits = Physics.RaycastNonAlloc(transform.position + Vector3.up * .3f, Vector3.down, _bodyGroundHits, 60f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float gap = float.MaxValue;
            for (int i = 0; i < hits; i++)
            {
                var hit = _bodyGroundHits[i];
                if (hit.transform.IsChildOf(transform) || hit.normal.y < .45f) continue;
                gap = Mathf.Min(gap, hit.distance - .3f);
            }
            if (gap == float.MaxValue || gap <= .01f) { _verticalVelocity = 0f; return; }
            float gravity = GameConfig.Instance != null ? GameConfig.Instance.gravity : -22f;
            _verticalVelocity = Mathf.Min(0f, _verticalVelocity) + gravity * dt;
            transform.position += Vector3.down * Mathf.Min(gap, -_verticalVelocity * dt);
        }

        private bool TryTriggerForwardVaultServer()
        {
            // A back window right in front: dive out of it (HouseEscapeRules).
            if (TryDiveWindowByJumpServer()) return true;
            if (Physics.Raycast(transform.position + Vector3.up * 0.6f, transform.forward, out RaycastHit hit, 2.0f))
            {
                var vault = hit.collider.GetComponentInParent<VaultObstacle>();
                if (vault != null && vault.CanInteract(this))
                {
                    vault.InteractServer(this);
                    return true;
                }
                // A knocked-over barricade in the way: jump hops it like the interact does.
                var barricade = hit.collider.GetComponentInParent<BarricadeProp>();
                if (barricade != null && MatchStateNetwork.Instance != null && MatchStateNetwork.Instance.CanCrossBarricade(this, barricade.index))
                {
                    var before = transform.position;
                    MatchStateNetwork.Instance.VaultBarricadeServer(this, barricade.index, barricade.transform);
                    return _vaultTimer > 0f || transform.position != before;
                }
            }
            return false;
        }

        public void PerformVaultServer(Vector3 destination, Transform obstacle = null, VaultKind kind = VaultKind.Tall)
        {
            if (!CanActServer || IsHidden.Value || IsOilSliding.Value || OilRushRemaining.Value > 0 || _vaultTimer > 0f || !GameplayPhysics.IsFinite(destination)) return;
            if (Hold.Value.kind != HoldKind.None || MechanicsMovementLocked) return;
            if (!GameplayPhysics.CanOccupy(destination, _cc.height, _cc.radius, transform)) return;
            for (int i = 1; i <= 8; i++)
            {
                float t = i / 8f;
                Vector3 point = Vector3.Lerp(transform.position, destination, t) + Vector3.up * (Mathf.Sin(t * Mathf.PI) * 0.8f);
                if (!GameplayPhysics.CanOccupy(point, _cc.height, _cc.radius, transform, obstacle)) return;
            }
            _vaultCarrySpeed = _serverPlanar.magnitude;
            ResetMovementEpochServer();
            _vaultStartPos = transform.position;
            _vaultTargetPos = destination;
            _vaultObstacle = obstacle;
            _vaultDuration = Mathf.Max(0.1f, GameConfig.Instance != null ? GameConfig.Instance.vaultDurationSeconds : 0.45f);
            _vaultTimer = _vaultDuration;
            _vaultArc = 0f; _vaultThroughWall = false;
            ShowVaultServer(kind, _vaultStartPos, destination);
            _cc.enabled = false;
        }

        /// <summary>
        /// What the crosshair is on: the first thing the camera's centre ray meets beyond this character (the camera sits
        /// behind and over the shoulder), or a point far along it.
        /// </summary>
        public Vector3 CrosshairAimPoint(float reach = 45f)
        {
            var cam = Camera.main;
            Vector3 eye = transform.position + Vector3.up * 1.35f;
            if (!cam) return eye + Quaternion.Euler(_localCameraPitch, _localCameraYaw, 0) * Vector3.forward * reach;
            var ray = new Ray(cam.transform.position, cam.transform.forward);
            // Ignore anything between the camera and the character's own shoulder line.
            float skip = Mathf.Max(0f, Vector3.Dot(eye - ray.origin, ray.direction)) + .4f;
            float best = reach + skip; Vector3 point = ray.GetPoint(reach + skip);
            foreach (var hit in Physics.RaycastAll(ray, reach + skip, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                if (hit.distance > skip && hit.distance < best && !hit.transform.IsChildOf(transform)) { best = hit.distance; point = hit.point; }
            return point;
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void RequestPrimaryAttackServerRpc()
        {
            RequestPrimaryAttackBufferedServer();
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void RequestThrowBabyOilServerRpc(float pitchDegrees = 10f)
        {
            PerformThrowBabyOilServer(pitchDegrees);
        }

        public void PerformThrowBabyOilServer(float pitchDegrees = 10f)
        {
            if (!GameplayPhysics.IsFinite(pitchDegrees) || !CanThrowBabyOilServer) return;
            ActiveHunterEquipment.Value = HunterEquipment.Throwable;
            IsCloaked.Value = false; CloakRemaining.Value = 0f;   // attacking out of invisibility empties the shades
            BeginCharacterActionServer(CharacterAction.Throw, CombatTimeline.ThrowDuration,
                CombatTimeline.ThrowContact, () => ReleaseBabyOilServer(pitchDegrees));
        }

        private bool CanThrowBabyOilServer => CanActServer && Role.Value == PlayerRole.Hunter && !IsHidden.Value && !IsCarryingGuest && BabyOilCount.Value > 0 &&
            !ActionBusy && _vaultTimer <= 0 && !SwitchActive.Value && !SwitchBursting;

        // Owner aim: the bottle is lobbed to land where the crosshair is (CombatAimRules.BottleLaunch), the arc the
        // OilBottleAimPreview draws.
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void RequestThrowBabyOilAtServerRpc(Vector3 aim) => PerformThrowBabyOilAtServer(aim);

        public void PerformThrowBabyOilAtServer(Vector3 aim)
        {
            if (!GameplayPhysics.IsFinite(aim) || !CanThrowBabyOilServer) return;
            ActiveHunterEquipment.Value = HunterEquipment.Throwable;
            IsCloaked.Value = false; CloakRemaining.Value = 0f;   // attacking out of invisibility empties the shades
            BeginCharacterActionServer(CharacterAction.Throw, CombatTimeline.ThrowDuration,
                CombatTimeline.ThrowContact, () => ReleaseBabyOilAtServer(aim));
        }

        /// <summary>Where the bottle should land for this aim: within throwing range and the arc the body can cover.</summary>
        public Vector3 BottleTarget(Vector3 aim)
        {
            Vector3 from = CombatAimRules.BottleLaunchPoint(transform.position, transform.forward);
            CombatAimRules.AimAngles(transform.eulerAngles.y, from, aim, out float yawOffset, out _);
            Vector3 flat = aim - from; float height = flat.y; flat.y = 0;
            float reach = Mathf.Min(flat.magnitude, CombatAimRules.BottleMaxThrow);
            Vector3 heading = Quaternion.Euler(0, transform.eulerAngles.y + yawOffset, 0) * Vector3.forward;
            return from + heading * reach + Vector3.up * height;
        }

        private void ReleaseBabyOilAtServer(Vector3 aim)
        {
            if (BabyOilCount.Value <= 0) return;
            BabyOilCount.Value = Mathf.Max(0, BabyOilCount.Value - 1);
            float throwSpeed = GameConfig.Instance != null ? GameConfig.Instance.babyOilThrowSpeed : 18f;
            Vector3 launchPos = CombatAimRules.BottleLaunchPoint(transform.position, transform.forward);
            CombatAimRules.BottleLaunch(launchPos, BottleTarget(aim), throwSpeed, CombatAimRules.BottleGravity, out var velocity);
            SpawnBabyOilProjectileClientRpc(launchPos, velocity, ++_nextOilShotId);
        }

        private void ReleaseBabyOilServer(float pitchDegrees)
        {
            if (BabyOilCount.Value <= 0) return;
            BabyOilCount.Value = Mathf.Max(0, BabyOilCount.Value - 1);
            float throwSpeed = GameConfig.Instance != null ? GameConfig.Instance.babyOilThrowSpeed : 18f;

            Vector3 launchPos = transform.position + Vector3.up * 1.45f + transform.forward * 0.7f;
            Quaternion aimRot = Quaternion.Euler(Mathf.Clamp(-pitchDegrees * 0.5f, -25f, 15f), transform.eulerAngles.y, 0f);
            Vector3 velocity = (aimRot * Vector3.forward + Vector3.up * 0.18f).normalized * throwSpeed;

            SpawnBabyOilProjectileClientRpc(launchPos, velocity, ++_nextOilShotId);
        }

        [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
        private void SpawnBabyOilProjectileClientRpc(Vector3 startPos, Vector3 velocity, uint shotId)
        {
            if (AudioManager.Instance != null)
            {
                AudioManager.Instance.Play3D(SoundCue.BabyOilThrow, startPos);
            }
            BabyOilProjectile.SpawnThrownBottle(startPos, velocity, NetworkObjectId, IsServer, this, shotId);
        }

        public void ReportOilImpactServer(uint shotId, Vector3 point)
        {
            if (!IsServer || !IsSpawned) return;
            // Before the slow lands: a second direct splash on an already-oiled guest knocks them over.
            OilFooting.SplashServer(point, GameConfig.Instance.babyOilSplashRadius);
            BabyOilProjectile.ApplySplashSlowServer(point, GameConfig.Instance.babyOilSplashRadius, GameConfig.Instance.babyOilSlowDuration);
            RenderOilImpactClientRpc(shotId, point);
        }

        [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
        private void RenderOilImpactClientRpc(uint shotId, Vector3 point)
        {
            BabyOilProjectile.RenderAuthoritativeImpact(NetworkObjectId, shotId, point, IsServer);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void RequestHealServerRpc()
        {
            PerformHealServer();
        }

        public void PerformHealServer()
        {
            if (!CanActServer || Role.Value != PlayerRole.Survivor || IsHidden.Value)
            {
                return;
            }

            int maxHp = GameConfig.Instance != null ? GameConfig.Instance.survivorMaxHealth : 100;
            int healAmt = GameConfig.Instance != null ? GameConfig.Instance.medkitHealAmount : 25;

            if (MedkitCount.Value <= 0 || Health.Value >= maxHp)
            {
                return;
            }

            MedkitCount.Value -= 1;
            int previousHealth = Health.Value;
            Health.Value = Mathf.Clamp(Health.Value + healAmt, 0, maxHp);
            PresentCombatFeedbackRpc(CombatFeedbackKind.Heal, transform.position, Health.Value - previousHealth);
            PresentInteractionServer(InteractionKind.Heal);
            PlaySoundClientRpc(SoundCue.HealUse, transform.position);

            if (MatchStateNetwork.Instance != null)
            {
                MatchStateNetwork.Instance.SyncPlayerStatsServer(this);
            }
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void RequestSeeAbilityServerRpc()
        {
            if (!CanActServer || IsHidden.Value || IsSeeActive.Value || _seeCooldownTimer > 0f) return;

            float dur = GameConfig.Instance != null ? GameConfig.Instance.seeAbilityDurationSeconds : 15f;
            float cd = GameConfig.Instance != null ? GameConfig.Instance.seeAbilityCooldownSeconds : 25f;

            IsSeeActive.Value = true;
            SeeRemaining.Value = dur;
            _seeCooldownTimer = cd;
            PlaySoundClientRpc(SoundCue.AbilityActivate, transform.position);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void RequestCloakAbilityServerRpc() => ToggleCloakServer();   // the Blackout Shades (NetworkPlayerCharacter.Powers)

        // Only the host may publish a confirmed outcome, and only this avatar's human
        // owner receives it. Bots share host ownership but must never drive the host HUD.
        [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
        public void PresentCombatFeedbackRpc(CombatFeedbackKind kind, Vector3 worldPosition, int amount)
        {
            if (!IsOwner || IsBot.Value || IsRecoveryProxy.Value) return;
            AddCameraShake(CombatFeedbackRules.ShakeTrauma(kind, amount));
            AddCombatCameraFeel(kind, worldPosition, amount);
            CombatFeedbackReceived?.Invoke(new CombatFeedback(kind, worldPosition, amount));
        }

        public void ApplyDamageServer(int damage, ulong attackerId)
        {
            if (!IsServer || !IsAlive.Value || Role.Value != PlayerRole.Survivor || IsTraitor.Value) return;

            DismountScooterIfRidingServer("KNOCKED OFF SCOOTER");
            HitReactionAt.Value = PresentationTime;
            Health.Value = Mathf.Max(0, Health.Value - damage);
            if (Health.Value <= 0) { EliminateServer(attackerId); return; }
            SayServer(VoiceLine.Hurt);
            if (MatchStateNetwork.Instance != null)
            {
                // A hit spoils a photo being lined up (the photos already on the phone survive until he downs them).
                MatchStateNetwork.Instance.CancelPhotoServer(this);
                // Adrenaline: shrug off the shout and break away for a moment.
                ShookRemaining.Value = 0f;
                if (SugarRushRemaining.Value < UniqueItemRules.HitRushSeconds) SugarRushRemaining.Value = UniqueItemRules.HitRushSeconds;
                MatchStateNetwork.Instance.SyncPlayerStatsServer(this);
            }
        }

        /// <summary>Server: out of the game (the last hit outside the 360 Deal, or a signed contract).</summary>
        private void EliminateServer(ulong attackerId)
        {
            DismountScooterIfRidingServer();
            Health.Value = 0;
            BeginCharacterActionServer(CharacterAction.Eliminate, 1.4f, 0, null);
            IsAlive.Value = false;
            EndOilSlideServer();
            CreditOilEliminationServer(attackerId);
            IsCrouching.Value = false;
            IsOilSlowed.Value = false;

            if (_currentHidingSpot != null)
            {
                _currentHidingSpot.ForceReleaseServer();
                _currentHidingSpot = null;
            }

            PlaySoundClientRpc(SoundCue.PlayerEliminated, transform.position);
            SayEliminatedServer(attackerId);

            if (MatchStateNetwork.Instance != null)
            {
                MatchStateNetwork.Instance.OnSurvivorEliminatedServer(this, attackerId);
            }
        }

        public void ApplyStunServer(float duration)
        {
            if (!IsServer || !IsAlive.Value) return;
            DismountScooterIfRidingServer();
            CancelCombatServer();
            EndOilSlideServer();
            EndOilRushServer();
            CancelSwitchServer();
            IsStunned.Value = true;
            StunRemaining.Value = Mathf.Max(StunRemaining.Value, duration);
            IsSprinting.Value = false;
            SayServer(VoiceLine.Stunned);
        }

        public void ApplyOilSlowServer(float duration)
        {
            if (!IsServer || !IsAlive.Value || Role.Value != PlayerRole.Survivor || IsDealt) return;
            ApplyOilSlowCoreServer(duration);
        }

        private void ApplyOilSlowCoreServer(float duration)
        {
            IsOilSlowed.Value = true;
            OilSlowRemaining.Value = Mathf.Max(OilSlowRemaining.Value, duration);
        }

        public bool TryCollectItemServer(PickupItemType itemType, bool equip = true)
        {
            if (IsDealt) return false;
            // A bat is no use to Diddy's traitor (their attack is dirty work), and with so few about they'd only be denying the guests.
            if (IsTraitor.Value && itemType == PickupItemType.BaseballBat) return false;
            bool collected = CollectItemCore(itemType, equip);
            if (collected) PresentInteractionServer(InteractionKind.Pickup);
            return collected;
        }

        private bool CollectItemCore(PickupItemType itemType, bool equip)
        {
            if (!CanActServer || IsHidden.Value) return false;
            var cfg = GameConfig.Instance;

            switch (itemType)
            {
                case PickupItemType.BabyOil:
                    int maxOil = cfg != null ? cfg.maxBabyOilCarry : 3;
                    if (Role.Value == PlayerRole.Hunter && (BabyOilCount.Value < maxOil || OilGunPressure.Value < OilGunCapacity))
                    {
                        BabyOilCount.Value = Mathf.Min(maxOil, BabyOilCount.Value + 1);
                        OilGunPressure.Value = Mathf.Min(OilGunCapacity, OilGunPressure.Value + 3);
                        if (MatchStateNetwork.Instance != null) MatchStateNetwork.Instance.SyncPlayerStatsServer(this);
                        return true;
                    }
                    break;

                case PickupItemType.BaseballBat:
                    int maxBat = cfg != null ? cfg.baseballBatMaxDurability : 2;
                    if (Role.Value == PlayerRole.Survivor && BatDurability.Value <= 0)
                    {
                        SpatulaDurability.Value = 0; // one melee slot: the bat replaces a held spatula
                        BatDurability.Value = maxBat;
                        if (MatchStateNetwork.Instance != null) MatchStateNetwork.Instance.SyncPlayerStatsServer(this);
                        return true;
                    }
                    break;

                case PickupItemType.Medkit:
                    if (Role.Value == PlayerRole.Survivor && MedkitCount.Value < 3)
                    {
                        MedkitCount.Value += 1;
                        if (MatchStateNetwork.Instance != null) MatchStateNetwork.Instance.SyncPlayerStatsServer(this);
                        return true;
                    }
                    break;

                default:
                    return CollectUniqueItemServer(itemType, equip);
            }
            return false;
        }

        public void EnterHidingSpotServer(HidingSpotInteractable spot, Vector3 hidePos, Quaternion hideRot)
        {
            if (!IsServer) return;
            DismountScooterIfRidingServer();
            _currentHidingSpot = spot;
            IsHidden.Value = true;
            TeleportServer(hidePos, hideRot.eulerAngles.y);
            if (MatchStateNetwork.Instance != null)
            {
                MatchStateNetwork.Instance.SyncPlayerStatsServer(this);
            }
        }

        public void ExitHidingSpotServer(Vector3 exitPos, Quaternion exitRot)
        {
            if (!IsServer) return;
            _currentHidingSpot = null;
            IsHidden.Value = false;
            TeleportServer(exitPos, exitRot.eulerAngles.y);
            if (MatchStateNetwork.Instance != null)
            {
                MatchStateNetwork.Instance.SyncPlayerStatsServer(this);
            }
        }

        public void ResetForMatchServer(PlayerRole assignedRole, Vector3 spawnPos, float spawnYaw)
        {
            if (!IsServer) return;
            DismountScooterIfRidingServer();

            if (_currentHidingSpot != null)
            {
                _currentHidingSpot.ForceReleaseServer();
                _currentHidingSpot = null;
            }

            var cfg = GameConfig.Instance;
            Role.Value = assignedRole;
            _meleeCooldownTimer = _seeCooldownTimer = _cloakCooldownTimer = _vaultTimer = 0f;
            _serverMoveInput = Vector2.zero;
            _serverSprintInput = _serverJumpRequested = false;
            _verticalVelocity = 0f;
            _lastMovementInputTime = Time.unscaledTime;
            IsFlashlightOn.Value = false;
            Health.Value = cfg != null ? cfg.survivorMaxHealth : 100;
            IsAlive.Value = assignedRole != PlayerRole.Spectator;
            IsHidden.Value = false;
            IsCrouching.Value = false;
            IsSprinting.Value = false;
            IsStunned.Value = false;
            StunRemaining.Value = 0f;
            IsOilSlowed.Value = false;
            OilSlowRemaining.Value = 0f;
            IsCloaked.Value = false;
            CloakRemaining.Value = 0f;
            IsSeeActive.Value = false;
            SeeRemaining.Value = 0f;

            if (assignedRole == PlayerRole.Hunter)
            {
                BabyOilCount.Value = cfg != null ? cfg.initialHunterBabyOil : 1;
                MedkitCount.Value = 0;
                BatDurability.Value = 0;
            }
            else if (assignedRole == PlayerRole.Survivor)
            {
                BabyOilCount.Value = 0;
                MedkitCount.Value = cfg != null ? cfg.initialMedkits : 1;
                BatDurability.Value = 0;
            }
            else
            {
                BabyOilCount.Value = 0;
                MedkitCount.Value = 0;
                BatDurability.Value = 0;
            }

            CancelCombatServer();
            ActiveHunterEquipment.Value = HunterEquipment.Axe;
            ResetOilArsenalServer();
            ResetYNArsenalServer();
            ResetReceiptStateServer();
            ResetUniqueItemsServer();
            ResetMechanicsServer();
            ResetDealServer();
            ResetStealthServer();
            ResetPowersServer();
            ResetUnstuckServer();
            TeleportServer(spawnPos, spawnYaw);
        }

        public void TeleportServer(Vector3 position, float yaw)
        {
            if (!IsServer) return;
            CancelCombatServer();
            CancelOilMotionForTeleport();
            CancelSwitchServer();
            // A vault in progress would otherwise carry on toward its old landing spot from the new position.
            _vaultTimer = 0f; _vaultThroughWall = false; _vaultArc = 0f;
            ResetMovementEpochServer();
            _teleportEpoch = MovementEpoch.Value; _teleportEpochSet = true;
            if (_cc != null) _cc.enabled = false;
            transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            if (_cc != null) _cc.enabled = IsAlive.Value && !IsHidden.Value && Role.Value != PlayerRole.Spectator;

            SyncedPosition.Value = position;
            SyncedYaw.Value = yaw;
            _serverLookYaw = yaw;
            if (IsOwner && LocalPlayer == this)
            {
                _localCameraYaw = yaw;
                _capturedYaw = yaw;
                _orbitInitialized = false;
            }
            SendMovementSnapshot(true);
        }

        [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
        private void PlaySoundClientRpc(SoundCue cue, Vector3 worldPos)
        {
            if (AudioManager.Instance != null)
            {
                AudioManager.Instance.Play3D(cue, worldPos);
            }
        }

        private void UpdateLocalThirdPersonCamera()
        {
            Camera cam = Camera.main;
            if (cam == null)
            {
                _cameraBodyVisibility?.Restore();
                return;
            }
            StepHangoutAim(Mathf.Min(Time.unscaledDeltaTime, .05f));
            if (MatchCutsceneDirector.OwnsCamera) return;   // the pre-match scene has it
            bool spectating = !IsAlive.Value || Role.Value == PlayerRole.Spectator;
            cam.fieldOfView = spectating ? RuntimePlayerSettings.Data.fieldOfView :
                (RuntimePlayerSettings.Data.fieldOfView + SpeedFovKick() + FovPunch(Mathf.Min(Time.unscaledDeltaTime, .05f))) *
                HangoutAimRules.FovScale(AimZoomGun, _adsBlend);
            if (PlayerMenuUI.IsOpen || PhotoMode.Active) return;   // photo mode flies the camera itself

            Transform targetTransform = RideCameraTarget() ?? VehicleCameraTarget() ?? transform;
            if (!IsAlive.Value || Role.Value == PlayerRole.Spectator)
            {
                // Spectator mode: follow living players (cycle with Tab), starting on the hunter who got you.
                if (!_spectateSeeded) { _spectateSeeded = true; WatchTheHunter(); }
                var spectated = SpectatorTarget();
                if (spectated != null) targetTransform = spectated.transform;
            }
            else _spectateSeeded = false;

            PositionOrbitCamera(cam, targetTransform);
        }

        private readonly List<NetworkPlayerCharacter> _spectateCandidates = new List<NetworkPlayerCharacter>(8);
        private ulong _spectatedId;
        private bool _spectateAdvance, _spectateSeeded;

        // Death cam: the first view after being eliminated is the hunter, so you see who got you and where they go next.
        private void WatchTheHunter()
        {
            foreach (var player in FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None))
                if (player != this && Spectatable(player) && player.Role.Value == PlayerRole.Hunter)
                { _spectatedId = player.NetworkObjectId; _spectateAdvance = false; _nextSpectateScan = 0f; return; }
        }
        private float _nextSpectateScan;

        private static bool Spectatable(NetworkPlayerCharacter player) =>
            player != null && player.IsSpawned && player.IsAlive.Value && !player.IsRecoveryProxy.Value && player.Role.Value != PlayerRole.Spectator;

        // Who the spectator camera follows right now, for the HUD: no scan, and it never consumes a cycle request.
        public NetworkPlayerCharacter SpectatedPlayer
        {
            get
            {
                for (int i = 0; i < _spectateCandidates.Count; i++)
                    if (_spectateCandidates[i] != null && _spectateCandidates[i].NetworkObjectId == _spectatedId && Spectatable(_spectateCandidates[i]))
                        return _spectateCandidates[i];
                return null;
            }
        }

        // Follows one player by network id, so another player's death or a respawn never swaps the view.
        // Cycling (and losing the current target) moves to the next living player in id order.
        public NetworkPlayerCharacter SpectatorTarget()
        {
            NetworkPlayerCharacter current = null;
            for (int i = 0; i < _spectateCandidates.Count; i++)
                if (_spectateCandidates[i] != null && _spectateCandidates[i].NetworkObjectId == _spectatedId) current = _spectateCandidates[i];
            if (!Spectatable(current) || _spectateAdvance || Time.unscaledTime >= _nextSpectateScan)
            {
                _nextSpectateScan = Time.unscaledTime + .5f;
                _spectateCandidates.Clear();
                foreach (var player in FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None))
                    if (Spectatable(player)) _spectateCandidates.Add(player);
                _spectateCandidates.Sort((a, b) => a.NetworkObjectId.CompareTo(b.NetworkObjectId));
                current = null;
                for (int i = 0; i < _spectateCandidates.Count; i++)
                    if (_spectateCandidates[i].NetworkObjectId == _spectatedId) current = _spectateCandidates[i];
            }
            if (_spectateCandidates.Count == 0) { _spectateAdvance = false; return null; }
            if (Spectatable(current) && !_spectateAdvance) return current;
            _spectateAdvance = false;
            var next = _spectateCandidates[0];
            for (int i = 0; i < _spectateCandidates.Count; i++)
                if (_spectateCandidates[i].NetworkObjectId > _spectatedId) { next = _spectateCandidates[i]; break; }
            _spectatedId = next.NetworkObjectId;
            return next;
        }

        private void EnsureVisualHierarchy()
        {
            if (hunterVisualRoot == null)
            {
                Transform found = transform.Find("HunterVisual");
                if (found != null) hunterVisualRoot = found.gameObject;
            }

            if (survivorVisualRoot == null)
            {
                Transform found = transform.Find("SurvivorVisual");
                if (found != null) survivorVisualRoot = found.gameObject;
            }

            if (_flashlightSpot == null)
            {
                Transform fl = transform.Find("PlayerFlashlight");
                if (fl != null)
                {
                    _flashlightSpot = fl.GetComponent<Light>();
                }
                else
                {
                    GameObject flGo = new GameObject("PlayerFlashlight");
                    flGo.transform.SetParent(transform, false);
                    flGo.transform.localPosition = new Vector3(0f, 1.35f, 0.35f);
                    _flashlightSpot = flGo.AddComponent<Light>();
                    _flashlightSpot.enabled = false;
                }
                if (_flashlightSpot != null) ConfigureFlashlight(_flashlightSpot);
            }

            if (hunterVisualRoot == null || survivorVisualRoot == null)
            {
                BuildRuntimeHumanoidVisuals();
            }
        }

        private void BuildRuntimeHumanoidVisuals()
        {
            Shader litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");

            if (hunterVisualRoot == null)
            {
                hunterVisualRoot = new GameObject("HunterVisual");
                hunterVisualRoot.transform.SetParent(transform, false);

                Material suitMat = new Material(litShader) { color = new Color(0.11f, 0.11f, 0.15f, 1f) };
                Material skinMat = new Material(litShader) { color = new Color(0.45f, 0.30f, 0.21f, 1f) };
                Material goldMat = new Material(litShader) { color = new Color(0.92f, 0.76f, 0.22f, 1f) };

                CreateLimb(hunterVisualRoot.transform, "Torso", PrimitiveType.Capsule, new Vector3(0f, 1.05f, 0f), new Vector3(0.55f, 0.52f, 0.35f), suitMat);
                CreateLimb(hunterVisualRoot.transform, "Head", PrimitiveType.Sphere, new Vector3(0f, 1.72f, 0f), new Vector3(0.34f, 0.36f, 0.34f), skinMat);
                CreateLimb(hunterVisualRoot.transform, "Sunglasses", PrimitiveType.Cube, new Vector3(0f, 1.74f, 0.15f), new Vector3(0.28f, 0.08f, 0.08f), suitMat);
                CreateLimb(hunterVisualRoot.transform, "GoldChain", PrimitiveType.Cylinder, new Vector3(0f, 1.38f, 0.04f), new Vector3(0.36f, 0.03f, 0.28f), goldMat);
                equippedOilVisual = CreateLimb(hunterVisualRoot.transform, "EquippedWeaponAndOil", PrimitiveType.Cylinder, new Vector3(0.36f, 1.05f, 0.32f), new Vector3(0.12f, 0.28f, 0.12f), goldMat);
            }

            if (survivorVisualRoot == null)
            {
                survivorVisualRoot = new GameObject("SurvivorVisual");
                survivorVisualRoot.transform.SetParent(transform, false);

                Material jacketMat = new Material(litShader) { color = new Color(0.18f, 0.56f, 0.78f, 1f) };
                Material skinMat = new Material(litShader) { color = new Color(0.76f, 0.58f, 0.45f, 1f) };
                Material batMat = new Material(litShader) { color = new Color(0.75f, 0.55f, 0.28f, 1f) };

                CreateLimb(survivorVisualRoot.transform, "Torso", PrimitiveType.Capsule, new Vector3(0f, 0.98f, 0f), new Vector3(0.48f, 0.48f, 0.32f), jacketMat);
                CreateLimb(survivorVisualRoot.transform, "Head", PrimitiveType.Sphere, new Vector3(0f, 1.62f, 0f), new Vector3(0.32f, 0.34f, 0.32f), skinMat);
                equippedBatVisual = CreateLimb(survivorVisualRoot.transform, "EquippedBaseballBat", PrimitiveType.Cylinder, new Vector3(0.34f, 1.15f, 0.28f), new Vector3(0.08f, 0.42f, 0.08f), batMat);
            }

            if (revealBeaconVisual == null)
            {
                Material beaconMat = new Material(litShader) { color = new Color(1f, 0.15f, 0.15f, 1f) };
                revealBeaconVisual = CreateLimb(transform, "RevealBeacon", PrimitiveType.Sphere, new Vector3(0f, 2.25f, 0f), new Vector3(0.28f, 0.28f, 0.28f), beaconMat);
                revealBeaconVisual.SetActive(false);
            }
        }

        private static GameObject CreateLimb(Transform parent, string name, PrimitiveType type, Vector3 localPos, Vector3 localScale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            Collider col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);
            Renderer r = go.GetComponent<Renderer>();
            if (r != null && mat != null) r.sharedMaterial = mat;
            return go;
        }

        private void RefreshVisualState()
        {
            EnsureVisualHierarchy();

            bool visibleBody = (IsAlive.Value || EliminationVisible) && !IsHidden.Value && Role.Value != PlayerRole.Spectator;
            if (Role.Value == PlayerRole.Hunter && IsCloaked.Value && LocalPlayer != this)
            {
                // Hunter is invisible to other players while Cloaked (Bp_ClownKiller)
                visibleBody = false;
            }

            if (hunterVisualRoot != null)
            {
                hunterVisualRoot.SetActive(visibleBody && Role.Value == PlayerRole.Hunter);
                ApplyHunterCharacter();
            }

            if (survivorVisualRoot != null)
            {
                survivorVisualRoot.SetActive(visibleBody && Role.Value == PlayerRole.Survivor);
            }

            if (equippedBatVisual != null)
            {
                equippedBatVisual.SetActive(IsAlive.Value && !IsHidden.Value && Role.Value == PlayerRole.Survivor &&
                    BatDurability.Value > 0 && EquippedSurvivorWeapon.Value == SurvivorWeapon.Bat);
            }

            if (_flashlightSpot != null)
            {
                _flashlightSpot.enabled = visibleBody && IsFlashlightOn.Value;
            }

            if (_cc != null && IsServer)
            {
                _cc.enabled = IsAlive.Value && !IsHidden.Value && Role.Value != PlayerRole.Spectator && _vaultTimer <= 0f;
            }
        }

        private void RefreshRevealBeaconVisibility()
        {
            if (revealBeaconVisual == null) return;

            bool showBeacon = false;
            if (LocalPlayer != null &&
                LocalPlayer != this &&
                LocalPlayer.IsSeeActive.Value &&
                IsAlive.Value &&
                Role.Value != PlayerRole.Spectator &&
                Role.Value != LocalPlayer.Role.Value)
            {
                showBeacon = true;
            }

            if (revealBeaconVisual.activeSelf != showBeacon)
            {
                revealBeaconVisual.SetActive(showBeacon);
            }
        }
    }
}
