#if UNITY_EDITOR
using NUnit.Framework;
using ProjectHollywood.Config;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Android.LowLevel;
using UnityEngine.InputSystem.LowLevel;

namespace ProjectHollywood.Editor.Tests
{
    public sealed class AndroidControllerInputTests
    {
        private InputSettings _original, _settings;
        private bool _touch;

        [SetUp]
        public void Prepare()
        {
            _original = InputSystem.settings;
            _settings = Object.Instantiate(_original);
            _settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            _settings.SetInternalFeatureFlag("RUN_PLAYER_UPDATES_IN_EDIT_MODE", true);
            InputSystem.settings = _settings;
            _touch = TouchControls.EditorForce;
            TouchControls.EditorForce = true;
            GameControls.ResetDevice(); GameControls.ResetSprintToggle();
        }

        [TearDown]
        public void Restore()
        {
            TouchControls.EditorForce = _touch; TouchControls.Reset();
            GameControls.ResetDevice(); GameControls.ResetSprintToggle();
            InputSystem.settings = _original;
            Object.DestroyImmediate(_settings);
        }

        [TestCase("DualShock4GamepadAndroid")]
        [TestCase("AndroidGamepadWithDpadAxes")]
        [TestCase("AndroidGamepadWithDpadButtons")]
        public void AndroidLayoutsKeepNormalTiltRunningInAllDirections(string layout)
        {
            var pad = (Gamepad)InputSystem.AddDevice(layout);
            try
            {
                pad.MakeCurrent();
                var settings = new PlayerSettingsData();
                for (int direction = 0; direction < 8; direction++)
                {
                    float angle = direction * 45f * Mathf.Deg2Rad;
                    var expected = new Vector2(Mathf.Sin(angle), Mathf.Cos(angle));
                    for (int frame = 0; frame < 120; frame++)
                    {
                        float tilt = .75f + Mathf.Sin(frame * .25f) * .02f;
                        var state = new AndroidGameControllerState().WithAxis(AndroidAxis.X, expected.x * tilt)
                            .WithAxis(AndroidAxis.Y, -expected.y * tilt);
                        InputSystem.QueueStateEvent(pad, state); InputSystem.Update(); GameControls.UpdateDevice();
                        var input = GameControls.Read(settings, 1f / 60f, false);
                        Assert.Greater(input.move.magnitude, .96f, "relaxed pressure must not drop the run");
                        Assert.Greater(Vector2.Dot(input.move.normalized, expected), .999f, "Android Y inversion must preserve direction");
                        Assert.IsFalse(pad.leftStickButton.isPressed, "movement does not require clicking L3");
                        Assert.IsTrue(GameControls.UsingController);
                        Assert.IsFalse(TouchControls.Active, "touch controls must not take over a held controller");
                    }
                }
                InputSystem.QueueStateEvent(pad, new AndroidGameControllerState()); InputSystem.Update();
                Assert.AreEqual(Vector2.zero, GameControls.Read(settings, .02f, false).move, "release stops immediately");
            }
            finally { InputSystem.RemoveDevice(pad); }
        }

        [Test]
        public void AndroidPlayStationLookKeepsItsDirectionAndAnalogPrecision()
        {
            var pad = (Gamepad)InputSystem.AddDevice("DualShock4GamepadAndroid");
            try
            {
                pad.MakeCurrent();
                InputSystem.QueueStateEvent(pad, new AndroidGameControllerState().WithAxis(AndroidAxis.Z, .5f).WithAxis(AndroidAxis.Rz, -.5f));
                InputSystem.Update(); GameControls.UpdateDevice();
                var input = GameControls.Read(new PlayerSettingsData(), .02f, false);
                Assert.Greater(input.look.x, 0f); Assert.Greater(input.look.y, 0f);
                Assert.Less(input.look.magnitude, 180f * .02f, "look must keep its precision curve rather than movement's early full speed");
                Assert.IsTrue(GameControls.PlayStation);
            }
            finally { InputSystem.RemoveDevice(pad); }
        }

        [Test]
        public void AReconnectedPlayStationPadKeepsAHeldStickAheadOfTouchpadMouseEvents()
        {
            var first = (Gamepad)InputSystem.AddDevice("DualShock4GamepadAndroid");
            Gamepad replacement = null;
            var mouse = InputSystem.AddDevice<Mouse>();
            try
            {
                first.MakeCurrent();
                InputSystem.QueueStateEvent(first, new AndroidGameControllerState()); InputSystem.Update(); GameControls.UpdateDevice();
                InputSystem.RemoveDevice(first);
                replacement = (Gamepad)InputSystem.AddDevice("DualShock4GamepadAndroid"); replacement.MakeCurrent();
                InputSystem.QueueStateEvent(replacement, new AndroidGameControllerState().WithAxis(AndroidAxis.Y, -.75f));
                InputSystem.Update(); GameControls.UpdateDevice();
                Assert.IsTrue(GameControls.UsingController, "a disconnected pad must not prevent its replacement taking over");
                InputSystem.QueueStateEvent(mouse, new MouseState { delta = new Vector2(8f, 0f) });
                InputSystem.Update(); GameControls.UpdateDevice();
                Assert.IsTrue(GameControls.UsingController, "touchpad mouse movement must not steal a deliberately held stick");
                Assert.That(GameControls.Read(new PlayerSettingsData(), .02f, false).move.y, Is.EqualTo(1f).Within(.0001f));
            }
            finally
            {
                if (first.added) InputSystem.RemoveDevice(first);
                if (replacement != null) InputSystem.RemoveDevice(replacement);
                InputSystem.RemoveDevice(mouse);
            }
        }
    }
}
#endif
