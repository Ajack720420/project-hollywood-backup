#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor
{
    /// <summary>
    /// Static pieces that lie wholly in other pieces' moon shadow stop casting (Detroit and the After-Party; the White Party
    /// does this in its own phone pass). The moon is the only light with shadows and it never turns, so such a piece adds
    /// nothing to the shadow map: every ray from a point it would shade goes on through it into a caster that already shades
    /// that point. Indoors this is most of the furniture, and the moon's shadow pass was half or more of a room's draw calls
    /// (club, mansion, dispensary). The test is the White Party's (WhitePartyPhonePass.Moonlight): the casters' own
    /// triangles as temporary colliders, many points on the piece and round them, blockers within 15 m, pieces up to 4 m,
    /// and pieces switched off are left out of the blockers and re-tested until nothing changes.
    ///
    /// The scenes are not edited (their files carry other work): Find writes a list per map to Generated/MoonShadowedCasters,
    /// and MoonShadowedCastersProcessor switches those pieces' shadows off as the scene is built or loaded in Play mode,
    /// after checking each one is still the same piece in the same place. Re-run Find after a map's pieces change.
    /// </summary>
    public static class MoonShadowedCasters
    {
        public const string Folder = "Assets/_Project/Generated/MoonShadowedCasters";
        public static readonly string[] Maps = { "DetroitNeighborhood", "AfterParty" };

        const int BlockerLayer = 31, AsideLayer = 30;
        const float MinBlocker = 1f, MaxShaded = 4f, BlockerReach = 15f, Margin = .35f;
        // ReceiptWorldPresenter hides the raid gate's fence pieces at runtime (by this root's name, not a reference).
        const string PerimeterRoot = "05 Woodland buffer and security perimeter";

        public static string ListPath(string scene) => Folder + "/" + scene + ".txt";

        // Scripts that only carry data and never move, hide or swap what is under them.
        static readonly HashSet<string> Inert = new HashSet<string> { "RecoveredModelInfo", "RecoveredPlacementInfo", "IndoorShelter" };

        [MenuItem("ProjectHollywood/Performance/Find moon-shadowed casters (Detroit + After-Party)")]
        public static void Find() => FindFor(Maps);

        /// <summary>Detroit's list only (batch: -executeMethod ProjectHollywood.Editor.MoonShadowedCasters.FindDetroit).</summary>
        public static void FindDetroit() => FindFor(new[] { "DetroitNeighborhood" });

        static void FindFor(string[] maps)
        {
            var setup = EditorSceneManager.GetSceneManagerSetup();
            var summary = new StringBuilder();
            try
            {
                foreach (var map in maps)
                {
                    var scene = EditorSceneManager.OpenScene($"Assets/_Project/Scenes/{map}.unity", OpenSceneMode.Single);
                    var started = DateTime.Now;
                    var shaded = Compute(scene, out string report);
                    Directory.CreateDirectory(Folder);
                    var sb = new StringBuilder();
                    sb.AppendLine($"# {map}: static pieces wholly in other casters' moon shadow ({DateTime.Now:yyyy-MM-dd HH:mm}). {report}");
                    sb.AppendLine("# root index <tab> child indices <tab> mesh <tab> world position");
                    foreach (var r in shaded) sb.AppendLine(Line(r));
                    File.WriteAllText(ListPath(map), sb.ToString());
                    summary.AppendLine($"{map}: {report} ({(DateTime.Now - started).TotalSeconds:0} s)");
                }
            }
            finally
            {
                if (setup.Length > 0 && Array.TrueForAll(setup, s => !string.IsNullOrEmpty(s.path))) EditorSceneManager.RestoreSceneManagerSetup(setup);
                AssetDatabase.Refresh();
            }
            Debug.Log("[MoonShadowedCasters]\n" + summary);
        }

        // ------------------------------------------------------------------ identity in the list

        static string Line(MeshRenderer r)
        {
            var t = r.transform; var indices = new List<int>();
            for (var at = t; at.parent != null; at = at.parent) indices.Add(at.GetSiblingIndex());
            indices.Reverse();
            var p = t.position;
            return string.Join("\t", t.root.GetSiblingIndex().ToString(CultureInfo.InvariantCulture), string.Join("/", indices),
                r.GetComponent<MeshFilter>().sharedMesh.name,
                string.Format(CultureInfo.InvariantCulture, "{0:0.###},{1:0.###},{2:0.###}", p.x, p.y, p.z));
        }

        /// <summary>The listed piece in this scene if it is still the same mesh in the same place, else null.</summary>
        public static MeshRenderer Resolve(GameObject[] roots, string line)
        {
            var parts = line.Split('\t');
            if (parts.Length != 4 || !int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int root) || root < 0 || root >= roots.Length) return null;
            var t = roots[root].transform;
            if (parts[1].Length > 0)
                foreach (var s in parts[1].Split('/'))
                {
                    if (!int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int i) || i < 0 || i >= t.childCount) return null;
                    t = t.GetChild(i);
                }
            if (!t.TryGetComponent<MeshRenderer>(out var r) || !t.TryGetComponent<MeshFilter>(out var f) || f.sharedMesh == null || f.sharedMesh.name != parts[2]) return null;
            var xyz = parts[3].Split(',');
            if (xyz.Length != 3) return null;
            var at = new Vector3(float.Parse(xyz[0], CultureInfo.InvariantCulture), float.Parse(xyz[1], CultureInfo.InvariantCulture), float.Parse(xyz[2], CultureInfo.InvariantCulture));
            return (t.position - at).sqrMagnitude < .02f * .02f ? r : null;
        }

        // ------------------------------------------------------------------ the test (WhitePartyPhonePass.Moonlight)

        static List<MeshRenderer> Compute(Scene scene, out string report)
        {
            var roots = scene.GetRootGameObjects();
            var moon = roots.SelectMany(g => g.GetComponentsInChildren<Light>()).Where(l => l.type == LightType.Directional && l.isActiveAndEnabled && l.shadows != LightShadows.None)
                .OrderByDescending(l => l.intensity).FirstOrDefault();
            if (!moon) { report = "no shadow-casting directional light"; return new List<MeshRenderer>(); }
            var toMoon = -moon.transform.forward;
            var lodMembers = new HashSet<Renderer>();
            foreach (var g in roots.SelectMany(r => r.GetComponentsInChildren<LODGroup>(true))) foreach (var lod in g.GetLODs()) foreach (var r in lod.renderers) if (r) lodMembers.Add(r);
            var referenced = ReferencedByScripts(roots);

            var why = new Dictionary<string, int>();
            bool No(string reason) { why[reason] = why.TryGetValue(reason, out int n) ? n + 1 : 1; return false; }
            bool Still(MeshRenderer r, out Mesh mesh)
            {
                mesh = null;
                if (!r.enabled || !r.gameObject.activeInHierarchy) return No("switched off");
                if (lodMembers.Contains(r)) return No("LOD member");
                if (r.transform.root.name == PerimeterRoot) return No("perimeter");
                if (!r.TryGetComponent<MeshFilter>(out var f) || !(mesh = f.sharedMesh)) return No("no mesh");
                if ((GameObjectUtility.GetStaticEditorFlags(r.gameObject) & StaticEditorFlags.OccludeeStatic) == 0) return No("not static");
                if (OcclusionCullingBake.Moves(r.transform)) return No("moves");
                if (r.sharedMaterials.Length == 0 || r.sharedMaterials.Any(m => !m || OcclusionBakeRules.SeeThrough(m.renderQueue) || !m.GetShaderPassEnabled("ShadowCaster"))) return No("see-through");
                for (var t = r.transform; t; t = t.parent)
                {
                    if (referenced.Contains(t.gameObject)) return No("held by " + HeldBy[t.gameObject]);
                    foreach (var c in t.GetComponents<Component>())
                        if (c is MonoBehaviour && !(c != null && Inert.Contains(c.GetType().Name)) || c is Animator || c is Animation || c is Rigidbody || c is ParticleSystem)
                            return No("under " + (c == null ? "missing script" : c.GetType().Name));
                }
                return true;
            }

            var casters = new List<(MeshRenderer r, Mesh m)>();
            foreach (var r in roots.SelectMany(g => g.GetComponentsInChildren<MeshRenderer>()))
                if ((r.shadowCastingMode == ShadowCastingMode.On || r.shadowCastingMode == ShadowCastingMode.TwoSided) && Still(r, out var m)) casters.Add((r, m));

            var temp = new GameObject("Moon blockers (temporary)") { hideFlags = HideFlags.HideAndDontSave };
            var blockerOf = new Dictionary<MeshRenderer, GameObject>();
            bool backfaces = Physics.queriesHitBackfaces;
            try
            {
                foreach (var (r, m) in casters)
                {
                    var s = r.bounds.size;
                    if (Mathf.Max(s.x, Mathf.Max(s.y, s.z)) < MinBlocker) continue;
                    var go = new GameObject("blocker") { layer = BlockerLayer, hideFlags = HideFlags.HideAndDontSave };
                    go.transform.SetParent(temp.transform, false);
                    go.transform.SetPositionAndRotation(r.transform.position, r.transform.rotation); go.transform.localScale = r.transform.lossyScale;
                    go.AddComponent<MeshCollider>().sharedMesh = m;
                    blockerOf[r] = go;
                }
                Physics.SyncTransforms();
                Physics.queriesHitBackfaces = true;
                var mask = 1 << BlockerLayer;
                var samples = new Dictionary<MeshRenderer, Vector3[]>();
                var side = Vector3.Cross(toMoon, Vector3.up).normalized; var up = Vector3.Cross(side, toMoon).normalized;
                var around = new[] { Vector3.zero, side * Margin, -side * Margin, up * Margin, -up * Margin };
                bool Shaded(MeshRenderer r, Mesh m)
                {
                    if (!samples.TryGetValue(r, out var pts)) samples[r] = pts = Samples(r, m);
                    blockerOf.TryGetValue(r, out var own);
                    int was = own ? own.layer : 0; if (own) own.layer = AsideLayer;
                    try
                    {
                        foreach (var p in pts)
                            foreach (var o in around)
                                if (!Physics.Raycast(p + o + toMoon * .02f, toMoon, BlockerReach, mask, QueryTriggerInteraction.Collide)) return false;
                        return true;
                    }
                    finally { if (own) own.layer = was; }
                }
                bool Small(MeshRenderer r) { var s = r.bounds.size; return Mathf.Max(s.x, Mathf.Max(s.y, s.z)) <= MaxShaded; }
                var shaded = new HashSet<MeshRenderer>(casters.Where(c => Small(c.r) && Shaded(c.r, c.m)).Select(c => c.r));
                int rounds = 0;
                for (; rounds < 8; rounds++)
                {
                    foreach (var r in shaded) if (blockerOf.TryGetValue(r, out var go)) go.layer = AsideLayer;
                    Physics.SyncTransforms();
                    var lost = casters.Where(c => shaded.Contains(c.r) && !Shaded(c.r, c.m)).Select(c => c.r).ToList();
                    if (lost.Count == 0) break;
                    foreach (var r in lost) { shaded.Remove(r); if (blockerOf.TryGetValue(r, out var go)) go.layer = BlockerLayer; }
                }
                var byRoot = shaded.GroupBy(r => r.transform.root.name).OrderByDescending(g => g.Count()).Take(8).Select(g => $"{g.Key} {g.Count()}");
                report = $"{shaded.Count} of {casters.Count} static casters stop casting ({blockerOf.Count} blockers, {rounds + 1} rounds): " + string.Join(", ", byRoot) +
                    ". Left out: " + string.Join(", ", why.OrderByDescending(k => k.Value).Take(25).Select(k => $"{k.Key} {k.Value}"));
                var ordered = shaded.ToList();
                ordered.Sort((a, b) => string.CompareOrdinal(Line(a), Line(b)));
                return ordered;
            }
            finally { Physics.queriesHitBackfaces = backfaces; Object.DestroyImmediate(temp); }
        }

        static readonly Dictionary<GameObject, string> HeldBy = new Dictionary<GameObject, string>();

        static HashSet<GameObject> ReferencedByScripts(GameObject[] roots)
        {
            var found = new HashSet<GameObject>(); HeldBy.Clear();
            foreach (var c in roots.SelectMany(r => r.GetComponentsInChildren<MonoBehaviour>(true)))
            {
                if (!c) continue;
                var it = new SerializedObject(c).GetIterator();
                while (it.Next(true))
                {
                    if (it.propertyType != SerializedPropertyType.ObjectReference || it.name == "m_GameObject" || it.name == "m_Script") continue;
                    var o = it.objectReferenceValue;
                    var held = o is GameObject g ? g : o is Component k ? k.gameObject : null;
                    if (held == null) continue;
                    found.Add(held);
                    if (!HeldBy.ContainsKey(held)) HeldBy[held] = c.GetType().Name;
                }
            }
            return found;
        }

        // About 34 of the piece's vertices (every n-th, plus the extreme one each way), the middles of its 24 biggest
        // triangles and its centre.
        static Vector3[] Samples(MeshRenderer r, Mesh m)
        {
            var world = r.localToWorldMatrix; var verts = m.vertices;
            var pts = new List<Vector3> { r.bounds.center };
            if (verts.Length == 0) return pts.ToArray();
            var idx = m.triangles;
            var big = Enumerable.Range(0, idx.Length / 3)
                .Select(t => (t, area: Vector3.Cross(verts[idx[t * 3 + 1]] - verts[idx[t * 3]], verts[idx[t * 3 + 2]] - verts[idx[t * 3]]).sqrMagnitude))
                .OrderByDescending(x => x.area).Take(24);
            foreach (var (t, _) in big) pts.Add(world.MultiplyPoint3x4((verts[idx[t * 3]] + verts[idx[t * 3 + 1]] + verts[idx[t * 3 + 2]]) / 3f));
            int step = Mathf.Max(1, verts.Length / 34);
            for (int i = 0; i < verts.Length; i += step) pts.Add(world.MultiplyPoint3x4(verts[i]));
            var all = verts.Select(v => world.MultiplyPoint3x4(v)).ToArray();
            pts.Add(all.OrderBy(p => p.x).First()); pts.Add(all.OrderBy(p => p.x).Last());
            pts.Add(all.OrderBy(p => p.y).First()); pts.Add(all.OrderBy(p => p.y).Last());
            pts.Add(all.OrderBy(p => p.z).First()); pts.Add(all.OrderBy(p => p.z).Last());
            return pts.ToArray();
        }
    }

    /// <summary>Switches off the shadows MoonShadowedCasters listed, as a map is built or loaded in Play mode.</summary>
    public sealed class MoonShadowedCastersProcessor : IProcessSceneWithReport
    {
        // Before the mobile grass step (100), which deletes lawn LOD objects and would shift the child indices the list uses.
        public int callbackOrder => 90;

        /// <summary>Last processing per map: pieces switched off and listed pieces no longer found as listed (tests).</summary>
        public static readonly Dictionary<string, (int off, int stale)> LastRun = new Dictionary<string, (int, int)>();

        public void OnProcessScene(Scene scene, BuildReport report)
        {
            if (Array.IndexOf(MoonShadowedCasters.Maps, scene.name) < 0) return;
            string path = MoonShadowedCasters.ListPath(scene.name);
            if (!File.Exists(path)) return;
            var roots = scene.GetRootGameObjects();
            int off = 0, stale = 0;
            foreach (var line in File.ReadAllLines(path))
            {
                if (line.Length == 0 || line[0] == '#') continue;
                var r = MoonShadowedCasters.Resolve(roots, line);
                if (r == null) { stale++; continue; }
                if (r.shadowCastingMode == ShadowCastingMode.Off) continue;
                r.shadowCastingMode = ShadowCastingMode.Off; off++;
            }
            LastRun[scene.name] = (off, stale);
            if (report != null || stale > 0)
                Debug.Log($"[MoonShadowedCasters] {scene.name}: {off} pieces in other casters' moon shadow no longer cast" +
                    (stale > 0 ? $"; {stale} listed pieces changed since the list was made (re-run Find)" : ""));
        }
    }
}
#endif
