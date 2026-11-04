#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using ProjectHollywood.UI;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor.Tests
{
    public sealed partial class ControllerMenuPlayTests
    {
        private static Text FindMenuText(string contains)
        {
            foreach (var text in GameObject.Find("PlayerMenuPanel").GetComponentsInChildren<Text>())
                if (text.text != null && text.text.Contains(contains)) return text;
            return null;
        }

        // The hangout's NBA scores: the SCORES page lists the games and lets you pick a team, the switch turns the one-line chip
        // on, and the chip on the hangout screen follows the favourite's game and goes away when switched off. No network: the
        // scoreboard is handed a made-up evening (NbaScoreboard.LoadForTests).
        [UnityTest, Timeout(300000)]
        public IEnumerator HangoutNbaScoresPageAndChipWork()
        {
            PlayerPrefs.DeleteKey("ph.hangout.nba.team"); PlayerPrefs.DeleteKey("ph.hangout.nba.chip");
            yield return StartHangoutForTest(18851);
            var floor = SocialFloor();
            NbaScoreboard.Offline = true;
            try
            {
                var board = NbaScoreboard.Ensure();
                var now = DateTime.UtcNow;
                board.LoadForTests(new List<NbaGame>
                {
                    new NbaGame { id = "1", home = "DET", away = "PHI", homeName = "Pistons", awayName = "76ers", homeScore = 54, awayScore = 51, state = NbaGameState.Live, detail = "Q2 5:12", startUtc = now.AddHours(-1) },
                    new NbaGame { id = "2", home = "LAC", away = "MIA", homeScore = 0, awayScore = 0, state = NbaGameState.Pre, startUtc = now.AddHours(2) },
                    new NbaGame { id = "3", home = "BOS", away = "MIL", homeScore = 99, awayScore = 90, state = NbaGameState.Final, detail = "FINAL", startUtc = now.AddHours(-4) },
                });
                Assert.AreEqual("DET", NbaScoreboard.Favorite, "the Pistons until you pick another");
                Assert.IsFalse(NbaScoreboard.ChipOn, "off until the player turns it on");

                PlayerMenuUI.Instance.OpenPause();
                GameObject.Find("HangoutButton").GetComponent<Button>().onClick.Invoke();
                GameObject.Find("HangoutGamesButton").GetComponent<Button>().onClick.Invoke();
                GameObject.Find("HangoutScoresButton").GetComponent<Button>().onClick.Invoke();
                yield return WaitGame(.4f);
                Assert.IsTrue(PlayerMenuUI.ScoresPageOpen);
                CheckHangoutMenuText();
                Assert.IsNotNull(FindMenuText("PHI 51   DET 54"), "your team's game is the big line");
                Assert.IsNotNull(FindMenuText("LIVE · Q2 5:12"));
                Assert.IsNotNull(FindMenuText("DET · PISTONS"));
                Assert.IsNotNull(FindMenuText("MIA  @  LAC"), "the other games are listed");
                Assert.IsNotNull(FindMenuText("MIL 90  @  BOS 99"));
                if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                    CaptureMenu("hangout_nba_scores" + (PhoneHudLayout.Compact ? "_phone" : ""));

                // A different team: the Warriors have no game tonight.
                GameObject.Find("NbaTeamNext").GetComponent<Button>().onClick.Invoke();
                yield return WaitGame(.3f);
                Assert.AreEqual("GS", NbaScoreboard.Favorite);
                Assert.IsNotNull(FindMenuText("NO WARRIORS GAME TODAY"));
                GameObject.Find("NbaTeamPrev").GetComponent<Button>().onClick.Invoke();
                yield return WaitGame(.3f);
                Assert.AreEqual("DET", NbaScoreboard.Favorite);

                // The switch turns the chip on; leaving the menu shows it on the hangout screen.
                Assert.IsNotNull(FindMenuText("SCORE ON SCREEN: OFF"));
                GameObject.Find("NbaChipButton").GetComponent<Button>().onClick.Invoke();
                yield return WaitGame(.3f);
                Assert.IsTrue(NbaScoreboard.ChipOn);
                Assert.IsNotNull(FindMenuText("SCORE ON SCREEN: ON"));
                PlayerMenuUI.Instance.Close();
                yield return Until(() => { var chip = GameObject.Find("NBA score chip"); return chip != null && chip.GetComponent<Text>().text.StartsWith("LIVE · DET 54  PHI 51"); },
                    "the score chip never showed the live game", 6);
                Assert.AreEqual("LIVE · DET 54  PHI 51 · Q2 5:12", GameObject.Find("NBA score chip").GetComponent<Text>().text);

                // The Pistons go down: the chip turns red.
                var game = NbaScoreRules.Pick(board.Games, "DET");
                game.homeScore = 60; game.awayScore = 66;
                yield return Until(() => GameObject.Find("NBA score chip").GetComponent<Text>().text.Contains("DET 60  PHI 66"), "the chip didn't follow the score", 6);
                Assert.Greater(GameObject.Find("NBA score chip").GetComponent<Text>().color.r, GameObject.Find("NBA score chip").GetComponent<Text>().color.g, "behind is red");

                NbaScoreboard.ChipOn = false;
                yield return Until(() => GameObject.Find("NBA score chip").GetComponent<Text>().text.Length == 0, "the chip stayed up after being switched off", 6);
            }
            finally
            {
                NbaScoreboard.Offline = false;
                PlayerPrefs.DeleteKey("ph.hangout.nba.team"); PlayerPrefs.DeleteKey("ph.hangout.nba.chip");
                if (PlayerMenuUI.IsOpen) PlayerMenuUI.Instance.Close();
                Object.Destroy(floor);
            }
        }
    }
}
#endif
