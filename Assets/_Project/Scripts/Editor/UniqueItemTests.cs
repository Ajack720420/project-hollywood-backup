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
        public void GreaseImmunityOutlastsASprayOrBurst()
        {
            // A wide spray lands three rays at once and a switch burst a few in a row: one bottle must cover them.
            Assert.Greater(UniqueItemRules.GreaseImmunitySeconds, YNArsenalRules.SwitchBurstInterval * YNArsenalRules.MaxQueuedShots);
            Assert.GreaterOrEqual(UniqueItemRules.MaxGrease, 1);
        }
    }
}
#endif
