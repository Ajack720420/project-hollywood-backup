#if UNITY_EDITOR
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using UnityEngine;

namespace ProjectHollywood.Editor.Tests
{
    public class CombatAimRulesTests
    {
        [Test]
        public void TheAxeLungeClosesOnAGuestRunningAway()
        {
            Assert.IsTrue(CombatAimRules.Lunging(CharacterAction.Axe, 0f));
            Assert.IsTrue(CombatAimRules.Lunging(CharacterAction.Axe, CombatTimeline.AxeContact), "still driving at contact");
            Assert.IsFalse(CombatAimRules.Lunging(CharacterAction.Axe, CombatAimRules.AxeLungeEnds));
            Assert.IsFalse(CombatAimRules.Lunging(CharacterAction.Bat, .1f), "only Diddy's axe lunges");
            Assert.IsFalse(CombatAimRules.Lunging(CharacterAction.Fire, .1f));
            var cfg = ScriptableObject.CreateInstance<ProjectHollywood.Config.GameConfig>();
            Assert.Greater(CombatAimRules.AxeLungeSpeed, cfg.survivorMoveSpeed, "the lunge outpaces a running guest");
            // From a standing start the lunge still drives forward; holding forward never slows it down.
            Assert.AreEqual(CombatAimRules.AxeLungeSpeed, CombatAimRules.LungeMove(Vector2.zero, cfg.hunterSprintSpeed, 1f).y, 1e-4f);
            Assert.AreEqual(CombatAimRules.AxeLungeSpeed, CombatAimRules.LungeMove(Vector2.up, cfg.hunterSprintSpeed, 1f).y, 1e-4f);
            Assert.Less(Mathf.Abs(CombatAimRules.LungeMove(Vector2.right, cfg.hunterSprintSpeed, 1f).x), cfg.hunterSprintSpeed * .5f, "little steering mid-lunge");
            Assert.Less(CombatAimRules.LungeMove(Vector2.zero, 5f, .45f).y, CombatAimRules.AxeLungeSpeed, "a slowed Diddy lunges slower");
            // Closing on someone running straight away: the lunge plus the reach covers a gap a plain swing can't.
            float closing = (CombatAimRules.AxeLungeSpeed - cfg.survivorMoveSpeed) * CombatAimRules.AxeLungeEnds;
            Assert.Greater(cfg.hunterMeleeRange + closing, cfg.hunterMeleeRange + .4f);
            Assert.Less(CombatAimRules.BotSwingDistance, cfg.hunterMeleeRange + CombatAimRules.AxeLungeReach);
            Object.DestroyImmediate(cfg);
        }

        [Test]
        public void OilAssistForgivesANearMissButNotAWideOne()
        {
            Vector3 origin = Vector3.zero, direction = Vector3.forward;
            Assert.IsTrue(CombatAimRules.WithinOilAssist(origin, direction, new Vector3(.3f, 0, 8), 16f, out float lateral));
            Assert.AreEqual(.3f, lateral, 1e-4f);
            Assert.IsFalse(CombatAimRules.WithinOilAssist(origin, direction, new Vector3(1.2f, 0, 8), 16f, out _), "a metre off is a miss");
            Assert.IsFalse(CombatAimRules.WithinOilAssist(origin, direction, new Vector3(0, 0, -3), 16f, out _), "never behind the muzzle");
            Assert.IsFalse(CombatAimRules.WithinOilAssist(origin, direction, new Vector3(0, 0, 10), 6f, out _), "never past the wall the shot hit");
            Assert.Greater(CombatAimRules.OilAssistRadius(15f), CombatAimRules.OilAssistRadius(3f), "more forgiving at range");
            Assert.LessOrEqual(CombatAimRules.OilAssistRadius(100f), CombatAimRules.OilAssistMax);
            // Pads and touch screens get a slightly wider band: wider, but by less than a third (only slight help).
            foreach (float along in new[] { 2f, 6f, 10f, 16f, 30f })
            {
                float mouse = CombatAimRules.OilAssistRadius(along), pad = CombatAimRules.OilAssistRadius(along, true);
                Assert.Greater(pad, mouse, "a stick is helped a little at " + along);
                Assert.LessOrEqual(pad, mouse * 1.4f, "only a little at " + along);
            }
            Assert.IsTrue(CombatAimRules.WithinOilAssist(origin, direction, new Vector3(.6f, 0, 10), 16f, true, out _), "a pad's near miss at 10 m");
            Assert.IsFalse(CombatAimRules.WithinOilAssist(origin, direction, new Vector3(.6f, 0, 10), 16f, false, out _), "the mouse's band is unchanged");
        }

        [Test]
        public void TheMuzzleTurnsToTheCrosshairWithinLimits()
        {
            CombatAimRules.AimAngles(0f, Vector3.zero, new Vector3(1, 0, 10), out float yaw, out float pitch);
            Assert.AreEqual(Mathf.Atan2(1, 10) * Mathf.Rad2Deg, yaw, 1e-3f);
            Assert.AreEqual(0f, pitch, 1e-3f);
            CombatAimRules.AimAngles(90f, Vector3.zero, new Vector3(0, 0, 10), out yaw, out _);
            Assert.AreEqual(-CombatAimRules.MaxAimYawOffset, yaw, 1e-3f, "no shooting out of the side of the body");
            CombatAimRules.AimAngles(0f, Vector3.up * 2, new Vector3(0, 0, 4), out _, out pitch);
            Assert.Greater(pitch, 0f, "aiming down is a positive pitch, like the camera");
            CombatAimRules.AimAngles(0f, Vector3.zero, new Vector3(0, 50, 1), out _, out pitch);
            Assert.AreEqual(CombatAimRules.MinPitch, pitch, 1e-3f);
        }

        [TestCase(6f, 0f)] [TestCase(14f, -1.4f)] [TestCase(20f, 0f)] [TestCase(9f, 2f)]
        public void TheBottleLandsWhereItIsAimed(float distance, float height)
        {
            Vector3 from = new Vector3(0, 1.45f, 0), target = new Vector3(distance * .6f, from.y + height, distance * .8f);
            Assert.IsTrue(CombatAimRules.BottleLaunch(from, target, 18f, CombatAimRules.BottleGravity, out var velocity));
            Assert.AreEqual(18f, velocity.magnitude, 1e-3f, "always thrown at the same speed");
            Vector3 flat = new Vector3(velocity.x, 0, velocity.z);
            float t = new Vector3(target.x - from.x, 0, target.z - from.z).magnitude / flat.magnitude;
            Vector3 landed = CombatAimRules.BottleAt(from, velocity, CombatAimRules.BottleGravity, t);
            Assert.Less(Vector3.Distance(landed, target), .02f);
            Assert.Greater(velocity.y, -1f, "a lob, not a spike into the floor");
        }

        [Test]
        public void ABottleOutOfReachGoesAsFarAsItCan()
        {
            Assert.IsFalse(CombatAimRules.BottleLaunch(Vector3.zero, new Vector3(0, 0, 80), 18f, CombatAimRules.BottleGravity, out var velocity));
            Assert.AreEqual(45f, Vector3.Angle(velocity, new Vector3(velocity.x, 0, velocity.z)), .01f);
            Assert.Greater(velocity.z, 0f, "still toward the aim");
        }
    }
}
#endif
