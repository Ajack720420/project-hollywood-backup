#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ProjectHollywood.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using W = ProjectHollywood.Gameplay.HangoutWorldLayout;

namespace ProjectHollywood.Editor.HangoutWorld
{
    /// <summary>
    /// Checks the built open world (plan 12.2) and takes its review shots (plan 12.4). Run: a car-sized box swept along every
    /// road and the Loop hits nothing; paving under every road sample, spawn, bay and lot; each gate's trigger spans its road;
    /// counts by root. Capture: the square, the avenues, each land from the driver's seat, each bridge and gate, the Loop, in a
    /// fresh process after a build (HW_SHOT_LABEL, HW_SHOT_JPG, HW_SHOT_ONLY). Edit-mode shots apply the night director's moon
    /// gain, outdoor ambient and the 2.5 brightness gain themselves, draw the instanced trees for the review camera, and set
    /// each land's fog as WorldRegionAtmosphere would.
    /// </summary>
    public static class HangoutWorldValidation
    {
        const string Out = HangoutWorldBuilder.Output;

        [MenuItem("ProjectHollywood/Open World/Validate")]
        public static void Run()
        {
            EditorSceneManager.OpenScene(HangoutWorldBuilder.ScenePath, OpenSceneMode.Single);
            Physics.SyncTransforms();
            var report = new List<string>();
            int failures = 0;
            void Check(bool ok, string what) { report.Add((ok ? "PASS " : "FAIL ") + what); if (!ok) failures++; }

            // Paving under the roads, every 10 m, within a few centimetres of the road's height.
            int samples = 0, missing = 0; var missed = new List<string>();
            foreach (var road in W.Roads)
                for (float s = 12f; s < road.length; s += 10f)
                {
                    samples++;
                    var p = road.PointAt(s);
                    foreach (float x in new[] { -road.WidthAt(s) * .4f, 0f, road.WidthAt(s) * .4f })
                    {
                        var q = p + road.Right(s) * x;
                        if (!Physics.Raycast(q + Vector3.up * 3f, Vector3.down, out var hit, 6f, ~0, QueryTriggerInteraction.Ignore) || Mathf.Abs(hit.point.y - p.y) > .12f)
                        { missing++; if (missed.Count < 12) missed.Add($"{road.name} {s:0} m x {x:0.0}: {(hit.collider ? hit.collider.name + " at " + hit.point.y.ToString("0.00") : "nothing")} (road {p.y:0.00})"); }
                    }
                }
            Check(missing == 0, $"paving under every road sample ({samples * 3} probes, {missing} missing)");
            report.AddRange(missed.Select(m => "    " + m));

            // A car-sized box swept along every road and the Loop: nothing in the way (the gates' last metres excepted).
            int blocked = 0; var blockers = new List<string>();
            var hits = new Collider[8];
            void Sweep(string name, Vector3 at, float yaw)
            {
                int n = Physics.OverlapBoxNonAlloc(at + Vector3.up * 1.25f, new Vector3(1f, .65f, 2.3f), hits, Quaternion.Euler(0f, yaw, 0f), ~0, QueryTriggerInteraction.Ignore);
                if (n == 0) return;
                blocked++;
                if (blockers.Count < 16) blockers.Add($"{name} at {at.x:0},{at.z:0}: {string.Join(", ", hits.Take(n).Select(h => h.name))}");
            }
            foreach (var road in W.Roads)
                for (float s = 12f; s < road.length - 14f; s += 5f) Sweep(road.name, road.PointAt(s), road.HeadingAt(s));
            for (int k = 0; k < 330; k++)
            {
                float t = k / 330f * 4f; var p = WorldMapTexture.LoopPoint(t); var q = WorldMapTexture.LoopPoint(Mathf.Min(3.999f, t + .01f));
                Sweep("THE LOOP", p, Mathf.Atan2(q.x - p.x, q.z - p.z) * Mathf.Rad2Deg);
            }
            Check(blocked == 0, $"nothing on the roads or the Loop ({blocked} blocked samples)");
            report.AddRange(blockers.Select(m => "    " + m));

            // Ground under the spawns, the square's bays and every lot.
            void Floor(string what, Vector3 p)
            {
                bool ok = Physics.Raycast(p + Vector3.up * 3f, Vector3.down, out var hit, 8f, ~0, QueryTriggerInteraction.Ignore) && Mathf.Abs(hit.point.y - p.y) < 1f;
                Check(ok, $"floor under {what} ({(hit.collider ? hit.collider.name : "nothing")})");
            }
            foreach (var spawn in W.Spawns) Floor("spawn " + spawn, spawn);
            foreach (var bay in W.SquareBays) Floor("bay " + bay.at, bay.at);
            foreach (var road in W.Roads) { var lot = road.LotCentre; lot.y = road.End.y; Floor(road.name + " lot", lot); Floor(road.name + " arrival", road.Arrival); }
            foreach (var road in W.Roads) Check(road.GateHalfSize.x >= road.WidthAt(road.length) * .5f + W.Shoulder, $"{road.name} gate trigger spans the road");

            // A car's spawn test passes at every bay (HangoutVehicles' footprint check: paved, level, open sky).
            int paved = 0;
            foreach (var bay in W.SquareBays)
                if (Physics.Raycast(bay.at + Vector3.up * 4f, Vector3.down, out var hit, 9f, ~0, QueryTriggerInteraction.Ignore) && FootSurfaceProbe.Resolve(hit.collider) == FootSurface.Concrete) paved++;
            Check(paved == W.SquareBays.Length, $"square bays read as paved ({paved}/{W.SquareBays.Length})");
            var match = UnityEngine.Object.FindAnyObjectByType<ProjectHollywood.Networking.MatchStateNetwork>();
            Check(match != null && match.survivorSpawnPoints.Length == W.Spawns.Length, "the match object and its spawns");
            Check(UnityEngine.Object.FindAnyObjectByType<WorldScatter>()?.placements != null, "the trees' placements");
            Check(Resources.Load<Texture2D>(WorldMapTexture.ResourcePath) != null, "the map picture");
            Check(EditorBuildSettings.scenes.Any(s => s.path == HangoutWorldBuilder.ScenePath && s.enabled), "the scene is in the build");

            var filters = UnityEngine.Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None).Where(f => f.sharedMesh).ToList();
            long tris = filters.Sum(f => { long n = 0; for (int i = 0; i < f.sharedMesh.subMeshCount; i++) n += f.sharedMesh.GetIndexCount(i) / 3; return n; });
            int renderers = UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None).Length;
            int lights = UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None).Count(l => l.type != LightType.Directional);
            report.Add($"renderers {renderers}, triangles at LOD0 and LOD1 together {tris:N0}, real lights {lights}");
            Check(lights <= 130, $"real lights within the budget ({lights})");

            report.Insert(0, failures == 0 ? "OPEN WORLD VALIDATION PASSED" : $"OPEN WORLD VALIDATION: {failures} FAILED");
            Directory.CreateDirectory(Out);
            File.WriteAllLines(Out + "/validate.txt", report);
            Debug.Log("[OpenWorld] " + string.Join("\n", report));
        }

        [MenuItem("ProjectHollywood/Open World/Capture review shots")]
        public static void Capture()
        {
            EditorSceneManager.OpenScene(HangoutWorldBuilder.ScenePath, OpenSceneMode.Single);
            bool asyncShaders = ShaderUtil.allowAsyncCompilation; ShaderUtil.allowAsyncCompilation = false;
            string label = Environment.GetEnvironmentVariable("HW_SHOT_LABEL") ?? "shots";
            string dir = Out + "/" + label; Directory.CreateDirectory(dir);
            var go = new GameObject("Review camera"); var cam = go.AddComponent<Camera>();
            cam.fieldOfView = 62; cam.nearClipPlane = .2f; cam.farClipPlane = 700; cam.clearFlags = CameraClearFlags.Skybox; cam.allowHDR = true;
            var data = go.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>(); data.renderPostProcessing = true; data.requiresDepthTexture = true;
            var moon = RenderSettings.sun;
            if (moon) { moon.intensity *= NightLightingRules.MoonGain; moon.shadowStrength = NightLightingRules.MoonShadowStrength; }
            Color sky = RenderSettings.ambientSkyColor, eq = RenderSettings.ambientEquatorColor, ground = RenderSettings.ambientGroundColor;
            const float gain = 2.5f; var outdoor = NightLightingRules.OutdoorAmbient;
            RenderSettings.ambientSkyColor = sky * outdoor.x * gain; RenderSettings.ambientEquatorColor = eq * outdoor.y * gain; RenderSettings.ambientGroundColor = ground * outdoor.z * gain;
            RenderSettings.reflectionIntensity = Mathf.Clamp01(RenderSettings.reflectionIntensity * gain);
            DynamicGI.UpdateEnvironment();
            var scatter = UnityEngine.Object.FindAnyObjectByType<WorldScatter>();
            scatter?.Prepare();

            var shots = new List<(string name, Vector3 pos, Vector3 look)>
            {
                ("01_overview", new Vector3(-90f, 70f, -170f), new Vector3(0f, 0f, 20f)),
                ("02_square", new Vector3(-28f, 1.7f, -28f), new Vector3(0f, 4f, 0f)),
                ("03_square_signpost", new Vector3(10f, 2f, 14f), new Vector3(6.2f, 3.5f, 6.2f)),
                ("04_north_avenue", new Vector3(3f, 1.7f, 40f), new Vector3(0f, 4f, 120f)),
                ("05_east_avenue", new Vector3(45f, 1.7f, -3f), new Vector3(200f, 4f, 0f)),
                ("06_loop_south", new Vector3(-120f, 1.5f, -157f), new Vector3(60f, 1.5f, -160f)),
                ("07_skid_pad", new Vector3(60f, 6f, -60f), new Vector3(125f, 0f, -95f)),
                ("08_palm_court", new Vector3(-80f, 2f, 80f), new Vector3(-110f, 2f, 95f)),
                ("09_speed_trap", new Vector3(SpeedTrapRules.LineX - 55f, 2.2f, SpeedTrapRules.LineZ - 4f), new Vector3(SpeedTrapRules.LineX, 6.5f, SpeedTrapRules.LineZ)),
            };
            foreach (var road in W.Roads)
            {
                string tag = road.destinationLabel.Replace(" ", "_").ToLowerInvariant();
                for (int i = 0; i < road.lands.Length; i++)
                {
                    float a = road.landStarts[i], b = i + 1 < road.lands.Length ? road.landStarts[i + 1] : road.length - W.ApproachLength;
                    float s = Mathf.Lerp(a, b, .45f);
                    var p = road.PointAt(s) + road.Right(s) * 2.4f + Vector3.up * 1.45f;
                    var look = road.PointAt(s + 70f) + Vector3.up * 1.2f;
                    shots.Add(($"{road.index + 1}{i}_{tag}_{W.Info(road.lands[i]).name.Replace("THE ", "").Replace(" ", "_").ToLowerInvariant()}", p, look));
                }
                var bridge = road.bridge;
                var bc = road.PointAt(bridge.s);
                shots.Add(($"{road.index + 1}7_{tag}_bridge", bc + road.Right(bridge.s) * 70f - road.Forward(bridge.s) * 60f + Vector3.up * (4f - bridge.depth * .5f), bc - Vector3.up * bridge.depth * .4f));
                float g = road.length - 95f;
                shots.Add(($"{road.index + 1}8_{tag}_gate", road.PointAt(g) + road.Right(g) * 2f + Vector3.up * 1.6f, road.End + Vector3.up * 4f));
                shots.Add(($"{road.index + 1}9_{tag}_lot", road.LotCentre + Vector3.up * (road.End.y + 2f) - road.Right(road.length - W.LotBack) * 4f - road.Forward(road.length - W.LotBack) * 30f, road.End + Vector3.up * 3f));
            }
            foreach (string rootName in new[] { "12 Stunt playgrounds", "13 Shooting and zombie arenas" })
            {
                var rootObj = GameObject.Find(rootName);
                if (rootObj != null)
                    foreach (Transform child in rootObj.transform)
                        if (child.name.StartsWith("ShotCam_", StringComparison.Ordinal))
                            shots.Add((child.name.Substring("ShotCam_".Length), child.position, child.position + child.forward * 40f));
            }
            bool jpg = Environment.GetEnvironmentVariable("HW_SHOT_JPG") == "1";
            var only = (Environment.GetEnvironmentVariable("HW_SHOT_ONLY") ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var s in shots)
            {
                if (only.Length > 0 && !Array.Exists(only, p => s.name.StartsWith(p.Trim(), StringComparison.Ordinal))) continue;
                var land = W.Info(W.LandAt(s.pos.x, s.pos.z));
                RenderSettings.fogDensity = land.fog; RenderSettings.fogColor = land.fogColor;
                Shot(cam, scatter, dir + "/" + s.name + (jpg ? ".jpg" : ".png"), s.pos, s.look, jpg);
            }
            ShaderUtil.allowAsyncCompilation = asyncShaders;
            Debug.Log($"[OpenWorld] {shots.Count} review shots in {dir}");
        }

        static void Shot(Camera template, WorldScatter scatter, string file, Vector3 pos, Vector3 look, bool jpg)
        {
            var cam = template;
            cam.transform.position = pos; cam.transform.LookAt(look);
            var rt = new RenderTexture(1600, 900, 24, RenderTextureFormat.DefaultHDR); cam.targetTexture = rt;
            // The trees as plain renderers for this shot only (WorldScatter.BuildPreview).
            var trees = scatter != null ? scatter.BuildPreview(pos, cam) : null;
            for (int i = 0; i < 3; i++) RenderPipeline.SubmitRenderRequest(cam, new RenderPipeline.StandardRequest { destination = rt });
            if (trees) UnityEngine.Object.DestroyImmediate(trees);
            var ldr = RenderTexture.GetTemporary(1600, 900, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Graphics.Blit(rt, ldr);
            var old = RenderTexture.active; RenderTexture.active = ldr;
            var img = new Texture2D(1600, 900, TextureFormat.RGB24, false); img.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0); img.Apply();
            File.WriteAllBytes(file, jpg ? img.EncodeToJPG(88) : img.EncodeToPNG());
            RenderTexture.active = old; cam.targetTexture = null; RenderTexture.ReleaseTemporary(ldr); rt.Release();
            UnityEngine.Object.DestroyImmediate(rt); UnityEngine.Object.DestroyImmediate(img);
        }
    }
}
#endif
