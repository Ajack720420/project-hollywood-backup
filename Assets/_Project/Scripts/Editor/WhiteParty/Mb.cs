#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectHollywood.Editor.WhiteParty
{
    /// <summary>
    /// Collects boxes and cylinders in world space into one mesh, so a whole facade, stair or railing run is one renderer.
    /// UVs are projected from world metres (one texture tile per <see cref="tile"/> metres), oriented the way a viewer facing
    /// each side reads it, so brick and tile run on unbroken across pieces.
    /// </summary>
    public sealed class Mb
    {
        readonly List<Vector3> v = new List<Vector3>();
        readonly List<Vector3> n = new List<Vector3>();
        readonly List<Vector2> uv = new List<Vector2>();
        readonly List<int> t = new List<int>();
        public float tile;

        public Mb(float tile = 2f) { this.tile = tile; }
        public bool Empty => t.Count == 0;
        public int Vertices => v.Count;
        public int Triangles => t.Count / 3;

        public void Box(Vector3 centre, Vector3 size, float yaw = 0f) => Box(centre, size, Quaternion.Euler(0f, yaw, 0f));

        public void Box(Vector3 centre, Vector3 size, Quaternion rotation)
        {
            var h = size * .5f;
            Face(centre, rotation, Vector3.up, Vector3.right, Vector3.forward, h);
            Face(centre, rotation, Vector3.down, Vector3.right, Vector3.back, h);
            Face(centre, rotation, Vector3.forward, Vector3.left, Vector3.up, h);
            Face(centre, rotation, Vector3.back, Vector3.right, Vector3.up, h);
            Face(centre, rotation, Vector3.right, Vector3.forward, Vector3.up, h);
            Face(centre, rotation, Vector3.left, Vector3.back, Vector3.up, h);
        }

        /// <summary>A box between two world points (minimum and maximum corners), unrotated.</summary>
        public void Span(Vector3 min, Vector3 max) => Box((min + max) * .5f, max - min);

        /// <summary>A single upward-facing quad (a decal-like strip on the ground).</summary>
        public void Top(Vector3 centre, Vector2 size, float yaw = 0f)
        {
            var r = Quaternion.Euler(0f, yaw, 0f);
            Face(centre, r, Vector3.up, Vector3.right, Vector3.forward, new Vector3(size.x * .5f, 0f, size.y * .5f), true);
        }

        void Face(Vector3 c, Quaternion r, Vector3 normal, Vector3 u, Vector3 w, Vector3 h, bool flat = false)
        {
            int b = v.Count;
            Vector3 fc = flat ? Vector3.zero : Vector3.Scale(normal, h), hu = Vector3.Scale(u, h), hw = Vector3.Scale(w, h);
            Vector3 wn = r * normal;
            Add(c + r * (fc - hu - hw), wn); Add(c + r * (fc + hu - hw), wn); Add(c + r * (fc + hu + hw), wn); Add(c + r * (fc - hu + hw), wn);
            t.Add(b); t.Add(b + 2); t.Add(b + 1); t.Add(b); t.Add(b + 3); t.Add(b + 2);
        }

        void Add(Vector3 p, Vector3 normal)
        {
            v.Add(p); n.Add(normal);
            var a = new Vector3(Mathf.Abs(normal.x), Mathf.Abs(normal.y), Mathf.Abs(normal.z));
            Vector2 q;
            if (a.y >= a.x && a.y >= a.z) q = new Vector2(p.x, p.z);
            else if (a.x >= a.z) q = new Vector2(p.z * Mathf.Sign(normal.x), p.y);
            else q = new Vector2(-p.x * Mathf.Sign(normal.z), p.y);
            uv.Add(q / tile);
        }

        /// <summary>
        /// A box with every edge chamfered by <paramref name="chamfer"/> (clamped to the thinnest side): stone trim, sills and
        /// cornices catch a line of light along their edges instead of ending in a razor corner. 44 triangles.
        /// </summary>
        public void Bevel(Vector3 centre, Vector3 size, Quaternion rotation, float chamfer)
        {
            var h = size * .5f;
            float c = Mathf.Min(chamfer, Mathf.Min(h.x, Mathf.Min(h.y, h.z)) * .9f);
            if (c < .002f) { Box(centre, size, rotation); return; }
            Vector3 P(float x, float y, float z) => centre + rotation * new Vector3(x, y, z);
            float X = h.x, Y = h.y, Z = h.z, x = X - c, y = Y - c, z = Z - c;
            foreach (int s in new[] { -1, 1 })
            {
                // The six faces, inset by the chamfer.
                Poly(centre, P(s * X, -y, -z), P(s * X, y, -z), P(s * X, y, z), P(s * X, -y, z));
                Poly(centre, P(-x, s * Y, -z), P(x, s * Y, -z), P(x, s * Y, z), P(-x, s * Y, z));
                Poly(centre, P(-x, -y, s * Z), P(x, -y, s * Z), P(x, y, s * Z), P(-x, y, s * Z));
                // The twelve edge strips.
                foreach (int r in new[] { -1, 1 })
                {
                    Poly(centre, P(s * X, r * y, -z), P(s * x, r * Y, -z), P(s * x, r * Y, z), P(s * X, r * y, z));
                    Poly(centre, P(s * X, -y, r * z), P(s * X, y, r * z), P(s * x, y, r * Z), P(s * x, -y, r * Z));
                    Poly(centre, P(-x, s * Y, r * z), P(x, s * Y, r * z), P(x, s * y, r * Z), P(-x, s * y, r * Z));
                    // The eight corners.
                    foreach (int q in new[] { -1, 1 }) Poly(centre, P(s * X, r * y, q * z), P(s * x, r * Y, q * z), P(s * x, r * y, q * Z));
                }
            }
        }

        public void Bevel(Vector3 centre, Vector3 size, float chamfer) => Bevel(centre, size, Quaternion.identity, chamfer);

        /// <summary>
        /// A triangular prism (a pediment, a gable): base <paramref name="width"/> wide on <paramref name="baseCentre"/>, rising
        /// <paramref name="height"/> to the ridge, <paramref name="depth"/> deep along the rotation's forward.
        /// </summary>
        public void Gable(Vector3 baseCentre, float width, float height, float depth, Quaternion rotation)
        {
            Vector3 P(float x, float y, float z) => baseCentre + rotation * new Vector3(x, y, z);
            var mid = baseCentre + rotation * new Vector3(0, height * .33f, 0);
            float w = width * .5f, d = depth * .5f;
            Poly(mid, P(-w, 0, -d), P(w, 0, -d), P(0, height, -d));
            Poly(mid, P(-w, 0, d), P(w, 0, d), P(0, height, d));
            Poly(mid, P(-w, 0, -d), P(0, height, -d), P(0, height, d), P(-w, 0, d));
            Poly(mid, P(w, 0, -d), P(0, height, -d), P(0, height, d), P(w, 0, d));
            Poly(mid, P(-w, 0, -d), P(w, 0, -d), P(w, 0, d), P(-w, 0, d));
        }

        /// <summary>A flat convex polygon facing away from <paramref name="inside"/> (fanned from its first corner).</summary>
        public void Poly(Vector3 inside, params Vector3[] p)
        {
            var normal = Vector3.Cross(p[1] - p[0], p[2] - p[0]);
            if (normal.sqrMagnitude < 1e-12f) return;
            var centroid = Vector3.zero; foreach (var q in p) centroid += q; centroid /= p.Length;
            bool flip = Vector3.Dot(normal, centroid - inside) < 0f;
            normal = (flip ? -normal : normal).normalized;
            int b = v.Count;
            foreach (var q in p) Add(q, normal);
            for (int i = 1; i + 1 < p.Length; i++)
            {
                t.Add(b);
                if (flip) { t.Add(b + i + 1); t.Add(b + i); } else { t.Add(b + i); t.Add(b + i + 1); }
            }
        }

        /// <summary>An upright cylinder (posts, columns, poles) standing on <paramref name="foot"/>.</summary>
        public void Cylinder(Vector3 foot, float radius, float height, int segments = 10, bool caps = true)
        {
            int start = v.Count;
            for (int i = 0; i <= segments; i++)
            {
                float a = i / (float)segments * Mathf.PI * 2f;
                var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                v.Add(foot + dir * radius); n.Add(dir); uv.Add(new Vector2(a * radius / tile, foot.y / tile));
                v.Add(foot + dir * radius + Vector3.up * height); n.Add(dir); uv.Add(new Vector2(a * radius / tile, (foot.y + height) / tile));
            }
            for (int i = 0; i < segments; i++)
            {
                int a0 = start + i * 2, a1 = a0 + 1, b0 = a0 + 2, b1 = a0 + 3;
                t.Add(a0); t.Add(a1); t.Add(b0); t.Add(b0); t.Add(a1); t.Add(b1);
            }
            if (!caps) return;
            int centre = v.Count; v.Add(foot + Vector3.up * height); n.Add(Vector3.up); uv.Add(new Vector2(foot.x, foot.z) / tile);
            int ring = v.Count;
            for (int i = 0; i < segments; i++)
            {
                float a = i / (float)segments * Mathf.PI * 2f;
                var p = foot + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * radius + Vector3.up * height;
                v.Add(p); n.Add(Vector3.up); uv.Add(new Vector2(p.x, p.z) / tile);
            }
            for (int i = 0; i < segments; i++) { t.Add(centre); t.Add(ring + (i + 1) % segments); t.Add(ring + i); }
        }

        /// <summary>A sphere-ish blob (snowballs, globes, shrub tops), squashed by <paramref name="scale"/>.</summary>
        public void Blob(Vector3 centre, Vector3 scale, int rings = 6, int segments = 10)
        {
            int start = v.Count;
            for (int r = 0; r <= rings; r++)
            {
                float phi = r / (float)rings * Mathf.PI;
                for (int s = 0; s <= segments; s++)
                {
                    float th = s / (float)segments * Mathf.PI * 2f;
                    var d = new Vector3(Mathf.Sin(phi) * Mathf.Cos(th), Mathf.Cos(phi), Mathf.Sin(phi) * Mathf.Sin(th));
                    var p = centre + Vector3.Scale(d, scale);
                    v.Add(p); n.Add(Vector3.Scale(d, new Vector3(1f / scale.x, 1f / scale.y, 1f / scale.z)).normalized);
                    uv.Add(new Vector2(s / (float)segments * 2f, r / (float)rings));
                }
            }
            for (int r = 0; r < rings; r++)
                for (int s = 0; s < segments; s++)
                {
                    int a = start + r * (segments + 1) + s, b = a + segments + 1;
                    t.Add(a); t.Add(a + 1); t.Add(b); t.Add(b); t.Add(a + 1); t.Add(b + 1);
                }
        }

        public Mesh ToMesh(string name)
        {
            var m = new Mesh { name = name, indexFormat = v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(t, 0);
            m.RecalculateTangents(); m.RecalculateBounds();
            return m;
        }
    }
}
#endif
