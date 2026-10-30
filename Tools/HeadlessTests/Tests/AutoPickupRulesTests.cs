using System.Collections.Generic;
using NUnit.Framework;
using ProjectHollywood.Gameplay;
using UnityEngine;

namespace ProjectHollywood.Headless.Tests
{
    public sealed class AutoPickupRulesTests
    {
        [TestCase(PickupItemType.BaseballBat)] [TestCase(PickupItemType.Spatula)]
        public void AutoPickupFillsAnEmptyMeleeSlotButNeverSwapsOne(PickupItemType item)
        {
            Assert.IsTrue(AutoPickupRules.WorldItem(item, false, false, 0, true));
            Assert.IsFalse(AutoPickupRules.WorldItem(item, true, false, 1, false));
        }

        [Test]
        public void EnergyDrinksAlwaysStayManual()
        {
            Assert.IsFalse(AutoPickupRules.WorldItem(PickupItemType.EnergyDrink, false, false, 0, false));
        }

        [TestCase(PickupItemType.BaseballBat)] [TestCase(PickupItemType.Spatula)] [TestCase(PickupItemType.CookingOil)]
        public void LoadProtectionPreventsUnwantedSlowdownButCanBeDisabled(PickupItemType item)
        {
            Assert.IsFalse(AutoPickupRules.WorldItem(item, false, false, 1, true));
            Assert.IsTrue(AutoPickupRules.WorldItem(item, false, false, 1, false));
        }

        [TestCase(PickupItemType.Medkit)] [TestCase(PickupItemType.Helmet)] [TestCase(PickupItemType.BabyOil)]
        public void SuppliesThatAddNoHandLoadAreAllowed(PickupItemType item)
        {
            Assert.IsTrue(AutoPickupRules.WorldItem(item, true, true, 3, true));
        }

        [Test]
        public void RefillingOilDoesNotCountAsAnExtraItem()
        {
            Assert.IsTrue(AutoPickupRules.WorldItem(PickupItemType.CookingOil, true, true, 3, true));
        }

        [Test]
        public void GadgetRefillsAreAllowedButDifferentGadgetsDoNotReplaceTheHeldOne()
        {
            Assert.IsTrue(AutoPickupRules.GadgetItem(Gadget.AirHorn, Gadget.AirHorn, false, false, 3, true));
            Assert.IsFalse(AutoPickupRules.GadgetItem(Gadget.Subpoena, Gadget.AirHorn, false, false, 3, false));
            Assert.IsFalse(AutoPickupRules.GadgetItem(Gadget.None, Gadget.None, false, false, 0, false));
        }

        [TestCase(Gadget.FreezeRay)] [TestCase(Gadget.TimeGun)] [TestCase(Gadget.AirHorn)]
        public void NewWeaponsAndGadgetsRespectLoadProtection(Gadget item)
        {
            Assert.IsFalse(AutoPickupRules.GadgetItem(item, Gadget.None, false, false, 1, true));
            Assert.IsTrue(AutoPickupRules.GadgetItem(item, Gadget.None, false, false, 1, false));
        }

        [Test]
        public void RefillingEitherRayDoesNotIncreaseLoad()
        {
            Assert.IsTrue(AutoPickupRules.GadgetItem(Gadget.FreezeRay, Gadget.AirHorn, true, true, 3, true));
            Assert.IsTrue(AutoPickupRules.GadgetItem(Gadget.TimeGun, Gadget.AirHorn, true, true, 3, true));
        }
    }

    [NonParallelizable]
    public sealed class GameplayAssistPreferenceTests
    {
        [Test]
        public void EachAssistHasASavedIndependentSettingWithOnDefaults()
        {
            var keys = new[] { GameplayAssistPreferences.AutoPickupKey, GameplayAssistPreferences.ProtectLoadKey, GameplayAssistPreferences.AutoDoorsKey };
            var saved = new Dictionary<string, int?>();
            foreach (var key in keys) saved[key] = PlayerPrefs.HasKey(key) ? PlayerPrefs.GetInt(key) : (int?)null;
            try
            {
                foreach (var key in keys) PlayerPrefs.DeleteKey(key);
                GameplayAssistPreferences.Reload();
                Assert.IsTrue(GameplayAssistPreferences.AutoPickup && GameplayAssistPreferences.ProtectLoad && GameplayAssistPreferences.AutoDoors);
                GameplayAssistPreferences.AutoPickup = false;
                GameplayAssistPreferences.Reload();
                Assert.IsFalse(GameplayAssistPreferences.AutoPickup);
                Assert.IsTrue(GameplayAssistPreferences.ProtectLoad && GameplayAssistPreferences.AutoDoors);
                GameplayAssistPreferences.ProtectLoad = false; GameplayAssistPreferences.AutoDoors = false;
                GameplayAssistPreferences.AutoPickup = true;
                GameplayAssistPreferences.Reload();
                Assert.IsTrue(GameplayAssistPreferences.AutoPickup);
                Assert.IsFalse(GameplayAssistPreferences.ProtectLoad || GameplayAssistPreferences.AutoDoors);
            }
            finally
            {
                foreach (var entry in saved)
                    if (entry.Value.HasValue) PlayerPrefs.SetInt(entry.Key, entry.Value.Value); else PlayerPrefs.DeleteKey(entry.Key);
                PlayerPrefs.Save(); GameplayAssistPreferences.Reload();
            }
        }
    }
}
