using NUnit.Framework;
using ProjectHollywood.Player;
using UnityEngine;

namespace ProjectHollywood.Headless.Tests
{
    /// <summary>Generic PC controllers mapped onto a standard gamepad (GenericPadBridge).</summary>
    public sealed class GenericPadRulesTests
    {
        private static bool[] Pressed(params int[] numbers)
        {
            var b = new bool[17];
            foreach (var n in numbers) b[n] = true;
            return b;
        }

        [Test]
        public void ButtonsFollowTheDirectInputOrder()
        {
            var f = GenericPadRules.Map(Pressed(GenericPadRules.South, GenericPadRules.RightShoulder, GenericPadRules.Start), Vector2.zero, Vector2.zero, null, null, null, null);
            Assert.IsTrue(f.south && f.rightShoulder && f.start);
            Assert.IsFalse(f.east || f.west || f.north || f.leftShoulder || f.select);
            Assert.AreEqual(1, GenericPadRules.West); Assert.AreEqual(2, GenericPadRules.South);
            Assert.AreEqual(3, GenericPadRules.East); Assert.AreEqual(4, GenericPadRules.North);
        }

        [Test]
        public void DigitalTriggersAreFullPulls()
        {
            var f = GenericPadRules.Map(Pressed(GenericPadRules.LeftTrigger, GenericPadRules.RightTrigger), Vector2.zero, Vector2.zero, 0f, 0f, null, null);
            Assert.AreEqual(1f, f.leftPull); Assert.AreEqual(1f, f.rightPull);
        }

        [Test]
        public void RightStickIsZAndRzWithRzFlipped()
        {
            var f = GenericPadRules.Map(Pressed(), new Vector2(0f, 1f), Vector2.zero, .5f, -.5f, null, null);
            Assert.AreEqual(new Vector2(0f, 1f), f.left);
            Assert.AreEqual(.5f, f.right.x, 1e-4f);
            Assert.AreEqual(.5f, f.right.y, 1e-4f, "pushing up reports Rz negative on a HID pad");
        }

        [Test]
        public void SonyStyleRxRyAreAnalogTriggersRestingAtZero()
        {
            var rest = GenericPadRules.Map(Pressed(), Vector2.zero, Vector2.zero, 0f, 0f, -1f, 1f);
            Assert.AreEqual(0f, rest.leftPull, 1e-4f); Assert.AreEqual(0f, rest.rightPull, 1e-4f);
            var pulled = GenericPadRules.Map(Pressed(), Vector2.zero, Vector2.zero, 0f, 0f, 1f, -1f);
            Assert.AreEqual(1f, pulled.leftPull, 1e-4f); Assert.AreEqual(1f, pulled.rightPull, 1e-4f);
        }

        [Test]
        public void RxRyAreTheRightStickWhenThereIsNoZ()
        {
            var f = GenericPadRules.Map(Pressed(), Vector2.zero, Vector2.zero, null, null, -.5f, .25f);
            Assert.AreEqual(new Vector2(-.5f, .25f), f.right);
            Assert.AreEqual(0f, f.leftPull);
        }

        [Test]
        public void TheHatIsTheDpadAndShortArraysAreSafe()
        {
            var f = GenericPadRules.Map(new bool[3], Vector2.zero, new Vector2(-1f, 0f), null, null, null, null);
            Assert.AreEqual(new Vector2(-1f, 0f), f.dpad);
            Assert.IsFalse(f.start, "a pad with few buttons reads the missing ones as up");
            Assert.IsFalse(GenericPadRules.Map(null, Vector2.zero, Vector2.zero, null, null, null, null).south);
        }

        [Test]
        public void FlightSticksAndWheelsAreNotPads()
        {
            Assert.IsTrue(GenericPadRules.LooksLikeGamepad(10, true));
            Assert.IsFalse(GenericPadRules.LooksLikeGamepad(4, true), "a flight stick with a few buttons");
            Assert.IsFalse(GenericPadRules.LooksLikeGamepad(12, false));
        }
    }
}
