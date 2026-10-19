using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    public static class WeaponGrip
    {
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
