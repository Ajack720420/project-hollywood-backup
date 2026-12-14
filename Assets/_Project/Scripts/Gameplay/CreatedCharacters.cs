using ProjectHollywood.Progression;
using SlopCreator.Characters;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// The player's own Slop Creator characters (SlopCharacters.PlayerCharacter: two slots, kept on this machine) and which one
    /// they play as. Read from disk once and again whenever one is saved, switched or deleted.
    /// </summary>
    public static class CreatedCharacters
    {
        private static CharacterRecipe[] _kept;
        private static bool _listening;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Forget() => _kept = null;

        public static int Count => SlopCharacters.PlayerSlots;

        /// <summary>The character in a slot, or null.</summary>
        public static CharacterRecipe Get(int slot)
        {
            if (!_listening) { _listening = true; SlopCharacters.PlayerCharacterChanged += Forget; }
            if (_kept == null)
            {
                _kept = new CharacterRecipe[Count];
                for (int i = 0; i < Count; i++) _kept[i] = SlopCharacters.PlayerCharacter(i);
            }
            return slot >= 0 && slot < Count ? _kept[slot] : null;
        }

        /// <summary>The slot of the created character the player plays as, or -1 for one of the survivors.</summary>
        public static int Active => Get(SlopCharacters.PlayerSlot) != null ? SlopCharacters.PlayerSlot : -1;

        public static string Name(int slot)
        {
            var recipe = Get(slot);
            return recipe == null ? "" : string.IsNullOrWhiteSpace(recipe.displayName) ? $"Character {slot + 1}" : recipe.displayName.Trim();
        }

        /// <summary>Who the player plays as a guest: their created character, or the survivor they picked.</summary>
        public static string PickName => Active >= 0 ? Name(Active) : SurvivorCharacters.Name(PlayerProgress.PlayableSurvivor);

        /// <summary>The survivor a created character borrows a voice and movement from: the player's pick if it is the same sex,
        /// else the first unlocked one that is.</summary>
        public static int BaseSurvivor(int slot)
        {
            int pick = PlayerProgress.PlayableSurvivor;
            var recipe = Get(slot);
            if (recipe == null) return pick;
            bool male = recipe.bodyType != "Female";
            if (IsMale(pick) == male) return pick;
            for (int i = 0; i < SurvivorCharacters.Count; i++)
                if (IsMale(i) == male && PlayerProgress.IsSurvivorUnlocked(i)) return i;
            return pick;
        }

        private static bool IsMale(int survivor) => SurvivorCharacters.Key(survivor) switch
        {
            "MalikRetailStaff" => true, "Andre_Kincaid_OutfitV2" => true, "Darius_Cole_OutfitV2" => true, "Party_Guest_White_Chad_12" => true,
            _ => false,
        };
    }
}
