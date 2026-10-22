namespace ProjectHollywood.Gameplay
{
    // Survivor items found only in the expansion's shops. Each one answers a different Diddy threat:
    // the spatula is a lighter, faster bat that also shoves him away; cooking oil greases the guest so baby
    // oil slides off; the energy drink is a sprint you take at the cooler; the helmet eats one axe swing.
    public static class UniqueItemRules
    {
        // Spatula: shares the bat's melee slot, so a guest holds one or the other.
        public const int SpatulaHits = 3;
        public const float SpatulaStunSeconds = 4f, SpatulaKnockback = 2.2f, SpatulaRange = 2.3f, SpatulaCooldown = .6f;

        // Cooking oil: each bottle repels one baby oil attack, then the guest stays slick for a moment so a
        // three-ray spray, a burst or a lingering puddle cannot drain several bottles at once.
        public const int MaxGrease = 2;
        public const float GreaseImmunitySeconds = 5f;

        // Energy drink: drunk on the spot (no auto-pickup), so it is a decision rather than a walk-by.
        public const float SugarRushSeconds = 10f, SugarRushSpeed = 1.3f;
        // Taking an axe hit and living gives the same burst for a moment (adrenaline), so his second hit has to be earned:
        // with two-hit kills, a shout and two back-to-back swings used to finish anyone in about a second.
        public const float HitRushSeconds = 2.5f;

        // Helmet: absorbs the next axe hit completely.
        public const int MaxHelmet = 1;

        // Hunter stations (HunterStationInteractable): the Wal-Debt CCTV and the Combover deep fryer.
        public const float CctvRevealSeconds = 8f, CctvCooldown = 60f, FryerCooldown = 75f;

        // Shop items are rarer than street supplies.
        public const float RespawnSeconds = 90f;

        public static float SpeedFactor(float sugarRushRemaining) => sugarRushRemaining > 0f ? SugarRushSpeed : 1f;

        public static bool IsUnique(PickupItemType type) =>
            type == PickupItemType.Spatula || type == PickupItemType.CookingOil || type == PickupItemType.EnergyDrink || type == PickupItemType.Helmet;

        public static string Name(PickupItemType type) => type switch
        {
            PickupItemType.Spatula => "Combover Spatula",
            PickupItemType.CookingOil => "Fryer Cooking Oil",
            PickupItemType.EnergyDrink => "Grate Value Energy Drink",
            PickupItemType.Helmet => "Clearance Hockey Helmet",
            _ => type.ToString()
        };
    }
}
