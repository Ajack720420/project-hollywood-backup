using System.Collections.Generic;
using UnityEngine;

namespace ProjectHollywood.UI
{
    /// <summary>
    /// A small procedural mesh kit for the main-menu club stage (MainMenuStage): bevelled boxes, beams between two points,
    /// lathed solids (bottles, speaker cones, the riser), tubes along a path (neon) and curved label bands. Every piece
    /// added to one builder ends up in a single mesh, so a prop made of many parts is one draw call per material.
    /// Triangles are wound to agree with their normals, so profiles and paths can be written in either direction.
    /// </summary>
    internal sealed class MenuStageMeshes
    {
        private readonly List<Vector3> _v = new List<Vector3>(), _n = new List<Vector3>();
        private readonly List<Vector2> _uv = new List<Vector2>();
        private readonly List<int> _t = new List<int>();

        private int Vert(Vector3 p, Vector3 n, Vector2 uv) { _v.Add(p); _n.Add(n); _uv.Add(uv); return _v.Count - 1; }

        // A triangle, flipped when its winding disagrees with the vertex normals (Unity's front face is Cross(b-a, c-a)).
        private void Tri(int a, int b, int c)
        {
            if (Vector3.Dot(Vector3.Cross(_v[b] - _v[a], _v[c] - _v[a]), _n[a] + _n[b] + _n[c]) < 0) { int s = b; b = c; c = s; }
            _t.Add(a); _t.Add(b); _t.Add(c);
        }

        private void Quad(int a, int b, int c, int d) { Tri(a, b, c); Tri(a, c, d); }

        private void Flat(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal)
        {
            Quad(Vert(a, normal, new Vector2(0, 0)), Vert(b, normal, new Vector2(1, 0)), Vert(c, normal, new Vector2(1, 1)), Vert(d, normal, new Vector2(0, 1)));
        }

        public Mesh ToMesh(string name)
        {
            var mesh = new Mesh { name = name };
            if (_v.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(_v); mesh.SetNormals(_n); mesh.SetUVs(0, _uv); mesh.SetTriangles(_t, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        // ---- Boxes ---------------------------------------------------------------------------------------------------

        /// <summary>A box with chamfered edges (bevel 0 gives a plain box), turned by rotation about its centre.</summary>
        public void Box(Vector3 centre, Quaternion rotation, Vector3 size, float bevel)
        {
            float[] h = { size.x * .5f, size.y * .5f, size.z * .5f };
            float b = Mathf.Min(bevel, Mathf.Min(h[0], Mathf.Min(h[1], h[2])) * .95f);
            Vector3[] e = { Vector3.right, Vector3.up, Vector3.forward };
            Vector3 P(Vector3 local) => centre + rotation * local;
            Vector3 D(Vector3 local) => rotation * local.normalized;

            for (int axis = 0; axis < 3; axis++)
                for (int s = -1; s <= 1; s += 2)
                {
                    int u = (axis + 1) % 3, w = (axis + 2) % 3;
                    Vector3 c = e[axis] * (s * h[axis]);
                    Vector3 du = e[u] * (h[u] - b), dw = e[w] * (h[w] - b);
                    Flat(P(c - du - dw), P(c + du - dw), P(c + du + dw), P(c - du + dw), D(e[axis] * s));
                }
            if (b < 1e-4f) return;
            for (int i = 0; i < 3; i++)
                for (int j = i + 1; j < 3; j++)
                {
                    int k = 3 - i - j;
                    for (int si = -1; si <= 1; si += 2)
                        for (int sj = -1; sj <= 1; sj += 2)
                        {
                            Vector3 ai = e[i] * (si * h[i]), aj = e[j] * (sj * (h[j] - b)), bi = e[i] * (si * (h[i] - b)), bj = e[j] * (sj * h[j]);
                            Vector3 dk = e[k] * (h[k] - b);
                            Flat(P(ai + aj - dk), P(ai + aj + dk), P(bi + bj + dk), P(bi + bj - dk), D(e[i] * si + e[j] * sj));
                        }
                }
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sy = -1; sy <= 1; sy += 2)
                    for (int sz = -1; sz <= 1; sz += 2)
                    {
                        var n = D(new Vector3(sx, sy, sz));
                        int px = Vert(P(new Vector3(sx * h[0], sy * (h[1] - b), sz * (h[2] - b))), n, Vector2.zero);
                        int py = Vert(P(new Vector3(sx * (h[0] - b), sy * h[1], sz * (h[2] - b))), n, Vector2.right);
                        int pz = Vert(P(new Vector3(sx * (h[0] - b), sy * (h[1] - b), sz * h[2])), n, Vector2.up);
                        Tri(px, py, pz);
                    }
        }

        /// <summary>A square-section bar from one point to another (a truss member, a hanging rod).</summary>
        public void Beam(Vector3 from, Vector3 to, float thickness)
        {
            Vector3 d = to - from; float length = d.magnitude;
            if (length < 1e-4f) return;
            Vector3 dir = d / length;
            Box((from + to) * .5f, Quaternion.LookRotation(dir, Mathf.Abs(Vector3.Dot(dir, Vector3.up)) > .95f ? Vector3.forward : Vector3.up),
                new Vector3(thickness, thickness, length), 0f);
        }

        // ---- Solids of revolution ------------------------------------------------------------------------------------

        /// <summary>
        /// Spins a profile (x = radius, y = height) about the Y axis. Walk the profile so the surface you want to see is on
        /// the left of the direction of travel: bottom to top for an outside wall, rim to centre for a front-facing cone.
        /// smooth averages the normals where segments meet; otherwise every segment is shaded flat along the profile.
        /// scale makes the section oval; offset and rotation place the result.
        /// </summary>
        public void Lathe(IList<Vector2> profile, int segments, bool smooth, Vector3 offset, Vector3 scale, Quaternion rotation)
        {
            int count = profile.Count;
            if (count < 2) return;
            var seg = new Vector2[count - 1];
            for (int i = 0; i < count - 1; i++)
            {
                Vector2 d = profile[i + 1] - profile[i];
                seg[i] = d.sqrMagnitude < 1e-10f ? (i > 0 ? seg[i - 1] : Vector2.right) : new Vector2(d.y, -d.x).normalized;
            }
            var rows = new List<(Vector2 p, Vector2 n)>();
            var pairs = new List<(int a, int b)>();
            if (smooth)
            {
                for (int i = 0; i < count; i++)
                {
                    Vector2 n = i == 0 ? seg[0] : i == count - 1 ? seg[count - 2] : (seg[i - 1] + seg[i]).normalized;
                    rows.Add((profile[i], n));
                }
                for (int i = 0; i < count - 1; i++) pairs.Add((i, i + 1));
            }
            else
                for (int i = 0; i < count - 1; i++)
                {
                    rows.Add((profile[i], seg[i])); rows.Add((profile[i + 1], seg[i]));
                    pairs.Add((rows.Count - 2, rows.Count - 1));
                }
            var first = new int[rows.Count];
            for (int r = 0; r < rows.Count; r++)
            {
                first[r] = _v.Count;
                for (int s = 0; s <= segments; s++)
                {
                    float a = s / (float)segments * Mathf.PI * 2, c = Mathf.Cos(a), sn = Mathf.Sin(a);
                    Vector3 p = offset + rotation * new Vector3(rows[r].p.x * c * scale.x, rows[r].p.y * scale.y, rows[r].p.x * sn * scale.z);
                    Vector3 n = rotation * new Vector3(rows[r].n.x * c / scale.x, rows[r].n.y / scale.y, rows[r].n.x * sn / scale.z).normalized;
                    Vert(p, n, new Vector2(s / (float)segments, rows[r].p.y));
                }
            }
            foreach (var (a, b) in pairs)
                for (int s = 0; s < segments; s++)
                    Quad(first[a] + s, first[a] + s + 1, first[b] + s + 1, first[b] + s);
        }

        // ---- Tubes and bands -----------------------------------------------------------------------------------------

        /// <summary>A round tube along a path that lies in a plane (neon lettering frames, rings).</summary>
        public void Tube(IList<Vector3> path, bool closed, float radius, int sides, Vector3 planeNormal)
        {
            int count = path.Count;
            if (count < 2) return;
            var ring = new int[count];
            for (int i = 0; i < count; i++)
            {
                Vector3 prev = path[closed ? (i + count - 1) % count : Mathf.Max(0, i - 1)], next = path[closed ? (i + 1) % count : Mathf.Min(count - 1, i + 1)];
                Vector3 side = Vector3.Cross(planeNormal, (next - prev).normalized).normalized;
                ring[i] = _v.Count;
                for (int s = 0; s <= sides; s++)
                {
                    float a = s / (float)sides * Mathf.PI * 2;
                    Vector3 n = Mathf.Cos(a) * planeNormal + Mathf.Sin(a) * side;
                    Vert(path[i] + n * radius, n, new Vector2(s / (float)sides, i / (float)count));
                }
            }
            int last = closed ? count : count - 1;
            for (int i = 0; i < last; i++)
            {
                int a = ring[i], b = ring[(i + 1) % count];
                for (int s = 0; s < sides; s++) Quad(a + s, a + s + 1, b + s + 1, b + s);
            }
        }

        /// <summary>A strip of an oval wall around the Y axis facing +Z (a label wrapped round a bottle).</summary>
        public void Band(float radiusX, float radiusZ, float y0, float y1, float halfAngleDegrees, int segments)
        {
            int bottom = _v.Count;
            for (int s = 0; s <= segments; s++)
            {
                float a = Mathf.Lerp(-halfAngleDegrees, halfAngleDegrees, s / (float)segments) * Mathf.Deg2Rad;
                Vector3 n = new Vector3(Mathf.Sin(a) / radiusX, 0, Mathf.Cos(a) / radiusZ).normalized;
                Vert(new Vector3(radiusX * Mathf.Sin(a), y0, radiusZ * Mathf.Cos(a)), n, new Vector2(s / (float)segments, 0));
                Vert(new Vector3(radiusX * Mathf.Sin(a), y1, radiusZ * Mathf.Cos(a)), n, new Vector2(s / (float)segments, 1));
            }
            for (int s = 0; s < segments; s++) Quad(bottom + s * 2, bottom + s * 2 + 1, bottom + s * 2 + 3, bottom + s * 2 + 2);
        }

        /// <summary>A rectangle with rounded corners in the XY plane (counter-clockwise), as a closed path.</summary>
        public static List<Vector3> RoundedRect(float halfWidth, float halfHeight, float corner, int cornerSteps, float z)
        {
            var path = new List<Vector3>();
            var centres = new[] { new Vector2(halfWidth - corner, halfHeight - corner), new Vector2(-halfWidth + corner, halfHeight - corner),
                                  new Vector2(-halfWidth + corner, -halfHeight + corner), new Vector2(halfWidth - corner, -halfHeight + corner) };
            for (int c = 0; c < 4; c++)
                for (int i = 0; i <= cornerSteps; i++)
                {
                    float a = (c * 90f + i * 90f / cornerSteps) * Mathf.Deg2Rad;
                    path.Add(new Vector3(centres[c].x + Mathf.Cos(a) * corner, centres[c].y + Mathf.Sin(a) * corner, z));
                }
            return path;
        }
    }
}
