using System;
using UnityEngine;

namespace Detroit.ModularHomes
{
    [Serializable] public sealed class ModelLOD { public string file, node; public int triangles; }
    [Serializable] public sealed class FurnitureOption
    {
        public string id, name, category, style, mount;
        public float width, depth, height, supportHeight;
        public float SurfaceHeight { get { return supportHeight > 0 ? supportHeight : height; } }
        public bool new_shape;
        public ModelLOD[] lods;
        public GameObject prefab;
        public int TriangleCost { get { return lods != null && lods.Length > 0 ? lods[0].triangles : 0; } }
    }
    [Serializable] public sealed class MaterialSpec
    {
        public string name, base_color, normal, metallic_smoothness, ao, role;
        public float[] color;
        public float metallic, roughness, emission_strength;
        // Optional authored surface relief; zero uses the library's existing default.
        public float normal_strength;
    }
    [Serializable] public sealed class HomePalette
    {
        public string id, name;
        public float[] wood, fabric, paint, plastic, accent;
        public string[] materialNames;
        public Material[] materials;
    }
    [Serializable] public sealed class FurnitureSlot
    {
        public string id, category, anchor = "center", support, beside;
        public string[] alternatives;
        public float x, z, y, yaw, probability = 1f;
        public bool optional, allowOverlap;
    }
    [Serializable] public sealed class RoomLayout
    {
        public string id, name, room;
        public float minWidth, minDepth;
        public FurnitureSlot[] slots;
    }
    [Serializable] public sealed class CatalogFile
    {
        public int version;
        public FurnitureOption[] items;
        public MaterialSpec[] materials;
        public HomePalette[] palettes;
        public RoomLayout[] room_layouts;
    }
    [CreateAssetMenu(menuName = "Detroit/Modular Home Library")]
    public sealed class HomeKitCatalog : ScriptableObject
    {
        public int contentVersion = 1;
        [HideInInspector] public int generatorVersion;
        public FurnitureOption[] furniture;
        public HomePalette[] palettes;
        public RoomLayout[] layouts;
        public FurnitureOption Find(string id)
        {
            if (furniture == null) return null;
            foreach (var item in furniture) if (item.id == id) return item;
            return null;
        }
        public HomePalette Palette(string id)
        {
            if (palettes == null) return null;
            foreach (var item in palettes) if (item.id == id) return item;
            return null;
        }
        public void ApplyPalette(GameObject instance, string paletteId)
        {
            var palette = Palette(paletteId);
            if (palette == null || palette.materialNames == null) return;
            foreach (var renderer in instance.GetComponentsInChildren<Renderer>(true))
            {
                var assigned = renderer.sharedMaterials;
                for (int slot = 0; slot < assigned.Length; slot++)
                {
                    if (!assigned[slot]) continue;
                    string name = assigned[slot].name;
                    int suffix = name.IndexOf("__palette", StringComparison.Ordinal);
                    if (suffix >= 0) name = name.Substring(0, suffix);
                    for (int i = 0; i < palette.materialNames.Length; i++)
                        if (palette.materialNames[i] == name && i < palette.materials.Length && palette.materials[i])
                        { assigned[slot] = palette.materials[i]; break; }
                }
                renderer.sharedMaterials = assigned;
            }
        }
    }

    // Stable across sessions and independent of UnityEngine.Random's global state.
    internal struct HomeRandom
    {
        uint state;
        public HomeRandom(uint seed) { state = seed == 0 ? 2166136261u : seed; }
        public static uint Hash(string text, uint seed = 2166136261u)
        {
            unchecked { foreach (char c in text ?? "") { seed ^= c; seed *= 16777619u; } }
            return seed;
        }
        public uint Next() { state ^= state << 13; state ^= state >> 17; state ^= state << 5; return state; }
        public int Index(int count) { return count <= 0 ? 0 : (int)(Next() % (uint)count); }
        public float Value() { return (Next() >> 8) / 16777216f; }
    }
}
