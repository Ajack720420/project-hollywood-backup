#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using ProjectHollywood.Config;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using ProjectHollywood.Progression;
using ProjectHollywood.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace ProjectHollywood.Editor.Tests
{
    public sealed partial class ControllerMenuPlayTests
    {
        private Gamepad _pad;
        private InputSettings _originalInputSettings, _testInputSettings;
        private readonly Dictionary<string, string> _preferences = new Dictionary<string, string>();
        private readonly Dictionary<string, int?> _displayPreferences = new Dictionary<string, int?>();
        private float _volume;
        private int _warning;
        private const string Output = "../Porting/ControllerMenus/Captures";

        [UnitySetUp]
        public IEnumerator StartGame()
        {
            OwnCharacterGuard.Park();
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/Bootstrap.unity");
            yield return new EnterPlayMode();
            // Diddy's random kit (MatchVarietyRules) would change what these tests measure: none unless a test asks.
            MatchStateNetwork.KitOverride = Gameplay.DiddyKit.None;
            SceneManager.sceneLoaded += DisableHeadlessReflectionProbes;
            foreach (string key in new[] { RuntimePlayerSettings.PreferenceKey, "PlayerName" })
                _preferences[key] = PlayerPrefs.HasKey(key) ? PlayerPrefs.GetString(key) : null;
            foreach (string key in new[] { "ProjectHollywood.Display.Width", "ProjectHollywood.Display.Height", "ProjectHollywood.Display.Mode" })
                _displayPreferences[key] = PlayerPrefs.HasKey(key) ? PlayerPrefs.GetInt(key) : (int?)null;
            _volume = PlayerPrefs.GetFloat("MasterVolume", .65f); _warning = PlayerPrefs.GetInt("ProjectHollywood.LowHealthWarning", 1);
            PlayerMenuUI.AllowUnfocusedReviewInput = true;
            _originalInputSettings=InputSystem.settings;
            _testInputSettings=Object.Instantiate(_originalInputSettings);
            _testInputSettings.backgroundBehavior=InputSettings.BackgroundBehavior.IgnoreFocus;
            _testInputSettings.editorInputBehaviorInPlayMode=InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            InputSystem.settings=_testInputSettings;
            yield return Until(() => GameObject.Find("Nav_QUICK PLAY") != null, "Main menu did not appear");
            _pad = InputSystem.AddDevice<Gamepad>(); _pad.MakeCurrent();
            yield return Send(new GamepadState());
        }

        [UnityTearDown]
        public IEnumerator StopGame()
        {
            if (EditorApplication.isPlaying)
            {
                PlayerMenuUI.Instance?.Close(false);
                if (_pad != null && _pad.added) InputSystem.RemoveDevice(_pad);
                if (_originalInputSettings != null) InputSystem.settings=_originalInputSettings;
                if (_testInputSettings != null) Object.Destroy(_testInputSettings);
                SceneManager.sceneLoaded-=PrepareSceneIdsForEditor;
                SceneManager.sceneLoaded-=DisableHeadlessReflectionProbes;
                foreach (var entry in _preferences)
                    if (entry.Value == null) PlayerPrefs.DeleteKey(entry.Key); else PlayerPrefs.SetString(entry.Key, entry.Value);
                foreach (var entry in _displayPreferences)
                    if (!entry.Value.HasValue) PlayerPrefs.DeleteKey(entry.Key); else PlayerPrefs.SetInt(entry.Key, entry.Value.Value);
                PlayerPrefs.SetFloat("MasterVolume", _volume); PlayerPrefs.SetInt("ProjectHollywood.LowHealthWarning", _warning); PlayerPrefs.Save();
                PlayerMenuUI.AllowUnfocusedReviewInput = false;
                if (Unity.Netcode.NetworkManager.Singleton != null) Unity.Netcode.NetworkManager.Singleton.Shutdown();
                yield return null;
                yield return new ExitPlayMode();
            }
            OwnCharacterGuard.Restore();
        }

        [UnityTest]
        public IEnumerator ControllerCanNavigateTypePlayPauseAndSafelyChangeDisplay()
        {
            Assert.AreEqual("Nav_PLAY SOLO", EventSystem.current.currentSelectedGameObject.name);
            // Let the menu settle first: right after the scene comes up the editor can still be unloading the last test's
            // assets, and a frame held past the UI's half-second repeat delay turned one D-pad press into two.
            float settle = Time.realtimeSinceStartup + 1f;
            while (Time.realtimeSinceStartup < settle) yield return null;
            Assert.AreEqual("Nav_PLAY SOLO", EventSystem.current.currentSelectedGameObject.name);
            yield return Tap(GamepadButton.DpadDown);
            Assert.AreEqual("Nav_HANGOUT", EventSystem.current.currentSelectedGameObject.name);
            yield return Tap(GamepadButton.DpadDown);
            yield return Tap(GamepadButton.DpadDown);
            yield return Tap(GamepadButton.DpadDown);
            Assert.AreEqual("Nav_CREATE CHARACTER", EventSystem.current.currentSelectedGameObject.name);
            yield return Tap(GamepadButton.DpadDown);
            Assert.AreEqual("Nav_OPTIONS", EventSystem.current.currentSelectedGameObject.name);
            yield return Tap(GamepadButton.South);
            Assert.IsTrue(PlayerMenuUI.IsOpen);
            Assert.AreEqual("QualitySetting", EventSystem.current.currentSelectedGameObject.name);
            int beforePreset = RuntimePlayerSettings.Data.preset;
            yield return Tap(GamepadButton.DpadRight);
            Assert.AreNotEqual(beforePreset, RuntimePlayerSettings.Data.preset);
            // A windowed editor also caps the Game view at the saved resolution's height (batch runs don't).
            float cap = Application.isBatchMode ? 1f : PlayerSettingsData.HeightScale(RuntimePlayerSettings.SavedResolution.y, Screen.height);
            Assert.AreEqual(RuntimePlayerSettings.Data.renderScale * cap, ((UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline).renderScale, 1e-4f);
            Assert.IsTrue(PlayerPrefs.HasKey(RuntimePlayerSettings.PreferenceKey));
            CaptureMenu("visual_settings");
            Select("OpenControlsButton"); yield return Tap(GamepadButton.South);
            float beforeSensitivity = RuntimePlayerSettings.Data.lookSensitivity;
            yield return Tap(GamepadButton.DpadLeft);
            Assert.Less(RuntimePlayerSettings.Data.lookSensitivity, beforeSensitivity);
            CaptureMenu("controller_settings");
            Select("OpenVoiceButton"); yield return Tap(GamepadButton.South);
            Assert.AreEqual("VoiceEnabledSetting", EventSystem.current.currentSelectedGameObject.name);
            Assert.IsNull(GameObject.Find("VoicePlayerSetting0"), "Outside a match there is nobody to adjust");
            CaptureMenu("voice_settings");
            yield return Tap(GamepadButton.East);
            Assert.IsNotNull(GameObject.Find("OpenVoiceButton"), "Back from voice returns to Controls & Audio");
            yield return Tap(GamepadButton.East);
            Assert.IsFalse(PlayerMenuUI.IsOpen);
            Select("Nav_STATS"); yield return Tap(GamepadButton.South);
            Assert.AreEqual("StatsBackButton", EventSystem.current.currentSelectedGameObject.name, "STATS opens from the main menu");
            yield return Tap(GamepadButton.East);
            Assert.IsFalse(PlayerMenuUI.IsOpen);
            Select("Nav_QUICK PLAY"); yield return Tap(GamepadButton.South);
            var nameField = GameObject.Find("PlayerNameInput").GetComponent<InputField>();
            nameField.text = "PAD";
            Select("PlayerNameInput"); yield return Tap(GamepadButton.South);
            Assert.IsTrue(PlayerMenuUI.IsOpen, "Controller text entry must open the keyboard");
            yield return Tap(GamepadButton.South);
            CaptureMenu("controller_keyboard");
            Select("DoneKey"); yield return Tap(GamepadButton.South);
            Assert.AreEqual("PADA", nameField.text);
            Assert.IsFalse(PlayerMenuUI.IsOpen);

            SessionController.Instance.preferredRole = PlayerRole.Hunter;
            // Build preprocessing normally supplies these IDs. Patch only loaded test instances;
            // opening the network scene at runtime in editor leaves the archive's saved zero IDs intact.
            SceneManager.sceneLoaded+=PrepareSceneIdsForEditor;
            var host = SessionController.Instance.StartLocalHostAsync("127.0.0.1", 18539, "NetworkTest");
            yield return Until(() => host.IsCompleted, "Local host operation timed out");
            Assert.IsTrue(host.Result.success, host.Result.errorMessage);
            yield return Until(() => NetworkPlayerCharacter.LocalPlayer != null && MatchStateNetwork.Instance != null && MatchStateNetwork.Instance.IsSpawned && GameObject.Find("ReadyButton") != null, "Lobby did not load");
            yield return Send(new GamepadState());
            Assert.AreEqual("ReadyButton", EventSystem.current.currentSelectedGameObject.name);
            yield return Tap(GamepadButton.South);
            Assert.IsTrue(MatchStateNetwork.Instance.AllHumansReady);
            MatchStateNetwork.Instance.RequestSpawnBotServerRpc(); yield return null;
            MatchStateNetwork.Instance.RequestAdvanceRoundOrEndServerRpc(); yield return null;
            MatchStateNetwork.Instance.RequestAdvanceRoundOrEndServerRpc(); yield return null;
            yield return Until(() => MatchStateNetwork.Instance.Phase.Value == MatchPhase.Playing, "Match did not start");
            var player = NetworkPlayerCharacter.LocalPlayer;
            Assert.AreEqual(PlayerRole.Hunter, player.Role.Value);
            Vector3 origin = player.transform.position;
            yield return Send(new GamepadState { leftStick=Vector2.right, rightStick=Vector2.right });
            yield return new WaitForSecondsRealtime(.35f);
            yield return Send(new GamepadState());
            Assert.Greater(Vector3.Distance(origin, player.transform.position), .15f, "Left stick must drive the real network character");
            Assert.IsTrue(GameControls.UsingController);

            yield return Tap(GamepadButton.Start);
            Assert.IsTrue(PlayerMenuUI.IsOpen);
            yield return new WaitForSecondsRealtime(.15f);
            Vector3 pausedPosition = player.transform.position;
            int pressure = player.OilGunPressure.Value;
            float timer = MatchStateNetwork.Instance.PhaseTimer.Value;
            yield return Send(new GamepadState { leftStick=Vector2.right, rightTrigger=1, leftTrigger=1 });
            yield return new WaitForSecondsRealtime(.4f);
            Assert.Less(Vector3.Distance(pausedPosition, player.transform.position), .06f, "Pause must neutralize movement");
            Assert.AreEqual(pressure, player.OilGunPressure.Value, "Menu input must not fire the oil gun");
            Assert.Less(MatchStateNetwork.Instance.PhaseTimer.Value, timer, "The multiplayer simulation must continue");
            Assert.AreEqual(1, Time.timeScale);
            yield return Send(new GamepadState());
            CaptureMenu("pause_menu");
            Select("ResumeButton"); yield return Tap(GamepadButton.South);
            Assert.IsFalse(PlayerMenuUI.IsOpen);
            Assert.IsFalse((bool)typeof(NetworkPlayerCharacter).GetField("_queuedJump", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(player), "Resume must consume its submit press");
            Assert.IsFalse(EventSystem.current.sendNavigationEvents, "Gameplay sticks must not activate HUD controls");

            yield return Tap(GamepadButton.Start);
            Select("VisualSettingsButton"); yield return Tap(GamepadButton.South);
            PlayerMenuUI.ConfirmDisplayInEditor = true;
            Select("ApplyDisplayButton"); yield return Tap(GamepadButton.South);
            PlayerMenuUI.ConfirmDisplayInEditor = false;
            Assert.IsNotNull(GameObject.Find("RevertDisplayButton"));
            Assert.AreEqual("KeepDisplayButton", EventSystem.current.currentSelectedGameObject.name, "A/Enter on the confirmation keeps the new display");
            typeof(PlayerMenuUI).GetField("_displayDeadline", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(PlayerMenuUI.Instance, Time.unscaledTime - 1);
            yield return Until(()=>GameObject.Find("ApplyDisplayButton")!=null,"Display confirmation did not expire");
            Assert.IsNotNull(GameObject.Find("ApplyDisplayButton"), "Display confirmation must revert when its deadline expires");
            Assert.IsFalse((bool)typeof(PlayerMenuUI).GetField("_displayPending", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(PlayerMenuUI.Instance));

            // Finishing the match records it for the local player, shows the unlock banner, and fills the stats page.
            var progress = new MemoryProgressStore();
            PlayerProgress.UseStore(progress);
            try
            {
                PlayerMenuUI.Instance.Close();
                MatchStateNetwork.Instance.EndMatchWithResultsServer(MatchWinReason.HunterEliminatedAll);
                yield return Until(() => progress.Saves > 0, "The match result did not reach the local player");
                Assert.AreEqual(1, PlayerProgress.Stats.hunterWins);
                Assert.IsTrue(PlayerProgress.Stats.Has("FIRST_HUNT"));
                yield return Until(() => AchievementToast.Instance != null && AchievementToast.Instance.ShowingTitle != null, "The unlock banner did not show");
                yield return Tap(GamepadButton.Start);
                Select("StatsButton"); yield return Tap(GamepadButton.South);
                Assert.AreEqual("StatsBackButton", EventSystem.current.currentSelectedGameObject.name);
                CaptureMenu("stats_page");
                yield return Tap(GamepadButton.East);
                Assert.IsNotNull(GameObject.Find("ResumeButton"), "Back from stats returns to the pause menu");
            }
            finally { PlayerProgress.UseStore(null); }
        }

        private static void Select(string name) => EventSystem.current.SetSelectedGameObject(GameObject.Find(name));
        private static void DisableHeadlessReflectionProbes(Scene scene, LoadSceneMode mode)
        {
            // Native physics/navigation checks can run without a GPU. Realtime probes cannot
            // create render textures in that mode, and have no bearing on the gameplay fixture.
            if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null) return;
            foreach (var root in scene.GetRootGameObjects())
                foreach (var probe in root.GetComponentsInChildren<ReflectionProbe>(true)) probe.enabled = false;
        }
        private static void PrepareSceneIdsForEditor(Scene scene, LoadSceneMode mode)
        {
            if(scene.name!="NetworkTest")return;
            uint id=1000;
            var hash=typeof(Unity.Netcode.NetworkObject).GetField("GlobalObjectIdHash",BindingFlags.Instance|BindingFlags.NonPublic);
            foreach(var root in scene.GetRootGameObjects())
                foreach(var networkObject in root.GetComponentsInChildren<Unity.Netcode.NetworkObject>(true))
                    hash.SetValue(networkObject,++id);
        }
        private IEnumerator Tap(GamepadButton button)
        {
            yield return Send(new GamepadState().WithButton(button));
            yield return Send(new GamepadState());
        }
        private IEnumerator Send(GamepadState state)
        {
            InputSystem.QueueStateEvent(_pad, state);
            yield return new WaitForSecondsRealtime(.08f);
            yield return null;
        }
        private static IEnumerator Until(System.Func<bool> ready, string message, float seconds = 45)
        {
            float start = Time.realtimeSinceStartup;
            while (!ready() && Time.realtimeSinceStartup < start + seconds) yield return null;
            Assert.IsTrue(ready(), $"{message} (after {Time.realtimeSinceStartup - start:F0} s)");
        }

        // DetroitNeighborhood with the expansion district is by far the heaviest scene the suite loads. The first test of a
        // full run to load it (ExpansionBotsRouteThroughEveryDestination, alphabetically) reads its assets cold, which on a
        // low-memory PC outlasts the 45 s Until budget; later loads are warm. Each load is logged so slow ones show.
        private const float NeighborhoodLoadSeconds = 300;
        private static IEnumerator UntilNeighborhoodLoaded()
        {
            float start = Time.realtimeSinceStartup;
            yield return Until(() => NetworkPlayerCharacter.LocalPlayer && MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned,
                "Neighborhood did not load", NeighborhoodLoadSeconds);
            Debug.Log($"[PlayTests] DetroitNeighborhood loaded in {Time.realtimeSinceStartup - start:F1} s");
        }

        private static void CaptureMenu(string name, string canvasName = "PlayerMenuCanvas")
        {
            var canvas = GameObject.Find(canvasName).GetComponent<Canvas>();
            var cameraObject = new GameObject("Menu QA camera", typeof(Camera));
            var camera = cameraObject.GetComponent<Camera>();
            cameraObject.transform.position = new Vector3(0, 500, -10);
            camera.orthographic = true; camera.orthographicSize = 5; camera.nearClipPlane = .1f; camera.farClipPlane = 20;
            camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.02f,.025f,.035f);
            var target = new RenderTexture(1280, 720, 24); camera.targetTexture = target;
            var oldMode = canvas.renderMode; var oldCamera = canvas.worldCamera; float oldDistance = canvas.planeDistance;
            var previous = RenderTexture.active;
            var texture = new Texture2D(1280,720,TextureFormat.RGB24,false);
            try
            {
                canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = 1;
                Canvas.ForceUpdateCanvases();
                RenderPipeline.SubmitRenderRequest(camera, new RenderPipeline.StandardRequest { destination=target });
                RenderTexture.active=target; texture.ReadPixels(new Rect(0,0,1280,720),0,0); texture.Apply();
                Directory.CreateDirectory(Output); File.WriteAllBytes(Path.Combine(Output,name+".png"), texture.EncodeToPNG());
            }
            finally
            {
                canvas.renderMode=oldMode; canvas.worldCamera=oldCamera; canvas.planeDistance=oldDistance;
                RenderTexture.active=previous;
                Object.Destroy(texture); Object.Destroy(target); Object.Destroy(cameraObject);
            }
        }
    }
}
#endif
