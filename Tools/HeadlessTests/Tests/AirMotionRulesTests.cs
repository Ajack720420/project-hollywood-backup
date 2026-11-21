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

        // ---- phase 5: the flight by vertical speed, and landings

        // The flight phase a jump shows at each tick from where the probe loses the floor to where it finds it again.
        private static void Flight(float dropHeight, out float firstPhase, out float lastPhase, out bool backwards, out AirPose worst)
        {
            var config = new GameConfig();
            float g = -config.gravity, launch = AirMotionRules.LaunchSpeed(config.jumpHeight, config.gravity), v = launch, y = dropHeight, air = 0f, shown = 0f;
            firstPhase = -1f; lastPhase = 0f; backwards = false; worst = AirPose.None;
            do
            {
                v -= g * Tick; y += v * Tick;
                if (y < Probe) { if (air > 0f) break; continue; }
                air += Tick;
                float phase = AirMotionRules.FlightPhase(v, launch);
                if (dropHeight == 0f) Assert.AreEqual(phase, AirMotionRules.TimedFlightPhase(air, launch, -g, Probe), .02f, "on flat ground the timed phase is the thrown body's");
                if (firstPhase < 0f) firstPhase = phase;
                float time = AirMotionRules.FlightClipTime(phase, AirMotionRules.StandTakeOff, AirMotionRules.StandTouchDown, shown);
                if (time < shown) backwards = true;
                shown = time; lastPhase = phase;
                var pose = AirMotionRules.Pose(air, true, v, launch);
                if (pose > worst) worst = pose;
            } while (y > 0f);
        }

        [Test]
        public void AFlatJumpPlaysItsWholeFlightByVerticalSpeed()
        {
            var config = new GameConfig();
            Assert.AreEqual(Mathf.Sqrt(2f * 22f * 1.25f), AirMotionRules.LaunchSpeed(config.jumpHeight, config.gravity), 1e-3f);
            Flight(0f, out float first, out float last, out bool backwards, out var worst);
            Assert.Less(first, .12f, "the clip picks up near its take-off");
            Assert.Greater(last, .85f, "and is nearly at its touch-down when the probe finds the floor");
            Assert.IsFalse(backwards, "never played backwards");
            Assert.AreEqual(AirPose.Jump, worst, "never the falling loop");
            Assert.AreEqual(.5f, AirMotionRules.FlightPhase(0f, 7.4f), 1e-6f, "the top is the middle of the flight");
        }

        [Test]
        public void AJumpOffAHighLedgeGoesToTheFallingLoop()
        {
            Flight(1f, out _, out _, out _, out var oneMetre);
            Flight(3f, out _, out _, out _, out var threeMetres);
            Assert.AreEqual(AirPose.Jump, oneMetre, "a jump off a metre is still the jump");
            Assert.AreEqual(AirPose.Fall, threeMetres, "falling well past its own landing speed: the loop");
        }

        [Test]
        public void TheFlightHoldsShortOfTouchDownAndPicksTheRunningJumpAtSpeed()
        {
            float end = AirMotionRules.StandTouchDown - 1f / 30f;
            Assert.AreEqual(end, AirMotionRules.FlightClipTime(1.4f, AirMotionRules.StandTakeOff, AirMotionRules.StandTouchDown, 0f), 1e-5f);
            Assert.AreEqual(.6f, AirMotionRules.FlightClipTime(.1f, AirMotionRules.StandTakeOff, AirMotionRules.StandTouchDown, .6f), 1e-5f, "never back");
            Assert.IsTrue(AirMotionRules.RunningJump(6f)); Assert.IsFalse(AirMotionRules.RunningJump(1f));
            Assert.IsTrue(AirMotionRules.FlightWindow("jump_run", out float off, out float down) && off < down);
            Assert.IsFalse(AirMotionRules.FlightWindow("jump", out _, out _), "the old take-off clip has no flight of its own");
        }

        [Test]
        public void EachLandingShowsWhatItShould()
        {
            Observe(true, 0f, out _, out float flatJump);
            Assert.AreEqual(AirMotionRules.LandKind.Stand, AirMotionRules.Landing(flatJump, 0f), $"a flat jump standing still ({flatJump:0.00} m)");
            Assert.AreEqual(AirMotionRules.LandKind.Dip, AirMotionRules.Landing(flatJump, 6f), "a running jump: the gait runs on through a dip");
            Assert.AreEqual(AirMotionRules.LandKind.None, AirMotionRules.Landing(.15f, 6f), "a kerb");
            Assert.AreEqual(AirMotionRules.LandKind.Hard, AirMotionRules.Landing(3.5f, 0f));
            Assert.AreEqual(AirMotionRules.LandKind.Roll, AirMotionRules.Landing(3.5f, 6f), "a hard landing at a run rolls");
        }

        [Test]
        public void TheDipIsSizedByTheImpactAndSpringsBack()
        {
            Assert.AreEqual(0f, AirMotionRules.DipDepth(2f), "a hop: nothing");
            float jump = AirMotionRules.DipDepth(7.4f), drop = AirMotionRules.DipDepth(9.4f);
            Assert.Greater(jump, .05f); Assert.Greater(drop, jump, "a bigger drop dips deeper");
            Assert.AreEqual(AirMotionRules.DipMost, AirMotionRules.DipDepth(30f), 1e-6f);
            Assert.AreEqual(0f, AirMotionRules.Dip(.1f, -.01f), "nothing before the feet touch");
            Assert.AreEqual(.1f, AirMotionRules.Dip(.1f, AirMotionRules.DipPeakSeconds), 1e-5f, "deepest at the peak");
            Assert.Less(AirMotionRules.Dip(.1f, .4f), .01f, "back up within 0.4 s");
            Assert.AreEqual(0f, AirMotionRules.Dip(.1f, 1f));
            float gap = .4f;
            Assert.AreEqual(.4f / 8f, AirMotionRules.SecondsToTouch(gap, 8f), 1e-6f, "the feet touch when they have fallen the gap");
            Assert.LessOrEqual(AirMotionRules.SecondsToTouch(gap, 0f), .15f);
        }
    }
}
