using System.Collections.Generic;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// The playable survivor characters, in the same order as the looks on the survivor body (SurvivorLooks), the local
    /// player's pick, and how the host hands them out.
    /// </summary>
    public static class SurvivorCharacters
    {
        public static readonly string[] Names = { "Malik (Retail)", "Malik (Shopper)", "Nia Long", "Ice Spice" };
        /// <summary>
        /// Stable ids, the same keys as the looks built by CC4Survivors. Saves (unlocks) use these, never the index, so a
        /// character added or moved later cannot hand someone else's unlock to the wrong body.
        /// </summary>
        public static readonly string[] Keys = { "MalikRetailStaff", "MalikShopper", "Nia", "IceSpice" };
        public const string PreferenceKey = "ph.survivor.character";
        public static int Count => Names.Length;
        public static int Wrap(int index) => ((index % Count) + Count) % Count;
        public static string Name(int index) => Names[Wrap(index)];
        public static string Key(int index) => Keys[Wrap(index)];
        /// <summary>The index of the character with this key, or -1.</summary>
        public static int IndexOf(string key) => key == null ? -1 : System.Array.IndexOf(Keys, key);

        /// <summary>The character this player wants to play as a guest (saved between sessions).</summary>
        public static int Preferred
        {
            get => Wrap(PlayerPrefs.GetInt(PreferenceKey, 0));
            set { PlayerPrefs.SetInt(PreferenceKey, Wrap(value)); PlayerPrefs.Save(); }
        }

        /// <summary>
        /// Hands out characters to guests listed in priority order (people in join order, then bots). Each wish
        /// (-1 = none) is granted if nobody earlier took that character; everyone else gets the first free one, so a party
        /// of up to four never doubles up.
        /// </summary>
        public static int[] Assign(IList<int> wanted)
        {
            var result = new int[wanted.Count]; var taken = new bool[Count];
            for (int i = 0; i < result.Length; i++)
            {
                result[i] = -1;
                int want = wanted[i];
                if (want >= 0 && want < Count && !taken[want]) { result[i] = want; taken[want] = true; }
            }
            for (int i = 0; i < result.Length; i++)
            {
                if (result[i] >= 0) continue;
                int free = System.Array.IndexOf(taken, false);
                result[i] = free >= 0 ? free : Wrap(i);
                if (free >= 0) taken[free] = true;
            }
            return result;
        }
    }
}
