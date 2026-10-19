using UnityEngine;

namespace ProjectHollywood.Player
{
    // Source slot names allow the editor restore pass to assign original materials.
    public sealed class RecoveredModelInfo : MonoBehaviour
    {
        public string[] materialSlots;
        public string[] boneNames;
    }
}
