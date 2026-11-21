#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using ProjectHollywood.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;
using W = ProjectHollywood.Gameplay.HangoutWorldLayout;

namespace ProjectHollywood.Editor.Tests
{
    // The hangout's open world (HANGOUT_OPEN_WORLD_PLAN_2026-11-16.md, plan 12.3), in play mode: hosting it, driving it,
    // and whole-party trips into each map and back out. Each runs in its own hw-chain step (a failed play test poisons the
    // ones after it in the same process). Ports from 18821 up.
    public sealed partial class ControllerMenuPlayTests
    {
        const string WorldOut = "Recordings/HangoutWorld_2026-11-16";

        private static IEnumerator HostOpenWorld(ushort port)
        {
            SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            var start = SessionController.Instance.StartLocalHostAsync("127.0.0.1", port, W.Scene, hangout: true);
            yield return Until(() => start.IsCompleted, "Open world host did not start");
            Assert.IsTrue(start.Result.success, start.Result.errorMessage);
            Assert.IsTrue(HangoutSession.Hosting); Assert.IsTrue(HangoutSession.World, "hosting the open world scene marks the session as the open world");
            yield return Until(() => MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned && NetworkPlayerCharacter.LocalPlayer, "the open world did not load", 240);
            yield return Until(() => MatchStateNetwork.Instance.Phase.Value == MatchPhase.Playing, "the open world hangout never opened", 30);
            Assert.AreEqual(W.Scene, SceneManager.GetActiveScene().name);
        }

        private static IEnumerator WorldGame(float seconds) { float until = Time.time + seconds; while (Time.time < until) yield return null; }

        [UnityTest, Timeout(600000)]
        public IEnumerator HangoutWorldOpensWithCarsAtTheSquare()
        {
            yield return HostOpenWorld(18821);
            var match = MatchStateNetwork.Instance;
            var local = NetworkPlayerCharacter.LocalPlayer;
            Assert.IsTrue(match.WorldSession.Value, "the room is an open-world room");
            Assert.IsTrue(match.InOpenWorldScene);
            Assert.AreSame(MapLandmarks.OpenWorld, MapLandmarks.Current, "the open world's own landmarks, not Detroit's");
            Assert.IsTrue(W.InSquare(local.transform.position.x, local.transform.position.z), $"spawned at Four Corners ({local.transform.position})");
            Assert.AreEqual(PlayerRole.Survivor, local.Role.Value);
            Assert.IsFalse(BotNavigationWorld.EnsureReady(), "no navmesh is ever built over the open world");
            yield return Until(() => HangoutVehicle.All.Count(c => c && c.IsSpawned) >= 3, "cars never appeared", 10);
            int atSquare = HangoutVehicle.All.Count(c => c && c.IsSpawned && c.transform.position.magnitude < 50f);
            Assert.GreaterOrEqual(atSquare, 2, "cars wait at the square");
            Assert.IsTrue(HangoutVehicle.All.All(c => c.OpenWorld), "they drive with the open world's numbers");
            var scatter = Object.FindAnyObjectByType<WorldScatter>();
            Assert.IsNotNull(scatter); Assert.Greater(scatter.TreeCount, 2000); Assert.Greater(scatter.ColliderCount, 2000);
            Assert.IsNull(WorldExitGate.Active, "the open world itself has no map exit gate");
            Assert.AreEqual(TripStage.None, match.WorldTrip.Value.stage);

            // Floor a car down the Loop's south straight: it gets well past the single maps' 22 m/s.
            var car = HangoutVehicle.All.First(c => c && c.IsSpawned);
            var startAt = new Vector3(-150f, 0f, -W.LoopRadius - 3f);
            car.PutBackServer(startAt);
            car.transform.rotation = Quaternion.Euler(0f, 90f, 0f); car.GetComponent<Rigidbody>().rotation = car.transform.rotation;
            // Let it settle on its wheels before anyone gets in.
            yield return WorldGame(.8f);
            local.TeleportServer(car.transform.position - car.transform.right * 2.3f, 90f);
            yield return WorldGame(.3f);
            Assert.IsTrue(car.TryEnterServer(local), "the driver gets in");
            // Steps of game time, not coroutine ticks: the test coroutine ticks far faster than the game's frames.
            float top = 0f; var from = car.transform.position;
            float until = Time.time + 16f;
            while (Time.time < until && Vector3.Distance(car.transform.position, from) < 290f)
            {
                local.SetDriveInputServer(DriveInput.Clean(1f, 0f, false));
                yield return WorldGame(.1f);
                top = Mathf.Max(top, car.SpeedMetresPerSecond);
            }
            Debug.Log($"[OpenWorld] drove {Vector3.Distance(car.transform.position, from):0} m in {16f - (until - Time.time):0.0} s; car at {car.transform.position}");
            Debug.Log($"[OpenWorld] top speed on the Loop's south straight: {top:0.0} m/s");
            Assert.Greater(top, 30f, "the open world's cars pull well past 22 m/s");
            // The run went through the speed trap: the board holds the driver's time as the session's record.
            var trap = match.SpeedTrap.Value;
            Debug.Log($"[OpenWorld] speed trap: {SpeedTrapRules.RecordLine(trap)} / {SpeedTrapRules.LastLine(trap)}");
            Assert.AreEqual(WorldTripRules.ShortName(local.PlayerNameNet.Value.ToString()), trap.recordName.ToString(), "the driver holds the record");
            Assert.Greater(trap.recordKmh, 90, "clocked at speed");
            Assert.AreEqual(trap.recordKmh, trap.lastKmh, "and is the last car clocked");
            Assert.AreEqual(trap, HangoutSession.SpeedRecord, "the host keeps it for the session");
            Assert.IsNotNull(SpeedTrapBoard.Active, "the board over the trap is in the scene");
            yield return null;
            StringAssert.Contains(trap.recordKmh + " KM/H", SpeedTrapBoard.Active.recordLines[0].text, "the board shows it");
            for (int i = 0; i < 80 && Mathf.Abs(car.SpeedMetresPerSecond) > .5f; i++) { local.SetDriveInputServer(DriveInput.Clean(0f, 0f, true)); yield return WorldGame(.05f); }

            // Fast travel to a road's end, and back.
            car.ExitServer(local, true);
            yield return WorldGame(.3f);
            match.WorldTravelServer(local, W.Place.EastEnd);
            yield return WorldGame(.3f);
            Assert.Less(Vector3.Distance(WorldFlat(local.transform.position), WorldFlat(W.East.Arrival)), 15f, "TRAVEL puts you at the road's end lot");
            // Falling through the world puts you back on the road.
            local.TeleportServer(local.transform.position + Vector3.down * 120f, 0f);
            yield return WorldGame(1f);
            Assert.Greater(local.transform.position.y, W.FallY, "a fall below the world is caught");
            Assert.Less(W.Nearest(local.transform.position.x, local.transform.position.z).distance, 20f, "and put back by the road");
            // The open world has no party speakers: the music director starts its bass floor once, not every frame.
            int floors = Object.FindObjectsByType<AudioSource>(FindObjectsInactive.Include, FindObjectsSortMode.None).Count(a => a.name == "Bass drop floor");
            Assert.LessOrEqual(floors, 1, $"party music voices leak in the open world ({floors} bass floors)");
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator HangoutWorldStuntPlaygroundsLaunchCarsAndSmashProps()
        {
            yield return HostOpenWorld(18829);
            var local = NetworkPlayerCharacter.LocalPlayer;
            yield return Until(() => HangoutVehicle.All.Count(c => c && c.IsSpawned) >= 1, "no car", 10);
            var car = HangoutVehicle.All.First(c => c && c.IsSpawned);

            var boosts = Object.FindObjectsByType<WorldStuntBoost>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            var rings = Object.FindObjectsByType<WorldStuntRing>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            var props = Object.FindObjectsByType<WorldStuntProp>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            Assert.GreaterOrEqual(boosts.Length, 25, "stunt boost pads are present across the open world");
            Assert.GreaterOrEqual(rings.Length, 14, "neon sky rings are present across the open world");
            Assert.GreaterOrEqual(props.Length, 150, "smashable stunt props are present across the open world");

            // Phase 1: Hub Skid Pad NW->SE calibrated jump -> thread Neon Sky Ring -> land inside lot -> smash SE cones -> brake inside fence.
            int ringsStart = WorldStuntRing.TotalTriggered;
            int propsStart = WorldStuntProp.TotalSmashed;
            var dir = new Vector3(1f, 0f, -.44f).normalized;
            var launchStart = new Vector3(90f, 0f, -81f);
            var startAt = launchStart - dir * 10f;
            float groundY = W.GroundHeight(startAt.x, startAt.z);
            startAt.y = groundY + .35f;
            float yaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
            car.PutBackServer(startAt);
            car.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            car.GetComponent<Rigidbody>().rotation = car.transform.rotation;
            yield return WorldGame(.4f);
            local.TeleportServer(car.transform.position - car.transform.right * 2.3f, yaw);
            yield return WorldGame(.25f);
            Assert.IsTrue(car.TryEnterServer(local), "driver boards for stunt launch");

            float skidMaxY = car.transform.position.y;
            float skidMaxSpeed = 0f;
            float until = Time.time + 3.4f;
            while (Time.time < until)
            {
                local.SetDriveInputServer(DriveInput.Clean(1f, 0f, false));
                yield return null;
                skidMaxY = Mathf.Max(skidMaxY, car.transform.position.y);
                skidMaxSpeed = Mathf.Max(skidMaxSpeed, car.SpeedMetresPerSecond);
            }
            until = Time.time + .65f;
            while (Time.time < until)
            {
                local.SetDriveInputServer(DriveInput.Clean(-.8f, 0f, true));
                yield return null;
            }
            var skidEnd = car.transform.position;
            Debug.Log($"[OpenWorld] stunt phase 1 (Skid Pad): baselineY={groundY:0.00}, maxY={skidMaxY:0.00}, maxSpeed={skidMaxSpeed:0.0} m/s, ringsHit={WorldStuntRing.TotalTriggered - ringsStart}, propsSmashed={WorldStuntProp.TotalSmashed - propsStart}, endPos={skidEnd}");
            Assert.Greater(skidMaxY, groundY + 4.4f, "Skid Pad car launches cleanly onto hoop parabola");
            Assert.GreaterOrEqual(WorldStuntRing.TotalTriggered - ringsStart, 1, "Skid Pad jump threads the Neon Sky Ring");
            Assert.GreaterOrEqual(WorldStuntProp.TotalSmashed - propsStart, 1, "Skid Pad landing runout smashes the SE cones");
            Assert.Less(skidEnd.y, groundY + 2.8f, "Skid Pad car lands cleanly back on ground");
            Assert.IsTrue(skidEnd.x >= 75f && skidEnd.x <= 165f && skidEnd.z >= -123f && skidEnd.z <= -67f, $"Skid Pad car stays inside lot bounds ({skidEnd})");

            // Phase 2: North River Leap hyper launch -> blast boost pads -> soar over river through triple hoops.
            float rs = W.North.bridge.s - 98f;
            var rc = W.North.PointAt(rs);
            var rf = W.North.Forward(W.North.bridge.s);
            var rr = W.North.Right(W.North.bridge.s);
            var riverStart = rc + rr * (-30f);
            float riverDeckY = W.North.PointAt(W.North.bridge.s).y;
            riverStart.y = riverDeckY + .35f;
            float rYaw = W.North.HeadingAt(W.North.bridge.s);
            car.PutBackServer(riverStart);
            car.transform.rotation = Quaternion.Euler(0f, rYaw, 0f);
            car.GetComponent<Rigidbody>().rotation = car.transform.rotation;
            car.GetComponent<Rigidbody>().linearVelocity = Vector3.zero;
            yield return WorldGame(.35f);

            int ringsBeforeRiver = WorldStuntRing.TotalTriggered;
            float riverMaxY = car.transform.position.y;
            float riverMaxSpeed = 0f;
            until = Time.time + 5.8f;
            while (Time.time < until)
            {
                local.SetDriveInputServer(DriveInput.Clean(1f, 0f, false));
                yield return null;
                riverMaxY = Mathf.Max(riverMaxY, car.transform.position.y);
                riverMaxSpeed = Mathf.Max(riverMaxSpeed, car.GetComponent<Rigidbody>().linearVelocity.magnitude);
            }
            Debug.Log($"[OpenWorld] stunt phase 2 (River Leap): deckY={riverDeckY:0.00}, maxY={riverMaxY:0.00}, maxSpeed={riverMaxSpeed:0.0} m/s, ringsHit={WorldStuntRing.TotalTriggered - ringsBeforeRiver}");
            Assert.Greater(riverMaxY, riverDeckY + 11f, "River Leap clears the river high in the air");
            Assert.Greater(riverMaxSpeed, 29f, "River Leap turbo pads push car past 29 m/s");
            Assert.GreaterOrEqual(WorldStuntRing.TotalTriggered - ringsBeforeRiver, 1, "River Leap threads at least one Neon Sky Ring over the river");

            // Phase 3: Elevated breakaway SmashBoard falls down to ground instead of bouncing in mid-air.
            var smashBoard = props.FirstOrDefault(p => p && p.name.Contains("SmashBoard"));
            Assert.IsNotNull(smashBoard, "expected at least one mid-air SmashBoard prop");
            float boardStartY = smashBoard.transform.position.y;
            var boardForward = smashBoard.transform.forward;
            car.PutBackServer(smashBoard.transform.position - boardForward * 2.2f);
            car.transform.rotation = Quaternion.LookRotation(boardForward, Vector3.up);
            car.GetComponent<Rigidbody>().rotation = car.transform.rotation;
            car.GetComponent<Rigidbody>().linearVelocity = boardForward * 26f;
            yield return WorldGame(1.4f);
            Debug.Log($"[OpenWorld] stunt phase 3 (SmashBoard): startY={boardStartY:0.00}, afterY={smashBoard.transform.position.y:0.00}, flying={smashBoard.IsFlying}");
            Assert.IsTrue(smashBoard.IsFlying, "mid-air SmashBoard triggered into flight");
            Assert.Less(smashBoard.transform.position.y, boardStartY - 3f, "mid-air SmashBoard falls cleanly toward real terrain instead of bouncing on air");
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator HangoutWorldTargetsAndZombieSwarmCanBeShot()
        {
            yield return HostOpenWorld(18830);
            var local = NetworkPlayerCharacter.LocalPlayer;
            yield return Until(() => HangoutVehicle.All.Count(c => c && c.IsSpawned) >= 1, "no car", 10);
            var car = HangoutVehicle.All.First(c => c && c.IsSpawned);

            var ranges = Object.FindObjectsByType<HangoutTargetRange>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            var targets = Object.FindObjectsByType<WorldShootingTarget>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            var arena = HangoutZombieArena.ActiveInstance;
            Assert.GreaterOrEqual(ranges.Length, 2, "both North & West shooting ranges exist in scene");
            Assert.GreaterOrEqual(targets.Length, 40, "interactive shooting targets are placed across open world");
            Assert.IsNotNull(arena, "Sector Z Zombie Arena exists in HangoutWorld");
            Assert.IsTrue(arena.IsSpawned, "Sector Z Zombie Arena is spawned as a NetworkBehaviour");
            Assert.IsNull(arena.transform.Find("BuildPreviewZombies"), "EditMode preview zombies must be cleared on Play start");

            static Vector3 StandOnPad(Vector3 xy)
            {
                if (Physics.Raycast(new Vector3(xy.x, xy.y + 4f, xy.z), Vector3.down, out var hit, 12f, ~0, QueryTriggerInteraction.Ignore))
                    return hit.point + Vector3.up * .05f;
                return xy;
            }

            // Phase 1: Shoot a knockdown steel Popper (Pistol) and detonate an Explosive Barrel (Shotgun) on the gun range.
            var popper = targets.First(t => t.kind == WorldShootingTarget.TargetKind.Popper && t.rangeOwner != null);
            var popStand = StandOnPad(popper.transform.position - popper.transform.forward * 5.0f);
            var popAim = popper.transform.position + Vector3.up * .90f;
            float popYaw = Mathf.Atan2(popAim.x - popStand.x, popAim.z - popStand.z) * Mathf.Rad2Deg;
            local.TeleportServer(popStand, popYaw);
            yield return WorldGame(.25f);
            Assert.IsTrue(local.SelectHangoutGunServer((int)HangoutGun.Pistol), "equip pistol for popper");
            yield return WorldGame(.15f);

            int hitsBefore = WorldShootingTarget.TotalHits;
            Assert.IsTrue(local.PerformHangoutShotServer(popAim, true), "pistol fires at steel popper");
            yield return WorldGame(.25f);
            Debug.Log($"[OpenWorld] combat phase 1a (Popper): hits={WorldShootingTarget.TotalHits - hitsBefore}, isDown={popper.IsDown}");
            Assert.Greater(WorldShootingTarget.TotalHits, hitsBefore, "steel popper registered bullet hit");
            Assert.IsTrue(popper.IsDown, "steel popper knocked flat when shot");

            var barrel = targets.First(t => t.kind == WorldShootingTarget.TargetKind.ExplosiveBarrel && t.rangeOwner != null);
            var barStand = StandOnPad(barrel.transform.position - barrel.transform.forward * 7.2f);
            var barAim = barrel.transform.position + Vector3.up * .58f;
            float barYaw = Mathf.Atan2(barAim.x - barStand.x, barAim.z - barStand.z) * Mathf.Rad2Deg;
            local.TeleportServer(barStand, barYaw);
            yield return WorldGame(HangoutGunRules.Of(HangoutGun.Shotgun).interval + .15f);
            Assert.IsTrue(local.SelectHangoutGunServer((int)HangoutGun.Shotgun), "equip shotgun for barrel");
            yield return WorldGame(.15f);

            int boomsBefore = WorldShootingTarget.TotalExplosions;
            Assert.IsTrue(local.PerformHangoutShotServer(barAim, true), "shotgun fires at explosive barrel");
            yield return WorldGame(.25f);
            Debug.Log($"[OpenWorld] combat phase 1b (Barrel): booms={WorldShootingTarget.TotalExplosions - boomsBefore}");
            Assert.GreaterOrEqual(WorldShootingTarget.TotalExplosions - boomsBefore, 1, "explosive barrel detonated when shot");

            // Phase 2: Enter Sector Z Zombie Arena, trigger wave, score a Mixamo zombie headshot kill, then splatter another by car.
            yield return Until(() => local.CanActServer, "shooter did not recover before Sector Z", 5);
            var arenaStand = StandOnPad(arena.arenaCenter - Vector3.right * 4f);
            local.TeleportServer(arenaStand, 0f);
            Assert.IsTrue(local.SelectHangoutGunServer((int)HangoutGun.Pistol), "equip pistol for zombie wave");
            yield return WorldGame(.25f);

            arena.StartOrAdvanceWaveServer();
            yield return Until(() => HangoutZombie.Active.Any(z => z != null && !z.IsDead && z.Kind != HangoutZombie.Archetype.Brute),
                "no active non-brute zombie spawned in Sector Z", 10);
            yield return WorldGame(.25f);

            var victim = HangoutZombie.Active.First(z => z != null && !z.IsDead && z.Kind != HangoutZombie.Archetype.Brute);
            var headCol = victim.GetComponentsInChildren<SphereCollider>(false).First(c => !c.isTrigger);
            int shotsFired = 0;
            for (int shot = 0; shot < 3 && !victim.IsDead; shot++)
            {
                yield return WorldGame(HangoutGunRules.Of(HangoutGun.Pistol).interval + .10f);
                Vector3 headPos = headCol.bounds.center + Vector3.up * .04f;
                Vector3 shotSpot = arenaStand;
                for (int i = 0; i < 8; i++)
                {
                    float rad = i * Mathf.PI * .25f;
                    var dirOut = new Vector3(Mathf.Sin(rad), 0f, Mathf.Cos(rad));
                    var cand = StandOnPad(victim.transform.position + dirOut * 3.6f);
                    var eyeGuess = cand + Vector3.up * 1.45f;
                    if (!Physics.Raycast(eyeGuess, (headPos - eyeGuess).normalized, out var lh, 5f, ~0, QueryTriggerInteraction.Ignore)
                        || lh.collider.GetComponentInParent<HangoutZombie>() == victim)
                    {
                        shotSpot = cand;
                        break;
                    }
                }
                float zYaw = Mathf.Atan2(headPos.x - shotSpot.x, headPos.z - shotSpot.z) * Mathf.Rad2Deg;
                local.TeleportServer(shotSpot, zYaw);
                yield return null;
                Physics.SyncTransforms();
                if (local.PerformHangoutShotServer(headCol.bounds.center + Vector3.up * .04f, true)) shotsFired++;
                yield return WorldGame(.15f);
            }
            Debug.Log($"[OpenWorld] combat phase 2a (Zombie Headshot): shotsFired={shotsFired}, canAct={local.CanActServer}, victimHp={victim.Hp:0.0}/{victim.MaxHp:0.0}, victimDead={victim.IsDead}, sessionKills={HangoutZombie.TotalKillsSession}, headshots={HangoutZombie.TotalHeadshotsSession}, arenaKills={arena.TotalKills.Value}");
            Assert.GreaterOrEqual(shotsFired, 1, "shooter fired at least one pistol shot at zombie");
            Assert.IsTrue(victim.IsDead, "shotgun/pistol headshot kills Mixamo zombie");
            Assert.GreaterOrEqual(HangoutZombie.TotalKillsSession, 1, "at least one zombie kill recorded");
            Assert.GreaterOrEqual(HangoutZombie.TotalHeadshotsSession, 1, "headshot hitbox awarded zombie headshot");
            Assert.GreaterOrEqual(arena.TotalKills.Value, 1, "arena TotalKills NetworkVariable incremented");

            // Phase 2b: Car splatter through active zombie!
            yield return Until(() => HangoutZombie.Active.Any(z => z != null && !z.IsDead), "no live zombie left for car splatter", 6);
            var carVictim = HangoutZombie.Active.First(z => z != null && !z.IsDead);
            Vector3 carApproach = Vector3.zero;
            for (int i = 0; i < 8; i++)
            {
                float rad = i * Mathf.PI * .25f;
                var d = new Vector3(Mathf.Sin(rad), 0f, Mathf.Cos(rad));
                var cand = StandOnPad(carVictim.transform.position + d * 8.0f);
                if (!Physics.SphereCast(cand + Vector3.up * 1.45f, 1.0f, -d, out var ch, 8.0f, ~0, QueryTriggerInteraction.Ignore)
                    || ch.collider.GetComponentInParent<HangoutZombie>() == carVictim)
                {
                    carApproach = cand;
                    break;
                }
            }
            if (carApproach == Vector3.zero) carApproach = StandOnPad(carVictim.transform.position + Vector3.back * 7.5f);
            var rushDir = WorldFlat(carVictim.transform.position - carApproach).normalized;
            float cYaw = Mathf.Atan2(rushDir.x, rushDir.z) * Mathf.Rad2Deg;
            car.transform.rotation = Quaternion.Euler(0f, cYaw, 0f);
            car.PutBackServer(carApproach);
            yield return WorldGame(.25f);
            local.TeleportServer(car.transform.position - car.transform.right * 2.4f, cYaw);
            yield return WorldGame(.2f);
            Assert.IsTrue(car.TryEnterServer(local), "driver boards car for Sector Z zombie splatter");

            // Re-aim after boarding so a moving zombie never slipped sideways during wait.
            var rushNow = WorldFlat(carVictim.transform.position - car.transform.position);
            if (rushNow.sqrMagnitude > .1f)
            {
                rushDir = rushNow.normalized;
                float nowYaw = Mathf.Atan2(rushDir.x, rushDir.z) * Mathf.Rad2Deg;
                var rot = Quaternion.Euler(0f, nowYaw, 0f);
                car.transform.rotation = rot;
                car.GetComponent<Rigidbody>().rotation = rot;
            }

            int killsBeforeCar = HangoutZombie.TotalKillsSession;
            car.GetComponent<Rigidbody>().linearVelocity = rushDir * 15f;
            float driveUntil = Time.time + 1.4f;
            while (Time.time < driveUntil && HangoutZombie.TotalKillsSession == killsBeforeCar)
            {
                var toZ = WorldFlat(carVictim.transform.position - car.transform.position);
                float steer = toZ.sqrMagnitude > .05f
                    ? Mathf.Clamp(Vector3.SignedAngle(WorldFlat(car.transform.forward), toZ, Vector3.up) / 25f, -1f, 1f)
                    : 0f;
                local.SetDriveInputServer(DriveInput.Clean(1f, steer, false));
                yield return null;
            }
            yield return WorldGame(.15f);
            Debug.Log($"[OpenWorld] combat phase 2b (Car Splatter): killsBefore={killsBeforeCar}, killsAfter={HangoutZombie.TotalKillsSession}, carSpeed={car.SpeedMetresPerSecond:0.0}, carVictimDead={carVictim.IsDead}, dist={Vector3.Distance(car.transform.position, carVictim.transform.position):0.0}");
            Assert.Greater(HangoutZombie.TotalKillsSession, killsBeforeCar, "ramming zombie above 4.5 m/s splatters zombie cleanly");
        }

        private static Vector3 WorldFlat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        // PhoneDrawSurvey's views of the open world (PHONE_SURVEY_MAP=HangoutWorld): the square, an avenue, the Loop, each
        // road's town and its heaviest open stretch from the driver's seat, and two gates.
        static (string name, Vector3 eye, Quaternion look)[] OpenWorldSurveyViews()
        {
            static Quaternion At(Vector3 eye, Vector3 target) => Quaternion.LookRotation(target - eye);
            (string, Vector3, Quaternion) Road(string name, W.Road road, float s)
            {
                var eye = road.PointAt(s) + road.Right(s) * 2.4f + Vector3.up * 1.5f;
                return (name, eye, At(eye, road.PointAt(s + 70f) + Vector3.up * 1.2f));
            }
            float Mid(W.Road road, W.Land land)
            {
                for (int i = 0; i < road.lands.Length; i++)
                    if (road.lands[i] == land) return ((road.landStarts[i]) + (i + 1 < road.lands.Length ? road.landStarts[i + 1] : road.length - 300f)) * .5f;
                return road.length * .5f;
            }
            var list = new List<(string, Vector3, Quaternion)>
            {
                ("four corners", new Vector3(-28f, 1.7f, -28f), At(new Vector3(-28f, 1.7f, -28f), new Vector3(0f, 4f, 0f))),
                ("north avenue", new Vector3(3f, 1.7f, 40f), At(new Vector3(3f, 1.7f, 40f), new Vector3(0f, 4f, 120f))),
                ("the loop", new Vector3(-120f, 1.5f, -157f), At(new Vector3(-120f, 1.5f, -157f), new Vector3(60f, 1.5f, -160f))),
                Road("uptown", W.North, 300f), Road("pine hills", W.North, Mid(W.North, W.Land.PineHills)),
                Road("rail yards", W.East, Mid(W.East, W.Land.RailYards)), Road("oak woods", W.East, Mid(W.East, W.Land.OakWoods)),
                Road("pine forest", W.South, Mid(W.South, W.Land.PineForest)), Road("swamp", W.South, Mid(W.South, W.Land.Swamp)),
                Road("sunset row", W.West, 300f), Road("orange groves", W.West, Mid(W.West, W.Land.OrangeGroves)),
                Road("new york gate", W.North, W.North.length - 95f), Road("detroit gate", W.East, W.East.length - 95f),
            };
            return list.ToArray();
        }

        // An autopilot drives each road from the Loop to its gate at full throttle (slowing for bends), and logs the time.
        [UnityTest, Timeout(1500000)]
        public IEnumerator HangoutWorldCarReachesEachGate()
        {
            yield return HostOpenWorld(18822);
            var match = MatchStateNetwork.Instance;
            var local = NetworkPlayerCharacter.LocalPlayer;
            yield return Until(() => HangoutVehicle.All.Count(c => c && c.IsSpawned) >= 1, "no car", 10);
            var car = HangoutVehicle.All.First(c => c && c.IsSpawned);
            var times = new List<string>();
            float oldScale = Time.timeScale;
            try
            {
                Time.timeScale = 3f;
                foreach (var road in W.Roads)
                {
                    float s0 = 25f;
                    car.EjectAllServer();
                    var at = road.PointAt(s0) + Vector3.up * .4f;
                    car.PutBackServer(at - Vector3.up * .3f);
                    var rot = Quaternion.Euler(0f, road.HeadingAt(s0), 0f);
                    car.transform.rotation = rot; car.GetComponent<Rigidbody>().rotation = rot;
                    local.TeleportServer(at - car.transform.right * 2.4f, road.HeadingAt(s0));
                    yield return WorldGame(.3f);
                    Assert.IsTrue(car.TryEnterServer(local), road.name + ": the driver gets in");
                    float started = Time.time, worst = 0f;
                    bool arrived = false;
                    while (Time.time - started < 400f)
                    {
                        var p = car.transform.position;
                        if (WorldTripRules.InBox(p + Vector3.up * .6f, road.GateCentre, road.EndHeading, road.GateHalfSize)) { arrived = true; break; }
                        var near = W.Nearest(p.x, p.z);
                        worst = Mathf.Max(worst, near.road == road.index ? near.distance : 0f);
                        float s = near.road == road.index ? near.s : s0;
                        float speed = car.SpeedMetresPerSecond;
                        var target = road.PointAt(s + 12f + Mathf.Max(0f, speed) * .6f);
                        var to = target - p; to.y = 0f;
                        float error = Mathf.DeltaAngle(car.transform.eulerAngles.y, Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg);
                        float bend = Mathf.Abs(Mathf.DeltaAngle(road.HeadingAt(s), road.HeadingAt(s + 70f)));
                        float limit = bend > 25f ? 16f : bend > 12f ? 26f : bend > 6f ? 34f : 40f;
                        if (road.length - s < 140f) limit = Mathf.Min(limit, 14f);
                        float throttle = speed > limit + 1f ? -.6f : 1f;
                        local.SetDriveInputServer(DriveInput.Clean(throttle, Mathf.Clamp(error / 18f, -1f, 1f), false));
                        yield return null;
                        Assert.Greater(p.y, W.FallY, road.name + ": the car fell out of the world");
                    }
                    float took = Time.time - started;
                    string line = $"{road.name}: {(arrived ? "reached the gate" : "DID NOT reach the gate")} in {took:0} s game time (from {s0:0} m; worst {worst:0.0} m off the centre line; car at {car.transform.position})";
                    times.Add(line); Debug.Log("[OpenWorld] " + line);
                    Assert.IsTrue(arrived, line);
                    // The countdown starts as the car rolls into the gate; call it off before it goes.
                    yield return Until(() => match.WorldTrip.Value.stage == TripStage.Countdown, road.name + ": no countdown at the gate", 5);
                    match.CancelTripServer();
                    car.EjectAllServer();
                    yield return WorldGame(.2f);
                }
            }
            finally
            {
                Time.timeScale = oldScale;
                Directory.CreateDirectory(WorldOut);
                File.WriteAllLines(WorldOut + "/drive_times.txt", times);
            }
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator HangoutWorldTripCancelsWhenEveryoneBacksOut()
        {
            yield return HostOpenWorld(18823);
            var match = MatchStateNetwork.Instance;
            var local = NetworkPlayerCharacter.LocalPlayer;
            var road = W.West;
            yield return WorldGame(WorldTripRules.RetrySeconds + .5f);
            local.TeleportServer(road.GateCentre - Vector3.up * 2.9f, road.EndHeading);
            yield return Until(() => match.WorldTrip.Value.stage == TripStage.Countdown, "standing in the gate starts a countdown", 4);
            Assert.AreEqual(road.index, match.WorldTrip.Value.road);
            Assert.IsFalse(match.WorldTrip.Value.toWorld);
            StringAssert.Contains("FREAKWOOD", WorldTripRules.Countdown(match.WorldTrip.Value.road, false, 5, "x"));
            // Back out.
            local.TeleportServer(road.Arrival, road.LotYaw);
            yield return Until(() => match.WorldTrip.Value.stage == TripStage.None, "backing out cancels the trip", WorldTripRules.EmptyCancelSeconds + 3f);
            yield return WorldGame(WorldTripRules.CountdownSeconds + 1f);
            Assert.AreEqual(W.Scene, SceneManager.GetActiveScene().name, "nobody went anywhere");
            Assert.AreSame(match, MatchStateNetwork.Instance);
        }

        // A whole-party trip from the open world into one map and back out (plan phase 2 checks).
        private IEnumerator TripThereAndBack(W.Road road, ushort port)
        {
            yield return HostOpenWorld(port);
            var match = MatchStateNetwork.Instance;
            var local = NetworkPlayerCharacter.LocalPlayer;
            string voice = match.VoiceChannelId.Value.ToString();
            Assert.IsFalse(string.IsNullOrEmpty(voice));
            // A friend who stays standing (its brain off): bots do not survive a trip, which must not break it.
            var friend = match.SpawnBotSurvivorServer();
            if (friend != null) { var brain = friend.GetComponent<SurvivorBotController>(); if (brain) brain.enabled = false; var tactics = friend.GetComponent<SurvivorTactics>(); if (tactics) tactics.enabled = false; }
            yield return WorldGame(WorldTripRules.RetrySeconds + .5f);
            // A speed trap record set before the trip is still on the board when the party comes back.
            match.ClockSpeedServer("Trip tester", 151);

            float leftAt = Time.realtimeSinceStartup;
            local.TeleportServer(road.GateCentre - Vector3.up * 2.9f, road.EndHeading);
            yield return Until(() => match == null || match.WorldTrip.Value.stage == TripStage.Countdown, road.name + ": no countdown at the gate", 4);
            yield return Until(() => SceneManager.GetActiveScene().name == road.mapScene && MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned &&
                MatchStateNetwork.Instance.Phase.Value == MatchPhase.Playing, $"the party never arrived in {road.mapScene}", 700);
            Debug.Log($"[OpenWorld] trip to {road.mapScene}: {Time.realtimeSinceStartup - leftAt:0.0} s from the gate");
            var arrived = MatchStateNetwork.Instance;
            Assert.AreNotSame(match, arrived);
            Assert.IsTrue(arrived.HangoutMode.Value, "still a hangout");
            Assert.IsTrue(arrived.WorldSession.Value, "still an open-world room");
            Assert.AreEqual(voice, arrived.VoiceChannelId.Value.ToString(), "the party stays on its voice channel");
            Assert.IsFalse(HangoutSession.Trip.active, "the trip is over once everyone stands in the map");
            var exit = WorldExitGate.Active;
            Assert.IsNotNull(exit, road.mapScene + " opened its open-world gate");
            Assert.Less(Vector3.Distance(WorldFlat(local.transform.position), WorldFlat(exit.gate)), 25f, $"arrived just inside the exit gate ({local.transform.position} vs gate {exit.gate})");
            Assert.Greater(Vector3.Dot(local.transform.position - exit.gate, exit.inward), 0f, "inside the fence, not outside it");
            yield return Until(() => HangoutVehicle.All.Any(c => c && c.IsSpawned && Vector3.Distance(c.transform.position, exit.ArrivalPoint) < 40f), "no cars waiting at the arrival", 10);
            Assert.AreEqual(1, Object.FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None).Count(c => c.IsSpawned && !c.IsBot.Value), "the host made it");
            Assert.AreEqual(PlayerRole.Survivor, local.Role.Value);
            Assert.IsTrue(local.IsAlive.Value);
            Assert.AreSame(MapLandmarks.For(road.mapScene), MapLandmarks.Current);

            // And back out through the gate.
            yield return WorldGame(WorldTripRules.RetrySeconds + 2.5f);
            local.TeleportServer(exit.TriggerCentre - Vector3.up * 2.9f, exit.TriggerYaw);
            yield return WorldGame(.5f);
            Debug.Log($"[OpenWorld] {road.mapScene} exit: gate {exit.gate}, trigger {exit.TriggerCentre}, host at {local.transform.position}, inside {exit.Contains(local.transform.position + Vector3.up * .5f)}");
            yield return Until(() => arrived == null || arrived.WorldTrip.Value.stage != TripStage.None, road.mapScene + ": no countdown at the exit gate", 4);
            Assert.IsTrue(arrived == null || arrived.WorldTrip.Value.toWorld, "the exit gate goes back to the open world");
            yield return Until(() => SceneManager.GetActiveScene().name == W.Scene && MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned &&
                MatchStateNetwork.Instance.Phase.Value == MatchPhase.Playing, "the party never came back to the open world", 240);
            Assert.Less(Vector3.Distance(WorldFlat(local.transform.position), WorldFlat(road.Arrival)), 16f, $"back at {road.name}'s end lot ({local.transform.position})");
            Assert.AreEqual(voice, MatchStateNetwork.Instance.VoiceChannelId.Value.ToString());
            Assert.IsNull(WorldExitGate.Active, "the map's exit gate went with the map");
            Assert.AreEqual(151, MatchStateNetwork.Instance.SpeedTrap.Value.recordKmh, "the speed trap record came back with the party");
            Assert.AreEqual("Trip tester", MatchStateNetwork.Instance.SpeedTrap.Value.recordName.ToString());
        }

        [UnityTest, Timeout(1200000)] public IEnumerator HangoutWorldTripToTheWhitePartyAndBack() => TripThereAndBack(W.North, 18824);
        [UnityTest, Timeout(1200000)] public IEnumerator HangoutWorldTripToDetroitAndBack() => TripThereAndBack(W.East, 18825);
        [UnityTest, Timeout(1200000)] public IEnumerator HangoutWorldTripToCristalLakeAndBack() => TripThereAndBack(W.South, 18826);
        [UnityTest, Timeout(1200000)] public IEnumerator HangoutWorldTripToFreakwoodAndBack() => TripThereAndBack(W.West, 18827);

        // A normal single-map hangout keeps every gate locked: no exit gate, no trips.
        [UnityTest, Timeout(600000)]
        public IEnumerator HangoutWorldSingleMapHangoutHasNoExitGate()
        {
            SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            var start = SessionController.Instance.StartLocalHostAsync("127.0.0.1", 18828, FreakwoodHillsLayout.Scene, hangout: true);
            yield return Until(() => start.IsCompleted, "host did not start");
            Assert.IsTrue(start.Result.success, start.Result.errorMessage);
            Assert.IsFalse(HangoutSession.World);
            yield return Until(() => MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned && MatchStateNetwork.Instance.Phase.Value == MatchPhase.Playing, "Freakwood hangout did not open", 240);
            var match = MatchStateNetwork.Instance;
            Assert.IsFalse(match.WorldSession.Value);
            Assert.IsNull(WorldExitGate.Active, "no open-world gate in a single-map hangout");
            var gate = W.MapExit(FreakwoodHillsLayout.Scene);
            NetworkPlayerCharacter.LocalPlayer.TeleportServer(gate - PerimeterGates.Inward(gate) * W.ExitTriggerOut + Vector3.up * .2f, 0f);
            yield return WorldGame(WorldTripRules.CountdownSeconds + 1f);
            Assert.AreEqual(TripStage.None, match.WorldTrip.Value.stage, "standing outside a gate starts nothing");
            Assert.AreEqual(FreakwoodHillsLayout.Scene, SceneManager.GetActiveScene().name);
        }
    }
}
#endif
