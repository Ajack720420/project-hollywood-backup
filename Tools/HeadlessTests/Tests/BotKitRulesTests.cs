using System.Collections.Generic;
using NUnit.Framework;
using ProjectHollywood.Audio;
using ProjectHollywood.Gameplay;
using UnityEngine;

namespace ProjectHollywood.Headless.Tests
{
    // How the bots use their kit (BotKitRules): AI Diddy's bottle, rush, spray and switch, and the guests' heartbeat reading
    // and teammate saves.
    public class BotKitRulesTests
    {
        [Test]
        public void TheBottleGoesToAGuestGettingAwayThatTheOilGunCantReach()
        {
            Assert.IsTrue(BotKitRules.StreamReady(4f, 3.5f), "time for another stream");
            Assert.IsFalse(BotKitRules.StreamReady(1f, 3.5f), "not every shot the gun allows");
            Assert.IsTrue(BotKitRules.ShouldThrowBottle(12f, -.75f, false, false, false, 30f, 3f), "pulling away, gun no use");
            Assert.IsFalse(BotKitRules.ShouldThrowBottle(12f, 3f, false, false, false, 30f, 3f), "he's closing the gap anyway");
            Assert.IsFalse(BotKitRules.ShouldThrowBottle(12f, -.75f, true, false, false, 30f, 3f), "the oil gun does it for free");
            Assert.IsFalse(BotKitRules.ShouldThrowBottle(12f, -.75f, false, true, false, 30f, 3f), "already crawling in oil");
            Assert.IsFalse(BotKitRules.ShouldThrowBottle(12f, -.75f, false, false, false, 2f, 3f), "not two in a row");
            Assert.IsFalse(BotKitRules.ShouldThrowBottle(12f, -.75f, false, false, false, 30f, .2f), "only just spotted");
            Assert.IsFalse(BotKitRules.ShouldThrowBottle(4f, -.75f, false, false, false, 30f, 3f), "inside his swing and lunge: swing");
            Assert.IsFalse(BotKitRules.ShouldThrowBottle(30f, -.75f, false, false, false, 30f, 3f), "out of throwing range");
        }

        [Test]
        public void TheGunPullsInAGuestRunningOffJustPastTheAxe()
        {
            Assert.Greater(BotKitRules.StreamMin, CombatAimRules.AxeLungeReach, "never inside the lunge: that's the axe's");
            Assert.Less(BotKitRules.StreamMin, 3f, "but well inside the old 4 m");
            Assert.IsTrue(BotKitRules.PullBeforeSwing(2.8f, 4f), "running off at 2.8 m: pull, don't whiff a swing");
            Assert.IsFalse(BotKitRules.PullBeforeSwing(2.8f, -1f), "coming at him: swing");
            Assert.IsFalse(BotKitRules.PullBeforeSwing(2f, 4f), "inside the lunge: swing");
            Assert.IsTrue(BotKitRules.PullBeforeSwing(9f, 1f), "further out, any runner");
        }

        [Test]
        public void ASlipTrapGoesWhereAGuestDodgingCloseByIsAboutToRun()
        {
            Vector3 diddy = Vector3.zero, forward = Vector3.forward;
            // Cutting across in front of him 3 m out: where they'll be, in front of him and in reach.
            Assert.IsTrue(BotKitRules.ChaseTrapSpot(diddy, forward, new Vector3(-2f, 0f, 3f), new Vector3(5f, 0f, 0f), false, out var spot));
            Assert.AreEqual(1f, spot.x, .01f); Assert.AreEqual(3f, spot.z, .01f);
            Assert.IsTrue(BotKitRules.InPouringReach(diddy, forward, spot));
            // Coming at him from 6 m: where they'll be, in front of him.
            Assert.IsTrue(BotKitRules.ChaseTrapSpot(diddy, forward, new Vector3(0f, 0f, 6f), new Vector3(0f, 0f, -5f), false, out spot));
            Assert.AreEqual(3f, spot.z, .01f);
            // Running straight off: it would lie behind them, so none...
            Assert.IsFalse(BotKitRules.ChaseTrapSpot(diddy, forward, new Vector3(0f, 0f, 3f), new Vector3(0f, 0f, 6f), false, out _));
            // ...unless they keep circling him: then on his own line, 1.5 m ahead.
            Assert.IsTrue(BotKitRules.ChaseTrapSpot(diddy, forward, new Vector3(0f, 0f, 3f), new Vector3(0f, 0f, 6f), true, out spot));
            Assert.AreEqual(1.5f, spot.z, .01f); Assert.AreEqual(0f, spot.x, .01f);
            // Too far off to be close quarters.
            Assert.IsFalse(BotKitRules.ChaseTrapSpot(diddy, forward, new Vector3(0f, 0f, 12f), new Vector3(0f, 0f, -5f), true, out _));
            Assert.IsFalse(BotKitRules.InPouringReach(diddy, forward, new Vector3(0f, 0f, -3f)), "behind him");
            Assert.IsFalse(BotKitRules.InPouringReach(diddy, forward, new Vector3(0f, 0f, .5f)), "under his own feet");
            Assert.IsFalse(BotKitRules.InPouringReach(diddy, forward, new Vector3(0f, 0f, OilTrapRules.PlaceReach + .5f)), "beyond a pour");
        }

        [Test]
        public void CirclingHimIsALoopAStraightChaseIsNot()
        {
            Assert.IsTrue(BotKitRules.Looping(3f, 180f), "round a table");
            Assert.IsFalse(BotKitRules.Looping(3f, 20f), "a straight chase barely moves the bearing");
            Assert.IsFalse(BotKitRules.Looping(1f, 180f), "a fly-by");
        }

        [Test]
        public void AGuestStoodAtAPhoneGetsABottleFromFurtherOut()
        {
            Assert.IsTrue(BotKitRules.ShouldThrowBottle(12f, 5f, true, false, true, 30f, 3f), "uploading: they won't see it coming");
            Assert.IsFalse(BotKitRules.ShouldThrowBottle(8f, 5f, true, false, true, 30f, 3f), "close enough to just run in");
        }

        [Test]
        public void TheBottleIsLeadToWhereARunnerWillBe()
        {
            float speed = 18f, windup = CombatTimeline.ThrowContact;
            Vector3 launch = new Vector3(0f, 1.45f, 0f), guest = new Vector3(12f, 0f, 0f), run = new Vector3(0f, 0f, 6f);
            Vector3 aim = BotKitRules.BottleLead(launch, guest, run, speed, windup);
            float flight = BotKitRules.BottleFlightTime(launch, aim, speed);
            Vector3 there = guest + run * (windup + flight);
            Assert.Less(Vector3.Distance(aim, there), .3f, "lands where they'll be when it comes down");
            Assert.Greater(aim.z, guest.z + 2f, "well ahead of where they are now");
            Assert.AreEqual(guest, BotKitRules.BottleLead(launch, guest, Vector3.zero, speed, windup), "someone standing still is aimed at directly");
            Assert.Greater(BotKitRules.BottleFlightTime(launch, new Vector3(18f, 0f, 0f), speed), BotKitRules.BottleFlightTime(launch, guest, speed), "further is a longer flight");
        }

        [Test]
        public void TheRushRamsAGuestItCanActuallyReach()
        {
            float swing = CombatAimRules.BotSwingDistance;
            Assert.LessOrEqual(BotKitRules.RushReach(6f), swing + .01f, "a guest sprinting straight away outruns it (the swing covers the rest)");
            Assert.IsTrue(BotKitRules.ShouldRush(5f, 1f, 0f, 0f, swing, true, true), "standing at 5 m");
            Assert.IsTrue(BotKitRules.ShouldRush(4f, .99f, 2.6f, 0f, swing, true, true), "a slowed guest (oil, crouch) at 4 m");
            Assert.IsFalse(BotKitRules.ShouldRush(4f, 1f, 6f, 0f, swing, true, true), "running flat out away");
            Assert.IsFalse(BotKitRules.ShouldRush(2f, 1f, 0f, 0f, swing, true, true), "close enough to swing");
            Assert.IsFalse(BotKitRules.ShouldRush(5f, .9f, 0f, 0f, swing, true, true), "not straight ahead");
            Assert.IsFalse(BotKitRules.ShouldRush(5f, 1f, 0f, 0f, swing, false, true), "something in the way");
            Assert.IsFalse(BotKitRules.ShouldRush(5f, 1f, 0f, 0f, swing, true, false), "they can't be floored right now");
            Assert.IsFalse(BotKitRules.ShouldRush(5f, 1f, 0f, 5f, swing, true, true), "cutting across too fast: out of its path by then");
        }

        [Test]
        public void TheSprayIsForShotsASingleStreamWouldMiss()
        {
            Assert.IsTrue(BotKitRules.PreferSpray(true, 0f, 6, 10f, 0f), "far out");
            Assert.IsTrue(BotKitRules.PreferSpray(true, 0f, 6, 5f, 4f), "crossing his aim");
            Assert.IsFalse(BotKitRules.PreferSpray(true, 0f, 6, 5f, 0f), "close and straight: one stream will do");
            Assert.IsFalse(BotKitRules.PreferSpray(false, 0f, 6, 10f, 0f), "not one of his powers");
            Assert.IsFalse(BotKitRules.PreferSpray(true, 2f, 6, 10f, 0f), "cooling down");
            Assert.IsFalse(BotKitRules.PreferSpray(true, 0f, 2, 10f, 0f), "the tank can't pay for it");
        }

        [Test]
        public void TheSwitchBurstIsQueuedInsideItsField()
        {
            float swing = CombatAimRules.BotSwingDistance;
            Assert.IsTrue(BotKitRules.ShouldSwitch(true, 1f, 0f, 6, 7f, swing));
            Assert.IsFalse(BotKitRules.ShouldSwitch(true, 1f, 0f, 6, 3f, swing), "swing instead");
            Assert.IsFalse(BotKitRules.ShouldSwitch(true, 1f, 0f, 6, 14f, swing), "beyond its field");
            Assert.IsFalse(BotKitRules.ShouldSwitch(true, .2f, 0f, 6, 7f, swing), "not enough charge");
            Assert.IsFalse(BotKitRules.ShouldSwitch(true, 1f, 3f, 6, 7f, swing), "still recovering");
            Assert.IsFalse(BotKitRules.ShouldSwitch(true, 1f, 0f, 1, 7f, swing), "no oil to queue");
            Assert.IsFalse(BotKitRules.ShouldSwitch(false, 1f, 0f, 6, 7f, swing), "not one of his powers");
        }

        [Test]
        public void TheBeatIsFeltThroughWallsAndHeardFurtherWithAClearLine()
        {
            Assert.IsTrue(BotKitRules.BeatDistance(10f, false, 1f, .5f, out float sensed), "felt through a wall");
            Assert.AreEqual(10f, sensed, BotKitRules.BeatStep * .5f + .001f);
            Assert.IsTrue(BotKitRules.BeatDistance(19f, true, 1f, .5f, out _), "heard in the open");
            Assert.IsFalse(BotKitRules.BeatDistance(19f, false, 1f, .5f, out _), "not through walls that far out");
            Assert.IsFalse(BotKitRules.BeatDistance(StealthAudioRules.HeartbeatRadius + 1f, true, 1f, .5f, out _), "beyond the beat");
            Assert.IsFalse(BotKitRules.BeatDistance(12f, false, 12f / 18f, .5f, out _), "an Easy guest notices less");
            for (float noise = 0f; noise <= 1f; noise += .25f)
            {
                BotKitRules.BeatDistance(7.3f, true, 1f, noise, out sensed);
                Assert.AreEqual(7.3f, sensed, BotKitRules.BeatStep, "rough, never wild");
            }
        }

        static void Readings(Vector3 diddy, IEnumerable<Vector3> path, List<Vector3> at, List<float> sensed, bool rounded = false)
        {
            foreach (var p in path)
            {
                float d = Vector3.Distance(new Vector3(p.x, 0f, p.z), new Vector3(diddy.x, 0f, diddy.z));
                if (rounded) BotKitRules.BeatDistance(d, true, 1f, .5f, out d);
                at.Add(p); sensed.Add(d);
            }
        }

        [Test]
        public void ABotTurningACornerWorksOutWhereHeStands()
        {
            var diddy = new Vector3(8f, 0f, 6f);
            var at = new List<Vector3>(); var distances = new List<float>();
            Readings(diddy, new[] { new Vector3(0f, 0f, -6f), new Vector3(0f, 0f, 0f), new Vector3(4f, 0f, 0f) }, at, distances);
            Assert.IsTrue(BotKitRules.LocateByBeat(at, distances, null, out var guess));
            Assert.Less(BotKitRules.Flat(guess, diddy), 1.5f, $"guess {guess}");
            at.Clear(); distances.Clear();
            Readings(diddy, new[] { new Vector3(0f, 0f, -6f), new Vector3(0f, 0f, 0f), new Vector3(4f, 0f, 0f) }, at, distances, rounded: true);
            Assert.IsTrue(BotKitRules.LocateByBeat(at, distances, null, out guess), "from the beat's rough steps too");
            Assert.Less(BotKitRules.Flat(guess, diddy), 3f, $"rough guess {guess}");
        }

        [Test]
        public void WalkingStraightPastHimLeavesTwoPlacesUnlessOneIsInPlainView()
        {
            var diddy = new Vector3(10f, 0f, 5f);
            var at = new List<Vector3>(); var distances = new List<float>();
            Readings(diddy, new[] { new Vector3(0f, 0f, -9f), new Vector3(0f, 0f, -6f), new Vector3(0f, 0f, -3f), new Vector3(0f, 0f, 0f) }, at, distances);
            Assert.IsTrue(BotKitRules.LocateByBeat(at, distances, null, out var between));
            Assert.Less(Mathf.Abs(between.x), 1.5f, $"left or right of the way, so between them: {between}");
            Assert.Greater(between.z, 2f, "but ahead, not behind");
            Assert.IsTrue(BotKitRules.LocateByBeat(at, distances, p => p.x < -2f, out var placed), "the west side is open ground he'd be seen on");
            Assert.Less(BotKitRules.Flat(placed, diddy), 1.5f, $"guess {placed}");
        }

        [Test]
        public void TheBeatPlacesNobodyWithoutMovementOrWhenTheReadingsDisagree()
        {
            var still = new List<Vector3> { Vector3.zero, new Vector3(.5f, 0f, 0f), new Vector3(1f, 0f, 0f) };
            Assert.IsFalse(BotKitRules.LocateByBeat(still, new List<float> { 8f, 8f, 8f }, null, out _), "stood at a phone: how close, never where");
            var two = new List<Vector3> { Vector3.zero, new Vector3(6f, 0f, 0f) };
            Assert.IsFalse(BotKitRules.LocateByBeat(two, new List<float> { 8f, 8f }, null, out _), "two readings aren't enough");
            var walk = new List<Vector3> { new Vector3(0f, 0f, -6f), Vector3.zero, new Vector3(4f, 0f, 0f) };
            Assert.IsFalse(BotKitRules.LocateByBeat(walk, new List<float> { 2f, 20f, 2f }, null, out _), "he moved too much to pin down");
        }

        [Test]
        public void NoUploadWhileTheBeatIsCloseOrQuickening()
        {
            Assert.IsTrue(BotKitRules.BeatAllowsUpload(false, -1f, -1f), "no beat");
            Assert.IsFalse(BotKitRules.BeatAllowsUpload(true, 7.5f, 7.5f), "he's right by the phone");
            Assert.IsTrue(BotKitRules.BeatAllowsUpload(true, 15f, 15f), "felt, but steady and not that close");
            Assert.IsFalse(BotKitRules.BeatAllowsUpload(true, 12.5f, 20f), "coming this way");
        }

        [Test]
        public void AGuestStepsInOnlyWhenHeIsOnSomeoneElse()
        {
            Assert.IsTrue(BotKitRules.ShouldSaveMate(2f, 9f, false, false));
            Assert.IsFalse(BotKitRules.ShouldSaveMate(2f, 9f, true, false), "he's turned on us");
            Assert.IsFalse(BotKitRules.ShouldSaveMate(2f, 9f, false, true), "a receipt to leak comes first");
            Assert.IsFalse(BotKitRules.ShouldSaveMate(6f, 9f, false, false), "the mate isn't in his reach yet");
            Assert.IsFalse(BotKitRules.ShouldSaveMate(2f, 20f, false, false), "too far to help");
            Assert.IsFalse(BotKitRules.ShouldSaveMate(3f, 2f, false, false), "we're the nearer one: we're the target");
        }
    }
}
