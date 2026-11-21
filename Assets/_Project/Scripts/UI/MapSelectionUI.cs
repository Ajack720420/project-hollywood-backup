using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using ProjectHollywood.Audio;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using ProjectHollywood.Progression;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ProjectHollywood.UI
{
    /// <summary>
    /// Dedicated full-screen venue / level selection presentation matching <see cref="SurvivorSelectionUI"/>:
    /// multi-angle in-engine level preview photography, interactive tactical landmark blueprint with zone callouts,
    /// venue dossier, and 4-card arena rail.
    /// </summary>
    [DefaultExecutionOrder(-150)]
    public sealed class MapSelectionUI : MonoBehaviour
    {
        public static MapSelectionUI Instance { get; private set; }
        public static bool IsOpen => Instance != null;
        private static int _dismissedThroughFrame = -1;
        public static bool BlocksInput => IsOpen || Time.frameCount <= _dismissedThroughFrame;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetForPlayMode() { Instance = null; _dismissedThroughFrame = -1; }

        private sealed class VenueDossier
        {
            public string scene;
            public string title;
            public string subtitle;
            public string badge;
            public string rules;
            public string weather;
            public string flavor;
            public (string label, string caption)[] views;
        }

        private static readonly VenueDossier[] Dossiers =
        {
            new VenueDossier
            {
                scene = FreakwoodHillsLayout.Scene,
                title = "FREAKWOOD HILLS",
                subtitle = "THE HILLSIDE CHATEAU  —  SUNNY AFTERNOON",
                badge = "★  BEVERLY HILLS, CALIFORNIA  ★",
                rules = "DAYLIGHT PARTY   ·   SWIMMABLE POOL   ·   4 ESCAPE GATES",
                weather = "BEVERLY HILLS   ·   76°F   ·   GOLDEN HOUR",
                flavor = "Diddy's Beverly Hills chateau under the FREAKWOOD sign. A grand limestone stair drops to the pool garden, the Walk of Fame runs past Rodeo Drip's boutiques, and a clipped hedge maze guards the south lawn.",
                views = new[]
                {
                    ("THE CHATEAU & POOL TERRACE", "Limestone garden facade, swimmable pool & the FREAKWOOD hillside sign"),
                    ("WALK OF FAME & RODEO DRIP", "Star-studded promenade & luxury boutique arcade along the east wing"),
                    ("MOTOR COURT FOUNTAIN", "Grand arrival courtyard, tiered limestone fountain & perimeter iron gates"),
                }
            },
            new VenueDossier
            {
                scene = "DetroitNeighborhood",
                title = "DETROIT NEIGHBORHOOD",
                subtitle = "GATED ESTATE & GROTTO  —  LATE NIGHT",
                badge = "★  EIGHT MILE ESTATE, DETROIT  ★",
                rules = "AFTER-HOURS   ·   WATERFALL GROTTO CAVE   ·   UNDERGROUND CLUB",
                weather = "DETROIT   ·   58°F   ·   MIDNIGHT",
                flavor = "An eight-house block bordering Wal-Debt, Combover Burger, and the gated mansion estate. Swim behind the grotto waterfall to vanish, or take the stairs below the mansion into the neon underground club.",
                views = new[]
                {
                    ("THE GROTTO & POOL RESORT", "Sculpted waterfall grotto cave, illuminated deck jets & mosaic pool"),
                    ("PERGOLA FIRE LOUNGE & BAR", "Steel-and-oak pergola fire lounge, spillover spa & outdoor champagne bar"),
                    ("EIGHT MILE COURT", "The residential street block, porch lights & parked cruisers"),
                }
            },
            new VenueDossier
            {
                scene = WhitePartyLayout.Scene,
                title = "THE WHITE PARTY",
                subtitle = "W 360TH & BAD BOY BLVD  —  WINTER BLIZZARD",
                badge = "★  HARLEM & UPTOWN MANHATTAN  ★",
                rules = "BLIZZARD   ·   SNOW TRACKS   ·   LIVE D-TRAIN SUBWAY",
                weather = "NEW YORK CITY   ·   24°F   ·   BLIZZARD",
                flavor = "W 360th St and Bad Boy Blvd in a Manhattan snowstorm. Guests leave tracks in deep snow and breath steams in the cold, while the underground D-train links Baby Oil Av and Party Pl beneath the crossing.",
                views = new[]
                {
                    ("W 360TH & BAD BOY BLVD", "Snow-swept uptown intersection, brownstone row & corner bodega"),
                    ("THE UPTOWN TOWNHOUSE", "Diddy's limestone townhouse front steps & winter festoon lights"),
                    ("PARTY PL SUBWAY ENTRANCE", "Ciroque Wines storefront & stairwell down to the D-train platform"),
                }
            },
            new VenueDossier
            {
                scene = CristalLakeLayout.Scene,
                title = "CRISTAL LAKE",
                subtitle = "PRIVATE LABEL RETREAT  —  3:00 A.M. FOG",
                badge = "★  UPSTATE NEW YORK WOODS  ★",
                rules = "3 A.M. WOODS   ·   DEEP FOREST SLOWS GUESTS   ·   BLACK LAKE",
                weather = "THE WOODS   ·   41°F   ·   3:00 A.M. FOG",
                flavor = "An adult writing camp around a black lake at 3 a.m. A red carpet and string-lit dirt trail circle the shoreline from the lodge marquee to the log cabin studios. Step off the trail into the dark trees and guests slow down.",
                views = new[]
                {
                    ("RED CARPET SHORELINE TRAIL", "Velvet-roped red carpet leading along the shoreline to the lodge"),
                    ("WHITE PARTY MARQUEE", "Lakeside marquee tent, balloon arch & checkerboard dance floor"),
                    ("THE LODGE GREAT ROOM", "River-stone hearth, antler chandelier & open bar inside the lodge"),
                }
            }
        };

        public int PreviewIndex { get; private set; }
        public string PreviewScene => SoloRules.Maps[Mathf.Clamp(PreviewIndex, 0, SoloRules.Maps.Length - 1)];
        public string SelectedScene { get; private set; }
        public MenuFlowMode FlowMode { get; private set; }
        public int CameraViewIndex { get; private set; }
        public bool TacticalMode { get; private set; }
        public bool Still { get; set; }
        public bool CanInteract => Instance == this && !_committing && PlayerMenuUI.HasInputFocus && !PlayerMenuUI.IsKeyboardOpen;

        private MainMenuUI _menu;
        private Canvas _canvas;
        private Camera _backgroundCamera;
        private bool _backgroundCameraEnabled;
        private Transform _content;
        private RawImage _backdropPreview, _heroImage, _miniRadarImage;
        private readonly RawImage[] _angleThumbs = new RawImage[3];
        private readonly Image[] _angleBorders = new Image[3];
        private Image _radarThumbBorder;
        private RectTransform _info, _rail, _controls, _shade, _heroFrame, _thumbStrip, _tacticalLegend, _tacticalCalloutLayer;
        private CanvasGroup _identityFade, _heroFade;
        private Text _venueBadge, _name, _variant, _flavor, _status, _intel, _zones, _count, _footer, _steps, _liveHeader;
        private Text _feedChipText, _weatherChipText, _captionTitle, _captionBody;
        private Image _feedDot;
        private Button _confirm, _secondaryFlowBtn1, _secondaryFlowBtn2, _back, _prevAngleButton, _nextAngleButton, _tacticalButton, _motionButton, _survivorButton;
        private readonly Button[] _camButtons = new Button[3];
        private readonly Button[] _cards = new Button[SoloRules.Maps.Length];
        private readonly RawImage[] _portraits = new RawImage[SoloRules.Maps.Length];
        private readonly Image[] _cardRules = new Image[SoloRules.Maps.Length];
        private readonly Text[] _cardStatus = new Text[SoloRules.Maps.Length];
        private readonly SurvivorSelectionCard[] _cardPresentation = new SurvivorSelectionCard[SoloRules.Maps.Length];

        private static readonly Dictionary<string, Texture2D> PreviewCache = new Dictionary<string, Texture2D>();
        private readonly Dictionary<string, Texture2D> _tacticalCache = new Dictionary<string, Texture2D>();
        private readonly List<UnityEngine.Object> _owned = new List<UnityEngine.Object>();

        private Action<string> _onConfirmed;
        private GameObject _previousSelection;
        private CursorLockMode _oldLock;
        private bool _oldCursor, _committing, _portrait, _previewInitialized;
        private float _revealTime, _viewRevealTime, _kenBurnsTime;
        private string _footerMode;
        private int _openedFrame, _width, _height;

        public static void Open(string currentScene = null, Action<string> onConfirmed = null)
        {
            if (IsOpen) return;
            ProjectHollywood.Ads.PostMatchAds.MenuIntent();
            var go = new GameObject("Map selection");
            var picker = go.AddComponent<MapSelectionUI>();
            Instance = picker;
            picker.FlowMode = MenuFlowMode.Standalone;
            picker._menu = FindAnyObjectByType<MainMenuUI>();
            picker._onConfirmed = onConfirmed;
            string initial = !string.IsNullOrEmpty(currentScene) && Array.IndexOf(SoloRules.Maps, currentScene) >= 0
                ? currentScene : SoloRules.Maps[0];
            picker.SelectedScene = initial;
            picker._previousSelection = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            picker._oldLock = Cursor.lockState;
            picker._oldCursor = Cursor.visible;
            picker._openedFrame = Time.frameCount;
            SceneManager.activeSceneChanged += picker.SceneChanged;
            NetworkPlayerCharacter.LocalPlayer?.StopLocalInputForMenu();
            try { picker.Build(Array.IndexOf(SoloRules.Maps, initial)); }
            catch (Exception error)
            {
                Debug.LogError("[MapSelection] Could not open map selection: " + error);
                picker.Dismiss();
                return;
            }
            AudioManager.Instance?.Play2D(SoundCue.UiClick);
        }

        public static void OpenFlow(MenuFlowMode mode, MainMenuUI menu)
        {
            if (IsOpen) Instance.Dismiss();
            ProjectHollywood.Ads.PostMatchAds.MenuIntent();
            var go = new GameObject("Map selection");
            var picker = go.AddComponent<MapSelectionUI>();
            Instance = picker;
            picker.FlowMode = mode;
            picker._menu = menu != null ? menu : FindAnyObjectByType<MainMenuUI>();
            string currentScene = mode == MenuFlowMode.Solo ? picker._menu?.SoloMapChoice
                : mode == MenuFlowMode.QuickPlay ? picker._menu?.QuickPlayScene
                : mode == MenuFlowMode.Hangout ? picker._menu?.HangoutScene
                : SoloRules.Maps[0];
            string initial = !string.IsNullOrEmpty(currentScene) && Array.IndexOf(SoloRules.Maps, currentScene) >= 0
                ? currentScene : SoloRules.Maps[0];
            picker.SelectedScene = initial;
            picker._previousSelection = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            picker._oldLock = Cursor.lockState;
            picker._oldCursor = Cursor.visible;
            picker._openedFrame = Time.frameCount;
            SceneManager.activeSceneChanged += picker.SceneChanged;
            NetworkPlayerCharacter.LocalPlayer?.StopLocalInputForMenu();
            try { picker.Build(Array.IndexOf(SoloRules.Maps, initial)); }
            catch (Exception error)
            {
                Debug.LogError("[MapSelection] Could not open map selection flow: " + error);
                picker.Dismiss();
                return;
            }
            AudioManager.Instance?.Play2D(SoundCue.UiClick);
        }

        public static Texture2D LoadPreviewTexture(string scene, int viewIndex = 0)
        {
            viewIndex = Mathf.Clamp(viewIndex, 0, 2);
            string key = $"{scene}_{viewIndex}";
            if (PreviewCache.TryGetValue(key, out var cached) && cached != null) return cached;
            var loaded = Resources.Load<Texture2D>("UI/MapPreviews/" + key);
            if (loaded == null && viewIndex != 0) loaded = Resources.Load<Texture2D>("UI/MapPreviews/" + scene + "_0");
            if (loaded != null)
            {
                PreviewCache[key] = loaded;
                return loaded;
            }
            var fallback = BuildFallbackPreviewTexture(scene, viewIndex);
            PreviewCache[key] = fallback;
            return fallback;
        }

        private void Build(int startIndex)
        {
            _canvas = UiFactory.EnsureCanvasAndEventSystem("MapSelectionCanvas");
            _canvas.transform.SetParent(transform, false);
            _canvas.sortingOrder = 150;
            if (EventSystem.current != null) EventSystem.current.sendNavigationEvents = true;

            if (MainMenuStage.Instance != null && MainMenuStage.Instance.stageCamera != null)
            {
                _backgroundCamera = MainMenuStage.Instance.stageCamera;
                _backgroundCameraEnabled = _backgroundCamera.enabled;
                _backgroundCamera.enabled = false;
            }

            UiFactory.CreatePanel(_canvas.transform, "SelectionBackdrop", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, HollywoodUiTheme.Ink);
            _backdropPreview = Raw(_canvas.transform, "MapAtmosphereStage", null, Vector2.zero, Vector2.one);
            _backdropPreview.color = new Color(.14f, .16f, .20f, .28f);
            _backdropPreview.raycastTarget = false;
            var bgFitter = _backdropPreview.gameObject.AddComponent<AspectRatioFitter>();
            bgFitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            bgFitter.aspectRatio = 16f / 9f;

            _content = SafeAreaFitter.ContentRoot(_canvas.transform);
            _shade = UiFactory.CreatePanel(_content, "SelectionSideShade", Vector2.zero, new Vector2(.315f, 1), Vector2.zero, Vector2.zero, new Color(.032f, .014f, .048f, .96f));
            _shade.GetComponent<Image>().raycastTarget = false;
            Rule(_shade, "SideShadeRightBorder", .990f, 0, 1f, 1f, HollywoodUiTheme.ChampagneBorder);

            var brand = Text(_content, "SelectionBrand", "FREAK OFF: THE GAME", .035f, .93f, .6f, .985f, 20, HollywoodUiTheme.Gold);
            HollywoodUiTheme.ApplyHeroTitleFont(brand);
            _liveHeader = Text(_content, "SelectionLive", "VIP VENUE SHOWCASE", .58f, .93f, .965f, .985f, 14, HollywoodUiTheme.Paper);
            _liveHeader.alignment = TextAnchor.MiddleRight;
            Rule(_content, "HeaderRule", .035f, .923f, .965f, .926f, HollywoodUiTheme.ChampagneBorder);
            _steps = Text(_content, "SelectionSteps", "BROWSE    ▸    <color=#F5D17A>PREVIEW VENUE</color>    ▸    LOCK IN", .035f, .852f, .68f, .912f, 15, HollywoodUiTheme.Muted);

            // Left Dossier Panel (After-Hours Velvet VIP editorial layout)
            _info = UiFactory.CreatePanel(_content, "MapIdentity", new Vector2(.035f, .305f), new Vector2(.295f, .838f), Vector2.zero, Vector2.zero, Color.clear);
            _info.GetComponent<Image>().raycastTarget = false;
            _identityFade = _info.gameObject.AddComponent<CanvasGroup>();
            _identityFade.blocksRaycasts = false;

            var badgePill = Rule(_info, "VenueBadgePill", 0f, .885f, 1f, .965f, HollywoodUiTheme.VelvetCard);
            HollywoodUiTheme.FramePanel(badgePill, HollywoodUiTheme.ChampagneBorder, .006f, .04f);
            _venueBadge = Text(badgePill, "VenueBadge", "", .04f, 0f, .96f, 1f, 13, HollywoodUiTheme.Gold);
            _venueBadge.alignment = TextAnchor.MiddleCenter;
            _venueBadge.fontStyle = FontStyle.Bold;

            _name = Text(_info, "MapName", "", 0, .63f, 1, .86f, 44, HollywoodUiTheme.Paper);
            HollywoodUiTheme.ApplyHeroTitleFont(_name);

            Rule(_info, "VenueGoldRule", 0f, .605f, 1f, .611f, HollywoodUiTheme.ChampagneBorder);
            Rule(_info, "VenueGoldDiamond", .0f, .602f, .18f, .614f, HollywoodUiTheme.Gold);

            _variant = Text(_info, "MapVariant", "", 0, .51f, 1, .59f, 16, HollywoodUiTheme.Gold);
            _variant.fontStyle = FontStyle.Bold;

            _flavor = Text(_info, "MapFlavor", "", 0, .275f, .99f, .495f, 15, new Color(.92f, .88f, .84f, 1f));
            HollywoodUiTheme.ApplyBodyFont(_flavor);
            _flavor.verticalOverflow = VerticalWrapMode.Overflow;

            var rulesPill = Rule(_info, "VenueRulesPill", 0f, .18f, 1f, .255f, new Color(.14f, .04f, .12f, .92f));
            HollywoodUiTheme.FramePanel(rulesPill, HollywoodUiTheme.CrimsonBorder, .006f, .04f);
            _status = Text(rulesPill, "MapSpecialRule", "", .03f, 0f, .97f, 1f, 12, HollywoodUiTheme.Paper);
            _status.alignment = TextAnchor.MiddleCenter;
            _status.fontStyle = FontStyle.Bold;

            var intelBox = Rule(_info, "VenueIntelCard", 0, .01f, 1, .16f, HollywoodUiTheme.VelvetCard);
            HollywoodUiTheme.FramePanel(intelBox, HollywoodUiTheme.ChampagneBorder, .005f, .025f);
            _intel = Text(intelBox, "MapLandmarkCounts", "", .04f, .50f, .96f, .93f, 12, HollywoodUiTheme.Gold);
            _intel.fontStyle = FontStyle.Bold;
            _zones = Text(intelBox, "MapKeyZones", "", .04f, .07f, .96f, .50f, 12, HollywoodUiTheme.Paper);
            HollywoodUiTheme.ApplyBodyFont(_zones);

            _count = Text(_content, "MapCount", "", .035f, .248f, .295f, .296f, 12, HollywoodUiTheme.Gold);
            _confirm = Button(_content, "LockInMapButton", "LOCK IN VENUE", .035f, .145f, .285f, .24f, Confirm, true);
            _confirm.GetComponentInChildren<Text>().resizeTextMaxSize = 21;

            if (FlowMode == MenuFlowMode.Solo)
            {
                _secondaryFlowBtn1 = Button(_content, "PracticeControlsBtn", "PRACTICE CONTROLS", .035f, .100f, .285f, .158f, () => LaunchFlowOption(1));
            }
            else if (FlowMode == MenuFlowMode.QuickPlay)
            {
                _secondaryFlowBtn1 = Button(_content, "HostRelayBtn", "HOST INTERNET", .035f, .100f, .156f, .158f, () => LaunchFlowOption(1));
                _secondaryFlowBtn2 = Button(_content, "HostLocalBtn", "HOST LAN", .164f, .100f, .285f, .158f, () => LaunchFlowOption(2));
            }
            else if (FlowMode == MenuFlowMode.Hangout)
            {
                _secondaryFlowBtn1 = Button(_content, "HostHangoutLanBtn", "SAME WI-FI", .035f, .100f, .113f, .158f, () => LaunchFlowOption(1));
                _secondaryFlowBtn2 = Button(_content, "JoinHangoutBtn", "JOIN FRIEND", .119f, .100f, .199f, .158f, () => LaunchFlowOption(2));
                // OPEN WORLD (HangoutWorldLayout): all four maps on one set of roads, hosted over the internet like the main button.
                Button(_content, "HostOpenWorldBtn", "OPEN WORLD", .205f, .100f, .285f, .158f, () => LaunchFlowOption(3));
            }

            _back = Button(_content, "MapBackButton", "BACK", .035f, .035f, .12f, .09f, Cancel);
            _footer = Text(_content, "SelectionFooter", "", .14f, .025f, .72f, .085f, 12, HollywoodUiTheme.Muted);
            _survivorButton = Button(_content, "OpenSurvivorSelectionButton", "", .735f, .035f, .965f, .09f, SwitchToSurvivorSelection);

            // Hero Cinema Viewport (right upper area, unobstructed widescreen frame below SelectionSteps)
            _heroFrame = UiFactory.CreatePanel(_content, "MapHeroFrame", new Vector2(.335f, .342f), new Vector2(.965f, .848f), Vector2.zero, Vector2.zero, new Color(.01f, .014f, .02f, 1f));
            _heroFrame.gameObject.AddComponent<RectMask2D>();
            _heroFrame.gameObject.AddComponent<ClickSurface>().onClick = () => { if (CanInteract) CycleAngle(1); };

            _heroFade = _heroFrame.gameObject.AddComponent<CanvasGroup>();
            var heroHolder = UiFactory.CreatePanel(_heroFrame, "HeroImageHolder", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, Color.clear);
            heroHolder.GetComponent<Image>().raycastTarget = false;
            _heroImage = Raw(heroHolder, "MapHeroImage", null, Vector2.zero, Vector2.one);
            _heroImage.raycastTarget = false;
            var heroFitter = _heroImage.gameObject.AddComponent<AspectRatioFitter>();
            heroFitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            heroFitter.aspectRatio = 16f / 9f;

            // Dynamic Tactical Zone Callout Layer (active when TacticalMode == true)
            _tacticalCalloutLayer = UiFactory.CreatePanel(_heroFrame, "TacticalCalloutLayer", new Vector2(0f, .21f), new Vector2(1f, .80f), Vector2.zero, Vector2.zero, Color.clear);
            _tacticalCalloutLayer.GetComponent<Image>().raycastTarget = false;
            _tacticalCalloutLayer.gameObject.SetActive(false);

            // Top & bottom cinema vignette bars inside Hero Frame
            Rule(_heroFrame, "HeroTopShade", 0, .88f, 1, 1, new Color(.025f, .010f, .038f, .76f));
            Rule(_heroFrame, "HeroBottomShade", 0, 0, 1, .21f, new Color(.025f, .010f, .038f, .92f));

            // Top-left VIP Scene Caption Pill (Champagne Gold framed)
            var feedChip = Rule(_heroFrame, "HeroFeedChip", .02f, .895f, .52f, .972f, HollywoodUiTheme.VelvetCard);
            HollywoodUiTheme.FramePanel(feedChip, HollywoodUiTheme.ChampagneBorder, .005f, .04f);
            _feedDot = Rule(feedChip, "FeedDot", .025f, .36f, .042f, .64f, HollywoodUiTheme.Gold).GetComponent<Image>();
            _feedChipText = Text(feedChip, "FeedChipText", "", .062f, 0, .97f, 1, 13, HollywoodUiTheme.Paper);
            _feedChipText.fontStyle = FontStyle.Bold;

            // Top-right Atmosphere & Time Chip (Champagne Gold framed)
            var weatherChip = Rule(_heroFrame, "HeroWeatherChip", .58f, .895f, .98f, .972f, HollywoodUiTheme.VelvetCard);
            HollywoodUiTheme.FramePanel(weatherChip, HollywoodUiTheme.ChampagneBorder, .005f, .04f);
            _weatherChipText = Text(weatherChip, "WeatherChipText", "", .04f, 0, .96f, 1, 12, HollywoodUiTheme.Gold);
            _weatherChipText.alignment = TextAnchor.MiddleRight;
            _weatherChipText.fontStyle = FontStyle.Bold;

            // Bottom-left Camera Angle Caption
            _captionTitle = Text(_heroFrame, "HeroCaptionTitle", "", .025f, .105f, .51f, .195f, 17, HollywoodUiTheme.Gold);
            HollywoodUiTheme.ApplyHeroTitleFont(_captionTitle);
            _captionBody = Text(_heroFrame, "HeroCaptionBody", "", .025f, .02f, .51f, .105f, 13, HollywoodUiTheme.Paper);
            HollywoodUiTheme.ApplyBodyFont(_captionBody);

            // Bottom-right 4-Slot Strip inside Hero Frame: VIEW 1..3 + FLOOR MAP
            _thumbStrip = UiFactory.CreatePanel(_heroFrame, "AngleThumbStrip", new Vector2(.53f, .022f), new Vector2(.98f, .19f), Vector2.zero, Vector2.zero, Color.clear);
            _thumbStrip.GetComponent<Image>().raycastTarget = false;
            const float slotSpan = .235f, slotGap = .02f;
            for (int v = 0; v < 3; v++)
            {
                int viewIdx = v;
                float tx0 = v * (slotSpan + slotGap), tx1 = tx0 + slotSpan;
                var slot = Rule(_thumbStrip, "AngleSlot_" + v, tx0, 0, tx1, 1, HollywoodUiTheme.VelvetCard);
                slot.GetComponent<Image>().raycastTarget = true;
                slot.gameObject.AddComponent<RectMask2D>();
                slot.gameObject.AddComponent<ClickSurface>().onClick = () => { if (CanInteract) SetCameraView(viewIdx); };
                _angleThumbs[v] = Raw(slot, "AngleThumb_" + v, null, Vector2.zero, Vector2.one);
                _angleThumbs[v].raycastTarget = false;
                var tf = _angleThumbs[v].gameObject.AddComponent<AspectRatioFitter>();
                tf.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
                tf.aspectRatio = 16f / 9f;
                Rule(slot, "AngleLabelShade_" + v, 0, .64f, 1, 1, new Color(.035f, .014f, .052f, .84f));
                _angleBorders[v] = Rule(slot, "AngleActiveBar_" + v, 0, 0, 1, .12f, HollywoodUiTheme.Gold).GetComponent<Image>();
                var camTag = Text(slot, "AngleLabel_" + v, $"VIEW {v + 1}", .08f, .64f, .92f, .98f, 10, HollywoodUiTheme.Paper);
                camTag.fontStyle = FontStyle.Bold;
            }

            // 4th Slot: Docked Floor Blueprint Card
            float rx0 = 3 * (slotSpan + slotGap), rx1 = 1f;
            var radarSlot = Rule(_thumbStrip, "MiniRadarCard", rx0, 0, rx1, 1, HollywoodUiTheme.VelvetCard);
            radarSlot.GetComponent<Image>().raycastTarget = true;
            radarSlot.gameObject.AddComponent<RectMask2D>();
            radarSlot.gameObject.AddComponent<ClickSurface>().onClick = () => { if (CanInteract) ToggleTacticalMode(); };
            _miniRadarImage = Raw(radarSlot, "MiniRadarImage", null, Vector2.zero, Vector2.one);
            _miniRadarImage.raycastTarget = false;
            Rule(radarSlot, "MiniRadarHeader", 0, .64f, 1, 1, new Color(.035f, .014f, .052f, .88f));
            var radarTitle = Text(radarSlot, "MiniRadarTitle", "MAP", .08f, .64f, .92f, .98f, 10, HollywoodUiTheme.Gold);
            radarTitle.fontStyle = FontStyle.Bold;
            _radarThumbBorder = Rule(radarSlot, "MiniRadarBottomEdge", 0, 0, 1, .12f, HollywoodUiTheme.Gold).GetComponent<Image>();

            // Tactical Legend Bar (visible when TacticalMode is expanded)
            _tacticalLegend = Rule(_heroFrame, "TacticalLegendBar", .02f, .815f, .98f, .875f, HollywoodUiTheme.VelvetCard);
            HollywoodUiTheme.FramePanel(_tacticalLegend, HollywoodUiTheme.ChampagneBorder, .003f, .04f);
            Text(_tacticalLegend, "TacticalLegendText",
                "<color=#F5D17A>◎ STARLINK</color>     <color=#FAF2E6>● EVIDENCE</color>     <color=#FF3B7F>◆ 360 DEAL TABLE</color>     <color=#64E1FF>▲ ARSENAL CACHE</color>     <color=#8EE59B>■ ESCAPE GATES (4)</color>",
                .025f, 0, .86f, 1, 11, HollywoodUiTheme.Paper);
            var compass = Text(_tacticalLegend, "TacticalCompass", "ESTATE BLUEPRINT  ▲", .86f, 0, .98f, 1, 11, HollywoodUiTheme.Gold);
            compass.alignment = TextAnchor.MiddleRight;
            compass.fontStyle = FontStyle.Bold;
            _tacticalLegend.gameObject.SetActive(false);

            // Outer frame Champagne Gold & Velvet Crimson border lines
            Rule(_heroFrame, "HeroBorderTop", 0, .992f, 1, 1, HollywoodUiTheme.ChampagneBorder);
            Rule(_heroFrame, "HeroBorderBottom", 0, 0, 1, .008f, HollywoodUiTheme.Gold);
            Rule(_heroFrame, "HeroBorderLeft", 0, 0, .004f, 1, HollywoodUiTheme.ChampagneBorder);
            Rule(_heroFrame, "HeroBorderRight", .996f, 0, 1, 1, HollywoodUiTheme.ChampagneBorder);

            // Control Bar
            _controls = UiFactory.CreatePanel(_content, "MapControls", new Vector2(.335f, .295f), new Vector2(.965f, .334f), Vector2.zero, Vector2.zero, Color.clear);
            _controls.GetComponent<Image>().raycastTarget = false;
            Text(_controls, "InspectHint", "ESTATE VIEWS", 0, 0, .18f, 1, 12, HollywoodUiTheme.Gold);
            _prevAngleButton = Button(_controls, "PrevMapAngleButton", "◄", .19f, 0, .25f, 1, () => CycleAngle(-1));
            _nextAngleButton = Button(_controls, "NextMapAngleButton", "►", .26f, 0, .32f, 1, () => CycleAngle(1));
            for (int c = 0; c < 3; c++)
            {
                int idx = c;
                float cx0 = .34f + c * .11f;
                _camButtons[c] = Button(_controls, "MapCamButton_" + c, $"VIEW {c + 1}", cx0, 0, cx0 + .10f, 1, () => SetCameraView(idx));
            }
            _tacticalButton = Button(_controls, "MapTacticalButton", "BLUEPRINT: OFF", .68f, 0, .83f, 1, ToggleTacticalMode);
            _motionButton = Button(_controls, "MapMotionButton", "MOTION: ON", .85f, 0, 1, 1, () =>
            {
                Still = !Still;
                PlayerPrefs.SetInt("ph.map.preview.still", Still ? 1 : 0);
                PlayerPrefs.Save();
                RefreshMotion();
            });

            // Bottom 4-Card Venue Roster Rail (mirrors SurvivorRoster at y = .095..0.285 in SurvivorSelectionUI)
            _rail = UiFactory.CreatePanel(_content, "MapRoster", new Vector2(.335f, .095f), new Vector2(.965f, .285f), Vector2.zero, Vector2.zero, Color.clear);
            _rail.GetComponent<Image>().raycastTarget = false;
            for (int i = 0; i < _cards.Length; i++) BuildCard(i);

            Still = PlayerPrefs.GetInt("ph.map.preview.still", 0) == 1;
            RefreshMotion();
            Layout();
            Preview(Mathf.Clamp(startIndex, 0, _cards.Length - 1), false);
            _identityFade.alpha = 1f;
            _heroFade.alpha = 1f;
            _menu?.SyncFlowRoots();
            UiNavigation.Wire(_canvas.transform, "MapCard_" + PreviewIndex, byLayout: true);
        }

        private void BuildCard(int index)
        {
            int count = _cards.Length;
            float gap = .018f, width = (1 - gap * (count - 1)) / count;
            float x = index * (width + gap);
            string scene = SoloRules.Maps[index];
            var dossier = DossierFor(scene);
            var button = Button(_rail, "MapCard_" + index, "", x, 0, x + width, 1, () => Preview(index));
            _cards[index] = button;

            var window = Rule(button.transform, "PortraitWindow", .015f, .34f, .985f, .985f, HollywoodUiTheme.Ink);
            window.gameObject.AddComponent<RectMask2D>();
            var portrait = Raw(window, "MapPortrait_" + index, LoadPreviewTexture(scene, 0), Vector2.zero, Vector2.one);
            _portraits[index] = portrait;
            portrait.raycastTarget = false;
            var fitter = portrait.gameObject.AddComponent<AspectRatioFitter>();
            fitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            fitter.aspectRatio = 16f / 9f;

            Rule(button.transform, "PortraitCaptionShade", 0, 0, 1, .40f, new Color(.042f, .018f, .064f, .98f));
            Rule(button.transform, "PortraitGoldLine", 0, .395f, 1, .405f, HollywoodUiTheme.ChampagneBorder);
            var cardTitle = Text(button.transform, "RosterName", dossier.title, .05f, .19f, .96f, .38f, 15, HollywoodUiTheme.Paper);
            HollywoodUiTheme.ApplyHeroTitleFont(cardTitle);
            _cardStatus[index] = Text(button.transform, "RosterStatus", "", .05f, .025f, .95f, .18f, 11, HollywoodUiTheme.Muted);
            _cardRules[index] = Rule(button.transform, "SelectedRule", 0, .96f, 1, 1, Color.clear).GetComponent<Image>();

            var numChip = Rule(button.transform, "PortraitNumberChip", .05f, .79f, .24f, .94f, HollywoodUiTheme.VelvetCard);
            var numText = Text(numChip, "PortraitNumberText", $"0{index + 1}", .08f, 0, .92f, 1, 10, HollywoodUiTheme.Gold);
            numText.alignment = TextAnchor.MiddleCenter;

            var badge = Rule(button.transform, "PortraitBadge", .42f, .79f, .95f, .94f, HollywoodUiTheme.VelvetCard);
            var badgeText = Text(badge, "PortraitBadgeText", "", .06f, 0, .94f, 1, 10);
            badgeText.alignment = TextAnchor.MiddleCenter;

            var frame = new[]
            {
                Rule(button.transform, "FocusTop", 0, .985f, 1, 1, Color.clear).GetComponent<Image>(),
                Rule(button.transform, "FocusBottom", 0, 0, 1, .015f, Color.clear).GetComponent<Image>(),
                Rule(button.transform, "FocusLeft", 0, 0, .01f, 1, Color.clear).GetComponent<Image>(),
                Rule(button.transform, "FocusRight", .99f, 0, 1, 1, Color.clear).GetComponent<Image>()
            };
            _cardPresentation[index] = button.gameObject.AddComponent<SurvivorSelectionCard>();
            _cardPresentation[index].Initialize(frame, badgeText);
        }

        public void Preview(int index, bool sound = true)
        {
            if (_committing) return;
            int count = SoloRules.Maps.Length;
            index = ((index % count) + count) % count;
            if (_previewInitialized && index == PreviewIndex) return;
            PreviewIndex = index;
            _previewInitialized = true;
            CameraViewIndex = 0;
            _revealTime = 0;
            _viewRevealTime = 0;
            _identityFade.alpha = Still ? 1f : .84f;
            if (_cards[PreviewIndex] != null) EventSystem.current?.SetSelectedGameObject(_cards[PreviewIndex].gameObject);
            if (sound) AudioManager.Instance?.Play2D(SoundCue.UiClick);
            Refresh();
        }

        public void CycleAngle(int delta)
        {
            SetCameraView((CameraViewIndex + delta + 3) % 3);
        }

        public void SetCameraView(int viewIndex, bool sound = true)
        {
            if (_committing) return;
            viewIndex = Mathf.Clamp(viewIndex, 0, 2);
            if (CameraViewIndex == viewIndex && !TacticalMode) return;
            CameraViewIndex = viewIndex;
            if (TacticalMode) TacticalMode = false;
            _viewRevealTime = 0;
            if (sound) AudioManager.Instance?.Play2D(SoundCue.UiClick);
            RefreshHeroView();
        }

        public void ToggleTacticalMode()
        {
            if (_committing) return;
            TacticalMode = !TacticalMode;
            _viewRevealTime = 0;
            AudioManager.Instance?.Play2D(SoundCue.UiClick);
            RefreshHeroView();
        }

        private void Refresh()
        {
            string scene = PreviewScene;
            var dossier = DossierFor(scene);
            var landmarks = MapLandmarks.For(scene);

            _venueBadge.text = dossier.badge;
            _name.text = dossier.title;
            _variant.text = dossier.subtitle;
            _flavor.text = dossier.flavor;
            _status.text = dossier.rules;

            int phones = landmarks?.phones?.Length ?? 0;
            int stashes = landmarks?.stashes?.Length ?? 0;
            int tables = landmarks?.dealTables?.Length ?? 0;
            _intel.text = $"★  {phones} STARLINK SPOTS     ·     {stashes} EVIDENCE SPOTS     ·     {tables} DEAL TABLES";
            string zoneNames = landmarks?.places != null && landmarks.places.Length > 0
                ? string.Join("  ·  ", landmarks.places.Take(5).Select(p => p.label))
                : "Main House  ·  Pool Terrace  ·  Streets";
            _zones.text = "HOTSPOTS:  " + zoneNames;

            bool isCurrentPick = scene == SelectedScene;
            string survivorName = SurvivorCharacters.Name(PlayerProgress.PlayableSurvivor);
            int bracket = survivorName.IndexOf(" (");
            if (bracket >= 0) survivorName = survivorName.Substring(0, bracket);

            _confirm.interactable = !_committing;
            if (FlowMode == MenuFlowMode.Solo && _menu != null)
            {
                _steps.text = "1. GUEST LIST     ▸     <color=#F5D17A>2. THE VENUE</color>     ▸     3. START SOLO PARTY";
                if (_liveHeader != null) _liveHeader.text = "SOLO PARTY  ·  VENUE SELECT";
                _count.text = $"{_menu.SoloRoleSummary().ToUpperInvariant()}  ·  {_menu.SoloDifficultyChoice.ToString().ToUpperInvariant()}  ·  {_menu.SoloGuestsSummary().ToUpperInvariant()}\n{_menu.SoloBestSummary().Replace('\n', ' ')}";
                _confirm.GetComponentInChildren<Text>().text = $"START SOLO  ·  {dossier.title}";
                _survivorButton.GetComponentInChildren<Text>().text = _menu.SoloRoleChoice == SoloRole.Hunter
                    ? "< STEP 1: P. DIDDY (HUNTER)"
                    : $"< STEP 1: {survivorName.ToUpperInvariant()}";
            }
            else if (FlowMode == MenuFlowMode.QuickPlay && _menu != null)
            {
                _steps.text = "1. VIP CHECK-IN     ▸     <color=#F5D17A>2. THE VENUE</color>     ▸     3. ENTER PARTY";
                if (_liveHeader != null) _liveHeader.text = "QUICK PLAY  ·  VENUE SELECT";
                _count.text = $"ROLE: {_menu.QuickPlayRoleSummary().ToUpperInvariant()}  ·  {_menu.QuickPlayOpponentSummary()}";
                _confirm.GetComponentInChildren<Text>().text = "FIND A MATCH (INTERNET)";
                _survivorButton.GetComponentInChildren<Text>().text = _menu.QuickPlayRoleChoice == PlayerRole.Hunter
                    ? "< STEP 1: P. DIDDY (HUNTER)"
                    : $"< STEP 1: {survivorName.ToUpperInvariant()}";
            }
            else if (FlowMode == MenuFlowMode.Hangout)
            {
                _steps.text = "1. GUEST CHECK-IN     ▸     <color=#F5D17A>2. THE VENUE</color>     ▸     3. OPEN HANGOUT";
                if (_liveHeader != null) _liveHeader.text = "VIP HANGOUT  ·  VENUE SELECT";
                _count.text = "CHILL MODE  ·  NO DIDDY  ·  NO CLOCK  ·  PRIVATE VOICE ROOM";
                _confirm.GetComponentInChildren<Text>().text = "HOST HANGOUT (INTERNET)";
                _survivorButton.GetComponentInChildren<Text>().text = $"< STEP 1: {survivorName.ToUpperInvariant()}";
            }
            else
            {
                _steps.text = "BROWSE    ▸    <color=#F5D17A>PREVIEW VENUE</color>    ▸    LOCK IN";
                if (_liveHeader != null) _liveHeader.text = "VIP VENUE SHOWCASE";
                _count.text = isCurrentPick ? "CURRENTLY SELECTED VENUE  ·  4 ESTATES" : $"ESTATE {PreviewIndex + 1} OF {SoloRules.Maps.Length}  ·  READY TO HOST";
                _confirm.GetComponentInChildren<Text>().text = "LOCK IN " + dossier.title;
                _survivorButton.GetComponentInChildren<Text>().text = $"SURVIVOR: {survivorName.ToUpperInvariant()}  >";
            }

            for (int i = 0; i < _cards.Length; i++)
            {
                var d = DossierFor(SoloRules.Maps[i]);
                bool picked = SoloRules.Maps[i] == SelectedScene;
                _cardRules[i].color = i == PreviewIndex ? HollywoodUiTheme.Gold : Color.clear;
                _cardStatus[i].text = i == PreviewIndex ? "ON SCREEN" : picked ? "YOUR VENUE" : d.subtitle.Split('—')[0].Trim();
                _cardStatus[i].color = i == PreviewIndex ? HollywoodUiTheme.Gold : picked ? HollywoodUiTheme.Coral : HollywoodUiTheme.Muted;
                _cardPresentation[i].Show(i == PreviewIndex, picked, true);
            }

            for (int v = 0; v < 3; v++)
                _angleThumbs[v].texture = LoadPreviewTexture(scene, v);

            _miniRadarImage.texture = GetTacticalTexture(scene);
            RebuildTacticalCallouts(scene);
            RefreshHeroView();
            UiNavigation.Wire(_canvas.transform, focus: false, byLayout: true);
        }

        private void RebuildTacticalCallouts(string scene)
        {
            if (_tacticalCalloutLayer == null) return;
            for (int i = _tacticalCalloutLayer.childCount - 1; i >= 0; i--)
                Destroy(_tacticalCalloutLayer.GetChild(i).gameObject);

            var map = MapLandmarks.For(scene) ?? MapLandmarks.Detroit;
            GetMapBounds(scene, out float minX, out float maxX, out float minZ, out float maxZ);
            if (map.places == null) return;

            foreach (var (label, pos) in map.places)
            {
                float u = Mathf.Clamp(Mathf.InverseLerp(minX, maxX, pos.x), .08f, .92f);
                float v = Mathf.Clamp(Mathf.InverseLerp(minZ, maxZ, pos.z), .08f, .90f);
                var pill = Rule(_tacticalCalloutLayer, "ZonePin_" + label, Mathf.Max(.02f, u - .085f), Mathf.Max(.02f, v - .038f), Mathf.Min(.98f, u + .085f), Mathf.Min(.98f, v + .038f), new Color(.012f, .020f, .030f, .86f));
                Rule(pill, "PinTop", 0, .88f, 1, 1, HollywoodUiTheme.Gold);
                var t = Text(pill, "PinText", label, .05f, 0, .95f, .88f, 10, HollywoodUiTheme.Paper);
                t.alignment = TextAnchor.MiddleCenter;
                t.fontStyle = FontStyle.Bold;
            }
        }

        private void RefreshHeroView()
        {
            string scene = PreviewScene;
            var dossier = DossierFor(scene);
            var view = dossier.views[Mathf.Clamp(CameraViewIndex, 0, dossier.views.Length - 1)];

            _backdropPreview.texture = LoadPreviewTexture(scene, CameraViewIndex);
            _heroImage.texture = TacticalMode ? GetTacticalTexture(scene) : LoadPreviewTexture(scene, CameraViewIndex);
            _feedChipText.text = TacticalMode ? $"ESTATE FLOOR BLUEPRINT  —  {dossier.title}" : view.label;
            _weatherChipText.text = dossier.weather;
            _captionTitle.text = TacticalMode ? $"{dossier.title}  —  PARTY FLOOR & HOTSPOTS" : view.label;
            _captionBody.text = TacticalMode ? "Starlink spots, evidence spots, 360 Deal tables & escape gates." : view.caption;

            _tacticalLegend.gameObject.SetActive(TacticalMode);
            _tacticalCalloutLayer.gameObject.SetActive(TacticalMode);
            _tacticalButton.GetComponentInChildren<Text>().text = TacticalMode ? "BLUEPRINT: ON" : "BLUEPRINT: OFF";
            PaintMode(_tacticalButton, TacticalMode);
            if (_radarThumbBorder != null)
                _radarThumbBorder.color = TacticalMode ? HollywoodUiTheme.Coral : HollywoodUiTheme.Gold;

            for (int c = 0; c < 3; c++)
            {
                bool active = !TacticalMode && c == CameraViewIndex;
                PaintMode(_camButtons[c], active);
                _angleBorders[c].color = active ? HollywoodUiTheme.Gold : new Color(1, 1, 1, .16f);
            }
        }

        public void Confirm()
        {
            if (_committing) return;
            _committing = true;
            SelectedScene = PreviewScene;
            _confirm.interactable = false;
            _confirm.GetComponentInChildren<Text>().text = FlowMode != MenuFlowMode.Standalone ? "LAUNCHING MATCH..." : "VENUE LOCKED IN";
            _steps.text = FlowMode != MenuFlowMode.Standalone
                ? "STEP 1: LOCKED IN    —    STEP 2: LOCKED IN    —    <color=#E85738>LAUNCHING</color>"
                : "BROWSE    —    PREVIEW VENUE    —    <color=#E85738>LOCKED IN</color>";
            foreach (var button in _canvas.GetComponentsInChildren<Button>()) button.interactable = false;
            AudioManager.Instance?.Play2D(SoundCue.ItemPickup);
            StartCoroutine(FinishConfirmation(0));
        }

        private void LaunchFlowOption(int option)
        {
            if (_committing) return;
            _committing = true;
            SelectedScene = PreviewScene;
            foreach (var button in _canvas.GetComponentsInChildren<Button>()) button.interactable = false;
            AudioManager.Instance?.Play2D(SoundCue.ItemPickup);
            StartCoroutine(FinishConfirmation(option));
        }

        private IEnumerator FinishConfirmation(int flowOption)
        {
            float wait = Still ? .10f : (FlowMode != MenuFlowMode.Standalone ? .22f : .45f);
            yield return new WaitForSecondsRealtime(wait);
            var confirmed = _onConfirmed;
            _onConfirmed = null;
            string chosen = SelectedScene;
            var flow = FlowMode;
            var menu = _menu;
            Dismiss();
            confirmed?.Invoke(chosen);
            if (flow == MenuFlowMode.Solo && menu != null)
                menu.LaunchSoloFromFlow(chosen, practice: flowOption == 1);
            else if (flow == MenuFlowMode.QuickPlay && menu != null)
            {
                if (flowOption == 1) menu.LaunchHostRelayFromFlow(chosen);
                else if (flowOption == 2) menu.LaunchHostLocalFromFlow(chosen);
                else menu.LaunchQuickMatchFromFlow(chosen);
            }
            else if (flow == MenuFlowMode.Hangout && menu != null)
            {
                if (flowOption == 1) menu.LaunchHangoutLanFromFlow(chosen);
                else if (flowOption == 2) menu.OpenJoinFromFlow();
                else if (flowOption == 3) menu.LaunchHangoutInternetFromFlow(HangoutWorldLayout.Scene);
                else menu.LaunchHangoutInternetFromFlow(chosen);
            }
        }

        private void SaveFlowSceneSelection(string chosen)
        {
            if (_menu == null) return;
            if (FlowMode == MenuFlowMode.Solo) _menu.SoloMapChoice = chosen;
            else if (FlowMode == MenuFlowMode.QuickPlay) _menu.QuickPlayScene = chosen;
            else if (FlowMode == MenuFlowMode.Hangout) _menu.HangoutScene = chosen;
        }

        private void SwitchToSurvivorSelection()
        {
            if (_committing) return;
            SelectedScene = PreviewScene;
            SaveFlowSceneSelection(SelectedScene);
            var confirmed = _onConfirmed;
            _onConfirmed = null;
            string chosen = SelectedScene;
            var prev = _previousSelection;
            var flow = FlowMode;
            var menu = _menu;
            Dismiss();
            confirmed?.Invoke(chosen);
            if (flow != MenuFlowMode.Standalone && menu != null)
            {
                SurvivorSelectionUI.OpenFlow(flow, menu);
                return;
            }
            SurvivorSelectionUI.Open(() =>
            {
                if (prev != null && prev.activeInHierarchy && EventSystem.current != null)
                    EventSystem.current.SetSelectedGameObject(prev);
            });
        }

        public void Cancel()
        {
            if (_committing) return;
            AudioManager.Instance?.Play2D(SoundCue.UiClick);
            SaveFlowSceneSelection(PreviewScene);
            var flow = FlowMode;
            var menu = _menu;
            Dismiss();
            if (flow != MenuFlowMode.Standalone && menu != null)
                SurvivorSelectionUI.OpenFlow(flow, menu);
        }

        private void Dismiss()
        {
            if (Instance != this) return;
            Instance = null;
            _dismissedThroughFrame = Time.frameCount + 1;
            if (_canvas != null) _canvas.gameObject.SetActive(false);
            RestoreBackground();
            Cursor.lockState = _oldLock;
            Cursor.visible = _oldCursor;
            _menu?.SyncFlowRoots();
            if (_previousSelection != null && _previousSelection.activeInHierarchy && EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(_previousSelection);
            Destroy(gameObject);
        }

        private void SceneChanged(Scene previous, Scene next) => Dismiss();

        private void Update()
        {
            if (Instance != this) return;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = !GameControls.UsingController;
            float dt = Time.unscaledDeltaTime;
            _revealTime += dt;
            _viewRevealTime += dt;
            _kenBurnsTime += Still ? 0f : dt;
            _identityFade.alpha = Still ? 1f : Mathf.Lerp(.84f, 1f, Mathf.SmoothStep(0f, 1f, _revealTime / .10f));
            _heroFade.alpha = Still ? 1f : Mathf.Lerp(.90f, 1f, Mathf.SmoothStep(0f, 1f, _viewRevealTime / .08f));

            // Subtle Ken Burns camera drift on the hero image when Motion is enabled
            if (_heroImage != null)
            {
                if (Still || TacticalMode)
                {
                    _heroImage.rectTransform.localScale = Vector3.one;
                    _heroImage.rectTransform.anchoredPosition = Vector2.zero;
                }
                else
                {
                    float s = 1.032f + Mathf.Sin(_kenBurnsTime * .38f) * .020f;
                    _heroImage.rectTransform.localScale = new Vector3(s, s, 1f);
                    _heroImage.rectTransform.anchoredPosition = new Vector2(Mathf.Sin(_kenBurnsTime * .27f) * 9f, Mathf.Cos(_kenBurnsTime * .21f) * 5f);
                }
            }

            if (_feedDot != null)
                _feedDot.color = new Color(HollywoodUiTheme.Gold.r, HollywoodUiTheme.Gold.g, HollywoodUiTheme.Gold.b,
                    Still ? 1f : (Mathf.Repeat(Time.unscaledTime * 1.2f, 1f) < .65f ? 1f : .45f));

            if (_width != Screen.width || _height != Screen.height) Layout();
            if (!PlayerMenuUI.HasInputFocus || PlayerMenuUI.IsKeyboardOpen || _openedFrame == Time.frameCount) return;
            if (GameControls.BackPressed && !_committing) { Cancel(); return; }
            if (_committing) return;

            var pad = Gamepad.current;
            if (pad != null)
            {
                if (pad.leftShoulder.wasPressedThisFrame) FocusPreview(PreviewIndex - 1);
                if (pad.rightShoulder.wasPressedThisFrame) FocusPreview(PreviewIndex + 1);
                if (pad.buttonWest.wasPressedThisFrame) CycleAngle(1);
                if (pad.buttonNorth.wasPressedThisFrame) ToggleTacticalMode();
            }

            var selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            for (int i = 0; i < _cards.Length; i++)
                if (selected == _cards[i].gameObject && i != PreviewIndex) { Preview(i); break; }

            UiNavigation.RestoreFocus(_canvas.transform, "MapCard_" + PreviewIndex, byLayout: true);

            string mode = GameControls.UsingController ? (GameControls.PlayStation ? "ps" : "pad") : PhoneHudLayout.Compact ? "touch" : "mouse";
            if (mode != _footerMode)
            {
                _footerMode = mode;
                _footer.text = GameControls.UsingController
                    ? $"{GameControls.LB} / {GameControls.RB}  VENUE     {GameControls.West}  CAMERA     {GameControls.North}  TACTICAL     {GameControls.South}  LOCK IN     {GameControls.East}  BACK"
                    : PhoneHudLayout.Compact
                        ? "TAP A VENUE  ·  TAP PHOTO TO SWITCH CAMERA  ·  LOCK IN TO CONFIRM"
                        : "BROWSE VENUES  ·  CLICK PHOTO OR CAM 1-3 FOR ANGLES  ·  TACTICAL FOR LANDMARK MAP";
            }
        }

        private void FocusPreview(int index)
        {
            Preview(index);
            EventSystem.current?.SetSelectedGameObject(_cards[PreviewIndex].gameObject);
        }

        private void RefreshMotion()
        {
            _motionButton.GetComponentInChildren<Text>().text = Still ? "MOTION: OFF" : "MOTION: ON";
            PaintMode(_motionButton, !Still);
        }

        private static void PaintMode(Button button, bool active)
        {
            if (button == null) return;
            var colors = button.colors;
            colors.normalColor = active ? new Color(.44f, .08f, .24f, 1f) : HollywoodUiTheme.ButtonInk;
            button.colors = colors;
        }

        private void Layout() => Layout(Screen.width, Screen.height);

        private void Layout(int viewWidth, int viewHeight)
        {
            _width = viewWidth;
            _height = viewHeight;
            _portrait = _width < _height * 1.25f;
            if (_identityFade != null) _identityFade.alpha = 1f;
            if (_heroFade != null) _heroFade.alpha = 1f;

            if (!_portrait)
            {
                bool flow = FlowMode != MenuFlowMode.Standalone;
                Bounds(_shade, 0, 0, .315f, 1);
                Bounds(_info, .035f, .305f, .295f, .835f);
                Bounds(_confirm.GetComponent<RectTransform>(), .035f, flow ? .166f : .145f, .285f, flow ? .242f : .24f);
                Bounds(_count.rectTransform, .035f, .248f, .295f, .295f);
                if (_secondaryFlowBtn1 != null && _secondaryFlowBtn2 != null)
                {
                    Bounds(_secondaryFlowBtn1.GetComponent<RectTransform>(), .035f, .100f, .156f, .156f);
                    Bounds(_secondaryFlowBtn2.GetComponent<RectTransform>(), .164f, .100f, .285f, .156f);
                }
                else if (_secondaryFlowBtn1 != null)
                {
                    Bounds(_secondaryFlowBtn1.GetComponent<RectTransform>(), .035f, .100f, .285f, .156f);
                }
                Bounds(_heroFrame, .335f, .342f, .965f, .848f);
                Bounds(_controls, .335f, .295f, .965f, .334f);
                Bounds(_rail, .335f, .095f, .965f, .285f);
                Bounds(_captionTitle.rectTransform, .025f, .10f, .51f, .19f);
                Bounds(_captionBody.rectTransform, .025f, .02f, .51f, .10f);
                Bounds(_thumbStrip, .53f, .022f, .98f, .19f);
                _controls.Find("InspectHint").gameObject.SetActive(true);
                Bounds(_prevAngleButton.GetComponent<RectTransform>(), .19f, 0, .25f, 1);
                Bounds(_nextAngleButton.GetComponent<RectTransform>(), .26f, 0, .32f, 1);
                for (int c = 0; c < 3; c++) Bounds(_camButtons[c].GetComponent<RectTransform>(), .34f + c * .11f, 0, .44f + c * .11f, 1);
                Bounds(_tacticalButton.GetComponent<RectTransform>(), .68f, 0, .83f, 1);
                Bounds(_motionButton.GetComponent<RectTransform>(), .85f, 0, 1, 1);
                UiNavigation.Wire(_canvas.transform, focus: false, byLayout: true);
                return;
            }
            Bounds(_shade, 0, 0, .43f, 1);
            Bounds(_info, .035f, .37f, .40f, .82f);
            Bounds(_confirm.GetComponent<RectTransform>(), .035f, FlowMode != MenuFlowMode.Standalone ? .285f : .265f, .40f, .335f);
            Bounds(_count.rectTransform, .035f, .34f, .42f, .368f);
            if (_secondaryFlowBtn1 != null && _secondaryFlowBtn2 != null)
            {
                Bounds(_secondaryFlowBtn1.GetComponent<RectTransform>(), .035f, .238f, .212f, .278f);
                Bounds(_secondaryFlowBtn2.GetComponent<RectTransform>(), .223f, .238f, .40f, .278f);
            }
            else if (_secondaryFlowBtn1 != null)
            {
                Bounds(_secondaryFlowBtn1.GetComponent<RectTransform>(), .035f, .238f, .40f, .278f);
            }
            Bounds(_heroFrame, .445f, .335f, .965f, .89f);
            Bounds(_controls, .445f, .265f, .965f, .315f);
            Bounds(_rail, .035f, .105f, .965f, .23f);
            Bounds(_captionTitle.rectTransform, .025f, .11f, .975f, .195f);
            Bounds(_captionBody.rectTransform, .025f, .02f, .44f, .105f);
            Bounds(_thumbStrip, .46f, .02f, .98f, .115f);
            _controls.Find("InspectHint").gameObject.SetActive(false);
            Bounds(_prevAngleButton.GetComponent<RectTransform>(), 0f, 0, .10f, 1);
            Bounds(_nextAngleButton.GetComponent<RectTransform>(), .11f, 0, .21f, 1);
            for (int c = 0; c < 3; c++) Bounds(_camButtons[c].GetComponent<RectTransform>(), .23f + c * .14f, 0, .355f + c * .14f, 1);
            Bounds(_tacticalButton.GetComponent<RectTransform>(), .66f, 0, .82f, 1);
            Bounds(_motionButton.GetComponent<RectTransform>(), .835f, 0, 1, 1);
            UiNavigation.Wire(_canvas.transform, focus: false, byLayout: true);
        }

        private static VenueDossier DossierFor(string scene)
        {
            foreach (var d in Dossiers) if (d.scene == scene) return d;
            return Dossiers[0];
        }

        private static void GetMapBounds(string scene, out float minX, out float maxX, out float minZ, out float maxZ)
        {
            minX = -95f; maxX = 95f; minZ = -95f; maxZ = 95f;
            if (scene == MapLandmarks.Scene) { minX = -65f; maxX = 105f; minZ = -60f; maxZ = 180f; }
            else if (scene == FreakwoodHillsLayout.Scene) { minX = -85f; maxX = 85f; minZ = -85f; maxZ = 85f; }
            else if (scene == WhitePartyLayout.Scene) { minX = -76f; maxX = 76f; minZ = -76f; maxZ = 76f; }
            else if (scene == CristalLakeLayout.Scene) { minX = -110f; maxX = 110f; minZ = -110f; maxZ = 110f; }
        }

        private Texture2D GetTacticalTexture(string scene)
        {
            if (_tacticalCache.TryGetValue(scene, out var tex) && tex != null) return tex;
            tex = BuildTacticalBlueprintTexture(scene);
            _owned.Add(tex);
            _tacticalCache[scene] = tex;
            return tex;
        }

        private static Texture2D BuildTacticalBlueprintTexture(string scene)
        {
            const int W = 512, H = 288;
            var tex = new Texture2D(W, H, TextureFormat.RGBA32, false)
            {
                name = "TacticalBlueprint_" + scene,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            var pixels = new Color[W * H];
            Color bg = new Color(.018f, .028f, .042f, 1f);
            Color gridMinor = new Color(.045f, .072f, .098f, 1f);
            Color gridMajor = new Color(.078f, .125f, .168f, 1f);

            for (int y = 0; y < H; y++)
            {
                for (int x = 0; x < W; x++)
                {
                    bool maj = x % 64 == 0 || y % 48 == 0;
                    bool min = x % 16 == 0 || y % 16 == 0;
                    pixels[y * W + x] = maj ? gridMajor : min ? gridMinor : bg;
                }
            }

            void FillRect(int x0, int y0, int x1, int y1, Color c)
            {
                x0 = Mathf.Clamp(x0, 0, W - 1); x1 = Mathf.Clamp(x1, 0, W - 1);
                y0 = Mathf.Clamp(y0, 0, H - 1); y1 = Mathf.Clamp(y1, 0, H - 1);
                for (int yy = y0; yy <= y1; yy++)
                    for (int xx = x0; xx <= x1; xx++)
                        pixels[yy * W + xx] = Color.Lerp(pixels[yy * W + xx], new Color(c.r, c.g, c.b, 1f), c.a);
            }

            void DrawBoxOutline(int x0, int y0, int x1, int y1, int thick, Color c)
            {
                FillRect(x0, y0, x1, y0 + thick, c);
                FillRect(x0, y1 - thick, x1, y1, c);
                FillRect(x0, y0, x0 + thick, y1, c);
                FillRect(x1 - thick, y0, x1, y1, c);
            }

            void DrawCircle(int cx, int cy, float r, Color c)
            {
                int rInt = Mathf.CeilToInt(r + 1.5f);
                for (int dy = -rInt; dy <= rInt; dy++)
                {
                    int py = cy + dy; if (py < 0 || py >= H) continue;
                    for (int dx = -rInt; dx <= rInt; dx++)
                    {
                        int px = cx + dx; if (px < 0 || px >= W) continue;
                        float d = Mathf.Sqrt(dx * dx + dy * dy);
                        if (d <= r + 1f)
                        {
                            float a = Mathf.Clamp01(r + 1f - d) * c.a;
                            pixels[py * W + px] = Color.Lerp(pixels[py * W + px], new Color(c.r, c.g, c.b, 1f), a);
                        }
                    }
                }
            }

            void DrawRing(int cx, int cy, float r, float thickness, Color c)
            {
                int rInt = Mathf.CeilToInt(r + thickness + 1.5f);
                for (int dy = -rInt; dy <= rInt; dy++)
                {
                    int py = cy + dy; if (py < 0 || py >= H) continue;
                    for (int dx = -rInt; dx <= rInt; dx++)
                    {
                        int px = cx + dx; if (px < 0 || px >= W) continue;
                        float d = Mathf.Sqrt(dx * dx + dy * dy);
                        float dist = Mathf.Abs(d - r);
                        if (dist <= thickness)
                        {
                            float a = Mathf.Clamp01(1f - dist / thickness) * c.a;
                            pixels[py * W + px] = Color.Lerp(pixels[py * W + px], new Color(c.r, c.g, c.b, 1f), a);
                        }
                    }
                }
            }

            var map = MapLandmarks.For(scene) ?? MapLandmarks.Detroit;
            GetMapBounds(scene, out float minX, out float maxX, out float minZ, out float maxZ);

            Vector2Int ToPx(Vector3 w)
            {
                float u = Mathf.InverseLerp(minX, maxX, w.x);
                float v = Mathf.InverseLerp(minZ, maxZ, w.z);
                return new Vector2Int(
                    Mathf.RoundToInt(Mathf.Lerp(32f, W - 32f, u)),
                    Mathf.RoundToInt(Mathf.Lerp(24f, H - 24f, v)));
            }

            // Perimeter fence box + 4 gate markers
            DrawBoxOutline(28, 20, W - 28, H - 20, 2, new Color(.22f, .34f, .44f, .65f));
            Color gateCol = new Color(.55f, .90f, .62f, .95f);
            FillRect(W / 2 - 10, H - 22, W / 2 + 10, H - 17, gateCol);
            FillRect(W / 2 - 10, 17, W / 2 + 10, 22, gateCol);
            FillRect(25, H / 2 - 8, 31, H / 2 + 8, gateCol);
            FillRect(W - 31, H / 2 - 8, W - 25, H / 2 + 8, gateCol);

            // Draw schematic architectural footprints per map
            if (scene == CristalLakeLayout.Scene)
            {
                for (int y = 20; y < H - 20; y++)
                    for (int x = 28; x < W - 28; x++)
                    {
                        float wx = Mathf.Lerp(minX, maxX, (x - 32f) / (W - 64f));
                        float wz = Mathf.Lerp(minZ, maxZ, (y - 24f) / (H - 48f));
                        float e = Mathf.Sqrt((wx * wx) / (58f * 58f) + (wz * wz) / (42f * 42f));
                        if (e < 1f) pixels[y * W + x] = new Color(.04f, .16f, .25f, 1f);
                        else if (Mathf.Abs(e - 1.0f) < .025f) pixels[y * W + x] = new Color(.14f, .42f, .58f, 1f);
                        else if (Mathf.Abs(e - 1.18f) < .03f) pixels[y * W + x] = new Color(.38f, .28f, .18f, .9f);
                    }
                var lodge0 = ToPx(new Vector3(-14f, 0f, 69f)); var lodge1 = ToPx(new Vector3(14f, 0f, 85f));
                FillRect(lodge0.x, lodge0.y, lodge1.x, lodge1.y, new Color(.26f, .22f, .18f, .9f));
            }
            else if (scene == WhitePartyLayout.Scene)
            {
                var c = ToPx(Vector3.zero);
                FillRect(30, c.y - 10, W - 30, c.y + 10, new Color(.15f, .20f, .26f, .88f));
                FillRect(c.x - 12, 22, c.x + 12, H - 22, new Color(.15f, .20f, .26f, .88f));
                FillRect(48, c.y - 2, W - 48, c.y + 2, new Color(.25f, .62f, .88f, .95f));
            }
            else if (scene == FreakwoodHillsLayout.Scene)
            {
                var ch0 = ToPx(new Vector3(-37f, 0f, 28f)); var ch1 = ToPx(new Vector3(13f, 0f, 55f));
                FillRect(ch0.x, ch0.y, ch1.x, ch1.y, new Color(.22f, .26f, .32f, .88f));
                DrawBoxOutline(ch0.x, ch0.y, ch1.x, ch1.y, 1, new Color(.45f, .52f, .60f, .8f));
                var p0 = ToPx(new Vector3(-24f, 0f, -2f)); var p1 = ToPx(new Vector3(0f, 0f, 10f));
                FillRect(p0.x, p0.y, p1.x, p1.y, new Color(.10f, .54f, .76f, .95f));
                var wof0 = ToPx(new Vector3(36f, 0f, -68f)); var wof1 = ToPx(new Vector3(58f, 0f, 68f));
                FillRect(wof0.x, wof0.y, wof1.x, wof1.y, new Color(.24f, .18f, .22f, .75f));
            }
            else
            {
                var blk0 = ToPx(new Vector3(-42f, 0f, -35f)); var blk1 = ToPx(new Vector3(42f, 0f, 35f));
                FillRect(blk0.x, blk0.y, blk1.x, blk1.y, new Color(.14f, .18f, .24f, .75f));
                var m0 = ToPx(new Vector3(-32f, 0f, 92f)); var m1 = ToPx(new Vector3(32f, 0f, 155f));
                FillRect(m0.x, m0.y, m1.x, m1.y, new Color(.20f, .25f, .32f, .88f));
                DrawBoxOutline(m0.x, m0.y, m1.x, m1.y, 1, new Color(.42f, .50f, .60f, .8f));
                var pool0 = ToPx(new Vector3(53f, 0f, 114f)); var pool1 = ToPx(new Vector3(62f, 0f, 138f));
                FillRect(pool0.x, pool0.y, pool1.x, pool1.y, new Color(.10f, .56f, .78f, .95f));
                var wal0 = ToPx(new Vector3(55f, 0f, -48f)); var wal1 = ToPx(new Vector3(92f, 0f, -12f));
                FillRect(wal0.x, wal0.y, wal1.x, wal1.y, new Color(.18f, .22f, .28f, .82f));
            }

            if (map.stashes != null)
                foreach (var s in map.stashes) { var p = ToPx(s.position); DrawCircle(p.x, p.y, 2.3f, new Color(.92f, .91f, .88f, .85f)); }
            if (map.arsenal != null)
                foreach (var a in map.arsenal) { var p = ToPx(a.position); DrawCircle(p.x, p.y, 3.8f, new Color(.28f, .84f, .96f, .95f)); }
            if (map.dealTables != null)
                foreach (var d in map.dealTables) { var p = ToPx(d.position); DrawCircle(p.x, p.y, 4.0f, new Color(.91f, .34f, .22f, .98f)); }
            if (map.phones != null)
                foreach (var ph in map.phones)
                {
                    var p = ToPx(ph.position);
                    DrawRing(p.x, p.y, 7.5f, 1.2f, new Color(.97f, .78f, .34f, .55f));
                    DrawCircle(p.x, p.y, 3.8f, new Color(.97f, .78f, .34f, 1f));
                }

            tex.SetPixels(pixels);
            tex.Apply(false, false);
            return tex;
        }

        private static Texture2D BuildFallbackPreviewTexture(string scene, int viewIndex)
        {
            const int W = 320, H = 180;
            var tex = new Texture2D(W, H, TextureFormat.RGBA32, false) { name = $"FallbackPreview_{scene}_{viewIndex}", wrapMode = TextureWrapMode.Clamp };
            Color top = scene == FreakwoodHillsLayout.Scene ? new Color(.18f, .34f, .52f)
                      : scene == WhitePartyLayout.Scene ? new Color(.16f, .18f, .28f)
                      : scene == CristalLakeLayout.Scene ? new Color(.04f, .10f, .12f)
                      : new Color(.06f, .12f, .22f);
            Color bot = new Color(.02f, .03f, .05f);
            for (int y = 0; y < H; y++)
            {
                Color row = Color.Lerp(bot, top, (float)y / H);
                for (int x = 0; x < W; x++) tex.SetPixel(x, y, row);
            }
            tex.Apply(false, false);
            return tex;
        }

        private static void Bounds(RectTransform rect, float x0, float y0, float x1, float y1)
        {
            rect.anchorMin = new Vector2(x0, y0);
            rect.anchorMax = new Vector2(x1, y1);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        private static RawImage Raw(Transform parent, string name, Texture texture, Vector2 min, Vector2 max)
        {
            var image = new GameObject(name, typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            image.transform.SetParent(parent, false);
            image.rectTransform.anchorMin = min;
            image.rectTransform.anchorMax = max;
            image.rectTransform.offsetMin = image.rectTransform.offsetMax = Vector2.zero;
            image.texture = texture;
            return image;
        }

        private static RectTransform Rule(Transform parent, string name, float x0, float y0, float x1, float y1, Color color)
        {
            var rule = UiFactory.CreatePanel(parent, name, new Vector2(x0, y0), new Vector2(x1, y1), Vector2.zero, Vector2.zero, color);
            rule.GetComponent<Image>().raycastTarget = false;
            return rule;
        }

        private static Text Text(Transform parent, string name, string text, float x0, float y0, float x1, float y1, int size, Color? color = null)
        {
            var label = UiFactory.CreateText(parent, name, text, size, TextAnchor.MiddleLeft, color ?? HollywoodUiTheme.Paper,
                new Vector2(x0, y0), new Vector2(x1, y1), Vector2.zero, Vector2.zero);
            HollywoodUiTheme.ApplyDisplayFont(label);
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 8;
            label.resizeTextMaxSize = size;
            label.verticalOverflow = VerticalWrapMode.Truncate;
            return label;
        }

        private static Button Button(Transform parent, string name, string text, float x0, float y0, float x1, float y1, UnityEngine.Events.UnityAction action, bool primary = false)
        {
            var button = UiFactory.CreateButton(parent, name, text, 16, HollywoodUiTheme.ButtonInk, HollywoodUiTheme.Paper,
                new Vector2(x0, y0), new Vector2(x1, y1), Vector2.zero, Vector2.zero, action);
            HollywoodUiTheme.StyleButton(button, primary);
            var label = button.GetComponentInChildren<Text>();
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 8;
            label.resizeTextMaxSize = 16;
            return button;
        }

        private void OnDestroy()
        {
            SceneManager.activeSceneChanged -= SceneChanged;
            RestoreBackground();
            foreach (var o in _owned) if (o != null) Destroy(o);
            _owned.Clear();
            if (Instance == this)
            {
                Instance = null;
                Cursor.lockState = _oldLock;
                Cursor.visible = _oldCursor;
            }
        }

        private void RestoreBackground()
        {
            if (_backgroundCamera == null) return;
            if ((Instance == null || Instance == this) && !SurvivorSelectionUI.IsOpen)
                _backgroundCamera.enabled = _backgroundCameraEnabled;
            _backgroundCamera = null;
        }

        private sealed class ClickSurface : MonoBehaviour, IPointerClickHandler
        {
            public Action onClick;
            public void OnPointerClick(PointerEventData eventData)
            {
                if (eventData.button == PointerEventData.InputButton.Left)
                    onClick?.Invoke();
            }
        }
    }
}
