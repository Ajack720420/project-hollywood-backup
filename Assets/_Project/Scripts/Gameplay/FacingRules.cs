using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// Which way the drawn body faces (locomotion plan phase 2, 3.2). Two stances: <b>travel</b>, the body faces where it is
    /// going and plays the forward gait while the chest and head turn toward the look; <b>strafe</b>, the body faces the look
    /// and plays the eight-way set. One number decides it: how far the body may turn from the look direction. Standing, the
    /// body keeps its facing while the look moves, and turns back to the look once it is more than
    /// <see cref="StandingRealignBeyond"/> off, or shortly after a stop. Presentation only: the capsule's yaw, every hit check
    /// and every swing are the look's. Pure, so every peer works it out the same way from replicated values.
    /// </summary>
    public static class FacingRules
    {
        /// <summary>How far the body may turn from the look: a guest any way, Diddy never showing his back to where he can hit,
        /// anyone with the flashlight on a quarter turn.</summary>
        public const float GuestMaxTurn = 180f, DiddyMaxTurn = 120f, FlashlightMaxTurn = 90f;
        /// <summary>Strafe starts past the limit and ends this far inside it, so a direction on the limit does not flicker.</summary>
        public const float Hysteresis = 20f;
        /// <summary>Standing, the body follows the look only once it is this far off (then turns all the way back).</summary>
        public const float StandingRealignBeyond = 70f;
        /// <summary>After a stop with the body turned away from the look, it turns back this long after.</summary>
        public const float RealignAfterStop = .45f;
        /// <summary>A stop that leaves the body this close to the look counts as already square.</summary>
        public const float SquareEnough = 8f;
        /// <summary>A turn back to the look ends this close to it. Chasing a look that keeps moving to the last degree never ended,
        /// and the body followed the look like a turntable (the gym's look-around).</summary>
        public const float RealignDone = 3f;
        /// <summary>Slower than this the travel direction is not trusted (feet shuffle; the speed reading wobbles).</summary>
        public const float MinTravelSpeed = .6f;
        /// <summary>Most degrees a second the body turns: walking, running, sprinting, and standing (turning on the spot).</summary>
        public const float WalkTurnRate = 720f, RunTurnRate = 540f, SprintTurnRate = 360f, StandingTurnRate = 330f;
        /// <summary>The body's turn follows its target through a critically damped spring with this smoothing time.</summary>
        public const float TurnSmoothSeconds = .09f;

        /// <summary>How far the body may turn from the look now. Squaring up (aiming, locked on, attacking, pushing a cart) is 0.</summary>
        public static float MaxTurn(bool hunter, bool squareUp, bool flashlight)
        {
            if (squareUp) return 0f;
            float limit = hunter ? DiddyMaxTurn : GuestMaxTurn;
            return flashlight ? Mathf.Min(limit, FlashlightMaxTurn) : limit;
        }

        /// <summary>Whether the body faces the look while moving, given how far (0-180) the travel is from the look.</summary>
        public static bool Strafe(float travelOffDegrees, float maxTurn, bool wasStrafing)
        {
            if (maxTurn <= 0f) return true;
            if (maxTurn >= 180f) return false;
            return travelOffDegrees > (wasStrafing ? maxTurn - Hysteresis : maxTurn);
        }

        /// <summary>Most degrees a second the body turns while moving at this speed (m/s).</summary>
        public static float TurnRate(float speed)
        {
            if (speed <= 2.3f) return WalkTurnRate;
            if (speed <= 4.3f) return Mathf.Lerp(WalkTurnRate, RunTurnRate, (speed - 2.3f) / 2f);
            return Mathf.Lerp(RunTurnRate, SprintTurnRate, Mathf.Clamp01((speed - 4.3f) / 1.7f));
        }

        /// <summary>
        /// One step of a critically damped spring on an angle (degrees) toward a target the shortest way round, its speed held
        /// near <paramref name="maxRate"/> (Unity's SmoothDamp, written out so it is pure and stable for any dt).
        /// </summary>
        public static float TurnToward(float current, float target, ref float velocity, float smoothSeconds, float maxRate, float dt)
        {
            if (dt <= 0f) return current;
            target = current + Mathf.DeltaAngle(current, target);
            smoothSeconds = Mathf.Max(.0001f, smoothSeconds);
            float omega = 2f / smoothSeconds, x = omega * dt;
            float decay = 1f / (1f + x + .48f * x * x + .235f * x * x * x);
            float goal = target, change = Mathf.Clamp(current - target, -maxRate * smoothSeconds, maxRate * smoothSeconds);
            target = current - change;
            float temp = (velocity + omega * change) * dt;
            velocity = (velocity - omega * temp) * decay;
            float next = target + (change + temp) * decay;
            // Never past the target.
            if (goal - current > 0f == next > goal) { next = goal; velocity = 0f; }
            return next;
        }

        /// <summary>The facing state one character carries, per peer.</summary>
        public struct State
        {
            public float bodyYaw, yawVelocity, still;
            public bool strafing, realigning, square, started;
        }

        /// <summary>
        /// One frame of the drawn body's facing. Look and travel are world yaws (degrees). Moving below
        /// <see cref="MinTravelSpeed"/> counts as standing.
        /// </summary>
        public static void Step(ref State s, float lookYaw, bool moving, float travelYaw, float speed, float maxTurn, float dt)
        {
            if (!s.started) { s.bodyYaw = lookYaw; s.yawVelocity = 0f; s.started = true; s.square = true; }
            if (moving && speed >= MinTravelSpeed)
            {
                s.still = 0f; s.realigning = false; s.square = false;
                float travelOff = Mathf.DeltaAngle(lookYaw, travelYaw);
                s.strafing = Strafe(Mathf.Abs(travelOff), maxTurn, s.strafing);
                float target = s.strafing ? lookYaw : travelYaw;
                s.bodyYaw = Mathf.Repeat(TurnToward(s.bodyYaw, target, ref s.yawVelocity, TurnSmoothSeconds, TurnRate(speed), dt), 360f);
                return;
            }
            s.still += dt;
            float off = Mathf.Abs(Mathf.DeltaAngle(lookYaw, s.bodyYaw));
            if (!s.realigning)
            {
                // Squared up (aiming), at once. Otherwise the body holds a moment after a stop (it settles where it ran), then
                // turns back if it is turned away; after that it follows the look only once the look is far off.
                if (maxTurn <= 0f && off > .5f) s.realigning = true;
                else if (s.still >= RealignAfterStop)
                {
                    if (off > StandingRealignBeyond || (!s.square && off > SquareEnough)) s.realigning = true;
                    else s.square = true;
                }
            }
            if (s.realigning)
            {
                s.bodyYaw = Mathf.Repeat(TurnToward(s.bodyYaw, lookYaw, ref s.yawVelocity, TurnSmoothSeconds * 1.6f, StandingTurnRate, dt), 360f);
                if (Mathf.Abs(Mathf.DeltaAngle(lookYaw, s.bodyYaw)) < RealignDone) { s.realigning = false; s.square = true; s.yawVelocity = 0f; }
            }
            else s.yawVelocity = 0f;
        }

        /// <summary>Turns smaller than this on the spot stay a smooth turn; bigger ones step (a turn clip, phase 4).</summary>
        public const float StepTurnFrom = 25f;

        /// <summary>
        /// Plans a stepping turn on the spot (locomotion plan phase 4): the 45 degree clip up to 67 degrees, the 90 degree clip
        /// beyond, its turn scaled to the exact angle (the feet step a little longer or shorter). False when the angle is too small,
        /// the clip turns the other way or would have to be scaled past [0.5, 2.2].
        /// </summary>
        public static bool PlanStepTurn(float angle, float turn45, float turn90, out bool use90, out float scale)
        {
            use90 = Mathf.Abs(angle) > 67f || Mathf.Abs(turn45) < 1f; scale = 0f;
            float clipTurn = use90 ? turn90 : turn45;
            if (Mathf.Abs(angle) < StepTurnFrom || Mathf.Abs(clipTurn) < 10f || Mathf.Sign(clipTurn) != Mathf.Sign(angle)) return false;
            scale = angle / clipTurn;
            return scale >= .5f && scale <= 2.2f;
        }

        /// <summary>
        /// How out of breath a character is (0-1): rises while running (fast at a sprint), fades over about eight seconds
        /// standing or walking. Every peer works it out from the observed speed.
        /// </summary>
        public static float Exertion(float exertion, float speed, float dt) =>
            Mathf.Clamp01(exertion + dt * (speed > 4.3f ? .22f : speed > 2.3f ? .06f : -.125f));

        /// <summary>
        /// Which shoulder the head looks back over when the look is behind the body: the side it was on while the look was
        /// within <paramref name="keepInside"/> degrees (about the head's reach), kept while the look stays behind, so it does not
        /// flip from one shoulder to the other as the look passes straight behind. Returns the angle to aim at (degrees, + to the
        /// right), on that side.
        /// </summary>
        public static float ShoulderSide(float off, ref int side, float keepInside = 110f)
        {
            if (Mathf.Abs(off) <= keepInside || side == 0) { side = off >= 0f ? 1 : -1; return off; }
            int now = off >= 0f ? 1 : -1;
            return now == side ? off : off + 360f * side;
        }
    }
}
