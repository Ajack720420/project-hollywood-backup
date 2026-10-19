using NUnit.Framework;
using UnityEngine;

namespace DetroitHouseBuilder.Tests
{
    /// <summary>DetroitProperty component behaviour (runs without kit assets: pieces are reported missing).</summary>
    public class PropertyComponentTests
    {
        static DetroitProperty Make(out GameObject go)
        {
            go = new GameObject("DHB_Test_Property");
            return go.AddComponent<DetroitProperty>();
        }

        [Test]
        public void SeedHistoryStepsBackForwardAndBranches()
        {
            var p = Make(out var go);
            try
            {
                p.Randomize(1);
                p.Randomize(2);
                p.Randomize(3);
                Assert.IsTrue(p.StepHistory(-1));
                Assert.AreEqual(2, p.seeds.master);
                Assert.IsTrue(p.StepHistory(+1));
                Assert.AreEqual(3, p.seeds.master);
                Assert.IsFalse(p.CanStepHistory(+1));
                Assert.IsTrue(p.StepHistory(-2));
                p.Randomize(9);
                CollectionAssert.AreEqual(new[] { 1, 9 }, p.seedHistory);
            }
            finally { PropertyBuilder.DestroyWithMeshes(go); }
        }

        [Test]
        public void RandomizeClearsStreamOverrides()
        {
            var p = Make(out var go);
            try
            {
                p.Generate();
                p.Regenerate(Section.Garage, 1234);
                Assert.IsTrue(p.seeds.overrideGarage);
                Assert.IsTrue(p.seeds.overrideDriveway, "re-rolling the garage pins the driveway stream");
                p.Randomize(77);
                Assert.IsFalse(p.seeds.AnyOverride);
            }
            finally { PropertyBuilder.DestroyWithMeshes(go); }
        }

        [Test]
        public void FavoriteReproducesTheResult()
        {
            var p = Make(out var go);
            try
            {
                p.Randomize(4321);
                string house = JsonUtility.ToJson(p.plan.house);
                var fav = p.SaveFavorite("x");
                p.Randomize(1);
                p.ApplyFavorite(fav);
                Assert.AreEqual(house, JsonUtility.ToJson(p.plan.house));
            }
            finally { PropertyBuilder.DestroyWithMeshes(go); }
        }

        [Test]
        public void SetMaterialKeepsPlansAndLocksMaterials()
        {
            var p = Make(out var go);
            try
            {
                p.Randomize(99);
                string plans = JsonUtility.ToJson(p.plan.house) + JsonUtility.ToJson(p.plan.fences);
                p.SetMaterial("R_Brick", "Brick_Brown", 2);
                Assert.IsTrue(p.locks.materials);
                Assert.AreEqual("Brick_Brown", p.plan.palette.Get("R_Brick").id);
                Assert.AreEqual(plans, JsonUtility.ToJson(p.plan.house) + JsonUtility.ToJson(p.plan.fences));
                p.Randomize(100);
                Assert.AreEqual("Brick_Brown", p.plan.palette.Get("R_Brick").id, "locked palette survives randomize");
            }
            finally { PropertyBuilder.DestroyWithMeshes(go); }
        }

        [Test]
        public void RerollOfLockedSectionDoesNothing()
        {
            var p = Make(out var go);
            try
            {
                p.Randomize(42);
                p.locks.garage = true;
                string before = JsonUtility.ToJson(p.seeds) + JsonUtility.ToJson(p.plan.garage);
                p.Regenerate(Section.Garage, 999);
                Assert.AreEqual(before, JsonUtility.ToJson(p.seeds) + JsonUtility.ToJson(p.plan.garage));
            }
            finally { PropertyBuilder.DestroyWithMeshes(go); }
        }

        [Test]
        public void WindowAcOnlyInBedroomDoubleHungsWithoutBars()
        {
            int units = 0;
            for (int s = 0; s < 60; s++)
            {
                var plan = PropertyPlanner.Plan(new PropertySpec { condition = PropertyCondition.Aged, bedroomWindows = BedWindowChoice.DoubleHungPair },
                                                new SeedSet { master = 5100 + s }, new SectionLocks(), null, null, null, null, new System.Collections.Generic.List<ValidationIssue>());
                int perHouse = 0;
                foreach (var o in plan.house.openings)
                {
                    if (!o.ac) continue;
                    units++;
                    perHouse++;
                    Assert.AreEqual("bed", o.room);
                    Assert.IsTrue(o.family.StartsWith("DH"), o.family);
                    Assert.IsFalse(o.bars || o.boarded);
                }
                Assert.LessOrEqual(perHouse, 2);
            }
            Assert.Greater(units, 10, "aged houses with double-hung bedrooms should often have window units");
        }

        [Test]
        public void SectionRootsHoldNoComponents()
        {
            var p = Make(out var go);
            try
            {
                p.Randomize(5);
                foreach (var n in PropertyBuilder.SectionNames)
                {
                    var t = go.transform.Find(n);
                    if (t != null) Assert.AreEqual(1, t.GetComponents<Component>().Length, n + " should only have its Transform");
                }
            }
            finally { PropertyBuilder.DestroyWithMeshes(go); }
        }
    }
}
