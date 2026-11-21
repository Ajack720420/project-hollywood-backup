using NUnit.Framework;
using ProjectHollywood.Gameplay;
using UnityEngine;

namespace ProjectHollywood.Headless.Tests
{
    // Vaults played by distance, eased lines and hands on the top (locomotion plan phase 5).
    public sealed class VaultRulesTests
    {
        [Test]
        public void TheEasedLineKeepsItsEndsAndTimeAndSlowsAtEachEnd()
        {
            Assert.AreEqual(0f, VaultRules.Ease(0f), 1e-6f);
            Assert.AreEqual(1f, VaultRules.Ease(1f), 1e-6f);
            Assert.AreEqual(.5f, VaultRules.Ease(.5f), 1e-6f, "half the time, half the line");
            float last = 0f;
            for (float t = .01f; t <= 1f; t += .01f)
            {
                float e = VaultRules.Ease(t);
                Assert.Greater(e, last, "never goes back along the line"); last = e;
            }
            float startSpeed = VaultRules.Ease(.01f) / .01f, middleSpeed = (VaultRules.Ease(.51f) - VaultRules.Ease(.49f)) / .02f;
            Assert.AreEqual(1f - VaultRules.EaseAmount, startSpeed, .01f, "slower into the vault");
            Assert.AreEqual(1f + VaultRules.EaseAmount, middleSpeed, .01f, "faster over the top");
        }

        [Test]
        public void ProgressIsTheShareOfTheFlatLine()
        {
            var from = new Vector3(0f, 0f, 0f); var to = new Vector3(0f, 0f, 4f);
            Assert.AreEqual(0f, VaultRules.Progress(from, from, to), 1e-6f);
            Assert.AreEqual(.5f, VaultRules.Progress(new Vector3(.3f, .8f, 2f), from, to), 1e-6f, "height and a little to the side do not count");
            Assert.AreEqual(1f, VaultRules.Progress(new Vector3(0f, 0f, 9f), from, to), 1e-6f, "past the end: the end");
            Assert.AreEqual(0f, VaultRules.Progress(new Vector3(0f, 0f, -1f), from, to), 1e-6f, "behind the start: the start");
            Assert.AreEqual(1f, VaultRules.Progress(from, from, from), 1e-6f, "no line: done");
        }

        [Test]
        public void TheClipStretchesToTheVaultByItsOwnTravel()
        {
            // A clip that covers its first metre slowly and its second quickly (10 frames a second).
            float[] travel = { 0f, .1f, .2f, .3f, .4f, .5f, .6f, .7f, .8f, .9f, 1f, 1.25f, 1.5f, 1.75f, 2f };
            Assert.AreEqual(0f, VaultRules.ClipTime(0f, 0f, 1.4f, travel, 10f), 1e-5f);
            Assert.AreEqual(1.4f, VaultRules.ClipTime(1f, 0f, 1.4f, travel, 10f), 1e-5f);
            Assert.AreEqual(1f, VaultRules.ClipTime(.5f, 0f, 1.4f, travel, 10f), 1e-4f, "half the way is at one second, not 0.7");
            Assert.AreEqual(.7f, VaultRules.ClipTime(.5f, 0f, 1.4f, null, 10f), 1e-5f, "no travel baked: by the share of the time");
            float last = 0f;
            for (float p = 0f; p <= 1f; p += .05f) { float t = VaultRules.ClipTime(p, 0f, 1.4f, travel, 10f); Assert.GreaterOrEqual(t, last - 1e-6f); last = t; }
        }

        [Test]
        public void EachKindHasItsClipAndAHurdleIsTheLeapsFlight()
        {
            Assert.AreEqual("vault", VaultRules.ClipFor(VaultKind.Tall));
            Assert.AreEqual("jump_run", VaultRules.ClipFor(VaultKind.Low));
            Assert.AreEqual("dive", VaultRules.ClipFor(VaultKind.Window));
            Assert.AreEqual("swim_out", VaultRules.ClipFor(VaultKind.HaulOut));
            VaultRules.Span(VaultKind.Low, .9f, out float from, out float to);
            Assert.AreEqual(AirMotionRules.RunTakeOff, from, 1e-6f); Assert.AreEqual(AirMotionRules.RunTouchDown, to, 1e-6f);
            VaultRules.Span(VaultKind.Tall, 1.44f, out from, out to);
            Assert.AreEqual(0f, from); Assert.AreEqual(1.44f, to);
        }

        [Test]
        public void HandsGoDownForThePlantAndOnlyOnATopInReach()
        {
            Assert.AreEqual(0f, VaultRules.HandPlant(0f - .02f));
            Assert.AreEqual(1f, VaultRules.HandPlant((VaultRules.PlantFrom + VaultRules.PlantUntil) * .5f), 1e-5f);
            Assert.AreEqual(0f, VaultRules.HandPlant(.5f));
            Assert.Greater(VaultRules.HandPlant(VaultRules.PlantFrom - .02f), 0f, "fading in");
            Assert.Less(VaultRules.HandPlant(VaultRules.PlantFrom - .02f), 1f);
            Assert.IsTrue(VaultRules.CanPlant(1.1f, .9f), "a top 20 cm below the hand");
            Assert.IsFalse(VaultRules.CanPlant(1.4f, .8f), "60 cm below: the clip's hand stays");
            Assert.IsFalse(VaultRules.CanPlant(1f, 1.4f), "well above the hand");
        }

        [Test]
        public void ATallVaultPutsItsPlantWhereTheObstacleIs()
        {
            // A 3.4 m line whose obstacle begins 1.65 m along: the pelvis 0.4 m short of where the hands go down, 0.15 m past the edge.
            float plantAt = VaultRules.PlantProgress(1.65f, 3.4f);
            Assert.AreEqual((1.65f + .15f - .4f) / 3.4f, plantAt, 1e-5f);
            Assert.AreEqual(.1f, VaultRules.AlignedShare(plantAt, plantAt, .1f), 1e-5f, "at the plant the clip is at its plant");
            Assert.Less(VaultRules.AlignedShare(0f, plantAt, .1f), 0f, "started well short: the gait runs on first");
            Assert.AreEqual(1f, VaultRules.AlignedShare(1f, plantAt, .1f), 1e-6f);
            float last = -2f, startAt = -1f;
            for (float p = 0f; p <= 1f; p += .02f)
            {
                float s = VaultRules.AlignedShare(p, plantAt, .1f);
                if (s >= 0f && startAt < 0f) startAt = p;
                Assert.GreaterOrEqual(s, last); last = s;
            }
            Assert.AreEqual((plantAt - .1f) / .9f, startAt, .021f, "the clip starts where, played at the line's pace, it plants on time");
            // Started close: the run-up plays quicker, in two pieces that meet at the plant.
            float close = VaultRules.PlantProgress(.4f, 3f);
            Assert.AreEqual(0f, VaultRules.AlignedShare(0f, close, .1f), 1e-6f);
            Assert.AreEqual(.1f, VaultRules.AlignedShare(close, close, .1f), 1e-5f);
            Assert.AreEqual(.05f, VaultRules.PlantProgress(-3f, 3.4f), 1e-6f, "never before the line starts");
            Assert.AreEqual(.3f, VaultRules.PlantProgress(1f, 0f), 1e-6f, "no line: a fixed guess");
        }

        [Test]
        public void HandsAreHeldWhileTheBodyCrossesTheTop()
        {
            float plantAt = .45f, releaseAt = VaultRules.ReleaseProgress(2.1f, 3.9f, plantAt);
            Assert.AreEqual((2.1f + VaultRules.ReleasePast) / 3.9f, releaseAt, 1e-5f);
            Assert.AreEqual(0f, VaultRules.HandHold(.2f, plantAt, releaseAt));
            Assert.AreEqual(1f, VaultRules.HandHold((plantAt + releaseAt) * .5f, plantAt, releaseAt), 1e-5f);
            Assert.AreEqual(0f, VaultRules.HandHold(.95f, plantAt, releaseAt));
            Assert.Greater(VaultRules.HandHold(plantAt - .02f, plantAt, releaseAt), 0f, "fading in");
            Assert.AreEqual(plantAt + VaultRules.HoldFade, VaultRules.ReleaseProgress(0f, 3.9f, plantAt), 1e-6f, "never lets go before it took hold");
        }

        [Test]
        public void TheBodyLosesTheArcAndRisesForATallerObstacle()
        {
            Assert.AreEqual(0f, VaultRules.ArcAt(0f, .8f), 1e-6f);
            Assert.AreEqual(.8f, VaultRules.ArcAt(.5f, .8f), 1e-6f);
            Assert.AreEqual(0f, VaultRules.ArcAt(1f, .8f), 1e-5f);
            Assert.AreEqual(0f, VaultRules.Lift(VaultRules.ClipBoxTop, .5f), 1e-6f, "the clip's own box: as baked");
            Assert.AreEqual(.12f, VaultRules.Lift(1f, .5f), 1e-5f, "a metre box: 12 cm higher over the top");
            Assert.AreEqual(0f, VaultRules.Lift(1.2f, 0f), 1e-6f, "nothing at either end");
            Assert.AreEqual(.5f, VaultRules.Lift(3f, .5f), 1e-6f, "never more than half a metre");
        }

        [Test]
        public void TheRollAfterADiveRunsFasterWhenRunningOutOfIt()
        {
            Assert.AreEqual(VaultRules.RollRate, VaultRules.RollPlayRate(0f), 1e-6f);
            Assert.Greater(VaultRules.RollPlayRate(6f), VaultRules.RollRate);
            Assert.LessOrEqual(VaultRules.RollPlayRate(20f), 2.6f);
        }
    }
}
