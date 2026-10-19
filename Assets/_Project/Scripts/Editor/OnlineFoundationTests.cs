#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Networking;

namespace ProjectHollywood.Editor.Tests
{
    // Multiplayer foundation pieces ported from Tales of a YN: build identity, admission gate,
    // attempt limiter and quick-play ranking.
    public sealed class OnlineFoundationTests
    {
        [Test]
        public void BuildIdPrefersOverrideThenBakedThenGuidThenDevMarker()
        {
            Assert.AreEqual("cli", NetBuildIdentity.ResolveBuildId(" cli ", "content:abc", "guid", "1.0", "6000"));
            Assert.AreEqual("content:abc", NetBuildIdentity.ResolveBuildId(null, "content:abc", "guid", "1.0", "6000"));
            Assert.AreEqual("build-guid:guid", NetBuildIdentity.ResolveBuildId("", null, "guid", "1.0", "6000"));
            Assert.AreEqual("1.0|6000|dev", NetBuildIdentity.ResolveBuildId(null, " ", "", "1.0", "6000"));
            Assert.AreEqual("0|unknown-unity|dev", NetBuildIdentity.ResolveBuildId(null, null, null, null, null));
        }

        [Test]
        public void CompatibilityKeyJoinsProtocolAndBuildAndStaysBounded()
        {
            Assert.AreEqual("P|B", NetBuildIdentity.ComposeKey("P", "B"));
            Assert.AreEqual(NetBuildIdentity.MaxCompatibilityKeyLength, NetBuildIdentity.ComposeKey("P", new string('x', 500)).Length);
            StringAssert.StartsWith(JoinTicket.Protocol + "|", NetBuildIdentity.CompatibilityKey);
        }

        [Test]
        public void AdmissionAcceptsMatchingVersionsAndRejectsEverythingElseWithoutEchoingClientText()
        {
            Assert.IsTrue(NetConnectionAdmissionPolicy.Evaluate("P1", "B1", "P1", "B1").Accepted);
            Assert.AreEqual(NetAdmissionVerdict.ProtocolMismatch, NetConnectionAdmissionPolicy.Evaluate("P0", "B1", "P1", "B1").Verdict);
            Assert.AreEqual(NetAdmissionVerdict.BuildMismatch, NetConnectionAdmissionPolicy.Evaluate("P1", "B0", "P1", "B1").Verdict);
            Assert.AreEqual(NetAdmissionVerdict.MalformedBuild, NetConnectionAdmissionPolicy.Evaluate("P1", null, "P1", "B1").Verdict);
            Assert.AreEqual(NetAdmissionVerdict.MalformedProtocol, NetConnectionAdmissionPolicy.Evaluate(new string('p', 40), "B1", "P1", "B1").Verdict);
            var hostile = NetConnectionAdmissionPolicy.Evaluate("<script>", "B1", "P1", "B1");
            Assert.IsFalse(hostile.RejectionReason.Contains("<script>"), "the reason must never repeat what the client sent");
            Assert.IsFalse(NetConnectionAdmissionPolicy.SanitizeRemoteReason("a\nb\u0000c").Any(char.IsControl));
        }

        [Test]
        public void TicketCarriesTheBuildAndADifferentBuildIsRejected()
        {
            var ticket = JoinTicket.Create("Guest", PlayerRole.Survivor);
            Assert.AreEqual(NetBuildIdentity.Current, ticket.build);
            Assert.IsTrue(JoinTicket.TryDecode(ticket.Encode(), out var decoded, out _));
            Assert.AreEqual(ticket.build, decoded.build);
            ticket.build = "content:0000000000000000";
            Assert.IsFalse(JoinTicket.TryDecode(ticket.Encode(), out _, out string error));
            StringAssert.Contains("same build", error);
            ticket.build = null;
            Assert.IsFalse(JoinTicket.TryDecode(ticket.Encode(), out _, out _), "tickets from builds without a build id are refused");
        }

        [Test]
        public void AttemptGuardLimitsEachKeyPerWindowAndCollapsesPorts()
        {
            var guard = new NetConnectionAttemptGuard();
            for (int i = 0; i < NetConnectionAttemptGuard.MaxAttemptsPerWindow; i++) Assert.IsTrue(guard.TryAdmit("10.0.0.1:" + (5000 + i), 1f));
            Assert.IsFalse(guard.TryAdmit("10.0.0.1:6000", 2f), "same host on another port is the same key");
            Assert.IsTrue(guard.TryAdmit("10.0.0.2", 2f), "other guests are unaffected");
            Assert.IsTrue(guard.TryAdmit("10.0.0.1", 1f + NetConnectionAttemptGuard.WindowSeconds), "the window expires");
            Assert.AreEqual(1, guard.RateLimitedCount);
        }

        [Test]
        public void QuickPlayPicksTheFullestOpenLobbyWithStableTieBreaks()
        {
            var listings = new List<PublicSessionListing>
            {
                new PublicSessionListing { Id = "b", Name = "Beta", Players = 2, Capacity = 5 },
                new PublicSessionListing { Id = "full", Name = "Full", Players = 5, Capacity = 5 },
                new PublicSessionListing { Id = "a", Name = "Alpha", Players = 2, Capacity = 5 },
                new PublicSessionListing { Id = "c", Name = "Gamma", Players = 4, Capacity = 5 },
                new PublicSessionListing { Id = null, Name = "Broken", Players = 1, Capacity = 5 },
            };
            var ranked = NetQuickPlayRules.RankJoinable(listings);
            CollectionAssert.AreEqual(new[] { "c", "a", "b" }, ranked.Select(l => l.Id).ToArray());
            Assert.AreEqual(0, NetQuickPlayRules.RankJoinable(null).Count);
            StringAssert.Contains("Hosting", NetQuickPlayRules.DescribeNoJoinable(new List<PublicSessionListing>()));
        }
    }
}
#endif
