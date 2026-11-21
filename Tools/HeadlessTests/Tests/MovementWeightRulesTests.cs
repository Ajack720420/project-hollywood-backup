using System.Collections.Generic;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using UnityEngine;

namespace ProjectHollywood.Headless.Tests
{
    // Weight in real movement (locomotion plan phase 6): the rules, and a model of the host and the owner's prediction.
    public sealed class MovementWeightRulesTests
    {
        private const float Tick = .02f, Top = 6f, Accelerate = .15f, Brake = .12f;

        private static int TicksTo(Vector3 from, Vector3 wanted, float accelerate, float brake, out Vector3 reached)
        {
            reached = from; int ticks = 0;
            while ((reached - wanted).sqrMagnitude > 1e-6f && ticks < 1000) { reached = MovementWeightRules.Step(reached, wanted, Top, accelerate, brake, Tick); ticks++; }
            return ticks;
        }

        [Test]
        public void OffIsTheOldInstantMovement()
        {
            var wanted = new Vector3(3f, 0f, 4f);
            Assert.AreEqual(wanted, MovementWeightRules.Step(Vector3.zero, wanted, Top, 0f, 0f, Tick));
            Assert.AreEqual(Vector3.zero, MovementWeightRules.Step(wanted, Vector3.zero, Top, 0f, 0f, Tick));
            Assert.IsFalse(MovementWeightRules.On(0f, 0f));
            Assert.IsTrue(MovementWeightRules.On(.15f, 0f));
        }

        [Test]
        public void FullSpeedTakesTheAccelerationAndAStopTheBraking()
        {
            var run = new Vector3(0f, 0f, Top);
            int up = TicksTo(Vector3.zero, run, Accelerate, Brake, out _);
            Assert.AreEqual(Mathf.CeilToInt(Accelerate / Tick - 1e-4f), up, "0.15 s to full speed");
            int down = TicksTo(run, Vector3.zero, Accelerate, Brake, out _);
            Assert.AreEqual(Mathf.CeilToInt(Brake / Tick - 1e-4f), down, "0.12 s to a stop");
            int back = TicksTo(run, -run, Accelerate, Brake, out _);
            Assert.AreEqual(Mathf.CeilToInt(2f * Accelerate / Tick - 1e-4f), back, "a reversal goes through standing at the acceleration's rate");
            Assert.AreEqual(1, TicksTo(run, Vector3.zero, Accelerate, 0f, out _), "braking off: an instant stop");
            Assert.AreEqual(0f, MovementWeightRules.Step(Vector3.up * 5f, Vector3.up * 5f, Top, Accelerate, Brake, Tick).y, "flat only");
        }

        [Test]
        public void ItBrakesFromAboveTopSpeedAndKnowsHowFarItSlides()
        {
            // Faster than this character's top speed (out of a lunge): it slows at its own speed's rate, never stalls.
            var fast = new Vector3(0f, 0f, 9f);
            Assert.Less(MovementWeightRules.Step(fast, new Vector3(0f, 0f, Top), Top, Accelerate, Brake, Tick).z, 9f);
            Assert.AreEqual(Top * Top / (2f * Top / Brake), MovementWeightRules.StoppingDistance(Top, Top, Brake), 1e-5f, "0.36 m from a full run");
            Assert.AreEqual(0f, MovementWeightRules.StoppingDistance(Top, Top, 0f));
            Assert.IsTrue(MovementWeightRules.NeedsCorrection(new Vector3(1f, 0f, 0f), new Vector3(1.1f, 9f, 0f)));
            Assert.IsFalse(MovementWeightRules.NeedsCorrection(new Vector3(1f, 0f, 0f), new Vector3(1.01f, 9f, 0f)), "height is not the weight's");
        }

        [Test]
        public void TheDevOverrideReadsSecondsOrOff()
        {
            MovementWeightRules.Apply("0.2,0.1", 0f, 0f, out float a, out float b);
            Assert.AreEqual(.2f, a, 1e-6f); Assert.AreEqual(.1f, b, 1e-6f);
            MovementWeightRules.Apply("0.25", 0f, 0f, out a, out b);
            Assert.AreEqual(.25f, a, 1e-6f); Assert.AreEqual(.25f, b, 1e-6f, "one number: both");
            MovementWeightRules.Apply("off", .15f, .12f, out a, out b);
            Assert.AreEqual(0f, a); Assert.AreEqual(0f, b);
            MovementWeightRules.Apply(null, .15f, .12f, out a, out b);
            Assert.AreEqual(.15f, a, 1e-6f); Assert.AreEqual(.12f, b, 1e-6f, "no override: the config");
        }

        // ---- a model of the owner's prediction against the host, with lag: the host's snapshot carries the velocity, and a
        // correction restores it before replaying the commands still in flight.
        private struct Frame { public int sequence; public Vector3 position, planar; public Vector3 wanted; }

        private static int Corrections(bool restoreVelocity, int lagTicks, int disturbAt)
        {
            var random = new System.Random(7);
            var wanted = new List<Vector3>();
            for (int i = 0; i < 400; i++)
            {
                // A stick that changes its mind every few ticks: runs, strafes, stops, reversals.
                if (i % 9 == 0) { double angle = random.NextDouble() * 6.283; float amount = random.Next(4) == 0 ? 0f : 1f; wanted.Add(new Vector3((float)System.Math.Sin(angle), 0f, (float)System.Math.Cos(angle)) * Top * amount); }
                else wanted.Add(wanted[i - 1]);
            }
            Vector3 hostPosition = Vector3.zero, hostPlanar = Vector3.zero, ownPosition = Vector3.zero, ownPlanar = Vector3.zero;
            var hostAfter = new List<(Vector3 position, Vector3 planar)>();
            var frames = new List<Frame>();
            int corrections = 0;
            for (int tick = 0; tick < wanted.Count; tick++)
            {
                // The owner predicts this command now.
                ownPlanar = MovementWeightRules.Step(ownPlanar, wanted[tick], Top, Accelerate, Brake, Tick);
                ownPosition += ownPlanar * Tick;
                frames.Add(new Frame { sequence = tick, position = ownPosition, planar = ownPlanar, wanted = wanted[tick] });
                // The host runs the same command lagTicks later; once, something only the host knows stops the body dead.
                int hostTick = tick - lagTicks;
                if (hostTick >= 0)
                {
                    if (hostTick == disturbAt) hostPlanar = Vector3.zero;
                    hostPlanar = MovementWeightRules.Step(hostPlanar, wanted[hostTick], Top, Accelerate, Brake, Tick);
                    hostPosition += hostPlanar * Tick;
                    hostAfter.Add((hostPosition, hostPlanar));
                }
                // Every other tick a snapshot reaches the owner, lagTicks after the host sent it.
                int seen = tick - 2 * lagTicks;
                if (seen < 0 || seen % 2 != 0) continue;
                var state = hostAfter[seen];
                int anchor = frames.FindIndex(f => f.sequence == seen);
                if (anchor < 0) continue;
                bool off = (frames[anchor].position - state.position).sqrMagnitude > .0016f || MovementWeightRules.NeedsCorrection(frames[anchor].planar, state.planar);
                frames.RemoveRange(0, anchor + 1);
                if (!off) continue;
                corrections++;
                ownPosition = state.position;
                // A replay that kept the owner's own velocity starts every pending command from the wrong speed.
                ownPlanar = restoreVelocity ? state.planar : frames.Count > 0 ? frames[0].planar : ownPlanar;
                for (int i = 0; i < frames.Count; i++)
                {
                    var f = frames[i];
                    ownPlanar = MovementWeightRules.Step(ownPlanar, f.wanted, Top, Accelerate, Brake, Tick);
                    ownPosition += ownPlanar * Tick;
                    f.position = ownPosition; f.planar = ownPlanar; frames[i] = f;
                }
            }
            return corrections;
        }

        [Test]
        public void ThePredictionNeverDisagreesWithoutACause()
        {
            Assert.AreEqual(0, Corrections(true, 6, -1), "the same commands, the same weight: no corrections at 120 ms each way");
        }

        [Test]
        public void ACorrectionRestoresTheHostsVelocitySoItHappensOnce()
        {
            Assert.AreEqual(1, Corrections(true, 6, 100), "a stop only the host saw is corrected once");
            Assert.Greater(Corrections(false, 6, 100), 1, "replayed from the owner's own velocity, it keeps disagreeing");
        }
    }
}
