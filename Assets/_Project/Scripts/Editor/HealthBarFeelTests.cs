#if UNITY_EDITOR
using NUnit.Framework;
using ProjectHollywood.UI;
using UnityEngine;

namespace ProjectHollywood.Editor.Tests
{
    public sealed class HealthBarFeelTests
    {
        [Test]
        public void HealthColourWarmsFromGreenToRedAsHealthFalls()
        {
            Color full = GameplayHudUI.HealthColor(1f), mid = GameplayHudUI.HealthColor(.45f), low = GameplayHudUI.HealthColor(.05f);
            Assert.Greater(full.g, full.r, "full health reads green");
            Assert.Greater(mid.r, full.r, "half health warms toward amber");
            Assert.Greater(low.r, low.g * 2f, "low health reads red");
            Assert.AreEqual(GameplayHudUI.HealthColor(.6f), GameplayHudUI.HealthColor(.9f), "no shift while healthy");
        }

        [Test]
        public void LowHealthPulseOnlyRunsWhileAliveAndLow()
        {
            for (float t = 0f; t < 2f; t += .05f)
            {
                Assert.AreEqual(0f, GameplayHudUI.LowHealthPulse(.5f, t));
                Assert.AreEqual(0f, GameplayHudUI.LowHealthPulse(0f, t), "no pulse once dead");
                float pulse = GameplayHudUI.LowHealthPulse(.1f, t);
                Assert.That(pulse, Is.InRange(0f, 1f));
            }
            Assert.Greater(GameplayHudUI.LowHealthPulse(GameplayHudUI.HealthLowThreshold, .25f / 1.2f), .99f, "pulse starts at the low threshold");
        }
    }
}
#endif
