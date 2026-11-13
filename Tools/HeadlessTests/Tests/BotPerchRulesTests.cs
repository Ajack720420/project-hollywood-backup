using NUnit.Framework;
using ProjectHollywood.Gameplay;
using UnityEngine;

namespace ProjectHollywood.Headless.Tests
{
    // AI Diddy and a guest he can see but no path leads to (BotKitRules, "a guest up on something"): when the axe reaches
    // from the ground beside them, where the oil gun can be used from, how long he keeps at it and how long he stays away.
    public class BotPerchRulesTests
    {
        [Test]
        public void HeSwingsAtAGuestStoodOnATableWheneverTheBladeWouldReach()
        {
            Assert.Less(BotKitRules.SwingHeightGap, MeleeAssistRules.MaxHeightGap, "never a swing the blade can't land");
            Assert.Greater(BotKitRules.SwingHeightGap, 1f, "a 1 m table, a car bonnet");
            var ground = Vector3.zero;
            Assert.IsTrue(BotKitRules.AxeReachesPerch(ground, new Vector3(1.4f, 1f, 0f)), "the middle of a car bonnet from beside the car");
            Assert.IsFalse(BotKitRules.AxeReachesPerch(ground, new Vector3(1.4f, 2f, 0f)), "a van's roof is over the blade");
            Assert.IsFalse(BotKitRules.AxeReachesPerch(ground, new Vector3(3f, 1f, 0f)), "the middle of a stage is too far in");
            Assert.IsTrue(BotKitRules.AxeReachesPerch(ground, new Vector3(1f, -1f, 0f)), "below him counts the same");
            // He may stop .6 m short of that ground: from there the swing's own target is still under the blade
            // (GameConfig.hunterMeleeRange is 2.4 m).
            const float meleeRange = 2.4f, shortOfIt = .6f;
            Assert.IsTrue(MeleeAssistRules.InSweep(ground, Vector3.right,
                new Vector3(BotKitRules.PerchAxeReach + shortOfIt, BotKitRules.SwingHeightGap, 0f), meleeRange, true));
        }

        [Test]
        public void TheHigherThePerchTheFurtherBackHeStandsToHoseIt()
        {
            Assert.IsTrue(BotKitRules.StandOffRadius(-.35f, out float level));
            Assert.AreEqual(BotKitRules.StandOffNear, level, 1e-4f, "level with him: the usual distance");
            Assert.IsTrue(BotKitRules.StandOffRadius(4f, out float high));
            Assert.Greater(high, level, "a roof: further back");
            Assert.Less(Mathf.Atan2(4f, high) * Mathf.Rad2Deg, -CombatAimRules.MinPitch, "from there the muzzle tilts no further than it can");
            Assert.Less(Mathf.Sqrt(high * high + 16f), OilArsenalRules.Range, "and they are still in range");
            Assert.IsFalse(BotKitRules.StandOffRadius(6f, out _), "too high for the gun from anywhere in range");
        }

        [Test]
        public void HeGivesUpOnAPerchSoonerWithLessToTryAndDoesNotComeStraightBack()
        {
            Assert.Greater(BotKitRules.PerchPatience(true, false), BotKitRules.PerchPatience(false, true), "the gun is worth waiting on");
            Assert.Greater(BotKitRules.PerchPatience(false, true), BotKitRules.PerchPatience(false, false), "a few swings' worth with the axe in reach");
            Assert.AreEqual(BotKitRules.PerchPatience(true, true), BotKitRules.PerchPatience(true, false));
            var left = new Vector3(4f, 3f, 4f);
            Assert.IsTrue(BotKitRules.StillOutOfReach(left, left + new Vector3(.5f, 0f, .5f), 5f), "still up there");
            Assert.IsFalse(BotKitRules.StillOutOfReach(left, left + new Vector3(3f, 0f, 0f), 5f), "they have moved along");
            Assert.IsFalse(BotKitRules.StillOutOfReach(left, left + Vector3.down * 3f, 5f), "they have come down");
            Assert.IsFalse(BotKitRules.StillOutOfReach(left, left, BotKitRules.OutOfReachSeconds + 1f), "long enough ago to look again");
        }
    }
}
