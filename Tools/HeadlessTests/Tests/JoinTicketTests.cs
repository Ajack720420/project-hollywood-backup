using System;
using System.Globalization;
using System.Linq;
using System.Text;
using NUnit.Framework;
using ProjectHollywood.Networking;
using Unity.Collections;

namespace ProjectHollywood.Headless.Tests
{
    /// <summary>
    /// The join ticket is the only thing a stranger's game sends before the host admits it, and the cleaned name it
    /// carries is drawn on every peer's scoreboard, kick buttons and announcements.
    /// </summary>
    public sealed class JoinTicketTests
    {
        // ------------------------------------------------------------------ CleanName

        [TestCase("< >")]
        [TestCase("\u200B\u200B\u200B")]          // zero-width spaces
        [TestCase("\u202E\u202D")]                // bidi overrides
        [TestCase("\uFEFF")]                      // byte-order mark
        [TestCase("\u2028\u2029")]                // line / paragraph separators
        [TestCase("\u0001\u0002")]
        [TestCase("   ")]
        [TestCase("")]
        [TestCase(null)]
        public void NamesThatWouldDrawNothingBecomePlayer(string raw)
        {
            Assert.AreEqual("Player", JoinTicket.CleanName(raw));
        }

        [TestCase("Bob\u200B", "Bob")]
        [TestCase("\u200DBob", "Bob")]
        [TestCase("B\u202Eob", "Bob")]
        [TestCase("<b> Bob </b>", "b Bob /b")]
        [TestCase("  <x>  Bob", "x  Bob")]
        [TestCase("<size=200>HOST</size>", "size=200HOST/size")]
        public void InvisibleCharactersAndExposedPaddingCannotImpersonateAnotherName(string raw, string expected)
        {
            Assert.AreEqual(expected, JoinTicket.CleanName(raw));
        }

        [TestCase("Aubree")]
        [TestCase("Zo\u00EB")]
        [TestCase("\u041C\u0430\u0440\u0438\u044F")]
        [TestCase("\u73A9\u5BB6\u4E00\u53F7")]
        [TestCase("\uD83D\uDE00 Sam")]
        [TestCase("O'Brien-Smith")]
        public void OrdinaryNamesAreUnchanged(string raw)
        {
            Assert.AreEqual(raw, JoinTicket.CleanName(raw));
        }

        [Test]
        public void FuzzedNamesAlwaysSatisfyTheDisplayAndWireLimits()
        {
            // Hostile alphabet: tags, controls, invisibles, surrogate halves, emoji, CJK, spaces.
            string[] pieces =
            {
                "<", ">", "/", "=", "a", "Z", "9", " ", "\t", "\n", "\u0000", "\u007F", "\u00A0", "\u200B", "\u200D",
                "\u202E", "\uFEFF", "\u2028", "\u00E9", "\u00DF", "\u0416", "\u4E2D", "\uD83D\uDE00", "\uD83D\uDC69\u200D\uD83D\uDC69\u200D\uD83D\uDC67", "\uD800", "\uDC00", "<color=red>", "</b>",
            };
            var random = new System.Random(20261019);
            for (int run = 0; run < 5000; run++)
            {
                var raw = new StringBuilder();
                int count = random.Next(0, 40);
                for (int i = 0; i < count; i++) raw.Append(pieces[random.Next(pieces.Length)]);
                string input = raw.ToString();
                string clean = JoinTicket.CleanName(input);

                string context = $"input #{run}: {Escape(input)} -> {Escape(clean)}";
                Assert.IsNotEmpty(clean, context);
                Assert.AreEqual(clean.Trim(), clean, "no leading/trailing padding: " + context);
                Assert.LessOrEqual(clean.Length, 24, context);
                Assert.LessOrEqual(Encoding.UTF8.GetByteCount(clean), 48, context);
                Assert.IsFalse(clean.Contains('<') || clean.Contains('>'), "rich-text brackets: " + context);
                foreach (char c in clean)
                {
                    var category = char.GetUnicodeCategory(c);
                    Assert.IsFalse(char.IsControl(c), "control character: " + context);
                    Assert.AreNotEqual(UnicodeCategory.Format, category, "invisible format character: " + context);
                }
                for (int i = 0; i < clean.Length; i++)
                {
                    if (char.IsHighSurrogate(clean[i])) { Assert.IsTrue(i + 1 < clean.Length && char.IsLowSurrogate(clean[i + 1]), "split surrogate: " + context); i++; }
                    else Assert.IsFalse(char.IsLowSurrogate(clean[i]), "lone low surrogate: " + context);
                }
                Assert.DoesNotThrow(() => new FixedString64Bytes(clean), "must fit PlayerSessionData.playerName: " + context);
                Assert.AreEqual(clean, JoinTicket.CleanName(clean), "cleaning twice must change nothing: " + context);
            }
        }

        // ------------------------------------------------------------------ ticket encode / decode

        [Test]
        public void CreatedTicketsRoundTripThroughTheWireFormat()
        {
            var ticket = JoinTicket.Create("Aubree", PlayerRole.Hunter);
            Assert.IsTrue(JoinTicket.TryDecode(ticket.Encode(), out var decoded, out string error), error);
            Assert.AreEqual("Aubree", decoded.name);
            Assert.AreEqual((int)PlayerRole.Hunter, decoded.role);
            Assert.AreEqual(ticket.peer, decoded.peer);
            Assert.AreEqual(ticket.capability, decoded.capability);
            Assert.AreEqual("", error);
        }

        [Test]
        public void EveryTicketThisBuildCanCreateFitsTheHostPayloadLimit()
        {
            // TryDecode refuses payloads over 512 bytes, so the largest honest ticket must stay under it,
            // including the longest name CleanName allows (24 chars / 48 bytes) and autoReady.
            string longestName = string.Concat(Enumerable.Repeat("\u4E2D", 16));
            var ticket = JoinTicket.Create(longestName, PlayerRole.Survivor);
            ticket.autoReady = true;
            int size = ticket.Encode().Length;
            Assert.LessOrEqual(size, 512, $"an honest ticket encodes to {size} bytes and would be refused by the host");
            Assert.IsTrue(JoinTicket.TryDecode(ticket.Encode(), out _, out string error), error);
        }

        [Test]
        public void HostileNamesAreCleanedOnDecode()
        {
            var ticket = JoinTicket.Create("x", PlayerRole.None);
            ticket.name = "<size=300>\u200BADMIN\u202E</size>";
            Assert.IsTrue(JoinTicket.TryDecode(ticket.Encode(), out var decoded, out _));
            Assert.AreEqual("size=300ADMIN/size", decoded.name);
        }

        [TestCase(-1)]
        [TestCase(3)]
        [TestCase(255)]
        [TestCase(int.MaxValue)]
        public void UnknownRolePreferencesFallBackToNone(int role)
        {
            var ticket = JoinTicket.Create("x", PlayerRole.None);
            ticket.role = role;
            Assert.IsTrue(JoinTicket.TryDecode(ticket.Encode(), out var decoded, out _));
            Assert.AreEqual(0, decoded.role);
        }

        [Test]
        public void MalformedPayloadsAreRefusedWithoutThrowing()
        {
            byte[][] payloads =
            {
                null,
                new byte[0],
                new byte[513],
                Encoding.UTF8.GetBytes("not json"),
                Encoding.UTF8.GetBytes("{"),
                Encoding.UTF8.GetBytes("[]"),
                Encoding.UTF8.GetBytes("null"),
                Encoding.UTF8.GetBytes("{\"protocol\":42}"),
                Encoding.UTF8.GetBytes("{\"role\":\"Hunter\"}"),
                new byte[] { 0xFF, 0xFE, 0xFD },
            };
            foreach (var payload in payloads)
            {
                bool accepted = true;
                Assert.DoesNotThrow(() => accepted = JoinTicket.TryDecode(payload, out _, out _), Describe(payload));
                Assert.IsFalse(accepted, Describe(payload));
            }
        }

        [Test]
        public void TicketsCarryTheirPlatformAndHostileValuesBecomeUnknown([Values(-1, 0, 3, 255, int.MaxValue)] int hostile)
        {
            var phone = JoinTicket.Create("x", PlayerRole.None);
            phone.platform = (int)PlayerPlatform.Phone;
            Assert.IsTrue(JoinTicket.TryDecode(phone.Encode(), out var decoded, out _));
            Assert.AreEqual((int)PlayerPlatform.Phone, decoded.platform);

            var forged = JoinTicket.Create("x", PlayerRole.None);
            forged.platform = hostile;
            Assert.IsTrue(JoinTicket.TryDecode(forged.Encode(), out decoded, out _), "a bad platform is not a reason to refuse a player");
            Assert.AreEqual((int)PlayerPlatform.Unknown, decoded.platform);
            Assert.AreEqual("", PlayerPlatforms.Tag(PlayerPlatforms.Parse(hostile)));
        }

        [Test]
        public void TicketsFromAnotherProtocolOrBuildAreRefusedWithAReadableReason()
        {
            var otherProtocol = JoinTicket.Create("x", PlayerRole.None);
            otherProtocol.protocol = "PH-NGO-GAMEPLAY-5";
            Assert.IsFalse(JoinTicket.TryDecode(otherProtocol.Encode(), out _, out string protocolError));
            StringAssert.DoesNotContain("PH-NGO-GAMEPLAY-5", protocolError, "never echo client text back");
            Assert.IsNotEmpty(protocolError);

            var otherBuild = JoinTicket.Create("x", PlayerRole.None);
            otherBuild.build = "some-other-build";
            Assert.IsFalse(JoinTicket.TryDecode(otherBuild.Encode(), out _, out string buildError));
            StringAssert.DoesNotContain("some-other-build", buildError);
        }

        [TestCase("peer", "0123456789abcdef0123456789abcde")]   // 31 chars
        [TestCase("peer", "0123456789ABCDEF0123456789ABCDEF")]  // uppercase
        [TestCase("peer", "0123456789abcdef0123456789abcdeg")]  // non-hex
        [TestCase("peer", null)]
        [TestCase("capability", "00")]
        [TestCase("capability", null)]
        public void IdentityFieldsMustBeExactLowercaseHex(string field, string value)
        {
            var ticket = JoinTicket.Create("x", PlayerRole.None);
            if (field == "peer") ticket.peer = value; else ticket.capability = value;
            Assert.IsFalse(JoinTicket.TryDecode(ticket.Encode(), out _, out _));
        }

        private static string Describe(byte[] payload) => payload == null ? "null payload" : $"{payload.Length}-byte payload";

        private static string Escape(string value) =>
            string.Concat((value ?? "").Select(c => c < 32 || c > 126 ? $"\\u{(int)c:X4}" : c.ToString()));
    }
}
