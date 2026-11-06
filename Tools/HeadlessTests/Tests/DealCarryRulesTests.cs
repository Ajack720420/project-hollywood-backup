using NUnit.Framework;
using ProjectHollywood.Gameplay;

namespace ProjectHollywood.Headless.Tests
{
    /// <summary>
    /// The 360 Deal's carry: nobody wriggles free of Diddy's arms. A carried guest has no clock that runs out, and fighting him
    /// is only for show; the only way out is a teammate stunning him (checked in Unity by TheDealDownsCarriesSignsAndFrees).
    /// </summary>
    public sealed class DealCarryRulesTests
    {
        private const float ThreeRounds = 3 * 8 * 60f;

        [Test]
        public void ACarriedGuestHasNoClockThatRunsOutInAMatch()
        {
            Assert.Greater(DealRules.CarriedMeterSeconds, ThreeRounds, "longer than every round put together");
            // The old rule: free after 16 s, or about 10 s of fighting. Neither number is a rule any more.
            Assert.Greater(DealRules.CarriedMeterSeconds, 16f * 100f);
        }

        [Test]
        public void FightingHimOnlyEverShowsAsAShrinkingMeter()
        {
            Assert.Greater(DealRules.StruggleStep(1f), 0f, "the struggle is seen on every screen");
            Assert.AreEqual(DealRules.StruggleBoost, DealRules.StruggleStep(1f), 1e-6f);
            Assert.AreEqual(DealRules.StruggleStep(.5f) * 2f, DealRules.StruggleStep(1f), 1e-6f, "in proportion to how long they fight");
            Assert.Less(DealRules.StruggleStep(ThreeRounds), DealRules.CarriedMeterSeconds,
                "fighting him through every round still never empties the meter");
        }

        [Test]
        public void CarryingStillSlowsHimDown()
        {
            Assert.Less(DealRules.CarrySpeedFactor, 1f);
            Assert.Greater(DealRules.CarrySpeedFactor, .5f, "slower, not crawling");
        }
    }
}
