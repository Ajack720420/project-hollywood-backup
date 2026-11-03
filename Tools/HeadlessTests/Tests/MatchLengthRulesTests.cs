using NUnit.Framework;
using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using UnityEngine;

namespace ProjectHollywood.Headless.Tests
{
    /// <summary>
    /// Match length (doubled 2026-11-02): three 8-minute rounds, and the timings that pace a match scaled with them.
    /// </summary>
    public sealed class MatchLengthRulesTests
    {
        [Test]
        public void RoundsAreEightMinutesEach()
        {
            var config = ScriptableObject.CreateInstance<GameConfig>();
            Assert.AreEqual(480f, config.round1DurationSeconds, .01f);
            Assert.AreEqual(480f, config.round2DurationSeconds, .01f);
            Assert.AreEqual(480f, config.round3DurationSeconds, .01f);
        }

        [Test]
        public void TheLeakRaceIsPacedForTheLongerRounds()
        {
            const float round = 480f;
            // Receipts turn up half as often as with 4-minute rounds, but a full house's worth is still out in the first half
            // of round one, so guests can always reach the raid long before the clock runs out.
            Assert.AreEqual(48f, ReceiptRules.ReleaseIntervalSeconds, .01f);
            int required = ReceiptRules.Required(4), spawned = ReceiptRules.Spawned(required);
            float allNeeded = 0f;
            while (ReceiptRules.ReleasedBy(allNeeded, spawned) < required) allNeeded += 1f;
            Assert.That(allNeeded, Is.InRange(100f, round * .5f));
            float all = 0f;
            while (ReceiptRules.ReleasedBy(all, spawned) < spawned) all += 1f;
            Assert.Less(all, round, "every spare is out within round one");
        }

        [Test]
        public void RoundTwoHazardsKeepTheirShareOfTheRound()
        {
            const float round = 480f;
            Assert.AreEqual(.25f, MatchVarietyRules.LockdownSeconds / round, .001f, "a quarter of the round, as with 60 s of 240");
            Assert.AreEqual(150f / 480f, MatchVarietyRules.SpillSeconds / round, .001f, "as with 75 s of 240");
            // Round three's sweeps keep their cadence: a longer final round simply has more of them.
            Assert.AreEqual(30f, MatchVarietyRules.SweepEverySeconds, .01f);
        }

        [Test]
        public void TheRaidFinaleIsNotStretched()
        {
            // Escapes are a run for the gate, not a wait: the finale's timings stay as they were.
            Assert.AreEqual(120f, ReceiptRules.RaidEscapeWindowSeconds, .01f);
            Assert.AreEqual(20f, ReceiptRules.LastCallSeconds, .01f);
            Assert.AreEqual(6f, ReceiptRules.RaidFuseSeconds, .01f);
            Assert.AreEqual(8f, ReceiptRules.DiddyTipOffSeconds, .01f);
        }
    }
}
