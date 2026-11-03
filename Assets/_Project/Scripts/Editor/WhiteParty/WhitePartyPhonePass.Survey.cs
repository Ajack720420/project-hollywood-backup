#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor.WhiteParty
{
    // Where the White Party's triangles and draws sit, by root and per probe view. Batch: -executeMethod ...WhitePartyPhonePass.Survey
    public static partial class WhitePartyPhonePass
    {
        public static void Survey()
        {
            Directory.CreateDirectory(Output);
            var scene = EditorSceneManager.OpenScene(WhitePartyBuilder.ScenePath, OpenSceneMode.Single);
            var sb = new StringBuilder();
            sb.AppendLine($"== survey {DateTime.Now:yyyy-MM-dd HH:mm}");
            var all = Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None)
                .Where(r => r.enabled && r.gameObject.activeInHierarchy && r.TryGetComponent<MeshFilter>(out var f) && f.sharedMesh).ToList();
            long Tris(MeshRenderer r) { var m = r.GetComponent<MeshFilter>().sharedMesh; long t = 0; for (int s = 0; s < m.subMeshCount; s++) t += m.GetIndexCount(s) / 3; return t; }
            int Draws(MeshRenderer r) => Mathf.Min(r.sharedMaterials.Length, r.GetComponent<MeshFilter>().sharedMesh.subMeshCount);
            float Span(MeshRenderer r) { var s = r.bounds.size; return Mathf.Max(s.x, s.z); }
            sb.AppendLine($"all: {all.Count} renderers, {all.Sum(Draws)} draws, {all.Sum(Tris) / 1000}k tris; LODGroups {Object.FindObjectsByType<LODGroup>(FindObjectsSortMode.None).Length}");
            sb.AppendLine("root | renderers | draws | tris k | casters (tris k) | span>48m renderers (tris k) | span>100m (tris k)");
            foreach (var g in all.GroupBy(r => r.transform.root.name).OrderByDescending(g => g.Sum(Tris)))
            {
                var c = g.Where(r => r.shadowCastingMode != ShadowCastingMode.Off).ToList();
                var wide = g.Where(r => Span(r) > 48).ToList(); var huge = g.Where(r => Span(r) > 100).ToList();
                sb.AppendLine($"{g.Key} | {g.Count()} | {g.Sum(Draws)} | {g.Sum(Tris) / 1000} | {c.Count} ({c.Sum(Tris) / 1000}) | {wide.Count} ({wide.Sum(Tris) / 1000}) | {huge.Count} ({huge.Sum(Tris) / 1000})");
                // Second level under the heavy roots.
                if (g.Sum(Tris) > 150000)
                    foreach (var h in g.GroupBy(r => Second(r.transform)).OrderByDescending(h => h.Sum(Tris)).Take(14))
                        sb.AppendLine($"      {h.Key} | {h.Count()} | {h.Sum(Draws)} | {h.Sum(Tris) / 1000}k | max span {h.Max(Span):0} m");
            }
            sb.AppendLine("top 60 renderers by tris: tris | span m | size | cast | flags | path | material");
            foreach (var r in all.OrderByDescending(Tris).Take(60))
                sb.AppendLine($"{Tris(r)} | {Span(r):0} | {r.bounds.size.ToString("0")} | {r.shadowCastingMode} | {GameObjectUtility.GetStaticEditorFlags(r.gameObject)} | {PathOf(r.transform)} | {string.Join(",", r.sharedMaterials.Select(m => m ? m.name : "null"))}");
            // How many triangles belong to small connected pieces (detail) in the heavy roots: a quick sample.
            sb.AppendLine("materials across roots 13/15/16 (renderers, tris k):");
            foreach (var g in all.Where(r => r.transform.root.name.StartsWith("15 ") || r.transform.root.name.StartsWith("16 ") || r.transform.root.name.StartsWith("13 "))
                .GroupBy(r => r.sharedMaterial ? r.sharedMaterial.name : "null").OrderByDescending(g => g.Sum(Tris)).Take(40))
                sb.AppendLine($"   {g.Key} | {g.Count()} | {g.Sum(Tris) / 1000}");
            // Root 15 per probe view, without occlusion: what the camera frustum takes (to 150 m) and what the moon's shadow
            // range takes (bounds within 24 m of the eye), heaviest first.
            var root15 = all.Where(r => r.transform.root.name == WhitePartyVisualPolish.RootName).ToList();
            sb.AppendLine($"root 15 renderers over 5k tris: {root15.Count(r => Tris(r) > 5000)}; their tris {root15.Where(r => Tris(r) > 5000).Sum(Tris) / 1000}k; below street (max y < 0): {root15.Where(r => r.bounds.max.y < 0).Sum(Tris) / 1000}k");
            var cam = new GameObject("survey cam").AddComponent<Camera>();
            cam.fieldOfView = 60; cam.aspect = 1600f / 720f; cam.nearClipPlane = .1f; cam.farClipPlane = 150;
            foreach (var (name, feet, yaw, pitch) in ProbeViews)
            {
                var fwd = Quaternion.Euler(pitch, yaw, 0) * Vector3.forward;
                cam.transform.SetPositionAndRotation(feet + Vector3.up * 1.7f - fwd * 2.5f, Quaternion.LookRotation(fwd));
                var planes = GeometryUtility.CalculateFrustumPlanes(cam);
                var eye = cam.transform.position;
                var rows = root15.Select(r => (r, seen: GeometryUtility.TestPlanesAABB(planes, r.bounds), cast: r.shadowCastingMode != ShadowCastingMode.Off && r.bounds.SqrDistance(eye) < 24 * 24))
                    .Where(x => x.seen || x.cast).ToList();
                sb.AppendLine($"view {name}: root 15 in frustum {rows.Count(x => x.seen)} renderers {rows.Where(x => x.seen).Sum(x => Tris(x.r)) / 1000}k tris; casters in 24 m {rows.Count(x => x.cast)} renderers {rows.Where(x => x.cast).Sum(x => Tris(x.r)) / 1000}k tris");
                foreach (var x in rows.OrderByDescending(x => Tris(x.r) * ((x.seen ? 1 : 0) + (x.cast ? 1 : 0))).Take(18))
                    sb.AppendLine($"      {Tris(x.r) / 1000,4}k {(x.seen ? "F" : "-")}{(x.cast ? "S" : "-")} span {Span(x.r),3:0} y {x.r.bounds.min.y:0.0}..{x.r.bounds.max.y:0.0} {PathOf(x.r.transform).Substring(WhitePartyVisualPolish.RootName.Length)}");
            }
            Object.DestroyImmediate(cam.gameObject);
            // Cell renderers whose material is plain (URP Lit, opaque, no textures, no glow): one palette material could draw them.
            foreach (var rootName in new[] { WhitePartyVisualPolish.RootName, WhitePartyBuildingPolish.RootName })
            {
                var cells = all.Where(r => r.transform.root.name == rootName && r.transform.parent && r.transform.parent.name == CellsGroup).ToList();
                bool Plain(Material m) => m && m.shader.name == "Universal Render Pipeline/Lit" && m.renderQueue < 2450 && !m.GetTexture("_BaseMap") && !m.GetTexture("_BumpMap")
                    && !m.GetTexture("_MetallicGlossMap") && !m.GetTexture("_OcclusionMap") && !m.IsKeywordEnabled("_EMISSION");
                var plain = cells.Where(r => Plain(r.sharedMaterial)).ToList();
                int keys = cells.Select(r => r.name.Split(' ')[1]).Distinct().Count();
                int plainCells = plain.Select(r => r.name.Split(' ')[1] + (r.name.EndsWith("tiny parts") ? "T" : r.name.EndsWith("small parts") ? "S" : "") + r.shadowCastingMode).Distinct().Count();
                sb.AppendLine($"{rootName} cells: {cells.Count} renderers in {keys} cells; plain-material renderers {plain.Count} ({plain.Select(r => r.sharedMaterial).Distinct().Count()} materials) " +
                    $"would become {plainCells} (one per cell, LOD class and shadow mode)");
            }
            File.WriteAllText(Output + "/survey.txt", sb.ToString());
            Debug.Log("[WhitePartyPhonePass]\n" + sb);
        }

        // WhitePartyPhoneCost's views (feet, yaw, pitch).
        static readonly (string name, Vector3 feet, float yaw, float pitch)[] ProbeViews =
        {
            ("street", new Vector3(-52f, .12f, -2.5f), 80f, 4f),
            ("streetlight", new Vector3(-48f, .12f, 1.5f), 330f, 14f),
            ("townhouse", new Vector3(35f, .12f, -1.5f), 0f, 12f),
            ("crossing", new Vector3(-8f, .12f, -8f), 45f, 6f),
            ("park", new Vector3(20f, .15f, -16f), 140f, 4f),
            ("lamplight", new Vector3(-38f, .12f, -4.5f), 292f, -4f),
            ("townhouse inside", new Vector3(35f, 1.0f, 22f), 90f, 0f),
        };

        // Renderers with shadows off within 25 m of the townhouse hall (the "townhouse inside" probe view), from the moon
        // record and the cells. Batch: -executeMethod ...WhitePartyPhonePass.ShadowsOffNearHall
        public static void ShadowsOffNearHall()
        {
            EditorSceneManager.OpenScene(WhitePartyBuilder.ScenePath, OpenSceneMode.Single);
            var hall = new Vector3(35f, 2f, 22f);
            var recorded = new HashSet<Object>();
            if (File.Exists(ShadowRecord))
            {
                var ids = File.ReadAllLines(ShadowRecord).Select(l => GlobalObjectId.TryParse(l.Split(' ')[0], out var id) ? id : default).ToArray();
                var found = new Object[ids.Length]; GlobalObjectId.GlobalObjectIdentifiersToObjectsSlow(ids, found);
                foreach (var o in found) if (o) recorded.Add(o);
            }
            var sb = new StringBuilder();
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None).Where(r => r.enabled && r.shadowCastingMode == ShadowCastingMode.Off && r.bounds.SqrDistance(hall) < 25 * 25)
                .Where(r => recorded.Contains(r) || (r.transform.parent && r.transform.parent.name == CellsGroup && !r.name.EndsWith("tiny parts"))).OrderBy(r => r.bounds.SqrDistance(hall)))
                sb.AppendLine($"{Mathf.Sqrt(r.bounds.SqrDistance(hall)),5:0.0} m  size {r.bounds.size.ToString("0.0")}  {(recorded.Contains(r) ? "recorded" : "cell")}  {PathOf(r.transform)}");
            // What the moon's rays from each recorded piece near the hall hit first (any collider or caster mesh).
            var moon = Object.FindObjectsByType<Light>(FindObjectsSortMode.None).Where(l => l.type == LightType.Directional && l.isActiveAndEnabled).OrderByDescending(l => l.intensity).First();
            var toMoon = -moon.transform.forward;
            sb.AppendLine($"moon {moon.name} at {PathOf(moon.transform)}, towards it {toMoon:F3}");
            var temp = new List<GameObject>();
            foreach (var c in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None).Where(c => c.enabled && c.shadowCastingMode != ShadowCastingMode.Off && c.bounds.SqrDistance(hall) < 40 * 40 && c.TryGetComponent<MeshFilter>(out var f) && f.sharedMesh))
            {
                var go = new GameObject(PathOf(c.transform)) { layer = 31 }; go.transform.SetPositionAndRotation(c.transform.position, c.transform.rotation); go.transform.localScale = c.transform.lossyScale;
                go.AddComponent<MeshCollider>().sharedMesh = c.GetComponent<MeshFilter>().sharedMesh; temp.Add(go);
            }
            Physics.SyncTransforms(); Physics.queriesHitBackfaces = true;
            foreach (var r in recorded.OfType<MeshRenderer>().Where(r => r.name == "Frame" && r.bounds.SqrDistance(hall) < 25 * 25))
            {
                var p = r.bounds.center;
                var hit = Physics.Raycast(p + toMoon * .05f, toMoon, out var h, 60f, 1 << 31) ? $"{h.distance:0.0} m {h.collider.name}" : "sky";
                sb.AppendLine($"Frame at {p:F1}: first caster towards the moon {hit}");
            }
            foreach (var go in temp) Object.DestroyImmediate(go);
            File.WriteAllText(Output + "/shadows_off_near_hall.txt", sb.ToString());
        }

        static string Second(Transform t)
        {
            var chain = new List<Transform>();
            for (var p = t; p; p = p.parent) chain.Add(p);
            chain.Reverse();
            return chain.Count > 1 ? chain[1].name : "(root)";
        }

        static string PathOf(Transform t) => t.parent ? PathOf(t.parent) + "/" + t.name : t.name;
    }
}
#endif
