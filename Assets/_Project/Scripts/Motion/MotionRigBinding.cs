using System.Collections.Generic;
using UnityEngine;

namespace ProjectHollywood.Motion
{
    // Connects a baked MotionPack to the bone transforms of one spawned character visual.
    public sealed class MotionRigBinding
    {
        public readonly MotionPack pack;
        public readonly Transform[] bones;
        public readonly bool[] upperBody;
        public readonly Transform pelvis;
        public readonly int pelvisIndex;
        public readonly int missing;

        private MotionRigBinding(MotionPack pack, Transform[] bones, bool[] upper, int missing)
        {
            this.pack = pack; this.bones = bones; upperBody = upper; this.missing = missing;
            pelvisIndex = pack.PelvisIndex; pelvis = pelvisIndex >= 0 ? bones[pelvisIndex] : null;
        }

        public static MotionRigBinding Bind(GameObject visualRoot, MotionPack pack)
        {
            if (!visualRoot || pack == null) return null;
            var byName = new Dictionary<string, Transform>();
            foreach (var t in visualRoot.GetComponentsInChildren<Transform>(true))
                if (!byName.ContainsKey(t.name)) byName[t.name] = t;
            var bones = new Transform[pack.bones.Length]; int missing = 0;
            for (int i = 0; i < bones.Length; i++) if (!byName.TryGetValue(pack.bones[i], out bones[i])) missing++;
            if (missing > 0 || pack.PelvisIndex < 0) return null;
            byName.TryGetValue("spine_01", out var spine);
            var upper = new bool[bones.Length];
            for (int i = 0; i < bones.Length; i++) upper[i] = spine != null && (bones[i] == spine || bones[i].IsChildOf(spine));
            return new MotionRigBinding(pack, bones, upper, missing);
        }

        // Blends the supplied pose over whatever the bones currently hold. Weight 1 replaces it.
        // When mask is non-null only bones flagged in it are affected (weighted by weight).
        public void Apply(Quaternion[] rotations, Vector3 pelvisPosition, float weight, bool[] mask = null)
        {
            if (weight <= 0.0001f) return;
            for (int i = 0; i < bones.Length; i++)
            {
                if (mask != null && !mask[i]) continue;
                var bone = bones[i];
                bone.localRotation = weight >= 0.9999f ? rotations[i] : Quaternion.Slerp(bone.localRotation, rotations[i], weight);
            }
            if (mask == null && pelvis != null)
                pelvis.localPosition = weight >= 0.9999f ? pelvisPosition : Vector3.Lerp(pelvis.localPosition, pelvisPosition, weight);
        }

        public void ApplyClip(MotionClipData clip, float time, float weight = 1f, bool[] mask = null)
        {
            var rotations = new Quaternion[bones.Length];
            pack.Sample(clip, time, rotations, out var p);
            Apply(rotations, p, weight, mask);
        }
    }
}
