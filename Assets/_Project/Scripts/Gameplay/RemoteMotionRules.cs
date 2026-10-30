using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>What a remote player's smoothing remembers between frames.</summary>
    public struct RemoteTrack
    {
        public Vector3 seen, velocity;
        public float seenAt;
        public bool started;
    }

    /// <summary>
    /// Smooth motion for other players. Their position arrives in network steps (about 30 a second, later and lumpier on a
    /// phone or over Relay); chasing each step directly makes the speed, and with it the walk and run clips, pulse. This
    /// measures the speed from the steps and keeps the body gliding at it, nudged toward the latest step, so legs and
    /// distance travelled match at any frame rate.
    /// </summary>
    public static class RemoteMotionRules
    {
        public const float SnapDistance = 3f, MaxSpeed = 14f, LookAhead = .1f, StaleSeconds = .3f, Pull = 9f;

        /// <summary>Where the body goes this frame.</summary>
        public static Vector3 Step(ref RemoteTrack track, Vector3 current, Vector3 synced, float now, float deltaTime)
        {
            if (!track.started || (synced - current).sqrMagnitude > SnapDistance * SnapDistance)
            {
                track = new RemoteTrack { seen = synced, seenAt = now, started = true };
                return synced;
            }
            if ((synced - track.seen).sqrMagnitude > 1e-6f)
            {
                float gap = now - track.seenAt;
                if (gap > .001f)
                {
                    Vector3 measured = (synced - track.seen) / gap;
                    if (measured.magnitude > MaxSpeed) measured = Vector3.zero;
                    track.velocity = Vector3.Lerp(track.velocity, measured, .5f);
                }
                track.seen = synced; track.seenAt = now;
            }
            else if (now - track.seenAt > StaleSeconds) track.velocity = Vector3.zero;
            Vector3 target = synced + track.velocity * Mathf.Min(now - track.seenAt, LookAhead);
            Vector3 glide = current + track.velocity * deltaTime;
            return Vector3.Lerp(glide, target, 1f - Mathf.Exp(-Pull * deltaTime));
        }
    }
}
