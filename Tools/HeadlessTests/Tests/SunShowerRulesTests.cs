using NUnit.Framework;
using ProjectHollywood.Gameplay;

namespace ProjectHollywood.Headless.Tests
{
    /// <summary>The sun shower: it keeps raining, it stays sunny, lightning comes on a shared schedule, phones draw less.</summary>
    public sealed class SunShowerRulesTests
    {
        [Test]
        public void ItAlwaysRainsAndTheSunAlwaysStaysOut()
        {
            float lowest = 1f, highest = 0f;
            for (double t = 0; t < 3600; t += 1.7)
            {
                float shower = SunShowerRules.Shower(t);
                lowest = System.Math.Min(lowest, shower); highest = System.Math.Max(highest, shower);
                Assert.GreaterOrEqual(SunShowerRules.SunLevel(shower), .75f, "still a sunny day at t={0}", t);
            }
            Assert.GreaterOrEqual(lowest, .25f, "it never stops");
            Assert.Greater(highest, .9f, "it comes on hard");
            Assert.Less(lowest, .4f, "it eases off");
        }

        [Test]
        public void TheRainbowComesOutAsTheRainEases()
        {
            Assert.AreEqual(0f, SunShowerRules.BowLevel(1f), 1e-5f);
            Assert.AreEqual(1f, SunShowerRules.BowLevel(.4f), 1e-5f);
            Assert.Greater(SunShowerRules.BowLevel(.5f), SunShowerRules.BowLevel(.7f));
        }

        [Test]
        public void StrikesComeInOrderWithGapsThatVary()
        {
            double shortest = double.MaxValue, longest = 0;
            for (int i = -5; i < 400; i++)
            {
                double gap = SunShowerRules.StrikeTime(i + 1) - SunShowerRules.StrikeTime(i);
                Assert.Greater(gap, 0.0, "strike {0}", i);
                shortest = System.Math.Min(shortest, gap); longest = System.Math.Max(longest, gap);
            }
            Assert.GreaterOrEqual(shortest, 4.0, "time for the thunder to roll between strikes");
            Assert.LessOrEqual(longest, 44.0, "never long without one");
            Assert.Greater(longest, shortest * 2.0, "not like clockwork");
        }

        [TestCase(0.0)]
        [TestCase(100.5)]
        [TestCase(12345.678)]
        public void TheNextStrikeIsTheFirstOneStillToCome(double now)
        {
            int next = SunShowerRules.NextStrike(now);
            Assert.Greater(SunShowerRules.StrikeTime(next), now);
            Assert.LessOrEqual(SunShowerRules.StrikeTime(next - 1), now);
        }

        [Test]
        public void TheNearerTheStrikeTheSoonerTheThunderAndTheBrighterTheFlash()
        {
            Assert.Less(SunShowerRules.ThunderDelay(SunShowerRules.Near), SunShowerRules.ThunderDelay(SunShowerRules.Middle));
            Assert.Less(SunShowerRules.ThunderDelay(SunShowerRules.Middle), SunShowerRules.ThunderDelay(SunShowerRules.Far));
            Assert.Greater(SunShowerRules.FlashStrength(SunShowerRules.Near), SunShowerRules.FlashStrength(SunShowerRules.Far));
            Assert.Greater(SunShowerRules.BoltDistance(SunShowerRules.Near), 80f * 1.5f, "out past the fence");
        }

        [Test]
        public void AFlashIsTwoQuickStrokesAndGone()
        {
            Assert.AreEqual(0f, SunShowerRules.Flash(-.1f));
            Assert.AreEqual(1f, SunShowerRules.Flash(.05f), 1e-4f);
            Assert.Less(SunShowerRules.Flash(.12f), SunShowerRules.Flash(.17f), "a dip, then the second stroke");
            Assert.AreEqual(0f, SunShowerRules.Flash(SunShowerRules.FlashSeconds));
            for (float t = 0f; t < 1f; t += .01f) { float f = SunShowerRules.Flash(t); Assert.GreaterOrEqual(f, 0f); Assert.LessOrEqual(f, 1.0001f); }
        }

        [Test]
        public void PhonesDrawLessButTheRainIsAsThickRoundThePlayer()
        {
            Assert.Less(SunShowerRules.Drops(false), SunShowerRules.Drops(true) / 2);
            float pc = SunShowerRules.Drops(true) / (SunShowerRules.FallWidth(true) * SunShowerRules.FallWidth(true));
            float phone = SunShowerRules.Drops(false) / (SunShowerRules.FallWidth(false) * SunShowerRules.FallWidth(false));
            Assert.AreEqual(1f, phone / pc, .15f);
            Assert.Less(SunShowerRules.SplashesPerSecond(false), SunShowerRules.SplashesPerSecond(true));
            Assert.AreEqual(1, SunShowerRules.FarRings(false));
            Assert.IsFalse(SunShowerRules.SplashFlicks(false));
        }
    }
}
