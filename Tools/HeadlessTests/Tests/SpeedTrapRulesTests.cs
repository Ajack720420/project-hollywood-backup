using NUnit.Framework;
using ProjectHollywood.Gameplay;
using UnityEngine;
using T = ProjectHollywood.Gameplay.SpeedTrapRules;
using W = ProjectHollywood.Gameplay.HangoutWorldLayout;

namespace ProjectHollywood.Headless.Tests
{
    // The open world's speed trap on the Loop (SpeedTrapRules).
    public class SpeedTrapRulesTests
    {
        static Vector3 At(float x, float zOff = 0f) => new Vector3(x, 0f, T.LineZ + zOff);

        [Test]
        public void TheLineStandsOnAClearStretchOfTheSouthStraight()
        {
            Assert.AreEqual(-W.LoopRadius, T.LineZ, "on the south straight");
            Assert.Greater(T.LineX - (-W.LoopRadius), 200f, "a long run up from the west bend");
            Assert.Greater(W.LoopRadius - T.LineX, 40f, "clear of the east bend");
            Assert.Greater(T.LineX, W.AvenueWidth + W.Sidewalk + 30f, "clear of the south road's junction");
            Assert.GreaterOrEqual(T.HalfWidth, W.LoopWidth * .5f + W.LoopShoulder, "the whole road counts");
        }

        [Test]
        public void CrossingEitherWayOnTheRoadCounts()
        {
            Assert.IsTrue(T.Crossed(At(T.LineX - .6f, -3f), At(T.LineX + .6f, -3f)), "eastbound");
            Assert.IsTrue(T.Crossed(At(T.LineX + .5f, 3f), At(T.LineX - .5f, 3f)), "westbound");
            Assert.IsTrue(T.Crossed(At(T.LineX - .4f, W.LoopWidth * .5f), At(T.LineX + .4f, W.LoopWidth * .5f)), "on the shoulder");
            Assert.IsFalse(T.Crossed(At(T.LineX - 2f), At(T.LineX - 1f)), "short of the line");
            Assert.IsFalse(T.Crossed(At(T.LineX + 1f), At(T.LineX + 2f)), "past it already");
            Assert.IsFalse(T.Crossed(At(T.LineX - .5f, T.HalfWidth + 3f), At(T.LineX + .5f, T.HalfWidth + 3f)), "off the road");
            Assert.IsFalse(T.Crossed(At(T.LineX - 30f), At(T.LineX + 30f)), "a teleport over it");
            Assert.IsFalse(T.Crossed(new Vector3(T.LineX - .5f, 0f, W.LoopRadius), new Vector3(T.LineX + .5f, 0f, W.LoopRadius)), "the north straight");
        }

        [Test]
        public void SpeedsAreKilometresAnHourAndSlowCarsArentFlashed()
        {
            Assert.AreEqual(144, T.Kmh(40f));
            Assert.AreEqual(144, T.Kmh(-40f), "reversing still counts its speed");
            Assert.IsFalse(T.Counts(T.Kmh(10f)));
            Assert.IsTrue(T.Counts(T.MinKmh));
        }

        [Test]
        public void TheFastestStandsAsTheRecord()
        {
            var board = default(SpeedTrapState);
            board = T.Clock(board, "jay", 120, out bool record);
            Assert.IsTrue(record, "the first car sets the record");
            Assert.AreEqual(120, board.recordKmh); Assert.AreEqual("jay", board.recordName.ToString());
            board = T.Clock(board, "mo", 110, out record);
            Assert.IsFalse(record);
            Assert.AreEqual(120, board.recordKmh, "slower doesn't take it");
            Assert.AreEqual("mo", board.lastName.ToString()); Assert.AreEqual(110, board.lastKmh);
            board = T.Clock(board, "mo", 120, out record);
            Assert.IsFalse(record, "a tie keeps the old record");
            board = T.Clock(board, "mo", 131, out record);
            Assert.IsTrue(record); Assert.AreEqual("mo", board.recordName.ToString()); Assert.AreEqual(131, board.recordKmh);
        }

        [Test]
        public void LongNamesFitTheBoardAndTheLinesRead()
        {
            var board = T.Clock(default, "a very long player name indeed", 155, out _);
            Assert.LessOrEqual(board.recordName.ToString().Length, 14);
            StringAssert.Contains("155 KM/H", T.RecordLine(board));
            StringAssert.Contains("RECORD  ---", T.RecordLine(default));
            StringAssert.Contains("NEW RECORD", T.Clocked("jay", 150, true, default));
            var before = T.Clock(default, "mo", 160, out _);
            StringAssert.Contains("RECORD MO 160", T.Clocked("jay", 150, false, before));
        }
    }
}
