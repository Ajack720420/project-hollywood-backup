#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectHollywood.Editor
{
    // What a part of DetroitNeighborhood actually renders: every visible renderer in a box with its materials (shader,
    // base map, tiling, colour) and the surfaces it covers, plus coplanar same-facing faces from different renderers that
    // overlap (z-fighting). Batch:
    //   SURVEY_BOXES="label:cx,cy,cz,sx,sy,sz;label2:..." Unity -batchmode -executeMethod ProjectHollywood.Editor.SceneSurfaceSurvey.Run -quit
    // Output: Recordings/SurfaceSurvey/<label>.txt
    public static class SceneSurfaceSurvey
    {
        public static void Run()
        {
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/DetroitNeighborhood.unity", OpenSceneMode.Single);
            string spec = Environment.GetEnvironmentVariable("SURVEY_BOXES") ?? "house05:-33,2,-23,14,6,14";
            Directory.CreateDirectory("Recordings/SurfaceSurvey");
            foreach (var item in spec.Split(';').Where(s => s.Contains(':')))
            {
                var parts = item.Split(':'); var n = parts[1].Split(',').Select(v => float.Parse(v, CultureInfo.InvariantCulture)).ToArray();
                var box = new Bounds(new Vector3(n[0], n[1], n[2]), new Vector3(n[3], n[4], n[5]));
                File.WriteAllText($"Recordings/SurfaceSurvey/{parts[0]}.txt", Survey(box));
                Debug.Log($"[SurfaceSurvey] {parts[0]} written");
            }
        }

        static string PathOf(Transform t, int depth = 4) { string p = t.name; for (int i = 0; i < depth && t.parent; i++) { t = t.parent; p = t.name + "/" + p; } return p; }

        static string Describe(Material m)
        {
            if (!m) return "(none)";
            var tex = m.HasProperty("_BaseMap") ? m.GetTexture("_BaseMap") : m.HasProperty("_MainTex") ? m.GetTexture("_MainTex") : null;
            var col = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : m.HasProperty("_Color") ? m.color : Color.white;
            var scale = m.HasProperty("_BaseMap") ? m.GetTextureScale("_BaseMap") : Vector2.one;
            var bump = m.HasProperty("_BumpMap") ? m.GetTexture("_BumpMap") : null;
            float bumpScale = m.HasProperty("_BumpScale") ? m.GetFloat("_BumpScale") : 0f;
            return $"{m.name} [{(m.shader ? m.shader.name : "-")}] map={(tex ? tex.name + " " + tex.width + "px" : "NONE")} tile={scale.x:0.##}x{scale.y:0.##} col=#{ColorUtility.ToHtmlStringRGB(col)} normal={(bump ? bump.name : "none")}@{bumpScale:0.##}";
        }

        static string Survey(Bounds box)
        {
            var sb = new StringBuilder($"Survey of {box.center} size {box.size}\n\n");
            var renderers = UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude)
                .Where(r => r.enabled && !r.forceRenderingOff && r.shadowCastingMode != ShadowCastingMode.ShadowsOnly && r.bounds.Intersects(box) && (r is MeshRenderer))
                .ToList();
            // Largest first: walls and floors before props.
            float Area(Renderer r) { var s = r.bounds.size; return Mathf.Max(s.x * s.y, Mathf.Max(s.x * s.z, s.y * s.z)); }
            var byMaterial = new Dictionary<string, (int count, float area, List<string> examples)>();
            foreach (var r in renderers.OrderByDescending(Area))
            {
                foreach (var m in r.sharedMaterials)
                {
                    string key = Describe(m);
                    byMaterial.TryGetValue(key, out var v); v.examples ??= new List<string>();
                    if (v.examples.Count < 3) v.examples.Add(PathOf(r.transform) + " " + r.bounds.size.ToString("F1"));
                    byMaterial[key] = (v.count + 1, v.area + Area(r), v.examples);
                }
            }
            sb.AppendLine($"== {renderers.Count} visible mesh renderers; materials by covered area ==");
            foreach (var kv in byMaterial.OrderByDescending(k => k.Value.area).Take(45))
            {
                sb.AppendLine($"{kv.Value.area,8:0.0} m2  x{kv.Value.count,-3} {kv.Key}");
                foreach (var e in kv.Value.examples) sb.AppendLine("              " + e);
            }

            // Coplanar overlapping faces facing the same way from different renderers (z-fighting).
            sb.AppendLine("\n== coplanar same-facing overlaps (z-fighting candidates), largest first ==");
            var planes = new Dictionary<(int, int, int, int), List<(Renderer r, Bounds b, float area, int sub)>>();
            int unreadable = 0;
            foreach (var r in renderers)
            {
                var mf = r.GetComponent<MeshFilter>(); var mesh = mf ? mf.sharedMesh : null; if (!mesh) continue;
                if (!mesh.isReadable) { unreadable++; continue; }
                var v = mesh.vertices; var m = r.transform.localToWorldMatrix;
                for (int sub = 0; sub < mesh.subMeshCount; sub++)
                {
                var tris = mesh.GetTriangles(sub);
                for (int i = 0; i < tris.Length; i += 3)
                {
                    Vector3 a = m.MultiplyPoint3x4(v[tris[i]]), b = m.MultiplyPoint3x4(v[tris[i + 1]]), c = m.MultiplyPoint3x4(v[tris[i + 2]]);
                    Vector3 cross = Vector3.Cross(b - a, c - a); float area = cross.magnitude * .5f; if (area < .02f) continue;
                    Vector3 normal = cross.normalized; float d = Vector3.Dot(normal, a);
                    var key = (Mathf.RoundToInt(normal.x * 50), Mathf.RoundToInt(normal.y * 50), Mathf.RoundToInt(normal.z * 50), Mathf.RoundToInt(d * 250));   // 4 mm planes
                    var tb = new Bounds(a, Vector3.zero); tb.Encapsulate(b); tb.Encapsulate(c);
                    if (!box.Intersects(tb)) continue;
                    if (!planes.TryGetValue(key, out var list)) planes[key] = list = new List<(Renderer, Bounds, float, int)>();
                    list.Add((r, tb, area, sub));
                }
                }
            }
            var found = new Dictionary<(Renderer, Renderer), float>();
            var inner = new Dictionary<(Renderer, int, int), float>();   // same renderer, two submeshes
            var order = new Dictionary<Renderer, int>(); for (int i = 0; i < renderers.Count; i++) order[renderers[i]] = i;
            foreach (var list in planes.Values)
            {
                if (list.Select(x => (x.r, x.sub)).Distinct().Count() < 2) continue;
                for (int i = 0; i < list.Count; i++)
                    for (int j = i + 1; j < list.Count; j++)
                    {
                        if (list[i].r == list[j].r && list[i].sub == list[j].sub) continue;
                        var bi = list[i].b; var bj = list[j].b; bi.Expand(.002f); bj.Expand(.002f);
                        if (!bi.Intersects(bj)) continue;
                        Vector3 lo = Vector3.Max(bi.min, bj.min), hi = Vector3.Min(bi.max, bj.max), s = hi - lo;
                        float overlap = Mathf.Max(s.x * s.y, Mathf.Max(s.x * s.z, s.y * s.z));
                        if (list[i].r == list[j].r)
                        {
                            var ik = (list[i].r, Mathf.Min(list[i].sub, list[j].sub), Mathf.Max(list[i].sub, list[j].sub));
                            inner.TryGetValue(ik, out float isum); inner[ik] = isum + overlap; continue;
                        }
                        var pair = order[list[i].r] < order[list[j].r] ? (list[i].r, list[j].r) : (list[j].r, list[i].r);
                        found.TryGetValue(pair, out float sum); found[pair] = sum + overlap;
                    }
            }
            foreach (var kv in found.OrderByDescending(k => k.Value).Take(40))
                sb.AppendLine($"{kv.Value,7:0.00} m2  {PathOf(kv.Key.Item1.transform)} [{kv.Key.Item1.sharedMaterial?.name}]\n            vs {PathOf(kv.Key.Item2.transform)} [{kv.Key.Item2.sharedMaterial?.name}]");
            sb.AppendLine("\n== coplanar overlaps between two materials of one renderer ==");
            foreach (var kv in inner.OrderByDescending(k => k.Value).Take(30))
            {
                var mats = kv.Key.Item1.sharedMaterials;
                string Mat(int i) => i < mats.Length && mats[i] ? mats[i].name : "?";
                sb.AppendLine($"{kv.Value,7:0.00} m2  {PathOf(kv.Key.Item1.transform)}  [{Mat(kv.Key.Item2)}] vs [{Mat(kv.Key.Item3)}]");
            }
            sb.AppendLine($"({unreadable} renderers had unreadable meshes and were not checked for overlaps)");
            return sb.ToString();
        }
    }
}
#endif
