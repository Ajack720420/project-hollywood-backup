#if UNITY_EDITOR
using System.Linq;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using UnityEngine;

namespace ProjectHollywood.Editor.Tests
{
    public sealed class DealRulesTests
    {
        [Test]
        public void TheFirstTableIsARescueWindowTheSecondSigns()
        {
            Assert.AreEqual(DealRules.SignSeconds, DealRules.ContractSeconds(0));
            Assert.AreEqual(DealRules.LastStrikeSignSeconds, DealRules.ContractSeconds(1));
            Assert.Greater(DealRules.SignSeconds, DealRules.FreeSeconds * 8, "long enough to get there and tear it up");
            Assert.Less(DealRules.LastStrikeSignSeconds, DealRules.FreeSeconds * 2, "no real second chance");
        }

        [Test]
        public void DownedGuestsCrawlAndGetBackUp()
        {
            Assert.AreEqual(DealRules.CrawlSpeed / 6f, DealRules.DownedSpeedFactor(6f), 1e-4f);
            Assert.Less(DealRules.CrawlSpeed, 1f, "a crawl, not a jog");
            Assert.Greater(DealRules.SelfRecoverSeconds, DealRules.HelpUpSeconds * 5, "a teammate is much quicker than waiting");
            Assert.Greater(DealRules.SelfRecoverSeconds, 20f, "Diddy has time to come back for them");
            Assert.LessOrEqual(DealRules.RescuedHealth, 50, "one more hit puts them back down");
        }

        [Test]
        public void CarryingCostsHimTime()
        {
            Assert.Less(DealRules.CarrySpeedFactor, 1f);
            Assert.Greater(DealRules.WriggleStep(1f, true), DealRules.WriggleStep(1f, false), "struggling frees you sooner");
            float carried = DealRules.WriggleFreeSeconds * DealRules.CarrySpeedFactor * 5.25f;
            Assert.Greater(carried, 50f, "the nearest table is reachable before they kick free");
        }

        [Test]
        public void TablesAreSpreadAndNamed()
        {
            var tables = DealRules.Tables;
            Assert.GreaterOrEqual(tables.Length, 6);
            Assert.AreEqual(tables.Length, tables.Select(t => t.label).Distinct().Count(), "every table has its own name");
            for (int i = 0; i < tables.Length; i++)
                for (int j = i + 1; j < tables.Length; j++)
                    Assert.Greater(Vector3.Distance(tables[i].position, tables[j].position), 15f, $"{tables[i].label} and {tables[j].label} are too close");
            Vector3 chair = DealRules.ChairPoint(Vector3.zero, 90f);
            Assert.AreEqual(-DealRules.ChairBack, chair.x, 1e-4f, "the chair is behind the desk, the way the guest faces");
            Assert.AreEqual("A SIGNING TABLE", DealRules.TableLabel(-1));
        }
    }
}
#endif
