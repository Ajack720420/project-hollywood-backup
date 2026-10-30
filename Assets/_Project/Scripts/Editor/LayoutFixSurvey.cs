#if UNITY_EDITOR
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProjectHollywood.Editor
{
    // 2026-10-28 survey for the house living-room and mansion wall fixes: lists the scene's roots and each house's
    // furniture colliders. Batch: -executeMethod ProjectHollywood.Editor.LayoutFixSurvey.Roots
    public static class LayoutFixSurvey
    {
        public const string Scene = "Assets/_Project/Scenes/DetroitNeighborhood.unity";
        public const string Out = "Recordings/LayoutFix_2026-10-28";

        public static void Roots()
        {
            var scene = EditorSceneManager.OpenScene(Scene);
            var sb = new StringBuilder();
            foreach (var root in scene.GetRootGameObjects())
            {
                sb.AppendLine($"{root.name}  children {root.transform.childCount}  at {root.transform.position}");
                foreach (Transform child in root.transform)
                {
                    if (!child.name.StartsWith("Lot_") && !child.name.ToLower().Contains("mansion") && root.transform.childCount > 40) continue;
                    sb.AppendLine($"    {child.name}  ({child.childCount})  at {child.position}");
                }
            }
            Directory.CreateDirectory(Out);
            File.WriteAllText(Path.Combine(Out, "roots.txt"), sb.ToString());
        }
        // Plan cutaways: an orthographic camera looking straight down from just under the ceiling, flat bright ambient
        // so night lighting doesn't hide anything. Nothing is saved.
        public static void Plans()
        {
            var scene = EditorSceneManager.OpenScene(Scene);
            Directory.CreateDirectory(Out);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.9f, .9f, .9f);
            RenderSettings.fog = false;
            var sb = new StringBuilder();
            Physics.SyncTransforms();
            var lots = GameObject.Find("02 Modular Detroit lots").transform;
            var homes = GameObject.Find("07 Furnished households and daily life").transform;
            int index = 0;
            foreach (Transform lot in lots)
            {
                index++;
                var home = homes.Cast<Transform>().FirstOrDefault(h => h.name.StartsWith($"Home {index:00}"));
                float floor = home != null ? home.position.y : lot.position.y;
                var shell = new Bounds(lot.position, Vector3.zero);
                foreach (var r in lot.GetComponentsInChildren<Renderer>()) if (r.bounds.max.y < floor + 3f && r.bounds.size.x < 30f) shell.Encapsulate(r.bounds);
                var c = shell.center;
                Shoot(Path.Combine(Out, $"plan_Home{index:00}.png"), new Vector3(c.x, floor + 2.25f, c.z), Mathf.Max(shell.extents.x, shell.extents.z) + .5f, 2.4f);
                sb.AppendLine($"== {lot.name} / {(home ? home.name : "-")}  floor {floor:F2}  shell centre {c:F2} size {shell.size:F2}");
                var hits = Physics.OverlapBox(new Vector3(c.x, floor + .8f, c.z), new Vector3(shell.extents.x, .6f, shell.extents.z), Quaternion.identity, ~0, QueryTriggerInteraction.Collide);
                foreach (var col in hits.OrderBy(h => h.bounds.center.z).ThenBy(h => h.bounds.center.x))
                {
                    var b = col.bounds;
                    sb.AppendLine($"   {(col.isTrigger ? "T " : "  ")}{Path2(col.transform)}  centre ({b.center.x:F2},{b.min.y - floor:F2}..{b.max.y - floor:F2},{b.center.z:F2})  size ({b.size.x:F2},{b.size.z:F2})");
                }
            }
            var mansion = GameObject.Find("10 Original mansion — recovered architecture and interior").transform;
            var bounds = new Bounds(mansion.position, Vector3.zero);
            var floors = new System.Collections.Generic.List<float>();
            foreach (var col in mansion.GetComponentsInChildren<Collider>())
            {
                if (col.isTrigger) continue;
                bounds.Encapsulate(col.bounds);
                var b = col.bounds;
                if (b.size.y < .7f && b.size.x * b.size.z > 30f) floors.Add(Mathf.Round(b.max.y * 4f) / 4f);
            }
            sb.AppendLine($"== mansion bounds {bounds.center:F1} size {bounds.size:F1}");
            foreach (var g in floors.GroupBy(f => f).OrderBy(g => g.Key)) sb.AppendLine($"   floor top {g.Key:F2} x{g.Count()}");
            foreach (float top in floors.Distinct().OrderBy(f => f))
            {
                float half = Mathf.Max(bounds.extents.x, bounds.extents.z) + 1f;
                Shoot(Path.Combine(Out, $"mansion_plan_{top:F2}.png"), new Vector3(bounds.center.x, top + 2.0f, bounds.center.z), half, 2.3f, 2048);
            }
            File.WriteAllText(Path.Combine(Out, "plans.txt"), sb.ToString());
        }

        // Eye-level views in four directions from a few mansion spots.
        public static void MansionViews()
        {
            EditorSceneManager.OpenScene(Scene);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.85f, .85f, .85f);
            RenderSettings.fog = false;
            var spots = new (string name, Vector3 at)[]
            {
                ("living", new Vector3(1f, 1.85f, 121f)), ("hall_w", new Vector3(-0.6f, 1.85f, 107f)), ("east", new Vector3(28.8f, 1.85f, 111.5f)),
                ("front_w", new Vector3(-14f, 1.85f, 97f)), ("upper", new Vector3(3.9f, 7.1f, 116.1f)), ("upper_s", new Vector3(3f, 7.1f, 104f)),
            };
            foreach (var spot in spots)
                for (int i = 0; i < 4; i++)
                    View(Path.Combine(Out, $"view_{spot.name}_{i * 90}.png"), spot.at, i * 90f);
        }

        public static void View(string file, Vector3 at, float yaw)
        {
            var go = new GameObject("View camera");
            var cam = go.AddComponent<Camera>();
            cam.fieldOfView = 75f; cam.nearClipPlane = .05f; cam.farClipPlane = 80f;
            cam.transform.position = at; cam.transform.rotation = Quaternion.Euler(8f, yaw, 0f);
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(1f, 0f, 1f);
            var rt = new RenderTexture(960, 540, 24); cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(960, 540, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 960, 540), 0, 0); tex.Apply();
            RenderTexture.active = null;
            File.WriteAllBytes(file, tex.EncodeToPNG());
            cam.targetTexture = null; Object.DestroyImmediate(rt); Object.DestroyImmediate(tex); Object.DestroyImmediate(go);
        }

        // See-through gaps: every mansion renderer gets a temporary mesh collider on a spare layer (nothing is saved),
        // then rays from eye height over each floor look for directions that reach the sky. Each escaping ray is swept
        // again as a 0.3 m sphere: where that sphere snags is the rim of the narrow gap the thin ray slipped through.
        public const int ScanLayer = 31;
        public static System.Collections.Generic.List<Vector3> Gaps(Transform[] roots, Bounds area, float[] floors, StringBuilder log)
        {
            var temp = new System.Collections.Generic.List<GameObject>();
            foreach (var root in roots)
                foreach (var mf in root.GetComponentsInChildren<MeshFilter>())
                {
                    var r = mf.GetComponent<Renderer>();
                    if (r == null || !r.enabled || mf.sharedMesh == null || !mf.gameObject.activeInHierarchy) continue;
                    var go = new GameObject("scan"); go.layer = ScanLayer;
                    go.transform.SetParent(mf.transform, false);
                    go.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
                    temp.Add(go);
                }
            Physics.SyncTransforms();
            int mask = 1 << ScanLayer;
            var gaps = new System.Collections.Generic.List<Vector3>();
            int points = 0, escapes = 0;
            foreach (float floor in floors)
                for (float x = area.min.x + .75f; x < area.max.x; x += 1.5f)
                    for (float z = area.min.z + .75f; z < area.max.z; z += 1.5f)
                    {
                        var eye = new Vector3(x, floor + 1.6f, z);
                        if (!Physics.Raycast(eye, Vector3.down, out var down, 1.8f, mask) || down.point.y < floor - .3f) continue;
                        if (!Physics.Raycast(eye, Vector3.up, 30f, mask)) continue;   // open to the sky: outdoors
                        if (Physics.CheckSphere(eye, .3f, mask)) continue;
                        points++;
                        for (int e = 0; e < 6; e++)
                            for (int a = 0; a < 24; a++)
                            {
                                var dir = Quaternion.Euler(-(e * 15f - 5f), a * 15f, 0f) * Vector3.forward;
                                if (Physics.Raycast(eye, dir, 80f, mask)) continue;
                                escapes++;
                                if (Physics.SphereCast(eye, .3f, dir, out var rim, 80f, mask)) gaps.Add(rim.point);
                            }
                    }
            foreach (var go in temp) Object.DestroyImmediate(go);
            log?.AppendLine($"scan: {points} eye points, {escapes} escaping rays, {gaps.Count} gap rims");
            return gaps;
        }

        public static void MansionGaps()
        {
            EditorSceneManager.OpenScene(Scene);
            var sb = new StringBuilder();
            var roots = SceneManagerRoots().Where(t => t.name.StartsWith("10 Original mansion") || t.name.Contains("Mansion") || t.name.Contains("mansion")).ToArray();
            foreach (var r in roots) sb.AppendLine("root: " + r.name);
            var area = new Bounds(new Vector3(2.4f, 2f, 117.6f), new Vector3(72f, 20f, 86f));
            var gaps = Gaps(roots, area, new[] { -4.75f, .25f, 5.5f, 10.25f }, sb);
            foreach (var cell in gaps.GroupBy(g => new Vector3Int(Mathf.RoundToInt(g.x), Mathf.RoundToInt(g.y * 2f), Mathf.RoundToInt(g.z))).OrderByDescending(g => g.Count()))
            {
                var mean = new Vector3(cell.Average(g => g.x), cell.Average(g => g.y), cell.Average(g => g.z));
                sb.AppendLine($"gap {mean:F2}  rays {cell.Count()}");
            }
            File.WriteAllText(Path.Combine(Out, "mansion_gaps.txt"), sb.ToString());
        }

        private static Transform[] SceneManagerRoots() =>
            UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects().Select(g => g.transform).ToArray();

        public struct Wall { public Renderer r; public Bounds b; public bool alongX; public float floor; }

        // Interior wall pieces of the mansion: thin, tall, axis-aligned renderers whose bottom sits on a storey.
        public static System.Collections.Generic.List<Wall> MansionWalls(Transform mansion, float[] floors)
        {
            var walls = new System.Collections.Generic.List<Wall>();
            foreach (var r in mansion.GetComponentsInChildren<MeshRenderer>())
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
                var b = r.bounds;
                float thin = Mathf.Min(b.size.x, b.size.z), len = Mathf.Max(b.size.x, b.size.z);
                if (thin > .45f || thin < .05f || len < .5f || b.size.y < 2f) continue;
                float floor = floors.OrderBy(f => Mathf.Abs(b.min.y - f)).First();
                if (Mathf.Abs(b.min.y - floor) > .35f) continue;
                walls.Add(new Wall { r = r, b = b, alongX = b.size.x > b.size.z, floor = floor });
            }
            return walls;
        }

        public static void MansionWallSurvey()
        {
            EditorSceneManager.OpenScene(Scene);
            var mansion = GameObject.Find("10 Original mansion — recovered architecture and interior").transform;
            float[] floors = { -4.75f, .25f, 5.5f, 10.25f };
            var walls = MansionWalls(mansion, floors);
            var sb = new StringBuilder();
            sb.AppendLine($"{walls.Count} wall pieces");
            foreach (var w in walls.OrderBy(w => w.floor).ThenBy(w => w.alongX ? w.b.center.z : w.b.center.x))
            {
                // What is straight above the top: a ceiling close by, far away, or nothing?
                string above = "-";
                var top = new Vector3(w.b.center.x, w.b.max.y + .02f, w.b.center.z);
                var hits = Physics.RaycastAll(top, Vector3.up, 8f, ~0, QueryTriggerInteraction.Ignore);
                if (hits.Length > 0) above = $"{hits.Min(h => h.distance):F2}";
                var mats = string.Join("+", w.r.sharedMaterials.Where(m => m).Select(m => m.name).Distinct());
                sb.AppendLine($"{w.floor,5:F2} {(w.alongX ? "X" : "Z")} {w.b.min:F2}..{w.b.max:F2} t{Mathf.Min(w.b.size.x, w.b.size.z):F2} up {above}  {Path2(w.r.transform)}  [{mats}]");
            }
            File.WriteAllText(Path.Combine(Out, "mansion_walls.txt"), sb.ToString());
        }

        public static void GapSpots()
        {
            EditorSceneManager.OpenScene(Scene);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.85f, .85f, .85f);
            RenderSettings.fog = false;
            var spots = new (string name, Vector3 at, float yaw, float pitch)[]
            {
                ("front_east", new Vector3(28.8f, 1.85f, 91f), 180f, 5f), ("front_mid", new Vector3(13f, 1.85f, 91f), 180f, 5f),
                ("back_top", new Vector3(-3f, 1.85f, 155f), 0f, -25f), ("west_front", new Vector3(-27f, 1.85f, 91f), 270f, 5f),
                ("upper_140", new Vector3(2f, 7.1f, 138.5f), 90f, -10f), ("upper_95", new Vector3(22.5f, 7.1f, 99f), 180f, -10f),
                ("east_148", new Vector3(17f, 1.85f, 147f), 90f, -10f), ("west_148", new Vector3(-6f, 1.85f, 148f), 270f, -10f),
            };
            foreach (var s in spots)
            {
                var file = Path.Combine(Out, $"spot_{s.name}.png");
                var go = new GameObject("View camera"); var cam = go.AddComponent<Camera>();
                cam.fieldOfView = 75f; cam.nearClipPlane = .05f; cam.farClipPlane = 80f;
                cam.transform.position = s.at; cam.transform.rotation = Quaternion.Euler(s.pitch, s.yaw, 0f);
                cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(1f, 0f, 1f);
                var rt = new RenderTexture(960, 540, 24); cam.targetTexture = rt; cam.Render();
                RenderTexture.active = rt; var tex = new Texture2D(960, 540, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, 960, 540), 0, 0); tex.Apply(); RenderTexture.active = null;
                File.WriteAllBytes(file, tex.EncodeToPNG());
                cam.targetTexture = null; Object.DestroyImmediate(rt); Object.DestroyImmediate(tex); Object.DestroyImmediate(go);
            }
        }

        // A tour of the mansion's rooms, four directions each, lit by the scene's own night lights or flat (lit = false).
        public static void MansionTour() => Tour(false, "tour");
        public static void MansionTourLit() => Tour(true, "tourlit");

        static void Tour(bool lit, string prefix)
        {
            EditorSceneManager.OpenScene(Scene);
            if (!lit)
            {
                RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
                RenderSettings.ambientLight = new Color(.85f, .85f, .85f);
            }
            RenderSettings.fog = false;
            var spots = new (string name, Vector3 at)[]
            {
                ("g01_nw_bed", new Vector3(-20f, 1.85f, 139.6f)), ("g02_w_room", new Vector3(-21.8f, 1.85f, 131f)), ("g03_n_room", new Vector3(-2.8f, 1.85f, 152.2f)),
                ("g04_gym", new Vector3(13f, 1.85f, 151.3f)), ("g05_n_hall", new Vector3(13f, 1.85f, 138.7f)), ("g06_e_room", new Vector3(28.8f, 1.85f, 131.4f)),
                ("g07_sw_lounge", new Vector3(-13.2f, 1.85f, 98f)), ("g08_s_mid", new Vector3(8.5f, 1.85f, 94.4f)), ("g09_kitchen", new Vector3(28.8f, 1.85f, 109.3f)),
                ("g10_stair", new Vector3(3.9f, 1.85f, 109.3f)), ("g11_se_room", new Vector3(30.2f, 1.85f, 90.7f)),
                ("u01", new Vector3(-2.8f, 7.1f, 122.8f)), ("u02", new Vector3(6.2f, 7.1f, 113.8f)), ("u03", new Vector3(-2.8f, 7.1f, 107f)), ("u04", new Vector3(13f, 7.1f, 116.1f)),
            };
            foreach (var spot in spots)
            {
                var tiles = new Texture2D[4];
                for (int i = 0; i < 4; i++) tiles[i] = Grab(spot.at, i * 90f, 0f, 640, 360);
                var sheet = new Texture2D(1280, 720, TextureFormat.RGB24, false);
                for (int i = 0; i < 4; i++) sheet.SetPixels((i % 2) * 640, (1 - i / 2) * 360, 640, 360, tiles[i].GetPixels());
                sheet.Apply();
                File.WriteAllBytes(Path.Combine(Out, $"{prefix}_{spot.name}.png"), sheet.EncodeToPNG());
                foreach (var t in tiles) Object.DestroyImmediate(t); Object.DestroyImmediate(sheet);
            }
        }

        public static Texture2D Grab(Vector3 at, float yaw, float pitch, int w, int h)
        {
            var go = new GameObject("View camera"); var cam = go.AddComponent<Camera>();
            cam.fieldOfView = 75f; cam.nearClipPlane = .05f; cam.farClipPlane = 80f;
            cam.transform.position = at; cam.transform.rotation = Quaternion.Euler(pitch, yaw, 0f);
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(1f, 0f, 1f);
            var rt = new RenderTexture(w, h, 24); cam.targetTexture = rt; cam.Render();
            RenderTexture.active = rt; var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply(); RenderTexture.active = null;
            cam.targetTexture = null; Object.DestroyImmediate(rt); Object.DestroyImmediate(go);
            return tex;
        }

        // Wall art in the mansion and what is right behind it (wall, glass, nothing).
        public static void ArtSurvey()
        {
            EditorSceneManager.OpenScene(Scene);
            var roots = SceneManagerRoots().Where(t => t.name.Contains("ansion") || t.name.StartsWith("21 Room dressing")).ToArray();
            var temp = new System.Collections.Generic.List<GameObject>();
            var owner = new System.Collections.Generic.Dictionary<Collider, Renderer>();
            foreach (var root in roots)
                foreach (var mf in root.GetComponentsInChildren<MeshFilter>())
                {
                    var r = mf.GetComponent<Renderer>();
                    if (r == null || !r.enabled || mf.sharedMesh == null || !mf.gameObject.activeInHierarchy) continue;
                    var go = new GameObject("scan") { layer = ScanLayer }; go.transform.SetParent(mf.transform, false);
                    var mc = go.AddComponent<MeshCollider>(); mc.sharedMesh = mf.sharedMesh; owner[mc] = r; temp.Add(go);
                }
            Physics.SyncTransforms();
            var sb = new StringBuilder();
            var arts = roots.SelectMany(r => r.GetComponentsInChildren<Transform>()).Where(t => (t.name.Contains("Artwork") || t.name.Contains("artwork") || t.name.Contains("Wall_Art") || t.name.Contains("Painting") || t.name.Contains("painting")) && t.GetComponentInChildren<Renderer>())
                .Where(t => t.parent == null || !(t.parent.name.Contains("Artwork") || t.parent.name.Contains("artwork") || t.parent.name.Contains("Wall_Art"))).ToList();
            foreach (var art in arts)
            {
                var rs = art.GetComponentsInChildren<Renderer>(); var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
                bool thinX = b.size.x < b.size.z;
                string Behind(Vector3 dir)
                {
                    var from = b.center; float reach = (thinX ? b.extents.x : b.extents.z) + .25f;
                    var hits = Physics.RaycastAll(from, dir, reach, 1 << ScanLayer).Where(h => owner.TryGetValue(h.collider, out var o) && !o.transform.IsChildOf(art)).OrderBy(h => h.distance).ToList();
                    if (hits.Count == 0) return "none";
                    var o2 = owner[hits[0].collider];
                    var mats = string.Join("+", o2.sharedMaterials.Where(m => m).Select(m => m.name));
                    return $"{hits[0].distance:F2} {o2.name} [{mats}]";
                }
                var axis = thinX ? Vector3.right : Vector3.forward;
                sb.AppendLine($"{Path2(art)}  at {b.center:F2} size {b.size:F2}\n     + {Behind(axis)}\n     - {Behind(-axis)}");
            }
            foreach (var go in temp) Object.DestroyImmediate(go);
            File.WriteAllText(Path.Combine(Out, "art_survey.txt"), $"{arts.Count} artworks\n" + sb);
        }

        public static void VignetteShots()
        {
            var scene = EditorSceneManager.OpenScene(Scene);
            var root = scene.GetRootGameObjects().FirstOrDefault(g => g.name.StartsWith("26 Mansion interior"));
            if (root == null) return;
            var tiles = new System.Collections.Generic.List<Texture2D>();
            foreach (Transform v in root.transform)
            {
                if (v.name.StartsWith("Corner plant"))
                {
                    // From the most open direction, 3 m out.
                    var eye = v.position + Vector3.up * 1.3f; var bestDir = Vector3.forward; float bestFree = -1f;
                    for (int k = 0; k < 8; k++)
                    {
                        var d = Quaternion.Euler(0f, k * 45f, 0f) * Vector3.forward;
                        float free = Physics.Raycast(eye + d * .7f, d, out var h, 6f) ? h.distance : 6f;
                        if (free > bestFree) { bestFree = free; bestDir = d; }
                    }
                    var cam = eye + bestDir * Mathf.Min(3f, bestFree + .6f) + Vector3.up * .3f;
                    var lk = Quaternion.LookRotation(eye - cam);
                    tiles.Add(Grab(cam, lk.eulerAngles.y, lk.eulerAngles.x, 480, 270));
                    continue;
                }
                if (!v.name.StartsWith("Wall vignette")) continue;
                var at = v.position + v.forward * 3.4f + Vector3.up * 1.55f;
                var look = Quaternion.LookRotation((v.position + Vector3.up * 1.25f) - at);
                tiles.Add(Grab(at, look.eulerAngles.y, look.eulerAngles.x, 480, 270));
            }
            int cols = 4, rows = (tiles.Count + cols - 1) / cols;
            var sheet = new Texture2D(480 * cols, 270 * Mathf.Max(1, rows), TextureFormat.RGB24, false);
            for (int i = 0; i < tiles.Count; i++) sheet.SetPixels((i % cols) * 480, (rows - 1 - i / cols) * 270, 480, 270, tiles[i].GetPixels());
            sheet.Apply();
            File.WriteAllBytes(Path.Combine(Out, "vignettes.png"), sheet.EncodeToPNG());
        }

        public static void PlantSurvey()
        {
            var scene = EditorSceneManager.OpenScene(Scene);
            var area = new Bounds(new Vector3(2.4f, 4f, 117.6f), new Vector3(72f, 14f, 86f));
            var sb = new StringBuilder();
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude))
            {
                string n = t.name.ToLowerInvariant();
                if (!(n.Contains("plant") || n.Contains("planter") || n.Contains("palm") || n.Contains("urn") || n.Contains("fern") || n.Contains("olive") || n.Contains("fig"))) continue;
                if (!area.Contains(t.position)) continue;
                var rs = t.GetComponentsInChildren<Renderer>(); if (rs.Length == 0) continue;
                var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
                sb.AppendLine($"{Path2(t)}  kids {t.childCount} renderers {rs.Length} colliders {t.GetComponentsInChildren<Collider>().Length} size {b.size:F2} at {t.position:F1}");
            }
            File.WriteAllText(Path.Combine(Out, "plants.txt"), sb.ToString());
        }

        private static string Path2(Transform t)
        {
            string path = t.name; int depth = 0;
            while (t.parent != null && depth++ < 3) { t = t.parent; path = t.name + "/" + path; }
            return path;
        }

        private static string Rel(Transform t, Transform root)
        {
            string path = t.name;
            while (t.parent != null && t.parent != root) { t = t.parent; path = t.name + "/" + path; }
            return path;
        }

        public static void Shoot(string file, Vector3 at, float halfSize, float depth, int size = 1024)
        {
            var go = new GameObject("Plan camera");
            var cam = go.AddComponent<Camera>();
            cam.orthographic = true; cam.orthographicSize = halfSize;
            cam.transform.position = at; cam.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            cam.nearClipPlane = .02f; cam.farClipPlane = depth;
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(1f, 0f, 1f);
            var rt = new RenderTexture(size, size, 24); cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(size, size, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, size, size), 0, 0); tex.Apply();
            RenderTexture.active = null;
            File.WriteAllBytes(file, tex.EncodeToPNG());
            cam.targetTexture = null; Object.DestroyImmediate(rt); Object.DestroyImmediate(tex); Object.DestroyImmediate(go);
        }
    }
}
#endif
