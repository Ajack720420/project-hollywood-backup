#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using NUnit.Framework;
using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using Unity.Profiling;
using UnityEditor;
using UnityEditor.Profiling;
using UnityEditorInternal;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Debug = UnityEngine.Debug;

namespace ProjectHollywood.Editor.Tests
{
    // Opt-in, play mode: what an offline match as Diddy costs on this PC at the desktop default (Medium, 1600x900).
    // Memory: Unity's own totals, then every loaded texture, mesh, sound and clip by folder, and the biggest ones.
    // Scene: what runs each frame (lights, skinned meshes, cameras, realtime probes, legacy animations). Frames: the
    // Diddy camera and fixed views drawn by one 1600x900 camera (main camera off), each timed over 90 frames: whole
    // frame, main thread, render thread and GPU from FrameTimingManager; draw calls from UnityStats. Then 40 profiled
    // frames on the street with the heaviest markers. Output: Recordings/Perf_2026-10-23/<PERF_LABEL>.txt.
    public sealed partial class ControllerMenuPlayTests
    {
        sealed class FrameSampler : MonoBehaviour
        {
            public readonly List<float> frame = new List<float>(), main = new List<float>(), render = new List<float>(), gpu = new List<float>();
            public bool recording;
            public int gcCollections;
            private readonly Stopwatch _clock = Stopwatch.StartNew();
            private double _last;
            private readonly FrameTiming[] _timing = new FrameTiming[1];
            private int _gcAtStart;

            public void Begin()
            {
                frame.Clear(); main.Clear(); render.Clear(); gpu.Clear();
                _last = _clock.Elapsed.TotalMilliseconds; _gcAtStart = System.GC.CollectionCount(0); recording = true;
            }

            public void Stop() { recording = false; gcCollections = System.GC.CollectionCount(0) - _gcAtStart; }

            private void Update()
            {
                FrameTimingManager.CaptureFrameTimings();
                double now = _clock.Elapsed.TotalMilliseconds;
                float ms = (float)(now - _last); _last = now;
                if (!recording) return;
                frame.Add(ms);
                if (FrameTimingManager.GetLatestTimings(1, _timing) < 1) return;
                main.Add((float)_timing[0].cpuMainThreadFrameTime);
                render.Add((float)_timing[0].cpuRenderThreadFrameTime);
                gpu.Add((float)_timing[0].gpuFrameTime);
            }
        }

        static float Percentile(List<float> values, float p)
        {
            if (values.Count == 0) return -1f;
            var sorted = values.OrderBy(v => v).ToList();
            return sorted[Mathf.Clamp(Mathf.RoundToInt(p * (sorted.Count - 1)), 0, sorted.Count - 1)];
        }

        static string Timing(FrameSampler s)
        {
            string Of(List<float> v) => v.Count == 0 || v.All(x => x <= 0f) ? "n/a" : $"{Percentile(v, .5f),5:F1}/{Percentile(v, .95f),5:F1}";
            return $"frame {Of(s.frame)} | main {Of(s.main)} | render {Of(s.render)} | gpu {Of(s.gpu)} | " +
                   $"worst {(s.frame.Count > 0 ? s.frame.Max() : 0):F0} ms, {s.frame.Count(f => f > 100f)} over 100 ms, {s.gcCollections} GCs";
        }

        static string Folder(Object o)
        {
            string path = AssetDatabase.GetAssetPath(o);
            if (string.IsNullOrEmpty(path)) return "(made at runtime)";
            if (path.EndsWith(".unity")) return "(in scene) " + Path.GetFileNameWithoutExtension(path);
            if (!path.StartsWith("Assets/")) return path.StartsWith("Packages/") ? "Packages" : "(editor/built-in)";
            var parts = path.Split('/');
            return string.Join("/", parts.Take(parts.Length > 3 && parts[1] == "_Project" ? 4 : 3).Take(parts.Length - 1));
        }

        static readonly string[] MemoryCounters = { "System Used Memory", "Total Used Memory", "Gfx Used Memory", "Texture Memory", "Mesh Memory", "GC Used Memory" };

        // recorders: MemoryCounters, started at least a frame earlier (a memory counter reads 0 in the frame it starts).
        static void MemoryCensus(StringBuilder sb, ProfilerRecorder[] recorders)
        {
            string Mb(long b) => $"{b / 1048576f,7:F0} MB";
            for (int i = 0; i < MemoryCounters.Length; i++)
                sb.AppendLine($"  {MemoryCounters[i],-20} {Mb(recorders[i].LastValue)}");
            foreach (var type in new[] { typeof(Texture), typeof(Mesh), typeof(AudioClip), typeof(AnimationClip), typeof(Material), typeof(Shader), typeof(TextAsset) })
            {
                var all = Resources.FindObjectsOfTypeAll(type);
                var sizes = all.Select(o => (o, size: Profiler.GetRuntimeMemorySizeLong(o))).ToList();
                sb.AppendLine($"\n  {type.Name}: {all.Length} loaded, {Mb(sizes.Sum(s => s.size))}");
                foreach (var g in sizes.GroupBy(s => Folder(s.o)).Select(g => (g.Key, n: g.Count(), b: g.Sum(s => s.size))).OrderByDescending(g => g.b).Take(12))
                    sb.AppendLine($"    {Mb(g.b)} {g.n,6}  {g.Key}");
                if (type != typeof(Texture) && type != typeof(Mesh) && type != typeof(AudioClip)) continue;
                sb.AppendLine("    biggest:");
                foreach (var s in sizes.OrderByDescending(s => s.size).Take(12))
                {
                    string detail = s.o is Texture t ? $"{t.width}x{t.height} {(t is Texture2D t2 ? t2.format.ToString() : t.GetType().Name)}"
                        : s.o is Mesh m ? $"{m.vertexCount} verts, readable {m.isReadable}" : s.o is AudioClip a ? $"{a.length:F0} s {a.loadType}" : "";
                    sb.AppendLine($"      {Mb(s.size)}  {s.o.name} ({detail})  {AssetDatabase.GetAssetPath(s.o)}");
                }
            }
        }

        static void SceneCensus(StringBuilder sb)
        {
            var renderers = Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude).Where(r => r.enabled).ToArray();
            var skinned = renderers.OfType<SkinnedMeshRenderer>().ToArray();
            sb.AppendLine($"  renderers on: {renderers.Length} ({renderers.Count(r => r.shadowCastingMode != ShadowCastingMode.Off)} cast shadows)");
            sb.AppendLine($"  skinned meshes on: {skinned.Length}, {skinned.Sum(s => s.sharedMesh ? (long)s.sharedMesh.vertexCount : 0) / 1000}k vertices, " +
                          $"{skinned.Count(s => s.updateWhenOffscreen)} update offscreen");
            foreach (var g in skinned.GroupBy(s => s.transform.root.name).Select(g => (g.Key, n: g.Count(), v: g.Sum(s => s.sharedMesh ? (long)s.sharedMesh.vertexCount : 0)))
                         .OrderByDescending(g => g.v).Take(16))
                sb.AppendLine($"    {g.v / 1000,6}k verts {g.n,3} meshes  {g.Key}");
            var lights = Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude).Where(l => l.enabled).ToArray();
            sb.AppendLine($"  lights on: {lights.Length}: " + string.Join(", ", lights.GroupBy(l => l.type).Select(g => $"{g.Count()} {g.Key}")) +
                          $"; {lights.Count(l => l.shadows != LightShadows.None)} with shadows ({string.Join(", ", lights.Where(l => l.shadows != LightShadows.None).Take(6).Select(l => l.name))})");
            foreach (var c in Object.FindObjectsByType<Camera>(FindObjectsInactive.Exclude).Where(c => c.enabled))
                sb.AppendLine($"  camera on: {c.name} (target {(c.targetTexture ? c.targetTexture.width + "x" + c.targetTexture.height : "screen")}, far {c.farClipPlane:0} m)");
            var probes = Object.FindObjectsByType<ReflectionProbe>(FindObjectsInactive.Exclude).Where(p => p.enabled).ToArray();
            sb.AppendLine($"  reflection probes on: {probes.Length} ({probes.Count(p => p.mode == ReflectionProbeMode.Realtime)} realtime, " +
                          $"{probes.Count(p => p.mode == ReflectionProbeMode.Realtime && p.refreshMode == ReflectionProbeRefreshMode.EveryFrame)} every frame)");
            sb.AppendLine($"  legacy animations playing: {Object.FindObjectsByType<Animation>(FindObjectsInactive.Exclude).Count(a => a.enabled && a.isPlaying)}, " +
                          $"animators on: {Object.FindObjectsByType<Animator>(FindObjectsInactive.Exclude).Count(a => a.enabled)}, " +
                          $"particle systems playing: {Object.FindObjectsByType<ParticleSystem>(FindObjectsInactive.Exclude).Count(p => p.isPlaying)}, " +
                          $"audio sources playing: {Object.FindObjectsByType<AudioSource>(FindObjectsInactive.Exclude).Count(a => a.isPlaying)}, " +
                          $"canvases: {Object.FindObjectsByType<Canvas>(FindObjectsInactive.Exclude).Length}");
            sb.AppendLine("  most common enabled behaviours:");
            foreach (var g in Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Exclude).Where(b => b.enabled)
                         .GroupBy(b => b.GetType().Name).OrderByDescending(g => g.Count()).Take(12))
                sb.AppendLine($"    {g.Count(),6}  {g.Key}");
        }

        // The heaviest profiler markers over the frames recorded so far, merged by name, per thread (self and total ms per frame).
        static void Markers(StringBuilder sb, int firstFrame)
        {
            var self = new Dictionary<string, double>(); var total = new Dictionary<string, double>(); var parent = new Dictionary<string, string>();
            int frames = 0;
            for (int f = Mathf.Max(firstFrame, ProfilerDriver.firstFrameIndex); f <= ProfilerDriver.lastFrameIndex; f++, frames++)
                for (int thread = 0; thread < 64; thread++)
                {
                    using var view = ProfilerDriver.GetHierarchyFrameDataView(f, thread, HierarchyFrameDataView.ViewModes.MergeSamplesWithTheSameName,
                        HierarchyFrameDataView.columnSelfTime, false);
                    if (view == null || !view.valid) break;
                    if (view.threadName != "Main Thread" && view.threadName != "Render Thread") continue;
                    string prefix = view.threadName == "Main Thread" ? "main | " : "render | ";
                    var stack = new Stack<int>(); stack.Push(view.GetRootItemID());
                    var children = new List<int>(); var ancestors = new List<int>();
                    while (stack.Count > 0)
                    {
                        int id = stack.Pop();
                        view.GetItemChildren(id, children);
                        foreach (int c in children) stack.Push(c);
                        if (id == view.GetRootItemID()) continue;
                        string key = prefix + view.GetItemName(id);
                        if (!parent.ContainsKey(key))
                        {
                            view.GetItemAncestors(id, ancestors);
                            parent[key] = string.Join(" / ", ancestors.Select(a => view.GetItemName(a)));
                        }
                        self.TryGetValue(key, out var s); self[key] = s + view.GetItemColumnDataAsFloat(id, HierarchyFrameDataView.columnSelfTime);
                        total.TryGetValue(key, out var t); total[key] = t + view.GetItemColumnDataAsFloat(id, HierarchyFrameDataView.columnTotalTime);
                    }
                }
            frames = Mathf.Max(1, frames);
            sb.AppendLine($"  {frames} profiled frames; heaviest by self time (ms per frame):");
            foreach (var e in self.OrderByDescending(e => e.Value).Take(30)) sb.AppendLine($"    {e.Value / frames,7:F2}  {e.Key}   (in {parent[e.Key]})");
            sb.AppendLine("  scripts by total time (ms per frame):");
            foreach (var e in total.Where(e => e.Key.Contains("()") || e.Key.Contains("[Invoke]")).OrderByDescending(e => e.Value).Take(25))
                sb.AppendLine($"    {e.Value / frames,7:F2}  {e.Key}");
        }

        // PERF_EXPERIMENTS=1: on the heaviest views, one change at a time against the settings as set, each timed over 60
        // frames, so what every piece of the Medium look costs on this GPU shows. Everything is put back after each one.
        static IEnumerator Experiments(StringBuilder sb, FrameSampler sampler, Camera cam, UniversalAdditionalCameraData extra,
            UniversalRenderPipelineAsset pipeline, RenderTexture rt, string view, string shots)
        {
            const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            var data = pipeline.rendererDataList.Length > 0 ? pipeline.rendererDataList[0] : null;
            ScreenSpaceAmbientOcclusion ssao = null; DecalRendererFeature decals = null;
            if (data) { data.TryGetRendererFeature(out ssao); data.TryGetRendererFeature(out decals); }
            object ao = ssao ? typeof(ScreenSpaceAmbientOcclusion).GetField("m_Settings", Any)?.GetValue(ssao) : null;
            void Ao(string field, object value)
            {
                var f = ao?.GetType().GetField(field, Any);
                if (f != null) f.SetValue(ao, f.FieldType.IsEnum ? System.Enum.ToObject(f.FieldType, value) : value);
            }
            object Read(string field) => ao?.GetType().GetField(field, Any)?.GetValue(ao);
            object downsample = Read("Downsample"), afterOpaque = Read("AfterOpaque"), source = Read("Source");
            bool ssaoWas = ssao && ssao.isActive, decalsWere = decals && decals.isActive;
            int msaa = pipeline.msaaSampleCount, cascades = pipeline.shadowCascadeCount; float distance = pipeline.shadowDistance;
            var lights = Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude).Where(l => l.enabled && l.type != LightType.Directional).ToArray();
            void Msaa(int samples) { pipeline.msaaSampleCount = samples; rt.Release(); rt.antiAliasing = samples; rt.Create(); }
            void NearestLights(int keep)
            {
                var eye = cam.transform.position;
                var order = lights.Where(l => l).OrderBy(l => PhoneLightRules.Key(Vector3.Distance(eye, l.transform.position), l.range)).ToArray();   // flashes come and go
                for (int i = 0; i < order.Length; i++) order[i].enabled = i < keep;
            }
            var variants = new (string name, System.Action on, System.Action off)[]
            {
                ("as set", null, null),
                ("SSAO off", () => ssao?.SetActive(false), () => ssao?.SetActive(ssaoWas)),
                ("SSAO half resolution", () => Ao("Downsample", true), () => Ao("Downsample", downsample)),
                ("full SSAO (High's, normals prepass)", () => { Ao("Source", 1); Ao("AfterOpaque", false); }, () => { Ao("Source", source); Ao("AfterOpaque", afterOpaque); }),
                ("MSAA off", () => Msaa(1), () => Msaa(msaa)),
                ("post-processing off", () => extra.renderPostProcessing = false, () => extra.renderPostProcessing = true),
                ("one shadow cascade", () => pipeline.shadowCascadeCount = 1, () => pipeline.shadowCascadeCount = cascades),
                ("moon shadows off", () => pipeline.shadowDistance = 0f, () => pipeline.shadowDistance = distance),
                ("nearest 48 lights only", () => NearestLights(48), () => { foreach (var l in lights) if (l) l.enabled = true; }),
                ("decals off", () => decals?.SetActive(false), () => decals?.SetActive(decalsWere)),
                ("render scale 0.8", () => pipeline.renderScale = .8f, () => pipeline.renderScale = 1f),
            };
            foreach (var (name, on, off) in variants)
            {
                on?.Invoke();
                try
                {
                    int settle = Time.frameCount + 8;
                    while (Time.frameCount < settle) yield return null;
                    sampler.Begin();
                    int until = Time.frameCount + 60;
                    float limit = Time.realtimeSinceStartup + 120f;
                    while (Time.frameCount < until && Time.realtimeSinceStartup < limit) yield return null;
                    sampler.Stop();
                    sb.AppendLine($"    {name,-32} {Timing(sampler)} | draws {Stat("drawCalls")}");
                    // The two ambient occlusion forms side by side, to see what the fast one changes.
                    if (name == "as set" || name.StartsWith("full SSAO"))
                    {
                        var frame = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
                        Grab(rt, frame);
                        Directory.CreateDirectory(shots);
                        File.WriteAllBytes(Path.Combine(shots, $"{view.Replace(' ', '_')}_{(name == "as set" ? "as_set" : "full_ssao")}.png"), frame.EncodeToPNG());
                        Object.Destroy(frame);
                    }
                }
                finally { off?.Invoke(); }
            }
        }

        // Opt-in, play mode: Medium's fast ambient occlusion (at three strengths) and none against the full form, all drawn
        // in the same frame from the same spot (nothing moves between them), for views indoors and out. Writes
        // <view>_<form>.png, each form's mean luma and the share of pixels that differ from full by more than a tenth to
        // Recordings/Perf_2026-10-23/ao_ab/.
        [UnityTest, Explicit, Timeout(1800000)]
        public IEnumerator AmbientOcclusionSameFrameComparison()
        {
            SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            string settingsWere = JsonUtility.ToJson(RuntimePlayerSettings.Data);
            RuntimePlayerSettings.Data.SetPreset(PlayerSettingsData.MediumPreset);
            RuntimePlayerSettings.Apply();
            var start = SessionController.Instance.StartSoloAsync("DetroitNeighborhood", SoloRole.Hunter, SoloDifficulty.Normal, 3);
            yield return Until(() => start.IsCompleted, "Solo host did not start", 600);
            Assert.IsTrue(start.Result.success, start.Result.errorMessage);
            yield return Until(() => MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned && NetworkPlayerCharacter.LocalPlayer, "Solo scene did not load", 900);
            yield return Until(() => MatchStateNetwork.Instance.Phase.Value == MatchPhase.Playing, "Solo match did not start", 300);
            const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            var pipeline = (UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline;
            pipeline.rendererDataList[0].TryGetRendererFeature(out ScreenSpaceAmbientOcclusion ssao);
            Assert.IsTrue(ssao && ssao.isActive, "Medium has ambient occlusion");
            object ao = typeof(ScreenSpaceAmbientOcclusion).GetField("m_Settings", Any).GetValue(ssao);
            var source = ao.GetType().GetField("Source", Any); var afterOpaque = ao.GetType().GetField("AfterOpaque", Any);
            object fastSource = source.GetValue(ao), fastAfter = afterOpaque.GetValue(ao);
            var intensity = ao.GetType().GetField("Intensity", Any); float intensityWas = (float)intensity.GetValue(ao);
            float authored = intensityWas / PlayerSettingsData.FastAmbientOcclusionStrength;   // Medium runs the fast form weaker
            Assert.AreEqual(0, System.Convert.ToInt32(fastSource), "Medium reads ambient occlusion from depth");
            var main = Camera.main; bool mainWas = main && main.enabled;
            var go = new GameObject("A/B camera");
            var cam = go.AddComponent<Camera>(); cam.fieldOfView = RuntimePlayerSettings.Data.fieldOfView; cam.nearClipPlane = .05f; cam.enabled = false;
            go.AddComponent<UniversalAdditionalCameraData>().renderPostProcessing = true;
            var rt = new RenderTexture(1600, 900, 24) { antiAliasing = pipeline.msaaSampleCount };
            cam.targetTexture = rt;
            var full = new Texture2D(1600, 900, TextureFormat.RGBA32, false);
            var shooter = new GameObject("A/B shooter").AddComponent<CountShooter>();
            var night = NightLightingDirector.Instance;
            string folder = Path.GetFullPath(Path.Combine(Application.dataPath, "../Recordings/Perf_2026-10-23/ao_ab"));
            Directory.CreateDirectory(folder);
            var sb = new StringBuilder();
            try
            {
                if (main) main.enabled = false;
                foreach (var (name, eye, yaw, pitch) in new[]
                         {
                             ("family home", new Vector3(-32.2f, 1.7f, -24.9f), 90f, 0f),
                             ("family home, standing back", new Vector3(-30.5f, 1.7f, -24.9f), 90f, 8f),
                             ("street", new Vector3(-24f, 1.7f, -2.5f), 90f, 4f),
                             ("Combover dining", new Vector3(62.2f, 1.7f, 16.5f), 90f, 0f),
                             ("Wal-Debt floor", new Vector3(63.5f, 1.8f, -43.5f), 45f, 0f),
                             ("mansion foyer", new Vector3(21f, 1.9f, 89.5f), 0f, 0f),
                             ("club", new Vector3(0f, -4f, 150f), 0f, 0f),
                         })
                {
                    go.transform.SetPositionAndRotation(eye, Quaternion.Euler(pitch, yaw, 0f));
                    if (night) night.viewOverride = go.transform;
                    yield return GameSeconds(1.5f);
                    cam.farClipPlane = NightLightingRules.FarClip(RenderSettings.fog ? RenderSettings.fogDensity : 0f, 320f);
                    // Full first (the reference), then the fast form at Medium's strength and two others, then none, all in this
                    // one frame. Strengths are shares of the renderer's authored intensity.
                    var forms = new (string label, bool fast, float strength, bool on)[]
                    {
                        ("fast_medium", true, PlayerSettingsData.FastAmbientOcclusionStrength, true), ("fast_x1", true, 1f, true),
                        ("fast_x0.25", true, .25f, true), ("off", false, 1f, false),
                    };
                    var shots = forms.Select(_ => new Texture2D(1600, 900, TextureFormat.RGBA32, false)).ToArray();
                    shooter.done = false;
                    shooter.pending = () =>
                    {
                        source.SetValue(ao, System.Enum.ToObject(source.FieldType, 1)); afterOpaque.SetValue(ao, false); intensity.SetValue(ao, authored);
                        cam.Render(); Grab(rt, full);
                        for (int f = 0; f < forms.Length; f++)
                        {
                            source.SetValue(ao, forms[f].fast ? fastSource : System.Enum.ToObject(source.FieldType, 1));
                            afterOpaque.SetValue(ao, forms[f].fast ? fastAfter : (object)false);
                            intensity.SetValue(ao, authored * forms[f].strength);
                            ssao.SetActive(forms[f].on);
                            cam.Render(); Grab(rt, shots[f]);
                        }
                        source.SetValue(ao, fastSource); afterOpaque.SetValue(ao, fastAfter); intensity.SetValue(ao, intensityWas); ssao.SetActive(true);
                    };
                    float until = Time.realtimeSinceStartup + 30f;
                    while (!shooter.done && Time.realtimeSinceStartup < until) yield return null;
                    string file = name.Replace(' ', '_').Replace(",", "");
                    File.WriteAllBytes(Path.Combine(folder, file + "_full.png"), full.EncodeToPNG());
                    var b = full.GetPixels32();
                    double Luma(Color32[] px) { double l = 0; foreach (var c in px) l += .2126 * c.r + .7152 * c.g + .0722 * c.b; return l / px.Length; }
                    var line = new StringBuilder($"{name}: full luma {Luma(b):F1}");
                    for (int f = 0; f < forms.Length; f++)
                    {
                        File.WriteAllBytes(Path.Combine(folder, $"{file}_{forms[f].label}.png"), shots[f].EncodeToPNG());
                        var a = shots[f].GetPixels32();
                        int differ = 0;
                        for (int i = 0; i < a.Length; i++)
                            if (Mathf.Max(Mathf.Abs(a[i].r - b[i].r), Mathf.Max(Mathf.Abs(a[i].g - b[i].g), Mathf.Abs(a[i].b - b[i].b))) > 25) differ++;
                        line.Append($" | {forms[f].label}: luma {Luma(a):F1}, {100f * differ / a.Length:F2}% differ");
                        Object.Destroy(shots[f]);
                    }
                    sb.AppendLine(line.ToString());
                }
            }
            finally
            {
                source.SetValue(ao, fastSource); afterOpaque.SetValue(ao, fastAfter); intensity.SetValue(ao, intensityWas); ssao.SetActive(true);
                if (night) night.viewOverride = null;
                if (main) main.enabled = mainWas;
                cam.targetTexture = null; Object.Destroy(go); Object.Destroy(shooter.gameObject); rt.Release(); Object.Destroy(rt);
                Object.Destroy(full);
                JsonUtility.FromJsonOverwrite(settingsWere, RuntimePlayerSettings.Data);
                RuntimePlayerSettings.Apply();
                SceneManager.sceneLoaded -= PrepareSceneIdsForEditor;
                SoloMatch.End();
            }
            File.WriteAllText(Path.Combine(folder, "differences.txt"), sb.ToString());
            Debug.Log("[AmbientOcclusionAB]\n" + sb);
        }

        [UnityTest, Explicit, Timeout(3600000)]
        public IEnumerator MatchCostProbe()
        {
            string label = System.Environment.GetEnvironmentVariable("PERF_LABEL") is { Length: > 0 } l ? l : "probe";
            bool experiments = System.Environment.GetEnvironmentVariable("PERF_EXPERIMENTS") == "1";
            var sb = new StringBuilder();
            sb.AppendLine($"== {label} ({System.DateTime.Now:yyyy-MM-dd HH:mm}) {SystemInfo.processorType}, {SystemInfo.graphicsDeviceName} " +
                          $"({SystemInfo.graphicsMemorySize} MB), {SystemInfo.systemMemorySize} MB RAM, {SystemInfo.graphicsDeviceType}, batch {Application.isBatchMode}");
            string settingsWere = JsonUtility.ToJson(RuntimePlayerSettings.Data);
            RuntimePlayerSettings.Data.SetPreset(PlayerSettingsData.MediumPreset);
            RuntimePlayerSettings.Data.frameLimit = 0; RuntimePlayerSettings.Data.vSync = false;
            RuntimePlayerSettings.Apply();
            SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            var load = Stopwatch.StartNew();
            var start = SessionController.Instance.StartSoloAsync("DetroitNeighborhood", SoloRole.Hunter, SoloDifficulty.Normal, 3);
            yield return Until(() => start.IsCompleted, "Solo host did not start", 600);
            Assert.IsTrue(start.Result.success, start.Result.errorMessage);
            yield return Until(() => MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned && NetworkPlayerCharacter.LocalPlayer, "Solo scene did not load", 900);
            var match = MatchStateNetwork.Instance;
            yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Solo match did not start", 300);
            sb.AppendLine($"PLAY SOLO -> playing: {load.Elapsed.TotalSeconds:F0} s; local player is {NetworkPlayerCharacter.LocalPlayer.Role.Value}");
            var memory = MemoryCounters.Select(n => ProfilerRecorder.StartNew(ProfilerCategory.Memory, n)).ToArray();
            yield return GameSeconds(3f);

            sb.AppendLine("\n-- memory --");
            MemoryCensus(sb, memory);
            foreach (var r in memory) r.Dispose();
            sb.AppendLine("\n-- scene --");
            SceneCensus(sb);

            var sampler = new GameObject("Frame sampler").AddComponent<FrameSampler>();
            var main = Camera.main;
            sb.AppendLine("\n-- frames at 1600x900, Medium (median/95th ms) --");
            var pipeline = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            int msaa = pipeline ? pipeline.msaaSampleCount : 1;
            sb.AppendLine($"  pipeline: render scale {(pipeline ? pipeline.renderScale : 1):F2}, MSAA {msaa}x, shadows {(pipeline ? pipeline.shadowDistance : 0):0} m " +
                          $"{(pipeline ? pipeline.mainLightShadowmapResolution : 0)} px x{(pipeline ? pipeline.shadowCascadeCount : 0)}, quality level {QualitySettings.names[QualitySettings.GetQualityLevel()]}");
            var go = new GameObject("Probe camera");
            var cam = go.AddComponent<Camera>(); cam.nearClipPlane = .05f; cam.useOcclusionCulling = true; cam.allowHDR = true; cam.allowMSAA = true;
            var extra = go.AddComponent<UniversalAdditionalCameraData>(); extra.renderPostProcessing = true;
            if (main && main.TryGetComponent<UniversalAdditionalCameraData>(out var mainExtra))
            {
                extra.renderPostProcessing = mainExtra.renderPostProcessing; extra.antialiasing = mainExtra.antialiasing;
                extra.requiresDepthOption = mainExtra.requiresDepthOption; extra.requiresColorOption = mainExtra.requiresColorOption;
            }
            var rt = new RenderTexture(1600, 900, 24) { antiAliasing = msaa };
            cam.targetTexture = rt;
            bool mainWas = main && main.enabled;
            var night = NightLightingDirector.Instance;
            var views = new List<(string name, Vector3 eye, Quaternion look, float fov)>();
            if (main) views.Add(("Diddy's camera at spawn", main.transform.position, main.transform.rotation, main.fieldOfView));
            foreach (var (name, eye, yaw, pitch) in new[]
                     {
                         ("street", new Vector3(-24f, 1.7f, -2.5f), 90f, 4f),
                         ("front yard", new Vector3(0f, 1.7f, -14f), 0f, 3f),
                         ("family home", new Vector3(-32.2f, 1.7f, -24.9f), 90f, 0f),
                         ("Combover dining", new Vector3(62.2f, 1.7f, 16.5f), 90f, 0f),
                         ("Wal-Debt floor", new Vector3(63.5f, 1.8f, -43.5f), 45f, 0f),
                         ("estate drive", new Vector3(14f, 1.8f, 55f), 340f, 0f),
                         ("mansion foyer", new Vector3(21f, 1.9f, 89.5f), 0f, 0f),
                         ("club", new Vector3(0f, -4f, 150f), 0f, 0f),
                     })
                views.Add((name, eye, Quaternion.Euler(pitch, yaw, 0f), RuntimePlayerSettings.Data.fieldOfView));
            try
            {
                if (main) main.enabled = false;
                foreach (var (name, eye, look, fov) in views)
                {
                    go.transform.SetPositionAndRotation(eye, look); cam.fieldOfView = fov;
                    if (night) night.viewOverride = go.transform;
                    yield return GameSeconds(1.5f);
                    if (night && main) cam.farClipPlane = main.farClipPlane; else cam.farClipPlane = NightLightingRules.FarClip(RenderSettings.fog ? RenderSettings.fogDensity : 0f, 320f);
                    // True 1600x900: the editor's Game view render cap (RuntimePlayerSettings) would scale this camera too.
                    if (pipeline) pipeline.renderScale = 1f;
                    sampler.Begin();
                    int until = Time.frameCount + 90;
                    float limit = Time.realtimeSinceStartup + 240f;
                    while (Time.frameCount < until && Time.realtimeSinceStartup < limit) yield return null;
                    sampler.Stop();
                    sb.AppendLine($"  {name,-24} {Timing(sampler)} | draws {Stat("drawCalls")}, set-pass {Stat("setPassCalls")}, " +
                                  $"{Stat("triangles") / 1000}k tris, {Stat("shadowCasters")} shadow casters, far {cam.farClipPlane:0} m");
                    if (experiments && pipeline && (name == "street" || name == "family home" || name == "estate drive"))
                        yield return Experiments(sb, sampler, cam, extra, pipeline, rt, name,
                            Path.GetFullPath(Path.Combine(Application.dataPath, "../Recordings/Perf_2026-10-23", label + "_shots")));
                    if (name != "street") continue;
                    ProfilerDriver.ClearAllFrames(); ProfilerDriver.profileEditor = false; ProfilerDriver.enabled = true; Profiler.enabled = true;
                    int first = Time.frameCount; int profiledUntil = first + 40;
                    while (Time.frameCount < profiledUntil && Time.realtimeSinceStartup < limit + 240f) yield return null;
                    Profiler.enabled = false; ProfilerDriver.enabled = false;
                    sb.AppendLine("\n-- street, profiled --");
                    Markers(sb, ProfilerDriver.firstFrameIndex + 2);
                    sb.AppendLine();
                }
                // Gameplay as it runs: twenty seconds through Diddy's own camera, bots moving, hitches counted.
                if (night) night.viewOverride = null;
                if (main) main.enabled = mainWas;
                cam.enabled = false;
                if (main) { main.targetTexture = rt; }
                if (pipeline) pipeline.renderScale = 1f;
                sampler.Begin();
                var clock = Stopwatch.StartNew();
                while (clock.ElapsedMilliseconds < 20000) yield return null;
                sampler.Stop();
                sb.AppendLine($"\n  Diddy's camera, 20 s of play: {sampler.frame.Count} frames | {Timing(sampler)}");
            }
            finally
            {
                if (night) night.viewOverride = null;
                if (main) { main.enabled = mainWas; main.targetTexture = null; }
                cam.targetTexture = null; Object.Destroy(go); Object.Destroy(sampler.gameObject); rt.Release(); Object.Destroy(rt);
                JsonUtility.FromJsonOverwrite(settingsWere, RuntimePlayerSettings.Data);
                RuntimePlayerSettings.Apply();
                SceneManager.sceneLoaded -= PrepareSceneIdsForEditor;
                SoloMatch.End();
            }
            var path = Path.GetFullPath(Path.Combine(Application.dataPath, "../Recordings/Perf_2026-10-23",
                new string(label.Select(c => char.IsLetterOrDigit(c) || c == '-' ? c : '_').ToArray()) + ".txt"));
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, sb.ToString());
            Debug.Log("[MatchCost]\n" + sb);
        }
    }
}
#endif
