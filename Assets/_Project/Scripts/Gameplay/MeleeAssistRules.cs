using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// Melee that lands where the player meant it, as in an action game. A swing picks the opponent nearest the middle of the
    /// view within reach of a lunge (the swing's target, replicated with the swing), Diddy's lunge steers onto them and stops
    /// at striking distance instead of running past, the body turns into the blow, and the blade sweeps a wide arc in front
    /// with a little extra reach for the target. A target who starts a dodge is no longer followed: the lunge carries on
    /// along its last line, so a read swing can still be evaded (EvadeRules).
    /// </summary>
    public static class MeleeAssistRules
    {
        /// <summary>An axe swing picks a target this far away at most (a bat, with no lunge, nearer), and within this many
        /// degrees of where the player faces.</summary>
        public const float MagnetRange = 4.6f, BatMagnetRange = 3.1f, MagnetHalfAngle = 55f;
        /// <summary>The lunge stops this far (centre to centre) from its target: the blade's sweet spot, short of a collision.</summary>
        public const float StrikeDistance = 1.15f;
        /// <summary>Lunge speed onto a target, and how fast the drawn body turns into the blow (degrees per second).</summary>
        public const float TargetLungeSpeed = 8f, TurnDegreesPerSecond = 900f;
        /// <summary>The blade's sweep: half-angle in front of the swing, and right up close (inside CloseRange) a wider one.</summary>
        public const float SweepHalfAngle = 70f, CloseHalfAngle = 115f, CloseRange = .9f;
        /// <summary>The swing's own target is caught a little further out and a little wider (what you see is what you hit).</summary>
        public const float TargetReachBonus = .45f, TargetHalfAngle = 85f;
        /// <summary>Opponents more than this far above or below aren't in the swing (stairs, a balcony).</summary>
        public const float MaxHeightGap = 1.3f;

        /// <summary>
        /// How good a target a point is for a swing from <paramref name="from"/> facing <paramref name="facingYaw"/> that can
        /// reach <paramref name="range"/>: lower is better, the angle off centre counting most. False when it is out of range
        /// or outside the cone (right up close, anything in front of the shoulders counts).
        /// </summary>
        public static bool Score(Vector3 from, float facingYaw, Vector3 target, float range, out float score)
        {
            score = float.MaxValue;
            Vector3 flat = new Vector3(target.x - from.x, 0f, target.z - from.z);
            float distance = flat.magnitude;
            if (distance > range || Mathf.Abs(target.y - from.y) > MaxHeightGap) return false;
            float angle = distance < .05f ? 0f : Mathf.Abs(Mathf.DeltaAngle(facingYaw, LockOnRules.YawTo(from, target)));
            if (angle > (distance < CloseRange ? CloseHalfAngle : MagnetHalfAngle)) return false;
            score = angle / MagnetHalfAngle + .6f * distance / Mathf.Max(.1f, range);
            return true;
        }

        /// <summary>
        /// This step's lunge onto a target at <paramref name="target"/>: along <paramref name="direction"/> (already pointed at
        /// them, or the last line if they dodged) at <paramref name="speed"/>, but never closer than StrikeDistance.
        /// </summary>
        public static Vector3 LungeStep(Vector3 from, Vector3 target, Vector3 direction, float speed, float deltaTime)
        {
            direction.y = 0f;
            if (direction.sqrMagnitude < 1e-6f) return Vector3.zero;
            direction.Normalize();
            Vector3 flat = new Vector3(target.x - from.x, 0f, target.z - from.z);
            float room = Mathf.Max(0f, Vector3.Dot(flat, direction) - StrikeDistance);
            return direction * Mathf.Min(speed * deltaTime, room);
        }

        /// <summary>
        /// Is <paramref name="target"/> under the blade of a swing from <paramref name="from"/> along
        /// <paramref name="swingDirection"/> with this reach? The swing's own target gets the bonus reach and the wider arc.
        /// </summary>
        public static bool InSweep(Vector3 from, Vector3 swingDirection, Vector3 target, float reach, bool isTarget)
        {
            if (Mathf.Abs(target.y - from.y) > MaxHeightGap) return false;
            Vector3 flat = new Vector3(target.x - from.x, 0f, target.z - from.z);
            float distance = flat.magnitude;
            if (distance > reach + (isTarget ? TargetReachBonus : 0f)) return false;
            if (distance < .05f) return true;
            swingDirection.y = 0f;
            if (swingDirection.sqrMagnitude < 1e-6f) return true;
            float angle = Vector3.Angle(swingDirection, flat);
            float half = distance < CloseRange ? CloseHalfAngle : isTarget ? TargetHalfAngle : SweepHalfAngle;
            return angle <= half;
        }

        /// <summary>The drawn body's yaw this frame, turning from <paramref name="shown"/> toward <paramref name="wanted"/>.</summary>
        public static float Turn(float shown, float wanted, float deltaTime)
        {
            float gap = Mathf.DeltaAngle(shown, wanted), step = TurnDegreesPerSecond * Mathf.Max(0f, deltaTime);
            return shown + Mathf.Clamp(gap, -step, step);
        }
    }
}
