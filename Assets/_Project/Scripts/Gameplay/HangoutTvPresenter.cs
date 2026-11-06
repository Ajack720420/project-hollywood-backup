using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using ProjectHollywood.UI;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// Every peer's HANGOUT TV (HangoutTvRules): a big screen on a stand where the host put it. On an Android phone it runs
    /// the page in the phone's own browser (HangoutTvBrowser), follows the room's playback, fades its sound with distance
    /// and, while this phone holds the remote, sends its browsing to the room. Elsewhere the screen says what's on.
    /// </summary>
    public sealed class HangoutTvPresenter : MonoBehaviour
    {
        private const string MuteKey = "ph.hangout.tv.muted", FollowKey = "ph.hangout.tv.follow",
            PopupKey = "ph.hangout.tv.popups", PictureKey = "ph.hangout.tv.compatible", TheaterKey = "ph.hangout.tv.theater", ZoomKey = "ph.hangout.tv.zoom";
        public static HangoutTvPresenter Instance { get; private set; }
        public const string TvName = "Hangout TV";

        /// <summary>Part of the TV (its stand, frame or screen): placement looks past it.</summary>
        public static bool IsTvPart(Transform part) => part != null && part.root.name == TvName && part.root.GetComponent<HangoutTvPresenter>() == null;

        /// <summary>This phone's TV sound is off (its own choice; nobody else's TV changes).</summary>
        public static bool Muted
        {
            get => PlayerPrefs.GetInt(MuteKey, 0) == 1;
            set { PlayerPrefs.SetInt(MuteKey, value ? 1 : 0); PlayerPrefs.Save(); }
        }

        /// <summary>This phone's page zoom step (HangoutTvRules.ZoomSteps), a size for reading small pages on the TV; 100% by default.</summary>
        public static int ZoomStep
        {
            get => HangoutTvRules.ClampZoom(PlayerPrefs.GetInt(ZoomKey, HangoutTvRules.DefaultZoom));
            set { PlayerPrefs.SetInt(ZoomKey, HangoutTvRules.ClampZoom(value)); PlayerPrefs.Save(); }
        }

        /// <summary>This phone follows the room's play / pause / position (on by default).</summary>
        public static bool FollowRoom
        {
            get => PlayerPrefs.GetInt(FollowKey, 1) == 1;
            set { PlayerPrefs.SetInt(FollowKey, value ? 1 : 0); PlayerPrefs.Save(); }
        }

        /// <summary>This phone's pop-up blocker (on by default): see HangoutTv.java.</summary>
        public static bool BlockPopups
        {
            get => PlayerPrefs.GetInt(PopupKey, 1) == 1;
            set { PlayerPrefs.SetInt(PopupKey, value ? 1 : 0); PlayerPrefs.Save(); }
        }

        /// <summary>This phone always draws the TV in software: for phones whose GPU picture stays black (video may not show).</summary>
        public static bool CompatiblePicture
        {
            get => PlayerPrefs.GetInt(PictureKey, 0) == 1;
            set { PlayerPrefs.SetInt(PictureKey, value ? 1 : 0); PlayerPrefs.Save(); }
        }

        /// <summary>The page's player fills the TV while you watch (on by default; off while USE THE SCREEN is open, so the page can be used).</summary>
        public static bool Theater
        {
            get => PlayerPrefs.GetInt(TheaterKey, 1) == 1;
            set { PlayerPrefs.SetInt(TheaterKey, value ? 1 : 0); PlayerPrefs.Save(); }
        }

        public HangoutTvBrowser Browser => _browser;
        public string PageTitle { get; private set; } = "";
        /// <summary>This phone's video position (-1 without a picture or a video), sent with remote presses.</summary>
        public float LocalMediaTime => _browser != null ? _browser.MediaTime : -1f;

        private GameObject _tv;
        private RawImage _picture;
        private Text _caption;
        private string _captionShown;
        private Vector3 _shownAt;
        private float _shownYaw = float.NaN;
        private byte _shownSize = 255;
        private HangoutTvBrowser _browser;
        private string _loaded;
        private int _navigation = int.MinValue;
        private float _nextSyncAt, _nextNavigationAt;
        private bool _rendering, _appPaused, _blocking, _compatible;
        private int _fps;
        private bool _pageShown;
        // The room's address as replicated, and whether (and as what) this phone's own check passed it.
        private string _checkedRaw, _checkedUrl;
        private bool _checkedOk;
        private string _recentTitle = "";

        private void Awake() => Instance = this;

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            DisposeBrowser();
            if (_tv != null) Destroy(_tv);
        }

        private void OnApplicationPause(bool paused)
        {
            _appPaused = paused;
            if (_browser == null) return;
            if (paused) _browser.Pause(); else _browser.Resume();
        }

        private void Update()
        {
            var match = MatchStateNetwork.Instance;
            var state = match != null && match.IsSpawned ? match.HangoutTv.Value : default;
            if (!MatchStateNetwork.HangoutLive || !state.placed)
            {
                DisposeBrowser();
                if (_tv != null) { Destroy(_tv); _tv = null; _shownYaw = float.NaN; _shownSize = 255; }
                return;
            }
            if (_tv == null) BuildTv();
            if (state.position != _shownAt || !Mathf.Approximately(state.yaw, _shownYaw) || state.size != _shownSize)
            {
                _shownAt = state.position; _shownYaw = state.yaw; _shownSize = state.size;
                _tv.transform.SetPositionAndRotation(state.position, Quaternion.Euler(0f, state.yaw, 0f));
                // The whole TV scales from its feet: stand, frame and screen grow together.
                _tv.transform.localScale = Vector3.one * HangoutTvRules.SizeScale(state.size);
                Physics.SyncTransforms();
            }

            string url = match.HangoutTvUrl.Value.ToString();
            if (string.IsNullOrEmpty(url))
            {
                DisposeBrowser();
                Caption("HANGOUT TV\n<size=34>OFF · PAUSE > HANGOUT > PARTY GAMES > TV REMOTE</size>");
                return;
            }
            // The host checked this address, but the host is just another player: every phone checks it again before
            // showing or loading it, so a modified host can't send everyone a script or their home router's page.
            // Checked once per address, not every frame. Each address that passes goes on this phone's RECENT list.
            if (url != _checkedRaw)
            {
                _checkedRaw = url;
                _checkedOk = HangoutTvRules.CleanUrl(url, out _checkedUrl);
                _recentTitle = "";
                if (_checkedOk) HangoutTvRecent.Watched(_checkedUrl, "");
            }
            if (!_checkedOk)
            {
                DisposeBrowser();
                Caption("HANGOUT TV\n<size=34>The host put on an address this TV won't open</size>");
                return;
            }
            url = _checkedUrl;
            if (!HangoutTvBrowser.Supported)
            {
                Caption($"HANGOUT TV\n{HangoutTvRules.SiteName(url).ToUpperInvariant()}\n<size=34>The picture plays on Android phones</size>");
                return;
            }
            if (_browser == null)
            {
                _browser = HangoutTvBrowser.Create(HangoutTvRules.Width, HangoutTvRules.Height, HangoutTvRules.IdleFps);
                if (_browser == null) { Caption("HANGOUT TV\n<size=34>This phone's browser couldn't start</size>"); return; }
                _picture.texture = _browser.Texture;
                _loaded = null; _navigation = int.MinValue; _rendering = true;
                _blocking = BlockPopups; _compatible = CompatiblePicture; _fps = HangoutTvRules.IdleFps;
                _browser.SetPopupBlocking(_blocking);
                _browser.SetCompatiblePicture(_compatible);
                if (_appPaused) _browser.Pause();
            }
            _picture.enabled = true;
            Caption(_pageShown ? "" : HangoutTvRules.Loading(url));
            if (BlockPopups != _blocking) { _blocking = !_blocking; _browser.SetPopupBlocking(_blocking); }
            if (CompatiblePicture != _compatible) { _compatible = !_compatible; _browser.SetCompatiblePicture(_compatible); }
            if (url != _loaded) { _loaded = url; _browser.Load(url); _pageShown = false; }

            var local = NetworkPlayerCharacter.LocalPlayer;
            float metres = local != null ? Vector3.Distance(local.transform.position, state.position) : 0f;
            bool render = !_appPaused && (PlayerMenuUI.TvScreenOpen || metres <= HangoutTvRules.RenderDistance);
            if (render != _rendering) { _rendering = render; _browser.SetRendering(render); }
            _browser.Update();

            if (Time.unscaledTime >= _nextNavigationAt)
            {
                _nextNavigationAt = Time.unscaledTime + HangoutTvRules.SyncInterval;
                PageTitle = _browser.Title;
                _pageShown = _browser.PageShown;
                // The page's title names it on the RECENT list, once the page showing is the room's page.
                if (_pageShown && !string.IsNullOrEmpty(PageTitle) && PageTitle != _recentTitle && HangoutTvRules.SamePage(_browser.Url, url))
                {
                    _recentTitle = PageTitle;
                    HangoutTvRecent.Watched(url, PageTitle);
                }
                int navigation = _browser.NavigationSerial;
                if (navigation != _navigation)
                {
                    _navigation = navigation;
                    // Only the remote holder's browsing moves the room; a redirect on anyone else's phone stays theirs.
                    if (local != null && state.driver == local.SessionClientId &&
                        HangoutTvRules.CleanUrl(_browser.Url, out string now) && !HangoutTvRules.SamePage(now, _loaded) && !HangoutTvRules.PrivatePage(now) && local.SendHangoutTvUrl(now, true))
                        _loaded = now;
                }
            }
            if (Time.unscaledTime >= _nextSyncAt)
            {
                _nextSyncAt = Time.unscaledTime + HangoutTvRules.SyncInterval;
                double serverNow = NetworkManager.Singleton != null ? NetworkManager.Singleton.ServerTime.Time : 0;
                _browser.Evaluate(HangoutTvRules.SyncScript(state.synced && FollowRoom, HangoutTvRules.Expected(state, serverNow), state.paused,
                    HangoutTvRules.VolumeAt(metres), Muted, Theater && (!PlayerMenuUI.TvScreenOpen || PlayerMenuUI.TvScreenBig), HangoutTvRules.ZoomFor(ZoomStep)));
                // Smooth while a video plays, half the work (and battery) on a still page.
                int fps = HangoutTvRules.FrameRateFor(_browser.MediaTime);
                if (fps != _fps) { _fps = fps; _browser.SetFrameRate(fps); }
            }
        }

        private void Caption(string text)
        {
            if (_caption == null || text == _captionShown) return;
            _captionShown = text;
            _caption.text = text;
            _caption.enabled = !string.IsNullOrEmpty(text);
            if (!string.IsNullOrEmpty(text) && _browser == null) _picture.enabled = false;
        }

        private void DisposeBrowser()
        {
            if (_browser == null) return;
            _browser.Dispose();
            _browser = null;
            _loaded = null;
            PageTitle = "";
            if (_picture != null) { _picture.texture = null; _picture.enabled = false; }
        }

        // A stand, a black frame and a world-space screen (unlit, so it glows at night). The screen faces local -Z.
        private void BuildTv()
        {
            _tv = new GameObject(TvName);
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var body = new Material(shader) { color = new Color(.03f, .03f, .035f) };
            float screenHeight = HangoutTvRules.ScreenWidth * HangoutTvRules.Height / HangoutTvRules.Width;
            Part("Base", new Vector3(0f, .04f, .05f), new Vector3(1.6f, .08f, .8f), body);
            Part("Pole", new Vector3(0f, (HangoutTvRules.ScreenCentre - screenHeight * .5f) * .5f, .05f),
                new Vector3(.16f, HangoutTvRules.ScreenCentre - screenHeight * .5f, .16f), body);
            Part("Frame", new Vector3(0f, HangoutTvRules.ScreenCentre, .05f), new Vector3(HangoutTvRules.ScreenWidth + .2f, screenHeight + .2f, .1f), body);

            var screen = new GameObject("Screen", typeof(RectTransform), typeof(Canvas));
            screen.transform.SetParent(_tv.transform, false);
            screen.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            var rect = (RectTransform)screen.transform;
            rect.sizeDelta = new Vector2(HangoutTvRules.Width, HangoutTvRules.Height);
            rect.localPosition = new Vector3(0f, HangoutTvRules.ScreenCentre, -.006f);
            rect.localScale = Vector3.one * (HangoutTvRules.ScreenWidth / HangoutTvRules.Width);
            UiFactory.CreatePanel(screen.transform, "Black", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, new Color(.01f, .01f, .012f));
            var picture = new GameObject("Picture", typeof(RectTransform), typeof(RawImage));
            picture.transform.SetParent(screen.transform, false);
            var pictureRect = (RectTransform)picture.transform;
            pictureRect.anchorMin = Vector2.zero; pictureRect.anchorMax = Vector2.one; pictureRect.offsetMin = pictureRect.offsetMax = Vector2.zero;
            _picture = picture.GetComponent<RawImage>();
            _picture.uvRect = new Rect(0f, 1f, 1f, -1f);   // the phone's rows arrive top first
            _picture.enabled = false;
            _caption = UiFactory.CreateText(screen.transform, "Caption", "", 72, TextAnchor.MiddleCenter, new Color(.97f, .93f, .82f),
                new Vector2(.06f, .1f), new Vector2(.94f, .9f), Vector2.zero, Vector2.zero);
            _caption.supportRichText = true;
            _captionShown = null;
            foreach (var graphic in screen.GetComponentsInChildren<Graphic>()) graphic.raycastTarget = false;
        }

        private void Part(string name, Vector3 at, Vector3 size, Material material)
        {
            var part = GameObject.CreatePrimitive(PrimitiveType.Cube);
            part.name = name;
            part.transform.SetParent(_tv.transform, false);
            part.transform.localPosition = at;
            part.transform.localScale = size;
            part.GetComponent<Renderer>().sharedMaterial = material;
        }
    }
}
