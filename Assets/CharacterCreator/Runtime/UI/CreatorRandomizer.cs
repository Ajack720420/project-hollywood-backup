using System;
using System.Collections.Generic;
using System.Linq;
using SlopCreator.Characters;
using UnityEngine;

namespace SlopCreator.CharacterCreator
{
    /// <summary>
    /// "Randomize": a believable new face, body, skin, hair and beard for the current body type. Tuned toward the
    /// game's focus (young Black men and women in Detroit) but able to land on any tone or ancestry blend. Values
    /// stay gentle (most face sliders untouched or low), so a random character never looks broken. Men start from one of
    /// the face types and get the detailed face shapes on top, so they differ in features, not only in skin and hair.
    /// </summary>
    public static class CreatorRandomizer
    {
        // mesh styles only join the draw when they are imported for the body (work/men_hair_plan.md weights)
        static readonly (string style, float weight)[] MaleHair =
        {
            // Painted fades & waves (most common in Detroit)
            ("taper_fade", 3f), ("waves", 2.8f), ("drop_fade", 2.5f), ("burst_fade", 2f), ("low_fade", 2f),
            ("temple_taper", 1.8f), ("skin_fade_waves", 2f), ("waves_720", 1.5f), ("caesar", 1.2f),
            ("high_fade", 1.2f), ("buzz", 1.5f), ("bald", 0.7f),
            // 3D short cuts
            ("buzz_fade", 1.8f), ("waves_360", 2.2f), ("short_crop", 1.2f),
            // Black men's mesh styles (existing + 2026-12-01 men's pass)
            ("sponge_twists", 2f), ("locs_fade", 2f), ("starter_locs", 1.6f), ("cornrows_straight", 1.8f),
            ("twists_fade", 1.6f), ("cornrows_fade", 1.4f), ("blowout_taper", 1.4f), ("comb_coils", 1f),
            ("plaits_short", 1f), ("locs_updo", 1f), ("locs_mohawk", 0.8f), ("two_strand_ponytail", 0.7f),
            ("twists", 1.5f), ("freeform_locs", 1.8f), ("short_locs", 1.5f), ("high_top", 0.8f), ("flat_top", 0.6f),
            ("cornrows", 1f), ("cornrows_zigzag", 0.9f), ("stitch_braids", 0.8f), ("twa", 0.8f), ("afro", 0.7f),
            ("afro_fade", 1.6f), ("curly_top_fade", 1.6f), ("faux_hawk", 0.8f), ("coily_natural", 0.5f),
            ("box_braids", 0.4f), ("jheri_curl", 0.5f), ("s_curl", 0.6f), ("wavy_top", 0.5f), ("pompadour", 0.4f),
            ("man_bun", 0.5f),
            // White & Mexican/Chicano styles (present, rarer in the Detroit pool; boosted on light skin below)
            ("broccoli_perm", 0.4f), ("mullet_modern", 0.4f), ("edgar_cut", 0.4f), ("slick_back", 0.4f),
        };

        // Light-skin bonus weights for the four non-Black styles + wavy/pompadour cuts
        static readonly HashSet<string> LightSkinBoostStyles = new HashSet<string>
        {
            "broccoli_perm", "mullet_modern", "edgar_cut", "slick_back", "wavy_top", "pompadour", "man_bun",
        };

        static readonly HashSet<string> TipDyeMaleStyles = new HashSet<string>
        {
            "twists", "twists_fade", "sponge_twists", "freeform_locs", "short_locs", "starter_locs", "locs_fade",
            "locs_updo", "locs_mohawk", "curly_top_fade", "comb_coils", "plaits_short", "two_strand_ponytail",
        };

        static readonly (string style, float weight)[] FemaleHair =
        {
            ("knotless_braids", 3f), ("box_braids", 2f), ("afro_puff", 2f), ("ponytail_sleek", 2f), ("twa", 1.5f),
            ("afro", 1f), ("afro_large", 1f), ("twists", 1f), ("cornrows", 1f), ("freeform_locs", 1f), ("buzz", 0.3f),
            ("silk_press", 2f), ("body_wave", 2f), ("bob", 1.5f), ("bun_sleek", 1.5f),
            // the extra styles (2026-12-01), and the short cuts some women wear too (work/hair_plan.md quick win)
            ("goddess_braids", 1.5f), ("feed_in_braids", 1.5f), ("stitch_braids", 1f), ("senegalese_twists", 2f), ("bantu_knots", 1f),
            ("short_locs", 1f), ("faux_locs", 1.5f), ("coily_natural", 2f), ("curly_afro", 1.2f), ("curly_puff", 1.5f),
            ("curly_pixie", 1f), ("curly_long", 1.5f), ("curly_bob", 1.2f), ("loose_waves", 1.2f), ("silk_press_side", 1.5f),
            ("bob_side", 1f), ("bob_bangs", 1f), ("curtain_bangs", 1.2f), ("sew_in", 1.5f), ("ponytail_low", 1.2f), ("bun_high", 1.2f),
            ("space_buns", 0.8f), ("high_top", 0.3f), ("buzz_fade", 0.4f), ("waves_360", 0.3f), ("short_crop", 0.3f),
            // unisex additions from the men's pass (sponge twists, starter locs, locs with fade, burst fade)
            ("sponge_twists", 0.6f), ("starter_locs", 0.8f), ("locs_fade", 0.6f), ("burst_fade", 0.3f),
            // straight, wavy, layered & casual updo styles (2026-12-07)
            ("beach_waves", 1.2f), ("long_layers", 1.2f), ("wolf_cut", 0.8f), ("messy_bun", 1.0f),
            ("half_up_waves", 1.0f), ("french_braids", 0.9f), ("long_lob", 1.0f), ("pixie_straight", 0.6f),
        };

        // Light-skin bonus weights for straight/wavy/layered/casual updo women's styles
        static readonly HashSet<string> LightSkinBoostFemaleStyles = new HashSet<string>
        {
            "beach_waves", "long_layers", "wolf_cut", "messy_bun", "half_up_waves", "french_braids",
            "long_lob", "pixie_straight", "curtain_bangs", "loose_waves", "bob_side", "bob_bangs",
        };

        static readonly (string eye, float weight)[] Eyes =
        {
            ("DarkBrown", 4f), ("VeryDarkBrown", 2f), ("Brown", 3f), ("LightBrown", 1f), ("Hazel", 1f),
            ("Amber", 0.6f), ("Green", 0.4f), ("Gray", 0.3f), ("Blue", 0.3f),
        };

        // CreatorCatalog.BodyTypes: mostly average, the three others about as often as each other
        static readonly (string build, float weight)[] MaleBuilds =
            { ("average", 4f), ("skinny", 1.5f), ("muscular", 1.5f), ("heavy", 1.5f) };

        static readonly (string build, float weight)[] FemaleBuilds =
            { ("average", 4f), ("skinny", 1.5f), ("muscular", 1f), ("heavy", 1.5f) };

        // CreatorCatalog.MaleFaceTypes: the default "classic" a little more often, the older rugged one less
        static readonly (string type, float weight)[] MaleFaceTypes =
        {
            ("classic", 2f), ("chiseled", 1.2f), ("baby_face", 1f), ("broad", 1f), ("long_lean", 1f), ("full_features", 1f),
            ("angular", 0.8f), ("rugged", 0.5f), ("pretty_boy", 1f), ("light_features", 0.6f), ("square", 1f), ("wide_set", 0.8f),
        };

        /// <summary>Detailed shapes that move the scalp (head size / shape, forehead, temples). Every hair model must carry follow
        /// keys for them, or the hair stays put while the skull moves under it (CreatorPolishTests.Hair_FollowsTheSkullSliders).
        /// The women's styles got them with the female hair rebuild of 2026-12-03; before that random women skipped these.</summary>
        public static bool MovesScalp(string shape) =>
            shape.StartsWith("FaceHead") || shape.StartsWith("FaceForehead") || shape.StartsWith("FaceTemples");

        // CreatorCatalog.FemaleFaceTypes: weighted toward young Detroit women, with mature and alternate ancestry rarer
        static readonly (string type, float weight)[] FemaleFaceTypes =
        {
            ("classic", 2f), ("sculpted", 1.5f), ("soft_round", 1.3f), ("long_oval", 1.2f), ("full_features", 1.2f),
            ("heart_shaped", 1.2f), ("strong_jaw", 0.9f), ("mature", 0.45f), ("light_features", 0.7f), ("almond_eyes", 0.7f),
        };

        static readonly (string style, float weight)[] Beards =
            {
                ("stubble", 3f), ("light_stubble", 1.5f), ("heavy_stubble", 2f), ("goatee", 2f), ("full", 1.5f), ("short_boxed", 1.5f),
                ("lined_full", 1.5f), ("circle", 1f), ("chinstrap", 0.6f), ("chinstrap_mustache", 0.6f), ("mustache", 0.6f),
                ("full_coily", 0.5f), ("patchy", 0.6f), ("van_dyke", 0.4f), ("balbo", 0.4f), ("horseshoe", 0.3f), ("full_long", 0.3f),
                ("soul_patch", 0.3f), ("pencil", 0.2f), ("mutton_chops", 0.15f),
            };

        // sliders that pinch the nose or hollow the cheeks: kept low in random faces (together with the nose sculpt they
        // narrowed noses into a pinched tip)
        static readonly Dictionary<string, float> RandomCaps = new Dictionary<string, float>
        {
            ["FaceNoseNarrow"] = 0.22f, ["FaceNoseSmall"] = 0.25f, ["FaceCheekbones"] = 0.35f,
        };

        // face sliders the randomizer may nudge (ancestry, sculpt and resting face are set on their own)
        static readonly string[] Handled =
        {
            "FaceBlackFace", "FaceIndianFace", "FaceJapanFace", "FaceMasculineSculpt", "FaceChiseledModel",
            "FaceSculptedNose", "FaceOldFace", "FaceFlattenFace", "FaceStretchFace", "FaceSymmetry", "FaceBrowDown",
            "eyeBlinkLeft", "eyeSquintLeft",
        };

        /// <summary>Fill <paramref name="r"/> with random looks for its body type. Keeps name, id and story fields.</summary>
        /// <param name="meshStyles">hairstyle meshes available for this body (HairLibrary)</param>
        /// <param name="eyeColors">iris textures available for this body</param>
        public static void Fill(CharacterRecipe r, ICollection<string> meshStyles, ICollection<string> eyeColors, System.Random rng)
        {
            r.personalFace = new PersonalFaceSetting(); // somebody new, not the person from the photo
            r.photoSkin = new PhotoSkinSetting();
            r.photoBeard = new PhotoBeardSetting();
            bool female = r.bodyType == "Female";
            float F(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            bool Chance(float p) => rng.NextDouble() < p;

            r.skinTone = Chance(0.8f) ? F(0.45f, 1f) : F(0f, 1f);
            r.undertone = F(-0.3f, 0.7f);
            r.redness = F(0.05f, 0.3f);
            r.lipTint = F(-0.3f, 0.4f);
            r.oiliness = F(0.3f, 0.75f);
            r.roughness = F(-0.35f, 0.35f);
            r.heightScale = F(0.94f, 1.06f);
            var eyes = Eyes.Where(e => eyeColors == null || eyeColors.Count == 0 || eyeColors.Contains(e.eye)).ToArray();
            if (eyes.Length > 0) r.eyeColor = Pick(eyes, rng);

            var shapes = new Dictionary<string, float>();
            void S(string n, float v) => shapes[n] = Mathf.Clamp01(v);

            var typeShapes = new HashSet<string>();
            if (female)
            {
                // women: one of the female face types (CreatorCatalog.FemaleFaceTypes), gently varied so randomized women
                // are distinct people rather than variations of one face
                var type = Pick(FemaleFaceTypes, rng);
                foreach (var kv in CreatorCatalog.FaceTypeValues(CreatorCatalog.FemaleFaceType(type) ?? CreatorCatalog.FemaleFaceTypes[0], "Female"))
                {
                    if (kv.Value <= 0f) continue;
                    float max = CreatorCatalog.DefFor(kv.Key)?.MaxFor(kv.Key) ?? 1f;
                    S(kv.Key, Mathf.Min(kv.Value * F(0.75f, 1.2f), max));
                    typeShapes.Add(kv.Key);
                }
                if (r.skinTone < 0.3f && Chance(0.75f)) S("FaceBlackFace", F(0f, 0.2f));
                else if (Chance(0.18f))
                {
                    S("FaceBlackFace", F(0f, 0.35f));
                    if (Chance(0.5f)) S("FaceIndianFace", F(0.1f, 0.55f));
                    else S("FaceJapanFace", F(0.1f, 0.5f));
                }
            }
            else
            {
                // men: one of the face types (CreatorCatalog.MaleFaceTypes), each value varied, so random men are clearly
                // different people instead of one face in different skin tones and haircuts; sometimes another ancestry
                var type = Pick(MaleFaceTypes, rng);
                foreach (var kv in CreatorCatalog.FaceTypeValues(CreatorCatalog.MaleFaceType(type) ?? CreatorCatalog.MaleFaceTypes[0], "Male"))
                {
                    if (kv.Value <= 0f) continue;
                    float max = CreatorCatalog.DefFor(kv.Key)?.MaxFor(kv.Key) ?? 1f;
                    S(kv.Key, Mathf.Min(kv.Value * F(0.75f, 1.2f), max));
                    typeShapes.Add(kv.Key);
                }
                if (r.skinTone < 0.3f && Chance(0.75f)) S("FaceBlackFace", F(0f, 0.15f));
                else if (Chance(0.18f))
                {
                    S("FaceBlackFace", F(0f, 0.3f));
                    if (Chance(0.5f)) S("FaceIndianFace", F(0.15f, 0.5f));
                    else S("FaceJapanFace", F(0.1f, 0.45f));
                }
            }
            // a few small extra nudges on top (fewer and smaller since the face type already sets the main features)
            foreach (var def in CreatorCatalog.FaceAncestry.Concat(CreatorCatalog.Nose).Concat(CreatorCatalog.JawCheeksMouth)
                         .Concat(CreatorCatalog.EyesBrowsEars).SelectMany(s => s.sliders))
            {
                // (the detailed sliders, on both bodies since the female face pass, have their own draw below)
                if (CreatorCatalog.IsDetailed(def)) continue;
                if (Handled.Contains(def.Key) || typeShapes.Contains(def.Key) || !Chance(female ? 0.25f : 0.2f)) continue;
                float v = F(0f, def.max * (female ? 0.3f : 0.25f));
                if (RandomCaps.TryGetValue(def.Key, out var cap)) v = Mathf.Min(v, cap);
                foreach (var s in def.shapes) S(s, v);
            }
            // detailed face shapes (tools/blender_scripts/face_shapes.py, both sexes since 2026-12-02) on top of the type,
            // each pair to one side or the other, so two characters of one type still have distinct noses, lips, jaws and eyes
            foreach (var def in CreatorCatalog.AllShapeDefs().Where(CreatorCatalog.IsDetailed))
            {
                if (typeShapes.Overlaps(def.AllShapes) || !Chance(female ? 0.28f : 0.35f)) continue;
                bool neg = def.IsPair && Chance(0.5f);
                float v = F(0.08f, female ? 0.42f : 0.50f) * (neg ? def.negMax : def.max);
                foreach (var s in neg ? def.negShapes : def.shapes) S(s, v);
            }
            // Forehead height & width variety on top of the face type so characters never share the same forehead size
            if (!shapes.ContainsKey("FaceForeheadTall") && !shapes.ContainsKey("FaceForeheadShort") && Chance(0.75f))
            {
                float fh = F(-0.65f, 0.75f);
                if (fh >= 0f) S("FaceForeheadTall", fh); else S("FaceForeheadShort", -fh);
            }
            if (!shapes.ContainsKey("FaceForeheadWide") && !shapes.ContainsKey("FaceForeheadNarrow") && Chance(0.65f))
            {
                float fw = F(-0.55f, 0.65f);
                if (fw >= 0f) S("FaceForeheadWide", fw); else S("FaceForeheadNarrow", -fw);
            }
            // relaxed lids: never the wide-open stare, never half-closed (men around CreatorCatalog.MaleLook)
            float lids = female ? F(0.03f, 0.14f) : F(0.04f, 0.16f), squint = female ? F(0.04f, 0.18f) : F(0.05f, 0.22f);   // women too since 2026-11-30 (FemaleLook)
            S("eyeBlinkLeft", lids);
            S("eyeBlinkRight", lids);
            S("eyeSquintLeft", squint);
            S("eyeSquintRight", squint);

            // body: one of the four builds (CreatorCatalog.BodyTypes), anywhere along its own range (a bit heavier or lighter,
            // more or less muscular), inside the realistic limits; women also get a figure about half the time (the old
            // curvy and thick builds)
            string buildId = Pick(female ? FemaleBuilds : MaleBuilds, rng); // draw once (not inside the lookup)
            var build = CreatorCatalog.BodyTypeById(buildId) ?? CreatorCatalog.BodyTypeById("average");
            var body = CreatorCatalog.BodyTypeAt(build, r.bodyType, F(-1f, 1f));
            if (female && Chance(0.5f))
            {
                body["BodyBigHips"] = F(0.15f, 0.5f);
                body["BodyAssLarge"] = F(0.15f, 0.55f);
                if (buildId != "heavy") body["BodyNarrowWaist"] = F(0.05f, 0.35f);
            }
            // women: a bust of their own (every woman had the plain body's)
            if (female)
            {
                float bust = F(0f, 1f);
                if (bust < 0.2f) body["BodyBreastsSmall"] = F(0.15f, 0.6f);
                else if (bust > 0.35f) body["BodySuperBreast"] = F(0.1f, 0.85f);
                if (Chance(0.25f)) body["BodyBreastsSag"] = F(0.1f, 0.45f);
            }
            CreatorCatalog.ClampBody(body, r.bodyType);
            foreach (var kv in body) S(kv.Key, kv.Value);
            r.build = CreatorCatalog.ClassifyBuild(n => body.TryGetValue(n, out var v) ? v : 0f, r.bodyType);

            r.shapes = shapes.Where(kv => kv.Value > 0.005f)
                .Select(kv => new ShapeValue { name = kv.Key, value = (float)Math.Round(kv.Value, 3) }).ToList();

            // hair: painted styles always exist; mesh styles only if imported for this body.
            // In Anime mode, give a strong preference to sculpted shonen anime hairstyles + anime colors;
            // in Realistic mode, stay strictly within realistic Detroit hairstyles.
            var rawPool = (female ? FemaleHair : MaleHair)
                .Where(h => CreatorCatalog.Painted(h.style) != null || meshStyles == null || meshStyles.Contains(h.style));
            // On light skin tones, boost classic straight/wavy/layered cuts for both sexes
            var hairPool = (!female && r.skinTone < 0.38f
                ? rawPool.Select(h => (h.style, LightSkinBoostStyles.Contains(h.style) ? h.weight * 4.5f : h.weight))
                : female && r.skinTone < 0.38f
                    ? rawPool.Select(h => (h.style, LightSkinBoostFemaleStyles.Contains(h.style) ? h.weight * 4.0f : h.weight))
                    : rawPool).ToArray();
            r.hair ??= new HairSettings();
            var animePool = ArtStyles.IsAnime(r.style) && meshStyles != null
                ? HairStyles.AnimeStyles.Where(a => meshStyles.Contains(a.id)).Select(a => (a.id, 1.5f)).ToArray()
                : Array.Empty<(string, float)>();
            if (animePool.Length > 0 && Chance(0.72f))
                r.hair.style = Pick(animePool, rng);
            else
                r.hair.style = hairPool.Length > 0 ? Pick(hairPool, rng) : "taper_fade";
            CreatorCatalog.ApplyPaintedDefaults(r.hair, r.hair.style);
            // hairline height & shape: natural variety for BOTH men and women so nobody shares the same forehead/hairline
            r.hair.hairline = (float)Math.Round(female ? F(-0.55f, 0.55f) : F(-0.55f, 0.80f), 2);
            var hlShapePool = female
                ? new[]
                {
                    (HairStyles.HairlineNatural, 3.8f), (HairStyles.HairlineRounded, 3.2f),
                    (HairStyles.HairlineStraight, 1.4f), (HairStyles.HairlineWidowsPeak, 1.4f),
                    (HairStyles.HairlineReceding, 0.2f),
                }
                : new[]
                {
                    (HairStyles.HairlineNatural, 3.4f), (HairStyles.HairlineStraight, 2.6f),
                    (HairStyles.HairlineRounded, 1.4f), (HairStyles.HairlineWidowsPeak, 1.0f),
                    (HairStyles.HairlineReceding, r.age >= 32 ? 2.8f : 1.4f),
                };
            string pickedHl = Pick(hlShapePool, rng);
            r.hair.hairlineShape = pickedHl == HairStyles.HairlineNatural ? "" : pickedHl;
            if (r.hair.style == "taper_fade" || r.hair.style == "high_fade" || r.hair.style == "low_fade" || r.hair.style == "drop_fade")
                r.hair.waves = Chance(0.32f) ? F(0.4f, 0.9f) : 0f;
            // occasional razor hard part or subtle shaved design on faded men's cuts
            r.hair.hardPart = !female && r.hair.style != "bald" && !HairStyles.IsParted(r.hair.style) && Chance(0.10f)
                ? (Chance(0.65f) ? HairStyles.PartLeft : HairStyles.PartRight) : "";
            r.hair.design = !female && (r.hair.fadeMin < 0.35f && r.hair.fadeHeight > 0.25f) && r.hair.style != "bald" && Chance(0.08f)
                ? (Chance(0.55f) ? "two_lines" : Chance(0.5f) ? "one_line" : Chance(0.5f) ? "swoosh" : "lightning") : "";
            var colors = CreatorCatalog.HairColors;
            if (ArtStyles.IsAnime(r.style) && Chance(0.55f))
                r.hair.color = CreatorCatalog.AnimeHairColors[rng.Next(0, CreatorCatalog.AnimeHairColors.Length)].hex;
            else
                r.hair.color = Chance(0.85f) ? colors[rng.Next(0, 4)].hex : colors[rng.Next(0, colors.Length)].hex;
            // ~10% of men with twists, locs, sponge twists or curly tops get blonde or copper dyed tips
            if (!female && !ArtStyles.IsAnime(r.style) && TipDyeMaleStyles.Contains(r.hair.style) && Chance(0.10f))
            {
                r.hair.tipColor = Chance(0.65f) ? (Chance(0.5f) ? "#B98A4A" : "#CFAE7C") : "#9C4A2A";
                r.hair.tipLength = (float)Math.Round(F(0.24f, 0.48f), 2);
            }
            else
            {
                r.hair.tipColor = "";
                r.hair.tipLength = 0f;
            }

            // facial hair: about half the men
            r.beard ??= new BeardSettings();
            if (!female && Chance(0.55f))
            {
                BeardStyles.ApplyTo(r.beard, Pick(Beards, rng));
                if (r.beard.style != "stubble") r.beard.density = Mathf.Clamp01(r.beard.density + F(-0.1f, 0.1f));
            }
            else BeardStyles.ApplyTo(r.beard, BeardStyles.None);
            r.beard.color = Chance(0.8f) ? r.hair.color : colors[rng.Next(0, 4)].hex;
            // shaving shadow varies from man to man (drawn last so the draws above stay as they were)
            r.beard.shadow = female ? -1f : (float)Math.Round(F(0.2f, 0.6f), 2);
            // long braids, locs and long hair worn one way (HairDrapes): the style's own way (over both shoulders) most often, swept
            // back, now and then over one shoulder (drawn after everything else, so the rest of the draw is unchanged)
            r.hair.drape = HairDrapes.DrapedStyles.Contains(r.hair.style) ? Pick(Drapes, rng) : "";
        }

        static readonly (string drape, float weight)[] Drapes =
            { ("", 0.45f), (HairDrapes.Back, 0.30f), (HairDrapes.Left, 0.125f), (HairDrapes.Right, 0.125f) };

        static string Pick((string, float)[] items, System.Random rng)
        {
            float total = items.Sum(i => i.Item2);
            float x = (float)rng.NextDouble() * total;
            foreach (var (id, w) in items)
            {
                if (x < w) return id;
                x -= w;
            }
            return items[items.Length - 1].Item1;
        }
    }
}
