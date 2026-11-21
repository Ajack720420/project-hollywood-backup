using NUnit.Framework;
using ProjectHollywood.Gameplay;
using UnityEngine;

namespace ProjectHollywood.Headless.Tests
{
    // Which way the drawn body faces (locomotion plan phase 2): travel or strafe stance, how fast it turns, standing still
    // while the look moves, and which shoulder the head looks back over.
    public sealed class FacingRulesTests
    {
        private const float Dt = 1f / 60f;

        private static FacingRules.State Run(FacingRules.State s, float seconds, float look, bool moving, float travel, float speed, float maxTurn)
        {
            for (float t = 0f; t < seconds; t += Dt) FacingRules.Step(ref s, look, moving, travel, speed, maxTurn, Dt);
            return s;
        }

        private static float Off(FacingRules.State s, float look) => Mathf.DeltaAngle(look, s.bodyYaw);

        [Test]
        public void StanceLimitsPerCharacterAndState()
        {
            Assert.AreEqual(180f, FacingRules.MaxTurn(false, false, false));
            Assert.AreEqual(120f, FacingRules.MaxTurn(true, false, false), "Diddy never shows his back to where he can hit");
            Assert.AreEqual(90f, FacingRules.MaxTurn(false, false, true), "flashlight on");
            Assert.AreEqual(0f, FacingRules.MaxTurn(true, true, false), "aiming, locked on or attacking squares up");
            Assert.IsFalse(FacingRules.Strafe(179f, 180f, true), "a guest never has to strafe");
            Assert.IsTrue(FacingRules.Strafe(10f, 0f, false), "squared up always strafes");
            Assert.IsTrue(FacingRules.Strafe(130f, 120f, false));
            Assert.IsTrue(FacingRules.Strafe(110f, 120f, true), "hysteresis: stays strafing inside the limit");
            Assert.IsFalse(FacingRules.Strafe(95f, 120f, true), "until well inside it");
            Assert.IsFalse(FacingRules.Strafe(110f, 120f, false));
        }

        [Test]
        public void MovingTheBodyTurnsToTheTravelAndBack()
        {
            var s = new FacingRules.State();
            s = Run(s, .6f, 0f, true, 90f, 6f, 180f);
            Assert.AreEqual(90f, Off(s, 0f), 1f, "a guest running right faces right");
            Assert.IsFalse(s.strafing);
            s = Run(s, .6f, 0f, true, 180f, 6f, 180f);
            Assert.AreEqual(180f, Mathf.Abs(Off(s, 0f)), 1f, "and runs toward the camera when backing off");
            // Diddy backing up: past his limit, he strafes (faces the look and backpedals).
            var d = Run(new FacingRules.State(), .6f, 0f, true, 180f, 5.25f, 120f);
            Assert.IsTrue(d.strafing); Assert.AreEqual(0f, Off(d, 0f), 1f);
            d = Run(d, .6f, 0f, true, 90f, 5.25f, 120f);
            Assert.IsFalse(d.strafing); Assert.AreEqual(90f, Off(d, 0f), 1f, "to the side he turns his body");
        }

        [Test]
        public void TheTurnIsQuickButNotASnap()
        {
            var s = new FacingRules.State();
            FacingRules.Step(ref s, 0f, false, 0f, 0f, 180f, Dt);
            float last = s.bodyYaw, fastest = 0f;
            for (int i = 0; i < 60; i++)
            {
                FacingRules.Step(ref s, 0f, true, 180f, 6f, 180f, Dt);
                fastest = Mathf.Max(fastest, Mathf.Abs(Mathf.DeltaAngle(last, s.bodyYaw)) / Dt);
                last = s.bodyYaw;
            }
            Assert.AreEqual(180f, Mathf.Abs(Off(s, 0f)), 1f, "a reversal finishes within a second");
            Assert.LessOrEqual(fastest, FacingRules.SprintTurnRate * 1.05f, "no faster than the sprint's turn rate");
            Assert.Greater(fastest, 100f);
            // Large frame times do not blow up the spring.
            var big = new FacingRules.State();
            for (int i = 0; i < 20; i++) FacingRules.Step(ref big, 0f, true, 90f, 6f, 180f, .1f);
            Assert.AreEqual(90f, Off(big, 0f), 1f);
        }

        [Test]
        public void StandingTheBodyHoldsUntilTheLookIsFarOff()
        {
            var s = Run(new FacingRules.State(), .5f, 0f, false, 0f, 0f, 180f);
            // Look around 60 degrees each way: the body does not move.
            float start = s.bodyYaw;
            for (float t = 0f; t < 4f; t += Dt) FacingRules.Step(ref s, 60f * Mathf.Sin(t / 4f * Mathf.PI * 2f), false, 0f, 0f, 180f, Dt);
            Assert.AreEqual(0f, Mathf.DeltaAngle(start, s.bodyYaw), .01f, "looking around inside 70 degrees leaves the body alone");
            // Past 70 degrees the body turns round to the look, all the way.
            s = Run(s, 1.2f, 100f, false, 0f, 0f, 180f);
            Assert.AreEqual(0f, Off(s, 100f), FacingRules.RealignDone);
            Assert.IsFalse(s.realigning);
            // A look that keeps sweeping after the turn back starts does not drag the body round with it for good.
            var c = Run(new FacingRules.State(), .5f, 0f, false, 0f, 0f, 180f);
            int frames = 0, turning = 0;
            for (float t = 0f; t < 6f; t += Dt)
            {
                FacingRules.Step(ref c, 80f * Mathf.Sin(t / 3f * Mathf.PI * 2f), false, 0f, 0f, 180f, Dt);
                frames++; if (c.realigning) turning++;
            }
            Assert.Less(turning, frames / 2, "short turns to keep up with a wide sweep, not one endless chase");
        }

        [Test]
        public void AfterAStopTheBodyComesBackToTheLook()
        {
            var s = Run(new FacingRules.State(), .8f, 0f, true, 90f, 6f, 180f);
            s = Run(s, .2f, 0f, false, 0f, 0f, 180f);
            Assert.AreEqual(90f, Off(s, 0f), 2f, "just stopped: still facing where it ran");
            s = Run(s, 1.2f, 0f, false, 0f, 0f, 180f);
            Assert.AreEqual(0f, Off(s, 0f), FacingRules.RealignDone, "shortly after, square to the look again");
            // Aiming while standing squares up at once.
            var a = Run(new FacingRules.State(), .5f, 0f, false, 0f, 0f, 180f);
            a = Run(a, .1f, 40f, false, 0f, 0f, 180f);
            Assert.AreEqual(-40f, Off(a, 40f), 1f);
            a = Run(a, .6f, 40f, false, 0f, 0f, 0f);
            Assert.AreEqual(0f, Off(a, 40f), FacingRules.RealignDone);
        }

        [Test]
        public void TurnsOnTheSpotStepWithTheNearestClip()
        {
            Assert.IsTrue(FacingRules.PlanStepTurn(60f, 44f, 88f, out bool use90, out float scale));
            Assert.IsFalse(use90); Assert.AreEqual(60f / 44f, scale, 1e-4f, "the 45 clip scaled to 60 degrees");
            Assert.IsTrue(FacingRules.PlanStepTurn(-150f, -44f, -88f, out use90, out scale));
            Assert.IsTrue(use90); Assert.AreEqual(150f / 88f, scale, 1e-4f, "left 150: the left 90 clip, longer steps");
            Assert.IsFalse(FacingRules.PlanStepTurn(15f, 44f, 88f, out _, out _), "a small turn stays smooth");
            Assert.IsFalse(FacingRules.PlanStepTurn(90f, 44f, -88f, out _, out _), "a clip that turns the other way is not used");
            Assert.IsFalse(FacingRules.PlanStepTurn(180f, 44f, 60f, out _, out _), "nor one that would need scaling past 2.2");
        }

        [Test]
        public void BreathBuildsInASprintAndFadesStanding()
        {
            float e = 0f;
            for (float t = 0f; t < 5f; t += 1f / 60f) e = FacingRules.Exertion(e, 6f, 1f / 60f);
            Assert.AreEqual(1f, e, 1e-4f, "five seconds of sprinting");
            for (float t = 0f; t < 4f; t += 1f / 60f) e = FacingRules.Exertion(e, 0f, 1f / 60f);
            Assert.AreEqual(.5f, e, .02f, "half gone after four seconds standing");
            for (float t = 0f; t < 10f; t += 1f / 60f) e = FacingRules.Exertion(e, 1.8f, 1f / 60f);
            Assert.AreEqual(0f, e, 1e-4f, "walking does not keep you out of breath");
        }

        [Test]
        public void TheHeadKeepsToOneShoulder()
        {
            int side = 0;
            Assert.AreEqual(40f, FacingRules.ShoulderSide(40f, ref side)); Assert.AreEqual(1, side);
            Assert.AreEqual(170f, FacingRules.ShoulderSide(170f, ref side));
            Assert.AreEqual(190f, FacingRules.ShoulderSide(-170f, ref side), 1e-4f, "past straight behind it stays over the right shoulder");
            Assert.AreEqual(-50f, FacingRules.ShoulderSide(-50f, ref side), "back inside 60 degrees it may change sides");
            Assert.AreEqual(-1, side);
        }
    }
}
