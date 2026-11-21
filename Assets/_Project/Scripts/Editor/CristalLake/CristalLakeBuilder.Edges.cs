#if UNITY_EDITOR
using ProjectHollywood.Editor.FreakwoodHills;
using UnityEngine;

namespace ProjectHollywood.Editor.CristalLake
{
    // Edges and corners (polish, 2026-11-07, user: "improve the shape edges and corners of 3d models so they're more AAA"): every
    // box the map builds goes through RBox, which chamfers its edges in proportion to its thinnest side (a line of light on each
    // edge instead of a razor corner); thin trims, panes and panels under 3 cm stay plain boxes. RCylinder gives thick cylinders
    // enough sides that their outline reads round.
    public static partial class CristalLakeBuilder
    {
        static float EdgeChamfer(Vector3 size)
        {
            float m = Mathf.Min(Mathf.Abs(size.x), Mathf.Min(Mathf.Abs(size.y), Mathf.Abs(size.z)));
            return m < .03f ? 0f : Mathf.Clamp(m * .14f, .004f, .03f);
        }

        internal static void RBox(this Geo g, Vector3 centre, Vector3 size, float yaw = 0f) => g.RBox(centre, size, Quaternion.Euler(0f, yaw, 0f));

        /// <summary>A box with truly rounded, smooth-lit edges and corners of <paramref name="radius"/> (capped just under half its
        /// thinnest side), for soft goods: sofa cushions, mattresses, pillows, sleeping bags, seats, rugs. The flat chamfer of
        /// Bevel reads as a cut block on upholstery; this rolls round each edge in four steps (two under 2.5 cm). A
        /// <paramref name="crown"/> puffs the top up in the middle like a stuffed cushion.</summary>
        internal static void Soft(this Geo g, Vector3 centre, Vector3 size, Quaternion r, float radius, float crown = 0f)
        {
            var h = new Vector3(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z)) * .5f;
            float rad = Mathf.Min(radius, Mathf.Min(h.x, Mathf.Min(h.y, h.z)) * .95f);
            if (rad < .003f) { g.Box(centre, size, r); return; }
            var inner = h - Vector3.one * rad;
            // Grid lines on each face: the face's flat middle, then the band that rolls over the edge, at tan(0, 22.5, 45 deg) of
            // the radius so the steps are even in angle. Neighbouring faces meet on the 45 degree line with the same normals.
            float[] steps = rad < .025f ? new[] { 0f, 1f } : new[] { 0f, .41421f, 1f };
            float[] Lines(float inn)
            {
                var s = new float[steps.Length * 2];
                for (int q = 0; q < steps.Length; q++) { s[steps.Length - 1 - q] = -inn - rad * steps[q]; s[steps.Length + q] = inn + rad * steps[q]; }
                return s;
            }
            void Point(Vector3 p, out Vector3 at, out Vector3 nrm)
            {
                var cl = new Vector3(Mathf.Clamp(p.x, -inner.x, inner.x), Mathf.Clamp(p.y, -inner.y, inner.y), Mathf.Clamp(p.z, -inner.z, inner.z));
                nrm = (p - cl).normalized; at = cl + nrm * rad;
                if (crown > 0f && nrm.y > 0f)
                {
                    float a = Mathf.Clamp(at.x / h.x, -1f, 1f), b = Mathf.Clamp(at.z / h.z, -1f, 1f), w = nrm.y;
                    at.y += crown * (1f - a * a) * (1f - b * b) * w;
                    var slope = new Vector3(2f * crown * a / h.x * (1f - b * b), 0f, 2f * crown * b / h.z * (1f - a * a)) * w;
                    nrm = (nrm + slope).normalized;
                }
            }
            for (int axis = 0; axis < 3; axis++)
                foreach (int s in new[] { -1, 1 })
                {
                    int ua = (axis + 1) % 3, va = (axis + 2) % 3;
                    float[] us = Lines(inner[ua]), vs = Lines(inner[va]);
                    var face = Vector3.zero; face[axis] = s; var uvN = r * face;
                    for (int i = 0; i + 1 < us.Length; i++)
                        for (int j = 0; j + 1 < vs.Length; j++)
                        {
                            Vector3 Corner(int di, int dj) { var p = Vector3.zero; p[axis] = s * h[axis]; p[ua] = us[i + di]; p[va] = vs[j + dj]; return p; }
                            Point(Corner(0, 0), out var p0, out var n0); Point(Corner(1, 0), out var p1, out var n1);
                            Point(Corner(1, 1), out var p2, out var n2); Point(Corner(0, 1), out var p3, out var n3);
                            Vector3 W(Vector3 q) => centre + r * q;
                            g.TriSmooth(W(p0), W(p1), W(p2), r * n0, r * n1, r * n2, uvN);
                            g.TriSmooth(W(p0), W(p2), W(p3), r * n0, r * n2, r * n3, uvN);
                        }
                }
        }

        internal static void Soft(this Geo g, Vector3 centre, Vector3 size, float radius, float crown = 0f) => g.Soft(centre, size, Quaternion.identity, radius, crown);

        /// <summary>A rug lying on a floor at <paramref name="y"/>: 14 mm thick with a rolled, bound edge (the rugs were flat
        /// sheets with no edge at all).</summary>
        internal static void Rug(this Geo g, float x0, float z0, float x1, float z1, float y) =>
            g.Soft(new Vector3((x0 + x1) * .5f, y + .007f, (z0 + z1) * .5f), new Vector3(Mathf.Abs(x1 - x0), .014f, Mathf.Abs(z1 - z0)), .0065f);

        /// <summary>A framed area rug with a contrasting woven border trim round all four edges.</summary>
        internal static void FramedRug(this GeoSet set, float x0, float z0, float x1, float z1, float y, Material field, Material border)
        {
            float xmin = Mathf.Min(x0, x1), xmax = Mathf.Max(x0, x1), zmin = Mathf.Min(z0, z1), zmax = Mathf.Max(z0, z1);
            float w = xmax - xmin, d = zmax - zmin, band = Mathf.Min(.24f, Mathf.Min(w, d) * .12f);
            set[field].Rug(xmin, zmin, xmax, zmax, y);
            if (w <= band * 2.5f || d <= band * 2.5f) return;
            foreach (int s in new[] { -1, 1 })
            {
                float cz = s < 0 ? zmin + band * 1.15f : zmax - band * 1.15f;
                set[border].RBox(new Vector3((xmin + xmax) * .5f, y + .0115f, cz), new Vector3(w - band * .8f, .009f, band * .55f));
                float cx = s < 0 ? xmin + band * 1.15f : xmax - band * 1.15f;
                set[border].RBox(new Vector3(cx, y + .0115f, (zmin + zmax) * .5f), new Vector3(band * .55f, .009f, d - band * .8f));
            }
        }

        /// <summary>Geo.Blob with enough rings and sides for its size that its outline reads round (balloons, pillows, jackets,
        /// the duffel were octagons).</summary>
        internal static void RBlob(this Geo g, Vector3 centre, Vector3 scale, int rings = 6, int segments = 10)
        {
            float m = Mathf.Max(scale.x, Mathf.Max(scale.y, scale.z));
            if (m >= .14f) { rings = Mathf.Max(rings, 7); segments = Mathf.Max(segments, 14); }
            else if (m >= .06f) { rings = Mathf.Max(rings, 5); segments = Mathf.Max(segments, 10); }
            g.Blob(centre, scale, rings, segments);
        }

        internal static void RBox(this Geo g, Vector3 centre, Vector3 size, Quaternion r)
        {
            float c = EdgeChamfer(size);
            if (c > 0f) g.Bevel(centre, size, r, c); else g.Box(centre, size, r);
        }

        /// <summary>(Open-topped or open-bottomed boxes stay plain: a chamfer would leave a rim where the open face was.)</summary>
        internal static void RBox(this Geo g, Vector3 centre, Vector3 size, Quaternion r, bool top, bool bottom)
        {
            if (top && bottom) g.RBox(centre, size, r); else g.Box(centre, size, r, top, bottom);
        }

        /// <summary>A flat disc in the plane square to <paramref name="normal"/>, facing it. (Geo.Disc always lies flat and only uses
        /// the normal to pick which way it faces, so the end grain, wheels, speaker cones and pulleys turned sideways lay flat inside
        /// their parts.)</summary>
        internal static void FaceDisc(this Geo g, Vector3 centre, float radius, int segments, Vector3 normal, float twist = 0f)
        {
            normal.Normalize();
            var a = Vector3.Cross(normal, Mathf.Abs(normal.y) > .9f ? Vector3.right : Vector3.up).normalized; var b = Vector3.Cross(normal, a);
            for (int i = 0; i < segments; i++)
            {
                float t0 = i / (float)segments * Mathf.PI * 2f + twist, t1 = (i + 1) / (float)segments * Mathf.PI * 2f + twist;
                g.Tri(centre, centre + (a * Mathf.Cos(t0) + b * Mathf.Sin(t0)) * radius, centre + (a * Mathf.Cos(t1) + b * Mathf.Sin(t1)) * radius, normal);
            }
        }

        /// <summary>A ring of a flat disc between two radii, square to <paramref name="normal"/> and facing it.</summary>
        internal static void FaceAnnulus(this Geo g, Vector3 centre, float inner, float outer, int segments, Vector3 normal, float twist = 0f)
        {
            normal.Normalize();
            var a = Vector3.Cross(normal, Mathf.Abs(normal.y) > .9f ? Vector3.right : Vector3.up).normalized; var b = Vector3.Cross(normal, a);
            for (int i = 0; i < segments; i++)
            {
                float t0 = i / (float)segments * Mathf.PI * 2f + twist, t1 = (i + 1) / (float)segments * Mathf.PI * 2f + twist;
                Vector3 d0 = a * Mathf.Cos(t0) + b * Mathf.Sin(t0), d1 = a * Mathf.Cos(t1) + b * Mathf.Sin(t1);
                g.Quad(centre + d0 * inner, centre + d1 * inner, centre + d1 * outer, centre + d0 * outer, normal);
            }
        }

        /// <summary>A sawn log end: a dark cambium edge, pale sapwood, a dark growth ring, paler wood and a dark heart, slightly off
        /// centre (one flat untextured disc read as a white plastic cap in fire and lamp light). Small ends get edge, face and heart.</summary>
        static void EndGrain(GeoSet set, Vector3 centre, float r, int segments, Vector3 normal, float twist = 0f)
        {
            normal.Normalize();
            var off = Vector3.ProjectOnPlane(new Vector3(Mathf.Sin(twist * 3.1f + r * 40f), .37f, Mathf.Cos(twist * 2.3f + r * 31f)), normal).normalized * r * .08f;
            var lift = normal * .001f;
            set[stumpHeart].FaceAnnulus(centre, r * .9f, r, segments, normal, twist);
            if (r >= .14f)
            {
                set[stumpRings].FaceAnnulus(centre, r * .62f, r * .9f, segments, normal, twist);
                set[stumpMid].FaceAnnulus(centre, r * .54f, r * .62f, segments, normal, twist);
                set[stumpRings].FaceAnnulus(centre, r * .2f, r * .54f, segments, normal, twist);
            }
            else set[stumpRings].FaceAnnulus(centre, r * .2f, r * .9f, segments, normal, twist);
            set[stumpMid].FaceDisc(centre + off + lift, r * .2f, Mathf.Max(5, segments / 2), normal, twist);
            set[stumpRings].FaceDisc(centre, r * .21f, Mathf.Max(5, segments / 2), normal, twist);
        }

        /// <summary>Geo.Slab with its rims chamfered (car and trailer bodies, doors, gable boards, the piano, the yacht's decks): the
        /// outline is inset by the chamfer for both faces and a sloped band joins each face to the side walls. The chamfer is
        /// 30% of the depth, at most 6 cm. Slabs with sides left open keep the plain extrusion.</summary>
        internal static void RSlab(this Geo g, Vector3 origin, Vector3 u, Vector3 v, Vector3 normal, float depth, System.Collections.Generic.IList<Vector2> outline, bool[] sides = null, bool back = true)
        {
            float c = Mathf.Min(Mathf.Abs(depth) * .3f, .06f);
            int n = outline.Count;
            if (sides != null || c < .004f || n < 3) { g.Slab(origin, u, v, normal, depth, outline, sides, back); return; }
            var nn = normal.normalized;
            float area = 0f;
            for (int i = 0; i < n; i++) { var a = outline[i]; var b = outline[(i + 1) % n]; area += a.x * b.y - b.x * a.y; }
            float o = area > 0f ? 1f : -1f;
            // The inset outline: each corner moved in along the bisector of its edges' inward normals (mitre capped).
            var inset = new System.Collections.Generic.List<Vector2>(n);
            for (int i = 0; i < n; i++)
            {
                Vector2 p0 = outline[(i + n - 1) % n], p1 = outline[i], p2 = outline[(i + 1) % n];
                var e1 = (p1 - p0).normalized; var e2 = (p2 - p1).normalized;
                var n1 = new Vector2(-e1.y, e1.x) * o; var n2 = new Vector2(-e2.y, e2.x) * o;
                var bis = n1 + n2; if (bis.sqrMagnitude < 1e-8f) bis = n1; bis.Normalize();
                inset.Add(p1 + bis * (c / Mathf.Max(Vector2.Dot(bis, n1), .4f)));
            }
            Vector3 P(Vector2 q, float d) => origin + u * q.x + v * q.y + nn * d;
            g.Shape(origin + nn * depth, u, v, inset, nn);
            if (back) g.Shape(origin, u, v, inset, -nn);
            float wall0 = back ? c : 0f;
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                var e = outline[j] - outline[i]; if (e.sqrMagnitude < 1e-10f) continue;
                var out2 = new Vector2(e.y, -e.x).normalized * o;
                var outward = (u * out2.x + v * out2.y).normalized;
                g.Quad(P(outline[i], wall0), P(outline[j], wall0), P(outline[j], depth - c), P(outline[i], depth - c), outward);
                g.Quad(P(outline[i], depth - c), P(outline[j], depth - c), P(inset[j], depth), P(inset[i], depth), (outward + nn).normalized);
                if (back) g.Quad(P(outline[i], c), P(outline[j], c), P(inset[j], 0f), P(inset[i], 0f), (outward - nn).normalized);
            }
        }

        internal static void RCylinder(this Geo g, Vector3 foot, float radius, float height, int segments = 12, bool top = true, bool bottom = false)
        {
            segments = Mathf.Max(segments, radius >= .1f ? 14 : radius >= .04f ? 10 : segments);
            float e = Mathf.Min(radius * .25f, .025f);
            // Capped posts and poles thicker than a rail get an eased top rim.
            if (top && radius >= .04f && height > e * 3f)
                g.Lathe(foot, new[] { new Vector2(radius, 0f), new Vector2(radius, height - e), new Vector2(radius - e * .3f, height - e * .3f), new Vector2(radius - e, height) }, segments, true, bottom);
            else g.Cylinder(foot, radius, height, segments, top, bottom);
        }

        /// <summary>A lathe with enough sides for its size (round profiles only: 4- and 5-sided pyramids and caps keep their count).</summary>
        internal static void RLathe(this Geo g, Vector3 foot, System.Collections.Generic.IList<Vector2> profile, int segments, bool capTop = true, bool capBottom = false, bool smoothAround = true, float twist = 0f)
        {
            float r = 0f; foreach (var p in profile) r = Mathf.Max(r, p.x);
            if (segments >= 6) segments = Mathf.Max(segments, r >= .2f ? 18 : r >= .08f ? 12 : segments);
            g.Lathe(foot, profile, segments, capTop, capBottom, smoothAround, twist);
        }
    }
}
#endif
