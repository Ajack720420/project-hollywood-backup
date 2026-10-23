using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProjectHollywood.UI
{
    /// <summary>
    /// A little give on every factory-made button: it lifts while hovered or selected (mouse or controller focus) and
    /// squashes while pressed. A left-aligned label (the main menu's nav list) slides right instead, the way a menu
    /// cursor steps in. Unscaled time, so it moves while the game is paused; it sleeps once settled.
    /// </summary>
    [RequireComponent(typeof(Button))]
    public sealed class ButtonFeel : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler,
        IPointerUpHandler, ISelectHandler, IDeselectHandler
    {
        private const float Lift = 1.03f, Squash = .96f, Slide = 10f, Sharpness = 18f;

        private Button _button;
        private Text _label;
        private bool _hovered, _selected, _pressed;
        private float _scale = 1f, _slide;

        private void Awake()
        {
            _button = GetComponent<Button>();
            _label = GetComponentInChildren<Text>(true);
        }

        public void OnPointerEnter(PointerEventData _) { _hovered = true; Wake(); }
        public void OnPointerExit(PointerEventData _) { _hovered = _pressed = false; Wake(); }
        public void OnPointerDown(PointerEventData _) { _pressed = true; Wake(); }
        public void OnPointerUp(PointerEventData _) { _pressed = false; Wake(); }
        public void OnSelect(BaseEventData _) { _selected = true; Wake(); }
        public void OnDeselect(BaseEventData _) { _selected = _pressed = false; Wake(); }

        private void Wake() => enabled = true;

        private void OnDisable()
        {
            // Settling turns this off too; only a menu being hidden forgets the pointer, so it can't reopen with a lifted
            // or pushed-in button.
            if (gameObject.activeInHierarchy) return;
            _hovered = _selected = _pressed = false;
            Apply(1f, 0f);
        }

        private void Update()
        {
            bool live = _button.IsInteractable();
            bool slides = _label != null && (_label.alignment == TextAnchor.MiddleLeft || _label.alignment == TextAnchor.UpperLeft || _label.alignment == TextAnchor.LowerLeft);
            bool focused = live && (_hovered || _selected);
            float scaleTarget = live && _pressed ? Squash : focused && !slides ? Lift : 1f;
            float slideTarget = focused && slides ? Slide : 0f;
            float k = 1f - Mathf.Exp(-Sharpness * Time.unscaledDeltaTime);
            float scale = Mathf.Lerp(_scale, scaleTarget, k), slide = Mathf.Lerp(_slide, slideTarget, k);
            if (Mathf.Abs(scale - scaleTarget) < .001f && Mathf.Abs(slide - slideTarget) < .05f)
            {
                scale = scaleTarget; slide = slideTarget;
                if (!focused && !_pressed) enabled = false;
            }
            Apply(scale, slide);
        }

        private void Apply(float scale, float slide)
        {
            _scale = scale;
            transform.localScale = new Vector3(scale, scale, 1f);
            if (_label == null) { _slide = slide; return; }
            _label.rectTransform.anchoredPosition += new Vector2(slide - _slide, 0f);
            _slide = slide;
        }
    }
}
