using System.Collections.Generic;
using ProjectHollywood.Audio;
using ProjectHollywood.UI;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectHollywood.Progression
{
    /// <summary>Top-of-screen "achievement unlocked" banner, one unlock at a time. Above the HUD, below the pause menu.</summary>
    public sealed class AchievementToast : MonoBehaviour
    {
        public const float ShowSeconds = 5f;
        public static AchievementToast Instance { get; private set; }

        private readonly Queue<AchievementDefinition> _queue = new Queue<AchievementDefinition>();
        private RectTransform _banner;
        private Text _body;
        private float _hideAt;

        /// <summary>Title of the unlock on screen right now, or null.</summary>
        public string ShowingTitle { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install()
        {
            if (Instance != null) return;
            var go = new GameObject("Achievement toasts");
            DontDestroyOnLoad(go);
            go.AddComponent<AchievementToast>();
        }

        private void Awake()
        {
            Instance = this;
            var canvasGo = new GameObject("Achievement toast canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 50;
            var scaler = canvasGo.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            ProjectHollywood.UI.UiScale.Apply(scaler, new Vector2(1280, 720)); scaler.matchWidthOrHeight = .5f;

            _banner = UiFactory.CreatePanel(canvasGo.transform, "AchievementBanner", new Vector2(.31f, .855f), new Vector2(.69f, .975f), Vector2.zero, Vector2.zero, new Color(.045f, .055f, .07f, .96f));
            UiFactory.CreatePanel(_banner, "Accent", new Vector2(0, 0), new Vector2(.012f, 1), Vector2.zero, Vector2.zero, new Color(.91f, .34f, .22f));
            UiFactory.CreateText(_banner, "AchievementHeader", "ACHIEVEMENT UNLOCKED", 12, TextAnchor.MiddleLeft, new Color(.91f, .62f, .38f),
                new Vector2(.05f, .62f), new Vector2(.97f, .94f), Vector2.zero, Vector2.zero);
            _body = UiFactory.CreateText(_banner, "AchievementBody", "", 15, TextAnchor.MiddleLeft, new Color(.94f, .92f, .87f),
                new Vector2(.05f, .06f), new Vector2(.97f, .64f), Vector2.zero, Vector2.zero);
            foreach (var graphic in canvasGo.GetComponentsInChildren<Graphic>()) graphic.raycastTarget = false;
            _banner.gameObject.SetActive(false);
        }

        private void OnEnable() => PlayerProgress.AchievementUnlocked += Enqueue;
        private void OnDisable() => PlayerProgress.AchievementUnlocked -= Enqueue;
        private void OnDestroy() { if (Instance == this) Instance = null; }

        private void Enqueue(AchievementDefinition achievement) { if (achievement != null) _queue.Enqueue(achievement); }

        private void Update()
        {
            if (ShowingTitle != null && Time.unscaledTime >= _hideAt)
            {
                ShowingTitle = null;
                _banner.gameObject.SetActive(false);
            }
            if (ShowingTitle != null || _queue.Count == 0) return;

            var next = _queue.Dequeue();
            ShowingTitle = next.Title;
            _body.text = "<b>" + next.Title + "</b>  ·  " + next.Description;
            _banner.gameObject.SetActive(true);
            _hideAt = Time.unscaledTime + ShowSeconds;
            if (AudioManager.Instance != null) AudioManager.Instance.Play2D(SoundCue.ItemPickup, .8f);
        }
    }
}
