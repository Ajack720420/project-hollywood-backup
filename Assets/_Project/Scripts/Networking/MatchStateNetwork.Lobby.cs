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
                var manager = NetworkManager.Singleton;
                // Approved friends must finish loading and register their roster row before the countdown can run.
                int expected = manager != null && manager.IsServer ? manager.ConnectedClientsIds.Count +
                    (SessionController.Instance?.ReservedConnectionCount ?? 0) : humans;
                return humans > 0 && humans == expected;
            }
        }
        public int ReadyHumans { get { int count = 0; foreach (var p in Players) if (!p.isBot && p.isConnected && p.isReady) count++; return count; } }
        public PlayerRole PreferredRoleFor(ulong client) => GetPreferredRole(client);

        /// <summary>Before accepting a human: remove filler bots atomically, retaining AI Diddy in co-op.</summary>
        public bool TryRemoveLobbyBotsServer(int count)
        {
            if (!IsServer || !(SessionController.AllowsFreshPlayers(Phase.Value) || IsHangout) || count < 1 || Gameplay.SoloMatch.Active) return false;
            var replaceable = new System.Collections.Generic.List<NetworkPlayerCharacter>();
            NetworkPlayerCharacter protectedAi = null;
            foreach (var actor in NetworkPlayerCharacter.MechanicsActors)
            {
                if (actor == null || !actor.IsSpawned || !actor.IsBot.Value || actor.IsRecoveryProxy.Value || _botJoins.ContainsValue(actor)) continue;
                replaceable.Add(actor);
                if (protectedAi == null || (actor.Role.Value == PlayerRole.Hunter && protectedAi.Role.Value != PlayerRole.Hunter) ||
                    (actor.Role.Value == protectedAi.Role.Value && actor.SessionClientId < protectedAi.SessionClientId)) protectedAi = actor;
            }
            if (AiHunterMode.Value && protectedAi != null) replaceable.Remove(protectedAi);
            if (replaceable.Count < count) return false; // do not partially remove bots on a rejected join
            replaceable.Sort((a, b) => b.SessionClientId.CompareTo(a.SessionClientId));
            if (Phase.Value == MatchPhase.Countdown) CancelCountdownServer();
            for (int i = 0; i < count; i++)
            {
                RemoveBotForJoinServer(replaceable[i]);
            }
            return true;
        }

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
            // Their place is no longer held: an AI that was filling in for them as Diddy keeps the role for good.
            _standIns.Remove(client);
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
            RestoreMatchResultServer(state.previousClientId, character);
            SessionController.Instance.CacheRecoveryState(character);
            return true;
        }

        [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
        public void AnnounceHostLeavingRpc() => SessionController.Instance?.MarkHostSessionEnded();
    }
}
