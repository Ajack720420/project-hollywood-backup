using System;
using ProjectHollywood.Audio;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Platform;
using UnityEngine;

namespace ProjectHollywood.UI
{
    /// <summary>
    /// HANGOUT: host a friends-only room on a map with no Diddy and no clock (HangoutRules). Friends join it from JOIN
    /// GAME with the code, whenever they like.
    /// </summary>
    public partial class MainMenuUI
    {
        private const string HangoutMapKey = "ph.hangout.map";
        private string _hangoutMap;
        private UnityEngine.UI.Text _hangoutMapLabel;

        public string HangoutScene
        {
            get
            {
                if (string.IsNullOrEmpty(_hangoutMap))
                {
                    string saved = PlayerPrefs.GetString(HangoutMapKey, SoloRules.Maps[0]);
                    _hangoutMap = HangoutMapAllowed(saved) ? saved : SoloRules.Maps[0];
                }
                return _hangoutMap;
            }
            set
            {
                _hangoutMap = value;
                PlayerPrefs.SetString(HangoutMapKey, _hangoutMap);
                PlayerPrefs.Save();
                RefreshHangoutPage();
            }
        }
        public void LaunchHangoutInternetFromFlow(string scene) { HangoutScene = scene; OnClickHostHangout(); }
        public void LaunchHangoutLanFromFlow(string scene) { HangoutScene = scene; OnClickHostHangoutLan(); }
        public void OpenJoinFromFlow() => ShowPage("join");

        private void BuildHangoutPage()
        {
            // Android asks for the mic here, before going online: the prompt pauses the game, which a session can't wait out.
            VoiceMicrophone.AskIfNeeded(NetVivoxVoiceService.VoiceEnabledSetting);
            string saved = PlayerPrefs.GetString(HangoutMapKey, SoloRules.Maps[0]);
            _hangoutMap = HangoutMapAllowed(saved) ? saved : SoloRules.Maps[0];

            Label(_page, "YOUR NAME", .07f, .74f, .8f, .79f, 11);
            string initial = PlayerPrefs.GetString("PlayerName", PlatformServices.DefaultPlayerName(SessionController.Instance != null ? SessionController.Instance.localPlayerName : "Player"));
            _playerNameInput = FieldIn(_pageModeButtonsRoot, "PlayerNameInput", initial, "Name", .66f); _playerNameInput.characterLimit = 16;
            _playerNameInput.onEndEdit.AddListener(v => { PlayerPrefs.SetString("PlayerName", v); PlayerPrefs.Save(); });
            _hangoutMapLabel = Label(_page, "", .07f, .565f, .46f, .635f, 16);
            // OPEN WORLD (HangoutWorldLayout): all four maps on one set of roads, a loading screen into each.
            ActionButton("HangoutOpenWorldBtn", "OPEN WORLD", .48f, .575f, .69f, .625f, ChooseOpenWorld);
            ActionButton("HangoutMapBtn", "CHANGE MAP", .71f, .575f, .92f, .625f, OpenHangoutMapPicker);
            Label(_page, "No Diddy. No clock. Nothing to win.\nCars, guns, swimming, train rides and harmless pranks. Chill mode lets you relax.\n" +
                "One voice channel. Friends join any time with your code. Meet up from the pause menu.", .07f, .34f, .92f, .55f, 14, new Color(.67f, .69f, .68f));
            ActionButtonIn(_pageLaunchButtonsRoot, "HostHangoutBtn", "HOST HANGOUT (INTERNET)", .07f, .21f, .92f, .31f, OnClickHostHangout);
            ActionButtonIn(_pageLaunchButtonsRoot, "HostHangoutLanBtn", "HOST ON SAME WI-FI", .07f, .10f, .49f, .19f, OnClickHostHangoutLan);
            ActionButtonIn(_pageLaunchButtonsRoot, "JoinHangoutBtn", "JOIN A FRIEND", .51f, .10f, .92f, .19f, () => ShowPage("join"));
            Label(_page, "Private: hangouts never show in public lobbies or FIND A MATCH.", .07f, .015f, .92f, .065f, 11, HollywoodUiTheme.Muted);
            RefreshHangoutPage();
        }

        private static bool HangoutMapAllowed(string scene) => Array.IndexOf(SoloRules.Maps, scene) >= 0 || scene == HangoutWorldLayout.Scene;

        private void ChooseOpenWorld()
        {
            AudioManager.Instance?.Play2D(SoundCue.UiClick);
            _hangoutMap = HangoutWorldLayout.Scene;
            PlayerPrefs.SetString(HangoutMapKey, _hangoutMap);
            PlayerPrefs.Save();
            RefreshHangoutPage();
        }

        private void OpenHangoutMapPicker()
        {
            // The picker lists the four maps; the open world isn't one of them.
            string current = Array.IndexOf(SoloRules.Maps, _hangoutMap) >= 0 ? _hangoutMap : SoloRules.Maps[0];
            MapSelectionUI.Open(current, chosen =>
            {
                _hangoutMap = chosen;
                PlayerPrefs.SetString(HangoutMapKey, _hangoutMap);
                PlayerPrefs.Save();
                RefreshHangoutPage();
            });
        }

        private void RefreshHangoutPage()
        {
            if (_hangoutMapLabel != null)
                _hangoutMapLabel.text = _hangoutMap == HangoutWorldLayout.Scene ? "Map: Open World (all 4 maps)" : "Map: " + ArenaLabel(_hangoutMap);
        }

        private async void OnClickHostHangout()
        {
            AudioManager.Instance?.Play2D(SoundCue.UiClick);
            var session = SessionController.Instance; if (session == null) return;
            ApplyProfileToSessionController();
            await session.StartRelayHostAsync(_hangoutMap, hangout: true);
        }

        private async void OnClickHostHangoutLan()
        {
            AudioManager.Instance?.Play2D(SoundCue.UiClick);
            var session = SessionController.Instance; if (session == null) return;
            ApplyProfileToSessionController();
            await session.StartLocalHostAsync("127.0.0.1", ReadPort(), _hangoutMap, hangout: true);
        }
    }
}
