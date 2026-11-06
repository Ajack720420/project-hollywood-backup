using NUnit.Framework;
using ProjectHollywood.Networking;

namespace ProjectHollywood.Headless.Tests
{
    public sealed class BotSlotAdmissionTests
    {
        [TestCase(1, 4, 0, false, 1)] // host filled every other slot with bots
        [TestCase(1, 4, 0, true, 1)]
        [TestCase(2, 3, 0, true, 1)] // occupied humans includes approved pending joins
        [TestCase(3, 2, 0, true, 1)]
        [TestCase(4, 1, 0, true, -1)] // AI Diddy cannot be evicted
        [TestCase(4, 1, 0, false, 1)]
        [TestCase(5, 0, 0, false, -1)]
        [TestCase(3, 1, 0, true, 0)]
        [TestCase(3, 1, 1, true, -1)] // a disconnected friend's place is protected too
        [TestCase(2, 2, 1, false, 1)]
        [TestCase(3, 0, 0, true, 0)] // AI slot reserved even before its scene spawns
        [TestCase(4, 0, 0, true, -1)]
        public void FriendsReplaceOnlyFillerBots(int humans, int bots, int returns, bool ai, int replacements)
            => Assert.AreEqual(replacements, NetBotSlotRules.ReplacementsForJoin(5, humans, bots, returns, ai));

        [Test]
        public void BotReplacementNeverOverbooksWhenSeveralFriendsJoinTogether()
        {
            int humans = 1, bots = 4;
            for (int i = 0; i < 3; i++)
            {
                int remove = NetBotSlotRules.ReplacementsForJoin(5, humans, bots, 0, true);
                Assert.AreEqual(1, remove); bots -= remove; humans++;
                Assert.AreEqual(5, humans + bots);
            }
            Assert.AreEqual(1, bots);
            Assert.AreEqual(-1, NetBotSlotRules.ReplacementsForJoin(5, humans, bots, 0, true));
        }
    }
}
