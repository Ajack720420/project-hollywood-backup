using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using ProjectHollywood.Audio;
using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using ProjectHollywood.Player;

namespace ProjectHollywood.Networking
{
    /// <summary>
    /// Host-authoritative match state and round coordinator ported from Bp_GameMode and Bp_GameState.
    /// Manages WaitingForPlayers -> Countdown (10s) -> Playing (Round 1 180s -> Round 2 180s -> Round 3 180s) -> Results,
    /// role assignment (1 Hunter, up to 4 Survivors), AI bot filling/takeover, and clean Rematch reset.
    /// </summary>
    public partial class MatchStateNetwork : NetworkBehaviour
    {
        public static MatchStateNetwork Instance { get; private set; }

        [Header("Scene Spawn Points")]
        public Transform[] hunterSpawnPoints;
        public Transform[] survivorSpawnPoints;

        public NetworkVariable<MatchPhase> Phase = new NetworkVariable<MatchPhase>(
            MatchPhase.WaitingForPlayers,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<RoundStage> CurrentRound = new NetworkVariable<RoundStage>(
            RoundStage.None,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<float> PhaseTimer = new NetworkVariable<float>(
            25f,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<MatchWinReason> WinReason = new NetworkVariable<MatchWinReason>(
            MatchWinReason.None,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<ulong> HunterClientId = new NetworkVariable<ulong>(
            ulong.MaxValue,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);
        /// <summary>
        /// Online, before a match: the SessionClientId of the person the rotation (DiddyRotationRules) will cast as Diddy
        /// next, so the lobby, countdown and results can say so. ulong.MaxValue in solo, during play, or for the AI.
        /// </summary>
        public NetworkVariable<ulong> NextDiddy = new NetworkVariable<ulong>(
            ulong.MaxValue,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        /// <summary>Co-op: every human is a Survivor; a reserved bot always plays Diddy.</summary>
        public NetworkVariable<bool> AiHunterMode = new NetworkVariable<bool>(false,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        public NetworkList<PlayerSessionData> Players;

        private readonly List<NetworkPlayerCharacter> _spawnedBots = new List<NetworkPlayerCharacter>();
        private ulong _nextBotFakeClientId = 9000;
        private int _lastWholeSecond = -1;

        private void Awake()
        {
            Instance = this;
            Players = new NetworkList<PlayerSessionData>();
            OilSpills = new NetworkList<OilSpillState>();
            InitReceipts();
            InitDeal();
        }

        // Random per hosted match: every peer derives the same Vivox channel names from it (VoiceChatDirector).
        public NetworkVariable<FixedString64Bytes> VoiceChannelId = new NetworkVariable<FixedString64Bytes>(default,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            Instance = this;
            // An open-world trip keeps the party on the voice channel it had (HangoutSession.Trip), not a new one per scene.
            if (IsServer && VoiceChannelId.Value.IsEmpty && HangoutSession.Trip.active && !string.IsNullOrEmpty(HangoutSession.Trip.voiceChannel))
                VoiceChannelId.Value = HangoutSession.Trip.voiceChannel;
            // Solo matches have nobody to talk to, so they never open a voice channel (and never go online for one).
            if (IsServer && VoiceChannelId.Value.IsEmpty && !SoloMatch.Active) VoiceChannelId.Value = System.Guid.NewGuid().ToString("N");

            Phase.OnValueChanged += OnPhaseChanged;
            CurrentRound.OnValueChanged += OnRoundChanged;
            Players.OnListChanged += OnRosterChanged;
            OilSpills.OnListChanged += OnOilSpillsChanged;
            SyncOilSpills();
            EnsureReceiptPresenter();
            EnsureHangoutTvPresenter();

            if (IsServer)
            {
                var cfg = GameConfig.Instance;
                HangoutMode.Value = HangoutSession.Hosting;
                AiHunterMode.Value = !HangoutMode.Value && !SoloMatch.Active && SessionController.Instance != null && SessionController.Instance.HostAiHunter;
                Phase.Value = MatchPhase.WaitingForPlayers;
                CurrentRound.Value = RoundStage.None;
                PhaseTimer.Value = cfg != null ? cfg.aiSpawnWaitSeconds : 25f;
                WinReason.Value = MatchWinReason.None;

                if (NetworkManager.Singleton != null)
                {
                    NetworkManager.Singleton.OnClientDisconnectCallback += OnServerClientDisconnect;
                }

                // Register any already-spawned player characters
                var existing = FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None);
                for (int i = 0; i < existing.Length; i++)
                {
                    RegisterSpawnedCharacterServer(existing[i]);
                }
                Players.SetDirty(true);
                IssueMissingLobbyProofsServer(); // guests that connected while this scene was loading
            }
            OnWorldSpawn();

            if (SessionController.Instance != null)
            {
                SessionController.Instance.WriteTelemetry($"MATCH_STATE_SPAWNED isServer={IsServer} phase={Phase.Value}");
            }
        }

        public override void OnNetworkDespawn()
        {
            Phase.OnValueChanged -= OnPhaseChanged;
            CurrentRound.OnValueChanged -= OnRoundChanged;
            Players.OnListChanged -= OnRosterChanged;
            OilSpills.OnListChanged -= OnOilSpillsChanged;
            ClearOilSpillVisuals();
            OnWorldDespawn();

            if (IsServer && NetworkManager.Singleton != null)
            {
                NetworkManager.Singleton.OnClientDisconnectCallback -= OnServerClientDisconnect;
            }

            if (Instance == this)
            {
                Instance = null;
            }
            base.OnNetworkDespawn();
        }

        private void OnPhaseChanged(MatchPhase previousValue, MatchPhase newValue)
        {
            // Every peer forgets last match's dare before the host deals the next one.
            if (newValue == MatchPhase.WaitingForPlayers || newValue == MatchPhase.Countdown) DiddyDares.Reset();
            if (IsServer) { _lastJoinability = AcceptsFreshPlayers; SessionController.Instance?.PublishLobbyPhase(_lastJoinability.Value); }
            if (AudioManager.Instance != null)
            {
                if (newValue == MatchPhase.Playing || newValue == MatchPhase.Results)
                {
                    AudioManager.Instance.Play2D(SoundCue.RoundHorn);
                }
                else if (newValue == MatchPhase.Countdown)
                {
                    AudioManager.Instance.Play2D(SoundCue.CountdownBeep);
                }
            }

            if (SessionController.Instance != null)
            {
                SessionController.Instance.WriteTelemetry($"PHASE_CHANGED from={previousValue} to={newValue} round={CurrentRound.Value} win={WinReason.Value}");
            }
        }

        private void OnRoundChanged(RoundStage previousValue, RoundStage newValue)
        {
            if (newValue != RoundStage.None && AudioManager.Instance != null)
            {
                AudioManager.Instance.Play2D(SoundCue.RoundHorn);
            }

            if (SessionController.Instance != null)
            {
                SessionController.Instance.WriteTelemetry($"ROUND_CHANGED from={previousValue} to={newValue}");
            }
        }

        private void Update()
        {
            if (!IsSpawned || !IsServer) return;

            TickJoinabilityServer();
            TickStandInsServer();
            TickOilSpillsServer();

            float dt = Time.deltaTime;
            var cfg = GameConfig.Instance;

            switch (Phase.Value)
            {
                case MatchPhase.WaitingForPlayers:
                    if (HangoutMode.Value) { TickHangoutLobbyServer(); break; }
                    if (SoloMatch.Active) { TickSoloLobbyServer(); break; }
                    if (AiHunterMode.Value && !EnsureAiHunterServer()) break;
                    TickNextDiddyServer();
                    if (HunterBotController.BotMatchRequested)
                    {
                        // Uses the same production brains and ordinary match rules as interactive play.
                        int cap = cfg != null ? cfg.maxPlayers : 5;
                        for (int i = Players.Count; i < cap; i++) if (SpawnBotSurvivorServer() == null) break;
                    }
                    int minPlayers = cfg != null ? cfg.minPlayersToStart : 2;
                    if (Players.Count >= minPlayers && AllHumansReady)
                    {
                        StartCountdownNowServer();
                        return;
                    }

                    // Bp_GameState: Ai Timer (25s) spawns AI Survivor Bot if waiting alone
                    PhaseTimer.Value = Mathf.Max(0f, PhaseTimer.Value - dt);
                    if (PhaseTimer.Value <= 0f && Players.Count >= 1 && AllHumansReady)
                    {
                        SpawnBotSurvivorServer();
                        StartCountdownNowServer();
                    }
                    break;

                case MatchPhase.Countdown:
                    TickNextDiddyServer();
                    PhaseTimer.Value = Mathf.Max(0f, PhaseTimer.Value - dt);
                    int wholeSec = Mathf.CeilToInt(PhaseTimer.Value);
                    if (wholeSec != _lastWholeSecond && wholeSec > 0 && wholeSec <= 5)
                    {
                        _lastWholeSecond = wholeSec;
                        PlayCountdownBeepClientRpc();
                    }

                    if (PhaseTimer.Value <= 0f)
                    {
                        BeginPlayingMatchServer();
                    }
                    break;

                case MatchPhase.Playing:
                    if (HangoutMode.Value) { TickHangoutServer(dt); break; }
                    TickReceiptsServer(dt);
                    if (Phase.Value != MatchPhase.Playing) break;
                    TickBarricadesServer();
                    TickOilTrapsServer(dt);
                    TickDealServer();
                    if (Phase.Value != MatchPhase.Playing) break;
                    TickDecoysServer();
                    TickPowersServer();
                    TickElectricScooterServer(dt);
                    TickPartyEventsServer(dt);
                    TickVarietyServer(dt);
                    TickDaresServer();
                    if (Phase.Value != MatchPhase.Playing) break;
                    PhaseTimer.Value = Mathf.Max(0f, PhaseTimer.Value - dt);
                    SampleMatchStatsServer();
                    TickClockServer();
                    if (PhaseTimer.Value <= 0f)
                    {
                        AdvanceRoundOrFinishServer();
                    }
                    break;

                case MatchPhase.Results:
                    TickNextDiddyServer();
                    PhaseTimer.Value = Mathf.Max(0f, PhaseTimer.Value - dt);
                    break;
            }
        }

        [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
        private void PlayCountdownBeepClientRpc()
        {
            if (AudioManager.Instance != null)
            {
                AudioManager.Instance.Play2D(SoundCue.CountdownBeep, 0.7f);
            }
        }

        public void RegisterSpawnedCharacterServer(NetworkPlayerCharacter character)
        {
            if (!IsServer || character == null || character.IsRecoveryProxy.Value) return;
            // The AI filling in for a Diddy who left arrives as him, not as a fresh guest (MatchStateNetwork.StandIn).
            var departedDiddy = character.TakeStandInState();
            if (departedDiddy != null) { RegisterStandInDiddyServer(character, departedDiddy); return; }
            // A returning player gets their own character back first (RestoreRecoveryStateServer), so nobody else's moves.
            bool restored = TryRestorePlayerServer(character) || TryRestoreBotJoinServer(character);
            AssignSurvivorLooksServer(restored ? null : character);
            if (restored) return;

            ulong id = character.SessionClientId;
            for (int i = 0; i < Players.Count; i++)
            {
                if (Players[i].clientId == id) return;
            }

            // A bot takeover/reconnect returned above; other mid-match arrivals watch. Hangout arrivals play immediately.
            PlayerRole initialRole = HangoutRules.ArrivesAsSpectator(Phase.Value == MatchPhase.Playing, HangoutMode.Value, character.IsBot.Value)
                ? PlayerRole.Spectator
                : PlayerRole.Survivor;

            string pName = character.PlayerNameNet.Value.ToString();
            PlayerRole pref = PlayerRole.None;
            JoinTicket ticket = null;
            if (!character.IsBot.Value && SessionController.Instance != null && SessionController.Instance.TryGetAdmission(character.OwnerClientId, out ticket))
            { pName = ticket.name; pref = (PlayerRole)ticket.role; }

            if (!character.IsBot.Value &&
                NetworkManager.Singleton != null &&
                NetworkManager.Singleton.ConnectedClients.TryGetValue(character.OwnerClientId, out _))
            {
                if (string.IsNullOrWhiteSpace(pName) || pName == "Player")
                {
                    pName = character.OwnerClientId == NetworkManager.ServerClientId
                        ? "HostPlayer"
                        : $"Client_{character.OwnerClientId}";
                }
            }

            Vector3 spawnPos = GetSpawnPositionForRole(initialRole, Players.Count, out float spawnYaw);
            character.ResetForMatchServer(initialRole, spawnPos, spawnYaw);

            Players.Add(new PlayerSessionData
            {
                clientId = id,
                playerName = pName,
                role = initialRole,
                preferredRole = pref,
                health = character.Health.Value,
                isAlive = character.IsAlive.Value,
                isHidden = character.IsHidden.Value,
                isBot = character.IsBot.Value,
                isConnected = true,
                isReady = character.IsBot.Value || (ticket != null && ticket.autoReady),
                medkitCount = character.MedkitCount.Value,
                babyOilCount = character.BabyOilCount.Value,
                batDurability = character.BatDurability.Value,
                platform = ticket != null ? PlayerPlatforms.Parse(ticket.platform) : PlayerPlatform.Unknown
            });

            if (Phase.Value == MatchPhase.Countdown && !AllHumansReady) CancelCountdownServer();
            AnnounceHangoutArrivalServer(character, pName);

            if (SessionController.Instance != null)
            {
                SessionController.Instance.WriteTelemetry($"PLAYER_REGISTERED id={id} name={pName} initialRole={initialRole} totalPlayers={Players.Count}");
            }
        }

        public void UpdatePlayerPreferenceServer(ulong clientId, string playerName, PlayerRole preferredRole)
        {
            if (!IsServer) return;
            for (int i = 0; i < Players.Count; i++)
            {
                if (Players[i].clientId == clientId)
                {
                    var data = Players[i];
                    if (!string.IsNullOrWhiteSpace(playerName))
                    {
                        data.playerName = playerName;
                    }
                    data.preferredRole = preferredRole;
                    Players[i] = data;
                    break;
                }
            }
        }

        public void SyncPlayerStatsServer(NetworkPlayerCharacter character)
        {
            if (!IsServer || character == null) return;
            ulong id = character.SessionClientId;
            for (int i = 0; i < Players.Count; i++)
            {
                if (Players[i].clientId == id)
                {
                    var d = Players[i];
                    d.role = character.Role.Value;
                    d.health = character.Health.Value;
                    d.isAlive = character.IsAlive.Value;
                    d.isHidden = character.IsHidden.Value;
                    d.medkitCount = character.MedkitCount.Value;
                    d.babyOilCount = character.BabyOilCount.Value;
                    d.batDurability = character.BatDurability.Value;
                    Players[i] = d;
                    break;
                }
            }
        }

        private void OnServerClientDisconnect(ulong clientId)
        {
            if (!IsServer) return;
            bool reserved = SessionController.Instance != null && SessionController.Instance.HasRecoveryReservation(clientId);
            for (int i = Players.Count - 1; i >= 0; i--)
            {
                if (Players[i].clientId != clientId) continue;
                if (!reserved) AnnounceHangoutDepartureServer(Players[i].playerName.ToString());
                if (reserved)
                {
                    var data = Players[i]; data.isConnected = false; data.isReady = false;
                    data.reconnectDeadline = NetworkManager.ServerTime.Time + SessionController.Instance.RecoverySeconds(clientId);
                    Players[i] = data;
                }
                else Players.RemoveAt(i);
            }
            if (Phase.Value == MatchPhase.Countdown && (!AllHumansReady || Players.Count < 2)) CancelCountdownServer();
            if (Phase.Value == MatchPhase.Playing) EvaluateMatchContinuationServer();
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Server)]
        public void RequestStartCountdownServerRpc()
        {
            StartCountdownNowServer();
        }

        public void StartCountdownNowServer()
        {
            if (!IsServer) return;
            if (Phase.Value == MatchPhase.Playing || HangoutMode.Value) return;

            if (!AllHumansReady) { SessionController.Instance?.LogStatus("Every player must be ready before starting."); return; }

            if (AiHunterMode.Value && !EnsureAiHunterServer()) return;

            // If only 1 player is in the room, spawn 1 AI Survivor Bot so the match has both a Hunter and a Survivor
            if (Players.Count < 2)
            {
                SpawnBotSurvivorServer();
            }

            var cfg = GameConfig.Instance;
            WinReason.Value = MatchWinReason.None;
            CurrentRound.Value = RoundStage.None;
            // In automated smoke run, use a fast 2.5s countdown so smoke verification completes quickly
            float cd = (SessionController.Instance != null && SessionController.Instance.IsAutomatedSmokeRun)
                ? 2.0f
                : SoloMatch.Practice ? SoloCountdownSeconds : Mathf.Max(MatchBriefingRules.CountdownSeconds, SoloMatch.Active ? SoloCountdownSeconds : cfg != null ? cfg.countdownSeconds : 10f);   // long enough to read the briefing (MatchBriefingHud)
            PhaseTimer.Value = cd;
            _lastWholeSecond = -1;
            Phase.Value = MatchPhase.Countdown;
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Server)]
        public void RequestSpawnBotServerRpc()
        {
            SpawnBotSurvivorServer();
        }

        public NetworkPlayerCharacter SpawnBotSurvivorServer()
        {
            if (!IsServer || NetworkManager.Singleton == null) return null;
            int maxCap = GameConfig.Instance != null ? GameConfig.Instance.maxPlayers : 5;
            int pending = SessionController.Instance != null ? SessionController.Instance.ReservedConnectionCount : 0;
            int botCount = 0;
            foreach (var player in Players) if (player.isBot) botCount++;
            // A stand-in Diddy and the reservation of the player it fills in for are one seat (DiddyStandInRules.CountedBots).
            if (NetworkManager.Singleton.ConnectedClientsIds.Count + DiddyStandInRules.CountedBots(botCount, ReservedBotJoinCount, HeldStandInCount) + pending + (SessionController.Instance?.RecoveryReservations ?? 0) >= maxCap) return null;

            GameObject playerPrefab = NetworkManager.Singleton.NetworkConfig.PlayerPrefab;
            if (playerPrefab == null) return null;

            Vector3 spawnPos = GetSpawnPositionForRole(PlayerRole.Survivor, Players.Count, out float spawnYaw);
            GameObject botGo = Instantiate(playerPrefab, spawnPos, Quaternion.Euler(0f, spawnYaw, 0f));
            botGo.name = $"SurvivorBot_{_nextBotFakeClientId++}";

            var botChar = botGo.GetComponent<NetworkPlayerCharacter>();
            if (botChar != null)
            {
                botChar.ConfigureBotBeforeSpawn(NextBotName());
            }

            if (botGo.GetComponent<SurvivorBotController>() == null)
            {
                botGo.AddComponent<SurvivorBotController>();
            }

            var netObj = botGo.GetComponent<NetworkObject>();
            if (netObj != null)
            {
                netObj.Spawn(true);
            }

            if (botChar != null)
            {
                _spawnedBots.Add(botChar);
                RegisterSpawnedCharacterServer(botChar);
            }

            return botChar;
        }

        private bool EnsureAiHunterServer()
        {
            foreach (var c in NetworkPlayerCharacter.MechanicsActors)
                if (c != null && c.IsSpawned && c.IsBot.Value && !c.IsRecoveryProxy.Value) return true;
            return SpawnBotSurvivorServer() != null;
        }

        public void BeginPlayingMatchServer()
        {
            if (!IsServer || !AllHumansReady) return;
            if (AiHunterMode.Value && !EnsureAiHunterServer())
            {
                CancelCountdownServer();
                SessionController.Instance?.LogStatus("Co-op needs a free slot for AI Diddy. Remove a bot or player and ready up again.");
                return;
            }

            SessionController.Instance?.EndRecoveryReservations();
            ClearStandInsServer();
            _pendingMatchResults.Clear();
            ResetWorldInteractablesServer();
            AssignRolesAndSpawnPlayersServer();
            BeginReceiptsServer();
            PlaceElectricScooterServer();
            BeginPartyEventsServer();
            BeginDramaServer();
            StartMatchClockServer();
            DealDaresServer();
            BeginVarietyServer();

            var cfg = GameConfig.Instance;
            CurrentRound.Value = RoundStage.Round1;
            PhaseTimer.Value = cfg != null ? cfg.round1DurationSeconds : 480f;
            WinReason.Value = MatchWinReason.None;
            Phase.Value = MatchPhase.Playing;
        }

        private void AssignRolesAndSpawnPlayersServer()
        {
            // Recovery proxies despawned this frame by EndRecoveryReservations are still found until
            // Unity destroys them at the end of the frame; they must never be cast as the hunter.
            var characters = System.Array.FindAll(FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None),
                c => c.IsSpawned && !c.IsRecoveryProxy.Value);
            if (characters.Length == 0) return;

            // Choose exactly 1 Hunter. Solo: the player's PLAY SOLO choice decides, and a bot plays Diddy when the player is a
            // guest. Online: Diddy goes round the people in the lobby (DiddyRotationRules), asked-for-Diddy first.
            NetworkPlayerCharacter chosenHunter = SoloMatch.Active ? PickSoloHunter(characters) : null;
            if (chosenHunter == null) chosenHunter = PickRotationHunter(characters);
            if (chosenHunter == null) throw new System.InvalidOperationException("No eligible Diddy; co-op must have a bot before casting.");
            _diddyLastTurn[chosenHunter.SessionClientId] = _matchesCast++;
            NextDiddy.Value = ulong.MaxValue;   // cast now; worked out again for the next match once this one ends

            HunterClientId.Value = chosenHunter.OwnerClientId;
            NameHunterBotServer(chosenHunter);

            // Receipts map: everyone starts somewhere new, guests spread out and Diddy a safe distance from all of them.
            bool randomStarts = PlanRandomStartsServer(characters.Length - 1, out Vector3 hunterStart);
            int survivorIndex = 0;
            for (int i = 0; i < characters.Length; i++)
            {
                var c = characters[i];
                PlayerRole role = (c == chosenHunter) ? PlayerRole.Hunter : PlayerRole.Survivor;
                int spawnIdx = (role == PlayerRole.Hunter) ? 0 : survivorIndex++;
                Vector3 pos = GetSpawnPositionForRole(role, spawnIdx, out float yaw);
                if (randomStarts)
                {
                    pos = role == PlayerRole.Hunter ? hunterStart : _guestStarts[spawnIdx];
                    yaw = StartPlanner.FacingYaw(pos, StreetCentre);
                }
                c.ResetForMatchServer(role, pos, yaw);
                SyncPlayerStatsServer(c);

                if (SessionController.Instance != null)
                {
                    SessionController.Instance.WriteTelemetry($"ROLE_ASSIGNED owner={c.OwnerClientId} name={c.PlayerNameNet.Value} role={role} isBot={c.IsBot.Value}");
                }
            }
            AssignSurvivorLooksServer();
        }

        // Server: whose turn as Diddy was when, this session (SessionClientId -> match number), for DiddyRotationRules.
        private readonly Dictionary<ulong, int> _diddyLastTurn = new Dictionary<ulong, int>();
        private int _matchesCast;
        private readonly List<DiddyRotationRules.Candidate> _rotation = new List<DiddyRotationRules.Candidate>();

        private NetworkPlayerCharacter PickRotationHunter(IReadOnlyList<NetworkPlayerCharacter> characters)
        {
            _rotation.Clear();
            foreach (var c in characters)
                _rotation.Add(new DiddyRotationRules.Candidate
                {
                    id = c.SessionClientId, human = !c.IsBot.Value, preference = GetPreferredRole(c.OwnerClientId),
                    lastTurn = _diddyLastTurn.TryGetValue(c.SessionClientId, out int last) ? last : -1,
                });
            int index = DiddyRotationRules.Pick(_rotation, AiHunterMode.Value);
            return index >= 0 ? characters[index] : null;
        }

        // Twice a second outside play: the same pick AssignRolesAndSpawnPlayersServer will make (same people, same
        // preferences, same turns), so the lobby can show who's up. Order doesn't matter to the pick (ties go by id).
        private float _nextDiddyAt;
        private readonly List<NetworkPlayerCharacter> _castable = new List<NetworkPlayerCharacter>(8);
        private void TickNextDiddyServer()
        {
            if (Time.unscaledTime < _nextDiddyAt) return;
            _nextDiddyAt = Time.unscaledTime + .5f;
            ulong next = ulong.MaxValue;
            if (!SoloMatch.Active)
            {
                _castable.Clear();
                foreach (var c in NetworkPlayerCharacter.MechanicsActors)
                    if (c != null && c.IsSpawned && !c.IsRecoveryProxy.Value) _castable.Add(c);
                if (_castable.Count > 0)
                {
                    var pick = PickRotationHunter(_castable);
                    if (pick != null && !pick.IsBot.Value) next = pick.SessionClientId;
                }
            }
            if (NextDiddy.Value != next) NextDiddy.Value = next;
        }

        /// <summary>Any peer: the name of the person up next as Diddy (NextDiddy), or null.</summary>
        public string NextDiddyName
        {
            get
            {
                ulong next = NextDiddy.Value;
                if (next == ulong.MaxValue) return null;
                for (int i = 0; i < Players.Count; i++)
                    if (Players[i].clientId == next && !Players[i].isBot) return Players[i].playerName.ToString();
                return null;
            }
        }

        private PlayerRole GetPreferredRole(ulong clientId)
        {
            for (int i = 0; i < Players.Count; i++)
            {
                if (Players[i].clientId == clientId)
                {
                    return Players[i].preferredRole;
                }
            }
            return PlayerRole.None;
        }

        // Each guest plays a different survivor character: people get the one they picked (first come, first served, in
        // join order), bots take the rest and go by that character's name.
        public void AssignSurvivorLooksServer() => AssignSurvivorLooksServer(null);

        // Mid-match nobody changes character (a bot would change body and name in front of everyone): the guests in the
        // match keep theirs and only a newcomer is handed a free one.
        private void AssignSurvivorLooksServer(NetworkPlayerCharacter newcomer)
        {
            if (!IsServer) return;
            bool keep = Phase.Value == MatchPhase.Playing;
            bool Settled(NetworkPlayerCharacter c) => keep && c != newcomer && c.Role.Value == PlayerRole.Survivor;
            var everyone = new List<NetworkPlayerCharacter>();
            foreach (var c in FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None))
                if (c.IsSpawned && !c.IsRecoveryProxy.Value && c.Role.Value != PlayerRole.Hunter) everyone.Add(c);
            everyone.Sort((a, b) => Settled(a) != Settled(b) ? (Settled(a) ? -1 : 1)
                : a.IsBot.Value != b.IsBot.Value ? (a.IsBot.Value ? 1 : -1)
                : a.IsBot.Value ? a.NetworkObjectId.CompareTo(b.NetworkObjectId) : a.SessionClientId.CompareTo(b.SessionClientId));
            var wanted = new List<int>(everyone.Count);
            foreach (var c in everyone) wanted.Add(Settled(c) ? c.SurvivorLook.Value : c.IsBot.Value ? -1 : c.WantedSurvivorLookServer);
            var looks = SurvivorCharacters.Assign(wanted);
            for (int i = 0; i < everyone.Count; i++)
            {
                everyone[i].SetSurvivorLookServer(looks[i]);
                if (everyone[i].IsBot.Value) RenamePlayerServer(everyone[i], SurvivorCharacters.Name(looks[i]));
            }
        }

        internal void RenamePlayerServer(NetworkPlayerCharacter character, string name)
        {
            if (character.PlayerNameNet.Value.ToString() != name) character.PlayerNameNet.Value = name;
            for (int i = 0; i < Players.Count; i++)
                if (Players[i].clientId == character.SessionClientId && Players[i].playerName.ToString() != name)
                { var data = Players[i]; data.playerName = name; Players[i] = data; }
        }

        public Vector3 GetSpawnPositionForRole(PlayerRole role, int index, out float yaw)
        {
            yaw = 0f;
            if (role == PlayerRole.Hunter && hunterSpawnPoints != null && hunterSpawnPoints.Length > 0)
            {
                Transform t = hunterSpawnPoints[Mathf.Abs(index) % hunterSpawnPoints.Length];
                if (t != null)
                {
                    yaw = t.eulerAngles.y;
                    return t.position;
                }
            }

            if (survivorSpawnPoints != null && survivorSpawnPoints.Length > 0)
            {
                Transform t = survivorSpawnPoints[Mathf.Abs(index) % survivorSpawnPoints.Length];
                if (t != null)
                {
                    yaw = t.eulerAngles.y;
                    return t.position;
                }
            }

            // Fallback circle
            float angle = index * 72f * Mathf.Deg2Rad;
            float radius = role == PlayerRole.Hunter ? 0f : 5.5f;
            return new Vector3(Mathf.Cos(angle) * radius, 1.05f, Mathf.Sin(angle) * radius);
        }

        public void OnSurvivorEliminatedServer(NetworkPlayerCharacter eliminatedSurvivor, ulong attackerId)
        {
            if (!IsServer) return;
            SyncPlayerStatsServer(eliminatedSurvivor);
            if (HangoutMode.Value) return;   // nobody is out of a hangout: they're back up in a few seconds (TickHangoutServer)
            NoteEliminationForSoloServer(eliminatedSurvivor);

            if (SessionController.Instance != null)
            {
                SessionController.Instance.WriteTelemetry($"SURVIVOR_ELIMINATED victim={eliminatedSurvivor.PlayerNameNet.Value} attacker={attackerId}");
            }
            AnnounceEliminationServer(eliminatedSurvivor);

            EvaluateMatchContinuationServer();
        }

        private void EvaluateMatchContinuationServer()
        {
            if (!IsServer || Phase.Value != MatchPhase.Playing || HangoutMode.Value) return;

            int livingSurvivors = 0;
            bool livingHunter = false;
            foreach (var player in Players)
            {
                if (!player.isAlive) continue;
                // Diddy's traitor is on his side now: they don't keep the guests' night going.
                if (player.role == PlayerRole.Survivor && !IsTraitorSession(player.clientId)) livingSurvivors++;
                else if (player.role == PlayerRole.Hunter) livingHunter = true;
            }

            if (livingSurvivors <= 0)
            {
                // Anyone who made it through the raided gate means the receipts did their job.
                EndMatchWithResultsServer(ReceiptMode.Value && GuestsGotOut ? MatchWinReason.SurvivorsEscaped
                    : ReceiptMode.Value && EscapedCount.Value > 0 ? MatchWinReason.PartyNeverEnds
                    : MatchWinReason.HunterEliminatedAll);
            }
            else if (!livingHunter)
            {
                // Diddy has just left and the AI is about to take his place (TickStandInsServer): the party isn't over.
                if (StandInDue) return;
                EndMatchWithResultsServer(MatchWinReason.SurvivorsOutlastedTimer);
            }
        }

        private void AdvanceRoundOrFinishServer()
        {
            if (!IsServer || Phase.Value != MatchPhase.Playing || HangoutMode.Value) return;
            // The Feds are on their way (StartRaidServer): the open gate starts the finale's own clock in a moment.
            if (ReceiptMode.Value && Raid.Value == RaidStage.Incoming) return;
            var cfg = GameConfig.Instance;

            if (CurrentRound.Value == RoundStage.Round1)
            {
                CurrentRound.Value = RoundStage.Round2;
                PhaseTimer.Value = cfg != null ? cfg.round2DurationSeconds : 480f;
                RefreshPickupsBetweenRoundsServer();
                AnnounceRoundServer(RoundStage.Round2);
                OnRoundVarietyServer(RoundStage.Round2);
            }
            else if (CurrentRound.Value == RoundStage.Round2)
            {
                CurrentRound.Value = RoundStage.Round3;
                PhaseTimer.Value = cfg != null ? cfg.round3DurationSeconds : 480f;
                RefreshPickupsBetweenRoundsServer();
                AnnounceRoundServer(RoundStage.Round3);
                OnRoundVarietyServer(RoundStage.Round3);
            }
            else
            {
                // Round 3 timer expired with at least 1 Survivor still alive. With the gate
                // locked, nobody outlasts Diddy's party: guests have to leak their way out.
                if (ReceiptMode.Value)
                    EndMatchWithResultsServer(GuestsGotOut ? MatchWinReason.SurvivorsEscaped : MatchWinReason.PartyNeverEnds);
                else
                    EndMatchWithResultsServer(MatchWinReason.SurvivorsOutlastedTimer);
            }
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Server)]
        public void RequestAdvanceRoundOrEndServerRpc()
        {
            if (Phase.Value == MatchPhase.WaitingForPlayers)
            {
                StartCountdownNowServer();
            }
            else if (Phase.Value == MatchPhase.Countdown)
            {
                BeginPlayingMatchServer();
            }
            else if (Phase.Value == MatchPhase.Playing)
            {
                AdvanceRoundOrFinishServer();
            }
            else if (Phase.Value == MatchPhase.Results)
            {
                TriggerRematchServer();
            }
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Server)]
        public void RequestRematchServerRpc()
        {
            TriggerRematchServer();
        }

        public void TriggerRematchServer()
        {
            if (!IsServer || Phase.Value != MatchPhase.Results) return;
            SessionController.Instance?.EndRecoveryReservations();
            ClearStandInsServer();
            ResetWorldInteractablesServer();
            // Separate spawn slots per role so the lobby countdown does not stack everyone on one point.
            int hunterSlot = 0, survivorSlot = 0;
            foreach (var character in FindObjectsByType<NetworkPlayerCharacter>())
            {
                if (!character.IsSpawned) continue;
                int slot = character.Role.Value == PlayerRole.Hunter ? hunterSlot++ : survivorSlot++;
                Vector3 spawn = GetSpawnPositionForRole(character.Role.Value, slot, out float yaw);
                character.ResetForMatchServer(character.Role.Value, spawn, yaw);
                SyncPlayerStatsServer(character);
            }
            Phase.Value = MatchPhase.WaitingForPlayers;
            StartCountdownNowServer();
        }

        public void EndMatchWithResultsServer(MatchWinReason reason)
        {
            if (!IsServer) return;
            var cfg = GameConfig.Instance;
            WinReason.Value = reason;
            var activeRider = CurrentScooterRider();
            if (activeRider != null) DismountScooterServer(activeRider);
            if (Phase.Value != MatchPhase.Results) RevealTraitorServer();
            EndPartyEventServer();
            FinalizeDaresServer(reason);
            BuildHighlightsServer();
            SendMatchResultsServer(reason);
            PhaseTimer.Value = cfg != null ? cfg.resultsDisplaySeconds : 12f;
            Phase.Value = MatchPhase.Results;
        }

        private void ResetWorldInteractablesServer()
        {
            OilSpills.Clear();
            ClearTransientEffectsClientRpc();
            ClearReceiptsServer();
            ClearElectricScooterServer();
            ResetHangoutNpcsServer();
            var doors = FindObjectsByType<DoorInteractable>(FindObjectsSortMode.None);
            for (int i = 0; i < doors.Length; i++)
            {
                if (doors[i] != null && doors[i].IsSpawned)
                {
                    doors[i].ResetForMatchServer();
                }
            }

            var hidingSpots = FindObjectsByType<HidingSpotInteractable>(FindObjectsSortMode.None);
            for (int i = 0; i < hidingSpots.Length; i++)
            {
                if (hidingSpots[i] != null && hidingSpots[i].IsSpawned)
                {
                    hidingSpots[i].ForceReleaseServer();
                }
            }
            // Closet doors are separate from room doors; without this a closet left open stays open into the next match.
            foreach (var closet in FindObjectsByType<BuiltInClosetDoor>(FindObjectsSortMode.None))
                if (closet != null && closet.IsSpawned) closet.IsOpen.Value = false;

            RefreshPickupsBetweenRoundsServer(true);
        }

        [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
        private void ClearTransientEffectsClientRpc()
        {
            BabyOilProjectile.ClearAllForMatch();
        }

        private void RefreshPickupsBetweenRoundsServer(bool newMatch = false)
        {
            var pickups = FindObjectsByType<WorldItemPickup>(FindObjectsSortMode.None);
            // Bats are scarce: a new match puts a bat on only a few of the bat spots, and a bat that's been taken stays
            // gone for the rest of the match (no respawn, no refill between rounds).
            if (newMatch)
            {
                ShelfBatGiven.Value = false;
                var bats = new List<WorldItemPickup>();
                foreach (var pickup in pickups) if (pickup != null && pickup.IsSpawned && pickup.itemType == PickupItemType.BaseballBat) bats.Add(pickup);
                for (int i = 0; i < bats.Count; i++) { int j = UnityEngine.Random.Range(i, bats.Count); (bats[i], bats[j]) = (bats[j], bats[i]); }
                for (int i = 0; i < bats.Count; i++) bats[i].SetLiveThisMatchServer(i < WorldItemPickup.BatsPerMatch);
                ShuffleMedkitsServer(pickups);
            }
            for (int i = 0; i < pickups.Length; i++)
            {
                if (pickups[i] != null && pickups[i].IsSpawned && pickups[i].itemType != PickupItemType.BaseballBat)
                {
                    pickups[i].ResetPickupServer();
                }
            }
            foreach (var station in FindObjectsByType<HunterStationInteractable>(FindObjectsSortMode.None))
                if (station != null && station.IsSpawned) station.ResetStationServer();
        }
    }
}
