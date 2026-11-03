#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using Unity.Profiling;
using Unity.Profiling.LowLevel;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor.Tests
{
    public sealed partial class ControllerMenuPlayTests
    {
        /// <summary>
        /// Opt-in, play mode: what the White Party costs a phone, view by view, in a solo match drawn by the game camera at a
        /// phone's shape (1600x720). Per view: draw calls, set-pass calls and triangles, and the draw calls without moonlight
        /// shadows; moonlight shadow casters within the shadow distance, by size; the snow's particles per layer and how many
        /// full screens of blended pixels each layer covers (every particle's quad projected at its current size, and the
        /// lamplight shafts' quads); the CPU the frame, the late updates and the particle systems take with the snow on and
        /// off, with the garbage allocated per frame and which scripts allocate it (from the editor profiler). With the phone
        /// tier it also counts the draw calls with its shadows reaching 32 m and with its small props casting again. Run
        /// Unity with PH_EMULATE_PHONE=1 for the phone tier (counted at Medium). Appended to
        /// Recordings/WhiteParty_2026-10-27/phone_cost.txt under PHONE_COUNT_LABEL.
        /// </summary>
        [UnityTest, Explicit, Timeout(1200000)]
        public IEnumerator WhitePartyPhoneCost()
        {
            SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            var start = SessionController.Instance.StartSoloAsync(WhitePartyLayout.Scene, SoloRole.Survivor, SoloDifficulty.Normal, 3, 27104);
            yield return Until(() => start.IsCompleted, "Solo host did not start");
            Assert.IsTrue(start.Result.success, start.Result.errorMessage);
            yield return Until(() => MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned, "The White Party did not load", 180);
            var match = MatchStateNetwork.Instance;
            yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Solo match did not start on its own", 150);
            var all = Object.FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None).Where(c => c.IsSpawned).ToList();
            foreach (var hunter in all.Where(c => c.Role.Value == PlayerRole.Hunter))
            {
                hunter.GetComponent<HunterBotController>().enabled = false;
                hunter.TeleportServer(new Vector3(-40f, .2f, -60f), 0f);
            }
            foreach (var bot in all.Where(c => c.IsBot.Value && c.Role.Value == PlayerRole.Survivor)) { var t = bot.GetComponent<SurvivorTactics>(); if (t) t.enabled = false; }
            var me = NetworkPlayerCharacter.LocalPlayer;
            Assert.IsNotNull(me, "a local player");
            // With shots, no party events: a blackout or a sweep's spotlight in one run's frame and not the other's isn't the scene.
            if (System.Environment.GetEnvironmentVariable("PHONE_COST_SHOTS") is { Length: > 0 })
            {
                var flags = BindingFlags.Instance | BindingFlags.NonPublic;
                typeof(MatchStateNetwork).GetField("_nextEventIn", flags).SetValue(match, float.MaxValue);
                typeof(MatchStateNetwork).GetMethod("EndPartyEventServer", flags).Invoke(match, null);
            }
            var snow = Object.FindFirstObjectByType<SnowfallPresenter>();
            Assert.IsNotNull(snow, "it snows");
            var layers = snow.GetComponentsInChildren<ParticleSystem>(true);
            var shafts = snow.GetComponentsInChildren<MeshRenderer>(true).FirstOrDefault(r => r.name == "Lamplight shafts");

            bool phone = !ProjectHollywood.Config.RuntimePlayerSettings.DesktopDisplay;
            string settingsWere = JsonUtility.ToJson(ProjectHollywood.Config.RuntimePlayerSettings.Data);
            if (phone)
            {
                ProjectHollywood.Config.RuntimePlayerSettings.Data.SetPreset(ProjectHollywood.Config.PlayerSettingsData.MediumPreset, true);
                ProjectHollywood.Config.RuntimePlayerSettings.Apply();
            }
            var urp = (QualitySettings.renderPipeline ?? GraphicsSettings.currentRenderPipeline) as UniversalRenderPipelineAsset;
            var cam = Camera.main;
            Assert.IsNotNull(cam, "a game camera");
            var rt = new RenderTexture(1600, 720, 24) { antiAliasing = 1 };
            var targetWas = cam.targetTexture;
            cam.targetTexture = rt;

            using var mainThread = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread", 15);
            using var late = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "LateBehaviourUpdate", 15);
            using var garbage = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame", 15);
            using var setPass = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count", 15);
            var markers = new List<(string name, ProfilerRecorder recorder)>();
            var handles = new List<ProfilerRecorderHandle>();
            ProfilerRecorderHandle.GetAvailable(handles);
            foreach (var h in handles)
            {
                var d = ProfilerRecorderHandle.GetDescription(h);
                if (d.Name.StartsWith("ParticleSystem.") && d.UnitType == ProfilerMarkerDataUnit.TimeNanoseconds)
                    markers.Add((d.Name, ProfilerRecorder.StartNew(d.Category, d.Name, 15)));
            }

            // Median per frame over n frames: [0] main thread ms, [1] late updates ms, [2] garbage KB, [3] draw calls,
            // [4] set-pass, [5] triangles, then one per particle marker (ms).
            IEnumerator Sample(int n, double[] into)
            {
                var rows = new List<double[]>();
                for (int f = 0; f < n; f++)
                {
                    int frame = Time.frameCount;
                    while (Time.frameCount == frame) yield return null;
                    var row = new double[6 + markers.Count];
                    row[0] = mainThread.LastValue * 1e-6; row[1] = late.LastValue * 1e-6; row[2] = garbage.LastValue / 1024.0;
                    row[3] = Stat("drawCalls"); row[4] = setPass.LastValue; row[5] = Stat("triangles");
                    for (int m = 0; m < markers.Count; m++) row[6 + m] = markers[m].recorder.LastValue * 1e-6;
                    rows.Add(row);
                }
                for (int c = 0; c < into.Length; c++) { var col = rows.Select(r => r[c]).OrderBy(v => v).ToList(); into[c] = (col[(col.Count - 1) / 2] + col[col.Count / 2]) * .5; }
            }

            void SnowOn(bool show)
            {
                snow.enabled = show;
                foreach (var ps in layers) { ps.GetComponent<ParticleSystemRenderer>().enabled = show; if (show) ps.Play(); else ps.Pause(); }
                if (shafts) shafts.enabled = show;
            }

            var casters = Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None)
                .Where(r => r.enabled && r.gameObject.activeInHierarchy && r.shadowCastingMode != ShadowCastingMode.Off).ToArray();
            var sb = new StringBuilder();
            string label = System.Environment.GetEnvironmentVariable("PHONE_COUNT_LABEL") is { Length: > 0 } l ? l : "cost";
            var sw = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 200; i++) Object.FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None);
            double findUs = sw.Elapsed.TotalMilliseconds * 1000.0 / 200;
            sb.AppendLine($"== {label} ({System.DateTime.Now:HH:mm}) {(phone ? "phone tier, Medium" : "desktop tier")}; shadow distance {urp?.shadowDistance:0} m, " +
                $"{urp?.shadowCascadeCount} cascades; {casters.Length} shadow-casting mesh renderers; " +
                $"a FindObjectsByType<NetworkPlayerCharacter> takes {findUs:0} us ({Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None).Length} scripts in the scene)");
            sb.AppendLine("particle markers: " + string.Join(", ", markers.Select((m, i) => $"p{i}={m.name}")));

            var views = new (string name, Vector3 feet, float yaw, float pitch)[]
            {
                ("street", new Vector3(-52f, .12f, -2.5f), 80f, 4f),
                ("streetlight", new Vector3(-48f, .12f, 1.5f), 330f, 14f),
                ("townhouse", new Vector3(35f, .12f, -1.5f), 0f, 12f),
                ("crossing", new Vector3(-8f, .12f, -8f), 45f, 6f),
                ("park", new Vector3(20f, .15f, -16f), 140f, 4f),
                ("lamplight", new Vector3(-38f, .12f, -4.5f), 292f, -4f),
                ("townhouse inside", new Vector3(35f, 1.0f, 22f), 90f, 0f),
            };
            var on = new double[6 + markers.Count]; var off = new double[6 + markers.Count]; var unshadowed = new double[6 + markers.Count];
            var far32 = new double[6 + markers.Count];
            var garbageAll = new Dictionary<string, long>(); var garbageView = new Dictionary<string, long>();
            ParticleSystem.Particle[] buffer = null;
            var polyA = new List<Vector3>(); var polyB = new List<Vector3>(); var quad = new List<Vector3>();
            try
            {
                foreach (var (name, feet, yaw, pitch) in views)
                {
                    me.TeleportServer(feet, yaw);
                    float until = Time.time + 9f;   // the fall's box refills round the new spot (its flakes live 7.5-9.5 s)
                    while (Time.time < until) { Aim(me, yaw, pitch); yield return null; }
                    Aim(me, yaw, pitch);
                    var fills = new StringBuilder(); float fillTotal = 0f; int alive = 0;
                    foreach (var ps in layers)
                    {
                        float fill = Fill(ps, cam, ref buffer); fillTotal += fill; alive += ps.particleCount;
                        fills.Append($"{ps.name} {ps.particleCount}/{fill:0.00}, ");
                    }
                    float shaftFill = shafts ? ShaftFill(shafts, cam, quad, polyA, polyB) : 0f;
                    fillTotal += shaftFill;
                    int[] bySize = new int[4];
                    float reach = urp ? urp.shadowDistance : 0f;
                    var eye = cam.transform.position;
                    foreach (var r in casters)
                    {
                        if (!r || r.bounds.SqrDistance(eye) > reach * reach) continue;
                        float s = r.bounds.size.magnitude;
                        bySize[s < .5f ? 0 : s < 1f ? 1 : s < 2f ? 2 : 3]++;
                    }
                    yield return Sample(30, on);
                    if (urp)
                    {
                        float was = urp.shadowDistance; urp.shadowDistance = 0f;
                        yield return Sample(10, unshadowed);
                        urp.shadowDistance = 32f;
                        yield return Sample(10, far32);
                        urp.shadowDistance = was;
                    }
                    garbageView.Clear();
                    yield return RecordGarbage(12, garbageView, name == "street" ? CallHudParts : (System.Action)null);
                    var hudParts = garbageView.Where(kv => kv.Key.StartsWith(ProbeSample)).ToList();
                    foreach (var kv in hudParts) garbageView.Remove(kv.Key);
                    if (hudParts.Count > 0)
                        sb.AppendLine("   HUD garbage per call: " + string.Join(", ", hudParts.OrderByDescending(kv => kv.Value)
                            .Select(kv => $"{kv.Key.Substring(ProbeSample.Length)} {kv.Value / HudCalls} B")));
                    foreach (var kv in garbageView)
                        if (!kv.Key.Contains(nameof(ProbeRunner)))   // the measured HUD calls' own reflection
                            garbageAll[kv.Key] = (garbageAll.TryGetValue(kv.Key, out var b) ? b : 0) + kv.Value;
                    SnowOn(false);
                    yield return Sample(30, off);
                    // PHONE_COST_SHOTS=<folder under Recordings>: this view without snow (so runs compare frame to frame), as <label>_<view>.jpg.
                    if (System.Environment.GetEnvironmentVariable("PHONE_COST_SHOTS") is { Length: > 0 } shots)
                    {
                        var was = RenderTexture.active; RenderTexture.active = rt;
                        var image = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
                        image.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); image.Apply(); RenderTexture.active = was;
                        string folder = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "../Recordings", shots));
                        System.IO.Directory.CreateDirectory(folder);
                        System.IO.File.WriteAllBytes(System.IO.Path.Combine(folder, $"{label}_{name.Replace(' ', '_')}.jpg"), image.EncodeToJPG(92));
                        // The lamps lit within 20 m, so a frame that differs can be told apart from a different lamp being on.
                        var lit = Object.FindObjectsByType<Light>(FindObjectsSortMode.None)
                            .Where(x => x.isActiveAndEnabled && x.type != LightType.Directional && x.intensity > 0f && (x.transform.position - cam.transform.position).sqrMagnitude < 400f)
                            .Select(x => $"{x.name} {x.transform.position:F1} {x.intensity:0.##}").OrderBy(x => x, System.StringComparer.Ordinal);
                        System.IO.File.WriteAllLines(System.IO.Path.Combine(folder, $"{label}_{name.Replace(' ', '_')}_lights.txt"), lit);
                        Object.Destroy(image);
                    }
                    SnowOn(true);
                    // PHONE_COST_ROOTS=1: what each scene root costs this view (its renderers switched off for a few frames).
                    var byRoot = new StringBuilder();
                    if (System.Environment.GetEnvironmentVariable("PHONE_COST_ROOTS") == "1")
                    {
                        var without = new double[6 + markers.Count];
                        foreach (var group in RootGroups())
                        {
                            var shown = group.Value.Where(r => r && r.enabled).ToList();
                            foreach (var r in shown) r.enabled = false;
                            yield return Sample(6, without);
                            foreach (var r in shown) r.enabled = true;
                            double d = on[3] - without[3], t = on[5] - without[5];
                            if (d >= 5 || t >= 20000) byRoot.Append($"{group.Key} {d:0}/{t / 1000:0}k; ");
                        }
                    }
                    sb.AppendLine($"{name}: draws {on[3]:0} (shadows to 32 m {far32[3]:0}; no shadows {unshadowed[3]:0}; " +
                        $"snow off {off[3]:0}), set-pass {on[4]:0}, tris {on[5] / 1000:0}k; casters in {reach:0} m by size <.5/<1/<2/2+ m: {string.Join("/", bySize)}");
                    if (byRoot.Length > 0) sb.AppendLine("   draws/tris by root (switched off): " + byRoot);
                    sb.AppendLine("   garbage over 12 frames by source: " + string.Join("; ", garbageView.OrderByDescending(kv => kv.Value).Take(5).Select(kv => $"{kv.Value / 1024.0:0.0} KB {kv.Key}")));
                    sb.AppendLine($"   snow: {alive} particles, {fillTotal:0.00} screens of blended fill ({fills}shafts {shaftFill:0.00})");
                    var particleOn = string.Join(" ", markers.Select((m, i) => (i, on[6 + i], off[6 + i])).Where(x => x.Item2 > .005).Select(x => $"p{x.i} {x.Item2:0.00}({x.Item3:0.00})"));
                    sb.AppendLine($"   cpu ms snow on (off): main thread {on[0]:0.0} ({off[0]:0.0}), late updates {on[1]:0.00} ({off[1]:0.00}), " +
                        $"garbage {on[2]:0.0} KB ({off[2]:0.0} KB)/frame; particles {particleOn}");
                }
            }
            finally
            {
                SnowOn(true);
                foreach (var m in markers) m.recorder.Dispose();
                cam.targetTexture = targetWas; rt.Release(); Object.Destroy(rt);
                if (phone)
                {
                    JsonUtility.FromJsonOverwrite(settingsWere, ProjectHollywood.Config.RuntimePlayerSettings.Data);
                    ProjectHollywood.Config.RuntimePlayerSettings.Apply();
                }
            }
            sb.AppendLine("garbage over all views by source:");
            foreach (var kv in garbageAll.OrderByDescending(kv => kv.Value).Take(25)) sb.AppendLine($"   {kv.Value / 1024.0,8:0.0} KB  {kv.Key}");
            var path = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "../Recordings/WhiteParty_2026-10-27/phone_cost.txt"));
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
            System.IO.File.AppendAllText(path, sb.ToString() + System.Environment.NewLine);
            Debug.Log("[WhitePartyPhoneCost] " + sb);
        }

        // The HUD's per-frame refreshes, each called HudCalls more times inside a profiler sample of its own, so RecordGarbage
        // says what each allocates per call: GameplayHudUI's Update* parts that take the match and/or the local player, and
        // the other HUD scripts' whole Update/LateUpdate. (Unity's Mono reports no per-thread allocation count to read instead.)
        const string ProbeSample = "Probe: ";
        const int HudCalls = 5;
        static void CallHudParts()
        {
            const BindingFlags any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            var match = MatchStateNetwork.Instance; var local = NetworkPlayerCharacter.LocalPlayer;
            void Call(Object target, MethodInfo method, object[] args, string label)
            {
                var marker = new ProfilerMarker(ProbeSample + label);
                for (int i = 0; i < HudCalls; i++) using (marker.Auto()) method.Invoke(target, args);
            }
            var hud = Object.FindFirstObjectByType<ProjectHollywood.UI.GameplayHudUI>();
            if (hud)
                foreach (var m in typeof(ProjectHollywood.UI.GameplayHudUI).GetMethods(any).Where(m => m.Name.StartsWith("Update") && m.ReturnType == typeof(void)))
                {
                    var ps = m.GetParameters();
                    if (ps.Any(p => p.ParameterType != typeof(MatchStateNetwork) && p.ParameterType != typeof(NetworkPlayerCharacter))) continue;
                    Call(hud, m, ps.Select(p => p.ParameterType == typeof(MatchStateNetwork) ? (object)match : local).ToArray(), "GameplayHudUI." + m.Name);
                }
            foreach (var behaviour in Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
            {
                var type = behaviour.GetType();
                if (!behaviour.isActiveAndEnabled || type.Namespace != "ProjectHollywood.UI" || type == typeof(ProjectHollywood.UI.GameplayHudUI)) continue;
                foreach (var name in new[] { "Update", "LateUpdate" })
                    if (type.GetMethod(name, any, null, System.Type.EmptyTypes, null) is { } m) Call(behaviour, m, null, $"{type.Name}.{name}");
            }
        }

        sealed class ProbeRunner : MonoBehaviour
        {
            public System.Action pending;
            private void Update() { var run = pending; pending = null; run?.Invoke(); }
        }

        // Garbage by who allocates it, from the profiler's GC.Alloc samples on the main thread over the next `frames` frames:
        // the nearest script callback above each allocation ("X.Update() [Invoke]") and the sample right above it, or the
        // nearest "Probe: " sample (`during` runs in the first recorded frame).
        static IEnumerator RecordGarbage(int frames, Dictionary<string, long> into, System.Action during = null)
        {
            UnityEditorInternal.ProfilerDriver.ClearAllFrames();
            UnityEditorInternal.ProfilerDriver.enabled = true;
            // The test's coroutine ticks faster than game frames, and runs in the editor loop, which the profiler records as
            // one sample in play mode: `during` runs from a script's Update in a frame that is being recorded.
            for (int f = Time.frameCount + 2; Time.frameCount < f;) yield return null;
            var runner = during != null ? new GameObject("Probe runner").AddComponent<ProbeRunner>() : null;
            if (runner) runner.pending = during;
            for (int f = Time.frameCount + frames; Time.frameCount < f;) yield return null;
            if (runner) Object.Destroy(runner.gameObject);
            UnityEditorInternal.ProfilerDriver.enabled = false;
            int first = UnityEditorInternal.ProfilerDriver.firstFrameIndex, last = UnityEditorInternal.ProfilerDriver.lastFrameIndex;
            if (last < 0) { into["(the profiler recorded no frames)"] = 0; yield break; }
            var stack = new List<(int index, int left)>();
            for (int frame = Mathf.Max(0, first); frame <= last; frame++)
            {
                using var view = UnityEditorInternal.ProfilerDriver.GetRawFrameDataView(frame, 0);
                if (view == null || !view.valid) continue;
                int gc = view.GetMarkerId("GC.Alloc");
                stack.Clear();
                for (int i = 0; i < view.sampleCount; i++)
                {
                    while (stack.Count > 0 && stack[stack.Count - 1].left == 0) stack.RemoveAt(stack.Count - 1);
                    if (stack.Count > 0) { var top = stack[stack.Count - 1]; top.left--; stack[stack.Count - 1] = top; }
                    if (view.GetSampleMarkerId(i) == gc)
                    {
                        string script = null, parent = stack.Count > 0 ? view.GetSampleName(stack[stack.Count - 1].index) : "?";
                        for (int s = stack.Count - 1; s >= 0 && script == null; s--)
                        {
                            string n = view.GetSampleName(stack[s].index);
                            if (n.StartsWith(ProbeSample) || n.Contains("[Invoke]") || n.Contains("[Coroutine")) script = n;
                        }
                        string key = script != null && script.StartsWith(ProbeSample) ? script
                            : script == null || script == parent ? parent : script + " > " + parent;
                        into[key] = (into.TryGetValue(key, out var bytes) ? bytes : 0) + view.GetSampleMetadataAsLong(i, 0);
                    }
                    stack.Add((i, view.GetSampleChildrenCount(i)));
                }
            }
        }

        // Full screens of blended pixels a particle system's quads cover: each particle at its current size (stretched ones
        // by their length too), at its depth, clipped to the screen. Faint and fully transparent texels cost the same.
        // The White Party's mesh renderers by scene root ("15", "16", ...), with the modelled facades ("facades") and the
        // rear city facades ("rear") counted apart from the roots they sit under.
        static Dictionary<string, List<MeshRenderer>> RootGroups()
        {
            var groups = new Dictionary<string, List<MeshRenderer>>();
            var scene = SceneManager.GetSceneByName(WhitePartyLayout.Scene);
            if (!scene.IsValid()) return groups;
            foreach (var root in scene.GetRootGameObjects())
                foreach (var r in root.GetComponentsInChildren<MeshRenderer>(false))
                {
                    string key = root.name.Length > 2 && char.IsDigit(root.name[0]) ? root.name.Substring(0, 2) : root.name;
                    for (var p = r.transform; p; p = p.parent)
                    {
                        if (p.name.EndsWith("rear facades")) { key = "rear"; break; }
                        if (p.name == "Modelled facade") { key = "facades"; break; }
                    }
                    if (!groups.TryGetValue(key, out var list)) groups[key] = list = new List<MeshRenderer>();
                    list.Add(r);
                }
            return groups;
        }

        static float Fill(ParticleSystem ps, Camera cam, ref ParticleSystem.Particle[] buffer)
        {
            if (!ps || !ps.gameObject.activeInHierarchy || ps.particleCount == 0) return 0f;
            int n = ps.particleCount;
            if (buffer == null || buffer.Length < n) buffer = new ParticleSystem.Particle[Mathf.NextPowerOfTwo(n)];
            n = ps.GetParticles(buffer, n);
            var r = ps.GetComponent<ParticleSystemRenderer>();
            bool stretch = r.renderMode == ParticleSystemRenderMode.Stretch;
            float k = .5f / Mathf.Tan(cam.fieldOfView * .5f * Mathf.Deg2Rad), half = cam.aspect * .5f;
            var view = cam.worldToCameraMatrix;
            var space = ps.main.simulationSpace == ParticleSystemSimulationSpace.Local ? ps.transform.localToWorldMatrix : Matrix4x4.identity;
            double area = 0;
            for (int i = 0; i < n; i++)
            {
                var p = view.MultiplyPoint3x4(space.MultiplyPoint3x4(buffer[i].position));
                float z = -p.z;
                if (z < cam.nearClipPlane) continue;
                float size = buffer[i].GetCurrentSize(ps), h = Mathf.Min(size * k / z, r.maxParticleSize), w = h;
                if (stretch) w = Mathf.Min((size * r.lengthScale + buffer[i].totalVelocity.magnitude * r.velocityScale) * k / z, 2f);
                float x = p.x * k / z, y = p.y * k / z;
                area += Overlap(x - w * .5f, x + w * .5f, -half, half) * Overlap(y - h * .5f, y + h * .5f, -.5f, .5f);
            }
            return (float)(area / cam.aspect);
        }

        static float Overlap(float a0, float a1, float b0, float b1) => Mathf.Max(0f, Mathf.Min(a1, b1) - Mathf.Max(a0, b0));

        // The lamplight shafts' quads (four corners each), clipped to the near plane, projected, clipped to the screen.
        static float ShaftFill(MeshRenderer shafts, Camera cam, List<Vector3> quad, List<Vector3> a, List<Vector3> b)
        {
            var mesh = shafts.GetComponent<MeshFilter>().sharedMesh;
            if (!mesh || !shafts.enabled) return 0f;
            var verts = mesh.vertices;
            var toView = cam.worldToCameraMatrix * shafts.localToWorldMatrix;
            float k = .5f / Mathf.Tan(cam.fieldOfView * .5f * Mathf.Deg2Rad), half = cam.aspect * .5f, near = cam.nearClipPlane;
            double area = 0;
            for (int q = 0; q + 3 < verts.Length; q += 4)
            {
                quad.Clear();
                foreach (int c in new[] { 0, 1, 3, 2 }) { var v = toView.MultiplyPoint3x4(verts[q + c]); quad.Add(new Vector3(v.x, v.y, -v.z)); }
                ClipPolygon(quad, a, v => v.z - near);
                for (int i = 0; i < a.Count; i++) a[i] = new Vector3(a[i].x * k / a[i].z, a[i].y * k / a[i].z, 0f);
                ClipPolygon(a, b, v => v.x + half); ClipPolygon(b, a, v => half - v.x);
                ClipPolygon(a, b, v => v.y + .5f); ClipPolygon(b, a, v => .5f - v.y);
                double s = 0;
                for (int i = 0; i < a.Count; i++) { var p0 = a[i]; var p1 = a[(i + 1) % a.Count]; s += p0.x * p1.y - p1.x * p0.y; }
                area += System.Math.Abs(s) * .5;
            }
            return (float)(area / cam.aspect);
        }

        // Sutherland-Hodgman: keeps the part of a convex polygon where inside(v) >= 0.
        static void ClipPolygon(List<Vector3> from, List<Vector3> into, System.Func<Vector3, float> inside)
        {
            into.Clear();
            for (int i = 0; i < from.Count; i++)
            {
                var p = from[i]; var q = from[(i + 1) % from.Count];
                float dp = inside(p), dq = inside(q);
                if (dp >= 0f) into.Add(p);
                if (dp >= 0f != dq >= 0f) into.Add(Vector3.Lerp(p, q, dp / (dp - dq)));
            }
        }
    }
}
#endif
