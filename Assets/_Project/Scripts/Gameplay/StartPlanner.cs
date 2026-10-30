using System.Collections.Generic;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// Where everyone starts a receipts match: the guests spread out over the map at random, and Diddy somewhere random
    /// that is a safe distance from every one of them, so nobody starts the night in his face (and the mansion isn't
    /// automatically his).
    /// </summary>
    public static class StartPlanner
    {
        public const float GuestSpacing = 25f, DiddySafeDistance = 45f;

        /// <summary>
        /// Picks <paramref name="guests"/> distinct candidates for the guests and one for Diddy. Guests keep
        /// <see cref="GuestSpacing"/> apart where the map allows (otherwise as far apart as it allows); Diddy keeps
        /// <paramref name="diddyGap"/> (<see cref="DiddySafeDistance"/> unless a map asks for more) from every guest where
        /// it can (otherwise the furthest spot there is). Returns false when there are not enough candidates.
        /// </summary>
        public static bool Plan(IReadOnlyList<Vector3> candidates, int guests, System.Random rng, out int[] guestPicks, out int diddyPick, float diddyGap = DiddySafeDistance)
        {
            guestPicks = new int[Mathf.Max(0, guests)]; diddyPick = -1;
            if (candidates == null || candidates.Count < guests + 1 || rng == null) return false;
            var chosen = new List<int>();
            for (int g = 0; g < guests; g++)
            {
                int pick = g == 0 ? rng.Next(candidates.Count) : PickApart(candidates, chosen, GuestSpacing, rng);
                chosen.Add(pick); guestPicks[g] = pick;
            }
            diddyPick = PickApart(candidates, chosen, diddyGap, rng);
            return diddyPick >= 0;
        }

        // A random candidate at least `gap` from every chosen one; failing that, the one furthest from its nearest.
        private static int PickApart(IReadOnlyList<Vector3> candidates, List<int> chosen, float gap, System.Random rng)
        {
            var clear = new List<int>(); int furthest = -1; float furthestGap = -1f;
            for (int i = 0; i < candidates.Count; i++)
            {
                if (chosen.Contains(i)) continue;
                float nearest = Nearest(candidates[i], candidates, chosen);
                if (nearest >= gap) clear.Add(i);
                if (nearest > furthestGap) { furthestGap = nearest; furthest = i; }
            }
            return clear.Count > 0 ? clear[rng.Next(clear.Count)] : furthest;
        }

        public static float Nearest(Vector3 point, IReadOnlyList<Vector3> candidates, List<int> chosen)
        {
            float best = float.PositiveInfinity;
            foreach (int i in chosen) best = Mathf.Min(best, Flat(point, candidates[i]));
            return best;
        }

        /// <summary>Face toward <paramref name="centre"/> (the street), so a new start looks into the map, not at a wall.</summary>
        public static float FacingYaw(Vector3 from, Vector3 centre)
        {
            Vector3 to = centre - from; to.y = 0;
            return to.sqrMagnitude > .01f ? Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg : 0f;
        }

        private static float Flat(Vector3 a, Vector3 b) { a.y = b.y = 0; return Vector3.Distance(a, b); }
    }
}
