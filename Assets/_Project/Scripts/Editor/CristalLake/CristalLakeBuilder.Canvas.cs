#if UNITY_EDITOR
using UnityEngine;

namespace ProjectHollywood.Editor.CristalLake
{
    // Marquee canvas (2026-11-07, "keep going" on impactful polish). The white party's tents are in most of the lawn views and
    // read as glaring white plastic sheets: a flat .86 white with a faint generic fabric bump. Real marquee PVC is an off-white
    // around .7 with welded panel seams, stitching and a faint weave. This draws that as a tileable sheet (one tile = 2 m of
    // canopy, panels 1 m wide: the canopy's Loft UVs run in metres, so the seams fall straight across the roof) with a normal
    // map from the same height field: the seams catch the lamp light, the weave breaks up the glare. Drawn once into
    // Generated/Textures (delete the PNGs to redraw).
    public static partial class CristalLakeBuilder
    {
        static float[] canvasHeight; static Color[] canvasColour;

        static void DrawCanvas()
        {
            if (canvasHeight != null) return;
            const int n = BarkSize;
            canvasHeight = new float[n * n]; canvasColour = new Color[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = x / (float)n, v = y / (float)n;
                    // Weave: a fine crossing ripple; mottle: slow tileable noise.
                    float weave = (Mathf.Sin(x * 1.9f) * Mathf.Sin(y * 1.9f)) * .04f + (PNoise(u, v, 128, 128, 41) - .5f) * .05f;
                    float mottle = (PNoise(u, v, 6, 6, 42) - .5f) * .05f + (PNoise(u, v, 17, 17, 43) - .5f) * .03f;
                    // Panel seams every half tile: a welded overlap 10 px wide, raised, a stitch row near each edge of it.
                    float sx = Mathf.Repeat(x, n * .5f) - n * .25f;               // distance from the panel's middle...
                    float edge = Mathf.Abs(Mathf.Abs(sx) - n * .25f);               // ...and from the seam line
                    float weld = 1f - Mathf.SmoothStep(4f, 6.5f, edge);
                    bool stitchRow = Mathf.Abs(edge - 3.5f) < .8f;
                    bool stitch = stitchRow && ((y / 3) % 2 == 0);
                    float h = .5f + weave + weld * .35f - (stitch ? .15f : 0f);
                    canvasHeight[y * n + x] = h;
                    float c = .92f + mottle - weld * .035f - (stitch ? .08f : 0f);
                    canvasColour[y * n + x] = new Color(c, c * .992f, c * .965f, 1f);
                }
        }

        static Color[] CanvasAlbedoPixels() { DrawCanvas(); return canvasColour; }
        static Color[] CanvasNormalPixels() { DrawCanvas(); return NormalsFrom(canvasHeight); }

        static Material CanvasMaterial(string name, Color tint)
        {
            var albedo = Sheet("MarqueeCanvas_v1", BarkSize, BarkSize, CanvasAlbedoPixels, true);
            var normal = NormalSheet("MarqueeCanvasNormal_v1", BarkSize, BarkSize, CanvasNormalPixels);
            return Mat(name, tint, .2f, 0f, albedo, normal, null, .6f);
        }
    }
}
#endif
