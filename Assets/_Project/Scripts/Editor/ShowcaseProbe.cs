#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProjectHollywood.Editor
{
    // What a recording camera is sitting in: every renderer whose bounds hold a point (SHOWCASE_PROBE="x,y,z"), with
    // its shaders and whether it has a collider. Found the club's GPU-hanging carry shot.
    public static class ShowcaseProbe
    {
        public static void RenderersAtPoint()
        {
            var parts = (Environment.GetEnvironmentVariable("SHOWCASE_PROBE") ?? "0.69,-5.01,167.44").Split(',').Select(s => float.Parse(s, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            var p = new Vector3(parts[0], parts[1], parts[2]);
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/DetroitNeighborhood.unity");
            var log = new StringBuilder($"renderers around {p}\n");
            foreach (var r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                var b = r.bounds; b.Expand(1f);
                if (!b.Contains(p)) continue;
                string path = r.name; for (var t = r.transform.parent; t; t = t.parent) path = t.name + "/" + path;
                string shaders = string.Join(", ", r.sharedMaterials.Where(m => m).Select(m => $"{m.name} [{(m.shader ? m.shader.name : "-")} q{m.renderQueue}]"));
                log.AppendLine($"{(r.bounds.Contains(p) ? "IN " : "near")} {r.GetType().Name} {path}  size {r.bounds.size:F1} collider {(r.GetComponent<Collider>() ? "yes" : "no")}  {shaders}");
            }
            Directory.CreateDirectory("Recordings/Episode");
            File.WriteAllText("Recordings/Episode/probe.txt", log.ToString());
            Debug.Log(log);
        }
    }
}
#endif
