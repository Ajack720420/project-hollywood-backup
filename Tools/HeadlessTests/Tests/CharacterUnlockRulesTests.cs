using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Platform;
using ProjectHollywood.Progression;
using UnityEngine;

namespace ProjectHollywood.Headless.Tests
{
    public class CharacterUnlockRulesTests
    {
        [SetUp]
        public void SetUp()
        {
            PlayerPrefs.DeleteKey(SurvivorCharacters.PreferenceKey);
            PlayerPrefs.DeleteKey(SurvivorCharacters.PreferenceRosterVersionKey);
            PlatformServices.Install(new PcPlatformServices(_ => { }));
            PlayerProgress.UseStore(new MemoryProgressStore());
        }

        [TearDown]
        public void TearDown()
        {
            PlayerProgress.UseStore(null);
            PlatformServices.Install(null);
            PlayerPrefs.DeleteKey(SurvivorCharacters.PreferenceKey);
            PlayerPrefs.DeleteKey(SurvivorCharacters.PreferenceRosterVersionKey);
            PlayerPrefs.DeleteKey(LocalProgressStore.PrefKey);
        }

        [Test]
        public void AllRosterEntriesAreUniqueAndFreeFromTheStart()
        {
            Assert.AreEqual(13, SurvivorCharacters.Count);
            Assert.AreEqual(SurvivorCharacters.Count, SurvivorCharacters.Keys.Length);
            CollectionAssert.AllItemsAreUnique(SurvivorCharacters.Keys);
            CollectionAssert.AreEqual(SurvivorCharacters.Keys, CharacterUnlockRules.Characters.Select(c => c.Key));
            Assert.IsFalse(SurvivorCharacters.Keys.Contains("MalikShopper"));
            Assert.AreEqual("Sanaa Robinson", SurvivorCharacters.Name(SurvivorCharacters.IndexOf("Party_Guest_Glam")));
            foreach (var character in CharacterUnlockRules.Characters)
            {
                Assert.IsTrue(character.Starter, character.Key);
                Assert.IsTrue(CharacterUnlockRules.IsWellFormedKey(character.Key), character.Key);
                Assert.IsTrue(CharacterUnlockRules.IsUnlocked(new PlayerStatsData(), character.Index), character.Key);
            }
            Assert.AreEqual(SurvivorCharacters.Count, CharacterUnlockRules.UnlockedCount(new PlayerStatsData()));
            Assert.IsFalse(CharacterUnlockRules.IsUnlocked(null, -1));
            Assert.IsFalse(CharacterUnlockRules.IsUnlocked(null, SurvivorCharacters.Count));
            Assert.IsNull(CharacterUnlockRules.NextToUnlock(new PlayerStatsData()));
        }

        [TestCase(0, 0)]
        [TestCase(1, 0)]
        [TestCase(2, 1)]
        [TestCase(3, 2)]
        public void OldSavedChoicesMigrateToTheSameCharacter(int oldIndex, int expected)
        {
            PlayerPrefs.DeleteKey(SurvivorCharacters.PreferenceRosterVersionKey);
            PlayerPrefs.SetInt(SurvivorCharacters.PreferenceKey, oldIndex);
            Assert.AreEqual(expected, SurvivorCharacters.Preferred);
            Assert.AreEqual(2, PlayerPrefs.GetInt(SurvivorCharacters.PreferenceRosterVersionKey));
            Assert.AreEqual(expected, PlayerPrefs.GetInt(SurvivorCharacters.PreferenceKey));
        }

        [TestCase(13, "Darius_Cole_OutfitV2")]
        [TestCase(31, "Maya_Brooks")]
        [TestCase(11, "SoraClubDancerV2")]
        [TestCase(6, "ImaniClubDancer")]
        [TestCase(28, "Aubs")]
        public void PreviousRosterChoicesMigrate(int oldIndex, string expectedKey)
        {
            PlayerPrefs.SetInt(SurvivorCharacters.PreferenceRosterVersionKey, 1);
            PlayerPrefs.SetInt(SurvivorCharacters.PreferenceKey, oldIndex);
            Assert.AreEqual(expectedKey, SurvivorCharacters.Key(SurvivorCharacters.Preferred));
            Assert.AreEqual(2, PlayerPrefs.GetInt(SurvivorCharacters.PreferenceRosterVersionKey));
        }

        [Test]
        public void NewChoicesPersistAndAreNotMigratedAgain()
        {
            SurvivorCharacters.Preferred = SurvivorCharacters.IndexOf("Maya_Brooks");
            Assert.AreEqual(SurvivorCharacters.IndexOf("Maya_Brooks"), SurvivorCharacters.Preferred);
            Assert.IsTrue(PlayerProgress.SelectSurvivor(SurvivorCharacters.IndexOf("Party_Guest_White_Chad_12")));
            Assert.AreEqual(SurvivorCharacters.IndexOf("Party_Guest_White_Chad_12"), SurvivorCharacters.Preferred);
            Assert.IsFalse(PlayerProgress.SelectSurvivor(-1));
            Assert.IsFalse(PlayerProgress.SelectSurvivor(SurvivorCharacters.Count));
        }

        [Test]
        public void CyclingAndAssignmentUseTheFullRoster()
        {
            var stats = new PlayerStatsData();
            Assert.AreEqual(0, CharacterUnlockRules.Next(stats, SurvivorCharacters.Count - 1));
            Assert.AreEqual(SurvivorCharacters.Count - 1, CharacterUnlockRules.Next(stats, 0, -1));
            int last = SurvivorCharacters.Count - 1;
            CollectionAssert.AreEqual(new[] { last, 0, 1, 2 }, SurvivorCharacters.Assign(new[] { last, last, -1, -1 }));
        }

        [Test]
        public void OlderProgressAndUnknownKeysRemainIntact()
        {
            var stats = JsonUtility.FromJson<PlayerStatsData>("{\"version\":1,\"matchesPlayed\":1,\"achievements\":[\"FIRST_MATCH\"]}");
            stats.Sanitize();
            CollectionAssert.IsSubsetOf(CharacterUnlockRules.LaunchRoster, stats.characters);
            CollectionAssert.Contains(stats.achievements, "FIRST_MATCH");
            Assert.AreEqual(SurvivorCharacters.Count, CharacterUnlockRules.UnlockedCount(stats));
            stats.characters.Add("FutureCharacter"); stats.characters.Add("<bad>"); stats.Sanitize();
            CollectionAssert.Contains(stats.characters, "FutureCharacter");
            CollectionAssert.DoesNotContain(stats.characters, "<bad>");
        }

        [Test]
        public void FreeCharactersDoNotGenerateUnlockEventsOrExtraSaves()
        {
            var store = new MemoryProgressStore(); PlayerProgress.UseStore(store);
            Assert.IsFalse(PlayerProgress.UnlockCharacter("Nia"));
            Assert.IsFalse(PlayerProgress.UnlockCharacter("Unknown"));
            Assert.AreEqual(0, store.Saves);
            Assert.AreEqual(SurvivorCharacters.Count, CharacterUnlockRules.UnlockedCount(PlayerProgress.Stats));
        }

        [Test]
        public void AGoalBasedDefinitionStillTracksProgressForFutureCharacters()
        {
            var definition = new CharacterUnlockDefinition("FutureCharacter", "Finish 3 matches.", 3, s => s.matchesPlayed);
            var stats = new PlayerStatsData { matchesPlayed = 2 };
            Assert.IsFalse(definition.Starter);
            Assert.IsFalse(definition.IsMet(stats));
            Assert.AreEqual("Finish 3 matches. (2/3)", CharacterUnlockRules.RequirementWithProgress(definition, stats));
            stats.matchesPlayed = 3;
            Assert.IsTrue(definition.IsMet(stats));
        }
    }
}
