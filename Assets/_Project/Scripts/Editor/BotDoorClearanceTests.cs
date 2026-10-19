#if UNITY_EDITOR
using NUnit.Framework;
using ProjectHollywood.Interaction;
using ProjectHollywood.Player;
using Unity.Netcode;
using UnityEngine;

namespace ProjectHollywood.Editor.Tests
{
    public sealed class BotDoorClearanceTests
    {
        private GameObject _root, _actor;
        private DoorInteractable _door;
        private CapsuleCollider _probe;
        private readonly Vector3 _origin = new Vector3(1000, 1000, 1000);

        [SetUp]
        public void Setup()
        {
            _root = new GameObject("Door swing physics fixture");
            _root.SetActive(false); _root.transform.position = _origin;
            _root.AddComponent<NetworkObject>();
            var hinge = new GameObject("Hinge").transform; hinge.SetParent(_root.transform, false);
            var leaf = GameObject.CreatePrimitive(PrimitiveType.Cube);
            leaf.transform.SetParent(hinge, false);
            leaf.transform.localPosition = new Vector3(.6f, 1.1f, 0);
            leaf.transform.localScale = new Vector3(1.2f, 2.2f, .12f);
            _door = _root.AddComponent<DoorInteractable>();
            _door.hingePivot = hinge; _door.blockingCollider = leaf.GetComponent<Collider>(); _door.openAngleYaw = 90;
            _root.SetActive(true);
            // EditMode does not invoke this component's normal play-mode Awake callback.
            typeof(DoorInteractable).GetMethod("Awake",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).Invoke(_door,null);
            _actor = new GameObject("Door swing query actor"); _actor.transform.position = _origin;
            _probe = BotCollisionSteering.CreateProbe(_actor.transform);
            Physics.SyncTransforms();
        }

        [TearDown]
        public void Cleanup()
        {
            Object.DestroyImmediate(_actor); Object.DestroyImmediate(_root);
        }

        [TestCase(0), TestCase(90), TestCase(180), TestCase(270)]
        public void MovingLeafDetectsAnActorBetweenTheClosedAndOpenPoses(float yaw)
        {
            _root.transform.rotation = Quaternion.Euler(0,yaw,0); Physics.SyncTransforms();
            Assert.IsTrue(_door.SweepIntersects(_probe, _root.transform.TransformPoint(new Vector3(.8f, 0, -.8f)), Quaternion.identity, .38f));
        }

        [Test]
        public void APositionBehindTheHingeIsSafeEvenInsideTheConservativeCircle()
        {
            Assert.IsFalse(_door.SweepIntersects(_probe, _origin + new Vector3(-.8f, 0, -.8f), Quaternion.identity, .38f));
            Assert.IsFalse(_door.SweepIntersects(_probe, _origin + new Vector3(3, 0, -3), Quaternion.identity, .38f));
        }

        [Test]
        public void ClearanceQueriesDoNotMoveTheDoorOrChangeTheQueryCapsule()
        {
            float radius = _probe.radius; Quaternion rotation = _door.hingePivot.rotation;
            _door.SweepIntersects(_probe, _origin + new Vector3(.8f, 0, -.8f), Quaternion.identity, .38f);
            Assert.AreEqual(radius, _probe.radius);
            Assert.AreEqual(rotation, _door.hingePivot.rotation);
        }
    }
}
#endif
