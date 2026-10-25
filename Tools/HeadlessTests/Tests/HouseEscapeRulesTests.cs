using NUnit.Framework;
using ProjectHollywood.Gameplay;
using UnityEngine;

namespace ProjectHollywood.Headless.Tests
{
    /// <summary>
    /// Breaking a chase through a house: back windows a guest can dive through, a door braced behind them that Diddy has
    /// to kick in, and arms full of kit costing the speed that would have got them away.
    /// </summary>
    public sealed class HouseEscapeRulesTests
    {
        [Test]
        public void OnlyGroundFloorWindowsWideEnoughToDiveThrough()
        {
            Assert.IsTrue(HouseEscapeRules.Diveable(.9f, 1f), "an ordinary ground-floor window");
            Assert.IsFalse(HouseEscapeRules.Diveable(3.2f, 1f), "upstairs");
            Assert.IsFalse(HouseEscapeRules.Diveable(-.5f, 1f), "a basement light");
            Assert.IsFalse(HouseEscapeRules.Diveable(.9f, .4f), "a slit");
            Assert.Greater(HouseEscapeRules.Score(20f, true), HouseEscapeRules.Score(12f, true), "the longer his walk round, the better");
            Assert.GreaterOrEqual(HouseEscapeRules.MinWalkAround, 8f, "a window next to the back door saves nothing");
        }

        [Test]
        public void ABracedDoorTakesSeveralKicks()
        {
            Assert.GreaterOrEqual(HouseEscapeRules.KicksToBreak, 2);
            Assert.AreEqual(HouseEscapeRules.KicksToBreak, HouseEscapeRules.KicksLeft(0));
            Assert.AreEqual(0, HouseEscapeRules.KicksLeft(HouseEscapeRules.KicksToBreak + 3));
            float held = (HouseEscapeRules.KicksToBreak - 1) * HouseEscapeRules.KickSeconds;
            Assert.That(held, Is.InRange(1.2f, 3f), "a couple of seconds bought: enough to reach the back window, not a wall");
            Assert.Greater(HouseEscapeRules.BraceSeconds, held, "it holds longer than the kicks take");
        }

        [Test]
        public void DoorsOnTheWallLineAreOutsideDoors()
        {
            var half = new Vector2(5f, 6f);
            Assert.IsTrue(HouseEscapeRules.OnWallLine(new Vector2(0f, 5.9f), half), "in the front wall");
            Assert.IsTrue(HouseEscapeRules.OnWallLine(new Vector2(4.8f, 1f), half), "in a side wall");
            Assert.IsFalse(HouseEscapeRules.OnWallLine(new Vector2(0f, 2f), half), "an inside door, in the middle of the house");
            Assert.IsFalse(HouseEscapeRules.OnWallLine(new Vector2(0f, 9f), half), "out in the yard");
        }

        [Test]
        public void TwoThingsInHandAreNoFasterThanDiddy()
        {
            Assert.AreEqual(1f, UniqueItemRules.LoadSpeedFactor(0));
            Assert.AreEqual(1f, UniqueItemRules.LoadSpeedFactor(1), "one thing is free");
            float guest = 6f, diddySprint = 5.25f;
            Assert.LessOrEqual(guest * UniqueItemRules.LoadSpeedFactor(2), diddySprint + .1f, "two: he keeps up");
            Assert.Less(UniqueItemRules.LoadSpeedFactor(3), UniqueItemRules.LoadSpeedFactor(2));
            Assert.LessOrEqual(UniqueItemRules.LoadSpeedFactor(9), UniqueItemRules.LoadSpeedFactor(4));
            Assert.AreEqual(2, UniqueItemRules.ItemsInHand(true, false, true, false, false), "a spatula and an air horn");
            Assert.AreEqual(5, UniqueItemRules.ItemsInHand(true, true, true, true, true));
        }
    }
}
