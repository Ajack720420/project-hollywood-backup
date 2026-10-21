using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectHollywood.UI
{
    /// <summary>Health bar feel: colour by health, a damage chip that drains after a hit, and a low-health pulse.</summary>
    public partial class GameplayHudUI
    {
        private static readonly Color HealthChipColor = new Color(1f, .86f, .72f, .9f);
        private static readonly Color HealthBgColor = new Color(.22f, .08f, .08f, 1f);
        private static readonly Color HealthBgPulseColor = new Color(.46f, .07f, .06f, 1f);
        private static readonly Color HealthHigh = new Color(.20f, .78f, .36f, 1f);
        private static readonly Color HealthMid = new Color(.96f, .72f, .20f, 1f);
        private static readonly Color HealthLow = new Color(.92f, .20f, .16f, 1f);
        public const float HealthLowThreshold = .3f;
        private const float HealthChipHold = .4f, HealthChipDrain = .6f, HealthRefill = 1.2f;

        private Image _healthBarBgImage, _healthChipImage;
        private float _shownHealth = -1f, _chipHealth, _chipHold;
        private ulong _healthOwner = ulong.MaxValue;

        /// <summary>Green above 60%, blends through amber, red at the bottom.</summary>
        public static Color HealthColor(float pct)
        {
            pct = Mathf.Clamp01(pct);
            return pct >= .6f ? HealthHigh
                : pct >= HealthLowThreshold ? Color.Lerp(HealthMid, HealthHigh, (pct - HealthLowThreshold) / (.6f - HealthLowThreshold))
                : Color.Lerp(HealthLow, HealthMid, pct / HealthLowThreshold);
        }

        /// <summary>0..1 pulse while alive and low; beats faster as health falls (about 1.2 to 2.2 Hz, under photosensitive limits).</summary>
        public static float LowHealthPulse(float pct, float time)
        {
            if (pct <= 0f || pct > HealthLowThreshold) return 0f;
            float rate = Mathf.Lerp(2.2f, 1.2f, pct / HealthLowThreshold);
            return .5f + .5f * Mathf.Sin(time * rate * Mathf.PI * 2f);
        }

        private void UpdateHealthBar(NetworkPlayerCharacter local, float target)
        {
            if (_healthFillImage == null) return;
            float dt = Time.unscaledDeltaTime;
            if (_healthOwner != local.NetworkObjectId || _shownHealth < 0f)
            {
                _healthOwner = local.NetworkObjectId;
                _shownHealth = _chipHealth = target;
                _chipHold = 0f;
            }
            else if (target < _shownHealth - .0001f)
            {
                _chipHealth = Mathf.Max(_chipHealth, _shownHealth); // a second hit keeps the chip from the first
                _shownHealth = target;
                _chipHold = HealthChipHold;
            }
            else _shownHealth = Mathf.MoveTowards(_shownHealth, target, HealthRefill * dt);

            if (_chipHold > 0f) _chipHold -= dt;
            else _chipHealth = Mathf.MoveTowards(_chipHealth, _shownHealth, HealthChipDrain * dt);
            _chipHealth = Mathf.Max(_chipHealth, _shownHealth);

            _healthFillImage.rectTransform.anchorMax = new Vector2(_shownHealth, 1f);
            if (_healthChipImage != null) _healthChipImage.rectTransform.anchorMax = new Vector2(_chipHealth, 1f);

            float pulse = local.IsAlive.Value ? LowHealthPulse(_shownHealth, Time.unscaledTime) : 0f;
            _healthFillImage.color = Color.Lerp(HealthColor(_shownHealth), Color.white, pulse * .22f);
            if (_healthBarBgImage != null) _healthBarBgImage.color = Color.Lerp(HealthBgColor, HealthBgPulseColor, pulse);
        }
    }
}
