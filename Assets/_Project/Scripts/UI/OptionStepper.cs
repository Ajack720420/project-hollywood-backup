using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProjectHollywood.UI
{
    /// <summary>Focus one row, adjust with left/right or submit; click either arrow with a mouse.</summary>
    public sealed class OptionStepper : Selectable, ISubmitHandler, IPointerClickHandler
    {
        public Action<int> adjust;
        public Func<string> readValue;
        public Text valueText;

        public void Refresh() { if (valueText != null && readValue != null) valueText.text = "‹   " + readValue() + "   ›"; }
        private void Change(int direction) { if (!IsActive() || !IsInteractable()) return; adjust?.Invoke(direction); Refresh(); }
        public override void OnMove(AxisEventData data)
        {
            if (data.moveDir == MoveDirection.Left || data.moveDir == MoveDirection.Right)
            { Change(data.moveDir == MoveDirection.Left ? -1 : 1); data.Use(); }
            else base.OnMove(data);
        }
        public void OnSubmit(BaseEventData data) { Change(1); data.Use(); }
        public void OnPointerClick(PointerEventData data)
        {
            if (data.button != PointerEventData.InputButton.Left) return;
            Select();
            // Both arrows are in the value area on the right. The row centre cannot distinguish them.
            if (valueText == null) return;
            var value = valueText.rectTransform;
            if (!RectTransformUtility.RectangleContainsScreenPoint(value, data.position, data.pressEventCamera)) return;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(value, data.position, data.pressEventCamera, out var point)) return;
            Change(MenuTouchRules.StepDirection(point.x, value.rect.xMin, value.rect.xMax));
        }
    }
}
