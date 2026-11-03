using UnityEngine;

namespace ProjectHollywood.Player
{
    /// <summary>One frame of a generic pad, in standard gamepad terms (GenericPadBridge copies it onto a virtual gamepad).</summary>
    public struct GenericPadFrame
    {
        public Vector2 left, right, dpad;
        public float leftPull, rightPull;
        public bool south, east, west, north, leftShoulder, rightShoulder, select, start, leftStick, rightStick;
    }

    /// <summary>
    /// Generic USB / Bluetooth controllers on PC (DirectInput, not XInput): Unity sees them as a HID joystick with numbered
    /// buttons and loose axes, which the game doesn't read. These rules turn one into a standard gamepad, kept free of the
    /// Input System so the headless tests can check them.
    /// </summary>
    public static class GenericPadRules
    {
        // HID button numbers (1-based) in the DirectInput order most generic pads, Logitech's D mode and Sony's raw HID share.
        public const int West = 1, South = 2, East = 3, North = 4, LeftShoulder = 5, RightShoulder = 6,
            LeftTrigger = 7, RightTrigger = 8, Select = 9, Start = 10, LeftStick = 11, RightStick = 12;

        /// <summary>Fewer buttons than this, or no stick, is a flight stick or a wheel rather than a pad.</summary>
        public const int MinButtons = 6;

        public static bool LooksLikeGamepad(int buttons, bool hasStick) => hasStick && buttons >= MinButtons;

        /// <summary>
        /// Map one frame. <paramref name="buttons"/> is indexed by HID button number (index 0 unused). Axes are as Unity
        /// normalises them (-1..1, Y and Ry already flipped to up-positive, Z and Rz not), or null when the pad lacks them.
        /// The right stick is Z/Rz on most pads; a pad that also has Rx/Ry uses those as analog triggers (Sony's raw HID),
        /// and one with only Rx/Ry uses them as the right stick.
        /// </summary>
        public static GenericPadFrame Map(bool[] buttons, Vector2 stick, Vector2 hat, float? z, float? rz, float? rx, float? ry)
        {
            bool B(int n) => buttons != null && n < buttons.Length && buttons[n];
            var f = new GenericPadFrame
            {
                left = Vector2.ClampMagnitude(stick, 1f), dpad = hat,
                south = B(South), east = B(East), west = B(West), north = B(North),
                leftShoulder = B(LeftShoulder), rightShoulder = B(RightShoulder),
                select = B(Select), start = B(Start), leftStick = B(LeftStick), rightStick = B(RightStick),
                leftPull = B(LeftTrigger) ? 1f : 0f, rightPull = B(RightTrigger) ? 1f : 0f,
            };
            if (z.HasValue && rz.HasValue)
            {
                f.right = Vector2.ClampMagnitude(new Vector2(z.Value, -rz.Value), 1f);
                // Analog triggers rest at -1; Unity flipped Ry, so its raw value is -ry.
                if (rx.HasValue) f.leftPull = Mathf.Max(f.leftPull, Mathf.Clamp01((rx.Value + 1f) * .5f));
                if (ry.HasValue) f.rightPull = Mathf.Max(f.rightPull, Mathf.Clamp01((1f - ry.Value) * .5f));
            }
            else if (rx.HasValue && ry.HasValue) f.right = Vector2.ClampMagnitude(new Vector2(rx.Value, ry.Value), 1f);
            return f;
        }
    }
}
