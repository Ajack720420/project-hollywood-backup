using System;
using Unity.Netcode;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>What the driver is asking for: throttle (-1 reverse .. 1 forward), steering (-1 left .. 1 right) and the handbrake.</summary>
    public struct DriveInput
    {
        public float throttle, steer;
        public bool handbrake;

        public static DriveInput Clean(float throttle, float steer, bool handbrake) => new DriveInput
        {
            throttle = Finite(throttle) ? Mathf.Clamp(throttle, -1f, 1f) : 0f,
            steer = Finite(steer) ? Mathf.Clamp(steer, -1f, 1f) : 0f,
            handbrake = handbrake,
        };

        private static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
    }

    /// <summary>Who sits where in a car: four seats, the first is the driver's. <see cref="Free"/> marks an empty one.</summary>
    public struct VehicleSeats : INetworkSerializable, IEquatable<VehicleSeats>
    {
        public const ulong Free = ulong.MaxValue;
        public const int Count = 4;
        public ulong a, b, c, d;

        public static VehicleSeats Empty => new VehicleSeats { a = Free, b = Free, c = Free, d = Free };
        public ulong Get(int seat) => seat == 0 ? a : seat == 1 ? b : seat == 2 ? c : seat == 3 ? d : Free;

        public VehicleSeats With(int seat, ulong who)
        {
            var next = this;
            if (seat == 0) next.a = who; else if (seat == 1) next.b = who; else if (seat == 2) next.c = who; else if (seat == 3) next.d = who;
            return next;
        }

        public int IndexOf(ulong who)
        {
            if (who == Free) return -1;
            for (int i = 0; i < Count; i++) if (Get(i) == who) return i;
            return -1;
        }

        public int FirstFree() { for (int i = 0; i < Count; i++) if (Get(i) == Free) return i; return -1; }
        public int Occupants { get { int n = 0; for (int i = 0; i < Count; i++) if (Get(i) != Free) n++; return n; } }
        public bool Equals(VehicleSeats other) => a == other.a && b == other.b && c == other.c && d == other.d;
        public override bool Equals(object obj) => obj is VehicleSeats other && Equals(other);
        public override int GetHashCode() => a.GetHashCode() ^ (b.GetHashCode() * 31) ^ (c.GetHashCode() * 17) ^ (d.GetHashCode() * 7);

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref a); serializer.SerializeValue(ref b); serializer.SerializeValue(ref c); serializer.SerializeValue(ref d);
        }
    }

    /// <summary>
    /// Cars at a HANGOUT (HangoutRules): arcade driving, who may get in, and what a car does to a friend standing in its
    /// way. The host drives the physics; these are the numbers and the small decisions, kept pure so they can be tested.
    /// </summary>
    public static class VehicleRules
    {
        public const float MaxForward = 22f, MaxReverse = 7f;                // m/s (about 80 and 25 km/h)
        public const float Accel = 9f, ReverseAccel = 6.3f, BrakeDecel = 20f, HandbrakeDecel = 13f, Coast = 3.2f;
        public const float MaxYawRate = 100f, SteerSpeedRef = 4.5f, FastSteerKeep = .5f;   // degrees per second at full lock
        public const float Grip = 7.5f, HandbrakeGrip = 1.1f;
        /// <summary>Driver input older than this is dropped (the car coasts rather than keep its last throttle).</summary>
        public const float InputStaleSeconds = .5f;
        /// <summary>A passenger can get in at most this fast; a stopped-enough car is the only one you can board.</summary>
        public const float BoardMaxSpeed = 5f;
        public const float ReachToDoor = 2.6f;
        /// <summary>Stepping out of a car going faster than this throws you.</summary>
        public const float BailOutSpeed = 9f;
        public const float BailOutLaunchScale = .55f, BailOutUp = 3f;
        /// <summary>A moving car launches whoever it hits; below this speed it only nudges them.</summary>
        public const float RamMinSpeed = 4.5f;
        public const float RamCooldownSeconds = 1.1f;
        public const float RamLaunchMin = 6f, RamLaunchMax = 17f, RamLaunchUp = 3.6f;
        /// <summary>An empty car left to drift this far below the map comes home.</summary>
        public const float FallRespawnY = -25f;
        /// <summary>The open world has valleys under its bridges: a car only counts as fallen much further down.</summary>
        public static float FallY(bool world) => world ? HangoutWorldLayout.FallY : FallRespawnY;

        /// <summary>
        /// The open world (HangoutWorldLayout): the same cars with a long top end, so the three-minute roads are a drive. Full
        /// pull up to the single-map top speed, then it tails off: about ten seconds and 290 m from a standstill to 40 m/s.
        /// Steering eases back further at speed so a flat-out car holds its lane.
        /// </summary>
        public const float WorldMaxForward = 40f, WorldFastSteerKeep = .28f;
        public const float WorldAccelMid = 3.5f, WorldAccelTop = 1.8f, WorldMidSpeed = 32f;
        /// <summary>Headlights reach further at speed in the open world: range and intensity from standstill to top speed.</summary>
        public const float WorldLightRangeSlow = 24f, WorldLightRangeFast = 46f, WorldLightSlow = 5f, WorldLightFast = 7f;

        public static float TopSpeed(bool world) => world ? WorldMaxForward : MaxForward;

        /// <summary>Forward pull at a speed: the single-map number, or the open world's tailing-off curve.</summary>
        public static float Acceleration(float speed, bool world) =>
            !world || speed < MaxForward ? Accel : speed < WorldMidSpeed ? WorldAccelMid : WorldAccelTop;

        /// <summary>Speed along the car's heading after one physics step.</summary>
        public static float ForwardStep(float speed, float throttle, bool handbrake, float dt) => ForwardStep(speed, throttle, handbrake, dt, false);

        public static float ForwardStep(float speed, float throttle, bool handbrake, float dt, bool world)
        {
            throttle = Mathf.Clamp(throttle, -1f, 1f);
            float target = throttle >= 0f ? throttle * TopSpeed(world) : throttle * MaxReverse;
            float rate;
            if (Mathf.Abs(throttle) < .05f) { target = 0f; rate = Coast; }
            else if (speed * throttle < 0f) rate = BrakeDecel;                      // pushing against the way it rolls: brakes
            else rate = throttle > 0f ? Acceleration(speed, world) : ReverseAccel;
            if (handbrake) { target = 0f; rate = Mathf.Max(rate, HandbrakeDecel); }
            return Mathf.MoveTowards(speed, target, rate * Mathf.Max(0f, dt));
        }

        /// <summary>Turn rate in degrees per second: none standing still, full lock at a walking pace, eased back when fast.</summary>
        public static float YawRate(float speed, float steer) => YawRate(speed, steer, false);

        public static float YawRate(float speed, float steer, bool world)
        {
            float rolling = Mathf.Clamp01(Mathf.Abs(speed) / SteerSpeedRef);
            float fast = Mathf.Lerp(1f, world ? WorldFastSteerKeep : FastSteerKeep, Mathf.Clamp01(Mathf.Abs(speed) / TopSpeed(world)));
            // Reversing flips the wheel, as it does in a real car.
            return Mathf.Clamp(steer, -1f, 1f) * MaxYawRate * rolling * fast * (speed < 0f ? -1f : 1f);
        }

        /// <summary>Sideways speed after one step: tyres bite hard, the handbrake lets the tail swing.</summary>
        public static float LateralStep(float lateral, bool handbrake, float dt) =>
            lateral * Mathf.Exp(-(handbrake ? HandbrakeGrip : Grip) * Mathf.Max(0f, dt));

        /// <summary>Throttle from the stick's up and down plus the pedals (touch GAS and REVERSE, a pad's triggers); both together cancel.</summary>
        public static float Throttle(float stickY, bool gas, bool reverse) =>
            Mathf.Clamp((float.IsNaN(stickY) ? 0f : stickY) + (gas ? 1f : 0f) - (reverse ? 1f : 0f), -1f, 1f);

        public static bool CanBoard(float speed, int freeSeat) => freeSeat >= 0 && Mathf.Abs(speed) <= BoardMaxSpeed;

        /// <summary>Stepping out fast throws you along the way the car was going.</summary>
        public static bool BailsOut(float speed) => Mathf.Abs(speed) > BailOutSpeed;
        public static float BailOutSpeedFor(float speed) => Mathf.Abs(speed) * BailOutLaunchScale;

        public static bool Rams(float speed) => Mathf.Abs(speed) >= RamMinSpeed;
        public static float RamLaunchSpeed(float speed) => Mathf.Clamp(Mathf.Abs(speed) * .85f, RamLaunchMin, RamLaunchMax);

        /// <summary>How hard a driven car jolts the camera of whoever it hits, 0..1.</summary>
        public static float Jolt(float speed) => Mathf.Clamp01(Mathf.Abs(speed) / MaxForward);

        /// <summary>The engine's revs, 0..1 of the active top speed (the pitch and the speedometer scale with it).</summary>
        public static float Revs(float speed, bool world) => Mathf.Clamp01(Mathf.Abs(speed) / TopSpeed(world));

        /// <summary>Headlight reach and brightness at a speed (the open world lengthens them; a single map keeps 24 m at 5).</summary>
        public static float LightRange(float speed, bool world) => world ? Mathf.Lerp(WorldLightRangeSlow, WorldLightRangeFast, Revs(speed, true)) : WorldLightRangeSlow;
        public static float LightIntensity(float speed, bool world) => world ? Mathf.Lerp(WorldLightSlow, WorldLightFast, Revs(speed, true)) : WorldLightSlow;

        /// <summary>Whether a stale driver input still counts.</summary>
        public static bool InputFresh(float ageSeconds) => ageSeconds >= 0f && ageSeconds <= InputStaleSeconds;

        /// <summary>
        /// Seat offsets in the car's frame (x right, z forward), at the given half-width and length. Driver front-left,
        /// the rest around them. Only used for where a rider's hidden body sits and where they climb out.
        /// </summary>
        public static Vector3 SeatOffset(int seat, float halfWidth, float length)
        {
            float x = halfWidth * .45f, front = length * .12f, back = -length * .14f;
            switch (seat)
            {
                case 0: return new Vector3(-x, 0f, front);
                case 1: return new Vector3(x, 0f, front);
                case 2: return new Vector3(-x, 0f, back);
                default: return new Vector3(x, 0f, back);
            }
        }

        /// <summary>
        /// The doors a rider steps out of, in the order to try them: the side their seat is on first, then the other side,
        /// then the back and the front. Offsets are in the car's frame, outside the body.
        /// </summary>
        public static Vector3 ExitOffset(int seat, int attempt, float halfWidth, float length)
        {
            float side = seat % 2 == 0 ? -1f : 1f, gap = .95f;
            switch (attempt)
            {
                case 0: return new Vector3(side * (halfWidth + gap), 0f, SeatOffset(seat, halfWidth, length).z);
                case 1: return new Vector3(-side * (halfWidth + gap), 0f, SeatOffset(seat, halfWidth, length).z);
                case 2: return new Vector3(0f, 0f, -(length * .5f + gap));
                default: return new Vector3(0f, 0f, length * .5f + gap);
            }
        }

        public const int ExitAttempts = 4;

        /// <summary>How many cars to put out at the start of a hangout.</summary>
        public static int CarsFor(int players) => Mathf.Clamp(2 + players / 2, 3, 5);

        /// <summary>A phone or tablet hosting puts out fewer (each is a physics body and a few thousand triangles): two or three.</summary>
        public static int CarsFor(int players, bool phone) => phone ? Mathf.Clamp(CarsFor(players) - 1, 2, 3) : CarsFor(players);
    }
}
