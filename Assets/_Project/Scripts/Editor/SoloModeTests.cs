#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using ProjectHollywood.Progression;
using ProjectHollywood.UI;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ProjectHollywood.Editor.Tests
{
    // PLAY SOLO rules: bot tuning per difficulty, scoring, ranks and personal bests (SoloMatch.cs).
    public sealed class SoloModeTests
    {
        [TearDown]
        public void EndSolo() => SoloMatch.End();

        [Test]
        public void NormalTuningIsTheTuningEveryHostedMatchUses()
        {
            var normal = SoloRules.Tuning(SoloDifficulty.Normal);
            Assert.AreEqual(1f, normal.hunterSight); Assert.AreEqual(1f, normal.hunterHearing);
            Assert.AreEqual(.25f, normal.hunterSenseInterval); Assert.AreEqual(0f, normal.hunterIntuitionSeconds);
            Assert.IsTrue(normal.hunterUsesOilGun);
            Assert.AreEqual(18f, normal.guestAwareness); Assert.AreEqual(1f, normal.guestDecisionScale);
            Assert.AreEqual(.5f, normal.guestDodgeSkill, "a guest reads about half of his swings");
            Assert.AreEqual(1f, normal.scoreMultiplier);
            // Outside solo the bots always get Normal, whatever was last chosen on the solo page.
            SoloMatch.Begin(SoloRole.Hunter, SoloDifficulty.Nightmare, 4); SoloMatch.End();
            Assert.AreEqual(normal.hunterSight, SoloMatch.Tuning.hunterSight);
            Assert.AreEqual(normal.guestAwareness, SoloMatch.Tuning.guestAwareness);
            SoloMatch.Begin(SoloRole.Hunter, SoloDifficulty.Nightmare, 4);
            Assert.AreEqual(SoloRules.Tuning(SoloDifficulty.Nightmare).hunterSight, SoloMatch.Tuning.hunterSight);
        }

        [Test]
        public void EachDifficultyIsSharperAndWorthMore()
        {
            var levels = new[] { SoloDifficulty.Easy, SoloDifficulty.Normal, SoloDifficulty.Hard, SoloDifficulty.Nightmare }.Select(SoloRules.Tuning).ToArray();
            for (int i = 1; i < levels.Length; i++)
            {
                Assert.Greater(levels[i].hunterSight, levels[i - 1].hunterSight);
                Assert.Greater(levels[i].hunterHearing, levels[i - 1].hunterHearing);
                Assert.Less(levels[i].hunterSenseInterval, levels[i - 1].hunterSenseInterval);
                Assert.Greater(levels[i].guestAwareness, levels[i - 1].guestAwareness);
                Assert.Less(levels[i].guestDecisionScale, levels[i - 1].guestDecisionScale);
                Assert.Greater(levels[i].guestDodgeSkill, levels[i - 1].guestDodgeSkill);
                Assert.Greater(levels[i].scoreMultiplier, levels[i - 1].scoreMultiplier);
            }
            Assert.IsFalse(levels[0].hunterUsesOilGun, "Easy Diddy never uses the oil gun");
            Assert.IsFalse(levels[0].hunterPatrolSprint, "Easy Diddy walks his rounds");
            for (int i = 1; i < levels.Length; i++) Assert.IsTrue(levels[i].hunterPatrolSprint);
            Assert.Greater(levels[3].hunterIntuitionSeconds, 0); Assert.Less(levels[3].hunterIntuitionSeconds, levels[2].hunterIntuitionSeconds);
        }

        [Test]
        public void RoleChoiceDecidesWhoHunts()
        {
            Assert.IsTrue(SoloRules.HumanHunts(SoloRole.Hunter, .9f));
            Assert.IsFalse(SoloRules.HumanHunts(SoloRole.Survivor, .1f));
            Assert.IsTrue(SoloRules.HumanHunts(SoloRole.Random, .2f));
            Assert.IsFalse(SoloRules.HumanHunts(SoloRole.Random, .7f));
        }

        [Test]
        public void HunterScoreRewardsSignedGuestsSpeedAndDifficulty()
        {
            var sweep = new MatchResultSummary { role = PlayerRole.Hunter, reason = MatchWinReason.HunterEliminatedAll, alive = true, guests = 3, guestsSigned = 3 };
            int normal = SoloRules.Score(sweep, 480, 480, 1080, SoloDifficulty.Normal, out string lines);
            Assert.AreEqual(3000 + 1500 + 600 * 2, normal);
            StringAssert.Contains("Clean sweep", lines);
            Assert.AreEqual(Mathf.RoundToInt(normal * 2f), SoloRules.Score(sweep, 480, 480, 1080, SoloDifficulty.Nightmare, out _));
            var partial = new MatchResultSummary { role = PlayerRole.Hunter, reason = MatchWinReason.SurvivorsOutlastedTimer, alive = true, guests = 3, guestsSigned = 1 };
            Assert.AreEqual(1000, SoloRules.Score(partial, 1080, 1080, 1080, SoloDifficulty.Normal, out _));
            Assert.AreEqual("Hype Man", SoloRules.Rank(PlayerRole.Hunter, normal));
            Assert.AreEqual("Party Pooper", SoloRules.Rank(PlayerRole.Hunter, 0));
        }

        [Test]
        public void GuestScoreRewardsSurvivingLeakingStunningAndEscaping()
        {
            var escaped = new MatchResultSummary { role = PlayerRole.Survivor, reason = MatchWinReason.SurvivorsEscaped, alive = false, escaped = true, leaks = 2, stuns = 1, guests = 4 };
            Assert.AreEqual(600 + 2500 + 1200 + 300 + 1000, SoloRules.Score(escaped, 600, 600, 1080, SoloDifficulty.Normal, out _));
            var signed = new MatchResultSummary { role = PlayerRole.Survivor, reason = MatchWinReason.HunterEliminatedAll, alive = false, guests = 4 };
            Assert.AreEqual(Mathf.RoundToInt(180 * .75f), SoloRules.Score(signed, 800, 180, 1080, SoloDifficulty.Easy, out _));
            Assert.AreEqual("Signed Away", SoloRules.Rank(PlayerRole.Survivor, 135));
            Assert.AreEqual("Star Witness", SoloRules.Rank(PlayerRole.Survivor, 9000));
        }

        [Test]
        public void PersonalBestsAreKeptPerRoleAndDifficulty()
        {
            string key = SoloRules.BestKey(PlayerRole.Survivor, SoloDifficulty.Hard);
            bool had = PlayerPrefs.HasKey(key); int old = PlayerPrefs.GetInt(key);
            try
            {
                PlayerPrefs.DeleteKey(key);
                SoloMatch.Begin(SoloRole.Survivor, SoloDifficulty.Hard, 2);
                var won = new MatchResultSummary { role = PlayerRole.Survivor, reason = MatchWinReason.SurvivorsOutlastedTimer, alive = true, guests = 2 };
                var first = SoloMatch.RecordResult(won, 540, 540, 540);
                Assert.IsTrue(first.valid && first.newBest && first.won);
                Assert.AreEqual(first.score, SoloMatch.Best(PlayerRole.Survivor, SoloDifficulty.Hard));
                Assert.AreNotEqual(key, SoloRules.BestKey(PlayerRole.Hunter, SoloDifficulty.Hard), "Hunter bests are separate");
                var lost = new MatchResultSummary { role = PlayerRole.Survivor, reason = MatchWinReason.HunterEliminatedAll, alive = false, guests = 2 };
                var second = SoloMatch.RecordResult(lost, 100, 60, 540);
                Assert.IsFalse(second.newBest || second.won);
                Assert.AreEqual(first.score, second.best);
                Assert.AreEqual(first.score, SoloMatch.Best(PlayerRole.Survivor, SoloDifficulty.Hard));
            }
            finally { if (had) PlayerPrefs.SetInt(key, old); else PlayerPrefs.DeleteKey(key); }
        }

        [Test]
        public void SoloLifecycleResetsTimeAndPauseResumesAtNormalSpeed()
        {
            Time.timeScale = 8f;
            SoloMatch.Begin(SoloRole.Survivor, SoloDifficulty.Normal, 2);
            Assert.AreEqual(1f, Time.timeScale, "a new playable session clears an earlier editor benchmark rate");
            SoloMatch.SetPaused(true); Assert.AreEqual(0f, Time.timeScale);
            SoloMatch.SetPaused(false); Assert.AreEqual(1f, Time.timeScale);
            Time.timeScale = 8f;
            SoloMatch.End();
            Assert.AreEqual(1f, Time.timeScale, "ending a session restores normal time even when it is already unpaused");
        }

        [Test]
        public void OnlySoloMatchesCanPauseTime()
        {
            SoloMatch.SetPaused(true);
            Assert.AreEqual(1f, Time.timeScale, "A multiplayer match never stops for one player's menu");
            SoloMatch.Begin(SoloRole.Hunter, SoloDifficulty.Normal, 1);
            SoloMatch.SetPaused(true);
            Assert.IsTrue(SoloMatch.Paused); Assert.AreEqual(0f, Time.timeScale); Assert.IsTrue(AudioListener.pause);
            SoloMatch.End();
            Assert.IsFalse(SoloMatch.Paused); Assert.AreEqual(1f, Time.timeScale); Assert.IsFalse(AudioListener.pause);
        }
    }

    public sealed partial class ControllerMenuPlayTests
    {
        // A whole solo match on this PC: loopback only, no voice, a bot Diddy for a guest player, a real pause, a score.
        [UnityTest, Timeout(300000)]
        public IEnumerator SoloMatchPlaysOfflineAgainstAnAiHunter()
        {
            string bestKey = SoloRules.BestKey(PlayerRole.Survivor, SoloDifficulty.Hard);
            bool hadBest = PlayerPrefs.HasKey(bestKey); int oldBest = PlayerPrefs.GetInt(bestKey);
            PlayerProgress.UseStore(MemoryProgressStore.WithEveryCharacter());   // about picking, not unlocking
            int savedCharacter = SurvivorCharacters.Preferred;
            try
            {
                Assert.AreEqual("Nav_PLAY SOLO", UnityEngine.EventSystems.EventSystem.current.currentSelectedGameObject.name, "PLAY SOLO is the first thing on the menu");
                GameObject.Find("Nav_PLAY SOLO").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
                Assert.IsNotNull(GameObject.Find("StartSoloBtn"), "The solo page offers a start button");
                Assert.IsNotNull(GameObject.Find("SoloDifficultyBtn"));
                // CHARACTER opens the dedicated preview; only locking in saves the player's Ice Spice pick.
                SurvivorCharacters.Preferred = 2;
                GameObject.Find("SoloCharacterBtn").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
                SurvivorSelectionUI.Instance.Preview(3);
                Assert.AreEqual(2, SurvivorCharacters.Preferred);
                SurvivorSelectionUI.Instance.Confirm();
                yield return Until(() => !SurvivorSelectionUI.IsOpen, "Character confirmation did not finish");
                Assert.AreEqual(3, SurvivorCharacters.Preferred);
                float settle = Time.realtimeSinceStartup + .4f;
                while (Time.realtimeSinceStartup < settle) yield return null;
                CaptureMenu("solo_page", "MainMenuCanvas");

                SceneManager.sceneLoaded += PrepareSceneIdsForEditor;
                var start = SessionController.Instance.StartSoloAsync("NetworkTest", SoloRole.Survivor, SoloDifficulty.Hard, 3, 18792);
                yield return Until(() => start.IsCompleted, "Solo host did not start");
                Assert.IsTrue(start.Result.success, start.Result.errorMessage);
                Assert.IsTrue(SoloMatch.Active);
                Assert.AreEqual("127.0.0.1", NetworkManager.Singleton.GetComponent<UnityTransport>().ConnectionData.ServerListenAddress, "Solo listens on loopback only");
                yield return Until(() => MatchStateNetwork.Instance && MatchStateNetwork.Instance.IsSpawned && NetworkPlayerCharacter.LocalPlayer, "Solo scene did not load");
                var match = MatchStateNetwork.Instance;
                yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Solo match did not start on its own", 60);
                Assert.IsTrue(match.VoiceChannelId.Value.IsEmpty, "Solo matches never open a voice channel");

                var everyone = Object.FindObjectsByType<NetworkPlayerCharacter>().Where(c => c.IsSpawned).ToArray();
                var local = NetworkPlayerCharacter.LocalPlayer;
                Assert.AreEqual(4, everyone.Length, "the player plus three bots");
                Assert.AreEqual(PlayerRole.Survivor, local.Role.Value);
                var hunter = everyone.Single(c => c.Role.Value == PlayerRole.Hunter);
                Assert.IsTrue(hunter.IsBot.Value, "a bot plays Diddy when the player is a guest");
                Assert.AreEqual(SoloRules.HunterBotName, hunter.PlayerNameNet.Value.ToString());
                Assert.AreEqual(3, everyone.Count(c => c.Role.Value == PlayerRole.Survivor));
                Assert.AreEqual(3, local.SurvivorLook.Value, "the player plays the character they picked (Ice Spice)");
                CollectionAssert.AreEquivalent(new[] { "Malik (Retail)", "Malik (Shopper)" },
                    everyone.Where(c => c.IsBot.Value && c != hunter).Select(c => c.PlayerNameNet.Value.ToString()), "bot guests are the other characters");
                yield return Until(() => DiddyDares.Mine != DiddyDare.None, "the player was never dealt a dare", 5);
                Assert.IsTrue(DiddyDareRules.IsGuestDare(DiddyDares.Mine), $"a guest gets a guest dare, not {DiddyDares.Mine}");
                Assert.AreEqual(DiddyDares.Mine, match.DareOf(local));
                Assert.AreEqual(DiddyDare.None, match.DareOf(hunter), "bots get no dares");
                Assert.IsFalse(DiddyDares.Mine == DiddyDare.DoubleLeak || DiddyDares.Mine == DiddyDare.GateCrasher, "the test arena has no receipts");

                // The pause menu stops the match: no clock, no movement, no physics.
                PlayerMenuUI.Instance.OpenPause();
                Assert.AreEqual(0f, Time.timeScale);
                float clock = match.PhaseTimer.Value; Vector3 diddy = hunter.transform.position;
                float until = Time.realtimeSinceStartup + .6f;
                while (Time.realtimeSinceStartup < until) yield return null;
                Assert.AreEqual(clock, match.PhaseTimer.Value, "the round clock is frozen while paused");
                Assert.AreEqual(diddy, hunter.transform.position, "Diddy is frozen while paused");
                PlayerMenuUI.Instance.Close();
                Assert.AreEqual(1f, Time.timeScale);
                yield return Until(() => match.PhaseTimer.Value < clock, "the clock runs again after resuming", 10);

                // A hunch about the player is announced to them; a hunch about a bot guest is not.
                var heard = new System.Collections.Generic.List<string>();
                System.Action<AnnouncementKind, string> listen = (kind, text) => heard.Add(text);
                MatchStateNetwork.Announced += listen;
                try
                {
                    match.WarnOfHunchServer(everyone.First(c => c.IsBot.Value && c.Role.Value == PlayerRole.Survivor));
                    match.WarnOfHunchServer(local);
                    yield return Until(() => heard.Count > 0, "the hunch warning never arrived", 5);
                    yield return null;
                }
                finally { MatchStateNetwork.Announced -= listen; }
                Assert.AreEqual(1, heard.Count, string.Join(" | ", heard));
                StringAssert.Contains("HUNCH", heard[0]);

                // REPORT BUG (for playtests) closes the menu and saves a screenshot and the log, with the match in the header.
                PlayerMenuUI.Instance.OpenPause();
                Assert.IsNotNull(GameObject.Find("ReportBugButton"), "the pause menu offers a bug report");
                string reportBefore = PlaytestReports.LastSaved;
                UnityEngine.TestTools.LogAssert.Expect(LogType.Error, "[BugReportTest] an error the report should count");
                Debug.LogError("[BugReportTest] an error the report should count");
                GameObject.Find("ReportBugButton").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
                Assert.IsFalse(PlayerMenuUI.IsOpen, "the menu closes so the screenshot shows the game");
                yield return Until(() => PlaytestReports.LastSaved != reportBefore && !PlaytestReports.Saving, "the bug report was never saved", 10);
                string reportFolder = PlaytestReports.LastSaved;
                try
                {
                    Assert.IsTrue(System.IO.File.Exists(System.IO.Path.Combine(reportFolder, "screenshot.jpg")), "screenshot");
                    string report = System.IO.File.ReadAllText(System.IO.Path.Combine(reportFolder, "report.txt"));
                    StringAssert.Contains("Build:", report);
                    StringAssert.Contains("Match: Playing", report);
                    StringAssert.Contains("solo", report);
                    StringAssert.Contains("ERROR  [BugReportTest] an error the report should count", report);
                }
                finally { if (reportFolder != null && reportFolder.Contains("BugReports")) System.IO.Directory.Delete(reportFolder, true); }

                // RESTART MATCH throws the match away unscored and starts over with the same setup.
                PlayerMenuUI.Instance.OpenPause();
                Assert.IsNotNull(GameObject.Find("RestartSoloButton"), "the solo pause menu offers a restart");
                GameObject.Find("RestartSoloButton").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
                Assert.IsFalse(PlayerMenuUI.IsOpen); Assert.AreEqual(1f, Time.timeScale);
                Assert.AreEqual(MatchPhase.Countdown, match.Phase.Value);
                Assert.IsFalse(SoloMatch.LastResult.valid, "a restarted match is not scored");
                yield return Until(() => match.Phase.Value == MatchPhase.Playing, "the restarted match did not begin", 60);
                Assert.AreEqual(PlayerRole.Survivor, local.Role.Value);

                // Signing/elimination and escape both spectate at real speed, including after pause/resume and cycling.
                var hunterBrain = hunter.GetComponent<HunterBotController>();
                bool hunterWasEnabled = hunterBrain.enabled;
                hunterBrain.enabled = false; hunter.GetComponent<BotPathFollower>().Stop();
                try
                {
                    local.HasEscaped.Value = false;
                    local.IsAlive.Value = false;
                    yield return AssertSpectatorNormalSpeed(local, match, "eliminated");
                    var firstWatched = local.SpectatorTarget();
                    typeof(NetworkPlayerCharacter).GetField("_spectateAdvance", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(local, true);
                    var nextWatched = local.SpectatorTarget();
                    Assert.AreNotEqual(firstWatched.NetworkObjectId, nextWatched.NetworkObjectId, "the spectator can still cycle to another living player");
                    yield return null;
                    Assert.AreEqual(1f, Time.timeScale, "cycling the spectator camera never accelerates bots");
                    PlayerMenuUI.Instance.OpenPause(); Assert.AreEqual(0f, Time.timeScale);
                    PlayerMenuUI.Instance.Close(); Assert.AreEqual(1f, Time.timeScale);
                    local.HasEscaped.Value = true;
                    yield return AssertSpectatorNormalSpeed(local, match, "escaped");
                    local.IsAlive.Value = true;
                    local.HasEscaped.Value = false;
                    yield return null;
                    Assert.AreEqual(1f, Time.timeScale, "returning to play stays at normal speed");
                }
                finally { hunterBrain.enabled = hunterWasEnabled; }

                // Results carry a solo score and a personal best.
                match.EndMatchWithResultsServer(MatchWinReason.SurvivorsOutlastedTimer);
                yield return null;
                var result = SoloMatch.LastResult;
                Assert.IsTrue(result.valid && result.won, "a finished solo match is scored");
                Assert.GreaterOrEqual(result.score, Mathf.RoundToInt((1500 + 1000) * 1.5f));
                Assert.AreEqual(result.score, SoloMatch.Best(PlayerRole.Survivor, SoloDifficulty.Hard));
                Debug.Log($"[Solo] score {result.score} rank {result.rank}\n{result.breakdown}");
                settle = Time.realtimeSinceStartup + .4f;
                while (Time.realtimeSinceStartup < settle) yield return null;
                Assert.AreEqual("PLAY AGAIN", GameObject.Find("RematchButton").GetComponentInChildren<UnityEngine.UI.Text>().text);
                CaptureMenu("solo_results", "GameplayHudCanvas");

                // Switching to hunter for the rematch: the player hunts, every bot is a named guest.
                SoloMatch.Begin(SoloRole.Hunter, SoloDifficulty.Easy, 3);
                match.RequestRematchServerRpc();
                yield return Until(() => match.Phase.Value == MatchPhase.Playing, "Solo rematch did not start", 60);
                Assert.AreEqual(PlayerRole.Hunter, local.Role.Value);
                foreach (var bot in everyone.Where(c => c.IsBot.Value))
                {
                    Assert.AreEqual(PlayerRole.Survivor, bot.Role.Value);
                    Assert.AreEqual(SurvivorCharacters.Name(bot.SurvivorLook.Value), bot.PlayerNameNet.Value.ToString(), "a bot goes by the character it plays");
                }
                CollectionAssert.AllItemsAreUnique(everyone.Where(c => c.IsBot.Value).Select(c => c.PlayerNameNet.Value.ToString()));
            }
            finally
            {
                PlayerProgress.UseStore(null);
                if (hadBest) PlayerPrefs.SetInt(bestKey, oldBest); else PlayerPrefs.DeleteKey(bestKey);
                SurvivorCharacters.Preferred = savedCharacter;
                SoloMatch.End();
            }
        }

        private static IEnumerator AssertSpectatorNormalSpeed(NetworkPlayerCharacter local, MatchStateNetwork match, string state)
        {
            // Span multiple frames and compare both game time and the production match clock against wall time.
            float wallStart = Time.realtimeSinceStartup, gameStart = Time.time, timerStart = match.PhaseTimer.Value;
            while (Time.realtimeSinceStartup - wallStart < .65f)
            {
                yield return null;
                Assert.AreEqual(1f, Time.timeScale, state + " spectating accelerated the live simulation");
            }
            float wallElapsed = Time.realtimeSinceStartup - wallStart;
            Assert.That((Time.time - gameStart) / wallElapsed, Is.InRange(.8f, 1.2f), state + " game-time rate");
            Assert.That((timerStart - match.PhaseTimer.Value) / wallElapsed, Is.InRange(.6f, 1.4f), state + " match-clock rate");
            Assert.IsFalse(local.IsAlive.Value);
            Assert.IsNotNull(local.SpectatorTarget(), state + " spectator camera should still follow a living player");
        }
    }
}
#endif
