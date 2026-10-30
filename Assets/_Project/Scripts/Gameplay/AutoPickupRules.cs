namespace ProjectHollywood.Gameplay
{
    public static class AutoPickupRules
    {
        public const float Reach = 1.25f, HeightReach = .9f, CheckSeconds = .15f;

        public static bool WorldItem(PickupItemType item, bool hasMelee, bool hasOil, int itemsInHand, bool protectLoad)
        {
            if (item == PickupItemType.EnergyDrink) return false;
            bool melee = item == PickupItemType.BaseballBat || item == PickupItemType.Spatula;
            if (melee && hasMelee) return false;
            bool addsLoad = melee || item == PickupItemType.CookingOil && !hasOil;
            return LoadAllowed(itemsInHand, addsLoad, protectLoad);
        }

        public static bool GadgetItem(Gadget item, Gadget held, bool hasFreeze, bool hasTime, int itemsInHand, bool protectLoad)
        {
            if (item == Gadget.None) return false;
            bool arsenal = GadgetRules.IsArsenal(item);
            if (!arsenal && held != Gadget.None && held != item) return false;
            bool addsLoad = item == Gadget.FreezeRay ? !hasFreeze : item == Gadget.TimeGun ? !hasTime : held == Gadget.None;
            return LoadAllowed(itemsInHand, addsLoad, protectLoad);
        }

        private static bool LoadAllowed(int items, bool addsLoad, bool protectLoad) => !protectLoad || !addsLoad ||
            UniqueItemRules.LoadSpeedFactor(items + 1) >= UniqueItemRules.LoadSpeedFactor(items);
    }
}
