#if UNITY_EDITOR
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProjectHollywood.Editor.Expansion
{
    // Targeted look at the spots the audit flagged (read-only): what stands on the estate walks, plus close-ups.
    public static class LevelPolishProbe
    {
        public static readonly (string name, Vector3 from, Vector3 to)[] Closeups =
        {
            ("c01_west_walk", new Vector3(-38, 1.7f, 62), new Vector3(-38, 1.5f, 90)),
            ("c02_waldebt_sign", new Vector3(48, 4.5f, -24), new Vector3(60.8f, 4.1f, -28)),
            ("c03_mansion_front_door", new Vector3(21.5f, 1.7f, 48), new Vector3(21.5f, 1.6f, 57)),
            ("c04_waldebt_floor", new Vector3(64, 1.7f, -40), new Vector3(76, .3f, -30)),
            ("c05_combover_sign", new Vector3(50, 3, 22), new Vector3(60.5f, 3.6f, 22)),
            ("c06_rear_walk", new Vector3(-30, 1.7f, 135), new Vector3(10, 1.5f, 135)),
        };

        public static void Run()
        {
            var scene = EditorSceneManager.OpenScene(ExpansionBuilder.ScenePath, OpenSceneMode.Single);
            var sb = new StringBuilder();
            var walks = new[] { Rect.MinMaxRect(-40f, 56f, -36f, 137f), Rect.MinMaxRect(-36f, 133f, 50f, 137f) };
            foreach (var r in scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Renderer>(false)))
            {
                var b = r.bounds;
                if (b.size.y < 2.2f || b.min.y > 1.5f || Mathf.Max(b.size.x, b.size.z) > 12) continue;
                var c = new Vector2(b.center.x, b.center.z);
                foreach (var w in walks)
                    if (Rect.MinMaxRect(w.xMin - .4f, w.yMin - .4f, w.xMax + .4f, w.yMax + .4f).Contains(c))
                    {
                        var t = r.transform; string path = t.name;
                        for (var p = t.parent; p; p = p.parent) path = p.name + "/" + path;
                        sb.AppendLine($"ON WALK {w}: {path} centre={b.center:F2} size={b.size:F2} col={(r.GetComponentInParent<Collider>() ? "yes" : "no")}");
                    }
            }
            File.WriteAllText("Recordings/LevelPolish_2026-10-20/probe.txt", sb.ToString());
            Shoot("Recordings/LevelPolish_2026-10-20/probe");
        }

        // Second look: tall thin poles on the estate lawns, and where the mansion's arcade / great rooms are.
        public static void Lawns()
        {
            var scene = EditorSceneManager.OpenScene(ExpansionBuilder.ScenePath, OpenSceneMode.Single);
            var sb = new StringBuilder();
            var renderers = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Renderer>(false)).ToList();
            foreach (var r in renderers)
            {
                var b = r.bounds;
                if (b.size.y < 3.2f || Mathf.Max(b.size.x, b.size.z) > 1.6f || b.min.y > 1) continue;
                if (b.center.x < -44 || b.center.x > 66 || b.center.z < 44 || b.center.z > 142) continue;
                sb.AppendLine($"POLE {Path(r.transform)} centre={b.center:F1} size={b.size:F1}");
            }
            foreach (var key in new[] { "MI_RetroWallLight", "MI_SlotMachine_Header", "MI_BasketballHoop", "MI_ArcadeTV", "M_PoolTable" })
            {
                var hits = renderers.Where(r => r.sharedMaterials.Any(m => m && m.name.StartsWith(key))).ToList();
                if (hits.Count == 0) continue;
                var b = hits[0].bounds; foreach (var h in hits) b.Encapsulate(h.bounds);
                sb.AppendLine($"ROOM {key}: {hits.Count} renderers, bounds {b.center:F1}/{b.size:F1}");
            }
            File.WriteAllText("Recordings/LevelPolish_2026-10-20/probe_lawns.txt", sb.ToString());
        }

        public static void Rocks()
        {
            var scene = EditorSceneManager.OpenScene(ExpansionBuilder.ScenePath, OpenSceneMode.Single);
            var sb = new StringBuilder();
            foreach (var r in scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Renderer>(false)))
            {
                var b = r.bounds;
                bool rock = b.center.x > 48 && b.center.x < 68 && b.center.z > 100 && b.center.z < 124 && b.size.y > .8f;
                bool pool = r.sharedMaterials.Any(m => m && m.name.StartsWith("M_PoolTable"));
                if (!rock && !pool) continue;
                sb.AppendLine($"{(pool ? "TABLE" : "ROCK")} {Path(r.transform)} centre={b.center:F1} size={b.size:F1} enabled={r.enabled} mats={string.Join(",", r.sharedMaterials.Where(m => m).Select(m => m.name + "/" + m.shader.name))}");
            }
            File.WriteAllText("Recordings/LevelPolish_2026-10-20/probe_rocks.txt", sb.ToString());
        }

        // Lower level: its extent, and horizontal sight lines at eye height that leave it without hitting anything.
        public static void Lower()
        {
            var scene = EditorSceneManager.OpenScene(ExpansionBuilder.ScenePath, OpenSceneMode.Single);
            Physics.SyncTransforms();
            var sb = new StringBuilder();
            var mansion = scene.GetRootGameObjects().First(g => g.name.StartsWith("10 Original mansion"));
            var low = mansion.GetComponentsInChildren<Renderer>().Where(r => r.bounds.center.y < -2.2f).ToList();
            var b = low[0].bounds; foreach (var r in low) b.Encapsulate(r.bounds);
            sb.AppendLine($"lower renderers {low.Count}, bounds {b.center:F1}/{b.size:F1} min {b.min:F1} max {b.max:F1}");
            foreach (var r in low.Where(r => r.bounds.size.x > 4 || r.bounds.size.z > 4).Take(40))
                sb.AppendLine($"  big {Path(r.transform)} {r.bounds.center:F1}/{r.bounds.size:F1}");
            // floor samples on a 2 m grid, rays in 36 directions
            for (float x = b.min.x + 1; x < b.max.x; x += 2)
                for (float z = b.min.z + 1; z < b.max.z; z += 2)
                {
                    var top = new Vector3(x, -2.5f, z);
                    if (!Physics.Raycast(top, Vector3.down, out var f, 5, ~0, QueryTriggerInteraction.Ignore) || f.point.y > -4 || f.point.y < -8) continue;
                    var eye = f.point + Vector3.up * 1.5f;
                    if (Physics.CheckSphere(eye, .2f, ~0, QueryTriggerInteraction.Ignore)) continue;
                    for (int k = 0; k < 36; k++)
                    {
                        var d = Quaternion.Euler(0, k * 10, 0) * Vector3.forward;
                        if (!Physics.Raycast(eye, d, 40, ~0, QueryTriggerInteraction.Ignore))
                            sb.AppendLine($"LEAK from {eye:F1} dir {k * 10}");
                        else if (Physics.Raycast(eye, d, out var h, 40, ~0, QueryTriggerInteraction.Ignore) && h.distance > 18)
                            sb.AppendLine($"FAR from {eye:F1} dir {k * 10} hit {h.collider.name} at {h.point:F1}");
                    }
                }
            foreach (var t in scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true)))
                if (t.position.x > 81 && t.position.x < 90 && t.position.z < -36 && t.position.z > -46 && t.GetComponent<Renderer>())
                    sb.AppendLine($"NOOK {Path(t)} {t.GetComponent<Renderer>().bounds.center:F2}/{t.GetComponent<Renderer>().bounds.size:F2} mesh {t.GetComponent<MeshFilter>()?.sharedMesh?.name}");
            File.WriteAllText("Recordings/LevelPolish_2026-10-20/probe_lower.txt", sb.ToString());
        }

        static string Path(Transform t)
        {
            string path = t.name;
            for (var p = t.parent; p; p = p.parent) path = p.name + "/" + path;
            return path;
        }

        // Close-ups of the open scene into a project-relative folder.
        public static void Shoot(string folder)
        {
            Directory.CreateDirectory(folder);
            foreach (var (name, from, to) in Closeups)
                ExpansionCapture.View("../../../" + folder + "/" + name + ".png", from, to, 60, 1280, 720, 300);
        }

        public static void ShootAfter()
        {
            EditorSceneManager.OpenScene(ExpansionBuilder.ScenePath, OpenSceneMode.Single);
            Shoot("Recordings/LevelPolish_2026-10-20/after_closeups");
        }
    }
}
#endif
