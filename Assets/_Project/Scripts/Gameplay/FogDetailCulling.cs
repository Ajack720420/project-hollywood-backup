using System.Collections.Generic;
using ProjectHollywood.Config;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// Static pieces the night mist hides completely are not drawn (FogCullRules). Outdoors the maps' mist is nearly opaque
    /// past 60-80 m, yet the camera draws to 120 m, so a third or more of a street view's draw calls were pieces nobody could
    /// see. The pieces are listed when the scene is built (FogDetailCullingProcessor): renderers the occlusion bake marked as
    /// never moving, whose materials all take the scene's fog. Signs, LED walls, the sky and the lamp glows have their own
    /// shaders and are never touched. Only Renderer.forceRenderingOff is used, so scripts that switch renderers on and off
    /// keep doing so; presentation only, on each peer. Made for phones (2 Nov 2026); on every platform since 17 Nov 2026,
    /// when Detroit's heaviest PC views still drew 12-14k calls (same-frame pictures there: no pixel moved by more than a few
    /// grey levels, on a dozen pixels at most).
    ///
    /// Where High's ambient occlusion draws every opaque piece twice (the normals prepass), listed pieces deep in the mist
    /// also skip that second draw (FogCullRules.SkipsPrepass): they swap to copies of their materials with the prepass
    /// switched off, and back when they come nearer. They still draw themselves, so nothing about their outline changes.
    /// </summary>
    public sealed class FogDetailCulling : MonoBehaviour
    {
        [SerializeField] private MeshRenderer[] _renderers = new MeshRenderer[0];
        // Per piece, worked out by the build step from its mesh (a switched-off renderer has no bounds at run time):
        // world bounding sphere (xyz centre, w radius) and FogCullRules size class.
        [SerializeField] private Vector4[] _spheres = new Vector4[0];
        [SerializeField] private byte[] _classes = new byte[0];
        // Per piece: the top of its world box (only pieces wholly below the eye are skipped; FogCullRules).
        [SerializeField] private float[] _tops = new float[0];

        private static readonly List<FogDetailCulling> Instances = new List<FogDetailCulling>();
        private static bool _suspended;

        /// <summary>The size class of a piece too big for the mist rule (the far clip's), listed for the prepass skip only.</summary>
        public const byte PrepassOnly = 255;

        /// <summary>Tests and probes: force the culling on or off (null: on).</summary>
        public static bool? Override;

        /// <summary>Tests and probes: force the prepass skip on or off (null: wherever the normals prepass runs).</summary>
        public static bool? PrepassOverride;

        /// <summary>Is the mist rule culling? On every platform unless a test or probe says otherwise.</summary>
        public static bool Enabled => Override ?? true;

        /// <summary>Do pieces deep in the mist skip the normals prepass? Only where ambient occlusion has one (High).</summary>
        public static bool PrepassSkipEnabled => PrepassOverride ?? RuntimePlayerSettings.NormalsPrepass;

        /// <summary>Pieces currently skipped, over every loaded map (tests, probes).</summary>
        public static int HiddenCount { get { int n = 0; foreach (var i in Instances) n += i._hiddenCount; return n; } }

        /// <summary>Pieces currently drawn without the normals prepass, over every loaded map (tests, probes).</summary>
        public static int PrepassSkippedCount { get { int n = 0; foreach (var i in Instances) n += i._skippingCount; return n; } }

        /// <summary>Pieces listed for the mist rule, over every loaded map.</summary>
        public static int ListedCount { get { int n = 0; foreach (var i in Instances) n += i._renderers.Length; return n; } }

        private Vector3[] _centre;
        private float[] _radius;
        private bool[] _hidden;
        private int _hiddenCount, _cursor;
        // The prepass skip: per piece, whether it is drawing from the copies, and its own materials while it is.
        private bool[] _skipping, _unmanaged;
        private Material[][] _own;
        private int _skippingCount;
        private readonly List<Material> _scratch = new List<Material>();
        // One copy per material with the normals prepass switched off, shared by every piece that uses it.
        private static readonly Dictionary<Material, Material> NoPrepass = new Dictionary<Material, Material>();
        private readonly float[] _table = new float[FogCullRules.ClassCount];
        private float _tableDensity = -1f, _tableFov = -1f;
        private Camera _camera;
        private float _nextCamera;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { Instances.Clear(); _suspended = false; Override = null; PrepassOverride = null; NoPrepass.Clear(); }

        /// <summary>Build step: the pieces this scene may skip, with their world bounding spheres and size classes.</summary>
        public void SetRenderers(MeshRenderer[] renderers, Vector4[] spheres, byte[] classes, float[] tops)
        {
            ShowAll();
            RestorePrepass();
            _renderers = renderers; _spheres = spheres; _classes = classes; _tops = tops;
            Prepare();
        }

        /// <summary>
        /// Shows every skipped piece, each with its own materials, until called again with false (the minimap's top-down
        /// snapshot, which must see the whole map whatever the player's camera can).
        /// </summary>
        public static void Suspend(bool suspended)
        {
            if (_suspended == suspended) return;
            _suspended = suspended;
            foreach (var instance in Instances)
            {
                instance.ApplyAll(!suspended);
                // The copies go back now; the pieces swap again as the loop re-judges them over the next few frames.
                if (suspended) instance.RestorePrepass();
            }
        }

        /// <summary>Probes: puts every piece back on its own materials now (with PrepassOverride false they stay there).</summary>
        public static void RestorePrepassNow()
        {
            foreach (var instance in Instances) instance.RestorePrepass();
        }

        // In Play mode the build step adds this component (which wakes it) before handing over the list; a built scene
        // wakes with the list already in place.
        private void Awake()
        {
            Prepare();
            if (!Instances.Contains(this)) Instances.Add(this);
        }

        private void Prepare()
        {
            if (_renderers == null || _spheres == null || _classes == null || _tops == null || _spheres.Length != _renderers.Length ||
                _classes.Length != _renderers.Length || _tops.Length != _renderers.Length)
            { _renderers = new MeshRenderer[0]; _spheres = new Vector4[0]; _classes = new byte[0]; _tops = new float[0]; }
            int n = _renderers.Length;
            _centre = new Vector3[n]; _radius = new float[n]; _hidden = new bool[n];
            _skipping = new bool[n]; _unmanaged = new bool[n]; _own = new Material[n][];
            _hiddenCount = 0; _skippingCount = 0; _cursor = 0;
            for (int i = 0; i < n; i++) { _centre[i] = _spheres[i]; _radius[i] = _spheres[i].w; }
        }

        private void OnDestroy()
        {
            Instances.Remove(this);
            ShowAll();
            RestorePrepass();
            if (Instances.Count == 0)
            {
                foreach (var copy in NoPrepass.Values) if (copy != null) Destroy(copy);
                NoPrepass.Clear();
            }
        }

        private void ShowAll()
        {
            if (_hidden == null) return;
            for (int i = 0; i < _renderers.Length && i < _hidden.Length; i++)
                if (_hidden[i]) { _hidden[i] = false; if (_renderers[i] != null) _renderers[i].forceRenderingOff = false; }
            _hiddenCount = 0;
        }

        // Puts the renderers in line with the hidden flags (or shows them all, keeping the flags, while suspended).
        private void ApplyAll(bool asJudged)
        {
            for (int i = 0; i < _renderers.Length && i < _hidden.Length; i++)
                if (_hidden[i] && _renderers[i] != null) _renderers[i].forceRenderingOff = asJudged;
        }

        private void RestorePrepass()
        {
            if (_skipping == null || _skippingCount == 0) return;
            for (int i = 0; i < _skipping.Length && i < _renderers.Length; i++)
                if (_skipping[i]) SetPrepass(i, false);
        }

        // Swaps one piece onto the prepass-free copies of its materials, or back onto its own. A piece whose materials another
        // script changed meanwhile keeps that script's, and is left alone from then on; so are see-through pieces (they are
        // never in the prepass) and pieces with the project's own shaders (the lawn's quality step swaps those itself).
        private void SetPrepass(int i, bool skip)
        {
            var r = _renderers[i];
            if (skip)
            {
                if (r == null || _unmanaged[i]) return;
                r.GetSharedMaterials(_scratch);
                foreach (var m in _scratch)
                    if (m == null || m.renderQueue >= 2500 || !m.shader.name.StartsWith("Universal Render Pipeline/", System.StringComparison.Ordinal))
                    { _unmanaged[i] = true; return; }
                var own = _scratch.ToArray();
                var copies = new Material[own.Length];
                for (int k = 0; k < own.Length; k++) copies[k] = Copy(own[k]);
                r.sharedMaterials = copies;
                _own[i] = own; _skipping[i] = true; _skippingCount++;
                return;
            }
            var mine = _own[i];
            _own[i] = null; _skipping[i] = false; _skippingCount--;
            if (r == null || mine == null) return;
            r.GetSharedMaterials(_scratch);
            bool ours = _scratch.Count == mine.Length;
            for (int k = 0; ours && k < mine.Length; k++) ours = NoPrepass.TryGetValue(mine[k], out var copy) && _scratch[k] == copy;
            if (ours) r.sharedMaterials = mine; else _unmanaged[i] = true;
        }

        // The prepass-free copy of a material, refreshed from it each time a piece takes it (in case its settings moved).
        private static Material Copy(Material own)
        {
            if (!NoPrepass.TryGetValue(own, out var copy) || copy == null)
            {
                copy = new Material(own) { name = own.name + " (no normals prepass)", hideFlags = HideFlags.DontSave };
                NoPrepass[own] = copy;
            }
            else copy.CopyPropertiesFromMaterial(own);
            copy.SetShaderPassEnabled("DepthNormals", false);
            copy.SetShaderPassEnabled("DepthNormalsOnly", false);
            return copy;
        }

        private void LateUpdate()
        {
            bool misty = RenderSettings.fog && RenderSettings.fogMode == FogMode.ExponentialSquared;
            bool cull = Enabled && misty, skip = PrepassSkipEnabled && misty && !_suspended;
            if (!cull && _hiddenCount > 0) ShowAll();
            if (!skip && _skippingCount > 0) RestorePrepass();
            if (!cull && !skip) return;
            // The view: a review tool's stand-in (NightLightingDirector.viewOverride) or the main camera.
            var director = NightLightingDirector.Instance;
            Transform view = director != null && director.viewOverride != null ? director.viewOverride : null;
            float fov = 60f;
            if (view == null)
            {
                if (_camera == null || !_camera.isActiveAndEnabled)
                {
                    if (Time.unscaledTime < _nextCamera) return;
                    _nextCamera = Time.unscaledTime + 1f;
                    _camera = Camera.main;
                    if (_camera == null) return;
                }
                view = _camera.transform;
                fov = _camera.fieldOfView;
            }
            else if (view.TryGetComponent<Camera>(out var stand)) fov = stand.fieldOfView;

            float density = RenderSettings.fogDensity;
            if (Mathf.Abs(density - _tableDensity) > _tableDensity * .01f || Mathf.Abs(fov - _tableFov) > .5f)
            {
                _tableDensity = density; _tableFov = fov;
                FogCullRules.Table(density, fov, _table);
            }
            float prepassDepth = FogCullRules.PrepassDepth(density);

            Vector3 eye = view.position, forward = view.forward;
            int n = _renderers.Length;
            if (n == 0) return;
            int step = (n + FogCullRules.Frames - 1) / FogCullRules.Frames;
            for (int k = 0; k < step; k++)
            {
                int i = _cursor;
                _cursor = _cursor + 1 >= n ? 0 : _cursor + 1;
                var r = _renderers[i];
                if (r == null) continue;
                Vector3 to = _centre[i] - eye;
                float nearDepth = to.x * forward.x + to.y * forward.y + to.z * forward.z - _radius[i];
                bool hide = cull && _classes[i] != PrepassOnly && FogCullRules.Hidden(nearDepth, _table[_classes[i]], _tops[i], eye.y);
                if (hide != _hidden[i])
                {
                    _hidden[i] = hide;
                    _hiddenCount += hide ? 1 : -1;
                    if (!_suspended) r.forceRenderingOff = hide;
                }
                bool noPrepass = skip && FogCullRules.SkipsPrepass(nearDepth, prepassDepth);
                if (noPrepass != _skipping[i]) SetPrepass(i, noPrepass);
            }
        }
    }
}
