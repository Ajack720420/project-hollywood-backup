#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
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
        // The slasher-woods map as a real solo match: the receipts game runs on it with its own landmarks (phones round the lake,
        // signing tables, back windows on the cabins and the ranger station, the four raid gates), it is lit at night (the moon at
        // its night gain, lamp glow), the lake can be swum in, a guest is slower in the woods than on the trail and Diddy isn't,
        // the bots move round it, and a leak goes through at one of its phones.
        [UnityTest, Timeout(900000)]
        public IEnumerator CristalLakePlaysAReceiptsMatch()
        {
            SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            var start = SessionController.Instance.StartSoloAsync(CristalLakeLayout.Scene, SoloRole.Survivor, SoloDifficulty.Normal, 4, 26106);
            yield return Until(() => start.IsCompleted, "Solo host did not start");
            Assert.IsTrue(start.Result.success, start.Result.errorMessage);
            yield return Until(() => MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned, "Cristal Lake did not load", 180);
            Assert.AreEqual(CristalLakeLayout.Scene, SceneManager.GetActiveScene().name);
            Assert.AreSame(MapLandmarks.CristalLake, MapLandmarks.Current, "MapLandmarks follows the active scene");
            var match = MatchStateNetwork.Instance;
            yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Solo match did not start on its own", 150);
            Assert.IsTrue(match.ReceiptMode.Value, "the receipts game runs on Cristal Lake");

            var log = new System.Collections.Generic.List<string>();
            var director = NightLightingDirector.Instance;
            Assert.IsNotNull(director, "the lighting director dresses the night map");
            Assert.IsFalse(director.Daylight, "it is 3 a.m.");
            var moon = RenderSettings.sun;
            Assert.IsNotNull(moon);
            log.Add($"moon {moon.intensity:F2}, ambient sky {RenderSettings.ambientSkyColor}, fog {RenderSettings.fogDensity:F4}, halos {director.HaloCount}");
            Assert.IsTrue(SwimWater.Any, "the lake can be swum in");
            Assert.IsNotNull(SwimWater.At(new Vector3(-20f, CristalLakeLayout.SwimTop, 10f)), "out in the lake is water");

            var labels = MapLandmarks.CristalLake.phones.Select(p => p.label).ToList();
            Vector3 a = match.TipLine(0), b = match.TipLine(1);
            log.Add($"phones {match.TipLineLabel(0)} {a} / {match.TipLineLabel(1)} {b}");
            CollectionAssert.Contains(labels, match.TipLineLabel(0)); CollectionAssert.Contains(labels, match.TipLineLabel(1));
            Assert.Greater(Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z)), 49f, "the phones are in different parts of the map");
            log.Add($"deal tables {match.DealTables.Count}: {string.Join(", ", Enumerable.Range(0, match.DealTables.Count).Select(match.TableLabel))}");
            Assert.GreaterOrEqual(match.DealTables.Count, 5, "the signing tables are on the navmesh");
            log.Add($"escape windows {match.EscapeWindows.Count}; barricades {match.Barricades.Count}; gadgets {match.Gadgets.Count}; receipts {match.Receipts.Count}; houses {HouseLayout.All.Count}");
            Assert.GreaterOrEqual(match.EscapeWindows.Count, 3, "the cabins and the ranger station have back windows to dive out of");
            Assert.AreEqual(CristalLakeLayout.Gates.Length, ReceiptWorldPresenter.FindGates().Count, "four raid gates");
            var spots = (System.Collections.Generic.List<Vector3>)typeof(MatchStateNetwork)
                .GetField("_receiptSpots", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(match);
            int stashes = spots.Count(p => MapLandmarks.CristalLake.stashes.Any(s => Vector3.Distance(s.position, p) < 2.5f));
            log.Add($"receipt pool {spots.Count} ({stashes} landmark stashes of {MapLandmarks.CristalLake.stashes.Length})");
            Assert.GreaterOrEqual(stashes, MapLandmarks.CristalLake.stashes.Length - 5, "landmark stashes are in the receipt pool");

            var all = Object.FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None).Where(c => c.IsSpawned).ToList();
            var diddy = all.Single(c => c.Role.Value == PlayerRole.Hunter);
            var hunterBrain = diddy.GetComponent<HunterBotController>(); hunterBrain.enabled = false;
            var guest = all.First(c => c.Role.Value == PlayerRole.Survivor && c.IsBot.Value && c.IsAlive.Value && !c.HasEscaped.Value);
            var tactics = guest.GetComponent<SurvivorTactics>(); if (tactics) tactics.enabled = false;
            // The woods rule: where a guest stands, the map's pace factor; Diddy has none.
            Assert.AreEqual(CristalLakeLayout.WoodsGuestSpeed, MapLandmarks.Current.GuestSpeedAt(new Vector3(-90f, 0f, 80f)));
            Assert.AreEqual(1f, MapLandmarks.Current.GuestSpeedAt(CristalLakeLayout.Trail(200f)));

            // A leak at one of its phones.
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
            log.Add($"leaked at {MapLandmarks.CristalLake.PhoneLabel(burned)}; the line moved to {match.TipLineLabel(0)} {match.TipLine(0)}");
            Assert.Greater(Vector3.Distance(burned, match.TipLine(0)), 5f, "the burned phone moved to another landmark");

            // Two guests at one Starlink (2026-11-22): the first upload going through must not move it out from under the
            // second, which used to be cancelled as the Starlink jumped across the lake. It waits, takes no new uploads, then moves.
            // The other bots sit this out (their own uploads would muddle which went through when).
            var second = all.First(c => c != guest && c.Role.Value == PlayerRole.Survivor && c.IsBot.Value && c.IsAlive.Value && !c.HasEscaped.Value);
            var benched = all.Select(c => c.GetComponent<SurvivorTactics>()).Where(t => t != null && t.enabled).ToList();
            foreach (var t in benched) t.enabled = false;
            foreach (var c in all) if (c.IsBot.Value && c.Role.Value == PlayerRole.Survivor) c.SetBotInputServer(Vector2.zero, c.transform.eulerAngles.y, false);
            var pieces = new System.Collections.Generic.List<int>();
            for (int i = 0; i < match.Receipts.Count && pieces.Count < 2; i++)
            {
                if (match.Receipts[i].state == ReceiptState.Available) { pieces.Add(i); continue; }
                if (match.Receipts[i].state != ReceiptState.Hidden) continue;
                var slot = match.Receipts[i]; slot.state = ReceiptState.Available; slot.position = spots[pieces.Count * 7 % spots.Count]; match.Receipts[i] = slot;
                pieces.Add(i);
            }
            Assert.AreEqual(2, pieces.Count, "two pieces to photograph");
            foreach (var (who, piece) in new[] { (guest, pieces[0]), (second, pieces[1]) })
            {
                who.TeleportServer(match.Receipts[piece].position, 0); yield return null; yield return null;
                match.PhotographNowServer(who, piece);
                Assert.Greater(who.Photos.Value, 0, $"{who.PlayerNameNet.Value} photographed the evidence");
            }
            Vector3 shared = match.TipLine(0);
            Vector3 open = Quaternion.Euler(0f, match.TipYaw(0), 0f) * Vector3.forward;
            guest.TeleportServer(match.TipLine(0) + open * 1.2f, match.TipYaw(0) + 180f);
            second.TeleportServer(match.TipLine(0) + open * 2.2f, match.TipYaw(0) + 180f); yield return null; yield return null;
            match.BeginUploadServer(guest, 0);
            // (Game time: WaitForSeconds does not wait in these editor-run tests.)
            float begunAt = Time.time; yield return new WaitUntil(() => Time.time > begunAt + 1.2f);
            match.BeginUploadServer(second, 0);
            Assert.IsTrue(match.IsUploading(guest) && match.IsUploading(second), "both are uploading at the same Starlink");
            // The first one's photos go through (its phone empties); the second is still sending.
            string dropped = null;
            for (float waitUntil = Time.time + 15f; guest.Photos.Value > 0 && Time.time < waitUntil; )
            {
                if (dropped == null && !match.IsUploading(second))
                    dropped = $"second's upload stopped at {Time.time:F1}: {Vector3.Distance(second.transform.position, match.TipLine(0)):F2} m from the Starlink, " +
                        $"canAct {second.CanActServer} hidden {second.IsHidden.Value} carried {second.CarriedReceipt.Value} photos {second.Photos.Value} health {second.Health.Value} shook {second.ShookRemaining.Value:F1}";
                yield return null;
            }
            Assert.AreEqual(0, guest.Photos.Value, "the first of the pair never went through");
            Assert.IsNull(dropped, "the second upload stopped before the first went through");
            yield return null;
            if (match.Raid.Value == RaidStage.None)
            {
                Assert.AreEqual(shared, match.TipLine(0), "the Starlink waits for the teammate still uploading");
                Assert.IsTrue(match.IsUploading(second), "the second upload carries on");
                Assert.IsTrue(match.TipLineBurning(0), "and it takes no new uploads meanwhile");
                yield return Until(() => second.Photos.Value == 0, "the second of the pair never went through", 15);
                yield return null; yield return null;
                Assert.Greater(Vector3.Distance(shared, match.TipLine(0)), 5f, "then it moves");
                Assert.IsFalse(match.TipLineBurning(0));
                log.Add($"two at one Starlink: both uploads went through, then it moved to {match.TipLineLabel(0)}");
            }
            foreach (var t in benched) if (t && t != tactics) t.enabled = true;

            // The generator: Diddy pulls the breaker, the camp goes dark (the moon doesn't) and guests are slow outdoors; a guest
            // cranks it back to life. The other bots sit this out so the test's guest is the one at the crank.
            var paused = all.Select(c => c.GetComponent<SurvivorTactics>()).Where(t => t != null && t.enabled).ToList();
            foreach (var t in paused) t.enabled = false;
            var generator = GeneratorInteractable.Instance;
            Assert.IsNotNull(generator, "the generator is in the shed");
            Assert.IsFalse(GeneratorRules.PowerOut, "the lights are on to begin with");
            generator.ReadyAt.Value = 0;
            diddy.TeleportServer(generator.UsePoint, 270f); yield return null; yield return null;
            Assert.IsTrue(generator.CanInteract(diddy), "Diddy can reach the breaker");
            generator.InteractServer(diddy);
            Assert.IsTrue(generator.PowerOutNet.Value, "the power is cut");
            yield return new WaitForSecondsRealtime(1.8f);
            Assert.IsTrue(GeneratorRules.PowerOut, "every peer knows");
            var presenter = Object.FindFirstObjectByType<PartyEventPresenter>();
            Assert.IsNotNull(presenter);
            Assert.Greater(presenter.Darkness, .9f, "the camp's lights went out");
            Assert.Greater(moon.intensity, .5f, "the moon doesn't run on the camp's mains");
            var dressing = Object.FindFirstObjectByType<PowerCutDressing>();
            Assert.IsNotNull(dressing); Assert.Greater(dressing.renderers.Length, 5, "string bulbs and windows go dark with it");
            Assert.AreEqual(GeneratorRules.DarkGuestSpeed, MapLandmarks.Current.GuestSpeedAt(CristalLakeLayout.Trail(200f)), "guests are slow on the trail in the dark");
            log.Add($"power cut: darkness {presenter.Darkness:F2}, moon {moon.intensity:F2}, {dressing.renderers.Length} glowing renderers dressed");
            diddy.TeleportServer(new Vector3(0f, .1f, 100f), 0f); yield return null;
            guest.TeleportServer(generator.UsePoint, 270f); yield return null; yield return null;
            Assert.IsTrue(generator.CanInteract(guest), "a guest can reach the generator");
            generator.InteractServer(guest);
            Assert.AreEqual(guest.NetworkObjectId, generator.Cranker.Value, "the guest is cranking");
            float crankStarted = Time.realtimeSinceStartup;
            yield return Until(() => !generator.PowerOutNet.Value, "the guest never got the generator going", 15);
            log.Add($"cranked back in {Time.realtimeSinceStartup - crankStarted:F1} s");
            Assert.Greater(generator.ReadyIn, GeneratorRules.CooldownSeconds - 5f, "Diddy has to wait to cut it again");
            yield return new WaitForSecondsRealtime(2.5f);
            Assert.Less(presenter.Darkness, .1f, "the lights came back");
            Assert.AreEqual(1f, MapLandmarks.Current.GuestSpeedAt(CristalLakeLayout.Trail(200f)));
            foreach (var t in paused) if (t) t.enabled = true;
            hunterBrain.enabled = true;

            // A carry that gets nowhere (2026-11-22 bench: he stood 9 m north of the VIP clearing's table for 200 s with a guest
            // on his shoulder): from that spot, within half a minute he has either sat them down, written the table off and
            // carried them elsewhere, or put them down; never still stood there carrying.
            if (UnityEngine.AI.NavMesh.SamplePosition(new Vector3(-61.1f, .1f, 69.3f), out var stuckSpot, 2f, UnityEngine.AI.NavMesh.AllAreas) && match.DealActive)
            {
                diddy.TeleportServer(stuckSpot.position + Vector3.up * .05f, 180f);
                guest.TeleportServer(stuckSpot.position + Vector3.up * .05f + Vector3.forward * 1.1f, 180f);
                yield return null; yield return null; yield return null;
                if (!guest.IsDowned) { guest.DownServer(diddy.OwnerClientId); float downAt = Time.time; yield return new WaitUntil(() => Time.time > downAt + DealRules.FallSeconds + .3f); }
                if (guest.IsDowned) { diddy.TeleportServer(guest.transform.position + Vector3.back * 1.2f, 0f); yield return null; yield return null; yield return null; }
                if (guest.IsDowned && diddy.TryPickUpGuestServer(guest))
                {
                    Vector3 from = diddy.transform.position; float carryStarted = Time.time;
                    yield return Until(() => !diddy.IsCarryingGuest || Vector3.Distance(diddy.transform.position, from) > 6f, "AI Diddy stood carrying a guest where the VIP clearing held him", 40);
                    log.Add($"carry from the VIP clearing's north side: {(diddy.IsCarryingGuest ? "still carrying, moved on" : guest.IsTabled ? "sat them down" : "put them down")} after {Time.time - carryStarted:F1} s, {hunterBrain.CarryStalls} table(s) written off");
                }
                else log.Add($"carry check skipped: downed {guest.IsDowned}, picked up {diddy.IsCarryingGuest}");
            }
            if (tactics) tactics.enabled = true;

            // Let the bots play for a while: everyone should cover ground on this map.
            var startAt = all.ToDictionary(c => c, c => c.transform.position);
            var travelled = all.ToDictionary(c => c, c => 0f);
            var last = all.ToDictionary(c => c, c => c.transform.position);
            float until = Time.realtimeSinceStartup + 50f;
            while (Time.realtimeSinceStartup < until && match.Phase.Value == MatchPhase.Playing)
            {
                foreach (var c in all) if (c) { travelled[c] += Vector3.Distance(last[c], c.transform.position); last[c] = c.transform.position; }
                yield return null;
            }
            foreach (var c in all) log.Add($"{c.PlayerNameNet.Value} ({c.Role.Value}) travelled {travelled[c]:F0} m from {startAt[c]:F0} to {c.transform.position:F0}{(c.IsSwimming ? " (swimming)" : "")}");
            Assert.Greater(travelled[diddy], 15f, "AI Diddy moves around Cristal Lake");
            Assert.GreaterOrEqual(all.Count(c => c.Role.Value == PlayerRole.Survivor && c.IsBot.Value && travelled[c] > 10f), 2, "bot guests move around Cristal Lake");

            var crowd = Object.FindObjectsByType<AmbientNpc>(FindObjectsSortMode.None);
            log.Add($"crowd {crowd.Length}: " + string.Join(", ", crowd.GroupBy(n => n.CurrentKey ?? "none").Select(g => g.Key + " x" + g.Count())));
            Assert.GreaterOrEqual(crowd.Length, 12, "the white party's guests are on the map");
            Assert.IsTrue(crowd.All(n => n.enabled && n.CurrentKey != null), "every crowd member found its rig and is playing a clip");

            System.IO.Directory.CreateDirectory("Recordings/CristalLake_2026-11-06");
            System.IO.File.WriteAllLines("Recordings/CristalLake_2026-11-06/playtest.txt", log);
            Debug.Log("[CristalLake] " + string.Join("\n", log));
        }

        // Swimming in the lake (2026-11-09): a swimmer sinks to the shoulders (the lake's swim floor was half a metre down, so
        // bodies rode hip-high), and a swimmer pushing at the dock head hauls out onto it (every edge over a step high was a wall
        // from the water; the footage swimmer spent a minute against this one).
        [UnityTest, Timeout(600000)]
        public IEnumerator CristalLakeSwimmerHaulsOutOntoTheDock()
        {
            SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            var start = SessionController.Instance.StartSoloAsync(CristalLakeLayout.Scene, SoloRole.Survivor, SoloDifficulty.Normal, 4, 26107);
            yield return Until(() => start.IsCompleted, "Solo host did not start");
            Assert.IsTrue(start.Result.success, start.Result.errorMessage);
            yield return Until(() => MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned, "Cristal Lake did not load", 180);
            var match = MatchStateNetwork.Instance;
            yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Solo match did not start on its own", 150);
            var me = NetworkPlayerCharacter.LocalPlayer;
            Assert.IsNotNull(me, "the local player");

            // In the lake just north of the dock head, facing it (south).
            var inWater = new Vector3(0f, CristalLakeLayout.SwimTop + .02f, CristalLakeLayout.DockHead.maxZ + .9f);   // (clear of the bench at x -3.6)
            Assert.IsNotNull(SwimWater.At(inWater), "beside the dock head is water");
            me.TeleportServer(inWater, 180f);
            float until = Time.time + 1.5f;
            while (Time.time < until) { me.SetReviewPredictionInput(Vector2.zero, 180f, false, false); yield return null; }
            Assert.IsTrue(me.IsSwimming, "swimming beside the dock");
            var water = SwimWater.At(me.transform.position);
            // (The characters are driven by baked clips, not a humanoid Animator: find the head bone by name.)
            Transform head = null;
            foreach (var bone in me.GetComponentsInChildren<Transform>())
                if (bone.name.EndsWith("Head", System.StringComparison.OrdinalIgnoreCase) || bone.name.EndsWith("head", System.StringComparison.Ordinal)) { head = bone; break; }
            Assert.IsNotNull(head, "the character has a head bone");
            yield return null;
            if (head != null)
            {
                float above = head.position.y - water.waterline;
                Debug.Log($"[CristalLake] treading water: head {above:F2} m over the waterline");
                Assert.Less(above, .6f, "treading water the head is near the surface, not riding a metre out of it");
            }

            // The water answers: rings round the swimmer while they tread water.
            var fx = me.GetComponent<SwimPresentation>();
            Assert.IsNotNull(fx, "every character has the swim presentation");
            Debug.Log($"[CristalLake] treading: {fx.LiveRipples} ripples, {fx.LiveSpray} spray");
            Assert.Greater(fx.LiveRipples, 0, "ripples spread round a swimmer treading water");
            Assert.Greater(SwimWaves.ActiveSources, 0, "the swimmer is a wave source for the water shaders");

            // Push at the dock head: out of the water and onto the deck within a few seconds.
            until = Time.time + 4f;
            var motion = DriverOf(me);
            bool climbClip = false;
            while (Time.time < until && (me.IsSwimming || me.IsVaulting))
            {
                me.SetReviewPredictionInput(new Vector2(0f, 1f), 180f, false, false);
                yield return null;
                climbClip |= motion != null && motion.CurrentKey == "swim_out";
            }
            for (int i = 0; i < 20; i++) { me.SetReviewPredictionInput(Vector2.zero, 180f, false, false); yield return null; }
            Debug.Log($"[CristalLake] after pushing at the dock head: {me.transform.position}, swimming {me.IsSwimming}");
            if (me.IsSwimming)
            {
                var cc = me.GetComponent<CharacterController>();
                bool edge = SwimRules.FindHaulOut(me.transform.position, Vector3.back, SwimWater.At(me.transform.position).waterline, cc.radius, cc.height, me.transform, out var landing, out var what);
                Debug.Log($"[CristalLake] haul-out from here: {edge} landing {landing} over {(what ? what.name : "nothing")}, occupiable {(edge && GameplayPhysics.CanOccupy(landing + Vector3.up * .03f, cc.height, cc.radius, me.transform))}");
                for (float h = .05f; h < 1.2f; h += .2f)
                {
                    var o = new Vector3(me.transform.position.x, SwimWater.At(me.transform.position).waterline + h, me.transform.position.z);
                    Debug.Log($"[CristalLake]   ray at +{h:F2}: " + string.Join(", ", System.Linq.Enumerable.Select(Physics.RaycastAll(o, Vector3.back, 1.2f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore), x => $"{x.collider.name} {x.distance:F2}")));
                }
            }
            Assert.IsFalse(me.IsSwimming, "hauled out of the water");
            if (motion != null) Assert.IsTrue(climbClip, "the climb out plays swim_out, not the box vault");
            Debug.Log($"[CristalLake] out of the water: {fx.LiveRipples} ripples, {fx.LiveSpray} spray");
            Assert.Greater(fx.LiveSpray, 0, "water pours and drips off a swimmer climbing out");
            Assert.Greater(me.transform.position.y, CristalLakeLayout.DockY - .1f, "standing on the dock");
            Assert.Less(me.transform.position.z, CristalLakeLayout.DockHead.maxZ + .1f, "on the dock head, not back in the lake");
        }
    }
}
#endif
