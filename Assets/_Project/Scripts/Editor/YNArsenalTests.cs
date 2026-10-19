#if UNITY_EDITOR
using System.Reflection;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using Unity.Netcode;
using UnityEngine;

namespace ProjectHollywood.Editor.Tests
{
    public sealed class YNArsenalTests
    {
        [TestCase(-1, false)] [TestCase(0, false)] [TestCase(1, true)] [TestCase(3, true)]
        public void SwitchUnlockRequiresAnElimination(int kills, bool expected) => Assert.AreEqual(expected, YNArsenalRules.SwitchUnlocked(kills));

        [TestCase(1, 0, 3, true)] [TestCase(.12f, 2, 1, true)]
        [TestCase(.119f, 0, 3, false)] [TestCase(1, 3, 3, false)] [TestCase(1, 0, 0, false)]
        [TestCase(float.NaN, 0, 3, false)] [TestCase(float.PositiveInfinity, 0, 3, false)]
        public void SwitchQueueCannotExceedChargeAmmoOrCapacity(float meter, int count, int pressure, bool expected) =>
            Assert.AreEqual(expected, YNArsenalRules.CanQueue(meter, count, pressure));

        [Test]
        public void FreezeBreakDoesNotAllowImmediateRefreeze()
        {
            float immunity = YNArsenalRules.RecoverTimer(YNArsenalRules.FreezeSeconds + YNArsenalRules.ThawImmunity, YNArsenalRules.FreezeSeconds);
            Assert.AreEqual(7, immunity);
            Assert.Less(YNArsenalRules.FreezeSeconds, 8, "Ranged rescue must be shorter than the existing close-range bat stun.");
        }

        [TestCase(true, false, 0, 0, 1)] [TestCase(true, false, 4, 0, .55f)]
        [TestCase(true, true, 0, 0, .5f)] [TestCase(false, false, 0, .3f, .65f)]
        [TestCase(false, false, 4, 0, 1)]
        public void RoleMovementEffectsStayBounded(bool hunter, bool active, float slow, float drag, float expected) =>
            Assert.That(YNArsenalRules.SpeedFactor(hunter, active, slow, drag), Is.EqualTo(expected).Within(.001f));

        [TestCase(2.75f, 1, 1.75f)] [TestCase(4, 10, 0)] [TestCase(float.NaN, 1, 0)]
        public void ReconnectAgesTimersWithoutGoingNegative(float value, float elapsed, float expected) =>
            Assert.AreEqual(expected, YNArsenalRules.RecoverTimer(value, elapsed));

        [Test]
        public void RecoverySerializationKeepsSpentChargesAndImmunity()
        {
            var saved = new RecoverablePlayerState { freezeCharges = 0, timeCharges = 1, survivorWeapon = SurvivorWeapon.TimeGun,
                frozen = 1.75f, freezeImmunity = 8.75f, timeSlow = 2, timeImmunity = 8, switchCharge = .4f, switchRecovery = 7 };
            var restored = JsonUtility.FromJson<RecoverablePlayerState>(JsonUtility.ToJson(saved));
            Assert.AreEqual(0, restored.freezeCharges); Assert.AreEqual(1, restored.timeCharges);
            Assert.AreEqual(SurvivorWeapon.TimeGun, restored.survivorWeapon);
            Assert.AreEqual(8.75f, restored.freezeImmunity); Assert.AreEqual(.4f, restored.switchCharge);
            Assert.AreEqual(7, restored.switchRecovery);
        }

        [TestCase("SelectSurvivorWeaponRpc")] [TestCase("RequestSurvivorRayRpc")] [TestCase("ToggleSwitchRpc")]
        public void NewCommandsRequireOwningClient(string method)
        {
            var info = typeof(NetworkPlayerCharacter).GetMethod(method);
            Assert.AreEqual(RpcInvokePermission.Owner, info.GetCustomAttribute<RpcAttribute>().InvokePermission);
            foreach (var attr in info.GetCustomAttributesData())
                if (attr.AttributeType == typeof(RpcAttribute)) Assert.AreEqual(SendTo.Server, (SendTo)attr.ConstructorArguments[0].Value);
        }

        [Test]
        public void OldWeaponBuildIsRejectedBeforeSpawning()
        {
            var ticket = JoinTicket.Create("Old client", PlayerRole.Survivor); ticket.protocol = "PH-NGO-OIL-3";
            Assert.IsFalse(JoinTicket.TryDecode(ticket.Encode(), out _, out var error));
            StringAssert.Contains("same build", error);
        }
    }
}
#endif
