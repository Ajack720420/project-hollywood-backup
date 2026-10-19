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

        public bool CanActServer => IsServer && IsSpawned && IsAlive.Value && !IsRecoveryProxy.Value && !IsStunned.Value &&
            Role.Value != PlayerRole.Spectator && MatchStateNetwork.Instance != null &&
            MatchStateNetwork.Instance.IsSpawned && MatchStateNetwork.Instance.Phase.Value == MatchPhase.Playing;

        private HidingSpotInteractable _currentHidingSpot;

        // Local camera & interaction state
        private float _localCameraYaw;
        private float _localCameraPitch = 16f;
        private bool _cursorLocked;
        private int _spectatorTargetIndex;
        public string CurrentInteractionPrompt { get; private set; } = string.Empty;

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
                    ProjectHollywood.UI.CombatFeedbackHud.Attach(this);

                string desiredName = SessionController.Instance != null ? SessionController.Instance.localPlayerName : $"Player_{OwnerClientId}";
                PlayerRole desiredPref = SessionController.Instance != null ? SessionController.Instance.preferredRole : PlayerRole.None;
                RegisterPlayerIdentityServerRpc(desiredName, desiredPref);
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

            Role.OnValueChanged += (_, _) => RefreshVisualState();
            IsAlive.OnValueChanged += (_, _) => RefreshVisualState();
            IsHidden.OnValueChanged += (_, _) => RefreshVisualState();
            IsCloaked.OnValueChanged += (_, _) => RefreshVisualState();
            BatDurability.OnValueChanged += (_, _) => RefreshVisualState();
            BabyOilCount.OnValueChanged += (_, _) => RefreshVisualState();
            IsFlashlightOn.OnValueChanged += (_, _) => RefreshVisualState();
            IsCrouching.OnValueChanged += (_, crouching) =>
            {
                if (_cc != null)
                {
                    _cc.height = crouching ? 1.15f : 1.8f;
                    _cc.center = new Vector3(0f, crouching ? 0.58f : 0.9f, 0f);
                }
            };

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
            }
            InitializeOilPresentation();
            StealthAudioDirector.Register(this);
            InitializeYNArsenalPresentation();
            InitializeUniqueItemPresentation();
            EquippedSurvivorWeapon.OnValueChanged += (_, _) => RefreshVisualState();
        }

        public override void OnNetworkDespawn()
        {
            ResetOrbitPresentation();
            StealthAudioDirector.Unregister(this);
            if (IsServer && _currentHidingSpot != null)
            {
                _currentHidingSpot.ForceReleaseServer();
                _currentHidingSpot = null;
            }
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
            }
            else if (IsOwner && !IsBot.Value && !IsRecoveryProxy.Value)
            {
                UpdateOwnerPrediction();
            }
            else
            {
                // Smoothly interpolate non-server authority transforms from server SyncedPosition/Yaw
                if (_cc != null) _cc.enabled = false;
                transform.position = Vector3.Lerp(transform.position, SyncedPosition.Value, Time.deltaTime * 16f);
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
                return;
            }

            var selected = UnityEngine.EventSystems.EventSystem.current?.currentSelectedGameObject;
            if (selected != null && selected.TryGetComponent<UnityEngine.UI.InputField>(out var field) && field.isFocused)
            { StopLocalInputForMenu(); return; }

            bool lookActive = _cursorLocked || (mouse != null && mouse.rightButton.isPressed);
            if (GameControls.UsingController) Cursor.visible = false;
            var input = GameControls.Read(RuntimePlayerSettings.Data, Time.deltaTime, lookActive);
            _localCameraYaw = Mathf.Repeat(_localCameraYaw + input.look.x, 360f);
            _localCameraPitch = Mathf.Clamp(_localCameraPitch - input.look.y, -25f, 60f);
            if (!IsAlive.Value || Role.Value == PlayerRole.Spectator)
            {
                StopLocalInputForMenu();
                if (input.spectate) _spectatorTargetIndex++;
                return;
            }

            if (!(IsServer && Role.Value == PlayerRole.Hunter && HunterBotController.BotMatchRequested))
                QueueLocalMovement(input.move, _localCameraYaw, input.sprint, input.jump);
            GatherYNArsenalInput();
            if (input.crouch) ToggleCrouchServerRpc();
            if (input.interact) RequestInteractServerRpc();

            // Primary Attack: Left Mouse Button (when not clicking UI) or V key
            bool pointerOverUi = UnityEngine.EventSystems.EventSystem.current != null &&
                                 UnityEngine.EventSystems.EventSystem.current.IsPointerOverGameObject();
            bool attackPressed = input.attack ||
                                 (mouse != null && mouse.leftButton.wasPressedThisFrame && !pointerOverUi);
            if (mouse != null && mouse.leftButton.wasPressedThisFrame && !pointerOverUi && !_cursorLocked)
            {
                SetCursorLocked(true);
                attackPressed = false;
            }
            if (attackPressed)
            {
                if (Role.Value == PlayerRole.Hunter && ActiveHunterEquipment.Value == HunterEquipment.OilGun)
                    RequestOilGunRpc(_localCameraPitch);
                else if (Role.Value == PlayerRole.Hunter && ActiveHunterEquipment.Value == HunterEquipment.Throwable)
                    RequestThrowBabyOilServerRpc(_localCameraPitch);
                else if (Role.Value == PlayerRole.Survivor && EquippedSurvivorWeapon.Value != SurvivorWeapon.Bat)
                    RequestSurvivorRayRpc(EquippedSurvivorWeapon.Value == SurvivorWeapon.TimeGun, _localCameraPitch);
                else RequestPrimaryAttackServerRpc();
            }

            // Oil gun and match-unlocked moves; B retains the original oil bottle.
            if (input.oilGun)
            {
                if (Role.Value == PlayerRole.Hunter) RequestOilGunRpc(_localCameraPitch);
                else RequestSurvivorRayRpc(false, _localCameraPitch);
            }
            if (input.spray) RequestOilSprayRpc(_localCameraPitch);
            if (input.rush) RequestOilRushRpc();
            if (input.oilBottle && Role.Value == PlayerRole.Hunter) RequestThrowBabyOilServerRpc(_localCameraPitch);
            if (input.heal) RequestHealServerRpc();
            if (input.reveal) RequestSeeAbilityServerRpc();
            if (input.cloak) RequestCloakAbilityServerRpc();
            if (input.shout && Role.Value == PlayerRole.Hunter) RequestShoutRpc();
            if (input.gadget && Role.Value == PlayerRole.Survivor) RequestUseGadgetRpc(_localCameraPitch);
            if (input.flashlight) ToggleFlashlightServerRpc();
        }

        public void StopLocalInputForMenu()
        {
            QueueLocalMovement(Vector2.zero, _localCameraYaw, false, false);
            _queuedJump = false;
            if (!IsServer) return;
            _serverMoveInput = Vector2.zero;
            _serverSprintInput = false;
            _serverJumpRequested = false;
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void ToggleFlashlightServerRpc()
        {
            if (!CanActServer || IsHidden.Value) return;
            IsFlashlightOn.Value = !IsFlashlightOn.Value;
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
            _batchedInput = false; _movementQueue.Clear();
            _serverMoveInput = Vector2.ClampMagnitude(move, 1f);
            _serverLookYaw = Mathf.Repeat(yaw, 360f);
            _serverSprintInput = sprint;
            _lastMovementInputTime = Time.unscaledTime;
            if (jump) _serverJumpRequested = true;
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        private void ToggleCrouchServerRpc()
        {
            if (!CanActServer || IsHidden.Value || Role.Value != PlayerRole.Survivor) return;
            if (IsCrouching.Value && !GameplayPhysics.CanOccupy(transform.position, 1.8f, _cc.radius, transform)) return;
            IsCrouching.Value = !IsCrouching.Value;
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void RequestInteractServerRpc()
        {
            PerformInteractServer();
        }

        public void PerformInteractServer()
        {
            if (!CanActServer) return;

            // If currently inside a hiding spot, pressing F exits that hiding spot
            if (IsHidden.Value && _currentHidingSpot != null)
            {
                _currentHidingSpot.ExitOccupantServer(this);
                return;
            }

            IInteractable best = FindBestInteractable(out _);
            if (best != null)
            {
                best.InteractServer(this);
            }
        }

        private IInteractable FindBestInteractable(out float bestDist)
        {
            bestDist = GameConfig.Instance != null ? GameConfig.Instance.interactDistance : 2.6f;
            IInteractable best = null;

            Collider[] hits = Physics.OverlapSphere(transform.position + Vector3.up * 0.9f, bestDist);
            for (int i = 0; i < hits.Length; i++)
            {
                var interactables = hits[i].GetComponentsInParent<MonoBehaviour>();
                for (int j = 0; j < interactables.Length; j++)
                {
                    if (interactables[j] is IInteractable candidate && candidate.CanInteract(this))
                    {
                        float d = Vector3.Distance(transform.position, interactables[j].transform.position);
                        Vector3 eye = transform.position + Vector3.up * 0.9f;
                        Vector3 target = hits[i].ClosestPoint(eye);
                        if (d <= bestDist && GameplayPhysics.HasLineOfSight(eye, target, transform, interactables[j].transform))
                        {
                            bestDist = d;
                            best = candidate;
                        }
                    }
                }
            }
            return best;
        }

        private void UpdateLocalInteractionPrompt()
        {
            if (!IsAlive.Value || Role.Value == PlayerRole.Spectator)
            {
                CurrentInteractionPrompt = $"SPECTATING — Press [{GameControls.SpectateLabel}] to cycle living players";
                return;
            }

            if (IsHidden.Value)
            {
                CurrentInteractionPrompt = $"[{GameControls.InteractLabel}] Exit Hiding Spot";
                return;
            }

            IInteractable best = FindBestInteractable(out _);
            CurrentInteractionPrompt = best != null ? best.GetPromptText(this).Replace("[F]", $"[{GameControls.InteractLabel}]") : string.Empty;
        }

        private void TickServerTimers(float dt)
        {
            TickCharacterActionServer();
            TickYNArsenalServer(dt);
            TickOilArsenalServer(dt);
            TickReceiptServer(dt);
            TickUniqueItemsServer(dt);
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
            if (!IsBot.Value && Time.unscaledTime - _lastMovementInputTime > 0.35f)
            {
                _serverMoveInput = Vector2.zero;
                _serverSprintInput = false;
                _serverJumpRequested = false;
            }
            if (!IsAlive.Value || Role.Value == PlayerRole.Spectator || IsHidden.Value)
            {
                SyncedPosition.Value = transform.position;
                SyncedYaw.Value = transform.eulerAngles.y;
                return;
            }

            if (TickOilMovementServer(dt)) return;

            if (_vaultTimer > 0f)
            {
                _vaultTimer -= dt;
                float t = Mathf.Clamp01(1f - _vaultTimer / _vaultDuration);
                Vector3 next = Vector3.Lerp(_vaultStartPos, _vaultTargetPos, t) + Vector3.up * (Mathf.Sin(t * Mathf.PI) * 0.8f);
                if (!GameplayPhysics.CanOccupy(next, _cc.height, _cc.radius, transform, _vaultObstacle))
                {
                    _vaultTimer = 0;
                }
                else transform.position = next;
                if (_vaultTimer <= 0f) RefreshVisualState();
                SyncedPosition.Value = transform.position;
                return;
            }

            transform.rotation = Quaternion.Euler(0f, _serverLookYaw, 0f);
            SyncedYaw.Value = _serverLookYaw;

            if (IsStunned.Value)
            {
                IsSprinting.Value = false;
                SyncedPosition.Value = transform.position;
                return;
            }

            SimulateOnFoot(_serverMoveInput, _serverLookYaw, _serverSprintInput,
                _serverJumpRequested, ref _verticalVelocity, dt, true);
            _serverJumpRequested = false;

            SyncedPosition.Value = transform.position;
        }

        private bool TryTriggerForwardVaultServer()
        {
            if (Physics.Raycast(transform.position + Vector3.up * 0.6f, transform.forward, out RaycastHit hit, 2.0f))
            {
                var vault = hit.collider.GetComponentInParent<VaultObstacle>();
                if (vault != null && vault.CanInteract(this))
                {
                    vault.InteractServer(this);
                    return true;
                }
            }
            return false;
        }

        public void PerformVaultServer(Vector3 destination, Transform obstacle = null)
        {
            if (!CanActServer || IsHidden.Value || IsOilSliding.Value || OilRushRemaining.Value > 0 || _vaultTimer > 0f || !GameplayPhysics.IsFinite(destination)) return;
            if (!GameplayPhysics.CanOccupy(destination, _cc.height, _cc.radius, transform)) return;
            for (int i = 1; i <= 8; i++)
            {
                float t = i / 8f;
                Vector3 point = Vector3.Lerp(transform.position, destination, t) + Vector3.up * (Mathf.Sin(t * Mathf.PI) * 0.8f);
                if (!GameplayPhysics.CanOccupy(point, _cc.height, _cc.radius, transform, obstacle)) return;
            }
            ResetMovementEpochServer();
            _vaultStartPos = transform.position;
            _vaultTargetPos = destination;
            _vaultObstacle = obstacle;
            _vaultDuration = Mathf.Max(0.1f, GameConfig.Instance != null ? GameConfig.Instance.vaultDurationSeconds : 0.45f);
            _vaultTimer = _vaultDuration;
            _cc.enabled = false;
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void RequestPrimaryAttackServerRpc()
        {
            PerformPrimaryAttackServer();
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        public void RequestThrowBabyOilServerRpc(float pitchDegrees = 10f)
        {
            PerformThrowBabyOilServer(pitchDegrees);
        }

        public void PerformThrowBabyOilServer(float pitchDegrees = 10f)
        {
            if (!CanActServer || Role.Value != PlayerRole.Hunter || IsHidden.Value || BabyOilCount.Value <= 0 || !GameplayPhysics.IsFinite(pitchDegrees))
            {
                return;
            }

            if (ActionBusy || _vaultTimer > 0 || SwitchActive.Value || SwitchBursting) return;
            ActiveHunterEquipment.Value = HunterEquipment.Throwable;
            BeginCharacterActionServer(CharacterAction.Throw, CombatTimeline.ThrowDuration,
                CombatTimeline.ThrowContact, () => ReleaseBabyOilServer(pitchDegrees));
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
        public void RequestCloakAbilityServerRpc()
        {
            if (!CanActServer || SwitchActive.Value || SwitchBursting || IsHidden.Value || Role.Value != PlayerRole.Hunter || IsCloaked.Value || _cloakCooldownTimer > 0f) return;

            float dur = GameConfig.Instance != null ? GameConfig.Instance.hunterCloakDurationSeconds : 15f;
            float cd = GameConfig.Instance != null ? GameConfig.Instance.hunterCloakCooldownSeconds : 25f;

            IsCloaked.Value = true;
            CloakRemaining.Value = dur;
            _cloakCooldownTimer = cd;
            PlaySoundClientRpc(SoundCue.AbilityActivate, transform.position);
        }

        // Only the host may publish a confirmed outcome, and only this avatar's human
        // owner receives it. Bots share host ownership but must never drive the host HUD.
        [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
        public void PresentCombatFeedbackRpc(CombatFeedbackKind kind, Vector3 worldPosition, int amount)
        {
            if (!IsOwner || IsBot.Value || IsRecoveryProxy.Value) return;
            AddCameraShake(CombatFeedbackRules.ShakeTrauma(kind, amount));
            CombatFeedbackReceived?.Invoke(new CombatFeedback(kind, worldPosition, amount));
        }

        public void ApplyDamageServer(int damage, ulong attackerId)
        {
            if (!IsServer || !IsAlive.Value || Role.Value != PlayerRole.Survivor) return;

            HitReactionAt.Value = PresentationTime;
            Health.Value = Mathf.Max(0, Health.Value - damage);
            if (Health.Value <= 0)
            {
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

                if (MatchStateNetwork.Instance != null)
                {
                    MatchStateNetwork.Instance.OnSurvivorEliminatedServer(this, attackerId);
                }
            }
            else if (MatchStateNetwork.Instance != null)
            {
                MatchStateNetwork.Instance.SyncPlayerStatsServer(this);
            }
        }

        public void ApplyStunServer(float duration)
        {
            if (!IsServer || !IsAlive.Value) return;
            CancelCombatServer();
            EndOilSlideServer();
            EndOilRushServer();
            CancelSwitchServer();
            IsStunned.Value = true;
            StunRemaining.Value = Mathf.Max(StunRemaining.Value, duration);
            IsSprinting.Value = false;
        }

        public void ApplyOilSlowServer(float duration)
        {
            if (!IsServer || !IsAlive.Value || Role.Value != PlayerRole.Survivor) return;
            if (TryRepelBabyOilServer()) return;
            ApplyOilSlowCoreServer(duration);
        }

        private void ApplyOilSlowCoreServer(float duration)
        {
            IsOilSlowed.Value = true;
            OilSlowRemaining.Value = Mathf.Max(OilSlowRemaining.Value, duration);
        }

        public bool TryCollectItemServer(PickupItemType itemType)
        {
            bool collected = CollectItemCore(itemType);
            if (collected) PresentInteractionServer(InteractionKind.Pickup);
            return collected;
        }

        private bool CollectItemCore(PickupItemType itemType)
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
                    return CollectUniqueItemServer(itemType);
            }
            return false;
        }

        public void EnterHidingSpotServer(HidingSpotInteractable spot, Vector3 hidePos, Quaternion hideRot)
        {
            if (!IsServer) return;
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
            TeleportServer(spawnPos, spawnYaw);
        }

        public void TeleportServer(Vector3 position, float yaw)
        {
            if (!IsServer) return;
            CancelCombatServer();
            CancelOilMotionForTeleport();
            CancelSwitchServer();
            ResetMovementEpochServer();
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
            if (cam == null) return;
            cam.fieldOfView = RuntimePlayerSettings.Data.fieldOfView + SpeedFovKick();
            if (PlayerMenuUI.IsOpen) return;

            Transform targetTransform = transform;
            if (!IsAlive.Value || Role.Value == PlayerRole.Spectator)
            {
                // Spectator mode: follow living players (cycle with Tab)
                var allPlayers = FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None);
                List<NetworkPlayerCharacter> living = new List<NetworkPlayerCharacter>();
                for (int i = 0; i < allPlayers.Length; i++)
                {
                    if (allPlayers[i] != null && allPlayers[i].IsAlive.Value && allPlayers[i].Role.Value != PlayerRole.Spectator)
                    {
                        living.Add(allPlayers[i]);
                    }
                }

                if (living.Count > 0)
                {
                    int idx = Mathf.Abs(_spectatorTargetIndex) % living.Count;
                    targetTransform = living[idx].transform;
                }
            }

            PositionOrbitCamera(cam, targetTransform);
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
                    _flashlightSpot.type = LightType.Spot;
                    _flashlightSpot.range = 18f;
                    _flashlightSpot.spotAngle = 58f;
                    _flashlightSpot.intensity = 3.2f;
                    _flashlightSpot.color = new Color(1.0f, 0.96f, 0.86f, 1f);
                    _flashlightSpot.enabled = false;
                }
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
