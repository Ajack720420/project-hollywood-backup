using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectHollywood.UI
{
    /// <summary>Letter spacing for one-line UI Text (tracked small caps on the HUD labels).</summary>
    [RequireComponent(typeof(Text))]
    public class HudTracking : BaseMeshEffect
    {
        public float spacing = 1.5f;
        private static readonly List<UIVertex> Verts = new List<UIVertex>();

        public override void ModifyMesh(VertexHelper vh)
        {
            if (!IsActive() || spacing == 0f) return;
            var text = GetComponent<Text>();
            Verts.Clear();
            vh.GetUIVertexStream(Verts);
            int glyphs = Verts.Count / 6;
            if (glyphs < 2) return;
            float shiftAll = text.alignment switch
            {
                TextAnchor.UpperCenter or TextAnchor.MiddleCenter or TextAnchor.LowerCenter => -(glyphs - 1) * spacing * .5f,
                TextAnchor.UpperRight or TextAnchor.MiddleRight or TextAnchor.LowerRight => -(glyphs - 1) * spacing,
                _ => 0f,
            };
            // Spaces make no glyph quads, so a word gap shows up as a jump between one glyph's right edge and the next one's
            // left: it gets extra room too, or tracked words run together.
            float extra = 0f, prevRight = float.MinValue, wordGap = text.fontSize * .18f;
            for (int g = 0; g < glyphs; g++)
            {
                float left = float.MaxValue, right = float.MinValue;
                for (int k = 0; k < 6; k++) { float x = Verts[g * 6 + k].position.x; left = Mathf.Min(left, x); right = Mathf.Max(right, x); }
                // A space is either missing (a gap) or a zero-width quad, depending on the text generator.
                if (g > 0 && (left - prevRight > wordGap || right - left < .01f)) extra += spacing * 2f;
                if (left < prevRight - text.fontSize) extra = 0f;   // a new line
                prevRight = right;
                for (int k = 0; k < 6; k++)
                {
                    var v = Verts[g * 6 + k];
                    v.position.x += g * spacing + extra + shiftAll;
                    Verts[g * 6 + k] = v;
                }
            }
            vh.Clear();
            vh.AddUIVertexTriangleStream(Verts);
        }
    }
}
