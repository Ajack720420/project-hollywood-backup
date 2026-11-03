using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.LowLevel;

namespace ProjectHollywood.Player
{
    /// <summary>
    /// Generic PC controllers (GenericPadRules): every HID joystick that looks like a pad gets a virtual standard gamepad,
    /// fed from it before each input update, so the whole game (GameControls, prompts, the touch-screen takeover) treats it
    /// like an Xbox or PlayStation pad. XInput pads and Sony's own pads already are gamepads and are left alone.
    /// </summary>
    public static class GenericPadBridge
    {
        private sealed class Link
        {
            public InputDevice source;
            public Gamepad pad;
            public ButtonControl[] buttons;   // by HID button number, index 0 unused
            public Vector2Control stick, hat;
            public AxisControl z, rz, rx, ry;
            public bool[] down;
        }

        private static readonly List<Link> Links = new List<Link>();
        private static bool _hooked;

        /// <summary>The virtual pad standing in for a generic controller, or null (tests and diagnostics).</summary>
        public static Gamepad PadFor(InputDevice source)
        {
            foreach (var link in Links) if (link.source == source) return link.pad;
            return null;
        }

        /// <summary>Starts watching for generic pads (once; at startup in the game, by hand in edit-mode tests).</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        public static void Hook()
        {
            if (_hooked) return;
            _hooked = true;
            InputSystem.onDeviceChange += OnDeviceChange;
            InputSystem.onBeforeUpdate += Pump;
            foreach (var device in InputSystem.devices.ToArray()) Consider(device);
        }

        private static void OnDeviceChange(InputDevice device, InputDeviceChange change)
        {
            if (change == InputDeviceChange.Added || change == InputDeviceChange.Reconnected) Consider(device);
            else if (change == InputDeviceChange.Removed || change == InputDeviceChange.Disconnected) Drop(device);
        }

        private static void Consider(InputDevice device)
        {
            // Only HID joysticks: an XInput or Sony pad is already a Gamepad, and our own virtual pads aren't joysticks.
            if (!(device is Joystick) || device.description.interfaceName != "HID" || PadFor(device) != null) return;
            var buttons = new List<ButtonControl> { null, device.TryGetChildControl<ButtonControl>("trigger") };
            for (int n = 2; n <= 16; n++) buttons.Add(device.TryGetChildControl<ButtonControl>("button" + n));
            int count = 0;
            foreach (var b in buttons) if (b != null) count++;
            var stick = device.TryGetChildControl<Vector2Control>("stick");
            if (!GenericPadRules.LooksLikeGamepad(count, stick != null)) return;
            // Named after the maker and product, so the prompts still find a Sony pad on this route (ControllerRules.IsPlayStation).
            string name = $"{device.description.manufacturer} {device.description.product}".Trim();
            if (name.Length == 0) name = "Generic Controller";
            var link = new Link
            {
                source = device, buttons = buttons.ToArray(), stick = stick,
                hat = device.TryGetChildControl<Vector2Control>("hat"),
                z = device.TryGetChildControl<AxisControl>("z"), rz = device.TryGetChildControl<AxisControl>("rz"),
                rx = device.TryGetChildControl<AxisControl>("rx"), ry = device.TryGetChildControl<AxisControl>("ry"),
                pad = InputSystem.AddDevice<Gamepad>(name.Replace('/', ' ')),
            };
            link.down = new bool[link.buttons.Length];
            Links.Add(link);
            Debug.Log($"[GenericPad] {name} ({count} buttons) plays as a standard gamepad");
        }

        private static void Drop(InputDevice device)
        {
            for (int i = Links.Count - 1; i >= 0; i--)
            {
                if (Links[i].source != device) continue;
                if (Links[i].pad != null && Links[i].pad.added) InputSystem.RemoveDevice(Links[i].pad);
                Links.RemoveAt(i);
            }
        }

        // Copies each generic pad onto its gamepad; queued here, the state lands in the same input update.
        private static void Pump()
        {
            for (int i = Links.Count - 1; i >= 0; i--)
            {
                var link = Links[i];
                if (link.source == null || !link.source.added || link.pad == null || !link.pad.added) { Links.RemoveAt(i); continue; }
                for (int n = 1; n < link.buttons.Length; n++) link.down[n] = link.buttons[n] != null && link.buttons[n].isPressed;
                var f = GenericPadRules.Map(link.down, link.stick.ReadValue(), link.hat != null ? link.hat.ReadValue() : Vector2.zero,
                    Read(link.z), Read(link.rz), Read(link.rx), Read(link.ry));
                var state = new GamepadState { leftStick = f.left, rightStick = f.right, leftTrigger = f.leftPull, rightTrigger = f.rightPull }
                    .WithButton(GamepadButton.South, f.south).WithButton(GamepadButton.East, f.east)
                    .WithButton(GamepadButton.West, f.west).WithButton(GamepadButton.North, f.north)
                    .WithButton(GamepadButton.LeftShoulder, f.leftShoulder).WithButton(GamepadButton.RightShoulder, f.rightShoulder)
                    .WithButton(GamepadButton.Select, f.select).WithButton(GamepadButton.Start, f.start)
                    .WithButton(GamepadButton.LeftStick, f.leftStick).WithButton(GamepadButton.RightStick, f.rightStick)
                    .WithButton(GamepadButton.DpadUp, f.dpad.y > .5f).WithButton(GamepadButton.DpadDown, f.dpad.y < -.5f)
                    .WithButton(GamepadButton.DpadLeft, f.dpad.x < -.5f).WithButton(GamepadButton.DpadRight, f.dpad.x > .5f);
                InputSystem.QueueStateEvent(link.pad, state);
            }
        }

        private static float? Read(AxisControl axis) => axis != null ? axis.ReadValue() : (float?)null;
    }
}
