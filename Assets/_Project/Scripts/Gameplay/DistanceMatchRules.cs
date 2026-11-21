using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// Distance matching (locomotion plan phase 4, 3.5): a start or a stop clip is not played by the clock but at the time whose
    /// baked travel (MotionClipData.distCurve, one value a frame, never decreasing) equals how far the character has actually
    /// gone, so its feet cannot slide. Pure, so it is checked headlessly.
    /// </summary>
    public static class DistanceMatchRules
    {
        /// <summary>The time (seconds) at which the clip has travelled this far; clamped to the clip.</summary>
        public static float TimeAt(float[] distCurve, float fps, float distance)
        {
            if (distCurve == null || distCurve.Length == 0 || fps <= 0f) return 0f;
            int last = distCurve.Length - 1;
            if (distance <= distCurve[0]) return 0f;
            if (distance >= distCurve[last]) return last / fps;
            int lo = 0, hi = last;
            while (hi - lo > 1) { int mid = (lo + hi) / 2; if (distCurve[mid] < distance) lo = mid; else hi = mid; }
            float span = distCurve[hi] - distCurve[lo];
            float t = span > 1e-6f ? (distance - distCurve[lo]) / span : 0f;
            return (lo + t) / fps;
        }

        /// <summary>How far the clip has travelled (metres) at a time; clamped to the clip.</summary>
        public static float DistanceAt(float[] distCurve, float fps, float time)
        {
            if (distCurve == null || distCurve.Length == 0 || fps <= 0f) return 0f;
            float f = Mathf.Clamp(time * fps, 0f, distCurve.Length - 1);
            int a = Mathf.Min((int)f, distCurve.Length - 1), b = Mathf.Min(a + 1, distCurve.Length - 1);
            return Mathf.Lerp(distCurve[a], distCurve[b], f - a);
        }

        /// <summary>The clip's own speed (m/s) at a time: how fast its baked travel grows there.</summary>
        public static float SpeedAt(float[] distCurve, float fps, float time)
        {
            if (distCurve == null || distCurve.Length < 2 || fps <= 0f) return 0f;
            int a = Mathf.Clamp(Mathf.FloorToInt(time * fps), 0, distCurve.Length - 2);
            return (distCurve[a + 1] - distCurve[a]) * fps;
        }

        /// <summary>
        /// Whether a start hands over to the gait now: once the clip's own speed has reached most of the character's (from there
        /// on the loop fits), or its travel is nearly used up.
        /// </summary>
        public static bool StartDone(float[] distCurve, float fps, float time, float speed) =>
            distCurve == null || time >= (distCurve.Length - 1) / fps * .92f || SpeedAt(distCurve, fps, time) >= speed * .8f && time > .15f;

        /// <summary>The fastest the clip itself goes (m/s).</summary>
        public static float TopSpeed(float[] distCurve, float fps)
        {
            float top = 0f;
            if (distCurve == null) return 0f;
            for (int i = 1; i < distCurve.Length; i++) top = Mathf.Max(top, (distCurve[i] - distCurve[i - 1]) * fps);
            return top;
        }

        /// <summary>
        /// Whether a start clip suits a character setting off at this speed: one that never gets near it (a walking start for a
        /// brisk walk) would be played at double speed for most of a second, so the gait starts straight away instead.
        /// </summary>
        public static bool StartFits(float[] distCurve, float fps, float speed) => TopSpeed(distCurve, fps) >= speed * .6f;

        /// <summary>
        /// Whether the character has outrun a start clip: faster than its own top speed by <see cref="OutrunBy"/>. With movement
        /// weight (phase 6) a run builds up from standing, so it first looks like a walk start; this hands it to the gait once it
        /// is clearly a run. Without weight a run never picks a start, so nothing changes.
        /// </summary>
        public const float OutrunBy = 1.4f;
        public static bool Outrun(float[] distCurve, float fps, float speed) => distCurve != null && speed > TopSpeed(distCurve, fps) * OutrunBy;

        /// <summary>A start never runs longer than this (seconds of the character's time).</summary>
        public const float LongestStart = .5f;

        /// <summary>Where a stop's settle begins: the time with this much of its travel still to go (the capsule stops at once).</summary>
        public static float SettleFrom(float[] distCurve, float fps, float leftToGo)
        {
            if (distCurve == null || distCurve.Length == 0) return 0f;
            return TimeAt(distCurve, fps, distCurve[distCurve.Length - 1] - leftToGo);
        }
    }
}
