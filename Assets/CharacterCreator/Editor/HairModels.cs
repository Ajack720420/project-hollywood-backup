using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace SlopCreator.Characters.Editor
{
    /// <summary>
    /// The hair models' Resources index (2026-12-04, work/hair_memory/STATUS.md): one <see cref="HairModel"/> per hair FBX at
    /// <c>Characters/Resources/SlopHair/&lt;Body&gt;/&lt;file&gt;.asset</c>, so the <see cref="HairLibrary"/> names each model by path and a
    /// game loads only the styles its characters wear. Written by CharacterPipeline.BuildHair on every Unity step (delete the folder and
    /// run the step to rebuild it from scratch), checked by the validation report ("Hair models load on demand").
    /// </summary>
    public static class HairModels
    {
        public const string Folder = CharacterImportPostprocessor.Root + "Resources/" + HairLibrary.ResourceFolder;

        /// <summary>Files in Hair/ that are parts of the body (FinishPrefabs builds them into the prefabs), not hairstyles.</summary>
        public static readonly HashSet<string> BodyParts = new HashSet<string> { "brows", "lashes", "beard" };

        /// <summary>The HairModel of a hair FBX, made or brought up to date. Returns its Resources path (HairLibrary.Entry.resource).</summary>
        public static string Index(string fbxPath, string body)
        {
            var file = Path.GetFileNameWithoutExtension(fbxPath);
            var dir = Folder + "/" + body;
            EnsureFolder(dir);
            var holderPath = dir + "/" + file + ".asset";
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            var holder = AssetDatabase.LoadAssetAtPath<HairModel>(holderPath);
            if (holder == null)
            {
                holder = ScriptableObject.CreateInstance<HairModel>();
                holder.model = model;
                AssetDatabase.CreateAsset(holder, holderPath);
            }
            else if (holder.model != model)
            {
                holder.model = model;
                EditorUtility.SetDirty(holder);
            }
            return HairLibrary.ResourceFolder + "/" + body + "/" + file;
        }

        /// <summary>Deletes the HairModels no entry of the library names (a style whose file left Hair/). Returns how many.</summary>
        public static int Prune(HairLibrary lib)
        {
            if (lib == null || !AssetDatabase.IsValidFolder(Folder)) return 0;
            var used = new HashSet<string>(All(lib).Where(e => e.HasModel).Select(e => HolderPath(e.resource)));
            var stale = AssetDatabase.FindAssets("t:" + nameof(HairModel), new[] { Folder }).Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => !used.Contains(p)).Distinct().ToList();
            foreach (var p in stale) AssetDatabase.DeleteAsset(p);
            return stale.Count;
        }

        /// <summary>Every entry of the library: styles, drape variants, beards.</summary>
        public static IEnumerable<HairLibrary.Entry> All(HairLibrary lib) =>
            lib.entries.Concat(lib.drapeVariants ?? new List<HairLibrary.Entry>()).Concat(lib.beards ?? new List<HairLibrary.Entry>());

        /// <summary>The project path of the HairModel at a Resources path.</summary>
        public static string HolderPath(string resource) =>
            string.IsNullOrEmpty(resource) ? null : CharacterImportPostprocessor.Root + "Resources/" + resource + ".asset";

        /// <summary>The HairModel at this path exists and holds a model file (asked of the asset database: nothing is loaded).</summary>
        public static bool Exists(string resource)
        {
            var holder = HolderPath(resource);
            return holder != null && File.Exists(holder)
                && AssetDatabase.GetDependencies(holder, false).Any(d => d.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase) && File.Exists(d));
        }

        /// <summary>The hairstyle models (Hair/*.fbx that are not body parts) that load together with the library or the character
        /// database (its dependency closure, which a player loads at once): must be none.</summary>
        public static List<string> LoadedWithLibrary(string libraryPath)
        {
            var roots = new List<string> { libraryPath };
            if (File.Exists(PackageExport.DatabasePath)) roots.Add(PackageExport.DatabasePath);
            return AssetDatabase.GetDependencies(roots.ToArray(), true)
                .Where(p => p.StartsWith(CharacterImportPostprocessor.Root, StringComparison.Ordinal) && p.Contains("/Hair/")
                         && p.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase)
                         && !BodyParts.Contains(Path.GetFileNameWithoutExtension(p)))
                .ToList();
        }

        /// <summary>Lets go of a model's meshes, the bulk of its memory (Unity reads them in again from the model file when they are
        /// next used). For editor loops over every hair model (BuildHair, the validation report): the models are looked at one at a
        /// time instead of piling up (all 180 = 5.9 GB). Never on a model a character in the scene wears.</summary>
        public static void Unload(GameObject model)
        {
            if (model == null || !EditorUtility.IsPersistent(model)) return;
            foreach (var smr in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                if (smr.sharedMesh != null && EditorUtility.IsPersistent(smr.sharedMesh)) Resources.UnloadAsset(smr.sharedMesh);
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            var parent = Path.GetDirectoryName(path)!.Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
