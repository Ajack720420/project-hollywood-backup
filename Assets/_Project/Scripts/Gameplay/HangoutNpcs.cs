using System.Collections.Generic;
using ProjectHollywood.Networking;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// The map's party NPCs (AmbientNpc) as a numbered list that is the same on every peer, so the host can say "number 7 is
    /// down" and everyone lays out the same person. They are scene objects placed by the map builders and never move, so sorting
    /// them by where they stand (then name) gives every peer the same order without sending anything.
    /// </summary>
    public static class HangoutNpcs
    {
        private static readonly List<AmbientNpc> s_all = new List<AmbientNpc>();
        private static readonly List<AmbientNpc> s_ordered = new List<AmbientNpc>();
        private static readonly Dictionary<AmbientNpc, int> s_index = new Dictionary<AmbientNpc, int>();
        private static readonly List<Vector3> s_feet = new List<Vector3>();
        private static bool s_dirty = true;

        public static void Register(AmbientNpc npc) { if (npc != null && !s_all.Contains(npc)) { s_all.Add(npc); s_dirty = true; } }
        public static void Unregister(AmbientNpc npc) { if (s_all.Remove(npc)) s_dirty = true; }

        public static IReadOnlyList<AmbientNpc> Ordered { get { Sort(); return s_ordered; } }

        /// <summary>This NPC's place in the shared list, or -1.</summary>
        public static int IndexOf(AmbientNpc npc)
        {
            Sort();
            return npc != null && s_index.TryGetValue(npc, out int index) ? index : -1;
        }

        public static AmbientNpc At(int index)
        {
            Sort();
            return index >= 0 && index < s_ordered.Count ? s_ordered[index] : null;
        }

        private static void Sort()
        {
            if (!s_dirty)
            {
                for (int i = 0; i < s_ordered.Count; i++) if (s_ordered[i] == null) { s_dirty = true; break; }
                if (!s_dirty) return;
            }
            s_dirty = false;
            s_all.RemoveAll(n => n == null);
            s_ordered.Clear(); s_ordered.AddRange(s_all);
            s_ordered.Sort((a, b) =>
            {
                Vector3 p = a.transform.position, q = b.transform.position;
                int c = Mathf.RoundToInt(p.x * 50f).CompareTo(Mathf.RoundToInt(q.x * 50f));
                if (c == 0) c = Mathf.RoundToInt(p.z * 50f).CompareTo(Mathf.RoundToInt(q.z * 50f));
                if (c == 0) c = Mathf.RoundToInt(p.y * 50f).CompareTo(Mathf.RoundToInt(q.y * 50f));
                return c != 0 ? c : string.CompareOrdinal(a.name, b.name);
            });
            s_index.Clear();
            for (int i = 0; i < s_ordered.Count; i++) s_index[s_ordered[i]] = i;
        }

        /// <summary>Whether the host has this NPC down right now (in hangout mode or a playing match).</summary>
        public static bool IsDown(AmbientNpc npc)
        {
            var match = MatchStateNetwork.Instance;
            if (match == null || !match.IsSpawned || match.Phase.Value != MatchPhase.Playing) return false;
            return match.HangoutNpcsDown.Value.Get(IndexOf(npc));
        }

        /// <summary>Every peer: the host says this person just went down from a hit from <paramref name="shooter"/>'s side.</summary>
        public static void Fell(int index, Vector3 shooter)
        {
            var npc = At(index);
            if (npc != null) npc.Shot(shooter);
        }

        /// <summary>Host: the first standing NPC this bullet meets before <paramref name="limit"/> metres, or -1.</summary>
        public static int FindHit(Vector3 origin, Vector3 direction, float limit, float bulletRadius, out float distance)
        {
            Sort();
            var mask = MatchStateNetwork.Instance != null ? MatchStateNetwork.Instance.HangoutNpcsDown.Value : default;
            s_feet.Clear();
            for (int i = 0; i < s_ordered.Count; i++) s_feet.Add(s_ordered[i] != null ? s_ordered[i].transform.position : new Vector3(0f, -1000f, 0f));
            // Check gameObject.activeInHierarchy (not enabled) because headless servers disable AmbientNpc visual LateUpdate.
            return HangoutNpcRules.FirstHit(origin, direction, limit, s_feet,
                i => !mask.Get(i) && s_ordered[i] != null && s_ordered[i].gameObject.activeInHierarchy && !s_ordered[i].FarHidden, bulletRadius, out distance);
        }

        /// <summary>Host: the nearest standing NPC inside a melee swing with shoulder-height line of sight (clears counters), or -1.</summary>
        public static int FindMeleeHit(Vector3 from, Vector3 swingDirection, float reach, Transform attacker, out Vector3 hitPoint)
        {
            hitPoint = default;
            Sort();
            var mask = MatchStateNetwork.Instance != null ? MatchStateNetwork.Instance.HangoutNpcsDown.Value : default;
            s_feet.Clear();
            for (int i = 0; i < s_ordered.Count; i++) s_feet.Add(s_ordered[i] != null ? s_ordered[i].transform.position : new Vector3(0f, -1000f, 0f));
            Vector3 eye = from + Vector3.up * 1.35f;
            int pick = HangoutNpcRules.FirstMeleeHit(from, swingDirection, reach, s_feet, i =>
            {
                var npc = s_ordered[i];
                if (mask.Get(i) || npc == null || !npc.gameObject.activeInHierarchy || npc.FarHidden) return false;
                return GameplayPhysics.HasLineOfSight(eye, npc.transform.position + Vector3.up * 1.35f, attacker, null);
            });
            if (pick >= 0) hitPoint = s_ordered[pick].transform.position + Vector3.up * 1.15f;
            return pick;
        }
    }
}
