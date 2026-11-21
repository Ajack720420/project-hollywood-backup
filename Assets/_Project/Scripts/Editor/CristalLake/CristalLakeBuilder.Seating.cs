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
using L = ProjectHollywood.Gameplay.CristalLakeLayout;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor.CristalLake
{
    public static partial class CristalLakeBuilder
    {
        const string SeatingReview = "Recordings/OutdoorSeating_2026-11-09";

        static Material[] OutdoorChairPaints()
        {
            var names = new[] { "Green", "Red", "Cream", "Black" };
            var colors = new[] { new Color(.12f, .26f, .16f), new Color(.5f, .1f, .07f), new Color(.78f, .74f, .62f), new Color(.05f, .05f, .055f) };
            return names.Select((name, i) => Flint(Mat("Adirondack" + name, colors[i], i == 3 ? .45f : .4f),
                "Wood095", albedo: false, tiling: 4f, normalScale: .12f, contrast: .18f, occlusion: .15f)).ToArray();
        }

        static List<Vector2> SeatingOutline(float width, float length, float radius)
        {
            var points = new List<Vector2>();
            for (int corner = 0; corner < 4; corner++)
            {
                var centre = new Vector2((corner < 2 ? 1 : -1) * (width * .5f - radius),
                    (corner == 0 || corner == 3 ? -1 : 1) * (length * .5f - radius));
                for (int i = 0; i <= 5; i++)
                {
                    float a = (-90 + corner * 90 + i * 18) * Mathf.Deg2Rad;
                    points.Add(centre + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius);
                }
            }
            return points;
        }

        static void SeatingBoard(Geo g, Vector3 top, Quaternion rotation, float width, float length, float depth, float radius)
        {
            var up = rotation * Vector3.up;
            g.RSlab(top - up * depth, rotation * Vector3.right, rotation * Vector3.forward, up, depth, SeatingOutline(width, length, radius));
        }

        static void AdirondackGeometry(Geo g, Vector3 foot, Quaternion rotation)
        {
            Vector3 P(float x, float y, float z) => foot + rotation * new Vector3(x, y, z);
            // Six existing seat boards form a shallow scoop, with rolled front and side edges.
            for (int k = 0; k < 6; k++)
            {
                float t = k / 5f, y = .36f - .11f * t - .025f * Mathf.Sin(t * Mathf.PI);
                float slope = (.11f + .025f * Mathf.PI * Mathf.Cos(t * Mathf.PI)) / .55f;
                SeatingBoard(g, P(0, y + .014f, .32f - k * .11f), rotation * Quaternion.Euler(-Mathf.Atan(slope) * Mathf.Rad2Deg, 0, 0), .64f, .095f, .032f, .025f);
            }
            // Five fanned back slats follow an arched crown, with rounded ends rather than square pickets.
            for (int k = 0; k < 5; k++)
            {
                float x = (k - 2) * .126f, crown = 1.14f - .14f * Mathf.Pow((k - 2) / 2f, 2);
                var r = rotation * Quaternion.Euler(-21, 0, -(k - 2) * 2.5f);
                float length = (crown - .235f) / Mathf.Cos(21 * Mathf.Deg2Rad), width = .115f, radius = width * .5f;
                var outline = new List<Vector2> { new Vector2(-radius, 0), new Vector2(radius, 0), new Vector2(radius, length - radius) };
                for (int i = 1; i <= 10; i++) { float a = i * Mathf.PI / 10; outline.Add(new Vector2(Mathf.Cos(a) * radius, length - radius + Mathf.Sin(a) * radius)); }
                var normal = r * Vector3.forward;
                g.RSlab(P(x, .235f, -.245f) - normal * .016f, r * Vector3.right, r * Vector3.up, normal, .032f, outline);
            }
            foreach (int s in new[] { -1, 1 })
            {
                SeatingBoard(g, P(s * .38f, .60f, -.01f), rotation, .13f, .78f, .035f, .055f);
                g.RBox(P(s * .38f, .29f, .3f), new Vector3(.055f, .58f, .065f), rotation);
                g.RBox(P(s * .33f, .29f, -.31f), new Vector3(.055f, .58f, .065f), rotation);
                var apron = new List<Vector2>();
                for (int k = 0; k <= 6; k++)
                {
                    float z = Mathf.Lerp(.37f, -.46f, k / 6f), t = Mathf.Clamp01((.32f - z) / .55f);
                    apron.Add(new Vector2(z, .347f - .11f * t - .025f * Mathf.Sin(t * Mathf.PI)));
                }
                for (int k = 6; k >= 0; k--) { var p = apron[k]; apron.Add(p + Vector2.down * .065f); }
                g.RSlab(P(s * .33f - .0275f, 0, 0), rotation * Vector3.forward, rotation * Vector3.up, rotation * Vector3.right, .055f, apron);
            }
        }

        static void DockBenchGeometry(Geo wood, Geo metal, Vector3 foot)
        {
            for (int k = 0; k < 3; k++)
                SeatingBoard(wood, foot + new Vector3(0, .466f - (k == 1 ? .008f : 0), (k - 1) * .13f), Quaternion.identity, 1.7f, .115f, .04f, .045f);
            var tilt = Quaternion.Euler(-12, 0, 0);
            foreach (float y in new[] { .635f, .805f })
            {
                // The board's broad face is vertical and reclined; soften its ends in the outline itself.
                var normal = tilt * Vector3.forward;
                wood.RSlab(foot + new Vector3(0, y, -.2f) - normal * .02f, tilt * Vector3.right, tilt * Vector3.up,
                    normal, .04f, SeatingOutline(1.7f, .145f, .045f));
            }
            foreach (int s in new[] { -1, 1 })
            {
                Vector3 P(float y, float z) => foot + new Vector3(s * .75f, y, z);
                // Reshape the existing slab supports into joined metal side frames, including the back attachment.
                var path = new[] { P(.025f, .16f), P(.025f, -.17f), P(.42f, -.17f), P(.42f, .16f), P(.025f, .16f) };
                for (int i = 0; i + 1 < path.Length; i++) Tube(metal, path[i], path[i + 1], .024f, 10, false);
                Tube(metal, P(.42f, -.17f), P(.87f, -.225f), .024f, 10);
            }
        }

        static Mesh ReplaceBenchPart(Mesh original, Mesh replacement, bool wood, List<string> report)
        {
            var v = original.vertices; var n = original.normals; var uv = original.uv; var triangles = original.triangles;
            var origin = new Vector3(-3.6f, L.DockY, -24.15f);
            bool Inside(Vector3 p)
            {
                p -= origin;
                return Mathf.Abs(p.x) < .90f && p.z > -.32f && p.z < .25f && p.y > (wood ? .38f : -.01f) && p.y < .96f;
            }
            var positions = new List<Vector3>(); var normals = new List<Vector3>(); var textures = new List<Vector2>(); var indices = new List<int>();
            var map = new Dictionary<int, int>(); int removed = 0;
            for (int i = 0; i < triangles.Length; i += 3)
            {
                if (Inside(v[triangles[i]]) && Inside(v[triangles[i + 1]]) && Inside(v[triangles[i + 2]])) { removed++; continue; }
                for (int k = 0; k < 3; k++)
                {
                    int at = triangles[i + k];
                    if (!map.TryGetValue(at, out int to)) { to = positions.Count; map.Add(at, to); positions.Add(v[at]); normals.Add(n[at]); textures.Add(uv[at]); }
                    indices.Add(to);
                }
            }
            if (removed != 88) throw new InvalidOperationException($"Expected 88 original bench triangles in {original.name}, found {removed}");
            int start = positions.Count;
            positions.AddRange(replacement.vertices); normals.AddRange(replacement.normals); textures.AddRange(replacement.uv);
            indices.AddRange(replacement.triangles.Select(i => i + start));
            var result = new Mesh { name = original.name + "_Refined", indexFormat = IndexFormat.UInt32 };
            result.SetVertices(positions); result.SetNormals(normals); result.SetUVs(0, textures); result.SetTriangles(indices, 0); result.RecalculateTangents(); result.RecalculateBounds();
            report.Add($"{original.name}: replaced exactly {removed} bench triangles; preserved all {triangles.Length / 3 - removed} other triangles");
            return result;
        }

        [MenuItem("ProjectHollywood/Cristal Lake/Refine existing outdoor seating")]
        public static void RefineOutdoorSeating()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            ResetState(); flintDone.Clear(); Directory.CreateDirectory(SeatingReview);
            var report = new List<string>();
            MeshFilter Filter(string name) => GameObject.Find(name)?.GetComponent<MeshFilter>() ?? throw new InvalidOperationException("Missing existing seating renderer " + name);
            void Save(MeshFilter filter, Mesh mesh)
            {
                string originalPath = AssetDatabase.GetAssetPath(filter.sharedMesh).Replace("_Refined.asset", ".asset");
                string path = originalPath.Replace(".asset", "_Refined.asset");
                var saved = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if (saved) { EditorUtility.CopySerialized(mesh, saved); Object.DestroyImmediate(mesh); EditorUtility.SetDirty(saved); }
                else { saved = mesh; AssetDatabase.CreateAsset(saved, path); }
                filter.sharedMesh = saved;
                if (saved.uv.Length != saved.vertexCount || saved.tangents.Length != saved.vertexCount) throw new InvalidOperationException("Missing seating UVs/tangents");
                report.Add(filter.name + ": PASS saved replacement with UVs/tangents");
            }
            var paints = OutdoorChairPaints(); int color = 0;
            foreach (float degrees in new[] { 80f, 100f, 260f, 280f })
            {
                var material = paints[color++]; float a = degrees * Mathf.Deg2Rad;
                var foot = L.FirePit + new Vector3(Mathf.Cos(a) * 3.3f, 0, Mathf.Sin(a) * 3.3f); foot.y = Height(foot.x, foot.z);
                var mesh = new Geo(1.5f); AdirondackGeometry(mesh, foot, Quaternion.LookRotation((L.FirePit - foot).normalized));
                Save(Filter("Camp green - " + material.name.Replace("CL_", "")), mesh.ToMesh(material.name + "_Refined"));
                if (!material.GetTexture("_BumpMap") || !material.GetTexture("_MetallicGlossMap")) throw new InvalidOperationException("Chair PBR maps missing");
            }
            var benchWood = new Geo(2.24f); var benchMetal = new Geo(2.24f);
            DockBenchGeometry(benchWood, benchMetal, new Vector3(-3.6f, L.DockY, -24.15f));
            foreach (var part in new[] { ("WeatheredPlanks", benchWood, true), ("BlackIron", benchMetal, false) })
            {
                var filter = Filter("Dock - " + part.Item1);
                string path = AssetDatabase.GetAssetPath(filter.sharedMesh).Replace("_Refined.asset", ".asset");
                var original = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                var replacement = part.Item2.ToMesh("Bench part");
                var result = ReplaceBenchPart(original, replacement, part.Item3, report); Object.DestroyImmediate(replacement);
                Save(filter, result);
            }
            // Horizontal logs previously used a transposed painted texture. Swap their UV axes so the natural bark's
            // vertical grain follows the same intended direction, while retaining every geometry position and normal.
            logBark = NaturalBarkMaterial("LogBark", new Color(.9f, .88f, .84f));
            moss = NaturalBarkMaterial("MossyLog", new Color(.68f, .75f, .56f));
            foreach (var filter in Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None).Where(f =>
                f.GetComponent<Renderer>()?.sharedMaterial == logBark || f.GetComponent<Renderer>()?.sharedMaterial == moss))
            {
                string path = AssetDatabase.GetAssetPath(filter.sharedMesh).Replace("_Refined.asset", ".asset");
                var original = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                var mesh = Object.Instantiate(original); mesh.name = original.name + "_Refined";
                mesh.uv = mesh.uv.Select(u => new Vector2(u.y, u.x)).ToArray(); mesh.RecalculateTangents();
                if (!mesh.vertices.SequenceEqual(original.vertices) || !mesh.triangles.SequenceEqual(original.triangles))
                    throw new InvalidOperationException("Log UV refinement altered geometry");
                Save(filter, mesh); report.Add(filter.name + ": PASS natural bark UV orientation; geometry unchanged");
            }
            AssetDatabase.SaveAssets(); EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
            File.WriteAllLines(SeatingReview + "/geometry-validation.txt", report);
            Debug.Log("[Seating] Refined four existing camp chairs, the existing dock bench, and existing horizontal-log bark.");
        }

        public static void ReviewOutdoorSeating()
        {
            int failures = CristalLakeValidation.Run();
            File.Copy(Output + "/validation.txt", SeatingReview + "/scene-validation.txt", true);
            if (failures > 0) throw new InvalidOperationException("Scene validation failures: " + failures);
            ProjectHollywood.Editor.OcclusionCullingBake.BakeCristalLake();
            Environment.SetEnvironmentVariable("CL_SHOT_NPCS", "1");
            CristalLakeValidation.Capture();
        }
    }
}
#endif
