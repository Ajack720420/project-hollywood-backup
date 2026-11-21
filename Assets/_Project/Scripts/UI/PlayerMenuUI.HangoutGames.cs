using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectHollywood.UI
{
    /// <summary>
    /// Pause > HANGOUT > PARTY GAMES (HangoutRules): start a game of TAG (anyone; the host can end it early), the HANGOUT
    /// TV's remote (PlayerMenuUI.HangoutTv), and the host's tools to call everyone over and to bring back a fresh set of
    /// cars. Updates live while open.
    /// </summary>
    public sealed partial class PlayerMenuUI
    {
        private Text _gamesTagStatus, _gamesTagHelp, _gamesTagLabel;
        private Button _gamesTag, _gamesGather, _gamesCars;

        private void ShowHangoutGames()
        {
            Build("PARTY GAMES", Page.HangoutGames);
            _gamesTagStatus = Label("", .075f, .8f, .925f, .88f, 18);
            _gamesTagStatus.supportRichText = false;
            _gamesTag = Button("HangoutTagButton", "", .075f, .7f, .925f, .785f, PressTag);
            _gamesTagLabel = _gamesTag.GetComponentInChildren<Text>();
            _gamesTagHelp = Label("", .075f, .62f, .925f, .695f, 14);
            Button("HangoutTvButton", "HANGOUT TV · REMOTE", .075f, .525f, .925f, .61f, ShowHangoutTv);
            Button("HangoutScoresButton", "NBA SCORES · FOLLOW YOUR TEAM", .075f, .44f, .925f, .515f, ShowHangoutScores);
            var heading = Label("HOST TOOLS", .075f, .385f, .925f, .43f, 15);
            heading.color = _accent;
            if (HangoutHost)
            {
                _gamesGather = Button("GatherEveryoneButton", "GATHER EVERYONE HERE", .075f, .3f, .49f, .38f, GatherEveryone);
                _gamesCars = Button("BringBackCarsButton", "BRING BACK THE CARS", .51f, .3f, .925f, .38f, BringBackCars);
                Label("GATHER pulls everyone who's free to you (not anyone chilling, hiding, swimming or in a car). " +
                    "Fresh cars park by the spawns; anyone in a car is put on their feet.", .075f, .205f, .925f, .295f, 13);
            }
            else
            {
                _gamesGather = _gamesCars = null;
                Label("Only the host can call everyone over or bring the cars back.", .075f, .3f, .925f, .38f, 15);
            }
            _hangoutNote = Label("", .075f, .165f, .925f, .205f, 14);
            Button("HangoutGamesBackButton", "BACK TO HANGOUT", .075f, .07f, .925f, .16f, ShowHangout);
            UpdateHangoutPage(true);
            Finish("HangoutTagButton");
        }

        private void UpdateHangoutGames(NetworkPlayerCharacter local)
        {
            var match = MatchStateNetwork.Instance;
            bool running = match.HangoutTagRunning, rewired = false;
            if (running)
            {
                var it = HangoutTagFind(match.HangoutTagIt.Value);
                bool mine = local != null && it == local;
                float metres = local != null && it != null && !mine ? Vector3.Distance(local.transform.position, it.transform.position) : -1f;
                _gamesTagStatus.text = HangoutRules.TagStatus(mine, it != null ? it.PlayerNameNet.Value.ToString() : "", metres, match.HangoutTagLeft.Value);
                _gamesTagLabel.text = HangoutHost ? "END TAG NOW" : "TAG IS ON · BACK TO THE GAME";
                _gamesTagHelp.text = local != null && local.HangoutChill.Value
                    ? "You're chilling, so you're sitting this one out. Turn chill mode off on HANGOUT to jump in."
                    : "IT's slap passes it on. No tag-backs for a few seconds. Least time IT when the clock runs out wins.";
                rewired |= !_gamesTag.interactable;
                _gamesTag.interactable = true;
            }
            else
            {
                int players = 0;
                foreach (var other in NetworkPlayerCharacter.MechanicsActors)
                    if (other != null && other.IsSpawned && !other.IsRecoveryProxy.Value && other.Role.Value == PlayerRole.Survivor && !other.HangoutChill.Value) players++;
                bool chilling = local != null && local.HangoutChill.Value;
                bool can = local != null && !chilling && HangoutRules.CanStartTag(false, players);
                _gamesTagStatus.text = $"TAG · {HangoutRules.Elapsed(HangoutRules.TagSeconds)} ROUNDS · SOMEBODY IS IT";
                _gamesTagLabel.text = "START A GAME OF TAG";
                _gamesTagHelp.text = chilling ? "Turn chill mode off on HANGOUT to play tag."
                    : can ? "One of you is picked to be IT. Slap a friend to pass it on. Least time IT wins. Chilling guests sit out."
                    : $"Tag needs at least {HangoutRules.TagMinPlayers} people out of chill mode. Invite a friend from HANGOUT.";
                rewired |= _gamesTag.interactable != can;
                _gamesTag.interactable = can;
            }
            if (_gamesGather != null)
            {
                bool gather = local != null && local.CanMeetUpInHangout;
                rewired |= _gamesGather.interactable != gather || _gamesCars.interactable != HangoutVehicles.Available;
                _gamesGather.interactable = gather;
                _gamesCars.interactable = HangoutVehicles.Available;
            }
            if (rewired) UiNavigation.Wire(_panel, focus: false, byLayout: true);
        }

        private static NetworkPlayerCharacter HangoutTagFind(ulong sessionClientId)
        {
            foreach (var character in NetworkPlayerCharacter.MechanicsActors)
                if (character != null && character.IsSpawned && !character.IsRecoveryProxy.Value && character.SessionClientId == sessionClientId) return character;
            return null;
        }

        private void PressTag()
        {
            var match = MatchStateNetwork.Instance;
            var local = NetworkPlayerCharacter.LocalPlayer;
            if (match == null || local == null || !HangoutLive) { ShowPause(); return; }
            if (!match.HangoutTagRunning) { local.RequestHangoutTagRpc(); Close(); return; }
            if (HangoutHost) { match.EndHangoutTagServer(false); UpdateHangoutPage(true); return; }
            Close();
        }

        private void GatherEveryone()
        {
            var match = MatchStateNetwork.Instance;
            if (match == null || !match.IsServer || !HangoutLive) { ShowPause(); return; }
            if (!match.HangoutHostToolReady) { HangoutNote("Give it a second before using that again."); return; }
            match.GatherHangoutServer(NetworkPlayerCharacter.LocalPlayer);
            Close();
        }

        private void BringBackCars()
        {
            var match = MatchStateNetwork.Instance;
            if (match == null || !match.IsServer || !HangoutLive) { ShowPause(); return; }
            if (!match.HangoutHostToolReady) { HangoutNote("Give it a second before using that again."); return; }
            match.BringBackHangoutCarsServer();
            Close();
        }
    }
}
