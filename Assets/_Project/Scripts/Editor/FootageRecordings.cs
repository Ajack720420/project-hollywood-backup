#if UNITY_EDITOR
using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor.Tests
{
    // Footage of the game as it looks on screen (HUD and sound included), 2026-11-02:
    //   FootageHangoutDrivingWithBuddy, FootageHangoutGunFightWithBuddy, FootageDiddyMatch, FootageSurvivorMatch.
    // Each clip plays in the editor's Game view. Its pictures are read from the Game view itself (so the editor's menus and
    // panels stay out of the frame) and written to ffmpeg at 30 fps of real time from a thread of their own; the game's own
    // mixed sound goes to a WAV, and the two are muxed into Recordings/Footage_2026-11-02/<clip>.mp4 when the clip ends.
    // The players are the game's own AI (BenchHunterPilot for Diddy, GameplayVideoPilot for the survivor) or the hangout's
    // gun and car code, so nothing is faked. Run it without -batchmode; the Unity window is maximized while a clip records.
    //   Unity -runTests -testPlatform EditMode -testFilter "ProjectHollywood.Editor.Tests.ControllerMenuPlayTests.FootageDiddyMatch"
    public sealed partial class ControllerMenuPlayTests
    {
        const string FootageFolder = "Recordings/Footage_2026-11-02";
        const int FootageWidth = 1280, FootageHeight = 720, FootageFps = 30;

        [UnityTest, Explicit, Timeout(900000)]
        public IEnumerator FootageHangoutDrivingWithBuddy()
        {
            var players = new Players();
            yield return HangoutStart(18831, players);
            var match = players.Match; var local = players.Me;
            yield return WaitGame(3f);

            var cars = HangoutVehicle.All.Where(c => c != null && c.IsSpawned).ToList();
            Assert.IsNotEmpty(cars, "the hangout has cars");
            // The nearest car that really drives off, on open road first: some spawn spots sit on a curb or between a fence and a garage.
            HangoutVehicle car = null;
            var nearest = cars.OrderBy(c => Vector3.Distance(c.transform.position, local.transform.position)).ToList();
            foreach (var candidate in nearest.OrderByDescending(OpenRoad).Take(6))
            {
                local.TeleportServer(candidate.transform.position - candidate.transform.right * 2.3f, candidate.transform.eulerAngles.y + 90f);
                yield return WaitGame(.5f);
                if (!candidate.TryEnterServer(local)) continue;
                Vector3 start = candidate.transform.position;
                float until = Time.time + 2.5f;
                while (Time.time < until) { local.SetDriveInputServer(DriveInput.Clean(1f, 0f, false)); yield return null; }
                float moved = Vector3.Distance(start, candidate.transform.position);
                Debug.Log($"[Footage] {candidate.DisplayName} moved {moved:F1} m in 2.5 s of throttle");
                if (moved > 3f) { car = candidate; break; }
                candidate.ExitServer(local, true);
                yield return WaitGame(.5f);
            }
            Assert.IsNotNull(car, "a car drives off from the hangout's spawn spots");
            // Stop, then the buddy gets in beside the player.
            float stopped = Time.time + 4f;
            while (Time.time < stopped && car.SpeedMetresPerSecond > .6f) { local.SetDriveInputServer(DriveInput.Clean(0f, 0f, true)); yield return null; }
            var buddy = match.SpawnBotSurvivorServer(); Assert.IsNotNull(buddy, "a buddy joins");
            Still(buddy);
            buddy.TeleportServer(car.transform.position + car.transform.right * 2.3f, car.transform.eulerAngles.y - 90f);
            yield return WaitGame(.5f);
            Assert.IsTrue(car.TryEnterServer(buddy), "the buddy gets in beside them");
            yield return WaitGame(.5f);

            var footage = new FootageRecorder("hangout_drive_with_buddy");
            try
            {
                yield return footage.Begin();
                Aim(local, car.transform.eulerAngles.y, 12f);
                yield return WaitGame(1.5f);
                yield return DriveAround(local, car, 95f);
                // Brake to a stop, then everyone out.
                float stopBy = Time.time + 6f;
                while (Time.time < stopBy && car.SpeedMetresPerSecond > .6f) { local.SetDriveInputServer(DriveInput.Clean(0f, 0f, true)); yield return null; }
                local.SetDriveInputServer(DriveInput.Clean(0f, 0f, true));
                yield return WaitGame(1f);
                car.ExitServer(buddy);
                local.PerformInteractServer();
                yield return WaitGame(4f);
                footage.Summary($"clip=hangout_drive_with_buddy\nbuddy={buddy.PlayerNameNet.Value}\ncar={car.DisplayName}\nseconds=95 driving, then parked\n");
            }
            finally { footage.End(); }
        }

        [UnityTest, Explicit, Timeout(900000)]
        public IEnumerator FootageHangoutGunFightWithBuddy()
        {
            var players = new Players();
            yield return HangoutStart(18832, players);
            var match = players.Match; var local = players.Me;
            yield return WaitGame(3f);

            var buddy = match.SpawnBotSurvivorServer(); Assert.IsNotNull(buddy, "a buddy joins");
            Still(buddy);
            // Out on the street in the middle of the block: the hangout's spawn points are indoors, where the shots have no room.
            Assert.IsTrue(UnityEngine.AI.NavMesh.SamplePosition(new Vector3(0f, .1f, 0f), out var street, 6f, UnityEngine.AI.NavMesh.AllAreas), "there is a street to fight on");
            local.TeleportServer(street.position + Vector3.up * .05f, 0f);
            yield return WaitGame(.5f);
            float yaw = FindOpenLine(local.transform.position, 14f, out float open) ? open : local.transform.eulerAngles.y;
            Vector3 forward = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            local.TeleportServer(local.transform.position, yaw);
            buddy.TeleportServer(local.transform.position + forward * 6f, yaw + 180f);
            yield return WaitGame(1f);

            var footage = new FootageRecorder("hangout_gun_fight_with_buddy");
            try
            {
                yield return footage.Begin();
                // Pistols, then the SMG, then the shotgun. The buddy shoots back in bursts with the same gun.
                yield return Shootout(local, buddy, HangoutGun.Pistol, 12f, 1.2f);
                yield return WaitGame(3f);
                yield return Shootout(local, buddy, HangoutGun.Smg, 10f, 1.8f);
                yield return WaitGame(3f);
                yield return Shootout(local, buddy, HangoutGun.Shotgun, 8f, 1.6f);
                yield return WaitGame(3f);
                footage.Summary($"clip=hangout_gun_fight_with_buddy\nbuddy={buddy.PlayerNameNet.Value}\nplayer_alive={local.IsAlive.Value}\nguns=pistol, smg, shotgun\n");
            }
            finally { footage.End(); }
        }

        [UnityTest, Explicit, Timeout(3600000)]
        public IEnumerator FootageDiddyMatch()
        {
            var players = new Players();
            yield return SoloStart("DetroitNeighborhood", SoloRole.Hunter, 18841, players);
            var match = players.Match; var diddy = players.Me;
            Assert.AreEqual(PlayerRole.Hunter, diddy.Role.Value, "the player is Diddy");
            diddy.SelectHunterEquipmentServer(HunterEquipment.Axe);
            // Diddy played the way a person plays him: the same pilot the balance benchmark uses.
            var pilot = new BenchHunterPilot { Me = diddy };
            pilot.Listen(true);
            yield return WaitGame(2f);
            yield return RecordMatch("diddy_match", match, diddy, () => pilot.Step(), 2400f);
            pilot.Listen(false);
        }

        [UnityTest, Explicit, Timeout(3600000)]
        public IEnumerator FootageSurvivorMatch()
        {
            var players = new Players();
            yield return SoloStart("DetroitNeighborhood", SoloRole.Survivor, 18842, players);
            var match = players.Match; var survivor = players.Me;
            Assert.AreEqual(PlayerRole.Survivor, survivor.Role.Value, "the player is a survivor");
            // The survivor runs from Diddy, sidesteps his swings and explores while he is out of reach.
            var pilot = new GameplayVideoPilot { Me = survivor, Hunter = false };
            yield return WaitGame(2f);
            yield return RecordMatch("survivor_match", match, survivor, () => pilot.Step(), 2400f);
        }

        // Cristal Lake (2026-11-09): the survivor who runs, and Diddy's match, both at High and 900p, the game's own render.
        [UnityTest, Explicit, Timeout(3600000)]
        public IEnumerator FootageCristalLakeSurvivorMatchHigh900()
        {
            var restore = HighAt900();
            try
            {
                yield return WaitGame(1f);
                var players = new Players();
                yield return SoloStart(CristalLakeLayout.Scene, SoloRole.Survivor, 18851, players);
                var match = players.Match; var survivor = players.Me;
                Assert.AreEqual(PlayerRole.Survivor, survivor.Role.Value, "the player is a survivor");
                Assert.AreEqual(CristalLakeLayout.Scene, SceneManager.GetActiveScene().name, "on Cristal Lake");
                yield return WaitGame(2f);
                var pilot = new GameplayVideoPilot { Me = survivor, Hunter = false };
                yield return RecordMatch("cristal_lake_survivor_high_900p", match, survivor, () => pilot.Step(), FootageLimitSeconds, 1600, 900);
            }
            finally { restore(); }
        }

        // A scripted minute on Cristal Lake (2026-11-09) to show the swimming fixes: out in the lake, swim to the dock head and
        // haul out onto it, walk the dock ashore and into the woods past the trunks. The survivor is steered to each waypoint in
        // turn with the same input the controller uses; nothing is teleported after the start.
        [UnityTest, Explicit, Timeout(1800000)]
        public IEnumerator FootageCristalLakeSwimAndWoods()
        {
            var restore = HighAt900();
            try
            {
                yield return WaitGame(1f);
                var players = new Players();
                yield return SoloStart(CristalLakeLayout.Scene, SoloRole.Survivor, 18853, players);
                var match = players.Match; var me = players.Me;
                Assert.AreEqual(CristalLakeLayout.Scene, SceneManager.GetActiveScene().name, "on Cristal Lake");
                me.TeleportServer(new Vector3(-24f, CristalLakeLayout.SwimTop + .02f, -6f), 150f);
                yield return WaitGame(1.5f);
                Assert.IsTrue(me.IsSwimming, "out in the lake");
                var route = new[] { new Vector3(-1f, 0f, -23.2f), new Vector3(0f, 0f, -30f), new Vector3(0f, 0f, -41.5f), new Vector3(-10f, 0f, -52f), new Vector3(-22f, 0f, -60f), new Vector3(-30f, 0f, -52f) };
                int leg = 0; float legStarted = Time.time;
                void Step()
                {
                    if (leg >= route.Length) { me.SetReviewPredictionInput(Vector2.zero, me.transform.eulerAngles.y, false, false); return; }
                    Vector3 to = route[leg] - me.transform.position; to.y = 0f;
                    if (to.magnitude < 1.2f || Time.time - legStarted > 25f) { Debug.Log($"[Footage] leg {leg} done at {me.transform.position} swimming {me.IsSwimming}"); leg++; legStarted = Time.time; return; }
                    float yaw = Quaternion.LookRotation(to).eulerAngles.y;
                    me.SetReviewPredictionInput(new Vector2(0f, 1f), yaw, false, false);
                }
                yield return RecordMatch("cristal_lake_swim_and_woods", match, me, Step, 75f, 1600, 900);
            }
            finally { restore(); }
        }

        [UnityTest, Explicit, Timeout(3600000)]
        public IEnumerator FootageCristalLakeDiddyMatchHigh900()
        {
            var restore = HighAt900();
            try
            {
                yield return WaitGame(1f);
                var players = new Players();
                yield return SoloStart(CristalLakeLayout.Scene, SoloRole.Hunter, 18852, players);
                var match = players.Match; var diddy = players.Me;
                Assert.AreEqual(PlayerRole.Hunter, diddy.Role.Value, "the player is Diddy");
                Assert.AreEqual(CristalLakeLayout.Scene, SceneManager.GetActiveScene().name, "on Cristal Lake");
                diddy.SelectHunterEquipmentServer(HunterEquipment.Axe);
                var pilot = new BenchHunterPilot { Me = diddy };
                pilot.Listen(true);
                yield return WaitGame(2f);
                yield return RecordMatch("cristal_lake_diddy_high_900p", match, diddy, () => pilot.Step(), FootageLimitSeconds, 1600, 900);
                pilot.Listen(false);
            }
            finally { restore(); }
        }

        // The Freakwood Hills match on the PC tier at High and 900p, with the Game view locked to 1600x900 by the recorder, so the
        // clip is the game's own 900p render, pixel for pixel. Graphics and the resolution are put back when the clip ends.
        [UnityTest, Explicit, Timeout(3600000)]
        public IEnumerator FootageFreakwoodHillsMatchHigh900()
        {
            var restore = HighAt900();
            try
            {
                yield return WaitGame(1f);
                var players = new Players();
                yield return SoloStart(FreakwoodHillsLayout.Scene, SoloRole.Survivor, 18843, players);
                var match = players.Match; var survivor = players.Me;
                Assert.AreEqual(PlayerRole.Survivor, survivor.Role.Value, "the player is a survivor");
                Assert.AreEqual(FreakwoodHillsLayout.Scene, SceneManager.GetActiveScene().name, "on Freakwood Hills");
                yield return WaitGame(2f);
                var pilot = new GameplayVideoPilot { Me = survivor, Hunter = false };
                yield return RecordMatch("freakwood_match_high_900p", match, survivor, () => pilot.Step(), FootageLimitSeconds, 1600, 900);
            }
            finally { restore(); }
        }

        // The same Freakwood Hills match played as Diddy by the benchmark's pilot (guests are bots), at High and 900p.
        [UnityTest, Explicit, Timeout(3600000)]
        public IEnumerator FootageFreakwoodHillsDiddyHigh900()
        {
            var restore = HighAt900();
            try
            {
                yield return WaitGame(1f);
                var players = new Players();
                yield return SoloStart(FreakwoodHillsLayout.Scene, SoloRole.Hunter, 18844, players);
                var match = players.Match; var diddy = players.Me;
                Assert.AreEqual(PlayerRole.Hunter, diddy.Role.Value, "the player is Diddy");
                diddy.SelectHunterEquipmentServer(HunterEquipment.Axe);
                var pilot = new BenchHunterPilot { Me = diddy };
                pilot.Listen(true);
                yield return WaitGame(2f);
                yield return RecordMatch("freakwood_diddy_high_900p", match, diddy, () => pilot.Step(), FootageLimitSeconds, 1600, 900);
                pilot.Listen(false);
            }
            finally { restore(); }
        }

        // 2026-11-17: Diddy against four survivor bots on each map in the rotation, the same match on all four, High at 900p,
        // each clip until the match ends (or 900 s), into Recordings/Footage_2026-11-17 (the clips in Footage_2026-11-02 are
        // left as they were). The first takes had the benchmark's pilot play Diddy: it only shouts and swings the axe, so it
        // never fired the oil gun or set a trap mid-chase, and lost all four. These are the game's own AI Diddy
        // (HunterBotController at Normal, the brain a solo guest plays against), named *_ai_*, and the summary lists his kit use.
        const string DiddyFootageFolder = "Recordings/Footage_2026-11-17";

        [UnityTest, Explicit, Timeout(3600000)]
        public IEnumerator FootageFreakwoodHillsDiddyVsFour() => DiddyVersusFour(FreakwoodHillsLayout.Scene, "freakwood_hills_ai_diddy_vs_4_900p", 18931);

        [UnityTest, Explicit, Timeout(3600000)]
        public IEnumerator FootageWhitePartyDiddyVsFour() => DiddyVersusFour(WhitePartyLayout.Scene, "white_party_ai_diddy_vs_4_900p", 18932);

        [UnityTest, Explicit, Timeout(3600000)]
        public IEnumerator FootageCristalLakeDiddyVsFour() => DiddyVersusFour(CristalLakeLayout.Scene, "cristal_lake_ai_diddy_vs_4_900p", 18933);

        [UnityTest, Explicit, Timeout(3600000)]
        public IEnumerator FootageDetroitNeighborhoodDiddyVsFour() => DiddyVersusFour("DetroitNeighborhood", "detroit_neighborhood_ai_diddy_vs_4_900p", 18934);

        // The AI Diddy against four survivor guests on one map, High at 900p, recorded through RecordMatch.
        // The locomotion plan's closing reel (phase 7): the same AI match on Freakwood Hills, 90 s (FOOTAGE_SECONDS), in its own
        // folder so it never overwrites the 17 Nov clips' reference frames.
        [UnityTest, Explicit, Timeout(3600000)]
        public IEnumerator FootageLocomotionReel() => DiddyVersusFour(FreakwoodHillsLayout.Scene, "locomotion_reel_freakwood_900p", 18935, "Recordings/Locomotion_2026-11");

        static IEnumerator DiddyVersusFour(string scene, string clip, ushort port, string folder = DiddyFootageFolder)
        {
            var restore = HighAt900();
            AiGuestCamera cameraDriver = null;
            int sprung = 0;
            System.Action<Vector3, string> countSprung = (at, who) => sprung++;
            MatchStateNetwork.OilTrapSprung += countSprung;
            try
            {
                yield return WaitGame(1f);
                var players = new Players();
                yield return SoloStart(scene, SoloRole.Hunter, port, players);
                var match = players.Match; var diddy = players.Me;
                Assert.AreEqual(PlayerRole.Hunter, diddy.Role.Value, "the player is Diddy");
                Assert.AreEqual(scene, SceneManager.GetActiveScene().name, "on " + scene);
                // Hand him to the AI, as FootageAiGuestMatch does a guest: the bots' brain plays him and the player's own input
                // is ignored from now on. The game moves the follow camera only for a player who isn't a bot, so AiGuestCamera
                // runs that same update for him (his HUD stays up).
                var brain = diddy.GetComponent<HunterBotController>();
                Assert.IsNotNull(brain, "the host gives every player Diddy's brain");
                diddy.IsBot.Value = true; brain.enabled = true;
                cameraDriver = new GameObject("Footage AI-Diddy camera").AddComponent<AiGuestCamera>();
                cameraDriver.Me = diddy;
                yield return WaitGame(2f);
                yield return RecordMatch(clip, match, diddy, () => { }, FootageLimitSeconds, 1600, 900, folder, () =>
                    $"kit: streams={brain.Streams} pulls={diddy.OilPullsLanded} trapsPoured={brain.TrapsPoured} chaseTraps={brain.ChaseTraps} trapsSprung={sprung} " +
                    $"bottles={brain.BottlesThrown} rushes={brain.Rushes} sprays={brain.Sprays} switchBursts={brain.SwitchBursts}\n");
            }
            finally
            {
                MatchStateNetwork.OilTrapSprung -= countSprung;
                if (cameraDriver != null) Object.Destroy(cameraDriver.gameObject);
                restore();
            }
        }

        // What an eliminated guest sees: the spectator camera on the hunter who got them, on Freakwood Hills.
        [UnityTest, Explicit, Timeout(600000)]
        public IEnumerator FootageFreakwoodHillsSpectate()
        {
            var restore = HighAt900();
            try
            {
                yield return WaitGame(1f);
                var players = new Players();
                yield return SoloStart(FreakwoodHillsLayout.Scene, SoloRole.Survivor, 18845, players);
                yield return WaitGame(4f);
                players.Me.IsAlive.Value = false;
                yield return RecordMatch("freakwood_spectate_high_900p", players.Match, players.Me, () => { }, 40f, 1600, 900);
            }
            finally { restore(); }
        }

        // 900p at CRF 16 runs near 100 MB a minute, and this PC's C: drive is close to full.
        // A match clip runs to its end or this long; FOOTAGE_SECONDS shortens it (the locomotion reel is 90 s).
        static float FootageLimitSeconds => float.TryParse(System.Environment.GetEnvironmentVariable("FOOTAGE_SECONDS"),
            System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float seconds) && seconds > 5f ? seconds : 900f;

        // The High preset and the Resolution row's 1600x900, full render scale. Returns what puts the player's own back.
        static System.Action HighAt900()
        {
            var settings = ProjectHollywood.Config.RuntimePlayerSettings.Data;
            string widthKey = ProjectHollywood.Config.RuntimePlayerSettings.DisplayWidthKey, heightKey = ProjectHollywood.Config.RuntimePlayerSettings.DisplayHeightKey;
            string settingsWere = JsonUtility.ToJson(settings);
            bool hadWidth = PlayerPrefs.HasKey(widthKey), hadHeight = PlayerPrefs.HasKey(heightKey);
            int widthWas = PlayerPrefs.GetInt(widthKey, 0), heightWas = PlayerPrefs.GetInt(heightKey, 0);
            settings.SetPreset(2, false);
            settings.renderScale = 1f;
            PlayerPrefs.SetInt(widthKey, 1600);
            PlayerPrefs.SetInt(heightKey, 900);
            ProjectHollywood.Config.RuntimePlayerSettings.Apply();
            return () =>
            {
                JsonUtility.FromJsonOverwrite(settingsWere, settings);
                if (hadWidth) PlayerPrefs.SetInt(widthKey, widthWas); else PlayerPrefs.DeleteKey(widthKey);
                if (hadHeight) PlayerPrefs.SetInt(heightKey, heightWas); else PlayerPrefs.DeleteKey(heightKey);
                ProjectHollywood.Config.RuntimePlayerSettings.Apply();
            };
        }

        // What the game is really rendering, read back from the engine as the clip starts: nothing here is what a test asked for.
        static string GraphicsReport()
        {
            var settings = ProjectHollywood.Config.RuntimePlayerSettings.Data;
            var pipeline = UnityEngine.Rendering.Universal.UniversalRenderPipeline.asset;
            var camera = Camera.main;
            var data = camera != null ? camera.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>() : null;
            string antialiasing = data == null ? "no main camera" : data.antialiasing == UnityEngine.Rendering.Universal.AntialiasingMode.TemporalAntiAliasing
                ? $"TAA sharpen={data.taaSettings.contrastAdaptiveSharpening:F2} mipBias={data.taaSettings.mipBias:F2}" : data.antialiasing.ToString();
            return $"settings preset={settings.preset} shadows={settings.shadows} aa={settings.antiAliasing} textureLimit={settings.textureLimit} renderScale={settings.renderScale:F2}\n" +
                $"saved resolution={ProjectHollywood.Config.RuntimePlayerSettings.SavedResolution}\n" +
                $"unity quality={QualitySettings.names[QualitySettings.GetQualityLevel()]} anisotropic={QualitySettings.anisotropicFiltering} mipLimit={QualitySettings.globalTextureMipmapLimit}\n" +
                $"game view={Screen.width}x{Screen.height} camera pixels={(camera != null ? camera.pixelWidth : -1)}x{(camera != null ? camera.pixelHeight : -1)}\n" +
                (pipeline == null ? "no pipeline\n" : $"pipeline renderScale={pipeline.renderScale:F2} upscaling={pipeline.upscalingFilter} shadowDistance={pipeline.shadowDistance:F0} cascades={pipeline.shadowCascadeCount} msaa={pipeline.msaaSampleCount} hdr={pipeline.supportsHDR}\n") +
                $"camera antialiasing={antialiasing}\ngraphics api={SystemInfo.graphicsDeviceType}\n";
        }

        // ---------------------------------------------------------------- set-up shared by the clips

        // Set-up hands the match and the local player back through this box (a coroutine cannot return them).
        sealed class Players { public MatchStateNetwork Match; public NetworkPlayerCharacter Me; }

        static IEnumerator HangoutStart(ushort port, Players into)
        {
            SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            var start = SessionController.Instance.StartLocalHostAsync("127.0.0.1", port, "DetroitNeighborhood", hangout: true);
            yield return Until(() => start.IsCompleted, "Hangout host did not start");
            Assert.IsTrue(start.Result.success, start.Result.errorMessage);
            yield return Until(() => MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned && NetworkPlayerCharacter.LocalPlayer, "Hangout scene did not load", NeighborhoodLoadSeconds);
            into.Match = MatchStateNetwork.Instance; into.Me = NetworkPlayerCharacter.LocalPlayer;
            yield return Until(() => into.Match.Phase.Value == MatchPhase.Playing, "the hangout never opened", 60);
        }

        static IEnumerator SoloStart(string scene, SoloRole role, ushort port, Players into)
        {
            SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
            var start = SessionController.Instance.StartSoloAsync(scene, role, SoloDifficulty.Normal, 4, port);
            yield return Until(() => start.IsCompleted, "Solo host did not start");
            Assert.IsTrue(start.Result.success, start.Result.errorMessage);
            if (scene == "DetroitNeighborhood") yield return UntilNeighborhoodLoaded();
            else yield return Until(() => MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned && NetworkPlayerCharacter.LocalPlayer, $"{scene} did not load", NeighborhoodLoadSeconds);
            into.Match = MatchStateNetwork.Instance; into.Me = NetworkPlayerCharacter.LocalPlayer;
            yield return Until(() => into.Match.Phase.Value == MatchPhase.Playing, "Solo match did not start on its own", 150);
        }

        // ---------------------------------------------------------------- clips

        // Clear ground for a car to roll ahead and back: nothing solid within 22 m in front or 12 m behind it.
        static bool OpenRoad(HangoutVehicle car)
        {
            Vector3 eye = car.transform.position + Vector3.up * .6f;
            return !Physics.SphereCast(eye, 1f, car.transform.forward, out _, 22f, ~0, QueryTriggerInteraction.Ignore)
                && !Physics.SphereCast(eye, 1f, -car.transform.forward, out _, 12f, ~0, QueryTriggerInteraction.Ignore);
        }

        // A simple wander: drive ahead, and when something is straight ahead, or the car has made no progress, back off and
        // turn away, then carry on.
        static IEnumerator DriveAround(NetworkPlayerCharacter driver, HangoutVehicle car, float seconds)
        {
            float until = Time.time + seconds; int mode = 0; float modeUntil = 0f, away = 1f;
            Vector3 lastSpot = car.transform.position; float lastCheck = Time.time;
            while (Time.time < until && car != null)
            {
                bool blocked = mode == 0 && Physics.SphereCast(car.transform.position + Vector3.up * .6f, .9f, car.transform.forward, out var hit, 9f, ~0, QueryTriggerInteraction.Ignore) && !hit.transform.IsChildOf(car.transform);
                bool wedged = Time.time - lastCheck > 3f && Vector3.Distance(car.transform.position, lastSpot) < .8f;
                if (Time.time - lastCheck > 3f) { lastSpot = car.transform.position; lastCheck = Time.time; }
                if (wedged && mode == 0) blocked = true;
                if (blocked) { mode = 1; modeUntil = Time.time + 1.1f; away = -away; }
                else if (mode == 1 && Time.time >= modeUntil) { mode = 2; modeUntil = Time.time + 1f; }
                else if (mode == 2 && Time.time >= modeUntil) mode = 0;
                float throttle = mode == 1 ? -.8f : mode == 2 ? .8f : 1f;
                float steer = mode == 1 ? -away : mode == 2 ? away : .25f * Mathf.Sin(Time.time * .8f);
                driver.SetDriveInputServer(DriveInput.Clean(throttle, steer, false));
                yield return null;
            }
        }

        // The player and the buddy trade shots with one gun for `seconds`: the player fires every frame (the gun's own rate
        // decides what gets through) and the buddy fires a short burst every `buddyBurstEvery` seconds.
        static IEnumerator Shootout(NetworkPlayerCharacter me, NetworkPlayerCharacter foe, HangoutGun gun, float seconds, float buddyBurstEvery)
        {
            me.SelectHangoutGunServer((int)gun);
            foe.SelectHangoutGunServer((int)gun);
            float until = Time.time + seconds, burstUntil = -1f, nextBurst = Time.time + .6f;
            while (Time.time < until)
            {
                Vector3 target = foe.transform.position + Vector3.up * 1.2f;
                Aim(me, Quaternion.LookRotation(target - me.transform.position).eulerAngles.y, 2f);
                me.PerformHangoutShotServer(target);
                if (Time.time >= nextBurst) { burstUntil = Time.time + .4f; nextBurst = Time.time + buddyBurstEvery; }
                if (Time.time < burstUntil) foe.PerformHangoutShotServer(me.transform.position + Vector3.up * 1.2f);
                yield return null;
            }
        }

        // Plays one match to its end (or the time limit) with `step` run every frame, then holds the results screen.
        static IEnumerator RecordMatch(string clip, MatchStateNetwork match, NetworkPlayerCharacter me, System.Action step, float maxSeconds,
            int width = FootageWidth, int height = FootageHeight, string folder = FootageFolder, System.Func<string> extraSummary = null)
        {
            var footage = new FootageRecorder(clip, width, height, 16, folder);
            try
            {
                yield return footage.Begin();
                float started = Time.time;
                while (match.Phase.Value == MatchPhase.Playing && Time.time - started < maxSeconds) { step(); yield return null; }
                footage.Summary(
                    $"clip={clip}\nseconds={Time.time - started:F1}\nphase={match.Phase.Value}\n" +
                    $"win={(match.Phase.Value == MatchPhase.Playing ? "none, time limit" : match.WinReason.Value.ToString())}\n" +
                    $"receipts={match.ReceiptsLeaked.Value}/{match.ReceiptsRequired.Value}\n" +
                    $"player={me.PlayerNameNet.Value} role={me.Role.Value} alive={me.IsAlive.Value} escaped={me.HasEscaped.Value}\n" +
                    (extraSummary != null ? extraSummary() : ""));
                yield return WaitGame(12f);
            }
            finally { footage.End(); }
        }

        // ---------------------------------------------------------------- recording

        // One clip: the Unity window maximized, the picture and the game's sound written to files, then muxed together.
        sealed class FootageRecorder
        {
            [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool ShowWindow(IntPtr window, int command);
            [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
            [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr window, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);
            const int ShowMaximized = 3, ShowRestored = 9;
            // While a clip records the editor stays on top: an editor window covered by another app stops repainting its Game view,
            // and the picture of the game stops with it (a 254 s match came out as 6 s of video that way).
            static readonly IntPtr TopMost = new IntPtr(-1), NotTopMost = new IntPtr(-2);
            const uint NoMoveNoSize = 0x0002 | 0x0001;

            readonly string _folder, _name, _picture, _audio, _final;
            readonly int _width, _height;
            IntPtr _window;
            EditorWindow _gameView;
            int _sizeWas = -1;
            FootageDriver _driver;

            readonly int _crf;

            // crf and folder default to the scripted clips' settings; the live recorder (FootageLive.cs) passes its own.
            public FootageRecorder(string name, int width = FootageWidth, int height = FootageHeight, int crf = 16, string folder = FootageFolder)
            {
                _name = name; _width = width; _height = height; _crf = crf;
                _folder = Path.GetFullPath(Path.Combine(Application.dataPath, "..", folder));
                _picture = Path.Combine(_folder, name + "_picture.mp4");
                _audio = Path.Combine(_folder, name + "_audio.wav");
                _final = Path.Combine(_folder, name + ".mp4");
            }

            public IEnumerator Begin()
            {
                Directory.CreateDirectory(_folder);
                foreach (var old in new[] { _picture, _audio, _final }) if (File.Exists(old)) File.Delete(old);
                Application.runInBackground = true;
                _window = Process.GetCurrentProcess().MainWindowHandle;
                if (_window != IntPtr.Zero) { ShowWindow(_window, ShowMaximized); SetForegroundWindow(_window); SetWindowPos(_window, TopMost, 0, 0, 0, 0, NoMoveNoSize); }
                var gameView = typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView");
                var window = EditorWindow.GetWindow(gameView); window.maximized = true; window.Focus();
                yield return WaitGame(1f);
                _gameView = window; _sizeWas = GameViewSize.Lock(window, _width, _height);
                yield return WaitGame(2f);   // let the layout settle at the new size before the first picture
                if (Screen.width * _height != Screen.height * _width)
                    Debug.LogWarning($"[Footage] {_name}: the Game view is {Screen.width}x{Screen.height}, not {_width}x{_height}: the clip is cropped and scaled");

                var go = new GameObject("Footage driver");
                Object.DontDestroyOnLoad(go);
                _driver = go.AddComponent<FootageDriver>();
                _driver.Begin(_picture, _audio, _width, _height, FootageFps, _crf);
                File.WriteAllText(Path.Combine(_folder, _name + "_graphics.txt"), GraphicsReport());
                Debug.Log($"[Footage] {_name}: recording to {_picture}. {GraphicsReport().Replace('\n', ' ')}");
            }

            public void Summary(string text)
            {
                Directory.CreateDirectory(_folder);
                File.WriteAllText(Path.Combine(_folder, _name + "_summary.txt"), text);
                Debug.Log($"[Footage] {_name}: {text.Replace('\n', ' ')}");
            }

            public void End()
            {
                if (_driver != null)
                {
                    _driver.Finish();
                    bool hasSound = _driver.HasSound;
                    Object.Destroy(_driver.gameObject); _driver = null;
                    Mux(hasSound);
                }
                if (_gameView != null && _sizeWas >= 0) GameViewSize.Select(_gameView, _sizeWas);
                if (_window != IntPtr.Zero) { SetWindowPos(_window, NotTopMost, 0, 0, 0, 0, NoMoveNoSize); ShowWindow(_window, ShowRestored); }
            }

            // The picture and the sound become one MP4 with the sound in it.
            void Mux(bool hasSound)
            {
                if (!File.Exists(_picture)) return;
                string inputs = $"-i \"{_picture}\"" + (hasSound ? $" -i \"{_audio}\"" : "");
                string maps = hasSound ? "-map 0:v -map 1:a -c:a aac -b:a 192k -shortest" : "-an";
                var mux = new ProcessStartInfo(ShowcaseEncoder.Ffmpeg, $"-hide_banner -loglevel warning -y {inputs} {maps} -c:v copy -movflags +faststart \"{_final}\"")
                { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true };
                using (var process = Process.Start(mux))
                {
                    string errors = process.StandardError.ReadToEnd();
                    process.WaitForExit();
                    if (process.ExitCode != 0) { Debug.LogWarning($"[Footage] {_name}: mux failed: {errors}"); return; }
                }
                File.Delete(_picture); File.Delete(_audio);
                Debug.Log($"[Footage] {_name}: wrote {_final} ({new FileInfo(_final).Length / 1048576.0:F1} MB, sound: {hasSound})");
            }
        }

        // Locks the Game view to a fixed size through the editor's own size list (there is no public API). Left to itself a
        // maximized Game view is whatever the monitor leaves, 1920x898 on this PC: the crop to 16:9 cut the HUD off at both edges.
        static class GameViewSize
        {
            const System.Reflection.BindingFlags Any = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;

            // Returns the size selected before, or -1 if the editor's internals have moved and nothing changed.
            public static int Lock(EditorWindow gameView, int width, int height)
            {
                try
                {
                    var editor = typeof(EditorWindow).Assembly;
                    var sizesType = editor.GetType("UnityEditor.GameViewSizes");
                    var sizes = typeof(ScriptableSingleton<>).MakeGenericType(sizesType).GetProperty("instance").GetValue(null);
                    var group = sizesType.GetProperty("currentGroup", Any).GetValue(sizes);
                    var groupType = group.GetType();
                    var get = groupType.GetMethod("GetGameViewSize", Any);
                    int count = (int)groupType.GetMethod("GetTotalCount", Any).Invoke(group, null), index = -1;
                    var kinds = editor.GetType("UnityEditor.GameViewSizeType");
                    object fixedSize = Enum.Parse(kinds, "FixedResolution");
                    for (int i = 0; i < count && index < 0; i++)
                    {
                        var size = get.Invoke(group, new object[] { i });
                        var type = size.GetType();
                        if ((int)type.GetProperty("width", Any).GetValue(size) == width && (int)type.GetProperty("height", Any).GetValue(size) == height
                            && Equals(type.GetProperty("sizeType", Any).GetValue(size), fixedSize)) index = i;
                    }
                    if (index < 0)
                    {
                        var custom = Activator.CreateInstance(editor.GetType("UnityEditor.GameViewSize"), fixedSize, width, height, $"Footage {height}p");
                        groupType.GetMethod("AddCustomSize", Any).Invoke(group, new[] { custom });
                        index = count;
                    }
                    int was = (int)gameView.GetType().GetProperty("selectedSizeIndex", Any).GetValue(gameView);
                    Select(gameView, index);
                    return was;
                }
                catch (Exception e) when (e is NullReferenceException || e is System.Reflection.TargetInvocationException || e is ArgumentException || e is MissingMethodException)
                {
                    Debug.LogWarning($"[Footage] could not lock the Game view to {width}x{height}: {e.Message}");
                    return -1;
                }
            }

            public static void Select(EditorWindow gameView, int index)
            {
                gameView.GetType().GetMethod("SizeSelectionCallback", Any).Invoke(gameView, new object[] { index, null });
                gameView.Repaint();
            }
        }

        // Runs while a clip is recorded. The Game view is read on the main thread (once per frame); a thread of its own writes
        // the newest picture to ffmpeg at 30 fps of real time, so a slow encoder never stalls the game. The game's mixed sound
        // is written to a WAV from the audio thread.
        sealed class FootageDriver : MonoBehaviour
        {
            readonly object _soundGate = new object(), _pictureGate = new object();
            BinaryWriter _wav;
            string _wavPath;
            int _samples, _channels = 2, _rate;
            Process _ffmpeg;
            Stream _pictures;
            Thread _writer;
            byte[] _latest;
            bool _hasLatest;
            RenderTexture _screen, _target;
            int _readbacksInFlight;
            int _width, _height, _fps;
            bool _running;
            int _captured, _written;
            double _captureMs;
            float _reportAt, _nextReference;
            string _referenceBase;
            int _references;
            const int MaxReferences = 5;

            public bool HasSound => _samples > 0;

            public void Begin(string picturePath, string audioPath, int width, int height, int fps, int crf = 16)
            {
                _width = width; _height = height; _fps = fps;
                var info = new ProcessStartInfo(ShowcaseEncoder.Ffmpeg,
                    $"-y -loglevel error -f rawvideo -pix_fmt rgba -s {width}x{height} -r {fps} -i - " +
                    // A master to trim and re-encode from, so light on compression. The RGB to YUV matrix is named outright: left to
                    // itself ffmpeg writes BT.601 and players read 720p and up as BT.709, which shifts the game's colours.
                    "-vf \"scale=out_color_matrix=bt709:out_range=tv,format=yuv420p\" -colorspace bt709 -color_primaries bt709 -color_trc bt709 " +
                    $"-c:v libx264 -preset veryfast -crf {crf} -movflags +faststart \"{Path.GetFullPath(picturePath)}\"")
                { UseShellExecute = false, RedirectStandardInput = true, CreateNoWindow = true };
                _ffmpeg = Process.Start(info);
                _pictures = _ffmpeg.StandardInput.BaseStream;

                _screen = new RenderTexture(Screen.width, Screen.height, 0, RenderTextureFormat.ARGB32);
                _target = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32);
                _latest = new byte[width * height * 4];

                // The game's own mix: this listener is the only enabled one (kept that way every frame), and the tap sits on it.
                gameObject.AddComponent<AudioListener>();
                _rate = AudioSettings.outputSampleRate;
                _wavPath = audioPath;
                _wav = new BinaryWriter(File.Create(audioPath));
                _wav.Write(new byte[44]);

                _referenceBase = Path.ChangeExtension(picturePath, null).Replace("_picture", "_reference");
                _nextReference = Time.realtimeSinceStartup + 30f;
                _running = true;
                _reportAt = Time.realtimeSinceStartup + 5f;
                _writer = new Thread(WritePictures) { IsBackground = true, Name = "Footage pictures" };
                _writer.Start();
                StartCoroutine(CapturePictures());
            }

            IEnumerator CapturePictures()
            {
                while (_running)
                {
                    yield return new WaitForEndOfFrame();
                    if (!_running) yield break;
                    double start = Time.realtimeSinceStartup;
                    // The Game view is copied on the GPU, cropped to 16:9 without stretching, and read back asynchronously
                    // (a synchronous read of the full view cost about 90 ms a frame and held the game to about 10 fps).
                    ScreenCapture.CaptureScreenshotIntoRenderTexture(_screen);
                    float source = _screen.width / (float)_screen.height, wanted = _width / (float)_height;
                    Vector2 scale = source > wanted ? new Vector2(wanted / source, 1f) : new Vector2(1f, source / wanted);
                    Graphics.Blit(_screen, _target, scale, (Vector2.one - scale) * .5f);
                    if (_readbacksInFlight < 3) { _readbacksInFlight++; AsyncGPUReadback.Request(_target, 0, TextureFormat.RGBA32, OnPicture); }
                    _captureMs += (Time.realtimeSinceStartup - start) * 1000.0;
                    // The odd lossless picture, to compare the clip's colour and sharpness against what the game put on screen.
                    if (_references < MaxReferences && Time.realtimeSinceStartup > _nextReference)
                    {
                        _nextReference += 60f;
                        ScreenCapture.CaptureScreenshot($"{_referenceBase}_{++_references}.png");
                    }
                    if (Time.realtimeSinceStartup > _reportAt)
                    {
                        _reportAt += 5f;
                        Debug.Log($"[Footage] game time {Time.time:F1} s, {_captured} pictures captured ({_captureMs / Mathf.Max(1, _captured):F1} ms each), {_written} written");
                    }
                }
            }

            void OnPicture(AsyncGPUReadbackRequest request)
            {
                _readbacksInFlight--;
                if (request.hasError) return;
                lock (_pictureGate) { request.GetData<byte>().CopyTo(_latest); _hasLatest = true; }
                _captured++;
            }

            // Writes the newest picture at each 1/fps tick. Falls behind rather than stalling: a late tick is written at once.
            void WritePictures()
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                var frame = new byte[_width * _height * 4];
                double next = 0, period = 1.0 / _fps;
                while (_running)
                {
                    double now = clock.Elapsed.TotalSeconds;
                    if (now < next) { Thread.Sleep(1); continue; }
                    lock (_pictureGate) { if (_hasLatest) Buffer.BlockCopy(_latest, 0, frame, 0, frame.Length); else Array.Clear(frame, 0, frame.Length); }
                    try { _pictures.Write(frame, 0, frame.Length); _written++; }
                    catch (IOException) { _running = false; break; }
                    next += period;
                    if (now - next > 1.0) next = now;   // a long stall restarts the timeline instead of writing a burst of copies
                }
            }

            public void Finish()
            {
                if (!_running && _ffmpeg == null) return;
                _running = false;
                if (_writer != null && !_writer.Join(60000)) Debug.LogWarning("[Footage] the picture writer did not stop");
                try { _pictures.Flush(); _pictures.Close(); } catch (IOException) { }
                if (!_ffmpeg.WaitForExit(180000)) _ffmpeg.Kill();
                _ffmpeg.Dispose(); _ffmpeg = null;
                lock (_soundGate)
                {
                    if (_wav == null) return;
                    _wav.Seek(0, SeekOrigin.Begin);
                    _wav.Write(System.Text.Encoding.ASCII.GetBytes("RIFF")); _wav.Write(36 + _samples * 2);
                    _wav.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt ")); _wav.Write(16); _wav.Write((short)1); _wav.Write((short)_channels);
                    _wav.Write(_rate); _wav.Write(_rate * _channels * 2); _wav.Write((short)(_channels * 2)); _wav.Write((short)16);
                    _wav.Write(System.Text.Encoding.ASCII.GetBytes("data")); _wav.Write(_samples * 2);
                    _wav.Dispose(); _wav = null;
                }
                if (_samples == 0) { try { File.Delete(_wavPath); } catch (IOException) { } }
                Debug.Log($"[Footage] {_captured} pictures captured, {_written} written ({_written / (double)_fps:F1} s of video)");
            }

            void LateUpdate()
            {
                foreach (var listener in FindObjectsByType<AudioListener>(FindObjectsSortMode.None)) listener.enabled = listener.gameObject == gameObject;
            }

            void OnAudioFilterRead(float[] data, int channels)
            {
                lock (_soundGate)
                {
                    if (_wav == null) return;
                    _channels = channels;
                    foreach (float sample in data) _wav.Write((short)(Mathf.Clamp(sample, -1f, 1f) * 32767));
                    _samples += data.Length;
                }
            }
        }
    }
}
#endif
