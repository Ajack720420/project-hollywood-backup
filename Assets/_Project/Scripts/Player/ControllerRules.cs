using System.Globalization;
using System.Text;
using UnityEngine;

namespace ProjectHollywood.Player
{
    /// <summary>
    /// Controllers on Android phones and tablets (GameControls), kept free of the Input System so the headless tests can
    /// check them.
    /// </summary>
    public static class ControllerRules
    {
        /// <summary>
        /// Some controllers also send Android's Back key for B (Android's fallback when a press goes unhandled), and it
        /// arrives as Escape a frame or two after B. On a phone, an Escape this soon after B is the controller's echo.
        /// </summary>
        public const float PadBackWindow = .3f;

        /// <summary>
        /// Is this Escape the system Back (the keyboard's Esc, Android's Back gesture or button), rather than the echo of a
        /// controller's B? Desktop keeps every Escape.
        /// </summary>
        public static bool IsSystemBack(bool escapePressed, bool phone, bool eastPressedThisFrame, float secondsSinceEast) =>
            escapePressed && !(phone && (eastPressedThisFrame || secondsSinceEast < PadBackWindow));

        /// <summary>
        /// A controller just became the current one (connected, or already there at start): on a touch screen it takes over
        /// at once, without waiting for a press. Desktop waits for the pad to be used, so one lying on the desk doesn't take
        /// the keyboard and mouse's prompts away. Swapping one controller for another changes nothing.
        /// </summary>
        public static bool TakeOverOnConnect(bool touchScreen, bool hadPad, bool hasPad) => touchScreen && hasPad && !hadPad;

        /// <summary>Sony's USB vendor id (DualShock 4, DualSense, DualSense Edge).</summary>
        public const int SonyVendorId = 0x054C;

        /// <summary>
        /// Does this pad have PlayStation buttons (Cross, Circle, L2, Options...)? Unity names the layout only for some: on
        /// Android a DualSense becomes "DualShock4GamepadAndroid" only when it reports one exact set of axes, and a plain
        /// "AndroidGamepad..." otherwise, so the maker and name in the device description count too.
        /// </summary>
        public static bool IsPlayStation(string layout, string product, string manufacturer, string capabilities)
        {
            if (Has(layout, "DualShock") || Has(layout, "DualSense")) return true;
            foreach (var name in new[] { product, manufacturer })
                if (Has(name, "DualSense") || Has(name, "DualShock") || Has(name, "PlayStation") || Has(name, "Sony")) return true;
            // The capabilities are JSON from the platform (Android's and HID's both carry "vendorId").
            return !string.IsNullOrEmpty(capabilities) &&
                System.Text.RegularExpressions.Regex.IsMatch(capabilities, "\"vendorId\"\\s*:\\s*" + SonyVendorId + "(?![0-9])");
        }

        private static bool Has(string text, string word) =>
            !string.IsNullOrEmpty(text) && text.IndexOf(word, System.StringComparison.OrdinalIgnoreCase) >= 0;

        /// <summary>How far a stick has to move from where it rested to count as the controller being picked up.</summary>
        public const float StickPickUp = .2f;

        /// <summary>
        /// Has a stick moved since the player last used something else? Measured from where it rested then rather than from
        /// the centre, so a drifting stick lying on the table doesn't keep taking the game back from the touch controls.
        /// </summary>
        public static bool StickMovedFrom(Vector2 value, Vector2 rest) => (value - rest).sqrMagnitude > StickPickUp * StickPickUp;

        /// <summary>Full movement at a comfortable three-quarter push, with analog walking below it.</summary>
        public const float FullMoveTilt = .75f;

        public static Vector2 MoveStick(Vector2 raw, float deadzone) => Stick(raw, deadzone, FullMoveTilt);

        /// <summary>One radial deadzone. Looking keeps the full stick range and its optional precision curve.</summary>
        public static Vector2 Stick(Vector2 raw, float deadzone, float fullTilt = 1f, bool precision = false)
        {
            if (float.IsNaN(raw.x) || float.IsNaN(raw.y) || float.IsInfinity(raw.x) || float.IsInfinity(raw.y)) return Vector2.zero;
            if (float.IsNaN(deadzone) || float.IsInfinity(deadzone)) deadzone = .15f;
            deadzone = Mathf.Clamp(deadzone, .05f, .35f);
            fullTilt = Mathf.Clamp(fullTilt, deadzone + .05f, 1f);
            float magnitude = raw.magnitude;
            if (float.IsInfinity(magnitude) || magnitude <= deadzone) return Vector2.zero;
            float scaled = Mathf.Clamp01((magnitude - deadzone) / (fullTilt - deadzone));
            if (precision) scaled = Mathf.Pow(scaled, 1.5f);
            return raw / magnitude * scaled;
        }

        public const string LeftTriggerAxis = "leftTriggerAxis", RightTriggerAxis = "rightTriggerAxis";
        public const string LeftTriggerButton = "leftTriggerButton", RightTriggerButton = "rightTriggerButton";

        /// <summary>The Input System's Android gamepad layouts; every one reads its triggers the same way.</summary>
        public static readonly string[] AndroidGamepadLayouts =
            { "AndroidGamepad", "AndroidGamepadWithDpadAxes", "AndroidGamepadWithDpadButtons", "DualShock4GamepadAndroid", "XboxOneGamepadAndroid" };

        /// <summary>Byte offset of an axis in the Android controller state: the button bits come first, then one float per axis.</summary>
        public static int AndroidAxisOffset(int maxButtons, int axis) => 4 * ((maxButtons + 31) / 32) + 4 * axis;

        /// <summary>
        /// A layout override that gives Android gamepads the triggers' other two readings. Unity reads LT and RT from the
        /// brake and gas axes only; many controllers report them on the trigger axes, or as L2 / R2 buttons, instead, and on
        /// those ATTACK and the oil gun / freeze ray would never fire. GameControls counts all three as one trigger.
        /// </summary>
        public static string AndroidTriggerOverride(int maxButtons, int leftAxis, int rightAxis, int leftButtonBit, int rightButtonBit)
        {
            var json = new StringBuilder("{\"name\":\"ProjectHollywoodAndroidTriggers\",\"extendMultiple\":[");
            for (int i = 0; i < AndroidGamepadLayouts.Length; i++) json.Append(i > 0 ? "," : "").Append('"').Append(AndroidGamepadLayouts[i]).Append('"');
            json.Append("],\"controls\":[");
            AxisControl(json, LeftTriggerAxis, AndroidAxisOffset(maxButtons, leftAxis)).Append(',');
            AxisControl(json, RightTriggerAxis, AndroidAxisOffset(maxButtons, rightAxis)).Append(',');
            BitControl(json, LeftTriggerButton, leftButtonBit).Append(',');
            BitControl(json, RightTriggerButton, rightButtonBit);
            return json.Append("]}").ToString();
        }

        // An analog button on one axis float, clamped to 0-1 like Unity's own triggers.
        private static StringBuilder AxisControl(StringBuilder json, string name, int offset) =>
            json.Append("{\"name\":\"").Append(name).Append("\",\"layout\":\"Button\",\"format\":\"FLT\",\"offset\":")
                .Append(offset.ToString(CultureInfo.InvariantCulture)).Append(",\"parameters\":\"clamp=1,clampMin=0,clampMax=1\"}");

        // A digital button: one bit of the key-code bitfield at the start of the state.
        private static StringBuilder BitControl(StringBuilder json, string name, int bit) =>
            json.Append("{\"name\":\"").Append(name).Append("\",\"layout\":\"Button\",\"format\":\"BIT\",\"offset\":0,\"bit\":")
                .Append(bit.ToString(CultureInfo.InvariantCulture)).Append('}');
    }
}
