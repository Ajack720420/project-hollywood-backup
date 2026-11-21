#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectHollywood.Editor.Tests
{
    // Live footage: records a match a person plays in the Unity editor's Play mode, with the same picture and sound pipe as
    // the scripted clips. Menu: ProjectHollywood > Footage > Start live recording (in Play mode), then play. Stop it from the
    // same menu, or leaving Play mode finishes the file. It stops itself when C: runs low, so a long match can't fill the disk.
    // Files land in Recordings/LiveFootage/live_<time>.mp4 (720p, CRF 22: about 20 MB a minute).
    public sealed partial class ControllerMenuPlayTests
    {
        const string LiveFootageFolder = "Recordings/LiveFootage";
        const int LiveFootageCrf = 22;
        const long LiveFootageMinFreeBytes = 1000L * 1024 * 1024;

        sealed class LiveFootageHost : MonoBehaviour
        {
            public FootageRecorder Recorder;
            public string Clip;
            public bool Started, Stopping;
            public float StartedAt;
            float _nextDiskCheck;

            public IEnumerator Run()
            {
                Recorder = new FootageRecorder(Clip, FootageWidth, FootageHeight, LiveFootageCrf, LiveFootageFolder);
                yield return Recorder.Begin();
                Started = true; StartedAt = Time.realtimeSinceStartup;
                Debug.Log($"[LiveFootage] recording {Clip}. Stop it from ProjectHollywood > Footage > Stop live recording, or leave Play mode.");
                // Stopped while the picture was still starting up: finish it now that there is something to finish.
                if (Stopping) StopLiveFootage("stopped while starting");
            }

            void Update()
            {
                if (!Started || Stopping || Time.unscaledTime < _nextDiskCheck) return;
                _nextDiskCheck = Time.unscaledTime + 10f;
                long free = FreeBytes(LiveFootageFolder);
                if (free < LiveFootageMinFreeBytes) StopLiveFootage($"stopped: only {free / 1048576} MB free on the disk");
            }
        }

        [UnityEditor.MenuItem("ProjectHollywood/Footage/Start live recording")]
        static void StartLiveFootage()
        {
            if (!Application.isPlaying) { Debug.LogWarning("[LiveFootage] press Play first, then start the recording"); return; }
            if (UnityEngine.Object.FindFirstObjectByType<LiveFootageHost>() != null) { Debug.LogWarning("[LiveFootage] already recording"); return; }
            if (FreeBytes(LiveFootageFolder) < LiveFootageMinFreeBytes) { Debug.LogWarning("[LiveFootage] less than 1 GB free on the disk: not starting"); return; }
            var go = new GameObject("Live footage");
            UnityEngine.Object.DontDestroyOnLoad(go);
            var host = go.AddComponent<LiveFootageHost>();
            host.Clip = "live_" + DateTime.Now.ToString("yyyyMMdd_HHmmss");
            host.StartCoroutine(host.Run());
        }

        [UnityEditor.MenuItem("ProjectHollywood/Footage/Stop live recording")]
        static void StopLiveFootageFromMenu() => StopLiveFootage("stopped from the menu");

        static void StopLiveFootage(string why)
        {
            var host = UnityEngine.Object.FindFirstObjectByType<LiveFootageHost>();
            if (host == null) return;
            host.Stopping = true;
            if (!host.Started) return;   // Run finishes it once the picture is up
            host.Recorder.Summary($"clip={host.Clip}\nreason={why}\nscene={SceneManager.GetActiveScene().name}\n" +
                $"seconds={Time.realtimeSinceStartup - host.StartedAt:F1}\n");
            host.Recorder.End();
            UnityEngine.Object.Destroy(host.gameObject);
            Debug.Log($"[LiveFootage] {host.Clip} finished ({why}). Files are in {LiveFootageFolder}.");
        }

        // Leaving Play mode with a recording running finishes the file, so the picture and sound are never lost.
        [UnityEditor.InitializeOnLoadMethod]
        static void FinishLiveFootageOnExitingPlayMode()
        {
            UnityEditor.EditorApplication.playModeStateChanged += state =>
            {
                if (state == UnityEditor.PlayModeStateChange.ExitingPlayMode) StopLiveFootage("left Play mode");
                if (state == UnityEditor.PlayModeStateChange.EnteredPlayMode && AutoStartWanted && !_autoStarted)
                {
                    _autoStarted = true;
                    UnityEditor.EditorApplication.delayCall += StartLiveFootage;
                }
            };
            // PH_LIVE_AUTOSTART=1 (set when the editor is launched by hand or by the job script): press Play by itself and
            // start the recording, so the player only has to play. Once per editor session.
            if (AutoStartWanted && !_autoStarted)
                UnityEditor.EditorApplication.delayCall += () => { if (!Application.isPlaying) UnityEditor.EditorApplication.isPlaying = true; };
        }

        static bool _autoStarted;
        static bool AutoStartWanted => System.Environment.GetEnvironmentVariable("PH_LIVE_AUTOSTART") == "1";

        static long FreeBytes(string folder)
        {
            string full = Path.GetFullPath(Path.Combine(Application.dataPath, "..", folder));
            Directory.CreateDirectory(full);
            return new DriveInfo(Path.GetPathRoot(full)).AvailableFreeSpace;
        }

        // A whole match where the camera's guest is played by the real guest AI (SurvivorTactics), not the scripted video
        // pilot: everyone on screen is the game's own AI, as a viewer would see it. FOOTAGE_MAP picks the scene (Cristal Lake
        // by default). The camera drifts round behind her as she runs, the way the spectator view follows a player.
        [UnityEngine.TestTools.UnityTest, NUnit.Framework.Explicit, NUnit.Framework.Timeout(3600000)]
        public IEnumerator FootageAiGuestMatch()
        {
            string scene = System.Environment.GetEnvironmentVariable("FOOTAGE_MAP");
            if (string.IsNullOrEmpty(scene)) scene = ProjectHollywood.Gameplay.CristalLakeLayout.Scene;
            var restore = HighAt900();
            try
            {
                yield return WaitGame(1f);
                var players = new Players();
                yield return SoloStart(scene, ProjectHollywood.Gameplay.SoloRole.Survivor, 18860, players);
                var me = players.Me;
                NUnit.Framework.Assert.AreEqual(ProjectHollywood.Networking.PlayerRole.Survivor, me.Role.Value, "the player is a guest");
                // Hand her to the guest AI: the bots' brain, and the player's own input ignored from now on.
                if (me.GetComponent<ProjectHollywood.Player.SurvivorBotController>() == null) me.gameObject.AddComponent<ProjectHollywood.Player.SurvivorBotController>();
                me.IsBot.Value = true;
                // The game moves the follow camera only for a player who isn't a bot (NetworkPlayerCharacter.LateUpdate), so with
                // her handed to the AI the view froze on one corner for a whole take. This runs that same camera update for her.
                var cameraDriver = new GameObject("Footage AI-guest camera").AddComponent<AiGuestCamera>();
                cameraDriver.Me = me;
                yield return WaitGame(2f);
                string clip = (scene == ProjectHollywood.Gameplay.CristalLakeLayout.Scene ? "cristal_lake" : scene.ToLowerInvariant()) + "_ai_guest_720p";
                // 720p at the live recorder's lighter compression (about 20 MB a minute): a 900p master filled this PC's disk
                // mid-take and the file was lost.
                var footage = new FootageRecorder(clip, FootageWidth, FootageHeight, LiveFootageCrf, FootageFolder);
                try
                {
                    yield return footage.Begin();
                    float started = Time.time;
                    while (players.Match.Phase.Value == ProjectHollywood.Networking.MatchPhase.Playing && Time.time - started < FootageLimitSeconds)
                    {
                        if (FreeBytes(FootageFolder) < 400L * 1024 * 1024) { Debug.LogWarning("[Footage] stopping early: under 400 MB free"); break; }
                        yield return null;
                    }
                    footage.Summary($"clip={clip}\nseconds={Time.time - started:F1}\nwin={players.Match.WinReason.Value}\n" +
                        $"receipts={players.Match.ReceiptsLeaked.Value}/{players.Match.ReceiptsRequired.Value}\nalive={me.IsAlive.Value}\n");
                    yield return WaitGame(6f);
                }
                finally { footage.End(); if (cameraDriver != null) UnityEngine.Object.Destroy(cameraDriver.gameObject); }
            }
            finally { restore(); }
        }

        // Drives the local camera for a guest the AI plays: the game's own update (orbit, collision, spectating once she's out),
        // with the view drifting round behind her while she runs, as the spectator view follows a player.
        sealed class AiGuestCamera : MonoBehaviour
        {
            public ProjectHollywood.Player.NetworkPlayerCharacter Me;
            static readonly System.Reflection.FieldInfo Yaw = typeof(ProjectHollywood.Player.NetworkPlayerCharacter).GetField("_localCameraYaw",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            static readonly System.Reflection.MethodInfo Step = typeof(ProjectHollywood.Player.NetworkPlayerCharacter).GetMethod("UpdateLocalThirdPersonCamera",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            // The HUD's interaction prompt is refreshed only for a player who isn't a bot too, so the prompt up when the AI took
            // over stayed on screen all match (a Diddy take on Detroit showed "Pick Up Baseball Bat" for five minutes).
            static readonly System.Reflection.MethodInfo Prompt = typeof(ProjectHollywood.Player.NetworkPlayerCharacter).GetMethod("UpdateLocalInteractionPrompt",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            Vector3 _last;

            void LateUpdate()
            {
                if (Me == null || !Me.IsSpawned || Step == null) return;
                float dt = Mathf.Min(Time.unscaledDeltaTime, .05f);
                Vector3 moved = Me.transform.position - _last; moved.y = 0f; _last = Me.transform.position;
                float speed = Time.deltaTime > 1e-4f && moved.magnitude < 3f ? moved.magnitude / Time.deltaTime : 0f;
                if (Yaw != null && Me.IsAlive.Value)
                    Yaw.SetValue(Me, ProjectHollywood.Gameplay.CameraRigRules.SpectatorFollowYaw((float)Yaw.GetValue(Me), Me.transform.eulerAngles.y, 10f, speed, dt));
                Step.Invoke(Me, null);
                Prompt?.Invoke(Me, null);
            }
        }

        // A few seconds of live recording, to prove the path end to end before a long session: run through the test runner.
        [UnityEngine.TestTools.UnityTest, NUnit.Framework.Explicit, NUnit.Framework.Timeout(120000)]
        public IEnumerator LiveFootageSmokeClip()
        {
            StartLiveFootage();
            yield return WaitGame(5f);
            StopLiveFootage("smoke test");
            yield return WaitGame(3f);
            var folder = Path.GetFullPath(Path.Combine(Application.dataPath, "..", LiveFootageFolder));
            var clips = Directory.Exists(folder) ? Directory.GetFiles(folder, "live_*.mp4") : new string[0];
            NUnit.Framework.Assert.IsNotEmpty(clips, "the live recording wrote no clip");
            NUnit.Framework.Assert.Greater(new FileInfo(clips[clips.Length - 1]).Length, 10000L, "the live clip is empty");
        }
    }
}
#endif
