using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using ProjectHollywood.Player;
using Unity.Netcode;
using UnityEngine;

namespace ProjectHollywood.Networking
{
    public partial class SessionController
    {
        private JoinTicket _ticket;
        private readonly RecoveryLedger _recovery = new RecoveryLedger();
        private readonly Dictionary<ulong, JoinTicket> _admitted = new Dictionary<ulong, JoinTicket>();
        private readonly Dictionary<ulong, RecoverablePlayerState> _recoveryCache = new Dictionary<ulong, RecoverablePlayerState>();
        private readonly HashSet<ulong> _voluntaryDepartures = new HashSet<ulong>();
        private readonly HashSet<string> _restoringPeers = new HashSet<string>();
        private readonly Dictionary<string, NetworkPlayerCharacter> _recoveryProxies = new Dictionary<string, NetworkPlayerCharacter>();
        private bool _intentionalLeave, _hostEndedSession, _everConnected, _reconnecting;
        private bool _voluntaryLeaveConfirmed;
        public void ConfirmVoluntaryLeave() => _voluntaryLeaveConfirmed = true;
        private SessionMode _lastJoinMode;
        private string _lastJoinAddress;
        private ushort _lastJoinPort;
        private int _connectionGeneration;
        private double _nextRecoveryPrune;
        public bool IsSessionBusy { get; private set; }
        public bool IsReconnecting => _reconnecting;
        public bool IsCommandLineSession { get; private set; }
        public bool CanRetryConnection => !IsSessionBusy && !_reconnecting && !_hostEndedSession && !string.IsNullOrEmpty(_lastJoinAddress)
            && (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsListening);
        public int RecoveryReservations => _recovery.Count;
        public ConnectionDiagnostics Diagnostics { get; private set; }

        private void InitializeOnlineSystems()
        {
            _ticket = JoinTicket.Create(localPlayerName, preferredRole);
            Diagnostics = gameObject.AddComponent<ConnectionDiagnostics>();
            VoiceChatDirector.Attach(gameObject);
            ProjectHollywood.Platform.PlatformPresenceDirector.Attach(gameObject);
            ProjectHollywood.Platform.PlatformInviteDirector.Attach(gameObject);
        }

        private bool BeginSessionOperation()
        {
            if (_leavingSession || IsSessionBusy || (NetworkManager.Singleton != null
                && (NetworkManager.Singleton.IsListening || NetworkManager.Singleton.ShutdownInProgress)))
            { LogStatus("A connection is already active or being prepared."); return false; }
            // Free edition: never start a session beneath native ad or consent UI (bounded; see PostMatchAds.BlocksSessionStart).
            if (ProjectHollywood.Ads.PostMatchAds.BlocksSessionStart)
            { LogStatus("Finish the privacy choices first."); return false; }
            IsSessionBusy = true;
            HostAiHunter = false;
            // Free edition: a pending between-match ad or menu transition is cancelled before this session can go live.
            ProjectHollywood.Ads.PostMatchAds.SessionStarting();
            ProjectHollywood.Gameplay.SoloMatch.End(); // any new host or join is a multiplayer session unless StartSoloAsync says otherwise
            ProjectHollywood.Gameplay.HangoutSession.Hosting = false; // ...and a match, unless a host call asks for a hangout
            ProjectHollywood.Gameplay.HangoutSession.World = false;   // ...on one map, unless it asks for the open world
            ProjectHollywood.Gameplay.HangoutSession.Trip = default;
            ProjectHollywood.Gameplay.HangoutSession.SpeedRecord = default;
            return true;
        }

        private void PrepareNewHost()
        {
            CancelReconnect(); _intentionalLeave = _hostEndedSession = _everConnected = false;
            _lastJoinAddress = null; EndRecoveryReservations(); _admitted.Clear(); _recoveryCache.Clear();
            _voluntaryDepartures.Clear(); _restoringPeers.Clear();
            _ticket = JoinTicket.Create(localPlayerName, preferredRole);
        }

        private void RememberJoin(SessionMode mode, string address, ushort port)
        {
            if (!_reconnecting) { CancelReconnect(); _hostEndedSession = false; }
            _intentionalLeave = false; _lastJoinMode = mode; _lastJoinAddress = address; _lastJoinPort = port;
        }

        public bool TryGetAdmission(ulong client, out JoinTicket ticket) => _admitted.TryGetValue(client, out ticket);

        private bool ApproveIdentity(NetworkManager.ConnectionApprovalRequest request, out JoinTicket ticket,
            out bool restoring, out string reason)
        {
            restoring = false;
            byte[] payload = request.Payload;
            if (request.ClientNetworkId == NetworkManager.ServerClientId && (payload == null || payload.Length == 0)) payload = _ticket.Encode();
            if (!JoinTicket.TryDecode(payload, out ticket, out reason)) return false;
            foreach (var entry in _admitted)
                if (entry.Key != request.ClientNetworkId && entry.Value.peer == ticket.peer)
                { reason = NetDisconnectRules.AlreadyConnectedReason; return false; }
            if (_recovery.HasPeer(ticket.peer))
            {
                if (!_recovery.CanClaim(ticket, Time.realtimeSinceStartupAsDouble))
                { reason = NetDisconnectRules.CredentialsRejectedReason; return false; }
                restoring = true;
            }
            return true;
        }

        private void RecordAdmission(ulong client, JoinTicket ticket, bool restoring)
        {
            _admitted[client] = ticket;
            if (restoring) _restoringPeers.Add(ticket.peer);
        }

        public void CacheRecoveryState(NetworkPlayerCharacter player)
        {
            if (player == null || player.IsBot.Value || !player.IsServer) return;
            // Every physics tick for every player, so each state is refreshed in place rather than made anew. Refreshing
            // keeps the role preference it already holds.
            if (player.IsRecoveryProxy.Value)
            {
                foreach (var entry in _recovery.Records)
                    if (entry.state.previousClientId == player.SessionClientId) { player.CaptureRecoveryState(entry.state); break; }
                return;
            }
            if (!_recoveryCache.TryGetValue(player.OwnerClientId, out var state)) _recoveryCache[player.OwnerClientId] = state = new RecoverablePlayerState();
            player.CaptureRecoveryState(state);
            if (MatchStateNetwork.Instance != null) state.preference = MatchStateNetwork.Instance.PreferredRoleFor(player.OwnerClientId);
        }

        private void CaptureServerDeparture(ulong client)
        {
            bool voluntary = _voluntaryDepartures.Remove(client);
            if (!_admitted.TryGetValue(client, out var ticket)) return;
            var match = MatchStateNetwork.Instance;
            bool live = match != null && match.IsSpawned;
            _recoveryCache.TryGetValue(client, out var state);
            // The Diddy of a match in play hands the axe to the AI (DiddyStandInRules), whether he quit or dropped: the
            // match no longer ends there, and no empty body stands in his place while the guests clear the map.
            bool standIn = live && match.StandInTakesOverServer(state, _intentionalLeave);
            // A match or its results (NetDisconnectRules.HoldsPlaceForReturn): the dropped guest's place waits for them.
            bool held = live && state != null && NetDisconnectRules.HoldsPlaceForReturn(match.Phase.Value, voluntary, _intentionalLeave);
            if (held)
            {
                _recovery.Capture(ticket, state, Time.realtimeSinceStartupAsDouble);
                if (!standIn)
                {
                    var prefab = NetworkManager.Singleton.NetworkConfig.PlayerPrefab;
                    var proxyObject = Instantiate(prefab, state.position, Quaternion.Euler(0, state.yaw, 0));
                    var proxy = proxyObject.GetComponent<NetworkPlayerCharacter>();
                    proxy.ConfigureRecoveryProxyBeforeSpawn(state);
                    proxyObject.GetComponent<NetworkObject>().Spawn(true);
                    _recoveryProxies[ticket.peer] = proxy;
                }
            }
            if (standIn) match.OrderStandInDiddyServer(client, state, held);
            _restoringPeers.Remove(ticket.peer);
            _admitted.Remove(client); _recoveryCache.Remove(client);
        }

        public void CaptureFinalDeparture(NetworkPlayerCharacter player)
        {
            // Called after releasing a hiding occupant; refresh an existing reservation with
            // the server-validated exit without extending the original reconnect deadline.
            if (!_recovery.ContainsClient(player.OwnerClientId)) return;
            foreach (var entry in _recovery.Records)
                if (entry.state.previousClientId == player.OwnerClientId) { player.CaptureRecoveryState(entry.state); break; }
        }

        public bool HasRecoveryReservation(ulong client) => _recovery.ContainsClient(client);
        public double RecoverySeconds(ulong client)
        {
            foreach (var entry in _recovery.Records)
                if (entry.state.previousClientId == client) return Math.Max(0, entry.expiresAt - Time.realtimeSinceStartupAsDouble);
            return 0;
        }

        public RecoveryReservation ClaimRecovery(NetworkPlayerCharacter player)
        {
            if (!_admitted.TryGetValue(player.OwnerClientId, out var ticket) || !_restoringPeers.Remove(ticket.peer)) return null;
            if (_recoveryProxies.TryGetValue(ticket.peer, out var proxy) && proxy != null) CacheRecoveryState(proxy);
            double now = Time.realtimeSinceStartupAsDouble;
            // A Diddy the AI was filling in for takes over from it: where it has got to, with what it has left.
            if (_recovery.CanClaim(ticket, now) && _recovery.TryGet(ticket.peer, out var held))
                MatchStateNetwork.Instance?.RetireStandInServer(held.state.previousClientId, held.state);
            var result = _recovery.Claim(ticket, now);
            RemoveRecoveryProxy(ticket.peer);
            return result;
        }

        private void RemoveRecoveryProxy(string peer)
        {
            if (_recoveryProxies.TryGetValue(peer, out var proxy) && proxy != null && proxy.IsSpawned)
                proxy.NetworkObject.Despawn(true);
            _recoveryProxies.Remove(peer);
        }

        public void ForgetRecoveryIdentity(ulong client)
        {
            _voluntaryDepartures.Add(client);
            if (_admitted.TryGetValue(client, out var ticket)) _recovery.Remove(ticket.peer);
        }

        public void EndRecoveryReservations()
        {
            var match = MatchStateNetwork.Instance;
            var ids = new List<ulong>();
            foreach (var entry in _recovery.Records) ids.Add(entry.state.previousClientId);
            var peers = new List<string>(_recoveryProxies.Keys);
            _recovery.Clear(); _restoringPeers.Clear();
            foreach (string peer in peers) RemoveRecoveryProxy(peer);
            foreach (ulong id in ids) match?.RemoveDepartedLobbyPlayerServer(id);
        }

        public void MarkHostSessionEnded()
        {
            _hostEndedSession = true; CancelReconnect();
        }

        private void CancelReconnect() { _connectionGeneration++; _reconnecting = false; }

        private void HandleOwnerConnectionLost(string reason)
        {
            var outcome = NetDisconnectRules.Classify(reason, _intentionalLeave, _hostEndedSession, _everConnected,
                !string.IsNullOrEmpty(_lastJoinAddress), _reconnecting);
            if (outcome == GuestDisconnectOutcome.Kicked || outcome == GuestDisconnectOutcome.HostEnded) MarkHostSessionEnded();
            else if (outcome == GuestDisconnectOutcome.Refused) CancelReconnect();
            else if (outcome == GuestDisconnectOutcome.StartReconnect) StartCoroutine(ReconnectRoutine(++_connectionGeneration));
            if (NetDisconnectRules.LeavesInternetSession(outcome)) LeaveInternetSessionAfterDisconnect();
        }

        // MPS keeps lobby membership after NGO drops a client (its NetworkManagerSession only logs a warning), so a
        // guest whose connection ended for good leaves the internet session itself; otherwise its slot stays taken in
        // the public lobby list. It does nothing while another operation runs: a join in flight cleans up its own
        // session, ReconnectRoutine owns the session while it retries, and a leave must never cancel a newer join.
        private async void LeaveInternetSessionAfterDisconnect()
        {
            if (ActiveService != _mpsService || _mpsService == null || IsSessionBusy) return;
            IsSessionBusy = true;
            bool keepReconnectTarget = !_hostEndedSession; // RECONNECT is still offered, and it rejoins this lobby by id
            try
            {
                // NGO shuts the client down right after its disconnect callback and discards the dead connection's
                // queue; let that finish so MPS does not restart the shutdown with the queue still live.
                for (int frame = 0; frame < 300 && NetworkManager.Singleton != null
                    && (NetworkManager.Singleton.IsListening || NetworkManager.Singleton.ShutdownInProgress); frame++)
                    await Task.Yield();
                await _mpsService.LeaveSessionAsync(keepReconnectTarget);
            }
            catch (Exception ex) { Debug.LogWarning("[SessionController] Could not leave the internet session after disconnecting: " + ex.Message); }
            finally { IsSessionBusy = false; }
        }

        public void RetryLastConnection()
        {
            if (!CanRetryConnection) return;
            _intentionalLeave = false; StartCoroutine(ReconnectRoutine(++_connectionGeneration));
        }

        private IEnumerator ReconnectRoutine(int generation)
        {
            _reconnecting = true;
            double until = Time.realtimeSinceStartupAsDouble + RecoveryLedger.GraceSeconds;
            int attempt = 0;
            while (generation == _connectionGeneration && !_hostEndedSession && Time.realtimeSinceStartupAsDouble < until)
            {
                yield return new WaitForSecondsRealtime(NetDisconnectRules.ReconnectDelaySeconds(attempt++));
                if (generation != _connectionGeneration) yield break;
                var manager = NetworkManager.Singleton;
                while (manager != null && manager.ShutdownInProgress) yield return null;
                if (manager != null && manager.IsConnectedClient) break;
                if (manager != null && manager.IsListening) manager.Shutdown();
                while (manager != null && manager.ShutdownInProgress) yield return null;
                if (generation != _connectionGeneration) yield break;
                LogStatus($"Reconnecting… attempt {attempt}");
                Task<SessionResult> connect;
                if (_lastJoinMode == SessionMode.LocalDirect) connect = JoinLocalAsync(_lastJoinAddress, _lastJoinPort);
                else
                {
                    PrepareConnectionPayload();
                    IsSessionBusy = true;
                    connect = _mpsService.ReconnectAsync();
                }
                while (!connect.IsCompleted && generation == _connectionGeneration) yield return null;
                if (generation != _connectionGeneration)
                {
                    while (!connect.IsCompleted) yield return null;
                    if (_lastJoinMode == SessionMode.MultiplayerRelay)
                    {
                        var cleanup = _mpsService.LeaveSessionAsync();
                        while (!cleanup.IsCompleted) yield return null;
                        IsSessionBusy = false;
                    }
                    yield break;
                }
                if (_lastJoinMode == SessionMode.MultiplayerRelay) IsSessionBusy = false;
                // The lobby itself is gone (the host closed it, or crashed out and the service removed it): there is
                // nothing to come back to, so the rest of the grace isn't spent asking again.
                if (connect.Status == TaskStatus.RanToCompletion && !connect.Result.success && NetDisconnectRules.SessionGone(connect.Result.errorMessage))
                {
                    MarkHostSessionEnded();
                    NetworkManager.Singleton?.Shutdown();
                    LogStatus(NetDisconnectRules.SessionGoneNotice);
                    LeaveInternetSessionAfterDisconnect();
                    yield break;
                }
                double deadline = Math.Min(until, Time.realtimeSinceStartupAsDouble + NetDisconnectRules.ReconnectAttemptSeconds);
                while (generation == _connectionGeneration && Time.realtimeSinceStartupAsDouble < deadline
                    && manager != null && manager.IsListening && !manager.IsConnectedClient) yield return null;
                if (manager != null && manager.IsConnectedClient) break;
            }
            if (generation != _connectionGeneration) yield break;
            _reconnecting = false;
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsConnectedClient) LogStatus("Reconnected to the host.");
            else
            {
                NetworkManager.Singleton?.Shutdown();
                LogStatus("Could not reconnect. The host may have left or your reserved slot expired.");
                LeaveInternetSessionAfterDisconnect(); // giving up is final: the last attempt may still hold a lobby slot
            }
        }

        private void Update()
        {
            var manager = NetworkManager.Singleton;
            if (manager == null || !manager.IsServer || Time.realtimeSinceStartupAsDouble < _nextRecoveryPrune) return;
            _nextRecoveryPrune = Time.realtimeSinceStartupAsDouble + .25;
            foreach (var expired in _recovery.Expire(Time.realtimeSinceStartupAsDouble))
            {
                RemoveRecoveryProxy(expired.peer);
                MatchStateNetwork.Instance?.RemoveDepartedLobbyPlayerServer(expired.state.previousClientId);
            }
        }
    }
}
