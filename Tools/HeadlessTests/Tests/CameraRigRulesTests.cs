using NUnit.Framework;
using ProjectHollywood.Gameplay;

namespace ProjectHollywood.Headless.Tests
{
    /// <summary>
    /// The close over-the-shoulder camera (GTA V / God of War framing): eye-level pivot, lens off the right shoulder a
    /// couple of metres back, pulling out a little to sprint or look down, and crossing to the left shoulder against a
    /// wall on the right without flickering.
    /// </summary>
    public sealed class CameraRigRulesTests
    {
        [Test]
        public void ItSitsCloseAtHeadHeightOffTheShoulder()
        {
            Assert.That(CameraRigRules.PivotHeight(false), Is.InRange(1.55f, 1.7f), "eye level, not over the head");
            Assert.Less(CameraRigRules.PivotHeight(true), CameraRigRules.PivotHeight(false) - .3f, "crouching brings it down");
            Assert.That(CameraRigRules.BoomLength(0f, 0f), Is.InRange(1.8f, 2.4f), "a couple of metres back, not the old 3.8 m");
            Assert.That(CameraRigRules.ShoulderOffset, Is.InRange(.45f, .7f), "well off to one side: the hero fills the left third");
        }

        [Test]
        public void SprintingAndLookingDownPullItOut()
        {
            float rest = CameraRigRules.BoomLength(0f, 0f);
            Assert.Greater(CameraRigRules.BoomLength(0f, 1f), rest + .3f, "sprinting opens up the view ahead");
            Assert.AreEqual(rest, CameraRigRules.BoomLength(-30f, 0f), 1e-5, "looking up stays close");
            Assert.Greater(CameraRigRules.BoomLength(50f, 0f), rest + .4f, "looking down pulls back to see the ground");
            Assert.AreEqual(CameraRigRules.BoomLength(50f, 1f), CameraRigRules.BoomLength(80f, 2f), 1e-5, "both are capped");
            Assert.Less(CameraRigRules.BoomLength(90f, 1f), 3.2f, "never back out to the old chase distance");
        }

        [Test]
        public void AWallOnTheRightSendsItOverTheLeftShoulderAndBack()
        {
            float right = 1f, open = CameraRigRules.ShoulderOffset;
            Assert.AreEqual(1f, CameraRigRules.Shoulder(right, open, open), "the right shoulder by default");
            Assert.AreEqual(-1f, CameraRigRules.Shoulder(right, .1f, open), "hugging a wall on the right");
            Assert.AreEqual(1f, CameraRigRules.Shoulder(right, .1f, .12f), "a corridor too narrow for either: stay");
            // Coming back needs clearly more room than leaving did, so a wall edge cannot make it flick across and back.
            Assert.AreEqual(-1f, CameraRigRules.Shoulder(-1f, CameraRigRules.SwapRoom + .05f, open), "not back yet");
            Assert.AreEqual(1f, CameraRigRules.Shoulder(-1f, CameraRigRules.SwapBackRoom, open), "back once the right opens up");
            Assert.AreEqual(1f, CameraRigRules.Shoulder(-1f, .3f, .05f), "the left is the tighter side now");
        }

        [Test]
        public void TheDistanceSettingStepsBackAndUp()
        {
            Assert.AreEqual(CameraRigRules.BoomLength(0f, 0f), CameraRigRules.BoomLength(0f, 0f, 0), 1e-5, "Close is the default rig");
            Assert.AreEqual(CameraRigRules.PivotHeight(false), CameraRigRules.PivotHeight(false, 0), 1e-5);
            Assert.AreEqual(CameraRigRules.ShoulderOffset, CameraRigRules.ShoulderFor(0), 1e-5);
            for (int d = 1; d < CameraRigRules.DistanceNames.Length; d++)
            {
                Assert.Greater(CameraRigRules.BoomLength(10f, 0f, d), CameraRigRules.BoomLength(10f, 0f, d - 1) + .5f, CameraRigRules.DistanceNames[d]);
                Assert.GreaterOrEqual(CameraRigRules.PivotHeight(true, d), CameraRigRules.PivotHeight(true, d - 1));
                Assert.Less(CameraRigRules.ShoulderFor(d), CameraRigRules.ShoulderFor(d - 1));
            }
            Assert.Less(CameraRigRules.BoomLength(90f, 1f, 2), 5f, "Far is still a third-person camera, not an aerial");
            Assert.AreEqual(0, CameraRigRules.ClampDistance(-3)); Assert.AreEqual(2, CameraRigRules.ClampDistance(7));
        }

        [Test]
        public void ALeftShoulderPreferenceMirrorsTheSwap()
        {
            float open = CameraRigRules.ShoulderOffset;
            Assert.AreEqual(-1f, CameraRigRules.Shoulder(-1f, open, open, -1f), "rests on the left");
            Assert.AreEqual(1f, CameraRigRules.Shoulder(-1f, open, .1f, -1f), "a wall on the left sends it right");
            Assert.AreEqual(1f, CameraRigRules.Shoulder(1f, open, CameraRigRules.SwapRoom + .05f, -1f), "not back yet");
            Assert.AreEqual(-1f, CameraRigRules.Shoulder(1f, open, CameraRigRules.SwapBackRoom, -1f), "back to the left once it opens up");
            Assert.AreEqual(CameraRigRules.Shoulder(1f, .1f, open), CameraRigRules.Shoulder(1f, .1f, open, 1f), "right preference is the old rule");
        }

        [Test]
        public void ASpectatorsViewFollowsARunnerOnlyOnceTheViewerStopsSteering()
        {
            const float fresh = CameraRigRules.SpectatorFollowDelay + .5f, walking = CameraRigRules.SpectatorFollowSpeed + 2f;
            Assert.AreEqual(10f, CameraRigRules.SpectatorFollowYaw(10f, 200f, CameraRigRules.SpectatorFollowDelay - .1f, walking, .016f),
                "a look the viewer just made is theirs to keep");
            Assert.AreEqual(10f, CameraRigRules.SpectatorFollowYaw(10f, 200f, fresh, CameraRigRules.SpectatorFollowSpeed - .1f, .016f),
                "someone standing still (hiding) keeps the view the viewer chose");
            Assert.AreEqual(10f, CameraRigRules.SpectatorFollowYaw(10f, 200f, fresh, walking, 0f), "no time passed, no swing");
            Assert.Greater(CameraRigRules.SpectatorFollowYaw(10f, 100f, fresh, walking, .016f), 10f, "idle viewer, runner on the move: it swings round");
            Assert.AreEqual(90f, CameraRigRules.SpectatorFollowYaw(90f, 90f, fresh, walking, .016f), "already behind them: nothing to do");
        }

        [Test]
        public void TheSwingTakesTheShortWayRoundAndSettlesBehindThem()
        {
            const float idle = 10f, speed = 5f;
            // Across the 0/360 seam in both directions: 350 -> 10 is +20 degrees, not -340.
            float up = CameraRigRules.SpectatorFollowYaw(350f, 10f, idle, speed, .1f);
            Assert.That(CameraRigRules.DeltaAngle(350f, up), Is.GreaterThan(0f).And.LessThanOrEqualTo(20f), "round through north, the short way");
            float down = CameraRigRules.SpectatorFollowYaw(10f, 350f, idle, speed, .1f);
            Assert.That(CameraRigRules.DeltaAngle(10f, down), Is.LessThan(0f).And.GreaterThanOrEqualTo(-20f), "and back the other way");

            foreach (float start in new[] { 0f, 45f, 179f, 181f, 270f, 359.9f })
            {
                float yaw = start, last = 999f; int frames = 0;
                while (frames < 600 && System.Math.Abs(CameraRigRules.DeltaAngle(yaw, 90f)) > .01f)
                {
                    float before = System.Math.Abs(CameraRigRules.DeltaAngle(yaw, 90f));
                    yaw = CameraRigRules.SpectatorFollowYaw(yaw, 90f, idle, speed, 1f / 60f);
                    float after = System.Math.Abs(CameraRigRules.DeltaAngle(yaw, 90f));
                    Assert.LessOrEqual(after, before + 1e-3f, $"from {start}: it never swings the wrong way or overshoots");
                    Assert.That(yaw, Is.GreaterThanOrEqualTo(0f).And.LessThan(360f), "stays a plain heading");
                    last = after; frames++;
                }
                Assert.Less(last, .02f, $"from {start}: it arrives");
                Assert.Less(frames / 60f, 4f, $"from {start}: it takes seconds, not minutes");
            }
        }

        [Test]
        public void TheSwingIsAGentleDriftNotAWhip()
        {
            const float dt = 1f / 30f;
            float step = CameraRigRules.DeltaAngle(0f, CameraRigRules.SpectatorFollowYaw(0f, 180f, 10f, 5f, dt));
            Assert.LessOrEqual(step, CameraRigRules.SpectatorFollowMaxRate * dt + 1e-3f, "a half turn away still moves at the cap");
            float nearly = CameraRigRules.DeltaAngle(0f, CameraRigRules.SpectatorFollowYaw(0f, 3f, 10f, 5f, dt));
            Assert.That(nearly, Is.GreaterThanOrEqualTo(CameraRigRules.SpectatorFollowMinRate * dt - 1e-3f).Or.EqualTo(3f).Within(1e-3f), "a few degrees off still closes");
            Assert.Less(CameraRigRules.SpectatorFollowMinRate, CameraRigRules.SpectatorFollowMaxRate);
        }
    }
}
