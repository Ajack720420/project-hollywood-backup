using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectHollywood.UI
{
    /// <summary>A bar split into segments, lit up to <see cref="fill"/>; a pale chip shows health just lost.</summary>
    public class HudSegments : MaskableGraphic
    {
        public int count = 20;
        public float gap = 2f, slant;
        [Range(0, 1)] public float fill = 1f, chip;
        public Color on = Color.white, off = new Color(1, 1, 1, .12f), chipColor = new Color(1f, .86f, .72f, .9f);

        public void Show(float value, float lost, Color lit)
        {
            if (Mathf.Approximately(value, fill) && Mathf.Approximately(lost, chip) && lit == on) return;
            fill = value; chip = lost; on = lit; SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var r = GetPixelAdjustedRect();
            int n = Mathf.Max(1, count);
            float w = (r.width - gap * (n - 1)) / n;
            for (int i = 0; i < n; i++)
            {
                float x0 = r.xMin + i * (w + gap), x1 = x0 + w;
                float lit = Mathf.Clamp01(fill * n - i), lost = Mathf.Clamp01(chip * n - i);
                Color c = lit >= .999f ? on : lit > 0f ? Color.Lerp(off, on, lit) : lost > 0f ? chipColor : off;
                c *= color;
                int s = vh.currentVertCount;
                vh.AddVert(new Vector2(x0 + slant, r.yMax), c, Vector2.zero);
                vh.AddVert(new Vector2(x1 + slant, r.yMax), c, Vector2.zero);
                vh.AddVert(new Vector2(x1, r.yMin), c, Vector2.zero);
                vh.AddVert(new Vector2(x0, r.yMin), c, Vector2.zero);
                vh.AddTriangle(s, s + 1, s + 2); vh.AddTriangle(s, s + 2, s + 3);
            }
        }
    }
}
