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
            if (!s_dirty) return;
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

        /// <summary>Whether the host has this NPC down right now (only during a live hangout).</summary>
        public static bool IsDown(AmbientNpc npc)
        {
            var match = MatchStateNetwork.Instance;
            if (!MatchStateNetwork.HangoutLive || match == null || !match.IsSpawned) return false;
            return match.HangoutNpcsDown.Value.Get(IndexOf(npc));
        }

        /// <summary>Every peer: the host says this person just went down from a shot fired at <paramref name="shooter"/>'s side.</summary>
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
            // A phone puts the extras and the far crowd away, so a phone host can't see them to shoot them either.
            return HangoutNpcRules.FirstHit(origin, direction, limit, s_feet,
                i => !mask.Get(i) && s_ordered[i] != null && s_ordered[i].isActiveAndEnabled && !s_ordered[i].FarHidden, bulletRadius, out distance);
        }
    }
}
