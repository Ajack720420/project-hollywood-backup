using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Platform;
using ProjectHollywood.Progression;
using UnityEngine;

namespace ProjectHollywood.Headless.Tests
{
    // Unlockable survivors (CharacterUnlockRules, PlayerProgress): who a player may pick, how they earn the rest, and that
    // saves from before unlocks, from newer builds and from hand edits never take a character away.
    public class CharacterUnlockRulesTests
    {
        private static MatchResultSummary Finished(PlayerRole role = PlayerRole.Survivor) =>
            new MatchResultSummary { role = role, reason = MatchWinReason.SurvivorsEscaped, alive = true, guests = 4 };

        private static int Index(string key) => SurvivorCharacters.IndexOf(key);
        private static string[] Keys(IEnumerable<CharacterUnlockDefinition> characters) => characters.Select(c => c.Key).ToArray();

        private readonly List<string> _announced = new List<string>();
        private void Announce(CharacterUnlockDefinition character) => _announced.Add(character.Key);

        [SetUp]
        public void Listen()
        {
            _announced.Clear();
            PlayerProgress.CharacterUnlocked += Announce;
            PlatformServices.Install(new PcPlatformServices(_ => { }));
        }

        [TearDown]
        public void Restore()
        {
            PlayerProgress.CharacterUnlocked -= Announce;
            PlayerProgress.UseStore(null);
            PlatformServices.Install(null);
            PlayerPrefs.DeleteKey(SurvivorCharacters.PreferenceKey);
            PlayerPrefs.DeleteKey(LocalProgressStore.PrefKey);
        }

        [Test]
        public void EverySurvivorHasOneUnlockLineInRosterOrder()
        {
            Assert.AreEqual(SurvivorCharacters.Names.Length, SurvivorCharacters.Keys.Length, "a key for every name");
            CollectionAssert.AreEqual(SurvivorCharacters.Keys, Keys(CharacterUnlockRules.Characters));
            CollectionAssert.AllItemsAreUnique(SurvivorCharacters.Keys);
            foreach (var character in CharacterUnlockRules.Characters)
            {
                Assert.IsTrue(CharacterUnlockRules.IsWellFormedKey(character.Key), character.Key);
                Assert.IsFalse(string.IsNullOrWhiteSpace(character.Requirement), character.Key);
                Assert.AreEqual(SurvivorCharacters.Name(character.Index), character.Name);
            }
            Assert.IsTrue(CharacterUnlockRules.Characters.Any(c => c.Starter), "a new player can always pick someone");
            Assert.IsTrue(CharacterUnlockRules.Characters.Any(c => !c.Starter), "and has someone to earn");
            CollectionAssert.IsSubsetOf(CharacterUnlockRules.LaunchRoster, SurvivorCharacters.Keys);
        }

        [Test]
        public void ANewPlayerHasOnlyTheStarters()
        {
            var stats = new PlayerStatsData();
            for (int i = 0; i < SurvivorCharacters.Count; i++)
                Assert.AreEqual(CharacterUnlockRules.ForIndex(i).Starter, CharacterUnlockRules.IsUnlocked(stats, i), SurvivorCharacters.Name(i));
            Assert.AreEqual(2, CharacterUnlockRules.UnlockedCount(stats));
            Assert.IsFalse(CharacterUnlockRules.IsUnlocked(stats, -1));
            Assert.IsFalse(CharacterUnlockRules.IsUnlocked(stats, SurvivorCharacters.Count));
        }

        [Test]
        public void ALockedPickFallsBackToTheFirstUnlockedCharacter()
        {
            var stats = new PlayerStatsData();
            Assert.AreEqual(0, CharacterUnlockRules.Playable(stats, Index("IceSpice")), "a pick saved before it was locked");
            Assert.AreEqual(1, CharacterUnlockRules.Playable(stats, 1), "an unlocked pick is kept");
            Assert.AreEqual(0, CharacterUnlockRules.Playable(stats, 99));
            Assert.AreEqual(0, CharacterUnlockRules.Playable(stats, -1));
        }

        [Test]
        public void ChangeCharacterStepsOnlyThroughUnlockedCharacters()
        {
            var stats = new PlayerStatsData();
            Assert.AreEqual(1, CharacterUnlockRules.Next(stats, 0));
            Assert.AreEqual(0, CharacterUnlockRules.Next(stats, 1), "skips the locked two and wraps");
            Assert.AreEqual(1, CharacterUnlockRules.Next(stats, 0, -1), "backwards too");
            Assert.AreEqual(0, CharacterUnlockRules.Next(stats, Index("IceSpice")), "from a locked pick, on to the next unlocked one (wrapping)");
            Assert.AreEqual(0, CharacterUnlockRules.Next(stats, Index("Nia")), "from Nia, skipping locked Ice Spice, round to Malik (Retail)");
            CharacterUnlockRules.Unlock(stats, "IceSpice");
            Assert.AreEqual(Index("IceSpice"), CharacterUnlockRules.Next(stats, 1));
            Assert.AreEqual(0, CharacterUnlockRules.Next(stats, Index("IceSpice")));
        }

        [Test]
        public void FinishingThreeMatchesUnlocksNiaLongOnce()
        {
            var stats = new PlayerStatsData();
            for (int i = 0; i < 2; i++)
            {
                ProgressionRules.Record(stats, Finished());
                CollectionAssert.IsEmpty(CharacterUnlockRules.Grant(stats));
            }
            Assert.AreEqual("Finish 3 matches. (2/3)", CharacterUnlockRules.RequirementWithProgress(CharacterUnlockRules.Find("Nia"), stats));
            ProgressionRules.Record(stats, Finished(PlayerRole.Hunter));   // either role counts
            CollectionAssert.AreEqual(new[] { "Nia" }, Keys(CharacterUnlockRules.Grant(stats)));
            CollectionAssert.IsEmpty(CharacterUnlockRules.Grant(stats), "an unlock is announced once");
            Assert.IsTrue(CharacterUnlockRules.IsUnlocked(stats, Index("Nia")));
        }

        [Test]
        public void OnlyFinishedMatchesWithOtherPeopleCountTowardIceSpice()
        {
            var stats = new PlayerStatsData();
            for (int i = 0; i < 5; i++) ProgressionRules.Record(stats, Finished());   // solo, or only bots
            Assert.AreEqual(0, stats.matchesWithOthers);
            CollectionAssert.AreEqual(new[] { "Nia" }, Keys(CharacterUnlockRules.Grant(stats)));

            var hostEnded = Finished(); hostEnded.reason = MatchWinReason.HostEndedMatch;
            ProgressionRules.Record(stats, hostEnded, withOthers: true);
            ProgressionRules.Record(stats, Finished(PlayerRole.Spectator), withOthers: true);
            Assert.AreEqual(0, stats.matchesWithOthers, "a match ended early, or only watched, counts for nothing");

            for (int i = 0; i < 3; i++) ProgressionRules.Record(stats, Finished(), withOthers: true);
            Assert.AreEqual(3, stats.matchesWithOthers);
            Assert.AreEqual(8, stats.matchesPlayed, "the same matches still count as matches");
            CollectionAssert.AreEqual(new[] { "IceSpice" }, Keys(CharacterUnlockRules.Grant(stats)));
            Assert.AreEqual(SurvivorCharacters.Count, CharacterUnlockRules.UnlockedCount(stats));
            Assert.IsNull(CharacterUnlockRules.NextToUnlock(stats), "nothing left to earn");
        }

        [Test]
        public void TheHintPointsAtTheCharacterClosestToUnlocking()
        {
            var stats = new PlayerStatsData();
            Assert.AreEqual("Nia", CharacterUnlockRules.NextToUnlock(stats).Key, "nothing done yet: the first in the list");
            stats.matchesPlayed = 1; stats.matchesWithOthers = 1;
            Assert.AreEqual("Nia", CharacterUnlockRules.NextToUnlock(stats).Key, "a tie goes to the first");
            stats.matchesWithOthers = 2;
            Assert.AreEqual("IceSpice", CharacterUnlockRules.NextToUnlock(stats).Key);
            Assert.AreEqual("Finish 3 matches with other people, online or on the same Wi-Fi. (2/3)",
                CharacterUnlockRules.RequirementWithProgress(CharacterUnlockRules.NextToUnlock(stats), stats));
        }

        [Test]
        public void GrantedUnlocksStayEvenWhenTheirGoalIsNotMet()
        {
            var stats = new PlayerStatsData();
            Assert.IsTrue(CharacterUnlockRules.Unlock(stats, "IceSpice"), "granted from outside the rules: an event, a code, a purchase");
            Assert.IsFalse(CharacterUnlockRules.Unlock(stats, "IceSpice"), "only once");
            Assert.IsFalse(CharacterUnlockRules.Unlock(stats, "MalikShopper"), "starters need no unlock");
            Assert.IsFalse(CharacterUnlockRules.Unlock(stats, "SomeoneFromTheFuture"), "this build cannot grant a character it does not have");
            Assert.IsFalse(CharacterUnlockRules.Unlock(null, "Nia"));
            Assert.AreEqual(0, stats.matchesWithOthers);
            Assert.IsTrue(CharacterUnlockRules.IsUnlocked(stats, Index("IceSpice")), "saved unlocks count, not just today's goals");
        }

        [Test]
        public void SavesFromBeforeUnlocksKeepTheWholeLaunchRoster()
        {
            // A version 1 save, as the game wrote it when every survivor was free.
            const string v1 = "{\"version\":1,\"matchesPlayed\":1,\"guestMatches\":1,\"achievements\":[\"FIRST_MATCH\"]}";
            var stats = JsonUtility.FromJson<PlayerStatsData>(v1);
            stats.Sanitize();
            Assert.AreEqual(PlayerStatsData.CurrentVersion, stats.version);
            Assert.AreEqual(SurvivorCharacters.Count, CharacterUnlockRules.UnlockedCount(stats), "nobody loses a character they were playing");
            CollectionAssert.IsSubsetOf(CharacterUnlockRules.LaunchRoster, stats.characters);
            CollectionAssert.AreEqual(new[] { "FIRST_MATCH" }, stats.achievements);
            stats.Sanitize();
            Assert.AreEqual(CharacterUnlockRules.LaunchRoster.Length, stats.characters.Count, "sanitizing again adds nothing");

            var fresh = new PlayerStatsData(); fresh.Sanitize();
            Assert.AreEqual(2, CharacterUnlockRules.UnlockedCount(fresh), "a new player still has the rest to earn");
        }

        [Test]
        public void JunkKeysGoButANewerBuildsCharactersStay()
        {
            var stats = new PlayerStatsData { characters = new List<string> { "IceSpice", "IceSpice", "Jalen", "<b>x</b>", "", null, new string('x', 65) } };
            stats.Sanitize();
            CollectionAssert.AreEqual(new[] { "IceSpice", "Jalen" }, stats.characters, "duplicates and junk go; a key from a newer build stays");
            Assert.AreEqual(3, CharacterUnlockRules.UnlockedCount(stats), "an unknown key unlocks nothing here");
            var back = JsonUtility.FromJson<PlayerStatsData>(JsonUtility.ToJson(stats));
            back.Sanitize();
            CollectionAssert.AreEqual(stats.characters, back.characters, "kept through a save and load");

            var flood = new PlayerStatsData { characters = Enumerable.Range(0, 1000).Select(i => "Key" + i).ToList() };
            flood.Sanitize();
            Assert.AreEqual(CharacterUnlockRules.MaxSavedUnlocks, flood.characters.Count);
            var missing = new PlayerStatsData { characters = null };
            missing.Sanitize();
            Assert.IsNotNull(missing.characters);
        }

        [Test]
        public void PlayerProgressSavesAnnouncesAndReloadsUnlocks()
        {
            var store = new MemoryProgressStore();
            PlayerProgress.UseStore(store);
            SurvivorCharacters.Preferred = Index("IceSpice");
            Assert.AreEqual(0, PlayerProgress.PlayableSurvivor, "a locked pick is never asked for");

            for (int i = 0; i < 3; i++) PlayerProgress.RecordMatch(Finished(), withOthers: true);
            CollectionAssert.AreEqual(new[] { "Nia", "IceSpice" }, _announced, "both earned by the third match, each announced once");
            Assert.AreEqual(Index("IceSpice"), PlayerProgress.PlayableSurvivor, "the saved pick is playable now");
            Assert.AreEqual(3, store.Saves, "one save per match");

            PlayerProgress.UseStore(store);   // the next launch
            Assert.IsTrue(PlayerProgress.IsSurvivorUnlocked(Index("Nia")));
            Assert.AreEqual(3, store.Saves, "loading a current save writes nothing");
            Assert.AreEqual(2, _announced.Count, "and announces nothing again");
            Assert.AreEqual(0, PlayerProgress.CycleSurvivor(), "Ice Spice wraps round to Malik (Retail)");
            Assert.AreEqual(0, SurvivorCharacters.Preferred, "the new pick is saved");
            Assert.IsFalse(PlayerProgress.UnlockCharacter("Nia"), "already unlocked");
        }

        [Test]
        public void LoadingCatchesUpOnCharactersTheTotalsAlreadyEarned()
        {
            var earlier = new MemoryProgressStore();
            earlier.Save(new PlayerStatsData { matchesPlayed = 7 });   // written before Nia could be earned
            PlayerProgress.UseStore(earlier);
            Assert.IsTrue(PlayerProgress.IsSurvivorUnlocked(Index("Nia")));
            CollectionAssert.AreEqual(new[] { "Nia" }, _announced);
            Assert.AreEqual(2, earlier.Saves, "saved straight away, so it is announced only once");
            StringAssert.Contains("\"Nia\"", earlier.Json);
        }

        [Test]
        public void AnOlderSaveIsMigratedQuietly()
        {
            var earlier = new MemoryProgressStore();
            earlier.Save(new PlayerStatsData { version = 1, matchesPlayed = 1 });
            PlayerProgress.UseStore(earlier);
            Assert.AreEqual(SurvivorCharacters.Count, CharacterUnlockRules.UnlockedCount(PlayerProgress.Stats));
            CollectionAssert.IsEmpty(_announced, "they were already playing these: nothing new to announce");
            Assert.AreEqual(2, earlier.Saves, "the migration is saved");
            Assert.AreEqual(PlayerStatsData.CurrentVersion, JsonUtility.FromJson<PlayerStatsData>(earlier.Json).version);
        }

        [Test]
        public void TheOnDeviceStoreMigratesAndSavesAnOlderSave()
        {
            PlayerPrefs.SetString(LocalProgressStore.PrefKey, "{\"version\":1,\"matchesPlayed\":2,\"achievements\":[\"FIRST_MATCH\"]}");
            PlayerProgress.UseStore(null);   // the real PlayerPrefs store, as on a player's device
            Assert.AreEqual(SurvivorCharacters.Count, CharacterUnlockRules.UnlockedCount(PlayerProgress.Stats));
            Assert.AreEqual(2, PlayerProgress.Stats.matchesPlayed);
            var saved = JsonUtility.FromJson<PlayerStatsData>(PlayerPrefs.GetString(LocalProgressStore.PrefKey));
            Assert.AreEqual(PlayerStatsData.CurrentVersion, saved.version, "the migration is written back on load");
            CollectionAssert.IsSubsetOf(CharacterUnlockRules.LaunchRoster, saved.characters);
            CollectionAssert.IsEmpty(_announced);

            PlayerPrefs.SetString(LocalProgressStore.PrefKey, "{not json");
            PlayerProgress.UseStore(null);
            Assert.AreEqual(0, PlayerProgress.Stats.matchesPlayed, "an unreadable save starts fresh");
            Assert.AreEqual(2, CharacterUnlockRules.UnlockedCount(PlayerProgress.Stats));
        }

        [Test]
        public void GrantingFromOutsideTheRulesSavesAndAnnounces()
        {
            var store = new MemoryProgressStore();
            PlayerProgress.UseStore(store);
            Assert.IsTrue(PlayerProgress.UnlockCharacter("IceSpice"));
            CollectionAssert.AreEqual(new[] { "IceSpice" }, _announced);
            Assert.AreEqual(1, store.Saves);
            Assert.IsFalse(PlayerProgress.UnlockCharacter("IceSpice"));
            Assert.IsFalse(PlayerProgress.UnlockCharacter("NotACharacter"));
            Assert.AreEqual(1, store.Saves, "a refused grant writes nothing");
        }

        [Test]
        public void ATestStoreCanStartWithEveryCharacter()
        {
            var store = MemoryProgressStore.WithEveryCharacter();
            Assert.AreEqual(0, store.Saves);
            PlayerProgress.UseStore(store);
            Assert.AreEqual(SurvivorCharacters.Count, CharacterUnlockRules.UnlockedCount(PlayerProgress.Stats));
            CollectionAssert.IsEmpty(_announced);
        }
    }
}
