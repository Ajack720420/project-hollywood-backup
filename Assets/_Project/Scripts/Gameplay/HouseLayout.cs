using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// The block's houses as the scene builds them: each lot's HOUSE (02 Modular Detroit lots / Lot_* / HOUSE), its outer
    /// walls' box and its window units (HOUSE / WINDOWS / *). Read from static scenery, so every peer sees the same
    /// houses in the same order. Used by the back-window planner, its presenter and braced doors (HouseEscapeRules).
    /// </summary>
    public static class HouseLayout
    {
        public const string LotsRoot = "02 Modular Detroit lots";

        public sealed class House
        {
            public int index;
            public string name;
            public Transform root;
            /// <summary>The outer walls' world box.</summary>
            public Bounds walls;
            public readonly List<Transform> windows = new List<Transform>();
        }

        private static readonly List<House> _houses = new List<House>();
        private static Scene _scene;
        private static int _frameFound = -1;

        public static IReadOnlyList<House> All
        {
            get
            {
                var active = SceneManager.GetActiveScene();
                // Found once per scene (re-checked after a scene change); a scene without the block simply has no houses.
                if (_scene != active || (_houses.Count == 0 && Time.frameCount - _frameFound > 120)) Find(active);
                return _houses;
            }
        }

        private static void Find(Scene scene)
        {
            _scene = scene; _frameFound = Time.frameCount;
            _houses.Clear();
            GameObject lots = null;
            foreach (var root in scene.GetRootGameObjects())
            {
                if (root.name == LotsRoot) { lots = root; break; }
                var nested = root.transform.Find(LotsRoot);
                if (nested != null) { lots = nested.gameObject; break; }
            }
            if (lots == null) lots = GameObject.Find(LotsRoot);
            if (lots == null) return;
            foreach (Transform lot in lots.transform)
            {
                var house = lot.Find("HOUSE");
                if (house == null) continue;
                // The outer walls: HOUSE / WALLS / Walls (older builds had it straight under HOUSE).
                Renderer walls = null;
                foreach (var r in house.GetComponentsInChildren<Renderer>(true))
                    if (r.name == "Walls") { walls = r; break; }
                if (walls == null) continue;
                var entry = new House { index = _houses.Count, name = lot.name, root = house, walls = walls.bounds };
                var windows = house.Find("WINDOWS");
                // Real window units only (they carry LOD meshes); sills and air conditioners share the group.
                if (windows != null) foreach (Transform w in windows) if (w.Find("LOD0") != null) entry.windows.Add(w);
                _houses.Add(entry);
            }
        }

        /// <summary>The house whose outer box holds <paramref name="point"/> (grown by <paramref name="margin"/>), or null.</summary>
        public static House At(Vector3 point, float margin = 0f)
        {
            foreach (var house in All)
            {
                var b = house.walls; b.Expand(margin * 2f);
                if (b.Contains(point)) return house;
            }
            return null;
        }

        /// <summary>Is a doorway at <paramref name="point"/> one of a house's outside doors (on its wall line)?</summary>
        public static House OutsideDoorHouse(Vector3 point)
        {
            foreach (var house in All)
            {
                var b = house.walls;
                if (point.y < b.min.y - 1f || point.y > b.max.y) continue;
                var offset = new Vector2(point.x - b.center.x, point.z - b.center.z);
                if (HouseEscapeRules.OnWallLine(offset, new Vector2(b.extents.x, b.extents.z))) return house;
            }
            return null;
        }

        /// <summary>A window unit's world box (all of its renderers).</summary>
        public static bool WindowBounds(Transform window, out Bounds bounds)
        {
            bounds = default;
            bool any = false;
            foreach (var r in window.GetComponentsInChildren<Renderer>(true))
            {
                if (r.name == InteractionHighlight.GlowName) continue;
                if (any) bounds.Encapsulate(r.bounds); else { bounds = r.bounds; any = true; }
            }
            return any;
        }

        /// <summary>The window's outward direction (flat): along its thin axis, away from the house's middle.</summary>
        public static Vector3 Outward(House house, Bounds window)
        {
            Vector3 axis = window.size.x < window.size.z ? Vector3.right : Vector3.forward;
            return axis * Mathf.Sign(Vector3.Dot(window.center - house.walls.center, axis));
        }
    }
}
