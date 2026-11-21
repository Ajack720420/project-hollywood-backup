using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectHollywood.UI
{
    /// <summary>
    /// Local-player electric scooter telemetry bar (shown cleanly at bottom-center ONLY while riding):
    /// displays speed (MPH), color-coded remaining battery charge bar, and quick hop-off / bell hints.
    /// </summary>
    public sealed class ScooterHud : MonoBehaviour
    {
        private NetworkPlayerCharacter _player;
        private RectTransform _panel, _fill;
        private Image _fillImage;
        private Text _header, _hint;
        private Vector3 _lastPos;
        private bool _havePos;
        private float _speedMps;

        private static readonly Color LimeHigh = new Color(0.15f, 0.88f, 0.34f, 0.96f);
        private static readonly Color AmberMid = new Color(0.96f, 0.72f, 0.16f, 0.96f);
        private static readonly Color RedLow = new Color(0.96f, 0.22f, 0.18f, 0.96f);

        public static void Attach(NetworkPlayerCharacter player)
        {
            if (player == null || player.GetComponentInChildren<ScooterHud>() != null) return;
            var go = new GameObject("Scooter HUD", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            go.transform.SetParent(player.transform, false);
            go.AddComponent<ScooterHud>().Build(player);
        }

        private void Build(NetworkPlayerCharacter player)
        {
            _player = player;
            var canvas = GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 4;
            var scaler = GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            UiScale.Apply(scaler, new Vector2(1280, 720));
            scaler.matchWidthOrHeight = 0.5f;

            _panel = UiFactory.CreatePanel(
                transform,
                "ScooterBar",
                new Vector2(0.35f, 0.085f),
                new Vector2(0.65f, 0.172f),
                Vector2.zero,
                Vector2.zero,
                new Color(0.05f, 0.06f, 0.08f, 0.88f));

            // Top electric-lime accent hairline matching the scooter's livery.
            UiFactory.CreatePanel(
                _panel,
                "ScooterAccentLine",
                new Vector2(0f, 0.94f),
                Vector2.one,
                Vector2.zero,
                Vector2.zero,
                LimeHigh);

            _header = UiFactory.CreateText(
                _panel,
                "ScooterHeader",
                "ZAP SCOOTER · 0 MPH · 100%",
                14,
                TextAnchor.MiddleCenter,
                HollywoodUiTheme.Paper,
                new Vector2(0.04f, 0.54f),
                new Vector2(0.96f, 0.92f),
                Vector2.zero,
                Vector2.zero);

            var track = UiFactory.CreatePanel(
                _panel,
                "BatteryTrack",
                new Vector2(0.06f, 0.30f),
                new Vector2(0.94f, 0.50f),
                Vector2.zero,
                Vector2.zero,
                new Color(0.14f, 0.16f, 0.19f, 0.95f));

            _fill = UiFactory.CreatePanel(
                track,
                "BatteryFill",
                Vector2.zero,
                Vector2.one,
                new Vector2(2f, 2f),
                new Vector2(-2f, -2f),
                LimeHigh);
            _fill.pivot = new Vector2(0f, 0.5f);
            _fillImage = _fill.GetComponent<Image>();

            _hint = UiFactory.CreateText(
                _panel,
                "ScooterHint",
                "",
                11,
                TextAnchor.MiddleCenter,
                new Color(0.78f, 0.84f, 0.86f, 0.92f),
                new Vector2(0.04f, 0.02f),
                new Vector2(0.96f, 0.28f),
                Vector2.zero,
                Vector2.zero);

            foreach (var g in GetComponentsInChildren<Graphic>()) g.raycastTarget = false;
            _panel.gameObject.SetActive(false);
        }

        private void Update()
        {
            if (_player == null) return;
            bool riding = _player.IsSpawned && _player.IsAlive.Value && _player.IsRidingScooter &&
                          GameplayHudUI.IsEssentialHudVisible && !PlayerMenuUI.IsOpen;

            if (_panel.gameObject.activeSelf != riding) _panel.gameObject.SetActive(riding);
            if (!riding)
            {
                _havePos = false;
                _speedMps = 0f;
                return;
            }

            Vector3 pos = _player.transform.position;
            if (_havePos && Time.deltaTime > 0.0001f)
            {
                Vector3 delta = pos - _lastPos;
                delta.y = 0f;
                float inst = delta.sqrMagnitude < 9f ? delta.magnitude / Time.deltaTime : 0f;
                _speedMps = Mathf.Lerp(_speedMps, inst, 1f - Mathf.Exp(-10f * Time.deltaTime));
            }
            _lastPos = pos;
            _havePos = true;

            float battery = Mathf.Clamp(_player.ScooterBatteryPercent, 0f, ElectricScooterRules.BatteryMax);
            float frac = battery / ElectricScooterRules.BatteryMax;
            int pct = ElectricScooterRules.BatteryPercentInt(battery);
            int mph = ElectricScooterRules.SpeedMph(_speedMps);

            string lowTag = battery <= ElectricScooterRules.LowBatteryThreshold ? "  ·  LOW BATTERY!" : "";
            _header.text = $"ZAP SCOOTER  ·  {mph} MPH  ·  {pct}%{lowTag}";
            _header.color = battery <= ElectricScooterRules.LowBatteryThreshold ? RedLow : HollywoodUiTheme.Paper;
            _fill.anchorMax = new Vector2(Mathf.Clamp01(frac), 1f);

            if (battery <= ElectricScooterRules.LowBatteryThreshold)
            {
                float pulse = 0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * 11f);
                _fillImage.color = Color.Lerp(AmberMid, RedLow, pulse);
            }
            else if (battery <= 45f)
            {
                _fillImage.color = AmberMid;
            }
            else
            {
                _fillImage.color = LimeHigh;
            }

            string interact = GameControls.InteractLabel;
            string bell = GameControls.UsingController ? "RB" : "LMB";
            _hint.text = $"[{interact}] Hop Off  ·  [{bell}] Ring Bell";
        }
    }
}
