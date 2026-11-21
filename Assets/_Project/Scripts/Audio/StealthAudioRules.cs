using ProjectHollywood.Networking;
using UnityEngine;

namespace ProjectHollywood.Audio
{
    public readonly struct StealthStepProfile
    {
        public readonly float Stride, Range, Gain;
        public StealthStepProfile(float stride, float range, float gain)
        { Stride = stride; Range = range; Gain = gain; }
    }

    /// <summary>Local sound balance; never modifies movement, health or network state.</summary>
    public static class StealthAudioRules
    {
        /// <summary>Footsteps in time with the feet: characters this close (metres) and in view, a step owed this soon (seconds).</summary>
        public const float FootfallSyncRange = 20f, FootfallSyncLead = .12f;
        public const float HeartbeatRadius = 22f;
        // Inside this, the guest feels it rather than hears it: through walls, with a red pulse at the screen's edge and a
        // rumble on each beat, so they know to freeze, hide or slip past even when they can't see him.
        public const float FeltRadius = 15f, FeltThreatFloor = .55f, FeltPulseSeconds = .22f;
        public const float MinimumStepInterval = .20f;
        // Diddy's ears. He hunts by sound, and on a real speaker the guests' steps were too easy to lose, so what a human
        // Diddy hears of everyone else's footsteps reaches 30% further, plays 20% louder and is muffled less by walls.
        // Presentation only (the director applies it to the local hunter); StepProfile, and so the bots' hearing, is untouched.
        public const float HunterEarsRange = 1.3f, HunterEarsGain = 1.2f, MuffledGain = .28f, HunterEarsMuffledGain = .4f;

        public static StealthStepProfile StepProfile(PlayerRole role, bool crouching, bool sprinting, bool cloaked)
        {
            if (crouching) return new StealthStepProfile(.95f, 3.5f, .14f);
            bool hunter = role == PlayerRole.Hunter;
            var profile = hunter
                ? (sprinting ? new StealthStepProfile(1.8f, 20f, .95f) : new StealthStepProfile(1.2f, 12f, .65f))
                : (sprinting ? new StealthStepProfile(1.85f, 19f, .90f) : new StealthStepProfile(1.65f, 14f, .65f));
            return hunter && cloaked ? new StealthStepProfile(profile.Stride, profile.Range * .65f, profile.Gain * .35f) : profile;
        }

        /// <summary>A step as the listener hears it: the hunter's ears carry it further and louder.</summary>
        public static StealthStepProfile HeardBy(StealthStepProfile step, bool listenerIsHunter) =>
            listenerIsHunter ? new StealthStepProfile(step.Stride, step.Range * HunterEarsRange, step.Gain * HunterEarsGain) : step;

        /// <summary>How much of a step gets through when a wall is in the way.</summary>
        public static float WallGain(bool listenerIsHunter) => listenerIsHunter ? HunterEarsMuffledGain : MuffledGain;

        public static float HeartbeatThreat(float distance, bool unobstructed)
        {
            if (float.IsNaN(distance) || float.IsInfinity(distance) || distance < 0 || distance >= HeartbeatRadius) return 0f;
            float proximity = 1f - Mathf.InverseLerp(3f, HeartbeatRadius, distance);
            return Mathf.SmoothStep(0f, 1f, proximity) * (unobstructed ? 1f : .35f);
        }

        public static float HeartbeatInterval(float threat) => Mathf.Lerp(1.15f, .46f, Mathf.Clamp01(threat));

        public static float NervesHeartbeatInterval(float nerves) => Mathf.Lerp(4.5f, 2.5f, Mathf.InverseLerp(.2f, .4f, nerves));
    }

    /// <summary>Distance cadence rejects spawn, warp, airborne and frame-hitch sound bursts.</summary>
    public sealed class StealthStepCadence
    {
        private Vector3 _position, _motionAnchor;
        private double _sampleTime, _lastMotionTime, _lastStep;
        private float _travel;
        private bool _initialized;

        public void Reset(Vector3 position, double now)
        {
            _position = _motionAnchor = position; _sampleTime = _lastMotionTime = now; _lastStep = now; _travel = 0f;
            _initialized = IsFinite(position) && !double.IsNaN(now) && !double.IsInfinity(now);
        }

        public bool Sample(Vector3 position, double now, bool active, bool grounded, float stride)
        {
            if (!IsFinite(position) || double.IsNaN(now) || double.IsInfinity(now))
            { _initialized = false; _travel = 0; return false; }
            if (!_initialized) { Reset(position, now); return false; }
            double elapsed = now - _sampleTime;
            Vector3 frameDelta = position - _position;
            Vector3 delta = position - _motionAnchor;
            _position = position; _sampleTime = now;
            float horizontal = new Vector2(delta.x, delta.z).magnitude;
            if (!active || !grounded || elapsed <= 0 || elapsed > .30 ||
                new Vector2(frameDelta.x, frameDelta.z).magnitude > 1.5f || Mathf.Abs(frameDelta.y) > 2f)
            { Reset(position, now); return false; }
            // Keep an anchor until net motion leaves a 2cm dead zone. Slow movement
            // accumulates independently of render rate; bounded stationary jitter does not.
            if (horizontal < .02f) return false;
            // Server positions can arrive less often than render frames. Measure horizontal travel
            // against the previous movement sample while rejecting sudden warps on either axis.
            float maxTravel = Mathf.Min(1.5f, Mathf.Max(.5f, (float)(now - _lastMotionTime) * 10f));
            _lastMotionTime = now; _motionAnchor = position;
            if (horizontal > maxTravel || Mathf.Abs(delta.y) > 2f) { Reset(position, now); return false; }
            float stepStride = Mathf.Max(.5f, stride);
            _travel = Mathf.Min(_travel + horizontal, stepStride * 1.5f);
            if (_travel < stepStride || now - _lastStep < StealthAudioRules.MinimumStepInterval) return false;
            _travel -= stepStride; _lastStep = now;
            return true;
        }

        /// <summary>
        /// A foot was seen to land: take the step now if the distance would owe it within <paramref name="lead"/> metres, so
        /// the sound comes with the foot (locomotion plan phase 7). The stride it takes is then not owed again, so the number
        /// of steps over a distance stays the same; otherwise the distance fires the step as it always did.
        /// </summary>
        public bool TakeEarly(double now, float stride, float lead)
        {
            if (!_initialized || lead < 0f) return false;
            float stepStride = Mathf.Max(.5f, stride);
            if (_travel + lead < stepStride || now - _lastStep < StealthAudioRules.MinimumStepInterval) return false;
            _travel = Mathf.Max(0f, _travel - stepStride); _lastStep = now;
            return true;
        }

        private static bool IsFinite(Vector3 value) =>
            !float.IsNaN(value.x) && !float.IsInfinity(value.x) &&
            !float.IsNaN(value.y) && !float.IsInfinity(value.y) &&
            !float.IsNaN(value.z) && !float.IsInfinity(value.z);
    }
}
