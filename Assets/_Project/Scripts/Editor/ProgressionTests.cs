#if UNITY_EDITOR
using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Networking;
using ProjectHollywood.Platform;
using ProjectHollywood.Progression;
using UnityEngine;

namespace ProjectHollywood.Editor.Tests
{
    // Local stats + achievements recorded from each finished match (PlayerProgress, MatchStateNetwork.Progression).
    public sealed class ProgressionTests
    {
        private static MatchResultSummary Guest(MatchWinReason reason, bool alive = true, bool escaped = false, int leaks = 0, int stuns = 0) =>
            new MatchResultSummary { role = PlayerRole.Survivor, reason = reason, alive = alive, escaped = escaped, leaks = leaks, stuns = stuns, guests = 4 };

        private static MatchResultSummary Hunter(MatchWinReason reason, int guests, int signed) =>
            new MatchResultSummary { role = PlayerRole.Hunter, reason = reason, alive = true, guests = guests, guestsSigned = signed };

        [TearDown]
        public void RestoreStores()
        {
            PlayerProgress.UseStore(null);
            PlatformServices.Install(null);
        }

        [TestCase(PlayerRole.Survivor, MatchWinReason.SurvivorsEscaped, true)]
        [TestCase(PlayerRole.Survivor, MatchWinReason.SurvivorsOutlastedTimer, true)]
        [TestCase(PlayerRole.Survivor, MatchWinReason.HunterEliminatedAll, false)]
        [TestCase(PlayerRole.Hunter, MatchWinReason.HunterEliminatedAll, true)]
        [TestCase(PlayerRole.Hunter, MatchWinReason.PartyNeverEnds, true)]
        [TestCase(PlayerRole.Hunter, MatchWinReason.SurvivorsEscaped, false)]
        [TestCase(PlayerRole.Hunter, MatchWinReason.HostEndedMatch, false)]
        public void WinsFollowTheRoleAndHowTheMatchEnded(PlayerRole role, MatchWinReason reason, bool won)
        {
            Assert.AreEqual(won, ProgressionRules.Won(role, reason));
        }

        [Test]
        public void HostEndedMatchesAndSpectatorsRecordNothing()
        {
            var stats = new PlayerStatsData();
            Assert.IsEmpty(ProgressionRules.Record(stats, Guest(MatchWinReason.HostEndedMatch, leaks: 5)));
            var spectator = Guest(MatchWinReason.SurvivorsEscaped); spectator.role = PlayerRole.Spectator;
            Assert.IsEmpty(ProgressionRules.Record(stats, spectator));
            Assert.AreEqual(0, stats.matchesPlayed);
            Assert.AreEqual(0, stats.receiptsLeaked);
        }

        [Test]
        public void GuestMatchAddsTotalsAndUnlocksEachAchievementOnce()
        {
            var stats = new PlayerStatsData();
            var first = ProgressionRules.Record(stats, Guest(MatchWinReason.SurvivorsEscaped, alive: false, escaped: true, leaks: 2, stuns: 1));
            CollectionAssert.AreEquivalent(new[] { "FIRST_MATCH", "FIRST_ESCAPE", "FIRST_LEAK", "FIRST_STUN" }, first.Select(a => a.Id));
            Assert.AreEqual(1, stats.guestWins); Assert.AreEqual(1, stats.escapes); Assert.AreEqual(0, stats.stillStanding, "escaping is not still standing");
            var second = ProgressionRules.Record(stats, Guest(MatchWinReason.HunterEliminatedAll, alive: true));
            CollectionAssert.AreEqual(new[] { "STILL_STANDING" }, second.Select(a => a.Id), "earlier unlocks never repeat");
            Assert.AreEqual(2, stats.guestMatches); Assert.AreEqual(1, stats.guestWins);
        }

        [Test]
        public void MilestonesNeedTheirFullCountAndOneMatchIsCapped()
        {
            var stats = new PlayerStatsData();
            ProgressionRules.Record(stats, Guest(MatchWinReason.SurvivorsEscaped, leaks: 24));
            Assert.IsFalse(stats.Has("LEAKS_25"));
            Assert.AreEqual(24, ProgressionRules.Find("LEAKS_25").Progress(stats));
            ProgressionRules.Record(stats, Guest(MatchWinReason.SurvivorsEscaped, leaks: 1));
            Assert.IsTrue(stats.Has("LEAKS_25"));
            ProgressionRules.Record(stats, Guest(MatchWinReason.SurvivorsEscaped, stuns: 100000));
            Assert.AreEqual(ProgressionRules.MaxCountPerMatch, stats.hunterStuns);
        }

        [Test]
        public void CleanSweepNeedsEveryGuestOfAtLeastThree()
        {
            Assert.IsFalse(ProgressionRules.IsCleanSweep(Hunter(MatchWinReason.HunterEliminatedAll, 2, 2)), "too few guests");
            Assert.IsFalse(ProgressionRules.IsCleanSweep(Hunter(MatchWinReason.PartyNeverEnds, 4, 3)), "one got away");
            var stats = new PlayerStatsData();
            var unlocked = ProgressionRules.Record(stats, Hunter(MatchWinReason.HunterEliminatedAll, 4, 4));
            CollectionAssert.IsSubsetOf(new[] { "FIRST_HUNT", "CLEAN_SWEEP" }, unlocked.Select(a => a.Id));
            Assert.AreEqual(4, stats.guestsSigned);
        }

        [Test]
        public void AchievementIdsWorkAsStoreApiNames()
        {
            Assert.AreEqual(ProgressionRules.Achievements.Count, ProgressionRules.Achievements.Select(a => a.Id).Distinct().Count());
            foreach (var achievement in ProgressionRules.Achievements)
                Assert.IsTrue(PlatformServices.IsValidAchievementId(achievement.Id), achievement.Id);
        }

        [Test]
        public void CorruptSavesStartFreshAndUnknownIdsAreDropped()
        {
            var stats = JsonUtility.FromJson<PlayerStatsData>("{\"matchesPlayed\":-4,\"escapes\":3,\"achievements\":[\"FIRST_ESCAPE\",\"FIRST_ESCAPE\",\"MADE_UP\"]}");
            stats.Sanitize();
            Assert.AreEqual(0, stats.matchesPlayed); Assert.AreEqual(3, stats.escapes);
            CollectionAssert.AreEqual(new[] { "FIRST_ESCAPE" }, stats.achievements);

            string saved = PlayerPrefs.GetString(LocalProgressStore.PrefKey, null);
            try
            {
                PlayerPrefs.SetString(LocalProgressStore.PrefKey, "{not json");
                Assert.AreEqual(0, new LocalProgressStore().Load().matchesPlayed);
            }
            finally
            {
                if (saved == null) PlayerPrefs.DeleteKey(LocalProgressStore.PrefKey); else PlayerPrefs.SetString(LocalProgressStore.PrefKey, saved);
                PlayerPrefs.Save();
            }
        }

        [Test]
        public void RecordingSavesAndForwardsUnlocksToTheStoreLayer()
        {
            var store = new MemoryProgressStore();
            var platform = new PcPlatformServices(_ => { });
            PlayerProgress.UseStore(store);
            PlatformServices.Install(platform);
            int events = 0;
            System.Action<AchievementDefinition> count = _ => events++;
            PlayerProgress.AchievementUnlocked += count;
            try
            {
                PlayerProgress.RecordMatch(Hunter(MatchWinReason.HunterEliminatedAll, 3, 3));
                Assert.AreEqual(1, store.Saves);
                Assert.AreEqual(3, events, "first match, first hunt, clean sweep");
                CollectionAssert.IsSupersetOf(platform.UnlockedAchievements, new[] { "FIRST_MATCH", "FIRST_HUNT", "CLEAN_SWEEP" });

                PlayerProgress.UseStore(store); // reload from the saved JSON, as on the next launch
                Assert.AreEqual(1, PlayerProgress.Stats.hunterWins);
                PlayerProgress.RecordMatch(Hunter(MatchWinReason.SurvivorsEscaped, 3, 0));
                Assert.AreEqual(3, events, "a loss unlocks nothing new");
                Assert.AreEqual(2, PlayerProgress.Stats.hunterMatches);
            }
            finally { PlayerProgress.AchievementUnlocked -= count; }
        }
    }
}
#endif
