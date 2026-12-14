using System.Collections.Generic;
using UnityEngine;

namespace SlopCreator.Characters
{
    /// <summary>Cache keys that never hold the object they stand for (see <see cref="LruCache{TKey,TValue}"/>).</summary>
    public static class AssetKey
    {
        /// <summary>The object's EntityId (EntityId.None for null).</summary>
        public static EntityId Of(Object o) => o != null ? o.GetEntityId() : EntityId.None;
    }

    /// <summary>Hash for pair keys <c>((long)lo &lt;&lt; 32) | hi</c> (mesh edges). long's own GetHashCode is lo ^ hi: a few dozen values
    /// for neighbouring vertices, so a HashSet / Dictionary of a mesh's edges goes quadratic (13.7 s for a 116k-vertex hair's edges;
    /// work/spawn_speed, 2026-12-05). Pass <see cref="Instance"/> to every such set.</summary>
    public sealed class LongKeys : IEqualityComparer<long>
    {
        public static readonly LongKeys Instance = new LongKeys();
        public bool Equals(long a, long b) => a == b;
        public int GetHashCode(long k) => (int)(((ulong)k * 0x9E3779B97F4A7C15UL) >> 32);
    }

    /// <summary>
    /// A small least-recently-used cache for what is measured on garment and hair meshes (2026-12-04, work/clothing_memory/STATUS.md).
    /// Key it by <c>Object.GetEntityId()</c>, never by the Mesh or model itself: a static dictionary keyed by an asset holds it, so
    /// Resources.UnloadUnusedAssets could never free a garment or hairstyle once it had been measured, and clothing and hair load on
    /// demand. Past <see cref="Capacity"/> entries the one used longest ago goes (measured again if it is worn again). Main thread only.
    /// </summary>
    public sealed class LruCache<TKey, TValue>
    {
        readonly Dictionary<TKey, LinkedListNode<KeyValuePair<TKey, TValue>>> _map = new Dictionary<TKey, LinkedListNode<KeyValuePair<TKey, TValue>>>();
        readonly LinkedList<KeyValuePair<TKey, TValue>> _order = new LinkedList<KeyValuePair<TKey, TValue>>(); // most recently used first
        int _capacity;

        public LruCache(int capacity) => _capacity = System.Math.Max(1, capacity);

        public int Capacity
        {
            get => _capacity;
            set
            {
                _capacity = System.Math.Max(1, value);
                Trim();
            }
        }

        public int Count => _map.Count;

        public bool TryGetValue(TKey key, out TValue value)
        {
            if (_map.TryGetValue(key, out var node))
            {
                if (node != _order.First)
                {
                    _order.Remove(node);
                    _order.AddFirst(node);
                }
                value = node.Value.Value;
                return true;
            }
            value = default;
            return false;
        }

        public TValue this[TKey key]
        {
            set
            {
                if (_map.TryGetValue(key, out var old)) _order.Remove(old);
                _map[key] = _order.AddFirst(new KeyValuePair<TKey, TValue>(key, value));
                Trim();
            }
        }

        public bool Remove(TKey key)
        {
            if (!_map.TryGetValue(key, out var node)) return false;
            _order.Remove(node);
            _map.Remove(key);
            return true;
        }

        public void Clear()
        {
            _map.Clear();
            _order.Clear();
        }

        /// <summary>The cached values, most recently used first.</summary>
        public IEnumerable<TValue> Values
        {
            get
            {
                foreach (var kv in _order) yield return kv.Value;
            }
        }

        void Trim()
        {
            while (_map.Count > _capacity)
            {
                var last = _order.Last;
                _order.RemoveLast();
                _map.Remove(last.Value.Key);
            }
        }
    }
}
