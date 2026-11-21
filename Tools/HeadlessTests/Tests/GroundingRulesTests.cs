using NUnit.Framework;
using ProjectHollywood.Gameplay;
using UnityEngine;

namespace ProjectHollywood.Headless.Tests
{
    // Feet on the ground (locomotion plan phase 3): the height spring, where a foot goes, the pelvis drop and the foot lock.
    public sealed class GroundingRulesTests
    {
        private const float Dt = 1f / 60f;

        [Test]
        public void AStepUpIsAGlideNotAPop()
        {
            float shown = 0f, v = 0f, fastest = 0f, last = 0f;
            for (int i = 0; i < 30; i++)
            {
                shown = GroundingRules.FollowHeight(shown, .4f, ref v, GroundingRules.HeightSmoothSeconds, Dt);
                fastest = Mathf.Max(fastest, (shown - last) / Dt); last = shown;
            }
            Assert.AreEqual(.4f, shown, .01f, "it gets there within half a second");
            Assert.Less(fastest, 6f, "a 0.4 m step no longer moves the drawn body at 24 m/s (one physics tick)");
            float s2 = 0f, v2 = 0f;
            s2 = GroundingRules.FollowHeight(s2, 3f, ref v2, GroundingRules.HeightSmoothSeconds, Dt);
            Assert.AreEqual(3f, s2, 1e-5f, "a teleport or a long fall's end is taken at once");
            // Never past the target.
            float s3 = 0f, v3 = 0f;
            for (int i = 0; i < 120; i++) { s3 = GroundingRules.FollowHeight(s3, .3f, ref v3, GroundingRules.HeightSmoothSeconds, .1f); Assert.LessOrEqual(s3, .3f + 1e-5f); }
        }

        [Test]
        public void AStaircaseIsClimbedWithoutLaggingBehind()
        {
            // Jogging up 20 cm stairs: the capsule pops up a riser every 0.09 s (2.2 m/s on average), drawn at 60 fps.
            float shown = 0f, v = 0f, trend = 0f, last = 0f, capsule = 0f, worstLag = 0f, fastest = 0f, before = 0f;
            for (int i = 0; i < 180; i++)
            {
                float t = i * Dt;
                capsule = .2f * Mathf.Floor(t / .09f);
                shown = GroundingRules.FollowHeightTrend(shown, capsule, ref v, ref trend, ref last, Dt);
                if (t > .5f) worstLag = Mathf.Max(worstLag, capsule - shown);
                if (i > 0) fastest = Mathf.Max(fastest, (shown - before) / Dt);
                before = shown;
                Assert.LessOrEqual(shown, capsule + 1e-4f, "never above the capsule on the way up");
            }
            Assert.Less(worstLag, .19f, "once climbing, the body keeps within a riser of the capsule (a plain spring lagged 22 cm)");
            Assert.Less(fastest, 7f, "and never jumps a riser in one frame (12 m/s)");
            // A single kerb is still a glide.
            float s = 0f, v2 = 0f, tr = 0f, l2 = 0f, top = 0f, prev = 0f;
            for (int i = 0; i < 40; i++) { s = GroundingRules.FollowHeightTrend(s, i < 5 ? 0f : .15f, ref v2, ref tr, ref l2, Dt); top = Mathf.Max(top, (s - prev) / Dt); prev = s; }
            Assert.AreEqual(.15f, s, .01f);
            Assert.Less(top, 5f);
        }

        [Test]
        public void FeetSitOnTheGroundAndKeepTheClipsLift()
        {
            // Ankle rests 0.08 m above the sole. A planted foot (at its rest height) on a step 0.2 m up goes onto the step.
            Assert.AreEqual(.28f, GroundingRules.AnkleTarget(.2f, .08f, 0f, .08f), 1e-5f);
            // A foot the clip sinks 3 cm into its own floor comes up onto the ground.
            Assert.AreEqual(.08f, GroundingRules.AnkleTarget(0f, .05f, 0f, .08f), 1e-5f);
            // A swinging foot 0.25 m up keeps its lift above the new ground.
            Assert.AreEqual(.2f + .08f + .25f, GroundingRules.AnkleTarget(.2f, .33f, 0f, .08f), 1e-5f);
        }

        [Test]
        public void AFootFollowsTheGroundUnderItAgainstTheGroundUnderTheBody()
        {
            Assert.AreEqual(0f, GroundingRules.FootRaise(0f, 0f, .05f, .05f), 1e-6f, "flat ground, no lag: nothing moves (whatever the capsule's float)");
            Assert.AreEqual(.2f, GroundingRules.FootRaise(.2f, 0f, 0f, 0f), 1e-6f, "a stair up under the foot");
            Assert.AreEqual(-.2f, GroundingRules.FootRaise(-.2f, 0f, 0f, 0f), 1e-6f, "a stair down");
            Assert.AreEqual(.1f, GroundingRules.FootRaise(0f, 0f, 1f, .9f), 1e-6f, "the drawn body 10 cm behind the capsule on a climb: the foot stays on the real ground");
        }

        [Test]
        public void ThePelvisDropsForTheLowerFootOnly()
        {
            Assert.AreEqual(-.2f, GroundingRules.PelvisOffset(-.2f, 0f), 1e-5f, "a foot on the stair below: the hips drop to reach");
            Assert.AreEqual(0f, GroundingRules.PelvisOffset(.2f, 0f), 1e-5f, "a foot on the stair above bends its knee; the hips stay");
            Assert.AreEqual(GroundingRules.PelvisDropMost, GroundingRules.PelvisOffset(-1f, -.9f), 1e-5f, "never more than the clamp");
        }

        [Test]
        public void AnklesTiltToTheSlopeButNotTooFar()
        {
            Vector3 ramp15 = Quaternion.AngleAxis(15f, Vector3.right) * Vector3.up;
            Assert.AreEqual(15f, Vector3.Angle(Vector3.up, GroundingRules.ClampNormal(ramp15)), .01f);
            Vector3 steep = Quaternion.AngleAxis(40f, Vector3.right) * Vector3.up;
            Assert.AreEqual(GroundingRules.MaxAnkleTilt, Vector3.Angle(Vector3.up, GroundingRules.ClampNormal(steep)), .01f);
        }

        [Test]
        public void APlantedFootStaysWhereItLanded()
        {
            var l = new GroundingRules.FootLock();
            Vector3 landed = new Vector3(1f, 0f, 2f);
            Vector3 at = GroundingRules.StepLock(ref l, true, landed, Dt);
            // The clip's foot drifts 1 cm a frame (a clip played a little fast): the drawn foot stays put once the lock is in.
            for (int i = 1; i <= 8; i++) at = GroundingRules.StepLock(ref l, true, landed + Vector3.forward * .01f * i, Dt);
            Assert.AreEqual(1f, l.weight, 1e-5f);
            Assert.Less(Vector2.Distance(new Vector2(at.x, at.z), new Vector2(landed.x, landed.z)), .001f, "held where it landed");
            // Past 12 cm it lets go and does not grab again until the next plant; the drawn foot eases onto the clip's,
            // never jumping more than a couple of centimetres in a frame.
            Vector3 last = at; float biggest = 0f;
            for (int i = 9; i <= 14; i++) { at = GroundingRules.StepLock(ref l, true, landed + Vector3.forward * .01f * i, Dt); biggest = Mathf.Max(biggest, Vector3.Distance(at, last)); last = at; }
            Assert.IsFalse(l.held); Assert.IsTrue(l.spent);
            for (int i = 0; i < 30; i++) { at = GroundingRules.StepLock(ref l, true, landed + Vector3.forward * .15f, Dt); biggest = Mathf.Max(biggest, Vector3.Distance(at, last)); last = at; }
            Assert.Less(l.weight, .02f, "eased out, no re-grab mid-plant");
            Assert.Less(biggest, .035f, "the release eases: no jump onto the clip's foot");
            // Lifting the foot clears it; the next plant locks again, where the drawn foot is.
            for (int i = 0; i < 30; i++) GroundingRules.StepLock(ref l, false, landed, Dt);
            GroundingRules.StepLock(ref l, true, landed + Vector3.right, Dt);
            Assert.IsTrue(l.held);
            Assert.AreEqual(landed.x + 1f, l.at.x, 1e-3f);
        }
    }
}
