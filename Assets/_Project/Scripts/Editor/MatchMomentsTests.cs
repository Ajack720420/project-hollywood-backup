#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using ProjectHollywood.UI;
using UnityEngine;
using UnityEngine.TestTools;

namespace ProjectHollywood.Editor.Tests
{
    public sealed class MatchMomentsRulesTests
    {
        [Test]
        public void TheVerdictIsFromYourSide()
        {
            Assert.AreEqual(true, MatchMomentsHud.Won(MatchWinReason.PartyNeverEnds, PlayerRole.Hunter, false));
            Assert.AreEqual(false, MatchMomentsHud.Won(MatchWinReason.PartyNeverEnds, PlayerRole.Survivor, false));
            Assert.AreEqual(true, MatchMomentsHud.Won(MatchWinReason.PartyNeverEnds, PlayerRole.Survivor, true), "the traitor wins with Diddy");
            Assert.AreEqual(true, MatchMomentsHud.Won(MatchWinReason.SurvivorsEscaped, PlayerRole.Survivor, false));
            Assert.AreEqual(false, MatchMomentsHud.Won(MatchWinReason.SurvivorsEscaped, PlayerRole.Survivor, true));
            Assert.AreEqual(false, MatchMomentsHud.Won(MatchWinReason.HunterEliminatedAll, PlayerRole.Survivor, false));
            Assert.IsNull(MatchMomentsHud.Won(MatchWinReason.SurvivorsEscaped, PlayerRole.Spectator, false));
            Assert.IsNull(MatchMomentsHud.Won(MatchWinReason.None, PlayerRole.Hunter, false));
        }

        [Test]
        public void TheGuideCoversEachSideAndEveryPartyEvent()
        {
            StringAssert.Contains("AS DIDDY", PlayerMenuUI.RoleGuide(true, false));
            StringAssert.Contains("AS A GUEST", PlayerMenuUI.RoleGuide(false, false));
            StringAssert.Contains("TRAITOR", PlayerMenuUI.RoleGuide(false, true).ToUpperInvariant());
            string events = PlayerMenuUI.EventsGuide();
            foreach (var e in ProjectHollywood.Gameplay.PartyEventRules.All)
                StringAssert.Contains(ProjectHollywood.Gameplay.PartyEventRules.Title(e), events);
        }
    }

    // The match's beats in a hosted Detroit match: the round call-out, the final round's one-minute and thirty-second
    // warnings, the last ten seconds counted down big, the fun awards and the local player's verdict.
    public sealed partial class ControllerMenuPlayTests
    {
        [UnityTest, Timeout(900000)]
        public IEnumerator RoundCallsFinalCountdownAwardsAndVerdict()
        {
            yield return StartExpandedMatch(7917);
            var match = MatchStateNetwork.Instance;
            var diddy = NetworkPlayerCharacter.LocalPlayer; var guest = BotSurvivor();
            diddy.GetComponent<HunterBotController>().enabled = false;
            var moments = Object.FindFirstObjectByType<MatchMomentsHud>();
            Assert.IsNotNull(moments, "the match moments HUD is up");

            var said = new List<string>();
            System.Action<AnnouncementKind, string> heard = (kind, text) => { if (kind == AnnouncementKind.Clock) said.Add(text); };
            MatchStateNetwork.Announced += heard;
            try
            {
                match.RequestAdvanceRoundOrEndServerRpc();
                yield return Within(() => said.Any(s => s.Contains("ROUND 2")), 2f);
                Assert.IsTrue(said.Any(s => s.Contains("ROUND 2")), "round two is called out");

                match.RequestAdvanceRoundOrEndServerRpc();
                yield return Within(() => said.Any(s => s.Contains("FINAL ROUND")), 2f);
                Assert.AreEqual(RoundStage.Round3, match.CurrentRound.Value);

                match.PhaseTimer.Value = 60.5f;
                yield return Within(() => said.Any(s => s.Contains("ONE MINUTE")), 2f);
                Assert.IsTrue(said.Any(s => s.Contains("ONE MINUTE")), "the one-minute warning");
                match.PhaseTimer.Value = 30.5f;
                yield return Within(() => said.Any(s => s.Contains("THIRTY")), 2f);
                Assert.IsTrue(said.Any(s => s.Contains("THIRTY")), "the thirty-second warning");

                match.PhaseTimer.Value = 9.6f;
                yield return Within(() => moments.BigText == "10" || moments.BigText == "9", 2f);
                Assert.That(moments.BigText, Is.EqualTo("10").Or.EqualTo("9"), "the last seconds count down big");
            }
            finally { MatchStateNetwork.Announced -= heard; }

            // The pause menu's HOW TO PLAY page, written for Diddy.
            var menu = Object.FindFirstObjectByType<PlayerMenuUI>();
            Assert.IsNotNull(menu, "the pause menu exists");
            menu.OpenPause(); yield return null;
            GameObject.Find("HowToPlayButton").GetComponent<UnityEngine.UI.Button>().onClick.Invoke(); yield return null;
            Assert.IsNotNull(GameObject.Find("HowToPlayBackButton"), "the how-to-play page opened");
            Assert.IsTrue(Object.FindObjectsByType<UnityEngine.UI.Text>(FindObjectsSortMode.None).Any(t => t.text.StartsWith("<b>AS DIDDY")), "Diddy gets Diddy's guide");
            CaptureMenu("how_to_play");
            // It stays above the buttons, however long the guide (the type steps down to fit).
            UnityEngine.Canvas.ForceUpdateCanvases();
            var guide = Object.FindObjectsByType<UnityEngine.UI.Text>(FindObjectsSortMode.None).First(t => t.text.StartsWith("<b>AS DIDDY"));
            Assert.IsTrue(guide.resizeTextForBestFit, "the guide fits its column");
            GameObject.Find("HowToPlayControlsButton").GetComponent<UnityEngine.UI.Button>().onClick.Invoke(); yield return null;
            CaptureMenu("controls_in_match_diddy");
            menu.Close(); yield return null;

            // Awards: a couple of close calls make the highlights; Diddy's side won, so his screen says so.
            match.NoteCloseCallServer(guest); match.NoteCloseCallServer(guest);
            match.EndMatchWithResultsServer(MatchWinReason.PartyNeverEnds);
            yield return Within(() => moments.Verdict == "VICTORY", 2f);
            string highlights = match.MatchHighlights.Value.ToString();
            Debug.Log("[Moments] highlights: " + highlights);
            StringAssert.Contains("CLOSE CALLS: " + guest.PlayerNameNet.Value.ToString(), highlights);
            Assert.AreEqual("VICTORY", moments.Verdict, "Diddy won");
            CaptureMenu("results_verdict", "Match moments canvas");
        }
    }
}
#endif
