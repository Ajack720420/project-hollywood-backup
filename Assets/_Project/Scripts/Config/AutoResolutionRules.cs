using System;

namespace ProjectHollywood.Config
{
    /// <summary>One second of frame times being added up (AutoResolutionRules.AddFrame).</summary>
    public struct FrameWindow
    {
        public float elapsed, sum;
        public int frames;
    }

    /// <summary>Where auto resolution stands (AutoResolutionRules.Step).</summary>
    public struct AutoResolutionState
    {
        /// <summary>The factor on top of Render scale and the phones' 900p cap (1 = none).</summary>
        public float scale;
        public int missedWindows;
        public float nextProbeAt, probeWait, probeEndsAt, judgeAt, holdDownUntil, msBeforeStep;
        public bool probing, judging;
    }

    /// <summary>
    /// Auto resolution on phones (AutoResolution), kept free of the engine so the headless tests can check it. Every second
    /// of play is one window. Two windows in a row over the frame rate's budget step the world's resolution down. A step
    /// that doesn't make frames faster is undone: the phone is busy on the CPU side, and a blurrier picture wouldn't help.
    /// Phones are capped at their frame limit, so headroom can't be measured; instead the scale probes back up after a
    /// wait, and a probe that misses goes back down and waits twice as long. A phone running hot is capped lower.
    /// </summary>
    public static class AutoResolutionRules
    {
        public const float WindowSeconds = 1f;
        /// <summary>A frame this long is a hitch (loading, a hiccup), not load: its window is dropped.</summary>
        public const float HitchSeconds = .25f;
        /// <summary>A window averaging this much over the frame time budget missed it.</summary>
        public const float MissFactor = 1.10f;
        public const int MissedWindowsToStep = 2;
        public const float StepDown = .1f, StepUp = .05f;
        public const float FirstProbeWait = 8f, LongestProbeWait = 60f, ProbeSeconds = 3f;
        /// <summary>A step down is judged this long after it (the first window after a change includes the change itself).</summary>
        public const float SettleSeconds = 2f;
        /// <summary>A step down has to cut the frame time by this share to stay.</summary>
        public const float MinGain = .05f;
        /// <summary>After a step down that didn't help, no more stepping down for this long.</summary>
        public const float HoldSeconds = 30f;
        public const float MinFactor = .6f, MinRenderHeight = 540f;

        public static AutoResolutionState Start(float now) =>
            new AutoResolutionState { scale = 1f, probeWait = FirstProbeWait, nextProbeAt = now + FirstProbeWait };

        /// <summary>
        /// Adds one frame. True when the window is complete, with its average frame time; a window with a hitch in it is
        /// thrown away instead.
        /// </summary>
        public static bool AddFrame(ref FrameWindow window, float deltaTime, out float averageMs)
        {
            averageMs = 0f;
            if (!(deltaTime > 0f)) return false;
            if (deltaTime >= HitchSeconds) { window = default; return false; }
            window.elapsed += deltaTime; window.sum += deltaTime; window.frames++;
            if (window.elapsed < WindowSeconds) return false;
            averageMs = window.sum / window.frames * 1000f;
            window = default;
            return true;
        }

        /// <summary>
        /// Auto resolution holds frame rates up to this one. Above it frames come as fast as the phone manages, so a 90 or
        /// 120 FPS limit (or Unlimited on a fast screen) never walks the world down to the floor chasing a rate it can't reach.
        /// </summary>
        public const int ProtectedFps = 60;

        /// <summary>
        /// The frame time budget: the frame limit, or the display's rate if that's slower (a 90 FPS limit on a 60 Hz screen
        /// is 60), and never faster than ProtectedFps.
        /// </summary>
        public static float TargetMs(int frameLimit, double displayHz)
        {
            // Otherwise a perfectly paced 45 FPS on a 90 Hz phone looks overloaded against a 60 FPS request,
            // repeatedly lowering resolution even though the GPU is keeping up.
            double fps = PlayerSettingsData.EffectiveMobileFrameRate(frameLimit, displayHz);
            return (float)(1000.0 / Math.Min(fps, ProtectedFps));
        }

        /// <summary>The lowest factor: never under MinFactor, and never below MinRenderHeight on screen (from the height before auto).</summary>
        public static float Floor(float heightBeforeAuto) =>
            heightBeforeAuto > 0f ? Math.Clamp(MinRenderHeight / heightBeforeAuto, MinFactor, 1f) : MinFactor;

        /// <summary>
        /// The highest factor for Android's thermal status (PowerManager: 2 moderate, 3 severe and up; -1 or less than 2
        /// leaves it uncapped).
        /// </summary>
        public static float ThermalCap(int status) => status >= 3 ? .7f : status == 2 ? .85f : 1f;

        /// <summary>One finished window. True when the scale changed.</summary>
        public static bool Step(ref AutoResolutionState s, float now, float averageMs, float targetMs, float floor, float cap)
        {
            cap = Math.Max(floor, Math.Min(1f, cap));
            if (s.scale > cap + .001f)
            {
                s.scale = cap; s.probing = s.judging = false; s.missedWindows = 0; s.nextProbeAt = now + s.probeWait;
                return true;
            }
            if (s.scale < floor - .001f) { s.scale = floor; return true; }
            bool missed = averageMs > targetMs * MissFactor;
            if (s.judging)
            {
                if (now < s.judgeAt) return false;
                s.judging = false;
                if (averageMs > s.msBeforeStep * (1f - MinGain))
                {
                    // Lower resolution didn't make frames faster: put it back and stop trying for a while.
                    s.scale = Math.Min(cap, Snap(s.scale + StepDown)); s.holdDownUntil = now + HoldSeconds; s.missedWindows = 0;
                    return true;
                }
            }
            if (s.probing)
            {
                if (missed)
                {
                    s.probing = false; s.scale = Math.Max(floor, Snap(s.scale - StepUp)); s.missedWindows = 0;
                    s.probeWait = Math.Min(LongestProbeWait, s.probeWait * 2f); s.nextProbeAt = now + s.probeWait;
                    return true;
                }
                if (now >= s.probeEndsAt) { s.probing = false; s.probeWait = FirstProbeWait; s.nextProbeAt = now + s.probeWait; }
                return false;
            }
            if (missed)
            {
                if (++s.missedWindows < MissedWindowsToStep || now < s.holdDownUntil || s.scale <= floor + .001f) return false;
                s.missedWindows = 0; s.msBeforeStep = averageMs;
                s.scale = Math.Max(floor, Snap(s.scale - StepDown));
                s.judging = true; s.judgeAt = now + SettleSeconds; s.nextProbeAt = now + s.probeWait;
                return true;
            }
            s.missedWindows = 0;
            if (s.scale < cap - .001f && now >= s.nextProbeAt)
            {
                s.scale = Math.Min(cap, Snap(s.scale + StepUp));
                s.probing = true; s.probeEndsAt = now + ProbeSeconds;
                return true;
            }
            return false;
        }

        // Steps land on round numbers (no 0.8999 after a few rounds); the floor and cap are kept exact.
        private static float Snap(float scale) => (float)Math.Round(scale, 2);
    }
}
