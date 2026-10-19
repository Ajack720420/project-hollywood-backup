#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectHollywood.UI
{
    // Passive render-only evidence from the actual delivered executable. Never sends game actions.
    [DefaultExecutionOrder(300)]
    public sealed class GameplayFrameCapture : MonoBehaviour
    {
        [Serializable] private sealed class Record
        {
            public string assemblySha256, winReason, controls, audio = "silent";
            public int frames, duplicateFrames, fps = 24;
            public float realtimeSeconds;
            public bool naturalResult;
        }
        [Serializable] private sealed class ActorFrame
        {
            public float seconds;
            public ulong id;
            public Vector3 position;
            public string role, action, brain;
            public int health;
            public bool stunned, hidden;
        }
        private string _folder, _ffmpeg;
        private Process _encoder;
        private RenderTexture _target;
        private Texture2D _pixels;
        private readonly Record _record = new Record();
        private float _started, _previewAt, _actorsAt, _resultAt = -1;
        private bool _finished;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            var args = Environment.GetCommandLineArgs(); int index = Array.IndexOf(args, "-gameplayRecord");
            if (index < 0 || index + 2 >= args.Length) return;
            var go = new GameObject("Passive gameplay frame recorder"); DontDestroyOnLoad(go);
            var recorder = go.AddComponent<GameplayFrameCapture>();
            recorder._folder = Path.GetFullPath(args[index + 1]); recorder._ffmpeg = args[index + 2];
            Directory.CreateDirectory(recorder._folder);
        }
        private void Begin()
        {
            var info = new ProcessStartInfo(_ffmpeg,
                "-hide_banner -loglevel warning -y -f rawvideo -pixel_format rgb24 -video_size 1280x720 -framerate 24 -i pipe:0 -vf vflip -an -c:v libx264 -preset ultrafast -crf 24 -pix_fmt yuv420p \"" + Path.Combine(_folder,"match.mp4") + "\"")
                { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardError = true };
            _encoder = Process.Start(info);
            _encoder.ErrorDataReceived += (_, e) => { if (e.Data != null) File.AppendAllText(Path.Combine(_folder,"encoder.log"), e.Data + "\n"); };
            _encoder.BeginErrorReadLine();
            _target = new RenderTexture(1280,720,24); _target.Create();
            _pixels = new Texture2D(1280,720,TextureFormat.RGB24,false);
            string assembly = Path.Combine(Application.dataPath,"Managed","Assembly-CSharp.dll");
            if (File.Exists(assembly)) using (var hash = SHA256.Create()) using (var file = File.OpenRead(assembly))
                _record.assemblySha256 = BitConverter.ToString(hash.ComputeHash(file)).Replace("-","").ToLowerInvariant();
            _record.controls = HunterBotController.BotMatchRequested ? "Production bot brains; recorder sends no actions" : "Ordinary human input; recorder sends no actions";
            _started = Time.realtimeSinceStartup;
        }
        private void LateUpdate()
        {
            if (_finished || string.IsNullOrEmpty(_folder)) return;
            var match = MatchStateNetwork.Instance; var camera = Camera.main;
            if (!match || !match.IsSpawned || !NetworkPlayerCharacter.LocalPlayer || !camera) return;
            try
            {
                if (_encoder == null) Begin();
                if (_encoder.HasExited) { Finish(); return; }
                float elapsed = Time.realtimeSinceStartup - _started;
                if (elapsed >= _actorsAt)
                {
                    _actorsAt = elapsed + .5f;
                    foreach (var actor in FindObjectsByType<NetworkPlayerCharacter>())
                    {
                        if (!actor.IsSpawned) continue;
                        var brain = actor.GetComponent<HunterBotController>();
                        var frame = new ActorFrame { seconds=elapsed,id=actor.NetworkObjectId,position=actor.transform.position,
                            role=actor.Role.Value.ToString(),action=actor.ActionState.Value.kind.ToString(),health=actor.Health.Value,
                            stunned=actor.IsStunned.Value,hidden=actor.IsHidden.Value,brain=brain?brain.State.ToString():"" };
                        File.AppendAllText(Path.Combine(_folder,"actor-states.jsonl"),JsonUtility.ToJson(frame)+"\n");
                    }
                }
                int due = Mathf.FloorToInt(elapsed * 24);
                if (_record.frames <= due) Capture(camera, Mathf.Min(6,due - _record.frames + 1));
                if (match.Phase.Value == MatchPhase.Results)
                {
                    if (_resultAt < 0) _resultAt = Time.realtimeSinceStartup;
                    if (Time.realtimeSinceStartup - _resultAt > 5) Finish();
                }
                if (elapsed > 650) Finish();
            }
            catch (Exception exception)
            { File.AppendAllText(Path.Combine(_folder,"capture-errors.log"), exception + "\n"); Finish(); }
        }
        private void Capture(Camera camera, int copies)
        {
            var canvases = FindObjectsByType<Canvas>();
            var modes = new RenderMode[canvases.Length]; var cameras = new Camera[canvases.Length]; var distances = new float[canvases.Length];
            var oldTarget = camera.targetTexture; var previous = RenderTexture.active;
            try
            {
                for (int i = 0; i < canvases.Length; i++)
                {
                    modes[i] = canvases[i].renderMode; cameras[i] = canvases[i].worldCamera; distances[i] = canvases[i].planeDistance;
                    if (modes[i] != RenderMode.ScreenSpaceOverlay) continue;
                    canvases[i].renderMode = RenderMode.ScreenSpaceCamera; canvases[i].worldCamera = camera;
                    canvases[i].planeDistance = camera.nearClipPlane + .1f;
                }
                camera.targetTexture = _target; Canvas.ForceUpdateCanvases();
                UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(camera,
                    new UnityEngine.Rendering.RenderPipeline.StandardRequest { destination = _target });
                RenderTexture.active = _target; _pixels.ReadPixels(new Rect(0,0,1280,720),0,0,false); _pixels.Apply(false);
                var bytes = _pixels.GetRawTextureData();
                for (int i = 0; i < copies; i++) _encoder.StandardInput.BaseStream.Write(bytes,0,bytes.Length);
                _record.frames += copies; _record.duplicateFrames += copies - 1;
                if (Time.realtimeSinceStartup >= _previewAt)
                { _previewAt = Time.realtimeSinceStartup + 10; File.WriteAllBytes(Path.Combine(_folder,"latest.png"),_pixels.EncodeToPNG()); }
            }
            finally
            {
                camera.targetTexture = oldTarget; RenderTexture.active = previous;
                for (int i = 0; i < canvases.Length; i++) if (canvases[i])
                { canvases[i].renderMode = modes[i]; canvases[i].worldCamera = cameras[i]; canvases[i].planeDistance = distances[i]; }
            }
        }
        private void Finish()
        {
            if (_finished) return; _finished = true;
            var match = MatchStateNetwork.Instance;
            _record.realtimeSeconds = Time.realtimeSinceStartup - _started;
            _record.naturalResult = match && match.IsSpawned && match.Phase.Value == MatchPhase.Results;
            _record.winReason = match ? match.WinReason.Value.ToString() : "None";
            if (_encoder != null && !_encoder.HasExited)
            { _encoder.StandardInput.Close(); _encoder.WaitForExit(10000); }
            if (_target) { _target.Release(); Destroy(_target); }
            if (_pixels) Destroy(_pixels);
            if (!string.IsNullOrEmpty(_folder)) File.WriteAllText(Path.Combine(_folder,"capture.json"),JsonUtility.ToJson(_record,true));
        }
        private void OnApplicationQuit() { Finish(); }
        private void OnDestroy() { Finish(); }
    }
}
#endif
