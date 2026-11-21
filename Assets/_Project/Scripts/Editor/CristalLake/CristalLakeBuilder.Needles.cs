#if UNITY_EDITOR
using UnityEngine;

namespace ProjectHollywood.Editor.CristalLake
{
    // Pine needles (2026-11-07, user: "improve something more impactful on the level"). The pines are in nearly every view, and
    // their foliage was a generic leaf-pile photo tinted almost black with no normal map: every tree read as a flat dark cone.
    // This draws a tileable sheet of fir sprigs instead - a twig with needles off both sides, angled forward, darker at the twig
    // and lighter at the tips, sprigs layered so the upper ones sit higher - with dark gaps between, and a normal map from the
    // same height field, so the moon and the lamps pick out clumps of needles. 512 px repeated twice per 2 m tile (needles
    // 3-4 cm). No triangles added. Drawn once into Generated/Textures (delete the PNGs to redraw).
    public static partial class CristalLakeBuilder
    {
        static float[] needleHeight; static Color[] needleColour;

        static void DrawNeedles()
        {
            if (needleHeight != null) return;
            const int n = BarkSize;
            needleHeight = new float[n * n]; needleColour = new Color[n * n];
            var r = new System.Random(5);
            float F(float a, float b) => (float)(a + r.NextDouble() * (b - a));

            void Stamp(float x0, float y0, float x1, float y1, float h0, float h1, Color col, float width)
            {
                int steps = Mathf.Max(1, Mathf.CeilToInt(Mathf.Sqrt((x1 - x0) * (x1 - x0) + (y1 - y0) * (y1 - y0)) * 1.5f));
                for (int i = 0; i <= steps; i++)
                {
                    float t = i / (float)steps, x = Mathf.Lerp(x0, x1, t), y = Mathf.Lerp(y0, y1, t), h = Mathf.Lerp(h0, h1, t);
                    for (int dy = -1; dy <= 1; dy++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            int xi = Mathf.RoundToInt(x) + dx, yi = Mathf.RoundToInt(y) + dy;
                            float d = Mathf.Sqrt((xi - x) * (xi - x) + (yi - y) * (yi - y)), a = 1f - d / (width + .5f);
                            if (a <= 0f) continue;
                            int k = ((yi % n + n) % n) * n + (xi % n + n) % n;
                            if (h * a > needleHeight[k]) { needleHeight[k] = h * a; needleColour[k] = col; }
                        }
                }
            }

            for (int s = 0; s < 330; s++)
            {
                float x = F(0f, n), y = F(0f, n), ang = F(0f, Mathf.PI * 2f), length = F(40f, 90f), lift = F(.35f, 1f);
                float dx = Mathf.Cos(ang), dy = Mathf.Sin(ang);
                float tw = F(.8f, 1.2f);
                Stamp(x, y, x + dx * length, y + dy * length, lift * .7f, lift * .75f, new Color(.09f, .07f, .045f) * tw, .8f);
                var green = new Color(.075f, .115f, .07f) * F(.75f, 1.3f);
                for (float k = 2f; k < length; k += 2.2f)
                {
                    float px = x + dx * k, py = y + dy * k;
                    foreach (int side in new[] { -1, 1 })
                    {
                        float a2 = ang + side * F(.6f, 1f), nl = F(12f, 20f) * (1f - .35f * k / length);
                        var tip = green * F(1.05f, 1.35f) + new Color(.015f, .02f, 0f);
                        float ex = px + Mathf.Cos(a2) * nl, ey = py + Mathf.Sin(a2) * nl;
                        Stamp(px, py, (px + ex) * .5f, (py + ey) * .5f, lift * .85f, lift * .95f, green, .55f);
                        Stamp((px + ex) * .5f, (py + ey) * .5f, ex, ey, lift * .95f, lift * .8f, tip, .5f);
                    }
                }
            }
        }

        /// <summary>The needle colour, stored x4 and gamma-encoded (the material's tint brings it back down to a dark conifer).</summary>
        static Color[] NeedleAlbedoPixels()
        {
            DrawNeedles();
            var gap = new Color(.018f, .026f, .02f);
            var px = new Color[needleHeight.Length];
            for (int i = 0; i < px.Length; i++)
            {
                float h = needleHeight[i];
                var c = h > 0f ? needleColour[i] * (.55f + .45f * h) : gap;
                px[i] = new Color(Mathf.Pow(Mathf.Clamp01(c.r * 4f), 1f / 2.2f), Mathf.Pow(Mathf.Clamp01(c.g * 4f), 1f / 2.2f), Mathf.Pow(Mathf.Clamp01(c.b * 4f), 1f / 2.2f), 1f);
            }
            return px;
        }

        static Color[] NeedleNormalPixels() { DrawNeedles(); return NormalsFrom(needleHeight); }

        // Ferns: one frond drawn as a cut-out (alpha) sheet, u across the frond, v from the crown to the tip: a rachis down the
        // middle and paired leaflets angled toward the tip, tapering; mapped along each frond strip (Fern), so the ferns read as
        // lacy fronds instead of solid green blades.
        const int FernW = 128, FernH = 256;
        static Color[] FernFrondPixels()
        {
            var px = new Color[FernW * FernH];
            var r = new System.Random(9);
            for (int i = 0; i < px.Length; i++) px[i] = new Color(0f, 0f, 0f, 0f);
            void Dot(int x, int y, Color c) { if (x < 0 || x >= FernW || y < 0 || y >= FernH) return; px[y * FernW + x] = c; }
            Color G(float k) { var c = new Color(.2f, .36f, .12f) * k; return new Color(Mathf.Pow(c.r, 1f / 2.2f), Mathf.Pow(c.g, 1f / 2.2f), Mathf.Pow(c.b, 1f / 2.2f), 1f); }
            // Leaflets first, then the rachis over them.
            for (float y = 5f; y < FernH - 4f; y += 5.5f)
            {
                float v = y / FernH, reach = (FernW * .48f) * (1f - .55f * v * v);
                foreach (int side in new[] { -1, 1 })
                {
                    float y0 = y + (side > 0 ? 3.5f : 0f), shade = .8f + .35f * (float)r.NextDouble();
                    for (float s = 0f; s <= 1f; s += 1f / 70f)
                    {
                        float cx = FernW * .5f + side * s * reach, cy = y0 + s * reach * .55f;   // angled toward the tip
                        float half = Mathf.Lerp(5.4f, .9f, s) * (1f - .35f * v);   // (v2: thicker, or the fronds thinned to a wisp a few metres off)
                        for (float w = -half; w <= half; w += .5f) Dot(Mathf.RoundToInt(cx), Mathf.RoundToInt(cy + w), G(shade * (1.15f - .3f * Mathf.Abs(w) / Mathf.Max(half, .1f)) * (.9f + .25f * s)));
                    }
                }
            }
            for (int y = 0; y < FernH - 2; y++) for (int dx = -1; dx <= 1; dx++) Dot(FernW / 2 + dx, y, G(.6f));
            return px;
        }

        static Material FernMaterial()
        {
            var albedo = Sheet("FernFrond_v2", FernW, FernH, FernFrondPixels, false, true);
            return Mat("FernFrond", new Color(.26f, .26f, .25f), .08f, 0f, albedo, null, null, 1f, .45f);
        }

        /// <summary>The needle sheet on a pine material: tinted, repeated twice per 2 m tile, with its normal map.</summary>
        static Material NeedleMaterial(string name, Color tint)
        {
            var albedo = Sheet("PineNeedles_v1", BarkSize, BarkSize, NeedleAlbedoPixels, true);
            var normal = NormalSheet("PineNeedlesNormal_v1", BarkSize, BarkSize, NeedleNormalPixels);
            var m = Mat(name, tint, .14f, 0f, albedo, normal, null, .85f);
            m.SetTextureScale("_BaseMap", new Vector2(2f, 2f));
            return m;
        }
    }
}
#endif
