using System;
using System.Collections.Generic;
using System.Globalization;

namespace ProjectHollywood.Gameplay
{
    public enum NbaGameState : byte { Pre = 0, Live = 1, Final = 2 }

    /// <summary>One game from the scoreboard feed.</summary>
    public sealed class NbaGame
    {
        public string id = "", home = "", away = "", homeName = "", awayName = "", detail = "";
        public int homeScore, awayScore;
        public NbaGameState state;
        public DateTime startUtc;

        public bool Involves(string team) => !string.IsNullOrEmpty(team) && (home == team || away == team);
    }

    /// <summary>
    /// NBA scores in the hangout: reading ESPN's public scoreboard feed (free, no key) and turning it into the lines the score
    /// chip and the SCORES page show. Pure rules and parsing, so they can be tested without a network or a screen.
    /// </summary>
    public static class NbaScoreRules
    {
        /// <summary>ESPN's public scoreboard: today's games with scores, clocks and start times, about 22 KB compressed.</summary>
        public const string FeedUrl = "https://site.api.espn.com/apis/site/v2/sports/basketball/nba/scoreboard";
        public const string DefaultTeam = "DET";

        // ESPN's own abbreviations (GS, NY, NO, SA, UTAH and WSH are theirs), with the team's nickname.
        public static readonly string[] Teams =
        {
            "ATL", "BOS", "BKN", "CHA", "CHI", "CLE", "DAL", "DEN", "DET", "GS", "HOU", "IND", "LAC", "LAL", "MEM",
            "MIA", "MIL", "MIN", "NO", "NY", "OKC", "ORL", "PHI", "PHX", "POR", "SAC", "SA", "TOR", "UTAH", "WSH",
        };
        public static readonly string[] Nicknames =
        {
            "Hawks", "Celtics", "Nets", "Hornets", "Bulls", "Cavaliers", "Mavericks", "Nuggets", "Pistons", "Warriors", "Rockets", "Pacers", "Clippers", "Lakers", "Grizzlies",
            "Heat", "Bucks", "Timberwolves", "Pelicans", "Knicks", "Thunder", "Magic", "76ers", "Suns", "Trail Blazers", "Kings", "Spurs", "Raptors", "Jazz", "Wizards",
        };

        public static int TeamIndex(string team)
        {
            int i = Array.IndexOf(Teams, (team ?? "").ToUpperInvariant());
            return i >= 0 ? i : Array.IndexOf(Teams, DefaultTeam);
        }

        public static string Nickname(string team) => Nicknames[TeamIndex(team)];
        /// <summary>The team <paramref name="step"/> places along the list (wrapping), for the team picker.</summary>
        public static string Cycle(string team, int step) => Teams[((TeamIndex(team) + step) % Teams.Length + Teams.Length) % Teams.Length];

        // ------------------------------------------------------------------ the feed

        /// <summary>The games in a scoreboard feed, or null when it isn't one (bad JSON, no events list).</summary>
        public static List<NbaGame> Parse(string json)
        {
            var events = MiniJson.Array(MiniJson.Get(MiniJson.Parse(json), "events"));
            if (events == null) return null;
            var games = new List<NbaGame>();
            foreach (var e in events)
            {
                var competitions = MiniJson.Array(MiniJson.Get(e, "competitions"));
                var competitors = competitions != null && competitions.Count > 0 ? MiniJson.Array(MiniJson.Get(competitions[0], "competitors")) : null;
                if (competitors == null) continue;
                var game = new NbaGame { id = MiniJson.Str(e, "id") };
                foreach (var c in competitors)
                {
                    var team = MiniJson.Get(c, "team");
                    string abbreviation = MiniJson.Str(team, "abbreviation").ToUpperInvariant();
                    string name = MiniJson.Str(team, "shortDisplayName", MiniJson.Str(team, "displayName"));
                    int score = (int)Math.Max(0, Math.Min(999, MiniJson.Num(c, "score")));
                    if (MiniJson.Str(c, "homeAway") == "home") { game.home = abbreviation; game.homeName = name; game.homeScore = score; }
                    else { game.away = abbreviation; game.awayName = name; game.awayScore = score; }
                }
                if (game.home.Length == 0 || game.away.Length == 0) continue;
                var status = MiniJson.Get(e, "status");
                var type = MiniJson.Get(status, "type");
                string state = MiniJson.Str(type, "state");
                game.state = state == "in" ? NbaGameState.Live : state == "post" ? NbaGameState.Final : NbaGameState.Pre;
                game.detail = game.state == NbaGameState.Live ? LiveDetail(MiniJson.Str(type, "name"), (int)MiniJson.Num(status, "period"), MiniJson.Str(status, "displayClock"), MiniJson.Str(type, "shortDetail"))
                    : game.state == NbaGameState.Final ? FinalDetail(MiniJson.Str(type, "shortDetail")) : "";
                DateTime.TryParse(MiniJson.Str(e, "date"), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out game.startUtc);
                games.Add(game);
            }
            return games;
        }

        public static string PeriodName(int period) => period <= 0 ? "" : period <= 4 ? "Q" + period : period == 5 ? "OT" : (period - 4) + "OT";

        /// <summary>What the clock says for a game in progress: "Q2 5:12", "HALF", "END Q3".</summary>
        public static string LiveDetail(string statusName, int period, string clock, string shortDetail)
        {
            switch (statusName)
            {
                case "STATUS_HALFTIME": return "HALF";
                case "STATUS_END_PERIOD": return "END " + PeriodName(period);
                case "STATUS_DELAYED": case "STATUS_SUSPENDED": case "STATUS_RAIN_DELAY": return (shortDetail ?? "").ToUpperInvariant();
            }
            return (PeriodName(period) + " " + (clock ?? "")).Trim();
        }

        public static string FinalDetail(string shortDetail) => string.IsNullOrWhiteSpace(shortDetail) ? "FINAL" : shortDetail.Trim().ToUpperInvariant();

        /// <summary>A start time in the viewer's own time zone ("7:00 PM").</summary>
        public static string StartText(DateTime startUtc, TimeSpan offset) => (startUtc + offset).ToString("h:mm tt", CultureInfo.InvariantCulture);

        // ------------------------------------------------------------------ what to show

        /// <summary>The team's game today (the first that involves it), or null.</summary>
        public static NbaGame Pick(IReadOnlyList<NbaGame> games, string team)
        {
            if (games == null) return null;
            foreach (var game in games) if (game.Involves(team)) return game;
            return null;
        }

        /// <summary>Whether the chip shows this game now: from three hours before the start through about six hours after it.</summary>
        public static bool ChipVisible(NbaGame game, DateTime nowUtc)
        {
            if (game == null) return false;
            double hours = (nowUtc - game.startUtc).TotalHours;
            switch (game.state)
            {
                case NbaGameState.Live: return true;
                case NbaGameState.Final: return hours < 6.0;
                default: return hours > -3.0;
            }
        }

        /// <summary>1 when <paramref name="team"/> is ahead, -1 when behind, 0 when level, not started, or not in the game.</summary>
        public static int Mood(NbaGame game, string team)
        {
            if (game == null || game.state == NbaGameState.Pre || !game.Involves(team)) return 0;
            int mine = game.home == team ? game.homeScore : game.awayScore, theirs = game.home == team ? game.awayScore : game.homeScore;
            return mine > theirs ? 1 : mine < theirs ? -1 : 0;
        }

        /// <summary>The chip's one line, from the favourite's side: "LIVE · DET 51  PHI 54 · Q2 5:12".</summary>
        public static string ChipLine(NbaGame game, string team, TimeSpan offset)
        {
            if (game == null) return "";
            bool home = game.home == team;
            string me = home ? game.home : game.away, them = home ? game.away : game.home;
            int mine = home ? game.homeScore : game.awayScore, theirs = home ? game.awayScore : game.homeScore;
            switch (game.state)
            {
                case NbaGameState.Live: return $"LIVE · {me} {mine}  {them} {theirs} · {game.detail}";
                case NbaGameState.Final: return $"{(mine > theirs ? "W" : mine < theirs ? "L" : "T")} · {me} {mine}  {them} {theirs} · {game.detail}";
                default: return $"{me} {(home ? "vs" : "@")} {them} · {StartText(game.startUtc, offset)}";
            }
        }

        /// <summary>A row in the full list: "PHI 54  @  DET 51   Q2 5:12" (away @ home), or the start time before the tip.</summary>
        public static string RowLine(NbaGame game, TimeSpan offset)
        {
            string tail = game.state == NbaGameState.Pre ? StartText(game.startUtc, offset) : game.detail;
            return game.state == NbaGameState.Pre ? $"{game.away}  @  {game.home}    {tail}"
                : $"{game.away} {game.awayScore}  @  {game.home} {game.homeScore}    {tail}";
        }

        /// <summary>The list in the order it reads best: the favourite's game, then live games, upcoming games by start time, finished games.</summary>
        public static List<NbaGame> Sorted(IReadOnlyList<NbaGame> games, string team)
        {
            var list = new List<NbaGame>(games ?? new List<NbaGame>());
            list.Sort((a, b) =>
            {
                int rank(NbaGame g) => g.Involves(team) ? 0 : g.state == NbaGameState.Live ? 1 : g.state == NbaGameState.Pre ? 2 : 3;
                int c = rank(a).CompareTo(rank(b));
                return c != 0 ? c : a.startUtc.CompareTo(b.startUtc);
            });
            return list;
        }

        // ------------------------------------------------------------------ polling

        /// <summary>
        /// Seconds until the next fetch: quick while a game is on, relaxed before the next tip-off (waking up ten minutes before it),
        /// slow when nothing is left today, and backing off after failures. Never hammers the feed.
        /// </summary>
        public static float RefreshSeconds(IReadOnlyList<NbaGame> games, int failures, DateTime nowUtc)
        {
            if (failures > 0) return Math.Min(300f, 20f * (float)Math.Pow(2, Math.Min(failures, 4)));
            if (games == null || games.Count == 0) return 300f;
            double soonest = double.MaxValue;
            foreach (var game in games)
            {
                if (game.state == NbaGameState.Live) return 20f;
                if (game.state == NbaGameState.Pre) soonest = Math.Min(soonest, (game.startUtc - nowUtc).TotalSeconds);
            }
            if (soonest == double.MaxValue) return 600f;                   // everything is final
            if (soonest <= 1200) return 30f;                               // about to start (or a late start)
            return (float)Math.Max(60, Math.Min(600, soonest - 600));
        }
    }
}
