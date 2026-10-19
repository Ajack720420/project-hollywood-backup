using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Unity.Netcode;
using Unity.Services.Multiplayer;
using UnityEngine;

namespace ProjectHollywood.Networking
{
    // Lobby proofs (NetLobbyProofRules): the guest stores the host's proof in its own lobby player data, and the host
    // removes the one member holding a departed client's proof.
    public partial class MpsSessionService
    {
        // Guest: the proof for the current NGO connection. It can arrive before the join call returns (MPS waits for the
        // client to connect first), so it is kept here and written once _activeSession is set.
        private string _lobbyProof, _savedLobbyProof;

        public string ActiveSessionId => _activeSession?.Id;

        public Task PublishLobbyProofAsync(string proof)
        {
            if (!NetLobbyProofRules.IsWellFormed(proof))
            { Debug.LogWarning("[MpsSessionService] Ignored a malformed lobby proof from the host."); return Task.CompletedTask; }
            _lobbyProof = proof;
            return WriteLobbyProofAsync();
        }

        // Every join or leave starts without a proof: one from an earlier connection must never reach a new membership,
        // or the host's check for that old client would find and remove this guest.
        private void ForgetLobbyProof() => _lobbyProof = _savedLobbyProof = null;

        private async void WriteLobbyProofInBackground()
        {
            try { await WriteLobbyProofAsync(); }
            catch (Exception ex) { Debug.LogWarning("[MpsSessionService] Could not save the lobby proof: " + ex.Message); }
        }

        // Writes _lobbyProof into our own lobby player data. With no proof yet it only removes one left in a membership
        // MPS kept from an earlier connection (a rejoin after a failed leave), so the host's check for that old client
        // cannot find this guest.
        private async Task WriteLobbyProofAsync()
        {
            var session = _activeSession; string proof = _lobbyProof;
            var self = session == null || session.IsHost ? null : session.CurrentPlayer;
            if (self == null) return;
            string held = self.Properties != null && self.Properties.TryGetValue(NetLobbyProofRules.PropertyKey, out var property) ? property?.Value : null;
            if (proof == null ? held == null : proof == _savedLobbyProof) return;
            for (int attempt = 1; ; attempt++)
            {
                if (_activeSession != session || _lobbyProof != proof || session.CurrentPlayer == null) return; // left, or a newer proof is being written
                try
                {
                    session.CurrentPlayer.SetProperty(NetLobbyProofRules.PropertyKey,
                        proof == null ? null : new PlayerProperty(proof, VisibilityPropertyOptions.Member));
                    await session.SaveCurrentPlayerDataAsync();
                    if (_activeSession == session && _lobbyProof == proof) _savedLobbyProof = proof;
                    return;
                }
                catch (Exception ex) when (attempt < 3) // lobby writes are rate limited, and MPS writes player data while joining
                {
                    Debug.LogWarning($"[MpsSessionService] Saving the lobby proof failed (attempt {attempt}): {ex.Message}");
                    await Task.Delay(2000);
                }
            }
        }

        /// <summary>
        /// Host: refreshes the lobby and removes the one member other than the host whose proof matches. Zero or several
        /// matches remove nobody. sessionId is the lobby the proof was issued in; a newer lobby is left alone.
        /// </summary>
        public async Task<LobbyProofRemoval> RemoveLobbyMemberByProofAsync(string proof, string sessionId)
        {
            var session = _activeSession;
            if (session == null || !session.IsHost || string.IsNullOrEmpty(sessionId) || session.Id != sessionId)
                return LobbyProofRemoval.NoInternetLobby;
            var host = session.AsHost();
            await host.RefreshAsync();
            if (_activeSession != session) return LobbyProofRemoval.NoInternetLobby;

            var members = new List<(string playerId, string proof)>();
            foreach (var player in host.Players)
            {
                if (player == null) continue;
                string held = player.Properties != null && player.Properties.TryGetValue(NetLobbyProofRules.PropertyKey, out var property) ? property?.Value : null;
                members.Add((player.Id, held));
            }
            string target = NetLobbyProofRules.FindMemberToRemove(proof, session.CurrentPlayer?.Id ?? session.Host, members, out int matches);
            if (target == null) return NetLobbyProofRules.Classify(matches);
            await host.RemovePlayerAsync(target);
            return LobbyProofRemoval.Removed;
        }
    }

    public partial class SessionController
    {
        /// <summary>Hosting an internet (MPS) lobby, so remote clients get a lobby proof.</summary>
        public bool HostsInternetLobby => _mpsService != null && ActiveService == _mpsService
            && NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer;

        /// <summary>Guest: the host's proof for this connection, saved into our own lobby player data.</summary>
        public async void ReceiveLobbyProof(string proof)
        {
            if (_mpsService == null || ActiveService != _mpsService) return;
            try { await _mpsService.PublishLobbyProofAsync(proof); }
            catch (Exception ex) { Debug.LogWarning("[SessionController] Could not save the lobby proof: " + ex.Message); }
        }

        // Host: a guest that drops for good leaves the lobby itself, and one that reconnects leaves its old membership
        // first. One that crashed or went offline never does, so look again once a live guest would have left.
        private void CheckDepartedLobbyMember(ulong clientId)
        {
            string proof = MatchStateNetwork.Instance != null ? MatchStateNetwork.Instance.TakeLobbyProofServer(clientId) : null;
            if (proof == null || _intentionalLeave) return; // kicked (already handled), LAN, or the host is closing the lobby
            RemoveFromInternetLobby(proof, $"client {clientId}", NetLobbyProofRules.DepartedCheckSeconds);
        }

        // Host: removes the lobby member holding this proof. Failures are only logged: the NGO side of the kick or
        // departure is already done, and a live guest leaves the lobby itself.
        private async void RemoveFromInternetLobby(string proof, string who, float delaySeconds)
        {
            if (_mpsService == null || string.IsNullOrEmpty(proof)) return;
            string sessionId = _mpsService.ActiveSessionId;
            try
            {
                if (delaySeconds > 0) await Task.Delay(TimeSpan.FromSeconds(delaySeconds));
                var outcome = await _mpsService.RemoveLobbyMemberByProofAsync(proof, sessionId);
                WriteTelemetry($"LOBBY_PROOF_REMOVE who={who} outcome={outcome}");
                if (outcome == LobbyProofRemoval.Removed) Debug.Log($"[SessionController] Removed {who} from the internet lobby.");
                else if (outcome == LobbyProofRemoval.Ambiguous)
                    Debug.LogWarning($"[SessionController] Did not remove {who} from the internet lobby: several members hold its proof.");
            }
            catch (Exception ex) { Debug.LogWarning($"[SessionController] Could not remove {who} from the internet lobby: {ex.Message}"); }
        }
    }
}
