using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using UnityEngine;

namespace ProjectHollywood.Headless.Tests
{
    // The third level's landmark data (WhitePartyLayout) and the D train's timetable (SubwayRules).
    public class WhitePartyLayoutTests
    {
        [TearDown] public void Reset() => MapLandmarks.ActiveScene = null;

        [Test]
        public void TheWhitePartyIsAReceiptsMapOfItsOwn()
        {
            Assert.AreSame(MapLandmarks.WhiteParty, MapLandmarks.For(WhitePartyLayout.Scene));
            MapLandmarks.ActiveScene = WhitePartyLayout.Scene;
            Assert.AreSame(MapLandmarks.WhiteParty, MapLandmarks.Current);
            Assert.IsTrue(MapLandmarks.WhiteParty.winter, "it snows here");
            Assert.IsFalse(MapLandmarks.Detroit.winter); Assert.IsFalse(MapLandmarks.AfterParty.winter);
            Assert.AreEqual(4, MapLandmarks.Maps.Length, "Detroit, the After-Party (kept out of rotation), the White Party, Freakwood Hills");
        }

        [Test]
        public void PhonesStashesTablesAndSpeakersAreSpreadOverTheMapAndTheSubway()
        {
            var map = MapLandmarks.WhiteParty;
            Assert.GreaterOrEqual(map.phones.Length, 8);
            Assert.GreaterOrEqual(map.stashes.Length, 20);
            Assert.GreaterOrEqual(map.arsenal.Length, 4);
            Assert.AreEqual(6, map.dealTables.Length);
            Assert.AreEqual(2, map.dealTables.Count(t => WhitePartyLayout.InSubway(t.position)), "one on a platform at each station");
            Assert.AreEqual(4, map.ambience.Length);
            Assert.IsFalse(map.streetPayphones);
            int farPairs = 0;
            foreach (var p in map.phones) foreach (var q in map.phones)
                if (Vector2.Distance(new Vector2(p.position.x, p.position.z), new Vector2(q.position.x, q.position.z)) > 50f) farPairs++;
            Assert.Greater(farPairs, 10);
            foreach (var s in map.phones.Concat(map.stashes).Concat(map.arsenal))
                Assert.Less(Mathf.Max(Mathf.Abs(s.position.x), Mathf.Abs(s.position.z)), WhitePartyLayout.Fence - 2f, s.label);
            Assert.AreEqual(map.phones.Length, map.phones.Select(p => p.label).Distinct().Count(), "phone names are unique");
            // Both stations have a phone; the subway has stashes and an arsenal cache.
            Assert.AreEqual(2, map.phones.Count(p => WhitePartyLayout.InSubway(p.position)));
            Assert.GreaterOrEqual(map.stashes.Count(s => WhitePartyLayout.InSubway(s.position)), 4);
            Assert.IsTrue(map.arsenal.Any(a => WhitePartyLayout.InSubway(a.position)));
            // The signing tables sit one per quarter of the map, far apart.
            var quarters = map.dealTables.Select(t => (t.position.x > 0, t.position.z > 0)).Distinct().Count();
            Assert.AreEqual(4, quarters);
        }

        [Test]
        public void ItsPartsAreNamed()
        {
            var map = MapLandmarks.WhiteParty;
            Assert.AreEqual(MapLandmarks.Houses, map.Area(new Vector3(-46f, 1.2f, 18f)));
            Assert.AreEqual(MapLandmarks.Houses, map.Area(new Vector3(-41f, 1.2f, -18f)));
            Assert.AreEqual(MapLandmarks.Mansion, map.Area(new Vector3(35f, 5.3f, 22f)));
            Assert.AreEqual(MapLandmarks.Shops, map.Area(new Vector3(-17f, 0f, 16f)));
            Assert.AreEqual(MapLandmarks.Subway, map.Area(WhitePartyLayout.Platform(0, 1, 0f)));
            Assert.AreEqual(MapLandmarks.Subway, map.Area(new Vector3(0f, WhitePartyLayout.PlatformY, 4.8f)), "the tunnel");
            Assert.AreEqual(MapLandmarks.ParkArea, map.Area(new Vector3(40f, 0f, -40f)));
            Assert.AreEqual(MapLandmarks.Outside, map.Area(new Vector3(0f, 0f, 0f)), "the crossing above the tunnel is the street");
            Assert.AreEqual("W 360TH ST", map.PhoneLabel(new Vector3(0f, 0f, 0f)));
            Assert.AreEqual(new Vector3(0, 0, 1), map.HouseBack(new Vector3(-46f, 2f, 18f)));
            Assert.AreEqual(new Vector3(0, 0, -1), map.HouseBack(new Vector3(-41f, 2f, -18f)));
            StringAssert.Contains("THE TOWNHOUSE ROOF", map.areaPhrase(new Vector3(30f, WhitePartyLayout.TownhouseRoof, 20f)));
            StringAssert.Contains("PARTY PL", map.areaPhrase(new Vector3(45f, WhitePartyLayout.PlatformY, -6f)));
            StringAssert.Contains("tunnel", map.areaPhrase(new Vector3(0f, WhitePartyLayout.PlatformY, 4.8f)));
        }

        [Test]
        public void TheGatesSitOnTheAxesSoInwardPointsDownTheStreet()
        {
            Assert.AreEqual(4, WhitePartyLayout.Gates.Length);
            foreach (var g in WhitePartyLayout.Gates)
            {
                Assert.AreEqual(WhitePartyLayout.Fence, Mathf.Max(Mathf.Abs(g.x), Mathf.Abs(g.z)), .01f);
                Assert.AreEqual(0f, Mathf.Min(Mathf.Abs(g.x), Mathf.Abs(g.z)), .01f, "on a street's centre line");
            }
            CollectionAssert.AreEquivalent(new[] { "WEST", "EAST", "SOUTH", "NORTH" }, WhitePartyLayout.Gates.Select(ReceiptRules.GateSide));
        }
    }

    public class SubwayRulesTests
    {
        [Test]
        public void EachTrainStopsAtBothStationsWithItsDoorsOpen()
        {
            foreach (int direction in new[] { 1, -1 })
            {
                var stops = new System.Collections.Generic.List<(int station, float x)>();
                bool doorsSeen = false; int lastStation = -1;
                // One whole trip, from the moment this track's train appears (westbound runs half a period later).
                double start = direction > 0 ? 0 : SubwayRules.Period * .5;
                for (double t = start; t < start + SubwayRules.Period; t += .05)
                {
                    var train = SubwayRules.At(t, direction);
                    if (train.phase == SubwayRules.Phase.Dwelling)
                    {
                        Assert.AreEqual(0f, train.speed);
                        if (train.station != lastStation) { stops.Add((train.station, train.x)); lastStation = train.station; }
                        doorsSeen |= train.doors > .99f;
                    }
                    else Assert.AreEqual(0f, train.doors, "doors only open at a platform");
                }
                Assert.IsTrue(doorsSeen);
                Assert.AreEqual(2, stops.Count, "two stops per trip");
                // Eastbound calls at BABY OIL AV then PARTY PL; westbound the other way round.
                Assert.AreEqual(direction > 0 ? 0 : 1, stops[0].station); Assert.AreEqual(direction > 0 ? 1 : 0, stops[1].station);
                foreach (var (station, x) in stops) Assert.AreEqual(station == 0 ? -WhitePartyLayout.StationX : WhitePartyLayout.StationX, x, .01f);
            }
        }

        [Test]
        public void TrainsMoveSmoothlyAndKeepRight()
        {
            foreach (int direction in new[] { 1, -1 })
            {
                var before = SubwayRules.At(0, direction);
                for (double t = .02; t < SubwayRules.Period; t += .02)
                {
                    var now = SubwayRules.At(t, direction);
                    if (before.running && now.running && now.trip == before.trip)
                    {
                        float moved = (now.x - before.x) * direction;
                        Assert.GreaterOrEqual(moved, -1e-3f, "never backs up");
                        Assert.Less(Mathf.Abs(now.x - before.x), SubwayRules.Cruise * .02f + .05f, "no jumps");
                    }
                    if (now.running) Assert.AreEqual(direction > 0 ? -WhitePartyLayout.TrackZ : WhitePartyLayout.TrackZ, now.z);
                    before = now;
                }
            }
            Assert.Less(SubwayRules.TripTime, SubwayRules.Period, "a train is gone before the next one comes");
        }

        [Test]
        public void AMovingTrainHitsPeopleOnItsTrackOnly()
        {
            double t = 0; SubwayRules.Train moving = default;
            for (; t < SubwayRules.Period; t += .1) { moving = SubwayRules.At(t, 1); if (moving.phase == SubwayRules.Phase.Hopping && Mathf.Abs(moving.speed) > 5f) break; }
            var onTrack = new Vector3(moving.x, WhitePartyLayout.TrackY, moving.z);
            Assert.IsTrue(SubwayRules.Hits(moving, onTrack));
            Assert.IsFalse(SubwayRules.Hits(moving, onTrack + Vector3.forward * 5.2f), "the other track");
            Assert.IsFalse(SubwayRules.Hits(moving, new Vector3(moving.x, WhitePartyLayout.PlatformY, -(WhitePartyLayout.Trench + 1f))), "up on the platform");
            Assert.IsFalse(SubwayRules.Hits(moving, onTrack + Vector3.right * (SubwayRules.TrainLength + 4f)), "ahead of it");
            Assert.IsTrue(SubwayRules.Approaching(moving, onTrack + Vector3.right * (SubwayRules.TrainLength * .5f + 6f), 4f));
            var standing = moving; standing.speed = 0f;
            Assert.IsFalse(SubwayRules.Hits(standing, onTrack), "a train standing at the platform hurts nobody");
        }

        [Test]
        public void NextArrivalCountsDownToTheStop()
        {
            for (double t = 0; t < 140; t += 7.3)
                foreach (int direction in new[] { 1, -1 })
                    foreach (int station in new[] { 0, 1 })
                    {
                        float wait = SubwayRules.NextArrival(t, direction, station);
                        Assert.That(wait, Is.InRange(0f, SubwayRules.Period));
                        var at = SubwayRules.At(t + wait + .05, direction);
                        Assert.AreEqual(SubwayRules.Phase.Dwelling, at.phase, $"t {t} dir {direction} station {station}");
                        Assert.AreEqual(station, at.station);
                    }
        }
    
        [Test]
        public void BackEntrancesAreTheMapsDetoursAndStandOnTheFootbridges()
        {
            var detours = WhitePartyLayout.Landmarks().detours;
            Assert.AreEqual(WhitePartyLayout.BackEntrances.Length, detours.Length);
            foreach (var at in detours)
            {
                Assert.AreEqual(WhitePartyLayout.BridgeX, Mathf.Abs(at.x), 1e-4f, "on the footbridge's line");
                Assert.AreEqual(WhitePartyLayout.BridgeDeck, at.y, 1e-4f, "level with its deck");
                Assert.Greater(Mathf.Abs(at.z), WhitePartyLayout.StationWall, "through the station wall");
                Assert.IsTrue(Mathf.Abs(at.x) < WhitePartyLayout.Fence, "inside the police line");
            }
        }
    }
}
