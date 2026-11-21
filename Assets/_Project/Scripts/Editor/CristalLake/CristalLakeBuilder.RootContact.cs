#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ProjectHollywood.Editor.FreakwoodHills;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor.CristalLake
{
    public static partial class CristalLakeBuilder
    {
        const string RootReview = "Recordings/TreeRootContact_2026-11-09";

        static void PineTrunk(Geo g, Vector3 foot, float height, float radius, float twist)
        {
            int segments = radius >= .2f ? 18 : 12;
            var axis = new Vector2(-radius * .7f, height * .95f - .6f);
            var pn = new Vector2(axis.normalized.y, -axis.normalized.x);
            for (int i = 0; i < segments; i++)
            {
                float a = twist + i * Mathf.PI * 2 / segments, b = twist + (i + 1) * Mathf.PI * 2 / segments;
                var da = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)); var db = new Vector3(Mathf.Cos(b), 0, Mathf.Sin(b));
                var a0 = foot + da * radius + Vector3.up * .6f; var b0 = foot + db * radius + Vector3.up * .6f;
                var a1 = foot + da * radius * .3f + Vector3.up * height * .95f;
                var b1 = foot + db * radius * .3f + Vector3.up * height * .95f;
                var na = da * pn.x + Vector3.up * pn.y; var nb = db * pn.x + Vector3.up * pn.y;
                Vector2 U(float angle, float y) => new Vector2(angle * radius, y) / g.tile;
                g.TriSmoothUV(a0, a1, b0, na, na, nb, U(a, .9f), U(a, .9f + axis.magnitude), U(b, .9f));
                g.TriSmoothUV(b0, a1, b1, nb, na, nb, U(b, .9f), U(a, .9f + axis.magnitude), U(b, .9f + axis.magnitude));
            }
        }

        static void PineRootBase(Geo g, Vector3 foot, float radius, float twist, float[] angles, float[] reaches)
        {
            const int rows = 5, segments = 36;
            int trunkSegments = radius >= .2f ? 18 : 12;
            var points = new Vector3[rows, segments + 1]; var normals = new Vector3[rows, segments + 1];
            var uv = new Vector2[rows, segments + 1];
            float[] widths = { 1, 1.08f, 1.25f, 1.4f, 1.42f }, flare = { 0, .12f, .65f, 1.1f, 1.22f };
            for (int row = 0; row < rows; row++)
                for (int i = 0; i < segments; i++)
                {
                    float a = twist + i * Mathf.PI * 2 / segments;
                    var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                    float lobe = 0;
                    for (int k = 0; k < angles.Length; k++) lobe = Mathf.Max(lobe,
                        Mathf.Pow(Mathf.Max(0, Mathf.Cos(a - angles[k])), 14) * reaches[k] / (radius * 3.1f));
                    var p = foot + d * radius * (widths[row] + flare[row] * lobe);
                    float soil = Height(p.x, p.z);
                    p.y = row == 0 ? foot.y + .6f : soil + (row == 1 ? radius * .55f : row == 2 ? .025f : row == 3 ? -.09f : -.28f);
                    if (row == 0)
                    {
                        // Match the original polygonal trunk ring exactly; no gap or ledge at the join.
                        float at = i * trunkSegments / (float)segments; int edge = Mathf.FloorToInt(at);
                        float a0 = twist + edge * Mathf.PI * 2 / trunkSegments, a1 = twist + (edge + 1) * Mathf.PI * 2 / trunkSegments;
                        p = foot + Vector3.Lerp(new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0)),
                            new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1)), at - edge) * radius + Vector3.up * .6f;
                    }
                    points[row, i] = p;
                    uv[row, i] = new Vector2(a * radius, p.y - foot.y + .3f) / g.tile;
                }
            for (int row = 0; row < rows; row++)
                for (int i = 0; i < segments; i++)
                {
                    var around = points[row, (i + 1) % segments] - points[row, (i + segments - 1) % segments];
                    var down = points[Mathf.Min(rows - 1, row + 1), i] - points[Mathf.Max(0, row - 1), i];
                    normals[row, i] = Vector3.Cross(around, down).normalized;
                    if (Vector3.Dot(normals[row, i], Vector3.ProjectOnPlane(points[row, i] - foot, Vector3.up)) < 0) normals[row, i] *= -1;
                    if (row == 0) normals[row, i] = (Vector3.ProjectOnPlane(points[row, i] - foot, Vector3.up).normalized + Vector3.up * .015f).normalized;
                }
            for (int row = 0; row < rows; row++)
            {
                points[row, segments] = points[row, 0]; normals[row, segments] = normals[row, 0];
                uv[row, segments] = uv[row, 0] + Vector2.right * (Mathf.PI * 2 * radius / g.tile);
            }
            for (int row = 0; row + 1 < rows; row++)
                for (int i = 0; i < segments; i++)
                {
                    g.TriSmoothUV(points[row, i], points[row + 1, i], points[row + 1, i + 1], normals[row, i], normals[row + 1, i], normals[row + 1, i + 1], uv[row, i], uv[row + 1, i], uv[row + 1, i + 1]);
                    g.TriSmoothUV(points[row, i], points[row + 1, i + 1], points[row, i + 1], normals[row, i], normals[row + 1, i + 1], normals[row, i + 1], uv[row, i], uv[row + 1, i + 1], uv[row, i + 1]);
                }
        }

        sealed class RootTree
        {
            public Vector3 foot; public float radius, twist, join;
            public int component; public readonly List<float> angles = new List<float>(), reaches = new List<float>();
        }

        static Mesh EmbedTreeBases(Mesh source, List<string> report, out int treeCount)
        {
            var v = source.vertices; var n = source.normals; var uv = source.uv; var triangles = source.triangles;
            var parent = Enumerable.Range(0, v.Length).ToArray();
            int Find(int a) { while (a != parent[a]) { parent[a] = parent[parent[a]]; a = parent[a]; } return a; }
            void Union(int a, int b) { a = Find(a); b = Find(b); if (a != b) parent[b] = a; }
            var weld = new Dictionary<(int, int, int), int>();
            for (int i = 0; i < v.Length; i++)
            {
                var key = (Mathf.RoundToInt(v[i].x * 10000), Mathf.RoundToInt(v[i].y * 10000), Mathf.RoundToInt(v[i].z * 10000));
                if (weld.TryGetValue(key, out int previous)) Union(i, previous); else weld.Add(key, i);
            }
            for (int i = 0; i < triangles.Length; i += 3) { Union(triangles[i], triangles[i + 1]); Union(triangles[i], triangles[i + 2]); }
            var groups = Enumerable.Range(0, v.Length).GroupBy(Find).ToDictionary(g => g.Key, g => g.ToArray());
            var trees = new List<RootTree>();
            foreach (var pair in groups)
            {
                float low = pair.Value.Min(i => v[i].y), high = pair.Value.Max(i => v[i].y);
                if (high - low < 8) continue;
                var bottom = pair.Value.Where(i => v[i].y < low + .001f).ToArray();
                var centre = new Vector3((bottom.Min(i => v[i].x) + bottom.Max(i => v[i].x)) * .5f, low + .3f,
                    (bottom.Min(i => v[i].z) + bottom.Max(i => v[i].z)) * .5f);
                float radius = bottom.Average(i => new Vector2(v[i].x - centre.x, v[i].z - centre.z).magnitude) / 1.3f;
                if (radius < .18f || radius > .45f) throw new InvalidOperationException("Unexpected pine trunk radius in " + source.name);
                var tree = new RootTree { foot = centre, radius = radius, join = low + .9f, component = pair.Key };
                // The upper band's original UV provides its exact unwrapped seam angle.
                int upper = -1;
                for (int k = 0; k < triangles.Length; k += 3)
                    if (Find(triangles[k]) == pair.Key && new[] { triangles[k], triangles[k + 1], triangles[k + 2] }.Any(i => v[i].y > tree.join + .01f))
                        foreach (int i in new[] { triangles[k], triangles[k + 1], triangles[k + 2] })
                            if (Mathf.Abs(v[i].y - tree.join) < .001f && (upper < 0 || i < upper)) upper = i;
                if (upper < 0) throw new InvalidOperationException("Pine join ring missing in " + source.name);
                tree.twist = uv[upper].x * 2f / radius;
                trees.Add(tree);
            }
            treeCount = trees.Count;
            if (treeCount == 0) return null;
            var removed = new HashSet<int>();
            foreach (var pair in groups.Where(g => g.Value.Length == 48 || g.Value.Length == 72))
            {
                var indices = pair.Value.OrderBy(i => v[i].y).ToArray();
                var tip = indices.Take(indices.Length / 2).Select(i => v[i]).Aggregate(Vector3.zero, (a, b) => a + b) / (indices.Length / 2);
                var neck = indices.Skip(indices.Length / 2).Select(i => v[i]).Aggregate(Vector3.zero, (a, b) => a + b) / (indices.Length / 2);
                // In close groves a root tip can be closer to the next tree. Its buried inner end identifies its own trunk.
                var tree = trees.OrderBy(t => Vector2.Distance(new Vector2(t.foot.x, t.foot.z), new Vector2(neck.x, neck.z))).First();
                float distance = Vector2.Distance(new Vector2(tree.foot.x, tree.foot.z), new Vector2(tip.x, tip.z));
                if (distance < tree.radius * 2.3f || distance > tree.radius * 3.9f ||
                    Vector2.Distance(new Vector2(tree.foot.x, tree.foot.z), new Vector2(neck.x, neck.z)) > tree.radius ||
                    pair.Value.Max(i => v[i].y) > tree.foot.y + .55f || pair.Value.Min(i => v[i].y) > tree.foot.y) continue;
                tree.angles.Add(Mathf.Atan2(tip.z - tree.foot.z, tip.x - tree.foot.x)); tree.reaches.Add(distance); removed.Add(pair.Key);
            }
            if (trees.Any(t => t.angles.Count != 4)) throw new InvalidOperationException("Expected four existing root tubes per pine in " + source.name + ": " + string.Join(",", trees.Select(t => t.angles.Count)));
            var lower = trees.ToDictionary(t => t.component, t => t.join);
            var outputV = new List<Vector3>(); var outputN = new List<Vector3>(); var outputU = new List<Vector2>(); var outputT = new List<int>();
            var compact = new Dictionary<(Vector3, Vector3, Vector2), int>();
            void Add(Vector3 p, Vector3 normal, Vector2 texture)
            {
                var key = (p, normal, texture);
                if (!compact.TryGetValue(key, out int index)) { index = outputV.Count; compact.Add(key, index); outputV.Add(p); outputN.Add(normal); outputU.Add(texture); }
                outputT.Add(index);
            }
            int kept = 0;
            for (int i = 0; i < triangles.Length; i += 3)
            {
                int component = Find(triangles[i]);
                if (removed.Contains(component) || lower.TryGetValue(component, out float join) &&
                    Mathf.Max(v[triangles[i]].y, Mathf.Max(v[triangles[i + 1]].y, v[triangles[i + 2]].y)) <= join + .001f) continue;
                for (int k = 0; k < 3; k++) { int at = triangles[i + k]; Add(v[at], n[at], uv[at]); }
                kept++;
            }
            var bases = new Geo(2f);
            foreach (var tree in trees)
            {
                PineRootBase(bases, tree.foot, tree.radius, tree.twist, tree.angles.ToArray(), tree.reaches.ToArray());
                report.Add($"{source.name}: base {tree.foot:F3}, radius {tree.radius:F3}; four root pegs replaced; lower edge follows soil at -0.28m");
            }
            var baseMesh = bases.ToMesh("Root collars");
            var bv = baseMesh.vertices; var bn = baseMesh.normals; var bu = baseMesh.uv;
            foreach (int i in baseMesh.triangles) Add(bv[i], bn[i], bu[i]);
            Object.DestroyImmediate(baseMesh);
            var result = new Mesh { name = source.name + "_Embedded", indexFormat = outputV.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            result.SetVertices(outputV); result.SetNormals(outputN); result.SetUVs(0, outputU); result.SetTriangles(outputT, 0); result.RecalculateTangents(); result.RecalculateBounds();
            report.Add($"{source.name}: preserved {kept} upper-trunk/branch/other triangles; {trees.Count} connected flared bases; {source.triangles.Length / 3} -> {outputT.Count / 3} triangles");
            return result;
        }

        [MenuItem("ProjectHollywood/Cristal Lake/Embed existing tree roots in soil")]
        public static void EmbedExistingTreeRoots()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            Directory.CreateDirectory(RootReview);
            var report = new List<string>(); var replacements = new Dictionary<Mesh, Mesh>(); int trees = 0;
            var filters = Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None).Where(f =>
                f.GetComponent<Renderer>()?.sharedMaterial?.name == "CL_PineBark" && f.sharedMesh &&
                (f.sharedMesh.name.StartsWith("CL_Pines_", StringComparison.Ordinal) ||
                 f.sharedMesh.name.StartsWith("CL_Loop_trail_", StringComparison.Ordinal))).ToArray();
            foreach (var filter in filters)
            {
                var original = filter.sharedMesh;
                if (replacements.TryGetValue(original, out var ready)) { filter.sharedMesh = ready; continue; }
                string sourcePath = AssetDatabase.GetAssetPath(original);
                if (sourcePath.EndsWith("_Embedded.asset", StringComparison.Ordinal))
                    original = AssetDatabase.LoadAssetAtPath<Mesh>(sourcePath.Replace("_Embedded.asset", ".asset"));
                var rebuilt = EmbedTreeBases(original, report, out int count);
                if (!rebuilt) continue;
                string path = AssetDatabase.GetAssetPath(original).Replace(".asset", "_Embedded.asset");
                var saved = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if (saved) { EditorUtility.CopySerialized(rebuilt, saved); Object.DestroyImmediate(rebuilt); EditorUtility.SetDirty(saved); }
                else { saved = rebuilt; AssetDatabase.CreateAsset(saved, path); }
                replacements[filter.sharedMesh] = saved; filter.sharedMesh = saved; trees += count;
            }
            if (trees < 800) throw new InvalidOperationException("Too few pine bases converted: " + trees);
            report.Insert(0, $"Embedded {trees} existing pine bases in {replacements.Count} shared bark meshes. Existing scene objects, foliage, transforms and colliders retained.");
            AssetDatabase.SaveAssets(); EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
            File.WriteAllLines(RootReview + "/geometry-validation.txt", report);
            Debug.Log("[RootContact] " + report[0]);
        }

        public static void ReviewTreeRoots()
        {
            int failures = CristalLakeValidation.Run();
            File.Copy(Output + "/validation.txt", RootReview + "/scene-validation.txt", true);
            if (failures > 0) throw new InvalidOperationException("Scene validation failures: " + failures);
            ProjectHollywood.Editor.OcclusionCullingBake.BakeCristalLake();
            CristalLakeValidation.Capture();
        }
    }
}
#endif
