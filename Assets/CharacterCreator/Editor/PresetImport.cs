using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SlopCreator.CharacterCreator;
using UnityEditor;
using UnityEngine;

namespace SlopCreator.Characters.Editor
{
    /// <summary>
    /// AI-written preset lists (presets_ai/*.json) -> Assets/CharacterCreator/Presets/*.json: hairstyles that do not exist in the game
    /// yet are swapped for the closest built one (presets_ai/hair_style_mapping.json), tattoo / mark / wardrobe ids become decals and outfit
    /// pieces, and faces get the relaxed resting face every creator character has. Also validates every preset in the project against
    /// what the game really has. Re-run by every pipeline step; files are only rewritten when they change.
    /// </summary>
    static class PresetImport
    {
        const string PresetsDir = "Assets/CharacterCreator/Presets";
        public const string LineupFile = "concept_lineup";

        static readonly (string source, string target)[] Lists =
        {
            ("detroit_expansion_24.json", "detroit_expansion"),
            ("npc_presets.json", "detroit_npcs"),
        };

        /// <summary>A list's presets with the extra fields AI lists carry.</summary>
        [Serializable]
        class Source : CharacterRecipe
        {
            public List<string> tattooIds = new List<string>();
            public List<string> skinDecalIds = new List<string>();
            public List<string> wardrobeIds = new List<string>();
        }

        [Serializable] class SourceList { public List<Source> presets = new List<Source>(); }

        static string RepoRoot => Directory.GetParent(Application.dataPath)!.Parent!.FullName;
        static string ReadText(string path) => File.ReadAllText(path).TrimStart('﻿');

        // ------------------------------------------------------------------ import

        public static void Import(HairLibrary hair, SkinDecalLibrary decals, ClothingLibrary clothing)
        {
            string dir = Path.Combine(RepoRoot, "presets_ai");
            var taken = new HashSet<string>(Load(LineupFile).Select(r => r.id));
            var mapping = StyleMapping(Path.Combine(dir, "hair_style_mapping.json"));
            foreach (var (source, target) in Lists)
            {
                string path = Path.Combine(dir, source);
                if (!File.Exists(path)) continue;
                var list = JsonUtility.FromJson<SourceList>(ReadText(path));
                var result = new CharacterRecipeList();
                foreach (var s in list.presets)
                    if (taken.Add(s.id)) result.presets.Add(Convert(s, hair, decals, clothing, mapping)); // the concept lineup stays as tuned
                string json = JsonUtility.ToJson(result, true).Replace("\r\n", "\n") + "\n";
                string asset = $"{PresetsDir}/{target}.json";
                if (!File.Exists(asset) || File.ReadAllText(asset).Replace("\r\n", "\n") != json)
                {
                    File.WriteAllText(asset, json);
                    AssetDatabase.ImportAsset(asset, ImportAssetOptions.ForceUpdate);
                    Debug.Log($"[SlopCreator] presets: {source} -> {asset} ({result.presets.Count})");
                }
            }
        }

        /// <summary>style -> built style ("" = painted) from hair_style_mapping.json. JsonUtility has no dictionaries: the few fields are
        /// read straight from the text.</summary>
        static Dictionary<string, string> StyleMapping(string path)
        {
            var map = new Dictionary<string, string>();
            if (!File.Exists(path)) return map;
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(ReadText(path),
                         "\"(\\w+)\"\\s*:\\s*\\{\\s*\"resolvedFbx\"\\s*:\\s*(?:\"(\\w+)\"|null)"))
                map[m.Groups[1].Value] = m.Groups[2].Value;
            return map;
        }

        static CharacterRecipe Convert(Source s, HairLibrary hair, SkinDecalLibrary decals, ClothingLibrary clothing, Dictionary<string, string> mapping)
        {
            var r = CharacterRecipe.FromJson(JsonUtility.ToJson(s));
            if (r.bodyType != "Female") r.bodyType = "Male";
            bool female = r.bodyType == "Female";
            r.heightScale = Mathf.Clamp(r.heightScale, CharacterRecipeApplier.MinHeight, CharacterRecipeApplier.MaxHeight);
            bool Built(string style) => hair != null && hair.FindEntry(style, r.bodyType)?.HasModel == true;

            // hair: painted cuts keep their own fade; the short ones with a 3D version use it; unbuilt styles take the closest built one
            string style = r.hair.style ?? "bald";
            if (style == "waves" && Built("waves_360")) style = "waves_360";
            else if (style == "buzz" && Built("buzz_fade")) style = "buzz_fade";
            else if (style == "drop_fade") style = "high_fade";
            else if (CreatorCatalog.Painted(style) == null && !Built(style))
                style = mapping.TryGetValue(style, out var m) && m.Length > 0 && Built(m) ? m : female ? "twa" : "buzz";
            // gray and blond hair painted on the scalp reads as a swim cap: a thin 3D cut there
            if ((style == "buzz" || style == "taper_fade" || style == "high_fade") && Built("buzz_fade") &&
                ColorUtility.TryParseHtmlString(r.hair.color ?? "", out var tint) && tint.grayscale > 0.28f) style = "buzz_fade";
            float lineUp = r.hair.lineUp;
            bool keepPaint = style == r.hair.style && CreatorCatalog.Painted(style) != null;
            r.hair.style = style;
            if (!keepPaint)
            {
                CreatorCatalog.ApplyPaintedDefaults(r.hair, style); // the painted scalp the creator gives this style
                if (HairStyles.IsShortCut(style)) r.hair.lineUp = lineUp;
            }

            // hairline height & shape (both men and women, when the list doesn't set them): stable spread from id,
            // higher / more receding on older men, so NPCs don't all share one forehead and hairline
            if (Mathf.Approximately(r.hair.hairline, 0f))
            {
                float h01 = (Hash(r.id + "/hairline") % 100) / 100f;
                r.hair.hairline = female
                    ? (float)Math.Round(Mathf.Clamp((h01 - 0.50f) * 1.05f, -1f, 1f), 2)
                    : (float)Math.Round(Mathf.Clamp((h01 - 0.40f) * 1.25f + (r.age >= 38 ? 0.28f : 0f), -1f, 1f), 2);
            }
            if (string.IsNullOrEmpty(r.hair.hairlineShape))
            {
                int hs = Hash(r.id + "/hlshape") % 100;
                if (female)
                {
                    r.hair.hairlineShape = hs < 38 ? "" : hs < 72 ? HairStyles.HairlineRounded
                        : hs < 86 ? HairStyles.HairlineStraight : HairStyles.HairlineWidowsPeak;
                }
                else
                {
                    int recCut = r.age >= 36 ? 70 : 86;
                    r.hair.hairlineShape = hs < 34 ? "" : hs < 60 ? HairStyles.HairlineStraight
                        : hs < 74 ? HairStyles.HairlineRounded : hs < recCut ? HairStyles.HairlineWidowsPeak
                        : HairStyles.HairlineReceding;
                }
            }

            // facial hair: an explicit style, as the creator saves it
            if (female) BeardStyles.ApplyTo(r.beard, BeardStyles.None);
            else if (string.IsNullOrEmpty(r.beard.style)) r.beard.style = BeardStyles.Infer(r.beard);

            // the relaxed resting face of the tuned presets (the bare GoE sculpt stares and has a pinched nose)
            bool Has(params string[] names) => r.shapes.Any(x => names.Contains(x.name));
            void Add(string n, float v)
            {
                if (!Has(n)) r.shapes.Add(new ShapeValue { name = n, value = v });
            }
            bool elder = r.age >= 50;
            // men: a face type picked from the id (stable: the same NPC always gets the same face), for every slider the list
            // didn't set itself, so AI presets are different men rather than one face in different skin tones and haircuts.
            // A list that sets its own ancestry keeps it. Under 35 never the older "rugged" type.
            if (!female)
            {
                bool ownAncestry = Has("FaceBlackFace", "FaceIndianFace", "FaceJapanFace");
                // light skin and no ancestry in the list: no Black features from the type (a white man with a broad nose and full lips)
                bool light = !ownAncestry && r.skinTone < 0.35f;
                var types = CreatorCatalog.MaleFaceTypes.Where(t => (t.id != "rugged" || r.age >= 35) &&
                    !(light && (t.id == "full_features" || t.id == "wide_set" || t.id == "broad"))).ToArray();
                var type = types[Hash(r.id) % types.Length];
                // a feature the list shapes itself (nose width, jaw...) keeps the list's look: the type only adds half there,
                // and never its opposite face outline
                var ownGroups = new HashSet<string>(r.shapes.Where(x => x.value > 0.05f).Select(x => CreatorCatalog.GroupOf(x.name)).Where(g => g != null));
                foreach (var (shape, value) in type.shapes)
                {
                    if (ownAncestry && (shape == "FaceBlackFace" || shape == "FaceIndianFace" || shape == "FaceJapanFace")) continue;
                    if (light && shape == "FaceBlackFace") continue;
                    if (shape == "FaceRoundFace" && Has("FaceLongFace") || shape == "FaceLongFace" && Has("FaceRoundFace")) continue;
                    var group = CreatorCatalog.GroupOf(shape);
                    if (value > 0f) Add(shape, group != "Ancestry" && ownGroups.Contains(group) ? 0.5f * value : value);
                }
            }
            // men: CreatorCatalog.MaleLook (light lids and brows, a light sculpt: the old values made every man look stylized
            // and angry)
            if (!Has("FaceMasculineSculpt", "FaceChiseledModel"))
                Add(female ? "FaceChiseledModel" : "FaceMasculineSculpt", female ? (elder ? 0.1f : FemaleLook.Chiseled) : elder ? MaleLook.SculptElder : MaleLook.Sculpt);
            if (female && !Has("FaceNoseSmall", "FaceNoseSnub", "FaceNoseNarrow")) Add("FaceSculptedNose", FemaleLook.SculptedNose);
            if (!Has("FaceForeheadTall", "FaceForeheadShort"))
            {
                float fh = ((Hash(r.id + "/fh_h") % 100) / 100f - 0.48f) * 1.25f;
                if (fh > 0.08f) Add("FaceForeheadTall", Mathf.Min(0.75f, fh));
                else if (fh < -0.08f) Add("FaceForeheadShort", Mathf.Min(0.65f, -fh));
            }
            if (!Has("FaceForeheadWide", "FaceForeheadNarrow"))
            {
                float fw = ((Hash(r.id + "/fh_w") % 100) / 100f - 0.50f) * 1.15f;
                if (fw > 0.08f) Add("FaceForeheadWide", Mathf.Min(0.65f, fw));
                else if (fw < -0.08f) Add("FaceForeheadNarrow", Mathf.Min(0.55f, -fw));
            }
            if (!Has("FaceBrowUp")) Add("FaceBrowDown", female ? FemaleLook.BrowDown : MaleLook.BrowDown);
            float lids = female ? FemaleLook.Blink : MaleLook.Blink, squint = female ? FemaleLook.Squint : MaleLook.Squint;
            Add("eyeBlinkLeft", lids);
            Add("eyeBlinkRight", lids);
            Add("eyeSquintLeft", squint);
            Add("eyeSquintRight", squint);
            // body build (CreatorCatalog.BodyTypes): a list that names a build but sets none of the build sliders gets that build's
            // body; the lists' own body shapes stay as written, inside the realistic limits; the recipe records the build it reads as
            var named = CreatorCatalog.BodyTypeById(r.build);
            if (named != null && !r.shapes.Any(x => CreatorCatalog.BodyTypeShapes.Contains(x.name) && x.value > 0f))
                foreach (var kv in CreatorCatalog.BodyTypeValues(named, r.bodyType))
                    if (kv.Value > 0f) Add(kv.Key, kv.Value);
            var bodyValues = r.shapes.Where(x => x.name.StartsWith("Body", StringComparison.Ordinal)).GroupBy(x => x.name)
                .ToDictionary(g => g.Key, g => g.Last().value);
            CreatorCatalog.ClampBody(bodyValues, r.bodyType);
            foreach (var x in r.shapes)
            {
                float max = CreatorCatalog.DefFor(x.name)?.MaxFor(x.name) ?? 1f;
                if (bodyValues.TryGetValue(x.name, out var b)) x.value = b;
                x.value = (float)Math.Round(Mathf.Clamp(x.value, 0f, max), 3);
            }
            r.shapes.RemoveAll(x => x.value <= 0f);
            r.build = CreatorCatalog.ClassifyBuild(n => r.shapes.FirstOrDefault(x => x.name == n)?.value ?? 0f, r.bodyType);

            // tattoos and marks: each in its own spot, sides varied from person to person
            r.decals = new List<DecalSetting>();
            var used = new HashSet<string>();
            bool leftFirst = Hash(r.id) % 2 == 0;
            foreach (var id in (s.tattooIds ?? new List<string>()).Concat(s.skinDecalIds ?? new List<string>()))
            {
                var e = decals != null ? decals.Find(id) : null;
                if (e == null)
                {
                    Debug.LogWarning($"[SlopCreator] preset {r.id}: no decal '{id}'");
                    continue;
                }
                string spot = leftFirst ? DecalPlacements.OtherSide(e.placement) : e.placement;
                foreach (var option in new[] { spot, DecalPlacements.OtherSide(spot) }.Concat(NextSpots(spot)))
                    if (e.kind != SkinDecalLibrary.Kind.Tattoo || used.Add(option))
                    {
                        spot = option;
                        break;
                    }
                r.decals.Add(new DecalSetting { id = id, placement = spot });
            }
            r.outfit = new List<OutfitSetting>();
            foreach (var id in s.wardrobeIds ?? new List<string>())
            {
                var item = clothing != null ? clothing.Find(id) : null;
                if (item == null || !item.Fits(r.bodyType)) continue;
                r.outfit.Add(new OutfitSetting { id = id });
                // the jewelry kit used to carry the earrings (hoops for women, studs for men); they are pieces of their own now
                string ears = r.bodyType == "Female" ? "earrings_gold_hoops" : "earrings_diamond_studs";
                if (id == "jewelry_chain_hoops_grillz" && clothing.Find(ears) != null && !(s.wardrobeIds ?? new List<string>()).Contains(ears))
                    r.outfit.Add(new OutfitSetting { id = ears });
            }
            return r;
        }

        static IEnumerable<string> NextSpots(string spot)
        {
            if (spot.StartsWith("forearm")) return new[] { "forearm_inner_right", "forearm_inner_left", "upper_arm_right", "upper_arm_left" };
            if (spot.StartsWith("neck")) return new[] { "nape", "neck_front" };
            if (spot.StartsWith("chest")) return new[] { "belly", "upper_back" };
            if (spot == "upper_back") return new[] { "lower_back" };
            return Array.Empty<string>();
        }

        static int Hash(string s)
        {
            int h = 17;
            foreach (char c in s ?? "") h = (h * 31 + c) & 0x7fffffff;
            return h;
        }

        // ------------------------------------------------------------------ read + validate

        static List<CharacterRecipe> Load(string file)
        {
            var ta = AssetDatabase.LoadAssetAtPath<TextAsset>($"{PresetsDir}/{file}.json");
            return ta != null ? CharacterCreatorController.ParseRecipes(ta.text) : new List<CharacterRecipe>();
        }

        /// <summary>The six concept characters: the previews' standard cast.</summary>
        public static List<CharacterRecipe> Lineup() => Load(LineupFile);

        /// <summary>Every shared preset file (the concept lineup first), by file name. Only the folder itself: Presets/PhotoMatch holds
        /// likenesses (gitignored, never packaged or put in the character database) and stays out of the report and sheets on purpose.</summary>
        public static List<(string file, CharacterRecipe recipe)> All() =>
            AssetDatabase.FindAssets("t:TextAsset", new[] { PresetsDir }).Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => p.EndsWith(".json") && Path.GetDirectoryName(p)!.Replace('\\', '/') == PresetsDir)
                .Select(Path.GetFileNameWithoutExtension)
                .OrderBy(f => f == LineupFile ? "" : f, StringComparer.Ordinal)
                .SelectMany(f => Load(f).Select(r => (f, r))).ToList();

        /// <summary>What is wrong with a preset (nothing = valid): everything it names must exist, every number must be in range.</summary>
        public static List<string> Check(CharacterRecipe r, GameObject prefab, HairLibrary hair, SkinDecalLibrary decals, ClothingLibrary clothing)
        {
            var bad = new List<string>();
            void Range(string what, float v, float min, float max)
            {
                if (float.IsNaN(v) || v < min - 1e-4f || v > max + 1e-4f) bad.Add($"{what} {v} is outside {min}..{max}");
            }
            if (string.IsNullOrEmpty(r.id)) bad.Add("no id");
            if (string.IsNullOrEmpty(r.displayName)) bad.Add("no displayName");
            if (r.bodyType != "Male" && r.bodyType != "Female") bad.Add($"bodyType '{r.bodyType}'");
            Range("heightScale", r.heightScale, CharacterRecipeApplier.MinHeight, CharacterRecipeApplier.MaxHeight);
            Range("skinTone", r.skinTone, 0f, 1f);
            Range("undertone", r.undertone, -1f, 1f);
            Range("redness", r.redness, 0f, 1f);
            Range("lipTint", r.lipTint, -1f, 1f);
            Range("oiliness", r.oiliness, 0f, 1f);
            Range("roughness", r.roughness, -1f, 1f);
            Range("hair.hairline", r.hair.hairline, -1f, 1f);
            Range("beard.shadow", r.beard.shadow, -1f, 1f);
            foreach (var (what, v) in new[]
            {
                ("hair.density", r.hair.density), ("hair.fadeHeight", r.hair.fadeHeight), ("hair.fadeMin", r.hair.fadeMin), ("hair.waves", r.hair.waves),
                ("hair.lineUp", r.hair.lineUp), ("beard.mustache", r.beard.mustache), ("beard.chin", r.beard.chin), ("beard.jaw", r.beard.jaw), ("beard.density", r.beard.density),
            }) Range(what, v, 0f, 1f);
            if (!ColorUtility.TryParseHtmlString(r.hair.color ?? "", out _)) bad.Add($"hair.color '{r.hair.color}'");
            if (!ColorUtility.TryParseHtmlString(r.beard.color ?? "", out _)) bad.Add($"beard.color '{r.beard.color}'");
            if (CreatorCatalog.Painted(r.hair.style) == null && hair != null && hair.FindEntry(r.hair.style, r.bodyType)?.HasModel != true)
                bad.Add($"hairstyle '{r.hair.style}' is not built for {r.bodyType}");
            if (!string.IsNullOrEmpty(r.beard.style) && !BeardStyles.TryGet(r.beard.style, out _) &&
                !(r.beard.style == PhotoBeard.Style && PhotoBeard.Wanted(r)))   // a photo beard has no fixed zones, so no BeardStyles entry
                bad.Add($"beard style '{r.beard.style}'");
            if (prefab != null)
            {
                var look = prefab.GetComponent<CharacterAppearance>();
                if (look != null && look.eyeTextures.Length > 0 && !look.eyeTextures.Any(t => t != null && t.name.EndsWith("_" + r.eyeColor)))
                    bad.Add($"eye color '{r.eyeColor}'");
                var body = BodyBind.BodyRenderer(prefab);
                if (body != null)
                {
                    var have = new HashSet<string>(Enumerable.Range(0, body.sharedMesh.blendShapeCount).Select(i => CharacterBlendshapes.CleanName(body.sharedMesh.GetBlendShapeName(i))));
                    foreach (var s in r.shapes)
                    {
                        if (!have.Contains(s.name)) bad.Add($"shape '{s.name}' does not exist on {r.bodyType}");
                        Range("shape " + s.name, s.value, 0f, 1f);
                    }
                }
            }
            foreach (var twice in r.shapes.GroupBy(s => s.name).Where(g => g.Count() > 1)) bad.Add($"shape '{twice.Key}' is listed {twice.Count()} times");
            // the body: a known build (optional field) and the realistic limits of the Body tab
            if (!string.IsNullOrEmpty(r.build) && CreatorCatalog.BodyTypeById(r.build) == null) bad.Add($"build '{r.build}'");
            float BodyValue(string n) => r.shapes.FirstOrDefault(s => s.name == n)?.value ?? 0f;
            foreach (var s in r.shapes.Where(s => s.name.StartsWith("Body", StringComparison.Ordinal)))
                if (s.value > CreatorCatalog.BodyRoom(s.name, BodyValue, r.bodyType) + 1e-3f)
                    bad.Add($"body shape {s.name} {s.value} is past its realistic limit {CreatorCatalog.BodyRoom(s.name, BodyValue, r.bodyType):0.###} with the other body shapes");
            foreach (var d in r.decals)
            {
                if (decals != null && decals.Find(d.id) == null) bad.Add($"decal '{d.id}'");
                if (!string.IsNullOrEmpty(d.placement) && DecalPlacements.Find(d.placement) == null) bad.Add($"decal placement '{d.placement}'");
            }
            foreach (var o in r.outfit)
                if (clothing != null)
                {
                    var item = clothing.Find(o.id);
                    if (item == null) bad.Add($"clothing '{o.id}'");
                    else if (!item.Fits(r.bodyType)) bad.Add($"clothing '{o.id}' is not cut for {r.bodyType}");
                }
            return bad;
        }
    }
}
