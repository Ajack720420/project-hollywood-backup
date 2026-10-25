using System;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectHollywood.UI
{
    /// <summary>
    /// The Interface size setting (Visual Settings on phones and tablets, GAMEPLAY settings on a PC or handheld). A HUD laid
    /// out for a monitor reads small on a phone or a 7-inch handheld, so every HUD and menu canvas scales by it. Standard
    /// keeps each canvas's own reference resolution.
    /// </summary>
    public static class UiScale
    {
        private const string Key = "ProjectHollywood.UiScale";
        private static readonly string[] TouchNames = { "Standard", "Large" };
        public static string[] Names => TouchControls.Enabled ? TouchNames : TouchControlRules.DesktopInterfaceNames;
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

        /// <summary>The setting's factor: TouchControlRules.InterfaceScale on phones and tablets, DesktopInterfaceScale elsewhere.</summary>
        public static float Factor => TouchControls.Enabled ? TouchControlRules.InterfaceScale(Setting) : TouchControlRules.DesktopInterfaceScale(Setting);

        /// <summary>Gives a canvas its design-size reference resolution, scaled now and whenever the setting changes.</summary>
        public static void Apply(CanvasScaler scaler, Vector2 reference)
        {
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
