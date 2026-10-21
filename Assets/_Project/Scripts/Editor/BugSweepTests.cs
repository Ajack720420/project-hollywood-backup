#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.TestTools;

namespace ProjectHollywood.Editor.Tests
{
    // Regressions for the 2026-10-20 bug sweep, each staged in a real hosted match.
    public sealed partial class ControllerMenuPlayTests
    {
        private static float FloorBelow(Vector3 point)
        {
            Assert.IsTrue(Physics.Raycast(point + Vector3.up * .5f, Vector3.down, out var hit, 20f, ~0, QueryTriggerInteraction.Ignore));
            return hit.point.y;
        }

        [UnityTest]
        public IEnumerator BugSweepStunsDeathsSpectatingHidingDoorsAndOilPickupsBehave()
        {
            yield return StartCloudValidationMatch(3);
            var hunter = NetworkPlayerCharacter.LocalPlayer;
            var survivors = Object.FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None)
                .Where(p => p.IsSpawned && p.Role.Value == PlayerRole.Survivor).OrderBy(p => p.NetworkObjectId).ToArray();
            Assert.AreEqual(3, survivors.Length);
            Vector3 open = FindOpenSpot(hunter.transform.position, out _);
            float floor = FloorBelow(open);

            // 1. A hunter stunned mid-air drops to the floor instead of hanging for the whole stun.
            hunter.TeleportServer(open + Vector3.up * 3f, 0);
            hunter.ApplyStunServer(3f);
            yield return Until(() => hunter.transform.position.y < floor + .15f, "A stunned hunter hung in the air", 2f);
            Assert.IsTrue(hunter.IsStunned.Value, "The drop should happen during the stun");

            // 2. A survivor killed mid-air falls to the floor during the death animation.
            var falling = survivors[0];
            Vector3 deathSpot = open + Vector3.right * 2.5f;
            falling.TeleportServer(deathSpot + Vector3.up * 3f, 0);
            falling.ApplyDamageServer(999, hunter.OwnerClientId);
            Assert.IsFalse(falling.IsAlive.Value);
            yield return Until(() => falling.transform.position.y < FloorBelow(deathSpot) + .1f, "An eliminated survivor floated in the air", 2f);
            Assert.AreEqual(MatchPhase.Playing, MatchStateNetwork.Instance.Phase.Value);

            // 3. Spectating follows one player: an unrelated death never swaps the view; cycling moves on.
            var watched = hunter.SpectatorTarget();
            Assert.IsNotNull(watched);
            var bystander = survivors.Skip(1).First(s => s != watched);
            bystander.ApplyDamageServer(999, hunter.OwnerClientId);
            yield return new WaitForSecondsRealtime(.6f); // past the half-second rescan
            Assert.AreSame(watched, hunter.SpectatorTarget(), "Another player's death changed the spectated player");
            typeof(NetworkPlayerCharacter).GetField("_spectateAdvance", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(hunter, true);
            var next = hunter.SpectatorTarget();
            Assert.AreNotSame(watched, next, "Cycling should move to another living player");
            Assert.IsTrue(next.IsAlive.Value);

            // 4. A hunter search always pulls the survivor out, even when every clear exit is blocked.
            var hider = survivors.Single(s => s.IsAlive.Value);
            var spot = Object.FindObjectsByType<HidingSpotInteractable>(FindObjectsSortMode.None).First(s => s.spotDisplayName == "Test Wardrobe A");
            yield return Until(() => !hunter.IsStunned.Value, "Stun did not expire", 5f);
            hider.TeleportServer(spot.entryPoint.position, spot.transform.eulerAngles.y + 180f);
            Physics.SyncTransforms();
            spot.InteractServer(hider);
            Assert.IsTrue(hider.IsHidden.Value);
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                wall.name = "Exit blocker"; wall.transform.position = spot.entryPoint.position + Vector3.up;
                wall.transform.rotation = spot.transform.rotation; wall.transform.localScale = new Vector3(5, 2, 5);
                hunter.TeleportServer(spot.entryPoint.position, spot.transform.eulerAngles.y + 180f);
                Physics.SyncTransforms();
                Assert.IsTrue(spot.CanInteract(hunter));
                spot.InteractServer(hunter);
                Assert.IsFalse(hider.IsHidden.Value, "A blocked exit let the survivor survive a search");
                Assert.IsFalse(spot.IsOccupied.Value);
            }
            finally { Object.Destroy(wall); }
            yield return Frames(3);

            // 5. A door never closes onto someone else standing in its swing.
            Vector3 doorSpot = FindOpenSpot(hunter.transform.position + Vector3.forward * 12, out _);
            var root = new GameObject("Bug sweep door"); root.SetActive(false);
            root.transform.position = doorSpot; root.AddComponent<NetworkObject>();
            var hinge = new GameObject("Hinge").transform; hinge.SetParent(root.transform, false);
            var leaf = GameObject.CreatePrimitive(PrimitiveType.Cube);
            leaf.transform.SetParent(hinge, false); leaf.transform.localPosition = new Vector3(.6f, 1.1f, 0); leaf.transform.localScale = new Vector3(1.2f, 2.2f, .12f);
            var door = root.AddComponent<DoorInteractable>();
            door.hingePivot = hinge; door.blockingCollider = leaf.GetComponent<Collider>(); door.openAngleYaw = 90;
            root.SetActive(true);
            try
            {
                hider.TeleportServer(root.transform.TransformPoint(new Vector3(.8f, 0, -.8f)), 0); Physics.SyncTransforms();
                Assert.IsTrue(door.ClosingBlockedByCharacter(), "Someone in the swing should hold the door open");
                Assert.IsFalse(door.ClosingBlockedByCharacter(hider), "The player closing the door is never blocked by themself");
                hider.TeleportServer(root.transform.TransformPoint(new Vector3(-.46f, 0, -.6f)), 0); Physics.SyncTransforms();
                Assert.IsFalse(door.ClosingBlockedByCharacter(), "Leaning on the open leaf is outside the closing swing");
                hider.TeleportServer(root.transform.TransformPoint(new Vector3(4, 0, 4)), 0); Physics.SyncTransforms();
                Assert.IsFalse(door.ClosingBlockedByCharacter());
            }
            finally { Object.Destroy(root); }

            // 6. Oil on the floor tops up the hunter's oil gun even with full bottles.
            var oil = Object.FindObjectsByType<WorldItemPickup>(FindObjectsSortMode.None).First(p => p.itemType == PickupItemType.BabyOil);
            oil.ResetPickupServer();
            Vector3 beside = oil.transform.position + Vector3.right * 1.2f;
            hunter.TeleportServer(new Vector3(beside.x, FloorBelow(beside) + .05f, beside.z), 270);
            Physics.SyncTransforms();
            int maxOil = Config.GameConfig.Instance.maxBabyOilCarry;
            hunter.BabyOilCount.Value = maxOil; hunter.OilGunPressure.Value = 0;
            Assert.IsTrue(oil.CanInteract(hunter), "Full bottles should still let the hunter refill the oil gun");
            StringAssert.Contains("Refill", oil.GetPromptText(hunter));
            oil.InteractServer(hunter);
            Assert.Greater(hunter.OilGunPressure.Value, 0, "The pickup should refill the oil gun");
            Assert.IsFalse(oil.IsAvailable.Value);
            oil.ResetPickupServer();
            hunter.OilGunPressure.Value = hunter.OilGunCapacity;
            Assert.IsFalse(oil.CanInteract(hunter), "Full bottles and a full gun leave the oil for later");
        }
    }
}
#endif
