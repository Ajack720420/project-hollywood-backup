#if UNITY_EDITOR
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProjectHollywood.Editor.Expansion
{
    // Read-only: lists renderers (mesh, material, bounds) inside a few boxes the interior pass needs facts about,
    // plus what an upward ray finds over the mansion lower level.
    public static class LevelInteriorProbe
    {
        const string Out = "Recordings/LevelPolish_2026-10-20/interior_probe.txt";

        static readonly (string name, Bounds box)[] Boxes =
        {
            ("seen from the bath doorway", new Bounds(new Vector3(10f, 5f, 110f), new Vector3(16f, 6f, 18f))),
            ("restaurant cabinet", new Bounds(new Vector3(76.4f, 1.1f, 16.9f), new Vector3(2f, 2.4f, 2f))),
        };

        // One Unity launch: interior pass, review shots, then this probe.
        public static void PassShootAndProbe()
        {
            LevelInteriorPass.ApplyAndShoot();
            Run();
        }

        // One Unity launch for the final round: apply + nav bake + validation + after shots, before shots, probe.
        public static void VerifyAll()
        {
            LevelInteriorPass.ApplyAndVerify();
            LevelInteriorPass.BeforeCloseups();
            Run();
        }

        // Flat-lit sliced plans of the mansion floors (furniture density at a glance), plus what the upstairs-bath
        // survey camera actually sees through its doorway.
        public static void PlansAndBathRay()
        {
            EditorSceneManager.OpenScene(ExpansionBuilder.ScenePath, OpenSceneMode.Single);
            Physics.SyncTransforms();
            Directory.CreateDirectory("Recordings/LevelPolish_2026-10-20/plans");
            const string dir = "../../../Recordings/LevelPolish_2026-10-20/plans/";
            ExpansionCapture.Plan(dir + "mansion_main_floor.png", new Vector2(-32, 55), new Vector2(42, 128), 2.6f, -.2f, 14, true, 5);
            ExpansionCapture.Plan(dir + "mansion_upstairs.png", new Vector2(-10, 70), new Vector2(26, 100), 7.6f, 5.0f, 24, true, 5);
            ExpansionCapture.Plan(dir + "mansion_lower_level.png", new Vector2(-1, 72), new Vector2(20, 93), -3.6f, -6.4f, 30, true, 5);
            var sb = new StringBuilder();
            var eye = new Vector3(14, 6.8f, 91); var dir0 = new Vector3(-.26f, 0, .97f).normalized;
            var renderers = Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None).Where(r => r.enabled && r.gameObject.activeInHierarchy).ToList();
            foreach (float dy in new[] { -.8f, -.6f, -.4f, -.2f, 0f })
                foreach (float yaw in new[] { -6f, -3f, 0f, 3f })
                {
                    var d = Quaternion.Euler(0, yaw, 0) * (dir0 + Vector3.up * dy * .5f).normalized;
                    var ray = new Ray(eye, d);
                    var hits = renderers.Select(r => (r, ok: r.bounds.IntersectRay(ray, out float t), t)).Where(x => x.ok && x.t > .3f && x.r.bounds.size.magnitude < 8).OrderBy(x => x.t).Take(3);
                    sb.AppendLine($"dy {dy:F1} yaw {yaw:F0}: " + string.Join(" ; ", hits.Select(h => $"{Path(h.r.transform)} [{h.r.sharedMaterial?.name}] t={h.t:F1} c={h.r.bounds.center:F1}")));
                }
            File.WriteAllText("Recordings/LevelPolish_2026-10-20/bath_ray.txt", sb.ToString());
        }

        // Roof check: from above, downward-facing ceilings are culled, so anything roofless shows its floor/wall tops.
        public static void RoofView()
        {
            EditorSceneManager.OpenScene(ExpansionBuilder.ScenePath, OpenSceneMode.Single);
            Directory.CreateDirectory("Recordings/LevelPolish_2026-10-20/plans");
            const string dir = "../../../Recordings/LevelPolish_2026-10-20/plans/";
            ExpansionCapture.Plan(dir + "mansion_from_above.png", new Vector2(-32, 55), new Vector2(42, 128), 60f, -1f, 14, true, 5);
            ExpansionCapture.View(dir + "bath_doorway_view.png", new Vector3(14, 6.8f, 91), new Vector3(11, 4.5f, 101), 75, 1280, 720, 200);
            ExpansionCapture.View(dir + "dining_wing_from_balcony_height.png", new Vector3(14, 9.5f, 93), new Vector3(10, 3f, 104), 75, 1280, 720, 200);
        }

        // Main-floor redesign partitions: the gap between each wall top and whatever is above it (collider or mesh).
        public static void PartitionGaps()
        {
            var scene = EditorSceneManager.OpenScene(ExpansionBuilder.ScenePath, OpenSceneMode.Single);
            Physics.SyncTransforms();
            var sb = new StringBuilder();
            var renderers = Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None).Where(r => r.enabled && r.gameObject.activeInHierarchy).ToList();
            var walls = renderers.Where(r => r.name == "Plaster wall" || r.name.Contains("Plaster h")).ToList();
            foreach (var w in walls.OrderBy(w => w.bounds.center.z))
            {
                var b = w.bounds; var top = new Vector3(b.center.x, b.max.y + .02f, b.center.z);
                string col = Physics.Raycast(top, Vector3.up, out var h, 20, ~0, QueryTriggerInteraction.Ignore) ? $"{h.collider.name} @ {h.point.y:F2}" : "none";
                var above = renderers.Where(r => r != w && r.bounds.min.y > b.max.y - .05f && r.bounds.min.y < b.max.y + 12 &&
                                                 r.bounds.min.x < b.center.x && r.bounds.max.x > b.center.x && r.bounds.min.z < b.center.z && r.bounds.max.z > b.center.z)
                                     .OrderBy(r => r.bounds.min.y).FirstOrDefault();
                sb.AppendLine($"{Path(w.transform)} | top {b.max.y:F2} size {b.size:F2} c {b.center:F1} | collider above: {col} | mesh above: {(above ? Path(above.transform) + " @ " + above.bounds.min.y.ToString("F2") : "none")}");
            }
            File.WriteAllText("Recordings/LevelPolish_2026-10-20/partition_gaps.txt", sb.ToString());
            Directory.CreateDirectory("Recordings/LevelPolish_2026-10-20/plans");
            ExpansionCapture.View("../../../Recordings/LevelPolish_2026-10-20/plans/dining_partitions_up.png", new Vector3(8, 1.6f, 98), new Vector3(10, 5.5f, 104), 80, 1280, 720, 200);
            ExpansionCapture.View("../../../Recordings/LevelPolish_2026-10-20/plans/dining_partitions_level.png", new Vector3(13, 1.7f, 95), new Vector3(9, 2.6f, 108), 75, 1280, 720, 200);
        }

        public static void VerifyAndBefore()
        {
            LevelInteriorPass.ApplyAndVerify();
            LevelInteriorPass.BeforeCloseups();
        }

        public static void CourtyardCheck()
        {
            EditorSceneManager.OpenScene(ExpansionBuilder.ScenePath, OpenSceneMode.Single);
            Physics.SyncTransforms();
            var sb = new StringBuilder();
            for (float z = 89; z <= 107; z += 2)
            {
                var row = new StringBuilder($"z {z,5:F0}: ");
                for (float x = 4; x <= 20; x += 2)
                    row.Append(Physics.Raycast(new Vector3(x, 30, z), Vector3.down, out var h, 40, ~0, QueryTriggerInteraction.Ignore) ? $"{h.point.y,6:F1}" : "   ---");
                sb.AppendLine(row.ToString());
            }
            sb.AppendLine("x from 4 to 20 step 2; value = first collider top from above");
            File.WriteAllText("Recordings/LevelPolish_2026-10-20/courtyard_check.txt", sb.ToString());
            ExpansionCapture.View("../../../Recordings/LevelPolish_2026-10-20/plans/courtyard_from_above.png", new Vector3(20, 14, 88), new Vector3(12, 3, 100), 70, 1280, 720, 200);
        }

        // Which mesh is under given pixels of the bath doorway view (camera as in i13, 1280x720, fov 75).
        public static void PickBathPixels()
        {
            EditorSceneManager.OpenScene(ExpansionBuilder.ScenePath, OpenSceneMode.Single);
            var cam = new GameObject("pick").AddComponent<Camera>();
            cam.fieldOfView = 75; cam.aspect = 1280f / 720f; cam.transform.position = new Vector3(14, 6.8f, 91); cam.transform.LookAt(new Vector3(11, 4.5f, 101));
            var sb = new StringBuilder();
            var renderers = Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None).Where(r => r.enabled && r.gameObject.activeInHierarchy && r.TryGetComponent<MeshFilter>(out var mf0) && mf0.sharedMesh).ToList();
            foreach (var px in new[] { new Vector2(700, 265), new Vector2(660, 280), new Vector2(760, 270), new Vector2(720, 300), new Vector2(740, 150), new Vector2(700, 340) })
            {
                var ray = cam.ViewportPointToRay(new Vector3(px.x / 1280f, 1 - px.y / 720f, 0));
                float best = float.MaxValue; MeshRenderer hit = null; Vector3 normal = default;
                foreach (var r in renderers)
                {
                    if (!r.bounds.IntersectRay(ray, out float tb) || tb > best) continue;
                    var mesh = r.GetComponent<MeshFilter>().sharedMesh; var m = r.transform.localToWorldMatrix;
                    using var data = Mesh.AcquireReadOnlyMeshData(mesh); var md = data[0];
                    using var v = new Unity.Collections.NativeArray<Vector3>(md.vertexCount, Unity.Collections.Allocator.Temp); md.GetVertices(v);
                    for (int sub = 0; sub < md.subMeshCount; sub++)
                    {
                        using var idx = new Unity.Collections.NativeArray<int>(md.GetSubMesh(sub).indexCount, Unity.Collections.Allocator.Temp); md.GetIndices(idx, sub);
                        for (int i = 0; i + 2 < idx.Length; i += 3)
                        {
                            Vector3 a = m.MultiplyPoint3x4(v[idx[i]]), b = m.MultiplyPoint3x4(v[idx[i + 1]]), c = m.MultiplyPoint3x4(v[idx[i + 2]]);
                            var n = Vector3.Cross(b - a, c - a); if (Vector3.Dot(n, ray.direction) >= 0) continue; // back face: culled
                            if (Tri(ray, a, b, c, out float t) && t < best && t > .05f) { best = t; hit = r; normal = n.normalized; }
                        }
                    }
                }
                sb.AppendLine($"px {px}: {(hit ? Path(hit.transform) + " [" + string.Join(",", hit.sharedMaterials.Select(x => x ? x.name : "-")) + "]" : "nothing")} t={best:F2} at {ray.GetPoint(best):F2} normal {normal:F2}");
            }
            Object.DestroyImmediate(cam.gameObject);
            File.WriteAllText("Recordings/LevelPolish_2026-10-20/bath_pick.txt", sb.ToString());
        }

        static bool Tri(Ray r, Vector3 a, Vector3 b, Vector3 c, out float t)
        {
            t = 0; var e1 = b - a; var e2 = c - a; var p = Vector3.Cross(r.direction, e2); float det = Vector3.Dot(e1, p);
            if (Mathf.Abs(det) < 1e-8f) return false; float inv = 1 / det; var s = r.origin - a; float u = Vector3.Dot(s, p) * inv;
            if (u < 0 || u > 1) return false; var q = Vector3.Cross(s, e1); float w = Vector3.Dot(r.direction, q) * inv;
            if (w < 0 || u + w > 1) return false; t = Vector3.Dot(e2, q) * inv; return t > 0;
        }

        public static void ExteriorLooks()
        {
            EditorSceneManager.OpenScene(ExpansionBuilder.ScenePath, OpenSceneMode.Single);
            Directory.CreateDirectory("Recordings/LevelPolish_2026-10-20/plans");
            const string d = "../../../Recordings/LevelPolish_2026-10-20/plans/";
            var sb = new StringBuilder();
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None).Where(t => t.name == "Accessible doorway tread" || t.name == "Lamp head").OrderBy(t => t.name).ThenBy(t => t.position.x))
                sb.AppendLine($"{Path(t)} pos {t.position:F2} rot {t.eulerAngles:F0} scale {t.lossyScale:F2} renderer {(t.TryGetComponent<MeshRenderer>(out var r) && r.enabled)} collider {(t.GetComponent<Collider>() ? "y" : "n")}");
            File.WriteAllText("Recordings/LevelPolish_2026-10-20/exterior_items.txt", sb.ToString());
            Light torch = new GameObject("t").AddComponent<Light>(); torch.type = LightType.Spot; torch.spotAngle = 60; torch.range = 14; torch.intensity = 8;
            void Shot(string n, Vector3 from, Vector3 to) { torch.transform.position = from; torch.transform.LookAt(to); ExpansionCapture.View(d + n, from, to, 60, 1280, 720, 200); }
            Shot("tread_lot03.png", new Vector3(14.5f, 1.7f, 11.0f), new Vector3(11.8f, .5f, 14.8f));
            Shot("tread_lot05.png", new Vector3(-26.5f, 1.7f, -11.5f), new Vector3(-29.5f, .5f, -15f));
            Shot("lamp_head.png", new Vector3(6.5f, 4.2f, 8.5f), new Vector3(4f, 5f, 5.8f));
            Object.DestroyImmediate(torch.gameObject);
        }

        public static void StreetFurniture()
        {
            EditorSceneManager.OpenScene(ExpansionBuilder.ScenePath, OpenSceneMode.Single);
            var sb = new StringBuilder();
            foreach (var name in new[] { "Weathered park bench", "South landmark — neighborhood half court", "District wayfinding marker", "Wayfinding post" })
            {
                var all = Object.FindObjectsByType<Transform>(FindObjectsSortMode.None).Where(t => t.name == name).ToList();
                sb.AppendLine($"== {name} x{all.Count}: " + string.Join(" ", all.Select(t => t.position.ToString("F1"))));
                var first = all.OrderBy(t => t.position.x).FirstOrDefault(); if (!first) continue;
                sb.AppendLine($"   parent {Path(first.parent)} rot {first.eulerAngles:F0}");
                foreach (var r in first.GetComponentsInChildren<Renderer>(true))
                {
                    var f = r.GetComponent<MeshFilter>(); var m = r.sharedMaterial;
                    sb.AppendLine($"   {r.name} | {(f && f.sharedMesh ? f.sharedMesh.name + " v" + f.sharedMesh.vertexCount : r.GetType().Name)} | {(m ? m.name : "-")}{(m && m.HasProperty("_BaseMap") && m.GetTexture("_BaseMap") ? " [tex]" : "")} | c {r.bounds.center:F2} s {r.bounds.size:F2} | col {(r.GetComponent<Collider>() ? "y" : "n")} en {r.enabled}");
                }
            }
            File.WriteAllText("Recordings/LevelPolish_2026-10-20/street_furniture.txt", sb.ToString());
            const string d = "../../../Recordings/LevelPolish_2026-10-20/plans/";
            Light torch = new GameObject("t").AddComponent<Light>(); torch.type = LightType.Spot; torch.spotAngle = 70; torch.range = 16; torch.intensity = 7;
            void Shot(string n, Vector3 from, Vector3 to) { torch.transform.position = from; torch.transform.LookAt(to); ExpansionCapture.View(d + n, from, to, 60, 1280, 720, 200); }
            Shot("bench.png", new Vector3(-44.8f, 1.5f, 13.6f), new Vector3(-47f, .4f, 12f));
            Shot("half_court.png", new Vector3(27f, 4.5f, -38f), new Vector3(27f, 1f, -48f));
            var w = Object.FindObjectsByType<Transform>(FindObjectsSortMode.None).FirstOrDefault(t => t.name == "Wayfinding post");
            if (w) Shot("wayfinding_post.png", w.position + w.rotation * new Vector3(1.5f, 1.8f, 3f), w.position + Vector3.up * 1.8f);
            var dm = Object.FindObjectsByType<Transform>(FindObjectsSortMode.None).FirstOrDefault(t => t.name == "District wayfinding marker");
            if (dm) Shot("wayfinding_marker.png", dm.position + dm.rotation * new Vector3(1.2f, 1.6f, 2.6f), dm.position + Vector3.up * 1.2f);
            Object.DestroyImmediate(torch.gameObject);
        }

        public static void Run()
        {
            var scene = EditorSceneManager.OpenScene(ExpansionBuilder.ScenePath, OpenSceneMode.Single);
            Physics.SyncTransforms();
            var sb = new StringBuilder();
            var renderers = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<MeshRenderer>(true)).ToList();
            foreach (var (name, box) in Boxes)
            {
                sb.AppendLine($"== {name} {box.center} {box.size}");
                foreach (var r in renderers.Where(r => r.enabled && r.gameObject.activeInHierarchy && box.Intersects(r.bounds) && r.bounds.size.magnitude < 6)
                             .OrderBy(r => r.bounds.center.y))
                {
                    var f = r.GetComponent<MeshFilter>();
                    sb.AppendLine($"  {Path(r.transform)} | mesh {(f && f.sharedMesh ? f.sharedMesh.name : "-")} | {string.Join(",", r.sharedMaterials.Select(m => m ? m.name : "-"))} | c {r.bounds.center:F2} s {r.bounds.size:F2} | col {(r.GetComponent<Collider>() ? "y" : "n")}");
                }
            }
            sb.AppendLine("== upward rays over the lower level (from y -1)");
            for (float x = 1; x < 18.4f; x += 2)
                for (float z = 83.5f; z < 91; z += 2)
                {
                    var p = new Vector3(x, -5.5f, z);
                    string hit = Physics.Raycast(p, Vector3.up, out var h, 12, ~0, QueryTriggerInteraction.Ignore) ? $"{h.collider.name} @ {h.point.y:F2}" : "nothing";
                    sb.AppendLine($"  ({x:F1},{z:F1}) -> {hit}");
                }
            File.WriteAllText(Out, sb.ToString());
        }

        static string Path(Transform t)
        {
            var s = t.name;
            for (var p = t.parent; p && p.parent; p = p.parent) s = p.name + "/" + s;
            return s.Length > 160 ? "…" + s.Substring(s.Length - 160) : s;
        }
    }
}
#endif
