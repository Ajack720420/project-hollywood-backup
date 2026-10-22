#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Editor.Expansion;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ProjectHollywood.Editor.Tests
{
    // Expanded Detroit district: real controllers, bots, doors and hiding spots in a hosted match.
    public sealed partial class ControllerMenuPlayTests
    {
        const string ExpansionReport = "Recordings/ExpansionStudy/Build";

        IEnumerator StartExpandedMatch(ushort port)
        {
            SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            SessionController.Instance.preferredRole = PlayerRole.Hunter;
            var host = SessionController.Instance.StartLocalHostAsync("127.0.0.1", port, "DetroitNeighborhood");
            yield return Until(() => host.IsCompleted, "Host startup timed out");
            Assert.IsTrue(host.Result.success, host.Result.errorMessage);
            yield return UntilNeighborhoodLoaded();
            var match = MatchStateNetwork.Instance;
            NetworkPlayerCharacter.LocalPlayer.SetLobbyReadyRpc(true);
            var survivor = match.SpawnBotSurvivorServer();
            Assert.IsNotNull(survivor);
            survivor.GetComponent<SurvivorTactics>().enabled = false;
            match.RequestAdvanceRoundOrEndServerRpc(); yield return null;
            match.RequestAdvanceRoundOrEndServerRpc(); yield return null;
            yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Expanded match did not start");
        }

        static NetworkPlayerCharacter BotSurvivor() => Object.FindObjectsByType<NetworkPlayerCharacter>().First(p => p.Role.Value == PlayerRole.Survivor);
        static Transform MansionRoot => GameObject.Find(ExpansionMansion.RootName).transform;
        static Vector3 MS(float x, float y, float z) => MansionRoot.TransformPoint(new Vector3(x, y + .05f, z));

        static IEnumerator Tour(NetworkPlayerCharacter actor, (string name, Vector3 point)[] stops, List<string> log, string role)
        {
            var route = actor.GetComponent<BotPathFollower>();
            foreach (var (name, point) in stops)
            {
                float realStart = Time.realtimeSinceStartup, gameStart = Time.time; int doors = route.DoorsCrossed;
                Assert.IsTrue(route.SetDestination(point, true), $"{role}: no route to {name} from {actor.transform.position}");
                while (!route.Reached && Time.realtimeSinceStartup < realStart + 90)
                {
                    if (!route.HasRoute) route.SetDestination(point, true);
                    route.Tick(true); yield return null;
                }
                string line = $"{role} -> {name}: {(route.Reached ? "reached" : "FAILED")} in {Time.time - gameStart:F1} s game time, doors crossed {route.DoorsCrossed - doors}, recoveries {route.Recoveries}, at {actor.transform.position:F1}";
                log.Add(line); Debug.Log("[ExpansionPlay] " + line);
                Assert.IsTrue(route.Reached, line);
            }
        }

        [UnityTest, Timeout(1500000)]
        public IEnumerator ExpansionBotsRouteThroughEveryDestination()
        {
            yield return StartExpandedMatch(7886);
            var hunter = NetworkPlayerCharacter.LocalPlayer; var survivor = BotSurvivor();
            hunter.IsBot.Value = true; hunter.GetComponent<HunterBotController>().enabled = false;
            // Starts are random now: park the survivor's body out of every route the hunter walks (it could be in a doorway).
            survivor.TeleportServer(new Vector3(46, .1f, 2), 90); yield return null;
            var log = new List<string>();
            var hunterStops = new (string, Vector3)[]
            {
                ("restaurant dining (front double doors)", ExpansionRestaurant.Local(4.5f, -5.5f, .05f)),
                ("restaurant kitchen (around the counter)", ExpansionRestaurant.Local(-2f, -14.4f, .05f)),
                ("restaurant rear yard (service door)", new Vector3(83, .05f, 20)),
                ("Wal-Debt loading court", new Vector3(94, .05f, -31)),
                ("Wal-Debt stockroom (loading door)", ExpansionStore.Local(-9f, 25.3f, .05f)),
                ("Wal-Debt sales floor (stockroom door)", ExpansionStore.Local(-5f, 13.8f, .05f)),
                ("Wal-Debt security nook", ExpansionStore.Local(10f, 24f, .05f)),
                ("Wal-Debt front walk (storefront door)", new Vector3(59.6f, .05f, -30)),
                ("mansion forecourt", new Vector3(10, .05f, 80)),   // estate moved 30 m north (EstateSpacingPass)
                ("mansion foyer (front door)", MS(-17, -3.6f, 28)),
                ("mansion upstairs bedroom (stairs)", MS(-44, 1.4f, 12)),
                ("mansion lower level (stairs)", MS(-42, -10.2f, 28)),
                ("mansion main hall", MS(-20, -3.6f, 12)),
                ("mansion arcade (game room door)", MS(-34, -3.6f, -11)),
                ("mansion east garden", new Vector3(48, .05f, 126)),
            };
            yield return Tour(hunter, hunterStops, log, "hunter");
            survivor.TeleportServer(new Vector3(46, .1f, 2), 90);
            yield return null;
            var survivorStops = new (string, Vector3)[]
            {
                ("restaurant kitchen", ExpansionRestaurant.Local(-2f, -14.4f, .05f)),
                ("restaurant rear yard", new Vector3(83, .05f, 20)),
                ("Wal-Debt stockroom (loading door)", ExpansionStore.Local(-9f, 25.3f, .05f)),
                ("Wal-Debt apparel corner", ExpansionStore.Local(9f, 14f, .05f)),
                ("mansion foyer", MS(-17, -3.6f, 28)),
                ("mansion upstairs bath", MS(-46, 1.4f, 26)),
            };
            yield return Tour(survivor, survivorStops, log, "survivor");
            Directory.CreateDirectory(ExpansionReport);
            File.WriteAllLines(ExpansionReport + "/play_routes.txt", log);
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator ExpansionDoorsAndHidingSpotsWork()
        {
            yield return StartExpandedMatch(7887);
            var hunter = NetworkPlayerCharacter.LocalPlayer; var survivor = BotSurvivor();
            var log = new List<string>();
            var doors = Object.FindObjectsByType<DoorInteractable>().Where(d => d.transform.IsChildOf(MansionRoot) || d.name.StartsWith("Combover") || d.name.StartsWith("Wal-Debt")).ToList();
            Assert.GreaterOrEqual(doors.Count, 15);
            foreach (var door in doors)
            {
                Assert.IsTrue(door.IsSpawned, $"door {door.name} was not spawned by the scene's network load");
                Assert.IsNotNull(door.blockingCollider, $"door {door.name} has no blocking collider");
                var centre = door.blockingCollider.bounds.center; var normal = Vector3.Cross(Vector3.up, (centre - door.hingePivot.position).normalized).normalized;
                var stand = centre + normal * 1.2f; stand.y = ExpansionBuilder.FloorBelow(stand + Vector3.up * .5f).y + .05f;
                hunter.TeleportServer(stand, Quaternion.LookRotation(-normal).eulerAngles.y);
                yield return null; yield return null;
                bool before = door.IsOpen.Value;
                door.InteractServer(hunter);
                int frames = Time.frameCount;
                yield return new WaitUntil(() => door.HasTraversalClearance || Time.frameCount > frames + 240);
                bool opened = door.IsOpen.Value && door.HasTraversalClearance;
                door.InteractServer(hunter);
                frames = Time.frameCount; yield return new WaitUntil(() => Time.frameCount > frames + 60);
                bool closed = !door.IsOpen.Value;
                string line = $"door {door.name}: was open {before}, opened {opened}, closed again {closed}";
                log.Add(line); Assert.IsTrue(opened && closed, line);
            }
            var spots = Object.FindObjectsByType<HidingSpotInteractable>().Where(s => !s.name.StartsWith("HidingSpot_House_") && !s.name.StartsWith("HidingSpot_Yard_")).ToList();
            Assert.GreaterOrEqual(spots.Count, 9);
            foreach (var spot in spots)
            {
                Assert.IsTrue(spot.IsSpawned, $"hiding spot {spot.spotDisplayName} was not spawned");
                if (spot.accessVolume != null)
                {
                    yield return WalkInClosetCycle(spot, survivor, hunter, log);
                    continue;
                }
                survivor.TeleportServer(spot.entryPoint.position + Vector3.up * .05f, spot.transform.eulerAngles.y + 180);
                hunter.TeleportServer(spot.entryPoint.position + spot.transform.right * 2.4f, 0);
                yield return null; yield return null;
                Assert.IsTrue(spot.CanInteract(survivor), $"{spot.spotDisplayName}: survivor cannot hide from the entry point");
                spot.InteractServer(survivor); yield return null;
                bool hidden = survivor.IsHidden.Value && spot.IsOccupied.Value;
                hunter.TeleportServer(spot.entryPoint.position, spot.transform.eulerAngles.y + 180); yield return null; yield return null;
                bool searchable = spot.CanInteract(hunter);
                spot.InteractServer(hunter); yield return null;
                bool flushed = !survivor.IsHidden.Value && !spot.IsOccupied.Value && GameplayPhysics.CanOccupy(survivor.transform.position, 1.8f, .38f, survivor.transform);
                hunter.TeleportServer(spot.entryPoint.position + spot.transform.right * 3.5f, 0);
                survivor.TeleportServer(spot.entryPoint.position + Vector3.up * .05f, 0); yield return null; yield return null;
                spot.InteractServer(survivor); yield return null;
                bool rehid = survivor.IsHidden.Value;
                spot.InteractServer(survivor); yield return null;
                bool exited = !survivor.IsHidden.Value && GameplayPhysics.CanOccupy(survivor.transform.position, 1.8f, .38f, survivor.transform);
                string line = $"hiding {spot.spotDisplayName}: hid {hidden}, hunter can search {searchable}, flushed to clear ground {flushed}, re-hid {rehid}, exited cleanly {exited}";
                log.Add(line); Assert.IsTrue(hidden && searchable && flushed && rehid && exited, line);
            }
            Directory.CreateDirectory(ExpansionReport);
            File.WriteAllLines(ExpansionReport + "/play_doors_hiding.txt", log);
        }

        // Architectural closets (spots with an access volume) are entered physically: open the closet door from the
        // entry point, step inside to the hidden point, then hide. The hunter searches through the closet door.
        static IEnumerator WalkInClosetCycle(HidingSpotInteractable spot, NetworkPlayerCharacter survivor, NetworkPlayerCharacter hunter, List<string> log)
        {
            var door = spot.GetComponentInChildren<BuiltInClosetDoor>();
            Assert.IsNotNull(door, $"{spot.spotDisplayName}: closet with an access volume has no closet door");
            Assert.IsTrue(door.IsSpawned, $"{spot.spotDisplayName}: closet door was not spawned");
            survivor.TeleportServer(spot.entryPoint.position + Vector3.up * .05f, spot.transform.eulerAngles.y + 180);
            hunter.TeleportServer(spot.entryPoint.position + spot.transform.right * 2.4f, 0);
            yield return null; yield return null; Physics.SyncTransforms();
            Assert.IsFalse(spot.CanInteract(survivor), $"{spot.spotDisplayName}: hiding through the closed closet wall must be rejected");
            IEnumerator StepInside()
            {
                if (!door.IsOpen.Value)
                {
                    Assert.IsTrue(door.CanInteract(survivor), $"{spot.spotDisplayName}: survivor cannot open the closet door from the entry point");
                    door.InteractServer(survivor);
                }
                int f = Time.frameCount;
                yield return new WaitUntil(() => door.HasTraversalClearance || Time.frameCount > f + 240);
                Assert.IsTrue(door.HasTraversalClearance, $"{spot.spotDisplayName}: closet door did not open");
                yield return WalkClosetActor(survivor, spot.hiddenPoint.position);
            }
            yield return StepInside();
            Assert.IsTrue(spot.CanInteract(survivor), $"{spot.spotDisplayName}: survivor cannot hide from inside the closet");
            spot.InteractServer(survivor); yield return null;
            bool hidden = survivor.IsHidden.Value && spot.IsOccupied.Value;
            hunter.TeleportServer(spot.entryPoint.position + door.transform.forward * .6f, spot.transform.eulerAngles.y + 180); yield return null; yield return null; Physics.SyncTransforms();
            bool searchable = door.CanInteract(hunter);
            door.InteractServer(hunter); yield return null;
            bool flushed = !survivor.IsHidden.Value && !spot.IsOccupied.Value && GameplayPhysics.CanOccupy(survivor.transform.position, 1.8f, .38f, survivor.transform);
            hunter.TeleportServer(spot.entryPoint.position + spot.transform.right * 3.5f, 0);
            survivor.TeleportServer(spot.entryPoint.position + Vector3.up * .05f, 0); yield return null; yield return null; Physics.SyncTransforms();
            yield return StepInside();
            spot.InteractServer(survivor); yield return null;
            bool rehid = survivor.IsHidden.Value;
            spot.InteractServer(survivor); yield return null;
            bool exited = !survivor.IsHidden.Value && GameplayPhysics.CanOccupy(survivor.transform.position, 1.8f, .38f, survivor.transform);
            string line = $"hiding {spot.spotDisplayName} (walk-in): hid {hidden}, hunter can search through the door {searchable}, flushed to clear ground {flushed}, re-hid {rehid}, exited cleanly {exited}";
            log.Add(line); Assert.IsTrue(hidden && searchable && flushed && rehid && exited, line);
        }

        static IEnumerator GameFrames(int n) { int f = Time.frameCount; yield return new WaitUntil(() => Time.frameCount > f + n); }
        static IEnumerator GameSeconds(float s) { float t = Time.time; yield return new WaitUntil(() => Time.time > t + s); }
        static Vector3 FloorAt(Vector3 p) => ExpansionBuilder.FloorBelow(p + Vector3.up * .3f) + Vector3.up * .05f;
        static void Recover(NetworkPlayerCharacter p) { p.IsStunned.Value = false; p.StunRemaining.Value = 0; }

        // One 1080p frame from the gameplay camera after it has settled on the local player.
        static IEnumerator CaptureShopView(string name)
        {
            yield return GameFrames(45);
            var camera = Camera.main; Assert.IsNotNull(camera, "No gameplay camera");
            var rt = new RenderTexture(1920, 1080, 24); rt.Create();
            var old = camera.targetTexture; camera.targetTexture = rt; camera.Render();
            var prev = RenderTexture.active; RenderTexture.active = rt;
            var tex = new Texture2D(1920, 1080, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0); tex.Apply();
            RenderTexture.active = prev; camera.targetTexture = old;
            Directory.CreateDirectory(ExpansionCapture.Output);
            File.WriteAllBytes(Path.Combine(ExpansionCapture.Output, "shop_" + name + ".png"), tex.EncodeToPNG());
            Object.Destroy(tex); rt.Release(); Object.Destroy(rt);
        }

        // Restaurant and Wal-Debt items in a hosted match: pickup rules, then each item's effect on the real systems.
        [UnityTest, Timeout(900000)]
        public IEnumerator ExpansionShopItemsWork()
        {
            yield return StartExpandedMatch(7889);
            var hunter = NetworkPlayerCharacter.LocalPlayer; var survivor = BotSurvivor();
            var log = new List<string>();
            WorldItemPickup Item(string name) => Object.FindObjectsByType<WorldItemPickup>().Single(p => p.name == name);
            // Open ground in the service court for the combat checks.
            Vector3 court = FloorAt(new Vector3(103, 0, -14));
            IEnumerator Collect(string name)
            {
                var item = Item(name); Vector3 spot = FloorAt(item.transform.position);
                hunter.TeleportServer(spot, 0); yield return GameFrames(3);
                Assert.IsTrue(item.IsAvailable.Value && !item.CanInteract(hunter), $"{name}: the hunter must not take survivor items");
                hunter.TeleportServer(court + Vector3.left * 6, 90);
                survivor.TeleportServer(spot, 0); yield return GameFrames(3);
                // Walking into a pickup collects it, except energy drinks and melee swaps, which are always a choice.
                if (item.itemType == PickupItemType.EnergyDrink) Assert.IsTrue(item.IsAvailable.Value, "energy drink was drunk by walking into it");
                if (item.itemType == PickupItemType.Spatula && survivor.BatDurability.Value > 0) Assert.IsTrue(item.IsAvailable.Value, "walking into the spatula swapped the bat");
                if (item.IsAvailable.Value)
                {
                    Assert.IsTrue(item.CanInteract(survivor), $"{name}: survivor cannot take it from its own spot");
                    item.InteractServer(survivor); yield return GameFrames(1);
                }
                Assert.IsFalse(item.IsAvailable.Value, $"{name}: still available after pickup");
                Assert.AreEqual(UniqueItemRules.RespawnSeconds, item.respawnSeconds, $"{name}: shop items respawn slowly");
            }

            // The items where players find them (the camera follows the local hunter).
            survivor.TeleportServer(court + Vector3.right * 4, 0);
            hunter.TeleportServer(FloorAt(ExpansionRestaurant.Local(0f, -11.6f)), 90); yield return CaptureShopView("restaurant_cook_line");
            hunter.TeleportServer(FloorAt(ExpansionStore.Local(-13f, 7.4f)), 90); yield return CaptureShopView("store_cooler_drink");
            hunter.TeleportServer(FloorAt(ExpansionStore.Local(11f, 21.6f)), 90); yield return CaptureShopView("store_nook_helmet");

            // Spatula: swaps out a held bat (survivors usually spawn with one), stuns and shoves the hunter, three smacks.
            survivor.BatDurability.Value = 2;
            yield return Collect("Combover_Griddle_Spatula");
            Assert.AreEqual(UniqueItemRules.SpatulaHits, survivor.SpatulaDurability.Value);
            Assert.AreEqual(0, survivor.BatDurability.Value, "the spatula replaces the bat in the melee slot");
            var bat = Object.FindObjectsByType<WorldItemPickup>().Where(p => p.itemType == PickupItemType.BaseballBat && p.IsAvailable.Value).First();
            survivor.TeleportServer(FloorAt(bat.transform.position), 0); yield return GameFrames(3);
            Assert.IsTrue(bat.IsAvailable.Value && survivor.HoldingSpatula, "walking into a bat swapped out the spatula");
            Assert.IsTrue(bat.CanInteract(survivor), "a deliberate swap back to the bat is allowed");
            survivor.TeleportServer(court, 0); hunter.TeleportServer(court + Vector3.forward * 1.5f, 180); yield return GameFrames(3);
            survivor.EquippedSurvivorWeapon.Value = SurvivorWeapon.Bat;
            Vector3 before = hunter.transform.position;
            survivor.PerformPrimaryAttackServer();
            yield return new WaitUntil(() => hunter.IsStunned.Value || survivor.ActionElapsed > 1.5f);
            float shove = Vector3.Distance(before, hunter.transform.position);
            log.Add($"spatula: hunter stunned {hunter.IsStunned.Value} for {hunter.StunRemaining.Value:F1} s, shoved {shove:F2} m, smacks left {survivor.SpatulaDurability.Value}");
            Assert.IsTrue(hunter.IsStunned.Value && shove > 1.2f && survivor.SpatulaDurability.Value == UniqueItemRules.SpatulaHits - 1, log[log.Count - 1]);
            Recover(hunter);

            // Cooking oil: wipes current baby oil and fills the jug; a spill leaves a slick behind the guest, standing in it is
            // fine, running through it slips Diddy (once per slick).
            survivor.TeleportServer(court, 0); yield return GameFrames(2);
            survivor.ApplyOilSlowServer(10); Assert.IsTrue(survivor.IsOilSlowed.Value);
            yield return Collect("Combover_Fryer_CookingOil");
            bool wiped = !survivor.IsOilSlowed.Value, full = survivor.GreaseCharges.Value == UniqueItemRules.MaxGrease;
            survivor.TeleportServer(court, 0); hunter.TeleportServer(court + Vector3.left * 6, 90); yield return GameFrames(3);
            int slicksBefore = CookingOilSlick.All.Count;
            bool spilled = survivor.PerformCookingOilServer();
            float until = Time.time + 2f;
            yield return new WaitUntil(() => CookingOilSlick.All.Count > slicksBefore || Time.time > until);
            var slick = CookingOilSlick.All.Count > slicksBefore ? CookingOilSlick.All[CookingOilSlick.All.Count - 1] : null;
            bool behind = slick && Vector3.Dot(slick.transform.position - survivor.transform.position, survivor.transform.forward) < -.5f;
            Vector3 puddle = slick ? slick.transform.position : court;
            hunter.TeleportServer(puddle + Vector3.back * .9f, 0); yield return GameFrames(8);
            bool standingSafe = !hunter.IsStunned.Value;
            hunter.TeleportServer(puddle + Vector3.forward * .3f, 0); yield return GameFrames(3);
            bool slipped = hunter.IsStunned.Value;
            log.Add($"cooking oil: wiped existing slow {wiped}, jug full {full}, spilled {spilled} behind {behind}, {survivor.GreaseCharges.Value} left, standing in it safe {standingSafe}, running through slipped {slipped} for {hunter.StunRemaining.Value:F1} s");
            Assert.IsTrue(wiped && full && spilled && behind && survivor.GreaseCharges.Value == UniqueItemRules.MaxGrease - 1 && standingSafe && slipped, log[log.Count - 1]);
            Recover(hunter);
            hunter.TeleportServer(puddle + Vector3.back * .9f, 0); yield return GameFrames(3);
            hunter.TeleportServer(puddle + Vector3.forward * .3f, 0); yield return GameFrames(3);
            Assert.IsFalse(hunter.IsStunned.Value, "a slick trips him once");
            survivor.GreaseCharges.Value = 0; survivor.IsOilSlowed.Value = false; survivor.OilSlowRemaining.Value = 0;

            // Energy drink: chosen, never walked into; +30% speed for its duration.
            yield return Collect("WalDebt_Cooler_EnergyDrink");
            IEnumerator Run(Vector3 from, List<float> into)
            {
                survivor.TeleportServer(from, 0); yield return GameFrames(3);
                float t0 = Time.time; Vector3 p0 = survivor.transform.position;
                survivor.SetBotInputServer(Vector2.up, 0, false);
                yield return GameSeconds(.8f);
                survivor.SetBotInputServer(Vector2.zero, 0, false);
                Vector3 d = survivor.transform.position - p0; d.y = 0;
                into.Add(d.magnitude / (Time.time - t0));
            }
            var speeds = new List<float>();
            hunter.TeleportServer(court + Vector3.left * 6, 90);
            yield return Run(FloorAt(new Vector3(104, 0, -20)), speeds);
            survivor.SugarRushRemaining.Value = 0;
            yield return Run(FloorAt(new Vector3(104, 0, -20)), speeds);
            float ratio = speeds[0] / Mathf.Max(.01f, speeds[1]);
            log.Add($"energy drink: {speeds[0]:F2} m/s wired vs {speeds[1]:F2} m/s normal (x{ratio:F2})");
            Assert.That(ratio, Is.InRange(UniqueItemRules.SugarRushSpeed - .12f, UniqueItemRules.SugarRushSpeed + .12f), log[log.Count - 1]);

            // Hockey helmet: the next axe hit does nothing, the one after lands.
            yield return Collect("WalDebt_SecurityNook_Helmet");
            int health = survivor.Health.Value;
            survivor.TeleportServer(court, 180); hunter.TeleportServer(court + Vector3.back * 1.4f, 0); yield return GameFrames(3);
            hunter.PerformPrimaryAttackServer();
            yield return GameSeconds(CombatTimeline.AxeDuration + .2f);
            bool blocked = survivor.Health.Value == health && survivor.HelmetCharges.Value == 0;
            yield return GameSeconds(ProjectHollywood.Config.GameConfig.Instance.hunterMeleeCooldown + .1f);
            hunter.TeleportServer(court + Vector3.back * 1.4f, 0); survivor.TeleportServer(court, 180); yield return GameFrames(3);
            hunter.PerformPrimaryAttackServer();
            yield return GameSeconds(CombatTimeline.AxeDuration + .2f);
            bool nextLands = survivor.Health.Value < health;
            log.Add($"helmet: first axe hit blocked {blocked}, second hit lands {nextLands} (health {survivor.Health.Value})");
            Assert.IsTrue(blocked && nextLands, log[log.Count - 1]);

            // Hunter stations: the CCTV reveals guests, the fryer refills the oil gun; guests can't use either; cooldowns hold.
            HunterStationInteractable Station(HunterStation kind) => Object.FindObjectsByType<HunterStationInteractable>().Single(s => s.station == kind);
            var cctv = Station(HunterStation.SecurityMonitors); var fryer = Station(HunterStation.DeepFryer);
            survivor.TeleportServer(FloorAt(cctv.transform.position + cctv.transform.forward * 1.2f), 0); yield return GameFrames(3);
            bool guestBlocked = !cctv.CanInteract(survivor);
            survivor.TeleportServer(court + Vector3.right * 4, 0);
            hunter.TeleportServer(FloorAt(cctv.transform.position + cctv.transform.forward * 1.2f), 0); yield return GameFrames(3);
            hunter.IsSeeActive.Value = false; hunter.SeeRemaining.Value = 0;
            cctv.InteractServer(hunter); yield return GameFrames(2);
            bool revealed = hunter.IsSeeActive.Value && hunter.SeeRemaining.Value > UniqueItemRules.CctvRevealSeconds - 1;
            hunter.IsSeeActive.Value = false; hunter.SeeRemaining.Value = 0;
            cctv.InteractServer(hunter); yield return GameFrames(2);
            bool cooldownHeld = !hunter.IsSeeActive.Value && cctv.CooldownRemaining > UniqueItemRules.CctvCooldown - 5;
            hunter.TeleportServer(FloorAt(fryer.transform.position + fryer.transform.forward * 1.0f), 0); yield return GameFrames(3);
            hunter.OilGunPressure.Value = 0;
            fryer.InteractServer(hunter); yield return GameFrames(2);
            bool refilled = hunter.OilGunPressure.Value == hunter.OilGunCapacity && fryer.CooldownRemaining > 0;
            log.Add($"hunter stations: guest blocked {guestBlocked}, CCTV reveal {revealed}, CCTV cooldown holds {cooldownHeld}, fryer refill {refilled}");
            Assert.IsTrue(guestBlocked && revealed && cooldownHeld && refilled, log[log.Count - 1]);

            // A guest kitted out with everything, facing the hunter's camera in the lit dining room.
            survivor.Health.Value = 100; survivor.SpatulaDurability.Value = UniqueItemRules.SpatulaHits; survivor.HelmetCharges.Value = 1;
            survivor.GreaseCharges.Value = 2; survivor.EquippedSurvivorWeapon.Value = SurvivorWeapon.Bat;
            survivor.TeleportServer(FloorAt(ExpansionRestaurant.Local(4.5f, -5.5f)), 270);
            hunter.TeleportServer(FloorAt(ExpansionRestaurant.Local(4.5f, -2.3f)), 90);
            yield return CaptureShopView("survivor_kitted_out");

            Directory.CreateDirectory(ExpansionReport);
            File.WriteAllLines(ExpansionReport + "/play_shop_items.txt", log);
        }

        // Player-camera frames and render cost at representative views. Batch-mode play does not present frames,
        // so each view is rendered explicitly at 1080p and timed (CPU submit + GPU, synchronised by a readback).
        [UnityTest, Timeout(900000)]
        public IEnumerator ExpansionProfileAndCaptures()
        {
            yield return StartExpandedMatch(7888);
            var hunter = NetworkPlayerCharacter.LocalPlayer;
            var views = new (string name, Vector3 at, float yaw)[]
            {
                ("hub_street", new Vector3(-10, .1f, -2), 90),
                ("commercial_spur", new Vector3(54, .1f, -8), 20),
                ("restaurant_dining", ExpansionRestaurant.Local(5.5f, -2.0f, .05f), 110),
                ("restaurant_kitchen", ExpansionRestaurant.Local(6.5f, -13.8f, .05f), 180),
                ("store_sales_floor", ExpansionStore.Local(12f, 3f, .05f), 37),
                ("store_stockroom", ExpansionStore.Local(-12.5f, 21f, .05f), 155),
                ("service_court", new Vector3(104, .1f, -10), 230),
                ("mansion_forecourt", new Vector3(20, .1f, 46), 0),
                ("mansion_foyer", MS(-15, -3.6f, 31), 330),
                ("mansion_upstairs", MS(-38, 1.4f, 18), 315),
                ("mansion_arcade", MS(-34, -3.6f, -11), 200),
                ("wayfinding_hub_east", new Vector3(43.2f, .1f, 6.6f), 90),
                ("store_entrance_inside", ExpansionStore.Local(-11f, 2.5f, .05f), 120),
                ("wayfinding_back_lane", new Vector3(59.5f, .1f, 37.6f), 0),
            };
            // Batch-mode play reports zero for the render counters (batches, draw calls, triangles), so only time is logged.
            var log = new List<string> { "view, render ms per 1080p frame (median of 5 x 12 renders)" };
            Directory.CreateDirectory(ExpansionCapture.Output);
            var rt = new RenderTexture(1920, 1080, 24); rt.Create();
            foreach (var (name, at, yaw) in views)
            {
                hunter.TeleportServer(at, yaw);
                int f0 = Time.frameCount; yield return new WaitUntil(() => Time.frameCount > f0 + 45);
                var camera = Camera.main; Assert.IsNotNull(camera, "No gameplay camera");
                var old = camera.targetTexture; camera.targetTexture = rt;
                camera.Render(); UnityEngine.Rendering.AsyncGPUReadback.Request(rt).WaitForCompletion();
                var samples = new List<double>();
                for (int k = 0; k < 5; k++)
                {
                    var watch = System.Diagnostics.Stopwatch.StartNew();
                    for (int i = 0; i < 12; i++) camera.Render();
                    UnityEngine.Rendering.AsyncGPUReadback.Request(rt).WaitForCompletion();
                    samples.Add(watch.Elapsed.TotalMilliseconds / 12); yield return null;
                }
                samples.Sort();
                camera.Render();
                log.Add($"{name}, {samples[2]:F2}");
                var prev = RenderTexture.active; RenderTexture.active = rt;
                var tex = new Texture2D(1920, 1080, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0); tex.Apply();
                RenderTexture.active = prev; camera.targetTexture = old;
                File.WriteAllBytes(Path.Combine(ExpansionCapture.Output, "play_" + name + ".png"), tex.EncodeToPNG());
                Object.Destroy(tex);
            }
            rt.Release(); Object.Destroy(rt);
            File.WriteAllLines(ExpansionReport + "/play_profile.csv", log);
            Debug.Log("[ExpansionPlay] profile\n" + string.Join("\n", log));
        }
    }
}
#endif
