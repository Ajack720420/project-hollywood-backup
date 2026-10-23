using NUnit.Framework;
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
    }
}
