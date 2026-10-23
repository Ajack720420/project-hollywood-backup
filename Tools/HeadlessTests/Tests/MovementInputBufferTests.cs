using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Networking;
using UnityEngine;

namespace ProjectHollywood.Headless.Tests
{
    /// <summary>
    /// The host's movement input buffer: one input per physics tick, a late one holds the player still, a backlog is
    /// caught up within a real-time budget, and sending inputs early never buys speed.
    /// </summary>
    public sealed class MovementInputBufferTests
    {
        private const double Tick = .02;

        private static MovementCommand Input(uint sequence) => new MovementCommand { sequence = sequence, move = Vector2.up };

        // One host physics tick as NetworkPlayerCharacter runs it: the tick's input, then one catch-up input if allowed.
        private static MovementTick RunTick(MovementInputBuffer buffer, double now, List<uint> simulated)
        {
            var kind = buffer.BeginTick(now, Tick, out var input);
            if (kind != MovementTick.Simulate) return kind;
            simulated.Add(input.sequence);
            if (buffer.TryCatchUp(out var extra)) simulated.Add(extra.sequence);
            return kind;
        }

        private static void AssertInOrderWithoutGaps(List<uint> simulated, uint first, uint last)
        {
            Assert.AreEqual(Enumerable.Range((int)first, (int)(last - first + 1)).Select(i => (uint)i).ToList(), simulated);
        }

        [Test]
        public void SteadyInputsAreSimulatedOneATime()
        {
            var buffer = new MovementInputBuffer(); var simulated = new List<uint>();
            for (uint i = 1; i <= 500; i++)
            {
                buffer.Add(Input(i), i * Tick - .005);
                Assert.AreEqual(MovementTick.Simulate, RunTick(buffer, i * Tick, simulated));
            }
            AssertInOrderWithoutGaps(simulated, 1, 500);
            Assert.AreEqual(0, buffer.CaughtUp);
            Assert.AreEqual(0, buffer.Count);
        }

        [Test]
        public void ALatePacketHoldsThePlayerAndIsThenCaughtUp()
        {
            var buffer = new MovementInputBuffer(); var simulated = new List<uint>();
            uint tick = 1;
            for (; tick <= 50; tick++) { buffer.Add(Input(tick), tick * Tick - .005); RunTick(buffer, tick * Tick, simulated); }
            // Inputs 51-60 are held up on the way; the host keeps ticking.
            for (; tick <= 60; tick++)
                Assert.AreEqual(MovementTick.Hold, RunTick(buffer, tick * Tick, simulated), "the player waits where they are");
            for (uint late = 51; late <= 61; late++) buffer.Add(Input(late), 61 * Tick - .005);
            int caughtUpBy = -1;
            for (tick = 61; tick <= 90; tick++)
            {
                if (tick > 61) buffer.Add(Input(tick), tick * Tick - .005);
                RunTick(buffer, tick * Tick, simulated);
                if (caughtUpBy < 0 && buffer.Count <= MovementInputBuffer.Cushion) caughtUpBy = (int)tick;
            }
            AssertInOrderWithoutGaps(simulated, 1, (uint)(90 - buffer.Count));
            Assert.AreEqual(0, buffer.Dropped);
            Assert.That(caughtUpBy, Is.InRange(61, 72), "ten late inputs are worked off within about ten ticks");
            Assert.LessOrEqual(buffer.Count, MovementInputBuffer.Cushion, "and the lag does not stay");
        }

        [Test]
        public void AStallingHostCatchesUpWithoutDroppingInputs()
        {
            var buffer = new MovementInputBuffer(); var simulated = new List<uint>();
            uint i = 1;
            for (; i <= 50; i++) { buffer.Add(Input(i), i * Tick - .005); RunTick(buffer, i * Tick, simulated); }
            // The host freezes for 0.4 s (a phone host's hitch). Twenty inputs arrive together, then Unity runs the
            // physics ticks it owes (at most a third of a second's worth) in one frame.
            double resumed = 50 * Tick + .4;
            for (; i <= 70; i++) buffer.Add(Input(i), resumed);
            for (int burst = 0; burst < 16; burst++) RunTick(buffer, resumed, simulated);
            AssertInOrderWithoutGaps(simulated, 1, 70);
            Assert.LessOrEqual(buffer.Count, MovementInputBuffer.Cushion);
            Assert.AreEqual(0, buffer.Dropped);
            for (int k = 1; k <= 50; k++, i++) { buffer.Add(Input(i), resumed + k * Tick - .005); RunTick(buffer, resumed + k * Tick, simulated); }
            AssertInOrderWithoutGaps(simulated, 1, i - 1);
        }

        [Test]
        public void SendingInputsEarlyNeverMovesAnyoneFaster()
        {
            // A cheat sending two inputs every tick: the host still simulates one per tick, beyond one buffer's worth.
            var buffer = new MovementInputBuffer(); var simulated = new List<uint>();
            uint next = 1; int ticks = 1000, lateHalf = 0;
            for (int t = 1; t <= ticks; t++)
            {
                buffer.Add(Input(next++), t * Tick - .01); buffer.Add(Input(next++), t * Tick - .005);
                int before = simulated.Count;
                RunTick(buffer, t * Tick, simulated);
                if (t > ticks / 2) lateHalf += simulated.Count - before;
            }
            Assert.LessOrEqual(simulated.Count, ticks + MovementInputBuffer.Capacity);
            Assert.AreEqual(ticks / 2, lateHalf, "one input per tick once the buffer is full");
            Assert.AreEqual(MovementInputBuffer.Capacity - 1, buffer.Count, "full, less this tick's input");
            Assert.Greater(buffer.Dropped, 0);
        }

        [Test]
        public void StandingStillBanksOnlyOneBuffersWorthOfCatchUp()
        {
            // Ten minutes without a word, then a flood: the extra inputs never add up to more than one buffer's worth.
            var buffer = new MovementInputBuffer(); var simulated = new List<uint>();
            buffer.Add(Input(1), 0); RunTick(buffer, Tick, simulated);
            uint next = 2; double start = 600;
            for (int t = 0; t < 500; t++)
            {
                double now = start + t * Tick;
                buffer.Add(Input(next++), now - .01); buffer.Add(Input(next++), now - .005);
                RunTick(buffer, now, simulated);
            }
            Assert.LessOrEqual(buffer.CaughtUp, MovementInputBuffer.Capacity);
            Assert.LessOrEqual(simulated.Count, 1 + 500 + MovementInputBuffer.Capacity);
        }

        [Test]
        public void ALongSilenceIsIdleNotHold()
        {
            var buffer = new MovementInputBuffer(); var simulated = new List<uint>();
            buffer.Add(Input(1), 0);
            Assert.AreEqual(MovementTick.Simulate, RunTick(buffer, .01, simulated));
            Assert.AreEqual(MovementTick.Hold, RunTick(buffer, .03, simulated));
            Assert.AreEqual(MovementTick.Hold, RunTick(buffer, MovementInputBuffer.HoldSeconds, simulated));
            Assert.AreEqual(MovementTick.Idle, RunTick(buffer, MovementInputBuffer.HoldSeconds + .01, simulated));
            Assert.AreEqual(MovementTick.Idle, new MovementInputBuffer().BeginTick(5, Tick, out _), "nothing ever arrived");
        }

        [Test]
        public void AFullBufferKeepsTheNewestInputs()
        {
            var buffer = new MovementInputBuffer();
            for (uint i = 1; i <= 30; i++) buffer.Add(Input(i), 0);
            Assert.AreEqual(MovementInputBuffer.Capacity, buffer.Count);
            Assert.AreEqual(6, buffer.Dropped);
            buffer.BeginTick(0, Tick, out var first);
            Assert.AreEqual(7u, first.sequence);
        }

        [Test]
        public void ANewEpochForgetsWhatWasWaiting()
        {
            var buffer = new MovementInputBuffer();
            for (uint i = 1; i <= 3; i++) buffer.Add(Input(i), 0);
            buffer.Clear();
            Assert.AreEqual(0, buffer.Count);
            Assert.AreEqual(MovementTick.Hold, buffer.BeginTick(.01, Tick, out _), "inputs are still coming, just not those");
        }

        [Test]
        public void CatchingUpNeedsABacklog()
        {
            var buffer = new MovementInputBuffer(); var simulated = new List<uint>();
            buffer.Add(Input(1), 0); RunTick(buffer, Tick, simulated);
            for (int t = 2; t <= 6; t++) RunTick(buffer, t * Tick, simulated); // five ticks held: budget for five
            buffer.Add(Input(2), 7 * Tick - .005);
            RunTick(buffer, 7 * Tick, simulated);
            Assert.AreEqual(new List<uint> { 1, 2 }, simulated, "one waiting input is just the next one, not a backlog");
            Assert.AreEqual(0, buffer.CaughtUp);
        }

        [Test]
        public void AJitteryPhoneConnectionNeverBuildsUpLag()
        {
            // A minute of a phone on a poor mobile connection: 40-70 ms of latency, and 1% of packets (one every two
            // seconds) held up by another 150-300 ms. Packets stay in order. The host ticks out of phase with the phone.
            // A host that took one input per tick, and threw away a pile of 12, left 4.5 inputs (90 ms) waiting on average here.
            var random = new System.Random(20261023);
            var buffer = new MovementInputBuffer(); var simulated = new List<uint>();
            int inputs = 3000; var arrivals = new double[inputs + 1]; double previous = 0;
            for (int i = 1; i <= inputs; i++)
            {
                double latency = .04 + random.NextDouble() * .03;
                if (random.NextDouble() < .01) latency += .15 + random.NextDouble() * .15;
                arrivals[i] = previous = Math.Max(previous, i * Tick + latency);
            }
            int nextArrival = 1; var waiting = new List<int>();
            for (int t = 1; t <= inputs + 40; t++)
            {
                double now = t * Tick + .007;
                while (nextArrival <= inputs && arrivals[nextArrival] <= now) { buffer.Add(Input((uint)nextArrival), arrivals[nextArrival]); nextArrival++; }
                RunTick(buffer, now, simulated);
                if (t > inputs / 2 && t <= inputs) waiting.Add(buffer.Count);
            }
            AssertInOrderWithoutGaps(simulated, 1, (uint)inputs);
            Assert.AreEqual(0, buffer.Dropped);
            Assert.LessOrEqual(waiting.Average(), 1.2, "on average about one input waits");
            waiting.Sort();
            Assert.LessOrEqual(waiting[waiting.Count / 2], 1, "and usually none or one");
            Assert.LessOrEqual(waiting[waiting.Count - 1], 16, "never more than the longest hold-up's worth");
        }
    }
}
