using ProjectHollywood.Gameplay;
using UnityEngine;
using UnityEngine.EventSystems;

namespace ProjectHollywood.UI
{
    /// <summary>
    /// The picture on Pause > HANGOUT TV > USE THE SCREEN: one finger (or the mouse) at a time is passed to the phone's TV
    /// browser as a touch, at the same spot on the page, so taps, swipes and scrolling work as on any web page.
    /// </summary>
    public sealed class HangoutTvTouchSurface : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        private const int NoPointer = int.MinValue;
        private int _pointer = NoPointer;
        private Vector2 _last;
        /// <summary>When the player last touched the page: a text box only brings up the keyboard right after a touch, never from the page alone.</summary>
        public static float LastTouchAt = -100f;

        public void OnPointerDown(PointerEventData eventData)
        {
            LastTouchAt = Time.unscaledTime;
            if (_pointer != NoPointer) return;
            _pointer = eventData.pointerId;
            Send(HangoutTvBrowser.TouchDown, eventData);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (eventData.pointerId == _pointer) Send(HangoutTvBrowser.TouchMove, eventData);
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (eventData.pointerId != _pointer) return;
            LastTouchAt = Time.unscaledTime;
            Send(HangoutTvBrowser.TouchUp, eventData);
            _pointer = NoPointer;
        }

        // The page closed mid-touch: the page must not think the finger is still down.
        private void OnDisable()
        {
            if (_pointer == NoPointer) return;
            _pointer = NoPointer;
            HangoutTvPresenter.Instance?.Browser?.Touch(HangoutTvBrowser.TouchCancel, _last);
        }

        private void Send(int action, PointerEventData eventData)
        {
            var rect = (RectTransform)transform;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, eventData.position, eventData.pressEventCamera, out var local)) return;
            Rect area = rect.rect;
            if (area.width <= 0f || area.height <= 0f) return;
            _last = new Vector2(Mathf.Clamp01((local.x - area.xMin) / area.width), Mathf.Clamp01(1f - (local.y - area.yMin) / area.height));
            HangoutTvPresenter.Instance?.Browser?.Touch(action, _last);
        }
    }
}
