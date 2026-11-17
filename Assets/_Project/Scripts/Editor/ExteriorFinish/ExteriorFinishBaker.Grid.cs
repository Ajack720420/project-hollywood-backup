#if UNITY_EDITOR
using UnityEngine;

namespace ProjectHollywood.Editor.ExteriorFinish
{
    public static partial class ExteriorFinishBaker
    {
        // What "the outside of a house" means, decided by geometry and not by names: a surface that open air touches.
        // Every opaque triangle near the house (and its window glass and door leaves, which close their openings) is
        // rasterised into a 25 cm voxel grid, then:
        //   1. the open air is flooded from the sky down, through space that keeps `seal` voxels clear of every surface,
        //      so a doorway or window narrower than about a metre lets nothing in even with no leaf or glass in it;
        //   2. that air grows back to the surfaces, `growBack` steps through any free voxel, into window reveals, under
        //      sills and eaves, into the corners the first step kept away from;
        //   3. air under cover (anything solid above it) stays outdoors only within `coverReach` steps of air open to the
        //      sky: a porch, a loggia, a carport do; a hall behind a wide open archway does not, past its first metres.
        // The rooms, wall cavities and attics are what is left: their surfaces are never finished.
        sealed class OutdoorGrid
        {
            public readonly Bounds bounds;
            public readonly float cell;
            public readonly int nx, ny, nz;
            readonly Vector3 origin;
            readonly byte[] solid;
            byte[] outdoor;
            public int SolidCount, OutdoorCount, CoveredIndoor;

            public OutdoorGrid(Bounds b, float cellSize)
            {
                cell = cellSize; origin = b.min;
                nx = Mathf.Max(1, Mathf.CeilToInt(b.size.x / cell)); ny = Mathf.Max(1, Mathf.CeilToInt(b.size.y / cell)); nz = Mathf.Max(1, Mathf.CeilToInt(b.size.z / cell));
                bounds = new Bounds(); bounds.SetMinMax(origin, origin + new Vector3(nx, ny, nz) * cell);
                solid = new byte[nx * ny * nz];
            }

            public long Cells => (long)nx * ny * nz;
            int Index(int x, int y, int z) => x + nx * (y + ny * z);

            /// <summary>Marks every voxel the triangle touches.</summary>
            public void AddTriangle(Vector3 a, Vector3 b, Vector3 c)
            {
                var min = Vector3.Min(a, Vector3.Min(b, c)); var max = Vector3.Max(a, Vector3.Max(b, c));
                if (max.x < bounds.min.x || max.y < bounds.min.y || max.z < bounds.min.z || min.x > bounds.max.x || min.y > bounds.max.y || min.z > bounds.max.z) return;
                int x0 = Mathf.Clamp(Mathf.FloorToInt((min.x - origin.x) / cell), 0, nx - 1), x1 = Mathf.Clamp(Mathf.FloorToInt((max.x - origin.x) / cell), 0, nx - 1);
                int y0 = Mathf.Clamp(Mathf.FloorToInt((min.y - origin.y) / cell), 0, ny - 1), y1 = Mathf.Clamp(Mathf.FloorToInt((max.y - origin.y) / cell), 0, ny - 1);
                int z0 = Mathf.Clamp(Mathf.FloorToInt((min.z - origin.z) / cell), 0, nz - 1), z1 = Mathf.Clamp(Mathf.FloorToInt((max.z - origin.z) / cell), 0, nz - 1);
                if (x0 == x1 && y0 == y1 && z0 == z1) { solid[Index(x0, y0, z0)] = 1; return; }
                float h = cell * .5f + 1e-4f;
                // In the grid's own frame, so the overlap test works on small numbers.
                Vector3 la = a - origin, lb = b - origin, lc = c - origin;
                for (int z = z0; z <= z1; z++)
                    for (int y = y0; y <= y1; y++)
                        for (int x = x0; x <= x1; x++)
                        {
                            int i = Index(x, y, z);
                            if (solid[i] != 0) continue;
                            if (TriangleTouchesBox(new Vector3((x + .5f) * cell, (y + .5f) * cell, (z + .5f) * cell), h, la, lb, lc)) solid[i] = 1;
                        }
            }

            // Akenine-Moller's triangle/box overlap (separating axes: the box's three, the triangle's normal, nine edge crosses).
            internal static bool TriangleTouchesBox(Vector3 centre, float h, Vector3 a, Vector3 b, Vector3 c)
            {
                Vector3 v0 = a - centre, v1 = b - centre, v2 = c - centre;
                if (Mathf.Min(v0.x, Mathf.Min(v1.x, v2.x)) > h || Mathf.Max(v0.x, Mathf.Max(v1.x, v2.x)) < -h) return false;
                if (Mathf.Min(v0.y, Mathf.Min(v1.y, v2.y)) > h || Mathf.Max(v0.y, Mathf.Max(v1.y, v2.y)) < -h) return false;
                if (Mathf.Min(v0.z, Mathf.Min(v1.z, v2.z)) > h || Mathf.Max(v0.z, Mathf.Max(v1.z, v2.z)) < -h) return false;
                Vector3 e0 = v1 - v0, e1 = v2 - v1, e2 = v0 - v2;
                if (!AxisX(e0, v0, v2, h) || !AxisY(e0, v0, v2, h) || !AxisZ(e0, v0, v2, h)) return false;
                if (!AxisX(e1, v0, v2, h) || !AxisY(e1, v0, v2, h) || !AxisZ(e1, v0, v1, h)) return false;
                if (!AxisX(e2, v0, v1, h) || !AxisY(e2, v0, v1, h) || !AxisZ(e2, v1, v2, h)) return false;
                var n = Vector3.Cross(e0, e1);
                float d = Vector3.Dot(n, v0), r = h * (Mathf.Abs(n.x) + Mathf.Abs(n.y) + Mathf.Abs(n.z));
                return Mathf.Abs(d) <= r;
            }
            // Axis = (1,0,0) x e, (0,1,0) x e, (0,0,1) x e; p and q are the two corners that give the triangle's extent on it.
            static bool AxisX(Vector3 e, Vector3 p, Vector3 q, float h)
            {
                float a = e.z * p.y - e.y * p.z, b = e.z * q.y - e.y * q.z;
                float r = h * (Mathf.Abs(e.z) + Mathf.Abs(e.y));
                return !(Mathf.Min(a, b) > r || Mathf.Max(a, b) < -r);
            }
            static bool AxisY(Vector3 e, Vector3 p, Vector3 q, float h)
            {
                float a = -e.z * p.x + e.x * p.z, b = -e.z * q.x + e.x * q.z;
                float r = h * (Mathf.Abs(e.z) + Mathf.Abs(e.x));
                return !(Mathf.Min(a, b) > r || Mathf.Max(a, b) < -r);
            }
            static bool AxisZ(Vector3 e, Vector3 p, Vector3 q, float h)
            {
                float a = e.y * p.x - e.x * p.y, b = e.y * q.x - e.x * q.y;
                float r = h * (Mathf.Abs(e.y) + Mathf.Abs(e.x));
                return !(Mathf.Min(a, b) > r || Mathf.Max(a, b) < -r);
            }

            public void Solve(int seal, int growBack, int coverReach)
            {
                int n = solid.Length, sy = nx, sz = nx * ny;
                // Solid grown by `seal` voxels each way: three passes of a running maximum.
                var mark = (byte[])solid.Clone();
                var line = new byte[Mathf.Max(nx, Mathf.Max(ny, nz))];
                for (int z = 0; z < nz; z++) for (int y = 0; y < ny; y++) Grow(mark, Index(0, y, z), 1, nx, seal, line);
                for (int z = 0; z < nz; z++) for (int x = 0; x < nx; x++) Grow(mark, Index(x, 0, z), sy, ny, seal, line);
                for (int y = 0; y < ny; y++) for (int x = 0; x < nx; x++) Grow(mark, Index(x, y, 0), sz, nz, seal, line);

                outdoor = new byte[n];
                var queue = new int[n]; int head = 0, tail = 0;

                // 1. The open air, from the sky down.
                for (int z = 0; z < nz; z++)
                    for (int x = 0; x < nx; x++)
                    {
                        int i = Index(x, ny - 1, z);
                        if (mark[i] == 0) { outdoor[i] = 1; queue[tail++] = i; }
                    }
                while (head < tail)
                {
                    int i = queue[head++];
                    int x = i % nx, y = (i / nx) % ny, z = i / sz;
                    if (x > 0) Flood(i - 1); if (x < nx - 1) Flood(i + 1);
                    if (y > 0) Flood(i - sy); if (y < ny - 1) Flood(i + sy);
                    if (z > 0) Flood(i - sz); if (z < nz - 1) Flood(i + sz);
                }
                void Flood(int j) { if (mark[j] == 0 && outdoor[j] == 0) { outdoor[j] = 1; queue[tail++] = j; } }

                // 2. Back to the surfaces, a few steps through any free voxel.
                head = 0; tail = 0;
                for (int i = 0; i < n; i++) if (outdoor[i] != 0) queue[tail++] = i;
                for (int step = 0; step < growBack && head < tail; step++)
                {
                    int end = tail;
                    while (head < end)
                    {
                        int i = queue[head++];
                        int x = i % nx, y = (i / nx) % ny, z = i / sz;
                        if (x > 0) Spread(i - 1); if (x < nx - 1) Spread(i + 1);
                        if (y > 0) Spread(i - sy); if (y < ny - 1) Spread(i + sy);
                        if (z > 0) Spread(i - sz); if (z < nz - 1) Spread(i + sz);
                    }
                }
                void Spread(int j) { if (solid[j] == 0 && outdoor[j] == 0) { outdoor[j] = 1; queue[tail++] = j; } }

                // 3. Under cover: free air with something solid above it in the same column.
                var covered = mark;
                for (int z = 0; z < nz; z++)
                    for (int x = 0; x < nx; x++)
                    {
                        bool roofed = false;
                        for (int y = ny - 1; y >= 0; y--)
                        {
                            int i = Index(x, y, z);
                            if (solid[i] != 0) { roofed = true; covered[i] = 0; continue; }
                            covered[i] = (byte)(roofed ? 1 : 0);
                        }
                    }
                // ...stays outdoors only within reach of the open sky.
                var reached = new byte[n];
                head = 0; tail = 0;
                for (int i = 0; i < n; i++) if (outdoor[i] != 0 && covered[i] == 0) { reached[i] = 1; queue[tail++] = i; }
                for (int step = 0; step < coverReach && head < tail; step++)
                {
                    int end = tail;
                    while (head < end)
                    {
                        int i = queue[head++];
                        int x = i % nx, y = (i / nx) % ny, z = i / sz;
                        if (x > 0) Shelter(i - 1); if (x < nx - 1) Shelter(i + 1);
                        if (y > 0) Shelter(i - sy); if (y < ny - 1) Shelter(i + sy);
                        if (z > 0) Shelter(i - sz); if (z < nz - 1) Shelter(i + sz);
                    }
                }
                void Shelter(int j) { if (outdoor[j] != 0 && reached[j] == 0) { reached[j] = 1; queue[tail++] = j; } }

                SolidCount = 0; OutdoorCount = 0; CoveredIndoor = 0;
                for (int i = 0; i < n; i++)
                {
                    SolidCount += solid[i];
                    if (outdoor[i] != 0 && reached[i] == 0) { outdoor[i] = 2; CoveredIndoor++; }   // outdoor air, but under cover too far from the sky
                    if (outdoor[i] == 1) OutdoorCount++;
                }
            }

            static void Grow(byte[] data, int start, int stride, int count, int radius, byte[] line)
            {
                for (int i = 0; i < count; i++) line[i] = data[start + i * stride];
                int last = -1000000;
                for (int i = 0; i < count; i++) { if (line[i] != 0) last = i; if (i - last <= radius) data[start + i * stride] = 1; }
                last = 1000000;
                for (int i = count - 1; i >= 0; i--) { if (line[i] != 0) last = i; if (last - i <= radius) data[start + i * stride] = 1; }
            }

            public bool Contains(Vector3 p) => bounds.Contains(p);

            /// <summary>A level slice of the grid as a picture (north up): black solid, white outdoor air, purple indoor air, orange covered too far from the sky.</summary>
            public Color32[] Slice(float worldY, out int width, out int height)
            {
                width = nx; height = nz;
                int y = Mathf.Clamp(Mathf.FloorToInt((worldY - origin.y) / cell), 0, ny - 1);
                var pixels = new Color32[nx * nz];
                for (int z = 0; z < nz; z++)
                    for (int x = 0; x < nx; x++)
                    {
                        int i = Index(x, y, z);
                        pixels[x + z * nx] = solid[i] != 0 ? new Color32(0, 0, 0, 255) : outdoor[i] == 1 ? new Color32(235, 235, 235, 255)
                            : outdoor[i] == 2 ? new Color32(240, 150, 30, 255) : new Color32(140, 70, 160, 255);
                    }
                return pixels;
            }

            /// <summary>The voxel column over (x, z), top down, as runs: what a probe in the report shows.</summary>
            public string Column(float x, float z)
            {
                int cx = Mathf.Clamp(Mathf.FloorToInt((x - origin.x) / cell), 0, nx - 1), cz = Mathf.Clamp(Mathf.FloorToInt((z - origin.z) / cell), 0, nz - 1);
                var sb = new System.Text.StringBuilder();
                string last = null; float from = 0f;
                for (int y = ny - 1; y >= -1; y--)
                {
                    string state = y < 0 ? null : solid[Index(cx, y, cz)] != 0 ? "solid" : outdoor[Index(cx, y, cz)] == 1 ? "outdoor" : outdoor[Index(cx, y, cz)] == 2 ? "covered-far" : "indoor";
                    float top = origin.y + (y + 1) * cell;
                    if (state == last) continue;
                    if (last != null) sb.Append($"{from:F2}..{top:F2} {last} | ");
                    last = state; from = top;
                }
                return sb.ToString();
            }

            /// <summary>0 at the grid's sides, 1 from 1.75 m in: the finish fades out instead of stopping at a seam.</summary>
            public float EdgeFade(Vector3 p)
            {
                float d = Mathf.Min(Mathf.Min(p.x - bounds.min.x, bounds.max.x - p.x), Mathf.Min(p.z - bounds.min.z, bounds.max.z - p.z));
                return Mathf.Clamp01((d - .25f) / 1.5f);
            }

            /// <summary>
            /// Is the surface at <paramref name="p"/> facing <paramref name="n"/> an outdoor one? The nearest free voxel
            /// in front of the face decides: straight out from a wall that is the air beside it, and for the cheek of a
            /// pilaster or a window reveal (whose own normal runs along the wall) it is whichever side's air is closer.
            /// </summary>
            public bool Outdoor(Vector3 p, Vector3 n) => Classify(p, n) == Air.Outdoor;

            public enum Air { Outdoor, Indoor, CoveredFar, None }

            /// <summary>The air in front of the face: outdoors, indoors (never reached from the sky), covered and too far from the sky, or no free voxel at all.</summary>
            public Air Classify(Vector3 p, Vector3 n)
            {
                // Straight out along the normal first: the first free voxel within 75 cm decides. On a stair tread or a
                // slab's top that is the air above it, never a hollow under the next step.
                for (float d = cell * .3f; d <= .75f; d += cell * .5f)
                {
                    var m = p + n * d - origin;
                    int mx = Mathf.FloorToInt(m.x / cell), my = Mathf.FloorToInt(m.y / cell), mz = Mathf.FloorToInt(m.z / cell);
                    if (mx < 0 || my < 0 || mz < 0 || mx >= nx || my >= ny || mz >= nz) break;
                    int mi = Index(mx, my, mz);
                    if (solid[mi] != 0) continue;
                    return outdoor[mi] == 1 ? Air.Outdoor : outdoor[mi] == 2 ? Air.CoveredFar : Air.Indoor;
                }
                var q = p + n * (cell * .5f) - origin;
                int cx = Mathf.FloorToInt(q.x / cell), cy = Mathf.FloorToInt(q.y / cell), cz = Mathf.FloorToInt(q.z / cell);
                var local = p - origin;
                float best = float.MaxValue; var result = Air.None;
                for (int dz = -2; dz <= 2; dz++)
                {
                    int z = cz + dz; if (z < 0 || z >= nz) continue;
                    for (int dy = -2; dy <= 2; dy++)
                    {
                        int y = cy + dy; if (y < 0 || y >= ny) continue;
                        for (int dx = -2; dx <= 2; dx++)
                        {
                            int x = cx + dx; if (x < 0 || x >= nx) continue;
                            int i = Index(x, y, z);
                            if (solid[i] != 0) continue;
                            var centre = new Vector3((x + .5f) * cell, (y + .5f) * cell, (z + .5f) * cell);
                            if (Vector3.Dot(centre - local, n) < cell * .1f) continue;
                            float d = (centre - q).sqrMagnitude;
                            if (d < best) { best = d; result = outdoor[i] == 1 ? Air.Outdoor : outdoor[i] == 2 ? Air.CoveredFar : Air.Indoor; }
                        }
                    }
                }
                return result;
            }
        }
    }
}
#endif
