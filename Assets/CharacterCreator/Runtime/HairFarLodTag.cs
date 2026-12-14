using UnityEngine;

namespace SlopCreator.Characters
{
    /// <summary>The far levels of the hair model renderer this part was attached from (<see cref="HairFarLods.Tag"/>).</summary>
    [DisallowMultipleComponent]
    public sealed class HairFarLodTag : MonoBehaviour
    {
        [System.NonSerialized] public HairFarLods.Set set;
    }
}
