using System.Collections.Generic;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Player;
using UnityEngine;

namespace ProjectHollywood.Networking
{
    public partial class MatchStateNetwork
    {
        // Keep the bot playing until its replacement actually loads. One bot can belong to only one incoming friend.
        private readonly Dictionary<ulong, NetworkPlayerCharacter> _botJoins = new Dictionary<ulong, NetworkPlayerCharacter>();
        public int ReservedBotJoinCount
        {
            get { int count = 0; foreach (var bot in _botJoins.Values) if (bot != null && bot.IsSpawned) count++; return count; }
        }

        private NetworkPlayerCharacter AvailableJoinBot()
        {
            NetworkPlayerCharacter best = null;
            foreach (var bot in NetworkPlayerCharacter.MechanicsActors)
            {
                if (bot == null || !bot.IsBot.Value || bot.IsRecoveryProxy.Value || !bot.IsFreeGuest ||
                    bot.IsHidden.Value || bot.HandsOccupiedByMechanics || _botJoins.ContainsValue(bot)) continue;
                if (best == null || bot.SessionClientId > best.SessionClientId) best = bot;
            }
            return best;
        }

        private bool OffersBotJoin => IsServer && !SoloMatch.Active && !IsHangout && Phase.Value == MatchPhase.Playing && AvailableJoinBot() != null;

        public bool TryReservePlayingBotServer(ulong clientId)
        {
            if (!IsServer || Phase.Value != MatchPhase.Playing || SoloMatch.Active || IsHangout) return false;
            if (_botJoins.ContainsKey(clientId)) return true;
            var bot = AvailableJoinBot();
            if (bot == null) return false;
            _botJoins.Add(clientId, bot);
            return true;
        }

        public void CancelBotJoinServer(ulong clientId)
        {
            if (IsServer) _botJoins.Remove(clientId);
        }

        private void RemoveBotForJoinServer(NetworkPlayerCharacter bot)
        {
            if (bot == null || !bot.IsSpawned || !bot.IsBot.Value || bot.IsRecoveryProxy.Value) return;
            ulong id = bot.SessionClientId;
            _spawnedBots.Remove(bot);
            for (int row = Players.Count - 1; row >= 0; row--)
                if (Players[row].isBot && Players[row].clientId == id) Players.RemoveAt(row);
            bot.NetworkObject.Despawn(true);
        }

        private bool TryRestoreBotJoinServer(NetworkPlayerCharacter character)
        {
            if (character.IsBot.Value || !_botJoins.Remove(character.OwnerClientId, out var bot)) return false;
            if (Phase.Value != MatchPhase.Playing || IsHangout)
            {
                // The round ended while they loaded: free the reserved seat and use ordinary lobby registration.
                RemoveBotForJoinServer(bot);
                return false;
            }
            bool CanTransfer(NetworkPlayerCharacter candidate) => candidate != null && candidate.IsSpawned &&
                candidate.IsBot.Value && !candidate.IsRecoveryProxy.Value && candidate.Role.Value == PlayerRole.Survivor;
            if (!CanTransfer(bot) || !bot.IsFreeGuest)
            {
                var other = AvailableJoinBot();
                if (other != null) bot = other;
                else if (!CanTransfer(bot))
                {
                    return false;
                }
            }

            // If no alternative remains, retain the reserved bot's eliminated/escaped/deal state rather than reviving it.
            var state = bot.CaptureRecoveryState();
            var session = SessionController.Instance;
            var ticket = session != null && session.TryGetAdmission(character.OwnerClientId, out var admission) ? admission : null;
            state.name = ticket != null ? ticket.name : character.PlayerNameNet.Value.ToString();
            state.preference = ticket != null ? (PlayerRole)ticket.role : PlayerRole.None;
            int photos = bot.Photos.Value, carried = bot.CarriedReceipt.Value;
            float shook = bot.ShookRemaining.Value;
            // Evidence belongs to the replacement before despawn cleanup, so it cannot be released/lost by the old bot.
            for (int i = 0; i < Receipts.Count; i++)
            {
                var receipt = Receipts[i];
                if (receipt.state != ReceiptState.Carried || receipt.carrier != bot.NetworkObjectId) continue;
                receipt.carrier = character.NetworkObjectId; Receipts[i] = receipt;
            }
            RemoveBotForJoinServer(bot);
            state.position = bot.transform.position; // a hiding bot's despawn cleanup releases it at a safe exit
            character.RestoreRecoveryStateServer(state);
            character.Photos.Value = photos; character.CarriedReceipt.Value = carried; character.ShookRemaining.Value = shook;
            Players.Add(new PlayerSessionData
            {
                clientId = character.SessionClientId, playerName = JoinTicket.CleanName(state.name), role = state.role,
                preferredRole = state.preference, health = state.health, isAlive = state.alive, isConnected = true,
                isReady = true, medkitCount = state.medkits, babyOilCount = state.oil, batDurability = state.bat,
                platform = ticket != null ? PlayerPlatforms.Parse(ticket.platform) : PlayerPlatform.Unknown
            });
            TransferSessionProgressServer(state.previousClientId, character);
            session?.CacheRecoveryState(character);
            session?.WriteTelemetry($"BOT_TAKEOVER client={character.OwnerClientId} previous={state.previousClientId} health={state.health}");
            return true;
        }

        private float _nextJoinabilityAt;
        private bool? _lastJoinability;
        private void TickJoinabilityServer()
        {
            if (Time.unscaledTime < _nextJoinabilityAt) return;
            _nextJoinabilityAt = Time.unscaledTime + .5f;
            bool open = AcceptsFreshPlayers;
            if (_lastJoinability == open) return;
            _lastJoinability = open;
            SessionController.Instance?.PublishLobbyPhase(open);
        }
    }
}
