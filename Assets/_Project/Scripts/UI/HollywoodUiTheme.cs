using UnityEngine;
using UnityEngine.UI;

namespace ProjectHollywood.UI
{
    /// <summary>
    /// Shared art direction for the mansion menus and match HUD:
    /// After-Hours Velvet VIP (deep nightclub plum-obsidian, 24K champagne gold, electric velvet crimson)
    /// paired with a 3-tier editorial font hierarchy (HollywoodEstate headlines, BarlowCondensed UI/badges, Barlow prose).
    /// </summary>
    public static class HollywoodUiTheme
    {
        // Deep Nightclub Velvet-Obsidian & Smoked Plum Glass
        public static readonly Color Ink = new Color(.018f, .008f, .028f, 1f);
        public static readonly Color Glass = new Color(.036f, .016f, .054f, .92f);
        public static readonly Color VelvetCard = new Color(.042f, .018f, .064f, .95f);
        public static readonly Color VelvetInput = new Color(.026f, .011f, .040f, .98f);

        // Warm Champagne Ivory & Soft Mauve-Silver Copy
        public static readonly Color Paper = new Color(.98f, .95f, .90f, 1f);
        public static readonly Color Muted = new Color(.76f, .69f, .81f, 1f);

        // Electric VIP Velvet Crimson / Club Magenta (Primary CTA) & 24K Champagne Gold (Highlight / Focus)
        public static readonly Color Coral = new Color(.85f, .14f, .39f, 1f);
        public static readonly Color Gold = new Color(.96f, .82f, .48f, 1f);
        public static readonly Color ChampagneBorder = new Color(.96f, .82f, .48f, .32f);
        public static readonly Color CrimsonBorder = new Color(.90f, .20f, .46f, .48f);
        public static readonly Color ButtonInk = new Color(.072f, .032f, .108f, .98f);

        private static Font _titleFont;
        private static Font _displayFont;
        private static Font _bodyFont;
        private static Sprite _mansionBackdrop;

        /// <summary>Luxury chateau / tabloid headline font (HollywoodEstate-Bold).</summary>
        public static Font TitleFont
        {
            get
            {
                if (_titleFont == null)
                    _titleFont = Resources.Load<Font>("WorldTypography/HollywoodEstate-Bold") ?? DisplayFont;
                return _titleFont;
            }
        }

        /// <summary>Punchy nightclub condensed UI font for buttons, badges, and headers (BarlowCondensed-SemiBold).</summary>
        public static Font DisplayFont
        {
            get
            {
                if (_displayFont == null)
                    _displayFont = Resources.Load<Font>("WorldTypography/BarlowCondensed-SemiBold")
                        ?? Resources.Load<Font>("OriginalMenuFont");
                return _displayFont;
            }
        }

        /// <summary>Clean editorial prose font for bios, descriptions, and lore (Barlow-Medium).</summary>
        public static Font BodyFont
        {
            get
            {
                if (_bodyFont == null)
                    _bodyFont = Resources.Load<Font>("WorldTypography/Barlow-Medium") ?? DisplayFont;
                return _bodyFont;
            }
        }

        public static void ApplyHeroTitleFont(Text text)
        {
            if (text == null) return;
            if (TitleFont != null) text.font = TitleFont;
            text.fontStyle = FontStyle.Bold;
            if (text.GetComponent<Shadow>() == null)
            {
                var shadow = text.gameObject.AddComponent<Shadow>();
                shadow.effectColor = new Color(0f, 0f, 0f, .78f);
                shadow.effectDistance = new Vector2(2f, -2f);
            }
        }

        public static void ApplyDisplayFont(Text text, bool bold = false)
        {
            if (text == null) return;
            if (DisplayFont != null) text.font = DisplayFont;
            if (bold) text.fontStyle = FontStyle.Bold;
        }

        public static void ApplyBodyFont(Text text, bool bold = false)
        {
            if (text == null) return;
            if (BodyFont != null) text.font = BodyFont;
            text.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
        }

        /// <summary>Frames a UI panel with a 4-sided 24K Champagne Gold or Velvet Crimson hairline border.</summary>
        public static void FramePanel(Transform panel, Color borderColor, float xThick = .005f, float yThick = .014f)
        {
            if (panel == null) return;
            CreateBorderEdge(panel, "FrameTop", new Vector2(0f, 1f - yThick), Vector2.one, borderColor);
            CreateBorderEdge(panel, "FrameBottom", Vector2.zero, new Vector2(1f, yThick), borderColor);
            CreateBorderEdge(panel, "FrameLeft", Vector2.zero, new Vector2(xThick, 1f), borderColor);
            CreateBorderEdge(panel, "FrameRight", new Vector2(1f - xThick, 0f), Vector2.one, borderColor);
        }

        private static void CreateBorderEdge(Transform parent, string name, Vector2 min, Vector2 max, Color color)
        {
            var edge = UiFactory.CreatePanel(parent, name, min, max, Vector2.zero, Vector2.zero, color);
            edge.GetComponent<Image>().raycastTarget = false;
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
            var label = button.GetComponentInChildren<Text>();
            ApplyDisplayFont(label, true);
            ColorBlock colors = button.colors;
            colors.normalColor = primary ? Coral : ButtonInk;
            colors.highlightedColor = primary ? new Color(.98f, .22f, .48f, 1f) : new Color(.16f, .075f, .23f, 1f);
            colors.selectedColor = Gold;
            colors.pressedColor = new Color(.64f, .09f, .28f, 1f);
            colors.disabledColor = new Color(.12f, .08f, .16f, .55f);
            colors.fadeDuration = .06f;
            button.transition = Selectable.Transition.ColorTint;
            button.colors = colors;
        }
    }
}
