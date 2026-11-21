using NUnit.Framework;
using ProjectHollywood.Audio;
using UnityEngine;

namespace ProjectHollywood.Headless.Tests
{
    // Footsteps in time with the feet (locomotion plan phase 7): a foot seen to land takes the step early when the distance
    // owes it soon, and the number of steps over a distance stays what the distance alone gave.
    public sealed class FootfallSyncTests
    {
        private const float Stride = 1.2f, Speed = 5f, Tick = 1f / 60f;

        // Walks the cadence along x at Speed for the given seconds; a foot lands every `landEvery` seconds (0 = never).
        private static int Walk(StealthStepCadence cadence, float seconds, float landEvery, out int early)
        {
            int steps = 0; early = 0;
            double now = 1.0; cadence.Reset(Vector3.zero, now);
            float x = 0f, nextLand = landEvery > 0f ? landEvery * .9f : float.MaxValue;
            for (float t = 0f; t < seconds; t += Tick)
            {
                now += Tick; x += Speed * Tick;
                if (cadence.Sample(new Vector3(x, 0f, 0f), now, true, true, Stride)) { steps++; continue; }
                if (t >= nextLand)
                {
                    nextLand += landEvery;
                    if (cadence.TakeEarly(now, Stride, Speed * StealthAudioRules.FootfallSyncLead)) { steps++; early++; }
                }
            }
            return steps;
        }

        [Test]
        public void AFootLandingJustBeforeTheStepIsDueTakesIt()
        {
            var cadence = new StealthStepCadence();
            double now = 1.0; cadence.Reset(Vector3.zero, now);
            // 1.0 m travelled of a 1.2 m stride: 0.2 m short, and 0.12 s at 5 m/s covers 0.6 m, so the step is due soon.
            for (int i = 1; i <= 12; i++) Assert.IsFalse(cadence.Sample(new Vector3(i / 12f, 0f, 0f), now += Tick, true, true, Stride));
            Assert.IsTrue(cadence.TakeEarly(now, Stride, Speed * StealthAudioRules.FootfallSyncLead));
            // Taken: the next step needs a whole stride again (and not within the minimum interval).
            Assert.IsFalse(cadence.TakeEarly(now + .05, Stride, 3f));
        }

        [Test]
        public void AFootLandingLongBeforeTheStepIsDueDoesNothing()
        {
            var cadence = new StealthStepCadence();
            double now = 1.0; cadence.Reset(Vector3.zero, now);
            Assert.IsFalse(cadence.Sample(new Vector3(.1f, 0f, 0f), now += Tick, true, true, Stride));
            Assert.IsFalse(cadence.TakeEarly(now + .3, Stride, Speed * StealthAudioRules.FootfallSyncLead), "0.1 m of a 1.2 m stride: not due");
            var fresh = new StealthStepCadence();
            Assert.IsFalse(fresh.TakeEarly(1.0, Stride, 10f), "nothing measured yet");
        }

        [Test]
        public void StepsOverADistanceStayTheSameWithFeetLanding()
        {
            int byDistance = Walk(new StealthStepCadence(), 10f, 0f, out _);
            // Feet landing every stride's time, and twice as often (each foot): never more steps than the distance gives.
            int synced = Walk(new StealthStepCadence(), 10f, Stride / Speed, out int early);
            int busy = Walk(new StealthStepCadence(), 10f, Stride / Speed / 2f, out int earlyBusy);
            Assert.Greater(early, 0, "some steps came with the feet");
            Assert.That(synced, Is.InRange(byDistance - 1, byDistance + 1), $"{synced} steps against {byDistance}");
            Assert.That(busy, Is.InRange(byDistance - 1, byDistance + 1), $"{busy} steps against {byDistance} with a foot down twice a stride");
        }
    }
}
