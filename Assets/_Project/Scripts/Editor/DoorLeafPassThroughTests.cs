#if UNITY_EDITOR
using NUnit.Framework;
using ProjectHollywood.Interaction;
using ProjectHollywood.Player;
using UnityEngine;

namespace ProjectHollywood.Editor.Tests
{
    /// <summary>Opening a door must not shove whoever stands in the leaf's swing (DoorLeafPassThrough).</summary>
    public sealed class DoorLeafPassThroughTests
    {
        private GameObject _root, _person, _probeOwner;
        private Transform _hinge;
        private Collider _leaf;
        private CharacterController _controller;
        private CapsuleCollider _probe;
        private readonly Vector3 _origin = new Vector3(2000, 1000, 2000);

        [SetUp]
        public void Setup()
        {
            _root = new GameObject("Door pass-through fixture"); _root.transform.position = _origin;
            _hinge = new GameObject("Hinge").transform; _hinge.SetParent(_root.transform, false);
            var leaf = GameObject.CreatePrimitive(PrimitiveType.Cube);
            leaf.transform.SetParent(_hinge, false);
            leaf.transform.localPosition = new Vector3(.6f, 1.1f, 0f);
            leaf.transform.localScale = new Vector3(1.2f, 2.2f, .12f);
            _leaf = leaf.GetComponent<Collider>();
            // Someone standing in the way: the leaf swings from along +x round to along -z, and they are on that arc.
            _person = new GameObject("Person");
            _person.transform.position = _origin + new Vector3(.6f, 0f, -.6f);
            _controller = _person.AddComponent<CharacterController>();
            _controller.height = 1.8f; _controller.radius = .3f; _controller.center = new Vector3(0f, .9f, 0f);
            _controller.minMoveDistance = 0f;
            _probeOwner = new GameObject("Probe owner");
            _probe = BotCollisionSteering.CreateProbe(_probeOwner.transform);
            Physics.SyncTransforms();
        }

        [TearDown]
        public void Cleanup()
        {
            Object.DestroyImmediate(_person); Object.DestroyImmediate(_root); Object.DestroyImmediate(_probeOwner);
        }

        private float SwingAndMeasureShove(DoorLeafPassThrough passThrough)
        {
            var start = _person.transform.position;
            for (int degrees = 0; degrees <= 90; degrees += 3)
            {
                _hinge.localRotation = Quaternion.Euler(0f, degrees, 0f);
                Physics.SyncTransforms();
                passThrough?.Tick(new[] { _leaf }, _hinge.position, true, _probe);
                _controller.Move(Vector3.down * .01f);   // where Unity pushes a controller out of a collider that moved into it (a zero move does nothing)
            }
            var moved = _person.transform.position - start; moved.y = 0f;   // sideways only: with no floor in the fixture the tiny downward move drifts
            return moved.magnitude;
        }

        [Test]
        public void WithoutThePassThroughTheLeafShovesThePersonAside()
        {
            Assert.Greater(SwingAndMeasureShove(null), .05f, "the fixture must reproduce the bug, or the next test proves nothing");
        }

        [Test]
        public void ASwingingLeafPassesThroughThePersonInstead()
        {
            var passThrough = new DoorLeafPassThrough();
            Assert.AreEqual(0f, SwingAndMeasureShove(passThrough), .001f, "nobody is moved by the door they open");
            Assert.IsTrue(Physics.GetIgnoreCollision(_controller, _leaf), "while the leaf moves, the person ignores it");
            Assert.IsTrue(passThrough.Active);
        }

        [Test]
        public void CollisionComesBackOnlyOnceThePersonIsClearOfTheLeaf()
        {
            var passThrough = new DoorLeafPassThrough();
            SwingAndMeasureShove(passThrough);
            // The leaf has settled open along -z; the person steps into where it lies: still ignored, so they are not pushed out of it.
            _person.transform.position = _origin + new Vector3(0f, 0f, -.6f);
            Physics.SyncTransforms();
            passThrough.Tick(new[] { _leaf }, _hinge.position, false, _probe);
            Assert.IsTrue(passThrough.Active, "still standing in the leaf's space");
            Assert.IsTrue(Physics.GetIgnoreCollision(_controller, _leaf));
            // Then they walk clear: the door is solid again for them.
            _person.transform.position = _origin + new Vector3(1.5f, 0f, -.6f);
            Physics.SyncTransforms();
            passThrough.Tick(new[] { _leaf }, _hinge.position, false, _probe);
            Assert.IsFalse(passThrough.Active);
            Assert.IsFalse(Physics.GetIgnoreCollision(_controller, _leaf), "the settled leaf blocks them again");
        }

        [Test]
        public void ReleaseGivesCollisionBack()
        {
            var passThrough = new DoorLeafPassThrough();
            SwingAndMeasureShove(passThrough);
            passThrough.Release(new[] { _leaf });
            Assert.IsFalse(passThrough.Active);
            Assert.IsFalse(Physics.GetIgnoreCollision(_controller, _leaf));
        }
    }
}
#endif
