using NUnit.Framework;
using ProjectHollywood.Gameplay;

namespace ProjectHollywood.Headless.Tests
{
    /// <summary>
    /// The blood layer and the weight of a landed melee blow (BloodRules): only the axe bleeds, heavier blows hold and
    /// knock further, wounds drip faster the worse they are, pools only spread, and the screen blood fades on time.
    /// The Unity-side twin (Editor/BloodAndMeleeFeelTests) also runs a real axe fight.
    /// </summary>
    public sealed class BloodRulesHeadlessTests
    {
        [Test]
        public void OnlyTheAxeBleeds()
        {
            Assert.IsTrue(BloodRules.Bleeds(ImpactEffectKind.AxeHit));
            Assert.IsTrue(BloodRules.Bleeds(ImpactEffectKind.Elimination));
            Assert.IsFalse(BloodRules.Bleeds(ImpactEffectKind.BatStun));
            Assert.IsFalse(BloodRules.Bleeds(ImpactEffectKind.OilSplash));
            Assert.Greater(BloodRules.DropletCount(ImpactEffectKind.Elimination), BloodRules.DropletCount(ImpactEffectKind.AxeHit));
            Assert.AreEqual(0, BloodRules.SplatCount(ImpactEffectKind.SpatulaSmack));
            Assert.Less(BloodRules.DecalBudget(false), BloodRules.DecalBudget(true), "phones keep fewer marks");
        }

        [Test]
        public void TheHitStopIsABeatAndTheRecoilSpringsBack()
        {
            foreach (ImpactEffectKind kind in System.Enum.GetValues(typeof(ImpactEffectKind)))
            {
                Assert.That(BloodRules.HitStopSeconds(kind), Is.InRange(0f, .15f), kind.ToString());
                Assert.That(BloodRules.RecoilDistance(kind), Is.InRange(0f, .3f), kind.ToString());
            }
            Assert.Greater(BloodRules.HitStopSeconds(ImpactEffectKind.Elimination), BloodRules.HitStopSeconds(ImpactEffectKind.AxeHit));
            Assert.AreEqual(0f, BloodRules.RecoilCurve(0f));
            Assert.AreEqual(1f, BloodRules.RecoilCurve(.06f), .02f);
            Assert.AreEqual(0f, BloodRules.RecoilCurve(.45f), 1e-4);
        }

        [Test]
        public void WoundsAndPools()
        {
            Assert.AreEqual(0f, BloodRules.DripInterval(1f));
            Assert.Less(BloodRules.DripInterval(.2f), BloodRules.DripInterval(.8f));
            float last = 0f;
            for (float age = 0f; age <= 8f; age += .25f)
            {
                float r = BloodRules.PoolRadius(age, 1f, BloodRules.PoolGrowSeconds);
                Assert.GreaterOrEqual(r, last); last = r;
            }
            Assert.AreEqual(1f, last, 1e-4);
        }

        [Test]
        public void ScreenBloodSplashesHoldsAndFades()
        {
            Assert.AreEqual(0f, BloodRules.ScreenBloodAlpha(-.01f, .9f));
            Assert.AreEqual(.9f, BloodRules.ScreenBloodAlpha(.2f, .9f), 1e-5);
            Assert.Less(BloodRules.ScreenBloodAlpha(2f, .9f), .9f);
            Assert.AreEqual(0f, BloodRules.ScreenBloodAlpha(BloodRules.ScreenBloodSeconds, .9f));
        }

        [Test]
        public void StepsInAPoolLeaveFadingPrints()
        {
            Assert.AreEqual(0, BloodRules.FootprintLevel(BloodRules.FootprintSteps));
            Assert.AreEqual(3, BloodRules.FootprintLevel(1));
            Assert.AreEqual(3, BloodRules.FootprintLevel(0), "clamped");
            for (int s = BloodRules.FootprintSteps; s > 1; s--) Assert.LessOrEqual(BloodRules.FootprintLevel(s), BloodRules.FootprintLevel(s - 1));
            Assert.That(BloodRules.StrideLength(1.4f), Is.InRange(.55f, .8f), "a walking step");
            Assert.That(BloodRules.StrideLength(6.5f), Is.InRange(.9f, 1.2f), "a running stride");
            Assert.IsTrue(BloodRules.StepsIn(.5f, 0f, 1f, true, 0f));
            Assert.IsFalse(BloodRules.StepsIn(.9f, 0f, 1f, true, 0f), "the thin rim of a pool");
            Assert.IsTrue(BloodRules.StepsIn(.1f, 0f, .4f, false, 30f), "the middle of a splatter");
            Assert.IsFalse(BloodRules.StepsIn(.1f, 0f, .4f, false, BloodRules.WetSeconds), "dry by now");
            Assert.IsFalse(BloodRules.StepsIn(.1f, -1f, 1f, true, 0f), "upstairs over a pool");
        }
    }
}
