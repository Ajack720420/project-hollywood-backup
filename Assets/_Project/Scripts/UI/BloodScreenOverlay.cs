using ProjectHollywood.Gameplay;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectHollywood.UI
{
    /// <summary>
    /// Owner-only: blood splashed across the edges of your own view when you take a hit, running down a little as it
    /// fades (BloodRules.ScreenBloodAlpha). Bigger hits splash thicker. Sits under the HUD and the hurt edge tint; follows
    /// the blood switch and the screen effects switch. Reads the confirmed damage feedback only.
    /// </summary>
    public sealed class BloodScreenOverlay : MonoBehaviour
    {
        private sealed class Splash { public RawImage image; public float age = 100f, peak; public Vector2 home; }

        // Corner and edge spots a splash can land on (anchor in 0..1 screen space), with its size in reference pixels.
        private static readonly Vector2[] Spots = { new Vector2(.08f, .86f), new Vector2(.92f, .84f), new Vector2(.1f, .18f), new Vector2(.9f, .2f), new Vector2(.5f, .93f), new Vector2(.03f, .5f) };
        private const float Size = 430f;

        private NetworkPlayerCharacter _player;
        private Splash[] _splashes;
        private int _next;

        public float Strongest { get; private set; }

        public static void Attach(NetworkPlayerCharacter player)
        {
            var texture = Resources.Load<Texture2D>("Vfx/BloodScreen");
            if (texture == null) return;
            var go = new GameObject("BloodScreenCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            go.transform.SetParent(player.transform, false);
            go.AddComponent<BloodScreenOverlay>().Configure(player, texture);
        }

        private void Configure(NetworkPlayerCharacter player, Texture2D texture)
        {
            _player = player;
            var canvas = GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = -2; // under the hurt edge tint (-1) and every HUD element
            var scaler = GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            UiScale.Apply(scaler, new Vector2(1280, 720));
            scaler.matchWidthOrHeight = .5f;
            _splashes = new Splash[4];
            for (int i = 0; i < _splashes.Length; i++)
            {
                var go = new GameObject("BloodSplash" + i, typeof(RectTransform));
                go.transform.SetParent(transform, false);
                var image = go.AddComponent<RawImage>();
                image.texture = texture; image.raycastTarget = false; image.color = Color.clear;
                image.rectTransform.sizeDelta = new Vector2(Size, Size);
                _splashes[i] = new Splash { image = image };
            }
            _player.CombatFeedbackReceived += OnFeedback;
        }

        private void OnFeedback(CombatFeedback feedback)
        {
            if (feedback.Kind != CombatFeedbackKind.Damage || !BloodDecals.Enabled ||
                PlayerPrefs.GetInt(GameFeelRules.ScreenEffectsPreference, 1) == 0) return;
            int count = feedback.Amount >= 40 ? 2 : 1;
            float peak = BloodRules.ScreenBloodPeak(feedback.Amount);
            int first = Random.Range(0, Spots.Length);
            for (int k = 0; k < count; k++)
            {
                var splash = _splashes[_next++ % _splashes.Length];
                var spot = Spots[(first + k * 3) % Spots.Length];
                var rect = splash.image.rectTransform;
                rect.anchorMin = rect.anchorMax = spot;
                splash.home = Vector2.zero;
                rect.anchoredPosition = splash.home;
                rect.localRotation = Quaternion.Euler(0, 0, Random.Range(-25f, 25f));
                float scale = Random.Range(.8f, 1.15f) * (k == 0 ? 1f : .8f);
                rect.localScale = new Vector3(Random.value < .5f ? -scale : scale, scale, 1);
                int cell = Random.Range(0, 4);
                splash.image.uvRect = new Rect(cell % 2 * .5f, cell / 2 * .5f, .5f, .5f);
                splash.age = 0f; splash.peak = peak * (k == 0 ? 1f : .8f);
            }
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime, strongest = 0f;
            foreach (var splash in _splashes)
            {
                splash.age += dt;
                float alpha = BloodRules.ScreenBloodAlpha(splash.age, splash.peak);
                strongest = Mathf.Max(strongest, alpha);
                splash.image.color = new Color(1, 1, 1, alpha);
                if (alpha > 0f) splash.image.rectTransform.anchoredPosition = splash.home + Vector2.down * (22f * Mathf.Clamp01(splash.age / BloodRules.ScreenBloodSeconds));
            }
            Strongest = strongest;
        }

        private void OnDestroy()
        {
            if (_player != null) _player.CombatFeedbackReceived -= OnFeedback;
        }
    }
}
