#if UNITY_EDITOR
using System.Reflection;
using System.Text;
using NUnit.Framework;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using Unity.Netcode;
using UnityEngine;

namespace ProjectHollywood.Editor.Tests
{
    public sealed class OnlineUpgradeTests
    {
        [Test]
        public void AdmissionRejectsVersionMismatchOversizeAndMalformedCredentials()
        {
            var ticket = JoinTicket.Create("<b>Guest</b>\n", PlayerRole.Hunter);
            Assert.IsTrue(JoinTicket.TryDecode(ticket.Encode(), out var decoded, out _));
            Assert.IsFalse(decoded.name.Contains("<"));
            ticket.protocol = "older-build";
            Assert.IsFalse(JoinTicket.TryDecode(ticket.Encode(), out _, out string reason));
            StringAssert.Contains("version", reason);
            ticket.protocol = JoinTicket.Protocol; ticket.capability = "guessed";
            Assert.IsFalse(JoinTicket.TryDecode(ticket.Encode(), out _, out _));
            Assert.IsFalse(JoinTicket.TryDecode(new byte[513], out _, out _));
            Assert.IsFalse(JoinTicket.TryDecode(Encoding.UTF8.GetBytes("{}"), out _, out _));
            Assert.LessOrEqual(Encoding.UTF8.GetByteCount(JoinTicket.CleanName(string.Concat(System.Linq.Enumerable.Repeat("😀",40)))),48);
        }

        [TestCase(MatchPhase.WaitingForPlayers,true)]
        [TestCase(MatchPhase.Countdown,true)]
        [TestCase(MatchPhase.Playing,false)]
        [TestCase(MatchPhase.RoundTransition,false)]
        [TestCase(MatchPhase.Results,false)]
        public void FreshPlayersOnlyJoinAReadyLobby(MatchPhase phase,bool allowed)
            => Assert.AreEqual(allowed,SessionController.AllowsFreshPlayers(phase));

        [Test]
        public void ReconnectRequiresOriginalCapabilityAndConsumesClaimOnce()
        {
            var ledger = new RecoveryLedger(); var owner = JoinTicket.Create("Guest", PlayerRole.Survivor);
            var state = new RecoverablePlayerState { previousClientId = 7, health = 25, medkits = 0, alive = false };
            ledger.Capture(owner, state, 10);
            var impostor = JoinTicket.Create("Guest", PlayerRole.Survivor); impostor.peer = owner.peer;
            Assert.IsFalse(ledger.CanClaim(impostor, 11), "Matching names and IDs do not replace capability proof.");
            Assert.IsTrue(ledger.CanClaim(owner, 11));
            var restored = ledger.Claim(owner, 11);
            Assert.AreEqual(25, restored.state.health); Assert.IsFalse(restored.state.alive);
            Assert.AreEqual(0, restored.state.medkits);
            Assert.IsNull(ledger.Claim(owner, 12));
        }

        [Test]
        public void RepeatedDepartureDoesNotExtendGraceAndExpiryReleasesSlot()
        {
            var ledger = new RecoveryLedger();var ticket = JoinTicket.Create("Guest", PlayerRole.Survivor);
            ledger.Capture(ticket,new RecoverablePlayerState { previousClientId = 8 },100);
            ledger.Capture(ticket,new RecoverablePlayerState { previousClientId = 8 },140);
            Assert.IsTrue(ledger.CanClaim(ticket,144.99));
            Assert.IsFalse(ledger.CanClaim(ticket,145));
            Assert.AreEqual(1,ledger.Expire(145).Count);Assert.AreEqual(0,ledger.Count);
        }

        [Test]
        public void MovementSequenceWrapAndInvalidInputDoNotPassAsFreshCommands()
        {
            Assert.IsTrue(MovementProtocol.Newer(1,uint.MaxValue));
            Assert.IsFalse(MovementProtocol.Newer(4,5));Assert.IsFalse(MovementProtocol.Newer(5,5));
            Assert.IsFalse(MovementProtocol.Valid(new MovementCommand { sequence=1,move=new Vector2(float.NaN,0) }));
            Assert.IsFalse(MovementProtocol.Valid(new MovementCommand { sequence=1,yaw=float.PositiveInfinity }));
            Assert.IsFalse(MovementProtocol.Valid(new MovementCommand { sequence=1,yaw=float.MaxValue }));
            Assert.IsFalse(MovementProtocol.Valid(new MovementCommand { sequence=0 }));
            Assert.IsTrue(MovementProtocol.Valid(new MovementCommand { sequence=1,move=Vector2.one,yaw=90 }));
        }

        [Test]
        public void SnapshotSerialRejectsDelayedModeButAcceptsNewerEqualInputAcknowledgement()
        {
            var order = new MovementSnapshotOrder();
            var latest = new MovementSnapshot { serial = 20, epoch = 3, sequence = 101, mode = 1 };
            Assert.IsTrue(order.TryAccept(latest.serial));
            var delayed = new MovementSnapshot { serial = 19, epoch = 3, sequence = 100, mode = 0 };
            Assert.IsFalse(order.TryAccept(delayed.serial), "A stale mode change must never reset newer prediction state.");
            var stationary = new MovementSnapshot { serial = 21, epoch = 3, sequence = 101, mode = 0 };
            Assert.AreEqual(latest.sequence, stationary.sequence);
            Assert.IsTrue(order.TryAccept(stationary.serial), "A newer snapshot may change mode without consuming another input.");
            Assert.IsFalse(order.TryAccept(21));
            var wrap = new MovementSnapshotOrder();
            Assert.IsTrue(wrap.TryAccept(uint.MaxValue)); Assert.IsTrue(wrap.TryAccept(1));
        }

        [Test]
        public void LinkGradeNeedsSustainedChangeAndJitterCanDegradeIt()
        {
            var tracker=new LinkTracker();tracker.Push(25);Assert.AreEqual(LinkGrade.Good,tracker.Grade);
            tracker.Push(350);Assert.AreEqual(LinkGrade.Good,tracker.Grade);
            tracker.Push(350);tracker.Push(350);Assert.AreEqual(LinkGrade.Bad,tracker.Grade);
            Assert.AreEqual(LinkGrade.Poor,LinkTracker.Classify(100,70));
            tracker.Push(float.NaN);Assert.AreEqual(350,tracker.Rtt);
        }

        [TestCase("SubmitMovementBatchRpc",RpcInvokePermission.Owner,SendTo.Server)]
        [TestCase("MovementSnapshotRpc",RpcInvokePermission.Server,SendTo.Owner)]
        [TestCase("SetLobbyReadyRpc",RpcInvokePermission.Owner,SendTo.Server)]
        [TestCase("SetLobbyRoleRpc",RpcInvokePermission.Owner,SendTo.Server)]
        [TestCase("ConfirmVoluntaryLeaveRpc",RpcInvokePermission.Server,SendTo.Owner)]
        public void NewNetworkMessagesRetainExplicitAuthority(string name,RpcInvokePermission permission,SendTo target)
        {
            var method=typeof(NetworkPlayerCharacter).GetMethod(name,BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance);
            Assert.AreEqual(permission,method.GetCustomAttribute<RpcAttribute>().InvokePermission);
            foreach(var attribute in method.GetCustomAttributesData()) if(attribute.AttributeType==typeof(RpcAttribute))
                Assert.AreEqual(target,(SendTo)attribute.ConstructorArguments[0].Value);
        }
    }
}
#endif
