#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ProjectHollywood.Player;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProjectHollywood.Editor
{
    /// <summary>
    /// Diddy's recovered mesh wears boxers under slim white pants, and his body skin sits right under the pants and
    /// shirt, so both poked through as dark blotches whenever he moved. This writes a cleaned copy of the mesh with the
    /// boxers emptied and every skin triangle the clothes cover removed, and points the prefabs and the menu at it.
    /// Material slots stay as they are (the axe slot is hidden by name at runtime).
    /// </summary>
    public static class DiddyOutfit
    {
        public const string SourcePath = "Assets/_Project/Recovered/Models/OriginalHunter.phmesh";
        public const string CleanPath = "Assets/_Project/Characters/Diddy/Diddy_Clean.asset";
        static readonly string[] Skin = { "Std_Skin_Body", "Std_Skin_Arm", "Std_Skin_Leg" };
        static readonly string[] Cloth = { "Slim_fit_pants", "Fit_shirts" };
        const string Boxers = "Boxers";
        static readonly string[] Users = { "Assets/_Project/Prefabs/HunterVisual.prefab", "Assets/_Project/Prefabs/NetworkPlayer.prefab" };
        const string MenuScene = "Assets/_Project/Scenes/MainMenu.unity";

        public static void Apply()
        {
            var report = new StringBuilder();
            var source = AssetDatabase.LoadAllAssetsAtPath(SourcePath).OfType<Mesh>().First();
            var slots = AssetDatabase.LoadAllAssetsAtPath(SourcePath).OfType<GameObject>().SelectMany(g => g.GetComponentsInChildren<RecoveredModelInfo>(true)).First().materialSlots;
            var clean = Build(source, slots, report);
            Directory.CreateDirectory(Path.GetDirectoryName(CleanPath));
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(CleanPath);
            if (existing) { EditorUtility.CopySerialized(clean, existing); clean = existing; } else AssetDatabase.CreateAsset(clean, CleanPath);
            AssetDatabase.SaveAssets();

            foreach (var path in Users)
            {
                var root = PrefabUtility.LoadPrefabContents(path);
                int swapped = Swap(root, source, clean);
                if (swapped > 0) PrefabUtility.SaveAsPrefabAsset(root, path);
                PrefabUtility.UnloadPrefabContents(root);
                report.AppendLine($"{path}: {swapped} renderer(s) now use the clean mesh");
            }
            var scene = EditorSceneManager.OpenScene(MenuScene, OpenSceneMode.Single);
            int menu = scene.GetRootGameObjects().Sum(g => Swap(g, source, clean));
            if (menu > 0) EditorSceneManager.SaveScene(scene);
            report.AppendLine($"{MenuScene}: {menu} renderer(s) now use the clean mesh");
            Directory.CreateDirectory("Recordings/DiddyFix_2026-10-21");
            File.WriteAllText("Recordings/DiddyFix_2026-10-21/outfit.txt", report.ToString());
            Debug.Log(report.ToString());
        }

        static int Swap(GameObject root, Mesh source, Mesh clean)
        {
            int n = 0;
            foreach (var smr in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                if (smr.sharedMesh == source || smr.sharedMesh == clean) { smr.sharedMesh = clean; n++; }
            return n;
        }

        static Mesh Build(Mesh source, string[] slots, StringBuilder report)
        {
            var vertices = source.vertices; var normals = source.normals;
            float scale = source.bounds.size.y / 1.8f;               // metres in the mesh's own units
            float reach = .045f * scale;

            // The clothes' triangles in the mesh's own (bind pose) space, bucketed on a grid of `reach`-sized cells.
            var clothTris = new List<int>();
            for (int s = 0; s < source.subMeshCount; s++) if (Cloth.Contains(slots[s])) clothTris.AddRange(source.GetTriangles(s));
            var grid = new Dictionary<Vector3Int, List<int>>();
            Vector3Int Cell(Vector3 p) => Vector3Int.FloorToInt(p / reach);
            for (int t = 0; t < clothTris.Count; t += 3)
            {
                Vector3 a = vertices[clothTris[t]], b = vertices[clothTris[t + 1]], c = vertices[clothTris[t + 2]];
                Vector3Int lo = Cell(Vector3.Min(a, Vector3.Min(b, c))), hi = Cell(Vector3.Max(a, Vector3.Max(b, c)));
                for (int x = lo.x; x <= hi.x; x++) for (int y = lo.y; y <= hi.y; y++) for (int z = lo.z; z <= hi.z; z++)
                {
                    var key = new Vector3Int(x, y, z);
                    if (!grid.TryGetValue(key, out var list)) grid[key] = list = new List<int>();
                    list.Add(t);
                }
            }

            // A skin vertex is covered when the clothes cross the short segment through it along its normal (either side,
            // so it doesn't matter which way the recovered normals face).
            var covered = new bool[vertices.Length];
            var skinVerts = new HashSet<int>();
            for (int s = 0; s < source.subMeshCount; s++) if (Skin.Contains(slots[s])) foreach (int i in source.GetTriangles(s)) skinVerts.Add(i);
            foreach (int i in skinVerts)
            {
                Vector3 n = normals[i].sqrMagnitude > 1e-6f ? normals[i].normalized : Vector3.up;
                Vector3 from = vertices[i] - n * reach, to = vertices[i] + n * reach;
                Vector3Int lo = Cell(Vector3.Min(from, to)), hi = Cell(Vector3.Max(from, to));
                for (int x = lo.x; x <= hi.x && !covered[i]; x++) for (int y = lo.y; y <= hi.y && !covered[i]; y++) for (int z = lo.z; z <= hi.z && !covered[i]; z++)
                    if (grid.TryGetValue(new Vector3Int(x, y, z), out var list))
                        foreach (int t in list)
                            if (SegmentHits(from, to, vertices[clothTris[t]], vertices[clothTris[t + 1]], vertices[clothTris[t + 2]])) { covered[i] = true; break; }
            }

            var clean = Object.Instantiate(source); clean.name = "Diddy_Clean";
            for (int s = 0; s < source.subMeshCount; s++)
            {
                var tris = source.GetTriangles(s);
                if (slots[s] == Boxers) { clean.SetTriangles(new int[0], s, false); report.AppendLine($"{slots[s]}: {tris.Length / 3} triangles removed (all)"); continue; }
                if (!Skin.Contains(slots[s])) continue;
                var keep = new List<int>(tris.Length);
                for (int t = 0; t < tris.Length; t += 3)
                    if (!(covered[tris[t]] && covered[tris[t + 1]] && covered[tris[t + 2]])) { keep.Add(tris[t]); keep.Add(tris[t + 1]); keep.Add(tris[t + 2]); }
                clean.SetTriangles(keep, s, false);
                report.AppendLine($"{slots[s]}: kept {keep.Count / 3} of {tris.Length / 3} triangles ({(tris.Length - keep.Count) / 3} hidden under clothes removed)");
            }
            clean.bounds = source.bounds;
            report.AppendLine($"mesh scale {scale:F3} units/m, vertices {vertices.Length}, skin vertices covered {covered.Count(c => c)} of {skinVerts.Count}");
            return clean;
        }

        // Double-sided segment/triangle test (Möller–Trumbore).
        static bool SegmentHits(Vector3 from, Vector3 to, Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 dir = to - from, e1 = b - a, e2 = c - a, p = Vector3.Cross(dir, e2);
            float det = Vector3.Dot(e1, p);
            if (Mathf.Abs(det) < 1e-10f) return false;
            float inv = 1f / det; Vector3 s = from - a;
            float u = Vector3.Dot(s, p) * inv; if (u < 0f || u > 1f) return false;
            Vector3 q = Vector3.Cross(s, e1);
            float v = Vector3.Dot(dir, q) * inv; if (v < 0f || u + v > 1f) return false;
            float t = Vector3.Dot(e2, q) * inv;
            return t >= 0f && t <= 1f;
        }
    }
}
#endif
