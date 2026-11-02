using System.Collections.Generic;
using ProjectHollywood.Config;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// Phones and tablets: static pieces the night mist hides completely are not drawn (FogCullRules). Outdoors the maps'
    /// mist is nearly opaque past 60-80 m, yet the camera draws to 120 m, so a third or more of a street view's draw calls
    /// were pieces nobody could see. The pieces are listed when the scene is built (FogDetailCullingProcessor): renderers
    /// the occlusion bake marked as never moving, whose materials all take the scene's fog. Signs, LED walls, the sky and the
    /// lamp glows have their own shaders and are never touched. Only Renderer.forceRenderingOff is used, so scripts that
    /// switch renderers on and off keep doing so; presentation only, on each peer.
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

        /// <summary>Tests and probes: force the culling on or off on any device (null: the device decides).</summary>
        public static bool? Override;

        /// <summary>On where the phone graphics tier runs.</summary>
        public static bool Enabled => Override ?? !RuntimePlayerSettings.DesktopDisplay;

        /// <summary>Pieces currently skipped, over every loaded map (tests, probes).</summary>
        public static int HiddenCount { get { int n = 0; foreach (var i in Instances) n += i._hiddenCount; return n; } }

        /// <summary>Pieces listed for the mist rule, over every loaded map.</summary>
        public static int ListedCount { get { int n = 0; foreach (var i in Instances) n += i._renderers.Length; return n; } }

        private Vector3[] _centre;
        private float[] _radius;
        private bool[] _hidden;
        private int _hiddenCount, _cursor;
        private readonly float[] _table = new float[FogCullRules.ClassCount];
        private float _tableDensity = -1f, _tableFov = -1f;
        private Camera _camera;
        private float _nextCamera;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { Instances.Clear(); _suspended = false; Override = null; }

        /// <summary>Build step: the pieces this scene may skip, with their world bounding spheres and size classes.</summary>
        public void SetRenderers(MeshRenderer[] renderers, Vector4[] spheres, byte[] classes, float[] tops)
        {
            ShowAll();
            _renderers = renderers; _spheres = spheres; _classes = classes; _tops = tops;
            Prepare();
        }

        /// <summary>
        /// Shows every skipped piece until called again with false (the minimap's top-down snapshot, which must see the
        /// whole map whatever the player's camera can).
        /// </summary>
        public static void Suspend(bool suspended)
        {
            if (_suspended == suspended) return;
            _suspended = suspended;
            foreach (var instance in Instances) instance.ApplyAll(!suspended);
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
            _hiddenCount = 0; _cursor = 0;
            for (int i = 0; i < n; i++) { _centre[i] = _spheres[i]; _radius[i] = _spheres[i].w; }
        }

        private void OnDestroy()
        {
            Instances.Remove(this);
            ShowAll();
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

        private void LateUpdate()
        {
            if (!Enabled || !RenderSettings.fog || RenderSettings.fogMode != FogMode.ExponentialSquared)
            {
                if (_hiddenCount > 0) ShowAll();
                return;
            }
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
                bool hide = FogCullRules.Hidden(nearDepth, _table[_classes[i]], _tops[i], eye.y);
                if (hide == _hidden[i]) continue;
                _hidden[i] = hide;
                _hiddenCount += hide ? 1 : -1;
                if (!_suspended) r.forceRenderingOff = hide;
            }
        }
    }
}
