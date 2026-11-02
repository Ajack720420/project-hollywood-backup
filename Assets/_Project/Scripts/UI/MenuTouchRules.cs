using UnityEngine;

namespace ProjectHollywood.UI
{
    public static class MenuTouchRules
    {
        public static int StepDirection(float x, float min, float max) => x < (min + max) * .5f ? -1 : 1;

        /// <summary>Six large tiles, then Credits and Exit side by side, leaving room for the header and reconnect actions.</summary>
        public static void FrontButtonBounds(int index, out Vector2 min, out Vector2 max)
        {
            if (index >= 6) { float left = index == 6 ? .205f : .515f; min = new Vector2(left, .20f); max = new Vector2(left + .28f, .33f); return; }
            float x = .05f + (index % 3) * .31f;
            float y = index < 3 ? .59f : .39f;
            min = new Vector2(x, y); max = new Vector2(x + .28f, y + .16f);
        }
    }
}
