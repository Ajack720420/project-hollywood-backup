#if UNITY_EDITOR
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProjectHollywood.Editor
{
    // 2026-11-02 survey of the street by the guests' start (the playtest showed a sidewalk running across the road with
    // slabs poking out from under it). Lists every low renderer there and renders it from above and from the spawn.
    // Batch: -executeMethod ProjectHollywood.Editor.SidewalkSurvey.Run   (writes Recordings/Sidewalk_2026-11-02)
    public static class SidewalkSurvey
    {
        const string Out = "Recordings/Sidewalk_2026-11-02";
        static readonly Bounds Area = new Bounds(new Vector3(2f, 0f, 4f), new Vector3(50f, 6f, 50f));

        public static void Run()
        {
            EditorSceneManager.OpenScene(LayoutFixSurvey.Scene);
            Directory.CreateDirectory(Out);
            Physics.SyncTransforms();
            var sb = new StringBuilder();
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude)
                         .Where(r => r.enabled && r.bounds.Intersects(Area) && r.bounds.size.y < 1.2f && r.bounds.max.y < 1.5f)
                         .OrderBy(r => r.bounds.center.z).ThenBy(r => r.bounds.center.x))
            {
                var t = r.transform;
                string mat = r.sharedMaterial ? r.sharedMaterial.name : "-";
                sb.AppendLine($"{Path(t)}  centre {r.bounds.center:F2} size {r.bounds.size:F2} rotY {t.eulerAngles.y:F1} mat {mat}");
            }
            File.WriteAllText(System.IO.Path.Combine(Out, "low_renderers.txt"), sb.ToString());

            // Down rays on a 1 m grid: what the feet stand on (collider name and height).
            var grid = new StringBuilder();
            for (float z = -12f; z <= 20f; z += 1f)
            {
                grid.Append($"z{z,4:F0} ");
                for (float x = -16f; x <= 20f; x += 1f)
                {
                    if (Physics.Raycast(new Vector3(x, 10f, z), Vector3.down, out var hit, 20f, ~0, QueryTriggerInteraction.Ignore))
                        grid.Append($"{hit.point.y,5:F2}");
                    else grid.Append("  ---");
                }
                grid.AppendLine();
            }
            File.WriteAllText(System.IO.Path.Combine(Out, "floor_heights.txt"), grid.ToString());

            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.9f, .9f, .9f);
            RenderSettings.fog = false;
            LayoutFixSurvey.Shoot(System.IO.Path.Combine(Out, "top_down.png"), new Vector3(2f, 30f, 4f), 22f, 60f);
            Perspective("from_spawn_north.png", new Vector3(-4f, 2.2f, -5.5f), Quaternion.Euler(14f, 0f, 0f));
            Perspective("from_spawn_northeast.png", new Vector3(-4f, 2.2f, -5.5f), Quaternion.Euler(14f, 50f, 0f));
            Debug.Log("[SidewalkSurvey] done");
        }

        // Where the long footpaths meet the roads: their objects and colliders, and along each one, what is under it and
        // what lies just beside it (road or not). Batch: -executeMethod ProjectHollywood.Editor.SidewalkSurvey.Paths
        public static void Paths()
        {
            EditorSceneManager.OpenScene(LayoutFixSurvey.Scene);
            Directory.CreateDirectory(Out);
            Physics.SyncTransforms();
            var sb = new StringBuilder();
            foreach (var go in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include)
                         .Where(t => t.name == "Central pedestrian cut through" || t.name == "Side pedestrian connection"))
            {
                sb.AppendLine($"== {Path(go)} pos {go.position:F2} rot {go.eulerAngles:F1} scale {go.lossyScale:F2} active {go.gameObject.activeInHierarchy}");
                foreach (var c in go.GetComponentsInChildren<Collider>(true)) sb.AppendLine($"   collider {c.GetType().Name} {Path(c.transform)} bounds {c.bounds.center:F2} {c.bounds.size:F2} enabled {c.enabled}");
                foreach (var r in go.GetComponentsInChildren<Renderer>(true)) sb.AppendLine($"   renderer {Path(r.transform)} bounds {r.bounds.center:F2} {r.bounds.size:F2} enabled {r.enabled}");
                var b = go.GetComponentsInChildren<Collider>(true).Select(c => c.bounds).DefaultIfEmpty(new Bounds(go.position, Vector3.zero)).Aggregate((a, x) => { a.Encapsulate(x); return a; });
                bool alongZ = b.size.z >= b.size.x;
                float side = (alongZ ? b.extents.x : b.extents.z) + .8f;
                string last = null;
                for (float s = alongZ ? b.min.z : b.min.x; s <= (alongZ ? b.max.z : b.max.x); s += .25f)
                {
                    Vector3 mid = alongZ ? new Vector3(b.center.x, 10f, s) : new Vector3(s, 10f, b.center.z);
                    Vector3 off = alongZ ? Vector3.right * side : Vector3.forward * side;
                    string Hit(Vector3 p) => Physics.Raycast(p, Vector3.down, out var h, 20f, ~0, QueryTriggerInteraction.Ignore) ? $"{h.collider.name}@{h.point.y:F2}" : "none";
                    string row = $"under {Hit(mid)} | beside {Hit(mid - off)} / {Hit(mid + off)}";
                    if (row != last) sb.AppendLine($"   at {s,7:F2}: {row}");
                    last = row;
                }
            }
            File.WriteAllText(System.IO.Path.Combine(Out, "paths.txt"), sb.ToString());
            Debug.Log("[SidewalkSurvey] paths done");
        }

        static string Path(Transform t) => t.parent == null ? t.name : Path(t.parent) + "/" + t.name;

        static void Perspective(string file, Vector3 at, Quaternion facing)
        {
            var go = new GameObject("Survey camera");
            var cam = go.AddComponent<Camera>();
            cam.fieldOfView = 60f; cam.nearClipPlane = .05f; cam.farClipPlane = 300f;
            go.transform.SetPositionAndRotation(at, facing);
            var rt = new RenderTexture(1280, 720, 24); cam.targetTexture = rt; cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex.Apply(); RenderTexture.active = null;
            File.WriteAllBytes(System.IO.Path.Combine(Out, file), tex.EncodeToPNG());
            cam.targetTexture = null; Object.DestroyImmediate(rt); Object.DestroyImmediate(tex); Object.DestroyImmediate(go);
        }
    }
}
#endif
