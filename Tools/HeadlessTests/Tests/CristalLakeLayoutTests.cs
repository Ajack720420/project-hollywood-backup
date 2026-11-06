using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using UnityEngine;

namespace ProjectHollywood.Headless.Tests
{
    // The slasher-woods map's landmark data (CristalLakeLayout): a label's writing camp round a black lake at night.
    public class CristalLakeLayoutTests
    {
        [TearDown] public void Reset() => MapLandmarks.ActiveScene = null;

        [Test]
        public void CristalLakeIsANightReceiptsMapOfItsOwn()
        {
            Assert.AreSame(MapLandmarks.CristalLake, MapLandmarks.For(CristalLakeLayout.Scene));
            MapLandmarks.ActiveScene = CristalLakeLayout.Scene;
            Assert.AreSame(MapLandmarks.CristalLake, MapLandmarks.Current);
            Assert.IsFalse(MapLandmarks.CristalLake.daylight, "3 a.m.");
            Assert.IsFalse(MapLandmarks.CristalLake.winter);
            CollectionAssert.Contains(MapLandmarks.Maps, MapLandmarks.CristalLake);
            Assert.IsNotNull(CutsceneStages.For(CristalLakeLayout.Scene), "it has its pre-match scene");
        }

        [Test]
        public void PhonesStashesTablesAndSpeakersAreSpreadRoundTheLake()
        {
            var map = MapLandmarks.CristalLake;
            Assert.GreaterOrEqual(map.phones.Length, 12);
            Assert.GreaterOrEqual(map.stashes.Length, 28);
            Assert.GreaterOrEqual(map.arsenal.Length, 5);
            Assert.AreEqual(5, map.dealTables.Length);
            Assert.AreEqual(4, map.ambience.Length);
            Assert.AreEqual(3, map.speakers.Length);
            Assert.IsFalse(map.streetPayphones);
            foreach (var s in map.phones.Concat(map.stashes).Concat(map.arsenal))
            {
                Assert.Less(Mathf.Max(Mathf.Abs(s.position.x), Mathf.Abs(s.position.z)), CristalLakeLayout.Fence - 2f, s.label);
                // Nothing is out in the water except what's on the yacht or the dock.
                if (CristalLakeLayout.InLake(s.position))
                    Assert.IsTrue(CristalLakeLayout.OnTheYacht(s.position) || CristalLakeLayout.DockWalk.Contains(s.position, .5f) || CristalLakeLayout.DockHead.Contains(s.position, .5f), s.label + " is in the lake");
            }
            Assert.AreEqual(map.phones.Length, map.phones.Select(p => p.label).Distinct().Count(), "phone names are unique");
            foreach (var a in map.dealTables) foreach (var b in map.dealTables)
                if (a.label != b.label) Assert.Greater(Vector3.Distance(a.position, b.position), 40f, a.label + " / " + b.label);
            // At least half the evidence lies outdoors (the woods are the point of the map).
            Assert.GreaterOrEqual(map.stashes.Count(s => map.Area(s.position) == MapLandmarks.Outside) * 2, map.stashes.Length);
            // Something worth the swim: a stash and an arsenal cache on the yacht.
            Assert.IsTrue(map.stashes.Any(s => CristalLakeLayout.OnTheYacht(s.position)));
            Assert.IsTrue(map.arsenal.Any(s => CristalLakeLayout.OnTheYacht(s.position)));
        }

        [Test]
        public void ItsPartsAreNamed()
        {
            var map = MapLandmarks.CristalLake;
            Assert.AreEqual(MapLandmarks.Mansion, map.Area(new Vector3(0f, CristalLakeLayout.LodgeFloor, 75f)));
            for (int i = 0; i < CristalLakeLayout.Cabins.Length; i++)
            {
                var c = CristalLakeLayout.CabinPatch(i).Centre;
                Assert.AreEqual(MapLandmarks.Houses, map.Area(c));
                Assert.AreEqual(CristalLakeLayout.Cabins[i].name, map.houseLabel(c));
                Assert.AreEqual(Vector3.right, map.HouseBack(c), "a cabin's back is away from the green");
            }
            Assert.AreEqual(MapLandmarks.Houses, map.Area(CristalLakeLayout.RangerStation.Centre));
            Assert.AreEqual(Vector3.left, map.HouseBack(CristalLakeLayout.RangerStation.Centre));
            StringAssert.Contains("THE LAKE", map.areaPhrase(new Vector3(-20f, -.6f, 10f)));
            StringAssert.Contains("THE YACHT", map.areaPhrase(CristalLakeLayout.OnYacht(0f, CristalLakeLayout.YachtDeck, 0f)));
            StringAssert.Contains("THE WOODS", map.areaPhrase(new Vector3(-90f, 0f, 80f)));
            StringAssert.Contains("THE TRAIL", map.areaPhrase(CristalLakeLayout.Trail(200f)));
            StringAssert.Contains("THE DOCK", map.areaPhrase(new Vector3(0f, CristalLakeLayout.DockY, -30f)));
        }

        [Test]
        public void GuestsAreSlowInTheWoodsAndFastOnTheTrail()
        {
            var map = MapLandmarks.CristalLake;
            foreach (float deg in new[] { 0f, 45f, 133f, 200f, 270f, 315f })
                Assert.AreEqual(1f, map.GuestSpeedAt(CristalLakeLayout.Trail(deg)), "on the trail at " + deg);
            Assert.AreEqual(1f, map.GuestSpeedAt(new Vector3(0f, 0f, 58f)), "the party lawn");
            Assert.AreEqual(1f, map.GuestSpeedAt(new Vector3(0f, 0f, 95f)), "the lodge drive");
            Assert.AreEqual(1f, map.GuestSpeedAt(CristalLakeLayout.FireTower), "the fire tower clearing");
            Assert.AreEqual(1f, map.GuestSpeedAt(new Vector3(-20f, 0f, -40f)), "the open shore inside the trail");
            Assert.AreEqual(CristalLakeLayout.WoodsGuestSpeed, map.GuestSpeedAt(new Vector3(-90f, 0f, 80f)), "deep in the north-west woods");
            Assert.AreEqual(CristalLakeLayout.WoodsGuestSpeed, map.GuestSpeedAt(new Vector3(60f, 0f, 75f)), "the east woods");
            Assert.AreEqual(4.8f, 6f * CristalLakeLayout.WoodsGuestSpeed, .01f, "guests drop from 6.0 to 4.8 m/s, under Diddy's 5.25");
            Assert.AreEqual(1f, MapLandmarks.Detroit.GuestSpeedAt(new Vector3(-90f, 0f, 80f)), "no other map has the rule");
        }

        [Test]
        public void TheTrailLoopsRoundTheLakeAndTheGatesAreOnTheFence()
        {
            for (float deg = 0f; deg < 360f; deg += 5f)
            {
                var p = CristalLakeLayout.Trail(deg);
                Assert.Greater(CristalLakeLayout.LakeE(p), 1.12f, "the trail stays out of the water at " + deg);
                Assert.Less(CristalLakeLayout.TrailDistance(p), .05f);
            }
            Assert.AreEqual(4, CristalLakeLayout.Gates.Length);
            foreach (var g in CristalLakeLayout.Gates)
                Assert.AreEqual(CristalLakeLayout.Fence, Mathf.Max(Mathf.Abs(g.x), Mathf.Abs(g.z)), .01f);
            CollectionAssert.AreEquivalent(new[] { "WEST", "EAST", "SOUTH", "NORTH" }, CristalLakeLayout.Gates.Select(ReceiptRules.GateSide));
            // Every gate has a road in from it.
            foreach (var g in CristalLakeLayout.Gates) Assert.IsTrue(CristalLakeLayout.OnRoad(g + (-g).normalized * 3f), g.ToString());
        }

        [Test]
        public void TheMapsBalanceKnobsAreSet()
        {
            var map = MapLandmarks.CristalLake;
            Assert.Greater(map.diddyStartGap, 60f);
            Assert.Greater(map.receiptDiddyGap, 25f);
            Assert.GreaterOrEqual(map.detours.Length, 4);
        }
    }
}
