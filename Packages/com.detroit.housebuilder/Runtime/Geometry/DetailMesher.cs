using System.Collections.Generic;
using UnityEngine;

namespace DetroitHouseBuilder
{
    /// <summary>
    /// Period details of the older Detroit houses, built in facade coordinates (p0, u = viewer-right
    /// along the wall, n = outward): soldier-course brick lintels, Craftsman knee braces, louvered
    /// attic vents, eave returns, the bracketed cornice of a flat-roofed two-flat, and the
    /// weathering decals (dirt washed down from sills, splash-back at grade).
    /// </summary>
    public static class DetailMesher
    {
        // running bond of the brick textures (blender textures/gen_masonry.py): 0.20 m module,
        // 3 courses per module, a 1.20 m tile of 6 bricks x 18 courses; odd courses (counted from
        // the bottom of the tile) start half a brick over
        public const float BrickModule = 0.20f;
        public const float Course = BrickModule / 3f;
        const int TileCourses = 18;
        const int TileBricks = 6;

        /// <summary>
        /// Vertical shift of wall brick UVs that puts a bed joint on `height` (e.g. the top of the
        /// soldier courses over the window heads).
        /// </summary>
        public static float CourseOffsetFor(float height) => Mathf.Repeat(-height, Course);

        // ------------------------------------------------------------------ soldier course

        /// <summary>
        /// A soldier course (bricks stood on end, one module tall) centered on uc, about `span`
        /// wide, sitting on v0. Each brick is its own quad mapped onto one brick of the running-bond
        /// texture turned 90 degrees, so the joints are real brick joints.
        /// </summary>
        public static void SoldierCourse(MeshBuilder mb, Vector3 p0, Vector3 uDir, Vector3 n, float uc, float span, float v0, float proud, DetRandom r,
                                         string slot = "R_Brick")
        {
            int count = Mathf.Max(3, Mathf.RoundToInt(span / Course));
            float w = count * Course;
            float a = uc - w * 0.5f;
            float v1 = v0 + BrickModule;
            Vector3 P(float u, float v, float o) => p0 + uDir * u + Vector3.up * v + n * o;
            for (int i = 0; i < count; i++)
            {
                float s0 = a + i * Course, s1 = s0 + Course;
                int k = r.Range(0, TileCourses);
                int m = r.Range(0, TileBricks);
                float off = k % 2 == 0 ? BrickModule * 0.5f : 0f;
                float uA = m * BrickModule - off, vB = k * Course;
                mb.QuadUV(P(s0, v0, proud), P(s1, v0, proud), P(s1, v1, proud), P(s0, v1, proud),
                          new Vector2(uA, vB + Course), new Vector2(uA, vB), new Vector2(uA + BrickModule, vB), new Vector2(uA + BrickModule, vB + Course),
                          slot, n);
            }
            if (proud <= 0f) return;
            // top, underside and ends: mapped inside one brick so they read as brick color
            Vector2 b0 = new Vector2(0.03f, Course * 0.25f), b1 = new Vector2(0.17f, Course * 0.75f);
            mb.QuadUV(P(a, v1, 0f), P(a + w, v1, 0f), P(a + w, v1, proud), P(a, v1, proud), b0, new Vector2(b1.x, b0.y), b1, new Vector2(b0.x, b1.y), slot, Vector3.up);
            mb.QuadUV(P(a, v0, 0f), P(a + w, v0, 0f), P(a + w, v0, proud), P(a, v0, proud), b0, new Vector2(b1.x, b0.y), b1, new Vector2(b0.x, b1.y), slot, Vector3.down);
            mb.QuadUV(P(a, v0, 0f), P(a, v1, 0f), P(a, v1, proud), P(a, v0, proud), b0, new Vector2(b1.x, b0.y), b1, new Vector2(b0.x, b1.y), slot, -uDir);
            mb.QuadUV(P(a + w, v0, 0f), P(a + w, v1, 0f), P(a + w, v1, proud), P(a + w, v0, proud), b0, new Vector2(b1.x, b0.y), b1, new Vector2(b0.x, b1.y), slot, uDir);
        }

        // ------------------------------------------------------------------ knee brace

        /// <summary>
        /// Craftsman knee brace under an overhang: a post against the wall, an arm out to the barge
        /// board and a diagonal strut, in the vertical plane through `top` (underside of the
        /// overhang at the wall face). n = outward (horizontal), reach = arm length.
        /// </summary>
        public static void KneeBrace(MeshBuilder mb, Vector3 top, Vector3 n, float reach, float drop, float t, string slot)
        {
            n.y = 0f;
            n.Normalize();
            var rot = Quaternion.LookRotation(n, Vector3.up);
            Vector3 side = rot * Vector3.right;
            const float ah = 0.13f, pd = 0.09f;
            // arm (a little long so it tucks under the barge board) with a bevelled end
            mb.OrientedBox(top + n * (reach * 0.5f) - Vector3.up * (ah * 0.5f), new Vector3(t * 0.5f, ah * 0.5f, reach * 0.5f), rot, slot, true);
            // post
            mb.OrientedBox(top + n * (pd * 0.5f) - Vector3.up * (drop * 0.5f), new Vector3(t * 0.5f, drop * 0.5f, pd * 0.5f), rot, slot, true);
            // diagonal strut
            Vector3 a = top + n * (pd * 0.5f) - Vector3.up * (drop - 0.08f);
            Vector3 b = top + n * (reach - 0.12f) - Vector3.up * (ah * 0.6f);
            Vector3 d = b - a;
            float len = d.magnitude;
            if (len < 0.05f) return;
            var drot = Quaternion.LookRotation(d / len, Vector3.Cross(d / len, side));
            mb.OrientedBox((a + b) * 0.5f, new Vector3(t * 0.42f, 0.04f, len * 0.5f), drot, slot, true);
        }

        // ------------------------------------------------------------------ louvered vent

        /// <summary>
        /// Louvered attic vent: trim frame, sloped slats over a dark backing. tri = a triangle whose
        /// sides follow the roof pitch (base `w` at `sill`, apex `h` above), else a rectangle.
        /// </summary>
        public static void Louver(MeshBuilder mb, Vector3 p0, Vector3 uDir, Vector3 n, float uc, float sill, float w, float h, bool tri, string trim)
        {
            Vector3 P(float u, float v, float o) => p0 + uDir * u + Vector3.up * v + n * o;
            float u0 = uc - w * 0.5f, u1 = uc + w * 0.5f, top = sill + h;
            const float fw = 0.075f, proud = 0.035f;
            float HalfAt(float v) => tri ? w * 0.5f * Mathf.Clamp01(1f - (v - sill) / h) : w * 0.5f;
            // backing
            if (tri) mb.Polygon(new[] { P(u0, sill, 0.004f), P(u1, sill, 0.004f), P(uc, top, 0.004f) }, "M_Interior_Dark", n);
            else mb.Quad(P(u0, sill, 0.004f), P(u1, sill, 0.004f), P(u1, top, 0.004f), P(u0, top, 0.004f), "M_Interior_Dark", n);
            // slats: sloping down and out, both faces (seen from below on the street)
            for (float v = top - 0.05f; v > sill + 0.035f; v -= 0.055f)
            {
                float hw = HalfAt(v) - 0.01f;
                if (hw < 0.04f) continue;
                Vector3 a = P(uc - hw, v, 0.008f), b = P(uc + hw, v, 0.008f), c = P(uc + hw, v - 0.05f, proud - 0.008f), d = P(uc - hw, v - 0.05f, proud - 0.008f);
                mb.Quad(a, b, c, d, trim, n + Vector3.up);
                mb.Quad(a, d, c, b, trim, -n - Vector3.up);
            }
            // frame
            WallMesher.Panel(mb, p0, uDir, n, u0 - fw, u1 + fw, sill - fw, sill, proud + 0.01f, trim, true);
            if (!tri)
            {
                WallMesher.Panel(mb, p0, uDir, n, u0 - fw, u0, sill, top, proud, trim, true);
                WallMesher.Panel(mb, p0, uDir, n, u1, u1 + fw, sill, top, proud, trim, true);
                WallMesher.Panel(mb, p0, uDir, n, u0 - fw, u1 + fw, top, top + fw, proud, trim, true);
                return;
            }
            // sloped sides of a triangle: inner edge on the vent outline, outer edge fw away
            foreach (var s in new[] { -1f, 1f })
            {
                Vector2 i0 = new Vector2(uc + s * w * 0.5f, sill), i1 = new Vector2(uc, top);
                Vector2 dir = (i1 - i0).normalized;
                Vector2 e = new Vector2(-dir.y, dir.x);
                if (Vector2.Dot(e, new Vector2(s, 1f)) < 0f) e = -e;      // away from the vent
                Vector2 o0 = i0 + e * fw, o1 = i1 + e * fw;
                Vector3 A(Vector2 q, float o) => P(q.x, q.y, o);
                mb.Quad(A(i0, proud), A(i1, proud), A(o1, proud), A(o0, proud), trim, n);
                mb.Quad(A(o0, 0f), A(o1, 0f), A(o1, proud), A(o0, proud), trim, uDir * e.x + Vector3.up * e.y);
                mb.Quad(A(i0, 0f), A(i1, 0f), A(i1, proud), A(i0, proud), trim, -(uDir * e.x + Vector3.up * e.y));
            }
        }

        // ------------------------------------------------------------------ bracket (console)

        /// <summary>
        /// Scrolled console under a projecting cornice: side profile (out, down) extruded `t` wide
        /// along u, its top at `top` against the wall. depthTop = projection at the top.
        /// </summary>
        public static void Console(MeshBuilder mb, Vector3 p0, Vector3 uDir, Vector3 n, float uc, float top, float depthTop, float height, float t, string slot)
        {
            var prof = new List<Vector2>
            {
                new Vector2(0f, 0f), new Vector2(depthTop, 0f), new Vector2(depthTop, -0.07f),
                new Vector2(depthTop * 0.55f, -height * 0.45f), new Vector2(0.11f, -height * 0.8f), new Vector2(0.09f, -height), new Vector2(0f, -height),
            };
            Prism(mb, p0, uDir, n, uc - t * 0.5f, uc + t * 0.5f, top, prof, slot);
        }

        /// <summary>
        /// Prism from a convex side profile (x = out from the wall, y = up from `v`) extruded along u
        /// between u0 and u1 in the facade frame. The face against the wall (x = 0) is omitted.
        /// </summary>
        public static void Prism(MeshBuilder mb, Vector3 p0, Vector3 uDir, Vector3 n, float u0, float u1, float v, List<Vector2> prof, string slot)
        {
            Vector3 P(float u, Vector2 q) => p0 + uDir * u + n * q.x + Vector3.up * (v + q.y);
            var a = new List<Vector3>();
            var b = new List<Vector3>();
            foreach (var q in prof) { a.Add(P(u0, q)); b.Add(P(u1, q)); }
            mb.Polygon(a, slot, -uDir);
            mb.Polygon(b, slot, uDir);
            for (int i = 0; i < prof.Count; i++)
            {
                int j = (i + 1) % prof.Count;
                Vector2 e = prof[j] - prof[i];
                if (prof[i].x < 1e-4f && prof[j].x < 1e-4f) continue;     // against the wall
                Vector2 on = new Vector2(-e.y, e.x);                          // outward for a clockwise (out, up) profile
                Vector3 facing = n * on.x + Vector3.up * on.y;
                mb.Quad(a[i], a[j], b[j], b[i], slot, facing);
            }
        }

        // ------------------------------------------------------------------ weathering decals

        /// <summary>Dirt washed down from a sill: top at vTop, across u0..u1, `len` long; patch 0..3 of the streak texture.</summary>
        public static void Streak(MeshBuilder mb, Vector3 p0, Vector3 uDir, Vector3 n, float u0, float u1, float vTop, float len, int patch, float offset, bool light = false)
        {
            Vector3 P(float u, float v) => p0 + uDir * u + Vector3.up * v + n * offset;
            float a = (patch & 3) * 0.25f + 0.004f, b = a + 0.242f;
            mb.QuadUV(P(u0, vTop - len), P(u1, vTop - len), P(u1, vTop), P(u0, vTop),
                      new Vector2(a, 0f), new Vector2(b, 0f), new Vector2(b, 1f), new Vector2(a, 1f), light ? "M_Grime_StreaksLight" : "M_Grime_Streaks", n);
        }

        /// <summary>Splash-back band from v0 (grade) to v1 across u0..u1 (the texture repeats every 4 band heights).</summary>
        public static void Splash(MeshBuilder mb, Vector3 p0, Vector3 uDir, Vector3 n, float u0, float u1, float v0, float v1, float uOffset, float offset, bool light = false)
        {
            if (u1 - u0 < 0.05f) return;
            Vector3 P(float u, float v) => p0 + uDir * u + Vector3.up * v + n * offset;
            float s = 1f / (4f * Mathf.Max(0.1f, v1 - v0));
            mb.QuadUV(P(u0, v0), P(u1, v0), P(u1, v1), P(u0, v1),
                      new Vector2((uOffset + u0) * s, 0f), new Vector2((uOffset + u1) * s, 0f), new Vector2((uOffset + u1) * s, 1f), new Vector2((uOffset + u0) * s, 1f),
                      light ? "M_Grime_SplashLight" : "M_Grime_Splash", n);
        }
    }
}
