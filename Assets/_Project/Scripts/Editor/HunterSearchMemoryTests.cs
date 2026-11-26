#if UNITY_EDITOR
using NUnit.Framework;
using ProjectHollywood.Player;
using UnityEngine;

namespace ProjectHollywood.Editor.Tests
{
    public sealed class HunterSearchMemoryTests
    {
        private static float Flat(Vector3 to) => Vector3.Distance(Vector3.zero, to);

        [Test]
        public void FresherLeadWinsAtEqualDistance()
        {
            var memory = new HunterSearchMemory();
            memory.Report(new Vector3(10, 0, 0), HunterLeadSource.Footstep, 1f, 0f);
            memory.Report(new Vector3(-10, 0, 0), HunterLeadSource.Footstep, 1f, 5f);
            Assert.IsTrue(memory.TryBest(6f, Flat, out var best));
            Assert.AreEqual(-10f, best.position.x, .001f);
        }

        [Test]
        public void LeadsExpireAfterTheirLifetime()
        {
            var memory = new HunterSearchMemory();
            memory.Report(Vector3.one, HunterLeadSource.Footstep, 1f, 0f);
            Assert.IsTrue(memory.TryBest(HunterSearchMemory.Lifetime(HunterLeadSource.Footstep) * .5f, _ => 0f, out _));
            Assert.IsFalse(memory.TryBest(HunterSearchMemory.Lifetime(HunterLeadSource.Footstep) + .1f, _ => 0f, out _));
            Assert.AreEqual(0, memory.Count, "expired leads are dropped");
        }

        // A hunch about a guest across the map: not worth the walk while the chase is warm, worth it once he's gone cold, and
        // still worth it on the way there (it shrinks no faster than the walk does).
        [Test]
        public void AFarHunchIsFollowedOnceTheTrailHasGoneCold()
        {
            var memory = new HunterSearchMemory();
            memory.Report(new Vector3(100, 0, 0), HunterLeadSource.Hunch, .9f, 0f);
            Assert.IsFalse(memory.TryBest(0f, Flat, out _), "warm: a 100 m walk outweighs it");
            Assert.IsTrue(memory.TryBest(0f, Flat, out _, HunterSearchMemory.ColdPathCostScale), "cold: go");
            for (float t = 2f; t < 19f; t += 2f)
            {
                float left = 100f - 5.25f * t;   // sprinting to it
                Assert.IsTrue(memory.TryBest(t, _ => left, out _, HunterSearchMemory.ColdPathCostScale), $"still worth it {left:F0} m out at {t} s");
            }
            Assert.Greater(HunterSearchMemory.Lifetime(HunterLeadSource.Hunch), HunterSearchMemory.Lifetime(HunterLeadSource.Footstep));
        }

        // A prowl (ProwlRules) is the walk across the map by design: worth it even with the trail warm, from 250 m away (round
        // Cristal Lake), all the way there at a run; a noise close by still comes first.
        [Test]
        public void AProwlIsWorthTheWalkAcrossTheMapEvenWhileTheTrailIsWarm()
        {
            var memory = new HunterSearchMemory();
            memory.Report(new Vector3(250, 0, 0), HunterLeadSource.Prowl, 1f, 0f);
            Assert.IsTrue(memory.TryBest(0f, Flat, out var lead), "warm, 250 m: still goes");
            Assert.AreEqual(HunterLeadSource.Prowl, lead.source);
            for (float t = 2f; t < 46f; t += 2f)
            {
                float left = 250f - 5.25f * t;
                Assert.IsTrue(memory.TryBest(t, _ => left, out _), $"still worth it {left:F0} m out at {t} s");
            }
            memory.Report(new Vector3(0, 0, 8), HunterLeadSource.Footstep, .9f, 0f);
            Assert.IsTrue(memory.TryBest(0f, Flat, out lead));
            Assert.AreEqual(HunterLeadSource.Footstep, lead.source, "a footstep 8 m away is checked first");
        }

        [Test]
        public void ABonusSendsThePatrolWhereTheGuestsHaveToGo()
        {
            var memory = new HunterSearchMemory();
            var points = new[] { new Vector3(10, 0, 0), new Vector3(60, 0, 0) };
            memory.ResetPatrol(points.Length, 0f);
            Assert.AreEqual(0, memory.PickPatrol(points, 0f, Flat, _ => 0f), "nearer first, all else equal");
            Assert.AreEqual(1, memory.PickPatrol(points, 0f, Flat, _ => 0f, bonus: i => i == 1 ? 60f : 0f), "the payphone end");
        }

        [Test]
        public void ASurvivorLeavesOneLeadNotATrail()
        {
            var memory = new HunterSearchMemory();
            for (int i = 0; i < 6; i++) memory.Report(new Vector3(i * 5, 0, 0), HunterLeadSource.Footstep, 1f, i, subject: 42);
            Assert.AreEqual(1, memory.Count);
            Assert.AreEqual(25f, memory.Leads[0].position.x, .001f);
        }

        [Test]
        public void NearbyNoisesMergeIntoOneLead()
        {
            var memory = new HunterSearchMemory();
            memory.Report(new Vector3(0, 0, 0), HunterLeadSource.Ring, 1f, 0f);
            memory.Report(new Vector3(1.5f, 0, 0), HunterLeadSource.HidingNoise, 1f, 1f);
            memory.Report(new Vector3(20, 0, 0), HunterLeadSource.Ring, 1f, 1f);
            Assert.AreEqual(2, memory.Count);
        }

        [Test]
        public void ASurvivorLeadAbsorbsTheNoiseItMovedOnto()
        {
            var memory = new HunterSearchMemory();
            memory.Report(new Vector3(20, 0, 0), HunterLeadSource.HidingNoise, 1f, 0f);
            memory.Report(new Vector3(0, 0, 0), HunterLeadSource.Footstep, .5f, 0f, subject: 7);
            memory.Report(new Vector3(19, 0, 0), HunterLeadSource.Footstep, .5f, 1f, subject: 7);
            Assert.AreEqual(1, memory.Count);
            Assert.AreEqual(7, memory.Leads[0].subject);
        }

        [Test]
        public void DistantWeakLeadsAreNotWorthTheWalk()
        {
            var memory = new HunterSearchMemory();
            memory.Report(new Vector3(100, 0, 0), HunterLeadSource.Footstep, .3f, 0f);
            Assert.IsFalse(memory.TryBest(0f, Flat, out _));
            memory.Report(new Vector3(5, 0, 0), HunterLeadSource.Footstep, .3f, 0f);
            Assert.IsTrue(memory.TryBest(0f, Flat, out var best));
            Assert.AreEqual(5f, best.position.x, .001f);
        }

        [Test]
        public void UnreachableLeadsAreSkipped()
        {
            var memory = new HunterSearchMemory();
            memory.Report(new Vector3(3, 0, 0), HunterLeadSource.Ring, 1f, 0f);
            memory.Report(new Vector3(-8, 0, 0), HunterLeadSource.Ring, .8f, 0f);
            Assert.IsTrue(memory.TryBest(0f, p => p.x > 0 ? -1f : Flat(p), out var best));
            Assert.AreEqual(-8f, best.position.x, .001f);
        }

        [Test]
        public void ResolveDropsCheckedLeads()
        {
            var memory = new HunterSearchMemory();
            memory.Report(new Vector3(0, 0, 0), HunterLeadSource.Ring, 1f, 0f);
            memory.Report(new Vector3(10, 0, 0), HunterLeadSource.Ring, 1f, 0f);
            memory.Resolve(new Vector3(.5f, 0, 0), HunterSearchMemory.MergeRadius);
            Assert.AreEqual(1, memory.Count);
            Assert.AreEqual(10f, memory.Leads[0].position.x, .001f);
        }

        [Test]
        public void ForgettingASurvivorKeepsOtherLeads()
        {
            var memory = new HunterSearchMemory();
            memory.Report(new Vector3(0, 0, 0), HunterLeadSource.Sight, 1f, 0f, subject: 3);
            memory.Report(new Vector3(10, 0, 0), HunterLeadSource.Footstep, 1f, 0f, subject: 4);
            memory.Report(new Vector3(20, 0, 0), HunterLeadSource.Ring, 1f, 0f);
            memory.Forget(3);
            memory.Forget(HunterSearchMemory.NoSubject);
            Assert.AreEqual(2, memory.Count);
            foreach (var lead in memory.Leads) Assert.AreNotEqual(3, lead.subject);
        }

        [Test]
        public void FullMemoryReplacesItsWeakestLead()
        {
            var memory = new HunterSearchMemory();
            for (int i = 0; i < HunterSearchMemory.Capacity; i++)
                memory.Report(new Vector3(i * 10, 0, 0), HunterLeadSource.Footstep, i == 3 ? .1f : .9f, 0f);
            memory.Report(new Vector3(500, 0, 0), HunterLeadSource.Ring, 1f, 0f);
            Assert.AreEqual(HunterSearchMemory.Capacity, memory.Count);
            foreach (var lead in memory.Leads) Assert.AreNotEqual(30f, lead.position.x, "the weakest lead was evicted");
        }

        [Test]
        public void PatrolPrefersAreasLeftAloneLongest()
        {
            var memory = new HunterSearchMemory();
            var points = new[] { new Vector3(10, 0, 0), new Vector3(-10, 0, 0) };
            memory.ResetPatrol(points.Length, 0f);
            memory.MarkVisited(0, 50f);
            Assert.AreEqual(1, memory.PickPatrol(points, 60f, Flat, _ => 0f));
            memory.MarkVisited(1, 70f);
            Assert.AreEqual(0, memory.PickPatrol(points, 80f, Flat, _ => 0f));
        }

        [Test]
        public void PatrolSkipsUnreachableAndCurrentPoints()
        {
            var memory = new HunterSearchMemory();
            var points = new[] { new Vector3(1, 0, 0), new Vector3(2, 0, 0), new Vector3(3, 0, 0) };
            memory.ResetPatrol(points.Length, 0f);
            Assert.AreEqual(2, memory.PickPatrol(points, 0f, p => p.x < 1.5f ? -1f : Flat(p), _ => 0f, exclude: 1));
            Assert.AreEqual(-1, memory.PickPatrol(new Vector3[0], 0f, Flat, _ => 0f), "mismatched point count");
        }

        [Test]
        public void CrouchingAndStillnessAreQuieterThanWalking()
        {
            float walking = HunterSearchMemory.HearingRange(5f, false, false, true);
            float crouching = HunterSearchMemory.HearingRange(2f, true, false, true);
            Assert.Greater(walking, crouching * 3);
            Assert.AreEqual(0f, HunterSearchMemory.HearingRange(.1f, false, false, true), "standing still makes no footsteps");
            Assert.AreEqual(walking * HunterSearchMemory.OccludedHearing, HunterSearchMemory.HearingRange(5f, false, false, false), .001f);
        }

        [Test]
        public void HeardPositionsBlurWithDistance()
        {
            var listener = Vector3.zero;
            Assert.AreEqual(0f, Vector3.Distance(new Vector3(4, 0, 0), HunterSearchMemory.PerceivedPosition(new Vector3(4, 0, 0), listener, 0f, .3f)), .001f);
            for (int i = 0; i < 20; i++)
            {
                var source = new Vector3(20, 0, 0);
                var heard = HunterSearchMemory.PerceivedPosition(source, listener, i / 20f, i / 7f % 1f);
                Assert.LessOrEqual(Vector3.Distance(source, heard), 20 * .15f + .001f);
                Assert.AreEqual(0f, heard.y, .001f, "blur stays on the ground plane");
            }
        }

        [Test]
        public void InterceptLeadsARunnerButNotFarPastATurn()
        {
            var target = new Vector3(10, 0, 0);
            var running = new Vector3(0, 0, 6);
            Vector3 aim = HunterSearchMemory.Intercept(Vector3.zero, target, running, 5.25f);
            Assert.AreEqual(6f * 1.2f, aim.z, .001f, "lead time is capped");
            Vector3 close = HunterSearchMemory.Intercept(new Vector3(9, 0, 0), target, running, 5.25f);
            Assert.Less(close.z, 1.5f, "little lead when already close");
            Assert.AreEqual(target, HunterSearchMemory.Intercept(Vector3.zero, target, new Vector3(.1f, 0, 0), 5.25f), "a standing target is not led");
        }
    }
}
#endif
