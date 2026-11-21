using NUnit.Framework;
using ProjectHollywood.Gameplay;

namespace ProjectHollywood.Headless.Tests
{
    // Starts and stops played by distance (locomotion plan phase 4).
    public sealed class DistanceMatchRulesTests
    {
        // A start: standing, then speeding up to 3 m/s over a second, at 10 frames a second.
        private static readonly float[] Start = { 0f, .015f, .06f, .135f, .24f, .375f, .54f, .735f, .96f, 1.215f, 1.5f };

        [Test]
        public void TheClipIsPlayedWhereItHasGoneAsFarAsTheCharacter()
        {
            Assert.AreEqual(0f, DistanceMatchRules.TimeAt(Start, 10f, 0f), 1e-5f);
            Assert.AreEqual(.4f, DistanceMatchRules.TimeAt(Start, 10f, .24f), 1e-4f);
            Assert.AreEqual(.45f, DistanceMatchRules.TimeAt(Start, 10f, (.24f + .375f) / 2f), 1e-4f, "between frames");
            Assert.AreEqual(1f, DistanceMatchRules.TimeAt(Start, 10f, 9f), 1e-5f, "past the end: the end");
            float last = 0f;
            for (float d = 0f; d < 1.6f; d += .01f)
            {
                float t = DistanceMatchRules.TimeAt(Start, 10f, d);
                Assert.GreaterOrEqual(t, last - 1e-6f, "never backwards as the character goes on"); last = t;
            }
        }

        [Test]
        public void AStartHandsOverOnceItKeepsPace()
        {
            Assert.IsFalse(DistanceMatchRules.StartDone(Start, 10f, .1f, 3f), "still setting off");
            Assert.IsTrue(DistanceMatchRules.StartDone(Start, 10f, .85f, 3f), "at 2.55 m/s of 3: the loop fits");
            Assert.IsTrue(DistanceMatchRules.StartDone(Start, 10f, .95f, 6f), "travel used up, even if the character is faster");
            Assert.AreEqual(1.65f, DistanceMatchRules.SpeedAt(Start, 10f, .55f), 1e-4f, "0.165 m between frames 5 and 6");
            Assert.AreEqual(2.85f, DistanceMatchRules.TopSpeed(Start, 10f), 1e-4f);
            Assert.IsTrue(DistanceMatchRules.StartFits(Start, 10f, 4f), "a 2.85 m/s start suits setting off at 4 m/s");
            Assert.IsFalse(DistanceMatchRules.StartFits(Start, 10f, 6f), "not a sprint: it would play at double speed");
            Assert.IsFalse(DistanceMatchRules.Outrun(Start, 10f, 3.5f), "a little faster than the clip: it plays on");
            Assert.IsTrue(DistanceMatchRules.Outrun(Start, 10f, 4.2f), "a run building up past it: the gait takes over");
            Assert.IsFalse(DistanceMatchRules.Outrun(null, 10f, 9f));
        }

        [Test]
        public void AStopSettlesFromNearItsEnd()
        {
            float[] stop = { 0f, .3f, .55f, .72f, .82f, .87f, .89f, .9f };
            Assert.AreEqual(.4f, DistanceMatchRules.SettleFrom(stop, 10f, .08f), 1e-4f, "8 cm still to go");
            Assert.AreEqual(0f, DistanceMatchRules.SettleFrom(null, 10f, .1f));
        }
    }
}
