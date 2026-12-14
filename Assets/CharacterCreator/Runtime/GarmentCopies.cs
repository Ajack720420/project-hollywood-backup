using System.Collections.Generic;
using UnityEngine;

namespace SlopCreator.Characters
{
    /// <summary>
    /// The garment copies an outfit wears, shared by the characters in the same look (2026-12-05, work/spawn_share/STATUS.md). A top under
    /// outerwear wears a copy without the triangles the outerwear covers (<see cref="LayerTrim"/>), trousers under a top a copy tucked in
    /// under it (<see cref="LayerTuck"/>), a hoodie under long hair a copy without its hood (<see cref="HoodTrim"/>), and any other mesh of
    /// such a garment a plain copy (<see cref="CharacterOutfit"/> attaches every renderer of the garment with a mesh of its own). Each copy
    /// is made from the garment's mesh and measurements cached per garment pair, nothing of the character's, yet every character made its
    /// own: ~50 ms and ~25 MB per character in a jacket over a hoodie. Now there is ONE per (garment mesh, what it is worn under / tucked
    /// under, hood left out) and the measurements it was made from (compared by IDENTITY: a measurement dropped from its cache and made
    /// again makes a new copy, as before), built by the same statements as before, so the same bits as a copy of one's own. A copy is
    /// counted by the renderers wearing it (<see cref="OwnedMesh"/> gives it back: <see cref="Release"/>); the last
    /// <see cref="IdleCopies"/> nobody wears stay for the next character in that look; <see cref="ReleaseUnused"/>
    /// (SlopCharacters.ReleaseUnused) lets them go.
    /// Never write into a worn garment's mesh: other characters may wear it. A cache keyed by a worn garment's mesh whose answer depends
    /// on the character must key a shared copy per renderer as well, as each character had its own copy before (NecklaceFit does).
    /// </summary>
    public static class GarmentCopies
    {
        /// <summary>How many copies no character wears any more stay for the next character in that look (a character's layered pieces
        /// are 1-3 copies of 2-19 MB: one or two characters despawned and spawned again; 0 = destroy each as soon as no one wears it).
        /// <see cref="ReleaseUnused"/> lets them go now.</summary>
        public static int IdleCopies = 4;

        readonly struct Key : System.IEquatable<Key>
        {
            readonly EntityId source, under, cover;
            readonly bool layered, hood;

            public Key(Mesh source, GameObject under, GameObject cover, bool layered, bool hood)
            {
                this.source = source.GetEntityId();
                this.under = under != null ? under.GetEntityId() : EntityId.None;
                this.cover = cover != null ? cover.GetEntityId() : EntityId.None;
                this.layered = layered;
                this.hood = hood;
            }

            public bool Equals(Key o) => source == o.source && under == o.under && cover == o.cover && layered == o.layered && hood == o.hood;
            public override bool Equals(object o) => o is Key k && Equals(k);
            public override int GetHashCode() => System.HashCode.Combine(source, under, cover, layered, hood);
        }

        sealed class Entry
        {
            public Mesh mesh;
            public EntityId id;   // the copy's own (read while it lives)
            public Key key;
            /// <summary>The measurements it was made from: LayerTrim's kept triangles, LayerTuck's tuck, HoodTrim's trim (or null).</summary>
            public object kept, tuck, hood;
            public int users;
            public long used;
            /// <summary>Still the copy for its key in <see cref="Listed"/> (an unlisted one goes when its last wearer does).</summary>
            public bool listed;
        }

        static readonly Dictionary<Key, Entry> Listed = new Dictionary<Key, Entry>();
        static readonly Dictionary<EntityId, Entry> ByMesh = new Dictionary<EntityId, Entry>();
        static long _clock;

        /// <summary>Copies alive now: how many, how many are worn and by how many renderers, how many are idle.</summary>
        public static (int copies, int worn, int wearers, int idle) Stats
        {
            get
            {
                int n = 0, worn = 0, wearers = 0, idle = 0;
                foreach (var e in ByMesh.Values)
                {
                    if (e.mesh == null) continue;
                    n++;
                    if (e.users > 0) { worn++; wearers += e.users; }
                    else idle++;
                }
                return (n, worn, wearers, idle);
            }
        }

        /// <summary>Whether <paramref name="mesh"/> is one of the shared copies.</summary>
        public static bool IsShared(Mesh mesh) => mesh != null && ByMesh.ContainsKey(mesh.GetEntityId());

        /// <summary>
        /// The mesh one renderer of a garment wears in an outfit (CharacterOutfit's attach): the copy of <paramref name="source"/> without
        /// what <paramref name="under"/> covers (<paramref name="kept"/>, LayerTrim), tucked in under <paramref name="cover"/>
        /// (<paramref name="tuck"/>, LayerTuck), without the hood (<paramref name="hood"/>, HoodTrim; after the trim when both), or a
        /// plain copy when none applies. The copy made from these measurements already (counted once more) or a new one; null without a
        /// source mesh (the renderer is left out). The renderer gives it back with <see cref="Release"/> (OwnedMesh).
        /// </summary>
        internal static Mesh Wear(Mesh source, GameObject under, int[][] kept, GameObject cover, bool layered, LayerTuck.Tuck tuck, HoodTrim.Trim hood)
        {
            if (source == null) return null;
            var key = new Key(source, kept != null ? under : null, tuck != null ? cover : null, tuck != null && layered, hood != null);
            if (Listed.TryGetValue(key, out var e))
            {
                if (e.mesh != null && ReferenceEquals(e.kept, kept) && ReferenceEquals(e.tuck, tuck) && ReferenceEquals(e.hood, hood))
                {
                    e.users++;
                    e.used = ++_clock;
                    return e.mesh;
                }
                Unlist(e);   // destroyed elsewhere, or made from a measurement since dropped and made again: a new copy takes the key
            }
            var mesh = Build(source, kept, tuck, hood);
            e = new Entry { mesh = mesh, id = mesh.GetEntityId(), key = key, kept = kept, tuck = tuck, hood = hood, users = 1, used = ++_clock, listed = true };
            Listed[key] = e;
            ByMesh[e.id] = e;
            Trim();
            return mesh;
        }

        /// <summary>The copy, made by the statements every character ran for its own until 2026-12-05, in their order.</summary>
        static Mesh Build(Mesh source, int[][] kept, LayerTuck.Tuck tuck, HoodTrim.Trim hood)
        {
            var mesh = kept != null ? LayerTrim.Copy(source, kept) : tuck != null ? LayerTuck.Copy(source, tuck) : null;
            if (hood != null)
            {
                var cut = HoodTrim.Copy(source, mesh != null ? mesh : source, hood);
                Kill(mesh);
                mesh = cut;
            }
            if (mesh != null) return mesh;
            var plain = Object.Instantiate(source);
            plain.hideFlags = HideFlags.DontSave; // like the trimmed / tucked copies
            return plain;
        }

        /// <summary>A renderer wearing <paramref name="mesh"/> goes: true when it is a shared copy (counted down; it goes once nobody wears
        /// it and more than <see cref="IdleCopies"/> are idle, or at once when a newer copy took its key), false for any other mesh (the
        /// caller destroys its own).</summary>
        public static bool Release(Mesh mesh)
        {
            if (ReferenceEquals(mesh, null)) return false;
            Entry e = null;
            if (mesh != null) ByMesh.TryGetValue(mesh.GetEntityId(), out e);
            else
                foreach (var x in ByMesh.Values)   // destroyed elsewhere: find it by reference
                    if (ReferenceEquals(x.mesh, mesh)) { e = x; break; }
            if (e == null) return false;
            if (e.users > 0) e.users--;
            e.used = ++_clock;
            if (e.users > 0) return true;
            if (!e.listed || e.mesh == null) Kill(e);
            else Trim();
            return true;
        }

        /// <summary>Lets go of every copy no character wears (a scene change, low memory): the next character in that look makes it again.</summary>
        public static void ReleaseUnused()
        {
            int keep = IdleCopies;
            IdleCopies = 0;
            try
            {
                Trim();
            }
            finally
            {
                IdleCopies = keep;
            }
        }

        /// <summary>Destroys the idle copies used longest ago beyond <see cref="IdleCopies"/>.</summary>
        static void Trim()
        {
            int keep = Mathf.Max(0, IdleCopies);
            int idle = 0;
            foreach (var e in Listed.Values)
                if (e.users == 0) idle++;
            if (idle <= keep) return;
            var order = new List<Entry>();
            foreach (var e in Listed.Values)
                if (e.users == 0) order.Add(e);
            order.Sort((a, b) => a.used.CompareTo(b.used));
            for (int i = 0; i < order.Count && idle > keep; i++, idle--) Kill(order[i]);
        }

        /// <summary>Takes a copy off its key; one nobody wears goes now, a worn one when its last wearer lets go.</summary>
        static void Unlist(Entry e)
        {
            if (Listed.TryGetValue(e.key, out var now) && now == e) Listed.Remove(e.key);
            e.listed = false;
            if (e.users <= 0) Kill(e);
        }

        static void Kill(Entry e)
        {
            if (Listed.TryGetValue(e.key, out var now) && now == e) Listed.Remove(e.key);
            ByMesh.Remove(e.id);
            e.listed = false;
            Kill(e.mesh);
            e.mesh = null;
            e.kept = e.tuck = e.hood = null;
        }

        static void Kill(Mesh m)
        {
            if (m == null) return;
            if (Application.isPlaying) Object.Destroy(m); else Object.DestroyImmediate(m);
        }
    }
}
