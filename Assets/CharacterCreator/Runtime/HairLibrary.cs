using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SlopCreator.Characters
{
    /// <summary>Hairstyle meshes per body type (filled in by the pipeline from Characters/&lt;Body&gt;/Hair/*.fbx
    /// and the styles.json written next to them by make_hair.py). Volumetric beards (Hair/beard_&lt;style&gt;.fbx)
    /// are kept in their own list: they are facial hair, never a scalp style.
    /// The library holds no model, only where each one is (<see cref="Entry.resource"/>, a <see cref="HairModel"/> in a Resources
    /// folder): a game loads the library with the character database, and with direct references that loaded every hairstyle at once
    /// (5.9 GB, 2026-12-04). List styles with <see cref="Entry.HasModel"/>; <see cref="Entry.Model"/> loads one.</summary>
    [CreateAssetMenu(menuName = "Slop Creator/Hair Library")]
    public class HairLibrary : ScriptableObject
    {
        /// <summary>The Resources folder of the hair models (Characters/Resources/SlopHair/&lt;Body&gt;/&lt;file&gt;.asset).</summary>
        public const string ResourceFolder = "SlopHair";

        [Serializable]
        public class Entry
        {
            public string style;
            public string label;
            public string bodyType;
            [Tooltip("Where the model is: the Resources path of its HairModel (\"SlopHair/<Body>/<file>\"), loaded when a character wears " +
                     "the style. A path, not a reference: everything the library references is loaded with it (and with the character database)")]
            public string resource = "";
            [Tooltip("How much of the painted scalp hair shows under this style (cornrows: scalp between the rows)")]
            [Range(0, 1)] public float paintedDensity = 1f;
            [Tooltip("Long hanging styles (HairDrapes): how this model wears the hair (front, back, left, right). Empty = not draped")]
            public string drape = "";
            [Tooltip("Default entries: every drape the style can be worn in on this body (its own first; 'right' may be the mirrored 'left')")]
            public List<string> drapes = new List<string>();

            /// <summary>The style has a model (nothing is loaded to tell): what listings and "is it a mesh style" checks use.</summary>
            public bool HasModel => !string.IsNullOrEmpty(resource);

            /// <summary>The model, loaded now if it isn't yet (null when it is missing). Every call on a new style costs that style's
            /// memory (10-125 MB) until no character wears it and unused assets are unloaded: never call it just to list styles.</summary>
            public GameObject Model => LoadModel(resource);
        }

        /// <summary>The model a <see cref="HairModel"/> at this Resources path holds (Resources.Load: cheap once it is loaded).</summary>
        public static GameObject LoadModel(string resource)
        {
            if (string.IsNullOrEmpty(resource)) return null;
            var holder = Resources.Load<HairModel>(resource);
            if (holder == null) return null;
            HairFarLods.Register(holder.model, holder.farLods); // the far levels of its meshes (FarShapes)
            return holder.model;
        }

        /// <summary>One model per style and body: the style worn its default way (styles.json "drape"). The other drapes are in
        /// <see cref="drapeVariants"/>, so everything that lists styles sees each style once.</summary>
        public List<Entry> entries = new List<Entry>();

        [Tooltip("The same styles worn another way (Hair/<style>__<drape>.fbx, hair_drape.py): looked up by HairDrapes.Resolve")]
        public List<Entry> drapeVariants = new List<Entry>();

        /// <summary>The model of a style worn in a drape other than its default, or null.</summary>
        public Entry FindDrape(string style, string bodyType, string drape) =>
            string.IsNullOrEmpty(drape) || drapeVariants == null
                ? null
                : drapeVariants.FirstOrDefault(e => e.style == style && e.bodyType == bodyType && e.drape == drape);

        [Tooltip("Volumetric beard models: style = file name without 'beard_' (full, goatee, chinstrap), " +
                 "matching CharacterRecipe.beard.style (BeardStyles)")]
        public List<Entry> beards = new List<Entry>();

        [Serializable]
        public class Thumbnail
        {
            public string kind; // "hair" | "beard"
            public string bodyType;
            public string style;
            public Texture2D image;
        }

        [Tooltip("Pictures of the styles for the creator's buttons (StyleThumbnails)")]
        public List<Thumbnail> thumbnails = new List<Thumbnail>();

        public Texture2D FindThumbnail(string kind, string style, string bodyType) =>
            thumbnails?.FirstOrDefault(t => t.kind == kind && t.style == style && t.bodyType == bodyType)?.image;

        public Entry FindEntry(string style, string bodyType) =>
            entries.FirstOrDefault(e => e.style == style && e.bodyType == bodyType);

        /// <summary>The style's model on this body, loaded (see <see cref="Entry.Model"/>).</summary>
        public GameObject Find(string style, string bodyType) => FindEntry(style, bodyType)?.Model;

        public IEnumerable<string> Styles => entries.Select(e => e.style).Distinct();

        public Entry FindBeard(string style, string bodyType) =>
            string.IsNullOrEmpty(style) || beards == null
                ? null
                : beards.FirstOrDefault(e => e.style == style && e.bodyType == bodyType);

        public IEnumerable<string> BeardModelStyles => (beards ?? new List<Entry>()).Select(e => e.style).Distinct();
    }
}
