#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using NUnit.Framework;
using ProjectHollywood.Gameplay;

namespace ProjectHollywood.Editor.Tests
{
    /// <summary>The hangout's NBA scores: the JSON reader, the ESPN feed's shape, the chip's line and the polling pace.</summary>
    public sealed class NbaScoreRulesTests
    {
        // A cut-down feed in the shape ESPN really sends (single quotes stand in for double quotes, to keep this readable).
        private static string Feed(string detroitState = "pre", string clock = "0.0", int period = 0, string statusName = "STATUS_SCHEDULED", string shortDetail = "11/4 - 7:00 PM EST", int home = 0, int away = 0)
        {
            string detroit = "{'id':'401','date':'2026-11-05T00:00Z','shortName':'PHI @ DET','competitions':[{'competitors':[" +
                "{'homeAway':'home','score':'" + home + "','team':{'abbreviation':'DET','displayName':'Detroit Pistons','shortDisplayName':'Pistons'}}," +
                "{'homeAway':'away','score':'" + away + "','team':{'abbreviation':'PHI','displayName':'Philadelphia 76ers','shortDisplayName':'76ers'}}]}]," +
                "'status':{'clock':0.0,'displayClock':'" + clock + "','period':" + period + ",'type':{'name':'" + statusName + "','state':'" + detroitState + "','shortDetail':'" + shortDetail + "'}}}";
            string other = "{'id':'402','date':'2026-11-05T02:30Z','competitions':[{'competitors':[" +
                "{'homeAway':'home','score':'101','team':{'abbreviation':'LAC','displayName':'LA Clippers'}}," +
                "{'homeAway':'away','score':'99','team':{'abbreviation':'MIA','displayName':'Miami Heat'}}]}]," +
                "'status':{'displayClock':'0.0','period':4,'type':{'name':'STATUS_FINAL','state':'post','shortDetail':'Final'}}}";
            return ("{'day':{'date':'2026-11-04'},'events':[" + detroit + "," + other + "]}").Replace('\'', '"');
        }

        // ------------------------------------------------------------------ the JSON reader
        [Test]
        public void TheReaderReadsObjectsArraysNumbersAndEscapes()
        {
            var value = MiniJson.Parse("{'a':[1,2.5,-3e2,true,false,null],'b':{'c':'x'}}".Replace((char)39, (char)34));
            Assert.IsNotNull(value);
            var list = MiniJson.Array(MiniJson.Get(value, "a"));
            Assert.AreEqual(6, list.Count);
            Assert.AreEqual(2.5, (double)list[1], 1e-9); Assert.AreEqual(-300.0, (double)list[2], 1e-9);
            Assert.AreEqual(true, list[3]); Assert.AreEqual(false, list[4]); Assert.IsNull(list[5]);
            Assert.AreEqual("x", MiniJson.Str(MiniJson.Get(value, "b"), "c"));
            Assert.AreEqual("fallback", MiniJson.Str(value, "missing", "fallback"));
            Assert.AreEqual(7.0, MiniJson.Num(MiniJson.Parse("{'n':'7'}".Replace('\'', '"')), "n"), "a number sent as a string still reads");
        }

        [Test]
        public void TheReaderHandlesUnicodeAndStringEscapes()
        {
            string json = "{\"a\":\"caf\\u00e9 \\\"quoted\\\" line\\nbreak \\/ slash\"}";
            Assert.AreEqual("café \"quoted\" line\nbreak / slash", MiniJson.Str(MiniJson.Parse(json), "a"));
        }

        [TestCase("")]
        [TestCase("{")]
        [TestCase("{'a':}")]
        [TestCase("[1,2,")]
        [TestCase("{'a':1} trailing")]
        [TestCase("nope")]
        [TestCase("{'a':'unterminated}")]
        [TestCase("{'a':'bad \\q escape'}")]
        public void MalformedJsonGivesNullNotAnException(string json)
        {
            Assert.IsNull(MiniJson.Parse(json.Replace('\'', '"')));
        }

        [Test]
        public void ADeepOrHugeDocumentIsRefused()
        {
            Assert.IsNull(MiniJson.Parse(new string('[', 200) + new string(']', 200)), "too deep");
            Assert.IsNull(MiniJson.Parse("[" + new string(' ', MiniJson.MaxChars) + "]"), "too big");
            Assert.IsNotNull(MiniJson.Parse(new string('[', 20) + new string(']', 20)));
        }

        // ------------------------------------------------------------------ the feed
        [Test]
        public void AScheduledGameParsesWithItsTeamsAndStartTime()
        {
            var games = NbaScoreRules.Parse(Feed());
            Assert.AreEqual(2, games.Count);
            var game = games[0];
            Assert.AreEqual("DET", game.home); Assert.AreEqual("PHI", game.away);
            Assert.AreEqual("Pistons", game.homeName); Assert.AreEqual("76ers", game.awayName);
            Assert.AreEqual(NbaGameState.Pre, game.state); Assert.AreEqual("", game.detail);
            Assert.AreEqual(new DateTime(2026, 11, 5, 0, 0, 0, DateTimeKind.Utc), game.startUtc.ToUniversalTime());
            Assert.IsTrue(game.Involves("DET")); Assert.IsFalse(game.Involves("LAL")); Assert.IsFalse(game.Involves(""));
        }

        [Test]
        public void ALiveGameShowsItsScoreQuarterAndClock()
        {
            var game = NbaScoreRules.Parse(Feed("in", "5:12", 2, "STATUS_IN_PROGRESS", "5:12 - 2nd", 54, 51))[0];
            Assert.AreEqual(NbaGameState.Live, game.state);
            Assert.AreEqual(54, game.homeScore); Assert.AreEqual(51, game.awayScore);
            Assert.AreEqual("Q2 5:12", game.detail);
        }

        [Test]
        public void HalftimeBetweenQuartersOvertimeAndFinalsReadCorrectly()
        {
            Assert.AreEqual("HALF", NbaScoreRules.LiveDetail("STATUS_HALFTIME", 2, "0.0", "Halftime"));
            Assert.AreEqual("END Q3", NbaScoreRules.LiveDetail("STATUS_END_PERIOD", 3, "0.0", "End of 3rd"));
            Assert.AreEqual("OT 2:01", NbaScoreRules.LiveDetail("STATUS_IN_PROGRESS", 5, "2:01", ""));
            Assert.AreEqual("2OT 0:45", NbaScoreRules.LiveDetail("STATUS_IN_PROGRESS", 6, "0:45", ""));
            Assert.AreEqual("Q4 34.5", NbaScoreRules.LiveDetail("STATUS_IN_PROGRESS", 4, "34.5", ""));
            Assert.AreEqual("FINAL", NbaScoreRules.FinalDetail("Final"));
            Assert.AreEqual("FINAL/OT", NbaScoreRules.FinalDetail("Final/OT"));
            Assert.AreEqual("FINAL", NbaScoreRules.FinalDetail(""));
        }

        [Test]
        public void ABrokenOrUnrelatedFeedGivesNullAndOddEntriesAreSkipped()
        {
            Assert.IsNull(NbaScoreRules.Parse("not json"));
            Assert.IsNull(NbaScoreRules.Parse("{'events':5}".Replace('\'', '"')));
            Assert.IsNull(NbaScoreRules.Parse("{'sports':[]}".Replace('\'', '"')));
            Assert.AreEqual(0, NbaScoreRules.Parse("{'events':[]}".Replace('\'', '"')).Count);
            var odd = "{'events':[5,{'competitions':[]},{'competitions':[{'competitors':[{'homeAway':'home','team':{'abbreviation':'DET'}}]}]}]}".Replace('\'', '"');
            Assert.AreEqual(0, NbaScoreRules.Parse(odd).Count, "a game without both teams is dropped, nothing throws");
        }

        // ------------------------------------------------------------------ what is shown
        [Test]
        public void TheChipLineIsFromTheFavouritesSide()
        {
            var offset = TimeSpan.FromHours(-5);
            var pre = NbaScoreRules.Parse(Feed())[0];
            Assert.AreEqual("DET vs PHI · 7:00 PM", NbaScoreRules.ChipLine(pre, "DET", offset), "a home game, in the viewer's own time zone");
            Assert.AreEqual("PHI @ DET · 7:00 PM", NbaScoreRules.ChipLine(pre, "PHI", offset), "the road team is 'at'");
            var live = NbaScoreRules.Parse(Feed("in", "5:12", 2, "STATUS_IN_PROGRESS", "", 54, 51))[0];
            Assert.AreEqual("LIVE · DET 54  PHI 51 · Q2 5:12", NbaScoreRules.ChipLine(live, "DET", offset));
            Assert.AreEqual("LIVE · PHI 51  DET 54 · Q2 5:12", NbaScoreRules.ChipLine(live, "PHI", offset));
            var final = NbaScoreRules.Parse(Feed("post", "0.0", 4, "STATUS_FINAL", "Final", 112, 104))[0];
            Assert.AreEqual("W · DET 112  PHI 104 · FINAL", NbaScoreRules.ChipLine(final, "DET", offset));
            Assert.AreEqual("L · PHI 104  DET 112 · FINAL", NbaScoreRules.ChipLine(final, "PHI", offset));
            Assert.AreEqual("", NbaScoreRules.ChipLine(null, "DET", offset));
        }

        [Test]
        public void TheMoodSaysWhoIsAheadAndIsNeutralBeforeTheTip()
        {
            Assert.AreEqual(0, NbaScoreRules.Mood(NbaScoreRules.Parse(Feed())[0], "DET"));
            var live = NbaScoreRules.Parse(Feed("in", "5:12", 2, "STATUS_IN_PROGRESS", "", 54, 51))[0];
            Assert.AreEqual(1, NbaScoreRules.Mood(live, "DET")); Assert.AreEqual(-1, NbaScoreRules.Mood(live, "PHI"));
            Assert.AreEqual(0, NbaScoreRules.Mood(live, "LAL"), "not in the game");
            var level = NbaScoreRules.Parse(Feed("in", "1:00", 4, "STATUS_IN_PROGRESS", "", 90, 90))[0];
            Assert.AreEqual(0, NbaScoreRules.Mood(level, "DET"));
        }

        [Test]
        public void TheChipShowsFromThreeHoursBeforeTipOffToSixHoursAfter()
        {
            var game = NbaScoreRules.Parse(Feed())[0];   // tips at 2026-11-05 00:00 UTC
            var tip = game.startUtc;
            Assert.IsFalse(NbaScoreRules.ChipVisible(game, tip.AddHours(-5)));
            Assert.IsTrue(NbaScoreRules.ChipVisible(game, tip.AddHours(-2.9)));
            game.state = NbaGameState.Live;
            Assert.IsTrue(NbaScoreRules.ChipVisible(game, tip.AddHours(2)));
            game.state = NbaGameState.Final;
            Assert.IsTrue(NbaScoreRules.ChipVisible(game, tip.AddHours(4)));
            Assert.IsFalse(NbaScoreRules.ChipVisible(game, tip.AddHours(7)));
            Assert.IsFalse(NbaScoreRules.ChipVisible(null, tip));
        }

        [Test]
        public void TheListPutsTheFavouritesGameFirstThenLiveThenUpcomingThenFinished()
        {
            var a = new NbaGame { home = "BOS", away = "MIL", state = NbaGameState.Final };
            var b = new NbaGame { home = "NY", away = "CHI", state = NbaGameState.Live };
            var c = new NbaGame { home = "DET", away = "PHI", state = NbaGameState.Pre };
            var d = new NbaGame { home = "SA", away = "DAL", state = NbaGameState.Pre, startUtc = new DateTime(2026, 11, 5, 3, 0, 0, DateTimeKind.Utc) };
            var e = new NbaGame { home = "GS", away = "LAL", state = NbaGameState.Pre, startUtc = new DateTime(2026, 11, 5, 1, 0, 0, DateTimeKind.Utc) };
            var sorted = NbaScoreRules.Sorted(new List<NbaGame> { a, b, d, e, c }, "DET");
            CollectionAssert.AreEqual(new[] { c, b, e, d, a }, sorted);
            Assert.AreEqual("MIL 0  @  BOS 0", NbaScoreRules.RowLine(a, TimeSpan.Zero).TrimEnd(), "a row shows both scores for a game that has started");
        }

        [Test]
        public void TheTeamPickerCyclesAllThirtyAndWraps()
        {
            Assert.AreEqual(30, NbaScoreRules.Teams.Length);
            Assert.AreEqual(NbaScoreRules.Teams.Length, NbaScoreRules.Nicknames.Length);
            Assert.AreEqual("Pistons", NbaScoreRules.Nickname("DET"));
            Assert.AreEqual("Pistons", NbaScoreRules.Nickname("garbage"), "an unknown saved team falls back to the Pistons");
            string team = "DET";
            for (int i = 0; i < NbaScoreRules.Teams.Length; i++) team = NbaScoreRules.Cycle(team, 1);
            Assert.AreEqual("DET", team, "a full lap returns to the start");
            Assert.AreEqual(NbaScoreRules.Teams[NbaScoreRules.Teams.Length - 1], NbaScoreRules.Cycle(NbaScoreRules.Teams[0], -1), "backwards wraps too");
            CollectionAssert.AllItemsAreUnique(NbaScoreRules.Teams);
        }

        // A developer check against a real download of the feed (set NBA_FEED_SAMPLE to a saved copy of NbaScoreRules.FeedUrl); skipped otherwise.
        [Test]
        public void ARealSavedFeedParsesToWholeGames()
        {
            string path = Environment.GetEnvironmentVariable("NBA_FEED_SAMPLE");
            if (string.IsNullOrEmpty(path) || !System.IO.File.Exists(path)) Assert.Ignore("set NBA_FEED_SAMPLE to try a real download");
            var games = NbaScoreRules.Parse(System.IO.File.ReadAllText(path));
            Assert.IsNotNull(games, "the real feed is read");
            Assert.Greater(games.Count, 0);
            foreach (var game in games)
            {
                Assert.IsTrue(game.home.Length >= 2 && game.home.Length <= 4, "team abbreviations look like abbreviations: " + game.home);
                Assert.IsTrue(game.away.Length >= 2 && game.away.Length <= 4, game.away);
                Assert.IsTrue(Array.IndexOf(NbaScoreRules.Teams, game.home) >= 0, "unknown home team " + game.home);
                Assert.IsTrue(Array.IndexOf(NbaScoreRules.Teams, game.away) >= 0, "unknown away team " + game.away);
                Assert.Greater(game.startUtc.Year, 2000, "a start time was read for " + game.id);
                TestContext.WriteLine(NbaScoreRules.RowLine(game, TimeSpan.FromHours(-5)));
            }
        }

        // ------------------------------------------------------------------ polling
        [Test]
        public void TheFeedIsPolledQuicklyOnlyWhileAGameIsOnAndNeverHammered()
        {
            var now = new DateTime(2026, 11, 5, 1, 0, 0, DateTimeKind.Utc);
            var live = new NbaGame { state = NbaGameState.Live };
            var soon = new NbaGame { state = NbaGameState.Pre, startUtc = now.AddMinutes(10) };
            var later = new NbaGame { state = NbaGameState.Pre, startUtc = now.AddHours(5) };
            var done = new NbaGame { state = NbaGameState.Final };
            Assert.AreEqual(20f, NbaScoreRules.RefreshSeconds(new[] { live, later }, 0, now));
            Assert.AreEqual(30f, NbaScoreRules.RefreshSeconds(new[] { soon }, 0, now));
            Assert.AreEqual(600f, NbaScoreRules.RefreshSeconds(new[] { later }, 0, now), "far from tip-off it waits, waking ten minutes before");
            Assert.AreEqual(600f, NbaScoreRules.RefreshSeconds(new[] { done }, 0, now));
            Assert.AreEqual(300f, NbaScoreRules.RefreshSeconds(new List<NbaGame>(), 0, now));
            float last = 0f;
            for (int failures = 1; failures <= 8; failures++)
            {
                float wait = NbaScoreRules.RefreshSeconds(new[] { live }, failures, now);
                Assert.GreaterOrEqual(wait, last, "each failure waits at least as long");
                Assert.LessOrEqual(wait, 300f, "but never more than five minutes");
                last = wait;
            }
            Assert.GreaterOrEqual(NbaScoreRules.RefreshSeconds(new[] { live }, 1, now), 40f);
        }
    }
}
#endif
