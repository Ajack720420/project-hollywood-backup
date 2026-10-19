using UnityEngine;

namespace ProjectHollywood.Player
{
    // Preserves saved source values independently of the Unity rendering model.
    public sealed class RecoveredSourceComponentInfo : MonoBehaviour
    {
        public string sourceId, sourceClass, sourceName, sourceValuesJson;
        public float[] expectedMatrix;
        public string[] assumptions;
    }
}
