using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace SlopCreator.Characters.Editor
{
    /// <summary>
    /// Brings the art packs in concept/ into the project: skin decals (concept/tattoos, concept/skin_decals -> Decals/*.png +
    /// SkinDecalLibrary) and the wardrobe blueprint (concept/clothing -> ClothingLibrary). Re-run by every pipeline step; files
    /// are only rewritten when they changed. The decal art is ours (not a purchased asset), so it may be committed.
    /// </summary>
    static class ArtLibraries
    {
        const string DecalDir = "Assets/CharacterCreator/Decals";
        public const string DecalLibraryPath = DecalDir + "/SkinDecalLibrary.asset";
        const string ClothingDir = "Assets/CharacterCreator/Clothing";
        public const string ClothingLibraryPath = ClothingDir + "/ClothingLibrary.asset";

        static string Concept => Path.Combine(Directory.GetParent(Application.dataPath)!.Parent!.FullName, "concept");

        // ------------------------------------------------------------------ decals

        [Serializable] class Tattoo { public string id, label, group, placementCategory, file; public float recommendedWidthCm, opacityLightSkin = 0.86f; public int width = 1, height = 1; }
        [Serializable] class TattooList { public List<Tattoo> decals = new List<Tattoo>(); }
        [Serializable] class Mark { public string id, label, category, zone, albedo, normal; public float recommendedOpacity = 0.75f; }
        [Serializable] class MarkList { public List<Mark> decals = new List<Mark>(); }

        /// <summary>Where a mark sits and how wide its 512 px art is on the skin (the manifest gives only a rough zone).</summary>
        static readonly Dictionary<string, (string placement, float cm)> MarkSpots = new Dictionary<string, (string, float)>
        {
            ["freckles_nose_bridge"] = ("nose_cheeks", 11.5f), ["freckles_cheeks_soft"] = ("cheeks_both", 6.5f),
            ["freckles_full_face"] = ("face_full", 14.5f), ["freckles_shoulder_chest"] = ("shoulders_chest", 34f),
            ["mole_upper_lip"] = ("lip_right", 8f), ["mole_cheekbone"] = ("cheekbone_left", 9f),
            ["mole_cluster_jaw"] = ("jaw_right", 6f), ["mole_temple"] = ("under_eye_left", 9f),
            ["scar_brow_slash"] = ("brow_left", 4.2f), ["scar_cheek_vertical"] = ("cheek_right", 5.6f),
            ["scar_nose_bridge"] = ("nose_bridge", 4.4f), ["scar_lip_nick"] = ("chin_left", 3.4f),
            ["scar_stitched_temple"] = ("temple_right", 5.2f),
            ["aging_forehead_furrows"] = ("forehead", 10.5f), ["aging_crows_feet"] = ("eyes_outer", 3.8f),
            ["aging_under_eye_crepe"] = ("eyes_lower", 3.6f),
        };

        static string TattooSpot(Tattoo t)
        {
            switch (t.id)
            {
                case "icon_laurel_ear": return "behind_ear_right";
                case "icon_undereye_stars": return "under_eye_left";
                case "icon_crescent_stars": return "temple_right";
                case "icon_bolt": return "under_eye_right";
            }
            switch (t.placementCategory)
            {
                case "neck": return "neck_right";
                case "chest": return "chest_center";
                case "back": return "upper_back";
                case "hand": return "hand_right";
                case "face": return "temple_right";
                default: return "forearm_right";
            }
        }

        public static SkinDecalLibrary BuildDecals()
        {
            EnsureFolder("Assets/CharacterCreator", "Decals");
            EnsureFolder(DecalDir, "Tattoos");
            EnsureFolder(DecalDir, "Skin");
            var lib = LoadOrCreate<SkinDecalLibrary>(DecalLibraryPath);
            var before = JsonUtility.ToJson(lib);
            var old = lib.entries.ToDictionary(e => e.id, e => e);
            lib.entries = new List<SkinDecalLibrary.Entry>();
            lib.bakeShader = Shader.Find("Hidden/SlopCreator/DecalBake");

            string tattoos = Path.Combine(Concept, "tattoos"), marks = Path.Combine(Concept, "skin_decals");
            string tattooJson = Path.Combine(tattoos, "tattoos_manifest.json"), markJson = Path.Combine(marks, "skin_decals_manifest.json");
            if (File.Exists(tattooJson))
                foreach (var t in JsonUtility.FromJson<TattooList>(ReadText(tattooJson)).decals)
                    lib.entries.Add(new SkinDecalLibrary.Entry
                    {
                        id = t.id, label = t.label, kind = SkinDecalLibrary.Kind.Tattoo, placement = TattooSpot(t), widthCm = t.recommendedWidthCm * Mathf.Min(1f, t.width / (float)Mathf.Max(1, t.height)), // (the size is the longer side)
                        opacity = t.opacityLightSkin, albedo = Import(Path.Combine(tattoos, t.file), DecalDir + "/Tattoos", false),
                        // healed ink: blue-black under the skin, a share of the skin's own color
                        tintDark = new Vector4(0.10f, 0.115f, 0.135f, 1f), tintLight = new Vector4(0.10f, 0.115f, 0.135f, 1f),
                    });
            if (File.Exists(markJson))
                foreach (var m in JsonUtility.FromJson<MarkList>(ReadText(markJson)).decals)
                {
                    var e = new SkinDecalLibrary.Entry
                    {
                        id = m.id, label = m.label, opacity = m.recommendedOpacity,
                        albedo = Import(Path.Combine(marks, m.albedo), DecalDir + "/Skin", false),
                        normal = string.IsNullOrEmpty(m.normal) ? null : Import(Path.Combine(marks, m.normal), DecalDir + "/Skin", true),
                    };
                    if (MarkSpots.TryGetValue(m.id, out var spot))
                    {
                        e.placement = spot.placement;
                        e.widthCm = spot.cm;
                    }
                    else Debug.LogWarning($"[SlopCreator] decal {m.id}: no spot in ArtLibraries.MarkSpots");
                    switch (m.category)
                    {
                        case "freckles":
                            e.kind = SkinDecalLibrary.Kind.Freckles;
                            e.tintDark = e.tintLight = new Vector4(0.44f, 0.33f, 0.27f, 1f);
                            break;
                        case "beauty_mark":
                            e.kind = SkinDecalLibrary.Kind.BeautyMark;
                            e.tintDark = e.tintLight = new Vector4(0.26f, 0.19f, 0.16f, 1f);
                            e.normalStrength = 0.6f;
                            break;
                        case "scar": // healed: the ridge a little lighter and pinker than the skin, its edges darker
                            e.kind = SkinDecalLibrary.Kind.Scar;
                            e.tintDark = new Vector4(0.72f, 0.60f, 0.58f, 1f);
                            e.tintLight = new Vector4(1.42f, 1.24f, 1.22f, 1f);
                            e.normalStrength = 0.55f;
                            break;
                        default: // wrinkles: the folds sit in their own shade
                            e.kind = SkinDecalLibrary.Kind.Aging;
                            e.tintDark = e.tintLight = new Vector4(0.62f, 0.52f, 0.47f, 1f);
                            e.normalStrength = 0.40f;
                            break;
                    }
                    lib.entries.Add(e);
                }
            lib.entries.RemoveAll(e => e.albedo == null);
            if (lib.entries.Count == 0) lib.entries = old.Values.ToList(); // concept/ missing in this checkout: keep what is imported
            if (JsonUtility.ToJson(lib) != before) EditorUtility.SetDirty(lib);
            AssetDatabase.SaveAssets();
            Debug.Log($"[SlopCreator] skin decals: {lib.entries.Count} ({string.Join(", ", lib.entries.GroupBy(e => e.kind).Select(g => g.Key + " " + g.Count()))})");
            return lib;
        }

        /// <summary>Copy one PNG into the project and import it as decal art (trilinear, clamped or repeating, relief as plain linear data).</summary>
        static Texture2D Import(string source, string dir, bool relief, bool repeatWrap = false)
        {
            string path = dir + "/" + Path.GetFileName(source);
            if (File.Exists(source) && (!File.Exists(path) || !File.ReadAllBytes(path).AsSpan().SequenceEqual(File.ReadAllBytes(source))))
            {
                File.Copy(source, path, true);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            }
            if (!(AssetImporter.GetAtPath(path) is TextureImporter ti)) return null;
            var wantWrap = repeatWrap ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
            if (ti.wrapMode != wantWrap || ti.filterMode != FilterMode.Trilinear || ti.sRGBTexture == relief || ti.npotScale != TextureImporterNPOTScale.None)
            {
                ti.textureType = TextureImporterType.Default;
                ti.sRGBTexture = !relief;
                ti.alphaIsTransparency = !relief;
                ti.mipmapEnabled = true;
                ti.npotScale = TextureImporterNPOTScale.None;
                ti.wrapMode = wantWrap;
                ti.filterMode = FilterMode.Trilinear;
                ti.textureCompression = TextureImporterCompression.CompressedHQ;
                ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        // ------------------------------------------------------------------ clothing

        [Serializable] class Pbr { public string weave; }
        [Serializable] class Way { public string name, hex, brandVariant, accent, accent2; }

        /// <summary>An optional colorway colour (accent / accent2 of the sneakers); clear = the material keeps its own.</summary>
        static Color OptionalColor(string hex) =>
            !string.IsNullOrEmpty(hex) && ColorUtility.TryParseHtmlString(hex, out var c) ? c : Color.clear;
        [Serializable] class BrandMark { public string brandId, placement; }
        [Serializable] class Garment
        {
            public string id, label, slot, bodyType, defaultFit, waistLayerBottom;
            public int layerPriority;
            public List<string> hideZones = new List<string>();
            public Pbr pbr = new Pbr();
            public List<Way> colorways = new List<Way>();
            public bool printed;
            public List<BrandMark> brandDecals;
        }
        [Serializable] class Wardrobe { public List<Garment> items = new List<Garment>(); }

        /// <summary>Colorway names in the blueprint that use a real company's name (none may appear in the game).</summary>
        public static string CleanName(string name) => (name ?? "").Replace("Carhartt ", "Duck ");

        public static ClothingLibrary BuildClothing()
        {
            EnsureFolder("Assets/CharacterCreator", "Clothing");
            EnsureFolder(ClothingDir, "Prints");
            var lib = LoadOrCreate<ClothingLibrary>(ClothingLibraryPath);
            var before = JsonUtility.ToJson(lib);
            string json = Path.Combine(Concept, "clothing", "phase5_wardrobe_blueprint.json");
            if (!File.Exists(json)) return lib;
            lib.items = new List<ClothingLibrary.Item>();
            foreach (var g in JsonUtility.FromJson<Wardrobe>(ReadText(json)).items)
            {
                var mark = g.printed ? g.brandDecals.First() : null;
                var item = new ClothingLibrary.Item
                {
                    id = g.id, label = g.label, layer = g.layerPriority, bodyType = g.bodyType ?? "", fabric = g.pbr?.weave ?? "",
                    slot = Enum.TryParse(g.slot, out ClothingSlot slot) ? slot : ClothingSlot.Accessory,
                    hidesHair = g.hideZones.Contains("ScalpHair"),
                    repeatPrint = mark?.placement == "repeat",
                    alloverPrint = mark?.placement == "allover",
                    // where the models are, not the models (ClothingModels; clothing loads on demand since 2026-12-04)
                    maleResource = ClothingModels.Index("Male", g.id), femaleResource = ClothingModels.Index("Female", g.id),
                    defaultFit = g.defaultFit ?? "",
                    waistLayerBottom = g.waistLayerBottom ?? "",
                };
                if (!string.IsNullOrEmpty(item.defaultFit))
                    foreach (var fit in ClothingLibrary.FitProfiles.Where(f => f != item.defaultFit))
                    {
                        var male = ClothingModels.Index("Male", $"{g.id}__{fit}");
                        var female = ClothingModels.Index("Female", $"{g.id}__{fit}");
                        if (male != "" || female != "") item.fitModels.Add(new ClothingLibrary.FitModel
                            { profile = fit, maleResource = male, femaleResource = female });
                    }
                foreach (var z in g.hideZones) item.hides |= BodyZones.Parse(z);
                // a cropped piece (it covers generic Back but not the stomach, and did not ask for LowerBack explicitly) must not take the bare lower back with it
                if (!g.hideZones.Contains("LowerBack") && (item.hides & BodyZone.LowerBack) != 0 && (item.hides & BodyZone.Belly) == 0) item.hides &= ~BodyZone.LowerBack;
                foreach (var c in g.colorways)
                {
                    Texture2D print = null;
                    if (mark != null)
                    {
                        string file = $"{mark.brandId}_{c.brandVariant}.png";
                        print = Import(Path.Combine(Concept, "brands", "decals", file), ClothingDir + "/Prints", false, item.alloverPrint);
                        if (print == null) throw new FileNotFoundException($"Missing clothing print for {g.id} ({c.name})", file);
                    }
                    item.colorways.Add(new ClothingLibrary.Colorway
                    {
                        name = CleanName(c.name), color = ColorUtility.TryParseHtmlString(c.hex, out var color) ? color : Color.gray,
                        accent = OptionalColor(c.accent), accent2 = OptionalColor(c.accent2),
                        print = print,
                    });
                }
                lib.items.Add(item);
            }
            // (a library saved before the paths still names its models directly: written again so they no longer load with it)
            if (JsonUtility.ToJson(lib) != before || File.ReadAllText(ClothingLibraryPath).Contains("maleModel:")) EditorUtility.SetDirty(lib);
            AssetDatabase.SaveAssets();
            int pruned = ClothingModels.Prune(lib);
            // levels of detail of the heavy pieces (shoes, jewelry; 2026-12-06, work/lod/STATUS.md): made again only when a model changed
            Debug.Log(ClothLods.EnsureAll());
            Debug.Log(HairFarLodBuilder.EnsureClothing()); // garments' far levels (index lists; ClothLod.ApplyFar)
            Debug.Log($"[SlopCreator] clothing: {lib.items.Count} pieces, {lib.items.Count(i => i.HasModel("Male") || i.HasModel("Female"))} with models" +
                      $" ({ClothingModels.Paths(lib).Count()} model files{(pruned > 0 ? $", {pruned} ClothingModels of files gone removed" : "")})");
            return lib;
        }

        // ------------------------------------------------------------------ helpers

        static string ReadText(string path) => File.ReadAllText(path).TrimStart('﻿');

        static void EnsureFolder(string parent, string name)
        {
            if (!AssetDatabase.IsValidFolder(parent + "/" + name)) AssetDatabase.CreateFolder(parent, name);
        }

        static T LoadOrCreate<T>(string path) where T : ScriptableObject
        {
            var a = AssetDatabase.LoadAssetAtPath<T>(path);
            if (a != null) return a;
            a = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(a, path);
            return a;
        }
    }
}
