using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace SlopCreator.Characters
{
    /// <summary>
    /// Skin deep under a worn garment is not drawn (2026-12-04, the user: clothes in motion must never show skin through them).
    /// The body zones (BodyZones, <c>_HiddenZones</c>) are coarse: a zone a garment covers only in part has to stay drawn, and that skin
    /// came through. A short sleeve stops before the end of the Shoulders zone, so the whole zone stayed (CharacterOutfit.SafeHides) and
    /// the heavy man's and woman's deltoid came through the tee's sleeve cap in every walk step (clip scan: ~600 px per side view).
    /// Here every garment hides its own skin, vertex by vertex:
    /// <list type="bullet">
    /// <item>a body vertex is COVERED when a ray along its normal, started <see cref="Inside"/> under the skin (cloth the skin already
    /// pokes through at rest counts), meets the garment within <see cref="Reach"/>; the distance is the garment's GAP off the skin;</item>
    /// <item>it is HIDDEN only when it lies deeper inside that garment's cover than <see cref="MarginBase"/> + <see cref="MarginGap"/> x
    /// the gap at the cover's edge (measured along the skin): you can look into a loose sleeve or under a hanging hem much further than
    /// into a tight cuff, so the skin you could see there stays drawn and no hole ever shows at a hem, cuff, armhole or neckline;</item>
    /// <item>measured on the plain body and with each build shape (<see cref="Shapes"/>: heavy, skinny, muscular, bust, pregnant; a garment
    /// without that shape as it is), one bit per shape (v3: ANDing all of them kept the heavy arm drawn under the sleeve, because the same
    /// sleeve stands far off a skinny arm); the outfit hides a vertex only where the plain body and every shape the body wears
    /// (<see cref="Mask"/>) hide it, so any mix of the worn sliders is safe;</item>
    /// <item>per garment (a tee's hem is an edge even over trousers: a shirt riding up must show skin, not the inside of the trousers).</item>
    /// <item>SIGHT test (same day, v2): inside that margin, skin past <see cref="SightMargin"/> from the cover's edge is hidden too when
    /// every line of sight from it (a hemisphere of rays down to <see cref="SightElevation"/> degrees off the skin) meets the garment
    /// within <see cref="SightReach"/>: nobody can look in there (the margin alone kept the whole short sleeve and the shorts drawn, and the
    /// heavy arm came through the sleeve, the muscular thighs through the shorts in the crouch).</item>
    /// <item>SHRINK (v4, v5): the covered skin that stays drawn (the margins: the upper arm in a short sleeve, the thighs in shorts, the
    /// back of the armpit) moves in along its normal, up to <see cref="ShrinkMax"/>: the last 5-15 mm of skin poking through cloth in
    /// motion (the back of the shoulder in the walk) go behind it, and nothing more is hidden. Only where nobody looks in: rays from the
    /// skin at 40, 30, 22, 15, 10, 6 and 3 degrees off it find the steepest line of sight out of the garment (0.5 m), and the skin moves
    /// in fully when none is steeper than 3 degrees, not at all from <see cref="ShrinkSeen"/> (6): any skin seen at a steeper angle
    /// shows the move as a gap round it (v4 moved it by distance from the edge alone: a low camera saw the seated thighs shrink inside
    /// the shorts' leg openings, 4910 px of dark gap over the quick set's 304 views). Also nothing within ShrinkFrom of the cover's
    /// edge, all of it from ShrinkTo (along the skin). Per shape like the bits (the smallest of the worn shapes).</item>
    /// </list>
    /// The flags go to the skin shader as one texel per mesh vertex (<c>_SkinCoverMap</c>, R = hidden, G = shrink x
    /// <c>_SkinCoverShrink</c>, read by SV_VertexID in every pass: forward, shadow, depth, depth-normals, outline), so hidden skin casts
    /// no shadow and can't poke through. Measured once per (garment mesh, body mesh) in the bind pose and cached; in play mode on worker
    /// threads (<see cref="Measure"/> returns a <see cref="Request"/>: until it is done the garment hides only its zones, as before),
    /// at once in edit mode and batch runs. Never hidden here: the head (everything above the neck's base + 3 cm), the hands and
    /// wrists, the feet and ankles (the zones do that for gloves and shoes).
    /// </summary>
    public static class SkinCover
    {
        public static readonly int MapId = Shader.PropertyToID("_SkinCoverMap");
        public static readonly int OnId = Shader.PropertyToID("_SkinCover");
        public static readonly int ShrinkId = Shader.PropertyToID("_SkinCoverShrink");
        /// <summary>Texels per row of the per-vertex map (the shader reads texel (id % Row, id / Row)).</summary>
        public const int Row = 256;

        /// <summary>How far outside the skin a garment may lie and still cover it (m): a puffer's sleeve stands ~8 cm off the arm.</summary>
        public const float Reach = 0.15f;
        /// <summary>Rays start this far under the skin (m), so cloth the skin pokes through at rest still covers it.</summary>
        public const float Inside = 0.015f;
        /// <summary>Skin closer than MarginBase + MarginGap x gap (along the skin) to the edge of a garment's cover stays drawn unless the
        /// sight test finds it enclosed (m). Static, not const: the clip scan sweeps them (ClothClipScan spec coverBase / coverGap).</summary>
        public static float MarginBase = 0.025f, MarginGap = 3f, MarginMax = 0.25f;
        /// <summary>The sight test (see the class notes): on / off, the margin from the cover's edge it never goes inside (m), the lowest ray
        /// (degrees off the skin), how far a ray may run inside the garment before it counts as out (m), and how far past a triangle's edge
        /// a ray still counts as meeting it (barycentric; closes the seams between separate pieces).</summary>
        public static bool Sight = true;
        public static float SightMargin = 0.025f, SightElevation = 10f, SightReach = 0.3f, SightSlack = 0.2f;
        /// <summary>The drawn skin under a garment moves in by up to ShrinkMax (m), none closer than ShrinkFrom to the cover's edge (along the
        /// skin), all of it from ShrinkTo on (smoothstep between), times how hidden it is from view (ShrinkSeen: the steepest line of sight
        /// out of the garment, degrees off the skin, at which it no longer moves; all of it at 3 degrees or none). ShrinkMax only scales
        /// the shader (no new measuring).</summary>
        public static float ShrinkMax = 0.012f, ShrinkFrom = 0.01f, ShrinkTo = 0.04f, ShrinkSeen = 6f;
        /// <summary>Measure on worker threads in play mode (not in batch runs); false = always at once on the calling thread.</summary>
        public static bool Async = true;
        /// <summary>QA: when set, every garment measured writes its per-vertex state there (cover_&lt;garment&gt;.csv: plain body).</summary>
        public static string DumpDir;

        /// <summary>Uncovered patches of at most this many vertices inside one garment's cover are rays slipping through a seam.</summary>
        public const int PinholeVertices = 12;
        const float Cell = 0.02f, Step = 0.01f;

        /// <summary>Build shapes measured besides the plain body (skipped when the body or the garment lacks one).</summary>
        public static readonly string[] Shapes = { null, "BodyHeavy", "BodyEmaciated", "BodyBodybuilderSize", "BodySuperBreast", "BodyPregnant" };

        /// <summary>Global switch (tests, QA). Off = CharacterOutfit hides zones only, as before 2026-12-04.</summary>
        public static bool Enabled = true;

        /// <summary>A shape counts as worn from this weight on.</summary>
        public const float MaskWeight = 0.05f;

        /// <summary>The measuring settings, copied when a garment is measured (the worker threads never read the statics).</summary>
        struct Params
        {
            public float marginBase, marginGap, marginMax, sightMargin, sightElevation, sightReach, sightSlack, shrinkFrom, shrinkTo, shrinkSeen;
            public bool sight;

            public static Params Now() => new Params
            {
                marginBase = MarginBase, marginGap = MarginGap, marginMax = MarginMax, sight = Sight, sightMargin = SightMargin,
                sightElevation = SightElevation, sightReach = SightReach, sightSlack = SightSlack, shrinkFrom = ShrinkFrom, shrinkTo = ShrinkTo,
                shrinkSeen = ShrinkSeen,
            };

            public string Key => $"{marginBase}|{marginGap}|{marginMax}|{sight}|{sightMargin}|{sightElevation}|{sightReach}|{sightSlack}|{shrinkFrom}|{shrinkTo}|{shrinkSeen}";
        }

        /// <summary>One garment measured on one body: per body-mesh vertex.</summary>
        public sealed class Cover
        {
            /// <summary>Bit i set = hidden under the garment with <see cref="Shapes"/>[i] (shapes the body lacks copy the plain bit).</summary>
            public byte[] bits;
            /// <summary>Per <see cref="Shapes"/>[i] (null = as the plain body): how far the drawn skin under the garment moves in,
            /// 0..255 of <see cref="ShrinkMax"/>.</summary>
            public byte[][] shrink;
        }

        /// <summary>A garment being measured (worker threads in play mode) or measured.</summary>
        public sealed class Request
        {
            volatile bool _done;
            Cover _result;
            public string Name { get; internal set; }
            public bool Done => _done;
            /// <summary>The measurement once <see cref="Done"/>; null before, or when nothing could be measured.</summary>
            public Cover Result => _done ? _result : null;

            internal void Finish(Cover c)
            {
                _result = c;
                _done = true;
            }

            /// <summary>Blocks until measured (the baker, tests). False on time-out.</summary>
            public bool Wait(float seconds = 120f)
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                while (!_done)
                {
                    if (watch.Elapsed.TotalSeconds > seconds) return false;
                    System.Threading.Thread.Sleep(2);
                }
                return true;
            }
        }

        /// <summary>The shapes of <see cref="Shapes"/> the body wears (bit i = Shapes[i]; the plain body always).</summary>
        public static byte Mask(CharacterBlendshapes shapes)
        {
            int m = 1;
            if (shapes != null)
                for (int i = 1; i < Shapes.Length; i++)
                    if (shapes.Get(Shapes[i]) > MaskWeight) m |= 1 << i;
            return (byte)m;
        }

        /// <summary>Adds one garment's cover for the body's shapes (<paramref name="mask"/>): <paramref name="hide"/>[v] = 1 where it hides
        /// vertex v with every worn shape, <paramref name="shrink"/>[v] = the larger of its value and the garment's (the smallest of the worn
        /// shapes' values).</summary>
        public static void Combine(Cover c, byte mask, byte[] hide, byte[] shrink)
        {
            if (c == null || c.bits == null || hide == null || c.bits.Length != hide.Length) return;
            var plain = c.shrink != null && shrink != null && shrink.Length == hide.Length ? c.shrink[0] : null;
            for (int v = 0; v < hide.Length; v++)
            {
                if ((c.bits[v] & mask) == mask) hide[v] = 1;
                if (plain == null) continue;
                int s = plain[v];
                for (int i = 1; i < Shapes.Length && s > 0; i++)
                    if ((mask & (1 << i)) != 0 && c.shrink[i] != null && c.shrink[i][v] < s) s = c.shrink[i][v];
                if (s > shrink[v]) shrink[v] = (byte)s;
            }
        }

        sealed class Body
        {
            public int[] rep;            // mesh vertex -> welded vertex
            public int[] first;          // welded vertex -> one mesh vertex
            public int[] adjStart, adj;  // welded graph (CSR)
            public float[] adjLen;
            public bool[] eligible;      // may be hidden here (not head, hands, feet)
            public Vector3[] pos, nrm;   // welded, body frame, bind pose
            public readonly Dictionary<string, Vector3[]> shapePos = new Dictionary<string, Vector3[]>();
        }

        /// <summary>Everything a measurement needs, gathered on the main thread (Unity's mesh API) for the worker.</summary>
        sealed class Job
        {
            public Body b;
            public string name, dump;
            public int[] tris;            // cloth triangles (garment mesh indices)
            public Vector3[][] gp, pos;   // per shape: the garment in the body frame, the welded body (null = the body lacks the shape)
            public Params p;
        }

        // the body and garment meshes are keyed by EntityId: holding them kept every garment ever worn loaded (clothing loads on demand
        // since 2026-12-04, LruCache); a measurement is a few bytes per body vertex, the least recently used go past 128
        static readonly LruCache<EntityId, string> Signatures = new LruCache<EntityId, string>(256);
        static readonly Dictionary<string, Body> Bodies = new Dictionary<string, Body>();
        static readonly LruCache<(EntityId, string), Request> Requests = new LruCache<(EntityId, string), Request>(128);

        /// <summary>Measures (or finds the measurement of) <paramref name="garment"/>, the source mesh of the worn copy
        /// <paramref name="worn"/>, with its materials, on <paramref name="body"/>. Null when nothing can be measured. Main thread.</summary>
        public static Request Measure(SkinnedMeshRenderer worn, Mesh garment, Material[] materials, SkinnedMeshRenderer body, BodyBind bind)
        {
            if (worn == null || garment == null || !garment.isReadable || body == null || bind == null || bind.mesh == null || !bind.mesh.isReadable)
                return null;
            string sig = Signature(bind.mesh);
            var p = Params.Now();
            var key = (garment.GetEntityId(), sig + "|" + p.Key);
            if (Requests.TryGetValue(key, out var known)) return known;
            var req = new Request { Name = garment.name };
            Requests[key] = req;
            Job job = null;
            try
            {
                if (!Bodies.TryGetValue(sig, out var b)) Bodies[sig] = b = BuildBody(bind);
                job = Gather(worn, garment, materials, body, bind, b, p);
            }
            catch (System.Exception e)
            {
                Debug.LogWarning($"[SkinCover] {garment.name}: {e.Message}");
            }
            if (job == null)
            {
                req.Finish(null);
                return req;
            }
            if (Async && Application.isPlaying && !Application.isBatchMode) Task.Run(() => Run(job, req));
            else Run(job, req);
            return req;
        }

        /// <summary>The measurement at once (waits for a worker): edit-mode tools and tests.</summary>
        public static Cover Hidden(SkinnedMeshRenderer worn, Mesh garment, Material[] materials, SkinnedMeshRenderer body, BodyBind bind)
        {
            var req = Measure(worn, garment, materials, body, bind);
            if (req == null) return null;
            req.Wait();
            return req.Result;
        }

        static void Run(Job job, Request req)
        {
            Cover result = null;
            try
            {
                result = Compute(job);
            }
            catch (System.Exception e)
            {
                Debug.LogWarning($"[SkinCover] {job.name}: {e}");
            }
            req.Finish(result);
        }

        /// <summary>Share of the body's vertices a flag set hides (tests, reports).</summary>
        public static float Share(byte[] flags)
        {
            if (flags == null || flags.Length == 0) return 0f;
            int n = 0;
            foreach (var f in flags) if (f != 0) n++;
            return n / (float)flags.Length;
        }

        /// <summary>Write <paramref name="hide"/> and <paramref name="shrink"/> (null or all zero = skin as it is) into <paramref name="map"/>
        /// (created / resized here, owned by the caller) and onto the body's first material slot.</summary>
        public static void Apply(SkinnedMeshRenderer body, byte[] hide, byte[] shrink, ref Texture2D map, MaterialPropertyBlock mpb)
        {
            if (body == null) return;
            bool any = false;
            if (hide != null) foreach (var f in hide) if (f != 0) { any = true; break; }
            if (!any && shrink != null && ShrinkMax > 0f) foreach (var f in shrink) if (f != 0) { any = true; break; }
            body.GetPropertyBlock(mpb, 0);
            if (!any)
            {
                mpb.SetFloat(OnId, 0f);
                body.SetPropertyBlock(mpb, 0);
                return;
            }
            int n = hide?.Length ?? shrink.Length;
            int rows = Mathf.NextPowerOfTwo(Mathf.Max(1, (n + Row - 1) / Row));
            var format = SystemInfo.SupportsTextureFormat(TextureFormat.RG16) ? TextureFormat.RG16 : TextureFormat.RGBA32;
            int bpp = format == TextureFormat.RG16 ? 2 : 4;
            if (map == null || map.width != Row || map.height != rows || map.format != format)
            {
                Kill(map);
                map = new Texture2D(Row, rows, format, false, true)
                {
                    name = "SkinCover", hideFlags = HideFlags.DontSave, filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp,
                };
            }
            var px = new byte[Row * rows * bpp];
            for (int i = 0; i < n; i++)
            {
                px[i * bpp] = hide != null && i < hide.Length && hide[i] != 0 ? (byte)255 : (byte)0;
                px[i * bpp + 1] = shrink != null && i < shrink.Length ? shrink[i] : (byte)0;
            }
            map.SetPixelData(px, 0);
            map.Apply(false, false);
            mpb.SetTexture(MapId, map);
            mpb.SetFloat(OnId, 1f);
            mpb.SetFloat(ShrinkId, ShrinkMax);
            body.SetPropertyBlock(mpb, 0);
        }

        public static void Kill(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Object.Destroy(o);
            else Object.DestroyImmediate(o);
        }

        // ------------------------------------------------------------------------------------------------------------------ body

        static string Signature(Mesh m)
        {
            if (Signatures.TryGetValue(m.GetEntityId(), out var s)) return s;
            var v = m.vertices;
            int n = v.Length;
            string P(Vector3 p) => $"{p.x:R},{p.y:R},{p.z:R}";
            s = n == 0 ? "0" : $"{n}|{P(v[0])}|{P(v[n / 3])}|{P(v[n / 2])}|{P(v[n - 1])}";
            Signatures[m.GetEntityId()] = s;
            return s;
        }

        static Body BuildBody(BodyBind bind)
        {
            var mesh = bind.mesh;
            var v = bind.Vertices;
            var normals = mesh.normals;
            int n = v.Length;
            var b = new Body { rep = new int[n] };
            var weld = new Dictionary<(int, int, int), int>(n);
            var first = new List<int>(n);
            for (int i = 0; i < n; i++)
            {
                var p = v[i];
                var key = (Mathf.RoundToInt(p.x * 1e5f), Mathf.RoundToInt(p.y * 1e5f), Mathf.RoundToInt(p.z * 1e5f));
                if (!weld.TryGetValue(key, out int r))
                {
                    r = first.Count;
                    weld[key] = r;
                    first.Add(i);
                }
                b.rep[i] = r;
            }
            int m = first.Count;
            b.first = first.ToArray();
            b.pos = new Vector3[m];
            b.nrm = new Vector3[m];
            for (int r = 0; r < m; r++) b.pos[r] = v[b.first[r]];
            for (int i = 0; i < n && i < normals.Length; i++) b.nrm[b.rep[i]] += bind.meshToBody.MultiplyVector(normals[i]).normalized;
            for (int r = 0; r < m; r++) b.nrm[r] = b.nrm[r].sqrMagnitude > 1e-12f ? b.nrm[r].normalized : Vector3.up;

            // welded edges
            var edges = new HashSet<long>();
            var lists = new List<int>[m];
            for (int r = 0; r < m; r++) lists[r] = new List<int>(8);
            void Edge(int a, int c)
            {
                if (a == c) return;
                long k = a < c ? (long)a * m + c : (long)c * m + a;
                if (!edges.Add(k)) return;
                lists[a].Add(c);
                lists[c].Add(a);
            }
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                var t = mesh.GetTriangles(s);
                for (int i = 0; i + 2 < t.Length; i += 3)
                {
                    int a = b.rep[t[i]], c = b.rep[t[i + 1]], d = b.rep[t[i + 2]];
                    Edge(a, c);
                    Edge(c, d);
                    Edge(d, a);
                }
            }
            b.adjStart = new int[m + 1];
            for (int r = 0; r < m; r++) b.adjStart[r + 1] = b.adjStart[r] + lists[r].Count;
            b.adj = new int[b.adjStart[m]];
            b.adjLen = new float[b.adjStart[m]];
            for (int r = 0; r < m; r++)
                for (int k = 0; k < lists[r].Count; k++)
                {
                    b.adj[b.adjStart[r] + k] = lists[r][k];
                    b.adjLen[b.adjStart[r] + k] = (b.pos[r] - b.pos[lists[r][k]]).magnitude;
                }

            // never here: the head (above the neck's base + 3 cm), the hands and wrists, the feet and ankles
            b.eligible = new bool[m];
            Vector3 neck = bind.Bone("Neck"), uArm = bind.Bone("RightUpperArm"), hand = bind.Bone("RightHand"), foot = bind.Bone("RightFoot");
            float armX = Mathf.Abs(uArm.x), handX = Mathf.Abs(hand.x);
            for (int r = 0; r < m; r++)
            {
                var p = b.pos[r];
                float ax = Mathf.Abs(p.x);
                bool arm = ax > armX - 0.012f && p.y > uArm.y - 0.13f;
                b.eligible[r] = p.y < neck.y + 0.03f && p.y > foot.y + 0.045f && !(arm && ax > handX - 0.02f);
            }
            return b;
        }

        static Vector3[] BodyShape(Body b, BodyBind bind, string shape)
        {
            if (shape == null) return b.pos;
            if (b.shapePos.TryGetValue(shape, out var known)) return known;
            Vector3[] result = null;
            var delta = Deltas(bind.mesh, shape);
            if (delta != null)
            {
                result = new Vector3[b.pos.Length];
                for (int r = 0; r < result.Length; r++) result[r] = b.pos[r] + bind.meshToBody.MultiplyVector(delta[b.first[r]]);
            }
            b.shapePos[shape] = result;
            return result;
        }

        static Vector3[] Deltas(Mesh m, string shape)
        {
            for (int s = 0; s < m.blendShapeCount; s++)
            {
                if (CharacterBlendshapes.CleanName(m.GetBlendShapeName(s)) != shape) continue;
                var dv = new Vector3[m.vertexCount];
                var dn = new Vector3[m.vertexCount];
                m.GetBlendShapeFrameVertices(s, m.GetBlendShapeFrameCount(s) - 1, dv, dn, null);
                return dv;
            }
            return null;
        }

        // --------------------------------------------------------------------------------------------------------------- measure

        /// <summary>Main thread: the garment's cloth triangles and its vertices in the body frame per shape, the body per shape.</summary>
        static Job Gather(SkinnedMeshRenderer worn, Mesh garment, Material[] materials, SkinnedMeshRenderer bodySmr, BodyBind bind, Body b, Params p)
        {
            var to = PersonalFace.PartToBody(worn, garment, bodySmr, bind);
            if (!to.HasValue) return null;
            // cloth only: fur tufts (hair shader), stones and lenses are no cover
            var tris = new List<int>();
            for (int s = 0; s < garment.subMeshCount; s++)
            {
                var mat = materials != null && s < materials.Length ? materials[s] : null;
                if (mat != null && mat.shader != null && mat.shader.name != "SlopCreator/Cloth") continue;
                tris.AddRange(garment.GetTriangles(s));
            }
            if (tris.Count == 0) return null;
            var gv = garment.vertices;
            int count = Shapes.Length;
            var job = new Job
            {
                b = b, name = garment.name, dump = DumpDir, tris = tris.ToArray(), gp = new Vector3[count][], pos = new Vector3[count][], p = p,
            };
            for (int si = 0; si < count; si++)
            {
                var shape = Shapes[si];
                var pos = BodyShape(b, bind, shape);
                if (pos == null) continue;   // the body lacks it: that bit copies the plain one
                job.pos[si] = pos;
                var gd = shape != null ? Deltas(garment, shape) : null;   // a garment without the shape is measured as it is
                if (gd == null && si > 0 && job.gp[0] != null)
                {
                    job.gp[si] = job.gp[0];
                    continue;
                }
                var gp = new Vector3[gv.Length];
                for (int i = 0; i < gv.Length; i++) gp[i] = to.Value.MultiplyPoint3x4(gd != null ? gv[i] + gd[i] : gv[i]);
                job.gp[si] = gp;
            }
            return job.pos[0] != null ? job : null;
        }

        /// <summary>Any thread: covered / hidden / shrink per shape, the shapes in parallel.</summary>
        static Cover Compute(Job job)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var b = job.b;
            var p = job.p;
            int count = Shapes.Length, m = b.pos.Length;
            var hidden = new bool[count][];
            var shrinkW = new byte[count][];
            var stats = new string[count];
            bool[] plainCovered = null, plainSight = null;
            float[] plainGap = null;
            var dirs = SightDirections(p.sightElevation);
            var rings = ShrinkDirections();
            void One(int si)
            {
                if (job.pos[si] == null) return;
                var grid = Grid(job.gp[si], job.tris, out var lo, out var hi);
                var stamp = new int[job.tris.Length / 3];
                int stampId = 0;
                var cov = new bool[m];
                var gaps = new float[m];
                var sight = new bool[m];
                var seen = new float[m];
                var h = HideFor(b, job.pos[si], b.nrm, job.gp[si], job.tris, grid, lo, hi, stamp, ref stampId, dirs, rings, p,
                    out int covered, out int tested, out int bySight, cov, gaps, sight, seen);
                hidden[si] = h;
                shrinkW[si] = ShrinkFor(b, cov, seen, p);
                if (si == 0)
                {
                    plainCovered = cov;
                    plainGap = gaps;
                    plainSight = sight;
                }
                stats[si] = $" {Shapes[si] ?? "plain"} {covered}/{Count(h)}" + (p.sight ? $" (sight {bySight}/{tested})" : "");
            }
            Parallel.For(0, count, One);
            if (hidden[0] == null) return null;

            var bits = new byte[m];
            int measured = 0;
            for (int si = 0; si < count; si++)
            {
                if (hidden[si] != null) measured++;
                var h = hidden[si] ?? hidden[0];
                for (int r = 0; r < m; r++)
                    if (h[r]) bits[r] |= (byte)(1 << si);
            }
            int all = (1 << count) - 1, plainCount = 0, allCount = 0, shrunk = 0;
            for (int r = 0; r < m; r++)
            {
                if ((bits[r] & 1) != 0) plainCount++;
                if ((bits[r] & all) == all) allCount++;
                if ((bits[r] & 1) == 0 && shrinkW[0][r] > 0) shrunk++;
            }
            int n = b.rep.Length;
            var cover = new Cover { bits = new byte[n], shrink = new byte[count][] };
            for (int i = 0; i < n; i++) cover.bits[i] = bits[b.rep[i]];
            for (int si = 0; si < count; si++)
            {
                if (shrinkW[si] == null) continue;   // as the plain body
                var s = new byte[n];
                for (int i = 0; i < n; i++) s[i] = shrinkW[si][b.rep[i]];
                cover.shrink[si] = s;
            }
            Debug.Log($"[SkinCover] {job.name}: {plainCount} of {m} skin vertices hidden on the plain body, {allCount} with every shape, " +
                      $"{shrunk} drawn ones moved in, in {watch.ElapsedMilliseconds} ms ({measured} shapes; covered/hidden:{string.Concat(stats)})");
            if (!string.IsNullOrEmpty(job.dump) && plainCovered != null)
            {
                try
                {
                    System.IO.Directory.CreateDirectory(job.dump);
                    var csv = new System.Text.StringBuilder("x,y,z,eligible,covered,gap_mm,hidden_plain,by_sight,hidden,bits,shrink\n");
                    for (int r = 0; r < m; r++)
                    {
                        var q = b.pos[r];
                        bool hid = (bits[r] & all) == all;
                        csv.Append(System.FormattableString.Invariant(
                            $"{q.x:0.0000},{q.y:0.0000},{q.z:0.0000},{(b.eligible[r] ? 1 : 0)},{(plainCovered[r] ? 1 : 0)},{plainGap[r] * 1000f:0.0},{bits[r] & 1},{(plainSight[r] ? 1 : 0)},{(hid ? 1 : 0)},{bits[r]},{shrinkW[0][r]}\n"));
                    }
                    System.IO.File.WriteAllText(System.IO.Path.Combine(job.dump, $"cover_{CleanFile(job.name)}_{m}.csv"), csv.ToString());
                }
                catch (System.Exception e)
                {
                    Debug.LogWarning($"[SkinCover] dump {job.name}: {e.Message}");
                }
            }
            return cover;
        }

        static string CleanFile(string name)
        {
            var sb = new System.Text.StringBuilder(name.Length);
            foreach (var ch in name) sb.Append(char.IsLetterOrDigit(ch) || ch == '_' || ch == '-' ? ch : '_');
            return sb.ToString();
        }

        static int Count(bool[] a)
        {
            int n = 0;
            foreach (var x in a) if (x) n++;
            return n;
        }

        static bool[] HideFor(Body b, Vector3[] pos, Vector3[] nrm, Vector3[] gp, int[] tris, Dictionary<long, List<int>> grid,
            Vector3 lo, Vector3 hi, int[] stamp, ref int stampId, Vector3[] dirs, Vector3[][] rings, Params p, out int coveredCount,
            out int sightTested, out int sightHidden, bool[] covered, float[] gap, bool[] sightOut, float[] shrinkSeen)
        {
            int m = pos.Length;
            var lift = new float[m];   // where the sight rays start along the normal: just over the skin, or just under cloth it pokes through
            lo -= Vector3.one * (Reach + Inside);
            hi += Vector3.one * (Reach + Inside);
            coveredCount = 0;
            for (int r = 0; r < m; r++)
            {
                lift[r] = 0.001f;
                if (!b.eligible[r]) continue;
                var q = pos[r];
                if (q.x < lo.x || q.y < lo.y || q.z < lo.z || q.x > hi.x || q.y > hi.y || q.z > hi.z) continue;
                var n = nrm[r];
                float t = FirstHit(q - n * Inside, n, Reach + Inside, grid, gp, tris, stamp, ref stampId, 0f);
                if (t < 0f) continue;
                covered[r] = true;
                gap[r] = Mathf.Max(0f, t - Inside);
                if (t - Inside < 0.003f) lift[r] = t - Inside - 0.002f;
                coveredCount++;
            }
            FillPinholes(b, covered, gap);

            var safe = Erode(b, covered, r => Mathf.Min(p.marginMax, p.marginBase + p.marginGap * gap[r]));
            var bySight = new bool[m];
            sightTested = sightHidden = 0;
            float sm = p.sightMargin;
            var past = Erode(b, covered, r => sm);
            if (p.sight)
            {
                for (int r = 0; r < m; r++)
                {
                    if (!covered[r] || safe[r] || !past[r]) continue;
                    sightTested++;
                    if (!Enclosed(pos[r] + nrm[r] * lift[r], nrm[r], r, dirs, grid, gp, tris, stamp, ref stampId, p)) continue;
                    safe[r] = true;
                    bySight[r] = true;
                }
            }
            // a triangle with one hidden corner is not drawn: a vertex goes only when every neighbour is safe to hide too, or the hidden skin
            // would reach one ring of triangles (2-3 cm on the legs) into the margins (v3 sat the shorts' leg rims open over a gap)
            var hidden = new bool[m];
            for (int r = 0; r < m; r++)
            {
                if (!safe[r]) continue;
                bool ok = true;
                for (int k = b.adjStart[r]; k < b.adjStart[r + 1] && ok; k++) ok = safe[b.adj[k]];
                if (!ok) continue;
                hidden[r] = true;
                if (!bySight[r]) continue;
                sightHidden++;
                if (sightOut != null) sightOut[r] = true;
            }
            // how far the drawn skin may move in, by how steeply anyone can look at it from outside the garment (v5): hidden skin 1, skin
            // within the sight margin of the edge 0, the rest by the steepest ring with a ray out (none: 1; ShrinkSeen and up: 0)
            if (shrinkSeen != null)
                for (int r = 0; r < m; r++)
                {
                    if (!covered[r]) continue;
                    if (hidden[r]) { shrinkSeen[r] = 1f; continue; }
                    if (!past[r]) continue;
                    float e = EscapeElevation(pos[r] + nrm[r] * lift[r], nrm[r], r, rings, grid, gp, tris, stamp, ref stampId, p);
                    shrinkSeen[r] = e <= 0f ? 1f : Mathf.Clamp01((p.shrinkSeen - e) / Mathf.Max(1f, p.shrinkSeen - ShrinkRings[ShrinkRings.Length - 1]));
                }
            return hidden;
        }

        /// <summary>How far the drawn skin under the cover moves in (0..255 of ShrinkMax): smoothstep of its distance along the skin from
        /// the cover's edge, ShrinkFrom .. ShrinkTo.</summary>
        static byte[] ShrinkFor(Body b, bool[] covered, float[] seen, Params p)
        {
            int m = covered.Length;
            var result = new byte[m];
            float reach = p.shrinkTo;
            if (reach <= 0f) return result;
            var left = new float[m];   // reach minus the distance to the cover's edge (max-first search, like Erode)
            for (int r = 0; r < m; r++) left[r] = float.NegativeInfinity;
            var heap = new MaxHeap(1024);
            for (int r = 0; r < m; r++)
            {
                if (!covered[r]) continue;
                bool edge = false;
                for (int k = b.adjStart[r]; k < b.adjStart[r + 1] && !edge; k++) edge = !covered[b.adj[k]];
                if (!edge) continue;
                left[r] = reach;
                heap.Push(reach, r);
            }
            while (heap.Count > 0)
            {
                heap.Pop(out float a, out int r);
                if (a < left[r] || a <= 0f) continue;
                for (int k = b.adjStart[r]; k < b.adjStart[r + 1]; k++)
                {
                    int u = b.adj[k];
                    if (!covered[u]) continue;
                    float c = a - b.adjLen[k];
                    if (c <= left[u]) continue;
                    left[u] = c;
                    if (c > 0f) heap.Push(c, u);
                }
            }
            float from = Mathf.Min(p.shrinkFrom, reach - 1e-4f);
            // the visibility weight, smoothed twice over the skin (one ray ring more or less between neighbours is a step of 0.2-0.3),
            // never above what the vertex itself allows plus a little, never on skin the rays did not clear
            var vis = seen != null ? (float[])seen.Clone() : null;
            if (vis != null)
                for (int pass = 0; pass < 2; pass++)
                {
                    var next = (float[])vis.Clone();
                    for (int r = 0; r < m; r++)
                    {
                        if (!covered[r] || seen[r] <= 0f) { next[r] = 0f; continue; }
                        float sum = 0f;
                        int k0 = b.adjStart[r], k1 = b.adjStart[r + 1];
                        for (int k = k0; k < k1; k++) sum += covered[b.adj[k]] ? vis[b.adj[k]] : 0f;
                        float mean = k1 > k0 ? sum / (k1 - k0) : vis[r];
                        next[r] = Mathf.Min(0.5f * vis[r] + 0.5f * mean, seen[r] + 0.15f);
                    }
                    vis = next;
                }
            for (int r = 0; r < m; r++)
            {
                if (!covered[r]) continue;
                float d = left[r] > 0f ? reach - left[r] : reach;
                float w = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((d - from) / (reach - from)));
                if (vis != null) w *= Mathf.Clamp01(vis[r]);
                result[r] = (byte)Mathf.RoundToInt(w * 255f);
            }
            return result;
        }

        /// <summary>Lowest ring first: those rays are the ones that find a way out (fewer rays tried per enclosed vertex).</summary>
        static Vector3[] SightDirections(float elevation)
        {
            var list = new List<Vector3>();
            float lo = Mathf.Clamp(elevation, 1f, 60f);
            var rings = new[] { (lo, 16), (lo + (70f - lo) * 0.2f, 14), (lo + (70f - lo) * 0.45f, 10), (lo + (70f - lo) * 0.75f, 8), (80f, 4) };
            for (int ring = 0; ring < rings.Length; ring++)
            {
                var (deg, count) = rings[ring];
                float e = deg * Mathf.Deg2Rad;
                for (int k = 0; k < count; k++)
                {
                    float a = (k + (ring % 2) * 0.5f) / count * 2f * Mathf.PI;
                    list.Add(new Vector3(Mathf.Cos(e) * Mathf.Cos(a), Mathf.Cos(e) * Mathf.Sin(a), Mathf.Sin(e)));   // (tangent 1, tangent 2, normal)
                }
            }
            return list.ToArray();
        }

        /// <summary>The shrink's visibility rings (degrees off the skin), steepest first, 16 rays each.</summary>
        static readonly float[] ShrinkRings = { 40f, 30f, 22f, 15f, 10f, 6f, 3f };

        /// <summary>How far the shrink's visibility rays look for a way out (m): a low ray runs along the skin a long way.</summary>
        const float ShrinkReach = 0.5f;

        static Vector3[][] ShrinkDirections()
        {
            var rings = new Vector3[ShrinkRings.Length][];
            for (int ring = 0; ring < rings.Length; ring++)
            {
                float e = ShrinkRings[ring] * Mathf.Deg2Rad;
                rings[ring] = new Vector3[16];
                for (int k = 0; k < 16; k++)
                {
                    float a = (k + (ring % 2) * 0.5f) / 16f * 2f * Mathf.PI;
                    rings[ring][k] = new Vector3(Mathf.Cos(e) * Mathf.Cos(a), Mathf.Cos(e) * Mathf.Sin(a), Mathf.Sin(e));
                }
            }
            return rings;
        }

        /// <summary>The steepest of <see cref="ShrinkRings"/> with a ray from <paramref name="o"/> that leaves the garment (degrees off the
        /// skin), 0 when every ray meets it.</summary>
        static float EscapeElevation(Vector3 o, Vector3 n, int seed, Vector3[][] rings, Dictionary<long, List<int>> grid, Vector3[] gp, int[] tris,
            int[] stamp, ref int stampId, Params p)
        {
            var t1 = Vector3.Cross(n, Mathf.Abs(n.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            var t2 = Vector3.Cross(n, t1);
            float spin = (seed * 0.6180340f) % 1f * 2f * Mathf.PI;
            float cs = Mathf.Cos(spin), sn = Mathf.Sin(spin);
            for (int ring = 0; ring < rings.Length; ring++)
                foreach (var d in rings[ring])
                {
                    float x = d.x * cs - d.y * sn, y = d.x * sn + d.y * cs;
                    var dir = x * t1 + y * t2 + d.z * n;
                    if (FirstHit(o, dir, Mathf.Max(p.sightReach, ShrinkReach), grid, gp, tris, stamp, ref stampId, p.sightSlack) < 0f) return ShrinkRings[ring];
                }
            return 0f;
        }

        /// <summary>True when every sight ray from <paramref name="o"/> meets the garment within the sight reach.</summary>
        static bool Enclosed(Vector3 o, Vector3 n, int seed, Vector3[] dirs, Dictionary<long, List<int>> grid, Vector3[] gp, int[] tris,
            int[] stamp, ref int stampId, Params p)
        {
            var t1 = Vector3.Cross(n, Mathf.Abs(n.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            var t2 = Vector3.Cross(n, t1);
            float spin = (seed * 0.6180340f) % 1f * 2f * Mathf.PI;
            float cs = Mathf.Cos(spin), sn = Mathf.Sin(spin);
            foreach (var d in dirs)
            {
                float x = d.x * cs - d.y * sn, y = d.x * sn + d.y * cs;
                var dir = x * t1 + y * t2 + d.z * n;
                if (FirstHit(o, dir, p.sightReach, grid, gp, tris, stamp, ref stampId, p.sightSlack) < 0f) return false;
            }
            return true;
        }

        /// <summary>Covered vertices further than their margin (along the skin) from the cover's edge.</summary>
        static bool[] Erode(Body b, bool[] covered, System.Func<int, float> marginAt)
        {
            int m = covered.Length;
            // how much further from the cover's edge each covered vertex must be before it may go: the largest allowance left over
            // from any edge vertex (its margin minus the distance along the skin), spread by a max-first search
            var left = new float[m];
            for (int r = 0; r < m; r++) left[r] = float.NegativeInfinity;
            var heap = new MaxHeap(1024);
            for (int r = 0; r < m; r++)
            {
                if (!covered[r]) continue;
                bool edge = false;
                for (int k = b.adjStart[r]; k < b.adjStart[r + 1] && !edge; k++) edge = !covered[b.adj[k]];
                if (!edge) continue;
                left[r] = marginAt(r);
                heap.Push(left[r], r);
            }
            while (heap.Count > 0)
            {
                heap.Pop(out float a, out int r);
                if (a < left[r] || a <= 0f) continue;
                for (int k = b.adjStart[r]; k < b.adjStart[r + 1]; k++)
                {
                    int u = b.adj[k];
                    if (!covered[u]) continue;
                    float c = a - b.adjLen[k];
                    if (c <= left[u]) continue;
                    left[u] = c;
                    if (c > 0f) heap.Push(c, u);
                }
            }
            var hidden = new bool[m];
            for (int r = 0; r < m; r++) hidden[r] = covered[r] && left[r] <= 0f;
            return hidden;
        }

        /// <summary>Uncovered patches wholly inside one garment's cover and smaller than <see cref="PinholeVertices"/> are rays that
        /// slipped through a seam between two pieces of cloth: they count as covered (their gap = the largest round them).</summary>
        static void FillPinholes(Body b, bool[] covered, float[] gap)
        {
            int m = covered.Length;
            var seen = new bool[m];
            var members = new List<int>();
            var stack = new Stack<int>();
            for (int r = 0; r < m; r++)
            {
                if (covered[r] || seen[r] || !b.eligible[r]) continue;
                members.Clear();
                stack.Push(r);
                seen[r] = true;
                bool open = false;
                float rim = 0f;
                bool touchesCover = false;
                while (stack.Count > 0)
                {
                    int v = stack.Pop();
                    members.Add(v);
                    if (members.Count > PinholeVertices) open = true;
                    for (int k = b.adjStart[v]; k < b.adjStart[v + 1]; k++)
                    {
                        int u = b.adj[k];
                        if (covered[u]) { touchesCover = true; rim = Mathf.Max(rim, gap[u]); continue; }
                        if (!b.eligible[u]) { open = true; continue; }
                        if (!seen[u]) { seen[u] = true; stack.Push(u); }
                    }
                }
                if (open || !touchesCover) continue;
                foreach (var v in members)
                {
                    covered[v] = true;
                    gap[v] = rim;
                }
            }
        }

        // ------------------------------------------------------------------------------------------------------------------ rays

        static long Key(int x, int y, int z) => ((long)(x + 4096) << 26) | ((long)(y + 4096) << 13) | (long)(z + 4096);
        static long Key(Vector3 p) => Key(Mathf.FloorToInt(p.x / Cell), Mathf.FloorToInt(p.y / Cell), Mathf.FloorToInt(p.z / Cell));

        static Dictionary<long, List<int>> Grid(Vector3[] pts, int[] tris, out Vector3 lo, out Vector3 hi)
        {
            var grid = new Dictionary<long, List<int>>();
            float pad = Step * 0.5f + 0.001f;
            lo = Vector3.one * float.MaxValue;
            hi = Vector3.one * float.MinValue;
            for (int t = 0; t + 2 < tris.Length; t += 3)
            {
                Vector3 a = pts[tris[t]], b = pts[tris[t + 1]], c = pts[tris[t + 2]];
                var mn = Vector3.Min(a, Vector3.Min(b, c));
                var mx = Vector3.Max(a, Vector3.Max(b, c));
                lo = Vector3.Min(lo, mn);
                hi = Vector3.Max(hi, mx);
                mn -= Vector3.one * pad;
                mx += Vector3.one * pad;
                int x0 = Mathf.FloorToInt(mn.x / Cell), y0 = Mathf.FloorToInt(mn.y / Cell), z0 = Mathf.FloorToInt(mn.z / Cell);
                int x1 = Mathf.FloorToInt(mx.x / Cell), y1 = Mathf.FloorToInt(mx.y / Cell), z1 = Mathf.FloorToInt(mx.z / Cell);
                for (int x = x0; x <= x1; x++)
                for (int y = y0; y <= y1; y++)
                for (int z = z0; z <= z1; z++)
                {
                    long k = Key(x, y, z);
                    if (!grid.TryGetValue(k, out var list)) grid[k] = list = new List<int>(8);
                    list.Add(t);
                }
            }
            return grid;
        }

        /// <summary>Distance to the nearest garment triangle along the ray (either face), -1 when none within <paramref name="maxT"/>.</summary>
        static float FirstHit(Vector3 o, Vector3 d, float maxT, Dictionary<long, List<int>> grid, Vector3[] pts, int[] tris,
            int[] stamp, ref int stampId, float slack)
        {
            stampId++;
            float best = float.MaxValue;
            for (float s = 0f; s <= maxT + Step; s += Step)
            {
                if (s > best + Cell) break;
                if (!grid.TryGetValue(Key(o + d * s), out var list)) continue;
                foreach (int t in list)
                {
                    int ti = t / 3;
                    if (stamp[ti] == stampId) continue;
                    stamp[ti] = stampId;
                    if (Ray(o, d, pts[tris[t]], pts[tris[t + 1]], pts[tris[t + 2]], slack, out float h) && h > 0f && h <= maxT && h < best) best = h;
                }
            }
            return best == float.MaxValue ? -1f : best;
        }

        // Moller-Trumbore, both faces; slack = how far past the edges (barycentric) still counts
        static bool Ray(Vector3 o, Vector3 d, Vector3 a, Vector3 b, Vector3 c, float slack, out float t)
        {
            t = 0f;
            Vector3 e1 = b - a, e2 = c - a, h = Vector3.Cross(d, e2);
            float det = Vector3.Dot(e1, h);
            if (Mathf.Abs(det) < 1e-12f) return false;
            float inv = 1f / det;
            Vector3 s = o - a;
            float u = Vector3.Dot(s, h) * inv;
            if (u < -slack || u > 1f + slack) return false;
            var q = Vector3.Cross(s, e1);
            float v = Vector3.Dot(d, q) * inv;
            if (v < -slack || u + v > 1f + slack) return false;
            t = Vector3.Dot(e2, q) * inv;
            return true;
        }

        sealed class MaxHeap
        {
            float[] _key;
            int[] _val;
            public int Count { get; private set; }

            public MaxHeap(int capacity)
            {
                _key = new float[capacity];
                _val = new int[capacity];
            }

            public void Push(float key, int val)
            {
                if (Count == _key.Length)
                {
                    System.Array.Resize(ref _key, Count * 2);
                    System.Array.Resize(ref _val, Count * 2);
                }
                int i = Count++;
                while (i > 0)
                {
                    int p = (i - 1) / 2;
                    if (_key[p] >= key) break;
                    _key[i] = _key[p];
                    _val[i] = _val[p];
                    i = p;
                }
                _key[i] = key;
                _val[i] = val;
            }

            public void Pop(out float key, out int val)
            {
                key = _key[0];
                val = _val[0];
                float lk = _key[--Count];
                int lv = _val[Count];
                int i = 0;
                while (true)
                {
                    int c = 2 * i + 1;
                    if (c >= Count) break;
                    if (c + 1 < Count && _key[c + 1] > _key[c]) c++;
                    if (_key[c] <= lk) break;
                    _key[i] = _key[c];
                    _val[i] = _val[c];
                    i = c;
                }
                if (Count > 0)
                {
                    _key[i] = lk;
                    _val[i] = lv;
                }
            }
        }
    }
}
