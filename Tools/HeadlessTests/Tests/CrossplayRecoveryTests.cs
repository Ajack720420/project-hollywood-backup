using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using NUnit.Framework;
using ProjectHollywood.Networking;
using UnityEngine;

namespace ProjectHollywood.Headless.Tests
{
    /// <summary>
    /// Crossplay between PC, Android and iOS, and getting back into a match or its rematch after a dropped connection or a
    /// phone that put the game in the background. Uses the game's own rules and constants: the join ticket and admission
    /// gate, RecoveryLedger, NetDisconnectRules, SessionController.AllowsFreshPlayers (mirrored, drift-guarded), and the
    /// transport's disconnect timeout read from the Bootstrap scene. NGO, Relay and real sockets can't run here: the
    /// timelines model when each side notices and retries, and a device pass (CROSSPLAY_TEST_PLAN.md) still has to confirm them.
    /// </summary>
    public sealed class CrossplayRecoveryTests
    {
        private static string Root([CallerFilePath] string here = "") =>
            Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here), "..", "..", ".."));

        /// <summary>UnityTransport's disconnect timeout in the shipped Bootstrap scene (a silent peer is dropped after this).</summary>
        private static double DisconnectTimeoutSeconds()
        {
            string scene = File.ReadAllText(Path.Combine(Root(), "Assets/_Project/Scenes/Bootstrap.unity"));
            var match = Regex.Match(scene, @"m_DisconnectTimeoutMS: (\d+)");
            Assert.IsTrue(match.Success, "Bootstrap.unity has a UnityTransport disconnect timeout");
            return int.Parse(match.Groups[1].Value) / 1000.0;
        }

        // ================================================================== who can join whom

        private static JoinTicket TicketFrom(bool phone, string name)
        {
            bool was = Application.isMobilePlatform;
            try
            {
                Application.isMobilePlatform = phone;   // Android and iOS both report a mobile platform
                return JoinTicket.Create(name, PlayerRole.None);
            }
            finally { Application.isMobilePlatform = was; }
        }

        [TestCase(false, "PC host"), TestCase(true, "Android host"), TestCase(true, "iOS host")]
        public void EveryPlatformAdmitsEveryOtherFromTheSameBuild(bool hostPhone, string host)
        {
            foreach (var (guestPhone, guest) in new[] { (false, "PC"), (true, "Android"), (true, "iOS") })
            {
                var ticket = TicketFrom(guestPhone, guest);
                Assert.IsTrue(JoinTicket.TryDecode(ticket.Encode(), out var decoded, out string error), $"{guest} -> {host}: {error}");
                Assert.AreEqual(guestPhone ? PlayerPlatform.Phone : PlayerPlatform.Pc, (PlayerPlatform)decoded.platform);
                Assert.AreEqual(guest, decoded.name);
                Assert.AreEqual(ticket.peer, decoded.peer, "the reconnect identity survives the trip");
            }
        }

        [Test]
        public void TheRosterTagsPhonesTheSameOnAndroidAndIos()
        {
            Assert.AreEqual("PHONE", PlayerPlatforms.Tag(PlayerPlatform.Phone));
            Assert.AreEqual("PC", PlayerPlatforms.Tag(PlayerPlatform.Pc));
            Assert.AreEqual(PlayerPlatform.Unknown, PlayerPlatforms.Parse(7), "a future platform value is shown untagged, not refused");
            var ticket = TicketFrom(true, "Guest");
            ticket.platform = 7;
            Assert.IsTrue(JoinTicket.TryDecode(ticket.Encode(), out var decoded, out _));
            Assert.AreEqual((int)PlayerPlatform.Unknown, decoded.platform);
        }

        [Test]
        public void ADifferentBuildIsRefusedOnceWithAClearReason()
        {
            var ticket = TicketFrom(true, "Guest");
            ticket.build = "PH-OTHER-COMMIT";
            Assert.IsFalse(JoinTicket.TryDecode(ticket.Encode(), out _, out string reason));
            StringAssert.Contains("Different game build", reason);
            Assert.AreEqual(GuestDisconnectOutcome.Refused, Classify(reason), "no reconnect loop against a host on another build");
            Assert.IsTrue(NetDisconnectRules.LeavesInternetSession(GuestDisconnectOutcome.Refused), "and it frees its lobby slot");
        }

        private static GuestDisconnectOutcome Classify(string reason) =>
            NetDisconnectRules.Classify(reason, false, false, true, true, false);

        // ================================================================== holding a dropped guest's place

        [Test]
        public void ADroppedGuestsPlaceIsHeldDuringTheMatchAndItsResults()
        {
            Assert.IsTrue(NetDisconnectRules.HoldsPlaceForReturn(MatchPhase.Playing, false, false));
            Assert.IsTrue(NetDisconnectRules.HoldsPlaceForReturn(MatchPhase.RoundTransition, false, false));
            Assert.IsTrue(NetDisconnectRules.HoldsPlaceForReturn(MatchPhase.Results, false, false),
                "results: fresh joins are closed, so without a held place a dropped guest would miss the rematch");
            Assert.IsFalse(NetDisconnectRules.HoldsPlaceForReturn(MatchPhase.WaitingForPlayers, false, false), "the lobby takes them back anyway");
            Assert.IsFalse(NetDisconnectRules.HoldsPlaceForReturn(MatchPhase.Countdown, false, false));
            foreach (MatchPhase phase in Enum.GetValues(typeof(MatchPhase)))
            {
                Assert.IsFalse(NetDisconnectRules.HoldsPlaceForReturn(phase, true, false), "RETURN TO MAIN MENU is never held");
                Assert.IsFalse(NetDisconnectRules.HoldsPlaceForReturn(phase, false, true), "nor anyone when the host is closing");
            }
        }

        [Test]
        public void EveryPhaseEitherHoldsAPlaceOrTakesFreshJoins()
        {
            // Outside the hangout, a guest who drops can always get back in: either the host holds their place, or the
            // phase takes fresh joins. Before this pass, Results did neither.
            foreach (MatchPhase phase in Enum.GetValues(typeof(MatchPhase)))
                Assert.IsTrue(NetDisconnectRules.HoldsPlaceForReturn(phase, false, false) || SessionController.AllowsFreshPlayers(phase), phase.ToString());
        }

        [Test]
        public void TheHostRecordsResultsDropsAndTheReconnectWaitsComeFromTheRules()
        {
            string recovery = File.ReadAllText(Path.Combine(Root(), "Assets/_Project/Scripts/Networking/SessionController.Recovery.cs"));
            StringAssert.Contains("NetDisconnectRules.HoldsPlaceForReturn(match.Phase.Value, voluntary, _intentionalLeave)", recovery);
            StringAssert.Contains("NetDisconnectRules.ReconnectDelaySeconds(attempt++)", recovery);
            StringAssert.Contains("NetDisconnectRules.ReconnectAttemptSeconds", recovery);
            StringAssert.Contains("Time.realtimeSinceStartupAsDouble + RecoveryLedger.GraceSeconds", recovery, "the guest retries for the host's grace");
        }

        [Test]
        public void ReconnectWaitsBackOffAndCap()
        {
            CollectionAssert.AreEqual(new[] { 1f, 2f, 4f, 8f, 8f, 8f },
                Array.ConvertAll(new[] { 0, 1, 2, 3, 4, 9 }, NetDisconnectRules.ReconnectDelaySeconds));
        }

        // ================================================================== timelines

        private sealed class Host
        {
            public readonly RecoveryLedger Ledger = new RecoveryLedger();
            public MatchPhase Phase = MatchPhase.Results;
            public double AwayFrom = double.NaN, AwayUntil = double.NaN;   // the host phone's own time in the background
            public bool Reachable(double t) => double.IsNaN(AwayFrom) || t < AwayFrom || t >= AwayUntil;

            /// <summary>The host's approval of a returning guest: restore if held, else fresh-join rules.</summary>
            public string Admit(JoinTicket ticket, double t, out bool restored)
            {
                restored = false;
                if (Ledger.HasPeer(ticket.peer))
                {
                    if (!Ledger.CanClaim(ticket, t)) return NetDisconnectRules.CredentialsRejectedReason;
                    restored = Ledger.Claim(ticket, t) != null;
                    return null;
                }
                return SessionController.AllowsFreshPlayers(Phase) ? null : NetDisconnectRules.MatchStartedReason;
            }

            public void GuestDropped(JoinTicket ticket, double t)
            {
                if (NetDisconnectRules.HoldsPlaceForReturn(Phase, false, false))
                    Ledger.Capture(ticket, new RecoverablePlayerState { name = ticket.name }, t);
                Ledger.Expire(t);
            }
        }

        /// <summary>
        /// The guest's ReconnectRoutine from <paramref name="noticedAt"/>: wait, try, give each try up to
        /// ReconnectAttemptSeconds against an unreachable host, until RecoveryLedger.GraceSeconds have passed.
        /// Returns when and how it ended.
        /// </summary>
        private static (bool back, bool restored, double at, string refusal) Reconnect(Host host, JoinTicket ticket, double noticedAt)
        {
            double until = noticedAt + RecoveryLedger.GraceSeconds, t = noticedAt;
            for (int attempt = 0; t < until; attempt++)
            {
                t += NetDisconnectRules.ReconnectDelaySeconds(attempt);
                if (t >= until) break;
                host.Ledger.Expire(t);
                if (!host.Reachable(t)) { t += NetDisconnectRules.ReconnectAttemptSeconds; continue; }
                string refusal = host.Admit(ticket, t, out bool restored);
                if (refusal == null) return (true, restored, t, null);
                if (Classify(refusal) == GuestDisconnectOutcome.Refused) return (false, false, t, refusal);
            }
            return (false, false, t, "gave up");
        }

        private static (bool back, bool restored, string refusal) GuestBackgroundedOnResults(double seconds, Host host = null)
        {
            host ??= new Host();
            var ticket = TicketFrom(true, "Phone guest");
            double timeout = DisconnectTimeoutSeconds();
            if (seconds < timeout) return (true, false, null);   // back before anyone noticed: the connection never dropped
            host.GuestDropped(ticket, timeout);                    // the host times the silent phone out
            var result = Reconnect(host, ticket, seconds);         // the phone notices on resume and retries
            return (result.back, result.restored, result.refusal);
        }

        [TestCase(10), TestCase(29)]
        public void AShortTripToAnotherAppDoesNotDropTheGuest(double seconds)
            => Assert.IsTrue(GuestBackgroundedOnResults(seconds).back);

        [TestCase(31), TestCase(45), TestCase(60), TestCase(70)]
        public void APhoneGuestBackgroundedOnTheResultsGetsItsPlaceBack(double seconds)
        {
            var result = GuestBackgroundedOnResults(seconds);
            Assert.IsTrue(result.back && result.restored, $"{seconds} s away: {result.refusal}");
        }

        [Test]
        public void ThePlaceIsHeldForTheTimeoutPlusTheGrace()
        {
            double latest = DisconnectTimeoutSeconds() + RecoveryLedger.GraceSeconds - NetDisconnectRules.ReconnectDelaySeconds(0);
            Assert.IsTrue(GuestBackgroundedOnResults(latest - .5).restored);
            var late = GuestBackgroundedOnResults(latest + 5);
            Assert.IsFalse(late.back);
            Assert.AreEqual(NetDisconnectRules.MatchStartedReason, late.refusal, "told the match moved on, and stops retrying");
        }

        [Test]
        public void ARematchWhileAGuestIsAwayLetsThemJoinTheCountdownFresh()
        {
            var host = new Host();
            var ticket = TicketFrom(true, "Phone guest");
            host.GuestDropped(ticket, 30);
            Assert.AreEqual(1, host.Ledger.Count);
            host.Phase = MatchPhase.Countdown;   // PLAY REMATCH: TriggerRematchServer ends every reservation
            host.Ledger.Clear();
            Assert.IsNull(host.Admit(ticket, 40, out bool restored), "fresh join into the countdown");
            Assert.IsFalse(restored);
        }

        [Test]
        public void AGuestBackAfterTheRematchStartedIsToldOnceAndStops()
        {
            var host = new Host { Phase = MatchPhase.Playing };
            var ticket = TicketFrom(false, "PC guest");
            var result = Reconnect(host, ticket, 0);   // no reservation (it was ended by the rematch), match now live
            Assert.IsFalse(result.back);
            Assert.AreEqual(NetDisconnectRules.MatchStartedReason, result.refusal);
            Assert.AreEqual(NetDisconnectRules.ReconnectDelaySeconds(0), result.at, "first try, no retry loop");
        }

        [Test]
        public void AStolenOrStaleTicketCantTakeAHeldPlace()
        {
            var host = new Host();
            var ticket = TicketFrom(true, "Phone guest");
            host.GuestDropped(ticket, 30);
            var thief = TicketFrom(false, "Someone");
            thief.peer = ticket.peer;   // knows the peer id, not the capability
            Assert.AreEqual(NetDisconnectRules.CredentialsRejectedReason, host.Admit(thief, 35, out _));
            Assert.AreEqual(GuestDisconnectOutcome.Refused, Classify(NetDisconnectRules.CredentialsRejectedReason));
            Assert.IsNull(host.Admit(ticket, 36, out bool restored), "the real guest still gets it");
            Assert.IsTrue(restored);
        }

        [TestCase(MatchPhase.Results, 40), TestCase(MatchPhase.Results, 55), TestCase(MatchPhase.Playing, 55)]
        public void APhoneHostBackgroundedBrieflyKeepsItsGuests(MatchPhase phase, double away)
        {
            // The host phone stops; its guests notice after the timeout and retry. When the host comes back it times them
            // out in turn (held, in a match or its results), and their next try puts them back.
            double timeout = DisconnectTimeoutSeconds();
            var host = new Host { Phase = phase, AwayFrom = 0, AwayUntil = away };
            var guests = new[] { TicketFrom(false, "PC guest"), TicketFrom(true, "Android guest"), TicketFrom(true, "iOS guest") };
            foreach (var guest in guests) host.GuestDropped(guest, away);
            foreach (var guest in guests)
            {
                var result = Reconnect(host, guest, timeout);
                Assert.IsTrue(result.back && result.restored, $"{guest.name} after the host was away {away} s: {result.refusal}");
            }
        }

        [Test]
        public void APhoneHostAwayTooLongLosesItsGuestsWhoAreToldWhy()
        {
            double timeout = DisconnectTimeoutSeconds();
            double away = timeout + RecoveryLedger.GraceSeconds + 10;
            var host = new Host { AwayFrom = 0, AwayUntil = away };
            var guest = TicketFrom(false, "PC guest");
            var result = Reconnect(host, guest, timeout);
            Assert.IsFalse(result.back);
            Assert.AreEqual("gave up", result.refusal, "the guest stops at its own grace and goes back to the menu");
            StringAssert.Contains("background", NetDisconnectRules.HostConnectionLostReason(true));
        }

        [Test]
        public void TheHeadlessWorkflowChecksOutWhatTheseTestsRead()
        {
            string workflow = File.ReadAllText(Path.Combine(Root(), ".github/workflows/headless-tests.yml"));
            StringAssert.Contains("/Assets/_Project/Scenes/Bootstrap.unity", workflow);
            StringAssert.Contains("/ProjectSettings/", workflow);
        }
    }
}
