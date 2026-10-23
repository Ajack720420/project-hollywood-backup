#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace ProjectHollywood.Editor.Tests
{
    // Opt-in survey for the "nothing may look primitive" pass (2026-10-23): every visible renderer whose mesh is a box /
    // primitive or whose material is flat (no albedo texture), grouped by the generator group that made it, with total
    // area so the biggest eyesores sort first; plus a map-wide grid of street-level shots under a work light.
    // Output: Recordings/MapPolish_2026-10-23/<MAP_SHOT_LABEL>/.
    public sealed class MapPolishSurvey
    {
        static readonly string[] Primitives = { "Cube", "Cylinder", "Sphere", "Capsule", "Plane", "Quad" };
        public static string Folder(string label) => Path.GetFullPath(Path.Combine(Application.dataPath, "../Recordings/MapPolish_2026-10-23", label));

        [Test, Explicit]
        public void AuditAndShootTheMap()
        {
            var scene = EditorSceneManager.OpenScene("Assets/_Project/Scenes/DetroitNeighborhood.unity", OpenSceneMode.Single);
            Physics.SyncTransforms();
            string label = System.Environment.GetEnvironmentVariable("MAP_SHOT_LABEL") is { Length: > 0 } l ? l : "survey";
            Directory.CreateDirectory(Folder(label));
            var rows = new List<(string group, string kind, float area, string line)>();
            int total = 0;
            foreach (var root in scene.GetRootGameObjects())
                foreach (var r in root.GetComponentsInChildren<MeshRenderer>(false))
                {
                    if (!r.enabled) continue;
                    var f = r.GetComponent<MeshFilter>(); if (!f || !f.sharedMesh) continue;
                    total++;
                    var mesh = f.sharedMesh; var b = r.bounds;
                    bool primitive = Primitives.Contains(mesh.name) || mesh.name.StartsWith("Block_") || mesh.vertexCount <= 24;
                    var m = r.sharedMaterial;
                    bool textured = m && ((m.HasProperty("_BaseMap") && m.GetTexture("_BaseMap")) || (m.HasProperty("_MainTex") && m.GetTexture("_MainTex")));
                    bool emissiveOnly = m && m.IsKeywordEnabled("_EMISSION") && !textured;
                    if (!primitive && textured) continue;
                    string kind = primitive && !textured ? "box+flat" : primitive ? "box" : "flat";
                    if (emissiveOnly && kind == "flat") continue;   // light lenses, LED strips
                    float area = 2f * (b.size.x * b.size.y + b.size.y * b.size.z + b.size.x * b.size.z);
                    rows.Add((Group(r.transform), kind, area, $"    {r.name} | {mesh.name} v{mesh.vertexCount} | {b.size:F2} at {b.center:F1} | {(m ? m.name : "-")} [{kind}]"));
                }
            var sb = new StringBuilder();
            sb.AppendLine($"Visible mesh renderers: {total}; box/primitive or flat-material: {rows.Count}");
            foreach (var g in rows.GroupBy(x => x.group).OrderByDescending(g => g.Sum(x => x.area)))
            {
                sb.AppendLine($"== {g.Key}  ({g.Count()} pieces, {g.Sum(x => x.area):F0} m2; " + string.Join(", ", g.GroupBy(x => x.kind).Select(k => k.Key + " " + k.Count())) + ")");
                foreach (var x in g.OrderByDescending(x => x.area).Take(12)) sb.AppendLine(x.line);
                if (g.Count() > 12) sb.AppendLine($"    ... {g.Count() - 12} more");
            }
            File.WriteAllText(Path.Combine(Folder(label), "audit.txt"), sb.ToString());

            Grid(label);
        }

        // Fixed close-ups of everything the map-finish pass touched, lit (work light) and at night.
        [Test, Explicit]
        public void FinishShots()
        {
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/DetroitNeighborhood.unity", OpenSceneMode.Single);
            string label = System.Environment.GetEnvironmentVariable("MAP_SHOT_LABEL") is { Length: > 0 } l ? l : "finish";
            Directory.CreateDirectory(Folder(label));
            var views = new (string, Vector3, Vector3)[]
            {
                ("boulder", new Vector3(-50.5f, 1.8f, 44.5f), new Vector3(-54.4f, .9f, 47.1f)),
                ("dumpster_court", new Vector3(93.2f, 1.7f, 6.4f), new Vector3(96.5f, .7f, 9f)),
                ("pallets_dumpster", new Vector3(88.5f, 1.8f, 24f), new Vector3(92f, .4f, 27f)),
                ("bollards", new Vector3(55.5f, 1.6f, -36f), new Vector3(59.2f, .6f, -30f)),
                ("trailer_rear", new Vector3(96f, 1.8f, -40f), new Vector3(100.5f, 1.8f, -30f)),
                ("trailer_side", new Vector3(94f, 1.9f, -24f), new Vector3(100.5f, 1.6f, -29f)),
                ("waldebt_north_side", new Vector3(70f, 1.8f, -3f), new Vector3(78f, 3f, -14f)),
                ("waldebt_rear", new Vector3(101f, 2.2f, -18f), new Vector3(89f, 3f, -28f)),
                ("waldebt_north_square", new Vector3(75f, 2.5f, 6f), new Vector3(75f, 3.5f, -14f)),
                ("waldebt_south_square", new Vector3(75f, 2.5f, -64f), new Vector3(75f, 3.5f, -46f)),
                ("waldebt_roof", new Vector3(98f, 15f, -58f), new Vector3(75f, 6.7f, -30f)),
                ("combover_roof", new Vector3(88f, 10f, 42f), new Vector3(69f, 3.4f, 23f)),
                ("hills_from_estate", new Vector3(58f, 2.2f, 150f), new Vector3(115f, 6f, 120f)),
                ("hills_from_lot", new Vector3(100f, 2f, 15f), new Vector3(135f, 6f, 60f)),
                ("hills_north", new Vector3(10f, 2.2f, 168f), new Vector3(20f, 6f, 210f)),
            };
            var go = new GameObject("Finish camera");
            var cam = go.AddComponent<Camera>(); cam.enabled = false; cam.allowHDR = true; cam.fieldOfView = 62f; cam.nearClipPlane = .05f; cam.farClipPlane = 500f;
            go.AddComponent<UniversalAdditionalCameraData>().renderPostProcessing = true;
            var work = new GameObject("Work light").AddComponent<Light>(); work.type = LightType.Directional; work.shadows = LightShadows.Soft;
            work.transform.rotation = Quaternion.Euler(38f, 150f, 0f);
            var rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            try
            {
                foreach (var (name, eye, at) in views)
                    foreach (bool lit in new[] { true, false })
                    {
                        work.intensity = lit ? 1.5f : 0f;
                        go.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(at - eye));
                        cam.targetTexture = rt; cam.Render(); cam.Render();
                        var prev = RenderTexture.active; RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex.Apply(); RenderTexture.active = prev;
                        File.WriteAllBytes(Path.Combine(Folder(label), (lit ? "lit_" : "night_") + name + ".png"), tex.EncodeToPNG());
                    }
            }
            finally { cam.targetTexture = null; Object.DestroyImmediate(go); Object.DestroyImmediate(work.gameObject); rt.Release(); Object.DestroyImmediate(rt); Object.DestroyImmediate(tex); }
        }

        // Street-level views on a grid over the playable map (points that stand on open ground), two headings each.
        static void Grid(string label)
        {
            var go = new GameObject("Map survey camera");
            var cam = go.AddComponent<Camera>(); cam.enabled = false; cam.allowHDR = true; cam.fieldOfView = 70f; cam.nearClipPlane = .05f; cam.farClipPlane = 300f;
            go.AddComponent<UniversalAdditionalCameraData>().renderPostProcessing = true;
            var work = new GameObject("Work light").AddComponent<Light>(); work.type = LightType.Directional; work.intensity = 1.5f; work.shadows = LightShadows.Soft;
            work.transform.rotation = Quaternion.Euler(40f, -30f, 0f);
            var rt = new RenderTexture(640, 360, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            var tex = new Texture2D(640, 360, TextureFormat.RGB24, false);
            var sheet = new List<(string, Texture2D)>();
            int n = 0;
            try
            {
                for (float z = -50f; z <= 170f; z += 22f)
                    for (float x = -55f; x <= 105f; x += 20f)
                    {
                        var top = new Vector3(x, 40f, z);
                        if (!Physics.Raycast(top, Vector3.down, out var hit, 60f, ~0, QueryTriggerInteraction.Ignore) || hit.normal.y < .7f) continue;
                        var eye = hit.point + Vector3.up * 1.8f;
                        if (Physics.CheckSphere(eye, .4f, ~0, QueryTriggerInteraction.Ignore)) continue;
                        if (Physics.Raycast(eye, Vector3.up, 6f, ~0, QueryTriggerInteraction.Ignore)) continue;   // indoors / under a roof
                        float yaw = (n * 137f) % 360f;
                        go.transform.SetPositionAndRotation(eye, Quaternion.Euler(6f, yaw, 0f));
                        cam.targetTexture = rt; cam.Render(); cam.Render();
                        var prev = RenderTexture.active; RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, 640, 360), 0, 0); tex.Apply(); RenderTexture.active = prev;
                        string name = $"g{n:00}_x{x:F0}_z{z:F0}_yaw{yaw:F0}";
                        File.WriteAllBytes(Path.Combine(Folder(label), name + ".png"), tex.EncodeToPNG());
                        n++;
                    }
            }
            finally { cam.targetTexture = null; Object.DestroyImmediate(go); Object.DestroyImmediate(work.gameObject); rt.Release(); Object.DestroyImmediate(rt); Object.DestroyImmediate(tex); }
            Debug.Log($"[MapSurvey] {n} grid shots");
        }

        static string Group(Transform t)
        {
            var chain = new List<Transform>();
            for (var p = t; p; p = p.parent) chain.Add(p);
            chain.Reverse();
            return string.Join(" / ", chain.Take(Mathf.Min(3, chain.Count - 1)).Select(c => c.name));
        }
    }
}
#endif
