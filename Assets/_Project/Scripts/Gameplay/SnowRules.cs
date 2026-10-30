using System;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// How much of the White Party's snowstorm a screen draws (SnowfallPresenter). Phones keep the snow round the player as
    /// thick as a PC's and give up what costs them most for least: far flakes (a pixel or two at a phone's render size, but
    /// each one simulated and rebuilt as a quad every frame, the storm's main processor cost) and some of the big faint
    /// veils (about a full screen of blended pixels, the storm's main graphics cost).
    /// </summary>
    public static class SnowRules
    {
        /// <summary>Share of the PC's particles the drift, lamplight and glints keep.</summary>
        public static float ParticleShare(bool desktop) => desktop ? 1f : .55f;

        /// <summary>
        /// Share of the PC's close flakes (the big ones just ahead of the camera that sell the storm). Phones keep most:
        /// they are a few hundred particles over a few hundredths of the screen.
        /// </summary>
        public static float CloseShare(bool desktop) => desktop ? 1f : .8f;

        /// <summary>Share of the PC's flakes in the main fall. Its box shrinks to match (FallWidth), so it falls as thick.</summary>
        public static float FallShare(bool desktop) => desktop ? 1f : .4f;

        /// <summary>Width and depth of the fall's box: as many flakes per cubic metre as a PC's, ending nearer the camera.</summary>
        public static float FallWidth(float boxSize, bool desktop) => boxSize * (float)Math.Sqrt(FallShare(desktop));

        /// <summary>Seconds between veils (each lives 6 s).</summary>
        public static float VeilInterval(bool desktop) => desktop ? .3f : .45f;

        /// <summary>A veil's peak opacity. Phones' fewer veils are each a little denser, so far streets keep most of the haze.</summary>
        public static float VeilPeak(bool desktop) => desktop ? .2f : .25f;
    }
}
