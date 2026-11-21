using System.Runtime.CompilerServices;
using UnityEngine;

namespace ProjectHollywood.Motion
{
    /// <summary>
    /// Where the feet are in a pack's clips, for <see cref="GaitMatchRules"/>: the left foot minus the right foot, in the
    /// visual root's own space and in leg lengths. A loop is measured frame by frame once and kept for as long as its
    /// clip lives. Measuring poses the rig's bones for a moment and puts every one back exactly as it was, so nothing of it
    /// is ever drawn.
    /// </summary>
    public sealed class GaitFeatures
    {
        /// <summary>Per frame: left foot minus right foot (leg lengths), and how fast that changes (per clip second).</summary>
        public readonly Vector3[] feet, speed;

        private GaitFeatures(Vector3[] feet, Vector3[] speed) { this.feet = feet; this.speed = speed; }

        private static readonly ConditionalWeakTable<MotionClipData, GaitFeatures> Measured = new ConditionalWeakTable<MotionClipData, GaitFeatures>();

        /// <summary>Reads the feet of one bound rig. Null from <see cref="For"/> when the pack has no legs to read.</summary>
        public sealed class Probe
        {
            private readonly MotionRigBinding _binding;
            private readonly Transform _space, _footL, _footR;
            private readonly float _legLength;
            private readonly Quaternion[] _saved, _pose;

            private Probe(MotionRigBinding binding, Transform space, Transform footL, Transform footR, float legLength)
            {
                _binding = binding; _space = space; _footL = footL; _footR = footR; _legLength = legLength;
                _saved = new Quaternion[binding.bones.Length]; _pose = new Quaternion[binding.bones.Length];
            }

            public static Probe For(MotionRigBinding binding, Transform space)
            {
                if (binding == null || !space || binding.pelvis == null) return null;
                Transform Find(string name)
                {
                    int i = System.Array.IndexOf(binding.pack.bones, name);
                    return i >= 0 ? binding.bones[i] : null;
                }
                Transform thigh = Find("thigh_l"), calf = Find("calf_l"), footL = Find("foot_l"), footR = Find("foot_r");
                if (!thigh || !calf || !footL || !footR) return null;
                // Bone lengths do not change with the pose, so this is the leg's length whatever the rig holds right now.
                float leg = space.InverseTransformVector(calf.position - thigh.position).magnitude + space.InverseTransformVector(footL.position - calf.position).magnitude;
                return leg > 1e-4f ? new Probe(binding, space, footL, footR, leg) : null;
            }

            /// <summary>The feet as the rig holds them right now.</summary>
            public Vector3 FeetNow() => _space.InverseTransformVector(_footL.position - _footR.position) / _legLength;

            /// <summary>The feet of a clip at a time (seconds).</summary>
            public Vector3 FeetAt(MotionClipData clip, float time)
            {
                Save();
                try { Pose(clip, time); return FeetNow(); }
                finally { Restore(); }
            }

            /// <summary>Every frame of a loop, measured once and kept.</summary>
            public GaitFeatures Measure(MotionClipData clip)
            {
                if (clip == null || clip.frames < 2) return null;
                if (Measured.TryGetValue(clip, out var known)) return known;
                var feet = new Vector3[clip.frames];
                Save();
                try
                {
                    for (int f = 0; f < clip.frames; f++) { Pose(clip, f / clip.fps); feet[f] = FeetNow(); }
                }
                finally { Restore(); }
                var measured = new GaitFeatures(feet, GaitMatchRules.LoopSpeeds(feet, clip.fps));
                Measured.Add(clip, measured);
                return measured;
            }

            private Vector3 _savedPelvis;

            private void Save()
            {
                var bones = _binding.bones;
                for (int i = 0; i < bones.Length; i++) _saved[i] = bones[i].localRotation;
                _savedPelvis = _binding.pelvis.localPosition;
            }

            private void Restore()
            {
                var bones = _binding.bones;
                for (int i = 0; i < bones.Length; i++) bones[i].localRotation = _saved[i];
                _binding.pelvis.localPosition = _savedPelvis;
            }

            private void Pose(MotionClipData clip, float time)
            {
                _binding.pack.Sample(clip, time, _pose, out var pelvis);
                var bones = _binding.bones;
                for (int i = 0; i < bones.Length; i++) bones[i].localRotation = _pose[i];
                _binding.pelvis.localPosition = pelvis;
            }
        }
    }
}
