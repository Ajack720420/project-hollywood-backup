using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace SlopCreator.Characters.Editor
{
    /// <summary>
    /// The garment models' Resources index (2026-12-04, work/clothing_memory/STATUS.md): one <see cref="ClothingModel"/> per garment FBX at
    /// <c>Characters/Resources/SlopClothing/&lt;Body&gt;/&lt;file&gt;.asset</c>, so the <see cref="ClothingLibrary"/> names each model by path and
    /// the body prefabs (and the character database) load no garment until a character wears it. Written by ArtLibraries.BuildClothing on
    /// every Unity step (delete the folder and run the step to rebuild it from scratch), checked by the validation report ("Clothing models
    /// load on demand"). The hair models work the same way (<see cref="HairModels"/>).
    /// </summary>
    public static class ClothingModels
    {
        public const string Folder = CharacterImportPostprocessor.Root + "Resources/" + ClothingLibrary.ResourceFolder;

        /// <summary>The model file of a garment for a body (<paramref name="file"/> = its id, or id__fit for another cut).</summary>
        public static string FbxPath(string body, string file) => $"{CharacterImportPostprocessor.Root}{body}/Clothing/{file}.fbx";

        /// <summary>The ClothingModel of that garment file, made or brought up to date. Returns its Resources path (what
        /// ClothingLibrary.Item.maleResource / femaleResource hold), "" when the project has no such model file. Nothing is loaded when the
        /// ClothingModel already points at the file; otherwise the model is loaded once and its meshes let go again.</summary>
        public static string Index(string body, string file)
        {
            var fbx = FbxPath(body, file);
            if (string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(fbx, AssetPathToGUIDOptions.OnlyExistingAssets))) return "";
            var dir = Folder + "/" + body;
            EnsureFolder(dir);
            var holderPath = dir + "/" + file + ".asset";
            var resource = ClothingLibrary.ResourceFolder + "/" + body + "/" + file;
            if (File.Exists(holderPath) && AssetDatabase.GetDependencies(holderPath, false)
                    .Any(d => string.Equals(d, fbx, StringComparison.OrdinalIgnoreCase)))
                return resource;
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
            if (model == null) return "";
            var holder = AssetDatabase.LoadAssetAtPath<ClothingModel>(holderPath);
            if (holder == null)
            {
                holder = ScriptableObject.CreateInstance<ClothingModel>();
                holder.model = model;
                AssetDatabase.CreateAsset(holder, holderPath);
            }
            else
            {
                holder.model = model;
                EditorUtility.SetDirty(holder);
            }
            HairModels.Unload(model);
            return resource;
        }

        /// <summary>Every Resources path the library names (both bodies, every cut).</summary>
        public static IEnumerable<string> Paths(ClothingLibrary lib) =>
            lib == null ? Enumerable.Empty<string>() : lib.items.SelectMany(i => Paths(i));

        /// <summary>The Resources paths of one piece (both bodies, every cut).</summary>
        public static IEnumerable<string> Paths(ClothingLibrary.Item item) =>
            new[] { item.maleResource, item.femaleResource }
                .Concat((item.fitModels ?? new List<ClothingLibrary.FitModel>()).SelectMany(f => new[] { f.maleResource, f.femaleResource }))
                .Where(r => !string.IsNullOrEmpty(r));

        /// <summary>Deletes the ClothingModels no piece of the library names (a garment file that left Clothing/). Returns how many.</summary>
        public static int Prune(ClothingLibrary lib)
        {
            if (lib == null || !AssetDatabase.IsValidFolder(Folder)) return 0;
            var used = new HashSet<string>(Paths(lib).Select(HolderPath), StringComparer.OrdinalIgnoreCase);
            var stale = AssetDatabase.FindAssets("t:" + nameof(ClothingModel), new[] { Folder }).Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => !used.Contains(p)).Distinct().ToList();
            foreach (var p in stale) AssetDatabase.DeleteAsset(p);
            return stale.Count;
        }

        /// <summary>The project path of the ClothingModel at a Resources path.</summary>
        public static string HolderPath(string resource) =>
            string.IsNullOrEmpty(resource) ? null : CharacterImportPostprocessor.Root + "Resources/" + resource + ".asset";

        /// <summary>The ClothingModel at this path exists and holds a model file (asked of the asset database: nothing is loaded).</summary>
        public static bool Exists(string resource)
        {
            var holder = HolderPath(resource);
            return holder != null && File.Exists(holder)
                && AssetDatabase.GetDependencies(holder, false).Any(d => d.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase) && File.Exists(d));
        }

        /// <summary>The garment models (Characters/&lt;Body&gt;/Clothing/*.fbx) that load together with the library, the body prefabs or the
        /// character database (their dependency closure: a player loads it at once): must be none.</summary>
        public static List<string> LoadedWithLibrary(string libraryPath, IEnumerable<string> prefabs)
        {
            var roots = new List<string> { libraryPath };
            if (File.Exists(PackageExport.DatabasePath)) roots.Add(PackageExport.DatabasePath);
            roots.AddRange((prefabs ?? Enumerable.Empty<string>()).Where(File.Exists));
            return AssetDatabase.GetDependencies(roots.ToArray(), true)
                .Where(p => p.StartsWith(CharacterImportPostprocessor.Root, StringComparison.Ordinal) && p.Contains("/Clothing/")
                         && p.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase))
                .ToList();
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
