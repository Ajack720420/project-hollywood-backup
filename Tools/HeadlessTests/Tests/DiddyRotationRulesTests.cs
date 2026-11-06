using System.Collections.Generic;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;

namespace ProjectHollywood.Headless.Tests
{
    // 2026-11-01: Diddy goes round a group of friends instead of landing on the same person every match.
    public sealed class DiddyRotationRulesTests
    {
        static DiddyRotationRules.Candidate Human(ulong id, PlayerRole preference = PlayerRole.None, int last = -1) =>
            new DiddyRotationRules.Candidate { id = id, human = true, preference = preference, lastTurn = last };
        static DiddyRotationRules.Candidate Bot(ulong id) =>
            new DiddyRotationRules.Candidate { id = id, human = false, lastTurn = -1 };

        // Plays a session of matches the way MatchStateNetwork does: pick, then count the turn.
        static List<ulong> Session(List<DiddyRotationRules.Candidate> players, int matches, int firstMatch = 0)
        {
            var order = new List<ulong>();
            for (int match = firstMatch; match < firstMatch + matches; match++)
            {
                int pick = DiddyRotationRules.Pick(players);
                var chosen = players[pick]; chosen.lastTurn = match; players[pick] = chosen;
                order.Add(chosen.id);
            }
            return order;
        }

        [Test]
        public void CoopAlwaysCastsABotEvenWhenHumansAskForDiddyAndAcrossRematches()
        {
            var players = new List<DiddyRotationRules.Candidate> { Human(0, PlayerRole.Hunter), Human(1), Bot(9001), Bot(9000) };
            for (int match = 0; match < 8; match++)
            {
                int pick = DiddyRotationRules.Pick(players, aiOnly: true);
                Assert.IsFalse(players[pick].human);
                var chosen = players[pick]; chosen.lastTurn = match; players[pick] = chosen;
            }
            Assert.AreEqual(-1, DiddyRotationRules.Pick(new[] { Human(0), Human(1, PlayerRole.Survivor) }, aiOnly: true),
                "a missing bot must never silently force a human to be Diddy");
        }

        [Test]
        public void FriendsOnAnyTakeTurnsHostFirst()
        {
            var players = new List<DiddyRotationRules.Candidate> { Human(2), Human(0), Human(1), Bot(10005), Bot(10006) };
            CollectionAssert.AreEqual(new ulong[] { 0, 1, 2, 0, 1, 2 }, Session(players, 6));
        }

        [Test]
        public void AskingForDiddyWinsAndAskingToBeAGuestIsRespected()
        {
            var players = new List<DiddyRotationRules.Candidate> { Human(0, PlayerRole.Survivor), Human(1), Human(2, PlayerRole.Hunter) };
            CollectionAssert.AreEqual(new ulong[] { 2, 2, 2 }, Session(players, 3), "the one who asked keeps him");

            players = new List<DiddyRotationRules.Candidate> { Human(0, PlayerRole.Survivor), Human(1), Human(2) };
            CollectionAssert.AreEqual(new ulong[] { 1, 2, 1, 2 }, Session(players, 4), "never the one who asked to be a guest while others are on Any");

            players = new List<DiddyRotationRules.Candidate> { Human(0, PlayerRole.Hunter), Human(1, PlayerRole.Hunter), Human(2) };
            CollectionAssert.AreEqual(new ulong[] { 0, 1, 0, 1 }, Session(players, 4), "two who asked share him");

            players = new List<DiddyRotationRules.Candidate> { Human(0, PlayerRole.Survivor), Human(1, PlayerRole.Survivor) };
            CollectionAssert.AreEqual(new ulong[] { 0, 1, 0 }, Session(players, 3), "everyone asked to be a guest: still a person, still in turns");
        }

        [Test]
        public void PeopleBeforeBotsAndABotOnlyWhenNobodyIsThere()
        {
            Assert.AreEqual(2, DiddyRotationRules.Pick(new[] { Bot(10001), Bot(10002), Human(5, PlayerRole.Survivor) }));
            Assert.AreEqual(1, DiddyRotationRules.Pick(new[] { Bot(10002), Bot(10001) }), "bots alone: the lowest id");
            Assert.AreEqual(-1, DiddyRotationRules.Pick(new DiddyRotationRules.Candidate[0]));
        }

        [Test]
        public void SomeoneWhoJoinsLateGoesBeforeAnotherTurnForTheOthers()
        {
            // Host and a friend have had two turns each (matches 0-3); a third friend just joined. They're next, once.
            var players = new List<DiddyRotationRules.Candidate> { Human(0, last: 2), Human(1, last: 3), Human(7) };
            CollectionAssert.AreEqual(new ulong[] { 7, 0, 1, 7 }, Session(players, 4, 4));
        }

        [Test]
        public void TheLobbyBannerSaysWhatYouAskedForUntilRolesAreCast()
        {
            Assert.AreEqual("DIDDY TAKES TURNS — ROLES CAST AT THE START", DiddyRotationRules.LobbyBanner(PlayerRole.None, PlayerRole.None, false));
            StringAssert.StartsWith("YOU WANT DIDDY", DiddyRotationRules.LobbyBanner(PlayerRole.None, PlayerRole.Hunter, false));
            StringAssert.StartsWith("YOU WANT GUEST", DiddyRotationRules.LobbyBanner(PlayerRole.None, PlayerRole.Survivor, false));
            StringAssert.StartsWith("YOU'RE DIDDY", DiddyRotationRules.LobbyBanner(PlayerRole.Hunter, PlayerRole.Survivor, false), "cast beats the wish");
            StringAssert.StartsWith("YOU'RE A GUEST", DiddyRotationRules.LobbyBanner(PlayerRole.Survivor, PlayerRole.None, true));
            StringAssert.Contains("COIN TOSS", DiddyRotationRules.LobbyBanner(PlayerRole.None, PlayerRole.None, true), "solo on Random");
            foreach (var known in new[] { PlayerRole.None, PlayerRole.Hunter, PlayerRole.Survivor })
                foreach (var wish in new[] { PlayerRole.None, PlayerRole.Hunter, PlayerRole.Survivor })
                    foreach (bool solo in new[] { false, true })
                        Assert.LessOrEqual(DiddyRotationRules.LobbyBanner(known, wish, solo).Length, 44, "fits the banner (the old line was 51 mixed-case)");
        }

        [Test]
        public void TheLobbyAndResultsSayWhoIsUpNext()
        {
            Assert.AreEqual(DiddyRotationRules.NextIsYou, DiddyRotationRules.LobbyBanner(PlayerRole.None, PlayerRole.None, false, "Me", true));
            Assert.AreEqual("NEXT UP AS DIDDY: MAYA", DiddyRotationRules.LobbyBanner(PlayerRole.None, PlayerRole.Survivor, false, " Maya ", false));
            Assert.AreEqual("NEXT UP AS DIDDY: SUPERCALIFRAG…", DiddyRotationRules.LobbyBanner(PlayerRole.None, PlayerRole.None, false, "Supercalifragilistic", false));
            StringAssert.StartsWith("YOU'RE DIDDY", DiddyRotationRules.LobbyBanner(PlayerRole.Hunter, PlayerRole.None, false, "Maya", false), "cast beats the forecast");
            StringAssert.Contains("COIN TOSS", DiddyRotationRules.LobbyBanner(PlayerRole.None, PlayerRole.None, true, "Maya", true), "solo has no rotation");
            Assert.LessOrEqual(DiddyRotationRules.NextIsYou.Length, 44);
            Assert.LessOrEqual(DiddyRotationRules.LobbyBanner(PlayerRole.None, PlayerRole.None, false, "Supercalifragilistic", false).Length, 44);

            Assert.AreEqual("YOU'RE UP AS DIDDY NEXT", DiddyRotationRules.ResultsNextLine("Maya", true));
            Assert.AreEqual("NEXT UP AS DIDDY: MAYA", DiddyRotationRules.ResultsNextLine("Maya", false));
            Assert.AreEqual("", DiddyRotationRules.ResultsNextLine(null, false), "solo or the AI: nothing to say");
        }

        [Test]
        public void TheGuestIntroNamesAPersonAsDiddy()
        {
            Assert.AreEqual("MAYA IS DIDDY. GET OUT.", DiddyRotationRules.GuestHeadline(" Maya ", true, true));
            Assert.AreEqual("MAYA IS DIDDY. SURVIVE.", DiddyRotationRules.GuestHeadline("Maya", true, false));
            Assert.AreEqual("YOU'RE AT DIDDY'S PARTY. GET OUT.", DiddyRotationRules.GuestHeadline("P. Diddy (AI)", false, true), "the AI is just Diddy");
            Assert.AreEqual("SURVIVE DIDDY.", DiddyRotationRules.GuestHeadline("", true, false));
            string longName = DiddyRotationRules.GuestHeadline("Supercalifragilistic", true, true);
            Assert.AreEqual("SUPERCALIFRAG… IS DIDDY. GET OUT.", longName);
        }
    }
}
