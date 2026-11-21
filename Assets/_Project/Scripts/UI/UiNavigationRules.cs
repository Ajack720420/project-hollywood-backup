using System;
using System.Collections.Generic;

namespace ProjectHollywood.UI
{
    /// <summary>One selectable's box, in any units shared by the whole menu (x to the right, y up).</summary>
    public struct NavRect
    {
        public float xMin, yMin, xMax, yMax;

        public NavRect(float xMin, float yMin, float xMax, float yMax)
        {
            this.xMin = Math.Min(xMin, xMax); this.xMax = Math.Max(xMin, xMax);
            this.yMin = Math.Min(yMin, yMax); this.yMax = Math.Max(yMin, yMax);
        }
    }

    public enum NavDirection { Up, Down, Left, Right }

    /// <summary>
    /// Controller navigation by where things are on screen. The menus used to be one flat list: Down meant "the next
    /// button in the order it was made" and Left/Right were the same two moves, so in the pause menu's three-column grid
    /// Down went sideways, and Up from RESUME landed on LEAVE MATCH. Here a press goes to what lies that way:
    /// Up/Down to the nearest row, preferring what sits in the same column; Left/Right only along the row. Running off an
    /// end wraps to the far end of the same column or row, so a list still goes round.
    /// Pure geometry: UiNavigation reads the boxes and applies the result.
    /// </summary>
    public static class UiNavigationRules
    {
        public const int None = -1;
        // A candidate out to the side costs twice its sideways gap; among aligned ones the best centred wins.
        private const float SidewaysWeight = 2f, CentreWeight = .25f;
        // Boxes whose edges are this close (a share of the smaller box) count as in line with each other.
        private const float InLineShare = .1f;

        /// <summary>
        /// Is there a layout to go by? Boxes read before the canvas has been laid out all sit on one point; the caller
        /// then keeps the flat order.
        /// </summary>
        public static bool HasLayout(IReadOnlyList<NavRect> rects)
        {
            if (rects == null || rects.Count == 0) return false;
            float xMin = float.PositiveInfinity, yMin = float.PositiveInfinity, xMax = float.NegativeInfinity, yMax = float.NegativeInfinity;
            for (int i = 0; i < rects.Count; i++)
            {
                var r = rects[i];
                if (float.IsNaN(r.xMin) || float.IsNaN(r.yMin) || float.IsNaN(r.xMax) || float.IsNaN(r.yMax) ||
                    float.IsInfinity(r.xMin) || float.IsInfinity(r.yMin) || float.IsInfinity(r.xMax) || float.IsInfinity(r.yMax)) return false;
                xMin = Math.Min(xMin, r.xMin); yMin = Math.Min(yMin, r.yMin); xMax = Math.Max(xMax, r.xMax); yMax = Math.Max(yMax, r.yMax);
            }
            return xMax - xMin > 0f && yMax - yMin > 0f;
        }

        /// <summary>The index a press of <paramref name="direction"/> moves to from <paramref name="from"/>, or None.</summary>
        public static int Neighbor(IReadOnlyList<NavRect> rects, int from, NavDirection direction)
        {
            if (rects == null || from < 0 || from >= rects.Count) return None;
            bool vertical = direction == NavDirection.Up || direction == NavDirection.Down;
            float sign = direction == NavDirection.Up || direction == NavDirection.Right ? 1f : -1f;
            Split(rects[from], vertical, out float aMin, out float aMax, out float cMin, out float cMax);
            float aCentre = (aMin + aMax) * .5f, cCentre = (cMin + cMax) * .5f;

            int best = None, wrap = None;
            float bestScore = float.PositiveInfinity;
            float wrapGap = float.PositiveInfinity, wrapFar = float.NegativeInfinity, wrapOff = float.PositiveInfinity;
            for (int i = 0; i < rects.Count; i++)
            {
                if (i == from) continue;
                Split(rects[i], vertical, out float bMin, out float bMax, out float dMin, out float dMax);
                float bCentre = (bMin + bMax) * .5f;
                float sideways = Math.Max(0f, Math.Max(cMin, dMin) - Math.Min(cMax, dMax));
                float inLine = InLineShare * Math.Min(cMax - cMin, dMax - dMin);
                float offCentre = Math.Abs(cCentre - (dMin + dMax) * .5f);
                // That way means its middle lies beyond this box's edge on that side; anything else is in the same row
                // (or column) and belongs to the other pair of directions.
                bool ahead = sign > 0f ? bCentre > aMax : bCentre < aMin;
                bool behind = sign > 0f ? bCentre < aMin : bCentre > aMax;
                if (ahead)
                {
                    if (!vertical && sideways > inLine) continue;   // Left/Right stay in the row
                    float gap = sign > 0f ? Math.Max(0f, bMin - aMax) : Math.Max(0f, aMin - bMax);
                    float score = gap + SidewaysWeight * sideways + CentreWeight * offCentre;
                    if (score < bestScore) { bestScore = score; best = i; }
                }
                else if (behind)
                {
                    // Off the end: round to the far end of this column (or row). In line first, then the farthest,
                    // then the best centred.
                    if (!vertical && sideways > inLine) continue;
                    float lineGap = sideways <= inLine ? 0f : sideways;
                    float far = Math.Abs(bCentre - aCentre);
                    float tie = 1e-3f * Math.Max(far, wrapFar < 0f ? far : wrapFar);
                    bool better = lineGap < wrapGap - 1e-6f
                        || (Math.Abs(lineGap - wrapGap) <= 1e-6f && (far > wrapFar + tie || (Math.Abs(far - wrapFar) <= tie && offCentre < wrapOff)));
                    if (wrap == None || better) { wrap = i; wrapGap = lineGap; wrapFar = far; wrapOff = offCentre; }
                }
            }
            return best != None ? best : wrap;
        }

        // "Along" is the axis of travel, "across" the other one.
        private static void Split(in NavRect r, bool vertical, out float alongMin, out float alongMax, out float acrossMin, out float acrossMax)
        {
            if (vertical) { alongMin = r.yMin; alongMax = r.yMax; acrossMin = r.xMin; acrossMax = r.xMax; }
            else { alongMin = r.xMin; alongMax = r.xMax; acrossMin = r.yMin; acrossMax = r.yMax; }
        }
    }
}
