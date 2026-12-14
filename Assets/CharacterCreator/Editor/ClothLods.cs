using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace SlopCreator.Characters.Editor
{
    /// <summary>
    /// Makes the lower levels of detail of the heavy garment models (2026-12-06; work/lod/STATUS.md): every renderer of a model with
    /// <see cref="MinVertices"/> or more vertices (the sneakers, the ring stack: 57-59k) gets <see cref="ClothingModel.Lod"/>s next to its
    /// model in the model's <see cref="ClothingModel"/>: a mesh with about <see cref="MidShare"/> of the triangles, one with about
    /// <see cref="FarShare"/>, and one without vertices (jewelry too small to see: <see cref="ClothLod.Hidden"/>), stored as sub-assets.
    /// Unity does the simplifying (<see cref="MeshLodUtility.GenerateMeshLods(Mesh, int)"/>, run on a copy), but it only picks index ranges
    /// of the one vertex buffer, and every vertex is still skinned: so each chosen level is compacted into a mesh of its own, keeping
    /// only the vertices it uses, with their normals, tangents, colors, every uv channel, bone weights and every blend shape frame in the
    /// same order (the character's sliders find the shapes by name and index). The model's own mesh and the FBX are not touched.
    /// Re-runnable: a model is made again only when its file or <see cref="Version"/> changed (<see cref="ClothingModel.lodStamp"/>).
    /// Batch: <c>-executeMethod SlopCreator.Characters.Editor.ClothLods.Batch [-lodForce 1] [-lodOnly name,name]</c>; also run by
    /// ArtLibraries.BuildClothing after the models are indexed, and checked by the validation report.
    /// </summary>
    public static class ClothLods
    {
        /// <summary>Bump to make every set again (the picking of levels or the compaction changed).</summary>
        public const int Version = 3;
        /// <summary>Renderers with this many vertices get levels (shoes: 57-59k; everything under it is cheap enough as it is).</summary>
        public const int MinVertices = 12000;
        /// <summary>The same for jewelry (rings, earrings, bracelets, watches): a ring stack is 57k, a pair of studs a few thousand.</summary>
        public const int MinVerticesJewelry = 2000;
        public const float MidShare = 0.30f, FarShare = 0.08f;

        /// <summary>The vertex count from which a renderer of a piece in this slot gets levels.</summary>
        public static int MinVerticesFor(ClothingSlot slot) => slot == ClothingSlot.Footwear ? MinVertices : MinVerticesJewelry;

        static string Stamp(string fbx, int min) => $"v{Version};min{min};{MidShare:0.00};{FarShare:0.00};{AssetDatabase.GetAssetDependencyHash(fbx)}";

        /// <summary>Makes (or brings up to date) the levels of every garment model whose slot has them (<see cref="ClothLod.Eligible"/>).
        /// Returns the report (one line per set made).</summary>
        public static string EnsureAll(bool force = false, ICollection<string> only = null)
        {
            var log = new StringBuilder();
            var lib = AssetDatabase.LoadAssetAtPath<ClothingLibrary>(ArtLibraries.ClothingLibraryPath);
            if (lib == null || !AssetDatabase.IsValidFolder(ClothingModels.Folder)) return "";
            var wanted = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in lib.items)
                if (ClothLod.Eligible(item.slot))
                    foreach (var r in ClothingModels.Paths(item)) wanted[ClothingModels.HolderPath(r)] = MinVerticesFor(item.slot);
            int made = 0, kept = 0, none = 0, cleared = 0;
            foreach (var guid in AssetDatabase.FindAssets("t:" + nameof(ClothingModel), new[] { ClothingModels.Folder }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var holder = AssetDatabase.LoadAssetAtPath<ClothingModel>(path);
                if (holder == null) continue;
                if (!wanted.TryGetValue(path, out int min))
                {
                    // a piece in a slot without levels: none kept (a garment that moved slots, an older build)
                    if (holder.lods != null && holder.lods.Length > 0) { Clear(holder, path); cleared++; }
                    if (!string.IsNullOrEmpty(holder.lodStamp)) { holder.lodStamp = ""; EditorUtility.SetDirty(holder); }
                    continue;
                }
                string file = Path.GetFileNameWithoutExtension(path);
                string body = Path.GetFileName(Path.GetDirectoryName(path)!);
                if (only != null && only.Count > 0 && !only.Any(o => file.Contains(o))) continue;
                string fbx = ClothingModels.FbxPath(body, file);
                if (!File.Exists(fbx)) continue;
                string stamp = Stamp(fbx, min);
                if (!force && holder.lodStamp == stamp) { if (holder.lods != null && holder.lods.Length > 0) kept++; continue; }
                var model = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
                if (model == null) continue;
                string line = Make(holder, path, model, min);
                holder.lodStamp = stamp;
                EditorUtility.SetDirty(holder);
                if (holder.lods.Length > 0) { made++; log.AppendLine($"  {body}/{file}: {line}"); } else none++;
                HairModels.Unload(model);
            }
            AssetDatabase.SaveAssets();
            log.Insert(0, $"[ClothLods] {made} sets made, {kept} up to date, {none} models without a heavy renderer{(cleared > 0 ? $", {cleared} stale sets removed" : "")}\n");
            return log.ToString();
        }

        static void Clear(ClothingModel holder, string path)
        {
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(path).OfType<Mesh>().ToList())
            {
                AssetDatabase.RemoveObjectFromAsset(o);
                Object.DestroyImmediate(o, true);
            }
            holder.lods = Array.Empty<ClothingModel.Lod>();
        }

        /// <summary>Makes the levels of one model's heavy renderers (replacing the old ones); returns a report line.</summary>
        static string Make(ClothingModel holder, string path, GameObject model, int min)
        {
            Clear(holder, path);
            var sets = new List<ClothingModel.Lod>();
            var line = new StringBuilder();
            foreach (var smr in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var mesh = smr.sharedMesh;
                if (mesh == null || mesh.vertexCount < min || !mesh.isReadable) continue;
                var set = Build(mesh, holder.name + "_" + smr.name);
                if (set == null) continue;
                set.renderer = smr.name;
                foreach (var m in set.meshes) AssetDatabase.AddObjectToAsset(m, holder);
                sets.Add(set);
                line.Append($"{smr.name}: {mesh.vertexCount} vertices / {set.triangles[0]} triangles -> " +
                            $"mid {set.meshes[ClothLod.Mid].vertexCount} / {set.triangles[1]}, far {set.meshes[ClothLod.Far].vertexCount} / {set.triangles[2]}; ");
            }
            holder.lods = sets.ToArray();
            return line.ToString();
        }

        /// <summary>The levels of one mesh (null when it can't be made).</summary>
        public static ClothingModel.Lod Build(Mesh mesh, string name)
        {
            var copy = Object.Instantiate(mesh);
            try
            {
                MeshLodUtility.GenerateMeshLods(copy, 8);
                int levels = copy.lodCount;
                if (levels < 2) return null;
                var total = new long[levels];
                for (int l = 0; l < levels; l++)
                    for (int s = 0; s < copy.subMeshCount; s++) total[l] += copy.GetLod(s, l).indexCount / 3;
                int Pick(float share, int from)
                {
                    for (int l = from; l < levels; l++) if (total[l] <= share * total[0]) return l;
                    return levels - 1;
                }
                int mid = Pick(MidShare, 1);
                int far = Mathf.Max(Pick(FarShare, mid), Mathf.Min(mid + 1, levels - 1));
                var set = new ClothingModel.Lod
                {
                    fullVertices = mesh.vertexCount,
                    meshes = new[] { Compact(copy, mid, name + "_mid"), Compact(copy, far, name + "_far"), Hidden(copy, name + "_hidden") },
                    triangles = new[] { (int)total[0], (int)total[mid], (int)total[far] },
                };
                return set;
            }
            finally { Object.DestroyImmediate(copy); }
        }

        /// <summary>A mesh of its own with only what one level of <paramref name="src"/> (a mesh with Mesh LODs) draws.</summary>
        static Mesh Compact(Mesh src, int level, string name)
        {
            int vc = src.vertexCount;
            var triangles = new int[src.subMeshCount][];
            var used = new bool[vc];
            for (int s = 0; s < src.subMeshCount; s++)
            {
                triangles[s] = src.GetIndices(s, level, true);
                foreach (int i in triangles[s]) used[i] = true;
            }
            var remap = new int[vc];
            var keep = new List<int>();
            for (int i = 0; i < vc; i++)
            {
                remap[i] = used[i] ? keep.Count : -1;
                if (used[i]) keep.Add(i);
            }

            var m = new Mesh { name = name, indexFormat = keep.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            m.SetVertices(Take(src.vertices, keep));
            if (src.HasVertexAttribute(VertexAttribute.Normal)) m.SetNormals(Take(src.normals, keep));
            if (src.HasVertexAttribute(VertexAttribute.Tangent)) m.SetTangents(Take(src.tangents, keep));
            if (src.HasVertexAttribute(VertexAttribute.Color)) m.colors32 = Take(src.colors32, keep);
            for (int ch = 0; ch < 8; ch++)
            {
                var attribute = VertexAttribute.TexCoord0 + ch;
                if (!src.HasVertexAttribute(attribute)) continue;
                switch (src.GetVertexAttributeDimension(attribute))
                {
                    case 2: { var l = new List<Vector2>(); src.GetUVs(ch, l); m.SetUVs(ch, Take(l, keep)); break; }
                    case 3: { var l = new List<Vector3>(); src.GetUVs(ch, l); m.SetUVs(ch, Take(l, keep)); break; }
                    default: { var l = new List<Vector4>(); src.GetUVs(ch, l); m.SetUVs(ch, Take(l, keep)); break; }
                }
            }
            var weights = src.boneWeights;
            if (weights.Length == vc) m.boneWeights = Take(weights, keep);
            m.bindposes = src.bindposes;

            m.subMeshCount = src.subMeshCount;
            for (int s = 0; s < src.subMeshCount; s++)
                m.SetTriangles(triangles[s].Select(i => remap[i]).ToList(), s, true); // bounds of each submesh too (the whole mesh keeps the source's, below)

            var dv = new Vector3[vc];
            var dn = new Vector3[vc];
            var dt = new Vector3[vc];
            for (int i = 0; i < src.blendShapeCount; i++)
            {
                string shape = src.GetBlendShapeName(i);
                for (int f = 0; f < src.GetBlendShapeFrameCount(i); f++)
                {
                    src.GetBlendShapeFrameVertices(i, f, dv, dn, dt);
                    m.AddBlendShapeFrame(shape, src.GetBlendShapeFrameWeight(i, f), Take(dv, keep), Take(dn, keep), Take(dt, keep));
                }
            }
            m.bounds = src.bounds;
            return m;
        }

        /// <summary>The same mesh without a single vertex (jewelry too small to see): the renderer draws and skins nothing, and the
        /// blend shape names and order stay, so the character's sliders still find their index.</summary>
        static Mesh Hidden(Mesh src, string name)
        {
            var m = new Mesh { name = name, indexFormat = IndexFormat.UInt16 };
            m.subMeshCount = src.subMeshCount;
            m.bindposes = src.bindposes;
            for (int i = 0; i < src.blendShapeCount; i++)
                for (int f = 0; f < src.GetBlendShapeFrameCount(i); f++)
                    m.AddBlendShapeFrame(src.GetBlendShapeName(i), src.GetBlendShapeFrameWeight(i, f), Array.Empty<Vector3>(), Array.Empty<Vector3>(), Array.Empty<Vector3>());
            m.bounds = src.bounds;
            return m;
        }

        static T[] Take<T>(T[] all, List<int> keep)
        {
            var r = new T[keep.Count];
            for (int i = 0; i < r.Length; i++) r[i] = all[keep[i]];
            return r;
        }

        static List<T> Take<T>(List<T> all, List<int> keep)
        {
            var r = new List<T>(keep.Count);
            for (int i = 0; i < keep.Count; i++) r.Add(all[keep[i]]);
            return r;
        }

        // ------------------------------------------------------------------ batch + report

        /// <summary>Batch: the levels of every heavy model, then the report lines. -lodForce 1 makes every set again, -lodOnly a,b only the files
        /// whose name contains one of the words.</summary>
        public static void Batch()
        {
            try
            {
                var args = Environment.GetCommandLineArgs();
                bool force = Arg(args, "-lodForce", "0") == "1";
                var only = Arg(args, "-lodOnly", "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                Debug.Log(EnsureAll(force, only));
                Debug.Log("[ClothLods] " + Report());
                EditorApplication.Exit(0);
            }
            catch (Exception e)
            {
                Debug.LogError("[ClothLods] " + e);
                EditorApplication.Exit(2);
            }
        }

        /// <summary>What the stored sets hold: a line per model (for the validation report and the batch).</summary>
        public static string Report()
        {
            var sb = new StringBuilder();
            int models = 0, sets = 0;
            long bytes = 0;
            foreach (var guid in AssetDatabase.FindAssets("t:" + nameof(ClothingModel), new[] { ClothingModels.Folder }))
            {
                var holder = AssetDatabase.LoadAssetAtPath<ClothingModel>(AssetDatabase.GUIDToAssetPath(guid));
                if (holder == null || holder.lods == null || holder.lods.Length == 0) continue;
                models++;
                foreach (var lod in holder.lods)
                {
                    sets++;
                    foreach (var m in lod.meshes) if (m != null) bytes += UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(m);
                }
            }
            sb.Append($"{sets} renderers of {models} models have levels of detail, {bytes / 1048576} MB");
            return sb.ToString();
        }

        /// <summary>The validation report's check of one model: every heavy renderer has levels, they name the renderer's own blend shapes in
        /// the same order and bones, their vertex counts go down (the last one has none), and the stored triangle counts agree.
        /// Adds a line to <paramref name="problems"/> for each fault.</summary>
        public static void Check(ClothingModel holder, GameObject model, int min, string label, List<string> problems, ref int sets, ref int heavyBare)
        {
            foreach (var smr in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var full = smr.sharedMesh;
                if (full == null || full.vertexCount < min) continue;
                var lod = holder != null && holder.lods != null
                    ? holder.lods.FirstOrDefault(l => l.renderer == smr.name && l.fullVertices == full.vertexCount) : null;
                if (lod == null) { heavyBare++; problems.Add($"{label}/{smr.name}: {full.vertexCount} vertices and no levels"); continue; }
                sets++;
                if (lod.meshes == null || lod.meshes.Length != 3 || lod.meshes.Any(m => m == null)) { problems.Add($"{label}/{smr.name}: levels missing"); continue; }
                var mid = lod.meshes[ClothLod.Mid];
                var far = lod.meshes[ClothLod.Far];
                var hidden = lod.meshes[ClothLod.Hidden];
                if (!(mid.vertexCount < full.vertexCount && far.vertexCount < mid.vertexCount && hidden.vertexCount == 0))
                    problems.Add($"{label}/{smr.name}: vertices {full.vertexCount} / {mid.vertexCount} / {far.vertexCount} / {hidden.vertexCount} do not go down");
                foreach (var m in lod.meshes)
                {
                    if (m.blendShapeCount != full.blendShapeCount || m.subMeshCount != full.subMeshCount || m.bindposes.Length != full.bindposes.Length)
                    { problems.Add($"{label}/{smr.name}/{m.name}: {m.blendShapeCount} shapes, {m.subMeshCount} submeshes, {m.bindposes.Length} bindposes vs {full.blendShapeCount}, {full.subMeshCount}, {full.bindposes.Length}"); continue; }
                    for (int i = 0; i < full.blendShapeCount; i++)
                        if (m.GetBlendShapeName(i) != full.GetBlendShapeName(i) || m.GetBlendShapeFrameCount(i) != full.GetBlendShapeFrameCount(i))
                        { problems.Add($"{label}/{smr.name}/{m.name}: blend shape {i} is {m.GetBlendShapeName(i)}, not {full.GetBlendShapeName(i)}"); break; }
                }
                if (mid.vertexCount > 0 && mid.boneWeights.Length != mid.vertexCount) problems.Add($"{label}/{smr.name}: mid mesh without bone weights");
                if (lod.triangles == null || lod.triangles.Length != 3) problems.Add($"{label}/{smr.name}: triangle counts missing");
            }
        }

        static string Arg(string[] a, string name, string fallback)
        {
            int i = Array.IndexOf(a, name);
            return i >= 0 && i + 1 < a.Length ? a[i + 1] : fallback;
        }
    }
}
