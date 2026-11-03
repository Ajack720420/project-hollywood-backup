using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// Flashlight tuning. The toggle is host-authoritative (IsFlashlightOn); aim, reach and flicker are presentation;
    /// the visibility rules feed the hunter bot, so a lit survivor trades sight for being easier to spot.
    /// </summary>
    public static class FlashlightRules
    {
        public const float MaxRange = 18f, MinRange = 2.5f, WallSpill = 1.5f;
        // URP spots fall off with the square of the distance: at 3.2 the beam gave a wall 4 m away a sixth of the light
        // the moon gives open ground (NightLightingRules.MoonGain), so switching it on barely showed. At 20 it matches
        // the moon at about 4 m and still reads past 8 m.
        public const float SpotAngle = 58f, InnerSpotAngle = 24f, Intensity = 20f;
        public const float ClickRange = 9f;
        public const float DarkSightRange = 18f, LitSightRange = 38f, BeamNoticeAngle = 27f;
        public const float EyeHeight = 1.35f, CrouchEyeHeight = .95f;

        /// <summary>Beam pitch (degrees, + is down) from the third-person camera pitch: it follows the view, a little higher.</summary>
        public static float BeamPitch(float cameraPitch) => Mathf.Clamp(cameraPitch * .85f - 4f, -30f, 50f);

        /// <summary>Beam reach: stops a little past the first surface it meets, so light does not carry through walls.</summary>
        public static float OccludedRange(float hitDistance) =>
            float.IsNaN(hitDistance) || hitDistance < 0f ? MaxRange : Mathf.Clamp(hitDistance + WallSpill, MinRange, MaxRange);

        /// <summary>Power-up stutter (0-1 brightness) for the first fifth of a second after switching on.</summary>
        public static float PowerUp(float sinceOn)
        {
            if (sinceOn < 0f) return 0f;
            if (sinceOn < .04f) return .55f;
            if (sinceOn < .07f) return .08f;
            if (sinceOn < .12f) return .85f;
            if (sinceOn < .15f) return .3f;
            return 1f;
        }

        public static Vector3 BeamDirection(float yaw, float pitch) => Quaternion.Euler(pitch, yaw, 0f) * Vector3.forward;

        /// <summary>How far away the hunter can pick out a survivor: a lit flashlight carries much further in the dark.</summary>
        public static float SightRange(bool flashlightOn) => flashlightOn ? LitSightRange : DarkSightRange;

        /// <summary>True when <paramref name="point"/> sits inside a beam (within its reach and cone).</summary>
        public static bool InBeam(Vector3 origin, Vector3 direction, Vector3 point, float range = MaxRange)
        {
            Vector3 to = point - origin;
            float distance = to.magnitude;
            return distance > .01f && distance <= range && Vector3.Angle(direction, to) <= BeamNoticeAngle;
        }
    }
}
