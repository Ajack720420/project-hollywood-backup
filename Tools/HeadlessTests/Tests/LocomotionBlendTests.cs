using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Motion;

namespace ProjectHollywood.Headless.Tests
{
    // The sideways/backwards blend space (LocomotionBlend): which clips mix at an angle and speed, and how fast the shared
    // step runs so the feet keep up with the body.
    public sealed class LocomotionBlendTests
    {
        [Test]
        public void AnglesFallBetweenTheirTwoNearestDirections()
        {
            LocomotionBlend.Bracket(90f, LocomotionBlend.JogAngles, out int a, out int b, out float t);
            Assert.AreEqual("run_r", LocomotionBlend.JogKeys[a]); Assert.AreEqual(0f, t, 1e-5f);
            LocomotionBlend.Bracket(157.5f, LocomotionBlend.JogAngles, out a, out b, out t);
            Assert.AreEqual("run_ba", LocomotionBlend.JogKeys[a]); Assert.AreEqual("run_b", LocomotionBlend.JogKeys[b]); Assert.AreEqual(.5f, t, 1e-5f);
            LocomotionBlend.Bracket(260f, LocomotionBlend.JogAngles, out a, out b, out t);
            Assert.AreEqual("run_bb", LocomotionBlend.JogKeys[a]); Assert.AreEqual("run_l", LocomotionBlend.JogKeys[b]); Assert.AreEqual(35f / 45f, t, 1e-5f);
            // Past the ends (the forward edge of the strafe region): the end clip alone.
            LocomotionBlend.Bracket(70f, LocomotionBlend.JogAngles, out a, out b, out t);
            Assert.AreEqual(a, b); Assert.AreEqual("run_r", LocomotionBlend.JogKeys[a]);
            LocomotionBlend.Bracket(300f, LocomotionBlend.JogAngles, out a, out b, out t);
            Assert.AreEqual("run_l", LocomotionBlend.JogKeys[a]); Assert.AreEqual(a, b);
            Assert.AreEqual(270f, LocomotionBlend.Around(-90f), 1e-4f);
            Assert.AreEqual(90f, LocomotionBlend.Around(450f), 1e-4f);
        }

        [Test]
        public void SpeedMixesWalkIntoJog()
        {
            Assert.AreEqual(0f, LocomotionBlend.JogShare(.5f, .64f, 2.7f), "slower than the walk: all walk");
            Assert.AreEqual(1f, LocomotionBlend.JogShare(6f, .64f, 2.7f), "faster than the jog: all jog, played faster");
            Assert.AreEqual(1f, LocomotionBlend.JogShare(1f, 0f, 2.7f), "no walk clip: jog only");
            // A side walk at 0.64 m/s and a jog at 2.7: the walk alone up to 0.8 m/s, the jog alone from 1.62, a mix only between.
            float low = .64f * LocomotionBlend.WalkAloneUpTo, high = 2.7f * LocomotionBlend.JogAloneFrom;
            Assert.AreEqual(0f, LocomotionBlend.JogShare(low, .64f, 2.7f), 1e-5f, "the walk alone while it needs no more than its top rate");
            Assert.AreEqual(1f, LocomotionBlend.JogShare(high, .64f, 2.7f), 1e-5f, "the jog alone once it can slow down that far");
            Assert.AreEqual(.5f, LocomotionBlend.JogShare((low + high) * .5f, .64f, 2.7f), 1e-3f);
            float last = 0f;
            for (float v = .5f; v < 3f; v += .05f)
            {
                float share = LocomotionBlend.JogShare(v, .64f, 2.7f);
                Assert.GreaterOrEqual(share, last - 1e-6f, "never less jog at a higher speed");
                last = share;
            }
            // Sets too close for a band (walk 1.5, jog 2.0: the walk's top rate passes the jog's bottom): the whole range between.
            Assert.AreEqual(.5f, LocomotionBlend.JogShare(1.75f, 1.5f, 2f), 1e-3f);
            // Inside the alone zones the single clip's rate stays inside the clamp, so the feet keep up.
            Assert.LessOrEqual(LocomotionBlend.WalkAloneUpTo, LocomotionBlend.FastestRate);
            Assert.GreaterOrEqual(LocomotionBlend.JogAloneFrom, LocomotionBlend.SlowestRate);
        }

        [Test]
        public void TheSharedStepCoversTheGroundAtTheBodysSpeed()
        {
            // Half walk (0.64 m/s, 1.03 s a cycle) and half jog (2.7 m/s, 0.5 s): 0.83 m a cycle.
            float[] w = { .5f, .5f }, speeds = { .64f, 2.7f }, cycles = { 1.03f, .5f };
            float perSecond = LocomotionBlend.CycleRate(1.5f, w, speeds, cycles, 2, out float rate);
            float metres = .5f * .64f * 1.03f + .5f * 2.7f * .5f;
            Assert.AreEqual(1.5f / metres, perSecond, 1e-3f, "cycles a second times metres a cycle is the speed");
            Assert.That(rate, Is.InRange(LocomotionBlend.SlowestRate, LocomotionBlend.FastestRate));
            // Far too fast for the clips: the rate stops at its limit (the feet then slide, as they always did).
            LocomotionBlend.CycleRate(20f, w, speeds, cycles, 2, out rate);
            Assert.AreEqual(LocomotionBlend.FastestRate, rate, 1e-5f);
        }

        [Test]
        public void TidyDropsSlivesMergesTwinsAndPutsTheHeaviestFirst()
        {
            string[] keys = { "run_r", "run_r", "walk_r", "walk_b" };
            float[] w = { .3f, .3f, .39f, .01f };
            int n = LocomotionBlend.Tidy(keys, w, 4);
            Assert.AreEqual(2, n);
            Assert.AreEqual("run_r", keys[0]); Assert.AreEqual("walk_r", keys[1]);
            Assert.AreEqual(1f, w.Take(n).Sum(), 1e-5f);
            Assert.Greater(w[0], w[1]);
            string[] none = { null, "a", null, null }; float[] nw = { .5f, .5f, 0f, 0f };
            Assert.AreEqual(1, LocomotionBlend.Tidy(none, nw, 4)); Assert.AreEqual(1f, nw[0], 1e-5f);
        }
    }
}
