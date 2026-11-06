using System.Collections.Generic;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// The glowing things on the camp's mains (string bulbs, lit windows, screens, the chandelier) go dark with its lights:
    /// each listed renderer's emission follows the blackout's darkness through a property block (the shared materials are
    /// never touched). Built by CristalLakeBuilder with the renderers and the emission each material has.
    /// </summary>
    public sealed class PowerCutDressing : MonoBehaviour
    {
        public Renderer[] renderers = new Renderer[0];
        public Color[] emission = new Color[0];
        [Tooltip("How much of the glow is left with the power out (a little for the windows' moonlight).")]
        public float keep = .02f;

        [Tooltip("How much of the base colour is left with the power out.")]
        public float keepBase = .12f;

        private MaterialPropertyBlock _block;
        private Color[] _base;
        private static readonly int BaseId = Shader.PropertyToID("_BaseColor");
        private PartyEventPresenter _presenter;
        private float _shown = -1f, _findAt;
        private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");

        private void LateUpdate()
        {
            if (_presenter == null && Time.unscaledTime >= _findAt) { _findAt = Time.unscaledTime + 1f; _presenter = FindFirstObjectByType<PartyEventPresenter>(); }
            float dark = _presenter != null ? _presenter.Darkness : 0f;
            // The bulbs stutter with the lights on the way down and up.
            if (dark > 0f && dark < 1f && Random.value < .3f) dark *= .5f;
            if (Mathf.Abs(dark - _shown) < .01f) return;
            _shown = dark;
            _block ??= new MaterialPropertyBlock();
            if (_base == null)
            {
                _base = new Color[renderers.Length];
                for (int i = 0; i < renderers.Length; i++)
                    _base[i] = renderers[i] != null && renderers[i].sharedMaterial != null && renderers[i].sharedMaterial.HasProperty(BaseId) ? renderers[i].sharedMaterial.GetColor(BaseId) : Color.white;
            }
            float kb = Mathf.Lerp(1f, keepBase, dark);
            float k = Mathf.Lerp(1f, keep, dark);
            for (int i = 0; i < renderers.Length; i++)
            {
                var r = renderers[i];
                if (r == null) continue;
                if (dark <= 0f) { r.SetPropertyBlock(null); continue; }
                r.GetPropertyBlock(_block);
                _block.SetColor(EmissionId, (i < emission.Length ? emission[i] : Color.black) * k);
                var b = _base[i]; _block.SetColor(BaseId, new Color(b.r * kb, b.g * kb, b.b * kb, b.a));
                r.SetPropertyBlock(_block);
            }
        }

        private void OnDisable()
        {
            foreach (var r in renderers) if (r != null) r.SetPropertyBlock(null);
            _shown = -1f;
        }
    }
}
