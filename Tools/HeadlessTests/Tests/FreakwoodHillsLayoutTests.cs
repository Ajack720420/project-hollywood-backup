using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using UnityEngine;

namespace ProjectHollywood.Headless.Tests
{
    // The Los Angeles map's landmark data (FreakwoodHillsLayout): Diddy's château in Beverly Hills, by day.
    public class FreakwoodHillsLayoutTests
    {
        [TearDown] public void Reset() => MapLandmarks.ActiveScene = null;

        [Test]
        public void FreakwoodHillsIsADaylightReceiptsMapOfItsOwn()
        {
            Assert.AreSame(MapLandmarks.FreakwoodHills, MapLandmarks.For(FreakwoodHillsLayout.Scene));
            MapLandmarks.ActiveScene = FreakwoodHillsLayout.Scene;
            Assert.AreSame(MapLandmarks.FreakwoodHills, MapLandmarks.Current);
            Assert.IsTrue(MapLandmarks.FreakwoodHills.daylight, "the sun is up");
            Assert.IsFalse(MapLandmarks.FreakwoodHills.winter);
            Assert.IsFalse(MapLandmarks.Detroit.daylight); Assert.IsFalse(MapLandmarks.AfterParty.daylight); Assert.IsFalse(MapLandmarks.WhiteParty.daylight);
            CollectionAssert.Contains(MapLandmarks.Maps, MapLandmarks.FreakwoodHills);
            // The old After-Party stays a map of its own (the backup), with its own landmarks.
            Assert.AreSame(MapLandmarks.AfterParty, MapLandmarks.For(AfterPartyLayout.Scene));
        }

        [Test]
        public void PhonesStashesTablesAndSpeakersAreSpreadOverTheMap()
        {
            var map = MapLandmarks.FreakwoodHills;
            Assert.GreaterOrEqual(map.phones.Length, 10);
            Assert.GreaterOrEqual(map.stashes.Length, 24);
            Assert.GreaterOrEqual(map.arsenal.Length, 4);
            Assert.GreaterOrEqual(map.dealTables.Length, 5);
            Assert.AreEqual(4, map.ambience.Length);
            Assert.AreEqual(3, map.speakers.Length);
            Assert.IsFalse(map.streetPayphones);
            foreach (var s in map.phones.Concat(map.stashes).Concat(map.arsenal))
                Assert.Less(Mathf.Max(Mathf.Abs(s.position.x), Mathf.Abs(s.position.z)), FreakwoodHillsLayout.Fence - 2f, s.label);
            Assert.AreEqual(map.phones.Length, map.phones.Select(p => p.label).Distinct().Count(), "phone names are unique");
            int farPairs = 0;
            foreach (var p in map.phones) foreach (var q in map.phones)
                if (Vector2.Distance(new Vector2(p.position.x, p.position.z), new Vector2(q.position.x, q.position.z)) > 50f) farPairs++;
            Assert.Greater(farPairs, 20, "the phones are spread over the map");
            // A signing table in each quarter of the map, and the château's library: no two within carrying distance of each other.
            var quarters = map.dealTables.Select(t => (t.position.x > FreakwoodHillsLayout.ChateauX, t.position.z > 0)).Distinct().Count();
            Assert.AreEqual(4, quarters);
            foreach (var a in map.dealTables) foreach (var b in map.dealTables)
                if (a.label != b.label) Assert.Greater(Vector3.Distance(a.position, b.position), 40f, a.label + " / " + b.label);
            // The château and the shops have phones inside; the château has stashes on both floors.
            Assert.GreaterOrEqual(map.phones.Count(p => FreakwoodHillsLayout.InChateau(p.position)), 2);
            Assert.GreaterOrEqual(map.phones.Count(p => FreakwoodHillsLayout.InShop(p.position)), 2);
            Assert.GreaterOrEqual(map.stashes.Count(s => FreakwoodHillsLayout.InChateau(s.position) && s.position.y > FreakwoodHillsLayout.UpperFloor - .5f), 3);
        }

        [Test]
        public void ItsPartsAreNamed()
        {
            var map = MapLandmarks.FreakwoodHills;
            Assert.AreEqual(MapLandmarks.Mansion, map.Area(FreakwoodHillsLayout.Chateau(0f, FreakwoodHillsLayout.Podium, 10f)));
            Assert.AreEqual(MapLandmarks.Mansion, map.Area(FreakwoodHillsLayout.Chateau(13f, FreakwoodHillsLayout.UpperFloor, 5f)));
            Assert.AreEqual(MapLandmarks.Houses, map.Area(FreakwoodHillsLayout.NorthVilla.Centre));
            Assert.AreEqual(MapLandmarks.Houses, map.Area(FreakwoodHillsLayout.SouthVilla.Centre));
            Assert.AreEqual(MapLandmarks.Houses, map.Area(FreakwoodHillsLayout.GuestHouse.Centre));
            Assert.AreEqual(MapLandmarks.Houses, map.Area(FreakwoodHillsLayout.PoolHouse.Centre));
            Assert.AreEqual(MapLandmarks.Shops, map.Area(new Vector3(42f, 0f, 14f)));
            Assert.AreEqual(MapLandmarks.Outside, map.Area(new Vector3(42f, 0f, 30f)), "a closed shop is not a place to be");
            Assert.AreEqual(MapLandmarks.Outside, map.Area(new Vector3(28f, 0f, 0f)), "the Walk of Fame");
            Assert.AreEqual("THE WALK OF FAME", map.PhoneLabel(new Vector3(28f, 0f, 30f)));
            StringAssert.Contains("THE POOL", map.areaPhrase(new Vector3(FreakwoodHillsLayout.ChateauX, -.3f, 4f)));
            StringAssert.Contains("HEDGE MAZE", map.areaPhrase(FreakwoodHillsLayout.Maze.Centre));
            StringAssert.Contains("upstairs", map.areaPhrase(FreakwoodHillsLayout.Chateau(13f, FreakwoodHillsLayout.UpperFloor, 5f)));
            StringAssert.Contains("WALK OF FAME", map.areaPhrase(new Vector3(28f, 0f, -40f)));
            StringAssert.Contains("RODEO DRIP", map.areaPhrase(new Vector3(70f, 0f, 1f)));
            StringAssert.Contains("BEL AIR LN", map.areaPhrase(new Vector3(-70f, 0f, 1f)));
            Assert.AreEqual("THE GUEST HOUSE", map.houseLabel(FreakwoodHillsLayout.GuestHouse.Centre));
            Assert.AreEqual("THE CHATEAU", map.houseLabel(FreakwoodHillsLayout.Chateau(0f, 2f, 10f)));
        }

        [Test]
        public void HouseBacksFaceAwayFromTheirStreets()
        {
            var map = MapLandmarks.FreakwoodHills;
            Assert.AreEqual(Vector3.forward, map.HouseBack(FreakwoodHillsLayout.NorthVilla.Centre), "Casa Freakwood's garden is north, away from the lane");
            Assert.AreEqual(Vector3.back, map.HouseBack(FreakwoodHillsLayout.SouthVilla.Centre));
            Assert.AreEqual(Vector3.left, map.HouseBack(FreakwoodHillsLayout.GuestHouse.Centre), "away from the motor court");
            Assert.AreEqual(Vector3.left, map.HouseBack(FreakwoodHillsLayout.PoolHouse.Centre), "away from the pool");
        }

        [Test]
        public void TheGatesSitMidSideSoInwardPointsIntoTheMap()
        {
            Assert.AreEqual(4, FreakwoodHillsLayout.Gates.Length);
            foreach (var g in FreakwoodHillsLayout.Gates)
            {
                Assert.AreEqual(FreakwoodHillsLayout.Fence, Mathf.Max(Mathf.Abs(g.x), Mathf.Abs(g.z)), .01f);
                // The raid's "inward" is toward the origin: within 10 degrees of straight in for every gate.
                var inward = -g; inward.y = 0; inward.Normalize();
                var straight = Mathf.Abs(g.x) > Mathf.Abs(g.z) ? new Vector3(-Mathf.Sign(g.x), 0, 0) : new Vector3(0, 0, -Mathf.Sign(g.z));
                Assert.Greater(Vector3.Dot(inward, straight), Mathf.Cos(10f * Mathf.Deg2Rad), g.ToString());
            }
            CollectionAssert.AreEquivalent(new[] { "WEST", "EAST", "SOUTH", "NORTH" }, FreakwoodHillsLayout.Gates.Select(ReceiptRules.GateSide));
        }

        [Test]
        public void TheMapsBalanceKnobsAreSet()
        {
            var map = MapLandmarks.FreakwoodHills;
            Assert.Greater(map.diddyStartGap, 50f);
            Assert.Greater(map.receiptDiddyGap, 20f);
        }
    }
}
