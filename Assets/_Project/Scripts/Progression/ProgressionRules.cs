using System;
using System.Collections.Generic;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using Unity.Netcode;

namespace ProjectHollywood.Progression
{
    /// <summary>One player's part of a finished match. The host builds it from its own counts and sends it only to that player.</summary>
    public struct MatchResultSummary : INetworkSerializable
    {
        public PlayerRole role;
        public MatchWinReason reason;
        public bool alive, escaped;
        public int leaks, stuns, guests, guestsSigned;
        /// <summary>This player's secret Diddy's Dare and whether the host judged it pulled off.</summary>
        public DiddyDare dare;
        public bool dareDone;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref role);
            serializer.SerializeValue(ref reason);
            serializer.SerializeValue(ref alive);
            serializer.SerializeValue(ref escaped);
            serializer.SerializeValue(ref leaks);
            serializer.SerializeValue(ref stuns);
            serializer.SerializeValue(ref guests);
            serializer.SerializeValue(ref guestsSigned);
            serializer.SerializeValue(ref dare);
            serializer.SerializeValue(ref dareDone);
        }
    }

    /// <summary>Lifetime totals for this player. Public fields only, so JsonUtility can store it.</summary>
    [Serializable]
    public sealed class PlayerStatsData
    {
        /// <summary>2 added character unlocks (characters, matchesWithOthers).</summary>
        public const int CurrentVersion = 2;
        public int version = CurrentVersion;
        public int matchesPlayed, guestMatches, hunterMatches, guestWins, hunterWins;
        public int escapes, stillStanding, receiptsLeaked, hunterStuns, guestsSigned, cleanSweeps;
        public int daresCompleted;
        /// <summary>Finished matches with at least one other person in them, online or on the same Wi-Fi (not solo, not bots only).</summary>
        public int matchesWithOthers;
        public List<string> achievements = new List<string>();
        /// <summary>Unlocked survivor characters, by key (CharacterUnlockRules). Starters are always playable and need no entry.</summary>
        public List<string> characters = new List<string>();
        // A result may be resent after a disconnect. Keep a bounded receipt history in the same save as the stats.
        public List<string> recordedMatchResults = new List<string>();
        public const int MaxRecordedMatchResults = 64;

        public bool Has(string id) => achievements != null && achievements.Contains(id);
        public bool HasCharacter(string key) => characters != null && characters.Contains(key);

        /// <summary>
        /// Hand-edited or corrupt saves cannot go negative or keep achievement ids this build does not know. Character keys
        /// from a newer build are kept (just not shown), so playing an older build never deletes an unlock.
        /// </summary>
        public void Sanitize()
        {
            // Every survivor was free before unlocks existed: those players keep the whole launch roster.
            bool savedBeforeUnlocks = version < 2;
            version = CurrentVersion;
            matchesPlayed = Math.Max(0, matchesPlayed); guestMatches = Math.Max(0, guestMatches); hunterMatches = Math.Max(0, hunterMatches);
            guestWins = Math.Max(0, guestWins); hunterWins = Math.Max(0, hunterWins); escapes = Math.Max(0, escapes);
            stillStanding = Math.Max(0, stillStanding); receiptsLeaked = Math.Max(0, receiptsLeaked); hunterStuns = Math.Max(0, hunterStuns);
            guestsSigned = Math.Max(0, guestsSigned); cleanSweeps = Math.Max(0, cleanSweeps); daresCompleted = Math.Max(0, daresCompleted);
            matchesWithOthers = Math.Max(0, matchesWithOthers);
            var known = new List<string>();
            if (achievements != null)
                foreach (string id in achievements)
                    if (ProgressionRules.Find(id) != null && !known.Contains(id)) known.Add(id);
            achievements = known;

            var owned = new List<string>();
            if (savedBeforeUnlocks) owned.AddRange(CharacterUnlockRules.LaunchRoster);
            if (characters != null)
                foreach (string key in characters)
                    if (owned.Count < CharacterUnlockRules.MaxSavedUnlocks && CharacterUnlockRules.IsWellFormedKey(key) && !owned.Contains(key))
                        owned.Add(key);
            characters = owned;
            var results = new List<string>();
            if (recordedMatchResults != null)
                foreach (string id in recordedMatchResults)
                    if (Guid.TryParseExact(id, "N", out _) && !results.Contains(id)) results.Add(id);
            if (results.Count > MaxRecordedMatchResults) results.RemoveRange(0, results.Count - MaxRecordedMatchResults);
            recordedMatchResults = results;
        }
    }

    public sealed class AchievementDefinition
    {
        private readonly Func<PlayerStatsData, int> _count;

        public AchievementDefinition(string id, string title, string description, int goal, Func<PlayerStatsData, int> count)
        {
            Id = id; Title = title; Description = description; Goal = goal; _count = count;
        }

        /// <summary>Store API-name style (letters, digits, underscores), so Steam and the mobile stores can use it as-is.</summary>
        public string Id { get; }
        public string Title { get; }
        public string Description { get; }
        public int Goal { get; }

        public int Progress(PlayerStatsData stats) => Math.Min(Goal, Math.Max(0, _count(stats)));
        public bool IsMet(PlayerStatsData stats) => _count(stats) >= Goal;
    }

    /// <summary>
    /// What a finished match adds to a player's totals, and which achievements those totals unlock. Achievements
    /// only read lifetime totals, so the same rules can later run on cloud-saved stats from any device.
    /// </summary>
    public static class ProgressionRules
    {
        /// <summary>Caps what one match can add, so a bad packet or a broken mode cannot hand out a milestone.</summary>
        public const int MaxCountPerMatch = 100;

        public static readonly IReadOnlyList<AchievementDefinition> Achievements = new[]
        {
            new AchievementDefinition("FIRST_MATCH", "Plus One", "Finish your first match.", 1, s => s.matchesPlayed),
            new AchievementDefinition("FIRST_ESCAPE", "Out the Back Door", "Escape the party as a guest.", 1, s => s.escapes),
            new AchievementDefinition("FIRST_LEAK", "Whistleblower", "Upload a photo of the evidence.", 1, s => s.receiptsLeaked),
            new AchievementDefinition("FIRST_STUN", "Not Today", "Stun the hunter.", 1, s => s.hunterStuns),
            new AchievementDefinition("STILL_STANDING", "Still Standing", "Be alive as a guest when a match ends.", 1, s => s.stillStanding),
            new AchievementDefinition("FIRST_HUNT", "Host With the Most", "Win a match as the hunter.", 1, s => s.hunterWins),
            new AchievementDefinition("CLEAN_SWEEP", "Nobody Leaves", "As the hunter, sign all 3+ guests in a match.", 1, s => s.cleanSweeps),
            new AchievementDefinition("LEAKS_25", "Investigative Journalist", "Upload 25 photos of the evidence.", 25, s => s.receiptsLeaked),
            new AchievementDefinition("STUNS_25", "Stuntman", "Stun the hunter 25 times.", 25, s => s.hunterStuns),
            new AchievementDefinition("GUEST_WINS_10", "Guest List Regular", "Win 10 matches as a guest.", 10, s => s.guestWins),
            new AchievementDefinition("SIGNED_50", "Contract Season", "Sign 50 guests as the hunter.", 50, s => s.guestsSigned),
            new AchievementDefinition("MATCHES_50", "Party Animal", "Finish 50 matches.", 50, s => s.matchesPlayed),
            new AchievementDefinition("FIRST_DARE", "I Dare You", "Pull off one of Diddy's Dares.", 1, s => s.daresCompleted),
            new AchievementDefinition("DARES_10", "Daredevil", "Pull off 10 of Diddy's Dares.", 10, s => s.daresCompleted),
        };

        public static AchievementDefinition Find(string id)
        {
            foreach (var achievement in Achievements) if (achievement.Id == id) return achievement;
            return null;
        }

        /// <summary>A match the host ended early gives nobody a win, a loss or a count.</summary>
        public static bool CountsForProgress(MatchWinReason reason) =>
            reason == MatchWinReason.HunterEliminatedAll || reason == MatchWinReason.SurvivorsOutlastedTimer
            || reason == MatchWinReason.SurvivorsEscaped || reason == MatchWinReason.PartyNeverEnds;

        public static bool GuestsWon(MatchWinReason reason) =>
            reason == MatchWinReason.SurvivorsEscaped || reason == MatchWinReason.SurvivorsOutlastedTimer;

        public static bool Won(PlayerRole role, MatchWinReason reason) =>
            role == PlayerRole.Survivor ? GuestsWon(reason) : role == PlayerRole.Hunter && CountsForProgress(reason) && !GuestsWon(reason);

        public static bool IsCleanSweep(MatchResultSummary match) =>
            match.role == PlayerRole.Hunter && match.guests >= 3 && match.guestsSigned >= match.guests;

        /// <summary>
        /// Adds the match to the totals. Returns the achievements it newly unlocked (already added to the totals).
        /// <paramref name="withOthers"/>: someone else was in the match (online or same Wi-Fi), not solo or bots only.
        /// </summary>
        public static List<AchievementDefinition> Record(PlayerStatsData stats, MatchResultSummary match, bool withOthers = false)
        {
            var unlocked = new List<AchievementDefinition>();
            // Spectators (late joiners) watched rather than played.
            if (stats == null || !CountsForProgress(match.reason) || (match.role != PlayerRole.Survivor && match.role != PlayerRole.Hunter))
                return unlocked;

            stats.Sanitize();
            stats.matchesPlayed++;
            if (withOthers) stats.matchesWithOthers++;
            if (match.dareDone && match.dare != DiddyDare.None) stats.daresCompleted++;
            bool won = Won(match.role, match.reason);
            if (match.role == PlayerRole.Survivor)
            {
                stats.guestMatches++;
                if (won) stats.guestWins++;
                if (match.escaped) stats.escapes++;
                else if (match.alive) stats.stillStanding++;
                stats.receiptsLeaked += Clamp(match.leaks);
                stats.hunterStuns += Clamp(match.stuns);
            }
            else
            {
                stats.hunterMatches++;
                if (won) stats.hunterWins++;
                stats.guestsSigned += Clamp(match.guestsSigned);
                if (IsCleanSweep(match)) stats.cleanSweeps++;
            }

            foreach (var achievement in Achievements)
            {
                if (stats.Has(achievement.Id) || !achievement.IsMet(stats)) continue;
                stats.achievements.Add(achievement.Id);
                unlocked.Add(achievement);
            }
            return unlocked;
        }

        private static int Clamp(int count) => Math.Max(0, Math.Min(count, MaxCountPerMatch));
    }
}
