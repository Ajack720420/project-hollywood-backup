// Headless stand-ins for the small slice of UnityEngine that Project Hollywood's pure rule files use.
//
// The math types (Mathf, Vector2, Vector3, Quaternion) follow Unity's published C# reference source
// (github.com/Unity-Technologies/UnityCsReference) so rule results match the engine. Anything that needs the
// native engine (physics queries, components, scenes) is declared only so the rule files compile, and throws
// NotSupportedException if a test reaches it. Tests that need real physics belong in Unity's Test Runner.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;

namespace UnityEngine
{
    public static class Mathf
    {
        public const float PI = (float)Math.PI;
        public const float Infinity = float.PositiveInfinity;
        public const float NegativeInfinity = float.NegativeInfinity;
        public const float Deg2Rad = PI * 2f / 360f;
        public const float Rad2Deg = 1f / Deg2Rad;
        public static readonly float Epsilon = float.Epsilon;

        public static float Sin(float f) => (float)Math.Sin(f);
        public static float Cos(float f) => (float)Math.Cos(f);
        public static float Tan(float f) => (float)Math.Tan(f);
        public static float Asin(float f) => (float)Math.Asin(f);
        public static float Acos(float f) => (float)Math.Acos(f);
        public static float Atan(float f) => (float)Math.Atan(f);
        public static float Atan2(float y, float x) => (float)Math.Atan2(y, x);
        public static float Sqrt(float f) => (float)Math.Sqrt(f);
        public static float Abs(float f) => Math.Abs(f);
        // Unity forwards to Math.Abs, so Abs(int.MinValue) throws OverflowException there too.
        public static int Abs(int value) => Math.Abs(value);
        public static float Min(float a, float b) => a < b ? a : b;
        public static float Min(params float[] values)
        {
            if (values.Length == 0) return 0;
            float m = values[0];
            for (int i = 1; i < values.Length; i++) if (values[i] < m) m = values[i];
            return m;
        }
        public static int Min(int a, int b) => a < b ? a : b;
        public static int Min(params int[] values)
        {
            if (values.Length == 0) return 0;
            int m = values[0];
            for (int i = 1; i < values.Length; i++) if (values[i] < m) m = values[i];
            return m;
        }
        public static float Max(float a, float b) => a > b ? a : b;
        public static float Max(params float[] values)
        {
            if (values.Length == 0) return 0;
            float m = values[0];
            for (int i = 1; i < values.Length; i++) if (values[i] > m) m = values[i];
            return m;
        }
        public static int Max(int a, int b) => a > b ? a : b;
        public static int Max(params int[] values)
        {
            if (values.Length == 0) return 0;
            int m = values[0];
            for (int i = 1; i < values.Length; i++) if (values[i] > m) m = values[i];
            return m;
        }
        public static float Pow(float f, float p) => (float)Math.Pow(f, p);
        public static float Exp(float power) => (float)Math.Exp(power);
        public static float Log(float f) => (float)Math.Log(f);
        public static float Log10(float f) => (float)Math.Log10(f);
        public static float Ceil(float f) => (float)Math.Ceiling(f);
        public static float Floor(float f) => (float)Math.Floor(f);
        public static float Round(float f) => (float)Math.Round(f);
        public static int CeilToInt(float f) => (int)Math.Ceiling(f);
        public static int FloorToInt(float f) => (int)Math.Floor(f);
        public static int RoundToInt(float f) => (int)Math.Round(f);
        public static float Sign(float f) => f >= 0f ? 1f : -1f;

        public static float Clamp(float value, float min, float max)
        {
            if (value < min) value = min;
            else if (value > max) value = max;
            return value;
        }
        public static int Clamp(int value, int min, int max)
        {
            if (value < min) value = min;
            else if (value > max) value = max;
            return value;
        }
        public static float Clamp01(float value)
        {
            if (value < 0f) return 0f;
            if (value > 1f) return 1f;
            return value;
        }

        public static float Lerp(float a, float b, float t) => a + (b - a) * Clamp01(t);
        public static float LerpUnclamped(float a, float b, float t) => a + (b - a) * t;
        public static float LerpAngle(float a, float b, float t)
        {
            float delta = Repeat(b - a, 360);
            if (delta > 180) delta -= 360;
            return a + delta * Clamp01(t);
        }
        public static float MoveTowards(float current, float target, float maxDelta)
        {
            if (Abs(target - current) <= maxDelta) return target;
            return current + Sign(target - current) * maxDelta;
        }
        public static float SmoothStep(float from, float to, float t)
        {
            t = Clamp01(t);
            t = -2.0F * t * t * t + 3.0F * t * t;
            return to * t + from * (1F - t);
        }
        public static bool Approximately(float a, float b) =>
            Abs(b - a) < Max(0.000001f * Max(Abs(a), Abs(b)), Epsilon * 8);
        public static float Repeat(float t, float length) => Clamp(t - Floor(t / length) * length, 0.0f, length);
        public static float PingPong(float t, float length)
        {
            t = Repeat(t, length * 2F);
            return length - Abs(t - length);
        }
        public static float InverseLerp(float a, float b, float value) => a != b ? Clamp01((value - a) / (b - a)) : 0.0f;
        public static float DeltaAngle(float current, float target)
        {
            float delta = Repeat(target - current, 360.0F);
            if (delta > 180.0F) delta -= 360.0F;
            return delta;
        }
    }

    public struct Vector2 : IEquatable<Vector2>
    {
        public const float kEpsilon = 0.00001F;
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }

        public static Vector2 zero => new Vector2(0, 0);
        public static Vector2 one => new Vector2(1, 1);
        public static Vector2 up => new Vector2(0, 1);
        public static Vector2 down => new Vector2(0, -1);
        public static Vector2 left => new Vector2(-1, 0);
        public static Vector2 right => new Vector2(1, 0);

        public float magnitude => (float)Math.Sqrt(x * x + y * y);
        public float sqrMagnitude => x * x + y * y;
        public Vector2 normalized { get { var v = this; v.Normalize(); return v; } }
        public void Normalize()
        {
            float mag = magnitude;
            if (mag > kEpsilon) this = this / mag; else this = zero;
        }

        public static float Dot(Vector2 a, Vector2 b) => a.x * b.x + a.y * b.y;
        public static float Distance(Vector2 a, Vector2 b) => (a - b).magnitude;
        public static Vector2 Lerp(Vector2 a, Vector2 b, float t) { t = Mathf.Clamp01(t); return new Vector2(a.x + (b.x - a.x) * t, a.y + (b.y - a.y) * t); }
        public static Vector2 ClampMagnitude(Vector2 vector, float maxLength)
        {
            float sqrMag = vector.sqrMagnitude;
            if (sqrMag > maxLength * maxLength)
            {
                float mag = (float)Math.Sqrt(sqrMag);
                return new Vector2(vector.x / mag * maxLength, vector.y / mag * maxLength);
            }
            return vector;
        }
        public static Vector2 MoveTowards(Vector2 current, Vector2 target, float maxDistanceDelta)
        {
            float tx = target.x - current.x, ty = target.y - current.y;
            float sq = tx * tx + ty * ty;
            if (sq == 0 || (maxDistanceDelta >= 0 && sq <= maxDistanceDelta * maxDistanceDelta)) return target;
            float dist = (float)Math.Sqrt(sq);
            return new Vector2(current.x + tx / dist * maxDistanceDelta, current.y + ty / dist * maxDistanceDelta);
        }

        public static Vector2 operator +(Vector2 a, Vector2 b) => new Vector2(a.x + b.x, a.y + b.y);
        public static Vector2 operator -(Vector2 a, Vector2 b) => new Vector2(a.x - b.x, a.y - b.y);
        public static Vector2 operator -(Vector2 a) => new Vector2(-a.x, -a.y);
        public static Vector2 operator *(Vector2 a, float d) => new Vector2(a.x * d, a.y * d);
        public static Vector2 operator *(float d, Vector2 a) => new Vector2(a.x * d, a.y * d);
        public static Vector2 operator /(Vector2 a, float d) => new Vector2(a.x / d, a.y / d);
        public static bool operator ==(Vector2 lhs, Vector2 rhs)
        {
            float diffX = lhs.x - rhs.x, diffY = lhs.y - rhs.y;
            return (diffX * diffX + diffY * diffY) < kEpsilon * kEpsilon;
        }
        public static bool operator !=(Vector2 lhs, Vector2 rhs) => !(lhs == rhs);
        public static implicit operator Vector2(Vector3 v) => new Vector2(v.x, v.y);
        public static implicit operator Vector3(Vector2 v) => new Vector3(v.x, v.y, 0);

        public bool Equals(Vector2 other) => x == other.x && y == other.y;
        public override bool Equals(object other) => other is Vector2 v && Equals(v);
        public override int GetHashCode() => x.GetHashCode() ^ (y.GetHashCode() << 2);
        public override string ToString() => string.Format(CultureInfo.InvariantCulture, "({0:F2}, {1:F2})", x, y);
    }

    public struct Vector3 : IEquatable<Vector3>
    {
        public const float kEpsilon = 0.00001F;
        public const float kEpsilonNormalSqrt = 1e-15F;
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public Vector3(float x, float y) { this.x = x; this.y = y; z = 0; }

        public static Vector3 zero => new Vector3(0, 0, 0);
        public static Vector3 one => new Vector3(1, 1, 1);
        public static Vector3 up => new Vector3(0, 1, 0);
        public static Vector3 down => new Vector3(0, -1, 0);
        public static Vector3 forward => new Vector3(0, 0, 1);
        public static Vector3 back => new Vector3(0, 0, -1);
        public static Vector3 left => new Vector3(-1, 0, 0);
        public static Vector3 right => new Vector3(1, 0, 0);

        public float this[int index]
        {
            get => index switch { 0 => x, 1 => y, 2 => z, _ => throw new IndexOutOfRangeException("Invalid Vector3 index!") };
            set { switch (index) { case 0: x = value; break; case 1: y = value; break; case 2: z = value; break; default: throw new IndexOutOfRangeException("Invalid Vector3 index!"); } }
        }

        public float magnitude => (float)Math.Sqrt(x * x + y * y + z * z);
        public float sqrMagnitude => x * x + y * y + z * z;
        public Vector3 normalized => Normalize(this);
        public void Normalize() => this = Normalize(this);
        public static Vector3 Normalize(Vector3 value)
        {
            float mag = value.magnitude;
            return mag > kEpsilon ? value / mag : zero;
        }

        public static float Dot(Vector3 a, Vector3 b) => a.x * b.x + a.y * b.y + a.z * b.z;
        public static Vector3 Cross(Vector3 a, Vector3 b) =>
            new Vector3(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x);
        public static float Distance(Vector3 a, Vector3 b) => (a - b).magnitude;
        public static Vector3 Scale(Vector3 a, Vector3 b) => new Vector3(a.x * b.x, a.y * b.y, a.z * b.z);
        public static Vector3 Lerp(Vector3 a, Vector3 b, float t)
        {
            t = Mathf.Clamp01(t);
            return new Vector3(a.x + (b.x - a.x) * t, a.y + (b.y - a.y) * t, a.z + (b.z - a.z) * t);
        }
        public static Vector3 LerpUnclamped(Vector3 a, Vector3 b, float t) =>
            new Vector3(a.x + (b.x - a.x) * t, a.y + (b.y - a.y) * t, a.z + (b.z - a.z) * t);
        public static Vector3 MoveTowards(Vector3 current, Vector3 target, float maxDistanceDelta)
        {
            float tx = target.x - current.x, ty = target.y - current.y, tz = target.z - current.z;
            float sq = tx * tx + ty * ty + tz * tz;
            if (sq == 0 || (maxDistanceDelta >= 0 && sq <= maxDistanceDelta * maxDistanceDelta)) return target;
            float dist = (float)Math.Sqrt(sq);
            return new Vector3(current.x + tx / dist * maxDistanceDelta, current.y + ty / dist * maxDistanceDelta, current.z + tz / dist * maxDistanceDelta);
        }
        public static Vector3 ClampMagnitude(Vector3 vector, float maxLength)
        {
            float sqrmag = vector.sqrMagnitude;
            if (sqrmag > maxLength * maxLength)
            {
                float mag = (float)Math.Sqrt(sqrmag);
                return new Vector3(vector.x / mag * maxLength, vector.y / mag * maxLength, vector.z / mag * maxLength);
            }
            return vector;
        }
        public static Vector3 Project(Vector3 vector, Vector3 onNormal)
        {
            float sqrMag = Dot(onNormal, onNormal);
            if (sqrMag < Mathf.Epsilon) return zero;
            float dot = Dot(vector, onNormal);
            return onNormal * dot / sqrMag;
        }
        public static Vector3 ProjectOnPlane(Vector3 vector, Vector3 planeNormal)
        {
            float sqrMag = Dot(planeNormal, planeNormal);
            if (sqrMag < Mathf.Epsilon) return vector;
            float dot = Dot(vector, planeNormal);
            return vector - planeNormal * dot / sqrMag;
        }
        public static float Angle(Vector3 from, Vector3 to)
        {
            float denominator = (float)Math.Sqrt(from.sqrMagnitude * to.sqrMagnitude);
            if (denominator < kEpsilonNormalSqrt) return 0F;
            float dot = Mathf.Clamp(Dot(from, to) / denominator, -1F, 1F);
            return (float)Math.Acos(dot) * Mathf.Rad2Deg;
        }
        public static float SignedAngle(Vector3 from, Vector3 to, Vector3 axis)
        {
            float unsignedAngle = Angle(from, to);
            float crossX = from.y * to.z - from.z * to.y;
            float crossY = from.z * to.x - from.x * to.z;
            float crossZ = from.x * to.y - from.y * to.x;
            float sign = Mathf.Sign(axis.x * crossX + axis.y * crossY + axis.z * crossZ);
            return unsignedAngle * sign;
        }
        public static Vector3 Min(Vector3 a, Vector3 b) => new Vector3(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Min(a.z, b.z));
        public static Vector3 Max(Vector3 a, Vector3 b) => new Vector3(Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y), Mathf.Max(a.z, b.z));

        public static Vector3 operator +(Vector3 a, Vector3 b) => new Vector3(a.x + b.x, a.y + b.y, a.z + b.z);
        public static Vector3 operator -(Vector3 a, Vector3 b) => new Vector3(a.x - b.x, a.y - b.y, a.z - b.z);
        public static Vector3 operator -(Vector3 a) => new Vector3(-a.x, -a.y, -a.z);
        public static Vector3 operator *(Vector3 a, float d) => new Vector3(a.x * d, a.y * d, a.z * d);
        public static Vector3 operator *(float d, Vector3 a) => new Vector3(a.x * d, a.y * d, a.z * d);
        public static Vector3 operator /(Vector3 a, float d) => new Vector3(a.x / d, a.y / d, a.z / d);
        public static bool operator ==(Vector3 lhs, Vector3 rhs)
        {
            float diffX = lhs.x - rhs.x, diffY = lhs.y - rhs.y, diffZ = lhs.z - rhs.z;
            return diffX * diffX + diffY * diffY + diffZ * diffZ < kEpsilon * kEpsilon;
        }
        public static bool operator !=(Vector3 lhs, Vector3 rhs) => !(lhs == rhs);

        public bool Equals(Vector3 other) => x == other.x && y == other.y && z == other.z;
        public override bool Equals(object other) => other is Vector3 v && Equals(v);
        public override int GetHashCode() => x.GetHashCode() ^ (y.GetHashCode() << 2) ^ (z.GetHashCode() >> 2);
        public override string ToString() => string.Format(CultureInfo.InvariantCulture, "({0:F2}, {1:F2}, {2:F2})", x, y, z);
    }

    public struct Quaternion : IEquatable<Quaternion>
    {
        public float x, y, z, w;
        public Quaternion(float x, float y, float z, float w) { this.x = x; this.y = y; this.z = z; this.w = w; }
        public static Quaternion identity => new Quaternion(0, 0, 0, 1);

        // Unity applies Euler rotations Z first, then X, then Y (all in degrees).
        public static Quaternion Euler(float x, float y, float z)
        {
            Quaternion AxisAngle(Vector3 axis, float degrees)
            {
                float half = degrees * Mathf.Deg2Rad * .5f, s = (float)Math.Sin(half);
                return new Quaternion(axis.x * s, axis.y * s, axis.z * s, (float)Math.Cos(half));
            }
            return AxisAngle(Vector3.up, y) * AxisAngle(Vector3.right, x) * AxisAngle(Vector3.forward, z);
        }
        public static Quaternion Euler(Vector3 euler) => Euler(euler.x, euler.y, euler.z);
        public static Quaternion AngleAxis(float angle, Vector3 axis)
        {
            axis = axis.normalized;
            float half = angle * Mathf.Deg2Rad * .5f, s = (float)Math.Sin(half);
            return new Quaternion(axis.x * s, axis.y * s, axis.z * s, (float)Math.Cos(half));
        }

        public static float Dot(Quaternion a, Quaternion b) => a.x * b.x + a.y * b.y + a.z * b.z + a.w * b.w;
        // The angle between two rotations (degrees); a quaternion and its negative are the same rotation.
        public static float Angle(Quaternion a, Quaternion b)
        {
            // atan2 of the relative rotation: an acos of a dot product cannot see anything under about 0.16 degrees in floats.
            var r = new Quaternion(-a.x, -a.y, -a.z, a.w) * b;
            double vector = Math.Sqrt((double)r.x * r.x + (double)r.y * r.y + (double)r.z * r.z);
            return (float)(2.0 * Math.Atan2(vector, Math.Abs((double)r.w)) * 180.0 / Math.PI);
        }
        public static Quaternion Slerp(Quaternion a, Quaternion b, float t)
        {
            t = Math.Max(0f, Math.Min(1f, t));
            float dot = Dot(a, b);
            if (dot < 0f) { b = new Quaternion(-b.x, -b.y, -b.z, -b.w); dot = -dot; }
            float k0, k1;
            if (dot > .9995f) { k0 = 1f - t; k1 = t; }
            else
            {
                float theta = (float)Math.Acos(dot), sin = (float)Math.Sin(theta);
                k0 = (float)Math.Sin((1f - t) * theta) / sin; k1 = (float)Math.Sin(t * theta) / sin;
            }
            float x = a.x * k0 + b.x * k1, y = a.y * k0 + b.y * k1, z = a.z * k0 + b.z * k1, w = a.w * k0 + b.w * k1;
            float length = (float)Math.Sqrt(x * x + y * y + z * z + w * w);
            return new Quaternion(x / length, y / length, z / length, w / length);
        }

        public static Quaternion operator *(Quaternion lhs, Quaternion rhs) => new Quaternion(
            lhs.w * rhs.x + lhs.x * rhs.w + lhs.y * rhs.z - lhs.z * rhs.y,
            lhs.w * rhs.y + lhs.y * rhs.w + lhs.z * rhs.x - lhs.x * rhs.z,
            lhs.w * rhs.z + lhs.z * rhs.w + lhs.x * rhs.y - lhs.y * rhs.x,
            lhs.w * rhs.w - lhs.x * rhs.x - lhs.y * rhs.y - lhs.z * rhs.z);

        public static Vector3 operator *(Quaternion rotation, Vector3 point)
        {
            float x = rotation.x * 2F, y = rotation.y * 2F, z = rotation.z * 2F;
            float xx = rotation.x * x, yy = rotation.y * y, zz = rotation.z * z;
            float xy = rotation.x * y, xz = rotation.x * z, yz = rotation.y * z;
            float wx = rotation.w * x, wy = rotation.w * y, wz = rotation.w * z;
            Vector3 res;
            res.x = (1F - (yy + zz)) * point.x + (xy - wz) * point.y + (xz + wy) * point.z;
            res.y = (xy + wz) * point.x + (1F - (xx + zz)) * point.y + (yz - wx) * point.z;
            res.z = (xz - wy) * point.x + (yz + wx) * point.y + (1F - (xx + yy)) * point.z;
            return res;
        }

        public bool Equals(Quaternion other) => x == other.x && y == other.y && z == other.z && w == other.w;
        public override bool Equals(object other) => other is Quaternion q && Equals(q);
        public override int GetHashCode() => x.GetHashCode() ^ (y.GetHashCode() << 2) ^ (z.GetHashCode() >> 2) ^ (w.GetHashCode() >> 1);
    }

    public struct Color
    {
        public float r, g, b, a;
        public Color(float r, float g, float b, float a = 1f) { this.r = r; this.g = g; this.b = b; this.a = a; }
    }

    // ---------------------------------------------------------------- engine services

    public static class Time
    {
        public static int frameCount;
        // Tests drive time explicitly; nothing advances on its own.
        public static float time, deltaTime = 1f / 60f, unscaledTime, fixedDeltaTime = .02f;
        public static double timeAsDouble, realtimeSinceStartupAsDouble;
        public static float realtimeSinceStartup;
    }

    // Values match UnityEngine.RuntimePlatform.
    public enum RuntimePlatform
    {
        OSXEditor = 0, OSXPlayer = 1, WindowsPlayer = 2, WindowsEditor = 7, IPhonePlayer = 8, Android = 11,
        LinuxPlayer = 13, LinuxEditor = 16, WebGLPlayer = 17, WSAPlayerX86 = 18, WSAPlayerX64 = 19, WSAPlayerARM = 20,
        PS4 = 25, XboxOne = 27, tvOS = 31, Switch = 32, GameCoreXboxSeries = 36, GameCoreXboxOne = 37, PS5 = 38,
    }

    public static class Application
    {
        public static RuntimePlatform platform = RuntimePlatform.LinuxPlayer;
        public static string version = "0.0.0-headless";
        public static string unityVersion = "6000.5.3f1";
        public static string buildGUID = "";
        public static bool isEditor = false;
        public static bool isMobilePlatform = false;
        public static string persistentDataPath = System.IO.Path.GetTempPath();
    }

    /// <summary>In-memory PlayerPrefs; call <see cref="DeleteAll"/> in test setup for isolation.</summary>
    public static class PlayerPrefs
    {
        private static readonly Dictionary<string, object> Store = new Dictionary<string, object>();
        public static string GetString(string key, string defaultValue = "") => Store.TryGetValue(key, out var v) && v is string s ? s : defaultValue;
        public static void SetString(string key, string value) => Store[key] = value;
        public static int GetInt(string key, int defaultValue = 0) => Store.TryGetValue(key, out var v) && v is int i ? i : defaultValue;
        public static void SetInt(string key, int value) => Store[key] = value;
        public static float GetFloat(string key, float defaultValue = 0) => Store.TryGetValue(key, out var v) && v is float f ? f : defaultValue;
        public static void SetFloat(string key, float value) => Store[key] = value;
        public static bool HasKey(string key) => Store.ContainsKey(key);
        public static void DeleteKey(string key) => Store.Remove(key);
        public static void DeleteAll() => Store.Clear();
        public static void Save() { }
    }

    public static class Debug
    {
        public static readonly List<string> Messages = new List<string>();
        public static void Log(object message) => Messages.Add("LOG " + message);
        public static void LogWarning(object message) => Messages.Add("WARN " + message);
        public static void LogError(object message) => Messages.Add("ERROR " + message);
        public static void LogException(Exception exception) => Messages.Add("EXCEPTION " + exception);
    }

    /// <summary>
    /// JsonUtility semantics on System.Text.Json: public instance fields only (no properties), unknown keys ignored,
    /// missing keys keep their defaults, enums as numbers. Good enough for round-trip and hostile-input tests.
    /// </summary>
    public static class JsonUtility
    {
        private static readonly JsonSerializerOptions Options = new JsonSerializerOptions
        {
            IncludeFields = true,
            IgnoreReadOnlyProperties = true,
            NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals,
        };
        public static string ToJson(object obj) => obj == null ? "" : JsonSerializer.Serialize(obj, obj.GetType(), Options);
        public static T FromJson<T>(string json)
        {
            if (string.IsNullOrEmpty(json)) return default;
            try { return JsonSerializer.Deserialize<T>(json, Options); }
            catch (JsonException e) { throw new ArgumentException("JSON parse error: " + e.Message, e); }
        }
    }

    public static class Random
    {
        private static System.Random _random = new System.Random(1234);
        public static void InitState(int seed) => _random = new System.Random(seed);
        public static float value => (float)_random.NextDouble();
        public static float Range(float minInclusive, float maxInclusive) => minInclusive + (float)_random.NextDouble() * (maxInclusive - minInclusive);
        public static int Range(int minInclusive, int maxExclusive) => maxExclusive <= minInclusive ? minInclusive : _random.Next(minInclusive, maxExclusive);
    }

    // ---------------------------------------------------------------- attributes used on serialized fields

    [AttributeUsage(AttributeTargets.Field)] public sealed class SerializeField : Attribute { }
    [AttributeUsage(AttributeTargets.Field)] public sealed class HeaderAttribute : Attribute { public HeaderAttribute(string header) { } }
    [AttributeUsage(AttributeTargets.Field)] public sealed class TooltipAttribute : Attribute { public TooltipAttribute(string tooltip) { } }
    [AttributeUsage(AttributeTargets.Field)] public sealed class RangeAttribute : Attribute { public RangeAttribute(float min, float max) { } }
    [AttributeUsage(AttributeTargets.Class)] public sealed class CreateAssetMenuAttribute : Attribute { public string fileName { get; set; } public string menuName { get; set; } }

    public enum RuntimeInitializeLoadType { AfterSceneLoad, BeforeSceneLoad, AfterAssembliesLoaded, BeforeSplashScreen, SubsystemRegistration }
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class RuntimeInitializeOnLoadMethodAttribute : Attribute
    {
        public RuntimeInitializeOnLoadMethodAttribute() { }
        public RuntimeInitializeOnLoadMethodAttribute(RuntimeInitializeLoadType loadType) { }
    }

    public static class GUIUtility
    {
        public static string systemCopyBuffer { get; set; } = "";
    }

    public static class Screen
    {
        public static int height = 1080;
    }

    // ---------------------------------------------------------------- compile-only engine objects

    public class Object
    {
        // A plain C# object has no native half to free.
        public static void DestroyImmediate(Object obj) { }
    }
    // Serialized visual references in GameConfig; pure rules never instantiate or inspect these objects.
    public class GameObject : Object { }

    public class ScriptableObject : Object
    {
        // Field initializers run, as in Unity, so a config created this way has its real defaults.
        public static T CreateInstance<T>() where T : ScriptableObject, new() => new T();
    }
    public class TextAsset : Object { public byte[] bytes = new byte[0]; }

    public static class Resources
    {
        // The harness has no assets; callers fall back as they do when an asset is missing.
        public static T Load<T>(string path) where T : Object => null;
    }
    public class Component : Object
    {
        public Transform transform => throw Native.Unsupported("Component.transform");
        public T GetComponent<T>() => throw Native.Unsupported("GetComponent");
        public T GetComponentInParent<T>() => throw Native.Unsupported("GetComponentInParent");
    }
    public class Transform : Component
    {
        public bool IsChildOf(Transform parent) => throw Native.Unsupported("Transform.IsChildOf");
    }
    public class Collider : Component { }
    public enum QueryTriggerInteraction { UseGlobal, Ignore, Collide }
    public struct RaycastHit
    {
        public Transform transform => throw Native.Unsupported("RaycastHit.transform");
        public Collider collider => throw Native.Unsupported("RaycastHit.collider");
        public float distance => throw Native.Unsupported("RaycastHit.distance");
    }
    public static class Physics
    {
        public const int DefaultRaycastLayers = ~(1 << 2);
        public static RaycastHit[] RaycastAll(Vector3 origin, Vector3 direction, float maxDistance, int layerMask, QueryTriggerInteraction query) =>
            throw Native.Unsupported("Physics.RaycastAll");
        public static Collider[] OverlapCapsule(Vector3 point0, Vector3 point1, float radius, int layerMask, QueryTriggerInteraction query) =>
            throw Native.Unsupported("Physics.OverlapCapsule");
        public static int SphereCastNonAlloc(Vector3 origin, float radius, Vector3 direction, RaycastHit[] results, float maxDistance, int layerMask, QueryTriggerInteraction query) =>
            throw Native.Unsupported("Physics.SphereCastNonAlloc");
    }

    internal static class Native
    {
        public static NotSupportedException Unsupported(string api) =>
            new NotSupportedException(api + " needs the Unity engine; cover this path with a Unity Test Runner test instead.");
    }
}
