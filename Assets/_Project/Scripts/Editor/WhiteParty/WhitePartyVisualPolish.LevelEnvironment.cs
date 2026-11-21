#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using ProjectHollywood.Interaction;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor.WhiteParty
{
    public static partial class WhitePartyVisualPolish
    {
        static void LevelSnowAndStreet()
        {
            var clean = new PropMesh(); var dirty = new PropMesh(); int banks = 0;
            foreach (var renderer in Replace("Ploughed snow", "Sidewalk drifts"))
                foreach (var bounds in LevelPieces(renderer))
                {
                    // Break large ploughed banks and drifts into low, asymmetric multi-lobe piles instead of smooth tall capsules.
                    bool ploughed = renderer.name == "Ploughed snow";
                    float h = Mathf.Clamp(bounds.extents.y * (ploughed ? .32f : .45f), .07f, ploughed ? .22f : .20f);
                    Vector3 baseAt = V(bounds.center.x, -0.02f, bounds.center.z);
                    if (ploughed && Mathf.Max(bounds.extents.x, bounds.extents.z) > 1.1f)
                    {
                        bool alongX = bounds.extents.x >= bounds.extents.z;
                        for (int k = -1; k <= 1; k += 2)
                        {
                            Vector3 subAt = baseAt + (alongX ? V(k * bounds.extents.x * .34f, 0, k * .12f) : V(k * .12f, 0, k * bounds.extents.z * .34f));
                            Vector3 subR = V(bounds.extents.x * (alongX ? .52f : .78f), h * (k < 0 ? 1f : .82f), bounds.extents.z * (alongX ? .78f : .52f));
                            dirty.Drift(subAt, subR, banks++);
                        }
                    }
                    else
                    {
                        Vector3 radii = V(bounds.extents.x * .86f, h, bounds.extents.z * .88f);
                        (ploughed ? dirty : clean).Drift(baseAt, radii, banks++);
                    }
                }
            Emit("LP_Snowbanks_soft_windsculpted", dirty, Original("SnowDirty"));
            Emit("LP_Sidewalk_drifts_soft", clean, Original("Snow"));
            var plastic = new PropMesh(); var creases = new PropMesh(); var bagSnow = new PropMesh(); int bags = 0;
            foreach (var renderer in Replace("Trash bags")) foreach (var b in LevelPieces(renderer))
            {
                Vector3 c = b.center, e = b.extents;
                plastic.Drift(c, e, bags++ * 19, 9, 18);
                if (bags % 3 != 0) bagSnow.Drift(c + V(.03f, e.y * .88f, .02f), V(e.x * .61f, .018f, e.z * .59f), bags, 6, 14);
                plastic.Lathe(c + Vector3.up * e.y * .83f, new[] { P(.07f, 0), P(.035f, .075f), P(.025f, .11f), P(.07f, .15f), P(.055f, .18f) }, 9);
                for (int fold = 0; fold < 7; fold++)
                {
                    float a = fold * Mathf.PI * 2 / 7;
                    Vector3 side = V(Mathf.Cos(a) * e.x, 0, Mathf.Sin(a) * e.z);
                    creases.Tube(new[] { c + side * .75f + Vector3.down * e.y * .35f, c + side + Vector3.up * e.y * .12f,
                        c + side * .42f + Vector3.up * e.y * .8f, c + Vector3.up * e.y }, new[] { .004f, .006f, .004f, .002f }, 4);
                }
            }
            Emit("LP_Tied_refuse_bags", plastic, Mat("RefusePlastic", new Color(.025f, .032f, .04f), .57f));
            Emit("LP_Refuse_gathered_seams", creases, Mat("RefuseSeam", new Color(.055f, .065f, .072f), .6f));
            Emit("LP_Refuse_fitted_snow_dusting", bagSnow, Original("Snow"));

            var sled = new PropMesh(); var runners = new PropMesh(); var ropes = new PropMesh();
            Replace("Sleds");
            foreach (var item in new[] { (p: V(21, 1.5f, -60), q: Quaternion.Euler(-18, 30, 0)), (p: V(26.5f, 1.1f, -66), q: Quaternion.Euler(12, 110, 0)) })
            {
                Vector3 At(float x, float y, float z) => item.p + item.q * V(x, y, z);
                for (int i = 0; i < 5; i++) sled.SoftBox(At((i - 2) * .087f, 0, 0), V(.076f, .045f, 1.04f), .015f, item.q);
                foreach (int side in new[] { -1, 1 })
                {
                    runners.Tube(new[] { At(side * .22f, -.12f, -.48f), At(side * .22f, -.13f, .35f), At(side * .22f, -.06f, .58f), At(side * .22f, .11f, .64f) }, new[] { .018f, .018f, .018f, .018f }, 8);
                    foreach (float z in new[] { -.3f, .3f }) runners.Rod(At(side * .22f, -.12f, z), At(side * .18f, 0, z), .014f);
                }
                sled.SoftBox(At(0, .08f, .51f), V(.58f, .045f, .075f), .018f, item.q);
                ropes.Tube(new[] { At(-.23f, .08f, .53f), At(-.24f, -.04f, .9f), At(0, -.11f, 1.12f), At(.24f, -.04f, .9f), At(.23f, .08f, .53f) }, new[] { .008f, .008f, .008f, .008f, .008f }, 5);
            }
            Emit("LP_Sleds_individual_timber_slats", sled, Mat("SledTimber", new Color(.63f, .24f, .12f), .3f, 0, null, Original("Teak")));
            Emit("LP_Sleds_curved_runners", runners, Original("Steel")); Emit("LP_Sleds_pull_ropes", ropes, Original("Cream"));
            report.Add($"Street/ground: {banks} faceted snow mounds replaced by smooth wind-shaped banks; {bags} tied refuse bags with gathered seams; detailed slatted sleds and curved runners.");
        }

        static void LevelGardenStructures()
        {
            var steel = new PropMesh(); var blue = new PropMesh(); var green = new PropMesh(); var timber = new PropMesh(); var snow = new PropMesh(); var dark = new PropMesh();
            int shedIndex = 0;
            var sheds = Object.FindObjectsByType<HidingSpotInteractable>(FindObjectsSortMode.None)
                .Where(s => s.name.Replace('_', ' ').EndsWith(" garden shed", StringComparison.OrdinalIgnoreCase)).OrderBy(s => s.name);
            foreach (var spot in sheds)
            {
                var t = spot.transform;
                foreach (var r in t.GetComponentsInChildren<MeshRenderer>(true)) r.enabled = false;
                var paint = shedIndex++ % 2 == 0 ? blue : green;
                LevelBox(paint, t, V(0, 1, 0), V(1.79f, 1.96f, 1.29f), .025f);
                foreach (int side in new[] { -1, 1 })
                {
                    for (float z = -.57f; z < .62f; z += .085f) LevelBox(paint, t, V(side * .91f, 1, z), V(.035f, 1.91f, .032f), .006f);
                    LevelBox(steel, t, V(side * .87f, 1, .66f), V(.055f, 2, .055f), .009f);
                    LevelBox(paint, t, V(side * .43f, .99f, .668f), V(.82f, 1.9f, .04f), .012f);
                    for (float x = -.78f; x < .8f; x += .08f) LevelBox(paint, t, V(x, 1, .7f), V(.027f, 1.83f, .027f), .005f);
                    LevelBox(dark, t, V(side * .05f, 1.13f, .722f), V(.045f, .18f, .018f), .008f);
                    steel.Rod(LevelAt(t, side * .05f, 1.08f, .745f), LevelAt(t, side * .05f, 1.18f, .745f), .011f);
                    for (int hinge = 0; hinge < 2; hinge++) LevelBox(steel, t, V(side * .84f, .38f + hinge * 1.15f, .715f), V(.13f, .06f, .025f), .008f);
                    var q = t.rotation * Quaternion.Euler(0, 0, -side * 19);
                    paint.SoftBox(LevelAt(t, side * .48f, 2.08f, 0), V(1.04f, .055f, 1.5f), .016f, q);
                    snow.SoftBox(LevelAt(t, side * .48f, 2.13f, 0), V(1, .045f, 1.45f), .02f, q);
                }
                foreach (float z in new[] { -.656f, .706f })
                    paint.Triangle(LevelAt(t, -.9f, 1.98f, z), LevelAt(t, .9f, 1.98f, z), LevelAt(t, 0, 2.25f, z), true);
                LevelBox(steel, t, V(0, 2.25f, 0), V(.07f, .07f, 1.5f), .02f);
            }
            if (shedIndex != 6) throw new InvalidOperationException("Expected six garden sheds, found " + shedIndex);
            // Replace saucer-on-a-pole patio tables with open cast-iron bistro tops and swept tripod legs.
            var tables = new PropMesh(); var tableSnow = new PropMesh();
            foreach (var r in Replace("Patio table"))
            {
                Vector3 foot = V(r.bounds.center.x, r.bounds.min.y, r.bounds.center.z);
                tables.Ring(foot + Vector3.up * .75f, Vector3.up, .52f, .025f, 28, 7);
                tables.Ring(foot + Vector3.up * .75f, Vector3.up, .26f, .015f, 24, 5);
                for (int spoke = 0; spoke < 14; spoke++)
                {
                    float a = spoke * Mathf.PI / 7; Vector3 d = V(Mathf.Cos(a), 0, Mathf.Sin(a));
                    tables.Rod(foot + d * .1f + Vector3.up * .75f, foot + d * .52f + Vector3.up * .75f, .012f);
                }
                tables.Lathe(foot + Vector3.up * .12f, new[] { P(.065f, 0), P(.045f, .18f), P(.035f, .52f), P(.09f, .6f) }, 12);
                for (int leg = 0; leg < 3; leg++)
                {
                    float a = leg * Mathf.PI * 2 / 3; Vector3 d = V(Mathf.Cos(a), 0, Mathf.Sin(a));
                    tables.Tube(new[] { foot + d * .38f + Vector3.up * .04f, foot + d * .29f + Vector3.up * .08f, foot + d * .08f + Vector3.up * .3f, foot + Vector3.up * .55f }, new[] { .024f, .027f, .03f, .028f }, 8);
                }
                tableSnow.Drift(foot + V(-.12f, .777f, .07f), V(.36f, .018f, .29f), 103, 6, 18);
            }
            Replace("Patio table snow");
            Emit("LP_Garden_sheds_blue_corrugated", blue, Mat("GardenShedBlue", new Color(.18f, .27f, .31f), .34f, .35f));
            Emit("LP_Garden_sheds_green_corrugated", green, Mat("GardenShedGreen", new Color(.2f, .27f, .18f), .3f, .35f));
            Emit("LP_Garden_shed_hardware", steel, Original("Steel")); Emit("LP_Garden_shed_recesses", dark, Original("Black"));
            Emit("LP_Garden_shed_snow", snow, Original("Snow")); Emit("LP_Garden_bistro_ironwork", tables, Original("Iron")); Emit("LP_Garden_bistro_snow", tableSnow, Original("Snow"));

            // Pool pavilion: panelled pier, layered fascia and timber soffit, with a pleated changing curtain.
            var stone = new PropMesh(); var soffit = new PropMesh(); var cloth = new PropMesh(); var stripe = new PropMesh(); var rail = new PropMesh();
            foreach (var p in new[] { V(22.5f, 1.64f, 46.2f), V(29.87f, 1.64f, 46.2f) })
            {
                stone.SoftBox(p, V(.49f, 2.98f, .49f), .025f);
                foreach (float y in new[] { .3f, 3.03f }) stone.SoftBox(V(p.x, y, p.z), V(.65f, .22f, .65f), .025f);
            }
            stone.SoftBox(V(26.15f, 3.2f, 45.57f), V(8.23f, .18f, .2f), .025f);
            stone.SoftBox(V(26.15f, 3.41f, 45.56f), V(8.34f, .13f, .3f), .025f);
            for (float x = 22.4f; x < 30.1f; x += .22f) soffit.SoftBox(V(x, 3.18f, 48.6f), V(.2f, .04f, 5.8f), .006f);
            Replace("Changing cabana");
            Vector3 cab = V(28.6f, .14f, 50.2f);
            foreach (float x in new[] { -.71f, .71f }) foreach (float z in new[] { -.61f, .61f }) rail.Rod(cab + V(x, 0, z), cab + V(x, 2.35f, z), .024f, .024f, 10);
            foreach (int side in new[] { -1, 1 })
            {
                for (int fold = 0; fold < 23; fold++)
                {
                    float x = -.67f + fold * .06f, d = .018f * Mathf.Sin(fold * 2.2f);
                    (fold % 4 < 2 ? cloth : stripe).SoftBox(cab + V(x, 1.19f, side * (.61f + d)), V(.065f, 2.24f, .035f), .014f);
                }
                for (int fold = 0; fold < 20; fold++)
                {
                    float z = -.57f + fold * .06f, d = .018f * Mathf.Sin(fold * 2.2f);
                    (fold % 4 < 2 ? cloth : stripe).SoftBox(cab + V(side * (.71f + d), 1.19f, z), V(.035f, 2.24f, .065f), .014f);
                }
                rail.Rod(cab + V(-.72f, 2.36f, side * .62f), cab + V(.72f, 2.36f, side * .62f), .023f);
            }
            Emit("LP_Pool_pavilion_dressed_stone", stone, Original("LimestoneTrim")); Emit("LP_Pool_pavilion_soffit", soffit, Original("Teak"));
            Emit("LP_Changing_cabana_cream_pleats", cloth, Mat("CabanaCream", new Color(.82f, .79f, .67f), .18f));
            Emit("LP_Changing_cabana_blue_pleats", stripe, Mat("CabanaNavy", new Color(.12f, .22f, .28f), .18f)); Emit("LP_Changing_cabana_frame", rail, Original("Chrome"));

            var barWood = new PropMesh(); var top = new PropMesh(); var brass = new PropMesh(); var bottles = new PropMesh(); var labels = new PropMesh();
            Replace("Outdoor bar", "Bar top snow");
            barWood.SoftBox(V(49.05f, .695f, 44), V(5.1f, 1.11f, 1), .028f);
            for (int panel = 0; panel < 6; panel++)
            {
                float x = 46.95f + panel * .84f;
                barWood.SoftBox(V(x, .7f, 43.47f), V(.72f, .84f, .065f), .018f);
                brass.SoftBox(V(x, .7f, 43.43f), V(.56f, .62f, .016f), .014f);
                barWood.SoftBox(V(x, .7f, 43.415f), V(.51f, .57f, .022f), .013f);
            }
            top.SoftBox(V(49.05f, 1.29f, 44), V(5.35f, .13f, 1.2f), .04f);
            brass.Rod(V(46.65f, .25f, 43.24f), V(51.45f, .25f, 43.24f), .025f, .025f, 12);
            for (float x = 46.8f; x < 51.5f; x += 1.2f) brass.Rod(V(x, .25f, 43.25f), V(x, .25f, 43.5f), .018f);
            // Back bar is open shelving, not the original solid block with cylinders laid over it.
            foreach (float z in new[] { 43.6f, 48.4f }) barWood.SoftBox(V(51.5f, 1.37f, z), V(.3f, 2.46f, .12f), .018f);
            foreach (float y in new[] { .85f, 1.45f, 2.15f }) barWood.SoftBox(V(51.28f, y, 46), V(.56f, .065f, 4.85f), .018f);
            foreach (var old in sources.Where(r => r.name == "Bottle" && r.transform.IsChildOf(GameObject.Find("07 Diddy's townhouse").transform))) old.enabled = false;
            for (int shelf = 0; shelf < 3; shelf++) for (int bottle = 0; bottle < 11; bottle++)
            {
                Vector3 foot = V(51.2f, .89f + shelf * .62f, 43.85f + bottle * .4f);
                bottles.Lathe(foot, new[] { P(.06f, 0), P(.063f, .19f), P(.055f, .22f), P(.023f, .26f), P(.023f, .34f), P(.027f, .35f) }, 10);
                labels.SoftBox(foot + V(-.061f, .115f, 0), V(.008f, .085f, .07f), .004f);
            }
            Emit("LP_Garden_bar_panelled_oak", barWood, Mat("GardenBarOak", new Color(.24f, .14f, .07f), .3f, 0, null, Original("Teak")));
            Emit("LP_Garden_bar_stone_top", top, Original("HonedLimestone")); Emit("LP_Garden_bar_brass", brass, Original("Brass"));
            Emit("LP_Garden_bar_shaped_bottles", bottles, Mat("BarBottleGreen", new Color(.06f, .16f, .12f), .82f)); Emit("LP_Garden_bar_labels", labels, Original("Cream"));
            foreach (var light in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (light.name == "Garden bar light source") { light.transform.position = V(49, 2.4f, 43.25f); light.intensity = 2.6f; }
            LevelTopiary();
            report.Add($"Gardens: {shedIndex} corrugated sheds with fitted doors/hardware, cast bistro tables, dressed pool pavilion, pleated striped changing cabana, panelled bar, footrail, open shelving and shaped labelled bottles.");
        }

        static void LevelTopiary()
        {
            var leaves = new PropMesh(); var tips = new PropMesh(); var snow = new PropMesh(); int count = 0;
            foreach (var renderer in Replace("Topiary")) foreach (var b in LevelPieces(renderer))
            {
                // Dense inner growth keeps the shrub opaque between the separately modelled outer leaves.
                leaves.Ellipsoid(b.center, b.extents * .9f, 9, 18);
                for (int leaf = 0; leaf < 300; leaf++)
                {
                    float y = 1 - 2 * (leaf + .5f) / 300, radius = Mathf.Sqrt(1 - y * y), a = leaf * 2.39996f + count;
                    Vector3 n = V(Mathf.Cos(a) * radius, y, Mathf.Sin(a) * radius);
                    Vector3 p = b.center + Vector3.Scale(n, b.extents) * R(.87f, 1.01f);
                    (leaf % 5 == 0 ? tips : leaves).Ellipsoid(p, V(.055f, .026f, .032f), 3, 6, Quaternion.LookRotation(n));
                }
                snow.Drift(b.center + Vector3.up * b.extents.y * .78f, V(b.extents.x * .77f, .12f, b.extents.z * .77f), count++, 7, 20);
            }
            Replace("Topiary snow");
            Emit("LP_Topiary_individual_boxwood_leaves", leaves, Mat("TopiaryLeafDeep", new Color(.065f, .16f, .085f), .2f));
            Emit("LP_Topiary_leaf_tips", tips, Mat("TopiaryLeafTips", new Color(.14f, .25f, .12f), .22f)); Emit("LP_Topiary_limited_snow", snow, Original("Snow"));
        }
    }
}
#endif
