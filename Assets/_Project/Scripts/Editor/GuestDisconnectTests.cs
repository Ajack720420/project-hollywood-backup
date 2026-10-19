#if UNITY_EDITOR
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using ProjectHollywood.Networking;
using UnityEngine;
using UnityEngine.TestTools;
using static ProjectHollywood.Networking.GuestDisconnectOutcome;

namespace ProjectHollywood.Editor.Tests
{
    // A guest whose connection ended for good leaves the internet (MPS) lobby, so its slot does not stay taken.
    public sealed class GuestDisconnectTests
    {
        // What NGO itself reports when the link drops (no reason from the host).
        private const string Timeout = "[Disconnect Event][Client-1][TransportClientId-0][ProtocolTimeout] Connection closed due to timed out.";
        private const string Shutdown = "[Disconnect Event][Client-1][TransportClientId-0][TransportShutdown] NetworkConnectionManager was shutdown. The transport was shutdown.";
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        [Test]
        public void OnlyADroppedGuestReconnectsEverythingElseIsFinal()
        {
            Assert.AreEqual(StartReconnect, NetDisconnectRules.Classify(Timeout, false, false, true, true, false));
            Assert.AreEqual(StartReconnect, NetDisconnectRules.Classify(null, false, false, true, true, false));
            Assert.AreEqual(Reconnecting, NetDisconnectRules.Classify(Timeout, false, false, true, true, true), "a running ReconnectRoutine keeps the session");
            Assert.AreEqual(Ended, NetDisconnectRules.Classify(Timeout, false, false, false, true, false), "never got in");
            Assert.AreEqual(Ended, NetDisconnectRules.Classify(Shutdown, false, false, true, false, false), "nothing to reconnect to");
            Assert.AreEqual(Kicked, NetDisconnectRules.Classify(NetKickRules.KickedReason, false, false, true, true, true), "a kick also stops a reconnect");
            Assert.AreEqual(Kicked, NetDisconnectRules.Classify(NetKickRules.BannedReason, false, false, false, true, false));
            Assert.AreEqual(HostEnded, NetDisconnectRules.Classify("The host ended the session.", false, false, true, true, false));
            Assert.AreEqual(HostEnded, NetDisconnectRules.Classify(Timeout, false, true, true, true, true), "the host announced it was leaving first");
            Assert.AreEqual(LeftOnPurpose, NetDisconnectRules.Classify(Timeout, true, false, true, true, false));
            Assert.AreEqual(LeftOnPurpose, NetDisconnectRules.Classify(Timeout, true, true, true, true, false), "LEAVE closes the session itself");

            foreach (GuestDisconnectOutcome outcome in System.Enum.GetValues(typeof(GuestDisconnectOutcome)))
            {
                bool final = outcome == Kicked || outcome == HostEnded || outcome == Refused || outcome == Ended;
                Assert.AreEqual(final, NetDisconnectRules.LeavesInternetSession(outcome), outcome.ToString());
            }
        }

        [Test]
        public void RefusalsRetryingCannotFixAreFinalAndStopAReconnect()
        {
            JoinTicket.TryDecode(null, out _, out string invalid);
            var finalReasons = new[]
            {
                NetDisconnectRules.SessionFullReason(5),
                NetDisconnectRules.MatchStartedReason,
                NetDisconnectRules.CredentialsRejectedReason,
                NetConnectionAdmissionPolicy.Evaluate("P0", "B1", "P1", "B1").RejectionReason,
                NetConnectionAdmissionPolicy.Evaluate("P1", "B0", "P1", "B1").RejectionReason,
                NetConnectionAdmissionPolicy.Evaluate(new string('p', 40), "B1", "P1", "B1").RejectionReason,
                NetConnectionAdmissionPolicy.Evaluate("P1", null, "P1", "B1").RejectionReason,
                invalid,
                "Disconnected: DIFFERENT GAME VERSION.",
            };
            foreach (string reason in finalReasons)
            {
                Assert.IsTrue(NetDisconnectRules.IsFinalRefusal(reason), reason);
                Assert.AreEqual(Refused, NetDisconnectRules.Classify(reason, false, false, true, true, true), reason);
                Assert.AreEqual(Refused, NetDisconnectRules.Classify(reason, false, false, false, false, false), reason);
            }

            // Both clear on their own, and NGO's transport reasons are plain drops.
            var passing = new[]
            {
                NetDisconnectRules.RateLimitedReason, NetDisconnectRules.AlreadyConnectedReason, Timeout, Shutdown,
                "[Disconnect Event][Client-1][TransportClientId-0][MaxConnectionAttempts] Connection closed due to maximum connection attempts reached.",
                "[Disconnect Event][Client-1][TransportClientId-0][ClosedByRemote] Connection was closed by remote endpoint.",
                "[Disconnect Event][Client-1][TransportClientId-0][AuthenticationFailure] Connection closed due to authentication failure.",
                "[Disconnect Event][Client-1][TransportClientId-0][ProtocolError] Gracefully disconnected.",
                "", null,
            };
            foreach (string reason in passing)
            {
                Assert.IsFalse(NetDisconnectRules.IsFinalRefusal(reason), reason ?? "<null>");
                Assert.AreEqual(Reconnecting, NetDisconnectRules.Classify(reason, false, false, true, true, true), reason ?? "<null>");
            }
            Assert.IsFalse(NetKickRules.IsKickReason(NetDisconnectRules.SessionFullReason(5)));
            Assert.IsFalse(NetDisconnectRules.IsHostEndedReason(NetKickRules.KickedReason));
        }

        [Test]
        public void InternetLeaveCanKeepTheLobbyIdForReconnect()
        {
            var mps = new MpsSessionService(() => "");
            var reconnectId = typeof(MpsSessionService).GetField("_reconnectSessionId", Private);
            typeof(MpsSessionService).GetProperty(nameof(MpsSessionService.CurrentJoinCodeOrEndpoint)).SetValue(mps, "ABC123");
            reconnectId.SetValue(mps, "lobby-42");

            Assert.IsTrue(mps.LeaveSessionAsync(true).Wait(1000));
            Assert.AreEqual("lobby-42", reconnectId.GetValue(mps), "RECONNECT can still find the lobby");
            Assert.AreEqual("", mps.CurrentJoinCodeOrEndpoint);

            Assert.IsTrue(mps.LeaveSessionAsync().Wait(1000));
            Assert.IsNull(reconnectId.GetValue(mps), "a plain leave forgets the lobby");
            var reconnect = mps.ReconnectAsync();
            Assert.IsTrue(reconnect.Wait(1000));
            StringAssert.Contains("No internet session", reconnect.Result.errorMessage);
        }

        [UnityTest]
        public IEnumerator GuestLeavesTheInternetLobbyOnlyWhenNothingElseOwnsIt()
        {
            Assume.That(!Application.isPlaying, "SessionController must not run Awake here");
            var go = new GameObject("GuestDisconnectTestSession");
            try
            {
                var session = go.AddComponent<SessionController>();
                var mps = new MpsSessionService(() => "");
                var generation = typeof(MpsSessionService).GetField("_lifecycleGeneration", Private);
                var reconnectId = typeof(MpsSessionService).GetField("_reconnectSessionId", Private);
                typeof(SessionController).GetField("_mpsService", Private).SetValue(session, mps);
                var activeService = typeof(SessionController).GetProperty(nameof(SessionController.ActiveService));
                var busy = typeof(SessionController).GetProperty(nameof(SessionController.IsSessionBusy));
                var lost = typeof(SessionController).GetMethod("HandleOwnerConnectionLost", Private);

                void Reset(ISessionService service, bool reconnecting = false, bool intentional = false)
                {
                    activeService.SetValue(session, service);
                    busy.SetValue(session, false);
                    reconnectId.SetValue(mps, "lobby-42");
                    typeof(SessionController).GetField("_hostEndedSession", Private).SetValue(session, false);
                    typeof(SessionController).GetField("_intentionalLeave", Private).SetValue(session, intentional);
                    typeof(SessionController).GetField("_reconnecting", Private).SetValue(session, reconnecting);
                    typeof(SessionController).GetField("_everConnected", Private).SetValue(session, true);
                    typeof(SessionController).GetField("_lastJoinAddress", Private).SetValue(session, "ABC123");
                }
                // Edit-mode ticks do not line up with async continuations, so wait on the clock.
                IEnumerator WaitUntilIdle()
                {
                    var clock = System.Diagnostics.Stopwatch.StartNew();
                    while (session.IsSessionBusy && clock.Elapsed.TotalSeconds < 10) yield return null;
                    Assert.IsFalse(session.IsSessionBusy, "the internet leave did not finish");
                }

                // Refused at approval: the lobby slot is given back, RECONNECT stays offered and finds the lobby again.
                Reset(mps);
                int before = (int)generation.GetValue(mps);
                lost.Invoke(session, new object[] { NetDisconnectRules.SessionFullReason(5) });
                yield return WaitUntilIdle();
                Assert.AreEqual(before + 1, (int)generation.GetValue(mps), "the internet session was left");
                Assert.AreEqual("lobby-42", reconnectId.GetValue(mps));
                Assert.IsFalse(session.IsReconnecting);
                Assert.IsTrue(session.CanRetryConnection);

                // Kicked: left, and nothing to come back to.
                Reset(mps);
                before = (int)generation.GetValue(mps);
                lost.Invoke(session, new object[] { NetKickRules.KickedReason });
                yield return WaitUntilIdle();
                Assert.AreEqual(before + 1, (int)generation.GetValue(mps));
                Assert.IsNull(reconnectId.GetValue(mps));
                Assert.IsFalse(session.CanRetryConnection);

                // Host gone, and a guest that never got in: both left.
                Reset(mps);
                before = (int)generation.GetValue(mps);
                lost.Invoke(session, new object[] { "The host ended the session." });
                yield return WaitUntilIdle();
                Assert.AreEqual(before + 1, (int)generation.GetValue(mps));
                Reset(mps);
                typeof(SessionController).GetField("_everConnected", Private).SetValue(session, false);
                before = (int)generation.GetValue(mps);
                lost.Invoke(session, new object[] { Timeout });
                yield return WaitUntilIdle();
                Assert.AreEqual(before + 1, (int)generation.GetValue(mps));

                // Nothing is left while something else owns the session.
                Reset(mps);
                busy.SetValue(session, true); // a join in flight cleans up its own session
                before = (int)generation.GetValue(mps);
                lost.Invoke(session, new object[] { NetDisconnectRules.MatchStartedReason });
                for (int i = 0; i < 5; i++) yield return null;
                Assert.AreEqual(before, (int)generation.GetValue(mps), "a leave must not cancel the join in flight");
                Assert.IsTrue(session.IsSessionBusy, "the join's own flag is left alone");

                Reset(mps, reconnecting: true);
                lost.Invoke(session, new object[] { Timeout });
                for (int i = 0; i < 5; i++) yield return null;
                Assert.AreEqual(before, (int)generation.GetValue(mps), "ReconnectRoutine keeps its own session");
                Assert.IsTrue(session.IsReconnecting);

                Reset(mps, intentional: true);
                lost.Invoke(session, new object[] { Timeout });
                Assert.IsFalse(session.IsSessionBusy, "LEAVE closes the session itself");

                Reset(new LocalDirectSessionService());
                lost.Invoke(session, new object[] { NetDisconnectRules.SessionFullReason(5) });
                for (int i = 0; i < 5; i++) yield return null;
                Assert.AreEqual(before, (int)generation.GetValue(mps), "LAN sessions have no internet lobby");
                Assert.IsFalse(session.IsSessionBusy);
            }
            finally { Object.DestroyImmediate(go); }
        }
    }
}
#endif
