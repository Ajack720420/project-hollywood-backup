using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectHollywood.Motion
{
    /// <summary>
    /// When a clip's feet are on the ground. The bake measures the toe joint's height at every frame; a foot is down while it
    /// is within <see cref="Band"/> of the lowest it goes in the clip. Windows are (start, end) pairs in seconds, end exclusive,
    /// earliest first. In a loop a window across the loop point keeps its start and ends past the clip's duration.
    /// </summary>
    public static class MotionContacts
    {
        public const float Band = .025f;

        public static float[] Windows(float[] height, bool loop, float fps)
        {
            // A plant lasts two frames or more; a sprint's can be a single frame at 30 fps, so a foot that would otherwise
            // have no plant at all keeps its one-frame ones.
            var windows = Windows(height, loop, fps, 2);
            return windows.Length >= 2 ? windows : Windows(height, loop, fps, 1);
        }

        private static float[] Windows(float[] height, bool loop, float fps, int shortest)
        {
            int n = height.Length;
            if (n == 0) return new float[0];
            float low = float.MaxValue;
            for (int f = 0; f < n; f++) low = Mathf.Min(low, height[f]);
            var down = new bool[n]; bool all = true;
            for (int f = 0; f < n; f++) { down[f] = height[f] <= low + Band; all &= down[f]; }
            if (all) return new[] { 0f, n / fps };
            // A loop is read from its first frame that is up, so a window across the loop point stays whole.
            int first = loop ? Array.IndexOf(down, false) : 0;
            var pairs = new List<(float start, float end)>();
            int from = -1;
            for (int k = 0; k <= n; k++)
            {
                int f = first + k;
                bool isDown = k < n && (loop ? down[f % n] : f < n && down[f]);
                if (isDown) { if (from < 0) from = f; continue; }
                if (from < 0) continue;
                if (f - from >= shortest) { float start = (from % n) / fps; pairs.Add((start, start + (f - from) / fps)); }
                from = -1;
            }
            pairs.Sort((a, b) => a.start.CompareTo(b.start));
            var result = new float[pairs.Count * 2];
            for (int i = 0; i < pairs.Count; i++) { result[2 * i] = pairs[i].start; result[2 * i + 1] = pairs[i].end; }
            return result;
        }

        /// <summary>Whether the foot is down at this clip time (loops wrap).</summary>
        public static bool IsDown(float[] windows, float time, float duration, bool loop)
        {
            if (windows == null) return false;
            if (loop && duration > 0f) time = Mathf.Repeat(time, duration);
            for (int i = 0; i + 1 < windows.Length; i += 2)
            {
                float start = windows[i], end = windows[i + 1];
                if (time >= start && time < end) return true;
                if (loop && end > duration && time < end - duration) return true;
            }
            return false;
        }
    }
}
