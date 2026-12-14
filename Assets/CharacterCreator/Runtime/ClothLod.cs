using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SlopCreator.Characters
{
    /// <summary>
    /// Levels of detail for the heavy pieces of an outfit: shoes and jewelry (2026-12-06, work/lod/STATUS.md). A sneaker is 59,000
    /// vertices and 85,000 triangles, a ring stack 57,000 vertices: together about half of what six dressed men cost in the studio
    /// (work/perf/STATUS.md). Unity's own Mesh LOD only trims triangles and every vertex is still skinned, so each heavy piece carries
    /// smaller meshes of its own instead (<see cref="ClothingModel.Lod"/>, made by Editor/ClothLods.cs from the model: same bones, same
    /// blend shapes in the same order, so the piece keeps following the body sliders) and this component swaps the renderer's mesh by how
    /// tall the character is on screen, in pixels, as seen by the camera that renders it. Jewelry too small to see is not drawn at all
    /// (a mesh without vertices: no skinning, no draw). Changes nothing at close-ups (the creator, cutscene shots): LOD 0 is the model's
    /// own mesh, bit for bit.
    /// Switching: one component per character (added by <see cref="CharacterOutfit"/> when a worn piece has levels), driven from
    /// <see cref="RenderPipelineManager.beginCameraRendering"/> of every game camera, so it works for any camera and for batch renders;
    /// with several game cameras the one that renders last decides. A level changes only when the character is 15 % past its limit
    /// (no flicker at the edge). <see cref="Enabled"/> = false puts every piece back to its own mesh.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(32500)]
    public sealed class ClothLod : MonoBehaviour
    {
        /// <summary>The switch. False = every piece wears its own full mesh.</summary>
        public static bool Enabled = true;
        /// <summary>Quality knob: above 1 the pieces switch to their smaller meshes sooner (character heights are divided by it).</summary>
        public static float Scale = 1f;
        /// <summary>Look-dev and tests: 0 or more puts every piece on that level (the last one it has, when it has fewer) whatever the
        /// camera sees; -1 = by size, as in the game.</summary>
        public static int Force = -1;
        /// <summary>A level comes back only when the character is this much taller than the limit that dropped it.</summary>
        public const float Hysteresis = 1.15f;
        /// <summary>A character is about this tall (m, at scale 1): what <see cref="ScreenHeight"/> measures.</summary>
        public const float CharacterHeight = 1.8f;
        /// <summary>Levels in a ClothingModel.Lod: [0] about a quarter of the triangles, [1] about a fifteenth, [2] no vertices at all.</summary>
        public const int Mid = 0, Far = 1, Hidden = 2;

        /// <summary>When a slot's pieces switch (character height on screen in pixels: below <see cref="mid"/> the mid mesh, below
        /// <see cref="far"/> the far one or, with <see cref="hideFar"/>, none at all).</summary>
        public struct Rule
        {
            public float mid, far;
            public bool hideFar;
        }

        /// <summary>Slots that have levels. The tops, outerwear and bottoms are fitted, copied and tucked per character, a chain is lifted
        /// over the cloth, hats and glasses are measured by the hair: none of those is swapped.</summary>
        public static bool Eligible(ClothingSlot slot) =>
            slot == ClothingSlot.Footwear || slot == ClothingSlot.Rings || slot == ClothingSlot.Ears || slot == ClothingSlot.Bracelet || slot == ClothingSlot.Wrist || slot == ClothingSlot.Accessory;

        /// <summary>Where each kind of piece changes (a foot is ~28 px long on a 180 px character, a ring a pixel wide on a 400 px one).</summary>
        public static Rule RuleFor(ClothingSlot slot)
        {
            switch (slot)
            {
                case ClothingSlot.Rings: return new Rule { mid = 800f, far = 380f, hideFar = true };
                case ClothingSlot.Ears: return new Rule { mid = 700f, far = 170f, hideFar = true };
                case ClothingSlot.Bracelet: return new Rule { mid = 600f, far = 240f, hideFar = true };
                case ClothingSlot.Accessory: return new Rule { mid = 800f, far = 320f, hideFar = true };
                default: return new Rule { mid = 480f, far = 200f, hideFar = false };
            }
        }

        sealed class Entry
        {
            public SkinnedMeshRenderer smr;
            public Mesh[] levels;     // 0 = the model's own mesh; null = the level is not made for this piece
            public float[] below;     // below[i]: the character height under which level i + 1 is worn
            public int level;
            public HairFarLods.Set far; // garments: levels made at run time from these index lists (null levels until first worn)
        }

        // ------------------------------------------------------------------ garments' far levels (2026-12-08)

        /// <summary>Switch for the garments' far levels (tops, outerwear, bottoms, chains, hats, gloves).</summary>
        public static bool FarGarments = true;

        /// <summary>Slots whose pieces get far levels made at run time (<see cref="ApplyFar"/>): every shape stays live (pose correctives,
        /// tucks, lifts), only fewer vertices and triangles. Shoes and jewelry have stored levels (<see cref="Eligible"/>).</summary>
        public static bool FarEligible(ClothingSlot slot) =>
            slot == ClothingSlot.Top || slot == ClothingSlot.Outerwear || slot == ClothingSlot.Bottom || slot == ClothingSlot.Neck ||
            slot == ClothingSlot.Headwear || slot == ClothingSlot.Hands;

        sealed class Shared { public Mesh mesh; public int users; }
        static readonly Dictionary<(EntityId, int), Shared> SharedFar = new Dictionary<(EntityId, int), Shared>();

        /// <summary>Shared far meshes alive now (tests, reports).</summary>
        public static int SharedFarCount => SharedFar.Count;

        /// <summary>After a garment slot was attached (CharacterOutfit.Apply): remembers its far levels (index lists from the model's
        /// ClothingModel.farLods), or forgets them. The meshes are made the first time a character is that small, from the mesh the
        /// renderer wears (also a trimmed or tucked copy: triangles it no longer draws stay out), one per worn mesh and level for every
        /// character wearing it.</summary>
        public static void ApplyFar(GameObject character, string partSlot, IReadOnlyList<SkinnedMeshRenderer> renderers, TextAsset data)
        {
            if (character == null) return;
            character.TryGetComponent<ClothLod>(out var host);
            if (host != null) host.Prune();
            var sets = data != null ? HairFarLods.Read(data) : null;
            if (sets == null || sets.Count == 0 || renderers == null || renderers.Count == 0)
            {
                if (host != null) host.Forget(renderers);
                return;
            }
            if (host == null) host = character.AddComponent<ClothLod>();
            foreach (var smr in renderers)
            {
                if (smr == null) continue;
                var existing = host._entries.Find(x => x.smr == smr);
                var full = existing != null ? existing.levels[0] : smr.sharedMesh;
                if (full == null) continue;
                HairFarLods.Set set = null;
                foreach (var st in sets)
                    if (smr.name == partSlot + ":" + st.renderer && st.fullVertices == full.vertexCount && st.levels.Length >= 2) { set = st; break; }
                if (set == null) { if (existing != null) host.Forget(new[] { smr }); continue; }
                if (existing != null && existing.far == set && existing.levels[0] == full) continue;
                if (existing != null) host.Forget(new[] { smr });
                host._entries.Add(new Entry
                {
                    smr = smr, far = set, level = 0,
                    // the mid level only: the far one (~8 % of the triangles) broke layered clothes (pants through the tee's hem, holes,
                    // a tee under a jacket gone dark: work/far_lod/view_180.png), the mid one looks the same and keeps ~2/3 of the gain
                    levels = new Mesh[] { full, null },
                    below = new[] { FarShapes.FreezeBelow },
                });
            }
            if (host._entries.Count > 0) Hook();
        }

        /// <summary>The shared far mesh of a worn garment mesh (made on first use), or null when the stored lists don't fit it.</summary>
        static Mesh AcquireFar(Mesh full, HairFarLods.Set set, int level)
        {
            var key = (full.GetEntityId(), level);
            if (SharedFar.TryGetValue(key, out var sh) && sh.mesh != null) { sh.users++; return sh.mesh; }
            if (!full.isReadable || full.subMeshCount != set.levels[level - 1].Length) return null;
            var drawn = new bool[full.vertexCount];
            for (int s = 0; s < full.subMeshCount; s++) foreach (int i in full.GetIndices(s)) drawn[i] = true;
            var shell = HairFarLods.Build(full, set.levels[level - 1], false, full.name + (level == 1 ? "_farMid" : "_farLow"), shapes: true, drawn: drawn);
            if (shell == null || shell.mesh == null) return null;
            SharedFar[key] = new Shared { mesh = shell.mesh, users = 1 };
            return shell.mesh;
        }

        static void ReleaseFar(Mesh mesh)
        {
            if (mesh == null) return;
            foreach (var kv in SharedFar)
                if (kv.Value.mesh == mesh)
                {
                    if (--kv.Value.users > 0) return;
                    SharedFar.Remove(kv.Key);
                    if (Application.isPlaying) Destroy(mesh); else DestroyImmediate(mesh);
                    return;
                }
        }

        /// <summary>Lets go of an entry's far meshes (put back on its own mesh first).</summary>
        void Drop(Entry e)
        {
            if (e.far == null) return;
            if (e.smr != null && e.smr.sharedMesh != e.levels[0]) Set(e, 0);
            for (int l = 1; l < e.levels.Length; l++) { ReleaseFar(e.levels[l]); e.levels[l] = null; }
        }

        void OnDestroy()
        {
            foreach (var e in _entries) Drop(e);
            _entries.Clear();
        }

        static readonly List<ClothLod> Live = new List<ClothLod>();
        readonly List<Entry> _entries = new List<Entry>();
        static readonly List<float> Weights = new List<float>();
        static bool _hooked;

        /// <summary>Pieces that have levels on this character right now (tests, reports).</summary>
        public int Count => _entries.Count;

        /// <summary>The model's own mesh of a piece (what the renderer wears at level 0), whatever level it is on now; the renderer's own
        /// mesh when it has no levels. For code that measures a piece (which material covers most of it, what a sleeve covers).</summary>
        public static Mesh Full(SkinnedMeshRenderer smr)
        {
            if (smr == null) return null;
            var host = smr.GetComponentInParent<ClothLod>();
            if (host != null)
            {
                var e = host._entries.Find(x => x.smr == smr);
                if (e != null) return e.levels[0];
            }
            return smr.sharedMesh;
        }

        /// <summary>The level (0 = full) a renderer of this character wears, -1 when it has none.</summary>
        public int LevelOf(SkinnedMeshRenderer smr)
        {
            var e = _entries.Find(x => x.smr == smr);
            return e != null ? e.level : -1;
        }

        /// <summary>The character height on screen (pixels) the last evaluation saw (0 before the first).</summary>
        public float LastHeight { get; private set; }

        /// <summary>After a slot's pieces were attached or tinted (CharacterOutfit.Apply): remembers their levels, or forgets them when the
        /// piece has none. Safe to call again for the same renderers (their state stays).</summary>
        public static void Apply(GameObject character, ClothingSlot slot, string partSlot, IReadOnlyList<SkinnedMeshRenderer> renderers, ClothingModel.Lod[] lods)
        {
            if (character == null) return;
            character.TryGetComponent<ClothLod>(out var host);
            if (host != null) host.Prune();
            bool any = lods != null && lods.Length > 0 && renderers != null && renderers.Count > 0 && Eligible(slot);
            if (!any)
            {
                if (host != null) host.Forget(renderers);
                return;
            }
            if (host == null) host = character.AddComponent<ClothLod>();
            host.Remember(slot, partSlot, renderers, lods);
        }

        void Remember(ClothingSlot slot, string partSlot, IReadOnlyList<SkinnedMeshRenderer> renderers, ClothingModel.Lod[] lods)
        {
            var rule = RuleFor(slot);
            foreach (var smr in renderers)
            {
                if (smr == null) continue;
                var existing = _entries.Find(x => x.smr == smr);
                var full = existing != null ? existing.levels[0] : smr.sharedMesh;
                if (full == null) continue;
                ClothingModel.Lod lod = null;
                foreach (var l in lods)
                    if (smr.name == partSlot + ":" + l.renderer && l.fullVertices == full.vertexCount) { lod = l; break; }
                if (lod == null) continue;
                var e = existing ?? new Entry { smr = smr };
                var levels = new List<Mesh> { full };
                var below = new List<float>();
                if (lod.meshes != null && lod.meshes.Length > Mid && lod.meshes[Mid] != null) { levels.Add(lod.meshes[Mid]); below.Add(rule.mid); }
                if (rule.hideFar && lod.meshes != null && lod.meshes.Length > Hidden && lod.meshes[Hidden] != null && levels.Count > 1)
                { levels.Add(lod.meshes[Hidden]); below.Add(rule.far); }
                else if (!rule.hideFar && lod.meshes != null && lod.meshes.Length > Far && lod.meshes[Far] != null && levels.Count > 1)
                { levels.Add(lod.meshes[Far]); below.Add(rule.far); }
                if (levels.Count < 2) continue;
                e.levels = levels.ToArray();
                e.below = below.ToArray();
                e.level = Mathf.Min(e.level, e.levels.Length - 1);
                if (existing == null) _entries.Add(e);
            }
            if (_entries.Count > 0) Hook();
        }

        /// <summary>Pieces taken off: their renderers are gone or (play mode, destroyed at the end of the frame) already out of the
        /// character. Their levels' meshes were held here until a camera's evaluation noticed.</summary>
        void Prune()
        {
            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                var smr = _entries[i].smr;
                if (smr == null || !smr.transform.IsChildOf(transform)) { Drop(_entries[i]); _entries.RemoveAt(i); }
            }
        }

        void Forget(IReadOnlyList<SkinnedMeshRenderer> renderers)
        {
            if (renderers == null) return;
            foreach (var smr in renderers)
            {
                int at = _entries.FindIndex(x => x.smr == smr);
                if (at < 0) continue;
                Set(_entries[at], 0);
                Drop(_entries[at]);
                _entries.RemoveAt(at);
            }
        }

        void OnEnable()
        {
            if (!Live.Contains(this)) Live.Add(this);
            if (_entries.Count > 0) Hook();
        }

        void OnDisable()
        {
            Live.Remove(this);
            if (Live.Count == 0 && _hooked)
            {
                RenderPipelineManager.beginCameraRendering -= OnBeginCamera;
                _hooked = false;
            }
        }

        static void Hook()
        {
            if (_hooked) return;
            RenderPipelineManager.beginCameraRendering += OnBeginCamera;
            _hooked = true;
        }

        static void OnBeginCamera(ScriptableRenderContext context, Camera camera)
        {
            if (camera == null || camera.cameraType != CameraType.Game) return;
            for (int i = Live.Count - 1; i >= 0; i--)
                if (Live[i] != null) Live[i]._notedPx = ScreenHeight(camera, Live[i].transform.position, Live[i].transform.lossyScale.y);
        }

        // The render callback only measures; the mesh swap waits for LateUpdate, before the next frame is skinned: swapping a skinned
        // mesh for one with another vertex count inside a render stopped its rendering (FarShapes, 2026-12-08). Last camera decides.
        float _notedPx = -1f;

        void LateUpdate()
        {
            if (_notedPx < 0f) return;
            float px = _notedPx;
            _notedPx = -1f;
            EvaluateAt(px);
        }

        /// <summary>The height of a <see cref="CharacterHeight"/> tall character standing at a world point, on a camera's screen, in pixels.</summary>
        public static float ScreenHeight(Camera camera, Vector3 position, float scale = 1f)
        {
            float height = CharacterHeight * scale;
            if (camera.orthographic) return height * camera.pixelHeight / (2f * Mathf.Max(0.0001f, camera.orthographicSize));
            float depth = Vector3.Dot(position - camera.transform.position, camera.transform.forward);
            if (depth < 0.05f) return float.MaxValue; // beside or behind the camera: nothing to save
            return height * 0.5f * camera.pixelHeight * Mathf.Abs(camera.projectionMatrix[1, 1]) / depth;
        }

        /// <summary>Puts every piece on the level the camera's view of the character calls for (runs by itself for every game camera before it
        /// renders, applied in LateUpdate; tests call it with a camera of their own and it applies at once).</summary>
        public void Evaluate(Camera camera) => EvaluateAt(ScreenHeight(camera, transform.position, transform.lossyScale.y));

        void EvaluateAt(float rawPx)
        {
            float px = !Enabled ? float.MaxValue : rawPx / Mathf.Max(0.01f, Scale);
            LastHeight = px;
            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                var e = _entries[i];
                if (e.smr == null) { Drop(e); _entries.RemoveAt(i); continue; }
                int want = e.level;
                if (e.far != null && !FarGarments) want = 0;
                else if (Enabled && Force >= 0) want = Mathf.Min(Force, e.levels.Length - 1);
                else
                {
                    while (want < e.below.Length && px < e.below[want]) want++;
                    while (want > 0 && px > e.below[want - 1] * Hysteresis) want--;
                }
                if (want != e.level) Set(e, want);
            }
        }

        /// <summary>Puts a renderer on a level now (blend shape weights go with it).</summary>
        void Set(Entry e, int level)
        {
            if (e.smr == null) return;
            level = Mathf.Clamp(level, 0, e.levels.Length - 1);
            if (e.far != null && level > 0 && e.levels[level] == null)
            {
                e.levels[level] = AcquireFar(e.levels[0], e.far, level);
                if (e.levels[level] == null) { Drop(e); e.far = null; e.levels = new[] { e.levels[0] }; e.below = new float[0]; level = 0; }
            }
            var mesh = e.levels[level];
            e.level = level;
            if (e.smr.sharedMesh == mesh) return;
            var old = e.smr.sharedMesh;
            Weights.Clear();
            int n = old != null ? Mathf.Min(old.blendShapeCount, mesh.blendShapeCount) : 0;
            for (int i = 0; i < n; i++) Weights.Add(e.smr.GetBlendShapeWeight(i));
            e.smr.sharedMesh = mesh;
            for (int i = 0; i < n; i++) e.smr.SetBlendShapeWeight(i, Weights[i]);
        }

        /// <summary>Every piece back on its own mesh and the hook out (a character that leaves: the renderers go with it anyway).</summary>
        public void Restore()
        {
            foreach (var e in _entries) if (e.smr != null) Set(e, 0);
        }
    }
}
