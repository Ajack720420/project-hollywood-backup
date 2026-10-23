using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using NUnit.Framework;
using ProjectHollywood.Networking;

namespace ProjectHollywood.Headless.Tests
{
    /// <summary>Reconnect reservations: one use, owner only, and a fixed grace window.</summary>
    public sealed class RecoveryLedgerTests
    {
        private static RecoverablePlayerState State(ulong client) =>
            new RecoverablePlayerState { previousClientId = client, name = "Guest", role = PlayerRole.Survivor, health = 75, alive = true };

        [Test]
        public void OnlyTheOriginalCapabilityCanClaimAReservationAndOnlyOnce()
        {
            var ledger = new RecoveryLedger();
            var owner = JoinTicket.Create("Guest", PlayerRole.Survivor);
            ledger.Capture(owner, State(4), now: 10);

            var impostor = JoinTicket.Create("Guest", PlayerRole.Survivor);
            impostor.peer = owner.peer; // copied the peer id from lobby data, but not the secret capability
            Assert.IsFalse(ledger.CanClaim(impostor, 11));
            Assert.IsNull(ledger.Claim(impostor, 11));

            var claimed = ledger.Claim(owner, 11);
            Assert.IsNotNull(claimed);
            Assert.AreEqual(75, claimed.state.health);
            Assert.IsNull(ledger.Claim(owner, 12), "a reservation is single use");
            Assert.AreEqual(0, ledger.Count);
        }

        [Test]
        public void RecapturingDuringTheGraceWindowNeverExtendsIt()
        {
            var ledger = new RecoveryLedger();
            var owner = JoinTicket.Create("Guest", PlayerRole.Survivor);
            ledger.Capture(owner, State(4), now: 0);
            // The host refreshes the cached state every physics tick while the proxy stands in.
            for (double t = 1; t < RecoveryLedger.GraceSeconds + 30; t += 1) ledger.Capture(owner, State(4), t);

            Assert.IsFalse(ledger.CanClaim(owner, RecoveryLedger.GraceSeconds), "the window closes GraceSeconds after the first capture");
            Assert.IsTrue(ledger.CanClaim(owner, RecoveryLedger.GraceSeconds - .01));
        }

        [Test]
        public void ExpireReturnsAndRemovesOnlyLapsedReservations()
        {
            var ledger = new RecoveryLedger();
            var early = JoinTicket.Create("A", PlayerRole.Survivor);
            var late = JoinTicket.Create("B", PlayerRole.Survivor);
            ledger.Capture(early, State(1), 0);
            ledger.Capture(late, State(2), 30);

            var lapsed = ledger.Expire(RecoveryLedger.GraceSeconds);
            Assert.AreEqual(1, lapsed.Count);
            Assert.AreEqual(1ul, lapsed[0].state.previousClientId);
            Assert.IsFalse(ledger.ContainsClient(1));
            Assert.IsTrue(ledger.ContainsClient(2));
            Assert.IsTrue(ledger.HasPeer(late.peer));
        }

        [Test]
        public void NullInputsAreIgnored()
        {
            var ledger = new RecoveryLedger();
            Assert.DoesNotThrow(() => ledger.Capture(null, State(1), 0));
            Assert.DoesNotThrow(() => ledger.Capture(JoinTicket.Create("A", PlayerRole.None), null, 0));
            Assert.AreEqual(0, ledger.Count);
            Assert.IsFalse(ledger.CanClaim(null, 0));
            Assert.IsFalse(ledger.HasPeer(null));
            Assert.DoesNotThrow(() => ledger.Remove(null));
        }

        [Test]
        public void TheHostsReusedSnapshotWritesEveryField()
        {
            // The host refreshes one state per player in place every physics tick (NetworkPlayerCharacter.CaptureRecoveryState),
            // so a field it doesn't write keeps whatever an earlier tick left there. The role preference is SessionController's.
            string source = File.ReadAllText(Path.Combine(ScriptsRoot(), "Player", "NetworkPlayerCharacter.Recovery.cs"));
            int start = source.IndexOf("public RecoverablePlayerState CaptureRecoveryState(RecoverablePlayerState state)");
            Assert.GreaterOrEqual(start, 0, "the in-place capture moved");
            string body = source.Substring(start, source.IndexOf("return state;", start) - start);
            var written = new HashSet<string>(Regex.Matches(body, @"\bstate\.(\w+)\s*=[^=]").Select(m => m.Groups[1].Value));
            Assert.IsFalse(Regex.IsMatch(body, @"\b(if|else)\b.*\bstate\.\w+\s*=[^=]"), "every field is written every time");
            foreach (var field in typeof(RecoverablePlayerState).GetFields())
                if (field.Name != nameof(RecoverablePlayerState.preference))
                    Assert.IsTrue(written.Contains(field.Name), field.Name + " is never written");
        }

        private static string ScriptsRoot([CallerFilePath] string here = "") =>
            Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here), "..", "..", "..", "Assets", "_Project", "Scripts"));
    }
}
