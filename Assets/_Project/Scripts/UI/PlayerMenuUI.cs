using System;
using System.Collections.Generic;
using System.Linq;
using ProjectHollywood.Audio;
using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using ProjectHollywood.Progression;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ProjectHollywood.UI
{
    /// <summary>Local pause/settings overlay shared by every saved scene; network simulation keeps running.</summary>
    [DefaultExecutionOrder(-200)]
    public sealed partial class PlayerMenuUI : MonoBehaviour
    {
        private enum Page { Closed, Pause, Video, Controls, DisplayConfirmation, LeaveConfirmation, Keyboard, Voice, Stats, Characters, HowToPlay, Gameplay, Map, RestartConfirmation, Hangout, HangoutFriends, HangoutGames, HangoutTv, HangoutTvScreen, HangoutTvSettings, HangoutTvRecent, HangoutTvKeyboard, HangoutScores, ControllerMap, HangoutTravel }
        public static PlayerMenuUI Instance { get; private set; }
        public static bool IsOpen => Instance != null && Instance._page != Page.Closed;
        /// <summary>The HANGOUT TV screen page is up: the TV keeps drawing wherever you stand (HangoutTvPresenter).</summary>
        public static bool TvScreenOpen => Instance != null && Instance._page == Page.HangoutTvScreen;
        /// <summary>That page's picture is filling the phone (full screen).</summary>
        public static bool TvScreenBig => TvScreenOpen && Instance._tvBig;
        public static bool BlocksGameplay => IsOpen || SurvivorSelectionUI.BlocksInput || MapSelectionUI.BlocksInput || PhotoMode.Active || Time.frameCount <= _blockThroughFrame;
        public static bool HasInputFocus => Application.isFocused
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            || AllowUnfocusedReviewInput
#endif
            ;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public static bool AllowUnfocusedReviewInput { get; set; }
        /// <summary>Tests: run the build's keep-or-revert display confirmation in the editor too.</summary>
        public static bool ConfirmDisplayInEditor { get; set; }
#endif
        private static int _blockThroughFrame = -1;
        private Page _page;
        private bool _fromPause, _restoreCursorLock;
        private Canvas _canvas;
        private RectTransform _panel;
        private GameObject _previousSelection;
        private readonly List<OptionStepper> _rows = new List<OptionStepper>();
        private readonly List<Vector2Int> _resolutions = new List<Vector2Int>();
        private int _resolutionIndex, _displayMode;
        private int _oldWidth, _oldHeight;
        private FullScreenMode _oldMode;
        private float _displayDeadline;
        private bool _displayPending;
        private Text _countdown;
        private InputField _textField;
        private string _textBuffer;
        private Text _entryLabel;
        private readonly Color _paper = HollywoodUiTheme.Paper;
        private readonly Color _accent = HollywoodUiTheme.Coral;
        private PlayerSettingsData Settings => RuntimePlayerSettings.Data;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install()
        {
            if (Instance != null) return;
            var go = new GameObject("Player menus and preferences");
            DontDestroyOnLoad(go);
            go.AddComponent<PlayerMenuUI>();
        }

        private void Awake()
        {
            Instance = this;
            _blockThroughFrame = -1;
            GameControls.ResetDevice();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            AllowUnfocusedReviewInput=false;
#endif
            RuntimePlayerSettings.Initialize();
            SceneManager.sceneLoaded += SceneLoaded;
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= SceneLoaded;
            if (Instance != this) return;
            if (_displayPending) RevertDisplay(false);
            RuntimePlayerSettings.Shutdown();
            Instance = null;
        }

        private void SceneLoaded(Scene scene, LoadSceneMode mode)
        {
            // Netcode also loads additive scenes; only a return to the front end dismisses a match menu.
            if (scene.name == "MainMenu" || scene.name == "Bootstrap") Close(false);
        }

        private int _padCount;

        // A controller that drops out mid-match pauses a solo match instead of leaving the player standing there.
        private void WatchControllerDrop()
        {
            int pads = UnityEngine.InputSystem.Gamepad.all.Count;
            if (pads < _padCount && GameControls.UsingController && SoloMatch.Active && !IsOpen && _page == Page.Closed &&
                NetworkPlayerCharacter.LocalPlayer != null && !TouchControls.Enabled)
                OpenPause();
            _padCount = pads;
        }

        public static bool IsKeyboardOpen => Instance != null && Instance._page == Page.Keyboard;

        private void Update()
        {
            bool wasTouch = TouchControls.Active;
            GameControls.UpdateDevice();
            if (wasTouch && !TouchControls.Active) CancelTouchInput(preserveControllerSprint: true);
            RuntimePlayerSettings.FollowScreen();
            AutoResolution.Tick(NetworkPlayerCharacter.LocalPlayer != null, !IsOpen && HasInputFocus);
            WatchControllerDrop();
            if (_page != Page.Keyboard && (SurvivorSelectionUI.BlocksInput || MapSelectionUI.BlocksInput)) return;
            if (IsOpen)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = !GameControls.UsingController;
                if (_displayPending)
                {
                    float remaining = _displayDeadline - Time.unscaledTime;
                    if (_countdown != null) _countdown.text = $"Reverting in {Mathf.Max(0, Mathf.CeilToInt(remaining))} seconds";
                    if (remaining <= 0) { RevertDisplay(); return; }
                }
                if (!HasInputFocus) return;
                // (On the TV's screen page, Start is the address bar: TvScreenPad.)
                if (GameControls.BackPressed || (_page != Page.HangoutTvScreen && GameControls.Pressed(UnityEngine.InputSystem.Gamepad.current?.startButton))) { Back(); return; }
                // M shuts the map it opened (from the pause menu's MAP button it goes back there, like Back).
                if (_page == Page.Map && GameControls.MapPressed) { Back(); return; }
                if (_page == Page.HangoutTvScreen) TvScreenPad();   // a controller drives this page like a mouse
                else if (_panel != null) UiNavigation.RestoreFocus(_panel, byLayout: true);
                UpdateGameplayHint();
                UpdateMap();
                UpdateHangoutPage();
            }
            else if (PhotoMode.Active) { }   // photo mode reads its own keys (Esc / B go back to this menu)
            else if (HasInputFocus && TouchControls.Enabled && GameControls.SystemBackPressed && PhoneHudLayout.ActionsExpanded)
                PhoneHudLayout.ActionsExpanded = false;
            else if (HasInputFocus && GameControls.PausePressed && NetworkPlayerCharacter.LocalPlayer != null)
                OpenPause();
            else if (HasInputFocus && GameControls.MapPressed && NetworkPlayerCharacter.LocalPlayer != null && MapAvailable)
                OpenMap();
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused && TouchControls.Enabled) CancelTouchInput();
            // The system's own sheets (sharing an invite, the mic prompt) take focus for a moment; that isn't stepping away.
            if (focused) { ProjectHollywood.Platform.PlatformServices.SystemSheetOpen = false; return; }
            if (ProjectHollywood.Platform.PlatformServices.SystemSheetOpen || VoiceMicrophone.Asking || ProjectHollywood.Ads.PostMatchAds.Showing) return;
            if (!HasInputFocus && _page == Page.Closed && NetworkPlayerCharacter.LocalPlayer != null) OpenPause();
        }

        // Phones: Android can send the game to the background without a focus change first. A solo match still stops
        // (Begin pauses it), and the pause menu is waiting on the way back instead of the match carrying straight on.
        private void OnApplicationPause(bool paused)
        {
            if (!paused || RuntimePlayerSettings.DesktopDisplay) return;
            CancelTouchInput();
            if (ProjectHollywood.Platform.PlatformServices.SystemSheetOpen || VoiceMicrophone.Asking || ProjectHollywood.Ads.PostMatchAds.Showing) return;
            if (_page == Page.Closed && NetworkPlayerCharacter.LocalPlayer != null) OpenPause();
        }

        private void Begin(bool fromPause)
        {
            if (_page != Page.Closed) return;
            if (TouchControls.Enabled) CancelTouchInput();
            _fromPause = fromPause;
            _restoreCursorLock = Cursor.lockState == CursorLockMode.Locked;
            _previousSelection = EventSystem.current?.currentSelectedGameObject;
            NetworkPlayerCharacter.LocalPlayer?.StopLocalInputForMenu();
            NetworkPlayerCharacter.LocalPlayer?.SetCursorLocked(false);
            // Only a solo match really stops; in multiplayer the match carries on for everyone else.
            if (NetworkPlayerCharacter.LocalPlayer != null) SoloMatch.SetPaused(true);
        }

        public void OpenPause()
        {
            Begin(true);
            ShowPause();
        }

        private static void CancelTouchInput(bool preserveControllerSprint = false)
        {
            TouchControls.Reset();
            PhoneHudLayout.ActionsExpanded = false;
            if (preserveControllerSprint) NetworkPlayerCharacter.LocalPlayer?.StopLocalInputForControllerHandoff();
            else NetworkPlayerCharacter.LocalPlayer?.StopLocalInputForMenu();
        }

        public void OpenSettings()
        {
            Begin(NetworkPlayerCharacter.LocalPlayer != null);
            ReadDisplayOptions();
            ShowVideo();
        }

        public void OpenStats()
        {
            Begin(NetworkPlayerCharacter.LocalPlayer != null);
            ShowStats();
        }

        private void Build(string title, Page page)
        {
            _page = page;
            _rows.Clear();
            if (EventSystem.current != null) EventSystem.current.sendNavigationEvents = true;   // (the TV screen page turns it off)
            if (_canvas == null)
            {
                _canvas = UiFactory.EnsureCanvasAndEventSystem("PlayerMenuCanvas");
                _canvas.transform.SetParent(transform, false);
            }
            _canvas.sortingOrder = page == Page.Keyboard ? 200 : 100;
            _canvas.gameObject.SetActive(true);
            for (int i = _canvas.transform.childCount - 1; i >= 0; i--)
            {
                var child = _canvas.transform.GetChild(i).gameObject;
                child.SetActive(false);
                Destroy(child);
            }
            var art = UiFactory.CreatePanel(_canvas.transform, "MansionAtmosphere", Vector2.zero, Vector2.one,
                Vector2.zero, Vector2.zero, Color.white);
            HollywoodUiTheme.ApplyMansionBackdrop(art.GetComponent<Image>(), .13f);
            var shade = UiFactory.CreatePanel(_canvas.transform, "MenuBackdrop", Vector2.zero, Vector2.one,
                Vector2.zero, Vector2.zero, new Color(.018f, .008f, .028f, .78f));
            shade.GetComponent<Image>().raycastTarget = true;
            Transform content = SafeAreaFitter.ContentRoot(_canvas.transform);
            bool phone = PhoneHudLayout.Compact;
            _panel = UiFactory.CreatePanel(content, "PlayerMenuPanel", phone ? new Vector2(.035f, .04f) : new Vector2(.13f, .08f),
                phone ? new Vector2(.965f, .96f) : new Vector2(.87f, .92f), Vector2.zero, Vector2.zero, new Color(.032f, .014f, .048f, .96f));
            HollywoodUiTheme.FramePanel(_panel, HollywoodUiTheme.ChampagneBorder, .004f, .008f);
            var heading = Label(title, .045f, .905f, .95f, .99f, 32);
            HollywoodUiTheme.ApplyHeroTitleFont(heading);
            UiFactory.CreatePanel(_panel, "Accent", new Vector2(.045f, .894f), new Vector2(.955f, .898f),
                Vector2.zero, Vector2.zero, HollywoodUiTheme.ChampagneBorder);
            UiFactory.CreatePanel(_panel, "AccentDiamond", new Vector2(.045f, .893f), new Vector2(.18f, .900f),
                Vector2.zero, Vector2.zero, HollywoodUiTheme.Gold);
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = !GameControls.UsingController;
        }

        private Text Label(string text, float x0, float y0, float x1, float y1, int size = 17)
            => UiFactory.CreateText(_panel, "Label", text, size, TextAnchor.MiddleLeft, _paper, new Vector2(x0, y0), new Vector2(x1, y1), Vector2.zero, Vector2.zero);

        private Button Button(string name, string text, float x0, float y0, float x1, float y1, UnityEngine.Events.UnityAction action)
        {
            bool primary = name == "ResumeButton" || name == "ApplyDisplayButton" || name == "KeepDisplayButton" ||
                name == "ConfirmLeaveButton" || name == "RestartSoloButton" || name == "DoneKey";
            var button = UiFactory.CreateButton(_panel, name, text, 17,
                primary ? _accent : HollywoodUiTheme.ButtonInk, _paper,
                new Vector2(x0, y0), new Vector2(x1, y1), Vector2.zero, Vector2.zero, action);
            HollywoodUiTheme.StyleButton(button, primary);
            return button;
        }

        // Pages navigate by where their buttons are (UiNavigationRules); a page of settings rows keeps the flat order.
        private void Finish(string preferred = null) => UiNavigation.Wire(_panel, preferred, byLayout: true);

        private static bool UnstickAvailable(NetworkPlayerCharacter me)
        {
            var match = MatchStateNetwork.Instance;
            return me != null && me.IsSpawned && !me.IsBot.Value && me.IsAlive.Value && me.Role.Value != PlayerRole.Spectator &&
                match != null && match.IsSpawned && match.Phase.Value == MatchPhase.Playing;
        }

        private void ShowPause()
        {
            Build("PAUSED", Page.Pause);
            string dare = DiddyDares.Mine == DiddyDare.None ? "" : "\n" + DiddyDares.Status + (SoloMatch.Active ? $" (+{DiddyDareRules.SoloBonus:N0})" : " (secret)");
            bool hangout = HangoutLive;
            var me = NetworkPlayerCharacter.LocalPlayer;
            // A controller has no button to hold for push-to-talk, so its mic is a switch, and this is it (off until the
            // player turns it on: VoiceInputRules.PushToTalkHeld). Keyboards hold N and touch screens have TALK.
            var voice = VoiceChatDirector.Instance != null ? VoiceChatDirector.Instance.Voice : null;
            bool padMic = voice != null && voice.DesiredEnabled && VoiceMicrophone.CanTalk && GameControls.UsingController && me != null && !SoloMatch.Active;
            Label((SoloMatch.Active ? $"Solo match paused · {SoloMatch.Difficulty}. Diddy is frozen mid-step until you resume."
                : hangout ? "Hangout · everyone keeps going while this menu is open. Invite people from HANGOUT."
                : "The multiplayer match continues while this menu is open.") + dare, .045f, .78f, padMic ? .68f : .96f, .89f, dare.Length > 0 ? 15 : 17);
            if (padMic)
            {
                Button micButton = null;
                string MicLabel() => "MIC: " + ((voice.PushToTalk ? NetVivoxVoiceService.PadMicOpen : !voice.IsMicMuted) ? "ON" : "OFF");
                micButton = Button("MicButton", MicLabel(), .70f, .80f, .955f, .875f, () =>
                {
                    if (voice.PushToTalk) voice.TogglePadMic(); else voice.ToggleManualMic();
                    micButton.GetComponentInChildren<Text>().text = MicLabel();
                });
            }
            // Wedged in the map? UNSTICK ME asks the host for clear ground a few metres off (UnstuckRules), from anywhere in a running match.
            bool unstick = UnstickAvailable(me);
            Button("ResumeButton", "RESUME GAME", .15f, .68f, unstick ? .62f : .85f, .77f, () => Close());
            if (unstick) Button("UnstickButton", "UNSTICK ME", .64f, .68f, .85f, .77f, () => { Close(); if (me != null && me.IsSpawned) me.RequestUnstuckRpc(); });
            // Three settings pages side by side; then the map (once the match has one) beside the stats.
            Button("VisualSettingsButton", "VISUAL SETTINGS", .15f, .55f, .37f, .64f, () => { ReadDisplayOptions(); ShowVideo(); });
            Button("ControlsButton", "CONTROLS & AUDIO", .39f, .55f, .61f, .64f, ShowControls);
            Button("GameplaySettingsButton", "GAMEPLAY", .63f, .55f, .85f, .64f, ShowGameplay);
            bool soloMatch = SoloMatch.Active && MatchStateNetwork.Instance != null && MatchStateNetwork.Instance.IsSpawned &&
                MatchStateNetwork.Instance.Phase.Value != MatchPhase.WaitingForPlayers;
            bool map = MapAvailable;
            // A pad gets its button map here too.
            bool padMap = GameControls.UsingController;
            if (map && padMap)
            {
                Button("MapButton", "MAP", .15f, .42f, .37f, .51f, () => ShowMap(false));
                Button("ControllerMapButton", "CONTROLLER", .39f, .42f, .61f, .51f, ShowControllerMap);
                Button("StatsButton", "STATS", .63f, .42f, .85f, .51f, ShowStats);
            }
            else
            {
                if (map) Button("MapButton", "MAP", .15f, .42f, .49f, .51f, () => ShowMap(false));
                else if (padMap) Button("ControllerMapButton", "CONTROLLER", .15f, .42f, .49f, .51f, ShowControllerMap);
                Button("StatsButton", "STATS & ACHIEVEMENTS", map || padMap ? .51f : .15f, .42f, .85f, .51f, ShowStats);
            }
            Button hudButton = null;
            bool photo = PhotoMode.Available;
            string HudButtonLabel() => GameControls.UsingController
                ? $"HUD DETAILS: {(GameplayHudUI.IsHudDetailsVisible ? "ON" : "OFF")}"
                : $"GAMEPLAY HUD: {(GameplayHudUI.IsGameplayHudVisible ? "ON" : "OFF")}";
            hudButton = Button("GameplayHudButton", HudButtonLabel(), .15f, .29f, photo ? .37f : .49f, .38f, () =>
            {
                GameplayHudUI.ToggleHudDetails();
                hudButton.GetComponentInChildren<Text>().text = HudButtonLabel();
            });
            if (photo) Button("PhotoModeButton", "PHOTO MODE", .39f, .29f, .61f, .38f, () => { Close(); PhotoMode.Instance?.Enter(); });
            Button("HowToPlayButton", "HOW TO PLAY", photo ? .63f : .51f, .29f, .85f, .38f, ShowHowToPlay);
            // Bottom row: restart (solo) or the hangout's menu, REPORT BUG (playtests: a screenshot and the log, saved
            // locally, PlaytestReports), then leave.
            bool three = soloMatch || hangout;
            if (soloMatch) Button("RestartSoloButton", "RESTART MATCH", .15f, .16f, .37f, .25f, () => { if (TouchControls.Enabled) ShowRestartConfirmation(); else RestartSolo(); });
            if (hangout) Button("HangoutButton", "HANGOUT", .15f, .16f, .37f, .25f, ShowHangout);
            Button("ReportBugButton", "REPORT BUG", three ? .39f : .15f, .16f, three ? .61f : .49f, .25f, () => { Close(); PlaytestReports.Request(); });
            Button("LeaveSessionButton", hangout ? "LEAVE HANGOUT" : "LEAVE MATCH", three ? .63f : .51f, .16f, .85f, .25f, ShowLeaveConfirmation);
            // Touch screens have none of those keys: they tap, and PAUSE or Back resumes.
            Label(TouchControls.Active ? "Tap an option    ·    PAUSE or Back resumes"
                : $"[{GameControls.PauseLabel} / Esc] Resume    ·    [D-pad / ↑↓] Navigate    ·    [{GameControls.South} / Enter] Select", .08f, .055f, .96f, .12f, 15);
            Finish("ResumeButton");
        }

        private OptionStepper Row(string name, string label, int column, int index, Func<string> value, Action<int> adjust)
        {
            float x0 = column == 0 ? .045f : .52f;
            float x1 = column == 0 ? .48f : .955f;
            // Seven rows a column fit above the footer text (Color grade made the left column seven, 18 Nov 2026).
            float y = .73f - index * .079f;
            var root = UiFactory.CreatePanel(_panel, name, new Vector2(x0, y), new Vector2(x1, y + .068f),
                Vector2.zero, Vector2.zero, HollywoodUiTheme.VelvetCard);
            HollywoodUiTheme.FramePanel(root, HollywoodUiTheme.ChampagneBorder, .004f, .03f);
            var row = root.gameObject.AddComponent<OptionStepper>();
            row.targetGraphic = root.GetComponent<Image>();
            var colors = row.colors;
            colors.normalColor = HollywoodUiTheme.VelvetCard;
            colors.highlightedColor = new Color(.16f, .07f, .22f, .98f);
            colors.selectedColor = new Color(.24f, .09f, .28f, .98f);
            colors.pressedColor = _accent;
            row.colors = colors;
            var settingLabel = UiFactory.CreateText(root, "SettingLabel", label, 16, TextAnchor.MiddleLeft, _paper, new Vector2(.03f, 0), new Vector2(.57f, 1), Vector2.zero, Vector2.zero);
            HollywoodUiTheme.ApplyDisplayFont(settingLabel, true);
            row.valueText = UiFactory.CreateText(root, "SettingValue", "", 16, TextAnchor.MiddleCenter, _paper, new Vector2(.55f, 0), new Vector2(.97f, 1), Vector2.zero, Vector2.zero);
            HollywoodUiTheme.ApplyDisplayFont(row.valueText, true);
            row.valueText.color = HollywoodUiTheme.Gold;
            row.readValue = value;
            row.adjust = direction => { adjust(direction); foreach (var other in _rows) other.Refresh(); };
            row.Refresh();
            _rows.Add(row);
            return row;
        }

        private void Changed(bool custom = true)
        {
            if (custom) Settings.preset = 3;
            RuntimePlayerSettings.Apply();
            RuntimePlayerSettings.Save();
        }

        private void ShowVideo()
        {
            Build("VISUAL SETTINGS", Page.Video);
            Label("↑↓ Select a setting    ·    ←→ Adjust    ·    Graphics save automatically", .045f, .81f, .95f, .88f, 16);
            string[] presets = PlayerSettingsData.PresetNames;
            // Phones and tablets have no window to size, so their left column skips resolution and display mode.
            bool desktop = RuntimePlayerSettings.DesktopDisplay;
            int left = 0;
            Row("QualitySetting", "Quality preset", 0, left++, () => presets[Settings.preset], d => { Settings.SetPreset(Cycle(Settings.preset == 3 ? 2 : Settings.preset, d, 3), !desktop); Changed(false); });
            if (desktop)
            {
                Row("ResolutionSetting", "Resolution", 0, left++, () => $"{_resolutions[_resolutionIndex].x} × {_resolutions[_resolutionIndex].y}", d => _resolutionIndex = Cycle(_resolutionIndex, d, _resolutions.Count));
                Row("DisplayModeSetting", "Display mode", 0, left++, () => _displayMode == 0 ? "Windowed" : "Borderless", d => _displayMode = 1 - _displayMode);
            }
            Row("RenderScaleSetting", "Render scale", 0, left++, () => $"{Settings.renderScale * 100:0}%", d => { Settings.renderScale = Mathf.Clamp(Settings.renderScale + d * .05f, .7f, 1); Changed(); });
            Row("ShadowsSetting", "Shadows", 0, left++, () => new[] { "Low", "Medium", "High" }[Settings.shadows], d => { Settings.shadows = Cycle(Settings.shadows, d, 3); Changed(); });
            // 100% is the game's own look (PlayerSettingsData.DefaultBrightness); the darkest step still reads.
            Row("BrightnessSetting", "Brightness", 0, left++, () => $"{PlayerSettingsData.BrightnessPercent(Settings.brightness)}%", d => { Settings.brightness = PlayerSettingsData.StepBrightness(Settings.brightness, d); Changed(false); });
            // A look over every map's own grade (ColorGradeLooks); Original is the maps as authored. Not part of the presets.
            Row("ColorGradeSetting", "Color grade", 0, left++, () => ColorGradeLooks.Names[ColorGradeLooks.Clamp(Settings.colorGrade)],
                d => { Settings.colorGrade = Cycle(ColorGradeLooks.Clamp(Settings.colorGrade), d, ColorGradeLooks.Names.Length); Changed(false); });
            // Phones take the freed row for the on-screen buttons' size (TouchControlsHud), and drop V-Sync, which Android ignores.
            if (!desktop) Row("TouchButtonsSetting", "Touch buttons", 0, left++, () => TouchControlRules.ButtonSizeNames[TouchControls.ButtonSize], d => TouchControls.ButtonSize = Cycle(TouchControls.ButtonSize, d, 3));
            // Text and cards drawn for a monitor read small on a phone: Large scales every HUD and menu up (UiScale).
            if (!desktop) Row("InterfaceSizeSetting", "Interface size", 0, left++, () => UiScale.Names[UiScale.Setting], d => UiScale.Setting = Cycle(UiScale.Setting, d, UiScale.Names.Length));
            int right = 0;
            // TAA (desktop): smooths the shimmer of fine texture and lighting detail as the camera moves; phones keep MSAA.
            int aaChoices = desktop ? PlayerSettingsData.AntiAliasingNames.Length : 3;
            Row("AntiAliasingSetting", "Anti-aliasing", 1, right++, () => PlayerSettingsData.AntiAliasingNames[Mathf.Min(Settings.antiAliasing, aaChoices - 1)], d => { Settings.antiAliasing = Cycle(Mathf.Min(Settings.antiAliasing, aaChoices - 1), d, aaChoices); Changed(); });
            Row("TextureSetting", "Textures", 1, right++, () => new[] { "Full", "Half", "Quarter" }[Settings.textureLimit], d => { Settings.textureLimit = Cycle(Settings.textureLimit, d, 3); Changed(); });
            if (desktop) Row("VSyncSetting", "V-Sync", 1, right++, () => Settings.vSync ? "On" : "Off", d => { Settings.vSync = !Settings.vSync; Changed(false); });
            // Phones take V-Sync's place for Auto resolution (AutoResolution), showing how far down it is right now.
            else Row("AutoResolutionSetting", "Auto resolution", 1, right++, () => !Settings.autoResolution ? "Off"
                : RuntimePlayerSettings.AutoScale < .995f ? $"On · {RuntimePlayerSettings.AutoScale * 100:0}%" : "On",
                d => { Settings.autoResolution = !Settings.autoResolution; Changed(false); });
            int[] caps = { 30, 60, 90, 120, 144, 0 };
            Row("FrameLimitSetting", "Frame limit", 1, right++, () => Settings.vSync && desktop ? "V-Sync active" : Settings.frameLimit == 0 ? "Unlimited" : $"{Settings.frameLimit} FPS", d => { Settings.frameLimit = caps[Cycle(Array.IndexOf(caps, Settings.frameLimit), d, caps.Length)]; Changed(false); });
            Row("FieldOfViewSetting", "Field of view", 1, right++, () => $"{Settings.fieldOfView:0}°", d => { Settings.fieldOfView = Mathf.Clamp(Settings.fieldOfView + d * 5, 50, 90); Changed(false); });
            Row("ScreenEffectsSetting", "Screen effects", 1, right++, () => PlayerPrefs.GetInt(GameFeelRules.ScreenEffectsPreference, 1) == 1 ? "On" : "Off", d =>
            {
                PlayerPrefs.SetInt(GameFeelRules.ScreenEffectsPreference, 1 - PlayerPrefs.GetInt(GameFeelRules.ScreenEffectsPreference, 1)); PlayerPrefs.Save();
            });
            Label(!desktop ? "Changes save automatically. Auto resolution adjusts world detail; menus stay sharp."
                : Application.isEditor
                ? "Graphics apply as you change them. In the Unity editor the Game view sets the window size; resolution applies in the built game."
                : "Graphics apply as you change them. Resolution and display mode apply with APPLY DISPLAY. V-Sync overrides the frame limit.",
                .045f, desktop ? .175f : .165f, .955f, desktop ? .245f : .192f, desktop ? 13 : 11);
            if (desktop) Button("ApplyDisplayButton", "APPLY DISPLAY", .045f, .065f, .34f, .16f, PreviewDisplay);
            Button("OpenControlsButton", "CONTROLS & AUDIO", .365f, .065f, .70f, .16f, ShowControls);
            Button("SettingsBackButton", "BACK", .725f, .065f, .955f, .16f, Back);
            Finish("QualitySetting");
        }

        private void ShowControls()
        {
            Build("CONTROLS & AUDIO", Page.Controls);
            bool touch = TouchControls.Active;
            Label(touch ? "Tap the arrows to adjust · Saved automatically" : "↑↓ Select    ·    ←→ Adjust    ·    Saved automatically", .045f, .81f, .50f, .88f, 16);
            // The look rows follow the device in hand when the page opens: mouse players tune the mouse, pad and touch
            // players the stick (there's no room for both pairs beside the guide).
            if (RuntimePlayerSettings.DesktopDisplay && !GameControls.UsingController && !TouchControls.Enabled)
            {
                Row("LookSensitivitySetting", "Mouse sensitivity", 0, 0, () => $"{Settings.mouseSensitivity:0.0}×", d => { Settings.mouseSensitivity = Mathf.Clamp(Mathf.Round((Settings.mouseSensitivity + d * .1f) * 10) / 10, .3f, 3f); Changed(false); });
                Row("DeadzoneSetting", "Stick deadzone", 0, 1, () => $"{Settings.stickDeadzone * 100:0}%", d => { Settings.stickDeadzone = Mathf.Clamp(Settings.stickDeadzone + d * .025f, .05f, .35f); Changed(false); });
                Row("InvertLookSetting", "Invert mouse Y", 0, 2, () => Settings.invertMouseY ? "On" : "Off", d => { Settings.invertMouseY = !Settings.invertMouseY; Changed(false); });
            }
            else if (touch)
            {
                Row("LookSensitivitySetting", "Swipe sensitivity", 0, 0, () => $"{Settings.TouchSensitivity / 180f:0.00}×", d => { Settings.touchSensitivity = Mathf.Clamp(Settings.TouchSensitivity + d * 15, 60, 300); Changed(false); });
                Row("TouchButtonsSetting", "Touch buttons", 0, 1, () => TouchControlRules.ButtonSizeNames[TouchControls.ButtonSize], d => TouchControls.ButtonSize = Cycle(TouchControls.ButtonSize, d, 3));
                Row("InvertLookSetting", "Invert swipe Y", 0, 2, () => Settings.InvertTouchY ? "On" : "Off", d => { Settings.invertTouchY = !Settings.InvertTouchY; Changed(false); });
            }
            else
            {
                Row("LookSensitivitySetting", "Look sensitivity", 0, 0, () => $"{Settings.lookSensitivity:0}°/s", d => { Settings.lookSensitivity = Mathf.Clamp(Settings.lookSensitivity + d * 15, 60, 300); Changed(false); });
                Row("DeadzoneSetting", "Stick deadzone", 0, 1, () => $"{Settings.stickDeadzone * 100:0}%", d => { Settings.stickDeadzone = Mathf.Clamp(Settings.stickDeadzone + d * .025f, .05f, .35f); Changed(false); });
                Row("InvertLookSetting", "Invert stick Y", 0, 2, () => Settings.invertLookY ? "On" : "Off", d => { Settings.invertLookY = !Settings.invertLookY; Changed(false); });
            }
            Row("VolumeSetting", "Master volume", 0, 3, () => $"{PlayerPrefs.GetFloat("MasterVolume", .65f) * 100:0}%", d =>
            {
                float volume = Mathf.Clamp01(PlayerPrefs.GetFloat("MasterVolume", .65f) + d * .05f);
                PlayerPrefs.SetFloat("MasterVolume", volume); PlayerPrefs.Save();
                if (AudioManager.Instance != null) AudioManager.Instance.masterVolume = volume;
            });
            Row("LowHealthWarningSetting", "Low HP effect", 0, 4, () => PlayerPrefs.GetInt("ProjectHollywood.LowHealthWarning", 1) == 1 ? "On" : "Off", d =>
            {
                PlayerPrefs.SetInt("ProjectHollywood.LowHealthWarning", 1 - PlayerPrefs.GetInt("ProjectHollywood.LowHealthWarning", 1)); PlayerPrefs.Save();
            });
            Row("CameraShakeSetting", "Camera shake", 0, 5, () => PlayerPrefs.GetInt(CombatFeedbackRules.CameraShakePreference, 1) == 1 ? "On" : "Off", d =>
            {
                PlayerPrefs.SetInt(CombatFeedbackRules.CameraShakePreference, 1 - PlayerPrefs.GetInt(CombatFeedbackRules.CameraShakePreference, 1)); PlayerPrefs.Save();
            });
            // What Diddy and the guests say (CharacterVoice); 0% silences them without touching anything else.
            Row("CharacterVoicesSetting", "Character voices", 0, 6, () => $"{CharacterVoice.Volume * 100:0}%", d =>
                CharacterVoice.Volume = Mathf.Round((CharacterVoice.Volume + d * .1f) * 10f) / 10f);
            // Written for the side you're playing (the old list mixed Diddy's buttons with the guests'); outside a match,
            // a button flips between the two.
            bool inMatch = NetworkPlayerCharacter.LocalPlayer != null && NetworkPlayerCharacter.LocalPlayer.IsSpawned;
            bool diddy = inMatch ? LocalIsDiddy : _guideDiddy;
            var pad = Label(touch ? TouchGuide(diddy) : ControllerGuide(diddy), .53f, .40f, .955f, .80f, 15);
            var keys = Label(touch ? "Tap TALK to switch your microphone on or off.\nAfter an interruption, tap TALK again to speak.\nConnect a controller to use its controls." : SecondGuide(diddy), .53f, .18f, .955f, .40f, 14);
            if (!inMatch)
            {
                Button flip = null;
                flip = Button("ControlsSideButton", diddy ? "SHOWING DIDDY · SWITCH" : "SHOWING GUEST · SWITCH", .53f, .81f, .955f, .88f, () =>
                {
                    _guideDiddy = !_guideDiddy;
                    pad.text = touch ? TouchGuide(_guideDiddy) : ControllerGuide(_guideDiddy);
                    if (!touch) keys.text = SecondGuide(_guideDiddy);
                    flip.GetComponentInChildren<Text>().text = _guideDiddy ? "SHOWING DIDDY · SWITCH" : "SHOWING GUEST · SWITCH";
                });
            }
            Button("ControlsBackButton", "BACK", .045f, .065f, .26f, .16f, Back);
            Button("OpenVoiceButton", "VOICE CHAT", .275f, .065f, .505f, .16f, ShowVoice);
            Button("OpenVideoButton", "VISUAL SETTINGS", .52f, .065f, .955f, .16f, () => { ReadDisplayOptions(); ShowVideo(); });
            Finish("LookSensitivitySetting");
        }

        // Vivox voice chat (VoiceChatDirector). Preferences live in PlayerPrefs so they apply before joining a match.
        private void ShowVoice()
        {
            Build("VOICE CHAT", Page.Voice);
            Label("↑↓ Select    ·    ←→ Change    ·    Right: how loud each player is for you (saved by name)", .045f, .81f, .95f, .88f, 15);
            var voice = VoiceChatDirector.Instance != null ? VoiceChatDirector.Instance.Voice : null;
            bool Pref(string key) => PlayerPrefs.GetInt(key, 1) != 0;
            Row("VoiceEnabledSetting", "Voice chat", 0, 0, () => Pref("ph.voice.enabled") ? "On" : "Off", d =>
            {
                bool next = !Pref("ph.voice.enabled");
                if (voice != null) voice.SetVoiceEnabled(next); else { PlayerPrefs.SetInt("ph.voice.enabled", next ? 1 : 0); PlayerPrefs.Save(); }
            });
            Row("PushToTalkSetting", TouchControls.Enabled ? "Push-to-talk (TALK)" : "Push-to-talk (N)", 0, 1, () => Pref("ph.voice.push_to_talk") ? "On" : "Open mic", d =>
            {
                if (voice != null) voice.TogglePushToTalk();
                else { PlayerPrefs.SetInt("ph.voice.push_to_talk", Pref("ph.voice.push_to_talk") ? 0 : 1); PlayerPrefs.Save(); }
            });
            Row("VoiceSpeakerSetting", "Hear other players", 0, 2, () => PlayerPrefs.GetInt("ph.voice.output_muted", 0) != 0 ? "Muted" : "On", d =>
            {
                if (voice != null) voice.ToggleOutputMuted();
                else { PlayerPrefs.SetInt("ph.voice.output_muted", PlayerPrefs.GetInt("ph.voice.output_muted", 0) != 0 ? 0 : 1); PlayerPrefs.Save(); }
            });
            // A controller has no button to hold, so under push-to-talk its mic is this switch (also MIC in the pause menu):
            // off until the player turns it on, where it used to be always open.
            Row("ControllerMicSetting", "Controller mic", 0, 3, () => !Pref("ph.voice.push_to_talk") ? "Open mic" : NetVivoxVoiceService.PadMicOpen ? "On" : "Off", d =>
            {
                if (!Pref("ph.voice.push_to_talk")) return;   // open mic is the row above's choice
                if (voice != null) voice.TogglePadMic(); else NetVivoxVoiceService.SetPadMicOpen(!NetVivoxVoiceService.PadMicOpen);
            });
            // Phones: the on-screen TALK button, or a line saying how to allow the mic if the player declined it.
            string talk = !VoiceMicrophone.CanTalk ? VoiceMicrophone.ListeningOnly
                : TouchControls.Enabled ? "Touch: tap TALK to switch the mic on or off. Controller: its mic is off until you switch it on."
                : "Keyboard: hold N to talk. Controller: its mic is off until you switch it on (here, or MIC in the pause menu).";
            Label("Lobby and results: everyone hears everyone.\nIn a round: only players within about 30 m hear you.\nOnce you're out, you talk with the other ghosts.\n" + talk,
                .045f, .17f, .48f, .395f, 13);
            var others = VoiceRosterNames();
            if (others.Count == 0) Label("Players show up here once they join your match.", .52f, .62f, .955f, .80f, 15);
            for (int i = 0; i < others.Count && i < 6; i++)
            {
                string name = others[i];
                Row("VoicePlayerSetting" + i, name, 1, i, () => VoicePlayerLevels.Label(NetVoiceLevelList.Get(name)), d =>
                {
                    NetVoiceLevelList.Set(name, Cycle(NetVoiceLevelList.Get(name), d, VoicePlayerLevels.Count));
                    voice?.RefreshLocalMutePreferences();
                });
            }
            Label(voice == null ? "Voice is not running in this session." : "Status: " + voice.LastStatus, .36f, .065f, .955f, .16f, 13);
            Button("VoiceBackButton", "BACK", .045f, .065f, .34f, .16f, ShowControls);
            Finish("VoiceEnabledSetting");
        }

        // Lifetime stats and achievements from PlayerProgress (finished matches only).
        private static string SoloBestsText()
        {
            var text = new System.Text.StringBuilder("\n\nSOLO BESTS   hunter / guest");
            foreach (SoloDifficulty difficulty in Enum.GetValues(typeof(SoloDifficulty)))
            {
                int hunter = SoloMatch.Best(PlayerRole.Hunter, difficulty), guest = SoloMatch.Best(PlayerRole.Survivor, difficulty);
                text.Append($"\n{difficulty}   {(hunter > 0 ? hunter.ToString("N0") : "—")} / {(guest > 0 ? guest.ToString("N0") : "—")}");
            }
            return text.ToString();
        }

        private void ShowStats()
        {
            Build("STATS & ACHIEVEMENTS", Page.Stats);
            var s = PlayerProgress.Stats;
            var totals = Label($"MATCHES   {s.matchesPlayed}\nAs a guest   {s.guestMatches}   (won {s.guestWins})\nAs the hunter   {s.hunterMatches}   (won {s.hunterWins})\n\n" +
                  $"Escapes   {s.escapes}\nStill standing at the end   {s.stillStanding}\nPhotos uploaded   {s.receiptsLeaked}\nHunter stuns   {s.hunterStuns}\nGuests signed   {s.guestsSigned}" +
                  $"\nDiddy's Dares pulled off   {s.daresCompleted}" +
                  SoloBestsText(),
                .045f, .22f, .40f, .86f, 17);
            totals.alignment = TextAnchor.UpperLeft; totals.lineSpacing = 1.2f;
            int unlockedCount = 0;
            var lines = new System.Text.StringBuilder();
            foreach (var achievement in ProgressionRules.Achievements)
            {
                bool unlocked = s.Has(achievement.Id);
                if (unlocked) unlockedCount++;
                string progress = !unlocked && achievement.Goal > 1 ? $"  ({achievement.Progress(s)}/{achievement.Goal})" : "";
                lines.Append(unlocked ? "<color=#8EE59B>+ " : "<color=#8B9096>- ").Append(achievement.Title).Append("</color>   ")
                     .Append(unlocked ? achievement.Description : $"<color=#8B9096>{achievement.Description}{progress}</color>").Append('\n');
            }
            Label($"ACHIEVEMENTS   {unlockedCount} / {ProgressionRules.Achievements.Count}", .44f, .80f, .955f, .86f, 17);
            var list = Label(lines.ToString().TrimEnd(), .44f, .19f, .955f, .79f, 14);
            list.alignment = TextAnchor.UpperLeft; list.lineSpacing = 1.3f;
            Button("CharactersButton", "CHARACTERS", .36f, .065f, .60f, .16f, ShowCharacters);
            Label(RuntimePlayerSettings.DesktopDisplay ? "Counts finished matches only. Saved on this PC." : "Counts finished matches only. Saved on this device.", .62f, .065f, .955f, .16f, 13);
            Button("StatsBackButton", "BACK", .045f, .065f, .34f, .16f, Back);
            Finish("StatsBackButton");
        }

        // Every survivor: who you can pick, and what each locked one asks for (CharacterUnlockRules). BACK returns to stats.
        private void ShowCharacters()
        {
            if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == "MainMenu")
            {
                SurvivorSelectionUI.Open(ShowStats);
                return;
            }
            Build("CHARACTERS", Page.Characters);
            var s = PlayerProgress.Stats;
            int pick = CreatedCharacters.Active >= 0 ? -1 : PlayerProgress.PlayableSurvivor;
            Label($"UNLOCKED   {CharacterUnlockRules.UnlockedCount(s)} / {SurvivorCharacters.Count}", .045f, .80f, .955f, .86f, 17);
            var lines = new System.Text.StringBuilder();
            if (pick < 0) lines.Append("<color=#8EE59B>+ ").Append(CreatedCharacters.PickName).Append("</color>   <color=#F5C740>YOUR PICK</color>\n");
            for (int i = 0; i < SurvivorCharacters.Count; i++)
            {
                bool unlocked = CharacterUnlockRules.IsUnlocked(s, i);
                lines.Append(unlocked ? "<color=#8EE59B>+ " : "<color=#8B9096>- ").Append(SurvivorCharacters.Name(i)).Append("</color>");
                if (i == pick) lines.Append("   <color=#F5C740>YOUR PICK</color>");
                if (!unlocked)
                    lines.Append("   <color=#8B9096>").Append(CharacterUnlockRules.RequirementWithProgress(CharacterUnlockRules.ForIndex(i), s)).Append("</color>");
                lines.Append('\n');
            }
            var list = Label(lines.ToString().TrimEnd(), .045f, .19f, .955f, .79f, 17);
            list.alignment = TextAnchor.UpperLeft; list.lineSpacing = 1.5f;
            Label("Pick yours with CHARACTER (solo) or CHANGE CHARACTER (lobby). Everyone in the match sees who you play.", .36f, .065f, .955f, .16f, 13);
            Button("CharactersBackButton", "BACK", .045f, .065f, .34f, .16f, Back);
            Finish("CharactersBackButton");
        }

        // Other people in this match, under the name Vivox shows them by.
        private static List<string> VoiceRosterNames()
        {
            var names = new List<string>();
            var match = MatchStateNetwork.Instance; var network = NetworkManager.Singleton;
            if (match == null || !match.IsSpawned || network == null) return names;
            foreach (var player in match.Players)
                if (!player.isBot && player.clientId != network.LocalClientId) names.Add(JoinTicket.CleanName(player.playerName.ToString()));
            return names;
        }

        private static int Cycle(int current, int direction, int count) => (current + direction + count) % count;

        // The rows show what the player chose (saved), not the window's size at this instant: in the editor, and for a frame
        // or two after a change in a build, those differ and the menu looked as if it had thrown the choice away.
        private void ReadDisplayOptions()
        {
            var chosen = RuntimePlayerSettings.SavedResolution;
            _resolutions.Clear();
            _resolutions.Add(chosen);
            _resolutions.Add(new Vector2Int(Screen.width, Screen.height));
            foreach (var resolution in Screen.resolutions)
                if (resolution.width >= 960 && resolution.height >= 540) _resolutions.Add(new Vector2Int(resolution.width, resolution.height));
            foreach (var size in new[] { new Vector2Int(1280, 720), new Vector2Int(1600, 900), new Vector2Int(1920, 1080) })
                if (size.x <= Screen.currentResolution.width && size.y <= Screen.currentResolution.height) _resolutions.Add(size);
            var sorted = _resolutions.Distinct().OrderBy(s => s.x).ThenBy(s => s.y).ToArray();
            _resolutions.Clear(); _resolutions.AddRange(sorted);
            _resolutionIndex = Mathf.Max(0, _resolutions.IndexOf(chosen));
            _displayMode = RuntimePlayerSettings.SavedBorderless ? 1 : 0;
        }

        private void PreviewDisplay()
        {
            // The editor can't resize its Game view from here: keep the choice for the built game and say so.
            if (Application.isEditor
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                && !ConfirmDisplayInEditor
#endif
                ) { KeepDisplay(); return; }
            _oldWidth = Screen.width; _oldHeight = Screen.height; _oldMode = Screen.fullScreenMode;
            _displayPending = true;
            _displayDeadline = Time.unscaledTime + 15f;
            var size = _resolutions[_resolutionIndex];
            Screen.SetResolution(size.x, size.y, _displayMode == 0 ? FullScreenMode.Windowed : FullScreenMode.FullScreenWindow);
            Build("KEEP THESE DISPLAY SETTINGS?", Page.DisplayConfirmation);
            Label($"{size.x} × {size.y}  ·  {(_displayMode == 0 ? "Windowed" : "Borderless fullscreen")}", .10f, .62f, .95f, .76f, 24);
            _countdown = Label("Reverting in 15 seconds", .10f, .45f, .95f, .60f, 22);
            Button("KeepDisplayButton", "KEEP CHANGES", .10f, .24f, .48f, .37f, KeepDisplay);
            Button("RevertDisplayButton", "REVERT", .52f, .24f, .90f, .37f, () => RevertDisplay());
            // Confirming is what people press A/Enter for; a display they can't see still reverts on its own in 15 s.
            Finish("KeepDisplayButton");
        }

        private void KeepDisplay()
        {
            var size = _resolutions[_resolutionIndex];
            PlayerPrefs.SetInt(RuntimePlayerSettings.DisplayWidthKey, size.x);
            PlayerPrefs.SetInt(RuntimePlayerSettings.DisplayHeightKey, size.y);
            PlayerPrefs.SetInt(RuntimePlayerSettings.DisplayModeKey, _displayMode == 0 ? 3 : 1);
            PlayerPrefs.SetInt(RuntimePlayerSettings.DisplayDefaultsKey, PlayerSettingsData.CurrentDefaults);
            PlayerPrefs.Save();
            _displayPending = false;
            RuntimePlayerSettings.Apply();   // in the editor the saved height is the world's render cap
            ReadDisplayOptions(); ShowVideo();
        }

        private void RevertDisplay(bool showVideo = true)
        {
            if (_displayPending) Screen.SetResolution(_oldWidth, _oldHeight, _oldMode);
            _displayPending = false;
            if (showVideo) { ReadDisplayOptions(); ShowVideo(); }
        }

        private void ShowLeaveConfirmation()
        {
            Build(HangoutLive ? "LEAVE THE HANGOUT?" : "LEAVE THIS MATCH?", Page.LeaveConfirmation);
            // A solo match runs on a loopback host too, but nobody else is in it to be disconnected.
            bool host = NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer && !SoloMatch.Active;
            Label(host ? "You are the host. Leaving will disconnect everyone in this session." : "You will disconnect and return to the main menu.", .10f, .53f, .90f, .77f, 22);
            Button("CancelLeaveButton", "KEEP PLAYING", .10f, .27f, .48f, .40f, ShowPause);
            Button("ConfirmLeaveButton", HangoutLive ? "LEAVE HANGOUT" : "LEAVE MATCH", .52f, .27f, .90f, .40f, () => { Close(false); SessionController.Instance?.LeaveSessionAndReturnToMenu(); });
            Finish("CancelLeaveButton");
        }

        public void OpenKeyboard(InputField field)
        {
            Begin(false);
            _textField = field; _textBuffer = field.text;
            Build("ENTER " + (field.placeholder as Text)?.text?.ToUpperInvariant(), Page.Keyboard);
            _entryLabel = Label(_textBuffer + "│", .05f, .77f, .95f, .87f, 24);
            string keys = field.contentType == InputField.ContentType.IntegerNumber ? "0123456789" : "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789.-_";
            var buttons = new List<Button>();
            for (int i = 0; i < keys.Length; i++)
            {
                char key = keys[i]; int col = i % 10; int row = i / 10;
                buttons.Add(Button("Key_" + key, key.ToString(), .05f + col * .09f, .64f - row * .11f, .13f + col * .09f, .73f - row * .11f, () => AppendKey(key)));
            }
            if (field.contentType != InputField.ContentType.IntegerNumber)
                buttons.Add(Button("SpaceKey", "SPACE", .05f, .18f, .32f, .27f, () => AppendKey(' ')));
            buttons.Add(Button("DeleteKey", "DELETE", .35f, .18f, .62f, .27f, () => { if (_textBuffer.Length > 0) _textBuffer = _textBuffer.Substring(0, _textBuffer.Length - 1); _entryLabel.text = _textBuffer + "│"; }));
            buttons.Add(Button("DoneKey", "DONE", .65f, .18f, .95f, .27f, () =>
            {
                if (_textField != null) { _textField.text = _textBuffer; _textField.onEndEdit.Invoke(_textBuffer); }
                Close();
            }));
            buttons.Add(Button("CancelKeyboardButton", "CANCEL", .35f, .045f, .65f, .13f, () => Close()));
            Finish();
            for (int i = 0; i < keys.Length; i++)
            {
                var nav = buttons[i].navigation;
                nav.selectOnLeft = buttons[i % 10 == 0 ? Math.Min(i + 9, keys.Length - 1) : i - 1];
                nav.selectOnRight = buttons[(i % 10 == 9 || i == keys.Length - 1) ? i - i % 10 : i + 1];
                nav.selectOnUp = i >= 10 ? buttons[i - 10] : buttons[buttons.Count - 1];
                nav.selectOnDown = i + 10 < keys.Length ? buttons[i + 10] : buttons[keys.Length];
                buttons[i].navigation = nav;
            }
        }

        private void AppendKey(char key)
        {
            if (_textField == null || (_textField.characterLimit > 0 && _textBuffer.Length >= _textField.characterLimit)) return;
            _textBuffer += key; _entryLabel.text = _textBuffer + "│";
        }

        private void ShowRestartConfirmation()
        {
            Build("RESTART THIS MATCH?", Page.RestartConfirmation);
            Label("Your current match progress will be lost.\nYour saved settings and completed match records stay.", .08f, .48f, .92f, .76f, 20);
            Button("CancelRestartButton", "KEEP PLAYING", .08f, .20f, .48f, .36f, ShowPause);
            Button("ConfirmRestartButton", "RESTART", .52f, .20f, .92f, .36f, RestartSolo);
            Finish("CancelRestartButton");
        }

        private void RestartSolo()
        {
            var match = MatchStateNetwork.Instance;
            if (!SoloMatch.Active || match == null || !match.IsSpawned) { ShowPause(); return; }
            Close();
            match.RestartSoloServer();
        }

        private void Back()
        {
            if (_page == Page.Gameplay && _gameplayAssistPage) { ShowGameplay(); return; }
            if (_displayPending) { RevertDisplay(); return; }
            if (_page == Page.HangoutFriends || _page == Page.HangoutGames || _page == Page.HangoutTravel) { ShowHangout(); return; }
            if (_page == Page.HangoutTv) { ShowHangoutGames(); return; }
            if (_page == Page.HangoutTvScreen && _tvBig) { ExitTvBig(); return; }
            if (_page == Page.HangoutTvScreen || _page == Page.HangoutTvSettings || _page == Page.HangoutTvRecent) { ShowHangoutTv(); return; }
            if (_page == Page.HangoutScores) { ShowHangoutGames(); return; }
            if (_page == Page.HangoutTvKeyboard) { LeaveTvKeyboard(); if (_tvKeyBack != null) _tvKeyBack(); else ShowHangoutTv(); return; }
            if (_page == Page.LeaveConfirmation || _page == Page.RestartConfirmation || _page == Page.Hangout) { ShowPause(); return; }
            if (_page == Page.Voice) { ShowControls(); return; }
            if (_page == Page.Characters) { ShowStats(); return; }
            if (_page == Page.ControllerMap) { ShowPause(); return; }
            // The map M opened shuts back into the match; the one from the pause menu returns to it.
            if (_page == Page.Map && _mapDirect) { Close(); return; }
            if ((_page == Page.Video || _page == Page.Controls || _page == Page.Stats || _page == Page.HowToPlay || _page == Page.Gameplay || _page == Page.Map) && _fromPause) { ShowPause(); return; }
            Close();
        }

        public void Close(bool restoreInput = true)
        {
            SoloMatch.SetPaused(false);
            if (_displayPending) RevertDisplay(false);
            if (_page == Page.Closed) return;
            _page = Page.Closed;
            if (EventSystem.current != null) EventSystem.current.sendNavigationEvents = true;
            _blockThroughFrame = Time.frameCount + 1;
            if (_canvas != null) _canvas.gameObject.SetActive(false);
            if (restoreInput)
            {
                NetworkPlayerCharacter.LocalPlayer?.StopLocalInputForMenu();
                NetworkPlayerCharacter.LocalPlayer?.SetCursorLocked(_restoreCursorLock);
                if (_previousSelection != null && _previousSelection.activeInHierarchy) EventSystem.current?.SetSelectedGameObject(_previousSelection);
            }
            else { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
        }
    }
}
