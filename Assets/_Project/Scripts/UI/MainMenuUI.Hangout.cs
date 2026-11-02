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

        private void BuildHangoutPage()
        {
            // Android asks for the mic here, before going online: the prompt pauses the game, which a session can't wait out.
            VoiceMicrophone.AskIfNeeded(NetVivoxVoiceService.VoiceEnabledSetting);
            string saved = PlayerPrefs.GetString(HangoutMapKey, SoloRules.Maps[0]);
            _hangoutMap = Array.IndexOf(SoloRules.Maps, saved) >= 0 ? saved : SoloRules.Maps[0];

            Label(_page, "YOUR NAME", .07f, .74f, .8f, .79f, 11);
            string initial = PlayerPrefs.GetString("PlayerName", PlatformServices.DefaultPlayerName(SessionController.Instance != null ? SessionController.Instance.localPlayerName : "Player"));
            _playerNameInput = Field("PlayerNameInput", initial, "Name", .66f); _playerNameInput.characterLimit = 16;
            _playerNameInput.onEndEdit.AddListener(v => { PlayerPrefs.SetString("PlayerName", v); PlayerPrefs.Save(); });
            _hangoutMapLabel = Label(_page, "", .07f, .565f, .66f, .635f, 16);
            ActionButton("HangoutMapBtn", "CHANGE MAP", .68f, .575f, .92f, .625f, () =>
            {
                AudioManager.Instance?.Play2D(SoundCue.UiClick);
                _hangoutMap = SoloRules.Maps[(Array.IndexOf(SoloRules.Maps, _hangoutMap) + 1) % SoloRules.Maps.Length];
                PlayerPrefs.SetString(HangoutMapKey, _hangoutMap); PlayerPrefs.Save();
                RefreshHangoutPage();
            });
            Label(_page, "No Diddy. No clock. Nothing to win.\nRoam the map, emote, swim, ride the train and slap your friends (it doesn't hurt).\n" +
                "Everyone's on one voice channel. Friends join any time from JOIN GAME with your code.", .07f, .34f, .92f, .55f, 14, new Color(.67f, .69f, .68f));
            ActionButton("HostHangoutBtn", "HOST HANGOUT (INTERNET)", .07f, .21f, .92f, .31f, OnClickHostHangout);
            ActionButton("HostHangoutLanBtn", "HOST ON SAME WI-FI", .07f, .10f, .49f, .19f, OnClickHostHangoutLan);
            ActionButton("JoinHangoutBtn", "JOIN A FRIEND", .51f, .10f, .92f, .19f, () => ShowPage("join"));
            Label(_page, "Private: hangouts never show in public lobbies or FIND A MATCH.", .07f, .015f, .92f, .065f, 11, HollywoodUiTheme.Muted);
            RefreshHangoutPage();
        }

        private void RefreshHangoutPage()
        {
            if (_hangoutMapLabel != null) _hangoutMapLabel.text = "Map: " + ArenaLabel(_hangoutMap);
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
