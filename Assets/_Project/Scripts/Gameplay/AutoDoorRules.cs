using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    public static class AutoDoorRules
    {
        public const float Reach = 2.2f, MinRunSpeed = 3f, OutsideMargin = .12f;
        public const float MaxEntryMiss = .75f, MaxHeightOffset = 1.1f, MinApproachAlignment = .5f;
        public const float CheckSeconds = .06f;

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
