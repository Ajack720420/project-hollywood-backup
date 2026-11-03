using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    public static class AutoDoorRules
    {
        // MinRunSpeed sits under Diddy's walk (2.16 m/s): at 3 only his sprint opened a door, so walking into one from
        // outside left him pushing on it. Standing still, a slow shuffle and crouching still leave it shut.
        public const float Reach = 2.2f, MinRunSpeed = 1.8f, OutsideMargin = .12f;
        public const float MaxEntryMiss = .75f, MaxHeightOffset = 1.1f, MinApproachAlignment = .5f;
        public const float CheckSeconds = .06f;
        /// <summary>How far either side of a non-house door its indoors / outdoors is judged (past a porch canopy's depth).</summary>
        public const float EntryProbeDistance = 2.5f;
        /// <summary>Nothing overhead for this far up counts as the street side of a non-house door.</summary>
        public const float OpenSkyReach = 40f;

        // Inward points from the closed doorway into its house. Test the movement path, not camera facing or proximity
        // alone: walking beside a door, running past it, and moving anywhere on its inside must all leave it alone.
        public static bool Approaching(Vector3 feet, Vector3 doorCentre, Vector3 inward, Vector3 velocity, bool crouching)
        {
            if (crouching || !GameplayPhysics.IsFinite(feet) || !GameplayPhysics.IsFinite(doorCentre) ||
                !GameplayPhysics.IsFinite(inward) || !GameplayPhysics.IsFinite(velocity)) return false;
            if (Mathf.Abs(feet.y + .9f - doorCentre.y) > MaxHeightOffset) return false;
            inward.y = 0; velocity.y = 0;
            if (inward.sqrMagnitude < .01f || velocity.sqrMagnitude < MinRunSpeed * MinRunSpeed) return false;
            inward.Normalize();
            Vector3 offset = feet - doorCentre; offset.y = 0;
            if (offset.sqrMagnitude > Reach * Reach) return false;
            float outside = -Vector3.Dot(offset, inward);
            if (outside <= OutsideMargin) return false;
            float into = Vector3.Dot(velocity, inward);
            if (into < velocity.magnitude * MinApproachAlignment) return false;
            Vector3 crossing = offset + velocity * (outside / into);
            return crossing.sqrMagnitude <= MaxEntryMiss * MaxEntryMiss;
        }
    }
}
