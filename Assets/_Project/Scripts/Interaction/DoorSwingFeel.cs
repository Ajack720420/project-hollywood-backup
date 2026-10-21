using UnityEngine;

namespace ProjectHollywood.Interaction
{
    /// <summary>
    /// Presentation curve for hinged doors: a push that slows into the open stop, a swing that speeds up into the frame,
    /// and a small bounce back off whichever stop the leaf hits. Total swing time matches the old constant-speed swing.
    /// </summary>
    public static class DoorSwingFeel
    {
        public const float ReboundSeconds = .4f;
        private const float OpenReboundDegrees = 3f, CloseReboundDegrees = 1.8f, MinReboundTravel = 30f;

        // Starts at 0.4x and ends at 1.6x the average speed; opening runs it backwards.
        private static float Curve(float t) => t * (.4f + .6f * t);

        /// <summary>0..1 share of the swing done after <paramref name="t"/> of its duration.</summary>
        public static float Ease(float t, bool opening)
        {
            t = Mathf.Clamp01(t);
            return opening ? 1f - Curve(1f - t) : Curve(t);
        }

        public static float Duration(float degrees, float rotationSpeed) => rotationSpeed > 0f ? Mathf.Abs(degrees) / rotationSpeed : 0f;

        /// <summary>How far the leaf bounces back after travelling <paramref name="travelled"/> degrees; short nudges don't bounce.</summary>
        public static float ReboundDegrees(float travelled, bool opening) =>
            travelled < MinReboundTravel ? 0f : (opening ? OpenReboundDegrees : CloseReboundDegrees) * Mathf.Clamp01(travelled / 90f);

        /// <summary>Degrees back off the stop (never past it): two quick, decaying bumps.</summary>
        public static float Rebound(float sinceStop, float amplitude) =>
            sinceStop < 0f || sinceStop >= ReboundSeconds ? 0f
                : amplitude * Mathf.Exp(-sinceStop / .09f) * Mathf.Abs(Mathf.Sin(sinceStop * Mathf.PI * 7f));
    }
}
