#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;
using L = ProjectHollywood.Gameplay.WhitePartyLayout;

namespace ProjectHollywood.Editor.WhiteParty
{
    public static partial class WhitePartyVisualPolish
    {
        static void FinishDiningAndService()
        {
            FinishDining(); FinishSalonBar(); FinishKitchen(); FinishArrivalDesk(); FinishCrates();
        }

        static void FinishDining()
        {
            Replace("Dining table", "Tiered cake"); float g = L.TownhouseGround;
            var wood = new PropMesh(); var linen = new PropMesh(); var china = new PropMesh(); var gold = new PropMesh();
            var glass = new PropMesh(); var wax = new PropMesh(); var flame = new PropMesh(); var cake = new PropMesh();
            wood.SoftBox(V(43.4f, g + .735f, 22.4f), V(6.8f, .115f, 1.6f), .04f);
            foreach (float x in new[] { 41.05f, 45.75f })
            {
                wood.SoftBox(V(x, g + .075f, 22.4f), V(.82f, .12f, 1.2f), .04f);
                wood.Lathe(V(x, g + .11f, 22.4f), new[] { P(.24f, 0), P(.24f, .08f), P(.14f, .17f), P(.12f, .4f), P(.23f, .56f) }, 20);
            }
            // A short runner leaves the polished edge and trestles visible, with folded ends.
            linen.SoftBox(V(43.4f, g + .802f, 22.4f), V(6.86f, .025f, .72f), .012f);
            foreach (int side in new[] { -1, 1 }) for (int fold = 0; fold < 12; fold++)
                linen.SoftBox(V(43.4f + side * 3.435f, g + .6f, 22.08f + fold * .058f), V(.045f, .4f, .059f), .016f);
            foreach (float x in new[] { 40.6f, 41.65f, 42.65f, 44.15f, 45.2f, 46.2f }) foreach (int side in new[] { -1, 1 })
            {
                Vector3 at = V(x, g + .805f, 22.4f + side * .53f);
                china.Lathe(at, new[] { P(0, 0), P(.14f, 0), P(.19f, .025f), P(.19f, .033f), P(.145f, .019f), P(0, .019f) }, 24);
                gold.Ring(at + Vector3.up * .03f, Vector3.up, .178f, .0035f, 24, 5);
                linen.SoftBox(at + V(0, .045f, 0), V(.15f, .025f, .1f), .008f, Quaternion.Euler(0, 12 * side, 0));
                foreach (int s in new[] { -1, 1 }) gold.SoftBox(at + V(s * .25f, .012f, 0), V(.016f, .012f, .25f), .006f);
                for (int tine = 0; tine < 3; tine++) gold.Rod(at + V(-.257f + tine * .007f, .013f, .08f), at + V(-.257f + tine * .007f, .013f, .14f), .002f, .002f, 5);
                Vector3 cup = at + V(.22f, 0, -side * .23f);
                glass.Lathe(cup, new[] { P(0, 0), P(.055f, 0), P(.055f, .007f), P(.008f, .014f), P(.008f, .1f), P(.04f, .14f), P(.048f, .21f), P(.044f, .215f), P(.035f, .15f), P(0, .132f) }, 16);
            }
            foreach (float x in new[] { 41.1f, 45.7f })
            {
                gold.Lathe(V(x, g + .815f, 22.4f), new[] { P(.105f, 0), P(.105f, .025f), P(.035f, .06f), P(.025f, .2f), P(.06f, .23f) }, 16);
                wax.Lathe(V(x, g + 1.045f, 22.4f), new[] { P(.039f, 0), P(.039f, .21f), P(.03f, .225f), P(.01f, .215f) }, 16);
                flame.Ellipsoid(V(x, g + 1.293f, 22.4f), V(.012f, .029f, .012f), 6, 9);
            }
            gold.Lathe(V(43.4f, g + .815f, 22.4f), new[] { P(.5f, 0), P(.5f, .025f), P(.44f, .04f) }, 48);
            float y = g + .855f;
            for (int tier = 0; tier < 3; tier++)
            {
                float r = .45f - tier * .125f, h = .27f - tier * .025f;
                cake.Lathe(V(43.4f, y, 22.4f), new[] { P(0, 0), P(r - .025f, 0), P(r, .025f), P(r, h - .025f), P(r - .025f, h), P(0, h) }, 48);
                gold.Ring(V(43.4f, y + .04f, 22.4f), Vector3.up, r + .001f, .008f, 48, 6);
                for (int petal = 0; petal < 30 - tier * 6; petal++)
                {
                    float a = petal * Mathf.PI * 2 / (30 - tier * 6);
                    cake.Ellipsoid(V(43.4f + Mathf.Cos(a) * (r - .015f), y + h, 22.4f + Mathf.Sin(a) * (r - .015f)), V(.027f, .017f, .027f), 5, 8);
                }
                y += h;
            }
            cake.Ellipsoid(V(43.4f, y + .04f, 22.4f), V(.065f, .045f, .065f), 8, 16);
            Emit("FP_Dining_trestle_table", wood, Mat("FinishDiningWalnut", new Color(.21f, .12f, .075f), .42f, 0, null, Original("Teak")));
            Emit("FP_Dining_folded_linen_and_napkins", linen, Mat("FinishLinen", new Color(.8f, .77f, .67f), .13f));
            Emit("FP_Dining_recessed_china", china, Mat("FinishPorcelain", new Color(.86f, .85f, .76f), .68f));
            Emit("FP_Dining_cutlery_rims_and_candlesticks", gold, Original("Brass"));
            Emit("FP_Dining_stemware", glass, Mat("FinishCrystal", new Color(.67f, .8f, .83f, .38f), .9f), false);
            Emit("FP_Dining_taper_candles", wax, Original("Cream"));
            Emit("FP_Dining_candle_flames", flame, Mat("FinishCandleFlame", new Color(1, .7f, .22f), .3f, 0, new Color(2.6f, 1.5f, .35f)), false);
            Emit("FP_Dining_piped_layer_cake", cake, Mat("FinishIcing", new Color(.9f, .83f, .67f), .3f));
        }

        static void FinishSalonBar()
        {
            Replace("Bar", "Ciroque bottles"); float g = L.TownhouseGround;
            var timber = new PropMesh(); var panels = new PropMesh(); var stone = new PropMesh(); var brass = new PropMesh(); var bottle = new PropMesh(); var labels = new PropMesh();
            timber.SoftBox(V(23, g + .5f, 16.3f), V(.96f, .97f, 4.56f), .035f);
            stone.SoftBox(V(23.01f, g + 1.055f, 16.3f), V(1.1f, .09f, 4.7f), .035f);
            foreach (float z in new[] { 14.65f, 15.75f, 16.85f, 17.95f })
            {
                panels.SoftBox(V(23.493f, g + .51f, z), V(.025f, .75f, 1.01f), .016f);
                foreach (float d in new[] { -.43f, .43f }) brass.SoftBox(V(23.512f, g + .51f, z + d), V(.012f, .61f, .012f), .004f);
                foreach (float y in new[] { .205f, .815f }) brass.SoftBox(V(23.512f, g + y, z), V(.012f, .012f, .86f), .004f);
            }
            timber.SoftBox(V(22.47f, g + 2.27f, 16.3f), V(.12f, 1.88f, 4.62f), .018f);
            foreach (float y in new[] { 1.4f, 2.1f, 2.8f, 3.15f }) stone.SoftBox(V(22.63f, g + y, 16.3f), V(.36f, .045f, 4.6f), .012f);
            foreach (float z in new[] { 14.03f, 18.57f }) brass.SoftBox(V(22.69f, g + 2.27f, z), V(.025f, 1.84f, .035f), .008f);
            for (int i = 0; i < 18; i++)
            {
                Vector3 p = V(22.65f, g + 1.423f + i / 9 * .7f, 14.3f + i % 9 * .48f);
                bottle.Lathe(p, new[] { P(0, 0), P(.048f, 0), P(.06f, .025f), P(.06f, .2f), P(.043f, .25f), P(.024f, .27f), P(.024f, .34f), P(0, .34f) }, 16);
                labels.SoftBox(p + V(.06f, .135f, 0), V(.006f, .085f, .075f), .007f);
                brass.Lathe(p + Vector3.up * .32f, new[] { P(.025f, 0), P(.025f, .035f), P(0, .035f) }, 12);
            }
            brass.Rod(V(23.62f, g + .16f, 14.1f), V(23.62f, g + .16f, 18.45f), .023f, .023f, 12);
            foreach (float z in new[] { 14.3f, 16.3f, 18.2f }) brass.Rod(V(23.45f, g + .12f, z), V(23.62f, g + .16f, z), .015f, .015f, 8);
            Emit("FP_SalonBar_recessed_walnut_cabinet", timber, Mat("FinishBarWalnut", new Color(.145f, .075f, .04f), .38f, 0, null, Original("Teak")));
            Emit("FP_SalonBar_fielded_front_panels", panels, Mat("FinishBarPanels", new Color(.235f, .13f, .07f), .4f));
            Emit("FP_SalonBar_stone_top_and_open_shelves", stone, Mat("FinishBarStone", new Color(.1f, .14f, .14f), .7f, .12f, null, Original("Marble")));
            Emit("FP_SalonBar_footrail_and_fittings", brass, Original("Brass"));
            Emit("FP_SalonBar_shaped_blue_bottles", bottle, Mat("FinishBottleBlue", new Color(.045f, .18f, .34f), .84f, .25f)); Emit("FP_SalonBar_bottle_labels", labels, Original("Cream"));
        }

        static void FinishKitchen()
        {
            Replace("Kitchen counter"); float g = L.TownhouseGround;
            var cabinets = new PropMesh(); var top = new PropMesh(); var dark = new PropMesh(); var handles = new PropMesh(); var china = new PropMesh();
            cabinets.SoftBox(V(42.1f, g + .44f, 24.93f), V(2.96f, .84f, .69f), .015f);
            foreach (float x in new[] { 40.99f, 41.73f, 42.47f, 43.21f })
            {
                top.SoftBox(V(x, g + .49f, 25.289f), V(.69f, .7f, .035f), .015f);
                handles.Rod(V(x - .12f, g + .75f, 25.33f), V(x + .12f, g + .75f, 25.33f), .008f, .008f, 8);
            }
            // Split the worktop around an actual hollow basin.
            top.SoftBox(V(41.085f, g + .91f, 24.925f), V(.97f, .08f, .77f), .018f);
            top.SoftBox(V(43.015f, g + .91f, 24.925f), V(1.17f, .08f, .77f), .018f);
            foreach (float z in new[] { 24.63f, 25.22f }) top.SoftBox(V(42, g + .91f, z), V(.86f, .08f, .18f), .014f);
            dark.SoftBox(V(42, g + .745f, 24.925f), V(.8f, .035f, .43f), .04f);
            foreach (float x in new[] { 41.59f, 42.41f }) top.SoftBox(V(x, g + .83f, 24.925f), V(.035f, .19f, .46f), .012f);
            foreach (float z in new[] { 24.705f, 25.145f }) top.SoftBox(V(42, g + .83f, z), V(.82f, .19f, .025f), .01f);
            handles.Tube(new[] { V(42, g + .94f, 24.66f), V(42, g + 1.2f, 24.66f), V(42, g + 1.28f, 24.76f), V(42, g + 1.25f, 24.94f) }, new[] { .018f, .018f, .018f, .015f }, 12);
            foreach (float x in new[] { 41.8f, 42.2f }) handles.Lathe(V(x, g + .95f, 24.66f), new[] { P(.025f, 0), P(.025f, .035f), P(.038f, .04f) }, 12);
            for (int i = 0; i < 7; i++) china.Lathe(V(43.04f, g + .96f + i * .021f, 24.91f), new[] { P(.14f, 0), P(.17f, .016f), P(.13f, .025f), P(0, .025f) }, 20);
            Emit("FP_Kitchen_cabinet_carcasses", cabinets, Mat("FinishKitchenRecess", new Color(.16f, .19f, .19f), .35f, .5f));
            Emit("FP_Kitchen_worktop_drawer_fronts_and_sink", top, Mat("FinishBrushedSteel", new Color(.43f, .47f, .47f), .56f, .72f));
            Emit("FP_Kitchen_hollow_sink_basin", dark, Mat("FinishSink", new Color(.19f, .23f, .24f), .7f, .75f));
            Emit("FP_Kitchen_faucet_and_pulls", handles, Original("Chrome")); Emit("FP_Kitchen_stacked_china", china, Original("Cream"));
        }

        static void FinishArrivalDesk()
        {
            Replace("NDA desk", "Stacks of NDAs"); float g = L.TownhouseGround;
            var timber = new PropMesh(); var trim = new PropMesh(); var paper = new PropMesh(); var print = new PropMesh();
            timber.SoftBox(V(32, g + 1, 15.8f), V(1.24f, .1f, .84f), .03f);
            timber.SoftBox(V(32, g + .8f, 15.8f), V(1.12f, .28f, .7f), .02f);
            foreach (int x in new[] { -1, 1 }) foreach (int z in new[] { -1, 1 })
                timber.Rod(V(32 + x * .49f, g + .04f, 15.8f + z * .28f), V(32 + x * .51f, g + .7f, 15.8f + z * .3f), .027f, .043f, 10);
            foreach (float x in new[] { 31.71f, 32.29f })
            {
                trim.SoftBox(V(x, g + .805f, 16.165f), V(.52f, .2f, .025f), .008f);
                trim.Rod(V(x - .05f, g + .8f, 16.19f), V(x + .05f, g + .8f, 16.19f), .007f, .007f, 8);
            }
            for (int stack = 0; stack < 4; stack++)
            {
                float x = 31.58f + stack * .23f;
                for (int sheet = 0; sheet < 8; sheet++) paper.SoftBox(V(x, g + 1.054f + sheet * .0025f, 15.85f), V(.19f, .0015f, .27f), .001f);
                for (int line = 0; line < 7; line++) print.SoftBox(V(x - .01f, g + 1.075f, 15.75f + line * .028f), V(line == 0 ? .12f : .14f, .001f, line == 0 ? .005f : .002f), 0);
            }
            trim.Rod(V(32.39f, g + 1.057f, 15.66f), V(32.43f, g + 1.057f, 15.82f), .006f, .004f, 8);
            Emit("FP_Arrival_carved_console", timber, Mat("FinishArrivalWood", new Color(.25f, .12f, .06f), .4f, 0, null, Original("Teak")));
            Emit("FP_Arrival_drawers_and_pen", trim, Original("Brass")); Emit("FP_Arrival_individual_contract_sheets", paper, Original("Cream"));
            Emit("FP_Arrival_printed_contract_lines", print, Mat("FinishPaperInk", new Color(.16f, .19f, .2f), .15f), false);
        }

        static void FinishCrates()
        {
            Replace("Baby oil crate"); float g = L.TownhouseGround;
            var timber = new PropMesh(); var bands = new PropMesh(); var bottles = new PropMesh(); var caps = new PropMesh();
            for (int i = 0; i < 4; i++)
            {
                Vector3 p = V(42.9f + i % 2 * .85f, g + i / 2 * .5f, 29.975f);
                timber.SoftBox(p + V(0, .025f, 0), V(.79f, .05f, .92f), .01f);
                foreach (int side in new[] { -1, 1 }) for (int plank = 0; plank < 3; plank++)
                {
                    timber.SoftBox(p + V(side * .375f, .11f + plank * .14f, 0), V(.045f, .115f, .92f), .006f);
                    timber.SoftBox(p + V(0, .11f + plank * .14f, side * .44f), V(.72f, .115f, .045f), .006f);
                }
                foreach (int x in new[] { -1, 1 }) foreach (int z in new[] { -1, 1 })
                {
                    bands.SoftBox(p + V(x * .345f, .24f, z * .425f), V(.035f, .46f, .035f), .004f);
                    for (int n = 0; n < 3; n++) bands.Ellipsoid(p + V(x * .29f, .11f + n * .14f, z * .465f), V(.009f, .009f, .004f), 4, 6);
                }
                for (int x = 0; x < 3; x++) for (int z = 0; z < 3; z++)
                {
                    Vector3 b = p + V(-.23f + x * .23f, .07f, -.28f + z * .27f);
                    bottles.Lathe(b, new[] { P(.06f, 0), P(.07f, .03f), P(.07f, .21f), P(.045f, .25f), P(.025f, .26f), P(.025f, .3f) }, 12);
                    caps.Lathe(b + Vector3.up * .29f, new[] { P(.029f, 0), P(.029f, .04f), P(0, .04f) }, 10);
                }
            }
            Emit("FP_Service_slatted_crates", timber, Original("Teak")); Emit("FP_Service_crate_straps_and_nails", bands, Original("Iron"));
            Emit("FP_Service_shaped_bottles", bottles, Mat("FinishOilBottles", new Color(.74f, .7f, .5f), .74f, .1f)); Emit("FP_Service_bottle_caps", caps, Original("Cream"));
            report.Add("Townhouse service spaces: trestle dining table with linen, place settings and piped cake; paneled stone-topped bar, shaped bottles, fitted kitchen with hollow sink, arrival console and slatted service crates.");
        }
    }
}
#endif
