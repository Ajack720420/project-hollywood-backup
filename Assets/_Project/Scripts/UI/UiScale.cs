using System;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectHollywood.UI
{
    /// <summary>
    /// The Interface size setting (Visual Settings, phones and tablets only). A HUD laid out for a monitor reads small on a
    /// phone, so every HUD and menu canvas scales by it. Desktop keeps each canvas's own reference resolution, untouched.
    /// </summary>
    public static class UiScale
    {
        private const string Key = "ProjectHollywood.UiScale";
        public static readonly string[] Names = { "Standard", "Large" };
        private static int _setting = -1;

        /// <summary>Raised when the setting changes, so open canvases rescale at once.</summary>
        public static event Action Changed;

        public static int Setting
        {
            get
            {
                if (_setting < 0) _setting = Mathf.Clamp(PlayerPrefs.GetInt(Key, 0), 0, Names.Length - 1);
                return _setting;
            }
            set
            {
                int next = Mathf.Clamp(value, 0, Names.Length - 1);
                if (next == Setting) return;
                _setting = next;
                PlayerPrefs.SetInt(Key, next);
                PlayerPrefs.Save();
                Changed?.Invoke();
            }
        }

        /// <summary>1 on desktop; on phones and tablets the setting's factor (TouchControlRules.InterfaceScale).</summary>
        public static float Factor => TouchControls.Enabled ? TouchControlRules.InterfaceScale(Setting) : 1f;

        /// <summary>Gives a canvas its design-size reference resolution, scaled now and whenever the setting changes.</summary>
        public static void Apply(CanvasScaler scaler, Vector2 reference)
        {
            if (!TouchControls.Enabled) { scaler.referenceResolution = reference; return; }
            if (!scaler.TryGetComponent<UiScaleTarget>(out var target)) target = scaler.gameObject.AddComponent<UiScaleTarget>();
            target.Bind(scaler, reference);
        }
    }

    /// <summary>Keeps one canvas's reference resolution on the Interface size setting (phones and tablets).</summary>
    public sealed class UiScaleTarget : MonoBehaviour
    {
        private CanvasScaler _scaler;
        private Vector2 _reference;

        public void Bind(CanvasScaler scaler, Vector2 reference)
        {
            _scaler = scaler;
            _reference = reference;
            Refresh();
        }

        private void OnEnable()
        {
            UiScale.Changed += Refresh;
            Refresh();
        }

        private void OnDisable() => UiScale.Changed -= Refresh;

        private void Refresh()
        {
            if (_scaler != null) _scaler.referenceResolution = _reference / UiScale.Factor;
        }
    }
}
