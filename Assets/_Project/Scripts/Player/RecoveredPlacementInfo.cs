using UnityEngine;

namespace ProjectHollywood.Player
{
    // Stable source provenance for repeatable scene audits; no runtime behavior.
    public sealed class RecoveredPlacementInfo : MonoBehaviour
    {
        public string sourceId, sourceMap, sourceName, sourcePackage, sourceClass, ownerName, geometryConfidence;
        public int sourceExport, ownerExport, attachParent;
        public bool sourceVisible, sourceHidden, sourceEditorOnly;
        public string collisionProfile, collisionEnabled;
        public float[] expectedMatrix;
        public string[] sourceMaterials;
    }
}
