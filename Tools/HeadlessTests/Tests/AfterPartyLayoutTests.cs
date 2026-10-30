using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using UnityEngine;

namespace ProjectHollywood.Headless.Tests
{
    // The second level's landmark data (AfterPartyLayout) and how the map registry picks it.
    public class AfterPartyLayoutTests
    {
        [TearDown] public void Reset() => MapLandmarks.ActiveScene = null;

        [Test]
        public void EachReceiptsMapHasItsOwnLandmarks()
        {
            Assert.AreSame(MapLandmarks.Detroit, MapLandmarks.For("DetroitNeighborhood"));
            Assert.AreSame(MapLandmarks.AfterParty, MapLandmarks.For(AfterPartyLayout.Scene));
            Assert.IsNull(MapLandmarks.For("Mansion"), "the Mansion keeps the classic rules");
            MapLandmarks.ActiveScene = "Mansion";
            Assert.AreSame(MapLandmarks.Detroit, MapLandmarks.Current, "anywhere else falls back to Detroit, as before");
            MapLandmarks.ActiveScene = AfterPartyLayout.Scene;
            Assert.AreSame(MapLandmarks.AfterParty, MapLandmarks.Current);
            Assert.AreSame(MapLandmarks.Phones, MapLandmarks.Detroit.phones, "Detroit's data is unchanged");
        }

        [Test]
        public void TheAfterPartyHasPhonesStashesTablesAndSpeakersAllOverIt()
        {
            var map = MapLandmarks.AfterParty;
            Assert.GreaterOrEqual(map.phones.Length, 8);
            Assert.GreaterOrEqual(map.stashes.Length, 20);
            Assert.GreaterOrEqual(map.arsenal.Length, 4);
            Assert.GreaterOrEqual(map.dealTables.Length, 4);
            Assert.AreEqual(4, map.ambience.Length);
            Assert.IsFalse(map.streetPayphones);
            // Phones far enough apart for two live lines in different parts of the map.
            int farPairs = 0;
            foreach (var p in map.phones) foreach (var q in map.phones)
                if (Vector2.Distance(new Vector2(p.position.x, p.position.z), new Vector2(q.position.x, q.position.z)) > 50f) farPairs++;
            Assert.Greater(farPairs, 10);
            // Everything is inside the fence.
            foreach (var s in map.phones.Concat(map.stashes).Concat(map.arsenal))
                Assert.Less(Mathf.Max(Mathf.Abs(s.position.x), Mathf.Abs(s.position.z)), AfterPartyLayout.Fence - 2f, s.label);
            Assert.AreEqual(map.phones.Length, map.phones.Select(p => p.label).Distinct().Count(), "phone names are unique");
        }

        [Test]
        public void ItsPartsAreNamed()
        {
            var map = MapLandmarks.AfterParty;
            Assert.AreEqual(MapLandmarks.Houses, map.Area(new Vector3(-21f, 0f, -17.5f)));
            Assert.AreEqual(MapLandmarks.Houses, map.Area(new Vector3(21f, 0f, -53.5f)));
            Assert.AreEqual(MapLandmarks.Dispensary, map.Area(AfterPartyLayout.Dispensary(-13f, 0f, -12f)));
            Assert.AreEqual(MapLandmarks.Salvage, map.Area(new Vector3(-40f, 0f, 33f)));
            Assert.AreEqual(MapLandmarks.PartyLot, map.Area(new Vector3(4f, 0f, 40f)));
            Assert.AreEqual(MapLandmarks.Outside, map.Area(new Vector3(70f, 0f, -30f)));
            Assert.AreEqual("THE PARTY LOT", map.PhoneLabel(new Vector3(4f, 0f, 31f)));
            Assert.AreEqual("HEXLEAF AVE", map.PhoneLabel(new Vector3(-60f, 0f, 0f)), "away from every phone");
            Assert.IsFalse(map.OnTheStreet(new Vector3(-60f, 0f, 0f)), "no street payphones here");
            Assert.AreEqual(new Vector3(-1f, 0f, 0f), map.HouseBack(new Vector3(-21f, 0f, -17.5f)), "west houses back onto the west alley");
            Assert.AreEqual(new Vector3(1f, 0f, 0f), map.HouseBack(new Vector3(21f, 0f, -17.5f)));
            Assert.AreEqual("THE 2ND HOUSE ON THE WEST SIDE OF FREAK ST", MatchVarietyRules.StreetHouseLabel("WEST", 1, map.houseStreet));
        }

        [Test]
        public void TheDispensaryFrameTurnsTheStorefrontToTheAve()
        {
            // The model's storefront (z = 0) faces the Ave; its back (z = -24) is further north.
            var front = AfterPartyLayout.Dispensary(-13f, 0f, 0f); var back = AfterPartyLayout.Dispensary(-13f, 0f, -24f);
            Assert.Less(front.z, back.z);
            Assert.Greater(front.z, AfterPartyLayout.AveHalfWidth + AfterPartyLayout.Sidewalk);
        }
    }
}
