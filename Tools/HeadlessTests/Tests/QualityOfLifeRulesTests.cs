using NUnit.Framework;
using ProjectHollywood.Gameplay;
using UnityEngine;

namespace ProjectHollywood.Headless.Tests
{
    public sealed class SprintToggleRulesTests
    {
        private static readonly Vector2 Forward = new Vector2(0f, 1f);
        private const float Frame = 1f / 60f;

        [Test]
        public void WithTheToggleOffSprintIsTheButtonHeld()
        {
            var latch = new SprintLatch { on = true, moved = true };
            Assert.IsTrue(SprintToggleRules.Step(ref latch, false, false, true, Forward, Frame));
            Assert.IsFalse(SprintToggleRules.Step(ref latch, false, false, false, Forward, Frame));
            Assert.IsFalse(latch.on, "switching the setting off mid-sprint clears the latch");
        }

        [Test]
        public void APressSprintsUntilASecondPress()
        {
            var latch = new SprintLatch();
            Assert.IsTrue(SprintToggleRules.Step(ref latch, true, true, true, Forward, Frame));
            for (int i = 0; i < 120; i++)
                Assert.IsTrue(SprintToggleRules.Step(ref latch, true, false, false, Forward, Frame), "keeps sprinting with the button up");
            Assert.IsFalse(SprintToggleRules.Step(ref latch, true, true, true, Forward, Frame));
            Assert.IsFalse(SprintToggleRules.Step(ref latch, true, false, false, Forward, Frame));
        }

        [Test]
        public void StoppingEndsTheSprintButAQuickChangeOfDirectionDoesNot()
        {
            var latch = new SprintLatch();
            SprintToggleRules.Step(ref latch, true, true, true, Forward, Frame);
            // A few frames through the middle, as when swapping A for D.
            for (int i = 0; i < 6; i++) Assert.IsTrue(SprintToggleRules.Step(ref latch, true, false, false, Vector2.zero, Frame));
            Assert.IsTrue(SprintToggleRules.Step(ref latch, true, false, false, new Vector2(1f, 0f), Frame));
            float still = 0f;
            while (SprintToggleRules.Step(ref latch, true, false, false, Vector2.zero, Frame)) still += Frame;
            Assert.That(still, Is.EqualTo(SprintToggleRules.StopGrace).Within(2 * Frame));
            Assert.IsFalse(SprintToggleRules.Step(ref latch, true, false, false, Forward, Frame), "moving again walks until the next press");
        }

        [Test]
        public void LightAnalogSteeringKeepsSprintLatched()
        {
            var latch = new SprintLatch();
            Assert.IsTrue(SprintToggleRules.Step(ref latch, true, true, true, Forward, Frame));
            for (int i = 0; i < 600; i++)
                Assert.IsTrue(SprintToggleRules.Step(ref latch, true, false, false, new Vector2(.08f, .1f), Frame),
                    "a direction still held beyond the hardware deadzone must not cancel a clicked sprint");
        }

        [Test]
        public void TappingWhileStandingStillWaitsForYouToMoveOff()
        {
            var latch = new SprintLatch();
            SprintToggleRules.Step(ref latch, true, true, true, Vector2.zero, Frame);
            for (int i = 0; i < 120; i++) SprintToggleRules.Step(ref latch, true, false, false, Vector2.zero, Frame);
            Assert.IsTrue(SprintToggleRules.Step(ref latch, true, false, false, Forward, Frame));
        }
    }

    public sealed class WeaponFallbackRulesTests
    {
        [Test]
        public void AWorkingWeaponStaysInHand()
        {
            Assert.AreEqual(SurvivorWeapon.FreezeRay, WeaponFallbackRules.Survivor(SurvivorWeapon.FreezeRay, true, 1, 1));
            Assert.AreEqual(SurvivorWeapon.Bat, WeaponFallbackRules.Survivor(SurvivorWeapon.Bat, true, 2, 2));
            Assert.AreEqual(HunterEquipment.OilGun, WeaponFallbackRules.Hunter(HunterEquipment.OilGun, 1, 0));
            Assert.AreEqual(HunterEquipment.Throwable, WeaponFallbackRules.Hunter(HunterEquipment.Throwable, 0, 1));
        }

        [Test]
        public void AnEmptyGuestWeaponGivesWayToTheNextUsableOneInCycleOrder()
        {
            Assert.AreEqual(SurvivorWeapon.TimeGun, WeaponFallbackRules.Survivor(SurvivorWeapon.FreezeRay, true, 0, 1));
            Assert.AreEqual(SurvivorWeapon.Bat, WeaponFallbackRules.Survivor(SurvivorWeapon.FreezeRay, true, 0, 0));
            Assert.AreEqual(SurvivorWeapon.Bat, WeaponFallbackRules.Survivor(SurvivorWeapon.TimeGun, true, 1, 0), "wraps round to the bat first");
            Assert.AreEqual(SurvivorWeapon.FreezeRay, WeaponFallbackRules.Survivor(SurvivorWeapon.TimeGun, false, 1, 0));
            Assert.AreEqual(SurvivorWeapon.FreezeRay, WeaponFallbackRules.Survivor(SurvivorWeapon.Bat, false, 2, 1), "a broken bat hands over to a ray");
        }

        [Test]
        public void WithNothingLeftTheGuestKeepsWhatTheyHave()
        {
            Assert.AreEqual(SurvivorWeapon.Bat, WeaponFallbackRules.Survivor(SurvivorWeapon.Bat, false, 0, 0));
            Assert.AreEqual(SurvivorWeapon.TimeGun, WeaponFallbackRules.Survivor(SurvivorWeapon.TimeGun, false, 0, 0));
        }

        [Test]
        public void DiddyFallsBackToTheAxe()
        {
            Assert.AreEqual(HunterEquipment.Axe, WeaponFallbackRules.Hunter(HunterEquipment.OilGun, 0, 3));
            Assert.AreEqual(HunterEquipment.Axe, WeaponFallbackRules.Hunter(HunterEquipment.Throwable, 6, 0));
            Assert.AreEqual(HunterEquipment.Axe, WeaponFallbackRules.Hunter(HunterEquipment.Axe, 0, 0));
        }

        [Test]
        public void TheNoticeNamesBothWeapons()
        {
            Assert.AreEqual("FREEZE RAY EMPTY · BAT",
                WeaponFallbackRules.Notice(WeaponFallbackRules.Name(SurvivorWeapon.FreezeRay), WeaponFallbackRules.Name(SurvivorWeapon.Bat)));
        }
    }

    public sealed class TeamPingRulesTests
    {
        private static readonly Vector3 Eye = new Vector3(0f, 1.6f, 0f), Ahead = new Vector3(0f, 0f, 1f);

        [Test]
        public void OnlyThingsNearTheAimLineInFrontAndInRangeCount()
        {
            Assert.That(TeamPingRules.OffAim(Eye, Ahead, Eye + new Vector3(0f, 0f, 10f), false, out float along), Is.EqualTo(0f).Within(1e-4f));
            Assert.That(along, Is.EqualTo(10f).Within(1e-4f));
            Assert.LessOrEqual(TeamPingRules.OffAim(Eye, Ahead, Eye + new Vector3(1f, 0f, 10f), false, out _), 1f);
            Assert.Greater(TeamPingRules.OffAim(Eye, Ahead, Eye + new Vector3(3f, 0f, 10f), false, out _), 1f);
            Assert.IsTrue(float.IsPositiveInfinity(TeamPingRules.OffAim(Eye, Ahead, Eye - new Vector3(0f, 0f, 5f), false, out _)), "behind");
            Assert.IsTrue(float.IsPositiveInfinity(TeamPingRules.OffAim(Eye, Ahead, Eye + new Vector3(0f, 0f, TeamPingRules.Range + 1f), false, out _)));
            Assert.IsTrue(float.IsPositiveInfinity(TeamPingRules.OffAim(Eye, Vector3.zero, Eye + Ahead, false, out _)));
        }

        [Test]
        public void APersonIsEasierToPingThanAnItemAndFarThingsGetMoreRoom()
        {
            var off = Eye + new Vector3(1.4f, 0f, 8f);
            Assert.LessOrEqual(TeamPingRules.OffAim(Eye, Ahead, off, true, out _), 1f);
            Assert.Greater(TeamPingRules.OffAim(Eye, Ahead, off, false, out _), 1f);
            Assert.Greater(TeamPingRules.AimRadius(50f, false), TeamPingRules.AimRadius(5f, false));
        }

        [Test]
        public void DiddyInTheCrosshairAlwaysWinsThenTheCloserOfItemAndWayOut()
        {
            Assert.AreEqual(TeamPingTarget.Diddy, TeamPingRules.Choose(.9f, .1f, .1f));
            Assert.AreEqual(TeamPingTarget.Equipment, TeamPingRules.Choose(float.PositiveInfinity, .3f, .6f));
            Assert.AreEqual(TeamPingTarget.Route, TeamPingRules.Choose(1.2f, .7f, .2f));
            Assert.AreEqual(TeamPingTarget.Route, TeamPingRules.Choose(float.PositiveInfinity, float.PositiveInfinity, .5f));
            Assert.AreEqual(TeamPingTarget.Spot, TeamPingRules.Choose(1.5f, 1.1f, float.PositiveInfinity));
            Assert.AreEqual(TeamPing.Route, TeamPingRules.KindOf(TeamPingTarget.Spot), "a bare spot is a way to go");
        }

        [Test]
        public void TheHostOnlyAcceptsSubjectsThatFitTheKind()
        {
            Assert.IsTrue(TeamPingRules.Valid(TeamPing.Danger, TeamPingSubject.Diddy));
            Assert.IsTrue(TeamPingRules.Valid(TeamPing.Danger, TeamPingSubject.Spot));
            Assert.IsTrue(TeamPingRules.Valid(TeamPing.Route, TeamPingSubject.Spot));
            Assert.IsTrue(TeamPingRules.Valid(TeamPing.Equipment, TeamPingSubject.FreezeRay));
            Assert.IsTrue(TeamPingRules.Valid(TeamPing.Route, TeamPingSubject.Window));
            Assert.IsFalse(TeamPingRules.Valid(TeamPing.Equipment, TeamPingSubject.Spot));
            Assert.IsFalse(TeamPingRules.Valid(TeamPing.Route, TeamPingSubject.Diddy));
            Assert.IsFalse(TeamPingRules.Valid(TeamPing.Danger, TeamPingSubject.Medkit));
            Assert.IsFalse(TeamPingRules.Valid(TeamPing.Equipment, TeamPingSubject.Door));
            Assert.IsFalse(TeamPingRules.Valid((TeamPing)7, TeamPingSubject.Spot));
            Assert.IsFalse(TeamPingRules.Valid(TeamPing.Route, (TeamPingSubject)200));
        }

        [Test]
        public void LabelsAndNotices()
        {
            Assert.AreEqual("DANGER", TeamPingRules.Label(TeamPing.Danger, TeamPingSubject.Spot));
            Assert.AreEqual("THIS WAY", TeamPingRules.Label(TeamPing.Route, TeamPingSubject.Spot));
            Assert.AreEqual("MAYA · DIDDY SPOTTED", TeamPingRules.Notice("Maya", TeamPing.Danger, TeamPingSubject.Diddy));
            Assert.AreEqual("WINDOW OUT", TeamPingRules.Notice("", TeamPing.Route, TeamPingSubject.Window));
            for (var s = TeamPingSubject.Spot; s <= TeamPingSubject.Payphone; s++)
                Assert.AreNotEqual("PING", TeamPingRules.Label(TeamPing.Route, s), s.ToString());
        }

        [Test]
        public void TheAllowanceTakesABurstThenRefillsSlowly()
        {
            var budget = new TeamPingBudget();
            for (int i = 0; i < (int)TeamPingRules.BurstPings; i++) Assert.IsTrue(TeamPingRules.Spend(ref budget, 10f));
            Assert.IsFalse(TeamPingRules.Spend(ref budget, 10f));
            Assert.IsFalse(TeamPingRules.Spend(ref budget, 10f + TeamPingRules.RefillSeconds * .5f));
            Assert.IsTrue(TeamPingRules.Spend(ref budget, 10f + TeamPingRules.RefillSeconds * 1.05f));
            Assert.IsFalse(TeamPingRules.Spend(ref budget, 10f + TeamPingRules.RefillSeconds * 1.1f));
            // A long quiet spell refills only up to the burst.
            for (int i = 0; i < (int)TeamPingRules.BurstPings; i++) Assert.IsTrue(TeamPingRules.Spend(ref budget, 100f));
            Assert.IsFalse(TeamPingRules.Spend(ref budget, 100f));
        }
    }
}
