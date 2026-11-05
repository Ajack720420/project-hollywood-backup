using System.IO;
using System.Runtime.CompilerServices;
using NUnit.Framework;
using ProjectHollywood.Gameplay;

namespace ProjectHollywood.Headless.Tests
{
    /// <summary>
    /// Regression tests for bugs found by the November 2026 sweep (each test names the bug it guards).
    /// </summary>
    public sealed class SweepFixTests
    {
        private static string Root([CallerFilePath] string here = "") =>
            Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here), "..", "..", ".."));
        private static string Read(string relative) => File.ReadAllText(Path.Combine(Root(), relative));

        // ------------------------------------------------------------------ hangout TV: a link right after a button press

        [Test]
        public void ALinkTappedJustAfterARemoteButtonStillMovesTheRoom()
        {
            // Bug: buttons and browsing shared one 0.4 s bucket, so the host refused the remote holder's navigation and the
            // holder's own TV then reloaded the room's old page.
            var throttle = new TvRemoteThrottle();
            Assert.IsTrue(throttle.TryUse(7, browsing: false, now: 10f), "PLAY / PAUSE");
            Assert.IsTrue(throttle.TryUse(7, browsing: true, now: 10.1f), "the page the holder then opened");
        }

        [Test]
        public void EachKindOfRemoteUseIsStillRateLimitedPerGuest()
        {
            var throttle = new TvRemoteThrottle();
            Assert.IsTrue(throttle.TryUse(7, false, 10f));
            Assert.IsFalse(throttle.TryUse(7, false, 10.2f), "button spam is still refused");
            Assert.IsTrue(throttle.TryUse(7, false, 10f + HangoutTvRules.RemoteCooldown));
            Assert.IsTrue(throttle.TryUse(7, true, 20f));
            Assert.IsFalse(throttle.TryUse(7, true, 20.2f), "a client reporting pages faster than it should is refused");
            Assert.IsTrue(throttle.TryUse(8, true, 20.2f), "another guest has their own buckets");
            throttle.Clear();
            Assert.IsTrue(throttle.TryUse(7, true, 20.3f), "a new hangout starts fresh");
        }

        [Test]
        public void BrowsingReportsNeverOutpaceTheirOwnBucket()
        {
            // The holder's phone reports its page at most every SyncInterval, so legitimate browsing can't hit its own limit.
            Assert.Greater(HangoutTvRules.SyncInterval, HangoutTvRules.RemoteCooldown);
            string server = Read("Assets/_Project/Scripts/Networking/MatchStateNetwork.HangoutTv.cs");
            StringAssert.Contains("if (!TvRemoteReady(who, browsing) || !HangoutTv.Value.placed) return false;", server);
            StringAssert.Contains("return _tvRemote.TryUse(who.SessionClientId, browsing, Time.unscaledTime);", server);
        }
    }
}
