#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProjectHollywood.Editor.Expansion
{
    // Read-only layout survey of DetroitNeighborhood: world bounds of every root and of its direct children, plus a lit
    // top-down map, for planning the mansion/neighbourhood spacing and yard fencing. Saves nothing.
    //   Unity -batchmode -executeMethod ProjectHollywood.Editor.Expansion.NeighborhoodLayoutSurvey.Run -quit
    public static class NeighborhoodLayoutSurvey
    {
        public const string Output = "Recordings/LayoutSpacing_2026-10-20";

        public static void Run()
        {
            Directory.CreateDirectory(Output);
            var scene = EditorSceneManager.OpenScene(ExpansionBuilder.ScenePath, OpenSceneMode.Single);
            var lines = new List<string>();
            Bounds all = default; bool any = false;
            foreach (var root in scene.GetRootGameObjects())
            {
                if (!TryBounds(root.transform, out var b)) { lines.Add($"ROOT {root.name}: no renderers"); continue; }
                if (!any) { all = b; any = true; } else all.Encapsulate(b);
                lines.Add($"ROOT {root.name}: center {b.center:F1} size {b.size:F1} children {root.transform.childCount}");
                foreach (Transform child in root.transform)
                    if (TryBounds(child, out var cb) && (cb.size.x > 6 || cb.size.z > 6 || Interesting(child.name)))
                        lines.Add($"    {child.name}: center {cb.center:F1} size {cb.size:F1} pos {child.position:F1}");
            }
            lines.Add($"ALL: center {all.center:F1} size {all.size:F1}");
            File.WriteAllLines(Output + "/survey.txt", lines);

            // Top-down map with flat light.
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat; RenderSettings.ambientLight = new Color(.8f, .8f, .8f); RenderSettings.fog = false;
            var go = new GameObject("Survey camera"); var cam = go.AddComponent<Camera>();
            cam.orthographic = true; cam.orthographicSize = Mathf.Max(all.extents.z, all.extents.x * 9 / 16f) + 4;
            cam.transform.position = new Vector3(all.center.x, all.max.y + 50, all.center.z); cam.transform.rotation = Quaternion.Euler(90, 0, 0);
            cam.nearClipPlane = 1; cam.farClipPlane = all.size.y + 200; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.black;
            var rt = new RenderTexture(2560, 1440, 24) { antiAliasing = 4 }; cam.targetTexture = rt; cam.Render();
            RenderTexture.active = rt; var tex = new Texture2D(2560, 1440, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 2560, 1440), 0, 0); tex.Apply();
            File.WriteAllBytes(Output + "/map_top_down.png", tex.EncodeToPNG());
            File.AppendAllLines(Output + "/survey.txt", new[] { $"MAP: ortho size {cam.orthographicSize:F1} centered {cam.transform.position:F1}, 2560x1440, +x right, +z up" });
        }

        // Where yard-boundary pieces already stand, and angled shots of both rows of lots.
        public static void Yards()
        {
            Directory.CreateDirectory(Output);
            var scene = EditorSceneManager.OpenScene(ExpansionBuilder.ScenePath, OpenSceneMode.Single);
            var names = new[] { "Fence slat", "Backyard privacy screen", "Vaultable garden wall", "Accessible doorway tread", "Rear service alley", "Side pedestrian connection" };
            var lines = new List<string>();
            foreach (var t in scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true)))
            {
                if (!names.Contains(t.name) && !t.name.StartsWith("DHB_Fence") && !t.name.StartsWith("DHB_Gate")) continue;
                var r = t.GetComponent<Renderer>(); var c = t.GetComponent<Collider>();
                lines.Add($"{t.name} | parent {t.parent?.name} | pos {t.position:F1} | size {(r ? r.bounds.size : Vector3.zero):F1} | collider {(c ? c.GetType().Name : "none")} | active {t.gameObject.activeInHierarchy}");
            }
            File.WriteAllLines(Output + "/yards.txt", lines.OrderBy(l => l));
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat; RenderSettings.ambientLight = new Color(.8f, .8f, .8f); RenderSettings.fog = false;
            foreach (var (name, from, at) in new[] { ("yards_north", new Vector3(0, 38, -18), new Vector3(0, 0, 26)), ("yards_south", new Vector3(0, 38, 18), new Vector3(0, 0, -26)) })
            {
                var go = new GameObject("Survey camera"); var cam = go.AddComponent<Camera>(); cam.fieldOfView = 60;
                go.transform.position = from; go.transform.LookAt(at); cam.farClipPlane = 300;
                var rt = new RenderTexture(2560, 1440, 24) { antiAliasing = 4 }; cam.targetTexture = rt; cam.Render();
                RenderTexture.active = rt; var tex = new Texture2D(2560, 1440, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 2560, 1440), 0, 0); tex.Apply();
                File.WriteAllBytes(Output + "/" + name + ".png", tex.EncodeToPNG());
            }
        }

        // The FBI tip-line payphone (built at runtime by ReceiptWorldPresenter) photographed front, back and side.
        public static void Payphone()
        {
            Directory.CreateDirectory(Output);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat; RenderSettings.ambientLight = new Color(.55f, .58f, .65f);
            var sun = new GameObject("Sun").AddComponent<Light>(); sun.type = LightType.Directional; sun.transform.rotation = Quaternion.Euler(40, 30, 0);
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane); ground.transform.localScale = Vector3.one * 2;
            var phone = new GameObject("Payphone");
            typeof(ProjectHollywood.Gameplay.ReceiptWorldPresenter).GetMethod("BuildUplink", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)
                .Invoke(null, new object[] { phone.transform, 5.5f });
            foreach (var (name, from) in new[] { ("payphone_front", new Vector3(1.1f, 2.0f, 3.4f)), ("payphone_back", new Vector3(-.9f, 1.8f, -2.4f)), ("payphone_side", new Vector3(2.4f, 1.6f, .4f)), ("payphone_sign", new Vector3(0f, 2.36f, 1.6f)) })
            {
                var go = new GameObject("Camera"); var cam = go.AddComponent<Camera>(); cam.fieldOfView = 40; cam.backgroundColor = new Color(.1f, .12f, .16f); cam.clearFlags = CameraClearFlags.SolidColor;
                go.transform.position = from; go.transform.LookAt(name == "payphone_sign" ? new Vector3(0, 2.62f, 0) : new Vector3(0, 1.75f, 0));
                var rt = new RenderTexture(1200, 900, 24) { antiAliasing = 4 }; cam.targetTexture = rt; cam.Render();
                RenderTexture.active = rt; var tex = new Texture2D(1200, 900, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1200, 900), 0, 0); tex.Apply();
                File.WriteAllBytes(Output + "/" + name + ".png", tex.EncodeToPNG());
            }
        }

        // Ground and trees where the estate would land if pushed north by 20/30/40 m.
        public static void EstateTarget()
        {
            Directory.CreateDirectory(Output);
            var scene = EditorSceneManager.OpenScene(ExpansionBuilder.ScenePath, OpenSceneMode.Single);
            Physics.SyncTransforms();
            var ground = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true)).First(t => t.name == "Rolling forest ground with dirt loop");
            var groundColliders = ground.GetComponentsInChildren<Collider>(true);
            var fence = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true)).First(t => t.name == "Security fence — continuous collision");
            var lines = new List<string> { $"ground colliders: {groundColliders.Length} ({string.Join(", ", groundColliders.Select(c => c.GetType().Name).Distinct())})" };
            var fenceB = fence.GetComponentsInChildren<Renderer>(true).Select(r => r.bounds).Aggregate((a, b) => { a.Encapsulate(b); return a; });
            lines.Add($"security fence bounds {fenceB.min:F1}..{fenceB.max:F1}");
            foreach (Transform c in fence) lines.Add($"  fence child {c.name} pos {c.position:F1} children {c.childCount}");
            var woods = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true)).Where(t => t.name.StartsWith("Playable woods") || t.name.StartsWith("Distant woodland")).ToList();
            float H(float x, float z)
            {
                float best = float.NaN;
                foreach (var c in groundColliders)
                    if (c.Raycast(new Ray(new Vector3(x, 60, z), Vector3.down), out var hit, 120)) best = float.IsNaN(best) ? hit.point.y : Mathf.Max(best, hit.point.y);
                return best;
            }
            var estate = new Bounds(new Vector3(11, 0, 91), new Vector3(112, 1, 104));
            foreach (float shift in new[] { 0f, 20f, 30f, 40f })
            {
                var hs = new List<float>();
                for (float x = estate.min.x; x <= estate.max.x; x += 4) for (float z = estate.min.z; z <= estate.max.z; z += 4) { float h = H(x, z + shift); if (!float.IsNaN(h)) hs.Add(h); }
                var footprint = new Bounds(estate.center + Vector3.forward * shift, estate.size + Vector3.up * 100);
                int trees = woods.SelectMany(w => w.GetComponentsInChildren<Transform>(true)).Count(t => t.childCount == 0 && t.GetComponent<Renderer>() && footprint.Contains(new Vector3(t.position.x, 0, t.position.z)));
                lines.Add($"shift {shift}: ground y min {(hs.Count > 0 ? hs.Min() : float.NaN):F2} max {(hs.Count > 0 ? hs.Max() : float.NaN):F2} mean {(hs.Count > 0 ? hs.Average() : float.NaN):F2} ({hs.Count} samples); tree renderers in footprint {trees}");
            }
            // Ground profile along the centre line, south to north.
            for (float z = 30; z <= 200; z += 10) lines.Add($"  profile x=11 z={z}: y {H(11, z):F2}   x=-30: {H(-30, z):F2}   x=55: {H(55, z):F2}");
            File.WriteAllLines(Output + "/estate_target.txt", lines);
        }

        // What still renders in the new buffer strip between the alley and the moved estate.
        public static void Buffer()
        {
            Directory.CreateDirectory(Output);
            var scene = EditorSceneManager.OpenScene(ExpansionBuilder.ScenePath, OpenSceneMode.Single);
            var area = new Bounds(new Vector3(5, 0, 60), new Vector3(90, 40, 22));
            var lines = new List<string>();
            foreach (var r in scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Renderer>(true)))
            {
                if (!r.enabled || !r.bounds.Intersects(area)) continue;
                string p = r.name; var t = r.transform; while (t.parent) { t = t.parent; p = t.name + "/" + p; }
                lines.Add($"{p} | bounds {r.bounds.min:F1}..{r.bounds.max:F1} | mat {(r.sharedMaterial ? r.sharedMaterial.name : "-")}");
            }
            File.WriteAllLines(Output + "/buffer_renderers.txt", lines.OrderBy(l => l));
        }

        // Bot navigation across the estate buffer: navmesh along the drive and a path from the mansion to the alley.
        public static void BufferNavigation()
        {
            Directory.CreateDirectory(Output);
            var scene = EditorSceneManager.OpenScene(ExpansionBuilder.ScenePath, OpenSceneMode.Single);
            UnityEditor.SceneManagement.EditorSceneManager.SetActiveScene(scene);
            var data = ProjectHollywood.Player.BotNavigationWorld.BuildCollisionData();
            var handle = UnityEngine.AI.NavMesh.AddNavMeshData(data);
            var lines = new List<string>();
            for (float z = 40; z <= 84; z += 2)
            {
                bool hit = UnityEngine.AI.NavMesh.SamplePosition(new Vector3(4, 0, z), out var h, 1.5f, UnityEngine.AI.NavMesh.AllAreas);
                bool west = UnityEngine.AI.NavMesh.SamplePosition(new Vector3(-20, 0, z), out var hw, 1.5f, UnityEngine.AI.NavMesh.AllAreas);
                lines.Add($"z {z}: drive {(hit ? h.position.ToString("F2") : "none")}   lawn x=-20 {(west ? hw.position.ToString("F2") : "none")}");
            }
            foreach (var (a, b) in new[] { (new Vector3(4, 0, 40), new Vector3(78.44f, 0, -43.28f)), (new Vector3(0, 0, 95), new Vector3(78.44f, 0, -43.28f)), (new Vector3(75.18f, 0, -39.08f), new Vector3(16, 0, 92)), (new Vector3(60, 0, -10), new Vector3(78.44f, 0, -43.28f)), (new Vector3(-30, 0, 0), new Vector3(60, 0, -10)) })
            {
                var path = new UnityEngine.AI.NavMeshPath();
                UnityEngine.AI.NavMesh.SamplePosition(a, out var sa, 3, UnityEngine.AI.NavMesh.AllAreas); UnityEngine.AI.NavMesh.SamplePosition(b, out var sb, 3, UnityEngine.AI.NavMesh.AllAreas);
                UnityEngine.AI.NavMesh.CalculatePath(sa.position, sb.position, UnityEngine.AI.NavMesh.AllAreas, path);
                lines.Add($"path {a}->{b}: {path.status} corners {string.Join(" ", path.corners.Select(c => c.ToString("F1")))}");
            }
            for (float z = 68; z <= 82; z += 1)
            {
                var row = new List<string>();
                for (float x = -4; x <= 8; x += 2)
                {
                    var hits = Physics.RaycastAll(new Vector3(x, 5, z), Vector3.down, 10, ~0, QueryTriggerInteraction.Ignore).OrderByDescending(h => h.point.y).ToArray();
                    bool nav = UnityEngine.AI.NavMesh.SamplePosition(new Vector3(x, hits.Length > 0 ? hits[0].point.y : 0, z), out var nh, .4f, UnityEngine.AI.NavMesh.AllAreas);
                    row.Add($"{x}:{(hits.Length > 0 ? hits[0].point.y.ToString("F2") + "/" + hits[0].collider.name.Substring(0, Mathf.Min(14, hits[0].collider.name.Length)) : "-")}{(nav ? "*" : "")}");
                }
                lines.Add($"z {z}: " + string.Join("  ", row));
            }
            {
                var mansion = scene.GetRootGameObjects().First(g => g.name == ExpansionMansion.RootName).transform;
                Vector3 foyer = mansion.TransformPoint(new Vector3(-17, -3.55f, 28)), bath = mansion.TransformPoint(new Vector3(-46, 1.45f, 26));
                var path = new UnityEngine.AI.NavMeshPath();
                bool ok = ProjectHollywood.Player.BotNavigationWorld.Path(foyer, bath, path, out _);
                lines.Add($"foyer {foyer:F1} -> bath {bath:F1}: {ok} {path.status} corners {string.Join(" ", ProjectHollywood.Player.BotNavigationWorld.Corners(path).Select(c => c.ToString("F1")))}");
                var stuck = new Vector3(8.6f, 5.3f, 122.5f);
                foreach (var c in Physics.OverlapSphere(stuck + Vector3.up * .9f, 1.2f, ~0, QueryTriggerInteraction.Ignore))
                {
                    string p = c.name; var t = c.transform; while (t.parent) { t = t.parent; p = t.name + "/" + p; }
                    lines.Add($"near stuck point: {p} {c.GetType().Name} bounds {c.bounds.min:F2}..{c.bounds.max:F2}");
                }
            }
            // What blocks between the court and the drive.
            foreach (var c in Physics.OverlapBox(new Vector3(4, .6f, 74), new Vector3(8, .5f, 2.5f)))
            {
                string p = c.name; var t = c.transform; while (t.parent) { t = t.parent; p = t.name + "/" + p; }
                lines.Add($"collider near court edge: {p} {c.GetType().Name} bounds {c.bounds.min:F2}..{c.bounds.max:F2}");
            }
            File.WriteAllLines(Output + "/buffer_navigation.txt", lines);
            handle.Remove();
        }

        // The upstairs door bots stall at on the way to the mansion bath: every condition BotPathFollower checks.
        public static void EastEntry()
        {
            Directory.CreateDirectory(Output);
            var scene = EditorSceneManager.OpenScene(ExpansionBuilder.ScenePath, OpenSceneMode.Single);
            EditorSceneManager.SetActiveScene(scene);
            var nav = UnityEngine.AI.NavMesh.AddNavMeshData(ProjectHollywood.Player.BotNavigationWorld.BuildCollisionData());
            var lines = new List<string>();
            var entry = new Vector3(84f, .12f, -44.25f);
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (Vector3.Distance(t.position, entry) < .3f) lines.Add($"at entry: {Describe(t)}");
            for (float x = 76; x <= 90; x += 1f)
            {
                string row = "";
                for (float z = -52; z <= -36; z += 1f)
                    row += UnityEngine.AI.NavMesh.SamplePosition(new Vector3(x, .1f, z), out _, .3f, UnityEngine.AI.NavMesh.AllAreas) ? "." : "#";
                lines.Add($"x {x,3}: {row}");
            }
            foreach (var c in Physics.OverlapBox(new Vector3(83, 1, -44), new Vector3(7, 1, 7), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore))
                lines.Add($"collider {Describe(c.transform)} {c.bounds.min:F1}..{c.bounds.max:F1}");
            File.WriteAllLines(Output + "/east_entry.txt", lines);
            nav.Remove();
        }

        static string Describe(Transform t) { string s = t.name; while (t.parent) { t = t.parent; s = t.name + "/" + s; } return s.Length > 150 ? s.Substring(s.Length - 150) : s; }

        public static void BathDoor()
        {
            Directory.CreateDirectory(Output);
            var scene = EditorSceneManager.OpenScene(ExpansionBuilder.ScenePath, OpenSceneMode.Single);
            EditorSceneManager.SetActiveScene(scene);
            var nav = UnityEngine.AI.NavMesh.AddNavMeshData(ProjectHollywood.Player.BotNavigationWorld.BuildCollisionData());
            var lines = new List<string>();
            var stuck = new Vector3(8.5f, 5.3f, 122.4f);
            var doors = Object.FindObjectsByType<ProjectHollywood.Interaction.DoorInteractable>(FindObjectsInactive.Include)
                .OrderBy(d => Vector3.Distance(d.blockingCollider ? d.blockingCollider.bounds.center : d.transform.position, stuck)).Take(3).ToList();
            foreach (var door in doors)
            {
                Vector3 centre = door.blockingCollider ? door.blockingCollider.bounds.center : door.transform.position, normal = door.hingePivot ? door.hingePivot.forward : door.transform.forward;
                lines.Add($"door {door.name} parent {door.transform.parent?.name} dist {Vector3.Distance(centre, stuck):F2}");
                lines.Add($"  blocking {(door.blockingCollider ? door.blockingCollider.name + " " + door.blockingCollider.bounds.min.ToString("F2") + ".." + door.blockingCollider.bounds.max.ToString("F2") : "none")} hinge {(door.hingePivot ? door.hingePivot.name : "none")} openYaw {door.openAngleYaw} normal {normal:F2}");
                foreach (float s in new[] { 1f, -1f })
                {
                    var probe = centre + normal * .95f * s; probe.y = (door.blockingCollider ? door.blockingCollider.bounds.min.y : centre.y) + .1f;
                    bool ok = UnityEngine.AI.NavMesh.SamplePosition(probe, out var hit, .5f, UnityEngine.AI.NavMesh.AllAreas);
                    bool wide = UnityEngine.AI.NavMesh.SamplePosition(probe, out var hw, 2f, UnityEngine.AI.NavMesh.AllAreas);
                    lines.Add($"  side {s}: probe {probe:F2} navmesh within .5 {ok} {(ok ? hit.position.ToString("F2") : "")}; within 2 m {(wide ? hw.position.ToString("F2") + " d " + Vector3.Distance(hw.position, probe).ToString("F2") : "none")}");
                }
                foreach (var c in Physics.OverlapBox(centre, new Vector3(1.2f, .8f, 1.2f), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore))
                {
                    if (c == door.blockingCollider) continue;
                    string pth = c.name; var t = c.transform; while (t.parent) { t = t.parent; pth = t.name + "/" + pth; }
                    lines.Add($"    around: {pth.Substring(Mathf.Max(0, pth.Length - 120))} {c.bounds.min:F2}..{c.bounds.max:F2}");
                }
            }
            var mansion = scene.GetRootGameObjects().First(g => g.name == ExpansionMansion.RootName).transform;
            Vector3 foyer = mansion.TransformPoint(new Vector3(-17, -3.55f, 28)), bath = mansion.TransformPoint(new Vector3(-46, 1.45f, 26));
            var path = new UnityEngine.AI.NavMeshPath();
            ProjectHollywood.Player.BotNavigationWorld.Path(foyer, bath, path, out _);
            lines.Add("route: " + string.Join(" ", ProjectHollywood.Player.BotNavigationWorld.Corners(path).Select(c => c.ToString("F2"))));
            File.WriteAllLines(Output + "/bath_door.txt", lines);
            nav.Remove();
        }

        static bool Interesting(string n)
        {
            n = n.ToLowerInvariant();
            return new[] { "mansion", "estate", "motor", "gate", "drive", "pool", "grotto", "wall", "fence", "hedge", "house", "home", "lot", "yard", "screen", "spawn" }.Any(n.Contains);
        }

        static bool TryBounds(Transform t, out Bounds b)
        {
            b = default; bool any = false;
            foreach (var r in t.GetComponentsInChildren<Renderer>(true))
            {
                if (r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;
                if (r.bounds.size.x > 400 || r.bounds.size.z > 400) continue;   // skyboxes, ground planes
                if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
            }
            return any;
        }
    }
}
#endif
