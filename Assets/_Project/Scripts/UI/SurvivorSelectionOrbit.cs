using UnityEngine;
using UnityEngine.EventSystems;

namespace ProjectHollywood.UI
{
    public sealed class SurvivorSelectionOrbit : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler, IScrollHandler
    {
        public SurvivorSelectionStage Stage { get; set; }
        private int? _pointer;
        private bool CanInteract => Stage != null && SurvivorSelectionUI.Instance != null && SurvivorSelectionUI.Instance.CanInteract;
        public void OnBeginDrag(PointerEventData data)
        {
            if (CanInteract && !_pointer.HasValue && data.button == PointerEventData.InputButton.Left) _pointer = data.pointerId;
        }
        public void OnDrag(PointerEventData data)
        {
            if (!CanInteract || _pointer != data.pointerId || data.button != PointerEventData.InputButton.Left) return;
            Stage.Orbit(-data.delta.x / Mathf.Max(1, Screen.width) * 360);
        }
        public void OnEndDrag(PointerEventData data) { if (_pointer == data.pointerId) _pointer = null; }
        public void OnScroll(PointerEventData data) { if (CanInteract) Stage.Zoom(Mathf.Clamp(data.scrollDelta.y, -3, 3) * .025f); }
        private void OnDisable() => _pointer = null;
    }
}
