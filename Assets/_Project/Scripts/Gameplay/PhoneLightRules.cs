using System;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// Phones keep only a map's nearest lights on (PhoneLightBudget). URP shades at most 32 lights per camera on a phone
    /// and drops the rest in an order the level doesn't choose; Detroit alone has 470. A budget under that keeps the lights
    /// around the player and leaves room for flashlights, flashes and the match's own markers, which it never touches.
    /// </summary>
    public static class PhoneLightRules
    {
        /// <summary>Map lights kept on around the camera on Low, Medium and High (the Shadows tier, like the other phone rules).</summary>
        public static int Budget(int shadows) => shadows <= 0 ? 12 : shadows == 1 ? 18 : 24;

        /// <summary>
        /// A light already on stays on until this many more outrank it, so one at the edge of the budget doesn't flicker
        /// as the player walks.
        /// </summary>
        public const int Hysteresis = 3;

        /// <summary>Seconds between re-ranking the lights.</summary>
        public const float Interval = .2f;

        /// <summary>How far the camera is from the edge of a light's reach (negative inside it); smaller ranks first.</summary>
        public static float Key(float distance, float range) => distance - Math.Max(0f, range);

        /// <summary>
        /// Decides which lights stay on. <paramref name="keys"/> and <paramref name="on"/> hold <paramref name="count"/>
        /// lights (on: as they are now, updated in place); <paramref name="sortKeys"/> and <paramref name="order"/> are
        /// scratch at least as long. The budget's best-ranked lights come on; one already on stays on while it ranks inside
        /// the budget plus Hysteresis. Returns how many are on.
        /// </summary>
        public static int Choose(float[] keys, bool[] on, int count, int budget, float[] sortKeys, int[] order)
        {
            for (int i = 0; i < count; i++) { sortKeys[i] = keys[i]; order[i] = i; }
            Array.Sort(sortKeys, order, 0, count);
            int lit = 0;
            for (int rank = 0; rank < count; rank++)
            {
                int i = order[rank];
                on[i] = rank < budget || on[i] && rank < budget + Hysteresis;
                if (on[i]) lit++;
            }
            return lit;
        }
    }
}
