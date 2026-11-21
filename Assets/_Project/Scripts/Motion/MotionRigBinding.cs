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
        // The same mask softened at the waist (locomotion plan 3.3): an upper-body clip takes spine_01 by 0.3, spine_02 by
        // 0.6 and spine_03 by 0.85, so the hips and lower back keep what the legs are doing instead of hinging at one bone.
        public readonly float[] upperWeight;
        public static readonly string[] WaistBones = { "spine_01", "spine_02", "spine_03" };
        public static readonly float[] WaistShares = { .3f, .6f, .85f };
        // The hard mask as weights (1 from spine_01 up): for a swing that throws the whole trunk, Diddy's axe lunge, which
        // read soft and upright with the waist shares.
        public readonly float[] upperFull;
        public readonly Transform pelvis;
        public readonly int pelvisIndex;
        public readonly int missing;

        private MotionRigBinding(MotionPack pack, Transform[] bones, bool[] upper, int missing)
        {
            this.pack = pack; this.bones = bones; upperBody = upper; this.missing = missing;
            pelvisIndex = pack.PelvisIndex; pelvis = pelvisIndex >= 0 ? bones[pelvisIndex] : null;
            upperWeight = new float[bones.Length]; upperFull = new float[bones.Length];
            for (int i = 0; i < bones.Length; i++)
            {
                int waist = System.Array.IndexOf(WaistBones, pack.bones[i]);
                upperWeight[i] = !upper[i] ? 0f : waist >= 0 ? WaistShares[waist] : 1f;
                upperFull[i] = upper[i] ? 1f : 0f;
            }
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

        /// <summary>Blends the pose over the bones by a weight per bone (a soft mask), times the overall weight. Never the pelvis position.</summary>
        public void Apply(Quaternion[] rotations, float weight, float[] mask)
        {
            if (weight <= 0.0001f) return;
            for (int i = 0; i < bones.Length; i++)
            {
                float w = weight * mask[i];
                if (w <= 0.0001f) continue;
                bones[i].localRotation = w >= 0.9999f ? rotations[i] : Quaternion.Slerp(bones[i].localRotation, rotations[i], w);
            }
        }

        /// <summary>
        /// Adds a pose's change from a reference pose on top of what the bones hold (each bone's own local difference), by a
        /// weight per bone. A flinch played this way bends the running body instead of replacing it.
        /// </summary>
        public void ApplyAdditive(Quaternion[] rotations, Quaternion[] reference, float weight, float[] mask)
        {
            if (weight <= 0.0001f) return;
            for (int i = 0; i < bones.Length; i++)
            {
                float w = weight * mask[i];
                if (w <= 0.0001f) continue;
                var change = Quaternion.Inverse(reference[i]) * rotations[i];
                bones[i].localRotation = bones[i].localRotation * Quaternion.Slerp(Quaternion.identity, change, w);
            }
        }

        private Quaternion[] _scratch;

        public void ApplyClip(MotionClipData clip, float time, float weight = 1f, bool[] mask = null)
        {
            if (_scratch == null) _scratch = new Quaternion[bones.Length];
            var rotations = _scratch;
            pack.Sample(clip, time, rotations, out var p);
            Apply(rotations, p, weight, mask);
        }
    }
}
