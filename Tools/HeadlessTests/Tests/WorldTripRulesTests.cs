using NUnit.Framework;
using ProjectHollywood.Gameplay;
using UnityEngine;
using W = ProjectHollywood.Gameplay.HangoutWorldLayout;

namespace ProjectHollywood.Headless.Tests
{
    // Whole-party trips between the open world and the maps (WorldTripRules).
    public class WorldTripRulesTests
    {
        [Test]
        public void TheCountdownGoesOnlyWithSomeoneStillAtTheGate()
        {
            Assert.AreEqual(WorldTripRules.Decision.Wait, WorldTripRules.Decide(3f, true, 0f));
            Assert.AreEqual(WorldTripRules.Decision.Go, WorldTripRules.Decide(0f, true, 0f));
            Assert.AreEqual(WorldTripRules.Decision.Cancel, WorldTripRules.Decide(0f, false, .2f));
            Assert.AreEqual(WorldTripRules.Decision.Wait, WorldTripRules.Decide(3f, false, .5f), "a step out and back in");
            Assert.AreEqual(WorldTripRules.Decision.Cancel, WorldTripRules.Decide(3f, false, WorldTripRules.EmptyCancelSeconds), "backed out");
        }

        [Test]
        public void OneTripAtATimeAndNotStraightAfterTheLast()
        {
            Assert.IsTrue(WorldTripRules.CanStart(TripStage.None, 10f, 9f));
            Assert.IsFalse(WorldTripRules.CanStart(TripStage.Countdown, 10f, 0f));
            Assert.IsFalse(WorldTripRules.CanStart(TripStage.Leaving, 10f, 0f));
            Assert.IsFalse(WorldTripRules.CanStart(TripStage.None, 10f, 11f));
        }

        [Test]
        public void JoinsWaitUntilThePartyHasArrived()
        {
            Assert.IsFalse(WorldTripRules.RefusesJoins(TripStage.None, 0, false));
            Assert.IsFalse(WorldTripRules.RefusesJoins(TripStage.Countdown, 4, false));
            Assert.IsTrue(WorldTripRules.RefusesJoins(TripStage.Countdown, 1, false));
            Assert.IsTrue(WorldTripRules.RefusesJoins(TripStage.Leaving, 0, false));
            Assert.IsTrue(WorldTripRules.RefusesJoins(TripStage.None, 0, true), "mid-load");
        }

        [Test]
        public void EachGateGoesToItsMapAndBack()
        {
            for (int i = 0; i < W.Roads.Length; i++)
            {
                Assert.AreEqual(W.Roads[i].mapScene, WorldTripRules.SceneFor(i, false));
                Assert.AreEqual(W.Scene, WorldTripRules.SceneFor(i, true));
                StringAssert.Contains(W.Roads[i].mapName, WorldTripRules.Countdown(i, false, 5, "jay"));
                StringAssert.Contains("JAY IS AT THE GATE", WorldTripRules.Countdown(i, false, 5, "jay"));
                StringAssert.Contains("OPEN WORLD", WorldTripRules.Headline(i, true));
            }
            Assert.AreEqual("HEADING TO DETROIT IN 3 · SOMEBODY IS AT THE GATE · BACK OUT TO CANCEL", WorldTripRules.Countdown(1, false, 3, " "));
        }

        [Test]
        public void ArrivalsStandApartRoundThePoint()
        {
            var centre = new Vector3(10f, 2f, -4f);
            Assert.AreEqual(centre, WorldTripRules.ArrivalSpot(centre, 30f, 0));
            for (int a = 0; a < 13; a++)
                for (int b = a + 1; b < 13; b++)
                    Assert.Greater(Vector3.Distance(WorldTripRules.ArrivalSpot(centre, 30f, a), WorldTripRules.ArrivalSpot(centre, 30f, b)), 1.5f, $"{a} and {b}");
        }

        [Test]
        public void BoxesTurnWithTheirYaw()
        {
            var half = new Vector3(1f, 2f, 5f);
            Assert.IsTrue(WorldTripRules.InBox(new Vector3(0f, 0f, 4f), Vector3.zero, 0f, half));
            Assert.IsFalse(WorldTripRules.InBox(new Vector3(4f, 0f, 0f), Vector3.zero, 0f, half));
            Assert.IsTrue(WorldTripRules.InBox(new Vector3(4f, 0f, 0f), Vector3.zero, 90f, half), "turned east, long along x");
            Assert.IsFalse(WorldTripRules.InBox(new Vector3(0f, 3f, 0f), Vector3.zero, 0f, half));
        }

        [Test]
        public void NamesFitTheTripState()
        {
            Assert.AreEqual("SOMEBODY", WorldTripRules.ShortName(null));
            Assert.LessOrEqual(WorldTripRules.ShortName("abcdefghijklmnopqrstuvwxyz").Length, 14);
            Assert.LessOrEqual(System.Text.Encoding.UTF8.GetByteCount(WorldTripRules.ShortName("\U0001F600\U0001F600\U0001F600\U0001F600\U0001F600\U0001F600\U0001F600\U0001F600")), 29);
            var state = new WorldTripState { stage = TripStage.Countdown, starter = new Unity.Collections.FixedString32Bytes(WorldTripRules.ShortName("ÅÅÅÅÅÅÅÅÅÅÅÅÅÅÅÅÅ")) };
            Assert.IsTrue(state.Active);
        }
    }
}
