using UnityEngine;

namespace ProjectHollywood.Motion
{
    /// <summary>
    /// The blend space for moving sideways and backwards (locomotion plan phase 1). Directions go round from the right
    /// strafe (90 degrees) through backwards (180) to the left strafe (270); each direction mixes the two clips it falls
    /// between, and the speed mixes the walk set with the jog set. Every gait loop starts on the left foot's plant (the
    /// bake), so the clips are sampled at one shared share of their cycle and their steps line up.
    /// Pure: no Unity objects, so it is checked headlessly.
    /// </summary>
    public static class LocomotionBlend
    {
        public static readonly float[] JogAngles = { 90f, 135f, 180f, 225f, 270f };
        public static readonly string[] JogKeys = { "run_r", "run_ba", "run_b", "run_bb", "run_l" };
        public static readonly float[] WalkAngles = { 90f, 180f, 270f };
        public static readonly string[] WalkKeys = { "walk_r", "walk_b", "walk_l" };
        /// <summary>The sprint strafes, at the jog's angles: past the jog's speed the jog mixes into these (phase 2), so a full-speed
        /// strafe or backpedal no longer plays a jog at 1.75x.</summary>
        public static readonly string[] SprintKeys = { "sprint_r", "sprint_ba", "sprint_b", "sprint_bb", "sprint_l" };
        /// <summary>Weights below this are left out, and the rest scaled back up to one.</summary>
        public const float SmallestWeight = .02f;
        /// <summary>The playback rate is kept inside these, as the single-clip strafes always were.</summary>
        public const float SlowestRate = .55f, FastestRate = 1.75f;

        /// <summary>Degrees round from straight ahead (0, right is +90) into the 0-360 range.</summary>
        public static float Around(float degrees) { float a = degrees % 360f; return a < 0f ? a + 360f : a; }

        /// <summary>Which two of the sorted anchors the angle falls between, and how far from the first (0-1). Clamped at the ends.</summary>
        public static void Bracket(float angle, float[] anchors, out int first, out int second, out float t)
        {
            if (angle <= anchors[0]) { first = second = 0; t = 0f; return; }
            int last = anchors.Length - 1;
            if (angle >= anchors[last]) { first = second = last; t = 0f; return; }
            first = 0;
            while (first < last - 1 && angle > anchors[first + 1]) first++;
            second = first + 1;
            t = (angle - anchors[first]) / (anchors[second] - anchors[first]);
        }

        /// <summary>
        /// The walk set plays alone up to this many times its own speed, and the jog set alone from this share of its own; they
        /// mix only between. The side walks keep each foot down for about two thirds of a step and the jogs for about a quarter,
        /// so a half-and-half mix leaves one clip's foot planted while the other's swings, and the drawn foot drags (the gym's
        /// slow strafe slid three times as far with a mix spread over the whole range between the two speeds).
        /// </summary>
        public const float WalkAloneUpTo = 1.25f, JogAloneFrom = .6f;

        /// <summary>How much of the jog set to show (0 = all walk, 1 = all jog) at this speed, given each set's own speed.</summary>
        public static float JogShare(float speed, float walkSpeed, float jogSpeed)
        {
            if (walkSpeed <= 0f || jogSpeed <= walkSpeed) return 1f;
            float low = walkSpeed * WalkAloneUpTo, high = jogSpeed * JogAloneFrom;
            // Two sets too close in speed for a band: mix across the whole range between them.
            if (high <= low) { low = walkSpeed; high = jogSpeed; }
            float t = Mathf.Clamp01((speed - low) / (high - low));
            return t * t * (3f - 2f * t);
        }

        /// <summary>
        /// How fast the shared cycle runs (cycles a second) so the feet cover the ground at this speed, and the playback rate
        /// that is: the clips' own pace, weighted, scaled by the rate and kept inside the rate limits. Speeds are each clip's own
        /// (metres a second at rate 1) and durations its cycle (seconds).
        /// </summary>
        public static float CycleRate(float speed, float[] weights, float[] speeds, float[] durations, int count, out float rate)
        {
            float metresPerCycle = 0f, naturalCycles = 0f;
            for (int i = 0; i < count; i++)
            {
                metresPerCycle += weights[i] * speeds[i] * durations[i];
                naturalCycles += weights[i] / Mathf.Max(.01f, durations[i]);
            }
            if (metresPerCycle <= 1e-4f || naturalCycles <= 0f) { rate = 1f; return naturalCycles; }
            rate = Mathf.Clamp(speed / metresPerCycle / naturalCycles, SlowestRate, FastestRate);
            return rate * naturalCycles;
        }

        /// <summary>Drops weights under <see cref="SmallestWeight"/>, scales the rest to sum to one, heaviest first. Returns the count kept.</summary>
        public static int Tidy(string[] keys, float[] weights, int count)
        {
            int kept = 0; float sum = 0f;
            for (int i = 0; i < count; i++)
            {
                if (weights[i] < SmallestWeight || keys[i] == null) continue;
                // The same clip twice (an angle right on an anchor): one entry.
                int same = -1;
                for (int j = 0; j < kept; j++) if (keys[j] == keys[i]) same = j;
                if (same >= 0) { weights[same] += weights[i]; sum += weights[i]; continue; }
                keys[kept] = keys[i]; weights[kept] = weights[i]; sum += weights[i]; kept++;
            }
            for (int i = 0; i < kept; i++) weights[i] /= sum;
            // Heaviest first (insertion sort; four entries at most).
            for (int i = 1; i < kept; i++)
                for (int j = i; j > 0 && weights[j] > weights[j - 1]; j--)
                {
                    (weights[j], weights[j - 1]) = (weights[j - 1], weights[j]);
                    (keys[j], keys[j - 1]) = (keys[j - 1], keys[j]);
                }
            return kept;
        }
    }
}
