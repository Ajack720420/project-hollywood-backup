using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectHollywood.UI
{
    /// <summary>A disc with a soft edge: marquee bulbs (with a glow when <see cref="glow"/> is set) and hole punches.</summary>
    public class HudDisc : MaskableGraphic
    {
        public float glow;   // extra radius of a fading halo, in canvas units

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var r = GetPixelAdjustedRect();
            Vector2 centre = r.center;
            float radius = Mathf.Min(r.width, r.height) * .5f;
            const int Sides = 20;
            Color32 solid = color, clear = new Color(color.r, color.g, color.b, 0f), halo = new Color(color.r, color.g, color.b, color.a * .45f);
            vh.AddVert(centre, solid, Vector2.zero);
            for (int i = 0; i < Sides; i++)
            {
                float a = i * Mathf.PI * 2f / Sides;
                var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                vh.AddVert(centre + dir * radius, solid, Vector2.zero);                     // 1 + 3i
                vh.AddVert(centre + dir * (radius + .8f), glow > 0f ? halo : clear, Vector2.zero); // antialias rim
                vh.AddVert(centre + dir * (radius + .8f + glow), clear, Vector2.zero);       // halo edge
            }
            for (int i = 0; i < Sides; i++)
            {
                int a = 1 + i * 3, b = 1 + ((i + 1) % Sides) * 3;
                vh.AddTriangle(0, a, b);
                vh.AddTriangle(a, a + 1, b + 1); vh.AddTriangle(a, b + 1, b);
                if (glow > 0f) { vh.AddTriangle(a + 1, a + 2, b + 2); vh.AddTriangle(a + 1, b + 2, b + 1); }
            }
        }
    }
}
