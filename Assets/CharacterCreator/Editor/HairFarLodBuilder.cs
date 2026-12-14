using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SlopCreator.Characters.Editor
{
    /// <summary>
    /// Makes the far levels of the hairstyle models (2026-12-08; <see cref="SlopCreator.Characters.HairFarLods"/>): for every renderer of
    /// <see cref="MinVertices"/> or more vertices, Unity simplifies a copy (<see cref="MeshLodUtility.GenerateMeshLods(Mesh, int)"/>), a
    /// level of about MidShare and one of about FarShare of the triangles are picked, and only their index lists (into the model's own
    /// vertex buffer) are written to <c>Characters/HairFar/&lt;Body&gt;/&lt;file&gt;.bytes</c>, named by the model's <see cref="HairModel"/>.
    /// The FBX and its meshes are not touched. Re-runnable: a model is made again only when its file or <see cref="Version"/> changed
    /// (<see cref="HairModel.farStamp"/>). Beard models are skipped (they are worn as BeardShell parts, not frozen by level).
    /// Batch: <c>-executeMethod SlopCreator.Characters.Editor.HairFarLodBuilder.Batch [-lodForce 1] [-lodOnly name,name]</c>; also run
    /// after CharacterPipeline.BuildHair.
    /// </summary>
    public static class HairFarLodBuilder
    {
        public const int Version = 1;
        public const int MinVertices = 6000;
        public const string Folder = CharacterImportPostprocessor.Root + "HairFar";
        public const string ClothFolder = CharacterImportPostprocessor.Root + "ClothFar";
        /// <summary>Garment renderers with this many vertices get far levels (a tee is ~5k, a jacket ~7k, the Cuban chain 29k).</summary>
        public const int MinClothVertices = 2500;

        static string Stamp(string fbx) =>
            $"v{Version};min{MinVertices};{SlopCreator.Characters.HairFarLods.MidShare:0.00};{SlopCreator.Characters.HairFarLods.FarShare:0.00};{AssetDatabase.GetAssetDependencyHash(fbx)}";

        public static string EnsureAll(bool force = false, ICollection<string> only = null) => EnsureHair(force, only) + EnsureClothing(force, only);

        /// <summary>The same for the garments ClothLod.ApplyFar swaps (tops, outerwear, bottoms, chains, hats, gloves): index lists in
        /// <c>Characters/ClothFar/&lt;Body&gt;/&lt;file&gt;.bytes</c>, named by the model's ClothingModel (farLods / farStamp).</summary>
        public static string EnsureClothing(bool force = false, ICollection<string> only = null)
        {
            var log = new StringBuilder();
            var lib = AssetDatabase.LoadAssetAtPath<ClothingLibrary>(ArtLibraries.ClothingLibraryPath);
            if (lib == null || !AssetDatabase.IsValidFolder(ClothingModels.Folder)) return "";
            var wanted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in lib.items)
                if (ClothLod.FarEligible(item.slot))
                    foreach (var r in ClothingModels.Paths(item)) wanted.Add(ClothingModels.HolderPath(r));
            int made = 0, kept = 0, none = 0, failed = 0;
            long bytes = 0;
            foreach (var path in wanted)
            {
                var holder = AssetDatabase.LoadAssetAtPath<ClothingModel>(path);
                if (holder == null) continue;
                string file = Path.GetFileNameWithoutExtension(path);
                string body = Path.GetFileName(Path.GetDirectoryName(path)!);
                if (only != null && only.Count > 0 && !only.Any(o => file.Contains(o))) continue;
                string fbx = ClothingModels.FbxPath(body, file);
                if (!File.Exists(fbx)) continue;
                string stamp = "cloth" + MinClothVertices + ";" + Stamp(fbx);
                if (!force && holder.farStamp == stamp) { if (holder.farLods != null) kept++; continue; }
                var model = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
                if (model == null) continue;
                var sets = new List<SlopCreator.Characters.HairFarLods.Set>();
                var line = new StringBuilder();
                foreach (var smr in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    var mesh = smr.sharedMesh;
                    if (mesh == null || mesh.vertexCount < MinClothVertices || !mesh.isReadable) continue;
                    var set = Build(mesh, out string note);
                    line.Append($"{smr.name}: {note}; ");
                    if (set == null) { failed++; continue; }
                    set.renderer = smr.name;
                    sets.Add(set);
                }
                string outPath = $"{ClothFolder}/{body}/{file}.bytes";
                if (sets.Count > 0)
                {
                    EnsureFolder($"{ClothFolder}/{body}");
                    var data = SlopCreator.Characters.HairFarLods.Write(sets);
                    bytes += data.Length;
                    File.WriteAllBytes(outPath, data);
                    AssetDatabase.ImportAsset(outPath, ImportAssetOptions.ForceUpdate);
                    holder.farLods = AssetDatabase.LoadAssetAtPath<TextAsset>(outPath);
                    made++;
                    log.AppendLine($"  {body}/{file}: {line}");
                }
                else
                {
                    if (File.Exists(outPath)) AssetDatabase.DeleteAsset(outPath);
                    holder.farLods = null;
                    none++;
                }
                holder.farStamp = stamp;
                EditorUtility.SetDirty(holder);
                HairModels.Unload(model);
            }
            AssetDatabase.SaveAssets();
            log.Insert(0, $"[ClothFarLods] {made} garment models made ({bytes / 1024} KB), {kept} up to date, {none} without a heavy renderer, {failed} renderers failed\n");
            return log.ToString();
        }

        public static string EnsureHair(bool force = false, ICollection<string> only = null)
        {
            var log = new StringBuilder();
            if (!AssetDatabase.IsValidFolder(HairModels.Folder)) return "";
            int made = 0, kept = 0, none = 0, failed = 0;
            long bytes = 0;
            foreach (var guid in AssetDatabase.FindAssets("t:" + nameof(HairModel), new[] { HairModels.Folder }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var holder = AssetDatabase.LoadAssetAtPath<HairModel>(path);
                if (holder == null) continue;
                string file = Path.GetFileNameWithoutExtension(path);
                string body = Path.GetFileName(Path.GetDirectoryName(path)!);
                if (file.StartsWith("beard", StringComparison.Ordinal)) continue;
                if (only != null && only.Count > 0 && !only.Any(o => file.Contains(o))) continue;
                var fbx = AssetDatabase.GetDependencies(path, false).FirstOrDefault(d => d.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase));
                if (fbx == null) continue;
                string stamp = Stamp(fbx);
                if (!force && holder.farStamp == stamp) { if (holder.farLods != null) kept++; continue; }
                var model = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
                if (model == null) continue;
                var sets = new List<SlopCreator.Characters.HairFarLods.Set>();
                var line = new StringBuilder();
                foreach (var smr in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    var mesh = smr.sharedMesh;
                    if (mesh == null || mesh.vertexCount < MinVertices || !mesh.isReadable) continue;
                    var set = Build(mesh, out string note);
                    if (set == null) { failed++; line.Append($"{smr.name}: {note}; "); continue; }
                    set.renderer = smr.name;
                    sets.Add(set);
                    line.Append($"{smr.name}: {note}; ");
                }
                string outPath = $"{Folder}/{body}/{file}.bytes";
                if (sets.Count > 0)
                {
                    EnsureFolder($"{Folder}/{body}");
                    var data = SlopCreator.Characters.HairFarLods.Write(sets);
                    bytes += data.Length;
                    File.WriteAllBytes(outPath, data);
                    AssetDatabase.ImportAsset(outPath, ImportAssetOptions.ForceUpdate);
                    holder.farLods = AssetDatabase.LoadAssetAtPath<TextAsset>(outPath);
                    made++;
                    log.AppendLine($"  {body}/{file}: {line}");
                }
                else
                {
                    if (File.Exists(outPath)) AssetDatabase.DeleteAsset(outPath);
                    holder.farLods = null;
                    none++;
                }
                holder.farStamp = stamp;
                EditorUtility.SetDirty(holder);
                HairModels.Unload(model);
            }
            AssetDatabase.SaveAssets();
            log.Insert(0, $"[HairFarLods] {made} models made ({bytes / 1024} KB), {kept} up to date, {none} without a heavy renderer, {failed} renderers failed\n");
            return log.ToString();
        }

        /// <summary>The mid and far index lists of one mesh, or null (note says why).</summary>
        public static SlopCreator.Characters.HairFarLods.Set Build(Mesh mesh, out string note)
        {
            var copy = Object.Instantiate(mesh);
            try
            {
                MeshLodUtility.GenerateMeshLods(copy, 8);
                int levels = copy.lodCount;
                if (levels < 2) { note = "no levels"; return null; }
                // the index lists must point into the model's own vertex buffer: the copy must keep it unchanged
                if (copy.vertexCount != mesh.vertexCount) { note = $"vertices {mesh.vertexCount} -> {copy.vertexCount}"; return null; }
                var a = mesh.vertices; var b = copy.vertices;
                for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) { note = $"vertex {i} moved"; return null; }
                var total = new long[levels];
                for (int l = 0; l < levels; l++)
                    for (int s = 0; s < copy.subMeshCount; s++) total[l] += copy.GetLod(s, l).indexCount / 3;
                int Pick(float share, int from)
                {
                    for (int l = from; l < levels; l++) if (total[l] <= share * total[0]) return l;
                    return levels - 1;
                }
                int mid = Pick(SlopCreator.Characters.HairFarLods.MidShare, 1);
                int far = Mathf.Max(Pick(SlopCreator.Characters.HairFarLods.FarShare, mid), Mathf.Min(mid + 1, levels - 1));
                var first = mesh.GetIndices(0);
                var set = new SlopCreator.Characters.HairFarLods.Set
                {
                    fullVertices = mesh.vertexCount,
                    firstTriangle = new[] { first[0], first[1], first[2] },
                    levels = new[] { Level(copy, mid), Level(copy, far) },
                };
                long origTris = 0;
                for (int s = 0; s < mesh.subMeshCount; s++) origTris += mesh.GetIndexCount(s) / 3;
                note = $"{mesh.vertexCount} v / {origTris} t -> mid {total[mid]} t, far {total[far]} t";
                return set;
            }
            finally { Object.DestroyImmediate(copy); }
        }

        static int[][] Level(Mesh copy, int level)
        {
            var r = new int[copy.subMeshCount][];
            for (int s = 0; s < copy.subMeshCount; s++) r[s] = copy.GetIndices(s, level, true);
            return r;
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            var parent = Path.GetDirectoryName(path)!.Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        public static void Batch()
        {
            try
            {
                var args = Environment.GetCommandLineArgs();
                bool force = Arg(args, "-lodForce", "0") == "1";
                var only = Arg(args, "-lodOnly", "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                Debug.Log(EnsureAll(force, only));
                EditorApplication.Exit(0);
            }
            catch (Exception e)
            {
                Debug.LogError("[HairFarLods] " + e);
                EditorApplication.Exit(2);
            }
        }

        static string Arg(string[] a, string name, string fallback)
        {
            int i = Array.IndexOf(a, name);
            return i >= 0 && i + 1 < a.Length ? a[i + 1] : fallback;
        }
    }
}
