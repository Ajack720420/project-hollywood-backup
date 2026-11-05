using System;
using System.Collections.Generic;
using ProjectHollywood.Gameplay;

namespace ProjectHollywood.Progression
{
    /// <summary>
    /// One playable survivor and what it takes to play as them. A goal of 0 is a starter everyone has. Otherwise the
    /// character unlocks the first time <c>count</c> of the player's lifetime totals reaches the goal, and stays unlocked.
    /// </summary>
    public sealed class CharacterUnlockDefinition
    {
        private readonly Func<PlayerStatsData, int> _count;

        public CharacterUnlockDefinition(string key, string requirement, int goal, Func<PlayerStatsData, int> count)
        {
            Key = key; Requirement = requirement; Goal = Math.Max(0, goal); _count = count;
        }

        /// <summary>The character's key in SurvivorCharacters.Keys (and CC4Survivors), which saves store.</summary>
        public string Key { get; }
        /// <summary>What to do, as the menus show it: "Finish 3 matches."</summary>
        public string Requirement { get; }
        public int Goal { get; }
        public bool Starter => Goal == 0 || _count == null;
        public int Index => SurvivorCharacters.IndexOf(Key);
        public string Name => Index >= 0 ? SurvivorCharacters.Name(Index) : Key;

        public int Progress(PlayerStatsData stats) => Starter || stats == null ? Goal : Math.Min(Goal, Math.Max(0, _count(stats)));
        public bool IsMet(PlayerStatsData stats) => Starter || stats != null && _count(stats) >= Goal;
    }

    /// <summary>
    /// Which survivors a player may pick. Unlocks are saved by key with the player's stats (PlayerStatsData.characters),
    /// so they survive a goal being raised later and can also come from outside the rules (an event, a code, a store
    /// purchase) through <see cref="Unlock"/>. Everyone in a match sees every character: the bodies ship with the game and
    /// the look is replicated, so only the choosing is gated, on the player's own device. The host still hands a free
    /// character to a guest whose pick was taken, owned or not, so a full lobby never doubles up (a loan for that match).
    /// </summary>
    public static class CharacterUnlockRules
    {
        /// <summary>
        /// The four survivors the game had before unlocks existed. A save from then (version 1) keeps all of them, so
        /// nobody loses a character they were already playing (PlayerStatsData.Sanitize).
        /// </summary>
        public static readonly string[] LaunchRoster = { "MalikRetailStaff", "MalikShopper", "Nia", "IceSpice" };

        /// <summary>Unlocks a save will keep, including ones from newer builds this one does not know.</summary>
        public const int MaxSavedUnlocks = 256;

        /// <summary>
        /// Every survivor, in SurvivorCharacters order. A new character needs its look on the survivor body
        /// (CC4Survivors), its key and name in SurvivorCharacters, and one line here.
        /// </summary>
        public static readonly IReadOnlyList<CharacterUnlockDefinition> Characters = new[]
        {
            Starter("MalikRetailStaff"),
            Starter("MalikShopper"),
            new CharacterUnlockDefinition("Nia", "Finish 3 matches.", 3, s => s.matchesPlayed),
            new CharacterUnlockDefinition("IceSpice", "Finish 3 matches with other people, online or on the same Wi-Fi.", 3, s => s.matchesWithOthers),
        };

        private static CharacterUnlockDefinition Starter(string key) => new CharacterUnlockDefinition(key, "Free from the start.", 0, null);

        public static CharacterUnlockDefinition Find(string key)
        {
            foreach (var character in Characters) if (character.Key == key) return character;
            return null;
        }

        /// <summary>The unlock for a SurvivorCharacters index, or null if that character has no line here yet.</summary>
        public static CharacterUnlockDefinition ForIndex(int index) =>
            index >= 0 && index < SurvivorCharacters.Count ? Find(SurvivorCharacters.Key(index)) : null;

        /// <summary>
        /// Whether this player may pick the character. A character without an unlock line is free, so a body added
        /// without one never leaves anybody stuck; a test checks every character has one.
        /// </summary>
        public static bool IsUnlocked(PlayerStatsData stats, int index)
        {
            if (index < 0 || index >= SurvivorCharacters.Count) return false;
            var character = ForIndex(index);
            return character == null || character.Starter || stats != null && stats.HasCharacter(character.Key);
        }

        public static int UnlockedCount(PlayerStatsData stats)
        {
            int count = 0;
            for (int i = 0; i < SurvivorCharacters.Count; i++) if (IsUnlocked(stats, i)) count++;
            return count;
        }

        /// <summary>Adds every character the totals now earn. Returns the ones this call unlocked (already saved in stats).</summary>
        public static List<CharacterUnlockDefinition> Grant(PlayerStatsData stats)
        {
            var unlocked = new List<CharacterUnlockDefinition>();
            if (stats == null) return unlocked;
            stats.characters ??= new List<string>();
            foreach (var character in Characters)
            {
                if (character.Starter || stats.HasCharacter(character.Key) || !character.IsMet(stats)) continue;
                stats.characters.Add(character.Key);
                unlocked.Add(character);
            }
            return unlocked;
        }

        /// <summary>
        /// Unlocks one character whatever its requirement (an event, a code, a purchase). False if this build does not
        /// know the key, it is a starter, or the player already has it.
        /// </summary>
        public static bool Unlock(PlayerStatsData stats, string key)
        {
            var character = Find(key);
            if (stats == null || character == null || character.Starter || stats.HasCharacter(key)) return false;
            stats.characters ??= new List<string>();
            stats.characters.Add(key);
            return true;
        }

        /// <summary>
        /// The character to ask the host for: the saved pick if it is unlocked, else the first one that is. A pick saved
        /// before it was locked (or copied from another device) falls back here instead of being played.
        /// </summary>
        public static int Playable(PlayerStatsData stats, int preferred)
        {
            int count = SurvivorCharacters.Count;
            if (count == 0) return 0;
            if (IsUnlocked(stats, preferred)) return preferred;
            for (int i = 0; i < count; i++) if (IsUnlocked(stats, i)) return i;
            return 0;
        }

        /// <summary>The next unlocked character after <paramref name="current"/>, stepping by +1 or -1 and wrapping.</summary>
        public static int Next(PlayerStatsData stats, int current, int step = 1)
        {
            int count = SurvivorCharacters.Count;
            if (count == 0) return 0;
            step = step < 0 ? -1 : 1;
            int start = current < 0 || current >= count ? 0 : current;
            for (int i = 1; i <= count; i++)
            {
                int candidate = ((start + step * i) % count + count) % count;
                if (IsUnlocked(stats, candidate)) return candidate;
            }
            return Playable(stats, start);
        }

        /// <summary>
        /// The locked character closest to unlocking (largest share of its goal done; earliest in the list on a tie), for
        /// the "next unlock" hint. Null when everything is unlocked.
        /// </summary>
        public static CharacterUnlockDefinition NextToUnlock(PlayerStatsData stats)
        {
            CharacterUnlockDefinition best = null; double bestShare = -1;
            foreach (var character in Characters)
            {
                if (character.Index < 0 || IsUnlocked(stats, character.Index)) continue;
                double share = (double)character.Progress(stats) / Math.Max(1, character.Goal);
                if (share > bestShare) { best = character; bestShare = share; }
            }
            return best;
        }

        /// <summary>"Finish 3 matches. (1/3)" for a locked character; just the requirement for a goal of one.</summary>
        public static string RequirementWithProgress(CharacterUnlockDefinition character, PlayerStatsData stats)
        {
            if (character == null) return "";
            return character.Goal > 1 ? $"{character.Requirement} ({character.Progress(stats)}/{character.Goal})" : character.Requirement;
        }

        /// <summary>Letters, digits and underscores, like the keys and the store API names: anything else is not a key.</summary>
        public static bool IsWellFormedKey(string key)
        {
            if (string.IsNullOrEmpty(key) || key.Length > 64) return false;
            foreach (char c in key)
                if (!(c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z' || c >= '0' && c <= '9' || c == '_')) return false;
            return true;
        }
    }
}
