using UnityEngine;

namespace ProjectHollywood.Motion
{
    /// <summary>
    /// The players' clip-switch smoothing (PoseInertializer) for the other characters that pose themselves from a pack: the
    /// crowd (AmbientNpc), Diddy on the menu stage, and the pre-match cutscene puppets (locomotion plan phase 7). They used a
    /// two-slot cross-fade, which popped whenever a third clip came while a fade was still running: an extra hyped twice in a
    /// row, a dance cut short. Each frame: build the target pose; on the frame it switches to another clip, call
    /// <see cref="Switch"/> with the new clip's pose a moment earlier; then <see cref="Finish"/> lays the remaining gap on.
    /// </summary>
    public sealed class PoseSmoother
    {
        private readonly PoseInertializer _inertia;
        private int _lastFrame = int.MinValue / 2;

        public PoseSmoother(int bones) { _inertia = new PoseInertializer(bones); }

        /// <summary>How much of the last switch is still being smoothed out (degrees, the largest bone). For tests.</summary>
        public float GapDegrees => _inertia.LargestGapDegrees();
        public bool Smoothing => _inertia.Active;

        /// <summary>Forget the shown pose: the next one appears as it is (a hard cut, a teleport, a new body).</summary>
        public void Reset() => _inertia.Reset();

        /// <summary>
        /// The target jumps to another clip this frame. <paramref name="target"/> is the new pose now and
        /// <paramref name="targetBefore"/> the same clip <paramref name="dt"/> earlier. <paramref name="fadeSeconds"/> is the
        /// cross-fade this replaces (the half-life is 0.4 of it, as for the players).
        /// </summary>
        public void Switch(Quaternion[] target, Vector3 pelvis, Quaternion[] targetBefore, Vector3 pelvisBefore, float dt, float fadeSeconds, int every = 1)
        {
            if (Time.frameCount - _lastFrame > every) _inertia.Reset();
            _inertia.Begin(target, pelvis, targetBefore, pelvisBefore, dt, fadeSeconds * PoseInertializer.HalfLifePerFade);
        }

        /// <summary>
        /// Lays what is left of a switch onto this frame's target pose (in place) and remembers what is shown. A poser that
        /// updates only every few frames (a far extra) passes that number as <paramref name="every"/>.
        /// </summary>
        public void Finish(Quaternion[] pose, ref Vector3 pelvis, float dt, int every = 1)
        {
            // Not posed when it should have been (off screen, culled, a phone skipping it): there is nothing to carry on from.
            if (Time.frameCount - _lastFrame > every) _inertia.Reset();
            _lastFrame = Time.frameCount;
            _inertia.Apply(pose, ref pelvis, dt);
            _inertia.Record(pose, pelvis, dt);
        }
    }
}
