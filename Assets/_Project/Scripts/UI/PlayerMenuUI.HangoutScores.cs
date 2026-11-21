using System;
using System.Collections.Generic;
using ProjectHollywood.Gameplay;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectHollywood.UI
{
    /// <summary>
    /// Pause > HANGOUT > PARTY GAMES > NBA SCORES (NbaScoreRules): today's NBA games from ESPN's free public feed. Your team's game
    /// first and big (the Pistons until you pick another), everyone else's below, and a switch for the one-line score on the
    /// hangout screen so a game can be followed while playing. Everything stays on this device; nothing is shared with the room.
    /// </summary>
    public sealed partial class PlayerMenuUI
    {
        /// <summary>The scores page is up: the scoreboard keeps itself fresh while you look at it.</summary>
        public static bool ScoresPageOpen => Instance != null && Instance._page == Page.HangoutScores;

        private const int ScoreRows = 5;
        private Text _scoresStatus, _scoresMine, _scoresMineDetail, _scoresTeam, _scoresChipLabel, _scoresMoreLabel;
        private Button _scoresMore;
        private readonly Text[] _scoreRows = new Text[ScoreRows];
        private int _scoresPage;

        private void ShowHangoutScores()
        {
            Build("NBA SCORES", Page.HangoutScores);
            NbaScoreboard.Ensure().RefreshNow();
            _scoresPage = 0;
            _scoresStatus = Label("", .075f, .835f, .925f, .895f, 14);
            _scoresStatus.supportRichText = false;
            _scoresMine = Label("", .075f, .745f, .925f, .835f, 26);
            _scoresMine.alignment = TextAnchor.MiddleCenter; _scoresMine.supportRichText = false;
            HollywoodUiTheme.ApplyDisplayFont(_scoresMine, true);
            _scoresMineDetail = Label("", .075f, .695f, .925f, .745f, 16);
            _scoresMineDetail.alignment = TextAnchor.MiddleCenter; _scoresMineDetail.supportRichText = false;
            Button("NbaTeamPrev", "<", .075f, .6f, .2f, .685f, () => ChangeScoresTeam(-1));
            _scoresTeam = Label("", .21f, .6f, .79f, .685f, 17);
            _scoresTeam.alignment = TextAnchor.MiddleCenter;
            Button("NbaTeamNext", ">", .8f, .6f, .925f, .685f, () => ChangeScoresTeam(1));
            for (int i = 0; i < ScoreRows; i++)
            {
                float y1 = .575f - i * .074f;
                _scoreRows[i] = Label("", .075f, y1 - .07f, .925f, y1, 16);
                _scoreRows[i].supportRichText = false;
            }
            var chip = Button("NbaChipButton", "", .075f, .125f, .37f, .205f, () => { NbaScoreboard.ChipOn = !NbaScoreboard.ChipOn; UpdateHangoutScores(); });
            _scoresChipLabel = chip.GetComponentInChildren<Text>();
            _scoresMore = Button("NbaMoreButton", "", .385f, .125f, .615f, .205f, () => { _scoresPage++; UpdateHangoutScores(); });
            _scoresMoreLabel = _scoresMore.GetComponentInChildren<Text>();
            Button("NbaRefreshButton", "REFRESH NOW", .63f, .125f, .925f, .205f, () => { NbaScoreboard.Ensure().RefreshNow(); UpdateHangoutScores(); });
            Button("NbaBackButton", "BACK TO PARTY GAMES", .075f, .03f, .925f, .115f, ShowHangoutGames);
            UpdateHangoutScores();
            Finish("NbaChipButton");
        }

        private void ChangeScoresTeam(int step)
        {
            NbaScoreboard.Favorite = NbaScoreRules.Cycle(NbaScoreboard.Favorite, step);
            _scoresPage = 0;
            UpdateHangoutScores();
        }

        // Called a few times a second while the page is open (UpdateHangoutPage), and after every press.
        private void UpdateHangoutScores()
        {
            if (_scoresStatus == null) return;
            var board = NbaScoreboard.Ensure();
            string team = NbaScoreboard.Favorite;
            var offset = NbaScoreboard.LocalOffset;
            _scoresStatus.text = !board.HasData
                ? (board.Failures > 0 ? "CAN'T REACH THE SCOREBOARD · IS THIS DEVICE ONLINE?" : "LOADING TODAY'S GAMES…")
                : $"UPDATED {NbaScoreRules.StartText(board.UpdatedUtc, offset)} · REFRESHES BY ITSELF{(board.Failures > 0 ? " · RETRYING" : "")}";
            _scoresTeam.text = $"MY TEAM:  {team} · {NbaScoreRules.Nickname(team).ToUpperInvariant()}";

            var mine = NbaScoreRules.Pick(board.Games, team);
            var colour = _paper;
            if (mine == null)
            {
                _scoresMine.text = board.HasData ? $"NO {NbaScoreRules.Nickname(team).ToUpperInvariant()} GAME TODAY" : "";
                _scoresMineDetail.text = "";
            }
            else
            {
                _scoresMine.text = mine.state == NbaGameState.Pre ? $"{mine.away} @ {mine.home}" : $"{mine.away} {mine.awayScore}   {mine.home} {mine.homeScore}";
                _scoresMineDetail.text = mine.state == NbaGameState.Pre ? "TIP-OFF " + NbaScoreRules.StartText(mine.startUtc, offset)
                    : mine.state == NbaGameState.Live ? "LIVE · " + mine.detail : mine.detail;
                int mood = NbaScoreRules.Mood(mine, team);
                colour = mood > 0 ? new Color(.54f, .91f, .62f) : mood < 0 ? new Color(1f, .55f, .48f) : _paper;
            }
            _scoresMine.color = colour;

            var others = new List<NbaGame>();
            foreach (var game in NbaScoreRules.Sorted(board.Games, team)) if (!game.Involves(team)) others.Add(game);
            int pages = Mathf.Max(1, (others.Count + ScoreRows - 1) / ScoreRows);
            if (_scoresPage >= pages) _scoresPage = 0;
            for (int r = 0; r < ScoreRows; r++)
            {
                int index = _scoresPage * ScoreRows + r;
                bool empty = index >= others.Count;
                _scoreRows[r].text = empty ? (r == 0 && others.Count == 0 && board.HasData ? "NO OTHER GAMES TODAY" : "") : NbaScoreRules.RowLine(others[index], offset);
                _scoreRows[r].color = empty ? _paper : others[index].state == NbaGameState.Live ? new Color(.54f, .91f, .62f)
                    : others[index].state == NbaGameState.Final ? new Color(.64f, .64f, .61f) : _paper;
            }
            _scoresMoreLabel.text = pages > 1 ? $"MORE GAMES  {_scoresPage + 1}/{pages}" : "MORE GAMES";
            bool canPage = pages > 1;
            if (_scoresMore.interactable != canPage) { _scoresMore.interactable = canPage; UiNavigation.Wire(_panel, focus: false, byLayout: true); }
            _scoresChipLabel.text = NbaScoreboard.ChipOn ? "SCORE ON SCREEN: ON" : "SCORE ON SCREEN: OFF";
        }
    }
}
