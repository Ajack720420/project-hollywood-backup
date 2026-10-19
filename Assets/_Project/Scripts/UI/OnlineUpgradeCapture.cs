#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.IO;
using UnityEngine;

namespace ProjectHollywood.UI
{
    // Called only by the explicitly enabled online review probe.
    public sealed class OnlineUpgradeCapture : MonoBehaviour
    {
        public IEnumerator Save(string path)
        {
            yield return new WaitForSecondsRealtime(.15f);
            var camera = Camera.main;
            if (camera == null) yield break;
            var canvases = FindObjectsByType<Canvas>();
            var modes = new RenderMode[canvases.Length];
            var cameras = new Camera[canvases.Length];
            var distances = new float[canvases.Length];
            var target = new RenderTexture(1280, 720, 24);
            var previous = RenderTexture.active;
            var oldTarget = camera.targetTexture;
            Texture2D texture = null;
            try
            {
                for (int i = 0; i < canvases.Length; i++)
                {
                    modes[i] = canvases[i].renderMode;
                    cameras[i] = canvases[i].worldCamera;
                    distances[i] = canvases[i].planeDistance;
                    if (modes[i] != RenderMode.ScreenSpaceOverlay) continue;
                    canvases[i].renderMode = RenderMode.ScreenSpaceCamera;
                    canvases[i].worldCamera = camera;
                    canvases[i].planeDistance = camera.nearClipPlane + .1f;
                }
                camera.targetTexture = target;
                Canvas.ForceUpdateCanvases();
                yield return null;
                UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(camera,
                    new UnityEngine.Rendering.RenderPipeline.StandardRequest { destination = target });
                RenderTexture.active = target;
                texture = new Texture2D(1280, 720, TextureFormat.RGB24, false);
                texture.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
                texture.Apply();
                File.WriteAllBytes(path, texture.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture = oldTarget;
                RenderTexture.active = previous;
                for (int i = 0; i < canvases.Length; i++) if (canvases[i] != null)
                {
                    canvases[i].renderMode = modes[i];
                    canvases[i].worldCamera = cameras[i];
                    canvases[i].planeDistance = distances[i];
                }
                if (texture != null) Destroy(texture);
                target.Release(); Destroy(target);
                Destroy(this);
            }
        }
    }
}
#endif
