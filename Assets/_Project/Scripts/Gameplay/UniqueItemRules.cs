namespace ProjectHollywood.Gameplay
{
    // Survivor items found only in the expansion's shops. Each one answers a different Diddy threat:
    // the spatula is a lighter, faster bat that also shoves him away; cooking oil is spilled behind you so he slips
    // giving chase; the energy drink is a sprint you take at the cooler; the helmet eats one axe swing.
    public static class UniqueItemRules
    {
        // Spatula: shares the bat's melee slot, so a guest holds one or the other.
        public const int SpatulaHits = 3;
        public const float SpatulaStunSeconds = 4f, SpatulaKnockback = 2.2f, SpatulaRange = 2.3f, SpatulaCooldown = .6f;

        // Cooking oil: a fryer jug with two spills. Each one leaves a slick behind the guest; Diddy running through it
        // slips and goes down for a moment (once per slick). His own baby oil is the same trick the other way round.
        public const int MaxGrease = 2;
        public const float OilSpillCooldown = 1.5f, OilSpillActionSeconds = .55f, OilSpillContact = .22f, OilSpillBehind = 1.1f;
        public const float OilSlickRadius = 1.6f, OilSlickSeconds = 15f, OilSlipSeconds = 2.2f, OilSlipSlide = 1.4f, OilSlipSpeed = 1.6f;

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

        // ---------------------------------------------------------------- carrying too much
        // A guest can still pick up whatever they find, but arms full of kit cost speed: one thing in hand is free; two
        // bring a guest (6 m/s) down to Diddy's sprint (5.25 m/s), so they can no longer outrun him; three or more, slower
        // still. Photos on the phone have their own slowdown (ReceiptRules.NervesSpeedFactor) and a helmet is worn, so neither counts.
        public const float TwoItemSpeed = .88f, ThreeItemSpeed = .8f, ManyItemSpeed = .74f;

        /// <summary>Hand-held things: a melee weapon (bat or spatula), the cooking-oil jug, a gadget, each ray gun.</summary>
        public static int ItemsInHand(bool melee, bool oil, bool gadget, bool freezeRay, bool timeGun) =>
            (melee ? 1 : 0) + (oil ? 1 : 0) + (gadget ? 1 : 0) + (freezeRay ? 1 : 0) + (timeGun ? 1 : 0);

        public static float LoadSpeedFactor(int itemsInHand) =>
            itemsInHand <= 1 ? 1f : itemsInHand == 2 ? TwoItemSpeed : itemsInHand == 3 ? ThreeItemSpeed : ManyItemSpeed;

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
