using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectHollywood.UI
{
    /// <summary>Line art: strokes given in the rect's 0..1 space (y up), drawn at a fixed thickness with square joints.
    /// Used for the icons on the ability tickets, the heartbeat trace and the chevrons.</summary>
    public class HudStrokes : MaskableGraphic
    {
        public float thickness = 2f;
        private Vector2[][] _strokes = new Vector2[0][];

        // The same strokes again (a trace drawn every frame from fixed steps) leave the mesh as it is.
        public HudStrokes Draw(Vector2[][] strokes)
        {
            if (strokes != null && ReferenceEquals(strokes, _strokes)) return this;
            _strokes = strokes ?? new Vector2[0][]; SetVerticesDirty(); return this;
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var r = GetPixelAdjustedRect();
            Color32 c = color;
            foreach (var stroke in _strokes)
            {
                if (stroke == null) continue;
                for (int i = 0; i + 1 < stroke.Length; i++)
                {
                    Vector2 a = new Vector2(r.xMin + stroke[i].x * r.width, r.yMin + stroke[i].y * r.height);
                    Vector2 b = new Vector2(r.xMin + stroke[i + 1].x * r.width, r.yMin + stroke[i + 1].y * r.height);
                    Vector2 d = b - a;
                    if (d.sqrMagnitude < 1e-6f) continue;
                    Vector2 along = d.normalized * thickness * .5f, side = new Vector2(-along.y, along.x);
                    a -= along; b += along;   // square caps, so joints close
                    int s = vh.currentVertCount;
                    vh.AddVert(a + side, c, Vector2.zero); vh.AddVert(b + side, c, Vector2.zero);
                    vh.AddVert(b - side, c, Vector2.zero); vh.AddVert(a - side, c, Vector2.zero);
                    vh.AddTriangle(s, s + 1, s + 2); vh.AddTriangle(s, s + 2, s + 3);
                }
            }
        }
    }
}
