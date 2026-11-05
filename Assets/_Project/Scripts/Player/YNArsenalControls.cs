using UnityEngine.InputSystem;

namespace ProjectHollywood.Player
{
    public struct YNArsenalInput
    { public int slot; public bool switchMode, cycleWeapon, quickTime, wheelHeld, wheelReleased; }

    // Read only after the shared controller has applied menu/focus/typing/phase gates.
    public static class YNArsenalControls
    {
        private static float _northDownAt = -1f;
        private static bool _northWithTrigger, _northHeldOut;
        private static int _lastReadFrame = -1;

        public static string NorthLabel(bool playStation) => playStation ? "Triangle" : "Y";
        public static YNArsenalInput Read() => Read(UnityEngine.Time.unscaledTime);

        public static YNArsenalInput Read(float now)
        {
            var input = new YNArsenalInput { slot = -1 };
            // Frames went by unread (a menu was open): forget any press from before, so holding Y through the pause menu
            // can't come back as the weapon wheel.
            int frame = UnityEngine.Time.frameCount;
            if (_lastReadFrame >= 0 && frame - _lastReadFrame > 1) _northDownAt = -1f;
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
            if (pad == null) { _northDownAt = -1f; return input; }
            var north = pad.buttonNorth;
            if (north.wasPressedThisFrame)
            {
                _northDownAt = now; _northHeldOut = false;
                _northWithTrigger = GameControls.TriggerHeld(pad, false);
                input.switchMode |= _northWithTrigger;
            }
            // Held: the weapon wheel, for as long as it's held. Tapped: cycle the weapon when it comes back up.
            float hold = ProjectHollywood.Networking.MatchStateNetwork.HangoutLive ? ProjectHollywood.Gameplay.WeaponWheelRules.HangoutTapSeconds : ProjectHollywood.Gameplay.WeaponWheelRules.HoldSeconds;
            if (north.isPressed && _northDownAt >= 0f && !_northWithTrigger && now - _northDownAt >= hold)
            { _northHeldOut = true; input.wheelHeld = true; }
            if (north.wasReleasedThisFrame)
            {
                input.cycleWeapon = _northDownAt >= 0f && !_northWithTrigger && !_northHeldOut;
                input.wheelReleased = _northHeldOut;
                _northDownAt = -1f; _northHeldOut = false;
            }
            return input;
        }
    }
}
