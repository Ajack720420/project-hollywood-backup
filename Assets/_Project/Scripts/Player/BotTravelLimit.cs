using UnityEngine;

namespace ProjectHollywood.Player
{
    /// <summary>
    /// Bots choose their steering once per rendered frame, but the server applies it on every physics step until the next
    /// one. On a slow frame (up to Time.maximumDeltaTime, sixteen 50 Hz steps) a single input carried a bot metres past the
    /// corner it aimed at and the ground its look-ahead had checked. A bot input therefore says how far it may take the bot
    /// horizontally; once that is spent the bot stands until its next decision.
    /// </summary>
    public static class BotTravelLimit
    {
        public const float Unlimited = float.PositiveInfinity;

        /// <summary>A travel allowance from a caller: never negative, and a NaN means stop rather than run unchecked.</summary>
        public static float Sanitize(float travel) => float.IsNaN(travel) || travel < 0 ? 0 : travel;

        /// <summary>
        /// The velocity for one physics step of <paramref name="dt"/> seconds that keeps the bot within
        /// <paramref name="remaining"/> metres of horizontal travel, and spends what the step uses. Vertical motion
        /// (gravity, jumps) is never limited.
        /// </summary>
        public static Vector3 Step(Vector3 velocity, float dt, ref float remaining)
        {
            if (float.IsPositiveInfinity(remaining) || dt <= 0) return velocity;
            float distance = new Vector2(velocity.x, velocity.z).magnitude * dt;
            if (distance <= remaining) { remaining -= distance; return velocity; }
            float keep = remaining > 0 ? remaining / distance : 0;
            remaining = 0;
            return new Vector3(velocity.x * keep, velocity.y, velocity.z * keep);
        }
    }
}
