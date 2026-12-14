using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace SlopCreator.Characters.Editor
{
    /// <summary>
    /// The lite edition of the creator, editor side (2026-12-09): which files it leaves out (<see cref="IsCut"/>, the lite package and
    /// tools/lite/lite_install.py agree on it), and, in a game project that got one, libraries that list only what is there
    /// (<see cref="Prune"/>, part of Setup This Project) and a check that every listed piece loads (<see cref="CheckBatch"/>).
    /// </summary>
    public static class LiteBuild
    {
        const string Root = "Assets/CharacterCreator";
        public const string PlanPath = Root + "/Editor/Lite/lite_plan.json";
        public const string MarkerPath = Root + "/Resources/" + LiteEdition.ResourceName + ".json";

        /// <summary>This project holds a lite creator.</summary>
        public static bool IsLiteProject => File.Exists(MarkerPath);

        public static LiteEdition.Plan ReadPlan() => JsonUtility.FromJson<LiteEdition.Plan>(File.ReadAllText(PlanPath));

        /// <summary>A file of the full creator that the plan leaves out. Same rules as tools/lite/lite_install.py is_cut.</summary>
        public static bool IsCut(string assetPath, LiteEdition.Plan plan)
        {
            assetPath = assetPath.Replace('\\', '/');
            foreach (var f in plan.folders_cut)
                if (assetPath == Root + "/" + f || assetPath.StartsWith(Root + "/" + f + "/", StringComparison.Ordinal)) return true;
            string C = Root + "/Characters/";
            if (!assetPath.StartsWith(C, StringComparison.Ordinal)) return false;
            string rel = assetPath.Substring(C.Length);
            string file = Path.GetFileNameWithoutExtension(rel);
            if (file.EndsWith(".drape", StringComparison.Ordinal)) file = file.Substring(0, file.Length - 6); // goes with its garment (ClothDrape)
            if (rel.StartsWith("Thumbnails/", StringComparison.Ordinal))
            {
                var p = file.Split(new[] { '_' }, 3);
                return p.Length == 3 && (p[1] == "hair" ? plan.CutsHair(p[2], p[0]) : p[1] == "beard" && plan.beard_cut.Contains(p[2]));
            }
            string body = rel.Contains("Female/") ? "Female" : rel.Contains("Male/") ? "Male" : "";
            if (body.Length == 0 || AssetDatabase.IsValidFolder(assetPath)) return false;
            int cut = file.IndexOf("__", StringComparison.Ordinal);
            string id = cut < 0 ? file : file.Substring(0, cut), variant = cut < 0 ? "" : file.Substring(cut + 2);
            if (rel.StartsWith(body + "/Hair/", StringComparison.Ordinal) || rel.StartsWith("Resources/SlopHair/", StringComparison.Ordinal)
                || rel.StartsWith("HairFar/", StringComparison.Ordinal))
                return id.StartsWith("beard_", StringComparison.Ordinal) ? plan.beard_cut.Contains(id.Substring(6))
                    : plan.CutsHair(id, body) || (variant.Length > 0 && !plan.drapes);
            if (rel.StartsWith(body + "/Clothing/", StringComparison.Ordinal) || rel.StartsWith("Resources/SlopClothing/", StringComparison.Ordinal)
                || rel.StartsWith("ClothFar/", StringComparison.Ordinal))
                return plan.clothing_cut.Contains(id) || (variant.Length > 0 && !plan.fit_keep.Contains(variant));
            return false;
        }

        /// <summary>The hair and clothing libraries list only what this project has a model for. Run in a lite project (Setup does it).</summary>
        public static string Prune()
        {
            if (!IsLiteProject) return "edition: full";
            var hair = AssetDatabase.LoadAssetAtPath<HairLibrary>(CharacterImportPostprocessor.Root + "HairLibrary.asset");
            int n = 0;
            if (hair != null)
            {
                hair.drapeVariants.RemoveAll(e => Gone(e, ref n));
                hair.entries.RemoveAll(e => Gone(e, ref n));
                hair.beards.RemoveAll(e => Gone(e, ref n));
                foreach (var e in hair.entries)
                    e.drapes.RemoveAll(d => d != e.drape && hair.FindDrape(e.style, e.bodyType, d) == null
                                            && !(d == HairDrapesRight && hair.FindDrape(e.style, e.bodyType, HairDrapesLeft) != null));
                hair.thumbnails.RemoveAll(t => t.image == null);
                EditorUtility.SetDirty(hair);
            }
            foreach (var lib in ClothingLibraries())
            {
                foreach (var item in lib.items)
                {
                    item.maleResource = Kept(item.maleResource);
                    item.femaleResource = Kept(item.femaleResource);
                    foreach (var f in item.fitModels)
                    {
                        f.maleResource = Kept(f.maleResource);
                        f.femaleResource = Kept(f.femaleResource);
                    }
                    item.fitModels.RemoveAll(f => f.maleResource.Length == 0 && f.femaleResource.Length == 0);
                }
                n += lib.items.RemoveAll(i => i.maleResource.Length == 0 && i.femaleResource.Length == 0 && i.fitModels.Count == 0);
                EditorUtility.SetDirty(lib);
            }
            AssetDatabase.SaveAssets();
            return $"edition: LITE ({n} library entries without a model removed this time; hair {hair?.entries.Count ?? 0}, beards " +
                   $"{hair?.beards.Count ?? 0}, clothing {ClothingLibraries().Sum(l => l.items.Count)})";
        }

        const string HairDrapesLeft = "left", HairDrapesRight = "right";

        static bool Gone(HairLibrary.Entry e, ref int n)
        {
            if (string.IsNullOrEmpty(e.resource) || HairModels.Exists(e.resource)) return false;
            n++;
            return true;
        }

        static string Kept(string resource) => !string.IsNullOrEmpty(resource) && ClothingModels.Exists(resource) ? resource : "";

        static IEnumerable<ClothingLibrary> ClothingLibraries() => AssetDatabase.FindAssets("t:ClothingLibrary", new[] { Root })
            .Select(AssetDatabase.GUIDToAssetPath).Select(AssetDatabase.LoadAssetAtPath<ClothingLibrary>).Where(l => l != null);

        /// <summary>Batch, in the lite game project: loads every listed model, spawns every preset, and writes Logs/slop_lite_check.txt
        /// (last line RESULT: PASS / FAIL). Exit code 0 = pass.</summary>
        public static void CheckBatch()
        {
            var sb = new StringBuilder();
            int bad = 0;
            void Bad(string s) { bad++; sb.AppendLine("PROBLEM " + s); }
            try
            {
                sb.AppendLine(Prune());
                var db = SlopCharacters.Database;
                if (db == null || db.malePrefab == null || db.femalePrefab == null || db.hairLibrary == null) Bad("character database incomplete");
                var hair = db.hairLibrary;
                int loaded = 0;
                void Free() { if (++loaded % 8 == 0) EditorUtility.UnloadUnusedAssetsImmediate(); }
                foreach (var e in hair.entries.Concat(hair.drapeVariants).Concat(hair.beards).ToList())
                {
                    if (e.Model == null) Bad($"hair {e.bodyType} {e.style} {e.drape}: no model at {e.resource}");
                    Free();
                }
                var clothing = db.malePrefab.GetComponent<CharacterOutfit>().library;
                foreach (var path in ClothingModels.Paths(clothing).ToList())
                {
                    if (ClothingLibrary.LoadModel(path) == null) Bad("garment without a model: " + path);
                    Free();
                }
                sb.AppendLine($"hair styles: men {hair.entries.Count(e => e.bodyType == "Male")}, women {hair.entries.Count(e => e.bodyType == "Female")}; " +
                              $"beards {hair.beards.Count}; clothing {clothing.items.Count}; models loaded {loaded}");
                foreach (var r in SlopCharacters.Presets())
                {
                    string hairWanted = r.hair.style;
                    if (hair.FindEntry(hairWanted, r.bodyType) == null && SlopCreator.CharacterCreator.CreatorCatalog.Painted(hairWanted) == null)
                        Bad($"preset {r.id}: hair '{hairWanted}' is neither a model nor a painted cut");
                    foreach (var o in r.outfit)
                        if (clothing.Find(o.id) == null) Bad($"preset {r.id}: no garment '{o.id}'");
                    if (r.outfit.Count == 0) Bad($"preset {r.id}: no outfit");
                }
                // one man and one woman put together for real
                foreach (var body in new[] { "Male", "Female" })
                {
                    var r = SlopCharacters.Presets().FirstOrDefault(x => x.bodyType == body);
                    var go = r != null ? SlopCharacters.Spawn(r, Vector3.zero, Quaternion.identity) : null;
                    if (go == null) Bad("could not spawn a " + body);
                    else
                    {
                        sb.AppendLine($"spawned {r.id}: {go.GetComponentsInChildren<SkinnedMeshRenderer>().Length} skinned parts");
                        UnityEngine.Object.DestroyImmediate(go);
                    }
                }
                sb.AppendLine("headshot: " + (EditorPhotoMatch.HasTools ? "tools at " + EditorPhotoMatch.ToolsRoot : "NOT available (no tools)"));
            }
            catch (Exception e) { Bad(e.ToString()); }
            sb.AppendLine(bad == 0 ? "RESULT: PASS" : $"RESULT: FAIL ({bad})");
            Directory.CreateDirectory("Logs");
            File.WriteAllText("Logs/slop_lite_check.txt", sb.ToString());
            Debug.Log("[Lite] " + sb);
            EditorApplication.Exit(bad == 0 ? 0 : 1);
        }
    }
}
