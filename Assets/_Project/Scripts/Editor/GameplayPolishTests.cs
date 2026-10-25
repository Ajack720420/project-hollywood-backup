#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using ProjectHollywood.UI;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ProjectHollywood.Editor.Tests
{
    // 2026-10-24 gameplay polish: the GAMEPLAY settings page, the full-screen map, the glow on what you can use, and
    // bloody footprints. Rules here; the whole thing in a real Detroit solo match below.
    public sealed class GameplayPolishRulesTests
    {
        [Test]
        public void CameraDistancesStepBackAndUpAndTheShoulderCanBeLeft()
        {
            Assert.AreEqual(CameraRigRules.Boom, CameraRigRules.BoomLength(0f, 0f, 0), 1e-5, "Close is the existing rig");
            Assert.Less(CameraRigRules.BoomLength(0f, 0f, 0), CameraRigRules.BoomLength(0f, 0f, 1));
            Assert.Less(CameraRigRules.BoomLength(0f, 0f, 1), CameraRigRules.BoomLength(0f, 0f, 2));
            Assert.Greater(CameraRigRules.PivotHeight(false, 2), CameraRigRules.PivotHeight(false, 0));
            Assert.Less(CameraRigRules.ShoulderFor(2), CameraRigRules.ShoulderFor(0), "further back sits nearer the middle");
            Assert.AreEqual(CameraRigRules.BoomLength(0f, 0f, 2), CameraRigRules.BoomLength(0f, 0f, 9), 1e-5, "out of range clamps");
            float open = CameraRigRules.ShoulderOffset;
            Assert.AreEqual(-1f, CameraRigRules.Shoulder(-1f, open, open, -1f), "rests over the left when asked");
            Assert.AreEqual(1f, CameraRigRules.Shoulder(-1f, open, .1f, -1f), "a wall on the left sends it right");
            Assert.AreEqual(1f, CameraRigRules.Shoulder(1f, open, open, 1f));
        }

        [Test]
        public void PreferencesSaveAndGoreOffWipesTheBlood()
        {
            var keys = new[] { GameplayPreferences.CameraDistanceKey, GameplayPreferences.ShoulderKey, GameplayPreferences.MinimapKey,
                GameplayPreferences.HighlightKey, BloodRules.GorePreference };
            var saved = keys.ToDictionary(k => k, k => PlayerPrefs.HasKey(k) ? PlayerPrefs.GetInt(k) : (int?)null);
            try
            {
                GameplayPreferences.CameraDistance = 2; GameplayPreferences.LeftShoulder = true;
                GameplayPreferences.Minimap = false; GameplayPreferences.InteractHighlight = false;
                GameplayPreferences.Reload();
                Assert.AreEqual(2, GameplayPreferences.CameraDistance);
                Assert.IsTrue(GameplayPreferences.LeftShoulder);
                Assert.AreEqual(-1f, GameplayPreferences.PreferredShoulder);
                Assert.IsFalse(GameplayPreferences.Minimap);
                Assert.IsFalse(GameplayPreferences.InteractHighlight);
                int generation = BloodDecals.Generation;
                GameplayPreferences.Gore = true;
                GameplayPreferences.Gore = false;
                Assert.AreEqual(0, PlayerPrefs.GetInt(BloodRules.GorePreference, 1));
                Assert.Greater(BloodDecals.Generation, generation, "switching blood off cleans up what's painted");
                foreach (var row in new[] { "CameraDistanceSetting", "CameraShoulderSetting", "GoreSetting", "MinimapSetting", "HighlightSetting", "InterfaceSizeSetting", "" })
                {
                    var (title, body) = PlayerMenuUI.GameplayHint(row);
                    Assert.IsNotEmpty(title, row); Assert.IsNotEmpty(body, row);
                }
            }
            finally
            {
                foreach (var entry in saved)
                    if (entry.Value.HasValue) PlayerPrefs.SetInt(entry.Key, entry.Value.Value); else PlayerPrefs.DeleteKey(entry.Key);
                GameplayPreferences.Reload();
            }
        }

        [Test]
        public void TheOutlineStandsOutTheSameOnEveryFace()
        {
            // A door leaf: 1.17 x 2.12 x 0.08 m, at scale 1. Every face moves out by the outline width.
            var scale = InteractionHighlight.HullScale(new Vector3(.585f, 1.06f, .04f), Vector3.one, InteractionHighlight.OutlineWidth);
            Assert.AreEqual(.585f * scale.x - .585f, InteractionHighlight.OutlineWidth, 1e-5);
            Assert.AreEqual(1.06f * scale.y - 1.06f, InteractionHighlight.OutlineWidth, 1e-5);
            Assert.AreEqual(.04f * scale.z - .04f, InteractionHighlight.OutlineWidth, 1e-5);
            // A unit cube scaled up in the scene: the width is in metres, not in mesh units.
            var scaled = InteractionHighlight.HullScale(new Vector3(.5f, .5f, .5f), new Vector3(2f, 4f, .1f), .02f);
            Assert.AreEqual(1f + .02f / 1f, scaled.x, 1e-5); Assert.AreEqual(1f + .02f / 2f, scaled.y, 1e-5);
            Assert.IsFalse(float.IsInfinity(InteractionHighlight.HullScale(Vector3.zero, Vector3.one, .02f).x), "a flat mesh stays finite");
        }

        [Test]
        public void DesktopInterfaceSizesGrowWithinReason()
        {
            Assert.AreEqual(3, TouchControlRules.DesktopInterfaceNames.Length);
            Assert.AreEqual(1f, TouchControlRules.DesktopInterfaceScale(0));
            Assert.Greater(TouchControlRules.DesktopInterfaceScale(1), 1f);
            Assert.Greater(TouchControlRules.DesktopInterfaceScale(2), TouchControlRules.DesktopInterfaceScale(1));
            Assert.LessOrEqual(TouchControlRules.DesktopInterfaceScale(2), 1.25f, "past this the corner panels meet");
            Assert.LessOrEqual(TouchControlRules.InterfaceScale(2), 1.15f, "phones keep their own limit");
        }

        [Test]
        public void FootprintsFadeOverTheirStepsAndTheAtlasHasFourPrints()
        {
            Assert.AreEqual(0, BloodRules.FootprintLevel(BloodRules.FootprintSteps), "fresh out of the pool: a full print");
            Assert.AreEqual(3, BloodRules.FootprintLevel(1), "the last one is a smudge");
            for (int s = BloodRules.FootprintSteps; s > 1; s--)
                Assert.LessOrEqual(BloodRules.FootprintLevel(s), BloodRules.FootprintLevel(s - 1));
            Assert.Less(BloodRules.StrideLength(1.4f), BloodRules.StrideLength(6f), "running strides are longer");
            Assert.IsTrue(BloodRules.StepsIn(.3f, .02f, 1f, true, 10f), "standing in a pool");
            Assert.IsFalse(BloodRules.StepsIn(.3f, .02f, 1f, true, BloodRules.WetSeconds + 1f), "a dried pool");
            Assert.IsFalse(BloodRules.StepsIn(.3f, .9f, 1f, true, 10f), "a pool on the floor below");
            Assert.IsFalse(BloodRules.StepsIn(.3f, 0f, .4f, false, 10f), "the edge of a small splatter");

            var atlas = BloodDecals.FootAtlas();
            Assert.AreEqual(256, atlas.width);
            float[] cover = new float[4];
            var pixels = atlas.GetPixels32();
            for (int level = 0; level < 4; level++)
            {
                int ox = level % 2 * 128, oy = level / 2 * 128;
                for (int y = 0; y < 128; y++) for (int x = 0; x < 128; x++) cover[level] += pixels[(oy + y) * 256 + ox + x].a / 255f;
            }
            Assert.Greater(cover[0], 1500f, "a full print covers a good part of its cell");
            for (int level = 1; level < 4; level++) Assert.Less(cover[level], cover[level - 1], "each print fainter than the last");
            Assert.Greater(cover[3], 50f, "but the last still shows");
        }
    }

    public sealed partial class ControllerMenuPlayTests
    {
        static string PolishFolder => Path.GetFullPath(Path.Combine(Application.dataPath, "../Recordings/GameplayPolish_2026-10-24"));

        [UnityTest, Timeout(900000)]
        public IEnumerator GameplayPageMapHighlightAndFootprintsInDetroit()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("Needs a graphics device.");
            var keys = new[] { GameplayPreferences.CameraDistanceKey, GameplayPreferences.ShoulderKey, GameplayPreferences.MinimapKey,
                GameplayPreferences.HighlightKey, BloodRules.GorePreference };
            var saved = keys.ToDictionary(k => k, k => PlayerPrefs.HasKey(k) ? PlayerPrefs.GetInt(k) : (int?)null);
            foreach (var key in keys) PlayerPrefs.DeleteKey(key);
            GameplayPreferences.Reload();
            bool hud = GameplayHudUI.IsGameplayHudVisible;
            GameplayHudUI.SetGameplayHudVisible(true);   // the glow goes with the HUD (F3), and an earlier test can leave it off
            var log = new System.Text.StringBuilder();
            try
            {
                SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
                var start = SessionController.Instance.StartSoloAsync("DetroitNeighborhood", SoloRole.Survivor, SoloDifficulty.Normal, 3, 18797);
                yield return Until(() => start.IsCompleted, "Solo host did not start");
                Assert.IsTrue(start.Result.success, start.Result.errorMessage);
                yield return UntilNeighborhoodLoaded();
                var match = MatchStateNetwork.Instance;
                yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Solo match did not start", 150);
                var local = NetworkPlayerCharacter.LocalPlayer;
                var diddy = Object.FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None).First(c => c.Role.Value == PlayerRole.Hunter);
                diddy.GetComponent<HunterBotController>().enabled = false;
                diddy.TeleportServer(FloorAt(new Vector3(60f, 0f, 60f)), 0f);
                Vector3 street = FloorAt(new Vector3(-1f, 0f, -6f));
                local.TeleportServer(street, 0f); yield return GameFrames(3);
                Aim(local, 0f, 6f);

                // ---- The GAMEPLAY page, from the pause menu.
                PlayerMenuUI.Instance.OpenPause(); yield return null;
                Click("GameplaySettingsButton"); yield return null;
                foreach (var row in new[] { "CameraDistanceSetting", "CameraShoulderSetting", "GoreSetting", "MinimapSetting", "HighlightSetting", "InterfaceSizeSetting" })
                    Assert.IsNotNull(GameObject.Find(row), row + " on the GAMEPLAY page");
                Assert.AreEqual("CAMERA DISTANCE", GameObject.Find("PlayerMenuPanel").GetComponentsInChildren<UnityEngine.UI.Text>().Select(t => t.text).FirstOrDefault(t => t == "CAMERA DISTANCE"),
                    "the hint explains the focused row");
                CaptureMenu("gameplay_page");
                GameObject.Find("CameraDistanceSetting").GetComponent<OptionStepper>().adjust(1);
                Assert.AreEqual(1, GameplayPreferences.CameraDistance);
                GameObject.Find("CameraDistanceSetting").GetComponent<OptionStepper>().adjust(-1);
                Assert.AreEqual(0, GameplayPreferences.CameraDistance);
                PlayerMenuUI.Instance.Close(); yield return GameSeconds(1f);

                // ---- Far really is further back than Close.
                float CameraFromHead() => Vector3.Distance(Camera.main.transform.position, local.transform.position + Vector3.up * 1.6f);
                float close = CameraFromHead();
                GameplayPreferences.CameraDistance = 2; yield return GameSeconds(1.5f);
                float far = CameraFromHead();
                log.AppendLine($"camera from the head: close {close:F2} m, far {far:F2} m");
                Assert.Greater(far, close + .8f, "Far pulls the camera well back");
                GameplayPreferences.CameraDistance = 0; yield return GameSeconds(1f);

                // ---- The map: M straight from the match, and the pause menu's MAP button.
                yield return Until(() => PlayerMenuUI.MapAvailable, "the minimap never took its snapshot", 20);
                PlayerMenuUI.Instance.OpenMap(); yield return null; yield return null;
                Assert.IsTrue(PlayerMenuUI.IsOpen);
                var mapImage = GameObject.Find("MapImage");
                Assert.IsNotNull(mapImage, "the map page shows the map");
                Assert.IsNotNull(mapImage.GetComponent<UnityEngine.UI.RawImage>().texture);
                var youOnMap = mapImage.transform.Find("You");
                Assert.IsTrue(youOnMap != null && youOnMap.gameObject.activeInHierarchy, "you're on it");
                int markers = mapImage.GetComponentsInChildren<UnityEngine.UI.Image>().Count(i => i.name == "Marker" && i.gameObject.activeInHierarchy);
                log.AppendLine($"map markers: {markers}");
                Assert.GreaterOrEqual(markers, 2, "at least the two payphones");
                CaptureMenu("map_page");
                PlayerMenuUI.Instance.SendMessage("Back"); yield return null;
                Assert.IsFalse(PlayerMenuUI.IsOpen, "Back from the map M opened returns to the match");
                PlayerMenuUI.Instance.OpenPause(); yield return null;
                Click("MapButton"); yield return null;
                Assert.IsNotNull(GameObject.Find("MapImage"));
                PlayerMenuUI.Instance.SendMessage("Back"); yield return null;
                Assert.IsNotNull(GameObject.Find("ResumeButton"), "Back from the pause menu's map returns to the pause menu");
                PlayerMenuUI.Instance.Close(); yield return null;

                // ---- The minimap switch hides the corner map, the snapshot stays for the full map.
                var minimapCanvas = MinimapHud.Active.GetComponentsInChildren<Canvas>(true).First(c => c.name == "Minimap canvas");
                yield return GameFrames(3);
                Assert.IsTrue(minimapCanvas.enabled);
                GameplayPreferences.Minimap = false; yield return GameFrames(3);
                Assert.IsFalse(minimapCanvas.enabled, "Minimap off hides the corner map");
                Assert.IsTrue(PlayerMenuUI.MapAvailable, "the full map still has its picture");
                GameplayPreferences.Minimap = true;

                // ---- The highlight: stand at a door and it glows; switched off, it doesn't.
                DoorInteractable glowing = null;
                yield return StandAtADoor(local, street, door => glowing = door);
                Assert.IsNotNull(glowing, "found a door to stand at");
                yield return GameSeconds(.4f);
                Assert.AreEqual(glowing, InteractionHighlight.Target, "the door the prompt is about glows");
                Assert.Greater(InteractionHighlight.PartCount, 0, "its leaf meshes are drawn");
                Assert.Greater(InteractionHighlight.Strength, .9f, "faded in");
                log.AppendLine($"highlight: {glowing.name}, {InteractionHighlight.PartCount} meshes, prompt '{local.CurrentInteractionPrompt}'");
                Directory.CreateDirectory(PolishFolder);
                yield return Shot("highlight_door");
                GameplayPreferences.InteractHighlight = false; yield return GameSeconds(.4f);
                Assert.IsNull(InteractionHighlight.Target, "switched off on the GAMEPLAY page");
                GameplayPreferences.InteractHighlight = true;

                // ---- Footprints: a pool under you, then walk out of it.
                local.TeleportServer(street, 0f); yield return GameFrames(4);
                BloodDecals.Clear(); yield return GameFrames(2);
                BloodDecals.Pool(local.transform.position + Vector3.up * .3f, 1f);
                yield return GameSeconds(2f);
                Assert.AreEqual(1, BloodDecals.CountOf(BloodDecals.Mark.Pool), "the pool is down");
                local.IsBot.Value = true;
                float walkUntil = Time.time + 4f;
                while (Time.time < walkUntil) { local.SetBotInputServer(Vector2.up, 0f, false); yield return null; }
                local.SetBotInputServer(Vector2.zero, 0f, false);
                int prints = BloodDecals.CountOf(BloodDecals.Mark.Footprint);
                log.AppendLine($"footprints after walking {Vector3.Distance(street, local.transform.position):F1} m out of the pool: {prints}");
                Assert.GreaterOrEqual(prints, 4, "walking out of the pool leaves bloody prints");
                Assert.LessOrEqual(prints, BloodRules.FootprintSteps, "and they run out");
                Assert.AreEqual(0, local.GetComponent<BloodPresenter>().BloodySteps, "the soles are dry by now");
                Aim(local, 180f, 35f); yield return GameSeconds(1.2f);
                yield return Shot("footprints");
                local.IsBot.Value = false;

                // ---- Blood off: no new prints.
                GameplayPreferences.Gore = false;
                Assert.AreEqual(0, BloodDecals.Count, "switching blood off cleans up");
                GameplayPreferences.Gore = true;

                // ---- Photo mode: from the pause menu, HUD gone, the camera flies, a photo is taken, Back returns to the menu.
                string photos = Path.Combine(PolishFolder, "photos"), oldFolder = PhotoMode.Folder;
                PhotoMode.Folder = photos;
                try
                {
                    PlayerMenuUI.Instance.OpenPause(); yield return null;
                    Click("PhotoModeButton"); yield return GameFrames(3);
                    Assert.IsTrue(PhotoMode.Active, "photo mode is on");
                    Assert.IsFalse(PlayerMenuUI.IsOpen);
                    var hudCanvas = GameObject.Find("PhotoModeCanvas");
                    Assert.IsNotNull(hudCanvas, "the photo bar shows");
                    Assert.IsFalse(Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None).Any(c => c.isRootCanvas && c.enabled && c.name != "PhotoModeCanvas" &&
                        c.renderMode == RenderMode.ScreenSpaceOverlay), "every other screen canvas is hidden");
                    Vector3 before = Camera.main.transform.position;
                    yield return Send(new UnityEngine.InputSystem.LowLevel.GamepadState { leftStick = Vector2.up });
                    yield return new WaitForSecondsRealtime(.6f);
                    yield return Send(new UnityEngine.InputSystem.LowLevel.GamepadState());
                    float flown = Vector3.Distance(before, Camera.main.transform.position);
                    log.AppendLine($"photo mode: camera flew {flown:F2} m");
                    Assert.Greater(flown, .3f, "the left stick flies the camera");
                    yield return Tap(UnityEngine.InputSystem.LowLevel.GamepadButton.South);
                    yield return GameFrames(4);
                    Assert.IsNotNull(PhotoMode.LastSaved, "a photo was taken");
                    float wait = Time.realtimeSinceStartup + 3f;
                    while (!File.Exists(PhotoMode.LastSaved) && Time.realtimeSinceStartup < wait) yield return null;
                    log.AppendLine($"photo: {PhotoMode.LastSaved} written={File.Exists(PhotoMode.LastSaved)}");
                    Assert.IsTrue(File.Exists(PhotoMode.LastSaved), "the photo is on disk");
                    Assert.Greater(new FileInfo(PhotoMode.LastSaved).Length, 50000, "and it's a real picture, not a blank");
                    yield return Tap(UnityEngine.InputSystem.LowLevel.GamepadButton.East);
                    yield return GameFrames(2);
                    Assert.IsFalse(PhotoMode.Active);
                    Assert.IsNotNull(GameObject.Find("ResumeButton"), "Back from photo mode returns to the pause menu");
                    PlayerMenuUI.Instance.Close(); yield return GameFrames(3);
                    Assert.IsTrue(MinimapHud.Active.GetComponentsInChildren<Canvas>(true).First(c => c.name == "Minimap canvas").enabled, "the HUD comes back");
                }
                finally { PhotoMode.Folder = oldFolder; if (PhotoMode.Active) PhotoMode.Instance.Exit(false); }
            }
            finally
            {
                Directory.CreateDirectory(PolishFolder);
                File.WriteAllText(Path.Combine(PolishFolder, "play.txt"), log.ToString());
                GameplayHudUI.SetGameplayHudVisible(hud);
                foreach (var entry in saved)
                    if (entry.Value.HasValue) PlayerPrefs.SetInt(entry.Key, entry.Value.Value); else PlayerPrefs.DeleteKey(entry.Key);
                GameplayPreferences.Reload();
            }
        }

        // Opt in: what the polish looks like. HUD at each interface size (with a door prompt and its glow), the camera
        // distances, the new pause menu, the GAMEPLAY page, the map, and bloody footprints from above. Written to
        // Recordings/GameplayPolish_2026-10-24 (the menus to Porting/ControllerMenus/Captures).
        [UnityTest, Explicit, Timeout(900000)]
        public IEnumerator GameplayPolishReviewShots()
        {
            System.Environment.SetEnvironmentVariable("AAA_REVIEW_FOLDER", "GameplayPolish_2026-10-24");
            int size = UiScale.Setting;
            var keys = new[] { GameplayPreferences.CameraDistanceKey, GameplayPreferences.ShoulderKey, GameplayPreferences.MinimapKey,
                GameplayPreferences.HighlightKey, BloodRules.GorePreference };
            var saved = keys.ToDictionary(k => k, k => PlayerPrefs.HasKey(k) ? PlayerPrefs.GetInt(k) : (int?)null);
            foreach (var key in keys) PlayerPrefs.DeleteKey(key);
            GameplayPreferences.Reload();
            bool hud = GameplayHudUI.IsGameplayHudVisible;
            GameplayHudUI.SetGameplayHudVisible(true);
            try
            {
                SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
                var start = SessionController.Instance.StartSoloAsync("DetroitNeighborhood", SoloRole.Survivor, SoloDifficulty.Normal, 3, 18799);
                yield return Until(() => start.IsCompleted, "Solo host did not start");
                Assert.IsTrue(start.Result.success, start.Result.errorMessage);
                yield return UntilNeighborhoodLoaded();
                var match = MatchStateNetwork.Instance;
                yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Solo match did not start", 150);
                var local = NetworkPlayerCharacter.LocalPlayer;
                var diddy = Object.FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None).First(c => c.Role.Value == PlayerRole.Hunter);
                diddy.GetComponent<HunterBotController>().enabled = false;
                diddy.TeleportServer(FloorAt(new Vector3(60f, 0f, 60f)), 0f);
                Vector3 street = FloorAt(new Vector3(-1f, 0f, -6f));
                local.TeleportServer(street, 0f); yield return GameFrames(3);
                yield return GameSeconds(3f); // the intro card clears

                DoorInteractable door = null;
                yield return StandAtADoor(local, street, d => door = d, "Bedroom door");   // a solid leaf (the front doors are mostly glass)
                Assert.IsNotNull(door, "a door to stand at");
                for (int s = 0; s < UiScale.Names.Length; s++)
                {
                    UiScale.Setting = s; yield return GameSeconds(1f);
                    yield return Shot($"hud_size_{s}_{UiScale.Names[s].Replace(' ', '_')}");
                }
                UiScale.Setting = 0; yield return GameFrames(2);
                // The glow up close, from just behind the player's shoulder.
                var cam = Camera.main.transform;
                yield return Shot("highlight_closeup", cam.position + cam.forward * 1.2f, cam.rotation);

                local.TeleportServer(street, 0f); yield return GameFrames(3);
                for (int d = 0; d < CameraRigRules.DistanceNames.Length; d++)
                {
                    GameplayPreferences.CameraDistance = d; Aim(local, 0f, 8f); yield return GameSeconds(1.5f);
                    yield return Shot($"camera_{d}_{CameraRigRules.DistanceNames[d]}");
                }
                GameplayPreferences.CameraDistance = 0;
                GameplayPreferences.LeftShoulder = true; Aim(local, 0f, 8f); yield return GameSeconds(1.5f);
                yield return Shot("camera_left_shoulder");
                GameplayPreferences.LeftShoulder = false;

                PlayerMenuUI.Instance.OpenPause(); yield return null;
                CaptureMenu("polish_pause_menu");
                Click("GameplaySettingsButton"); yield return null;
                CaptureMenu("polish_gameplay_page");
                PlayerMenuUI.Instance.Close(); yield return null;
                yield return Until(() => PlayerMenuUI.MapAvailable, "no map snapshot", 20);
                foreach (int s in new[] { 0, 2 })
                {
                    UiScale.Setting = s; yield return null;
                    PlayerMenuUI.Instance.OpenMap(); yield return null; yield return null;
                    CaptureMenu($"polish_map_size_{s}");
                    PlayerMenuUI.Instance.Close(); yield return null;
                }
                UiScale.Setting = 0;

                // Photo mode: the plain view, then Noir with strong depth of field.
                local.TeleportServer(street, 0f); yield return GameFrames(3); Aim(local, 200f, 4f); yield return GameSeconds(1f);
                PlayerMenuUI.Instance.OpenPause(); yield return null;
                Click("PhotoModeButton"); yield return GameFrames(3);
                yield return Send(new UnityEngine.InputSystem.LowLevel.GamepadState { leftStick = new Vector2(.4f, -1f) });
                yield return new WaitForSecondsRealtime(.5f);
                yield return Send(new UnityEngine.InputSystem.LowLevel.GamepadState());
                yield return Shot("photo_mode_plain");
                yield return Tap(UnityEngine.InputSystem.LowLevel.GamepadButton.DpadRight);   // Noir
                yield return Tap(UnityEngine.InputSystem.LowLevel.GamepadButton.North);       // depth Soft -> Strong
                yield return GameFrames(3);
                yield return Shot("photo_mode_noir");
                PhotoMode.Instance.Exit(false); yield return GameFrames(2);

                // Bloody footprints: a pool, a walk out of it, and a look back down the trail.
                local.TeleportServer(street, 0f); yield return GameFrames(4);
                BloodDecals.Clear(); yield return GameFrames(2);
                BloodDecals.Pool(local.transform.position + Vector3.up * .3f, 1f);
                yield return GameSeconds(5f);
                local.IsBot.Value = true;
                float walkUntil = Time.time + 2.2f;
                while (Time.time < walkUntil) { local.SetBotInputServer(Vector2.up, 0f, false); yield return null; }
                local.SetBotInputServer(Vector2.zero, 0f, false);
                local.IsBot.Value = false;
                Vector3 trail = local.transform.position - street; trail.y = 0f;
                Vector3 mid = street + trail.normalized * 5f, eye = mid + new Vector3(2.4f, 4.2f, -2.2f);
                yield return Shot("footprints_from_above", eye, Quaternion.LookRotation(mid - eye));
                Aim(local, 180f, 30f); yield return GameSeconds(1.2f);
                yield return Shot("footprints_player_view");
                Debug.Log($"[Polish] footprints {BloodDecals.CountOf(BloodDecals.Mark.Footprint)}");
            }
            finally
            {
                UiScale.Setting = size;
                GameplayHudUI.SetGameplayHudVisible(hud);
                foreach (var entry in saved)
                    if (entry.Value.HasValue) PlayerPrefs.SetInt(entry.Key, entry.Value.Value); else PlayerPrefs.DeleteKey(entry.Key);
                GameplayPreferences.Reload();
                System.Environment.SetEnvironmentVariable("AAA_REVIEW_FOLDER", null);
            }
        }

        // Opt in: what a house door the prompt is about is made of, closed and open, with shots from in front of it.
        [UnityTest, Explicit, Timeout(900000)]
        public IEnumerator DoorLeafProbe()
        {
            System.Environment.SetEnvironmentVariable("AAA_REVIEW_FOLDER", "GameplayPolish_2026-10-24");
            bool hud = GameplayHudUI.IsGameplayHudVisible;
            GameplayHudUI.SetGameplayHudVisible(true);
            var report = new System.Text.StringBuilder();
            try
            {
                SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
                var start = SessionController.Instance.StartSoloAsync("DetroitNeighborhood", SoloRole.Survivor, SoloDifficulty.Normal, 3, 18801);
                yield return Until(() => start.IsCompleted, "Solo host did not start");
                Assert.IsTrue(start.Result.success, start.Result.errorMessage);
                yield return UntilNeighborhoodLoaded();
                var match = MatchStateNetwork.Instance;
                yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Solo match did not start", 150);
                var local = NetworkPlayerCharacter.LocalPlayer;
                var diddy = Object.FindObjectsByType<NetworkPlayerCharacter>(FindObjectsSortMode.None).First(c => c.Role.Value == PlayerRole.Hunter);
                diddy.GetComponent<HunterBotController>().enabled = false;
                diddy.TeleportServer(FloorAt(new Vector3(60f, 0f, 60f)), 0f);
                Vector3 street = FloorAt(new Vector3(-1f, 0f, -6f));
                int doors = 0;
                foreach (var door in Object.FindObjectsByType<DoorInteractable>(FindObjectsSortMode.None)
                             .Where(d => MapLandmarks.InStreetBlock(d.transform.position)).OrderBy(d => Vector3.Distance(d.transform.position, street)).Take(6))
                {
                    string Path(Transform t) { var s = t.name; while (t.parent != null) { t = t.parent; s = t.name + "/" + s; } return s; }
                    report.AppendLine($"door {Path(door.transform)} open={door.IsOpen.Value} hinge={(door.hingePivot ? Path(door.hingePivot) : "none")} " +
                        $"hingeRot={(door.hingePivot ? door.hingePivot.localEulerAngles.ToString("F0") : "-")} at {door.transform.position:F1}");
                    foreach (var r in (door.hingePivot ? door.hingePivot : door.transform).GetComponentsInChildren<Renderer>(true))
                        report.AppendLine($"   renderer {r.name} enabled={r.enabled} active={r.gameObject.activeInHierarchy} static={r.isPartOfStaticBatch} visible={r.isVisible} " +
                            $"bounds c={r.bounds.center:F2} s={r.bounds.size:F2} mats={string.Join(",", r.sharedMaterials.Select(m => m ? m.name + "(" + m.shader.name + ")" : "null"))} " +
                            $"mesh={(r.TryGetComponent<MeshFilter>(out var f) && f.sharedMesh ? f.sharedMesh.name + " v" + f.sharedMesh.vertexCount : "none")}");
                    foreach (var c in door.GetComponentsInChildren<Collider>(true)) report.AppendLine($"   collider {c.name} {c.GetType().Name} enabled={c.enabled} bounds c={c.bounds.center:F2} s={c.bounds.size:F2}");
                    if (doors++ == 0)
                    {
                        Vector3 normal = door.TraversalNormal; normal.y = 0; normal.Normalize();
                        Vector3 leaf = door.hingePivot ? door.hingePivot.position + door.hingePivot.right * .45f + Vector3.up * 1.1f : door.transform.position + Vector3.up;
                        foreach (float side in new[] { 1f, -1f })
                        {
                            Vector3 eye = leaf + normal * side * 2.6f + Vector3.up * .2f;
                            yield return Shot($"door_probe_side{(side > 0 ? "A" : "B")}_{(door.IsOpen.Value ? "open" : "closed")}", eye, Quaternion.LookRotation(leaf - eye));
                        }
                    }
                }
                Directory.CreateDirectory(PolishFolder);
                File.WriteAllText(System.IO.Path.Combine(PolishFolder, "door_probe.txt"), report.ToString());
            }
            finally
            {
                GameplayHudUI.SetGameplayHudVisible(hud);
                System.Environment.SetEnvironmentVariable("AAA_REVIEW_FOLDER", null);
            }
        }

        // Puts the local player in front of a house door on the block, facing it, close enough that the prompt is about it.
        private static IEnumerator StandAtADoor(NetworkPlayerCharacter local, Vector3 near, System.Action<DoorInteractable> found, string prefer = null)
        {
            foreach (var door in Object.FindObjectsByType<DoorInteractable>(FindObjectsSortMode.None)
                         .Where(d => d.hingePivot != null && MapLandmarks.InStreetBlock(d.transform.position))
                         .OrderBy(d => prefer != null && d.name.Contains(prefer) ? 0 : 1).ThenBy(d => Vector3.Distance(d.transform.position, near)).Take(12))
            {
                foreach (float side in new[] { 1f, -1f })
                {
                    Vector3 normal = door.TraversalNormal; normal.y = 0f; normal.Normalize();
                    Vector3 leafMiddle = door.hingePivot.position + door.hingePivot.right * .45f;
                    if (!NavMesh.SamplePosition(leafMiddle + normal * side * 1.1f, out var hit, .6f, NavMesh.AllAreas)) continue;
                    float yaw = Mathf.Atan2(-normal.x * side, -normal.z * side) * Mathf.Rad2Deg;
                    local.TeleportServer(hit.position + Vector3.up * .05f, yaw);
                    yield return GameFrames(6);
                    if (local.CurrentInteractableTarget == door) { Aim(local, yaw, 10f); found(door); yield break; }
                }
            }
        }

        private static void Click(string name)
        {
            var go = GameObject.Find(name);
            Assert.IsNotNull(go, name + " is on the page");
            go.GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
        }
    }
}
#endif
