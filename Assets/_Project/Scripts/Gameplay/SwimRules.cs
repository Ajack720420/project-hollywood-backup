using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// Swimming (SwimWater): who counts as in the water, how fast they swim, and how far the body sinks.
    /// Swimmers move at a fraction of their speed, cannot sprint, jump, vault or crouch, and make no footsteps.
    /// </summary>
    public static class SwimRules
    {
        /// <summary>Movement speed in the water as a share of the speed on land.</summary>
        public const float SpeedFactor = .45f;
        /// <summary>Feet above the swim surface by more than this are out of the water (on the deck, mid-jump).</summary>
        public const float AboveSurface = .3f;
        /// <summary>Feet further under the surface than this are not swimming either (they are under the pool somehow).</summary>
        public const float BelowSurface = .8f;
        /// <summary>Camera pivot drop when swimming (metres), so the view sits just over the water.</summary>
        public const float CameraDrop = .8f;
        /// <summary>Seconds to sink in or climb out (presentation blend).</summary>
        public const float BlendSeconds = .35f;

        /// <summary>Treading water: the head bone (the base of the skull) this far over the waterline, so the shoulders are awash.</summary>
        public const float HeadAboveWater = .26f;
        /// <summary>Swimming strokes: the pelvis this far under the waterline (the back just breaks the surface).</summary>
        public const float StrokePelvisBelow = .1f;
        /// <summary>Swimming strokes: the body is levelled so the head rides this many degrees above the pelvis (the clip
        /// retargets pitched head-down, which reads as diving), by at most StrokeLevelMax degrees.</summary>
        public const float StrokeHeadPitch = 14f, StrokeLevelMax = 40f;
        /// <summary>How quickly the sink follows its target (per second); slow enough to keep the clips' own bob.</summary>
        public const float SinkFollow = 3f;

        /// <summary>Is a character whose feet are at <paramref name="feet"/> in this swim area (its top face)?</summary>
        public static bool Inside(Bounds area, Vector3 feet) =>
            feet.x > area.min.x && feet.x < area.max.x && feet.z > area.min.z && feet.z < area.max.z &&
            feet.y < area.max.y + AboveSurface && feet.y > area.max.y - BelowSurface;

        /// <summary>How far to sink the posed pelvis so a treading head, or a stroking back, sits at the waterline.</summary>
        public static float WantedSink(bool stroking, float pelvisY, float headY, float waterline) =>
            Mathf.Max(0f, pelvisY - (stroking ? waterline - StrokePelvisBelow : waterline + HeadAboveWater - (headY - pelvisY)));

        /// <summary>Degrees to raise a stroking body (about its right axis) so the pelvis-to-head line pitches up by StrokeHeadPitch.</summary>
        public static float LevelCorrection(Vector3 pelvisToHead, Vector3 forward)
        {
            Vector3 f = new Vector3(forward.x, 0f, forward.z).normalized;
            float along = Vector3.Dot(pelvisToHead, f);
            if (along < .05f) return 0f;   // not lying along the facing (a turn, a blend): leave it
            float pitch = Mathf.Atan2(pelvisToHead.y, along) * Mathf.Rad2Deg;
            return Mathf.Clamp(StrokeHeadPitch - pitch, -StrokeLevelMax, StrokeLevelMax);
        }

        /// <summary>The sink limited so the feet stay above the pool floor (the treading feet hang ~0.6 m under the pelvis).</summary>
        public static float ClampToFloor(float sink, float pelvisWorldY, float floorY, float feetBelowPelvis = .62f) =>
            Mathf.Min(sink, Mathf.Max(0f, pelvisWorldY - feetBelowPelvis - (floorY + .08f)));
    }
}
