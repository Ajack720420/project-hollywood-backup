#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using Road = ProjectHollywood.Editor.RoadNetwork.DetroitRoadLayout.Road;

namespace ProjectHollywood.Editor.RoadNetwork
{
    // Turns the road plan (DetroitRoadLayout) into meshes: the asphalt, cut-out copies of the slabs the roads now cross,
    // curbs swept along the road edges, concrete walks and paint.
    public static class DetroitRoadMeshes
    {
        public sealed class Soup
        {
            readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>();
            readonly List<Vector2> uv = new List<Vector2>(); readonly List<Color> c = new List<Color>(); readonly List<int> t = new List<int>();
            readonly Dictionary<(int, int), int> welded = new Dictionary<(int, int), int>();
            public int Triangles => t.Count / 3;

            public int Add(Vector3 p, Vector3 normal, Vector2 at, Color colour) { v.Add(p); n.Add(normal); uv.Add(at); c.Add(colour); return v.Count - 1; }
            // One vertex per place on a level sheet.
            public int Weld(Vector2 p, Func<Vector3> position, Func<Vector3> normal, Vector2 at)
            {
                var key = (Mathf.RoundToInt(p.x * 2000), Mathf.RoundToInt(p.y * 2000));
                if (!welded.TryGetValue(key, out int i)) welded[key] = i = Add(position(), normal(), at, Color.clear);
                return i;
            }
            public void Tri(int a, int b, int d) { t.Add(a); t.Add(b); t.Add(d); }
            // a, b, c, d clockwise seen from the front.
            public void Quad(Vector3 a, Vector3 b, Vector3 d, Vector3 e, Func<Vector3, Vector2> at, Color colour) => Quad(a, b, d, e, at(a), at(b), at(d), at(e), colour);
            public void Quad(Vector3 a, Vector3 b, Vector3 d, Vector3 e, Vector2 ua, Vector2 ub, Vector2 ud, Vector2 ue, Color colour)
            {
                var normal = Vector3.Cross(b - a, d - a); if (normal.sqrMagnitude < 1e-12f) normal = Vector3.Cross(d - a, e - a);
                if (normal.sqrMagnitude < 1e-12f) return;
                normal.Normalize();
                int i = Add(a, normal, ua, colour); Add(b, normal, ub, colour); Add(d, normal, ud, colour); Add(e, normal, ue, colour);
                Tri(i, i + 1, i + 2); Tri(i, i + 2, i + 3);
            }
            public Mesh ToMesh(string name)
            {
                var m = new Mesh { name = name, indexFormat = v.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetColors(c); m.SetTriangles(t, 0); m.RecalculateTangents(); m.RecalculateBounds(); m.Optimize();
                return m;
            }
        }

        static Vector2 Metric(Vector3 p) => new Vector2(p.x, p.z);

        // ---------------------------------------------------------------- marching squares
        // Triangles of the region where the distance is negative (clockwise from above), and its outline as directed loops
        // with the region on the right. Where a whole 2 m block lies inside, one fan covers it, with the fine vertices only on
        // the sides that meet fine cells, so nothing cracks.
        public static List<List<Vector2>> March(Func<float, float, float> distance, Rect area, float cell, Action<Vector2, Vector2, Vector2> triangle)
        {
            // Off the whole metres the plan is drawn on, so no corner ever sits exactly on an edge.
            float x0 = area.xMin - .13f, z0 = area.yMin - .17f;
            int nx = Mathf.CeilToInt((area.xMax - x0) / cell) + 1, nz = Mathf.CeilToInt((area.yMax - z0) / cell) + 1;
            var d = new float[nx + 1, nz + 1];
            for (int i = 0; i <= nx; i++) for (int j = 0; j <= nz; j++) d[i, j] = distance(x0 + i * cell, z0 + j * cell);
            Vector2 P(int i, int j) => new Vector2(x0 + i * cell, z0 + j * cell);
            Vector2 Cross(int i, int j, int k, int l)
            {
                if (i > k || j > l) { (i, k) = (k, i); (j, l) = (l, j); }
                return Vector2.Lerp(P(i, j), P(k, l), d[i, j] / (d[i, j] - d[k, l]));
            }
            (int, int) Key(Vector2 p) => (Mathf.RoundToInt(p.x * 5000), Mathf.RoundToInt(p.y * 5000));
            var next = new Dictionary<(int, int), (Vector2 from, Vector2 to)>();
            var corner = new (int i, int j)[] { (0, 0), (0, 1), (1, 1), (1, 0) };
            var poly = new List<Vector2>(8); var exits = new List<int>(4);
            const int block = 4; int bx = nx / block, bz = nz / block; var full = new bool[bx, bz];
            for (int i = 0; i < bx; i++) for (int j = 0; j < bz; j++)
            {
                bool all = true;
                for (int k = 0; k <= block && all; k++) for (int l = 0; l <= block && all; l++) all = d[i * block + k, j * block + l] < 0;
                full[i, j] = all;
            }
            bool Full(int i, int j) => i >= 0 && j >= 0 && i < bx && j < bz && full[i, j];
            var rim = new List<Vector2>(16);
            for (int i = 0; i < bx; i++) for (int j = 0; j < bz; j++)
            {
                if (!full[i, j]) continue; int a = i * block, b = j * block; rim.Clear();
                void Side(int x, int z, int dx, int dz, bool plain) { rim.Add(P(x, z)); if (!plain) for (int k = 1; k < block; k++) rim.Add(P(x + dx * k, z + dz * k)); }
                Side(a, b, 0, 1, Full(i - 1, j)); Side(a, b + block, 1, 0, Full(i, j + 1)); Side(a + block, b + block, 0, -1, Full(i + 1, j)); Side(a + block, b, -1, 0, Full(i, j - 1));
                var middle = P(a + block / 2, b + block / 2);
                for (int k = 0; k < rim.Count; k++) triangle?.Invoke(middle, rim[k], rim[(k + 1) % rim.Count]);
            }
            for (int i = 0; i < nx; i++) for (int j = 0; j < nz; j++)
            {
                if (Full(i / block, j / block)) continue;
                poly.Clear(); exits.Clear();
                for (int k = 0; k < 4; k++)
                {
                    int ai = i + corner[k].i, aj = j + corner[k].j, bi = i + corner[(k + 1) % 4].i, bj = j + corner[(k + 1) % 4].j;
                    bool a = d[ai, aj] < 0, b = d[bi, bj] < 0;
                    if (a) poly.Add(P(ai, aj));
                    if (a != b) { if (a) exits.Add(poly.Count); poly.Add(Cross(ai, aj, bi, bj)); }
                }
                if (poly.Count < 3) continue;
                for (int k = 1; k < poly.Count - 1; k++) triangle?.Invoke(poly[0], poly[k], poly[k + 1]);
                foreach (int e in exits) { var from = poly[e]; var to = poly[(e + 1) % poly.Count]; if ((from - to).sqrMagnitude > 1e-10f) next[Key(from)] = (from, to); }
            }
            var loops = new List<List<Vector2>>(); var starts = new HashSet<(int, int)>(next.Keys);
            while (starts.Count > 0)
            {
                var first = starts.First(); var at = first; var loop = new List<Vector2>();
                while (starts.Remove(at)) { var step = next[at]; loop.Add(step.from); at = Key(step.to); }
                if (loop.Count > 3) loops.Add(loop);
            }
            return loops;
        }

        // ---------------------------------------------------------------- asphalt
        public static readonly Rect Area = Rect.MinMaxRect(-130, -58, 170, 76);

        // One mesh per 24 m of each road (and one per rounded junction corner), so every piece is shaped like road: the lamp
        // reflections on wet asphalt are clipped to the pieces' bounds.
        public static Dictionary<string, Soup> Asphalt(Func<Vector2, Vector2> uv, out List<List<Vector2>> edges)
        {
            var pieces = new Dictionary<string, Soup>();
            string Piece(Vector2 p)
            {
                DetroitRoadLayout.Distance(p.x, p.y, out var road);
                bool along = road == Road.West || road == Road.Spur || road == Road.Drive;
                if (road == Road.Corner) return $"Corner {DetroitRoadLayout.CornerAt(p)}";
                return $"{road} {Mathf.FloorToInt((along ? p.y : p.x) / 24f)}";
            }
            Vector3 Position(Vector2 p) => new Vector3(p.x, DetroitRoadLayout.Height(p.x, p.y), p.y);
            Vector3 Normal(Vector2 p)
            {
                const float e = .25f;
                float dx = DetroitRoadLayout.Height(p.x + e, p.y) - DetroitRoadLayout.Height(p.x - e, p.y);
                float dz = Mathf.Abs(p.x) < 3 && p.y > 44f ? DetroitRoadLayout.Height(p.x, p.y + e) - DetroitRoadLayout.Height(p.x, p.y - e) : 0;
                return new Vector3(-dx, 2 * e, -dz).normalized;
            }
            edges = March(DetroitRoadLayout.Distance, Area, .5f, (a, b, c) =>
            {
                string key = Piece((a + b + c) / 3);
                if (!pieces.TryGetValue(key, out var s)) pieces[key] = s = new Soup();
                int W(Vector2 p) => s.Weld(p, () => Position(p), () => Normal(p), uv(p));
                s.Tri(W(a), W(b), W(c));
            });
            // The sides of the slab, down into the ground.
            foreach (var loop in edges)
                for (int i = 0; i < loop.Count; i++)
                {
                    Vector2 a = loop[i], b = loop[(i + 1) % loop.Count]; string key = Piece((a + b) * .5f);
                    if (!pieces.TryGetValue(key, out var s)) continue;
                    Vector3 pa = Position(a), pb = Position(b), down = Vector3.down * .09f;
                    s.Quad(pb, pa, pa + down, pb + down, q => uv(new Vector2(q.x + q.y, q.z + q.y)), Color.clear);
                }
            return pieces;
        }

        // A level slab (rectangle) with the roads cut out of it.
        public static Soup CutSlab(Rect r, float top, float uvMetres)
        {
            var soup = new Soup();
            float D(float x, float z) => Mathf.Max(Mathf.Max(r.xMin - x, x - r.xMax, Mathf.Max(r.yMin - z, z - r.yMax)), -DetroitRoadLayout.Distance(x, z));
            Vector2 Uv(Vector2 p) => (p - r.min) / uvMetres;
            Vector3 At(Vector2 p) => new Vector3(p.x, top, p.y);
            var edges = March(D, new Rect(r.x - .6f, r.y - .6f, r.width + 1.2f, r.height + 1.2f), .5f, (a, b, c) =>
            {
                int W(Vector2 p) => soup.Weld(p, () => At(p), () => Vector3.up, Uv(p));
                soup.Tri(W(a), W(b), W(c));
            });
            foreach (var loop in edges)
                for (int i = 0; i < loop.Count; i++)
                {
                    Vector3 pa = At(loop[i]), pb = At(loop[(i + 1) % loop.Count]), down = Vector3.down * .08f;
                    soup.Quad(pb, pa, pa + down, pb + down, q => Uv(new Vector2(q.x + q.y, q.z + q.y)), Color.clear);
                }
            return soup;
        }

        // ---------------------------------------------------------------- curbs
        struct Station { public Vector2 p; public float s, raw, h; public bool old; }

        // The old street's curb and gutter section, swept along the road edges wherever the plan has one; the height eases
        // over 70 cm where it changes or stops. One mesh per 24 m cell.
        public static Dictionary<(int, int), Soup> Curbs(List<List<Vector2>> edges, out float metres)
        {
            var cells = new Dictionary<(int, int), Soup>(); metres = 0;
            foreach (var loop in edges)
            {
                var line = Stations(loop);
                for (int i = 0; i < line.Count - 1; i++)
                {
                    var a = line[i]; var b = line[i + 1];
                    if (a.old || b.old || Mathf.Max(a.h, b.h) < .0045f || b.s - a.s < 1e-4f) continue;
                    var mid = (a.p + b.p) * .5f; var key = (Mathf.FloorToInt(mid.x / 24f), Mathf.FloorToInt(mid.y / 24f));
                    if (!cells.TryGetValue(key, out var soup)) cells[key] = soup = new Soup();
                    metres += b.s - a.s;
                    // Each 1.5 m pour a slightly different grey; dirt gathers in the gutter and on the face.
                    float pour = .02f + .07f * Mathf.Abs(Mathf.Sin(Mathf.Floor((a.s + b.s) * .5f / 1.5f) * 12.9898f + loop[0].x));
                    var sa = Section(a); var sb = Section(b);
                    float across = 0;
                    for (int k = 0; k < sa.Length - 1; k++)
                    {
                        float shade = pour + (k == 0 ? .07f : k < 3 ? .12f : 0), wide = across + Vector3.Distance(sa[k], sa[k + 1]);
                        soup.Quad(sa[k], sa[k + 1], sb[k + 1], sb[k], new Vector2(a.s, across), new Vector2(a.s, wide), new Vector2(b.s, wide), new Vector2(b.s, across), new Color(0, shade, 0, 1));
                        across = wide;
                    }
                }
            }
            return cells;
        }

        static Vector3[] Section(Station st)
        {
            var n = DetroitRoadLayout.Outward(st.p); float h = Mathf.Max(st.h, .006f), y0 = DetroitRoadLayout.Height(st.p.x, st.p.y) - DetroitRoadLayout.RoadTop;
            Vector3 At(float off, float y) { var p = st.p + n * off; return new Vector3(p.x, y0 + y, p.y); }
            return new[] { At(-.27f, -.005f), At(-.06f, .003f), At(-.05f, Mathf.Max(.005f, h - .018f)), At(-.035f, Mathf.Max(.0055f, h - .004f)),
                At(-.015f, h), At(.12f, h), At(.14f, Mathf.Max(0, h - .013f)), At(.14f, -.06f) };
        }

        static List<Station> Stations(List<Vector2> loop)
        {
            // Everything that matters along the edge: bends, each 1.5 m pour, and exactly where the old curbs take over.
            var pts = new List<Vector2>();
            for (int i = 0; i < loop.Count; i++)
            {
                Vector2 a = loop[i], b = loop[(i + 1) % loop.Count]; pts.Add(a);
                foreach (float x in new[] { -46f, 46f })
                    if ((a.x - x) * (b.x - x) < 0 && Mathf.Abs(a.y) < 6f)
                    {
                        var at = Vector2.Lerp(a, b, (x - a.x) / (b.x - a.x));
                        var inside = new Vector2(x * .99998f, at.y); var outside = new Vector2(x * 1.00002f, at.y);
                        if (Mathf.Abs(a.x) > 46f) { pts.Add(outside); pts.Add(inside); } else { pts.Add(inside); pts.Add(outside); }
                    }
            }
            pts.Add(loop[0]);
            var line = new List<Station>(); float s = 0; float nextPour = 1.5f;
            for (int i = 0; i < pts.Count; i++)
            {
                if (i > 0)
                {
                    float len = Vector2.Distance(pts[i - 1], pts[i]);
                    while (nextPour < s + len - .02f) { line.Add(Make(Vector2.Lerp(pts[i - 1], pts[i], (nextPour - s) / len), nextPour)); nextPour += 1.5f; }
                    s += len;
                }
                line.Add(Make(pts[i], s));
            }
            const float slope = .11f / .7f;
            var eased = new List<Station>(line.Count);
            for (int i = 0; i < line.Count; i++)
            {
                var st = line[i]; float h = st.raw;
                for (int dir = -1; dir <= 1; dir += 2)
                    for (int j = i + dir; j >= 0 && j < line.Count && Mathf.Abs(line[j].s - st.s) < .75f; j += dir)
                        if (!line[j].old) h = Mathf.Min(h, line[j].raw + Mathf.Abs(line[j].s - st.s) * slope);
                st.h = h; eased.Add(st);
            }
            // Straight runs need only their pour joints.
            var kept = new List<Station>();
            for (int i = 0; i < eased.Count; i++)
            {
                if (i > 0 && i < eased.Count - 1 && kept.Count > 0)
                {
                    var a = kept[kept.Count - 1]; var st = eased[i]; var b = eased[i + 1];
                    bool joint = Mathf.Abs(st.s / 1.5f - Mathf.Round(st.s / 1.5f)) < .001f;
                    bool level = Mathf.Abs(st.h - a.h) < .0005f && Mathf.Abs(b.h - st.h) < .0005f && a.old == st.old && b.old == st.old;
                    float bend = Mathf.Abs((st.p.x - a.p.x) * (b.p.y - a.p.y) - (st.p.y - a.p.y) * (b.p.x - a.p.x)) / Mathf.Max(.01f, Vector2.Distance(a.p, b.p));
                    if (!joint && level && bend < .0012f) continue;
                }
                kept.Add(eased[i]);
            }
            return kept;
        }

        static Station Make(Vector2 p, float s)
        {
            float raw = DetroitRoadLayout.Curb(p);
            return new Station { p = p, s = s, raw = float.IsNaN(raw) ? 0 : raw, old = float.IsNaN(raw) };
        }

        // ---------------------------------------------------------------- walks
        // Concrete walk slabs with dark joints, broken every `pitch` metres; the last slabs are cut to fit.
        public static void Walk(Soup soup, Rect r, float pitchX, float pitchZ, Func<float, float, float> top, int seed)
        {
            int nx = Mathf.Max(1, Mathf.RoundToInt(r.width / pitchX)), nz = Mathf.Max(1, Mathf.RoundToInt(r.height / pitchZ));
            for (int i = 0; i < nx; i++) for (int j = 0; j < nz; j++)
            {
                var a = new Vector2(r.xMin + r.width * i / nx + .003f, r.yMin + r.height * j / nz + .003f);
                var b = new Vector2(r.xMin + r.width * (i + 1) / nx - .003f, r.yMin + r.height * (j + 1) / nz - .003f);
                float shade = .03f + .06f * Mathf.Abs(Mathf.Sin((i * 7 + j * 13 + seed) * 12.9898f));
                var light = new Color(0, shade, 0, 1); var dark = new Color(0, shade + .22f, 0, 1);
                Vector3 V(float x, float z, float drop) => new Vector3(x, top(x, z) - drop, z);
                const float e = .02f;
                // Flat face, a rounded-off rim that takes the dirt, and the sides.
                Vector3[] inner = { V(a.x + e, a.y + e, 0), V(a.x + e, b.y - e, 0), V(b.x - e, b.y - e, 0), V(b.x - e, a.y + e, 0) };
                Vector3[] outer = { V(a.x, a.y, .007f), V(a.x, b.y, .007f), V(b.x, b.y, .007f), V(b.x, a.y, .007f) };
                soup.Quad(inner[0], inner[1], inner[2], inner[3], Metric, light);
                for (int k = 0; k < 4; k++)
                {
                    int m = (k + 1) % 4;
                    soup.Quad(outer[k], outer[m], inner[m], inner[k], Metric, dark);
                    soup.Quad(outer[m], outer[k], outer[k] + Vector3.down * .07f, outer[m] + Vector3.down * .07f, q => new Vector2(q.x + q.z, q.y), dark);
                }
            }
        }

        // ---------------------------------------------------------------- paint
        // A painted rectangle lying on the road, following its height.
        public static void Paint(Soup soup, float x0, float x1, float z0, float z1)
        {
            int nx = Mathf.Max(1, Mathf.CeilToInt((x1 - x0) / 1.5f)); const float lift = .0075f;
            Vector3 V(float x, float z) => new Vector3(x, Mathf.Max(DetroitRoadLayout.Height(x, z), DetroitRoadLayout.RoadTop) + lift, z);
            for (int i = 0; i < nx; i++)
            {
                float a = Mathf.Lerp(x0, x1, i / (float)nx), b = Mathf.Lerp(x0, x1, (i + 1f) / nx);
                soup.Quad(V(a, z0), V(a, z1), V(b, z1), V(b, z0), Metric, Color.clear);
            }
        }
    }
}
#endif
