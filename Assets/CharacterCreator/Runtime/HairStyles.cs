using System.Collections.Generic;
using UnityEngine;

namespace SlopCreator.Characters
{
    /// <summary>
    /// Unity-side hairstyle rules that do not depend on the Blender export (so they hold before and after a sync):
    /// <list type="bullet">
    /// <item>how the painted scalp hair shows under a volume style. Parted styles (braids, cornrows) lift all the hair
    /// into their sections, so the parts and the hairline are bare scalp: never a painted buzz cut or a dark line-up
    /// band, whatever <c>styles.json</c> says;</item>
    /// <item>the 3D short cuts from make_hair.py (Pass 9: <c>buzz_fade</c>, <c>waves_360</c>, <c>short_crop</c>): the painted
    /// fade each one sits on, and the painted look it falls back to while its mesh is not imported yet.</item>
    /// </list>
    /// </summary>
    public static class HairStyles
    {
        /// <summary>How a volume style treats the painted scalp hair under it.</summary>
        public readonly struct ScalpRule
        {
            /// <summary>Scale of the recipe's painted density under the style (the lower of this rule and styles.json).</summary>
            public readonly float paintedDensity;

            /// <summary>0 = the painted hair simply continues under the mesh .. 1 = parted: bare scalp in the parts and at
            /// the hairline (soft natural edge, no scalp shadow band, only faint new growth). Drives the skin shader's
            /// _ScalpPart.</summary>
            public readonly float part;

            /// <summary>Sectioned braids: the skin between the braid roots is the base of each section, hair slicked flat
            /// and pulled into the braid (dark, sleek, satin), never a buzz cut. 0 = none (cornrows: the gaps between
            /// the rows are the parts). Drives _ScalpSleek.</summary>
            public readonly float sleek;

            /// <summary>Strength of the clean bare centre part line (the scalp's midline). Drives _PartLine.</summary>
            public readonly float partLine;

            public ScalpRule(float paintedDensity, float part, float sleek = 0f, float partLine = 0f)
            {
                this.paintedDensity = paintedDensity;
                this.part = part;
                this.sleek = sleek;
                this.partLine = partLine;
            }
        }

        // parted styles: no painted buzz (their parts are scalp, not a fade). Braids slick the section bases down and
        // keep a clean centre part; cornrows leave their rows' parts as bare scalp with faint new growth.
        static readonly Dictionary<string, ScalpRule> PartedStyles = new Dictionary<string, ScalpRule>
        {
            ["knotless_braids"] = new ScalpRule(0f, 1f, 1f, 1f),
            ["box_braids"] = new ScalpRule(0f, 1f, 0.96f, 1f),
            ["cornrows"] = new ScalpRule(0.28f, 1f),
            // the extra styles (2026-12-01, make_hair.py hair_extra.py). Braid rows, bantu knots and space buns carry their combed
            // sections as a mesh cap (section_cap / sections): the paint under them is only the narrow parts with fine new growth
            // (at 0.10 the parts read as bright orange tape between the braids).
            // Twists and faux locs sit on a parted cap like the knotless braids.
            ["goddess_braids"] = new ScalpRule(0.30f, 1f),
            ["feed_in_braids"] = new ScalpRule(0.30f, 1f),
            ["stitch_braids"] = new ScalpRule(0.28f, 1f),
            ["cornrows_zigzag"] = new ScalpRule(0.30f, 1f),
            ["bantu_knots"] = new ScalpRule(0.38f, 1f),
            ["space_buns"] = new ScalpRule(0.25f, 1f, 1f, 1f),
            // slicked updos: the paint under the combed cap is slicked satin hair too (a painted buzz cut showed through the cap's
            // strand gaps as gray camo blotches)
            ["bun_high"] = new ScalpRule(0.85f, 0f, 1f),
            ["ponytail_low"] = new ScalpRule(0.85f, 0f, 1f, 1f),
            // (not the man bun: its shaved undercut keeps the painted fade, HairStyles.FadedSides)
            ["senegalese_twists"] = new ScalpRule(0f, 1f, 1f, 1f),
            ["faux_locs"] = new ScalpRule(0f, 1f, 0.96f, 1f),
            // men's pass (2026-12-01, work/men_hair_plan.md): straight-back cornrows & short plaits keep crisp bare parts;
            // cornrows_fade keeps its painted high fade on the sides (FadedSides), so it is NOT in PartedStyles.
            ["cornrows_straight"] = new ScalpRule(0.28f, 1f),
            ["plaits_short"] = new ScalpRule(0.18f, 1f, 0.92f, 1f),
            ["two_strand_ponytail"] = new ScalpRule(0.85f, 0f, 1f),
            ["french_braids"] = new ScalpRule(0.22f, 1f, 0.85f, 1f),
        };

        /// <summary>True for styles whose parts show bare scalp (braids, cornrows).</summary>
        public static bool IsParted(string style) => style != null && PartedStyles.TryGetValue(style, out var r) && r.part > 0f;

        /// <summary>Painted scalp hair under a mesh style: <paramref name="libraryPaintedDensity"/> is the style's
        /// styles.json value (HairLibrary.Entry.paintedDensity). Parted styles are capped and marked as parted; any other
        /// style that hides part of the painted hair also softens the painted hairline band in step.</summary>
        public static ScalpRule Scalp(string style, float libraryPaintedDensity)
        {
            float painted = Mathf.Clamp01(libraryPaintedDensity);
            if (style != null && PartedStyles.TryGetValue(style, out var rule))
                return new ScalpRule(Mathf.Min(painted, rule.paintedDensity), rule.part, rule.sleek, rule.partLine);
            if (IsShortCut(style)) return new ScalpRule(painted, 0f); // melts into its painted fade: keep it continuous
            // non-tapered anime hairstyles have solid sculpted bangs & skull shells: keep the forehead skin clean (no buzz-cut band)
            if (IsAnimeStyle(style) && !IsTaperedAnimeStyle(style))
                return new ScalpRule(0f, 1f);
            // a style that shows only part of the painted hair also softens the painted hairline band in step
            return new ScalpRule(painted, Mathf.Clamp01((0.7f - painted) * 1.6f));
        }

        /// <summary>Stylized sculpted shonen anime hairstyles (solid closed clumps with crisp ink outlines in Anime mode).</summary>
        public readonly struct AnimeStyle
        {
            public readonly string id, label;
            /// <summary>True when the sides are tapered so the painted fade stays visible underneath (e.g. Shonen locs).</summary>
            public readonly bool isTapered;

            public AnimeStyle(string id, string label, bool isTapered = false)
            {
                this.id = id;
                this.label = label;
                this.isTapered = isTapered;
            }
        }

        /// <summary>Creator order for the Shonen Anime section of the Hair tab.</summary>
        public static readonly AnimeStyle[] AnimeStyles =
        {
            new AnimeStyle("anime_spiky_hero", "Spiky hero"),
            new AnimeStyle("anime_wild_flare", "Wild flare"),
            new AnimeStyle("anime_swept_rival", "Swept rival"),
            new AnimeStyle("anime_wolf_shag", "Shonen wolf cut"),
            new AnimeStyle("anime_high_tail", "Spiky high tail"),
            new AnimeStyle("anime_loc_spikes", "Shonen locs", isTapered: true),
            new AnimeStyle("anime_spiky", "Anime spiky", isTapered: true),
        };

        public static bool TryGetAnimeStyle(string id, out AnimeStyle style)
        {
            if (!string.IsNullOrEmpty(id))
                foreach (var a in AnimeStyles)
                    if (a.id == id)
                    {
                        style = a;
                        return true;
                    }
            style = default;
            return false;
        }

        public static bool IsAnimeStyle(string id) =>
            !string.IsNullOrEmpty(id) && (TryGetAnimeStyle(id, out _) || id.StartsWith("anime_", System.StringComparison.OrdinalIgnoreCase));

        public static bool IsTaperedAnimeStyle(string id) => TryGetAnimeStyle(id, out var a) && a.isTapered;

        /// <summary>A 3D short cut: a thin hair volume on top of the head that melts into a painted fade on the sides.</summary>
        public readonly struct ShortCut
        {
            public readonly string id, label;
            /// <summary>Painted scalp under (and around) the mesh, same meaning as <see cref="HairSettings"/>.</summary>
            public readonly float density, fadeHeight, fadeMin, waves, lineUp;
            /// <summary>Painted 360 waves shown instead while the mesh is not imported (0 = none).</summary>
            public readonly float fallbackWaves;
            /// <summary>The painted style it looks like while the mesh is not imported (the creator highlights it).</summary>
            public readonly string standIn;

            public ShortCut(string id, string label, float density, float fadeHeight, float fadeMin, float waves, float lineUp,
                float fallbackWaves, string standIn)
            {
                this.standIn = standIn;
                this.id = id;
                this.label = label;
                this.density = density;
                this.fadeHeight = fadeHeight;
                this.fadeMin = fadeMin;
                this.waves = waves;
                this.lineUp = lineUp;
                this.fallbackWaves = fallbackWaves;
            }
        }

        /// <summary>Creator order. File name = style name (Characters/&lt;Body&gt;/Hair/&lt;id&gt;.fbx), like every hairstyle.</summary>
        public static readonly ShortCut[] ShortCuts =
        {
            new ShortCut("buzz_fade", "Buzz fade (3D)", 1f, 0.30f, 0.20f, 0f, 0.95f, 0f, "taper_fade"),
            new ShortCut("waves_360", "360 waves (3D)", 1f, 0.34f, 0.20f, 0.45f, 1f, 0.9f, "waves"),
            new ShortCut("short_crop", "Short crop (3D)", 1f, 0.46f, 0.55f, 0f, 0.85f, 0f, "buzz"),
        };

        public static bool TryGetShortCut(string id, out ShortCut cut)
        {
            foreach (var c in ShortCuts)
                if (c.id == id)
                {
                    cut = c;
                    return true;
                }
            cut = default;
            return false;
        }

        public static bool IsShortCut(string id) => TryGetShortCut(id, out _);

        /// <summary>Long styles that hang out cleanly from underneath a hat rim (tucked inward and clipped inside the hat by HatHairClip).
        /// Volume styles (afro, high-top, puff, twa), short upward twists, high ponytails and 3D top short cuts hide their mesh under
        /// headwear instead (painted fades on the lower sides and nape stay visible).</summary>
        static readonly HashSet<string> HangsUnderHat = new HashSet<string>
        {
            "knotless_braids", "box_braids", "freeform_locs", "cornrows",
            "silk_press", "body_wave", "bob",                       // women's long / bob card styles (2026-11-30)
            // the extra styles (2026-12-01)
            "goddess_braids", "feed_in_braids", "stitch_braids", "cornrows_zigzag", "senegalese_twists", "faux_locs", "short_locs",
            "silk_press_side", "bob_side", "bob_bangs", "curtain_bangs", "sew_in", "loose_waves", "curly_long", "curly_bob",
            "ponytail_low",
            // men's pass (2026-12-01)
            "locs_fade", "cornrows_straight", "plaits_short", "two_strand_ponytail", "jheri_curl", "mullet_modern",
        };

        public static bool FitsUnderHat(string style) => style != null && HangsUnderHat.Contains(style);

        /// <summary>True for styles whose strands hang down beside the temples (locs, braids). With glasses on, every styled mesh lies
        /// over the temple arms (HatHairClip); hanging strands also step back off the lenses.</summary>
        static readonly HashSet<string> HangingSides = new HashSet<string>
        {
            "knotless_braids", "box_braids", "freeform_locs", "silk_press", "body_wave", "bob",
            "anime_swept_rival", "anime_wolf_shag", "anime_high_tail", "anime_loc_spikes",
            "senegalese_twists", "faux_locs", "short_locs", "silk_press_side", "bob_side", "bob_bangs", "curtain_bangs", "sew_in",
            "loose_waves", "curly_long", "curly_bob",
            "locs_fade", "plaits_short", "jheri_curl",
        };

        public static bool DrapesOverGlasses(string style) => style != null && HangingSides.Contains(style);

        /// <summary>Long styles that hang down the back over the shoulder blades (braids, locs, twists). A hoodie's hood lying on the upper back
        /// is buried under that much hair: HoodTrim leaves it out, and the strands hang straight over the hoodie (2026-11-29: lifted over the
        /// hood they fanned apart when running and the white hood showed between them).</summary>
        static readonly HashSet<string> LongDownTheBack = new HashSet<string>
        {
            "knotless_braids", "box_braids", "freeform_locs", "twists", "silk_press", "body_wave",
            "goddess_braids", "feed_in_braids", "senegalese_twists", "faux_locs", "silk_press_side", "sew_in", "loose_waves", "curtain_bangs", "curly_long",
            "ponytail_low",
            "locs_fade", "locs_updo", "plaits_short", "two_strand_ponytail", "mullet_modern",
        };

        public static bool HidesHood(string style) => style != null && LongDownTheBack.Contains(style);

        /// <summary>Puffy/outward styles around the temples and forehead: over the glasses arms too, and their bangs lift off the lenses.</summary>
        static readonly HashSet<string> VolumeNearGlasses = new HashSet<string>
        {
            "afro", "afro_large", "twa", "twists", "high_top", "short_crop",
            "anime_spiky_hero", "anime_wild_flare", "anime_spiky",
            "coily_natural", "curly_afro", "curly_pixie", "afro_fade", "curly_top_fade", "faux_hawk", "wavy_top", "pompadour",
            "sponge_twists", "twists_fade", "comb_coils", "starter_locs", "locs_mohawk", "blowout_taper", "flat_top", "s_curl",
            "broccoli_perm", "edgar_cut", "slick_back", "mullet_modern",
        };

        public static bool GroovesForGlasses(string style) => style != null && VolumeNearGlasses.Contains(style);

        // ------------------------------------------------------------------ fade shapes, hard parts, shaved designs, dyed tips

        public const string FadeEven = "even", FadeDrop = "drop", FadeBurst = "burst", FadeTemple = "temple";
        public static readonly (string id, string label)[] FadeShapes =
        {
            (FadeEven, "Even"), (FadeDrop, "Drop"), (FadeBurst, "Burst"), (FadeTemple, "Temp taper"),
        };

        public static string NormalizeFadeShape(string id) => id switch
        {
            FadeDrop => FadeDrop,
            FadeBurst => FadeBurst,
            FadeTemple => FadeTemple,
            _ => FadeEven,
        };

        public static float FadeShapeCode(string id) => NormalizeFadeShape(id) switch
        {
            FadeDrop => 1f,
            FadeBurst => 2f,
            FadeTemple => 3f,
            _ => 0f,
        };

        public const string HairlineNatural = "natural", HairlineStraight = "straight",
            HairlineRounded = "rounded", HairlineWidowsPeak = "widows_peak", HairlineReceding = "receding";
        public static readonly (string id, string label)[] HairlineShapes =
        {
            (HairlineNatural, "Natural"),
            (HairlineStraight, "Straight"),
            (HairlineRounded, "Rounded"),
            (HairlineWidowsPeak, "Widow's peak"),
            (HairlineReceding, "Receding"),
        };

        public static string NormalizeHairlineShape(string id) => id switch
        {
            HairlineStraight => HairlineStraight,
            HairlineRounded => HairlineRounded,
            HairlineWidowsPeak => HairlineWidowsPeak,
            HairlineReceding => HairlineReceding,
            _ => HairlineNatural,
        };

        public static float HairlineShapeCode(string id) => NormalizeHairlineShape(id) switch
        {
            HairlineStraight => 1f,
            HairlineRounded => 2f,
            HairlineWidowsPeak => 3f,
            HairlineReceding => 4f,
            _ => 0f,
        };

        /// <summary>Hairline vertical offset in meters (+ = higher / receding, - = lower) at symmetric azimuth
        /// <paramref name="az01"/> (0 = center forehead, 0.25 = temple corner, 0.5 = ear, 1.0 = nape).
        /// Matches SkinForwardPass.hlsl exactly so painted scalp, 3D baby hairs, and 3D hair meshes align.</summary>
        public static float HairlineShapeOffsetMeters(float az01, string shapeId)
        {
            string s = NormalizeHairlineShape(shapeId);
            if (s == HairlineNatural) return 0f;
            float az = Mathf.Clamp01(az01);
            if (s == HairlineStraight)
            {
                float d = (az - 0.19f) / 0.065f;
                return -0.0028f * Mathf.Exp(-d * d);
            }
            if (s == HairlineRounded)
            {
                float tMid = Mathf.Clamp01((0.24f - az) / 0.24f);
                float kMid = tMid * tMid * (3f - 2f * tMid);
                float d = (az - 0.25f) / 0.070f;
                return 0.0042f * kMid - 0.0026f * Mathf.Exp(-d * d);
            }
            if (s == HairlineWidowsPeak)
            {
                float d0 = az / 0.068f;
                float d1 = (az - 0.155f) / 0.065f;
                return -0.0072f * Mathf.Exp(-d0 * d0) + 0.0040f * Mathf.Exp(-d1 * d1);
            }
            // HairlineReceding
            {
                float dBay = (az - 0.185f) / 0.072f;
                float tMid = Mathf.Clamp01((0.14f - az) / 0.14f);
                float kMid = tMid * tMid * (3f - 2f * tMid);
                return 0.0125f * Mathf.Exp(-dBay * dBay) + 0.0020f * kMid;
            }
        }

        public const string PartNone = "none", PartLeft = "left", PartRight = "right";
        public static readonly (string id, string label)[] HardParts =
        {
            (PartNone, "None"), (PartLeft, "Left"), (PartRight, "Right"),
        };

        public static string NormalizeHardPart(string id) => id switch
        {
            PartLeft => PartLeft,
            PartRight => PartRight,
            _ => PartNone,
        };

        public static float HardPartCode(string id) => NormalizeHardPart(id) switch
        {
            PartLeft => -1f,
            PartRight => 1f,
            _ => 0f,
        };

        public const string DesignNone = "none";
        public static readonly (string id, string label)[] HairDesigns =
        {
            (DesignNone, "None"), ("one_line", "1 line"), ("two_lines", "2 lines"), ("lightning", "Lightning"), ("swoosh", "Swoosh"),
        };

        public static string NormalizeDesign(string id) => id switch
        {
            "one_line" => "one_line",
            "two_lines" => "two_lines",
            "lightning" => "lightning",
            "swoosh" => "swoosh",
            _ => DesignNone,
        };

        public static float HairDesignCode(string id) => NormalizeDesign(id) switch
        {
            "one_line" => 1f,
            "two_lines" => 2f,
            "lightning" => 3f,
            "swoosh" => 4f,
            _ => 0f,
        };

        // Mesh styles built purely of fur shells/slicked caps with no real strand root->tip G gradient
        static readonly HashSet<string> NoTipDyeMeshStyles = new HashSet<string>
        {
            "twa", "afro", "afro_large", "high_top", "buzz_fade", "waves_360", "bun_sleek", "bun_high", "space_buns", "man_bun", "bantu_knots",
        };

        /// <summary>True when this style supports dyed tips in the creator (strands/tufts/tubes/cards, or painted fades).</summary>
        public static bool SupportsDyedTips(string style) =>
            !string.IsNullOrEmpty(style) && style != "bald" && !NoTipDyeMeshStyles.Contains(style);

        /// <summary>Mesh styles that only cover the top of the head: the creator paints a fade on the sides and nape under them
        /// (CreatorCatalog.ApplyPaintedDefaults). (fade height, fade bottom, fade shape) as in <see cref="HairSettings"/>.</summary>
        static readonly Dictionary<string, (float height, float bottom, string shape)> FadedSides = new Dictionary<string, (float, float, string)>
        {
            ["twists"] = (0.34f, 0.20f, FadeEven), ["high_top"] = (0.34f, 0.20f, FadeEven), ["anime_loc_spikes"] = (0.34f, 0.20f, FadeEven),
            ["afro_fade"] = (0.36f, 0.12f, FadeEven), ["curly_top_fade"] = (0.42f, 0.10f, FadeEven), ["faux_hawk"] = (0.62f, 0f, FadeBurst),
            ["wavy_top"] = (0.40f, 0.25f, FadeEven), ["pompadour"] = (0.42f, 0.18f, FadeEven), ["man_bun"] = (0.55f, 0.05f, FadeEven),
            // men's pass (2026-12-01, work/men_hair_plan.md)
            ["sponge_twists"] = (0.44f, 0.08f, FadeEven),
            ["twists_fade"] = (0.52f, 0f, FadeEven),
            ["comb_coils"] = (0.24f, 0.05f, FadeEven),
            ["starter_locs"] = (0.26f, 0.25f, FadeEven),
            ["locs_fade"] = (0.54f, 0f, FadeDrop),
            ["locs_updo"] = (0.48f, 0.05f, FadeEven),
            ["locs_mohawk"] = (0.62f, 0f, FadeBurst),
            ["cornrows_fade"] = (0.56f, 0f, FadeEven),
            ["blowout_taper"] = (0.48f, 0.05f, FadeTemple),
            ["flat_top"] = (0.56f, 0f, FadeEven),
            ["jheri_curl"] = (0.22f, 0.35f, FadeEven),
            ["s_curl"] = (0.32f, 0.22f, FadeEven),
            ["broccoli_perm"] = (0.42f, 0.08f, FadeTemple),
            ["mullet_modern"] = (0.60f, 0f, FadeBurst),
            ["edgar_cut"] = (0.58f, 0f, FadeEven),
            ["slick_back"] = (0.38f, 0.20f, FadeEven),
        };

        /// <summary>The painted fade under a top-only mesh style, or false for styles that cover the whole scalp.</summary>
        public static bool TryGetFadedSides(string style, out float fadeHeight, out float fadeBottom) =>
            TryGetFadedSides(style, out fadeHeight, out fadeBottom, out _);

        public static bool TryGetFadedSides(string style, out float fadeHeight, out float fadeBottom, out string fadeShape)
        {
            if (style != null && FadedSides.TryGetValue(style, out var f))
            {
                fadeHeight = f.height;
                fadeBottom = f.bottom;
                fadeShape = f.shape;
                return true;
            }
            fadeHeight = 0f;
            fadeBottom = 1f;
            fadeShape = FadeEven;
            return false;
        }

        /// <summary>Hair tab groups for the mesh styles (creator order). Styles not listed land in "OTHER STYLES".</summary>
        public static readonly (string title, string[] styles)[] Groups =
        {
            ("BRAIDS & TWISTS", new[]
            {
                "sponge_twists", "twists_fade", "comb_coils", "twists", "cornrows_straight", "cornrows_fade", "cornrows",
                "stitch_braids", "cornrows_zigzag", "plaits_short", "two_strand_ponytail",
                "knotless_braids", "box_braids", "goddess_braids", "feed_in_braids", "senegalese_twists", "bantu_knots",
                "french_braids",
            }),
            ("LOCS", new[] { "starter_locs", "locs_fade", "short_locs", "freeform_locs", "locs_updo", "locs_mohawk", "faux_locs" }),
            ("TAPERED CUTS", new[]
            {
                "blowout_taper", "afro_fade", "curly_top_fade", "high_top", "flat_top", "faux_hawk", "wavy_top", "pompadour",
            }),
            ("CLASSIC & OTHER", new[] { "jheri_curl", "s_curl", "broccoli_perm", "mullet_modern", "edgar_cut", "slick_back" }),
            ("NATURAL & CURLY", new[]
            {
                "twa", "coily_natural", "afro", "curly_afro", "afro_large", "afro_puff", "curly_puff", "curly_pixie", "curly_bob",
                "curly_long",
            }),
            ("STRAIGHT & WAVY", new[]
            {
                "silk_press", "silk_press_side", "long_layers", "beach_waves", "body_wave", "loose_waves", "sew_in",
                "curtain_bangs", "wolf_cut", "long_lob", "bob", "bob_side", "bob_bangs", "pixie_straight",
            }),
            ("UPDOS", new[] { "ponytail_sleek", "ponytail_low", "half_up_waves", "messy_bun", "bun_sleek", "bun_high", "space_buns", "man_bun" }),
        };

        /// <summary>Index of the style's group in <see cref="Groups"/> and its place in it; (Groups.Length, 0) when not listed.</summary>
        public static (int group, int order) GroupOf(string style)
        {
            for (int g = 0; g < Groups.Length; g++)
            {
                int i = System.Array.IndexOf(Groups[g].styles, style);
                if (i >= 0) return (g, i);
            }
            return (Groups.Length, 0);
        }
    }
}
