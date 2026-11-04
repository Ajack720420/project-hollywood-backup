using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectHollywood.UI
{
    // Local-player HUD for the animation mechanics: the emote wheel (hold J / View), a stamina bar that appears when a
    // dodge spends it, and a small cell for a soda in hand. Reads replicated state; the wheel's choice is sent by the
    // player controller, never decided here.
    public sealed class MechanicsHud : MonoBehaviour
    {
        private NetworkPlayerCharacter _player;
        private RectTransform _wheel, _stamina, _staminaFill;
        private Image _staminaFillImage;
        private Text[] _slots;
        private Image[] _slotBacks;
        private Text _centre, _soda;
        private float _staminaVisibleUntil;
        private static readonly Color Idle = new Color(.04f, .05f, .07f, .82f), Lit = new Color(.91f, .34f, .22f, .95f);

        public static void Attach(NetworkPlayerCharacter player)
        {
            if (player.GetComponentInChildren<MechanicsHud>()) return;
            var go = new GameObject("Mechanics HUD", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            go.transform.SetParent(player.transform, false);
            go.AddComponent<MechanicsHud>().Build(player);
        }

        private void Build(NetworkPlayerCharacter player)
        {
            _player = player;
            var canvas = GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 3;
            var scaler = GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            UiScale.Apply(scaler, new Vector2(1280, 720)); scaler.matchWidthOrHeight = .5f;

            _wheel = UiFactory.CreatePanel(transform, "Emote wheel", new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(-200, -200), new Vector2(200, 200), new Color(0, 0, 0, 0));
            int n = MechanicsRules.Emotes.Length;
            _slots = new Text[n]; _slotBacks = new Image[n];
            for (int i = 0; i < n; i++)
            {
                float a = i * Mathf.PI * 2f / n;
                Vector2 at = new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * 140f;
                var back = UiFactory.CreatePanel(_wheel, "Emote slot " + (i + 1), new Vector2(.5f, .5f), new Vector2(.5f, .5f), at - new Vector2(62, 22), at + new Vector2(62, 22), Idle);
                _slotBacks[i] = back.GetComponent<Image>();
                _slots[i] = UiFactory.CreateText(back, "Label", $"{i + 1}  {MechanicsRules.Emotes[i].label}", 13, TextAnchor.MiddleCenter, HollywoodUiTheme.Paper, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            }
            _centre = UiFactory.CreateText(_wheel, "Emote wheel hint", "", 14, TextAnchor.MiddleCenter, HollywoodUiTheme.Gold, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(-90, -40), new Vector2(90, 40));
            _wheel.gameObject.SetActive(false);

            _stamina = UiFactory.CreatePanel(transform, "Stamina", new Vector2(.42f, .115f), new Vector2(.58f, .13f), Vector2.zero, Vector2.zero, new Color(.04f, .05f, .07f, .75f));
            _staminaFill = UiFactory.CreatePanel(_stamina, "Stamina fill", Vector2.zero, Vector2.one, new Vector2(2, 2), new Vector2(-2, -2), new Color(.97f, .78f, .34f, .95f));
            _staminaFill.pivot = new Vector2(0, .5f);
            _staminaFillImage = _staminaFill.GetComponent<Image>();
            _stamina.gameObject.SetActive(false);

            _soda = UiFactory.CreateText(transform, "Soda in hand", "", 14, TextAnchor.MiddleCenter, HollywoodUiTheme.Paper, new Vector2(.4f, .135f), new Vector2(.6f, .165f), Vector2.zero, Vector2.zero);
            foreach (var graphic in GetComponentsInChildren<Graphic>()) graphic.raycastTarget = false;
        }

        private void Update()
        {
            if (!_player) return;
            bool playing = MatchStateNetwork.Instance != null && (MatchStateNetwork.Instance.Phase.Value == MatchPhase.Playing || MatchStateNetwork.Instance.Phase.Value == MatchPhase.Results);
            bool visible = playing && _player.IsAlive.Value && GameplayHudUI.IsEssentialHudVisible && !PlayerMenuUI.IsOpen;

            bool wheel = visible && _player.EmoteWheelOpen;
            if (_wheel.gameObject.activeSelf != wheel) _wheel.gameObject.SetActive(wheel);
            if (wheel)
            {
                int choice = _player.EmoteWheelChoice;
                for (int i = 0; i < _slots.Length; i++) _slotBacks[i].color = i == choice ? Lit : Idle;
                _centre.text = choice >= 0 ? MechanicsRules.Emotes[choice].label + (TouchControls.Active ? "" : "\nrelease to play") :
                    GameControls.Hint("EMOTES\nright stick to pick", "EMOTES\ntap one (hold and slide works too)", "EMOTES\nmove the mouse or press 1-9");
            }

            // Stamina only matters for dodging, so the bar shows while it is below full and for a moment after.
            float stamina = _player.StaminaPercent.Value / 100f;
            bool canDodge = MechanicsRules.CanRoleDodge(_player.Role.Value, MechanicsTuning.Instance);
            if (stamina < .995f) _staminaVisibleUntil = Time.unscaledTime + 1.2f;
            bool showStamina = visible && canDodge && Time.unscaledTime < _staminaVisibleUntil;
            if (_stamina.gameObject.activeSelf != showStamina) _stamina.gameObject.SetActive(showStamina);
            if (showStamina)
            {
                _staminaFill.anchorMax = new Vector2(Mathf.Clamp01(stamina), 1);
                _staminaFillImage.color = stamina * MechanicsTuning.Instance.staminaMax >= MechanicsTuning.Instance.dodgeStaminaCost
                    ? new Color(.97f, .78f, .34f, .95f) : new Color(.6f, .6f, .6f, .9f);
            }

            bool soda = visible && _player.SodaCount.Value > 0 && _player.Role.Value == PlayerRole.Survivor;
            _soda.text = soda ? $"SODA IN HAND  [{GameControls.Hint("D-pad Left", "SODA", "R")}] DRINK" : string.Empty;
        }
    }
}
