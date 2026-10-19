#if UNITY_EDITOR
using System.Collections.Generic;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using ProjectHollywood.Networking;
using UnityEngine;
using UnityEngine.TestTools;

namespace ProjectHollywood.Editor.Tests
{
    // The host removes a kicked or vanished guest from the internet (MPS) lobby by the proof it gave that guest alone.
    public sealed class LobbyProofTests
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        [Test]
        public void ProofsAreRandomLowercaseHexAndOnlyThoseAreAccepted()
        {
            var seen = new HashSet<string>();
            for (int i = 0; i < 200; i++)
            {
                string proof = NetLobbyProofRules.NewProof();
                Assert.AreEqual(NetLobbyProofRules.ProofLength, proof.Length);
                Assert.IsTrue(NetLobbyProofRules.IsWellFormed(proof), proof);
                Assert.IsTrue(seen.Add(proof), "every client gets its own proof");
            }
            Assert.LessOrEqual(NetLobbyProofRules.ProofLength, 61, "fits the FixedString64Bytes RPC field");

            string good = NetLobbyProofRules.NewProof();
            foreach (string bad in new[] { null, "", good.Substring(1), good + "0", "A" + good.Substring(1),
                         "g" + good.Substring(1), " " + good.Substring(1), good.Substring(0, 8) + "-" + good.Substring(9) })
                Assert.IsFalse(NetLobbyProofRules.IsWellFormed(bad), bad ?? "<null>");
        }

        [Test]
        public void HostRemovesTheOneMemberHoldingTheKickedClientsProof()
        {
            string a = NetLobbyProofRules.NewProof(), b = NetLobbyProofRules.NewProof();
            var lobby = Lobby(("host", null), ("A", a), ("B", b), ("C", null));
            Assert.AreEqual("A", NetLobbyProofRules.FindMemberToRemove(a, "host", lobby, out int matches));
            Assert.AreEqual(1, matches);
            Assert.AreEqual(LobbyProofRemoval.Removed, NetLobbyProofRules.Classify(matches));
            Assert.AreEqual("B", NetLobbyProofRules.FindMemberToRemove(b, "host", lobby, out _));

            // The guest already left (or never saved its proof): nobody is removed.
            Assert.IsNull(NetLobbyProofRules.FindMemberToRemove(NetLobbyProofRules.NewProof(), "host", lobby, out matches));
            Assert.AreEqual(0, matches);
            Assert.AreEqual(LobbyProofRemoval.NoMatch, NetLobbyProofRules.Classify(matches));
        }

        [Test]
        public void ALyingGuestCanOnlyMakeTheRemovalSkipOrGetItselfRemoved()
        {
            string a = NetLobbyProofRules.NewProof(), b = NetLobbyProofRules.NewProof();

            // A copied B's proof (members can read it): kicking B now removes nobody.
            var copied = Lobby(("host", null), ("A", b), ("B", b));
            Assert.IsNull(NetLobbyProofRules.FindMemberToRemove(b, "host", copied, out int matches));
            Assert.AreEqual(2, matches);
            Assert.AreEqual(LobbyProofRemoval.Ambiguous, NetLobbyProofRules.Classify(matches));
            // Kicking A: nobody holds A's real proof, and B is never touched.
            Assert.IsNull(NetLobbyProofRules.FindMemberToRemove(a, "host", copied, out matches));
            Assert.AreEqual(0, matches);

            // Once B has left, the copy is the only holder: the liar is the one removed.
            Assert.AreEqual("A", NetLobbyProofRules.FindMemberToRemove(b, "host", Lobby(("host", null), ("A", b)), out _));

            // The host is never a candidate, even holding the proof itself.
            Assert.AreEqual("A", NetLobbyProofRules.FindMemberToRemove(a, "host", Lobby(("host", a), ("A", a)), out matches));
            Assert.AreEqual(1, matches);
            Assert.IsNull(NetLobbyProofRules.FindMemberToRemove(a, "host", Lobby(("host", a)), out _));
        }

        [Test]
        public void MissingOrMalformedProofsNeverMatchAnyone()
        {
            string a = NetLobbyProofRules.NewProof();
            Assert.IsNull(NetLobbyProofRules.FindMemberToRemove(null, "host", Lobby(("A", null)), out int matches), "no proof was issued");
            Assert.AreEqual(0, matches);
            Assert.IsNull(NetLobbyProofRules.FindMemberToRemove("", "host", Lobby(("A", "")), out _));
            Assert.IsNull(NetLobbyProofRules.FindMemberToRemove("x", "host", Lobby(("A", "x")), out _), "malformed proofs are refused");
            Assert.IsNull(NetLobbyProofRules.FindMemberToRemove(a.ToUpperInvariant(), "host", Lobby(("A", a.ToUpperInvariant())), out _));
            Assert.IsNull(NetLobbyProofRules.FindMemberToRemove(a, "host", null, out _));
            Assert.IsNull(NetLobbyProofRules.FindMemberToRemove(a, "host", Lobby((null, a), ("", a)), out _), "members without an id are skipped");
            Assert.AreEqual("A", NetLobbyProofRules.FindMemberToRemove(a, null, Lobby(("A", a), ("A", a)), out matches), "one member listed twice is one match");
            Assert.AreEqual(1, matches);
        }

        [Test]
        public void GuestKeepsTheProofUntilItIsAMemberAndNeverCarriesItIntoAnotherConnection()
        {
            var mps = new MpsSessionService(() => "");
            var pending = typeof(MpsSessionService).GetField("_lobbyProof", Private);
            string proof = NetLobbyProofRules.NewProof();

            // It can arrive before the join returns: kept, and written once the session is set.
            Assert.IsTrue(mps.PublishLobbyProofAsync(proof).Wait(1000));
            Assert.AreEqual(proof, pending.GetValue(mps));
            LogAssert.Expect(LogType.Warning, new Regex("malformed lobby proof"));
            Assert.IsTrue(mps.PublishLobbyProofAsync("not a proof").Wait(1000));
            Assert.AreEqual(proof, pending.GetValue(mps), "a malformed proof is not written");

            // A reconnect is a new NGO client with a new proof; the old one would let the host remove this guest.
            Assert.IsTrue(mps.ReconnectAsync().Wait(1000));
            Assert.IsNull(pending.GetValue(mps));
            Assert.IsTrue(mps.PublishLobbyProofAsync(proof).Wait(1000));
            Assert.IsTrue(mps.LeaveSessionAsync(true).Wait(1000));
            Assert.IsNull(pending.GetValue(mps), "leaving forgets it too");

            // Without a hosted lobby the host side does nothing.
            Assert.IsNull(mps.ActiveSessionId);
            var removal = mps.RemoveLobbyMemberByProofAsync(proof, "lobby-42");
            Assert.IsTrue(removal.Wait(1000));
            Assert.AreEqual(LobbyProofRemoval.NoInternetLobby, removal.Result);
        }

        [Test]
        public void OnlyAnInternetSessionTakesProofsAndRemovalFailuresStayQuiet()
        {
            Assume.That(!Application.isPlaying, "SessionController must not run Awake here");
            var go = new GameObject("LobbyProofTestSession");
            try
            {
                var session = go.AddComponent<SessionController>();
                var mps = new MpsSessionService(() => "");
                var pending = typeof(MpsSessionService).GetField("_lobbyProof", Private);
                typeof(SessionController).GetField("_mpsService", Private).SetValue(session, mps);
                var activeService = typeof(SessionController).GetProperty(nameof(SessionController.ActiveService));
                string proof = NetLobbyProofRules.NewProof();

                activeService.SetValue(session, new LocalDirectSessionService());
                session.ReceiveLobbyProof(proof);
                Assert.IsNull(pending.GetValue(mps), "LAN sessions have no internet lobby");
                Assert.IsFalse(session.HostsInternetLobby);

                activeService.SetValue(session, mps);
                session.ReceiveLobbyProof(proof);
                Assert.AreEqual(proof, pending.GetValue(mps));
                Assert.IsFalse(session.HostsInternetLobby, "nothing is hosted");

                // Host side with no lobby: the kick and departure paths only log, they never throw.
                typeof(SessionController).GetMethod("RemoveFromInternetLobby", Private).Invoke(session, new object[] { proof, "Ghost", 0f });
                typeof(SessionController).GetMethod("CheckDepartedLobbyMember", Private).Invoke(session, new object[] { 77UL });
                LogAssert.NoUnexpectedReceived();
            }
            finally { Object.DestroyImmediate(go); }
        }

        private static List<(string playerId, string proof)> Lobby(params (string playerId, string proof)[] members)
            => new List<(string playerId, string proof)>(members);
    }
}
#endif
