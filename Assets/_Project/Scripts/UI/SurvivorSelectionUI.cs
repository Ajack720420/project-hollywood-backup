using System;
using System.Collections;
using ProjectHollywood.Audio;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Platform;
using ProjectHollywood.Player;
using ProjectHollywood.Progression;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ProjectHollywood.UI
{
    public enum MenuFlowMode
    {
        Standalone = 0,
        Solo = 1,
        QuickPlay = 2,
        Hangout = 3
    }

    /// <summary>Dedicated browse / live 3D preview / explicit confirmation flow, shared by solo and online lobbies.</summary>
    [DefaultExecutionOrder(-150)]
    public sealed partial class SurvivorSelectionUI : MonoBehaviour
    {
        public static SurvivorSelectionUI Instance { get; private set; }
        public static bool IsOpen => Instance != null;
        private static int _dismissedThroughFrame = -1;
        public static bool BlocksInput => IsOpen || Time.frameCount <= _dismissedThroughFrame;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetForPlayMode() { Instance = null; _dismissedThroughFrame = -1; }
        public int PreviewIndex { get; private set; }
        public MenuFlowMode FlowMode { get; private set; }
        public SurvivorSelectionStage Stage { get; private set; }
        public bool CanInteract => Instance == this && !_committing && PlayerMenuUI.HasInputFocus && !PlayerMenuUI.IsKeyboardOpen;
        private MainMenuUI _menu;
        private Canvas _canvas;
        private Camera _backgroundCamera;
        private bool _backgroundCameraEnabled;
        private Transform _content;
        private RawImage _view;
        private RectTransform _info, _rail, _controls, _shade, _modeCard, _identityAccent, _progressTrack;
        private CanvasGroup _identityFade;
        private Text _guestBadge, _selectionTitle, _name, _variant, _flavor, _status, _requirement, _count, _footer, _steps, _liveHeader;
        private Text _modeHeader, _modeBlurb;
        private Button _soloRoleBtn, _soloDifficultyBtn, _soloGuestsBtn, _qpRoleBtn, _qpOpponentBtn;
        private InputField _flowNameInput;
        private Image _progress;
        private Button _confirm, _back, _poseButton, _idleButton, _motionButton, _venueButton;
        private Button _previousPage, _nextPage;
        private const int CardsPerPage = 4;
        private int _rosterPage = -1;
        private readonly Button[] _cards = new Button[SurvivorCharacters.Count];
        private readonly RawImage[] _portraits = new RawImage[SurvivorCharacters.Count];
        private readonly Image[] _cardRules = new Image[SurvivorCharacters.Count];
        private readonly Text[] _cardStatus = new Text[SurvivorCharacters.Count];
        private readonly SurvivorSelectionCard[] _cardPresentation = new SurvivorSelectionCard[SurvivorCharacters.Count];
        private static readonly string[] RoleSubtitles =
        {
            "RETAIL SHIFT  ·  WAL-DEBT", "HOLLYWOOD ICON  ·  VIP LOUNGE", "BRONX HEADLINER  ·  VIP SUITE", "DETROIT NATIVE  ·  INNER CIRCLE",
            "STUDIO ENGINEER  ·  CONTROL ROOM", "MAIN FLOOR  ·  CLUB DANCER", "RODEO DRIP  ·  BOUTIQUE REGULAR", "SOUTH BOOTH  ·  AFTER-HOURS",
            "PENTHOUSE  ·  VELVET ROPE", "COMBOVER BURGER  ·  NIGHT SHIFT", "CHECKOUT LANE  ·  CLOSING SHIFT", "NEON STAGE  ·  HEADLINER",
            "EXECUTIVE SUITE  ·  A&R", "SOUNDSTAGE  ·  PRODUCER", "GOLD TABLE  ·  VIP GUEST", "CHAMPAGNE ROOM  ·  VIP GUEST",
            "NORTH TERRACE  ·  PLUS-ONE", "CABANA ROW  ·  PLUS-ONE", "POOLSIDE  ·  LATE ARRIVAL", "POOLSIDE  ·  AFTER-PARTY",
            "GREEN ROOM  ·  BACKSTAGE", "GREEN ROOM  ·  ENCORE", "LOUNGE BOOTH  ·  MIDNIGHT", "SKYBOX  ·  INVITE ONLY",
            "RED CARPET  ·  FEATURED GUEST", "MEZZANINE  ·  STARLIGHT", "VALET COURT  ·  ARRIVAL", "MOTOR COURT  ·  AFTER-HOURS",
            "WEST WING  ·  FRAT HOUSE", "EAST WING  ·  TRUST FUND", "BALLROOM  ·  SOCIALITE", "PRESS ROW  ·  INSIDER"
        };
        private readonly string[] _flavors =
        {
            "Clocked out at Wal-Debt. Walked straight into the wrong after-party.",
            "Seen enough Hollywood wrap parties to know when the doors lock from the outside.",
            "Came for a thirty-minute appearance fee. Not staying for the 360 Deal.",
            "Knows every shortcut on the block and which closets actually latch.",
            "Heard what was on the studio master tapes. Needs a Starlink before sunrise.",
            "Knows the beat drop to the second—and uses the noise to move unseen.",
            "Still holding the shopping bags. Still got a free hand for the camera.",
            "Watched security sweep the main floor twice. Already mapped the back stairs.",
            "VIP wristband got her past the velvet rope; getting back out is another story.",
            "Smells like fryer oil and zero patience. Don't corner her in the kitchen.",
            "Worked the late register all week. Running from a mogul wasn't in the job description.",
            "Slipped out of the DJ booth when the phones started buzzing.",
            "Read the fine print on the contract at the door and backed away slowly.",
            "Came to collect a studio invoice. Leaving with a camera roll full of proof.",
            "Dressed for the red carpet, sprinting across the pool deck.",
            "Turned down the champagne toast. Smartest decision of the night.",
            "Borrowed a coat from coat check and found a CIA phone in the pocket.",
            "Thought it was a regular hills house party until the gates chained shut.",
            "Spotted the security cameras in the hallway and kept her head down.",
            "Swapped heels for running shoes the moment the lights flickered.",
            "Backstage pass opens half the doors; a crowbar handles the rest.",
            "Stayed past midnight for the open bar. Regretting the second drink.",
            "Knows which booths have a crawlspace behind the velvet curtains.",
            "Left his car keys with the valet and has to find the north gate on foot.",
            "Dodged the paparazzi out front, now dodging the host inside.",
            "Kept her phone on silent and her eyes on the nearest exit sign.",
            "Showed up with friends; now just trying to get the whole crew out the gate.",
            "Changed jackets in the lounge so the security sweep loses the trail.",
            "Talked his way past the bouncer, now trying to talk his way out of a closet.",
            "Brought a disposable camera to a NDA party. High risk, high payout.",
            "Never signs anything without her lawyer—especially not at 3 a.m.",
            "Took one look at the signing table in the office and headed for the roof."
        };
        private Action _onConfirmed;
        private GameObject _previousSelection;
        private CursorLockMode _oldLock;
        private bool _oldCursor, _lobby, _committing, _portrait, _previewInitialized;
        private float _revealTime;
        private bool? _paintedPose;
        private string _footerMode;
        private int _openedFrame, _width, _height;

        public static void Open(Action onConfirmed = null, bool lobby = false)
        {
            if (IsOpen) return;
            ProjectHollywood.Ads.PostMatchAds.MenuIntent();
            var go = new GameObject("Survivor selection");
            var picker = go.AddComponent<SurvivorSelectionUI>();
            Instance = picker; picker._onConfirmed = onConfirmed; picker._lobby = lobby;
            picker.FlowMode = MenuFlowMode.Standalone;
            picker._menu = FindAnyObjectByType<MainMenuUI>();
            picker._previousSelection = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            picker._oldLock = Cursor.lockState; picker._oldCursor = Cursor.visible;
            picker._openedFrame = Time.frameCount;
            SceneManager.activeSceneChanged += picker.SceneChanged;
            NetworkPlayerCharacter.LocalPlayer?.StopLocalInputForMenu();
            try { picker.Build(); }
            catch (Exception error)
            {
                Debug.LogError("[SurvivorSelection] Could not open character preview: " + error);
                picker.Dismiss();
                return;
            }
            PlayerProgress.CharacterUnlocked += picker.CharacterUnlocked;
            AudioManager.Instance?.Play2D(SoundCue.UiClick);
        }

        public static void OpenFlow(MenuFlowMode mode, MainMenuUI menu)
        {
            if (IsOpen) Instance.Dismiss();
            ProjectHollywood.Ads.PostMatchAds.MenuIntent();
            var go = new GameObject("Survivor selection");
            var picker = go.AddComponent<SurvivorSelectionUI>();
            Instance = picker;
            picker.FlowMode = mode;
            picker._menu = menu != null ? menu : FindAnyObjectByType<MainMenuUI>();
            picker._previousSelection = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            picker._oldLock = Cursor.lockState; picker._oldCursor = Cursor.visible;
            picker._openedFrame = Time.frameCount;
            SceneManager.activeSceneChanged += picker.SceneChanged;
            NetworkPlayerCharacter.LocalPlayer?.StopLocalInputForMenu();
            try { picker.Build(); }
            catch (Exception error)
            {
                Debug.LogError("[SurvivorSelection] Could not open character flow: " + error);
                picker.Dismiss();
                return;
            }
            PlayerProgress.CharacterUnlocked += picker.CharacterUnlocked;
            AudioManager.Instance?.Play2D(SoundCue.UiClick);
        }

        /// <summary>Switches an already-open flow picker into a standalone sub-page character picker when a test clicks SoloCharacterBtn.</summary>
        public void SetSubButtonMode(GameObject returnTarget, Action onConfirmed = null)
        {
            FlowMode = MenuFlowMode.Standalone;
            _previousSelection = returnTarget;
            _onConfirmed = onConfirmed;
            Stage?.SetHunterMode(false);
            ApplyInfoLayout();
            Refresh();
            if (_cards[PreviewIndex] != null && EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(OwnSlot >= 0 ? _own[OwnSlot].gameObject : _cards[PreviewIndex].gameObject);
        }

        public void DismissForSubPicker(GameObject returnTarget)
        {
            FlowMode = MenuFlowMode.Standalone;
            _previousSelection = returnTarget;
            Dismiss();
        }

        private void Build()
        {
            _canvas = UiFactory.EnsureCanvasAndEventSystem("SurvivorSelectionCanvas");
            _canvas.transform.SetParent(transform, false); _canvas.sortingOrder = 150;
            if (EventSystem.current != null) EventSystem.current.sendNavigationEvents = true;
            UiFactory.CreatePanel(_canvas.transform, "SelectionBackdrop", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, HollywoodUiTheme.Ink);
            Stage = gameObject.AddComponent<SurvivorSelectionStage>(); Stage.Initialize();
            if (MainMenuStage.Instance != null && MainMenuStage.Instance.stageCamera != null)
            {
                _backgroundCamera = MainMenuStage.Instance.stageCamera;
                _backgroundCameraEnabled = _backgroundCamera.enabled;
                _backgroundCamera.enabled = false;
            }
            _view = Raw(_canvas.transform, "Live3DStage", Stage.Target, Vector2.zero, Vector2.one);
            _view.raycastTarget = false;
            _content = SafeAreaFitter.ContentRoot(_canvas.transform);
            _shade = UiFactory.CreatePanel(_content, "SelectionSideShade", Vector2.zero, new Vector2(.315f, 1), Vector2.zero, Vector2.zero, new Color(.032f, .014f, .048f, .96f));
            _shade.GetComponent<Image>().raycastTarget = false;
            Rule(_shade, "SideShadeRightBorder", .990f, 0, 1f, 1f, HollywoodUiTheme.ChampagneBorder);
            var brand = Text(_content, "SelectionBrand", "FREAK OFF: THE GAME", .035f, .93f, .6f, .985f, 20, HollywoodUiTheme.Gold);
            HollywoodUiTheme.ApplyHeroTitleFont(brand);
            _liveHeader = Text(_content, "SelectionLive", "VIP GUEST LIST", .58f, .93f, .965f, .985f, 14, HollywoodUiTheme.Paper);
            _liveHeader.alignment = TextAnchor.MiddleRight;
            Rule(_content, "HeaderRule", .035f, .923f, .965f, .926f, HollywoodUiTheme.ChampagneBorder);
            _steps = Text(_content, "SelectionSteps", "BROWSE    ▸    <color=#F5D17A>PREVIEW</color>    ▸    LOCK IN", .035f, .852f, .68f, .912f, 15, HollywoodUiTheme.Muted);
            _info = UiFactory.CreatePanel(_content, "SurvivorIdentity", new Vector2(.035f, .31f), new Vector2(.29f, .83f), Vector2.zero, Vector2.zero, Color.clear);
            _info.GetComponent<Image>().raycastTarget = false;
            _identityFade = _info.gameObject.AddComponent<CanvasGroup>(); _identityFade.blocksRaycasts = false;

            BuildModeSetupCard();

            _guestBadge = Text(_info, "SurvivorRosterBadge", "", 0, .90f, 1, .965f, 13, HollywoodUiTheme.Gold);
            _guestBadge.fontStyle = FontStyle.Bold;
            _selectionTitle = Text(_info, "SelectionTitle", "", 0, .89f, 1, .90f, 10, Color.clear);
            _name = Text(_info, "SurvivorName", "", 0, .64f, 1, .88f, 46, HollywoodUiTheme.Paper);
            HollywoodUiTheme.ApplyHeroTitleFont(_name);
            _identityAccent = Rule(_info, "IdentityAccent", 0, .615f, 1f, .622f, HollywoodUiTheme.ChampagneBorder);
            Rule(_identityAccent, "IdentityGoldDiamond", 0f, 0f, .22f, 1f, HollywoodUiTheme.Gold);
            _variant = Text(_info, "SurvivorVariant", "", 0, .52f, 1, .60f, 16, HollywoodUiTheme.Gold);
            _variant.fontStyle = FontStyle.Bold;
            _flavor = Text(_info, "SurvivorFlavor", "", 0, .27f, .98f, .50f, 15, new Color(.92f, .88f, .84f, 1f));
            HollywoodUiTheme.ApplyBodyFont(_flavor);
            _status = Text(_info, "SurvivorUnlockStatus", "", 0, .175f, 1, .245f, 14, HollywoodUiTheme.Gold);
            _status.fontStyle = FontStyle.Bold;
            _requirement = Text(_info, "SurvivorRequirement", "", 0, .01f, 1, .165f, 13, HollywoodUiTheme.Muted);
            HollywoodUiTheme.ApplyBodyFont(_requirement);
            _progressTrack = Rule(_info, "UnlockProgressTrack", 0, -.035f, 1, -.02f, new Color(.18f, .10f, .24f, .9f));
            _progress = Rule(_progressTrack, "UnlockProgress", 0, 0, 1, 1, HollywoodUiTheme.Gold).GetComponent<Image>();
            _confirm = Button(_content, "LockInSurvivorButton", "LOCK IN", .035f, .145f, .285f, .24f, Confirm, true);
            _confirm.GetComponentInChildren<Text>().resizeTextMaxSize = 22;
            _count = Text(_content, "SurvivorCount", "", .035f, .255f, .30f, .295f, 12, HollywoodUiTheme.Gold);
            _back = Button(_content, "SurvivorBackButton", "BACK", .035f, .035f, .12f, .09f, Cancel);
            _footer = Text(_content, "SelectionFooter", "", .14f, .025f, .57f, .085f, 12, HollywoodUiTheme.Muted);
            _venueButton = Button(_content, "OpenMapSelectionButton", "CHOOSE VENUE >", .58f, .035f, .745f, .09f, SwitchToMapSelection);
            _venueButton.gameObject.SetActive(!_lobby && _menu != null);
            _previousPage = Button(_content, "SurvivorPreviousPage", "< PREV", .76f, .035f, .85f, .09f, () => ChangePage(-1));
            _nextPage = Button(_content, "SurvivorNextPage", "NEXT >", .86f, .035f, .965f, .09f, () => ChangePage(1));
            _previousPage.gameObject.SetActive(SurvivorCharacters.Count > CardsPerPage);
            _nextPage.gameObject.SetActive(SurvivorCharacters.Count > CardsPerPage);
            _controls = UiFactory.CreatePanel(_content, "ModelControls", new Vector2(.35f, .298f), new Vector2(.965f, .336f), Vector2.zero, Vector2.zero, Color.clear);
            _controls.GetComponent<Image>().raycastTarget = false;
            Text(_controls, "RotateHint", "DRAG TO ROTATE", 0, 0, .26f, 1, 12, HollywoodUiTheme.Muted);
            Button(_controls, "RotateSurvivorLeft", "↶", .27f, 0, .34f, 1, () => Stage.Orbit(-30));
            Button(_controls, "RotateSurvivorRight", "↷", .35f, 0, .42f, 1, () => Stage.Orbit(30));
            _idleButton = Button(_controls, "SurvivorIdleButton", "IDLE", .45f, 0, .57f, 1, () => Stage.Idle());
            _poseButton = Button(_controls, "SurvivorPoseButton", "POSE", .59f, 0, .71f, 1, () => Stage.Pose());
            Button(_controls, "SurvivorResetViewButton", "RESET", .73f, 0, .84f, 1, () => Stage.ResetView());
            _motionButton = Button(_controls, "SurvivorMotionButton", "MOTION: ON", .86f, 0, 1, 1, () =>
            {
                Stage.Still = !Stage.Still;
                PlayerPrefs.SetInt("ph.survivor.preview.still", Stage.Still ? 1 : 0); PlayerPrefs.Save();
                RefreshMotion();
            });
            // Only the clear model area handles drag/swipe/scroll; buttons and cards keep their own input.
            var inputArea = UiFactory.CreatePanel(_content, "SurvivorOrbitArea", new Vector2(.32f, .37f), new Vector2(.98f, .90f), Vector2.zero, Vector2.zero, Color.clear);
            inputArea.gameObject.AddComponent<SurvivorSelectionOrbit>().Stage = Stage;
            BuildOwnCharacters();
            _rail = UiFactory.CreatePanel(_content, "SurvivorRoster", new Vector2(.335f, .095f), new Vector2(.965f, .285f), Vector2.zero, Vector2.zero, Color.clear);
            _rail.GetComponent<Image>().raycastTarget = false;
            for (int i = 0; i < _cards.Length; i++) BuildCard(i);
            Stage.Still = PlayerPrefs.GetInt("ph.survivor.preview.still", 0) == 1;
            ApplyInfoLayout();
            RefreshMotion(); Layout(); Preview(PlayerProgress.PlayableSurvivor, false);
            if (CreatedCharacters.Active >= 0) PreviewOwn(CreatedCharacters.Active, false);
            if (FlowMode == MenuFlowMode.Solo && _menu != null && _menu.SoloRoleChoice == SoloRole.Hunter)
            {
                Stage.SetHunterMode(true);
                Refresh();
            }
            else if (FlowMode == MenuFlowMode.QuickPlay && _menu != null && _menu.QuickPlayRoleChoice == PlayerRole.Hunter)
            {
                Stage.SetHunterMode(true);
                Refresh();
            }
            _menu?.SyncFlowRoots();
            UiNavigation.Wire(_canvas.transform, FocusName, byLayout: true);
        }

        private void BuildModeSetupCard()
        {
            _modeCard = Rule(_info, "ModeSetupCard", 0f, .64f, 1f, 1.00f, HollywoodUiTheme.VelvetCard);
            HollywoodUiTheme.FramePanel(_modeCard, HollywoodUiTheme.ChampagneBorder, .005f, .024f);
            _modeHeader = Text(_modeCard, "ModeSetupHeader", "", .04f, .83f, .96f, .97f, 12, HollywoodUiTheme.Gold);
            _modeHeader.alignment = TextAnchor.MiddleCenter;
            _modeHeader.fontStyle = FontStyle.Bold;

            if (FlowMode == MenuFlowMode.Solo)
            {
                _soloRoleBtn = Button(_modeCard, "SoloRoleBtn", "", .04f, .52f, .96f, .80f, () =>
                {
                    if (_menu == null) return;
                    _menu.CycleSoloRole();
                    Stage.SetHunterMode(_menu.SoloRoleChoice == SoloRole.Hunter);
                    Refresh();
                }, true);
                _soloDifficultyBtn = Button(_modeCard, "SoloDifficultyBtn", "", .04f, .23f, .54f, .48f, () =>
                {
                    if (_menu == null) return;
                    _menu.CycleSoloDifficulty();
                    Refresh();
                });
                _soloGuestsBtn = Button(_modeCard, "SoloGuestsBtn", "", .56f, .23f, .96f, .48f, () =>
                {
                    if (_menu == null) return;
                    _menu.CycleSoloGuests();
                    Refresh();
                });
                _modeBlurb = Text(_modeCard, "SoloModeBlurb", "", .04f, .02f, .96f, .21f, 11, HollywoodUiTheme.Paper);
                HollywoodUiTheme.ApplyBodyFont(_modeBlurb);
            }
            else if (FlowMode == MenuFlowMode.QuickPlay)
            {
                string initial = PlayerPrefs.GetString("PlayerName", PlatformServices.DefaultPlayerName(SessionController.Instance != null ? SessionController.Instance.localPlayerName : "Player"));
                _flowNameInput = UiFactory.CreateInputField(_modeCard, "PlayerNameInput", initial, "Your display name", new Vector2(.04f, .56f), new Vector2(.96f, .81f), Vector2.zero, Vector2.zero);
                _flowNameInput.GetComponent<Image>().color = HollywoodUiTheme.VelvetInput;
                _flowNameInput.characterLimit = 16;
                _flowNameInput.onValueChanged.AddListener(v => { if (!string.IsNullOrWhiteSpace(v)) { PlayerPrefs.SetString("PlayerName", v.Trim()); if (SessionController.Instance != null) SessionController.Instance.localPlayerName = v.Trim(); } });
                _flowNameInput.onEndEdit.AddListener(v => { PlayerPrefs.SetString("PlayerName", v); PlayerPrefs.Save(); });
                _menu?.BindFlowPlayerNameInput(_flowNameInput);

                _qpRoleBtn = Button(_modeCard, "CycleRoleBtn", "", .04f, .29f, .96f, .52f, () =>
                {
                    if (_menu == null) return;
                    _menu.CycleQuickPlayRole();
                    Stage.SetHunterMode(_menu.QuickPlayRoleChoice == PlayerRole.Hunter);
                    Refresh();
                });
                _qpOpponentBtn = Button(_modeCard, "OpponentModeBtn", "", .04f, .03f, .96f, .26f, () =>
                {
                    if (_menu == null) return;
                    _menu.ToggleQuickPlayOpponent();
                    Refresh();
                });
            }
            else if (FlowMode == MenuFlowMode.Hangout)
            {
                string initial = PlayerPrefs.GetString("PlayerName", PlatformServices.DefaultPlayerName(SessionController.Instance != null ? SessionController.Instance.localPlayerName : "Player"));
                _flowNameInput = UiFactory.CreateInputField(_modeCard, "PlayerNameInput", initial, "Your display name", new Vector2(.04f, .50f), new Vector2(.96f, .79f), Vector2.zero, Vector2.zero);
                _flowNameInput.GetComponent<Image>().color = HollywoodUiTheme.VelvetInput;
                _flowNameInput.characterLimit = 16;
                _flowNameInput.onValueChanged.AddListener(v => { if (!string.IsNullOrWhiteSpace(v)) { PlayerPrefs.SetString("PlayerName", v.Trim()); if (SessionController.Instance != null) SessionController.Instance.localPlayerName = v.Trim(); } });
                _flowNameInput.onEndEdit.AddListener(v => { PlayerPrefs.SetString("PlayerName", v); PlayerPrefs.Save(); });
                _menu?.BindFlowPlayerNameInput(_flowNameInput);

                _modeBlurb = Text(_modeCard, "HangoutModeBlurb",
                    "NO DIDDY  ·  NO CLOCK  ·  CHILL MODE\nCars, pool, D-train & voice chat. Friends join any time with your code.",
                    .04f, .04f, .96f, .46f, 12, HollywoodUiTheme.Paper);
                HollywoodUiTheme.ApplyBodyFont(_modeBlurb);
            }
        }

        private void ApplyInfoLayout()
        {
            bool flow = FlowMode != MenuFlowMode.Standalone;
            if (_modeCard != null) _modeCard.gameObject.SetActive(flow);
            if (_selectionTitle != null) _selectionTitle.gameObject.SetActive(false);
            if (!flow)
            {
                Bounds(_guestBadge.rectTransform, 0, .90f, 1, .965f);
                Bounds(_name.rectTransform, 0, .64f, 1, .88f);
                Bounds(_identityAccent, 0, .615f, 1f, .622f);
                Bounds(_variant.rectTransform, 0, .52f, 1, .60f);
                Bounds(_flavor.rectTransform, 0, .27f, .98f, .50f);
                Bounds(_status.rectTransform, 0, .175f, 1, .245f);
                Bounds(_requirement.rectTransform, 0, .01f, 1, .165f);
                Bounds(_progressTrack, 0, -.035f, 1, -.02f);
            }
            else
            {
                Bounds(_guestBadge.rectTransform, 0, .55f, 1, .61f);
                Bounds(_name.rectTransform, 0, .375f, 1, .545f);
                Bounds(_identityAccent, 0, .358f, 1f, .365f);
                Bounds(_variant.rectTransform, 0, .285f, 1, .350f);
                Bounds(_flavor.rectTransform, 0, .135f, .98f, .275f);
                Bounds(_status.rectTransform, 0, .072f, 1, .130f);
                Bounds(_requirement.rectTransform, 0, -.01f, 1, .068f);
                Bounds(_progressTrack, 0, -.035f, 1, -.022f);
            }
        }

        private void BuildCard(int index)
        {
            float gap = .018f, width = (1 - gap * (CardsPerPage - 1)) / CardsPerPage;
            float x = (index % CardsPerPage) * (width + gap);
            var button = Button(_rail, "SurvivorCard_" + index, "", x, 0, x + width, 1, () => Preview(index));
            _cards[index] = button;
            var window = Rule(button.transform, "PortraitWindow", .015f, .34f, .985f, .985f, HollywoodUiTheme.Ink);
            window.gameObject.AddComponent<RectMask2D>();
            var portrait = Raw(window, "SurvivorPortrait_" + index, null, Vector2.zero, Vector2.one);
            _portraits[index] = portrait;
            portrait.raycastTarget = false;
            // Crop, never stretch, the square render into the wide portrait window.
            var fitter = portrait.gameObject.AddComponent<AspectRatioFitter>(); fitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent; fitter.aspectRatio = 1;
            Rule(button.transform, "PortraitCaptionShade", 0, 0, 1, .40f, new Color(.042f, .018f, .064f, .98f)).GetComponent<Image>().raycastTarget = false;
            Rule(button.transform, "PortraitGoldLine", 0, .395f, 1, .405f, HollywoodUiTheme.ChampagneBorder);
            var cardTitle = Text(button.transform, "RosterName", SurvivorCharacters.Name(index).ToUpperInvariant(), .05f, .19f, .96f, .38f, 15, HollywoodUiTheme.Paper);
            HollywoodUiTheme.ApplyHeroTitleFont(cardTitle);
            _cardStatus[index] = Text(button.transform, "RosterStatus", "", .05f, .025f, .95f, .18f, 11, HollywoodUiTheme.Muted);
            _cardRules[index] = Rule(button.transform, "SelectedRule", 0, .96f, 1, 1, Color.clear).GetComponent<Image>();
            var badge = Rule(button.transform, "PortraitBadge", .42f, .79f, .95f, .94f, HollywoodUiTheme.VelvetCard);
            var badgeText = Text(badge, "PortraitBadgeText", "", .06f, 0, .94f, 1, 10); badgeText.alignment = TextAnchor.MiddleCenter;
            var numChip = Rule(button.transform, "PortraitNumberChip", .05f, .79f, .24f, .94f, HollywoodUiTheme.VelvetCard);
            var numText = Text(numChip, "PortraitNumberText", $"{index + 1:00}", .08f, 0, .92f, 1, 10, HollywoodUiTheme.Gold);
            numText.alignment = TextAnchor.MiddleCenter;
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
            index = SurvivorCharacters.Wrap(index);
            if (sound && Stage != null && Stage.HunterMode) PlayAsGuest();
            else if (_previewInitialized && index == PreviewIndex && OwnSlot < 0) return;
            OwnSlot = -1;
            PreviewIndex = index; _previewInitialized = true; _revealTime = 0;
            _identityFade.alpha = Stage.Still ? 1 : .35f;
            ShowRosterPage(index / CardsPerPage);
            Stage.Select(PreviewIndex);
            if (_cards[PreviewIndex] != null) EventSystem.current?.SetSelectedGameObject(_cards[PreviewIndex].gameObject);
            if (sound) AudioManager.Instance?.Play2D(SoundCue.UiClick);
            Refresh();
        }

        private void ShowRosterPage(int page)
        {
            if (_rosterPage == page) return;
            _rosterPage = page;
            int first = page * CardsPerPage;
            for (int i = 0; i < _cards.Length; i++)
            {
                bool visible = i >= first && i < first + CardsPerPage;
                _cards[i].gameObject.SetActive(visible);
                if (visible && _portraits[i].texture == null) _portraits[i].texture = Stage.Portrait(i);
            }
            int pages = Mathf.CeilToInt(_cards.Length / (float)CardsPerPage);
            _previousPage.interactable = pages > 1;
            _nextPage.interactable = pages > 1;
            _nextPage.GetComponentInChildren<Text>(true).text = $"{page + 1}/{pages}  NEXT >";
            // Only the visible cards participate in explicit controller navigation; rebuild it after a page change.
            UiNavigation.Wire(_canvas.transform, focus: false, byLayout: true);
        }

        private void ChangePage(int direction)
        {
            int pages = Mathf.CeilToInt(_cards.Length / (float)CardsPerPage);
            int next = (_rosterPage + direction + pages) % pages;
            Preview(next * CardsPerPage);
        }

        private void Refresh()
        {
            RefreshModeSetupCard();

            string name = SurvivorCharacters.Name(PreviewIndex);
            int bracket = name.IndexOf(" (");
            string cleanName = (OwnSlot >= 0 ? CreatedCharacters.Name(OwnSlot) : bracket >= 0 ? name.Substring(0, bracket) : name).ToUpperInvariant();
            int pick = CreatedCharacters.Active >= 0 ? -1 : PlayerProgress.PlayableSurvivor;   // (the roster's: none when a created character is the pick)
            var stats = PlayerProgress.Stats;
            bool unlocked = PlayerProgress.IsSurvivorUnlocked(PreviewIndex);
            var requirement = CharacterUnlockRules.ForIndex(PreviewIndex);

            if (Stage != null && Stage.HunterMode)
            {
                if (_guestBadge != null) _guestBadge.text = "★  HOST OF THE EVENING  ·  BAD BOY MANOR  ★";
                _name.text = "P. DIDDY";
                _variant.text = "HUNTER  ·  MANSION HOST & PARTY BOSS";
                _flavor.text = "The estate is locked down, the baby oil is pressurized, and the 360 contracts are on the table. Keep the guests from uploading the evidence before sunrise.";
                _status.text = "UNLOCKED  /  PLAYING AS P. DIDDY";
                _status.color = HollywoodUiTheme.Gold;
                _requirement.text = $"Guest fallback: {cleanName}  ·  click any guest card below to switch to Guest";
                _progressTrack.gameObject.SetActive(false);
                _confirm.interactable = Stage.Ready && !_committing;
                _confirm.GetComponentInChildren<Text>().text = FlowMode != MenuFlowMode.Standalone ? "NEXT: SELECT STAGE >" : "LOCK IN P. DIDDY";
            }
            else if (OwnSlot >= 0)
            {
                if (_guestBadge != null) _guestBadge.text = $"★  MY CHARACTERS  ·  {OwnSlot + 1} OF {CreatedCharacters.Count}  ★";
                _name.text = cleanName;
                _variant.text = "ONE OF A KIND  ·  MADE BY YOU";
                _flavor.text = "Not on anybody's guest list. Walked in like they owned the place anyway.";
                _status.text = OwnSlot == CreatedCharacters.Active ? "CREATED  /  YOUR PICK" : "CREATED";
                _status.color = HollywoodUiTheme.Gold;
                _requirement.text = Stage.Ready ? "Your survivor. Your entrance.\nLock in when you're ready." : "Character preview unavailable. Try opening this screen again.";
                _progressTrack.gameObject.SetActive(false);
                _confirm.interactable = Stage.Ready && !_committing;
                _confirm.GetComponentInChildren<Text>().text = FlowMode != MenuFlowMode.Standalone ? "NEXT: SELECT STAGE >" : "LOCK IN " + cleanName;
            }
            else
            {
                if (_guestBadge != null) _guestBadge.text = $"★  VIP GUEST LIST  ·  INVITE #{PreviewIndex + 1:00} OF {SurvivorCharacters.Count:00}  ★";
                _name.text = cleanName;
                string roleTag = RoleSubtitles[PreviewIndex % RoleSubtitles.Length];
                var roleParts = roleTag.Split('·');
                _variant.text = bracket >= 0
                    ? $"{name.Substring(bracket + 2).TrimEnd(')').ToUpperInvariant()}  ·  {roleParts[roleParts.Length - 1].Trim()}"
                    : roleTag;
                _flavor.text = _flavors[PreviewIndex % _flavors.Length];
                _status.text = unlocked ? (PreviewIndex == pick ? "UNLOCKED  /  YOUR PICK" : "UNLOCKED") : "LOCKED  /  PREVIEW";
                _status.color = unlocked ? HollywoodUiTheme.Gold : HollywoodUiTheme.Muted;
                _requirement.text = !Stage.Ready ? "Character preview unavailable. Try opening this screen again."
                    : unlocked ? "Your survivor. Your entrance.\nLock in when you're ready."
                    : CharacterUnlockRules.RequirementWithProgress(requirement, stats);
                _progressTrack.gameObject.SetActive(!unlocked);
                if (requirement != null) _progress.rectTransform.anchorMax = new Vector2((float)requirement.Progress(stats) / Mathf.Max(1, requirement.Goal), 1);
                _confirm.interactable = unlocked && Stage.Ready && !_committing;
                _confirm.GetComponentInChildren<Text>().text = !unlocked
                    ? "SURVIVOR LOCKED"
                    : FlowMode != MenuFlowMode.Standalone
                        ? "NEXT: SELECT STAGE >"
                        : "LOCK IN " + cleanName;
            }

            _count.text = $"{CharacterUnlockRules.UnlockedCount(stats)} / {SurvivorCharacters.Count} SURVIVORS UNLOCKED";
            if (_venueButton != null)
            {
                _venueButton.gameObject.SetActive(!_lobby && _menu != null);
                _venueButton.GetComponentInChildren<Text>().text = FlowMode != MenuFlowMode.Standalone ? "STEP 2: SELECT STAGE >" : "CHOOSE VENUE >";
            }
            for (int i = 0; i < _cards.Length; i++)
            {
                bool open = PlayerProgress.IsSurvivorUnlocked(i);
                var goal = CharacterUnlockRules.ForIndex(i);
                bool onStage = i == PreviewIndex && OwnSlot < 0;
                _cardRules[i].color = onStage ? HollywoodUiTheme.Gold : Color.clear;
                _cardStatus[i].text = !open ? $"LOCKED  ·  {goal?.Progress(stats) ?? 0}/{goal?.Goal ?? 0} MATCHES"
                    : onStage ? "ON STAGE" : i == pick ? "YOUR PICK" : "UNLOCKED";
                _cardStatus[i].color = onStage ? HollywoodUiTheme.Gold : HollywoodUiTheme.Muted;
                _cardPresentation[i].Show(onStage, i == pick, open);
            }
            RefreshOwnCharacters();
            UiNavigation.Wire(_canvas.transform, focus: false, byLayout: true);
        }

        private void RefreshModeSetupCard()
        {
            if (FlowMode == MenuFlowMode.Standalone)
            {
                _steps.text = "BROWSE    ▸    <color=#F5D17A>PREVIEW</color>    ▸    LOCK IN";
                if (_liveHeader != null) _liveHeader.text = "VIP GUEST LIST";
                return;
            }
            if (FlowMode == MenuFlowMode.Solo && _menu != null)
            {
                _steps.text = "<color=#F5D17A>1. GUEST LIST</color>     ▸     2. THE VENUE     ▸     3. START SOLO PARTY";
                if (_liveHeader != null) _liveHeader.text = "SOLO PARTY  ·  GUEST & ROLE";
                if (_modeHeader != null) _modeHeader.text = "★  VIP PARTY RULES  ★";
                if (_soloRoleBtn != null) _soloRoleBtn.GetComponentInChildren<Text>().text = $"PLAY AS: {_menu.SoloRoleSummary().ToUpperInvariant()}  ·  CHANGE";
                if (_soloDifficultyBtn != null) _soloDifficultyBtn.GetComponentInChildren<Text>().text = $"DIFF: {_menu.SoloDifficultyChoice.ToString().ToUpperInvariant()}";
                if (_soloGuestsBtn != null) _soloGuestsBtn.GetComponentInChildren<Text>().text = $"GUESTS: {_menu.SoloGuestsChoice}";
                if (_modeBlurb != null) _modeBlurb.text = $"{SoloRules.DifficultyBlurb(_menu.SoloDifficultyChoice)}  ·  Dare +{DiddyDareRules.SoloBonus:N0}";
            }
            else if (FlowMode == MenuFlowMode.QuickPlay && _menu != null)
            {
                _steps.text = "<color=#F5D17A>1. VIP CHECK-IN</color>     ▸     2. THE VENUE     ▸     3. ENTER PARTY";
                if (_liveHeader != null) _liveHeader.text = "QUICK PLAY  ·  VIP CHECK-IN";
                if (_modeHeader != null) _modeHeader.text = "★  VIP GUEST CHECK-IN  ★";
                if (_qpRoleBtn != null) _qpRoleBtn.GetComponentInChildren<Text>().text = $"PREFERRED ROLE: {_menu.QuickPlayRoleSummary().ToUpperInvariant()}  ·  CHANGE";
                if (_qpOpponentBtn != null) _qpOpponentBtn.GetComponentInChildren<Text>().text = _menu.QuickPlayOpponentSummary();
            }
            else if (FlowMode == MenuFlowMode.Hangout)
            {
                _steps.text = "<color=#F5D17A>1. GUEST CHECK-IN</color>     ▸     2. THE VENUE     ▸     3. OPEN HANGOUT";
                if (_liveHeader != null) _liveHeader.text = "VIP HANGOUT  ·  GUEST CHECK-IN";
                if (_modeHeader != null) _modeHeader.text = "★  PRIVATE HANGOUT LOUNGE  ★";
            }
        }

        public void Confirm()
        {
            if (_committing || !Stage.Ready) return;
            bool unlocked = PlayerProgress.IsSurvivorUnlocked(PreviewIndex);
            if (!Stage.HunterMode && !unlocked) return;
            SavePick();
            _committing = true; _confirm.interactable = false;
            _confirm.GetComponentInChildren<Text>().text = FlowMode != MenuFlowMode.Standalone ? "OPENING STAGE SELECT..." : "YOU'RE ON THE LIST";
            _steps.text = FlowMode != MenuFlowMode.Standalone
                ? "STEP 1: LOCKED IN    —    <color=#E85738>STEP 2: SELECT STAGE</color>"
                : "BROWSE    —    PREVIEW    —    <color=#E85738>LOCKED IN</color>";
            foreach (var button in _canvas.GetComponentsInChildren<Button>()) button.interactable = false;
            Stage.Celebrate(); AudioManager.Instance?.Play2D(SoundCue.ItemPickup);
            StartCoroutine(FinishConfirmation());
        }

        private IEnumerator FinishConfirmation()
        {
            float wait = Stage.Still ? .12f : (FlowMode != MenuFlowMode.Standalone ? .32f : .65f);
            yield return new WaitForSecondsRealtime(wait);
            var confirmed = _onConfirmed; _onConfirmed = null;
            var flow = FlowMode;
            var menu = _menu;
            Dismiss();
            confirmed?.Invoke();
            if (flow != MenuFlowMode.Standalone && menu != null)
                MapSelectionUI.OpenFlow(flow, menu);
        }

        private void SwitchToMapSelection()
        {
            if (_committing) return;
            if (Stage.Ready) SavePick();
            var confirmed = _onConfirmed; _onConfirmed = null;
            var flow = FlowMode;
            var menu = _menu != null ? _menu : FindAnyObjectByType<MainMenuUI>();
            Dismiss();
            confirmed?.Invoke();
            if (flow != MenuFlowMode.Standalone && menu != null)
                MapSelectionUI.OpenFlow(flow, menu);
            else if (menu != null)
                menu.OpenActiveMapPicker();
            else
                MapSelectionUI.Open();
        }

        public void Cancel()
        {
            if (_committing) return;
            AudioManager.Instance?.Play2D(SoundCue.UiClick);
            var flow = FlowMode;
            var menu = _menu;
            Dismiss();
            if (flow != MenuFlowMode.Standalone && menu != null)
                menu.ClosePage();
        }

        private void Dismiss()
        {
            if (Instance != this) return;
            Instance = null;
            _dismissedThroughFrame = Time.frameCount + 1;
            if (_canvas != null) _canvas.gameObject.SetActive(false);
            Stage?.StopRendering();
            RestoreBackground();
            Cursor.lockState = _oldLock; Cursor.visible = _oldCursor;
            _menu?.SyncFlowRoots();
            if (_previousSelection != null && _previousSelection.activeInHierarchy && EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(_previousSelection);
            Destroy(gameObject);
        }

        private void SceneChanged(Scene previous, Scene next) => Dismiss();
        private void CharacterUnlocked(CharacterUnlockDefinition character) { if (!_committing) Refresh(); }

        private void Update()
        {
            if (Instance != this) return;
            // A remote host starting the round takes precedence over a character preview.
            if (_lobby && (NetworkPlayerCharacter.LocalPlayer == null || MatchStateNetwork.Instance == null || MatchStateNetwork.Instance.Phase.Value == MatchPhase.Playing))
            { Dismiss(); return; }
            Cursor.lockState = CursorLockMode.None; Cursor.visible = !GameControls.UsingController;
            _revealTime += Time.unscaledDeltaTime;
            _identityFade.alpha = Stage.Still ? 1 : Mathf.Lerp(.35f, 1, Mathf.SmoothStep(0, 1, _revealTime / .22f));
            if (_width != Screen.width || _height != Screen.height) { Stage.Resize(); _view.texture = Stage.Target; Layout(); }
            if (!PlayerMenuUI.HasInputFocus || PlayerMenuUI.IsKeyboardOpen || _openedFrame == Time.frameCount) return;
            if (GameControls.BackPressed && !_committing) { Cancel(); return; }
            if (_committing) return;
            PaintPoseMode();
            var pad = Gamepad.current;
            if (pad != null)
            {
                if (pad.leftShoulder.wasPressedThisFrame) FocusPreview(PreviewIndex - 1);
                if (pad.rightShoulder.wasPressedThisFrame) FocusPreview(PreviewIndex + 1);
                Vector2 stick = pad.rightStick.ReadValue();
                if (Mathf.Abs(stick.x) > .18f) Stage.Orbit(stick.x * 100 * Time.unscaledDeltaTime);
                if (Mathf.Abs(stick.y) > .18f) Stage.Zoom(stick.y * .25f * Time.unscaledDeltaTime);
            }
            // Directional navigation across portraits also updates the live model, before submit is pressed.
            var selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            for (int i = 0; i < _cards.Length; i++) if (selected == _cards[i].gameObject && (i != PreviewIndex || OwnSlot >= 0)) { Preview(i); break; }
            UiNavigation.RestoreFocus(_canvas.transform, FocusName, byLayout: true);
            string mode = GameControls.UsingController ? (GameControls.PlayStation ? "ps" : "pad") : PhoneHudLayout.Compact ? "touch" : "mouse";
            if (mode != _footerMode)
            {
                _footerMode = mode;
                _footer.text = GameControls.UsingController ? $"{GameControls.LB} / {GameControls.RB}  BROWSE     RIGHT STICK  ROTATE / ZOOM     {GameControls.South}  SELECT     {GameControls.East}  BACK"
                    : PhoneHudLayout.Compact ? "TAP A SURVIVOR  ·  SWIPE TO ROTATE  ·  LOCK IN TO CONFIRM" : "BROWSE SURVIVORS  ·  DRAG TO ROTATE  ·  SCROLL TO ZOOM";
            }
        }

        private void FocusPreview(int index)
        {
            Preview(index);
            EventSystem.current?.SetSelectedGameObject(_cards[PreviewIndex].gameObject);
        }

        private void RefreshMotion()
        {
            _motionButton.GetComponentInChildren<Text>().text = Stage.Still ? "MOTION: OFF" : "MOTION: ON";
            _poseButton.interactable = !Stage.Still;
            UiNavigation.Wire(_canvas.transform, focus: false, byLayout: true);
        }

        private void PaintPoseMode()
        {
            bool posing = Stage.Posing;
            if (_paintedPose == posing) return;
            _paintedPose = posing;
            PaintMode(_idleButton, !posing); PaintMode(_poseButton, posing);
        }

        private static void PaintMode(Button button, bool active)
        {
            var colors = button.colors; colors.normalColor = active ? new Color(.44f, .08f, .24f, 1f) : HollywoodUiTheme.ButtonInk; button.colors = colors;
        }

        private void Layout() => Layout(Screen.width, Screen.height);

        private void Layout(int viewWidth, int viewHeight)
        {
            _width = viewWidth; _height = viewHeight; _portrait = _width < _height * 1.25f;
            LayoutOwnCharacters(_portrait);
            if (!_portrait)
            {
                Bounds(_shade, 0, 0, .315f, 1);
                Bounds(_info, .035f, .31f, .29f, .83f);
                Bounds(_confirm.GetComponent<RectTransform>(), .035f, .145f, .285f, .24f);
                Bounds(_count.rectTransform, .035f, .255f, .30f, .295f);
                Bounds(_rail, .335f, .095f, .965f, .285f);
                Bounds(_controls, .35f, .298f, .965f, .336f);
                _controls.Find("RotateHint").gameObject.SetActive(true);
                Bounds((RectTransform)_controls.Find("RotateSurvivorLeft"), .27f, 0, .34f, 1);
                Bounds((RectTransform)_controls.Find("RotateSurvivorRight"), .35f, 0, .42f, 1);
                Bounds((RectTransform)_controls.Find("SurvivorIdleButton"), .45f, 0, .57f, 1);
                Bounds((RectTransform)_poseButton.transform, .59f, 0, .71f, 1);
                Bounds((RectTransform)_controls.Find("SurvivorResetViewButton"), .73f, 0, .84f, 1);
                Bounds((RectTransform)_motionButton.transform, .86f, 0, 1, 1);
                Bounds((RectTransform)_content.Find("SurvivorOrbitArea"), .32f, .37f, .98f, .90f);
                UiNavigation.Wire(_canvas.transform, focus: false, byLayout: true);
                return;
            }
            Bounds(_shade, 0, 0, .43f, 1);
            Bounds(_info, .035f, .36f, .40f, .82f);
            Bounds(_confirm.GetComponent<RectTransform>(), .035f, .265f, .40f, .33f);
            Bounds(_count.rectTransform, .035f, .335f, .44f, .36f);
            Bounds(_rail, .035f, .105f, .965f, .23f);
            Bounds(_controls, .46f, .265f, .965f, .315f);
            _controls.Find("RotateHint").gameObject.SetActive(false);
            Bounds((RectTransform)_controls.Find("RotateSurvivorLeft"), 0, 0, .15f, 1);
            Bounds((RectTransform)_controls.Find("RotateSurvivorRight"), .17f, 0, .32f, 1);
            Bounds((RectTransform)_controls.Find("SurvivorIdleButton"), .34f, 0, .48f, 1);
            Bounds((RectTransform)_poseButton.transform, .50f, 0, .64f, 1);
            Bounds((RectTransform)_controls.Find("SurvivorResetViewButton"), .66f, 0, .80f, 1);
            Bounds((RectTransform)_motionButton.transform, .82f, 0, 1, 1);
            Bounds((RectTransform)_content.Find("SurvivorOrbitArea"), .43f, .34f, .98f, .89f);
            UiNavigation.Wire(_canvas.transform, focus: false, byLayout: true);
        }

        private static void Bounds(RectTransform rect, float x0, float y0, float x1, float y1)
        { rect.anchorMin = new Vector2(x0, y0); rect.anchorMax = new Vector2(x1, y1); rect.offsetMin = rect.offsetMax = Vector2.zero; }

        private static RawImage Raw(Transform parent, string name, Texture texture, Vector2 min, Vector2 max)
        {
            var image = new GameObject(name, typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            image.transform.SetParent(parent, false); image.rectTransform.anchorMin = min; image.rectTransform.anchorMax = max;
            image.rectTransform.offsetMin = image.rectTransform.offsetMax = Vector2.zero; image.texture = texture; return image;
        }

        private static RectTransform Rule(Transform parent, string name, float x0, float y0, float x1, float y1, Color color)
        {
            var rule = UiFactory.CreatePanel(parent, name, new Vector2(x0, y0), new Vector2(x1, y1), Vector2.zero, Vector2.zero, color);
            rule.GetComponent<Image>().raycastTarget = false; return rule;
        }

        private static Text Text(Transform parent, string name, string text, float x0, float y0, float x1, float y1, int size, Color? color = null)
        {
            var label = UiFactory.CreateText(parent, name, text, size, TextAnchor.MiddleLeft, color ?? HollywoodUiTheme.Paper,
                new Vector2(x0, y0), new Vector2(x1, y1), Vector2.zero, Vector2.zero);
            HollywoodUiTheme.ApplyDisplayFont(label);
            label.resizeTextForBestFit = true; label.resizeTextMinSize = 9; label.resizeTextMaxSize = size;
            label.verticalOverflow = VerticalWrapMode.Truncate; return label;
        }

        private static Button Button(Transform parent, string name, string text, float x0, float y0, float x1, float y1, UnityEngine.Events.UnityAction action, bool primary = false)
        {
            var button = UiFactory.CreateButton(parent, name, text, 16, HollywoodUiTheme.ButtonInk, HollywoodUiTheme.Paper,
                new Vector2(x0, y0), new Vector2(x1, y1), Vector2.zero, Vector2.zero, action);
            HollywoodUiTheme.StyleButton(button, primary);
            var label = button.GetComponentInChildren<Text>(); label.resizeTextForBestFit = true; label.resizeTextMinSize = 9; label.resizeTextMaxSize = 16;
            return button;
        }

        private void OnDestroy()
        {
            SceneManager.activeSceneChanged -= SceneChanged; PlayerProgress.CharacterUnlocked -= CharacterUnlocked;
            RestoreBackground();
            if (Instance == this) { Instance = null; Cursor.lockState = _oldLock; Cursor.visible = _oldCursor; }
        }

        private void RestoreBackground()
        {
            if (_backgroundCamera == null) return;
            if ((Instance == null || Instance == this) && !MapSelectionUI.IsOpen)
                _backgroundCamera.enabled = _backgroundCameraEnabled;
            _backgroundCamera = null;
        }
    }
}
