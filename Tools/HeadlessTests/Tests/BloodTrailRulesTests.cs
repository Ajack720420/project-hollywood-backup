using System.Collections.Generic;
using NUnit.Framework;
using ProjectHollywood.Player;
using UnityEngine;

namespace ProjectHollywood.Headless.Tests
{
    /// <summary>
    /// The AI Diddy reading a wounded guest's blood trail: drops a drip's spacing apart, drying after half a minute, picked
    /// up only close by, and followed on the way the guest went, never back where they came from.
    /// </summary>
    public sealed class BloodTrailRulesTests
    {
        static (List<Vector3> points, List<float> times) Walk(int steps, float from = 0f, float secondsPerStep = 1f)
        {
            var points = new List<Vector3>(); var times = new List<float>();
            for (int i = 0; i < steps; i++) BloodTrailRules.Record(points, times, new Vector3(i * 1.5f, 0f, 0f), from + i * secondsPerStep);
            return (points, times);
        }

        [Test]
        public void ADropEverySpacingNotEveryFrame()
        {
            var points = new List<Vector3>(); var times = new List<float>();
            for (int i = 0; i < 100; i++) BloodTrailRules.Record(points, times, new Vector3(i * .1f, 0f, 0f), i * .016f);
            Assert.That(points.Count, Is.InRange(8, 10), "10 m walked, a drop about every 1.2 m");
            Assert.AreEqual(points.Count, times.Count);
        }

        [Test]
        public void OldDropsDryUp()
        {
            var (points, times) = Walk(10, 0f, 10f);
            BloodTrailRules.Prune(points, times, 100f);
            Assert.AreEqual(3, points.Count, "only the last 35 s are still fresh");
            Assert.AreEqual(70f, times[0], 1e-4);
        }

        [Test]
        public void HeFollowsItOnTheWayTheyWent()
        {
            var (points, times) = Walk(30);   // x = 0 .. 43.5, newest at the far end
            Assert.IsTrue(BloodTrailRules.Read(points, times, new Vector3(1f, 0f, 2f), 30f, 1f, out int spotted, out int lead, out float confidence));
            Assert.AreEqual(1, spotted, "the drop nearest him");
            Assert.Greater(points[lead].x, points[spotted].x + 10f, "followed on, the way the guest went");
            Assert.LessOrEqual(points[lead].x - points[spotted].x, BloodTrailRules.ReadAhead + .01f, "no further than he can make out");
            Assert.That(confidence, Is.InRange(BloodTrailRules.StaleConfidence, BloodTrailRules.FreshConfidence));
        }

        [Test]
        public void TooFarOffOrAFloorAwayHeSeesNothing()
        {
            var (points, times) = Walk(10);
            Assert.IsFalse(BloodTrailRules.Read(points, times, new Vector3(0f, 0f, 20f), 10f, 1f, out _, out _, out _), "20 m off the trail");
            Assert.IsFalse(BloodTrailRules.Read(points, times, new Vector3(3f, 5f, 0f), 10f, 1f, out _, out _, out _), "upstairs, over it");
            Assert.IsTrue(BloodTrailRules.Read(points, times, new Vector3(0f, 0f, 9f), 10f, 1.4f, out _, out _, out _), "sharper eyes (Nightmare) reach further");
            Assert.IsFalse(BloodTrailRules.Read(points, times, new Vector3(0f, 0f, 3f), 100f, 1f, out _, out _, out _), "dry by now");
        }

        [Test]
        public void FresherTrailsAreSurer()
        {
            var (points, times) = Walk(3);
            BloodTrailRules.Read(points, times, Vector3.zero, 3f, 1f, out _, out _, out float fresh);
            BloodTrailRules.Read(points, times, Vector3.zero, 30f, 1f, out _, out _, out float old);
            Assert.Greater(fresh, old);
        }
    }
}
