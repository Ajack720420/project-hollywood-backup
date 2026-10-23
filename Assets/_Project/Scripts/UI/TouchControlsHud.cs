using System.Collections.Generic;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ProjectHollywood.UI
{
    /// <summary>
    /// On-screen controls for phones and tablets (and the editor's Device Simulator), laid out for landscape: a floating move
    /// stick on the left, drag-to-look on the right, the core buttons above the HUD's ability tray (whose cells are the role
    /// abilities; see GameplayHudUI.AbilityCell), and pause, hold-to-talk and the emote wheel in the top-right corner. Hidden while a gamepad
    /// is in use, so a pad on a tablet plays exactly as it does on desktop.
    /// </summary>
    public sealed class TouchControlsHud : MonoBehaviour
    {
        // Canvas units on the 1280x720 reference every HUD here uses. The ability tray ends 78 units up and the top cards
        // reach about 84 down, so the drag zones stop short of both.
        private const float TrayClearance = 92f, TopClearance = 84f, StickRadius = 64f, HintSeconds = 9f, NoticeSeconds = 4f;

        /// <summary>How far in from the right edge the thumb cluster reaches, in canvas units, at the current button size.</summary>
        public static float ClusterReach => 440f * TouchControls.ButtonScale;
        /// <summary>How far in from the right edge the top row (pause, talk, emote) reaches; the objective card sits beyond it.</summary>
        public static float TopRowReach => 218f * TouchControls.ButtonScale;
        private static readonly Vector2 BottomRight = new Vector2(1f, 0f), TopRight = new Vector2(1f, 1f);
        private static readonly Color Ink = new Color(.025f, .032f, .039f, .62f);
        // On (pink running, light on, something to use) and spent (no decoys left, pink not open yet).
        private static readonly Color Lit = new Color(.42f, .27f, .05f, .82f), Spent = new Color(.025f, .032f, .039f, .30f);

        private NetworkPlayerCharacter _player;
        private RectTransform _safeArea, _cluster, _top;
        private GameObject _zones, _core, _talk;
        private CanvasGroup _hints, _notice;
        private Text _noticeText;
        private float _hintUntil, _noticeUntil;
        private bool _wasPlaying;
        private readonly Dictionary<TouchButton, GameObject> _context = new Dictionary<TouchButton, GameObject>();
        private readonly List<TouchButton> _shown = new List<TouchButton>();
        private readonly Dictionary<TouchButton, ButtonView> _views = new Dictionary<TouchButton, ButtonView>();

        private sealed class ButtonView
        {
            public Image image;
            public Text text;
            public ITouchPressable press;
            public int detailSize;
            public string label, detail;
        }

        public static void Attach(NetworkPlayerCharacter player)
        {
            if (!TouchControls.Enabled || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            if (player.GetComponentInChildren<TouchControlsHud>()) return;
            var go = new GameObject("Touch controls", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            go.transform.SetParent(player.transform, false);
            go.AddComponent<TouchControlsHud>().Build(player);
        }

        private void Build(NetworkPlayerCharacter player)
        {
            _player = player;
            // Above the HUD canvases (0-10), below the pause menu (100) and loading screen.
            var canvas = GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 20;
            var scaler = GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            UiScale.Apply(scaler, new Vector2(1280, 720)); scaler.matchWidthOrHeight = .5f;
            _safeArea = Group(transform, "Safe area");
            _safeArea.gameObject.AddComponent<SafeAreaFitter>();

            _zones = Group(_safeArea, "Drag zones").gameObject;
            var move = Zone(_zones.transform, "Move stick", Vector2.zero, new Vector2(.32f, 1f), Vector2.zero, new Vector2(0f, -TopClearance));
            move.gameObject.AddComponent<TouchStickZone>().Build(StickRadius);
            var look = Zone(_zones.transform, "Look", new Vector2(.32f, 0f), Vector2.one, new Vector2(0f, TrayClearance), new Vector2(0f, -TopClearance));
            look.gameObject.AddComponent<TouchLookZone>();

            // A phone player's first few matches say which side does what; the words fade after a few seconds.
            var hints = Group(_safeArea, "First-match hints");
            _hints = hints.gameObject.AddComponent<CanvasGroup>();
            _hints.blocksRaycasts = false; _hints.interactable = false; _hints.alpha = 0f;
            Hint(hints, "MOVE\n<size=14>push to the edge to sprint</size>", new Vector2(.02f, .30f), new Vector2(.30f, .62f));
            Hint(hints, "LOOK  ·  drag here\n<size=14>tap the round timer for the roster, the bar at the bottom for abilities</size>",
                new Vector2(.34f, .52f), new Vector2(.78f, .78f));

            // The buttons grow and shrink with the Touch buttons setting, about the corner (or edge) they hang from.
            _cluster = Group(_safeArea, "Thumb cluster", BottomRight);
            _top = Group(_safeArea, "Top buttons", TopRight);
            _core = Group(_cluster, "Core buttons", BottomRight).gameObject;
            Button(_core.transform, TouchButton.Attack, "ATTACK", BottomRight, new Vector2(-132f, 210f), 124f);
            Button(_core.transform, TouchButton.Jump, "JUMP", BottomRight, new Vector2(-262f, 140f), 88f);
            Button(_core.transform, TouchButton.Crouch, "CROUCH", BottomRight, new Vector2(-276f, 252f), 76f);
            Button(_core.transform, TouchButton.Interact, "USE", BottomRight, new Vector2(-132f, 338f), 84f);

            // Shown by role and by what the player can do right now (TouchControlRules.ContextButtons). A role's buttons
            // never meet the other role's, so pink and decoy, and Diddy's light and a guest's soda, share spots.
            _context[TouchButton.Boost] = Button(_cluster, TouchButton.Boost, "PINK", BottomRight, new Vector2(-392f, 150f), 72f);
            _context[TouchButton.Decoy] = Button(_cluster, TouchButton.Decoy, "DECOY", BottomRight, new Vector2(-392f, 150f), 72f);
            _context[TouchButton.Flashlight] = Button(_cluster, TouchButton.Flashlight, "LIGHT", BottomRight, new Vector2(-396f, 252f), 64f);
            _context[TouchButton.Drink] = Button(_cluster, TouchButton.Drink, "SODA", BottomRight, new Vector2(-396f, 252f), 64f);
            _context[TouchButton.OilBottle] = Button(_cluster, TouchButton.OilBottle, "BOTTLE", BottomRight, new Vector2(-392f, 346f), 64f);
            _context[TouchButton.Dodge] = Button(_cluster, TouchButton.Dodge, "DODGE", BottomRight, new Vector2(-262f, 352f), 64f);
            // Down the right edge beside USE: anything higher meets the top bar on a wide phone.
            _context[TouchButton.Reveal] = Button(_cluster, TouchButton.Reveal, "REVEAL", BottomRight, new Vector2(-44f, 336f), 60f);
            _context[TouchButton.Spectate] = Button(_cluster, TouchButton.Spectate, "NEXT", BottomRight, new Vector2(-132f, 210f), 124f);
            // Press EMOTE, slide the same finger toward one, let go to play it.
            _context[TouchButton.Emote] = Button(_top, TouchButton.Emote, "EMOTE", TopRight, new Vector2(-182f, -42f), 52f, wheel: true);

            // The top-right corner, where pause usually is on a phone; the receipt objective card moves over (LayoutCompactHud).
            Button(_top, TouchButton.Pause, "PAUSE", TopRight, new Vector2(-58f, -42f), 52f);
            _talk = Button(_top, TouchButton.Talk, "TALK", TopRight, new Vector2(-120f, -42f), 52f, hold: true);

            // Controller connected / disconnected, under the top cards. Outside the safe area root, which hides while a
            // controller is in use.
            var notices = Group(transform, "Controller notices");
            notices.gameObject.AddComponent<SafeAreaFitter>();
            _notice = notices.gameObject.AddComponent<CanvasGroup>();
            _notice.blocksRaycasts = false; _notice.interactable = false; _notice.alpha = 0f;
            _noticeText = Hint(notices, "", new Vector2(.28f, .66f), new Vector2(.72f, .80f));
        }

        // A controller joining or leaving. One dropping out while it was in use mid-match opens the pause menu (which
        // also stops a solo match), so the player isn't left standing in the open; the touch controls are back at once.
        private void OnDeviceChange(InputDevice device, InputDeviceChange change)
        {
            if (!(device is Gamepad) || _player == null) return;
            if (change == InputDeviceChange.Added || change == InputDeviceChange.Reconnected)
                Notice("CONTROLLER CONNECTED\n<size=14>the touch controls hide while you play with it</size>");
            else if (change == InputDeviceChange.Removed || change == InputDeviceChange.Disconnected)
            {
                bool another = false;
                foreach (var pad in Gamepad.all) if (pad != device && pad.added) another = true;
                if (another) return;
                bool wasPlaying = GameControls.UsingController;
                GameControls.ResetDevice();
                Notice("CONTROLLER DISCONNECTED\n<size=14>the touch controls are back</size>");
                if (wasPlaying && InPlay() && !PlayerMenuUI.IsOpen && PlayerMenuUI.Instance != null) PlayerMenuUI.Instance.OpenPause();
            }
        }

        // Alive and playing a round: the lobby, the countdown, the results or watching after being caught don't need the pause.
        private bool InPlay()
        {
            var match = MatchStateNetwork.Instance;
            return _player.IsSpawned && _player.IsAlive.Value && match != null && match.IsSpawned && match.Phase.Value == MatchPhase.Playing &&
                (_player.Role.Value == PlayerRole.Hunter || _player.Role.Value == PlayerRole.Survivor);
        }

        private void Notice(string text)
        {
            _noticeText.text = text;
            _noticeUntil = Time.unscaledTime + NoticeSeconds;
        }

        private void Update()
        {
            // The last second fades out.
            float noticeAlpha = Mathf.Clamp01(_noticeUntil - Time.unscaledTime);
            if (_notice.alpha != noticeAlpha) _notice.alpha = noticeAlpha;
            var match = MatchStateNetwork.Instance;
            bool matchPlaying = _player != null && _player.IsSpawned && match != null && match.IsSpawned && match.Phase.Value == MatchPhase.Playing;
            // The first-match hints belong to a match's start: one that began on a controller doesn't show them later.
            bool matchStarted = matchPlaying && !_wasPlaying;
            _wasPlaying = matchPlaying;
            bool shown = _player != null && _player.IsSpawned && TouchControls.Active && !PlayerMenuUI.IsOpen;
            bool playing = shown && matchPlaying;
            var role = _player != null ? _player.Role.Value : PlayerRole.None;
            bool alive = playing && _player.IsAlive.Value && (role == PlayerRole.Hunter || role == PlayerRole.Survivor);
            _safeArea.gameObject.SetActive(shown);
            if (!shown) return;
            if (playing && matchStarted && TouchControls.TakeFirstMatchHint()) _hintUntil = Time.unscaledTime + HintSeconds;
            float hintAlpha = playing ? Mathf.Clamp01(_hintUntil - Time.unscaledTime) : 0f;
            if (_hints.alpha != hintAlpha) _hints.alpha = hintAlpha;
            float scale = TouchControls.ButtonScale;
            if (_cluster.localScale.x != scale) _cluster.localScale = _top.localScale = new Vector3(scale, scale, 1f);
            _zones.SetActive(playing);
            _core.SetActive(alive);
            TouchControlRules.ContextButtons(role, alive, MechanicsRules.CanRoleDodge(role, MechanicsTuning.Instance),
                _player.SodaCount.Value > 0, _player.BabyOilCount.Value > 0, _shown);
            foreach (var entry in _context) entry.Value.SetActive(playing && _shown.Contains(entry.Key));
            var voice = VoiceChatDirector.Instance != null ? VoiceChatDirector.Instance.Voice : null;
            _talk.SetActive(voice != null && voice.IsConnected && voice.DesiredEnabled && voice.PushToTalk);
            ShowButtonStates(match, role);
        }

        // Each visible button's label, count and colour from what the player has right now (TouchControlRules.Look).
        private void ShowButtonStates(MatchStateNetwork match, PlayerRole role)
        {
            var tuning = MechanicsTuning.Instance;
            var state = new TouchPlayerState
            {
                role = role,
                hunterEquipment = _player.ActiveHunterEquipment.Value,
                survivorWeapon = _player.EquippedSurvivorWeapon.Value,
                holdingSpatula = _player.HoldingSpatula,
                hasMeleeWeapon = _player.HasMeleeWeapon,
                traitor = _player.IsTraitor.Value,
                canInteract = TouchControlRules.PromptOffersUse(_player.CurrentInteractionPrompt),
                flashlightOn = _player.IsFlashlightOn.Value,
                revealActive = _player.IsSeeActive.Value,
                pinkActive = _player.PinkRemaining.Value > 0f,
                pinkUsed = _player.PinkUsed.Value,
                pastHalfway = match != null && match.PastHalfway,
                staminaForDodge = _player.StaminaPercent.Value / 100f * tuning.staminaMax >= tuning.dodgeStaminaCost,
                decoys = _player.Decoys.Value,
                oilBottles = _player.BabyOilCount.Value,
                sodas = _player.SodaCount.Value,
            };
            foreach (var entry in _views)
            {
                var view = entry.Value;
                if (!view.image.gameObject.activeInHierarchy) continue;
                var look = TouchControlRules.Look(entry.Key, state);
                // The look's strings are constants or cached, so an unchanged label costs no new text.
                if (!ReferenceEquals(look.Label, view.label) || !ReferenceEquals(look.Detail, view.detail))
                {
                    view.label = look.Label; view.detail = look.Detail;
                    view.text.text = look.Detail.Length == 0 ? look.Label
                        : $"{look.Label}\n<size={view.detailSize}>{look.Detail}</size>";
                }
                if (!view.press.IsDown) view.image.color = look.Lit ? Lit : look.Usable ? Ink : Spent;
                view.text.color = look.Usable ? HollywoodUiTheme.Paper : HollywoodUiTheme.Muted;
            }
        }

        // While in a session the screen stays on: someone spectating, waiting in the lobby or playing on a gamepad doesn't
        // touch it, and a phone that dims or locks mid-match drops out of it.
        private void OnEnable()
        {
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
            InputSystem.onDeviceChange += OnDeviceChange;
        }

        private void OnDisable()
        {
            InputSystem.onDeviceChange -= OnDeviceChange;
            Screen.sleepTimeout = SleepTimeout.SystemSetting;
            TouchControls.Reset();
        }

        private static Text Hint(Transform parent, string text, Vector2 anchorMin, Vector2 anchorMax)
        {
            var label = UiFactory.CreateText(parent, "Hint", text, 24, TextAnchor.MiddleCenter, new Color(.94f, .92f, .87f, .82f),
                anchorMin, anchorMax, Vector2.zero, Vector2.zero);
            HollywoodUiTheme.ApplyDisplayFont(label, true);
            label.raycastTarget = false;
            label.supportRichText = true;
            label.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(2f, -2f);
            return label;
        }

        // A full-size layer; its pivot is the point it scales about.
        private static RectTransform Group(Transform parent, string name, Vector2? pivot = null)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
            rect.pivot = pivot ?? new Vector2(.5f, .5f);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            return rect;
        }

        // An invisible area that takes touches (a clear Image still receives raycasts).
        private static RectTransform Zone(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
        {
            var zone = new GameObject(name, typeof(RectTransform), typeof(Image));
            zone.GetComponent<Image>().color = Color.clear;
            var rect = zone.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = anchorMin; rect.anchorMax = anchorMax;
            rect.offsetMin = offsetMin; rect.offsetMax = offsetMax;
            return rect;
        }

        private GameObject Button(Transform parent, TouchButton button, string label, Vector2 anchor, Vector2 centre, float size,
            bool hold = false, bool wheel = false)
        {
            var image = new GameObject(label + " button", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            image.transform.SetParent(parent, false);
            image.sprite = HudSprites.Disc; image.color = Ink;
            var rect = image.rectTransform;
            rect.anchorMin = rect.anchorMax = anchor;
            rect.anchoredPosition = centre; rect.sizeDelta = new Vector2(size, size);
            bool big = size >= 100f;
            var text = UiFactory.CreateText(rect, "Label", label, big ? 20 : 14, TextAnchor.MiddleCenter, HollywoodUiTheme.Paper,
                Vector2.zero, Vector2.one, new Vector2(4f, 2f), new Vector2(-4f, -2f));
            HollywoodUiTheme.ApplyDisplayFont(text, true);
            text.raycastTarget = false;
            text.supportRichText = true;
            ITouchPressable press = wheel ? image.gameObject.AddComponent<TouchWheelButton>()
                : TouchPressButton.Attach(image.gameObject, button, hold, tint: true);
            _views[button] = new ButtonView { image = image, text = text, press = press, detailSize = big ? 13 : 10 };
            return image.gameObject;
        }
    }

    /// <summary>A tap on a HUD graphic runs an action on touch screens (the round timer shows the roster).</summary>
    public sealed class TouchTap : MonoBehaviour, IPointerClickHandler
    {
        private System.Action _action;

        public static void Attach(GameObject target, System.Action action)
        {
            var tap = target.AddComponent<TouchTap>();
            tap._action = action;
            if (target.TryGetComponent<Graphic>(out var graphic)) graphic.raycastTarget = true;
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (TouchControls.Active) _action?.Invoke();
        }
    }

    /// <summary>An on-screen button that is held down right now (TouchControlsHud leaves its colour alone while it is).</summary>
    public interface ITouchPressable
    {
        bool IsDown { get; }
    }

    /// <summary>
    /// Makes a graphic an on-screen button: a press is latched for GameControls to read, or, for hold-to-talk, held while
    /// the finger is down. The HUD's ability tray cells use it too.
    /// </summary>
    public sealed class TouchPressButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler, ITouchPressable
    {
        private static readonly Color Pressed = new Color(HollywoodUiTheme.Gold.r, HollywoodUiTheme.Gold.g, HollywoodUiTheme.Gold.b, .78f);
        private TouchButton _button;
        private bool _hold, _down;
        private Graphic _tint;
        private Color _normal;

        public bool IsDown => _down;

        /// <param name="tint">Light up while pressed; off for graphics whose colour something else keeps setting.</param>
        public static TouchPressButton Attach(GameObject target, TouchButton button, bool hold = false, bool tint = false)
        {
            var press = target.AddComponent<TouchPressButton>();
            press._button = button; press._hold = hold;
            if (target.TryGetComponent<Graphic>(out var graphic))
            {
                graphic.raycastTarget = true;
                if (tint) press._tint = graphic;
            }
            return press;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (!TouchControls.Active || _button == TouchButton.None) return;
            _down = true;
            if (_hold) TouchControls.SetHeld(_button, true); else TouchControls.Press(_button);
            // The colour it had a moment ago (the HUD changes it with the button's state) comes back on release.
            if (_tint != null) { _normal = _tint.color; _tint.color = Pressed; }
        }

        public void OnPointerUp(PointerEventData eventData) => Release();
        public void OnPointerExit(PointerEventData eventData) => Release();
        private void OnDisable() => Release();

        private void Release()
        {
            if (!_down) return;
            _down = false;
            if (_hold) TouchControls.SetHeld(_button, false);
            if (_tint != null) _tint.color = _normal;
        }
    }

    /// <summary>
    /// The EMOTE button: held, it opens the emote wheel; the same finger sliding away from it picks one (the wheel reads the
    /// slide through TouchControls.ConsumeWheelDrag); letting go plays it. Sliding off the button is the point, so only
    /// letting go ends the hold.
    /// </summary>
    public sealed class TouchWheelButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IInitializePotentialDragHandler, IDragHandler,
        ITouchPressable
    {
        private Graphic _tint;
        private Color _normal;
        private bool _down;

        public bool IsDown => _down;

        private void Awake()
        {
            if (TryGetComponent(out _tint)) _tint.raycastTarget = true;
        }

        public void OnInitializePotentialDrag(PointerEventData eventData) => eventData.useDragThreshold = false;

        public void OnPointerDown(PointerEventData eventData)
        {
            if (!TouchControls.Active) return;
            _down = true;
            TouchControls.SetHeld(TouchButton.Emote, true);
            if (_tint != null) { _normal = _tint.color; _tint.color = new Color(HollywoodUiTheme.Gold.r, HollywoodUiTheme.Gold.g, HollywoodUiTheme.Gold.b, .78f); }
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (_down) TouchControls.AddWheelDrag(eventData.delta);
        }

        public void OnPointerUp(PointerEventData eventData) => Release();
        private void OnDisable() => Release();

        private void Release()
        {
            if (!_down) return;
            _down = false;
            TouchControls.SetHeld(TouchButton.Emote, false);
            if (_tint != null) _tint.color = _normal;
        }
    }

    /// <summary>The move stick: it appears where the thumb lands and follows it, up to its radius; pushed to the rim, it sprints.</summary>
    public sealed class TouchStickZone : MonoBehaviour, IInitializePotentialDragHandler, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        private const int NoPointer = int.MinValue;
        // Where the stick rests, from the zone's bottom-left corner, so a thumb knows where to go.
        private static readonly Vector2 Rest = new Vector2(150f, 200f);
        private RectTransform _zone, _base, _knob;
        private Canvas _canvas;
        private Image _baseImage, _knobImage;
        private float _radius;
        private int _pointer = NoPointer;
        private Vector2 _origin;

        public void Build(float radius)
        {
            _radius = radius;
            _zone = (RectTransform)transform;
            _canvas = GetComponentInParent<Canvas>();
            _base = Disc("Stick base", radius * 2f, out _baseImage);
            _knob = Disc("Stick knob", radius * .9f, out _knobImage);
            _knob.SetParent(_base, false);
            ShowAtRest();
        }

        private RectTransform Disc(string name, float size, out Image image)
        {
            image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            image.sprite = HudSprites.Disc; image.raycastTarget = false;
            var rect = image.rectTransform;
            rect.SetParent(_zone, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
            rect.sizeDelta = new Vector2(size, size);
            return rect;
        }

        private float Scale => _canvas != null && _canvas.scaleFactor > 0f ? _canvas.scaleFactor : 1f;

        public void OnInitializePotentialDrag(PointerEventData eventData) => eventData.useDragThreshold = false;

        public void OnPointerDown(PointerEventData eventData)
        {
            if (_pointer != NoPointer || !TouchControls.Active) return;
            _pointer = eventData.pointerId;
            _origin = eventData.position;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(_zone, eventData.position, null, out var local))
                _base.anchoredPosition = local - _zone.rect.center;
            _knob.anchoredPosition = Vector2.zero;
            _baseImage.color = new Color(1f, 1f, 1f, .32f); _knobImage.color = new Color(1f, 1f, 1f, .7f);
            TouchControls.SetStick(Vector2.zero, _radius * Scale);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (eventData.pointerId != _pointer) return;
            var offset = eventData.position - _origin;
            TouchControls.SetStick(offset, _radius * Scale);
            _knob.anchoredPosition = Vector2.ClampMagnitude(offset / Scale, _radius);
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (eventData.pointerId == _pointer) Release();
        }

        private void OnDisable() => Release();

        // The zone only gets its real size once the canvas lays it out (and again on rotation or resize).
        private void OnRectTransformDimensionsChange()
        {
            if (_pointer == NoPointer) ShowAtRest();
        }

        private void Release()
        {
            if (_pointer == NoPointer) return;
            _pointer = NoPointer;
            TouchControls.ReleaseStick();
            ShowAtRest();
        }

        private void ShowAtRest()
        {
            if (_base == null) return;
            var rect = _zone.rect;
            _base.anchoredPosition = new Vector2(rect.xMin + Rest.x, rect.yMin + Rest.y) - rect.center;
            _knob.anchoredPosition = Vector2.zero;
            _baseImage.color = new Color(1f, 1f, 1f, .14f); _knobImage.color = new Color(1f, 1f, 1f, .3f);
        }
    }

    /// <summary>Drag anywhere on the right of the screen to look; every finger's drag turns the camera.</summary>
    public sealed class TouchLookZone : MonoBehaviour, IInitializePotentialDragHandler, IDragHandler
    {
        public void OnInitializePotentialDrag(PointerEventData eventData) => eventData.useDragThreshold = false;

        public void OnDrag(PointerEventData eventData)
        {
            if (TouchControls.Active) TouchControls.AddLook(eventData.delta);
        }
    }
}
