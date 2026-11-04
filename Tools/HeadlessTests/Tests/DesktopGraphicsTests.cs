using NUnit.Framework;
using ProjectHollywood.Config;

namespace ProjectHollywood.Headless.Tests
{
    /// <summary>
    /// Desktop graphics rules: in the editor the saved resolution's height caps how tall the world renders (the Game view
    /// keeps its own size), so a 900p choice costs what the build would; Medium's ambient occlusion is the fast form.
    /// </summary>
    public sealed class DesktopGraphicsTests
    {
        [TestCase(900, 1233, 900f / 1233f)]   // a maximized Game view on a 1440p monitor
        [TestCase(900, 900, 1f)]
        [TestCase(1080, 900, 1f)]             // a Game view smaller than the choice is never scaled up
        [TestCase(720, 1440, .5f)]
        [TestCase(0, 1080, 1f)]
        public void TheSavedHeightCapsTheRenderHeight(int renderHeight, int screenHeight, float expected)
        {
            Assert.AreEqual(expected, PlayerSettingsData.HeightScale(renderHeight, screenHeight), 1e-6f);
            if (renderHeight > 0) Assert.LessOrEqual(screenHeight * PlayerSettingsData.HeightScale(renderHeight, screenHeight), renderHeight + 1e-3f);
        }

        [TestCase(0, false, 0)]
        [TestCase(1, false, 4)]
        [TestCase(2, false, 8)]
        [TestCase(2, true, 0)]   // phones keep each texture's own setting
        public void HigherPresetsForceSharperTexturesAtGlancingAngles(int preset, bool phone, int anisotropy)
        {
            var settings = new PlayerSettingsData(); settings.SetPreset(preset, phone);
            Assert.AreEqual(anisotropy, settings.ForcedAnisotropy(phone));
        }

        [TestCase(0, false)]
        [TestCase(1, true)]
        [TestCase(2, false)]
        public void MediumAmbientOcclusionSkipsTheNormalsPrepass(int preset, bool fast)
        {
            var desktop = new PlayerSettingsData(); desktop.SetPreset(preset);
            var phone = new PlayerSettingsData(); phone.SetPreset(preset, phone: true);
            Assert.AreEqual(fast, desktop.AmbientOcclusion(phone: false) && desktop.FastAmbientOcclusion(phone: false));
            Assert.IsFalse(phone.FastAmbientOcclusion(phone: true), "phones only have ambient occlusion at High, in full");
        }

        [TestCase(false, 1f, false)]     // a 900p build at full size: no FSR sharpening pass
        [TestCase(false, .96f, false)]   // URP treats this as full size
        [TestCase(false, .8f, true)]
        [TestCase(false, 900f / 1233f, true)]   // the editor's Game view cap
        [TestCase(true, .7f, false)]     // phones keep the renderer's own filter
        public void FsrOnlyWhenTheWorldRendersSmaller(bool phone, float renderScale, bool fsr)
        {
            Assert.AreEqual(fsr, PlayerSettingsData.UpscalesWithFsr(phone, renderScale));
        }

        [TestCase(720)]
        [TestCase(1080)]
        [TestCase(1440)]
        public void PhonesKeepTheir900pCap(int screenHeight)
        {
            Assert.AreEqual(PlayerSettingsData.HeightScale(PlayerSettingsData.PhoneRenderHeight, screenHeight),
                PlayerSettingsData.PhoneResolutionScale(screenHeight), 1e-6f);
        }
    }
}
