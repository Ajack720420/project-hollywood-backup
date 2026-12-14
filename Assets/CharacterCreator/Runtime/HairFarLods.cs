using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;

namespace SlopCreator.Characters
{
    /// <summary>
    /// Far levels of detail of the hair meshes (2026-12-08, work/perf/STATUS.md "Far hair + clothes"). A braided style is ~150k
    /// triangles; at 12 m six braided men drew ~2 M hair triangles in every pass. Editor/HairFarLods.cs lets Unity simplify each heavy
    /// hair renderer (MeshLodUtility on a copy) and keeps only the chosen INDEX lists of a mid (~<see cref="MidShare"/>) and a far
    /// (~<see cref="FarShare"/>) level in a small binary file next to the model (<see cref="HairModel.farLods"/>): no meshes, no shapes
    /// (a hair model has 60+ shapes; stored compacted meshes would be ~30 MB a style). <see cref="FarShapes"/> builds the far mesh at
    /// run time from the worn mesh (fitted copy, mirrored drape, personal face copy: any mesh with the model's vertices) with its
    /// sliders baked in, keeping only the vertices the level uses.
    /// File: "SHL1", renderer count; per renderer: name, full vertex count, submesh count, the first triangle of submesh 0 (a mirrored
    /// drape has it reversed), level count; per level: per submesh an index count and the indices (into the full vertex buffer).
    /// </summary>
    public static class HairFarLods
    {
        public const float MidShare = 0.30f, FarShare = 0.10f;
        /// <summary>Character height on screen (px) under which the far level is drawn (the mid level under FarShapes.FreezeBelow).</summary>
        public static float FarBelow = 200f;
        /// <summary>Switch: false = the frozen copies keep every triangle (as before 2026-12-08).</summary>
        public static bool Enabled = true;

        public sealed class Set
        {
            public string renderer;
            public int fullVertices;
            public int[] firstTriangle;
            public int[][][] levels; // [level][submesh] = indices into the full mesh
        }

        static readonly Dictionary<EntityId, TextAsset> ByModel = new Dictionary<EntityId, TextAsset>();
        static readonly LruCache<EntityId, List<Set>> Parsed = new LruCache<EntityId, List<Set>>(8);

        /// <summary>HairLibrary.LoadModel tells which file holds a model's levels.</summary>
        public static void Register(GameObject model, TextAsset data)
        {
            if (model == null) return;
            if (data != null) ByModel[model.GetEntityId()] = data;
            else ByModel.Remove(model.GetEntityId());
        }

        /// <summary>The levels of a model's renderer, or null.</summary>
        public static Set Of(GameObject model, string rendererName)
        {
            if (model == null || !ByModel.TryGetValue(model.GetEntityId(), out var data) || data == null) return null;
            var sets = Read(data);
            if (sets == null) return null;
            foreach (var s in sets) if (s.renderer == rendererName) return s;
            return null;
        }

        /// <summary>Marks the parts a hair model was attached as with the levels of their renderer (ApplyHairStyle).</summary>
        public static void Tag(IList<SkinnedMeshRenderer> parts, GameObject model)
        {
            if (parts == null) return;
            foreach (var smr in parts)
            {
                if (smr == null) continue;
                string src = smr.name.StartsWith("Hair:", System.StringComparison.Ordinal) ? smr.name.Substring(5) : smr.name;
                var set = Of(model, src);
                if (set == null) continue;
                if (!smr.TryGetComponent<HairFarLodTag>(out var tag)) tag = smr.gameObject.AddComponent<HairFarLodTag>();
                tag.set = set;
            }
        }

        public static List<Set> Read(TextAsset data)
        {
            var key = data.GetEntityId();
            if (Parsed.TryGetValue(key, out var sets)) return sets;
            sets = Parse(data.bytes);
            Parsed[key] = sets;
            return sets;
        }

        public static List<Set> Parse(byte[] bytes)
        {
            if (bytes == null || bytes.Length < 8) return null;
            using var r = new BinaryReader(new MemoryStream(bytes), Encoding.UTF8);
            if (new string(r.ReadChars(4)) != "SHL1") return null;
            int count = r.ReadInt32();
            var sets = new List<Set>(count);
            for (int k = 0; k < count; k++)
            {
                var s = new Set { renderer = r.ReadString(), fullVertices = r.ReadInt32() };
                int sub = r.ReadInt32();
                s.firstTriangle = new[] { r.ReadInt32(), r.ReadInt32(), r.ReadInt32() };
                int levels = r.ReadInt32();
                s.levels = new int[levels][][];
                for (int l = 0; l < levels; l++)
                {
                    s.levels[l] = new int[sub][];
                    for (int m = 0; m < sub; m++)
                    {
                        int n = r.ReadInt32();
                        var idx = new int[n];
                        for (int i = 0; i < n; i++) idx[i] = r.ReadInt32();
                        s.levels[l][m] = idx;
                    }
                }
                sets.Add(s);
            }
            return sets;
        }

        public static byte[] Write(List<Set> sets)
        {
            using var ms = new MemoryStream();
            using (var w = new BinaryWriter(ms, Encoding.UTF8))
            {
                w.Write("SHL1".ToCharArray());
                w.Write(sets.Count);
                foreach (var s in sets)
                {
                    w.Write(s.renderer);
                    w.Write(s.fullVertices);
                    int sub = s.levels.Length > 0 ? s.levels[0].Length : 0;
                    w.Write(sub);
                    foreach (int i in s.firstTriangle) w.Write(i);
                    w.Write(s.levels.Length);
                    foreach (var level in s.levels)
                        foreach (var idx in level)
                        {
                            w.Write(idx.Length);
                            foreach (int i in idx) w.Write(i);
                        }
                }
            }
            return ms.ToArray();
        }

        // ------------------------------------------------------------------ the run-time mesh of one level

        /// <summary>One level of one worn mesh: the vertices kept (indices into it), and a mesh of only those with every attribute but
        /// positions / normals / tangents (filled per character from the baked arrays) and the shape names with empty frames.</summary>
        public sealed class Shell
        {
            public Mesh mesh;
            public int[] keep;
        }

        static readonly Dictionary<(EntityId, int), Shell> Shells = new Dictionary<(EntityId, int), Shell>();

        /// <summary>The shell of a level of <paramref name="own"/> (1 = mid, 2 = far), or null when the stored set does not fit it.</summary>
        public static Shell ShellOf(Mesh own, Set set, int level)
        {
            if (own == null || set == null || level < 1 || level > set.levels.Length || own.vertexCount != set.fullVertices ||
                own.subMeshCount != set.levels[level - 1].Length) return null;
            var key = (own.GetEntityId(), level);
            if (Shells.TryGetValue(key, out var shell) && shell.mesh != null) return shell;
            if (Shells.Count > 64) ReleaseAll();
            bool mirrored;
            {
                var first = own.GetIndices(0);
                if (first.Length < 3) return null;
                var f = set.firstTriangle;
                if (first[0] == f[0] && first[1] == f[1] && first[2] == f[2]) mirrored = false;
                else if (first[0] == f[0] && first[1] == f[2] && first[2] == f[1]) mirrored = true;
                else return null; // not the model's triangles
            }
            shell = Build(own, set.levels[level - 1], mirrored, own.name + (level == 1 ? "_farMid" : "_farLow"));
            Shells[key] = shell;
            return shell;
        }

        public static void ReleaseAll()
        {
            foreach (var s in Shells.Values) if (s.mesh != null) Kill(s.mesh);
            Shells.Clear();
        }

        /// <summary>A mesh of only what <paramref name="triangles"/> (indices into <paramref name="src"/>) draw. <paramref name="shapes"/>: every
        /// blend shape frame copied (garments: their shapes stay live), else the names with empty frames. <paramref name="drawn"/>: only
        /// triangles whose vertices all are drawn by <paramref name="src"/> itself (a copy without what a jacket covers, without the hood).</summary>
        public static Shell Build(Mesh src, int[][] triangles, bool mirrored, string name, bool shapes = false, bool[] drawn = null)
        {
            int vc = src.vertexCount;
            if (drawn != null)
            {
                var kept = new int[triangles.Length][];
                for (int s = 0; s < triangles.Length; s++)
                {
                    var l = new List<int>(triangles[s].Length);
                    var t = triangles[s];
                    for (int i = 0; i + 2 < t.Length; i += 3)
                        if (drawn[t[i]] && drawn[t[i + 1]] && drawn[t[i + 2]]) { l.Add(t[i]); l.Add(t[i + 1]); l.Add(t[i + 2]); }
                    kept[s] = l.ToArray();
                }
                triangles = kept;
            }
            var used = new bool[vc];
            foreach (var t in triangles) foreach (int i in t) used[i] = true;
            var remap = new int[vc];
            var keep = new List<int>();
            for (int i = 0; i < vc; i++)
            {
                remap[i] = used[i] ? keep.Count : -1;
                if (used[i]) keep.Add(i);
            }
            var m = new Mesh { name = name, indexFormat = keep.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            var keepA = keep.ToArray();
            m.SetVertices(Take(src.vertices, keepA));
            if (src.HasVertexAttribute(VertexAttribute.Normal)) m.SetNormals(Take(src.normals, keepA));
            if (src.HasVertexAttribute(VertexAttribute.Tangent)) m.SetTangents(Take(src.tangents, keepA));
            if (src.HasVertexAttribute(VertexAttribute.Color)) m.colors32 = Take(src.colors32, keepA);
            for (int ch = 0; ch < 8; ch++)
            {
                var attribute = VertexAttribute.TexCoord0 + ch;
                if (!src.HasVertexAttribute(attribute)) continue;
                switch (src.GetVertexAttributeDimension(attribute))
                {
                    case 2: { var l = new List<Vector2>(); src.GetUVs(ch, l); m.SetUVs(ch, Take(l.ToArray(), keepA)); break; }
                    case 3: { var l = new List<Vector3>(); src.GetUVs(ch, l); m.SetUVs(ch, Take(l.ToArray(), keepA)); break; }
                    default: { var l = new List<Vector4>(); src.GetUVs(ch, l); m.SetUVs(ch, Take(l.ToArray(), keepA)); break; }
                }
            }
            var weights = src.boneWeights;
            if (weights.Length == vc) m.boneWeights = Take(weights, keepA);
            m.bindposes = src.bindposes;
            m.subMeshCount = triangles.Length;
            for (int s = 0; s < triangles.Length; s++)
            {
                var t = new int[triangles[s].Length];
                for (int i = 0; i + 2 < t.Length; i += 3)
                {
                    t[i] = remap[triangles[s][i]];
                    t[i + 1] = remap[triangles[s][mirrored ? i + 2 : i + 1]];
                    t[i + 2] = remap[triangles[s][mirrored ? i + 1 : i + 2]];
                }
                m.SetTriangles(t, s, false);
            }
            var zero = new Vector3[keepA.Length];
            Vector3[] dv = shapes ? new Vector3[vc] : null, dn = shapes ? new Vector3[vc] : null, dt = shapes ? new Vector3[vc] : null;
            for (int s = 0; s < src.blendShapeCount; s++)
            {
                int fc = src.GetBlendShapeFrameCount(s);
                if (!shapes) { m.AddBlendShapeFrame(src.GetBlendShapeName(s), src.GetBlendShapeFrameWeight(s, fc - 1), zero, zero, zero); continue; }
                for (int f = 0; f < fc; f++)
                {
                    src.GetBlendShapeFrameVertices(s, f, dv, dn, dt);
                    m.AddBlendShapeFrame(src.GetBlendShapeName(s), src.GetBlendShapeFrameWeight(s, f), Take(dv, keepA), Take(dn, keepA), Take(dt, keepA));
                }
            }
            m.bounds = src.bounds;
            return new Shell { mesh = m, keep = keepA };
        }

        public static T[] Take<T>(T[] all, int[] keep)
        {
            var r = new T[keep.Length];
            for (int i = 0; i < r.Length; i++) r[i] = all[keep[i]];
            return r;
        }

        static void Kill(Object o)
        {
            if (Application.isPlaying) Object.Destroy(o);
            else Object.DestroyImmediate(o);
        }
    }
}
