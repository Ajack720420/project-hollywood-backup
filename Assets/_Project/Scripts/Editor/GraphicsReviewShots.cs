#if UNITY_EDITOR
using System.IO;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace ProjectHollywood.Editor.Tests
{
    // Opt-in, quick (edit mode, no match): fixed views of the Detroit night for graphics work, lit the way the game lights
    // them (the scene ambient times the default Brightness 2.5, as GameplayBrightness does in play). Sky, wet streets,
    // storefronts and the estate. Output: Recordings/Graphics_2026-10-23/<GFX_SHOT_LABEL>/.
    public sealed class GraphicsReviewShots
    {
        public static string Folder(string label) => Path.GetFullPath(Path.Combine(Application.dataPath, "../Recordings/Graphics_2026-10-23", label));

        public static readonly (string name, Vector3 eye, Vector3 euler)[] Views =
        {
            ("a_sky_moon", new Vector3(0f, 1.7f, -14f), new Vector3(-20f, 142f, 0f)),
            ("b_sky_overhead", new Vector3(0f, 1.7f, -14f), new Vector3(-55f, 200f, 0f)),
            ("c_street_east", new Vector3(-24f, 1.7f, -2.5f), new Vector3(4f, 90f, 0f)),
            ("d_street_west", new Vector3(24f, 1.7f, 2.5f), new Vector3(4f, 270f, 0f)),
            ("e_street_north", new Vector3(0f, 1.7f, -14f), new Vector3(2f, 0f, 0f)),
            ("f_restaurant", new Vector3(50.5f, 2.2f, 5f), new Vector3(3f, 70f, 0f)),
            ("g_store", new Vector3(52.5f, 2f, -5f), new Vector3(3f, 150f, 0f)),
            ("h_estate_drive", new Vector3(14f, 1.8f, 55f), new Vector3(0f, 340f, 0f)),
            ("i_pool", new Vector3(57.6f, 1.7f, 101f), new Vector3(4f, 180f, 0f)),
            ("j_alley", new Vector3(-30f, 1.7f, -41.5f), new Vector3(3f, 90f, 0f)),
        };

        [Test, Explicit]
        public void GraphicsShots()
        {
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/DetroitNeighborhood.unity", OpenSceneMode.Single);
            string label = System.Environment.GetEnvironmentVariable("GFX_SHOT_LABEL") is { Length: > 0 } l ? l : "shots";
            Directory.CreateDirectory(Folder(label));
            // Play-mode Brightness: the ambient colours times 2.5 (Config/GameplayBrightness).
            const float gain = 2.5f;
            RenderSettings.ambientLight *= gain;
            RenderSettings.ambientSkyColor *= gain; RenderSettings.ambientEquatorColor *= gain; RenderSettings.ambientGroundColor *= gain;
            DynamicGI.UpdateEnvironment();
            var go = new GameObject("Graphics camera");
            var cam = go.AddComponent<Camera>(); cam.enabled = false; cam.allowHDR = true; cam.fieldOfView = 66f; cam.nearClipPlane = .05f; cam.farClipPlane = 600f;
            var data = go.AddComponent<UniversalAdditionalCameraData>(); data.renderPostProcessing = true;
            var rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            try
            {
                foreach (var (name, eye, euler) in Views)
                {
                    go.transform.SetPositionAndRotation(eye, Quaternion.Euler(euler));
                    cam.targetTexture = rt; cam.Render(); cam.Render();
                    var prev = RenderTexture.active; RenderTexture.active = rt; tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex.Apply(); RenderTexture.active = prev;
                    File.WriteAllBytes(Path.Combine(Folder(label), name + ".png"), tex.EncodeToPNG());
                }
            }
            finally { cam.targetTexture = null; Object.DestroyImmediate(go); rt.Release(); Object.DestroyImmediate(rt); Object.DestroyImmediate(tex); }
        }
    }
}
#endif
