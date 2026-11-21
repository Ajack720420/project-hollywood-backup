using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProjectHollywood.UI
{
    /// <summary>Focus stays visible above the live portrait, even when the button's background tint is covered.</summary>
    public sealed class SurvivorSelectionCard : MonoBehaviour, ISelectHandler, IDeselectHandler, IPointerEnterHandler, IPointerExitHandler
    {
        private Image[] _frame;
        private Text _badge;
        private bool _previewed, _equipped, _unlocked, _hovered, _focused;
        public void Initialize(Image[] frame, Text badge) { _frame = frame; _badge = badge; Paint(); }
        public void Show(bool previewed, bool equipped, bool unlocked)
        { _previewed = previewed; _equipped = equipped; _unlocked = unlocked; Paint(); }
        public void OnSelect(BaseEventData data) { _focused = true; Paint(); }
        public void OnDeselect(BaseEventData data) { _focused = false; Paint(); }
        public void OnPointerEnter(PointerEventData data) { _hovered = true; Paint(); }
        public void OnPointerExit(PointerEventData data) { _hovered = false; Paint(); }
        private void OnDisable() { _hovered = _focused = false; }
        private void Paint()
        {
            if (_frame == null || _badge == null) return;
            var button = GetComponent<Button>();
            bool focus = (_focused || _hovered) && button != null && button.IsInteractable();
            Color color = focus ? HollywoodUiTheme.Gold : _previewed ? HollywoodUiTheme.Coral : HollywoodUiTheme.ChampagneBorder;
            foreach (var edge in _frame) edge.color = color;
            _badge.text = !_unlocked ? "LOCKED" : _equipped ? "YOUR PICK" : _previewed ? "ON STAGE" : "";
            _badge.color = !_unlocked ? HollywoodUiTheme.Paper : HollywoodUiTheme.Gold;
            _badge.transform.parent.gameObject.SetActive(_badge.text.Length > 0);
        }
    }
}
