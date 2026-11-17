#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectHollywood.Editor.ExteriorFinish
{
    public static partial class ExteriorFinishBaker
    {
        // A wall in these maps is often two triangles, and a vertex colour says only as much as there are vertices. So the
        // bake grows the mesh where, and only where, the finish needs it: every edge long enough to split is measured at
        // its midpoint (every big triangle at its centre too), and where the true value differs from what the two ends
        // would blend to, the edge is split there. A flat open wall stays two triangles; the foot of it, the band under an
        // eave, the run below a sill and an inside corner get the vertices that carry their gradients.
        //
        // Splits are decided per geometric edge (its two end positions in the world), not per triangle, and every
        // triangle that touches a marked edge is cut with a template that uses the same midpoint. So the refined surface
        // has no T-junctions, across UV and hard-normal seams or between two meshes that share an edge: no cracks to
        // sparkle. Midpoints sit exactly on the old triangles, so the silhouette and the shading do not move.

        /// <summary>An edge at or under this length (metres) is never split, so the smallest edge made is half of it.</summary>
        const float MinSplitEdge = .4f;
        /// <summary>An edge over this length is always split: a baseline the measurements can then refine.</summary>
        const float ForceSplitEdge = 2.6f;
        /// <summary>How far (0..1) a midpoint may sit from the blend of its ends before the edge is split.</summary>
        const float Tolerance = .09f;
        const int MaxPasses = 7;

        sealed class WorkMesh
        {
            public MeshRenderer renderer; public MeshFilter filter; public Mesh source; public string path;
            public Material[] materials; public bool[] finishSub; public Kind?[] kinds;
            public List<Vector3> pos = new List<Vector3>(), nrm = new List<Vector3>(), wpos = new List<Vector3>(), wnrm = new List<Vector3>();
            public List<Vector4> tan;
            public readonly List<Vector4>[] uv = new List<Vector4>[8]; public readonly int[] uvDim = new int[8];
            /// <summary>Measured finish: x sky (1 = clear), y run-off, z splash grime, w corner tightness.</summary>
            public List<Vector4> val = new List<Vector4>();
            /// <summary>1 where the vertex takes the finish (an outdoor surface of a finished material), 0 where it stays plain.</summary>
            public List<byte> finished = new List<byte>();
            public List<int>[] tris;
            public int sourceVertices, sourceTriangles, finishedAtStart, usedAtStart, indoorAir, coveredFar, noAir, raysIndoor, outsideGrids;
            public bool stopRefining;

            public int Triangles => tris.Sum(t => t.Count / 3);

            public static WorkMesh Load(MeshRenderer renderer, Mesh mesh, Kind?[] kinds, string path, out string problem)
            {
                problem = null;
                if (mesh.blendShapeCount > 0) { problem = "blend shapes"; return null; }
                if (mesh.HasVertexAttribute(VertexAttribute.BlendWeight)) { problem = "skinned"; return null; }
                var w = new WorkMesh { renderer = renderer, filter = renderer.GetComponent<MeshFilter>(), source = mesh, path = path, materials = renderer.sharedMaterials, kinds = kinds };
                w.finishSub = new bool[mesh.subMeshCount];
                for (int s = 0; s < w.finishSub.Length && s < kinds.Length; s++) w.finishSub[s] = kinds[s].HasValue;
                mesh.GetVertices(w.pos); mesh.GetNormals(w.nrm);
                if (w.pos.Count == 0) { problem = "empty mesh"; return null; }
                if (w.nrm.Count != w.pos.Count) { problem = "no normals"; return null; }
                var tangents = new List<Vector4>(); mesh.GetTangents(tangents);
                if (tangents.Count == w.pos.Count) w.tan = tangents;
                for (int c = 0; c < 8; c++)
                {
                    w.uvDim[c] = mesh.GetVertexAttributeDimension(VertexAttribute.TexCoord0 + c);
                    if (w.uvDim[c] <= 0) continue;
                    w.uv[c] = new List<Vector4>(); mesh.GetUVs(c, w.uv[c]);
                    if (w.uv[c].Count != w.pos.Count) { w.uv[c] = null; w.uvDim[c] = 0; }
                }
                w.tris = new List<int>[mesh.subMeshCount];
                for (int s = 0; s < mesh.subMeshCount; s++)
                {
                    if (mesh.GetTopology(s) != MeshTopology.Triangles) { problem = "not a triangle mesh"; return null; }
                    w.tris[s] = new List<int>(mesh.GetTriangles(s));
                }
                var toWorld = renderer.localToWorldMatrix; var normalToWorld = toWorld.inverse.transpose;
                for (int i = 0; i < w.pos.Count; i++)
                {
                    w.wpos.Add(toWorld.MultiplyPoint3x4(w.pos[i]));
                    var n = normalToWorld.MultiplyVector(w.nrm[i]); float length = n.magnitude;
                    w.wnrm.Add(length > 1e-6f ? n / length : Vector3.up);
                    w.val.Add(Plain); w.finished.Add(0);
                }
                w.sourceVertices = w.pos.Count; w.sourceTriangles = w.Triangles;
                return w;
            }

            public int AddMidpoint(int i, int j, Vector4 value, byte isFinished)
            {
                int k = pos.Count;
                pos.Add((pos[i] + pos[j]) * .5f);
                var n = nrm[i] + nrm[j]; nrm.Add(n.sqrMagnitude > 1e-8f ? n.normalized : nrm[i]);
                if (tan != null)
                {
                    var t = new Vector3(tan[i].x + tan[j].x, tan[i].y + tan[j].y, tan[i].z + tan[j].z);
                    t = t.sqrMagnitude > 1e-8f ? t.normalized : new Vector3(tan[i].x, tan[i].y, tan[i].z);
                    tan.Add(new Vector4(t.x, t.y, t.z, tan[i].w));
                }
                for (int c = 0; c < 8; c++) if (uv[c] != null) uv[c].Add((uv[c][i] + uv[c][j]) * .5f);
                wpos.Add((wpos[i] + wpos[j]) * .5f);
                var wn = wnrm[i] + wnrm[j]; wnrm.Add(wn.sqrMagnitude > 1e-8f ? wn.normalized : wnrm[i]);
                val.Add(value); finished.Add(isFinished);
                return k;
            }

            /// <summary>Vertices of finished submeshes that took the finish, per submesh.</summary>
            public int[] FinishedPerSubmesh()
            {
                var counts = new int[tris.Length];
                for (int s = 0; s < tris.Length; s++)
                {
                    if (!finishSub[s]) continue;
                    var t = tris[s];
                    for (int k = 0; k < t.Count; k++) if (finished[t[k]] != 0) counts[s]++;
                }
                return counts;
            }

            public Mesh Build()
            {
                var mesh = new Mesh { name = source.name + " (exterior finish)", indexFormat = pos.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                mesh.SetVertices(pos); mesh.SetNormals(nrm);
                if (tan != null) mesh.SetTangents(tan);
                for (int c = 0; c < 8; c++)
                {
                    if (uv[c] == null) continue;
                    if (uvDim[c] == 2) mesh.SetUVs(c, uv[c].Select(v => new Vector2(v.x, v.y)).ToList());
                    else if (uvDim[c] == 3) mesh.SetUVs(c, uv[c].Select(v => new Vector3(v.x, v.y, v.z)).ToList());
                    else mesh.SetUVs(c, uv[c]);
                }
                var colours = new List<Color32>(pos.Count);
                for (int i = 0; i < pos.Count; i++)
                {
                    if (finished[i] == 0) { colours.Add(new Color32(255, 255, 255, 255)); continue; }
                    var v = val[i];
                    colours.Add(new Color32(Byte(Mathf.Min(v.x, MaxSky)), Byte(1f - v.y), Byte(1f - v.z), Byte(1f - v.w)));
                }
                mesh.SetColors(colours);
                mesh.subMeshCount = tris.Length;
                for (int s = 0; s < tris.Length; s++) mesh.SetTriangles(tris[s], s, false);
                mesh.bounds = source.bounds;
                return mesh;
            }

            static byte Byte(float v) => (byte)Mathf.Clamp(Mathf.RoundToInt(v * 255f), 0, 255);
        }

        /// <summary>The finish of a surface the bake leaves alone.</summary>
        static readonly Vector4 Plain = new Vector4(1f, 0f, 0f, 0f);

        static long Pair(int i, int j) => i < j ? ((long)i << 32) | (uint)j : ((long)j << 32) | (uint)i;

        // A geometric edge: its two ends to half a millimetre, in a fixed order.
        static (int, int, int, int, int, int) EdgeKey(Vector3 a, Vector3 b)
        {
            int ax = Mathf.RoundToInt(a.x * 2000f), ay = Mathf.RoundToInt(a.y * 2000f), az = Mathf.RoundToInt(a.z * 2000f);
            int bx = Mathf.RoundToInt(b.x * 2000f), by = Mathf.RoundToInt(b.y * 2000f), bz = Mathf.RoundToInt(b.z * 2000f);
            bool first = ax != bx ? ax < bx : ay != by ? ay < by : az < bz;
            return first ? (ax, ay, az, bx, by, bz) : (bx, by, bz, ax, ay, az);
        }

        static float Difference(Vector4 measured, Vector4 blended)
        {
            return Mathf.Max(Mathf.Max(Mathf.Abs(measured.x - blended.x), Mathf.Abs(measured.y - blended.y) * .55f),
                Mathf.Max(Mathf.Abs(measured.z - blended.z) * .8f, Mathf.Abs(measured.w - blended.w) * .6f));
        }

        // Which way the face's own surface lies from a point on its rim, flat in the face.
        static Vector3 Inward(Vector3 from, Vector3 towards, Vector3 normal)
        {
            var d = towards - from; d -= normal * Vector3.Dot(d, normal);
            float length = d.magnitude;
            return length > 1e-5f ? d / length : Vector3.zero;
        }

        sealed class MeasureStats { public long samples, outsideGrids, indoorByGrid, indoorByRays, outdoor; }

        // Why a sample stayed plain: 0 finished, 1 outside every zone, 2 indoor air, 3 covered air too far from the sky,
        // 4 no free air in front of it, 5 sheltered and closed in (the rays).
        const byte Finished = 0, OutsideZones = 1, IndoorAir = 2, CoveredFar = 3, NoAir = 4, ClosedIn = 5;

        /// <summary>Measures surface points: the ones open air touches with rays; the rest stay plain.</summary>
        static void MeasureInto(List<Sample> samples, List<OutdoorGrid> grids, Tracer tracer, Vector4[] values, byte[] finished, MeasureStats stats, byte[] why = null)
        {
            var trace = new List<Sample>(); var index = new List<int>(); var fade = new List<float>();
            for (int i = 0; i < samples.Count; i++)
            {
                OutdoorGrid grid = null;
                foreach (var g in grids) if (g.Contains(samples[i].position)) { grid = g; break; }
                if (grid == null) { values[i] = Plain; finished[i] = 0; stats.outsideGrids++; if (why != null) why[i] = OutsideZones; continue; }
                var air = grid.Classify(samples[i].position, samples[i].normal);
                // A vertex where a wall meets a slab can find its nearest free voxel just under the slab (a podium's sealed
                // void): look again 30 cm into its own face, where the air in front is unambiguous.
                if (air != OutdoorGrid.Air.Outdoor && samples[i].inward != Vector3.zero)
                {
                    var further = samples[i].position + samples[i].inward * .3f;
                    if (grid.Contains(further) && grid.Classify(further, samples[i].normal) == OutdoorGrid.Air.Outdoor) air = OutdoorGrid.Air.Outdoor;
                }
                if (air != OutdoorGrid.Air.Outdoor)
                {
                    values[i] = Plain; finished[i] = 0; stats.indoorByGrid++;
                    if (why != null) why[i] = air == OutdoorGrid.Air.Indoor ? IndoorAir : air == OutdoorGrid.Air.CoveredFar ? CoveredFar : NoAir;
                    continue;
                }
                trace.Add(samples[i]); index.Add(i); fade.Add(grid.EdgeFade(samples[i].position));
            }
            var measured = new Vector4[trace.Count]; var exposed = new bool[trace.Count];
            tracer.Measure(trace, measured, exposed);
            for (int k = 0; k < index.Count; k++)
            {
                int i = index[k];
                if (!exposed[k]) { values[i] = Plain; finished[i] = 0; stats.indoorByRays++; if (why != null) why[i] = ClosedIn; continue; }
                values[i] = Vector4.Lerp(Plain, measured[k], fade[k]); finished[i] = 1; stats.outdoor++;
            }
            stats.samples += samples.Count;
        }

        /// <summary>The first measurement: every vertex a finished material uses.</summary>
        static void MeasureVertices(List<WorkMesh> meshes, List<OutdoorGrid> grids, Tracer tracer, MeasureStats stats)
        {
            var samples = new List<Sample>(); var owner = new List<(WorkMesh mesh, int vertex)>();
            foreach (var w in meshes)
            {
                var used = new bool[w.pos.Count]; var lean = new Vector3[w.pos.Count];
                for (int s = 0; s < w.tris.Length; s++)
                {
                    if (!w.finishSub[s]) continue;
                    var t = w.tris[s];
                    for (int k = 0; k < t.Count; k += 3)
                    {
                        var centre = (w.wpos[t[k]] + w.wpos[t[k + 1]] + w.wpos[t[k + 2]]) / 3f;
                        for (int c = 0; c < 3; c++) { int v = t[k + c]; used[v] = true; lean[v] += centre - w.wpos[v]; }
                    }
                }
                for (int v = 0; v < used.Length; v++)
                {
                    if (!used[v]) continue;
                    w.usedAtStart++;
                    samples.Add(new Sample { position = w.wpos[v], normal = w.wnrm[v], inward = Inward(Vector3.zero, lean[v], w.wnrm[v]) });
                    owner.Add((w, v));
                }
            }
            var values = new Vector4[samples.Count]; var finished = new byte[samples.Count]; var why = new byte[samples.Count];
            MeasureInto(samples, grids, tracer, values, finished, stats, why);
            for (int i = 0; i < owner.Count; i++)
            {
                var (w, v) = owner[i];
                w.val[v] = values[i]; w.finished[v] = finished[i];
                if (finished[i] != 0) w.finishedAtStart++;
                switch (why[i])
                {
                    case OutsideZones: w.outsideGrids++; break;
                    case IndoorAir: w.indoorAir++; break;
                    case CoveredFar: w.coveredFar++; break;
                    case NoAir: w.noAir++; break;
                    case ClosedIn: w.raysIndoor++; break;
                }
            }
        }

        /// <summary>Splits edges until the vertex colours can carry the finish, or the triangle budget is spent. Returns the triangles added.</summary>
        static long Refine(List<WorkMesh> meshes, List<OutdoorGrid> grids, Tracer tracer, long budget, MeasureStats stats, List<string> notes)
        {
            long added = 0;
            // An edge (or a triangle's centre) measured once and found to blend well enough stays so: its ends never move.
            var settled = meshes.Select(_ => new HashSet<long>()).ToArray();
            var settledCentres = meshes.Select(_ => new HashSet<(int, int, int)>()).ToArray();
            for (int pass = 0; pass < MaxPasses; pass++)
            {
                // 1. Every splittable edge of a finished triangle, and every big triangle's centre.
                var samples = new List<Sample>();
                var edgeSample = new Dictionary<long, int>[meshes.Count];
                var centres = new List<(int mesh, int a, int b, int c, int sample)>();
                for (int m = 0; m < meshes.Count; m++)
                {
                    var w = meshes[m]; var map = edgeSample[m] = new Dictionary<long, int>();
                    if (w.stopRefining) continue;
                    for (int s = 0; s < w.tris.Length; s++)
                    {
                        if (!w.finishSub[s]) continue;
                        var t = w.tris[s];
                        for (int k = 0; k < t.Count; k += 3)
                        {
                            int a = t[k], b = t[k + 1], c = t[k + 2];
                            if (w.finished[a] == 0 && w.finished[b] == 0 && w.finished[c] == 0) continue;
                            var centre = (w.wpos[a] + w.wpos[b] + w.wpos[c]) / 3f;
                            float longest = 0f;
                            for (int e = 0; e < 3; e++)
                            {
                                int i = e == 0 ? a : e == 1 ? b : c, j = e == 0 ? b : e == 1 ? c : a;
                                float length = Vector3.Distance(w.wpos[i], w.wpos[j]);
                                longest = Mathf.Max(longest, length);
                                if (length <= MinSplitEdge) continue;
                                long key = Pair(i, j);
                                if (map.ContainsKey(key) || settled[m].Contains(key)) continue;
                                var mid = (w.wpos[i] + w.wpos[j]) * .5f; var n = w.wnrm[i] + w.wnrm[j];
                                n = n.sqrMagnitude > 1e-8f ? n.normalized : w.wnrm[i];
                                map[key] = samples.Count;
                                samples.Add(new Sample { position = mid, normal = n, inward = Inward(mid, centre, n) });
                            }
                            if (longest > MinSplitEdge * 2f && !settledCentres[m].Contains(Sorted(a, b, c)))
                            {
                                var n = w.wnrm[a] + w.wnrm[b] + w.wnrm[c]; n = n.sqrMagnitude > 1e-8f ? n.normalized : w.wnrm[a];
                                centres.Add((m, a, b, c, samples.Count));
                                samples.Add(new Sample { position = centre, normal = n, inward = Vector3.zero });
                            }
                        }
                    }
                }
                if (samples.Count == 0) break;
                var values = new Vector4[samples.Count]; var finished = new byte[samples.Count];
                MeasureInto(samples, grids, tracer, values, finished, stats);

                // 2. Rate the geometric edges whose midpoint their ends cannot blend to: how wrong, over how long an edge.
                //    The worst are split first, as many as the rest of the budget allows (about two triangles an edge);
                //    over-long edges rank by their length.
                var errors = new Dictionary<(int, int, int, int, int, int), float>();
                void Rate((int, int, int, int, int, int) key, float error) { if (!errors.TryGetValue(key, out var e) || error > e) errors[key] = error; }
                for (int m = 0; m < meshes.Count; m++)
                {
                    var w = meshes[m];
                    foreach (var kv in edgeSample[m])
                    {
                        int i = (int)(kv.Key >> 32), j = (int)(kv.Key & 0xffffffff);
                        float length = Vector3.Distance(w.wpos[i], w.wpos[j]);
                        float diff = Difference(values[kv.Value], (w.val[i] + w.val[j]) * .5f);
                        // A long edge on a plain wall is where interpolation shows most (a soft triangle across the wall), so
                        // its priority grows with its length as fast as a real gradient's does.
                        float coarse = length > ForceSplitEdge ? Tolerance * .5f * length * length / ForceSplitEdge : 0f;
                        if (diff > Tolerance || coarse > 0f) Rate(EdgeKey(w.wpos[i], w.wpos[j]), Mathf.Max(diff > Tolerance ? diff * length : 0f, coarse));
                        else settled[m].Add(kv.Key);
                    }
                }
                foreach (var (m, a, b, c, sample) in centres)
                {
                    var w = meshes[m];
                    float diff = Difference(values[sample], (w.val[a] + w.val[b] + w.val[c]) / 3f);
                    if (diff <= Tolerance) { settledCentres[m].Add(Sorted(a, b, c)); continue; }
                    float ab = Vector3.Distance(w.wpos[a], w.wpos[b]), bc = Vector3.Distance(w.wpos[b], w.wpos[c]), ca = Vector3.Distance(w.wpos[c], w.wpos[a]);
                    if (ab >= bc && ab >= ca) Rate(EdgeKey(w.wpos[a], w.wpos[b]), diff * ab);
                    else if (bc >= ca) Rate(EdgeKey(w.wpos[b], w.wpos[c]), diff * bc);
                    else Rate(EdgeKey(w.wpos[c], w.wpos[a]), diff * ca);
                }
                long room = budget - added;
                if (errors.Count == 0 || room <= 0) break;
                int take = (int)System.Math.Min(errors.Count, room / 2 + 1);
                var marks = new HashSet<(int, int, int, int, int, int)>(take < errors.Count ? errors.OrderByDescending(kv => kv.Value).Take(take).Select(kv => kv.Key) : errors.Keys);

                // 3. Cut every triangle that touches a marked edge, in every submesh, with the shared midpoints.
                long before = added;
                for (int m = 0; m < meshes.Count; m++)
                {
                    var w = meshes[m]; var map = edgeSample[m]; var made = new Dictionary<long, int>();
                    int Mid(int i, int j)
                    {
                        long key = Pair(i, j);
                        if (made.TryGetValue(key, out int v)) return v;
                        if (map.TryGetValue(key, out int sample)) v = w.AddMidpoint(i, j, values[sample], finished[sample]);
                        // An edge nobody measured (a mesh past its own cap, or an unfinished face): the blend of its ends.
                        else v = w.AddMidpoint(i, j, (w.val[i] + w.val[j]) * .5f, (byte)(w.finished[i] | w.finished[j]));
                        made[key] = v; return v;
                    }
                    for (int s = 0; s < w.tris.Length; s++)
                    {
                        var t = w.tris[s]; var cut = new List<int>(t.Count + t.Count / 2);
                        for (int k = 0; k < t.Count; k += 3)
                        {
                            int a = t[k], b = t[k + 1], c = t[k + 2];
                            bool ab = marks.Contains(EdgeKey(w.wpos[a], w.wpos[b])), bc = marks.Contains(EdgeKey(w.wpos[b], w.wpos[c])), ca = marks.Contains(EdgeKey(w.wpos[c], w.wpos[a]));
                            int count = (ab ? 1 : 0) + (bc ? 1 : 0) + (ca ? 1 : 0);
                            if (count == 0) { cut.Add(a); cut.Add(b); cut.Add(c); continue; }
                            if (count == 3)
                            {
                                int x = Mid(a, b), y = Mid(b, c), z = Mid(c, a);
                                Add(cut, a, x, z); Add(cut, x, b, y); Add(cut, z, y, c); Add(cut, x, y, z);
                                added += 3; continue;
                            }
                            // Turn the triangle so the cuts are on (p,q) alone, or on (p,q) and (q,r).
                            int p = a, q = b, r = c;
                            if (count == 1) { if (bc) { p = b; q = c; r = a; } else if (ca) { p = c; q = a; r = b; } }
                            else { if (!ab) { p = b; q = c; r = a; } else if (!bc) { p = c; q = a; r = b; } }
                            if (count == 1)
                            {
                                int x = Mid(p, q);
                                Add(cut, p, x, r); Add(cut, x, q, r);
                                added += 1; continue;
                            }
                            int u = Mid(p, q), v = Mid(q, r);
                            Add(cut, u, q, v);
                            // The four-sided rest (p, u, v, r), split along its shorter diagonal.
                            if ((w.wpos[p] - w.wpos[v]).sqrMagnitude <= (w.wpos[u] - w.wpos[r]).sqrMagnitude) { Add(cut, p, u, v); Add(cut, p, v, r); }
                            else { Add(cut, p, u, r); Add(cut, u, v, r); }
                            added += 2;
                        }
                        w.tris[s] = cut;
                    }
                    if (w.Triangles > w.sourceTriangles * 12 + 20000) w.stopRefining = true;
                }
                notes.Add($"   refine pass {pass + 1}: {samples.Count:N0} points measured, {marks.Count:N0} of {errors.Count:N0} rated edges split, {added - before:N0} triangles added");
                if (added > budget) { notes.Add($"   stopped at the triangle budget ({budget:N0})"); break; }
            }
            return added;
        }

        static void Add(List<int> list, int a, int b, int c) { list.Add(a); list.Add(b); list.Add(c); }

        /// <summary>
        /// The values the meshes keep: each finished vertex's finish averaged over the patch of surface it stands for (the
        /// point itself and half-way to the middle of every triangle round it). A vertex on a coarse 3 m triangle so cannot
        /// smear a corner's darkness across the whole triangle as a wedge, while a finely split mesh keeps crisp gradients.
        /// Refinement still runs on point values: they are what show where a gradient is.
        /// </summary>
        static void FinalMeasure(List<WorkMesh> meshes, List<OutdoorGrid> grids, Tracer tracer, MeasureStats stats, List<string> notes)
        {
            long total = 0, averaged = 0;
            var samples = new List<Sample>(); var owner = new List<(WorkMesh mesh, int vertex)>();
            void Flush()
            {
                if (samples.Count == 0) return;
                var values = new Vector4[samples.Count]; var finished = new byte[samples.Count];
                MeasureInto(samples, grids, tracer, values, finished, stats);
                var sum = new Dictionary<(WorkMesh, int), (Vector4 value, int count)>();
                for (int i = 0; i < owner.Count; i++)
                {
                    if (finished[i] == 0) continue;
                    sum.TryGetValue(owner[i], out var acc);
                    sum[owner[i]] = (acc.value + values[i], acc.count + 1);
                }
                foreach (var kv in sum) { var (w, v) = kv.Key; w.val[v] = kv.Value.value / kv.Value.count; averaged++; }
                total += samples.Count; samples.Clear(); owner.Clear();
            }
            foreach (var w in meshes)
            {
                var ring = new List<(Vector3 centre, Vector3 normal)>[w.pos.Count];
                for (int s = 0; s < w.tris.Length; s++)
                {
                    if (!w.finishSub[s]) continue;
                    var t = w.tris[s];
                    for (int k = 0; k < t.Count; k += 3)
                    {
                        int a = t[k], b = t[k + 1], c = t[k + 2];
                        if (w.finished[a] == 0 && w.finished[b] == 0 && w.finished[c] == 0) continue;
                        var centre = (w.wpos[a] + w.wpos[b] + w.wpos[c]) / 3f;
                        var n = Vector3.Cross(w.wpos[b] - w.wpos[a], w.wpos[c] - w.wpos[a]);
                        if (n.sqrMagnitude < 1e-12f) continue;
                        n.Normalize(); if (Vector3.Dot(n, w.wnrm[a] + w.wnrm[b] + w.wnrm[c]) < 0f) n = -n;
                        foreach (int v in new[] { a, b, c }) (ring[v] ??= new List<(Vector3, Vector3)>()).Add((centre, n));
                    }
                }
                for (int v = 0; v < ring.Length; v++)
                {
                    if (w.finished[v] == 0 || ring[v] == null) continue;
                    var lean = Vector3.zero; foreach (var (centre, _) in ring[v]) lean += centre - w.wpos[v];
                    samples.Add(new Sample { position = w.wpos[v], normal = w.wnrm[v], inward = Inward(Vector3.zero, lean, w.wnrm[v]) }); owner.Add((w, v));
                    int step = Mathf.Max(1, ring[v].Count / 8);
                    for (int r = 0; r < ring[v].Count; r += step)
                    {
                        var (centre, n) = ring[v][r];
                        samples.Add(new Sample { position = Vector3.Lerp(w.wpos[v], centre, .5f), normal = n, inward = Vector3.zero }); owner.Add((w, v));
                    }
                }
                if (samples.Count > 300000) Flush();
            }
            Flush();
            notes.Add($"   patch averages: {averaged:N0} finished vertices from {total:N0} points");
        }

        static (int, int, int) Sorted(int a, int b, int c)
        {
            if (a > b) (a, b) = (b, a);
            if (b > c) (b, c) = (c, b);
            if (a > b) (a, b) = (b, a);
            return (a, b, c);
        }
    }
}
#endif
