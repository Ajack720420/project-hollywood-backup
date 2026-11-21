#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.TestTools;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor.Tests
{
    // Colour grade footage (18 Nov 2026): one scripted walk through a map, filmed by four cameras on the same frame, one per
    // Color grade look (Original, Tabloid Gloss, Velvet Rope, Evidence Print), so the four clips differ only by the grade: same
    // players, same weather, same lamps, the same instant. The local player walks a route through the map's named places by
    // the game's own input and follow camera, the guests carry on, Diddy is out of the way and party events are held off.
    // Each frame the game's camera pose is copied to the four cameras (each in its own volume layer for its look) and rendered
    // to a render texture; frames are piped to one ffmpeg per look. World only (the HUD is not graded). Env: GRADE_MAP (default
    // DetroitNeighborhood), GRADE_SECONDS (30), GRADE_LABEL (the folder under Recordings/ColorGrades_2026-11-18/footage).
    // Output: <map>_<look>.mp4 at 1280x720, 30 fps, silent. Time stands still between frames (captureFramerate), so the clip is
    // smooth whatever the render speed.
    public sealed partial class ControllerMenuPlayTests
    {
        static readonly string[] GradeLookFiles = { "original", "tabloid_gloss", "velvet_rope", "evidence_print" };

        [UnityTest, Explicit, Timeout(3600000)]
        public IEnumerator ColorGradeFootage()
        {
            string map = Environment.GetEnvironmentVariable("GRADE_MAP") is { Length: > 0 } m ? m : "DetroitNeighborhood";
            string label = Environment.GetEnvironmentVariable("GRADE_LABEL") is { Length: > 0 } l ? l : "walk";
            float seconds = float.TryParse(Environment.GetEnvironmentVariable("GRADE_SECONDS"), out float s) && s > 1f ? s : 30f;
            string folder = Path.GetFullPath(Path.Combine(Application.dataPath, "../Recordings/ColorGrades_2026-11-18/footage", label));
            Directory.CreateDirectory(folder);

            var settings = RuntimePlayerSettings.Data;
            string settingsWere = JsonUtility.ToJson(settings);
            GradeFootageDriver driver = null; AiGuestCamera follow = null; ShowcaseClock clock = null;
            try
            {
                yield return WaitGame(1f);
                settings.SetPreset(PlayerSettingsData.MediumPreset);
                settings.brightness = 2.5f; settings.colorGrade = 0;
                RuntimePlayerSettings.Apply();
                var players = new Players();
                yield return SoloStart(map, SoloRole.Survivor, 18941, players);
                var match = players.Match; var me = players.Me;
                Assert.AreEqual(map, UnityEngine.SceneManagement.SceneManager.GetActiveScene().name, "on " + map);
                var flags = BindingFlags.Instance | BindingFlags.NonPublic;
                typeof(MatchStateNetwork).GetField("_nextEventIn", flags)?.SetValue(match, float.MaxValue);
                typeof(MatchStateNetwork).GetMethod("EndPartyEventServer", flags)?.Invoke(match, null);
                foreach (var hunter in Object.FindObjectsByType<NetworkPlayerCharacter>().Where(c => c.IsSpawned && c.Role.Value == PlayerRole.Hunter))
                {
                    if (hunter.TryGetComponent(out HunterBotController ai)) ai.enabled = false;
                    hunter.TeleportServer(new Vector3(-200f, -50f, -200f), 0f);
                }
                yield return WaitGame(2f);

                if (ShowcaseClock.Available)
                {
                    clock = new ShowcaseClock();
                    Unity.Netcode.NetworkUpdateLoop.RegisterNetworkUpdate(clock, Unity.Netcode.NetworkUpdateStage.Initialization);
                }
                follow = new GameObject("Grade footage camera follow").AddComponent<AiGuestCamera>(); follow.Me = me;
                driver = new GameObject("Grade footage driver").AddComponent<GradeFootageDriver>();
                driver.Me = me; driver.Map = map; driver.Folder = folder; driver.Width = 1280; driver.Height = 720; driver.Frames = Mathf.RoundToInt(seconds * 30f);
                // The walk starts at the map's first named place, not wherever the match put the player (often indoors, in the dark).
                driver.Route = GradeRoute(map, me.transform.position, seconds * GradeFootageDriver.WalkMetresPerSecond, out Vector3 start);
                if (driver.Route.Count > 0)
                {
                    Vector3 first = driver.Route[0] - start; first.y = 0f;
                    me.TeleportServer(start + Vector3.up * .05f, first.sqrMagnitude > .01f ? Quaternion.LookRotation(first).eulerAngles.y : me.transform.eulerAngles.y);
                    yield return WaitGame(1.5f);
                }
                driver.Begin();
                Time.captureFramerate = 30;
                yield return Until(() => driver.Done, "the grade footage never finished", 3300);
                Debug.Log($"[GradeFootage] {map}: {driver.Written} frames per look, walked {driver.Walked:F0} m over {driver.Route.Count} waypoints, {driver.Skips} skips. {driver.Report}");
                File.WriteAllText(Path.Combine(folder, map + "_report.txt"),
                    $"map={map} frames={driver.Written} seconds={seconds} walked={driver.Walked:F0}m waypoints={driver.Route.Count} skips={driver.Skips}\n{driver.Report}\n");
            }
            finally
            {
                Time.captureFramerate = 0;
                if (clock != null) Unity.Netcode.NetworkUpdateLoop.UnregisterNetworkUpdate(clock, Unity.Netcode.NetworkUpdateStage.Initialization);
                if (driver != null) { driver.Finish(); Object.Destroy(driver.gameObject); }
                if (follow != null) Object.Destroy(follow.gameObject);
                JsonUtility.FromJsonOverwrite(settingsWere, settings);
                RuntimePlayerSettings.Apply();
            }
        }

        // The route: the map's named places in a chain of near neighbours from where the player stands, each a walkable
        // 15-80 m away, until the walk would fill the clip (the driver turns round and walks it back if it runs out).
        static List<Vector3> GradeRoute(string map, Vector3 from, float metres, out Vector3 start)
        {
            var route = new List<Vector3>();
            var path = new NavMeshPath();
            var places = (MapLandmarks.For(map)?.places ?? new (string label, Vector3 at)[0]).Select(p => p.at).ToList();
            start = from;
            // Start at the first named place that stands on the navmesh, and chain on from there.
            while (places.Count > 0 && start == from)
            {
                if (NavMesh.SamplePosition(places[0], out var first, 6f, NavMesh.AllAreas)) start = first.position;
                places.RemoveAt(0);
            }
            Vector3 here = start; float total = 0f;
            while (places.Count > 0 && total < metres && route.Count < 8)
            {
                Vector3? best = null; float bestLength = 0f, bestFlat = float.MaxValue;
                foreach (var place in places)
                {
                    float flat = Vector3.Distance(new Vector3(place.x, 0f, place.z), new Vector3(here.x, 0f, here.z));
                    if (flat >= bestFlat || flat < 12f) continue;
                    if (!NavMesh.SamplePosition(place, out var onMesh, 6f, NavMesh.AllAreas) || !NavMesh.CalculatePath(here, onMesh.position, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete) continue;
                    float length = 0f; for (int i = 1; i < path.corners.Length; i++) length += Vector3.Distance(path.corners[i - 1], path.corners[i]);
                    if (length < 15f || length > 80f) continue;
                    best = onMesh.position; bestLength = length; bestFlat = flat;
                }
                if (best == null) break;
                route.Add(best.Value); total += bestLength; here = best.Value;
                places.RemoveAll(p => Vector3.Distance(new Vector3(p.x, 0f, p.z), new Vector3(here.x, 0f, here.z)) < 12f);
            }
            if (route.Count == 0)
                foreach (var offset in new[] { new Vector3(25f, 0f, 0f), new Vector3(25f, 0f, 25f), new Vector3(0f, 0f, 25f), new Vector3(-25f, 0f, 25f) })
                    if (NavMesh.SamplePosition(start + offset, out var near, 12f, NavMesh.AllAreas)) route.Add(near.position);
            return route;
        }

        // Runs last in every frame's LateUpdate (after the player's camera has moved): steers the walk in Update, then renders
        // the four look cameras at the game camera's pose and pipes the frames to ffmpeg.
        [DefaultExecutionOrder(20000)]
        sealed class GradeFootageDriver : MonoBehaviour
        {
            public const float WalkInput = .6f, WalkMetresPerSecond = 3f;
            const int Warmup = 24, FirstLookLayer = 29;
            public NetworkPlayerCharacter Me;
            public string Map, Folder, Report = "";
            public int Width, Height, Frames, Written, Skips;
            public float Walked;
            public bool Done;
            public List<Vector3> Route = new List<Vector3>();

            Camera _main; int _mainMask;
            readonly Camera[] _cameras = new Camera[4];
            readonly RenderTexture[] _targets = new RenderTexture[4];
            readonly Process[] _encoders = new Process[4];
            readonly Stream[] _pipes = new Stream[4];
            readonly List<GameObject> _volumes = new List<GameObject>();
            Texture2D _readback; byte[] _bytes;
            int _frame, _next; bool _forward = true;
            NavMeshPath _path;   // made in Begin: Unity refuses a NavMeshPath in a MonoBehaviour's field initializer
            Vector3[] _corners = Array.Empty<Vector3>(); int _corner; float _replanAt, _checkAt; Vector3 _checkFrom, _last;
            bool _started;

            public void Begin()
            {
                _path = new NavMeshPath();
                _main = Camera.main;
                Assert.IsNotNull(_main, "a game camera to copy");
                int lookLayers = 7 << FirstLookLayer;
                _mainMask = 0;
                var mainData = _main.GetUniversalAdditionalCameraData();
                _mainMask = mainData.volumeLayerMask.value;
                mainData.volumeLayerMask = _mainMask & ~lookLayers;
                var urp = (QualitySettings.renderPipeline ?? GraphicsSettings.currentRenderPipeline) as UniversalRenderPipelineAsset;
                for (int i = 0; i < 4; i++)
                {
                    var go = new GameObject("Grade camera " + GradeLookFiles[i]);
                    var cam = go.AddComponent<Camera>();
                    cam.enabled = false; cam.allowHDR = true; cam.nearClipPlane = .05f; cam.farClipPlane = _main.farClipPlane;
                    cam.cullingMask = _main.cullingMask; cam.clearFlags = _main.clearFlags; cam.backgroundColor = _main.backgroundColor;
                    var data = go.AddComponent<UniversalAdditionalCameraData>();
                    data.renderPostProcessing = true; data.antialiasing = mainData.antialiasing; data.antialiasingQuality = mainData.antialiasingQuality;
                    data.taaSettings = mainData.taaSettings; data.requiresDepthOption = mainData.requiresDepthOption; data.requiresColorOption = mainData.requiresColorOption;
                    data.volumeLayerMask = (_mainMask & ~lookLayers) | (i > 0 ? 1 << (FirstLookLayer + i - 1) : 0);
                    _cameras[i] = cam;
                    _targets[i] = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32) { antiAliasing = urp ? Mathf.Max(1, urp.msaaSampleCount) : 1 };
                    cam.targetTexture = _targets[i];
                    if (i > 0)
                    {
                        var volumeObject = new GameObject("Grade look volume " + GradeLookFiles[i]) { layer = FirstLookLayer + i - 1 };
                        var volume = volumeObject.AddComponent<Volume>();
                        volume.isGlobal = true; volume.priority = 60f; volume.weight = 1f;
                        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
                        ColorGradeLooks.AddTo(profile, i);
                        volume.sharedProfile = profile;
                        _volumes.Add(volumeObject);
                    }
                    string output = Path.Combine(Folder, $"{Map}_{GradeLookFiles[i]}.mp4");
                    if (File.Exists(output)) File.Delete(output);
                    var info = new ProcessStartInfo(ShowcaseEncoder.Ffmpeg,
                        $"-y -loglevel error -f rawvideo -pix_fmt rgb24 -s {Width}x{Height} -r 30 -i - " +
                        "-vf \"vflip,scale=out_color_matrix=bt709:out_range=tv,format=yuv420p\" -colorspace bt709 -color_primaries bt709 -color_trc bt709 " +
                        $"-c:v libx264 -preset medium -crf 18 -movflags +faststart \"{output}\"")
                    { UseShellExecute = false, RedirectStandardInput = true, CreateNoWindow = true };
                    _encoders[i] = Process.Start(info);
                    _pipes[i] = _encoders[i].StandardInput.BaseStream;
                }
                _readback = new Texture2D(Width, Height, TextureFormat.RGB24, false);
                _bytes = new byte[Width * Height * 3];
                _last = Me.transform.position; _checkFrom = _last; _checkAt = Time.time + 2.5f;
                _started = true;
            }

            void Update()
            {
                if (!_started || Done || Me == null || !Me.IsSpawned || Route.Count == 0) return;
                Vector3 position = Me.transform.position;
                Walked += Vector3.Distance(new Vector3(position.x, 0f, position.z), new Vector3(_last.x, 0f, _last.z)); _last = position;
                Vector3 target = Route[_next];
                float flatToTarget = Vector3.Distance(new Vector3(position.x, 0f, position.z), new Vector3(target.x, 0f, target.z));
                if (flatToTarget < 1.8f)
                {
                    // On to the next place; at the end of the list, back the way it came.
                    if (_forward && _next == Route.Count - 1) _forward = false; else if (!_forward && _next == 0) _forward = true;
                    _next += _forward ? 1 : -1; _next = Mathf.Clamp(_next, 0, Route.Count - 1);
                    _corners = Array.Empty<Vector3>(); _replanAt = 0f;
                    return;
                }
                if (Time.time >= _replanAt || _corners.Length == 0)
                {
                    _replanAt = Time.time + .5f;
                    if (NavMesh.CalculatePath(position, target, NavMesh.AllAreas, _path) && _path.corners.Length > 1) { _corners = _path.corners; _corner = 1; }
                    else { Skips++; _next = (_next + 1) % Route.Count; _corners = Array.Empty<Vector3>(); return; }
                }
                while (_corner < _corners.Length - 1 && Vector3.Distance(new Vector3(position.x, 0f, position.z), new Vector3(_corners[_corner].x, 0f, _corners[_corner].z)) < .9f) _corner++;
                Vector3 to = _corners[Mathf.Min(_corner, _corners.Length - 1)] - position; to.y = 0f;
                if (to.sqrMagnitude > .01f) Me.SetReviewPredictionInput(new Vector2(0f, WalkInput), Quaternion.LookRotation(to).eulerAngles.y, false, false);
                // No headway for 2.5 s (a prop, a door, a ledge): hop to the next corner and go on.
                if (Time.time >= _checkAt)
                {
                    if (Vector3.Distance(position, _checkFrom) < .7f && _corners.Length > 0)
                    {
                        Skips++;
                        var hop = _corners[Mathf.Min(_corner + 1, _corners.Length - 1)];
                        Me.TeleportServer(hop + Vector3.up * .05f, Me.transform.eulerAngles.y);
                        _replanAt = 0f;
                    }
                    _checkFrom = position; _checkAt = Time.time + 2.5f;
                }
            }

            void LateUpdate()
            {
                if (!_started || Done || _main == null) return;
                _frame++;
                var pose = _main.transform;
                for (int i = 0; i < 4; i++)
                {
                    var cam = _cameras[i];
                    cam.transform.SetPositionAndRotation(pose.position, pose.rotation);
                    cam.fieldOfView = _main.fieldOfView; cam.farClipPlane = _main.farClipPlane;
                    cam.Render();
                    if (_frame <= Warmup) continue;
                    var previous = RenderTexture.active;
                    RenderTexture.active = _targets[i];
                    _readback.ReadPixels(new Rect(0, 0, Width, Height), 0, 0, false);
                    RenderTexture.active = previous;
                    _readback.GetRawTextureData<byte>().CopyTo(_bytes);
                    try { _pipes[i].Write(_bytes, 0, _bytes.Length); }
                    catch (IOException e) { Report += $" encoder {i} stopped: {e.Message}"; Done = true; return; }
                }
                if (_frame > Warmup) Written++;
                if (_frame % 90 == 0) Debug.Log($"[GradeFootage] {Map}: frame {Written}/{Frames}, walked {Walked:F0} m, game time {Time.time:F1}");
                if (Written >= Frames) Done = true;
            }

            public void Finish()
            {
                for (int i = 0; i < 4; i++)
                {
                    try { _pipes[i]?.Flush(); _pipes[i]?.Close(); } catch (IOException) { }
                    if (_encoders[i] != null) { if (!_encoders[i].WaitForExit(180000)) _encoders[i].Kill(); _encoders[i].Dispose(); _encoders[i] = null; }
                    if (_cameras[i]) { _cameras[i].targetTexture = null; Object.Destroy(_cameras[i].gameObject); }
                    if (_targets[i]) { _targets[i].Release(); Object.Destroy(_targets[i]); }
                }
                foreach (var volume in _volumes) if (volume) { var v = volume.GetComponent<Volume>(); if (v && v.sharedProfile) Object.Destroy(v.sharedProfile); Object.Destroy(volume); }
                _volumes.Clear();
                if (_readback) Object.Destroy(_readback);
                if (_main != null) _main.GetUniversalAdditionalCameraData().volumeLayerMask = _mainMask;
                _started = false;
            }
        }
    }
}
#endif
