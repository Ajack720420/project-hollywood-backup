#if UNITY_EDITOR
using NUnit.Framework;
using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using UnityEngine;
using UnityEngine.AI;

namespace ProjectHollywood.Editor.Tests
{
    public sealed class ElectricScooterTests
    {
        [Test]
        public void ScooterOutrunsDiddySprintAndHasLimitedBattery()
        {
            var cfg = GameConfig.Instance;
            float diddySprint = cfg != null ? cfg.hunterSprintSpeed : 5.25f;
            float survivorRun = cfg != null ? cfg.survivorMoveSpeed : 6.0f;

            Assert.Greater(ElectricScooterRules.RideSpeed, diddySprint * 1.5f,
                "Scooter must decisively outrun Diddy's sprint.");
            Assert.Greater(ElectricScooterRules.RideSpeed, survivorRun * 1.3f,
                "Scooter must feel noticeably faster than running on foot.");

            // Battery drains cleanly to zero in a finite time (~20s of full throttle), not all game.
            float battery = ElectricScooterRules.BatteryMax;
            float elapsed = 0f;
            while (ElectricScooterRules.HasCharge(battery) && elapsed < 120f)
            {
                battery = ElectricScooterRules.DrainBattery(battery, moving: true, dt: 0.1f, hangoutMode: false);
                elapsed += 0.1f;
            }

            Assert.IsFalse(ElectricScooterRules.HasCharge(battery), "Battery must run out under sustained riding.");
            Assert.That(elapsed, Is.InRange(14f, 28f), "Full battery should give a short tactical burst (~20s), not all match.");

            // In competitive matches, parking never recharges the battery.
            float parked = ElectricScooterRules.ParkBattery(42f, 30f, hangoutMode: false);
            Assert.AreEqual(42f, parked, 0.001f, "Match scooter battery must persist when parked and never recharge.");

            // In Hangout free-roam, parking recharges smoothly.
            float hangoutParked = ElectricScooterRules.ParkBattery(42f, 3f, hangoutMode: true);
            Assert.Greater(hangoutParked, 42f, "Hangout scooter recharges while parked.");
        }

        [Test]
        public void ScooterAutoOpensDoorsFromBothInsideAndOutsideWhileOnFootStaysOutsideOnly()
        {
            Vector3 door = new Vector3(0f, 1.0f, 0f);
            Vector3 inward = Vector3.forward; // +Z is inside the house, -Z is outside on the porch.

            // Riding from INSIDE the house (-Z velocity toward front door) opens the door cleanly.
            Vector3 insideFeet = new Vector3(0f, 0f, 1.5f);
            Vector3 rideOutVel = Vector3.back * ElectricScooterRules.RideSpeed;
            Assert.IsTrue(AutoDoorRules.ScooterApproaching(insideFeet, door, inward, rideOutVel),
                "Scooter rider heading out through a closed house door from inside must trigger auto-open.");
            Assert.IsFalse(AutoDoorRules.Approaching(insideFeet, door, inward, rideOutVel, crouching: false),
                "On-foot movement from inside must still leave the door closed.");

            // Riding from OUTSIDE the house (+Z velocity into doorway) also triggers auto-open.
            Vector3 outsideFeet = new Vector3(0f, 0f, -1.8f);
            Vector3 rideInVel = Vector3.forward * ElectricScooterRules.RideSpeed;
            Assert.IsTrue(AutoDoorRules.ScooterApproaching(outsideFeet, door, inward, rideInVel),
                "Scooter rider heading in from the porch must trigger auto-open.");

            // Riding parallel past the door leaves it closed.
            Vector3 passByVel = Vector3.right * ElectricScooterRules.RideSpeed;
            Assert.IsFalse(AutoDoorRules.ScooterApproaching(outsideFeet, door, inward, passByVel),
                "Riding sideways past a closed door should not open it.");
        }

        [Test]
        public void ScooterCannotDriveIntoOrOverSwimmingPoolButSlidesAlongCoping()
        {
            // Matches DetroitNeighborhood estate pool dimensions (top surface at y = -0.25, waterline = -0.07).
            var pool = new Bounds(new Vector3(57.6f, -0.5f, 126f), new Vector3(8f, 0.5f, 24f));
            const float waterline = -0.07f;

            // Standing on west pool deck right near coping (x = 52.35, pool water starts at 53.60 -> front tire ~53.08, solidly on dry coping).
            Vector3 edgePos = new Vector3(52.35f, 0.05f, 126f);
            Vector3 straightIn = Vector3.right * ElectricScooterRules.RideSpeed;
            Vector3 resStraight = ElectricScooterRules.BlockWaterVelocity(pool, waterline, edgePos, Vector3.right, straightIn, 0.02f, out bool blockedStraight);
            Assert.IsTrue(blockedStraight, "Driving straight at the swimming pool must be blocked at the coping.");
            Assert.Less(resStraight.x, 0.01f, "Inward velocity into the pool must be zeroed.");

            // Front-tire overhang clamp: pushing nose out over water must yield a corrective push back onto dry coping.
            Vector3 encroaching = new Vector3(52.95f, 0.05f, 126f);
            Vector3 pushOut = SwimWater.PushOutVector(pool, waterline, encroaching, Vector3.right);
            Assert.Less(pushOut.x, -0.50f, "PushOutVector must keep even the frontmost rubber cleanly behind pool coping.");
            Assert.IsTrue(SwimWater.ScooterTouchesBounds(pool, waterline, edgePos, Vector3.right, 0.45f),
                "Jump exclusion buffer near pool coping must stay active before crossing into water.");

            // Driving diagonally (East + North) along the pool deck slides cleanly North without entering water!
            Vector3 diagPos = new Vector3(52.56f, 0.05f, 126f);
            Vector3 diagIn = (Vector3.right + Vector3.forward).normalized * ElectricScooterRules.RideSpeed;
            Vector3 resDiag = ElectricScooterRules.BlockWaterVelocity(pool, waterline, diagPos, diagIn.normalized, diagIn, 0.02f, out bool blockedDiag);
            Assert.IsTrue(blockedDiag, "Diagonal push into the pool must trigger the pool edge guard.");
            Assert.Less(resDiag.x, 0.01f, "Diagonal slide must strip the component going into the water.");
            Assert.Greater(resDiag.z, 5.0f, "Diagonal slide must preserve smooth parallel motion along the dry coping.");

            // Backing AWAY (West, -X) from the pool coping must NEVER trap the rider!
            Vector3 backingOut = Vector3.left * ElectricScooterRules.ReverseSpeed;
            Vector3 resBack = ElectricScooterRules.BlockWaterVelocity(pool, waterline, edgePos, Vector3.right, backingOut, 0.02f, out bool blockedBack);
            Assert.IsFalse(blockedBack, "Reversing away from the pool must remain unblocked.");
            Assert.AreEqual(backingOut.x, resBack.x, 0.01f);

            // Jumping / airborne above the pool rim (y = +0.55m) must ALSO be blocked from flying over the pool!
            Vector3 airPos = new Vector3(52.35f, 0.55f, 126f);
            Vector3 resAir = ElectricScooterRules.BlockWaterVelocity(pool, waterline, airPos, Vector3.right, straightIn, 0.02f, out bool blockedAir);
            Assert.IsTrue(blockedAir, "Airborne scooter jumps over the pool rim must also be blocked.");
            Assert.Less(resAir.x, 0.01f);

            // High 2nd-story balcony well above the pool (> 2.6m over waterline) is NOT blocked.
            Vector3 balconyPos = new Vector3(57.6f, 4.5f, 126f);
            ElectricScooterRules.BlockWaterVelocity(pool, waterline, balconyPos, Vector3.right, straightIn, 0.02f, out bool blockedHigh);
            Assert.IsFalse(blockedHigh, "High balconies well above water should not be blocked.");
        }

        [Test]
        public void EveryPlayableMapHasCuratedHighRiskIndoorSpawnSpots()
        {
            string[] scenes =
            {
                MapLandmarks.Scene,            // Detroit (Mansion)
                FreakwoodHillsLayout.Scene,    // LA (Chateau Mansion)
                WhitePartyLayout.Scene,        // NYC (Subway)
                CristalLakeLayout.Scene,       // Cristal Lake (Lodge)
                AfterPartyLayout.Scene,        // After-Party (Party House / HexLeaf)
            };

            foreach (string scene in scenes)
            {
                var spots = ElectricScooterRules.SpawnSpots(scene);
                Assert.IsNotNull(spots, $"SpawnSpots returned null for {scene}");
                Assert.GreaterOrEqual(spots.Length, 3, $"Expected multiple indoor spawn spots for {scene}");
            }

            // Spot-check the specific iconic landmarks requested per level.
            StringAssert.Contains("MANSION", ElectricScooterRules.SpawnSpots(MapLandmarks.Scene)[0].label);
            StringAssert.Contains("CHATEAU", ElectricScooterRules.SpawnSpots(FreakwoodHillsLayout.Scene)[0].label);
            StringAssert.Contains("SUBWAY", ElectricScooterRules.SpawnSpots(WhitePartyLayout.Scene)[0].label);
            StringAssert.Contains("LODGE", ElectricScooterRules.SpawnSpots(CristalLakeLayout.Scene)[0].label);
        }

        [Test]
        public void BuiltScooterVisualPrefabExistsGroundedFacingForwardWithRigNodes()
        {
            var prefab = Resources.Load<GameObject>(ElectricScooterRules.VisualResourcePath);
            Assert.IsNotNull(prefab, $"Missing scooter visual prefab at Resources/{ElectricScooterRules.VisualResourcePath}");

            var inst = Object.Instantiate(prefab);
            try
            {
                var renderers = inst.GetComponentsInChildren<Renderer>(true);
                Assert.Greater(renderers.Length, 10, "Scooter prefab should contain our detailed multi-part Blender mesh.");
                Assert.AreEqual(0, inst.GetComponentsInChildren<Collider>(true).Length, "Visual prefab must not carry stray solid colliders.");

                Bounds bounds = renderers[0].bounds;
                for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);

                Assert.That(bounds.min.y, Is.InRange(-0.04f, 0.04f), "Scooter tires/kickstand must rest flush on y = 0.");
                Assert.That(bounds.size.z, Is.InRange(1.00f, 1.35f), "Scooter length should match real-world ~1.18m along +Z.");
                Assert.That(bounds.size.y, Is.InRange(1.05f, 1.35f), "Scooter height should match real-world ~1.19m.");
                Assert.Less(bounds.size.x, 0.72f, "Scooter width must easily clear standard house doorways.");

                bool hasSteer = false, hasFront = false, hasRear = false, hasKickstand = false;
                foreach (var t in inst.GetComponentsInChildren<Transform>(true))
                {
                    if (t.name == "Steering_Assembly") hasSteer = true;
                    else if (t.name == "Wheel_Front") hasFront = true;
                    else if (t.name == "Wheel_Rear") hasRear = true;
                    else if (t.name == "Kickstand_Assembly") hasKickstand = true;
                }
                Assert.IsTrue(hasSteer && hasFront && hasRear && hasKickstand,
                    $"Expected Blender rig nodes on scooter prefab (steer={hasSteer}, front={hasFront}, rear={hasRear}, kickstand={hasKickstand}).");
            }
            finally
            {
                Object.DestroyImmediate(inst);
            }
        }

        [Test]
        public void AllPlayableScenesHaveValidNavMeshIndoorScooterSpawns()
        {
            string[] scenes =
            {
                MapLandmarks.Scene,
                FreakwoodHillsLayout.Scene,
                WhitePartyLayout.Scene,
                CristalLakeLayout.Scene,
                AfterPartyLayout.Scene,
            };

            foreach (string name in scenes)
            {
                var navData = Resources.Load<NavMeshData>("Navigation/" + name);
                Assert.IsNotNull(navData, $"Missing baked NavMeshData at Resources/Navigation/{name}");
                var instance = NavMesh.AddNavMeshData(navData);
                try
                {
                    var spots = ElectricScooterRules.SpawnSpots(name);
                    int validCount = 0;
                    foreach (var spot in spots)
                    {
                        if (NavMesh.SamplePosition(spot.position, out var hit, 3.2f, NavMesh.AllAreas) &&
                            Mathf.Abs(hit.position.y - spot.position.y) <= 1.4f)
                        {
                            validCount++;
                        }
                    }
                    Assert.GreaterOrEqual(validCount, 1,
                        $"Scene '{name}' had zero NavMesh-valid indoor scooter spawn spots!");
                    Debug.Log($"[ElectricScooterTests] Scene {name}: {validCount}/{spots.Length} curated indoor scooter spots verified on baked NavMesh.");
                }
                finally
                {
                    NavMesh.RemoveNavMeshData(instance);
                }
            }
        }
    }
}
#endif
