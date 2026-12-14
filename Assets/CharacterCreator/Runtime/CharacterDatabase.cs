using System.Collections.Generic;
using UnityEngine;

namespace SlopCreator.Characters
{
    /// <summary>
    /// What a game needs to build a creator character at runtime: the two body prefabs and the hair library (the prefabs carry the
    /// clothing and decal libraries themselves). One asset, written by the editor (Slop Creator > Export Package / Setup This
    /// Project) to <c>Assets/CharacterCreator/Resources/SlopCharacterDatabase.asset</c>, so <see cref="SlopCharacters"/> finds it
    /// with no wiring.
    /// </summary>
    [CreateAssetMenu(menuName = "Slop Creator/Character Database", fileName = "SlopCharacterDatabase")]
    public class CharacterDatabase : ScriptableObject
    {
        public const string ResourceName = "SlopCharacterDatabase";

        public GameObject malePrefab;
        public GameObject femalePrefab;
        public HairLibrary hairLibrary;
        [Tooltip("Optional: preset files (a recipe, or {\"presets\":[...]}) a game can spawn by id, e.g. NPCs.")]
        public List<TextAsset> presetFiles = new List<TextAsset>();

        public GameObject PrefabFor(string bodyType) =>
            string.Equals(bodyType, "Female", System.StringComparison.OrdinalIgnoreCase) ? femalePrefab : malePrefab;
    }
}
