using NUnit.Framework;
using ProjectHollywood.Gameplay;
using UnityEngine;

namespace ProjectHollywood.Headless.Tests
{
    // Diddy's baby-oil slip traps: who slips, where they go down, spacing and the cap.
    public class OilTrapRulesTests
    {
        [Test]
        public void ARunningGuestSlipsButACrouchedOrStillOneDoesNot()
        {
            Assert.IsTrue(OilTrapRules.Triggers(.5f, 0f, 6f, false), "running through the middle");
            Assert.IsTrue(OilTrapRules.Triggers(OilTrapRules.Radius - .01f, .1f, 2f, false), "walking over the edge");
            Assert.IsFalse(OilTrapRules.Triggers(.5f, 0f, 3f, true), "tiptoeing through crouched is safe");
            Assert.IsFalse(OilTrapRules.Triggers(.5f, 0f, .4f, false), "standing in it is safe");
            Assert.IsFalse(OilTrapRules.Triggers(OilTrapRules.Radius + .1f, 0f, 6f, false), "outside the puddle");
            Assert.IsFalse(OilTrapRules.Triggers(.3f, 2.8f, 6f, false), "a floor above or below");
        }

        [Test]
        public void TrapsGoDownWithinReachAndApart()
        {
            var at = OilTrapRules.ClampReach(Vector3.zero, new Vector3(0, .3f, 20f));
            Assert.AreEqual(OilTrapRules.PlaceReach, new Vector2(at.x, at.z).magnitude, .001f, "clamped to reach");
            Assert.AreEqual(.3f, at.y, .001f, "keeps the aimed floor height");
            Assert.AreEqual(new Vector3(1, 0, 2), OilTrapRules.ClampReach(Vector3.zero, new Vector3(1, 0, 2)), "a near aim is kept");
            var others = new[] { new Vector3(0, 0, 0), new Vector3(10, 0, 0) };
            Assert.IsTrue(OilTrapRules.TooClose(new Vector3(2, 0, 0), others));
            Assert.IsFalse(OilTrapRules.TooClose(new Vector3(5, 0, 0), others));
            Assert.IsFalse(OilTrapRules.TooClose(new Vector3(1, 3, 0), others), "another floor doesn't count");
        }

        [Test]
        public void TheOldestTrapDriesFirstAndTheBudgetIsSmall()
        {
            Assert.AreEqual(1, OilTrapRules.Oldest(new double[] { 30, 12, 40 }));
            Assert.AreEqual(-1, OilTrapRules.Oldest(new double[0]));
            Assert.LessOrEqual(OilTrapRules.StartCharges, OilTrapRules.MaxActive, "a full network takes recharges");
            Assert.Greater(OilTrapRules.UsesPerTrap, 0);
            Assert.Greater(OilTrapRules.HoldToPour, .2f, "a quick tap still throws the bottle");
        }
    }
}
