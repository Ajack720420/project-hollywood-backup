#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Debug = UnityEngine.Debug;

namespace ProjectHollywood.Editor.Tests
{
    // How long PLAY SOLO takes from the menu to a running match on the Detroit map, stage by stage, and how smooth the
    // first seconds of play are. Written to $LOAD_TIMING_FILE (default Recordings/LoadTiming/timing.txt).
    public sealed partial class ControllerMenuPlayTests
    {
        [UnityTest, Explicit, Timeout(900000)]
        public IEnumerator LoadTimingProbe()
        {
            var log = new List<string>();
            var watch = Stopwatch.StartNew();
            void Mark(string what) => log.Add($"{watch.ElapsedMilliseconds,7} ms  {what}");
            void Logged(string message, string stack, LogType type)
            {
                if (message.StartsWith("[Navigation]") || message.StartsWith("[MotionPack]") || message.StartsWith("[Load]")) Mark(message);
            }
            void Loaded(Scene scene, LoadSceneMode mode) => Mark($"scene loaded: {scene.name} ({mode})");
            Application.logMessageReceived += Logged;
            SceneManager.sceneLoaded += Loaded;
            SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            // LOAD_PROFILE=1: record the profiler through the load and total every marker, per thread.
            bool profile = System.Environment.GetEnvironmentVariable("LOAD_PROFILE") == "1";
            var totals = new Dictionary<string, (double ms, int calls)>();
            int profiled = -1;
            void Drain()
            {
                for (int i = Mathf.Max(profiled + 1, UnityEditorInternal.ProfilerDriver.firstFrameIndex); i <= UnityEditorInternal.ProfilerDriver.lastFrameIndex; i++)
                {
                    for (int thread = 0; thread < 64; thread++)
                    {
                        using var view = UnityEditorInternal.ProfilerDriver.GetRawFrameDataView(i, thread);
                        if (view == null || !view.valid) break;
                        for (int s = 0; s < view.sampleCount; s++)
                        {
                            string key = view.threadName + " | " + view.GetSampleName(s);
                            totals.TryGetValue(key, out var t);
                            totals[key] = (t.ms + view.GetSampleTimeMs(s), t.calls + 1);
                        }
                    }
                    profiled = i;
                }
            }
            IEnumerator UntilProfiled(System.Func<bool> ready, string message)
            {
                var timeout = Stopwatch.StartNew();
                while (!ready())
                {
                    if (profile) Drain();
                    Assert.Less(timeout.ElapsedMilliseconds, 240000, message);
                    yield return null;
                }
            }
            if (profile)
            {
                UnityEditorInternal.ProfilerDriver.ClearAllFrames();
                UnityEditorInternal.ProfilerDriver.profileEditor = false;
                UnityEditorInternal.ProfilerDriver.enabled = true;
                UnityEngine.Profiling.Profiler.enabled = true;
            }
            try
            {
                Mark("PLAY SOLO pressed");
                var start = SessionController.Instance.StartSoloAsync("DetroitNeighborhood", SoloRole.Survivor, SoloDifficulty.Normal, 3);
                yield return UntilProfiled(() => start.IsCompleted, "Solo start timed out");
                Assert.IsTrue(start.Result.success, start.Result.errorMessage);
                Mark("host started");
                yield return UntilProfiled(() => NetworkPlayerCharacter.LocalPlayer != null && MatchStateNetwork.Instance != null && MatchStateNetwork.Instance.IsSpawned, "Match did not spawn");
                Mark("local player and match spawned");
                yield return UntilProfiled(() => MatchStateNetwork.Instance.Phase.Value == MatchPhase.Countdown || MatchStateNetwork.Instance.Phase.Value == MatchPhase.Playing, "Countdown did not start");
                Mark("countdown started (the lobby is done)");
                yield return UntilProfiled(() => MatchStateNetwork.Instance.Phase.Value == MatchPhase.Playing, "Match did not start");
                Mark("playing");
                if (profile)
                {
                    Drain();
                    UnityEngine.Profiling.Profiler.enabled = false; UnityEditorInternal.ProfilerDriver.enabled = false;
                    log.Add($"profiler: {profiled - UnityEditorInternal.ProfilerDriver.firstFrameIndex + 1} frames kept; heaviest markers (inclusive ms, calls):");
                    foreach (var entry in totals.OrderByDescending(e => e.Value.ms).Take(60))
                        log.Add($"  {entry.Value.ms,10:F0} ms  {entry.Value.calls,7}x  {entry.Key}");
                }

                // The first ten seconds of play: hitches.
                int frames = 0, hitches = 0; float worst = 0f, total = 0f;
                var frame = Stopwatch.StartNew(); long last = 0;
                while (frame.ElapsedMilliseconds < 10000)
                {
                    yield return null;
                    long now = frame.ElapsedMilliseconds; float ms = now - last; last = now;
                    frames++; total += ms; worst = Mathf.Max(worst, ms); if (ms > 100f) hitches++;
                }
                log.Add($"first 10 s of play: {frames} frames, average {total / Mathf.Max(1, frames):F1} ms, worst {worst:F0} ms, {hitches} frames over 100 ms");
            }
            finally
            {
                Application.logMessageReceived -= Logged;
                SceneManager.sceneLoaded -= Loaded;
                SceneManager.sceneLoaded -= PrepareSceneIdsForEditor;
                SoloMatch.End();
            }
            string file = System.Environment.GetEnvironmentVariable("LOAD_TIMING_FILE");
            if (string.IsNullOrEmpty(file)) file = "Recordings/LoadTiming/timing.txt";
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllText(file, string.Join("\n", log));
            Debug.Log("[LoadTiming]\n" + string.Join("\n", log));
        }
    }
}
#endif
