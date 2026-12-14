using UnityEngine;

namespace SlopCreator.Characters
{
    /// <summary>
    /// One hair model, kept in a Resources folder (<c>Characters/Resources/SlopHair/&lt;Body&gt;/&lt;file&gt;.asset</c>, written by
    /// CharacterPipeline.BuildHair through HairModels.Index) so it can be loaded on its own. The <see cref="HairLibrary"/> names it by
    /// that path (<see cref="HairLibrary.Entry.resource"/>) instead of holding the model: loading the library, and the character
    /// database with it, loads no hairstyle, and a character's style is loaded when it is worn (<see cref="HairLibrary.Entry.Model"/>);
    /// Resources.UnloadUnusedAssets lets it go again once nobody wears it. (2026-12-04, work/hair_memory/STATUS.md: with the models
    /// referenced directly, Resources.Load of the database brought all 180 hair models in at once, 5.9 GB.)
    /// </summary>
    public class HairModel : ScriptableObject
    {
        public GameObject model;
        /// <summary>Far levels of detail of its heavy renderers (Editor/HairFarLods.cs; <see cref="HairFarLods"/>), or null.</summary>
        public TextAsset farLods;
        /// <summary>What the levels were made from (builder version + the model file's hash): made again when it changes.</summary>
        public string farStamp;
    }
}
