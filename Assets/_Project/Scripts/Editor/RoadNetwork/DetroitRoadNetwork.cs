#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using ProjectHollywood.Editor.NeighborhoodArt;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor.RoadNetwork
{
    // 2026-12-12, player feedback on Detroit: "some parts aren't connected, it spawns out of nowhere; make the road network
    // make sense and lead to the exit". Before: Eight Mile Court stopped dead 26 m short of the west gate and T-boned a car
    // park 50 m short of the east one, nothing carried on outside either gate, both alleys and both ends of the commercial
    // spur ended in grass, and the footpaths ran across the alleys.
    //
    // This pass (root 30) lays one connected network, planned in DetroitRoadLayout:
    //   - the street runs gate to gate, through the car park and the loading court, and on over the hills outside;
    //   - a west road on the line of the old dirt trail closes the loop between both alleys and the street;
    //   - the spur turns into the service lanes and alleys at both ends; a footpath carries on to the mansion's east garden;
    //   - one asphalt, the old street's curb, rounded corners, crosswalks, stop bars, and three more street lamps on the
    //     dark stretches to the gates.
    // To make room it grades the ground (copies of its meshes), moves trees, boulders, signs, one lamp and four parked cars
    // off the roads, cuts grass and slabs out of them, and re-marks the car park. Old surfaces keep their colliders with
    // their renderers off. Nothing networked may move.
    //
    // Batch: -executeMethod ProjectHollywood.Editor.RoadNetwork.DetroitRoadNetwork.Run   (Preview: builds and takes the
    // survey pictures into Recordings/RoadNetwork_2026-12-12/<ROAD_LABEL>, saves nothing). A second Run starts again from the
    // backup, and refuses if the scene was saved by anything else since (ROAD_FORCE=1 overrides).
    // Afterwards: MoonShadowedCasters.FindDetroit, ExpansionBuilder.BakePlayerNavigation, OcclusionCullingBake.BakeDetroit,
    // LoadDrawMerge.Generate.
    public static partial class DetroitRoadNetwork
    {
        public const string RootName = "30 Road network 2026-12-12 — one connected street grid, gate to gate";
        const string MeshFolder = "Assets/_Project/Generated/RoadNetwork";
        const string Backup = DetroitRoadSurvey.Out + "/DetroitNeighborhood.before.unity", HashFile = DetroitRoadSurvey.Out + "/saved.sha256";
        static readonly List<string> Log = new List<string>(), Failures = new List<string>();
        static readonly Dictionary<string, List<Mesh>> NewMeshes = new Dictionary<string, List<Mesh>>();
        static Scene scene; static Transform root;

        public static void Preview()
        {
            Execute(false);
            DetroitRoadSurvey.Survey(Environment.GetEnvironmentVariable("ROAD_LABEL") ?? "preview");
        }

        public static void Run() => Execute(true);

        /// <summary>Builds and saves, then takes the survey pictures of the saved map (ROAD_LABEL names their folder).</summary>
        public static void RunAndShow()
        {
            Execute(true);
            DetroitRoadSurvey.Survey(Environment.GetEnvironmentVariable("ROAD_LABEL") ?? "after");
        }

        static void Execute(bool save)
        {
            Log.Clear(); Failures.Clear(); NewMeshes.Clear(); Directory.CreateDirectory(DetroitRoadSurvey.Out);
            string path = DetroitRoadSurvey.ScenePath; bool built = File.ReadAllText(path).Contains("m_Name: \"30 Road network");
            string source = path;
            if (built)
            {
                bool ours = File.Exists(HashFile) && File.ReadAllText(HashFile).Trim() == FileHash(path);
                if (!ours && Environment.GetEnvironmentVariable("ROAD_FORCE") != "1")
                    throw new InvalidOperationException("The scene already has the road network and was saved by something else since. Nothing done (ROAD_FORCE=1 to start again from the backup).");
                // Back to the scene as it was before this pass; its own copy of today's version is kept beside the backup.
                File.Copy(path, DetroitRoadSurvey.Out + "/DetroitNeighborhood.previous-run.unity", true);
                File.Copy(Backup, path, true); AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            }
            else if (save || !File.Exists(Backup)) File.Copy(path, Backup, true);
            string diskHash = FileHash(source);
            scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single); Physics.SyncTransforms();
            var networks = All().SelectMany(t => t.GetComponents<NetworkObject>()).ToDictionary(n => n, n => n.transform.position);
            root = new GameObject(RootName).transform;

            Grade();
            ClearWoods();
            MoveFurniture();
            Physics.SyncTransforms();
            HideOldRoads();
            CutGrassAndSlabs();
            BuildRoads();
            Physics.SyncTransforms();
            Audit();

            foreach (var pair in networks)
                if (pair.Key == null) Failures.Add("A network object was destroyed");
                else if ((pair.Key.transform.position - pair.Value).sqrMagnitude > 1e-8f) Failures.Add($"Network object {pair.Key.name} moved");
            if (All().Sum(t => t.GetComponents<NetworkObject>().Length) != networks.Count) Failures.Add("Network object count changed");
            Log.Add($"{networks.Count} network objects in place");

            string report = DetroitRoadSurvey.Out + (save ? "/road_network.txt" : "/road_network_preview.txt");
            File.WriteAllLines(report, Log.Concat(Failures.Select(f => "FAIL: " + f)));
            Debug.Log("[DetroitRoadNetwork]\n" + string.Join("\n", Log.Concat(Failures.Select(f => "FAIL: " + f))));
            if (!save) return;
            if (Failures.Count > 0) throw new InvalidOperationException("Road network failed; scene not saved:\n" + string.Join("\n", Failures));
            if (FileHash(path) != diskHash) throw new InvalidOperationException("The scene changed on disk meanwhile; nothing saved.");
            SaveMeshes();
            EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
            File.WriteAllText(HashFile, FileHash(path));
            Log.Add("PASS: saved"); File.WriteAllLines(report, Log);
        }

        // ---------------------------------------------------------------- the roads themselves
        static void BuildRoads()
        {
            var overlay = All().First(t => t.name == "Surface_1" && t.parent && t.parent.name.StartsWith("Textured streets")).GetComponent<MeshRenderer>();
            var asphalt = overlay.sharedMaterial;
            var concrete = MaterialNamed("Broom concrete 1"); var cream = MaterialNamed("Expansion_RoadPaint"); var faded = MaterialNamed("Warm faded paint");

            var roads = Group("Asphalt");
            var pieces = DetroitRoadMeshes.Asphalt(StreetUv(overlay), out var edges);
            foreach (var p in pieces.OrderBy(p => p.Key)) Piece(roads, p.Key, p.Value, asphalt, "Asphalt", true);
            Log.Add($"Asphalt: {pieces.Count} pieces, {pieces.Sum(p => p.Value.Triangles)} triangles, {edges.Count} edge loops");

            var curbs = Group("Curbs and gutters");
            var cells = DetroitRoadMeshes.Curbs(edges, out float metres);
            foreach (var c in cells.OrderBy(c => c.Key)) Piece(curbs, $"Curb {c.Key.Item1},{c.Key.Item2}", c.Value, concrete, "Curbs", true);
            Log.Add($"Curbs and gutters: {metres:F0} m in {cells.Count} pieces, {cells.Sum(c => c.Value.Triangles)} triangles");

            // The slabs the roads now cross, with the roads cut out (their old colliders stay).
            var slabs = Group("Car park, walks and court — cut for the roads");
            void Cut(string name, Rect r, float top, float uv)
            {
                var old = All().Where(t => t.name == name).Select(t => t.GetComponent<MeshRenderer>()).First(r0 => r0);
                old.enabled = false; Piece(slabs, name, DetroitRoadMeshes.CutSlab(r, top, uv), old.sharedMaterial, "Slabs", false);
            }
            Cut("Car park", Rect.MinMaxRect(61, -12, 89, 10), -.003f, 4);
            Cut("Shop sidewalk", Rect.MinMaxRect(58, -48, 61, 32), .012f, 2);
            Cut("Shared loading and service court", Rect.MinMaxRect(89, -56, 108, 39), .002f, 3);
            Cut("Garden link to the mansion grounds", Rect.MinMaxRect(58, 32, 66, 44), .006f, 2);
            Disable("Store front walk");                                     // the same slab again, at the same height

            // Walks that stopped short: the street's sidewalks on to the spur, and the mansion's east garden walk from the alley.
            var walks = Group("Walks"); var soup = new DetroitRoadMeshes.Soup();
            foreach (float side in new[] { -1f, 1f })
                DetroitRoadMeshes.Walk(soup, Rect.MinMaxRect(45.5f, side > 0 ? 7.5f : -9f, 49.86f, side > 0 ? 9f : -7.5f), 1.45f, 1.5f, (x, z) => Mathf.Lerp(.052f, .012f, Mathf.InverseLerp(46.5f, 49.8f, x)), side > 0 ? 3 : 5);
            Piece(walks, "Sidewalk to the shops", soup, concrete, "Walks", true);
            soup = new DetroitRoadMeshes.Soup();
            DetroitRoadMeshes.Walk(soup, GardenWalk, 2f, 2f, (x, z) => .014f, 11);
            Piece(walks, "Walk to the mansion's east garden", soup, concrete, "Walks", false);      // its collider has been there all along

            Markings(cream, faded);
        }

        static void Markings(Material cream, Material faded)
        {
            var cells = new Dictionary<(int, Material), DetroitRoadMeshes.Soup>();
            void Paint(Material m, float x0, float x1, float z0, float z1)
            {
                var key = (Mathf.FloorToInt((x0 + x1) * .5f / 24f), m);
                if (!cells.TryGetValue(key, out var s)) cells[key] = s = new DetroitRoadMeshes.Soup();
                DetroitRoadMeshes.Paint(s, x0, x1, z0, z1);
            }
            // The street's centre dashes keep their 7 m beat (…-40, 37…) out to both gates and over the hills.
            for (float x = -124; x < 166; x += 7)
            {
                if (x > -44 && x < 41) continue;                             // the old street has its own
                if (x > -66.5f && x < -49.5f || x > 46f && x < 64f) continue;   // junctions and the crosswalk by the shops
                Paint(faded, x - 1.5f, x + 1.5f, -.06f, .06f);
            }
            // Stop bars on the side roads, in the lane that comes up to the street.
            const float bar = .16f;
            foreach (float side in new[] { -1f, 1f })
            {
                float z = side * 10.1f;
                Paint(cream, side < 0 ? DetroitRoadLayout.WestX + .12f : DetroitRoadLayout.WestX - 2.95f, side < 0 ? DetroitRoadLayout.WestX + 2.95f : DetroitRoadLayout.WestX - .12f, z - bar, z + bar);
                Paint(cream, side < 0 ? DetroitRoadLayout.SpurX + .12f : DetroitRoadLayout.SpurX - 3.65f, side < 0 ? DetroitRoadLayout.SpurX + 3.65f : DetroitRoadLayout.SpurX - .12f, z - bar, z + bar);
                // Crosswalks on the spur, carrying the street's sidewalks to the shops.
                for (float x = 50.65f; x < 57.3f; x += .95f) Paint(cream, x, x + .5f, side * 8.25f - .95f, side * 8.25f + .95f);
            }
            // …and over the street, joining the two halves of the shop sidewalk.
            for (float z = -5.0f; z < 4.7f; z += .95f) Paint(cream, 58.9f, 61.1f, z, z + .5f);
            // Car park: nose-in bays against the supercenter, kerbside bays by the restaurant.
            for (int i = 0; i < 8; i++) Paint(cream, 64 + i * 3.2f - .06f, 64 + i * 3.2f + .06f, -10.9f, -5.95f);
            for (int i = 0; i < 4; i++) Paint(cream, 64 + i * 6.4f - .06f, 64 + i * 6.4f + .06f, 5.85f, 8.25f);
            for (int i = 0; i < 3; i++) Paint(cream, 64 + i * 6.4f + .06f, 64 + (i + 1) * 6.4f - .06f, 8.13f, 8.25f);
            var group = Group("Road markings");
            foreach (var c in cells.OrderBy(c => c.Key.Item1)) Piece(group, $"Markings {c.Key.Item1} {c.Key.Item2.name}", c.Value, c.Key.Item2, "Markings", false);
            Log.Add($"Markings: {cells.Count} pieces");
        }

        // The old overlay's texture mapping (metres to UV), so the new asphalt keeps its scale.
        static Func<Vector2, Vector2> StreetUv(MeshRenderer overlay)
        {
            var mesh = overlay.GetComponent<MeshFilter>().sharedMesh; var v = mesh.vertices; var uv = mesh.uv; var t = mesh.triangles; var m = overlay.localToWorldMatrix;
            Vector3 a = m.MultiplyPoint3x4(v[t[0]]), b = m.MultiplyPoint3x4(v[t[1]]), c = m.MultiplyPoint3x4(v[t[2]]);
            Vector2 ua = uv[t[0]], ub = uv[t[1]], uc = uv[t[2]];
            float det = (b.x - a.x) * (c.z - a.z) - (c.x - a.x) * (b.z - a.z);
            var dx = ((ub - ua) * (c.z - a.z) - (uc - ua) * (b.z - a.z)) / det; var dz = ((uc - ua) * (b.x - a.x) - (ub - ua) * (c.x - a.x)) / det;
            Log.Add($"Street texture: {dx:F3} per metre east, {dz:F3} per metre north");
            return p => ua + dx * (p.x - a.x) + dz * (p.y - a.z);
        }

        // ---------------------------------------------------------------- old surfaces
        static void HideOldRoads()
        {
            foreach (string name in new[] { "Surface_1", "Residential street", "Rear service alley", "Street extension to the commercial spur", "Commercial spur road", "North alley link", "South alley link",
                "South service lane", "North service lane", "Private drive asphalt", "Street trail approach -1", "Street trail approach 1" }) Disable(name);
            // The shop sidewalk stands 17 mm above the street that now crosses it: open its collider there.
            var walk = All().First(t => t.name == "Shop sidewalk").GetComponent<BoxCollider>(); SplitZ(walk, -5.4f, 5.4f);
            // The three long footpaths stop at the alleys instead of running across them.
            foreach (var t in All().Where(t => t.name == "Side pedestrian connection" || t.name == "Central pedestrian cut through").ToList())
                foreach (var box in t.GetComponents<BoxCollider>())
                {
                    var b = box.bounds; float far = DetroitRoadLayout.AlleyZ - DetroitRoadLayout.AlleyHalf;
                    if (b.max.z > far + .1f) FitZ(box, b.min.z, far); else if (b.min.z < -far - .1f) FitZ(box, -far, b.max.z);
                }
            // The gate's concrete footing ran across the gateway.
            foreach (var plinth in All().Where(t => t.name == "Concrete plinth" && t.GetComponent<MeshRenderer>() && t.GetComponent<MeshRenderer>().enabled).ToList())
            {
                var b = plinth.GetComponent<MeshRenderer>().bounds;
                bool gate = b.size.z > 12 && b.min.z < -6 && b.max.z > 6 && (Mathf.Abs(b.center.x - DetroitRoadLayout.WestGate) < 1 || Mathf.Abs(b.center.x - DetroitRoadLayout.EastGate) < 1);
                if (!gate) continue;
                var copy = Object.Instantiate(plinth.gameObject, plinth.parent); copy.name = plinth.name;
                StretchZ(plinth, b.min.z, -4.35f); StretchZ(copy.transform, 4.35f, b.max.z);
                Log.Add($"Fence footing at x {b.center.x:F0} opened for the road");
            }
        }

        static void Disable(string name)
        {
            int n = 0;
            foreach (var t in All().Where(t => t.name == name && t.root != root).ToList())
                if (t.TryGetComponent<MeshRenderer>(out var r) && r.enabled && (name != "Surface_1" || t.parent.name.StartsWith("Textured streets"))) { r.enabled = false; n++; }
            Log.Add($"Replaced {n} × {name}");
        }

        static void FitZ(BoxCollider box, float z0, float z1)
        {
            var t = box.transform; var b = box.bounds;
            Vector3 a = t.InverseTransformPoint(new Vector3(b.center.x, b.center.y, z0)), c = t.InverseTransformPoint(new Vector3(b.center.x, b.center.y, z1));
            var size = box.size; size.z = Mathf.Abs(c.z - a.z); box.size = size; box.center = new Vector3(box.center.x, box.center.y, (a.z + c.z) * .5f);
        }

        static void SplitZ(BoxCollider box, float z0, float z1)
        {
            var b = box.bounds; var second = box.gameObject.AddComponent<BoxCollider>(); second.sharedMaterial = box.sharedMaterial; second.center = box.center; second.size = box.size;
            FitZ(box, b.min.z, z0); FitZ(second, z1, b.max.z);
        }

        static void StretchZ(Transform t, float z0, float z1)
        {
            var b = t.GetComponent<MeshRenderer>().bounds; var axes = new[] { t.right, t.up, t.forward };
            int axis = Enumerable.Range(0, 3).OrderByDescending(i => Mathf.Abs(Vector3.Dot(axes[i], Vector3.forward))).First();
            var s = t.localScale; s[axis] *= (z1 - z0) / b.size.z; t.localScale = s; Physics.SyncTransforms();
            t.position += Vector3.forward * ((z0 + z1) * .5f - t.GetComponent<MeshRenderer>().bounds.center.z);
        }

        // ---------------------------------------------------------------- checks
        // Walks every road with a player-sized capsule: nothing in the way, no steps, all the way from gate to gate.
        static void Audit()
        {
            var routes = new (string name, Vector2 a, Vector2 b)[]
            {
                ("street", new Vector2(-70.5f, 0), new Vector2(108.5f, 0)), ("street north lane", new Vector2(-70.5f, 2.2f), new Vector2(108.5f, 2.2f)), ("street south lane", new Vector2(-70.5f, -2.2f), new Vector2(108.5f, -2.2f)),
                ("west road", new Vector2(-58, -43), new Vector2(-58, 43)), ("west road east side", new Vector2(-55.6f, -43), new Vector2(-55.6f, 43)), ("west road west side", new Vector2(-60.4f, -40), new Vector2(-60.4f, 40)),
                ("north alley", new Vector2(-58, 41.5f), new Vector2(54, 41.5f)), ("south alley", new Vector2(-58, -41.5f), new Vector2(54, -41.5f)),
                ("spur", new Vector2(54, -55), new Vector2(54, 43)), ("north lane", new Vector2(54, 36.2f), new Vector2(95, 36.2f)), ("south lane", new Vector2(54, -52), new Vector2(95, -52)),
                ("garden walk", new Vector2(48, 42), new Vector2(48, 78)), ("private drive", new Vector2(0, 42), new Vector2(0, 78)),
            };
            foreach (var (name, a, b) in routes)
            {
                var hits = new SortedSet<string>(); float last = float.NaN, worst = 0; string where = ""; int n = Mathf.CeilToInt(Vector2.Distance(a, b) / .25f);
                for (int i = 0; i <= n; i++)
                {
                    var p = Vector2.Lerp(a, b, i / (float)n); float y = DetroitRoadLayout.Height(p.x, p.y);
                    foreach (var c in Physics.OverlapCapsule(new Vector3(p.x, y + .75f, p.y), new Vector3(p.x, y + 1.5f, p.y), .35f, ~0, QueryTriggerInteraction.Ignore)) hits.Add($"{c.name} at {p.x:F0},{p.y:F0}");
                    if (!Physics.Raycast(new Vector3(p.x, y + .7f, p.y), Vector3.down, out var hit, 2f, ~0, QueryTriggerInteraction.Ignore)) { Failures.Add($"{name}: no ground at {p}"); break; }
                    if (!float.IsNaN(last) && Mathf.Abs(hit.point.y - last) > worst) { worst = Mathf.Abs(hit.point.y - last); where = $"{p.x:F1},{p.y:F1} ({hit.collider.name})"; }
                    last = hit.point.y;
                }
                Log.Add($"Walk {name}: worst step {worst * 100:F1} cm at {where}; {(hits.Count == 0 ? "clear" : "in the way: " + string.Join(", ", hits.Take(6)))}");
                if (worst > .16f) Failures.Add($"{name}: {worst * 100:F0} cm step at {where}");
            }
        }

        // ---------------------------------------------------------------- helpers
        static IEnumerable<Transform> All() => scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true));
        static string PathOf(Transform t) { string p = t.name; while (t.parent) { t = t.parent; p = t.name + "/" + p; } return p; }
        static string FileHash(string path) { using (var sha = SHA256.Create()) using (var f = File.OpenRead(path)) return BitConverter.ToString(sha.ComputeHash(f)).Replace("-", ""); }
        static Transform Group(string name) { var t = new GameObject(name).transform; t.SetParent(root, false); return t; }

        static Material MaterialNamed(string name) =>
            Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include).SelectMany(r => r.sharedMaterials).FirstOrDefault(m => m && m.name == name) ?? throw new InvalidOperationException("No material " + name + " in the scene");

        static GameObject Piece(Transform group, string name, DetroitRoadMeshes.Soup soup, Material material, string file, bool collide)
        {
            var mesh = soup.ToMesh(name); Keep(mesh, file);
            var go = new GameObject(name); go.transform.SetParent(group, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = material; r.shadowCastingMode = ShadowCastingMode.Off;
            if (collide) go.AddComponent<MeshCollider>().sharedMesh = mesh;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.OccludeeStatic | StaticEditorFlags.ReflectionProbeStatic | StaticEditorFlags.BatchingStatic);
            return go;
        }

        // Meshes become assets only when the scene is saved: one file per kind.
        static Mesh Keep(Mesh mesh, string file)
        {
            if (!NewMeshes.TryGetValue(file, out var list)) NewMeshes[file] = list = new List<Mesh>();
            list.Add(mesh); return mesh;
        }

        static void SaveMeshes()
        {
            Directory.CreateDirectory(MeshFolder); AssetDatabase.Refresh();
            foreach (string old in Directory.GetFiles(MeshFolder, "*.asset")) AssetDatabase.DeleteAsset(old.Replace('\\', '/'));
            foreach (var kv in NewMeshes)
            {
                // CreateAsset names a file's main object after the file, so a holder takes that place and the meshes keep theirs.
                string path = $"{MeshFolder}/{kv.Key}.asset"; var holder = new Mesh { name = kv.Key };
                AssetDatabase.CreateAsset(holder, path);
                foreach (var m in kv.Value) AssetDatabase.AddObjectToAsset(m, path);
            }
            Log.Add($"{NewMeshes.Sum(k => k.Value.Count)} meshes saved in {MeshFolder}");
        }
    }
}
#endif
