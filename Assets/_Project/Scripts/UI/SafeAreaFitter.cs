using ProjectHollywood.Player;
using UnityEngine;

namespace ProjectHollywood.UI
{
    /// <summary>
    /// Keeps a full-screen RectTransform inside Screen.safeArea (camera cutouts, rounded corners), following rotation and
    /// resizing. Phones and tablets only: the touch controls, the role HUD and the minimap each sit in one there.
    /// </summary>
    [RequireComponent(typeof(RectTransform))]
    public sealed class SafeAreaFitter : MonoBehaviour
    {
        /// <summary>Keep backgrounds full bleed, but put interactive menu content inside this root on mobile.</summary>
        public static Transform ContentRoot(Transform parent)
        {
            if (!TouchControls.Enabled) return parent;
            var root = new GameObject("Menu safe area", typeof(RectTransform)).GetComponent<RectTransform>();
            root.SetParent(parent, false);
            root.anchorMin = Vector2.zero; root.anchorMax = Vector2.one;
            root.offsetMin = root.offsetMax = Vector2.zero;
            root.gameObject.AddComponent<SafeAreaFitter>();
            return root;
        }

        private Rect _fittedArea;
        private Vector2Int _fittedScreen;
        private bool _fitted;

        private void OnEnable()
        {
            _fitted = false;
            Fit();
        }

        private void Update() => Fit();

        private void Fit()
        {
            var area = Screen.safeArea;
            var screen = new Vector2Int(Screen.width, Screen.height);
            if (_fitted && area == _fittedArea && screen == _fittedScreen) return;
            _fitted = true; _fittedArea = area; _fittedScreen = screen;
            TouchControlRules.SafeAnchors(area.x, area.y, area.width, area.height, screen.x, screen.y, out var min, out var max);
            var rect = (RectTransform)transform;
            rect.anchorMin = min; rect.anchorMax = max;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }
    }
}
