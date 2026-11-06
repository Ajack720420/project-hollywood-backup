using System.Collections.Generic;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// A body of water you can swim in (the estate pool). It sits on the pool's swim surface: a solid box whose top is a
    /// little under the waterline, so characters "stand" on it and the presentation lowers them into the water.
    /// Whether someone is swimming is worked out from their position alone, so every peer agrees without new network state.
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public sealed class SwimWater : MonoBehaviour
    {
        private static readonly List<SwimWater> All = new List<SwimWater>();

        [Tooltip("World height of the drawn water surface.")]
        public float waterline = -.07f;
        [Tooltip("World height of the pool floor at the shallow (min z) and deep (max z) ends, for the presentation.")]
        public float shallowFloor = -1.1f, deepFloor = -1.9f;
        [Tooltip("Bots treat this water as slow ground (a lake): its swim surface is baked as NavArea, which costs NavCost a metre.")]
        public bool slowForBots;

        /// <summary>The navmesh area slow water is baked as, and what a metre of it costs a bot's route (swimming is under half pace).</summary>
        public const int NavArea = 3;
        public const float NavCost = 3f;

        private Bounds _area;   // the swim surface's top face, world space
        public float SurfaceTop => _area.max.y;
        public Bounds Area => _area;

        private void OnEnable() { Refresh(); if (!All.Contains(this)) All.Add(this); }
        private void OnDisable() => All.Remove(this);

        public void Refresh()
        {
            var box = GetComponent<BoxCollider>();
            _area = box.bounds;
        }

        /// <summary>The water a character standing at <paramref name="feet"/> is swimming in, or null.</summary>
        public static SwimWater At(Vector3 feet)
        {
            for (int i = 0; i < All.Count; i++)
            {
                var w = All[i];
                if (w != null && SwimRules.Inside(w._area, feet)) return w;
            }
            return null;
        }

        public static bool Any => All.Count > 0;

        /// <summary>Pool floor height under a point (the floor slopes from the shallow to the deep end).</summary>
        public float FloorAt(Vector3 p) =>
            Mathf.Lerp(shallowFloor, deepFloor, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(_area.min.z, _area.max.z, p.z)));
    }
}
