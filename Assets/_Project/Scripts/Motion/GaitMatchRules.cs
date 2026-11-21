using UnityEngine;

namespace ProjectHollywood.Motion
{
    /// <summary>
    /// Where a new locomotion loop starts when the base layer switches to it (walk to run, run to sprint, forward to strafe,
    /// standing to walking). The old rule kept the normalized phase inside one clip family and started every other switch
    /// at frame 0, so setting off or changing gait could put the wrong foot forward and the legs scissored through the
    /// blend. Here the new loop starts on the frame whose feet sit most like the feet being left behind: where one foot is
    /// relative to the other (in leg lengths, in the rig's own space), and, coming out of another gait, which way they
    /// were moving. Pure arithmetic, so it is tested headless; GaitFeatures measures the feet from the clips.
    /// </summary>
    public static class GaitMatchRules
    {
        /// <summary>
        /// How much the feet's speed counts against their placement: seconds of travel at the speed difference that cost as
        /// much as the same distance of placement difference.
        /// </summary>
        public const float SpeedWeightSeconds = .1f;

        /// <summary>A loop the legs walk or run in: the clips a switch can start on a matching step.</summary>
        public static bool IsGait(string key)
        {
            if (string.IsNullOrEmpty(key)) return false;
            return Starts(key, "walk_") || Starts(key, "run_") || Starts(key, "sprint_") || Starts(key, "crouch_")
                || key == "injured_walk" || key == "injured_run" || key == "injured_sprint" || key == "drunk_walk" || key == "drunk_run"
                || key == "k_walk" || key == "k_run";
        }

        private static bool Starts(string key, string prefix) => key.StartsWith(prefix, System.StringComparison.Ordinal);

        /// <summary>
        /// The frame of a loop to start on. <paramref name="feet"/> is the left foot minus the right foot where the switch
        /// leaves them, and <paramref name="feetSpeed"/> how fast that is changing (per real second); with
        /// <paramref name="useSpeed"/> false (leaving a standing or one-off pose) only the placement counts.
        /// <paramref name="candidateFeet"/> and <paramref name="candidateSpeed"/> are the loop's own frames (speed per clip
        /// second) and <paramref name="rate"/> the speed it will play at. Returns -1 when there is nothing to choose from.
        /// </summary>
        public static int BestFrame(Vector3 feet, Vector3 feetSpeed, bool useSpeed, Vector3[] candidateFeet, Vector3[] candidateSpeed, float rate)
        {
            if (candidateFeet == null || candidateFeet.Length == 0) return -1;
            float weight = useSpeed && candidateSpeed != null && candidateSpeed.Length == candidateFeet.Length ? SpeedWeightSeconds : 0f;
            int best = -1; float bestCost = float.MaxValue;
            for (int f = 0; f < candidateFeet.Length; f++)
            {
                Vector3 d = candidateFeet[f] - feet;
                float cost = d.x * d.x + d.y * d.y + d.z * d.z;
                if (weight > 0f)
                {
                    Vector3 s = (candidateSpeed[f] * rate - feetSpeed) * weight;
                    cost += s.x * s.x + s.y * s.y + s.z * s.z;
                }
                if (cost < bestCost) { bestCost = cost; best = f; }
            }
            return best;
        }

        /// <summary>
        /// Per-frame speed of a looping feature track (per clip second), by central differences that wrap round the loop.
        /// </summary>
        public static Vector3[] LoopSpeeds(Vector3[] track, float fps)
        {
            int n = track?.Length ?? 0;
            var speeds = new Vector3[n];
            if (n < 2) return speeds;
            for (int f = 0; f < n; f++)
            {
                Vector3 next = track[(f + 1) % n], prev = track[(f - 1 + n) % n];
                speeds[f] = (next - prev) * (fps * .5f);
            }
            return speeds;
        }

        /// <summary>
        /// Gait bands with hysteresis: 0 walk, 1 run, 2 sprint. The current band is kept until the speed is
        /// <paramref name="margin"/> past the threshold, so a speed hovering at a threshold does not flick between clips.
        /// </summary>
        public static int GaitBand(float speed, int current, float walkToRun, float runToSprint, float margin)
        {
            int plain = speed < walkToRun ? 0 : speed < runToSprint ? 1 : 2;
            if (current < 0 || current > 2 || plain == current) return plain;
            float lower = current == 0 ? float.NegativeInfinity : current == 1 ? walkToRun : runToSprint;
            float upper = current == 0 ? walkToRun : current == 1 ? runToSprint : float.PositiveInfinity;
            if (speed >= lower - margin && speed < upper + margin) return current;
            return plain;
        }
    }
}
