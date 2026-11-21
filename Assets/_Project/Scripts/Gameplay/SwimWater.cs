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

        /// <summary>
        /// True when <paramref name="pos"/> lies inside or directly above a water body's horizontal footprint
        /// (up to 2.6 m above the waterline so vehicles/scooters cannot drive into OR jump over a pool).
        /// </summary>
        public static bool OverFootprint(Bounds area, float waterline, Vector3 pos, float margin) =>
            pos.x >= area.min.x - margin && pos.x <= area.max.x + margin &&
            pos.z >= area.min.z - margin && pos.z <= area.max.z + margin &&
            pos.y >= area.max.y - 1.2f && pos.y <= waterline + 2.6f;

        /// <summary>
        /// True if an electric scooter (rider center + front &amp; rear wheels) would encroach on or hang over
        /// <paramref name="area"/>. Margins keep even the frontmost rubber cleanly on dry pool coping.
        /// </summary>
        public static bool ScooterTouchesBounds(Bounds area, float waterline, Vector3 feet, Vector3 forward, float extraMargin = 0f)
        {
            if (OverFootprint(area, waterline, feet, 0.62f + extraMargin)) return true;
            Vector3 flatFwd = new Vector3(forward.x, 0f, forward.z);
            if (flatFwd.sqrMagnitude < 1e-4f) return false;
            flatFwd.Normalize();
            if (OverFootprint(area, waterline, feet + flatFwd * 0.74f, 0.50f + extraMargin)) return true;
            if (OverFootprint(area, waterline, feet - flatFwd * 0.44f, 0.42f + extraMargin)) return true;
            return false;
        }

        /// <summary>True if the scooter at <paramref name="feet"/> facing <paramref name="forward"/> touches any live pool/water.</summary>
        public static bool BlocksScooter(Vector3 feet, Vector3 forward, out SwimWater hitWater, float extraMargin = 0f)
        {
            for (int i = 0; i < All.Count; i++)
            {
                var w = All[i];
                if (w != null && ScooterTouchesBounds(w._area, w.waterline, feet, forward, extraMargin))
                {
                    hitWater = w;
                    return true;
                }
            }
            hitWater = null;
            return false;
        }

        /// <summary>Minimum horizontal displacement along <see cref="OutwardNormal"/> keeping all scooter wheels dry.</summary>
        public static Vector3 PushOutVector(Bounds area, float waterline, Vector3 feet, Vector3 forward)
        {
            if (!ScooterTouchesBounds(area, waterline, feet, forward)) return Vector3.zero;
            Vector3 outward = OutwardNormal(area, feet);
            Vector3 flatFwd = new Vector3(forward.x, 0f, forward.z);
            if (flatFwd.sqrMagnitude > 1e-4f) flatFwd.Normalize();
            else flatFwd = Vector3.zero;

            Vector3 safe = ClampOutside(area, feet, 0.66f);
            float pushDist = Mathf.Max(0f, Vector3.Dot(safe - feet, outward));

            if (flatFwd != Vector3.zero)
            {
                Vector3 front = feet + flatFwd * 0.74f;
                Vector3 frontSafe = ClampOutside(area, front, 0.54f);
                pushDist = Mathf.Max(pushDist, Vector3.Dot(frontSafe - front, outward));

                Vector3 rear = feet - flatFwd * 0.44f;
                Vector3 rearSafe = ClampOutside(area, rear, 0.46f);
                pushDist = Mathf.Max(pushDist, Vector3.Dot(rearSafe - rear, outward));
            }
            return outward * pushDist;
        }

        /// <summary>True if a single point (e.g. rider feet) lies inside or above any live water footprint.</summary>
        public static bool OverAnyFootprint(Vector3 pos, float margin, out SwimWater hitWater)
        {
            for (int i = 0; i < All.Count; i++)
            {
                var w = All[i];
                if (w != null && OverFootprint(w._area, w.waterline, pos, margin))
                {
                    hitWater = w;
                    return true;
                }
            }
            hitWater = null;
            return false;
        }

        /// <summary>Horizontal unit vector pointing OUT of <paramref name="area"/> onto the nearest dry pool deck edge.</summary>
        public static Vector3 OutwardNormal(Bounds area, Vector3 pos)
        {
            float cx = Mathf.Clamp(pos.x, area.min.x, area.max.x);
            float cz = Mathf.Clamp(pos.z, area.min.z, area.max.z);
            Vector3 delta = new Vector3(pos.x - cx, 0f, pos.z - cz);
            if (delta.sqrMagnitude > 1e-6f) return delta.normalized;

            // Point is strictly inside the pool rectangle: push out toward the nearest pool edge.
            float dMinX = pos.x - area.min.x;
            float dMaxX = area.max.x - pos.x;
            float dMinZ = pos.z - area.min.z;
            float dMaxZ = area.max.z - pos.z;
            float best = dMinX;
            Vector3 dir = Vector3.left;
            if (dMaxX < best) { best = dMaxX; dir = Vector3.right; }
            if (dMinZ < best) { best = dMinZ; dir = Vector3.back; }
            if (dMaxZ < best) { dir = Vector3.forward; }
            return dir;
        }

        /// <summary>Nearest dry horizontal point outside <paramref name="area"/> expanded by <paramref name="margin"/>.</summary>
        public static Vector3 ClampOutside(Bounds area, Vector3 pos, float margin)
        {
            float minX = area.min.x - margin, maxX = area.max.x + margin;
            float minZ = area.min.z - margin, maxZ = area.max.z + margin;
            if (pos.x < minX || pos.x > maxX || pos.z < minZ || pos.z > maxZ) return pos;

            float dMinX = pos.x - minX;
            float dMaxX = maxX - pos.x;
            float dMinZ = pos.z - minZ;
            float dMaxZ = maxZ - pos.z;
            float best = dMinX;
            Vector3 res = new Vector3(minX, pos.y, pos.z);
            if (dMaxX < best) { best = dMaxX; res = new Vector3(maxX, pos.y, pos.z); }
            if (dMinZ < best) { best = dMinZ; res = new Vector3(pos.x, pos.y, minZ); }
            if (dMaxZ < best) { res = new Vector3(pos.x, pos.y, maxZ); }
            return res;
        }

        public static IReadOnlyList<SwimWater> AllWaters => All;

        /// <summary>Pool floor height under a point (the floor slopes from the shallow to the deep end).</summary>
        public float FloorAt(Vector3 p) =>
            Mathf.Lerp(shallowFloor, deepFloor, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(_area.min.z, _area.max.z, p.z)));
    }
}
