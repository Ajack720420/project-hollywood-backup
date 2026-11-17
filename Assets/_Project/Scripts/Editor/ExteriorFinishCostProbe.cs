#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using ProjectHollywood.Config;
using ProjectHollywood.Editor.ExteriorFinish;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ProjectHollywood.Editor.Tests
{
    public sealed partial class ControllerMenuPlayTests
    {
        // Opt-in and windowed (batch mode has no GPU timings): what the exterior finish costs on this PC. A solo match on the
        // map EF_MAPS names, then each house view the review shoots, drawn by one 1600x900 camera at the Medium preset, 60
        // frames a run, alternating finished / as before (the recorded original meshes and materials put back in memory)
        // four times, so drift cancels out. GPU and render-thread medians for each state, and the triangles drawn.
        // Output: Recordings/ExteriorFinish_2026-11-16/cost_<map>.txt
        [UnityTest, Explicit, Timeout(3600000)]
        public IEnumerator ExteriorFinishCostProbe()
        {
            string map = System.Environment.GetEnvironmentVariable("EF_MAPS") is { Length: > 0 } m ? m.Split(',')[0] : "FreakwoodHills";
            var cfg = ExteriorFinishBaker.Configs.First(c => c.map == map);
            var sb = new StringBuilder();
            sb.AppendLine($"== exterior finish cost on {map} ({System.DateTime.Now:yyyy-MM-dd HH:mm}): {SystemInfo.graphicsDeviceName}, {SystemInfo.graphicsDeviceType}, batch {Application.isBatchMode}");
            string settingsWere = JsonUtility.ToJson(RuntimePlayerSettings.Data);
            RuntimePlayerSettings.Data.SetPreset(PlayerSettingsData.MediumPreset);
            RuntimePlayerSettings.Data.frameLimit = 0; RuntimePlayerSettings.Data.vSync = false;
            RuntimePlayerSettings.Apply();
            SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            var start = SessionController.Instance.StartSoloAsync(Path.GetFileNameWithoutExtension(cfg.scene), SoloRole.Hunter, SoloDifficulty.Normal, 3);
            yield return Until(() => start.IsCompleted, "Solo host did not start", 600);
            Assert.IsTrue(start.Result.success, start.Result.errorMessage);
            yield return Until(() => MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned && NetworkPlayerCharacter.LocalPlayer, "Solo scene did not load", 900);
            yield return GameSeconds(3f);

            // Play mode has its own copies of the scene's objects: the finished renderers are found again by their paths.
            var byPath = new Dictionary<string, MeshRenderer>();
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include)) byPath[ExteriorFinishSurvey.PathOf(r.transform)] = r;
            var states = new List<(MeshRenderer renderer, Mesh finishedMesh, Material[] finishedMaterials, Mesh mesh, Material[] materials)>();
            int unmatched = 0;
            foreach (var (path, mesh, materials) in ExteriorFinishBaker.RecordedOriginals(cfg))
            {
                if (!byPath.TryGetValue(path, out var r) || !r.TryGetComponent<MeshFilter>(out var f)) { unmatched++; continue; }
                states.Add((r, f.sharedMesh, r.sharedMaterials, mesh, materials));
            }
            sb.AppendLine($"{states.Count} finished renderers found in play ({unmatched} not found)");
            Assert.Greater(states.Count, 0, "no finished renderer to compare");
            // 0 as before; 1 the refined meshes with the original Lit materials (what the extra geometry costs); 2 finished.
            void Apply(int state)
            {
                foreach (var s in states)
                {
                    s.renderer.GetComponent<MeshFilter>().sharedMesh = state == 0 ? s.mesh : s.finishedMesh;
                    s.renderer.sharedMaterials = state == 2 ? s.finishedMaterials : s.materials;
                }
            }

            var views = ExteriorFinishReview.Views(cfg);
            var sampler = new GameObject("Frame sampler").AddComponent<FrameSampler>();
            var main = Camera.main; bool mainWas = main && main.enabled;
            var pipeline = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            int msaa = pipeline ? pipeline.msaaSampleCount : 1;
            var go = new GameObject("Probe camera");
            var cam = go.AddComponent<Camera>(); cam.nearClipPlane = .05f; cam.useOcclusionCulling = true; cam.allowHDR = true; cam.allowMSAA = true; cam.fieldOfView = 58f;
            var extra = go.AddComponent<UniversalAdditionalCameraData>(); extra.renderPostProcessing = true;
            if (main && main.TryGetComponent<UniversalAdditionalCameraData>(out var mainExtra))
            {
                extra.renderPostProcessing = mainExtra.renderPostProcessing; extra.antialiasing = mainExtra.antialiasing;
                extra.requiresDepthOption = mainExtra.requiresDepthOption; extra.requiresColorOption = mainExtra.requiresColorOption;
            }
            var rt = new RenderTexture(1600, 900, 24) { antiAliasing = msaa };
            cam.targetTexture = rt;
            var night = NightLightingDirector.Instance;
            float gpuOnAll = 0, gpuOffAll = 0, gpuMeshAll = 0; int counted = 0;
            try
            {
                if (main) main.enabled = false;
                sb.AppendLine("view                                   gpu: before | refined mesh, Lit | finished (ms, median)   render thread before -> finished   triangles before | refined | finished");
                foreach (var (name, eye, at) in views)
                {
                    go.transform.position = eye; go.transform.LookAt(at);
                    if (night) night.viewOverride = go.transform;
                    cam.farClipPlane = main ? main.farClipPlane : 400f;
                    if (pipeline) { pipeline.renderScale = 1f; pipeline.upscalingFilter = UpscalingFilterSelection.Auto; }
                    yield return GameSeconds(1f);
                    var gpu = new[] { new List<float>(), new List<float>(), new List<float>() }; var render = new[] { new List<float>(), new List<float>(), new List<float>() };
                    var tris = new long[3];
                    for (int round = 0; round < 2; round++)
                        foreach (int state in new[] { 0, 1, 2, 2, 1, 0 })   // balanced, so drift cancels
                        {
                            Apply(state);
                            yield return null; yield return null;
                            sampler.Begin();
                            int until = Time.frameCount + 60; float limit = Time.realtimeSinceStartup + 120f;
                            while (Time.frameCount < until && Time.realtimeSinceStartup < limit) yield return null;
                            sampler.Stop();
                            gpu[state].AddRange(sampler.gpu.Where(v => v > 0f)); render[state].AddRange(sampler.render.Where(v => v > 0f));
                            if (round == 0) tris[state] = Stat("triangles");
                        }
                    if (System.Environment.GetEnvironmentVariable("EF_PASSES") == "1" && views.IndexOf((name, eye, at)) < 3)
                    {
                        foreach (int state in new[] { 1, 2 })
                        {
                            Apply(state); yield return GameSeconds(.5f);
                            sb.AppendLine($"  {name}, {(state == 1 ? "refined mesh with Lit" : "finished")}: {Stat("drawCalls")} draws, {Stat("triangles") / 1000}k tris");
                            yield return GpuPasses(sb);
                        }
                    }
                    Apply(2);
                    float off = Percentile(gpu[0], .5f), mesh = Percentile(gpu[1], .5f), on = Percentile(gpu[2], .5f);
                    if (off > 0f && on > 0f) { gpuOffAll += off; gpuOnAll += on; gpuMeshAll += mesh; counted++; }
                    sb.AppendLine($"  {name,-36} {off,6:F2} | {mesh,6:F2} ({mesh - off:+0.00;-0.00}) | {on,6:F2} ({on - off:+0.00;-0.00})        {Percentile(render[0], .5f),5:F2} -> {Percentile(render[2], .5f),5:F2}            {tris[0] / 1000,5}k | {tris[1] / 1000,5}k | {tris[2] / 1000,5}k");
                }
                if (counted > 0) sb.AppendLine($"mean over {counted} views: gpu {gpuOffAll / counted:F2} -> refined mesh {gpuMeshAll / counted:F2} -> finished {gpuOnAll / counted:F2} ms (geometry {(gpuMeshAll - gpuOffAll) / counted:+0.00;-0.00}, shading {(gpuOnAll - gpuMeshAll) / counted:+0.00;-0.00}, total {(gpuOnAll / gpuOffAll - 1f) * 100f:+0.0;-0.0}%)");
            }
            finally
            {
                Apply(2);
                if (night) night.viewOverride = null;
                if (main) main.enabled = mainWas;
                cam.targetTexture = null; Object.Destroy(go); Object.Destroy(sampler.gameObject); rt.Release(); Object.Destroy(rt);
                JsonUtility.FromJsonOverwrite(settingsWere, RuntimePlayerSettings.Data);
                RuntimePlayerSettings.Apply();
                SceneManager.sceneLoaded -= PrepareSceneIdsForEditor;
                SoloMatch.End();
            }
            var file = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ExteriorFinishSurvey.Output, $"cost_{map}.txt"));
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllText(file, sb.ToString());
            Debug.Log("[ExteriorFinishCost]\n" + sb);
        }
    }
}
#endif
