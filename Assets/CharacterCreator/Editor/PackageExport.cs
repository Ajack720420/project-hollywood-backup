using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SlopCreator.CharacterCreator;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace SlopCreator.Characters.Editor
{
    /// <summary>
    /// Moving the creator into a game project (2026-11-29). Two steps, both re-runnable:
    /// <list type="number">
    /// <item><b>Export</b> (in this project): <c>Slop Creator > Export Package for a Game Project...</c>, or in batch
    /// <c>-executeMethod SlopCreator.Characters.Editor.PackageExport.Batch -exportOut &lt;file.unitypackage&gt;</c>. Everything under
    /// Assets/CharacterCreator except what must not travel (see <see cref="Excluded"/>). GUIDs are kept, so the libraries, prefabs and
    /// the creator scene stay wired.</item>
    /// <item><b>Setup</b> (in the game project, after importing): <c>Slop Creator > Setup This Project for Characters</c>. MSAA 4x on the
    /// active URP asset (hair, brows and fur edges use alpha-to-coverage), the runtime-only shaders in Always Included, the character
    /// database in Resources (for <see cref="SlopCharacters.Spawn(string, Vector3, Quaternion, Transform)"/>), and a check of the color
    /// space (every color here is tuned in Linear).</item>
    /// </list>
    /// See Assets/CharacterCreator/INTEGRATION.md.
    /// </summary>
    public static class PackageExport
    {
        const string Root = "Assets/CharacterCreator";
        public const string DatabasePath = Root + "/Resources/" + CharacterDatabase.ResourceName + ".asset";

        /// <summary>Folders (and everything in them) left out of the package:
        /// Motion = Mixamo clips copied from the Project Hollywood library (not ours; the game project has its own);
        /// Presets/PhotoMatch = likenesses of real people made from photos (never shared);
        /// Baked = local bake output (re-bake in the game project if wanted);
        /// the two test folders = play mode tests that load this project's scene by path and call the offline tools;
        /// Scenes/CharacterPreview.unity = the pipeline's QA scene (every preview character saved into it, ~18 MB; RenderPreviews writes
        /// it again on every run).</summary>
        public static readonly string[] Excluded =
        {
            Root + "/Motion",
            Root + "/Presets/PhotoMatch",
            Root + "/Baked",
            Root + "/Scenes/CharacterPreview.unity",
            Root + "/Runtime/UI/Tests",
            Root + "/Runtime/LipSync/Tests",
        };

        static bool IsExcluded(string path)
        {
            path = path.Replace('\\', '/');
            return Excluded.Any(e => path == e || path.StartsWith(e + "/", StringComparison.OrdinalIgnoreCase));
        }

        [MenuItem("Slop Creator/Export Package for a Game Project...", priority = 200)]
        static void ExportMenu()
        {
            string path = EditorUtility.SaveFilePanel("Export Slop Creator package", "", "SlopCreator_Characters.unitypackage", "unitypackage");
            if (string.IsNullOrEmpty(path)) return;
            var report = Export(path);
            EditorUtility.DisplayDialog("Slop Creator", report, "OK");
        }

        /// <summary>Batch: -exportOut &lt;file&gt;. Writes the package and a .txt report next to it, then quits (0 = written).</summary>
        public static void Batch()
        {
            int code = 1;
            try
            {
                var args = Environment.GetCommandLineArgs();
                int i = Array.IndexOf(args, "-exportOut");
                string output = i >= 0 && i + 1 < args.Length ? args[i + 1]
                    : Path.Combine(Directory.GetParent(Application.dataPath)!.Parent!.FullName, "work", "export", "SlopCreator_Characters.unitypackage");
                var report = Export(output, args.Contains("-lite"));
                File.WriteAllText(Path.ChangeExtension(output, ".txt"), report);
                Debug.Log("[Export] " + report);
                code = File.Exists(output) ? 0 : 1;
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
            EditorApplication.Exit(code);
        }

        /// <summary>Writes the database, then the package. Returns a short report.</summary>
        /// <param name="lite">Without what Editor/Lite/lite_plan.json cuts (LiteBuild); Setup in the game project then prunes the libraries.</param>
        public static string Export(string output, bool lite = false)
        {
            if (!lite || LiteBuild.IsLiteProject) return ExportNow(output, null);
            // the package carries the plan as Resources/SlopLite.json: that file is what makes a project lite
            File.Copy(LiteBuild.PlanPath, LiteBuild.MarkerPath);
            AssetDatabase.ImportAsset(LiteBuild.MarkerPath);
            try { return ExportNow(output, LiteBuild.ReadPlan()); }
            finally { AssetDatabase.DeleteAsset(LiteBuild.MarkerPath); }
        }

        static string ExportNow(string output, LiteEdition.Plan lite)
        {
            var db = WriteDatabase();
            AssetDatabase.SaveAssets();
            var paths = AssetDatabase.GetAllAssetPaths()
                .Where(p => p.Replace('\\', '/').StartsWith(Root + "/", StringComparison.Ordinal) || p == Root)
                .Where(p => !IsExcluded(p) && (lite == null || !LiteBuild.IsCut(p, lite)))
                .OrderBy(p => p, StringComparer.Ordinal)
                .ToArray();
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output))!);
            AssetDatabase.ExportPackage(paths, output, ExportPackageOptions.Default);
            long bytes = File.Exists(output) ? new FileInfo(output).Length : 0;
            int files = paths.Count(p => !AssetDatabase.IsValidFolder(p));
            return $"package {output}: {bytes / (1024f * 1024f):0} MB, {files} files in {paths.Length - files} folders\n" +
                   $"left out: {string.Join(", ", Excluded)}\n" +
                   $"database: male={(db.malePrefab != null)} female={(db.femalePrefab != null)} hair={(db.hairLibrary != null)} " +
                   $"preset files={db.presetFiles.Count}\n" +
                   "in the game project: import it, then Slop Creator > Setup This Project for Characters (see INTEGRATION.md)";
        }

        [MenuItem("Slop Creator/Setup This Project for Characters", priority = 201)]
        static void SetupMenu() => EditorUtility.DisplayDialog("Slop Creator", Setup(), "OK");

        /// <summary>Batch: -executeMethod SlopCreator.Characters.Editor.PackageExport.SetupBatch (prints the report, then quits).</summary>
        public static void SetupBatch()
        {
            Debug.Log("[Setup] " + Setup());
            EditorApplication.Exit(0);
        }

        /// <summary>Makes the open project draw creator characters the way they were made. Safe to run again.</summary>
        public static string Setup()
        {
            var lines = new List<string>();
            if (PlayerSettings.colorSpace != ColorSpace.Linear)
                lines.Add("WARNING color space is " + PlayerSettings.colorSpace + ": every skin, hair and cloth color here is tuned in Linear " +
                          "(Project Settings > Player > Other Settings > Color Space). Not changed: it changes the whole game's look.");
            else lines.Add("color space: Linear (OK)");

            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (urp == null) lines.Add("WARNING no URP asset is active: the character shaders are URP only");
            else
            {
                if (urp.msaaSampleCount < 4)
                {
                    lines.Add($"MSAA on {urp.name}: {urp.msaaSampleCount}x -> 4x (hair, brows and fur edges need it)");
                    urp.msaaSampleCount = 4;
                    EditorUtility.SetDirty(urp);
                }
                else lines.Add($"MSAA on {urp.name}: {urp.msaaSampleCount}x (OK)");
                foreach (var level in QualitySettings.names.Select((n, i) => (n, i)))
                    if (QualitySettings.GetRenderPipelineAssetAt(level.i) is UniversalRenderPipelineAsset q && q != urp && q.msaaSampleCount < 4)
                        lines.Add($"note: quality level '{level.n}' uses {q.name} with MSAA {q.msaaSampleCount}x (hair edges dither there)");
            }

            lines.Add(EnsureSkinWeights());
            lines.Add(CharacterPipeline.EnsureAlwaysIncluded(CharacterPipeline.RuntimeOnlyShaders));
            lines.Add(LiteBuild.Prune()); // a lite creator: its libraries list only what is here
            var db = WriteDatabase();
            lines.Add($"database {DatabasePath}: male={(db.malePrefab != null)} female={(db.femalePrefab != null)} hair={(db.hairLibrary != null)}");
            AssetDatabase.SaveAssets();
            return string.Join("\n", lines);
        }

        /// <summary>Every quality level skins with at least 4 bones (2026-12-07). Unity's "Mobile" level uses 2: the face (jaw and
        /// lips over the head), the shoulders and the twist bones of the arms and legs then lose half their influences and crease at
        /// every bend.</summary>
        public static string EnsureSkinWeights()
        {
            var asset = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/QualitySettings.asset").FirstOrDefault();
            if (asset == null) return "WARNING could not read the quality settings: set Skin Weights to 4 Bones on every quality level";
            var so = new SerializedObject(asset);
            var levels = so.FindProperty("m_QualitySettings");
            var changed = new List<string>();
            for (int i = 0; levels != null && i < levels.arraySize; i++)
            {
                var level = levels.GetArrayElementAtIndex(i);
                var weights = level.FindPropertyRelative("skinWeights");
                if (weights == null || weights.intValue >= 4) continue;   // 4 bones, or 255 = unlimited
                changed.Add($"'{level.FindPropertyRelative("name")?.stringValue}' {weights.intValue} -> 4");
                weights.intValue = 4;
            }
            if (changed.Count == 0) return "skin weights: 4 bones or more on every quality level (OK)";
            so.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
            return "skin weights -> 4 bones on " + string.Join(", ", changed);
        }

        /// <summary>The runtime database (Resources): the two body prefabs, the hair library, and the shareable preset files.</summary>
        public static CharacterDatabase WriteDatabase()
        {
            var db = AssetDatabase.LoadAssetAtPath<CharacterDatabase>(DatabasePath);
            if (db == null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(DatabasePath)!);
                AssetDatabase.Refresh();
                db = ScriptableObject.CreateInstance<CharacterDatabase>();
                AssetDatabase.CreateAsset(db, DatabasePath);
            }
            db.malePrefab = FindPrefab("Male");
            db.femalePrefab = FindPrefab("Female");
            db.hairLibrary = AssetDatabase.LoadAssetAtPath<HairLibrary>(CharacterImportPostprocessor.Root + "HairLibrary.asset");
            string photo = CharacterCreatorController.PresetsAssetFolder + "/" + CharacterCreatorController.PhotoPresetsFolder + "/";
            db.presetFiles = AssetDatabase.FindAssets("t:TextAsset", new[] { CharacterCreatorController.PresetsAssetFolder })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => !p.Replace('\\', '/').StartsWith(photo, StringComparison.OrdinalIgnoreCase))
                .Select(AssetDatabase.LoadAssetAtPath<TextAsset>)
                .Where(t => t != null).ToList();
            EditorUtility.SetDirty(db);
            return db;
        }

        static GameObject FindPrefab(string body)
        {
            string exact = $"{CharacterImportPostprocessor.Root}{body}/{body}_Character.prefab";
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(exact);
            if (go != null) return go;
            return AssetDatabase.FindAssets("t:Prefab", new[] { CharacterImportPostprocessor.Root + body })
                .Select(AssetDatabase.GUIDToAssetPath).Select(AssetDatabase.LoadAssetAtPath<GameObject>)
                .FirstOrDefault(g => g != null && g.GetComponent<CharacterBlendshapes>() != null);
        }
    }
}
