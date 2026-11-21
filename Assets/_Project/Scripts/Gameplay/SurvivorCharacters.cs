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
        public static readonly string[] Names = {
            "Malik (Retail)", "Nia Long", "Ice Spice", "Aubree", "Imani (Club)", "Madison", "Sora",
            "Andre Kincaid", "Darius Cole", "Sanaa Robinson", "Party Guest 12", "Party Guest 09", "Maya Brooks"
        };
        /// <summary>
        /// Stable ids, the same keys as the looks built by CC4Survivors. Saves (unlocks) use these, never the index, so a
        /// character added or moved later cannot hand someone else's unlock to the wrong body.
        /// </summary>
        public static readonly string[] Keys = {
            "MalikRetailStaff", "Nia", "IceSpice", "Aubs", "ImaniClubDancer", "MadisonClubDancerV1", "SoraClubDancerV2",
            "Andre_Kincaid_OutfitV2", "Darius_Cole_OutfitV2", "Party_Guest_Glam", "Party_Guest_White_Chad_12",
            "Party_Guest_White_Glam_09", "Maya_Brooks"
        };
        // Indices written by the previous 32-look roster, including a sensible replacement for each retired look.
        private static readonly int[] PreviousRosterMigration = {
            0, 1, 2, 3, 8, 4, 4, 5, 5, 4, 4, 6, 7, 8, 9, 12,
            9, 12, 12, 12, 9, 9, 9, 12, 6, 9, 8, 8, 3, 10, 11, 12
        };
        public const string PreferenceKey = "ph.survivor.character";
        public const string PreferenceRosterVersionKey = "ph.survivor.character.rosterVersion";
        public static int Count => Names.Length;
        public static int Wrap(int index) => ((index % Count) + Count) % Count;
        public static string Name(int index) => Names[Wrap(index)];
        public static string Key(int index) => Keys[Wrap(index)];
        /// <summary>The index of the character with this key, or -1.</summary>
        public static int IndexOf(string key) => key == null ? -1 : System.Array.IndexOf(Keys, key);

        /// <summary>The character this player wants to play as a guest (saved between sessions).</summary>
        public static int Preferred
        {
            get
            {
                int version = PlayerPrefs.GetInt(PreferenceRosterVersionKey, 0);
                if (version < 2)
                {
                    if (PlayerPrefs.HasKey(PreferenceKey))
                    {
                        int old = PlayerPrefs.GetInt(PreferenceKey, 0);
                        if (version < 1) { old = ((old % 4) + 4) % 4; old = old < 2 ? 0 : old - 1; }
                        old = ((old % PreviousRosterMigration.Length) + PreviousRosterMigration.Length) % PreviousRosterMigration.Length;
                        PlayerPrefs.SetInt(PreferenceKey, PreviousRosterMigration[old]);
                    }
                    PlayerPrefs.SetInt(PreferenceRosterVersionKey, 2); PlayerPrefs.Save();
                }
                return Wrap(PlayerPrefs.GetInt(PreferenceKey, 0));
            }
            set { PlayerPrefs.SetInt(PreferenceRosterVersionKey, 2); PlayerPrefs.SetInt(PreferenceKey, Wrap(value)); PlayerPrefs.Save(); }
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
