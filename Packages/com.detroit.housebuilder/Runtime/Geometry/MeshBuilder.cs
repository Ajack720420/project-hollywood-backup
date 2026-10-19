using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DetroitHouseBuilder
{
    /// <summary>
    /// Accumulates flat-shaded geometry into named submeshes (material slot names such as R_Brick).
    /// UV0 is metric (1 unit = 1 m) using the same tangent projection as the Blender kit:
    /// u = viewer-right along the face, v = up the face / up the slope.
    /// </summary>
    public class MeshBuilder
    {
        readonly List<Vector3> _v = new List<Vector3>();
        readonly List<Vector3> _n = new List<Vector3>();
        readonly List<Vector2> _uv = new List<Vector2>();
        readonly List<string> _slots = new List<string>();
        readonly List<List<int>> _tris = new List<List<int>>();

        public IReadOnlyList<string> Slots => _slots;
        public int VertexCount => _v.Count;
        public bool IsEmpty => _v.Count == 0;

        int Slot(string name)
        {
            int i = _slots.IndexOf(name);
            if (i >= 0) return i;
            _slots.Add(name);
            _tris.Add(new List<int>());
            return _slots.Count - 1;
        }

        public static void TangentFrame(Vector3 n, out Vector3 t, out Vector3 b)
        {
            t = Vector3.Cross(n, Vector3.up);
            if (t.sqrMagnitude < 1e-6f) t = Vector3.right;
            t.Normalize();
            b = Vector3.Cross(t, n).normalized;
        }

        public static Vector3 Normal(Vector3 a, Vector3 b, Vector3 c) => Vector3.Cross(b - a, c - a).normalized;

        /// <summary>Planar polygon (convex, in order) facing `facing`; UVs by metric projection.</summary>
        public void Polygon(IList<Vector3> pts, string slot, Vector3 facing, Vector2 uvOffset = default)
        {
            if (pts.Count < 3) return;
            Vector3 n = PolyNormal(pts);
            bool flip = Vector3.Dot(n, facing) < 0f;
            if (flip) n = -n;
            TangentFrame(n, out var t, out var bt);
            int s = Slot(slot);
            int start = _v.Count;
            for (int i = 0; i < pts.Count; i++)
            {
                var p = pts[flip ? pts.Count - 1 - i : i];
                _v.Add(p);
                _n.Add(n);
                _uv.Add(new Vector2(Vector3.Dot(p, t), Vector3.Dot(p, bt)) + uvOffset);
            }
            var tri = _tris[s];
            for (int i = 1; i + 1 < pts.Count; i++)
            {
                tri.Add(start);
                tri.Add(start + i);
                tri.Add(start + i + 1);
            }
        }

        /// <summary>Quad with explicit UVs (for continuous wall coursing etc.).</summary>
        public void QuadUV(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud, string slot, Vector3 facing)
        {
            Vector3 n = Normal(a, b, c);
            if (Vector3.Dot(n, facing) < 0f)
            {
                (b, d) = (d, b);
                (ub, ud) = (ud, ub);
                n = -n;
            }
            int s = Slot(slot);
            int start = _v.Count;
            _v.Add(a); _v.Add(b); _v.Add(c); _v.Add(d);
            _n.Add(n); _n.Add(n); _n.Add(n); _n.Add(n);
            _uv.Add(ua); _uv.Add(ub); _uv.Add(uc); _uv.Add(ud);
            var tri = _tris[s];
            tri.Add(start); tri.Add(start + 1); tri.Add(start + 2);
            tri.Add(start); tri.Add(start + 2); tri.Add(start + 3);
        }

        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, string slot, Vector3 facing, Vector2 uvOffset = default) =>
            Polygon(new[] { a, b, c, d }, slot, facing, uvOffset);

        public void Triangle(Vector3 a, Vector3 b, Vector3 c, string slot, Vector3 facing) => Polygon(new[] { a, b, c }, slot, facing);

        /// <summary>Axis-aligned box (optionally without some faces).</summary>
        public void Box(Vector3 min, Vector3 max, string slot, bool bottom = false, bool top = true)
        {
            Vector3 a = min, b = max;
            var c = new[]
            {
                new Vector3(a.x, a.y, a.z), new Vector3(b.x, a.y, a.z), new Vector3(b.x, a.y, b.z), new Vector3(a.x, a.y, b.z),
                new Vector3(a.x, b.y, a.z), new Vector3(b.x, b.y, a.z), new Vector3(b.x, b.y, b.z), new Vector3(a.x, b.y, b.z),
            };
            Quad(c[0], c[1], c[5], c[4], slot, Vector3.back);
            Quad(c[1], c[2], c[6], c[5], slot, Vector3.right);
            Quad(c[2], c[3], c[7], c[6], slot, Vector3.forward);
            Quad(c[3], c[0], c[4], c[7], slot, Vector3.left);
            if (top) Quad(c[4], c[5], c[6], c[7], slot, Vector3.up);
            if (bottom) Quad(c[0], c[1], c[2], c[3], slot, Vector3.down);
        }

        /// <summary>
        /// Axis-aligned box with every edge chamfered by `b` (clamped to two thirds of the thinnest
        /// half-size): real millwork and stone never have razor edges; the chamfers catch light and
        /// read as craftsmanship up close.
        /// </summary>
        public void BevelBox(Vector3 min, Vector3 max, float b, string slot, bool bottom = false, bool top = true) =>
            BevelBlock(Vector3.zero, Vector3.right, Vector3.up, Vector3.forward, min, max, b, slot, true, bottom, top);

        /// <summary>
        /// Chamfered block in a local frame (origin + ax/ay/az, bounds lo..hi in that frame): 6 inset
        /// faces, 12 edge strips and 8 corner triangles. `back` / `bottom` / `top` drop the -z / -y / +y
        /// faces (a panel against a wall, a block standing on something).
        /// </summary>
        public void BevelBlock(Vector3 origin, Vector3 ax, Vector3 ay, Vector3 az, Vector3 lo, Vector3 hi, float b, string slot,
                               bool back = true, bool bottom = true, bool top = true)
        {
            Vector3 c = (lo + hi) * 0.5f, h = (hi - lo) * 0.5f;
            b = Mathf.Min(b, Mathf.Min(h.x, Mathf.Min(h.y, h.z)) * 0.66f);
            Vector3 W(Vector3 l) => origin + ax * l.x + ay * l.y + az * l.z;
            Vector3 N(float x, float y, float z) => ax * x + ay * y + az * z;
            int[] s = { -1, 1 };
            if (b <= 1e-4f)
            {
                Vector3 P(int sx, int sy, int sz) => W(c + new Vector3(sx * h.x, sy * h.y, sz * h.z));
                foreach (int sx in s) Quad(P(sx, -1, -1), P(sx, 1, -1), P(sx, 1, 1), P(sx, -1, 1), slot, N(sx, 0, 0));
                if (bottom) Quad(P(-1, -1, -1), P(1, -1, -1), P(1, -1, 1), P(-1, -1, 1), slot, N(0, -1, 0));
                if (top) Quad(P(-1, 1, -1), P(1, 1, -1), P(1, 1, 1), P(-1, 1, 1), slot, N(0, 1, 0));
                if (back) Quad(P(-1, -1, -1), P(1, -1, -1), P(1, 1, -1), P(-1, 1, -1), slot, N(0, 0, -1));
                Quad(P(-1, -1, 1), P(1, -1, 1), P(1, 1, 1), P(-1, 1, 1), slot, N(0, 0, 1));
                return;
            }
            // a corner pulled in along the two axes other than `face`'s: one vertex per adjacent face
            Vector3 V(int sx, int sy, int sz, int face) =>
                W(c + new Vector3(sx * (face == 0 ? h.x : h.x - b), sy * (face == 1 ? h.y : h.y - b), sz * (face == 2 ? h.z : h.z - b)));
            foreach (int sx in s) Quad(V(sx, -1, -1, 0), V(sx, 1, -1, 0), V(sx, 1, 1, 0), V(sx, -1, 1, 0), slot, N(sx, 0, 0));
            if (bottom) Quad(V(-1, -1, -1, 1), V(1, -1, -1, 1), V(1, -1, 1, 1), V(-1, -1, 1, 1), slot, N(0, -1, 0));
            if (top) Quad(V(-1, 1, -1, 1), V(1, 1, -1, 1), V(1, 1, 1, 1), V(-1, 1, 1, 1), slot, N(0, 1, 0));
            if (back) Quad(V(-1, -1, -1, 2), V(1, -1, -1, 2), V(1, 1, -1, 2), V(-1, 1, -1, 2), slot, N(0, 0, -1));
            Quad(V(-1, -1, 1, 2), V(1, -1, 1, 2), V(1, 1, 1, 2), V(-1, 1, 1, 2), slot, N(0, 0, 1));
            foreach (int sy in s)
                foreach (int sz in s)
                    Quad(V(-1, sy, sz, 1), V(1, sy, sz, 1), V(1, sy, sz, 2), V(-1, sy, sz, 2), slot, N(0, sy, sz));
            foreach (int sx in s)
                foreach (int sz in s)
                    Quad(V(sx, -1, sz, 0), V(sx, 1, sz, 0), V(sx, 1, sz, 2), V(sx, -1, sz, 2), slot, N(sx, 0, sz));
            foreach (int sx in s)
                foreach (int sy in s)
                    Quad(V(sx, sy, -1, 0), V(sx, sy, 1, 0), V(sx, sy, 1, 1), V(sx, sy, -1, 1), slot, N(sx, sy, 0));
            foreach (int sx in s)
                foreach (int sy in s)
                    foreach (int sz in s)
                        Triangle(V(sx, sy, sz, 0), V(sx, sy, sz, 1), V(sx, sy, sz, 2), slot, N(sx, sy, sz));
        }

        /// <summary>Oriented box: center, half extents, rotation.</summary>
        public void OrientedBox(Vector3 center, Vector3 half, Quaternion rot, string slot, bool bottom = false)
        {
            Vector3 P(float x, float y, float z) => center + rot * new Vector3(x * half.x, y * half.y, z * half.z);
            var c = new[] { P(-1, -1, -1), P(1, -1, -1), P(1, -1, 1), P(-1, -1, 1), P(-1, 1, -1), P(1, 1, -1), P(1, 1, 1), P(-1, 1, 1) };
            Quad(c[0], c[1], c[5], c[4], slot, rot * Vector3.back);
            Quad(c[1], c[2], c[6], c[5], slot, rot * Vector3.right);
            Quad(c[2], c[3], c[7], c[6], slot, rot * Vector3.forward);
            Quad(c[3], c[0], c[4], c[7], slot, rot * Vector3.left);
            Quad(c[4], c[5], c[6], c[7], slot, rot * Vector3.up);
            if (bottom) Quad(c[0], c[1], c[2], c[3], slot, rot * Vector3.down);
        }

        /// <summary>Quad with explicit per-vertex normals (smooth-shaded columns); a..d counter-clockwise from outside.</summary>
        public void QuadSmooth(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud,
                               Vector3 na, Vector3 nb, Vector3 nc, Vector3 nd, string slot)
        {
            Vector3 face = Normal(a, b, c);
            if (Vector3.Dot(face, na + nb + nc + nd) < 0f)
            {
                (b, d) = (d, b);
                (ub, ud) = (ud, ub);
                (nb, nd) = (nd, nb);
            }
            int s = Slot(slot);
            int start = _v.Count;
            _v.Add(a); _v.Add(b); _v.Add(c); _v.Add(d);
            _n.Add(na); _n.Add(nb); _n.Add(nc); _n.Add(nd);
            _uv.Add(ua); _uv.Add(ub); _uv.Add(uc); _uv.Add(ud);
            var tri = _tris[s];
            tri.Add(start); tri.Add(start + 1); tri.Add(start + 2);
            tri.Add(start); tri.Add(start + 2); tri.Add(start + 3);
        }

        /// <summary>Axis-aligned square frustum (tapered Craftsman column): bottom center, half sizes, height.</summary>
        public void Frustum(Vector3 bottomCenter, float halfBottom, float halfTop, float height, string slot, bool top = true)
        {
            Vector3 t = bottomCenter + Vector3.up * height;
            Vector3 B(float x, float z) => bottomCenter + new Vector3(x * halfBottom, 0f, z * halfBottom);
            Vector3 T(float x, float z) => t + new Vector3(x * halfTop, 0f, z * halfTop);
            Quad(B(-1, -1), B(1, -1), T(1, -1), T(-1, -1), slot, Vector3.back);
            Quad(B(1, -1), B(1, 1), T(1, 1), T(1, -1), slot, Vector3.right);
            Quad(B(1, 1), B(-1, 1), T(-1, 1), T(1, 1), slot, Vector3.forward);
            Quad(B(-1, 1), B(-1, -1), T(-1, -1), T(-1, 1), slot, Vector3.left);
            if (top) Quad(T(-1, -1), T(1, -1), T(1, 1), T(-1, 1), slot, Vector3.up);
        }

        /// <summary>Smooth-shaded (tapered) cylinder, e.g. a Tuscan porch column.</summary>
        public void Cylinder(Vector3 bottomCenter, float rBottom, float rTop, float height, int segs, string slot, bool top = true)
        {
            Vector3 up = Vector3.up * height;
            float slope = (rBottom - rTop) / Mathf.Max(1e-4f, height);
            for (int i = 0; i < segs; i++)
            {
                float a0 = 2f * Mathf.PI * i / segs, a1 = 2f * Mathf.PI * (i + 1) / segs;
                var d0 = new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0));
                var d1 = new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1));
                Vector3 n0 = (d0 + Vector3.up * slope).normalized, n1 = (d1 + Vector3.up * slope).normalized;
                float u0 = rBottom * a0, u1 = rBottom * a1;
                QuadSmooth(bottomCenter + d0 * rBottom, bottomCenter + up + d0 * rTop, bottomCenter + up + d1 * rTop, bottomCenter + d1 * rBottom,
                           new Vector2(u0, 0f), new Vector2(u0, height), new Vector2(u1, height), new Vector2(u1, 0f), n0, n0, n1, n1, slot);
            }
            if (!top) return;
            var cap = new List<Vector3>();
            for (int i = segs - 1; i >= 0; i--)
            {
                float a = 2f * Mathf.PI * i / segs;
                cap.Add(bottomCenter + up + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * rTop);
            }
            Polygon(cap, slot, Vector3.up);
        }

        /// <summary>
        /// Block over x0..x1 / z0..z1 whose top slopes from y0 (at z0) to y1 (at z1), e.g. a brick cheek
        /// wall beside porch steps. The face at z0 is omitted when it sits against something.
        /// </summary>
        public void SlopedBlock(float x0, float x1, float z0, float z1, float yBottom, float y0, float y1, string slot, bool faceAtZ0 = true)
        {
            Vector3 a = new Vector3(x0, yBottom, z0), b = new Vector3(x1, yBottom, z0), c = new Vector3(x1, yBottom, z1), d = new Vector3(x0, yBottom, z1);
            Vector3 A = new Vector3(x0, y0, z0), B = new Vector3(x1, y0, z0), C = new Vector3(x1, y1, z1), D = new Vector3(x0, y1, z1);
            Vector3 towardZ1 = z1 > z0 ? Vector3.forward : Vector3.back;
            if (faceAtZ0) Quad(a, b, B, A, slot, -towardZ1);
            Quad(c, d, D, C, slot, towardZ1);
            Quad(b, c, C, B, slot, Vector3.right);
            Quad(d, a, A, D, slot, Vector3.left);
            Quad(A, B, C, D, slot, Vector3.up);
        }

        /// <summary>Slab of constant thickness whose bottom slopes from y0 (at z0) to y1 (at z1): stair-cheek caps.</summary>
        public void SlopedSlab(float x0, float x1, float z0, float z1, float y0, float y1, float thickness, string slot)
        {
            Vector3 a = new Vector3(x0, y0, z0), b = new Vector3(x1, y0, z0), c = new Vector3(x1, y1, z1), d = new Vector3(x0, y1, z1);
            Vector3 up = Vector3.up * thickness;
            Vector3 towardZ1 = z1 > z0 ? Vector3.forward : Vector3.back;
            Quad(a + up, b + up, c + up, d + up, slot, Vector3.up);
            Quad(a, b, c, d, slot, Vector3.down);
            Quad(b, c, c + up, b + up, slot, Vector3.right);
            Quad(d, a, a + up, d + up, slot, Vector3.left);
            Quad(a, b, b + up, a + up, slot, -towardZ1);
            Quad(c, d, d + up, c + up, slot, towardZ1);
        }

        static Vector3 PolyNormal(IList<Vector3> pts)
        {
            // Newell's method; equals Cross(b-a, c-a) for the first triangle of a convex polygon,
            // which in Unity is the visible (front) side of a triangle (a, b, c).
            Vector3 n = Vector3.zero;
            for (int i = 0; i < pts.Count; i++)
            {
                Vector3 a = pts[i], b = pts[(i + 1) % pts.Count];
                n.x += (a.y - b.y) * (a.z + b.z);
                n.y += (a.z - b.z) * (a.x + b.x);
                n.z += (a.x - b.x) * (a.y + b.y);
            }
            return n.sqrMagnitude > 1e-12f ? n.normalized : Vector3.up;
        }

        public Mesh ToMesh(string name)
        {
            var m = new Mesh { name = name };
            if (_v.Count > 65000) m.indexFormat = IndexFormat.UInt32;
            m.SetVertices(_v);
            m.SetNormals(_n);
            m.SetUVs(0, _uv);
            m.subMeshCount = _slots.Count;
            for (int i = 0; i < _slots.Count; i++) m.SetTriangles(_tris[i], i, false);
            m.RecalculateBounds();
            m.RecalculateTangents();
            return m;
        }
    }
}
