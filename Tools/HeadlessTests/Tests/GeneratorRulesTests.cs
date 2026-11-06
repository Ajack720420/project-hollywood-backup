using NUnit.Framework;
using ProjectHollywood.Gameplay;
using UnityEngine;

namespace ProjectHollywood.Headless.Tests
{
    // The camp generator (GeneratorRules): Diddy's power cut and the guests' crank back to life.
    public class GeneratorRulesTests
    {
        [TearDown] public void Reset() { GeneratorRules.PowerOut = false; MapLandmarks.ActiveScene = null; }

        [Test]
        public void CrankingTakesSevenSecondsAndWalkingAwayLosesItSlowly()
        {
            float p = 0f;
            for (int i = 0; i < 69; i++) p = GeneratorRules.Progress(p, .1f, true);
            Assert.Less(p, 1f, "not quite there at 6.9 s");
            p = GeneratorRules.Progress(p, .1f, true);
            Assert.AreEqual(1f, p, 1e-4f, "done at 7 s");
            float half = .5f, after = GeneratorRules.Progress(half, 1f, false);
            Assert.Less(after, half); Assert.Greater(after, .4f, "a step away doesn't lose much");
            Assert.AreEqual(0f, GeneratorRules.Progress(0f, 5f, false));
        }

        [Test]
        public void EveryPullOfTheCordIsHeard()
        {
            int beats = 0; float p = 0f;
            while (p < 1f) { float before = p; p = GeneratorRules.Progress(p, .05f, true); if (GeneratorRules.CrankBeat(before, p)) beats++; }
            // A pull at the start and one every 1.5 s of the 7 s crank.
            Assert.AreEqual(1 + Mathf.FloorToInt(GeneratorRules.RestartSeconds / GeneratorRules.CrankNoiseEverySeconds), beats);
            Assert.IsFalse(GeneratorRules.CrankBeat(.5f, .4f), "progress running down makes no noise");
        }

        [Test]
        public void ThePromptsSayWhatToDo()
        {
            StringAssert.Contains("Cut The Power", GeneratorRules.DiddyPrompt(false, 0f, 0f, true));
            StringAssert.Contains("Backup In 42s", GeneratorRules.DiddyPrompt(true, 41.2f, 0f, false));
            StringAssert.Contains("Again In 30s", GeneratorRules.DiddyPrompt(false, 0f, 29.5f, false));
            Assert.AreEqual(string.Empty, GeneratorRules.GuestPrompt(false, 0f, false, false), "nothing to do with the lights on");
            StringAssert.Contains("Restart The Generator", GeneratorRules.GuestPrompt(true, 0f, false, false));
            StringAssert.Contains("50%", GeneratorRules.GuestPrompt(true, .5f, true, false));
            StringAssert.Contains("Someone's Cranking", GeneratorRules.GuestPrompt(true, .2f, false, true));
            StringAssert.Contains("JALEN", GeneratorRules.BackLine("JALEN"));
            StringAssert.Contains("BACKUP", GeneratorRules.BackLine(null));
        }

        [Test]
        public void InTheDarkGuestsAreSlowOutdoorsButNotIndoorsAndNeverOnOtherMaps()
        {
            var lake = MapLandmarks.CristalLake;
            var trail = CristalLakeLayout.Trail(200f);
            var lodge = new Vector3(0f, CristalLakeLayout.LodgeFloor, 75f);
            Assert.AreEqual(1f, lake.GuestSpeedAt(trail), "lit trail");
            GeneratorRules.PowerOut = true;
            Assert.AreEqual(GeneratorRules.DarkGuestSpeed, lake.GuestSpeedAt(trail), "the trail in the dark");
            Assert.AreEqual(GeneratorRules.DarkGuestSpeed, lake.GuestSpeedAt(new Vector3(0f, 0f, 58f)), "the party lawn in the dark");
            Assert.AreEqual(1f, lake.GuestSpeedAt(lodge), "across a room the dark doesn't matter");
            Assert.AreEqual(1f, lake.GuestSpeedAt(CristalLakeLayout.CabinPatch(1).Centre + Vector3.up * .3f));
            Assert.AreEqual(CristalLakeLayout.WoodsGuestSpeed, lake.GuestSpeedAt(new Vector3(-90f, 0f, 80f)), "the woods are as slow as ever");
            Assert.AreEqual(1f, MapLandmarks.Detroit.GuestSpeedAt(trail), "only Cristal Lake has the rule");
        }

        [Test]
        public void TheYachtHasItsOwnGenerator()
        {
            MapLandmarks.ActiveScene = CristalLakeLayout.Scene;
            Assert.IsFalse(GeneratorRules.OnMains(CristalLakeLayout.Yacht + Vector3.up * 3f), "the yacht's speaker keeps playing");
            Assert.IsTrue(GeneratorRules.OnMains(new Vector3(0f, 2.2f, 61.5f)), "the marquee's DJ goes quiet");
            Assert.IsTrue(GeneratorRules.CooldownSeconds > GeneratorRules.MaxOutSeconds, "Diddy can't keep the camp dark all match");
        }
    }
}
