using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// Feet on the ground (locomotion plan phase 3, 3.6). The drawn body's height follows the capsule through a short spring,
    /// so a step up the capsule takes in one physics tick is a glide; each foot is put on the ground under it (keeping the
    /// clip's own lift), the pelvis drops so the lower foot can reach; a foot the clip says is down stays where it landed until
    /// the clip lifts it or it would have to stretch too far. Pure, so it is checked headlessly; FootGrounding does the bones.
    /// </summary>
    public static class GroundingRules
    {
        /// <summary>The drawn body's height follows the capsule with this smoothing time (seconds).</summary>
        public const float HeightSmoothSeconds = .1f;
        /// <summary>A height jump bigger than this is a teleport, a respawn or a fall's end: no smoothing.</summary>
        public const float HeightSnap = .9f;
        /// <summary>How far the pelvis may drop to let the lower foot reach, or rise (metres).</summary>
        public static float PelvisDropMost = -.35f; public const float PelvisRaiseMost = .1f;
        /// <summary>The pelvis offset follows its target through a spring with this smoothing time (no pops on stair edges).</summary>
        public static float PelvisSmoothSeconds = .1f;
        /// <summary>Most a foot is tilted to the ground's slope (degrees).</summary>
        public const float MaxAnkleTilt = 25f;
        /// <summary>A locked foot lets go once holding it would leave it this far from where the clip has it (metres, flat).</summary>
        public const float LockReleaseDistance = .12f;
        /// <summary>A released lock's leftover offset decays through a critically damped spring with this smoothing time (seconds).</summary>
        public static float LockReleaseSeconds = .07f;
        /// <summary>The ankle tilt fades in and out over this long (seconds).</summary>
        public const float LockBlendSeconds = .08f;
        /// <summary>A foot this high above its resting height is in the air: no ankle tilt and no lock (metres).</summary>
        public const float LiftedAbove = .12f;

        /// <summary>
        /// One step of a critically damped spring on a height (Unity's SmoothDamp written out): the drawn body's height after
        /// the capsule's. A jump bigger than <see cref="HeightSnap"/> is taken at once.
        /// </summary>
        public static float FollowHeight(float shown, float target, ref float velocity, float smoothSeconds, float dt)
        {
            if (dt <= 0f) return shown;
            if (Mathf.Abs(target - shown) > HeightSnap) { velocity = 0f; return target; }
            smoothSeconds = Mathf.Max(.0001f, smoothSeconds);
            float omega = 2f / smoothSeconds, x = omega * dt;
            float decay = 1f / (1f + x + .48f * x * x + .235f * x * x * x);
            float change = shown - target, temp = (velocity + omega * change) * dt;
            velocity = (velocity - omega * temp) * decay;
            float next = target + (change + temp) * decay;
            if (target - shown > 0f == next > target) { next = target; velocity = 0f; }
            return next;
        }

        /// <summary>The climb rate the height spring carries, smoothed over this long (seconds).</summary>
        public const float TrendSeconds = .15f;

        /// <summary>
        /// The drawn body's height after the capsule's, for stairs as well as single steps. A plain spring lags a steady climb by
        /// its speed times the smoothing time (22 cm jogging up stairs); this one carries the capsule's recent climb rate (a
        /// <see cref="TrendSeconds"/> average) forward each frame, never past the capsule, and springs only the rest: the
        /// steps' pops are smoothed, the climb itself is not lagged.
        /// </summary>
        public static float FollowHeightTrend(float shown, float target, ref float velocity, ref float trend, ref float lastTarget, float dt)
        {
            if (dt <= 0f) return shown;
            if (Mathf.Abs(target - shown) > HeightSnap || Mathf.Abs(target - lastTarget) > HeightSnap)
            { velocity = 0f; trend = 0f; lastTarget = target; return target; }
            float rate = (target - lastTarget) / dt; lastTarget = target;
            trend = Mathf.Lerp(trend, rate, 1f - Mathf.Exp(-dt / TrendSeconds));
            float carried = shown + trend * dt;
            if ((trend > 0f && carried > target) || (trend < 0f && carried < target)) carried = target;
            float next = FollowHeight(carried, target, ref velocity, HeightSmoothSeconds, dt);
            // Never past the capsule from the side it came from (the spring's own guard does not hold from on the target).
            if ((shown <= target && next > target) || (shown >= target && next < target)) { next = target; velocity = 0f; }
            return next;
        }

        /// <summary>
        /// Where a foot's ankle goes (world height): on the ground under it plus the ankle's resting height, plus whatever the
        /// clip lifts it above its own floor (a swinging foot keeps its swing; a planted one sits on the ground).
        /// </summary>
        public static float AnkleTarget(float groundY, float animatedAnkleY, float floorY, float restAnkleHeight)
        {
            float lift = Mathf.Max(0f, animatedAnkleY - floorY - restAnkleHeight);
            return groundY + restAnkleHeight + lift;
        }

        /// <summary>
        /// How far a foot rises (metres, below zero: drops): by how much higher the ground under it is than the ground under the
        /// body (the clip's floor), plus how far the drawn body lags below the capsule (the height spring), so the planted foot
        /// stays on the real ground. On flat ground with no lag it is zero: nothing moves.
        /// </summary>
        public static float FootRaise(float groundUnderFoot, float groundUnderBody, float capsuleY, float drawnRootY) =>
            groundUnderFoot - groundUnderBody + (capsuleY - drawnRootY);

        /// <summary>A foot's rise follows its target with this smoothing time (the ground jumps a riser at a stair's edge).</summary>
        public static float FootSmoothSeconds = .06f;

        /// <summary>How far the pelvis moves so the lower foot can reach (from each foot's needed change), clamped.</summary>
        public static float PelvisOffset(float needLeft, float needRight) =>
            Mathf.Clamp(Mathf.Min(needLeft, needRight, 0f), PelvisDropMost, PelvisRaiseMost);

        /// <summary>A ground normal limited to <see cref="MaxAnkleTilt"/> from straight up.</summary>
        public static Vector3 ClampNormal(Vector3 normal)
        {
            if (normal.sqrMagnitude < 1e-6f) return Vector3.up;
            normal.Normalize();
            float angle = Vector3.Angle(Vector3.up, normal);
            if (angle <= MaxAnkleTilt) return normal;
            Vector3 axis = Vector3.Cross(Vector3.up, normal);
            return axis.sqrMagnitude < 1e-8f ? Vector3.up : (Quaternion.AngleAxis(MaxAnkleTilt, axis.normalized) * Vector3.up).normalized;
        }

        /// <summary>
        /// One foot's lock: whether it is held and where, whether it let go early this plant, and after a release the offset still
        /// carried from where it was held (decaying to nothing), with its rate. Weight is 1 while held, then the offset's share.
        /// </summary>
        public struct FootLock
        {
            public bool held, spent;
            public Vector3 at;
            public Vector2 offset, offsetRate;
            public float weight;
        }

        /// <summary>Lets go of a held foot: the drawn foot keeps where it was and eases onto the clip's (no jump).</summary>
        public static void ReleaseLock(ref FootLock l, Vector3 animated)
        {
            if (!l.held) return;
            l.held = false;
            l.offset = new Vector2(l.at.x - animated.x, l.at.z - animated.z);
            l.offsetRate = Vector2.zero;
        }

        /// <summary>
        /// One frame of a foot's lock. The clip says whether the foot is down; the lock takes the spot it lands on and holds it,
        /// letting go when the clip lifts the foot or when holding it would put it more than <see cref="LockReleaseDistance"/>
        /// from where the clip has it (then not again until the next plant). Returns where the foot goes on the ground (x, z).
        /// </summary>
        public static Vector3 StepLock(ref FootLock l, bool planted, Vector3 animated, float dt)
        {
            if (!planted) { ReleaseLock(ref l, animated); l.spent = false; }
            else if (!l.held && !l.spent)
            {
                // Held from where the drawn foot is now (the clip's, plus whatever a last release still carries): no jump.
                l.held = true; l.at = new Vector3(animated.x + l.offset.x, animated.y, animated.z + l.offset.y);
                l.offset = l.offsetRate = Vector2.zero;
            }
            if (l.held)
            {
                Vector2 off = new Vector2(animated.x - l.at.x, animated.z - l.at.z);
                if (off.magnitude > LockReleaseDistance) { ReleaseLock(ref l, animated); l.spent = true; }
            }
            if (l.held) { l.weight = 1f; return new Vector3(l.at.x, animated.y, l.at.z); }
            // Released: the offset decays with no jump in speed at either end.
            float x = l.offsetRate.x, z = l.offsetRate.y;
            l.offset = new Vector2(FollowHeight(l.offset.x, 0f, ref x, LockReleaseSeconds, dt), FollowHeight(l.offset.y, 0f, ref z, LockReleaseSeconds, dt));
            l.offsetRate = new Vector2(x, z);
            if (l.offset.sqrMagnitude < 1e-8f) { l.offset = l.offsetRate = Vector2.zero; }
            l.weight = Mathf.Clamp01(l.offset.magnitude / LockReleaseDistance);
            return new Vector3(animated.x + l.offset.x, animated.y, animated.z + l.offset.y);
        }
    }
}
