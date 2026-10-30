using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// The touch lock-on: a toggle that holds the camera on whoever is in front of you, for a short while, so a thumb swinging
    /// the axe doesn't have to aim and move at once. It picks only what the player could see (in range, in front, in the clear)
    /// and lets go when they slip out of sight, so it never tracks through walls.
    /// </summary>
    public static class LockOnRules
    {
        public const float Range = 16f, HalfAngle = 60f, Seconds = 6f, Cooldown = 2.5f, TurnDegreesPerSecond = 540f;

        /// <summary>Yaw in degrees (0 = +Z) from one point to another.</summary>
        public static float YawTo(Vector3 from, Vector3 to) => Mathf.Atan2(to.x - from.x, to.z - from.z) * Mathf.Rad2Deg;

        /// <summary>Does a target at this spot count as in front: within range and within the cone around where the player faces?</summary>
        public static bool InView(Vector3 from, float facingYaw, Vector3 target, out float angle)
        {
            Vector3 flat = new Vector3(target.x - from.x, 0f, target.z - from.z);
            angle = 180f;
            if (flat.sqrMagnitude < .01f || flat.sqrMagnitude > Range * Range) return false;
            angle = Mathf.Abs(Mathf.DeltaAngle(facingYaw, YawTo(from, target)));
            return angle <= HalfAngle;
        }

        /// <summary>Still worth holding: a little past the pick range, so stepping back doesn't drop it at the edge.</summary>
        public static bool Holds(Vector3 from, Vector3 target) =>
            (new Vector3(target.x - from.x, 0f, target.z - from.z)).sqrMagnitude <= (Range + 4f) * (Range + 4f);

        /// <summary>The yaw to turn to this frame, moving toward the target no faster than the turn rate.</summary>
        public static float Steer(float currentYaw, float targetYaw, float deltaTime)
        {
            float gap = Mathf.DeltaAngle(currentYaw, targetYaw), step = TurnDegreesPerSecond * deltaTime;
            return currentYaw + Mathf.Clamp(gap, -step, step);
        }
    }
}
