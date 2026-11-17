#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using Unity.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor.ExteriorFinish
{
    // 2026-11-16 exterior finish, step 0: what stands in and round each map's houses. For every map it lists the scene
    // roots, the houses HouseLayout would find, and every drawn mesh inside a house's zone grouped by where it hangs in the
    // hierarchy and by material, so the bake's include rules are written from the scene and not from memory. It also
    // proves, in the same batch process, the two engine behaviours the bake leans on: reading every mesh (the draw merge
    // stores its cells unreadable) and batched ray casts against temporary mesh colliders in edit mode.
    //   Batch: -executeMethod ProjectHollywood.Editor.ExteriorFinish.ExteriorFinishSurvey.Run   (env EF_MAPS=a,b limits it)
    public static class ExteriorFinishSurvey
    {
        public const string Output = "Recordings/ExteriorFinish_2026-11-16";

        public static readonly (string map, string scene)[] Maps =
        {
            ("FreakwoodHills", "Assets/_Project/Scenes/FreakwoodHills.unity"),
            ("WhiteParty", "Assets/_Project/Scenes/WhiteParty.unity"),
            ("CristalLake", "Assets/_Project/Scenes/CristalLake.unity"),
            ("DetroitNeighborhood", "Assets/_Project/Scenes/DetroitNeighborhood.unity"),
        };

        public static void Run()
        {
            Directory.CreateDirectory(Output);
            string only = Environment.GetEnvironmentVariable("EF_MAPS");
            foreach (var (map, scene) in Maps)
            {
                if (!string.IsNullOrEmpty(only) && !only.Split(',').Contains(map)) continue;
                var log = new StringBuilder();
                try { Survey(map, scene, log); }
                catch (Exception e) { log.AppendLine("FAILED: " + e); }
                File.WriteAllText($"{Output}/survey_{map}.txt", log.ToString());
                Debug.Log($"[ExteriorFinishSurvey] {map}: {log.Length} chars written");
            }
        }

        public static string PathOf(Transform t, int depth = 99)
        {
            var chain = new List<string>();
            for (var p = t; p; p = p.parent) chain.Add(p.name);
            chain.Reverse();
            return string.Join(" / ", chain.Take(depth));
        }

        /// <summary>The houses as HouseLayout finds them in play: each lot's HOUSE and the box of its "Walls" renderer.</summary>
        public static List<(string name, Bounds walls)> Houses()
        {
            var list = new List<(string, Bounds)>();
            var lots = GameObject.Find(Gameplay.HouseLayout.LotsRoot);
            if (!lots) return list;
            foreach (Transform lot in lots.transform)
            {
                var house = lot.Find("HOUSE");
                if (!house) continue;
                Renderer walls = null;
                foreach (var r in house.GetComponentsInChildren<Renderer>(true)) if (r.name == "Walls") { walls = r; break; }
                if (walls) list.Add((lot.name, walls.bounds));
            }
            return list;
        }

        static void Survey(string map, string scenePath, StringBuilder log)
        {
            var clock = Stopwatch.StartNew();
            var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            log.AppendLine($"== {map}: scene open in {clock.ElapsedMilliseconds} ms ==");
            var all = Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude).Where(r => r.enabled && r.TryGetComponent<MeshFilter>(out var f) && f.sharedMesh).ToList();
            long sceneTris = all.Sum(r => (long)Tris(r));
            log.AppendLine($"Drawn mesh renderers: {all.Count}, {sceneTris:N0} triangles.");

            log.AppendLine("\n== Roots (and their children over 4,000 triangles) ==");
            foreach (var root in scene.GetRootGameObjects())
            {
                var mine = all.Where(r => r.transform.root == root.transform).ToList();
                if (mine.Count == 0) continue;
                log.AppendLine($"{mine.Count,6} r {mine.Sum(r => (long)Tris(r)),10:N0} t  {root.name}");
                foreach (var g in mine.GroupBy(r => PathOf(r.transform, 2)).Select(g => (key: g.Key, n: g.Count(), t: g.Sum(r => (long)Tris(r)), b: Box(g))).Where(g => g.t >= 4000).OrderByDescending(g => g.t).Take(40))
                    log.AppendLine($"        {g.n,6} r {g.t,10:N0} t  {g.key}   box {g.b.min:F0}..{g.b.max:F0}");
            }

            var houses = Houses();
            log.AppendLine($"\n== Houses (HouseLayout): {houses.Count} ==");
            foreach (var (name, walls) in houses) log.AppendLine($"   {name}: centre {walls.center:F1} size {walls.size:F1}");

            var zones = houses.Select(h => Zone(h.walls)).ToList();
            bool InZone(Bounds b) => zones.Any(z => z.Intersects(b));
            var candidates = all.Where(r => InZone(r.bounds)).ToList();
            log.AppendLine($"\n== Inside the house zones: {candidates.Count} renderers, {candidates.Sum(r => (long)Tris(r)):N0} triangles, {candidates.Sum(r => (long)r.GetComponent<MeshFilter>().sharedMesh.vertexCount):N0} vertices ==");

            var lodMembers = new Dictionary<Renderer, int>();
            foreach (var g in Object.FindObjectsByType<LODGroup>(FindObjectsInactive.Include))
            {
                var lods = g.GetLODs();
                foreach (var lod in lods) foreach (var r in lod.renderers) if (r) lodMembers[r] = lods.Length;
            }
            var colliderMeshes = new HashSet<Mesh>(Object.FindObjectsByType<MeshCollider>(FindObjectsInactive.Include).Select(c => c.sharedMesh).Where(m => m));
            var meshUse = candidates.GroupBy(r => r.GetComponent<MeshFilter>().sharedMesh).ToDictionary(g => g.Key, g => g.Count());
            int unreadable = 0, unreadableFailed = 0, coloured = 0;
            foreach (var mesh in meshUse.Keys)
            {
                if (mesh.colors32.Length > 0) coloured++;
                if (mesh.isReadable) continue;
                unreadable++;
                try { if (mesh.vertices.Length != mesh.vertexCount) unreadableFailed++; } catch { unreadableFailed++; }
            }
            log.AppendLine($"Meshes: {meshUse.Count} distinct; {meshUse.Count(k => k.Value > 1)} used by more than one zone renderer ({meshUse.Where(k => k.Value > 1).Sum(k => k.Value)} renderers); " +
                $"{meshUse.Keys.Count(colliderMeshes.Contains)} also a collider's mesh; {coloured} already carry vertex colours; {unreadable} not readable ({unreadableFailed} could not be read here).");
            log.AppendLine("LOD members among them: " + string.Join(", ", candidates.Where(lodMembers.ContainsKey).GroupBy(r => lodMembers[r]).OrderBy(g => g.Key).Select(g => $"{g.Count()} in {g.Key}-level groups")));
            log.AppendLine("Static flags: " + string.Join(", ", candidates.GroupBy(r => GameObjectUtility.GetStaticEditorFlags(r.gameObject).ToString()).OrderByDescending(g => g.Count()).Take(6).Select(g => $"{g.Count()} x [{g.Key}]")));
            log.AppendLine("Moving (OcclusionCullingBake.Moves): " + candidates.Count(r => OcclusionCullingBake.Moves(r.transform)));

            log.AppendLine("\n== Zone renderers by hierarchy (4 levels), largest first ==");
            foreach (var g in candidates.GroupBy(r => PathOf(r.transform, 4)).OrderByDescending(g => g.Sum(r => (long)Tris(r))).Take(140))
            {
                var mats = g.SelectMany(r => r.sharedMaterials.Where(m => m).Select(m => m.name)).GroupBy(n => n).OrderByDescending(n => n.Count()).Take(7).Select(n => n.Key + (n.Count() > 1 ? " x" + n.Count() : ""));
                var names = g.Select(r => r.name).Distinct().Take(5);
                log.AppendLine($"{g.Count(),5} r {g.Sum(r => (long)Tris(r)),9:N0} t  {g.Key}");
                log.AppendLine($"            objects: {string.Join(" | ", names)}");
                log.AppendLine($"            materials: {string.Join(" | ", mats)}");
            }

            log.AppendLine("\n== Materials on zone renderers ==");
            var rows = new Dictionary<Material, (int n, long t)>();
            foreach (var r in candidates)
            {
                var mesh = r.GetComponent<MeshFilter>().sharedMesh; var mats = r.sharedMaterials;
                for (int s = 0; s < Mathf.Min(mats.Length, mesh.subMeshCount); s++)
                {
                    if (!mats[s]) continue;
                    rows.TryGetValue(mats[s], out var row);
                    rows[mats[s]] = (row.n + 1, row.t + mesh.GetIndexCount(s) / 3);
                }
            }
            foreach (var kv in rows.OrderByDescending(k => k.Value.t))
            {
                var m = kv.Key; string shader = m.shader ? m.shader.name.Replace("Universal Render Pipeline/", "URP/") : "?";
                var flags = new List<string>();
                if (m.renderQueue >= 2450) flags.Add("queue " + m.renderQueue);
                if (m.HasProperty("_Surface") && m.GetFloat("_Surface") > .5f) flags.Add("transparent");
                if (m.HasProperty("_AlphaClip") && m.GetFloat("_AlphaClip") > .5f) flags.Add("clip");
                if (m.IsKeywordEnabled("_EMISSION")) flags.Add("emissive " + (m.HasProperty("_EmissionColor") ? m.GetColor("_EmissionColor").maxColorComponent.ToString("F2") : ""));
                if (m.IsKeywordEnabled("_NORMALMAP")) flags.Add("normal");
                if (m.IsKeywordEnabled("_METALLICSPECGLOSSMAP")) flags.Add("mask");
                if (m.IsKeywordEnabled("_OCCLUSIONMAP")) flags.Add("ao");
                if (m.IsKeywordEnabled("_DETAIL_MULX2") || m.IsKeywordEnabled("_DETAIL_SCALED")) flags.Add("detail");
                if (m.IsKeywordEnabled("_PARALLAXMAP")) flags.Add("parallax");
                if (m.IsKeywordEnabled("_SPECULAR_SETUP")) flags.Add("specular");
                if (m.HasProperty("_Cull") && m.GetFloat("_Cull") < 1.5f) flags.Add("cull " + m.GetFloat("_Cull"));
                string tex = m.HasProperty("_BaseMap") && m.GetTexture("_BaseMap") ? m.GetTexture("_BaseMap").name : "-";
                string colour = m.HasProperty("_BaseColor") ? ColorUtility.ToHtmlStringRGB(m.GetColor("_BaseColor")) : "-";
                float metal = m.HasProperty("_Metallic") ? m.GetFloat("_Metallic") : 0, smooth = m.HasProperty("_Smoothness") ? m.GetFloat("_Smoothness") : 0;
                log.AppendLine($"{kv.Value.n,5} x {kv.Value.t,9:N0} t  {m.name}  [{shader}] #{colour} tex {tex} m{metal:F2} s{smooth:F2} {string.Join(",", flags)}  ({AssetDatabase.GetAssetPath(m)})");
            }

            RayProof(candidates, log);
            log.AppendLine($"\nSurvey took {clock.Elapsed.TotalSeconds:F0} s.");
        }

        // Temporary colliders on layer 31 for the largest zone meshes, then the same rays cast one at a time and as a batch.
        static void RayProof(List<MeshRenderer> candidates, StringBuilder log)
        {
            log.AppendLine("\n== Ray-cast proof ==");
            var blockers = new List<GameObject>();
            try
            {
                var clock = Stopwatch.StartNew(); long tris = 0;
                foreach (var r in candidates.OrderByDescending(Tris).Take(400))
                {
                    var go = new GameObject("Temporary exterior finish blocker") { layer = 31, hideFlags = HideFlags.DontSave };
                    go.transform.SetPositionAndRotation(r.transform.position, r.transform.rotation); go.transform.localScale = r.transform.lossyScale;
                    var c = go.AddComponent<MeshCollider>();
                    c.cookingOptions = MeshColliderCookingOptions.UseFastMidphase;
                    c.sharedMesh = r.GetComponent<MeshFilter>().sharedMesh;
                    blockers.Add(go); tris += Tris(r);
                }
                Physics.SyncTransforms();
                log.AppendLine($"{blockers.Count} mesh colliders ({tris:N0} triangles) cooked in {clock.ElapsedMilliseconds} ms.");
                if (blockers.Count == 0) return;
                var box = Box(candidates.OrderByDescending(Tris).Take(400));
                const int count = 400000;
                var rng = new System.Random(7);
                var commands = new NativeArray<RaycastCommand>(count, Allocator.TempJob);
                var results = new NativeArray<RaycastHit>(count, Allocator.TempJob);
                try
                {
                    var query = new QueryParameters(1 << 31, false, QueryTriggerInteraction.Ignore, true);
                    for (int i = 0; i < count; i++)
                    {
                        var o = new Vector3(Mathf.Lerp(box.min.x, box.max.x, (float)rng.NextDouble()), Mathf.Lerp(box.min.y, box.max.y + 3f, (float)rng.NextDouble()), Mathf.Lerp(box.min.z, box.max.z, (float)rng.NextDouble()));
                        var d = new Vector3((float)rng.NextDouble() * 2 - 1, (float)rng.NextDouble() * 2 - 1, (float)rng.NextDouble() * 2 - 1).normalized;
                        commands[i] = new RaycastCommand(o, d, query, 8f);
                    }
                    clock.Restart();
                    RaycastCommand.ScheduleBatch(commands, results, 256, 1).Complete();
                    double batchMs = clock.Elapsed.TotalMilliseconds;
                    int hits = 0; for (int i = 0; i < count; i++) if (results[i].normal != Vector3.zero) hits++;
                    bool back = Physics.queriesHitBackfaces; Physics.queriesHitBackfaces = true;
                    int mismatch = 0, checkedRays = 20000; clock.Restart();
                    for (int i = 0; i < checkedRays; i++)
                    {
                        bool single = Physics.Raycast(commands[i].from, commands[i].direction, out var hit, 8f, 1 << 31, QueryTriggerInteraction.Ignore);
                        bool batch = results[i].normal != Vector3.zero;
                        if (single != batch || (single && Mathf.Abs(hit.distance - results[i].distance) > .002f)) mismatch++;
                    }
                    Physics.queriesHitBackfaces = back;
                    log.AppendLine($"Batch: {count:N0} rays in {batchMs:F0} ms ({count / batchMs * 1000 / 1e6:F2} M rays/s), {hits:N0} hits. One at a time: {checkedRays:N0} rays in {clock.ElapsedMilliseconds} ms, {mismatch} differ from the batch.");
                }
                finally { commands.Dispose(); results.Dispose(); }
            }
            catch (Exception e) { log.AppendLine("Ray proof FAILED: " + e); }
            finally { foreach (var b in blockers) Object.DestroyImmediate(b); }
        }

        public static Bounds Zone(Bounds walls)
        {
            var z = walls;
            z.SetMinMax(walls.min - new Vector3(5f, 1.5f, 5f), walls.max + new Vector3(5f, 7f, 5f));
            return z;
        }

        static int Tris(MeshRenderer r)
        {
            var mesh = r.GetComponent<MeshFilter>().sharedMesh; long n = 0;
            for (int s = 0; s < mesh.subMeshCount; s++) n += mesh.GetIndexCount(s) / 3;
            return (int)n;
        }

        static Bounds Box(IEnumerable<MeshRenderer> rs)
        {
            bool any = false; Bounds b = default;
            foreach (var r in rs) { if (any) b.Encapsulate(r.bounds); else { b = r.bounds; any = true; } }
            return b;
        }
    }
}
#endif
