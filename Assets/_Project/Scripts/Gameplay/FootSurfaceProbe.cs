using System.Collections.Generic;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// Works out what a floor collider is made of from what is drawn there: terrain is ground cover, otherwise
    /// the physic material, the hit submesh render material (when a RaycastHit is available), the remaining render
    /// materials and finally the object names are matched by keyword.
    /// Callers cache the result per collider/submesh; this allocates only on the first probe of a new collider/mesh.
    /// </summary>
    public static class FootSurfaceProbe
    {
        private static readonly Dictionary<Mesh, int[]> SubmeshTriEnds = new Dictionary<Mesh, int[]>(256);

        public static FootSurface Resolve(Collider collider) => Resolve(collider, -1);

        public static FootSurface Resolve(RaycastHit hit) =>
            hit.collider == null ? FootSurface.Concrete : Resolve(hit.collider, hit.triangleIndex);

        public static int SubmeshIndexOf(Collider collider, int triangleIndex)
        {
            if (triangleIndex < 0 || !(collider is MeshCollider meshCollider) || meshCollider.convex) return -1;
            var mesh = meshCollider.sharedMesh;
            if (mesh == null || mesh.subMeshCount <= 1) return -1;
            if (!SubmeshTriEnds.TryGetValue(mesh, out int[] ends))
            {
                if (SubmeshTriEnds.Count > 1024) SubmeshTriEnds.Clear();
                int count = mesh.subMeshCount;
                ends = new int[count];
                int sum = 0;
                for (int i = 0; i < count; i++)
                {
                    sum += (int)(mesh.GetIndexCount(i) / 3);
                    ends[i] = sum;
                }
                SubmeshTriEnds[mesh] = ends;
            }
            for (int i = 0; i < ends.Length; i++)
                if (triangleIndex < ends[i]) return i;
            return -1;
        }

        private static FootSurface Resolve(Collider collider, int triangleIndex)
        {
            if (collider == null) return FootSurface.Concrete;
            if (collider is TerrainCollider) return FootSurface.Grass;
            var physic = collider.sharedMaterial;
            if (physic != null && Classified(physic.name, out var surface)) return surface;
            var renderer = RendererFor(collider);
            if (renderer != null)
            {
                var materials = renderer.sharedMaterials;
                int submesh = SubmeshIndexOf(collider, triangleIndex);
                if (submesh >= 0 && submesh < materials.Length && materials[submesh] != null)
                {
                    if (Classified(materials[submesh].name, out surface)) return surface;
                    return GameFeelRules.ClassifySurface(materials[submesh].name, collider.name, false);
                }
                foreach (var material in materials)
                    if (material != null && Classified(material.name, out surface)) return surface;
            }
            var parent = collider.transform.parent;
            return GameFeelRules.ClassifySurface(null, collider.name + " " + (parent != null ? parent.name : ""), false);
        }

        // Floors often keep their collider on a separate child; fall back to the drawn mesh next to it.
        private static Renderer RendererFor(Collider collider)
        {
            if (collider.TryGetComponent<Renderer>(out var own)) return own;
            var parent = collider.transform.parent;
            if (parent == null) return null;
            if (parent.TryGetComponent<Renderer>(out var drawn)) return drawn;
            return parent.childCount <= 8 ? parent.GetComponentInChildren<Renderer>() : null;
        }

        private static bool Classified(string name, out FootSurface surface)
        {
            surface = GameFeelRules.ClassifySurface(name, null, false);
            return surface != FootSurface.Concrete || IsHardFloor(name);
        }

        // Names that are clearly hard floors stop the search, so a "Tile" floor under a "Rug" parent stays hard.
        private static bool IsHardFloor(string name) =>
            name.IndexOf("tile", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
            name.IndexOf("marble", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
            name.IndexOf("concrete", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
            name.IndexOf("asphalt", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
            name.IndexOf("stone", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
            name.IndexOf("paving", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
            name.IndexOf("terrazzo", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
            name.IndexOf("limestone", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
            name.IndexOf("ceiling", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
            name.IndexOf("roof", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
            name.IndexOf("membrane", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
            name.IndexOf("shingle", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
            name.IndexOf("brick", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
            name.IndexOf("slate", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
            name.IndexOf("granite", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
            name.IndexOf("plaster", System.StringComparison.OrdinalIgnoreCase) >= 0;
    }
}
