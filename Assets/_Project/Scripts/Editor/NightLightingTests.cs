#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Config;
using ProjectHollywood.Editor.Expansion;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.TestTools;

namespace ProjectHollywood.Editor.Tests
{
    // Night lighting (NightLightingRules): what counts as indoors, which lamps glow, and how a glow follows its lamp.
    public sealed class NightLightingRulesTests
    {
        [Test]
        public void IndoorsNeedsACeilingAroundTheViewAndWallsOnMostSides()
        {
            Assert.IsTrue(NightLightingRules.IsIndoors(5, 8));
            Assert.IsTrue(NightLightingRules.IsIndoors(NightLightingRules.CeilingsForIndoors, NightLightingRules.WallsForIndoors));
            Assert.IsFalse(NightLightingRules.IsIndoors(NightLightingRules.CeilingsForIndoors - 1, 8), "an eave or a porch roof is not a room");
            Assert.IsFalse(NightLightingRules.IsIndoors(5, NightLightingRules.WallsForIndoors - 1), "a carport is not a room");
            Assert.IsFalse(NightLightingRules.IsIndoors(0, 8), "a street between houses is outdoors");
        }

        [Test]
        public void OutdoorFixturesGlowAndOnlyStreetLampsGetShafts()
        {
            Assert.IsTrue(NightLightingRules.GlowFor("Light source") is { shaft: true }, "street lamps glow and get a shaft");
            Assert.IsTrue(NightLightingRules.GlowFor("Lot_03_CraftsmanFrame porch practical") is { shaft: false }, "porch lights glow");
            Assert.IsNotNull(NightLightingRules.GlowFor("Estate wall lantern"));
            Assert.IsNull(NightLightingRules.GlowFor("Great hall opal pendant illumination"), "interior pendants do not");
            Assert.IsNull(NightLightingRules.GlowFor("Soft indirect room fill A"));
            Assert.IsNull(NightLightingRules.GlowFor(null));
        }

        [Test]
        public void StreetLampsAreStrongestAndOtherFixturesALittleStronger()
        {
            var street = NightLightingRules.GlowFor("Light source").Value;
            Assert.AreEqual(12f * 2.5f, NightLightingRules.DressedIntensity(street, 12f), 1e-4f);
            var porch = NightLightingRules.GlowFor("Lot_03_CraftsmanFrame porch practical").Value;
            Assert.AreEqual(.85f * 1.3f, NightLightingRules.DressedIntensity(porch, .85f), 1e-5f, "porch lights a little stronger");
            foreach (var style in NightLightingRules.Glows)
                Assert.LessOrEqual(NightLightingRules.DressedIntensity(style, 1f), NightLightingRules.DressedIntensity(street, 1f), style.name);
        }

        // The moonlit balance on Detroit's authored night (sky ambient .16/.21/.31 at the default Brightness 2.5, moon .4
        // from 32 degrees up, colour .62/.74/1): open ground ends up about as bright as before, but the moon, which casts
        // shadows, now gives most of it instead of a fifth.
        [Test]
        public void TheMoonCarriesTheOutdoorLightAndTheOpenStreetStaysAsBright()
        {
            float Luma(Color c) => .2126f * c.r + .7152f * c.g + .0722f * c.b;
            float sky = Luma(new Color(.16f, .21f, .31f)) * 2.5f, moon = .4f * Mathf.Sin(32f * Mathf.Deg2Rad) * Luma(new Color(.62f, .74f, 1f));
            float before = sky + moon * 1.3f;
            float ambient = sky * NightLightingRules.OutdoorAmbient.x, moonlight = moon * NightLightingRules.MoonGain;
            Assert.AreEqual(before, ambient + moonlight, before * .15f, "the open street stays about as bright");
            Assert.Greater(moonlight / (ambient + moonlight), .5f, "the moon gives most of the light, so its shadows read");
            Assert.AreEqual(1f, NightLightingRules.MoonShadowStrength, "solid moon shadows: a stronger moon must not shine through walls");
        }

        [Test]
        public void OnlyTheWetStreetSurfacesMirrorTheLamps()
        {
            Assert.IsTrue(NightLightingRules.IsWetRoad("ImgGenFlint_WeatheredAsphalt_Asphalt_Street_V0_4mUV"), "Detroit and After-Party streets");
            Assert.IsTrue(NightLightingRules.IsWetRoad("WP_Asphalt"), "the White Party's slushy carriageways");
            Assert.IsTrue(NightLightingRules.IsWetRoad("WP_Asphalt (Instance)"));
            Assert.IsFalse(NightLightingRules.IsWetRoad("WP_CourtAsphalt"), "not the basketball court");
            Assert.IsFalse(NightLightingRules.IsWetRoad("ImgGenFlint_WeatheredAsphalt_Asphalt_Drive_V0_4mUV"), "not driveways");
            Assert.IsFalse(NightLightingRules.IsWetRoad(null));
            Assert.AreEqual(30f, NightLightingRules.ReflectedIntensity(30f), "a Detroit street lamp reflects with its own light");
            Assert.AreEqual(NightLightingRules.ReflectionFloor, NightLightingRules.ReflectedIntensity(5f), "a weak lamp's head still shows in the road");
        }

        [Test]
        public void TheDispensaryIsIndoorsThoughItsCeilingHasNoCollision()
        {
            var zones = NightLightingRules.IndoorZones(AfterPartyLayout.Scene);
            Assert.AreEqual(1, zones.Length);
            Assert.IsTrue(zones[0].Contains(AfterPartyLayout.Dispensary(-4.5f, 1.65f, -9f)), "the sales floor");
            Assert.IsTrue(zones[0].Contains(AfterPartyLayout.Dispensary(-17.8f, 1.6f, -20.1f)), "the vault");
            Assert.IsFalse(zones[0].Contains(AfterPartyLayout.Dispensary(-4f, 1.7f, 9f)), "the storefront outside");
            Assert.IsFalse(zones[0].Contains(AfterPartyLayout.Dispensary(-6f, 7f, -10f)), "over the roof");
            Assert.AreEqual(0, NightLightingRules.IndoorZones("DetroitNeighborhood").Length, "Detroit's ceilings all collide");
        }

        [Test]
        public void TheDrawDistanceEndsWhereTheMistIsOpaque()
        {
            Assert.AreEqual(NightLightingRules.MinFar, NightLightingRules.FarClip(.026f, 320f), 1e-3f, "street mist: never nearer than MinFar");
            Assert.AreEqual(NightLightingRules.OpaqueFog / .015f, NightLightingRules.FarClip(.015f, 320f), 1e-3f);
            Assert.AreEqual(320f, NightLightingRules.FarClip(.006f, 320f), 1e-3f, "indoor haze reaches the scene's own distance");
            Assert.AreEqual(320f, NightLightingRules.FarClip(0f, 320f), "no fog, no change");
            Assert.Less(Mathf.Exp(-Mathf.Pow(.026f * NightLightingRules.MinFar, 2f)), .001f, "at MinFar the street mist is opaque");
        }

        [Test]
        public void AGlowFollowsItsLamp()
        {
            Assert.AreEqual(1f, NightLightingRules.Level(true, 12f, 12f), 1e-5f);
            Assert.AreEqual(.05f, NightLightingRules.Level(true, .6f, 12f), 1e-5f, "dimmed with the blackout");
            Assert.AreEqual(0f, NightLightingRules.Level(false, 12f, 12f), "switched off");
            Assert.AreEqual(1.5f, NightLightingRules.Level(true, 100f, 12f), "capped when a lamp is driven brighter");
        }

        [Test]
        public void TheIndoorPaletteIsWarmerAndDimmerThanTheMoonlitSky()
        {
            var indoor = NightLightingRules.Indoor;
            Assert.Greater(indoor.sky.r, indoor.sky.b, "warm, not sky blue");
            Assert.Less(indoor.sky.grayscale, new Color(.16f, .21f, .31f).grayscale, "dimmer than the street's sky ambient");
            Assert.Less(indoor.fogDensity, .026f * .5f, "little haze indoors");
        }
    }

    // Night lighting in a hosted Detroit match: the director dresses the lamps, tells rooms from streets, blends the
    // ambient and fog indoors and back exactly, and its glow dies with the blackout. The graphics presets drive the new
    // shadow cascades and ambient occlusion.
    public sealed partial class ControllerMenuPlayTests
    {
        [UnityTest, Timeout(900000)]
        public IEnumerator NightLightingDressesTheLevelAndFollowsTheBlackout()
        {
            yield return StartExpandedMatch(7931);
            var match = MatchStateNetwork.Instance;
            var diddy = NetworkPlayerCharacter.LocalPlayer;
            diddy.GetComponent<HunterBotController>().enabled = false;
            var director = NightLightingDirector.Instance;
            Assert.IsNotNull(director, "the night lighting director is up in Detroit");
            Assert.GreaterOrEqual(director.HaloCount, 40, "street, porch and estate lamps glow");
            Assert.GreaterOrEqual(director.ShaftCount, 12, "street lamps cast shafts");
            Assert.AreEqual(1f, director.MeanHaloLevel, .02f, "every glow is lit");
            Assert.GreaterOrEqual(director.ReflectionCount, 8, "street lamps beside the wet street are mirrored in it");
            foreach (var light in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (light.type == LightType.Directional && light.isActiveAndEnabled)
                    Assert.AreEqual(NightLightingRules.MoonShadowStrength, light.shadowStrength, 1e-4f, "solid moon shadows");

            // Rooms and streets.
            var m = GameObject.Find(ExpansionMansion.RootName).transform;
            Vector3 street = new Vector3(0f, 1.7f, -14f), foyer = m.TransformPoint(new Vector3(-14.5f, -1.95f, 33f));
            Vector3 dining = ExpansionRestaurant.Local(-6.5f, -1.2f, 1.65f), store = ExpansionStore.Local(13.5f, 2.5f, 1.75f);
            Assert.IsFalse(NightLightingDirector.ProbeIndoors(street), "the street is outdoors");
            Assert.IsTrue(NightLightingDirector.ProbeIndoors(foyer), "the mansion foyer is indoors");
            Assert.IsTrue(NightLightingDirector.ProbeIndoors(dining), "the Combover dining room is indoors");
            Assert.IsTrue(NightLightingDirector.ProbeIndoors(store), "the Wal-Debt sales floor is indoors");

            // Outdoors as authored (times Brightness); indoors the palette; back out exactly.
            var view = new GameObject("Night lighting test view").transform;
            director.viewOverride = view;
            view.position = street; yield return GameSeconds(1.2f);
            Color outdoorSky = RenderSettings.ambientSkyColor; float outdoorFog = RenderSettings.fogDensity;
            float gain = RuntimePlayerSettings.Data.brightness;
            view.position = foyer; yield return GameSeconds(1.2f);
            Assert.AreEqual(1f, GameplayBrightness.IndoorWeight, 1e-4f, "settled indoors");
            AssertColor(NightLightingRules.Indoor.sky * gain, RenderSettings.ambientSkyColor, "the indoor ambient");
            Assert.AreEqual(NightLightingRules.Indoor.fogDensity, RenderSettings.fogDensity, 1e-5f, "the indoor haze");
            view.position = street; yield return GameSeconds(1.2f);
            Assert.AreEqual(0f, GameplayBrightness.IndoorWeight, 1e-4f, "settled outdoors");
            AssertColor(outdoorSky, RenderSettings.ambientSkyColor, "the street ambient is back exactly");
            Assert.AreEqual(outdoorFog, RenderSettings.fogDensity, 1e-6f, "the street mist is back exactly");

            // Static pieces the mist hides are skipped (FogDetailCulling; on every platform since 17 Nov 2026): from the street
            // some go, the minimap's snapshot sees them all, and switched off they all come back.
            Assert.Greater(FogDetailCulling.ListedCount, 1000, "Detroit's static pieces are listed for the mist rule");
            Assert.IsTrue(RuntimePlayerSettings.DecalPassOn, "Detroit's ground mist keeps the decal pass and its depth copy");
            Assert.IsTrue(MoonShadowedCastersProcessor.LastRun.TryGetValue("DetroitNeighborhood", out var moonList), "the moon-shadow list was applied");
            Assert.Greater(moonList.off, 500, "pieces in other casters' moon shadow stop casting");
            Assert.AreEqual(0, moonList.stale, "the moon-shadow list fits the scene");
            int ForcedOff() => Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None).Count(r => r.forceRenderingOff);
            // The rule off first, so whatever else switches renderers off for drawing is counted apart from it.
            FogDetailCulling.Override = false;
            yield return GameSeconds(.3f);
            int offBefore = ForcedOff();
            FogDetailCulling.Override = true;
            try
            {
                view.rotation = Quaternion.identity;
                yield return GameSeconds(.5f);
                int hidden = FogDetailCulling.HiddenCount;
                Assert.Greater(hidden, 100, "pieces far up the misty street are skipped");
                Assert.AreEqual(offBefore + hidden, ForcedOff(), "skipped pieces are only switched off for drawing");
                FogDetailCulling.Suspend(true);
                Assert.AreEqual(offBefore, ForcedOff(), "the minimap snapshot draws everything");
                FogDetailCulling.Suspend(false);
                Assert.AreEqual(offBefore + hidden, ForcedOff());
            }
            finally { FogDetailCulling.Override = null; FogDetailCulling.Suspend(false); }
            FogDetailCulling.Override = false;
            yield return GameSeconds(.3f);
            Assert.AreEqual(0, FogDetailCulling.HiddenCount, "switched off, every piece comes back");
            Assert.AreEqual(offBefore, ForcedOff());
            FogDetailCulling.Override = null;

            // Pieces deep in the mist skip High's normals prepass (forced on here, whatever the preset): they draw from copies
            // of their materials with that pass off, and are back on their own for the minimap's snapshot and once it stops.
            int Copies() => Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Count(r => r.sharedMaterials.Any(m => m != null && m.name.EndsWith("(no normals prepass)")));
            FogDetailCulling.PrepassOverride = true;
            try
            {
                yield return GameSeconds(.5f);
                int skipping = FogDetailCulling.PrepassSkippedCount;
                Assert.Greater(skipping, 100, "pieces far up the misty street skip the normals prepass");
                Assert.AreEqual(skipping, Copies(), "only those pieces draw from the copies");
                FogDetailCulling.Suspend(true);
                Assert.AreEqual(0, Copies(), "the minimap snapshot draws every piece with its own materials");
                FogDetailCulling.Suspend(false);
            }
            finally { FogDetailCulling.PrepassOverride = null; FogDetailCulling.Suspend(false); }
            FogDetailCulling.PrepassOverride = false;
            yield return GameSeconds(.3f);
            Assert.AreEqual(0, FogDetailCulling.PrepassSkippedCount, "switched off, every piece is back on its own materials");
            Assert.AreEqual(0, Copies());
            FogDetailCulling.PrepassOverride = null;

            // The blackout takes the glow and the ambient down with the lamps, and brings them back.
            match.StartPartyEventServer(PartyEvent.Blackout);
            yield return GameSeconds(1.5f);
            Assert.Less(director.MeanHaloLevel, .2f, "the glow dies with the lamps");
            Assert.Less(RenderSettings.ambientSkyColor.grayscale, outdoorSky.grayscale * .6f, "the ambient is down");
            match.PartyEventLeft.Value = .05f;
            yield return Within(() => match.PartyEventNow.Value == PartyEvent.None, 1f);
            yield return GameSeconds(2f);
            Assert.AreEqual(1f, director.MeanHaloLevel, .02f, "the glow is back");
            AssertColor(outdoorSky, RenderSettings.ambientSkyColor, "the ambient is back exactly");
            director.viewOverride = null; Object.Destroy(view.gameObject);

            // Graphics presets: Medium (the default) runs two shadow cascades and ambient occlusion.
            var pipeline = QualitySettings.renderPipeline as UniversalRenderPipelineAsset;
            Assert.IsNotNull(pipeline, "the runtime pipeline clone is in use");
            int shadows = RuntimePlayerSettings.Data.shadows;
            bool phone = !RuntimePlayerSettings.DesktopDisplay;
            Assert.AreEqual(PlayerSettingsData.ShadowCascades(shadows, phone, "DetroitNeighborhood"), pipeline.shadowCascadeCount, "cascades follow the preset");
            // High draws four cascades, but Detroit draws two on PC (PlayerSettingsData.TwoCascadeMaps, 18 Nov 2026).
            string settingsWere = JsonUtility.ToJson(RuntimePlayerSettings.Data);
            try
            {
                RuntimePlayerSettings.Data.SetPreset(2, phone);
                RuntimePlayerSettings.Apply();
                var high = QualitySettings.renderPipeline as UniversalRenderPipelineAsset;
                Assert.AreEqual(phone ? 4 : 2, high.shadowCascadeCount, "High on Detroit: two moon cascades on PC");
                Assert.AreEqual(4, PlayerSettingsData.ShadowCascades(2, false, "WhiteParty"), "other maps keep High's four");
            }
            finally { JsonUtility.FromJsonOverwrite(settingsWere, RuntimePlayerSettings.Data); RuntimePlayerSettings.Apply(); }
            pipeline = QualitySettings.renderPipeline as UniversalRenderPipelineAsset;
            Assert.AreEqual(PlayerSettingsData.ShadowCascades(shadows, phone, "DetroitNeighborhood"), pipeline.shadowCascadeCount, "back to the preset's cascades");
            Assert.IsTrue(pipeline.supportsSoftShadows, "soft shadows");
            Assert.IsTrue(pipeline.rendererDataList[0].TryGetRendererFeature(out ScreenSpaceAmbientOcclusion ao), "the renderer has ambient occlusion");
            Assert.AreEqual(shadows > 0, ao.isActive, "ambient occlusion follows the preset");
            Assert.AreEqual(RenderingMode.ForwardPlus, ((UniversalRendererData)pipeline.rendererDataList[0]).renderingMode, "Forward+: no per-object light cap");
        }

        static void AssertColor(Color expected, Color actual, string what)
        {
            Assert.AreEqual(expected.r, actual.r, 2e-3f, what + " (r)");
            Assert.AreEqual(expected.g, actual.g, 2e-3f, what + " (g)");
            Assert.AreEqual(expected.b, actual.b, 2e-3f, what + " (b)");
        }
    }
}
#endif
