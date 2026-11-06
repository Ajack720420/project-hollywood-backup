namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// UNSTICK ME in the pause menu: the way back onto clear ground for a player wedged in the map (a vault that ended inside a
    /// prop, a gap between two colliders), plus the catch for one who has dropped out of the world. The host decides; the menu
    /// button is only a request. It is a rescue, not an escape: it moves you a few metres at most, it has a cooldown, and a guest
    /// can't use it with Diddy close or straight after being hit. Plain numbers, so the rules are checked without Unity.
    /// </summary>
    public static class UnstuckRules
    {
        /// <summary>Seconds between two uses, per player.</summary>
        public const float CooldownSeconds = 45f;
        /// <summary>A guest who was hit this recently can't use it (a free step away from the axe).</summary>
        public const float RecentHitSeconds = 4f;
        /// <summary>A guest can't use it with Diddy this close.</summary>
        public const float DiddyDistance = 10f;
        /// <summary>The nearest walkable ground may be this far off (m).</summary>
        public const float SearchRadius = 6f;
        /// <summary>Boxed in on walkable ground: steps this far out, round the player, nearest ring first (m).</summary>
        public const float InnerRing = 2.5f, OuterRing = 5f;
        public const int RingSpots = 8;
        /// <summary>The ground found may sit this much higher or lower than the player (m).</summary>
        public const float MaxVerticalGap = 2f;
        /// <summary>Further than this from the nearest walkable point counts as off it, not merely boxed in (m).</summary>
        public const float OffGroundDistance = .6f;
        /// <summary>Below the lowest ground the player has stood on by this much, they have fallen out of the world (m).</summary>
        public const float FallDepth = 25f;
        /// <summary>How often a standing player's footing is noted (s), and how far they must have walked for a new note (m).</summary>
        public const float FootholdInterval = .5f, FootholdSpacing = .7f;

        /// <summary>The "stuck?" hint: holding a move input this long (s) without getting further than this (m) from where it began
        /// tells the player about UNSTICK ME; it comes round again no sooner than the last gap (s).</summary>
        public const float HintAfterSeconds = 8f, HintRadius = .6f, HintEverySeconds = 120f;

        public enum Refusal { None, NotPlaying, Held, Cooldown, JustHit, DiddyClose }

        /// <summary>
        /// Watches a player who is holding a move input and says on the frame they have been getting nowhere long enough to be
        /// told how to ask for clear ground. Letting go, an action starting, or getting somewhere restarts the wait from there.
        /// Call <see cref="Step"/> every gameplay frame; a default value is ready to use.
        /// </summary>
        public struct StuckWatch
        {
            private bool _started;
            private float _x, _z, _since, _hintAt;

            public bool Step(bool trying, float x, float z, float now)
            {
                if (!_started) { _started = true; _x = x; _z = z; _since = -1f; _hintAt = -HintEverySeconds; }
                float dx = x - _x, dz = z - _z;
                if (!trying || dx * dx + dz * dz > HintRadius * HintRadius)
                {
                    _x = x; _z = z; _since = trying ? now : -1f;
                    return false;
                }
                if (_since < 0f) { _since = now; return false; }
                if (now - _since < HintAfterSeconds || now - _hintAt < HintEverySeconds) return false;
                _hintAt = now; _since = now;
                return true;
            }
        }

        /// <summary>The hint, naming the button that opens the menu for this player's device.</summary>
        public static string HintText(string pauseButton) => ("STUCK? PRESS [" + pauseButton + "], THEN UNSTICK ME").ToUpperInvariant();

        /// <summary>Whether the host will look for clear ground now, and if not why.</summary>
        /// <param name="canAct">Alive, in a running match, not stunned or in a deal.</param>
        /// <param name="held">Down, carried, seated, hidden, vaulting, driving or in the middle of a timed action.</param>
        /// <param name="secondsSinceUse">Since this player last got a rescue.</param>
        /// <param name="secondsSinceHit">Since a blow last landed on this player.</param>
        /// <param name="guest">A guest in a match (Diddy and a hangout's players have no one to run from).</param>
        /// <param name="nearestDiddy">Metres to the closest living Diddy.</param>
        public static Refusal Check(bool canAct, bool held, float secondsSinceUse, float secondsSinceHit, bool guest, float nearestDiddy)
        {
            if (!canAct) return Refusal.NotPlaying;
            if (held) return Refusal.Held;
            if (secondsSinceUse < CooldownSeconds) return Refusal.Cooldown;
            if (guest && secondsSinceHit < RecentHitSeconds) return Refusal.JustHit;
            if (guest && nearestDiddy < DiddyDistance) return Refusal.DiddyClose;
            return Refusal.None;
        }

        /// <summary>The words for the refusal, as the HUD shows them.</summary>
        public static string Message(Refusal refusal, float cooldownLeft)
        {
            switch (refusal)
            {
                case Refusal.NotPlaying: return "NOT RIGHT NOW";
                case Refusal.Held: return "FINISH WHAT YOU'RE DOING FIRST";
                case Refusal.Cooldown: return "AGAIN IN " + (int)System.Math.Ceiling(cooldownLeft < 1f ? 1f : cooldownLeft) + " S";
                case Refusal.JustHit: return "YOU WERE JUST HIT. KEEP MOVING";
                case Refusal.DiddyClose: return "DIDDY IS TOO CLOSE";
                default: return "";
            }
        }

        public const string Moved = "BACK ON CLEAR GROUND";
        public const string NoGround = "NO CLEAR GROUND NEARBY. TRY WALKING OUT";
        public const string Fell = "YOU FELL OUT OF THE WORLD. BACK ON THE GROUND";

        /// <summary>Dropped out of the world: well below the lowest ground this player has ever stood on (never, before they have
        /// stood anywhere: the lowest ground is then +infinity).</summary>
        public static bool HasFallen(float y, float lowestGroundY) => !float.IsPositiveInfinity(lowestGroundY) && y < lowestGroundY - FallDepth;

        /// <summary>Is the nearest walkable point far enough off that the player is standing somewhere that isn't ground?</summary>
        public static bool IsOffGround(float flatDistance, float verticalGap) => flatDistance + (verticalGap < 0f ? -verticalGap : verticalGap) > OffGroundDistance;

        /// <summary>The heading of ring spot <paramref name="index"/> (0 to RingSpots - 1), starting straight ahead of the player.</summary>
        public static float RingHeading(float facingYaw, int index) => facingYaw + index * (360f / RingSpots);

        /// <summary>Whether a new footing note is due: enough time since the last, and a real step from it.</summary>
        public static bool FootholdDue(float secondsSinceNote, float metresFromNote) => secondsSinceNote >= FootholdInterval && metresFromNote >= FootholdSpacing;
    }
}
