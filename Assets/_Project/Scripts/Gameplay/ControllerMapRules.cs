namespace ProjectHollywood.Gameplay
{
    public enum PadControl : byte { L2, L1, DPad, LeftStick, Share, R2, R1, Options, North, East, West, South, RightStick }

    public struct PadLine
    {
        public PadControl control;
        public string action;
        public PadLine(PadControl control, string action) { this.control = control; this.action = action; }
    }

    /// <summary>
    /// What the pause menu's CONTROLLER page says each button does in a match, for the side you're on (a playtester found the
    /// controls confusing, and a wall of text doesn't help). Left and right columns, each top to bottom as the buttons sit on the pad.
    /// The buttons themselves are PadLayout's.
    /// </summary>
    public static class ControllerMapRules
    {
        private static readonly PadLine[] DiddyLeft =
        {
            new PadLine(PadLayout.Focus.control, "Hold: LOCK ON FROM FURTHER\nClose guests auto-lock"),
            new PadLine(PadLayout.Wheel.control, "Hold: WEAPON WHEEL"),
            new PadLine(PadLayout.MapEmote.control, "Tap: MAP  ·  hold: EMOTE"),
            new PadLine(PadControl.DPad, "UP x-ray  ·  DOWN take that!\nLEFT spray  ·  RIGHT rush"),
            new PadLine(PadLayout.Sprint.control, "MOVE  ·  press: SPRINT"),
        };
        private static readonly PadLine[] DiddyRight =
        {
            new PadLine(PadLayout.Fire.control, "FIRE THE OIL GUN"),
            new PadLine(PadLayout.Item.control, "OIL BOTTLE  ·  hold: SLIP TRAP"),
            new PadLine(PadLayout.Pause.control, "PAUSE"),
            new PadLine(PadLayout.Use.control, "USE  ·  PICK UP  ·  CARRY"),
            new PadLine(PadLayout.Crouch.control, "CROUCH"),
            new PadLine(PadLayout.Swing.control, "SWING THE AXE"),
            new PadLine(PadLayout.Jump.control, "JUMP"),
            new PadLine(PadLayout.Light.control, "LOOK  ·  press: FLASHLIGHT\nFrees an auto-lock"),
        };
        private static readonly PadLine[] GuestLeft =
        {
            new PadLine(PadLayout.Focus.control, "Hold: AIM"),
            new PadLine(PadLayout.Wheel.control, "Hold: WEAPON WHEEL"),
            new PadLine(PadLayout.MapEmote.control, "Tap: MAP  ·  hold: EMOTE"),
            new PadLine(PadControl.DPad, "UP reveal  ·  DOWN medkit\nLEFT decoy  ·  RIGHT ping"),
            new PadLine(PadLayout.Sprint.control, "MOVE"),
        };
        private static readonly PadLine[] GuestRight =
        {
            new PadLine(PadLayout.Fire.control, "FIRE / USE WHAT YOU'RE HOLDING"),
            new PadLine(PadLayout.Item.control, "DODGE"),
            new PadLine(PadLayout.Pause.control, "PAUSE"),
            new PadLine(PadLayout.Use.control, "PHOTOGRAPH  ·  UPLOAD  ·  USE"),
            new PadLine(PadLayout.Crouch.control, "CROUCH IN COVER"),
            new PadLine(PadLayout.Swing.control, "SWING YOUR BAT"),
            new PadLine(PadLayout.Jump.control, "JUMP  ·  VAULT"),
            new PadLine(PadLayout.Light.control, "LOOK  ·  press: FLASHLIGHT"),
        };

        public static PadLine[] Left(bool diddy) => diddy ? DiddyLeft : GuestLeft;
        public static PadLine[] Right(bool diddy) => diddy ? DiddyRight : GuestRight;

        public static string Name(PadControl control, bool playStation)
        {
            switch (control)
            {
                case PadControl.DPad: return "D-PAD";
                case PadControl.LeftStick: return "LEFT STICK";
                case PadControl.RightStick: return "RIGHT STICK";
                default: return PadLayout.Name(new PadBinding(control), playStation).ToUpperInvariant();
            }
        }
    }
}
