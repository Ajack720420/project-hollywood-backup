using Unity.Netcode;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// Physics queries against the map's fixed scenery only: characters, anything with a NetworkObject (doors, closets,
    /// pickups), rigidbodies and the knock-over barricades are passed over. Every peer gets the same answer whoever is standing where, so local
    /// presentation (blood marks, where a receipt is staged) lands in the same place for everyone.
    /// </summary>
    public static class StaticScenery
    {
        private static readonly RaycastHit[] Hits = new RaycastHit[16];
        private static readonly Collider[] Overlaps = new Collider[32];

        public static bool IsStatic(Collider collider) =>
            collider != null && collider.attachedRigidbody == null && collider.GetComponentInParent<NetworkObject>() == null &&
            collider.GetComponentInParent<BarricadeBody>() == null;

        /// <summary>The nearest static surface along the ray.</summary>
        public static bool Raycast(Vector3 from, Vector3 direction, float reach, out RaycastHit best)
        {
            best = default;
            int n = Physics.RaycastNonAlloc(from, direction, Hits, reach, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float nearest = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                var h = Hits[i];
                if (h.distance >= nearest || h.distance <= 0f || !IsStatic(h.collider)) continue;
                nearest = h.distance; best = h;
            }
            return nearest < float.MaxValue;
        }

        /// <summary>True when static scenery fills any of the box.</summary>
        public static bool Blocked(Vector3 centre, Vector3 halfExtents, Quaternion rotation)
        {
            int n = Physics.OverlapBoxNonAlloc(centre, halfExtents, Overlaps, rotation, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++) if (IsStatic(Overlaps[i])) return true;
            return false;
        }

        /// <summary>True when static scenery stands between the two points.</summary>
        public static bool Between(Vector3 from, Vector3 to)
        {
            Vector3 d = to - from; float length = d.magnitude;
            return length > .001f && Raycast(from, d / length, length, out _);
        }
    }
}
