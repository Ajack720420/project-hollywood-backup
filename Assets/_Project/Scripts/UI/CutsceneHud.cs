using ProjectHollywood.Gameplay;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectHollywood.UI
{
    /// <summary>
    /// What the pre-match scene puts over the picture: the bars, where you are and who you are, each objective as its shot plays, a
    /// viewfinder and an upload bar over the guest's two jobs, and the line it goes out on. All of it is worked out from the scene's
    /// time, so it can't fall out of step with the camera. The words are shared with the briefing (MatchCutsceneRules).
    /// </summary>
    public sealed class CutsceneHud
    {
        private static readonly Color GuestAccent = new Color(.4f, .79f, .84f), DiddyAccent = new Color(.96f, .43f, .28f);

        private sealed class Step
        {
            public RectTransform rect;
            public CanvasGroup group;
            public Text number, title, line;
            public HudShape chip;
        }

        private readonly GameObject _root;
        private readonly RectTransform _picture;
        private readonly HudShape _barTop, _barBottom, _black, _white, _scrimTop, _scrimBottom;
        private readonly Text _slate, _place, _quip, _role, _roleLine, _closer, _skip, _clock, _finderWord, _uploadWord;
        private readonly CanvasGroup _slateGroup, _roleGroup;
        private readonly HudShape _closerFrame;
        private readonly HudStrokes _finder;
        private readonly RectTransform _uploadBar;
        private readonly HudShape _uploadFill;
        private readonly Step[] _steps = new Step[3];
        private readonly Canvas _canvas;
        private CutsceneWords _words;
        private bool _diddy;
        private float _whiteAt = -10f, _whitePeak, _pictureHeight = -1f;

        public bool Active => _root != null && _root.activeSelf;
        public string Role => _role != null ? _role.text : "";
        public string Closer => _closer != null && _closer.gameObject.activeSelf ? _closer.text : "";
        /// <summary>The objective on screen right now (0-2), or -1.</summary>
        public int StepShowing { get; private set; } = -1;
        public string StepTitle(int i) => _steps[i].title.text;
        public string StepLine(int i) => _steps[i].line.text;
        public Canvas Canvas => _canvas;

        public CutsceneHud(Transform parent)
        {
            _root = new GameObject("Match cutscene canvas");
            _root.transform.SetParent(parent, false);
            _canvas = _root.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay; _canvas.sortingOrder = 31;
            var scaler = _root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            UiScale.Apply(scaler, new Vector2(1280, 720)); scaler.matchWidthOrHeight = .5f;

            _white = Cover("Flash", Color.white);
            _barTop = Cover("Top bar", Color.black);
            _barBottom = Cover("Bottom bar", Color.black);

            _picture = new GameObject("Picture", typeof(RectTransform)).GetComponent<RectTransform>();
            _picture.SetParent(_root.transform, false);
            // Clear of a phone's notch and corners.
            var content = new GameObject("Picture content", typeof(RectTransform)).GetComponent<RectTransform>();
            content.SetParent(_picture, false);
            float margin = TouchControls.Enabled ? .05f : 0f;
            Anchor(content, margin, 0f, 1f - margin, 1f);

            // A little shade behind the words, so they read over a bright map.
            _scrimTop = HudKit.Make<HudShape>(content, "Top shade");
            _scrimTop.Set(new Color(0f, 0f, 0f, .8f), new Color(0f, 0f, 0f, 0f)); _scrimTop.raycastTarget = false;
            Anchor(_scrimTop.rectTransform, 0f, .58f, 1f, 1f);
            _scrimBottom = HudKit.Make<HudShape>(content, "Bottom shade");
            _scrimBottom.Set(new Color(0f, 0f, 0f, 0f), new Color(0f, 0f, 0f, .88f)); _scrimBottom.raycastTarget = false;
            Anchor(_scrimBottom.rectTransform, 0f, 0f, 1f, .62f);

            // The viewfinder, behind the words: it frames the evidence on the right of the picture.
            _finder = HudKit.Make<HudStrokes>(content, "Viewfinder");
            _finder.raycastTarget = false; _finder.thickness = 3f; _finder.Draw(HudIcons.LockCorners);
            Anchor(_finder.rectTransform, .44f, .12f, .93f, .9f);
            _finderWord = Words(content, "Viewfinder word", 16, false, .44f, .9f, .93f, .98f, TextAnchor.MiddleCenter, Color.white, FontStyle.Bold);

            // Where and who.
            var slate = Group(content, "Slate", .035f, .74f, .7f, .97f, out _slateGroup);
            _slate = Words(slate, "Slate name", 30, true, 0f, .55f, 1f, 1f, TextAnchor.MiddleLeft, Color.white);
            _place = Words(slate, "Slate place", 16, false, 0f, .29f, 1f, .57f, TextAnchor.MiddleLeft, HudKit.Paper, FontStyle.Bold);
            _quip = Words(slate, "Slate quip", 14, false, 0f, .02f, 1f, .29f, TextAnchor.MiddleLeft, HudKit.Gold, FontStyle.Bold);

            var role = Group(content, "Role", .035f, .05f, .965f, .4f, out _roleGroup);
            _role = Words(role, "Role name", 64, true, 0f, .32f, 1f, 1f, TextAnchor.MiddleLeft, Color.white);
            var roleShadow = _role.GetComponent<Shadow>();
            roleShadow.effectColor = new Color(0f, 0f, 0f, .95f); roleShadow.effectDistance = new Vector2(3f, -3f);
            _roleLine = Words(role, "Role line", 22, false, 0f, 0f, 1f, .34f, TextAnchor.MiddleLeft, HudKit.Paper, FontStyle.Bold);

            for (int i = 0; i < _steps.Length; i++) _steps[i] = BuildStep(content, i);

            // The upload runs along the bottom of its objective's card, and says how it's going at the card's right.
            var uploadCard = _steps[1].rect;
            _uploadBar = new GameObject("Upload", typeof(RectTransform)).GetComponent<RectTransform>();
            _uploadBar.SetParent(uploadCard, false);
            Anchor(_uploadBar, .135f, .04f, .9f, .09f);
            var back = HudKit.Fill(HudKit.Make<HudShape>(_uploadBar, "Upload back"));
            back.Set(new Color(1f, 1f, 1f, .14f), new Color(1f, 1f, 1f, .14f)); back.raycastTarget = false;
            _uploadFill = HudKit.Make<HudShape>(_uploadBar, "Upload fill");
            _uploadFill.Set(GuestAccent, GuestAccent); _uploadFill.raycastTarget = false;
            var fill = _uploadFill.rectTransform; fill.pivot = new Vector2(0f, .5f); fill.anchorMin = Vector2.zero; fill.anchorMax = new Vector2(0f, 1f); fill.offsetMin = fill.offsetMax = Vector2.zero;
            _uploadWord = Words(uploadCard, "Upload word", 14, false, .55f, .58f, .9f, .92f, TextAnchor.MiddleRight, Color.white, FontStyle.Bold);

            _black = Cover("Black", Color.black);

            _closer = Words(_root.transform, "Closer", 46, true, .06f, .08f, .94f, .24f, TextAnchor.MiddleCenter, HudKit.Red);
            _closer.rectTransform.localEulerAngles = new Vector3(0f, 0f, -1.5f);
            _closerFrame = HudKit.Frame(_closer.transform, "Stamp", HudKit.Red, 3.5f);
            _closer.gameObject.SetActive(false);

            _clock = Words(_root.transform, "Clock", 13, false, .03f, .012f, .4f, .05f, TextAnchor.MiddleLeft, HudKit.Muted, FontStyle.Bold);
            _skip = Words(_root.transform, "Skip", 13, false, .6f, .012f, .97f, .05f, TextAnchor.MiddleRight, HudKit.Muted, FontStyle.Bold);
            _root.SetActive(false);
        }

        private Step BuildStep(RectTransform parent, int index)
        {
            var holder = new GameObject("Objective " + (index + 1), typeof(RectTransform)).GetComponent<RectTransform>();
            holder.SetParent(parent, false);
            Anchor(holder, .03f, 0f, .62f, .2f);
            var step = new Step { group = holder.gameObject.AddComponent<CanvasGroup>(), rect = holder };
            step.group.blocksRaycasts = false; step.group.interactable = false; step.group.alpha = 0f;
            step.chip = HudKit.Fill(HudKit.Make<HudShape>(holder, "Back"));
            step.chip.Slant(0, 0, 28, 0).Set(new Color(.04f, .04f, .05f, .86f), new Color(.02f, .02f, .03f, .78f));
            step.chip.raycastTarget = false;
            step.number = Words(holder, "Number", 50, true, .015f, .05f, .12f, .95f, TextAnchor.MiddleCenter, Color.white);
            step.title = Words(holder, "Title", 27, true, .135f, .5f, .98f, .95f, TextAnchor.MiddleLeft, Color.white);
            step.line = Words(holder, "Line", 18, false, .135f, .12f, .98f, .52f, TextAnchor.MiddleLeft, HudKit.Paper, FontStyle.Bold);
            return step;
        }

        private HudShape Cover(string name, Color color)
        {
            var shape = HudKit.Fill(HudKit.Make<HudShape>(_root.transform, name));
            shape.Set(color, color); shape.raycastTarget = false;
            return shape;
        }

        private static RectTransform Group(RectTransform parent, string name, float x0, float y0, float x1, float y1, out CanvasGroup group)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            Anchor(rect, x0, y0, x1, y1);
            group = rect.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false; group.interactable = false; group.alpha = 0f;
            return rect;
        }

        private static void Anchor(RectTransform rect, float x0, float y0, float x1, float y1)
        {
            rect.anchorMin = new Vector2(x0, y0); rect.anchorMax = new Vector2(x1, y1); rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        private static Text Words(Transform parent, string name, int size, bool display, float x0, float y0, float x1, float y1, TextAnchor anchor, Color color, FontStyle style = FontStyle.Normal)
        {
            var text = UiFactory.CreateText(parent, name, "", size, anchor, color, new Vector2(x0, y0), new Vector2(x1, y1), Vector2.zero, Vector2.zero);
            text.raycastTarget = false; text.supportRichText = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow; text.verticalOverflow = VerticalWrapMode.Overflow;
            if (display) HollywoodUiTheme.ApplyDisplayFont(text, true);
            HudFonts.Use(text, display, size, color, style);
            var shadow = text.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, .75f); shadow.effectDistance = new Vector2(1.5f, -1.5f);
            return text;
        }

        public void Show(bool show)
        {
            if (_root.activeSelf != show) _root.SetActive(show);
        }

        /// <summary>The words and the side's colour. Called again if the player changes device part-way through.</summary>
        public void SetWords(in CutsceneWords words, bool diddy, string skipKey)
        {
            _words = words; _diddy = diddy;
            Color accent = diddy ? DiddyAccent : GuestAccent;
            _slate.text = words.slate;
            _quip.text = words.quip;
            _role.text = words.role; _role.color = accent;
            _roleLine.text = words.roleLine;
            for (int i = 0; i < _steps.Length; i++)
            {
                _steps[i].number.text = (i + 1).ToString();
                _steps[i].number.color = accent;
                _steps[i].title.text = words.steps[i].title;
                _steps[i].line.text = words.steps[i].line;
            }
            _closer.text = words.closer;
            var r = _closerFrame.rectTransform;
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(.5f, .5f); r.anchoredPosition = Vector2.zero;
            r.sizeDelta = new Vector2(_closer.preferredWidth + 46f, 78f);
            _skip.text = $"[{skipKey}] SKIP";
        }

        /// <summary>A pop of white, as a flash or a blast fills the frame.</summary>
        public void FlashWhite(float strength, float sceneTime) { _whiteAt = sceneTime; _whitePeak = strength; }

        /// <summary>A new scene: nothing carries over from the last one on this match (a blast's time would go off again in the next).</summary>
        public void Restart() { _whiteAt = -10f; _whitePeak = 0f; }

        public void SetPicture(float pictureHeight)
        {
            if (Mathf.Abs(pictureHeight - _pictureHeight) < .001f) return;
            _pictureHeight = pictureHeight;
            float bar = (1f - pictureHeight) * .5f;
            Anchor(_picture, 0f, bar, 1f, 1f - bar);
            Anchor(_barTop.rectTransform, 0f, 1f - bar, 1f, 1f);
            Anchor(_barBottom.rectTransform, 0f, 0f, 1f, bar);
            Anchor(_white.rectTransform, 0f, bar, 1f, 1f - bar);
            _barTop.enabled = _barBottom.enabled = bar > .001f;
            // Each objective's card sits half in the bottom bar, out of the way of the picture.
            float sink = pictureHeight > 0f ? bar / pictureHeight * .55f : 0f;
            foreach (var step in _steps) Anchor(step.rect, .03f, -sink, .62f, .2f - sink);
        }

        /// <summary>Everything at this moment of the scene.</summary>
        public void Evaluate(CutsceneScript script, float t, float fade, int seconds, float dt)
        {
            var sequence = script.sequence;
            float end0 = Flint.WorldBuilder.FlintCinematicEvaluation.ShotDuration(sequence.shots[0]);
            // Where you are comes first, then who you are.
            _slateGroup.alpha = MatchCutsceneRules.Appear(t, .3f, end0, .3f, .02f);
            int typed = Mathf.Clamp(Mathf.FloorToInt((t - .4f) * 46f), 0, _words.place.Length);
            if (_place.text.Length != typed) _place.text = _words.place.Substring(0, typed);
            float role = MatchCutsceneRules.Appear(t, .75f, end0, .16f, .02f);
            _roleGroup.alpha = role;
            _scrimTop.canvasRenderer.SetAlpha(_slateGroup.alpha);
            _scrimBottom.canvasRenderer.SetAlpha(role);
            _role.rectTransform.localScale = Vector3.one * (1f + .12f * (1f - Mathf.Clamp01((t - .75f) / .16f)));

            StepShowing = -1;
            for (int i = 0; i < _steps.Length; i++)
            {
                int shot = script.stepShots[i];
                float from = Flint.WorldBuilder.FlintCinematicEvaluation.ShotStart(sequence, shot);
                float until = from + Flint.WorldBuilder.FlintCinematicEvaluation.ShotDuration(sequence.shots[shot]);
                float a = MatchCutsceneRules.Appear(t, from + .08f, until - .03f, .16f, .07f);
                _steps[i].group.alpha = a;
                _steps[i].rect.anchoredPosition = new Vector2(-46f * (1f - a) * (1f - a), 0f);
                if (a > 0f) StepShowing = i;
            }

            // The guest's phone: lining it up, then the shot's taken.
            bool finder = false;
            if (script.photoShot >= 0)
            {
                float from = Flint.WorldBuilder.FlintCinematicEvaluation.ShotStart(sequence, script.photoShot);
                float until = from + Flint.WorldBuilder.FlintCinematicEvaluation.ShotDuration(sequence.shots[script.photoShot]);
                finder = t >= from && t < until;
                if (finder)
                {
                    bool taken = t - from > .95f;
                    _finderWord.text = taken ? "PHOTOGRAPHED" : "HOLD STILL";
                    _finder.color = _finderWord.color = taken ? new Color(.55f, .95f, .68f) : Color.white;
                    if (!taken) _finder.rectTransform.localScale = Vector3.one * (1.07f - .07f * Mathf.Clamp01((t - from) / .5f));
                }
            }
            if (_finder.gameObject.activeSelf != finder) { _finder.gameObject.SetActive(finder); _finderWord.gameObject.SetActive(finder); }

            bool uploading = false;
            if (script.uploadShot >= 0)
            {
                float from = Flint.WorldBuilder.FlintCinematicEvaluation.ShotStart(sequence, script.uploadShot);
                float until = from + Flint.WorldBuilder.FlintCinematicEvaluation.ShotDuration(sequence.shots[script.uploadShot]);
                uploading = t >= from && t < until;
                if (uploading)
                {
                    float done = Mathf.Clamp01((t - from - .2f) / 1.65f);
                    _uploadFill.rectTransform.anchorMax = new Vector2(done, 1f);
                    _uploadWord.text = done >= 1f ? "SENT" : "SENDING PHOTOS";
                    _uploadWord.color = done >= 1f ? new Color(.55f, .95f, .68f) : Color.white;
                }
            }
            if (_uploadBar.gameObject.activeSelf != uploading) { _uploadBar.gameObject.SetActive(uploading); _uploadWord.gameObject.SetActive(uploading); }
            if (_diddy) { if (_uploadBar.gameObject.activeSelf) _uploadBar.gameObject.SetActive(false); }

            // The line it goes out on punches in over the last shot, and stays through the fade.
            int last = sequence.shots.Count - 1;
            float closerAt = Flint.WorldBuilder.FlintCinematicEvaluation.ShotStart(sequence, last) + script.closerAt;
            bool closer = t >= closerAt;
            if (_closer.gameObject.activeSelf != closer) _closer.gameObject.SetActive(closer);
            if (closer)
            {
                float punch = Mathf.Clamp01((t - closerAt) / .14f);
                _closer.rectTransform.localScale = Vector3.one * Mathf.Lerp(1.7f, 1f, punch);
                _closer.canvasRenderer.SetAlpha(punch);
                _closerFrame.canvasRenderer.SetAlpha(punch);
            }

            _black.color = new Color(0f, 0f, 0f, Mathf.Clamp01(fade));
            float whiteAge = (t - _whiteAt) / .16f;
            _white.color = new Color(1f, 1f, 1f, whiteAge >= 0f && whiteAge < 1f ? _whitePeak * (1f - whiteAge) : 0f);
            _white.transform.SetAsLastSibling();
            if (_clock != null)
            {
                string clock = "MATCH STARTS IN " + seconds;
                if (_clock.text != clock) _clock.text = clock;
            }
        }

        /// <summary>After the scene: just the black, lifting off the player's own camera.</summary>
        public void FadeOnly(float fade)
        {
            _slateGroup.alpha = _roleGroup.alpha = 0f;
            _scrimTop.canvasRenderer.SetAlpha(0f); _scrimBottom.canvasRenderer.SetAlpha(0f);
            foreach (var step in _steps) step.group.alpha = 0f;
            _finder.gameObject.SetActive(false); _finderWord.gameObject.SetActive(false);
            _uploadBar.gameObject.SetActive(false); _uploadWord.gameObject.SetActive(false);
            _closer.gameObject.SetActive(false);
            _clock.text = ""; _skip.text = "";
            _barTop.enabled = _barBottom.enabled = false;
            _pictureHeight = -1f;
            _white.color = Color.clear;
            _black.color = new Color(0f, 0f, 0f, fade);
        }

        public void Destroy()
        {
            if (_root != null) Object.Destroy(_root);
        }
    }
}
