using System;
using Unity.Netcode;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// Which of the map's party NPCs (AmbientNpc) are down at a hangout, as one bit each in order of HangoutNpcs.Ordered. The
    /// host owns it (MatchStateNetwork.HangoutNpcsDown) and every peer reads it, so a late joiner sees the same people on the floor.
    /// </summary>
    public struct HangoutNpcMask : INetworkSerializable, IEquatable<HangoutNpcMask>
    {
        public ulong a, b, c, d;

        public bool Get(int index)
        {
            if (!HangoutNpcRules.Valid(index)) return false;
            return (Word(index) >> (index & 63) & 1UL) != 0;
        }

        public HangoutNpcMask With(int index, bool down)
        {
            if (!HangoutNpcRules.Valid(index)) return this;
            ulong bit = 1UL << (index & 63);
            var copy = this;
            switch (index >> 6)
            {
                case 0: copy.a = down ? a | bit : a & ~bit; break;
                case 1: copy.b = down ? b | bit : b & ~bit; break;
                case 2: copy.c = down ? c | bit : c & ~bit; break;
                default: copy.d = down ? d | bit : d & ~bit; break;
            }
            return copy;
        }

        private ulong Word(int index)
        {
            switch (index >> 6) { case 0: return a; case 1: return b; case 2: return c; default: return d; }
        }

        public bool Any => (a | b | c | d) != 0;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref a);
            serializer.SerializeValue(ref b);
            serializer.SerializeValue(ref c);
            serializer.SerializeValue(ref d);
        }

        public bool Equals(HangoutNpcMask other) => a == other.a && b == other.b && c == other.c && d == other.d;
        public override bool Equals(object obj) => obj is HangoutNpcMask other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(a, b, c, d);
    }

    /// <summary>
    /// Shooting the party crowd at a hangout. The NPCs are local, collider-less actors, so the host tests each bullet against a
    /// standing capsule at every NPC's feet; a hit puts them down for a while, and they get back up on their own.
    /// </summary>
    public static class HangoutNpcRules
    {
        /// <summary>How many NPCs one map can have (the mask's size); extras past it are simply not shootable.</summary>
        public const int Capacity = 256;
        /// <summary>The standing capsule a bullet is tested against: radius and total height from the feet.</summary>
        public const float Radius = .36f, Height = 1.78f;
        /// <summary>A person shot down stays down this long, then gets back up where they fell.</summary>
        public const float DownSeconds = 40f;
        /// <summary>The fall takes this long before they lie still.</summary>
        public const float FallSeconds = 1.1f;

        public static bool Valid(int index) => index >= 0 && index < Capacity;

        /// <summary>
        /// How far along the ray the bullet meets the NPC standing at <paramref name="feet"/>, or -1 for a miss. The bullet is a line
        /// of <paramref name="bulletRadius"/> thickness from <paramref name="origin"/> along <paramref name="direction"/> for up to <paramref name="range"/>.
        /// </summary>
        public static float RayDistance(Vector3 origin, Vector3 direction, float range, Vector3 feet, float bulletRadius = 0f)
        {
            if (range <= 0f || direction.sqrMagnitude < 1e-8f) return -1f;
            Vector3 d = direction.normalized;
            Vector3 bottom = feet + Vector3.up * Radius, top = feet + Vector3.up * Mathf.Max(Radius, Height - Radius);
            // Closest approach of the bullet segment (origin to origin + d * range) to the capsule's spine.
            Vector3 u = d * range, v = top - bottom, w = origin - bottom;
            float a = Vector3.Dot(u, u), b = Vector3.Dot(u, v), c = Vector3.Dot(v, v), dd = Vector3.Dot(u, w), e = Vector3.Dot(v, w);
            float denom = a * c - b * b, s, t;
            if (denom < 1e-6f) { s = 0f; t = c > 1e-6f ? Mathf.Clamp(e / c, 0f, 1f) : 0f; }
            else
            {
                s = Mathf.Clamp((b * e - c * dd) / denom, 0f, 1f);
                t = (b * s + e) / c;
            }
            if (t < 0f) { t = 0f; s = Mathf.Clamp(-dd / a, 0f, 1f); }
            else if (t > 1f) { t = 1f; s = Mathf.Clamp((b - dd) / a, 0f, 1f); }
            Vector3 onRay = origin + u * s, onSpine = bottom + v * t;
            float reach = Radius + Mathf.Max(0f, bulletRadius);
            float miss = (onRay - onSpine).magnitude;
            if (miss > reach) return -1f;
            // Back up from the closest point to where the line first enters the capsule's width.
            float along = s * range - Mathf.Sqrt(Mathf.Max(0f, reach * reach - miss * miss));
            return Mathf.Clamp(along, 0f, range);
        }

        /// <summary>
        /// Which fall clip to play: away from where the shot came from. <paramref name="toShooter"/> is the shooter's position
        /// relative to the NPC in the NPC's own space (x right, z forward).
        /// </summary>
        public static string DeathClip(Vector3 toShooter)
        {
            if (Mathf.Abs(toShooter.z) >= Mathf.Abs(toShooter.x)) return toShooter.z >= 0f ? "death_back" : "death_fwd";
            return toShooter.x >= 0f ? "death_left" : "death_right";
        }

        /// <summary>Where a fall is: 0 at the start to 1 once they are lying still.</summary>
        public static float FallProgress(float secondsSinceDown) => Mathf.Clamp01(secondsSinceDown / FallSeconds);

        /// <summary>The index of the first NPC the bullet meets (the nearest one), or -1.</summary>
        public static int FirstHit(Vector3 origin, Vector3 direction, float range, System.Collections.Generic.IReadOnlyList<Vector3> feet,
            Func<int, bool> shootable, float bulletRadius, out float distance)
        {
            int best = -1; distance = range;
            for (int i = 0; i < feet.Count && i < Capacity; i++)
            {
                if (shootable != null && !shootable(i)) continue;
                float hit = RayDistance(origin, direction, distance, feet[i], bulletRadius);
                if (hit >= 0f && hit <= distance) { distance = hit; best = i; }
            }
            return best;
        }

        /// <summary>The index of the nearest NPC within a melee swing's reach and sweep angle, or -1.</summary>
        public static int FirstMeleeHit(Vector3 from, Vector3 swingDirection, float reach,
            System.Collections.Generic.IReadOnlyList<Vector3> feet, Func<int, bool> targetable)
        {
            int best = -1; float bestDist = float.MaxValue;
            for (int i = 0; i < feet.Count && i < Capacity; i++)
            {
                Vector3 pos = feet[i];
                if (!MeleeAssistRules.InSweep(from, swingDirection, pos, reach, false)) continue;
                if (targetable != null && !targetable(i)) continue;
                Vector2 flat = new Vector2(pos.x - from.x, pos.z - from.z);
                float dist = flat.magnitude;
                if (dist < bestDist) { bestDist = dist; best = i; }
            }
            return best;
        }
    }
}
