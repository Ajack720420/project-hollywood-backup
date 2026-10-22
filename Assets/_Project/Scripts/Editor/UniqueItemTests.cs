#if UNITY_EDITOR
using NUnit.Framework;
using ProjectHollywood.Gameplay;

namespace ProjectHollywood.Editor.Tests
{
    public sealed class UniqueItemTests
    {
        [Test]
        public void ShopItemsAreTheOnlyUniqueTypes()
        {
            foreach (var type in new[] { PickupItemType.Spatula, PickupItemType.CookingOil, PickupItemType.EnergyDrink, PickupItemType.Helmet })
                Assert.IsTrue(UniqueItemRules.IsUnique(type), type.ToString());
            foreach (var type in new[] { PickupItemType.BabyOil, PickupItemType.BaseballBat, PickupItemType.Medkit })
                Assert.IsFalse(UniqueItemRules.IsUnique(type), type.ToString());
        }

        [Test]
        public void EnergyDrinkOnlySpeedsUpWhileActive()
        {
            Assert.AreEqual(1f, UniqueItemRules.SpeedFactor(0f));
            Assert.AreEqual(UniqueItemRules.SugarRushSpeed, UniqueItemRules.SpeedFactor(.1f));
            Assert.Greater(UniqueItemRules.SugarRushSpeed, 1f);
        }

        [Test]
        public void SpatulaTradesStunLengthForSpeedAndUses()
        {
            // Against the default bat (2 hits x 8 s, 0.9 s cooldown): more hits, shorter stuns, faster swings.
            Assert.Greater(UniqueItemRules.SpatulaHits, 2);
            Assert.Less(UniqueItemRules.SpatulaStunSeconds * UniqueItemRules.SpatulaHits, 2 * 8f);
            Assert.Less(UniqueItemRules.SpatulaCooldown, .9f);
            Assert.Greater(UniqueItemRules.SpatulaKnockback, 1f);
        }

        [Test]
        public void FryerOilSlipIsABriefWindow()
        {
            // A slip is a head start, not a bat: short, but long enough to break line of sight. Walking into it counts.
            var cfg = UnityEngine.ScriptableObject.CreateInstance<ProjectHollywood.Config.GameConfig>();
            Assert.Less(UniqueItemRules.OilSlipSeconds, cfg.baseballBatStunDuration);
            Assert.GreaterOrEqual(UniqueItemRules.OilSlipSeconds, 1.5f);
            Assert.Greater(UniqueItemRules.OilSlickSeconds, UniqueItemRules.OilSpillCooldown * 4, "a slick lasts long enough to be run through");
            Assert.Less(UniqueItemRules.OilSlipSpeed, cfg.hunterWalkSpeed, "walking or running into it slips him");
            Assert.Greater(UniqueItemRules.OilSlickRadius, 1f, "wide enough that he can't just step round it mid-chase");
            UnityEngine.Object.DestroyImmediate(cfg);
            Assert.GreaterOrEqual(UniqueItemRules.MaxGrease, 1);
        }
    }
}
#endif
