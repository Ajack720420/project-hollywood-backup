#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Player;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.TestTools;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor.Tests
{
    // 2026-11-17: where Detroit's draw calls go in its heaviest views at High (1600x900, four moon cascades, the full ambient
    // occlusion with its normals prepass), and what each lever would take off. One solo match as Diddy, run windowed so
    // FrameTimingManager has the render thread and GPU; a probe camera (every other camera off) at the views the AI-cost
    // census found heavy. Per view: the frame as set, then one change at a time (90 frames each: draws, set-pass, triangles,
    // shadow casters, frame/main/render/GPU medians), what is drawn (seen by the camera vs only into the moon's shadow map,
    // by group, material and size x distance), and the same frame drawn as set and with each look-relevant change (time
    // stopped, TAA off for the pictures only) with the share of pixels that differ. Nothing is saved to the project: every
    // change is put back after it is measured, and the runtime merge is destroyed at the end.
    // Env: PROBE_LABEL, LEVERS_VIEWS (names to keep, comma list), LEVERS_ONLY (variant names to keep), LEVERS_PICTURES=0,
    // LEVERS_MERGE=0, LEVERS_MERGE_VERTS (6000), LEVERS_MERGE_SIZE (largest side in metres, 0 = any), LEVERS_MERGE_CELL (24),
    // LEVERS_MERGE_GROUP (child|root). Output: Recordings/DetroitDraws_2026-11-17/<label>/levers.txt and pictures.
    public sealed partial class ControllerMenuPlayTests
    {
        [UnityTest, Explicit, Timeout(3600000)]
        public IEnumerator DetroitDrawLevers()
        {
            string label = Environment.GetEnvironmentVariable("PROBE_LABEL") is { Length: > 0 } l ? l : "levers";
            string Env(string key, string fallback) => Environment.GetEnvironmentVariable(key) is { Length: > 0 } v ? v : fallback;
            bool pictures = Env("LEVERS_PICTURES", "1") != "0";
            bool merge = Env("LEVERS_MERGE", "1") != "0";
            var keepViews = Env("LEVERS_VIEWS", "").Split(',').Select(s => s.Trim()).Where(s => s.Length > 0).ToArray();
            var keepVariants = Env("LEVERS_ONLY", "").Split(',').Select(s => s.Trim()).Where(s => s.Length > 0).ToArray();
            string folder = Path.GetFullPath(Path.Combine(Application.dataPath, "../Recordings/DetroitDraws_2026-11-17", label));
            Directory.CreateDirectory(folder);
            string file = Path.Combine(folder, "levers.txt");
            var sb = new StringBuilder();
            void Flush() { try { File.WriteAllText(file, sb.ToString()); } catch (IOException) { } }
            sb.AppendLine($"== Detroit draw levers, {label} ({DateTime.Now:yyyy-MM-dd HH:mm}) {SystemInfo.processorType}, {SystemInfo.graphicsDeviceName}, " +
                          $"{SystemInfo.graphicsDeviceType}, power {SystemInfo.batteryStatus} {SystemInfo.batteryLevel:P0}, batch {Application.isBatchMode}");
            var restore = HighAt900();
            IntPtr window = IntPtr.Zero; EditorWindow gameView = null; int sizeWas = -1;
            FrameSampler sampler = null; GameObject probe = null; Camera main = null; bool mainWas = false;
            var otherCameras = new List<Camera>();
            var night = NightLightingDirector.Instance;
            RenderTexture rt = null;
            LeverMerge merged = null;
            var shadowWas = new Dictionary<Renderer, ShadowCastingMode>();
            var hidden = new List<Renderer>();
            UniversalRenderPipelineAsset pipeline = null; float distanceWas = 50f; int cascadesWas = 4, resolutionWas = 2048;
            AoSwitch ao = null;
            float timeScaleWas = 1f;
            Action cleanup = null;
            try
            {
                yield return WaitGame(1f);
                var players = new Players();
                yield return SoloStart("DetroitNeighborhood", SoloRole.Hunter, 18941, players);
                night = NightLightingDirector.Instance;
                window = Process.GetCurrentProcess().MainWindowHandle;
                if (window != IntPtr.Zero)
                {
                    ProbeWindow.ShowWindow(window, 3); ProbeWindow.SetForegroundWindow(window);
                    ProbeWindow.SetWindowPos(window, ProbeWindow.TopMost, 0, 0, 0, 0, ProbeWindow.NoMoveNoSize);
                }
                gameView = EditorWindow.GetWindow(typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView"));
                gameView.maximized = true; gameView.Focus();
                yield return WaitGame(1f);
                sizeWas = GameViewSize.Lock(gameView, 1600, 900);
                sb.AppendLine(GraphicsReport().TrimEnd());
                // The guests stand still (their brains off) so frames differ only by what is changed.
                foreach (var t in Object.FindObjectsByType<SurvivorTactics>(FindObjectsInactive.Exclude)) t.enabled = false;
                sampler = new GameObject("Levers sampler").AddComponent<FrameSampler>();

                pipeline = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
                Assert.IsNotNull(pipeline, "URP is the pipeline");
                distanceWas = pipeline.shadowDistance; cascadesWas = pipeline.shadowCascadeCount; resolutionWas = pipeline.mainLightShadowmapResolution;
                ao = new AoSwitch(pipeline);
                sb.AppendLine($"pipeline: shadows {distanceWas:0} m x{cascadesWas} at {resolutionWas}, split {pipeline.cascade4Split}, MSAA {pipeline.msaaSampleCount}, " +
                              $"ambient occlusion {(ao.Active ? ao.Form : "off")}");

                main = Camera.main; mainWas = main && main.enabled;
                foreach (var c in Object.FindObjectsByType<Camera>(FindObjectsSortMode.None)) if (c.enabled && c != main) { otherCameras.Add(c); c.enabled = false; }
                sb.AppendLine($"cameras switched off for the probe: {(main ? main.name : "no main")}, {string.Join(", ", otherCameras.Select(c => c.name))}");
                probe = new GameObject("Levers probe camera");
                var cam = probe.AddComponent<Camera>(); cam.nearClipPlane = .05f; cam.useOcclusionCulling = true; cam.allowHDR = true;
                var extra = probe.AddComponent<UniversalAdditionalCameraData>(); extra.renderPostProcessing = true;
                if (main && main.TryGetComponent<UniversalAdditionalCameraData>(out var mainExtra))
                {
                    extra.renderPostProcessing = mainExtra.renderPostProcessing; extra.antialiasing = mainExtra.antialiasing;
                    extra.requiresDepthOption = mainExtra.requiresDepthOption; extra.requiresColorOption = mainExtra.requiresColorOption;
                    extra.taaSettings = mainExtra.taaSettings;
                }
                rt = new RenderTexture(1600, 900, 24) { antiAliasing = Mathf.Max(1, pipeline.msaaSampleCount) };
                cam.targetTexture = rt;
                if (main) main.enabled = false;
                var antialiasingWas = extra.antialiasing;

                // ---- the whole scene, once
                var all = Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude).Where(r => r.enabled && r.gameObject.activeInHierarchy).ToArray();
                sb.AppendLine($"\nrenderers on: {all.Length}, casting shadows {all.Count(r => r.shadowCastingMode != ShadowCastingMode.Off)}, " +
                              $"draw slots {all.Sum(Slots)}; LOD groups {Object.FindObjectsByType<LODGroup>(FindObjectsInactive.Exclude).Length}");
                foreach (var g in all.GroupBy(SurveyRoot).Select(g => (g.Key, n: g.Count(), casters: g.Count(r => r.shadowCastingMode != ShadowCastingMode.Off), slots: g.Sum(Slots)))
                             .OrderByDescending(g => g.slots).Take(30))
                    sb.AppendLine($"  {g.slots,6} slots {g.n,6} renderers {g.casters,6} casters  {g.Key}");

                // Shadow-off sets: what a look-neutral shadow cut could leave out.
                var casters = all.Where(r => r is MeshRenderer && r.shadowCastingMode == ShadowCastingMode.On).ToArray();
                bool Height(Renderer r, float h) => r.bounds.size.y < h;
                var sets = new (string name, Renderer[] set)[]
                {
                    ("ground finish (root 28)", casters.Where(r => r.transform.root.name.StartsWith("28 Ground finish")).ToArray()),
                    ("flat, under 12 cm tall", casters.Where(r => Height(r, .12f)).ToArray()),
                    ("under 0.5 m", casters.Where(r => r.bounds.size.magnitude < .5f).ToArray()),
                    ("under 1 m", casters.Where(r => r.bounds.size.magnitude < 1f).ToArray()),
                    ("house trim", casters.Where(r => r.sharedMaterials.Any(m => m && m.name.IndexOf("Trim", StringComparison.OrdinalIgnoreCase) >= 0)).ToArray()),
                };
                foreach (var (name, set) in sets) sb.AppendLine($"  shadow-off set '{name}': {set.Length} casters, {set.Sum(Slots)} slots");
                void ShadowsOff(Renderer[] set) { foreach (var r in set) if (r && !shadowWas.ContainsKey(r)) { shadowWas[r] = r.shadowCastingMode; r.shadowCastingMode = ShadowCastingMode.Off; } }
                void ShadowsBack() { foreach (var kv in shadowWas) if (kv.Key) kv.Key.shadowCastingMode = kv.Value; shadowWas.Clear(); }
                void Cull(float size, float beyond)
                {
                    var eye = cam.transform.position;
                    foreach (var r in all)
                        if (r && r.enabled && r.bounds.size.magnitude < size && r.bounds.SqrDistance(eye) > beyond * beyond) { r.enabled = false; hidden.Add(r); }
                }
                void Uncull() { foreach (var r in hidden) if (r) r.enabled = true; hidden.Clear(); }

                if (merge)
                {
                    var clock = Stopwatch.StartNew();
                    merged = LeverMerge.Build(all, int.Parse(Env("LEVERS_MERGE_VERTS", "6000")), float.Parse(Env("LEVERS_MERGE_SIZE", "0"), System.Globalization.CultureInfo.InvariantCulture),
                        float.Parse(Env("LEVERS_MERGE_CELL", "24"), System.Globalization.CultureInfo.InvariantCulture), Env("LEVERS_MERGE_GROUP", "child") == "root");
                    sb.AppendLine($"\nruntime merge ({clock.Elapsed.TotalSeconds:F1} s): {merged.Report}");
                    merged.Show(false);
                }
                Flush();

                // The pieces the mist rule lists (FogDetailCulling, built at load for every platform) and their bounding spheres.
                var fog = Object.FindAnyObjectByType<FogDetailCulling>();
                var fogRenderers = fog ? (MeshRenderer[])typeof(FogDetailCulling).GetField("_renderers", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(fog) : new MeshRenderer[0];
                var fogSpheres = fog ? (Vector4[])typeof(FogDetailCulling).GetField("_spheres", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(fog) : new Vector4[0];
                sb.AppendLine($"mist: {(RenderSettings.fog ? RenderSettings.fogMode + " density " + RenderSettings.fogDensity.ToString("0.0000") : "off")}; mist rule lists {fogRenderers.Length} pieces");
                // High's normals prepass skipped for listed pieces deep in the mist: they keep every other pass (their silhouettes
                // stay), only their own ambient occlusion and depth-texture entry go, where the mist lets through under this share.
                var noPrepass = new Dictionary<Material, Material>();
                var swapped = new List<(Renderer r, Material[] was)>();
                int PrepassSkip(float transmittance)
                {
                    float density = RenderSettings.fogDensity;
                    if (!RenderSettings.fog || density <= 1e-5f) return 0;
                    float depth = Mathf.Sqrt(-Mathf.Log(transmittance)) / density;
                    Vector3 eye = cam.transform.position, forward = cam.transform.forward;
                    for (int i = 0; i < fogRenderers.Length; i++)
                    {
                        var r = fogRenderers[i];
                        if (!r || !r.enabled) continue;
                        Vector3 to = (Vector3)fogSpheres[i] - eye;
                        if (Vector3.Dot(to, forward) - fogSpheres[i].w < depth) continue;
                        var was = r.sharedMaterials; var now = new Material[was.Length];
                        for (int m = 0; m < was.Length; m++)
                        {
                            if (!was[m]) { now[m] = was[m]; continue; }
                            if (!noPrepass.TryGetValue(was[m], out var v))
                            {
                                v = new Material(was[m]) { name = was[m].name + " (no normals prepass)" };
                                v.SetShaderPassEnabled("DepthNormals", false); v.SetShaderPassEnabled("DepthNormalsOnly", false);
                                noPrepass[was[m]] = v;
                            }
                            now[m] = v;
                        }
                        r.sharedMaterials = now; swapped.Add((r, was));
                    }
                    return swapped.Count;
                }
                void PrepassBack() { foreach (var (r, was) in swapped) if (r) r.sharedMaterials = was; swapped.Clear(); }
                cleanup = () => { PrepassBack(); FogDetailCulling.Override = null; FogDetailCulling.Suspend(false); foreach (var v in noPrepass.Values) if (v) Object.Destroy(v); };

                var variants = new List<Lever>();
                bool v1 = Env("LEVERS_SET", "v3") == "v1";
                variants.Add(new Lever("shadows off", () => pipeline.shadowDistance = 0f, () => pipeline.shadowDistance = distanceWas, false));
                variants.Add(new Lever("fast AO (no normals prepass)", () => ao.Fast(true), () => ao.Fast(false)));
                if (v1)
                {
                    variants.Add(new Lever("2 cascades", () => pipeline.shadowCascadeCount = 2, () => pipeline.shadowCascadeCount = cascadesWas));
                    variants.Add(new Lever("1 cascade", () => pipeline.shadowCascadeCount = 1, () => pipeline.shadowCascadeCount = cascadesWas));
                    variants.Add(new Lever("shadow distance 35 m", () => pipeline.shadowDistance = 35f, () => pipeline.shadowDistance = distanceWas));
                    variants.Add(new Lever("AO off", () => ao.On(false), () => ao.On(true)));
                    foreach (var (name, set) in sets) variants.Add(new Lever($"no shadows: {name}", () => ShadowsOff(set), ShadowsBack));
                    variants.Add(new Lever("cull under 0.5 m beyond 30 m", () => Cull(.5f, 30f), Uncull));
                    variants.Add(new Lever("cull under 1 m beyond 50 m", () => Cull(1f, 50f), Uncull));
                    if (merged != null && merged.Built > 0) variants.Add(new Lever("merged (runtime)", () => merged.Show(true), () => merged.Show(false)));
                }
                // The phones' mist rule on this PC: it works over a few frames, so its picture shows the pieces it has hidden by then.
                variants.Add(new Lever("mist culling (phone rule)", () => FogDetailCulling.Override = true, () => FogDetailCulling.Override = null)
                    { pictureOn = () => FogDetailCulling.Suspend(false), pictureOff = () => FogDetailCulling.Suspend(true) });
                variants.Add(new Lever("no prepass where mist passes < 2%", () => PrepassSkip(.02f), PrepassBack));
                variants.Add(new Lever("no prepass where mist passes < 5%", () => PrepassSkip(.05f), PrepassBack));
                variants.Add(new Lever("mist culling + no prepass < 2%", () => { FogDetailCulling.Override = true; PrepassSkip(.02f); }, () => { PrepassBack(); FogDetailCulling.Override = null; })
                    { pictureOn = () => { FogDetailCulling.Suspend(false); PrepassSkip(.02f); }, pictureOff = () => { PrepassBack(); FogDetailCulling.Suspend(true); } });
                bool v3 = Env("LEVERS_SET", "v3") == "v3";
                if (v3)
                {
                    // The five changes of 17-18 Nov 2026, switched cumulatively: the new moon-shadow list, the load-time merge, the
                    // mist culling on this PC, the prepass skip, and Detroit's two moon cascades at High (four before). As set = all five;
                    // "before" = none (the old list's pieces cast again, four cascades).
                    var scene = UnityEngine.SceneManagement.SceneManager.GetSceneByName("DetroitNeighborhood");
                    var sceneRoots = scene.IsValid() ? scene.GetRootGameObjects() : new GameObject[0];
                    HashSet<MeshRenderer> Listed(string path)
                    {
                        var set = new HashSet<MeshRenderer>();
                        if (!File.Exists(path)) return set;
                        foreach (var line in File.ReadAllLines(path))
                            if (line.Length > 0 && line[0] != '#' && ProjectHollywood.Editor.MoonShadowedCasters.Resolve(sceneRoots, line) is { } r) set.Add(r);
                        return set;
                    }
                    var moonNew = Listed(Path.GetFullPath(Path.Combine(Application.dataPath, "..", ProjectHollywood.Editor.MoonShadowedCasters.ListPath("DetroitNeighborhood"))));
                    var moonOld = Listed(Path.GetFullPath(Path.Combine(Application.dataPath, "../Recordings/DetroitDraws_2026-11-17/moon_list_before.txt")));
                    var moonFlip = moonNew.Where(r => !moonOld.Contains(r)).Select(r => (r, now: r.shadowCastingMode, before: ShadowCastingMode.On))
                        .Concat(moonOld.Where(r => !moonNew.Contains(r)).Select(r => (r, now: r.shadowCastingMode, before: ShadowCastingMode.Off))).ToList();
                    ProjectHollywood.Editor.LoadDrawMergeProcessor.LastRun.TryGetValue("DetroitNeighborhood", out var mergeRun);
                    sb.AppendLine($"v3: moon list now {moonNew.Count} pieces (before {moonOld.Count}), {moonFlip.Count} cast differently; load merge {(mergeRun != null ? mergeRun.ToString() : "not applied")}; " +
                                  $"prepass skip default {FogDetailCulling.PrepassSkipEnabled}, mist culling default {FogDetailCulling.Enabled}");
                    void OldMoon(bool old) { foreach (var (r, now, before) in moonFlip) if (r) r.shadowCastingMode = old ? before : now; }
                    void Merge(bool on)
                    {
                        if (mergeRun == null) return;
                        foreach (var r in mergeRun.sources) if (r) r.enabled = !on;
                        foreach (var m in mergeRun.merged) if (m) m.enabled = on;
                    }
                    // k = how many of the four are on, in order (moon list, merge, mist culling, prepass skip).
                    int cascadesSet = cascadesWas, cascadesBefore = ProjectHollywood.Config.PlayerSettingsData.ShadowCascades(2, false);
                    sb.AppendLine($"cascades as set {cascadesSet}, before {cascadesBefore}");
                    void State(int k)
                    {
                        OldMoon(k < 1); Merge(k >= 2);
                        FogDetailCulling.Override = k >= 3 ? (bool?)null : false;
                        FogDetailCulling.PrepassOverride = k >= 4 ? (bool?)null : false;
                        pipeline.shadowCascadeCount = k >= 5 ? cascadesSet : cascadesBefore;
                    }
                    // The same at once, for the same-frame pictures (the component otherwise applies it over a few frames).
                    void StateNow(int k)
                    {
                        State(k);
                        FogDetailCulling.Suspend(k < 3);
                        if (k < 4) FogDetailCulling.RestorePrepassNow();
                    }
                    var cleanupWas = cleanup;
                    cleanup = () => { State(5); FogDetailCulling.Suspend(false); FogDetailCulling.Override = null; FogDetailCulling.PrepassOverride = null; cleanupWas?.Invoke(); };
                    variants.Clear();
                    variants.Add(new Lever("shadows off", () => pipeline.shadowDistance = 0f, () => pipeline.shadowDistance = distanceWas, false));
                    variants.Add(new Lever("fast AO (no normals prepass)", () => ao.Fast(true), () => ao.Fast(false)));
                    string[] stateNames = { "before (none of the five)", "+ new moon-shadow list", "+ load-time merge", "+ mist culling", "4 cascades (all but the cascades)" };
                    for (int k = 4; k >= 0; k--)
                    {
                        int state = k;
                        variants.Add(new Lever(stateNames[k], () => State(state), () => State(5)) { pictureOn = () => StateNow(state), pictureOff = () => StateNow(5) });
                    }
                    variants.Add(new Lever("as set again", () => State(5), () => State(5), false));
                    variants.Add(new Lever("4 cascades again", () => State(4), () => State(5), false));
                    variants.Add(new Lever("before again", () => State(0), () => State(5), false));
                }
                if (keepVariants.Length > 0) variants = variants.Where(v => keepVariants.Any(k => v.name.Contains(k))).ToList();

                var views = new List<(string name, Vector3 eye, float yaw, float pitch)>
                {
                    ("Combover lot looking west", new Vector3(64f, 2f, 23f), 246f, 4f),
                    ("estate drive looking south", new Vector3(50f, 2f, 98f), 190f, 4f),
                    ("court looking south", new Vector3(37f, 2f, 73f), 190f, 4f),
                    ("north lawn looking south-west", new Vector3(39f, 2f, 136f), 191f, 4f),
                    ("mansion front looking south", new Vector3(7f, 3f, 123f), 173f, 4f),
                    ("street", new Vector3(-24f, 1.7f, -2.5f), 90f, 4f),
                    ("front yard", new Vector3(0f, 1.7f, -14f), 0f, 3f),
                };
                if (keepViews.Length > 0) views = views.Where(v => keepViews.Any(k => v.name.Contains(k))).ToList();
                var summary = new List<string>();
                var shooter = new GameObject("Levers shooter").AddComponent<CountShooter>();
                try
                {
                    foreach (var (name, eye, yaw, pitch) in views)
                    {
                        probe.transform.SetPositionAndRotation(eye, Quaternion.Euler(pitch, yaw, 0f));
                        cam.fieldOfView = main ? main.fieldOfView : 60f;
                        if (night) night.viewOverride = probe.transform;
                        yield return WaitGame(views[0].name == name ? 4f : 2f);
                        cam.farClipPlane = main ? main.farClipPlane : 320f;
                        pipeline.renderScale = 1f; pipeline.upscalingFilter = UpscalingFilterSelection.Auto;
                        sb.AppendLine($"\n-- {name} (eye {eye}, yaw {yaw:0}, far {cam.farClipPlane:0} m) --");
                        var asSet = new long[4];
                        yield return Timed(sb, sampler, "as set", asSet);
                        var rows = new Dictionary<string, long[]>();
                        foreach (var lever in variants)
                        {
                            lever.on();
                            var counts = new long[4];
                            try { yield return Timed(sb, sampler, lever.name, counts, asSet); }
                            finally { lever.off(); }
                            rows[lever.name] = counts;
                            if (lever.name.StartsWith("no prepass") || lever.name.StartsWith("mist culling"))
                                sb.AppendLine($"      ({FogDetailCulling.HiddenCount} pieces hidden by the mist rule at the end; {swapped.Count} without the prepass)");
                        }
                        // Draws by pass, from the switches: shadows = as set - shadows off; prepass = as set - fast AO.
                        long shadowDraws = rows.TryGetValue("shadows off", out var so) ? asSet[0] - so[0] : -1;
                        long prepass = rows.TryGetValue("fast AO (no normals prepass)", out var fa) ? asSet[0] - fa[0] : -1;
                        sb.AppendLine($"  by pass: {asSet[0]} draws = shadow maps {shadowDraws} + normals prepass ~{prepass} + the rest {asSet[0] - Math.Max(0, shadowDraws) - Math.Max(0, prepass)}");
                        summary.Add($"{name,-32} as set {asSet[0],6} draws | " + string.Join(" | ", rows.Select(kv => $"{kv.Key} {kv.Value[0]} ({100.0 * (kv.Value[0] - asSet[0]) / Math.Max(1, asSet[0]):+0;-0}%)")));

                        // What is drawn: seen by the camera, and only into the shadow map.
                        yield return NextFrames(3);
                        var withShadows = new HashSet<Renderer>(all.Where(r => r && r.isVisible));
                        pipeline.shadowDistance = 0f;
                        yield return NextFrames(3);
                        var seen = new HashSet<Renderer>(all.Where(r => r && r.isVisible));
                        pipeline.shadowDistance = distanceWas;
                        yield return NextFrames(2);
                        LeverCensus(sb, withShadows, seen, cam.transform.position);
                        Flush();

                        if (!pictures) continue;
                        // The same frame as set and with each change, time stopped and TAA off for these renders only.
                        timeScaleWas = Time.timeScale; Time.timeScale = 0f;
                        // v2: the mist rule judges over a few frames: let it hide what it would, then show everything for the reference.
                        // v3: the reference is the game as set (all four changes on).
                        if (!v3) FogDetailCulling.Override = true;
                        yield return NextFrames(FogCullRules.Frames + 3);
                        var shots = new List<(string name, Texture2D tex)>();
                        var reference = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
                        shooter.done = false;
                        shooter.pending = () =>
                        {
                            extra.antialiasing = AntialiasingMode.None;
                            if (!v3) FogDetailCulling.Suspend(true);
                            cam.Render(); cam.Render(); Grab(rt, reference);
                            var first = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
                            cam.Render(); Grab(rt, first); shots.Add(("as set, drawn again", first));
                            foreach (var lever in variants)
                            {
                                if (!lever.picture) continue;
                                (lever.pictureOn ?? lever.on)();
                                try
                                {
                                    var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
                                    cam.Render(); Grab(rt, tex); shots.Add((lever.name, tex));
                                }
                                finally { (lever.pictureOff ?? lever.off)(); }
                            }
                            // (The reference drawn again, first in the list: anything that differs between two renders of the same thing is noise.)
                            extra.antialiasing = antialiasingWas;
                        };
                        float until = Time.realtimeSinceStartup + 60f;
                        while (!shooter.done && Time.realtimeSinceStartup < until) yield return null;
                        FogDetailCulling.Suspend(false); FogDetailCulling.Override = null;
                        if (v3) FogDetailCulling.PrepassOverride = null;
                        Time.timeScale = timeScaleWas;
                        string stem = new string(name.Select(c => char.IsLetterOrDigit(c) ? c : '_').ToArray());
                        File.WriteAllBytes(Path.Combine(folder, $"{stem}__as_set.jpg"), reference.EncodeToJPG(88));
                        sb.AppendLine("  same frame, against as set (pixels differing by >8/255, >25/255, largest, mean):");
                        foreach (var (vname, tex) in shots)
                        {
                            var (faint, strong, largest, mean) = LeverDiff(reference, tex, out var marked);
                            sb.AppendLine($"    {vname,-36} {faint,7:F3}% {strong,7:F3}%  {largest,3}  {mean:F3}");
                            string vstem = new string(vname.Select(c => char.IsLetterOrDigit(c) ? c : '_').ToArray());
                            // Pictures only where something changed (a pixel-identical variant has nothing to look at).
                            if ((faint > .02f || vname.StartsWith("before") || vname.StartsWith("4 cascades")) && vname != "as set, drawn again") File.WriteAllBytes(Path.Combine(folder, $"{stem}__{vstem}.jpg"), tex.EncodeToJPG(85));
                            if (faint > .02f && marked != null) File.WriteAllBytes(Path.Combine(folder, $"{stem}__{vstem}__diff.jpg"), marked.EncodeToJPG(80));
                            if (marked) Object.Destroy(marked);
                            Object.Destroy(tex);
                        }
                        Object.Destroy(reference);
                        Flush();
                    }
                }
                finally { if (shooter) Object.Destroy(shooter.gameObject); }
                sb.AppendLine("\n== summary (draws, change against as set) ==");
                foreach (var s in summary) sb.AppendLine(s);
            }
            finally
            {
                Time.timeScale = timeScaleWas > 0f ? timeScaleWas : 1f;
                cleanup?.Invoke();
                foreach (var kv in shadowWas) if (kv.Key) kv.Key.shadowCastingMode = kv.Value;
                foreach (var r in hidden) if (r) r.enabled = true;
                if (pipeline) { pipeline.shadowDistance = distanceWas; pipeline.shadowCascadeCount = cascadesWas; pipeline.mainLightShadowmapResolution = resolutionWas; }
                ao?.Restore();
                merged?.Destroy();
                if (night) night.viewOverride = null;
                if (main) main.enabled = mainWas;
                foreach (var c in otherCameras) if (c) c.enabled = true;
                if (probe) { probe.GetComponent<Camera>().targetTexture = null; Object.Destroy(probe); }
                if (rt) { rt.Release(); Object.Destroy(rt); }
                if (sampler != null) Object.Destroy(sampler.gameObject);
                if (gameView != null && sizeWas >= 0) GameViewSize.Select(gameView, sizeWas);
                if (window != IntPtr.Zero) ProbeWindow.SetWindowPos(window, ProbeWindow.NotTopMost, 0, 0, 0, 0, ProbeWindow.NoMoveNoSize);
                restore();
                Flush();
                Debug.Log($"[DetroitDrawLevers] wrote {file}\n{sb}");
            }
        }

        sealed class Lever
        {
            public readonly string name; public readonly Action on, off; public readonly bool picture;
            public Action pictureOn, pictureOff;   // instant forms for the same-frame pictures (null: on/off)
            public Lever(string name, Action on, Action off, bool picture = true) { this.name = name; this.on = on; this.off = off; this.picture = picture; }
        }

        static int Slots(Renderer r)
        {
            int materials = Mathf.Max(1, r.sharedMaterials.Length);
            if (r is MeshRenderer && r.TryGetComponent<MeshFilter>(out var f) && f.sharedMesh) return Mathf.Max(1, Mathf.Min(materials, f.sharedMesh.subMeshCount));
            return materials;
        }

        // URP's render loop on the main thread (culling, render graph, draw submission for every camera), per frame.
        static Unity.Profiling.ProfilerRecorder _renderLoop;
        static readonly List<float> RenderLoopMs = new List<float>();

        static void StartRenderLoopRecorder()
        {
            if (_renderLoop.Valid) return;
            var handles = new List<Unity.Profiling.LowLevel.Unsafe.ProfilerRecorderHandle>();
            Unity.Profiling.LowLevel.Unsafe.ProfilerRecorderHandle.GetAvailable(handles);
            foreach (var h in handles)
            {
                var d = Unity.Profiling.LowLevel.Unsafe.ProfilerRecorderHandle.GetDescription(h);
                if (d.Name != "Inl_UniversalRenderTotal" && d.Name != "UniversalRenderTotal") continue;
                _renderLoop = Unity.Profiling.ProfilerRecorder.StartNew(d.Category, d.Name, 256);
                if (d.Name == "Inl_UniversalRenderTotal") break;
            }
        }

        // 10 frames to settle after a change, then 90 timed: draws, set-pass, triangles, shadow casters into `into`.
        static IEnumerator Timed(StringBuilder sb, FrameSampler sampler, string name, long[] into, long[] against = null)
        {
            StartRenderLoopRecorder();
            yield return NextFrames(10);
            sampler.Begin();
            RenderLoopMs.Clear();
            int until = Time.frameCount + 90; float limit = Time.realtimeSinceStartup + 90f;
            while (Time.frameCount < until && Time.realtimeSinceStartup < limit)
            {
                yield return null;
                if (_renderLoop.Valid && _renderLoop.LastValue > 0) RenderLoopMs.Add(_renderLoop.LastValue / 1e6f);
            }
            sampler.Stop();
            into[0] = Stat("drawCalls"); into[1] = Stat("setPassCalls"); into[2] = Stat("triangles"); into[3] = Stat("shadowCasters");
            string change = against == null ? "" : $" ({100.0 * (into[0] - against[0]) / Math.Max(1, against[0]):+0.0;-0.0}%)";
            sb.AppendLine($"  {name,-36} draws {into[0],6}{change}, set-pass {into[1],4}, {into[2] / 1000,6}k tris, {into[3],5} casters | " +
                          $"frame {Percentile(sampler.frame, .5f),5:F1}, main {Percentile(sampler.main, .5f),5:F1}, render {Percentile(sampler.render, .5f),5:F1}, gpu {Percentile(sampler.gpu, .5f),5:F1}" +
                          $", render loop on main {Percentile(RenderLoopMs, .5f),5:F1}");
        }

        // What the view draws, from Renderer.isVisible with the shadows on (seen or shadowing) and off (seen).
        static void LeverCensus(StringBuilder sb, HashSet<Renderer> withShadows, HashSet<Renderer> seen, Vector3 eye)
        {
            var shadowOnly = withShadows.Where(r => !seen.Contains(r)).ToList();
            var seenCasting = seen.Where(r => r.shadowCastingMode != ShadowCastingMode.Off).ToList();
            sb.AppendLine($"  census: seen {seen.Count} renderers ({seen.Sum(Slots)} slots, {seenCasting.Count} of them cast), shadow-only {shadowOnly.Count} ({shadowOnly.Sum(Slots)} slots)");
            sb.AppendLine("  by group (seen renderers / slots | casting / slots | shadow-only renderers / slots):");
            var keys = withShadows.GroupBy(SurveyRoot).Select(g =>
            {
                var s = g.Where(seen.Contains).ToList(); var c = s.Where(r => r.shadowCastingMode != ShadowCastingMode.Off).ToList(); var o = g.Where(r => !seen.Contains(r)).ToList();
                return (g.Key, s: s.Count, ss: s.Sum(Slots), c: c.Count, cs: c.Sum(Slots), o: o.Count, os: o.Sum(Slots));
            }).OrderByDescending(x => x.ss * 2 + x.cs + x.os).Take(24);
            foreach (var k in keys) sb.AppendLine($"    {k.s,5} / {k.ss,5} | {k.c,5} / {k.cs,5} | {k.o,5} / {k.os,5}  {k.Key}");
            sb.AppendLine("  by first material (seen slots | casting slots | shadow-only slots):");
            foreach (var g in withShadows.GroupBy(r => r.sharedMaterial ? Tidy(r.sharedMaterial.name) : "-")
                         .Select(g => (g.Key, ss: g.Where(seen.Contains).Sum(Slots), cs: g.Where(r => seen.Contains(r) && r.shadowCastingMode != ShadowCastingMode.Off).Sum(Slots), os: g.Where(r => !seen.Contains(r)).Sum(Slots)))
                         .OrderByDescending(x => x.ss * 2 + x.cs + x.os).Take(16))
                sb.AppendLine($"    {g.ss,5} | {g.cs,5} | {g.os,5}  {g.Key}");
            string[] sizeNames = { "<0.5", "<1", "<2", "<5", "<15", ">=15" };
            var seenGrid = new long[SurveySizes.Length, SurveyDistances.Length]; var shadowGrid = new long[SurveySizes.Length, SurveyDistances.Length];
            foreach (var r in withShadows)
            {
                float size = r.bounds.size.magnitude; int si = 0; while (size >= SurveySizes[si]) si++;
                float d = Mathf.Sqrt(r.bounds.SqrDistance(eye)); int di = 0; while (d >= SurveyDistances[di]) di++;
                if (seen.Contains(r)) seenGrid[si, di] += Slots(r);
                if (r.shadowCastingMode != ShadowCastingMode.Off) shadowGrid[si, di] += Slots(r);
            }
            sb.AppendLine("  slots by size (rows <0.5 <1 <2 <5 <15 >=15 m) x distance (cols <10 <25 <50 <80 >=80 m): seen | casting (seen or not)");
            for (int si = 0; si < SurveySizes.Length; si++)
            {
                sb.Append($"    {sizeNames[si],-5}");
                for (int di = 0; di < SurveyDistances.Length; di++) sb.Append($" {seenGrid[si, di],6}");
                sb.Append("  |");
                for (int di = 0; di < SurveyDistances.Length; di++) sb.Append($" {shadowGrid[si, di],6}");
                sb.AppendLine();
            }
        }

        // Share of pixels (percent) differing by more than 8/255 and 25/255, the largest difference, the mean difference, and
        // a copy of the frame with the >8 pixels in magenta.
        static (float faint, float strong, int largest, float mean) LeverDiff(Texture2D a, Texture2D b, out Texture2D marked)
        {
            var pa = a.GetPixels32(); var pb = b.GetPixels32();
            int faint = 0, strong = 0, largest = 0; double sum = 0;
            var mark = (Color32[])pb.Clone();
            for (int i = 0; i < pa.Length; i++)
            {
                int d = Mathf.Max(Mathf.Abs(pa[i].r - pb[i].r), Mathf.Max(Mathf.Abs(pa[i].g - pb[i].g), Mathf.Abs(pa[i].b - pb[i].b)));
                sum += d; if (d > largest) largest = d;
                if (d > 8) { faint++; mark[i] = new Color32(255, 0, 255, 255); }
                if (d > 25) strong++;
            }
            marked = new Texture2D(a.width, a.height, TextureFormat.RGB24, false);
            marked.SetPixels32(mark); marked.Apply(false);
            return (100f * faint / pa.Length, 100f * strong / pa.Length, largest, (float)(sum / pa.Length));
        }

        // High's ambient occlusion and its fast form (Medium's: depth after opaques, no normals prepass), by URP's internal
        // settings as RuntimePlayerSettings reaches them.
        sealed class AoSwitch
        {
            const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            readonly ScreenSpaceAmbientOcclusion _ssao; readonly object _settings; readonly FieldInfo _source, _after, _intensity;
            readonly object _sourceWas, _afterWas; readonly float _intensityWas; readonly bool _activeWas;
            public AoSwitch(UniversalRenderPipelineAsset pipeline)
            {
                if (pipeline.rendererDataList.Length == 0 || !pipeline.rendererDataList[0] || !pipeline.rendererDataList[0].TryGetRendererFeature(out _ssao)) return;
                _activeWas = _ssao.isActive;
                _settings = typeof(ScreenSpaceAmbientOcclusion).GetField("m_Settings", Any)?.GetValue(_ssao);
                _source = _settings?.GetType().GetField("Source", Any); _after = _settings?.GetType().GetField("AfterOpaque", Any); _intensity = _settings?.GetType().GetField("Intensity", Any);
                if (_source == null || _after == null || _intensity == null) return;
                _sourceWas = _source.GetValue(_settings); _afterWas = _after.GetValue(_settings); _intensityWas = (float)_intensity.GetValue(_settings);
            }
            public bool Active => _ssao && _ssao.isActive;
            public string Form => _source == null ? "?" : $"source {_source.GetValue(_settings)}, after opaque {_after.GetValue(_settings)}, intensity {_intensity.GetValue(_settings):0.00}";
            public void Fast(bool fast)
            {
                if (_source == null) return;
                _source.SetValue(_settings, fast ? Enum.ToObject(_source.FieldType, 0) : _sourceWas);
                _after.SetValue(_settings, fast || (bool)_afterWas);
                _intensity.SetValue(_settings, _intensityWas * (fast ? ProjectHollywood.Config.PlayerSettingsData.FastAmbientOcclusionStrength : 1f));
            }
            public void On(bool on) { if (_ssao) _ssao.SetActive(on && _activeWas); }
            public void Restore() { if (_source != null) { _source.SetValue(_settings, _sourceWas); _after.SetValue(_settings, _afterWas); _intensity.SetValue(_settings, _intensityWas); } if (_ssao) _ssao.SetActive(_activeWas); }
        }

        // A render-only merge built in Play mode, for measuring: static opaque pieces bucketed by cell, group, material and
        // renderer settings, each bucket one mesh. The originals are switched off while it shows.
        sealed class LeverMerge
        {
            readonly List<Renderer> _sources = new List<Renderer>();
            readonly List<MeshRenderer> _merged = new List<MeshRenderer>();
            readonly List<Mesh> _meshes = new List<Mesh>();
            GameObject _root;
            public string Report = "";
            public int Built => _merged.Count;

            public void Show(bool on)
            {
                foreach (var r in _sources) if (r) r.enabled = !on;
                foreach (var m in _merged) if (m) m.enabled = on;
            }

            public Renderer[] SmallCasters(float size) => _merged.Where(m => m && m.shadowCastingMode == ShadowCastingMode.On && m.bounds.size.magnitude < size).Cast<Renderer>().ToArray();

            public void Destroy()
            {
                Show(false);
                if (_root) Object.Destroy(_root);
                foreach (var m in _meshes) if (m) Object.Destroy(m);
            }

            static readonly string[] Inert = { "IndoorShelter", "RecoveredModelInfo", "RecoveredPlacementInfo", "RecoveredSourceComponentInfo" };
            static readonly string[] SafeShaders = { "Universal Render Pipeline/Lit", "Universal Render Pipeline/Simple Lit", "Universal Render Pipeline/Baked Lit",
                "Universal Render Pipeline/Unlit", "Universal Render Pipeline/Project Hollywood/Exterior Lit" };
            const string Perimeter = "05 Woodland buffer and security perimeter";

            public static LeverMerge Build(Renderer[] all, int maxVerts, float maxSize, float cell, bool byRoot)
            {
                var result = new LeverMerge();
                var why = new Dictionary<string, int>();
                void Skip(string reason) => why[reason] = why.TryGetValue(reason, out int n) ? n + 1 : 1;
                var lodMembers = new HashSet<Renderer>();
                foreach (var g in Object.FindObjectsByType<LODGroup>(FindObjectsInactive.Include)) foreach (var lod in g.GetLODs()) foreach (var r in lod.renderers) if (r) lodMembers.Add(r);
                var referenced = new HashSet<GameObject>();
                foreach (var c in Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                {
                    if (!c || Inert.Contains(c.GetType().Name)) continue;
                    var it = new SerializedObject(c).GetIterator();
                    while (it.Next(true))
                    {
                        if (it.propertyType != SerializedPropertyType.ObjectReference || it.name == "m_GameObject" || it.name == "m_Script") continue;
                        var o = it.objectReferenceValue;
                        var held = o is GameObject go ? go : o is Component k ? k.gameObject : null;
                        if (held) referenced.Add(held);
                    }
                }
                var gates = ReceiptWorldPresenter.FindGates();
                bool NearGate(Bounds b)
                {
                    foreach (var gate in gates)
                    {
                        var inward = -gate; inward.y = 0f; inward = inward.sqrMagnitude > .01f ? inward.normalized : Vector3.forward;
                        var along = Vector3.Cross(Vector3.up, inward); var d = b.center - gate; d.y = 0f;
                        if (Mathf.Abs(Vector3.Dot(d, along)) < 5.9f + 3f && Mathf.Abs(Vector3.Dot(d, inward)) < 1.6f + 2f) return true;
                    }
                    return false;
                }
                bool Fixed(Transform t, out string reason)
                {
                    for (var at = t; at; at = at.parent)
                    {
                        if (referenced.Contains(at.gameObject)) { reason = "held by a script"; return false; }
                        if (at.name == "03 Networked gameplay" || at.name.StartsWith("Occlusion view volume")) { reason = "excluded root"; return false; }
                        foreach (var c in at.GetComponents<Component>())
                        {
                            if (c == null) { reason = "missing script"; return false; }
                            var type = c.GetType(); string ns = type.Namespace ?? "";
                            if (c is Animator || c is Animation || c is Rigidbody || c is Cloth || c is ParticleSystem || c is LODGroup) { reason = "animated or physical"; return false; }
                            if (ns.StartsWith("Unity.Netcode")) { reason = "networked"; return false; }
                            if (ns.StartsWith("ProjectHollywood") && !Inert.Contains(type.Name)) { reason = "game script"; return false; }
                        }
                    }
                    if (OcclusionCullingBake.Moves(t)) { reason = "moves"; return false; }
                    reason = null; return true;
                }
                var candidates = new List<MeshRenderer>();
                foreach (var r0 in all)
                {
                    if (!(r0 is MeshRenderer r) || !r.enabled) continue;
                    if (!r.TryGetComponent<MeshFilter>(out var f) || !f.sharedMesh) { Skip("no mesh"); continue; }
                    var mesh = f.sharedMesh;
                    if (!mesh.isReadable) { Skip("mesh not readable"); continue; }
                    if (r.shadowCastingMode == ShadowCastingMode.ShadowsOnly) { Skip("shadows only"); continue; }
                    if (lodMembers.Contains(r)) { Skip("LOD member"); continue; }
                    if (mesh.vertexCount > maxVerts) { Skip("too many vertices"); continue; }
                    var b = r.bounds;
                    if (maxSize > 0f && Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z)) > maxSize) { Skip("too big"); continue; }
                    var mats = r.sharedMaterials;
                    if (mats.Length == 0 || mats.Any(m => !m)) { Skip("missing material"); continue; }
                    if (mats.Any(m => m.renderQueue >= 2500)) { Skip("transparent"); continue; }
                    if (mats.Any(m => !SafeShaders.Contains(m.shader.name))) { Skip("shader " + mats.First(m => !SafeShaders.Contains(m.shader.name)).shader.name); continue; }
                    if (mats.Any(m => NightLightingRules.IsWetRoad(m.name))) { Skip("wet road"); continue; }
                    if (r.transform.root.name == Perimeter && NearGate(b)) { Skip("raid gate"); continue; }
                    if (!Fixed(r.transform, out string reason)) { Skip(reason); continue; }
                    candidates.Add(r);
                }
                Vector3Int Key(Vector3 p) => new Vector3Int(Mathf.FloorToInt(p.x / cell), Mathf.FloorToInt(p.y / cell), Mathf.FloorToInt(p.z / cell));
                Transform GroupOf(Transform t)
                {
                    if (byRoot) return t.root;
                    while (t.parent && t.parent.parent) t = t.parent;
                    return t;
                }
                var buckets = new Dictionary<(Vector3Int, Transform, Material, ShadowCastingMode, bool, int, LightProbeUsage, ReflectionProbeUsage, uint), List<(MeshRenderer r, Mesh m, int sub)>>();
                var keysOf = new Dictionary<MeshRenderer, List<(Vector3Int, Transform, Material, ShadowCastingMode, bool, int, LightProbeUsage, ReflectionProbeUsage, uint)>>();
                foreach (var r in candidates)
                {
                    var mesh = r.GetComponent<MeshFilter>().sharedMesh; var mats = r.sharedMaterials;
                    var mine = keysOf[r] = new List<(Vector3Int, Transform, Material, ShadowCastingMode, bool, int, LightProbeUsage, ReflectionProbeUsage, uint)>();
                    for (int s = 0; s < Mathf.Min(mesh.subMeshCount, mats.Length); s++)
                    {
                        var key = (Key(r.bounds.center), GroupOf(r.transform), mats[s], r.shadowCastingMode, r.receiveShadows, r.gameObject.layer, r.lightProbeUsage, r.reflectionProbeUsage, r.renderingLayerMask);
                        if (!buckets.TryGetValue(key, out var list)) buckets[key] = list = new List<(MeshRenderer, Mesh, int)>();
                        list.Add((r, mesh, s)); mine.Add(key);
                    }
                }
                // A piece whose every submesh would sit alone in its bucket saves nothing: it stays as it is. A piece with at least
                // one shared bucket is merged whole (its lone submeshes become one-piece meshes), so no piece is ever half drawn.
                int lone = 0;
                foreach (var r in candidates)
                {
                    var mine = keysOf[r];
                    if (mine.All(k => buckets.TryGetValue(k, out var list) && list.Count == 1)) { foreach (var k in mine) buckets.Remove(k); lone++; }
                }
                result._root = new GameObject("Levers runtime merge");
                long vertsOut = 0; int slotsIn = candidates.Sum(Slots);
                var cache = new Dictionary<Mesh, (Vector3[] v, Vector3[] n, Vector4[] t, Vector2[] uv, Color32[] c)>();
                var sources = new HashSet<Renderer>();
                foreach (var kv in buckets)
                {
                    var (c, group, material, cast, receive, layer, probes, reflections, mask) = kv.Key;
                    var origin = new Vector3((c.x + .5f) * cell, c.y * cell, (c.z + .5f) * cell);
                    var mesh = Combine(kv.Value, origin, cache);
                    if (mesh == null) continue;
                    var go = new GameObject($"merged {c} {group.name} {material.name}") { layer = layer };
                    go.transform.SetParent(result._root.transform, false); go.transform.position = origin;
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var mr = go.AddComponent<MeshRenderer>();
                    mr.sharedMaterial = material; mr.shadowCastingMode = cast; mr.receiveShadows = receive; mr.lightProbeUsage = probes; mr.reflectionProbeUsage = reflections;
                    mr.renderingLayerMask = mask; mr.allowOcclusionWhenDynamic = true;
                    mr.enabled = false;
                    result._merged.Add(mr); result._meshes.Add(mesh); vertsOut += mesh.vertexCount;
                    foreach (var (r, _, _) in kv.Value) sources.Add(r);
                }
                result._sources.AddRange(sources);
                result.Report = $"{candidates.Count} candidates ({slotsIn} slots); merged {result._sources.Count} renderers ({result._sources.Sum(Slots)} slots) into {result._merged.Count} " +
                                $"({vertsOut / 1000}k vertices; {lone} pieces alone in every bucket left as they are; cell {cell} m, group by {(byRoot ? "root" : "root's child")}, max {maxVerts} vertices" +
                                $"{(maxSize > 0 ? $", max {maxSize} m" : "")}).\n  left out: " + string.Join(", ", why.OrderByDescending(k => k.Value).Take(20).Select(k => $"{k.Key} {k.Value}")) +
                                "\n  merged renderers by root: " + string.Join(", ", result._sources.GroupBy(r => r.transform.root.name).OrderByDescending(g => g.Count()).Take(12).Select(g => $"{g.Key} {g.Count()}"));
                return result;
            }

            static Mesh Combine(List<(MeshRenderer r, Mesh m, int sub)> pieces, Vector3 origin, Dictionary<Mesh, (Vector3[] v, Vector3[] n, Vector4[] t, Vector2[] uv, Color32[] c)> cache)
            {
                var v = new List<Vector3>(); var n = new List<Vector3>(); var t = new List<Vector4>(); var uv = new List<Vector2>(); var col = new List<Color32>();
                var tris = new List<int>();
                foreach (var p in pieces) if (!cache.ContainsKey(p.m)) cache[p.m] = (p.m.vertices, p.m.normals, p.m.tangents, p.m.uv, p.m.colors32);
                bool anyColour = pieces.Any(p => cache[p.m].c.Length > 0);
                bool anyTangent = pieces.Any(p => cache[p.m].t.Length > 0);
                foreach (var (r, m, sub) in pieces)
                {
                    var d = cache[m];
                    var matrix = Matrix4x4.Translate(-origin) * r.localToWorldMatrix;
                    bool flip = matrix.determinant < 0f;
                    var normalMatrix = matrix.inverse.transpose;
                    var idx = m.GetTriangles(sub);
                    var remap = new Dictionary<int, int>();
                    int Map(int i)
                    {
                        if (remap.TryGetValue(i, out int o)) return o;
                        o = v.Count; remap[i] = o;
                        v.Add(matrix.MultiplyPoint3x4(d.v[i]));
                        n.Add(d.n.Length > i ? normalMatrix.MultiplyVector(d.n[i]).normalized : Vector3.up);
                        if (anyTangent)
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
                var mesh = new Mesh { name = "levers merge", indexFormat = v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, uv);
                if (anyTangent) mesh.SetTangents(t);
                if (anyColour) mesh.SetColors(col);
                mesh.SetTriangles(tris, 0); mesh.RecalculateBounds();
                mesh.UploadMeshData(true);
                return mesh;
            }
        }
    }
}
#endif
