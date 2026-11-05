using System;
using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using UnityEngine;

namespace ProjectHollywood.Headless.Tests
{
    /// <summary>The weapon wheel's slots and stick, the lock-on's flick, and the briefing's words and timing.</summary>
    public sealed class WeaponWheelAndBriefingRulesTests
    {
        private static Vector2 At(float degreesClockwiseFromTop, float lean = 1f)
        {
            float a = degreesClockwiseFromTop * Mathf.Deg2Rad;
            return new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * lean;
        }

        [Test]
        public void DiddysWheelHasWhatThePlaytesterAskedFor()
        {
            var slots = WeaponWheelRules.Slots(true);
            CollectionAssert.IsSubsetOf(new[] { WeaponSlot.Axe, WeaponSlot.OilGun, WeaponSlot.SlipTrap }, slots);
            Assert.AreEqual(slots.Length, slots.Distinct().Count());
            CollectionAssert.DoesNotContain(WeaponWheelRules.Slots(false), WeaponSlot.Axe, "a guest's wheel is a guest's");
            Assert.LessOrEqual(slots.Length, 10, "a wheel you can point at with a thumb");
        }

        [Test]
        public void EverySlotSaysWhatItIs()
        {
            foreach (WeaponSlot slot in Enum.GetValues(typeof(WeaponSlot)))
            {
                Assert.IsNotEmpty(WeaponWheelRules.Name(slot), slot.ToString());
                Assert.That(WeaponWheelRules.Line(slot).Length, Is.InRange(10, 56), slot + " fits the middle of the wheel");
            }
        }

        [Test]
        public void WeaponsStayInHandAndPowersHappenOnce()
        {
            Assert.IsTrue(WeaponWheelRules.StaysInHand(WeaponSlot.SlipTrap), "a trap is poured with the attack button");
            Assert.IsTrue(WeaponWheelRules.StaysInHand(WeaponSlot.Axe));
            Assert.IsFalse(WeaponWheelRules.StaysInHand(WeaponSlot.OilRush), "the rush goes as you let go");
            Assert.IsFalse(WeaponWheelRules.StaysInHand(WeaponSlot.Medkit));
        }

        [Test]
        public void TheStickPointsAtTheSlotThatWay()
        {
            for (int count = 3; count <= 12; count++)
                for (int slot = 0; slot < count; slot++)
                    Assert.AreEqual(slot, WeaponWheelRules.Pick(At(WeaponWheelRules.Angle(slot, count)), count, -1), $"{slot} of {count}");
        }

        [Test]
        public void LettingTheStickGoKeepsTheLitSlot()
        {
            Assert.AreEqual(-1, WeaponWheelRules.Pick(Vector2.zero, 9, -1), "nothing lit until it points");
            Assert.AreEqual(4, WeaponWheelRules.Pick(Vector2.zero, 9, 4));
            Assert.AreEqual(4, WeaponWheelRules.Pick(At(0f, WeaponWheelRules.StickEngage - .05f), 9, 4), "a small lean doesn't count");
            Assert.AreEqual(0, WeaponWheelRules.Pick(At(0f, WeaponWheelRules.StickEngage + .05f), 9, 4));
        }

        [Test]
        public void TheLitSlotDoesntFlickerOnTheLine()
        {
            const int count = 8;
            float line = 22.5f;   // the edge between slots 0 and 1
            Assert.AreEqual(0, WeaponWheelRules.Pick(At(line + WeaponWheelRules.EdgeStick - 1f), count, 0), "just past its edge, 0 keeps it");
            Assert.AreEqual(1, WeaponWheelRules.Pick(At(line - WeaponWheelRules.EdgeStick + 1f), count, 1), "and from the other side, 1 keeps it");
            Assert.AreEqual(1, WeaponWheelRules.Pick(At(line + WeaponWheelRules.EdgeStick + 1f), count, 0), "further round it changes");
        }

        [Test]
        public void AFlickGoesToTheNearestGuestThatWay()
        {
            Assert.AreEqual(20f, LockOnRules.FlickGap(10f, 30f, true), .01f);
            Assert.AreEqual(float.PositiveInfinity, LockOnRules.FlickGap(10f, 30f, false), "not the other way");
            Assert.AreEqual(25f, LockOnRules.FlickGap(10f, -15f, false), .01f);
            Assert.AreEqual(float.PositiveInfinity, LockOnRules.FlickGap(0f, LockOnRules.FlickReach + 5f, true), "not behind him");
        }

        [Test]
        public void AWeaponPickedSaysWhatTheButtonDoesNow()
        {
            foreach (WeaponSlot slot in Enum.GetValues(typeof(WeaponSlot)))
                if (WeaponWheelRules.StaysInHand(slot)) StringAssert.StartsWith("SQUARE: ", WeaponWheelRules.UseLine(slot, "SQUARE"), slot.ToString());
            StringAssert.Contains("POUR", WeaponWheelRules.UseLine(WeaponSlot.SlipTrap, "SQUARE"));
        }

        [TestCase(true)] [TestCase(false)]
        public void TheControllerMapCoversEveryButtonOnce(bool diddy)
        {
            var all = ControllerMapRules.Left(diddy).Concat(ControllerMapRules.Right(diddy)).ToArray();
            CollectionAssert.AreEquivalent(Enum.GetValues(typeof(PadControl)), all.Select(l => l.control));
            foreach (var line in all)
            {
                Assert.IsNotEmpty(line.action, line.control.ToString());
                Assert.IsNotEmpty(ControllerMapRules.Name(line.control, true));
                Assert.IsNotEmpty(ControllerMapRules.Name(line.control, false));
            }
            StringAssert.Contains("WEAPON WHEEL", all.First(l => l.control == PadControl.North).action);
            StringAssert.Contains("WEAPON", all.First(l => l.control == PadControl.West).action);
        }

        [Test]
        public void TheMapSaysTheRightThingForEachSide()
        {
            StringAssert.Contains("LOCK ON", ControllerMapRules.Right(true).First(l => l.control == PadControl.RightStick).action);
            StringAssert.Contains("FLASHLIGHT", ControllerMapRules.Right(false).First(l => l.control == PadControl.RightStick).action);
            StringAssert.Contains("PHOTOGRAPH", ControllerMapRules.Right(false).First(l => l.control == PadControl.R2).action);
            Assert.AreEqual("SQUARE", ControllerMapRules.Name(PadControl.West, true));
            Assert.AreEqual("X", ControllerMapRules.Name(PadControl.West, false));
        }

        [Test]
        public void TheGuestBriefingSaysTheObjective()
        {
            var briefing = MatchBriefingRules.ForGuest("R2");
            StringAssert.Contains("CIA OPERATIVE", briefing.title);
            StringAssert.Contains("Diddy party", briefing.subtitle);
            Assert.AreEqual(3, briefing.steps.Length);
            StringAssert.Contains("PHOTOGRAPH", briefing.steps[0].title);
            StringAssert.Contains("Freak Off", briefing.steps[0].body);
            StringAssert.Contains("[R2]", briefing.steps[0].body);
            StringAssert.Contains("STARLINK", briefing.steps[1].title);
            StringAssert.Contains("[R2]", briefing.steps[1].body);
            Assert.AreEqual(BriefingArt.Evidence, briefing.steps[0].art);
            Assert.AreEqual(BriefingArt.Starlink, briefing.steps[1].art);
            StringAssert.Contains("DIDDY FINDS OUT", briefing.closer);
        }

        [Test]
        public void DiddysBriefingTeachesTheWheelAndTheLock()
        {
            MatchBriefingRules.DiddyControllerLines("L1", "R3", "Triangle", "Square", out string find, out string weapons);
            var briefing = MatchBriefingRules.ForDiddy(find, weapons);
            StringAssert.Contains("YOU'RE DIDDY", briefing.title);
            StringAssert.Contains("[R3]", briefing.steps[0].body);
            StringAssert.Contains("Hold [Triangle]", briefing.steps[1].body);
            StringAssert.Contains("[Square]", briefing.steps[1].body);
            Assert.AreEqual(3, briefing.steps.Length);
        }

        [Test]
        public void TheBriefingFitsTheCountdownAndLeavesTheThreeTwoOne()
        {
            Assert.AreEqual(0, MatchBriefingRules.StepsShown(0f, 3));
            Assert.AreEqual(1, MatchBriefingRules.StepsShown(MatchBriefingRules.FirstStepAt, 3));
            Assert.AreEqual(3, MatchBriefingRules.StepsShown(99f, 3), "never more than there are");
            float visible = MatchBriefingRules.CountdownSeconds - MatchBriefingRules.EndsAtTimer;
            Assert.Greater(visible, MatchBriefingRules.CloserAt(3) + 1f, "the send-off gets a moment on screen before the 3-2-1");
            Assert.GreaterOrEqual(MatchBriefingRules.EndsAtTimer, 3f, "the big numbers play over the world");
        }
    }
}
