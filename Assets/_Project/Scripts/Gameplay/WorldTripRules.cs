using System;
using System.Text;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    public enum TripStage : byte { None = 0, Countdown = 1, Leaving = 2 }

    /// <summary>
    /// The party's trip between the open world and a map, as every peer sees it (MatchStateNetwork.WorldTrip). The road says
    /// which map: into that map from the open world, or (toWorld) back out to the end of that map's road.
    /// </summary>
    public struct WorldTripState : INetworkSerializable, IEquatable<WorldTripState>
    {
        public TripStage stage;
        public byte road;
        public bool toWorld;
        public byte secondsLeft;
        public FixedString32Bytes starter;

        public static WorldTripState Idle => default;
        public bool Active => stage != TripStage.None;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref stage); serializer.SerializeValue(ref road); serializer.SerializeValue(ref toWorld);
            serializer.SerializeValue(ref secondsLeft); serializer.SerializeValue(ref starter);
        }

        public bool Equals(WorldTripState other) =>
            stage == other.stage && road == other.road && toWorld == other.toWorld && secondsLeft == other.secondsLeft && starter.Equals(other.starter);
        public override bool Equals(object obj) => obj is WorldTripState other && Equals(other);
        public override int GetHashCode() => ((int)stage * 397) ^ (road * 31) ^ (toWorld ? 7 : 0) ^ (secondsLeft * 13) ^ starter.GetHashCode();
    }

    /// <summary>
    /// Trips between the open world and the four maps (HANGOUT_OPEN_WORLD_PLAN_2026-11-16.md section 5). Anyone in a gate's
    /// trigger starts a five-second countdown everyone sees; when it ends with somebody still at the gate, the whole party
    /// goes (Netcode keeps every peer in the host's scene, so a party can't split). Nobody left at the gate cancels it.
    /// </summary>
    public static class WorldTripRules
    {
        public const float CountdownSeconds = 5f;
        /// <summary>The gate standing empty this long during a countdown cancels it (backing out).</summary>
        public const float EmptyCancelSeconds = 1.5f;
        /// <summary>After a trip is cancelled or lands, a new one can't start for this long (no flapping at a gate).</summary>
        public const float RetrySeconds = 2f;
        /// <summary>Arrivals stand on rings round the arrival point, this far apart.</summary>
        public const float ArrivalSpacing = 2.2f;
        public const int ArrivalPerRing = 6;

        public enum Decision { Wait, Go, Cancel }

        /// <summary>The host's countdown, each frame: go when time is up with someone at the gate; cancel when it stood empty.</summary>
        public static Decision Decide(float secondsLeft, bool anyoneAtGate, float emptyFor)
        {
            if (!anyoneAtGate && emptyFor >= EmptyCancelSeconds) return Decision.Cancel;
            if (secondsLeft > 0f) return Decision.Wait;
            return anyoneAtGate ? Decision.Go : Decision.Cancel;
        }

        /// <summary>A trip can start when none is running and the last one ended a moment ago.</summary>
        public static bool CanStart(TripStage stage, float now, float retryAt) => stage == TripStage.None && now >= retryAt;

        /// <summary>Nobody new joins between the countdown's last second and the party's arrival.</summary>
        public static bool RefusesJoins(TripStage stage, int secondsLeft, bool loading) =>
            loading || stage == TripStage.Leaving || (stage == TripStage.Countdown && secondsLeft <= 1);

        public const string JoinRefused = "THE PARTY IS ON THE MOVE · TRY AGAIN IN A FEW SECONDS";
        public const string Cancelled = "TRIP CANCELLED";

        /// <summary>Where a trip goes, in capitals: a map's name, or the open world.</summary>
        public static string Destination(int road, bool toWorld)
        {
            if (toWorld) return "THE OPEN WORLD";
            var roads = HangoutWorldLayout.Roads;
            return road >= 0 && road < roads.Length ? roads[road].mapName : "THE MAP";
        }

        /// <summary>The scene a trip loads.</summary>
        public static string SceneFor(int road, bool toWorld)
        {
            if (toWorld) return HangoutWorldLayout.Scene;
            var roads = HangoutWorldLayout.Roads;
            return road >= 0 && road < roads.Length ? roads[road].mapScene : null;
        }

        public static string Countdown(int road, bool toWorld, int seconds, string starter) =>
            $"HEADING TO {Destination(road, toWorld)} IN {Mathf.Max(0, seconds)} · {Clean(starter)} IS AT THE GATE · BACK OUT TO CANCEL";

        public static string Leaving(int road, bool toWorld) => $"HEADING TO {Destination(road, toWorld)}";

        public static string Arrived(int road, bool toWorld) =>
            toWorld ? $"BACK IN THE OPEN WORLD · {HangoutWorldLayout.Roads[Mathf.Clamp(road, 0, 3)].name}" : $"WELCOME TO {Destination(road, false)} · THE OPEN WORLD GATE IS RIGHT BEHIND YOU";

        /// <summary>The loading screen's headline for a trip.</summary>
        public static string Headline(int road, bool toWorld) => toWorld ? "BACK TO THE OPEN WORLD" : "HEADING TO " + Destination(road, false);

        /// <summary>Loading-screen lines for a trip (not match tips).</summary>
        public static readonly string[] Tips =
        {
            "The open world's roads are about three minutes flat out. Floor it on the Loop.",
            "Drive or walk into a gate at the end of a road and the whole party heads to that map.",
            "Changed your mind? Back out of the gate before the countdown ends.",
            "Every map you drive to has an OPEN WORLD gate standing open. Walk out through it to come back.",
            "Lost on foot? Pause > HANGOUT > TRAVEL takes you to Four Corners or any road's end.",
            "Cars are left behind on a trip, and new ones are waiting where you arrive.",
            "The Loop's south straight is the place to see what a car will really do.",
        };

        /// <summary>Spot <paramref name="slot"/> round an arrival point: the point itself first, then rings of six.</summary>
        public static Vector3 ArrivalSpot(Vector3 centre, float yaw, int slot)
        {
            if (slot <= 0) return centre;
            int ring = (slot - 1) / ArrivalPerRing + 1, index = (slot - 1) % ArrivalPerRing;
            float angle = yaw + index * (360f / ArrivalPerRing) + (ring % 2 == 0 ? 30f : 0f);
            return centre + Quaternion.Euler(0f, angle, 0f) * Vector3.forward * (ArrivalSpacing * ring);
        }

        /// <summary>
        /// Is a point inside an upright box (centre, yaw in degrees, half size: x across, y up, z along)? Used for the gate
        /// triggers, which are checked by position on the host rather than by physics triggers.
        /// </summary>
        public static bool InBox(Vector3 point, Vector3 centre, float yaw, Vector3 half)
        {
            Vector3 d = point - centre;
            float r = -yaw * Mathf.Deg2Rad;
            float x = d.x * Mathf.Cos(r) + d.z * Mathf.Sin(r);
            float z = -d.x * Mathf.Sin(r) + d.z * Mathf.Cos(r);
            return Mathf.Abs(x) <= half.x && Mathf.Abs(d.y) <= half.y && Mathf.Abs(z) <= half.z;
        }

        /// <summary>A name short enough for the trip state (FixedString32Bytes: at most 29 bytes of UTF-8).</summary>
        public static string ShortName(string name)
        {
            string clean = string.IsNullOrWhiteSpace(name) ? "SOMEBODY" : name.Trim();
            if (clean.Length > 14) clean = clean.Substring(0, 14);
            while (clean.Length > 0 && Encoding.UTF8.GetByteCount(clean) > 29) clean = clean.Substring(0, clean.Length - 1);
            return clean.Length == 0 ? "SOMEBODY" : clean;
        }

        static string Clean(string name) => string.IsNullOrWhiteSpace(name) ? "SOMEBODY" : name.Trim().ToUpperInvariant();
    }
}
