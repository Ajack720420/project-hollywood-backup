using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using Unity.Netcode;
using UnityEngine;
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
        private Text _tvStatus, _tvHelp, _tvMuteLabel, _tvFollowLabel, _tvPopupLabel, _tvPictureLabel, _tvReport, _tvBlockedToast;
        private InputField _tvInput;
        private Button _tvScreen, _tvPlay, _tvBack, _tvForward, _tvOff;
        private int _tvBlockedSeen = -1;
        private float _tvToastUntil;

        private void ShowHangoutTv()
        {
            Build("HANGOUT TV", Page.HangoutTv);
            _tvStatus = Label("", .075f, .79f, .925f, .885f, 16);
            _tvStatus.supportRichText = false;
            _tvInput = UiFactory.CreateInputField(_panel, "HangoutTvAddress", "", "Search YouTube or type a website",
                new Vector2(.075f, .685f), new Vector2(.70f, .77f), Vector2.zero, Vector2.zero);
            _tvInput.characterLimit = HangoutTvRules.MaxInputChars;
            _tvInput.lineType = InputField.LineType.SingleLine;
            _tvInput.keyboardType = TouchScreenKeyboardType.URL;
            Button("HangoutTvGoButton", "PUT IT ON", .72f, .685f, .925f, .77f, PutOnTv);

            for (int i = 0; i < HangoutTvRules.QuickSites.Length && i < 2; i++)
            {
                string site = HangoutTvRules.QuickSites[i];
                float x0 = i == 0 ? .075f : .355f, x1 = i == 0 ? .34f : .645f;
                Button("HangoutTvSite" + i, HangoutTvRules.QuickSiteNames[i], x0, .585f, x1, .665f, () => SendTvUrl(site));
            }
            _tvOff = Button("HangoutTvOffButton", "TURN TV OFF", .66f, .585f, .925f, .665f, () =>
            {
                NetworkPlayerCharacter.LocalPlayer?.HangoutTvOffRpc();
                HangoutNote("Turning the TV off.");
            });

            _tvBack = Button("HangoutTvBackTenButton", $"BACK {HangoutTvRules.SkipSeconds:0}S", .075f, .485f, .34f, .565f, () => TvCommand(HangoutTvCommand.Back));
            _tvPlay = Button("HangoutTvPlayButton", "PAUSE", .355f, .485f, .645f, .565f, () => TvCommand(HangoutTvCommand.PlayPause));
            _tvForward = Button("HangoutTvForwardTenButton", $"FORWARD {HangoutTvRules.SkipSeconds:0}S", .66f, .485f, .925f, .565f, () => TvCommand(HangoutTvCommand.Forward));

            _tvScreen = Button("HangoutTvScreenButton", "USE THE SCREEN", .075f, .385f, .49f, .465f, ShowHangoutTvScreen);
            Button("HangoutTvSettingsButton", "TV SETTINGS", .51f, .385f, .925f, .465f, ShowHangoutTvSettings);

            if (HangoutHost) Button("MoveTvButton", "MOVE THE TV HERE", .075f, .285f, .49f, .365f, MoveTv);
            else Label("The host can move the TV.", .075f, .285f, .49f, .365f, 14);
            _tvPopupLabel = TvToggle("HangoutTvPopupButton", .51f, .285f, .925f, .365f, () => HangoutTvPresenter.BlockPopups = !HangoutTvPresenter.BlockPopups);

            _tvHelp = Label("", .075f, .228f, .925f, .282f, 13);
            _hangoutNote = Label("", .075f, .17f, .925f, .225f, 14);
            Button("HangoutTvBackButton", "BACK TO PARTY GAMES", .075f, .07f, .925f, .16f, ShowHangoutGames);
            UpdateHangoutPage(true);
            Finish("HangoutTvSite0");
        }

        // The page itself, big: taps and swipes go to this phone's TV browser, and whatever it opens plays for everyone.
        private void ShowHangoutTvScreen()
        {
            var presenter = HangoutTvPresenter.Instance;
            if (presenter == null || presenter.Browser == null) { ShowHangoutTv(); return; }
            NetworkPlayerCharacter.LocalPlayer?.HangoutTvTakeRemoteRpc();
            Build("HANGOUT TV", Page.HangoutTvScreen);
            var area = UiFactory.CreatePanel(_panel, "HangoutTvScreenArea", new Vector2(.03f, .18f), new Vector2(.97f, .89f),
                Vector2.zero, Vector2.zero, Color.black);
            var picture = new GameObject("HangoutTvScreenPicture", typeof(RectTransform), typeof(RawImage), typeof(AspectRatioFitter), typeof(HangoutTvTouchSurface));
            picture.transform.SetParent(area, false);
            var fitter = picture.GetComponent<AspectRatioFitter>();
            fitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            fitter.aspectRatio = (float)HangoutTvRules.Width / HangoutTvRules.Height;
            var raw = picture.GetComponent<RawImage>();
            raw.texture = presenter.Browser.Texture;
            raw.uvRect = new Rect(0f, 1f, 1f, -1f);
            _tvBlockedToast = Label("", .45f, .91f, .955f, .99f, 15);
            _tvBlockedToast.alignment = TextAnchor.MiddleRight;
            _tvBlockedToast.color = new Color(.54f, .91f, .82f);
            _tvBlockedSeen = presenter.Browser.BlockedCount;
            _tvToastUntil = 0f;
            Button("HangoutTvPageBackButton", "PAGE BACK", .075f, .07f, .34f, .16f, () => HangoutTvPresenter.Instance?.Browser?.Back());
            Button("HangoutTvRemoteButton", "REMOTE", .355f, .07f, .645f, .16f, ShowHangoutTv);
            Button("HangoutTvDoneButton", "DONE", .66f, .07f, .925f, .16f, () => Close());
            Finish("HangoutTvDoneButton");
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
                if (blocked > _tvBlockedSeen && _tvBlockedSeen >= 0) _tvToastUntil = Time.unscaledTime + 2.5f;
                _tvBlockedSeen = blocked;
                _tvBlockedToast.text = Time.unscaledTime < _tvToastUntil ? $"POP-UP BLOCKED · {blocked}" : "";
                return;
            }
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
            if (rewired) UiNavigation.Wire(_panel, focus: false);
        }

        private void PutOnTv()
        {
            string typed = _tvInput != null ? _tvInput.text : "";
            if (!HangoutTvRules.CleanUrl(typed, out _)) { HangoutNote("Type a website or something to search for."); return; }
            if (SendTvUrl(typed)) _tvInput.text = "";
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
