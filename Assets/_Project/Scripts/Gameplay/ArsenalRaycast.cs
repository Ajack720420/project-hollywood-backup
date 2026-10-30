using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    public static class ArsenalRaycast
    {
        // Casts cannot see solids already overlapping their start. Reject those before
        // tracing; an exhausted buffer cannot establish clear space and fails closed.
        public static Collider Cast(Transform self, Vector3 origin, Vector3 direction, float range, float radius,
            RaycastHit[] hits, Collider[] overlaps, out Vector3 end)
        {
            end = origin;
            int count = Physics.OverlapSphereNonAlloc(origin, radius, overlaps, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (count == overlaps.Length) return null;
            for (int i = 0; i < count; i++)
            {
                var collider = overlaps[i];
                if (collider == null || collider.isTrigger || collider.transform.IsChildOf(self)) continue;
                return null;
            }
            end = origin + direction * range;
            count = Physics.SphereCastNonAlloc(origin, radius, direction, hits, range, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (count == hits.Length) { end = origin; return null; }
            float nearest = range + 1; Collider first = null;
            for (int i = 0; i < count; i++)
            {
                var hit = hits[i];
                if (hit.collider == null || hit.collider.isTrigger || hit.transform.IsChildOf(self) || hit.distance >= nearest) continue;
                nearest = hit.distance; end = hit.point; first = hit.collider;
            }
            return first;
        }
    }
}
