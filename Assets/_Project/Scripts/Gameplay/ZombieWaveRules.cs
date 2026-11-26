using System.Collections.Generic;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// Open-world Zombie Quarantine (Sector Z) wave planning: how many hostiles a wave fields, how many may be
    /// live at once, how fast they trickle in, how tough they get, which archetype a spawn becomes and where it
    /// may appear. Pure rules so they can be tested without a session; the server (HangoutZombieArena) hands
    /// them the live state and they say what happens. Clients never run them.
    ///
    /// Written for co-op: a wave was sized for a lone fighter no matter how many friends stood in the arena,
    /// so four players mowed down a solo wave and a solo player faced a four-player horde. The server now counts
    /// the fighters inside the trigger when a wave begins and scales the wave to them (a solo wave is exactly
    /// the old wave). Spawns also kept the old habit of appearing on the nearest pad even if a player stood on
    /// it, so a fresh zombie could swipe before its scream finished; a spawn now keeps
    /// <see cref="MinSpawnDistance"/> from every fighter when any pad can.
    /// </summary>
    public static class ZombieWaveRules
    {
        /// <summary>A spawn pad keeps at least this many flat metres from the nearest fighter when any pad can.</summary>
        public const float MinSpawnDistance = 9f;
        /// <summary>Breather between a cleared wave and the next one, in seconds.</summary>
        public const float IntermissionSeconds = 4.5f;
        /// <summary>Hard ceiling on a wave's size, however many fighters show up (the pool recycles, so this is pacing, not capacity).</summary>
        public const int MaxWaveTotal = 48;
        /// <summary>Extra hostiles per extra fighter in the arena when the wave begins.</summary>
        public const int PerExtraPlayer = 3;
        /// <summary>Extra simultaneous hostiles per extra fighter, so a co-op wave presses from more sides at once.</summary>
        public const int ConcurrentPerExtraPlayer = 2;

        /// <summary>How many hostiles a wave fields in total: the old solo count plus more for a bigger squad, capped.</summary>
        public static int TotalToSpawn(int wave, int playerCount)
        {
            int w = Mathf.Max(1, wave);
            int solo = Mathf.Min(40, 6 + w * 4);
            int extra = Mathf.Max(0, Mathf.Clamp(playerCount, 1, 8) - 1) * PerExtraPlayer;
            return Mathf.Min(MaxWaveTotal, solo + extra);
        }

        /// <summary>How many hostiles may be live at once: the old solo pressure plus more for a bigger squad, never filling the pool (corpses hold slots while they fall).</summary>
        public static int MaxConcurrent(int wave, int playerCount, int poolCapacity)
        {
            int w = Mathf.Max(1, wave);
            int solo = Mathf.Min(18, 7 + w * 2);
            int extra = Mathf.Max(0, Mathf.Clamp(playerCount, 1, 8) - 1) * ConcurrentPerExtraPlayer;
            int cap = Mathf.Max(1, poolCapacity - 2);
            return Mathf.Min(cap, solo + extra);
        }

        /// <summary>Seconds between spawns while a wave is still trickling in: faster as waves climb, never a flood.</summary>
        public static float SpawnInterval(int wave) => Mathf.Max(.32f, .95f - Mathf.Max(1, wave) * .06f);

        /// <summary>Hit-point multiplier for a wave: later waves are tougher, not just longer. Wave 1 is exactly 1.</summary>
        public static float HealthScale(int wave) => Mathf.Min(1.5f, 1f + Mathf.Max(0, wave - 1) * .06f);

        /// <summary>
        /// Which archetype a spawn becomes, as a HangoutZombie.Archetype byte (Shambler 0, Runner 1, Crawler 2,
        /// Brute 3), for a roll in [0, 1). Brutes join from wave 3, Crawlers from wave 2, Runners from wave 1.
        /// </summary>
        public static byte PickArchetypeKind(int wave, float roll)
        {
            float r = Mathf.Clamp01(roll);
            if (wave >= 3 && r < .12f) return 3;
            if (wave >= 2 && r < .26f) return 2;
            if (wave >= 1 && r < (wave == 1 ? .25f : .52f)) return 1;
            return 0;
        }

        /// <summary>Flat (XZ) distance: height never makes a spawn safe or a pad far.</summary>
        public static float FlatDistance(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x, dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        /// <summary>
        /// The spawn pad to use: among pads at least minDistance from every fighter, the one
        /// furthest from its nearest fighter (so the horde arrives spread out, not stacked on one gate); when no
        /// pad is that clear, still the furthest pad. -1 when there are no pads; the first pad when there are no
        /// fighters. Ties keep the earliest pad, so the choice is deterministic for a given layout.
        /// </summary>
        public static int PickSpawnIndex(IReadOnlyList<Vector3> pads, IReadOnlyList<Vector3> fighters, float minDistance)
        {
            if (pads == null || pads.Count == 0) return -1;
            if (fighters == null || fighters.Count == 0) return 0;
            int bestSafe = -1; float bestSafeNearest = -1f;
            int bestAny = -1; float bestAnyNearest = -1f;
            for (int i = 0; i < pads.Count; i++)
            {
                float nearest = float.MaxValue;
                for (int j = 0; j < fighters.Count; j++)
                {
                    float d = FlatDistance(pads[i], fighters[j]);
                    if (d < nearest) nearest = d;
                }
                if (nearest > bestAnyNearest) { bestAnyNearest = nearest; bestAny = i; }
                if (nearest >= minDistance && nearest > bestSafeNearest) { bestSafeNearest = nearest; bestSafe = i; }
            }
            return bestSafe >= 0 ? bestSafe : bestAny;
        }
    }
}
