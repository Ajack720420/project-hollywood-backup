#if UNITY_EDITOR
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Motion;
using ProjectHollywood.Player;
using ProjectHollywood.Progression;
using ProjectHollywood.UI;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace ProjectHollywood.Editor.Tests
{
    public sealed class SurvivorSelectionTests
    {
        [SetUp] public void ParkOwnCharacters() => OwnCharacterGuard.Park();
        [TearDown] public void RestoreOwnCharacters() => OwnCharacterGuard.Restore();

        [Test]
        public void PreviewRosterUsesTheRealModelsAndRetargetedAnimationPacks()
        {
            var prefab = GameConfig.Instance.survivorPreviewPrefab;
            Assert.IsNotNull(prefab);
            Assert.IsNull(prefab.GetComponent<NetworkPlayerCharacter>(), "a preview never spawns a network player");
            var looks = prefab.GetComponent<SurvivorLooks>(); Assert.IsNotNull(looks);
            CollectionAssert.AreEqual(SurvivorCharacters.Keys, looks.looks.Select(item => item.key));
            foreach (string key in SurvivorCharacters.Keys)
            {
                var look = looks.looks.Single(item => item.key == key);
                Assert.IsNotEmpty(look.lod0); Assert.IsNotEmpty(look.lod1);
                var pack = MotionPack.Load(look.pack); Assert.IsNotNull(pack, key);
                Assert.IsNotNull(pack.Get("idle"), key); Assert.IsNotNull(pack.Get("walk_f"), key);
                Assert.IsNotNull(MotionRigBinding.Bind(prefab, pack), key);
            }
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator DedicatedSelectionSupportsPagingPreviewCancelAndConfirmation()
        {
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/Bootstrap.unity");
            yield return new EnterPlayMode();
            float deadline = Time.realtimeSinceStartup + 60;
            while (GameObject.Find("SoloCharacterBtn") == null && GameObject.Find("Nav_PLAY SOLO") == null && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.IsNotNull(GameObject.Find("Nav_PLAY SOLO"));
            bool hadPick = PlayerPrefs.HasKey(SurvivorCharacters.PreferenceKey);
            int saved = SurvivorCharacters.Preferred;
            bool hadMotion = PlayerPrefs.HasKey("ph.survivor.preview.still");
            int savedMotion = PlayerPrefs.GetInt("ph.survivor.preview.still", 0);
            Gamepad pad = null;
            var originalInput = InputSystem.settings;
            var reviewInput = Object.Instantiate(originalInput);
            reviewInput.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            reviewInput.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            InputSystem.settings = reviewInput;
            PlayerMenuUI.AllowUnfocusedReviewInput = true;
            try
            {
                PlayerProgress.UseStore(new MemoryProgressStore()); SurvivorCharacters.Preferred = 0;
                PlayerPrefs.SetInt("ph.survivor.preview.still", 0);
                GameObject.Find("Nav_PLAY SOLO").GetComponent<Button>().onClick.Invoke(); yield return null;
                Click("SoloCharacterBtn");
                yield return null; yield return null;
                var picker = SurvivorSelectionUI.Instance; Assert.IsNotNull(picker);
                Assert.IsTrue(picker.Stage.Ready);
                Assert.IsTrue(PlayerMenuUI.BlocksGameplay);
                Assert.AreEqual(0, picker.PreviewIndex);
                Assert.AreEqual(SurvivorCharacters.Count, picker.Stage.Looks.Count);
                yield return new WaitForSecondsRealtime(1);
                Capture("01_retail_spotlight");
                var head = picker.Stage.Looks.HeadBone;
                Vector3 view = picker.Stage.PreviewCamera.WorldToViewportPoint(head.position);
                Assert.That(view.x, Is.InRange(.45f, .85f), "the model is clear of the left identity panel");
                Assert.That(view.y, Is.InRange(.5f, .98f), "the head stays in frame");
                var feet = picker.Stage.PreviewCamera.WorldToViewportPoint(picker.Stage.Looks.transform.position);
                Assert.Greater(feet.y, .285f, "feet are above the portrait rail");
                var hand = picker.Stage.Looks.bones.First(b => b != null && b.name == "hand_r");
                Vector3 handBefore = hand.position;
                // The most it moves in a second and a half: the idle breathes slowly, and two instants .6 s apart can fall on a still moment.
                float handMoved = 0f;
                for (float end = Time.realtimeSinceStartup + 1.5f; Time.realtimeSinceStartup < end;) { yield return null; handMoved = Mathf.Max(handMoved, Vector3.Distance(handBefore, hand.position)); }
                Assert.Greater(handMoved, .001f, "the preview is live animated 3D");

                picker.Preview(2); yield return null;
                Assert.AreEqual(2, picker.PreviewIndex); Assert.AreEqual(0, SurvivorCharacters.Preferred);
                Assert.AreEqual("IceSpice", picker.Stage.Looks.Active.key);
                Assert.IsTrue(GameObject.Find("LockInSurvivorButton").GetComponent<Button>().interactable);
                picker.Preview(SurvivorCharacters.Count - 1); yield return null;
                Assert.AreEqual("Maya_Brooks", picker.Stage.Looks.Active.key);
                yield return new WaitForSecondsRealtime(.4f);
                Capture("04_maya_spotlight");
                var lastCard = GameObject.Find("SurvivorCard_" + (SurvivorCharacters.Count - 1));
                Assert.IsNotNull(lastCard, "last roster page is visible");
                var navigation = lastCard.GetComponent<Button>().navigation;
                Assert.AreEqual(Navigation.Mode.Explicit, navigation.mode, "later pages support controller navigation");
                Assert.IsNotNull(navigation.selectOnLeft, "the last card can navigate to its neighbor");
                Assert.IsTrue(navigation.selectOnLeft.gameObject.activeInHierarchy);
                Assert.AreEqual(0, SurvivorCharacters.Preferred, "paging does not save the preview");
                picker.Preview(1); yield return new WaitForSecondsRealtime(1);
                Capture("03_nia_spotlight");
                Assert.AreEqual(0, SurvivorCharacters.Preferred, "browsing never saves");
                picker.Cancel(); yield return null; yield return null;
                Assert.IsFalse(SurvivorSelectionUI.IsOpen);
                Assert.AreEqual(0, SurvivorCharacters.Preferred, "Back preserves the saved choice");
                Assert.IsTrue(GameObject.Find("MenuPage").activeSelf, "Back returns to solo setup");
                Assert.AreEqual("SoloCharacterBtn", EventSystem.current.currentSelectedGameObject.name);

                Click("SoloCharacterBtn"); yield return null;
                picker = SurvivorSelectionUI.Instance;
                picker.Preview(1); picker.Stage.Still = true; yield return null;
                var bone = picker.Stage.Looks.bones.First(b => b != null && b.name == "hand_r");
                Quaternion before = bone.localRotation;
                yield return new WaitForSecondsRealtime(.25f);
                Assert.Less(Quaternion.Angle(before, bone.localRotation), .01f, "motion off holds a stable pose");
                picker.Confirm();
                Assert.AreEqual(1, SurvivorCharacters.Preferred);
                yield return new WaitForSecondsRealtime(.3f);
                Assert.IsFalse(SurvivorSelectionUI.IsOpen);
                StringAssert.Contains("Nia Long", GameObject.Find("SoloCharacterBtn").transform.parent.GetComponentsInChildren<Text>().First(t => t.text.StartsWith("As a guest:") || t.text.StartsWith("Survivor:")).text);

                // Controller shoulder browsing follows the roster; B dismisses only the picker.
                Click("SoloCharacterBtn"); yield return null;
                pad = InputSystem.AddDevice<Gamepad>(); pad.MakeCurrent();
                yield return Send(pad, new GamepadState().WithButton(GamepadButton.RightShoulder));
                yield return Send(pad, new GamepadState());
                Assert.AreEqual(2, SurvivorSelectionUI.Instance.PreviewIndex);
                Assert.AreEqual(1, SurvivorCharacters.Preferred);
                yield return Send(pad, new GamepadState().WithButton(GamepadButton.East));
                yield return Send(pad, new GamepadState());
                Assert.IsFalse(SurvivorSelectionUI.IsOpen);
                Assert.IsTrue(GameObject.Find("MenuPage").activeSelf, "one B press must not close the originating page too");
            }
            finally
            {
                SurvivorSelectionUI.Instance?.Cancel();
                if (pad != null) InputSystem.RemoveDevice(pad);
                InputSystem.settings = originalInput; Object.Destroy(reviewInput);
                PlayerProgress.UseStore(null);
                if (hadPick) SurvivorCharacters.Preferred = saved; else PlayerPrefs.DeleteKey(SurvivorCharacters.PreferenceKey);
                if (hadMotion) PlayerPrefs.SetInt("ph.survivor.preview.still", savedMotion); else PlayerPrefs.DeleteKey("ph.survivor.preview.still");
                PlayerPrefs.Save(); PlayerMenuUI.AllowUnfocusedReviewInput = false;
            }
            yield return new ExitPlayMode();
        }

        private static IEnumerator Send(Gamepad pad, GamepadState state)
        {
            InputSystem.QueueStateEvent(pad, state);
            int frame = Time.frameCount + 3;
            while (Time.frameCount < frame) yield return null;
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator PolishKeepsFocusFramingMotionAndModalLifetimeConsistent()
        {
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/Bootstrap.unity");
            yield return new EnterPlayMode();
            float deadline = Time.realtimeSinceStartup + 60;
            while (GameObject.Find("Nav_PLAY SOLO") == null && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.IsNotNull(GameObject.Find("Nav_PLAY SOLO"));
            int savedPick = SurvivorCharacters.Preferred;
            bool hadPick = PlayerPrefs.HasKey(SurvivorCharacters.PreferenceKey);
            bool hadMotion = PlayerPrefs.HasKey("ph.survivor.preview.still");
            int savedMotion = PlayerPrefs.GetInt("ph.survivor.preview.still", 0);
            var config = GameConfig.Instance; var savedPrefab = config.survivorPreviewPrefab;
            PlayerMenuUI.AllowUnfocusedReviewInput = true;
            try
            {
                var store = new MemoryProgressStore();
                store.Save(new PlayerStatsData { matchesPlayed = 3 });
                PlayerProgress.UseStore(store); SurvivorCharacters.Preferred = 0;
                // Catch-up unlocks fire while stats first load. The picker must not refresh its as-yet-unbuilt controls.
                SurvivorSelectionUI.Open();
                var picker = SurvivorSelectionUI.Instance;
                Assert.IsNotNull(picker); Assert.IsTrue(picker.Stage.Ready);
                Assert.IsTrue(PlayerProgress.IsSurvivorUnlocked(2));
                yield return new WaitForSecondsRealtime(1);
                var card = GameObject.Find("SurvivorCard_0");
                Assert.AreEqual(HollywoodUiTheme.Gold, card.transform.Find("FocusTop").GetComponent<Image>().color, "focus must remain visible over the portrait");
                picker.Stage.Orbit(35); yield return Frames(2);
                var turntable = picker.Stage.Looks.transform.parent;
                Quaternion turned = turntable.localRotation;
                picker.Preview(0); yield return Frames(2);
                Assert.Less(Quaternion.Angle(turned, turntable.localRotation), .01f, "reselecting the current card preserves the inspected view");
                picker.Stage.Orbit(float.NaN); picker.Stage.Zoom(float.PositiveInfinity); yield return Frames(2);
                Assert.Less(Quaternion.Angle(turned, turntable.localRotation), .01f);

                var orbit = GameObject.Find("SurvivorOrbitArea").GetComponent<SurvivorSelectionOrbit>();
                var first = new PointerEventData(EventSystem.current) { pointerId = 7, button = PointerEventData.InputButton.Left, delta = new Vector2(Screen.width * .1f, 0) };
                var second = new PointerEventData(EventSystem.current) { pointerId = 8, button = PointerEventData.InputButton.Left, delta = new Vector2(Screen.width * .1f, 0) };
                orbit.OnBeginDrag(first); orbit.OnDrag(first); yield return Frames(2);
                Quaternion dragged = turntable.localRotation; Assert.Greater(Quaternion.Angle(turned, dragged), 10);
                orbit.OnBeginDrag(second); orbit.OnDrag(second); yield return Frames(2);
                Assert.Less(Quaternion.Angle(dragged, turntable.localRotation), .01f, "a second touch must not steal an ongoing rotation");
                orbit.OnEndDrag(first); orbit.OnBeginDrag(second); orbit.OnDrag(second); orbit.OnEndDrag(second);
                yield return Frames(2); Assert.Greater(Quaternion.Angle(dragged, turntable.localRotation), 10);
                picker.Stage.ResetView(); picker.Stage.Zoom(100); yield return Frames(2);
                var head = picker.Stage.PreviewCamera.WorldToViewportPoint(picker.Stage.Looks.HeadBone.position);
                var feet = picker.Stage.PreviewCamera.WorldToViewportPoint(picker.Stage.Looks.transform.position);
                Assert.Less(head.y, .925f, "maximum zoom leaves the head below the header");
                Assert.Greater(feet.y, .33f, "maximum zoom leaves feet above the controls");
                picker.Stage.ResetView(); Capture("04_polished_focus");
                Capture("05_wide_layout", 2560, 1080); Capture("06_portrait_layout", 1080, 1920);
                picker.Stage.Still = true; yield return Frames(2);
                foreach (var material in picker.GetComponentsInChildren<Renderer>(true).SelectMany(r => r.sharedMaterials).Where(m => m != null && m.HasProperty("_FreezeTime")))
                    Assert.AreEqual(0, material.GetFloat("_FreezeTime"), "motion off freezes the set's LED wall, floor and disco twinkle too");
                foreach (var material in MainMenuStage.Instance.StageRoot.GetComponentsInChildren<Renderer>(true).SelectMany(r => r.sharedMaterials).Where(m => m != null && m.HasProperty("_FreezeTime")))
                    Assert.AreEqual(-1, material.GetFloat("_FreezeTime"), "the original menu must keep its own material timing");

                var background = MainMenuStage.Instance.stageCamera;
                picker.Cancel(); SurvivorSelectionUI.Open(); yield return Frames(2);
                Assert.IsFalse(background.enabled, "the previous picker's deferred cleanup cannot re-enable the camera behind a freshly reopened picker");
                picker = SurvivorSelectionUI.Instance;
                Assert.AreEqual(1, Object.FindObjectsByType<SurvivorSelectionStage>().Length);
                picker.Cancel(); yield return Frames(2); Assert.IsTrue(background.enabled);

                // A missing preview asset must still leave a working Back button and never save a character blindly.
                config.survivorPreviewPrefab = null;
                SurvivorSelectionUI.Open(); yield return Frames(2);
                Assert.IsFalse(SurvivorSelectionUI.Instance.Stage.Ready);
                Assert.IsFalse(GameObject.Find("LockInSurvivorButton").GetComponent<Button>().interactable);
                Click("SurvivorBackButton"); yield return Frames(2); Assert.IsFalse(SurvivorSelectionUI.IsOpen);
                config.survivorPreviewPrefab = savedPrefab;

                int confirmations = 0;
                SurvivorSelectionUI.Open(() => confirmations++); yield return Frames(2);
                picker = SurvivorSelectionUI.Instance;
                picker.Confirm(); picker.Confirm();
                Assert.IsFalse(picker.CanInteract);
                foreach (var button in picker.GetComponentsInChildren<Button>()) Assert.IsFalse(button.interactable);
                yield return new WaitForSecondsRealtime(.8f);
                Assert.IsFalse(SurvivorSelectionUI.IsOpen); Assert.AreEqual(1, confirmations);
            }
            finally
            {
                config.survivorPreviewPrefab = savedPrefab;
                SurvivorSelectionUI.Instance?.Cancel(); PlayerProgress.UseStore(null);
                if (hadPick) SurvivorCharacters.Preferred = savedPick; else PlayerPrefs.DeleteKey(SurvivorCharacters.PreferenceKey);
                if (hadMotion) PlayerPrefs.SetInt("ph.survivor.preview.still", savedMotion); else PlayerPrefs.DeleteKey("ph.survivor.preview.still");
                PlayerPrefs.Save(); PlayerMenuUI.AllowUnfocusedReviewInput = false;
            }
            yield return new ExitPlayMode();
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator DedicatedMapSelectionSupportsPreviewCameraAnglesTacticalOverlayAndCharacterSwitching()
        {
            bool hadMap = PlayerPrefs.HasKey("ph.solo.map");
            string savedMap = PlayerPrefs.GetString("ph.solo.map", SoloRules.Maps[0]);
            PlayerPrefs.SetString("ph.solo.map", SoloRules.Maps[0]);
            PlayerPrefs.Save();
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/Bootstrap.unity");
            yield return new EnterPlayMode();
            float deadline = Time.realtimeSinceStartup + 60;
            while (GameObject.Find("Nav_PLAY SOLO") == null && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.IsNotNull(GameObject.Find("Nav_PLAY SOLO"));
            Gamepad pad = null;
            var originalInput = InputSystem.settings;
            var reviewInput = Object.Instantiate(originalInput);
            reviewInput.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            reviewInput.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            InputSystem.settings = reviewInput;
            PlayerMenuUI.AllowUnfocusedReviewInput = true;
            try
            {
                foreach (string scene in SoloRules.Maps)
                    for (int v = 0; v < 3; v++)
                        Assert.IsNotNull(MapSelectionUI.LoadPreviewTexture(scene, v), $"Missing preview for {scene}_{v}");

                // 1. Stepped PLAY SOLO Flow: Nav_PLAY SOLO -> Step 1 (Role & Character) -> Step 2 (Stage Select)
                PlayerPrefs.SetInt("ph.solo.role", (int)SoloRole.Hunter);
                var menu = Object.FindAnyObjectByType<MainMenuUI>();
                typeof(MainMenuUI).GetMethod("LoadSoloPreferences", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(menu, null);

                GameObject.Find("Nav_PLAY SOLO").GetComponent<Button>().onClick.Invoke();
                yield return Frames(2);
                Assert.IsTrue(SurvivorSelectionUI.IsOpen, "PLAY SOLO opens Step 1: Role & Character Selection");
                Assert.AreEqual(MenuFlowMode.Solo, SurvivorSelectionUI.Instance.FlowMode);
                Assert.IsTrue(SurvivorSelectionUI.Instance.Stage.HunterMode, "When Solo role is Hunter, P. Diddy appears on the 3D spotlight turntable");
                Assert.IsNotNull(GameObject.Find("SoloRoleBtn"));
                Assert.IsNotNull(GameObject.Find("SoloDifficultyBtn"));
                Assert.IsNotNull(GameObject.Find("SoloGuestsBtn"));
                yield return new WaitForSecondsRealtime(.6f);
                Capture("15_solo_step1_diddy_hunter");

                // Switch role to Guest (Survivor) via SoloRoleBtn -> switches turntable to Survivor
                Click("SoloRoleBtn");
                yield return Frames(2);
                Assert.IsFalse(SurvivorSelectionUI.Instance.Stage.HunterMode, "Switching to Guest shows the Survivor on the 3D turntable");
                yield return new WaitForSecondsRealtime(.4f);
                Capture("16_solo_step1_guest_survivor");

                // Confirm Step 1 -> transitions directly to Step 2 (MapSelectionUI in Solo mode)
                SurvivorSelectionUI.Instance.Stage.Still = true;
                SurvivorSelectionUI.Instance.Confirm();
                yield return new WaitForSecondsRealtime(.3f);
                Assert.IsFalse(SurvivorSelectionUI.IsOpen);
                Assert.IsTrue(MapSelectionUI.IsOpen, "Confirming Step 1 opens Step 2: Stage Selection");
                Assert.AreEqual(MenuFlowMode.Solo, MapSelectionUI.Instance.FlowMode);
                Assert.IsNotNull(GameObject.Find("PracticeControlsBtn"), "Solo Stage Select includes Practice Controls button");
                CaptureMap("17_solo_step2_stage_select");

                // Back from Step 2 returns to Step 1; Back from Step 1 returns to Main Menu
                MapSelectionUI.Instance.Cancel();
                yield return Frames(2);
                Assert.IsTrue(SurvivorSelectionUI.IsOpen, "Back from Step 2 returns to Step 1");
                SurvivorSelectionUI.Instance.Cancel();
                yield return Frames(2);
                Assert.IsFalse(SurvivorSelectionUI.IsOpen);
                Assert.IsFalse(GameObject.Find("MenuPage") != null && GameObject.Find("MenuPage").activeSelf, "Back from Step 1 returns to front Main Menu");

                // 2. Stepped QUICK PLAY Flow: Nav_QUICK PLAY -> Step 1 -> Step 2
                GameObject.Find("Nav_QUICK PLAY").GetComponent<Button>().onClick.Invoke();
                yield return Frames(2);
                Assert.IsTrue(SurvivorSelectionUI.IsOpen, "QUICK PLAY opens Step 1");
                Assert.AreEqual(MenuFlowMode.QuickPlay, SurvivorSelectionUI.Instance.FlowMode);
                Assert.IsNotNull(GameObject.Find("PlayerNameInput"));
                Assert.IsNotNull(GameObject.Find("CycleRoleBtn"));
                Assert.IsNotNull(GameObject.Find("OpponentModeBtn"));
                Capture("18_quickplay_step1");

                SurvivorSelectionUI.Instance.Stage.Still = true;
                SurvivorSelectionUI.Instance.Confirm();
                yield return new WaitForSecondsRealtime(.3f);
                Assert.IsTrue(MapSelectionUI.IsOpen, "Confirming Quick Play Step 1 opens Step 2");
                Assert.AreEqual(MenuFlowMode.QuickPlay, MapSelectionUI.Instance.FlowMode);
                Assert.IsNotNull(GameObject.Find("HostRelayBtn"));
                Assert.IsNotNull(GameObject.Find("HostLocalBtn"));
                CaptureMap("19_quickplay_step2");
                MapSelectionUI.Instance.Cancel();
                yield return Frames(2);
                SurvivorSelectionUI.Instance.Cancel();
                yield return Frames(2);

                // 3. Redesigned JOIN GAME Presentation: Left Dossier while Diddy dances uncovered on the right stage
                GameObject.Find("Nav_JOIN GAME").GetComponent<Button>().onClick.Invoke();
                yield return Frames(2);
                Assert.IsNotNull(GameObject.Find("RelayCodeInput"));
                Assert.IsNotNull(GameObject.Find("PasteCodeBtn"));
                Assert.IsNotNull(GameObject.Find("JoinRelayBtn"));
                Assert.IsNotNull(GameObject.Find("IpInput"));
                Assert.IsNotNull(GameObject.Find("PortInput"));
                Assert.IsNotNull(GameObject.Find("JoinLocalBtn"));
                Assert.IsNotNull(GameObject.Find("BrowsePublicButton"));
                Assert.LessOrEqual(GameObject.Find("MenuPage").GetComponent<RectTransform>().anchorMax.x, .365f, "MenuPage stays in the left column and never covers Diddy");
                CaptureMenuStageWithUi("20_join_game_stage");

                Click("BrowsePublicButton");
                yield return Frames(2);
                Assert.IsNotNull(GameObject.Find("FindPublicButton"));
                Assert.IsNotNull(GameObject.Find("QuickJoinButton"));
                CaptureMenuStageWithUi("21_public_lobbies_stage");
                Click("ClosePage");
                yield return Frames(2);
                CaptureMenuStageWithUi("25_front_main_menu_stage");

                // 3b. Stepped HANGOUT Flow + Options & Stats -> Characters Handoff
                GameObject.Find("Nav_HANGOUT").GetComponent<Button>().onClick.Invoke();
                yield return Frames(2);
                Assert.IsTrue(SurvivorSelectionUI.IsOpen && SurvivorSelectionUI.Instance.FlowMode == MenuFlowMode.Hangout);
                SurvivorSelectionUI.Instance.Stage.Still = true;
                SurvivorSelectionUI.Instance.Confirm();
                yield return new WaitForSecondsRealtime(.3f);
                Assert.IsTrue(MapSelectionUI.IsOpen && MapSelectionUI.Instance.FlowMode == MenuFlowMode.Hangout);
                Assert.IsNotNull(GameObject.Find("HostHangoutLanBtn"));
                Assert.IsNotNull(GameObject.Find("JoinHangoutBtn"));
                CaptureMap("24_hangout_step2");
                MapSelectionUI.Instance.Cancel();
                yield return Frames(2);
                SurvivorSelectionUI.Instance.Cancel();
                yield return Frames(2);

                GameObject.Find("Nav_OPTIONS").GetComponent<Button>().onClick.Invoke();
                yield return Frames(2);
                Assert.IsTrue(PlayerMenuUI.IsOpen);
                CaptureUiCanvas("PlayerMenuCanvas", "22_visual_settings_menu");
                Click("SettingsBackButton");
                yield return Frames(2);
                Assert.IsFalse(PlayerMenuUI.IsOpen);

                GameObject.Find("Nav_STATS").GetComponent<Button>().onClick.Invoke();
                yield return Frames(2);
                Assert.IsTrue(PlayerMenuUI.IsOpen);
                CaptureUiCanvas("PlayerMenuCanvas", "23_stats_menu");
                Click("CharactersButton");
                yield return Frames(2);
                Assert.IsTrue(SurvivorSelectionUI.IsOpen && SurvivorSelectionUI.Instance.CanInteract, "STATS -> CHARACTERS opens interactive SurvivorSelectionUI above PlayerMenuCanvas");
                SurvivorSelectionUI.Instance.Cancel();
                yield return Frames(2);
                Click("StatsBackButton");
                yield return Frames(2);
                Assert.IsFalse(PlayerMenuUI.IsOpen);

                // 4. Standalone MapSelectionUI & Legacy Sub-Button Compatibility
                GameObject.Find("Nav_PLAY SOLO").GetComponent<Button>().onClick.Invoke();
                yield return null;
                Assert.IsNotNull(GameObject.Find("SoloMapPreviewCard"), "Solo setup page shows a venue preview card");
                CaptureUiCanvas("MainMenuCanvas", "07_solo_page_with_map_preview");

                Click("SoloMapBtn");
                yield return Frames(2);
                var picker = MapSelectionUI.Instance;
                Assert.IsNotNull(picker, "SoloMapBtn opens dedicated MapSelectionUI");
                Assert.IsTrue(PlayerMenuUI.BlocksGameplay);
                Assert.AreEqual(0, picker.PreviewIndex);
                CaptureMap("08_map_freakwood_hills");

                picker.CycleAngle(1);
                yield return Frames(2);
                Assert.AreEqual(1, picker.CameraViewIndex);

                picker.Preview(1);
                yield return Frames(2);
                Assert.AreEqual("DetroitNeighborhood", picker.PreviewScene);
                Assert.AreEqual(0, picker.CameraViewIndex, "Switching venue resets camera view to hero angle 0");
                CaptureMap("09_map_detroit_grotto");

                picker.ToggleTacticalMode();
                yield return Frames(2);
                Assert.IsTrue(picker.TacticalMode);
                Assert.Greater(GameObject.Find("TacticalCalloutLayer").transform.childCount, 0, "Tactical mode populates zone callout pins");
                CaptureMap("10_map_detroit_tactical");
                picker.ToggleTacticalMode();
                Assert.IsFalse(picker.TacticalMode);

                picker.Preview(2);
                yield return Frames(2);
                Assert.AreEqual(WhitePartyLayout.Scene, picker.PreviewScene);
                CaptureMap("11_map_white_party");

                picker.Preview(3);
                yield return Frames(2);
                Assert.AreEqual(CristalLakeLayout.Scene, picker.PreviewScene);
                CaptureMap("12_map_cristal_lake");
                CaptureMap("13_map_wide_layout", 2560, 1080);
                CaptureMap("14_map_portrait_layout", 1080, 1920);

                // Rapid cancel + reopen must not re-enable background camera behind the freshly reopened MapSelectionUI.
                var background = MainMenuStage.Instance.stageCamera;
                picker.Cancel();
                MapSelectionUI.Open(SoloRules.Maps[0]);
                yield return Frames(2);
                Assert.IsFalse(background.enabled, "Deferred cleanup must not re-enable stage camera behind reopened MapSelectionUI");
                picker = MapSelectionUI.Instance;

                // Cancel preserves the original map and restores focus to SoloMapBtn without closing MenuPage.
                picker.Cancel();
                yield return Frames(2);
                Assert.IsTrue(background.enabled);
                Assert.IsFalse(MapSelectionUI.IsOpen);
                Assert.IsTrue(GameObject.Find("MenuPage").activeSelf, "Back returns to solo setup");
                Assert.AreEqual("SoloMapBtn", EventSystem.current.currentSelectedGameObject.name);

                // Reopen, browse with controller shoulders, and confirm DetroitNeighborhood.
                Click("SoloMapBtn");
                yield return Frames(2);
                picker = MapSelectionUI.Instance;
                picker.Still = true;
                pad = InputSystem.AddDevice<Gamepad>(); pad.MakeCurrent();
                yield return Send(pad, new GamepadState().WithButton(GamepadButton.RightShoulder));
                yield return Send(pad, new GamepadState());
                Assert.AreEqual(1, picker.PreviewIndex);
                picker.Confirm();
                yield return new WaitForSecondsRealtime(.25f);
                Assert.IsFalse(MapSelectionUI.IsOpen);
                Assert.AreEqual("DetroitNeighborhood", PlayerPrefs.GetString("ph.solo.map"));

                // Cross-navigation: Character Selection -> CHOOSE VENUE -> MapSelectionUI -> SURVIVOR -> SurvivorSelectionUI.
                Click("SoloCharacterBtn");
                yield return Frames(2);
                Assert.IsTrue(SurvivorSelectionUI.IsOpen);
                Assert.IsNotNull(GameObject.Find("OpenMapSelectionButton"));
                Click("OpenMapSelectionButton");
                yield return Frames(2);
                Assert.IsFalse(SurvivorSelectionUI.IsOpen);
                Assert.IsTrue(MapSelectionUI.IsOpen);
                Click("OpenSurvivorSelectionButton");
                yield return Frames(2);
                Assert.IsFalse(MapSelectionUI.IsOpen);
                Assert.IsTrue(SurvivorSelectionUI.IsOpen);
                SurvivorSelectionUI.Instance.Cancel();
                yield return Frames(2);
                Assert.IsFalse(SurvivorSelectionUI.IsOpen);
            }
            finally
            {
                MapSelectionUI.Instance?.Cancel();
                SurvivorSelectionUI.Instance?.Cancel();
                if (pad != null) InputSystem.RemoveDevice(pad);
                InputSystem.settings = originalInput; Object.Destroy(reviewInput);
                if (hadMap) PlayerPrefs.SetString("ph.solo.map", savedMap); else PlayerPrefs.DeleteKey("ph.solo.map");
                PlayerPrefs.Save();
                PlayerMenuUI.AllowUnfocusedReviewInput = false;
            }
            yield return new ExitPlayMode();
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator StageLightingIlluminatesUpperBodyEvenInDarkLobbyAndRestoresSceneLights()
        {
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/Bootstrap.unity");
            yield return new EnterPlayMode();
            float deadline = Time.realtimeSinceStartup + 60f;
            while (GameObject.Find("Nav_PLAY SOLO") == null && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.IsNotNull(GameObject.Find("Nav_PLAY SOLO"));

            var externalGo = new GameObject("External Scene Sun");
            var externalSun = externalGo.AddComponent<Light>();
            externalSun.type = LightType.Directional;
            externalSun.cullingMask = -1;
            var oldAmbient = RenderSettings.ambientLight;
            var oldSky = RenderSettings.ambientSkyColor;
            PlayerMenuUI.AllowUnfocusedReviewInput = true;
            try
            {
                SurvivorSelectionUI.Open();
                var picker = SurvivorSelectionUI.Instance;
                Assert.IsNotNull(picker);
                var stage = picker.Stage;
                stage.Still = true;
                yield return Frames(2);

                const int previewBit = 1 << 31;
                Assert.AreEqual(0, externalSun.cullingMask & previewBit, "scene directional lights must be masked off PreviewLayer while stage is open");

                var setTr = (Transform)typeof(SurvivorSelectionStage).GetField("_set", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(stage);
                var stageLights = setTr.GetComponentsInChildren<Light>(true);
                var dirLight = stageLights.FirstOrDefault(l => l.type == LightType.Directional);
                Assert.IsNotNull(dirLight, "stage must provide its own directional key light on PreviewLayer");
                Assert.AreEqual(previewBit, dirLight.cullingMask);

                foreach (string name in new[] { "Warm key", "Soft face fill" })
                {
                    var spot = stageLights.FirstOrDefault(l => l.name == name);
                    Assert.IsNotNull(spot, name);
                    Vector3 localPos = setTr.InverseTransformPoint(spot.transform.position);
                    Vector3 localDir = setTr.InverseTransformDirection(spot.transform.forward);
                    float tAtCenter = -localPos.z / localDir.z;
                    float targetY = localPos.y + localDir.y * tAtCenter;
                    Assert.GreaterOrEqual(targetY, 1.38f, $"{name} must aim at upper torso/head rather than waist/feet");
                }

                if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null)
                {
                    RenderSettings.ambientLight = new Color(.02f, .02f, .03f);
                    RenderSettings.ambientSkyColor = new Color(.02f, .02f, .03f);
                    DynamicGI.UpdateEnvironment();
                    stage.Resize(1280, 720);
                    RenderPipeline.SubmitRenderRequest(stage.PreviewCamera, new RenderPipeline.StandardRequest { destination = stage.Target });
                    var tex = new Texture2D(stage.Target.width, stage.Target.height, TextureFormat.RGB24, false);
                    var prev = RenderTexture.active;
                    RenderTexture.active = stage.Target;
                    tex.ReadPixels(new Rect(0, 0, tex.width, tex.height), 0, 0);
                    tex.Apply();
                    RenderTexture.active = prev;
                    try
                    {
                        Vector3 headVp = stage.PreviewCamera.WorldToViewportPoint(stage.Looks.HeadBone.position);
                        int cx = Mathf.Clamp(Mathf.RoundToInt(headVp.x * tex.width), 8, tex.width - 9);
                        int cy = Mathf.Clamp(Mathf.RoundToInt(headVp.y * tex.height), 8, tex.height - 9);
                        float luma = 0f; int count = 0;
                        for (int y = cy - 5; y <= cy + 5; y++)
                            for (int x = cx - 5; x <= cx + 5; x++)
                            {
                                Color c = tex.GetPixel(x, y);
                                luma += c.r * .299f + c.g * .587f + c.b * .114f;
                                count++;
                            }
                        Assert.Greater(luma / count, .20f, "character head must stay clearly lit even when opened over a dark night ambient");
                    }
                    finally { Object.Destroy(tex); }
                }

                picker.Cancel();
                yield return Frames(2);
                Assert.AreNotEqual(0, externalSun.cullingMask & previewBit, "closing stage must restore scene directional light culling masks");
            }
            finally
            {
                SurvivorSelectionUI.Instance?.Cancel();
                if (externalGo != null) Object.Destroy(externalGo);
                RenderSettings.ambientLight = oldAmbient;
                RenderSettings.ambientSkyColor = oldSky;
                DynamicGI.UpdateEnvironment();
                PlayerMenuUI.AllowUnfocusedReviewInput = false;
            }
            yield return new ExitPlayMode();
        }

        private static IEnumerator Frames(int count)
        {
            int end = Time.frameCount + count;
            while (Time.frameCount < end) yield return null;
        }

        private static void Click(string name)
        {
            var button = GameObject.Find(name).GetComponent<Button>();
            EventSystem.current.SetSelectedGameObject(button.gameObject); button.onClick.Invoke();
        }

        private static void CaptureMap(string name, int width = 1920, int height = 1080)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            var picker = MapSelectionUI.Instance;
            var layout = typeof(MapSelectionUI).GetMethod("Layout", BindingFlags.Instance | BindingFlags.NonPublic, null, new[] { typeof(int), typeof(int) }, null);
            layout.Invoke(picker, new object[] { width, height });
            CaptureUiCanvas("MapSelectionCanvas", name, width, height);
            layout.Invoke(picker, new object[] { Screen.width, Screen.height });
        }

        internal static void CaptureMenuStageWithUi(string name, int width = 1920, int height = 1080)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null || MainMenuStage.Instance == null) return;
            var camera = MainMenuStage.Instance.stageCamera;
            var camData = camera.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            var oldAa = camData != null ? camData.antialiasing : UnityEngine.Rendering.Universal.AntialiasingMode.None;
            var canvas = GameObject.Find("MainMenuCanvas").GetComponent<Canvas>();
            var target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
            var texture = new Texture2D(width, height, TextureFormat.RGB24, false);
            var oldActive = RenderTexture.active;
            try
            {
                if (camData != null) camData.antialiasing = UnityEngine.Rendering.Universal.AntialiasingMode.None;
                camera.targetTexture = target;
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = camera;
                canvas.planeDistance = 1f;
                Canvas.ForceUpdateCanvases();
                RenderPipeline.SubmitRenderRequest(camera, new RenderPipeline.StandardRequest { destination = target });
                RenderTexture.active = target;
                texture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                texture.Apply();
                const string folder = "Recordings/SurvivorSelectionPolish_2026-11-14";
                Directory.CreateDirectory(folder);
                File.WriteAllBytes(Path.Combine(folder, name + ".png"), texture.EncodeToPNG());
            }
            finally
            {
                if (camData != null) camData.antialiasing = oldAa;
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.worldCamera = null;
                camera.targetTexture = null;
                RenderTexture.active = oldActive;
                Object.Destroy(texture);
                Object.Destroy(target);
            }
        }

        private static void CaptureUiCanvas(string canvasName, string name, int width = 1920, int height = 1080)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            var canvasObj = GameObject.Find(canvasName);
            if (canvasObj == null) return;
            var canvas = canvasObj.GetComponent<Canvas>();
            var cameraObject = new GameObject("UI review compositor");
            var camera = cameraObject.AddComponent<Camera>(); camera.enabled = false;
            camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = HollywoodUiTheme.Ink;
            camera.cullingMask = 1 << 30; camera.nearClipPlane = .1f; camera.farClipPlane = 10;
            cameraObject.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>().renderPostProcessing = false;
            var target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
            var texture = new Texture2D(width, height, TextureFormat.RGB24, false);
            var oldActive = RenderTexture.active;
            var children = canvas.GetComponentsInChildren<Transform>(true);
            var layers = children.Select(t => t.gameObject.layer).ToArray();
            try
            {
                foreach (var child in children) child.gameObject.layer = 30;
                camera.targetTexture = target;
                canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = 1;
                Canvas.ForceUpdateCanvases();
                RenderPipeline.SubmitRenderRequest(camera, new RenderPipeline.StandardRequest { destination = target });
                RenderTexture.active = target; texture.ReadPixels(new Rect(0, 0, width, height), 0, 0); texture.Apply();
                const string folder = "Recordings/SurvivorSelectionPolish_2026-11-14";
                Directory.CreateDirectory(folder); File.WriteAllBytes(Path.Combine(folder, name + ".png"), texture.EncodeToPNG());
            }
            finally
            {
                canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.worldCamera = null;
                for (int i = 0; i < children.Length; i++) if (children[i] != null) children[i].gameObject.layer = layers[i];
                camera.targetTexture = null;
                RenderTexture.active = oldActive; Object.Destroy(texture); Object.Destroy(target); Object.Destroy(cameraObject);
            }
        }

        internal static void Capture(string name, int width = 1920, int height = 1080)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            var picker = SurvivorSelectionUI.Instance; var canvas = GameObject.Find("SurvivorSelectionCanvas").GetComponent<Canvas>();
            var liveView = GameObject.Find("Live3DStage").GetComponent<RawImage>();
            picker.Stage.Resize(width, height); liveView.texture = picker.Stage.Target;
            var layout = typeof(SurvivorSelectionUI).GetMethod("Layout", BindingFlags.Instance | BindingFlags.NonPublic, null, new[] { typeof(int), typeof(int) }, null);
            layout.Invoke(picker, new object[] { width, height });
            // Composite the actual live stage texture and overlay on an origin-centered UI camera. Moving the UI to
            // the isolated stage's far-away position loses subpixel text precision and can occlude it with the floor.
            var cameraObject = new GameObject("Survivor review compositor");
            var camera = cameraObject.AddComponent<Camera>(); camera.enabled = false;
            camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Color.black;
            camera.cullingMask = 1 << 30; camera.nearClipPlane = .1f; camera.farClipPlane = 10;
            cameraObject.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>().renderPostProcessing = false;
            var target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
            var texture = new Texture2D(width, height, TextureFormat.RGB24, false);
            var oldActive = RenderTexture.active;
            var children = canvas.GetComponentsInChildren<Transform>(true); var layers = children.Select(t => t.gameObject.layer).ToArray();
            try
            {
                foreach (var child in children) child.gameObject.layer = 30;
                RenderPipeline.SubmitRenderRequest(picker.Stage.PreviewCamera, new RenderPipeline.StandardRequest { destination = picker.Stage.Target });
                camera.targetTexture = target;
                canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = 1;
                Canvas.ForceUpdateCanvases();
                RenderPipeline.SubmitRenderRequest(camera, new RenderPipeline.StandardRequest { destination = target });
                RenderTexture.active = target; texture.ReadPixels(new Rect(0, 0, width, height), 0, 0); texture.Apply();
                const string folder = "Recordings/SurvivorSelectionPolish_2026-11-14";
                Directory.CreateDirectory(folder); File.WriteAllBytes(Path.Combine(folder, name + ".png"), texture.EncodeToPNG());
            }
            finally
            {
                canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.worldCamera = null;
                for (int i = 0; i < children.Length; i++) children[i].gameObject.layer = layers[i];
                camera.targetTexture = null;
                RenderTexture.active = oldActive; Object.Destroy(texture); Object.Destroy(target); Object.Destroy(cameraObject);
                picker.Stage.Resize(); liveView.texture = picker.Stage.Target;
                layout.Invoke(picker, new object[] { Screen.width, Screen.height });
            }
        }
    }
}
#endif
