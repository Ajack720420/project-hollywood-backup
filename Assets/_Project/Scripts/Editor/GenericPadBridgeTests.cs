#if UNITY_EDITOR
using System.Text;
using NUnit.Framework;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.Layouts;
using UnityEngine.InputSystem.LowLevel;

namespace ProjectHollywood.Editor.Tests
{
    // A generic PC controller (a HID joystick, not XInput) plays as a standard gamepad through GenericPadBridge.
    public sealed class GenericPadBridgeTests
    {
        const string Layout = "PHTestGenericHidPad", Product = "PH Test Generic Pad";

        // What Unity's HID fallback builds for a cheap USB pad: a stick, "trigger" + button2..12, Z/Rz and a hat.
        static string LayoutJson()
        {
            var json = new StringBuilder("{\"name\":\"" + Layout + "\",\"type\":\"UnityEngine.InputSystem.Joystick, Unity.InputSystem\",\"format\":\"CUST\",\"controls\":[");
            json.Append("{\"name\":\"stick\",\"layout\":\"Stick\",\"usage\":\"Primary2DMotion\",\"offset\":0,\"format\":\"VEC2\"},");
            json.Append("{\"name\":\"trigger\",\"layout\":\"Button\",\"usage\":\"PrimaryTrigger\",\"offset\":8,\"bit\":0,\"format\":\"BIT\"},");
            for (int n = 2; n <= 12; n++) json.Append($"{{\"name\":\"button{n}\",\"layout\":\"Button\",\"offset\":8,\"bit\":{n - 1},\"format\":\"BIT\"}},");
            json.Append("{\"name\":\"z\",\"layout\":\"Axis\",\"offset\":12,\"format\":\"FLT\"},");
            json.Append("{\"name\":\"rz\",\"layout\":\"Axis\",\"offset\":16,\"format\":\"FLT\"},");
            json.Append("{\"name\":\"hat\",\"layout\":\"Dpad\",\"usage\":\"Hatswitch\",\"offset\":20,\"format\":\"BIT\",\"sizeInBits\":4}");
            return json.Append("]}").ToString();
        }

        static void Press(InputDevice device, params (string control, float value)[] values)
        {
            using (StateEvent.From(device, out var ptr))
            {
                foreach (var (control, value) in values) device.GetChildControl<InputControl<float>>(control).WriteValueIntoEvent(value, ptr);
                InputSystem.QueueEvent(ptr);
            }
            InputSystem.Update();   // the joystick's new state
            InputSystem.Update();   // the bridge copies it onto the gamepad before this update
        }

        [Test]
        public void AGenericHidPadPlaysAsAStandardGamepad()
        {
            InputSystem.RegisterLayout(LayoutJson(), Layout, new InputDeviceMatcher().WithInterface("HID").WithProduct(Product));
            GenericPadBridge.Hook();
            InputDevice joystick = null;
            try
            {
                joystick = InputSystem.AddDevice(new InputDeviceDescription { interfaceName = "HID", product = Product, manufacturer = "Acme" });
                Assert.IsInstanceOf<Joystick>(joystick, "the test pad should arrive as Unity's HID joystick");
                var pad = GenericPadBridge.PadFor(joystick);
                Assert.IsNotNull(pad, "no standard gamepad stood in for the generic pad");
                Assert.IsTrue(pad.name.Contains("Acme"), pad.name);

                // Button 2 is Cross / A, 10 Start, 7 and 8 the triggers; Rz up is negative on a HID pad.
                Press(joystick, ("button2", 1f), ("button10", 1f), ("button7", 1f), ("button8", 1f), ("stick/x", .6f), ("z", .5f), ("rz", -.5f));
                Assert.IsTrue(pad.buttonSouth.isPressed, "button 2 should be Cross / A");
                Assert.IsFalse(pad.buttonEast.isPressed);
                Assert.IsTrue(pad.startButton.isPressed, "button 10 should be Start");
                Assert.AreEqual(1f, pad.leftTrigger.ReadValue(), .01f);
                Assert.AreEqual(1f, pad.rightTrigger.ReadValue(), .01f);
                Assert.Greater(pad.leftStick.ReadValue().x, .3f);
                Assert.Greater(pad.rightStick.ReadValue().y, .3f, "pushing the right stick up should read up");
                Assert.IsTrue(GameControls.TriggerHeld(pad, true), "the game's trigger read sees the pull");
                Assert.IsFalse(GameControls.PlayStation && Gamepad.current == pad, "a generic pad keeps Xbox names");

                Press(joystick, ("button2", 0f), ("button10", 0f), ("button7", 0f), ("button8", 0f), ("hat/up", 1f));
                Assert.IsFalse(pad.buttonSouth.isPressed);
                Assert.IsTrue(pad.dpad.up.isPressed, "the hat should be the d-pad");

                InputSystem.RemoveDevice(joystick); joystick = null;
                Assert.IsFalse(pad.added, "unplugging the generic pad should remove its stand-in");
            }
            finally
            {
                if (joystick != null) InputSystem.RemoveDevice(joystick);
                InputSystem.RemoveLayout(Layout);
                GameControls.ResetDevice();
            }
        }
    }
}
#endif
