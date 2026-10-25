using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// Breaking a chase through a house: a guest runs in, shuts the door behind them (bracing it with a chair, so Diddy has
    /// to kick it in) and dives out of a back window Diddy can't fit through, so he has to go round the outside and guess
    /// which way they went. Plain numbers, checked without Unity.
    /// </summary>
    public static class HouseEscapeRules
    {
        // ---------------------------------------------------------------- back windows
        /// <summary>A window the planner opens: its sill between these heights above the floor inside, at least this wide.</summary>
        public const float MinSill = .3f, MaxSill = 1.4f, MinWidth = .6f;
        /// <summary>How far Diddy must walk from just inside the window to just outside it (metres). Shorter, the window
        /// saves nothing (there's a back door right there) and it isn't opened.</summary>
        public const float MinWalkAround = 9f;
        /// <summary>Most windows opened in one house, and how close a guest must be to dive through (from either side).</summary>
        public const int PerHouse = 1;
        public const float Reach = 1.7f;
        /// <summary>Where the dive starts and lands: this far inside and outside the window's face (metres).</summary>
        public const float InsideStand = .75f, OutsideLand = 1.15f;
        /// <summary>The dive takes a little longer than a fence vault (a head-first scramble through a frame).</summary>
        public const float DiveSeconds = .6f;

        /// <summary>Is a window with this sill and width one a guest can dive through?</summary>
        public static bool Diveable(float sillAboveFloor, float width) =>
            sillAboveFloor >= MinSill && sillAboveFloor <= MaxSill && width >= MinWidth;

        /// <summary>How good an escape a window is: the longer Diddy's walk round, the better; a usable window always beats none.</summary>
        public static float Score(float walkAround, bool pathFound) => !pathFound ? 40f : walkAround;

        // ---------------------------------------------------------------- braced doors
        /// <summary>A guest who shuts a house's outside door from inside wedges a chair under the handle: it holds this long
        /// (seconds) or until Diddy has kicked it this many times, a kick every KickSeconds at most.</summary>
        public const float BraceSeconds = 10f, KickSeconds = .85f;
        public const int KicksToBreak = 3;
        /// <summary>From Diddy starting a kick to it landing (seconds): his leg goes up, then in. The door's shudder, the dust and
        /// the leaf bursting open all happen at the landing, on every peer.</summary>
        public const float KickWindupSeconds = .22f;
        /// <summary>A door kicked open swings this much faster than a hand-opened one, and bounces off its stop this much harder.</summary>
        public const float BurstSwingFactor = .32f, BurstReboundFactor = 1.9f;
        /// <summary>After a brace gives way (kicked in or worn off) the same door can't be braced again for this long.</summary>
        public const float BraceCooldown = 20f;

        /// <summary>Kicks still needed after <paramref name="kicks"/> of them.</summary>
        public static int KicksLeft(int kicks) => Mathf.Max(0, KicksToBreak - kicks);

        /// <summary>A door is on the outside of a house when it sits on the wall line: its middle within this of the house's
        /// outer bounds, on the inside.</summary>
        public const float WallTolerance = .7f;

        /// <summary>Is a point at <paramref name="offset"/> from a house's outer box (half size <paramref name="half"/>) on its wall line?</summary>
        public static bool OnWallLine(Vector2 offset, Vector2 half)
        {
            float x = half.x - Mathf.Abs(offset.x), z = half.y - Mathf.Abs(offset.y);
            if (x < -WallTolerance || z < -WallTolerance) return false;   // well outside the house
            return Mathf.Abs(x) <= WallTolerance || Mathf.Abs(z) <= WallTolerance;
        }
    }
}
