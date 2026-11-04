using System;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// Freakwood Hills' sun shower (SunShowerPresenter): rain and thunder in broad daylight with the sun still out. Everything is
    /// a pure function of the shared clock, so every player has the same weather and hears the same thunder without a single
    /// network message. Phones keep the rain as thick round the player as a PC's, in a smaller box.
    /// </summary>
    public static class SunShowerRules
    {
        // Shader globals the sky, the water, the puddles and the far rain read.
        public const string RainGlobal = "_SunShowerRain", FlashGlobal = "_SunShowerFlash", StrikeGlobal = "_SunShowerStrike", BowGlobal = "_SunShowerBow";

        /// <summary>How hard it is raining (0.25-1): it never stops, it eases and comes on again over a minute or two.</summary>
        public static float Shower(double time)
        {
            double shower = .66 + .24 * Math.Sin(time * .067) + .14 * Math.Sin(time * .173 + 1.3);
            return shower < .25 ? .25f : shower > 1 ? 1f : (float)shower;
        }

        /// <summary>The sun's strength under a shower: a passing cloud takes the edge off, and it stays a sunny day.</summary>
        public static float SunLevel(float shower) => 1f - .24f * shower;

        /// <summary>The rainbow comes out as the rain eases and the sun gets through.</summary>
        public static float BowLevel(float shower)
        {
            float t = (.85f - shower) / .4f;
            t = t < 0f ? 0f : t > 1f ? 1f : t;
            return t * t * (3f - 2f * t);
        }

        // ---------------------------------------------------------------- lightning

        public const double StrikePeriod = 24.0;
        public const int Near = 0, Middle = 1, Far = 2;

        private static double Hash(int i)
        {
            double x = Math.Sin(i * 12.9898 + 4.1) * 43758.5453;
            return x - Math.Floor(x);
        }

        /// <summary>When strike number <paramref name="index"/> happens: one per period, somewhere inside it, so the gaps vary.</summary>
        public static double StrikeTime(int index) => (index + .1 + Hash(index) * .8) * StrikePeriod;

        /// <summary>The first strike after <paramref name="time"/>.</summary>
        public static int NextStrike(double time)
        {
            int index = (int)Math.Floor(time / StrikePeriod) - 1;
            while (StrikeTime(index) <= time) index++;
            return index;
        }

        public static int StrikeKind(int index)
        {
            double h = Hash(index * 7 + 3);
            return h < .3 ? Near : h < .7 ? Middle : Far;
        }

        /// <summary>Which way the bolt comes down, in degrees from where the camera is looking (always somewhere in view).</summary>
        public static float StrikeYaw(int index) => (float)(Hash(index * 3 + 11) * 2.0 - 1.0) * 55f;

        /// <summary>How far off the bolt stands, in metres: past the fence, inside the draw distance.</summary>
        public static float BoltDistance(int kind) => kind == Near ? 150f : kind == Middle ? 215f : 275f;

        /// <summary>Seconds from the flash to the thunder.</summary>
        public static float ThunderDelay(int kind) => kind == Near ? .35f : kind == Middle ? 2.1f : 4.4f;

        public static float FlashStrength(int kind) => kind == Near ? 1f : kind == Middle ? .72f : .48f;

        /// <summary>The flash over time (0-1): a hard first stroke, a dip, a second stroke, gone in about half a second.</summary>
        public static float Flash(float seconds)
        {
            if (seconds < 0f || seconds >= FlashSeconds) return 0f;
            if (seconds < .05f) return seconds / .05f;
            if (seconds < .12f) return 1f - (seconds - .05f) / .07f * .75f;
            if (seconds < .17f) return .25f + (seconds - .12f) / .05f * .5f;
            return .75f * (1f - (seconds - .17f) / (FlashSeconds - .17f));
        }

        public const float FlashSeconds = .55f;

        // ---------------------------------------------------------------- what a screen draws

        public static int Drops(bool desktop) => desktop ? 2000 : 650;

        /// <summary>Width and depth of the rain's box: about the same drops per cubic metre on both, ending nearer a phone's camera.</summary>
        public static float FallWidth(bool desktop) => desktop ? 26f : 15f;

        // A phone renders fewer pixels on a smaller screen and has no TAA to steady a sub-pixel line, so each of its drops is wider
        // and longer and its rings bigger, or they would flicker and vanish: the same rain, drawn to survive the screen.
        public static float DropWidthMin(bool desktop) => desktop ? .016f : .03f;
        public static float DropWidthMax(bool desktop) => desktop ? .028f : .048f;
        public static float DropLength(bool desktop) => desktop ? .055f : .075f;
        public static float RingSizeMin(bool desktop) => desktop ? .1f : .16f;
        public static float RingSizeMax(bool desktop) => desktop ? .2f : .3f;

        /// <summary>How strong the far rain is drawn: a phone has one ring doing the work of a PC's two.</summary>
        public static float FarRainStrength(bool desktop) => desktop ? 1f : 1.5f;

        public static float SplashesPerSecond(bool desktop) => desktop ? 46f : 16f;

        /// <summary>The little upward flicks in a splash: a PC's extra, a phone gets the rings alone.</summary>
        public static bool SplashFlicks(bool desktop) => desktop;

        /// <summary>Rings of far rain round the camera. Each is about a screen of blended pixels at worst, so phones draw one.</summary>
        public static int FarRings(bool desktop) => desktop ? 2 : 1;
    }
}
