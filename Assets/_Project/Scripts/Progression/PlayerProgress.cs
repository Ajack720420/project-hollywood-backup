using System;
using System.Collections.Generic;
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

        public PlayerStatsData Load()
        {
            try
            {
                string json = PlayerPrefs.GetString(PrefKey, "");
                var stats = string.IsNullOrEmpty(json) ? new PlayerStatsData() : JsonUtility.FromJson<PlayerStatsData>(json) ?? new PlayerStatsData();
                stats.Sanitize();
                return stats;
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
    }

    /// <summary>
    /// The local player's lifetime stats and achievements. MatchStateNetwork hands each finished match here;
    /// unlocks go to the active store layer (PlatformServices) and to anything listening, like the unlock banner.
    /// </summary>
    public static class PlayerProgress
    {
        public static event Action<AchievementDefinition> AchievementUnlocked;

        private static IProgressStore _store;
        private static PlayerStatsData _stats;

        private static IProgressStore Store => _store ??= new LocalProgressStore();
        public static PlayerStatsData Stats => _stats ??= Store.Load();

        /// <summary>Null puts the on-device store back.</summary>
        public static void UseStore(IProgressStore store) { _store = store; _stats = null; }

        // Statics survive entering play mode when domain reload is off.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetForPlayMode() { _store = null; _stats = null; }

        public static IReadOnlyList<AchievementDefinition> RecordMatch(MatchResultSummary match)
        {
            var unlocked = ProgressionRules.Record(Stats, match);
            try { Store.Save(Stats); }
            catch (Exception ex) { Debug.LogWarning("[Progress] Could not save stats: " + ex.Message); }

            // Re-send every unlock, not just new ones: a store added later (Steam) catches up on older unlocks.
            foreach (string id in Stats.achievements) PlatformServices.Current.UnlockAchievement(id);
            foreach (var achievement in unlocked) AchievementUnlocked?.Invoke(achievement);
            return unlocked;
        }
    }
}
