using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;

namespace SlopCreator.Characters
{
    /// <summary>
    /// Runtime keep-out (2026-12-04 prototype; the user: every fix brought another patch of skin through the clothes). Until now
    /// every case was baked into the garments ahead of time (a corrective per slider, per pose, per pair), and the game adds those
    /// up: right only in the cases someone baked. Here the clothes check the body every frame instead: after Unity has posed the
    /// body (sliders, animation, everything), each garment's shader looks at the skin under each cloth vertex and moves the cloth out
    /// wherever the skin came closer than it was in the bind pose (and closer than <see cref="Gap"/>). It works for any slider mix,
    /// clip and frame because nothing is precomputed per case.
    /// How: once per garment mesh, every cloth vertex is bound (bind pose, the garment's root-bone space) to up to 8 body vertices
    /// round the point under it, with the cloth's height over each one's tangent plane at rest. Each frame the body's skinned
    /// vertices (the GPU skinning output, <see cref="SkinnedMeshRenderer.GetVertexBuffer"/>) go to the garments' MaterialPropertyBlocks,
    /// and every pass of SlopCreator/Cloth tests the cloth against those planes in its vertex stage (ClothKeepOut.hlsl). The baked
    /// correctives stay as they are; this only catches what they miss.
    /// Not covered yet: skin of another body part than the one under the cloth in the bind pose (the other thigh in a sprint, the
    /// thigh rising into a hoodie's hem seated), cloth through cloth, seams pulling open. Off unless <see cref="Enabled"/>.
    /// </summary>
    [ExecuteAlways, DisallowMultipleComponent]
    public sealed class ClothKeepOut : MonoBehaviour
    {
        /// <summary>The switch (prototype: off unless a test or the creator turns it on). Read by <see cref="Sync"/>.</summary>
        public static bool Enabled;
        /// <summary>Cloth comes no closer to the skin than this (m), unless it was closer in the bind pose.</summary>
        public static float Gap = 0.004f;
        /// <summary>A body vertex's plane counts fully up to 40 % of this far sideways from the cloth (m), not at all past it.</summary>
        public static float Lateral = 0.02f;
        /// <summary>Cloth deeper than this behind a body vertex's plane lies over another part of the body (m): that one is ignored.</summary>
        public static float Depth = 0.04f;
        /// <summary>No cloth vertex moves further than this (m).</summary>
        public static float MaxMove = 0.03f;
        /// <summary>Body vertices this close to a cloth vertex in the bind pose are its candidates (m).</summary>
        public static float Radius = 0.06f;
        /// <summary>...and at most this far sideways of it, along their own normal (m).</summary>
        public static float PickLateral = 0.03f;
        /// <summary>Candidates of one cloth vertex are at least this far apart (m): they cover the skin round the point under it.</summary>
        public static float Spacing = 0.008f;
        public const int Candidates = 8;
        public const string Keyword = "SLOP_KEEP_OUT";
        static readonly ClothingSlot[] Slots = { ClothingSlot.Top, ClothingSlot.Outerwear, ClothingSlot.Bottom };

        static readonly int IdOn = Shader.PropertyToID("_KeepOut");
        static readonly int IdParams = Shader.PropertyToID("_KeepOutParams");
        static readonly int IdLayout = Shader.PropertyToID("_KeepOutLayout");
        static readonly int IdBodyToCloth = Shader.PropertyToID("_KeepOutBodyToCloth");
        static readonly int IdBody = Shader.PropertyToID("_KeepOutBody");
        static readonly int IdCand = Shader.PropertyToID("_KeepOutCand");
        static readonly int IdRest = Shader.PropertyToID("_KeepOutRest");

        sealed class Garment
        {
            public SkinnedMeshRenderer smr;
            public Mesh mesh;              // the mesh the binding was made for
            public int materials;
            public float unitsPerMeter;    // the garment's root-bone space
            public uint[] cand;            // 8 per vertex, body vertex index or uint.MaxValue
            public float[] rest;           // 8 per vertex: the cloth's height over that vertex's plane at rest (root-bone units)
            public int bound;              // vertices with at least one candidate
            public GraphicsBuffer candBuffer, restBuffer;

            public void Release()
            {
                candBuffer?.Release();
                restBuffer?.Release();
                candBuffer = restBuffer = null;
            }
        }

        static readonly List<ClothKeepOut> Live = new List<ClothKeepOut>();
        static bool _hooked;
        static MaterialPropertyBlock _mpb;

        SkinnedMeshRenderer _body;
        bool _motionVectorsWere = true, _motionVectorsChanged;
        Vector4 _layout;
        Mesh _layoutMesh;
        GraphicsBuffer _held;   // this frame's handle on the body's skinned vertices (disposed when the next one is set)
        readonly List<Garment> _garments = new List<Garment>();

        /// <summary>Number of garments bound right now (tests, reports).</summary>
        public int GarmentCount => _garments.Count;

        /// <summary>After the outfit changed (CharacterOutfit.Apply): binds the worn tops, outerwear and bottoms, or switches off.</summary>
        public static void Sync(GameObject character)
        {
            if (character == null) return;
            character.TryGetComponent<ClothKeepOut>(out var k);
            bool can = Enabled && SystemInfo.graphicsShaderLevel >= 45;
            if (!can)
            {
                if (k != null) k.enabled = false;
                if (!Enabled) Shader.DisableKeyword(Keyword); // switched off: the shaders' keep-out variant goes too
                return;
            }
            Shader.EnableKeyword(Keyword);
            if (k == null) k = character.AddComponent<ClothKeepOut>();
            k.enabled = true;
            k.Rebuild();
        }

        void Rebuild()
        {
            _body = BodyBind.BodyRenderer(gameObject);
            var keep = new List<Garment>();
            if (_body != null && _body.sharedMesh != null && TryGetComponent<CharacterParts>(out var parts))
            {
                _body.vertexBufferTarget |= GraphicsBuffer.Target.Raw;
                // one skinned vertex buffer, not two (motion vectors keep last frame's): the buffer the cloth reads is then always the
                // one skinned for the frame being drawn, also when a batch render skins during Camera.Render
                if (!_motionVectorsChanged)
                {
                    _motionVectorsWere = _body.skinnedMotionVectors;
                    _motionVectorsChanged = true;
                }
                _body.skinnedMotionVectors = false;
                foreach (var slot in Slots)
                    foreach (var smr in parts.Get(CharacterOutfit.PartSlot(slot)))
                    {
                        if (smr == null || smr.sharedMesh == null) continue;
                        var g = _garments.Find(x => x.smr == smr && x.mesh == smr.sharedMesh && x.candBuffer != null);
                        if (g == null) g = Bind(smr, _body);
                        if (g != null) keep.Add(g);
                    }
            }
            foreach (var g in _garments)
                if (!keep.Contains(g))
                {
                    if (g.smr != null) Write(g, false, null, Matrix4x4.identity);
                    g.Release();
                }
            _garments.Clear();
            _garments.AddRange(keep);
            if (_garments.Count == 0) { _held?.Dispose(); _held = null; } // nothing reads the body's buffer any more
        }

        static int IndexOf(Transform[] bones, string name)
        {
            for (int i = 0; i < bones.Length; i++)
                if (bones[i] != null && bones[i].name == name) return i;
            return -1;
        }

        static long Key(int x, int y, int z) => ((long)(x + 1048576) << 42) | ((long)(y + 1048576) << 21) | (long)(z + 1048576);

        /// <summary>Binds one garment mesh to the body (bind pose, the garment's root-bone space): see the class notes.</summary>
        static Garment Bind(SkinnedMeshRenderer cloth, SkinnedMeshRenderer body)
        {
            var root = cloth.rootBone;
            var cm = cloth.sharedMesh;
            var bm = body.sharedMesh;
            if (root == null || !cm.isReadable || !bm.isReadable) return null;
            int rc = IndexOf(cloth.bones, root.name), rb = IndexOf(body.bones, root.name);
            var cbp = cm.bindposes;
            var bbp = bm.bindposes;
            if (rc < 0 || rb < 0 || rc >= cbp.Length || rb >= bbp.Length) return null;
            Matrix4x4 toRootC = cbp[rc], toRootB = bbp[rb];   // mesh space -> the root bone's space at bind
            // root-bone units per metre: the Hips -> Head distance in that space over the same in metres (BodyBind)
            float upm = 1f;
            var bind = BodyBind.Of(body);
            int hips = IndexOf(body.bones, "Hips"), head = IndexOf(body.bones, "Head");
            if (bind != null && hips >= 0 && head >= 0 && bind.Has("Hips") && bind.Has("Head"))
            {
                Vector3 a = toRootB.MultiplyPoint3x4(bbp[hips].inverse.GetColumn(3));
                Vector3 b = toRootB.MultiplyPoint3x4(bbp[head].inverse.GetColumn(3));
                float m = (bind.Bone("Head") - bind.Bone("Hips")).magnitude;
                if (m > 1e-4f && (b - a).magnitude > 1e-6f) upm = (b - a).magnitude / m;
            }
            float inv = 1f / upm;

            var bv = bm.vertices;
            var bnRaw = bm.normals;
            int nb = bv.Length;
            var bp = new Vector3[nb];
            var bn = new Vector3[nb];
            float cell = Radius;
            var grid = new Dictionary<long, List<int>>();
            for (int i = 0; i < nb; i++)
            {
                bp[i] = toRootB.MultiplyPoint3x4(bv[i]) * inv;
                bn[i] = i < bnRaw.Length ? toRootB.MultiplyVector(bnRaw[i]).normalized : Vector3.up;
                long key = Key(Mathf.FloorToInt(bp[i].x / cell), Mathf.FloorToInt(bp[i].y / cell), Mathf.FloorToInt(bp[i].z / cell));
                if (!grid.TryGetValue(key, out var list)) grid[key] = list = new List<int>();
                list.Add(i);
            }

            var cv = cm.vertices;
            int nc = cv.Length;
            if (nc == 0) return null; // an empty mesh: no buffer of 0 elements (GraphicsBuffer throws)
            var g = new Garment
            {
                smr = cloth, mesh = cm, materials = cloth.sharedMaterials.Length, unitsPerMeter = upm,
                cand = new uint[nc * Candidates], rest = new float[nc * Candidates]
            };
            float r2 = Radius * Radius, sp2 = Spacing * Spacing;
            var found = new List<(float lat, int j, float h)>(256);
            var chosen = new int[Candidates];
            // vertices on one spot (seams, UV splits) share one binding, so a seam never opens because its two sides were bound apart
            var spot = new Dictionary<long, int>();
            for (int v = 0; v < nc; v++)
            {
                Vector3 c = toRootC.MultiplyPoint3x4(cv[v]) * inv;
                long sk = Key(Mathf.RoundToInt(c.x * 1000f), Mathf.RoundToInt(c.y * 1000f), Mathf.RoundToInt(c.z * 1000f));
                if (spot.TryGetValue(sk, out int twin))
                {
                    System.Array.Copy(g.cand, twin * Candidates, g.cand, v * Candidates, Candidates);
                    System.Array.Copy(g.rest, twin * Candidates, g.rest, v * Candidates, Candidates);
                    if (g.cand[v * Candidates] != uint.MaxValue) g.bound++;
                    continue;
                }
                spot[sk] = v;
                found.Clear();
                int cx = Mathf.FloorToInt(c.x / cell), cy = Mathf.FloorToInt(c.y / cell), cz = Mathf.FloorToInt(c.z / cell);
                for (int dx = -1; dx <= 1; dx++)
                for (int dy = -1; dy <= 1; dy++)
                for (int dz = -1; dz <= 1; dz++)
                {
                    if (!grid.TryGetValue(Key(cx + dx, cy + dy, cz + dz), out var list)) continue;
                    foreach (int j in list)
                    {
                        Vector3 d = c - bp[j];
                        if (d.sqrMagnitude > r2) continue;
                        float h = Vector3.Dot(d, bn[j]);
                        if (h < -0.005f) continue;
                        float lat = (d - h * bn[j]).magnitude;
                        if (lat > PickLateral) continue;
                        found.Add((lat, j, h));
                    }
                }
                found.Sort((p, q) => p.lat.CompareTo(q.lat));
                int picked = 0;
                for (int t = 0; t < found.Count && picked < Candidates; t++)
                {
                    int j = found[t].j;
                    bool apart = true;
                    for (int q = 0; q < picked && apart; q++) apart = (bp[j] - bp[chosen[q]]).sqrMagnitude >= sp2;
                    if (!apart) continue;
                    chosen[picked] = j;
                    g.cand[v * Candidates + picked] = (uint)j;
                    g.rest[v * Candidates + picked] = found[t].h * upm;
                    picked++;
                }
                if (picked > 0) g.bound++;
                for (int t = picked; t < Candidates; t++)
                {
                    g.cand[v * Candidates + t] = uint.MaxValue;
                    g.rest[v * Candidates + t] = 0f;
                }
            }
            g.candBuffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, nc * 2, 16);
            g.candBuffer.SetData(g.cand);
            g.restBuffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, nc * 2, 16);
            g.restBuffer.SetData(g.rest);
            return g;
        }

        static void BeforeRender(ScriptableRenderContext context, List<Camera> cameras)
        {
            for (int i = Live.Count - 1; i >= 0; i--)
                if (Live[i] != null) Live[i].Push();
        }

        void OnEnable()
        {
            if (!Live.Contains(this)) Live.Add(this);
            if (!_hooked)
            {
                RenderPipelineManager.beginContextRendering += BeforeRender;
                _hooked = true;
            }
        }

        void OnDisable()
        {
            Live.Remove(this);
            foreach (var g in _garments)
                if (g.smr != null) Write(g, false, null, Matrix4x4.identity);
            if (_body != null && _motionVectorsChanged) _body.skinnedMotionVectors = _motionVectorsWere;
            _motionVectorsChanged = false;
            _held?.Dispose(); // the body's skinned vertex buffer handle was held until the component was destroyed
            _held = null;
        }

        void OnDestroy()
        {
            foreach (var g in _garments) g.Release();
            _garments.Clear();
            _held?.Dispose();
            _held = null;
        }

        /// <summary>The body's skinned vertex buffer: stride, position offset, normal offset (bytes).</summary>
        Vector4 Layout(GraphicsBuffer buffer)
        {
            var mesh = _body.sharedMesh;
            if (_layoutMesh != mesh || _layout.x != buffer.stride)
            {
                int po = 0, no = 12;
                if (mesh != null && mesh.GetVertexAttributeStream(VertexAttribute.Position) == 0 && mesh.GetVertexAttributeStream(VertexAttribute.Normal) == 0)
                {
                    po = mesh.GetVertexAttributeOffset(VertexAttribute.Position);
                    no = mesh.GetVertexAttributeOffset(VertexAttribute.Normal);
                }
                _layout = new Vector4(buffer.stride, po, no, 0f);
                _layoutMesh = mesh;
            }
            return _layout;
        }

        void Push()
        {
            if (_body == null || _garments.Count == 0) return;
            GraphicsBuffer buffer = null;
            if (Enabled) buffer = _body.GetVertexBuffer();
            bool on = buffer != null && (buffer.target & GraphicsBuffer.Target.Raw) != 0;
            var layout = on ? Layout(buffer) : Vector4.zero;
            foreach (var g in _garments)
            {
                if (g.smr == null || g.candBuffer == null) continue;
                var toCloth = g.smr.rootBone != null && _body.rootBone != null
                    ? g.smr.rootBone.worldToLocalMatrix * _body.rootBone.localToWorldMatrix : Matrix4x4.identity;
                if (on) Write(g, true, buffer, toCloth, layout);
                else Write(g, false, null, Matrix4x4.identity);
            }
            _held?.Dispose();
            _held = buffer;
        }

        static void Write(Garment g, bool on, GraphicsBuffer body, Matrix4x4 toCloth, Vector4 layout = default)
        {
            _mpb ??= new MaterialPropertyBlock();
            var r = g.smr;
            // the renderer's own block, and every per-material block other components made (CharacterOutfit.Tint): those replace the
            // renderer's block for their material. Never create a per-material block: it would hide the renderer's (as CharacterStyle).
            r.GetPropertyBlock(_mpb);
            Fill(g, on, body, toCloth, layout);
            r.SetPropertyBlock(_mpb);
            for (int i = 0; i < g.materials; i++)
            {
                r.GetPropertyBlock(_mpb, i);
                if (_mpb.isEmpty) continue;
                Fill(g, on, body, toCloth, layout);
                r.SetPropertyBlock(_mpb, i);
            }
        }

        static void Fill(Garment g, bool on, GraphicsBuffer body, Matrix4x4 toCloth, Vector4 layout)
        {
            _mpb.SetFloat(IdOn, on ? 1f : 0f);
            if (!on) return;
            _mpb.SetVector(IdParams, new Vector4(Gap, Lateral, Depth, MaxMove) * g.unitsPerMeter);
            _mpb.SetVector(IdLayout, layout);
            _mpb.SetMatrix(IdBodyToCloth, toCloth);
            _mpb.SetBuffer(IdBody, body);
            _mpb.SetBuffer(IdCand, g.candBuffer);
            _mpb.SetBuffer(IdRest, g.restBuffer);
        }

        // ---- QA (ClothClipScan): the GPU's inputs read back, and the move the shader makes computed again on the CPU ----

        /// <summary>QA: reads the body's skinned vertices back and compares them with BakeMesh in the same pose (are the space and
        /// layout what the shader assumes?), then computes on the CPU, from those vertices, the move the shader makes on every bound
        /// garment (vertices moved, the largest move). Call right after a render. One line per check.</summary>
        public static string Probe(GameObject character, bool layout)
        {
            if (character == null || !character.TryGetComponent<ClothKeepOut>(out var k) || k._body == null) return "keep-out: none";
            var body = k._body;
            var sb = new StringBuilder();
            var buffer = body.GetVertexBuffer();
            if (buffer == null) return "keep-out: the body has no skinned vertex buffer yet";
            try
            {
                var lay = k.Layout(buffer);
                int stride = buffer.stride, n = buffer.count;
                var raw = new float[n * stride / 4];
                buffer.GetData(raw);
                var mesh = body.sharedMesh;
                var baked = new Mesh();
                body.BakeMesh(baked, false);   // without the transform's scale: localToWorldMatrix adds it
                var bakedV = baked.vertices;
                var bakedN = baked.normals;
                var toWorld = body.transform.localToWorldMatrix;
                var toRoot = body.rootBone != null ? body.rootBone.worldToLocalMatrix : Matrix4x4.identity;
                int po = (int)lay.y / 4, no = (int)lay.z / 4, sf = stride / 4;
                float upm = k._garments.Count > 0 ? k._garments[0].unitsPerMeter : 1f;
                var gpu = new Vector3[n];
                var gpuN = new Vector3[n];
                double errRoot = 0, errLocal = 0, errN = 0;
                float maxRoot = 0f;
                int samples = 0;
                for (int i = 0; i < n; i++)
                {
                    gpu[i] = new Vector3(raw[i * sf + po], raw[i * sf + po + 1], raw[i * sf + po + 2]);
                    gpuN[i] = new Vector3(raw[i * sf + no], raw[i * sf + no + 1], raw[i * sf + no + 2]);
                    if (i % 17 != 0 || i >= bakedV.Length) continue;
                    var world = toWorld.MultiplyPoint3x4(bakedV[i]);
                    float eRoot = (toRoot.MultiplyPoint3x4(world) - gpu[i]).magnitude / upm;
                    errRoot += eRoot;
                    maxRoot = Mathf.Max(maxRoot, eRoot);
                    errLocal += (bakedV[i] - gpu[i]).magnitude / upm;
                    if (i < bakedN.Length) errN += Vector3.Angle(toRoot.MultiplyVector(toWorld.MultiplyVector(bakedN[i])), gpuN[i]);
                    samples++;
                }
                Object.DestroyImmediate(baked);
                if (layout)
                    sb.Append($"keep-out layout: {n} vertices, stride {stride}, position at {lay.y}, normal at {lay.z} (mesh streams " +
                              $"{mesh.GetVertexAttributeStream(VertexAttribute.Position)}/{mesh.GetVertexAttributeStream(VertexAttribute.Normal)}), " +
                              $"root-bone units per metre {upm:0.###}; GPU vs BakeMesh in root-bone space mean {errRoot / Mathf.Max(1, samples) * 1000:0.##} mm " +
                              $"(max {maxRoot * 1000:0.##}), in the renderer's space {errLocal / Mathf.Max(1, samples) * 1000:0.##} mm, normals " +
                              $"{errN / Mathf.Max(1, samples):0.#} deg\n");

                // the shader's move, on the CPU
                foreach (var g in k._garments)
                {
                    if (g.smr == null) continue;
                    var cb = new Mesh();
                    g.smr.BakeMesh(cb, false);
                    var cv = cb.vertices;
                    Object.DestroyImmediate(cb);
                    var cw = g.smr.transform.localToWorldMatrix;
                    var cr = g.smr.rootBone != null ? g.smr.rootBone.worldToLocalMatrix : Matrix4x4.identity;
                    var toCloth = g.smr.rootBone != null && body.rootBone != null
                        ? g.smr.rootBone.worldToLocalMatrix * body.rootBone.localToWorldMatrix : Matrix4x4.identity;
                    float gap = Gap * g.unitsPerMeter, lateral = Lateral * g.unitsPerMeter, depth = Depth * g.unitsPerMeter, cap = MaxMove * g.unitsPerMeter;
                    int moved = 0, movedBig = 0;
                    float most = 0f;
                    double sum = 0;
                    for (int v = 0; v < cv.Length && v * Candidates < g.cand.Length; v++)
                    {
                        var p = cr.MultiplyPoint3x4(cw.MultiplyPoint3x4(cv[v]));
                        // as ClothKeepOut.hlsl: the candidate nearest the cloth now decides
                        float nearest = float.MaxValue, h = 0f, target = 0f, lat = 0f;
                        for (int t = 0; t < Candidates; t++)
                        {
                            uint b = g.cand[v * Candidates + t];
                            if (b == uint.MaxValue || b >= n) continue;
                            var d = p - toCloth.MultiplyPoint3x4(gpu[b]);
                            float dd = d.sqrMagnitude;
                            if (dd >= nearest) continue;
                            var bnor = toCloth.MultiplyVector(gpuN[b]).normalized;
                            nearest = dd;
                            h = Vector3.Dot(d, bnor);
                            target = Mathf.Min(g.rest[v * Candidates + t], gap);
                            lat = (d - h * bnor).magnitude;
                        }
                        float best = 0f;
                        if (nearest < float.MaxValue && h >= -depth)
                            best = Mathf.Max(0f, (target - h) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.4f * lateral, lateral, lat))));
                        best = Mathf.Min(best, cap) / g.unitsPerMeter;
                        if (best > 0.0005f) { moved++; sum += best; }
                        if (best > 0.005f) movedBig++;
                        most = Mathf.Max(most, best);
                    }
                    string name = g.smr.name.Substring(g.smr.name.IndexOf(':') + 1);
                    sb.Append($"keep-out {name}: {g.bound}/{cv.Length} bound, moved {moved} (> 5 mm {movedBig}), mean {(moved > 0 ? sum / moved * 1000 : 0):0.#} mm, " +
                              $"most {most * 1000:0.#} mm\n");
                }
            }
            finally { buffer.Dispose(); }
            return sb.ToString().TrimEnd('\n');
        }
    }
}
