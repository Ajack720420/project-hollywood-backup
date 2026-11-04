using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// Aiming down sights with a gun at a hangout, the way a shooter does it: hold the left trigger (L2 / LT) or the right mouse
    /// button and the camera pulls in and zooms, the stick slows down, the shot tightens and a pad's aim assist pulls a close
    /// target in. Pure numbers, kept here so they can be tested without a controller.
    /// </summary>
    public static class HangoutAimRules
    {
        /// <summary>Seconds to go from the hip to fully aimed (and back).</summary>
        public const float BlendSeconds = .13f;
        /// <summary>The look stick / mouse runs at this share of its speed when fully aimed.</summary>
        public const float AimedLookScale = .5f;
        /// <summary>The camera boom is this share of its length when fully aimed (closer over the shoulder).</summary>
        public const float AimedBoomScale = .6f;
        /// <summary>The cone of a gun's spread shrinks to this share while aimed (the shotgun keeps more of it).</summary>
        public const float AimedSpreadScale = .3f, AimedShotgunSpreadScale = .6f;
        /// <summary>A pad's aim assist pulls a shot to a target this close to the crosshair (half-angle, degrees).</summary>
        public const float PadHipAssistDegrees = 2.5f, PadAimedAssistDegrees = 6f;
        /// <summary>Within this half-angle of a target the stick slows to FrictionScale, so it is easier to stay on them.</summary>
        public const float FrictionDegrees = 4.5f, FrictionScale = .6f;
        /// <summary>The farthest target (metres) the stick friction notices.</summary>
        public const float FrictionRange = 40f;
        /// <summary>The touch screen's assist half-angle (HangoutTouchRules.TouchAssistDegrees, repeated here so this file stands alone).</summary>
        public const float TouchAssistDegrees = 7f;

        /// <summary>Camera field of view while fully aimed, as a share of the normal one.</summary>
        public static float ZoomFactor(HangoutGun gun)
        {
            switch (gun)
            {
                case HangoutGun.Pistol: return .8f;
                case HangoutGun.Smg: return .76f;
                case HangoutGun.Shotgun: return .86f;
                default: return 1f;
            }
        }

        /// <summary>Step the 0..1 aim blend toward aimed (<paramref name="aiming"/>) or the hip.</summary>
        public static float Step(float blend, bool aiming, float dt) =>
            Mathf.MoveTowards(blend, aiming ? 1f : 0f, Mathf.Max(0f, dt) / BlendSeconds);

        public static float FovScale(HangoutGun gun, float blend) => Mathf.Lerp(1f, ZoomFactor(gun), Mathf.Clamp01(blend));
        public static float BoomScale(float blend) => Mathf.Lerp(1f, AimedBoomScale, Mathf.Clamp01(blend));

        /// <summary>How fast the look runs: slower the more aimed, and slower again while the crosshair is on a target.</summary>
        public static float LookMultiplier(float blend, bool onTarget) =>
            Mathf.Lerp(1f, AimedLookScale, Mathf.Clamp01(blend)) * (onTarget ? FrictionScale : 1f);

        /// <summary>The spread a shot gets: the gun's own cone, tightened when the player aimed.</summary>
        public static float SpreadScale(bool aiming, HangoutGun gun = HangoutGun.Pistol) =>
            !aiming ? 1f : gun == HangoutGun.Shotgun ? AimedShotgunSpreadScale : AimedSpreadScale;

        /// <summary>The half-angle of the shot's assist: a touch screen's, a pad's (bigger while aimed), or none for a mouse.</summary>
        public static float AssistDegrees(bool touch, bool pad, bool aimed)
        {
            if (touch) return TouchAssistDegrees;
            if (pad) return aimed ? PadAimedAssistDegrees : PadHipAssistDegrees;
            return 0f;
        }

        /// <summary>Whether the crosshair is close enough to a target for the stick to slow down (angle in degrees).</summary>
        public static bool OnTarget(float angleDegrees, float distance) =>
            angleDegrees <= FrictionDegrees && distance > .5f && distance <= FrictionRange;

        /// <summary>The crosshair's size: full size from the hip, shrinking to a tight cross when aimed.</summary>
        public static float ReticleScale(float blend) => Mathf.Lerp(1.15f, .65f, Mathf.Clamp01(blend));
    }
}
