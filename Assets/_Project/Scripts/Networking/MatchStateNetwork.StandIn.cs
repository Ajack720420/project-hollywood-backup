using System.Collections.Generic;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Player;
using Unity.Netcode;
using UnityEngine;

namespace ProjectHollywood.Networking
{
    /// <summary>
    /// The AI that takes over when the human Diddy leaves a match in play (DiddyStandInRules). SessionController orders it
    /// as the player goes (CaptureServerDeparture); it spawns on the next frame as a full bot, restored from his last
    /// state exactly as a returning player would be: same spot, health, powers, kit and cooldowns. A dropped Diddy who
    /// reconnects inside the grace takes over from it again, from where the AI has got to (RetireStandInServer); one who
    /// quit or stayed away leaves it in charge. Afterwards it is an ordinary bot for the lobby and the next match.
    /// </summary>
    public partial class MatchStateNetwork
    {
        private struct StandInOrder
        {
            public ulong client;                   // who left
            public RecoverablePlayerState state;   // as he was (a held Diddy's reservation keeps this same object fresh)
            public bool held;                      // his place is held, so he may take the axe back
            public int frame;                      // the frame he left on
        }

        private readonly List<StandInOrder> _standInOrders = new List<StandInOrder>();
        // The bot filling in, by the client id of the held Diddy it fills in for.
        private readonly Dictionary<ulong, NetworkPlayerCharacter> _standIns = new Dictionary<ulong, NetworkPlayerCharacter>();

        /// <summary>A Diddy has just left and the AI hasn't spawned yet: the match must not end for want of a hunter.</summary>
        private bool StandInDue => _standInOrders.Count > 0;

        /// <summary>Server: would the AI take over for the player in <paramref name="state"/> if they left now?</summary>
        public bool StandInTakesOverServer(RecoverablePlayerState state, bool hostLeaving)
            => IsServer && IsSpawned && state != null &&
               DiddyStandInRules.TakesOver(Phase.Value, HangoutMode.Value, SoloMatch.Active, state.role, state.alive, hostLeaving);

        /// <summary>
        /// Server: the Diddy on <paramref name="client"/> has gone. The AI steps in on the next frame (his own body is
        /// still being cleared out of the scene on this one). <paramref name="held"/>: he has a reconnect reservation.
        /// </summary>
        public void OrderStandInDiddyServer(ulong client, RecoverablePlayerState state, bool held)
        {
            if (!IsServer || state == null) return;
            foreach (var order in _standInOrders) if (order.client == client) return;
            _standInOrders.Add(new StandInOrder { client = client, state = state, held = held, frame = Time.frameCount });
        }

        /// <summary>
        /// Stand-ins whose Diddy may still come back. Each shares one seat with that player's reservation, so the room's
        /// bot counts leave it out (DiddyStandInRules.CountedBots).
        /// </summary>
        public int HeldStandInCount
        {
            get
            {
                var session = SessionController.Instance;
                if (session == null || _standIns.Count == 0) return 0;
                int count = 0;
                foreach (var entry in _standIns)
                    if (entry.Value != null && entry.Value.IsSpawned && session.HasRecoveryReservation(entry.Key)) count++;
                return count;
            }
        }

        private void TickStandInsServer()
        {
            if (_standInOrders.Count == 0) return;
            for (int i = _standInOrders.Count - 1; i >= 0; i--)
            {
                var order = _standInOrders[i];
                if (Time.frameCount <= order.frame) continue;
                _standInOrders.RemoveAt(i);
                // No stand-in after all (no prefab, the match moved on): the old rule decides, and without a hunter ends it.
                if (!SpawnStandInDiddyServer(order)) EvaluateMatchContinuationServer();
            }
        }

        private bool SpawnStandInDiddyServer(StandInOrder order)
        {
            var network = NetworkManager.Singleton;
            if (network == null || order.state == null || Phase.Value != MatchPhase.Playing || HangoutMode.Value || SoloMatch.Active) return false;
            // He is back already, or someone else holds the axe: nothing to fill.
            foreach (var actor in NetworkPlayerCharacter.MechanicsActors)
                if (actor != null && actor.IsSpawned && !actor.IsRecoveryProxy.Value && actor.IsAlive.Value && actor.Role.Value == PlayerRole.Hunter) return true;
            var prefab = network.NetworkConfig.PlayerPrefab;
            if (prefab == null) return false;

            // A copy: the reservation's own state must still say who he is when he comes back.
            var state = order.state.Clone();
            string departed = state.name;
            state.name = SoloRules.HunterBotName;
            var body = Instantiate(prefab, state.position, Quaternion.Euler(0f, state.yaw, 0f));
            body.name = $"StandInDiddy_{_nextBotFakeClientId++}";
            var bot = body.GetComponent<NetworkPlayerCharacter>();
            var networkObject = body.GetComponent<NetworkObject>();
            if (bot == null || networkObject == null) { Destroy(body); return false; }
            bot.ConfigureStandInBeforeSpawn(state, SoloRules.HunterBotName);
            // A guest's brain too: next match the rotation may cast this bot as a guest.
            if (body.GetComponent<SurvivorBotController>() == null) body.AddComponent<SurvivorBotController>();
            networkObject.Spawn(true);   // RegisterSpawnedCharacterServer hands it to RegisterStandInDiddyServer
            _spawnedBots.Add(bot);
            if (order.held) _standIns[order.client] = bot;
            Announce(AnnouncementKind.Info, DiddyStandInRules.TakeoverNotice(departed, order.held));
            SessionController.Instance?.WriteTelemetry($"DIDDY_STAND_IN client={order.client} held={order.held} bot={bot.SessionClientId}");
            return true;
        }

        // From the stand-in's OnNetworkSpawn, in place of the fresh-guest registration.
        private void RegisterStandInDiddyServer(NetworkPlayerCharacter bot, RecoverablePlayerState state)
        {
            bot.RestoreRecoveryStateServer(state);
            ulong id = bot.SessionClientId;
            for (int i = Players.Count - 1; i >= 0; i--) if (Players[i].clientId == id) Players.RemoveAt(i);
            Players.Add(new PlayerSessionData
            {
                clientId = id, playerName = state.name, role = PlayerRole.Hunter, preferredRole = PlayerRole.None,
                health = bot.Health.Value, isAlive = bot.IsAlive.Value, isHidden = bot.IsHidden.Value, isBot = true,
                isConnected = true, isReady = true, medkitCount = bot.MedkitCount.Value,
                babyOilCount = bot.BabyOilCount.Value, batDurability = bot.BatDurability.Value,
                platform = PlayerPlatform.Unknown
            });
            HunterClientId.Value = bot.OwnerClientId;
        }

        /// <summary>
        /// Server: the Diddy the AI was filling in for is reconnecting (SessionController.ClaimRecovery, before his state
        /// is restored). His reservation takes on where the AI has got to and what it has left; the bot leaves.
        /// </summary>
        public void RetireStandInServer(ulong previousClient, RecoverablePlayerState record)
        {
            if (!IsServer) return;
            // Back before the AI even spawned: he simply gets his own state.
            for (int i = _standInOrders.Count - 1; i >= 0; i--) if (_standInOrders[i].client == previousClient) _standInOrders.RemoveAt(i);
            if (!_standIns.Remove(previousClient, out var bot) || bot == null || !bot.IsSpawned) return;
            if (record != null && bot.Role.Value == PlayerRole.Hunter && bot.IsAlive.Value)
            {
                // Everything the AI did with the role is his now; who he is stays his own.
                ulong id = record.previousClientId; string name = record.name; var preference = record.preference; byte look = record.look;
                bot.CaptureRecoveryState(record);
                record.previousClientId = id; record.name = name; record.preference = preference; record.look = look;
                if (Phase.Value == MatchPhase.Playing) Announce(AnnouncementKind.Info, DiddyStandInRules.ReturnNotice(name));
            }
            SessionController.Instance?.WriteTelemetry($"DIDDY_STAND_IN_RETIRED client={previousClient} bot={bot.SessionClientId}");
            RemoveBotForJoinServer(bot);
        }

        // A new match: whoever is cast as Diddy now, nobody is filling in for anyone.
        private void ClearStandInsServer()
        {
            _standInOrders.Clear();
            _standIns.Clear();
        }
    }
}
