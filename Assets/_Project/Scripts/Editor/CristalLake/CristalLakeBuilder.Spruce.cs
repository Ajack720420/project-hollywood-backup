#if UNITY_EDITOR
using ProjectHollywood.Editor.FreakwoodHills;
using UnityEngine;

namespace ProjectHollywood.Editor.CristalLake
{
    // Spruce sprays (2026-11-09, user: "keep improving the level overall"). The young spruce of the thickets were whorls whose
    // every branch was one flat triangle, so at eye level each clump read as a stack of paper cones with ruler-straight edges.
    // Now each branch is a drooping card of a drawn spruce spray (a cut-out: a twig, side shoots, dense short needles, a ragged
    // tapering edge) over a smaller solid core that keeps the clump from looking hollow. Drawn once into Generated/Textures.
    public static partial class CristalLakeBuilder
    {
        const int SprayW = 128, SprayH = 256;

        /// <summary>One spruce spray, u across, v from the twig's base (0) to its tip (1): needles stored bright and gamma-encoded,
        /// the material's tint brings them down to the thicket's dark green.</summary>
        static Color[] SprayPixels()
        {
            var px = new Color[SprayW * SprayH];
            for (int i = 0; i < px.Length; i++) px[i] = new Color(0f, 0f, 0f, 0f);
            var r = new System.Random(17);
            float F(float a, float b) => (float)(a + r.NextDouble() * (b - a));
            Color Enc(Color c) => new Color(Mathf.Pow(Mathf.Clamp01(c.r), 1f / 2.2f), Mathf.Pow(Mathf.Clamp01(c.g), 1f / 2.2f), Mathf.Pow(Mathf.Clamp01(c.b), 1f / 2.2f), 1f);
            void Line(float x0, float y0, float x1, float y1, Color c, float width)
            {
                int steps = Mathf.Max(1, Mathf.CeilToInt(Mathf.Max(Mathf.Abs(x1 - x0), Mathf.Abs(y1 - y0)) * 1.5f));
                for (int i = 0; i <= steps; i++)
                {
                    float t = i / (float)steps, x = Mathf.Lerp(x0, x1, t), y = Mathf.Lerp(y0, y1, t);
                    for (int dy = -1; dy <= 1; dy++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            int xi = Mathf.RoundToInt(x) + dx, yi = Mathf.RoundToInt(y) + dy;
                            if (xi < 0 || xi >= SprayW || yi < 0 || yi >= SprayH) continue;
                            float d = Mathf.Sqrt((xi - x) * (xi - x) + (yi - y) * (yi - y));
                            if (d <= width * .5f + .35f) px[yi * SprayW + xi] = Enc(c);
                        }
                }
            }
            // How far the needles reach either side at v: full through the middle, narrowing to a point at the tip and in at the base.
            float Reach(float v) => SprayW * .46f * Mathf.Clamp01(Mathf.Min(v * 5f + .25f, (1f - v) * 1.6f + .08f));
            // Needles on a shoot from (x,y) along (dx,dy): short, angled forward, both sides, darker in, lighter at the tips.
            void Needles(float x, float y, float dx, float dy, float length, float shade)
            {
                float nx = -dy, ny = dx;
                for (float k = 0f; k < length; k += 1.6f)
                {
                    float px0 = x + dx * k, py0 = y + dy * k, nl = F(5f, 8.5f) * (1f - .4f * k / length);
                    foreach (int side in new[] { -1, 1 })
                    {
                        float fwd = F(.45f, .85f);
                        float ex = px0 + (nx * side + dx * fwd) * nl, ey = py0 + (ny * side + dy * fwd) * nl;
                        var deep = new Color(.07f, .13f, .065f) * shade * F(.85f, 1.15f);
                        var tip = new Color(.13f, .22f, .1f) * shade * F(.9f, 1.2f);
                        Line(px0, py0, (px0 + ex) * .5f, (py0 + ey) * .5f, deep, 1.1f);
                        Line((px0 + ex) * .5f, (py0 + ey) * .5f, ex, ey, tip, .9f);
                    }
                }
            }
            float cx = SprayW * .5f;
            // Side shoots off the twig, angled toward the tip, alternating sides, each tufted with needles; the ragged edge comes
            // from their uneven lengths.
            for (float y = 6f; y < SprayH - 10f; y += F(9f, 14f))
            {
                float v = y / SprayH, reach = Reach(v);
                foreach (int side in new[] { -1, 1 })
                {
                    float len = reach * F(.65f, 1.05f), ang = F(.5f, .8f);
                    float dx = side * Mathf.Cos(ang), dy = Mathf.Sin(ang);
                    float sx = cx, sy = y + (side > 0 ? 4f : 0f);
                    Needles(sx, sy, dx, dy, len, F(.85f, 1.15f));
                    Line(sx, sy, sx + dx * len * .9f, sy + dy * len * .9f, new Color(.11f, .08f, .05f), 1.4f);
                }
            }
            // Needles straight off the main twig, then the twig over them, thinning to the tip.
            Needles(cx, 2f, 0f, 1f, SprayH - 6f, 1.05f);
            for (int y = 0; y < SprayH - 8; y++)
            {
                float w = Mathf.Lerp(3.2f, 1.2f, y / (float)SprayH);
                Line(cx, y, cx, y + 1, new Color(.13f, .09f, .055f), w);
            }
            return px;
        }

        static Material SprayMaterial() => SprayMaterial("SpruceSpray", new Color(.4f, .41f, .38f));

        static Material SprayMaterial(string name, Color tint)
        {
            var albedo = Sheet("SpruceSpray_v1", SprayW, SprayH, SprayPixels, true, true);
            return Mat(name, tint, .1f, 0f, albedo, null, null, 1f, .4f);
        }

        /// <summary>
        /// One tier of a young spruce: a small solid whorl as the core and a drooping spray card out along each branch, arching up
        /// off the stem and falling to a ragged tip past the core.
        /// </summary>
        /// The core is 5 spokes with no underside (the double-sided cards hide it from below); <paramref name="bent"/> cards are
        /// two quads (an arch and a droop), the rest one (the cut-out still gives them a ragged edge), which keeps a clump within
        /// ~15% of the old whorls' triangles (the first version, all bent over a full core, added 410k to the map).
        static void SpruceTier(Geo core, Geo sprays, Vector3 c, float rad, float rise, float droop, int spokes, float twist, System.Random r, bool bent)
        {
            float F(float a, float b) => (float)(a + r.NextDouble() * (b - a));
            Whorl(core, c, rad * .62f, rise * .8f, droop * .7f, 5, twist, r, false);
            SprayCards(sprays, c, rad, rise, droop, spokes, twist, r, bent);
        }

        /// <summary>A spray card out along each of a whorl's branches (also laid over the pines' lowest whorls).</summary>
        /// <param name="sprayLength">0: one spray stretched over the card (the thickets' short branches). Over 0: the card is a row
        /// of sprays that long, narrow to match, so a pine's 3-5 m branch reads as a twig of sprays, not one giant flat leaf.</param>
        static void SprayCards(Geo sprays, Vector3 c, float rad, float rise, float droop, int spokes, float twist, System.Random r, bool bent, float sprayLength = 0f)
        {
            float F(float a, float b) => (float)(a + r.NextDouble() * (b - a));
            for (int k = 0; k < spokes; k++)
            {
                float a = twist + (k + F(-.2f, .2f)) / spokes * Mathf.PI * 2f;
                var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)); var side = Vector3.Cross(Vector3.up, d);
                float len = rad * F(.95f, 1.2f), fall = droop * F(.9f, 1.3f), lift = rise * F(.3f, .45f), roll = F(-.25f, .25f);
                // Along the branch: out from near the stem, a little rise, then the droop to the tip.
                Vector3 P(float t) => c + d * (len * (.08f + .92f * t)) + Vector3.up * (lift * (1f - t) * (1f - t) * 1.0f - fall * t * t + lift * .25f * t);
                int repeats = sprayLength > 0f ? Mathf.Max(1, Mathf.RoundToInt(len / sprayLength)) : 1;
                float W(float t) => sprayLength > 0f ? len / repeats * Mathf.Lerp(.36f, .3f, t) : len * Mathf.Lerp(.42f, .3f, t);
                int segs = bent ? 2 : 1;
                for (int s = 0; s < segs; s++)
                {
                    float t0 = s / (float)segs, t1 = (s + 1f) / segs;
                    Vector3 Edge(float t, float e) => P(t) + side * (e * W(t)) + Vector3.up * (e * W(t) * roll);
                    var tangent = (P(t1) - P(t0)).normalized;
                    var up = Vector3.Cross(tangent, side).normalized; if (up.y < 0f) up = -up;
                    up = (up + Vector3.up * 1.2f).normalized;   // foliage normals lean up (double-sided cut-out, as the ferns)
                    sprays.QuadUV(Edge(t0, -1f), Edge(t0, 1f), Edge(t1, 1f), Edge(t1, -1f), new Vector2(0f, t0 * repeats), new Vector2(1f, t0 * repeats), new Vector2(1f, t1 * repeats), new Vector2(0f, t1 * repeats), up);
                }
            }
        }
    }
}
#endif
