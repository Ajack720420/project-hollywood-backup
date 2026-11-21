#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using ProjectHollywood.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor
{
    /// <summary>
    /// 2026-11-17, Detroit on PC: thousands of static pieces each cost a draw call in every pass (the main pass, High's normals
    /// prepass, and every moon cascade they fall in). This pass merges them render-only into one mesh per 24 m cell, group
    /// (the scene root's child a piece sits under), material and renderer settings, like the 2026-10-23 draw merge (root 23),
    /// but without editing the scene: Generate writes the merged meshes and a manifest under Generated/LoadDrawMerge, and
    /// LoadDrawMergeProcessor puts them in as the map is built or loaded in Play mode, after checking every source piece is
    /// still the same mesh in the same place (a cell whose pieces changed is left out, and its pieces draw as before).
    ///
    /// Never merged: anything that moves or is switched or read at run time (scripts, networked objects, animators, physics,
    /// doors, pickups, pieces a script holds a reference to, the raid gate's fence pieces, the houses' Walls and window
    /// units, which HouseLayout reads, and the wet street asphalt the lamp reflections are fitted to), LOD-group members,
    /// heavy props that take Mesh LOD copies, see-through materials, and shaders that work in object space.
    /// Batch: -executeMethod ProjectHollywood.Editor.LoadDrawMerge.Survey (report only) / .Generate (assets + manifest).
    /// Re-run Generate after any pass that rebuilds Detroit's pieces; until then stale cells just stay unmerged.
    /// </summary>
    public static class LoadDrawMerge
    {
        public const string Map = "DetroitNeighborhood";
        public const string ScenePath = "Assets/_Project/Scenes/DetroitNeighborhood.unity";
        public const string Folder = "Assets/_Project/Generated/LoadDrawMerge";
        public static string ManifestPath => Folder + "/" + Map + ".txt";
        public const string RootName = "Draw merge at load (LoadDrawMerge)";
        public const string ReportFolder = "Recordings/DetroitDraws_2026-11-17";

        public sealed class Rules
        {
            public int maxVertices = 6000;
            public float cell = 24f;
            public bool byRoot;               // group by scene root instead of the root's child
            public bool ancestorReferences = true;   // a script holding any ancestor keeps the piece out
            // Indoors (NightLightingDirector.ProbeIndoors at the piece) the occlusion bake hides other rooms piece by piece; a
            // merged 24 m cell would draw them whole whenever any part shows (in the mansion: +11% triangles, +2 ms GPU).
            public bool outdoorsOnly = true;
            public override string ToString() => $"max {maxVertices} vertices, {cell} m cells, group by {(byRoot ? "root" : "root's child")}, " +
                                                 $"{(ancestorReferences ? "any held ancestor" : "only held pieces themselves")} left out{(outdoorsOnly ? ", outdoor pieces only" : "")}";
        }

        static readonly string[] Inert = { "IndoorShelter", "RecoveredModelInfo", "RecoveredPlacementInfo", "RecoveredSourceComponentInfo" };
        static readonly string[] SafeShaders =
        {
            "Universal Render Pipeline/Lit", "Universal Render Pipeline/Simple Lit", "Universal Render Pipeline/Baked Lit",
            "Universal Render Pipeline/Unlit", "Universal Render Pipeline/Project Hollywood/Exterior Lit",
        };
        const string Perimeter = "05 Woodland buffer and security perimeter";

        // ------------------------------------------------------------------ selection

        public sealed class Selection
        {
            public readonly List<MeshRenderer> candidates = new List<MeshRenderer>();
            public readonly Dictionary<string, int> why = new Dictionary<string, int>();
            public readonly Dictionary<string, int> heldBy = new Dictionary<string, int>();
            public readonly Dictionary<string, int> scripts = new Dictionary<string, int>();
            public void Skip(string reason) => why[reason] = why.TryGetValue(reason, out int n) ? n + 1 : 1;
            public static void Count(Dictionary<string, int> into, string key) => into[key] = into.TryGetValue(key, out int n) ? n + 1 : 1;
        }

        /// <summary>The pieces this pass may merge in an open, processed-as-loaded scene.</summary>
        public static Selection Select(Scene scene, Rules rules)
        {
            var s = new Selection();
            var roots = scene.GetRootGameObjects();
            var lodMembers = new HashSet<Renderer>();
            foreach (var g in roots.SelectMany(r => r.GetComponentsInChildren<LODGroup>(true))) foreach (var lod in g.GetLODs()) foreach (var r in lod.renderers) if (r) lodMembers.Add(r);
            var heavy = new HashSet<MeshFilter>(HeavyPropMeshLods.Candidates(scene));
            // Objects a script holds a reference to, with the script's type.
            var referenced = new Dictionary<GameObject, string>();
            foreach (var c in roots.SelectMany(r => r.GetComponentsInChildren<MonoBehaviour>(true)))
            {
                if (!c || Inert.Contains(c.GetType().Name)) continue;
                var it = new SerializedObject(c).GetIterator();
                while (it.Next(true))
                {
                    if (it.propertyType != SerializedPropertyType.ObjectReference || it.name == "m_GameObject" || it.name == "m_Script") continue;
                    var o = it.objectReferenceValue;
                    var held = o is GameObject go ? go : o is Component k ? k.gameObject : null;
                    if (held && !referenced.ContainsKey(held)) referenced[held] = c.GetType().Name;
                }
            }
            var gates = Gates(roots);
            foreach (var r in roots.SelectMany(g => g.GetComponentsInChildren<MeshRenderer>(false)))
            {
                if (!r.enabled) { s.Skip("switched off"); continue; }
                if (!r.TryGetComponent<MeshFilter>(out var f) || !f.sharedMesh) { s.Skip("no mesh"); continue; }
                var mesh = f.sharedMesh;
                if (r.shadowCastingMode == ShadowCastingMode.ShadowsOnly) { s.Skip("shadows only"); continue; }
                if (lodMembers.Contains(r)) { s.Skip("LOD member"); continue; }
                if (heavy.Contains(f)) { s.Skip("heavy prop (Mesh LODs)"); continue; }
                if (mesh.vertexCount > rules.maxVertices) { s.Skip("too many vertices"); continue; }
                bool triangles = true;
                for (int sub = 0; sub < mesh.subMeshCount; sub++) if (mesh.GetTopology(sub) != MeshTopology.Triangles) triangles = false;
                if (!triangles) { s.Skip("not triangles"); continue; }
                var mats = r.sharedMaterials;
                if (mats.Length == 0 || mats.Any(m => !m)) { s.Skip("missing material"); continue; }
                if (mats.Any(m => m.renderQueue >= 2500)) { s.Skip("see-through"); continue; }
                var odd = mats.FirstOrDefault(m => !SafeShaders.Contains(m.shader.name));
                if (odd) { s.Skip("shader " + odd.shader.name); continue; }
                if (mats.Any(m => NightLightingRules.IsWetRoad(m.name))) { s.Skip("wet road"); continue; }
                var b = r.bounds;
                if (r.transform.root.name == Perimeter && NearGate(gates, b)) { s.Skip("raid gate"); continue; }
                if (!Fixed(r.transform, referenced, rules, s, out string reason)) { s.Skip(reason); continue; }
                if (rules.outdoorsOnly && NightLightingDirector.ProbeIndoors(b.center)) { s.Skip("indoors"); continue; }
                s.candidates.Add(r);
            }
            return s;
        }

        // Nothing above the piece moves it, switches it or reads it at run time.
        static bool Fixed(Transform t, Dictionary<GameObject, string> referenced, Rules rules, Selection s, out string reason)
        {
            int depth = 0;
            for (var at = t; at; at = at.parent, depth++)
            {
                if (at.name == "03 Networked gameplay" || at.name.StartsWith("Occlusion view volume")) { reason = "excluded root"; return false; }
                // HouseLayout reads each house's Walls renderer and its window units' renderers (bounds) at run time.
                if (at.name == "Walls" && depth == 0 || at.name == "WINDOWS") { reason = "read by HouseLayout"; return false; }
                if (referenced.TryGetValue(at.gameObject, out string by) && (depth == 0 || rules.ancestorReferences))
                {
                    Selection.Count(s.heldBy, $"{by} -> {(depth == 0 ? "the piece" : depth == 1 ? "its parent" : "ancestor " + depth)} '{Tidy(at.name)}'");
                    reason = "held by a script"; return false;
                }
                foreach (var c in at.GetComponents<Component>())
                {
                    if (c == null) { reason = "missing script"; return false; }
                    var type = c.GetType(); string ns = type.Namespace ?? "";
                    if (c is Animator || c is Animation || c is Rigidbody || c is Cloth || c is ParticleSystem) { reason = "animated or physical"; return false; }
                    if (ns.StartsWith("Unity.Netcode")) { reason = "networked"; return false; }
                    if (ns.StartsWith("ProjectHollywood") && !Inert.Contains(type.Name)) { Selection.Count(s.scripts, type.Name); reason = "game script"; return false; }
                }
            }
            if (OcclusionCullingBake.Moves(t)) { reason = "moves"; return false; }
            reason = null; return true;
        }

        static string Tidy(string name) => name.Length > 48 ? name.Substring(0, 48) : name;

        // The raid gates (ReceiptWorldPresenter.FindGates on this scene): fence pieces near one are hidden when it opens.
        static List<Vector3> Gates(GameObject[] roots)
        {
            var frames = new List<Vector3>();
            foreach (var root in roots.Where(g => g.name == Perimeter))
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                    if (t.name == "Locked gate frame") { var p = t.position; p.y = 0f; frames.Add(p); }
            var gates = new List<Vector3>();
            foreach (var a in frames)
                foreach (var c in frames)
                {
                    float d = Vector3.Distance(a, c);
                    if (d < 6f || d > 12f) continue;
                    var centre = (a + c) * .5f;
                    if (!gates.Any(g => Vector3.Distance(g, centre) < 3f)) gates.Add(centre);
                }
            return gates;
        }

        static bool NearGate(List<Vector3> gates, Bounds b)
        {
            foreach (var gate in gates)
            {
                var inward = -gate; inward.y = 0f; inward = inward.sqrMagnitude > .01f ? inward.normalized : Vector3.forward;
                var along = Vector3.Cross(Vector3.up, inward); var d = b.center - gate; d.y = 0f;
                // ReceiptWorldPresenter hides pieces within 5.9 m along and 1.6 m across; a margin round that.
                if (Mathf.Abs(Vector3.Dot(d, along)) < 5.9f + 3f && Mathf.Abs(Vector3.Dot(d, inward)) < 1.6f + 2f) return true;
            }
            return false;
        }

        // ------------------------------------------------------------------ buckets

        public readonly struct Key : IEquatable<Key>
        {
            public readonly Vector3Int cell; public readonly Transform group; public readonly Material material;
            public readonly ShadowCastingMode cast; public readonly bool receive; public readonly int layer;
            public readonly LightProbeUsage probes; public readonly ReflectionProbeUsage reflections; public readonly uint mask;
            public Key(Vector3Int cell, Transform group, Material material, MeshRenderer r)
            {
                this.cell = cell; this.group = group; this.material = material; cast = r.shadowCastingMode; receive = r.receiveShadows;
                layer = r.gameObject.layer; probes = r.lightProbeUsage; reflections = r.reflectionProbeUsage; mask = r.renderingLayerMask;
            }
            public bool Equals(Key o) => cell == o.cell && group == o.group && material == o.material && cast == o.cast && receive == o.receive &&
                                         layer == o.layer && probes == o.probes && reflections == o.reflections && mask == o.mask;
            public override bool Equals(object obj) => obj is Key k && Equals(k);
            public override int GetHashCode() => HashCode.Combine(cell, group, material, cast, receive, layer, probes, (reflections, mask));
        }

        public sealed class Piece { public MeshRenderer r; public Mesh mesh; public int sub; }

        /// <summary>
        /// Buckets of submeshes. A piece whose every submesh would sit alone saves nothing and is left out; any other piece is
        /// merged whole (a lone submesh of it becomes a one-piece mesh), so no piece is ever half drawn.
        /// </summary>
        public static Dictionary<Key, List<Piece>> Buckets(List<MeshRenderer> candidates, Rules rules, out int lone)
        {
            var buckets = new Dictionary<Key, List<Piece>>();
            var keysOf = new Dictionary<MeshRenderer, List<Key>>();
            foreach (var r in candidates)
            {
                var mesh = r.GetComponent<MeshFilter>().sharedMesh; var mats = r.sharedMaterials;
                var mine = keysOf[r] = new List<Key>();
                var c = r.bounds.center;
                var cell = new Vector3Int(Mathf.FloorToInt(c.x / rules.cell), Mathf.FloorToInt(c.y / rules.cell), Mathf.FloorToInt(c.z / rules.cell));
                var group = GroupOf(r.transform, rules.byRoot);
                for (int sub = 0; sub < Mathf.Min(mesh.subMeshCount, mats.Length); sub++)
                {
                    var key = new Key(cell, group, mats[sub], r);
                    if (!buckets.TryGetValue(key, out var list)) buckets[key] = list = new List<Piece>();
                    list.Add(new Piece { r = r, mesh = mesh, sub = sub }); mine.Add(key);
                }
            }
            lone = 0;
            foreach (var r in candidates)
            {
                var mine = keysOf[r];
                if (mine.All(k => buckets.TryGetValue(k, out var list) && list.Count == 1)) { foreach (var k in mine) buckets.Remove(k); lone++; }
            }
            return buckets;
        }

        static Transform GroupOf(Transform t, bool byRoot)
        {
            if (byRoot) return t.root;
            while (t.parent && t.parent.parent) t = t.parent;
            return t;
        }

        static int Slots(Renderer r)
        {
            int materials = Mathf.Max(1, r.sharedMaterials.Length);
            return r.TryGetComponent<MeshFilter>(out var f) && f.sharedMesh ? Mathf.Max(1, Mathf.Min(materials, f.sharedMesh.subMeshCount)) : materials;
        }

        // ------------------------------------------------------------------ survey

        // The heavy views the probes time (eye, yaw), pitched 4 degrees down, 60 degrees tall, 16:9, to the 120 m far clip.
        static readonly (string name, Vector3 eye, float yaw)[] Views =
        {
            ("Combover lot", new Vector3(64f, 2f, 23f), 246f), ("estate drive", new Vector3(50f, 2f, 98f), 190f),
            ("court", new Vector3(37f, 2f, 73f), 190f), ("north lawn", new Vector3(39f, 2f, 136f), 191f),
            ("mansion front", new Vector3(7f, 3f, 123f), 173f), ("street", new Vector3(-24f, 1.7f, -2.5f), 90f),
        };

        public static void Survey()
        {
            var log = new StringBuilder();
            var setup = EditorSceneManager.GetSceneManagerSetup();
            try
            {
                var scene = OpenProcessed(log);
                var all = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<MeshRenderer>(false)).Where(r => r.enabled).ToList();
                log.AppendLine($"mesh renderers on: {all.Count} ({all.Sum(Slots)} slots)");
                foreach (var rules in new[]
                         {
                             new Rules(), new Rules { ancestorReferences = false }, new Rules { maxVertices = 2000 }, new Rules { maxVertices = 20000 },
                             new Rules { byRoot = true }, new Rules { ancestorReferences = false, maxVertices = 20000, byRoot = true },
                         })
                {
                    var started = DateTime.Now;
                    var sel = Select(scene, rules);
                    var buckets = Buckets(sel.candidates, rules, out int lone);
                    var sources = new HashSet<MeshRenderer>(buckets.Values.SelectMany(l => l).Select(p => p.r));
                    long verts = buckets.Values.Sum(l => l.Sum(p => (long)p.mesh.GetIndexCount(p.sub)));   // index count as an upper bound on vertices
                    log.AppendLine($"\n== {rules} ({(DateTime.Now - started).TotalSeconds:0} s)");
                    log.AppendLine($"  candidates {sel.candidates.Count} ({sel.candidates.Sum(Slots)} slots); merged {sources.Count} renderers ({sources.Sum(Slots)} slots) " +
                                   $"into {buckets.Count}; {lone} alone in every bucket; up to {verts / 1000}k vertices out");
                    log.AppendLine("  left out: " + string.Join(", ", sel.why.OrderByDescending(k => k.Value).Select(k => $"{k.Key} {k.Value}")));
                    log.AppendLine("  merged by root group: " + string.Join(", ", sources.GroupBy(r => RootGroup(r.transform)).OrderByDescending(g => g.Count()).Take(14)
                        .Select(g => $"{g.Key} {g.Count()}")));
                    if (rules.ancestorReferences && rules.maxVertices == 6000 && !rules.byRoot)
                    {
                        log.AppendLine("  held by a script (top 30):");
                        foreach (var kv in sel.heldBy.OrderByDescending(k => k.Value).Take(30)) log.AppendLine($"    {kv.Value,6}  {kv.Key}");
                        log.AppendLine("  game scripts above pieces (top 20): " + string.Join(", ", sel.scripts.OrderByDescending(k => k.Value).Take(20).Select(k => $"{k.Key} {k.Value}")));
                        // What the networked root holds.
                        var networked = all.Where(r => Chain(r.transform).Any(t => t.name == "03 Networked gameplay")).ToList();
                        log.AppendLine($"  under '03 Networked gameplay': {networked.Count} renderers ({networked.Sum(Slots)} slots); by the child they sit under:");
                        foreach (var g in networked.GroupBy(r => { var c = Chain(r.transform).ToList(); int i = c.FindIndex(t => t.name == "03 Networked gameplay"); return i > 0 ? Tidy(c[i - 1].name) : "?"; })
                                     .OrderByDescending(g => g.Count()).Take(16))
                            log.AppendLine($"    {g.Count(),5}  {g.Key}  (e.g. {string.Join(", ", g.Take(3).Select(r => Tidy(r.name)))}; scripts {string.Join("/", g.SelectMany(r => Chain(r.transform)).SelectMany(t => t.GetComponents<MonoBehaviour>()).Where(m => m).Select(m => m.GetType().Name).Distinct().Take(5))})");
                    }
                    // Frustum estimate per heavy view (no occlusion): slots in view before and after.
                    var mergedBounds = buckets.Select(kv => { var b = kv.Value[0].r.bounds; foreach (var p in kv.Value) b.Encapsulate(p.r.bounds); return b; }).ToList();
                    var line = new StringBuilder("  in the view frustum (to 120 m; slots before -> after):");
                    foreach (var (name, eye, yaw) in Views)
                    {
                        var planes = Frustum(eye, yaw, 120f);
                        int before = all.Where(r => GeometryUtility.TestPlanesAABB(planes, r.bounds)).Sum(Slots);
                        int removed = sources.Where(r => GeometryUtility.TestPlanesAABB(planes, r.bounds)).Sum(Slots);
                        int added = mergedBounds.Count(b => GeometryUtility.TestPlanesAABB(planes, b));
                        line.Append($" {name} {before} -> {before - removed + added} ({100.0 * (added - removed) / Math.Max(1, before):+0;-0}%);");
                    }
                    log.AppendLine(line.ToString());
                }
                // Edit mode reads meshes Play mode cannot (Read/Write off): check a sample reads in full.
                var sample = Select(scene, new Rules()).candidates.Select(r => r.GetComponent<MeshFilter>().sharedMesh).Distinct().ToList();
                int notReadable = sample.Count(m => !m.isReadable), short_ = sample.Count(m => m.vertices.Length != m.vertexCount);
                log.AppendLine($"\nmeshes of the default rules: {sample.Count}; Read/Write off {notReadable}; read short in edit mode {short_}");
            }
            catch (Exception e) { log.AppendLine("FAILED: " + e); }
            finally
            {
                if (setup.Length > 0 && Array.TrueForAll(setup, x => !string.IsNullOrEmpty(x.path))) EditorSceneManager.RestoreSceneManagerSetup(setup);
            }
            Directory.CreateDirectory(ReportFolder);
            File.WriteAllText(ReportFolder + "/merge_survey.txt", log.ToString());
            Debug.Log("[LoadDrawMerge] survey\n" + log);
        }

        static IEnumerable<Transform> Chain(Transform t) { for (var at = t; at; at = at.parent) yield return at; }

        static string RootGroup(Transform t)
        {
            var g = GroupOf(t, false);
            return Tidy(t.root.name) + (g != t.root ? " / " + Tidy(g.name) : "");
        }

        static Plane[] Frustum(Vector3 eye, float yaw, float far)
        {
            var go = new GameObject("survey frustum") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                var cam = go.AddComponent<Camera>(); cam.enabled = false; cam.fieldOfView = 60f; cam.aspect = 16f / 9f; cam.nearClipPlane = .05f; cam.farClipPlane = far;
                go.transform.SetPositionAndRotation(eye, Quaternion.Euler(4f, yaw, 0f));
                return GeometryUtility.CalculateFrustumPlanes(cam);
            }
            finally { Object.DestroyImmediate(go); }
        }

        /// <summary>Opens the map and runs the scene steps that come before this one at load (moon-shadowed casters).</summary>
        static Scene OpenProcessed(StringBuilder log)
        {
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            Physics.SyncTransforms();   // the indoor probe's rays read the scene's colliders
            new MoonShadowedCastersProcessor().OnProcessScene(scene, null);
            if (MoonShadowedCastersProcessor.LastRun.TryGetValue(Map, out var moon)) log.AppendLine($"moon-shadowed casters as at load: {moon.off} off, {moon.stale} stale");
            return scene;
        }

        // ------------------------------------------------------------------ generate

        /// <summary>The rules Generate uses (env LDM_MAX_VERTS, LDM_GROUP=root|child override them for experiments).</summary>
        public static Rules Chosen()
        {
            var rules = new Rules { byRoot = true };
            if (int.TryParse(Environment.GetEnvironmentVariable("LDM_MAX_VERTS"), out int v) && v > 0) rules.maxVertices = v;
            if (Environment.GetEnvironmentVariable("LDM_GROUP") == "child") rules.byRoot = false;
            return rules;
        }

        public static void Generate()
        {
            var log = new StringBuilder();
            var setup = EditorSceneManager.GetSceneManagerSetup();
            try
            {
                var scene = OpenProcessed(log);
                var roots = scene.GetRootGameObjects();
                var rules = Chosen();
                var sel = Select(scene, rules);
                var buckets = Buckets(sel.candidates, rules, out int lone);
                Directory.CreateDirectory(Folder);
                foreach (var stale in Directory.GetFiles(Folder, "Cell_*.asset")) AssetDatabase.DeleteAsset(stale.Replace('\\', '/'));
                var manifest = new StringBuilder();
                manifest.AppendLine($"# {Map} draw merge at load ({DateTime.Now:yyyy-MM-dd HH:mm}): {rules}");
                manifest.AppendLine("# M <tab> asset <tab> mesh <tab> origin <tab> cast <tab> receive <tab> layer <tab> light probes <tab> reflection probes <tab> rendering layers");
                manifest.AppendLine("# S <tab> root index <tab> child indices <tab> mesh <tab> vertices <tab> world position <tab> submesh <tab> material");
                var ordered = buckets.OrderBy(kv => kv.Key.cell.x).ThenBy(kv => kv.Key.cell.y).ThenBy(kv => kv.Key.cell.z)
                    .ThenBy(kv => HierarchyPath(kv.Key.group)).ThenBy(kv => kv.Key.material.name).ThenBy(kv => (int)kv.Key.cast).ThenBy(kv => kv.Key.layer).ToList();
                var byCell = new Dictionary<Vector3Int, List<Mesh>>();
                var lines = new List<string>();
                long vertices = 0; int built = 0;
                var cache = new Dictionary<Mesh, MeshData>();
                foreach (var kv in ordered)
                {
                    var k = kv.Key;
                    var origin = new Vector3((k.cell.x + .5f) * rules.cell, k.cell.y * rules.cell, (k.cell.z + .5f) * rules.cell);
                    if (!byCell.TryGetValue(k.cell, out var cellMeshes)) byCell[k.cell] = cellMeshes = new List<Mesh>();
                    var mesh = Combine(kv.Value, origin, NeedsTangents(k.material), cache);
                    if (mesh == null) continue;
                    // The first mesh of a file is its main asset, which Unity names after the file; the rest keep their names.
                    mesh.name = cellMeshes.Count == 0 ? System.IO.Path.GetFileNameWithoutExtension(CellPath(k.cell)) : $"LDM {k.cell.x}_{k.cell.y}_{k.cell.z} #{cellMeshes.Count}";
                    cellMeshes.Add(mesh); vertices += mesh.vertexCount; built++;
                    lines.Add(string.Join("\t", "M", CellPath(k.cell), mesh.name, V(origin), ((int)k.cast).ToString(CultureInfo.InvariantCulture), k.receive ? "1" : "0",
                        k.layer.ToString(CultureInfo.InvariantCulture), ((int)k.probes).ToString(CultureInfo.InvariantCulture), ((int)k.reflections).ToString(CultureInfo.InvariantCulture),
                        k.mask.ToString(CultureInfo.InvariantCulture)));
                    foreach (var p in kv.Value)
                        lines.Add(string.Join("\t", "S", p.r.transform.root.GetSiblingIndex().ToString(CultureInfo.InvariantCulture), ChildPath(p.r.transform), p.mesh.name,
                            p.mesh.vertexCount.ToString(CultureInfo.InvariantCulture), V(p.r.transform.position), p.sub.ToString(CultureInfo.InvariantCulture), p.r.sharedMaterials[p.sub].name));
                }
                // One asset file per 24 m cell, only ever drawn (no CPU copy in a player). Not compressed: Unity's Low mesh
                // compression moved a mansion doorway soffit's shading by a grey level or two (same-frame pictures, 17 Nov 2026).
                foreach (var kv in byCell)
                {
                    if (kv.Value.Count == 0) continue;
                    string path = CellPath(kv.Key);
                    AssetDatabase.CreateAsset(kv.Value[0], path);
                    for (int i = 1; i < kv.Value.Count; i++) AssetDatabase.AddObjectToAsset(kv.Value[i], path);
                    foreach (var m in kv.Value) { var so = new SerializedObject(m); so.FindProperty("m_IsReadable").boolValue = false; so.ApplyModifiedPropertiesWithoutUndo(); }
                }
                AssetDatabase.SaveAssets();
                var sources = new HashSet<MeshRenderer>(buckets.Values.SelectMany(l => l).Select(p => p.r));
                manifest.Insert(manifest.ToString().IndexOf('\n') + 1, $"# {sources.Count} renderers ({sources.Sum(Slots)} draw slots) into {built} meshes, {vertices / 1000}k vertices; " +
                                                                   $"{lone} candidates alone in every bucket stay as they are\n");
                foreach (var line in lines) manifest.AppendLine(line);
                File.WriteAllText(ManifestPath, manifest.ToString());
                AssetDatabase.ImportAsset(ManifestPath);
                long bytes = Directory.GetFiles(Folder, "Cell_*.asset").Sum(f => new FileInfo(f).Length);
                log.AppendLine($"{rules}: {sources.Count} renderers ({sources.Sum(Slots)} slots) into {built} meshes in {byCell.Count(c => c.Value.Count > 0)} files, " +
                               $"{vertices / 1000}k vertices, {bytes / 1048576.0:F1} MB on disk; {lone} candidates alone in every bucket");
                log.AppendLine("  left out: " + string.Join(", ", sel.why.OrderByDescending(k => k.Value).Select(k => $"{k.Key} {k.Value}")));
                log.AppendLine("  merged by root group: " + string.Join(", ", sources.GroupBy(r => RootGroup(r.transform)).OrderByDescending(g => g.Count()).Take(16)
                    .Select(g => $"{g.Key} {g.Count()}")));
                // The scene itself is not saved: the processor applies the manifest at load. Check it applies cleanly here.
                var result = Apply(scene, false);
                log.AppendLine($"  applied to the open scene: {result}");
            }
            catch (Exception e) { log.AppendLine("FAILED: " + e); }
            finally
            {
                if (setup.Length > 0 && Array.TrueForAll(setup, x => !string.IsNullOrEmpty(x.path))) EditorSceneManager.RestoreSceneManagerSetup(setup);
            }
            Directory.CreateDirectory(ReportFolder);
            File.WriteAllText(ReportFolder + "/merge_generate.txt", log.ToString());
            Debug.Log("[LoadDrawMerge] generate\n" + log);
        }

        static string CellPath(Vector3Int c) => $"{Folder}/Cell_{c.x}_{c.y}_{c.z}.asset";
        static string V(Vector3 p) => string.Format(CultureInfo.InvariantCulture, "{0:0.###},{1:0.###},{2:0.###}", p.x, p.y, p.z);
        static string HierarchyPath(Transform t) { var parts = new List<string>(); for (var at = t; at; at = at.parent) parts.Add(at.name); parts.Reverse(); return string.Join("/", parts); }

        static string ChildPath(Transform t)
        {
            var indices = new List<int>();
            for (var at = t; at.parent != null; at = at.parent) indices.Add(at.GetSiblingIndex());
            indices.Reverse();
            return string.Join("/", indices);
        }

        // URP Lit and Simple Lit read tangents only for a normal map (or Lit's parallax); other shaders keep them.
        static bool NeedsTangents(Material material)
        {
            if (!material.shader.name.StartsWith("Universal Render Pipeline/")) return true;
            return material.IsKeywordEnabled("_NORMALMAP") || material.IsKeywordEnabled("_PARALLAXMAP") ||
                   (material.HasProperty("_BumpMap") && material.GetTexture("_BumpMap"));
        }

        sealed class MeshData { public Vector3[] v, n; public Vector4[] t; public Vector2[] uv; public Color32[] c; }

        // The pieces' submeshes moved into the cell's frame: positions, normals, tangents (if the material reads them), first
        // UVs and vertex colours (the exterior finish keeps its bake there; white where a piece has none, which is plain Lit).
        static Mesh Combine(List<Piece> pieces, Vector3 origin, bool tangents, Dictionary<Mesh, MeshData> cache)
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var t = new List<Vector4>(); var uv = new List<Vector2>(); var col = new List<Color32>();
            var tris = new List<int>();
            foreach (var p in pieces)
                if (!cache.ContainsKey(p.mesh)) cache[p.mesh] = new MeshData { v = p.mesh.vertices, n = p.mesh.normals, t = p.mesh.tangents, uv = p.mesh.uv, c = p.mesh.colors32 };
            bool anyColour = pieces.Any(p => cache[p.mesh].c.Length > 0);
            foreach (var p in pieces)
            {
                var d = cache[p.mesh];
                var matrix = Matrix4x4.Translate(-origin) * p.r.localToWorldMatrix;
                bool flip = matrix.determinant < 0f;
                var normalMatrix = matrix.inverse.transpose;
                var idx = p.mesh.GetTriangles(p.sub);
                var remap = new Dictionary<int, int>();
                int Map(int i)
                {
                    if (remap.TryGetValue(i, out int o)) return o;
                    o = v.Count; remap[i] = o;
                    v.Add(matrix.MultiplyPoint3x4(d.v[i]));
                    n.Add(d.n.Length > i ? normalMatrix.MultiplyVector(d.n[i]).normalized : Vector3.up);
                    if (tangents)
                    {
                        if (d.t.Length > i) { var tw = matrix.MultiplyVector(d.t[i]).normalized; t.Add(new Vector4(tw.x, tw.y, tw.z, d.t[i].w * (flip ? -1f : 1f))); }
                        else t.Add(new Vector4(1, 0, 0, 1));
                    }
                    uv.Add(d.uv.Length > i ? d.uv[i] : Vector2.zero);
                    if (anyColour) col.Add(d.c.Length > i ? d.c[i] : new Color32(255, 255, 255, 255));
                    return o;
                }
                for (int i = 0; i < idx.Length; i += 3)
                {
                    int a = Map(idx[i]), b = Map(idx[i + 1]), c = Map(idx[i + 2]);
                    if (flip) { tris.Add(a); tris.Add(c); tris.Add(b); } else { tris.Add(a); tris.Add(b); tris.Add(c); }
                }
            }
            if (tris.Count == 0) return null;
            var mesh = new Mesh { indexFormat = v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, uv);
            if (tangents) mesh.SetTangents(t);
            if (anyColour) mesh.SetColors(col);
            mesh.SetTriangles(tris, 0); mesh.RecalculateBounds();
            return mesh;
        }

        // ------------------------------------------------------------------ apply (the processor)

        public sealed class Result
        {
            public readonly List<MeshRenderer> merged = new List<MeshRenderer>(), sources = new List<MeshRenderer>();
            public int cells, staleCells, staleLines;
            public override string ToString() => $"{merged.Count} of {cells} merged meshes in, {sources.Count} pieces switched off; {staleCells} meshes left out " +
                                                 $"because {staleLines} of their pieces changed since Generate";
        }

        sealed class Cell
        {
            public string asset, mesh; public Vector3 origin; public ShadowCastingMode cast; public bool receive; public int layer;
            public LightProbeUsage probes; public ReflectionProbeUsage reflections; public uint mask;
            public readonly List<(int root, string path, string mesh, int vertices, Vector3 at, int sub, string material)> sources =
                new List<(int, string, string, int, Vector3, int, string)>();
        }

        static List<Cell> ReadManifest()
        {
            var cells = new List<Cell>();
            if (!File.Exists(ManifestPath)) return cells;
            Cell current = null;
            foreach (var line in File.ReadAllLines(ManifestPath))
            {
                if (line.Length == 0 || line[0] == '#') continue;
                var p = line.Split('\t');
                if (p[0] == "M" && p.Length == 10)
                {
                    current = new Cell
                    {
                        asset = p[1], mesh = p[2], origin = ParseV(p[3]), cast = (ShadowCastingMode)int.Parse(p[4], CultureInfo.InvariantCulture), receive = p[5] == "1",
                        layer = int.Parse(p[6], CultureInfo.InvariantCulture), probes = (LightProbeUsage)int.Parse(p[7], CultureInfo.InvariantCulture),
                        reflections = (ReflectionProbeUsage)int.Parse(p[8], CultureInfo.InvariantCulture), mask = uint.Parse(p[9], CultureInfo.InvariantCulture),
                    };
                    cells.Add(current);
                }
                else if (p[0] == "S" && p.Length == 8 && current != null)
                    current.sources.Add((int.Parse(p[1], CultureInfo.InvariantCulture), p[2], p[3], int.Parse(p[4], CultureInfo.InvariantCulture), ParseV(p[5]),
                        int.Parse(p[6], CultureInfo.InvariantCulture), p[7]));
            }
            return cells;
        }

        static Vector3 ParseV(string s)
        {
            var xyz = s.Split(',');
            return new Vector3(float.Parse(xyz[0], CultureInfo.InvariantCulture), float.Parse(xyz[1], CultureInfo.InvariantCulture), float.Parse(xyz[2], CultureInfo.InvariantCulture));
        }

        /// <summary>
        /// Puts the merged meshes into a scene as it is built or loaded: every source piece must still be the same mesh (name and
        /// vertex count) in the same place with the same material and renderer settings, or its mesh stays out; a piece in any
        /// mesh that stays out keeps drawing itself, so every mesh it is in stays out too (no piece is ever half drawn twice).
        /// </summary>
        public static Result Apply(Scene scene, bool building)
        {
            var result = new Result();
            var cells = ReadManifest();
            result.cells = cells.Count;
            if (cells.Count == 0) return result;
            var roots = scene.GetRootGameObjects();
            var found = new Dictionary<string, MeshRenderer>();
            MeshRenderer Find(int root, string path)
            {
                string key = root + "|" + path;
                if (found.TryGetValue(key, out var hit)) return hit;
                MeshRenderer r = null;
                if (root >= 0 && root < roots.Length)
                {
                    var t = roots[root].transform; bool ok = true;
                    if (path.Length > 0)
                        foreach (var s in path.Split('/'))
                        {
                            if (!int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int i) || i < 0 || i >= t.childCount) { ok = false; break; }
                            t = t.GetChild(i);
                        }
                    if (ok) t.TryGetComponent(out r);
                }
                return found[key] = r;
            }
            var bad = new bool[cells.Count];
            var cellsOf = new Dictionary<MeshRenderer, List<int>>();
            for (int c = 0; c < cells.Count; c++)
            {
                var cell = cells[c]; Material material = null;
                foreach (var s in cell.sources)
                {
                    var r = Find(s.root, s.path);
                    bool ok = r != null && r.enabled && r.gameObject.activeInHierarchy && r.TryGetComponent<MeshFilter>(out var f) && f.sharedMesh != null &&
                              f.sharedMesh.name == s.mesh && f.sharedMesh.vertexCount == s.vertices && (r.transform.position - s.at).sqrMagnitude < .02f * .02f;
                    if (ok)
                    {
                        var mats = r.sharedMaterials;
                        ok = s.sub < mats.Length && mats[s.sub] != null && mats[s.sub].name == s.material && (material == null || mats[s.sub] == material) &&
                             r.shadowCastingMode == cell.cast && r.receiveShadows == cell.receive && r.gameObject.layer == cell.layer &&
                             r.lightProbeUsage == cell.probes && r.reflectionProbeUsage == cell.reflections && r.renderingLayerMask == cell.mask;
                        if (ok) material = mats[s.sub];
                    }
                    if (!ok) { bad[c] = true; result.staleLines++; }
                    if (r != null) { if (!cellsOf.TryGetValue(r, out var list)) cellsOf[r] = list = new List<int>(); list.Add(c); }
                }
            }
            // The merged meshes themselves (a missing one counts as changed).
            var meshes = new Dictionary<string, Dictionary<string, Mesh>>();
            var meshOf = new Mesh[cells.Count];
            for (int c = 0; c < cells.Count; c++)
            {
                if (bad[c]) continue;
                var cell = cells[c];
                if (!meshes.TryGetValue(cell.asset, out var inFile))
                    meshes[cell.asset] = inFile = AssetDatabase.LoadAllAssetsAtPath(cell.asset).OfType<Mesh>().GroupBy(m => m.name).ToDictionary(g => g.Key, g => g.First());
                if (inFile.TryGetValue(cell.mesh, out var mesh)) meshOf[c] = mesh; else bad[c] = true;
            }
            // A piece in a mesh that stays out keeps drawing itself, so every other mesh it is in stays out too.
            for (bool changed = true; changed;)
            {
                changed = false;
                foreach (var list in cellsOf.Values)
                    if (list.Any(i => bad[i]) && !list.All(i => bad[i])) { foreach (int i in list) if (!bad[i]) { bad[i] = true; changed = true; } }
            }
            var holder = new GameObject(RootName);
            SceneManager.MoveGameObjectToScene(holder, scene);
            for (int c = 0; c < cells.Count; c++)
            {
                if (bad[c]) { result.staleCells++; continue; }
                var cell = cells[c];
                var first = Find(cell.sources[0].root, cell.sources[0].path);
                var go = new GameObject(cell.mesh) { layer = cell.layer };
                go.transform.SetParent(holder.transform, false); go.transform.position = cell.origin;
                // Static for the scene steps after this one (the mist list takes Occludee Static pieces); not in the occlusion bake,
                // so drawn as a dynamic piece the baked occluders still hide.
                GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.OccludeeStatic);
                go.AddComponent<MeshFilter>().sharedMesh = meshOf[c];
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = first.sharedMaterials[cell.sources[0].sub];
                mr.shadowCastingMode = cell.cast; mr.receiveShadows = cell.receive; mr.lightProbeUsage = cell.probes; mr.reflectionProbeUsage = cell.reflections;
                mr.renderingLayerMask = cell.mask; mr.allowOcclusionWhenDynamic = true;
                result.merged.Add(mr);
            }
            // Every mesh a piece is in went in (the loop above made it all or none): it stops drawing itself.
            foreach (var kv in cellsOf)
            {
                if (kv.Value.Any(i => bad[i])) continue;
                kv.Key.enabled = false; result.sources.Add(kv.Key);
            }
            return result;
        }
    }

    /// <summary>Puts LoadDrawMerge's merged meshes into Detroit as it is built or loaded in Play mode (desktop only).</summary>
    public sealed class LoadDrawMergeProcessor : UnityEditor.Build.IProcessSceneWithReport
    {
        // After the moon-shadowed casters (90) and the heavy props' Mesh LODs (120), whose results it was made against; before
        // the mist list (200), which takes the merged meshes in.
        public int callbackOrder => 130;

        /// <summary>Last processing per map (tests, probes).</summary>
        public static readonly Dictionary<string, LoadDrawMerge.Result> LastRun = new Dictionary<string, LoadDrawMerge.Result>();

        public void OnProcessScene(Scene scene, UnityEditor.Build.Reporting.BuildReport report)
        {
            if (scene.name != LoadDrawMerge.Map || Environment.GetEnvironmentVariable("PH_NO_LOAD_MERGE") == "1") return;
            // Phones keep their own budget (memory first) and are not measured with it yet.
            bool phone = report != null ? report.summary.platform == BuildTarget.Android || report.summary.platform == BuildTarget.iOS
                : !ProjectHollywood.Config.RuntimePlayerSettings.DesktopDisplay;
            if (phone || !File.Exists(LoadDrawMerge.ManifestPath)) return;
            var result = LoadDrawMerge.Apply(scene, report != null);
            LastRun[scene.name] = result;
            if (report != null || result.staleCells > 0) Debug.Log($"[LoadDrawMerge] {scene.name}: {result}" + (result.staleCells > 0 ? " (re-run LoadDrawMerge.Generate)" : ""));
        }
    }
}
#endif
