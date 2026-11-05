#if UNITY_EDITOR
using NUnit.Framework;
using ProjectHollywood.Config;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace ProjectHollywood.Editor.Tests
{
    public sealed class YNArsenalControlsTests
    {
        private InputSettings _original, _test;
        [SetUp] public void Setup()
        {
            _original = InputSystem.settings; _test = Object.Instantiate(_original);
            _test.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            _test.SetInternalFeatureFlag("RUN_PLAYER_UPDATES_IN_EDIT_MODE", true); InputSystem.settings = _test;
        }
        [TearDown] public void Teardown() { InputSystem.settings = _original; Object.DestroyImmediate(_test); }

        [Test] public void ControllerNorthCyclesWithoutFiringOrReplacingExistingActions()
        {
            var pad = InputSystem.AddDevice<Gamepad>();
            try
            {
                InputSystem.QueueStateEvent(pad, new GamepadState()); InputSystem.Update();
                InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(GamepadButton.North)); InputSystem.Update();
                var pressed = YNArsenalControls.Read(10f); var existing = GameControls.Read(new PlayerSettingsData(), .02f, false);
                Assert.IsFalse(pressed.cycleWeapon, "a tap cycles on release, so a hold can be the weapon wheel");
                Assert.IsFalse(existing.attack); Assert.IsFalse(existing.jump); Assert.IsFalse(existing.interact);
                Assert.IsFalse(existing.oilGun); Assert.IsFalse(existing.spray); Assert.IsFalse(existing.rush);
                InputSystem.QueueStateEvent(pad, new GamepadState()); InputSystem.Update();
                var arsenal = YNArsenalControls.Read(10.1f);
                Assert.IsTrue(arsenal.cycleWeapon); Assert.IsFalse(arsenal.wheelHeld); Assert.IsFalse(arsenal.wheelReleased); Assert.IsFalse(arsenal.quickTime); Assert.AreEqual(-1, arsenal.slot);
            }
            finally { InputSystem.RemoveDevice(pad); }
        }

        [Test] public void HoldingNorthIsTheWeaponWheelNotACycle()
        {
            var pad = InputSystem.AddDevice<Gamepad>();
            try
            {
                InputSystem.QueueStateEvent(pad, new GamepadState()); InputSystem.Update();
                InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(GamepadButton.North)); InputSystem.Update();
                Assert.IsFalse(YNArsenalControls.Read(20f).wheelHeld);
                InputSystem.Update();
                Assert.IsTrue(YNArsenalControls.Read(20f + ProjectHollywood.Gameplay.WeaponWheelRules.HoldSeconds + .01f).wheelHeld, "held long enough");
                InputSystem.Update();
                Assert.IsTrue(YNArsenalControls.Read(21f).wheelHeld, "for as long as it's held");
                InputSystem.QueueStateEvent(pad, new GamepadState()); InputSystem.Update();
                var letGo = YNArsenalControls.Read(21.1f);
                Assert.IsFalse(letGo.cycleWeapon, "letting go of a hold doesn't also cycle");
                Assert.IsTrue(letGo.wheelReleased, "it picks what's lit");
            }
            finally { InputSystem.RemoveDevice(pad); }
        }
        [Test] public void KeyboardSelectionAndQuickAbilitiesAreDistinct()
        {
            var keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                InputSystem.QueueStateEvent(keyboard, new KeyboardState()); InputSystem.Update();
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Digit3, Key.X, Key.Y)); InputSystem.Update();
                var input = YNArsenalControls.Read(); Assert.AreEqual(2, input.slot);
                Assert.IsTrue(input.switchMode); Assert.IsTrue(input.quickTime);
            }
            finally { InputSystem.RemoveDevice(keyboard); }
        }
        [TestCase(false, "Y")] [TestCase(true, "Triangle")]
        public void ControllerLabelsMatchNorthButton(bool playStation, string expected) =>
            Assert.AreEqual(expected, YNArsenalControls.NorthLabel(playStation));
    }
}
#endif
