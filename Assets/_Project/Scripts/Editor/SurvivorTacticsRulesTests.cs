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
        public void TheTraitorKeepsATeammatesDistanceAndOnlyClosesInToStrike()
        {
            Assert.AreEqual(SurvivorTacticsRules.TraitorMove.Hold, SurvivorTacticsRules.TraitorStance(5f, false, false), "a few metres off");
            Assert.AreEqual(SurvivorTacticsRules.TraitorMove.StepBack, SurvivorTacticsRules.TraitorStance(2f, false, false), "never at their elbow");
            Assert.AreEqual(SurvivorTacticsRules.TraitorMove.Follow, SurvivorTacticsRules.TraitorStance(12f, false, false), "keeps up");
            Assert.AreEqual(SurvivorTacticsRules.TraitorMove.StepBack, SurvivorTacticsRules.TraitorStance(5f, false, true), "a guest who stopped gets room");
            Assert.AreEqual(SurvivorTacticsRules.TraitorMove.Strike, SurvivorTacticsRules.TraitorStance(5f, true, true), "in only to trip");
            Assert.AreEqual(SurvivorTacticsRules.TraitorMove.Hold, SurvivorTacticsRules.TraitorStance(3.6f, false, false), "inside the band it holds");
            Assert.AreEqual(SurvivorTacticsRules.TraitorMove.StepBack, SurvivorTacticsRules.TraitorStance(3.6f, false, false, true), "but a step back carries on to the stand-off");
            Assert.Less(SurvivorTacticsRules.TraitorTripReach, ProjectHollywood.Gameplay.DealRules.TripRange, "close enough for the trip to land");
            Assert.Less(SurvivorTacticsRules.TraitorGiveRoom, ProjectHollywood.Gameplay.DealRules.SnitchRadius, "still snitching from there");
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
            // Placed by the heartbeat alone (BotKitRules.LocateByBeat): careful, but never running from it, however close.
            Assert.AreEqual(SurvivorThreat.Alert, SurvivorTacticsRules.Classify(99f, 99f, 6f, .5f), "felt right by us: creep");
            Assert.AreEqual(SurvivorThreat.Alert, SurvivorTacticsRules.Classify(99f, 99f, 20f, 10f));
            Assert.AreEqual(SurvivorThreat.Calm, SurvivorTacticsRules.Classify(99f, 99f, 20f, 40f), "an old fix is old news");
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

        [Test]
        public void TheSubwayUnderHimIsOffHisLevelButUpstairsIsNot()
        {
            Assert.IsFalse(SurvivorTacticsRules.OnHisLevel(-6f, .1f), "a platform under the street he stands in");
            Assert.IsTrue(SurvivorTacticsRules.OnHisLevel(3f, 0f), "a house's upstairs still counts");
            Assert.IsTrue(SurvivorTacticsRules.OnHisLevel(-2.6f, 0f), "and so does a basement");
        }

        [Test]
        public void GoingRoundHimBeatsRunningPastHimButNotAClearWay()
        {
            // In a raid, 62 m straight past him (danger 16) against 88 m round through the subway out of his reach.
            float straight = SurvivorTacticsRules.RouteScore(60f, 62f, 16f, true);
            float round = SurvivorTacticsRules.DetourScore(60f, 50f, 38f, 1.5f, 0f, true, false);
            Assert.Greater(round, straight, "the way round");
            // With him nowhere near the straight way, the longer way round loses.
            Assert.Less(SurvivorTacticsRules.DetourScore(60f, 50f, 38f, 0f, 0f, true, false), SurvivorTacticsRules.RouteScore(60f, 62f, 0f, true));
            // Equal on paper, the detour already chosen keeps it; a fresh one doesn't take over.
            float even = SurvivorTacticsRules.RouteScore(30f, 40f, 0f, false);
            Assert.Greater(SurvivorTacticsRules.DetourScore(30f, 20f, 15f, 0f, 0f, false, true), even);
            Assert.Less(SurvivorTacticsRules.DetourScore(30f, 20f, 15f, 0f, 0f, false, false), even);
        }

        [Test]
        public void AReceiptAcrossTheMapStillBeatsWanderingAbout()
        {
            // A calm guest's best wander scores at most about 8.5 (4 of chance plus 4.5 for room from him). The last guest in
            // the club under the mansion, 200 m from every receipt, wandered there for 16 minutes before the cap.
            Assert.Greater(SurvivorTacticsRules.RouteScore(30f, 220f, 0f, false), 8.5f);
            Assert.Greater(SurvivorTacticsRules.RouteScore(30f, 40f, 0f, false), SurvivorTacticsRules.RouteScore(30f, 90f, 0f, false), "nearer still wins");
        }

        [Test]
        public void ARouteHeCanBeWaitingOnOnlyWinsWhenThereIsNothingElse()
        {
            // Everything else a flee route can score (SurvivorTactics.EscapeScore): at best about +56 (ends far from him,
            // out of his sight, indoors, with ways on and a closet), at worst about -40 (a long way to a dead end by a friend).
            const float BestOfTheRest = 56f, WorstOfTheRest = -40f;
            Assert.Less(SurvivorTacticsRules.MarginScore(-.1f) + BestOfTheRest, SurvivorTacticsRules.MarginScore(0f) + WorstOfTheRest,
                "a route he can cut off loses to any he can't");
            Assert.Greater(SurvivorTacticsRules.MarginScore(6f), SurvivorTacticsRules.MarginScore(1f), "more of a lead still scores more");
            Assert.Greater(SurvivorTacticsRules.MarginScore(-1f), SurvivorTacticsRules.MarginScore(-8f), "among the cut-off ones the least bad wins");
            Assert.AreEqual(SurvivorTacticsRules.MarginScore(20f), SurvivorTacticsRules.MarginScore(40f), 1e-4f, "a big lead is a big lead");
        }

        [Test]
        public void ARouteThroughTheDoorwayHeStandsInIsNotAWayOut()
        {
            var hunter = new Vector3(0, 0, 8);
            // Out of the room past him, then away down the corridor.
            Assert.IsTrue(SurvivorTacticsRules.LeadsIntoHim(new[] { Vector3.zero, new Vector3(1.5f, 0, 8), new Vector3(20, 0, 8) }, hunter));
            Assert.IsFalse(SurvivorTacticsRules.LeadsIntoHim(new[] { Vector3.zero, new Vector3(0, 0, -15) }, hunter), "away from him");
            Assert.IsFalse(SurvivorTacticsRules.LeadsIntoHim(new[] { Vector3.zero, new Vector3(12, 0, 2) }, hunter), "across in front of him, well out of reach");
            // He is already on top of us: running off is not running into him.
            var onUs = new Vector3(0, 0, 1.5f);
            Assert.IsFalse(SurvivorTacticsRules.LeadsIntoHim(new[] { Vector3.zero, new Vector3(0, 0, -10) }, onUs));
            Assert.IsFalse(SurvivorTacticsRules.LeadsIntoHim(new[] { Vector3.zero, new Vector3(6, 0, 0) }, onUs), "nor is going sideways from under his nose");
            Assert.IsTrue(SurvivorTacticsRules.LeadsIntoHim(new[] { Vector3.zero, new Vector3(0, 0, 6) }, new Vector3(0, 0, 3)), "straight through him is");
            // Passing where he stands only far along the route doesn't count: both will have moved by then.
            var later = new[] { Vector3.zero, new Vector3(-16, 0, 0), new Vector3(-16, 0, 8), new Vector3(0, 0, 8) };
            Assert.IsFalse(SurvivorTacticsRules.LeadsIntoHim(later, hunter));
            // The subway under the street he stands in passes under him, not into him.
            Assert.IsFalse(SurvivorTacticsRules.LeadsIntoHim(new[] { new Vector3(0, -6, 0), new Vector3(0, -6, 16) }, hunter));
            Assert.IsFalse(SurvivorTacticsRules.LeadsIntoHim(new[] { Vector3.zero }, hunter));
            Assert.IsFalse(SurvivorTacticsRules.LeadsIntoHim(null, hunter));
        }

        [Test]
        public void GettingUpUnderHimTheyRollClearMoreOftenTheSharperTheyAre()
        {
            Assert.AreEqual(.6f, SurvivorTacticsRules.RiseRollChance(.5f), 1e-4f, "Normal: about three times in five");
            Assert.Less(SurvivorTacticsRules.RiseRollChance(.3f), SurvivorTacticsRules.RiseRollChance(.5f), "Easy less often");
            Assert.Greater(SurvivorTacticsRules.RiseRollChance(.8f), SurvivorTacticsRules.RiseRollChance(.65f), "Nightmare most often");
            Assert.Less(SurvivorTacticsRules.RiseRollChance(.8f), 1f, "and never every time");
            Assert.IsTrue(SurvivorTacticsRules.RollAwayOnRising(2f, true, true, .5f, .3f));
            Assert.IsFalse(SurvivorTacticsRules.RollAwayOnRising(2f, true, true, .5f, .7f), "their nerve went");
            Assert.IsFalse(SurvivorTacticsRules.RollAwayOnRising(9f, true, true, .5f, .3f), "he is nowhere near: just run");
            Assert.IsFalse(SurvivorTacticsRules.RollAwayOnRising(2f, false, true, .5f, .3f), "stunned, frozen or carrying someone, he can't swing");
            Assert.IsFalse(SurvivorTacticsRules.RollAwayOnRising(2f, true, false, .5f, .3f), "a wall between them already");
            Assert.Greater(SurvivorTacticsRules.CornerRollRange, ProjectHollywood.Gameplay.CombatAimRules.BotSwingDistance, "a cornered roll starts before his swing does");
        }

        [Test]
        public void SomeoneOnTheFloorAboveIsNotAtYourElbow()
        {
            // The traitor bot keeps about 5 m from its mark. Straight overhead is 0 m flat, but a staircase away.
            var below = new Vector3(7, 5, 116); var above = new Vector3(7, 10, 116);
            Assert.AreEqual(0f, SurvivorTacticsRules.Flat(below, above), 1e-4f);
            Assert.Greater(SurvivorTacticsRules.Apart(below, above), SurvivorTacticsRules.TraitorShadow + SurvivorTacticsRules.TraitorShadowSlack, "it has to go up to them");
            // On one level (steps, a kerb, a slope) it is just the flat distance.
            Assert.AreEqual(4f, SurvivorTacticsRules.Apart(new Vector3(0, 0, 0), new Vector3(4, 1.5f, 0)), 1e-4f);
            Assert.AreEqual(SurvivorTacticsRules.TraitorMove.Follow,
                SurvivorTacticsRules.TraitorStance(SurvivorTacticsRules.Apart(below, above), false, false), "so it follows instead of holding underneath");
        }
    }
}
#endif
