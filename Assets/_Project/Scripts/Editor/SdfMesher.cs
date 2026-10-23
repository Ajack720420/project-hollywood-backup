#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectHollywood.Editor
{
    // Meshes a signed-distance field (negative inside) with surface nets: one vertex per grid cell the surface crosses,
    // one quad per crossing grid edge. Normals come from the field's gradient (smooth); UVs are box-mapped in world metres
    // per triangle (triangles projected along the same axis share their vertices). Optionally splits the triangles into
    // submeshes (e.g. moss on the tops, stone on the sides). Used by the grotto and the woodland boulders.
    public static class SdfMesher
    {
        public static Mesh Build(string name, Func<Vector3, float> sdf, Vector3 min, Vector3 max, float cell, Vector3 worldOffset, float tile,
            Func<Vector3, Vector3, int> submeshOf = null, int submeshes = 1)
        {
            int nx = Mathf.CeilToInt((max.x - min.x) / cell) + 1, ny = Mathf.CeilToInt((max.y - min.y) / cell) + 1, nz = Mathf.CeilToInt((max.z - min.z) / cell) + 1;
            var v = new float[nx, ny, nz];
            for (int i = 0; i < nx; i++) for (int j = 0; j < ny; j++) for (int k = 0; k < nz; k++) v[i, j, k] = sdf(min + new Vector3(i, j, k) * cell);
            var index = new int[nx, ny, nz];
            var verts = new List<Vector3>();
            for (int i = 0; i < nx - 1; i++) for (int j = 0; j < ny - 1; j++) for (int k = 0; k < nz - 1; k++)
            {
                index[i, j, k] = -1;
                int inside = 0;
                for (int c = 0; c < 8; c++) if (v[i + (c & 1), j + (c >> 1 & 1), k + (c >> 2 & 1)] < 0) inside++;
                if (inside == 0 || inside == 8) continue;
                Vector3 sum = Vector3.zero; int n = 0;
                for (int c = 0; c < 8; c++)
                    for (int axis = 0; axis < 3; axis++)
                    {
                        if ((c >> axis & 1) != 0) continue;
                        int c2 = c | 1 << axis;
                        float a = v[i + (c & 1), j + (c >> 1 & 1), k + (c >> 2 & 1)], b = v[i + (c2 & 1), j + (c2 >> 1 & 1), k + (c2 >> 2 & 1)];
                        if ((a < 0) == (b < 0)) continue;
                        sum += Vector3.Lerp(new Vector3(c & 1, c >> 1 & 1, c >> 2 & 1), new Vector3(c2 & 1, c2 >> 1 & 1, c2 >> 2 & 1), a / (a - b)); n++;
                    }
                index[i, j, k] = verts.Count;
                verts.Add(min + (new Vector3(i, j, k) + sum / n) * cell);
            }
            var quads = new List<int>();
            void Quad(int a, int b, int c, int d) { if (a < 0 || b < 0 || c < 0 || d < 0) return; quads.Add(a); quads.Add(b); quads.Add(c); quads.Add(d); }
            for (int i = 0; i < nx - 1; i++) for (int j = 1; j < ny - 1; j++) for (int k = 1; k < nz - 1; k++)
                if ((v[i, j, k] < 0) != (v[i + 1, j, k] < 0)) Quad(index[i, j - 1, k - 1], index[i, j, k - 1], index[i, j, k], index[i, j - 1, k]);
            for (int i = 1; i < nx - 1; i++) for (int j = 0; j < ny - 1; j++) for (int k = 1; k < nz - 1; k++)
                if ((v[i, j, k] < 0) != (v[i, j + 1, k] < 0)) Quad(index[i - 1, j, k - 1], index[i, j, k - 1], index[i, j, k], index[i - 1, j, k]);
            for (int i = 1; i < nx - 1; i++) for (int j = 1; j < ny - 1; j++) for (int k = 0; k < nz - 1; k++)
                if ((v[i, j, k] < 0) != (v[i, j, k + 1] < 0)) Quad(index[i - 1, j - 1, k], index[i, j - 1, k], index[i, j, k], index[i - 1, j, k]);

            const float e = .04f;
            var normals = new Vector3[verts.Count];
            for (int i = 0; i < verts.Count; i++)
            {
                var p = verts[i];
                normals[i] = new Vector3(sdf(p + Vector3.right * e) - sdf(p - Vector3.right * e), sdf(p + Vector3.up * e) - sdf(p - Vector3.up * e),
                    sdf(p + Vector3.forward * e) - sdf(p - Vector3.forward * e)).normalized;
            }
            var outV = new List<Vector3>(); var outN = new List<Vector3>(); var outUv = new List<Vector2>();
            var tris = new List<int>[Math.Max(1, submeshes)];
            for (int s = 0; s < tris.Length; s++) tris[s] = new List<int>();
            var shared = new Dictionary<long, int>();
            void Tri(int a, int b, int c)
            {
                Vector3 pa = verts[a], pb = verts[b], pc = verts[c];
                Vector3 face = Vector3.Cross(pb - pa, pc - pa);
                if (face.sqrMagnitude < 1e-12f) return;
                if (Vector3.Dot(face, normals[a] + normals[b] + normals[c]) < 0) { (b, c) = (c, b); (pb, pc) = (pc, pb); face = -face; }
                Vector3 f = new Vector3(Mathf.Abs(face.x), Mathf.Abs(face.y), Mathf.Abs(face.z));
                int axis = f.y >= f.x && f.y >= f.z ? 1 : f.x >= f.z ? 0 : 2;
                int sub = submeshOf == null ? 0 : Mathf.Clamp(submeshOf((pa + pb + pc) / 3f, face.normalized), 0, tris.Length - 1);
                int Out(Vector3 p, int idx)
                {
                    long key = ((long)idx * 3 + axis) * 8 + sub;
                    if (shared.TryGetValue(key, out int o)) return o;
                    var w = p + worldOffset;
                    outV.Add(p); outN.Add(normals[idx]);
                    outUv.Add(axis == 1 ? new Vector2(w.x, w.z) / tile : axis == 0 ? new Vector2(w.z, w.y) / tile : new Vector2(w.x, w.y) / tile);
                    shared[key] = outV.Count - 1; return outV.Count - 1;
                }
                tris[sub].Add(Out(pa, a)); tris[sub].Add(Out(pb, b)); tris[sub].Add(Out(pc, c));
            }
            for (int q = 0; q < quads.Count; q += 4)
            {
                int a = quads[q], b = quads[q + 1], c = quads[q + 2], d = quads[q + 3];
                if ((verts[a] - verts[c]).sqrMagnitude <= (verts[b] - verts[d]).sqrMagnitude) { Tri(a, b, c); Tri(a, c, d); }
                else { Tri(a, b, d); Tri(b, c, d); }
            }
            var mesh = new Mesh { name = name, indexFormat = outV.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(outV); mesh.SetNormals(outN); mesh.SetUVs(0, outUv);
            mesh.subMeshCount = tris.Length;
            for (int s = 0; s < tris.Length; s++) mesh.SetTriangles(tris[s], s);
            mesh.RecalculateBounds(); mesh.RecalculateTangents();
            return mesh;
        }

        // Value noise for rock surfaces (deterministic, no textures).
        public static float Hash(int x, int y, int z) { unchecked { int h = x * 374761393 + y * 668265263 + z * 1274126177; h = (h ^ (h >> 13)) * 1274126177; return ((h ^ (h >> 16)) & 0xffffff) / 16777215f; } }
        public static float Value(Vector3 p)
        {
            int x = Mathf.FloorToInt(p.x), y = Mathf.FloorToInt(p.y), z = Mathf.FloorToInt(p.z);
            float fx = p.x - x, fy = p.y - y, fz = p.z - z;
            fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy); fz = fz * fz * (3 - 2 * fz);
            float L(int dx, int dy, int dz) => Hash(x + dx, y + dy, z + dz);
            return Mathf.Lerp(Mathf.Lerp(Mathf.Lerp(L(0, 0, 0), L(1, 0, 0), fx), Mathf.Lerp(L(0, 1, 0), L(1, 1, 0), fx), fy),
                Mathf.Lerp(Mathf.Lerp(L(0, 0, 1), L(1, 0, 1), fx), Mathf.Lerp(L(0, 1, 1), L(1, 1, 1), fx), fy), fz);
        }
        public static float Fbm(Vector3 p, int octaves)
        {
            float sum = 0, amp = .5f, norm = 0;
            for (int i = 0; i < octaves; i++) { sum += Value(p) * amp; norm += amp; p = p * 2.03f + new Vector3(17.1f, 3.7f, 9.3f); amp *= .5f; }
            return sum / norm;
        }
        public static float Ellipsoid(Vector3 p, Vector3 c, Vector3 r)
        {
            Vector3 q = p - c;
            float k0 = new Vector3(q.x / r.x, q.y / r.y, q.z / r.z).magnitude, k1 = new Vector3(q.x / (r.x * r.x), q.y / (r.y * r.y), q.z / (r.z * r.z)).magnitude;
            return k1 > 1e-6f ? k0 * (k0 - 1f) / k1 : -Mathf.Min(r.x, Mathf.Min(r.y, r.z));
        }
        public static float SmoothMin(float a, float b, float k) { float h = Mathf.Clamp01(.5f + .5f * (b - a) / k); return Mathf.Lerp(b, a, h) - k * h * (1f - h); }
    }
}
#endif
