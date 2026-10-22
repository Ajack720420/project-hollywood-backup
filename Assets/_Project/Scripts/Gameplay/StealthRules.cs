namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// Sneaking past Diddy. Cover: a crouched guest tucked under something (a desk, a booth table, the stairs) or boxed in
    /// on several sides (behind a car, in a corner, between shelves) is half hidden: his AI only spots them close up, his
    /// player sees them sunk into the shadows, and the traitor's snitching can't point them out. Decoys: every guest has a
    /// couple of cheap burners to throw; one rings where it lands, exactly like a guest carrying a receipt, and pulls him
    /// (or his AI) over to check.
    /// </summary>
    public static class StealthRules
    {
        // Cover.
        public const float CoverCheckInterval = .2f;
        public const float OverheadReach = 1.4f;             // from knee height: something within reach above a crouched guest
        public const float SideHeight = .6f, SideReach = .9f;
        public const int SidesForCover = 4;                   // of eight directions; a single wall gives three
        public const float CoverSightFactor = .35f;           // AI Diddy's sight range on a guest in cover
        public const float CoverAlwaysSeen = 3f;              // right on top of them, cover doesn't help
        public const float CoverShade = .28f;                 // how dark a guest in cover looks to Diddy's player

        // Decoys.
        public const byte DecoysPerMatch = 2;
        public const float DecoyCooldownSeconds = 15f, DecoyMinThrow = 4f, DecoyMaxThrow = 18f;
        public const float DecoyRingSeconds = 10f, DecoyRingInterval = 2.5f;
    }
}
