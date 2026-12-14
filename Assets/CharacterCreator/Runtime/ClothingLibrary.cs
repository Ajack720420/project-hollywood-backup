using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SlopCreator.Characters
{
    /// <summary>One piece per slot. Eyewear, Neck, Ears and Wrist were split off Accessory (2026-11-26) so glasses, a chain, earrings and
    /// a watch can be worn together; new slots go at the end (the values are serialized).</summary>
    /// Rings and Hands (gloves) came on 2026-11-27, appended so saved slot numbers keep their meaning.
    public enum ClothingSlot { Top, Outerwear, Bottom, Footwear, Headwear, Accessory, Eyewear, Neck, Ears, Wrist, Rings, Hands, Bracelet }

    /// <summary>Every piece of clothing the game knows (built by ArtLibraries.BuildClothing from the wardrobe blueprint). A piece is worn
    /// only once it has a model for the body: Characters/&lt;Body&gt;/Clothing/&lt;id&gt;.fbx (other cuts &lt;id&gt;__&lt;fit&gt;.fbx), skinned to
    /// the same skeleton like the hair.
    /// The library holds no model, only where each one is (a <see cref="ClothingModel"/> in a Resources folder,
    /// Characters/Resources/SlopClothing/&lt;Body&gt;/&lt;file&gt;.asset): every body prefab references the library, and with direct references
    /// each one loaded all 289 garment models (2.7 GB, 2026-12-04, work/clothing_memory/STATUS.md). List pieces with
    /// <see cref="Item.HasModel"/>, <see cref="Item.HasFit"/>, <see cref="Item.AvailableFits"/> (nothing is loaded); <see cref="Item.Model"/>
    /// loads the one worn.</summary>
    public class ClothingLibrary : ScriptableObject
    {
        public static readonly string[] FitProfiles = { "slim", "fitted", "regular", "relaxed", "baggy", "oversized" };

        /// <summary>The Resources folder of the garment models (Characters/Resources/SlopClothing/&lt;Body&gt;/&lt;file&gt;.asset).</summary>
        public const string ResourceFolder = "SlopClothing";

        [Serializable]
        public class FitModel
        {
            public string profile;
            [Tooltip("Where this cut's models are: Resources paths of ClothingModels (\"SlopClothing/<Body>/<id>__<fit>\"), empty = none for that body")]
            public string maleResource = "", femaleResource = "";
            /// <summary>Models set directly (a library made at runtime, tests): used instead of the paths. Not saved.</summary>
            [NonSerialized] public GameObject maleModel, femaleModel;

            public string Resource(string body) => (body == "Female" ? femaleResource : maleResource) ?? "";
            public bool HasDirect(string body) => (body == "Female" ? femaleModel : maleModel) != null;
            /// <summary>The cut has a model for the body (nothing is loaded to tell).</summary>
            public bool HasModel(string body) => HasDirect(body) || !string.IsNullOrEmpty(Resource(body));
            /// <summary>The cut's model for the body, loaded now if it isn't yet (null when it has none).</summary>
            public GameObject Model(string body) => HasDirect(body) ? (body == "Female" ? femaleModel : maleModel) : LoadModel(Resource(body));
        }

        [Serializable]
        public class Colorway
        {
            public string name;
            public Color color = Color.gray;
            public Texture2D print;
            [Tooltip("Materials named *Accent* (not *Accent2*) take this colour; alpha 0 = they keep their own")]
            public Color accent = Color.clear;
            [Tooltip("Materials named *Accent2* take this colour; alpha 0 = they keep their own")]
            public Color accent2 = Color.clear;
        }

        [Serializable]
        public class Item
        {
            public string id, label;
            public ClothingSlot slot;
            [Tooltip("Higher = worn over lower ones")] public int layer;
            [Tooltip("\"Male\", \"Female\" or empty (both)")] public string bodyType = "";
            [Tooltip("Body zones it fully covers: not drawn while it is worn")] public BodyZone hides;
            [Tooltip("Headwear: hides hair meshes")] public bool hidesHair;
            public string fabric;
            public bool repeatPrint;
            public bool alloverPrint;
            public List<Colorway> colorways = new List<Colorway>();
            [Tooltip("Where the piece's models (default cut) are: Resources paths of ClothingModels (\"SlopClothing/<Body>/<id>\"), loaded when " +
                     "a character wears it; empty = no model for that body. A path, not a reference: everything the library references is " +
                     "loaded with every body prefab")]
            public string maleResource = "", femaleResource = "";
            /// <summary>Models set directly (a library made at runtime, tests): used instead of the paths. Not saved.</summary>
            [NonSerialized] public GameObject maleModel, femaleModel;
            public string defaultFit = "";
            public string waistLayerBottom = "";
            public List<FitModel> fitModels = new List<FitModel>();

            /// <summary>The piece has a model for the body (in that cut, or its default cut, which Model falls back to): nothing is loaded
            /// to tell. What listings, outfit generators and "can it be worn" checks use.</summary>
            public bool HasModel(string body, string fit = null) => Cut(body, fit) != null || OwnHas(body);

            /// <summary>The model worn for the body in that cut (the default cut when the piece has no other for the body), loaded now if it
            /// isn't yet; null when the piece has no model for the body. Each new piece costs its memory (a few to ~30 MB) until no
            /// character wears it and unused assets are unloaded: never call it just to list pieces.</summary>
            public GameObject Model(string body, string fit = null)
            {
                var cut = Cut(body, fit);
                if (cut != null)
                {
                    var m = cut.Model(body);
                    if (m != null) return m;
                }
                var direct = body == "Female" ? femaleModel : maleModel;
                return direct != null ? direct : LoadModel(OwnResource(body));
            }

            /// <summary>The Resources path <see cref="Model"/> loads for the body and cut ("" when its model is set directly or there is
            /// none): what a preload reads in the background.</summary>
            public string Resource(string body, string fit = null)
            {
                var cut = Cut(body, fit);
                if (cut != null) return cut.HasDirect(body) ? "" : cut.Resource(body);
                return (body == "Female" ? femaleModel : maleModel) != null ? "" : OwnResource(body);
            }

            /// <summary>The lower levels of detail of the model <see cref="Model"/> loads (a piece made from a ClothingModel with some; null
            /// otherwise, also for a model set directly). Resources.Load of a model that is already loaded: cheap.</summary>
            public ClothingModel.Lod[] Lods(string body, string fit = null)
            {
                string path = Resource(body, fit);
                if (string.IsNullOrEmpty(path)) return null;
                var holder = Resources.Load<ClothingModel>(path);
                return holder != null && holder.lods != null && holder.lods.Length > 0 ? holder.lods : null;
            }

            /// <summary>The far levels (index lists) of the model worn in this cut, or null.</summary>
            public TextAsset FarLods(string body, string fit = null)
            {
                string path = Resource(body, fit);
                if (string.IsNullOrEmpty(path)) return null;
                var holder = Resources.Load<ClothingModel>(path);
                return holder != null ? holder.farLods : null;
            }

            FitModel Cut(string body, string fit) => string.IsNullOrEmpty(fit) || fit == defaultFit || fitModels == null
                ? null : fitModels.Find(v => v.profile == fit && v.HasModel(body));

            bool OwnHas(string body) => (body == "Female" ? femaleModel : maleModel) != null || !string.IsNullOrEmpty(OwnResource(body));

            string OwnResource(string body) => (body == "Female" ? femaleResource : maleResource) ?? "";

            public bool HasFit(string body, string fit) => !string.IsNullOrEmpty(fit) &&
                (fit == defaultFit ? OwnHas(body) : Cut(body, fit) != null);

            public IEnumerable<string> AvailableFits(string body) => FitProfiles.Where(fit => HasFit(body, fit));
            public bool Fits(string body) => OutfitGenerator.FitsBody(this, body);

            public Colorway GetColorway(string name) => colorways.FirstOrDefault(x => x.name == name) ?? colorways.FirstOrDefault();
            public Color Color(string colorway) => GetColorway(colorway)?.color ?? UnityEngine.Color.gray;
        }

        public List<Item> items = new List<Item>();

        public Item Find(string id) => string.IsNullOrEmpty(id) ? null : items.FirstOrDefault(i => i.id == id);

        /// <summary>The model a <see cref="ClothingModel"/> at this Resources path holds (Resources.Load: cheap once it is loaded).</summary>
        public static GameObject LoadModel(string resource)
        {
            if (string.IsNullOrEmpty(resource)) return null;
            var holder = Resources.Load<ClothingModel>(resource);
            return holder != null ? holder.model : null;
        }
    }
}
