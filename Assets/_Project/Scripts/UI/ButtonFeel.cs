using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProjectHollywood.UI
{
    /// <summary>
    /// A little give on every factory-made button: it lifts while hovered or selected (mouse or controller focus) and
    /// squashes while pressed. A left-aligned label (the main menu's nav list) slides right instead, the way a menu
    /// cursor steps in. Selection also has dark lettering and a cursor on a solid gold background. Unscaled time, so it
    /// moves while paused; animation stops once settled, while the event handlers keep listening for the next selection.
    /// </summary>
    [RequireComponent(typeof(Button))]
    public sealed class ButtonFeel : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler,
        IPointerUpHandler, ISelectHandler, IDeselectHandler
    {
        private const float Lift = 1.03f, Squash = .96f, Slide = 10f, Sharpness = 18f;

        private Button _button;
        private Text _label;
        private Text _focusMarker;
        private Color _normalLabelColor;
        private bool _hovered, _selected, _pressed;
        private bool _animating = true, _paintedFocus;
        private float _scale = 1f, _slide;

        private void Awake()
        {
            _button = GetComponent<Button>();
            _label = GetComponentInChildren<Text>(true);
            if (_label != null) _normalLabelColor = _label.color;
            _focusMarker = UiFactory.CreateText(transform, "Focus marker", ">", 18, TextAnchor.MiddleCenter, HollywoodUiTheme.Ink,
                new Vector2(0f, .1f), new Vector2(0f, .9f), new Vector2(4f, 0f), new Vector2(18f, 0f));
            _focusMarker.gameObject.SetActive(false);
        }

        public void OnPointerEnter(PointerEventData _) { _hovered = true; Wake(); }
        public void OnPointerExit(PointerEventData _) { _hovered = _pressed = false; Wake(); }
        public void OnPointerDown(PointerEventData _) { _pressed = true; Wake(); }
        public void OnPointerUp(PointerEventData _) { _pressed = false; Wake(); }
        public void OnSelect(BaseEventData _)
        {
            if (!_selected && _label != null) _normalLabelColor = _label.color;
            _selected = true; PaintFocus(); Wake();
        }
        public void OnDeselect(BaseEventData _) { _selected = _pressed = false; PaintFocus(); Wake(); }

        private void Wake() => _animating = true;

        private void OnEnable()
        {
            _selected = EventSystem.current != null && EventSystem.current.currentSelectedGameObject == gameObject;
            PaintFocus(); Wake();
        }

        private void PaintFocus()
        {
            bool focused = _selected && _button != null && _button.IsInteractable();
            if (focused != _paintedFocus)
            {
                if (_focusMarker != null) _focusMarker.gameObject.SetActive(focused);
                Wake();
            }
            if (_label != null)
            {
                if (focused) _label.color = HollywoodUiTheme.Ink;
                else if (_paintedFocus) _label.color = _normalLabelColor;
                var shadow = _label.GetComponent<Shadow>();
                if (shadow != null) shadow.enabled = !focused;
            }
            _paintedFocus = focused;
        }

        private void OnDisable()
        {
            _hovered = _selected = _pressed = false;
            PaintFocus();
            Apply(1f, 0f);
        }

        private void Update()
        {
            PaintFocus();
            if (!_animating) return;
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
                _animating = false;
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
