using System.Collections.Generic;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using UnityEngine;

namespace ProjectHollywood.Headless.Tests
{
    /// <summary>Sector Z wave planning (ZombieWaveRules): co-op scaling, spawn safety, archetype and toughness.</summary>
    public sealed class ZombieWaveRulesTests
    {
        [Test]
        public void SoloWavesAreExactlyTheOldWaves()
        {
            for (int wave = 1; wave <= 12; wave++)
            {
                Assert.AreEqual(System.Math.Min(40, 6 + wave * 4), ZombieWaveRules.TotalToSpawn(wave, 1), $"wave {wave} total");
                Assert.AreEqual(System.Math.Min(18, 7 + wave * 2), ZombieWaveRules.MaxConcurrent(wave, 1, 24), $"wave {wave} concurrent");
                Assert.AreEqual(System.Math.Max(.32f, .95f - wave * .06f), ZombieWaveRules.SpawnInterval(wave), .0001f, $"wave {wave} interval");
            }
            Assert.AreEqual(1f, ZombieWaveRules.HealthScale(1), .0001f, "wave 1 toughness unchanged");
            Assert.AreEqual(4.5f, ZombieWaveRules.IntermissionSeconds, .0001f);
        }

        [Test]
        public void BiggerSquadsGetBiggerWavesButNeverUnbounded()
        {
            Assert.Greater(ZombieWaveRules.TotalToSpawn(1, 4), ZombieWaveRules.TotalToSpawn(1, 1));
            Assert.AreEqual(ZombieWaveRules.TotalToSpawn(1, 1) + 9, ZombieWaveRules.TotalToSpawn(1, 4), "three extra fighters, three hostiles each");
            Assert.Greater(ZombieWaveRules.MaxConcurrent(1, 4, 24), ZombieWaveRules.MaxConcurrent(1, 1, 24));
            for (int wave = 1; wave <= 20; wave++)
                for (int players = 1; players <= 8; players++)
                {
                    Assert.LessOrEqual(ZombieWaveRules.TotalToSpawn(wave, players), ZombieWaveRules.MaxWaveTotal);
                    Assert.LessOrEqual(ZombieWaveRules.MaxConcurrent(wave, players, 24), 22, "corpses hold pool slots while they fall");
                }
            Assert.AreEqual(ZombieWaveRules.TotalToSpawn(3, 1), ZombieWaveRules.TotalToSpawn(3, 0), "a missing count reads as solo, never empty");
        }

        [Test]
        public void LaterWavesAreTougherAndFasterButCapped()
        {
            Assert.Greater(ZombieWaveRules.HealthScale(5), ZombieWaveRules.HealthScale(2));
            Assert.AreEqual(1.5f, ZombieWaveRules.HealthScale(30), .0001f, "toughness caps");
            Assert.Less(ZombieWaveRules.SpawnInterval(8), ZombieWaveRules.SpawnInterval(1));
            Assert.AreEqual(.32f, ZombieWaveRules.SpawnInterval(30), .0001f, "spawn rate floors");
        }

        [Test]
        public void ArchetypesUnlockInOrder()
        {
            // Shambler 0, Runner 1, Crawler 2, Brute 3 (HangoutZombie.Archetype bytes).
            Assert.AreEqual((byte)1, ZombieWaveRules.PickArchetypeKind(1, .10f), "wave 1 runner");
            Assert.AreEqual((byte)0, ZombieWaveRules.PickArchetypeKind(1, .90f), "wave 1 shambler");
            Assert.AreEqual((byte)1, ZombieWaveRules.PickArchetypeKind(1, .20f), "wave 1 runner band");
            Assert.AreEqual((byte)2, ZombieWaveRules.PickArchetypeKind(2, .20f), "crawlers from wave 2");
            Assert.AreEqual((byte)2, ZombieWaveRules.PickArchetypeKind(2, .05f), "wave 2 low roll lands in the crawler band");
            Assert.AreEqual((byte)3, ZombieWaveRules.PickArchetypeKind(3, .05f), "brutes from wave 3");
            Assert.AreNotEqual((byte)3, ZombieWaveRules.PickArchetypeKind(2, .05f), "no brutes before wave 3");
            Assert.AreNotEqual((byte)2, ZombieWaveRules.PickArchetypeKind(1, .20f), "no crawlers on wave 1");
        }

        [Test]
        public void SpawnsKeepClearOfFightersWhenAnyPadCan()
        {
            var pads = new List<Vector3> { new Vector3(0f, 0f, 0f), new Vector3(20f, 0f, 0f), new Vector3(-20f, 0f, 0f) };
            var fighters = new List<Vector3> { new Vector3(1f, 0f, 0f) };
            int pick = ZombieWaveRules.PickSpawnIndex(pads, fighters, ZombieWaveRules.MinSpawnDistance);
            Assert.AreNotEqual(0, pick, "never the pad a fighter is standing on");
            Assert.GreaterOrEqual(ZombieWaveRules.FlatDistance(pads[pick], fighters[0]), ZombieWaveRules.MinSpawnDistance);
            // Height does not make a pad safe.
            var highFighter = new List<Vector3> { new Vector3(0f, 40f, 0f) };
            Assert.AreNotEqual(0, ZombieWaveRules.PickSpawnIndex(pads, highFighter, ZombieWaveRules.MinSpawnDistance));
            // Nowhere clear (two pads occupied, third within MinSpawnDistance of one): still the furthest pad.
            var crowded = new List<Vector3> { new Vector3(0f, 0f, 0f), new Vector3(20f, 0f, 0f), new Vector3(-14f, 0f, 0f) };
            Assert.AreEqual(2, ZombieWaveRules.PickSpawnIndex(pads, crowded, ZombieWaveRules.MinSpawnDistance), "furthest pad wins when none is clear");
            // Every pad equally occupied: deterministic first pad.
            var surrounded = new List<Vector3> { new Vector3(0f, 0f, 0f), new Vector3(20f, 0f, 0f), new Vector3(-20f, 0f, 0f) };
            Assert.AreEqual(0, ZombieWaveRules.PickSpawnIndex(pads, surrounded, ZombieWaveRules.MinSpawnDistance));
            Assert.AreEqual(-1, ZombieWaveRules.PickSpawnIndex(new List<Vector3>(), fighters, 9f));
            Assert.AreEqual(0, ZombieWaveRules.PickSpawnIndex(pads, new List<Vector3>(), 9f));
        }
    }
}
