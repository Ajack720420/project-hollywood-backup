#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering.Universal;

namespace ProjectHollywood.Editor.Tests
{
    // Opt-in survey for the 2026-10-29 model upgrade pass, on both receipts maps. Every visible renderer near the
    // playable navmesh is scored for how primitive it looks on camera (primitive/box mesh, all-axis-aligned normals,
    // no albedo texture), weighted by its size and how close it sits to the routes; renderers are grouped by name
    // pattern so 40 copies of one placeholder rank as one problem. The top patterns each get one auto-framed close-up.
    // Output: Recordings/ModelUpgrade_2026-10-29/<map>/<MU_LABEL>/ (survey.txt + shots).
    public sealed class ModelUpgradeSurvey
    {
        static readonly string[] Primitives = { "Cube", "Cylinder", "Sphere", "Capsule", "Plane", "Quad" };
        public static string Folder(string map, string label) => Path.GetFullPath(Path.Combine(Application.dataPath, "../Recordings/ModelUpgrade_2026-10-29", map, label));

        [Test, Explicit] public void SurveyDetroit() => Survey("Detroit", "Assets/_Project/Scenes/DetroitNeighborhood.unity");
        [Test, Explicit] public void SurveyWhiteParty() => Survey("WhiteParty", "Assets/_Project/Scenes/WhiteParty.unity");

        // Lists every mesh renderer (enabled or not) whose scene path matches MU_FIND (regex) in MU_SCENE (Detroit|WhiteParty).
        [Test, Explicit]
        public void FindRenderers()
        {
            bool wp = System.Environment.GetEnvironmentVariable("MU_SCENE") == "WhiteParty";
            var scene = EditorSceneManager.OpenScene(wp ? "Assets/_Project/Scenes/WhiteParty.unity" : "Assets/_Project/Scenes/DetroitNeighborhood.unity", OpenSceneMode.Single);
            // MU_FIND = "label=regex||label=regex"; each regex is matched against "<scene path> #<material names>".
            foreach (var query in (System.Environment.GetEnvironmentVariable("MU_FIND") ?? "find=Stoop").Split(new[] { "||" }, System.StringSplitOptions.RemoveEmptyEntries))
            {
                int eq = query.IndexOf('='); string label = query.Substring(0, eq);
                var rx = new System.Text.RegularExpressions.Regex(query.Substring(eq + 1), System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                var sb = new StringBuilder(); int hits = 0;
                foreach (var root in scene.GetRootGameObjects())
                    foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
                    {
                        var t = r.transform; string path = t.name; for (var p = t.parent; p; p = p.parent) path = p.name + "/" + path;
                        if (!rx.IsMatch(path + " #" + string.Join(",", r.sharedMaterials.Select(x => x ? x.name : "-")))) continue;
                        if (++hits > 400) continue;
                        var f = r.GetComponent<MeshFilter>(); var mesh = f ? f.sharedMesh : null; var b = r.bounds;
                        var m = r.sharedMaterial;
                        string tex = m && m.HasProperty("_BaseMap") && m.GetTexture("_BaseMap") ? m.GetTexture("_BaseMap").name : "-";
                        sb.AppendLine($"{(r.enabled && r.gameObject.activeInHierarchy ? "ON " : "off")} {path}\n      mesh {(mesh ? mesh.name : "-")} v{(mesh ? mesh.vertexCount : 0)} | {string.Join(", ", r.sharedMaterials.Select(x => x ? x.name : "-"))} tex {tex} col {(m && m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor").ToString("F2") : "-")} | size {b.size:F2} at {b.center:F2} | rot {t.eulerAngles:F0} scale {t.lossyScale:F2}");
                    }
                sb.Insert(0, $"{hits} matches\n");
                Directory.CreateDirectory(Folder(wp ? "WhiteParty" : "Detroit", "find"));
                File.WriteAllText(Path.Combine(Folder(wp ? "WhiteParty" : "Detroit", "find"), label + ".txt"), sb.ToString());
            }
        }

        // Ad-hoc review shots: MU_VIEWS = "name:ex,ey,ez>ax,ay,az;..." in MU_SCENE, saved under <map>/<MU_LABEL>_inspection|_night.
        [Test, Explicit]
        public void ShootViews()
        {
            bool wp = System.Environment.GetEnvironmentVariable("MU_SCENE") == "WhiteParty";
            EditorSceneManager.OpenScene(wp ? "Assets/_Project/Scenes/WhiteParty.unity" : "Assets/_Project/Scenes/DetroitNeighborhood.unity", OpenSceneMode.Single);
            Vector3 P(string s) { var v = s.Split(',').Select(x => float.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray(); return new Vector3(v[0], v[1], v[2]); }
            var shots = (System.Environment.GetEnvironmentVariable("MU_VIEWS") ?? "").Split(new[] { ';' }, System.StringSplitOptions.RemoveEmptyEntries)
                .Select(v => { var nameRest = v.Split(':'); var ends = nameRest[1].Split('>'); return (nameRest[0], P(ends[0]), P(ends[1])); }).ToList();
            ModelUpgradeReview.Shoot(wp ? "WhiteParty" : "Detroit", System.Environment.GetEnvironmentVariable("MU_LABEL") ?? "views", shots, wp ? 2.5f : 1f);
        }

        // Round 3: how much of each undressed White Party city-block face the play area sees, plus a view of each face that
        // scores at least 10 from its best-placed viewer (MU_LABEL, default city_before). Writes city_backs.txt and
        // city_backs_views.txt (the MU_VIEWS string for matched after shots).
        [Test, Explicit]
        public void CityBacksSurvey()
        {
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/WhiteParty.unity", OpenSceneMode.Single);
            var scores = ProjectHollywood.Editor.WhiteParty.WhitePartyVisualPolish.ScoreCityBacks().OrderByDescending(s => s.score).ToList();
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../Recordings/ModelUpgrade_2026-10-29/WhiteParty"));
            Directory.CreateDirectory(dir);
            File.WriteAllLines(Path.Combine(dir, "city_backs.txt"), scores.Select(s => $"block {s.face.block:00} side {s.face.side} score {s.score,6} len {s.face.len:F1} h {s.face.height:F0} mid {s.face.P(s.face.len * .5f, 0, 0):F1} best eye {s.bestEye:F1}"));
            var views = scores.Where(s => s.score >= 10).Select(s =>
            {
                var at = s.face.P(s.face.len * .5f, Mathf.Min(s.face.height * .5f, s.bestEye.y + 6f), 0);
                return ($"b{s.face.block:00}s{s.face.side}_{s.score}", s.bestEye, at);
            }).ToList();
            string F(Vector3 v) => $"{v.x.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)},{v.y.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)},{v.z.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)}";
            File.WriteAllText(Path.Combine(dir, "city_backs_views.txt"), string.Join(";", views.Select(v => $"{v.Item1}:{F(v.Item2)}>{F(v.at)}")));
            ModelUpgradeReview.Shoot("WhiteParty", System.Environment.GetEnvironmentVariable("MU_LABEL") ?? "city_before", views, 2.5f);
        }

        // Matched city-back pairs in one process: each dressed face from its nearest clear standing spot, first with the new
        // facades hidden and the builder's own city bodies back on (before), then as saved (after). Nothing is saved.
        [Test, Explicit]
        public void CityBacksBeforeAfter()
        {
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/WhiteParty.unity", OpenSceneMode.Single);
            var scores = ProjectHollywood.Editor.WhiteParty.WhitePartyVisualPolish.ScoreCityBacks();
            var chosen = scores.Where(s => s.score >= ProjectHollywood.Editor.WhiteParty.WhitePartyVisualPolish.CityBackThreshold).OrderByDescending(s => s.score).ToList();
            var views = chosen.Select(s => ($"b{s.face.block:00}s{s.face.side}", s.nearEye, s.face.P(s.face.len * .5f, Mathf.Min(s.face.height * .45f, s.nearEye.y + 7f), 0))).ToList();
            // Two limestone-faced fronts (the ashlar texture change): the Albemarle on 360th and block 03 by the west gate.
            views.Add(("front_b11_albemarle", new Vector3(57f, 1.7f, 1.5f), new Vector3(63f, 9f, 9.5f)));
            views.Add(("front_b03_west", new Vector3(-71f, 1.7f, -2.5f), new Vector3(-77f, 8f, -9.5f)));
            var group = GameObject.Find(ProjectHollywood.Editor.WhiteParty.WhitePartyVisualPolish.CityBacksGroup) ?? throw new System.InvalidOperationException("No dressed city backs in the saved scene.");
            var city = GameObject.Find("13 The city all round").transform;
            var filters = Enumerable.Range(0, 3).Select(i => city.Find("City facades " + i).GetComponent<MeshFilter>()).ToArray();
            var saved = filters.Select(f => f.sharedMesh).ToArray();
            var limestone = ProjectHollywood.Editor.WhiteParty.WhitePartyVisualPolish.CityLimestone; var upgraded = new Material(limestone);
            group.SetActive(false);
            for (int i = 0; i < 3; i++) filters[i].sharedMesh = ProjectHollywood.Editor.WhiteParty.WhitePartyVisualPolish.OriginalCityBody(i);
            // The builder's own state of the limestone (Concrete035), exactly as ArchitectureMaterials sets it.
            typeof(ProjectHollywood.Editor.WhiteParty.WhitePartyBuilder).GetMethod("FlintPbr", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)
                .Invoke(null, new object[] { "CityLimestoneAshlar", "Concrete035", new Color(.8f, .76f, .68f), .5f, 1f });
            ModelUpgradeReview.Shoot("WhiteParty", "city2_before", views, 2.5f);
            group.SetActive(true); limestone.CopyPropertiesFromMaterial(upgraded); Object.DestroyImmediate(upgraded);
            for (int i = 0; i < 3; i++) filters[i].sharedMesh = saved[i];
            ModelUpgradeReview.Shoot("WhiteParty", "city2_after", views, 2.5f);
        }

        // Every collider and renderer within MU_NEAR = "x,y,z,r;x,y,z,r" (one file per point) in MU_SCENE.
        [Test, Explicit]
        public void NearPoints()
        {
            bool wp = System.Environment.GetEnvironmentVariable("MU_SCENE") == "WhiteParty";
            var scene = EditorSceneManager.OpenScene(wp ? "Assets/_Project/Scenes/WhiteParty.unity" : "Assets/_Project/Scenes/DetroitNeighborhood.unity", OpenSceneMode.Single);
            Physics.SyncTransforms();
            var all = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Component>(true)).Where(c => c is Collider || c is MeshRenderer).ToArray();
            int n = 0;
            foreach (var spec in (System.Environment.GetEnvironmentVariable("MU_NEAR") ?? "0,0,0,2").Split(';'))
            {
                var v = spec.Split(',').Select(x => float.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                var p = new Vector3(v[0], v[1], v[2]); float rad = v[3];
                var sb = new StringBuilder($"Near {p} r {rad}\n");
                foreach (var c in all)
                {
                    var b = c is Collider col ? col.bounds : ((Renderer)c).bounds;
                    if (b.SqrDistance(p) > rad * rad) continue;
                    var t = c.transform; string path = t.name; for (var q = t.parent; q && path.Length < 260; q = q.parent) path = q.name + "/" + path;
                    string what = c is Collider cc ? $"{c.GetType().Name}{(cc.isTrigger ? " trigger" : "")}{(cc.enabled ? "" : " off")}" : $"Renderer{(((Renderer)c).enabled ? "" : " off")} {(c.TryGetComponent<MeshFilter>(out var mf) && mf.sharedMesh ? mf.sharedMesh.name : "-")} {(((Renderer)c).sharedMaterial ? ((Renderer)c).sharedMaterial.name : "-")}";
                    sb.AppendLine($"  {what} | size {b.size:F2} at {b.center:F2} rot {t.eulerAngles:F0} | {path}");
                }
                Directory.CreateDirectory(Folder(wp ? "WhiteParty" : "Detroit", "find"));
                File.WriteAllText(Path.Combine(Folder(wp ? "WhiteParty" : "Detroit", "find"), $"near_{n++}.txt"), sb.ToString());
            }
        }

        sealed class Row
        {
            public Renderer r; public string pattern, group, kind; public float score, area, navDist; public float boxy; public int verts;
        }

        static void Survey(string map, string scenePath)
        {
            var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            Physics.SyncTransforms();
            string label = System.Environment.GetEnvironmentVariable("MU_LABEL") is { Length: > 0 } l ? l : "survey";
            int shots = int.TryParse(System.Environment.GetEnvironmentVariable("MU_SHOTS"), out var s) ? s : 36;
            string dir = Folder(map, label);
            Directory.CreateDirectory(dir);
            var nav = LoadNavigation(scene.name);
            var probe = NavMesh.SamplePosition(Vector3.zero, out _, 500f, NavMesh.AllAreas);
            var rows = new List<Row>();
            int total = 0;
            foreach (var root in scene.GetRootGameObjects())
                foreach (var r in root.GetComponentsInChildren<MeshRenderer>(false))
                {
                    if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
                    var f = r.GetComponent<MeshFilter>(); if (!f || !f.sharedMesh) continue;
                    total++;
                    var mesh = f.sharedMesh; var b = r.bounds;
                    float maxSide = Mathf.Max(b.size.x, b.size.y, b.size.z);
                    float minSide = Mathf.Min(b.size.x, b.size.y, b.size.z);
                    if (maxSide > 30f || maxSide < .25f) continue;   // ground/streets/whole buildings, or crumbs
                    if (minSide < .15f && maxSide > 1.2f) continue;   // slabs: floors, walls, ceilings, lawns, doors - surfaces, not props
                    if (r.transform.root.name.StartsWith("23 Draw merge")) continue;   // merged cells of many small pieces
                    var m = r.sharedMaterial; if (!m) continue;
                    if (m.renderQueue >= 2500 || m.name.Contains("Glass") || m.name.Contains("glass")) continue;
                    bool textured = r.sharedMaterials.Any(x => x && ((x.HasProperty("_BaseMap") && x.GetTexture("_BaseMap")) || (x.HasProperty("_MainTex") && x.GetTexture("_MainTex"))));
                    bool emissive = m.IsKeywordEnabled("_EMISSION");
                    if (emissive && !textured && maxSide < 2f) continue;   // lenses, LED strips, signs' glow
                    bool primitive = Primitives.Contains(mesh.name) || mesh.name.StartsWith("Block_") || mesh.vertexCount <= 24;
                    float boxy = Boxiness(mesh);
                    float prim = (primitive ? 1f : 0f) + (boxy > .97f ? .6f : boxy > .9f ? .3f : 0f) + (!textured ? .7f : 0f);
                    if (prim < .7f) continue;
                    if (!NavMesh.SamplePosition(b.center, out var hit, 10f, NavMesh.AllAreas)) continue;
                    float navD = Mathf.Max(0f, Vector3.Distance(hit.position, b.ClosestPoint(hit.position)));
                    float area = Mathf.Min(40f, 2f * (b.size.x * b.size.y + b.size.y * b.size.z + b.size.x * b.size.z));
                    string kind = (primitive ? "prim " : "") + (boxy > .97f ? "boxy " : "") + (!textured ? "flat" : "");
                    rows.Add(new Row
                    {
                        r = r, pattern = Pattern(r.transform), group = Group(r.transform), kind = kind.Trim(), boxy = boxy, verts = mesh.vertexCount,
                        area = area, navDist = navD, score = prim * area / (1f + navD / 3f),
                    });
                }

            var sb = new StringBuilder();
            sb.AppendLine($"{map}: visible mesh renderers {total}; primitive/boxy/flat near the navmesh {rows.Count} (navmesh loaded: {probe})");
            var patterns = rows.GroupBy(x => x.pattern).Select(g => (key: g.Key, rows: g.OrderByDescending(x => x.score).ToList(), score: g.OrderByDescending(x => x.score).Take(8).Sum(x => x.score)))
                .OrderByDescending(g => g.score).ToList();
            int rank = 0;
            foreach (var g in patterns.Take(160))
            {
                var top = g.rows[0];
                sb.AppendLine($"#{++rank,3} score {g.score,7:F0}  x{g.rows.Count,-4} {g.key}   [{top.kind}] v{top.verts} boxy {top.boxy:F2} nav {top.navDist:F1}m  {top.r.bounds.size:F2} at {top.r.bounds.center:F1}  mat {top.r.sharedMaterial.name}");
                sb.AppendLine($"        {top.group}");
            }
            File.WriteAllText(Path.Combine(dir, "survey.txt"), sb.ToString());

            var go = new GameObject("Survey camera");
            var cam = go.AddComponent<Camera>(); cam.enabled = false; cam.allowHDR = true; cam.fieldOfView = 55f; cam.nearClipPlane = .05f; cam.farClipPlane = 250f;
            go.AddComponent<UniversalAdditionalCameraData>().renderPostProcessing = true;
            var work = new GameObject("Work light").AddComponent<Light>(); work.type = LightType.Directional; work.intensity = 1.3f; work.shadows = LightShadows.Soft;
            var rt = new RenderTexture(640, 360, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            var tex = new Texture2D(640, 360, TextureFormat.RGB24, false);
            try
            {
                for (int i = 0; i < Mathf.Min(shots, patterns.Count); i++)
                {
                    var target = patterns[i].rows[0].r;
                    if (!Frame(target, out var eye, out var at)) continue;
                    go.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(at - eye));
                    work.transform.rotation = Quaternion.LookRotation((at - eye).normalized * .6f + Vector3.down * .8f + go.transform.right * .4f);
                    cam.targetTexture = rt; cam.Render(); cam.Render();
                    var prev = RenderTexture.active; RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, 640, 360), 0, 0); tex.Apply(); RenderTexture.active = prev;
                    File.WriteAllBytes(Path.Combine(dir, $"r{i + 1:00}_{Safe(patterns[i].key)}.jpg"), tex.EncodeToJPG(82));
                }
            }
            finally { cam.targetTexture = null; Object.DestroyImmediate(go); Object.DestroyImmediate(work.gameObject); rt.Release(); Object.DestroyImmediate(rt); Object.DestroyImmediate(tex); nav.Remove(); }
            Debug.Log($"[ModelUpgradeSurvey] {map}: {rows.Count} rows, {patterns.Count} patterns -> {dir}");
        }

        // The saved player navigation (runtime BotNavigationWorld adds it on load; edit mode has none).
        public static NavMeshDataInstance LoadNavigation(string sceneName)
        {
            var data = Resources.Load<NavMeshData>("Navigation/" + sceneName);
            return data ? NavMesh.AddNavMeshData(data) : default;
        }

        // A standing eye on the navmesh near the piece, with a clear line to it; falls back to a raised 3/4 view.
        public static bool Frame(Renderer target, out Vector3 eye, out Vector3 at)
        {
            var b = target.bounds; at = b.center;
            float d = Mathf.Clamp(b.extents.magnitude * 2.2f, 2.2f, 16f);
            for (int k = 0; k < 12; k++)
            {
                float yaw = k * 30f + 15f;
                var guess = at + Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * d;
                if (!NavMesh.SamplePosition(guess, out var hit, 3f, NavMesh.AllAreas)) continue;
                eye = hit.position + Vector3.up * 1.65f;
                if (Mathf.Abs(eye.y - at.y) > d * 1.2f) continue;
                if (Physics.Linecast(eye, at, out var block, ~0, QueryTriggerInteraction.Ignore) && !b.Contains(block.point) && Vector3.Distance(block.point, b.ClosestPoint(block.point)) > .35f) continue;
                return true;
            }
            eye = at + new Vector3(.7f, .8f, .7f).normalized * d;
            return true;
        }

        static float Boxiness(Mesh mesh)
        {
            var n = mesh.normals; if (n.Length == 0) return 0f;
            int step = Mathf.Max(1, n.Length / 1500), count = 0, axis = 0;
            for (int i = 0; i < n.Length; i += step)
            {
                var v = n[i]; count++;
                if (Mathf.Max(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z)) > .995f) axis++;
            }
            return count == 0 ? 0f : axis / (float)count;
        }

        // Name with digits, "(Clone)" and "(n)" stripped, plus the parent's stripped name: copies rank together.
        static string Pattern(Transform t)
        {
            string Clean(string s) => new string(s.Replace("(Clone)", "").Where(c => !char.IsDigit(c)).ToArray()).Replace("()", "").Trim(' ', '_', '-', '.');
            return (t.parent ? Clean(t.parent.name) + " > " : "") + Clean(t.name);
        }

        static string Group(Transform t)
        {
            var chain = new List<Transform>();
            for (var p = t; p; p = p.parent) chain.Add(p);
            chain.Reverse();
            return string.Join(" / ", chain.Take(Mathf.Min(4, chain.Count)).Select(c => c.name));
        }

        static string Safe(string s)
        {
            var c = new string(s.Select(ch => char.IsLetterOrDigit(ch) ? ch : '_').ToArray());
            while (c.Contains("__")) c = c.Replace("__", "_");
            return c.Length > 48 ? c.Substring(0, 48) : c;
        }
    }
}
#endif
