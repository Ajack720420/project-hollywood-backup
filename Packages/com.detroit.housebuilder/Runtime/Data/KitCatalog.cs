using System;
using System.Collections.Generic;
using UnityEngine;

namespace DetroitHouseBuilder
{
    [Serializable]
    public class KitSocket
    {
        public string name;
        public Vector3 pos;    // piece-local (Unity space)
        public float yaw;      // degrees about Y
    }

    [Serializable]
    public class SlotList
    {
        public string[] slots;
    }

    /// <summary>One kit piece from the Blender kit (manifest entry + imported meshes).</summary>
    [Serializable]
    public class KitPiece
    {
        public string id;
        public string category;
        public string module;
        public Mesh[] lods;
        public string[] slots;
        public List<SlotList> lodSlots = new List<SlotList>();
        public Bounds bounds;
        public List<Bounds> colliders = new List<Bounds>();
        public List<KitSocket> sockets = new List<KitSocket>();
        [TextArea] public string metaJson;

        [NonSerialized] Dictionary<string, object> _meta;

        Dictionary<string, object> Meta
        {
            get
            {
                if (_meta == null)
                {
                    try { _meta = string.IsNullOrEmpty(metaJson) ? new Dictionary<string, object>() : MiniJson.Parse(metaJson) as Dictionary<string, object>; }
                    catch { _meta = new Dictionary<string, object>(); }
                }
                return _meta;
            }
        }

        public float MetaFloat(string key, float def = 0f) => MiniJson.Num(Meta, key, def);
        public float[] MetaFloats(string key) => MiniJson.Floats(Meta, key);
        public string MetaString(string key, string def = null) => MiniJson.Str(Meta, key, def);
        public bool MetaBool(string key, bool def = false) => MiniJson.Bool(Meta, key, def);

        public KitSocket Socket(string name)
        {
            foreach (var s in sockets) if (s.name == name) return s;
            return null;
        }

        public string[] SlotsForLod(int lod) =>
            lodSlots != null && lod < lodSlots.Count && lodSlots[lod]?.slots != null ? lodSlots[lod].slots : slots;
    }

    /// <summary>Registry of kit pieces, built by the editor from Kit/kit_manifest.json.</summary>
    [CreateAssetMenu(menuName = "Detroit House Builder/Kit Catalog", fileName = "KitCatalog")]
    public class KitCatalog : ScriptableObject
    {
        public List<KitPiece> pieces = new List<KitPiece>();
        public List<string> roleNames = new List<string>();
        public List<string> roleDefaults = new List<string>();

        [NonSerialized] Dictionary<string, KitPiece> _lookup;

        public KitPiece Get(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            if (_lookup == null || _lookup.Count != pieces.Count)
            {
                _lookup = new Dictionary<string, KitPiece>();
                foreach (var p in pieces) if (p != null && !string.IsNullOrEmpty(p.id)) _lookup[p.id] = p;
            }
            _lookup.TryGetValue(id, out var r);
            return r;
        }

        public bool Has(string id) => Get(id) != null;

        public string DefaultForRole(string role)
        {
            int i = roleNames.IndexOf(role);
            return i >= 0 ? roleDefaults[i] : null;
        }

        public void InvalidateLookup() => _lookup = null;
    }
}
