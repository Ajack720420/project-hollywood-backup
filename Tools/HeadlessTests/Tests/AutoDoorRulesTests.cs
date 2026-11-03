using NUnit.Framework;
using ProjectHollywood.Gameplay;
using UnityEngine;

namespace ProjectHollywood.Headless.Tests
{
    public sealed class AutoDoorRulesTests
    {
        private static readonly Vector3 Door = new Vector3(0, 1, 0), Inward = Vector3.forward;

        [TestCase(0f)] [TestCase(90f)] [TestCase(180f)] [TestCase(270f)]
        public void RunningTowardAnExteriorEntranceWorksOnEverySideOfAHouse(float yaw)
        {
            var turn = Quaternion.Euler(0, yaw, 0);
            Assert.IsTrue(AutoDoorRules.Approaching(turn * new Vector3(0, 0, -1.8f), Door, turn * Inward,
                turn * new Vector3(0, 0, 6), false));
        }

        [TestCase(-1f)] [TestCase(-.4f)] [TestCase(.4f)] [TestCase(1f)]
        public void AnApproachThatRunsPastTheDoorDoesNotOpenIt(float sideways)
        {
            Assert.IsFalse(AutoDoorRules.Approaching(new Vector3(0, 0, -1.5f), Door, Inward, Vector3.right * (sideways * 6f), false));
        }

        [Test]
        public void InsideTheHouseAlwaysRequiresUseEvenWhenRunningAtTheDoor()
        {
            foreach (var velocity in new[] { Vector3.forward * 6, Vector3.back * 6, Vector3.right * 6 })
                Assert.IsFalse(AutoDoorRules.Approaching(new Vector3(0, 0, .5f), Door, Inward, velocity, false));
            Assert.IsFalse(AutoDoorRules.Approaching(Vector3.zero, Door, Inward, Vector3.forward * 6, false), "the threshold is not outside");
        }

        [Test]
        public void ShufflingStoppingAndCrouchingLeaveTheDoorClosed()
        {
            var feet = new Vector3(0, 0, -1.5f);
            Assert.IsTrue(AutoDoorRules.Approaching(feet, Door, Inward, Vector3.forward * 2.16f, false), "Diddy walking into it opens it");
            Assert.IsFalse(AutoDoorRules.Approaching(feet, Door, Inward, Vector3.forward * 1f, false));
            Assert.IsFalse(AutoDoorRules.Approaching(feet, Door, Inward, Vector3.zero, false));
            Assert.IsFalse(AutoDoorRules.Approaching(feet, Door, Inward, Vector3.forward * 6, true));
        }

        [Test]
        public void RunningAwayOrTowardTheWallBesideTheDoorDoesNotOpenIt()
        {
            Assert.IsFalse(AutoDoorRules.Approaching(new Vector3(0, 0, -1.5f), Door, Inward, Vector3.back * 6, false));
            Assert.IsFalse(AutoDoorRules.Approaching(new Vector3(1.2f, 0, -1.5f), Door, Inward, Vector3.forward * 6, false));
            Assert.IsTrue(AutoDoorRules.Approaching(new Vector3(.8f, 0, -1.5f), Door, Inward, new Vector3(-3.2f, 0, 6), false),
                "a diagonal run that actually crosses the doorway should work");
        }

        [Test]
        public void FarAwayAndOtherFloorsCannotOpenTheDoor()
        {
            Assert.IsFalse(AutoDoorRules.Approaching(new Vector3(0, 0, -4), Door, Inward, Vector3.forward * 6, false));
            Assert.IsFalse(AutoDoorRules.Approaching(new Vector3(0, 3, -1), Door, Inward, Vector3.forward * 6, false));
            Assert.IsFalse(AutoDoorRules.Approaching(new Vector3(0, -3, -1), Door, Inward, Vector3.forward * 6, false));
        }
    }
}
