#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectHollywood.Editor.FreakwoodHills
{
    /// <summary>
    /// World-space geometry for one material, collected into one mesh: boxes and chamfered blocks, flat polygons (concave ones
    /// ear-clipped), revolved profiles (balusters, columns, urns), mouldings extruded along a path with mitred corners, walls
    /// pierced by square and arched openings, hip and mansard roofs. Flat faces get UVs projected from world metres (one tile
    /// per <see cref="tile"/> m, read the way someone facing the face sees it), so stone, stucco and tile run on unbroken from
    /// piece to piece; revolved and extruded pieces get theirs along and around the surface.
    /// </summary>
    public sealed class Geo
    {
        readonly List<Vector3> v = new List<Vector3>();
        readonly List<Vector3> n = new List<Vector3>();
        readonly List<Vector2> uv = new List<Vector2>();
        readonly List<int> t = new List<int>();
        public float tile;

        public Geo(float tile = 2f) { this.tile = tile; }
        public bool Empty => t.Count == 0;
        public int Vertices => v.Count;
        public int Triangles => t.Count / 3;

        /// <summary>Turn the texture's grain orientation without changing geometry or the source PBR maps.</summary>
        public void SwapUvAxes() { for (int i = 0; i < uv.Count; i++) uv[i] = new Vector2(uv[i].y, uv[i].x); }

        // ---------------------------------------------------------------- primitives

        int Vert(Vector3 p, Vector3 normal, Vector2 texture) { v.Add(p); n.Add(normal); uv.Add(texture); return v.Count - 1; }

        /// <summary>UVs projected from world metres for a face with this normal.</summary>
        public Vector2 Project(Vector3 p, Vector3 normal)
        {
            var a = new Vector3(Mathf.Abs(normal.x), Mathf.Abs(normal.y), Mathf.Abs(normal.z));
            Vector2 q;
            if (a.y >= a.x && a.y >= a.z) q = new Vector2(p.x, p.z);
            else if (a.x >= a.z) q = new Vector2(p.z * Mathf.Sign(normal.x), p.y);
            else q = new Vector2(-p.x * Mathf.Sign(normal.z), p.y);
            return q / tile;
        }

        /// <summary>A flat triangle facing <paramref name="normal"/> (the winding is fixed to suit).</summary>
        public void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 normal)
        {
            var cross = Vector3.Cross(b - a, c - a);
            if (cross.sqrMagnitude < 1e-14f) return;
            if (Vector3.Dot(cross, normal) < 0f) { var s = b; b = c; c = s; }
            var nn = normal.normalized;
            int i = Vert(a, nn, Project(a, nn)), j = Vert(b, nn, Project(b, nn)), k = Vert(c, nn, Project(c, nn));
            t.Add(i); t.Add(j); t.Add(k);
        }

        /// <summary>A flat quad a-b-c-d (in order round its edge) facing <paramref name="normal"/>.</summary>
        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal)
        {
            var nn = normal.normalized;
            var cross = Vector3.Cross(b - a, c - a);
            if (Vector3.Dot(cross, nn) < 0f) { var s = b; b = d; d = s; }
            int i = Vert(a, nn, Project(a, nn)), j = Vert(b, nn, Project(b, nn)), k = Vert(c, nn, Project(c, nn)), l = Vert(d, nn, Project(d, nn));
            t.Add(i); t.Add(j); t.Add(k); t.Add(i); t.Add(k); t.Add(l);
        }

        /// <summary>A quad with its own UVs (roof slopes, mouldings: the texture runs along them).</summary>
        public void QuadUV(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud, Vector3 normal)
        {
            var nn = normal.normalized;
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), nn) < 0f) { var s = b; b = d; d = s; var su = ub; ub = ud; ud = su; }
            int i = Vert(a, nn, ua), j = Vert(b, nn, ub), k = Vert(c, nn, uc), l = Vert(d, nn, ud);
            t.Add(i); t.Add(j); t.Add(k); t.Add(i); t.Add(k); t.Add(l);
        }

        public void Box(Vector3 centre, Vector3 size, float yaw = 0f) => Box(centre, size, Quaternion.Euler(0f, yaw, 0f));

        public void Box(Vector3 centre, Vector3 size, Quaternion r, bool top = true, bool bottom = true)
        {
            var h = size * .5f;
            Vector3 P(float x, float y, float z) => centre + r * new Vector3(x * h.x, y * h.y, z * h.z);
            if (top) Quad(P(-1, 1, -1), P(1, 1, -1), P(1, 1, 1), P(-1, 1, 1), r * Vector3.up);
            if (bottom) Quad(P(-1, -1, -1), P(1, -1, -1), P(1, -1, 1), P(-1, -1, 1), r * Vector3.down);
            Quad(P(-1, -1, 1), P(1, -1, 1), P(1, 1, 1), P(-1, 1, 1), r * Vector3.forward);
            Quad(P(-1, -1, -1), P(1, -1, -1), P(1, 1, -1), P(-1, 1, -1), r * Vector3.back);
            Quad(P(1, -1, -1), P(1, -1, 1), P(1, 1, 1), P(1, 1, -1), r * Vector3.right);
            Quad(P(-1, -1, -1), P(-1, -1, 1), P(-1, 1, 1), P(-1, 1, -1), r * Vector3.left);
        }

        /// <summary>An axis-aligned box between two corners.</summary>
        public void Span(Vector3 min, Vector3 max, bool top = true, bool bottom = true) => Box((min + max) * .5f, max - min, Quaternion.identity, top, bottom);

        /// <summary>
        /// A box with every edge chamfered (stone blocks, sills, copings, quoins): its edges catch a line of light instead of
        /// ending in a razor corner. The chamfer is clamped to the thinnest side.
        /// </summary>
        public void Bevel(Vector3 centre, Vector3 size, Quaternion r, float chamfer)
        {
            var h = size * .5f;
            float c = Mathf.Min(chamfer, Mathf.Min(h.x, Mathf.Min(h.y, h.z)) * .9f);
            if (c < .002f) { Box(centre, size, r); return; }
            Vector3 P(float x, float y, float z) => centre + r * new Vector3(x, y, z);
            float X = h.x, Y = h.y, Z = h.z, x = X - c, y = Y - c, z = Z - c;
            foreach (int s in new[] { -1, 1 })
            {
                Quad(P(s * X, -y, -z), P(s * X, y, -z), P(s * X, y, z), P(s * X, -y, z), r * new Vector3(s, 0, 0));
                Quad(P(-x, s * Y, -z), P(x, s * Y, -z), P(x, s * Y, z), P(-x, s * Y, z), r * new Vector3(0, s, 0));
                Quad(P(-x, -y, s * Z), P(x, -y, s * Z), P(x, y, s * Z), P(-x, y, s * Z), r * new Vector3(0, 0, s));
                foreach (int q in new[] { -1, 1 })
                {
                    Quad(P(s * X, q * y, -z), P(s * x, q * Y, -z), P(s * x, q * Y, z), P(s * X, q * y, z), r * new Vector3(s, q, 0));
                    Quad(P(s * X, -y, q * z), P(s * X, y, q * z), P(s * x, y, q * Z), P(s * x, -y, q * Z), r * new Vector3(s, 0, q));
                    Quad(P(-x, s * Y, q * z), P(x, s * Y, q * z), P(x, s * y, q * Z), P(-x, s * y, q * Z), r * new Vector3(0, s, q));
                    foreach (int w in new[] { -1, 1 }) Tri(P(s * X, q * y, w * z), P(s * x, q * Y, w * z), P(s * x, q * y, w * Z), r * new Vector3(s, q, w));
                }
            }
        }

        public void Bevel(Vector3 centre, Vector3 size, float chamfer, float yaw = 0f) => Bevel(centre, size, Quaternion.Euler(0f, yaw, 0f), chamfer);

        /// <summary>A flat convex polygon facing <paramref name="normal"/> (fanned from its first corner).</summary>
        public void Poly(Vector3 normal, IList<Vector3> p)
        {
            for (int i = 1; i + 1 < p.Count; i++) Tri(p[0], p[i], p[i + 1], normal);
        }

        /// <summary>
        /// A flat polygon of any simple shape (concave too: an arch's spandrel, a pediment with an oculus cut out), given in a
        /// plane frame (origin, u, v axes) as 2D points round its edge; facing u x v... or rather the given normal.
        /// </summary>
        public void Shape(Vector3 origin, Vector3 u, Vector3 vAxis, IList<Vector2> outline, Vector3 normal)
        {
            var tris = Triangulate(outline);
            var nn = normal.normalized;
            for (int i = 0; i < tris.Count; i += 3)
            {
                Vector3 a = origin + u * outline[tris[i]].x + vAxis * outline[tris[i]].y;
                Vector3 b = origin + u * outline[tris[i + 1]].x + vAxis * outline[tris[i + 1]].y;
                Vector3 c = origin + u * outline[tris[i + 2]].x + vAxis * outline[tris[i + 2]].y;
                Tri(a, b, c, nn);
            }
        }

        /// <summary>
        /// A flat shape of the given outline extruded <paramref name="depth"/> along <paramref name="normal"/> from the plane
        /// (front at origin + normal*depth/2... no: back at origin, front at origin + normal * depth): both faces and the
        /// side walls (edges flagged false in <paramref name="sides"/> are left open, e.g. where a pier continues).
        /// </summary>
        public void Slab(Vector3 origin, Vector3 u, Vector3 vAxis, Vector3 normal, float depth, IList<Vector2> outline, bool[] sides = null, bool back = true)
        {
            var nn = normal.normalized;
            Shape(origin + nn * depth, u, vAxis, outline, nn);
            if (back) Shape(origin, u, vAxis, outline, -nn);
            int count = outline.Count;
            // Which way round the outline goes decides which side of each edge is outside.
            float area = 0f;
            for (int i = 0; i < count; i++) { var a = outline[i]; var b = outline[(i + 1) % count]; area += a.x * b.y - b.x * a.y; }
            for (int i = 0; i < count; i++)
            {
                if (sides != null && i < sides.Length && !sides[i]) continue;
                var a2 = outline[i]; var b2 = outline[(i + 1) % count];
                Vector3 a = origin + u * a2.x + vAxis * a2.y, b = origin + u * b2.x + vAxis * b2.y;
                var edge = b2 - a2; if (edge.sqrMagnitude < 1e-10f) continue;
                // Outward in the plane: to the right of travel for a counter-clockwise outline.
                var out2 = area > 0f ? new Vector2(edge.y, -edge.x) : new Vector2(-edge.y, edge.x);
                var outward = (u * out2.x + vAxis * out2.y).normalized;
                float len = edge.magnitude;
                QuadUV(a, b, b + nn * depth, a + nn * depth,
                    new Vector2(0, 0), new Vector2(len / tile, 0), new Vector2(len / tile, depth / tile), new Vector2(0, depth / tile), outward);
            }
        }

        /// <summary>An upright cylinder (posts, poles, column shafts) standing on <paramref name="foot"/>.</summary>
        public void Cylinder(Vector3 foot, float radius, float height, int segments = 12, bool top = true, bool bottom = false)
        {
            Lathe(foot, new[] { new Vector2(radius, 0f), new Vector2(radius, height) }, segments, top, bottom, true);
        }

        /// <summary>
        /// A profile (x = radius, y = height above <paramref name="foot"/>, listed bottom to top up the outside) turned round the
        /// vertical: balusters, urns, column bases and capitals, bollards, lamp heads. Each profile segment is its own ring, so the profile's corners stay crisp;
        /// round the axis it is smooth. Optional flat caps close the top and the bottom.
        /// </summary>
        public void Lathe(Vector3 foot, IList<Vector2> profile, int segments, bool capTop = true, bool capBottom = false, bool smoothAround = true, float twist = 0f)
        {
            for (int s = 0; s + 1 < profile.Count; s++)
            {
                Vector2 p0 = profile[s], p1 = profile[s + 1];
                if ((p1 - p0).sqrMagnitude < 1e-10f) continue;
                // The profile segment's outward normal in (r, y).
                // Profiles run bottom to top up the outside of the shape: outward is to the right of travel.
                var d = (p1 - p0).normalized; var pn = new Vector2(d.y, -d.x);
                if (p0.x < 1e-5f && p1.x < 1e-5f) continue;
                int start = v.Count;
                float vlen0 = 0f, vlen1 = (p1 - p0).magnitude;
                for (int i = 0; i <= segments; i++)
                {
                    float a = i / (float)segments * Mathf.PI * 2f + twist;
                    var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    var normal = (dir * pn.x + Vector3.up * pn.y).normalized;
                    float around = a * Mathf.Max(p0.x, p1.x) / tile;
                    Vert(foot + dir * p0.x + Vector3.up * p0.y, normal, new Vector2(around, (p0.y + vlen0) / tile));
                    Vert(foot + dir * p1.x + Vector3.up * p1.y, normal, new Vector2(around, (p0.y + vlen1) / tile));
                }
                for (int i = 0; i < segments; i++)
                {
                    int a0 = start + i * 2, a1 = a0 + 1, b0 = a0 + 2, b1 = a0 + 3;
                    // Winding so the face looks out along its normal.
                    Vector3 pa = v[a0], pb = v[a1], pc = v[b0];
                    if (Vector3.Dot(Vector3.Cross(pb - pa, pc - pa), n[a0]) > 0f) { t.Add(a0); t.Add(a1); t.Add(b0); t.Add(b0); t.Add(a1); t.Add(b1); }
                    else { t.Add(a0); t.Add(b0); t.Add(a1); t.Add(b0); t.Add(b1); t.Add(a1); }
                }
            }
            if (capTop && profile[profile.Count - 1].x > 1e-4f) Disc(foot + Vector3.up * profile[profile.Count - 1].y, profile[profile.Count - 1].x, segments, Vector3.up, twist);
            if (capBottom && profile[0].x > 1e-4f) Disc(foot + Vector3.up * profile[0].y, profile[0].x, segments, Vector3.down, twist);
        }

        /// <summary>A flat disc facing up or down (water, basin floors, caps).</summary>
        public void Disc(Vector3 centre, float radius, int segments, Vector3 normal, float twist = 0f)
        {
            var ring = new List<Vector3>();
            for (int i = 0; i < segments; i++)
            {
                float a = i / (float)segments * Mathf.PI * 2f + twist;
                ring.Add(centre + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * radius);
            }
            for (int i = 0; i < segments; i++) Tri(centre, ring[i], ring[(i + 1) % segments], normal);
        }

        /// <summary>A flat ring between two radii (copings round a basin), facing up.</summary>
        public void Annulus(Vector3 centre, float inner, float outer, int segments)
        {
            for (int i = 0; i < segments; i++)
            {
                float a0 = i / (float)segments * Mathf.PI * 2f, a1 = (i + 1) / (float)segments * Mathf.PI * 2f;
                Vector3 d0 = new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0)), d1 = new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1));
                Quad(centre + d0 * inner, centre + d0 * outer, centre + d1 * outer, centre + d1 * inner, Vector3.up);
            }
        }

        /// <summary>
        /// A moulding: <paramref name="profile"/> (x = out from the path, y = up) swept along a horizontal
        /// <paramref name="path"/>, with mitred corners. "Out" is to the right of the direction of travel: walk a building
        /// counter-clockwise seen from above (x east, z north) and the moulding stands proud of its walls. The profile runs
        /// bottom to top up its outside. Open paths get end caps.
        /// </summary>
        public void Extrude(IList<Vector3> path, IList<Vector2> profile, bool closed, bool caps = true)
        {
            int count = path.Count;
            if (count < 2) return;
            // Per path point: the mitre direction (out) and its stretch.
            var outDir = new Vector3[count]; var stretch = new float[count];
            for (int i = 0; i < count; i++)
            {
                Vector3 prev = closed ? path[(i - 1 + count) % count] : path[Mathf.Max(0, i - 1)];
                Vector3 next = closed ? path[(i + 1) % count] : path[Mathf.Min(count - 1, i + 1)];
                Vector3 dIn = (path[i] - prev); dIn.y = 0f; Vector3 dOut = (next - path[i]); dOut.y = 0f;
                if (dIn.sqrMagnitude < 1e-8f) dIn = dOut; if (dOut.sqrMagnitude < 1e-8f) dOut = dIn;
                dIn.Normalize(); dOut.Normalize();
                Vector3 oIn = Vector3.Cross(Vector3.up, dIn), oOut = Vector3.Cross(Vector3.up, dOut);
                var bis = (oIn + oOut); if (bis.sqrMagnitude < 1e-6f) bis = oOut; bis.Normalize();
                outDir[i] = bis; stretch[i] = 1f / Mathf.Max(.25f, Vector3.Dot(bis, oOut));
            }
            int segs = closed ? count : count - 1;
            float run = 0f;
            for (int s = 0; s < segs; s++)
            {
                int i0 = s, i1 = (s + 1) % count;
                float len = Vector3.Distance(new Vector3(path[i0].x, 0, path[i0].z), new Vector3(path[i1].x, 0, path[i1].z));
                Vector3 along = (path[i1] - path[i0]); along.y = 0f; along.Normalize();
                Vector3 side = Vector3.Cross(Vector3.up, along);
                float prof = 0f;
                for (int k = 0; k + 1 < profile.Count; k++)
                {
                    Vector2 p0 = profile[k], p1 = profile[k + 1];
                    float plen = (p1 - p0).magnitude; if (plen < 1e-6f) continue;
                    Vector3 a = path[i0] + outDir[i0] * (p0.x * stretch[i0]) + Vector3.up * p0.y;
                    Vector3 b = path[i1] + outDir[i1] * (p0.x * stretch[i1]) + Vector3.up * p0.y;
                    Vector3 c = path[i1] + outDir[i1] * (p1.x * stretch[i1]) + Vector3.up * p1.y;
                    Vector3 d = path[i0] + outDir[i0] * (p1.x * stretch[i0]) + Vector3.up * p1.y;
                    var d2 = (p1 - p0) / plen; var pn = new Vector2(d2.y, -d2.x);   // right of the profile's travel
                    var normal = side * pn.x + Vector3.up * pn.y;
                    QuadUV(a, b, c, d, new Vector2(run / tile, prof / tile), new Vector2((run + len) / tile, prof / tile),
                        new Vector2((run + len) / tile, (prof + plen) / tile), new Vector2(run / tile, (prof + plen) / tile), normal);
                    prof += plen;
                }
                run += len;
            }
            if (closed || !caps) return;
            foreach (int end in new[] { 0, count - 1 })
            {
                Vector3 along = end == 0 ? (path[1] - path[0]) : (path[count - 1] - path[count - 2]); along.y = 0f; along.Normalize();
                var outline = new List<Vector2>(profile);
                Shape(path[end], outDir[end] * stretch[end], Vector3.up, outline, end == 0 ? -along : along);
            }
        }

        /// <summary>A gable/pediment prism: a triangle <paramref name="width"/> wide and <paramref name="height"/> tall on
        /// <paramref name="baseCentre"/>, <paramref name="depth"/> deep along the rotation's forward.</summary>
        public void Gable(Vector3 baseCentre, float width, float height, float depth, Quaternion r, bool backFace = true)
        {
            Vector3 P(float x, float y, float z) => baseCentre + r * new Vector3(x, y, z);
            float w = width * .5f, d = depth * .5f;
            Tri(P(-w, 0, -d), P(w, 0, -d), P(0, height, -d), r * Vector3.back);
            if (backFace) Tri(P(-w, 0, d), P(w, 0, d), P(0, height, d), r * Vector3.forward);
            var slopeL = (r * new Vector3(-height, w, 0)).normalized; var slopeR = (r * new Vector3(height, w, 0)).normalized;
            Quad(P(-w, 0, -d), P(0, height, -d), P(0, height, d), P(-w, 0, d), slopeL);
            Quad(P(w, 0, -d), P(0, height, -d), P(0, height, d), P(w, 0, d), slopeR);
        }

        /// <summary>A triangle with a normal at each corner (soft-lit foliage, rounded hulls): wound to face the corners' average.</summary>
        public void TriSmooth(Vector3 a, Vector3 b, Vector3 c, Vector3 na, Vector3 nb, Vector3 nc)
        {
            var cross = Vector3.Cross(b - a, c - a);
            if (cross.sqrMagnitude < 1e-14f) return;
            if (Vector3.Dot(cross, na + nb + nc) < 0f) { var s = b; b = c; c = s; var sn = nb; nb = nc; nc = sn; }
            na.Normalize(); nb.Normalize(); nc.Normalize();
            int i = Vert(a, na, Project(a, na)), j = Vert(b, nb, Project(b, nb)), k = Vert(c, nc, Project(c, nc));
            t.Add(i); t.Add(j); t.Add(k);
        }

        /// <summary>TriSmooth with all three UVs projected along one normal, so a smooth-shaded tube's texture does not tear where
        /// its corner normals straddle two projection axes.</summary>
        public void TriSmooth(Vector3 a, Vector3 b, Vector3 c, Vector3 na, Vector3 nb, Vector3 nc, Vector3 uvNormal)
        {
            var cross = Vector3.Cross(b - a, c - a);
            if (cross.sqrMagnitude < 1e-14f) return;
            if (Vector3.Dot(cross, na + nb + nc) < 0f) { var s = b; b = c; c = s; var sn = nb; nb = nc; nc = sn; }
            na.Normalize(); nb.Normalize(); nc.Normalize();
            int i = Vert(a, na, Project(a, uvNormal)), j = Vert(b, nb, Project(b, uvNormal)), k = Vert(c, nc, Project(c, uvNormal));
            t.Add(i); t.Add(j); t.Add(k);
        }

        /// <summary>A smooth triangle with authored UVs, for continuous grain on shaped organic surfaces.</summary>
        public void TriSmoothUV(Vector3 a, Vector3 b, Vector3 c, Vector3 na, Vector3 nb, Vector3 nc, Vector2 ua, Vector2 ub, Vector2 uc)
        {
            var cross = Vector3.Cross(b - a, c - a);
            if (cross.sqrMagnitude < 1e-14f) return;
            if (Vector3.Dot(cross, na + nb + nc) < 0f)
            {
                (b, c) = (c, b); (nb, nc) = (nc, nb); (ub, uc) = (uc, ub);
            }
            int i = Vert(a, na.normalized, ua), j = Vert(b, nb.normalized, ub), k = Vert(c, nc.normalized, uc);
            t.Add(i); t.Add(j); t.Add(k);
        }

        /// <summary>Append a finished world-space mesh while retaining its shared vertices and authored UVs.</summary>
        public void AppendIndexed(Mesh mesh)
        {
            var positions=mesh.vertices; var normals=mesh.normals; var texture=mesh.uv; var indices=mesh.triangles;
            if (normals.Length!=positions.Length || texture.Length!=positions.Length)
                throw new System.InvalidOperationException("Mesh needs complete normals and UVs: "+mesh.name);
            var remap=new Dictionary<int,int>();
            int Copy(int old)
            {
                if (!remap.TryGetValue(old,out int index))
                {
                    index=Vert(positions[old],normals[old],texture[old]); remap.Add(old,index);
                }
                return index;
            }
            for (int i=0;i<indices.Length;i+=3)
            {
                int a=indices[i],b=indices[i+1],c=indices[i+2];
                var cross=Vector3.Cross(positions[b]-positions[a],positions[c]-positions[a]);
                if (cross.sqrMagnitude<1e-14f) continue;
                if (Vector3.Dot(cross,normals[a]+normals[b]+normals[c])<0) (b,c)=(c,b);
                t.Add(Copy(a)); t.Add(Copy(b)); t.Add(Copy(c));
            }
        }

        /// <summary>
        /// A smooth surface through rows of points (every row the same length; rows run along, points across): normals
        /// averaged from the faces round each point, so a hull or a car body shades round instead of in facets. UVs run along
        /// and across in metres. <paramref name="outward"/> is any point inside the shape: faces are turned away from it.
        /// </summary>
        public void Loft(IList<Vector3[]> rows, Vector3 inside)
        {
            int nr = rows.Count, nc = rows[0].Length;
            var normals = new Vector3[nr, nc];
            for (int r = 0; r + 1 < nr; r++)
                for (int c = 0; c + 1 < nc; c++)
                {
                    var face = Vector3.Cross(rows[r + 1][c] - rows[r][c], rows[r][c + 1] - rows[r][c]);
                    var mid = (rows[r][c] + rows[r + 1][c + 1]) * .5f;
                    if (Vector3.Dot(face, mid - inside) < 0f) face = -face;
                    normals[r, c] += face; normals[r + 1, c] += face; normals[r, c + 1] += face; normals[r + 1, c + 1] += face;
                }
            var along = new float[nr, nc]; var across = new float[nr, nc];
            for (int r = 0; r < nr; r++)
                for (int c = 0; c < nc; c++)
                {
                    along[r, c] = r == 0 ? 0f : along[r - 1, c] + Vector3.Distance(rows[r][c], rows[r - 1][c]);
                    across[r, c] = c == 0 ? 0f : across[r, c - 1] + Vector3.Distance(rows[r][c], rows[r][c - 1]);
                }
            int start = v.Count;
            for (int r = 0; r < nr; r++)
                for (int c = 0; c < nc; c++)
                    Vert(rows[r][c], normals[r, c].sqrMagnitude > 1e-12f ? normals[r, c].normalized : Vector3.up, new Vector2(along[r, c], across[r, c]) / tile);
            for (int r = 0; r + 1 < nr; r++)
                for (int c = 0; c + 1 < nc; c++)
                {
                    int a = start + r * nc + c, b = a + 1, d = a + nc, e = d + 1;
                    Vector3 pa = v[a], pb = v[b], pd = v[d];
                    var face = Vector3.Cross(pd - pa, pb - pa);
                    if (Vector3.Dot(face, n[a] + n[b] + n[d]) >= 0f) { t.Add(a); t.Add(d); t.Add(b); t.Add(b); t.Add(d); t.Add(e); }
                    else { t.Add(a); t.Add(b); t.Add(d); t.Add(b); t.Add(e); t.Add(d); }
                }
        }

        /// <summary>A soft blob (shrub tops, clipped topiary balls), squashed by <paramref name="scale"/>.</summary>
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
                    Vert(p, Vector3.Scale(d, new Vector3(1f / scale.x, 1f / scale.y, 1f / scale.z)).normalized, new Vector2(p.x + p.z, p.y) / tile);
                }
            }
            for (int r = 0; r < rings; r++)
                for (int s = 0; s < segments; s++)
                {
                    int a = start + r * (segments + 1) + s, b = a + segments + 1;
                    t.Add(a); t.Add(a + 1); t.Add(b); t.Add(b); t.Add(a + 1); t.Add(b + 1);
                }
        }

        /// <summary>
        /// A flat wobbly pool facing up. uv.x is 1 over most of it and 0 at the rim, for a shader to feather its edge.
        /// </summary>
        public void Puddle(Vector3 centre, float radiusX, float radiusZ, float yaw, int seed)
        {
            const int sides = 14;
            int first = v.Count;
            Vert(centre, Vector3.up, new Vector2(1f, 0f));
            var random = new System.Random(seed);
            var turn = Quaternion.Euler(0f, yaw, 0f);
            for (int i = 0; i < sides; i++)
            {
                float a = i * Mathf.PI * 2f / sides, wobble = .72f + (float)random.NextDouble() * .46f;
                var rim = new Vector3(Mathf.Cos(a) * radiusX * wobble, 0f, Mathf.Sin(a) * radiusZ * wobble);
                Vert(centre + turn * (rim * .68f), Vector3.up, new Vector2(1f, 0f));
                Vert(centre + turn * rim, Vector3.up, new Vector2(0f, 0f));
            }
            for (int i = 0; i < sides; i++)
            {
                int inner = first + 1 + i * 2, outer = inner + 1, nextInner = first + 1 + (i + 1) % sides * 2, nextOuter = nextInner + 1;
                t.Add(first); t.Add(nextInner); t.Add(inner);
                t.Add(inner); t.Add(nextInner); t.Add(nextOuter);
                t.Add(inner); t.Add(nextOuter); t.Add(outer);
            }
        }

        /// <summary>
        /// A profile (across, up, running from one foot over the top to the other) swept along the ground line a-b, and pushed in
        /// and out along its surface by <paramref name="displace"/> (metres, faded out at both ends so the flat end caps still
        /// fit). Normals are smooth over the whole surface, and the texture is drifted by the same amount, so a repeating
        /// texture stops lining up in rows. Hedges and the like: <paramref name="step"/> is the spacing of the rows along it.
        /// </summary>
        public void Sweep(Vector3 a, Vector3 b, IList<Vector2> profile, float step, System.Func<Vector3, float> displace)
        {
            var along = b - a; float length = along.magnitude; if (length < .05f) return;
            along /= length;
            var across = Vector3.Cross(Vector3.up, along).normalized;
            int rows = Mathf.Max(1, Mathf.RoundToInt(length / step)), count = profile.Count;
            var arc = new float[count]; var outward = new Vector3[count];
            for (int i = 0; i < count; i++)
            {
                var slope = profile[Mathf.Min(i + 1, count - 1)] - profile[Mathf.Max(i - 1, 0)];
                outward[i] = (across * -slope.y + Vector3.up * slope.x).normalized;
                if (i > 0) arc[i] = arc[i - 1] + (profile[i] - profile[i - 1]).magnitude;
            }
            var points = new Vector3[rows + 1, count]; var drift = new float[rows + 1, count];
            for (int r = 0; r <= rows; r++)
            {
                float s = length * r / rows, fade = Mathf.Clamp01(Mathf.Min(s, length - s) / step);
                for (int i = 0; i < count; i++)
                {
                    var p = a + along * s + across * profile[i].x + Vector3.up * profile[i].y;
                    drift[r, i] = displace(p);
                    points[r, i] = p + outward[i] * (drift[r, i] * fade);
                }
            }
            int start = v.Count;
            for (int r = 0; r <= rows; r++)
                for (int i = 0; i < count; i++)
                {
                    var alongSurface = points[Mathf.Min(r + 1, rows), i] - points[Mathf.Max(r - 1, 0), i];
                    var aroundSurface = points[r, Mathf.Min(i + 1, count - 1)] - points[r, Mathf.Max(i - 1, 0)];
                    var normal = Vector3.Cross(alongSurface, aroundSurface).normalized;
                    float s = length * r / rows;
                    Vert(points[r, i], normal, new Vector2(s + a.x + a.z + drift[r, i] * .6f, arc[i] - drift[r, i] * .6f) / tile);
                }
            for (int r = 0; r < rows; r++)
                for (int i = 0; i < count - 1; i++)
                {
                    int p = start + r * count + i, q = p + count;
                    t.Add(p); t.Add(q); t.Add(q + 1); t.Add(p); t.Add(q + 1); t.Add(p + 1);
                }
            Shape(a, across, Vector3.up, profile, -along);
            Shape(b, across, Vector3.up, profile, along);
        }

        // ---------------------------------------------------------------- roofs

        /// <summary>
        /// A hip roof over a rectangle (x0..x1, z0..z1) with its eaves at <paramref name="eaveY"/>, overhanging by
        /// <paramref name="overhang"/>, rising <paramref name="pitch"/> metres per metre. The ridge runs along the long side
        /// (a square makes a pyramid). Slopes get UVs that run along the eaves and up the slope (slate courses stay level),
        /// with a soffit under the overhang. Returns the ridge height.
        /// </summary>
        public float HipRoof(float x0, float z0, float x1, float z1, float eaveY, float overhang, float pitch, Geo soffit = null, float flatTop = 0f)
        {
            float X0 = x0 - overhang, X1 = x1 + overhang, Z0 = z0 - overhang, Z1 = z1 + overhang;
            float w = X1 - X0, d = Z1 - Z0;
            float half = Mathf.Min(w, d) * .5f;
            float run = Mathf.Max(0f, half - flatTop * .5f);
            float top = eaveY + run * pitch;
            // The top: a ridge line (or a flat deck when flatTop is set) inset by `run` from every eave.
            float rx0 = X0 + run, rx1 = X1 - run, rz0 = Z0 + run, rz1 = Z1 - run;
            if (rx1 < rx0) rx0 = rx1 = (X0 + X1) * .5f;
            if (rz1 < rz0) rz0 = rz1 = (Z0 + Z1) * .5f;
            Vector3 e00 = new Vector3(X0, eaveY, Z0), e10 = new Vector3(X1, eaveY, Z0), e11 = new Vector3(X1, eaveY, Z1), e01 = new Vector3(X0, eaveY, Z1);
            Vector3 r00 = new Vector3(rx0, top, rz0), r10 = new Vector3(rx1, top, rz0), r11 = new Vector3(rx1, top, rz1), r01 = new Vector3(rx0, top, rz1);
            Slope(e00, e10, r10, r00, Vector3.back, pitch);
            Slope(e10, e11, r11, r10, Vector3.right, pitch);
            Slope(e11, e01, r01, r11, Vector3.forward, pitch);
            Slope(e01, e00, r00, r01, Vector3.left, pitch);
            if (rx1 - rx0 > .01f && rz1 - rz0 > .01f) Quad(r00, r10, r11, r01, Vector3.up);
            if (soffit != null && overhang > .01f)
            {
                soffit.Quad(new Vector3(X0, eaveY - .01f, Z0), new Vector3(X1, eaveY - .01f, Z0), new Vector3(x1, eaveY - .01f, z0), new Vector3(x0, eaveY - .01f, z0), Vector3.down);
                soffit.Quad(new Vector3(X1, eaveY - .01f, Z0), new Vector3(X1, eaveY - .01f, Z1), new Vector3(x1, eaveY - .01f, z1), new Vector3(x1, eaveY - .01f, z0), Vector3.down);
                soffit.Quad(new Vector3(X1, eaveY - .01f, Z1), new Vector3(X0, eaveY - .01f, Z1), new Vector3(x0, eaveY - .01f, z1), new Vector3(x1, eaveY - .01f, z1), Vector3.down);
                soffit.Quad(new Vector3(X0, eaveY - .01f, Z1), new Vector3(X0, eaveY - .01f, Z0), new Vector3(x0, eaveY - .01f, z0), new Vector3(x0, eaveY - .01f, z1), Vector3.down);
            }
            return top;
        }

        // One roof slope from its eave edge (a, b) to its top edge (c, d): UVs along the eave and up the slope.
        void Slope(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 facing, float pitch)
        {
            var along = (b - a); float len = along.magnitude; if (len < 1e-5f) return; along /= len;
            var normal = (facing + Vector3.up * (1f / Mathf.Max(.05f, pitch))).normalized;
            float slant = Mathf.Sqrt(1f + pitch * pitch);
            Vector2 U(Vector3 p) => new Vector2(Vector3.Dot(p - a, along) / tile, (Vector3.Dot(p - a, facing) * -1f) * slant / tile);
            if ((c - d).sqrMagnitude < 1e-8f) { TriUV(a, b, c, U(a), U(b), U(c), normal); return; }
            QuadUV(a, b, c, d, U(a), U(b), U(c), U(d), normal);
        }

        void TriUV(Vector3 a, Vector3 b, Vector3 c, Vector2 ua, Vector2 ub, Vector2 uc, Vector3 normal)
        {
            var nn = normal.normalized;
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), nn) < 0f) { var s = b; b = c; c = s; var su = ub; ub = uc; uc = su; }
            int i = Vert(a, nn, ua), j = Vert(b, nn, ub), k = Vert(c, nn, uc);
            t.Add(i); t.Add(j); t.Add(k);
        }

        /// <summary>
        /// A mansard: a steep lower slope (rising <paramref name="lowerHeight"/> at <paramref name="steep"/> m per m) from the
        /// eaves to a curb, then a low hip roof on top. Returns the curb height (where the dormers' roofs meet the slope).
        /// </summary>
        public float Mansard(float x0, float z0, float x1, float z1, float eaveY, float overhang, float lowerHeight, float steep, float upperPitch, out float ridge)
        {
            float X0 = x0 - overhang, X1 = x1 + overhang, Z0 = z0 - overhang, Z1 = z1 + overhang;
            float inset = lowerHeight / steep, curb = eaveY + lowerHeight;
            Vector3 e00 = new Vector3(X0, eaveY, Z0), e10 = new Vector3(X1, eaveY, Z0), e11 = new Vector3(X1, eaveY, Z1), e01 = new Vector3(X0, eaveY, Z1);
            Vector3 c00 = new Vector3(X0 + inset, curb, Z0 + inset), c10 = new Vector3(X1 - inset, curb, Z0 + inset);
            Vector3 c11 = new Vector3(X1 - inset, curb, Z1 - inset), c01 = new Vector3(X0 + inset, curb, Z1 - inset);
            Slope(e00, e10, c10, c00, Vector3.back, steep);
            Slope(e10, e11, c11, c10, Vector3.right, steep);
            Slope(e11, e01, c01, c11, Vector3.forward, steep);
            Slope(e01, e00, c00, c01, Vector3.left, steep);
            ridge = HipRoof(X0 + inset, Z0 + inset, X1 - inset, Z1 - inset, curb, 0f, upperPitch);
            return curb;
        }

        // ---------------------------------------------------------------- walls with openings

        /// <summary>An opening in a wall: u0..u1 along it, from the sill to the head (an arched one springs at <see cref="spring"/>
        /// and its head is the crown of a half circle over the opening).</summary>
        public struct Opening
        {
            public float u0, u1, sill, head, spring;
            public bool arched;
            public float Width => u1 - u0;
            public static Opening Square(float u0, float u1, float sill, float head) => new Opening { u0 = u0, u1 = u1, sill = sill, head = head, spring = head };
            public static Opening Arch(float u0, float u1, float sill, float spring) => new Opening { u0 = u0, u1 = u1, sill = sill, spring = spring, head = spring + (u1 - u0) * .5f, arched = true };
        }

        /// <summary>
        /// A straight wall from <paramref name="a"/> to <paramref name="b"/> (ground points; it stands from
        /// <paramref name="y0"/> to <paramref name="y1"/>), <paramref name="thickness"/> thick centred on the line, pierced by
        /// openings (u measured from a; sills, heads and springs are world heights). <paramref name="outer"/> gets the face on
        /// the right of a→b (the outside of a building walked counter-clockwise seen from above) and every reveal;
        /// <paramref name="inner"/> the face on the left. Collision boxes for the solid parts are added to
        /// <paramref name="boxes"/> (centre, size along/up/across, rotation).
        /// </summary>
        public static void Wall(Geo outer, Geo inner, Vector3 a, Vector3 b, float y0, float y1, float thickness, IList<Opening> openings,
            List<(Vector3 centre, Vector3 size, Quaternion rotation)> boxes, int arcSegments = 12, bool ends = false)
        {
            var dir = b - a; dir.y = 0f; float length = dir.magnitude; if (length < 1e-4f) return; dir /= length;
            var right = Vector3.Cross(Vector3.up, dir);        // the outer side
            var rot = Quaternion.LookRotation(right, Vector3.up);
            float h = thickness * .5f;
            Vector3 Ground(float u) => new Vector3(a.x, 0f, a.z) + dir * u;
            // The plane frame: origin on the wall line at y 0, u along it, v up; outer face at +h, inner at -h.
            var sorted = new List<Opening>(openings ?? new Opening[0]);
            sorted.Sort((p, q) => p.u0.CompareTo(q.u0));
            float cursor = 0f;
            void Piece(IList<Vector2> outline, bool[] reveal)
            {
                // Outer face, inner face, and the reveals (edges on an opening) in the outer material.
                var origin = Ground(0f);
                outer?.Shape(origin + right * h, dir, Vector3.up, outline, right);
                inner?.Shape(origin - right * h, dir, Vector3.up, outline, -right);
                if (outer == null) return;
                int count = outline.Count; float area = 0f;
                for (int i = 0; i < count; i++) { var p = outline[i]; var q = outline[(i + 1) % count]; area += p.x * q.y - q.x * p.y; }
                for (int i = 0; i < count; i++)
                {
                    if (reveal != null && !reveal[i]) continue;
                    var p2 = outline[i]; var q2 = outline[(i + 1) % count];
                    var edge = q2 - p2; if (edge.sqrMagnitude < 1e-10f) continue;
                    var o2 = area > 0f ? new Vector2(edge.y, -edge.x) : new Vector2(-edge.y, edge.x);
                    var normal = (dir * o2.x + Vector3.up * o2.y).normalized;
                    Vector3 p = origin + dir * p2.x + Vector3.up * p2.y, q = origin + dir * q2.x + Vector3.up * q2.y;
                    outer.Quad(p - right * h, q - right * h, q + right * h, p + right * h, normal);
                }
            }
            void Solid(float u0, float u1, float v0, float v1)
            {
                if (u1 - u0 < .005f || v1 - v0 < .005f) return;
                Piece(new[] { new Vector2(u0, v0), new Vector2(u1, v0), new Vector2(u1, v1), new Vector2(u0, v1) },
                    new[] { v0 > y0 + .001f, ends && u1 >= length - .001f || IsOpeningEdge(u1, sorted, true), v1 < y1 - .001f, ends && u0 <= .001f || IsOpeningEdge(u0, sorted, false) });
                boxes?.Add((Ground((u0 + u1) * .5f) + Vector3.up * ((v0 + v1) * .5f), new Vector3(u1 - u0, v1 - v0, thickness), rot));
            }
            // Openings that share any of their run along the wall stack up (a door with a window over it on the floor above):
            // each stack is a column filled between its openings from the bottom up, and plain piers stand between columns.
            var stacks = new List<List<Opening>>();
            foreach (var o in sorted)
            {
                if (stacks.Count > 0 && o.u0 < stacks[stacks.Count - 1].Max(s => s.u1) - .001f) stacks[stacks.Count - 1].Add(o);
                else stacks.Add(new List<Opening> { o });
            }
            foreach (var stack in stacks)
            {
                float cu0 = Mathf.Clamp(stack.Min(s => s.u0), 0f, length), cu1 = Mathf.Clamp(stack.Max(s => s.u1), 0f, length);
                if (cu0 > cursor) Solid(cursor, cu0, y0, y1);
                var up = stack.OrderBy(s => s.sill).ToList();
                float yc = y0;
                for (int k = 0; k < up.Count; k++)
                {
                    var o = up[k];
                    float u0 = Mathf.Clamp(o.u0, 0f, length), u1 = Mathf.Clamp(o.u1, 0f, length);
                    float ceiling = k + 1 < up.Count ? up[k + 1].sill : y1;
                    // Under its sill (and between it and the opening below).
                    Solid(cu0, cu1, yc, o.sill);
                    float top = o.head;
                    if (o.arched)
                    {
                        float r = (u1 - u0) * .5f, cu = (u0 + u1) * .5f;
                        top = Mathf.Max(o.head + .02f, Mathf.Min(ceiling, o.head + .3f));
                        // The spandrel round the arch up to just over its crown.
                        var outline = new List<Vector2> { new Vector2(u0, o.spring), new Vector2(u0, top), new Vector2(u1, top), new Vector2(u1, o.spring) };
                        for (int i = 1; i < arcSegments; i++)
                        {
                            float ang = i / (float)arcSegments * Mathf.PI;
                            outline.Add(new Vector2(cu + Mathf.Cos(ang) * r, o.spring + Mathf.Sin(ang) * r));
                        }
                        var reveal = new bool[outline.Count];
                        for (int i = 0; i < reveal.Length; i++) reveal[i] = i >= 3;   // the arch's soffit; the sides and the top join on
                        Piece(outline, reveal);
                        boxes?.Add((Ground(cu) + Vector3.up * ((o.spring + r * .55f + top) * .5f), new Vector3(u1 - u0, top - (o.spring + r * .55f), thickness), rot));
                    }
                    // Beside it, where the column is wider than this opening.
                    Solid(cu0, u0, o.sill, top); Solid(u1, cu1, o.sill, top);
                    yc = top;
                }
                Solid(cu0, cu1, yc, y1);
                cursor = Mathf.Max(cursor, cu1);
            }
            if (cursor < length) Solid(cursor, length, y0, y1);
        }

        static bool IsOpeningEdge(float u, List<Opening> openings, bool atStartOfOpening)
        {
            foreach (var o in openings) if (Mathf.Abs((atStartOfOpening ? o.u0 : o.u1) - u) < .002f) return true;
            return false;
        }

        // ---------------------------------------------------------------- triangulation

        /// <summary>Ear-clips a simple polygon (either winding) into triangle indices.</summary>
        public static List<int> Triangulate(IList<Vector2> p)
        {
            var result = new List<int>();
            int n0 = p.Count; if (n0 < 3) return result;
            var idx = new List<int>(n0); for (int i = 0; i < n0; i++) idx.Add(i);
            float area = 0f; for (int i = 0; i < n0; i++) { var a = p[i]; var b = p[(i + 1) % n0]; area += a.x * b.y - b.x * a.y; }
            bool ccw = area > 0f;
            int guard = 0;
            while (idx.Count > 3 && guard++ < 10000)
            {
                bool clipped = false;
                for (int i = 0; i < idx.Count; i++)
                {
                    int ia = idx[(i - 1 + idx.Count) % idx.Count], ib = idx[i], ic = idx[(i + 1) % idx.Count];
                    Vector2 a = p[ia], b = p[ib], c = p[ic];
                    float cross = (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);
                    if (ccw ? cross <= 1e-9f : cross >= -1e-9f) continue;   // reflex or flat
                    bool inside = false;
                    for (int j = 0; j < idx.Count && !inside; j++)
                    {
                        int k = idx[j]; if (k == ia || k == ib || k == ic) continue;
                        if (InTriangle(p[k], a, b, c)) inside = true;
                    }
                    if (inside) continue;
                    result.Add(ia); result.Add(ib); result.Add(ic);
                    idx.RemoveAt(i); clipped = true; break;
                }
                if (!clipped)
                {
                    // Degenerate leftovers (collinear runs): drop the flattest corner.
                    int worst = 0; float flat = float.MaxValue;
                    for (int i = 0; i < idx.Count; i++)
                    {
                        Vector2 a = p[idx[(i - 1 + idx.Count) % idx.Count]], b = p[idx[i]], c = p[idx[(i + 1) % idx.Count]];
                        float cr = Mathf.Abs((b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x));
                        if (cr < flat) { flat = cr; worst = i; }
                    }
                    idx.RemoveAt(worst);
                }
            }
            if (idx.Count == 3) { result.Add(idx[0]); result.Add(idx[1]); result.Add(idx[2]); }
            return result;
        }

        static bool InTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float d1 = (p.x - b.x) * (a.y - b.y) - (a.x - b.x) * (p.y - b.y);
            float d2 = (p.x - c.x) * (b.y - c.y) - (b.x - c.x) * (p.y - c.y);
            float d3 = (p.x - a.x) * (c.y - a.y) - (c.x - a.x) * (p.y - a.y);
            bool neg = d1 < 0 || d2 < 0 || d3 < 0, pos = d1 > 0 || d2 > 0 || d3 > 0;
            return !(neg && pos);
        }

        /// <summary>Points round a half circle (left to right over the top) for arched outlines.</summary>
        public static List<Vector2> ArcPoints(float centreU, float springV, float radius, int segments, bool leftToRight = true)
        {
            var list = new List<Vector2>();
            for (int i = 0; i <= segments; i++)
            {
                float ang = (leftToRight ? 1f - i / (float)segments : i / (float)segments) * Mathf.PI;
                list.Add(new Vector2(centreU + Mathf.Cos(ang) * radius, springV + Mathf.Sin(ang) * radius));
            }
            return list;
        }

        public Mesh ToMesh(string name)
        {
            var m = new Mesh { name = name, indexFormat = v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(t, 0);
            m.RecalculateTangents(); m.RecalculateBounds();
            return m;
        }
    }

    /// <summary>One <see cref="Geo"/> per material for a building part; emitted as one renderer per material.</summary>
    public sealed class GeoSet
    {
        public readonly Dictionary<Material, Geo> parts = new Dictionary<Material, Geo>();
        public readonly float tile;
        public GeoSet(float tile = 2f) { this.tile = tile; }
        public Geo this[Material m]
        {
            get
            {
                if (m == null) throw new System.ArgumentNullException(nameof(m));
                if (!parts.TryGetValue(m, out var g)) parts[m] = g = new Geo(tile);
                return g;
            }
        }
        public int Triangles { get { int s = 0; foreach (var p in parts.Values) s += p.Triangles; return s; } }
    }
}
#endif
