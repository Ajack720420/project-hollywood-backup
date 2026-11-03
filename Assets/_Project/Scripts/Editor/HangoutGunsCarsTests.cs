#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor.Tests
{
    public sealed class HangoutGunRulesTests
    {
        [Test]
        public void ThreeGunsAndFistsEachWithItsOwnRhythm()
        {
            Assert.AreEqual(4, HangoutGunRules.Count);
            var pistol = HangoutGunRules.Of(HangoutGun.Pistol); var smg = HangoutGunRules.Of(HangoutGun.Smg); var shotgun = HangoutGunRules.Of(HangoutGun.Shotgun);
            Assert.Less(smg.interval, pistol.interval, "the SMG fires faster than a pistol");
            Assert.Less(pistol.interval, shotgun.interval, "and a shotgun is the slow one");
            Assert.IsTrue(smg.automatic); Assert.IsFalse(pistol.automatic); Assert.IsFalse(shotgun.automatic);
            Assert.IsTrue(shotgun.launches); Assert.IsFalse(pistol.launches); Assert.IsFalse(smg.launches);
            Assert.Greater(shotgun.pellets, 1); Assert.AreEqual(1, pistol.pellets); Assert.AreEqual(1, smg.pellets);
            Assert.AreEqual(0, HangoutGunRules.Of(HangoutGun.Fists).pellets, "fists fire nothing");
            Assert.Less(pistol.spreadDegrees, smg.spreadDegrees, "a pistol is the accurate one");
        }

        [Test]
        public void GunIdsCycleAndRejectNonsense()
        {
            Assert.AreEqual(HangoutGun.Pistol, HangoutGunRules.Next(HangoutGun.Fists));
            Assert.AreEqual(HangoutGun.Fists, HangoutGunRules.Next(HangoutGun.Shotgun), "wraps back to bare hands");
            Assert.IsTrue(HangoutGunRules.Valid(3)); Assert.IsFalse(HangoutGunRules.Valid(4)); Assert.IsFalse(HangoutGunRules.Valid(-1));
            Assert.AreEqual(HangoutGun.Fists, HangoutGunRules.FromId(200), "a bad id from the wire is just fists");
            Assert.AreEqual("SHOTGUN", HangoutGunRules.Name(HangoutGun.Shotgun));
        }

        [Test]
        public void TheHostHoldsTheOwnerToTheGunsRate()
        {
            Assert.IsTrue(HangoutGunRules.CanFire(10.0, 10.0));
            Assert.IsTrue(HangoutGunRules.CanFire(9.97, 10.0), "a hair early is forgiven");
            Assert.IsFalse(HangoutGunRules.CanFire(9.5, 10.0), "well ahead of the rate is refused");
            Assert.AreEqual(10.26, HangoutGunRules.NextShotAt(10.0, 9.0, .26f), 1e-6, "a long pause never banks a burst");
            Assert.AreEqual(10.52, HangoutGunRules.NextShotAt(10.0, 10.26, .26f), 1e-6, "but an unbroken stream keeps its cadence");
        }

        [Test]
        public void BulletsStackUntilTheyThrowSomeoneAndAQuietMomentForgetsThem()
        {
            double window = 0; int stack = 0;
            for (int i = 0; i < HangoutGunRules.HitsToLaunch - 1; i++) stack = HangoutGunRules.Stack(stack, window, .1 * i, 1, out window);
            Assert.IsFalse(HangoutGunRules.ShouldLaunch(HangoutGun.Smg, stack), "five bullets only stagger");
            stack = HangoutGunRules.Stack(stack, window, .6, 1, out window);
            Assert.IsTrue(HangoutGunRules.ShouldLaunch(HangoutGun.Smg, stack), "the sixth throws them");
            Assert.IsTrue(HangoutGunRules.ShouldLaunch(HangoutGun.Shotgun, 1), "one shotgun blast always does");
            Assert.IsFalse(HangoutGunRules.ShouldLaunch(HangoutGun.Pistol, 1));
            stack = HangoutGunRules.Stack(5, 0, 0 + HangoutGunRules.StaggerWindow + .5, 1, out window);
            Assert.AreEqual(1, stack, "after a quiet moment the count starts over");
            Assert.AreEqual(HangoutGunRules.StaggerWindow + .5, window, 1e-6);
        }

        [Test]
        public void ShotgunThrowsHarderUpClose()
        {
            Assert.Greater(HangoutGunRules.ShotgunLaunchSpeed(1f), HangoutGunRules.ShotgunLaunchSpeed(25f));
            Assert.AreEqual(HangoutGunRules.ShotgunFarSpeed, HangoutGunRules.ShotgunLaunchSpeed(500f), 1e-4f);
        }

        [Test]
        public void SpreadStaysInsideItsCone()
        {
            for (int i = 0; i < 50; i++)
            {
                var offset = HangoutGunRules.SpreadOffset(6.5f, Random.value, Random.value);
                Assert.LessOrEqual(offset.magnitude, 6.5f + 1e-4f);
            }
            Assert.AreEqual(Vector2.zero, HangoutGunRules.SpreadOffset(0f, .5f, .5f));
        }

        [Test]
        public void TheHintNamesTheGunAndHowToChange()
        {
            StringAssert.Contains("PISTOL", HangoutGunRules.Hint(HangoutGun.Pistol, false, false));
            StringAssert.Contains("4 SHOTGUN", HangoutGunRules.Hint(HangoutGun.Pistol, false, false));
            StringAssert.Contains("cycle", HangoutGunRules.Hint(HangoutGun.Smg, true, false));
        }
    }

    public sealed class VehicleRulesTests
    {
        [Test]
        public void ThrottleAcceleratesUpToTopSpeedAndReverseIsSlower()
        {
            float v = 0f;
            for (int i = 0; i < 400; i++) v = VehicleRules.ForwardStep(v, 1f, false, .02f);
            Assert.AreEqual(VehicleRules.MaxForward, v, 1e-3f);
            float r = 0f;
            for (int i = 0; i < 400; i++) r = VehicleRules.ForwardStep(r, -1f, false, .02f);
            Assert.AreEqual(-VehicleRules.MaxReverse, r, 1e-3f);
            Assert.Greater(VehicleRules.ForwardStep(0f, 1f, false, .1f), -VehicleRules.ForwardStep(0f, -1f, false, .1f), "forward pulls harder than reverse");
        }

        [Test]
        public void BrakingCoastingAndTheHandbrake()
        {
            Assert.Less(VehicleRules.ForwardStep(10f, -1f, false, .1f), 10f - VehicleRules.Coast * .1f, "pressing back while rolling forward brakes hard");
            Assert.AreEqual(10f - VehicleRules.Coast * .1f, VehicleRules.ForwardStep(10f, 0f, false, .1f), 1e-4f, "letting go coasts");
            Assert.Less(VehicleRules.ForwardStep(10f, 0f, true, .1f), VehicleRules.ForwardStep(10f, 0f, false, .1f), "the handbrake stops it sooner than coasting");
            Assert.AreEqual(0f, VehicleRules.ForwardStep(.01f, 0f, true, 1f), "and never runs it backwards");
        }

        [Test]
        public void SteeringNeedsSpeedEasesWhenFastAndFlipsInReverse()
        {
            Assert.AreEqual(0f, VehicleRules.YawRate(0f, 1f), "standing still, the wheel turns nothing");
            Assert.Greater(VehicleRules.YawRate(VehicleRules.SteerSpeedRef, 1f), 0f);
            Assert.Less(VehicleRules.YawRate(VehicleRules.MaxForward, 1f), VehicleRules.YawRate(VehicleRules.SteerSpeedRef, 1f), "less lock at full speed");
            Assert.Less(VehicleRules.YawRate(-6f, 1f), 0f, "reversing turns the other way");
            Assert.AreEqual(-VehicleRules.YawRate(8f, 1f), VehicleRules.YawRate(8f, -1f), 1e-4f, "left and right are mirrors");
        }

        [Test]
        public void TyresBiteAndTheHandbrakeLetsTheTailSwing()
        {
            float grip = VehicleRules.LateralStep(8f, false, .1f), slide = VehicleRules.LateralStep(8f, true, .1f);
            Assert.Less(grip, slide, "the tail keeps more sideways speed with the handbrake on");
            Assert.Greater(grip, 0f);
            Assert.AreEqual(8f, VehicleRules.LateralStep(8f, false, 0f), 1e-6f);
        }

        [Test]
        public void BoardingRamsAndBailingOut()
        {
            Assert.IsTrue(VehicleRules.CanBoard(0f, 2)); Assert.IsFalse(VehicleRules.CanBoard(0f, -1), "no free seat");
            Assert.IsFalse(VehicleRules.CanBoard(VehicleRules.BoardMaxSpeed + 1f, 0), "not a car doing fifty");
            Assert.IsFalse(VehicleRules.Rams(VehicleRules.RamMinSpeed - .5f)); Assert.IsTrue(VehicleRules.Rams(-VehicleRules.RamMinSpeed - .5f), "reversing into someone counts too");
            Assert.AreEqual(VehicleRules.RamLaunchMin, VehicleRules.RamLaunchSpeed(VehicleRules.RamMinSpeed), 1e-4f);
            Assert.AreEqual(VehicleRules.RamLaunchMax, VehicleRules.RamLaunchSpeed(100f), 1e-4f);
            Assert.IsTrue(VehicleRules.BailsOut(VehicleRules.BailOutSpeed + 1f)); Assert.IsFalse(VehicleRules.BailsOut(3f));
            Assert.IsTrue(VehicleRules.InputFresh(.1f)); Assert.IsFalse(VehicleRules.InputFresh(VehicleRules.InputStaleSeconds + .1f));
            Assert.IsFalse(VehicleRules.InputFresh(-1f));
        }

        [Test]
        public void DriveInputIsCleanedOfNonsense()
        {
            var clean = DriveInput.Clean(float.NaN, 9f, true);
            Assert.AreEqual(0f, clean.throttle); Assert.AreEqual(1f, clean.steer); Assert.IsTrue(clean.handbrake);
            Assert.AreEqual(-1f, DriveInput.Clean(-5f, 0f, false).throttle);
        }

        [Test]
        public void FourSeatsTheFirstIsTheDrivers()
        {
            var seats = VehicleSeats.Empty;
            Assert.AreEqual(0, seats.FirstFree()); Assert.AreEqual(0, seats.Occupants);
            seats = seats.With(0, 7).With(2, 9);
            Assert.AreEqual(1, seats.FirstFree(), "the next person gets the front passenger seat"); Assert.AreEqual(2, seats.Occupants);
            Assert.AreEqual(0, seats.IndexOf(7)); Assert.AreEqual(2, seats.IndexOf(9)); Assert.AreEqual(-1, seats.IndexOf(8));
            Assert.AreEqual(-1, seats.IndexOf(VehicleSeats.Free), "nobody sits in the 'free' marker");
            seats = seats.With(1, 5).With(3, 6);
            Assert.AreEqual(-1, seats.FirstFree(), "full"); Assert.AreEqual(4, seats.Occupants);
            Assert.AreEqual(VehicleSeats.Free, seats.Get(4), "no fifth seat");
            Assert.IsTrue(seats.Equals(seats.With(9, 1))); Assert.IsFalse(seats.Equals(seats.With(0, VehicleSeats.Free)));
        }

        [Test]
        public void SeatsAndDoorsAreSpreadAroundTheCar()
        {
            var spots = Enumerable.Range(0, 4).Select(i => VehicleRules.SeatOffset(i, .95f, 4.6f)).ToList();
            Assert.AreEqual(4, spots.Distinct().Count());
            Assert.Less(spots[0].x, 0f, "the driver is on the left"); Assert.Greater(spots[1].x, 0f);
            Assert.Greater(spots[0].z, spots[2].z, "front seats ahead of the back");
            Assert.Less(VehicleRules.ExitOffset(0, 0, .95f, 4.6f).x, -.95f, "the driver steps out on their own side, clear of the body");
            Assert.Greater(VehicleRules.ExitOffset(0, 1, .95f, 4.6f).x, .95f, "then the other side");
            Assert.Less(VehicleRules.ExitOffset(0, 2, .95f, 4.6f).z, -2.3f, "then behind");
            Assert.Greater(VehicleRules.ExitOffset(0, 3, .95f, 4.6f).z, 2.3f, "then in front");
        }

        [TestCase(1, 3)] [TestCase(5, 4)] [TestCase(40, 5)]
        public void CarsScaleWithTheRoomButStayInRange(int players, int expected) => Assert.AreEqual(expected, VehicleRules.CarsFor(players));
    }

    public sealed partial class ControllerMenuPlayTests
    {
        // A clear straight run from a point (no walls at chest height) with floor under its far end, for a test to shoot or drive along.
        private static bool FindOpenLine(Vector3 from, float length, out float yaw)
        {
            for (int h = 0; h < 24; h++)
            {
                float heading = h * 15f;
                var dir = Quaternion.Euler(0f, heading, 0f) * Vector3.forward;
                if (Physics.Raycast(from + Vector3.up * 1.1f, dir, length + 2f, ~0, QueryTriggerInteraction.Ignore)) continue;
                if (Physics.Raycast(from + Vector3.up * .5f, dir, length + 2f, ~0, QueryTriggerInteraction.Ignore)) continue;
                if (!Physics.Raycast(from + dir * length + Vector3.up * 2f, Vector3.down, 5f, ~0, QueryTriggerInteraction.Ignore)) continue;
                yaw = heading; return true;
            }
            yaw = 0f; return false;
        }

        // A bot that stands where the test puts it: its brains (movement and the tactics that would climb out of a "hiding spot") off.
        private static void Still(NetworkPlayerCharacter bot)
        {
            foreach (var brain in bot.GetComponents<MonoBehaviour>())
                if (brain is SurvivorBotController || brain is SurvivorTactics) brain.enabled = false;
        }

        private static IEnumerator WaitGame(float seconds) { float until = Time.time + seconds; while (Time.time < until) yield return null; }

        private IEnumerator StartHangoutForTest(int port)
        {
            SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            var start = SessionController.Instance.StartLocalHostAsync("127.0.0.1", (ushort)port, "NetworkTest", hangout: true);
            yield return Until(() => start.IsCompleted, "Hangout host did not start");
            Assert.IsTrue(start.Result.success, start.Result.errorMessage);
            yield return Until(() => MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned && NetworkPlayerCharacter.LocalPlayer, "Hangout scene did not load");
            yield return Until(() => MatchStateNetwork.Instance.Phase.Value == MatchPhase.Playing, "the hangout never opened", 30);
        }

        // Guns: pick one, shoot a friend: they flinch, stumble, never lose health; the SMG's stack and a shotgun blast throw them.
        [UnityTest, Timeout(300000)]
        public IEnumerator HangoutGunsShootFriendsWithoutHurtingThem()
        {
            yield return StartHangoutForTest(18813);
            var match = MatchStateNetwork.Instance; var local = NetworkPlayerCharacter.LocalPlayer;
            var friend = match.SpawnBotSurvivorServer();
            Assert.IsNotNull(friend);
            Still(friend);
            yield return null;
            int fullHealth = GameConfig.Instance.survivorMaxHealth;

            Assert.AreEqual(HangoutGun.Fists, local.HangoutGunHeld, "everyone starts bare-handed");
            Assert.IsFalse(local.SelectHangoutGunServer(9), "nonsense is refused");
            Assert.IsTrue(local.SelectHangoutGunServer((int)HangoutGun.Pistol));
            Assert.AreEqual(HangoutGun.Pistol, local.HangoutGunHeld);
            Assert.IsFalse(local.PerformHangoutShotServer(new Vector3(float.NaN, 0, 0)), "a nonsense aim point is refused");

            Assert.IsTrue(FindOpenLine(local.transform.position, 9f, out float yaw), "no open line to shoot along in the test arena");
            Vector3 SpotAhead(float metres) => local.transform.position + Quaternion.Euler(0, yaw, 0) * Vector3.forward * metres;
            local.TeleportServer(local.transform.position, yaw);
            friend.TeleportServer(SpotAhead(7f), yaw + 180f);
            yield return WaitGame(.25f);
            Vector3 chest() => friend.transform.position + Vector3.up * 1.1f;

            // The gun shows in the shooter's hands on every peer.
            var presentation = local.GetComponent<HangoutGunPresentation>();
            if (presentation != null) { yield return null; yield return null; Assert.AreEqual(HangoutGun.Pistol, presentation.Shown, "the pistol is drawn in their hands"); }

            double before = friend.HitReactionAt.Value;
            Assert.IsTrue(local.PerformHangoutShotServer(chest()), "a pistol shot at a friend in the open");
            yield return null;
            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null) Assert.GreaterOrEqual(BulletTracers.Live, 1, "the shot drew a tracer");
            Assert.AreEqual(fullHealth, friend.Health.Value, "a bullet never hurts");
            Assert.IsTrue(friend.IsAlive.Value);
            Assert.Greater(friend.HitReactionAt.Value, before, "they flinch");
            Assert.IsFalse(local.PerformHangoutShotServer(chest()), "a second pull inside the gun's interval does nothing");
            Assert.IsFalse(friend.IsKnockedDown, "one pistol bullet only stumbles them");

            // The SMG: a stream of bullets stacks, and the sixth within the window throws them.
            Assert.IsTrue(local.SelectHangoutGunServer((int)HangoutGun.Smg));
            yield return WaitGame(.4f);
            friend.TeleportServer(SpotAhead(7f), yaw + 180f);
            yield return WaitGame(.2f);
            int fired = 0;
            for (int i = 0; i < 14 && !friend.IsKnockedDown; i++)
            {
                if (local.PerformHangoutShotServer(chest())) fired++;
                yield return WaitGame(.09f);
            }
            Assert.IsTrue(friend.IsKnockedDown, $"{fired} SMG bullets should have thrown them");
            Assert.GreaterOrEqual(fired, HangoutGunRules.HitsToLaunch - 1);
            Assert.AreEqual(fullHealth, friend.Health.Value, "thrown, not hurt");
            yield return Until(() => !friend.IsKnockedDown, "the friend never got back up", 12);

            // The shotgun: one blast, however many pellets land, and they fly.
            Assert.IsTrue(local.SelectHangoutGunServer((int)HangoutGun.Shotgun));
            yield return WaitGame(.9f);
            friend.TeleportServer(SpotAhead(4f), yaw + 180f);
            yield return WaitGame(.3f);
            Assert.IsTrue(local.PerformHangoutShotServer(chest()));
            yield return Until(() => friend.IsKnockedDown, "a shotgun blast should throw a friend", 4);
            Assert.AreEqual(fullHealth, friend.Health.Value);
            yield return Until(() => !friend.IsKnockedDown, "the friend never got back up", 12);

            // Shooting at nothing is allowed; shooting yourself isn't a thing.
            yield return WaitGame(.9f);
            Assert.IsTrue(local.PerformHangoutShotServer(local.transform.position + Vector3.up * 30f));
            Assert.AreEqual(fullHealth, local.Health.Value);

            // Back to fists: the attack is the slap again.
            Assert.IsTrue(local.SelectHangoutGunServer((int)HangoutGun.Fists));
            Assert.IsFalse(local.PerformHangoutShotServer(chest()), "fists don't shoot");
        }

        // Cars: the prefab spawns on every peer, a friend gets in, the host drives it, riders ride, a friend in the way is thrown, and getting out
        // puts you beside a door (or throws you if the car was flying).
        [UnityTest, Timeout(300000)]
        public IEnumerator HangoutCarsDriveCarryAndRunFriendsOver()
        {
            yield return StartHangoutForTest(18814);
            var match = MatchStateNetwork.Instance; var local = NetworkPlayerCharacter.LocalPlayer;
            Assert.IsTrue(HangoutVehicles.Available, "the car prefab is built (Tools > Hangout > Build car prefab)");
            Assert.GreaterOrEqual(HangoutVehicles.ModelCount, 3, "several models to drive");
            Assert.IsTrue(NetworkManager.Singleton.NetworkConfig.Prefabs.Contains(HangoutVehicles.Prefab), "the car prefab is registered with Netcode");
            int fullHealth = GameConfig.Instance.survivorMaxHealth;

            // A clear run of road for the car and a friend to stand on it.
            Assert.IsTrue(FindOpenLine(local.transform.position + local.transform.forward * 3f, 20f, out float yaw), "no clear 20 m in the test arena");
            Vector3 start = local.transform.position + local.transform.forward * 3f;
            Vector3 along(float m) => start + Quaternion.Euler(0, yaw, 0) * Vector3.forward * m;
            var car = HangoutVehicles.SpawnServer(0, along(3f), yaw);
            Assert.IsNotNull(car, "the host spawns a car");
            yield return Until(() => car.IsSpawned && car.models.Length > 0, "the car never spawned", 5);
            Assert.IsTrue(HangoutVehicle.All.Contains(car));
            Assert.AreEqual(1, car.transform.Cast<Transform>().Count(t => t.name.StartsWith("Model")), "exactly one model is drawn, loaded from its own resource");
            Assert.IsNotNull(car.GetComponentInChildren<Renderer>(), "and it has something to draw");
            Assert.AreEqual(0, car.transform.Cast<Transform>().First(t => t.name.StartsWith("Model")).GetComponentsInChildren<Collider>().Length, "the model carries no colliders of its own");
            yield return WaitGame(.8f);
            Assert.Less(Mathf.Abs(car.transform.position.y - start.y), 1.2f, "the car settled on the ground, it didn't fall through or float");
            Assert.AreEqual(0f, car.Seats.Value.Occupants);

            // Getting in: only from beside the car.
            local.TeleportServer(car.transform.position - car.transform.right * 2.3f, yaw + 90f);
            yield return WaitGame(.2f);
            Assert.IsTrue(car.CanInteract(local), "next to the door the car can be used");
            StringAssert.Contains("Drive", car.GetPromptText(local));
            local.TeleportServer(car.transform.position + car.transform.right * 12f, yaw);
            yield return WaitGame(.2f);
            Assert.IsFalse(car.CanInteract(local), "twelve metres away it can't");
            local.TeleportServer(car.transform.position - car.transform.right * 2.3f, yaw + 90f);
            yield return WaitGame(.2f);
            Assert.IsTrue(car.TryEnterServer(local));
            Assert.AreEqual(0, car.SeatOf(local), "the first one in drives");
            Assert.IsTrue(local.IsHidden.Value); Assert.IsTrue(local.IsRidingVehicle); Assert.AreSame(car, local.RidingVehicle);
            Assert.AreEqual(local.PlayerNameNet.Value.ToString(), car.DriverName);
            Assert.IsFalse(car.CanInteract(local), "you can't board a car you're already in");

            // A friend rides along in the back.
            var friend = match.SpawnBotSurvivorServer();
            Still(friend);
            yield return null;
            friend.TeleportServer(car.transform.position + car.transform.right * 2.3f, yaw - 90f);
            yield return WaitGame(.2f);
            Assert.IsTrue(car.CanInteract(friend)); StringAssert.Contains("Ride", car.GetPromptText(friend));
            Assert.IsTrue(car.TryEnterServer(friend));
            Assert.AreEqual(1, car.SeatOf(friend), "the next one takes the passenger seat");

            // Drive: floor it, the car moves along its heading, stays upright and its riders go with it.
            Vector3 from = car.transform.position;
            for (int i = 0; i < 14; i++) { Assert.IsTrue(local.SetDriveInputServer(DriveInput.Clean(1f, 0f, false))); yield return WaitGame(.1f); }
            float travelled = Vector3.Dot(car.transform.position - from, car.transform.forward);
            Assert.Greater(travelled, 5f, "floored for 1.4 s the car should have gone several metres");
            Assert.Greater(car.SpeedMetresPerSecond, 5f);
            Assert.Greater(car.transform.up.y, .98f, "the car stays on its wheels");
            Assert.Less(Vector3.Distance(local.transform.position, car.transform.position), 3f, "the driver rides in the car");
            Assert.Less(Vector3.Distance(friend.transform.position, car.transform.position), 3f, "and so does the passenger");
            Assert.IsFalse(friend.SetDriveInputServer(DriveInput.Clean(-1f, 0f, false)), "a passenger can't steer");

            // Steering turns it.
            float heading = car.transform.eulerAngles.y;
            for (int i = 0; i < 8; i++) { local.SetDriveInputServer(DriveInput.Clean(.5f, 1f, false)); yield return WaitGame(.1f); }
            Assert.Greater(Mathf.Abs(Mathf.DeltaAngle(heading, car.transform.eulerAngles.y)), 12f, "full right lock should have turned the car");

            // Stop it (handbrake), then horn.
            for (int i = 0; i < 25 && Mathf.Abs(car.SpeedMetresPerSecond) > .5f; i++) { local.SetDriveInputServer(DriveInput.Clean(0f, 0f, true)); yield return WaitGame(.1f); }
            Assert.Less(Mathf.Abs(car.SpeedMetresPerSecond), 1.5f, "the handbrake stops the car");
            car.HonkServer();

            // Everyone out.
            local.PerformInteractServer();
            Assert.IsFalse(local.IsRidingVehicle); Assert.IsFalse(local.IsHidden.Value, "stepped out");
            Assert.AreEqual(-1, car.SeatOf(local)); Assert.AreEqual(1, car.Seats.Value.Occupants, "the passenger is still in");
            Assert.Greater(Vector3.Distance(local.transform.position, car.transform.position), 1.3f, "put beside the car, not inside it");
            Assert.IsFalse(local.IsKnockedDown, "a slow exit is a normal one");
            Assert.IsTrue(car.ExitServer(friend));
            Assert.AreEqual(0, car.Seats.Value.Occupants);

            // Run a friend over: the car gets thrown the friend, who is not hurt.
            Assert.IsTrue(FindOpenLine(car.transform.position, 14f, out float runYaw));
            car.GoHome();   // back where it started, driven nowhere
            yield return WaitGame(.3f);
            Vector3 carAt = car.transform.position;
            car.GetComponent<Rigidbody>().position = carAt;
            car.transform.rotation = Quaternion.Euler(0, yaw, 0); car.GetComponent<Rigidbody>().rotation = Quaternion.Euler(0, yaw, 0);
            var victim = match.SpawnBotSurvivorServer();
            Still(victim);
            yield return null;
            local.TeleportServer(carAt - car.transform.right * 2.3f, yaw + 90f);
            yield return WaitGame(.2f);
            Assert.IsTrue(car.TryEnterServer(local));
            victim.TeleportServer(carAt + car.transform.forward * 8.5f, yaw + 180f);
            yield return WaitGame(.3f);
            float topSpeed = 0f;
            for (int i = 0; i < 40 && !victim.IsKnockedDown; i++)
            {
                local.SetDriveInputServer(DriveInput.Clean(1f, 0f, false));
                topSpeed = Mathf.Max(topSpeed, car.SpeedMetresPerSecond);
                yield return WaitGame(.05f);
            }
            Assert.IsTrue(victim.IsKnockedDown, $"a car doing {topSpeed:0} m/s should throw whoever it meets");
            Assert.AreEqual(fullHealth, victim.Health.Value, "thrown, not hurt");
            Assert.IsTrue(victim.IsAlive.Value);

            // Bail out of a flying car: stepping out throws you.
            for (int i = 0; i < 25 && car.SpeedMetresPerSecond < VehicleRules.BailOutSpeed + 3f; i++) { local.SetDriveInputServer(DriveInput.Clean(1f, 0f, false)); yield return WaitGame(.05f); }
            if (car.SpeedMetresPerSecond > VehicleRules.BailOutSpeed)
            {
                local.PerformInteractServer();
                Assert.IsFalse(local.IsRidingVehicle);
                yield return Until(() => local.IsKnockedDown, "stepping out of a fast car should throw you", 3);
            }
            else Debug.Log("[Test] the car hit something before it could get up to bail-out speed; skipped that check");

            // A real match has no cars.
            yield return Until(() => !local.IsKnockedDown, "got back up", 12);
            match.StartMatchFromHangoutServer();
            yield return Until(() => HangoutVehicle.All.Count == 0, "the cars were not cleared for the match", 5);
        }
    }
}
#endif
