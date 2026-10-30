using NUnit.Framework;
using ProjectHollywood.Gameplay;

namespace ProjectHollywood.Headless.Tests
{
    /// <summary>
    /// A solo match's deadlines keep time with the match: the network clock runs at real speed, MatchClock adds the drift
    /// from pauses, slow motion and arbitrary test-controlled rates.
    /// </summary>
    public sealed class RateClockTests
    {
        // What MatchClock.Now does with the network clock.
        private static double MatchNow(RateClock clock, double serverNow) => serverNow + clock.Offset(serverNow);

        [Test]
        public void AnUntouchedClockIsTheNetworkClock()
        {
            var clock = new RateClock();
            Assert.AreEqual(0d, clock.Offset(100d));
            Assert.AreEqual(1d, clock.Rate);
            clock.SetRate(100d, 1d);
            Assert.AreEqual(0d, clock.Offset(500d), 1e-9, "running at 1 never drifts");
        }

        [Test]
        public void APauseFreezesIt()
        {
            var clock = new RateClock();
            clock.SetRate(50d, 0d);
            Assert.AreEqual(MatchNow(clock, 50d), MatchNow(clock, 170d), 1e-9, "a door jammed until 55 is still jammed when play resumes");
            clock.SetRate(170d, 1d);
            Assert.AreEqual(51d, MatchNow(clock, 171d), 1e-9, "and then it runs again");
        }

        [Test]
        public void TheFastForwardRunsItThreeTimesAsFast()
        {
            var clock = new RateClock();
            clock.SetRate(200d, 3d);  // General rate arithmetic; spectator gameplay does not request this rate.
            Assert.AreEqual(230d, MatchNow(clock, 210d), 1e-9, "a 3 s attack takes 1 s");
            clock.SetRate(210d, 1d);
            Assert.AreEqual(231d, MatchNow(clock, 211d), 1e-9, "back to normal speed, without a jump");
        }

        [Test]
        public void PausesAndFastForwardsAddUp()
        {
            var clock = new RateClock();
            clock.SetRate(0d, 0d);     // paused 0-10: the match stays at 0
            clock.SetRate(10d, 3d);    // fast-forwarded 10-20: 30 s of match
            clock.SetRate(20d, 0d);    // paused 20-25
            clock.SetRate(25d, 3d);    // fast-forwarded 25-26: 3 s
            clock.SetRate(26d, 1d);
            Assert.AreEqual(33d, MatchNow(clock, 26d), 1e-9);
            Assert.AreEqual(43d, MatchNow(clock, 36d), 1e-9);
            Assert.AreEqual(7d, clock.Offset(36d), 1e-9, "15 s lost to pauses, 22 s gained fast-forwarding");
        }

        [Test]
        public void SettingTheSameRateAgainChangesNothing()
        {
            var clock = new RateClock();
            clock.SetRate(0d, 3d); clock.SetRate(5d, 3d); clock.SetRate(5d, 3d);
            Assert.AreEqual(30d, MatchNow(clock, 10d), 1e-9);
        }

        [Test]
        public void ATimeGoingBackwardsAddsNothing()
        {
            var clock = new RateClock();
            clock.SetRate(100d, 0d);
            Assert.AreEqual(0d, clock.Offset(90d), 1e-9);
            clock.SetRate(90d, 1d);
            Assert.AreEqual(0d, clock.Offset(200d), 1e-9, "no pause counted, and none taken back");
            clock.SetRate(200d, 3d);
            Assert.AreEqual(0d, clock.Offset(150d), 1e-9);
        }

        [Test]
        public void ANegativeRateIsAPause()
        {
            var clock = new RateClock();
            clock.SetRate(0d, -1d);
            Assert.AreEqual(0d, MatchNow(clock, 10d), 1e-9);
        }
    }
}
