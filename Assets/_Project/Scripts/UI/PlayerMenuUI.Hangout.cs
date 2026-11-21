using System.Collections.Generic;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Platform;
using ProjectHollywood.Player;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectHollywood.UI
{
    /// <summary>
    /// Pause > HANGOUT (HangoutRules): the code friends join with, copy and invite, warp to a friend, back to a spawn, party
    /// games (PlayerMenuUI.HangoutGames), and for the host, turning the hangout into a real match with everyone in it.
    /// </summary>
    public sealed partial class PlayerMenuUI
    {
        private Text _hangoutNote, _hangoutSummary, _hangoutChillLabel, _hangoutChillHelp, _hangoutFriendsHelp, _hangoutFriendsEmpty, _hangoutFriendsPageLabel;
        private Button _hangoutCopy, _hangoutInvite, _hangoutPrevious, _hangoutNext;
        private float _nextHangoutMenuUpdateAt;
        private int _hangoutFriendPage;
        private const int HangoutFriendsPerPage = 4;
        private readonly List<NetworkPlayerCharacter> _hangoutFriends = new List<NetworkPlayerCharacter>(8);
        private readonly NetworkPlayerCharacter[] _hangoutFriendTargets = new NetworkPlayerCharacter[HangoutFriendsPerPage];
        private readonly Button[] _hangoutFriendButtons = new Button[HangoutFriendsPerPage];

        private static bool HangoutLive => MatchStateNetwork.HangoutLive;
        private static bool HangoutHost => NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer;

        private void ShowHangout()
        {
            Build("HANGOUT", Page.Hangout);
            _hangoutSummary = Label("", .075f, .785f, .94f, .885f, 18);
            _hangoutCopy = Button("CopyHangoutCodeButton", "COPY INVITE CODE", .075f, .665f, .49f, .755f, CopyHangoutCode);
            _hangoutInvite = Button("InviteHangoutButton", "INVITE A FRIEND", .51f, .665f, .925f, .755f, InviteToHangout);
            Button("WarpToFriendButton", "MEET UP WITH A FRIEND", .075f, .545f, .49f, .635f, () => ShowHangoutFriends());
            Button("BackToSpawnButton", "BACK TO SPAWN", .51f, .545f, .925f, .635f, () =>
            {
                NetworkPlayerCharacter.LocalPlayer?.RequestHangoutRespawnRpc();
                Close();
            });
            var chill = Button("HangoutChillButton", "", .075f, .425f, .925f, .515f, () =>
            {
                var local = NetworkPlayerCharacter.LocalPlayer;
                if (local != null) local.SetHangoutChillRpc(!local.HangoutChill.Value);
                UpdateHangoutPage(true);
            });
            _hangoutChillLabel = chill.GetComponentInChildren<Text>();
            _hangoutChillHelp = Label("", .075f, .345f, .925f, .415f, 14);
            Button("HangoutGamesButton", HangoutHost ? "PARTY GAMES · HOST TOOLS" : "PARTY GAMES", .075f, .235f, .49f, .325f, () => ShowHangoutGames());
            // The open world has no match of its own: TRAVEL takes the place of START A REAL MATCH there (a map reached from
            // it keeps the button, which ends the open world for the room).
            if (InOpenWorldScene) Button("WorldTravelPageButton", "TRAVEL", .51f, .235f, .925f, .325f, () => ShowHangoutTravel());
            else if (HangoutHost) Button("StartMatchFromHangoutButton", "START A REAL MATCH", .51f, .235f, .925f, .325f, StartMatchFromHangout);
            else Label("Only the host can start a real match.", .51f, .235f, .925f, .325f, 14).alignment = TextAnchor.MiddleCenter;
            _hangoutNote = Label("", .075f, .17f, .925f, .23f, 14);
            Button("HangoutBackButton", "BACK", .075f, .07f, .925f, .16f, ShowPause);
            Label("Friends can drop in any time. Share your code, then choose JOIN GAME.", .075f, .015f, .925f, .06f, 12);
            UpdateHangoutPage(true);
            Finish("CopyHangoutCodeButton");
        }

        private void ShowHangoutFriends(int page = 0)
        {
            _hangoutFriendPage = page;
            Build("MEET UP", Page.HangoutFriends);
            _hangoutFriendsHelp = Label("", .075f, .79f, .925f, .88f, 16);
            for (int i = 0; i < HangoutFriendsPerPage; i++)
            {
                int row = i;
                float top = .765f - i * .115f;
                _hangoutFriendButtons[i] = Button("HangoutFriendButton" + i, "", .075f, top - .095f, .925f, top, () =>
                {
                    var local = NetworkPlayerCharacter.LocalPlayer;
                    var friend = _hangoutFriendTargets[row];
                    if (local == null || friend == null || !local.CanMeetUpInHangout || !friend.CanMeetUpInHangout) return;
                    local.RequestHangoutWarpToRpc(friend.SessionClientId);
                    Close();
                });
                var text = _hangoutFriendButtons[i].GetComponentInChildren<Text>();
                text.supportRichText = false;
                text.fontSize = 16;
            }
            _hangoutFriendsEmpty = Label("Nobody else is here yet.\nInvite a friend from HANGOUT and they'll appear here.", .1f, .4f, .9f, .7f, 20);
            _hangoutFriendsEmpty.alignment = TextAnchor.MiddleCenter;
            _hangoutPrevious = Button("HangoutFriendsPreviousButton", "PREVIOUS", .075f, .195f, .34f, .285f, () => ChangeHangoutFriendPage(-1));
            _hangoutFriendsPageLabel = Label("", .35f, .195f, .65f, .285f, 15);
            _hangoutFriendsPageLabel.alignment = TextAnchor.MiddleCenter;
            _hangoutNext = Button("HangoutFriendsNextButton", "NEXT", .66f, .195f, .925f, .285f, () => ChangeHangoutFriendPage(1));
            Button("HangoutFriendsBackButton", "BACK TO HANGOUT", .075f, .07f, .925f, .16f, ShowHangout);
            UpdateHangoutPage(true);
            Finish();
        }

        private void ChangeHangoutFriendPage(int step)
        {
            _hangoutFriendPage += step;
            UpdateHangoutPage(true);
        }

        private void UpdateHangoutPage(bool force = false)
        {
            if (_page != Page.Hangout && _page != Page.HangoutFriends && _page != Page.HangoutGames && _page != Page.HangoutTv && _page != Page.HangoutTvScreen && _page != Page.HangoutTvSettings && _page != Page.HangoutTvRecent && _page != Page.HangoutScores && _page != Page.HangoutTravel) return;
            if (!HangoutLive) { ShowPause(); return; }
            if (!force && Time.unscaledTime < _nextHangoutMenuUpdateAt) return;
            _nextHangoutMenuUpdateAt = Time.unscaledTime + .25f;
            var local = NetworkPlayerCharacter.LocalPlayer;
            if (_page == Page.Hangout)
            {
                var session = SessionController.Instance;
                var match = MatchStateNetwork.Instance;
                string code = session != null ? session.CopyableJoinCode : "";
                _hangoutSummary.text = $"{match.Players.Count} HERE   ·   HANGING OUT FOR {HangoutRules.Elapsed(match.PhaseTimer.Value)}\n" +
                    (string.IsNullOrEmpty(code) ? "Opening the hangout…" : (InternetSession ? "JOIN CODE   " : "SAME WI-FI   ") + code);
                _hangoutCopy.interactable = _hangoutInvite.interactable = !string.IsNullOrEmpty(code);
                bool chilling = local != null && local.HangoutChill.Value;
                _hangoutChillLabel.text = chilling ? "CHILL MODE: ON   ·   TURN PRANKS ON" : "CHILL MODE: OFF   ·   TAKE A BREAK FROM PRANKS";
                _hangoutChillLabel.color = chilling ? new Color(.54f, .91f, .82f) : _paper;
                _hangoutChillHelp.text = chilling ? "You're chilling. Slaps, bullets and car pranks go both ways: you can't throw friends or be thrown."
                    : "Slap, shoot and send friends flying. Turn chill mode on whenever you want to relax.";
                return;
            }
            if (_page == Page.HangoutGames) { UpdateHangoutGames(local); return; }
            if (_page == Page.HangoutTravel) { UpdateHangoutTravel(); return; }
            if (_page == Page.HangoutScores) { UpdateHangoutScores(); return; }
            if (_page == Page.HangoutTvRecent) return;   // a fixed list; it only has to close when the hangout ends (above)
            if (_page == Page.HangoutTv || _page == Page.HangoutTvScreen || _page == Page.HangoutTvSettings) { UpdateHangoutTv(local); return; }
            _hangoutFriends.Clear();
            foreach (var other in NetworkPlayerCharacter.MechanicsActors)
                if (other != null && other != local && other.IsSpawned && !other.IsRecoveryProxy.Value && other.Role.Value == PlayerRole.Survivor)
                    _hangoutFriends.Add(other);
            _hangoutFriends.Sort((a, b) => a.SessionClientId.CompareTo(b.SessionClientId));
            int pages = Mathf.Max(1, (_hangoutFriends.Count + HangoutFriendsPerPage - 1) / HangoutFriendsPerPage);
            _hangoutFriendPage = Mathf.Clamp(_hangoutFriendPage, 0, pages - 1);
            bool canWarp = local != null && local.CanMeetUpInHangout;
            _hangoutFriendsHelp.text = canWarp ? "Choose a friend to pull up beside. We'll find clear ground on their floor."
                : "Get back on your feet, out of hiding or out of the water to meet up.";
            bool rewired = false;
            for (int i = 0; i < HangoutFriendsPerPage; i++)
            {
                int index = _hangoutFriendPage * HangoutFriendsPerPage + i;
                var friend = index < _hangoutFriends.Count ? _hangoutFriends[index] : null;
                _hangoutFriendTargets[i] = friend;
                var button = _hangoutFriendButtons[i];
                bool show = friend != null, available = show && canWarp && friend.CanMeetUpInHangout;
                rewired |= button.gameObject.activeSelf != show || button.interactable != available;
                button.gameObject.SetActive(show);
                button.interactable = available;
                if (!show) continue;
                string distance = local != null ? $"{Mathf.RoundToInt(Vector3.Distance(local.transform.position, friend.transform.position))} m away" : "";
                button.GetComponentInChildren<Text>().text = friend.PlayerNameNet.Value + "   ·   " + distance + "\n" + HangoutFriendState(friend);
            }
            _hangoutFriendsEmpty.gameObject.SetActive(_hangoutFriends.Count == 0);
            rewired |= _hangoutPrevious.interactable != (_hangoutFriendPage > 0) || _hangoutNext.interactable != (_hangoutFriendPage + 1 < pages);
            _hangoutPrevious.interactable = _hangoutFriendPage > 0;
            _hangoutNext.interactable = _hangoutFriendPage + 1 < pages;
            _hangoutFriendsPageLabel.text = _hangoutFriends.Count == 0 ? "WAITING FOR FRIENDS" : $"{_hangoutFriends.Count} HERE   ·   {_hangoutFriendPage + 1} / {pages}";
            if (rewired) UiNavigation.Wire(_panel, focus: false, byLayout: true);
        }

        private static string HangoutFriendState(NetworkPlayerCharacter friend)
        {
            if (!friend.IsAlive.Value) return "GETTING BACK UP";
            if (friend.IsRidingVehicle) return "IN A CAR · WAIT FOR THEM TO GET OUT";
            if (friend.IsRidingTrain) return "ON THE TRAIN · WAIT FOR THEM TO GET OUT";
            if (friend.IsHidden.Value) return "HIDING · WAIT FOR THEM TO COME OUT";
            if (friend.IsKnockedDown) return "GETTING BACK UP";
            if (friend.IsSwimming) return "SWIMMING · WAIT FOR THEM ON SHORE";
            return friend.HangoutChill.Value ? "CHILLING · PULL UP" : "HANGING OUT · PULL UP";
        }

        private static bool InternetSession
        {
            get
            {
                var session = SessionController.Instance;
                return session != null && session.ActiveService != null && session.ActiveService.Mode == SessionMode.MultiplayerRelay;
            }
        }

        private void CopyHangoutCode()
        {
            string code = SessionController.Instance != null ? SessionController.Instance.CopyableJoinCode : "";
            if (string.IsNullOrEmpty(code)) { HangoutNote("No code yet. Give the hangout a second to open."); return; }
            GUIUtility.systemCopyBuffer = code;
            InviteClipboardBanner.MarkSeen(code);
            HangoutNote((InternetSession ? "Join code " : "Address ") + code + " copied. Send it to your friends.");
        }

        private void InviteToHangout()
        {
            var session = SessionController.Instance; if (session == null) return;
            HangoutNote(PlatformServices.Current.InviteFriend(new PlatformInvite(session.CopyableJoinCode, InternetSession)).Message);
        }

        private void StartMatchFromHangout()
        {
            var match = MatchStateNetwork.Instance;
            if (match == null || !match.IsSpawned || !match.IsServer) { ShowPause(); return; }
            Close();
            match.StartMatchFromHangoutServer();
        }

        private void HangoutNote(string text) { if (_hangoutNote != null) _hangoutNote.text = text; }
    }
}
