using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    public enum BarricadeState : byte { Standing = 0, Down = 1, Broken = 2 }

    /// <summary>
    /// Knock-over barricades (the guests' answer to a chase, like a pallet): tall party junk standing at the side of a
    /// corridor. A guest pulls it over and it falls flat across the corridor, wall to wall, stunning Diddy if he is under
    /// it; then it is a low wall guests can vault and Diddy has to chop through. One use each per match.
    /// The piece always suits its corridor: a drinks fridge in a narrow house hallway, furniture in a wider hall or a store
    /// aisle, a press wall or a speaker stack
    /// across a wide alley, each exactly tall enough to reach the far wall. Never a doorway or a gap in a wall, where a
    /// small thing lying across a big opening would not convince anybody.
    /// Doors get their own kind (door blockers): a heavy piece that belongs where it stands (a dresser in a house, a
    /// vending machine in a store) against the wall beside a real door, on the side the door doesn't swing into. A guest
    /// shoves it sideways across the doorway; it doesn't topple, so it stuns nobody, but Diddy has to chop it apart to get
    /// through, and guests on its side can slide it back.
    /// </summary>
    public static class BarricadeRules
    {
        public readonly struct Kind
        {
            public readonly string name;
            /// <summary>Width along the corridor and depth standing (its thickness once down), in metres.</summary>
            public readonly float width, depth;
            /// <summary>The heights this piece is believable at (its height is its reach across the corridor once down).</summary>
            public readonly float minHeight, maxHeight;
            /// <summary>A door blocker: slides across a doorway (its height is fixed) instead of toppling across a corridor.</summary>
            public readonly bool door;
            public Kind(string name, float width, float depth, float minHeight, float maxHeight, bool door = false)
            { this.name = name; this.width = width; this.depth = depth; this.minHeight = minHeight; this.maxHeight = maxHeight; this.door = door; }
        }

        public static readonly Kind[] Kinds =
        {
            new Kind("CIROQUE DISPLAY", 1.35f, .45f, 1.35f, 2.5f),
            new Kind("BOOKCASE OF NDAs", 1.35f, .45f, 1.5f, 2.5f),
            new Kind("WARDROBE OF WHITE SUITS", 1.35f, .5f, 1.6f, 2.5f),
            new Kind("STEP-AND-REPEAT WALL", 2.6f, .3f, 2.4f, 4.25f),
            new Kind("SPEAKER STACK", 1.6f, .7f, 2.2f, 3.6f),
            // A house hallway: a tall glass-door drinks fridge, the right size to wedge a narrow corridor shut.
            new Kind("CHAMPAGNE FRIDGE", .95f, .55f, .98f, 1.4f),
            // Door blockers, by where they belong (DoorKindsFor).
            new Kind("OAK DRESSER", 1.15f, .55f, 1.15f, 1.15f, true),
            new Kind("CHINA CABINET", 1.1f, .45f, 1.95f, 1.95f, true),
            new Kind("VENDING MACHINE", 1.05f, .8f, 1.85f, 1.85f, true),
            new Kind("SODA COOLER", 1.05f, .72f, 1.95f, 1.95f, true),
            new Kind("TROPHY CABINET", 1.2f, .5f, 2f, 2f, true),
            new Kind("SPEAKER CABINET", 1.15f, .7f, 1.6f, 1.6f, true),
        };

        public const int Dresser = 6, ChinaCabinet = 7, VendingMachine = 8, SodaCooler = 9, TrophyCabinet = 10, SpeakerCabinet = 11;
        public static bool IsDoor(int kind) => Of(kind).door;

        /// <summary>
        /// Door blockers that make sense in an area of the map (MapLandmarks.Area): furniture in the houses and the mansion,
        /// vending machines and coolers in the stores, a speaker cabinet in the club.
        /// </summary>
        public static int[] DoorKindsFor(string area)
        {
            switch (area)
            {
                case MapLandmarks.Houses: return new[] { Dresser, ChinaCabinet };
                case MapLandmarks.WalDebt: return new[] { VendingMachine, SodaCooler };
                case MapLandmarks.Combover: return new[] { SodaCooler, VendingMachine };
                case MapLandmarks.Mansion: return new[] { TrophyCabinet, ChinaCabinet, Dresser };
                case MapLandmarks.Club: return new[] { SpeakerCabinet };
                case MapLandmarks.Dispensary: return new[] { VendingMachine, SodaCooler };
                case MapLandmarks.Salvage: return new[] { VendingMachine };
                case MapLandmarks.PartyLot: return new[] { SpeakerCabinet };
                case MapLandmarks.Subway: return new[] { VendingMachine };
                case MapLandmarks.Shops: return new[] { SodaCooler, VendingMachine };
                default: return new[] { SodaCooler };
            }
        }

        /// <summary>Does a door blocker this wide cover a door leaf this wide, without looking like a wall of its own?</summary>
        public static bool CoversDoor(int kind, float doorWidth) => Width(kind) >= doorWidth + .06f && Width(kind) <= doorWidth + .75f;

        /// <summary>Most doors with a blocker on one map, and how far apart they are kept.</summary>
        public const int MaxDoorBlockers = 10;
        public const float DoorSpacing = 10f;
        /// <summary>The shove across a doorway (seconds); it is in place a little before it settles.</summary>
        public const float SlideSeconds = .55f, SlideImpactSeconds = SlideSeconds * .9f;
        /// <summary>A door blocker sliding: eased out, it slows into place against the frame.</summary>
        public static float SlideCurve(float elapsed) { float t = Mathf.Clamp01(elapsed / SlideSeconds); return 1f - (1f - t) * (1f - t) * (1f - t); }
        /// <summary>Axe chops to break a piece: door blockers are solid furniture and take one more.</summary>
        public static int ChopsFor(int kind) => IsDoor(kind) ? ChopsToBreak + 1 : ChopsToBreak;

        public static Kind Of(int kind) => Kinds[Mathf.Abs(kind) % Kinds.Length];
        public static string Name(int kind) => Of(kind).name;
        public static float Width(int kind) => Of(kind).width;
        public static float Depth(int kind) => Of(kind).depth;

        // Where they go: corridors between tall walls this wide (metres), open along their length, spaced over the map.
        public const float MinPassage = 1.6f, MaxPassage = 4.55f, Spacing = 6f;
        /// <summary>Clear floor needed along the corridor past each side of the piece, to run up to it and through.</summary>
        public const float RunUp = .8f;
        /// <summary>The corridor's walls carry on this far past each side of the piece, at much the same width.</summary>
        public const float CorridorMargin = .5f, CorridorWidthDrift = .45f;
        public const int MaxBarricades = 16;
        // Kept clear of doors, hiding spots and spawns so it never seals a closet or traps a start.
        public const float KeepClear = 2.2f, KeepClearOfPhones = 3f;

        /// <summary>Height a piece of <paramref name="kind"/> needs to lie wall to wall across a corridor this wide: it pivots on
        /// its front foot, its depth out from the near wall.</summary>
        public static float HeightFor(int kind, float passage) => passage - Depth(kind) - .05f;

        /// <summary>
        /// The piece for a corridor this wide (<paramref name="pick"/> varies it between spots): the first kind, from a
        /// pick-dependent start, believable at the height the corridor needs. False when nothing fits.
        /// </summary>
        public static bool Choose(float passage, int pick, out int kind, out float height)
        {
            for (int i = 0; i < Kinds.Length; i++)
            {
                kind = (Mathf.Abs(pick) + i) % Kinds.Length;
                if (Kinds[kind].door) continue;
                height = HeightFor(kind, passage);
                if (height >= Kinds[kind].minHeight && height <= Kinds[kind].maxHeight) return true;
            }
            kind = 0; height = 0f;
            return false;
        }

        // Using it.
        /// <summary>A guest within this of the standing piece can pull it.</summary>
        public const float PullReach = 1.3f, FallSeconds = .42f;
        /// <summary>When the toppling piece hits whoever is under it (seconds after the pull): just before it settles.</summary>
        public const float ImpactSeconds = FallSeconds * .85f;
        /// <summary>Carrying a guest, Diddy can't swing: he kicks a fallen one instead, one kick this often.</summary>
        public const float KickSeconds = .9f;
        /// <summary>Diddy caught under it is stunned this long (seconds).</summary>
        public const float StunSeconds = 2.4f;
        /// <summary>Axe chops it takes to clear a fallen one.</summary>
        public const int ChopsToBreak = 2;
        public const float ChopReach = 1.6f;
        /// <summary>
        /// Height of the fallen piece's collision, whatever it looks like: characters step up 0.4 m, so a press wall lying
        /// 0.3 m thick could otherwise be walked over. Guests vault it; Diddy chops through.
        /// </summary>
        public const float FallenBlockHeight = 1.1f;
        /// <summary>A vault lands this far past the fallen piece's edge.</summary>
        public const float VaultClear = .55f;

        // Bot guests pull one when Diddy is this close and about to come through.
        public const float BotDropRange = 5f, BotUseReach = 1.3f;
        /// <summary>A bot guest shut in behind a door blocker slides it back once it has held this long and Diddy is this far off.</summary>
        public const float BotUnblockSeconds = 8f, BotUnblockRange = 14f;

        /// <summary>
        /// Should a guest at <paramref name="guestAlong"/> pull it on Diddy at <paramref name="diddyAlong"/>? Positions are
        /// along the corridor from the middle of the gap it will close (<paramref name="halfWidth"/> either side). Yes when
        /// he is in the gap, or they are on opposite sides of it, and he is close enough for it to matter.
        /// </summary>
        public static bool WorthDropping(float guestAlong, float diddyAlong, float diddyDistance, float halfWidth)
        {
            if (diddyDistance > BotDropRange) return false;
            if (Mathf.Abs(diddyAlong) < halfWidth + .3f) return true;
            return Mathf.Sign(guestAlong) != Mathf.Sign(diddyAlong) && Mathf.Abs(guestAlong) < halfWidth + 2.5f;
        }

        /// <summary>The fall: an accelerating topple (angle 0..90 degrees) with a small bounce as it lands.</summary>
        public static float FallAngle(float elapsed)
        {
            if (elapsed <= 0f) return 0f;
            float t = elapsed / FallSeconds;
            if (t < 1f) return 90f * t * t;
            float bounce = Mathf.Clamp01((elapsed - FallSeconds) / .25f);
            return 90f - 5f * Mathf.Sin(bounce * Mathf.PI) * (1f - bounce);
        }
    }
}
