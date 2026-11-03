using UnityEngine;

namespace ProjectHollywood.UI
{
    public static class MenuTouchRules
    {
        public static int StepDirection(float x, float min, float max) => x < (min + max) * .5f ? -1 : 1;

        /// <summary>
        /// The left half of a landscape phone: PLAY SOLO and HANGOUT across the top, then the other six in two columns, so Diddy on
        /// the club stage stays in view on the right. The header and the status/reconnect strip keep their room.
        /// </summary>
        public static void FrontButtonBounds(int index, out Vector2 min, out Vector2 max)
        {
            const float left = .04f, right = .50f, gap = .012f, height = .125f;
            float width = (right - left - gap) * .5f;
            // PLAY SOLO and HANGOUT share the top row; the rest go two to a row beneath.
            int row = index <= 1 ? -1 : (index - 2) / 2, column = index <= 1 ? System.Math.Max(0, index) : (index - 2) % 2;
            float x = left + column * (width + gap), y = .485f - row * .14f;
            min = new Vector2(x, y); max = new Vector2(x + width, y + height);
        }
    }
}
