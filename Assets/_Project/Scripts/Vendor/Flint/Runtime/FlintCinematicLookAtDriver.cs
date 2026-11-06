using UnityEngine;

namespace Flint.WorldBuilder
{
    /// <summary>
    /// Applies a cinematic head/eye look through Unity's humanoid IK. FlintCinematicPlayer adds it to an actor's
    /// Animator object for LookAt cues and sets the target and weight each frame; the controller layer needs IK Pass.
    /// </summary>
    [AddComponentMenu("")]
    [DisallowMultipleComponent]
    public sealed class FlintCinematicLookAtDriver : MonoBehaviour
    {
        public Vector3 target;
        [Range(0f, 1f)] public float weight;
        [Range(0f, 1f)] public float bodyWeight = 0.15f;
        [Range(0f, 1f)] public float headWeight = 0.85f;
        [Range(0f, 1f)] public float eyesWeight = 1f;
        [Range(0f, 1f)] public float clampWeight = 0.6f;
        private Animator animator;

        private void OnAnimatorIK(int layerIndex)
        {
            if (animator == null) animator = GetComponent<Animator>();
            if (animator == null) return;
            animator.SetLookAtWeight(weight, bodyWeight, headWeight, eyesWeight, clampWeight);
            if (weight > 0f) animator.SetLookAtPosition(target);
        }
    }
}
