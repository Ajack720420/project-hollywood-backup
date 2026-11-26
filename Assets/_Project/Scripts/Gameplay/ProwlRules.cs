using System.Collections.Generic;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// AI Diddy's prowl: a guest he has left alone too long draws him to their part of the map. Written after a Cristal Lake
    /// playtest (2026-11-22) where the player took photo after photo in one corner and never met Diddy until the very end: he
    /// had been busy with the bot guests across the lake the whole match, so the person playing felt no threat at all.
    ///
    /// Every guest builds up calm while Diddy is further than <see cref="NearRadius"/> and has not seen them; Diddy close or a
    /// sighting resets it. Once a guest's calm passes the difficulty's <see cref="CalmLimit"/>, and he isn't busy with someone
    /// in sight, he gets a lead somewhere near them (<see cref="Offset"/>: never on top of them) that is worth the walk from
    /// anywhere on the map, and goes to search round it. He doesn't know where they are, only the area, so a guest who stays
    /// quiet in cover can still slip him. With a person among the guests he prowls only for people (bots don't need the
    /// fear); with none (benchmarks), for bots. After a nudge the guest's calm drops to <see cref="AfterNudgeShare"/> of the
    /// limit, so a guest he fails to find draws him back again sooner.
    /// </summary>
    public static class ProwlRules
    {
        /// <summary>Diddy this close (flat, about the same floor) counts as being around: the guest feels him (heartbeat 15 m,
        /// heard 22 m) or soon will.</summary>
        public const float NearRadius = 30f;
        /// <summary>A guest more than this far below or above him is somewhere else (a cellar, the fire tower's cab).</summary>
        public const float SameFloor = 4f;
        /// <summary>A guest's calm after a nudge, as a share of the limit.</summary>
        public const float AfterNudgeShare = .45f;
        /// <summary>No prowl within this long of last seeing anyone: he searches where they vanished first.</summary>
        public const float QuietAfterSighting = 6f;
        /// <summary>Each unsent photo on a guest's phone counts as this many seconds more calm: the one stacking evidence is
        /// the one he comes for.</summary>
        public const float PhotoPullSeconds = 15f;
        /// <summary>At most one prowl this often (two guests due at once gave him two leads 0.4 s apart).</summary>
        public const float MinGapSeconds = 20f;
        /// <summary>Once this close to the prowl lead he walks in instead of running (stalks the last stretch).</summary>
        public const float StalkFrom = 22f;

        /// <summary>Seconds of calm before he comes looking.</summary>
        public static float CalmLimit(SoloDifficulty difficulty) => difficulty switch
        {
            SoloDifficulty.Easy => 120f,
            SoloDifficulty.Hard => 55f,
            SoloDifficulty.Nightmare => 40f,
            // 70 s: on Cristal Lake a parked player then first meets him at ~80-140 s (the walk there is most of it).
            _ => 70f,
        };

        /// <summary>How far from the guest his lead lands (min, max): rough on Easy, close on Nightmare.</summary>
        public static Vector2 Offset(SoloDifficulty difficulty) => difficulty switch
        {
            SoloDifficulty.Easy => new Vector2(14f, 22f),
            SoloDifficulty.Hard => new Vector2(6f, 12f),
            SoloDifficulty.Nightmare => new Vector2(4f, 9f),
            _ => new Vector2(9f, 16f),
        };

        public static bool Near(Vector3 diddy, Vector3 guest) =>
            Mathf.Abs(diddy.y - guest.y) < SameFloor && EvidencePacingRules.Flat(diddy, guest) <= NearRadius;

        /// <summary>One step of a guest's calm.</summary>
        public static float Step(float calm, float dt, bool diddyNear, bool seen) => diddyNear || seen ? 0f : calm + Mathf.Max(0f, dt);

        /// <summary>
        /// The guest to prowl for (an index), or -1: the calmest past the limit, unsent photos counting extra. People only
        /// when any eligible guest is a person.
        /// </summary>
        public static int Pick(IReadOnlyList<float> calm, IReadOnlyList<int> photos, IReadOnlyList<bool> human, IReadOnlyList<bool> eligible, float limit)
        {
            bool anyHuman = false;
            for (int i = 0; i < calm.Count; i++) if (eligible[i] && human[i]) anyHuman = true;
            int best = -1; float bestScore = float.NegativeInfinity;
            for (int i = 0; i < calm.Count; i++)
            {
                if (!eligible[i] || calm[i] < limit || (anyHuman && !human[i])) continue;
                float score = calm[i] + PhotoPullSeconds * Mathf.Max(0, photos[i]);
                if (score > bestScore) { bestScore = score; best = i; }
            }
            return best;
        }

        /// <summary>Where the lead lands: on a ring round the guest (u picks the radius, v the bearing, both in [0, 1)).</summary>
        public static Vector3 Guess(Vector3 guest, SoloDifficulty difficulty, float u, float v)
        {
            var range = Offset(difficulty);
            float r = Mathf.Lerp(range.x, range.y, Mathf.Clamp01(u)), a = v * Mathf.PI * 2f;
            return guest + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
        }
    }
}
