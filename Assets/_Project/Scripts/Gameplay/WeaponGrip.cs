using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    public static class WeaponGrip
    {
        public static void Aim(Transform item,Transform actor,Vector3 direction,float size=.8f)
        {
            if(direction.sqrMagnitude<.001f)direction=actor.forward;
            item.rotation=Quaternion.LookRotation(direction.normalized,actor.up);
            item.position+=item.up*(.105f*size)-item.forward*(.018f*size);
        }
        public static void Follow(Transform item, Transform hand, Transform actor, Vector3 fallback, Vector3 offset, Vector3 euler, float size = 1)
        {
            item.position = hand ? hand.position + hand.rotation * offset : actor.TransformPoint(fallback);
            item.rotation = (hand ? hand.rotation : actor.rotation) * Quaternion.Euler(euler);
            // Source rigs use centimetre scaling. Held geometry is authored in metres.
            var scale = item.parent ? item.parent.lossyScale : Vector3.one;
            item.localScale = new Vector3(size / Mathf.Max(.0001f, Mathf.Abs(scale.x)), size / Mathf.Max(.0001f, Mathf.Abs(scale.y)), size / Mathf.Max(.0001f, Mathf.Abs(scale.z)));
        }
    }
}
