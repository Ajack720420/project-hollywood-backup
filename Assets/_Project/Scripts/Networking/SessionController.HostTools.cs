using Unity.Netcode;
using UnityEngine;

namespace ProjectHollywood.Networking
{
    public partial class SessionController
    {
        // Guests the host removed are refused at approval for a few minutes (NetKickList.BanSeconds).
        private readonly NetKickList _kickList = new NetKickList();

        /// <summary>
        /// Host only: disconnects a guest from the lobby with NetKickRules.KickedReason, which their main menu
        /// shows, and bans the guest's ticket peer briefly so they cannot rejoin straight away.
        /// </summary>
        public bool KickPlayerServer(ulong clientId)
        {
            var manager = NetworkManager.Singleton; var match = MatchStateNetwork.Instance;
            if (manager == null || !manager.IsServer || match == null || !match.IsSpawned) return false;
            PlayerSessionData? target = null;
            foreach (var player in match.Players) if (player.clientId == clientId) { target = player; break; }
            if (target == null) return false;
            bool connected = target.Value.isConnected && manager.ConnectedClients.ContainsKey(clientId);
            if (!NetKickRules.CanKick(match.Phase.Value, clientId, NetworkManager.ServerClientId, target.Value.isBot, connected)) return false;

            if (_admitted.TryGetValue(clientId, out var ticket)) _kickList.Ban(ticket.peer, Time.unscaledTime);
            ForgetRecoveryIdentity(clientId); // a kick is final: no reconnect reservation
            string proof = match.TakeLobbyProofServer(clientId); // taken first, so the departure check skips this client
            manager.DisconnectClient(clientId, NetKickRules.KickedReason);
            if (proof != null) RemoveFromInternetLobby(proof, target.Value.playerName.ToString(), 0f);
            LogStatus($"Removed {target.Value.playerName} from the lobby.");
            WriteTelemetry($"HOST_KICK clientId={clientId} lobbyProof={proof != null}");
            return true;
        }
        // The kicked guest also leaves the internet lobby itself (HandleOwnerConnectionLost). The host removes it too, by
        // lobby proof (NetLobbyProofRules), so a guest that never leaves does not keep its slot. A UGS player id in the join
        // ticket is client-claimed (a guest could name another member), and on Relay the transport reports only the relay
        // server's endpoint, so neither can say which lobby member a client is.
    }
}
