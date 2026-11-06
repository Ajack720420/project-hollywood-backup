namespace ProjectHollywood.Gameplay
{
    public enum PadDir : byte { None, Up, Down, Left, Right }

    /// <summary>One thing on a controller: a button, or an arm of the D-pad.</summary>
    public readonly struct PadBinding
    {
        public readonly PadControl control;
        public readonly PadDir dir;
        public PadBinding(PadControl control, PadDir dir = PadDir.None) { this.control = control; this.dir = dir; }
    }

    /// <summary>
    /// The one list of what each controller button does (user's call, 2026-11-05: one job per button, the same for both sides and
    /// in a hangout wherever it can be). GameControls reads the buttons from here and every prompt names them from here, so a
    /// prompt can't drift away from the button it talks about. Tools/HeadlessTests checks nothing else spells a button out.
    /// </summary>
    public static class PadLayout
    {
        public static readonly PadBinding Jump = new PadBinding(PadControl.South);
        public static readonly PadBinding Crouch = new PadBinding(PadControl.East);
        /// <summary>Always the axe or the bat, whatever else has been picked.</summary>
        public static readonly PadBinding Swing = new PadBinding(PadControl.West);
        /// <summary>Pick up, photograph, upload, doors, carry, get in a car.</summary>
        public static readonly PadBinding Use = new PadBinding(PadControl.North);
        /// <summary>Fire or use what's in hand: oil gun, rays, gadget, a hangout's gun, a car's gas.</summary>
        public static readonly PadBinding Fire = new PadBinding(PadControl.R2);
        /// <summary>Held: Diddy locks on to a guest, from further than his automatic lock reaches (LockOnRules); a guest aims. A hangout's guns aim, a car reverses.</summary>
        public static readonly PadBinding Focus = new PadBinding(PadControl.L2);
        /// <summary>Diddy's bottle (held: slip trap). A guest's dodge, so the way out never takes a thumb off a stick.</summary>
        public static readonly PadBinding Item = new PadBinding(PadControl.R1);
        /// <summary>Held: the weapon wheel, with a finger, so the thumbs keep moving and pointing. A hangout's tap changes gun.</summary>
        public static readonly PadBinding Wheel = new PadBinding(PadControl.L1);
        /// <summary>Diddy's sprint. Guests have nothing here, so a stick clicked by accident can't hurt them.</summary>
        public static readonly PadBinding Sprint = new PadBinding(PadControl.LeftStick);
        public static readonly PadBinding Light = new PadBinding(PadControl.RightStick);
        /// <summary>Seeing: Diddy's X-ray, a guest's reveal.</summary>
        public static readonly PadBinding Vision = new PadBinding(PadControl.DPad, PadDir.Up);
        /// <summary>Diddy's TAKE THAT!, a guest's medkit.</summary>
        public static readonly PadBinding Down = new PadBinding(PadControl.DPad, PadDir.Down);
        /// <summary>Diddy's wide spray, a guest's decoy.</summary>
        public static readonly PadBinding Left = new PadBinding(PadControl.DPad, PadDir.Left);
        /// <summary>Diddy's rush, a guest's ping.</summary>
        public static readonly PadBinding Right = new PadBinding(PadControl.DPad, PadDir.Right);
        /// <summary>Tap: the map (next camera when you're out). Hold: emotes.</summary>
        public static readonly PadBinding MapEmote = new PadBinding(PadControl.Share);
        public static readonly PadBinding Pause = new PadBinding(PadControl.Options);

        /// <summary>A tap of the map button is shorter than this; holding it this long opens the emotes.</summary>
        public const float MapTapSeconds = .25f;

        /// <summary>What a prompt calls it: "Triangle", "L2", "D-pad up", "L3".</summary>
        public static string Name(PadBinding binding, bool playStation)
        {
            switch (binding.control)
            {
                case PadControl.L2: return playStation ? "L2" : "LT";
                case PadControl.L1: return playStation ? "L1" : "LB";
                case PadControl.R2: return playStation ? "R2" : "RT";
                case PadControl.R1: return playStation ? "R1" : "RB";
                case PadControl.North: return playStation ? "Triangle" : "Y";
                case PadControl.East: return playStation ? "Circle" : "B";
                case PadControl.West: return playStation ? "Square" : "X";
                case PadControl.South: return playStation ? "Cross" : "A";
                case PadControl.LeftStick: return playStation ? "L3" : "LS press";
                case PadControl.RightStick: return playStation ? "R3" : "RS press";
                case PadControl.Options: return playStation ? "Options" : "Menu";
                case PadControl.Share: return playStation ? "Share" : "View";
                case PadControl.DPad:
                    switch (binding.dir)
                    {
                        case PadDir.Up: return "D-pad up";
                        case PadDir.Down: return "D-pad down";
                        case PadDir.Left: return "D-pad left";
                        case PadDir.Right: return "D-pad right";
                        default: return "D-pad";
                    }
                default: return "";
            }
        }

        public static string Hold(PadBinding binding, bool playStation) => "Hold " + Name(binding, playStation);

        /// <summary>The short form an ability ticket has room for: the D-pad as an arrow, everything else its name.</summary>
        public static string Ticket(PadBinding binding, bool playStation)
        {
            if (binding.control != PadControl.DPad) return Name(binding, playStation);
            switch (binding.dir)
            {
                case PadDir.Up: return "\u2191";
                case PadDir.Down: return "\u2193";
                case PadDir.Left: return "\u2190";
                case PadDir.Right: return "\u2192";
                default: return "D-pad";
            }
        }
    }

    /// <summary>What the controller's fire button does for a guest. Pure, so the headless tests can walk through it.</summary>
    public static class PadFireRules
    {
        /// <summary>
        /// The last thing picked on the wheel if it still works, else whatever does: a ray, then a gadget, then a swing. Null means
        /// the button has nothing to do (the caller says so rather than doing nothing silently).
        /// </summary>
        public static WeaponSlot? Guest(WeaponSlot? picked, bool freeze, bool time, bool gadget, bool canSwing)
        {
            if (picked == WeaponSlot.FreezeRay && freeze) return WeaponSlot.FreezeRay;
            if (picked == WeaponSlot.TimeGun && time) return WeaponSlot.TimeGun;
            if (picked == WeaponSlot.Gadget && gadget) return WeaponSlot.Gadget;
            if (freeze) return WeaponSlot.FreezeRay;
            if (time) return WeaponSlot.TimeGun;
            if (gadget) return WeaponSlot.Gadget;
            if (canSwing) return WeaponSlot.Bat;
            return null;
        }
    }
}
