using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SlopCreator.Characters
{
    /// <summary>
    /// Far characters wear their shape sliders baked in (2026-12-08, work/perf/android/STATUS.md "Far shapes").
    /// Measured: on six dressed men at street distance the body's 17 active blend shapes alone cost 3.5-5 ms of GPU a frame on
    /// the PC, and a phone ran 22-37 ms of GPU per character. A face slider, a body build, the hair's follow keys don't change
    /// from one frame to the next, yet Unity applies every non-zero blend shape to every vertex of the mesh every frame.
    /// Below <see cref="FreezeBelow"/> pixels of character height on the camera that renders, each body, hair, brow, lash and
    /// beard renderer wears a copy of its mesh with the current weights already in the vertices, normals and tangents, and with the
    /// same blend shape NAMES in the same order but no deltas (so every script that sets a weight still finds its index and
    /// changes nothing on screen). Garments are left alone by default (<see cref="Garments"/>: freezing them all but their pose
    /// correctives saved nothing measurable).
    /// Hair with far levels (<see cref="HairFarLods"/>, made by Editor/HairFarLodBuilder.cs) wears, frozen, only the vertices and
    /// triangles of a simplified level: mid under FreezeBelow, far under <see cref="HairFarLods.FarBelow"/>.
    /// What a far character loses: blinks, eye turns, lip sync and the arm-down corrective while frozen (a face at that size is
    /// a few dozen pixels). Slider changes while far are picked up (a re-bake at most every <see cref="RebakeSeconds"/>).
    /// Copies: one per renderer per character while far (body ~2 MB, a braid hairstyle ~10 MB), kept for a quick return, gone
    /// with the character. Play mode only. <see cref="Enabled"/> = false puts every renderer back on its own mesh.
    /// Anything that measures or copies a renderer's mesh must see its own: <see cref="RestoreAll"/> runs at the start of
    /// CharacterAppearance.Apply (the next render freezes again).
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(32500)]
    public sealed class FarShapes : MonoBehaviour
    {
        public static bool Enabled = true;
        /// <summary>Above 1 characters freeze sooner (their screen height is divided by it).</summary>
        public static float Scale = 1f;
        /// <summary>Tests / look-dev: 1 = frozen whatever the size, 0 = never, -1 = by size.</summary>
        public static int Force = -1;
        /// <summary>Character height on screen (px) under which the shapes are baked in; back above this x <see cref="ClothLod.Hysteresis"/>.</summary>
        public static float FreezeBelow = 420f;
        /// <summary>Tests / look-dev: the hair level when frozen (1 mid, 2 far), -1 = by size (<see cref="HairFarLods.FarBelow"/>).</summary>
        public static int ForceLevel = -1;
        public const float RebakeSeconds = 2f;

        sealed class Entry
        {
            public SkinnedMeshRenderer smr;
            public Mesh own, frozen;
            public float[] baked;
            public bool on;
            /// <summary>Hair: the model's far levels (HairFarLodTag); lods[1] / [2] = this character's mid / far mesh, level = the one shown.</summary>
            public HairFarLods.Set set;
            public bool garment;
            public readonly Mesh[] lods = new Mesh[3];
            public int level;
        }

        static readonly List<FarShapes> Live = new List<FarShapes>();
        static bool _hooked;
        readonly List<Entry> _entries = new List<Entry>();
        int _scanFrame = -1000;
        float _checkAt;

        /// <summary>Renderers frozen right now (tests, reports).</summary>
        public int FrozenCount { get { int n = 0; foreach (var e in _entries) if (e.on) n++; return n; } }
        public float LastHeight { get; private set; }

        public static void Ensure(GameObject character)
        {
            if (character == null || !Application.isPlaying) return;
            if (!character.TryGetComponent<FarShapes>(out var f)) f = character.AddComponent<FarShapes>();
            f._scanFrame = -1000;
        }

        /// <summary>Every renderer of the character back on its own mesh now.</summary>
        public static void RestoreAll(GameObject character)
        {
            if (character != null && character.TryGetComponent<FarShapes>(out var f)) f.Restore();
        }

        public void Restore()
        {
            foreach (var e in _entries) { Show(e, 0); e.baked = null; } // whatever runs now may move sliders: bake again on the way back
            _scanFrame = -1000;
        }

        static bool Eligible(SkinnedMeshRenderer r)
        {
            string n = r.name;
            return n == "Body" || n.StartsWith("Hair:", System.StringComparison.Ordinal) || n.StartsWith("Brows:", System.StringComparison.Ordinal) ||
                   n.StartsWith("Lashes:", System.StringComparison.Ordinal) || n.StartsWith("Beard", System.StringComparison.Ordinal) ||
                   (Garments && IsGarment(n));
        }

        /// <summary>Switch: garments freeze too (their pose correctives stay live). Off: measured 2026-12-08 (six dressed men at 12 / 25 m)
        /// it saved nothing (+0.1 / +0.3 ms, within the noise): the live correctives keep Unity's blend shape pass running over the whole
        /// garment, and the copies cost memory. Kept for look-dev.</summary>
        public static bool Garments = false;

        /// <summary>Garments whose shapes are frozen far away: the pieces ClothLod does not swap (shoes and jewelry have levels of their own).</summary>
        public static bool IsGarment(string n) =>
            n.StartsWith("ClothTop:", System.StringComparison.Ordinal) || n.StartsWith("ClothOuterwear:", System.StringComparison.Ordinal) ||
            n.StartsWith("ClothBottom:", System.StringComparison.Ordinal) || n.StartsWith("ClothHeadwear:", System.StringComparison.Ordinal) ||
            n.StartsWith("ClothNeck:", System.StringComparison.Ordinal) || n.StartsWith("ClothHands:", System.StringComparison.Ordinal);

        /// <summary>Shapes the far copy keeps live: a garment's pose correctives (GarmentPose writes them every frame).</summary>
        static bool KeptLive(Mesh own, int s, bool garment) => garment && GarmentPose.Drives(own.GetBlendShapeName(s));

        /// <summary>Shapes that animate (ARKit face, expressions, the arm-down corrective): a change in them is not a reason to re-bake.</summary>
        static bool Animated(string name)
        {
            int dot = name.LastIndexOf('.');
            if (dot >= 0) name = name.Substring(dot + 1);
            return name.StartsWith("eye") || name.StartsWith("jaw") || name.StartsWith("mouth") || name.StartsWith("cheek") ||
                   name.StartsWith("brow") || name.StartsWith("nose") || name.StartsWith("tongue") || name.StartsWith("Anim") ||
                   name == CharacterRig.PoseArmDownL || name == CharacterRig.PoseArmDownR;
        }

        void Scan()
        {
            _scanFrame = Time.frameCount;
            for (int i = _entries.Count - 1; i >= 0; i--)
                if (_entries[i].smr == null || !_entries[i].smr.transform.IsChildOf(transform)) Drop(i);
            if (TryGetComponent<CharacterStyle>(out var style) && style.IsAnime) { Restore(); return; } // AnimeFace keys its copies by mesh
            foreach (var smr in GetComponentsInChildren<SkinnedMeshRenderer>(false))
            {
                if (!Eligible(smr) || smr.sharedMesh == null || !smr.sharedMesh.isReadable || smr.sharedMesh.blendShapeCount == 0) continue;
                if (_entries.Exists(x => x.smr == smr)) continue;
                _entries.Add(new Entry { smr = smr, own = smr.sharedMesh, set = smr.TryGetComponent<HairFarLodTag>(out var tag) ? tag.set : null,
                                         garment = IsGarment(smr.name) });
            }
        }

        void Drop(int i)
        {
            var e = _entries[i];
            if (e.smr != null && e.on) Show(e, 0);
            KillCopies(e);
            _entries.RemoveAt(i);
        }

        void OnEnable()
        {
            if (!Live.Contains(this)) Live.Add(this);
            if (!_hooked) { RenderPipelineManager.beginCameraRendering += OnBeginCamera; _hooked = true; }
        }

        void OnDisable()
        {
            Restore();
            Live.Remove(this);
            if (Live.Count == 0 && _hooked) { RenderPipelineManager.beginCameraRendering -= OnBeginCamera; _hooked = false; }
        }

        void OnDestroy()
        {
            for (int i = _entries.Count - 1; i >= 0; i--) Drop(i);
        }

        static void OnBeginCamera(ScriptableRenderContext context, Camera camera)
        {
            if (camera == null || camera.cameraType != CameraType.Game) return;
            for (int i = Live.Count - 1; i >= 0; i--)
                if (Live[i] != null) Live[i].Note(camera);
        }

        // Swapping a SkinnedMeshRenderer's mesh INSIDE a camera's render (beginCameraRendering) for one with another vertex count
        // stopped its rendering ("data for mesh ... does not match the expected mesh data size and vertex stride", 2026-12-08:
        // the silk press's far level in HairStrandSimRateTests): the render callback only measures, the swap waits for LateUpdate
        // (before the next frame is skinned). The last camera to render decides, as before.
        float _notedPx = -1f;

        void Note(Camera camera)
        {
            _notedPx = ClothLod.ScreenHeight(camera, transform.position, transform.lossyScale.y) / Mathf.Max(0.01f, Scale);
            LastHeight = _notedPx;
        }

        void LateUpdate()
        {
            if (_notedPx < 0f) return;
            float px = _notedPx;
            _notedPx = -1f;
            EvaluateAt(px);
        }

        /// <summary>Measures the character on this camera and swaps at once (tests, tools; outside a render).</summary>
        public void Evaluate(Camera camera)
        {
            EvaluateAt(ClothLod.ScreenHeight(camera, transform.position, transform.lossyScale.y) / Mathf.Max(0.01f, Scale));
        }

        void EvaluateAt(float px)
        {
            if (Time.frameCount - _scanFrame > 30) Scan();
            LastHeight = px;
            bool check = Time.unscaledTime >= _checkAt;
            if (check) _checkAt = Time.unscaledTime + RebakeSeconds;
            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                var e = _entries[i];
                if (e.smr == null) { Drop(i); continue; }
                // someone else put another mesh on it (a personal face, a fitted hair copy, a drape): that is its own mesh now
                var shown = e.smr.sharedMesh;
                if (shown != e.own && shown != e.frozen && shown != e.lods[1] && shown != e.lods[2])
                {
                    KillCopies(e);
                    e.baked = null; e.on = false; e.level = 0;
                    e.own = e.smr.sharedMesh;
                    if (e.own == null || !e.own.isReadable || e.own.blendShapeCount == 0) { _entries.RemoveAt(i); continue; }
                }
                bool want = !Enabled || (e.garment && !Garments) ? false : Force >= 0 ? Force > 0 : e.on ? px < FreezeBelow * ClothLod.Hysteresis : px < FreezeBelow;
                int level = 0;
                if (want)
                {
                    level = 1;
                    bool far = ForceLevel >= 0 ? ForceLevel >= 2
                             : e.level >= 2 ? px < HairFarLods.FarBelow * ClothLod.Hysteresis : px < HairFarLods.FarBelow;
                    if (far) level = 2;
                }
                bool rebaked = want && (e.baked == null || (e.frozen == null && e.lods[1] == null) || (check && Changed(e)));
                if (rebaked) Bake(e); // may swap the copy it shows (whole <-> levels): shown again below
                if (rebaked || level != e.level || want != e.on) Show(e, level);
            }
        }

        /// <summary>A slider moved since the bake (animated shapes don't count).</summary>
        static bool Changed(Entry e)
        {
            if (e.baked == null) return true;
            int n = Mathf.Min(e.baked.Length, e.smr.sharedMesh.blendShapeCount);
            for (int s = 0; s < n; s++)
                if (Mathf.Abs(e.smr.GetBlendShapeWeight(s) - e.baked[s]) > 0.5f && !Animated(e.own.GetBlendShapeName(s)) && !KeptLive(e.own, s, e.garment)) return true;
            return false;
        }

        /// <summary>The mesh a level shows: 0 its own; frozen: the hair's mid / far level when it has them, else the whole baked copy.</summary>
        static Mesh MeshOf(Entry e, int level)
        {
            if (level <= 0) return e.own;
            if (e.lods[1] != null) return e.lods[Mathf.Min(level, 2)] ?? e.lods[1];
            return e.frozen;
        }

        static void Show(Entry e, int level)
        {
            if (e.smr == null) return;
            var mesh = MeshOf(e, level);
            e.on = level > 0;
            e.level = level;
            if (mesh == null || e.smr.sharedMesh == mesh) return;
            int n = Mathf.Min(e.smr.sharedMesh != null ? e.smr.sharedMesh.blendShapeCount : 0, mesh.blendShapeCount);
            var w = new float[n];
            for (int i = 0; i < n; i++) w[i] = e.smr.GetBlendShapeWeight(i);
            e.smr.sharedMesh = mesh;
            for (int i = 0; i < n; i++) e.smr.SetBlendShapeWeight(i, w[i]);
        }

        static void KillCopies(Entry e)
        {
            if (e.frozen != null) Kill(e.frozen);
            if (e.lods[1] != null) Kill(e.lods[1]);
            if (e.lods[2] != null) Kill(e.lods[2]);
            e.frozen = null; e.lods[1] = null; e.lods[2] = null;
        }

        static void Kill(Object o)
        {
            if (Application.isPlaying) Destroy(o);
            else DestroyImmediate(o);
        }

        // ------------------------------------------------------------------ the baked copy

        sealed class Template { public Mesh mesh; public Vector3[] v, n; public Vector4[] t; }
        static readonly Dictionary<EntityId, Template> Templates = new Dictionary<EntityId, Template>();
        static Vector3[] _dv, _dn, _dt;

        /// <summary>The source mesh without its shape deltas (names kept), one per source mesh, plus its base arrays.</summary>
        static Template TemplateOf(Mesh own, bool garment)
        {
            var key = own.GetEntityId();
            if (Templates.TryGetValue(key, out var t) && t.mesh != null) return t;
            if (Templates.Count > 64) { foreach (var x in Templates.Values) if (x.mesh != null) Kill(x.mesh); Templates.Clear(); }
            var m = Instantiate(own);
            m.name = own.name + "_far";
            m.ClearBlendShapes();
            var zero = new Vector3[own.vertexCount];
            for (int s = 0; s < own.blendShapeCount; s++)
            {
                int fc = own.GetBlendShapeFrameCount(s);
                if (KeptLive(own, s, garment))
                {
                    // a pose corrective stays a live shape (all its frames): the garment still moves with the arms and legs
                    var dv = new Vector3[own.vertexCount]; var dn = new Vector3[own.vertexCount]; var dt = new Vector3[own.vertexCount];
                    for (int f = 0; f < fc; f++)
                    {
                        own.GetBlendShapeFrameVertices(s, f, dv, dn, dt);
                        m.AddBlendShapeFrame(own.GetBlendShapeName(s), own.GetBlendShapeFrameWeight(s, f), dv, dn, dt);
                    }
                    continue;
                }
                m.AddBlendShapeFrame(own.GetBlendShapeName(s), own.GetBlendShapeFrameWeight(s, fc - 1), zero, zero, zero);
            }
            t = new Template { mesh = m, v = own.vertices, n = own.normals, t = own.tangents };
            Templates[key] = t;
            return t;
        }

        static void Bake(Entry e)
        {
            var own = e.own;
            var tpl = TemplateOf(own, e.garment);
            int vc = own.vertexCount, sc = own.blendShapeCount;
            var v = (Vector3[])tpl.v.Clone();
            var n = tpl.n != null && tpl.n.Length == vc ? (Vector3[])tpl.n.Clone() : null;
            var t = tpl.t != null && tpl.t.Length == vc ? (Vector4[])tpl.t.Clone() : null;
            if (_dv == null || _dv.Length < vc) { _dv = new Vector3[vc]; _dn = new Vector3[vc]; _dt = new Vector3[vc]; }
            if (_dv.Length != vc) { _dv = new Vector3[vc]; _dn = new Vector3[vc]; _dt = new Vector3[vc]; }
            var baked = new float[sc];
            for (int s = 0; s < sc; s++)
            {
                float w = e.smr.GetBlendShapeWeight(s);
                baked[s] = w;
                if (Mathf.Abs(w) < 1e-4f || KeptLive(own, s, e.garment)) continue; // live shapes are added by the renderer
                int fc = own.GetBlendShapeFrameCount(s);
                // Unity: below the first frame's weight the first frame scales from zero; between frames it interpolates; past the last it extrapolates
                int f1 = 0;
                while (f1 < fc - 1 && w > own.GetBlendShapeFrameWeight(s, f1)) f1++;
                float w1 = own.GetBlendShapeFrameWeight(s, f1);
                if (f1 == 0 || fc == 1)
                    Add(own, s, f1, w / w1, v, n, t);
                else
                {
                    float w0 = own.GetBlendShapeFrameWeight(s, f1 - 1);
                    float a = (w - w0) / Mathf.Max(1e-6f, w1 - w0);
                    Add(own, s, f1 - 1, 1f - a, v, n, t);
                    Add(own, s, f1, a, v, n, t);
                }
            }
            e.baked = baked;
            // hair with far levels: only the vertices each level draws (HairFarLods)
            var mid = e.set != null && HairFarLods.Enabled ? HairFarLods.ShellOf(own, e.set, 1) : null;
            var low = mid != null && e.set.levels.Length > 1 ? HairFarLods.ShellOf(own, e.set, 2) : null;
            if (mid != null)
            {
                if (e.frozen != null) { Kill(e.frozen); e.frozen = null; }
                Fill(ref e.lods[1], mid, v, n, t, own.bounds);
                if (low != null) Fill(ref e.lods[2], low, v, n, t, own.bounds);
                return;
            }
            if (e.lods[1] != null) { Kill(e.lods[1]); e.lods[1] = null; }
            if (e.lods[2] != null) { Kill(e.lods[2]); e.lods[2] = null; }
            if (e.frozen == null) e.frozen = Instantiate(tpl.mesh);
            e.frozen.name = tpl.mesh.name;
            e.frozen.vertices = v;
            if (n != null) e.frozen.normals = n;
            if (t != null) e.frozen.tangents = t;
            e.frozen.bounds = own.bounds;
        }

        static void Fill(ref Mesh m, HairFarLods.Shell shell, Vector3[] v, Vector3[] n, Vector4[] t, Bounds bounds)
        {
            if (m == null) { m = Instantiate(shell.mesh); m.name = shell.mesh.name; }
            m.vertices = HairFarLods.Take(v, shell.keep);
            if (n != null) m.normals = HairFarLods.Take(n, shell.keep);
            if (t != null) m.tangents = HairFarLods.Take(t, shell.keep);
            m.bounds = bounds;
        }

        static void Add(Mesh own, int shape, int frame, float k, Vector3[] v, Vector3[] n, Vector4[] t)
        {
            own.GetBlendShapeFrameVertices(shape, frame, _dv, _dn, _dt);
            int vc = v.Length;
            for (int i = 0; i < vc; i++) v[i] += _dv[i] * k;
            if (n != null) for (int i = 0; i < vc; i++) n[i] += _dn[i] * k;
            if (t != null)
                for (int i = 0; i < vc; i++)
                {
                    var d = _dt[i] * k;
                    t[i] = new Vector4(t[i].x + d.x, t[i].y + d.y, t[i].z + d.z, t[i].w);
                }
        }
    }
}
