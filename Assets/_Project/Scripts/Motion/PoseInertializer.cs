using UnityEngine;

namespace ProjectHollywood.Motion
{
    /// <summary>
    /// Inertialization for one rig's base pose: local bone rotations plus the pelvis position (David Bollo, "Inertialization:
    /// High-Performance Animation Transitions in Gears of War", GDC 2018, in the critically damped spring form Daniel Holden
    /// describes). When the target pose jumps (a new clip, or a clip started again), the gap between where the shown pose
    /// would have been this frame and the new target is captured for every bone, with how fast it was opening, and a spring
    /// closes it. A cross-fade needs both clips playing and pops when a third one is asked for mid-fade; here a switch that
    /// lands in the middle of another starts from what is on screen, so the run of switches a player makes setting off
    /// (idle, walk, run, sprint inside a few frames) cannot pop.
    /// Plain arithmetic on arrays: it never touches a transform and allocates nothing after it is built.
    /// </summary>
    public sealed class PoseInertializer
    {
        /// <summary>Half-life of a transition as a share of the cross-fade time it replaces (0.18 s fade -> 0.072 s).</summary>
        public const float HalfLifePerFade = .4f;
        /// <summary>Fastest a bone is believed to turn (radians a second); a faster estimate is noise from a broken history.</summary>
        public const float MaxTurnSpeed = 40f;
        /// <summary>Fastest the pelvis is believed to move inside the rig (metres a second).</summary>
        public const float MaxPelvisSpeed = 6f;
        /// <summary>Below these the gap counts as closed (radians, radians a second).</summary>
        private const float RestGap = 1e-4f, RestSpeed = 1e-3f;

        // Gaps as scaled angle-axis vectors (radians), and their speeds (radians a second).
        private readonly Vector3[] _gap, _gapSpeed;
        private Vector3 _pelvisGap, _pelvisGapSpeed;
        // The last two poses handed out, and the seconds between them.
        private readonly Quaternion[] _shown, _shownBefore;
        private Vector3 _shownPelvis, _shownPelvisBefore;
        private float _shownDt;
        private int _history;
        private float _halfLife = .072f;
        private bool _active, _fresh;

        public PoseInertializer(int bones)
        {
            _gap = new Vector3[bones]; _gapSpeed = new Vector3[bones];
            _shown = new Quaternion[bones]; _shownBefore = new Quaternion[bones];
        }

        public int Bones => _gap.Length;
        /// <summary>True while a gap is still being closed.</summary>
        public bool Active => _active;
        /// <summary>Two poses in a row have been handed out, so a transition can start from what is on screen.</summary>
        public bool HasHistory => _history >= 2;
        /// <summary>The half-life of the transition in progress (seconds).</summary>
        public float HalfLife => _halfLife;

        /// <summary>The largest bone gap still open (degrees), for tests and diagnostics.</summary>
        public float LargestGapDegrees()
        {
            if (!_active) return 0f;
            float largest = 0f;
            for (int i = 0; i < _gap.Length; i++) largest = Mathf.Max(largest, Length(_gap[i]));
            return largest * Mathf.Rad2Deg;
        }

        /// <summary>The pelvis gap still open (metres).</summary>
        public float PelvisGap => _active ? Length(_pelvisGap) : 0f;

        /// <summary>Forget what was shown: the next pose appears as it is (a new rig, a pose nobody saw, a teleport).</summary>
        public void Reset()
        {
            _history = 0; _active = false; _fresh = false;
            for (int i = 0; i < _gap.Length; i++) { _gap[i] = Vector3.zero; _gapSpeed[i] = Vector3.zero; }
            _pelvisGap = _pelvisGapSpeed = Vector3.zero;
        }

        /// <summary>
        /// The target is about to jump. <paramref name="target"/> is the new target as it stands this frame and
        /// <paramref name="targetBefore"/> the same target <paramref name="dt"/> earlier (for its speed). The gap is measured
        /// from where the shown pose would be this frame if it kept the speed it had. Call before <see cref="Apply"/>.
        /// Without a history (nothing recorded in the last two frames) it does nothing and the new pose appears as it is.
        /// </summary>
        public void Begin(Quaternion[] target, Vector3 targetPelvis, Quaternion[] targetBefore, Vector3 targetPelvisBefore, float dt, float halfLife)
        {
            if (_history < 2) { _active = false; return; }
            float stepDt = Mathf.Max(1e-4f, dt), shownDt = Mathf.Max(1e-4f, _shownDt);
            _halfLife = Mathf.Max(.01f, halfLife);
            for (int i = 0; i < _gap.Length; i++)
            {
                Vector3 speed = ClampLength(Log(Mul(_shown[i], Conj(_shownBefore[i]))) / shownDt, MaxTurnSpeed);
                Quaternion source = Mul(Exp(speed * stepDt), _shown[i]);
                Vector3 targetSpeed = ClampLength(Log(Mul(target[i], Conj(targetBefore[i]))) / stepDt, MaxTurnSpeed);
                _gap[i] = Log(Mul(source, Conj(target[i])));
                _gapSpeed[i] = speed - targetSpeed;
            }
            Vector3 pelvisSpeed = ClampLength((_shownPelvis - _shownPelvisBefore) / shownDt, MaxPelvisSpeed);
            _pelvisGap = _shownPelvis + pelvisSpeed * stepDt - targetPelvis;
            _pelvisGapSpeed = pelvisSpeed - ClampLength((targetPelvis - targetPelvisBefore) / stepDt, MaxPelvisSpeed);
            _active = true; _fresh = true;
        }

        /// <summary>
        /// Lays what is left of the gap onto this frame's target pose, in place. Returns false (and leaves the pose alone)
        /// when no gap is open. Call at most once a frame, with the frame's seconds, then <see cref="Record"/> what is shown.
        /// </summary>
        public bool Apply(Quaternion[] pose, ref Vector3 pelvis, float dt)
        {
            if (!_active) return false;
            // The frame a gap is captured shows it whole: that is the continuation of what was on screen.
            if (!_fresh) Step(dt);
            _fresh = false;
            bool open = false;
            for (int i = 0; i < _gap.Length; i++)
            {
                Vector3 gap = _gap[i];
                if (Dot(gap, gap) > RestGap * RestGap || Dot(_gapSpeed[i], _gapSpeed[i]) > RestSpeed * RestSpeed) open = true;
                pose[i] = Mul(Exp(gap), pose[i]);
            }
            pelvis += _pelvisGap;
            if (Dot(_pelvisGap, _pelvisGap) > 1e-8f || Dot(_pelvisGapSpeed, _pelvisGapSpeed) > 1e-6f) open = true;
            _active = open;
            return true;
        }

        /// <summary>Remembers the pose that was shown this frame (after <see cref="Apply"/>), and the frame's seconds.</summary>
        public void Record(Quaternion[] shown, Vector3 pelvis, float dt)
        {
            for (int i = 0; i < _gap.Length; i++) { _shownBefore[i] = _shown[i]; _shown[i] = shown[i]; }
            _shownPelvisBefore = _shownPelvis; _shownPelvis = pelvis;
            _shownDt = dt;
            if (_history < 2) _history++;
        }

        // Every gap decays toward nothing by a critically damped spring, keeping its speed continuous.
        private void Step(float dt)
        {
            float y = HalfLifeToDamping(_halfLife) * .5f, e = Mathf.Exp(-y * dt);
            for (int i = 0; i < _gap.Length; i++) Decay(ref _gap[i], ref _gapSpeed[i], y, e, dt);
            Decay(ref _pelvisGap, ref _pelvisGapSpeed, y, e, dt);
        }

        /// <summary>The spring's damping for a half-life (seconds).</summary>
        public static float HalfLifeToDamping(float halfLife) => 4f * .69314718f / (halfLife + 1e-5f);

        /// <summary>One exact step of a critically damped spring with its rest at zero (y = damping / 2, e = exp(-y dt)).</summary>
        public static void Decay(ref Vector3 x, ref Vector3 v, float y, float e, float dt)
        {
            Vector3 j1 = v + x * y;
            x = (x + j1 * dt) * e;
            v = (v - j1 * (y * dt)) * e;
        }

        // ---------------------------------------------------------------- rotation helpers (unit quaternions)
        public static Quaternion Mul(Quaternion a, Quaternion b) => a * b;
        public static Quaternion Conj(Quaternion q) => new Quaternion(-q.x, -q.y, -q.z, q.w);

        /// <summary>The rotation as a scaled angle-axis vector (radians), the short way round.</summary>
        public static Vector3 Log(Quaternion q)
        {
            if (q.w < 0f) { q.x = -q.x; q.y = -q.y; q.z = -q.z; q.w = -q.w; }
            float s = Mathf.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z);
            if (s < 1e-6f) return new Vector3(q.x, q.y, q.z) * 2f;
            float angle = 2f * Mathf.Atan2(s, q.w);
            return new Vector3(q.x, q.y, q.z) * (angle / s);
        }

        /// <summary>The rotation for a scaled angle-axis vector (radians).</summary>
        public static Quaternion Exp(Vector3 v)
        {
            float angle = Length(v);
            if (angle < 1e-6f)
            {
                var small = new Quaternion(v.x * .5f, v.y * .5f, v.z * .5f, 1f);
                float n = Mathf.Sqrt(small.x * small.x + small.y * small.y + small.z * small.z + 1f);
                return new Quaternion(small.x / n, small.y / n, small.z / n, 1f / n);
            }
            float half = angle * .5f, k = Mathf.Sin(half) / angle;
            return new Quaternion(v.x * k, v.y * k, v.z * k, Mathf.Cos(half));
        }

        private static float Dot(Vector3 a, Vector3 b) => a.x * b.x + a.y * b.y + a.z * b.z;
        private static float Length(Vector3 v) => Mathf.Sqrt(Dot(v, v));
        private static Vector3 ClampLength(Vector3 v, float max)
        {
            float length = Length(v);
            return length > max ? v * (max / length) : v;
        }
    }
}
