using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace DetroitHouseBuilder.Editor
{
    /// <summary>Scene cost of a generated property (LOD0 only), cached per generation.</summary>
    public class PropertyStats
    {
        public int objects, renderers, triangles, materials, lodGroups, colliders;
        public Bounds bounds;
        public readonly Dictionary<string, int> trisBySection = new Dictionary<string, int>();

        static readonly Dictionary<DetroitProperty, (int gen, PropertyStats stats)> Cache = new Dictionary<DetroitProperty, (int, PropertyStats)>();

        static PropertyStats()
        {
            Undo.undoRedoPerformed += Cache.Clear;
            DhbEditor.Generated += p => Cache.Remove(p);
        }

        public static PropertyStats Get(DetroitProperty p)
        {
            if (p == null) return null;
            if (Cache.TryGetValue(p, out var c) && c.gen == p.generation && c.stats != null) return c.stats;
            var s = Compute(p);
            Cache[p] = (p.generation, s);
            return s;
        }

        public static void Invalidate() => Cache.Clear();

        static PropertyStats Compute(DetroitProperty p)
        {
            var s = new PropertyStats();
            var skip = new HashSet<Renderer>();
            foreach (var g in p.GetComponentsInChildren<LODGroup>(true))
            {
                s.lodGroups++;
                var lods = g.GetLODs();
                for (int i = 1; i < lods.Length; i++)
                    foreach (var r in lods[i].renderers) if (r != null) skip.Add(r);
            }
            var mats = new HashSet<Material>();
            bool first = true;
            foreach (var mr in p.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (skip.Contains(mr)) continue;
                s.renderers++;
                foreach (var m in mr.sharedMaterials) if (m != null) mats.Add(m);
                var mf = mr.GetComponent<MeshFilter>();
                var mesh = mf != null ? mf.sharedMesh : null;
                if (mesh == null) continue;
                int tris = 0;
                for (int sub = 0; sub < mesh.subMeshCount; sub++) tris += (int)(mesh.GetIndexCount(sub) / 3);
                s.triangles += tris;
                string section = SectionOf(p.transform, mr.transform);
                s.trisBySection.TryGetValue(section, out int t);
                s.trisBySection[section] = t + tris;
                if (first) { s.bounds = mr.bounds; first = false; }
                else s.bounds.Encapsulate(mr.bounds);
            }
            s.materials = mats.Count;
            s.objects = p.GetComponentsInChildren<Transform>(true).Length;
            s.colliders = p.GetComponentsInChildren<Collider>(true).Length;
            return s;
        }

        static string SectionOf(Transform root, Transform t)
        {
            while (t != null && t.parent != root) t = t.parent;
            return t != null ? t.name : "?";
        }

        public static string Format(int n) => n >= 10000 ? (n / 1000f).ToString("F0") + "k" : n >= 1000 ? (n / 1000f).ToString("F1") + "k" : n.ToString();
    }
}
