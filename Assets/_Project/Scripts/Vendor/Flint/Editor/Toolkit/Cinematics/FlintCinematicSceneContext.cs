using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Flint.WorldBuilder.Editor
{
    internal sealed class FlintCinematicSceneContext : IDisposable
    {
        internal Scene Scene { get; private set; }
        private readonly bool temporary;
        private readonly Scene originalActive;
        private readonly Dictionary<string, Transform> actors = new Dictionary<string, Transform>(StringComparer.OrdinalIgnoreCase);

        internal FlintCinematicSceneContext(FlintCinematicSequence sequence)
        {
            originalActive = SceneManager.GetActiveScene();
            Scene = FindScene(sequence.scenePath);
            if (!string.IsNullOrWhiteSpace(sequence.scenePath) && (!Scene.IsValid() || !Scene.isLoaded))
            {
                if (EditorApplication.isPlaying) throw new InvalidOperationException("Cannot open a cinematic scene during Play mode.");
                if (AssetDatabase.LoadAssetAtPath<SceneAsset>(sequence.scenePath) == null)
                    throw new FileNotFoundException("Cinematic scene was not found.", sequence.scenePath);
                Scene = EditorSceneManager.OpenScene(sequence.scenePath, OpenSceneMode.Additive);
                temporary = true;
                if (originalActive.IsValid() && originalActive.isLoaded) SceneManager.SetActiveScene(originalActive);
            }
            if (sequence.actors != null)
                foreach (FlintCinematicActor actor in sequence.actors)
                    if (actor != null && !string.IsNullOrEmpty(actor.id)) actors[actor.id] = FindTransform(actor.sceneObjectPath);
        }

        internal Transform ResolveActor(string id) => !string.IsNullOrEmpty(id) && actors.TryGetValue(id, out Transform actor) ? actor : null;

        private Transform FindTransform(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !Scene.IsValid() || !Scene.isLoaded) return null;
            string[] parts = path.Trim('/').Split('/');
            foreach (GameObject root in Scene.GetRootGameObjects())
                if (root.name == parts[0]) return parts.Length == 1 ? root.transform : root.transform.Find(string.Join("/", parts, 1, parts.Length - 1));
            return null;
        }

        public void Dispose()
        {
            if (temporary && Scene.IsValid() && Scene.isLoaded)
            {
                // CloseScene never prompts. Keep a scene edited during preview (e.g. restaged actors) open so it can be saved.
                if (Scene.isDirty) Debug.LogWarning("Flint cinematic: kept '" + Scene.path + "' open because it has unsaved changes.");
                else EditorSceneManager.CloseScene(Scene, true);
            }
            if (originalActive.IsValid() && originalActive.isLoaded) SceneManager.SetActiveScene(originalActive);
        }

        private static Scene FindScene(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return SceneManager.GetActiveScene();
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene scene = SceneManager.GetSceneAt(i);
                if (string.Equals(scene.path, path, StringComparison.OrdinalIgnoreCase)) return scene;
            }
            return default;
        }
    }

    internal static class FlintCinematicRendering
    {
        internal static Vector2Int FrameSize(float aspectRatio)
        {
            int width = 960;
            int requestedHeight = Mathf.RoundToInt(width / aspectRatio);
            int height = Mathf.Clamp(requestedHeight, 120, 2160);
            if (height != requestedHeight) width = Mathf.Max(1, Mathf.RoundToInt(height * aspectRatio));
            return new Vector2Int(width, height);
        }

        internal static void Render(Camera camera, RenderTexture target)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                throw new InvalidOperationException("Cinematic frame capture requires a graphics device; restart Unity without -nographics.");
            camera.targetTexture = target;
            if (GraphicsSettings.currentRenderPipeline == null) camera.Render();
            else
            {
                var request = new RenderPipeline.StandardRequest { destination = target };
                if (!RenderPipeline.SupportsRenderRequest(camera, request))
                    throw new NotSupportedException("The active render pipeline does not support cinematic StandardRequest frame capture.");
                RenderPipeline.SubmitRenderRequest(camera, request);
            }
        }

        internal static void ReadPixels(RenderTexture target, Texture2D texture, float fadeOpacity)
        {
            RenderTexture previous = RenderTexture.active;
            try
            {
                RenderTexture.active = target;
                texture.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                if (fadeOpacity > 0f)
                {
                    Color32[] pixels = texture.GetPixels32();
                    float value = 1f - Mathf.Clamp01(fadeOpacity);
                    for (int i = 0; i < pixels.Length; i++)
                    {
                        Color32 p = pixels[i];
                        pixels[i] = new Color32((byte)(p.r * value), (byte)(p.g * value), (byte)(p.b * value), 255);
                    }
                    texture.SetPixels32(pixels);
                }
                texture.Apply();
            }
            finally { RenderTexture.active = previous; }
        }
    }
}
