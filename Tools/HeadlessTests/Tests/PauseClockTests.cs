using NUnit.Framework;
using ProjectHollywood.Gameplay;

namespace ProjectHollywood.Headless.Tests
{
    /// <summary>A paused solo match's deadlines wait: the network clock keeps running, MatchClock takes the pauses off.</summary>
    public sealed class PauseClockTests
    {
        [Test]
        public void ItCountsOnlyTheTimeSpentPaused()
        {
            var clock = new PauseClock();
            Assert.AreEqual(0d, clock.PausedSeconds(100d));
            clock.Pause(100d);
            Assert.AreEqual(5d, clock.PausedSeconds(105d), 1e-9, "still counting while paused");
            clock.Resume(130d);
            Assert.AreEqual(30d, clock.PausedSeconds(500d), 1e-9, "stops counting after");
            clock.Pause(600d); clock.Resume(610d);
            Assert.AreEqual(40d, clock.PausedSeconds(700d), 1e-9, "pauses add up");
        }

        [Test]
        public void AClockLessItsPausesStandsStillWhilePaused()
        {
            // What MatchClock.Now does with the network clock.
            var clock = new PauseClock();
            clock.Pause(50d);
            double before = 50d - clock.PausedSeconds(50d), after = 170d - clock.PausedSeconds(170d);
            Assert.AreEqual(before, after, 1e-9, "a door jammed until 55 is still jammed when play resumes");
            clock.Resume(170d);
            Assert.AreEqual(1d, (171d - clock.PausedSeconds(171d)) - before, 1e-9, "and then it runs again");
        }

        [Test]
        public void PausingTwiceOrResumingUnpausedChangesNothing()
        {
            var clock = new PauseClock();
            clock.Resume(10d);
            Assert.AreEqual(0d, clock.PausedSeconds(20d));
            clock.Pause(20d); clock.Pause(25d);
            Assert.AreEqual(10d, clock.PausedSeconds(30d), 1e-9, "the second pause doesn't restart it");
            clock.Resume(30d); clock.Resume(40d);
            Assert.AreEqual(10d, clock.PausedSeconds(50d), 1e-9);
        }

        [Test]
        public void ATimeGoingBackwardsNeverAddsNegativePause()
        {
            var clock = new PauseClock();
            clock.Pause(100d); clock.Resume(90d);
            Assert.AreEqual(0d, clock.PausedSeconds(200d));
        }
    }
}
