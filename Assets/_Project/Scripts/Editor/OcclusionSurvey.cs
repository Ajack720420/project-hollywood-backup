#if UNITY_EDITOR
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectHollywood.Editor
{
    // Batch tool: why a view still draws what's behind walls. Around a spot (OCCLUSION_SURVEY_AT="x,y,z", default the
    // family home view), every renderer within 10 m with its occlusion role, size and materials; then the scene's occluder
    // totals by root group, the moon's angle, and how many shadow casters sit beyond 60 m of that spot.
    //   Unity -batchmode -executeMethod ProjectHollywood.Editor.OcclusionSurvey.Run -quit
    // Output: Recordings/Perf_2026-10-23/occlusion_survey.txt
    public static class OcclusionSurvey
    {
        public static void Run()
        {
            var scene = EditorSceneManager.OpenScene("Assets/_Project/Scenes/DetroitNeighborhood.unity", OpenSceneMode.Single);
            var at = new Vector3(-32.2f, 1.7f, -24.9f);
            var env = System.Environment.GetEnvironmentVariable("OCCLUSION_SURVEY_AT");
            if (!string.IsNullOrEmpty(env))
            {
                var p = env.Split(',').Select(float.Parse).ToArray();
                at = new Vector3(p[0], p[1], p[2]);
            }
            var sb = new StringBuilder();
            var renderers = Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude).Where(r => r.enabled).ToArray();
            string Role(GameObject go)
            {
                var f = GameObjectUtility.GetStaticEditorFlags(go);
                return (f & StaticEditorFlags.OccluderStatic) != 0 ? "OCCLUDER" : (f & StaticEditorFlags.OccludeeStatic) != 0 ? "occludee" : "dynamic";
            }
            sb.AppendLine($"occlusion data baked: {StaticOcclusionCulling.umbraDataSize} bytes; smallest occluder {StaticOcclusionCulling.smallestOccluder} m, smallest hole {StaticOcclusionCulling.smallestHole} m");
            sb.AppendLine($"\nrenderers within 10 m of {at}, biggest first:");
            foreach (var r in renderers.Where(r => r.bounds.SqrDistance(at) < 100f).OrderByDescending(r => r.bounds.size.sqrMagnitude).Take(60))
            {
                var s = r.bounds.size;
                string mats = string.Join(", ", r.sharedMaterials.Select(m => m ? $"{m.name}({m.renderQueue})" : "null"));
                var t = r.transform; string path = t.name; for (int i = 0; i < 3 && t.parent; i++) { t = t.parent; path = t.name + "/" + path; }
                sb.AppendLine($"  {Role(r.gameObject),-8} {s.x,5:0.0}x{s.y,4:0.0}x{s.z,5:0.0}  {path}  [{mats}]");
            }
            sb.AppendLine("\noccluders by root group (occluders / renderers):");
            foreach (var g in renderers.GroupBy(r => r.transform.root.name).OrderByDescending(g => g.Count()).Take(30))
                sb.AppendLine($"  {g.Count(r => Role(r.gameObject) == "OCCLUDER"),5} / {g.Count(),5}  {g.Key}");
            int seeThroughBig = renderers.Count(r => r.bounds.size.magnitude > 4f && r.sharedMaterials.Any(m => m && m.renderQueue >= 2450) && r.sharedMaterials.Any(m => m && m.renderQueue < 2450));
            sb.AppendLine($"\nbig renderers (over 4 m) that mix solid and see-through materials (never occluders): {seeThroughBig}");
            foreach (var r in renderers.Where(r => r.bounds.size.magnitude > 4f && r.sharedMaterials.Any(m => m && m.renderQueue >= 2450) && r.sharedMaterials.Any(m => m && m.renderQueue < 2450)).Take(15))
                sb.AppendLine($"    {r.name} ({r.bounds.size.x:0}x{r.bounds.size.y:0}x{r.bounds.size.z:0}) [{string.Join(", ", r.sharedMaterials.Select(m => m ? $"{m.name}({m.renderQueue})" : "null"))}]");
            var moon = Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude).FirstOrDefault(l => l.type == LightType.Directional);
            if (moon)
            {
                float elevation = Mathf.Asin(Mathf.Clamp(-moon.transform.forward.y, -1f, 1f)) * Mathf.Rad2Deg;
                sb.AppendLine($"\nmoon '{moon.name}': elevation {elevation:0.0} deg, shadows {moon.shadows}, layer shadow cull distances set: {moon.layerShadowCullDistances != null && moon.layerShadowCullDistances.Any(d => d > 0)}");
            }
            var casters = renderers.Where(r => r.shadowCastingMode != ShadowCastingMode.Off).ToArray();
            foreach (float d in new[] { 32f, 60f, 100f, 150f })
                sb.AppendLine($"  shadow casters beyond {d:0} m of the spot: {casters.Count(r => r.bounds.SqrDistance(at) > d * d)} of {casters.Length}; tallest of them {casters.Where(r => r.bounds.SqrDistance(at) > d * d).Select(r => r.bounds.size.y).DefaultIfEmpty(0).Max():0} m");
            // Triangle density per view at 1600x900, 60 degrees: triangles a renderer has against the pixels its bounds
            // cover. Far above one per pixel is detail nobody can see that the GPU still pays for (LOD candidates).
            sb.AppendLine();
            sb.AppendLine("triangle density by view (frustum and far clip only, no occlusion):");
            // Renderers in LOD groups count only when their group picks their LOD from this view (Medium's LOD bias).
            var lodOf = new System.Collections.Generic.Dictionary<Renderer, (LODGroup group, int index)>();
            var groups = Object.FindObjectsByType<LODGroup>(FindObjectsInactive.Exclude).Where(g => g.enabled).ToArray();
            foreach (var g in groups) { var lods = g.GetLODs(); for (int i = 0; i < lods.Length; i++) foreach (var r in lods[i].renderers) if (r) lodOf[r] = (g, i); }
            const float lodBias = .7f;   // the Medium quality level's
            int Picked(LODGroup g, Vector3 eye)
            {
                var world = g.transform.TransformPoint(g.localReferencePoint);
                float size = g.size * Mathf.Max(Mathf.Abs(g.transform.lossyScale.x), Mathf.Max(Mathf.Abs(g.transform.lossyScale.y), Mathf.Abs(g.transform.lossyScale.z)));
                float rel = size / (2f * Mathf.Max(.01f, Vector3.Distance(eye, world)) * Mathf.Tan(30f * Mathf.Deg2Rad)) * lodBias;
                var lods = g.GetLODs();
                for (int i = 0; i < lods.Length; i++) if (rel >= lods[i].screenRelativeTransitionHeight) return i;
                return -1;
            }
            var camGo = new GameObject("Density camera"); var cam = camGo.AddComponent<Camera>(); cam.enabled = false; cam.fieldOfView = 60f; cam.aspect = 16f / 9f; cam.nearClipPlane = .05f;
            float focal = 450f / Mathf.Tan(30f * Mathf.Deg2Rad);   // pixels per unit at distance 1 for 900 px tall
            var meshTotals = new System.Collections.Generic.Dictionary<string, (long excess, int n, float dist)>();
            foreach (var (name, eye, yaw, pitch, far) in new[]
                     {
                         ("street", new Vector3(-24f, 1.7f, -2.5f), 90f, 4f, 120f), ("front yard", new Vector3(0f, 1.7f, -14f), 0f, 3f, 120f),
                         ("estate drive", new Vector3(14f, 1.8f, 55f), 340f, 0f, 120f), ("family home", new Vector3(-32.2f, 1.7f, -24.9f), 90f, 0f, 320f),
                     })
            {
                cam.farClipPlane = far; camGo.transform.SetPositionAndRotation(eye, Quaternion.Euler(pitch, yaw, 0f));
                var planes = GeometryUtility.CalculateFrustumPlanes(cam);
                long total = 0, over1 = 0, over4 = 0, excess = 0;
                foreach (var r in renderers)
                {
                    if (!GeometryUtility.TestPlanesAABB(planes, r.bounds)) continue;
                    bool inGroup = lodOf.TryGetValue(r, out var gl);
                    if (inGroup && Picked(gl.group, eye) != gl.index) continue;
                    var f = r.GetComponent<MeshFilter>(); var mesh = f ? f.sharedMesh : null; if (!mesh) continue;
                    long tris = 0; for (int i = 0; i < mesh.subMeshCount; i++) tris += (long)mesh.GetIndexCount(i) / 3;
                    float d = Mathf.Max(1f, Vector3.Distance(eye, r.bounds.center));
                    float radius = r.bounds.extents.magnitude * focal / d;
                    float area = Mathf.Max(1f, Mathf.PI * radius * radius * .5f);   // a box covers about half its bounding circle
                    total += tris;
                    if (tris > area) { over1 += tris; excess += tris - (long)area; }
                    if (tris > area * 4) over4 += tris;
                    if (tris > area)
                    {
                        string key = (inGroup ? "[LOD" + gl.index + "] " : "[no LOD] ") + mesh.name;
                        meshTotals.TryGetValue(key, out var m);
                        meshTotals[key] = (m.excess + tris - (long)area, m.n + 1, m.dist + d);
                    }
                }
                sb.AppendLine($"  {name}: {total / 1000}k triangles in view; {over1 / 1000}k on renderers with more than one per pixel ({over4 / 1000}k over four); {excess / 1000}k beyond one per pixel");
            }
            Object.DestroyImmediate(camGo);
            sb.AppendLine("  meshes with the most triangles beyond one per pixel, summed over those views (instances, mean distance):");
            foreach (var kv in meshTotals.OrderByDescending(k => k.Value.excess).Take(25))
                sb.AppendLine($"    {kv.Value.excess / 1000,6}k  {kv.Value.n,4}x  {kv.Value.dist / kv.Value.n,5:0} m  {kv.Key}");
            var path2 = Path.GetFullPath(Path.Combine(Application.dataPath, "../Recordings/Perf_2026-10-23/occlusion_survey.txt"));
            Directory.CreateDirectory(Path.GetDirectoryName(path2));
            File.WriteAllText(path2, sb.ToString());
            Debug.Log("[OcclusionSurvey]\n" + sb);
        }
    }
}
#endif
