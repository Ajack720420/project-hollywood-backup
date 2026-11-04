using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>What the toggle remembers between frames (GameControls keeps one for the local player).</summary>
    public struct SprintLatch
    {
        public bool on, moved;
        public float still;
    }

    /// <summary>
    /// Toggle sprint (GAMEPLAY › ASSISTS): a press of the sprint button starts a sprint that keeps going without holding it,
    /// a second press ends it, and so does stopping. Tapping it while standing still waits for you to move off, so tap then
    /// go works. A moment's grace covers the stick or keys passing through the middle on a change of direction. Pure, for
    /// the headless tests.
    /// </summary>
    public static class SprintToggleRules
    {
        /// <summary>Movement is already deadzoned: only an almost-centred stick counts as stopping, with turn-around grace.</summary>
        public const float StillPush = .05f, StopGrace = .3f;

        /// <summary>
        /// Whether to sprint this frame. With the toggle off it's simply the button held, and the latch is cleared so
        /// switching the setting mid-match can't leave a sprint stuck on.
        /// </summary>
        public static bool Step(ref SprintLatch latch, bool toggle, bool pressed, bool held, Vector2 move, float deltaTime)
        {
            if (!toggle) { latch = default; return held; }
            bool moving = move.sqrMagnitude > StillPush * StillPush;
            if (pressed) { latch.on = !latch.on; latch.moved = moving; latch.still = 0f; }
            if (!latch.on) return false;
            if (moving) { latch.moved = true; latch.still = 0f; }
            else if (latch.moved)
            {
                latch.still += Mathf.Max(0f, deltaTime);
                if (latch.still >= StopGrace) latch = default;
            }
            return latch.on;
        }
    }
}
