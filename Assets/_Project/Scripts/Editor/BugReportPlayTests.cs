#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using ProjectHollywood.Networking;
using ProjectHollywood.Platform;
using ProjectHollywood.Player;
using ProjectHollywood.Progression;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor.Tests
{
    public sealed partial class ControllerMenuPlayTests
    {
        [UnityTest, Timeout(900000)]
        public IEnumerator BugReportServerInteractionsAndRecovery()
        {
            yield return StartExpandedMatch(7948);
            var match = MatchStateNetwork.Instance;
            var hunter = NetworkPlayerCharacter.LocalPlayer;
            var guest = BotSurvivor();
            var helper = match.SpawnBotSurvivorServer();
            Assert.IsNotNull(helper);
            foreach (var bot in Object.FindObjectsByType<SurvivorTactics>(FindObjectsSortMode.None)) bot.enabled = false;
            var created = new List<GameObject>();
            var court = new Vector3(900, 20, 900);
            GameObject Box(string name, Vector3 position, Vector3 size)
            {
                var go = new GameObject(name); created.Add(go);
                go.transform.position = position; go.AddComponent<BoxCollider>().size = size; return go;
            }
            void Call(object target, string method, params object[] args) => BugReportRegressionTests.Call(target, method, args);
            void Set(object target, string field, object value) => BugReportRegressionTests.Set(target, field, value);
            PlayerProgress.UseStore(new MemoryProgressStore());
            PlatformServices.Install(new PcPlatformServices(_ => { }));
            try
            {
                Box("Regression floor", court + Vector3.down * .5f, new Vector3(24, 1, 24));
                hunter.TeleportServer(court, 0); guest.TeleportServer(court + Vector3.right * 8, 0);
                helper.TeleportServer(court + Vector3.left * 8, 0);
                var wall = Box("Regression wall", court + new Vector3(0, 1, 1), new Vector3(5, 2, .2f));

                // Both human and bot entry points must reject a generator behind a wall.
                var generatorObject = new GameObject("Regression generator"); created.Add(generatorObject);
                generatorObject.transform.position = court + Vector3.forward * 2;
                generatorObject.AddComponent<NetworkObject>();
                var generator = generatorObject.AddComponent<GeneratorInteractable>();
                generator.NetworkObject.Spawn();
                Set(generator, "_wasPlaying", true);
                Physics.SyncTransforms();
                Assert.IsFalse(generator.CanInteract(hunter)); generator.InteractServer(hunter);
                Assert.IsFalse(generator.PowerOut, "cannot cut power through the wall");
                wall.SetActive(false); Physics.SyncTransforms();
                generator.InteractServer(hunter);
                Assert.IsTrue(generator.PowerOut, "the same in-range interaction works with an open path");
                hunter.TeleportServer(court + Vector3.right * 8, 0);
                helper.TeleportServer(court + Vector3.forward * .2f, 0);
                generator.InteractServer(helper);
                Assert.AreEqual(helper.NetworkObjectId, generator.Cranker.Value);
                helper.NetworkObject.Despawn(false); helper.gameObject.SetActive(false); created.Add(helper.gameObject);
                Call(generator, "Update");
                Assert.AreEqual(ulong.MaxValue, generator.Cranker.Value, "despawn releases the crank reservation");
                guest.TeleportServer(court + Vector3.forward * .2f, 0);
                wall.SetActive(true); Physics.SyncTransforms();
                generator.InteractServer(guest);
                Assert.AreEqual(ulong.MaxValue, generator.Cranker.Value, "cannot restart through the wall either");
                wall.SetActive(false); Physics.SyncTransforms();
                generator.InteractServer(guest);
                Assert.AreEqual(guest.NetworkObjectId, generator.Cranker.Value, "another guest can take over");
                generator.ResetServer(); generator.NetworkObject.Despawn();
                Debug.Log("[BugReport] Generator walls and departed operator: PASS");

                // A blocked rush cannot reach a survivor through a thin wall; the clear path still lands.
                hunter.TeleportServer(court, 0); guest.TeleportServer(court + Vector3.forward * 1.1f, 180);
                wall.transform.position = court + new Vector3(0, 1, .55f); wall.SetActive(true); Physics.SyncTransforms();
                Set(hunter, "_oilRushDirection", Vector3.forward);
                Assert.IsFalse((bool)BugReportRegressionTests.Call(hunter, "RamWithOilRushServer"));
                Assert.IsFalse(guest.IsKnockedDown);
                wall.SetActive(false); Physics.SyncTransforms();
                Assert.IsTrue((bool)BugReportRegressionTests.Call(hunter, "RamWithOilRushServer"));
                Assert.IsTrue(guest.IsKnockedDown);
                guest.ResetForMatchServer(PlayerRole.Survivor, court + Vector3.right * 8, 0);
                Debug.Log("[BugReport] Oil Rush wall protection and clear-path hit: PASS");

                // A kick cancelled during its windup stays cancelled; a valid final kick still opens the door.
                var doorObject = new GameObject("Regression braced door"); created.Add(doorObject);
                doorObject.SetActive(false); doorObject.transform.position = court + Vector3.forward * 1.4f;
                doorObject.AddComponent<NetworkObject>();
                var leaf = new GameObject("Leaf"); leaf.transform.SetParent(doorObject.transform, false);
                var collider = leaf.AddComponent<BoxCollider>(); collider.center = Vector3.up; collider.size = new Vector3(2, 2, .2f);
                var door = doorObject.AddComponent<DoorInteractable>(); door.hingePivot = leaf.transform; door.blockingCollider = collider;
                doorObject.SetActive(true); door.NetworkObject.Spawn(); Physics.SyncTransforms();
                door.BracedUntil.Value = MatchClock.Now(match.NetworkManager) + 30; door.BraceKicks.Value = 2;
                door.RequestOpenServer(hunter); hunter.ApplyStunServer(1f); Call(door, "TickKick");
                Assert.AreEqual(0d, typeof(DoorInteractable).GetField("_kickDue", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(door));
                Assert.AreEqual(2, door.BraceKicks.Value); Assert.IsFalse(door.IsOpen.Value);
                hunter.ResetForMatchServer(PlayerRole.Hunter, court, 0);
                Set(door, "_kickReadyAt", 0d); door.RequestOpenServer(hunter);
                hunter.TeleportServer(court + Vector3.back * 6, 0); Call(door, "TickKick");
                Assert.AreEqual(2, door.BraceKicks.Value); Assert.IsFalse(door.IsOpen.Value);
                hunter.TeleportServer(court, 0); Physics.SyncTransforms();
                Set(door, "_kickReadyAt", 0d); door.RequestOpenServer(hunter);
                Set(door, "_kickDue", MatchClock.Now(match.NetworkManager) - .01); Call(door, "TickKick");
                Assert.IsTrue(door.IsOpen.Value, "an uninterrupted final kick still opens the door");
                door.NetworkObject.Despawn();
                Debug.Log("[BugReport] Interrupted and uninterrupted door kicks: PASS");

                // Two real photo timers finish in the same server tick. Only one can own the evidence.
                var second = match.SpawnBotSurvivorServer(); Assert.IsNotNull(second);
                second.GetComponent<SurvivorTactics>().enabled = false;
                int index = Enumerable.Range(0, match.Receipts.Count).First(i => match.Receipts[i].state == ReceiptState.Available);
                var spot = match.Receipts[index].position;
                guest.ResetForMatchServer(PlayerRole.Survivor, spot + Vector3.left * .6f, 0);
                second.ResetForMatchServer(PlayerRole.Survivor, spot + Vector3.right * .6f, 0);
                match.InteractReceiptServer(guest, index); match.InteractReceiptServer(second, index);
                var taking = (Dictionary<NetworkPlayerCharacter, (int index, float started, int health)>)typeof(MatchStateNetwork)
                    .GetField("_photoTaking", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(match);
                Assert.AreEqual(2, taking.Count);
                taking[guest] = (index, Time.time - ReceiptRules.PhotoSeconds - .1f, guest.Health.Value);
                taking[second] = (index, Time.time - ReceiptRules.PhotoSeconds - .1f, second.Health.Value);
                Call(match, "TickPhotosServer");
                Assert.AreEqual(1, guest.Photos.Value + second.Photos.Value);
                var winner = guest.Photos.Value == 1 ? guest : second;
                var loser = winner == guest ? second : guest;
                Assert.AreEqual(winner.NetworkObjectId, match.Receipts[index].carrier);
                Assert.AreEqual(-1, loser.CarriedReceipt.Value);
                Assert.AreEqual(0f, loser.PhotoProgress.Value);
                Assert.AreEqual(0, taking.Count);
                Debug.Log("[BugReport] Simultaneous photo ownership: PASS");

                // Reconstruct presentation from the persistent snapshot, retaining the remaining lifetime.
                match.SpawnOilSpillServer(court + Vector3.left * 5, hunter.NetworkObjectId, true, 30f);
                var spill = match.OilSpills[match.OilSpills.Count - 1];
                Assert.IsTrue(CookingOilSlick.All.Any(s => Vector3.Distance(s.transform.position, spill.position) < .1f));
                Call(match, "ClearOilSpillVisuals"); yield return GameFrames(2);
                Call(match, "SyncOilSpills", false);
                var restored = CookingOilSlick.All.Single(s => Vector3.Distance(s.transform.position, spill.position) < .1f);
                float life = (float)typeof(CookingOilSlick).GetField("_life", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(restored);
                Assert.AreEqual(spill.expiresAt - MatchClock.Now(match.NetworkManager), life, .05f);
                Assert.Less(life, 30f);
                spill.expiresAt = MatchClock.Now(match.NetworkManager) - 1;
                match.OilSpills[match.OilSpills.Count - 1] = spill;
                Call(match, "TickOilSpillsServer"); yield return GameFrames(2);
                Assert.IsFalse(CookingOilSlick.All.Any(s => Vector3.Distance(s.transform.position, spill.position) < .1f));
                Debug.Log("[BugReport] Oil snapshot reconstruction and expiry: PASS");

                // A real recovery proxy is still eligible for the ended match, even while its owner is absent.
                const ulong oldClient = 98765;
                var state = second.CaptureRecoveryState(); state.previousClientId = oldClient; state.name = "Returning guest";
                var proxyObject = Object.Instantiate(match.NetworkManager.NetworkConfig.PlayerPrefab); created.Add(proxyObject);
                var proxy = proxyObject.GetComponent<NetworkPlayerCharacter>(); proxy.ConfigureRecoveryProxyBeforeSpawn(state);
                proxy.NetworkObject.Spawn();
                match.Players.Add(new PlayerSessionData { clientId = oldClient, playerName = "Returning guest", role = PlayerRole.Survivor,
                    isAlive = true, isConnected = false, health = state.health });
                Assert.IsTrue(proxy.IsRecoveryProxy.Value);
                match.EndMatchWithResultsServer(MatchWinReason.SurvivorsOutlastedTimer);
                var pending = (IDictionary)typeof(MatchStateNetwork).GetField("_pendingMatchResults", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(match);
                Assert.IsTrue(pending.Contains(oldClient), "the absent human's result is retained");
                object unacknowledged = pending[oldClient];
                PlayerProgress.UseStore(new MemoryProgressStore()); // the reconnecting device's independent save
                Call(match, "RestoreMatchResultServer", oldClient, hunter);
                Assert.AreEqual(1, PlayerProgress.Stats.guestMatches);
                Assert.AreEqual(1, PlayerProgress.Stats.matchesWithOthers);
                Assert.IsFalse(pending.Contains(oldClient)); Assert.IsFalse(pending.Contains(hunter.OwnerClientId), "delivery acknowledged");
                pending[oldClient] = unacknowledged; // delivered before a disconnect, but its acknowledgement was lost
                Call(match, "RestoreMatchResultServer", oldClient, hunter);
                Assert.AreEqual(1, PlayerProgress.Stats.matchesPlayed, "replay cannot duplicate earned credit");
                Debug.Log("[BugReport] Offline results, acknowledgement and duplicate delivery: PASS");
            }
            finally
            {
                foreach (var go in created) if (go) Object.Destroy(go);
                PlayerProgress.UseStore(null); PlatformServices.Install(null);
            }
        }
    }
}
#endif
