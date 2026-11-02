using ProjectHollywood.Player;
using Unity.Netcode;
using UnityEngine;

namespace ProjectHollywood.Networking
{
    public partial class MatchStateNetwork
    {
        private void OnRosterChanged(NetworkListEvent<PlayerSessionData> change)
        {
            // The roster is at most five rows. Publish it atomically so a joining
            // client cannot apply an old Add after receiving its initial full list.
            if (IsServer) Players.SetDirty(true);
        }

        public bool AllHumansReady
        {
            get
            {
                int humans = 0;
                foreach (var player in Players)
                {
                    if (player.isBot || !player.isConnected) continue;
                    humans++; if (!player.isReady) return false;
                }
                return humans > 0;
            }
        }
        public int ReadyHumans { get { int count = 0; foreach (var p in Players) if (!p.isBot && p.isConnected && p.isReady) count++; return count; } }
        public PlayerRole PreferredRoleFor(ulong client) => GetPreferredRole(client);

        public void SetReadyServer(ulong client, bool ready)
        {
            if (!IsServer || (Phase.Value != MatchPhase.WaitingForPlayers && Phase.Value != MatchPhase.Countdown)) return;
            for (int i = 0; i < Players.Count; i++) if (Players[i].clientId == client && Players[i].isConnected && !Players[i].isBot)
            { var data = Players[i]; data.isReady = ready; Players[i] = data; break; }
            if (Phase.Value == MatchPhase.Countdown && !AllHumansReady) CancelCountdownServer();
        }

        private void CancelCountdownServer()
        {
            CurrentRound.Value = RoundStage.None;
            PhaseTimer.Value = Config.GameConfig.Instance.aiSpawnWaitSeconds;
            Phase.Value = MatchPhase.WaitingForPlayers;
        }

        public void RemoveDepartedLobbyPlayerServer(ulong client)
        {
            if (!IsServer) return;
            for (int i = Players.Count - 1; i >= 0; i--) if (Players[i].clientId == client) Players.RemoveAt(i);
            EvaluateMatchContinuationServer();
        }

        private bool TryRestorePlayerServer(NetworkPlayerCharacter character)
        {
            var reservation = SessionController.Instance?.ClaimRecovery(character);
            if (reservation == null) return false;
            var state = reservation.state;
            character.RestoreRecoveryStateServer(state);
            for (int i = Players.Count - 1; i >= 0; i--)
                if (Players[i].clientId == state.previousClientId) Players.RemoveAt(i);
            // The rejoining copy's own ticket says what it is on now (a player may come back on another device).
            var platform = SessionController.Instance.TryGetAdmission(character.OwnerClientId, out var ticket)
                ? PlayerPlatforms.Parse(ticket.platform) : PlayerPlatform.Unknown;
            Players.Add(new PlayerSessionData
            {
                clientId = character.OwnerClientId, playerName = JoinTicket.CleanName(state.name), role = state.role,
                preferredRole = state.preference, health = state.health, isAlive = state.alive, isConnected = true,
                isReady = true, medkitCount = state.medkits, babyOilCount = state.oil, batDurability = state.bat,
                platform = platform
            });
            if (state.role == PlayerRole.Hunter) HunterClientId.Value = character.OwnerClientId;
            TransferSessionProgressServer(state.previousClientId, character);
            SessionController.Instance.CacheRecoveryState(character);
            return true;
        }

        [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
        public void AnnounceHostLeavingRpc() => SessionController.Instance?.MarkHostSessionEnded();
    }
}
