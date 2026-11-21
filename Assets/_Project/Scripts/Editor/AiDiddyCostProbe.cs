#if UNITY_EDITOR
using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEditor;
using UnityEditorInternal;
using UnityEditor.Profiling;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.TestTools;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor.Tests
{
    // 2026-11-17: why Detroit fell to 15-21 fps when the game's own AI played Diddy for the footage, against ~27 with the
    // benchmark's pilot and 30-35 on the other maps. One solo match as Diddy at the footage's settings (High, 1600x900, the
    // Game view locked to that size, the editor window up front so it keeps drawing), run windowed so FrameTimingManager
    // has the render thread and GPU: the AI plays Diddy for a stretch, then the pilot, then he stands still. Each stretch is
    // timed (frame, main thread, render thread, GPU), then profiled for 60 frames (heaviest markers by self time, scripts by
    // total time). PROBE_LABEL names the run, PROBE_SECONDS the stretch (40 s). Output:
    // Recordings/Perf_2026-10-23/aicost_<map>_<label>.txt.
    public sealed partial class ControllerMenuPlayTests
    {
        [UnityTest, Explicit, Timeout(3600000)]
        public IEnumerator AiDiddyCostProbeDetroit() => AiDiddyCost("DetroitNeighborhood", "detroit", 18936);

        [UnityTest, Explicit, Timeout(3600000)]
        public IEnumerator AiDiddyCostProbeFreakwood() => AiDiddyCost(FreakwoodHillsLayout.Scene, "freakwood", 18937);

        // The chain-link fence (ChainLink_Galv: URP Lit set to Transparent with alpha clip at .05, shadows off) filled up to 150
        // of the transparent draws in Detroit's heaviest views. Its texture's alpha is all but binary (82% clear, 16% wire), so
        // an opaque cutout should look the same and batch. A/B in one run, no asset touched: a probe camera at the views the
        // AI-cost census found heavy, each timed 90 frames with the fence as it is and 90 with its renderers on a runtime cutout
        // copy (shadows still off), plus a close-up and a far picture of both. Output: Recordings/Perf_2026-10-23/fence_<label>.txt.
        [UnityTest, Explicit, Timeout(3600000)]
        public IEnumerator DetroitFenceCutoutAB()
        {
            string label = Environment.GetEnvironmentVariable("PROBE_LABEL") is { Length: > 0 } l ? l : "probe";
            var sb = new StringBuilder();
            sb.AppendLine($"== Detroit chain-link fence, transparent vs cutout, {label} ({DateTime.Now:yyyy-MM-dd HH:mm}) {SystemInfo.graphicsDeviceName}, " +
                          $"{SystemInfo.graphicsDeviceType}, power {SystemInfo.batteryStatus}");
            string folder = Path.GetFullPath(Path.Combine(Application.dataPath, "../Recordings/Perf_2026-10-23"));
            Directory.CreateDirectory(folder);
            var restore = HighAt900();
            IntPtr window = IntPtr.Zero; EditorWindow gameView = null; int sizeWas = -1;
            FrameSampler sampler = null; GameObject probe = null; Camera main = null; bool mainWas = false; Material cutout = null;
            var swapped = new System.Collections.Generic.List<(Renderer r, Material[] was)>();
            var night = NightLightingDirector.Instance;
            try
            {
                yield return WaitGame(1f);
                var players = new Players();
                yield return SoloStart("DetroitNeighborhood", SoloRole.Hunter, 18938, players);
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
                // The guests stand still (their brains off) so the frames differ only by the fence.
                foreach (var t in Object.FindObjectsByType<SurvivorTactics>(FindObjectsInactive.Exclude)) t.enabled = false;
                sampler = new GameObject("Fence sampler").AddComponent<FrameSampler>();

                var fences = Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude)
                    .Where(r => r.sharedMaterials.Any(m => m && m.name.StartsWith("ChainLink_Galv"))).ToArray();
                var source = fences.SelectMany(r => r.sharedMaterials).First(m => m && m.name.StartsWith("ChainLink_Galv"));
                sb.AppendLine($"fence renderers: {fences.Length}; material {source.name}: queue {source.renderQueue}, surface {source.GetFloat("_Surface")}, " +
                              $"cutoff {source.GetFloat("_Cutoff")}, shadow pass {source.GetShaderPassEnabled("ShadowCaster")}");
                cutout = new Material(source) { name = source.name + " (cutout probe)" };
                cutout.SetFloat("_Surface", 0f); cutout.SetFloat("_ZWrite", 1f);
                cutout.SetFloat("_SrcBlend", 1f); cutout.SetFloat("_DstBlend", 0f); cutout.SetFloat("_SrcBlendAlpha", 1f); cutout.SetFloat("_DstBlendAlpha", 0f);
                cutout.SetFloat("_AlphaClip", 1f); cutout.SetFloat("_Cutoff", .45f);
                cutout.DisableKeyword("_SURFACE_TYPE_TRANSPARENT"); cutout.EnableKeyword("_ALPHATEST_ON");
                cutout.SetOverrideTag("RenderType", "TransparentCutout"); cutout.renderQueue = 2450;
                cutout.SetShaderPassEnabled("DepthOnly", true); cutout.SetShaderPassEnabled("ShadowCaster", false);
                void Use(bool cut)
                {
                    if (cut && swapped.Count == 0)
                        foreach (var r in fences)
                        {
                            if (!r) continue;
                            var was = r.sharedMaterials; var now = (Material[])was.Clone();
                            for (int i = 0; i < now.Length; i++) if (now[i] && now[i].name.StartsWith("ChainLink_Galv")) now[i] = cutout;
                            r.sharedMaterials = now; swapped.Add((r, was));
                        }
                    if (!cut) { foreach (var (r, was) in swapped) if (r) r.sharedMaterials = was; swapped.Clear(); }
                }

                main = Camera.main; mainWas = main && main.enabled;
                probe = new GameObject("Fence probe camera");
                var cam = probe.AddComponent<Camera>(); cam.nearClipPlane = .05f; cam.useOcclusionCulling = true; cam.allowHDR = true;
                var extra = probe.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>(); extra.renderPostProcessing = true;
                if (main && main.TryGetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>(out var mainExtra))
                {
                    extra.renderPostProcessing = mainExtra.renderPostProcessing; extra.antialiasing = mainExtra.antialiasing;
                    extra.requiresDepthOption = mainExtra.requiresDepthOption; extra.requiresColorOption = mainExtra.requiresColorOption;
                }
                var rt = new RenderTexture(1600, 900, 24); cam.targetTexture = rt;
                if (main) main.enabled = false;
                var pipeline = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset;

                // The heavy views the AI-cost census found (camera position, yaw), then a close-up and a far look at the fence.
                var views = new System.Collections.Generic.List<(string name, Vector3 eye, float yaw, bool picture)>
                {
                    ("Combover lot looking west", new Vector3(64f, 2f, 23f), 246f, false),
                    ("estate drive looking south", new Vector3(50f, 2f, 98f), 190f, false),
                    ("court looking south", new Vector3(37f, 2f, 73f), 190f, false),
                    ("mansion front looking south", new Vector3(7f, 3f, 123f), 173f, false),
                    ("north lawn looking south-west", new Vector3(39f, 2f, 136f), 191f, false),
                };
                // The fence piece nearest the estate drive view: a close-up 4 m off it and a far look 25 m off it.
                var nearest = fences.Where(r => r).OrderBy(r => Vector3.Distance(r.bounds.center, new Vector3(50f, 2f, 98f))).FirstOrDefault();
                if (nearest)
                {
                    Vector3 c = nearest.bounds.center; Vector3 across = Vector3.Cross(Vector3.up, nearest.transform.right); across.y = 0f;
                    if (across.sqrMagnitude < .01f) across = Vector3.forward;
                    across.Normalize();
                    float face = Quaternion.LookRotation(-across).eulerAngles.y;
                    views.Add(("fence close-up", new Vector3(c.x, 1.7f, c.z) + across * 4f, face, true));
                    views.Add(("fence far", new Vector3(c.x, 1.7f, c.z) + across * 25f, face, true));
                }
                foreach (var (name, eye, yaw, picture) in views)
                {
                    probe.transform.SetPositionAndRotation(eye, Quaternion.Euler(4f, yaw, 0f)); cam.fieldOfView = main ? main.fieldOfView : 60f;
                    cam.farClipPlane = main ? main.farClipPlane : 320f;
                    if (night) night.viewOverride = probe.transform;
                    if (pipeline) { pipeline.renderScale = 1f; pipeline.upscalingFilter = UnityEngine.Rendering.Universal.UpscalingFilterSelection.Auto; }
                    var line = new StringBuilder($"  {name,-30}");
                    foreach (bool cut in new[] { false, true })
                    {
                        Use(cut);
                        yield return WaitGame(1.5f);
                        sampler.Begin();
                        int until = Time.frameCount + 90; float limit = Time.realtimeSinceStartup + 120f;
                        while (Time.frameCount < until && Time.realtimeSinceStartup < limit) yield return null;
                        sampler.Stop();
                        line.Append($" | {(cut ? "cutout" : "as is ")}: draws {Stat("drawCalls"),5}, frame {Percentile(sampler.frame, .5f),5:F1}, main {Percentile(sampler.main, .5f),5:F1}, " +
                                    $"render {Percentile(sampler.render, .5f),5:F1}, gpu {Percentile(sampler.gpu, .5f),5:F1}");
                        if (picture)
                        {
                            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
                            var was = RenderTexture.active; RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); tex.Apply(); RenderTexture.active = was;
                            File.WriteAllBytes(Path.Combine(folder, $"fence_{label}_{name.Replace(' ', '_')}_{(cut ? "cutout" : "transparent")}.jpg"), tex.EncodeToJPG(90));
                            Object.Destroy(tex);
                        }
                    }
                    Use(false);
                    sb.AppendLine(line.ToString());
                }
            }
            finally
            {
                foreach (var (r, was) in swapped) if (r) r.sharedMaterials = was;
                if (cutout) Object.Destroy(cutout);
                if (night) night.viewOverride = null;
                if (main) main.enabled = mainWas;
                if (probe) Object.Destroy(probe);
                if (sampler != null) Object.Destroy(sampler.gameObject);
                if (gameView != null && sizeWas >= 0) GameViewSize.Select(gameView, sizeWas);
                if (window != IntPtr.Zero) ProbeWindow.SetWindowPos(window, ProbeWindow.NotTopMost, 0, 0, 0, 0, ProbeWindow.NoMoveNoSize);
                restore();
                string file = Path.Combine(folder, $"fence_{label}.txt");
                File.WriteAllText(file, sb.ToString());
                Debug.Log($"[FenceAB] wrote {file}\n{sb}");
            }
        }

        static class ProbeWindow
        {
            [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr window, int command);
            [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr window);
            [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr window, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);
            public static readonly IntPtr TopMost = new IntPtr(-1), NotTopMost = new IntPtr(-2);
            public const uint NoMoveNoSize = 0x0002 | 0x0001;
        }

        static IEnumerator AiDiddyCost(string scene, string code, ushort port)
        {
            string label = Environment.GetEnvironmentVariable("PROBE_LABEL") is { Length: > 0 } l ? l : "probe";
            float stretch = float.TryParse(Environment.GetEnvironmentVariable("PROBE_SECONDS"), out float s) && s > 5f ? s : 40f;
            var sb = new StringBuilder();
            sb.AppendLine($"== AI Diddy cost on {scene}, {label} ({DateTime.Now:yyyy-MM-dd HH:mm}) {SystemInfo.processorType}, {SystemInfo.graphicsDeviceName}, " +
                          $"{SystemInfo.graphicsDeviceType}, power {SystemInfo.batteryStatus}, batch {Application.isBatchMode}");
            string folder = Path.GetFullPath(Path.Combine(Application.dataPath, "../Recordings/Perf_2026-10-23"));
            Directory.CreateDirectory(folder);
            string file = Path.Combine(folder, $"aicost_{code}_{label}.txt");
            var restore = HighAt900();
            IntPtr window = IntPtr.Zero; EditorWindow gameView = null; int sizeWas = -1;
            AiGuestCamera cameraDriver = null; FrameSampler sampler = null; BenchHunterPilot pilot = null;
            try
            {
                yield return WaitGame(1f);
                var players = new Players();
                yield return SoloStart(scene, SoloRole.Hunter, port, players);
                var match = players.Match; var diddy = players.Me;
                Assert.AreEqual(PlayerRole.Hunter, diddy.Role.Value, "the player is Diddy");
                var brain = diddy.GetComponent<HunterBotController>();
                Assert.IsNotNull(brain, "the host gives every player Diddy's brain");
                // The footage's window: maximized and on top (a covered Game view stops drawing), the Game view at 1600x900.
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
                sampler = new GameObject("AI cost sampler").AddComponent<FrameSampler>();

                // The AI plays him, as in the footage (FootageRecordings.DiddyVersusFour).
                diddy.IsBot.Value = true; brain.enabled = true;
                cameraDriver = new GameObject("AI cost camera").AddComponent<AiGuestCamera>(); cameraDriver.Me = diddy;
                yield return WaitGame(12f);
                yield return CostStretch(sb, sampler, "AI plays Diddy", stretch, match, null, () => diddy.transform.position);
                if (match.Phase.Value == MatchPhase.Playing) yield return CanvasExperiment(sb);
                // The benchmark's pilot plays him, as in the first takes (the game's own camera follows a player who isn't a bot).
                Object.Destroy(cameraDriver.gameObject); cameraDriver = null;
                brain.enabled = false; diddy.IsBot.Value = false;
                pilot = new BenchHunterPilot { Me = diddy }; pilot.Listen(true);
                yield return CostStretch(sb, sampler, "pilot plays Diddy", stretch, match, () => pilot.Step());
                pilot.Listen(false); pilot = null;
                // Nobody plays him: he stands where he is while the guests and their AI carry on.
                yield return CostStretch(sb, sampler, "Diddy stands still", 20f, match,
                    () => diddy.SetReviewPredictionInput(Vector2.zero, diddy.transform.eulerAngles.y, false, false));
                sb.AppendLine($"\nmatch phase at the end: {match.Phase.Value}");
            }
            finally
            {
                pilot?.Listen(false);
                if (cameraDriver != null) Object.Destroy(cameraDriver.gameObject);
                if (sampler != null) Object.Destroy(sampler.gameObject);
                Profiler.enabled = false; ProfilerDriver.enabled = false;
                if (gameView != null && sizeWas >= 0) GameViewSize.Select(gameView, sizeWas);
                if (window != IntPtr.Zero) ProbeWindow.SetWindowPos(window, ProbeWindow.NotTopMost, 0, 0, 0, 0, ProbeWindow.NoMoveNoSize);
                restore();
                File.WriteAllText(file, sb.ToString());
                Debug.Log($"[AiDiddyCost] wrote {file}\n{sb}");
            }
        }

        // One stretch: timed for `seconds` of game time (or until the match ends), with a draw census whenever the draw count
        // jumps past 6000 (at most three), then 120 frames under the profiler: the averages and the single worst frame.
        static IEnumerator CostStretch(StringBuilder sb, FrameSampler sampler, string what, float seconds, MatchStateNetwork match, Action step,
            Func<Vector3> where = null)
        {
            sb.AppendLine($"\n-- {what} --");
            float until = Time.time + seconds;
            long peakDraws = 0, censusAt = 6000; int censuses = 0;
            sampler.Begin();
            while (Time.time < until && match.Phase.Value == MatchPhase.Playing)
            {
                step?.Invoke();
                yield return null;
                long draws = Stat("drawCalls");
                peakDraws = Math.Max(peakDraws, draws);
                if (draws > censusAt && censuses < 3)
                {
                    censuses++; censusAt = draws * 13 / 10;
                    var cam = Camera.main;
                    DrawCensus(sb, $"at {draws} draws, game time {Time.time:F0}, Diddy at {(where != null ? where().ToString("F0") : "?")}, " +
                                   $"camera {(cam ? cam.transform.position.ToString("F0") + " looking " + cam.transform.eulerAngles.y.ToString("F0") : "?")}");
                }
            }
            sampler.Stop();
            sb.AppendLine($"  {sampler.frame.Count} frames (median/95th ms): {Timing(sampler)}");
            sb.AppendLine($"  peak draws {peakDraws}; last frame: draws {Stat("drawCalls")}, set-pass {Stat("setPassCalls")}, {Stat("triangles") / 1000}k tris, {Stat("shadowCasters")} shadow casters");
            DrawCensus(sb, "at the end");
            if (match.Phase.Value != MatchPhase.Playing) { sb.AppendLine("  (the match ended)"); yield break; }
            ProfilerDriver.ClearAllFrames(); ProfilerDriver.profileEditor = false; ProfilerDriver.enabled = true; Profiler.enabled = true;
            int profiledUntil = Time.frameCount + 120; float limit = Time.realtimeSinceStartup + 120f;
            while (Time.frameCount < profiledUntil && Time.realtimeSinceStartup < limit) { step?.Invoke(); yield return null; }
            Profiler.enabled = false; ProfilerDriver.enabled = false;
            Markers(sb, ProfilerDriver.firstFrameIndex + 2);
            WorstFrame(sb, ProfilerDriver.firstFrameIndex + 2);
        }

        // Which HUD canvas the batch rebuilds come from: Canvas.BuildBatch over 45 frames with every root canvas on, then with each
        // one switched off in turn (only those with something on them), biggest drop first.
        static IEnumerator CanvasExperiment(StringBuilder sb)
        {
            var handles = new System.Collections.Generic.List<Unity.Profiling.LowLevel.Unsafe.ProfilerRecorderHandle>();
            Unity.Profiling.LowLevel.Unsafe.ProfilerRecorderHandle.GetAvailable(handles);
            var found = handles.Select(Unity.Profiling.LowLevel.Unsafe.ProfilerRecorderHandle.GetDescription).FirstOrDefault(d => d.Name == "Canvas.BuildBatch");
            if (found.Name == null) { sb.AppendLine("  canvas experiment: no Canvas.BuildBatch marker"); yield break; }
            var roots = Object.FindObjectsByType<Canvas>(FindObjectsInactive.Exclude)
                .Where(c => c.isRootCanvas && c.enabled && c.GetComponentsInChildren<UnityEngine.UI.Graphic>(false).Length > 0).ToArray();
            using var build = Unity.Profiling.ProfilerRecorder.StartNew(found.Category, found.Name, 64);
            float Average()
            {
                if (build.Count == 0) return 0f;
                double sum = 0; for (int i = 0; i < build.Count; i++) sum += build.GetSample(i).Value;
                return (float)(sum / build.Count / 1e6);
            }
            IEnumerator Frames(int n) { int until = Time.frameCount + n; while (Time.frameCount < until) yield return null; }
            yield return Frames(45);
            float all = Average();
            sb.AppendLine($"\n  canvas experiment: Canvas.BuildBatch {all:F2} ms a frame with all {roots.Length} root canvases on; switched off one at a time:");
            var rows = new System.Collections.Generic.List<(string name, int graphics, string mode, float ms)>();
            foreach (var canvas in roots)
            {
                if (!canvas) continue;
                canvas.enabled = false;
                yield return Frames(45);
                rows.Add((Tidy(canvas.name), canvas.GetComponentsInChildren<UnityEngine.UI.Graphic>(false).Length, canvas.renderMode.ToString(), Average()));
                if (canvas) canvas.enabled = true;
            }
            foreach (var r in rows.OrderBy(r => r.ms).Take(12))
                sb.AppendLine($"    {all - r.ms,6:F2} ms less without '{r.name}' ({r.graphics} graphics, {r.mode})");
        }

        // What is being drawn: every visible renderer, grouped by kind, scene root and first material, biggest groups first.
        static void DrawCensus(StringBuilder sb, string when)
        {
            var visible = Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude).Where(r => r.enabled && r.isVisible).ToArray();
            sb.AppendLine($"  census {when}: {visible.Length} visible renderers, {visible.Count(Transparent)} transparent; " +
                          $"particle systems playing {Object.FindObjectsByType<ParticleSystem>(FindObjectsInactive.Exclude).Count(p => p.isPlaying)}, " +
                          $"trails {Object.FindObjectsByType<TrailRenderer>(FindObjectsInactive.Exclude).Count(t => t.enabled)}, " +
                          $"lines {Object.FindObjectsByType<LineRenderer>(FindObjectsInactive.Exclude).Count(l => l.enabled)}");
            foreach (var g in visible.GroupBy(r => $"{r.GetType().Name} | {Tidy(r.transform.root.name)} | {(r.sharedMaterial ? Tidy(r.sharedMaterial.name) : "-")}{(Transparent(r) ? " [transparent]" : "")}")
                         .OrderByDescending(g => g.Count()).Take(20))
                sb.AppendLine($"    {g.Count(),6}  {g.Key}");
            // The transparent pass by the material that puts each renderer in it (not the first one), with its shader and queue.
            sb.AppendLine("    transparent materials:");
            foreach (var g in visible.SelectMany(r => r.sharedMaterials.Where(m => m && m.renderQueue > 2500).Select(m => (r, m)))
                         .GroupBy(x => $"{Tidy(x.m.name)} ({x.m.shader.name}, queue {x.m.renderQueue}) under {Tidy(x.r.transform.root.name)}")
                         .OrderByDescending(g => g.Count()).Take(12))
                sb.AppendLine($"      {g.Count(),6}  {g.Key}");
        }

        static bool Transparent(Renderer r) { foreach (var m in r.sharedMaterials) if (m && m.renderQueue > 2500) return true; return false; }
        static string Tidy(string name) => System.Text.RegularExpressions.Regex.Replace(name ?? "", @"\s*\(\d+\)|\s*\(Clone\)|\s*\(Instance\)|\s*\d+$", "");

        // The slowest profiled frame on the main thread, and its heaviest markers by self time (a spike averaged into the
        // other frames hides what caused it).
        static void WorstFrame(StringBuilder sb, int firstFrame)
        {
            int worst = -1; float worstMs = 0f;
            for (int f = Mathf.Max(firstFrame, ProfilerDriver.firstFrameIndex); f <= ProfilerDriver.lastFrameIndex; f++)
            {
                using var view = ProfilerDriver.GetHierarchyFrameDataView(f, 0, HierarchyFrameDataView.ViewModes.MergeSamplesWithTheSameName, HierarchyFrameDataView.columnSelfTime, false);
                if (view == null || !view.valid) continue;
                if (view.frameTimeMs > worstMs) { worstMs = view.frameTimeMs; worst = f; }
            }
            if (worst < 0) return;
            using var w = ProfilerDriver.GetHierarchyFrameDataView(worst, 0, HierarchyFrameDataView.ViewModes.MergeSamplesWithTheSameName, HierarchyFrameDataView.columnSelfTime, false);
            sb.AppendLine($"  worst profiled frame: {worstMs:F1} ms; heaviest by self time:");
            var rows = new System.Collections.Generic.List<(string name, float ms, string path)>();
            var stack = new System.Collections.Generic.Stack<int>(); stack.Push(w.GetRootItemID());
            var children = new System.Collections.Generic.List<int>(); var ancestors = new System.Collections.Generic.List<int>();
            while (stack.Count > 0)
            {
                int id = stack.Pop();
                w.GetItemChildren(id, children);
                foreach (int c in children) stack.Push(c);
                if (id == w.GetRootItemID()) continue;
                w.GetItemAncestors(id, ancestors);
                rows.Add((w.GetItemName(id), w.GetItemColumnDataAsFloat(id, HierarchyFrameDataView.columnSelfTime), string.Join(" / ", ancestors.Take(4).Select(a => w.GetItemName(a)))));
            }
            foreach (var r in rows.OrderByDescending(r => r.ms).Take(14)) sb.AppendLine($"    {r.ms,7:F2}  {r.name}   (in {r.path})");
        }
    }
}
#endif
