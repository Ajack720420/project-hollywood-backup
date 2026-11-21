using System;
using NUnit.Framework;
using ProjectHollywood.Gameplay;

namespace ProjectHollywood.Headless.Tests
{
    /// <summary>When the night mist hides a static piece completely, or deeply enough to skip High's normals prepass (FogDetailCulling).</summary>
    public sealed class FogCullRulesTests
    {
        const float Outdoors = .026f;   // Detroit and the After-Party's exp2 mist
        const float Indoors = .006f;    // NightLightingRules.Indoor
        static float Ppr => FogCullRules.PixelsPerRadian(60f);

        [Test]
        public void MistLetsLessThroughFurtherAway()
        {
            Assert.AreEqual(1.0, FogCullRules.Transmittance(0, Outdoors), 1e-9);
            double last = 1;
            for (int d = 5; d <= 120; d += 5)
            {
                double t = FogCullRules.Transmittance(d, Outdoors);
                Assert.Less(t, last);
                last = t;
            }
            // The far clip sits where the mist is opaque (NightLightingRules.FarClip: OpaqueFog 2.8 / density).
            Assert.Less(FogCullRules.Transmittance(2.8 / Outdoors, Outdoors), .001);
        }

        [Test]
        public void AtItsCullDepthAPieceIsUnderAPixelOfDifference()
        {
            foreach (float size in new[] { .1f, .5f, 1f, 4f, 16f })
            {
                float depth = FogCullRules.CullDepth(size, Outdoors, Ppr);
                Assert.IsFalse(float.IsInfinity(depth), $"{size} m");
                double seen = size * Ppr / depth * FogCullRules.Transmittance(depth, Outdoors);
                Assert.AreEqual(FogCullRules.VisiblePixels, seen, .01, $"{size} m at {depth:0.0} m");
            }
        }

        [Test]
        public void BiggerPiecesStayLongerAndNothingNearGoes()
        {
            float last = 0f;
            for (int c = 0; c < FogCullRules.ClassCount; c++)
            {
                float depth = FogCullRules.CullDepth(FogCullRules.ClassSize(c), Outdoors, Ppr);
                Assert.Greater(depth, last);
                last = depth;
            }
            // Outdoors: a 25 cm piece is still drawn at 40 m, a 2 m one at 60 m; past 95 m nothing up to 32 m remains.
            Assert.Greater(FogCullRules.CullDepth(.25f, Outdoors, Ppr), 40f);
            Assert.Greater(FogCullRules.CullDepth(2f, Outdoors, Ppr), 60f);
            Assert.Less(FogCullRules.CullDepth(FogCullRules.LargestSize, Outdoors, Ppr), 95f);
        }

        [Test]
        public void IndoorsTheThinHazeKeepsEverythingButSpecks()
        {
            // Indoors the haze is thin: a 50 cm piece is drawn past 150 m and a 4 m one past 250 m (rooms are far shorter).
            Assert.Greater(FogCullRules.CullDepth(.5f, Indoors, Ppr), 150f);
            Assert.Greater(FogCullRules.CullDepth(4f, Indoors, Ppr), 250f);
            Assert.IsTrue(float.IsPositiveInfinity(FogCullRules.CullDepth(1f, 0f, Ppr)), "no mist, no culling");
            Assert.IsTrue(float.IsPositiveInfinity(FogCullRules.CullDepth(FogCullRules.LargestSize * 2f, Outdoors, Ppr)), "big pieces are the far clip's");
        }

        [Test]
        public void APieceIsJudgedAtLeastAsBigAsItIs()
        {
            foreach (float size in new[] { .01f, .07f, .3f, 1f, 1.5f, 7.9f, 31f })
            {
                int c = FogCullRules.SizeClass(size);
                Assert.GreaterOrEqual(FogCullRules.ClassSize(c), size * .9999f, $"{size} m");
                Assert.Less(c, FogCullRules.ClassCount);
            }
            for (int c = 0; c < FogCullRules.ClassCount; c++) Assert.AreEqual(c, FogCullRules.SizeClass(FogCullRules.ClassSize(c)));
        }

        [Test]
        public void PiecesBesideOrBehindTheCameraAreNeverSkipped()
        {
            Assert.IsFalse(FogCullRules.Hidden(-5f, 1f, 0f, 1.7f));
            Assert.IsFalse(FogCullRules.Hidden(0f, 0f, 0f, 1.7f));
            Assert.IsTrue(FogCullRules.Hidden(100f, 60f, 1f, 1.7f));
            // Judged a little nearer than it is, since it is re-judged only every few frames.
            Assert.IsFalse(FogCullRules.Hidden(65f, 60f, 1f, 1.7f));
        }

        [Test]
        public void PiecesThatCouldStandAgainstTheSkyStay()
        {
            // A roof or treetop above the eye can be silhouetted against the sky, which is darker than the mist.
            Assert.IsFalse(FogCullRules.Hidden(100f, 60f, 6f, 1.7f));
            Assert.IsFalse(FogCullRules.Hidden(100f, 60f, 1.7f, 1.7f));
            // From a balcony the same roof is seen against the fogged street below.
            Assert.IsTrue(FogCullRules.Hidden(100f, 60f, 6f, 7f));
        }

        [Test]
        public void AWiderViewSkipsSooner()
        {
            Assert.Less(FogCullRules.CullDepth(1f, Outdoors, FogCullRules.PixelsPerRadian(90f)),
                FogCullRules.CullDepth(1f, Outdoors, FogCullRules.PixelsPerRadian(50f)));
        }

        [Test]
        public void OnlyPiecesDeepInTheMistSkipTheNormalsPrepass()
        {
            float depth = FogCullRules.PrepassDepth(Outdoors);
            // There the mist leaves a piece the prepass share of its colour; outdoors that is about 67 m, inside the far clip.
            Assert.AreEqual(FogCullRules.PrepassTransmittance, FogCullRules.Transmittance(depth, Outdoors), 1e-4);
            Assert.That(depth, Is.InRange(60f, 75f));
            // Judged a little nearer than it is, like the culling; nothing level with or behind the camera.
            Assert.IsFalse(FogCullRules.SkipsPrepass(depth, depth));
            Assert.IsTrue(FogCullRules.SkipsPrepass(depth / FogCullRules.StaleMargin + .1f, depth));
            Assert.IsFalse(FogCullRules.SkipsPrepass(-5f, depth));
            // Indoors the haze is thin: nothing a room holds skips it, and clear air never does.
            Assert.Greater(FogCullRules.PrepassDepth(Indoors), 250f);
            Assert.IsTrue(float.IsPositiveInfinity(FogCullRules.PrepassDepth(0f)));
        }

        [Test]
        public void ThePrepassSkipNeedsNoEyeRuleSinceThePieceStillDraws()
        {
            // A rooftop far up the street keeps its silhouette (it is not culled) but loses its prepass draw.
            float depth = FogCullRules.PrepassDepth(Outdoors);
            Assert.IsFalse(FogCullRules.Hidden(100f, 60f, 6f, 1.7f), "still drawn");
            Assert.IsTrue(FogCullRules.SkipsPrepass(100f, depth), "but without its prepass draw");
        }
    }
}
