using System.Collections.Generic;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// Where and when evidence and the Starlinks turn up, so a match is a hunt across the whole map and never a farm in one
    /// corner. Written after a Cristal Lake playtest (2026-11-22): two Starlinks opened near each other, evidence kept turning
    /// up back to back in the same part of the camp, and a guest took a pile of photos without leaving one area (and so never
    /// ran into Diddy). Pure rules: the match (MatchStateNetwork.Receipts / .Landmarks) hands them candidate floor points and
    /// the live state, they say which is best.
    ///
    /// Evidence: a piece waiting on the map keeps <see cref="Spacing.pieceGap"/> from every other waiting piece and
    /// <see cref="Spacing.starlinkGap"/> from both Starlinks; a new one turns up <see cref="Spacing.guestGap"/> from every guest
    /// still standing. Among the spots that keep those gaps, the one furthest from what is waiting and from where evidence
    /// already turned up this match wins (best of several random draws, so it isn't always the same spot). Pieces come out one
    /// at a time, never ahead of the old steady schedule (ReceiptRules.ReleasedBy: two at the start, one every 48 s, which sets
    /// the match length) and held back by what is still waiting (<see cref="ReleaseGap"/>): with one waiting the next takes
    /// 48 s, with two 72 s, with <see cref="MaxWaiting"/> none comes, and never two within <see cref="DryGapSeconds"/>. A drip
    /// that ran ahead of the schedule (26 s with nothing waiting) brought the raid in at 2 minutes on Freakwood and Detroit.
    /// </summary>
    public static class EvidencePacingRules
    {
        /// <summary>A map's spacing, in flat metres (MapLandmarks.Map.spacing).</summary>
        public struct Spacing
        {
            /// <summary>Evidence waiting on the map keeps this far from other waiting evidence.</summary>
            public float pieceGap;
            /// <summary>A piece turns up this far from every guest standing: finding the next one is always a trip.</summary>
            public float guestGap;
            /// <summary>Evidence keeps this far from both Starlinks, and a moved Starlink this far from waiting evidence.</summary>
            public float starlinkGap;
            /// <summary>The two Starlinks open at least this far apart.</summary>
            public float starlinksApart;
            /// <summary>A Starlink that moves (after an upload) opens at least this far from the other one.</summary>
            public float movedApart;
            /// <summary>...and at least this far from whoever just uploaded at it.</summary>
            public float fromCaller;
        }

        /// <summary>The compact maps (Detroit, Freakwood, White Party, After-Party): the old Starlink gaps, evidence spread out.</summary>
        public static readonly Spacing Default = new Spacing
        {
            pieceGap = 22f, guestGap = 20f, starlinkGap = ReceiptRules.MinTipLineGap, starlinksApart = 50f, movedApart = 40f, fromCaller = 25f
        };

        /// <summary>Random spots weighed for every piece placed (the best one wins).</summary>
        public const int CandidatesPerPick = 8;
        /// <summary>The most unphotographed pieces waiting on the map at once; the rest hold back until one is photographed.</summary>
        public const int MaxWaiting = 3;
        /// <summary>Nothing waiting: the next piece turns up this long after the last one did (never two back to back).</summary>
        public const float DryGapSeconds = 26f;
        /// <summary>Two waiting: the next takes this long.</summary>
        public const float SlowGapSeconds = 72f;

        /// <summary>Seconds after the last piece turned up before the next may, by how many wait unphotographed on the map.</summary>
        public static float ReleaseGap(int waiting) =>
            waiting <= 0 ? DryGapSeconds : waiting == 1 ? ReceiptRules.ReleaseIntervalSeconds : waiting < MaxWaiting ? SlowGapSeconds : float.PositiveInfinity;

        /// <summary>
        /// Does the next hidden piece turn up now? Only while behind the steady schedule (<paramref name="released"/> so far
        /// against ReceiptRules.ReleasedBy at <paramref name="elapsed"/>), and only once the last piece has waited long enough.
        /// </summary>
        public static bool ReleaseNow(float sinceLastRelease, int waiting, int hidden, int released, float elapsed, int spawned) =>
            hidden > 0 && released < ReceiptRules.ReleasedBy(elapsed, spawned) && sinceLastRelease >= ReleaseGap(waiting);

        /// <summary>
        /// Whether a spot keeps the hard gaps: from waiting pieces, guests standing and both Starlinks. <paramref name="strictness"/>
        /// below 1 shrinks them all for a crowded moment (the match relaxes in steps rather than give up).
        /// </summary>
        public static bool Keeps(Vector3 p, IReadOnlyList<Vector3> waiting, IReadOnlyList<Vector3> guests, Vector3 starlinkA, Vector3 starlinkB,
            in Spacing spacing, float strictness = 1f)
        {
            if (Flat(p, starlinkA) < spacing.starlinkGap * strictness || Flat(p, starlinkB) < spacing.starlinkGap * strictness) return false;
            if (Nearest(p, waiting, float.MaxValue) < spacing.pieceGap * strictness) return false;
            if (Nearest(p, guests, float.MaxValue) < spacing.guestGap * strictness) return false;
            return true;
        }

        /// <summary>
        /// How good a spot is: far from what is waiting, then far from everywhere evidence already turned up this match (so it
        /// moves round the map), with <paramref name="luck"/> in [0, 1) for variety. Distances count up to 2.5 gaps (past that,
        /// far is far enough and luck decides).
        /// </summary>
        public static float Score(Vector3 p, IReadOnlyList<Vector3> waiting, IReadOnlyList<Vector3> earlier, in Spacing spacing, float luck)
        {
            float cap = spacing.pieceGap * 2.5f;
            return Nearest(p, waiting, cap) + .6f * Nearest(p, earlier, cap) + luck * spacing.pieceGap * .6f;
        }

        /// <summary>
        /// The two Starlinks to open with: a random pair at least <paramref name="apart"/> apart with at most one on a street;
        /// with none that far, the pair furthest apart. Returns indices into <paramref name="spots"/>.
        /// </summary>
        public static (int a, int b) PickPair(IReadOnlyList<Vector3> spots, IReadOnlyList<bool> street, float apart, System.Random rng)
        {
            if (spots == null || spots.Count < 2) return (0, spots != null && spots.Count > 1 ? 1 : 0);
            var good = new List<(int, int)>();
            (int, int) furthest = (0, 1); float furthestDistance = -1f;
            for (int i = 0; i < spots.Count; i++)
                for (int j = i + 1; j < spots.Count; j++)
                {
                    bool bothStreet = street != null && street[i] && street[j];
                    float d = Flat(spots[i], spots[j]);
                    if (!bothStreet && d > furthestDistance) { furthestDistance = d; furthest = (i, j); }
                    if (!bothStreet && d >= apart) good.Add((i, j));
                }
            if (good.Count == 0) return furthest;
            var pick = good[rng.Next(good.Count)];
            return rng.Next(2) == 0 ? pick : (pick.Item2, pick.Item1);
        }

        /// <summary>
        /// Where a Starlink that took an upload moves to: never back on itself, at least <see cref="Spacing.movedApart"/> from the
        /// other one (relaxed to 60% only when nothing is that far), never a second street booth; then, by preference, well away
        /// from whoever just uploaded and from evidence waiting on the map (a Starlink beside waiting evidence is a free upload).
        /// -1 if nowhere will do.
        /// </summary>
        public static int PickMoved(IReadOnlyList<Vector3> spots, IReadOnlyList<bool> street, Vector3 burned, Vector3 other, bool otherOnStreet,
            Vector3 caller, IReadOnlyList<Vector3> waiting, in Spacing spacing, System.Random rng)
        {
            if (spots == null) return -1;
            foreach (float strictness in new[] { 1f, .6f })
            {
                int best = -1; float bestScore = float.NegativeInfinity;
                for (int i = 0; i < spots.Count; i++)
                {
                    var s = spots[i];
                    if (Flat(s, burned) < 5f || Flat(s, other) < spacing.movedApart * strictness) continue;
                    if (street != null && street[i] && otherOnStreet) continue;
                    float score = (float)rng.NextDouble() * 20f;
                    if (Flat(s, caller) < spacing.fromCaller) score -= 40f;
                    if (Nearest(s, waiting, float.MaxValue) < spacing.starlinkGap) score -= 25f;
                    if (score > bestScore) { bestScore = score; best = i; }
                }
                if (best >= 0) return best;
            }
            return -1;
        }

        public static float Nearest(Vector3 p, IReadOnlyList<Vector3> points, float cap)
        {
            float best = cap;
            if (points != null) for (int i = 0; i < points.Count; i++) best = Mathf.Min(best, Flat(p, points[i]));
            return best;
        }

        public static float Flat(Vector3 a, Vector3 b) { float dx = a.x - b.x, dz = a.z - b.z; return Mathf.Sqrt(dx * dx + dz * dz); }
    }
}
