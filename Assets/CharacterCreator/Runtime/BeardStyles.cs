using UnityEngine;

namespace SlopCreator.Characters
{
    /// <summary>
    /// Facial hair styles. Each style sets the painted beard zones (mustache, chin, jaw) and density of a
    /// <see cref="BeardSettings"/>, and names the volumetric beard model it uses when one is imported
    /// (Characters/&lt;Body&gt;/Hair/beard_&lt;id&gt;.fbx, listed in <see cref="HairLibrary.beards"/>; built by
    /// tools/blender_scripts/beards.py, whose SPECS table has the same ids). Without a model the skin shader's painted stubble plus
    /// the strand cards (BeardCards) show the style.
    /// <para>2026-12-07 (work/beards/STATUS.md): 13 more styles, grouped for the creator (<see cref="Groups"/>). Every style has
    /// zones of its own, so <see cref="Infer"/> finds each one back from its zones (older recipes only had zones).</para>
    /// </summary>
    public static class BeardStyles
    {
        public readonly struct Style
        {
            public readonly string id, label, group;
            public readonly float mustache, chin, jaw, density;

            /// <summary>Painted density kept under the style's 3D model. The painted zones are wider than some models: a
            /// chinstrap must sit on a faint shadow, not on a painted full beard.</summary>
            public readonly float paintUnderModel;

            /// <summary>False: the strand cards cannot draw this style (a strap line), so without its model only paint shows.</summary>
            public readonly bool cardsStandIn;

            public Style(string id, string label, string group, float mustache, float chin, float jaw, float density, float paintUnderModel = 1f,
                bool cardsStandIn = true)
            {
                this.id = id;
                this.label = label;
                this.group = group;
                this.mustache = mustache;
                this.chin = chin;
                this.jaw = jaw;
                this.density = density;
                this.paintUnderModel = paintUnderModel;
                this.cardsStandIn = cardsStandIn;
            }
        }

        public const string None = "none";

        public const string Stubble = "STUBBLE", Mustaches = "MUSTACHES", Goatees = "GOATEES & CHIN", Full = "FULL BEARDS",
            Straps = "STRAPS & CHOPS";

        /// <summary>The creator's sections, in order.</summary>
        public static readonly string[] Groups = { Stubble, Full, Goatees, Mustaches, Straps };

        /// <summary>Creator order. Painted stubble stays under the strand-card / shell threshold (density 0.45): painted only
        /// (0.4 still reads on deep skin, 0.3 hardly shows). Heavy stubble is a 2 mm model.</summary>
        public static readonly Style[] All =
        {
            new Style(None, "None", Stubble, 0f, 0f, 0f, 0f),
            new Style("light_stubble", "Light Stubble", Stubble, 1f, 1f, 1f, 0.3f),
            new Style("stubble", "Stubble", Stubble, 1f, 1f, 1f, 0.4f),
            new Style("heavy_stubble", "Heavy Stubble", Stubble, 1f, 1f, 1f, 0.6f, 0.8f),
            new Style("short_boxed", "Short Boxed", Full, 1f, 1f, 1f, 0.7f, 0.4f),
            new Style("lined_full", "Lined-Up Full", Full, 1f, 1f, 0.95f, 0.88f, 0.4f),
            new Style("full", "Full Beard", Full, 1f, 1f, 1f, 0.9f, 0.6f),
            new Style("full_long", "Long Full Beard", Full, 1f, 1f, 1f, 0.98f, 0.6f),
            new Style("full_coily", "Natural Coily", Full, 1f, 1f, 0.9f, 0.95f, 0.6f),
            new Style("patchy", "Patchy", Full, 0.8f, 0.9f, 0.6f, 0.7f, 0.5f),
            new Style("goatee", "Goatee", Goatees, 1f, 1f, 0f, 0.85f, 0.6f),
            new Style("circle", "Circle Beard", Goatees, 1f, 0.9f, 0f, 0.75f, 0.45f),
            new Style("van_dyke", "Van Dyke", Goatees, 0.9f, 0.8f, 0f, 0.85f, 0.15f, false),
            new Style("balbo", "Balbo", Goatees, 0.9f, 0.9f, 0.3f, 0.85f, 0.15f, false),
            new Style("soul_patch", "Soul Patch", Goatees, 0f, 0.6f, 0f, 0.8f, 0f, false),
            new Style("mustache", "Mustache", Mustaches, 1f, 0f, 0f, 0.85f, 0.4f),
            new Style("pencil", "Pencil Mustache", Mustaches, 0.6f, 0f, 0f, 0.8f, 0f, false),
            new Style("horseshoe", "Horseshoe", Mustaches, 1f, 0.35f, 0f, 0.85f, 0.15f, false),
            // the strap models draw the line; until they are imported a light painted beard stands in (the painted jaw zone is the
            // whole beard area, so under the model it only keeps a faint shadow)
            new Style("chinstrap", "Chinstrap", Straps, 0f, 0.8f, 0.75f, 0.85f, 0.18f, false),
            new Style("chinstrap_mustache", "Chinstrap + Mustache", Straps, 0.8f, 0.8f, 0.75f, 0.85f, 0.18f, false),
            new Style("mutton_chops", "Mutton Chops", Straps, 0.8f, 0f, 0.8f, 0.85f, 0.2f, false),
        };

        public static bool TryGet(string id, out Style style)
        {
            foreach (var s in All)
                if (s.id == id)
                {
                    style = s;
                    return true;
                }
            style = default;
            return false;
        }

        public static string Label(string id) => TryGet(id, out var s) ? s.label : id;

        /// <summary>Set the zones and density of a style (the color is kept).</summary>
        public static void ApplyTo(BeardSettings beard, string id)
        {
            if (beard == null) return;
            if (!TryGet(id, out var s)) s = All[0];
            beard.style = s.id;
            beard.mustache = s.mustache;
            beard.chin = s.chin;
            beard.jaw = s.jaw;
            beard.density = s.density;
        }

        /// <summary>The recipe's style, or the closest style for recipes that only set zones (older presets).</summary>
        public static string Resolve(BeardSettings beard)
        {
            if (beard == null) return None;
            return string.IsNullOrEmpty(beard.style) ? Infer(beard) : beard.style;
        }

        /// <summary>Closest style for zone values: painted stubble up to density 0.45 (the cards' and shells' threshold), above it the
        /// style whose zones and density are nearest.</summary>
        public static string Infer(BeardSettings b)
        {
            if (b == null) return None;
            float zones = Mathf.Max(b.mustache, Mathf.Max(b.chin, b.jaw));
            if (b.density < 0.02f || zones < 0.05f) return None;
            if (b.density <= 0.45f) return b.density < 0.33f ? "light_stubble" : "stubble";
            string best = "full";
            float bestD = float.MaxValue;
            foreach (var s in All)
            {
                if (s.density <= 0.45f) continue;
                float d = Sq(s.mustache - b.mustache) + Sq(s.chin - b.chin) + Sq(s.jaw - b.jaw) + Sq(s.density - b.density);
                if (d < bestD)
                {
                    bestD = d;
                    best = s.id;
                }
            }
            return best;
        }

        static float Sq(float v) => v * v;
    }
}
