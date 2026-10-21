#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using ProjectHollywood.Progression;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ProjectHollywood.Editor.Tests
{
    // Diddy's Dare in every match: dealing per role and map, judging, the solo bonus and the lifetime count (DiddyDares.cs).
    public sealed class DiddyDareTests
    {
        private static readonly DiddyDare[] AllDares = System.Enum.GetValues(typeof(DiddyDare)).Cast<DiddyDare>().Where(d => d != DiddyDare.None).ToArray();
        private static readonly DareMap FullDistrict = new DareMap { receipts = true, shops = true, stations = true };

        [TearDown]
        public void Restore() { PlayerProgress.UseStore(null); DiddyDares.Reset(); }

        [Test]
        public void EveryDareBelongsToOneRoleAndReadsWell()
        {
            foreach (var dare in AllDares)
            {
                Assert.AreNotEqual(DiddyDareRules.IsGuestDare(dare), DiddyDareRules.IsHunterDare(dare), $"{dare} must be for exactly one role");
                Assert.IsNotEmpty(DiddyDareRules.Title(dare)); Assert.IsNotEmpty(DiddyDareRules.Goal(dare));
                Assert.LessOrEqual(DiddyDareRules.Dealt(dare).Length, 200, "fits an announcement banner");
            }
            Assert.AreNotEqual("Whistleblower", DiddyDareRules.Title(DiddyDare.DoubleLeak), "dare titles stay clear of achievement names");
        }

        [Test]
        public void DaresAreDealtForTheRoleAndWhatTheMapHas()
        {
            var guestsSeen = new HashSet<DiddyDare>(); var huntersSeen = new HashSet<DiddyDare>();
            for (float roll = 0; roll < 1; roll += .01f)
            {
                guestsSeen.Add(DiddyDareRules.Pick(PlayerRole.Survivor, FullDistrict, roll));
                huntersSeen.Add(DiddyDareRules.Pick(PlayerRole.Hunter, FullDistrict, roll));
                var bare = DiddyDareRules.Pick(PlayerRole.Survivor, new DareMap(), roll);
                Assert.IsTrue(DiddyDareRules.Available(bare, new DareMap()), $"{bare} needs something a bare map lacks");
                var bareHunter = DiddyDareRules.Pick(PlayerRole.Hunter, new DareMap(), roll);
                Assert.IsTrue(DiddyDareRules.Available(bareHunter, new DareMap()), $"{bareHunter} needs something a bare map lacks");
            }
            Assert.IsTrue(guestsSeen.All(DiddyDareRules.IsGuestDare)); Assert.IsTrue(huntersSeen.All(DiddyDareRules.IsHunterDare));
            Assert.AreEqual(AllDares.Count(DiddyDareRules.IsGuestDare), guestsSeen.Count, "the Detroit district can deal every guest dare");
            Assert.AreEqual(AllDares.Count(DiddyDareRules.IsHunterDare), huntersSeen.Count, "the Detroit district can deal every hunter dare");
            Assert.AreEqual(DiddyDare.None, DiddyDareRules.Pick(PlayerRole.Spectator, FullDistrict, .5f), "spectators sit this one out");
            Assert.IsFalse(DiddyDareRules.Available(DiddyDare.ShoppingSpree, new DareMap { receipts = true }), "no Combover/Wal-Debt items, no shopping");
            Assert.IsFalse(DiddyDareRules.Available(DiddyDare.BigBrother, new DareMap { receipts = true, shops = true }), "no CCTV/fryer, no Big Brother");
        }

        [Test]
        public void CountDaresLandTheMomentTheyAreReached()
        {
            Assert.IsTrue(DiddyDareRules.AchievedEarly(DiddyDare.DoubleLeak, new DareProgress { leaks = 2 }));
            Assert.IsFalse(DiddyDareRules.AchievedEarly(DiddyDare.DoubleLeak, new DareProgress { leaks = 1 }));
            Assert.IsTrue(DiddyDareRules.AchievedEarly(DiddyDare.BatterUp, new DareProgress { stuns = 2 }));
            Assert.IsTrue(DiddyDareRules.AchievedEarly(DiddyDare.ShoppingSpree, new DareProgress { shopKinds = 3 }));
            Assert.IsFalse(DiddyDareRules.AchievedEarly(DiddyDare.ShoppingSpree, new DareProgress { shopKinds = 2 }));
            Assert.IsTrue(DiddyDareRules.AchievedEarly(DiddyDare.Served, new DareProgress { gadgetStuns = 1 }));
            Assert.IsFalse(DiddyDareRules.AchievedEarly(DiddyDare.Served, new DareProgress { stuns = 3 }), "a bat or spatula stun is not a gadget");
            Assert.IsTrue(DiddyDareRules.AchievedEarly(DiddyDare.GateCrasher, new DareProgress { escaped = true }));
            Assert.IsTrue(DiddyDareRules.AchievedEarly(DiddyDare.PaperShredder, new DareProgress { shreds = 3 }));
            Assert.IsTrue(DiddyDareRules.AchievedEarly(DiddyDare.ClosetRaid, new DareProgress { dragOuts = 2 }));
            foreach (var endDare in new[] { DiddyDare.Ghost, DiddyDare.LightsOff, DiddyDare.Untouched, DiddyDare.Speedrun, DiddyDare.Unshakeable, DiddyDare.InTheDark, DiddyDare.BigBrother })
                Assert.IsFalse(DiddyDareRules.AchievedEarly(endDare, new DareProgress { leaks = 9, stuns = 9, gadgetStuns = 9, shopKinds = 9, shreds = 9, dragOuts = 9, escaped = true }),
                    $"{endDare} can only be judged at the end");
        }

        [Test]
        public void EndOfMatchDaresAreJudgedOnWhatThePlayerDid()
        {
            var standing = new MatchResultSummary { role = PlayerRole.Survivor, reason = MatchWinReason.SurvivorsOutlastedTimer, alive = true };
            var signed = new MatchResultSummary { role = PlayerRole.Survivor, reason = MatchWinReason.HunterEliminatedAll, alive = false };
            Assert.IsTrue(DiddyDareRules.Met(DiddyDare.Ghost, standing, 540, default));
            Assert.IsFalse(DiddyDareRules.Met(DiddyDare.Ghost, standing, 540, new DareProgress { hid = true }));
            Assert.IsFalse(DiddyDareRules.Met(DiddyDare.Ghost, signed, 300, default), "a signed guest did not make it");
            Assert.IsFalse(DiddyDareRules.Met(DiddyDare.LightsOff, standing, 540, new DareProgress { lit = true }));
            Assert.IsFalse(DiddyDareRules.Met(DiddyDare.Untouched, standing, 540, new DareProgress { hurt = true }));
            Assert.IsTrue(DiddyDareRules.Met(DiddyDare.Untouched, new MatchResultSummary { role = PlayerRole.Survivor, reason = MatchWinReason.SurvivorsEscaped, escaped = true }, 400, default),
                "getting out through the gate counts as making it");
            var sweep = new MatchResultSummary { role = PlayerRole.Hunter, reason = MatchWinReason.HunterEliminatedAll, alive = true, guests = 4, guestsSigned = 4 };
            Assert.IsTrue(DiddyDareRules.Met(DiddyDare.Speedrun, sweep, DiddyDareRules.SpeedrunSeconds, default));
            Assert.IsFalse(DiddyDareRules.Met(DiddyDare.Speedrun, sweep, DiddyDareRules.SpeedrunSeconds + 1, default));
            Assert.IsFalse(DiddyDareRules.Met(DiddyDare.Unshakeable, sweep, 300, new DareProgress { stunned = true }));
            Assert.IsTrue(DiddyDareRules.Met(DiddyDare.InTheDark, sweep, 300, new DareProgress { hid = true }));
            Assert.IsFalse(DiddyDareRules.Met(DiddyDare.BigBrother, sweep, 300, new DareProgress { usedCctv = true }), "needs the fryer too");
            Assert.IsTrue(DiddyDareRules.Met(DiddyDare.BigBrother, sweep, 300, new DareProgress { usedCctv = true, usedFryer = true }));
            var lost = new MatchResultSummary { role = PlayerRole.Hunter, reason = MatchWinReason.SurvivorsEscaped, alive = true, guests = 4, guestsSigned = 1 };
            Assert.IsFalse(DiddyDareRules.Met(DiddyDare.InTheDark, lost, 540, default), "the hunter's end dares need a win");
        }

        [Test]
        public void SoloPaysForAPulledOffDare()
        {
            var standing = new MatchResultSummary { role = PlayerRole.Survivor, reason = MatchWinReason.SurvivorsOutlastedTimer, alive = true, guests = 3 };
            int plain = SoloRules.Score(standing, 540, 540, 540, SoloDifficulty.Hard, out _);
            var dared = standing; dared.dare = DiddyDare.Ghost; dared.dareDone = true;
            Assert.AreEqual(plain + Mathf.RoundToInt(DiddyDareRules.SoloBonus * 1.5f), SoloRules.Score(dared, 540, 540, 540, SoloDifficulty.Hard, out string lines));
            StringAssert.Contains("Dare: Ghost", lines);
            dared.dareDone = false;
            Assert.AreEqual(plain, SoloRules.Score(dared, 540, 540, 540, SoloDifficulty.Hard, out _), "a failed dare pays nothing");
        }

        [Test]
        public void PulledOffDaresCountTowardLifetimeStatsAndAchievements()
        {
            var store = new MemoryProgressStore(); PlayerProgress.UseStore(store);
            var match = new MatchResultSummary { role = PlayerRole.Hunter, reason = MatchWinReason.HunterEliminatedAll, alive = true, guests = 2, guestsSigned = 2, dare = DiddyDare.ClosetRaid, dareDone = true };
            var unlocked = PlayerProgress.RecordMatch(match);
            Assert.AreEqual(1, PlayerProgress.Stats.daresCompleted);
            Assert.IsTrue(unlocked.Any(a => a.Id == "FIRST_DARE"));
            match.dareDone = false; PlayerProgress.RecordMatch(match);
            Assert.AreEqual(1, PlayerProgress.Stats.daresCompleted, "a blown dare does not count");
            var abandoned = match; abandoned.reason = MatchWinReason.HostEndedMatch; abandoned.dareDone = true; PlayerProgress.RecordMatch(abandoned);
            Assert.AreEqual(1, PlayerProgress.Stats.daresCompleted, "a match the host ended early counts for nothing");
            var corrupt = new PlayerStatsData { daresCompleted = -4 }; corrupt.Sanitize();
            Assert.AreEqual(0, corrupt.daresCompleted);
            StringAssert.Contains("daresCompleted", store.Json);
        }

        [Test]
        public void ThePlayersOwnDareFollowsWhatTheHostSays()
        {
            DiddyDares.Dealt(DiddyDare.Served);
            Assert.AreEqual(DiddyDare.Served, DiddyDares.Mine); Assert.IsFalse(DiddyDares.MineDone);
            DiddyDares.Completed(DiddyDare.Ghost);
            Assert.IsFalse(DiddyDares.MineDone, "someone else's dare is not mine");
            DiddyDares.Completed(DiddyDare.Served);
            Assert.IsTrue(DiddyDares.MineDone); StringAssert.Contains("DONE", DiddyDares.Status);
            DiddyDares.Reset();
            Assert.AreEqual(DiddyDare.None, DiddyDares.Mine); Assert.AreEqual("", DiddyDares.Status);
        }
    }

    public sealed partial class ControllerMenuPlayTests
    {
        // An ordinary hosted (online-style) match: every human gets a secret dare, pulling one off is shouted out to the lobby,
        // and the verdict reaches the results, the highlights and the player's lifetime stats.
        [UnityTest, Timeout(300000)]
        public IEnumerator OnlineMatchesDealSecretDaresAndShoutOutWhoPullsThemOff()
        {
            PlayerProgress.UseStore(new MemoryProgressStore());
            var heard = new List<(AnnouncementKind kind, string text)>();
            System.Action<AnnouncementKind, string> listen = (kind, text) => heard.Add((kind, text));
            MatchStateNetwork.Announced += listen;
            try
            {
                SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
                SessionController.Instance.preferredRole = PlayerRole.Hunter;
                var start = SessionController.Instance.StartLocalHostAsync("127.0.0.1", 18793, "NetworkTest");
                yield return Until(() => start.IsCompleted, "Host did not start");
                Assert.IsTrue(start.Result.success, start.Result.errorMessage);
                Assert.IsFalse(SoloMatch.Active, "a hosted match is not a solo match");
                yield return Until(() => NetworkPlayerCharacter.LocalPlayer && MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned, "Hosted match did not load");
                var match = MatchStateNetwork.Instance; var hunter = NetworkPlayerCharacter.LocalPlayer;
                hunter.SetLobbyReadyRpc(true);
                var bot = match.SpawnBotSurvivorServer(); Assert.IsNotNull(bot);
                bot.GetComponent<SurvivorTactics>().enabled = false;
                match.RequestAdvanceRoundOrEndServerRpc(); yield return null;
                match.RequestAdvanceRoundOrEndServerRpc(); yield return null;
                yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Hosted match did not start");

                yield return Until(() => DiddyDares.Mine != DiddyDare.None, "the host player was never dealt a dare", 5);
                Assert.AreEqual(PlayerRole.Hunter, hunter.Role.Value);
                Assert.IsTrue(DiddyDareRules.IsHunterDare(DiddyDares.Mine), $"the hunter gets a hunter dare, not {DiddyDares.Mine}");
                Assert.AreEqual(DiddyDare.None, match.DareOf(bot), "bots get no dares");
                Assert.IsTrue(heard.Any(h => h.kind == AnnouncementKind.Dare && h.text.StartsWith("YOUR SECRET DARE")), "the dare is told to its player");
                Assert.IsFalse(match.VoiceChannelId.Value.IsEmpty, "online matches still open voice");

                // A Closet Raid lands the moment the second guest is dragged out of hiding, and the lobby hears who did it.
                match.AssignDareServer(hunter, DiddyDare.ClosetRaid);
                yield return Until(() => DiddyDares.Mine == DiddyDare.ClosetRaid, "the replacement dare did not arrive", 5);
                heard.Clear();
                match.NoteDareDragOutServer();
                yield return null; yield return null;
                Assert.IsFalse(heard.Any(h => h.kind == AnnouncementKind.Dare), "one drag-out is not two");
                match.NoteDareDragOutServer();
                yield return Until(() => heard.Any(h => h.kind == AnnouncementKind.Dare), "nobody heard about the Closet Raid", 5);
                string shout = heard.First(h => h.kind == AnnouncementKind.Dare).text;
                StringAssert.Contains("PULLED OFF DIDDY'S DARE: CLOSET RAID", shout);
                StringAssert.Contains(hunter.PlayerNameNet.Value.ToString().ToUpperInvariant(), shout);
                yield return Until(() => DiddyDares.MineDone, "the player's own dare was not marked done", 5);

                match.EndMatchWithResultsServer(MatchWinReason.HunterEliminatedAll);
                yield return Until(() => PlayerProgress.Stats.matchesPlayed == 1, "the match result never reached the player", 5);
                Assert.AreEqual(1, PlayerProgress.Stats.daresCompleted);
                Assert.IsTrue(PlayerProgress.Stats.Has("FIRST_DARE"));
                Assert.IsTrue(DiddyDares.Mine == DiddyDare.ClosetRaid && DiddyDares.MineDone);
                StringAssert.Contains("DARES PULLED OFF", match.MatchHighlights.Value.ToString());
                StringAssert.Contains("Closet Raid", match.MatchHighlights.Value.ToString());

                // Rematch: a fresh secret dare. Getting stunned blows Unshakeable, and the results say so.
                match.RequestRematchServerRpc(); yield return null;
                Assert.AreEqual(DiddyDare.None, DiddyDares.Mine, "last match's dare is forgotten at the countdown");
                match.RequestAdvanceRoundOrEndServerRpc(); yield return null;
                yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Rematch did not start");
                yield return Until(() => DiddyDares.Mine != DiddyDare.None, "no dare for the rematch", 5);
                match.AssignDareServer(hunter, DiddyDare.Unshakeable);
                yield return Until(() => DiddyDares.Mine == DiddyDare.Unshakeable, "the replacement dare did not arrive", 5);
                hunter.StunRemaining.Value = 2; hunter.IsStunned.Value = true;
                yield return GameFrames(3);
                Recover(hunter);
                match.EndMatchWithResultsServer(MatchWinReason.HunterEliminatedAll);
                yield return Until(() => PlayerProgress.Stats.matchesPlayed == 2, "the rematch result never reached the player", 5);
                Assert.IsFalse(DiddyDares.MineDone, "a stunned hunter blew Unshakeable");
                Assert.AreEqual(1, PlayerProgress.Stats.daresCompleted);
                Assert.IsFalse(match.MatchHighlights.Value.ToString().Contains("DARES PULLED OFF"), "nobody pulled one off this time");
            }
            finally
            {
                MatchStateNetwork.Announced -= listen;
                PlayerProgress.UseStore(null);
            }
        }
    }
}
#endif
