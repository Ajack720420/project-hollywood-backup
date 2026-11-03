#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor.Tests
{
    public sealed partial class ControllerMenuPlayTests
    {
        // The second level as a real solo match: the receipts game switches on, its own landmarks are used (phones in two
        // parts of the map, signing tables, back windows on the Freak St houses, barricades, the four raid gates), the bots
        // move around it, and a leak goes through at one of its phones.
        [UnityTest, Timeout(900000)]
        public IEnumerator TheAfterPartyPlaysAReceiptsMatch()
        {
            SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            var start = SessionController.Instance.StartSoloAsync(AfterPartyLayout.Scene, SoloRole.Survivor, SoloDifficulty.Normal, 4, 26102);
            yield return Until(() => start.IsCompleted, "Solo host did not start");
            Assert.IsTrue(start.Result.success, start.Result.errorMessage);
            yield return Until(() => MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned, "The After-Party did not load", 180);
            Assert.AreEqual(AfterPartyLayout.Scene, SceneManager.GetActiveScene().name);
            Assert.AreSame(MapLandmarks.AfterParty, MapLandmarks.Current, "MapLandmarks follows the active scene");
            var match = MatchStateNetwork.Instance;
            yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Solo match did not start on its own", 150);
            Assert.IsTrue(match.ReceiptMode.Value, "the receipts game runs on the After-Party");

            var log = new System.Collections.Generic.List<string>();
            var labels = MapLandmarks.AfterParty.phones.Select(p => p.label).ToList();
            Vector3 a = match.TipLine(0), b = match.TipLine(1);
            log.Add($"phones {match.TipLineLabel(0)} {a} / {match.TipLineLabel(1)} {b}");
            CollectionAssert.Contains(labels, match.TipLineLabel(0)); CollectionAssert.Contains(labels, match.TipLineLabel(1));
            Assert.Greater(Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z)), 49f, "the phones are in different parts of the map");
            log.Add($"deal tables {match.DealTables.Count}: {string.Join(", ", Enumerable.Range(0, match.DealTables.Count).Select(match.TableLabel))}");
            Assert.GreaterOrEqual(match.DealTables.Count, 4, "the signing tables are on the navmesh");
            // Placed beside one of this map's tables (it used to aim at Detroit's, outside the After-Party's fence).
            Assert.IsTrue(match.ShadesOut.Value, "the Blackout Shades are out on the After-Party");
            Assert.Less(Mathf.Max(Mathf.Abs(match.ShadesAt.Value.x), Mathf.Abs(match.ShadesAt.Value.z)), 80f, $"inside the fence ({match.ShadesAt.Value})");
            log.Add($"escape windows {match.EscapeWindows.Count}; barricades {match.Barricades.Count}; gadgets {match.Gadgets.Count}; receipts {match.Receipts.Count}");
            Assert.GreaterOrEqual(match.EscapeWindows.Count, 3, "the Freak St houses have back windows to dive out of");
            Assert.Greater(match.Barricades.Count, 0, "barricades were planned");
            Assert.AreEqual(AfterPartyLayout.Gates.Length, ReceiptWorldPresenter.FindGates().Count, "four raid gates");
            var spots = (System.Collections.Generic.List<Vector3>)typeof(MatchStateNetwork)
                .GetField("_receiptSpots", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(match);
            int stashes = spots.Count(p => MapLandmarks.AfterParty.stashes.Any(s => Vector3.Distance(s.position, p) < 2.5f));
            log.Add($"receipt pool {spots.Count} ({stashes} landmark stashes of {MapLandmarks.AfterParty.stashes.Length})");
            Assert.GreaterOrEqual(stashes, MapLandmarks.AfterParty.stashes.Length - 3, "landmark stashes are in the receipt pool");

            // A leak at one of its phones (Diddy and the leaking guest's own brain paused for it).
            var all = Object.FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None).Where(c => c.IsSpawned).ToList();
            var diddy = all.Single(c => c.Role.Value == PlayerRole.Hunter);
            var hunterBrain = diddy.GetComponent<HunterBotController>(); hunterBrain.enabled = false;
            var guest = all.First(c => c.Role.Value == PlayerRole.Survivor && c.IsBot.Value && c.IsAlive.Value && !c.HasEscaped.Value);
            var tactics = guest.GetComponent<SurvivorTactics>(); if (tactics) tactics.enabled = false;
            int receipt = Enumerable.Range(0, match.Receipts.Count).First(i => match.Receipts[i].state == ReceiptState.Available);
            int leakedBefore = match.ReceiptsLeaked.Value;
            guest.TeleportServer(match.Receipts[receipt].position, 0); yield return null; yield return null;
            match.PhotographNowServer(guest, receipt);
            Assert.GreaterOrEqual(guest.CarriedReceipt.Value, 0, "photographed the evidence");
            Vector3 burned = match.TipLine(0);
            guest.TeleportServer(match.TipLineFront(0), match.TipYaw(0) + 180f); yield return null; yield return null;
            Assert.IsTrue(match.CanUseTipLine(guest, 0), "a caller stands in front of the booth");
            match.BeginUploadServer(guest, 0);
            yield return Until(() => match.ReceiptsLeaked.Value > leakedBefore, "the leak never went through", 15);
            yield return null;
            log.Add($"leaked at {MapLandmarks.AfterParty.PhoneLabel(burned)}; the line moved to {match.TipLineLabel(0)} {match.TipLine(0)}");
            Assert.Greater(Vector3.Distance(burned, match.TipLine(0)), 5f, "the burned phone moved to another landmark");
            hunterBrain.enabled = true; if (tactics) tactics.enabled = true;

            // Let the bots play for a while: everyone should cover ground on this map.
            var startAt = all.ToDictionary(c => c, c => c.transform.position);
            var travelled = all.ToDictionary(c => c, c => 0f);
            var last = all.ToDictionary(c => c, c => c.transform.position);
            float until = Time.realtimeSinceStartup + 45f;
            while (Time.realtimeSinceStartup < until && match.Phase.Value == MatchPhase.Playing)
            {
                foreach (var c in all) if (c) { travelled[c] += Vector3.Distance(last[c], c.transform.position); last[c] = c.transform.position; }
                yield return null;
            }
            foreach (var c in all) log.Add($"{c.PlayerNameNet.Value} ({c.Role.Value}) travelled {travelled[c]:F0} m from {startAt[c]:F0} to {c.transform.position:F0}");
            Assert.Greater(travelled[diddy], 15f, "AI Diddy moves around the After-Party");
            Assert.GreaterOrEqual(all.Count(c => c.Role.Value == PlayerRole.Survivor && c.IsBot.Value && travelled[c] > 10f), 2, "bot guests move around the After-Party");

            System.IO.Directory.CreateDirectory("Recordings/AfterParty_2026-10-26");
            System.IO.File.WriteAllLines("Recordings/AfterParty_2026-10-26/playtest.txt", log);
            Debug.Log("[AfterParty] " + string.Join("\n", log));
        }
    }
}
#endif
