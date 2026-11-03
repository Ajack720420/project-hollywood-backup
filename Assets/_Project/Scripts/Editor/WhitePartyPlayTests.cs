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
        // The New York level as a real solo match: the receipts game switches on with its own landmarks (phones up top and
        // down in the subway, the signing tables, the brownstones' back windows, barricades, the four police gates), the D
        // trains run to their timetable with their doors opening at the platforms, a guest caught on the tracks is thrown
        // back up onto the platform, a leak goes through at one of the map's phones, and the bots get around.
        [UnityTest, Timeout(900000)]
        public IEnumerator TheWhitePartyPlaysAReceiptsMatch()
        {
            SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            var start = SessionController.Instance.StartSoloAsync(WhitePartyLayout.Scene, SoloRole.Survivor, SoloDifficulty.Normal, 4, 27102);
            yield return Until(() => start.IsCompleted, "Solo host did not start");
            Assert.IsTrue(start.Result.success, start.Result.errorMessage);
            yield return Until(() => MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned, "The White Party did not load", 180);
            Assert.AreEqual(WhitePartyLayout.Scene, SceneManager.GetActiveScene().name);
            Assert.AreSame(MapLandmarks.WhiteParty, MapLandmarks.Current, "MapLandmarks follows the active scene");
            var match = MatchStateNetwork.Instance;
            yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Solo match did not start on its own", 150);
            Assert.IsTrue(match.ReceiptMode.Value, "the receipts game runs on the White Party");

            var log = new System.Collections.Generic.List<string>();
            var labels = MapLandmarks.WhiteParty.phones.Select(p => p.label).ToList();
            Vector3 a = match.TipLine(0), b = match.TipLine(1);
            log.Add($"phones {match.TipLineLabel(0)} {a} / {match.TipLineLabel(1)} {b}");
            CollectionAssert.Contains(labels, match.TipLineLabel(0)); CollectionAssert.Contains(labels, match.TipLineLabel(1));
            log.Add($"deal tables {match.DealTables.Count}: {string.Join(", ", Enumerable.Range(0, match.DealTables.Count).Select(match.TableLabel))}");
            Assert.GreaterOrEqual(match.DealTables.Count, 3, "the signing tables are on the navmesh");
            log.Add($"escape windows {match.EscapeWindows.Count} ({EscapeWindowPlanner.LastReport}); barricades {match.Barricades.Count}; gadgets {match.Gadgets.Count}; receipts {match.Receipts.Count}");
            Assert.GreaterOrEqual(match.EscapeWindows.Count, 3, "the brownstones have back windows to dive out of");
            Assert.AreEqual(WhitePartyLayout.Gates.Length, ReceiptWorldPresenter.FindGates().Count, "four police gates");
            Assert.IsNotNull(Object.FindFirstObjectByType<SnowfallPresenter>(), "it snows");
            var spots = (System.Collections.Generic.List<Vector3>)typeof(MatchStateNetwork)
                .GetField("_receiptSpots", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(match);
            int stashes = spots.Count(p => MapLandmarks.WhiteParty.stashes.Any(s => Vector3.Distance(s.position, p) < 2.5f));
            int below = spots.Count(WhitePartyLayout.InSubway);
            log.Add($"receipt pool {spots.Count} ({stashes} landmark stashes of {MapLandmarks.WhiteParty.stashes.Length}, {below} in the subway)");
            Assert.GreaterOrEqual(stashes, MapLandmarks.WhiteParty.stashes.Length - 4, "landmark stashes are in the receipt pool");
            Assert.Greater(below, 2, "receipts turn up in the subway too");

            // The trains: running to the timetable, doors open while one stands at a platform.
            var trains = SubwayTrainPresenter.Active;
            Assert.IsNotNull(trains, "the D train presenter runs");
            yield return Until(() => trains.Trains.Any(t => t.running), "no train came", 80);
            bool sawDoors = false; float waitDoors = Time.realtimeSinceStartup + 80f;
            while (!sawDoors && Time.realtimeSinceStartup < waitDoors)
            {
                for (int i = 0; i < trains.doorLeaves.Length; i++)
                    if ((trains.doorLeaves[i].localPosition - trains.doorRest[i]).magnitude > .4f) sawDoors = true;
                yield return null;
            }
            Assert.IsTrue(sawDoors, "a train opened its doors at a platform");
            log.Add($"trains: {string.Join(" / ", trains.Trains.Select(t => $"{(t.direction > 0 ? "E" : "W")} {t.phase} x {t.x:F1} doors {t.doors:F2}"))}");

            // A guest down on the tracks in front of a moving train gets thrown back up onto the platform.
            var all = Object.FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None).Where(c => c.IsSpawned).ToList();
            var diddy = all.Single(c => c.Role.Value == PlayerRole.Hunter);
            var hunterBrain = diddy.GetComponent<HunterBotController>(); hunterBrain.enabled = false;
            var guest = all.First(c => c.Role.Value == PlayerRole.Survivor && c.IsBot.Value && c.IsAlive.Value && !c.HasEscaped.Value);
            var tactics = guest.GetComponent<SurvivorTactics>(); if (tactics) tactics.enabled = false;
            int hitsBefore = SubwayTrainPresenter.HitsServer;
            float hitWait = Time.realtimeSinceStartup + 90f; bool placed = false;
            while (SubwayTrainPresenter.HitsServer == hitsBefore && Time.realtimeSinceStartup < hitWait)
            {
                var east = trains.Trains[0];
                // Wait for the eastbound train on its hop through the tunnel, then stand the guest on its track ahead of it.
                if (!placed && east.phase == SubwayRules.Phase.Hopping && east.speed > 3f && east.x < -10f)
                {
                    guest.TeleportServer(new Vector3(east.x + SubwayRules.TrainLength * .5f + 6f, WhitePartyLayout.TrackY + .05f, east.z), 270f);
                    placed = true;
                }
                if (placed && east.phase != SubwayRules.Phase.Hopping && SubwayTrainPresenter.HitsServer == hitsBefore) placed = false;
                yield return null;
            }
            Assert.Greater(SubwayTrainPresenter.HitsServer, hitsBefore, "the train hit the guest on its track");
            yield return Until(() => !guest.IsKnockedDown, "the guest never got up", 12);
            log.Add($"train hit: guest at {guest.transform.position} afterwards");
            Assert.Greater(guest.transform.position.y, WhitePartyLayout.TrackY + .5f, "thrown up off the tracks");

            // Riding: step aboard a train standing at the first stop of its run, vanish into the car, step off at the next.
            int boardingsBefore = SubwayTrainPresenter.BoardingsServer, letOffsBefore = SubwayTrainPresenter.LetOffsServer;
            SubwayDoor door = null; float boardWait = Time.realtimeSinceStartup + 90f;
            while (door == null && Time.realtimeSinceStartup < boardWait)
            {
                for (int t = 0; t < 2 && door == null; t++)
                    if (SubwayRules.CanBoard(trains.Trains[t]))
                        door = Object.FindObjectsByType<SubwayDoor>(FindObjectsSortMode.None).FirstOrDefault(d => d.train == t && d.car == 1);
                if (door == null) yield return null;
            }
            Assert.IsNotNull(door, "a train stood at a platform people can board from");
            var boardAt = door.transform.position + door.transform.right * 1.1f; boardAt.y = WhitePartyLayout.PlatformY + .05f;
            guest.TeleportServer(boardAt, 0f); yield return null; yield return null;
            Assert.IsTrue(door.CanInteract(guest), $"the guest at {guest.transform.position} can board through {door.transform.position}");
            int fromStation = trains.Trains[door.train].station;
            door.InteractServer(guest);
            Assert.IsTrue(guest.IsRidingTrain && guest.IsHidden.Value, "aboard and out of sight");
            Assert.AreEqual(boardingsBefore + 1, SubwayTrainPresenter.BoardingsServer);
            yield return Until(() => !guest.IsRidingTrain, "the rider was never let off", 45);
            Assert.AreEqual(letOffsBefore + 1, SubwayTrainPresenter.LetOffsServer);
            Assert.IsFalse(guest.IsHidden.Value);
            int arrivedAt = WhitePartyLayout.StationAt(guest.transform.position.x);
            log.Add($"rode the D from {WhitePartyLayout.StationNames[fromStation]} to {WhitePartyLayout.StationNames[arrivedAt]}, off at {guest.transform.position}");
            Assert.AreNotEqual(fromStation, arrivedAt, "let off at the other station");
            Assert.AreEqual(WhitePartyLayout.PlatformY, guest.transform.position.y, .5f, "on the platform");

            // A leak at one of its phones (Diddy and the leaking guest's own brain paused for it). By now the bots may have
            // taken every receipt that was out: wait for the next to be released.
            yield return Until(() => Enumerable.Range(0, match.Receipts.Count).Any(i => match.Receipts[i].state == ReceiptState.Available), "no receipt came out", 60);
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
            log.Add($"leaked at {MapLandmarks.WhiteParty.PhoneLabel(burned)}; the line moved to {match.TipLineLabel(0)} {match.TipLine(0)}");
            hunterBrain.enabled = true; if (tactics) tactics.enabled = true;

            // Let the bots play for a while: everyone should cover ground on this map.
            var startAt = all.ToDictionary(c => c, c => c.transform.position);
            var travelled = all.ToDictionary(c => c, c => 0f);
            var last = all.ToDictionary(c => c, c => c.transform.position);
            float minY = 0f;
            float until = Time.realtimeSinceStartup + 50f;
            while (Time.realtimeSinceStartup < until && match.Phase.Value == MatchPhase.Playing)
            {
                foreach (var c in all) if (c) { var d = Vector3.Distance(last[c], c.transform.position); if (d < 5f) travelled[c] += d; last[c] = c.transform.position; minY = Mathf.Min(minY, c.transform.position.y); }
                yield return null;
            }
            foreach (var c in all) log.Add($"{c.PlayerNameNet.Value} ({c.Role.Value}) travelled {travelled[c]:F0} m from {startAt[c]:F0} to {c.transform.position:F0}");
            log.Add($"lowest anyone went: {minY:F1}; footprints laid in the snow: {SnowfallPresenter.PrintsLaid}; train hits {SubwayTrainPresenter.HitsServer}, boardings {SubwayTrainPresenter.BoardingsServer}");
            Assert.Greater(travelled[diddy], 15f, "AI Diddy moves around the White Party");
            Assert.GreaterOrEqual(all.Count(c => c.Role.Value == PlayerRole.Survivor && c.IsBot.Value && travelled[c] > 10f), 2, "bot guests move around the White Party");

            System.IO.Directory.CreateDirectory("Recordings/WhiteParty_2026-10-27");
            System.IO.File.WriteAllLines("Recordings/WhiteParty_2026-10-27/playtest.txt", log);
            Debug.Log("[WhiteParty] " + string.Join("\n", log));
        }
    }
}
#endif
