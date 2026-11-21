using System;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// When the night mist hides a static piece completely (FogDetailCulling). The maps use exponential-squared fog, so a
    /// piece at view depth d keeps exp(-(density d)^2) of its own colour. A piece is skipped once its height on a 900p
    /// screen times that share falls under VisiblePixels: at that point it differs from the mist round it by less than one
    /// pixel's worth, whatever its colour. Small pieces go first and big ones last; indoors the haze is thin, so nothing goes.
    /// Only pieces wholly below the eye are skipped: those are seen against fogged ground. One that rises above the eye can
    /// stand against the sky, which is darker than the mist, so even a fully fogged roof or treetop still shows as a
    /// silhouette there (it goes only at the far clip).
    /// </summary>
    public static class FogCullRules
    {
        /// <summary>The render height the pixel rule is judged at (the phone and desktop default, 900p).</summary>
        public const float ReferenceHeight = 900f;

        /// <summary>A piece is skipped when its screen height in pixels times the share the mist lets through is below this.</summary>
        public const float VisiblePixels = 1f;

        /// <summary>Pieces bigger than this (metres across) are never skipped by the mist rule; the far clip handles them.</summary>
        public const float LargestSize = 32f;

        /// <summary>Size classes: half-octave steps from 1/16 m up to LargestSize.</summary>
        public const float SmallestSize = 1f / 16f;
        public const int ClassesPerOctave = 2;
        public static readonly int ClassCount = SizeClass(LargestSize) + 1;

        /// <summary>How much of a piece's own colour shows through exponential-squared mist at view depth <paramref name="depth"/>.</summary>
        public static double Transmittance(double depth, double density) => Math.Exp(-(depth * density) * (depth * density));

        /// <summary>Pixels per radian of vertical view at ReferenceHeight for a vertical field of view in degrees.</summary>
        public static float PixelsPerRadian(float fieldOfViewDegrees) =>
            ReferenceHeight / (Math.Max(1f, fieldOfViewDegrees) * (float)(Math.PI / 180.0));

        /// <summary>The smallest class whose size is at least <paramref name="size"/> (a piece is judged as its class's size, never smaller).</summary>
        public static int SizeClass(float size)
        {
            if (!(size > SmallestSize)) return 0;
            double octaves = Math.Log(size / SmallestSize, 2.0);
            return (int)Math.Ceiling(octaves * ClassesPerOctave - 1e-6);
        }

        /// <summary>The size (metres) a class stands for.</summary>
        public static float ClassSize(int sizeClass) => SmallestSize * (float)Math.Pow(2.0, sizeClass / (double)ClassesPerOctave);

        /// <summary>
        /// View depth (metres) past which a piece of <paramref name="size"/> is hidden by the mist, or +infinity when the mist
        /// never hides it before <paramref name="maxDepth"/> (thin haze, big pieces).
        /// </summary>
        public static float CullDepth(float size, float density, float pixelsPerRadian, float maxDepth = 400f)
        {
            if (!(density > 1e-5f) || size > LargestSize) return float.PositiveInfinity;
            // Seen(d) = size * ppr / d * T(d) only falls with depth, so bisect for where it crosses VisiblePixels.
            double Seen(double d) => size * pixelsPerRadian / d * Transmittance(d, density);
            if (Seen(maxDepth) >= VisiblePixels) return float.PositiveInfinity;
            double near = .5, far = maxDepth;
            if (Seen(near) < VisiblePixels) return (float)near;
            for (int i = 0; i < 40; i++)
            {
                double mid = (near + far) * .5;
                if (Seen(mid) >= VisiblePixels) near = mid; else far = mid;
            }
            return (float)far;
        }

        /// <summary>Fills <paramref name="into"/> (ClassCount long) with each size class's cull depth for this mist and view.</summary>
        public static void Table(float density, float fieldOfViewDegrees, float[] into)
        {
            float ppr = PixelsPerRadian(fieldOfViewDegrees);
            for (int c = 0; c < into.Length; c++) into[c] = CullDepth(ClassSize(c), density, ppr);
        }

        /// <summary>
        /// Should a piece be skipped? <paramref name="nearDepth"/> is its nearest point's depth along the view (centre depth
        /// minus radius); pieces level with or behind the camera are never skipped (frustum culling has them anyway).
        /// </summary>
        public static bool Hidden(float nearDepth, float cullDepth, float top, float eyeHeight) =>
            nearDepth > 0f && nearDepth * StaleMargin > cullDepth && top < eyeHeight;

        /// <summary>
        /// Each piece is judged once every Frames frames, so a turning camera could bring one nearer in depth before it is
        /// judged again: it is judged as this much nearer than it is.
        /// </summary>
        public const float StaleMargin = .85f;

        /// <summary>
        /// High's ambient occlusion first draws every opaque piece a second time, into a depth-and-normals texture (the
        /// normals prepass: about 40% of the draw calls in Detroit's heaviest views on PC). A piece deep enough in the mist
        /// that it keeps under this share of its own colour skips only that draw. It still draws itself, so its silhouette
        /// against the sky stays; what goes is its own ambient occlusion and its entry in the depth texture, both of which
        /// the mist all but erases there (same-frame pictures, 17 Nov 2026: nothing over 1/255).
        /// </summary>
        public const float PrepassTransmittance = .05f;

        /// <summary>View depth past which the mist leaves a piece under PrepassTransmittance of its colour (+infinity in clear air).</summary>
        public static float PrepassDepth(float density) =>
            density > 1e-5f ? (float)(Math.Sqrt(-Math.Log(PrepassTransmittance)) / density) : float.PositiveInfinity;

        /// <summary>
        /// Does a piece skip the normals prepass? Judged as StaleMargin nearer than it is, like Hidden; there is no eye rule,
        /// because the piece itself is still drawn.
        /// </summary>
        public static bool SkipsPrepass(float nearDepth, float prepassDepth) => nearDepth > 0f && nearDepth * StaleMargin > prepassDepth;

        /// <summary>Frames a full pass over every piece is spread across.</summary>
        public const int Frames = 3;
    }
}
