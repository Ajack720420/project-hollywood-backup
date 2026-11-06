#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectHollywood.Editor.Tests
{
    public sealed partial class ControllerMenuPlayTests
    {
        private const BindingFlags BotJoinHidden = BindingFlags.Instance | BindingFlags.NonPublic;

        private static NetworkManager.ConnectionApprovalResponse ApproveBotJoin(ulong clientId, bool validBuild = true)
        {
            var ticket = JoinTicket.Create("Friend " + clientId, PlayerRole.Survivor);
            if (!validBuild) ticket.build = "different-build";
            var response = new NetworkManager.ConnectionApprovalResponse();
            typeof(SessionController).GetMethod("HandleConnectionApproval", BotJoinHidden).Invoke(SessionController.Instance,
                new object[] { new NetworkManager.ConnectionApprovalRequest { ClientNetworkId = clientId, Payload = ticket.Encode() }, response });
            return response;
        }

        private static void ClearBotJoinTestPeer(ulong clientId)
        {
            var session = SessionController.Instance;
            ((HashSet<ulong>)typeof(SessionController).GetField("_pendingConnections", BotJoinHidden).GetValue(session)).Remove(clientId);
            ((Dictionary<ulong, JoinTicket>)typeof(SessionController).GetField("_admitted", BotJoinHidden).GetValue(session)).Remove(clientId);
            MatchStateNetwork.Instance?.CancelBotJoinServer(clientId);
        }

        private IEnumerator StartBotJoinHost(bool coop, ushort port)
        {
            SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            var start = SessionController.Instance.StartLocalHostAsync("127.0.0.1", port, "NetworkTest", aiHunter: coop);
            yield return Until(() => start.IsCompleted, "Bot-join host did not start");
            Assert.IsTrue(start.Result.success, start.Result.errorMessage);
            yield return Until(() => MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned && NetworkPlayerCharacter.LocalPlayer,
                "Bot-join host scene did not load");
            var match = MatchStateNetwork.Instance;
            while (match.SpawnBotSurvivorServer() != null) { }
            Assert.AreEqual(5, match.Players.Count);
            foreach (var actor in Object.FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None))
            {
                if (actor.TryGetComponent<HunterBotController>(out var hunter)) hunter.enabled = false;
                if (actor.TryGetComponent<SurvivorBotController>(out var guest)) guest.enabled = false;
                if (actor.TryGetComponent<SurvivorTactics>(out var tactics)) tactics.enabled = false;
            }
        }

        private IEnumerator BotLobbyAdmissionScenario(bool coop, ushort port)
        {
            yield return StartBotJoinHost(coop, port);
            var match = MatchStateNetwork.Instance;
            var local = NetworkPlayerCharacter.LocalPlayer;
            local.SetLobbyReadyRpc(true); match.StartCountdownNowServer();
            Assert.AreEqual(MatchPhase.Countdown, match.Phase.Value);
            try
            {
                var invalid = ApproveBotJoin(99, validBuild: false);
                Assert.IsFalse(invalid.Approved); Assert.AreEqual(5, match.Players.Count);
                int friends = coop ? 3 : 4;
                for (int i = 0; i < friends; i++)
                {
                    var reply = ApproveBotJoin((ulong)(71 + i));
                    Assert.IsTrue(reply.Approved, reply.Reason);
                    Assert.AreEqual(4 - i, match.Players.Count);
                    Assert.AreEqual(i + 1, SessionController.Instance.ReservedConnectionCount);
                    Assert.IsFalse(match.AllHumansReady, "Approved/loading friends must hold the countdown");
                    match.BeginPlayingMatchServer();
                    Assert.AreEqual(MatchPhase.WaitingForPlayers, match.Phase.Value);
                }
                var full = ApproveBotJoin(80);
                Assert.IsFalse(full.Approved);
                Assert.AreEqual(coop ? 2 : 1, match.Players.Count);
                Assert.IsNull(match.SpawnBotSurvivorServer(), "The host cannot refill the slots reserved for joining friends");
                if (coop) Assert.AreEqual(1, NetworkPlayerCharacter.MechanicsActors.Count(p => p.IsSpawned && p.IsBot.Value));
            }
            finally { for (ulong id = 71; id <= 80; id++) ClearBotJoinTestPeer(id); }
        }

        [UnityEngine.TestTools.UnityTest]
        public IEnumerator BotJoinLobbyReplacesBotsForFriendsInPlayerDiddyMode() => BotLobbyAdmissionScenario(false, 18796);

        [UnityEngine.TestTools.UnityTest]
        public IEnumerator BotJoinLobbyReplacesBotsButKeepsCoopAiDiddy() => BotLobbyAdmissionScenario(true, 18797);

        [UnityEngine.TestTools.UnityTest]
        public IEnumerator BotJoinDuringPlayReservesUniqueBotsAndTransfersTheirState()
        {
            yield return StartBotJoinHost(true, 18798);
            var match = MatchStateNetwork.Instance;
            NetworkPlayerCharacter.LocalPlayer.SetLobbyReadyRpc(true);
            match.BeginPlayingMatchServer();
            Assert.AreEqual(MatchPhase.Playing, match.Phase.Value);
            var ai = NetworkPlayerCharacter.MechanicsActors.Single(p => p.IsSpawned && p.Role.Value == PlayerRole.Hunter);
            var spawned = new List<NetworkPlayerCharacter>();
            try
            {
                Assert.IsTrue(ApproveBotJoin(71).Approved);
                Assert.IsTrue(ApproveBotJoin(72).Approved);
                var reservations = (Dictionary<ulong, NetworkPlayerCharacter>)typeof(MatchStateNetwork)
                    .GetField("_botJoins", BotJoinHidden).GetValue(match);
                Assert.AreNotSame(reservations[71], reservations[72]);
                Assert.AreEqual(5, match.Players.Count, "Bots keep playing until the incoming player loads");
                Assert.AreEqual(2, match.ReservedBotJoinCount);
                var bot = reservations[71];
                bot.Health.Value = 37; bot.MedkitCount.Value = 1; bot.BabyOilCount.Value = 2;
                bot.Photos.Value = 1; bot.CarriedReceipt.Value = 0;
                if (match.Receipts.Count == 0) match.Receipts.Add(new ReceiptSlot { state = ReceiptState.Carried, carrier = bot.NetworkObjectId });
                else { var slot = match.Receipts[0]; slot.state = ReceiptState.Carried; slot.carrier = bot.NetworkObjectId; match.Receipts[0] = slot; }
                float clock = match.PhaseTimer.Value;
                // Spawn the approved owner's character through the same server registration path as a real connection.
                // The approval/character fixture supplies IDs; it does not simulate a second transport/device.
                var peerObject = Object.Instantiate(NetworkManager.Singleton.NetworkConfig.PlayerPrefab);
                var peer = peerObject.GetComponent<NetworkPlayerCharacter>(); spawned.Add(peer);
                peerObject.GetComponent<NetworkObject>().SpawnWithOwnership(71);
                Assert.AreEqual(PlayerRole.Survivor, peer.Role.Value);
                Assert.IsTrue(peer.IsAlive.Value); Assert.IsFalse(peer.IsBot.Value);
                Assert.AreEqual(37, peer.Health.Value); Assert.AreEqual(1, peer.MedkitCount.Value); Assert.AreEqual(2, peer.BabyOilCount.Value);
                Assert.AreEqual(1, peer.Photos.Value); Assert.AreEqual(peer.NetworkObjectId, match.Receipts[0].carrier);
                Assert.AreEqual(ReceiptState.Carried, match.Receipts[0].state);
                Assert.IsFalse(bot.IsSpawned); Assert.AreEqual(5, match.Players.Count);
                Assert.AreEqual(clock, match.PhaseTimer.Value, .01f, "A takeover cannot restart the round");
                Assert.IsTrue(ai.IsSpawned && ai.IsBot.Value && ai.Role.Value == PlayerRole.Hunter);
                match.CancelBotJoinServer(72); ClearBotJoinTestPeer(72);
                Assert.AreEqual(0, match.ReservedBotJoinCount, "A failed/cancelled join releases its bot");

                Assert.IsTrue(ApproveBotJoin(73).Approved);
                var deadBot = reservations[73];
                foreach (var remaining in NetworkPlayerCharacter.MechanicsActors)
                {
                    if (!remaining.IsSpawned || !remaining.IsBot.Value || remaining.Role.Value != PlayerRole.Survivor) continue;
                    remaining.Health.Value = 0; remaining.IsAlive.Value = false; match.SyncPlayerStatsServer(remaining);
                }
                var deadPeerObject = Object.Instantiate(NetworkManager.Singleton.NetworkConfig.PlayerPrefab);
                var deadPeer = deadPeerObject.GetComponent<NetworkPlayerCharacter>(); spawned.Add(deadPeer);
                deadPeerObject.GetComponent<NetworkObject>().SpawnWithOwnership(73);
                Assert.IsFalse(deadPeer.IsAlive.Value, "An eliminated bot must not be resurrected by a late join");
                Assert.AreEqual(0, deadPeer.Health.Value); Assert.AreEqual(PlayerRole.Survivor, deadPeer.Role.Value);
                Assert.IsFalse(deadBot.IsSpawned); Assert.AreEqual(5, match.Players.Count);

                var nextBot = NetworkPlayerCharacter.MechanicsActors.First(p => p.IsSpawned && p.IsBot.Value && p.Role.Value == PlayerRole.Survivor);
                nextBot.Health.Value = 42; nextBot.IsAlive.Value = true; match.SyncPlayerStatsServer(nextBot);
                Assert.IsTrue(ApproveBotJoin(74).Approved);
                match.Phase.Value = MatchPhase.Results;
                match.TriggerRematchServer();
                Assert.AreEqual(MatchPhase.WaitingForPlayers, match.Phase.Value, "A rematch waits for incoming friends");
                var lateObject = Object.Instantiate(NetworkManager.Singleton.NetworkConfig.PlayerPrefab);
                var late = lateObject.GetComponent<NetworkPlayerCharacter>(); spawned.Add(late);
                lateObject.GetComponent<NetworkObject>().SpawnWithOwnership(74);
                Assert.AreEqual(PlayerRole.Survivor, late.Role.Value, "A join that outlasted the round enters the next lobby normally");
                Assert.AreEqual(5, match.Players.Count);
            }
            finally
            {
                foreach (var peer in spawned) if (peer != null && peer.IsSpawned) peer.NetworkObject.Despawn(true);
                for (ulong id = 71; id <= 74; id++) ClearBotJoinTestPeer(id);
            }
        }
    }
}
#endif
