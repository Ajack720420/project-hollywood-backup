using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Unity.Netcode;
using Unity.Services.Multiplayer;
using ProjectHollywood.Config;

namespace ProjectHollywood.Networking
{
    public sealed class PublicSessionListing
    {
        public string Id, Name, Map;
        public int Players, Capacity;
        public bool AiHunter;
    }

    public partial class MpsSessionService
    {
        private int _lifecycleGeneration;
        private string _reconnectSessionId;
        public async Task<List<PublicSessionListing>> BrowsePublicAsync()
        {
            var initialized = await EnsureServicesInitializedAsync();
            if (!initialized.success) throw new InvalidOperationException(initialized.errorMessage);
            var options = new QuerySessionsOptions { Count = 20 };
            options.FilterOptions.Add(new FilterOption(FilterField.StringIndex1, NetBuildIdentity.CompatibilityKey, FilterOperation.Equal)); // same protocol and build only
            options.FilterOptions.Add(new FilterOption(FilterField.StringIndex2, "lobby", FilterOperation.Equal));
            options.FilterOptions.Add(new FilterOption(FilterField.AvailableSlots, "0", FilterOperation.Greater));
            options.FilterOptions.Add(new FilterOption(FilterField.IsLocked, "false", FilterOperation.Equal));
            var result = await MultiplayerService.Instance.QuerySessionsAsync(options);
            var listings = new List<PublicSessionListing>();
            foreach (var info in result.Sessions)
            {
                if (info.IsLocked || info.HasPassword || info.AvailableSlots <= 0) continue;
                string map = info.Properties != null && info.Properties.TryGetValue("map", out var value) ? value.Value : GameConfig.DefaultGameplayScene;
                listings.Add(new PublicSessionListing { Id = info.Id, Name = info.Name, Map = map,
                    Players = info.MaxPlayers - info.AvailableSlots, Capacity = info.MaxPlayers,
                    AiHunter = info.Properties != null && info.Properties.TryGetValue("aiHunter", out var mode) && mode.Value == "true" });
            }
            listings.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.Ordinal));
            return listings;
        }

        public async Task<SessionResult> JoinPublicAsync(string id)
        {
            int operation = _lifecycleGeneration;
            var initialized = await EnsureServicesInitializedAsync();
            if (!initialized.success) return initialized;
            if (operation != _lifecycleGeneration) return SessionResult.Fail("Connection cancelled.");
            try
            {
                ForgetLobbyProof();
                var joined = await MultiplayerService.Instance.JoinSessionByIdAsync(id, new JoinSessionOptions());
                if (operation != _lifecycleGeneration) { await joined.LeaveAsync(); return SessionResult.Fail("Connection cancelled."); }
                _activeSession = joined;
                _reconnectSessionId = joined.Id;
                CurrentJoinCodeOrEndpoint = _activeSession.Code ?? "";
                if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsClient)
                    throw new InvalidOperationException("The session did not start a client connection.");
                WriteLobbyProofInBackground();
                return SessionResult.Ok(CurrentJoinCodeOrEndpoint);
            }
            catch (Exception ex) { await LeaveSessionAsync(); return SessionResult.Fail("Public session join failed: " + ex.Message); }
        }

        public async Task<SessionResult> ReconnectAsync()
        {
            ForgetLobbyProof(); // the new connection gets its own proof
            string id = _activeSession?.Id ?? _reconnectSessionId;
            if (string.IsNullOrEmpty(id)) return SessionResult.Fail("No internet session is available to reconnect.");
            try
            {
                int operation = _lifecycleGeneration;
                // ISession.ReconnectAsync restores lobby membership only; it does not
                // recreate a stopped NGO/Relay transport. Dispose the old session's
                // network module and join again with the same game recovery ticket.
                var previous = _activeSession; _activeSession = null;
                _reconnectSessionId = id;
                if (previous != null) await previous.LeaveAsync();
                if (operation != _lifecycleGeneration) return SessionResult.Fail("Reconnection cancelled.");
                var session = await MultiplayerService.Instance.JoinSessionByIdAsync(id, new JoinSessionOptions());
                if (operation != _lifecycleGeneration) { await session.LeaveAsync(); return SessionResult.Fail("Reconnection cancelled."); }
                _activeSession = session;
                CurrentJoinCodeOrEndpoint = session.Code ?? CurrentJoinCodeOrEndpoint;
                if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsClient)
                    return SessionResult.Fail("The session could not restore its network connection.");
                WriteLobbyProofInBackground();
                return SessionResult.Ok(CurrentJoinCodeOrEndpoint);
            }
            catch (Exception ex) { return SessionResult.Fail("Internet reconnection failed: " + ex.Message); }
        }

        public async Task AdvertisePhaseAsync(bool waiting)
        {
            if (_activeSession == null || !_activeSession.IsHost) return;
            var host = _activeSession.AsHost();
            // Keep transport admission available for credentialed reconnects. Public searches
            // filter joinability: an ongoing round stays visible only while a Survivor bot can be taken over.
            host.SetProperty("phase", new SessionProperty(waiting ? "lobby" : "playing", VisibilityPropertyOptions.Public, PropertyIndex.String2));
            await host.SavePropertiesAsync();
        }
    }

    public partial class SessionController
    {
        public List<PublicSessionListing> PublicSessions { get; private set; } = new List<PublicSessionListing>();
        private float _nextPublicSearch;
        public async Task FindPublicSessionsAsync()
        {
            if (InternetPlayRefused(out _)) return;   // a modified copy, when the owner restricts it
            if (UnityEngine.Time.unscaledTime < _nextPublicSearch || !BeginSessionOperation()) return;
            _nextPublicSearch = UnityEngine.Time.unscaledTime + 5;
            try
            {
                LogStatus("Searching for public lobbies…");
                PublicSessions = await _mpsService.BrowsePublicAsync();
                LogStatus(PublicSessions.Count == 0 ? "No open lobbies found." : $"Found {PublicSessions.Count} open lobbies.");
            }
            catch (Exception ex) { PublicSessions.Clear(); LogStatus(ex.Message); }
            finally { IsSessionBusy = false; }
        }

        public async Task<SessionResult> JoinPublicSessionAsync(PublicSessionListing listing)
        {
            if (InternetPlayRefused(out var refused)) return refused;   // a modified copy, when the owner restricts it
            if (listing == null || !BeginSessionOperation()) return SessionResult.Fail("Choose an available lobby.");
            try
            {
                PrepareConnectionPayload(); ActiveService = _mpsService;
                LogStatus("Joining " + listing.Name + "…");
                var result = await _mpsService.JoinPublicAsync(listing.Id);
                if (result.success) RememberJoin(SessionMode.MultiplayerRelay, result.joinCodeOrEndpoint, 0);
                LogStatus(result.success ? "Connecting to " + listing.Name : result.errorMessage);
                return result;
            }
            finally { IsSessionBusy = false; }
        }

        /// <summary>
        /// Find a Match: join the fullest compatible public lobby (NetQuickPlayRules); if it filled up in the
        /// meantime try the next one; if nothing is open, host an internet match on the chosen map for others.
        /// </summary>
        public async Task<SessionResult> QuickPlayAsync(string gameplayScene, bool aiHunter = false)
        {
            if (InternetPlayRefused(out var refused)) return refused;   // a modified copy, when the owner restricts it
            if (IsSessionBusy) return SessionResult.Fail("Already connecting.");
            await FindPublicSessionsAsync();
            var ranked = NetQuickPlayRules.RankJoinable(PublicSessions, aiHunter);
            for (int i = 0; i < ranked.Count && i < 3; i++)
            {
                var result = await JoinPublicSessionAsync(ranked[i]);
                if (result.success) return result;
                // A failed join shuts the network down over a frame or two; wait so the next attempt can start.
                for (int wait = 0; wait < 60 && NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening; wait++) await Task.Delay(50);
            }
            LogStatus(ranked.Count == 0 && PublicSessions.Count > 0
                ? "No open lobby for the selected opponent. Hosting a new one."
                : NetQuickPlayRules.DescribeNoJoinable(PublicSessions));
            return await StartRelayHostAsync(gameplayScene, aiHunter: aiHunter);
        }

        public async void PublishLobbyPhase(bool waiting)
        {
            if (ActiveService != _mpsService) return;
            try { await _mpsService.AdvertisePhaseAsync(waiting); }
            catch (Exception ex) { UnityEngine.Debug.LogWarning("Could not update public lobby phase: " + ex.Message); }
        }
    }
}
