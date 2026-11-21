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
using L = ProjectHollywood.Gameplay.FreakwoodHillsLayout;

namespace ProjectHollywood.Editor.FreakwoodHills
{
    /// <summary>
    /// Visual polish and before/after review capture for existing primitive objects in Freakwood Hills (Los Angeles map):
    /// 1. Pool Garden Sun Loungers & Cantilever Umbrellas (slatted teak, reclining ratchets, piped bolsters, weighted bases, winch cranks, spreader ribs)
    /// 2. Tennis Court Net, Center Strap & Referee Umpire Chair (catenary sag, vinyl headband, center tie-down strap & anchor, post winch crank, elevated umpire stand)
    /// 3. Walk of Fame Benches, Double Lamps & Trash Bins (Beaux-Arts scrolled ironwork, ergonomic contoured teak slats, brass donor plaques, fluted columns, acorn finials, slatted receptacles)
    /// 4. Chateau Terrace Medici Urns & Balustrade Pedestals (fluted limestone Medici urns with scrolled handles and trailing ivy foliage)
    /// 5. Motor Court Grand Tiered Fountain (scalloped weirs and cascading water weir sheets)
    /// </summary>
    public static partial class FreakwoodHillsVisualPolish
    {
        public const string RecordingsDir = "Recordings/FreakwoodHills_Polish_2026-11-11";

        public struct PolishShot
        {
            public string name;
            public Vector3 pos;
            public Vector3 look;
            public bool indoor;

            public PolishShot(string name, Vector3 pos, Vector3 look, bool indoor = false)
            {
                this.name = name;
                this.pos = pos;
                this.look = look;
                this.indoor = indoor;
            }
        }

        public static readonly PolishShot[] ReviewShots = new[]
        {
            // 1. Pool garden loungers & umbrellas (close up & deck view)
            new PolishShot("01_pool_loungers_and_umbrellas", new Vector3(-23.2f, 1.35f, 4.8f), new Vector3(-26.2f, 0.7f, 7.6f)),
            new PolishShot("02_pool_deck_overview", new Vector3(2f, 1.6f, -9f), new Vector3(-18f, 6f, 34f)),

            // 2. Tennis court net, posts, center strap & umpire chair
            new PolishShot("03_tennis_net_and_umpire_chair", new Vector3(-58.5f, 1.5f, 53.2f), new Vector3(-62.5f, 0.95f, 56.5f)),
            new PolishShot("04_tennis_court_overview", new Vector3(-50f, 3f, 43f), new Vector3(-65f, 1f, 60f)),

            // 3. Walk of Fame promenade benches, double lamps & receptacles
            new PolishShot("05_walk_of_fame_bench_and_lamp", new Vector3(26.2f, 1.4f, 16.8f), new Vector3(29.6f, 1.15f, 19.8f)),
            new PolishShot("06_walk_of_fame_promenade", new Vector3(26f, 1.8f, -22f), new Vector3(30f, 6f, 40f)),

            // 4. Chateau terrace Medici urns & balustrades
            new PolishShot("07_terrace_medici_urns", L.Chateau(-6.0f, 2.3f, -7.0f), L.Chateau(-7.2f, 1.8f, -11.8f)),
            new PolishShot("08_terrace_balustrade_overview", L.Chateau(-26f, 2.9f, -8f), L.Chateau(10f, 6f, -3f)),

            // 5. Motor court grand tiered fountain
            new PolishShot("09_motor_court_fountain", new Vector3(-8.2f, 1.65f, 63.8f), new Vector3(L.ChateauX, 1.75f, 69f))
        };

        [MenuItem("ProjectHollywood/Freakwood Hills/Apply Polish and Verify")]
        public static void ApplyAndVerify()
        {
            Debug.Log("[FreakwoodPolish] Starting BuildAndVerify with refined luxury procedural shapes...");
            FreakwoodHillsBuilder.BuildAndVerify();

            Debug.Log("[FreakwoodPolish] Capturing matched AFTER review shots...");
            CaptureShots("after");

            int failures = FreakwoodHillsValidation.Run();
            if (failures > 0)
                throw new InvalidOperationException($"Freakwood Hills validation failed with {failures} failures!");

            Debug.Log("[FreakwoodPolish] Completed successfully! 0 validation failures. All before/after shots captured.");
        }

        [MenuItem("ProjectHollywood/Freakwood Hills/Capture Before Shots")]
        public static void CaptureBeforeShots()
        {
            CaptureShots("before");
        }

        [MenuItem("ProjectHollywood/Freakwood Hills/Capture After Shots")]
        public static void CaptureAfterShots()
        {
            CaptureShots("after");
        }

        public static void CaptureShots(string subfolder)
        {
            EditorSceneManager.OpenScene(FreakwoodHillsBuilder.ScenePath, OpenSceneMode.Single);

            bool asyncShaders = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = false;

            Shader.SetGlobalFloat(SunShowerRules.RainGlobal, 0.8f);
            Shader.SetGlobalFloat(SunShowerRules.BowGlobal, 0.9f);
            Shader.SetGlobalFloat(SunShowerRules.FlashGlobal, 0f);

            string dir = Path.Combine(RecordingsDir, subfolder);
            Directory.CreateDirectory(dir);

            var go = new GameObject("Polish Review Camera");
            var cam = go.AddComponent<Camera>();
            cam.fieldOfView = 62;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 900;
            cam.clearFlags = CameraClearFlags.Skybox;
            cam.allowHDR = true;

            var data = go.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            data.renderPostProcessing = true;
            data.requiresDepthTexture = true;

            Color sky = RenderSettings.ambientSkyColor;
            Color eq = RenderSettings.ambientEquatorColor;
            Color ground = RenderSettings.ambientGroundColor;
            float reflection = RenderSettings.reflectionIntensity;
            const float gain = 2.5f;

            void Ambient(bool indoor)
            {
                var i = NightLightingRules.DayIndoor;
                RenderSettings.ambientSkyColor = (indoor ? i.sky : sky) * gain;
                RenderSettings.ambientEquatorColor = (indoor ? i.equator : eq) * gain;
                RenderSettings.ambientGroundColor = (indoor ? i.ground : ground) * gain;
                RenderSettings.reflectionIntensity = Mathf.Clamp01(reflection * gain);
                DynamicGI.UpdateEnvironment();
            }

            try
            {
                foreach (var shot in ReviewShots)
                {
                    Ambient(shot.indoor);
                    string filePath = Path.Combine(dir, shot.name + ".png");
                    RenderShot(cam, filePath, shot.pos, shot.look);
                    Debug.Log($"[FreakwoodPolish] Captured {subfolder}/{shot.name}.png");
                }
            }
            finally
            {
                RenderSettings.ambientSkyColor = sky;
                RenderSettings.ambientEquatorColor = eq;
                RenderSettings.ambientGroundColor = ground;
                RenderSettings.reflectionIntensity = reflection;
                UnityEngine.Object.DestroyImmediate(go);
                ShaderUtil.allowAsyncCompilation = asyncShaders;
            }

            Debug.Log($"[FreakwoodPolish] Finished capturing {ReviewShots.Length} shots in {dir}");
        }

        static void RenderShot(Camera cam, string file, Vector3 pos, Vector3 look)
        {
            cam.transform.position = pos;
            cam.transform.LookAt(look);

            var rt = new RenderTexture(1600, 900, 24, RenderTextureFormat.DefaultHDR);
            cam.targetTexture = rt;

            for (int i = 0; i < 3; i++)
                RenderPipeline.SubmitRenderRequest(cam, new RenderPipeline.StandardRequest { destination = rt });

            var ldr = RenderTexture.GetTemporary(1600, 900, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Graphics.Blit(rt, ldr);

            var old = RenderTexture.active;
            RenderTexture.active = ldr;

            var img = new Texture2D(1600, 900, TextureFormat.RGB24, false);
            img.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0);
            img.Apply();

            File.WriteAllBytes(file, img.EncodeToPNG());

            RenderTexture.active = old;
            cam.targetTexture = null;
            RenderTexture.ReleaseTemporary(ldr);
            rt.Release();

            UnityEngine.Object.DestroyImmediate(rt);
            UnityEngine.Object.DestroyImmediate(img);
        }
    }
}
#endif
