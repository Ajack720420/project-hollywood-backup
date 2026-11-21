using ProjectHollywood.Config;
using UnityEngine;
using W = ProjectHollywood.Gameplay.HangoutWorldLayout;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// The open world's weather changes along each road toward its map, inside the one scene: thicker mist toward Cristal
    /// Lake, a cold haze and falling snow toward New York, warm haze toward Freakwood. Every half second it looks up the
    /// land under the camera and eases the fog toward that land's (HangoutWorldLayout.LandInfo), written through
    /// GameplayBrightness so Brightness and the indoor blend still apply on top. Snow falls round the camera in the snowy
    /// lands. Added to the HangoutWorld scene by its builder; presentation only.
    /// </summary>
    public sealed class WorldRegionAtmosphere : MonoBehaviour
    {
        public float easeSeconds = 5f;
        public ParticleSystem snow;
        private float _nextLook, _density, _targetDensity, _appliedDensity = -1f;
        private Color _color, _targetColor, _appliedColor;
        private bool _snowing, _started;

        private void Start()
        {
            var hub = W.Info(W.Land.Hub);
            _density = _targetDensity = hub.fog; _color = _targetColor = hub.fogColor;
            _started = true;
        }

        private void OnDisable()
        {
            if (!_started) return;
            GameplayBrightness.RegionFog = null;
            GameplayBrightness.Apply();
        }

        private void Update()
        {
            var cam = Camera.main;
            if (cam == null) return;
            var p = cam.transform.position;
            if (Time.unscaledTime >= _nextLook)
            {
                _nextLook = Time.unscaledTime + .5f;
                var land = W.Info(W.LandAt(p.x, p.z));
                _targetDensity = land.fog; _targetColor = land.fogColor;
                SetSnow(land.snow);
            }
            float step = Time.unscaledDeltaTime / Mathf.Max(.1f, easeSeconds);
            _density = Mathf.MoveTowards(_density, _targetDensity, Mathf.Abs(_targetDensity - _density) * step * 3f + 1e-6f);
            _color = Color.Lerp(_color, _targetColor, step * 3f);
            // Only re-apply on a real change: GameplayBrightness rebuilds the ambient probe each time.
            if (Mathf.Abs(_density - _appliedDensity) > _density * .03f || Mathf.Abs(_color.r - _appliedColor.r) + Mathf.Abs(_color.g - _appliedColor.g) + Mathf.Abs(_color.b - _appliedColor.b) > .01f)
            {
                _appliedDensity = _density; _appliedColor = _color;
                GameplayBrightness.RegionFog = (_color, _density);
                GameplayBrightness.Apply();
            }
            if (snow != null && _snowing) snow.transform.position = p + Vector3.up * 14f;
        }

        private void SetSnow(bool on)
        {
            if (snow == null || on == _snowing) return;
            _snowing = on;
            if (on) { snow.transform.position = Camera.main != null ? Camera.main.transform.position + Vector3.up * 14f : snow.transform.position; snow.Play(); }
            else snow.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }
    }
}
