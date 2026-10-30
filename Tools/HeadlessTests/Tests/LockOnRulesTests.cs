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
