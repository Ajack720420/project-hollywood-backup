#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectHollywood.Editor.WhiteParty
{
    public static partial class WhitePartyBuildingPolish
    {
        [MenuItem("ProjectHollywood/White Party/Capture building views")]
        public static void CaptureSaved()
        {
            EditorSceneManager.OpenScene(WhitePartyBuilder.ScenePath, OpenSceneMode.Single);
            Capture("after");
        }

        static void Capture(string label)
        {
            string dir = Output + "/" + label; Directory.CreateDirectory(dir);
            var go = new GameObject("Temporary architecture review camera"); var cam = go.AddComponent<Camera>();
            cam.fieldOfView = 58; cam.nearClipPlane = .07f; cam.farClipPlane = 300;
            cam.clearFlags = CameraClearFlags.Skybox; cam.allowHDR = true; cam.useOcclusionCulling = false;
            var data = go.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            data.renderPostProcessing = true; data.antialiasing = UnityEngine.Rendering.Universal.AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            float ambient = RenderSettings.ambientIntensity; RenderSettings.ambientIntensity = ambient * 2.5f;
            var shots = new (string name, Vector3 position, Vector3 look)[]
            {
                ("01_brownstone_row", V(-30, 2, 5.5f), V(-43, 6, 13)),
                ("02_brownstone_entrance", V(-39.5f, 2.25f, 7.6f), V(-40.65f, 3.4f, 13)),
                ("03_upper_apartments", V(-34, 5.9f, 6.3f), V(-40.2f, 8.2f, 13)),
                ("04_south_row", V(-35, 2, -4.4f), V(-46, 6.3f, -13)),
                ("05_townhouse", V(35, 2.3f, -.7f), V(35, 6.5f, 13)),
                ("06_townhouse_stonework", V(41, 4, 5.5f), V(38, 7.6f, 13)),
                ("07_bodega_corner", V(-4, 2, 3.8f), V(-17, 8, 14)),
                ("08_pizza_and_laundry", V(-15, 2.3f, 1.1f), V(-28, 7.1f, -13)),
                ("09_roof_silhouettes", V(-56, 20, 1), V(-71, 24, 32)),
                ("10_street", V(-58, 1.8f, -2.5f), V(-10, 5.4f, 3)),
                ("11_townhouse_crest", V(33, 7, 7.5f), V(35, 9.05f, 13)),
                ("12_rooftop_craft", V(-42, 14.7f, 16), V(-46, 12, 20)),
            };
            try
            {
                foreach (var shot in shots)
                {
                    cam.transform.position = shot.position; cam.transform.LookAt(shot.look);
                    var hdr = new RenderTexture(1600, 900, 24, RenderTextureFormat.DefaultHDR);
                    var ldr = RenderTexture.GetTemporary(1600, 900, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                    var previous = RenderTexture.active; cam.targetTexture = hdr;
                    var image = new Texture2D(1600, 900, TextureFormat.RGB24, false);
                    try
                    {
                        for (int i = 0; i < 3; i++) RenderPipeline.SubmitRenderRequest(cam, new RenderPipeline.StandardRequest { destination = hdr });
                        Graphics.Blit(hdr, ldr); RenderTexture.active = ldr;
                        image.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0); image.Apply();
                        File.WriteAllBytes(dir + "/" + shot.name + ".png", image.EncodeToPNG());
                    }
                    finally
                    {
                        RenderTexture.active = previous; cam.targetTexture = null;
                        RenderTexture.ReleaseTemporary(ldr); hdr.Release();
                        UnityEngine.Object.DestroyImmediate(hdr); UnityEngine.Object.DestroyImmediate(image);
                    }
                }
            }
            finally { RenderSettings.ambientIntensity = ambient; UnityEngine.Object.DestroyImmediate(go); }
            Debug.Log("[WhitePartyBuildings] Captured " + label);
        }
    }
}
#endif
