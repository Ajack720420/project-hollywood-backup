using NUnit.Framework;
using ProjectHollywood.Config;

namespace ProjectHollywood.Headless.Tests
{
    /// <summary>The lighter graphics phones get from the same Low / Medium / High presets; desktop keeps its own.</summary>
    public sealed class PhoneGraphicsTests
    {
        [TestCase(720, 1f)]
        [TestCase(900, 1f)]
        [TestCase(1080, 900f / 1080f)]
        [TestCase(1440, .625f)]
        [TestCase(0, 1f)]
        public void PhonesRenderTheWorldAtNoMoreThan900p(int screenHeight, float expected)
        {
            Assert.AreEqual(expected, PlayerSettingsData.PhoneResolutionScale(screenHeight), 1e-6f);
            Assert.LessOrEqual(screenHeight * PlayerSettingsData.PhoneResolutionScale(screenHeight), PlayerSettingsData.PhoneRenderHeight + 1e-3f);
        }

        [TestCase(1080)]
        [TestCase(1440)]
        [TestCase(1536)]
        public void PresetsGiveTheSameRenderHeightOnEveryPhone(int screenHeight)
        {
            var low = new PlayerSettingsData(); low.SetPreset(0, phone: true);
            var medium = new PlayerSettingsData(); medium.SetPreset(1, phone: true);
            Assert.AreEqual(720f, screenHeight * PlayerSettingsData.PhoneResolutionScale(screenHeight) * low.renderScale, .5f);
            Assert.AreEqual(900f, screenHeight * PlayerSettingsData.PhoneResolutionScale(screenHeight) * medium.renderScale, .5f);
        }

        [TestCase(0, .8f, 0, 1, 0)]
        [TestCase(1, 1f, 1, 0, 1)]
        [TestCase(2, 1f, 2, 0, 2)]
        public void DesktopPresetsAreUnchanged(int preset, float scale, int shadows, int textures, int antiAliasing)
        {
            var implicitDesktop = new PlayerSettingsData(); implicitDesktop.SetPreset(preset);
            var desktop = new PlayerSettingsData(); desktop.SetPreset(preset, phone: false);
            foreach (var settings in new[] { implicitDesktop, desktop })
            {
                Assert.AreEqual(scale, settings.renderScale);
                Assert.AreEqual(shadows, settings.shadows);
                Assert.AreEqual(textures, settings.textureLimit);
                Assert.AreEqual(antiAliasing, settings.antiAliasing);
            }
        }

        [TestCase(0, 1)]
        [TestCase(1, 1)]
        [TestCase(2, 0)]
        public void PhonesTakeHalfSizeTexturesUpToMedium(int preset, int textures)
        {
            var desktop = new PlayerSettingsData(); desktop.SetPreset(preset);
            var phone = new PlayerSettingsData(); phone.SetPreset(preset, phone: true);
            Assert.AreEqual(textures, phone.textureLimit);
            // Everything else in the preset is the desktop's, so the names mean the same thing on both.
            Assert.AreEqual(desktop.preset, phone.preset);
            Assert.AreEqual(desktop.renderScale, phone.renderScale);
            Assert.AreEqual(desktop.shadows, phone.shadows);
            Assert.AreEqual(desktop.antiAliasing, phone.antiAliasing);
            Assert.AreEqual(desktop.QualityLevel, phone.QualityLevel);
        }

        [Test]
        public void PhonesKeepAmbientOcclusionForHigh()
        {
            for (int shadows = 0; shadows <= 2; shadows++)
            {
                var settings = new PlayerSettingsData { shadows = shadows };
                Assert.AreEqual(shadows > 0, settings.AmbientOcclusion(phone: false), "desktop: Medium and High");
                Assert.AreEqual(shadows == 2, settings.AmbientOcclusion(phone: true), "phone: High only");
            }
        }

        [Test]
        public void PhoneBloomStartsAtQuarterResolutionBelowHigh()
        {
            Assert.IsTrue(new PlayerSettingsData { shadows = 0 }.PhoneQuarterBloom);
            Assert.IsTrue(new PlayerSettingsData { shadows = 1 }.PhoneQuarterBloom);
            Assert.IsFalse(new PlayerSettingsData { shadows = 2 }.PhoneQuarterBloom);
        }

        [Test]
        public void ChoosingFullTexturesOnAPhoneIsKept()
        {
            // The preset only sets a starting point: a player who picks Full keeps it (Sanitize allows 0 to 2 everywhere).
            var settings = new PlayerSettingsData();
            settings.SetPreset(1, phone: true);
            settings.textureLimit = 0;
            settings.preset = 3;
            settings.Sanitize();
            Assert.AreEqual(0, settings.textureLimit);
        }
    }
}
