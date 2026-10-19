#if UNITY_EDITOR
using System.Collections.Generic;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using UnityEngine;

namespace ProjectHollywood.Editor.Tests
{
    public sealed class YNArsenalRaycastTests
    {
        private readonly List<GameObject> _objects = new List<GameObject>();
        private readonly Vector3 _base = new Vector3(8192, 4096, 8192);
        private readonly RaycastHit[] _hits = new RaycastHit[32];
        private readonly Collider[] _overlaps = new Collider[32];
        private Transform _self;
        [SetUp] public void Setup()
        {
            var self = Make("Ray shooter", _base); _self = self.transform;
            var body = self.AddComponent<CapsuleCollider>(); body.height = 1.8f; body.radius = .28f; body.center = Vector3.up * .9f;
        }
        [TearDown] public void Teardown()
        { foreach (var go in _objects) if (go) Object.DestroyImmediate(go); _objects.Clear(); Physics.SyncTransforms(); }
        private GameObject Make(string name, Vector3 position)
        { var go = new GameObject(name); go.transform.position = position; _objects.Add(go); return go; }
        private Collider Target(Vector3 center)
        { var collider = Make("Ray target", center).AddComponent<SphereCollider>(); collider.radius = .3f; return collider; }
        private Collider Box(string name, Vector3 center, Vector3 size, bool trigger = false)
        { var collider = Make(name, center).AddComponent<BoxCollider>(); collider.size = size; collider.isTrigger = trigger; return collider; }
        private Vector3 Origin(bool crouch)
        {
            var body = _self.GetComponent<CapsuleCollider>(); body.height = crouch ? 1.15f : 1.8f; body.center = Vector3.up * (crouch ? .58f : .9f);
            float height = YNArsenalRules.MuzzleHeight(crouch);
            Assert.Less(height + YNArsenalRules.RayRadius, body.center.y + body.height * .5f, "Muzzle sphere stays below the capsule top.");
            return _base + Vector3.up * height;
        }
        private Collider Trace(Vector3 origin, Vector3 direction, out Vector3 end, Collider[] overlaps = null)
        {
            Physics.SyncTransforms();
            return ArsenalRaycast.Cast(_self, origin, direction, YNArsenalRules.RayRange, YNArsenalRules.RayRadius, _hits, overlaps ?? _overlaps, out end);
        }

        [TestCase(false)] [TestCase(true)]
        public void ClearStandingAndCrouchedShotsReachTheirTarget(bool crouch)
        {
            var origin = Origin(crouch); var target = Target(origin + Vector3.forward * 4);
            if (crouch) Box("Low ceiling above clear crouch", _base + new Vector3(0, 1.28f, .5f), new Vector3(2, .2f, 2));
            Assert.AreSame(target, Trace(origin, Vector3.forward, out var end));
            Assert.Greater((end - origin).magnitude, 3);
        }

        [Test]
        public void UpwardCrouchedShotHitsLowCeilingBeforeTarget()
        {
            var origin = Origin(true); Vector3 direction = Quaternion.Euler(-25, 0, 0) * Vector3.forward;
            var roof = Box("Low ceiling", _base + new Vector3(0, 1.28f, .5f), new Vector3(2, .2f, 2));
            var target = Target(origin + direction * 4);
            Assert.AreSame(roof, Trace(origin, direction, out var end));
            Assert.Less((end - origin).magnitude, 1.5f);
            Assert.AreNotSame(target, roof);
        }

        [Test]
        public void EmbeddedMuzzleCannotCastPastTheContainingObstacle()
        {
            var origin = Origin(false); Target(origin + Vector3.forward * 4);
            Box("Muzzle embedded in cover", origin, new Vector3(.5f, .4f, .6f));
            Assert.IsNull(Trace(origin, Vector3.forward, out var end)); Assert.AreEqual(origin, end);
        }

        [Test]
        public void InitialOverlapIgnoresOwnBodyAndTriggersOnly()
        {
            var origin = Origin(true); var target = Target(origin + Vector3.forward * 4);
            Box("Pickup trigger", origin, Vector3.one, true);
            Assert.AreSame(target, Trace(origin, Vector3.forward, out _));
            Box("Other actor solid collider", origin, Vector3.one * .2f);
            Assert.IsNull(Trace(origin, Vector3.forward, out var end)); Assert.AreEqual(origin, end);
        }

        [Test]
        public void SaturatedInitialOverlapFailsClosedEvenIfReturnedSolidsBelongToShooter()
        {
            var origin = Origin(false); Target(origin + Vector3.forward * 4);
            for (int i = 0; i < 3; i++)
            {
                var ownPart = Box("Own overlapping part", origin, Vector3.one * .2f);
                ownPart.transform.SetParent(_self, true);
            }
            Assert.IsNull(Trace(origin, Vector3.forward, out var end, new Collider[2])); Assert.AreEqual(origin, end);
        }
    }
}
#endif
