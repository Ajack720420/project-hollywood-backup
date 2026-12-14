using System;
using System.Collections.Generic;
using UnityEngine;

namespace SlopCreator.Characters
{
    /// <summary>
    /// Chains over clothes. A necklace (slot Neck, tools/blender_scripts/make_clothing.py) lies on the bare skin; a tee, a hoodie or a jersey
    /// stands off it, so the chain would sink into the shirt. The necklace carries <see cref="Count"/> lift shapes, <c>NeckLift00..11</c>
    /// (a periodic cubic B-spline around the chain: shape k moves nearby links along their support direction, <see cref="Unit"/>
    /// metres at weight 1), plus <see cref="PendantShape"/> (the pendant as a whole), and uv channel 1 = (place along the chain 0..1, 0 = a link /
    /// 1 = the pendant). This component measures, in the body's bind pose with every current shape applied, where the worn tops are and sets
    /// the lift weights against the cloth. A pendant with a PendantSettle shape can pitch inward until its plate touches the shirt.
    /// It solves again when a body or garment shape changes.
    /// <para>Rays from the chain's vertices look outward on the chest and up over the shoulder. The first cloth they cross (including
    /// both faces of a layer within <see cref="Thick"/>) is the layer the link must clear. Earlier versions
    /// gathered cloth points near each link instead: one took the highest point within 16 mm (the chain floated 12-48 mm above tees and
    /// jerseys), the next ignored cloth more than 11 mm off the neck (the chain stayed on the skin under crew tees and hoodies).
    /// Check any change with Editor/NecklaceFitReport (work/reports/necklace_fit.txt): buried stretches and the float above the cloth.</para>
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public class NecklaceFit : MonoBehaviour
    {
        /// <summary>Lift control points around the chain (make_clothing.py NECK_LIFT_COUNT).</summary>
        public const int Count = 12;
        /// <summary>Metres of lift at weight 1 (make_clothing.py NECK_LIFT_UNIT).</summary>
        public const float Unit = 0.02f;
        public const string Prefix = "NeckLift";
        public const string PendantShape = "NeckLiftPendant";
        const string SettleShape = "PendantSettle";
        const int Bins = 48;
        /// <summary>Air between chain and cloth; how thick one layer of cloth counts (a double rib collar, a hem fold); where rays start
        /// under a vertex (cloth pushed into the link); the most any part is lifted (weight 3.2 = 64 mm).</summary>
        const float Gap = 0.0012f, Thick = 0.014f, Start = 0.003f, MaxLift = 0.062f;
        /// <summary>Rays per stretch of chain / for the pendant; a stretch counts as covered when this share of its rays meets cloth
        /// (a strap's edge under a corner of one link does not lift it), and is lifted to this percentile of its rays' needs.</summary>
        const int LinkRays = 24, PendantRays = 200;
        const float LinkCovered = 0.2f, LinkPercentile = 0.85f, PendantPercentile = 0.92f;

        public static string Shape(int k) => Prefix + k.ToString("00");

        /// <summary>Share of control point k at place t along the chain (make_clothing.py neck_lift_weight).</summary>
        public static float Basis(int k, float t)
        {
            float x = Mathf.Repeat(t * Count - k, Count);
            if (x > Count * 0.5f) x -= Count;
            x = Mathf.Abs(x);
            if (x < 1f) return (4f - 6f * x * x + 3f * x * x * x) / 6f;
            if (x < 2f)
            {
                float y = 2f - x;
                return y * y * y / 6f;
            }
            return 0f;
        }

        /// <summary>Lift (metres) of each control point and, last, the pendant, as last solved.</summary>
        public float[] Lift { get; private set; } = new float[Count + 1];
        /// <summary>Some worn top lies under the chain.</summary>
        public bool OverCloth { get; private set; }

        /// <summary>Opt-in timing (null = off; main thread): (step, ms) for each step of every chain measured, in order: chain data,
        /// chain to body, lift dirs, chain current, bins, then per top: top data, top to body, pick (or "pick new": picked now),
        /// top current; then rays, need, solve, settle. A step may carry counts after a colon ("rays:1352x9000" = rays x cloth
        /// triangles). (work/chain_reuse, 2026-12-05)</summary>
        public static List<(string step, double ms)> Timings;
        static readonly System.Diagnostics.Stopwatch MarkClock = new System.Diagnostics.Stopwatch();
        static double _lastMark;

        static void StartMarks()
        {
            if (Timings == null) return;
            MarkClock.Restart();
            _lastMark = 0;
        }

        static void Mark(string step)
        {
            if (Timings == null) return;
            double now = MarkClock.Elapsed.TotalMilliseconds;
            Timings.Add((step, now - _lastMark));
            _lastMark = now;
        }

        CharacterBlendshapes _shapes;
        bool _dirty = true;
        // pose correctives (GarmentPose: arms, legs, seat, crouch) change every frame of a walk. Each change used to start a whole
        // chain fit (a new cloth shape = no stored answer: 26-100 ms of rays every frame). The first one after any other change still
        // fits at once (the arms settling at spawn), later ones at most every PoseSolveSeconds; a still pose ends where it did before.
        bool _poseDirty, _poseSolved;
        float _lastSolve = float.NegativeInfinity;

        /// <summary>Seconds between chain fits while only pose correctives move the cloth (a walk, a run).</summary>
        public static float PoseSolveSeconds = 1f;

        static bool FollowsPose(string n) =>
            n.StartsWith("ClothPose", StringComparison.Ordinal) || n.StartsWith("ClothShade", StringComparison.Ordinal) ||
            n.StartsWith("ClothLayerStride", StringComparison.Ordinal) || n.StartsWith("ClothLayerSeat", StringComparison.Ordinal) ||
            n.StartsWith("ClothLayerCrouch", StringComparison.Ordinal) || n.StartsWith("ClothLayerBend", StringComparison.Ordinal) ||
            n.StartsWith("ClothTuckUnderTopSeat", StringComparison.Ordinal);

        void OnEnable()
        {
            if (TryGetComponent(out _shapes)) _shapes.Changed += OnShapeChanged;
            _dirty = true;
        }

        void OnDisable()
        {
            if (_shapes != null) _shapes.Changed -= OnShapeChanged;
        }

        void OnShapeChanged(string name)
        {
            if (name == null) { _dirty = true; _poseSolved = false; }
            else if (name.StartsWith(Prefix, StringComparison.Ordinal)) return;
            else if (FollowsPose(name))
            {
                if (_dirty) return;
                if (!_poseSolved) { _dirty = true; _poseSolved = true; }
                else _poseDirty = true;
            }
            else if (name.StartsWith("Body", StringComparison.Ordinal) || name.StartsWith("Cloth", StringComparison.Ordinal)) { _dirty = true; _poseSolved = false; }
        }

        void LateUpdate()
        {
            if (_poseDirty && !_dirty && Time.realtimeSinceStartup - _lastSolve >= PoseSolveSeconds) _dirty = true;
            if (_dirty) Solve();
        }

        /// <summary>Measure the worn tops and set the lift shapes now.</summary>
        public void Solve()
        {
            _dirty = false;
            _poseDirty = false;
            _lastSolve = Time.realtimeSinceStartup;
            var lift = new float[Count + 1];
            bool over = false;
            float settle = 0f;
            var body = BodyBind.BodyRenderer(gameObject);
            var bind = BodyBind.Of(body);
            if (TryGetComponent<CharacterParts>(out var parts) && body != null && bind != null)
            {
                var tops = new List<SkinnedMeshRenderer>();
                tops.AddRange(parts.Get(CharacterOutfit.PartSlot(ClothingSlot.Top)));
                tops.RemoveAll(r => r == null || !r.enabled);
                var outers = new List<SkinnedMeshRenderer>(parts.Get(CharacterOutfit.PartSlot(ClothingSlot.Outerwear)));
                outers.RemoveAll(r => r == null || !r.enabled);
                foreach (var chain in parts.Get(CharacterOutfit.PartSlot(ClothingSlot.Neck)))
                    if (chain != null) over |= Measure(chain, tops, outers, body, bind, lift, ref settle);
            }
            Lift = lift;
            OverCloth = over;
            if (_shapes == null && !TryGetComponent(out _shapes)) return;
            for (int k = 0; k <= Count; k++)
            {
                string name = k < Count ? Shape(k) : PendantShape;
                float w = Mathf.Clamp(lift[k] / Unit, 0f, 3.2f);
                bool has = _shapes.Has(name);
                // no chain worn: a 0 already remembered needs no Set (13 Sets every fit, for shapes nothing has, after a chain came off)
                if (!has && w == 0f && _shapes.Get(name) == 0f) continue;
                if (Mathf.Abs(_shapes.Get(name) - w) > 1e-4f || !has) _shapes.Set(name, w);
            }
            if (_shapes.Has(SettleShape)) _shapes.Set(SettleShape, settle);
        }

        // ------------------------------------------------------------------ measuring

        sealed class MeshData
        {
            /// <summary>Which reading of the mesh this is: a stored answer (<see cref="Answer"/>) holds only for the reading it was
            /// worked out on.</summary>
            public readonly long serial = ++_serials;
            public Vector3[] positions;
            public int[] triangles;
            public Vector2[] fit;
            public bool[] isLift;
            public Vector3[] liftDir;
            public int settleIndex = -1;
            readonly Dictionary<int, Vector3[]> _deltas = new Dictionary<int, Vector3[]>();

            public Vector3[] Delta(Mesh mesh, int shape)
            {
                if (!_deltas.TryGetValue(shape, out var d))
                {
                    d = new Vector3[positions.Length];
                    mesh.GetBlendShapeFrameVertices(shape, mesh.GetBlendShapeFrameCount(shape) - 1, d, null, null);
                    _deltas[shape] = d;
                }
                return d;
            }
        }

        sealed class NearCloth
        {
            public int[] verts;
            public int[] tris; // indices into verts (3 per triangle)
        }

        // keyed by EntityId: holding the meshes kept every garment a chain was ever fitted over loaded (clothing loads on demand since
        // 2026-12-04); both are cleared past 64 meshes. A garment copy shared by the characters in the same look (GarmentCopies, 2026-12-05)
        // is keyed per renderer as well: each character had a copy of its own before, so the cloth near the chain, picked inside a box
        // round where THAT character's chain lies (ClothNear), was picked per character; it still is, and the caches fill and clear as before.
        static readonly Dictionary<(EntityId mesh, EntityId owner), MeshData> Meshes = new Dictionary<(EntityId, EntityId), MeshData>();
        static readonly Dictionary<(EntityId garment, EntityId owner, EntityId chain), NearCloth> Nearby = new Dictionary<(EntityId, EntityId, EntityId), NearCloth>();
        static long _serials;

        /// <summary>The renderer whose own entries its mesh gets: itself when it wears a shared garment copy, none otherwise.</summary>
        static EntityId Owner(SkinnedMeshRenderer r) =>
            r != null && r.TryGetComponent<OwnedMesh>(out var own) && GarmentCopies.IsShared(own.mesh) ? r.GetEntityId() : EntityId.None;

        static MeshData Data(Mesh mesh, EntityId owner)
        {
            if (mesh == null || !mesh.isReadable) return null;
            if (Meshes.TryGetValue((mesh.GetEntityId(), owner), out var d)) return d;
            if (Meshes.Count > 64)
            {
                Meshes.Clear();
                Nearby.Clear();
                ForgetAnswers();   // made on readings that are gone (their serials never come back)
            }
            d = new MeshData { positions = mesh.vertices, triangles = mesh.triangles, isLift = new bool[mesh.blendShapeCount] };
            for (int s = 0; s < mesh.blendShapeCount; s++)
            {
                string name = CharacterBlendshapes.CleanName(mesh.GetBlendShapeName(s));
                d.isLift[s] = name.StartsWith(Prefix, StringComparison.Ordinal);
                if (name == SettleShape) d.settleIndex = s;
            }
            if (mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord1))
            {
                var fit = new List<Vector2>();
                mesh.GetUVs(1, fit);
                d.fit = fit.ToArray();
            }
            Meshes[(mesh.GetEntityId(), owner)] = d;
            return d;
        }

        /// <summary>Positions (mesh space) of the given vertices with the renderer's current shape weights (the lift shapes left out).</summary>
        static Vector3[] Current(SkinnedMeshRenderer r, MeshData d, int[] only)
        {
            var mesh = ClothLod.Full(r); // its own mesh, not a far level
            var p = new Vector3[only.Length];
            for (int i = 0; i < only.Length; i++) p[i] = d.positions[only[i]];
            for (int s = 0; s < mesh.blendShapeCount; s++)
            {
                float w = r.GetBlendShapeWeight(s) / 100f;
                if (Mathf.Abs(w) < 1e-4f || d.isLift[s] || s == d.settleIndex) continue;
                var delta = d.Delta(mesh, s);
                for (int i = 0; i < only.Length; i++) p[i] += delta[only[i]] * w;
            }
            return p;
        }

        static int Bin(Vector2 fit) => fit.y < 0.5f ? Mathf.FloorToInt(Mathf.Repeat(fit.x, 1f) * Bins) % Bins : fit.y < 1.5f ? Bins : -1;

        /// <summary>The outerwear lies over the pendant: a jacket zipped up, a pullover. An open front leaves it clear (a few rays may
        /// graze a lapel).</summary>
        static bool Closed(List<int> pendant, Vector3[] cur, Vector3 d, List<Vector3> outer)
        {
            if (outer.Count == 0) return false;
            if (pendant.Count == 0) return true; // no pendant to go by: over everything, as before
            int step = Mathf.Max(1, pendant.Count / 40), cast = 0, hit = 0;
            for (int j = 0; j < pendant.Count; j += step)
            {
                cast++;
                var o = cur[pendant[j]] - d * Start;
                for (int t = 0; t + 2 < outer.Count; t += 3)
                    if (Ray(o, d, outer[t], outer[t + 1], outer[t + 2]) > 0f) { hit++; break; }
            }
            return hit > 0.3f * cast;
        }

        /// <summary>Lift needed by one chain over these tops (max-ed into <paramref name="lift"/>). True when cloth lies under it.</summary>
        static bool Measure(SkinnedMeshRenderer chain, List<SkinnedMeshRenderer> tops, List<SkinnedMeshRenderer> outers, SkinnedMeshRenderer body, BodyBind bind, float[] lift, ref float settle)
        {
            StartMarks();
            var mesh = ClothLod.Full(chain); // its own mesh, not a far level
            var data = Data(mesh, Owner(chain));
            Mark("chain data");
            if (data?.fit == null || tops.Count + outers.Count == 0) return false;
            var toBody = PersonalFace.PartToBody(chain, mesh, body, bind);
            if (!toBody.HasValue) return false;
            var m = toBody.Value;
            Mark("chain to body");
            int n = data.positions.Length;
            if (data.liftDir == null)
            {
                // The periodic lift shapes sum to Unit times each link's support direction.
                data.liftDir = new Vector3[n];
                for (int s = 0; s < mesh.blendShapeCount; s++)
                    if (data.isLift[s])
                    {
                        var delta = data.Delta(mesh, s);
                        for (int i = 0; i < n; i++) data.liftDir[i] += delta[i];
                    }
            }
            Mark("lift dirs");
            var all = new int[n];
            for (int i = 0; i < n; i++) all[i] = i;
            var cur = Current(chain, data, all);
            Mark("chain current");

            // bins along the chain (and the pendant, bin = Bins): their vertices (body frame) and lift direction
            var members = new List<int>[Bins + 1];
            for (int b = 0; b <= Bins; b++) members[b] = new List<int>();
            var dir = new Vector3[Bins + 1];
            var site = new float[Bins + 1];
            var box = new Bounds();
            bool first = true;
            for (int i = 0; i < n; i++)
            {
                int b = Bin(data.fit[i]);
                if (b < 0) continue;
                cur[i] = m.MultiplyPoint3x4(cur[i]);
                dir[b] += m.MultiplyVector(data.liftDir[i]);
                if (b < Bins) site[b] += Mathf.Repeat(data.fit[i].x, 1f);
                members[b].Add(i);
                if (first) box = new Bounds(cur[i], Vector3.zero);
                else box.Encapsulate(cur[i]);
                first = false;
            }
            if (first) return false;
            for (int b = 0; b <= Bins; b++)
            {
                dir[b] = dir[b].sqrMagnitude > 1e-12f ? dir[b].normalized : Vector3.forward;
                if (members[b].Count > 0) site[b] /= members[b].Count;
            }

            // the cloth around the chain (triangles, body frame), with every shape it wears now
            box.Expand(2f * (MaxLift + Start));
            Mark("bins");
            var cloth = new List<Vector3>();
            foreach (var top in tops) ClothNear(top, mesh, body, bind, box, cloth);
            // an OPEN jacket goes on over the chain (2026-12-09, the user: the chain lay over the outside of the windbreaker's stand
            // collar): its cloth counts only when it lies over the pendant, i.e. the jacket is closed there
            if (outers.Count > 0)
            {
                var jacket = new List<Vector3>();
                foreach (var outer in outers) ClothNear(outer, mesh, body, bind, box, jacket);
                if (Closed(members[Bins], cur, dir[Bins], jacket)) cloth.AddRange(jacket);
            }
            if (cloth.Count == 0) return false;

            // lift each stretch needs: rays from its vertices out along the skin's normal; a vertex under cloth must rise past the first
            // layer it meets (+ that layer's thickness + air); the stretch takes a high percentile of its vertices' needs.
            // Every ray is cast at once, on every core (2026-12-05, work/spawn_speed: this ran on every spawn, ~0.35 s for a chain over a
            // hoodie under a windbreaker); each ray's answer is its own, and the stretches take them in the old order.
            var rayFrom = new List<Vector3>();
            var rayBin = new List<int>();
            var firstRay = new int[Bins + 2];
            for (int b = 0; b <= Bins; b++)
            {
                firstRay[b] = rayFrom.Count;
                var list = members[b];
                if (list.Count == 0) continue;
                int rays = b == Bins ? PendantRays : LinkRays;
                int step = Mathf.Max(1, list.Count / rays);
                for (int j = 0; j < list.Count; j += step)
                {
                    var d = dir[b];
                    rayFrom.Add(cur[list[j]] - d * Start);
                    rayBin.Add(b);
                }
            }
            firstRay[Bins + 1] = rayFrom.Count;

            // From here on this reads only the chain's own data (fixed per reading of the mesh: places along the chain, lift directions,
            // the settle shape), m, dir / site / members (from those), the rays' starts, the pendant's vertices and the cloth. The same
            // numbers give the same answer, so a character in the same look and body shape takes the one worked out before (2026-12-05,
            // work/chain_reuse: the rays and the plate were ~60 ms of every spawn wearing a chain). Reading anything else below this
            // line means adding it to Key and Same.
            var pendant = members[Bins];
            ulong key = Key(mesh, data, m, rayFrom, cur, pendant, cloth);
            var known = Find(key, mesh, data, m, rayFrom, cur, pendant, cloth);
            if (known != null)
            {
                for (int k = 0; k < Count; k++) lift[k] = Mathf.Max(lift[k], known.heights[k]);
                lift[Count] = Mathf.Max(lift[Count], known.front);
                if (known.settled) settle = known.settle;
                Mark("answer known");
                return known.over;
            }
            Mark("answer looked up");
            var layerAt = new float[rayFrom.Count];
            System.Threading.Tasks.Parallel.For(0, rayFrom.Count, () => new List<float>(), (r, _, hits) =>
            {
                layerAt[r] = FirstLayer(rayFrom[r], dir[rayBin[r]], MaxLift + Start, cloth, hits);
                return hits;
            }, _ => { });
            if (Timings != null) Mark("rays:" + rayFrom.Count + "x" + cloth.Count / 3);

            var need = new float[Bins + 1];
            var needs = new List<float>();
            bool over = false;
            for (int b = 0; b <= Bins; b++)
            {
                var list = members[b];
                if (list.Count == 0) continue;
                int cast = 0;
                needs.Clear();
                float fromFront = Mathf.Min(site[b], 1f - site[b]);
                for (int r = firstRay[b]; r < firstRay[b + 1]; r++)
                {
                    cast++;
                    var d = dir[b];
                    float h = layerAt[r];
                    if (h == float.MaxValue) continue;
                    // A raised hood canopy behind the traps can hang well above the shoulder; ignore distant back-of-neck canopy
                    // hits, but always clear the front and side collar/hood roll (bins 9, 38 on hoodies sit around fromFront ~0.19-0.24).
                    if (fromFront > 0.25f && d.y > 0.72f && h > Start + 0.036f) continue;
                    needs.Add(h - Start + Gap);
                }
                if (needs.Count == 0) continue;
                if (b < Bins && needs.Count < LinkCovered * cast) continue;
                over = true;
                needs.Sort();
                float pct = b == Bins ? PendantPercentile : LinkPercentile;
                need[b] = Mathf.Clamp(needs[Mathf.Clamp((int)((needs.Count - 1) * pct), 0, needs.Count - 1)], 0f, MaxLift);
            }
            Mark("need");
            // Find the smallest control heights that clear the measured cloth.
            // Each contact can release pressure when another one is supporting
            // it. Only pushing upward left bare links floating beside collars.
            // The pendant adds a contact at the exact position of its bail, t=0.
            var basis = new float[Bins + 1, Count];
            var norm2 = new float[Bins + 1];
            for (int b = 0; b <= Bins; b++)
                for (int k = 0; k < Count; k++)
                {
                    float share = Basis(k, site[b]);
                    basis[b, k] = share;
                    norm2[b] += share * share;
                }
            var pressure = new float[Bins + 1];
            var heights = new float[Count];
            for (int pass = 0; pass < 48; pass++)
            {
                float largestChange = 0f;
                for (int b = 0; b <= Bins; b++)
                {
                    if (need[b] <= 0f) continue;
                    float height = 0f;
                    for (int k = 0; k < Count; k++)
                        height += basis[b, k] * Mathf.Clamp(heights[k], 0f, MaxLift);
                    float delta = Mathf.Max(-pressure[b], (need[b] - height) / norm2[b]);
                    pressure[b] += delta;
                    for (int k = 0; k < Count; k++) heights[k] += delta * basis[b, k];
                    largestChange = Mathf.Max(largestChange, Mathf.Abs(delta));
                }
                if (largestChange < 0.00002f) break;
            }
            Mark("solve");
            float front = 0f;
            var clamped = new float[Count];
            for (int k = 0; k < Count; k++)
            {
                float height = Mathf.Clamp(heights[k], 0f, MaxLift);
                clamped[k] = height;
                lift[k] = Mathf.Max(lift[k], height);
                front += height * Basis(k, 0f);
            }
            lift[Count] = Mathf.Max(lift[Count], front);
            bool settled = false;
            float settledAt = 0f;
            if (over && data.settleIndex >= 0 && front > Gap)
            {
                var swing = data.Delta(mesh, data.settleIndex);
                settle = settledAt = SettlePlate(members[Bins], data.fit, cur, swing, m, dir[Bins], front, cloth);
                settled = true;
                if (Timings != null) Mark("settle:" + members[Bins].Count);
            }
            var at = new Vector3[pendant.Count];
            for (int j = 0; j < at.Length; j++) at[j] = cur[pendant[j]];
            Keep(new Answer
            {
                key = key, chain = mesh.GetEntityId(), serial = data.serial, m = m, rays = rayFrom.ToArray(), pendant = at, cloth = cloth.ToArray(),
                heights = clamped, front = front, over = over, settled = settled, settle = settledAt,
            });
            Mark("answer kept");
            return over;
        }

        // ------------------------------------------------------------------ answers for the same numbers (work/chain_reuse, 2026-12-05)

        /// <summary>A chain fit worked out before: the numbers it read (to compare them exactly) and what it set.</summary>
        sealed class Answer
        {
            public ulong key;
            public EntityId chain;
            public long serial;
            public Matrix4x4 m;
            public Vector3[] rays, pendant, cloth;
            public float[] heights;   // per control point, clamped as lift takes them
            public float front, settle;
            public bool over, settled;
            public long Bytes => 12L * (rays.Length + pendant.Length + cloth.Length) + 4L * heights.Length + 200;
        }

        /// <summary>Most bytes the stored answers may take (each keeps the numbers it was worked out from, to compare them exactly);
        /// past it the one used longest ago goes. 0 = keep none.</summary>
        public static long AnswerBudgetBytes = 16L << 20;
        static readonly Dictionary<ulong, LinkedListNode<Answer>> AnswerMap = new Dictionary<ulong, LinkedListNode<Answer>>();
        static readonly LinkedList<Answer> AnswerOrder = new LinkedList<Answer>();   // most recently used first
        static long _answerBytes;
        static int _answersKnown, _answersWorked;

        /// <summary>Chain fits that took a stored answer / were worked out (since the domain loaded), answers kept and their bytes.</summary>
        public static (int known, int worked, int kept, long bytes) AnswerStats => (_answersKnown, _answersWorked, AnswerOrder.Count, _answerBytes);

        /// <summary>Lets every stored answer go (SlopCharacters.ReleaseUnused; past 64 measured meshes, with the measurements).</summary>
        public static void ForgetAnswers()
        {
            AnswerMap.Clear();
            AnswerOrder.Clear();
            _answerBytes = 0;
        }

        /// <summary>Lets go of the stored answers and the meshes' measurements and cloth picks too (SlopCharacters.ReleaseUnused).</summary>
        public static void ReleaseUnused()
        {
            ForgetAnswers();
            Meshes.Clear();
            Nearby.Clear();
        }

        static ulong Key(Mesh mesh, MeshData data, Matrix4x4 m, List<Vector3> rays, Vector3[] cur, List<int> pendant, List<Vector3> cloth)
        {
            ulong h = 14695981039346656037UL;
            void W(uint w) => h = (h ^ w) * 1099511628211UL;
            void V(Vector3 v)
            {
                W(unchecked((uint)BitConverter.SingleToInt32Bits(v.x)));
                W(unchecked((uint)BitConverter.SingleToInt32Bits(v.y)));
                W(unchecked((uint)BitConverter.SingleToInt32Bits(v.z)));
            }
            W(unchecked((uint)mesh.GetEntityId().GetHashCode()));
            W(unchecked((uint)data.serial));
            W(unchecked((uint)(data.serial >> 32)));
            for (int i = 0; i < 16; i++) W(unchecked((uint)BitConverter.SingleToInt32Bits(m[i])));
            W(unchecked((uint)rays.Count));
            for (int i = 0; i < rays.Count; i++) V(rays[i]);
            W(unchecked((uint)pendant.Count));
            for (int j = 0; j < pendant.Count; j++) V(cur[pendant[j]]);
            W(unchecked((uint)cloth.Count));
            for (int i = 0; i < cloth.Count; i++) V(cloth[i]);
            return h;
        }

        static bool Bits(Vector3 a, Vector3 b) =>
            BitConverter.SingleToInt32Bits(a.x) == BitConverter.SingleToInt32Bits(b.x) &&
            BitConverter.SingleToInt32Bits(a.y) == BitConverter.SingleToInt32Bits(b.y) &&
            BitConverter.SingleToInt32Bits(a.z) == BitConverter.SingleToInt32Bits(b.z);

        /// <summary>Every number the answer was worked out from, compared bit for bit.</summary>
        static bool Same(Answer a, Mesh mesh, MeshData data, Matrix4x4 m, List<Vector3> rays, Vector3[] cur, List<int> pendant, List<Vector3> cloth)
        {
            if (a.chain != mesh.GetEntityId() || a.serial != data.serial) return false;
            for (int i = 0; i < 16; i++)
                if (BitConverter.SingleToInt32Bits(a.m[i]) != BitConverter.SingleToInt32Bits(m[i])) return false;
            if (a.rays.Length != rays.Count || a.pendant.Length != pendant.Count || a.cloth.Length != cloth.Count) return false;
            for (int i = 0; i < a.rays.Length; i++)
                if (!Bits(a.rays[i], rays[i])) return false;
            for (int j = 0; j < a.pendant.Length; j++)
                if (!Bits(a.pendant[j], cur[pendant[j]])) return false;
            for (int i = 0; i < a.cloth.Length; i++)
                if (!Bits(a.cloth[i], cloth[i])) return false;
            return true;
        }

        static Answer Find(ulong key, Mesh mesh, MeshData data, Matrix4x4 m, List<Vector3> rays, Vector3[] cur, List<int> pendant, List<Vector3> cloth)
        {
            if (AnswerMap.TryGetValue(key, out var node) && Same(node.Value, mesh, data, m, rays, cur, pendant, cloth))
            {
                if (node != AnswerOrder.First)
                {
                    AnswerOrder.Remove(node);
                    AnswerOrder.AddFirst(node);
                }
                _answersKnown++;
                return node.Value;
            }
            _answersWorked++;
            return null;
        }

        static void Keep(Answer a)
        {
            if (AnswerMap.TryGetValue(a.key, out var old))
            {
                AnswerOrder.Remove(old);
                AnswerMap.Remove(a.key);
                _answerBytes -= old.Value.Bytes;
            }
            if (a.Bytes > AnswerBudgetBytes) return;
            AnswerMap[a.key] = AnswerOrder.AddFirst(a);
            _answerBytes += a.Bytes;
            while (_answerBytes > AnswerBudgetBytes && AnswerOrder.Last != null)
            {
                var last = AnswerOrder.Last.Value;
                AnswerOrder.RemoveLast();
                AnswerMap.Remove(last.key);
                _answerBytes -= last.Bytes;
            }
        }

        // Hinge the plate inward about its bail until the first back edge meets
        // fabric. Limit travel to the lift off the original, skin-fitted pose.
        // Each plate vertex finds its own limit, on every core, and the smallest wins: every limit is >= 0 (front > Gap), so this is the
        // number the one-by-one loop (which stopped once it reached 0) found.
        static float SettlePlate(List<int> pendant, Vector2[] fit, Vector3[] cur, Vector3[] swing, Matrix4x4 m,
                                 Vector3 outward, float front, List<Vector3> cloth)
        {
            var limit = new float[pendant.Count];
            System.Threading.Tasks.Parallel.For(0, pendant.Count, j =>
            {
                limit[j] = 1f;
                int i = pendant[j];
                if (fit[i].y < 1.2f) return; // gold plate, excluding pavé stones and the bail
                var travel = m.MultiplyVector(swing[i]);
                float depth = -Vector3.Dot(travel, outward);
                if (depth < 0.0005f) return;
                float amount = Mathf.Min(1f, front / depth);
                float length = travel.magnitude;
                var ray = travel / length;
                var p = cur[i] + outward * front;
                for (int t = 0; t < cloth.Count; t += 3)
                {
                    float hit = Ray(p - ray * Gap, ray, cloth[t], cloth[t + 1], cloth[t + 2]);
                    if (hit > 0f) amount = Mathf.Min(amount, Mathf.Max(0f, (hit - 2f * Gap) / length));
                    if (amount <= 0f) break;
                }
                limit[j] = amount;
            });
            float smallest = 1f;
            foreach (float a in limit) smallest = Mathf.Min(smallest, a);
            return smallest;
        }

        /// <summary>Distance along the ray to the outside of the first contiguous layer of cloth it crosses (chaining consecutive
        /// hits within <see cref="Thick"/> so double-walled folded hoodie collars and layered collar edges are cleared cleanly, while
        /// a distant raised hood canopy past a gap larger than <see cref="Thick"/> is ignored), or float.MaxValue.</summary>
        static float FirstLayer(Vector3 o, Vector3 d, float reach, List<Vector3> tris, List<float> hits)
        {
            hits.Clear();
            for (int t = 0; t + 2 < tris.Count; t += 3)
            {
                float h = Ray(o, d, tris[t], tris[t + 1], tris[t + 2]);
                if (h <= 0f || h > reach) continue;
                hits.Add(h);
            }
            if (hits.Count == 0) return float.MaxValue;
            hits.Sort();
            float layer = hits[0];
            for (int i = 1; i < hits.Count; i++)
            {
                if (hits[i] <= layer + Thick) layer = hits[i];
                else break;
            }
            return layer;
        }

        /// <summary>Möller-Trumbore, both sides: distance along d, or -1.</summary>
        static float Ray(Vector3 o, Vector3 d, Vector3 a, Vector3 b, Vector3 c)
        {
            var e1 = b - a;
            var e2 = c - a;
            var p = Vector3.Cross(d, e2);
            float det = Vector3.Dot(e1, p);
            if (det > -1e-12f && det < 1e-12f) return -1f;
            float inv = 1f / det;
            var s = o - a;
            float u = Vector3.Dot(s, p) * inv;
            if (u < 0f || u > 1f) return -1f;
            var q = Vector3.Cross(s, e1);
            float v = Vector3.Dot(d, q) * inv;
            if (v < 0f || u + v > 1f) return -1f;
            return Vector3.Dot(e2, q) * inv;
        }

        /// <summary>The garment's triangles near the chain (body frame, 3 points each), with its current shapes.</summary>
        static void ClothNear(SkinnedMeshRenderer top, Mesh chainMesh, SkinnedMeshRenderer body, BodyBind bind, Bounds box, List<Vector3> into)
        {
            var mesh = ClothLod.Full(top); // its own mesh, not a far level
            var owner = Owner(top);
            var data = Data(mesh, owner);
            Mark("top data");
            if (data == null) return;
            var toBody = PersonalFace.PartToBody(top, mesh, body, bind);
            if (!toBody.HasValue) return;
            var m = toBody.Value;
            Mark("top to body");
            string pick = "pick";
            if (!Nearby.TryGetValue((mesh.GetEntityId(), owner, AssetKey.Of(chainMesh)), out var near))
            {
                pick = "pick new";
                var inBox = new bool[data.positions.Length];
                for (int i = 0; i < data.positions.Length; i++)
                    inBox[i] = box.Contains(m.MultiplyPoint3x4(data.positions[i]));
                var map = new Dictionary<int, int>();
                var vList = new List<int>();
                var tList = new List<int>();
                int AddV(int vi)
                {
                    if (!map.TryGetValue(vi, out int idx)) { idx = vList.Count; map[vi] = idx; vList.Add(vi); }
                    return idx;
                }
                var tris = data.triangles;
                for (int t = 0; t + 2 < tris.Length; t += 3)
                {
                    int a = tris[t], b = tris[t + 1], c = tris[t + 2];
                    if (!inBox[a] && !inBox[b] && !inBox[c]) continue;
                    tList.Add(AddV(a));
                    tList.Add(AddV(b));
                    tList.Add(AddV(c));
                }
                Nearby[(mesh.GetEntityId(), owner, AssetKey.Of(chainMesh))] = near = new NearCloth { verts = vList.ToArray(), tris = tList.ToArray() };
            }
            Mark(pick);
            if (near.tris.Length == 0) return;
            var cur = Current(top, data, near.verts);
            for (int i = 0; i < cur.Length; i++) cur[i] = m.MultiplyPoint3x4(cur[i]);
            foreach (int i in near.tris) into.Add(cur[i]);
            if (Timings != null) Mark("top current:" + near.verts.Length);
        }
    }
}
