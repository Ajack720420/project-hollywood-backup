#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor.Tests
{
    // A plain, un-staged match on one map (MAP_SCENE: DetroitNeighborhood or AfterParty) filmed with the showcase camera,
    // so two maps can be watched side by side: the real spawns and starting kit, four bot guests against AI Diddy, no set
    // starts, no staged tools. MAP_TAKE names the folder under Recordings/MapCompare, MAP_SECONDS caps the length.
    public sealed partial class ControllerMenuPlayTests
    {
        [UnityTest, Explicit, Timeout(10800000)]
        public IEnumerator RecordMapPlaythrough()
        {
            string scene = Environment.GetEnvironmentVariable("MAP_SCENE") ?? AfterPartyLayout.Scene;
            string take = Environment.GetEnvironmentVariable("MAP_TAKE") ?? scene;
            float maxSeconds = float.TryParse(Environment.GetEnvironmentVariable("MAP_SECONDS"), out var cap) ? cap : 240f;
            string dir = Path.Combine("Recordings/MapCompare", take); Directory.CreateDirectory(dir);
            SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            var start = SessionController.Instance.StartSoloAsync(scene, SoloRole.Survivor, SoloDifficulty.Normal, 4, 7311);
            yield return Until(() => start.IsCompleted, "Solo host did not start");
            Assert.IsTrue(start.Result.success, start.Result.errorMessage);
            yield return UntilNeighborhoodLoaded();

            var settings = RuntimePlayerSettings.Data;
            settings.antiAliasing = 2; settings.shadows = 0; settings.textureLimit = 0; settings.renderScale = 1f; settings.frameLimit = 0; settings.vSync = false; settings.brightness = 3.8f;
            RuntimePlayerSettings.Apply();
            var pipeline = UniversalRenderPipeline.asset;
            if (pipeline != null) { pipeline.shadowDistance = 26f; pipeline.mainLightShadowmapResolution = 1024; }

            var match = MatchStateNetwork.Instance;
            yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Solo match did not start on its own", 150);
            var map = MapLandmarks.Current;
            var diddy = Object.FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None).Single(c => c.IsSpawned && c.Role.Value == PlayerRole.Hunter);
            var me = NetworkPlayerCharacter.LocalPlayer;
            me.IsBot.Value = true;
            if (!me.GetComponent<SurvivorTactics>()) me.gameObject.AddComponent<SurvivorBotController>();
            match.AssignSurvivorLooksServer();
            yield return null;
            var guests = Object.FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None)
                .Where(c => c.IsSpawned && c.Role.Value == PlayerRole.Survivor).OrderBy(c => c.SurvivorLook.Value).ToList();
            Assert.AreEqual(4, guests.Count, "four guests");
            var brain = diddy.GetComponent<HunterBotController>();
            yield return null; Physics.SyncTransforms();

            var main = Camera.main; Assert.IsNotNull(main);
            var camGo = new GameObject("MapCompareCamera"); var cam = camGo.AddComponent<Camera>(); cam.CopyFrom(main); cam.enabled = false;
            var mainData = main.GetUniversalAdditionalCameraData(); var data = cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true; data.volumeLayerMask = mainData.volumeLayerMask; data.volumeTrigger = camGo.transform; data.renderShadows = true;
            main.cullingMask = 0;
            var target = new RenderTexture(ShowW, ShowH, 24) { antiAliasing = 4 }; cam.targetTexture = target;
            var pixels = new Texture2D(ShowW, ShowH, TextureFormat.RGB24, false);
            var overlay = new ShowcaseOverlay(cam); var timeline = new ShowcaseTimeline(); var director = new ShowcaseDirector(cam) { Diddy = diddy };
            var encoder = new ShowcaseEncoder(Path.Combine(dir, "silent.mp4"), ShowW, ShowH, ShowFps);
            int frame = 0; float Now() => frame / (float)ShowFps;
            void Shoot() { overlay.Tick(1f / ShowFps); director.Tick(1f / ShowFps, Now()); Canvas.ForceUpdateCanvases(); cam.Render();
                RenderTexture.active = target; pixels.ReadPixels(new Rect(0, 0, ShowW, ShowH), 0, 0); RenderTexture.active = null; encoder.Write(pixels.GetRawTextureData()); frame++; }
            Time.captureFramerate = ShowFps;
            Assert.IsTrue(ShowcaseClock.Available, "Netcode's time field moved: the clock fix needs updating");
            var clock = new ShowcaseClock(); Unity.Netcode.NetworkUpdateLoop.RegisterNetworkUpdate(clock, Unity.Netcode.NetworkUpdateStage.Initialization);

            // A short title over a slow flyover, then the match from the first second.
            string title = map.displayName.ToUpperInvariant();
            overlay.Title(title, "a full match: 4 guests vs AI Diddy"); overlay.HideHud(); timeline.Add(Now(), "title");
            Vector3 centre = guests.Aggregate(Vector3.zero, (a, g) => a + g.transform.position) / guests.Count;
            director.Orbit(centre, 34f, 20f, 9f, Now());
            for (int i = 0; i < ShowFps * 4; i++) { yield return null; Time.timeScale = 1f; Shoot(); }
            overlay.Title("", ""); timeline.Add(Now(), "matchstart");

            var conductor = new ShowcaseConductor(match, diddy, brain, guests, director, overlay, timeline);
            float matchStarted = Time.time; int sinceShot = 0;
            string Place(Vector3 p) => map.places.OrderBy(pl => (pl.at - p).sqrMagnitude).First().label;
            while (match.Phase.Value == MatchPhase.Playing && Now() < maxSeconds)
            {
                yield return null;
                Time.timeScale = 1f;
                conductor.PlaceOverride = director.Focus ? Place(director.Focus.transform.position) : "";
                conductor.Step(Now(), Time.time - matchStarted);
                float speed = conductor.Speed(Now());
                Time.captureFramerate = speed < 1f ? Mathf.RoundToInt(ShowFps / speed) : ShowFps;
                int every = speed >= 1f ? Mathf.RoundToInt(speed) : 1;
                if (++sinceShot < every) continue;
                sinceShot = 0; Shoot();
            }
            Time.captureFramerate = ShowFps;

            bool diddyWon = match.Phase.Value == MatchPhase.Playing || match.WinReason.Value == MatchWinReason.HunterEliminatedAll || match.WinReason.Value == MatchWinReason.PartyNeverEnds;
            int caught = guests.Count(g => !g.IsAlive.Value && !g.HasEscaped.Value), escaped = guests.Count(g => g.HasEscaped.Value);
            overlay.HideHud(); timeline.Add(Now(), diddyWon ? "end_diddy" : "end_guests");
            director.Orbit(diddyWon ? diddy.transform.position : match.EscapePoint, 16f, 7f, 14f, Now());
            overlay.Title(diddyWon ? "DIDDY WINS" : "THE GUESTS GET OUT",
                $"{title}   ·   {match.ReceiptsLeaked.Value}/{match.ReceiptsRequired.Value} receipts leaked   ·   {escaped} escaped   ·   {caught} caught");
            for (int f = 0; f < ShowFps * 6; f++) { yield return null; Time.timeScale = 1f; Shoot(); }

            Unity.Netcode.NetworkUpdateLoop.UnregisterNetworkUpdate(clock, Unity.Netcode.NetworkUpdateStage.Initialization);
            encoder.Dispose(); timeline.Write(Path.Combine(dir, "events.csv"));
            File.WriteAllText(Path.Combine(dir, "summary.txt"), $"map={scene} winner={(diddyWon ? "DIDDY" : "GUESTS")} show_seconds={Now():F1} game_seconds={Time.time - matchStarted:F0} leaked={match.ReceiptsLeaked.Value}/{match.ReceiptsRequired.Value} escaped={escaped} caught={caught} cuts={director.Cuts}\n");
            Object.Destroy(target); Object.Destroy(pixels); Object.Destroy(camGo); Object.Destroy(overlay.Root);
            main.cullingMask = -1; Time.captureFramerate = 0; Time.timeScale = 1f;
            Debug.Log($"[MapCompare] {take}: {frame} frames ({frame / (float)ShowFps:F0} s) winner={(diddyWon ? "DIDDY" : "GUESTS")}");
            Assert.Greater(frame, ShowFps * 20, "the recording has some length");
        }
    }
}
#endif
