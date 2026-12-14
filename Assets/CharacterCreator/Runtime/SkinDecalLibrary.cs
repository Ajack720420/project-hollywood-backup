using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SlopCreator.Characters
{
    /// <summary>Tattoos, freckles, beauty marks, scars and wrinkles that can be put on the skin. Built by DecalLibraryBuilder
    /// from concept/tattoos and concept/skin_decals.</summary>
    public class SkinDecalLibrary : ScriptableObject
    {
        public enum Kind { Tattoo, Freckles, BeautyMark, Scar, Aging }

        [Serializable]
        public class Entry
        {
            public string id, label;
            public Kind kind;
            [Tooltip("Where it goes when nothing else is asked for (DecalPlacements id)")]
            public string placement;
            public float widthCm = 8f;
            public float opacity = 0.85f;
            public Texture2D albedo;
            public Texture2D normal;
            [Tooltip("Skin color multiplier (LINEAR) where the art is dark / light. Decals tint the skin, they never replace it, so one " +
                     "decal fits every skin tone")]
            public Vector4 tintDark = new Vector4(0.2f, 0.2f, 0.2f, 1f), tintLight = new Vector4(0.2f, 0.2f, 0.2f, 1f);
            public float normalStrength = 1f;
        }

        public List<Entry> entries = new List<Entry>();
        [Tooltip("Hidden/SlopCreator/DecalBake")]
        public Shader bakeShader;

        public Entry Find(string id) => string.IsNullOrEmpty(id) ? null : entries.FirstOrDefault(e => e.id == id);

        public IEnumerable<Entry> Of(params Kind[] kinds) => entries.Where(e => kinds.Contains(e.kind));
    }
}
