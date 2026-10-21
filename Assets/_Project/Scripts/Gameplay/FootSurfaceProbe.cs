using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// Works out what a floor collider is made of from what is drawn there: terrain is ground cover, otherwise
    /// the physic material, the render materials and finally the object names are matched by keyword.
    /// Callers cache the result per collider; this allocates (material and object names).
    /// </summary>
    public static class FootSurfaceProbe
    {
        public static FootSurface Resolve(Collider collider)
        {
            if (collider == null) return FootSurface.Concrete;
            if (collider is TerrainCollider) return FootSurface.Grass;
            var physic = collider.sharedMaterial;
            if (physic != null && Classified(physic.name, out var surface)) return surface;
            var renderer = RendererFor(collider);
            if (renderer != null)
                foreach (var material in renderer.sharedMaterials)
                    if (material != null && Classified(material.name, out surface)) return surface;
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
            name.IndexOf("paving", System.StringComparison.OrdinalIgnoreCase) >= 0;
    }
}
