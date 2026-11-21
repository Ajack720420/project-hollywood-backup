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
        static Material needlesB, logRound, pineSpray, pineSprayB, pineShadow;

        static void ModelMaterials()
        {
            needlesB = NeedleMaterial("PineNeedlesBlue", new Color(.15f, .185f, .2f));   // the blue-green spruces
            // The pines' lowest whorls carry spray cards (2026-11-09): their straight paper edges, and the straight-edged moon
            // shadows they threw on the woods floor, were the widest ones.
            pineSpray = SprayMaterial("PineSpray", new Color(.42f, .42f, .4f));
            pineSprayB = SprayMaterial("PineSprayBlue", new Color(.33f, .4f, .43f));
            // The moon's shade under the pines (2026-11-09, user: the moonlight landed on the woods floor as big straight-edged
            // shapes): the solid whorls' straight spoke edges were the outline of every patch. Now the whorls cast nothing; the
            // spray cards on every whorl cast the canopy's shadow (cut-out, so its edge is ragged and dappled), over a shadow-only
            // core at 62% of each whorl's reach that keeps the shade under the middle of the tree as dense as before.
            pineShadow = Mat("PineShadowCore", new Color(.05f, .06f, .05f), 0f);
            noShadowMaterials.Add(needles); noShadowMaterials.Add(needlesB); shadowOnlyMaterials.Add(pineShadow);
            logRound = Flint(Mat("LogRound", new Color(.52f, .44f, .37f), .22f), "Wood095");
        }

        // ---------------------------------------------------------------- pines

        /// <summary>A pine: a straight trunk with a few dead stubs low down, and whorls of drooping branches that narrow to a spire.</summary>
        static void Pine(GeoSet set, Vector3 foot, float height, float spread, float trunk, int seed)
        {
            var r = new System.Random(seed);
            float F(float a, float b) => (float)(a + r.NextDouble() * (b - a));
            float trunkTwist = F(0f, 6f);
            PineTrunk(set[bark], foot, height, trunk, trunkTwist);
            float bottom = height * F(.24f, .34f);
            int stubs = r.Next(2, 4);
            for (int i = 0; i < stubs; i++)
            {
                float a = F(0f, Mathf.PI * 2f), y = F(2.15f, Mathf.Max(2.35f, bottom * .95f)), len = F(.16f, .36f);
                var dir = new Vector3(Mathf.Cos(a), F(-.42f, -.16f), Mathf.Sin(a)).normalized;
                var p = foot + Vector3.up * y + dir * (trunk * .62f);
                AxisLathe(set[bark], p, dir, new[] { new Vector2(.055f, 0f), new Vector2(.036f, .05f), new Vector2(.022f, len * .65f), new Vector2(.008f, len) }, 6);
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
                float droop = tierH * F(.55f, .8f) * Mathf.Lerp(1f, .5f, t), twist = F(0f, 6f);
                int spokes = t > .7f ? 7 : 10;
                Whorl(set[leaves], c, rad, tierH * 1.35f, droop, spokes, twist, r, true);
                SprayCards(set[leaves == needles ? pineSpray : pineSprayB], c, rad * 1.08f, tierH * .6f, droop * 1.1f, spokes, twist + Mathf.PI / spokes, r, false, 1.3f);
                Whorl(set[pineShadow], c, rad * .62f, tierH * 1.1f, droop * .6f, 6, twist, r, false);
            }
            // The leader at the very top.
            var top = foot + Vector3.up * height * .9f;
            set[leaves].RLathe(top, new[] { new Vector2(spread * .1f, 0f), new Vector2(0f, height * .12f) }, 5, false, false, true);
            // The same four root directions form a continuous buttressed collar that tapers beneath the soil.
            int roots = 4; float rootTwist = F(0f, Mathf.PI * 2f);
            var rootAngles = new float[roots]; var rootReaches = new float[roots];
            for (int i = 0; i < roots; i++)
            {
                float a = rootTwist + i / (float)roots * Mathf.PI * 2f + F(-.3f, .3f);
                rootAngles[i] = a; rootReaches[i] = trunk * F(2.6f, 3.6f);
            }
            PineRootBase(set[bark], foot, trunk, trunkTwist, rootAngles, rootReaches);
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
        static void Bush(Geo g, Geo sprays, Vector3 centre, Vector3 scale, int seed)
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
                    // (2026-11-09: a solid core and spray cards, SpruceTier; the bare whorl read as a paper cone.)
                    SpruceTier(g, sprays, c, w * Mathf.Lerp(1f, .42f, t) * F(.85f, 1.1f), h * (tiers == 3 ? .34f : .5f), h * .2f * Mathf.Lerp(1f, .5f, t), t > .6f ? 6 : 8, F(0f, 6f), r, k == 0 && i == 0);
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

        /// <summary>A fern: fronds arching up and out from one crown and drooping back toward the ground at their tips, each a
        /// little rolled and a different length, with two or three short young fronds standing up in the middle. (Polish
        /// 2026-11-08: the fronds were the same straight blades fanned evenly round the crown, a stiff star.) Mapped with the
        /// cut-out frond sheet along each frond (FernMaterial).</summary>
        static void Fern(Geo g, Vector3 foot, float size, int seed)
        {
            var r = new System.Random(seed);
            float F(float lo, float hi) => (float)(lo + r.NextDouble() * (hi - lo));
            int outer = 6 + r.Next(3), young = 2 + r.Next(2);
            float twist = F(0f, Mathf.PI * 2f);
            for (int f = 0; f < outer + young; f++)
            {
                bool isYoung = f >= outer;
                float a = twist + (isYoung ? F(0f, Mathf.PI * 2f) : (f + F(-.3f, .3f)) / outer * Mathf.PI * 2f);
                var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)); var side = Vector3.Cross(Vector3.up, d);
                float len = size * (isYoung ? F(.5f, .65f) : F(.8f, 1.2f)), rise = size * (isYoung ? F(.38f, .48f) : F(.42f, .62f));
                float roll = F(-.35f, .35f);
                // Height along the frond: young ones climb nearly straight, the outer ones arch and droop back down at the tip.
                float H(float t) => isYoung ? rise * (1.7f * t - .55f * t * t) : rise * (2.2f * t - 2.05f * t * t);
                Vector3 P(float t) => foot + d * (len * t * (isYoung ? .85f : 1f)) + Vector3.up * (H(t) + .03f);   // (young ones lean out: upright, they faced away from the moon as a dark spike)
                float W(float t) => size * (isYoung ? .16f : .24f) * Mathf.Sin(Mathf.Clamp(t * 1.1f + .12f, 0f, 1f) * Mathf.PI) + .012f;
                int segs = isYoung ? 3 : 5;
                for (int k = 0; k < segs; k++)
                {
                    float t0 = k / (float)segs, t1 = (k + 1) / (float)segs;
                    Vector3 Edge(float t, float s) => P(t) + side * (s * W(t)) + Vector3.up * (s * W(t) * roll);
                    var tangent = (P(t1) - P(t0)).normalized;
                    var up = Vector3.Cross(tangent, side).normalized; if (up.y < 0f) up = -up;
                    up = (up + Vector3.up * 1.4f).normalized;   // foliage normals lean up: the sheet is double-sided, and a frond facing away from the moon read black
                    g.QuadUV(Edge(t0, -1f), Edge(t0, 1f), Edge(t1, 1f), Edge(t1, -1f), new Vector2(0f, t0), new Vector2(1f, t0), new Vector2(1f, t1), new Vector2(0f, t1), up);
                }
            }
        }

        /// <summary>Loose stones round a fire: the woods' boulder rock (the walls' field-stone photo made each stone look built of pebbles).</summary>
        static Material FireRingStone() => Flint(Mat("Boulder", new Color(.42f, .42f, .4f), .25f), "Rock022");

        /// <summary>A rock: a squashed sphere broken up by two layers of noise, with a few flat broken faces cut into it (real stone
        /// splits along planes) and smooth shading over the rest. (Polish 2026-11-07: it was 24 flat facets lit along the line from
        /// the centre, not the face, so every rock read as a grey gem.) Stones over half a metre get a finer grid.</summary>
        static void Rock(Geo g, Vector3 centre, Vector3 scale, int seed)
        {
            bool big = Mathf.Max(scale.x, Mathf.Max(scale.y, scale.z)) > .5f;
            int rings = big ? 6 : 4, segs = big ? 11 : 8;
            var r = new System.Random(seed * 31 + 7);
            var cuts = new Vector3[3]; var cutAt = new float[3];
            for (int k = 0; k < 3; k++)
            {
                float a = (float)(r.NextDouble() * Mathf.PI * 2f), y = (float)(r.NextDouble() * 1.1f - .2f);
                cuts[k] = new Vector3(Mathf.Cos(a), y, Mathf.Sin(a)).normalized; cutAt[k] = .62f + .2f * (float)r.NextDouble();
            }
            var pts = new Vector3[rings + 1, segs]; var nrm = new Vector3[rings + 1, segs];
            for (int ri = 0; ri <= rings; ri++)
                for (int s = 0; s < segs; s++)
                {
                    float phi = ri / (float)rings * Mathf.PI, th = (s + (ri % 2) * .5f) / segs * Mathf.PI * 2f + seed;
                    var d = new Vector3(Mathf.Sin(phi) * Mathf.Cos(th), Mathf.Cos(phi), Mathf.Sin(phi) * Mathf.Sin(th));
                    float bump = .76f + .34f * Mathf.PerlinNoise(d.x * 2.3f + seed * .53f, d.z * 2.3f + d.y * 1.9f + seed * .29f)
                                      + .12f * (Mathf.PerlinNoise(d.x * 6.1f + seed * .17f, d.z * 6.1f - d.y * 5.3f + seed * .41f) - .5f);
                    if (d.y < -.2f) bump *= .8f;   // sunk into the ground, flatter underneath
                    var q = d * bump;
                    for (int k = 0; k < 3; k++) { float over = Vector3.Dot(q, cuts[k]) - cutAt[k]; if (over > 0f) q -= cuts[k] * over; }
                    pts[ri, s] = q;
                }
            // Smooth normals from the faces round each point (in the unit shape, then squashed with it).
            for (int ri = 0; ri < rings; ri++)
                for (int s = 0; s < segs; s++)
                {
                    int n = (s + 1) % segs;
                    var f1 = Vector3.Cross(pts[ri + 1, s] - pts[ri, s], pts[ri, n] - pts[ri, s]);
                    var f2 = Vector3.Cross(pts[ri + 1, s] - pts[ri, n], pts[ri + 1, n] - pts[ri, n]);
                    if (Vector3.Dot(f1, pts[ri, s]) < 0f) f1 = -f1; if (Vector3.Dot(f2, pts[ri, n]) < 0f) f2 = -f2;
                    nrm[ri, s] += f1; nrm[ri + 1, s] += f1 + f2; nrm[ri, n] += f1 + f2; nrm[ri + 1, n] += f2;
                }
            var inv = new Vector3(1f / scale.x, 1f / scale.y, 1f / scale.z);
            Vector3 P(int ri, int s) => centre + Vector3.Scale(pts[ri, s], scale);
            Vector3 N(int ri, int s) => Vector3.Scale(nrm[ri, s].sqrMagnitude > 1e-10f ? nrm[ri, s] : pts[ri, s], inv).normalized;
            for (int ri = 0; ri < rings; ri++)
                for (int s = 0; s < segs; s++)
                {
                    int n = (s + 1) % segs;
                    var face = (N(ri, s) + N(ri + 1, s) + N(ri, n) + N(ri + 1, n)).normalized;
                    if (ri > 0) g.TriSmooth(P(ri, s), P(ri + 1, s), P(ri, n), N(ri, s), N(ri + 1, s), N(ri, n), face);
                    g.TriSmooth(P(ri, n), P(ri + 1, s), P(ri + 1, n), N(ri, n), N(ri + 1, s), N(ri + 1, n), face);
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
            const int arc = 7;   // (was 5: the half-round read as facets up close)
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
        /// <summary>A lathe turned about any axis: <paramref name="profile"/> is (radius, distance along the axis), walked from the inside
        /// face out; each face's normal points away from the solid.</summary>
        static void AxisLathe(Geo g, Vector3 centre, Vector3 axis, IList<Vector2> profile, int segments)
        {
            axis.Normalize();
            var a = Vector3.Cross(axis, Mathf.Abs(axis.y) > .9f ? Vector3.right : Vector3.up).normalized; var b = Vector3.Cross(axis, a);
            for (int i = 0; i < segments; i++)
            {
                float t0 = i / (float)segments * Mathf.PI * 2f, t1 = (i + 1) / (float)segments * Mathf.PI * 2f;
                Vector3 d0 = a * Mathf.Cos(t0) + b * Mathf.Sin(t0), d1 = a * Mathf.Cos(t1) + b * Mathf.Sin(t1), dm = (d0 + d1).normalized;
                for (int k = 0; k + 1 < profile.Count; k++)
                {
                    Vector2 p = profile[k], q = profile[k + 1];
                    var n2 = new Vector2(q.y - p.y, -(q.x - p.x));
                    var n = dm * n2.x + axis * n2.y; if (n.sqrMagnitude < 1e-10f) continue;
                    Vector3 p0 = centre + axis * p.y + d0 * p.x, p1 = centre + axis * p.y + d1 * p.x, q0 = centre + axis * q.y + d0 * q.x, q1 = centre + axis * q.y + d1 * q.x;
                    if (p.x < 1e-5f) g.Tri(p0, q0, q1, n); else if (q.x < 1e-5f) g.Tri(p0, p1, q0, n); else g.Quad(p0, q0, q1, p1, n);
                }
            }
        }

        static void RoundedSlab(Geo g, Vector3 origin, float a0, float a1, float halfWidth, float round, float thick)
        {
            var outline = new List<Vector2> { new Vector2(a0, -halfWidth) };
            round = Mathf.Min(round, halfWidth * .95f);
            for (int i = 0; i <= 5; i++) { float th = -90f + i * 18f; outline.Add(new Vector2(a1 - round + Mathf.Cos(th * Mathf.Deg2Rad) * round, -halfWidth + round + Mathf.Sin(th * Mathf.Deg2Rad) * round)); }
            for (int i = 0; i <= 5; i++) { float th = i * 18f; outline.Add(new Vector2(a1 - round + Mathf.Cos(th * Mathf.Deg2Rad) * round, halfWidth - round + Mathf.Sin(th * Mathf.Deg2Rad) * round)); }
            outline.Add(new Vector2(a0, halfWidth));
            g.RSlab(origin + Vector3.down * thick, Vector3.right, Vector3.forward, Vector3.up, thick, outline);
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
        static void LegacySmallHull(GeoSet set, Material outside, Material inside, Vector3 centre, Vector3 along, float length, float beam, float depth, bool squareStern)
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
                set[logEnd].RBox((p0 + p1) * .5f + Vector3.down * .05f, new Vector3((p1 - p0).magnitude, .03f, .22f), Quaternion.LookRotation(along));
            }
        }
    }
}
#endif
