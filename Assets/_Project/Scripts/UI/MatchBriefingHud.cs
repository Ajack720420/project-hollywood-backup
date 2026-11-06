using System.Collections.Generic;
using ProjectHollywood.Audio;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace ProjectHollywood.UI
{
    /// <summary>
    /// The briefing before every match (MatchBriefingRules): a dossier that fills the screen over the countdown. Who you are, then
    /// three steps arriving one at a time, each beside the real thing (the evidence and a Starlink turn on little stages), then a
    /// line stamped across the bottom. Press anything to skip it on your own screen. Presentation only: it reads the phase and the
    /// timer and never touches the match.
    /// </summary>
    [DefaultExecutionOrder(245)]
    public sealed class MatchBriefingHud : MonoBehaviour
    {
        private const int StageSize = 320;
        private static readonly Color Back = new Color(.024f, .024f, .032f, .97f);
        private static readonly Color GuestAccent = new Color(.4f, .79f, .84f), DiddyAccent = new Color(.96f, .43f, .28f);

        private sealed class Card
        {
            public RectTransform rect;
            public CanvasGroup group;
            public Text number, title, body;
            public RawImage picture;
            public HudStrokes icon;
            public HudShape frame;
            public bool shown;
        }

        private GameObject _root;
        private Text _eyebrow, _title, _subtitle, _closer, _skip, _clock;
        private HudShape _eyebrowFrame, _closerFrame;
        private readonly Card[] _cards = new Card[3];
        private readonly List<BriefingStage> _stages = new List<BriefingStage>();
        private bool _running, _skipped, _diddy, _closerShown;
        private float _elapsed, _startedAt;
        private Briefing _briefing;
        private string _textKey;

        /// <summary>For tests: on screen right now, its headline, and how many steps have come in.</summary>
        public bool Showing => _running && _root != null && _root.activeSelf;
        /// <summary>It's up, and a press skips it, so the HUD's buttons underneath keep out of it (GameplayHudUI).</summary>
        public static bool OnScreen { get; private set; }
        public string Title => _title != null ? _title.text : "";
        public string Closer => _closer != null && _closer.gameObject.activeSelf ? _closer.text : "";
        public int StepsIn { get { int n = 0; foreach (var card in _cards) if (card != null && card.shown) n++; return n; } }
        public Briefing Current => _briefing;

        private void LateUpdate()
        {
            var match = MatchStateNetwork.Instance;
            bool countdown = match != null && match.IsSpawned && match.Phase.Value == MatchPhase.Countdown && !match.IsHangout;
            // Practice has its own card (PracticeHud), and nothing to brief. A map with a pre-match scene tells it there instead.
            if (SoloMatch.Practice || MatchCutsceneDirector.Handles(match)) countdown = false;
            float timer = countdown ? match.PhaseTimer.Value : 0f;
            if (!countdown || timer <= MatchBriefingRules.EndsAtTimer)
            {
                if (_running) Stop();
                if (!countdown) _skipped = false;
                return;
            }
            if (!_running)
            {
                if (_skipped || timer < MatchBriefingRules.MinimumCountdown) return;
                Begin();
            }
            bool menu = PlayerMenuUI.IsOpen;
            if (_root.activeSelf == menu) _root.SetActive(!menu);
            UpdateWords(match);
            // By the match's own clock, not the frame's: a long frame as the countdown starts (the props building, a phone catching
            // up after the load) would otherwise bring the whole thing in at once.
            _startedAt = Mathf.Max(_startedAt, timer);
            _elapsed = _startedAt - timer;
            Animate(timer);
            if (!menu && _elapsed > .5f && SkipPressed()) { _skipped = true; Stop(); }
        }

        private static bool SkipPressed()
        {
            var pad = Gamepad.current; var kb = Keyboard.current; var mouse = Mouse.current; var touch = Touchscreen.current;
            return GameControls.Pressed(pad?.buttonSouth) || GameControls.Pressed(kb?.spaceKey) || GameControls.Pressed(kb?.enterKey) ||
                   GameControls.Pressed(mouse?.leftButton) || GameControls.Pressed(touch?.primaryTouch.press);
        }

        // The countdown can't know who's Diddy for certain until it ends, but it knows what the casting will do: the host works out
        // the next Diddy all through the lobby, and solo the player's choice decides.
        internal static bool LocalIsNextDiddy(MatchStateNetwork match, NetworkPlayerCharacter local)
        {
            if (SoloMatch.Active) return SoloMatch.HumanHunts;
            return local != null && local.IsSpawned && match.NextDiddy.Value != ulong.MaxValue && match.NextDiddy.Value == local.SessionClientId;
        }

        private void Begin()
        {
            if (_root == null) Build();
            _running = true; _elapsed = 0f; _startedAt = 0f; _closerShown = false; _textKey = null;
            foreach (var card in _cards) { card.shown = false; card.group.alpha = 0f; }
            _closer.gameObject.SetActive(false);
            _root.SetActive(true);
            OnScreen = true;
            var match = MatchStateNetwork.Instance;
            UpdateWords(match);
        }

        private void Stop()
        {
            _running = false;
            OnScreen = false;
            if (_root != null) _root.SetActive(false);
            ClearStages();
        }

        private void OnDestroy() { OnScreen = false; ClearStages(); }

        private void ClearStages()
        {
            foreach (var stage in _stages) stage.Dispose();
            _stages.Clear();
        }

        // The words depend on who you are and what's in your hands: they change at once if either does.
        private void UpdateWords(MatchStateNetwork match)
        {
            var local = NetworkPlayerCharacter.LocalPlayer;
            bool diddy = LocalIsNextDiddy(match, local), pad = GameControls.UsingController;
            string key = $"{diddy}|{pad}|{TouchControls.Active}|{GameControls.PlayStation}";
            if (key == _textKey) return;
            _textKey = key;
            _diddy = diddy;
            if (diddy)
            {
                string find, weapons;
                if (pad) MatchBriefingRules.DiddyControllerLines(GameControls.XRayLabel, GameControls.LockOnLabel, GameControls.WheelLabel, GameControls.AttackLabel, GameControls.FireLabel, out find, out weapons);
                else MatchBriefingRules.DiddyOtherLines(GameControls.XRayLabel, GameControls.AttackLabel, out find, out weapons);
                _briefing = MatchBriefingRules.ForDiddy(find, weapons);
            }
            else _briefing = MatchBriefingRules.ForGuest(GameControls.InteractLabel);
            ApplyWords();
        }

        private void ApplyWords()
        {
            Color accent = _diddy ? DiddyAccent : GuestAccent;
            _eyebrow.text = _briefing.eyebrow;
            _eyebrow.rectTransform.sizeDelta = new Vector2(_eyebrow.preferredWidth + 30f, 34f);
            FitFrame(_eyebrowFrame, _eyebrow, 26f, 34f);
            _title.text = _briefing.title; _title.color = accent;
            _subtitle.text = _briefing.subtitle;
            _closer.text = _briefing.closer;
            FitFrame(_closerFrame, _closer, 44f, 70f);
            _skip.text = $"[{GameControls.Hint(GameControls.South, "TAP", "SPACE")}] SKIP";
            ClearStages();
            for (int i = 0; i < _cards.Length; i++)
            {
                var card = _cards[i];
                var step = _briefing.steps[i];
                card.number.text = (i + 1).ToString();
                card.number.color = accent;
                card.title.text = step.title;
                card.body.text = step.body;
                card.frame.Outline(1.5f, new Color(accent.r, accent.g, accent.b, .55f));
                var art = BriefingStage.Create(step.art, i);
                card.picture.gameObject.SetActive(art != null);
                card.icon.gameObject.SetActive(art == null);
                if (art != null) { card.picture.texture = art.Texture; _stages.Add(art); }
                else
                {
                    card.icon.Draw(step.art == BriefingArt.Gate ? HudIcons.Gate : HudIcons.Eye);
                    card.icon.color = accent;
                }
            }
        }

        // Each step sounds like what it's about.
        private static SoundCue StepCue(BriefingArt art)
        {
            switch (art)
            {
                case BriefingArt.Evidence: return SoundCue.CameraFlash;
                case BriefingArt.Starlink: return SoundCue.MonitorsOn;
                case BriefingArt.Gate: return SoundCue.DoorToggle;
                case BriefingArt.Eye: return SoundCue.XRay;
                case BriefingArt.Weapons: return SoundCue.MeleeSwing;
                default: return SoundCue.UiClick;
            }
        }

        private static void FitFrame(HudShape frame, Text text, float padX, float height)
        {
            var r = frame.rectTransform;
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(.5f, .5f); r.anchoredPosition = Vector2.zero;
            r.sizeDelta = new Vector2(text.preferredWidth + padX, height);
        }

        private void Animate(float timer)
        {
            int count = _briefing.steps != null ? _briefing.steps.Length : 0;
            int shown = MatchBriefingRules.StepsShown(_elapsed, count);
            for (int i = 0; i < _cards.Length; i++)
            {
                var card = _cards[i];
                if (i < shown && !card.shown) { card.shown = true; AudioManager.Instance?.Play2D(StepCue(_briefing.steps[i].art), .8f); }
                float age = _elapsed - (MatchBriefingRules.FirstStepAt + i * MatchBriefingRules.StepEvery);
                float t = Mathf.Clamp01(age / MatchBriefingRules.FadeSeconds);
                card.group.alpha = t;
                float rise = 1f - t;
                card.rect.anchoredPosition = new Vector2(0f, -26f * rise * rise);
            }
            foreach (var stage in _stages) stage.Turn(Time.unscaledDeltaTime);
            float closerAge = _elapsed - MatchBriefingRules.CloserAt(count);
            if (closerAge >= 0f && !_closerShown) { _closerShown = true; _closer.gameObject.SetActive(true); AudioManager.Instance?.Play2D(SoundCue.DoorClose, .9f); }
            if (_closerShown)
            {
                float punch = Mathf.Clamp01(closerAge / .16f);
                _closer.rectTransform.localScale = Vector3.one * Mathf.Lerp(1.6f, 1f, punch);
                _closer.canvasRenderer.SetAlpha(punch);
                _closerFrame.canvasRenderer.SetAlpha(punch);
            }
            int seconds = Mathf.CeilToInt(timer);
            string clock = "MATCH STARTS IN " + seconds;
            if (_clock.text != clock) _clock.text = clock;
        }

        private void Build()
        {
            _root = new GameObject("Match briefing canvas");
            _root.transform.SetParent(transform, false);
            var canvas = _root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 30;
            var scaler = _root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            UiScale.Apply(scaler, new Vector2(1280, 720)); scaler.matchWidthOrHeight = .5f;
            var back = HudKit.Fill(HudKit.Make<HudShape>(_root.transform, "Dossier"));
            back.Set(Back, new Color(.05f, .04f, .05f, .98f));

            var content = new GameObject("Dossier content", typeof(RectTransform)).GetComponent<RectTransform>();
            content.SetParent(_root.transform, false);
            content.anchorMin = Vector2.zero; content.anchorMax = Vector2.one; content.offsetMin = content.offsetMax = Vector2.zero;
            if (TouchControls.Enabled) content.gameObject.AddComponent<SafeAreaFitter>();

            _eyebrow = Words(content, "Eyebrow", 17, false, new Vector2(.04f, .875f), new Vector2(.6f, .955f), TextAnchor.MiddleCenter, HudKit.Red, FontStyle.Bold);
            _eyebrow.horizontalOverflow = HorizontalWrapMode.Overflow;
            _eyebrow.rectTransform.anchorMax = new Vector2(.04f, .915f); _eyebrow.rectTransform.anchorMin = new Vector2(.04f, .915f);
            _eyebrow.rectTransform.pivot = new Vector2(0f, .5f); _eyebrow.rectTransform.sizeDelta = new Vector2(420f, 34f);
            _eyebrow.rectTransform.localEulerAngles = new Vector3(0f, 0f, 1.5f);
            _eyebrowFrame = HudKit.Frame(_eyebrow.transform, "Stamp", HudKit.Red, 2f);
            _title = Words(content, "Title", 60, true, new Vector2(.04f, .735f), new Vector2(.96f, .875f), TextAnchor.MiddleLeft, Color.white);
            _subtitle = Words(content, "Subtitle", 21, false, new Vector2(.04f, .675f), new Vector2(.96f, .74f), TextAnchor.MiddleLeft, HudKit.Paper);
            float[] x = { .04f, .3533f, .6667f };
            for (int i = 0; i < 3; i++) _cards[i] = BuildCard(content, i, x[i], x[i] + .2933f);
            _closer = Words(content, "Closer", 40, true, new Vector2(.1f, .045f), new Vector2(.9f, .165f), TextAnchor.MiddleCenter, HudKit.Red);
            _closer.rectTransform.localEulerAngles = new Vector3(0f, 0f, -1.5f);
            _closerFrame = HudKit.Frame(_closer.transform, "Stamp", HudKit.Red, 3.5f);
            _closer.gameObject.SetActive(false);
            _skip = Words(content, "Skip", 13, false, new Vector2(.72f, .012f), new Vector2(.97f, .05f), TextAnchor.MiddleRight, HudKit.Muted, FontStyle.Bold);
            _clock = Words(content, "Clock", 13, false, new Vector2(.03f, .012f), new Vector2(.4f, .05f), TextAnchor.MiddleLeft, HudKit.Muted, FontStyle.Bold);
            _root.SetActive(false);
        }

        private Card BuildCard(RectTransform parent, int index, float x0, float x1)
        {
            var holder = new GameObject("Step " + (index + 1), typeof(RectTransform)).GetComponent<RectTransform>();
            holder.SetParent(parent, false);
            holder.anchorMin = new Vector2(x0, .18f); holder.anchorMax = new Vector2(x1, .655f);
            holder.offsetMin = holder.offsetMax = Vector2.zero;
            var group = holder.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0f; group.blocksRaycasts = false; group.interactable = false;
            var card = new Card { group = group };
            var slide = new GameObject("Slide", typeof(RectTransform)).GetComponent<RectTransform>();
            slide.SetParent(holder, false);
            slide.anchorMin = Vector2.zero; slide.anchorMax = Vector2.one; slide.offsetMin = slide.offsetMax = Vector2.zero;
            card.rect = slide;
            HudKit.Card(slide, "Card");
            card.frame = HudKit.Fill(HudKit.Make<HudShape>(slide, "Edge"));
            card.frame.fill = false;
            // The picture on top, the words under it.
            // (The fitter takes over its object's anchors, so the space is on a holder.)
            var box = new GameObject("Picture space", typeof(RectTransform)).GetComponent<RectTransform>();
            box.SetParent(slide, false);
            box.anchorMin = new Vector2(.04f, .46f); box.anchorMax = new Vector2(.96f, .97f); box.offsetMin = box.offsetMax = Vector2.zero;
            var picture = new GameObject("Picture", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage)).GetComponent<RawImage>();
            picture.transform.SetParent(box, false);
            picture.raycastTarget = false;
            var fit = picture.gameObject.AddComponent<AspectRatioFitter>();
            fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent; fit.aspectRatio = 1f;
            card.picture = picture;
            card.icon = HudKit.Make<HudStrokes>(slide, "Icon");
            card.icon.thickness = 5f;
            var icon = card.icon.rectTransform;
            icon.anchorMin = new Vector2(.5f, .71f); icon.anchorMax = new Vector2(.5f, .71f); icon.sizeDelta = new Vector2(110f, 110f); icon.anchoredPosition = Vector2.zero;
            card.number = Words(slide, "Number", 46, true, new Vector2(.03f, .78f), new Vector2(.25f, .98f), TextAnchor.UpperLeft, Color.white);
            card.title = Words(slide, "Step title", 25, true, new Vector2(.05f, .33f), new Vector2(.95f, .46f), TextAnchor.MiddleLeft, Color.white);
            card.body = Words(slide, "Step body", 16, false, new Vector2(.05f, .02f), new Vector2(.95f, .33f), TextAnchor.UpperLeft, HudKit.Paper);
            return card;
        }

        private static Text Words(RectTransform parent, string name, int size, bool display, Vector2 min, Vector2 max, TextAnchor anchor, Color color, FontStyle style = FontStyle.Normal)
        {
            var text = UiFactory.CreateText(parent, name, "", size, anchor, color, min, max, Vector2.zero, Vector2.zero);
            text.raycastTarget = false; text.supportRichText = false;
            text.horizontalOverflow = HorizontalWrapMode.Wrap; text.verticalOverflow = VerticalWrapMode.Overflow;
            if (display) HollywoodUiTheme.ApplyDisplayFont(text, true);
            HudFonts.Use(text, display, size, color, style);
            return text;
        }
    }

    /// <summary>
    /// A little stage far off the map with a real prop turning on it, drawn to a texture for a briefing card: a camera, a couple of
    /// lights and a turntable. The evidence stage goes through every prop, so a new player sees what they're looking for.
    /// </summary>
    internal sealed class BriefingStage
    {
        private const float SwapSeconds = 2.2f;
        private GameObject _root;
        private Transform _turntable;
        private readonly List<Transform> _props = new List<Transform>();
        private RenderTexture _texture;
        private Camera _camera;
        private BriefingArt _art;
        private int _built, _showing = -1;
        private float _nextSwap;

        public Texture Texture => _texture;

        /// <summary>A stage for this art, or null when it's drawn as an icon instead. No graphics device (a server, a batch run) means no stage.</summary>
        public static BriefingStage Create(BriefingArt art, int index)
        {
            if (art == BriefingArt.Gate || art == BriefingArt.Eye) return null;
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return null;
            var stage = new BriefingStage { _art = art };
            stage.Set(index);
            return stage;
        }

        private void Set(int index)
        {
            _root = new GameObject("Briefing stage " + index);
            _root.transform.position = new Vector3(4000f + index * 60f, 1500f, 4000f);
            _turntable = new GameObject("Turntable").transform;
            _turntable.SetParent(_root.transform, false);
            _texture = new RenderTexture(320, 320, 16, RenderTextureFormat.ARGB32) { name = "Briefing stage", antiAliasing = 2 };
            var go = new GameObject("Briefing camera");
            go.transform.SetParent(_root.transform, false);
            _camera = go.AddComponent<Camera>();
            _camera.clearFlags = CameraClearFlags.SolidColor; _camera.backgroundColor = new Color(.06f, .06f, .08f, 1f);
            _camera.fieldOfView = 26f; _camera.nearClipPlane = .1f; _camera.farClipPlane = 30f;
            _camera.allowHDR = false; _camera.allowMSAA = true; _camera.depth = -50f;
            _camera.targetTexture = _texture;
            var data = _camera.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = false; data.renderShadows = false;
            AddLight(new Vector3(2.2f, 3.2f, 3.4f), 34f, new Color(1f, .95f, .86f));
            AddLight(new Vector3(-3f, 1.6f, 2.2f), 14f, new Color(.72f, .82f, 1f));
            AddLight(new Vector3(0f, 2.6f, -3.2f), 12f, new Color(1f, .8f, .55f));
            Fill();
        }

        private void AddLight(Vector3 at, float intensity, Color color)
        {
            var light = new GameObject("Briefing light").AddComponent<Light>();
            light.transform.SetParent(_root.transform, false); light.transform.localPosition = at;
            light.type = LightType.Point; light.range = 12f; light.intensity = intensity; light.color = color; light.shadows = LightShadows.None;
        }

        // Props come one a frame as the card comes up; building them here means the match doesn't build them on the way out.
        private void Fill()
        {
            switch (_art)
            {
                case BriefingArt.Starlink: Add(ReceiptWorldPresenter.BuildStarlink(_turntable)); break;
                case BriefingArt.Weapons:
                    Add(Scaled(WeaponModelFactory.Axe(_turntable), 3.2f));
                    Add(Scaled(WeaponModelFactory.OilGun(_turntable).root, 3.2f));
                    Add(Scaled(WeaponModelFactory.Bottle(_turntable), 3.2f));
                    break;
            }
        }

        private static Transform Scaled(Transform t, float scale) { t.localScale *= scale; return t; }

        private void Add(Transform prop)
        {
            prop.gameObject.SetActive(_props.Count == 0);
            _props.Add(prop);
            if (_props.Count == 1) Show(0);
        }

        public void Turn(float dt)
        {
            if (_root == null) return;
            if (_art == BriefingArt.Evidence && _built < ReceiptRules.ItemNames.Length)
            {
                Add(EvidenceModels.BuildWorld(_built, _turntable));
                _built++;
            }
            _turntable.Rotate(0f, 42f * dt, 0f, Space.Self);
            _nextSwap -= dt;
            if (_nextSwap <= 0f && _props.Count > 1)
            {
                _nextSwap = SwapSeconds;
                Show((_showing + 1) % _props.Count);
            }
        }

        // Frames whatever's on the turntable from its own bounds, so a cart and a server rack both fill the picture.
        private void Show(int index)
        {
            for (int i = 0; i < _props.Count; i++) _props[i].gameObject.SetActive(i == index);
            _showing = index;
            var renderers = _props[index].GetComponentsInChildren<MeshRenderer>();
            if (renderers.Length == 0) return;
            var bounds = new Bounds();
            bool any = false;
            foreach (var r in renderers)
            {
                if (r.GetComponent<TextMesh>() != null) continue;
                if (!any) { bounds = r.bounds; any = true; } else bounds.Encapsulate(r.bounds);
            }
            if (!any) return;
            float reach = bounds.extents.magnitude;
            float distance = reach / Mathf.Sin(_camera.fieldOfView * .5f * Mathf.Deg2Rad) * .86f;
            Vector3 look = bounds.center;
            look.x = _turntable.position.x; look.z = _turntable.position.z;
            _camera.transform.position = look + new Vector3(0f, .28f, 1f).normalized * distance;
            _camera.transform.LookAt(look);
            _camera.farClipPlane = distance + reach + 2f;
        }

        public void Dispose()
        {
            if (_camera != null) _camera.targetTexture = null;
            if (_root != null) Object.Destroy(_root);
            if (_texture != null) { _texture.Release(); Object.Destroy(_texture); }
            _root = null; _texture = null;
        }
    }
}
