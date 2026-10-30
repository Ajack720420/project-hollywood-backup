#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectHollywood.Editor.WhiteParty
{
    /// <summary>Editor-only, metre-scale prop modelling. Smooth tubes, turned profiles and softened edges,
    /// collected by material rather than creating a GameObject for each small detail.</summary>
    public sealed class PropMesh
    {
        readonly List<Vector3> vertices = new List<Vector3>();
        readonly List<Vector3> normals = new List<Vector3>();
        readonly List<Vector2> uvs = new List<Vector2>();
        readonly List<int> triangles = new List<int>();
        public bool Empty => triangles.Count == 0;

        /// <summary>A softly scalloped snowbank with analytic smooth normals and a low skirt buried in the ground.</summary>
        public void Drift(Vector3 centre, Vector3 radii, int seed, int rings = 12, int sides = 28)
        {
            int start = vertices.Count;
            for (int r = 0; r <= rings; r++)
            {
                float phi = r / (float)rings * Mathf.PI;
                for (int s = 0; s <= sides; s++)
                {
                    float a = s / (float)sides * Mathf.PI * 2;
                    float wobble = 1 + .035f * Mathf.Sin(a * 3 + seed) * Mathf.Sin(phi) + .02f * Mathf.Cos(a * 5 - seed * .7f) * Mathf.Sin(phi);
                    var unit = new Vector3(Mathf.Sin(phi) * Mathf.Cos(a), Mathf.Cos(phi), Mathf.Sin(phi) * Mathf.Sin(a));
                    Vector3 p = Vector3.Scale(unit, radii); p.x *= wobble; p.z *= wobble;
                    var normal = Vector3.Scale(unit, new Vector3(1 / Mathf.Max(.01f, radii.x), 1 / Mathf.Max(.01f, radii.y), 1 / Mathf.Max(.01f, radii.z))).normalized;
                    Vertex(centre + p, normal, new Vector2((centre.x + p.x) * .7f, (centre.z + p.z) * .7f));
                }
            }
            for (int r = 0; r < rings; r++) for (int s = 0; s < sides; s++)
            {
                int a = start + r * (sides + 1) + s, b = a + sides + 1;
                if (r > 0) triangles.AddRange(new[] { a, a + 1, b });
                if (r < rings - 1) triangles.AddRange(new[] { a + 1, b + 1, b });
            }
        }

        /// <summary>Reuse an authored model submesh in the same persisted material batch as procedural details.</summary>
        public void Append(Mesh mesh, int submesh, Matrix4x4 transform)
        {
            int start = vertices.Count; var v = mesh.vertices; var n = mesh.normals; var uv = mesh.uv;
            var normalTransform = transform.inverse.transpose;
            for (int i = 0; i < v.Length; i++)
                Vertex(transform.MultiplyPoint3x4(v[i]), n.Length == v.Length ? normalTransform.MultiplyVector(n[i]).normalized : Vector3.up,
                    uv.Length == v.Length ? uv[i] : Vector2.zero);
            foreach (int i in mesh.GetTriangles(submesh)) triangles.Add(start + i);
        }

        int Vertex(Vector3 p, Vector3 n, Vector2 uv)
        {
            int i = vertices.Count; vertices.Add(p); normals.Add(n); uvs.Add(uv); return i;
        }

        public void Triangle(Vector3 a, Vector3 b, Vector3 c, bool doubleSided = false)
        {
            Vector3 n = FaceNormal(a, b, c);
            int start = Vertex(a, n, Vector2.zero);
            Vertex(b, n, Vector2.right); Vertex(c, n, Vector2.up);
            triangles.AddRange(new[] { start, start + 1, start + 2 });
            if (!doubleSided) return;
            start = Vertex(a, -n, Vector2.zero);
            Vertex(c, -n, Vector2.up); Vertex(b, -n, Vector2.right);
            triangles.AddRange(new[] { start, start + 1, start + 2 });
        }

        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            Vector3 normal = FaceNormal(a, b, c);
            int start = Vertex(a, normal, new Vector2(0, 0));
            Vertex(b, normal, new Vector2(1, 0)); Vertex(c, normal, new Vector2(1, 1)); Vertex(d, normal, new Vector2(0, 1));
            triangles.AddRange(new[] { start, start + 1, start + 2, start, start + 2, start + 3 });
        }

        // Vector3.normalized returns zero for cross products below 1e-5. Millimetre-scale lettering and leaf faces
        // legitimately fall below that area, and zero normals can produce non-finite lighting and bloom fireflies.
        static Vector3 FaceNormal(Vector3 a, Vector3 b, Vector3 c)
        {
            var cross = Vector3.Cross(b - a, c - a);
            float lengthSquared = cross.sqrMagnitude;
            return lengthSquared > 1e-30f ? cross / Mathf.Sqrt(lengthSquared) : Vector3.up;
        }

        public void Tube(IList<Vector3> path, IList<float> radii, int sides = 8, bool caps = true)
        {
            if (path.Count < 2) return;
            int start = vertices.Count;
            Vector3 previousU = Vector3.zero; float distance = 0;
            for (int j = 0; j < path.Count; j++)
            {
                Vector3 tangent = (path[Mathf.Min(j + 1, path.Count - 1)] - path[Mathf.Max(0, j - 1)]).normalized;
                Vector3 u = j == 0
                    ? Vector3.Cross(tangent, Mathf.Abs(tangent.y) < .9f ? Vector3.up : Vector3.forward).normalized
                    : Vector3.ProjectOnPlane(previousU, tangent).normalized;
                if (u.sqrMagnitude < .5f) u = Vector3.Cross(tangent, Vector3.right).normalized;
                Vector3 w = Vector3.Cross(tangent, u).normalized; previousU = u;
                if (j > 0) distance += Vector3.Distance(path[j - 1], path[j]);
                float slope = (radii[Mathf.Min(j + 1, radii.Count - 1)] - radii[Mathf.Max(j - 1, 0)]) /
                    Mathf.Max(.0001f, Vector3.Distance(path[Mathf.Min(j + 1, path.Count - 1)], path[Mathf.Max(j - 1, 0)]));
                for (int i = 0; i <= sides; i++)
                {
                    float a = i * Mathf.PI * 2 / sides;
                    Vector3 radial = u * Mathf.Cos(a) + w * Mathf.Sin(a);
                    Vertex(path[j] + radial * radii[j], (radial - tangent * slope).normalized,
                        new Vector2(i / (float)sides, distance));
                }
            }
            for (int j = 0; j < path.Count - 1; j++)
                for (int i = 0; i < sides; i++)
                {
                    int a = start + j * (sides + 1) + i, b = a + sides + 1;
                    triangles.AddRange(new[] { a, a + 1, b, a + 1, b + 1, b });
                }
            if (!caps) return;
            for (int end = 0; end < 2; end++)
            {
                int j = end == 0 ? 0 : path.Count - 1;
                Vector3 normal = end == 0 ? (path[0] - path[1]).normalized : (path[j] - path[j - 1]).normalized;
                int c = Vertex(path[j], normal, new Vector2(.5f, .5f));
                int ring = vertices.Count;
                for (int i = 0; i <= sides; i++)
                    Vertex(vertices[start + j * (sides + 1) + i], normal,
                        new Vector2(Mathf.Cos(i * Mathf.PI * 2 / sides), Mathf.Sin(i * Mathf.PI * 2 / sides)) * .5f + Vector2.one * .5f);
                for (int i = 0; i < sides; i++)
                    if (end == 0) triangles.AddRange(new[] { c, ring + i + 1, ring + i });
                    else triangles.AddRange(new[] { c, ring + i, ring + i + 1 });
            }
        }

        public void Rod(Vector3 a, Vector3 b, float radius, float tipRadius = -1, int sides = 8)
            => Tube(new[] { a, b }, new[] { radius, tipRadius < 0 ? radius : tipRadius }, sides);

        // Profile points are radius, height. Profiles can return down their inside to model open bowls and rings.
        public void Lathe(Vector3 origin, Vector2[] profile, int sides = 24, Quaternion? rotation = null)
        {
            Quaternion q = rotation ?? Quaternion.identity;
            int start = vertices.Count;
            for (int j = 0; j < profile.Length; j++)
            {
                Vector2 delta = profile[Mathf.Min(j + 1, profile.Length - 1)] - profile[Mathf.Max(0, j - 1)];
                Vector2 normal = new Vector2(delta.y, -delta.x).normalized;
                for (int i = 0; i <= sides; i++)
                {
                    float a = i * Mathf.PI * 2 / sides;
                    Vector3 radial = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                    Vertex(origin + q * (radial * profile[j].x + Vector3.up * profile[j].y),
                        q * (radial * normal.x + Vector3.up * normal.y),
                        new Vector2(i / (float)sides, profile[j].y));
                }
            }
            for (int j = 0; j < profile.Length - 1; j++)
                for (int i = 0; i < sides; i++)
                {
                    int a = start + j * (sides + 1) + i, b = a + sides + 1;
                    triangles.AddRange(new[] { a, b, a + 1, a + 1, b, b + 1 });
                }
        }

        public void Ring(Vector3 centre, Vector3 normal, float radius, float thickness, int sides = 24, int cross = 6)
        {
            var points = new List<Vector3>(); var radii = new List<float>();
            Quaternion q = Quaternion.FromToRotation(Vector3.up, normal);
            for (int i = 0; i <= sides; i++)
            {
                float a = i * Mathf.PI * 2 / sides;
                points.Add(centre + q * new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * radius); radii.Add(thickness);
            }
            Tube(points, radii, cross, false);
        }

        public void Ellipsoid(Vector3 centre, Vector3 size, int rings = 8, int sides = 14, Quaternion? rotation = null)
        {
            Quaternion q = rotation ?? Quaternion.identity; int start = vertices.Count;
            for (int r = 0; r <= rings; r++)
                for (int s = 0; s <= sides; s++)
                {
                    float p = r * Mathf.PI / rings, a = s * Mathf.PI * 2 / sides;
                    Vector3 d = new Vector3(Mathf.Sin(p) * Mathf.Cos(a), Mathf.Cos(p), Mathf.Sin(p) * Mathf.Sin(a));
                    Vector3 n = new Vector3(d.x / size.x, d.y / size.y, d.z / size.z).normalized;
                    Vertex(centre + q * Vector3.Scale(d, size), q * n, new Vector2(s / (float)sides, r / (float)rings));
                }
            for (int r = 0; r < rings; r++)
                for (int s = 0; s < sides; s++)
                {
                    int a = start + r * (sides + 1) + s, b = a + sides + 1;
                    triangles.AddRange(new[] { a, a + 1, b, b, a + 1, b + 1 });
                }
        }

        public void SoftBox(Vector3 centre, Vector3 size, float bevel = .025f, Quaternion? rotation = null)
        {
            Quaternion q = rotation ?? Quaternion.identity;
            Vector3 h = size * .5f;
            // Subpixel buttons and trim need six flat faces, not the tessellation of a hero cabinet.
            bool simple = Mathf.Max(size.x, Mathf.Max(size.y, size.z)) < .16f || bevel < .008f;
            float radius = simple ? 0 : Mathf.Min(bevel, Mathf.Min(h.x, Mathf.Min(h.y, h.z)) * .95f);
            Vector3 inner = h - Vector3.one * radius;
            float[] Samples(float half) => simple ? new[] { -half, half } : new[] { -half, -half + radius, half - radius, half };
            for (int axis = 0; axis < 3; axis++)
                foreach (int sign in new[] { -1, 1 })
                {
                    int u = (axis + 1) % 3, w = (axis + 2) % 3, start = vertices.Count;
                    var us = Samples(h[u]); var ws = Samples(h[w]);
                    for (int j = 0; j < ws.Length; j++) for (int i = 0; i < us.Length; i++)
                    {
                        Vector3 p = Vector3.zero; p[axis] = h[axis] * sign; p[u] = us[i]; p[w] = ws[j];
                        Vector3 core = new Vector3(Mathf.Clamp(p.x, -inner.x, inner.x), Mathf.Clamp(p.y, -inner.y, inner.y), Mathf.Clamp(p.z, -inner.z, inner.z));
                        Vector3 n = (p - core).normalized;
                        if (simple) n[axis] = sign;
                        else p = core + n * radius;
                        Vertex(centre + q * p, q * n, new Vector2(us[i], ws[j]));
                    }
                    for (int j = 0; j < ws.Length - 1; j++) for (int i = 0; i < us.Length - 1; i++)
                    {
                        int a = start + j * us.Length + i, b = a + us.Length;
                        if (sign > 0) triangles.AddRange(new[] { a, a + 1, b, b, a + 1, b + 1 });
                        else triangles.AddRange(new[] { a, b, a + 1, b, b + 1, a + 1 });
                    }
                }
        }

        public void Star(Vector3 centre, float radius, float thickness)
        {
            for (int i = 0; i < 10; i++)
            {
                Vector3 Point(int k)
                {
                    float a = k * Mathf.PI / 5 + Mathf.PI * .5f;
                    float r = k % 2 == 0 ? radius : radius * .43f;
                    return centre + new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, 0);
                }
                Vector3 a = Point(i), b = Point((i + 1) % 10);
                Triangle(centre + Vector3.back * thickness, b, a);
                Triangle(centre + Vector3.forward * thickness, a, b);
            }
        }

        public Mesh ToMesh(string name)
        {
            var mesh = new Mesh { name = name, indexFormat = vertices.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(vertices); mesh.SetNormals(normals); mesh.SetUVs(0, uvs); mesh.SetTriangles(triangles, 0);
            mesh.RecalculateTangents(); mesh.RecalculateBounds(); return mesh;
        }
    }
}
#endif
