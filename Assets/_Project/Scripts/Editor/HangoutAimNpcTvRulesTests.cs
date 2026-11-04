#if UNITY_EDITOR
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using UnityEngine;

namespace ProjectHollywood.Editor.Tests
{
    /// <summary>Hangout TV typing and size, shooting the party crowd, and aiming down sights (all pure rules).</summary>
    public sealed class HangoutAimNpcTvRulesTests
    {
        // ------------------------------------------------------------------ TV: quick sites, size, typing
        [Test]
        public void GoogleIsOneOfTheQuickSites()
        {
            CollectionAssert.Contains(HangoutTvRules.QuickSiteNames, "GOOGLE");
            int i = System.Array.IndexOf(HangoutTvRules.QuickSiteNames, "GOOGLE");
            Assert.IsTrue(HangoutTvRules.CleanUrl(HangoutTvRules.QuickSites[i], out var url));
            Assert.AreEqual("google.com", HangoutTvRules.SiteName(url));
        }

        [Test]
        public void TvSizesGrowAndWrapAndStayInRange()
        {
            Assert.AreEqual(1f, HangoutTvRules.SizeScale(0));
            for (int i = 1; i < HangoutTvRules.SizeScales.Length; i++)
                Assert.Greater(HangoutTvRules.SizeScale(i), HangoutTvRules.SizeScale(i - 1), "each step is bigger");
            Assert.AreEqual(HangoutTvRules.SizeScales.Length, HangoutTvRules.SizeNames.Length);
            int size = 0;
            for (int i = 0; i < HangoutTvRules.SizeScales.Length; i++) size = HangoutTvRules.NextSize(size);
            Assert.AreEqual(0, size, "the SIZE button wraps back to normal");
            Assert.AreEqual(0, HangoutTvRules.ClampSize(-5));
            Assert.AreEqual(HangoutTvRules.SizeScales.Length - 1, HangoutTvRules.ClampSize(250), "a junk size from the network can't index past the end");
            Assert.Greater(HangoutTvRules.MoveDistanceFor(3), HangoutTvRules.MoveDistanceFor(0), "a bigger TV is put further off");
            Assert.AreEqual(HangoutTvRules.MoveDistance, HangoutTvRules.MoveDistanceFor(0));
        }

        [Test]
        public void TheTvSizeIsPartOfItsReplicatedState()
        {
            var a = new HangoutTvState { placed = true, size = 0 };
            var b = a; b.size = 2;
            Assert.AreNotEqual(a, b, "a size change is a state change, so every peer is told");
            Assert.AreNotEqual(a.GetHashCode(), b.GetHashCode());
            Assert.AreEqual(2, HangoutTvRules.NewPage(b, 7, 1.0).size, "loading a new page keeps the size");
        }

        [Test]
        public void TypedTextIsEscapedIntoTheScriptWhateverItHolds()
        {
            // Built from char codes: quotes, a backslash, a script end tag, a line break, U+2028 and non-ASCII letters.
            string nasty = "he said " + (char)34 + "hi" + (char)34 + (char)92 + " and </script>" + (char)10 + (char)0x2028 + " " + (char)0xe9 + (char)0x65e5;
            string js = HangoutTvRules.TypeScript(nasty, true);
            StringAssert.DoesNotContain("\n", js, "one line, so no raw line break can end the script early");
            StringAssert.DoesNotContain("</script>", js);
            StringAssert.Contains("\\\"hi\\\"", js);
            StringAssert.Contains("\\u00e9", js);
            StringAssert.Contains(",true)", js, "GO presses Enter");
            StringAssert.Contains(",false)", HangoutTvRules.TypeScript("x", false), "DONE only fills the box");
            Assert.AreEqual("\"\"", HangoutTvRules.JsString(null));
        }

        // ------------------------------------------------------------------ the party crowd can be shot
        [Test]
        public void TheDownMaskSetsAndClearsEachPersonAlone()
        {
            var mask = new HangoutNpcMask();
            Assert.IsFalse(mask.Any);
            foreach (int i in new[] { 0, 1, 63, 64, 130, 255 }) mask = mask.With(i, true);
            foreach (int i in new[] { 0, 1, 63, 64, 130, 255 }) Assert.IsTrue(mask.Get(i), "down " + i);
            Assert.IsFalse(mask.Get(2)); Assert.IsFalse(mask.Get(65)); Assert.IsFalse(mask.Get(254));
            mask = mask.With(64, false);
            Assert.IsFalse(mask.Get(64)); Assert.IsTrue(mask.Get(63)); Assert.IsTrue(mask.Get(130));
            Assert.AreEqual(mask, mask.With(300, true), "an index past the end is ignored");
            Assert.IsFalse(mask.Get(-1));
        }

        [Test]
        public void ABulletHitsAStandingPersonAndMissesBesideOrBehindOrAbove()
        {
            var feet = new Vector3(0f, 0f, 10f);
            Vector3 eye = new Vector3(0f, 1.4f, 0f);
            float chest = HangoutNpcRules.RayDistance(eye, Vector3.forward, 50f, feet);
            Assert.That(chest, Is.InRange(9.4f, 10f), "straight at the chest enters about 10 m - their radius away");
            Assert.AreEqual(-1f, HangoutNpcRules.RayDistance(eye, Vector3.forward, 50f, new Vector3(1.5f, 0f, 10f)), "wide of them");
            Assert.AreEqual(-1f, HangoutNpcRules.RayDistance(eye, -Vector3.forward, 50f, feet), "shooting the other way");
            Assert.AreEqual(-1f, HangoutNpcRules.RayDistance(eye, Vector3.forward, 5f, feet), "out of range");
            Assert.AreEqual(-1f, HangoutNpcRules.RayDistance(new Vector3(0f, 3f, 0f), Vector3.forward, 50f, feet), "over their head");
            // 0.40 m off their middle at 10 m: just outside their 0.36 m radius, but inside it plus the bullet's own 0.06 m.
            var grazing = new Vector3(.04f, 0f, 1f);
            Assert.AreEqual(-1f, HangoutNpcRules.RayDistance(new Vector3(0f, 1.0f, 0f), grazing, 50f, feet, 0f), "a hairline bullet passes by");
            Assert.GreaterOrEqual(HangoutNpcRules.RayDistance(new Vector3(0f, 1.0f, 0f), grazing, 50f, feet, .06f), 0f, "the bullet's thickness catches a graze");
            Assert.AreEqual(-1f, HangoutNpcRules.RayDistance(eye, Vector3.zero, 50f, feet), "no direction");
        }

        [Test]
        public void AShotGoesToTheNearestPersonInTheWay()
        {
            var feet = new System.Collections.Generic.List<Vector3> { new Vector3(0f, 0f, 20f), new Vector3(0f, 0f, 8f), new Vector3(3f, 0f, 5f) };
            Vector3 eye = new Vector3(0f, 1.4f, 0f);
            int hit = HangoutNpcRules.FirstHit(eye, Vector3.forward, 40f, feet, null, 0f, out float distance);
            Assert.AreEqual(1, hit, "the one at 8 m, not the one behind them");
            Assert.Less(distance, 8f);
            hit = HangoutNpcRules.FirstHit(eye, Vector3.forward, 40f, feet, i => i != 1, 0f, out distance);
            Assert.AreEqual(0, hit, "someone already down is skipped, so the next person is hit");
            hit = HangoutNpcRules.FirstHit(eye, Vector3.forward, 6f, feet, null, 0f, out distance);
            Assert.AreEqual(-1, hit, "a wall at 6 m stops the bullet before them");
        }

        [Test]
        public void ThePersonFallsAwayFromTheShooter()
        {
            Assert.AreEqual("death_back", HangoutNpcRules.DeathClip(new Vector3(0f, 0f, 5f)), "shot from the front, they fall back");
            Assert.AreEqual("death_fwd", HangoutNpcRules.DeathClip(new Vector3(0f, 0f, -5f)), "shot from behind, they fall forward");
            Assert.AreEqual("death_left", HangoutNpcRules.DeathClip(new Vector3(5f, 0f, 1f)));
            Assert.AreEqual("death_right", HangoutNpcRules.DeathClip(new Vector3(-5f, 0f, 1f)));
            Assert.AreEqual(0f, HangoutNpcRules.FallProgress(0f));
            Assert.AreEqual(1f, HangoutNpcRules.FallProgress(99f));
            Assert.Greater(HangoutNpcRules.DownSeconds, HangoutNpcRules.FallSeconds);
        }

        // ------------------------------------------------------------------ aiming down sights
        [Test]
        public void AimingZoomsPullsInSlowsTheLookAndTightensTheShot()
        {
            foreach (var gun in new[] { HangoutGun.Pistol, HangoutGun.Smg, HangoutGun.Shotgun })
            {
                Assert.Less(HangoutAimRules.ZoomFactor(gun), 1f, gun + " zooms in");
                Assert.AreEqual(1f, HangoutAimRules.FovScale(gun, 0f));
                Assert.AreEqual(HangoutAimRules.ZoomFactor(gun), HangoutAimRules.FovScale(gun, 1f), 1e-4f);
            }
            Assert.AreEqual(1f, HangoutAimRules.ZoomFactor(HangoutGun.Fists), "fists have nothing to aim");
            Assert.AreEqual(1f, HangoutAimRules.BoomScale(0f));
            Assert.Less(HangoutAimRules.BoomScale(1f), 1f);
            Assert.AreEqual(1f, HangoutAimRules.LookMultiplier(0f, false));
            Assert.AreEqual(HangoutAimRules.AimedLookScale, HangoutAimRules.LookMultiplier(1f, false), 1e-4f);
            Assert.Less(HangoutAimRules.LookMultiplier(1f, true), HangoutAimRules.LookMultiplier(1f, false), "a target slows the stick further");
            Assert.AreEqual(1f, HangoutAimRules.SpreadScale(false));
            Assert.Less(HangoutAimRules.SpreadScale(true, HangoutGun.Smg), 1f);
            Assert.Less(HangoutAimRules.SpreadScale(true, HangoutGun.Smg), HangoutAimRules.SpreadScale(true, HangoutGun.Shotgun), "the shotgun stays wide");
        }

        [Test]
        public void TheAimBlendEasesInAndOutAndNeverOvershoots()
        {
            float blend = 0f;
            for (int i = 0; i < 100 && blend < 1f; i++) blend = HangoutAimRules.Step(blend, true, 1f / 60f);
            Assert.AreEqual(1f, blend, "fully aimed after a fraction of a second");
            Assert.Less(HangoutAimRules.Step(0f, true, 1f / 60f), 1f, "it eases rather than snapping");
            for (int i = 0; i < 100 && blend > 0f; i++) blend = HangoutAimRules.Step(blend, false, 1f / 60f);
            Assert.AreEqual(0f, blend);
            Assert.AreEqual(.5f, HangoutAimRules.Step(.5f, true, 0f), "no time passes, nothing moves");
        }

        [Test]
        public void ThePadGetsAimAssistThatGrowsWhenAimedAndAMouseGetsNone()
        {
            Assert.AreEqual(0f, HangoutAimRules.AssistDegrees(false, false, true), "a mouse is exact");
            Assert.Greater(HangoutAimRules.AssistDegrees(false, true, false), 0f);
            Assert.Greater(HangoutAimRules.AssistDegrees(false, true, true), HangoutAimRules.AssistDegrees(false, true, false), "aimed down sights, the pad pulls harder");
            Assert.AreEqual(HangoutAimRules.TouchAssistDegrees, HangoutAimRules.AssistDegrees(true, false, false));
            Assert.AreEqual(ProjectHollywood.Player.HangoutTouchRules.TouchAssistDegrees, HangoutAimRules.TouchAssistDegrees, "the two copies of the touch value agree");
            Assert.IsTrue(HangoutAimRules.OnTarget(2f, 10f));
            Assert.IsFalse(HangoutAimRules.OnTarget(20f, 10f), "far from the crosshair");
            Assert.IsFalse(HangoutAimRules.OnTarget(2f, 100f), "too far to care");
            Assert.Less(HangoutAimRules.ReticleScale(1f), HangoutAimRules.ReticleScale(0f), "the crosshair tightens when aimed");
        }

        [Test]
        public void TheGunHintTellsPadPlayersHowToAim()
        {
            StringAssert.Contains("LT aim", HangoutGunRules.Hint(HangoutGun.Pistol, true, false));
            StringAssert.Contains("RIGHT CLICK aim", HangoutGunRules.Hint(HangoutGun.Pistol, false, false));
        }
    }
}
#endif
