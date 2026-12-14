using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace SlopCreator.Characters.Editor
{
    /// <summary>
    /// How clothes hang (2026-12-10: tees stood off the body like smooth balloons). tools/blender_scripts/drape_tops.py hangs each finished
    /// garment on the body with Blender's cloth solver and writes how far every vertex moved, for the garment and for the shapes that need
    /// another amount, into <c>garment.drape.bytes</c> beside the FBX. Added here at import: positions, normals, tangents and every blend
    /// shape's normals. Without the file (or when it no longer fits the FBX) the garment stays as it was built.
    /// </summary>
    public static class ClothDrape
    {
        /// <summary>How much deeper than it is the folds are lit; how dark their valleys get.</summary>
        const float FoldLight = 1.8f, ValleyShade = 0.32f;

        public const string Suffix = ".drape.bytes";

        public static string FileOf(string fbx) => Path.Combine(Path.GetDirectoryName(fbx) ?? "", Path.GetFileNameWithoutExtension(fbx) + Suffix).Replace('\\', '/');

        sealed class Data
        {
            public Vector3[] at, move;
            public Dictionary<string, Vector3[]> shapes = new Dictionary<string, Vector3[]>();
        }

        static Data Read(string path)
        {
            var bytes = File.ReadAllBytes(path);
            if (bytes.Length < 8 || Encoding.ASCII.GetString(bytes, 0, 4) != "SDR1") return null;
            using var raw = new MemoryStream(bytes, 4, bytes.Length - 4);
            using var z = new DeflateStream(raw, CompressionMode.Decompress);
            using var r = new BinaryReader(z);
            // Blender (x = the character's left, -y = front, z up) to Unity (x = right, y up, z = front)
            Vector3 Turn(float x, float y, float h) => new Vector3(-x, h, -y);
            int n = r.ReadInt32();
            var d = new Data { at = new Vector3[n] };
            for (int i = 0; i < n; i++) { float x = r.ReadSingle(), y = r.ReadSingle(), h = r.ReadSingle(); d.at[i] = Turn(x, y, h); }
            Vector3[] Moves()
            {
                var m = new Vector3[n];
                for (int i = 0; i < n; i++) { float x = r.ReadInt16() * 1e-5f, y = r.ReadInt16() * 1e-5f, h = r.ReadInt16() * 1e-5f; m[i] = Turn(x, y, h); }
                return m;
            }
            d.move = Moves();
            for (int k = r.ReadInt32(); k > 0; k--)
            {
                string name = Encoding.ASCII.GetString(r.ReadBytes(r.ReadInt32()));
                d.shapes[name] = Moves();
            }
            return d;
        }

        /// <summary>Returns a one-line report, or null without a file.</summary>
        public static string Apply(SkinnedMeshRenderer smr, string fbx)
        {
            var mesh = smr.sharedMesh;
            string file = FileOf(fbx);
            if (mesh == null || !File.Exists(file)) return null;
            var data = Read(file);
            if (data == null) return "ERROR: cannot read " + file;
            var V = mesh.vertices;
            int n = V.Length;

            // the mesh may lie on its back or be in centimeters: its bind pose stands like the file
            if (smr.bones.Length == 0 || smr.bones[0] == null || mesh.bindposes.Length == 0) return "ERROR: no skeleton";
            var stand = smr.bones[0].localToWorldMatrix * mesh.bindposes[0];
            var lie = stand.inverse;

            // which of the file's points each vertex is (the importer splits points at UV seams)
            const float cell = 0.0008f;
            (int, int, int) Cell(Vector3 p) => (Mathf.FloorToInt(p.x / cell), Mathf.FloorToInt(p.y / cell), Mathf.FloorToInt(p.z / cell));
            var grid = new Dictionary<(int, int, int), List<int>>();
            for (int i = 0; i < data.at.Length; i++)
            {
                var c = Cell(data.at[i]);
                if (!grid.TryGetValue(c, out var l)) grid[c] = l = new List<int>(1);
                l.Add(i);
            }
            var of = new int[n];
            int lost = 0;
            for (int i = 0; i < n; i++)
            {
                var p = stand.MultiplyPoint3x4(V[i]);
                var (cx, cy, cz) = Cell(p);
                float best = 0.0004f * 0.0004f;
                of[i] = -1;
                for (int x = -1; x <= 1; x++) for (int y = -1; y <= 1; y++) for (int q = -1; q <= 1; q++)
                    if (grid.TryGetValue((cx + x, cy + y, cz + q), out var l))
                        foreach (int j in l) { float e = (data.at[j] - p).sqrMagnitude; if (e < best) { best = e; of[i] = j; } }
                if (of[i] < 0) lost++;
            }
            if (lost > n / 200) return $"ERROR: {Path.GetFileName(file)} no longer fits the garment ({lost} of {n} points not found; mesh {stand.MultiplyPoint3x4(mesh.bounds.min):F3} {stand.MultiplyPoint3x4(mesh.bounds.max):F3}, file {Low(data.at):F3} {Low(data.at, -1):F3}): run drape_tops.py again";

            var tris = mesh.triangles;
            var ids = new Dictionary<Vector3, int>(n);
            var weld = new int[n];
            for (int i = 0; i < n; i++)
            {
                if (!ids.TryGetValue(V[i], out int id)) ids.Add(V[i], id = ids.Count);
                weld[i] = id;
            }
            var before = Normals(V, tris, weld, ids.Count);
            float most = 0f;
            var moved = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                var d = of[i] < 0 ? Vector3.zero : data.move[of[i]];
                most = Mathf.Max(most, d.magnitude);
                moved[i] = V[i] + lie.MultiplyVector(d);
            }
            // the garment's points are ~1.5 cm apart, so a fold comes out shallower than the cloth solver made it: light it deeper
            var folds = new Vector3[n];
            for (int i = 0; i < n; i++) folds[i] = moved[i] - V[i];
            var near = Neighbours(tris, weld, ids.Count);
            var wide = Spread(folds, near, weld, 8);
            var lit = new Vector3[n];
            for (int i = 0; i < n; i++) { folds[i] -= wide[weld[i]]; lit[i] = moved[i] + folds[i] * (FoldLight - 1f); }
            var after = Normals(lit, tris, weld, ids.Count);
            // and the valleys between the folds lie in a little shade
            var colors = mesh.colors;
            if (colors.Length == n)
            {
                var valley = new Vector3[n];
                for (int i = 0; i < n; i++) valley[i] = new Vector3(-Vector3.Dot(stand.MultiplyVector(folds[i]), stand.MultiplyVector(after[weld[i]]).normalized), 0, 0);
                if (mesh.name.Contains("puffer_"))
                {
                    // its pockets are gone: so is the shade they baked into the cloth under them
                    var shade = new Vector3[n];
                    for (int i = 0; i < n; i++) shade[i] = new Vector3(colors[i].r, 0, 0);
                    var wideShade = Spread(shade, near, weld, 14);
                    for (int i = 0; i < n; i++) colors[i].r = Mathf.Max(colors[i].r, wideShade[weld[i]].x);
                }
                var soft = Spread(valley, near, weld, 2);
                for (int i = 0; i < n; i++) colors[i].r *= 1f - ValleyShade * Mathf.SmoothStep(0f, 1f, soft[weld[i]].x / 0.005f);
                mesh.colors = colors;
            }
            var normals = mesh.normals;
            var tangents = mesh.tangents;
            for (int i = 0; i < n; i++)
            {
                var turn = Quaternion.FromToRotation(before[weld[i]], after[weld[i]]);
                normals[i] = (turn * normals[i]).normalized;
                if (tangents.Length != n) continue;
                var t = turn * new Vector3(tangents[i].x, tangents[i].y, tangents[i].z);
                tangents[i] = new Vector4(t.x, t.y, t.z, tangents[i].w);
            }

            var frames = new List<(string name, float weight, Vector3[] dv, Vector3[] dn, Vector3[] dt)>();
            var shaped = new Vector3[n];
            int changed = 0;
            for (int s = 0; s < mesh.blendShapeCount; s++)
            {
                string name = mesh.GetBlendShapeName(s);
                data.shapes.TryGetValue(CharacterBlendshapes.CleanName(name), out var extra);
                if (extra != null) changed++;
                for (int f = 0; f < mesh.GetBlendShapeFrameCount(s); f++)
                {
                    Vector3[] dv = new Vector3[n], dn = new Vector3[n], dt = new Vector3[n];
                    mesh.GetBlendShapeFrameVertices(s, f, dv, dn, dt);
                    bool moves = false;
                    for (int i = 0; i < n; i++)
                    {
                        if (extra != null && of[i] >= 0) dv[i] += lie.MultiplyVector(extra[of[i]]);
                        moves |= dv[i] != Vector3.zero;
                        shaped[i] = lit[i] + dv[i];
                    }
                    if (moves)
                    {
                        // the shape's normals on the hanging cloth (the importer's were worked out on the garment as it was built)
                        var there = Normals(shaped, tris, weld, ids.Count);
                        for (int i = 0; i < n; i++)
                        {
                            var a = after[weld[i]]; var b = there[weld[i]];
                            dn[i] = (a - b).sqrMagnitude < 1e-8f ? Vector3.zero : Quaternion.FromToRotation(a, b) * normals[i] - normals[i];
                        }
                    }
                    frames.Add((name, mesh.GetBlendShapeFrameWeight(s, f), dv, dn, dt));
                }
            }
            mesh.vertices = moved;
            if (mesh.name.Contains("puffer_cropped")) SitOnTheJacket(mesh, smr, moved, stand, near, weld);
            mesh.normals = normals;
            if (tangents.Length == n) mesh.tangents = tangents;
            mesh.ClearBlendShapes();
            foreach (var (name, weight, dv, dn, dt) in frames) mesh.AddBlendShapeFrame(name, weight, dv, dn, dt);
            mesh.RecalculateBounds();
            return $"{mesh.name}: hung, moved up to {100f * most:0.0} cm; {changed} shapes changed{(lost > 0 ? $"; {lost} points not found" : "")}";
        }

        /// <summary>The puffer's standing collar was skinned to the neck (87 %), the jacket under it to the chest: with the head turned it tore
        /// off the jacket, a hole beside the neck (2026-12-10). It skins like the jacket round its foot.</summary>
        static void SitOnTheJacket(Mesh mesh, SkinnedMeshRenderer smr, Vector3[] at, Matrix4x4 stand, List<int>[] near, int[] weld)
        {
            int neck = Array.FindIndex(smr.bones, b => b != null && b.name == "Neck");
            var bw = mesh.boneWeights;
            if (neck < 0 || bw.Length != at.Length) return;
            var part = new int[near.Length];
            for (int i = 0; i < part.Length; i++) part[i] = -1;
            var size = new List<int>();
            for (int s = 0; s < part.Length; s++)
            {
                if (part[s] >= 0) continue;
                var todo = new Stack<int>();
                todo.Push(s); part[s] = size.Count; size.Add(0);
                while (todo.Count > 0)
                {
                    int x = todo.Pop(); size[part[s]]++;
                    foreach (int y in near[x]) if (part[y] < 0) { part[y] = part[s]; todo.Push(y); }
                }
            }
            int shell = size.IndexOf(size.Max());
            float Share(BoneWeight w, int b) => (w.boneIndex0 == b ? w.weight0 : 0) + (w.boneIndex1 == b ? w.weight1 : 0) + (w.boneIndex2 == b ? w.weight2 : 0) + (w.boneIndex3 == b ? w.weight3 : 0);
            var sum = new float[size.Count]; var count = new int[size.Count];
            for (int i = 0; i < at.Length; i++) { int p = part[weld[i]]; sum[p] += Share(bw[i], neck); count[p]++; }
            var cloth = Enumerable.Range(0, at.Length).Where(i => part[weld[i]] == shell).ToArray();
            var pos = at.Select(p => stand.MultiplyPoint3x4(p)).ToArray();
            var result = (BoneWeight[])bw.Clone();
            for (int p = 0; p < size.Count; p++)
            {
                if (p == shell || size[p] < 200 || sum[p] / count[p] < 0.4f) continue;
                for (int i = 0; i < at.Length; i++)
                {
                    if (part[weld[i]] != p) continue;
                    float best = cloth.Min(j => (pos[j] - pos[i]).magnitude);
                    var mix = new Dictionary<int, float>();
                    foreach (int j in cloth)
                    {
                        float far = (pos[j] - pos[i]).magnitude - best;
                        if (far > 0.05f) continue;
                        float w = Mathf.Exp(-far * far / (0.02f * 0.02f));
                        void Add(int b, float v) { if (v > 0f) { mix.TryGetValue(b, out float o); mix[b] = o + v * w; } }
                        Add(bw[j].boneIndex0, bw[j].weight0); Add(bw[j].boneIndex1, bw[j].weight1); Add(bw[j].boneIndex2, bw[j].weight2); Add(bw[j].boneIndex3, bw[j].weight3);
                    }
                    var top = mix.OrderByDescending(k => k.Value).Take(4).ToList();
                    float all = top.Sum(k => k.Value);
                    while (top.Count < 4) top.Add(new KeyValuePair<int, float>(top[0].Key, 0f));
                    result[i] = new BoneWeight
                    {
                        boneIndex0 = top[0].Key, weight0 = top[0].Value / all, boneIndex1 = top[1].Key, weight1 = top[1].Value / all,
                        boneIndex2 = top[2].Key, weight2 = top[2].Value / all, boneIndex3 = top[3].Key, weight3 = top[3].Value / all,
                    };
                }
            }
            mesh.boneWeights = result;
        }

        static List<int>[] Neighbours(int[] tris, int[] weld, int points)
        {
            var sets = new HashSet<int>[points];
            for (int i = 0; i < points; i++) sets[i] = new HashSet<int>();
            for (int k = 0; k < tris.Length; k += 3)
            {
                int a = weld[tris[k]], b = weld[tris[k + 1]], c = weld[tris[k + 2]];
                sets[a].Add(b); sets[a].Add(c); sets[b].Add(a); sets[b].Add(c); sets[c].Add(a); sets[c].Add(b);
            }
            return sets.Select((s, i) => { s.Remove(i); return s.OrderBy(x => x).ToList(); }).ToArray();
        }

        /// <summary>A value per vertex averaged over the cloth, per cloth point.</summary>
        static Vector3[] Spread(Vector3[] v, List<int>[] near, int[] weld, int rounds)
        {
            var p = new Vector3[near.Length];
            for (int i = 0; i < v.Length; i++) p[weld[i]] = v[i];
            for (; rounds > 0; rounds--)
            {
                var q = new Vector3[p.Length];
                for (int i = 0; i < p.Length; i++)
                {
                    if (near[i].Count == 0) { q[i] = p[i]; continue; }
                    var sum = Vector3.zero;
                    foreach (int j in near[i]) sum += p[j];
                    q[i] = 0.5f * p[i] + 0.5f * sum / near[i].Count;
                }
                p = q;
            }
            return p;
        }

        static Vector3 Low(Vector3[] p, float sign = 1f)
        {
            var m = p[0] * sign;
            foreach (var q in p) m = Vector3.Min(m, q * sign);
            return m * sign;
        }

        /// <summary>Angle-weighted normals per cloth point (copies at UV seams joined).</summary>
        static Vector3[] Normals(Vector3[] v, int[] tris, int[] weld, int points)
        {
            var sum = new Vector3[points];
            for (int k = 0; k < tris.Length; k += 3)
            {
                int a = tris[k], b = tris[k + 1], c = tris[k + 2];
                Vector3 ab = v[b] - v[a], bc = v[c] - v[b], ca = v[a] - v[c];
                var face = Vector3.Cross(ab, -ca);
                float m = face.magnitude;
                if (m < 1e-14f) continue;
                face /= m;
                sum[weld[a]] += face * Corner(ab, -ca);
                sum[weld[b]] += face * Corner(bc, -ab);
                sum[weld[c]] += face * Corner(ca, -bc);
            }
            for (int i = 0; i < points; i++)
            {
                float m = sum[i].magnitude;
                sum[i] = m > 1e-9f ? sum[i] / m : Vector3.up;
            }
            return sum;
        }

        static float Corner(Vector3 a, Vector3 b)
        {
            float m = a.magnitude * b.magnitude;
            return m < 1e-14f ? 0f : Mathf.Acos(Mathf.Clamp(Vector3.Dot(a, b) / m, -1f, 1f));
        }

        /// <summary>Import again every garment that has (or, with -drapeAll 1, may have had) a drape file.
        /// <code>Unity.exe -batchmode -projectPath UnityProject -executeMethod SlopCreator.Characters.Editor.ClothDrape.ReimportBatch [-drapeOnly tee_,hoodie_]</code></summary>
        public static void ReimportBatch()
        {
            int code = 0, count = 0;
            try
            {
                var args = Environment.GetCommandLineArgs();
                string Arg(string a) { int i = Array.IndexOf(args, a); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
                var only = (Arg("-drapeOnly") ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                bool all = Arg("-drapeAll") == "1";
                foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { CharacterImportPostprocessor.Root.TrimEnd('/') }))
                {
                    var path = AssetDatabase.GUIDToAssetPath(guid);
                    if (!path.Contains("/Clothing/") || !(all || File.Exists(FileOf(path)))) continue;
                    if (only.Length > 0 && !only.Any(o => Path.GetFileName(path).StartsWith(o, StringComparison.Ordinal))) continue;
                    AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                    if (++count % 8 == 0) EditorUtility.UnloadUnusedAssetsImmediate();
                }
                AssetDatabase.SaveAssets();
                Debug.Log($"[ClothDrape] done: {count} files");
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                code = 1;
            }
            EditorApplication.Exit(code);
        }
    }
}
