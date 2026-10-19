#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.IO;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Player;
using UnityEngine;

namespace ProjectHollywood.UI
{
    // Opt-in rendered QA for actual owner RPC events. No fixture events are injected.
    public sealed class CombatFeedbackCapture : MonoBehaviour
    {
        private string _directory;
        private NetworkPlayerCharacter _player;
        private int _sequence;
        private bool _capturing;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            var args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, "-feedbackCapture");
            if (index < 0 || index + 1 >= args.Length) return;
            var go = new GameObject("OptInCombatFeedbackCapture");
            DontDestroyOnLoad(go);
            var capture = go.AddComponent<CombatFeedbackCapture>();
            capture._directory = Path.GetFullPath(args[index + 1]);
            Directory.CreateDirectory(capture._directory);
        }

        private void Update()
        {
            var owner = NetworkPlayerCharacter.LocalPlayer;
            if (_player == owner) return;
            if (_player != null) _player.CombatFeedbackReceived -= CaptureEvent;
            _player = owner;
            if (_player != null) _player.CombatFeedbackReceived += CaptureEvent;
        }

        private void CaptureEvent(CombatFeedback feedback)
        {
            if (!_capturing) StartCoroutine(Capture(feedback.Kind));
        }

        private IEnumerator Capture(CombatFeedbackKind kind)
        {
            _capturing = true;
            yield return new WaitForSecondsRealtime(.07f);
            var camera = Camera.main;
            if (camera == null) { _capturing = false; yield break; }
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
                string filename = $"{++_sequence:00}_{kind}_HP{_player.Health.Value}.png";
                File.WriteAllBytes(Path.Combine(_directory, filename), texture.EncodeToPNG());
                Debug.Log("[CombatFeedbackCapture] " + filename);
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
                _capturing = false;
            }
        }

        private void OnDestroy()
        {
            if (_player != null) _player.CombatFeedbackReceived -= CaptureEvent;
        }
    }
}
#endif
