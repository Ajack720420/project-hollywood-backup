using UnityEngine;

namespace ProjectHollywood.UI
{
    /// <summary>Small generated HUD shapes (no art assets): a diamond pin, an edge chevron and a disc, made once, antialiased.</summary>
    public static class HudSprites
    {
        private static Sprite _diamond, _arrow, _disc;

        /// <summary>A white diamond with a dark rim, for world marker pins (tint it with the marker colour).</summary>
        public static Sprite Diamond => _diamond ??= Make(48, (x, y) =>
        {
            float d = Mathf.Abs(x) + Mathf.Abs(y);
            if (d > .95f) return (0f, 0f);
            return d > .72f ? (.12f, .9f) : (1f, 1f);
        });

        /// <summary>A chevron pointing right (+x), for markers pinned to the screen edge.</summary>
        public static Sprite Arrow => _arrow ??= Make(48, (x, y) =>
        {
            var tip = new Vector2(.9f, 0f); var top = new Vector2(-.7f, .75f); var notch = new Vector2(-.25f, 0f); var bottom = new Vector2(-.7f, -.75f);
            var p = new Vector2(x, y);
            return InTriangle(p, tip, top, notch) || InTriangle(p, tip, notch, bottom) ? (1f, 1f) : (0f, 0f);
        });

        /// <summary>A see-through white disc with a solid rim, for on-screen touch buttons (tint it).</summary>
        public static Sprite Disc => _disc ??= Make(96, (x, y) =>
        {
            float r = Mathf.Sqrt(x * x + y * y);
            if (r > .97f) return (0f, 0f);
            return r > .88f ? (1f, 1f) : (1f, .5f);
        });

        private static bool InTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float Cross(Vector2 o, Vector2 u, Vector2 v) => (u.x - o.x) * (v.y - o.y) - (u.y - o.y) * (v.x - o.x);
            float d1 = Cross(a, b, p), d2 = Cross(b, c, p), d3 = Cross(c, a, p);
            bool negative = d1 < 0 || d2 < 0 || d3 < 0, positive = d1 > 0 || d2 > 0 || d3 > 0;
            return !(negative && positive);
        }

        // Coordinates are -1..1 across the sprite; the shape returns (brightness, coverage) at a point. Each pixel averages
        // 4x4 samples, so the edges come out smooth.
        private static Sprite Make(int size, System.Func<float, float, (float value, float alpha)> shape)
        {
            const int Samples = 4;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "HUD sprite" };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float value = 0f, alpha = 0f;
                    for (int sy = 0; sy < Samples; sy++)
                        for (int sx = 0; sx < Samples; sx++)
                        {
                            float u = (x + (sx + .5f) / Samples) / size * 2f - 1f, v = (y + (sy + .5f) / Samples) / size * 2f - 1f;
                            var (sv, sa) = shape(u, v);
                            value += sv * sa; alpha += sa;
                        }
                    float a = alpha / (Samples * Samples);
                    byte c = (byte)(Mathf.Clamp01(alpha > 0f ? value / alpha : 0f) * 255);
                    pixels[y * size + x] = new Color32(c, c, c, (byte)(Mathf.Clamp01(a) * 255));
                }
            texture.SetPixels32(pixels); texture.Apply();
            return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(.5f, .5f), size);
        }
    }
}
