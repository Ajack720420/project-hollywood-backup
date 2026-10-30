using System;
using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Gameplay;

namespace ProjectHollywood.Headless.Tests
{
    /// <summary>
    /// Matches that don't play out the same way twice: Diddy's starting kit, which medkit spots are live, and the
    /// round-three sweep clock.
    /// </summary>
    public sealed class MatchVarietyRulesTests
    {
        [Test]
        public void TheKitIsNeverTheSameTwiceRunningAndEveryKitTurnsUp()
        {
            var rng = new Random(7);
            var last = DiddyKit.None;
            var seen = new System.Collections.Generic.HashSet<DiddyKit>();
            for (int i = 0; i < 200; i++)
            {
                var kit = MatchVarietyRules.Draw(rng, last);
                Assert.AreNotEqual(last, kit, "no repeat");
                Assert.AreNotEqual(DiddyKit.None, kit);
                seen.Add(kit); last = kit;
            }
            CollectionAssert.AreEquivalent(MatchVarietyRules.Kits, seen);
        }

        [Test]
        public void EveryKitIsNamedAndExplainedToEveryone()
        {
            foreach (var kit in MatchVarietyRules.Kits)
            {
                Assert.IsNotEmpty(MatchVarietyRules.Name(kit));
                Assert.IsNotEmpty(MatchVarietyRules.Effect(kit));
                StringAssert.StartsWith("DIDDY BROUGHT THE ", MatchVarietyRules.Announcement(kit));
            }
        }

        [Test]
        public void EachKitChangesOnlyWhatItSays()
        {
            Assert.AreEqual(2, MatchVarietyRules.CapacityBonus(DiddyKit.PressureWasher));
            Assert.Less(MatchVarietyRules.RechargeFactor(DiddyKit.PressureWasher), 1f);
            Assert.Greater(MatchVarietyRules.HearingFactor(DiddyKit.BigEars), 1f);
            Assert.IsTrue(MatchVarietyRules.ArsenalUnlocked(DiddyKit.Entourage));
            Assert.IsTrue(MatchVarietyRules.PinkFromStart(DiddyKit.EarlyPink));
            foreach (var kit in new[] { DiddyKit.None, DiddyKit.BlackoutShades, DiddyKit.OpenBar })
            {
                Assert.AreEqual(0, MatchVarietyRules.CapacityBonus(kit));
                Assert.AreEqual(1f, MatchVarietyRules.RechargeFactor(kit));
                Assert.AreEqual(1f, MatchVarietyRules.HearingFactor(kit));
                Assert.IsFalse(MatchVarietyRules.ArsenalUnlocked(kit));
                Assert.IsFalse(MatchVarietyRules.PinkFromStart(kit));
            }
        }

        [Test]
        public void OnlySomeMedkitSpotsAreLiveAndTheSetChanges()
        {
            var rng = new Random(3);
            var first = MatchVarietyRules.LiveSpots(7, 4, rng);
            Assert.AreEqual(4, first.Count(x => x));
            bool changed = false;
            for (int i = 0; i < 20 && !changed; i++) changed = !MatchVarietyRules.LiveSpots(7, 4, rng).SequenceEqual(first);
            Assert.IsTrue(changed, "a different set some matches");
            Assert.AreEqual(3, MatchVarietyRules.LiveSpots(3, 4, rng).Count(x => x), "fewer spots than wanted: all of them");
        }

        [Test]
        public void SweepsComeOnTheClockAfterAFirstGrace()
        {
            Assert.AreEqual(MatchVarietyRules.FirstSweepSeconds, MatchVarietyRules.SweepIn(0f), 1e-4);
            Assert.AreEqual(5f, MatchVarietyRules.SweepIn(MatchVarietyRules.FirstSweepSeconds - 5f), 1e-4);
            Assert.AreEqual(MatchVarietyRules.SweepEverySeconds - 1f, MatchVarietyRules.SweepIn(MatchVarietyRules.FirstSweepSeconds + 1f), 1e-4);
        }

        [Test]
        public void HousesAreNamedSoAGuestCanFindThem()
        {
            Assert.AreEqual("THE 1ST HOUSE ON THE NORTH SIDE", MatchVarietyRules.HouseLabel(true, 0));
            Assert.AreEqual("THE 3RD HOUSE ON THE SOUTH SIDE", MatchVarietyRules.HouseLabel(false, 2));
            Assert.AreEqual("11TH", MatchVarietyRules.Ordinal(11));
            Assert.AreEqual("22ND", MatchVarietyRules.Ordinal(22));
        }
    }
}
