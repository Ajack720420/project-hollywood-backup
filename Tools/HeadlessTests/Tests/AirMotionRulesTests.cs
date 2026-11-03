using NUnit.Framework;
using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using UnityEngine;

namespace ProjectHollywood.Headless.Tests
{
    public sealed class AirMotionRulesTests
    {
        private const float Probe = .4f, Tick = 1f / 120f;

        // What MotionDriver sees of a jump or a step off a ledge with the game's jump and gravity: the ground probe
        // reaches 0.4 m below the feet, so air time starts late and ends early, and the drop is measured from the
        // highest point to where the probe finds the floor. The character is taken to be over the lower floor from
        // the first frame, which can only lengthen the air time.
        private static AirPose Observe(bool jump, float dropHeight, out float air, out float drop)
        {
            var config = new GameConfig();
            float g = -config.gravity, v = jump ? Mathf.Sqrt(2f * g * config.jumpHeight) : 0f, y = dropHeight, top = y;
            air = 0f; drop = 0f;
            var worst = AirPose.None;
            do
            {
                v -= g * Tick; y += v * Tick;
                if (y < Probe) { if (air > 0f) { drop = top - y; break; } continue; }
                air += Tick; top = Mathf.Max(top, y);
                var pose = AirMotionRules.Pose(air, jump);
                if (pose > worst) worst = pose;
            } while (y > 0f);
            return worst;
        }

        [Test]
        public void AFlatJumpNeverFlailsOrCrouchesOnLanding()
        {
            Assert.AreEqual(AirPose.Jump, Observe(true, 0f, out float air, out float drop), $"air {air:0.00}s");
            Assert.IsFalse(AirMotionRules.HardLanding(drop), $"flat jump drop {drop:0.00} m");
        }

        [TestCase(.5f)] [TestCase(1f)] [TestCase(1.5f)] [TestCase(2f)]
        public void JumpingDownOffSomethingShortLandsSoftly(float height)
        {
            Assert.AreEqual(AirPose.Jump, Observe(true, height, out float air, out float drop), $"air {air:0.00}s");
            Assert.IsFalse(AirMotionRules.HardLanding(drop), $"jump down {height} m: drop {drop:0.00} m");
        }

        [TestCase(.5f)] [TestCase(1f)] [TestCase(2f)]
        public void SteppingOffSomethingShortKeepsWalking(float height)
        {
            Assert.AreEqual(AirPose.None, Observe(false, height, out float air, out float drop), $"air {air:0.00}s");
            Assert.IsFalse(AirMotionRules.HardLanding(drop), $"step off {height} m: drop {drop:0.00} m");
        }

        [TestCase(4f)] [TestCase(6f)]
        public void ARealFallStillFallsAndLandsHard(float height)
        {
            Assert.AreEqual(AirPose.Fall, Observe(false, height, out float air, out float drop), $"air {air:0.00}s");
            Assert.IsTrue(AirMotionRules.HardLanding(drop), $"{height} m fall: drop {drop:0.00} m");
        }

        [Test]
        public void JumpingOffARoofEndsInTheFallingLoop()
        {
            Assert.AreEqual(AirPose.Fall, Observe(true, 5f, out float air, out _), $"air {air:0.00}s");
        }

        [Test]
        public void TakeOffSkipsTheCrouchAndHoldsItsLastFrame()
        {
            Assert.AreEqual(AirMotionRules.JumpClipStart, AirMotionRules.JumpClipTime(0f, .52f), 1e-5f);
            Assert.AreEqual(.52f, AirMotionRules.JumpClipTime(.9f, .52f), 1e-5f);
            Assert.AreEqual(.1f, AirMotionRules.JumpClipTime(.5f, .1f), 1e-5f, "a clip shorter than the skip holds its end");
        }
    }
}
