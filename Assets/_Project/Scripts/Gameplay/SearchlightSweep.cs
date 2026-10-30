using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// A party searchlight swinging its beam slowly back and forth across the sky (the White Party's roof lights). Purely
    /// cosmetic and local to each screen: it runs off the clock, nothing is networked, and two screens needn't agree.
    /// </summary>
    public sealed class SearchlightSweep : MonoBehaviour
    {
        /// <summary>Middle of the swing (degrees about world up) and how far either side it goes.</summary>
        public float baseYaw, yawSwing = 34f;
        /// <summary>Lean of the beam away from straight up, and how much that breathes.</summary>
        public float tilt = 24f, tiltSwing = 6f;
        public float period = 12f, phase;

        public static Quaternion Pose(float baseYaw, float yawSwing, float tilt, float tiltSwing, float period, float phase, float time)
        {
            float t = time * Mathf.PI * 2f / Mathf.Max(.1f, period) + phase;
            return Quaternion.Euler(0f, baseYaw + Mathf.Sin(t) * yawSwing, 0f) * Quaternion.Euler(tilt + Mathf.Sin(t * .63f + 1.3f) * tiltSwing, 0f, 0f);
        }

        private void Update() => transform.rotation = Pose(baseYaw, yawSwing, tilt, tiltSwing, period, phase, Time.time);
    }
}
