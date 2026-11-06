using ProjectHollywood.Audio;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectHollywood.UI
{
    /// <summary>
    /// The controller's weapon wheel on screen (NetworkPlayerCharacter.WeaponWheel has the logic): a ring of slots with their
    /// icons and what's left of each, the lit slot's name and what it does in the middle. Also a line above the ability tray
    /// that teaches the wheel and the lock-on until the player has used them. Presentation only.
    /// </summary>
    public sealed class WeaponWheelHud : MonoBehaviour
    {
        private const float Size = 540f;
        private static readonly Color Ink = new Color(.045f, .043f, .055f, .9f), InkDim = new Color(.03f, .03f, .036f, .78f);
        private static readonly Color Coral = new Color(.96f, .43f, .28f), Teal = new Color(.4f, .79f, .84f);

        private sealed class SlotView
        {
            public WeaponSlot slot;
            public HudWedge wedge, rim;
            public HudStrokes icon;
            public Text name, status;
        }

        private NetworkPlayerCharacter _player;
        private Canvas _canvas;
        private GameObject _wheel;
        private RectTransform _ring;
        private CanvasGroup _group;
        private Text _centreName, _centreLine, _centreStatus, _hint;
        private SlotView[] _views;
        private bool _viewsForDiddy;
        private int _lit = -2;
        private float _openedAt, _nextStatusAt;
        private string _hintShown;

        /// <summary>For tests: the wheel is on screen, and what its middle says.</summary>
        public bool Showing => _wheel != null && _wheel.activeSelf;
        public string CentreName => _centreName != null ? _centreName.text : "";
        public string Hint => _hint != null && _hint.gameObject.activeSelf ? _hint.text : "";

        public static void Attach(NetworkPlayerCharacter player)
        {
            if (player.GetComponentInChildren<WeaponWheelHud>()) return;
            var go = new GameObject("Weapon wheel HUD", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            go.transform.SetParent(player.transform, false);
            go.AddComponent<WeaponWheelHud>().Build(player);
        }

        private void Build(NetworkPlayerCharacter player)
        {
            _player = player;
            _canvas = GetComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay; _canvas.sortingOrder = 6; _canvas.enabled = false;
            var scaler = GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            UiScale.Apply(scaler, new Vector2(1280, 720)); scaler.matchWidthOrHeight = .5f;

            _hint = UiFactory.CreateText(transform, "Weapon wheel hint", "", 14, TextAnchor.MiddleLeft, HudKit.Gold,
                new Vector2(.335f, .145f), new Vector2(.975f, .18f), Vector2.zero, Vector2.zero);
            HudFonts.Use(_hint, false, 14, HudKit.Gold, FontStyle.Bold, 1f);
            _hint.raycastTarget = false; _hint.supportRichText = false;
            _hint.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, .8f);
            _hint.gameObject.SetActive(false);

            _wheel = new GameObject("Weapon wheel", typeof(RectTransform));
            _wheel.transform.SetParent(transform, false);
            var dim = HudKit.Fill(HudKit.Make<HudShape>(_wheel.transform, "Dim"));
            dim.Set(new Color(0f, 0f, 0f, .3f), new Color(0f, 0f, 0f, .3f));
            var wheelRect = (RectTransform)_wheel.transform;
            wheelRect.anchorMin = Vector2.zero; wheelRect.anchorMax = Vector2.one; wheelRect.offsetMin = wheelRect.offsetMax = Vector2.zero;
            _group = _wheel.AddComponent<CanvasGroup>(); _group.blocksRaycasts = false; _group.interactable = false;
            _ring = new GameObject("Ring", typeof(RectTransform)).GetComponent<RectTransform>();
            _ring.SetParent(_wheel.transform, false);
            _ring.anchorMin = _ring.anchorMax = _ring.pivot = new Vector2(.5f, .5f);
            _ring.anchoredPosition = Vector2.zero; _ring.sizeDelta = new Vector2(Size, Size);
            _wheel.SetActive(false);
        }

        private void BuildSlots(bool diddy)
        {
            if (_views != null) foreach (var view in _views) { Destroy(view.wedge.gameObject); }
            for (int i = _ring.childCount - 1; i >= 0; i--) Destroy(_ring.GetChild(i).gameObject);
            var slots = WeaponWheelRules.Slots(diddy);
            _views = new SlotView[slots.Length];
            _viewsForDiddy = diddy;
            float sweep = 360f / slots.Length;
            for (int i = 0; i < slots.Length; i++)
            {
                float angle = WeaponWheelRules.Angle(i, slots.Length);
                var view = new SlotView { slot = slots[i] };
                view.wedge = HudKit.Fill(HudKit.Make<HudWedge>(_ring, "Slot " + WeaponWheelRules.Name(slots[i]))).Shape(angle, sweep - 1.6f, .39f, 1f);
                view.rim = HudKit.Fill(HudKit.Make<HudWedge>(_ring, "Equipped rim")).Shape(angle, sweep - 1.6f, .975f, 1f);
                float a = angle * Mathf.Deg2Rad;
                Vector2 middle = new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * (Size * .5f * .71f);
                view.icon = HudKit.Make<HudStrokes>(_ring, "Icon");
                var iconRect = view.icon.rectTransform;
                iconRect.anchorMin = iconRect.anchorMax = new Vector2(.5f, .5f); iconRect.sizeDelta = new Vector2(46f, 46f);
                iconRect.anchoredPosition = middle + Vector2.up * 19f;
                view.icon.thickness = 2.4f;
                view.icon.Draw(HudIcons.ForSlot(slots[i]));
                view.name = SlotLabel("Name", middle + Vector2.down * 15f, 16, true);
                view.name.text = WeaponWheelRules.Name(slots[i]);
                view.status = SlotLabel("Status", middle + Vector2.down * 34f, 12, false);
                _views[i] = view;
            }
            var disc = HudKit.Fill(HudKit.Make<HudWedge>(_ring, "Centre")).Shape(0f, 360f, 0f, .37f);
            disc.color = new Color(.03f, .03f, .04f, .96f);
            var ring = HudKit.Fill(HudKit.Make<HudWedge>(_ring, "Centre rim")).Shape(0f, 360f, .36f, .37f);
            ring.color = new Color(HudKit.Gold.r, HudKit.Gold.g, HudKit.Gold.b, .7f);
            _centreName = CentreLabel("Lit name", new Vector2(0f, 42f), new Vector2(180f, 44f), 28, true);
            _centreLine = CentreLabel("Lit line", new Vector2(0f, -3f), new Vector2(170f, 58f), 13, false);
            _centreStatus = CentreLabel("Lit status", new Vector2(0f, -46f), new Vector2(170f, 22f), 13, false);
        }

        private Text SlotLabel(string name, Vector2 at, int size, bool display)
        {
            var text = UiFactory.CreateText(_ring, name, "", size, TextAnchor.MiddleCenter, HudKit.Paper, new Vector2(.5f, .5f), new Vector2(.5f, .5f), Vector2.zero, Vector2.zero);
            text.rectTransform.sizeDelta = new Vector2(112f, 22f); text.rectTransform.anchoredPosition = at;
            text.raycastTarget = false; text.supportRichText = false;
            HudFonts.Use(text, display, size, HudKit.Paper, FontStyle.Bold);
            return text;
        }

        private Text CentreLabel(string name, Vector2 at, Vector2 size, int fontSize, bool display)
        {
            var text = SlotLabel(name, at, fontSize, display);
            text.rectTransform.sizeDelta = size;
            text.horizontalOverflow = HorizontalWrapMode.Wrap; text.verticalOverflow = VerticalWrapMode.Truncate;
            return text;
        }

        private void LateUpdate()
        {
            if (_player == null) return;
            var match = MatchStateNetwork.Instance;
            bool inPlay = match != null && match.IsSpawned && match.Phase.Value == MatchPhase.Playing && !match.IsHangout &&
                          _player.IsSpawned && _player.IsAlive.Value && !PlayerMenuUI.IsOpen;
            bool open = inPlay && _player.WheelOpen;
            bool hint = UpdateHint(inPlay && !open);
            if (_wheel.activeSelf != open)
            {
                _wheel.SetActive(open);
                if (open) { _openedAt = Time.unscaledTime; _lit = -2; _nextStatusAt = 0f; }
            }
            if (_canvas.enabled != (open || hint)) _canvas.enabled = open || hint;
            if (!open) return;
            bool diddy = _player.Role.Value == PlayerRole.Hunter;
            if (_views == null || _viewsForDiddy != diddy) BuildSlots(diddy);
            float t = Mathf.Clamp01((Time.unscaledTime - _openedAt) / .1f);
            _group.alpha = t;
            _ring.localScale = Vector3.one * Mathf.Lerp(.88f, 1f, t) * RingFit();
            int lit = _player.WheelIndex;
            if (lit != _lit)
            {
                if (lit >= 0 && _lit != -2) AudioManager.Instance?.Play2D(SoundCue.UiClick);
                _lit = lit; _nextStatusAt = 0f;
            }
            if (Time.unscaledTime >= _nextStatusAt) { _nextStatusAt = Time.unscaledTime + .2f; Refresh(diddy); }
        }

        // The ring is sized for a 720-high layout; a short phone screen shows it a little smaller rather than cut off.
        private float RingFit()
        {
            var canvas = (RectTransform)transform;
            return Mathf.Min(1f, canvas.rect.height * .86f / Size);
        }

        private void Refresh(bool diddy)
        {
            Color accent = diddy ? Coral : Teal;
            var equipped = _player.EquippedWeaponSlot;
            WeaponSlot? shown = _lit >= 0 ? _views[_lit].slot : equipped;
            for (int i = 0; i < _views.Length; i++)
            {
                var view = _views[i];
                string status = _player.WheelStatus(view.slot, out bool usable);
                bool lit = i == _lit;
                view.wedge.color = lit ? (usable ? accent : new Color(.42f, .36f, .33f, .96f)) : usable ? Ink : InkDim;
                view.rim.color = view.slot == equipped ? HudKit.Gold : Color.clear;
                Color text = lit ? new Color(.04f, .04f, .05f) : usable ? HudKit.Paper : new Color(.5f, .48f, .45f);
                view.icon.color = text;
                view.name.color = text;
                view.status.text = status;
                view.status.color = lit ? new Color(.08f, .07f, .07f) : usable ? new Color(.73f, .91f, .78f) : new Color(.78f, .55f, .48f);
            }
            var slot = shown.Value;
            string line = _player.WheelStatus(slot, out bool ready);
            _centreName.text = WeaponWheelRules.Name(slot);
            _centreLine.text = WeaponWheelRules.Line(slot);
            _centreStatus.text = line;
            _centreStatus.color = ready ? new Color(.73f, .91f, .78f) : new Color(.9f, .62f, .5f);
        }

        // Above the ability tray: how to open the wheel and lock on, until they've done each a few times.
        private bool UpdateHint(bool allowed)
        {
            string text = allowed && GameControls.UsingController && GameplayHudUI.IsEssentialHudVisible
                ? ControlHints.Line(_player.Role.Value == PlayerRole.Hunter) : "";
            bool show = !string.IsNullOrEmpty(text);
            if (_hint.gameObject.activeSelf != show) _hint.gameObject.SetActive(show);
            if (show && text != _hintShown) { _hintShown = text; _hint.text = text; }
            return show;
        }
    }

    /// <summary>The controller's teaching prompts: how often the player has opened the wheel, locked on and taken the camera back from an automatic lock, kept between matches.</summary>
    public static class ControlHints
    {
        private const string WheelKey = "ProjectHollywood.WheelUses", LockKey = "ProjectHollywood.LockOnUses", FreeKey = "ProjectHollywood.AutoLockFrees";
        /// <summary>After this many goes the prompts stop.</summary>
        public const int Enough = 3;
        private static int _wheel = -1, _lock = -1, _free = -1;

        public static int WheelUses { get { if (_wheel < 0) _wheel = PlayerPrefs.GetInt(WheelKey, 0); return _wheel; } }
        public static int LockUses { get { if (_lock < 0) _lock = PlayerPrefs.GetInt(LockKey, 0); return _lock; } }
        public static int AutoLockFrees { get { if (_free < 0) _free = PlayerPrefs.GetInt(FreeKey, 0); return _free; } }

        public static void UsedWheel() { if (WheelUses >= Enough) return; _wheel++; PlayerPrefs.SetInt(WheelKey, _wheel); }
        public static void UsedLock() { if (LockUses >= Enough) return; _lock++; PlayerPrefs.SetInt(LockKey, _lock); }
        public static bool TeachLock => LockUses < Enough;
        public static void FreedCamera() { if (AutoLockFrees >= Enough) return; _free++; PlayerPrefs.SetInt(FreeKey, _free); }
        public static bool TeachAutoLock => AutoLockFrees < Enough;
        /// <summary>Over the guest an automatic lock has taken, until the player has got the camera back a few times.</summary>
        public const string AutoLockLine = "AUTO-LOCK  ·  RIGHT STICK: CAMERA BACK";

        public static string Line(bool diddy)
        {
            string wheel = WheelUses < Enough ? $"{GameControls.WheelLabel.ToUpperInvariant()}: WEAPON WHEEL" : "";
            string lockOn = diddy && TeachLock ? $"CLOSE GUESTS AUTO-LOCK  ·  {GameControls.LockOnLabel.ToUpperInvariant()}: LOCK FROM FURTHER" : "";
            return wheel.Length > 0 && lockOn.Length > 0 ? wheel + "   ·   " + lockOn : wheel + lockOn;
        }
    }
}
