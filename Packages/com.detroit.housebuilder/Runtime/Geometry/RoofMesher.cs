using System.Collections.Generic;
using UnityEngine;

namespace DetroitHouseBuilder
{
    /// <summary>
    /// Hip / pyramid / gable roofs over a W x D footprint (house-local: x in [ox, ox+W], z in [oz, oz+D]).
    /// Produces roof planes (R_Roof), folded ridge/hip caps, fascia and boxed soffit (R_Trim),
    /// gable walls (cladding slot, optionally with attic windows cut in), rake boards, and returns
    /// eave runs for gutters. Also small roofs for porches (half-hip, shed) that lean on a wall.
    /// </summary>
    public static class RoofMesher
    {
        public class Result
        {
            public float eaveTop;           // roof surface height at the fascia line
            public float ridge;             // ridge height
            public List<Vector3[]> eaveRuns = new List<Vector3[]>();   // closed loop (hip) or open runs (gable), at the fascia face top
            public List<Vector3> eaveNormals = new List<Vector3>();    // outward normal per open run
            public bool closedLoop;
            public List<(Vector3 a, Vector3 b)> ridgeLines = new List<(Vector3, Vector3)>();
        }

        /// <summary>
        /// The wall under one gable end, in its facade frame, so the gable is cut with attic
        /// windows and its brick/siding coursing continues from the facade below.
        /// </summary>
        public class GableEnd
        {
            public Vector3 p0, uDir, n;
            public float uStart, uEnd;       // gable base in facade u (the roof span at the wall plane)
            public float uOffset;
            public List<WallMesher.Hole> holes;
            public string slot;
            public bool skip;                // no wall (a porch gable's back end against the house)
            public float vOffset;            // brick coursing shift (matches the facade below)
        }

        public static Result Build(MeshBuilder mb, float W, float D, float plate, RoofPlan rf, string gableSlot, float gableUOffsetLeft, float gableUOffsetRight,
                                   float ox = 0f, float oz = 0f, GableEnd[] ends = null)
        {
            var res = new Result();
            float o = rf.overhang;
            float p = rf.pitch;
            float fh = DetroitDims.FasciaHeight;
            float yE = plate + fh;
            res.eaveTop = yE;
            if (rf.type == "gable")
            {
                BuildGable(mb, W, D, plate, rf, res, gableSlot, gableUOffsetLeft, gableUOffsetRight, ox, oz, ends);
                return res;
            }
            float x0 = ox - o, x1 = ox + W + o, z0 = oz - o, z1 = oz + D + o;
            float wr = x1 - x0, dr = z1 - z0;
            bool alongX = wr >= dr;
            float half = (alongX ? dr : wr) * 0.5f;
            float yR = yE + half * p;
            res.ridge = yR;
            Vector3 e00 = new Vector3(x0, yE, z0), e10 = new Vector3(x1, yE, z0), e11 = new Vector3(x1, yE, z1), e01 = new Vector3(x0, yE, z1);
            Vector3 ra, rb;
            if (alongX) { ra = new Vector3(x0 + half, yR, (z0 + z1) * 0.5f); rb = new Vector3(x1 - half, yR, (z0 + z1) * 0.5f); }
            else { ra = new Vector3((x0 + x1) * 0.5f, yR, z0 + half); rb = new Vector3((x0 + x1) * 0.5f, yR, z1 - half); }
            bool pyramid = rf.type == "pyramid" || Vector3.Distance(ra, rb) < 0.05f;
            if (pyramid) { var c = (ra + rb) * 0.5f; ra = rb = c; }

            var faces = new List<(Vector3[] pts, Vector3 n)>();
            if (alongX)
            {
                faces.Add((pyramid ? new[] { e00, e10, ra } : new[] { e00, e10, rb, ra }, Vector3.back));
                faces.Add((pyramid ? new[] { e11, e01, ra } : new[] { e11, e01, ra, rb }, Vector3.forward));
                faces.Add((new[] { e01, e00, ra }, Vector3.left));
                faces.Add((new[] { e10, e11, rb }, Vector3.right));
            }
            else
            {
                faces.Add((pyramid ? new[] { e01, e00, ra } : new[] { e01, e00, ra, rb }, Vector3.left));
                faces.Add((pyramid ? new[] { e10, e11, ra } : new[] { e10, e11, rb, ra }, Vector3.right));
                faces.Add((new[] { e00, e10, ra }, Vector3.back));
                faces.Add((new[] { e11, e01, rb }, Vector3.forward));
            }
            foreach (var f in faces) mb.Polygon(f.pts, "R_Roof", f.n + Vector3.up);

            // caps: ridge + 4 hips
            if (!pyramid)
            {
                Cap(mb, ra, rb, alongX ? Vector3.back : Vector3.left, alongX ? Vector3.forward : Vector3.right, p);
                res.ridgeLines.Add((ra, rb));
            }
            Vector3[] corners = { e00, e10, e11, e01 };
            foreach (var c in corners)
            {
                Vector3 top = (Vector3.Distance(c, ra) < Vector3.Distance(c, rb)) ? ra : rb;
                if (pyramid) top = ra;
                Vector3 s1 = new Vector3(Mathf.Sign(c.x - (x0 + x1) * 0.5f), 0, 0);
                Vector3 s2 = new Vector3(0, 0, Mathf.Sign(c.z - (z0 + z1) * 0.5f));
                Cap(mb, c, top, s1, s2, p);
                res.ridgeLines.Add((c, top));
            }

            // fascia + soffit, and the roofing's edge showing past the fascia
            Fascia(mb, new[] { e00, e10, e11, e01 }, fh, true);
            Soffit(mb, ox, oz, ox + W, oz + D, x0, x1, z0, z1, plate);
            var loop = new[] { e00, e10, e11, e01 };
            for (int i = 0; i < 4; i++)
                EdgeLip(mb, loop[i], loop[(i + 1) % 4], OutwardGuess(loop[i], loop[(i + 1) % 4], loop), p, true);
            res.closedLoop = true;
            res.eaveRuns.Add(new[] { e00, e10, e11, e01 });
            return res;
        }

        static void BuildGable(MeshBuilder mb, float W, float D, float plate, RoofPlan rf, Result res, string gableSlot, float uOffL, float uOffR,
                               float ox, float oz, GableEnd[] ends)
        {
            float o = rf.overhang;
            float rk = rf.rake;
            float p = rf.pitch;
            float fh = DetroitDims.FasciaHeight;
            float yE = plate + fh;
            bool alongX = rf.ridgeAlongX;
            // work in a frame where the ridge runs along "a" (length La), span along "b" (length Lb)
            float La = alongX ? W : D;
            float Lb = alongX ? D : W;
            float half = Lb * 0.5f + o;
            float yR = yE + half * p;
            res.ridge = yR;
            Vector3 M(float a, float y, float b) => alongX ? new Vector3(ox + a, y, oz + b) : new Vector3(ox + b, y, oz + a);
            Vector3 nb0 = alongX ? Vector3.back : Vector3.left;
            Vector3 nb1 = -nb0;
            float a0 = -rk, a1 = La + rk, b0 = -o, b1 = Lb + o, bc = Lb * 0.5f;
            Vector3 f0 = M(a0, yE, b0), f1 = M(a1, yE, b0), r0 = M(a0, yR, bc), r1 = M(a1, yR, bc), k0 = M(a0, yE, b1), k1 = M(a1, yE, b1);
            mb.Polygon(new[] { f0, f1, r1, r0 }, "R_Roof", nb0 + Vector3.up);
            mb.Polygon(new[] { k1, k0, r0, r1 }, "R_Roof", nb1 + Vector3.up);
            Cap(mb, r0, r1, nb0, nb1, p);
            res.ridgeLines.Add((r0, r1));

            // gable walls at a = 0 and a = La (from the plate to under the roof, 0.15 thick deck)
            float th = 0.16f;
            float yWall = yE + o * p - th;                 // roof underside at the wall line
            float yApex = yR - th;
            for (int end = 0; end < 2; end++)
            {
                float a = end == 0 ? 0f : La;
                Vector3 n = alongX ? (end == 0 ? Vector3.left : Vector3.right) : (end == 0 ? Vector3.back : Vector3.forward);
                var ge = ends != null ? ends[end] : null;
                if (ends != null && (ge == null || ge.skip)) continue;
                if (ge != null)
                    WallMesher.Gable(mb, ge.p0, ge.uDir, ge.n, ge.uStart, ge.uEnd, plate, yWall, yApex, ge.holes, DetroitDims.Reveal, ge.slot ?? gableSlot, ge.uOffset, ge.vOffset);
                else
                {
                    var pts = new[] { M(a, plate, 0f), M(a, yWall, 0f), M(a, yApex, bc), M(a, yWall, Lb), M(a, plate, Lb) };
                    GablePoly(mb, pts, n, gableSlot, end == 0 ? uOffL : uOffR);
                }
                // rake boards (barge) + rake soffit
                Vector3 outN = n * rk;
                var e0 = M(a, yE, b0) + outN; var e1 = M(a, yR, bc) + outN; var e2 = M(a, yE, b1) + outN;
                RakeBoard(mb, e0, e1, n, 0.2f);
                RakeBoard(mb, e1, e2, n, 0.2f);
                EdgeLip(mb, e0 + Vector3.up * 0.02f, e1 + Vector3.up * 0.02f, n, 0f, false);
                EdgeLip(mb, e1 + Vector3.up * 0.02f, e2 + Vector3.up * 0.02f, n, 0f, false);
                // soffit under the rake overhang (sloped strip from the wall to the rake board)
                var w0 = M(a, yE - 0.18f, b0); var w1 = M(a, yR - 0.18f, bc); var w2 = M(a, yE - 0.18f, b1);
                mb.Quad(w0, w1, w1 + outN, w0 + outN, "R_Trim", Vector3.down);
                mb.Quad(w1, w2, w2 + outN, w1 + outN, "R_Trim", Vector3.down);
            }
            // eaves: fascia + soffit along the two eave sides
            for (int side = 0; side < 2; side++)
            {
                float b = side == 0 ? b0 : b1;
                Vector3 n = side == 0 ? nb0 : nb1;
                Vector3 s0 = M(a0, yE, b), s1 = M(a1, yE, b);
                mb.Quad(s0 + Vector3.down * fh, s1 + Vector3.down * fh, s1, s0, "R_Trim", n);
                EdgeLip(mb, s0, s1, n, p, true);
                float bw = side == 0 ? 0f : Lb;
                mb.Quad(M(a0, plate, b), M(a1, plate, b), M(a1, plate, bw), M(a0, plate, bw), "R_Trim", Vector3.down);
                res.eaveRuns.Add(new[] { s0, s1 });
                res.eaveNormals.Add(n);
            }
            res.closedLoop = false;
        }

        static void GablePoly(MeshBuilder mb, Vector3[] pts, Vector3 n, string slot, float uOff)
        {
            // triangulate the pentagon as a fan with explicit continuous UVs (u along the wall, v = height)
            Vector3 u = Vector3.Cross(n, Vector3.up).normalized;
            var uv = new Vector2[pts.Length];
            float minU = float.MaxValue;
            foreach (var q in pts) minU = Mathf.Min(minU, Vector3.Dot(q, u));
            for (int i = 0; i < pts.Length; i++) uv[i] = new Vector2(uOff + Vector3.Dot(pts[i], u) - minU, pts[i].y);
            for (int i = 1; i + 1 < pts.Length; i++)
            {
                Vector3 a = pts[0], b = pts[i], c = pts[i + 1];
                mb.QuadUV(a, b, c, c, uv[0], uv[i], uv[i + 1], uv[i + 1], slot, n);
            }
        }

        /// <summary>
        /// The roofing's edge past the fascia or barge board: shingles + deck show as a dark band
        /// ~3 cm thick, with the drip edge's metal underside. `drop` is the roof's pitch when the lip
        /// runs down-slope (eaves), 0 along a rake. Ends overhang a little so hip corners close.
        /// </summary>
        internal static void EdgeLip(MeshBuilder mb, Vector3 a, Vector3 b, Vector3 o, float pitch, bool extendEnds)
        {
            o.y = 0f;
            if (o.sqrMagnitude < 1e-6f) return;
            o.Normalize();
            const float reach = 0.035f, up = 0.018f, down = 0.012f;
            if (extendEnds)
            {
                Vector3 d = (b - a).normalized * reach;
                a -= d; b += d;
            }
            Vector3 u = Vector3.up * up, dn = Vector3.down * down, fwd = o * reach + Vector3.down * (reach * pitch);
            mb.Quad(a + u, b + u, b + u + fwd, a + u + fwd, "R_Roof", Vector3.up + o * 0.3f);
            mb.Quad(a + u + fwd, b + u + fwd, b + dn + fwd, a + dn + fwd, "R_Roof", o);
            mb.Quad(a + dn, b + dn, b + dn + fwd, a + dn + fwd, "R_Gutter", Vector3.down);
        }

        internal static void RakeBoard(MeshBuilder mb, Vector3 a, Vector3 b, Vector3 n, float h)
        {
            Vector3 d = Vector3.down * h;
            mb.Quad(a + d, b + d, b + Vector3.up * 0.02f, a + Vector3.up * 0.02f, "R_Trim", n);
            mb.Quad(a + d, b + d, b + d - n * 0.03f, a + d - n * 0.03f, "R_Trim", Vector3.down);
        }

        /// <summary>Folded cap strip along a ridge/hip line, lying on the two adjacent planes.</summary>
        internal static void Cap(MeshBuilder mb, Vector3 a, Vector3 b, Vector3 side1, Vector3 side2, float pitch)
        {
            Vector3 line = (b - a).normalized;
            float w = DetroitDims.CapWidth;
            foreach (var sd in new[] { side1, side2 })
            {
                Vector3 s = sd;
                s -= line * Vector3.Dot(s, line);
                s.y = 0f;
                if (s.sqrMagnitude < 1e-6f) continue;
                s.Normalize();
                // drop along the roof slope
                Vector3 edge = s * w + Vector3.down * (w * pitch * 0.95f);
                Vector3 lift = Vector3.up * 0.025f;
                mb.Quad(a + lift, b + lift, b + edge + lift, a + edge + lift, "R_Roof", Vector3.up + s);
                mb.Quad(a + edge + lift, b + edge + lift, b + edge, a + edge, "R_Roof", s);
            }
        }

        static void Fascia(MeshBuilder mb, Vector3[] loop, float fh, bool closed)
        {
            int n = loop.Length;
            for (int i = 0; i < (closed ? n : n - 1); i++)
            {
                Vector3 a = loop[i], b = loop[(i + 1) % n];
                mb.Quad(a + Vector3.down * fh, b + Vector3.down * fh, b, a, "R_Trim", OutwardGuess(a, b, loop));
            }
        }

        static Vector3 OutwardGuess(Vector3 a, Vector3 b, Vector3[] loop)
        {
            Vector3 c = Vector3.zero;
            foreach (var q in loop) c += q;
            c /= loop.Length;
            Vector3 m = (a + b) * 0.5f;
            Vector3 d = m - c;
            d.y = 0f;
            Vector3 along = (b - a).normalized;
            d -= along * Vector3.Dot(d, along);
            return d.normalized;
        }

        static void Soffit(MeshBuilder mb, float ix0, float iz0, float ix1, float iz1, float x0, float x1, float z0, float z1, float y)
        {
            Vector3 P(float x, float z) => new Vector3(x, y, z);
            mb.Quad(P(x0, z0), P(x1, z0), P(ix1, iz0), P(ix0, iz0), "R_Trim", Vector3.down);
            mb.Quad(P(x1, z0), P(x1, z1), P(ix1, iz1), P(ix1, iz0), "R_Trim", Vector3.down);
            mb.Quad(P(x1, z1), P(x0, z1), P(ix0, iz1), P(ix1, iz1), "R_Trim", Vector3.down);
            mb.Quad(P(x0, z1), P(x0, z0), P(ix0, iz0), P(ix0, iz1), "R_Trim", Vector3.down);
        }

        // ================================================================== porch roofs (lean on the front wall)

        /// <summary>
        /// Half-hip porch roof against the wall plane z = zWall: front slope + two hipped sides, eaves
        /// (x0..x1, zFront) include the overhang; the porch outline (ix0..ix1, izFront) gets soffits.
        /// Narrow roofs turn into a hip-front with a short ridge running back to the wall.
        /// </summary>
        public static Result HalfHip(MeshBuilder mb, float x0, float x1, float zFront, float zWall, float yE, float pitch,
                                     float ix0, float ix1, float izFront)
        {
            var res = new Result { eaveTop = yE };
            float run = zWall - zFront;
            float W = x1 - x0;
            float fh = DetroitDims.FasciaHeight;
            Vector3 f0 = new Vector3(x0, yE, zFront), f1 = new Vector3(x1, yE, zFront);
            Vector3 w0 = new Vector3(x0, yE, zWall), w1 = new Vector3(x1, yE, zWall);
            if (W * 0.5f >= run)
            {
                float yTop = yE + run * pitch;
                Vector3 ta = new Vector3(x0 + run, yTop, zWall), tb = new Vector3(x1 - run, yTop, zWall);
                mb.Polygon(new[] { f0, f1, tb, ta }, "R_Roof", Vector3.back + Vector3.up);
                mb.Polygon(new[] { w0, f0, ta }, "R_Roof", Vector3.left + Vector3.up);
                mb.Polygon(new[] { f1, w1, tb }, "R_Roof", Vector3.right + Vector3.up);
                Cap(mb, f0, ta, Vector3.left, Vector3.back, pitch);
                Cap(mb, f1, tb, Vector3.right, Vector3.back, pitch);
                res.ridge = yTop;
            }
            else
            {
                float h = W * 0.5f;
                float yR = yE + h * pitch;
                float xm = (x0 + x1) * 0.5f;
                Vector3 apex = new Vector3(xm, yR, zFront + h), back = new Vector3(xm, yR, zWall);
                mb.Polygon(new[] { f0, f1, apex }, "R_Roof", Vector3.back + Vector3.up);
                mb.Polygon(new[] { w0, f0, apex, back }, "R_Roof", Vector3.left + Vector3.up);
                mb.Polygon(new[] { f1, w1, back, apex }, "R_Roof", Vector3.right + Vector3.up);
                Cap(mb, apex, back, Vector3.left, Vector3.right, pitch);
                Cap(mb, f0, apex, Vector3.left, Vector3.back, pitch);
                Cap(mb, f1, apex, Vector3.right, Vector3.back, pitch);
                res.ridge = yR;
            }
            Fascia(mb, new[] { w0, f0, f1, w1 }, fh, false);
            PorchSoffit(mb, x0, x1, zFront, zWall, ix0, ix1, izFront, yE - fh);
            EdgeLip(mb, w0, f0, Vector3.left, pitch, true);
            EdgeLip(mb, f0, f1, Vector3.back, pitch, true);
            EdgeLip(mb, f1, w1, Vector3.right, pitch, true);
            res.eaveRuns.Add(new[] { f0, f1 });
            res.eaveNormals.Add(Vector3.back);
            return res;
        }

        /// <summary>Lean-to porch roof rising from the front eave to the wall, with trimmed side wedges.</summary>
        public static Result Shed(MeshBuilder mb, float x0, float x1, float zFront, float zWall, float yE, float pitch,
                                  float ix0, float ix1, float izFront)
        {
            var res = new Result { eaveTop = yE };
            float yTop = yE + (zWall - zFront) * pitch;
            float fh = DetroitDims.FasciaHeight;
            Vector3 f0 = new Vector3(x0, yE, zFront), f1 = new Vector3(x1, yE, zFront);
            Vector3 t0 = new Vector3(x0, yTop, zWall), t1 = new Vector3(x1, yTop, zWall);
            mb.Polygon(new[] { f0, f1, t1, t0 }, "R_Roof", Vector3.back + Vector3.up);
            // front fascia + sloped rake boards and the side wedges under them
            mb.Quad(f0 + Vector3.down * fh, f1 + Vector3.down * fh, f1, f0, "R_Trim", Vector3.back);
            foreach (var side in new[] { -1, 1 })
            {
                float x = side < 0 ? x0 : x1;
                Vector3 n = side < 0 ? Vector3.left : Vector3.right;
                Vector3 a = new Vector3(x, yE - fh, zFront), b = new Vector3(x, yE, zFront), c = new Vector3(x, yTop, zWall), d = new Vector3(x, yTop - fh, zWall);
                mb.Quad(a, b, c, d, "R_Trim", n);
            }
            PorchSoffit(mb, x0, x1, zFront, zWall, ix0, ix1, izFront, yE - fh);
            EdgeLip(mb, f0, f1, Vector3.back, pitch, true);
            EdgeLip(mb, f0, t0, Vector3.left, 0f, false);
            EdgeLip(mb, f1, t1, Vector3.right, 0f, false);
            res.ridge = yTop;
            res.eaveRuns.Add(new[] { f0, f1 });
            res.eaveNormals.Add(Vector3.back);
            return res;
        }

        static void PorchSoffit(MeshBuilder mb, float x0, float x1, float zFront, float zWall, float ix0, float ix1, float izFront, float y)
        {
            Vector3 P(float x, float z) => new Vector3(x, y, z);
            mb.Quad(P(x0, zFront), P(x1, zFront), P(ix1, izFront), P(ix0, izFront), "R_Trim", Vector3.down);
            if (ix0 - x0 > 0.01f) mb.Quad(P(x0, zFront), P(ix0, izFront), P(ix0, zWall), P(x0, zWall), "R_Trim", Vector3.down);
            if (x1 - ix1 > 0.01f) mb.Quad(P(ix1, izFront), P(x1, zFront), P(x1, zWall), P(ix1, zWall), "R_Trim", Vector3.down);
        }

        /// <summary>K-style gutter swept along the eave (loop or open run) at the fascia face.</summary>
        public static void Gutters(MeshBuilder mb, Result res, float drop = DetroitDims.GutterDrop)
        {
            var prof = DetroitDims.GutterProfile;
            // profile winding in (out, up) space decides which side of each edge is outside the metal
            float area = 0f;
            for (int j = 0; j < prof.Length; j++)
            {
                var a = prof[j];
                var b = prof[(j + 1) % prof.Length];
                area += a.x * b.y - b.x * a.y;
            }
            for (int ri = 0; ri < res.eaveRuns.Count; ri++)
            {
                var run = res.eaveRuns[ri];
                bool closed = res.closedLoop;
                int n = run.Length;
                var pts = new List<Vector3>();
                var outs = new List<Vector3>();
                for (int i = 0; i < n; i++)
                {
                    Vector3 prev = run[(i - 1 + n) % n], cur = run[i], next = run[(i + 1) % n];
                    Vector3 o;
                    if (closed)
                    {
                        Vector3 o1 = OutwardGuess(prev, cur, run), o2 = OutwardGuess(cur, next, run);
                        o = (o1 + o2);
                        float cos = Mathf.Max(0.3f, Vector3.Dot(o.normalized, o1));
                        o = o.normalized / cos;          // miter
                    }
                    else
                    {
                        o = res.eaveNormals[ri];
                    }
                    pts.Add(cur + Vector3.down * drop);
                    outs.Add(o);
                }
                int rings = closed ? n + 1 : n;
                var ringVerts = new List<Vector3[]>();
                for (int i = 0; i < rings; i++)
                {
                    int k = i % n;
                    var ring = new Vector3[prof.Length];
                    for (int j = 0; j < prof.Length; j++) ring[j] = pts[k] + outs[k] * prof[j].x + Vector3.up * prof[j].y;
                    ringVerts.Add(ring);
                }
                if (!closed)
                {
                    // extend the open run by 0.02 past each end and cap
                    Vector3 dir = (pts[n - 1] - pts[0]).normalized;
                    for (int j = 0; j < prof.Length; j++) { ringVerts[0][j] -= dir * 0.02f; ringVerts[n - 1][j] += dir * 0.02f; }
                }
                for (int i = 0; i + 1 < ringVerts.Count; i++)
                {
                    var r0 = ringVerts[i];
                    var r1 = ringVerts[i + 1];
                    Vector3 oDir = outs[i % n].normalized;
                    for (int j = 0; j < prof.Length; j++)
                    {
                        int jn = (j + 1) % prof.Length;
                        Vector3 a = r0[j], b = r0[jn], c = r1[jn], d = r1[j];
                        Vector2 e = prof[jn] - prof[j];
                        Vector2 n2 = area > 0f ? new Vector2(e.y, -e.x) : new Vector2(-e.y, e.x);
                        Vector3 facing = oDir * n2.x + Vector3.up * n2.y;
                        mb.Quad(a, b, c, d, "R_Gutter", facing);
                    }
                }
                if (!closed)
                {
                    foreach (var end in new[] { 0, ringVerts.Count - 1 })
                    {
                        var r = ringVerts[end];
                        Vector3 dir = (pts[n - 1] - pts[0]).normalized * (end == 0 ? -1f : 1f);
                        // outer profile polygon (points 0..6) as the cap
                        var cap = new List<Vector3>();
                        for (int j = 0; j <= 6; j++) cap.Add(r[j]);
                        mb.Polygon(cap, "R_Gutter", dir);
                    }
                }
            }
        }

    }
}
