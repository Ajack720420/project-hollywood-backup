using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectHollywood.UI
{
    // Vector art for the match HUD ("VIP all-access pass meets tabloid exposé"): every card, ticket, slip, bar and icon is
    // a UI mesh built here, so the HUD has slanted edges, gradients and hairlines without any texture assets.

    /// <summary>A four-sided card whose corners can be pulled in (slants, trapezoids), with a gradient, an optional inner
    /// outline and an optional torn receipt edge along the bottom. The vertex colours multiply <see cref="Graphic.color"/>,
    /// so code that tints or flashes the card through color keeps working.</summary>
    public class HudShape : MaskableGraphic
    {
        public float insetTopLeft, insetTopRight, insetBottomLeft, insetBottomRight;
        public Color top = Color.white, bottom = Color.white;
        public bool horizontal;            // gradient runs left (top) to right (bottom) instead of top to bottom
        public bool fill = true;
        public float outline;              // inner outline thickness, 0 = none
        public Color outlineColor = Color.white;
        public int teeth;                  // torn bottom edge: number of teeth (receipt slips)
        public float toothDepth = 5f;

        public HudShape Set(Color topColor, Color bottomColor) { top = topColor; bottom = bottomColor; SetVerticesDirty(); return this; }
        public HudShape Slant(float topLeft, float topRight, float bottomRight, float bottomLeft)
        {
            insetTopLeft = topLeft; insetTopRight = topRight; insetBottomRight = bottomRight; insetBottomLeft = bottomLeft;
            SetVerticesDirty(); return this;
        }
        public HudShape Outline(float thickness, Color colour) { outline = thickness; outlineColor = colour; SetVerticesDirty(); return this; }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var r = GetPixelAdjustedRect();
            var outlinePts = Corners(r, 0f);
            if (fill)
            {
                if (teeth > 0) Torn(vh, r);
                else Quad(vh, outlinePts[0], outlinePts[1], outlinePts[2], outlinePts[3], r, false);
            }
            if (outline > 0f && teeth == 0)
            {
                var inner = Corners(r, outline);
                for (int i = 0; i < 4; i++)
                {
                    int j = (i + 1) % 4;
                    Quad(vh, outlinePts[i], outlinePts[j], inner[j], inner[i], r, true);
                }
            }
        }

        // Clockwise from top left.
        private Vector2[] Corners(Rect r, float shrink)
        {
            return new[]
            {
                new Vector2(r.xMin + insetTopLeft + shrink, r.yMax - shrink),
                new Vector2(r.xMax - insetTopRight - shrink, r.yMax - shrink),
                new Vector2(r.xMax - insetBottomRight - shrink, r.yMin + shrink),
                new Vector2(r.xMin + insetBottomLeft + shrink, r.yMin + shrink),
            };
        }

        private Color32 Tint(Vector2 p, Rect r, bool isOutline)
        {
            if (isOutline) return outlineColor * color;
            float t = horizontal ? Mathf.InverseLerp(r.xMin, r.xMax, p.x) : Mathf.InverseLerp(r.yMax, r.yMin, p.y);
            return Color.Lerp(top, bottom, t) * color;
        }

        private void Quad(VertexHelper vh, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Rect r, bool isOutline)
        {
            int start = vh.currentVertCount;
            vh.AddVert(a, Tint(a, r, isOutline), Vector2.zero);
            vh.AddVert(b, Tint(b, r, isOutline), Vector2.zero);
            vh.AddVert(c, Tint(c, r, isOutline), Vector2.zero);
            vh.AddVert(d, Tint(d, r, isOutline), Vector2.zero);
            vh.AddTriangle(start, start + 1, start + 2);
            vh.AddTriangle(start, start + 2, start + 3);
        }

        // A slip with a zig-zag tear along the bottom: a strip per tooth, each a quad down to the tooth's valley plus its point.
        private void Torn(VertexHelper vh, Rect r)
        {
            float w = r.width / teeth;
            for (int i = 0; i < teeth; i++)
            {
                float x0 = r.xMin + i * w, x1 = x0 + w, mid = x0 + w * .5f, valley = r.yMin + toothDepth;
                Quad(vh, new Vector2(x0, r.yMax), new Vector2(x1, r.yMax), new Vector2(x1, valley), new Vector2(x0, valley), r, false);
                int start = vh.currentVertCount;
                var tip = new Vector2(mid, r.yMin);
                vh.AddVert(new Vector2(x0, valley), Tint(new Vector2(x0, valley), r, false), Vector2.zero);
                vh.AddVert(new Vector2(x1, valley), Tint(new Vector2(x1, valley), r, false), Vector2.zero);
                vh.AddVert(tip, Tint(tip, r, false), Vector2.zero);
                vh.AddTriangle(start, start + 1, start + 2);
            }
        }
    }
}
