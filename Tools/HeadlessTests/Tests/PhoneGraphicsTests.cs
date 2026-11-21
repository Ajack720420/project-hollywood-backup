using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;

namespace ProjectHollywood.Headless.Tests
{
    /// <summary>
    /// The lighter graphics phones get from the same Low / Medium / High presets (desktop keeps its own), and the phone
    /// light budget.
    /// </summary>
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

        // Desktop Medium and High resolve with TAA (PlayerSettingsData.TemporalAntiAliasing); Low has none.
        [TestCase(0, .8f, 0, 1, 0)]
        [TestCase(1, 1f, 1, 0, 3)]
        [TestCase(2, 1f, 2, 0, 3)]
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
            // Anti-aliasing is the one difference: phones keep MSAA (off, 2x, 4x) where the desktop takes TAA.
            Assert.AreEqual(preset, phone.antiAliasing);
            Assert.AreEqual(desktop.QualityLevel, phone.QualityLevel);
        }

        [Test]
        public void TaaRunsWithoutMsaaAndOnlyOnTheDesktop()
        {
            var settings = new PlayerSettingsData { antiAliasing = PlayerSettingsData.TemporalAntiAliasing };
            Assert.IsTrue(settings.UsesTaa(phone: false));
            Assert.AreEqual(1, settings.MsaaSamples(phone: false), "URP's TAA needs MSAA off");
            Assert.IsFalse(settings.UsesTaa(phone: true));
            Assert.AreEqual(2, settings.MsaaSamples(phone: true), "a phone runs TAA's slot as 2x MSAA");
            for (int aa = 0; aa < 3; aa++)
            {
                settings.antiAliasing = aa;
                Assert.IsFalse(settings.UsesTaa(false));
                Assert.AreEqual(new[] { 1, 2, 4 }[aa], settings.MsaaSamples(false));
            }
        }

        [Test]
        public void OldDesktopSavesMoveFromMsaaToTaaOnce()
        {
            var desktop = new PlayerSettingsData { antiAliasing = 1 };
            Assert.IsTrue(desktop.Migrate(phone: false));
            Assert.AreEqual(PlayerSettingsData.TemporalAntiAliasing, desktop.antiAliasing);
            desktop.antiAliasing = 2;
            Assert.IsFalse(desktop.Migrate(phone: false), "once per save: a later choice of MSAA stays");
            Assert.AreEqual(2, desktop.antiAliasing);
            var off = new PlayerSettingsData { antiAliasing = 0 }; off.Migrate(false);
            Assert.AreEqual(0, off.antiAliasing, "a player who turned it off keeps it off");
            var phone = new PlayerSettingsData { antiAliasing = 1 }; phone.Migrate(true);
            Assert.AreEqual(1, phone.antiAliasing);
        }

        [Test]
        public void TabloidGlossIsTheDefaultColorGradeAndASaveOnOriginalMovesOverOnce()
        {
            Assert.AreEqual("Tabloid Gloss", PlayerSettingsData.ColorGradeNames[PlayerSettingsData.DefaultColorGrade]);
            Assert.AreEqual(PlayerSettingsData.DefaultColorGrade, new PlayerSettingsData().colorGrade, "a fresh install starts on it");
            var saved = new PlayerSettingsData { colorGrade = 0, settingsRevision = 1 };
            Assert.IsTrue(saved.Migrate(phone: false));
            Assert.AreEqual(PlayerSettingsData.DefaultColorGrade, saved.colorGrade, "a save made while Original was the default moves over");
            saved.colorGrade = 0;
            Assert.IsFalse(saved.Migrate(phone: false), "once per save: choosing Original afterwards sticks");
            Assert.AreEqual(0, saved.colorGrade);
            var chosen = new PlayerSettingsData { colorGrade = 2, settingsRevision = 1 }; chosen.Migrate(phone: true);
            Assert.AreEqual(2, chosen.colorGrade, "another look the player picked is kept");
        }

        [Test]
        public void BrightnessShowsTheDefaultAsOneHundredPercentAndNeverGoesPitchBlack()
        {
            Assert.AreEqual(100, PlayerSettingsData.BrightnessPercent(PlayerSettingsData.DefaultBrightness));
            Assert.AreEqual(PlayerSettingsData.DefaultBrightness, new PlayerSettingsData().brightness);
            float gain = PlayerSettingsData.DefaultBrightness;
            for (int i = 0; i < 20; i++) gain = PlayerSettingsData.StepBrightness(gain, -1);
            Assert.AreEqual(PlayerSettingsData.MinBrightness, gain);
            Assert.AreEqual(60, PlayerSettingsData.BrightnessPercent(gain));
            // The old 100% (the dark art pass, a gain of 1) is below the floor now.
            var old = new PlayerSettingsData { brightness = 1f }; old.Sanitize();
            Assert.AreEqual(PlayerSettingsData.MinBrightness, old.brightness);
            Assert.AreEqual(110, PlayerSettingsData.BrightnessPercent(PlayerSettingsData.StepBrightness(2.6f, 0) + PlayerSettingsData.BrightnessStep));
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

        // ------------------------------------------------------------------ light budget

        [Test]
        public void LightBudgetStaysUnderWhatAPhoneCanShade()
        {
            Assert.AreEqual(new[] { 12, 18, 24 }, Enumerable.Range(0, 3).Select(PhoneLightRules.Budget).ToArray());
            // URP shades 32 lights per camera on a phone; the budget at its fullest still leaves room for flashlights and flashes.
            Assert.LessOrEqual(PhoneLightRules.Budget(2) + PhoneLightRules.Hysteresis, 28);
        }

        [Test]
        public void LightsReachingTheCameraRankFirst()
        {
            Assert.Less(PhoneLightRules.Key(3f, 8f), 0f, "inside a light's reach");
            Assert.Less(PhoneLightRules.Key(20f, 15f), PhoneLightRules.Key(12f, 4f), "a street lamp's pool beats a closer desk lamp's");
            Assert.AreEqual(5f, PhoneLightRules.Key(5f, -2f), "a negative range counts as none");
        }

        [Test]
        public void TheNearestLightsWithinBudgetStayOn()
        {
            const int count = 40, budget = 10;
            var keys = Enumerable.Range(0, count).Select(i => (float)((i * 17) % count)).ToArray();
            var on = new bool[count];
            int lit = PhoneLightRules.Choose(keys, on, count, budget, new float[count], new int[count]);
            Assert.AreEqual(budget, lit);
            for (int i = 0; i < count; i++) Assert.AreEqual(keys[i] < budget, on[i], $"light {i} (key {keys[i]})");
        }

        [Test]
        public void ALightAtTheEdgeOfTheBudgetDoesNotFlicker()
        {
            // Lamps 1 m apart along a street. At 4.9 m lamps 0-9 are the ten nearest; at 5.1 m lamp 10 overtakes lamp 0.
            // The camera steps back and forth across that point: after the first crossing nothing switches again.
            const int count = 30, budget = 10;
            var keys = new float[count]; var on = new bool[count];
            var sortKeys = new float[count]; var order = new int[count];
            var states = new System.Collections.Generic.List<bool[]>();
            foreach (float eye in new[] { 4.9f, 5.1f, 4.9f, 5.1f, 4.9f, 5.1f, 4.9f })
            {
                for (int i = 0; i < count; i++) keys[i] = PhoneLightRules.Key(System.Math.Abs(i - eye), 0f);
                int lit = PhoneLightRules.Choose(keys, on, count, budget, sortKeys, order);
                Assert.LessOrEqual(lit, budget + PhoneLightRules.Hysteresis);
                states.Add((bool[])on.Clone());
            }
            Assert.IsFalse(states[0][10], "lamp 10 starts outside the budget");
            Assert.IsTrue(states[1][10] && states[1][0], "crossing brings lamp 10 on and keeps lamp 0");
            for (int step = 2; step < states.Count; step++) CollectionAssert.AreEqual(states[1], states[step], $"step {step}");
        }

        [Test]
        public void LightsSwitchedOffElsewhereTakeNoPlace()
        {
            // The budget scores a light something else turned off as infinitely far: it never displaces a real one.
            const int count = 12, budget = 4;
            var keys = Enumerable.Range(0, count).Select(i => i < 6 ? float.PositiveInfinity : (float)i).ToArray();
            var on = new bool[count];
            PhoneLightRules.Choose(keys, on, count, budget, new float[count], new int[count]);
            Assert.IsTrue(Enumerable.Range(6, 4).All(i => on[i]));
            Assert.IsFalse(Enumerable.Range(0, 6).Any(i => on[i]));
        }

        [Test]
        public void WalkingDownAStreetHandsTheBudgetAlong()
        {
            const int count = 50, budget = 12;
            var keys = new float[count]; var on = Enumerable.Repeat(true, count).ToArray();
            var sortKeys = new float[count]; var order = new int[count];
            for (float eye = 0f; eye <= 50f; eye += .5f)
            {
                for (int i = 0; i < count; i++) keys[i] = PhoneLightRules.Key(System.Math.Abs(i - eye), 1f);
                int lit = PhoneLightRules.Choose(keys, on, count, budget, sortKeys, order);
                Assert.That(lit, Is.InRange(budget, budget + PhoneLightRules.Hysteresis));
                int nearest = (int)System.Math.Round(System.Math.Min(eye, count - 1));
                Assert.IsTrue(on[nearest], $"the lamp overhead at {eye} m is on");
            }
        }

        [TestCase(0, 18f)]
        [TestCase(1, 32f)]
        [TestCase(2, 50f)]
        public void DesktopShadowReachIsUnchanged(int shadows, float metres) =>
            Assert.AreEqual(metres, PlayerSettingsData.ShadowDistance(shadows, phone: false));

        [Test]
        public void PhonesAtMediumKeepFewerShadowCastersInReach()
        {
            Assert.AreEqual(24f, PlayerSettingsData.ShadowDistance(1, phone: true));
            Assert.AreEqual(PlayerSettingsData.ShadowDistance(0, false), PlayerSettingsData.ShadowDistance(0, true));
            Assert.AreEqual(PlayerSettingsData.ShadowDistance(2, false), PlayerSettingsData.ShadowDistance(2, true));
        }

        [Test]
        public void DesktopSnowIsUnchanged()
        {
            Assert.AreEqual(1f, SnowRules.ParticleShare(true));
            Assert.AreEqual(1f, SnowRules.CloseShare(true));
            Assert.AreEqual(1f, SnowRules.FallShare(true));
            Assert.AreEqual(46f, SnowRules.FallWidth(46f, true), 1e-5f);
            Assert.AreEqual(.3f, SnowRules.VeilInterval(true));
            Assert.AreEqual(.2f, SnowRules.VeilPeak(true));
        }

        [Test]
        public void PhonesFallAsThickRoundThePlayerWithFewerFlakes()
        {
            // Flakes per cubic metre of the fall's box (same height on both): a phone's fewer flakes fill a smaller box as densely.
            float Density(bool desktop) => 5200f * SnowRules.FallShare(desktop) / (SnowRules.FallWidth(46f, desktop) * SnowRules.FallWidth(46f, desktop));
            Assert.AreEqual(Density(true), Density(false), Density(true) * 1e-4f);
            Assert.Less(SnowRules.FallShare(false), .55f, "fewer far flakes to simulate and build every frame");
            Assert.Greater(SnowRules.FallWidth(46f, false), 25f, "the box still reaches past where the veils start (20 m)");
            // Fewer particles in all than the old phone tier (55% of every layer), with more of the close flakes.
            float Particles(float fall, float close) => 5200f * fall + 900f * close;
            Assert.Less(Particles(SnowRules.FallShare(false), SnowRules.CloseShare(false)), Particles(.55f, .55f) * .9f);
            Assert.Greater(SnowRules.CloseShare(false), SnowRules.ParticleShare(false));
        }

        [Test]
        public void PhonesDrawFewerVeilsButKeepMostOfTheHaze()
        {
            // Blended pixels go with how many veils are alive (6 s life / interval); the haze with that times their opacity.
            float Fill(bool desktop) => 6f / SnowRules.VeilInterval(desktop);
            float Haze(bool desktop) => Fill(desktop) * SnowRules.VeilPeak(desktop);
            Assert.LessOrEqual(Fill(false), Fill(true) * .7f);
            Assert.GreaterOrEqual(Haze(false), Haze(true) * .8f);
        }

        [TestCase(0, false, 1, 512)]
        [TestCase(1, false, 2, 1024)]
        [TestCase(2, false, 4, 2048)]
        [TestCase(0, true, 1, 512)]
        [TestCase(1, true, 1, 2048)]
        [TestCase(2, true, 4, 2048)]
        public void PhonesAtMediumDrawOneBiggerShadowCascade(int shadows, bool phone, int cascades, int resolution)
        {
            Assert.AreEqual(cascades, PlayerSettingsData.ShadowCascades(shadows, phone));
            Assert.AreEqual(resolution, PlayerSettingsData.ShadowResolution(shadows, phone));
        }

        [Test]
        public void DetroitDrawsTwoMoonCascadesAtHighOnPc()
        {
            Assert.AreEqual(2, PlayerSettingsData.ShadowCascades(2, false, "DetroitNeighborhood"));
            Assert.AreEqual(4, PlayerSettingsData.ShadowCascades(2, false, "WhiteParty"), "other maps keep High's four");
            Assert.AreEqual(4, PlayerSettingsData.ShadowCascades(2, false, null), "no map loaded: the tier's own");
            Assert.AreEqual(4, PlayerSettingsData.ShadowCascades(2, true, "DetroitNeighborhood"), "phones keep their own");
            Assert.AreEqual(2, PlayerSettingsData.ShadowCascades(1, false, "DetroitNeighborhood"), "Medium is two already");
            Assert.AreEqual(1, PlayerSettingsData.ShadowCascades(0, false, "DetroitNeighborhood"));
            Assert.AreEqual(2048, PlayerSettingsData.ShadowResolution(2, false), "the map stays as big");
        }
    }
}
