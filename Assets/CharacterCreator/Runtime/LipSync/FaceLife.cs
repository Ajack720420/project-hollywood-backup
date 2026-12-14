using System;
using System.Collections.Generic;
using SlopCreator.Characters;
using UnityEngine;

namespace SlopCreator.LipSync
{
    /// <summary>
    /// Keeps a character's face alive between and during lines: blinks, small glances around the face it looks at, now and then
    /// a look away, a slow head drift, small nods while listening, a mood (a resting expression from <c>SlopEmotions.json</c>),
    /// and <see cref="LookAt(Transform)"/>: the eyes jump to the target (up to <see cref="maxEyeAngle"/>), the head follows on a
    /// spring (60 % of the turn, 40 % of the tilt) and the eyes counter-turn so the gaze stays on the target.
    /// <para>A face layer of the <see cref="LipSyncPlayer"/> on the same object (the only writer of the face): while a line plays
    /// the line's own mouth, blinks and darts take over, the look-at stays. Seeded and frame-rate independent: everything is
    /// a function of the layer clock (fixed 240 Hz steps), so 30 and 60 fps renders give the same face.</para>
    /// <see cref="SlopTalk.Say(string, GameObject, float)"/> adds it to every character that talks.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(LipSyncPlayer))]
    [AddComponentMenu("Slop Creator/Face Life")]
    public class FaceLife : MonoBehaviour, IFaceLayer
    {
        [Tooltip("Seed for blinks and glances (0 = from the GameObject's name, so two people never blink together).")]
        public int seed;

        [Header("Eyes")]
        public bool blinks = true;
        [Range(4f, 40f)] public float blinksPerMinute = 17f;
        [Tooltip("Small glances around the face being looked at, and now and then a look away (while silent).")]
        public bool glances = true;
        [Tooltip("Furthest the eyes turn in the head, degrees (the head does the rest).")]
        [Range(5f, 35f)] public float maxEyeAngle = 25f;

        [Header("Head")]
        [Tooltip("Share of a look's turn that the head makes (the eyes do the rest).")]
        [Range(0f, 1f)] public float headFollowYaw = 0.6f;
        [Tooltip("Share of a look's tilt up or down that the head makes.")]
        [Range(0f, 1f)] public float headFollowPitch = 0.4f;
        [Tooltip("Slow idle drift of the head, degrees.")]
        [Range(0f, 4f)] public float headDrift = 1.2f;
        [Tooltip("Small nods now and then while looking at someone and not talking.")]
        public bool listeningNods = true;

        /// <summary>The mood shown while silent ("" = none).</summary>
        public string Mood => _moodName;
        public float MoodStrength => _moodStrength;
        /// <summary>Looking at something (a transform or a point) rather than straight ahead.</summary>
        public bool HasLookTarget => _lookMode != LookMode.Ahead;

        /// <summary>Degrees of eye turn per unit of eyeLookInLeft, OutLeft, UpLeft, DownLeft, InRight, OutRight, UpRight, DownRight,
        /// measured from this character's eye mesh (30 where it could not be measured).</summary>
        public IReadOnlyList<float> EyeDegrees
        {
            get
            {
                if (_eyeDeg == null) MeasureEyes();
                return _eyeDeg;
            }
        }

        // ------------------------------------------------------------------ constants

        const double Hz = 240.0;
        const float Dt = (float)(1.0 / Hz);
        const long MaxSteps = 240 * 2;             // more than 2 s since the last frame: start over from there
        const float SaccadeThreshold = 0.8f;      // degrees: smaller changes are followed smoothly
        const float PursuitSpeed = 30f;           // degrees per second
        const float HeadOmega = 8f;               // head spring (critically damped), rad/s
        const float FallbackEyeDegrees = 30f;
        internal const float LidFollowDown = 0.35f, WidenUp = 0.15f;   // as tools/lipsync/life_layer.py

        static readonly string[] LookChannels =
        {
            "eyeLookInLeft", "eyeLookOutLeft", "eyeLookUpLeft", "eyeLookDownLeft",
            "eyeLookInRight", "eyeLookOutRight", "eyeLookUpRight", "eyeLookDownRight",
        };

        // ------------------------------------------------------------------ state

        enum LookMode { Ahead, Point, Target }

        struct Rng
        {
            uint _s;
            public Rng(int seed, uint stream) { _s = (uint)seed * 0x9E3779B9u ^ (stream * 0x85EBCA6Bu) ^ 0x6A09E667u; if (_s == 0) _s = 1; Next(); }

            public float Next()
            {
                _s ^= _s << 13;
                _s ^= _s >> 17;
                _s ^= _s << 5;
                return (_s >> 8) * (1f / 16777216f);
            }

            public float Range(float a, float b) => a + (b - a) * Next();
            public float Sign() => Next() < 0.5f ? -1f : 1f;
        }

        struct Blink
        {
            public double t;
            public float close, hold, open, strength;
            public double End => t + close + hold + open;
        }

        struct Glance
        {
            public double t;
            public Vector2 offset;   // degrees: x yaw + right, y pitch + up
            public bool away;
        }

        struct Nod
        {
            public double t;
            public float length, degrees;
        }

        LipSyncPlayer _player;
        bool _started;
        double _t0, _lastTime;
        long _steps;
        int _seed;

        Rng _blinkRng, _glanceRng, _nodRng;
        readonly List<Blink> _blinks = new List<Blink>();
        readonly List<Glance> _glances = new List<Glance>();
        readonly List<Nod> _nods = new List<Nod>();
        double _blinkCursor, _glanceCursor, _nodCursor;
        readonly Vector3[] _driftFreq = new Vector3[3], _driftPhase = new Vector3[3];

        Vector2 _gaze, _sacFrom, _sacTo;           // root-frame gaze, degrees (x yaw + right, y pitch + up)
        double _sacStart;
        float _sacLength;
        bool _inSaccade;
        float _headYaw, _headYawV, _headPitch, _headPitchV;   // the look-at's head turn (pitch + = nod down)

        LookMode _lookMode;
        Transform _target, _targetEyeL, _targetEyeR, _targetHead, _targetRoot;
        Vector3 _point;
        Transform _eyeL, _eyeR;
        float[] _eyeDeg;

        string _moodName = "";
        float _moodStrength;
        double _moodSince = double.NegativeInfinity;
        const float MoodFade = 0.5f;
        readonly Dictionary<string, float> _moodFrom = new Dictionary<string, float>(), _moodTo = new Dictionary<string, float>();
        readonly Dictionary<string, float> _moodNow = new Dictionary<string, float>();   // SetMood's sample of the blend
        readonly List<string> _moodKeys = new List<string>();
        Vector3 _moodHeadFrom, _moodHeadTo;

        struct LookDir
        {
            public Vector2 base_, left, right;   // degrees in the root frame (yaw + right, pitch + up); left/right per eye
        }

        // ------------------------------------------------------------------ lifecycle

        void OnEnable()
        {
            if (!_player && !TryGetComponent(out _player)) return;
            _player.AddLayer(this);
        }

        void OnDisable()
        {
            if (_player) _player.RemoveLayer(this);
        }

        // ------------------------------------------------------------------ API

        /// <summary>Look at a transform: a character (its eyes), or any object (its position). Null = straight ahead.</summary>
        public void LookAt(Transform target)
        {
            if (!target)
            {
                LookAhead();
                return;
            }
            _target = target;
            _targetEyeL = _targetEyeR = _targetHead = null;
            _targetRoot = target;
            var anim = target.GetComponentInChildren<Animator>();
            if (!anim) anim = target.GetComponentInParent<Animator>();
            if (anim)
            {
                _targetRoot = anim.transform;
                if (anim.avatar && anim.isHuman)
                {
                    _targetEyeL = anim.GetBoneTransform(HumanBodyBones.LeftEye);
                    _targetEyeR = anim.GetBoneTransform(HumanBodyBones.RightEye);
                    _targetHead = anim.GetBoneTransform(HumanBodyBones.Head);
                }
                if (!_targetHead) _targetHead = FindDeep(anim.transform, "Head");
            }
            else if (target.GetComponentInChildren<CharacterBlendshapes>()) _targetHead = FindDeep(target, "Head");
            _lookMode = LookMode.Target;
        }

        /// <summary>Look at a point in the world.</summary>
        public void LookAt(Vector3 worldPoint)
        {
            _target = null;
            _point = worldPoint;
            _lookMode = LookMode.Point;
        }

        /// <summary>Look straight ahead again.</summary>
        public void LookAhead()
        {
            _target = null;
            _lookMode = LookMode.Ahead;
        }

        /// <summary>Show a mood while not talking (the line's own emotion takes over while talking): happy, sad, angry, surprised,
        /// scared, disgusted, confused, excited, smug, neutral... (<see cref="Emotions"/>). Fades over 0.5 s; "" or neutral = none.</summary>
        public void SetMood(string emotion, float strength = 1f)
        {
            // what shows now becomes the start of the fade (sampled before _moodFrom is cleared: a fade cut short starts where it was)
            float w = MoodWeight(_lastTime);
            _moodNow.Clear();
            foreach (var k in AllMoodKeys()) _moodNow[k] = MoodValue(k, w);
            _moodFrom.Clear();
            foreach (var kv in _moodNow) _moodFrom[kv.Key] = kv.Value;
            _moodHeadFrom = Vector3.Lerp(_moodHeadFrom, _moodHeadTo, w);
            _moodTo.Clear();
            _moodHeadTo = Vector3.zero;
            _moodName = emotion ?? "";
            _moodStrength = Mathf.Clamp(strength, 0f, 2f);
            var def = EmotionTable.Get(_moodName);
            if (def != null)
            {
                foreach (var list in new[] { def.upper, def.rest })
                    if (list != null)
                        foreach (var nv in list)
                            if (nv != null && !string.IsNullOrEmpty(nv.name))
                                _moodTo[nv.name] = (_moodTo.TryGetValue(nv.name, out var v) ? v : 0f) + nv.value * _moodStrength;
                _moodHeadTo = new Vector3(def.headPitch, def.headYaw, def.headRoll) * _moodStrength;
            }
            else if (!string.IsNullOrEmpty(_moodName) && _moodName != "neutral")
                Debug.LogWarning($"[FaceLife] unknown mood '{_moodName}' (known: {string.Join(", ", EmotionTable.Names)})", this);
            _moodSince = _started ? _lastTime : double.NegativeInfinity;
            _moodKeys.Clear();
            foreach (var k in AllMoodKeys()) _moodKeys.Add(k);
        }

        /// <summary>Every mood SetMood knows (from Resources/SlopEmotions.json).</summary>
        public static IReadOnlyList<string> Emotions => EmotionTable.Names;

        // ------------------------------------------------------------------ the layer

        public void Evaluate(FaceFrame frame)
        {
            if (!_player) TryGetComponent(out _player);
            if (_eyeDeg == null) MeasureEyes();
            double t = frame.time;
            if (!_started || t < _lastTime - 1e-6 || (long)Math.Floor((t - _t0) * Hz + 1e-7) - _steps > MaxSteps) Restart(t, frame);
            var look = LookDirection(frame.root);
            long target = (long)Math.Floor((t - _t0) * Hz + 1e-7);
            float w = frame.lineWeight;
            while (_steps < target)
            {
                _steps++;
                StepOnce(_t0 + _steps / Hz, look, w);
            }
            _lastTime = t;
            Output(frame, t, look);
        }

        void Restart(double t, FaceFrame frame)
        {
            _started = true;
            _t0 = t;
            _lastTime = t;
            _steps = 0;
            _seed = seed != 0 ? seed : StableHash(gameObject.name);
            _blinkRng = new Rng(_seed, 1);
            _glanceRng = new Rng(_seed, 2);
            _nodRng = new Rng(_seed, 3);
            var driftRng = new Rng(_seed, 4);
            for (int i = 0; i < 3; i++)
            {
                _driftFreq[i] = new Vector3(driftRng.Range(0.05f, 0.31f), driftRng.Range(0.05f, 0.31f), driftRng.Range(0.05f, 0.31f));
                _driftPhase[i] = new Vector3(driftRng.Range(0f, 6.283f), driftRng.Range(0f, 6.283f), driftRng.Range(0f, 6.283f));
            }
            _blinks.Clear();
            _glances.Clear();
            _nods.Clear();
            _blinkCursor = t + _blinkRng.Range(0.3f, 2.5f) - 60f / Mathf.Max(1f, blinksPerMinute) * 0.4f;
            _glanceCursor = t;
            _nodCursor = t + _nodRng.Range(1.5f, 4f);
            var look = LookDirection(frame.root);
            _gaze = _sacTo = look.base_;
            _inSaccade = false;
            _headYaw = Mathf.Clamp(headFollowYaw * look.base_.x, -45f, 45f);
            _headPitch = Mathf.Clamp(-headFollowPitch * look.base_.y, -20f, 20f);
            _headYawV = _headPitchV = 0f;
            if (double.IsNegativeInfinity(_moodSince)) _moodSince = t - MoodFade;   // a mood set before the first frame shows at once
        }

        static int StableHash(string s)
        {
            unchecked
            {
                int h = 23;
                foreach (char c in s ?? "") h = h * 31 + c;
                return h == 0 ? 1 : h;
            }
        }

        // ------------------------------------------------------------------ one fixed step (gaze, head spring)

        void StepOnce(double ts, LookDir look, float lineWeight)
        {
            float quiet = 1f - lineWeight;
            var glance = GlanceAt(ts);
            var offset = glances ? glance.offset * (glance.away ? quiet : 0.4f + 0.6f * quiet) : Vector2.zero;
            var desired = look.base_ + offset;

            if (_inSaccade)
            {
                float u = (float)((ts - _sacStart) / _sacLength);
                if (u >= 1f)
                {
                    _inSaccade = false;
                    _gaze = _sacTo;
                }
                else _gaze = Vector2.LerpUnclamped(_sacFrom, _sacTo, Smooth(u));
                if (_inSaccade && (desired - _sacTo).magnitude > 3f) StartSaccade(ts, desired);   // the target jumped mid-flight
            }
            if (!_inSaccade)
            {
                if ((desired - _gaze).magnitude > SaccadeThreshold) StartSaccade(ts, desired);
                else _gaze = Vector2.MoveTowards(_gaze, desired, PursuitSpeed * Dt);
            }

            float yawT = Mathf.Clamp(headFollowYaw * look.base_.x, -45f, 45f);
            float pitchT = Mathf.Clamp(-headFollowPitch * look.base_.y, -20f, 20f);
            SpringStep(ref _headYaw, ref _headYawV, yawT);
            SpringStep(ref _headPitch, ref _headPitchV, pitchT);
        }

        void StartSaccade(double ts, Vector2 to)
        {
            float amplitude = (to - _gaze).magnitude;
            _sacFrom = _gaze;
            _sacTo = to;
            _sacStart = ts;
            _sacLength = Mathf.Clamp(0.022f + 0.0022f * amplitude, 0.03f, 0.12f);   // main sequence: bigger jumps take longer
            _inSaccade = true;
            if (amplitude > 12f && blinks && _glanceRng.Next() < 0.45f) AddBlink(ts - 0.01, 1f, quietAround: 0.8);
        }

        static void SpringStep(ref float x, ref float v, float target)
        {
            float a = HeadOmega * HeadOmega * (target - x) - 2f * HeadOmega * v;
            v += a * Dt;
            x += v * Dt;
        }

        static float Smooth(float u)
        {
            u = Mathf.Clamp01(u);
            return u * u * (3f - 2f * u);
        }

        // ------------------------------------------------------------------ schedules

        void ExtendBlinks(double until)
        {
            float mean = 60f / Mathf.Max(1f, blinksPerMinute);
            while (_blinkCursor < until + 1.0)
            {
                _blinkCursor += mean * (0.4f + 0.6f * (_blinkRng.Next() + _blinkRng.Next()));
                float strength = _blinkRng.Next() > 0.15f ? 1f : _blinkRng.Range(0.75f, 0.9f);
                var b = AddBlink(_blinkCursor, strength, 0.0);
                if (_blinkRng.Next() < 0.08f)
                {
                    AddBlink(b.End + 0.06, 0.9f, 0.0);
                    _blinkCursor = b.End + 0.06;
                }
            }
        }

        Blink AddBlink(double t, float strength, double quietAround)
        {
            var b = new Blink
            {
                t = t, strength = strength, close = _blinkRng.Range(0.065f, 0.085f), hold = _blinkRng.Range(0.02f, 0.04f),
                open = _blinkRng.Range(0.13f, 0.17f),
            };
            if (quietAround > 0.0)
                foreach (var other in _blinks)
                    if (Math.Abs(other.t - t) < quietAround) return other;   // one blink already close by
            _blinks.Add(b);
            return b;
        }

        float BlinkAt(double t)
        {
            ExtendBlinks(t);
            float v = 0f;
            for (int i = _blinks.Count - 1; i >= 0; i--)
            {
                var b = _blinks[i];
                if (b.End < t - 2.0)
                {
                    _blinks.RemoveAt(i);
                    continue;
                }
                if (t < b.t || t > b.End) continue;
                float up = Smooth((float)((t - b.t) / b.close));
                float down = 1f - Smooth((float)((t - (b.t + b.close + b.hold)) / b.open));
                v = Mathf.Max(v, b.strength * up * down);
            }
            return v;
        }

        Glance GlanceAt(double t)
        {
            while (_glanceCursor <= t + 0.5)
            {
                bool lastAway = _glances.Count > 0 && _glances[_glances.Count - 1].away;
                var g = new Glance { t = _glanceCursor };
                if (!lastAway && _glanceRng.Next() < 0.12f)
                {
                    g.away = true;
                    g.offset = new Vector2(_glanceRng.Sign() * _glanceRng.Range(6f, 12f), _glanceRng.Range(-7f, 3f));
                    _glanceCursor += _glanceRng.Range(0.6f, 1.6f);
                }
                else
                {
                    float pitch = _glanceRng.Next() < 0.7f ? _glanceRng.Range(-0.6f, 0.8f) : _glanceRng.Range(-2.8f, -1.6f);   // eyes / mouth
                    g.offset = new Vector2(_glanceRng.Range(-1.2f, 1.2f), pitch);
                    _glanceCursor += _glanceRng.Range(0.5f, 2.2f);
                }
                _glances.Add(g);
            }
            var current = new Glance { t = double.NegativeInfinity };
            for (int i = 0; i < _glances.Count; i++)
            {
                if (_glances[i].t > t) break;
                current = _glances[i];
            }
            while (_glances.Count > 2 && _glances[1].t <= t - 1.0) _glances.RemoveAt(0);
            return current;
        }

        float NodAt(double t)
        {
            while (_nodCursor <= t + 1.0)
            {
                var n = new Nod { t = _nodCursor, length = _nodRng.Range(0.55f, 0.8f), degrees = _nodRng.Range(1.5f, 3f) };
                _nods.Add(n);
                if (_nodRng.Next() < 0.3f)
                    _nods.Add(new Nod { t = n.t + n.length, length = n.length * 0.9f, degrees = n.degrees * 0.7f });
                _nodCursor = n.t + _nodRng.Range(3.5f, 9f);
            }
            float v = 0f;
            for (int i = _nods.Count - 1; i >= 0; i--)
            {
                var n = _nods[i];
                if (n.t + n.length < t - 2.0)
                {
                    _nods.RemoveAt(i);
                    continue;
                }
                if (t < n.t || t > n.t + n.length) continue;
                float s = Mathf.Sin(Mathf.PI * (float)((t - n.t) / n.length));
                v += n.degrees * s * s;
            }
            return v;
        }

        Vector3 DriftAt(double t)
        {
            var d = Vector3.zero;
            float tt = (float)(t - _t0);
            for (int i = 0; i < 3; i++)
                d += new Vector3(Mathf.Sin(6.2831853f * _driftFreq[i].x * tt + _driftPhase[i].x),
                                 Mathf.Sin(6.2831853f * _driftFreq[i].y * tt + _driftPhase[i].y),
                                 Mathf.Sin(6.2831853f * _driftFreq[i].z * tt + _driftPhase[i].z));
            return Vector3.Scale(d / 1.6f, new Vector3(0.7f, 1f, 0.5f)) * headDrift;   // pitch, yaw, roll
        }

        // ------------------------------------------------------------------ mood

        IEnumerable<string> AllMoodKeys()
        {
            foreach (var k in _moodFrom.Keys) yield return k;
            foreach (var k in _moodTo.Keys) if (!_moodFrom.ContainsKey(k)) yield return k;
        }

        float MoodWeight(double t) => double.IsNegativeInfinity(_moodSince) ? 1f : Smooth((float)((t - _moodSince) / MoodFade));

        float MoodValue(string key, float w)
        {
            float a = _moodFrom.TryGetValue(key, out var x) ? x : 0f, b = _moodTo.TryGetValue(key, out var y) ? y : 0f;
            return a + (b - a) * w;
        }

        // ------------------------------------------------------------------ output

        void Output(FaceFrame f, double t, LookDir look)
        {
            float w = f.lineWeight, quiet = 1f - w;
            if (blinks)
            {
                float b = BlinkAt(t);
                f.blinkLeft = Mathf.Max(f.blinkLeft, b);
                f.blinkRight = Mathf.Max(f.blinkRight, b);
            }

            // head: the look-at turn, drift (less while talking: the line moves the head), nods while listening, the mood
            var drift = DriftAt(t) * (1f - 0.6f * w);
            float nod = listeningNods && HasLookTarget ? NodAt(t) * quiet : 0f;
            float mw = MoodWeight(t);
            var moodHead = Vector3.Lerp(_moodHeadFrom, _moodHeadTo, mw) * quiet;
            var head = new Vector3(_headPitch + drift.x + nod + moodHead.x, _headYaw + drift.y + moodHead.y, drift.z + moodHead.z);
            f.headDegrees += head;

            // eyes: the gaze minus where the head points (the line's head motion too), so the gaze stays on the target
            var total = head + f.lineHead;
            for (int eye = 0; eye < 2; eye++)
            {
                var vergence = eye == 0 ? look.left : look.right;
                float yaw = Mathf.Clamp(_gaze.x + vergence.x - total.y, -maxEyeAngle, maxEyeAngle);
                float up = Mathf.Clamp(_gaze.y + vergence.y + total.x, -0.8f * maxEyeAngle, 0.8f * maxEyeAngle);
                var units = ToUnits(eye, yaw, up);
                if (eye == 0) f.gazeLeft += units;
                else f.gazeRight += units;
                string side = eye == 0 ? "Left" : "Right";
                if (units.y < 0f) f.Add("eyeBlink" + side, LidFollowDown * -units.y);
                else if (units.y > 0f) f.Add("eyeWide" + side, WidenUp * units.y);
            }

            // mood (only while silent: the line's emotion takes over while talking)
            if (quiet > 0f)
                foreach (var k in _moodKeys)
                {
                    float v = MoodValue(k, mw) * quiet;
                    if (v != 0f) f.Add(k, v);
                }
        }

        /// <summary>Eye angles (degrees in the head, x + = right, y + = up) -> signed eyeLook amounts for one eye.</summary>
        Vector2 ToUnits(int eye, float yaw, float up)
        {
            var d = _eyeDeg;
            int o = eye * 4;
            // left eye: looking right = In, left = Out; right eye: looking right = Out, left = In
            float right = eye == 0 ? d[o + 0] : d[o + 1], left = eye == 0 ? d[o + 1] : d[o + 0];
            float x = yaw >= 0f ? yaw / right : yaw / left;
            float y = up >= 0f ? up / d[o + 2] : up / d[o + 3];
            return new Vector2(Mathf.Clamp(x, -1f, 1f), Mathf.Clamp(y, -1f, 1f));
        }

        // ------------------------------------------------------------------ where to look

        LookDir LookDirection(Transform root)
        {
            var dir = new LookDir();
            if (_lookMode == LookMode.Ahead || !root) return dir;
            Vector3 point;
            if (_lookMode == LookMode.Target)
            {
                if (!_target)
                {
                    _lookMode = LookMode.Ahead;
                    return dir;
                }
                point = TargetPoint();
            }
            else point = _point;
            FindOwnEyes(root, out var mid, out var eyeL, out var eyeR);
            var m = RawAngles(root, point - mid);
            dir.base_ = Clamped(m);
            // each eye's own turn = the wrapped difference of the raw angles: clamped first, a target behind the head on the line
            // between the eyes gave one eye +100 and the other -100 (a 200 degree "vergence": both eyes slammed inward)
            dir.left = Vergence(m, RawAngles(root, point - eyeL));
            dir.right = Vergence(m, RawAngles(root, point - eyeR));
            return dir;
        }

        static Vector2 RawAngles(Transform root, Vector3 worldDir)
        {
            var d = root.InverseTransformDirection(worldDir);
            float yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
            float pitch = Mathf.Atan2(d.y, Mathf.Sqrt(d.x * d.x + d.z * d.z)) * Mathf.Rad2Deg;
            return new Vector2(yaw, pitch);
        }

        static Vector2 Clamped(Vector2 a) => new Vector2(Mathf.Clamp(a.x, -100f, 100f), Mathf.Clamp(a.y, -60f, 60f));

        static Vector2 Vergence(Vector2 mid, Vector2 eye) =>
            new Vector2(Mathf.Clamp(Mathf.DeltaAngle(mid.x, eye.x), -20f, 20f), Mathf.Clamp(eye.y - mid.y, -20f, 20f));

        Vector3 TargetPoint()
        {
            if (_targetEyeL && _targetEyeR) return 0.5f * (_targetEyeL.position + _targetEyeR.position);
            if (_targetHead)
            {
                var r = _targetRoot ? _targetRoot : _targetHead;
                return _targetHead.position + r.up * (0.075f * r.lossyScale.y) + r.forward * (0.06f * r.lossyScale.z);
            }
            return _target.position;
        }

        void FindOwnEyes(Transform root, out Vector3 mid, out Vector3 left, out Vector3 right)
        {
            if (!_eyeL || !_eyeR)
            {
                var anim = root.GetComponent<Animator>();
                if (anim && anim.avatar && anim.isHuman)
                {
                    _eyeL = anim.GetBoneTransform(HumanBodyBones.LeftEye);
                    _eyeR = anim.GetBoneTransform(HumanBodyBones.RightEye);
                }
                if (!_eyeL) _eyeL = FindDeep(root, "LeftEye");
                if (!_eyeR) _eyeR = FindDeep(root, "RightEye");
            }
            if (_eyeL && _eyeR)
            {
                left = _eyeL.position;
                right = _eyeR.position;
                mid = 0.5f * (left + right);
                return;
            }
            var head = _player ? _player.HeadBone : null;
            var s = root.lossyScale;
            mid = (head ? head.position : root.position + root.up * 1.6f) + root.up * (0.075f * s.y) + root.forward * (0.085f * s.z);
            left = mid - root.right * (0.032f * s.x);
            right = mid + root.right * (0.032f * s.x);
        }

        static Transform FindDeep(Transform t, string n)
        {
            if (t.name == n) return t;
            for (int i = 0; i < t.childCount; i++)
            {
                var found = FindDeep(t.GetChild(i), n);
                if (found) return found;
            }
            return null;
        }

        // ------------------------------------------------------------------ eye shapes -> degrees

        static readonly Dictionary<Mesh, float[]> Measured = new Dictionary<Mesh, float[]>();

        /// <summary>How far each eyeLook shape turns the eyeball at 1: the moving vertices of the Eyes mesh, centred on their own
        /// mean before and after, turn by the shape's angle (exact for a rigid turn, wherever its pivot is).</summary>
        void MeasureEyes()
        {
            _eyeDeg = new float[8];
            for (int i = 0; i < 8; i++) _eyeDeg[i] = FallbackEyeDegrees;
            SkinnedMeshRenderer eyes = null;
            foreach (var smr in GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (!smr.sharedMesh || smr.sharedMesh.GetBlendShapeIndex("eyeLookInLeft") < 0 && !HasShape(smr.sharedMesh, "eyeLookInLeft")) continue;
                if (smr.name == "Eyes")
                {
                    eyes = smr;
                    break;
                }
                if (!eyes && smr.name.IndexOf("Eye", StringComparison.OrdinalIgnoreCase) >= 0) eyes = smr;
            }
            if (!eyes) return;
            var mesh = eyes.sharedMesh;
            if (Measured.TryGetValue(mesh, out var known))
            {
                Array.Copy(known, _eyeDeg, 8);
                return;
            }
            try
            {
                if (!mesh.isReadable) return;
                var verts = mesh.vertices;
                var dv = new Vector3[verts.Length];
                for (int k = 0; k < 8; k++)
                {
                    int idx = ShapeIndex(mesh, LookChannels[k]);
                    if (idx < 0) continue;
                    int frame = mesh.GetBlendShapeFrameCount(idx) - 1;
                    float weight = mesh.GetBlendShapeFrameWeight(idx, frame) / 100f;
                    mesh.GetBlendShapeFrameVertices(idx, frame, dv, null, null);
                    float angle = TurnAngle(verts, dv) / Mathf.Max(0.01f, weight);
                    if (angle >= 5f && angle <= 80f) _eyeDeg[k] = angle;
                }
                // per-character Eyes copies (personal face, anime face) come and go: forget the destroyed ones
                if (Measured.Count >= 32)
                {
                    var gone = new List<Mesh>();
                    foreach (var m in Measured.Keys) if (!m) gone.Add(m);
                    foreach (var m in gone) Measured.Remove(m);
                    if (Measured.Count >= 256) Measured.Clear();
                }
                Measured[mesh] = (float[])_eyeDeg.Clone();
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[FaceLife] could not measure the eye shapes ({e.Message}): {FallbackEyeDegrees} degrees per unit", this);
            }
        }

        static bool HasShape(Mesh mesh, string clean) => ShapeIndex(mesh, clean) >= 0;

        static int ShapeIndex(Mesh mesh, string clean)
        {
            for (int i = 0; i < mesh.blendShapeCount; i++)
                if (CharacterBlendshapes.CleanName(mesh.GetBlendShapeName(i)) == clean) return i;
            return -1;
        }

        internal static float TurnAngle(Vector3[] p, Vector3[] dv)
        {
            float maxMove = 0f;
            for (int i = 0; i < dv.Length; i++) maxMove = Mathf.Max(maxMove, dv[i].sqrMagnitude);
            if (maxMove <= 0f) return 0f;
            float limit = maxMove * 0.02f * 0.02f;
            Vector3 cp = Vector3.zero, cq = Vector3.zero;
            int n = 0;
            for (int i = 0; i < dv.Length; i++)
            {
                if (dv[i].sqrMagnitude < limit) continue;
                cp += p[i];
                cq += p[i] + dv[i];
                n++;
            }
            if (n < 6) return 0f;
            cp /= n;
            cq /= n;
            float maxR = 0f;
            for (int i = 0; i < dv.Length; i++)
                if (dv[i].sqrMagnitude >= limit) maxR = Mathf.Max(maxR, (p[i] - cp).magnitude);
            var angles = new List<float>();
            for (int i = 0; i < dv.Length; i++)
            {
                if (dv[i].sqrMagnitude < limit) continue;
                var a = p[i] - cp;
                if (a.magnitude < 0.4f * maxR) continue;
                angles.Add(Vector3.Angle(a, p[i] + dv[i] - cq));
            }
            if (angles.Count == 0) return 0f;
            angles.Sort();
            return angles[Mathf.Clamp((int)(0.9f * angles.Count), 0, angles.Count - 1)];
        }

        // ------------------------------------------------------------------ emotions (Resources/SlopEmotions.json)

        [Serializable]
        class EmotionFile
        {
            public string schema;
            public int schemaVersion;
            public List<EmotionDef> emotions = new List<EmotionDef>();
        }

        [Serializable]
        class EmotionDef
        {
            public string name;
            public List<LipSyncNamedValue> upper = new List<LipSyncNamedValue>();
            public List<LipSyncNamedValue> rest = new List<LipSyncNamedValue>();
            public float headPitch, headYaw, headRoll;
        }

        static class EmotionTable
        {
            static Dictionary<string, EmotionDef> _byName;
            static List<string> _names;

            public static IReadOnlyList<string> Names
            {
                get
                {
                    Load();
                    return _names;
                }
            }

            public static EmotionDef Get(string name)
            {
                if (string.IsNullOrEmpty(name)) return null;
                Load();
                return _byName.TryGetValue(name.Trim().ToLowerInvariant(), out var d) ? d : null;
            }

            static void Load()
            {
                if (_byName != null) return;
                _byName = new Dictionary<string, EmotionDef>();
                _names = new List<string>();
                var text = Resources.Load<TextAsset>("SlopEmotions");
                if (!text)
                {
                    Debug.LogWarning("[FaceLife] Resources/SlopEmotions.json is missing: moods are off");
                    return;
                }
                var file = JsonUtility.FromJson<EmotionFile>(text.text);
                if (file?.emotions == null) return;
                foreach (var e in file.emotions)
                {
                    if (e == null || string.IsNullOrEmpty(e.name)) continue;
                    _byName[e.name.ToLowerInvariant()] = e;
                    _names.Add(e.name);
                }
            }
        }
    }
}
