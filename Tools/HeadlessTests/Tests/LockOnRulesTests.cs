using NUnit.Framework;
using ProjectHollywood.Gameplay;
using UnityEngine;

namespace ProjectHollywood.Headless.Tests
{
    /// <summary>The touch lock-on picks only what is in front and in range, and turns the camera at a capped rate.</summary>
    public sealed class LockOnRulesTests
    {
        [Test]
        public void OnlyWhatIsInFrontAndInRangeCounts()
        {
            Assert.IsTrue(LockOnRules.InView(Vector3.zero, 0f, new Vector3(0f, 0f, 8f), out float ahead));
            Assert.AreEqual(0f, ahead, .01f);
            Assert.IsTrue(LockOnRules.InView(Vector3.zero, 0f, new Vector3(6f, 0f, 6f), out _), "45 degrees off is inside the cone");
            Assert.IsFalse(LockOnRules.InView(Vector3.zero, 0f, new Vector3(8f, 0f, -1f), out _), "beside or behind is not");
            Assert.IsFalse(LockOnRules.InView(Vector3.zero, 0f, new Vector3(0f, 0f, LockOnRules.Range + 1f), out _), "too far");
            Assert.IsFalse(LockOnRules.InView(Vector3.zero, 0f, Vector3.zero, out _), "standing on top of you");
        }

        [Test]
        public void HoldingToleratesAStepBack()
        {
            Assert.IsTrue(LockOnRules.Holds(Vector3.zero, new Vector3(0f, 0f, LockOnRules.Range + 3f)));
            Assert.IsFalse(LockOnRules.Holds(Vector3.zero, new Vector3(0f, 0f, LockOnRules.Range + 5f)));
        }

        [Test]
        public void TheCameraTurnsTheShortWayAtACappedRate()
        {
            Assert.AreEqual(90f, LockOnRules.YawTo(Vector3.zero, Vector3.right), .01f);
            Assert.AreEqual(5f, LockOnRules.Steer(0f, 5f, 1f), .01f, "arrives rather than overshooting");
            Assert.AreEqual(LockOnRules.TurnDegreesPerSecond * .01f, LockOnRules.Steer(0f, 90f, .01f), .01f);
            Assert.Less(LockOnRules.Steer(350f, 10f, .01f), 360f, "across north it goes the short way");
            Assert.Greater(Mathf.DeltaAngle(350f, LockOnRules.Steer(350f, 10f, .01f)), 0f);
        }

        [Test]
        public void TheAutomaticLockTakesCloseAndHoldsAStepFurther()
        {
            Vector3 at = new Vector3(3f, 0f, 4f);
            Assert.Less(LockOnRules.AutoRange, LockOnRules.AutoHoldRange, "a step back can't flicker it");
            Assert.LessOrEqual(LockOnRules.AutoHoldRange, LockOnRules.Range, "and the trigger reaches further than either");
            Assert.IsTrue(LockOnRules.InAutoRange(at, at + Vector3.forward * (LockOnRules.AutoRange - .1f)));
            Assert.IsFalse(LockOnRules.InAutoRange(at, at + Vector3.forward * (LockOnRules.AutoRange + .1f)));
            Assert.IsTrue(LockOnRules.AutoHolds(at, at + Vector3.forward * (LockOnRules.AutoRange + .1f)));
            Assert.IsTrue(LockOnRules.AutoHolds(at, at + Vector3.forward * (LockOnRules.AutoHoldRange - .1f)));
            Assert.IsFalse(LockOnRules.AutoHolds(at, at + Vector3.forward * (LockOnRules.AutoHoldRange + .1f)));
            Assert.IsFalse(LockOnRules.InAutoRange(at, at + new Vector3(.5f, LockOnRules.AutoRange, 0f)), "a balcony overhead isn't close");
            Assert.IsFalse(LockOnRules.InAutoRange(at, at + Vector3.forward * (LockOnRules.AutoRange - .1f), .5f), "a blackout shortens it");
            Assert.IsTrue(LockOnRules.InAutoRange(at, at + Vector3.forward * (LockOnRules.AutoRange * .5f - .1f), .5f));
            Assert.IsFalse(LockOnRules.AutoHolds(at, at + Vector3.forward * (LockOnRules.AutoHoldRange - .1f), .5f), "the lock it's got too");
        }

        [Test]
        public void OnlyTheMiddleOfTheViewCounts()
        {
            Assert.AreEqual(0f, LockOnRules.AutoViewScore(new Vector3(.5f, .5f, 5f)), .001f);
            Assert.AreEqual(1f, LockOnRules.AutoViewScore(new Vector3(.5f + LockOnRules.AutoViewWidth, .5f, 5f)), .001f, "the edge of the zone, across");
            Assert.AreEqual(1f, LockOnRules.AutoViewScore(new Vector3(.5f, .5f - LockOnRules.AutoViewHeight, 5f)), .001f, "and up or down");
            Assert.Greater(LockOnRules.AutoViewScore(new Vector3(.5f + LockOnRules.AutoViewWidth, .5f + LockOnRules.AutoViewHeight, 5f)), 1f, "the corners are out");
            Assert.AreEqual(float.PositiveInfinity, LockOnRules.AutoViewScore(new Vector3(.5f, .5f, -1f)), "behind the camera, even on the middle of the screen");
            Assert.Less(LockOnRules.AutoViewScore(new Vector3(.55f, .5f, 8f)), LockOnRules.AutoViewScore(new Vector3(.6f, .5f, 2f)), "nearer the middle wins, not nearer him");
            Assert.Less(.5f + LockOnRules.AutoViewWidth, 1f, "the whole zone is on screen");
            Assert.Greater(.5f - LockOnRules.AutoViewHeight, 0f);
            Assert.IsTrue(LockOnRules.OnScreen(new Vector3(.1f, .9f, 3f)));
            Assert.IsFalse(LockOnRules.OnScreen(new Vector3(.5f, 1.1f, 3f)), "off the top");
            Assert.IsFalse(LockOnRules.OnScreen(new Vector3(.5f, .5f, -3f)), "behind");
            Assert.Greater(LockOnRules.AutoRefusedViewScore, 1f, "let go of, a guest has to go properly out of the zone");
        }

        [Test]
        public void SightLinesGoToTheTorsoAndItsShoulders()
        {
            Assert.AreEqual(LockOnRules.TorsoHeight, LockOnRules.TorsoAbove(false));
            Assert.AreEqual(LockOnRules.CrouchedTorsoHeight, LockOnRules.TorsoAbove(true));
            Assert.Less(LockOnRules.CrouchedTorsoHeight, LockOnRules.TorsoHeight);
            Vector3 from = new Vector3(1f, 1.4f, 1f), torso = new Vector3(4f, 1.2f, 5f);
            Vector3 shoulder = LockOnRules.ShoulderFrom(from, torso);
            Assert.AreEqual(LockOnRules.ShoulderReach, shoulder.magnitude, .001f);
            Assert.AreEqual(0f, shoulder.y, .001f, "level");
            Assert.AreEqual(0f, Vector3.Dot(shoulder, new Vector3(3f, 0f, 4f)), .001f, "square on to whoever's looking");
            Assert.AreEqual(LockOnRules.ShoulderReach, LockOnRules.ShoulderFrom(torso, torso).magnitude, .001f, "even from on top of them");
        }

        [Test]
        public void TheRightStickMovingIsLookingAndADriftIsNot()
        {
            Assert.IsFalse(LockOnRules.LookStickMoved(Vector2.zero, .15f));
            Assert.IsFalse(LockOnRules.LookStickMoved(new Vector2(LockOnRules.AutoStickFloor - .02f, 0f), .15f), "a worn stick's drift, past the deadzone");
            Assert.IsTrue(LockOnRules.LookStickMoved(new Vector2(LockOnRules.AutoStickFloor + .02f, 0f), .15f));
            Assert.IsTrue(LockOnRules.LookStickMoved(new Vector2(0f, -.5f), .15f), "up or down counts");
            Assert.IsFalse(LockOnRules.LookStickMoved(new Vector2(.3f, 0f), .35f), "the player's own bigger deadzone");
            Assert.IsTrue(LockOnRules.LookStickMoved(new Vector2(.4f, 0f), .35f));
        }

        [Test]
        public void ItTakesAMomentToLockAndAMomentAwayToComeBack()
        {
            Assert.IsFalse(LockOnRules.AutoAcquired(10f, 10f));
            Assert.IsFalse(LockOnRules.AutoAcquired(10f, 10f + LockOnRules.AutoAcquireSeconds - .01f));
            Assert.IsTrue(LockOnRules.AutoAcquired(10f, 10f + LockOnRules.AutoAcquireSeconds + .01f));
            Assert.Less(LockOnRules.AutoScanSeconds, LockOnRules.AutoAcquireSeconds, "several looks fit in the moment");
            Assert.Greater(LockOnRules.AutoScanGapSeconds, LockOnRules.AutoScanSeconds);
            Assert.IsFalse(LockOnRules.AutoRefusalOver(10f, 10f + LockOnRules.AutoRefusalSeconds - .01f));
            Assert.IsTrue(LockOnRules.AutoRefusalOver(10f, 10f + LockOnRules.AutoRefusalSeconds + .01f));
        }
    }

    /// <summary>Other players glide at the speed their steps imply, so their walk and run clips don't pulse with the network.</summary>
    public sealed class RemoteMotionRulesTests
    {
        [Test]
        public void SteppedInputGlidesAtASteadySpeed()
        {
            var track = new RemoteTrack();
            Vector3 body = Vector3.zero, synced = Vector3.zero;
            float now = 0f, dt = 1f / 60f, last = 0f;
            var speeds = new System.Collections.Generic.List<float>();
            for (int frame = 0; frame < 240; frame++)
            {
                now += dt;
                if (frame % 2 == 0) synced = new Vector3(0f, 0f, 4f * now);   // 30 steps a second at 4 m/s
                Vector3 next = RemoteMotionRules.Step(ref track, body, synced, now, dt);
                if (frame > 120) speeds.Add((next - body).magnitude / dt);
                body = next; last = now;
            }
            foreach (float speed in speeds) Assert.AreEqual(4f, speed, .6f);
            Assert.AreEqual(4f * last, body.z, .5f, "and it stays with the sender");
        }

        [Test]
        public void StopsWhenStepsStopAndSnapsAcrossTeleports()
        {
            var track = new RemoteTrack();
            Vector3 body = Vector3.zero, synced = Vector3.zero;
            float now = 0f, dt = 1f / 60f;
            for (int frame = 0; frame < 60; frame++) { now += dt; synced = new Vector3(0f, 0f, 3f * now); body = RemoteMotionRules.Step(ref track, body, synced, now, dt); }
            for (int frame = 0; frame < 120; frame++) { now += dt; body = RemoteMotionRules.Step(ref track, body, synced, now, dt); }
            Assert.AreEqual(synced.z, body.z, .05f, "settles on the last step");
            Assert.AreEqual(Vector3.zero, track.velocity);
            var far = new Vector3(50f, 0f, 50f);
            Assert.AreEqual(far, RemoteMotionRules.Step(ref track, body, far, now + dt, dt));
        }
    }
}
