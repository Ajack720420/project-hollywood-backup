using NUnit.Framework;
using ProjectHollywood.Gameplay;

namespace ProjectHollywood.Headless.Tests
{
    /// <summary>
    /// Knock-over barricades (BarricadeRules): a believable piece for every corridor, lying wall to wall, a topple that speeds up and lands flat, and
    /// the bots' rule for when pulling one on Diddy is worth it. The Unity twin (Editor/ReceiptsAndBarricadesTests) plays one.
    /// </summary>
    public sealed class BarricadeRulesHeadlessTests
    {
        [Test]
        public void EveryCorridorGetsAPieceThatSuitsIt()
        {
            for (float passage = BarricadeRules.MinPassage; passage <= BarricadeRules.MaxPassage; passage += .05f)
                for (int pick = 0; pick < BarricadeRules.Kinds.Length; pick++)
                {
                    Assert.IsTrue(BarricadeRules.Choose(passage, pick, out int kind, out float height), $"something believable fits {passage:0.00} m");
                    var k = BarricadeRules.Of(kind);
                    Assert.That(height, Is.InRange(k.minHeight, k.maxHeight), k.name);
                    Assert.AreEqual(passage, height + k.depth, .06f, $"{k.name} lies wall to wall across {passage:0.00} m");
                }
            Assert.IsFalse(BarricadeRules.Choose(BarricadeRules.MinPassage - .2f, 0, out _, out _), "a squeeze gets nothing");
            Assert.IsFalse(BarricadeRules.Choose(BarricadeRules.MaxPassage + .5f, 0, out _, out _), "a street gets nothing");
        }

        [Test]
        public void DoorBlockersSuitTheirAreaAndNeverGoInCorridors()
        {
            foreach (var area in new[] { MapLandmarks.Houses, MapLandmarks.WalDebt, MapLandmarks.Combover, MapLandmarks.Mansion, MapLandmarks.Club, MapLandmarks.Outside })
                foreach (int kind in BarricadeRules.DoorKindsFor(area))
                {
                    Assert.IsTrue(BarricadeRules.IsDoor(kind), area);
                    Assert.IsTrue(BarricadeRules.CoversDoor(kind, .9f), BarricadeRules.Name(kind));
                }
            for (float passage = BarricadeRules.MinPassage; passage <= BarricadeRules.MaxPassage; passage += .05f)
                for (int pick = 0; pick < BarricadeRules.Kinds.Length; pick++)
                    if (BarricadeRules.Choose(passage, pick, out int kind, out _)) Assert.IsFalse(BarricadeRules.IsDoor(kind));
            float last = 0f;
            for (float t = 0f; t <= BarricadeRules.SlideSeconds; t += .05f) { float s = BarricadeRules.SlideCurve(t); Assert.GreaterOrEqual(s, last); last = s; }
            Assert.AreEqual("WAL-DEBT", MapLandmarks.Area(new UnityEngine.Vector3(74.8f, 0f, -25f)));
        }

        [Test]
        public void TheToppleSpeedsUpAndLandsFlat()
        {
            float last = 0f, lastStep = 0f;
            for (float t = .02f; t <= BarricadeRules.FallSeconds; t += .02f)
            {
                float angle = BarricadeRules.FallAngle(t);
                Assert.GreaterOrEqual(angle - last, lastStep - .001f, "accelerating");
                lastStep = angle - last; last = angle;
            }
            Assert.AreEqual(90f, BarricadeRules.FallAngle(5f), .001f);
        }

        [Test]
        public void BotsPullItOnlyWhenItGoesBetweenThemAndDiddy()
        {
            Assert.IsTrue(BarricadeRules.WorthDropping(-2f, 0f, 1f, .7f));
            Assert.IsTrue(BarricadeRules.WorthDropping(1.5f, -2f, 3f, .7f));
            Assert.IsFalse(BarricadeRules.WorthDropping(1.5f, 2.5f, 1.2f, .7f));
            Assert.IsFalse(BarricadeRules.WorthDropping(1.5f, -2f, BarricadeRules.BotDropRange + .1f, .7f));
        }
    }
}
