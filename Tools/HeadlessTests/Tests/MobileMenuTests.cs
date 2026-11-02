using NUnit.Framework;
using ProjectHollywood.Config;
using ProjectHollywood.UI;
using UnityEngine;

namespace ProjectHollywood.Headless.Tests
{
    public sealed class MobileMenuTests
    {
        [Test]
        public void OldControlPreferencesMigrateOnceAndThenRemainIndependent()
        {
            var settings = JsonUtility.FromJson<PlayerSettingsData>("{\"lookSensitivity\":225,\"invertLookY\":true}");
            settings.Sanitize();
            Assert.AreEqual(225, settings.TouchSensitivity);
            Assert.IsTrue(settings.InvertTouchY);
            settings.touchSensitivity = 120; settings.invertTouchY = false;
            settings.Sanitize();
            var saved = JsonUtility.FromJson<PlayerSettingsData>(JsonUtility.ToJson(settings));
            saved.Sanitize();
            Assert.AreEqual(120, saved.TouchSensitivity); Assert.IsFalse(saved.InvertTouchY);
            Assert.AreEqual(225, saved.lookSensitivity); Assert.IsTrue(saved.invertLookY);
            saved.lookSensitivity = 300; saved.Sanitize();
            Assert.AreEqual(120, saved.TouchSensitivity, "changing a controller preference must not remigrate touch settings");
        }

        [TestCase(float.NaN, 180)]
        [TestCase(float.PositiveInfinity, 180)]
        [TestCase(999, 300)]
        [TestCase(1, 60)]
        public void TouchSensitivityIsBounded(float value, float expected)
        {
            var settings = new PlayerSettingsData { touchSensitivity = value };
            settings.Sanitize();
            Assert.AreEqual(expected, settings.TouchSensitivity);
        }

        [TestCase(-50, -100, 100, -1)]
        [TestCase(50, -100, 100, 1)]
        [TestCase(20, 0, 100, -1)] // non-centred pivots still work
        [TestCase(80, 0, 100, 1)]
        public void ArrowDirectionUsesTheValueArea(float x, float min, float max, int direction) =>
            Assert.AreEqual(direction, MenuTouchRules.StepDirection(x, min, max));

        [Test]
        public void PhoneFrontButtonsHaveSeparateGenerousTargetsAndLeaveStatusSpace()
        {
            for (int i = 0; i < 8; i++)
            {
                MenuTouchRules.FrontButtonBounds(i, out var min, out var max);
                Assert.GreaterOrEqual(min.y, .20f, "reserve the bottom for status/reconnect");
                Assert.LessOrEqual(max.y, .76f, "reserve the header");
                Assert.GreaterOrEqual((max.y - min.y) * 500, 60, "short landscape phone, canvas units");
                Assert.GreaterOrEqual(min.x, 0); Assert.LessOrEqual(max.x, 1);
                for (int j = 0; j < i; j++)
                {
                    MenuTouchRules.FrontButtonBounds(j, out var otherMin, out var otherMax);
                    Assert.IsTrue(max.x <= otherMin.x || min.x >= otherMax.x || max.y <= otherMin.y || min.y >= otherMax.y,
                        $"targets {i} and {j} overlap");
                }
            }
        }
    }
}
