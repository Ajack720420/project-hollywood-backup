using System;
using System.Collections;
using System.Collections.Generic;
using ProjectHollywood.Networking;
using ProjectHollywood.UI;
using UnityEngine;
using UnityEngine.Networking;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// The hangout's NBA scores (NbaScoreRules): each player's own game fetches ESPN's free public scoreboard while a hangout is
    /// live and the score chip is on (or the SCORES page is open), at the pace the rules pick (every 20 s during a game, rarely
    /// otherwise). Nothing is sent but the request itself, nothing is shared with the room, and nothing runs for anyone who
    /// hasn't turned it on.
    /// </summary>
    public sealed class NbaScoreboard : MonoBehaviour
    {
        private const string TeamKey = "ph.hangout.nba.team", ChipKey = "ph.hangout.nba.chip";
        public static NbaScoreboard Instance { get; private set; }

        /// <summary>This player's team (an ESPN abbreviation): the Pistons until they pick another.</summary>
        public static string Favorite
        {
            get => NbaScoreRules.Teams[NbaScoreRules.TeamIndex(PlayerPrefs.GetString(TeamKey, NbaScoreRules.DefaultTeam))];
            set { PlayerPrefs.SetString(TeamKey, NbaScoreRules.Teams[NbaScoreRules.TeamIndex(value)]); PlayerPrefs.Save(); }
        }

        /// <summary>The score line on the hangout screen: off until the player turns it on.</summary>
        public static bool ChipOn
        {
            get => PlayerPrefs.GetInt(ChipKey, 0) == 1;
            set { PlayerPrefs.SetInt(ChipKey, value ? 1 : 0); PlayerPrefs.Save(); if (value && Instance != null) Instance.RefreshNow(); }
        }

        public static NbaScoreboard Ensure()
        {
            if (Instance != null) return Instance;
            var go = new GameObject("NBA scoreboard");
            DontDestroyOnLoad(go);
            return go.AddComponent<NbaScoreboard>();
        }

        /// <summary>The offset from UTC to this phone's clock, for showing tip-off times.</summary>
        public static TimeSpan LocalOffset => TimeZoneInfo.Local.GetUtcOffset(DateTime.UtcNow);

        public IReadOnlyList<NbaGame> Games => _games;
        public DateTime UpdatedUtc { get; private set; }
        public bool Fetching => _busy;
        public int Failures { get; private set; }
        /// <summary>Nothing has ever come back (loading, or this phone is offline).</summary>
        public bool HasData => UpdatedUtc != default;

        private List<NbaGame> _games = new List<NbaGame>();
        private float _nextAt;
        private bool _busy;

        private void Awake() { if (Instance == null) Instance = this; else Destroy(gameObject); }
        private void OnDestroy() { if (Instance == this) Instance = null; }

        /// <summary>Tests only: never fetch (no network in a test run).</summary>
        public static bool Offline;

        /// <summary>Tests only: show these games as if just fetched.</summary>
        public void LoadForTests(List<NbaGame> games)
        {
            _games = games ?? new List<NbaGame>(); UpdatedUtc = DateTime.UtcNow; Failures = 0;
        }

        /// <summary>Fetch again at the next frame (the player changed team, opened the page or pressed REFRESH).</summary>
        public void RefreshNow() => _nextAt = 0f;

        private void Update()
        {
            if (Offline || _busy || !MatchStateNetwork.HangoutLive || !(ChipOn || PlayerMenuUI.ScoresPageOpen) || Time.unscaledTime < _nextAt) return;
            StartCoroutine(Fetch());
        }

        private IEnumerator Fetch()
        {
            _busy = true;
            using (var request = UnityWebRequest.Get(NbaScoreRules.FeedUrl))
            {
                request.timeout = 12;
                request.SetRequestHeader("Accept", "application/json");
                yield return request.SendWebRequest();
                var parsed = request.result == UnityWebRequest.Result.Success ? NbaScoreRules.Parse(request.downloadHandler.text) : null;
                if (parsed != null) { _games = parsed; UpdatedUtc = DateTime.UtcNow; Failures = 0; }
                else Failures++;
                _nextAt = Time.unscaledTime + NbaScoreRules.RefreshSeconds(_games, Failures, DateTime.UtcNow);
            }
            _busy = false;
        }
    }
}
