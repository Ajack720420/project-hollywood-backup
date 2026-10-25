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
    }
}
