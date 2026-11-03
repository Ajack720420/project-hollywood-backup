using NUnit.Framework;
using ProjectHollywood.Networking;
using ProjectHollywood.Platform;

namespace ProjectHollywood.Headless.Tests
{
    /// <summary>
    /// Getting a code from one player to another across PC and Android: whatever an invite or the lobby shows, pasted
    /// whole into JOIN GAME, must still join.
    /// </summary>
    public sealed class CrossplayInviteTests
    {
        [Test]
        public void APastedInviteJoinsWithItsCode([Values("ABC123", "q7KX2M", " ZZ9PLR ")] string code)
        {
            string message = PlatformServices.InviteMessage(code, internetSession: true);
            StringAssert.Contains(code.Trim(), message);
            Assert.AreEqual(code.Trim().ToUpperInvariant(), PlatformServices.JoinCodeFrom(message));
        }

        [Test]
        public void JoinCodeFromTakesTheLobbyLineOrTheBareCode()
        {
            Assert.AreEqual("ABC123", PlatformServices.JoinCodeFrom("Join code: ABC123"));
            Assert.AreEqual("ABC123", PlatformServices.JoinCodeFrom("  abc123  "));
            Assert.AreEqual("ABC123", PlatformServices.JoinCodeFrom("here you go\nJOIN CODE:ABC123\nsee you"));
            Assert.AreEqual(string.Empty, PlatformServices.JoinCodeFrom("   "));
            Assert.AreEqual(string.Empty, PlatformServices.JoinCodeFrom(null));
        }

        [Test]
        public void APastedLanInviteJoinsItsAddressAndPort()
        {
            string message = PlatformServices.InviteMessage("192.168.1.20:7777", internetSession: false);
            Assert.IsTrue(PlatformServices.TryLanEndpointFrom(message, out string host, out ushort port));
            Assert.AreEqual("192.168.1.20", host);
            Assert.AreEqual(7777, port);
        }

        [Test]
        public void TheBuildLabelIsShortAndMatchesExactlyWhenBuildsMatch()
        {
            // Two copies share lobbies only on the same compatibility key, so the label people compare must follow the id.
            string pc = NetBuildIdentity.ComposeDisplayLabel("0.2.0", "content:1a2b3c4d5e6f7a8b");
            Assert.AreEqual("v0.2.0 · 1a2b3c4d", pc);
            Assert.AreEqual(pc, NetBuildIdentity.ComposeDisplayLabel("0.2.0", "content:1a2b3c4d5e6f7a8b"));
            Assert.AreNotEqual(pc, NetBuildIdentity.ComposeDisplayLabel("0.2.0", "content:9f9f9f9f5e6f7a8b"));
            Assert.AreNotEqual(pc, NetBuildIdentity.ComposeDisplayLabel("0.3.0", "content:1a2b3c4d5e6f7a8b"));

            Assert.AreEqual("v0.2.0 · dev", NetBuildIdentity.ComposeDisplayLabel("0.2.0", "0.2.0|6000.5.3f1|dev"));
            Assert.AreEqual("v0.2.0 · 0123abcd", NetBuildIdentity.ComposeDisplayLabel("0.2.0", "build-guid:0123abcdef"));
            Assert.AreEqual("v0", NetBuildIdentity.ComposeDisplayLabel(null, null));
            Assert.LessOrEqual(NetBuildIdentity.ComposeDisplayLabel("0.2.0", "some-very-long-custom-override-id").Length, 20);
        }

        [Test]
        public void AHostThatLostItsConnectionIsToldWhyAndWhatToDo()
        {
            StringAssert.Contains("background", NetDisconnectRules.HostConnectionLostReason(phone: true));
            StringAssert.DoesNotContain("background", NetDisconnectRules.HostConnectionLostReason(phone: false));
            foreach (bool phone in new[] { true, false })
                StringAssert.Contains("Host again", NetDisconnectRules.HostConnectionLostReason(phone));
        }

        [Test]
        public void LanEndpointsNeedARealPort()
        {
            Assert.IsTrue(PlatformServices.TryLanEndpointFrom(" 10.0.0.5:9000 ", out string host, out ushort port));
            Assert.AreEqual("10.0.0.5", host);
            Assert.AreEqual(9000, port);
            Assert.IsTrue(PlatformServices.TryLanEndpointFrom("my-pc.local:7777", out host, out _));
            Assert.AreEqual("my-pc.local", host);

            // A bare address keeps the port box's value; nonsense is left for the join to report.
            Assert.IsFalse(PlatformServices.TryLanEndpointFrom("192.168.1.20", out _, out _));
            Assert.IsFalse(PlatformServices.TryLanEndpointFrom("192.168.1.20:0", out _, out _));
            Assert.IsFalse(PlatformServices.TryLanEndpointFrom("192.168.1.20:70000", out _, out _));
            Assert.IsFalse(PlatformServices.TryLanEndpointFrom("::1", out _, out _));
            Assert.IsFalse(PlatformServices.TryLanEndpointFrom(null, out _, out _));
        }

        [Test]
        public void ACopiedInviteIsRecognisedForTheOneTapJoinBanner()
        {
            // The whole shared message, as a friend copies it out of a chat.
            Assert.IsTrue(PlatformServices.TryInviteFromClipboard(PlatformServices.InviteMessage("ab12cd", true), out var invite));
            Assert.AreEqual("AB12CD", invite.JoinCode);
            Assert.IsTrue(invite.InternetSession);
            Assert.IsTrue(PlatformServices.TryInviteFromClipboard(PlatformServices.InviteMessage("192.168.1.20:7777", false), out invite));
            Assert.AreEqual("192.168.1.20:7777", invite.JoinCode);
            Assert.IsFalse(invite.InternetSession);
            // The code or address alone (the lobby's COPY CODE, or a friend typing it into a chat).
            Assert.IsTrue(PlatformServices.TryInviteFromClipboard("  QX7P2M \n", out invite));
            Assert.AreEqual("QX7P2M", invite.JoinCode);
            Assert.IsTrue(PlatformServices.TryInviteFromClipboard("ABCDEF", out invite), "a code can be all letters");
            Assert.IsTrue(PlatformServices.TryInviteFromClipboard("10.0.0.5:9000", out invite));
            Assert.IsFalse(invite.InternetSession);
            Assert.IsTrue(PlatformServices.TryInviteFromClipboard("yo hop on\njoin code: k9k9k9", out invite));
            Assert.AreEqual("K9K9K9", invite.JoinCode);

            // Not invites: ordinary things people copy.
            foreach (string text in new[] { null, "", "   ", "hello", "Hello1", "482913", "12:30", "see you at 9:45", "https://example.com/a",
                         "THIS IS A SENTENCE", "ABC", "ABCDEFGHIJ", "my-pc.local:7777", "192.168.1.20" })
                Assert.IsFalse(PlatformServices.TryInviteFromClipboard(text, out _), text ?? "<null>");
            Assert.IsFalse(PlatformServices.TryInviteFromClipboard(new string('A', 401), out _), "a whole pasted document");
        }
    }
}
