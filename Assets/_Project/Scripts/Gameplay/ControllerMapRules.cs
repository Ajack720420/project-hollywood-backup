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
    /// </summary>
    public static class ControllerMapRules
    {
        private static readonly PadLine[] DiddyLeft =
        {
            new PadLine(PadControl.L2, "OIL GUN (quick shot)"),
            new PadLine(PadControl.L1, "X-RAY THROUGH WALLS"),
            new PadLine(PadControl.Share, "Hold: EMOTE"),
            new PadLine(PadControl.DPad, "UP invisible  ·  DOWN take that!\nLEFT spray  ·  RIGHT rush"),
            new PadLine(PadControl.LeftStick, "MOVE  ·  press: SPRINT"),
        };
        private static readonly PadLine[] DiddyRight =
        {
            new PadLine(PadControl.R2, "USE  ·  PICK UP  ·  CARRY"),
            new PadLine(PadControl.R1, "OIL BOTTLE  ·  hold: SLIP TRAP"),
            new PadLine(PadControl.Options, "PAUSE"),
            new PadLine(PadControl.North, "Hold: WEAPON WHEEL  ·  tap: next"),
            new PadLine(PadControl.East, "CROUCH"),
            new PadLine(PadControl.West, "USE YOUR WEAPON"),
            new PadLine(PadControl.South, "JUMP"),
            new PadLine(PadControl.RightStick, "LOOK  ·  press: LOCK ON"),
        };
        private static readonly PadLine[] GuestLeft =
        {
            new PadLine(PadControl.L2, "FREEZE RAY (if you've found one)"),
            new PadLine(PadControl.L1, "REVEAL DIDDY"),
            new PadLine(PadControl.Share, "Hold: EMOTE"),
            new PadLine(PadControl.DPad, "UP decoy  ·  DOWN medkit\nLEFT drink  ·  RIGHT ping"),
            new PadLine(PadControl.LeftStick, "MOVE  ·  press: DODGE"),
        };
        private static readonly PadLine[] GuestRight =
        {
            new PadLine(PadControl.R2, "PHOTOGRAPH  ·  UPLOAD  ·  USE"),
            new PadLine(PadControl.R1, "GADGET  ·  FRYER OIL"),
            new PadLine(PadControl.Options, "PAUSE"),
            new PadLine(PadControl.North, "Hold: WEAPON WHEEL  ·  tap: next"),
            new PadLine(PadControl.East, "CROUCH IN COVER"),
            new PadLine(PadControl.West, "USE YOUR WEAPON"),
            new PadLine(PadControl.South, "JUMP  ·  VAULT"),
            new PadLine(PadControl.RightStick, "LOOK  ·  press: FLASHLIGHT"),
        };

        public static PadLine[] Left(bool diddy) => diddy ? DiddyLeft : GuestLeft;
        public static PadLine[] Right(bool diddy) => diddy ? DiddyRight : GuestRight;

        public static string Name(PadControl control, bool playStation)
        {
            switch (control)
            {
                case PadControl.L2: return playStation ? "L2" : "LT";
                case PadControl.L1: return playStation ? "L1" : "LB";
                case PadControl.R2: return playStation ? "R2" : "RT";
                case PadControl.R1: return playStation ? "R1" : "RB";
                case PadControl.North: return playStation ? "TRIANGLE" : "Y";
                case PadControl.East: return playStation ? "CIRCLE" : "B";
                case PadControl.West: return playStation ? "SQUARE" : "X";
                case PadControl.South: return playStation ? "CROSS" : "A";
                case PadControl.DPad: return "D-PAD";
                case PadControl.LeftStick: return "LEFT STICK";
                case PadControl.RightStick: return "RIGHT STICK";
                case PadControl.Options: return playStation ? "OPTIONS" : "MENU";
                case PadControl.Share: return playStation ? "SHARE" : "VIEW";
                default: return "";
            }
        }
    }
}
