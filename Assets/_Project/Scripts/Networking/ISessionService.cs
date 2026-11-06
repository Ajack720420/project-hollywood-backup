using System;
using System.Threading.Tasks;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Multiplayer;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Config;
using UnityEngine;

namespace ProjectHollywood.Networking
{
    public enum SessionMode
    {
        LocalDirect = 0,
        MultiplayerRelay = 1
    }

    [Serializable]
    public struct SessionResult
    {
        public bool success;
        public string joinCodeOrEndpoint;
        public string errorMessage;

        public static SessionResult Ok(string endpointOrCode) => new SessionResult
        {
            success = true,
            joinCodeOrEndpoint = endpointOrCode,
            errorMessage = string.Empty
        };

        public static SessionResult Fail(string error) => new SessionResult
        {
            success = false,
            joinCodeOrEndpoint = string.Empty,
            errorMessage = error
        };
    }

    public interface ISessionService
    {
        SessionMode Mode { get; }
        string CurrentJoinCodeOrEndpoint { get; }
        Task<SessionResult> HostSessionAsync(string address, ushort port, int maxPlayers);
        Task<SessionResult> JoinSessionAsync(string addressOrJoinCode, ushort port);
        Task LeaveSessionAsync();
    }

    /// <summary>
    /// Direct UDP transport session service for local 127.0.0.1 or LAN playtesting.
    /// Does not require Unity Cloud services or internet authentication.
    /// </summary>
    public class LocalDirectSessionService : ISessionService
    {
        public SessionMode Mode => SessionMode.LocalDirect;
        public string CurrentJoinCodeOrEndpoint { get; private set; } = "127.0.0.1:7777";

        public Task<SessionResult> HostSessionAsync(string address, ushort port, int maxPlayers) => Host(address, port, "0.0.0.0");

        /// <summary>Solo play: listens on loopback only, so nothing on the LAN can see or join it and no firewall prompt appears.</summary>
        public Task<SessionResult> HostLoopbackAsync(ushort port) => Host("127.0.0.1", port, "127.0.0.1");

        private Task<SessionResult> Host(string address, ushort port, string listenAddress)
        {
            if (NetworkManager.Singleton == null)
            {
                return Task.FromResult(SessionResult.Fail("NetworkManager.Singleton is missing."));
            }

            var transport = NetworkManager.Singleton.GetComponent<UnityTransport>();
            if (transport == null)
            {
                return Task.FromResult(SessionResult.Fail("UnityTransport component is missing on NetworkManager."));
            }

            string bindAddress = string.IsNullOrWhiteSpace(address) ? "127.0.0.1" : address.Trim();
            ushort bindPort = port == 0 ? (ushort)7777 : port;
            transport.SetConnectionData(true, bindAddress, bindPort, listenAddress);

            bool started = NetworkManager.Singleton.StartHost();
            if (!started)
            {
                return Task.FromResult(SessionResult.Fail($"Failed to bind Host on {bindAddress}:{bindPort}. Is another host already using that port?"));
            }

            CurrentJoinCodeOrEndpoint = $"{bindAddress}:{bindPort}";
            return Task.FromResult(SessionResult.Ok(CurrentJoinCodeOrEndpoint));
        }

        public Task<SessionResult> JoinSessionAsync(string addressOrJoinCode, ushort port)
        {
            if (NetworkManager.Singleton == null)
            {
                return Task.FromResult(SessionResult.Fail("NetworkManager.Singleton is missing."));
            }

            var transport = NetworkManager.Singleton.GetComponent<UnityTransport>();
            if (transport == null)
            {
                return Task.FromResult(SessionResult.Fail("UnityTransport component is missing on NetworkManager."));
            }

            string targetIp = string.IsNullOrWhiteSpace(addressOrJoinCode) ? "127.0.0.1" : addressOrJoinCode.Trim();
            ushort targetPort = port == 0 ? (ushort)7777 : port;

            // Allow "127.0.0.1:7777" syntax in the address field
            if (targetIp.Contains(":"))
            {
                string[] parts = targetIp.Split(':');
                targetIp = parts[0];
                if (parts.Length > 1 && ushort.TryParse(parts[1], out ushort parsedPort))
                {
                    targetPort = parsedPort;
                }
            }

            transport.SetConnectionData(true, targetIp, targetPort);
            bool started = NetworkManager.Singleton.StartClient();
            if (!started)
            {
                return Task.FromResult(SessionResult.Fail($"Failed to start Client connecting to {targetIp}:{targetPort}."));
            }

            CurrentJoinCodeOrEndpoint = $"{targetIp}:{targetPort}";
            return Task.FromResult(SessionResult.Ok(CurrentJoinCodeOrEndpoint));
        }

        public Task LeaveSessionAsync()
        {
            if (NetworkManager.Singleton != null &&
                (NetworkManager.Singleton.IsListening || NetworkManager.Singleton.IsClient || NetworkManager.Singleton.IsServer))
            {
                NetworkManager.Singleton.Shutdown();
            }
            CurrentJoinCodeOrEndpoint = string.Empty;
            return Task.CompletedTask;
        }
    }

    /// <summary>
    /// Unity Multiplayer Services (MPS) + Relay session service supporting internet join codes.
    /// Isolates external UGS project configuration and authentication cleanly so local direct mode
    /// always remains available if Unity Cloud Project ID is unlinked.
    /// </summary>
    public partial class MpsSessionService : ISessionService
    {
        private readonly Func<string> _cloudProjectIdProvider;

        public MpsSessionService() : this(() => Application.cloudProjectId) { }

        public MpsSessionService(Func<string> cloudProjectIdProvider)
        {
            _cloudProjectIdProvider = cloudProjectIdProvider ??
                throw new ArgumentNullException(nameof(cloudProjectIdProvider));
        }

        public SessionMode Mode => SessionMode.MultiplayerRelay;
        public string CurrentJoinCodeOrEndpoint { get; private set; } = string.Empty;

        private ISession _activeSession;

        private async Task<SessionResult> EnsureServicesInitializedAsync()
        {
            try
            {
                if (string.IsNullOrWhiteSpace(_cloudProjectIdProvider()))
                {
                    return SessionResult.Fail(
                        "Unity Cloud Project ID is not linked in ProjectSettings. " +
                        "Link a Unity Gaming Services project with Relay & Multiplayer Services enabled, or use Local Direct IP mode (127.0.0.1:7777).");
                }

                if (UnityServices.State != ServicesInitializationState.Initialized)
                {
                    var options = new InitializationOptions();
                    // Support multiple local processes signing into distinct anonymous profiles
                    options.SetProfile(ProcessProfile());
                    await UnityServices.InitializeAsync(options);
                }

                if (!AuthenticationService.Instance.IsSignedIn)
                {
                    await AuthenticationService.Instance.SignInAnonymouslyAsync();
                }

                return SessionResult.Ok("Initialized");
            }
            catch (Exception ex)
            {
                return SessionResult.Fail($"Unity Gaming Services initialization failed: {ex.Message}");
            }
        }

        // "proc_<process id>". If a player build ever can't report its process id (builds differ in what
        // System.Diagnostics supports), going online must not fail over a profile name: use a random one instead.
        private static string ProcessProfile()
        {
            try { return $"proc_{System.Diagnostics.Process.GetCurrentProcess().Id}"; }
            catch (Exception) { return $"proc_r{UnityEngine.Random.Range(0, int.MaxValue)}"; }
        }

        public async Task<SessionResult> HostSessionAsync(string address, ushort port, int maxPlayers)
        {
            int operation = _lifecycleGeneration;
            var init = await EnsureServicesInitializedAsync();
            if (!init.success)
            {
                return init;
            }
            if (operation != _lifecycleGeneration) return SessionResult.Fail("Connection cancelled.");

            try
            {
                int capacity = Mathf.Clamp(maxPlayers, 2, 5);
                var sessionOptions = new SessionOptions
                {
                    // A hangout is friends-only: private sessions never show up in searches or Quick Join, only by code.
                    Name = HangoutSession.Hosting ? HangoutRules.SessionName(JoinTicket.CleanName(SessionController.Instance != null ? SessionController.Instance.localPlayerName : "Host"))
                        : "Freak Off: The Game · " + JoinTicket.CleanName(SessionController.Instance != null ? SessionController.Instance.localPlayerName : "Host"),
                    MaxPlayers = capacity,
                    IsPrivate = HangoutRules.PrivateSession(HangoutSession.Hosting),
                    IsLocked = false,
                    SessionProperties = new System.Collections.Generic.Dictionary<string, SessionProperty>
                    {
                        ["protocol"] = new SessionProperty(NetBuildIdentity.CompatibilityKey, VisibilityPropertyOptions.Public, PropertyIndex.String1),
                        ["phase"] = new SessionProperty("lobby", VisibilityPropertyOptions.Public, PropertyIndex.String2),
                        ["aiHunter"] = new SessionProperty(SessionController.Instance != null && SessionController.Instance.HostAiHunter ? "true" : "false", VisibilityPropertyOptions.Public),
                        ["map"] = new SessionProperty(SessionController.Instance != null ? SessionController.Instance.selectedGameplayScene : GameConfig.DefaultGameplayScene)
                    }
                }.WithRelayNetwork();

                var hostSession = await MultiplayerService.Instance.CreateSessionAsync(sessionOptions);
                if (operation != _lifecycleGeneration) { await hostSession.LeaveAsync(); return SessionResult.Fail("Connection cancelled."); }
                _activeSession = hostSession;
                CurrentJoinCodeOrEndpoint = hostSession.Code ?? string.Empty;

                if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsHost)
                    throw new InvalidOperationException("MPS did not start its host network connection. Check the session network configuration.");

                return SessionResult.Ok(CurrentJoinCodeOrEndpoint);
            }
            catch (Exception ex)
            {
                await LeaveSessionAsync();
                return SessionResult.Fail($"Relay Host Session creation failed: {ex.Message}");
            }
        }

        public async Task<SessionResult> JoinSessionAsync(string addressOrJoinCode, ushort port)
        {
            int operation = _lifecycleGeneration;
            if (string.IsNullOrWhiteSpace(addressOrJoinCode))
            {
                return SessionResult.Fail("Please enter a valid Relay Join Code.");
            }

            var init = await EnsureServicesInitializedAsync();
            if (!init.success)
            {
                return init;
            }
            if (operation != _lifecycleGeneration) return SessionResult.Fail("Connection cancelled.");

            try
            {
                string code = addressOrJoinCode.Trim().ToUpperInvariant();
                ForgetLobbyProof();
                var joined = await MultiplayerService.Instance.JoinSessionByCodeAsync(code);
                if (operation != _lifecycleGeneration) { await joined.LeaveAsync(); return SessionResult.Fail("Connection cancelled."); }
                _activeSession = joined;
                _reconnectSessionId = joined.Id;
                CurrentJoinCodeOrEndpoint = code;

                if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsClient)
                    throw new InvalidOperationException("MPS did not start its client network connection. Check the session network configuration.");

                WriteLobbyProofInBackground(); // the host's proof may have arrived while MPS waited for the connection
                return SessionResult.Ok(CurrentJoinCodeOrEndpoint);
            }
            catch (Exception ex)
            {
                await LeaveSessionAsync();
                return SessionResult.Fail($"Failed to join Relay session with code '{addressOrJoinCode}': {ex.Message}");
            }
        }

        public Task LeaveSessionAsync() => LeaveSessionAsync(false);

        /// <summary>
        /// keepReconnectTarget: give up the lobby slot but remember the session id, so a later RECONNECT
        /// (ReconnectAsync) can join the same lobby again.
        /// </summary>
        public async Task LeaveSessionAsync(bool keepReconnectTarget)
        {
            _lifecycleGeneration++;
            ForgetLobbyProof();
            _reconnectSessionId = keepReconnectTarget ? _activeSession?.Id ?? _reconnectSessionId : null;
            try
            {
                if (_activeSession != null)
                {
                    await _activeSession.LeaveAsync();
                    _activeSession = null;
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[MpsSessionService] Exception leaving session: {ex.Message}");
            }

            _activeSession = null;
            if (NetworkManager.Singleton != null &&
                (NetworkManager.Singleton.IsListening || NetworkManager.Singleton.IsClient || NetworkManager.Singleton.IsServer))
            {
                NetworkManager.Singleton.Shutdown();
            }
            CurrentJoinCodeOrEndpoint = string.Empty;
        }
    }
}
