#if UNITY_EDITOR
using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Config;
using ProjectHollywood.Player;
using ProjectHollywood.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;

namespace ProjectHollywood.Editor.Tests
{
    public sealed class ControllerMenuTests
    {
        private InputSettings _originalInputSettings, _testInputSettings;
        [SetUp]
        public void ConfigureSimulatedInput()
        {
            _originalInputSettings=InputSystem.settings;
            _testInputSettings=Object.Instantiate(_originalInputSettings);
            _testInputSettings.backgroundBehavior=InputSettings.BackgroundBehavior.IgnoreFocus;
            _testInputSettings.SetInternalFeatureFlag("RUN_PLAYER_UPDATES_IN_EDIT_MODE",true);
            InputSystem.settings=_testInputSettings;
        }
        [TearDown]
        public void RestoreInputSettings()
        {
            InputSystem.settings=_originalInputSettings;
            Object.DestroyImmediate(_testInputSettings);
        }
        [Test]
        public void StickDeadzoneRemovesDriftAndPreservesAnalogSpeed()
        {
            Assert.AreEqual(Vector2.zero, GameControls.Deadzone(new Vector2(.1f, .05f), .15f));
            var half = GameControls.Deadzone(new Vector2(0, .575f), .15f);
            Assert.That(half.y, Is.EqualTo(.5f).Within(.001f));
            Assert.That(GameControls.Deadzone(Vector2.one, .15f).magnitude, Is.EqualTo(1).Within(.001f));
            Assert.That(GameControls.Deadzone(new Vector2(0, .575f), .15f, true).y, Is.LessThan(half.y));
            Assert.AreEqual(Vector2.zero, GameControls.Deadzone(new Vector2(float.NaN, 1), .15f));
        }

        [Test]
        public void CorruptPreferencesCannotEscapeSupportedRanges()
        {
            var settings = new PlayerSettingsData { preset=99, renderScale=float.NaN, shadows=-1, antiAliasing=10, textureLimit=-3,
                frameLimit=999, fieldOfView=float.PositiveInfinity, lookSensitivity=-10, stickDeadzone=1 };
            settings.Sanitize();
            Assert.AreEqual(3, settings.preset); Assert.AreEqual(1, settings.renderScale);
            Assert.AreEqual(0, settings.shadows); Assert.AreEqual(PlayerSettingsData.TemporalAntiAliasing, settings.antiAliasing); Assert.AreEqual(0, settings.textureLimit);
            Assert.AreEqual(60, settings.frameLimit); Assert.AreEqual(60, settings.fieldOfView);
            Assert.AreEqual(60, settings.lookSensitivity); Assert.AreEqual(.35f, settings.stickDeadzone);
        }

        [TestCase(0, .8f, 0, 1)]
        [TestCase(1, 1f, 1, 0)]
        [TestCase(2, 1f, 2, 0)]
        public void GraphicsPresetsActuallyChangeRenderCost(int preset, float scale, int shadows, int textures)
        {
            var settings = new PlayerSettingsData(); settings.SetPreset(preset);
            Assert.AreEqual(scale, settings.renderScale); Assert.AreEqual(shadows, settings.shadows); Assert.AreEqual(textures, settings.textureLimit);
            Assert.AreEqual(new[] { 1, 2, 3 }[preset], settings.QualityLevel, "each preset uses the Unity quality level of the same name");
        }

        [Test]
        public void FreshSettingsDefaultToMedium()
        {
            var settings = new PlayerSettingsData();
            Assert.AreEqual(PlayerSettingsData.MediumPreset, settings.preset);
            var medium = new PlayerSettingsData(); medium.SetPreset(PlayerSettingsData.MediumPreset);
            Assert.AreEqual(medium.renderScale, settings.renderScale); Assert.AreEqual(medium.shadows, settings.shadows);
            Assert.AreEqual(medium.antiAliasing, settings.antiAliasing); Assert.AreEqual(medium.textureLimit, settings.textureLimit);
            Assert.AreEqual("Medium", PlayerSettingsData.PresetNames[settings.preset]);
        }

        [Test]
        public void ControllerBindingsCoverEveryGameplayActionAndLookUsesTime()
        {
            var pad = InputSystem.AddDevice<Gamepad>();
            try
            {
                pad.MakeCurrent();
                var settings = new PlayerSettingsData();
                InputSystem.QueueStateEvent(pad, new GamepadState()); InputSystem.Update();
                GameControls.Read(settings, .5f, false);
                var state = new GamepadState { leftStick=new Vector2(.5f, .5f), rightStick=Vector2.right, leftTrigger=1, rightTrigger=1 }
                    .WithButton(GamepadButton.South).WithButton(GamepadButton.East).WithButton(GamepadButton.West).WithButton(GamepadButton.North)
                    .WithButton(GamepadButton.LeftShoulder).WithButton(GamepadButton.RightShoulder)
                    .WithButton(GamepadButton.LeftStick).WithButton(GamepadButton.RightStick).WithButton(GamepadButton.Select)
                    .WithButton(GamepadButton.DpadUp).WithButton(GamepadButton.DpadDown).WithButton(GamepadButton.DpadLeft).WithButton(GamepadButton.DpadRight);
                InputSystem.QueueStateEvent(pad, state); InputSystem.Update();
                var input = GameControls.Read(settings, .5f, false);
                Assert.IsTrue(input.jump, "Jump"); Assert.IsTrue(input.crouch, "Crouch"); Assert.IsTrue(input.interact, "Interact");
                Assert.IsTrue(input.padSwing, "Swing"); Assert.IsTrue(input.padFire, "Fire"); Assert.IsTrue(input.padItem, "Bottle / dodge"); Assert.IsTrue(input.padFocus, "Lock on / aim");
                Assert.IsTrue(input.sprint, "Sprint"); Assert.IsTrue(input.reveal, "Reveal"); Assert.IsFalse(input.cloak, "The shades are on the wheel");
                Assert.IsTrue(input.heal, "Heal"); Assert.IsTrue(input.spray, "Spray"); Assert.IsTrue(input.rush, "Rush");
                Assert.IsTrue(input.flashlight, "Flashlight"); Assert.IsTrue(input.spectate, "Spectate");
                Assert.Greater(input.move.magnitude, 0); Assert.LessOrEqual(input.move.magnitude, 1);
                Assert.That(input.look.x, Is.EqualTo(settings.lookSensitivity * .5f).Within(.01f));
                Assert.That(GameControls.Read(settings, .25f, false).look.x, Is.EqualTo(input.look.x * .5f).Within(.01f));
            }
            finally { InputSystem.RemoveDevice(pad); GameControls.ResetDevice(); }
        }

        [Test]
        public void InvertedStickAndDeviceDisconnectAreHandled()
        {
            var pad = InputSystem.AddDevice<Gamepad>();
            try
            {
                pad.MakeCurrent();
                // A new pad's sticks rest where they are (ControllerRules.StickMovedFrom): settle it centred, then push.
                InputSystem.QueueStateEvent(pad, new GamepadState()); InputSystem.Update(); GameControls.UpdateDevice();
                InputSystem.QueueStateEvent(pad, new GamepadState { rightStick=Vector2.up }); InputSystem.Update();
                GameControls.UpdateDevice(); Assert.IsTrue(GameControls.UsingController);
                Assert.Less(GameControls.Read(new PlayerSettingsData { invertLookY=true }, .1f, false).look.y, 0);
            }
            finally { InputSystem.RemoveDevice(pad); GameControls.ResetDevice(); }
        }

        [Test]
        public void MenuNavigationSkipsHiddenAndDisabledChoicesAndKeepsSettingsAdjustable()
        {
            var root = new GameObject("Navigation test", typeof(RectTransform));
            var systemObject = new GameObject("Test EventSystem", typeof(EventSystem));
            try
            {
                var first = new GameObject("First", typeof(RectTransform), typeof(Button)).GetComponent<Button>(); first.transform.SetParent(root.transform);
                var hidden = new GameObject("Hidden", typeof(RectTransform), typeof(Button)).GetComponent<Button>(); hidden.transform.SetParent(root.transform); hidden.gameObject.SetActive(false);
                var disabled = new GameObject("Disabled", typeof(RectTransform), typeof(Button)).GetComponent<Button>(); disabled.transform.SetParent(root.transform); disabled.interactable=false;
                var row = new GameObject("Setting", typeof(RectTransform), typeof(OptionStepper)).GetComponent<OptionStepper>(); row.transform.SetParent(root.transform);
                int changed = 0; row.adjust = d => changed += d;
                UiNavigation.Wire(root.transform, "Setting", false);
                Assert.AreEqual(row, first.navigation.selectOnDown); Assert.AreEqual(first, row.navigation.selectOnDown);
                row.OnMove(new AxisEventData(systemObject.GetComponent<EventSystem>()) { moveDir=MoveDirection.Left });
                Assert.AreEqual(-1, changed);
                row.OnSubmit(new BaseEventData(systemObject.GetComponent<EventSystem>())); Assert.AreEqual(0, changed);
                Assert.IsNull(row.navigation.selectOnLeft);
            }
            finally { Object.DestroyImmediate(root); Object.DestroyImmediate(systemObject); }
        }
    }
}
#endif
