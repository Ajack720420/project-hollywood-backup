using System.Collections.Generic;
using ProjectHollywood.Config;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// Phones and tablets only: each map keeps PhoneLightRules.Budget of its own lights on, the ones nearest the camera,
    /// re-ranked a few times a second. A light it switches off is "parked" and still counts as on for everything that
    /// follows the lamps: its halo keeps glowing (NightLightingDirector), and the blackout and the party light show take it
    /// along (PartyEventPresenter), so it comes back in step with them. Only lights authored in the map are managed;
    /// flashlights, flashes and the match's markers are added later (or hang under a player or a presenter) and are never
    /// touched. Lights are presentation only: no gameplay rule reads them, so a phone host plays the same match.
    /// </summary>
    public sealed class PhoneLightBudget : MonoBehaviour
    {
        private static readonly HashSet<Light> Parked = new HashSet<Light>();

        /// <summary>True for a map light the phone budget has switched off; halos, blackouts and shows treat it as on.</summary>
        public static bool IsParked(Light light) => Parked.Count > 0 && light != null && Parked.Contains(light);

        private Light[] _lights = new Light[0];
        private float[] _keys, _sortKeys;
        private bool[] _on;
        private int[] _order;
        private float _next;
        private Camera _camera;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => Parked.Clear();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (RuntimePlayerSettings.DesktopDisplay) return;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            OnSceneLoaded(SceneManager.GetActiveScene(), LoadSceneMode.Single);
        }

        // The map's lights are collected as it loads, before any match code has added lights of its own.
        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null || !scene.isLoaded) return;
            var roots = scene.GetRootGameObjects();
            foreach (var root in roots) if (root.GetComponent<PhoneLightBudget>() != null) return;
            var lights = new List<Light>();
            foreach (var root in roots)
                foreach (var light in root.GetComponentsInChildren<Light>())
                    if (Managed(light)) lights.Add(light);
            if (lights.Count == 0) return;
            var go = new GameObject("Phone light budget");
            SceneManager.MoveGameObjectToScene(go, scene);
            go.AddComponent<PhoneLightBudget>().Take(lights);
        }

        private static bool Managed(Light light) =>
            light.enabled && light.type != LightType.Directional &&
            light.GetComponentInParent<NetworkPlayerCharacter>() == null && light.GetComponentInParent<PartyEventPresenter>() == null &&
            light.GetComponentInParent<ReceiptWorldPresenter>() == null && light.GetComponentInParent<GadgetWorldPresenter>() == null &&
            light.GetComponentInParent<DealWorldPresenter>() == null;

        private void Take(List<Light> lights)
        {
            _lights = lights.ToArray();
            int n = _lights.Length;
            _keys = new float[n]; _sortKeys = new float[n]; _order = new int[n];
            _on = new bool[n];
            for (int i = 0; i < n; i++) _on[i] = true;   // all on as authored; the first pass parks the far ones
        }

        private void Update()
        {
            float now = Time.unscaledTime;
            if (now < _next || _lights.Length == 0) return;
            _next = now + PhoneLightRules.Interval;
            if (_camera == null || !_camera.isActiveAndEnabled) { _camera = Camera.main; if (_camera == null) return; }
            Vector3 eye = _camera.transform.position;
            int n = _lights.Length;
            for (int i = 0; i < n; i++)
            {
                var light = _lights[i];
                // A light something else switched off (or destroyed) is left alone and takes no place in the budget.
                bool ours = light != null && (light.enabled || Parked.Contains(light));
                _keys[i] = ours ? PhoneLightRules.Key(Vector3.Distance(eye, light.transform.position), light.range) : float.PositiveInfinity;
                if (!ours) _on[i] = false;
            }
            PhoneLightRules.Choose(_keys, _on, n, PhoneLightRules.Budget(RuntimePlayerSettings.Data.shadows), _sortKeys, _order);
            for (int i = 0; i < n; i++)
            {
                var light = _lights[i];
                if (light == null || float.IsPositiveInfinity(_keys[i])) continue;
                if (_on[i]) { if (Parked.Remove(light)) light.enabled = true; }
                else if (light.enabled) { light.enabled = false; Parked.Add(light); }
            }
        }

        // Leaving the map (or a review tool removing this) puts every parked light back as it was.
        private void OnDestroy()
        {
            foreach (var light in _lights) if (light != null && Parked.Remove(light)) light.enabled = true;
            Parked.RemoveWhere(light => light == null);
        }
    }
}
