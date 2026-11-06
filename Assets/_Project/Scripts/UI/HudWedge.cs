using UnityEngine;
using UnityEngine.UI;

namespace ProjectHollywood.UI
{
    /// <summary>A slice of a ring (or a whole disc), centred in its rect: the weapon wheel's slots. Angles are degrees clockwise from the top.</summary>
    public class HudWedge : MaskableGraphic
    {
        public float centre, sweep = 360f, inner, outer = 1f;

        public HudWedge Shape(float centreDegrees, float sweepDegrees, float innerRadius, float outerRadius)
        {
            centre = centreDegrees; sweep = sweepDegrees; inner = innerRadius; outer = outerRadius;
            SetVerticesDirty(); return this;
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var r = GetPixelAdjustedRect();
            float radius = Mathf.Min(r.width, r.height) * .5f;
            Vector2 middle = r.center;
            int steps = Mathf.Max(2, Mathf.CeilToInt(sweep / 5f));
            Color32 c = color;
            for (int i = 0; i <= steps; i++)
            {
                float a = (centre - sweep * .5f + sweep * i / steps) * Mathf.Deg2Rad;
                Vector2 along = new Vector2(Mathf.Sin(a), Mathf.Cos(a));
                vh.AddVert(middle + along * (radius * inner), c, Vector2.zero);
                vh.AddVert(middle + along * (radius * outer), c, Vector2.zero);
                if (i == 0) continue;
                int s = vh.currentVertCount - 4;
                vh.AddTriangle(s, s + 1, s + 3); vh.AddTriangle(s, s + 3, s + 2);
            }
        }
    }
}
