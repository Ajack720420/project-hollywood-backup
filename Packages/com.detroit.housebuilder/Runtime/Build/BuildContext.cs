using System.Collections.Generic;
using UnityEngine;

namespace DetroitHouseBuilder
{
    /// <summary>Resolves kit material slots (R_* roles, M_* fixed) to shared library materials.</summary>
    public class MaterialResolver
    {
        readonly MaterialLibrary _lib;
        readonly MaterialPalette _palette;
        readonly KitCatalog _kit;
        readonly Dictionary<string, Material> _cache = new Dictionary<string, Material>();
        static Material _fallback;

        public MaterialResolver(MaterialLibrary lib, MaterialPalette palette, KitCatalog kit)
        {
            _lib = lib;
            _palette = palette;
            _kit = kit;
        }

        public static Material Fallback
        {
            get
            {
                if (_fallback == null)
                {
                    var sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                    _fallback = new Material(sh) { name = "DHB_Fallback", color = new Color(0.8f, 0.2f, 0.8f) };
                }
                return _fallback;
            }
        }

        public MaterialPick PickFor(string slot)
        {
            if (slot.StartsWith("R_"))
            {
                var p = _palette?.Get(slot);
                if (p != null) return p;
                var def = _kit != null ? _kit.DefaultForRole(slot) : null;
                return new MaterialPick(def ?? "Paint_White", 0);
            }
            return new MaterialPick(slot.StartsWith("M_") ? slot.Substring(2) : slot, 0);
        }

        public Material Resolve(string slot, Dictionary<string, MaterialPick> overrides = null)
        {
            if (overrides != null && overrides.TryGetValue(slot, out var ov) && ov != null)
                return Get(ov.id, ov.variant);
            var pick = PickFor(slot);
            string key = slot;
            if (_cache.TryGetValue(key, out var m) && m != null) return m;
            m = Get(pick.id, pick.variant);
            _cache[key] = m;
            return m;
        }

        public Material Get(string id, int variant)
        {
            var m = _lib != null ? _lib.Get(id, variant) : null;
            return m != null ? m : Fallback;
        }

        public Material[] ResolveAll(IReadOnlyList<string> slots, Dictionary<string, MaterialPick> overrides = null)
        {
            var r = new Material[slots.Count];
            for (int i = 0; i < slots.Count; i++) r[i] = Resolve(slots[i], overrides);
            return r;
        }
    }

    /// <summary>Instantiates kit pieces as GameObjects sharing the kit meshes (instancing-friendly).</summary>
    public class KitSpawner
    {
        public readonly KitCatalog Kit;
        public readonly MaterialResolver Materials;
        public bool Colliders = true;
        public int SpawnCount;
        public readonly List<string> Missing = new List<string>();

        /// <summary>
        /// Screen-relative LOD transition heights. The last LOD keeps a tiny threshold so house
        /// parts are never culled at street/aerial distances (a 1.6 m window stays until ~700 m).
        /// </summary>
        static float[] LodHeights(int count)
        {
            switch (count)
            {
                case 1: return new[] { 0.0015f };
                case 2: return new[] { 0.06f, 0.0015f };
                case 3: return new[] { 0.15f, 0.04f, 0.0015f };
                default: return new[] { 0.25f, 0.10f, 0.03f, 0.0015f };
            }
        }

        public KitSpawner(KitCatalog kit, MaterialResolver materials)
        {
            Kit = kit;
            Materials = materials;
        }

        public KitPiece Piece(string id) => Kit != null ? Kit.Get(id) : null;

        public GameObject Spawn(string id, Transform parent, Vector3 localPos, Quaternion localRot, Vector3? scale = null,
                                Dictionary<string, MaterialPick> overrides = null, string name = null, bool colliders = true)
        {
            var piece = Piece(id);
            if (piece == null || piece.lods == null || piece.lods.Length == 0 || piece.lods[0] == null)
            {
                if (!Missing.Contains(id)) Missing.Add(id);
                return null;
            }
            var go = new GameObject(name ?? id);
            var t = go.transform;
            t.SetParent(parent, false);
            t.localPosition = localPos;
            t.localRotation = localRot;
            if (scale.HasValue) t.localScale = scale.Value;
            int lodCount = 0;
            foreach (var m in piece.lods) if (m != null) lodCount++;
            if (lodCount <= 1)
            {
                go.AddComponent<MeshFilter>().sharedMesh = piece.lods[0];
                go.AddComponent<MeshRenderer>().sharedMaterials = Materials.ResolveAll(piece.SlotsForLod(0), overrides);
            }
            else
            {
                var lods = new List<LOD>();
                var heights = LodHeights(lodCount);
                for (int i = 0; i < piece.lods.Length; i++)
                {
                    if (piece.lods[i] == null) continue;
                    var child = new GameObject("LOD" + i);
                    child.transform.SetParent(t, false);
                    child.AddComponent<MeshFilter>().sharedMesh = piece.lods[i];
                    var mr = child.AddComponent<MeshRenderer>();
                    mr.sharedMaterials = Materials.ResolveAll(piece.SlotsForLod(i), overrides);
                    lods.Add(new LOD(heights[Mathf.Min(lods.Count, heights.Length - 1)], new Renderer[] { mr }));
                }
                var group = go.AddComponent<LODGroup>();
                group.SetLODs(lods.ToArray());
                group.RecalculateBounds();
            }
            if (colliders && Colliders && piece.colliders != null)
            {
                var s = scale ?? Vector3.one;
                bool mirrored = s.x < 0f || s.y < 0f || s.z < 0f;
                foreach (var b in piece.colliders)
                {
                    if (!mirrored)
                    {
                        var bc = go.AddComponent<BoxCollider>();
                        bc.center = b.center;
                        bc.size = new Vector3(Mathf.Abs(b.size.x), Mathf.Abs(b.size.y), Mathf.Abs(b.size.z));
                        continue;
                    }
                    // mirrored pieces (e.g. the second gate leaf): box colliders cannot take negative
                    // scale, so the box goes on an unscaled sibling with the mirror baked in
                    var cgo = new GameObject(go.name + "_Collider");
                    cgo.transform.SetParent(parent, false);
                    cgo.transform.localPosition = localPos;
                    cgo.transform.localRotation = localRot;
                    var mc = cgo.AddComponent<BoxCollider>();
                    mc.center = Vector3.Scale(b.center, s);
                    mc.size = new Vector3(Mathf.Abs(b.size.x * s.x), Mathf.Abs(b.size.y * s.y), Mathf.Abs(b.size.z * s.z));
                    cgo.isStatic = true;
                }
            }
            go.isStatic = true;
            SpawnCount++;
            return go;
        }

        /// <summary>World-space pose of a socket on a spawned piece.</summary>
        public static bool SocketPose(KitPiece piece, Transform instance, string socket, out Vector3 pos, out Quaternion rot)
        {
            var s = piece?.Socket(socket);
            if (s == null || instance == null) { pos = default; rot = default; return false; }
            pos = instance.TransformPoint(s.pos);
            rot = instance.rotation * Quaternion.Euler(0f, s.yaw, 0f);
            return true;
        }

        /// <summary>Name prefix of meshes the builders create (owned by the property, destroyed with its section).</summary>
        public const string ProcMeshPrefix = "DHBProc_";

        public static bool IsProcedural(Mesh m) => m != null && m.name.StartsWith(ProcMeshPrefix);

        /// <summary>A GameObject rendering a procedural mesh with resolved slot materials.</summary>
        public GameObject MeshObject(string name, Transform parent, MeshBuilder mb, Dictionary<string, MaterialPick> overrides = null, bool collider = false)
        {
            if (mb.IsEmpty) return null;
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var mesh = mb.ToMesh(ProcMeshPrefix + name);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = Materials.ResolveAll(mb.Slots, overrides);
            if (collider && Colliders) go.AddComponent<MeshCollider>().sharedMesh = mesh;
            go.isStatic = true;
            return go;
        }
    }
}
