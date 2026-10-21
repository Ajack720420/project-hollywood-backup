#if UNITY_EDITOR
using System.Linq;
using ProjectHollywood.Gameplay;
using UnityEngine;
using static ProjectHollywood.Editor.ModelKit;

namespace ProjectHollywood.Editor
{
    // Modelled pickup visuals (bat, medkit, baby oil and the four shop items). They replace the primitive
    // stand-ins under a pickup's VisualRoot; the shop glow ring and light are kept. Pickups stay oversized
    // (as before) so they read at a distance while spinning.
    public static class PickupModels
    {
        public const string ModelName = "Model";

        public static void Build(PickupItemType type, Transform visualRoot)
        {
            for (int i = visualRoot.childCount - 1; i >= 0; i--)
            {
                var c = visualRoot.GetChild(i);
                if (c.name == "ShopItemGlowRing" || c.name == "ShopItemGlowLight") continue;
                Object.DestroyImmediate(c.gameObject);
            }
            var model = new GameObject(ModelName).transform;
            model.SetParent(visualRoot, false);
            switch (type)
            {
                case PickupItemType.BaseballBat: Bat(model); break;
                case PickupItemType.Medkit: Medkit(model); break;
                case PickupItemType.BabyOil: BabyOil(model); break;
                case PickupItemType.Spatula: Spatula(model); break;
                case PickupItemType.CookingOil: CookingOil(model); break;
                case PickupItemType.EnergyDrink: EnergyDrink(model); break;
                case PickupItemType.Helmet: Helmet(model); break;
            }
            foreach (var t in model.GetComponentsInChildren<Transform>(true)) t.gameObject.isStatic = false;
        }

        static Material Urp(string name, Color c, float s) => ProjectSetup.GetOrCreateUrpMaterial(name, c, s);

        static void Bat(Transform m)
        {
            var wood = Mat("Pickup bat ash", new Color(.93f, .78f, .55f), .42f, 0, LibraryTexture("Wood_StainedOak_V0"), new Vector2(1, 3));
            var tape = Mat("Pickup bat grip tape", new Color(.05f, .05f, .055f), .25f);
            var t = new GameObject("Bat").transform; t.SetParent(m, false); t.localRotation = Quaternion.Euler(0, 0, 35);
            Part(t, "Bat body", Lathe("Pickup_Bat", new[] {
                new Vector2(0, -.55f), new Vector2(.036f, -.55f), new Vector2(.044f, -.535f), new Vector2(.04f, -.515f), new Vector2(.019f, -.5f),
                new Vector2(.018f, -.38f), new Vector2(.02f, -.18f), new Vector2(.027f, -.02f), new Vector2(.037f, .14f), new Vector2(.044f, .3f),
                new Vector2(.046f, .46f), new Vector2(.043f, .52f), new Vector2(.03f, .548f), new Vector2(0, .555f) }, 28), wood, Vector3.zero);
            Part(t, "Grip tape", Lathe("Pickup_BatGrip", new[] { new Vector2(.0205f, -.49f), new Vector2(.0215f, -.47f), new Vector2(.0215f, -.25f), new Vector2(.0205f, -.23f) }, 24), tape, Vector3.zero);
        }

        static void Medkit(Transform m)
        {
            var red = Urp("M_MedkitPack", new Color(.88f, .18f, .22f), .5f);
            var white = Mat("Pickup medkit cross", new Color(.95f, .94f, .9f), .45f);
            var trim = Mat("Pickup dark plastic", new Color(.08f, .08f, .09f), .35f);
            Part(m, "Case", RoundedBox("Pickup_MedkitCase", new Vector3(.46f, .32f, .17f), .035f), red, Vector3.zero);
            Part(m, "Lid seam", RoundedBox("Pickup_MedkitSeam", new Vector3(.468f, .014f, .178f), .007f), trim, new Vector3(0, .03f, 0));
            foreach (int side in new[] { -1, 1 })
            {
                Part(m, "Cross upright", RoundedBox("Pickup_MedkitCrossV", new Vector3(.07f, .2f, .01f), .004f), white, new Vector3(0, -.01f, side * .086f));
                Part(m, "Cross bar", RoundedBox("Pickup_MedkitCrossH", new Vector3(.2f, .07f, .01f), .004f), white, new Vector3(0, -.01f, side * .086f));
                Part(m, "Latch", RoundedBox("Pickup_MedkitLatch", new Vector3(.045f, .055f, .02f), .006f), trim, new Vector3(side * .15f, .03f, .092f));
                Part(m, "Handle mount", RoundedBox("Pickup_MedkitMount", new Vector3(.03f, .03f, .05f), .008f), trim, new Vector3(side * .075f, .17f, 0));
            }
            Part(m, "Carry handle", Arc("Pickup_MedkitHandle", .075f, .012f, 0, 180, 18, 10), trim, new Vector3(0, .17f, 0));
        }

        static void BabyOil(Transform m)
        {
            var body = Urp("M_BabyOilBottle", new Color(.95f, .86f, .26f), .8f);
            var cap = Mat("Pickup oil cap teal", new Color(.12f, .55f, .55f), .55f);
            var label = Mat("Pickup label cream", new Color(.94f, .9f, .8f), .3f);
            Part(m, "Bottle", Lathe("Pickup_BabyOilBottle", new[] {
                new Vector2(0, -.21f), new Vector2(.075f, -.21f), new Vector2(.084f, -.195f), new Vector2(.086f, -.16f), new Vector2(.086f, .05f),
                new Vector2(.08f, .1f), new Vector2(.055f, .15f), new Vector2(.032f, .17f), new Vector2(.03f, .19f), new Vector2(0, .19f) }, 32), body, Vector3.zero);
            Part(m, "Label", Lathe("Pickup_BabyOilLabel", new[] { new Vector2(.0875f, -.13f), new Vector2(.0875f, .03f) }, 32), label, Vector3.zero);
            Part(m, "Flip cap", Lathe("Pickup_BabyOilCap", new[] {
                new Vector2(0, .185f), new Vector2(.042f, .185f), new Vector2(.042f, .245f), new Vector2(.036f, .258f), new Vector2(.012f, .262f), new Vector2(.012f, .28f), new Vector2(0, .28f) }, 28), cap, Vector3.zero);
        }

        static void Spatula(Transform m)
        {
            var steel = Urp("M_SpatulaSteel", new Color(.78f, .8f, .82f), .8f);
            var handle = Urp("M_SpatulaHandle", new Color(.16f, .1f, .07f), .35f);
            var dark = Mat("Pickup dark plastic", new Color(.08f, .08f, .09f), .35f);
            var t = new GameObject("Spatula").transform; t.SetParent(m, false); t.localRotation = Quaternion.Euler(0, 0, 35); t.localScale = Vector3.one * 1.55f;
            Part(t, "Handle", RoundedBox("Pickup_SpatulaHandle", new Vector3(.036f, .2f, .024f), .011f), handle, new Vector3(0, -.19f, 0));
            foreach (float y in new[] { -.24f, -.15f })
                foreach (int side in new[] { -1, 1 })
                    Part(t, "Rivet", Lathe("Pickup_Rivet", new[] { new Vector2(0, 0), new Vector2(.006f, 0), new Vector2(.0055f, .002f), new Vector2(.003f, .0035f), new Vector2(0, .004f) }, 12), steel,
                        new Vector3(0, y, side * .012f), new Vector3(side * 90, 0, 0));
            Part(t, "Ferrule", RoundedBox("Pickup_SpatulaFerrule", new Vector3(.03f, .03f, .026f), .006f), steel, new Vector3(0, -.075f, 0));
            Part(t, "Shank", RoundedBox("Pickup_SpatulaShank", new Vector3(.014f, .12f, .005f), .002f), steel, new Vector3(0, .0f, .006f), new Vector3(-12, 0, 0));
            Part(t, "Blade", RoundedBox("Pickup_SpatulaBlade", new Vector3(.125f, .14f, .004f), .0018f), steel, new Vector3(0, .125f, .02f));
            foreach (float x in new[] { -.032f, 0, .032f })
                Part(t, "Blade slot", RoundedBox("Pickup_SpatulaSlot", new Vector3(.011f, .075f, .0046f), .0019f), dark, new Vector3(x, .135f, .02f));
        }

        static void CookingOil(Transform m)
        {
            var oil = ProjectSetup.GetOrCreateGlowMaterial("M_CookingOilBottle", new Color(.95f, .66f, .1f), .9f, .35f);
            var cap = Urp("M_CookingOilCap", new Color(.1f, .42f, .18f), .5f);
            var label = Urp("M_CookingOilLabel", new Color(.92f, .9f, .82f), .3f);
            Part(m, "Bottle", Lathe("Pickup_CookingOilBottle", new[] {
                new Vector2(0, -.2f), new Vector2(.085f, -.2f), new Vector2(.094f, -.188f), new Vector2(.096f, -.15f), new Vector2(.096f, -.03f),
                new Vector2(.084f, 0), new Vector2(.078f, .03f), new Vector2(.086f, .065f), new Vector2(.09f, .1f), new Vector2(.082f, .13f),
                new Vector2(.05f, .17f), new Vector2(.03f, .185f), new Vector2(.03f, .2f), new Vector2(0, .2f) }, 32), oil, Vector3.zero);
            Part(m, "Label", Lathe("Pickup_CookingOilLabel", new[] { new Vector2(.0975f, -.15f), new Vector2(.0975f, -.04f) }, 32), label, Vector3.zero);
            Part(m, "Cap", Lathe("Pickup_CookingOilCap", new[] {
                new Vector2(0, .196f), new Vector2(.038f, .196f), new Vector2(.038f, .238f), new Vector2(.034f, .245f), new Vector2(0, .245f) }, 24), cap, Vector3.zero);
        }

        static void EnergyDrink(Transform m)
        {
            var can = ProjectSetup.GetOrCreateGlowMaterial("M_EnergyDrinkCan", new Color(.4f, .95f, .15f), .7f, .6f);
            var band = Urp("M_EnergyDrinkBand", new Color(.05f, .05f, .06f), .6f);
            var lid = Urp("M_EnergyDrinkLid", new Color(.75f, .77f, .8f), .85f);
            Part(m, "Can body", Lathe("Pickup_EnergyCanBody", new[] {
                new Vector2(0, -.13f), new Vector2(.05f, -.138f), new Vector2(.064f, -.15f), new Vector2(.072f, -.146f), new Vector2(.075f, -.13f),
                new Vector2(.075f, .11f), new Vector2(.072f, .126f) }, 32), can, Vector3.zero);
            Part(m, "Band", Lathe("Pickup_EnergyCanBand", new[] { new Vector2(.0758f, -.03f), new Vector2(.0758f, .04f) }, 32), band, Vector3.zero);
            Part(m, "Neck and lid", Lathe("Pickup_EnergyCanTop", new[] {
                new Vector2(.072f, .126f), new Vector2(.062f, .142f), new Vector2(.064f, .15f), new Vector2(.06f, .153f), new Vector2(.056f, .147f), new Vector2(0, .146f) }, 32), lid, Vector3.zero);
            Part(m, "Pull tab", RoundedBox("Pickup_EnergyCanTab", new Vector3(.022f, .003f, .036f), .0014f), lid, new Vector3(0, .149f, .01f));
        }

        static void Helmet(Transform m)
        {
            var shell = Urp("M_HockeyHelmetShell", new Color(.62f, .07f, .08f), .65f);
            var cage = Urp("M_HockeyHelmetCage", new Color(.85f, .85f, .82f), .75f);
            var pad = Mat("Pickup dark plastic", new Color(.08f, .08f, .09f), .35f);
            var dome = Lathe("Pickup_HelmetShell", new[] {
                new Vector2(.118f, -.075f), new Vector2(.122f, -.06f), new Vector2(.125f, 0), new Vector2(.118f, .045f), new Vector2(.1f, .085f),
                new Vector2(.07f, .113f), new Vector2(.035f, .127f), new Vector2(0, .13f) }, 36);
            Part(m, "Shell", dome, shell, new Vector3(0, .04f, -.02f), null, new Vector3(1.38f, 1, 1.55f));
            Part(m, "Rim liner", Lathe("Pickup_HelmetRim", new[] { new Vector2(.112f, -.08f), new Vector2(.119f, -.074f), new Vector2(.119f, -.066f) }, 36), pad, new Vector3(0, .04f, -.02f), null, new Vector3(1.38f, 1, 1.55f));
            foreach (float x in new[] { -.045f, 0, .045f })
                Part(m, "Vent", RoundedBox("Pickup_HelmetVent", new Vector3(.016f, .01f, .09f), .004f), pad, new Vector3(x, .17f, -.03f));
            foreach (int side in new[] { -1, 1 })
            {
                Part(m, "Ear guard", RoundedBox("Pickup_HelmetEar", new Vector3(.02f, .09f, .08f), .009f), shell, new Vector3(side * .168f, -.03f, .05f));
                Part(m, "Cage hinge", RoundedBox("Pickup_HelmetHinge", new Vector3(.018f, .026f, .026f), .006f), pad, new Vector3(side * .165f, -.07f, .1f));
            }
            // Face cage: curved horizontal wires and vertical struts in front of the face opening.
            for (int i = 0; i < 4; i++)
                Part(m, "Cage wire", Arc("Pickup_HelmetCageWire", .17f, .0055f, 35, 145, 18, 8), cage, new Vector3(0, -.075f - i * .055f, -.035f), new Vector3(90, 0, 0));
            foreach (float a in new[] { -18f, 0f, 18f })
                Part(m, "Cage strut", Rod("Pickup_HelmetCageStrut", .006f, .2f), cage,
                    new Vector3(Mathf.Sin(a * Mathf.Deg2Rad) * .17f, -.155f, -.035f + Mathf.Cos(a * Mathf.Deg2Rad) * .17f));
            Part(m, "Chin cup", RoundedBox("Pickup_HelmetChin", new Vector3(.08f, .035f, .05f), .014f), pad, new Vector3(0, -.255f, .12f));
        }

        // Rebuild every pickup in the open scene. Returns how many were modelled.
        public static int RebuildScenePickups()
        {
            int n = 0;
            foreach (var p in Object.FindObjectsByType<WorldItemPickup>(FindObjectsInactive.Include))
            {
                if (!p.visualRoot) continue;
                Build(p.itemType, p.visualRoot);
                n++;
            }
            return n;
        }
    }
}
#endif
