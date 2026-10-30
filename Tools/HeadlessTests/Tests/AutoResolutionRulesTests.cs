using NUnit.Framework;
using ProjectHollywood.Config;

namespace ProjectHollywood.Headless.Tests
{
    /// <summary>Auto resolution on phones: steps down when frames run late, undoes steps that don't help, probes back up.</summary>
    public sealed class AutoResolutionRulesTests
    {
        private const float Target = 1000f / 60f, Slow = 25f, Floor = .6f;

        // Feeds one window per second from `from` and returns the time after the last one.
        private static float Run(ref AutoResolutionState s, float from, int windows, float ms, float floor = Floor, float cap = 1f)
        {
            float now = from;
            for (int i = 0; i < windows; i++) { now += 1f; AutoResolutionRules.Step(ref s, now, ms, Target, floor, cap); }
            return now;
        }

        [Test]
        public void APhoneThatKeepsUpStaysSharp()
        {
            var s = AutoResolutionRules.Start(0f);
            Run(ref s, 0f, 300, Target);
            Assert.AreEqual(1f, s.scale);
        }

        [Test]
        public void OneSlowSecondIsNotEnough()
        {
            var s = AutoResolutionRules.Start(0f);
            float now = Run(ref s, 0f, 1, Slow);
            now = Run(ref s, now, 1, Target);
            Run(ref s, now, 1, Slow);
            Assert.AreEqual(1f, s.scale, "slow, fine, slow: never two in a row");
        }

        [Test]
        public void TwoSlowSecondsStepDownAndAStepThatHelpsStays()
        {
            var s = AutoResolutionRules.Start(0f);
            float now = Run(ref s, 0f, 2, Slow);
            Assert.AreEqual(.9f, s.scale, 1e-5f);
            Run(ref s, now, 3, 18f);   // judged after the settle: 28% faster
            Assert.AreEqual(.9f, s.scale, 1e-5f);
        }

        [Test]
        public void AStepThatDoesNotHelpIsUndoneAndNotRetriedForAWhile()
        {
            // CPU-bound: a blurrier world renders no faster.
            var s = AutoResolutionRules.Start(0f);
            float now = Run(ref s, 0f, 2, Slow);
            now = Run(ref s, now, 2, Slow * .98f);
            Assert.AreEqual(1f, s.scale, "undone");
            float undoneAt = now, retriedAt = -1f;
            while (now < undoneAt + 2f * AutoResolutionRules.HoldSeconds)
            {
                now = Run(ref s, now, 1, Slow);
                if (s.scale < 1f) { retriedAt = now; break; }
            }
            Assert.GreaterOrEqual(retriedAt - undoneAt, AutoResolutionRules.HoldSeconds - 1f, "held for HoldSeconds");
            Assert.LessOrEqual(retriedAt - undoneAt, AutoResolutionRules.HoldSeconds + 2f, "then tried again");
        }

        // Runs fine windows until a probe starts; returns the time.
        private static float UntilProbe(ref AutoResolutionState s, float now)
        {
            for (int i = 0; i < 200 && !s.probing; i++) now = Run(ref s, now, 1, Target);
            Assert.IsTrue(s.probing, "a probe started");
            return now;
        }

        [Test]
        public void ItProbesBackUpAndBacksOffWhenAProbeFails()
        {
            var s = AutoResolutionRules.Start(0f);
            float now = Run(ref s, 0f, 2, Slow);           // 0.9
            now = Run(ref s, now, 2, 18f);                  // kept
            float before = now;
            now = UntilProbe(ref s, now);
            Assert.LessOrEqual(now - before, AutoResolutionRules.FirstProbeWait + 1f);
            Assert.AreEqual(.95f, s.scale, 1e-5f);
            now = Run(ref s, now, 1, Slow);                 // the probe misses
            Assert.AreEqual(.9f, s.scale, 1e-5f);
            Assert.AreEqual(2f * AutoResolutionRules.FirstProbeWait, s.probeWait);
            for (int i = 0; i < 6; i++) { now = UntilProbe(ref s, now); now = Run(ref s, now, 1, Slow); }
            Assert.AreEqual(AutoResolutionRules.LongestProbeWait, s.probeWait, "the wait doubles up to its limit");
            Assert.AreEqual(.9f, s.scale, 1e-5f);
        }

        [Test]
        public void AProbeThatHoldsResetsTheWait()
        {
            var s = AutoResolutionRules.Start(0f);
            float now = Run(ref s, 0f, 2, Slow);
            now = Run(ref s, now, 2, 18f);
            now = UntilProbe(ref s, now);
            now = Run(ref s, now, 1, Slow);                 // one failed probe doubles the wait
            now = UntilProbe(ref s, now);
            Run(ref s, now, (int)AutoResolutionRules.ProbeSeconds + 1, Target);
            Assert.IsFalse(s.probing);
            Assert.AreEqual(.95f, s.scale, 1e-5f, "kept");
            Assert.AreEqual(AutoResolutionRules.FirstProbeWait, s.probeWait, "and the next probe comes as soon as the first did");
        }

        [Test]
        public void ItNeverGoesBelowTheFloor()
        {
            var s = AutoResolutionRules.Start(0f);
            float now = 0f;
            for (int i = 0; i < 40; i++) now = Run(ref s, now, 2, Slow * (1f - .2f * i / 40f) - i * .3f, floor: .75f);
            Assert.GreaterOrEqual(s.scale, .75f - 1e-5f);
        }

        [TestCase(900f, .6f)]
        [TestCase(720f, .75f)]
        [TestCase(540f, 1f)]
        [TestCase(1080f, .6f)]
        [TestCase(0f, .6f)]
        public void TheFloorKeepsTheWorldAt540pOrMore(float heightBeforeAuto, float floor) =>
            Assert.AreEqual(floor, AutoResolutionRules.Floor(heightBeforeAuto), 1e-5f);

        [TestCase(-1, 1f)]
        [TestCase(0, 1f)]
        [TestCase(1, 1f)]
        [TestCase(2, .85f)]
        [TestCase(3, .7f)]
        [TestCase(6, .7f)]
        public void AHotPhoneIsCapped(int thermalStatus, float cap) => Assert.AreEqual(cap, AutoResolutionRules.ThermalCap(thermalStatus));

        [Test]
        public void TheThermalCapAppliesAtOnceButNeverBelowTheFloor()
        {
            var s = AutoResolutionRules.Start(0f);
            Assert.IsTrue(AutoResolutionRules.Step(ref s, 1f, Target, Target, Floor, .7f));
            Assert.AreEqual(.7f, s.scale, 1e-5f);
            s = AutoResolutionRules.Start(0f);
            AutoResolutionRules.Step(ref s, 1f, Target, Target, .75f, .7f);
            Assert.AreEqual(.75f, s.scale, 1e-5f);
        }

        [Test]
        public void SecondsWithAHitchAreDropped()
        {
            var window = default(FrameWindow);
            for (int i = 0; i < 59; i++) Assert.IsFalse(AutoResolutionRules.AddFrame(ref window, 1f / 60f, out _));
            Assert.IsFalse(AutoResolutionRules.AddFrame(ref window, .4f, out _), "a loading hitch");
            Assert.AreEqual(0, window.frames, "and the window starts over");
            bool done = false; float ms = 0f;
            for (int i = 0; i < 61 && !done; i++) done = AutoResolutionRules.AddFrame(ref window, 1f / 60f, out ms);
            Assert.IsTrue(done);
            Assert.AreEqual(1000f / 60f, ms, .01f);
        }

        [TestCase(60, 120.0, 1000f / 60f)]
        [TestCase(60, 90.0, 1000f / 45f)]
        [TestCase(60, 89.8, 1000f / 45f)]
        [TestCase(60, 144.0, 1000f / 48f)]
        [TestCase(90, 120.0, 1000f / 60f)]
        [TestCase(60, 59.94, 1000f / 60f)]
        [TestCase(90, 60.0, 1000f / 60f)]     // a 90 FPS limit on a 60 Hz screen is 60
        [TestCase(30, 60.0, 1000f / 30f)]
        [TestCase(0, 0.0, 1000f / 60f)]       // nothing known
        [TestCase(120, 120.0, 1000f / 60f)]   // above 60 it never chases: a 120 limit is still held at 60
        [TestCase(0, 120.0, 1000f / 60f)]     // Unlimited on a 120 Hz phone
        public void TheBudgetIsTheSlowerOfTheLimitAndTheScreen(int limit, double hz, float ms) =>
            Assert.AreEqual(ms, AutoResolutionRules.TargetMs(limit, hz), .01f);

        [Test]
        public void NormallyPacedNinetyHzPhoneDoesNotLoseResolution()
        {
            var state = AutoResolutionRules.Start(0);
            float budget = AutoResolutionRules.TargetMs(60, 90);
            for (int second = 1; second <= 120; second++)
                AutoResolutionRules.Step(ref state, second, 1000f / 45f, budget, .6f, 1f);
            Assert.AreEqual(1f, state.scale, "display pacing is not GPU overload");
        }
    }
}
