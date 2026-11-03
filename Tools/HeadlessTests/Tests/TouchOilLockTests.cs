using NUnit.Framework;
using ProjectHollywood.Gameplay;
using UnityEngine;

namespace ProjectHollywood.Headless.Tests
{
    public sealed class TouchOilLockTests
    {
        private static readonly Vector3 Eye = new Vector3(0f, 1.35f, 0f);
        private const float Range = 16f;

        private static Vector3 At(float yaw, float distance, float height = 1f) =>
            Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * distance + Vector3.up * height;

        [TestCase(0f)] [TestCase(15f)] [TestCase(-20f)]
        public void LocksOntoAGuestRoughlyAhead(float yaw)
        {
            Assert.IsTrue(CombatAimRules.TouchLock(0f, Eye, At(yaw, 8f), Range, out _));
        }

        [Test]
        public void NeverLocksWhereTheMuzzleCannotTurn()
        {
            Assert.Less(CombatAimRules.TouchLockYaw, CombatAimRules.MaxAimYawOffset, "the shot must reach where it locks");
            Assert.IsFalse(CombatAimRules.TouchLock(0f, Eye, At(40f, 8f), Range, out _), "off to the side");
            Assert.IsFalse(CombatAimRules.TouchLock(0f, Eye, At(180f, 4f), Range, out _), "behind");
            Assert.IsFalse(CombatAimRules.TouchLock(0f, Eye, At(0f, 18f), Range, out _), "out of range");
            Assert.IsFalse(CombatAimRules.TouchLock(0f, Eye, At(0f, .1f), Range, out _), "standing on top of him");
        }

        [Test]
        public void FollowsTheBodyYaw()
        {
            Assert.IsTrue(CombatAimRules.TouchLock(90f, Eye, At(100f, 8f), Range, out _));
            Assert.IsFalse(CombatAimRules.TouchLock(90f, Eye, At(0f, 8f), Range, out _));
        }

        [Test]
        public void PrefersTheGuestNearestTheCentreThenTheNearest()
        {
            CombatAimRules.TouchLock(0f, Eye, At(2f, 10f), Range, out float centred);
            CombatAimRules.TouchLock(0f, Eye, At(18f, 10f), Range, out float aside);
            Assert.Less(centred, aside);
            CombatAimRules.TouchLock(0f, Eye, At(5f, 4f), Range, out float near);
            CombatAimRules.TouchLock(0f, Eye, At(5f, 14f), Range, out float far);
            Assert.Less(near, far);
        }
    }
}
