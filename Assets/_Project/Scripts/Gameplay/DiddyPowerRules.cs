namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// Diddy's two late-game powers. Pink cocaine: once the match is halfway through he can take it, once, and run at
    /// double speed for a few seconds. Blackout Shades: a pair is hidden somewhere on the estate each match; once he has
    /// them he can toggle invisibility, which drains a meter while he's unseen and refills while he's visible. Swinging,
    /// shooting or throwing out of it empties the meter (that is what the surprise costs him).
    /// </summary>
    public static class DiddyPowerRules
    {
        public const float PinkSeconds = 10f, PinkSpeedFactor = 2f;

        public const float ShadesPickupRange = 1.7f;
        public const float CloakMaxSeconds = 20f, CloakRechargePerSecond = .5f, CloakMinimumCharge = 2f;

        /// <summary>Halfway through a three-round match: the middle of round two (or later, or once the raid is on).</summary>
        public static bool PastHalfway(int round, float roundTimeLeft, float roundLength, bool raidStarted) =>
            raidStarted || round >= 3 || (round == 2 && roundTimeLeft <= roundLength * .5f);
    }
}
