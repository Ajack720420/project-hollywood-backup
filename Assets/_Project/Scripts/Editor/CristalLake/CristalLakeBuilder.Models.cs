#if UNITY_EDITOR
using System.Collections.Generic;
using ProjectHollywood.Editor.FreakwoodHills;
using UnityEngine;

namespace ProjectHollywood.Editor.CristalLake
{
    // The camp's natural shapes and the shared pieces of its models (2026-11-06 model pass): pines as drooping, ragged whorls of
    // branches lit soft from above (they were stacks of smooth cones), lumpy bushes, arching ferns, faceted rocks, round log
    // courses on the log walls (the logs used to be painted on a flat wall), a lofted canoe/rowboat hull.
    public static partial class CristalLakeBuilder
    {
        static Material needlesB, logRound;

        static void ModelMaterials()
        {
            needlesB = Mat("PineNeedlesBlue", new Color(.105f, .15f, .14f), .06f, 0f, Tex(ExtTex + "Foliage001", "_Color"), null);
            logRound = Mat("LogRound", new Color(.66f, .5f, .36f), .22f, 0f, Tex(WpTex + "WoodFloor054", "_Color"), Tex(WpTex + "WoodFloor054", "_NormalGL"), null, .6f);
        }

        // ---------------------------------------------------------------- pines

        /// <summary>A pine: a straight trunk with a few dead stubs low down, and whorls of drooping branches that narrow to a spire.</summary>
        static void Pine(GeoSet set, Vector3 foot, float height, float spread, float trunk, int seed)
        {
            var r = new System.Random(seed);
            float F(float a, float b) => (float)(a + r.NextDouble() * (b - a));
            set[bark].Lathe(foot + Vector3.down * .3f, new[] { new Vector2(trunk * 1.3f, 0f), new Vector2(trunk, .9f), new Vector2(trunk * .3f, height * .95f + .3f) }, 7, false, false, true, F(0f, 6f));
            float bottom = height * F(.24f, .34f);
            int stubs = r.Next(2, 5);
            for (int i = 0; i < stubs; i++)
            {
                float a = F(0f, Mathf.PI * 2f), y = F(1.4f, Mathf.Max(1.6f, bottom * .95f));
                var dir = new Vector3(Mathf.Cos(a), F(-.25f, .05f), Mathf.Sin(a));
                var p = foot + Vector3.up * y;
                Tube(set[bark], p + dir * trunk * .6f, p + dir * F(.5f, 1.1f), .035f, 3, false);
            }
            var leaves = r.NextDouble() < .55 ? needles : needlesB;
            int tiers = height > 15f ? 8 : height > 11f ? 7 : 6;
            float tierH = (height - bottom) / tiers;
            for (int i = 0; i < tiers; i++)
            {
                float t = i / (float)(tiers - 1);
                float y = Mathf.Lerp(bottom, height * .9f, Mathf.Pow(t, .92f));
                float rad = spread * Mathf.Lerp(1f, .14f, t) * F(.86f, 1.1f);
                var c = foot + Vector3.up * y + new Vector3(F(-.1f, .1f), 0f, F(-.1f, .1f));
                Whorl(set[leaves], c, rad, tierH * 1.35f, tierH * F(.55f, .8f) * Mathf.Lerp(1f, .5f, t), t > .7f ? 7 : 10, F(0f, 6f), r, true);
            }
            // The leader at the very top.
            var top = foot + Vector3.up * height * .9f;
            set[leaves].Lathe(top, new[] { new Vector2(spread * .1f, 0f), new Vector2(0f, height * .12f) }, 5, false, false, true);
            // Root flare: four roots spreading off the base into the ground.
            int roots = 4; float rootTwist = F(0f, Mathf.PI * 2f);
            for (int i = 0; i < roots; i++)
            {
                float a = rootTwist + i / (float)roots * Mathf.PI * 2f + F(-.3f, .3f);
                var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                float reach = trunk * F(2.6f, 3.6f);
                Tube(set[bark], foot + Vector3.up * trunk * .9f + d * trunk * .55f, foot + d * reach + Vector3.down * .12f, trunk * .32f, 4, false);
            }
        }

        /// <summary>One whorl of branches: ragged tips drooping out from the trunk, notches between them, a soft underside.</summary>
        static void Whorl(Geo g, Vector3 c, float rad, float rise, float droop, int spokes, float twist, System.Random r, bool underside)
        {
            float F(float a, float b) => (float)(a + r.NextDouble() * (b - a));
            var apex = c + Vector3.up * rise;
            var under = c + Vector3.down * droop * .35f;
            var tip = new Vector3[spokes]; var notch = new Vector3[spokes];
            var tipN = new Vector3[spokes]; var notchN = new Vector3[spokes];
            for (int k = 0; k < spokes; k++)
            {
                float a = twist + k / (float)spokes * Mathf.PI * 2f, a2 = a + Mathf.PI / spokes;
                var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)); var d2 = new Vector3(Mathf.Cos(a2), 0f, Mathf.Sin(a2));
                tip[k] = c + d * rad * F(.8f, 1.12f) + Vector3.down * droop * F(.8f, 1.2f);
                notch[k] = c + d2 * rad * F(.45f, .6f) + Vector3.down * droop * .2f;
                tipN[k] = (d * .75f + Vector3.up * .65f).normalized; notchN[k] = (d2 * .45f + Vector3.up).normalized;
            }
            for (int k = 0; k < spokes; k++)
            {
                int n = (k + 1) % spokes;
                g.TriSmooth(apex, tip[k], notch[k], Vector3.up, tipN[k], notchN[k]);
                g.TriSmooth(apex, notch[k], tip[n], Vector3.up, notchN[k], tipN[n]);
                if (!underside) continue;
                var down = Vector3.down * .6f;
                g.TriSmooth(under, notch[k], tip[k], Vector3.down, (notchN[k] * .3f + down), (tipN[k] * .5f + down));
                g.TriSmooth(under, tip[n], notch[k], Vector3.down, (tipN[n] * .5f + down), (notchN[k] * .3f + down));
            }
        }

        /// <summary>A backdrop pine past the fence: three ragged whorls, tops only.</summary>
        static void FarPine(Geo g, Vector3 foot, float height, float spread, float twist)
        {
            var r = new System.Random(Mathf.RoundToInt(foot.x * 31f + foot.z * 17f));
            for (int i = 0; i < 3; i++)
            {
                float t = i / 2f, y = height * Mathf.Lerp(.2f, .72f, t), rad = spread * Mathf.Lerp(1f, .35f, t);
                Whorl(g, foot + Vector3.up * y, rad, height * .34f, height * .1f, 6, twist + i, r, false);
            }
        }

        // ---------------------------------------------------------------- undergrowth, ferns, rocks

        /// <summary>
        /// Thicket undergrowth: a clump of two or three young spruce, each a stack of ragged drooping whorls like the pines', the
        /// clump filling <paramref name="scale"/> round <paramref name="centre"/> (the old lumpy sphere read as a boulder).
        /// </summary>
        static void Bush(Geo g, Vector3 centre, Vector3 scale, int seed)
        {
            var r = new System.Random(seed * 7919 + 13);
            float F(float a, float b) => (float)(a + r.NextDouble() * (b - a));
            var ground = centre + Vector3.down * scale.y * .5f;
            int stems = 2 + r.Next(2);
            for (int k = 0; k < stems; k++)
            {
                float a = F(0f, Mathf.PI * 2f), d = k == 0 ? 0f : F(.2f, .38f);
                var foot = ground + new Vector3(Mathf.Cos(a) * scale.x * d, 0f, Mathf.Sin(a) * scale.z * d);
                float h = scale.y * (k == 0 ? F(.95f, 1.15f) : F(.6f, .85f)), w = Mathf.Min(scale.x, scale.z) * (k == 0 ? .8f : .6f);
                // The main stem in three tiers, the side stems in two; the top tier has no underside (seen from below it's hidden).
                int tiers = k == 0 ? 3 : 2;
                for (int i = 0; i < tiers; i++)
                {
                    float t = i / (float)(tiers - 1);
                    var c = foot + Vector3.up * (h * Mathf.Lerp(.32f, .78f, t)) + new Vector3(F(-.06f, .06f), 0f, F(-.06f, .06f));
                    Whorl(g, c, w * Mathf.Lerp(1f, .42f, t) * F(.85f, 1.1f), h * (tiers == 3 ? .34f : .5f), h * .2f * Mathf.Lerp(1f, .5f, t), t > .6f ? 6 : 8, F(0f, 6f), r, t < .6f);
                }
            }
        }

        /// <summary>The old lumpy bush (kept for anything that still wants a rounded shrub).</summary>
        static void LumpyBush(Geo g, Vector3 centre, Vector3 scale, int seed)
        {
            const int rings = 5, segs = 9;
            var pts = new Vector3[rings + 1, segs]; var nrm = new Vector3[rings + 1, segs];
            for (int ri = 0; ri <= rings; ri++)
                for (int s = 0; s < segs; s++)
                {
                    float phi = ri / (float)rings * Mathf.PI, th = (s + (ri % 2) * .5f) / segs * Mathf.PI * 2f;
                    var d = new Vector3(Mathf.Sin(phi) * Mathf.Cos(th), Mathf.Cos(phi), Mathf.Sin(phi) * Mathf.Sin(th));
                    float bump = .82f + .3f * Mathf.PerlinNoise(d.x * 2.4f + seed * .37f, d.z * 2.4f + d.y * 1.8f + seed * .11f);
                    if (d.y < -.3f) bump *= .7f;   // tucked into the ground
                    pts[ri, s] = centre + Vector3.Scale(d, scale) * bump;
                    nrm[ri, s] = (d + Vector3.up * .35f).normalized;
                }
            for (int ri = 0; ri < rings; ri++)
                for (int s = 0; s < segs; s++)
                {
                    int n = (s + 1) % segs;
                    if (ri > 0) g.TriSmooth(pts[ri, s], pts[ri + 1, s], pts[ri, n], nrm[ri, s], nrm[ri + 1, s], nrm[ri, n]);
                    g.TriSmooth(pts[ri, n], pts[ri + 1, s], pts[ri + 1, n], nrm[ri, n], nrm[ri + 1, s], nrm[ri + 1, n]);
                }
        }

        /// <summary>A fern: fronds arching up and out from one crown and drooping at their tips.</summary>
        static void Fern(Geo g, Vector3 foot, float size, int seed)
        {
            var r = new System.Random(seed);
            int fronds = 6 + r.Next(3);
            for (int f = 0; f < fronds; f++)
            {
                float a = (f + (float)r.NextDouble() * .5f) / fronds * Mathf.PI * 2f;
                var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)); var side = Vector3.Cross(Vector3.up, d);
                float len = size * (.8f + (float)r.NextDouble() * .4f), lift = size * (.45f + (float)r.NextDouble() * .25f);
                Vector3 P(float t) => foot + d * len * t + Vector3.up * (lift * Mathf.Sin(t * Mathf.PI * .85f) + .03f);
                float W(float t) => size * .16f * Mathf.Sin(Mathf.Clamp01(t * 1.1f) * Mathf.PI) + .01f;
                for (int k = 0; k < 3; k++)
                {
                    float t0 = k / 3f, t1 = (k + 1) / 3f;
                    Vector3 a0 = P(t0) - side * W(t0), b0 = P(t0) + side * W(t0), a1 = P(t1) - side * W(t1), b1 = P(t1) + side * W(t1);
                    var up0 = (Vector3.up + d * (t0 - .3f)).normalized; var up1 = (Vector3.up + d * (t1 - .3f)).normalized;
                    g.TriSmooth(a0, b0, a1, up0, up0, up1); g.TriSmooth(b0, b1, a1, up0, up1, up1);
                }
            }
        }

        /// <summary>A faceted rock: a squashed sphere broken up by noise, flat-shaded so each face catches the light.</summary>
        static void Rock(Geo g, Vector3 centre, Vector3 scale, int seed)
        {
            const int rings = 4, segs = 6;
            var pts = new Vector3[rings + 1, segs];
            for (int ri = 0; ri <= rings; ri++)
                for (int s = 0; s < segs; s++)
                {
                    float phi = ri / (float)rings * Mathf.PI, th = (s + (ri % 2) * .5f) / segs * Mathf.PI * 2f + seed;
                    var d = new Vector3(Mathf.Sin(phi) * Mathf.Cos(th), Mathf.Cos(phi), Mathf.Sin(phi) * Mathf.Sin(th));
                    float bump = .72f + .5f * Mathf.PerlinNoise(d.x * 2.3f + seed * .53f, d.z * 2.3f + d.y * 1.9f + seed * .29f);
                    if (d.y < -.2f) bump *= .8f;   // sunk into the ground, flatter underneath
                    pts[ri, s] = centre + Vector3.Scale(d, scale) * bump;
                }
            for (int ri = 0; ri < rings; ri++)
                for (int s = 0; s < segs; s++)
                {
                    int n = (s + 1) % segs;
                    Vector3 Out(Vector3 a, Vector3 b, Vector3 c) => ((a + b + c) / 3f - centre).normalized;
                    if (ri > 0) g.Tri(pts[ri, s], pts[ri + 1, s], pts[ri, n], Out(pts[ri, s], pts[ri + 1, s], pts[ri, n]));
                    g.Tri(pts[ri, n], pts[ri + 1, s], pts[ri + 1, n], Out(pts[ri, n], pts[ri + 1, s], pts[ri + 1, n]));
                }
        }

        // ---------------------------------------------------------------- round logs on the log walls

        /// <summary>The round logs on a wall's outer face (a to b on the wall's centre line, the outside on the right of a to b),
        /// course by course, broken at the openings, the cut ends showing at each break.</summary>
        static void LogRounds(GeoSet set, Vector3 a, Vector3 b, float y0, float y1, float thickness, IList<Geo.Opening> openings)
        {
            var dir = b - a; dir.y = 0f; float len = dir.magnitude; if (len < .1f) return; dir /= len;
            var outward = Vector3.Cross(Vector3.up, dir);
            const float course = .28f, radius = .15f;
            var g = set[logRound]; var ends = set[logEnd];
            for (float y = y0 + course * .5f; y < y1 - .05f; y += course)
            {
                var cuts = new List<(float, float)>();
                foreach (var o in openings) if (o.sill < y + radius * .8f && o.head > y - radius * .8f) cuts.Add((o.u0 - .02f, o.u1 + .02f));
                cuts.Sort((p, q) => p.Item1.CompareTo(q.Item1));
                float cursor = -.05f;
                foreach (var (c0, c1) in cuts.Concat(len + .05f))
                {
                    if (c0 - cursor > .25f) Round(g, ends, a, dir, outward, cursor, c0, y, thickness * .5f - .05f, radius);
                    cursor = Mathf.Max(cursor, c1);
                }
            }
        }

        static IEnumerable<(float, float)> Concat(this List<(float, float)> cuts, float end)
        {
            foreach (var c in cuts) yield return c;
            yield return (end, end);
        }

        static void Round(Geo g, Geo ends, Vector3 a, Vector3 dir, Vector3 outward, float u0, float u1, float y, float face, float radius)
        {
            const int arc = 5;
            var rows = new List<Vector3[]>();
            foreach (float u in new[] { u0, u1 })
            {
                var row = new Vector3[arc];
                var c = new Vector3(a.x, y, a.z) + dir * u + outward * face;
                for (int k = 0; k < arc; k++)
                {
                    float th = Mathf.Lerp(-80f, 80f, k / (float)(arc - 1)) * Mathf.Deg2Rad;
                    row[k] = c + outward * Mathf.Cos(th) * radius + Vector3.up * Mathf.Sin(th) * radius;
                }
                rows.Add(row);
            }
            g.Loft(rows, new Vector3(a.x, y, a.z) + dir * ((u0 + u1) * .5f) - outward * 1f);
            for (int i = 0; i < 2; i++)
            {
                var row = rows[i]; var n = i == 0 ? -dir : dir;
                var centre = (row[0] + row[arc - 1]) * .5f;
                for (int k = 0; k + 1 < arc; k++) ends.Tri(centre, row[k], row[k + 1], n);
            }
        }

        // ---------------------------------------------------------------- the yacht's shapes

        /// <summary>The yacht's half beam (or sheer) at a point along it: a smooth curve through the Hull table's sections.</summary>
        static float HullCurve(float along, bool half)
        {
            int n = Hull.Length;
            float V(int i) => half ? Hull[Mathf.Clamp(i, 0, n - 1)].half : Hull[Mathf.Clamp(i, 0, n - 1)].sheer;
            int k = 0;
            while (k < n - 2 && along > Hull[k + 1].along) k++;
            float t = Mathf.Clamp01(Mathf.InverseLerp(Hull[k].along, Hull[k + 1].along, along));
            float p0 = V(k - 1), p1 = V(k), p2 = V(k + 1), p3 = V(k + 2);
            float t2 = t * t, t3 = t2 * t;
            float v = .5f * (2f * p1 + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
            return Mathf.Clamp(v, Mathf.Min(p1, p2) - .15f, Mathf.Max(p1, p2) + .15f);
        }

        /// <summary>A flat slab (a roof, a hardtop) from <paramref name="a0"/> to <paramref name="a1"/> along the yacht, its front
        /// corners rounded with <paramref name="round"/>, <paramref name="halfWidth"/> either side, <paramref name="thick"/> deep
        /// downward from <paramref name="origin"/>'s height.</summary>
        static void RoundedSlab(Geo g, Vector3 origin, float a0, float a1, float halfWidth, float round, float thick)
        {
            var outline = new List<Vector2> { new Vector2(a0, -halfWidth) };
            round = Mathf.Min(round, halfWidth * .95f);
            for (int i = 0; i <= 5; i++) { float th = -90f + i * 18f; outline.Add(new Vector2(a1 - round + Mathf.Cos(th * Mathf.Deg2Rad) * round, -halfWidth + round + Mathf.Sin(th * Mathf.Deg2Rad) * round)); }
            for (int i = 0; i <= 5; i++) { float th = i * 18f; outline.Add(new Vector2(a1 - round + Mathf.Cos(th * Mathf.Deg2Rad) * round, halfWidth - round + Mathf.Sin(th * Mathf.Deg2Rad) * round)); }
            outline.Add(new Vector2(a0, halfWidth));
            g.Slab(origin + Vector3.down * thick, Vector3.right, Vector3.forward, Vector3.up, thick, outline);
        }

        /// <summary>A tapering box (a raked deckhouse): the bottom from b0 to b1 along and bw either side, the top from t0 to t1
        /// and tw, <paramref name="height"/> tall; sides only plus the top.</summary>
        static void Frustum(Geo g, Vector3 origin, float b0, float b1, float bw, float t0, float t1, float tw, float height)
        {
            Vector3 B(float a, float c) => origin + new Vector3(a, 0f, c);
            Vector3 T(float a, float c) => origin + new Vector3(a, height, c);
            var c0 = origin + new Vector3((b0 + b1) * .5f, height * .5f, 0f);
            void Side(Vector3 p, Vector3 q, Vector3 r, Vector3 s) { var n = Vector3.Cross(q - p, s - p); if (Vector3.Dot(n, (p + r) * .5f - c0) < 0) n = -n; g.Quad(p, q, r, s, n); }
            Side(B(b1, -bw), B(b1, bw), T(t1, tw), T(t1, -tw));
            Side(B(b0, -bw), B(b0, bw), T(t0, tw), T(t0, -tw));
            Side(B(b0, bw), B(b1, bw), T(t1, tw), T(t0, tw));
            Side(B(b0, -bw), B(b1, -bw), T(t1, -tw), T(t0, -tw));
            g.Quad(T(t0, -tw), T(t1, -tw), T(t1, tw), T(t0, tw), Vector3.up);
        }

        // ---------------------------------------------------------------- small boats

        /// <summary>A canoe or rowboat hull, lofted: pointed (or square-sterned) ends, the gunwale sweeping up at the ends, the
        /// inside drawn too; <paramref name="along"/> is the boat's length direction.</summary>
        static void SmallHull(GeoSet set, Material outside, Material inside, Vector3 centre, Vector3 along, float length, float beam, float depth, bool squareStern)
        {
            along.y = 0f; along.Normalize(); var side = Vector3.Cross(Vector3.up, along);
            const int stations = 9, half = 4;
            var outer = new List<Vector3[]>(); var inner = new List<Vector3[]>();
            for (int i = 0; i < stations; i++)
            {
                float t = i / (float)(stations - 1), x = (t - .5f) * length;
                float w = Mathf.Sin(t * Mathf.PI); if (squareStern && t < .5f) w = Mathf.Max(w, .62f);
                w = Mathf.Pow(Mathf.Max(w, .02f), .6f) * beam * .5f;
                float sheer = depth + Mathf.Pow(Mathf.Abs(t - .5f) * 2f, 3f) * depth * .45f;
                var row = new Vector3[half * 2 + 1]; var irow = new Vector3[half * 2 + 1];
                for (int k = -half; k <= half; k++)
                {
                    float s = k / (float)half, ang = s * Mathf.PI * .5f;
                    // The keel rocks up toward the ends; the gunwale sweeps up to the sheer.
                    float keel = Mathf.Pow(Mathf.Abs(t - .5f) * 2f, 2f) * depth * .6f;
                    float yy = Mathf.Lerp(keel, sheer, 1f - Mathf.Cos(ang));
                    row[k + half] = centre + along * x + side * (Mathf.Sin(ang) * w) + Vector3.up * yy;
                    irow[k + half] = centre + along * x + side * (Mathf.Sin(ang) * w * .9f) + Vector3.up * (yy + .03f);
                }
                outer.Add(row); inner.Add(irow);
            }
            set[outside].Loft(outer, centre + Vector3.up * depth * 1.5f);
            set[inside].Loft(inner, centre + Vector3.down * depth);
            // Gunwales and two thwarts.
            for (int i = 0; i + 1 < stations; i++)
                foreach (int k in new[] { 0, half * 2 }) Tube(set[logEnd], outer[i][k], outer[i + 1][k], .025f, 4, false);
            foreach (float t in new[] { -.18f, .2f })
            {
                int i = Mathf.RoundToInt((t + .5f) * (stations - 1));
                var p0 = outer[i][1]; var p1 = outer[i][half * 2 - 1];
                set[logEnd].Box((p0 + p1) * .5f + Vector3.down * .05f, new Vector3((p1 - p0).magnitude, .03f, .22f), Quaternion.LookRotation(along));
            }
        }
    }
}
#endif
