using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>What can sit on the weapon wheel: Diddy's kit, then a guest's.</summary>
    public enum WeaponSlot : byte
    {
        Axe, OilGun, Bottle, SlipTrap, WideSpray, OilRush, Switch, Pink, Light,
        Bat, FreezeRay, TimeGun, Gadget, FryerOil, Decoy, Drink, Medkit, Shades
    }

    /// <summary>
    /// The controller's weapon wheel (a playtester: "the way you use the different weapons is confusing"). Hold the left bumper,
    /// point the right stick at a slot, let go. A slot that stays in hand is then what the fire button uses; the rest happen
    /// as you let go. Only what has no button of its own is on it (PadLayout), so five big slots. Numbered clockwise from the top.
    /// </summary>
    public static class WeaponWheelRules
    {
        /// <summary>Holding the button this long opens the wheel. Short, so it feels instant, but a tap doesn't flash it up.</summary>
        public const float HoldSeconds = .15f;
        /// <summary>A hangout's guns have no wheel, so a tap there stays as forgiving as it was.</summary>
        public const float HangoutTapSeconds = .5f;
        /// <summary>How far the stick has to lean to point at a slot. Let go and the last slot stays lit.</summary>
        public const float StickEngage = .55f;
        /// <summary>Degrees past a slot's edge before the next one takes over, so the lit slot doesn't flicker on the line.</summary>
        public const float EdgeStick = 5f;
        /// <summary>A solo match slows to this while the wheel is up (nobody else to keep waiting). Online it stays real time.</summary>
        public const float SoloSlow = .3f;

        private static readonly WeaponSlot[] DiddySlots =
        {
            WeaponSlot.OilGun, WeaponSlot.Switch, WeaponSlot.SlipTrap, WeaponSlot.Pink, WeaponSlot.Shades
        };
        private static readonly WeaponSlot[] GuestSlots =
        {
            WeaponSlot.FreezeRay, WeaponSlot.TimeGun, WeaponSlot.Gadget, WeaponSlot.FryerOil, WeaponSlot.Drink
        };

        public static WeaponSlot[] Slots(bool diddy) => diddy ? DiddySlots : GuestSlots;

        /// <summary>Stays in hand and is what the fire button uses from then on (the others happen once, on letting go).</summary>
        public static bool StaysInHand(WeaponSlot slot) => slot switch
        {
            WeaponSlot.Axe or WeaponSlot.OilGun or WeaponSlot.Bottle or WeaponSlot.SlipTrap or WeaponSlot.WideSpray or
            WeaponSlot.Bat or WeaponSlot.FreezeRay or WeaponSlot.TimeGun or WeaponSlot.Gadget => true,
            _ => false
        };

        public static string Name(WeaponSlot slot) => slot switch
        {
            WeaponSlot.Axe => "AXE",
            WeaponSlot.OilGun => "OIL GUN",
            WeaponSlot.Bottle => "OIL BOTTLE",
            WeaponSlot.SlipTrap => "SLIP TRAP",
            WeaponSlot.WideSpray => "WIDE SPRAY",
            WeaponSlot.OilRush => "OIL RUSH",
            WeaponSlot.Switch => "SWITCH",
            WeaponSlot.Pink => "PINK",
            WeaponSlot.Light => "FLASHLIGHT",
            WeaponSlot.Bat => "BAT",
            WeaponSlot.FreezeRay => "FREEZE RAY",
            WeaponSlot.TimeGun => "TIME GUN",
            WeaponSlot.Gadget => "GADGET",
            WeaponSlot.FryerOil => "FRYER OIL",
            WeaponSlot.Decoy => "DECOY",
            WeaponSlot.Drink => "DRINK",
            WeaponSlot.Medkit => "MEDKIT",
            WeaponSlot.Shades => "SHADES",
            _ => ""
        };

        /// <summary>One line on what it does, in the middle of the wheel: a new player learns the kit by pointing at it.</summary>
        public static string Line(WeaponSlot slot) => slot switch
        {
            WeaponSlot.Axe => "Two hits put a guest down.",
            WeaponSlot.OilGun => "Oils a guest from range and slows them.",
            WeaponSlot.Bottle => "Throw it. Guests slip on the splash.",
            WeaponSlot.SlipTrap => "Pour a puddle where you aim. Guests go flying.",
            WeaponSlot.WideSpray => "Oils a whole doorway. Costs 3 pressure.",
            WeaponSlot.OilRush => "Slide at speed and ram a guest. Costs 2 pressure.",
            WeaponSlot.Switch => "Queue up shots, then fire them in a burst.",
            WeaponSlot.Pink => "Double speed for ten seconds. Once a match.",
            WeaponSlot.Light => "Lights the way, and shows everyone where you are.",
            WeaponSlot.Bat => "Stuns Diddy. Breaks after a hit.",
            WeaponSlot.FreezeRay => "Freezes Diddy for a few seconds.",
            WeaponSlot.TimeGun => "Slows Diddy right down.",
            WeaponSlot.Gadget => "Uses what you found: camera, subpoena or air horn.",
            WeaponSlot.FryerOil => "Spill it behind you. Diddy slips on it.",
            WeaponSlot.Decoy => "Throw it. It buzzes like a phone full of photos.",
            WeaponSlot.Drink => "Have a drink, if you picked one up.",
            WeaponSlot.Medkit => "Heals you and stops the bleeding.",
            WeaponSlot.Shades => "Blackout Shades: go invisible until you take them off.",
            _ => ""
        };

        /// <summary>What the button does now that this is in hand, shown as you pick it.</summary>
        public static string UseLine(WeaponSlot slot, string attackButton) => slot switch
        {
            WeaponSlot.Axe => $"{attackButton}: SWING THE AXE",
            WeaponSlot.OilGun => $"{attackButton}: FIRE THE OIL GUN",
            WeaponSlot.Bottle => $"{attackButton}: THROW THE BOTTLE",
            WeaponSlot.SlipTrap => $"{attackButton}: POUR A SLIP TRAP",
            WeaponSlot.WideSpray => $"{attackButton}: FIRE THE WIDE SPRAY",
            WeaponSlot.Bat => $"{attackButton}: SWING THE BAT",
            WeaponSlot.FreezeRay => $"{attackButton}: FIRE THE FREEZE RAY",
            WeaponSlot.TimeGun => $"{attackButton}: FIRE THE TIME GUN",
            WeaponSlot.Gadget => $"{attackButton}: USE THE GADGET",
            _ => ""
        };

        /// <summary>The slot's centre in degrees clockwise from the top.</summary>
        public static float Angle(int index, int count) => count > 0 ? index * 360f / count : 0f;

        /// <summary>
        /// The slot the stick points at. A stick near the centre keeps <paramref name="current"/> (-1 for nothing yet), so the
        /// player can let the stick go and then let the button go; the current slot also keeps a few degrees past its edge.
        /// </summary>
        public static int Pick(Vector2 stick, int count, int current)
        {
            if (count <= 0) return -1;
            if (stick.magnitude < StickEngage) return current;
            float angle = Mathf.Repeat(Mathf.Atan2(stick.x, stick.y) * Mathf.Rad2Deg, 360f), sector = 360f / count;
            if (current >= 0 && current < count && Mathf.Abs(Mathf.DeltaAngle(angle, Angle(current, count))) <= sector * .5f + EdgeStick) return current;
            return Mathf.RoundToInt(angle / sector) % count;
        }
    }
}
