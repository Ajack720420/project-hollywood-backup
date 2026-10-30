using NUnit.Framework;
using ProjectHollywood.Networking;
using ProjectHollywood.UI;

namespace ProjectHollywood.Headless.Tests
{
    public class GameplayAnnouncementQueueTests
    {
        [Test]
        public void RoutineUpdatesNeverCompeteWithTheObjectiveBanner()
        {
            var queue = new GameplayAnnouncementQueue();
            foreach (var kind in new[] { AnnouncementKind.Leak, AnnouncementKind.PhoneMoved,
                AnnouncementKind.Info, AnnouncementKind.Shred, AnnouncementKind.Stun,
                AnnouncementKind.Escape, AnnouncementKind.Elimination, AnnouncementKind.Deal })
                queue.Push(kind, "routine update", 0f);
            Assert.IsFalse(queue.TryTake(0f, out _));
        }

        [Test]
        public void OpeningTheGateDiscardsEarlierWarningsAndDirections()
        {
            var queue = new GameplayAnnouncementQueue();
            queue.Push(AnnouncementKind.Clock, "send the receipts", 0f);
            queue.Push(AnnouncementKind.Raid, "gate opens in six seconds", 1f);
            queue.Push(AnnouncementKind.Raid, "gate open", 2f);
            Assert.IsTrue(queue.TryTake(2f, out var notice));
            Assert.AreEqual("gate open", notice.text);
            Assert.IsFalse(queue.TryTake(2f, out _));
        }

        [Test]
        public void RaidComesBeforeAnEventThatArrivesInTheSameFrame()
        {
            var queue = new GameplayAnnouncementQueue();
            queue.Push(AnnouncementKind.Raid, "gate open", 1f);
            queue.Push(AnnouncementKind.Event, "blackout", 1f);
            Assert.IsTrue(queue.TryTake(1f, out var notice));
            Assert.AreEqual(AnnouncementKind.Raid, notice.kind);
        }

        [Test]
        public void WarningsExpireWhileThePlayerIsReadingAnotherBanner()
        {
            var queue = new GameplayAnnouncementQueue();
            queue.Push(AnnouncementKind.Event, "old event", 0f);
            Assert.IsFalse(queue.TryTake(GameplayAnnouncementQueue.MaxAge, out _));
            queue.Push(AnnouncementKind.Clock, "recent warning", 5f);
            Assert.IsTrue(queue.TryTake(5.1f, out _));
        }

        [Test]
        public void RepeatedWarningsStayBoundedAndNewMatchesStartEmpty()
        {
            var queue = new GameplayAnnouncementQueue();
            for (int i = 0; i < 100; i++) queue.Push(AnnouncementKind.Clock, i.ToString(), 1f);
            Assert.IsTrue(queue.TryTake(1f, out var notice));
            Assert.AreEqual("99", notice.text);
            Assert.IsFalse(queue.TryTake(1f, out _));
            queue.Push(AnnouncementKind.Raid, "old match", 2f);
            queue.Clear();
            Assert.IsFalse(queue.TryTake(2f, out _));
        }
    }
}
