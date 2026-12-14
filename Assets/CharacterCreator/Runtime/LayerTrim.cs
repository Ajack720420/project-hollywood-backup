using System.Collections.Generic;
using UnityEngine;

namespace SlopCreator.Characters
{
    /// <summary>
    /// A top worn under outerwear loses the triangles the outerwear covers all round (2026-11-29). The `UnderOuterwear` tuck is fitted
    /// on the plain body at rest; in motion and on other builds the tee's sides and sleeves still came out through the jacket (the red
    /// block-party tee through the windbreaker on a muscular man, the white crew tee flapping out of the duck jacket on a skinny one, in
    /// every sprint). Cloth that is not drawn cannot poke through, the same rule the skin follows under clothes (HideZones).
    /// A top vertex is covered when a ray along its normal AND four rays tilted 30 degrees off it all meet the outerwear within
    /// <see cref="Reach"/>: near the jacket's front opening, hem and cuffs a tilted ray misses, so a margin of the top stays round
    /// every opening. A triangle goes only when all three of its vertices are covered. Measured once per (top mesh, outerwear model),
    /// in the bind pose, in the body frame; the vertices stay (blendshapes, skinning and NecklaceFit's vertex reads are unchanged).
    /// </summary>
    public static class LayerTrim
    {
        /// <summary>How far outside the top the outerwear may lie and still cover it (meters).</summary>
        public const float Reach = 0.06f;
        const float Cell = 0.02f, Step = 0.01f, Tilt = 30f;
        /// <summary>The armpit: within this of an upper-arm joint and no more than <see cref="ArmpitIn"/> inside its x (meters).</summary>
        const float ArmpitReach = 0.18f, ArmpitIn = 0.06f, ArmpitDepth = 0.10f;
        /// <summary>Half the width of the front a top shows through an open jacket (meters).</summary>
        const float FrontHalf = 0.11f;
        /// <summary>How far in behind the jacket's front edges the top stays drawn, and how far round the neck (meters; 2026-12-09, the
        /// tee under the windbreaker: cut in steps beside the lapel, missing beside the collar). You look in past both at an angle:
        /// the jacket stands 3 cm off the top.</summary>
        const float OpenMargin = 0.07f, OpenMax = 0.19f, NeckRound = 0.125f, NeckDown = 0.10f;

        // per (top mesh, outerwear model), keyed by EntityId: holding the mesh or model kept every garment ever layered loaded (clothing
        // loads on demand since 2026-12-04, LruCache); the least recently used measurements go past 64
        static readonly LruCache<(EntityId, EntityId), int[][]> Kept = new LruCache<(EntityId, EntityId), int[][]>(64);

        /// <summary>A copy of <paramref name="top"/>'s mesh without the triangles <paramref name="outerwear"/> covers, or null when
        /// nothing can be measured. The caller owns the copy. (An outfit wears the copy shared by everyone in that look:
        /// <see cref="GarmentCopies"/>.)</summary>
        public static Mesh Under(SkinnedMeshRenderer top, GameObject outerwear, SkinnedMeshRenderer body, BodyBind bind)
        {
            var kept = KeptUnder(top, outerwear, body, bind);
            return kept != null ? Copy(top.sharedMesh, kept) : null;
        }

        /// <summary>The triangles of <paramref name="top"/>'s mesh that stay under <paramref name="outerwear"/>, per submesh (measured once
        /// per pair, cached), or null when nothing can be measured.</summary>
        internal static int[][] KeptUnder(SkinnedMeshRenderer top, GameObject outerwear, SkinnedMeshRenderer body, BodyBind bind)
        {
            var mesh = top != null ? top.sharedMesh : null;
            if (mesh == null || !mesh.isReadable || outerwear == null || body == null || bind == null) return null;
            var key = (mesh.GetEntityId(), outerwear.GetEntityId());
            if (!Kept.TryGetValue(key, out var kept) || kept == null)
            {
                kept = Measure(top, mesh, outerwear, body, bind);
                if (kept == null) return null;
                Kept[key] = kept;
            }
            return kept;
        }

        /// <summary>A copy of <paramref name="mesh"/> with only the <paramref name="kept"/> triangles (<see cref="KeptUnder"/>).</summary>
        internal static Mesh Copy(Mesh mesh, int[][] kept)
        {
            var copy = Object.Instantiate(mesh);
            copy.name = mesh.name + " (under outerwear)";
            copy.hideFlags = HideFlags.DontSave;
            for (int s = 0; s < kept.Length && s < copy.subMeshCount; s++) copy.SetTriangles(kept[s], s, false);
            return copy;
        }

        /// <summary>Share of the top's triangles the outerwear hides (tests, reports).</summary>
        public static float Removed(Mesh original, Mesh trimmed)
        {
            if (original == null || trimmed == null) return 0f;
            float a = original.triangles.Length, b = trimmed.triangles.Length;
            return a > 0 ? 1f - b / a : 0f;
        }

        static Vector3[] ShapeDeltas(Mesh m, string shape, out Vector3[] normDeltas)
        {
            normDeltas = null;
            if (string.IsNullOrEmpty(shape) || m == null) return null;
            for (int s = 0; s < m.blendShapeCount; s++)
            {
                if (CharacterBlendshapes.CleanName(m.GetBlendShapeName(s)) != shape) continue;
                var dv = new Vector3[m.vertexCount];
                var dn = new Vector3[m.vertexCount];
                m.GetBlendShapeFrameVertices(s, m.GetBlendShapeFrameCount(s) - 1, dv, dn, null);
                normDeltas = dn;
                return dv;
            }
            return null;
        }

        static int[][] Measure(SkinnedMeshRenderer top, Mesh mesh, GameObject outerwear, SkinnedMeshRenderer body, BodyBind bind)
        {
            var toTop = PersonalFace.PartToBody(top, mesh, body, bind);
            if (!toTop.HasValue) return null;

            var covered = ComputeCovered(mesh, toTop.Value, outerwear, body, bind, null);
            if (covered == null) return null;
            if (ShapeDeltas(mesh, "BodyHeavy", out _) != null)
            {
                var coveredHeavy = ComputeCovered(mesh, toTop.Value, outerwear, body, bind, "BodyHeavy");
                if (coveredHeavy != null)
                    for (int i = 0; i < covered.Length; i++) covered[i] &= coveredHeavy[i];
            }

            int subCount = mesh.subMeshCount;
            var subTris = new int[subCount][];
            var subOffset = new int[subCount];
            int totalTris = 0;
            for (int s = 0; s < subCount; s++)
            {
                subTris[s] = mesh.GetTriangles(s);
                subOffset[s] = totalTris;
                totalTris += subTris[s].Length / 3;
            }
            var keepTri = new bool[totalTris];
            int nv = mesh.vertexCount;
            var touchedTrimmed = new bool[nv];
            var triByVert = new List<int>[nv];
            for (int i = 0; i < nv; i++) triByVert[i] = new List<int>(6);

            for (int s = 0; s < subCount; s++)
            {
                var src = subTris[s];
                int nSub = src.Length / 3;
                for (int ti = 0; ti < nSub; ti++)
                {
                    int g = subOffset[s] + ti;
                    int a = src[ti * 3], b = src[ti * 3 + 1], c = src[ti * 3 + 2];
                    if (covered[a] && covered[b] && covered[c])
                    {
                        touchedTrimmed[a] = touchedTrimmed[b] = touchedTrimmed[c] = true;
                        continue;
                    }
                    keepTri[g] = true;
                    triByVert[a].Add(g);
                    triByVert[b].Add(g);
                    triByVert[c].Add(g);
                }
            }

            // Prune small detached triangle slivers left dangling around trimmed edges (hip wings on heavy bodies)
            var visited = new bool[totalTris];
            var queue = new Queue<int>();
            var comp = new List<int>();
            for (int s = 0; s < subCount; s++)
            {
                int nSub = subTris[s].Length / 3;
                for (int ti = 0; ti < nSub; ti++)
                {
                    int start = subOffset[s] + ti;
                    if (!keepTri[start] || visited[start]) continue;
                    comp.Clear();
                    queue.Clear();
                    visited[start] = true;
                    queue.Enqueue(start);
                    bool touchesTrim = false;
                    while (queue.Count > 0)
                    {
                        int g = queue.Dequeue();
                        comp.Add(g);
                        int cs = 0;
                        while (cs + 1 < subCount && g >= subOffset[cs + 1]) cs++;
                        int local = (g - subOffset[cs]) * 3;
                        var src = subTris[cs];
                        for (int k = 0; k < 3; k++)
                        {
                            int v = src[local + k];
                            if (touchedTrimmed[v]) touchesTrim = true;
                            foreach (int nb in triByVert[v])
                                if (keepTri[nb] && !visited[nb])
                                {
                                    visited[nb] = true;
                                    queue.Enqueue(nb);
                                }
                        }
                    }
                    if (touchesTrim && comp.Count < 20)
                        foreach (int g in comp) keepTri[g] = false;
                }
            }

            var kept = new int[subCount][];
            int after = 0;
            for (int s = 0; s < subCount; s++)
            {
                var src = subTris[s];
                int nSub = src.Length / 3;
                var keep = new List<int>(src.Length);
                for (int ti = 0; ti < nSub; ti++)
                {
                    if (!keepTri[subOffset[s] + ti]) continue;
                    int b = ti * 3;
                    keep.Add(src[b]);
                    keep.Add(src[b + 1]);
                    keep.Add(src[b + 2]);
                }
                kept[s] = keep.ToArray();
                after += kept[s].Length / 3;
            }
            Debug.Log($"[LayerTrim] {mesh.name} under {outerwear.name}: {totalTris - after} of {totalTris} triangles covered");
            return kept;
        }

        static bool[] ComputeCovered(Mesh mesh, Matrix4x4 toTop, GameObject outerwear, SkinnedMeshRenderer body, BodyBind bind, string bodyShape)
        {
            // the outerwear's triangles in the body frame, in a grid
            var pts = new List<Vector3>();
            var tris = new List<int>();
            foreach (var smr in outerwear.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var m = smr.sharedMesh;
                if (m == null || !m.isReadable) continue;
                var to = PersonalFace.PartToBody(smr, m, body, bind);
                if (!to.HasValue) continue;
                int start = pts.Count;
                var omv = m.vertices;
                var obd = ShapeDeltas(m, bodyShape, out _);
                if (obd != null) for (int v = 0; v < omv.Length; v++) omv[v] += obd[v];
                foreach (var v in omv) pts.Add(to.Value.MultiplyPoint3x4(v));
                foreach (var i in m.triangles) tris.Add(start + i);
            }
            if (tris.Count == 0) return null;
            var grid = new Dictionary<Vector3Int, List<int>>();
            float pad = Step * 0.5f + 0.001f;
            for (int t = 0; t < tris.Count; t += 3)
            {
                Vector3 a = pts[tris[t]], b = pts[tris[t + 1]], c = pts[tris[t + 2]];
                var lo = Key(Vector3.Min(a, Vector3.Min(b, c)) - Vector3.one * pad);
                var hi = Key(Vector3.Max(a, Vector3.Max(b, c)) + Vector3.one * pad);
                for (int x = lo.x; x <= hi.x; x++)
                for (int y = lo.y; y <= hi.y; y++)
                for (int z = lo.z; z <= hi.z; z++)
                {
                    var k = new Vector3Int(x, y, z);
                    if (!grid.TryGetValue(k, out var list)) grid[k] = list = new List<int>();
                    list.Add(t);
                }
            }

            var verts = mesh.vertices;
            var normals = mesh.normals;
            // measured as worn under outerwear: with the top's UnderOuterwear tuck (CharacterOutfit sets it to 100). Without it the
            // oversized crew stood 3 cm OUTSIDE the boxy duck jacket's sides in the bind pose, no ray could meet the jacket, and the
            // side stayed drawn (and came out through the jacket in every sprint step, 2026-11-29)
            var uoV = ShapeDeltas(mesh, "UnderOuterwear", out var uoN);
            if (uoV != null)
                for (int i = 0; i < verts.Length; i++)
                {
                    verts[i] += uoV[i];
                    if (uoN != null && i < normals.Length) normals[i] += uoN[i];
                }
            var bdV = ShapeDeltas(mesh, bodyShape, out var bdN);
            if (bdV != null)
                for (int i = 0; i < verts.Length; i++)
                {
                    verts[i] += bdV[i];
                    if (bdN != null && i < normals.Length) normals[i] += bdN[i];
                }
            Vector3 shoulderL = bind.Bone("LeftUpperArm"), shoulderR = bind.Bone("RightUpperArm");
            float shoulderX = Mathf.Min(Mathf.Abs(shoulderL.x), Mathf.Abs(shoulderR.x));
            float shoulderY = Mathf.Min(shoulderL.y, shoulderR.y), hemY = float.MaxValue;
            foreach (var q in pts) hemY = Mathf.Min(hemY, q.y);
            var open = OpenHalf(pts, bind, hemY);
            Vector3 neck = bind.Bone("Neck");
            var covered = new bool[verts.Length];
            float cos = Mathf.Cos(Tilt * Mathf.Deg2Rad), sin = Mathf.Sin(Tilt * Mathf.Deg2Rad);
            float frontHalf = bodyShape != null ? FrontHalf + 0.03f : FrontHalf + 0.01f;
            // every vertex on its own, on every core (2026-12-05, work/spawn_speed: a first spawn's trim took 0.1-0.2 s on the main
            // thread): each worker has its own seen set; the same rays meet the same triangles in the same order, so nothing changes
            System.Threading.Tasks.Parallel.For(0, Mathf.Min(verts.Length, normals.Length), () => new HashSet<int>(), (i, _, seen) =>
            {
                var p = toTop.MultiplyPoint3x4(verts[i]);
                var n = toTop.MultiplyVector(normals[i]);
                if (n.sqrMagnitude < 1e-12f) return seen;
                // inside the neck opening and behind the front edges: seen, whatever the rays say
                if (p.y > neck.y - NeckDown && new Vector2(p.x, p.z - neck.z).magnitude < NeckRound) return seen;
                int row = Mathf.FloorToInt((p.y - hemY) / OpenRow);
                if (p.z > neck.z && row >= 0 && row < open.Length && Mathf.Abs(p.x) < open[row]) return seen;
                n.Normalize();
                var t1 = Vector3.Cross(n, Mathf.Abs(n.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
                var t2 = Vector3.Cross(n, t1);
                bool armpit = Mathf.Abs(p.x) > shoulderX - ArmpitIn && Mathf.Min((p - shoulderL).magnitude, (p - shoulderR).magnitude) < ArmpitReach;
                float reach = armpit ? ArmpitDepth : Reach;
                int hits = (Hits(p, n, grid, pts, tris, seen, reach) ? 1 : 0)
                           + (Hits(p, n * cos + t1 * sin, grid, pts, tris, seen, reach) ? 1 : 0) + (Hits(p, n * cos - t1 * sin, grid, pts, tris, seen, reach) ? 1 : 0)
                           + (Hits(p, n * cos + t2 * sin, grid, pts, tris, seen, reach) ? 1 : 0) + (Hits(p, n * cos - t2 * sin, grid, pts, tris, seen, reach) ? 1 : 0);
                // under the arm a jacket has no opening, but in the T-pose the tilted rays leave through the raised armpit: there one
                // hit is enough (the duck jacket: the tee's side came out in front of the jacket in every sprint step, 2026-11-29)
                // and the sides: under a jacket a top shows only through the front opening and below the hem (raise hem margin to +3.6 cm
                // and front half width to 12/14 cm so heavy bellies & cropped puffers never expose trimmed triangles at the hem).
                bool side = Mathf.Abs(p.x) > frontHalf && p.y > hemY + 0.036f && p.y < shoulderY + 0.03f;
                covered[i] = hits == 5 || (armpit && hits > 0) || side;
                return seen;
            }, _ => { });
            return covered;
        }

        const float OpenRow = 0.01f;

        /// <summary>Half the width of the front the jacket leaves open at each height (rows of <see cref="OpenRow"/> from its hem), with
        /// <see cref="OpenMargin"/> added; 0 where the front is closed.</summary>
        static float[] OpenHalf(List<Vector3> pts, BodyBind bind, float hemY)
        {
            float midZ = bind.Bone("Neck").z;
            int rows = Mathf.Clamp(Mathf.CeilToInt((bind.Bone("Head").y - hemY) / OpenRow), 1, 200);
            var left = new float[rows];
            var right = new float[rows];
            for (int r = 0; r < rows; r++) left[r] = right[r] = float.MaxValue;
            foreach (var q in pts)
            {
                int r = Mathf.FloorToInt((q.y - hemY) / OpenRow);
                if (q.z < midZ + 0.02f || r < -2 || r >= rows + 2) continue;
                var side = q.x < 0f ? left : right;
                for (int k = Mathf.Max(0, r - 2); k <= Mathf.Min(rows - 1, r + 2); k++) side[k] = Mathf.Min(side[k], Mathf.Abs(q.x));
            }
            var raw = new float[rows];
            for (int r = 0; r < rows; r++)
            {
                float w = Mathf.Max(left[r] == float.MaxValue ? 0f : left[r], right[r] == float.MaxValue ? 0f : right[r]);
                raw[r] = w > 0.025f ? Mathf.Min(w + OpenMargin, OpenMax) : 0f; // a zip, a placket or drawstrings down the middle: closed
            }
            var half = new float[rows];
            for (int r = 0; r < rows; r++)
                for (int k = Mathf.Max(0, r - 2); k <= Mathf.Min(rows - 1, r + 2); k++) half[r] = Mathf.Max(half[r], raw[k]);
            return half;
        }

        static Vector3Int Key(Vector3 p) =>
            new Vector3Int(Mathf.FloorToInt(p.x / Cell), Mathf.FloorToInt(p.y / Cell), Mathf.FloorToInt(p.z / Cell));

        static bool Hits(Vector3 origin, Vector3 dir, Dictionary<Vector3Int, List<int>> grid, List<Vector3> pts, List<int> tris,
            HashSet<int> seen, float reach)
        {
            seen.Clear();
            for (float s = 0f; s <= reach + 1e-4f; s += Step)
            {
                if (!grid.TryGetValue(Key(origin + dir * s), out var list)) continue;
                foreach (var t in list)
                {
                    if (!seen.Add(t)) continue;
                    if (Ray(origin, dir, pts[tris[t]], pts[tris[t + 1]], pts[tris[t + 2]], out float d) && d > 0.0005f && d <= reach)
                        return true;
                }
            }
            return false;
        }

        // Moller-Trumbore, both faces
        static bool Ray(Vector3 o, Vector3 d, Vector3 a, Vector3 b, Vector3 c, out float t)
        {
            t = 0f;
            Vector3 e1 = b - a, e2 = c - a, h = Vector3.Cross(d, e2);
            float det = Vector3.Dot(e1, h);
            if (Mathf.Abs(det) < 1e-12f) return false;
            float inv = 1f / det;
            Vector3 s = o - a;
            float u = Vector3.Dot(s, h) * inv;
            if (u < 0f || u > 1f) return false;
            var q = Vector3.Cross(s, e1);
            float v = Vector3.Dot(d, q) * inv;
            if (v < 0f || u + v > 1f) return false;
            t = Vector3.Dot(e2, q) * inv;
            return true;
        }
    }
}
