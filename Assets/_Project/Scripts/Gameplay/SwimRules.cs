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
        /// <summary>A foot comes no higher than this under the waterline (the kick's heel otherwise breaks the surface).</summary>
        public const float FeetBelowWater = .12f;

        /// <summary>Is a character whose feet are at <paramref name="feet"/> in this swim area (its top face)?</summary>
        public static bool Inside(Bounds area, Vector3 feet) =>
            feet.x >= area.min.x && feet.x <= area.max.x && feet.z >= area.min.z && feet.z <= area.max.z &&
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

        /// <summary>Hauling out onto an edge: its top may be at most this far over the waterline (a dock is ~0.7 m, a yacht's
        /// side 2.5 m), and the climb takes this long (the swim_out clip, a 1.1 s pull-up, plays a little fast over it).</summary>
        public const float HaulOutMaxRise = 1.15f, HaulOutMinRise = .05f, HaulOutSeconds = .9f;

        /// <summary>
        /// Is there an edge a swimmer at <paramref name="feet"/> heading <paramref name="dir"/> can haul out onto? Something
        /// solid just ahead at the waterline, with a flat walkable top within HaulOutMaxRise of the water and not itself water.
        /// <paramref name="landing"/> is where the feet go (just over the edge), <paramref name="edge"/> what was climbed.
        /// </summary>
        public static bool FindHaulOut(Vector3 feet, Vector3 dir, float waterline, float radius, float height, Transform self, out Vector3 landing, out Transform edge)
        {
            landing = default; edge = null;
            // Probe from the waterline up to the reach every 20 cm: a dock's deck is a slab near its top with open water under
            // it, so a ray at the waterline alone passes beneath the edge the swimmer is pressed against.
            RaycastHit wall = default; bool found = false;
            for (float h = .05f; h <= HaulOutMaxRise - .05f; h += .2f)
            {
                Vector3 probe = new Vector3(feet.x, Mathf.Max(feet.y + .25f, waterline + h), feet.z);
                foreach (var hit in Physics.RaycastAll(probe, dir, radius + .5f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                {
                    if (self != null && hit.transform.IsChildOf(self)) continue;
                    if (!found || hit.distance < wall.distance) { wall = hit; found = true; }
                }
            }
            if (!found) return false;
            // Straight ahead first, then beside it along the edge (a bench, a post or a cleat can stand right at the edge).
            Vector3 side = Vector3.Cross(Vector3.up, dir).normalized;
            foreach (float off in new[] { 0f, .6f, -.6f, 1.2f, -1.2f })
            {
                Vector3 over = wall.point + dir * (radius + .3f) + side * off; over.y = waterline + HaulOutMaxRise + .3f;
                if (!Physics.Raycast(over, Vector3.down, out var top, HaulOutMaxRise + .5f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                float rise = top.point.y - waterline;
                if (rise < HaulOutMinRise || rise > HaulOutMaxRise || top.normal.y < .75f) continue;
                if (SwimWater.At(top.point + Vector3.up * .02f) != null) continue;   // more water (the swim surface), not an edge
                // Over the edge, not through a wall: just above the top, the way from the swimmer to the landing must be open.
                Vector3 above = new Vector3(feet.x, top.point.y + .2f, feet.z), toLanding = new Vector3(top.point.x - feet.x, 0f, top.point.z - feet.z);
                bool blocked = false;
                foreach (var hit in Physics.RaycastAll(above, toLanding.normalized, toLanding.magnitude, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                    if (self == null || !hit.transform.IsChildOf(self)) { blocked = true; break; }
                if (blocked) continue;
                Vector3 spot = top.point + Vector3.up * .02f;
                if (!GameplayPhysics.CanOccupy(spot + Vector3.up * .03f, height, radius, self)) continue;
                landing = spot; edge = wall.transform;
                return true;
            }
            return false;
        }

        /// <summary>The sink limited so the feet stay above the pool floor (the treading feet hang ~0.6 m under the pelvis).</summary>
        public static float ClampToFloor(float sink, float pelvisWorldY, float floorY, float feetBelowPelvis = .62f) =>
            Mathf.Min(sink, Mathf.Max(0f, pelvisWorldY - feetBelowPelvis - (floorY + .08f)));
    }
}
