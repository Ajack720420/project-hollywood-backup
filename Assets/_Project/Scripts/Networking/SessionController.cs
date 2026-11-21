using System;
using System.Collections;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.SceneManagement;
using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using ProjectHollywood.Player;

namespace ProjectHollywood.Networking
{
    /// <summary>
    /// Persistent coordinator living in Bootstrap (or auto-instantiated if starting directly in a scene).
    /// Manages ISessionService (Local Direct UDP vs. MPS Relay Join Code), connection approval,
    /// scene transitions, and command-line flags for two-process verification.
    /// </summary>
    public partial class SessionController : MonoBehaviour
    {
        public static SessionController Instance { get; private set; }

        [Header("Configuration")]
        public GameConfig config;
        public string localPlayerName = "Player";
        public PlayerRole preferredRole = PlayerRole.None;
        public string selectedGameplayScene = GameConfig.DefaultGameplayScene;

        public ISessionService ActiveService { get; private set; }
        public string LastStatusMessage { get; private set; } = "Ready.";
        public string ActiveJoinCodeOrAddress => ActiveService != null ? ActiveService.CurrentJoinCodeOrEndpoint : string.Empty;

        public event Action<string> OnStatusChanged;

        private LocalDirectSessionService _localService;
        private MpsSessionService _mpsService;
        private bool _cliHandled;
        private string _telemetryFilePath;
        private readonly System.Collections.Generic.HashSet<ulong> _pendingConnections = new System.Collections.Generic.HashSet<ulong>();
        public int ReservedConnectionCount
        {
            get
            {
                var manager = NetworkManager.Singleton;
                if (manager == null || !manager.IsServer) return 0;
                return CountOccupiedHumanSlots(manager.ConnectedClientsIds, _pendingConnections) - manager.ConnectedClientsIds.Count;
            }
        }

        public static int CountOccupiedHumanSlots(System.Collections.Generic.IEnumerable<ulong> connected,
            System.Collections.Generic.IEnumerable<ulong> pending)
        {
            var clients = new System.Collections.Generic.HashSet<ulong>(connected);
            clients.UnionWith(pending);
            return clients.Count;
        }

        public bool IsAutomatedSmokeRun { get; private set; }
        public bool VerifyAllMechanics { get; private set; }
        public float SmokeAutoExitSeconds { get; private set; } = 0f;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            DontDestroyOnLoad(gameObject);

            if (config == null)
            {
                config = GameConfig.Instance;
            }
            else
            {
                GameConfig.Instance = config;
            }

            _localService = new LocalDirectSessionService();
            _mpsService = new MpsSessionService();
            ActiveService = _localService;

            localPlayerName = $"Player_{UnityEngine.Random.Range(100, 999)}";
            InitializeOnlineSystems();
            Application.wantsToQuit += OnWantsToQuit;   // closing the game mid-session says goodbye first (SessionController.Quit)
        }

        private void Start()
        {
            BindNetworkCallbacks();
            ParseCommandLineArgs();

            if (SceneManager.GetActiveScene().name == "Bootstrap" && !_cliHandled)
            {
                SceneManager.LoadScene("MainMenu");
            }
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Application.wantsToQuit -= OnWantsToQuit;
                _quickPlayCancellation?.Cancel();
                UnbindNetworkCallbacks();
                Instance = null;
            }
        }

        private void BindNetworkCallbacks()
        {
            if (NetworkManager.Singleton == null) return;

            UnbindNetworkCallbacks();
            _attemptGuard.Clear(); _kickList.Clear(); // a fresh limiter and kick list per server lifetime
            NetworkManager.Singleton.NetworkConfig.ConnectionApproval = true;
            // A guest that joins starts getting the lobby's updates (roster, doors, timers) while it is still loading the
            // map, and NGO throws them away if the map isn't loaded within SpawnTimeout (10 s by default). A phone can
            // take longer than that, and a dropped roster update leaves its roster wrong for the rest of the session.
            // Wait as long as a scene load may take (LoadSceneTimeOut).
            NetworkManager.Singleton.NetworkConfig.SpawnTimeout = Mathf.Max(NetworkManager.Singleton.NetworkConfig.SpawnTimeout,
                NetworkManager.Singleton.NetworkConfig.LoadSceneTimeOut);
            NetworkManager.Singleton.ConnectionApprovalCallback = HandleConnectionApproval;
            NetworkManager.Singleton.OnClientDisconnectCallback += HandleClientDisconnected;
            NetworkManager.Singleton.OnClientConnectedCallback += HandleClientConnected;
            NetworkManager.Singleton.OnTransportFailure += HandleTransportFailure;
            // Hangout cars are a runtime-registered prefab: every peer holds the same list before the network starts.
            HangoutVehicles.EnsureRegistered(NetworkManager.Singleton);
        }

        private void UnbindNetworkCallbacks()
        {
            if (NetworkManager.Singleton == null) return;

            NetworkManager.Singleton.ConnectionApprovalCallback = null;
            NetworkManager.Singleton.OnClientDisconnectCallback -= HandleClientDisconnected;
            NetworkManager.Singleton.OnClientConnectedCallback -= HandleClientConnected;
            NetworkManager.Singleton.OnTransportFailure -= HandleTransportFailure;
        }

        // The host's own connection died (on a phone, usually because the game sat in the background and the relay gave up
        // on it). NGO shuts the host down straight after this, which used to leave it standing in a scene with no session.
        // Guests already have their way back (HandleClientDisconnected and the reconnect); a host leaves its internet lobby
        // and goes back to the menu, saying why.
        private void HandleTransportFailure()
        {
            var manager = NetworkManager.Singleton;
            // A failure while starting, leaving or reconnecting is that operation's to report and undo.
            if (manager == null || !manager.IsServer || _leavingSession || IsSessionBusy) return;
            WriteTelemetry("HOST_TRANSPORT_FAILURE");
            ReturnToMenuAfterHostFailure();
        }

        private async void ReturnToMenuAfterHostFailure()
        {
            _leavingSession = true; bool alreadyBusy = IsSessionBusy; IsSessionBusy = true;
            try
            {
                for (int frame = 0; frame < 300 && NetworkManager.Singleton != null
                    && (NetworkManager.Singleton.IsListening || NetworkManager.Singleton.ShutdownInProgress); frame++)
                    await Task.Yield();
                if (ActiveService != null)
                {
                    try { await ActiveService.LeaveSessionAsync(); }
                    catch (Exception ex) { Debug.LogWarning("[SessionController] Could not close the lobby after the host's connection failed: " + ex.Message); }
                }
                LogStatus(NetDisconnectRules.HostConnectionLostReason(Application.isMobilePlatform));
                if (SceneManager.GetActiveScene().name != "MainMenu") SceneManager.LoadScene("MainMenu");
            }
            finally { _leavingSession = false; if (!alreadyBusy) IsSessionBusy = false; }
        }

        // Ported from Tales of a YN: bounded per-guest attempt limiter. Relay sessions hide guest addresses
        // (every guest arrives from the relay), so the key is the ticket's peer id; undecodable tickets share
        // one bucket, so connection spam is cut off without blocking real guests.
        private readonly NetConnectionAttemptGuard _attemptGuard = new NetConnectionAttemptGuard();

        private void HandleConnectionApproval(NetworkManager.ConnectionApprovalRequest request, NetworkManager.ConnectionApprovalResponse response)
        {
            response.Pending = false;
            if (request.ClientNetworkId != NetworkManager.ServerClientId && ProjectHollywood.Gameplay.SoloMatch.Active)
            { response.Approved = false; response.CreatePlayerObject = false; response.Reason = SoloDeniedReason; return; }
            if (request.ClientNetworkId != NetworkManager.ServerClientId)
            {
                string key = JoinTicket.TryDecode(request.Payload, out var peekTicket, out _) ? peekTicket.peer : "<malformed>";
                if (!_attemptGuard.TryAdmit(key, Time.unscaledTime))
                { response.Approved = false; response.CreatePlayerObject = false; response.Reason = NetDisconnectRules.RateLimitedReason; return; }
                if (_kickList.IsBanned(key, Time.unscaledTime))
                { response.Approved = false; response.CreatePlayerObject = false; response.Reason = NetKickRules.BannedReason; return; }
            }
            if (!ApproveIdentity(request, out var ticket, out bool restoring, out string denial))
            { response.Approved = false; response.CreatePlayerObject = false; response.Reason = denial; return; }
            int maxCapacity = config != null ? config.maxPlayers : 5;
            int occupied = CountOccupiedHumanSlots(NetworkManager.Singleton.ConnectedClientsIds, _pendingConnections);
            var match = MatchStateNetwork.Instance;
            bool remote = request.ClientNetworkId != NetworkManager.ServerClientId;
            bool playingMatch = match != null && match.IsSpawned && !match.IsHangout && match.Phase.Value == MatchPhase.Playing;
            // An open-world trip is moving everyone to another scene: a newcomer waits until the party has arrived.
            if (remote && !restoring && OpenWorldTripRefusesJoins(match))
            { response.Approved = false; response.CreatePlayerObject = false; response.Reason = WorldTripRules.JoinRefused; return; }
            if (remote && !restoring && match != null && match.IsSpawned && !match.AcceptsFreshPlayers && !playingMatch)
            { response.Approved = false; response.CreatePlayerObject = false; response.Reason = NetDisconnectRules.MatchStartedReason; return; }
            int bots = 0;
            if (match != null && match.IsSpawned) foreach (var player in match.Players) if (player.isBot) bots++;
            if (remote && !restoring)
            {
                int countedBots = match != null && match.IsSpawned
                    ? DiddyStandInRules.CountedBots(bots, match.ReservedBotJoinCount, match.HeldStandInCount) : bots;
                int replace = NetBotSlotRules.ReplacementsForJoin(maxCapacity, occupied, countedBots, _recovery.Count, HostAiHunter);
                if (replace < 0 || (!playingMatch && replace > 0 && (match == null || !match.IsSpawned || !match.TryRemoveLobbyBotsServer(replace))))
                { response.Approved = false; response.CreatePlayerObject = false; response.Reason = NetDisconnectRules.SessionFullReason(maxCapacity); return; }
                if (playingMatch && !match.TryReservePlayingBotServer(request.ClientNetworkId))
                { response.Approved = false; response.CreatePlayerObject = false; response.Reason = "No living Survivor bot is available to take over. Join the next round."; return; }
            }
            response.Approved = true; response.CreatePlayerObject = true;
            RecordAdmission(request.ClientNetworkId, ticket, restoring);
            if (remote) _pendingConnections.Add(request.ClientNetworkId);
        }

        public static bool AllowsFreshPlayers(MatchPhase phase)
            => phase == MatchPhase.WaitingForPlayers || phase == MatchPhase.Countdown;

        // Between a trip's last countdown second and the party standing in the next scene (the old scene's match object is
        // gone mid-load, so the host's own record of the trip counts too).
        private static bool OpenWorldTripRefusesJoins(MatchStateNetwork match)
        {
            if (!HangoutSession.World) return false;
            bool live = match != null && match.IsSpawned;
            var trip = live ? match.WorldTrip.Value : WorldTripState.Idle;
            bool loading = HangoutSession.Trip.active || !live;
            return WorldTripRules.RefusesJoins(trip.stage, trip.secondsLeft, loading);
        }

        private void HandleClientConnected(ulong clientId)
        {
            if (NetworkManager.Singleton != null && clientId == NetworkManager.Singleton.LocalClientId)
            { _everConnected = true; }
            _pendingConnections.Remove(clientId);
            LogStatus($"Client {clientId} connected.");
            WriteTelemetry($"CLIENT_CONNECTED clientId={clientId} isServer={NetworkManager.Singleton.IsServer} isClient={NetworkManager.Singleton.IsClient}");
            if (NetworkManager.Singleton.IsServer) MatchStateNetwork.Instance?.IssueLobbyProofServer(clientId);

            if (NetworkManager.Singleton != null &&
                NetworkManager.Singleton.IsServer &&
                clientId == NetworkManager.Singleton.LocalClientId)
            {
                string targetScene = string.IsNullOrWhiteSpace(selectedGameplayScene) ? GameConfig.DefaultGameplayScene : selectedGameplayScene;
                if (SceneManager.GetActiveScene().name != targetScene)
                {
                    LogStatus($"Host loading gameplay scene '{targetScene}'...");
                    ProjectHollywood.UI.LoadingScreen.Show();
                    NetworkManager.Singleton.SceneManager.LoadScene(targetScene, LoadSceneMode.Single);
                }
            }
        }

        private void HandleClientDisconnected(ulong clientId)
        {
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer) { CaptureServerDeparture(clientId); CheckDepartedLobbyMember(clientId); }
            _pendingConnections.Remove(clientId);
            MatchStateNetwork.Instance?.CancelBotJoinServer(clientId);
            if (NetworkManager.Singleton == null) return;

            string reason = NetworkManager.Singleton.DisconnectReason;
            WriteTelemetry($"CLIENT_DISCONNECTED clientId={clientId} reason={reason}");

            if (!NetworkManager.Singleton.IsServer && clientId == NetworkManager.Singleton.LocalClientId)
            {
                // The host's own words, or a plain line for a dropped link (never Netcode's transport report).
                LogStatus(NetDisconnectRules.PlayerFacingDisconnect(reason));
                HandleOwnerConnectionLost(reason);

                // Not on the way out of the game: the goodbye's own disconnect lands here too (SessionController.Quit).
                if (!IsQuitting && SceneManager.GetActiveScene().name != "MainMenu")
                {
                    SceneManager.LoadScene("MainMenu");
                }
            }
            else if (NetworkManager.Singleton.IsServer)
            {
                LogStatus($"Client {clientId} left the session.");
            }
        }

        /// <summary>The hosting request's co-op mode, captured by MatchStateNetwork when its scene spawns.</summary>
        public bool HostAiHunter { get; private set; }

        /// <param name="hangout">Host a HANGOUT (HangoutRules) instead of a match.</param>
        /// <param name="aiHunter">In a match, reserve AI Diddy and cast every human as a Survivor.</param>
        public async Task<SessionResult> StartLocalHostAsync(string address, ushort port, string gameplayScene, bool hangout = false, bool aiHunter = false)
        {
            if (!BeginSessionOperation()) return SessionResult.Fail("A connection operation is already active.");
            try
            {
                PrepareNewHost();
                PrepareConnectionPayload();
                selectedGameplayScene = string.IsNullOrWhiteSpace(gameplayScene) ? GameConfig.DefaultGameplayScene : gameplayScene;
                ActiveService = _localService;
                HangoutSession.Hosting = hangout;
                HangoutSession.World = hangout && selectedGameplayScene == HangoutWorldLayout.Scene;
                HostAiHunter = aiHunter && !hangout;
    
                LogStatus($"Starting {(hangout ? "LAN hangout" : "Local Host")} on {address}:{port} -> {selectedGameplayScene}...");
                var result = await _localService.HostSessionAsync(address, port, config != null ? config.maxPlayers : 5);
                if (!result.success) HangoutSession.Hosting = HangoutSession.World = false;
                LogStatus(result.success ? $"Hosting at {result.joinCodeOrEndpoint}" : result.errorMessage);
                WriteTelemetry($"HOST_START success={result.success} endpoint={result.joinCodeOrEndpoint} error={result.errorMessage}");
                return result;
            
            }
            catch (Exception ex) { LogStatus("Connection failed: " + ex.Message); return SessionResult.Fail(ex.Message); }
            finally { IsSessionBusy = false; }
        }

        public async Task<SessionResult> JoinLocalAsync(string address, ushort port)
        {
            if (!BeginSessionOperation()) return SessionResult.Fail("A connection operation is already active.");
            try
            {
                RememberJoin(SessionMode.LocalDirect, address, port);
                PrepareConnectionPayload();
                ActiveService = _localService;
    
                LogStatus($"Connecting to {address}:{port}...");
                var result = await _localService.JoinSessionAsync(address, port);
                LogStatus(result.success ? $"Connecting to {result.joinCodeOrEndpoint}..." : result.errorMessage);
                WriteTelemetry($"CLIENT_JOIN_START success={result.success} endpoint={result.joinCodeOrEndpoint} error={result.errorMessage}");
                return result;
            
            }
            catch (Exception ex) { LogStatus("Connection failed: " + ex.Message); return SessionResult.Fail(ex.Message); }
            finally { IsSessionBusy = false; }
        }

        /// <param name="hangout">Host a friends-only HANGOUT (HangoutRules): a private session, joined by code.</param>
        public async Task<SessionResult> StartRelayHostAsync(string gameplayScene, bool hangout = false, bool aiHunter = false)
        {
            if (InternetPlayRefused(out var refused)) return refused;   // a modified copy, when the owner restricts it
            if (!BeginSessionOperation()) return SessionResult.Fail("A connection operation is already active.");
            try { return await StartRelayHostCoreAsync(gameplayScene, hangout, aiHunter); }
            catch (Exception ex) { LogStatus("Connection failed: " + ex.Message); return SessionResult.Fail(ex.Message); }
            finally { IsSessionBusy = false; }
        }

        // Also used by Quick Play while it holds the connection lock across search, joins and fallback hosting.
        private async Task<SessionResult> StartRelayHostCoreAsync(string gameplayScene, bool hangout, bool aiHunter, CancellationToken cancellation = default)
        {
            cancellation.ThrowIfCancellationRequested();
            PrepareNewHost();
            PrepareConnectionPayload();
            selectedGameplayScene = string.IsNullOrWhiteSpace(gameplayScene) ? GameConfig.DefaultGameplayScene : gameplayScene;
            ActiveService = _mpsService;
            HangoutSession.Hosting = hangout;
            HangoutSession.World = hangout && selectedGameplayScene == HangoutWorldLayout.Scene;
            HostAiHunter = aiHunter && !hangout;

            LogStatus(hangout ? "Opening a private hangout via Unity Multiplayer Services..." : "Creating Relay Session via Unity Multiplayer Services...");
            var result = await _mpsService.HostSessionAsync(string.Empty, 0, (config != null ? config.maxPlayers : 5) - (HostAiHunter ? 1 : 0));
            cancellation.ThrowIfCancellationRequested();
            if (!result.success) HangoutSession.Hosting = HangoutSession.World = false;
            LogStatus(result.success ? $"Relay Join Code: {result.joinCodeOrEndpoint}" : result.errorMessage);
            WriteTelemetry($"RELAY_HOST_START success={result.success} code={result.joinCodeOrEndpoint} error={result.errorMessage}");
            return result;
        }

        public async Task<SessionResult> JoinRelayByCodeAsync(string joinCode)
        {
            if (InternetPlayRefused(out var refused)) return refused;   // a modified copy, when the owner restricts it
            if (!BeginSessionOperation()) return SessionResult.Fail("A connection operation is already active.");
            try
            {
                RememberJoin(SessionMode.MultiplayerRelay, joinCode, 0);
                PrepareConnectionPayload();
                ActiveService = _mpsService;
    
                LogStatus($"Joining Relay Session with code '{joinCode}'...");
                var result = await _mpsService.JoinSessionAsync(joinCode, 0);
                LogStatus(result.success ? $"Joined Relay code {result.joinCodeOrEndpoint}" : result.errorMessage);
                WriteTelemetry($"RELAY_JOIN_START success={result.success} code={result.joinCodeOrEndpoint} error={result.errorMessage}");
                return result;
            
            }
            catch (Exception ex) { LogStatus("Connection failed: " + ex.Message); return SessionResult.Fail(ex.Message); }
            finally { IsSessionBusy = false; }
        }

        public async void LeaveSessionAndReturnToMenu()
        {
            if (_leavingSession) return;
            _leavingSession = true; bool alreadyBusy = IsSessionBusy; IsSessionBusy = true;
            bool cancelledSearch = IsFindingMatch;
            _quickPlayCancellation?.Cancel();
            try
            {
                var local = SayGoodbye();   // guests hear "host ended"; a guest leaves on purpose (SessionController.Quit)
                // Leaving on purpose forgets where you were: the internet lobby's id is dropped by the leave below, so a
                // RECONNECT button left on the menu could only fail ("No internet session..."), and on a LAN it would
                // walk a player who just chose to leave back into the host they left.
                _lastJoinAddress = null;
                LogStatus("Leaving session...");
                double leaveDeadline = Time.realtimeSinceStartupAsDouble + 1.5;
                while (AwaitingLeaveConfirmation(local) && Time.realtimeSinceStartupAsDouble < leaveDeadline) await Task.Yield();
                await Task.Delay(150);
                if (ActiveService != null)
                {
                    await ActiveService.LeaveSessionAsync();
                }
                else if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
                {
                    NetworkManager.Singleton.Shutdown();
                }
                if (cancelledSearch) LogStatus("Match search cancelled.");

                if (!IsQuitting && SceneManager.GetActiveScene().name != "MainMenu")
                {
                    SceneManager.LoadScene("MainMenu");
                }
            
            }
            catch (Exception ex)
            {
                NetworkManager.Singleton?.Shutdown(); LogStatus("Session closed: " + ex.Message);
                // The pause menu has already closed and the session is gone: a failed goodbye must still end at the menu,
                // not leave the player standing in a match scene with no session behind it.
                if (!IsQuitting && SceneManager.GetActiveScene().name != "MainMenu") SceneManager.LoadScene("MainMenu");
            }
            finally { _leavingSession = false; if (!alreadyBusy) IsSessionBusy = false; }
        }

        private bool _leavingSession;

        private void PrepareConnectionPayload()
        {
            if (NetworkManager.Singleton == null) return;
            _pendingConnections.Clear();
            BindNetworkCallbacks();

            if (_ticket == null) _ticket = JoinTicket.Create(localPlayerName, preferredRole);
            _ticket.name = JoinTicket.CleanName(localPlayerName); _ticket.role = (int)preferredRole;
            _ticket.autoReady = IsCommandLineSession && !Array.Exists(Environment.GetCommandLineArgs(), a => a == "-manualReady");
            NetworkManager.Singleton.NetworkConfig.ConnectionData = _ticket.Encode();
        }

        public static void DecodeConnectionPayload(byte[] data, out string playerName, out PlayerRole preferred)
        {
            playerName = "Player";
            preferred = PlayerRole.None;
            if (data == null || data.Length == 0) return;
            if (JoinTicket.TryDecode(data, out var ticket, out _))
            { playerName = ticket.name; preferred = (PlayerRole)ticket.role; return; }

            try
            {
                string raw = Encoding.UTF8.GetString(data);
                string[] parts = raw.Split('|');
                if (parts.Length > 0 && !string.IsNullOrWhiteSpace(parts[0]))
                {
                    playerName = parts[0].Trim();
                }
                if (parts.Length > 1 && int.TryParse(parts[1], out int roleInt))
                {
                    preferred = (PlayerRole)roleInt;
                }
            }
            catch
            {
                // Ignore malformed payload
            }
        }

        public void LogStatus(string message)
        {
            LastStatusMessage = message;
            Debug.Log($"[SessionController] {message}");
            OnStatusChanged?.Invoke(message);
        }

        public void WriteTelemetry(string line)
        {
            if (string.IsNullOrWhiteSpace(_telemetryFilePath)) return;
            try
            {
                File.AppendAllText(_telemetryFilePath, $"{DateTime.UtcNow:O} {line}{Environment.NewLine}");
            }
            catch
            {
                // Ignore file contention
            }
        }

        private int _simRttMs;
        private int _simLossPct;
        private string _profile1080pDir;

        private void ParseCommandLineArgs()
        {
            string[] args = Environment.GetCommandLineArgs();
            if (args == null || args.Length <= 1) return;

            bool autoHost = false;
            bool autoClient = false;
            string ip = config != null ? config.defaultAddress : "127.0.0.1";
            ushort port = config != null ? config.defaultPort : (ushort)7777;
            string targetScene = config != null ? config.defaultGameplayScene : GameConfig.DefaultGameplayScene;

            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i];
                if (string.Equals(arg, "-autoHost", StringComparison.OrdinalIgnoreCase))
                {
                    autoHost = true;
                }
                else if (string.Equals(arg, "-autoClient", StringComparison.OrdinalIgnoreCase))
                {
                    autoClient = true;
                }
                else if (string.Equals(arg, "-verifyAllMechanics", StringComparison.OrdinalIgnoreCase))
                {
                    VerifyAllMechanics = true;
                    IsAutomatedSmokeRun = true;
                }
                else if (string.Equals(arg, "-simLatencyMs", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    int.TryParse(args[++i], out _simRttMs);
                }
                else if (string.Equals(arg, "-simLossPct", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    int.TryParse(args[++i], out _simLossPct);
                }
                else if (string.Equals(arg, "-profile1080p", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    _profile1080pDir = args[++i];
                    IsAutomatedSmokeRun = true;
                }
                else if (string.Equals(arg, "-ip", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    ip = args[++i];
                }
                else if (string.Equals(arg, "-port", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    if (ushort.TryParse(args[++i], out ushort p)) port = p;
                }
                else if (string.Equals(arg, "-scene", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    targetScene = args[++i];
                }
                else if (string.Equals(arg, "-name", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    localPlayerName = args[++i];
                }
                else if (string.Equals(arg, "-role", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    if (Enum.TryParse(args[++i], true, out PlayerRole r)) preferredRole = r;
                }
                else if (string.Equals(arg, "-telemetry", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    _telemetryFilePath = args[++i];
                }
                else if (string.Equals(arg, "-smokeSeconds", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    if (float.TryParse(args[++i], out float secs))
                    {
                        IsAutomatedSmokeRun = true;
                        SmokeAutoExitSeconds = secs;
                    }
                }
            }

            if (!string.IsNullOrWhiteSpace(_profile1080pDir))
            {
                _cliHandled = true;
                StartCoroutine(Run1080pProfileAndScreenshotsRoutine(_profile1080pDir));
                return;
            }

            if (autoHost || autoClient)
            {
                IsCommandLineSession = true;
                _cliHandled = true;
                StartCoroutine(ExecuteCliRoutine(autoHost, ip, port, targetScene));
            }
        }

        private void ApplyTransportLatencySimulationIfConfigured()
        {
            if (_simRttMs <= 0 && _simLossPct <= 0) return;
            if (NetworkManager.Singleton == null) return;
            var utp = NetworkManager.Singleton.GetComponent<UnityTransport>();
            if (utp == null) return;

            int oneWayDelay = Mathf.Max(0, _simRttMs / 2);
            int jitter = Mathf.Clamp(_simRttMs / 10, 0, 25);
            int dropRate = Mathf.Clamp(_simLossPct, 0, 50);
            utp.SetDebugSimulatorParameters(oneWayDelay, jitter, dropRate);
            WriteTelemetry($"VERIFY_P8_LATENCY_SIM rttMs={_simRttMs} oneWayMs={oneWayDelay} jitterMs={jitter} dropRatePct={dropRate}");
        }

        private IEnumerator ExecuteCliRoutine(bool isHost, string ip, ushort port, string targetScene)
        {
            ApplyTransportLatencySimulationIfConfigured();

            // Verify P5 unlinked UGS graceful fallback first if requested
            if (VerifyAllMechanics && isHost)
            {
                var relayCheckTask = _mpsService.HostSessionAsync(string.Empty, 0, 5);
                while (!relayCheckTask.IsCompleted) yield return null;
                var relayRes = relayCheckTask.Result;
                WriteTelemetry($"VERIFY_P5_MPS_CHECK success={relayRes.success} msg={relayRes.errorMessage}");
                WriteTelemetry($"VERIFY_P5_CAPACITY maxPlayers={(config != null ? config.maxPlayers : 5)} hunterCount={(config != null ? config.hunterCount : 1)}");
            }

            yield return new WaitForSeconds(0.2f);
            if (isHost)
            {
                _ = StartLocalHostAsync(ip, port, targetScene);
            }
            else
            {
                yield return new WaitForSeconds(1.1f);
                _ = JoinLocalAsync(ip, port);
            }

            if (VerifyAllMechanics && isHost)
            {
                yield return StartCoroutine(RunServerMechanicsVerificationSuite());
            }

            if (IsAutomatedSmokeRun && SmokeAutoExitSeconds > 0f)
            {
                yield return new WaitForSeconds(SmokeAutoExitSeconds);
                WriteTelemetry("SMOKE_RUN_COMPLETE quitting=true");
                Application.Quit();
            }
        }

        private IEnumerator RunServerMechanicsVerificationSuite()
        {
            float timeout = 12f;
            while (timeout > 0f && (MatchStateNetwork.Instance == null || MatchStateNetwork.Instance.Phase.Value != MatchPhase.Playing))
            {
                timeout -= Time.deltaTime;
                yield return null;
            }

            if (MatchStateNetwork.Instance == null || MatchStateNetwork.Instance.Phase.Value != MatchPhase.Playing)
            {
                WriteTelemetry("VERIFY_ERROR Match did not reach Playing phase in time.");
                yield break;
            }

            yield return new WaitForSeconds(0.25f);

            var doors = FindObjectsByType<DoorInteractable>(FindObjectsSortMode.None);
            var hidingSpots = FindObjectsByType<HidingSpotInteractable>(FindObjectsSortMode.None);
            var vaults = FindObjectsByType<VaultObstacle>(FindObjectsSortMode.None);
            var pickups = FindObjectsByType<WorldItemPickup>(FindObjectsSortMode.None);
            var players = FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None);

            WriteTelemetry($"VERIFY_P3_SCENE scene={SceneManager.GetActiveScene().name} doors={doors.Length} hidingSpots={hidingSpots.Length} vaults={vaults.Length} pickups={pickups.Length} players={players.Length}");

            NetworkPlayerCharacter hunter = null;
            NetworkPlayerCharacter survivor = null;
            for (int i = 0; i < players.Length; i++)
            {
                if (players[i].Role.Value == PlayerRole.Hunter) hunter = players[i];
                else if (players[i].Role.Value == PlayerRole.Survivor) survivor = players[i];
            }

            if (hunter == null || survivor == null)
            {
                WriteTelemetry("VERIFY_ERROR Missing hunter or survivor character.");
                yield break;
            }

            // 1. Door Toggle + Flashlight Toggle Test (P4)
            survivor.ToggleFlashlightServerRpc();
            bool flOn = survivor.IsFlashlightOn.Value;
            survivor.ToggleFlashlightServerRpc();
            bool flOff = !survivor.IsFlashlightOn.Value;
            if (doors.Length > 0)
            {
                var door = doors[0];
                survivor.TeleportServer(door.transform.position - door.transform.forward * 1.2f, 0f);
                door.InteractServer(survivor);
                bool opened = door.IsOpen.Value;
                door.InteractServer(survivor);
                bool closedAgain = !door.IsOpen.Value;
                WriteTelemetry($"VERIFY_P4_DOOR opened={opened} closedAgain={closedAgain} flashlightToggled={(flOn && flOff)}");
            }

            // 2. Hiding Spot + Occupant Bug-Fix + Invulnerability While Hidden (P4)
            if (hidingSpots.Length > 0)
            {
                var spot = hidingSpots[0];
                survivor.TeleportServer(spot.transform.position + spot.transform.forward * 1.1f, 0f);
                spot.InteractServer(survivor);
                bool enteredHide = spot.IsOccupied.Value && survivor.IsHidden.Value && spot.OccupantClientId.Value == survivor.OwnerClientId;

                hunter.TeleportServer(spot.transform.position + spot.transform.forward * 1.1f, 0f);
                bool hunterCanInteract = spot.CanInteract(hunter);
                spot.InteractServer(hunter);
                bool stillOccupiedAfterHunterInteract = spot.IsOccupied.Value && survivor.IsHidden.Value;

                hunter.PerformPrimaryAttackServer();
                int hpWhileHidden = survivor.Health.Value;

                spot.InteractServer(survivor);
                bool exitedHide = !spot.IsOccupied.Value && !survivor.IsHidden.Value && spot.OccupantClientId.Value == HidingSpotInteractable.NoOccupantId;
                WriteTelemetry($"VERIFY_P4_HIDING entered={enteredHide} hunterBlocked={(!hunterCanInteract && stillOccupiedAfterHunterInteract)} hpWhileHidden={hpWhileHidden} exited={exitedHide}");
            }

            // 3. Invalid Role Request Rejection + Atomic Pickup Race (P8)
            int survivorOilBefore = survivor.BabyOilCount.Value;
            survivor.PerformThrowBabyOilServer();
            survivor.RequestCloakAbilityServerRpc();
            bool invalidSurvivorActionsBlocked = !survivor.IsCloaked.Value && survivor.BabyOilCount.Value == survivorOilBefore;

            WorldItemPickup medkitPickup = null;
            for (int i = 0; i < pickups.Length; i++)
            {
                if (pickups[i].itemType == PickupItemType.Medkit && pickups[i].IsAvailable.Value)
                {
                    medkitPickup = pickups[i];
                    break;
                }
            }

            bool firstPickupSuccess = false;
            bool secondRacePickupBlocked = false;
            if (medkitPickup != null)
            {
                survivor.TeleportServer(medkitPickup.transform.position, 0f);
                medkitPickup.InteractServer(survivor);
                firstPickupSuccess = !medkitPickup.IsAvailable.Value;
                int countAfterFirst = survivor.MedkitCount.Value;
                medkitPickup.InteractServer(survivor);
                secondRacePickupBlocked = (survivor.MedkitCount.Value == countAfterFirst);
            }
            WriteTelemetry($"VERIFY_P8_RACES_AND_VALIDATION invalidRoleBlocked={invalidSurvivorActionsBlocked} atomicPickupFirst={firstPickupSuccess} atomicPickupSecondBlocked={secondRacePickupBlocked}");

            // 4. Baby Oil Pickup Cap (3) + Throw + 20s Survivor Slow (P6)
            hunter.TryCollectItemServer(PickupItemType.BabyOil);
            hunter.TryCollectItemServer(PickupItemType.BabyOil);
            hunter.TryCollectItemServer(PickupItemType.BabyOil);
            bool fourthRejected = !hunter.TryCollectItemServer(PickupItemType.BabyOil);
            int oilAtCap = hunter.BabyOilCount.Value;

            BabyOilProjectile.ApplySplashSlowServer(survivor.transform.position, 3.0f, 20.0f);
            bool survivorSlowed = survivor.IsOilSlowed.Value && survivor.OilSlowRemaining.Value > 19.0f;
            WriteTelemetry($"VERIFY_P6_BABYOIL capCount={oilAtCap} fourthRejected={fourthRejected} survivorSlowed={survivorSlowed} slowTimer={survivor.OilSlowRemaining.Value:0.1}");

            // 5. Baseball Bat Pickup (2 hits) + 8s Hunter Stun + Durability Depletion (P6)
            bool batCollected = survivor.TryCollectItemServer(PickupItemType.BaseballBat);
            int initialBatDurability = survivor.BatDurability.Value;
            survivor.TeleportServer(hunter.transform.position - hunter.transform.forward * 1.2f, hunter.transform.eulerAngles.y);
            survivor.PerformPrimaryAttackServer();
            bool hunterStunned = hunter.IsStunned.Value && hunter.StunRemaining.Value > 7.5f;
            int batAfterHit1 = survivor.BatDurability.Value;

            yield return new WaitForSeconds(0.95f);
            survivor.TeleportServer(hunter.transform.position - hunter.transform.forward * 1.2f, hunter.transform.eulerAngles.y);
            survivor.PerformPrimaryAttackServer();
            int batAfterHit2 = survivor.BatDurability.Value;
            hunter.IsStunned.Value = false;
            hunter.StunRemaining.Value = 0f;
            WriteTelemetry($"VERIFY_P6_BAT collected={batCollected} initDur={initialBatDurability} hunterStunned={hunterStunned} durAfter1={batAfterHit1} durAfter2={batAfterHit2}");

            // 6. Vaulting + Reveal (15s) + Cloak (15s) Abilities (P6)
            if (vaults.Length > 0)
            {
                survivor.TeleportServer(vaults[0].transform.position - Vector3.forward * 1.1f, 0f);
                vaults[0].InteractServer(survivor);
            }
            survivor.RequestSeeAbilityServerRpc();
            hunter.RequestCloakAbilityServerRpc();
            WriteTelemetry($"VERIFY_P6_ABILITIES survivorSee={survivor.IsSeeActive.Value} hunterCloak={hunter.IsCloaked.Value}");

            // 7. Hunter Melee Damage (25) + Survivor MedKit Heal (+25) (P4 & P6)
            hunter.IsCloaked.Value = false;
            hunter.TeleportServer(survivor.transform.position - survivor.transform.forward * 1.2f, survivor.transform.eulerAngles.y);
            hunter.PerformPrimaryAttackServer();
            int hpAfter1Hit = survivor.Health.Value;
            survivor.PerformHealServer();
            int hpAfterHeal = survivor.Health.Value;
            int medkitsLeft = survivor.MedkitCount.Value;
            WriteTelemetry($"VERIFY_P4_P6_COMBAT_HEAL hpAfterHit={hpAfter1Hit} hpAfterHeal={hpAfterHeal} medkitsLeft={medkitsLeft}");

            // 8. Multi-Round Progression (Round1 -> Round2 -> Round3) + AI Bot + Elimination + Results + Rematch (P4 & P7)
            var bot = MatchStateNetwork.Instance.SpawnBotSurvivorServer();
            bool botSpawned = bot != null && bot.IsBot.Value && bot.Role.Value == PlayerRole.Survivor;

            MatchStateNetwork.Instance.RequestAdvanceRoundOrEndServerRpc(); // Round1 -> Round2
            RoundStage r2 = MatchStateNetwork.Instance.CurrentRound.Value;
            MatchStateNetwork.Instance.RequestAdvanceRoundOrEndServerRpc(); // Round2 -> Round3
            RoundStage r3 = MatchStateNetwork.Instance.CurrentRound.Value;
            WriteTelemetry($"VERIFY_P7_ROUNDS_AND_BOT botSpawned={botSpawned} advancedToR2={r2} advancedToR3={r3}");

            if (bot != null)
            {
                bot.ApplyDamageServer(100, hunter.OwnerClientId);
            }
            survivor.ApplyDamageServer(25, hunter.OwnerClientId);
            survivor.ApplyDamageServer(25, hunter.OwnerClientId);
            survivor.ApplyDamageServer(25, hunter.OwnerClientId);
            survivor.ApplyDamageServer(25, hunter.OwnerClientId);

            bool survivorDead = !survivor.IsAlive.Value && survivor.Health.Value == 0;
            MatchPhase phaseAfterElim = MatchStateNetwork.Instance.Phase.Value;
            MatchWinReason winReason = MatchStateNetwork.Instance.WinReason.Value;
            WriteTelemetry($"VERIFY_P4_ELIM_RESULTS survivorDead={survivorDead} phase={phaseAfterElim} winReason={winReason}");

            yield return new WaitForSeconds(0.3f);

            // Rematch reset without restarting process
            MatchStateNetwork.Instance.TriggerRematchServer();
            MatchPhase phaseAfterRematch = MatchStateNetwork.Instance.Phase.Value;
            WriteTelemetry($"VERIFY_P4_REMATCH phaseAfterRematch={phaseAfterRematch}");
        }

        private IEnumerator Run1080pProfileAndScreenshotsRoutine(string outputDir)
        {
            Directory.CreateDirectory(outputDir);
            Screen.SetResolution(1920, 1080, FullScreenMode.Windowed);
            Application.targetFrameRate = -1;
            QualitySettings.vSyncCount = 0;

            SceneManager.LoadScene("MainMenu");
            yield return new WaitForSeconds(0.6f);
            yield return StartCoroutine(CaptureFullScreenToPngRoutine(Path.Combine(outputDir, "01_MainMenu_1080p.png")));

            _ = StartLocalHostAsync("127.0.0.1", 7788, "Mansion");
            float wait = 6f;
            while (wait > 0f && SceneManager.GetActiveScene().name != "Mansion")
            {
                wait -= Time.unscaledDeltaTime;
                yield return null;
            }
            yield return new WaitForSeconds(0.5f);

            if (MatchStateNetwork.Instance != null)
            {
                MatchStateNetwork.Instance.SpawnBotSurvivorServer();
                MatchStateNetwork.Instance.BeginPlayingMatchServer();
            }
            yield return new WaitForSeconds(0.4f);

            NetworkPlayerCharacter localPlayer = null;
            var players = FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None);
            for (int i = 0; i < players.Length; i++)
            {
                if (players[i].IsOwner)
                {
                    localPlayer = players[i];
                    break;
                }
            }

            // Capture 1: Ground Floor Grand Foyer looking north toward twin staircases & vault
            if (localPlayer != null) localPlayer.TeleportServer(new Vector3(0f, 0.15f, -13.5f), 0f);
            yield return new WaitForSeconds(0.15f);
            yield return StartCoroutine(CaptureFullScreenToPngRoutine(Path.Combine(outputDir, "02_Mansion_GrandFoyer_1080p.png")));

            // Capture 2: Upper Floor Mezzanine Overlook looking across atrium & chandelier
            if (localPlayer != null) localPlayer.TeleportServer(new Vector3(0f, 5.15f, -12.5f), 0f);
            yield return new WaitForSeconds(0.15f);
            yield return StartCoroutine(CaptureFullScreenToPngRoutine(Path.Combine(outputDir, "03_Mansion_UpperMezzanine_1080p.png")));

            // Capture 3: North Pool Courtyard & Garden
            if (localPlayer != null) localPlayer.TeleportServer(new Vector3(-2.5f, 0.15f, 8.2f), 20f);
            yield return new WaitForSeconds(0.15f);
            yield return StartCoroutine(CaptureFullScreenToPngRoutine(Path.Combine(outputDir, "04_Mansion_PoolCourtyard_1080p.png")));

            // Profile 200 rendered frames at 1920x1080 inside Mansion.unity
            const int sampleFrames = 200;
            float[] frameTimesMs = new float[sampleFrames];
            for (int i = 0; i < sampleFrames; i++)
            {
                yield return null;
                frameTimesMs[i] = Time.unscaledDeltaTime * 1000f;
            }

            Array.Sort(frameTimesMs);
            float sum = 0f;
            for (int i = 0; i < sampleFrames; i++) sum += frameTimesMs[i];
            float avgMs = sum / sampleFrames;
            float medianMs = frameTimesMs[sampleFrames / 2];
            float p95Ms = frameTimesMs[Mathf.Clamp(Mathf.FloorToInt(sampleFrames * 0.95f), 0, sampleFrames - 1)];
            float minMs = frameTimesMs[0];
            float maxMs = frameTimesMs[sampleFrames - 1];
            float avgFps = avgMs > 0.001f ? 1000f / avgMs : 0f;

            var inv = System.Globalization.CultureInfo.InvariantCulture;
            string reportJson =
                "{\n" +
                $"  \"timestampUtc\": \"{DateTime.UtcNow:O}\",\n" +
                $"  \"resolution\": \"1920x1080\",\n" +
                $"  \"scene\": \"{SceneManager.GetActiveScene().name}\",\n" +
                $"  \"cpu\": \"{SystemInfo.processorType} ({SystemInfo.processorCount} threads)\",\n" +
                $"  \"gpu\": \"{SystemInfo.graphicsDeviceName} ({SystemInfo.graphicsMemorySize} MiB VRAM)\",\n" +
                $"  \"ramMiB\": {SystemInfo.systemMemorySize},\n" +
                $"  \"sampleFrames\": {sampleFrames},\n" +
                $"  \"avgFrameTimeMs\": {avgMs.ToString("F2", inv)},\n" +
                $"  \"medianFrameTimeMs\": {medianMs.ToString("F2", inv)},\n" +
                $"  \"p95FrameTimeMs\": {p95Ms.ToString("F2", inv)},\n" +
                $"  \"minFrameTimeMs\": {minMs.ToString("F2", inv)},\n" +
                $"  \"maxFrameTimeMs\": {maxMs.ToString("F2", inv)},\n" +
                $"  \"avgFps\": {avgFps.ToString("F1", inv)}\n" +
                "}\n";

            string reportPath = Path.Combine(outputDir, "..", "performance_1080p_report.json");
            File.WriteAllText(reportPath, reportJson);
            WriteTelemetry($"VERIFY_P8_1080P_PROFILE avgMs={avgMs.ToString("F2", inv)} p95Ms={p95Ms.ToString("F2", inv)} avgFps={avgFps.ToString("F1", inv)}");
            Application.Quit();
        }

        private static IEnumerator CaptureFullScreenToPngRoutine(string filePath)
        {
            yield return new WaitForEndOfFrame();
            Texture2D tex = ScreenCapture.CaptureScreenshotAsTexture();
            if (tex != null)
            {
                byte[] png = tex.EncodeToPNG();
                Destroy(tex);
                File.WriteAllBytes(filePath, png);
            }
        }
    }
}
