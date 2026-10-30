#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using L = ProjectHollywood.Gameplay.WhitePartyLayout;

namespace ProjectHollywood.Editor.WhiteParty
{
    public static partial class WhitePartyVisualPolish
    {
        [MenuItem("ProjectHollywood/White Party/Capture improved prop views")]
        public static void CaptureSaved()
        {
            EditorSceneManager.OpenScene(WhitePartyBuilder.ScenePath, OpenSceneMode.Single);
            Capture("after");
        }

        static void Capture(string label)
        {
            string dir = Output + "/" + label; Directory.CreateDirectory(dir);
            var go = new GameObject("Temporary prop review camera"); var cam = go.AddComponent<Camera>();
            cam.fieldOfView = 58; cam.nearClipPlane = .07f; cam.farClipPlane = 220;
            cam.clearFlags = CameraClearFlags.Skybox; cam.allowHDR = true;
            // Screenshots use identical exposure and ambience on both sides of the comparison.
            cam.useOcclusionCulling = false;
            var data = go.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            data.renderPostProcessing = true; data.antialiasing = UnityEngine.Rendering.Universal.AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            float ambient = RenderSettings.ambientIntensity; RenderSettings.ambientIntensity = ambient * 2.5f;
            float g = L.TownhouseGround;
            var shots = new (string file, Vector3 position, Vector3 look)[]
            {
                ("01_christmas_tree", V(31, 2.8f, -18.5f), V(41, 4.6f, -25.5f)),
                ("02_street_signals", V(2.5f, 1.7f, -.5f), V(7.5f, 3, 5.5f)),
                ("03_laundromat", V(-27, 1.65f, -10.9f), V(-35.2f, 1.05f, -15.3f)),
                ("04_washer_details", V(-26.5f, 1.35f, -15), V(-23.7f, .65f, -15)),
                ("05_dj_and_speakers", V(28.6f, g + 1.8f, 23.3f), V(26.8f, g + 1.5f, 28.8f)),
                ("06_ice_swan", V(32.7f, g + 1.65f, 26.6f), V(34.6f, g + 1.4f, 28.4f)),
                ("07_snowman", V(21.8f, 1.65f, -30.2f), V(24, 1.18f, -27)),
                ("08_park_lantern", V(24.8f, 2.1f, -16.5f), V(22, 2.7f, -21)),
                ("09_rooftop_water_tower", V(-61, 25, 8), V(-74, 22.5f, 18.75f)),
                ("10_winter_trees", V(13, 2, -24), V(20, 5, -36)),
                ("11_pizza_kitchen", V(-14.9f, 1.7f, -15.1f), V(-19.8f, 1.05f, -20.6f)),
                ("12_bodega_cat", V(-13.8f, 1.56f, 12), V(-14.7f, 1.2f, 11.85f)),
                ("13_subway_turnstiles", V(-26.2f, L.PlatformY + 1.65f, 5.8f), V(-29, L.PlatformY + .7f, 6)),
                ("14_subway_bench", V(-44.7f, L.PlatformY + 1.55f, 5.55f), V(-44.7f, L.PlatformY + .65f, 8.05f)),
                ("15_bodega_grocery_shelves", V(-15.75f, 1.62f, 14.25f), V(-17.2f, 1.13f, 15.2f)),
                ("16_rooftop_spa", V(30.3f, L.TownhouseRoof + 1.7f, 22.8f), V(25.5f, L.TownhouseRoof + .45f, 27.4f)),
                ("17_loungers_and_heaters", V(36.9f, L.TownhouseRoof + 1.6f, 24.9f), V(32.8f, L.TownhouseRoof + .55f, 28.3f)),
                ("18_garden_fire_bowl", V(43.9f, 1.6f, 36.2f), V(46.5f, .65f, 38.5f)),
                ("19_garden_marquee", V(24.5f, 1.7f, 35), V(27.5f, 3.1f, 38)),
                ("20_park_pavilion", V(49.5f, 2.2f, -49.8f), V(58, 3, -60)),
                ("21_basketball_hoop", V(-44, 1.7f, 55.5f), V(-49, 3, 57.5f)),
                ("22_court_bleachers", V(-30.5f, 2.2f, 60.5f), V(-22.4f, 1.1f, 65.3f)),
                ("23_container_details", V(-33, 2.3f, -63.4f), V(-22.5f, 2.8f, -66.5f)),
                ("24_portable_toilets", V(-20, 1.6f, -47.2f), V(-17.6f, 1.2f, -50)),
                ("25_masonry_pallet", V(-28, 1.4f, -48.9f), V(-25.4f, .6f, -50.5f)),
                ("26_spa_basin_details", V(30.4f, L.TownhouseRoof + 2.1f, 25.2f), V(25.5f, L.TownhouseRoof + .42f, 27.4f)),
                ("27_marquee_table_covers", V(28.6f, 1.5f, 38), V(26.2f, .6f, 34.7f)),
                ("28_container_locking_doors", V(-14.5f, 1.8f, -64.3f), V(-17.9f, 1.4f, -66.5f)),
                ("29_newsstand_service_window", V(4.9f, 1.65f, 13.4f), V(8.6f, 1.5f, 16)),
                ("30_collection_mailbox", V(-8.5f, 1.35f, 22.7f), V(-10.6f, 1.02f, 24.25f)),
                ("31_steam_pipe_and_beacon", V(-43, 1.6f, .85f), V(-40, 1.2f, -1.4f)),
                ("32_mews_shutters", V(17.9f, 1.7f, 55.4f), V(21, 1.7f, 59.9f)),
                ("33_mews_carriage_lantern", V(27.5f, 2.1f, 57), V(30, 2.7f, 59.6f)),
                ("34_garage_workshop", V(43.3f, 1.65f, 60.8f), V(40.7f, 1.3f, 62.7f)),
                ("35_sidewalk_scaffold", V(53.8f, 1.7f, 6.4f), V(62, 2.25f, 7.35f)),
                ("36_street_festoon_cables", V(37, 2.4f, -3.8f), V(30, 5.4f, 2)),
                ("37_open_steam_pipe_details", V(-37.5f, 3.1f, .2f), V(-40, 1.5f, -1.4f)),
            };
            try
            {
                foreach (var shot in shots)
                {
                    cam.transform.position = shot.position; cam.transform.LookAt(shot.look);
                    var hdr = new RenderTexture(1600, 900, 24, RenderTextureFormat.DefaultHDR);
                    var ldr = RenderTexture.GetTemporary(1600, 900, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                    var old = RenderTexture.active; cam.targetTexture = hdr;
                    var image = new Texture2D(1600, 900, TextureFormat.RGB24, false);
                    try
                    {
                        for (int i = 0; i < 3; i++) RenderPipeline.SubmitRenderRequest(cam, new RenderPipeline.StandardRequest { destination = hdr });
                        Graphics.Blit(hdr, ldr); RenderTexture.active = ldr;
                        image.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0); image.Apply();
                        File.WriteAllBytes(dir + "/" + shot.file + ".png", image.EncodeToPNG());
                    }
                    finally
                    {
                        RenderTexture.active = old; cam.targetTexture = null;
                        RenderTexture.ReleaseTemporary(ldr); hdr.Release();
                        UnityEngine.Object.DestroyImmediate(hdr); UnityEngine.Object.DestroyImmediate(image);
                    }
                }
            }
            finally { RenderSettings.ambientIntensity = ambient; UnityEngine.Object.DestroyImmediate(go); }
            Debug.Log("[WhitePartyPolish] Captured " + dir);
        }
    }
}
#endif
