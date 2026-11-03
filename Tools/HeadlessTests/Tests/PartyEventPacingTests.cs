using System.Collections.Generic;
using NUnit.Framework;
using ProjectHollywood.Gameplay;

namespace ProjectHollywood.Headless.Tests
{
    /// <summary>
    /// Party event pacing (2026-11-02): the party reads the room. A long stretch with nobody in Diddy's sight brings the
    /// security sweep forward; a guest in trouble or a chase on gets the guests' events first. The bag still deals every
    /// event before any repeats.
    /// </summary>
    public sealed class PartyEventPacingTests
    {
        [Test]
        public void TheRoomIsHeatedInTroubleQuietInALullAndEvenOtherwise()
        {
            Assert.AreEqual(PartyEventRules.Mood.Heated, PartyEventRules.Read(200f, true, false), "a guest down beats a lull");
            Assert.AreEqual(PartyEventRules.Mood.Heated, PartyEventRules.Read(0f, false, true), "a chase is on");
            Assert.AreEqual(PartyEventRules.Mood.Quiet, PartyEventRules.Read(PartyEventRules.QuietSeconds, false, false));
            Assert.AreEqual(PartyEventRules.Mood.Even, PartyEventRules.Read(PartyEventRules.QuietSeconds - 1f, false, false));
        }

        [Test]
        public void ALullDrawsTheSweepAndTheHeatDrawsTheDark()
        {
            for (int seed = 0; seed < 40; seed++)
            {
                var rng = new System.Random(seed);
                Assert.AreEqual(PartyEvent.SecuritySweep, PartyEventRules.Draw(new List<PartyEvent>(), PartyEvent.None, rng, PartyEventRules.Mood.Quiet));
                Assert.AreEqual(PartyEvent.Blackout, PartyEventRules.Draw(new List<PartyEvent>(), PartyEvent.None, rng, PartyEventRules.Mood.Heated));
            }
            // The favourite already used this bag: the next one down the list.
            var bag = new List<PartyEvent> { PartyEvent.BassDrop, PartyEvent.HypeMan, PartyEvent.Paparazzi };
            Assert.AreEqual(PartyEvent.HypeMan, PartyEventRules.Draw(bag, PartyEvent.SecuritySweep, new System.Random(1), PartyEventRules.Mood.Quiet));
            Assert.AreEqual(PartyEvent.BassDrop, PartyEventRules.Draw(bag, PartyEvent.HypeMan, new System.Random(1), PartyEventRules.Mood.Heated));
            // Nothing the mood wants: whatever the bag deals.
            bag = new List<PartyEvent> { PartyEvent.Paparazzi };
            Assert.AreEqual(PartyEvent.Paparazzi, PartyEventRules.Draw(bag, PartyEvent.BassDrop, new System.Random(1), PartyEventRules.Mood.Quiet));
        }

        [Test]
        public void MoodsNeverBreakTheBag()
        {
            var moods = new[] { PartyEventRules.Mood.Quiet, PartyEventRules.Mood.Heated, PartyEventRules.Mood.Even };
            var rng = new System.Random(11);
            var bag = new List<PartyEvent>();
            var last = PartyEvent.None;
            var dealt = new List<PartyEvent>();
            for (int i = 0; i < 300; i++)
            {
                var next = PartyEventRules.Draw(bag, last, rng, moods[rng.Next(moods.Length)]);
                Assert.AreNotEqual(PartyEvent.None, next);
                Assert.AreNotEqual(last, next, $"draw {i} repeated {next}");
                dealt.Add(next); last = next;
            }
            // Every run of five from the start of a bag is the whole set.
            for (int start = 0; start + PartyEventRules.All.Length <= dealt.Count; start += PartyEventRules.All.Length)
                CollectionAssert.AreEquivalent(PartyEventRules.All, dealt.GetRange(start, PartyEventRules.All.Length), $"bag from draw {start}");
        }

        [Test]
        public void OnlyALongLullWithASweepToComePullsTheNextEventIn()
        {
            float pulled = PartyEventRules.PulledDelay;
            Assert.AreEqual(pulled, PartyEventRules.Pace(90f, PartyEventRules.LullPullSeconds, PartyEventRules.MinGapAfterEvent, true));
            Assert.AreEqual(90f, PartyEventRules.Pace(90f, PartyEventRules.LullPullSeconds - 1f, 100f, true), "not long enough yet");
            Assert.AreEqual(90f, PartyEventRules.Pace(90f, 200f, PartyEventRules.MinGapAfterEvent - 1f, true), "the last one just ended");
            Assert.AreEqual(90f, PartyEventRules.Pace(90f, 200f, 100f, false), "the sweep is spent for this bag");
            Assert.AreEqual(3f, PartyEventRules.Pace(3f, 200f, 100f, true), "already sooner");
            Assert.AreEqual(float.MaxValue, PartyEventRules.Pace(float.MaxValue, 200f, 100f, true), "a switched-off schedule stays off");
            Assert.IsTrue(PartyEventRules.SweepLeft(new List<PartyEvent>(), PartyEvent.HypeMan), "an empty bag refills with one");
            Assert.IsFalse(PartyEventRules.SweepLeft(new List<PartyEvent>(), PartyEvent.SecuritySweep), "never twice running");
            Assert.IsFalse(PartyEventRules.SweepLeft(new List<PartyEvent> { PartyEvent.Blackout }, PartyEvent.HypeMan));
        }
    }
}
