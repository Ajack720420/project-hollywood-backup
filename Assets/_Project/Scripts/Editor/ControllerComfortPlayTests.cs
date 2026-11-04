#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using ProjectHollywood.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Android.LowLevel;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace ProjectHollywood.Editor.Tests
{
    public sealed partial class ControllerMenuPlayTests
    {
        private sealed class ControllerComfortSampler : MonoBehaviour
        {
            public GameplayInput Latest;
            private readonly PlayerSettingsData _settings = new PlayerSettingsData();
            private void Update() => Latest = GameControls.Read(_settings, Time.deltaTime, false);
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator ControllerMenuFocusStaysObviousAfterIdleOnPhone()
        {
            TouchControls.EditorForce = true;
            try
            {
                Select("Nav_PLAY SOLO");
                yield return GameSeconds(1f); // Exercise buttons after their lift/slide animation has settled.
                yield return Tap(GamepadButton.DpadDown);
                Assert.AreEqual("Nav_HANGOUT", EventSystem.current.currentSelectedGameObject.name);
                yield return GameSeconds(.25f);
                var selected = GameObject.Find("Nav_HANGOUT").GetComponent<Button>();
                var previous = GameObject.Find("Nav_PLAY SOLO").GetComponent<Button>();
                Assert.AreEqual(HollywoodUiTheme.Ink, selected.GetComponentInChildren<Text>().color);
                Assert.AreEqual(HollywoodUiTheme.Gold, selected.colors.selectedColor);
                Color rendered = selected.targetGraphic.color * selected.targetGraphic.canvasRenderer.GetColor();
                Assert.Greater(rendered.a, .99f, "selection must be opaque over the animated background");
                Assert.Greater(rendered.r, .9f); Assert.Greater(rendered.g, .7f, "the layout must not darken the gold focus tint");
                Assert.IsTrue(selected.transform.Find("Focus marker").gameObject.activeSelf);
                Assert.IsFalse(previous.transform.Find("Focus marker").gameObject.activeSelf);
                Assert.AreEqual(HollywoodUiTheme.Paper, previous.GetComponentInChildren<Text>().color);
                if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null) CaptureMenu("controller_focus_phone", "MainMenuCanvas");
                yield return GameSeconds(1f);
                yield return Tap(GamepadButton.DpadDown);
                Assert.AreEqual("Nav_QUICK PLAY", EventSystem.current.currentSelectedGameObject.name);
                yield return GameSeconds(.25f);
                Assert.IsTrue(GameObject.Find("Nav_QUICK PLAY").transform.Find("Focus marker").gameObject.activeSelf);
                Assert.IsFalse(selected.transform.Find("Focus marker").gameObject.activeSelf);
            }
            finally { TouchControls.EditorForce = false; TouchControls.Reset(); }
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator AndroidPlayStationStickKeepsGuestRunningAcrossNetworkCommands()
        {
            TouchControls.EditorForce = true;
            var pad = (Gamepad)InputSystem.AddDevice("DualShock4GamepadAndroid");
            GameObject floor = null;
            try
            {
                yield return StartHangoutForTest(18828);
                floor = SocialFloor();
                var local = NetworkPlayerCharacter.LocalPlayer;
                pad.MakeCurrent();
                local.TeleportServer(SocialSpot(0f, -12f), 0f);
                Aim(local, 0f, 8f);
                yield return GameSeconds(.2f);
                Vector3 start = local.transform.position;
                float finish = Time.time + 4f;
                int frame = 0;
                while (Time.time < finish)
                {
                    InputSystem.QueueStateEvent(pad, new AndroidGameControllerState().WithAxis(AndroidAxis.Y, -(.75f + .02f * Mathf.Sin(frame++ * .3f))));
                    yield return null;
                    Assert.IsFalse(local.IsDodging || local.IsKnockedDown, "a stick tilt must not turn into a click or interrupt movement");
                }
                Assert.Greater(local.transform.position.z - start.z, 18f, "a comfortable tilt should keep the guest running beyond the reported two-second cutoff");
                InputSystem.QueueStateEvent(pad, new AndroidGameControllerState());
                yield return GameSeconds(.2f);
                Vector3 stopped = local.transform.position;
                yield return GameSeconds(.5f);
                Assert.Less(Vector3.Distance(local.transform.position, stopped), .15f, "letting go must stop movement");
            }
            finally
            {
                if (floor != null) Object.Destroy(floor);
                InputSystem.RemoveDevice(pad);
                TouchControls.EditorForce = false; TouchControls.Reset();
            }
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator ControllerSprintKeepsGoingAfterReleasingL3()
        {
            var keys = new[] { GameplayAssistPreferences.ToggleSprintKey, GameplayAssistPreferences.ControllerSprintKey };
            var saved = keys.ToDictionary(k => k, k => PlayerPrefs.HasKey(k) ? PlayerPrefs.GetInt(k) : (int?)null);
            var sampler = new GameObject("Controller input sampler").AddComponent<ControllerComfortSampler>();
            try
            {
                GameplayAssistPreferences.ToggleSprint = false;
                GameplayAssistPreferences.ToggleControllerSprint = true;
                GameControls.ResetSprintToggle();
                yield return Send(new GamepadState { leftStick = new Vector2(0f, .75f) }.WithButton(GamepadButton.LeftStick));
                Assert.IsTrue(sampler.Latest.sprint);
                yield return Send(new GamepadState { leftStick = new Vector2(0f, .73f) });
                for (int i = 0; i < 180; i++)
                {
                    yield return null;
                    Assert.IsTrue(sampler.Latest.sprint, "one L3 click should keep sprinting with the pressure released");
                }
                yield return Send(new GamepadState { leftStick = new Vector2(0f, .75f) }.WithButton(GamepadButton.LeftStick));
                Assert.IsFalse(sampler.Latest.sprint, "a second click ends the sprint");
                Assert.IsFalse(GameplayAssistPreferences.ToggleSprint, "controller comfort must not change the keyboard setting");
                GameplayAssistPreferences.ToggleControllerSprint = false;
                GameControls.ResetSprintToggle();
                yield return Send(new GamepadState { leftStick = Vector2.up });
                Assert.IsFalse(sampler.Latest.sprint, "hold mode remains available");
            }
            finally
            {
                Object.Destroy(sampler.gameObject);
                foreach (var entry in saved)
                    if (entry.Value.HasValue) PlayerPrefs.SetInt(entry.Key, entry.Value.Value); else PlayerPrefs.DeleteKey(entry.Key);
                PlayerPrefs.Save(); GameplayAssistPreferences.Reload();
                GameControls.ResetSprintToggle();
            }
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator PlayStationSprintSurvivesLightSteeringAndTouchpadMouseEvents() =>
            CheckAndroidSprintContinuity("DualShock4GamepadAndroid");

        [UnityTest, Timeout(300000)]
        public IEnumerator GenericAndroidSprintSurvivesLightSteeringAndMouseEvents() =>
            CheckAndroidSprintContinuity("AndroidGamepadWithDpadAxes");

        [UnityTest, Timeout(300000)]
        public IEnumerator GenericButtonPadSprintSurvivesLightSteeringAndMouseEvents() =>
            CheckAndroidSprintContinuity("AndroidGamepadWithDpadButtons");

        private IEnumerator CheckAndroidSprintContinuity(string layout)
        {
            var keys = new[] { GameplayAssistPreferences.ToggleSprintKey, GameplayAssistPreferences.ControllerSprintKey };
            var saved = keys.ToDictionary(k => k, k => PlayerPrefs.HasKey(k) ? PlayerPrefs.GetInt(k) : (int?)null);
            var pad = (Gamepad)InputSystem.AddDevice(layout);
            var mouse = InputSystem.AddDevice<Mouse>();
            ControllerComfortSampler sampler = null;
            GameObject floor = null;
            TouchControls.EditorForce = true;
            void State(float tilt, bool clicked = false) => InputSystem.QueueStateEvent(pad,
                new AndroidGameControllerState().WithAxis(AndroidAxis.Y, -tilt).WithButton(AndroidKeyCode.ButtonThumbl, clicked));
            try
            {
                UnityEngine.SceneManagement.SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
                int port = layout == "DualShock4GamepadAndroid" ? 18829 : layout == "AndroidGamepadWithDpadAxes" ? 18830 : 18831;
                var start = SessionController.Instance.StartSoloAsync("NetworkTest", SoloRole.Hunter, SoloDifficulty.Normal, 1, (ushort)port);
                yield return Until(() => start.IsCompleted, "Controller sprint test host did not start");
                Assert.IsTrue(start.Result.success, start.Result.errorMessage);
                yield return Until(() => MatchStateNetwork.Instance != null && MatchStateNetwork.Instance.IsSpawned &&
                    MatchStateNetwork.Instance.Phase.Value == MatchPhase.Playing && NetworkPlayerCharacter.LocalPlayer != null, "Controller sprint scene did not start");
                var local = NetworkPlayerCharacter.LocalPlayer;
                Assert.AreEqual(PlayerRole.Hunter, local.Role.Value);
                sampler = new GameObject("Android controller sprint sampler").AddComponent<ControllerComfortSampler>();
                floor = SocialFloor(); floor.transform.localScale = new Vector3(40f, 1f, 100f); Physics.SyncTransforms();
                local.TeleportServer(SocialSpot(0f, -20f), 0f); Aim(local, 0f, 8f);
                GameplayAssistPreferences.ToggleSprint = false;
                GameplayAssistPreferences.ToggleControllerSprint = true;
                GameControls.ResetSprintToggle();
                pad.MakeCurrent(); State(0f);
                yield return GameSeconds(.2f);
                State(.75f, true);
                yield return GameSeconds(.2f);
                Assert.IsTrue(sampler.Latest.sprint, layout + ": the L3 click must start sprinting");
                State(.75f);
                yield return GameSeconds(.2f);
                float until = Time.time + 4f;
                int frame = 0;
                while (Time.time < until)
                {
                    // Light direction input, still outside the stick deadzone. A controller touchpad may also emit mouse
                    // deltas here: neither event is a request to cancel the controller's clicked sprint.
                    State(.22f + .01f * Mathf.Sin(frame++ * .3f));
                    InputSystem.QueueStateEvent(mouse, new MouseState { delta = new Vector2(8f, 0f) });
                    yield return null;
                    Assert.IsTrue(sampler.Latest.sprint, layout + ": light steering or prompt-device changes cancelled sprint");
                }
                Aim(local, 0f, 8f);
                State(.75f); yield return GameSeconds(.3f);
                Assert.IsTrue(sampler.Latest.sprint, "full running input must resume without another click");
                Assert.IsTrue(local.IsSprinting.Value, "the live character must resume sprinting after switching back from touch/mouse prompts");
                State(.75f, true); yield return GameSeconds(.2f);
                Assert.IsFalse(sampler.Latest.sprint, "an intentional second click stops sprinting");
                State(.75f); yield return GameSeconds(.2f);
                State(.75f, true);
                yield return GameSeconds(.2f);
                Assert.IsTrue(sampler.Latest.sprint, "a new click starts the next sprint");
                until = Time.time + 2f;
                while (Time.time < until)
                {
                    State(.75f, true); yield return null;
                    Assert.IsTrue(sampler.Latest.sprint, "keeping L3 held must not repeatedly toggle sprint");
                }
                State(0f); yield return GameSeconds(SprintToggleRules.StopGrace + .15f);
                Assert.IsFalse(sampler.Latest.sprint, "a deliberate stop ends the sprint");
            }
            finally
            {
                if (sampler != null) Object.Destroy(sampler.gameObject);
                if (floor != null) Object.Destroy(floor);
                InputSystem.RemoveDevice(pad); InputSystem.RemoveDevice(mouse);
                TouchControls.EditorForce = false; TouchControls.Reset();
                foreach (var entry in saved)
                    if (entry.Value.HasValue) PlayerPrefs.SetInt(entry.Key, entry.Value.Value); else PlayerPrefs.DeleteKey(entry.Key);
                PlayerPrefs.Save(); GameplayAssistPreferences.Reload(); GameControls.ResetSprintToggle();
            }
        }
    }
}
#endif
