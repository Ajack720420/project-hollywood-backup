using System;
using System.Collections.Generic;
using UnityEngine;

namespace DetroitHouseBuilder
{
    [Serializable]
    public class MaterialEntry
    {
        public string id;
        public string family;
        public Material[] variants;
        public int VariantCount => variants != null ? variants.Length : 0;
    }

    /// <summary>
    /// Shared Detroit materials (built per render pipeline by the editor). Properties never
    /// create materials; they pick an entry id plus one of its seeded tint variants.
    /// </summary>
    [CreateAssetMenu(menuName = "Detroit House Builder/Material Library", fileName = "MaterialLibrary")]
    public class MaterialLibrary : ScriptableObject
    {
        public List<MaterialEntry> entries = new List<MaterialEntry>();
        public Material fallback;

        [NonSerialized] Dictionary<string, MaterialEntry> _lookup;

        public MaterialEntry Entry(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            if (_lookup == null || _lookup.Count != entries.Count)
            {
                _lookup = new Dictionary<string, MaterialEntry>();
                foreach (var e in entries) if (e != null && !string.IsNullOrEmpty(e.id)) _lookup[e.id] = e;
            }
            _lookup.TryGetValue(id, out var r);
            return r;
        }

        public Material Get(string id, int variant = 0)
        {
            var e = Entry(id);
            if (e == null || e.variants == null || e.variants.Length == 0) return fallback;
            return e.variants[Mathf.Abs(variant) % e.variants.Length] ?? fallback;
        }

        public int VariantCount(string id) => Entry(id)?.VariantCount ?? 1;

        public void InvalidateLookup() => _lookup = null;
    }
}
