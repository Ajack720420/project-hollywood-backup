#if UNITY_EDITOR
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ProjectHollywood.Editor.Tests
{
    public sealed partial class ControllerMenuPlayTests
    {
        [UnityTest]
        public IEnumerator ElectricScooterRidesOutHouseDoorsDownPorchOutrunsDiddyAndDrainsBattery()
        {
            SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            SessionController.Instance.preferredRole = PlayerRole.Hunter;
            var host = SessionController.Instance.StartLocalHostAsync("127.0.0.1", 7898, "NetworkTest");
            yield return Until(() => host.IsCompleted, "Host startup timed out");
            Assert.IsTrue(host.Result.success, host.Result.errorMessage);
            yield return Until(() => NetworkPlayerCharacter.LocalPlayer && MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned, "Lobby did not load");

            var hunter = NetworkPlayerCharacter.LocalPlayer;
            var match = MatchStateNetwork.Instance;
            hunter.SetLobbyReadyRpc(true);
            var guest = match.SpawnBotSurvivorServer();
            guest.GetComponent<SurvivorTactics>().enabled = false;
            match.RequestAdvanceRoundOrEndServerRpc(); yield return null;
            match.RequestAdvanceRoundOrEndServerRpc(); yield return null;
            yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Match did not start");
            hunter.IsBot.Value = true;
            hunter.GetComponent<HunterBotController>().enabled = false;

            Assert.IsTrue(match.IsScooterActive, "Match start must spawn the electric scooter.");
            Assert.That(match.ScooterBatteryPercent, Is.EqualTo(100f).Within(0.5f));

            // Hunter (Diddy) cannot mount the survivor escape scooter.
            Vector3 scooterPos = match.ElectricScooter.Value.position;
            hunter.TeleportServer(scooterPos + Vector3.right * 0.5f, 0f);
            Assert.IsFalse(match.TryMountScooterServer(hunter), "Diddy must not be allowed to ride the scooter.");

            // Build a house + closed front door + descending 3-step porch to verify riding OUT through doors & DOWN porches.
            GameObject fixture = null;
            DoorInteractable door = null;
            var refreshHouses = typeof(HouseLayout).GetMethod("Find", BindingFlags.Static | BindingFlags.NonPublic);
            var simulate = typeof(NetworkPlayerCharacter).GetMethod("SimulateOnFoot", BindingFlags.Instance | BindingFlags.NonPublic);
            var tickScooter = typeof(MatchStateNetwork).GetMethod("TickElectricScooterServer", BindingFlags.Instance | BindingFlags.NonPublic);
            var scanTime = typeof(NetworkPlayerCharacter).GetField("_nextAutoDoorCheck", BindingFlags.Instance | BindingFlags.NonPublic);
            bool guestEnabled = guest.enabled;

            try
            {
                guest.enabled = false;
                var origin = new Vector3(920f, 40f, -920f);
                fixture = new GameObject(HouseLayout.LotsRoot);
                var lot = new GameObject("Lot_ScooterPorchTest"); lot.transform.SetParent(fixture.transform, false);
                var house = new GameObject("HOUSE"); house.transform.SetParent(lot.transform, false);

                var walls = GameObject.CreatePrimitive(PrimitiveType.Cube);
                walls.name = "Walls"; walls.transform.SetParent(house.transform, false);
                walls.transform.position = origin + Vector3.up * 1.5f;
                walls.transform.localScale = new Vector3(10f, 3f, 12f);
                Object.Destroy(walls.GetComponent<Collider>());
                walls.GetComponent<Renderer>().enabled = false;

                // Raised house + porch floor (y = origin.y + 0.6f), stepping down 3 risers (0.2m each) to ground (origin.y).
                void AddBlock(string name, Vector3 pos, Vector3 size)
                {
                    var go = new GameObject(name);
                    go.transform.SetParent(fixture.transform, false);
                    go.transform.position = pos;
                    go.AddComponent<BoxCollider>().size = size;
                }
                AddBlock("HouseAndPorchFloor", origin + new Vector3(0f, 0.3f, 1.5f), new Vector3(12f, 0.6f, 15f)); // top at +0.6, ends at z = +9
                AddBlock("PorchStep1", origin + new Vector3(0f, 0.2f, 9.35f), new Vector3(4f, 0.4f, 0.7f));       // top at +0.4
                AddBlock("PorchStep2", origin + new Vector3(0f, 0.1f, 10.05f), new Vector3(4f, 0.2f, 0.7f));      // top at +0.2
                AddBlock("StreetGround", origin + new Vector3(0f, -0.5f, 16f), new Vector3(24f, 1.0f, 18f));      // top at 0.0

                // Closed front door on the house wall at z = +6.0.
                var root = new GameObject("ScooterTestDoor"); root.SetActive(false); root.transform.SetParent(house.transform, false);
                root.transform.position = origin + new Vector3(0f, 0.6f, 6f);
                var hinge = new GameObject("Hinge"); hinge.transform.SetParent(root.transform, false); hinge.transform.localPosition = Vector3.left * 0.6f;
                var leaf = new GameObject("Leaf"); leaf.transform.SetParent(hinge.transform, false); leaf.transform.localPosition = new Vector3(0.6f, 1f, 0f);
                var doorCol = leaf.AddComponent<BoxCollider>(); doorCol.size = new Vector3(1.2f, 2f, 0.12f);
                root.AddComponent<NetworkObject>();
                door = root.AddComponent<DoorInteractable>();
                door.hingePivot = hinge.transform;
                door.blockingCollider = doorCol;
                root.SetActive(true);
                Physics.SyncTransforms();
                door.GetComponent<NetworkObject>().Spawn();
                yield return null;
                refreshHouses.Invoke(null, new object[] { SceneManager.GetActiveScene() });

                // Park scooter inside the house and mount it as Survivor.
                Vector3 insideHouse = origin + new Vector3(0f, 0.62f, 3.8f);
                var scState = match.ElectricScooter.Value;
                scState.position = insideHouse;
                scState.yaw = 0f;
                scState.ridden = false;
                scState.riderId = 0;
                scState.battery = 100f;
                match.ElectricScooter.Value = scState;

                guest.TeleportServer(insideHouse + Vector3.back * 0.4f, 0f);
                Physics.SyncTransforms();
                Assert.IsTrue(match.TryMountScooterServer(guest), "Survivor should mount the parked scooter.");
                Assert.IsTrue(guest.IsRidingScooter, "Survivor IsRidingScooter must be true after mounting.");

                // Ride straight forward (+Z) from INSIDE the house -> through the CLOSED door -> down the porch steps onto street!
                float vertical = -2f;
                Vector3 startRidePos = guest.transform.position;
                float totalDt = 0f;
                for (int step = 0; step < 55; step++)
                {
                    scanTime.SetValue(guest, 0f);
                    object[] args = { Vector2.up, 0f, false, false, vertical, 0.02f, true, false };
                    simulate.Invoke(guest, args);
                    vertical = (float)args[4];
                    tickScooter.Invoke(match, new object[] { 0.02f });
                    totalDt += 0.02f;
                    // Once door opens, immediately let the leaf collider clear as in live frames.
                    if (door.IsOpen.Value && doorCol.enabled) doorCol.enabled = false;
                }

                Assert.IsTrue(door.IsOpen.Value, "Riding the electric scooter from INSIDE a house toward its closed door must auto-open it.");
                float forwardDistance = guest.transform.position.z - startRidePos.z;
                float avgSpeed = forwardDistance / totalDt;
                float diddySprint = GameConfig.Instance != null ? GameConfig.Instance.hunterSprintSpeed : 5.25f;

                Assert.Greater(guest.transform.position.z, origin.z + 10.2f,
                    $"Scooter should ride cleanly out the door and down the porch onto the street (ended z={guest.transform.position.z:F2}, porch end={origin.z + 10.4f:F2}).");
                Assert.Less(guest.transform.position.y, origin.y + 0.15f,
                    $"Scooter should descend smoothly to street level down the porch steps (y={guest.transform.position.y:F2}).");
                Assert.Greater(avgSpeed, diddySprint * 1.4f,
                    $"Scooter ride speed ({avgSpeed:F2} m/s) must outrun Diddy's sprint ({diddySprint:F2} m/s).");

                // Battery must have drained during the ride, and persist across dismount & remount.
                float midBattery = match.ScooterBatteryPercent;
                Assert.Less(midBattery, 98f, "Battery should drain while riding.");
                Assert.IsTrue(match.DismountScooterServer(guest), "Survivor should hop off cleanly.");
                Assert.IsFalse(guest.IsRidingScooter);
                Assert.AreEqual(midBattery, match.ScooterBatteryPercent, 0.5f, "Remaining battery must persist when parked.");

                // Remount and run out the remaining battery to 0% -> forces automatic dismount & blocks further riding.
                Assert.IsTrue(match.TryMountScooterServer(guest), "Survivor should remount while charge remains.");
                for (int step = 0; step < 300 && guest.IsRidingScooter; step++)
                {
                    object[] args = { Vector2.up, 0f, false, false, vertical, 0.1f, true, false };
                    simulate.Invoke(guest, args);
                    vertical = (float)args[4];
                    tickScooter.Invoke(match, new object[] { 0.1f });
                }

                Assert.IsFalse(guest.IsRidingScooter, "Scooter must force dismount when battery hits 0%.");
                Assert.LessOrEqual(match.ScooterBatteryPercent, 0.1f, "Depleted scooter battery must be 0%.");
                Assert.IsFalse(match.TryMountScooterServer(guest), "Depleted scooter cannot be ridden again in the same match.");
            }
            finally
            {
                if (door && door.IsSpawned) door.GetComponent<NetworkObject>().Despawn(false);
                if (fixture) Object.DestroyImmediate(fixture);
                guest.enabled = guestEnabled;
                refreshHouses.Invoke(null, new object[] { SceneManager.GetActiveScene() });
                Physics.SyncTransforms();
            }
        }
    }
}
#endif
