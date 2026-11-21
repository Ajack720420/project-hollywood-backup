using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using UnityEngine;
using W = ProjectHollywood.Gameplay.HangoutWorldLayout;

namespace ProjectHollywood.Headless.Tests
{
    // The hangout's open world (HangoutWorldLayout): Four Corners, the Loop, four three-minute roads to the four maps.
    public class HangoutWorldLayoutTests
    {
        [TearDown] public void Reset() => MapLandmarks.ActiveScene = null;

        [Test]
        public void TheLayoutKeepsEveryRuleOfThePlan()
        {
            var problems = W.Problems();
            Assert.IsEmpty(problems, string.Join("\n", problems));
        }

        [Test]
        public void FourRoadsOneToEachMap()
        {
            Assert.AreEqual(4, W.Roads.Length);
            CollectionAssert.AreEquivalent(new[] { WhitePartyLayout.Scene, MapLandmarks.Scene, CristalLakeLayout.Scene, FreakwoodHillsLayout.Scene },
                W.Roads.Select(r => r.mapScene).ToArray());
            foreach (var r in W.Roads)
            {
                Assert.AreSame(r, W.RoadTo(r.mapScene));
                Assert.IsTrue(W.HasExit(r.mapScene));
                Assert.AreNotEqual(Vector3.zero, W.MapExit(r.mapScene), r.mapScene + " has an exit gate");
            }
            Assert.IsFalse(W.HasExit(AfterPartyLayout.Scene), "the After-Party isn't on the open world");
        }

        [Test]
        public void EachRoadIsAboutAThreeMinuteDriveFlatOut()
        {
            foreach (var r in W.Roads)
            {
                Assert.AreEqual(W.RouteLength, r.RouteLength, W.RouteLength * .05f, r.name);
                // Flat out, with time to get up to speed and to slow for the S-bend before the gate.
                float seconds = SimulatedDrive(r);
                TestContext.WriteLine($"{r.name}: {seconds:0} s");
                Assert.That(seconds, Is.InRange(150f, 200f), r.name);
            }
        }

        // A car held at full throttle (VehicleRules' open-world curve), braking to a speed it can turn at in each bend.
        static float SimulatedDrive(W.Road road)
        {
            float speed = 0f, t = 0f, dt = .02f;
            float travelled = 0f;
            float total = road.RouteLength;
            while (travelled < total && t < 600f)
            {
                float s = travelled - road.avenueLength;
                float turn = s < 0f ? 0f : Mathf.Abs(Mathf.DeltaAngle(road.HeadingAt(s), road.HeadingAt(s + 40f))) * Mathf.Deg2Rad;
                float radius = turn > 1e-4f ? 40f / turn : 1e6f;
                // The yaw the wheel can give at this speed limits the speed through the bend.
                float cap = VehicleRules.WorldMaxForward;
                for (float v = VehicleRules.WorldMaxForward; v > 5f; v -= 1f)
                    if (VehicleRules.YawRate(v, 1f, true) * Mathf.Deg2Rad * radius >= v) { cap = v; break; } else cap = v - 1f;
                float throttle = speed > cap ? -1f : 1f;
                speed = VehicleRules.ForwardStep(speed, throttle, false, dt, true);
                travelled += speed * dt; t += dt;
            }
            return t;
        }

        [Test]
        public void RoadsLeaveTheLoopAndHeadOutInTheirOwnDirection()
        {
            Assert.AreEqual(0f, W.North.start.x, .01f); Assert.AreEqual(W.LoopRadius, W.North.start.z, .01f);
            Assert.Greater(W.North.End.z, 4000f); Assert.Greater(W.East.End.x, 4000f);
            Assert.Less(W.South.End.z, -4000f); Assert.Less(W.West.End.x, -4000f);
            foreach (var r in W.Roads)
            {
                Assert.AreEqual(0f, r.points[0].y, .001f, "level with the Loop");
                Assert.AreEqual(r.lands.Length, r.landStarts.Length);
                Assert.IsTrue(W.Info(r.lands[0]).town, r.name + " starts in a town");
            }
        }

        [Test]
        public void TheNorthRoadEndsInSnowAndTheOthersInTheirOwnLand()
        {
            Assert.IsTrue(W.Info(W.North.LandAt(W.North.length - 10f)).snow);
            Assert.AreEqual(W.Land.Swamp, W.South.LandAt(W.South.length - 10f));
            Assert.AreEqual(W.Land.CoastalHills, W.West.LandAt(W.West.length - 10f));
            Assert.AreEqual(W.Land.RunDownStrip, W.East.LandAt(W.East.length - 10f));
        }

        [Test]
        public void TheGroundSitsJustUnderTheRoadAndDropsUnderItsBridge()
        {
            foreach (var r in W.Roads)
            {
                for (float s = 50f; s < r.length; s += 250f)
                {
                    if (Mathf.Abs(s - r.bridge.s) < r.bridge.span) continue;
                    var p = r.PointAt(s);
                    float ground = W.GroundHeight(p.x, p.z);
                    Assert.AreEqual(p.y - .12f, ground, .05f, $"{r.name} at {s:0} m");
                }
                var deck = r.PointAt(r.bridge.s);
                Assert.Less(W.GroundHeight(deck.x, deck.z), deck.y - r.bridge.depth * .8f, r.name + " has a valley under its bridge");
                Assert.Greater(W.GroundHeight(deck.x, deck.z), W.FallY + 20f, r.name + ": the valley floor is well above the fall line");
            }
        }

        [Test]
        public void TheWorldEndsInAHillsideNotACliff()
        {
            foreach (var r in W.Roads)
            {
                float s = r.length * .5f;
                var c = r.PointAt(s); var side = r.Right(s);
                float near = W.GroundHeight(c.x + side.x * 200f, c.z + side.z * 200f);
                float edge = W.GroundHeight(c.x + side.x * (W.CorridorHalfWidth + 20f), c.z + side.z * (W.CorridorHalfWidth + 20f));
                Assert.Greater(edge, near + 15f, r.name + " berm");
            }
        }

        [Test]
        public void StrayGuestsAreBroughtBackInside()
        {
            var r = W.East; float s = 2000f;
            var c = r.PointAt(s); var side = r.Right(s);
            var lost = c + side * (W.CorridorHalfWidth + 80f);
            Assert.IsTrue(W.ClampToWorld(lost, out var back));
            Assert.Less(W.Nearest(back.x, back.z).distance, W.CorridorHalfWidth);
            Assert.IsFalse(W.ClampToWorld(c + side * 50f, out _));
            Assert.IsFalse(W.ClampToWorld(new Vector3(10f, 0f, 10f), out _), "Four Corners");
            Assert.IsTrue(W.ClampToWorld(new Vector3(900f, 0f, -1100f), out var between), "off the hub, between roads");
            Assert.LessOrEqual(W.Nearest(between.x, between.z).distance, W.CorridorHalfWidth);
        }

        [Test]
        public void GateTriggersSpanTheRoadAtItsEnd()
        {
            foreach (var r in W.Roads)
            {
                var end = r.PointAt(r.length - 3f) + Vector3.up;
                Assert.IsTrue(WorldTripRules.InBox(end, r.GateCentre, r.EndHeading, r.GateHalfSize), r.name);
                var before = r.PointAt(r.length - 60f) + Vector3.up;
                Assert.IsFalse(WorldTripRules.InBox(before, r.GateCentre, r.EndHeading, r.GateHalfSize), r.name + ": not 60 m short");
                var lot = r.LotCentre;
                Assert.IsFalse(WorldTripRules.InBox(lot + Vector3.up, r.GateCentre, r.EndHeading, r.GateHalfSize), r.name + ": arrivals don't land in the gate");
            }
        }

        [Test]
        public void TheOpenWorldHasItsOwnProfileButIsNotAMatchMap()
        {
            var map = MapLandmarks.For(W.Scene);
            Assert.IsNotNull(map);
            Assert.AreEqual(W.DisplayName, map.displayName);
            CollectionAssert.DoesNotContain(MapLandmarks.Maps, map);
            MapLandmarks.ActiveScene = W.Scene;
            Assert.AreSame(map, MapLandmarks.Current);
            Assert.AreEqual("FOUR CORNERS", map.Area(Vector3.zero));
        }

        [Test]
        public void PlacesAndRescueAreOnTheRoad()
        {
            for (int i = 0; i < W.PlaceCount; i++)
            {
                var spot = W.PlaceSpot((W.Place)i, out _);
                Assert.IsTrue(W.InWorld(spot.x, spot.z), W.PlaceName((W.Place)i));
            }
            var fallen = W.Rescue(new Vector3(W.West.End.x + 30f, -60f, W.West.End.z), out _);
            Assert.Less(W.Nearest(fallen.x, fallen.z).distance, 15f);
        }
    }

    // The open world's car numbers (VehicleRules): single maps unchanged, the open world reaches 40 m/s.
    public class VehicleRulesOpenWorldTests
    {
        [Test]
        public void SingleMapNumbersAreUnchanged()
        {
            Assert.AreEqual(22f, VehicleRules.MaxForward);
            Assert.AreEqual(9f, VehicleRules.Accel);
            Assert.AreEqual(VehicleRules.ForwardStep(10f, 1f, false, .1f), VehicleRules.ForwardStep(10f, 1f, false, .1f, false));
            Assert.AreEqual(VehicleRules.YawRate(15f, .5f), VehicleRules.YawRate(15f, .5f, false));
            float v = 0f;
            for (int i = 0; i < 1000; i++) v = VehicleRules.ForwardStep(v, 1f, false, .02f);
            Assert.AreEqual(22f, v, .001f, "a single map tops out at 22 m/s");
            Assert.AreEqual(VehicleRules.FallRespawnY, VehicleRules.FallY(false));
        }

        [Test]
        public void TheOpenWorldReaches40InAboutTenSeconds()
        {
            float v = 0f, x = 0f, t = 0f;
            while (v < 39.9f && t < 30f) { v = VehicleRules.ForwardStep(v, 1f, false, .02f, true); x += v * .02f; t += .02f; }
            Assert.AreEqual(40f, v, .2f);
            Assert.That(t, Is.InRange(8f, 12f), "seconds to 40 m/s");
            Assert.That(x, Is.InRange(230f, 340f), "metres to 40 m/s");
            Assert.Less(VehicleRules.YawRate(40f, 1f, true), VehicleRules.YawRate(22f, 1f, false), "steadier at speed");
            Assert.AreEqual(46f, VehicleRules.LightRange(40f, true), .01f);
            Assert.AreEqual(24f, VehicleRules.LightRange(40f, false), .01f);
            Assert.Less(VehicleRules.FallY(true), VehicleRules.FallY(false));
        }
    }
}
