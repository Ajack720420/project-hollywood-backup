#if UNITY_EDITOR
using NUnit.Framework;
using Unity.Netcode;
using UnityEngine;
using ProjectHollywood.Interaction;
using ProjectHollywood.Player;

namespace ProjectHollywood.Editor.Tests
{
    // Shared hiding access must preserve source-map lockers while preventing
    // through-wall hiding in rotated/scaled architectural closet volumes.
    public sealed class BuiltInClosetAccessTests
    {
        GameObject actorRoot, spotRoot;
        NetworkPlayerCharacter actor;
        HidingSpotInteractable spot;
        BoxCollider volume;
        BuiltInClosetDoor door;

        [SetUp]
        public void SetUp()
        {
            var origin = new Vector3(900, 20, -700);
            actorRoot = new GameObject("Temporary closet access actor");
            actorRoot.transform.position = origin;
            actorRoot.AddComponent<NetworkObject>();
            new GameObject("HunterVisual").transform.SetParent(actorRoot.transform, false);
            new GameObject("SurvivorVisual").transform.SetParent(actorRoot.transform, false);
            actor = actorRoot.AddComponent<NetworkPlayerCharacter>();

            spotRoot = new GameObject("Temporary architectural closet");
            spotRoot.transform.position = origin;
            spotRoot.AddComponent<NetworkObject>();
            spot = spotRoot.AddComponent<HidingSpotInteractable>();
            var interior = new GameObject("Physical interior");
            interior.transform.SetParent(spotRoot.transform, false);
            interior.transform.localRotation = Quaternion.Euler(0, 45, 0);
            interior.transform.localScale = new Vector3(1.6f, 1, .8f);
            volume = interior.AddComponent<BoxCollider>();
            volume.isTrigger = true;
            volume.center = new Vector3(0, .9f, 0);
            volume.size = new Vector3(2, 1.8f, .4f);
            spot.accessVolume = volume;

            var doorway = new GameObject("Physical door");
            doorway.transform.SetParent(spotRoot.transform, false);
            door = doorway.AddComponent<BuiltInClosetDoor>();
            door.hidingSpot = spot;
            PlaceCentre(new Vector3(.25f, .9f, 0));
        }

        void PlaceCentre(Vector3 volumeLocal)
        {
            actorRoot.transform.position = volume.transform.TransformPoint(volumeLocal) - Vector3.up * .9f;
            Physics.SyncTransforms();
        }

        [TearDown]
        public void TearDown()
        {
            if (actorRoot) Object.DestroyImmediate(actorRoot);
            if (spotRoot) Object.DestroyImmediate(spotRoot);
            Physics.SyncTransforms();
        }

        [Test]
        public void NullVolumeRetainsLegacySurvivorAccess()
        {
            PlaceCentre(new Vector3(.9f, .9f, .35f));
            Assert.IsFalse(spot.CanInteract(actor), "Assigned physical volume rejects this outside point.");
            spot.accessVolume = null;
            Assert.IsTrue(spot.CanInteract(actor), "Source-map hiding spots have no assigned volume.");
        }

        [Test]
        public void RotatedScaledVolumeAllowsActualInterior()
        {
            Assert.IsTrue(spot.CanInteract(actor));
            Assert.IsTrue(door.CanInteract(actor));
        }

        [Test]
        public void RotatedVolumeRejectsOutsidePointWithinWorldBounds()
        {
            PlaceCentre(new Vector3(.9f, .9f, .35f));
            var centre = actorRoot.transform.position + Vector3.up * .9f;
            Assert.IsTrue(volume.bounds.Contains(centre), "Fixture must expose the AABB false positive.");
            Assert.Greater(Vector3.Distance(volume.ClosestPoint(centre), centre), .08f);
            Assert.IsFalse(spot.CanInteract(actor), "World bounds alone must not allow through-wall hiding.");
        }

        [Test]
        public void DisabledAssignedVolumeRejectsHiding()
        {
            Assert.IsTrue(spot.CanInteract(actor));
            volume.enabled = false;
            Physics.SyncTransforms();
            Assert.IsFalse(spot.CanInteract(actor));
        }

        [Test]
        public void InactiveAssignedVolumeRejectsHiding()
        {
            Assert.IsTrue(spot.CanInteract(actor));
            volume.gameObject.SetActive(false);
            Physics.SyncTransforms();
            Assert.IsFalse(spot.CanInteract(actor));
        }

        [Test]
        public void ReenabledVolumeRestoresPhysicalAccess()
        {
            volume.enabled = false;
            Assert.IsFalse(spot.CanInteract(actor));
            volume.enabled = true;
            Physics.SyncTransforms();
            Assert.IsTrue(spot.CanInteract(actor));
        }

        [Test]
        public void NewDoorWithoutVolumeRejectsAccess()
        {
            Assert.IsTrue(door.CanInteract(actor));
            spot.accessVolume = null;
            Assert.IsFalse(door.CanInteract(actor));
            Assert.IsTrue(spot.CanInteract(actor), "Legacy hiding access remains independent of new door setup.");
        }

        [Test]
        public void DisabledVolumeRejectsNewDoorAccess()
        {
            Assert.IsTrue(door.CanInteract(actor));
            volume.enabled = false;
            Physics.SyncTransforms();
            Assert.IsFalse(door.CanInteract(actor));
        }

        [Test]
        public void InactiveVolumeRejectsNewDoorAccess()
        {
            Assert.IsTrue(door.CanInteract(actor));
            volume.gameObject.SetActive(false);
            Physics.SyncTransforms();
            Assert.IsFalse(door.CanInteract(actor));
        }
    }
}
#endif
