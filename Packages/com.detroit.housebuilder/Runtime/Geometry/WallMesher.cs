using System.Collections.Generic;
using UnityEngine;

namespace DetroitHouseBuilder
{
    /// <summary>
    /// Exterior wall faces with rectangular rough openings and reveals. u runs along the wall
    /// (viewer-right from outside) and is offset by the perimeter distance so brick coursing is
    /// continuous around corners; v is height above grade.
    /// </summary>
    public static class WallMesher
    {
        public struct Hole
        {
            public float u0, u1, v0, v1;
            public Hole(float u0, float u1, float v0, float v1) { this.u0 = u0; this.u1 = u1; this.v0 = v0; this.v1 = v1; }
        }

        public static void Facade(MeshBuilder mb, Vector3 p0, Vector3 uDir, Vector3 normal, float length, float v0, float v1,
                                  List<Hole> holes, float reveal, string slot, float uOffset, string revealSlot = null, float outset = 0f, float vOffset = 0f)
        {
            var us = new SortedSet<float> { 0f, length };
            var vs = new SortedSet<float> { v0, v1 };
            var clipped = new List<Hole>();
            foreach (var h in holes)
            {
                float a = Mathf.Clamp(h.u0, 0f, length), b = Mathf.Clamp(h.u1, 0f, length);
                float c = Mathf.Clamp(h.v0, v0, v1), d = Mathf.Clamp(h.v1, v0, v1);
                if (b - a < 1e-4f || d - c < 1e-4f) continue;
                clipped.Add(new Hole(a, b, c, d));
                us.Add(a); us.Add(b); vs.Add(c); vs.Add(d);
            }
            var ul = new List<float>(us);
            var vl = new List<float>(vs);
            Vector3 off = normal * outset;
            Vector3 P(float u, float v) => p0 + uDir * u + Vector3.up * v + off;

            for (int i = 0; i + 1 < ul.Count; i++)
            {
                // merge vertical runs of solid cells into single quads where possible
                int j = 0;
                while (j + 1 < vl.Count)
                {
                    float a = ul[i], b = ul[i + 1];
                    float cu = (a + b) * 0.5f;
                    if (Inside(clipped, cu, (vl[j] + vl[j + 1]) * 0.5f)) { j++; continue; }
                    int k = j + 1;
                    while (k + 1 < vl.Count && !Inside(clipped, cu, (vl[k] + vl[k + 1]) * 0.5f)) k++;
                    float c = vl[j], d = vl[k];
                    mb.QuadUV(P(a, c), P(b, c), P(b, d), P(a, d),
                        new Vector2(uOffset + a, c + vOffset), new Vector2(uOffset + b, c + vOffset), new Vector2(uOffset + b, d + vOffset), new Vector2(uOffset + a, d + vOffset),
                        slot, normal);
                    j = k;
                }
            }
            if (reveal <= 0f) return;
            string rs = revealSlot ?? slot;
            Vector3 inward = -normal * (reveal + outset);
            foreach (var h in clipped)
            {
                Vector3 a0 = P(h.u0, h.v0), b0 = P(h.u1, h.v0), b1 = P(h.u1, h.v1), a1 = P(h.u0, h.v1);
                // left jamb (faces +u), right jamb (faces -u), sill (up), head (down)
                RevealQuad(mb, a0, a0 + inward, a1 + inward, a1, rs, uDir, uOffset + h.u0, true, vOffset);
                RevealQuad(mb, b0, b0 + inward, b1 + inward, b1, rs, -uDir, uOffset + h.u1, true, vOffset);
                RevealQuad(mb, a0, b0, b0 + inward, a0 + inward, rs, Vector3.up, uOffset + h.u0, false, vOffset);
                RevealQuad(mb, a1, b1, b1 + inward, a1 + inward, rs, Vector3.down, uOffset + h.u0, false, vOffset);
            }
        }

        /// <summary>
        /// Gable-end wall in facade coordinates: vertical from vBase to vWall across [uStart, uEnd],
        /// then two rakes meeting at the apex (vApex, centered). Rectangular holes (attic windows)
        /// are cut by splitting the pentagon into horizontal bands at every hole edge; each band
        /// piece is a convex quad whose sides are either a rake or a hole jamb. UVs are metric and
        /// continuous with the facade below (u + uOffset, v).
        /// </summary>
        public static void Gable(MeshBuilder mb, Vector3 p0, Vector3 uDir, Vector3 normal, float uStart, float uEnd,
                                 float vBase, float vWall, float vApex, List<Hole> holes, float reveal, string slot, float uOffset, float vOffset = 0f)
        {
            float apexU = (uStart + uEnd) * 0.5f;
            float rise = Mathf.Max(1e-4f, vApex - vWall);
            float Left(float v) => v <= vWall ? uStart : Mathf.Lerp(uStart, apexU, Mathf.Clamp01((v - vWall) / rise));
            float Right(float v) => v <= vWall ? uEnd : Mathf.Lerp(uEnd, apexU, Mathf.Clamp01((v - vWall) / rise));
            Vector3 P(float u, float v) => p0 + uDir * u + Vector3.up * v;
            Vector2 UV(float u, float v) => new Vector2(uOffset + u, v + vOffset);

            var cut = new List<Hole>();
            var vs = new SortedSet<float> { vBase, vApex };
            if (vWall > vBase && vWall < vApex) vs.Add(vWall);
            if (holes != null)
                foreach (var h in holes)
                {
                    float c = Mathf.Max(h.v0, vBase), d = Mathf.Min(h.v1, vApex - 0.02f);
                    if (d - c < 1e-3f) continue;
                    float a = Mathf.Max(h.u0, Mathf.Max(Left(c), Left(d)) + 0.02f);
                    float b = Mathf.Min(h.u1, Mathf.Min(Right(c), Right(d)) - 0.02f);
                    if (b - a < 1e-3f) continue;
                    cut.Add(new Hole(a, b, c, d));
                    vs.Add(c);
                    vs.Add(d);
                }
            var vl = new List<float>(vs);
            for (int i = 0; i + 1 < vl.Count; i++)
            {
                float va = vl[i], vb = vl[i + 1];
                if (vb - va < 1e-4f) continue;
                var band = new List<Hole>();
                foreach (var h in cut) if (h.v0 <= va + 1e-4f && h.v1 >= vb - 1e-4f) band.Add(h);
                band.Sort((x, y) => x.u0.CompareTo(y.u0));
                float la = Left(va), lb = Left(vb);
                foreach (var h in band)
                {
                    GablePiece(mb, P, UV, la, lb, h.u0, h.u0, va, vb, slot, normal);
                    la = lb = h.u1;
                }
                GablePiece(mb, P, UV, la, lb, Right(va), Right(vb), va, vb, slot, normal);
            }
            if (reveal <= 0f) return;
            Vector3 inward = -normal * reveal;
            foreach (var h in cut)
            {
                Vector3 a0 = P(h.u0, h.v0), b0 = P(h.u1, h.v0), b1 = P(h.u1, h.v1), a1 = P(h.u0, h.v1);
                RevealQuad(mb, a0, a0 + inward, a1 + inward, a1, slot, uDir, uOffset + h.u0, true, vOffset);
                RevealQuad(mb, b0, b0 + inward, b1 + inward, b1, slot, -uDir, uOffset + h.u1, true, vOffset);
                RevealQuad(mb, a0, b0, b0 + inward, a0 + inward, slot, Vector3.up, uOffset + h.u0, false, vOffset);
                RevealQuad(mb, a1, b1, b1 + inward, a1 + inward, slot, Vector3.down, uOffset + h.u0, false, vOffset);
            }
        }

        static void GablePiece(MeshBuilder mb, System.Func<float, float, Vector3> P, System.Func<float, float, Vector2> UV,
                               float l0, float l1, float r0, float r1, float va, float vb, string slot, Vector3 normal)
        {
            if (r0 - l0 < 1e-4f && r1 - l1 < 1e-4f) return;
            mb.QuadUV(P(l0, va), P(r0, va), P(r1, vb), P(l1, vb), UV(l0, va), UV(r0, va), UV(r1, vb), UV(l1, vb), slot, normal);
        }

        /// <summary>Rectangular wall piece [u0,u1] x [v0,v1] with holes (dormer faces, parapets), in facade coordinates.</summary>
        public static void Rect(MeshBuilder mb, Vector3 p0, Vector3 uDir, Vector3 normal, float u0, float u1, float v0, float v1,
                                List<Hole> holes, float reveal, string slot, float uOffset, float vOffset = 0f)
        {
            var local = new List<Hole>();
            if (holes != null) foreach (var h in holes) local.Add(new Hole(h.u0 - u0, h.u1 - u0, h.v0, h.v1));
            Facade(mb, p0 + uDir * u0, uDir, normal, u1 - u0, v0, v1, local, reveal, slot, uOffset + u0, null, 0f, vOffset);
        }

        static void RevealQuad(MeshBuilder mb, Vector3 a, Vector3 b, Vector3 c, Vector3 d, string slot, Vector3 facing, float u, bool jamb, float vOffset = 0f)
        {
            // jambs: u = depth-ish continuation, v = height; head/sill: u along the opening, v = depth
            float dep = Vector3.Distance(a, b);
            float ay = a.y + vOffset;
            if (jamb)
                mb.QuadUV(a, b, c, d, new Vector2(u, ay), new Vector2(u + dep, b.y + vOffset), new Vector2(u + dep, c.y + vOffset), new Vector2(u, d.y + vOffset), slot, facing);
            else
            {
                float len = Vector3.Distance(a, b);
                float dp = Vector3.Distance(b, c);
                mb.QuadUV(a, b, c, d, new Vector2(u, ay), new Vector2(u + len, ay), new Vector2(u + len, ay + dp), new Vector2(u, ay + dp), slot, facing);
            }
        }

        static bool Inside(List<Hole> holes, float u, float v)
        {
            foreach (var h in holes) if (u > h.u0 && u < h.u1 && v > h.v0 && v < h.v1) return true;
            return false;
        }

        /// <summary>
        /// A proud rectangular panel on a wall (limestone accents, trim boards): front, sides, top
        /// (+ underside). `bevel` chamfers its edges like eased millwork / dressed stone.
        /// </summary>
        public static void Panel(MeshBuilder mb, Vector3 p0, Vector3 uDir, Vector3 normal, float u0, float u1, float v0, float v1, float proud, string slot,
                                 bool bottom = false, float bevel = 0f)
        {
            if (bevel > 0f)
            {
                mb.BevelBlock(p0, uDir, Vector3.up, normal, new Vector3(u0, v0, 0f), new Vector3(u1, v1, proud), bevel, slot, false, bottom, true);
                return;
            }
            Vector3 A(float u, float v, float o) => p0 + uDir * u + Vector3.up * v + normal * o;
            mb.Quad(A(u0, v0, proud), A(u1, v0, proud), A(u1, v1, proud), A(u0, v1, proud), slot, normal);
            mb.Quad(A(u0, v1, 0f), A(u1, v1, 0f), A(u1, v1, proud), A(u0, v1, proud), slot, Vector3.up);
            mb.Quad(A(u0, v0, 0f), A(u0, v1, 0f), A(u0, v1, proud), A(u0, v0, proud), slot, -uDir);
            mb.Quad(A(u1, v0, 0f), A(u1, v1, 0f), A(u1, v1, proud), A(u1, v0, proud), slot, uDir);
            if (bottom) mb.Quad(A(u0, v0, 0f), A(u1, v0, 0f), A(u1, v0, proud), A(u0, v0, proud), slot, Vector3.down);
        }
    }
}
