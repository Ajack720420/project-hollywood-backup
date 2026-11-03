#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ProjectHollywood.Editor.WhiteParty;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProjectHollywood.Editor
{
    // 2026-11-02 playtest: "a sidewalk in the middle of the street", with slabs poking out under it. The three long
    // footpaths (Side pedestrian connection x -44 and 44, Central pedestrian cut through x 0) are one 88 m box collider
    // each, and the ground-finish pass (root 28) laid concrete slabs along their whole length, so both ran straight over
    // the residential street between the curbs, 7 cm proud of the asphalt, covering all but the edges of the original
    // crosswalk stripes (root 23's merged "01 Street and perimeter" concrete). This cuts each path at the curbs: the
    // collider is split, the slabs over the road go (a short slab fills from the curb to the next joint), and the stripes
    // are painted like the road's other markings.
    // Batch: -executeMethod ProjectHollywood.Editor.PathCrossingFix.Run (DryRun reports only). Backup in Out.
    public static class PathCrossingFix
    {
        const string Out = "Recordings/Sidewalk_2026-11-02";
        const string Marker = "29 Path crossings — cut at the curbs";
        const string MeshFolder = "Assets/_Project/DetroitGroundFinish/Meshes";
        static readonly string[] PathNames = { "Central pedestrian cut through", "Side pedestrian connection" };

        public static void DryRun() => Apply(false);
        public static void Run() => Apply(true);

        struct Crossing { public Transform path; public BoxCollider box; public float xMin, xMax, zMin, zMax, top; }

        static void Apply(bool write)
        {
            var scene = EditorSceneManager.OpenScene(LayoutFixSurvey.Scene);
            Directory.CreateDirectory(Out);
            var log = new StringBuilder($"PathCrossingFix {(write ? "RUN" : "DRY RUN")}\n");
            if (scene.GetRootGameObjects().Any(g => g.name == Marker)) { log.AppendLine("already applied; nothing to do"); Finish(log); return; }
            if (write && !File.Exists(Path.Combine(Out, "DetroitNeighborhood.before.unity")))
                File.Copy(LayoutFixSurvey.Scene, Path.Combine(Out, "DetroitNeighborhood.before.unity"));
            Physics.SyncTransforms();

            var crossings = new List<Crossing>();
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude).Where(t => PathNames.Contains(t.name)))
            {
                var box = t.GetComponent<BoxCollider>();
                if (box == null) continue;
                var b = box.bounds;
                // The road between the curbs: the street's colliders under the path line, widened to the curbs' outer faces.
                float zMin = float.MaxValue, zMax = float.MinValue;
                foreach (var c in Object.FindObjectsByType<Collider>(FindObjectsInactive.Exclude))
                {
                    bool road = c.name == "Residential street" || c.name.StartsWith("Pavement support Curb_");
                    if (!road || c.transform == t) continue;
                    var cb = c.bounds;
                    if (cb.max.x < b.min.x - 1f || cb.min.x > b.max.x + 1f || Mathf.Abs(cb.center.z) > 12f) continue;
                    zMin = Mathf.Min(zMin, cb.min.z); zMax = Mathf.Max(zMax, cb.max.z);
                }
                if (zMin > zMax) { log.AppendLine($"{t.name} at x {b.center.x:F1}: no street found under it, skipped"); continue; }
                crossings.Add(new Crossing { path = t, box = box, xMin = b.min.x, xMax = b.max.x, zMin = zMin, zMax = zMax, top = b.max.y });
                log.AppendLine($"{t.name} at x {b.center.x:F1}: path z {b.min.z:F2}..{b.max.z:F2}, street+curbs z {zMin:F2}..{zMax:F2}, top {b.max.y:F3}");
            }

            // 1. Colliders: two boxes, one each side of the street.
            foreach (var c in crossings)
            {
                var box = c.box; var t = c.path;
                Vector3 Local(Vector3 w) => t.InverseTransformPoint(w);
                float y = box.bounds.center.y; float x = box.bounds.center.x;
                var south = (Local(new Vector3(x, y, box.bounds.min.z)), Local(new Vector3(x, y, c.zMin)));
                var north = (Local(new Vector3(x, y, c.zMax)), Local(new Vector3(x, y, box.bounds.max.z)));
                log.AppendLine($"  collider split: z {box.bounds.min.z:F2}..{c.zMin:F2} and {c.zMax:F2}..{box.bounds.max.z:F2}");
                if (!write) continue;
                Undo.RecordObject(box, "split path");
                box.center = new Vector3(box.center.x, box.center.y, (south.Item1.z + south.Item2.z) * .5f);
                box.size = new Vector3(box.size.x, box.size.y, Mathf.Abs(south.Item2.z - south.Item1.z));
                var second = t.gameObject.AddComponent<BoxCollider>();
                second.sharedMaterial = box.sharedMaterial;
                second.center = new Vector3(box.center.x, box.center.y, (north.Item1.z + north.Item2.z) * .5f);
                second.size = new Vector3(box.size.x, box.size.y, Mathf.Abs(north.Item2.z - north.Item1.z));
            }

            // 2. Slabs (root 28 surface cells): the path's slab rows that reach into the street go; a short slab refills the
            // part of a cut row that lies beyond the curb.
            var marker = write ? new GameObject(Marker) : null;
            var fillers = new List<(Vector3 centre, Vector3 size, Material material)>();
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude)
                         .Where(r => r.name.StartsWith("Surface_") && r.sharedMaterial != null && r.sharedMaterial.name.StartsWith("Broom concrete")))
            {
                var filter = r.GetComponent<MeshFilter>();
                if (filter == null || filter.sharedMesh == null) continue;
                var mesh = filter.sharedMesh; var m = r.localToWorldMatrix;
                var v = mesh.vertices.Select(p => m.MultiplyPoint3x4(p)).ToArray();
                var tris = mesh.triangles; var keep = new List<int>(tris.Length); int removed = 0;
                for (int i = 0; i < tris.Length; i += 3)
                {
                    Vector3 a = v[tris[i]], b = v[tris[i + 1]], d = v[tris[i + 2]];
                    bool cut = false;
                    foreach (var c in crossings)
                    {
                        bool inStrip = InX(a, c) && InX(b, c) && InX(d, c);
                        float lo = Mathf.Min(a.z, Mathf.Min(b.z, d.z)), hi = Mathf.Max(a.z, Mathf.Max(b.z, d.z));
                        // Slab triangles only (curbs stand taller than the path); any that reach into the street.
                        bool low = Mathf.Max(a.y, Mathf.Max(b.y, d.y)) <= c.top + .012f;
                        if (inStrip && low && hi > c.zMin + .02f && lo < c.zMax - .02f) { cut = true; break; }
                    }
                    if (cut) { removed += 3; continue; }
                    keep.Add(tris[i]); keep.Add(tris[i + 1]); keep.Add(tris[i + 2]);
                }
                if (removed == 0) continue;
                // The cut rows' extent in this cell: what was removed, beyond the curbs, needs a filler slab.
                foreach (var c in crossings)
                {
                    float far = float.MinValue, near = float.MaxValue;
                    for (int i = 0; i < tris.Length; i += 3)
                    {
                        Vector3 a = v[tris[i]], b = v[tris[i + 1]], d = v[tris[i + 2]];
                        if (!(InX(a, c) && InX(b, c) && InX(d, c))) continue;
                        float lo = Mathf.Min(a.z, Mathf.Min(b.z, d.z)), hi = Mathf.Max(a.z, Mathf.Max(b.z, d.z));
                        if (Mathf.Max(a.y, Mathf.Max(b.y, d.y)) > c.top + .012f || !(hi > c.zMin + .02f && lo < c.zMax - .02f)) continue;
                        far = Mathf.Max(far, hi); near = Mathf.Min(near, lo);
                    }
                    float width = c.xMax - c.xMin;
                    if (far > c.zMax + .05f) fillers.Add((new Vector3((c.xMin + c.xMax) * .5f, c.top - .06f, (c.zMax + far) * .5f), new Vector3(width - .004f, .12f, far - c.zMax - .004f), r.sharedMaterial));
                    if (near < c.zMin - .05f) fillers.Add((new Vector3((c.xMin + c.xMax) * .5f, c.top - .06f, (c.zMin + near) * .5f), new Vector3(width - .004f, .12f, c.zMin - near - .004f), r.sharedMaterial));
                }
                log.AppendLine($"  {r.name}: {removed / 3} slab triangles over the street removed");
                if (!write) continue;
                var copy = Object.Instantiate(mesh); copy.name = mesh.name;
                copy.triangles = keep.ToArray(); copy.RecalculateBounds();
                string assetPath = AssetDatabase.GetAssetPath(mesh);
                if (string.IsNullOrEmpty(assetPath) || !assetPath.EndsWith(".asset")) assetPath = $"{MeshFolder}/{Safe(r.name)}_crossing_cut.asset";
                else assetPath = assetPath.Replace(".asset", "_crossing_cut.asset");
                AssetDatabase.DeleteAsset(assetPath);
                AssetDatabase.CreateAsset(copy, assetPath);
                Undo.RecordObject(filter, "cut slabs"); filter.sharedMesh = copy;
            }
            // A cut row is spread over several cells and materials: one filler per spot.
            fillers = fillers.GroupBy(f => (Mathf.RoundToInt(f.centre.x * 10f), Mathf.RoundToInt(f.centre.z * 10f))).Select(g => g.First()).ToList();
            foreach (var (centre, size, material) in fillers)
            {
                log.AppendLine($"  filler slab at {centre:F2} size {size:F2} ({material.name})");
                if (!write) continue;
                var prop = new PropMesh(); prop.SoftBox(Vector3.zero, size, .008f);
                var mesh = prop.ToMesh("Path crossing filler slab");
                string path = $"{MeshFolder}/Path_crossing_filler_{centre.x:F0}_{centre.z:F0}.asset".Replace("-", "m");
                AssetDatabase.DeleteAsset(path); AssetDatabase.CreateAsset(mesh, path);
                var go = new GameObject($"Filler slab {centre.x:F0},{centre.z:F1}", typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(marker.transform, false); go.transform.position = centre; go.isStatic = true;
                go.GetComponent<MeshFilter>().sharedMesh = mesh; go.GetComponent<MeshRenderer>().sharedMaterial = material;
            }

            // 3. Crosswalk stripes: the street's concrete merged pieces lying across each path, painted like the road markings.
            var paint = Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude).FirstOrDefault(r => r.name == "Broken center line")?.sharedMaterial;
            log.AppendLine($"road paint material: {(paint ? paint.name : "none found")}");
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude)
                         .Where(r => r.name.Contains("01 Street and perimeter") && r.sharedMaterial != null && r.sharedMaterial.name == "M_Detroit_Concrete"))
            {
                var b = r.bounds;
                foreach (var c in crossings)
                {
                    bool stripes = b.size.y < .1f && b.min.x >= c.xMin - .5f && b.max.x <= c.xMax + .5f && b.min.z >= c.zMin - .05f && b.max.z <= c.zMax + .05f;
                    if (!stripes) continue;
                    var tris = r.GetComponent<MeshFilter>().sharedMesh.triangles.Length / 3;
                    log.AppendLine($"  crosswalk stripes {r.name}: bounds {b.center:F2} {b.size:F2}, {tris} triangles -> paint");
                    if (write && paint) { Undo.RecordObject(r, "paint stripes"); r.sharedMaterial = paint; }
                }
            }
            if (write)
            {
                EditorSceneManager.MarkSceneDirty(scene);
                AssetDatabase.SaveAssets();
                EditorSceneManager.SaveScene(scene);
                log.AppendLine("saved");
            }
            Finish(log);
        }

        static bool InX(Vector3 p, Crossing c) => p.x >= c.xMin - .02f && p.x <= c.xMax + .02f;
        static string Safe(string s) => new string(s.Select(ch => char.IsLetterOrDigit(ch) ? ch : '_').ToArray());
        static void Finish(StringBuilder log)
        {
            File.WriteAllText(Path.Combine(Out, "path_crossing_fix.txt"), log.ToString());
            Debug.Log("[PathCrossingFix]\n" + log);
        }
    }
}
#endif
