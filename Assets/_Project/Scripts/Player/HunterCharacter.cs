using System.Linq;
using SlopCreator.Characters;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectHollywood.Player
{
    /// <summary>
    /// Diddy, made in the character creator (Resources/HunterCharacter.json, a CharacterRecipe) and drawn in place of his old body by
    /// CreatorSurvivor: the old skeleton keeps doing everything (clips, axe, ragdoll, held guests), only its mesh is hidden.
    /// With no recipe, or on a machine without a screen, the old body stays.
    /// </summary>
    public static class HunterCharacter
    {
        private static CharacterRecipe _recipe;
        private static bool _looked;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Forget() { _recipe = null; _looked = false; }

        public static CharacterRecipe Recipe
        {
            get
            {
                if (_looked) return _recipe;
                _looked = true;
                var asset = Resources.Load<TextAsset>("HunterCharacter");
                try { _recipe = asset ? SlopCharacters.Parse(asset.text).FirstOrDefault() : null; }
                catch (System.Exception e) { Debug.LogWarning("[HunterCharacter] the recipe can't be read, keeping the old body: " + e.Message); }
                return _recipe;
            }
        }

        /// <summary>Draws him over this hunter body (the GameObject with Diddy's skinned mesh). Null = the old body is still shown.</summary>
        public static CreatorSurvivor Dress(GameObject visual)
        {
            if (!visual || !Application.isPlaying || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return null;
            var worn = CreatorSurvivor.On(visual);
            if (worn) return worn;
            var body = visual.GetComponent<SkinnedMeshRenderer>();
            if (!body) return null;
            CreatorSurvivor drawn = null;
            try { if (Recipe != null) drawn = CreatorSurvivor.Wear(visual, Recipe); }
            catch (System.Exception e) { Debug.LogException(e, visual); }
            if (!drawn) body.enabled = true;   // (this may be a copy of a body that was hidden)
            return drawn;
        }
    }
}
