#if UNITY_EDITOR
using NUnit.Framework;
using ProjectHollywood.Player;
using UnityEngine;

namespace ProjectHollywood.Editor.Tests
{
    public class SurvivorTacticsRulesTests
    {
        [Test]
        public void RunningPastDiddyIsAnInterceptAndRunningAwayIsNot()
        {
            var hunter = new Vector3(0, 0, 6);
            var past = new[] { Vector3.zero, new Vector3(0, 0, 14) };
            var away = new[] { Vector3.zero, new Vector3(0, 0, -14) };
            Assert.Less(SurvivorTacticsRules.InterceptMargin(past, hunter, 6f, 5.25f), 0f, "a route through him is cut off");
            Assert.Greater(SurvivorTacticsRules.InterceptMargin(away, hunter, 6f, 5.25f), SurvivorTacticsRules.ReachMargin,
                "running straight away at 6 m/s keeps the lead over his 5.25 m/s sprint");
            var side = new[] { Vector3.zero, new Vector3(12, 0, 0) };
            float sideMargin = SurvivorTacticsRules.InterceptMargin(side, hunter, 6f, 5.25f);
            Assert.Less(sideMargin, SurvivorTacticsRules.InterceptMargin(away, hunter, 6f, 5.25f), "crossing in front of him loses ground");
            Assert.Less(SurvivorTacticsRules.InterceptMargin(away, hunter, 2.7f, 5.25f), SurvivorTacticsRules.InterceptMargin(away, hunter, 6f, 5.25f),
                "shouted at (45% speed), the same route is much less safe");
            Assert.AreEqual(float.NegativeInfinity, SurvivorTacticsRules.InterceptMargin(new Vector3[0], hunter, 6f, 5.25f));
        }

        [Test]
        public void SurvivorsHearDiddyLikeHeHearsThem()
        {
            float sprint = SurvivorTacticsRules.HunterAudibleRange(true, false, true);
            float walk = SurvivorTacticsRules.HunterAudibleRange(false, false, true);
            Assert.Greater(sprint, walk, "his sprint is louder than his walk");
            Assert.Less(SurvivorTacticsRules.HunterAudibleRange(true, false, false), sprint, "walls muffle him");
            Assert.Less(SurvivorTacticsRules.HunterAudibleRange(true, true, true), sprint, "a cloak quiets him");
            Assert.AreEqual(sprint * .5f, SurvivorTacticsRules.HunterAudibleRange(true, false, true, .5f), 1e-4f, "easy guests hear less");
        }

        [Test]
        public void ThreatLevelsFollowWhatTheGuestKnows()
        {
            Assert.AreEqual(SurvivorThreat.Chased, SurvivorTacticsRules.Classify(.5f, 99f, 15f));
            Assert.AreEqual(SurvivorThreat.Alert, SurvivorTacticsRules.Classify(.5f, 99f, 26f), "seen far off: careful, not running");
            Assert.AreEqual(SurvivorThreat.Chased, SurvivorTacticsRules.Classify(99f, 1f, 6f), "heard right next to us: run");
            Assert.AreEqual(SurvivorThreat.Alert, SurvivorTacticsRules.Classify(99f, 5f, 18f));
            Assert.AreEqual(SurvivorThreat.Calm, SurvivorTacticsRules.Classify(99f, 40f, 10f), "old news");
            Assert.AreEqual(SurvivorThreat.Calm, SurvivorTacticsRules.Classify(99f, 99f, float.PositiveInfinity));
        }

        [Test]
        public void HidingIsOnlyWorthItWhenHeCannotHearOrSeeIt()
        {
            Assert.IsTrue(SurvivorTacticsRules.SafeToHide(30f, true, false, false));
            Assert.IsTrue(SurvivorTacticsRules.SafeToHide(5f, false, false, false), "nobody knows where he is");
            Assert.IsFalse(SurvivorTacticsRules.SafeToHide(10f, true, false, false), "he would hear the door");
            Assert.IsTrue(SurvivorTacticsRules.SafeToHide(10f, true, false, false, 2f), "out of his sight for a moment: a gamble worth taking");
            Assert.IsFalse(SurvivorTacticsRules.SafeToHide(5f, true, false, false, 2f), "too close behind to get the door shut");
            Assert.IsFalse(SurvivorTacticsRules.SafeToHide(30f, true, true, false), "he is watching");
            Assert.IsTrue(SurvivorTacticsRules.SafeToHide(30f, true, false, true), "the closet muffles a receipt's ring when he is far off");
            Assert.IsFalse(SurvivorTacticsRules.SafeToHide(9f, true, false, true, 3f), "close by, he would hear the receipt ring inside the closet");
        }

        [Test]
        public void GuestsStayHiddenUntilHeLeavesButBeatThePing()
        {
            Assert.IsFalse(SurvivorTacticsRules.ShouldLeaveHiding(4f, 4f, 8f, 40f, true), "not quiet long enough yet");
            Assert.IsTrue(SurvivorTacticsRules.ShouldLeaveHiding(9f, 9f, 8f, 40f, true));
            Assert.IsFalse(SurvivorTacticsRules.ShouldLeaveHiding(12f, 12f, 8f, 12f, true), "he would hear us climb out");
            Assert.IsTrue(SurvivorTacticsRules.ShouldLeaveHiding(26f, 1f, 8f, 12f, true), "leave before the 30 s ping gives the spot away");
            Assert.IsFalse(SurvivorTacticsRules.ShouldLeaveHiding(26f, 1f, 8f, 5f, true), "...unless he is right outside");
        }
    }
}
#endif
