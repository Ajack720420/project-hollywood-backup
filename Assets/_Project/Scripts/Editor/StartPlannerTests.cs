#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using UnityEngine;

namespace ProjectHollywood.Editor.Tests
{
    public class StartPlannerTests
    {
        // A 200 m x 200 m block of candidate spots every 10 m.
        private static List<Vector3> Grid()
        {
            var points = new List<Vector3>();
            for (int x = -100; x <= 100; x += 10) for (int z = -100; z <= 100; z += 10) points.Add(new Vector3(x, 0, z));
            return points;
        }

        private static float Flat(Vector3 a, Vector3 b) { a.y = b.y = 0; return Vector3.Distance(a, b); }

        [Test]
        public void GuestsSpreadOutAndDiddyStartsASafeDistanceAway()
        {
            var points = Grid();
            for (int seed = 0; seed < 50; seed++)
            {
                Assert.IsTrue(StartPlanner.Plan(points, 4, new System.Random(seed), out var guests, out int diddy));
                Assert.AreEqual(4, guests.Distinct().Count(), "every guest gets their own spot");
                Assert.IsFalse(guests.Contains(diddy));
                for (int a = 0; a < 4; a++)
                {
                    Assert.GreaterOrEqual(Flat(points[guests[a]], points[diddy]), StartPlanner.DiddySafeDistance, $"seed {seed}: Diddy too close");
                    for (int b = a + 1; b < 4; b++)
                        Assert.GreaterOrEqual(Flat(points[guests[a]], points[guests[b]]), StartPlanner.GuestSpacing, $"seed {seed}: guests bunched up");
                }
            }
        }

        [Test]
        public void StartsChangeFromMatchToMatch()
        {
            var points = Grid();
            var diddyStarts = new HashSet<int>(); var firstGuest = new HashSet<int>();
            for (int seed = 0; seed < 30; seed++)
            {
                StartPlanner.Plan(points, 4, new System.Random(seed), out var guests, out int diddy);
                diddyStarts.Add(diddy); firstGuest.Add(guests[0]);
            }
            Assert.Greater(diddyStarts.Count, 10, "Diddy is not tied to one spot (the mansion)");
            Assert.Greater(firstGuest.Count, 10);
        }

        [Test]
        public void ASmallMapStillGivesEveryoneTheBestSpacingItCan()
        {
            var points = new List<Vector3> { new Vector3(0, 0, 0), new Vector3(5, 0, 0), new Vector3(10, 0, 0), new Vector3(30, 0, 0) };
            Assert.IsTrue(StartPlanner.Plan(points, 2, new System.Random(3), out var guests, out int diddy));
            float nearestGuest = guests.Min(g => Flat(points[g], points[diddy]));
            float best = points.Select((p, i) => i).Where(i => !guests.Contains(i)).Max(i => guests.Min(g => Flat(points[g], points[i])));
            Assert.AreEqual(best, nearestGuest, 1e-4f, "too small for the safe distance: Diddy takes the furthest spot there is");
            Assert.IsFalse(StartPlanner.Plan(points.Take(2).ToList(), 2, new System.Random(1), out _, out _), "not enough spots for everyone");
        }

        [Test]
        public void NewStartsFaceIntoTheMap()
        {
            Assert.AreEqual(0f, StartPlanner.FacingYaw(new Vector3(0, 0, -20), Vector3.zero), 1e-3f);
            Assert.AreEqual(180f, Mathf.Abs(StartPlanner.FacingYaw(new Vector3(0, 0, 20), Vector3.zero)), 1e-3f);
            Assert.AreEqual(-90f, StartPlanner.FacingYaw(new Vector3(20, 0, 0), Vector3.zero), 1e-3f);
        }
    }
}
#endif
