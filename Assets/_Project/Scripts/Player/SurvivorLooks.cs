using System;
using UnityEngine;

namespace ProjectHollywood.Player
{
    /// <summary>
    /// The survivor body is one shared skeleton (bones named like the game's other rigs: pelvis, spine_01, hand_r...) with
    /// several Character Creator 4 characters skinned to it; one is shown at a time. Showing a look turns on its LOD
    /// meshes, puts every bone back at that character's own rest position (their proportions) and names the motion pack
    /// baked for their body. Bone objects never change, so anything attached to a hand or the head keeps working.
    /// Built by the editor tool CC4Survivors.
    /// </summary>
    public sealed class SurvivorLooks : MonoBehaviour
    {
        [Serializable]
        public sealed class Look
        {
            public string key, displayName, pack;
            public GameObject group;
            public Renderer[] lod0, lod1, lod2;
            public Vector3[] restPositions;
            public Quaternion[] restRotations;
            public Vector3[] restScales;
            public bool[] hasRest;
            // The hockey helmet fitted to this head (CC4Survivors.FitHelmets): the shell's centre (at the brow) and axes
            // (x across, y up, z to the front) in the head bone's space, and its radii in metres. Zero radii = not fitted.
            public Vector3 helmetCentre, helmetRadii;
            public Quaternion helmetRotation = Quaternion.identity;
        }

        /// <summary>The shared head bone everything worn on the head hangs from.</summary>
        public Transform HeadBone => bones == null ? null : Array.Find(bones, b => b && b.name == "head");

        public Transform[] bones;
        public Look[] looks;
        public LODGroup lodGroup;
        [SerializeField] private int current = -1;

        public int Count => looks?.Length ?? 0;
        public int Current => current;
        public Look Active => current >= 0 && current < Count ? looks[current] : null;
        public string PackName => Active?.pack ?? "Survivor";
        public string DisplayName(int index) => Count > 0 ? looks[Mod(index)].displayName : "";

        private int Mod(int index) => ((index % Count) + Count) % Count;

        /// <summary>Show look <paramref name="index"/> (wrapped into range). Returns true when it changed.</summary>
        public bool Apply(int index, bool force = false)
        {
            if (Count == 0) return false;
            index = Mod(index);
            if (!force && index == current && looks[index].group && looks[index].group.activeSelf) return false;
            current = index;
            for (int i = 0; i < looks.Length; i++) if (looks[i].group) looks[i].group.SetActive(i == index);
            var look = looks[index];
            for (int b = 0; b < bones.Length; b++)
            {
                if (!bones[b] || look.hasRest == null || b >= look.hasRest.Length || !look.hasRest[b]) continue;
                bones[b].localPosition = look.restPositions[b];
                bones[b].localRotation = look.restRotations[b];
                bones[b].localScale = look.restScales[b];
            }
            if (lodGroup)
            {
                lodGroup.SetLODs(new[]
                {
                    new LOD(.42f, look.lod0), new LOD(.16f, look.lod1), new LOD(.012f, look.lod2),
                });
                lodGroup.RecalculateBounds();
            }
            return true;
        }
    }
}
