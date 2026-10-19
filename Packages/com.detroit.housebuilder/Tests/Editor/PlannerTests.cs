using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace DetroitHouseBuilder.Tests
{
    /// <summary>Planner-level tests (no kit assets needed): determinism, rules, locks.</summary>
    public class PlannerTests
    {
        static PropertyPlan Plan(PropertySpec spec, SeedSet seeds, SectionLocks locks = null, PropertyPlan prev = null, List<ValidationIssue> issues = null) =>
            PropertyPlanner.Plan(spec, seeds, locks ?? new SectionLocks(), prev, null, null, null, issues ?? new List<ValidationIssue>());

        [Test]
        public void SameSeedSameProperty()
        {
            for (int s = 1; s <= 20; s++)
            {
                var spec = new PropertySpec();
                var a = Plan(spec, new SeedSet { master = s * 101 });
                var b = Plan(spec, new SeedSet { master = s * 101 });
                Assert.AreEqual(JsonUtility.ToJson(a), JsonUtility.ToJson(b), $"seed {s * 101}");
            }
        }

        [Test]
        public void DifferentSeedsDiffer()
        {
            var spec = new PropertySpec();
            Assert.AreNotEqual(JsonUtility.ToJson(Plan(spec, new SeedSet { master = 1 })), JsonUtility.ToJson(Plan(spec, new SeedSet { master = 2 })));
        }

        [Test]
        public void NoRuleErrorsAcrossLotsAndConditions()
        {
            float[] widths = { 12.19f, 13.72f, 15.24f, 16.76f, 18.29f };
            for (int s = 0; s < 120; s++)
            {
                var r = new DetRandom((uint)(77 + s));
                var spec = new PropertySpec
                {
                    lotWidth = widths[s % widths.Length],
                    drivewaySide = (DrivewaySide)r.Range(0, 3),
                    garage = (GarageType)r.Range(0, 3),
                    condition = (PropertyCondition)r.Range(0, 6),
                    backyard = (BackyardPreset)r.Range(0, 6),
                    fenceCoverage = (FenceCoverage)r.Range(0, 6),
                };
                var issues = new List<ValidationIssue>();
                Plan(spec, new SeedSet { master = 9000 + s }, null, null, issues);
                foreach (var i in issues)
                    Assert.AreNotEqual(IssueSeverity.Error, i.severity, $"seed {9000 + s}: {i}");
            }
        }

        [Test]
        public void WindowHeadsAlignToHeadLine()
        {
            var p = Plan(new PropertySpec { houseType = HouseType.DetroitRanch }, new SeedSet { master = 4242 });
            float head = p.house.ffl + DetroitDims.HeadLine;
            foreach (var o in p.house.openings)
                if (o.kind != OpeningKind.Basement)
                    Assert.AreEqual(head, o.sill + o.height, 0.011f, o.family);
        }

        [Test]
        public void LockedHouseSurvivesYardAndGarageReroll()
        {
            var spec = new PropertySpec();
            var seeds = new SeedSet { master = 555 };
            var first = Plan(spec, seeds);
            var seeds2 = seeds.Clone();
            seeds2.overrideYard = true; seeds2.yard = 12;
            seeds2.overrideGarage = true; seeds2.garage = 34;
            var second = Plan(spec, seeds2, new SectionLocks { house = true, materials = true }, first);
            Assert.AreEqual(JsonUtility.ToJson(first.house), JsonUtility.ToJson(second.house));
            Assert.AreEqual(JsonUtility.ToJson(first.palette), JsonUtility.ToJson(second.palette));
        }

        [Test]
        public void NoDrivewayGateWithoutDriveway()
        {
            for (int s = 0; s < 30; s++)
            {
                var spec = new PropertySpec { drivewaySide = DrivewaySide.None, garage = GarageType.OneCar, fenceCoverage = FenceCoverage.FullProperty };
                var p = Plan(spec, new SeedSet { master = 300 + s });
                foreach (var run in p.fences.runs)
                    foreach (var g in run.gates)
                        Assert.IsFalse(g.drive, $"seed {300 + s}");
            }
        }

        [Test]
        public void GarageFacesTheDriveway()
        {
            for (int s = 0; s < 30; s++)
            {
                var p = Plan(new PropertySpec { garageAccess = GarageAccess.Driveway }, new SeedSet { master = 700 + s });
                if (!p.garage.enabled) continue;
                Assert.IsTrue(p.garage.doorFacesStreet);
                Assert.AreEqual(p.garage.z, p.driveway.zEnd, 0.01f, "driveway must end at the garage door");
            }
        }

        [Test]
        public void DrivewayAccessWithoutDrivewayUsesTheAlley()
        {
            var spec = new PropertySpec { drivewaySide = DrivewaySide.None, garageAccess = GarageAccess.Driveway, hasAlley = true };
            for (int s = 0; s < 20; s++)
            {
                var issues = new List<ValidationIssue>();
                var p = Plan(spec, new SeedSet { master = 1200 + s }, null, null, issues);
                Assert.IsTrue(p.garage.enabled, $"seed {1200 + s}");
                Assert.IsFalse(p.garage.doorFacesStreet, $"seed {1200 + s}");
                Assert.IsFalse(issues.Exists(i => i.severity == IssueSeverity.Error), string.Join("\n", issues));
            }
        }

        [Test]
        public void NarrowLotsDropTheSideDriveInsteadOfOverlapping()
        {
            for (int s = 0; s < 40; s++)
            {
                var spec = new PropertySpec { lotWidth = 9.14f + (s % 6) * 0.35f, drivewaySide = s % 2 == 0 ? DrivewaySide.Left : DrivewaySide.Right, garage = GarageType.TwoCar };
                var issues = new List<ValidationIssue>();
                var p = Plan(spec, new SeedSet { master = 1500 + s }, null, null, issues);
                foreach (var i in issues) Assert.AreNotEqual(IssueSeverity.Error, i.severity, $"lot {spec.lotWidth}: {i}");
                if (p.driveway.enabled)
                    Assert.IsFalse(p.driveway.Lane.Overlaps(p.house.Footprint), $"lot {spec.lotWidth}");
                else
                    Assert.IsTrue(issues.Exists(i => i.rule == "R-SITE-7"), $"lot {spec.lotWidth}: dropped drive must be explained");
            }
        }

        [Test]
        public void NarrowVariantIsRareOnWideLots()
        {
            // expected ~6% (0.30 x 0.15 of 0.745); 400 samples keep the bound far from sampling noise
            int narrow = 0;
            const int n = 400;
            for (int s = 0; s < n; s++)
                if (Plan(new PropertySpec { lotWidth = 18.29f, houseType = HouseType.DetroitRanch }, new SeedSet { master = 2000 + s }).house.variant == RanchVariant.NarrowHip) narrow++;
            Assert.Less(narrow, n * 0.11f, "60 ft lots should almost always get the broad-front ranch");
        }

        [Test]
        public void RandomSpecsNeverThrowOrError()
        {
            T E<T>(DetRandom r) where T : System.Enum { var v = (T[])System.Enum.GetValues(typeof(T)); return v[r.Range(0, v.Length)]; }
            for (int s = 0; s < 150; s++)
            {
                var r = new DetRandom((uint)(31000 + s));
                var spec = new PropertySpec
                {
                    lotWidth = r.Range(9.14f, 18.3f), lotDepth = r.Range(30.5f, 41.1f), ranchVariant = E<RanchVariant>(r), drivewaySide = E<DrivewaySide>(r),
                    garage = E<GarageType>(r), garageAccess = E<GarageAccess>(r), condition = E<PropertyCondition>(r), hasAlley = r.Chance(0.8f),
                    roof = E<RoofChoice>(r), porch = E<PorchChoice>(r), chimney = E<ChimneyChoice>(r), backyard = E<BackyardPreset>(r),
                    fenceCoverage = E<FenceCoverage>(r), frontFence = E<FenceStyle>(r), rearFence = E<FenceStyle>(r), driveway = E<DrivewayMaterial>(r),
                    frontWalk = E<FrontWalkChoice>(r), includePublicRightOfWay = r.Chance(0.9f), frontHedge = E<HedgeChoice>(r), windowAC = r.Chance(0.8f),
                    houseType = E<HouseType>(r), style = E<StoryStyle>(r),
                };
                var issues = new List<ValidationIssue>();
                Assert.DoesNotThrow(() => Plan(spec, new SeedSet { master = 41000 + s }, null, null, issues), JsonUtility.ToJson(spec));
                foreach (var i in issues) Assert.AreNotEqual(IssueSeverity.Error, i.severity, $"{i}\n{JsonUtility.ToJson(spec)}");
            }
        }

        [Test]
        public void HedgesLeaveWalksAndDriveOpenAndNeverMeetFrontFences()
        {
            for (int s = 0; s < 30; s++)
            {
                var seeds = new SeedSet { master = 6100 + s };
                var p = Plan(new PropertySpec { frontHedge = HedgeChoice.FrontAndSide, fenceCoverage = FenceCoverage.Backyard }, seeds);
                var hedges = p.frontYard.plants.FindAll(x => x.piece == "DHB_Hedge_L100");
                Assert.IsNotEmpty(hedges, $"seed {seeds.master}");
                foreach (var h in hedges)
                {
                    if (Mathf.Abs(h.yaw) > 1f) continue;          // side return runs along Z
                    float x0 = h.pos.x - h.length * 0.5f, x1 = h.pos.x + h.length * 0.5f;
                    if (p.driveway.enabled)
                        Assert.IsTrue(x1 <= p.driveway.x0 + 0.01f || x0 >= p.driveway.x1 - 0.01f, $"seed {seeds.master}: hedge over the drive");
                    foreach (var w in p.frontYard.walks)
                        for (int i = 0; i + 1 < w.path.Count; i++)
                        {
                            Vector2 a = w.path[i], b = w.path[i + 1];
                            if (Mathf.Min(a.y, b.y) > h.pos.y || Mathf.Max(a.y, b.y) < h.pos.y) continue;
                            float wx = Mathf.Abs(b.y - a.y) > 1e-4f ? Mathf.Lerp(a.x, b.x, (h.pos.y - a.y) / (b.y - a.y)) : a.x;
                            Assert.IsTrue(x1 <= wx - w.width * 0.5f + 0.01f || x0 >= wx + w.width * 0.5f - 0.01f, $"seed {seeds.master}: hedge across a walk");
                        }
                }
                var fenced = Plan(new PropertySpec { frontHedge = HedgeChoice.FrontAndSide, fenceCoverage = FenceCoverage.FullProperty }, seeds);
                Assert.IsFalse(fenced.frontYard.plants.Exists(x => x.piece == "DHB_Hedge_L100"), "hedge and front fence together");
            }
        }

        [Test]
        public void RerollingDrivewayOrFenceKeepsParentStreams()
        {
            var seeds = new SeedSet { master = 8080 };
            uint garage = seeds.Garage, yard = seeds.Yard, fence = seeds.Fence, drive = seeds.Driveway;
            seeds.overrideDriveway = true; seeds.driveway = 5;
            seeds.overrideFence = true; seeds.fence = 6;
            Assert.AreEqual(garage, seeds.Garage);
            Assert.AreEqual(yard, seeds.Yard);
            Assert.AreNotEqual(fence, seeds.Fence);
            Assert.AreNotEqual(drive, seeds.Driveway);
            seeds.ClearOverrides();
            Assert.IsFalse(seeds.AnyOverride);
            Assert.AreEqual(fence, seeds.Fence);
            Assert.AreEqual(drive, seeds.Driveway);
        }

        [Test]
        public void IssuesOnTheLotCarryLocations()
        {
            // a 2-car garage on a short, narrow lot reliably produces site warnings
            int located = 0, total = 0;
            for (int s = 0; s < 60; s++)
            {
                var issues = new List<ValidationIssue>();
                Plan(new PropertySpec { lotWidth = 9.14f, lotDepth = 30.48f, garage = GarageType.TwoCar, drivewaySide = DrivewaySide.None }, new SeedSet { master = 600 + s }, null, null, issues);
                foreach (var i in issues)
                {
                    if (i.rule == "R-SITE-3" || i.rule == "ARCH") continue;     // lot-wide notes
                    total++;
                    if (i.hasLocation) located++;
                }
            }
            Assert.AreEqual(total, located);
        }

        // ------------------------------------------------------------------ bungalows, two-stories, flats, cottages

        static IEnumerable<(StoryStyle st, PropertyPlan p, List<ValidationIssue> issues)> StoryPlans(int perStyle)
        {
            foreach (StoryStyle st in System.Enum.GetValues(typeof(StoryStyle)))
            {
                if (st == StoryStyle.Auto) continue;
                for (int s = 0; s < perStyle; s++)
                {
                    float lot = st == StoryStyle.WorkerCottage || st == StoryStyle.TwoFlat ? 10.67f : st == StoryStyle.Colonial ? 15.24f : 12.19f;
                    var spec = new PropertySpec { style = st, lotWidth = lot, condition = (PropertyCondition)(s % 5) };
                    var issues = new List<ValidationIssue>();
                    var p = Plan(spec, new SeedSet { master = 20000 + (int)st * 1000 + s }, null, null, issues);
                    yield return (st, p, issues);
                }
            }
        }

        [Test]
        public void EveryStoryStylePlansWithoutErrors()
        {
            foreach (var (st, p, issues) in StoryPlans(12))
            {
                Assert.AreEqual(st.ToString(), p.house.style, "the requested style is built");
                foreach (var i in issues) Assert.AreNotEqual(IssueSeverity.Error, i.severity, $"{st}: {i}");
            }
        }

        [Test]
        public void StoryWindowHeadsAlignPerFloor()
        {
            foreach (var (st, p, _) in StoryPlans(6))
            {
                var h = p.house;
                foreach (var o in h.openings)
                {
                    if (o.kind == OpeningKind.Basement || o.level == 2) continue;
                    float floor = o.level == 1 ? h.floor2 : o.level == -1 ? 0.6f : h.ffl;
                    Assert.AreEqual(floor + DetroitDims.HeadLine, o.sill + o.height, 0.011f, $"{st} {o.facade} {o.family} level {o.level}");
                }
            }
        }

        [Test]
        public void PorchesDormersAndDetailsStayInBounds()
        {
            foreach (var (st, p, _) in StoryPlans(10))
            {
                var h = p.house;
                var pc = h.porch;
                float ridge = RanchPlanner.RidgeHeight(h);
                if (pc.enabled)
                {
                    Assert.GreaterOrEqual(pc.x0, -0.001f, $"{st}: porch inside the front");
                    Assert.LessOrEqual(pc.x1, h.width + 0.001f, $"{st}: porch inside the front");
                    foreach (var x in pc.posts) Assert.IsTrue(x > pc.x0 && x < pc.x1, $"{st}: post off the porch");
                    foreach (var pp in h.porchProps)
                    {
                        Assert.IsTrue(pp.pos.x >= pc.x0 && pp.pos.x <= pc.x1 && pp.pos.z >= -pc.depth && pp.pos.z <= 0f, $"{st}: {pp.piece} off the porch");
                        if (pp.piece != "DHB_Doormat" && !pp.piece.StartsWith("DHB_Planter"))
                            Assert.IsFalse(Mathf.Abs(pp.pos.x - pc.stepsX) < pc.stepsWidth * 0.5f, $"{st}: {pp.piece} blocks the steps");
                    }
                }
                foreach (var d in h.dormers) Assert.Less(d.wallTop, ridge, $"{st}: dormer above the ridge");
                foreach (var o in h.openings) Assert.IsFalse(o.lintel && o.soldier, $"{st}: stone lintel and soldier course on one opening");
                foreach (var v in h.vents) Assert.Greater(v.sill, h.plate, $"{st}: vent below the gable");
                Assert.That(h.grime, Is.InRange(0f, 1f));
            }
        }

        [Test]
        public void BrickCoursingMeetsTheSoldierCourses()
        {
            const float course = 0.2f / 3f;
            foreach (var (st, p, _) in StoryPlans(6))
            {
                var h = p.house;
                if (h.cladding != "brick") continue;
                foreach (var o in h.openings)
                {
                    if (!o.soldier || o.level < 0) continue;
                    float top = o.sill + o.height + 0.2f + h.courseOffset;       // soldier course top on a bed joint
                    float off = Mathf.Repeat(top + course * 0.5f, course) - course * 0.5f;
                    Assert.AreEqual(0f, off, 0.002f, $"{st} {o.facade} {o.family} level {o.level}");
                }
            }
        }

        [Test]
        public void MixedLotsGetStoryHousesToo()
        {
            int story = 0, ranch = 0;
            for (int s = 0; s < 60; s++)
            {
                var p = Plan(new PropertySpec { lotWidth = s % 2 == 0 ? 10.67f : 15.24f }, new SeedSet { master = 30000 + s });
                if (p.house.IsRanch) ranch++; else story++;
            }
            Assert.Greater(story, 10, "the default (Mixed) should build bungalows / two-stories / flats");
            Assert.Greater(ranch, 0, "and still some ranches on the wider lots");
        }
    }
}
