using System.Collections.Generic;
using UnityEngine;

namespace SlopCreator.Characters
{
    /// <summary>
    /// A hoodie worn under long braids, locs or twists (HairStyles.HidesHood) leaves out the hood behind the neck (2026-11-29). The hood lies
    /// down on the upper back and stands out up to ~7 cm; the strands were lifted over it (HairHoodPush) and, as soon as the head went
    /// forward in a run, they fanned apart round it and the white hood showed between them ("how are the dreads connected, there's an empty
    /// space"). Real long hair buries the hood; here it is simply not drawn, and the hair hangs over the hoodie's back like over a tee.
    /// The hood's vertices carry uv4.x = 1 (make_clothing.py add_part_tag_uv, from garment_fit's "hood" tag); of those, the ones behind the
    /// neck go (the band of the collar in front of the neck stays, so the throat and the drawstrings look the same). A triangle goes when all
    /// three of its vertices do. Vertices, skinning and blendshapes are unchanged.
    /// The cloth's baked fold AO (vertex color R, make_clothing.py _bake_cloth_vertex_colors: 12 hemisphere rays against the garment itself,
    /// 6.5 cm) saw the hood lying on the back panel and darkened the panel under it to ~0.3: with the hood gone that read as a brown smear on
    /// the white sherpa under the braids (2026-11-30, Hollywood night street). The same rays are cast here against the hood alone and the
    /// hood's share of the occlusion is taken back out of R.
    /// </summary>
    public static class HoodTrim
    {
        /// <summary>The UV channel with the part tag (TEXCOORD3).</summary>
        public const int Channel = 3;
        /// <summary>Hood vertices this far in front of the neck bone (meters, body frame) or more stay: the collar band at the throat.</summary>
        const float FrontKeep = 0.02f;
        // make_clothing.py's fold AO: rays this long, started this far off the cloth, occlusion weighted (1 - d / max)^1.15, AO = 1 - 0.72 occ / 12
        const float AoReach = 0.065f, AoLift = 0.0018f, AoStrength = 0.72f, AoPower = 1.15f;
        const float Cell = 0.02f, Step = 0.01f;

        internal sealed class Trim
        {
            public bool[] cut;
            public Color[] colors;   // vertex colors with the hood's occlusion taken out (null = unchanged)
        }

        // per hooded mesh, keyed by EntityId: holding the mesh kept every hoodie ever worn under long hair loaded (clothing loads on demand
        // since 2026-12-04, LruCache)
        static readonly LruCache<EntityId, Trim> Trims = new LruCache<EntityId, Trim>(32);
        static readonly List<Vector2> Scratch = new List<Vector2>();
        static Vector3[] _hemi;

        /// <summary>Whether the mesh has a tagged hood.</summary>
        public static bool HasHood(Mesh mesh)
        {
            if (mesh == null || !mesh.isReadable || mesh.vertexCount == 0) return false;
            Scratch.Clear();
            mesh.GetUVs(Channel, Scratch);
            foreach (var t in Scratch) if (t.x > 0.5f) return true;
            return false;
        }

        /// <summary>
        /// A copy of <paramref name="basis"/> (the worn mesh, or a LayerTrim copy of it: same vertices) without the hood behind the neck, or
        /// null when <paramref name="worn"/>'s mesh has no tagged hood or can't be measured. The caller owns the copy. (An outfit wears the
        /// copy shared by everyone in that look: <see cref="GarmentCopies"/>.)
        /// </summary>
        public static Mesh Without(SkinnedMeshRenderer worn, Mesh basis, SkinnedMeshRenderer body, BodyBind bind)
        {
            var mesh = worn != null ? worn.sharedMesh : null;
            if (mesh == null || basis == null || basis.vertexCount != mesh.vertexCount) return null;
            var trim = Measured(worn, body, bind);
            return trim != null ? Copy(mesh, basis, trim) : null;
        }

        /// <summary>Which of <paramref name="worn"/>'s mesh's vertices go with the hood, and its vertex colors without the hood's shade
        /// (measured once per mesh, cached), or null when the mesh has no tagged hood or can't be measured.</summary>
        internal static Trim Measured(SkinnedMeshRenderer worn, SkinnedMeshRenderer body, BodyBind bind)
        {
            var mesh = worn != null ? worn.sharedMesh : null;
            if (mesh == null || body == null || bind == null || !HasHood(mesh)) return null;
            if (!Trims.TryGetValue(mesh.GetEntityId(), out var trim))
            {
                var toBody = PersonalFace.PartToBody(worn, mesh, body, bind);
                if (!toBody.HasValue) return null;
                Scratch.Clear();
                mesh.GetUVs(Channel, Scratch);
                var verts = mesh.vertices;
                float neckZ = bind.Bone("Neck").z;
                var cut = new bool[verts.Length];
                for (int i = 0; i < verts.Length && i < Scratch.Count; i++)
                    cut[i] = Scratch[i].x > 0.5f && toBody.Value.MultiplyPoint3x4(verts[i]).z < neckZ + FrontKeep;
                var clock = System.Diagnostics.Stopwatch.StartNew();
                trim = new Trim { cut = cut, colors = Unshade(mesh, toBody.Value, verts, cut, out int lifted, out float most) };
                Debug.Log($"[HoodTrim] {mesh.name}: the hood's fold AO taken out of {lifted} vertices (R up to x{most:0.00}) in {clock.ElapsedMilliseconds} ms");
                Trims[mesh.GetEntityId()] = trim;
            }
            return trim;
        }

        /// <summary>A copy of <paramref name="basis"/> (the worn mesh <paramref name="mesh"/>, or a LayerTrim copy of it) without the hood's
        /// triangles (<see cref="Measured"/>), with its colors.</summary>
        internal static Mesh Copy(Mesh mesh, Mesh basis, Trim trim)
        {
            var copy = Object.Instantiate(basis);
            copy.name = basis.name + " (hood under the hair)";
            copy.hideFlags = HideFlags.DontSave;
            int before = 0, after = 0;
            for (int s = 0; s < copy.subMeshCount; s++)
            {
                var src = basis.GetTriangles(s);
                var keep = new List<int>(src.Length);
                for (int t = 0; t + 2 < src.Length; t += 3)
                {
                    before++;
                    if (trim.cut[src[t]] && trim.cut[src[t + 1]] && trim.cut[src[t + 2]]) continue;
                    keep.Add(src[t]); keep.Add(src[t + 1]); keep.Add(src[t + 2]);
                    after++;
                }
                copy.SetTriangles(keep, s, false);
            }
            if (trim.colors != null && trim.colors.Length == copy.vertexCount) copy.colors = trim.colors;
            Debug.Log($"[HoodTrim] {mesh.name}: {before - after} of {before} triangles of the hood left out under the hair");
            return copy;
        }

        /// <summary>The mesh's vertex colors with R raised where the hood (the cut triangles) shaded the cloth in the bake.</summary>
        static Color[] Unshade(Mesh mesh, Matrix4x4 toBody, Vector3[] verts, bool[] cut, out int lifted, out float most)
        {
            lifted = 0; most = 1f;
            var colors = mesh.colors;
            var normals = mesh.normals;
            int n = verts.Length;
            if (colors == null || colors.Length != n || normals == null || normals.Length != n) return null;

            // the hood's triangles (all three vertices cut) in the body frame, in a grid
            var pts = new Vector3[n];
            for (int i = 0; i < n; i++) pts[i] = toBody.MultiplyPoint3x4(verts[i]);
            var hood = new List<int>();
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                var tri = mesh.GetTriangles(s);
                for (int t = 0; t + 2 < tri.Length; t += 3)
                    if (cut[tri[t]] && cut[tri[t + 1]] && cut[tri[t + 2]]) { hood.Add(tri[t]); hood.Add(tri[t + 1]); hood.Add(tri[t + 2]); }
            }
            if (hood.Count == 0) return null;
            var grid = new Dictionary<Vector3Int, List<int>>();
            float pad = Step * 0.5f + 0.001f;
            Vector3 lo3 = Vector3.positiveInfinity, hi3 = Vector3.negativeInfinity;
            for (int t = 0; t < hood.Count; t += 3)
            {
                Vector3 a = pts[hood[t]], b = pts[hood[t + 1]], c = pts[hood[t + 2]];
                var mn = Vector3.Min(a, Vector3.Min(b, c)); var mx = Vector3.Max(a, Vector3.Max(b, c));
                lo3 = Vector3.Min(lo3, mn); hi3 = Vector3.Max(hi3, mx);
                var lo = Key(mn - Vector3.one * pad); var hi = Key(mx + Vector3.one * pad);
                for (int x = lo.x; x <= hi.x; x++)
                for (int y = lo.y; y <= hi.y; y++)
                for (int z = lo.z; z <= hi.z; z++)
                {
                    var k = new Vector3Int(x, y, z);
                    if (!grid.TryGetValue(k, out var list)) grid[k] = list = new List<int>();
                    list.Add(t);
                }
            }
            lo3 -= Vector3.one * AoReach; hi3 += Vector3.one * AoReach;
            var hemi = Hemisphere();
            var result = (Color[])colors.Clone();
            // every vertex on its own, on every core (2026-12-05, work/spawn_speed): each worker has its own seen set, count and
            // largest gain (summed / max-ed at the end); the same rays meet the same triangles in the same order, so nothing changes
            int liftedAll = 0;
            float mostAll = 1f;
            var gate = new object();
            System.Threading.Tasks.Parallel.For(0, n, () => new UnshadeWork(), (i, _, w) =>
            {
                if (cut[i]) return w;
                var p = pts[i];
                if (p.x < lo3.x || p.y < lo3.y || p.z < lo3.z || p.x > hi3.x || p.y > hi3.y || p.z > hi3.z) return w;
                var nrm = toBody.MultiplyVector(normals[i]);
                if (nrm.sqrMagnitude < 1e-12f) return w;
                nrm.Normalize();
                var t1 = Vector3.Cross(nrm, Mathf.Abs(nrm.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
                var t2 = Vector3.Cross(nrm, t1);
                var o = p + nrm * AoLift;
                float occ = 0f;
                foreach (var h in hemi)
                {
                    float d = Hit(o, (t1 * h.x + t2 * h.y + nrm * h.z).normalized, grid, pts, hood, w.seen);
                    if (d < AoReach) occ += Mathf.Pow(1f - d / AoReach, AoPower);
                }
                if (occ <= 1e-4f) return w;
                float gain = 1f / Mathf.Max(1f - AoStrength * occ / hemi.Length, 0.28f);
                float r = Mathf.Min(1f, colors[i].r * gain);
                if (r <= colors[i].r + 1e-4f) return w;
                w.most = Mathf.Max(w.most, r / Mathf.Max(colors[i].r, 1e-3f));
                result[i].r = r;
                w.lifted++;
                return w;
            }, w =>
            {
                lock (gate)
                {
                    liftedAll += w.lifted;
                    mostAll = Mathf.Max(mostAll, w.most);
                }
            });
            lifted = liftedAll;
            most = mostAll;
            return lifted > 0 ? result : null;
        }

        /// <summary>One worker's scratch in <see cref="Unshade"/>.</summary>
        sealed class UnshadeWork
        {
            public readonly HashSet<int> seen = new HashSet<int>();
            public int lifted;
            public float most = 1f;
        }

        // make_clothing.py's 12 golden-spiral directions round the normal (x, y tangent, z along the normal)
        static Vector3[] Hemisphere()
        {
            if (_hemi != null) return _hemi;
            var dirs = new Vector3[12];
            float golden = Mathf.PI * (3f - Mathf.Sqrt(5f));
            for (int k = 0; k < 12; k++)
            {
                float z = 0.18f + 0.80f * (k + 0.5f) / 12f;
                float r = Mathf.Sqrt(Mathf.Max(1f - z * z, 0f));
                float phi = k * golden;
                dirs[k] = new Vector3(r * Mathf.Cos(phi), r * Mathf.Sin(phi), z);
            }
            return _hemi = dirs;
        }

        static Vector3Int Key(Vector3 p) => new Vector3Int(Mathf.FloorToInt(p.x / Cell), Mathf.FloorToInt(p.y / Cell), Mathf.FloorToInt(p.z / Cell));

        /// <summary>Distance to the nearest hood triangle along the ray within reach (float.MaxValue = none).</summary>
        static float Hit(Vector3 origin, Vector3 dir, Dictionary<Vector3Int, List<int>> grid, Vector3[] pts, List<int> hood, HashSet<int> seen)
        {
            seen.Clear();
            float best = float.MaxValue;
            for (float s = 0f; s <= AoReach + Step; s += Step)
            {
                if (s > best + Cell) break;
                if (!grid.TryGetValue(Key(origin + dir * s), out var list)) continue;
                foreach (var t in list)
                {
                    if (!seen.Add(t)) continue;
                    if (Ray(origin, dir, pts[hood[t]], pts[hood[t + 1]], pts[hood[t + 2]], out float d) && d > 0f && d < best) best = d;
                }
            }
            return best;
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
