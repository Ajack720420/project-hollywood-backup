#if UNITY_EDITOR
using System.Collections;
using System.IO;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor.Tests
{
    // Explicit gameplay recordings on the real level: a hosted Hunter match against bot Survivors, and a solo Survivor
    // match against the AI Hunter. A GameplayVideoPilot plays the local character; one frame per 1/fps of game time is
    // taken from the game's own camera (HUD included). Output: Recordings/GameplayVideos_2026-10-20/<clip>/frames/*.jpg,
    // encoded to MP4 afterwards with ffmpeg.
    public sealed partial class ControllerMenuPlayTests
    {
        const string VideoReport = "Recordings/GameplayVideos_2026-10-20";

        // Game-time paced: a frame is taken whenever the game clock passes the next 1/fps step, so playback runs at real speed.
        // The gameplay camera is rendered into a 16:9 target and read back (works in batch mode; the HUD is not in these frames).
        static IEnumerator RecordFrames(string clip, float seconds, int fps, GameplayVideoPilot pilot)
        {
            string dir = Path.GetFullPath(Path.Combine(VideoReport, clip, "frames")); Directory.CreateDirectory(dir);
            foreach (var old in Directory.GetFiles(dir, "*.jpg")) File.Delete(old);
            var cam = Camera.main;
            Assert.IsNotNull(cam, "the gameplay camera exists");
            const int width = 1280, height = 720;
            var target = new RenderTexture(width, height, 24) { antiAliasing = 2 };
            var pixels = new Texture2D(width, height, TextureFormat.RGB24, false);
            Debug.Log($"[GameplayVideo] {clip}: recording {seconds} s at {fps} fps from {cam.name}");
            float start = Time.time, aspect = cam.aspect; int written = 0;
            var times = new System.Text.StringBuilder();
            while (Time.time - start < seconds)
            {
                yield return null;
                pilot.Step();
                if (Time.time - start < written / (float)fps) continue;
                var previous = cam.targetTexture;
                cam.aspect = width / (float)height; cam.targetTexture = target; cam.Render();
                cam.targetTexture = previous; cam.aspect = aspect;
                var active = RenderTexture.active; RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0); pixels.Apply(); RenderTexture.active = active;
                File.WriteAllBytes(Path.Combine(dir, $"frame_{++written:D5}.jpg"), pixels.EncodeToJPG(90));
                times.AppendLine($"{written:D5} {Time.time - start:F3}");
            }
            File.WriteAllText(Path.Combine(dir, "times.txt"), times.ToString());   // game time of each frame, for the encoder
            Object.Destroy(pixels); target.Release(); Object.Destroy(target);
            Debug.Log($"[GameplayVideo] {clip}: {written} frames written, {pilot.Eliminations} eliminations");
            Assert.Greater(written, 0, "frames were written");
        }

        [UnityTest, Explicit, Timeout(1800000)]
        public IEnumerator RecordHunterVersusBotsVideo()
        {
            Debug.Log("[GameplayVideo] hunter video: starting host");
            SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            SessionController.Instance.preferredRole = PlayerRole.Hunter;
            var host = SessionController.Instance.StartLocalHostAsync("127.0.0.1", 7966, "DetroitNeighborhood");
            yield return Until(() => host.IsCompleted, "Host startup timed out");
            Assert.IsTrue(host.Result.success, host.Result.errorMessage);
            yield return UntilNeighborhoodLoaded();
            var match = MatchStateNetwork.Instance; var hunter = NetworkPlayerCharacter.LocalPlayer;
            hunter.SetLobbyReadyRpc(true);
            for (int i = 0; i < 3; i++) Assert.IsNotNull(match.SpawnBotSurvivorServer(), "a bot survivor spawns");
            match.RequestAdvanceRoundOrEndServerRpc(); yield return null;
            match.RequestAdvanceRoundOrEndServerRpc(); yield return null;
            yield return Until(() => match.Phase.Value == MatchPhase.Playing, "match started");
            hunter.SelectHunterEquipmentServer(HunterEquipment.Axe);
            yield return WaitGameSeconds(2f);

            var pilot = new GameplayVideoPilot { Me = hunter, Hunter = true };
            yield return RecordFrames("hunter_vs_bots", 50f, 12, pilot);
        }

        [UnityTest, Explicit, Timeout(1800000)]
        public IEnumerator RecordSurvivorVersusAiHunterVideo()
        {
            Debug.Log("[GameplayVideo] survivor video: starting solo");
            SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            var start = SessionController.Instance.StartSoloAsync("DetroitNeighborhood", SoloRole.Survivor, SoloDifficulty.Normal, 3, 18797);
            yield return Until(() => start.IsCompleted, "Solo host did not start");
            Assert.IsTrue(start.Result.success, start.Result.errorMessage);
            yield return UntilNeighborhoodLoaded();
            var match = MatchStateNetwork.Instance; var survivor = NetworkPlayerCharacter.LocalPlayer;
            yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Solo match did not start on its own", 150);
            yield return WaitGameSeconds(2f);

            Debug.Log("[GameplayVideo] survivor video: match playing");
            var pilot = new GameplayVideoPilot { Me = survivor, Hunter = false };
            yield return RecordFrames("survivor_vs_ai_hunter", 60f, 12, pilot);
        }
    }
}
#endif
