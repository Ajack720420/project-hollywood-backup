using UnityEngine.InputSystem;

namespace ProjectHollywood.Player
{
    public struct YNArsenalInput
    { public int slot; public bool switchMode, cycleWeapon, quickTime; }

    // Read only after the shared controller has applied menu/focus/typing/phase gates.
    public static class YNArsenalControls
    {
        public static string NorthLabel(bool playStation) => playStation ? "Triangle" : "Y";
        public static YNArsenalInput Read()
        {
            var input = new YNArsenalInput { slot = -1 };
            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.digit1Key.wasPressedThisFrame) input.slot = 0;
                if (kb.digit2Key.wasPressedThisFrame) input.slot = 1;
                if (kb.digit3Key.wasPressedThisFrame) input.slot = 2;
                input.switchMode = kb.xKey.wasPressedThisFrame;
                input.quickTime = kb.yKey.wasPressedThisFrame;
            }
            var pad = Gamepad.current;
            bool north = pad != null && pad.buttonNorth.wasPressedThisFrame;
            input.switchMode |= north && pad.leftTrigger.isPressed;
            input.cycleWeapon = north && !pad.leftTrigger.isPressed;
            return input;
        }
    }
}
