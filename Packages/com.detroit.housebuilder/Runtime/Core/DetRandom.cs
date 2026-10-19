using System;
using System.Collections.Generic;

namespace DetroitHouseBuilder
{
    /// <summary>
    /// Deterministic PCG32 random stream. Same seed => same sequence on every platform,
    /// .NET version and Unity version (System.Random / UnityEngine.Random are not used).
    /// </summary>
    [Serializable]
    public sealed class DetRandom
    {
        ulong _state;
        const ulong Inc = 1442695040888963407UL;

        public DetRandom(uint seed)
        {
            _state = 0UL;
            NextUInt();
            _state += seed;
            NextUInt();
        }

        public uint NextUInt()
        {
            ulong old = _state;
            _state = unchecked(old * 6364136223846793005UL + Inc);
            uint xorshifted = (uint)(((old >> 18) ^ old) >> 27);
            int rot = (int)(old >> 59);
            return (xorshifted >> rot) | (xorshifted << ((-rot) & 31));
        }

        /// <summary>Uniform float in [0, 1).</summary>
        public float Value => (NextUInt() >> 8) * (1f / 16777216f);

        public float Range(float min, float max) => min + (max - min) * Value;

        /// <summary>Uniform int in [min, maxExclusive).</summary>
        public int Range(int min, int maxExclusive)
        {
            if (maxExclusive <= min) return min;
            return min + (int)(NextUInt() % (uint)(maxExclusive - min));
        }

        public bool Chance(float p) => Value < p;

        public T Pick<T>(IList<T> items) => items[Range(0, items.Count)];

        public int WeightedIndex(IList<float> weights)
        {
            float total = 0f;
            for (int i = 0; i < weights.Count; i++) total += Math.Max(0f, weights[i]);
            if (total <= 0f) return 0;
            float r = Value * total;
            for (int i = 0; i < weights.Count; i++)
            {
                r -= Math.Max(0f, weights[i]);
                if (r < 0f) return i;
            }
            return weights.Count - 1;
        }

        public T Weighted<T>(IList<T> items, IList<float> weights) => items[WeightedIndex(weights)];

        /// <summary>Standard normal via Box-Muller.</summary>
        public float Gaussian()
        {
            float u1 = Math.Max(1e-7f, Value);
            float u2 = Value;
            return (float)(Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2));
        }

        /// <summary>Stable 32-bit hash for deriving sub-seeds (FNV-1a + avalanche).</summary>
        public static uint Hash(uint seed, string salt)
        {
            unchecked
            {
                uint h = 2166136261u ^ seed;
                for (int i = 0; i < salt.Length; i++)
                {
                    h ^= salt[i];
                    h *= 16777619u;
                }
                h ^= h >> 16; h *= 0x85ebca6bu;
                h ^= h >> 13; h *= 0xc2b2ae35u;
                h ^= h >> 16;
                return h;
            }
        }

        public static uint Hash(uint seed, string salt, int index) => Hash(Hash(seed, salt), index.ToString());

        /// <summary>A child stream for an independent sub-task (does not advance this stream).</summary>
        public DetRandom Fork(string salt) => new DetRandom(Hash((uint)(_state >> 16), salt));
    }
}
