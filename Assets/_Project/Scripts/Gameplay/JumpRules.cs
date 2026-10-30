using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    // Simulated with movement commands, rather than wall time, so the owner can replay it after a host correction.
    public struct JumpWindowState
    {
        public float buffered, grounded;
    }

    public static class JumpRules
    {
        public const float BufferSeconds = .14f, EdgeGraceSeconds = .10f;

        public static bool Step(ref JumpWindowState state, bool grounded, bool pressed, bool allowed, float dt)
        {
            if (!allowed) { state = default; return false; }
            state.buffered = pressed ? BufferSeconds : Mathf.Max(0f, state.buffered - dt);
            state.grounded = grounded ? EdgeGraceSeconds : Mathf.Max(0f, state.grounded - dt);
            if (state.buffered <= 0f || state.grounded <= 0f) return false;
            // Consume both windows. Only landing again can grant another jump.
            state = default;
            return true;
        }

        public static bool SameState(JumpWindowState a, JumpWindowState b) =>
            Mathf.Abs(a.buffered - b.buffered) < .0001f && Mathf.Abs(a.grounded - b.grounded) < .0001f;
    }
}
