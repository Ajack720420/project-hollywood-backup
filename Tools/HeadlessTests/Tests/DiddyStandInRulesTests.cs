using NUnit.Framework;
using ProjectHollywood.Networking;

namespace ProjectHollywood.HeadlessTests
{
    /// <summary>The AI taking over for a departed Diddy, and what closing the game says to the other side.</summary>
    public class DiddyStandInRulesTests
    {
        [Test]
        public void TheAiTakesOverOnlyForTheLivingHunterOfARealMatchInPlay()
        {
            Assert.IsTrue(DiddyStandInRules.TakesOver(MatchPhase.Playing, false, false, PlayerRole.Hunter, true, false));
            Assert.IsFalse(DiddyStandInRules.TakesOver(MatchPhase.Playing, false, false, PlayerRole.Survivor, true, false), "a guest keeps the old hold");
            Assert.IsFalse(DiddyStandInRules.TakesOver(MatchPhase.Results, false, false, PlayerRole.Hunter, true, false), "the match is over");
            Assert.IsFalse(DiddyStandInRules.TakesOver(MatchPhase.Countdown, false, false, PlayerRole.Hunter, true, false));
            Assert.IsFalse(DiddyStandInRules.TakesOver(MatchPhase.Playing, true, false, PlayerRole.Hunter, true, false), "a hangout has no Diddy");
            Assert.IsFalse(DiddyStandInRules.TakesOver(MatchPhase.Playing, false, true, PlayerRole.Hunter, true, false), "solo has no one to leave");
            Assert.IsFalse(DiddyStandInRules.TakesOver(MatchPhase.Playing, false, false, PlayerRole.Hunter, true, true), "a leaving host ends the session");
            Assert.IsFalse(DiddyStandInRules.TakesOver(MatchPhase.Playing, false, false, PlayerRole.Hunter, false, false));
        }

        [Test]
        public void AHeldStandInSharesOneSeatWithItsReservation()
        {
            Assert.AreEqual(2, DiddyStandInRules.CountedBots(3, 0, 1));
            Assert.AreEqual(1, DiddyStandInRules.CountedBots(3, 1, 1));
            Assert.AreEqual(0, DiddyStandInRules.CountedBots(1, 1, 1), "never below zero");
            // Two guests, two guest bots, a stand-in and the dropped Diddy's reservation: a fifth player still fits.
            Assert.GreaterOrEqual(NetBotSlotRules.ReplacementsForJoin(5, 2, DiddyStandInRules.CountedBots(3, 0, 1), 1, false), 0);
        }

        [Test]
        public void TheNoticesSayWhetherTheyMayComeBack()
        {
            StringAssert.Contains("UNTIL THEY'RE BACK", DiddyStandInRules.TakeoverNotice("Sam", true));
            StringAssert.StartsWith("SAM LEFT", DiddyStandInRules.TakeoverNotice(" Sam ", false));
            StringAssert.StartsWith("DIDDY ", DiddyStandInRules.TakeoverNotice(null, false));
            StringAssert.StartsWith("SAM IS BACK", DiddyStandInRules.ReturnNotice("Sam"));
        }

        [Test]
        public void QuittingSaysGoodbyeOnlyWhenSomeoneIsThereToHear()
        {
            Assert.IsFalse(NetDisconnectRules.SaysGoodbyeOnQuit(false, false, false, 0, false), "not online");
            Assert.IsFalse(NetDisconnectRules.SaysGoodbyeOnQuit(true, true, true, 0, false), "solo");
            Assert.IsFalse(NetDisconnectRules.SaysGoodbyeOnQuit(true, false, true, 0, false), "a LAN host nobody joined");
            Assert.IsTrue(NetDisconnectRules.SaysGoodbyeOnQuit(true, false, true, 2, false), "a host with guests");
            Assert.IsTrue(NetDisconnectRules.SaysGoodbyeOnQuit(true, false, true, 0, true), "an internet host closes its lobby");
            Assert.IsTrue(NetDisconnectRules.SaysGoodbyeOnQuit(true, false, false, 0, false), "a guest");
            Assert.IsTrue(NetDisconnectRules.IsHostEndedReason(NetDisconnectRules.HostEndedReason));
            Assert.Less(NetDisconnectRules.QuitConfirmSeconds, NetDisconnectRules.QuitGoodbyeSeconds);
            Assert.Less(NetDisconnectRules.QuitGoodbyeSeconds, NetDisconnectRules.QuitGoodbyeGiveUpSeconds);
        }

        [Test]
        public void GuestsNeverReadNetcodesTransportReport()
        {
            const string report = "[Disconnect Event][Client-1][TransportClientId-1][ProtocolTimeout] Connection closed due to timed out.";
            Assert.IsTrue(NetDisconnectRules.IsEngineDiagnostic(report));
            Assert.AreEqual(NetDisconnectRules.LostConnectionNotice, NetDisconnectRules.PlayerFacingDisconnect(report));
            Assert.AreEqual(NetDisconnectRules.LostConnectionNotice, NetDisconnectRules.PlayerFacingDisconnect(""));
            Assert.AreEqual("Disconnected: " + NetDisconnectRules.HostEndedReason, NetDisconnectRules.PlayerFacingDisconnect(NetDisconnectRules.HostEndedReason));
            // A dropped link still reconnects: the report holds none of the final-refusal words.
            Assert.AreEqual(GuestDisconnectOutcome.StartReconnect, NetDisconnectRules.Classify(report, false, false, true, true, false));
        }

        [Test]
        public void AMissingLobbyEndsTheReconnect()
        {
            Assert.IsTrue(NetDisconnectRules.SessionGone("Internet reconnection failed: lobby not found"));
            Assert.IsTrue(NetDisconnectRules.SessionGone("Session does not exist"));
            Assert.IsFalse(NetDisconnectRules.SessionGone("Internet reconnection failed: Cannot resolve destination host"));
            Assert.IsFalse(NetDisconnectRules.SessionGone(null));
        }

        [Test]
        public void AStandInStartsFromASeparateCopyOfTheState()
        {
            var state = new RecoverablePlayerState { name = "Sam", role = PlayerRole.Hunter, health = 80, previousClientId = 3 };
            var copy = state.Clone();
            copy.name = "P. Diddy (AI)"; copy.health = 10;
            Assert.AreEqual("Sam", state.name);
            Assert.AreEqual(80, state.health);
            Assert.AreEqual(3UL, copy.previousClientId);
        }
    }
}

namespace ProjectHollywood.HeadlessTests
{
    /// <summary>A controller's mic under push-to-talk: a switch that starts off, never an always-open mic.</summary>
    public class ControllerMicRulesTests
    {
        [Test]
        public void AControllerNeverTalksUntilItsMicIsSwitchedOn()
        {
            Assert.IsFalse(ProjectHollywood.Networking.VoiceInputRules.PushToTalkHeld(usingController: true, padMicOpen: false, touchTalkOn: false, talkKeyHeld: false));
            Assert.IsTrue(ProjectHollywood.Networking.VoiceInputRules.PushToTalkHeld(true, padMicOpen: true, false, false));
            // A TALK latch left on before the pad took over is an open mic nobody can see: it doesn't count.
            Assert.IsFalse(ProjectHollywood.Networking.VoiceInputRules.PushToTalkHeld(true, false, touchTalkOn: true, false));
            Assert.IsTrue(ProjectHollywood.Networking.VoiceInputRules.PushToTalkHeld(true, false, false, talkKeyHeld: true), "the keyboard's key works beside a pad");
        }

        [Test]
        public void KeyboardAndTouchTalkAsBefore()
        {
            Assert.IsFalse(ProjectHollywood.Networking.VoiceInputRules.PushToTalkHeld(false, padMicOpen: true, false, false), "the pad's switch is the pad's");
            Assert.IsTrue(ProjectHollywood.Networking.VoiceInputRules.PushToTalkHeld(false, false, touchTalkOn: true, false));
            Assert.IsTrue(ProjectHollywood.Networking.VoiceInputRules.PushToTalkHeld(false, false, false, talkKeyHeld: true));
            Assert.IsFalse(ProjectHollywood.Networking.VoiceInputRules.PushToTalkHeld(false, false, false, false));
        }

        [Test]
        public void TheHintNamesWhatThisPlayerDoesToTalk()
        {
            Assert.AreEqual("Pause > MIC", ProjectHollywood.Networking.VoiceInputRules.TalkHint(usingController: true, touch: true));
            Assert.AreEqual("Tap TALK", ProjectHollywood.Networking.VoiceInputRules.TalkHint(false, true));
            Assert.AreEqual("Hold N", ProjectHollywood.Networking.VoiceInputRules.TalkHint(false, false));
        }
    }
}
