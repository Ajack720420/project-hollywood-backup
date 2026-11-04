using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ProjectHollywood.UI
{
    /// <summary>Owner-only hit confirmation, damage direction, healing and a calming low-HP warning.</summary>
    public sealed class CombatFeedbackHud : MonoBehaviour
    {
        private const string WarningPreference = "ProjectHollywood.LowHealthWarning";
        private NetworkPlayerCharacter _player;
        private Image _edges;
        private Text _marker, _notice, _threat, _warning;
        private Sprite _edgeSprite;
        private Texture2D _edgeTexture;
        private float _markerLife, _markerAge, _noticeAge, _flashAge = 100f, _noticeLife, _threatLife, _sinceDamage = 100f;
        private Vector3 _threatPosition;
        private Color _flashColor;
        private bool _lowHealthWarning;
        private MatchPhase _phase;

        public static void Attach(NetworkPlayerCharacter player)
        {
            var go = new GameObject("CombatFeedbackCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            go.transform.SetParent(player.transform, false);
            go.AddComponent<CombatFeedbackHud>().Configure(player);
        }

        private void Configure(NetworkPlayerCharacter player)
        {
            _player = player;
            _lowHealthWarning = PlayerPrefs.GetInt(WarningPreference, 1) != 0;
            var canvas = GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = -1; // Keep all existing gameplay/menu text above the edge tint.
            var scaler = GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            UiScale.Apply(scaler, new Vector2(1280, 720));
            scaler.matchWidthOrHeight = .5f;

            var edges = UiFactory.CreatePanel(transform, "LowHealthEdges", Vector2.zero, Vector2.one,
                Vector2.zero, Vector2.zero, Color.clear);
            _edges = edges.GetComponent<Image>();
            _edges.raycastTarget = false;
            BakeEdgeSprite();
            _edges.sprite = _edgeSprite;
            _marker = Label("ConfirmedHit", 32, new Vector2(.46f, .44f), new Vector2(.54f, .56f));
            _notice = Label("CombatNotice", 18, new Vector2(.35f, .70f), new Vector2(.75f, .77f));
            _threat = Label("DamageDirection", 30, new Vector2(.5f, .5f), new Vector2(.5f, .5f));
            _threat.rectTransform.sizeDelta = new Vector2(42, 42);
            _threat.text = "▲";
            _warning = Label("LowHealthWarning", 13, new Vector2(.38f, .79f), new Vector2(.72f, .83f));
            _warning.fontSize = 11; _warning.alignment = TextAnchor.MiddleLeft;
            _warning.rectTransform.anchorMin = _warning.rectTransform.anchorMax = Vector2.zero;
            _warning.rectTransform.pivot = Vector2.zero; _warning.rectTransform.sizeDelta = new Vector2(330, 22);
            _warning.gameObject.AddComponent<Outline>().effectColor = new Color(0, 0, 0, .8f);
            ClearTransient();
            _player.CombatFeedbackReceived += OnFeedback;
        }

        private Text Label(string name, int size, Vector2 min, Vector2 max)
        {
            var text = UiFactory.CreateText(transform, name, "", size, TextAnchor.MiddleCenter,
                Color.clear, min, max, Vector2.zero, Vector2.zero);
            text.raycastTarget = false;
            return text;
        }

        private void OnFeedback(CombatFeedback feedback)
        {
            switch (feedback.Kind)
            {
                case CombatFeedbackKind.Hit:
                case CombatFeedbackKind.Elimination:
                case CombatFeedbackKind.Stun:
                    bool eliminated = feedback.Kind == CombatFeedbackKind.Elimination;
                    bool stun = feedback.Kind == CombatFeedbackKind.Stun;
                    _markerLife = eliminated ? .65f : .32f;
                    _markerAge = 0;
                    _marker.text = "×";
                    _marker.color = eliminated ? new Color(1, .25f, .2f) : stun ? new Color(1, .8f, .2f) : Color.white;
                    _notice.text = eliminated ? "SURVIVOR ELIMINATED" : stun ? "HUNTER STUNNED" : $"HIT  −{feedback.Amount} HP";
                    _notice.color = _marker.color;
                    _noticeLife = 1.1f;
                    _noticeAge = 0;
                    break;
                case CombatFeedbackKind.Damage:
                    _sinceDamage = 0;
                    _flashAge = 0;
                    _flashColor = new Color(.85f, .04f, .03f);
                    _threatPosition = feedback.WorldPosition;
                    _threatLife = 1.5f;
                    break;
                case CombatFeedbackKind.Dodged:
                    // The guest went through the swing; the swinger is told it was dodged, not missed.
                    bool swinger = _player.Role.Value == PlayerRole.Hunter;
                    _notice.text = swinger ? "DODGED" : "DODGED!";
                    _notice.color = swinger ? new Color(.82f, .82f, .86f) : new Color(.45f, 1f, .95f);
                    _noticeLife = swinger ? .8f : 1.1f;
                    _noticeAge = 0;
                    if (!swinger) { _threatPosition = feedback.WorldPosition; _threatLife = .9f; }
                    break;
                case CombatFeedbackKind.NearMiss:
                    _notice.text = "CLOSE CALL!";
                    _notice.color = new Color(1f, .93f, .55f);
                    _noticeLife = 1.2f;
                    _noticeAge = 0;
                    _threatPosition = feedback.WorldPosition;
                    _threatLife = 1.2f;
                    break;
                case CombatFeedbackKind.Heal:
                    _notice.text = $"HEALED  +{feedback.Amount} HP";
                    _notice.color = new Color(.35f, 1, .55f);
                    _noticeLife = 1.3f;
                    _noticeAge = 0;
                    _flashAge = 0;
                    _flashColor = new Color(.2f, .9f, .4f);
                    break;
            }
        }

        private void LateUpdate()
        {
            if (_player == null || !_player.IsSpawned || !_player.IsOwner) return;
            _lowHealthWarning = PlayerPrefs.GetInt(WarningPreference, 1) != 0;
            var match = MatchStateNetwork.Instance;
            var phase = match != null && match.IsSpawned ? match.Phase.Value : MatchPhase.WaitingForPlayers;
            if (_phase != phase) { ClearTransient(); _phase = phase; }
            if (Keyboard.current != null && Keyboard.current.f8Key.wasPressedThisFrame)
            {
                _lowHealthWarning = !_lowHealthWarning;
                PlayerPrefs.SetInt(WarningPreference, _lowHealthWarning ? 1 : 0);
                PlayerPrefs.Save();
                _notice.text = "LOW HEALTH WARNING: " + (_lowHealthWarning ? "ON" : "OFF");
                _notice.color = Color.white;
                _noticeLife = 1.5f;
                _noticeAge = 0;
            }

            float dt = Time.unscaledDeltaTime;
            _sinceDamage += dt;
            _markerLife = Mathf.Max(0, _markerLife - dt);
            _markerAge += dt;
            _noticeAge += dt;
            _flashAge += dt;
            _noticeLife = Mathf.Max(0, _noticeLife - dt);
            _threatLife = Mathf.Max(0, _threatLife - dt);
            if (!GameplayHudUI.IsEssentialHudVisible || PlayerMenuUI.IsOpen)
            {
                _markerLife = _noticeLife = _threatLife = 0;
                Fade(_marker, 0);
                Fade(_notice, 0);
                Fade(_threat, 0);
                _warning.text = "";
                _edges.color = Color.clear;
                return;
            }
            Fade(_marker, Mathf.Clamp01(_markerLife * 5));
            _marker.rectTransform.localScale = Vector3.one * CombatFeedbackRules.MarkerPunch(_markerAge);
            _notice.rectTransform.localScale = Vector3.one * CombatFeedbackRules.Punch(_noticeAge, .18f, .16f);
            Fade(_notice, Mathf.Clamp01(_noticeLife * 4));
            Fade(_threat, Mathf.Clamp01(_threatLife / 1.5f));
            if (_threatLife > 0)
            {
                var cam = Camera.main;
                float bearing = CombatFeedbackRules.ThreatBearing(cam != null ? cam.transform.forward : _player.transform.forward,
                    _player.transform.forward, _threatPosition - _player.transform.position);
                float angle = bearing * Mathf.Deg2Rad;
                _threat.rectTransform.anchoredPosition = new Vector2(Mathf.Sin(angle), Mathf.Cos(angle)) * 150;
                _threat.rectTransform.localRotation = Quaternion.Euler(0, 0, -bearing);
            }

            int maxHp = GameConfig.Instance.survivorMaxHealth;
            bool survivor = phase == MatchPhase.Playing && _player.IsAlive.Value && _player.Role.Value == PlayerRole.Survivor;
            float alpha = survivor && _lowHealthWarning
                ? CombatFeedbackRules.LowHealthAlpha(_player.Health.Value, maxHp, _sinceDamage, Time.unscaledTime) : 0;
            float flash = CombatFeedbackRules.FlashAlpha(_flashAge, _flashColor.g > .5f ? .28f : .42f, .45f);
            _edges.color = flash > alpha ? new Color(_flashColor.r, _flashColor.g, _flashColor.b, flash)
                : new Color(.75f, .025f, .025f, alpha);
            string healKey=GameControls.Hint("↓","MEDKIT","H");
            _warning.rectTransform.anchoredPosition = new Vector2(Mathf.Clamp(((RectTransform)transform).rect.width * .02f, 18, 30), 122);
            _warning.text = survivor && _player.Health.Value < maxHp * CombatFeedbackRules.LowHealthThreshold
                ? _player.MedkitCount.Value > 0 ? $"LOW HEALTH  ·  [{healKey}] HEAL" : "LOW HEALTH  ·  FIND A MEDKIT" : "";
            _warning.color = new Color(1, .6f, .55f);
        }

        private static void Fade(Text text, float alpha)
        {
            var color = text.color; color.a = alpha; text.color = color;
        }

        private void ClearTransient()
        {
            _markerLife = _noticeLife = _threatLife = 0;
            _sinceDamage = 100;
            _flashAge = 100;
            Fade(_marker, 0); Fade(_notice, 0);
            _threat.color = new Color(1, .25f, .12f, 0);
            _warning.text = "";
            _edges.color = Color.clear;
        }

        private void BakeEdgeSprite()
        {
            const int size = 64;
            _edgeTexture = new Texture2D(size, size, TextureFormat.RGBA32, false)
                { name = "CombatWarningEdges", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++) for (int x = 0; x < size; x++)
            {
                float distance = new Vector2(x / (size - 1f) * 2 - 1, y / (size - 1f) * 2 - 1).magnitude;
                float alpha = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.6f, 1.3f, distance));
                pixels[y * size + x] = new Color(1, 1, 1, alpha);
            }
            _edgeTexture.SetPixels(pixels); _edgeTexture.Apply(false, true);
            _edgeSprite = Sprite.Create(_edgeTexture, new Rect(0, 0, size, size), new Vector2(.5f, .5f));
        }

        private void OnDestroy()
        {
            if (_player != null) _player.CombatFeedbackReceived -= OnFeedback;
            if (_edgeSprite != null) Destroy(_edgeSprite);
            if (_edgeTexture != null) Destroy(_edgeTexture);
        }
    }
}
