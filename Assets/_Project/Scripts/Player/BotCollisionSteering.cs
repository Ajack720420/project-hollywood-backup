using UnityEngine;
using UnityEngine.AI;

namespace ProjectHollywood.Player
{
    public static class BotCollisionSteering
    {
        public static CapsuleCollider CreateProbe(Transform actor)
        {
            var probe = new GameObject("Bot clearance query shape");
            probe.hideFlags = HideFlags.HideInHierarchy | HideFlags.DontSave;
            probe.transform.SetParent(actor,false);
            var capsule = probe.AddComponent<CapsuleCollider>();
            // PhysX needs an enabled shape for ComputePenetration. A trigger cannot push
            // anything, and every movement/attack query excludes triggers.
            capsule.isTrigger = true; capsule.height = 1.8f; capsule.radius = .36f; capsule.center = Vector3.up * .9f;
            return capsule;
        }
        public static Collider Blocker(Vector3 feet, Vector3 direction, float distance, Transform actor, CapsuleCollider probe)
        {
            if (direction.sqrMagnitude < .001f) return null;
            direction.Normalize();
            var controller = actor ? actor.GetComponent<CharacterController>() : null;
            float step = controller ? controller.stepOffset : .4f;
            var sweep = direction * distance;
            if (NavMesh.SamplePosition(feet + sweep,out var ahead,.65f,NavMesh.AllAreas))
            {
                float rise = ahead.position.y - feet.y;
                if (rise > 0 && rise <= step + distance * .75f) sweep.y = rise;
            }
            // Sweep the non-climbable part of the capsule. The controller and baked
            // route decide grounded steps below stepOffset; a torso obstacle still stops us.
            var hits = Physics.CapsuleCastAll(feet + Vector3.up * (step + .38f), feet + Vector3.up * 1.44f,
                .36f,sweep.normalized,sweep.magnitude,~0,QueryTriggerInteraction.Ignore);
            System.Array.Sort(hits,(a,b)=>a.distance.CompareTo(b.distance));
            foreach (var hit in hits)
            {
                if (actor && hit.transform.IsChildOf(actor)) continue;
                // A cast starting in contact reports distance zero in every direction. Permit
                // only motion that actually reduces that penetration, so recovery can back out.
                if (probe && Physics.ComputePenetration(probe,feet,actor ? actor.rotation : Quaternion.identity,
                    hit.collider,hit.transform.position,hit.transform.rotation,out _,out float depth))
                {
                    bool stillOverlapping = Physics.ComputePenetration(probe,feet + direction * .08f,actor ? actor.rotation : Quaternion.identity,
                        hit.collider,hit.transform.position,hit.transform.rotation,out _,out float nextDepth);
                    if (!stillOverlapping || nextDepth < depth - .002f) continue;
                }
                return hit.collider;
            }
            return null;
        }
    }
}
