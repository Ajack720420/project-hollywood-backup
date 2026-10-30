namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// Empty-weapon fallback (GAMEPLAY › ASSISTS): when the weapon in hand has nothing left, the owner's game switches to
    /// another that can be used, and an attack pressed with an empty weapon goes to that one instead of doing nothing.
    /// The switch goes through the ordinary select requests, so the host's rules still decide. Pure, for the headless tests.
    /// </summary>
    public static class WeaponFallbackRules
    {
        /// <summary>A guest's weapon can be used: the bat slot needs a bat or spatula, each ray gun a charge.</summary>
        public static bool Usable(SurvivorWeapon weapon, bool melee, int freezeCharges, int timeCharges) => weapon switch
        {
            SurvivorWeapon.FreezeRay => freezeCharges > 0,
            SurvivorWeapon.TimeGun => timeCharges > 0,
            _ => melee,
        };

        /// <summary>
        /// The guest's weapon to hold: the equipped one while it works, otherwise the next usable one in the cycle order
        /// (bat, freeze ray, time gun), otherwise the equipped one (nothing to switch to).
        /// </summary>
        public static SurvivorWeapon Survivor(SurvivorWeapon equipped, bool melee, int freezeCharges, int timeCharges)
        {
            if (Usable(equipped, melee, freezeCharges, timeCharges)) return equipped;
            for (int step = 1; step < 3; step++)
            {
                var next = (SurvivorWeapon)(((int)equipped + step) % 3);
                if (Usable(next, melee, freezeCharges, timeCharges)) return next;
            }
            return equipped;
        }

        /// <summary>Diddy's equipment can be used: the oil gun needs pressure, the throw a bottle; the axe always swings.</summary>
        public static bool Usable(HunterEquipment equipment, int oilPressure, int babyOil) => equipment switch
        {
            HunterEquipment.OilGun => oilPressure > 0,
            HunterEquipment.Throwable => babyOil > 0,
            _ => true,
        };

        /// <summary>Diddy's equipment to hold: the axe whenever the oil gun or the bottle is empty.</summary>
        public static HunterEquipment Hunter(HunterEquipment active, int oilPressure, int babyOil) =>
            Usable(active, oilPressure, babyOil) ? active : HunterEquipment.Axe;

        public static string Name(SurvivorWeapon weapon) => weapon switch
        {
            SurvivorWeapon.FreezeRay => "FREEZE RAY", SurvivorWeapon.TimeGun => "TIME GUN", _ => "BAT",
        };

        public static string Name(HunterEquipment equipment) => equipment switch
        {
            HunterEquipment.OilGun => "OIL GUN", HunterEquipment.Throwable => "BABY OIL", _ => "AXE",
        };

        /// <summary>The notice when the switch happens: "FREEZE RAY EMPTY · BAT".</summary>
        public static string Notice(string from, string to) => $"{from} EMPTY · {to}";
    }
}
