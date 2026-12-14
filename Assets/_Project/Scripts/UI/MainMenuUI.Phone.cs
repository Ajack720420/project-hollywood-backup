using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectHollywood.UI
{
    public partial class MainMenuUI
    {
        private readonly Dictionary<RectTransform, (Vector2 min, Vector2 max)> _frontAnchors =
            new Dictionary<RectTransform, (Vector2, Vector2)>();
        private bool? _phoneFront;

        private void RememberFrontLayout()
        {
            _frontAnchors.Clear(); _phoneFront = null;
            void Remember(RectTransform rect) => _frontAnchors.Add(rect, (rect.anchorMin, rect.anchorMax));
            Remember(_frontNavigation); Remember(_frontTitle.rectTransform); Remember(_page); Remember(_frontFade);
            Remember(_statusLabel.rectTransform); Remember((RectTransform)_reconnectMenuButton.transform);
            Remember((RectTransform)_cancelReconnectMenuButton.transform);
            foreach (var button in _frontButtons) Remember(button);
        }

        private void UpdatePhoneFrontLayout()
        {
            if (_frontNavigation == null || _page == null) return;
            bool phone = PhoneHudLayout.Compact;
            bool showFront = !_page.gameObject.activeSelf;
            if (_frontNavigation.gameObject.activeSelf != showFront) _frontNavigation.gameObject.SetActive(showFront);
            bool showLive = !phone || !_page.gameObject.activeSelf;
            if (_liveChip != null && _liveChip.gameObject.activeSelf != showLive) _liveChip.gameObject.SetActive(showLive);
            if (_phoneFront == phone) return;
            _phoneFront = phone;
            if (_createButton != null) _createButton.SetActive(!phone);
            _frontNavigation.GetComponent<Image>().color = phone ? Color.clear : PcSideShade;
            if (_frontFade != null) _frontFade.gameObject.SetActive(phone);
            foreach (var entry in _frontAnchors) SetBounds(entry.Key, entry.Value.min, entry.Value.max);
            _frontTagline.gameObject.SetActive(!phone); _frontFooter.gameObject.SetActive(!phone); _frontRule.gameObject.SetActive(!phone);
            _frontTitle.text = phone ? "FREAK OFF: THE GAME" : "FREAK OFF:\nTHE GAME";
            _frontTitle.fontSize = phone ? 32 : 38;
            if (phone)
            {
                SetBounds(_frontNavigation, Vector2.zero, Vector2.one);
                SetBounds(_frontFade, Vector2.zero, new Vector2(.64f, 1));   // the button grid holds the left half; Diddy the right
                SetBounds(_frontTitle.rectTransform, new Vector2(.05f, .82f), new Vector2(.95f, .95f));
                SetBounds(_page, new Vector2(.035f, .20f), new Vector2(.965f, .98f));
                SetBounds(_statusLabel.rectTransform, new Vector2(.05f, .015f), new Vector2(.95f, .085f));
                SetBounds((RectTransform)_reconnectMenuButton.transform, new Vector2(.52f, .10f), new Vector2(.95f, .18f));
                SetBounds((RectTransform)_cancelReconnectMenuButton.transform, new Vector2(.05f, .10f), new Vector2(.48f, .18f));
            }
            for (int i = 0; i < _frontButtons.Count; i++)
            {
                var button = _frontButtons[i];
                if (phone)
                {
                    MenuTouchRules.FrontButtonBounds(i, out var min, out var max);
                    SetBounds(button, min, max);
                }
                // Selectable multiplies its state tint by the Image color. Tinting this image dark (or nearly transparent
                // on PC) also erased the controller highlight, so the layout belongs in the normal state only.
                button.GetComponent<Image>().color = Color.white;
                var selectable = button.GetComponent<Button>();
                var colors = selectable.colors;
                colors.normalColor = phone ? new Color(.11f, .07f, .15f, .9f) : new Color(1, 1, 1, .015f);
                selectable.colors = colors;
                button.GetComponentInChildren<Text>().alignment = phone ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft;
            }
        }

        private static void SetBounds(RectTransform rect, Vector2 min, Vector2 max)
        {
            rect.anchorMin = min; rect.anchorMax = max;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }
    }
}
