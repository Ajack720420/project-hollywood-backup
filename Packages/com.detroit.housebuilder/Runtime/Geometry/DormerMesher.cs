using System.Collections.Generic;
using UnityEngine;

namespace DetroitHouseBuilder
{
    /// <summary>
    /// Dormers on a main roof slope. Everything is expressed in the facade frame under that slope:
    /// u along the facade, t inward from the wall line, y up, P(u, y, t) = p0 + uDir*u - n*t + up*y.
    /// The main slope is y(t) = yE + (t - tEave) * pitch. Dormers are additive: their cheeks and roofs
    /// run into the main roof, which hides whatever lies below its surface, so no hole is cut.
    /// </summary>
    public static class DormerMesher
    {
        public const float Tuck = 0.2f;        // cheeks/face extend this far below the roof surface
        public const float Fascia = 0.16f;
        public const float Overhang = 0.25f;

        public struct Slope
        {
            public float yE, tEave, pitch;
            public float Y(float t) => yE + (t - tEave) * pitch;
            public float T(float y) => tEave + (y - yE) / pitch;
        }

        /// <summary>Highest point of the dormer roof and how far back (t) the dormer reaches.</summary>
        public static void Extent(Slope s, DormerPlan d, out float top, out float tBack)
        {
            float yEd = d.wallTop + Fascia;
            float hs = d.width * 0.5f + Overhang;
            if (d.kind == "shed")
            {
                float tFront = d.faceInset - Overhang;
                tBack = ShedMeet(s, yEd, tFront, d.pitch);
                top = s.Y(tBack);
            }
            else
            {
                top = yEd + hs * d.pitch;
                tBack = s.T(top);
            }
        }

        static float ShedMeet(Slope s, float yEd, float tFront, float ps) =>
            (yEd - tFront * ps - s.yE + s.tEave * s.pitch) / Mathf.Max(0.05f, s.pitch - ps);

        public static void Build(MeshBuilder mb, Vector3 p0, Vector3 uDir, Vector3 n, float uOffset, Slope s, DormerPlan d, List<WallMesher.Hole> holes)
        {
            Vector3 P(float u, float y, float t) => p0 + uDir * u - n * t + Vector3.up * y;
            float u0 = d.u - d.width * 0.5f, u1 = d.u + d.width * 0.5f;
            float tf = d.faceInset;
            float yb = s.Y(tf);
            float yp = d.wallTop;
            float yEd = yp + Fascia;
            float o = Overhang;
            float tFront = tf - o;
            Vector3 faceP0 = p0 - n * tf;
            string clad = string.IsNullOrEmpty(d.cladding) ? "R_Siding" : d.cladding;

            // face wall with the windows cut in
            WallMesher.Rect(mb, faceP0, uDir, n, u0, u1, yb - Tuck, yp, holes, DetroitDims.Reveal * 0.8f, clad, uOffset);

            // cheeks: from the face back to where their top meets the main roof
            float tTop, yTop;
            if (d.kind == "shed")
            {
                tTop = ShedMeet(s, yp, tf, d.pitch);
                yTop = s.Y(tTop);
            }
            else
            {
                tTop = s.T(yp);
                yTop = yp;
            }
            foreach (int side in new[] { -1, 1 })
            {
                float u = side < 0 ? u0 : u1;
                Vector3 cn = side < 0 ? -uDir : uDir;
                mb.Polygon(new[] { P(u, yb - Tuck, tf), P(u, yp, tf), P(u, yTop, tTop), P(u, yTop - Tuck, tTop) }, clad, cn);
            }

            float hs = d.width * 0.5f + o;
            Vector3 fl = P(u0 - o, yEd, tFront), fr = P(u1 + o, yEd, tFront);
            switch (d.kind)
            {
                case "shed":
                {
                    float tI = ShedMeet(s, yEd, tFront, d.pitch);
                    float yI = s.Y(tI);
                    Vector3 bl = P(u0 - o, yI, tI), br = P(u1 + o, yI, tI);
                    mb.Polygon(new[] { fl, fr, br, bl }, "R_Roof", n + Vector3.up);
                    mb.Quad(fl + Vector3.down * Fascia, fr + Vector3.down * Fascia, fr, fl, "R_Trim", n);
                    RoofMesher.EdgeLip(mb, fl, fr, n, d.pitch, true);
                    RoofMesher.EdgeLip(mb, fl, bl, -uDir, 0f, false);
                    RoofMesher.EdgeLip(mb, fr, br, uDir, 0f, false);
                    // side rake boards + the wedge between the rake and the cheek
                    foreach (int side in new[] { -1, 1 })
                    {
                        Vector3 a = side < 0 ? fl : fr, b = side < 0 ? bl : br;
                        Vector3 cn = side < 0 ? -uDir : uDir;
                        mb.Quad(a + Vector3.down * Fascia, a, b, b + Vector3.down * Fascia, "R_Trim", cn);
                    }
                    // soffit under the front overhang
                    mb.Quad(P(u0 - o, yp, tFront), P(u1 + o, yp, tFront), P(u1 + o, yp, tf), P(u0 - o, yp, tf), "R_Trim", Vector3.down);
                    // side soffits: from the rake wedge's lower edge in to the cheek's top (parallel lines, so planar)
                    foreach (int side in new[] { -1, 1 })
                    {
                        float ue = side < 0 ? u0 - o : u1 + o, uw = side < 0 ? u0 : u1;
                        mb.Quad(P(ue, yp, tFront), P(ue, yI - Fascia, tI), P(uw, yTop, tTop), P(uw, yp, tf), "R_Trim", Vector3.down);
                    }
                    break;
                }
                case "hip":
                {
                    float yR = yEd + hs * d.pitch;
                    float tRb = s.T(yR);
                    float tRf = Mathf.Min(tFront + hs, tRb);
                    float tEb = s.T(yEd);
                    Vector3 bl = P(u0 - o, yEd, tEb), br = P(u1 + o, yEd, tEb);
                    Vector3 rf = P(d.u, yR, tRf), rb = P(d.u, yR, tRb);
                    mb.Polygon(new[] { fl, bl, rb, rf }, "R_Roof", -uDir + Vector3.up);
                    mb.Polygon(new[] { br, fr, rf, rb }, "R_Roof", uDir + Vector3.up);
                    mb.Polygon(new[] { fr, fl, rf }, "R_Roof", n + Vector3.up);
                    if (tRb - tRf > 0.02f) RoofMesher.Cap(mb, rf, rb, -uDir, uDir, d.pitch);
                    RoofMesher.Cap(mb, fl, rf, -uDir, n, d.pitch);
                    RoofMesher.Cap(mb, fr, rf, uDir, n, d.pitch);
                    Eaves(mb, P, u0, u1, o, yEd, yp, tFront, tf, tEb, n, uDir);
                    RoofMesher.EdgeLip(mb, fl, fr, n, d.pitch, true);
                    RoofMesher.EdgeLip(mb, bl, fl, -uDir, d.pitch, true);
                    RoofMesher.EdgeLip(mb, fr, br, uDir, d.pitch, true);
                    break;
                }
                default:   // gable
                {
                    float yR = yEd + hs * d.pitch;
                    float tRb = s.T(yR);
                    float tEb = s.T(yEd);
                    Vector3 bl = P(u0 - o, yEd, tEb), br = P(u1 + o, yEd, tEb);
                    Vector3 rf = P(d.u, yR, tFront), rb = P(d.u, yR, tRb);
                    mb.Polygon(new[] { fl, bl, rb, rf }, "R_Roof", -uDir + Vector3.up);
                    mb.Polygon(new[] { br, fr, rf, rb }, "R_Roof", uDir + Vector3.up);
                    RoofMesher.Cap(mb, rf, rb, -uDir, uDir, d.pitch);
                    // gable above the face (no holes), rake boards in front of it
                    float th = 0.12f;
                    WallMesher.Gable(mb, faceP0, uDir, n, u0, u1, yp, yEd + o * d.pitch - th, yR - th, null, 0f, clad, uOffset);
                    RoofMesher.RakeBoard(mb, fl, rf, n, 0.16f);
                    RoofMesher.RakeBoard(mb, rf, fr, n, 0.16f);
                    // rake soffits: from the rake boards back to the gable face
                    Vector3 dn = Vector3.down * 0.16f, toFace = -n * o;
                    mb.Quad(fl + dn, rf + dn, rf + dn + toFace, fl + dn + toFace, "R_Trim", Vector3.down);
                    mb.Quad(rf + dn, fr + dn, fr + dn + toFace, rf + dn + toFace, "R_Trim", Vector3.down);
                    RoofMesher.EdgeLip(mb, fl + Vector3.up * 0.02f, rf + Vector3.up * 0.02f, n, 0f, false);
                    RoofMesher.EdgeLip(mb, rf + Vector3.up * 0.02f, fr + Vector3.up * 0.02f, n, 0f, false);
                    RoofMesher.EdgeLip(mb, fl, bl, -uDir, d.pitch, true);
                    RoofMesher.EdgeLip(mb, fr, br, uDir, d.pitch, true);
                    // side fascia + soffit
                    foreach (int side in new[] { -1, 1 })
                    {
                        float ue = side < 0 ? u0 - o : u1 + o, uw = side < 0 ? u0 : u1;
                        Vector3 cn = side < 0 ? -uDir : uDir;
                        Vector3 a = P(ue, yEd, tFront), b = P(ue, yEd, tEb);
                        mb.Quad(a + Vector3.down * Fascia, b + Vector3.down * Fascia, b, a, "R_Trim", cn);
                        mb.Quad(P(ue, yp, tFront), P(ue, yp, s.T(yp)), P(uw, yp, s.T(yp)), P(uw, yp, tFront), "R_Trim", Vector3.down);
                    }
                    break;
                }
            }
        }

        static void Eaves(MeshBuilder mb, System.Func<float, float, float, Vector3> P, float u0, float u1, float o, float yEd, float yp,
                          float tFront, float tf, float tEb, Vector3 n, Vector3 uDir)
        {
            // front fascia + soffit, side fascias + soffits
            mb.Quad(P(u0 - o, yEd - Fascia, tFront), P(u1 + o, yEd - Fascia, tFront), P(u1 + o, yEd, tFront), P(u0 - o, yEd, tFront), "R_Trim", n);
            mb.Quad(P(u0 - o, yp, tFront), P(u1 + o, yp, tFront), P(u1 + o, yp, tf), P(u0 - o, yp, tf), "R_Trim", Vector3.down);
            foreach (int side in new[] { -1, 1 })
            {
                float ue = side < 0 ? u0 - o : u1 + o, uw = side < 0 ? u0 : u1;
                Vector3 cn = side < 0 ? -uDir : uDir;
                mb.Quad(P(ue, yEd - Fascia, tFront), P(ue, yEd - Fascia, tEb), P(ue, yEd, tEb), P(ue, yEd, tFront), "R_Trim", cn);
                mb.Quad(P(ue, yp, tf), P(ue, yp, tEb), P(uw, yp, tEb), P(uw, yp, tf), "R_Trim", Vector3.down);
            }
        }
    }
}
