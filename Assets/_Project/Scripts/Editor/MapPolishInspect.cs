#if UNITY_EDITOR
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace ProjectHollywood.Editor.Tests
{
    // Opt-in: what the map's rough pieces are made of (meshes, materials, textures) with a lit and a night close-up of
    // the first of each. Output: Recordings/MapPolish_2026-10-23/inspect/.
    public sealed class MapPolishInspect
    {
        static readonly string[] Targets = { "Mossy boulder cover", "GARAGE", "GarageBody", "FENCES", "Yard tool locker", "Parked box trailer at the dock",
            "Commercial dumpster", "Shell — floor, walls, roof and storefront", "Exterior shell, roof and signage", "Outdoor household story" };

        [Test, Explicit]
        public void InspectRoughPieces()
        {
            var scene = EditorSceneManager.OpenScene("Assets/_Project/Scenes/DetroitNeighborhood.unity", OpenSceneMode.Single);
            string folder = MapPolishSurvey.Folder("inspect"); Directory.CreateDirectory(folder);
            var all = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Transform>(true)).ToArray();
            var sb = new StringBuilder();
            foreach (var target in Targets)
            {
                var hits = all.Where(t => t.name.StartsWith(target)).ToArray();
                sb.AppendLine($"#### {target}: {hits.Length} objects");
                foreach (var h in hits.Take(2))
                {
                    sb.AppendLine($"  [{Path(h)}] pos {h.position:F1} active {h.gameObject.activeInHierarchy}");
                    foreach (var r in h.GetComponentsInChildren<Renderer>(true).Take(14))
                    {
                        var mesh = r.GetComponent<MeshFilter>()?.sharedMesh;
                        sb.AppendLine($"    {r.name} {(r.enabled && r.gameObject.activeInHierarchy ? "" : "(off) ")}mesh {mesh?.name} v{mesh?.vertexCount} size {r.bounds.size:F2} col {(r.GetComponent<Collider>() ? r.GetComponent<Collider>().GetType().Name : "-")}");
                        foreach (var m in r.sharedMaterials.Where(m => m))
                        {
                            var tex = m.HasProperty("_BaseMap") ? m.GetTexture("_BaseMap") : null;
                            sb.AppendLine($"      mat {m.name} shader {m.shader.name} color {(m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor").ToString("F2") : "-")} tex {(tex ? tex.name + " " + tex.width : "none")} tiling {(m.HasProperty("_BaseMap") ? m.GetTextureScale("_BaseMap").ToString("F2") : "-")} smooth {(m.HasProperty("_Smoothness") ? m.GetFloat("_Smoothness").ToString("F2") : "-")} metal {(m.HasProperty("_Metallic") ? m.GetFloat("_Metallic").ToString("F2") : "-")}");
                        }
                    }
                }
                var first = hits.FirstOrDefault(h => h.gameObject.activeInHierarchy && h.GetComponentsInChildren<Renderer>().Any());
                if (first) Shoot(folder, target, first);
            }
            File.WriteAllText(System.IO.Path.Combine(folder, "inspect.txt"), sb.ToString());
        }

        [Test, Explicit]
        public void ListWoodlandTrees()
        {
            var scene = EditorSceneManager.OpenScene("Assets/_Project/Scenes/DetroitNeighborhood.unity", OpenSceneMode.Single);
            var sb = new StringBuilder();
            foreach (var root in scene.GetRootGameObjects().Where(r => r.name.Contains("Woodland") || r.name.StartsWith("18 Estate") || r.name.StartsWith("06 Neighborhood")))
            {
                sb.AppendLine("ROOT " + root.name);
                void Walk(Transform t, int depth)
                {
                    var rs = t.GetComponentsInChildren<Renderer>(true);
                    if (rs.Length == 0) return;
                    var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
                    sb.AppendLine($"{new string(' ', depth * 2)}{t.name} [{t.childCount} ch, {rs.Length} r, col {t.GetComponentsInChildren<Collider>(true).Length}, lod {(t.GetComponent<LODGroup>() ? "y" : "n")}] size {b.size:F1} at {b.center:F0}");
                    if (depth < 3) foreach (Transform c in t.Cast<Transform>().Take(6)) Walk(c, depth + 1);
                }
                Walk(root.transform, 0);
            }
            Directory.CreateDirectory(MapPolishSurvey.Folder("inspect"));
            File.WriteAllText(System.IO.Path.Combine(MapPolishSurvey.Folder("inspect"), "woodland.txt"), sb.ToString());
        }

        [Test, Explicit]
        public void WhatIsHere()
        {
            var scene = EditorSceneManager.OpenScene("Assets/_Project/Scenes/DetroitNeighborhood.unity", OpenSceneMode.Single);
            var sb = new StringBuilder();
            foreach (var (eye, yaw) in new[] { (new Vector3(-35f, 1.8f, 38f), 29f), (new Vector3(25f, 1.8f, 38f), 80f), (new Vector3(-35f, 1.8f, -28f), 290f) })
            {
                var dir = Quaternion.Euler(6f, yaw, 0f) * Vector3.forward;
                sb.AppendLine($"== from {eye} yaw {yaw}");
                var hits = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<MeshRenderer>()).Where(r => r.enabled && r.bounds.IntersectRay(new Ray(eye, dir), out float d) && d < 8f)
                    .Select(r => { r.bounds.IntersectRay(new Ray(eye, dir), out float d); return (r, d); }).OrderBy(x => x.d).Take(6);
                foreach (var (r, d) in hits)
                {
                    var mesh = r.TryGetComponent<MeshFilter>(out var f) ? f.sharedMesh : null;
                    sb.AppendLine($"  {d:F1} m  {Path(r.transform)}  mesh {mesh?.name}");
                    foreach (var m in r.sharedMaterials.Where(m => m)) sb.AppendLine($"     mat {m.name} tex {(m.HasProperty("_BaseMap") && m.GetTexture("_BaseMap") ? m.GetTexture("_BaseMap").name : "-")} color {(m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor").ToString("F2") : "-")}");
                }
            }
            Directory.CreateDirectory(MapPolishSurvey.Folder("inspect"));
            File.WriteAllText(System.IO.Path.Combine(MapPolishSurvey.Folder("inspect"), "here.txt"), sb.ToString());
        }

        // What is drawn at given screen points of given survey grid views (renderer bounds hit by the pixel ray).
        [Test, Explicit]
        public void WhatIsAtPixels()
        {
            var scene = EditorSceneManager.OpenScene("Assets/_Project/Scenes/DetroitNeighborhood.unity", OpenSceneMode.Single);
            var go = new GameObject("probe cam"); var cam = go.AddComponent<Camera>(); cam.enabled = false; cam.fieldOfView = 70f; cam.aspect = 16f / 9f;
            var sb = new StringBuilder();
            var renderers = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<MeshRenderer>()).Where(r => r.enabled).ToArray();
            foreach (var (name, eye, yaw, px) in new[] {
                ("g49 line", new Vector3(25f, 0f, 60f), 233f, new Vector2(.2f, .375f)),
                ("g49 line2", new Vector3(25f, 0f, 60f), 233f, new Vector2(.4f, .39f)),
                ("g48 line", new Vector3(5f, 0f, 60f), 96f, new Vector2(.64f, .47f)),
                ("g48 line2", new Vector3(5f, 0f, 60f), 96f, new Vector2(.85f, .44f)) })
            {
                Physics.Raycast(eye + Vector3.up * 40f, Vector3.down, out var g, 60f);
                go.transform.SetPositionAndRotation(g.point + Vector3.up * 1.8f, Quaternion.Euler(6f, yaw, 0f));
                var ray = cam.ViewportPointToRay(px);
                sb.AppendLine($"== {name}" + (Physics.Raycast(ray, out var ph, 60f) ? $" physics hit {ph.collider.name} at {ph.point:F2}" : ""));
                foreach (var (r, d) in renderers.Select(r => { bool hit = r.bounds.IntersectRay(ray, out float d); return (r, hit ? d : -1f); }).Where(x => x.Item2 >= 0 && x.Item2 < 25f).OrderBy(x => x.Item2).Take(8))
                {
                    var mesh = r.TryGetComponent<MeshFilter>(out var f) ? f.sharedMesh : null;
                    sb.AppendLine($"  {d:F1} m {Path(r.transform)} mesh {mesh?.name} v{mesh?.vertexCount} size {r.bounds.size:F2} mats {string.Join(",", r.sharedMaterials.Where(m => m).Select(m => m.name + (m.HasProperty("_BaseMap") && m.GetTexture("_BaseMap") ? "[tex]" : "[flat]")))} col {(r.GetComponent<Collider>() ? "y" : "n")}");
                }
            }
            Object.DestroyImmediate(go);
            Directory.CreateDirectory(MapPolishSurvey.Folder("inspect"));
            File.WriteAllText(System.IO.Path.Combine(MapPolishSurvey.Folder("inspect"), "pixels.txt"), sb.ToString());
        }

        [Test, Explicit]
        public void InspectTreeTrunks()
        {
            var scene = EditorSceneManager.OpenScene("Assets/_Project/Scenes/DetroitNeighborhood.unity", OpenSceneMode.Single);
            var sb = new StringBuilder();
            var folder = MapPolishSurvey.Folder("trees"); Directory.CreateDirectory(folder);
            var trees = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<MeshRenderer>()).Where(r => r.enabled && r.TryGetComponent<MeshFilter>(out var f) && f.sharedMesh && f.sharedMesh.name.StartsWith("DHB_Tree")).ToArray();
            foreach (var g in trees.GroupBy(r => r.GetComponent<MeshFilter>().sharedMesh))
            {
                var mesh = g.Key; var uv = mesh.uv; var v = mesh.vertices;
                sb.AppendLine($"== {mesh.name}: {g.Count()} in scene, {mesh.vertexCount} verts, {mesh.subMeshCount} submeshes, scale {g.First().transform.lossyScale:F2}, mats {string.Join(",", g.First().sharedMaterials.Select(m => m ? m.name : "-"))}");
                for (int i = 0; i < mesh.subMeshCount; i++)
                {
                    var idx = mesh.GetTriangles(i).Distinct().ToArray();
                    var b = new Bounds(v[idx[0]], Vector3.zero); foreach (var k in idx) b.Encapsulate(v[k]);
                    float u0 = idx.Min(k => uv[k].x), u1 = idx.Max(k => uv[k].x), w0 = idx.Min(k => uv[k].y), w1 = idx.Max(k => uv[k].y);
                    sb.AppendLine($"   sub {i}: {idx.Length} verts, {mesh.GetTriangles(i).Length / 3} tris, local bounds {b.size:F2} at {b.center:F2}, uv {u0:F2}..{u1:F2} x {w0:F2}..{w1:F2}");
                }
            }
            // A close-up of one trunk of each kind, lit.
            var go = new GameObject("Tree camera"); var cam = go.AddComponent<Camera>(); cam.enabled = false; cam.allowHDR = true; cam.fieldOfView = 50f; cam.nearClipPlane = .05f;
            go.AddComponent<UniversalAdditionalCameraData>().renderPostProcessing = true;
            var work = new GameObject("Work light").AddComponent<Light>(); work.type = LightType.Directional; work.intensity = 1.4f; work.shadows = LightShadows.Soft; work.transform.rotation = Quaternion.Euler(35f, 140f, 0f);
            var rt = new RenderTexture(960, 540, 24) { antiAliasing = 4 }; var tex = new Texture2D(960, 540, TextureFormat.RGB24, false);
            foreach (var g in trees.GroupBy(r => r.GetComponent<MeshFilter>().sharedMesh))
            {
                var r = g.First(); var p = r.transform.position;
                go.transform.position = p + new Vector3(2.2f, 1.6f, -2.2f); go.transform.LookAt(p + Vector3.up * 1.2f);
                cam.targetTexture = rt; cam.Render(); cam.Render();
                RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, 960, 540), 0, 0); tex.Apply(); RenderTexture.active = null;
                File.WriteAllBytes(System.IO.Path.Combine(folder, g.Key.name + ".png"), tex.EncodeToPNG());
            }
            cam.targetTexture = null; Object.DestroyImmediate(go); Object.DestroyImmediate(work.gameObject);
            File.WriteAllText(System.IO.Path.Combine(folder, "trees.txt"), sb.ToString());
        }

        [Test, Explicit]
        public void ListHouseGlass()
        {
            var scene = EditorSceneManager.OpenScene("Assets/_Project/Scenes/DetroitNeighborhood.unity", OpenSceneMode.Single);
            var sb = new StringBuilder();
            var lots = scene.GetRootGameObjects().First(g => g.name.StartsWith("Detroit Neighborhood")).transform.Find("02 Modular Detroit lots");
            var rows = new System.Collections.Generic.Dictionary<string, int>();
            foreach (var r in lots.GetComponentsInChildren<MeshRenderer>(true))
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (!mats[i] || !mats[i].name.StartsWith("Glass")) continue;
                    var mesh = r.TryGetComponent<MeshFilter>(out var f) ? f.sharedMesh : null;
                    string lod = r.transform.name;
                    string key = $"{mats[i].name} | mesh {mesh?.name} | go {lod} | parent {r.transform.parent?.name} | y {(r.bounds.center.y > 3.8f ? "upper" : "ground")} | slot {i}/{mats.Length} | lodgroup {(r.GetComponentInParent<LODGroup>() ? "y" : "n")}";
                    rows[key] = rows.TryGetValue(key, out var n) ? n + 1 : 1;
                }
            }
            foreach (var kv in rows.OrderByDescending(k => k.Value).Take(60)) sb.AppendLine($"{kv.Value,4} x {kv.Key}");
            Directory.CreateDirectory(MapPolishSurvey.Folder("inspect"));
            File.WriteAllText(System.IO.Path.Combine(MapPolishSurvey.Folder("inspect"), "glass.txt"), sb.ToString());
        }

        static string Path(Transform t) { var s = t.name; for (var p = t.parent; p; p = p.parent) s = p.name + "/" + s; return s; }

        static void Shoot(string folder, string name, Transform target)
        {
            var rs = target.GetComponentsInChildren<Renderer>().Where(r => r.enabled).ToArray();
            var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
            float size = Mathf.Clamp(b.extents.magnitude, 1f, 25f);
            var go = new GameObject("Inspect camera");
            var cam = go.AddComponent<Camera>(); cam.enabled = false; cam.allowHDR = true; cam.fieldOfView = 55f; cam.nearClipPlane = .05f; cam.farClipPlane = 400f;
            go.AddComponent<UniversalAdditionalCameraData>().renderPostProcessing = true;
            Vector3 dir = new Vector3(1f, .45f, -1.2f).normalized;
            go.transform.position = b.center + dir * size * 2.1f; go.transform.LookAt(b.center);
            var work = new GameObject("Work light").AddComponent<Light>(); work.type = LightType.Directional; work.shadows = LightShadows.Soft;
            work.transform.rotation = Quaternion.LookRotation(-dir + Vector3.down * .6f);
            var rt = new RenderTexture(960, 540, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            var tex = new Texture2D(960, 540, TextureFormat.RGB24, false);
            try
            {
                foreach (var lit in new[] { true, false })
                {
                    work.intensity = lit ? 1.6f : 0f;
                    cam.targetTexture = rt; cam.Render(); cam.Render();
                    var prev = RenderTexture.active; RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, 960, 540), 0, 0); tex.Apply(); RenderTexture.active = prev;
                    File.WriteAllBytes(System.IO.Path.Combine(folder, (lit ? "lit_" : "night_") + new string(name.Where(char.IsLetterOrDigit).ToArray()) + ".png"), tex.EncodeToPNG());
                }
            }
            finally { cam.targetTexture = null; Object.DestroyImmediate(go); Object.DestroyImmediate(work.gameObject); rt.Release(); Object.DestroyImmediate(rt); Object.DestroyImmediate(tex); }
        }
    }
}
#endif
