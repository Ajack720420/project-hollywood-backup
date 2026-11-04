using UnityEngine;
using UnityEngine.UI;

namespace ProjectHollywood.UI
{
    /// <summary>Shared art direction for the mansion menus and match HUD.</summary>
    public static class HollywoodUiTheme
    {
        public static readonly Color Ink = new Color(.018f, .025f, .034f, 1f);
        public static readonly Color Glass = new Color(.028f, .038f, .048f, .86f);
        public static readonly Color Paper = new Color(.94f, .92f, .87f, 1f);
        public static readonly Color Muted = new Color(.67f, .71f, .72f, 1f);
        public static readonly Color Coral = new Color(.91f, .34f, .22f, 1f);
        public static readonly Color Gold = new Color(.97f, .78f, .34f, 1f);
        public static readonly Color ButtonInk = new Color(.085f, .108f, .126f, .98f);

        private static Font _displayFont;
        private static Sprite _mansionBackdrop;

        public static Font DisplayFont
        {
            get
            {
                if (_displayFont == null) _displayFont = Resources.Load<Font>("OriginalMenuFont");
                return _displayFont;
            }
        }

        public static void ApplyDisplayFont(Text text, bool bold = false)
        {
            if (text == null) return;
            if (DisplayFont != null) text.font = DisplayFont;
            if (bold) text.fontStyle = FontStyle.Bold;
        }

        public static void ApplyMansionBackdrop(Image image, float opacity = 1f)
        {
            if (image == null) return;
            image.raycastTarget = false;
            if (_mansionBackdrop == null)
            {
                Texture2D texture = Resources.Load<Texture2D>("UI/ResultsMansionBackground");
                if (texture != null)
                    _mansionBackdrop = Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height),
                        new Vector2(.5f, .5f), 100f);
            }

            if (_mansionBackdrop == null)
            {
                image.color = Color.clear;
                return;
            }
            image.sprite = _mansionBackdrop;
            image.type = Image.Type.Simple;
            image.color = new Color(1f, 1f, 1f, Mathf.Clamp01(opacity));
            AspectRatioFitter crop = image.GetComponent<AspectRatioFitter>();
            if (crop == null) crop = image.gameObject.AddComponent<AspectRatioFitter>();
            crop.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            crop.aspectRatio = (float)_mansionBackdrop.texture.width / _mansionBackdrop.texture.height;
        }

        public static void StyleButton(Button button, bool primary = false)
        {
            if (button == null) return;
            ApplyDisplayFont(button.GetComponentInChildren<Text>(), true);
            ColorBlock colors = button.colors;
            colors.normalColor = primary ? Coral : ButtonInk;
            colors.highlightedColor = primary ? new Color(1f, .44f, .29f, 1f) : new Color(.19f, .23f, .25f, 1f);
            colors.selectedColor = Gold;
            colors.pressedColor = new Color(.70f, .23f, .16f, 1f);
            colors.disabledColor = new Color(.20f, .21f, .22f, .60f);
            colors.fadeDuration = .06f;
            button.transition = Selectable.Transition.ColorTint;
            button.colors = colors;
        }
    }
}
