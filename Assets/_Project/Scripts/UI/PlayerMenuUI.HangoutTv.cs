using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ProjectHollywood.UI
{
    /// <summary>
    /// Pause > HANGOUT > PARTY GAMES > HANGOUT TV (HangoutTvRules): the remote anyone can use (search or type a site, quick
    /// sites, play/pause and skip for the whole room, turn it off), this phone's pop-up blocker, TV SETTINGS (sound,
    /// sync, picture mode and a readout for checking a phone), the host's MOVE THE TV HERE, and on Android, USE THE SCREEN
    /// to tap and scroll the page itself.
    /// </summary>
    public sealed partial class PlayerMenuUI
    {
        private Text _tvTheaterLabel;
        private Text _tvStatus, _tvHelp, _tvMuteLabel, _tvFollowLabel, _tvPopupLabel, _tvPictureLabel, _tvReport, _tvBlockedToast, _tvSizeLabel;
        private InputField _tvInput;
        private Button _tvScreen, _tvPlay, _tvBack, _tvForward, _tvOff;
        private int _tvBlockedSeen = -1;
        private float _tvToastUntil;
        // What was typed in the remote's box, kept while the keyboard page is up (the remote is rebuilt when it closes).
        private string _tvDraft = "";
        // The keyboard page: what it is typing, where DONE / GO send it, and where it goes back to.
        private string _tvKeyText = "";
        private System.Action<string, bool> _tvKeyDone;
        private System.Action _tvKeyBack;
        private Text _tvKeyEntry;
        private bool _tvKeyShift, _tvKeySymbols;
        private readonly System.Collections.Generic.List<(Text label, int row, int col)> _tvKeyLabels = new System.Collections.Generic.List<(Text, int, int)>();
        private Text _tvShiftLabel, _tvSymbolLabel;
        private string _tvKeyHint = "";
        // The starting text is selected (an address): the first key replaces it, as in a browser's address bar.
        private bool _tvKeySelected;
        private int _tvEditSeen;

        // Letters, then symbols: four rows of 10, 10, 9 and 7 keys. The bottom row (SHIFT, DELETE, SYMBOLS, SPACE...) is fixed.
        private static readonly string[] TvLetterRows = { "1234567890", "qwertyuiop", "asdfghjkl", "zxcvbnm" };
        private static readonly string[] TvSymbolRows = { "1234567890", "-/:;()$&@\"", ".,?!'#%+=", "_~*<>[]" };

        private void ShowHangoutTv()
        {
            Build("HANGOUT TV", Page.HangoutTv);
            _tvStatus = Label("", .075f, .79f, .925f, .885f, 16);
            _tvStatus.supportRichText = false;
            _tvInput = UiFactory.CreateInputField(_panel, "HangoutTvAddress", _tvDraft, "Tap here to type a website or a search",
                new Vector2(.075f, .685f), new Vector2(.70f, .77f), Vector2.zero, Vector2.zero);
            _tvInput.characterLimit = HangoutTvRules.MaxInputChars;
            _tvInput.lineType = InputField.LineType.SingleLine;
            _tvInput.keyboardType = TouchScreenKeyboardType.URL;
            // A tap (or the pad's A) opens the game's own full keyboard; a PC with a real keyboard still types straight into the box.
            _tvInput.GetComponent<ControllerInputField>().Opener = _ => OpenTvKeyboard("SEARCH OR WEBSITE", _tvInput.text, ShowHangoutTv,
                (text, go) => { _tvDraft = text; ShowHangoutTv(); if (go) PutOnTv(); }, TvAddressHint);
            Button("HangoutTvGoButton", "PUT IT ON", .72f, .685f, .925f, .77f, PutOnTv);

            for (int i = 0; i < HangoutTvRules.QuickSites.Length && i < 3; i++)
            {
                string site = HangoutTvRules.QuickSites[i];
                float x0 = .075f + i * .215f, x1 = x0 + .205f;
                Button("HangoutTvSite" + i, HangoutTvRules.QuickSiteNames[i], x0, .585f, x1, .665f, () => SendTvUrl(site));
            }
            _tvOff = Button("HangoutTvOffButton", "TV OFF", .72f, .585f, .925f, .665f, () =>
            {
                NetworkPlayerCharacter.LocalPlayer?.HangoutTvOffRpc();
                HangoutNote("Turning the TV off.");
            });

            _tvBack = Button("HangoutTvBackTenButton", $"BACK {HangoutTvRules.SkipSeconds:0}S", .075f, .485f, .34f, .565f, () => TvCommand(HangoutTvCommand.Back));
            _tvPlay = Button("HangoutTvPlayButton", "PAUSE", .355f, .485f, .645f, .565f, () => TvCommand(HangoutTvCommand.PlayPause));
            _tvForward = Button("HangoutTvForwardTenButton", $"FORWARD {HangoutTvRules.SkipSeconds:0}S", .66f, .485f, .925f, .565f, () => TvCommand(HangoutTvCommand.Forward));

            _tvScreen = Button("HangoutTvScreenButton", "USE THE SCREEN", .075f, .385f, .355f, .465f, ShowHangoutTvScreen);
            Button("HangoutTvRecentButton", "RECENT", .37f, .385f, .64f, .465f, ShowHangoutTvRecent);
            Button("HangoutTvSettingsButton", "TV SETTINGS", .655f, .385f, .925f, .465f, ShowHangoutTvSettings);

            // The host brings the TV along and picks how big it is; the pop-up blocker's switch lives in TV SETTINGS.
            _tvPopupLabel = null;
            if (HangoutHost)
            {
                Button("MoveTvButton", "MOVE THE TV HERE", .075f, .285f, .49f, .365f, MoveTv);
                var size = Button("HangoutTvSizeButton", "", .51f, .285f, .925f, .365f, ChangeTvSize);
                _tvSizeLabel = size.GetComponentInChildren<Text>();
            }
            else
            {
                _tvSizeLabel = null;
                Label("The host can move the TV and make it bigger.", .075f, .285f, .925f, .365f, 14);
            }

            _tvHelp = Label("", .075f, .228f, .925f, .282f, 13);
            _hangoutNote = Label("", .075f, .17f, .925f, .225f, 14);
            Button("HangoutTvBackButton", "BACK TO PARTY GAMES", .075f, .07f, .925f, .16f, ShowHangoutGames);
            UpdateHangoutPage(true);
            Finish("HangoutTvSite0");
        }

        // The page itself, big: a finger (or the mouse) on the picture is a touch on this phone's TV browser, a controller's left
        // stick is a mouse (TvScreenPad), and whatever the page opens plays for everyone. A toolbar under it has the browser's own
        // controls, so nothing needs the keyboard: back, forward, reload, zoom, type, and the room's play, pause and skips.
        private RectTransform _tvCursor;
        private Vector2 _tvCursorUv = new Vector2(.5f, .5f);
        private bool _tvPadDown;
        private float _tvNextHoverAt;
        private string _tvToastMessage = "";
        private Text _tvLegend;
        private string _tvLegendShown;
        // Full screen: the picture fills the phone, from the page's own fullscreen button or the toolbar's.
        private bool _tvBig, _tvPageFullSeen;
        private float _tvFullIgnoreUntil;
        private RectTransform _tvArea;
        private Button _tvExitBig;
        private Vector2 _tvPanelMin, _tvPanelMax;
        // The address bar: the page you're on; press it to type another address straight in.
        private Text _tvAddress;
        private string _tvAddressShown;
        private const string TvAddressHint = "espn.com, or words to search YouTube";
        private static readonly Vector2 TvAreaMin = new Vector2(.03f, .36f), TvAreaMax = new Vector2(.97f, .9f);

        private void ShowHangoutTvScreen()
        {
            var presenter = HangoutTvPresenter.Instance;
            if (presenter == null || presenter.Browser == null) { ShowHangoutTv(); return; }
            NetworkPlayerCharacter.LocalPlayer?.HangoutTvTakeRemoteRpc();
            BuildTvScreen(presenter.Browser);
        }

        // (No browser only in the layout test: without one the page goes back to the remote a frame later.)
        private void BuildTvScreen(HangoutTvBrowser browser)
        {
            Build("HANGOUT TV", Page.HangoutTvScreen);
            _tvBig = false; _tvPageFullSeen = false; _tvFullIgnoreUntil = 0f;
            _tvPanelMin = _panel.anchorMin; _tvPanelMax = _panel.anchorMax;
            var area = UiFactory.CreatePanel(_panel, "HangoutTvScreenArea", TvAreaMin, TvAreaMax,
                Vector2.zero, Vector2.zero, Color.black);
            _tvArea = area;
            var picture = new GameObject("HangoutTvScreenPicture", typeof(RectTransform), typeof(RawImage), typeof(AspectRatioFitter), typeof(HangoutTvTouchSurface));
            picture.transform.SetParent(area, false);
            var fitter = picture.GetComponent<AspectRatioFitter>();
            fitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            fitter.aspectRatio = (float)HangoutTvRules.Width / HangoutTvRules.Height;
            var raw = picture.GetComponent<RawImage>();
            raw.texture = browser?.Texture;
            raw.uvRect = new Rect(0f, 1f, 1f, -1f);
            _tvCursor = HangoutTvCursor.Create(picture.transform);
            _tvCursorUv = new Vector2(.5f, .5f); _tvPadDown = false;
            _tvBlockedToast = Label("", .03f, .005f, .97f, .065f, 15);
            _tvBlockedToast.alignment = TextAnchor.MiddleCenter;
            _tvBlockedToast.color = new Color(.54f, .91f, .82f);
            _tvBlockedSeen = browser?.BlockedCount ?? 0;
            _tvToastUntil = 0f; _tvToastMessage = "";
            _tvEditSeen = browser?.EditSerial ?? 0;
            // In the title row, as a browser has it, so the picture keeps the height.
            var bar = Button("HangoutTvAddressBar", "", .25f, .915f, .97f, .985f, OpenTvAddressKeyboard);
            _tvAddress = bar.GetComponentInChildren<Text>();
            _tvAddress.font = _tvBlockedToast.font; _tvAddress.fontSize = 13;
            _tvAddress.alignment = TextAnchor.MiddleLeft; _tvAddress.supportRichText = false;
            _tvAddress.rectTransform.offsetMin = new Vector2(12f, 0f); _tvAddress.rectTransform.offsetMax = new Vector2(-12f, 0f);
            _tvAddressShown = null;
            _tvLegend = Label("", .04f, .285f, .96f, .355f, 12);
            _tvLegend.supportRichText = false;
            _tvLegendShown = null;
            // The toolbar: the browser's own buttons, then the room's playback and the way out.
            string[] names = { "PAGE BACK", "FORWARD", "RELOAD", "ZOOM -", "ZOOM +", "TYPE" };
            System.Action[] acts =
            {
                () => HangoutTvPresenter.Instance?.Browser?.Back(), () => HangoutTvPresenter.Instance?.Browser?.Forward(),
                () => HangoutTvPresenter.Instance?.Browser?.Reload(), () => ChangeTvZoom(-1), () => ChangeTvZoom(1), () => OpenTvPageKeyboard("", ""),
            };
            for (int i = 0; i < names.Length; i++)
            {
                var act = acts[i]; float x0 = .03f + i * .1583f;
                Button("HangoutTvTool" + i, names[i], x0, .185f, x0 + .1483f, .27f, () => act());
            }
            string[] names2 = { "PLAY/PAUSE", "BACK 10S", "FWD 10S", "FULL SCREEN", "REMOTE", "DONE" };
            System.Action[] acts2 =
            {
                () => TvCommand(HangoutTvCommand.PlayPause), () => TvCommand(HangoutTvCommand.Back), () => TvCommand(HangoutTvCommand.Forward),
                () => { if (_tvBig) ExitTvBig(); else SetTvBig(true); }, ShowHangoutTv, () => Close(),
            };
            for (int i = 0; i < names2.Length; i++)
            {
                var act = acts2[i]; float x0 = .03f + i * .1583f;
                string id = i == 5 ? "HangoutTvDoneButton" : i == 4 ? "HangoutTvRemoteButton" : "HangoutTvPlayTool" + i;
                Button(id, names2[i], x0, .07f, x0 + .1483f, .165f, () => act());
            }
            // The way out of full screen on a touch screen (a pad has its button). Made last, so it draws over the picture; top centre,
            // because a video player keeps its own buttons in the corners.
            _tvExitBig = Button("HangoutTvExitFull", "EXIT", .44f, .925f, .56f, .995f, ExitTvBig);
            _tvExitBig.gameObject.SetActive(false);
            // The stick is the mouse here: the menu's own focus movement and "submit" would fight it, so they are off on this page.
            if (EventSystem.current != null) { EventSystem.current.sendNavigationEvents = false; EventSystem.current.SetSelectedGameObject(null); }
        }

        // Full screen: everything but the picture goes, and the picture fills the phone. On a page with a video the player then fills
        // the picture too (theater, see HangoutTvPresenter).
        private void SetTvBig(bool on)
        {
            if (_tvArea == null || _panel == null || _tvBig == on) return;
            _tvBig = on;
            foreach (Transform child in _panel)
            {
                if (child == _tvArea) continue;
                if (_tvExitBig != null && child == _tvExitBig.transform) child.gameObject.SetActive(on && !GameControls.UsingController);
                else child.gameObject.SetActive(!on);
            }
            _panel.anchorMin = on ? Vector2.zero : _tvPanelMin; _panel.anchorMax = on ? Vector2.one : _tvPanelMax;
            _panel.offsetMin = _panel.offsetMax = Vector2.zero;
            _tvArea.anchorMin = on ? Vector2.zero : TvAreaMin; _tvArea.anchorMax = on ? Vector2.one : TvAreaMax;
            _tvArea.offsetMin = _tvArea.offsetMax = Vector2.zero;
        }

        // Back out of full screen, and out of the page's own fullscreen if it's in one.
        private void ExitTvBig()
        {
            var browser = HangoutTvPresenter.Instance != null ? HangoutTvPresenter.Instance.Browser : null;
            if (browser != null && browser.IsFullscreen) browser.ExitFullscreen();
            _tvPageFullSeen = false; _tvFullIgnoreUntil = Time.unscaledTime + .6f;
            SetTvBig(false);
        }

        // The address bar: type an address straight in, whatever page you're on. The current one starts selected, as in any browser,
        // so typing replaces it. Done or Go both go there.
        private void OpenTvAddressKeyboard()
        {
            var browser = HangoutTvPresenter.Instance != null ? HangoutTvPresenter.Instance.Browser : null;
            string current = browser != null ? browser.Url : "";
            OpenTvKeyboard("GO TO A WEBSITE", current, ShowHangoutTvScreen, (text, go) =>
            {
                ShowHangoutTvScreen();
                if (string.IsNullOrWhiteSpace(text) || text == current) return;
                var local = NetworkPlayerCharacter.LocalPlayer;
                bool sent = local != null && HangoutLive && local.SendHangoutTvUrl(text, false);
                TvToast(sent ? "GOING THERE…" : "THE TV CAN'T OPEN THAT");
            }, TvAddressHint, true);
        }

        private void TvToast(string message)
        {
            _tvToastMessage = message; _tvToastUntil = Time.unscaledTime + 2.5f;
            if (_tvBlockedToast != null) _tvBlockedToast.text = message;
        }

        private void ChangeTvZoom(int step)
        {
            HangoutTvPresenter.ZoomStep += step;
            TvToast("ZOOM " + HangoutTvRules.ZoomName(HangoutTvPresenter.ZoomStep));
        }

        // Every frame on the screen page: a controller drives the page like a mouse. The left stick moves the cursor (hold the left
        // trigger to slow it), the confirm button clicks (hold to drag), the right stick and the D-pad's up / down wheel the page,
        // and a few buttons are the toolbar's.
        private void TvScreenPad()
        {
            var presenter = HangoutTvPresenter.Instance; var browser = presenter != null ? presenter.Browser : null;
            var pad = UnityEngine.InputSystem.Gamepad.current;
            if (browser == null || _tvCursor == null) return;
            bool show = GameControls.UsingController && pad != null;
            if (_tvCursor.gameObject.activeSelf != show) _tvCursor.gameObject.SetActive(show);
            if (!show) return;
            float dt = Mathf.Min(Time.unscaledDeltaTime, .05f);
            var before = _tvCursorUv;
            _tvCursorUv = HangoutTvRules.MoveCursor(_tvCursorUv, pad.leftStick.ReadUnprocessedValue(), dt, GameControls.TriggerHeld(pad, false));
            if (GameControls.Pressed(pad.leftStickButton)) _tvCursorUv = new Vector2(.5f, .5f);
            _tvCursor.anchorMin = _tvCursor.anchorMax = new Vector2(_tvCursorUv.x, 1f - _tvCursorUv.y);
            bool moved = (_tvCursorUv - before).sqrMagnitude > 1e-8f;
            // Click or drag with the confirm button (A / Cross): down, moves while held, up. It also counts as "the player touched
            // the page", which is what opens the keyboard for a text box.
            if (GameControls.Pressed(pad.buttonSouth))
            {
                _tvPadDown = true; HangoutTvTouchSurface.LastTouchAt = Time.unscaledTime;
                browser.Touch(HangoutTvBrowser.TouchDown, _tvCursorUv);
            }
            else if (_tvPadDown && moved) browser.Touch(HangoutTvBrowser.TouchMove, _tvCursorUv);
            if (_tvPadDown && pad.buttonSouth.wasReleasedThisFrame)
            {
                _tvPadDown = false; HangoutTvTouchSurface.LastTouchAt = Time.unscaledTime;
                browser.Touch(HangoutTvBrowser.TouchUp, _tvCursorUv);
            }
            else if (!_tvPadDown && moved && Time.unscaledTime >= _tvNextHoverAt) { _tvNextHoverAt = Time.unscaledTime + .05f; browser.Hover(_tvCursorUv); }
            // The wheel: the right stick, and the D-pad's up and down in bigger steps.
            var wheel = HangoutTvRules.WheelNotches(pad.rightStick.ReadUnprocessedValue(), dt);
            if (wheel.sqrMagnitude > 0f) browser.Scroll(_tvCursorUv, wheel.x, wheel.y);
            if (GameControls.Pressed(pad.dpad.up)) browser.Scroll(_tvCursorUv, 0f, -5f);
            if (GameControls.Pressed(pad.dpad.down)) browser.Scroll(_tvCursorUv, 0f, 5f);
            // The toolbar on the buttons.
            if (GameControls.Pressed(pad.dpad.left)) TvCommand(HangoutTvCommand.Back);
            if (GameControls.Pressed(pad.dpad.right)) TvCommand(HangoutTvCommand.Forward);
            if (GameControls.Pressed(pad.rightStickButton)) TvCommand(HangoutTvCommand.PlayPause);
            if (GameControls.Pressed(pad.buttonWest)) browser.Back();
            if (GameControls.Pressed(pad.buttonNorth)) { OpenTvPageKeyboard("", ""); return; }
            if (GameControls.Pressed(pad.leftShoulder)) ChangeTvZoom(-1);
            if (GameControls.Pressed(pad.rightShoulder)) ChangeTvZoom(1);
            if (GameControls.Pressed(pad.selectButton)) browser.Reload();
            if (GameControls.TriggerPressed(pad, true)) { if (_tvBig) ExitTvBig(); else SetTvBig(true); }
            if (GameControls.Pressed(pad.startButton)) OpenTvAddressKeyboard();
        }

        // What the controller's buttons do here (and, for a touch screen or mouse, how to use the page).
        private string TvLegendText()
        {
            if (!GameControls.UsingController) return "Touch or click the picture to use the page. Drag to scroll. TYPE opens a keyboard for a text box.";
            string north = GameControls.PlayStation ? "Triangle" : "Y", start = GameControls.PlayStation ? "Options" : "Menu";
            return $"L-stick: mouse ({GameControls.LT} slows)   {GameControls.South}: click   R-stick: scroll   {GameControls.West}: page back   {north}: type   {start}: address   {GameControls.RT}: full screen   " +
                   $"{GameControls.LB}/{GameControls.RB}: zoom   D-pad: skip 10s, scroll   R3: play/pause   {GameControls.East}: remote";
        }

        // The page's own text box (YouTube's or Twitch's search bar, a form): type on the game keyboard, then GO presses Enter in it.
        private void OpenTvPageKeyboard(string hint, string current)
        {
            OpenTvKeyboard(string.IsNullOrWhiteSpace(hint) ? "TYPE ON THE PAGE" : hint.Trim().ToUpperInvariant(), current, ShowHangoutTvScreen,
                (text, go) =>
                {
                    ShowHangoutTvScreen();
                    HangoutTvPresenter.Instance?.Browser?.Run(HangoutTvRules.TypeScript(text, go));
                });
        }

        // ---------------------------------------------------------------- the TV keyboard
        // A full on-screen keyboard (letters, numbers and the symbols a web address needs) that a touch or a pad can use. A real
        // keyboard on a PC or a Bluetooth one on a phone types into it too. DONE keeps the text; GO also puts it on the TV or presses
        // Enter in the page.
        private void OpenTvKeyboard(string title, string initial, System.Action back, System.Action<string, bool> done, string hint = "", bool selectAll = false)
        {
            _tvKeyText = initial ?? ""; _tvKeyDone = done; _tvKeyBack = back; _tvKeyShift = false; _tvKeySymbols = false;
            _tvKeyHint = hint ?? ""; _tvKeySelected = selectAll && _tvKeyText.Length > 0;
            ShowTvKeyboard(title);
        }

        private void ShowTvKeyboard(string title)
        {
            Build(title.Length > 28 ? title.Substring(0, 28) : title, Page.HangoutTvKeyboard);
            _tvKeyLabels.Clear();
            _tvKeyEntry = Label("", .05f, .78f, .95f, .885f, 22);
            _tvKeyEntry.supportRichText = false;
            const float step = .09f, w = .082f;
            float[] rowY = { .665f, .555f, .445f, .335f };
            float[] rowX = { .05f, .05f, .095f, .155f };
            for (int row = 0; row < 4; row++)
                for (int col = 0; col < TvLetterRows[row].Length; col++)
                {
                    int r = row, c = col;
                    float x = rowX[row] + col * step;
                    var key = Button($"TvKey_{row}_{col}", "", x, rowY[row], x + w, rowY[row] + .098f, () => TvKeyPress(r, c));
                    _tvKeyLabels.Add((key.GetComponentInChildren<Text>(), row, col));
                }
            var shift = Button("TvKeyShift", "SHIFT", .05f, .335f, .145f, .433f, () => { _tvKeyShift = !_tvKeyShift; RefreshTvKeyboard(); });
            _tvShiftLabel = shift.GetComponentInChildren<Text>();
            Button("TvKeyDelete", "DEL", .79f, .335f, .95f, .433f, TvKeyDelete);
            var symbols = Button("TvKeySymbols", "", .05f, .225f, .2f, .323f, () => { _tvKeySymbols = !_tvKeySymbols; RefreshTvKeyboard(); });
            _tvSymbolLabel = symbols.GetComponentInChildren<Text>();
            Button("TvKeyCom", ".com", .21f, .225f, .31f, .323f, () => TvKeyAppend(".com"));
            Button("TvKeyWww", "www.", .32f, .225f, .42f, .323f, () => TvKeyAppend("www."));
            Button("TvKeySpace", "SPACE", .43f, .225f, .64f, .323f, () => TvKeyAppend(" "));
            Button("TvKeyDot", ".", .65f, .225f, .74f, .323f, () => TvKeyAppend("."));
            Button("TvKeySlash", "/", .75f, .225f, .84f, .323f, () => TvKeyAppend("/"));
            Button("TvKeyClear", "CLEAR", .85f, .225f, .95f, .323f, () => { _tvKeyText = ""; _tvKeySelected = false; RefreshTvKeyboard(); });
            Button("TvKeyCancel", "CANCEL", .05f, .07f, .30f, .17f, () => { LeaveTvKeyboard(); _tvKeyBack?.Invoke(); });
            Button("TvKeyDone", "DONE", .32f, .07f, .62f, .17f, () => FinishTvKeyboard(false));
            Button("TvKeyGo", "GO", .64f, .07f, .95f, .17f, () => FinishTvKeyboard(true));
            RefreshTvKeyboard();
            // A real keyboard (a PC's, or a Bluetooth one on a phone) types into the same text.
            var keyboard = UnityEngine.InputSystem.Keyboard.current;
            if (keyboard != null) { keyboard.onTextInput -= TvKeyboardText; keyboard.onTextInput += TvKeyboardText; }
            Finish("TvKeyGo");
        }

        private void RefreshTvKeyboard()
        {
            string[] rows = _tvKeySymbols ? TvSymbolRows : TvLetterRows;
            foreach (var (label, row, col) in _tvKeyLabels)
            {
                if (label == null) continue;
                char ch = rows[row][col];
                label.text = (!_tvKeySymbols && _tvKeyShift ? char.ToUpperInvariant(ch) : ch).ToString();
            }
            if (_tvSymbolLabel != null) _tvSymbolLabel.text = _tvKeySymbols ? "ABC" : "123 #+=";
            if (_tvShiftLabel != null) _tvShiftLabel.text = _tvKeyShift && !_tvKeySymbols ? "SHIFT ON" : "SHIFT";
            if (_tvKeyEntry != null)
            {
                const int fits = 62;
                bool empty = _tvKeyText.Length == 0;
                string shown = _tvKeyText.Length <= fits ? _tvKeyText : _tvKeySelected ? _tvKeyText.Substring(0, fits) + "…" : "…" + _tvKeyText.Substring(_tvKeyText.Length - fits);
                _tvKeyEntry.text = empty ? _tvKeyHint : _tvKeySelected ? shown : shown + "│";
                _tvKeyEntry.color = empty ? new Color(.64f, .64f, .61f) : _tvKeySelected ? _accent : _paper;
            }
        }

        private void TvKeyPress(int row, int col)
        {
            string[] rows = _tvKeySymbols ? TvSymbolRows : TvLetterRows;
            char ch = rows[row][col];
            if (!_tvKeySymbols && _tvKeyShift) { ch = char.ToUpperInvariant(ch); _tvKeyShift = false; }
            TvKeyAppend(ch.ToString());
        }

        private void TvKeyAppend(string text)
        {
            if (_tvKeySelected) { _tvKeySelected = false; _tvKeyText = ""; }
            if (_tvKeyText.Length + text.Length > HangoutTvRules.MaxInputChars) return;
            _tvKeyText += text;
            RefreshTvKeyboard();
        }

        private void TvKeyDelete()
        {
            if (_tvKeySelected) { _tvKeySelected = false; _tvKeyText = ""; }
            else if (_tvKeyText.Length > 0) _tvKeyText = _tvKeyText.Substring(0, _tvKeyText.Length - 1);
            RefreshTvKeyboard();
        }

        private void TvKeyboardText(char ch)
        {
            if (_page != Page.HangoutTvKeyboard) return;
            if (ch == '\b') TvKeyDelete();
            else if (ch == '\n' || ch == '\r') FinishTvKeyboard(true);
            else if (!char.IsControl(ch)) TvKeyAppend(ch.ToString());
        }

        private void LeaveTvKeyboard()
        {
            var keyboard = UnityEngine.InputSystem.Keyboard.current;
            if (keyboard != null) keyboard.onTextInput -= TvKeyboardText;
        }

        private void FinishTvKeyboard(bool go)
        {
            LeaveTvKeyboard();
            var done = _tvKeyDone;
            string text = _tvKeyText;
            if (done != null) done(text, go); else _tvKeyBack?.Invoke();
        }

        private void ChangeTvSize()
        {
            var match = MatchStateNetwork.Instance;
            if (match == null || !match.IsServer || !HangoutLive) { ShowPause(); return; }
            int next = HangoutTvRules.NextSize(match.HangoutTv.Value.size);
            if (match.SetHangoutTvSizeServer(next)) HangoutNote($"TV size: {HangoutTvRules.SizeName(next)}.");
        }

        // This phone's own TV switches: sound, following the room, the pop-up blocker and the picture mode, with a readout
        // of what the phone is doing (for checking a phone that shows a black TV, or a page that keeps throwing pop-ups).
        private void ShowHangoutTvSettings()
        {
            Build("TV SETTINGS", Page.HangoutTvSettings);
            _tvReport = Label("", .075f, .79f, .925f, .885f, 15);
            _tvReport.supportRichText = false;
            _tvPopupLabel = TvToggle("HangoutTvPopupButton", .075f, .685f, .925f, .77f, () => HangoutTvPresenter.BlockPopups = !HangoutTvPresenter.BlockPopups);
            Label("Stops new tabs and pop-ups, jumps to other sites, alert spam, downloads and permission asks. Use the remote to go to another site.",
                .075f, .6f, .925f, .68f, 13);
            _tvPictureLabel = TvToggle("HangoutTvPictureButton", .075f, .5f, .925f, .585f, () => HangoutTvPresenter.CompatiblePicture = !HangoutTvPresenter.CompatiblePicture);
            Label("AUTO uses the phone's GPU so video shows, and switches by itself if the TV stays black. COMPATIBLE always works for pages, but video may stay black.",
                .075f, .415f, .925f, .495f, 13);
            _tvMuteLabel = TvToggle("HangoutTvMuteButton", .075f, .315f, .49f, .4f, () => HangoutTvPresenter.Muted = !HangoutTvPresenter.Muted);
            _tvFollowLabel = TvToggle("HangoutTvFollowButton", .51f, .315f, .925f, .4f, () => HangoutTvPresenter.FollowRoom = !HangoutTvPresenter.FollowRoom);
            _tvTheaterLabel = TvToggle("HangoutTvTheaterButton", .075f, .235f, .925f, .305f, () => HangoutTvPresenter.Theater = !HangoutTvPresenter.Theater);
            _hangoutNote = Label("", .075f, .17f, .925f, .23f, 14);
            Button("HangoutTvSettingsBackButton", "BACK TO THE REMOTE", .075f, .07f, .925f, .16f, ShowHangoutTv);
            UpdateHangoutPage(true);
            Finish("HangoutTvPopupButton");
        }

        private Text TvToggle(string name, float x0, float y0, float x1, float y1, System.Action flip)
        {
            var button = Button(name, "", x0, y0, x1, y1, () => { flip(); UpdateHangoutPage(true); });
            return button.GetComponentInChildren<Text>();
        }

        private void UpdateHangoutTv(NetworkPlayerCharacter local)
        {
            var match = MatchStateNetwork.Instance;
            var presenter = HangoutTvPresenter.Instance;
            string url = match.HangoutTvUrl.Value.ToString();
            var browser = presenter != null ? presenter.Browser : null;
            if (_page == Page.HangoutTvScreen)
            {
                // The TV went off (or this phone's browser stopped) while the screen was up.
                if (string.IsNullOrEmpty(url) || browser == null) { ShowHangoutTv(); return; }
                int blocked = browser.BlockedCount;
                if (blocked > _tvBlockedSeen && _tvBlockedSeen >= 0) { _tvToastUntil = Time.unscaledTime + 2.5f; _tvToastMessage = $"BLOCKED: {browser.LastBlocked.ToUpperInvariant()} · {blocked}"; }
                _tvBlockedSeen = blocked;
                _tvBlockedToast.text = Time.unscaledTime < _tvToastUntil ? _tvToastMessage : "";
                string legend = TvLegendText();
                if (legend != _tvLegendShown) { _tvLegendShown = legend; _tvLegend.text = legend; }
                string address = HangoutTvRules.AddressBarText(browser.Url);
                if (address != _tvAddressShown) { _tvAddressShown = address; _tvAddress.text = address; }
                // The page's own fullscreen button (YouTube's) fills the phone, and leaving it comes back.
                bool pageFull = browser.IsFullscreen;
                if (pageFull != _tvPageFullSeen && Time.unscaledTime >= _tvFullIgnoreUntil) { _tvPageFullSeen = pageFull; SetTvBig(pageFull); }
                // EXIT is for a finger, and has to come back if the pad gets put down while the picture is full.
                bool wantExit = _tvBig && !GameControls.UsingController;
                if (_tvExitBig != null && _tvExitBig.gameObject.activeSelf != wantExit) _tvExitBig.gameObject.SetActive(wantExit);
                // A text box on the page was tapped: our keyboard types into it (the hidden browser can't open the phone's).
                int edit = browser.EditSerial;
                if (edit != _tvEditSeen)
                {
                    _tvEditSeen = edit;
                    if (Time.unscaledTime - HangoutTvTouchSurface.LastTouchAt < 2f) OpenTvPageKeyboard(browser.EditHint, browser.EditValue);
                }
                return;
            }
            if (_tvSizeLabel != null) _tvSizeLabel.text = "TV SIZE: " + HangoutTvRules.SizeName(match.HangoutTv.Value.size);
            if (_tvPopupLabel != null) _tvPopupLabel.text = HangoutTvPresenter.BlockPopups ? "POP-UP BLOCKER: ON" : "POP-UP BLOCKER: OFF";
            if (_page == Page.HangoutTvSettings)
            {
                _tvReport.text = HangoutTvRules.PhoneReport(HangoutTvBrowser.Supported, browser != null, browser != null && browser.GpuPicture,
                    browser != null ? browser.FramesPerSecond : 0, browser != null ? browser.BlockedCount : 0, browser != null ? browser.LastBlocked : "");
                _tvPictureLabel.text = HangoutTvPresenter.CompatiblePicture ? "PICTURE: COMPATIBLE" : "PICTURE: AUTO";
                _tvMuteLabel.text = HangoutTvPresenter.Muted ? "TV SOUND: OFF FOR ME" : "TV SOUND: ON";
                _tvFollowLabel.text = HangoutTvPresenter.FollowRoom ? "FOLLOW THE ROOM: ON" : "FOLLOW THE ROOM: OFF";
                _tvTheaterLabel.text = HangoutTvPresenter.Theater ? "PLAYER FILLS THE TV: ON" : "PLAYER FILLS THE TV: OFF";
                return;
            }
            var state = match.HangoutTv.Value;
            var driver = HangoutTagFind(state.driver);
            double now = NetworkManager.Singleton != null ? NetworkManager.Singleton.ServerTime.Time : 0;
            float report = presenter != null ? presenter.LocalMediaTime : HangoutTvRules.NoVideo;
            _tvStatus.text = HangoutTvRules.Status(url, presenter != null ? presenter.PageTitle : "",
                driver != null ? driver.PlayerNameNet.Value.ToString() : "", state, now, report);
            _tvPlay.GetComponentInChildren<Text>().text = HangoutTvRules.PlayLabel(state);
            string note = HangoutTvRules.PlayerNote(report);
            _tvHelp.text = !HangoutTvBrowser.Supported
                ? "The TV picture plays on Android phones. From here you still choose what's on for everyone."
                : note.Length > 0 ? note : "USE THE SCREEN to tap and scroll the page. Whatever you open there plays on everyone's TV.";
            bool on = !string.IsNullOrEmpty(url), screen = on && presenter != null && presenter.Browser != null;
            bool skip = on && HangoutTvRules.CanSkip(report);
            bool rewired = _tvPlay.interactable != on || _tvScreen.interactable != screen || _tvBack.interactable != skip;
            _tvPlay.interactable = _tvOff.interactable = on;
            _tvBack.interactable = _tvForward.interactable = skip;
            _tvScreen.interactable = screen;
            if (rewired) UiNavigation.Wire(_panel, focus: false, byLayout: true);
        }

        // What the room watched lately on this phone, newest first (HangoutTvRecent): one tap puts it back on for everyone.
        private void ShowHangoutTvRecent()
        {
            Build("RECENT ON THE TV", Page.HangoutTvRecent);
            var items = HangoutTvRecent.List;
            if (items.Count == 0)
                Label("Nothing yet. Whatever plays on the TV shows up here, so you can put it back on with one tap.", .075f, .62f, .925f, .82f, 16);
            for (int i = 0; i < items.Count; i++)
            {
                string url = items[i].url;
                float top = .885f - i * .075f;
                var row = Button("HangoutTvRecent" + i, HangoutTvRecent.Label(items[i]), .075f, top - .065f, .925f, top, () => PutRecentOnTv(url));
                var text = row.GetComponentInChildren<Text>();
                text.supportRichText = false;   // pages name themselves: show a title as written, never as markup
                text.fontSize = 15;
            }
            _hangoutNote = Label("Saved on this phone only. Sign-in and checkout pages are never kept.", .075f, .19f, .925f, .26f, 13);
            if (items.Count > 0)
                Button("HangoutTvRecentClear", "CLEAR RECENT", .075f, .07f, .49f, .16f, () => { HangoutTvRecent.Clear(); ShowHangoutTvRecent(); });
            Button("HangoutTvRecentBack", "BACK TO THE REMOTE", items.Count > 0 ? .51f : .075f, .07f, .925f, .16f, ShowHangoutTv);
            Finish(items.Count > 0 ? "HangoutTvRecent0" : "HangoutTvRecentBack");
        }

        private void PutRecentOnTv(string url)
        {
            ShowHangoutTv();   // back on the remote, where the status shows it coming on
            SendTvUrl(url);
        }

        private void PutOnTv()
        {
            string typed = _tvInput != null ? _tvInput.text : "";
            if (!HangoutTvRules.CleanUrl(typed, out _)) { HangoutNote("Type a website or something to search for."); return; }
            if (SendTvUrl(typed)) { _tvInput.text = ""; _tvDraft = ""; }
        }

        private bool SendTvUrl(string typed)
        {
            var local = NetworkPlayerCharacter.LocalPlayer;
            if (local == null || !HangoutLive) { ShowPause(); return false; }
            if (!local.SendHangoutTvUrl(typed, false)) { HangoutNote("The TV can't open that."); return false; }
            HangoutNote("Putting it on the TV…");
            return true;
        }

        private void TvCommand(HangoutTvCommand command)
        {
            var local = NetworkPlayerCharacter.LocalPlayer;
            if (local == null || !HangoutLive) { ShowPause(); return; }
            local.HangoutTvCommandRpc(command, HangoutTvPresenter.Instance != null ? HangoutTvPresenter.Instance.LocalMediaTime : -1f);
        }

        private void MoveTv()
        {
            var match = MatchStateNetwork.Instance;
            if (match == null || !match.IsServer || !HangoutLive) { ShowPause(); return; }
            if (match.MoveHangoutTvServer(NetworkPlayerCharacter.LocalPlayer)) Close();
            else HangoutNote("Get back on your feet (out of cars, water and hiding) to move the TV.");
        }
    }
}
