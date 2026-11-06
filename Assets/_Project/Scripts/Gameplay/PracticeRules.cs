namespace ProjectHollywood.Gameplay
{
    /// <summary>What a practice step is waiting for.</summary>
    public enum PracticeCheck : byte { Move, Look, Sprint, Jump, Crouch, Use, Swing, Fire, Focus, Item, Wheel, Vision, Map }

    public struct PracticeStep
    {
        public PracticeCheck check;
        public PadBinding binding;
        /// <summary>Name the stick rather than its click: it's the tilt being taught.</summary>
        public bool stickTilt;
        public string title, line;
        public PracticeStep(PracticeCheck check, PadBinding binding, string title, string line, bool stickTilt = false)
        { this.check = check; this.binding = binding; this.title = title; this.line = line; this.stickTilt = stickTilt; }
    }

    /// <summary>What the player has just done, as the drill sees it.</summary>
    public struct PracticeSignal
    {
        public float moveSeconds, lookSeconds, focusSeconds;
        public bool sprint, jump, crouch, use, swing, fire, item, vision, wheelPicked, map;
    }

    /// <summary>
    /// The solo page's PRACTICE CONTROLS: one button at a time, in the order a new player needs them, for the side they picked.
    /// Pure, so the headless tests can check every step is a real button.
    /// </summary>
    public static class PracticeRules
    {
        public const float MoveSeconds = 1f, LookSeconds = .6f, FocusSeconds = .5f;

        private static readonly PracticeStep[] Diddy =
        {
            new PracticeStep(PracticeCheck.Move, PadLayout.Sprint, "WALK AROUND", "Tilt the left stick. Push it further to go faster.", true),
            new PracticeStep(PracticeCheck.Look, PadLayout.Light, "LOOK AROUND", "Tilt the right stick to turn the camera.", true),
            new PracticeStep(PracticeCheck.Sprint, PadLayout.Sprint, "SPRINT", "Click the left stick down while you move. Only Diddy sprints."),
            new PracticeStep(PracticeCheck.Jump, PadLayout.Jump, "JUMP", "Hops over low things."),
            new PracticeStep(PracticeCheck.Crouch, PadLayout.Crouch, "CROUCH", "Press again to stand back up."),
            new PracticeStep(PracticeCheck.Use, PadLayout.Use, "USE", "Pick up, open doors, carry a downed guest. Prompts on screen tell you when."),
            new PracticeStep(PracticeCheck.Swing, PadLayout.Swing, "SWING THE AXE", "Always the axe, whatever else you've got. Two hits put a guest down."),
            new PracticeStep(PracticeCheck.Fire, PadLayout.Fire, "FIRE THE OIL GUN", "Oiled guests slow down. Aim with the crosshair."),
            new PracticeStep(PracticeCheck.Focus, PadLayout.Focus, "LOCK ON", "Close guests lock by themselves. Hold it to reach further, let go to let go."),
            new PracticeStep(PracticeCheck.Item, PadLayout.Item, "THROW A BOTTLE", "Guests slip on the splash. Hold it down instead to pour a slip trap."),
            new PracticeStep(PracticeCheck.Vision, PadLayout.Vision, "X-RAY", "See guests through walls for a few seconds. It recharges."),
            new PracticeStep(PracticeCheck.Wheel, PadLayout.Wheel, "WEAPON WHEEL", "Hold it, point the right stick at a slot, let go. Everything else lives here."),
            new PracticeStep(PracticeCheck.Map, PadLayout.MapEmote, "THE MAP", "Tap to open and tap again to close. Hold it instead for emotes."),
        };

        private static readonly PracticeStep[] Guest =
        {
            new PracticeStep(PracticeCheck.Move, PadLayout.Sprint, "WALK AROUND", "Tilt the left stick. Push it further to run.", true),
            new PracticeStep(PracticeCheck.Look, PadLayout.Light, "LOOK AROUND", "Tilt the right stick to turn the camera.", true),
            new PracticeStep(PracticeCheck.Jump, PadLayout.Jump, "JUMP", "Also vaults fences and low walls."),
            new PracticeStep(PracticeCheck.Crouch, PadLayout.Crouch, "CROUCH", "In cover he can barely see you. Press again to stand."),
            new PracticeStep(PracticeCheck.Use, PadLayout.Use, "USE", "Photograph evidence, upload at a Starlink, open doors. Prompts tell you when."),
            new PracticeStep(PracticeCheck.Item, PadLayout.Item, "DODGE", "Your way out: time it right and the axe goes straight through you."),
            new PracticeStep(PracticeCheck.Swing, PadLayout.Swing, "SWING YOUR BAT", "A hit stuns Diddy. Bats are rare and break in one hit."),
            new PracticeStep(PracticeCheck.Focus, PadLayout.Focus, "AIM", "Hold it to zoom in and steady the crosshair."),
            new PracticeStep(PracticeCheck.Fire, PadLayout.Fire, "FIRE", "Fires or uses whatever you're holding: freeze ray, time gun, gadget."),
            new PracticeStep(PracticeCheck.Vision, PadLayout.Vision, "REVEAL DIDDY", "Lights a beacon over him so the team can see him coming."),
            new PracticeStep(PracticeCheck.Wheel, PadLayout.Wheel, "WEAPON WHEEL", "Hold it, point the right stick at a slot, let go. It picks what you fire."),
            new PracticeStep(PracticeCheck.Map, PadLayout.MapEmote, "THE MAP", "Tap to open and tap again to close. Hold it instead for emotes."),
        };

        public static PracticeStep[] Steps(bool diddy) => diddy ? Diddy : Guest;

        public static bool Done(PracticeCheck check, in PracticeSignal signal)
        {
            switch (check)
            {
                case PracticeCheck.Move: return signal.moveSeconds >= MoveSeconds;
                case PracticeCheck.Look: return signal.lookSeconds >= LookSeconds;
                case PracticeCheck.Focus: return signal.focusSeconds >= FocusSeconds;
                case PracticeCheck.Sprint: return signal.sprint;
                case PracticeCheck.Jump: return signal.jump;
                case PracticeCheck.Crouch: return signal.crouch;
                case PracticeCheck.Use: return signal.use;
                case PracticeCheck.Swing: return signal.swing;
                case PracticeCheck.Fire: return signal.fire;
                case PracticeCheck.Item: return signal.item;
                case PracticeCheck.Vision: return signal.vision;
                case PracticeCheck.Wheel: return signal.wheelPicked;
                case PracticeCheck.Map: return signal.map;
                default: return false;
            }
        }
    }
}
