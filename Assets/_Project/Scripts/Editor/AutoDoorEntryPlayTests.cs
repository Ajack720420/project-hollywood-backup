#if UNITY_EDITOR
using System.Collections;
using System.Reflection;
using NUnit.Framework;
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
        public IEnumerator AutoDoorEntryRunsFromOutsideButInsideStillNeedsUse()
        {
            SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            SessionController.Instance.preferredRole = PlayerRole.Hunter;
            var host = SessionController.Instance.StartLocalHostAsync("127.0.0.1", 7899, "NetworkTest");
            yield return Until(() => host.IsCompleted, "Host startup timed out");
            Assert.IsTrue(host.Result.success, host.Result.errorMessage);
            yield return Until(() => NetworkPlayerCharacter.LocalPlayer && MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned, "Lobby did not load");
            var hunter = NetworkPlayerCharacter.LocalPlayer; var match = MatchStateNetwork.Instance;
            hunter.SetLobbyReadyRpc(true);
            var guest = match.SpawnBotSurvivorServer();
            guest.GetComponent<SurvivorTactics>().enabled = false;
            match.RequestAdvanceRoundOrEndServerRpc(); yield return null;
            match.RequestAdvanceRoundOrEndServerRpc(); yield return null;
            yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Match did not start");
            hunter.IsBot.Value = true; hunter.GetComponent<HunterBotController>().enabled = false;

            GameObject fixture = null; DoorInteractable door = null;
            var refreshHouses = typeof(HouseLayout).GetMethod("Find", BindingFlags.Static | BindingFlags.NonPublic);
            var simulate = typeof(NetworkPlayerCharacter).GetMethod("SimulateOnFoot", BindingFlags.Instance | BindingFlags.NonPublic);
            var scanTime = typeof(NetworkPlayerCharacter).GetField("_nextAutoDoorCheck", BindingFlags.Instance | BindingFlags.NonPublic);
            bool guestEnabled = guest.enabled;
            try
            {
                guest.enabled = false; // Drive real movement steps below without the bot or input reader replacing them.
                var origin = new Vector3(950, 40, -950);
                fixture = new GameObject(HouseLayout.LotsRoot);
                var lot = new GameObject("Lot_AutoEntryTest"); lot.transform.SetParent(fixture.transform, false);
                var house = new GameObject("HOUSE"); house.transform.SetParent(lot.transform, false);
                var walls = GameObject.CreatePrimitive(PrimitiveType.Cube);
                walls.name = "Walls"; walls.transform.SetParent(house.transform, false);
                walls.transform.position = origin + Vector3.up * 1.5f; walls.transform.localScale = new Vector3(10, 3, 12);
                Object.Destroy(walls.GetComponent<Collider>());
                walls.GetComponent<Renderer>().enabled = false; // Bounds describe the house; they are not a solid collision box.
                var floor = new GameObject("Temporary test floor"); floor.transform.SetParent(fixture.transform, false);
                floor.transform.position = origin + Vector3.down * .5f;
                floor.AddComponent<BoxCollider>().size = new Vector3(20, 1, 20);

                var root = new GameObject("House entry test door"); root.SetActive(false); root.transform.SetParent(house.transform, false);
                root.transform.position = origin + Vector3.forward * 6f;
                var hinge = new GameObject("Hinge"); hinge.transform.SetParent(root.transform, false); hinge.transform.localPosition = Vector3.left * .6f;
                var leaf = new GameObject("Leaf"); leaf.transform.SetParent(hinge.transform, false); leaf.transform.localPosition = new Vector3(.6f, 1, 0);
                var collider = leaf.AddComponent<BoxCollider>(); collider.size = new Vector3(1.2f, 2, .12f);
                root.AddComponent<NetworkObject>(); door = root.AddComponent<DoorInteractable>();
                door.hingePivot = hinge.transform; door.blockingCollider = collider;
                root.SetActive(true); Physics.SyncTransforms();
                door.GetComponent<NetworkObject>().Spawn();
                yield return null; // Finish removing the wall-box collider.
                refreshHouses.Invoke(null, new object[] { SceneManager.GetActiveScene() });
                Assert.IsNotNull(door.OutsideHouse, "the test door should be recognised as a house entrance");

                void RunFrom(float side, Vector2 move, bool crouch = false)
                {
                    var feet = door.TraversalCenter + Vector3.forward * side; feet.y = origin.y + .03f;
                    guest.TeleportServer(feet, side > 0 ? 180f : 0f);
                    guest.IsCrouching.Value = crouch;
                    scanTime.SetValue(guest, 0f); Physics.SyncTransforms();
                    simulate.Invoke(guest, new object[] { move, side > 0 ? 180f : 0f, false, false, -2f, .02f, true, false });
                }

                RunFrom(1.8f, Vector2.up);
                Assert.IsTrue(door.IsOpen.Value, "running in from outside should open the door through ordinary movement");
                uint opened = guest.Interaction.Value.sequence;
                RunFrom(1.8f, Vector2.up);
                Assert.IsTrue(door.IsOpen.Value, "auto entry must never close an already-open door");
                Assert.AreEqual(opened, guest.Interaction.Value.sequence, "an open door must not replay its open action");

                door.IsOpen.Value = false;
                RunFrom(-.8f, Vector2.up);
                Assert.IsFalse(door.IsOpen.Value, "running at the door from inside still needs USE");
                RunFrom(-.8f, Vector2.up, true);
                Assert.IsFalse(door.IsOpen.Value, "creeping beside it inside must not open it");
                RunFrom(1.8f, Vector2.up, true);
                Assert.IsFalse(door.IsOpen.Value, "crouching outside is also deliberate/manual");
                RunFrom(1.8f, Vector2.up * .25f);
                Assert.IsFalse(door.IsOpen.Value, "a slow approach is not a run");
                RunFrom(1.8f, Vector2.right);
                Assert.IsFalse(door.IsOpen.Value, "running past the doorway is not entering it");
                RunFrom(1.8f, Vector2.down);
                Assert.IsFalse(door.IsOpen.Value, "running away must not open it");

                var blocker = new GameObject("Wall between runner and door"); blocker.transform.SetParent(fixture.transform, false);
                blocker.transform.position = door.TraversalCenter + Vector3.forward * .9f;
                blocker.AddComponent<BoxCollider>().size = new Vector3(2, 2, .12f);
                RunFrom(1.8f, Vector2.up);
                Assert.IsFalse(door.IsOpen.Value, "automatic entry must respect intervening walls");
                blocker.SetActive(false);

                door.JammedUntil.Value = guest.PresentationTime + 30;
                RunFrom(1.8f, Vector2.up);
                Assert.IsFalse(door.IsOpen.Value, "a jam is not bypassed");
                door.JammedUntil.Value = 0;
                door.BracedUntil.Value = guest.PresentationTime + 30;
                RunFrom(1.8f, Vector2.up);
                Assert.IsFalse(door.IsOpen.Value, "a brace is not bypassed");
                Assert.AreEqual(0, door.BraceKicks.Value, "automatic entry must not initiate a kick");
                door.BracedUntil.Value = 0;
                door.LockedUntil.Value = guest.PresentationTime + 30;
                RunFrom(1.8f, Vector2.up);
                Assert.IsFalse(door.IsOpen.Value, "security lockdown remains locked");
                door.LockedUntil.Value = 0;

                RunFrom(-.8f, Vector2.zero);
                guest.PerformInteractServer();
                Assert.IsTrue(door.IsOpen.Value, "USE still opens the door from inside");
                door.InteractServer(guest);
                Assert.IsFalse(door.IsOpen.Value);
                Assert.IsTrue(door.Braced, "shutting the door from inside still braces it");
                RunFrom(1.8f, Vector2.up);
                Assert.IsFalse(door.IsOpen.Value, "a fleeing player cannot reopen a door someone braced");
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
