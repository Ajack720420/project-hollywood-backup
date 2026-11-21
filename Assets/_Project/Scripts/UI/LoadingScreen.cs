using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ProjectHollywood.UI
{
    /// <summary>
    /// The screen between pressing play and standing in the party: the mansion backdrop, a moving bar and a tip that
    /// changes every few seconds. It comes up the moment a session starts loading the match (SessionController calls
    /// <see cref="Show"/>; a client joining a session gets it too, by noticing it's connected but still in the menu)
    /// and fades once your character is spawned in the match scene. Purely visual: it never takes clicks or focus.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public sealed class LoadingScreen : MonoBehaviour
    {
        public const string MenuScene = "MainMenu";
        private const float TipSeconds = 6.5f, FadeSeconds = .6f, GiveUpSeconds = 240f, NoPlayerSeconds = 12f;

        public static readonly string[] Tips =
        {
            "GUESTS: crouch against a wall or under a table. In cover, Diddy's eyes slide right off you.",
            "A phone holding unsent photos buzzes as it hunts for signal. Hiding in a closet muffles it.",
            "DIDDY: a downed guest can be finished with the axe, or carried to a signing table for the 360 Deal.",
            "Only one guest a match can sign the 360 Deal, and nobody is told who it was.",
            "Diddy carrying a guest off? Nobody breaks free alone: stun him with a bat, freeze ray, air horn or fryer oil to drop them.",
            "Traitors trip guests, lock closets and jam doors. Think twice before you share a closet.",
            "Decoy phones buzz just like a phone full of photos. Throw one away from where you're really going.",
            "Diddy's pink cocaine opens up at halftime: double speed for ten seconds, once a match.",
            "The Blackout Shades are stashed near a signing table. Diddy who finds them can go invisible.",
            "BLACKOUT: the power cuts out. Flashlights still work, and they give you away.",
            "BASS DROP: the DJ drowns out every phone and footstep. Run those photos to a Starlink.",
            "PAPARAZZI: the press flashes Diddy wherever he goes. Invisible Diddys don't get photographed.",
            "SECURITY SWEEP: Diddy's cameras see every guest in the open. Get in a closet.",
            "You're a CIA operative: photograph the evidence and upload it at a Starlink. Upload enough to open an escape gate.",
            "When the gate blows, half the party has to make it out, or the party never ends.",
            "Survive an axe hit and you get a sugar rush. Use it to get away.",
            "Indoor rooms and dance floors have evidence and Starlinks, but fewer ways out. Don't get cornered.",
            "Bats are rare and break after one swing. Make it count.",
            "Every unsent photo makes you more nervous and slower. Carry three and he will catch you.",
            "HYPE MAN: Diddy's boy gasses him up and he runs a quarter faster for a while. Stay out of sight.",
        };

        /// <summary>Batch-mode runs (tests, benchmarks) keep it off unless a test turns it on.</summary>
        public static bool Enabled = !Application.isBatchMode;

        private static LoadingScreen _instance;
        private Canvas _canvas;
        private CanvasGroup _group;
        private RectTransform _barFill;
        private Text _title, _tip, _count;
        private bool _showing;
        private float _shownAt, _tipAt, _fade, _matchSceneAt = -1f;
        private int _tipIndex;
        // An open-world trip (WorldTripRules): the scene the party is heading to. The screen stays up until this scene is
        // active and its hangout has stood everyone at the arrival point, not merely until the player is spawned (they are
        // spawned the whole way through a trip).
        private string _tripScene;
        private const float TripNoArrivalSeconds = 25f;
        private string[] TipList => _tripScene != null ? WorldTripRules.Tips : Tips;

        /// <summary>True while the screen is up (or fading out).</summary>
        public static bool Visible => _instance != null && _instance._showing;

        /// <summary>An open-world trip's loading screen is up, waiting for the party to stand in the next scene.</summary>
        public static bool TripLoading => _instance != null && _instance._showing && _instance._tripScene != null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (_instance != null || Application.isBatchMode && SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            var go = new GameObject("LoadingScreen");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<LoadingScreen>();
        }

        /// <summary>Bring the screen up now (the frame a match load starts, before the scene load can hold the frame).</summary>
        public static void Show(string headline = "LOADING THE PARTY")
        {
            if (!Enabled) return;
            if (_instance == null) Install();
            if (_instance != null) { _instance._tripScene = null; _instance.Begin(headline); }
        }

        /// <summary>An open-world trip is leaving for <paramref name="scene"/>: up until the party stands there.</summary>
        public static void ShowForTrip(string scene, string headline)
        {
            if (!Enabled || string.IsNullOrEmpty(scene)) return;
            if (_instance == null) Install();
            if (_instance == null) return;
            _instance._tripScene = scene;
            _instance._fade = 0f; _instance._showing = false;   // a fresh start even if a fade was under way
            _instance.Begin(headline);
        }

        /// <summary>The host couldn't start the trip: drop the screen.</summary>
        public static void CancelTrip()
        {
            if (_instance == null || _instance._tripScene == null) return;
            _instance._tripScene = null;
            if (_instance._showing && _instance._fade <= 0f) _instance._fade = .0001f;
        }

        private void Awake() => Build();

        private void Build()
        {
            var go = new GameObject("Loading canvas", typeof(RectTransform));
            go.transform.SetParent(transform, false);
            _canvas = go.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay; _canvas.sortingOrder = 900;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; UiScale.Apply(scaler, new Vector2(1920, 1080)); scaler.matchWidthOrHeight = .5f;
            _group = go.AddComponent<CanvasGroup>();
            _group.interactable = false; _group.blocksRaycasts = false;

            var back = UiFactory.CreatePanel(go.transform, "Backdrop", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, Color.white);
            var backImage = back.GetComponent<Image>(); backImage.raycastTarget = false;
            HollywoodUiTheme.ApplyMansionBackdrop(backImage);
            UiFactory.CreatePanel(go.transform, "Shade", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, new Color(.01f, .015f, .022f, .55f)).GetComponent<Image>().raycastTarget = false;
            UiFactory.CreatePanel(go.transform, "LowerShade", Vector2.zero, new Vector2(1f, .36f), Vector2.zero, Vector2.zero, new Color(0f, 0f, 0f, .55f)).GetComponent<Image>().raycastTarget = false;

            _title = Label(go.transform, "Title", 54, TextAnchor.LowerLeft, HollywoodUiTheme.Paper, new Vector2(.06f, .2f), new Vector2(.9f, .31f), true);
            _title.gameObject.AddComponent<Shadow>().effectColor = new Color(0f, 0f, 0f, .7f);
            UiFactory.CreatePanel(go.transform, "Accent", new Vector2(.06f, .192f), new Vector2(.16f, .197f), Vector2.zero, Vector2.zero, HollywoodUiTheme.Coral).GetComponent<Image>().raycastTarget = false;
            _tip = Label(go.transform, "Tip", 22, TextAnchor.UpperLeft, new Color(.88f, .89f, .87f), new Vector2(.06f, .085f), new Vector2(.72f, .18f), false);
            _count = Label(go.transform, "TipCount", 18, TextAnchor.LowerRight, HollywoodUiTheme.Muted, new Vector2(.75f, .085f), new Vector2(.94f, .12f), true);

            var bar = UiFactory.CreatePanel(go.transform, "Bar", new Vector2(.06f, .055f), new Vector2(.94f, .061f), Vector2.zero, Vector2.zero, new Color(1f, 1f, 1f, .12f));
            bar.GetComponent<Image>().raycastTarget = false;
            _barFill = UiFactory.CreatePanel(bar, "Sweep", new Vector2(0f, 0f), new Vector2(.22f, 1f), Vector2.zero, Vector2.zero, HollywoodUiTheme.Gold);
            _barFill.GetComponent<Image>().raycastTarget = false;
            _canvas.enabled = false;
        }

        private static Text Label(Transform parent, string name, int size, TextAnchor anchor, Color color, Vector2 min, Vector2 max, bool bold)
        {
            var text = UiFactory.CreateText(parent, name, "", size, anchor, color, min, max, Vector2.zero, Vector2.zero);
            HollywoodUiTheme.ApplyDisplayFont(text, bold);
            text.raycastTarget = false; text.horizontalOverflow = HorizontalWrapMode.Wrap;
            return text;
        }

        private void Begin(string headline)
        {
            _title.text = headline;
            if (_showing && _fade <= 0f) return;
            _showing = true; _fade = 0f; _matchSceneAt = -1f;
            _shownAt = Time.unscaledTime;
            _tipIndex = Random.Range(0, TipList.Length);
            ShowTip();
            _canvas.enabled = true; _group.alpha = 1f;
        }

        private void ShowTip()
        {
            var tips = TipList;
            _tip.text = tips[_tipIndex % tips.Length];
            _count.text = $"TIP {_tipIndex % tips.Length + 1} / {tips.Length}";
            _tipAt = Time.unscaledTime + TipSeconds;
        }

        private void Update()
        {
            var network = NetworkManager.Singleton;
            string scene = SceneManager.GetActiveScene().name;
            bool inSession = network != null && network.IsListening && (network.IsServer || network.IsConnectedClient);
            // A client joining a session gets sent the match scene by the host: still in the menu, but loading.
            if (!_showing && Enabled && inSession && scene == MenuScene) Begin("JOINING THE PARTY");
            if (!_showing) return;

            bool spawned, gaveUp;
            if (_tripScene != null)
            {
                // A trip: done once the destination is the active scene and its hangout is live (everyone stood at the arrival).
                if (scene == _tripScene && _matchSceneAt < 0f) _matchSceneAt = Time.unscaledTime;
                var match = MatchStateNetwork.Instance;
                spawned = scene == _tripScene && NetworkPlayerCharacter.LocalPlayer != null && NetworkPlayerCharacter.LocalPlayer.IsSpawned &&
                    match != null && match.IsSpawned && match.gameObject.scene.name == _tripScene && match.Phase.Value == MatchPhase.Playing;
                gaveUp = Time.unscaledTime - _shownAt > GiveUpSeconds || (scene == MenuScene && !inSession && Time.unscaledTime - _shownAt > 1f) ||
                    (_matchSceneAt >= 0f && Time.unscaledTime - _matchSceneAt > TripNoArrivalSeconds);
                if (_fade <= 0f && (spawned || gaveUp)) _tripScene = null;
            }
            else
            {
                if (scene != MenuScene && _matchSceneAt < 0f) _matchSceneAt = Time.unscaledTime;
                spawned = scene != MenuScene && NetworkPlayerCharacter.LocalPlayer != null && NetworkPlayerCharacter.LocalPlayer.IsSpawned;
                gaveUp = Time.unscaledTime - _shownAt > GiveUpSeconds || (scene == MenuScene && !inSession && Time.unscaledTime - _shownAt > 1f) ||
                    (_matchSceneAt >= 0f && Time.unscaledTime - _matchSceneAt > NoPlayerSeconds);
            }
            if (_fade <= 0f && (spawned || gaveUp)) _fade = .0001f;

            if (_fade > 0f)
            {
                _fade += Time.unscaledDeltaTime / FadeSeconds;
                _group.alpha = 1f - Mathf.Clamp01(_fade);
                if (_fade >= 1f) { _showing = false; _fade = 0f; _canvas.enabled = false; return; }
            }

            if (Time.unscaledTime >= _tipAt) { _tipIndex++; ShowTip(); }
            int dots = Mathf.FloorToInt(Time.unscaledTime * 2.5f) % 4;
            string headline = _title.text.TrimEnd('.');
            _title.text = headline + new string('.', dots);
            // An indeterminate sweep: a lit section gliding across the bar.
            float p = Mathf.Repeat((Time.unscaledTime - _shownAt) * .45f, 1.3f) - .3f;
            _barFill.anchorMin = new Vector2(Mathf.Clamp01(p), 0f);
            _barFill.anchorMax = new Vector2(Mathf.Clamp01(p + .3f), 1f);
        }
    }
}
