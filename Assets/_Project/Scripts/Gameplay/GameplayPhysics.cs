using UnityEngine;
using ProjectHollywood.Player;

namespace ProjectHollywood.Gameplay
{
    public static class GameplayPhysics
    {
        private static RaycastHit[] CameraHits = new RaycastHit[64];
        private const int MaxCameraHits = 1024;

        public static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        public static bool IsFinite(Vector2 value) => IsFinite(value.x) && IsFinite(value.y);
        public static bool IsFinite(Vector3 value) => IsFinite(value.x) && IsFinite(value.y) && IsFinite(value.z);

        public static bool HasLineOfSight(Vector3 from, Vector3 to, Transform actor, Transform target)
        {
            Vector3 delta = to - from;
            if (delta.sqrMagnitude < 0.0001f) return true;
            foreach (var hit in Physics.RaycastAll(from, delta.normalized, delta.magnitude, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                if (actor != null && hit.transform.IsChildOf(actor)) continue;
                if (target != null && hit.transform.IsChildOf(target)) continue;
                return false;
            }
            return true;
        }

        public static bool CanOccupy(Vector3 feet, float height, float radius, Transform actor, Transform ignoredObstacle = null)
        {
            float r = Mathf.Max(0.05f, radius - 0.025f);
            Vector3 bottom = feet + Vector3.up * (r + 0.04f);
            Vector3 top = feet + Vector3.up * Mathf.Max(r + 0.04f, height - r - 0.02f);
            foreach (var col in Physics.OverlapCapsule(bottom, top, r, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                if (actor != null && col.transform.IsChildOf(actor)) continue;
                if (ignoredObstacle != null && col.transform.IsChildOf(ignoredObstacle)) continue;
                return false;
            }
            return true;
        }

        public static Vector3 ResolveCameraPosition(Vector3 pivot, Vector3 desired, Transform actor)
        {
            Vector3 delta = desired - pivot;
            float distance = delta.magnitude;
            if (distance < 0.01f) return desired;
            float allowed = distance;
            int count;
            // Avatar colliders are filtered below, but can fill the initial buffer before a wall is returned.
            // Retry with a cached larger buffer instead of collapsing a crowded spectator view to the pivot.
            while (true)
            {
                count = Physics.SphereCastNonAlloc(pivot, 0.2f, delta / distance, CameraHits, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                if (count < CameraHits.Length) break;
                if (CameraHits.Length >= MaxCameraHits) return pivot; // unknown omitted geometry: remain inside the room
                System.Array.Resize(ref CameraHits, CameraHits.Length * 2);
            }
            for (int i = 0; i < count; i++)
            {
                var hit = CameraHits[i];
                if (actor != null && hit.transform.IsChildOf(actor)) continue;
                if (hit.collider.GetComponentInParent<NetworkPlayerCharacter>() != null) continue;
                allowed = Mathf.Min(allowed, Mathf.Max(0f, hit.distance - 0.08f));
            }
            return pivot + delta / distance * allowed;
        }
    }
}
