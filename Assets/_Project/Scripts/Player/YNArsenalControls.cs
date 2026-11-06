using UnityEngine.InputSystem;

namespace ProjectHollywood.Player
{
    public struct YNArsenalInput
    { public int slot; public bool switchMode, cycleWeapon, quickTime, wheelHeld, wheelReleased; }

    // Read only after the shared controller has applied menu/focus/typing/phase gates.
    public static class YNArsenalControls
    {
        private static float _wheelDownAt = -1f;
        private static bool _wheelHeldOut;
        private static int _lastReadFrame = -1;

        public static YNArsenalInput Read() => Read(UnityEngine.Time.unscaledTime);

        public static YNArsenalInput Read(float now)
        {
            var input = new YNArsenalInput { slot = -1 };
            // Frames went by unread (a menu was open): forget any press from before, so holding it through the pause menu
            // can't come back as the weapon wheel.
            int frame = UnityEngine.Time.frameCount;
            if (_lastReadFrame >= 0 && frame - _lastReadFrame > 1) _wheelDownAt = -1f;
            _lastReadFrame = frame;
            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.digit1Key.wasPressedThisFrame) input.slot = 0;
                if (kb.digit2Key.wasPressedThisFrame) input.slot = 1;
                if (kb.digit3Key.wasPressedThisFrame) input.slot = 2;
                input.switchMode = kb.xKey.wasPressedThisFrame;
                input.quickTime = kb.yKey.wasPressedThisFrame;
            }
            // The HUD tray's SWITCH and TIME cells on touch screens.
            input.switchMode |= TouchControls.Consume(TouchButton.Switch);
            input.quickTime |= TouchControls.Consume(TouchButton.QuickTime);
            var pad = Gamepad.current;
            if (pad == null) { _wheelDownAt = -1f; return input; }
            var button = GameControls.PadButton(pad, ProjectHollywood.Gameplay.PadLayout.Wheel);
            if (button.wasPressedThisFrame) { _wheelDownAt = now; _wheelHeldOut = false; }
            // Held: the weapon wheel, for as long as it's held, on a finger so the thumbs stay free to move and point.
            // Tapped: fires a waiting Switch burst or drops a picked trap; at a hangout, changes gun.
            float hold = ProjectHollywood.Networking.MatchStateNetwork.HangoutLive ? ProjectHollywood.Gameplay.WeaponWheelRules.HangoutTapSeconds : ProjectHollywood.Gameplay.WeaponWheelRules.HoldSeconds;
            if (button.isPressed && _wheelDownAt >= 0f && now - _wheelDownAt >= hold)
            { _wheelHeldOut = true; input.wheelHeld = true; }
            if (button.wasReleasedThisFrame)
            {
                input.cycleWeapon = _wheelDownAt >= 0f && !_wheelHeldOut;
                input.wheelReleased = _wheelHeldOut;
                _wheelDownAt = -1f; _wheelHeldOut = false;
            }
            return input;
        }
    }
}
