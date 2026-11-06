using NUnit.Framework;
using ProjectHollywood.Gameplay;
using UnityEngine;

namespace ProjectHollywood.Headless.Tests
{
    public sealed class RequestedBalanceTests
    {
        [TestCase(0f)] [TestCase(8f)] [TestCase(16f)] [TestCase(100f)]
        public void OilAssistIsFivePercentStrongerAtEveryDistance(float distance)
        {
            Assert.AreEqual(Mathf.Min(.6f, .25f + .022f * distance) * 1.05f, CombatAimRules.OilAssistRadius(distance), .00001f);
            Assert.AreEqual(Mathf.Min(.75f, .34f + .028f * distance) * 1.05f, CombatAimRules.OilAssistRadius(distance, true), .00001f);
        }

        [Test]
        public void SpectatorsKeepAWideViewEvenWithCloseSelected()
        {
            Assert.AreEqual(1, CameraRigRules.SpectatorDistance(0));
            Assert.AreEqual(1, CameraRigRules.SpectatorDistance(1));
            Assert.AreEqual(2, CameraRigRules.SpectatorDistance(2));
            Assert.GreaterOrEqual(CameraRigRules.BoomLength(0f, 0f, CameraRigRules.SpectatorDistance(0)), 2.85f);
        }
    }
}
