using System;
using System.Collections.Generic;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Platform;
using UnityEngine;

namespace ProjectHollywood.Progression
{
    public interface IProgressStore
    {
        PlayerStatsData Load();
        void Save(PlayerStatsData stats);
    }

    /// <summary>
    /// Stats on this device (PlayerPrefs JSON). Unity Cloud Save can replace it once players sign in through a store
    /// account (Steam, Google Play, Apple); an anonymous Unity account is per-device too, so cloud saving adds nothing yet.
    /// </summary>
    public sealed class LocalProgressStore : IProgressStore
    {
        public const string PrefKey = "ph.progress.v1";

        // Returns the save as stored: PlayerProgress sanitizes it, and can only see that an older version needs
        // migrating (and saving) if the version number has not already been rewritten here.
        public PlayerStatsData Load()
        {
            try
            {
                string json = PlayerPrefs.GetString(PrefKey, "");
                return string.IsNullOrEmpty(json) ? new PlayerStatsData() : JsonUtility.FromJson<PlayerStatsData>(json) ?? new PlayerStatsData();
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Progress] Saved stats were unreadable; starting fresh: " + ex.Message);
                return new PlayerStatsData();
            }
        }

        public void Save(PlayerStatsData stats)
        {
            PlayerPrefs.SetString(PrefKey, JsonUtility.ToJson(stats));
            PlayerPrefs.Save();
        }
    }

    /// <summary>For tests: keeps a JSON copy, like a real store would.</summary>
    public sealed class MemoryProgressStore : IProgressStore
    {
        public string Json { get; private set; }
        public int Saves { get; private set; }
        public PlayerStatsData Load() => string.IsNullOrEmpty(Json) ? new PlayerStatsData() : JsonUtility.FromJson<PlayerStatsData>(Json);
        public void Save(PlayerStatsData stats) { Json = JsonUtility.ToJson(stats); Saves++; }

        /// <summary>A store whose player has every survivor unlocked, for tests about picking rather than unlocking.</summary>
        public static MemoryProgressStore WithEveryCharacter()
        {
            var stats = new PlayerStatsData();
            foreach (var character in CharacterUnlockRules.Characters) CharacterUnlockRules.Unlock(stats, character.Key);
            var store = new MemoryProgressStore();
            store.Save(stats); store.Saves = 0;
            return store;
        }
    }

    /// <summary>
    /// The local player's lifetime stats, achievements and unlocked characters. MatchStateNetwork hands each finished
    /// match here; unlocks go to the active store layer (PlatformServices) and to anything listening, like the unlock banner.
    /// </summary>
    public static class PlayerProgress
    {
        public static event Action<AchievementDefinition> AchievementUnlocked;
        /// <summary>A survivor became pickable: earned by a match, caught up on load, or granted by <see cref="UnlockCharacter"/>.</summary>
        public static event Action<CharacterUnlockDefinition> CharacterUnlocked;

        private static IProgressStore _store;
        private static PlayerStatsData _stats;

        private static IProgressStore Store => _store ??= new LocalProgressStore();
        public static PlayerStatsData Stats => _stats ?? LoadStats();

        /// <summary>Null puts the on-device store back.</summary>
        public static void UseStore(IProgressStore store) { _store = store; _stats = null; }

        // Statics survive entering play mode when domain reload is off.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetForPlayMode() { _store = null; _stats = null; }

        // Loading also catches up: an older save keeps the launch roster (Sanitize), and totals earned before a character
        // was added (or its goal lowered) unlock it now. Either is saved straight away so it is announced only once.
        private static PlayerStatsData LoadStats()
        {
            var stats = Store.Load() ?? new PlayerStatsData();
            bool migrated = stats.version < PlayerStatsData.CurrentVersion;
            stats.Sanitize();
            _stats = stats;
            var earned = CharacterUnlockRules.Grant(stats);
            if (migrated || earned.Count > 0) Save(stats);
            foreach (var character in earned) CharacterUnlocked?.Invoke(character);
            return stats;
        }

        private static void Save(PlayerStatsData stats)
        {
            try { Store.Save(stats); }
            catch (Exception ex) { Debug.LogWarning("[Progress] Could not save stats: " + ex.Message); }
        }

        /// <param name="withOthers">Someone else played in this match, online or on the same Wi-Fi (not solo, not only bots).</param>
        public static bool RecordMatchOnce(string resultId, MatchResultSummary match, bool withOthers)
        {
            if (!Guid.TryParseExact(resultId, "N", out _) || !ProgressionRules.CountsForProgress(match.reason)) return false;
            var stats = Stats;
            if (stats.recordedMatchResults.Contains(resultId)) return false;
            stats.recordedMatchResults.Add(resultId);
            if (stats.recordedMatchResults.Count > PlayerStatsData.MaxRecordedMatchResults) stats.recordedMatchResults.RemoveAt(0);
            RecordMatch(match, withOthers); // Save the receipt and its earned progress together.
            return true;
        }

        /// <param name="withOthers">Someone else played in this match, online or on the same Wi-Fi (not solo, not only bots).</param>
        public static IReadOnlyList<AchievementDefinition> RecordMatch(MatchResultSummary match, bool withOthers = false)
        {
            var stats = Stats;
            var unlocked = ProgressionRules.Record(stats, match, withOthers);
            var characters = CharacterUnlockRules.Grant(stats);
            Save(stats);

            // Re-send every unlock, not just new ones: a store added later (Steam) catches up on older unlocks.
            foreach (string id in stats.achievements) PlatformServices.Current.UnlockAchievement(id);
            foreach (var achievement in unlocked) AchievementUnlocked?.Invoke(achievement);
            foreach (var character in characters) CharacterUnlocked?.Invoke(character);
            return unlocked;
        }

        /// <summary>
        /// Unlocks a survivor whatever its requirement: a live event, a promo code, a store purchase or a cloud save.
        /// Saves and announces it. False when this build does not know the key, it is a starter, or it is already unlocked.
        /// </summary>
        public static bool UnlockCharacter(string key)
        {
            var stats = Stats;
            if (!CharacterUnlockRules.Unlock(stats, key)) return false;
            Save(stats);
            CharacterUnlocked?.Invoke(CharacterUnlockRules.Find(key));
            return true;
        }

        public static bool IsSurvivorUnlocked(int index) => CharacterUnlockRules.IsUnlocked(Stats, index);

        /// <summary>
        /// The survivor to ask the host for: the saved pick (SurvivorCharacters.Preferred) when it is unlocked, otherwise
        /// the first unlocked one. Every request to the host goes through this, so a locked pick is never asked for.
        /// </summary>
        public static int PlayableSurvivor => CharacterUnlockRules.Playable(Stats, SurvivorCharacters.Preferred);

        /// <summary>Browsing never saves a pick; only an explicit confirmation of an unlocked survivor does.</summary>
        public static bool SelectSurvivor(int index)
        {
            if (!IsSurvivorUnlocked(index)) return false;
            SurvivorCharacters.Preferred = index;
            return true;
        }

        /// <summary>CHANGE CHARACTER: steps the saved pick to the next unlocked survivor and returns it.</summary>
        public static int CycleSurvivor(int step = 1)
        {
            int next = CharacterUnlockRules.Next(Stats, PlayableSurvivor, step);
            SurvivorCharacters.Preferred = next;
            return next;
        }
    }
}
