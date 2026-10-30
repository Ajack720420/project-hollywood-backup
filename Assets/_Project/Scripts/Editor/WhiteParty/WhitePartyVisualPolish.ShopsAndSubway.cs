#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using L = ProjectHollywood.Gameplay.WhitePartyLayout;

namespace ProjectHollywood.Editor.WhiteParty
{
    public static partial class WhitePartyVisualPolish
    {
        static void ShopDetails()
        {
            Replace("Bodega cat", "Deck ovens", "Oven glow", "Pies under the lamps");
            foreach (var source in sources.Where(s => s.name == "Counter" && ScenePath(s.transform).Contains("Not-Ray's Pizza"))) source.enabled = false;
            var steel = new PropMesh(); var black = new PropMesh(); var handles = new PropMesh(); var warmth = new PropMesh();
            var crust = new PropMesh(); var cheese = new PropMesh(); var sauce = new PropMesh(); var pepperoni = new PropMesh(); var toasted = new PropMesh();
            steel.SoftBox(V(-19.15f, .58f, -18), V(5.5f, .94f, .8f), .03f);
            steel.SoftBox(V(-19.15f, 1.06f, -18), V(5.62f, .065f, .86f), .022f);
            for (int j = 0; j < 4; j++)
            {
                float x = -21.2f + j * 1.36f;
                black.SoftBox(V(x, .57f, -17.592f), V(1.28f, .77f, .008f), .004f);
                steel.SoftBox(V(x, .57f, -17.582f), V(1.245f, .74f, .012f), .005f);
                handles.Rod(V(x - .24f, .91f, -17.55f), V(x + .24f, .91f, -17.55f), .016f, .016f, 8);
            }
            foreach (float x in new[] { -21f, -19.2f })
            {
                steel.SoftBox(V(x, 1.005f, -20.975f), V(1.6f, 1.79f, 1.35f), .035f);
                black.SoftBox(V(x, .24f, -20.283f), V(1.43f, .16f, .014f), .005f);
                foreach (float y in new[] { 1.025f, 1.525f })
                {
                    black.SoftBox(V(x, y, -20.286f), V(1.29f, .37f, .025f), .02f);
                    steel.SoftBox(V(x, y, -20.264f), V(1.23f, .31f, .028f), .015f);
                    black.SoftBox(V(x - .04f, y + .025f, -20.243f), V(.91f, .14f, .012f), .015f);
                    warmth.SoftBox(V(x - .04f, y + .025f, -20.233f), V(.85f, .09f, .006f), .005f);
                    handles.Tube(new[] { V(x - .5f, y - .075f, -20.23f), V(x - .5f, y - .07f, -20.13f), V(x + .5f, y - .07f, -20.13f), V(x + .5f, y - .075f, -20.23f) }, new[] { .018f, .022f, .022f, .018f }, 8);
                    handles.Rod(V(x + .66f, y, -20.27f), V(x + .66f, y, -20.2f), .045f, .038f, 16);
                    black.SoftBox(V(x + .65f, y + .1f, -20.245f), V(.075f, .035f, .007f), .005f);
                }
                // Louvered toe vent, door hinges and a rolled top edge.
                for (int j = 0; j < 9; j++) steel.SoftBox(V(x - .6f + j * .15f, .24f, -20.27f), V(.06f, .11f, .02f), .008f);
                handles.SoftBox(V(x, 1.88f, -20.3f), V(1.6f, .05f, .07f), .015f);
            }
            for (int i = 0; i < 4; i++)
            {
                Vector3 at = V(-17.8f + i * .55f, 1.095f, -18);
                steel.Lathe(at, new[] { P(0, 0), P(.241f, 0), P(.247f, .009f), P(.244f, .018f), P(.231f, .015f) }, 28);
                crust.Lathe(at, new[] { P(0, .015f), P(.2f, .015f), P(.225f, .022f), P(.232f, .037f), P(.226f, .051f), P(.208f, .058f), P(.19f, .04f), P(0, .039f) }, 28);
                sauce.Lathe(at, new[] { P(0, .04f), P(.2f, .04f), P(.202f, .044f), P(0, .044f) }, 28);
                cheese.Lathe(at, new[] { P(0, .045f), P(.19f, .045f), P(.191f, .049f), P(0, .049f) }, 28);
                for (int j = 0; j < 9; j++)
                {
                    float a = j * 2.39996f + i, r = .14f * Mathf.Sqrt((j + .5f) / 9);
                    Vector3 p = at + V(Mathf.Cos(a) * r, .053f, Mathf.Sin(a) * r);
                    if (i % 2 == 0) pepperoni.Ellipsoid(p, V(.032f, .004f, .032f), 4, 10);
                    else toasted.Ellipsoid(p, V(.018f, .002f, .012f), 4, 8);
                }
                for (int j = 0; j < 12; j++)
                {
                    float a = j * Mathf.PI / 6, r = .217f;
                    toasted.Ellipsoid(at + V(Mathf.Cos(a) * r, .055f, Mathf.Sin(a) * r), V(.012f, .003f, .008f), 4, 6);
                }
            }
            Emit("Pizza_stainless_counter_and_ovens", steel, Mat("KitchenBrushedSteel", new Color(.47f, .51f, .53f), .54f, .65f));
            Emit("Pizza_appliance_reveals", black, Mat("KitchenBlack", new Color(.035f, .038f, .04f), .22f));
            Emit("Pizza_oven_handles_and_controls", handles, Mat("KitchenChrome", new Color(.63f, .67f, .68f), .68f, .75f));
            Emit("Pizza_oven_window_warmth", warmth, Mat("OvenWindowAmber", new Color(.64f, .17f, .03f), .6f, 0, new Color(.75f, .16f, .025f)), false);
            Emit("Pizza_raised_crusts", crust, Mat("BakedDough", new Color(.68f, .38f, .12f), .22f));
            Emit("Pizza_tomato_sauce", sauce, Mat("Tomato", new Color(.53f, .065f, .025f), .4f));
            Emit("Pizza_melted_cheese", cheese, Mat("Mozzarella", new Color(.94f, .71f, .32f), .4f));
            Emit("Pizza_pepperoni", pepperoni, Mat("Pepperoni", new Color(.53f, .115f, .055f), .4f));
            Emit("Pizza_toasted_spots", toasted, Mat("ToastedCrust", new Color(.26f, .11f, .035f), .2f));
            var pendant = new PropMesh(); var diffuser = new PropMesh();
            Vector3 lamp = V(-14.7f, 2.62f, 12.2f);
            pendant.Lathe(lamp, new[] { P(.22f, 0), P(.225f, .025f), P(.16f, .1f), P(.07f, .19f), P(.035f, .23f), P(0, .23f) }, 24);
            pendant.Rod(lamp + Vector3.up * .2f, V(lamp.x, 4.12f, lamp.z), .009f, .009f, 6);
            diffuser.Ellipsoid(lamp - Vector3.up * .005f, V(.17f, .015f, .17f), 5, 18);
            Emit("Bodega_counter_pendant", pendant, Mat("PendantEnamel", new Color(.16f, .25f, .2f), .4f, .2f));
            Emit("Bodega_counter_pendant_diffuser", diffuser, Mat("CounterWarmGlass", new Color(1, .87f, .64f), .4f, 0, new Color(1.5f, 1.1f, .65f)), false);
            foreach (var light in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None).Where(l => l.name == "Bodega fluorescent" && l.transform.position.x > -16))
            {
                light.transform.position = lamp - Vector3.up * .12f;
                light.intensity = 2.8f; light.range = 6; light.color = new Color(1, .83f, .62f);
            }
            SleepingCat();
            report.Add("Pizza shop: deck-oven doors, controls and handles, panelled steel counter, serving trays and topped pizzas; bodega cat sculpted in a sleeping pose.");
        }

        static void SleepingCat()
        {
            Vector3 at = V(-14.7f, 1.05f, 11.7f);
            var fur = new PropMesh(); var cream = new PropMesh(); var dark = new PropMesh(); var pink = new PropMesh();
            fur.Ellipsoid(at + V(0, .12f, 0), V(.145f, .12f, .23f), 10, 16);
            fur.Ellipsoid(at + V(0, .17f, .23f), V(.1f, .09f, .1f), 10, 16);
            cream.Ellipsoid(at + V(0, .132f, .306f), V(.064f, .035f, .03f), 7, 12);
            foreach (int side in new[] { -1, 1 })
            {
                cream.Ellipsoid(at + V(side * .07f, .04f, .22f), V(.047f, .035f, .09f), 7, 12);
                Vector3 tip = at + V(side * .072f, .315f, .245f);
                Vector3 a = at + V(side * .025f, .223f, .29f), b = at + V(side * .104f, .216f, .267f), c = at + V(side * .064f, .22f, .21f);
                fur.Triangle(a, b, tip, true); fur.Triangle(b, c, tip, true); fur.Triangle(c, a, tip, true);
                pink.Triangle(Vector3.Lerp(a, tip, .2f) + Vector3.forward * .001f, Vector3.Lerp(b, tip, .2f) + Vector3.forward * .001f, Vector3.Lerp(tip, (a + b) * .5f, .2f) + Vector3.forward * .001f, true);
                dark.Tube(new[] { at + V(side * .025f, .187f, .318f), at + V(side * .05f, .179f, .318f), at + V(side * .072f, .188f, .304f) }, new[] { .003f, .003f, .002f }, 5);
                for (int j = 0; j < 3; j++)
                    cream.Rod(at + V(side * .045f, .143f, .332f), at + V(side * .14f, .14f + (j - 1) * .014f, .344f + j * .008f), .0012f, .0005f, 4);
            }
            pink.Ellipsoid(at + V(0, .152f, .34f), V(.012f, .008f, .008f), 5, 8);
            fur.Tube(new[] { at + V(.09f, .075f, -.16f), at + V(.19f, .06f, -.13f), at + V(.21f, .055f, .02f), at + V(.17f, .05f, .14f), at + V(.11f, .05f, .17f) }, new[] { .034f, .03f, .026f, .021f, .01f }, 10);
            for (int i = 0; i < 5; i++)
            {
                float z = -.14f + i * .061f;
                dark.Tube(new[] { at + V(-.1f, .185f, z), at + V(-.05f, .229f, z + .012f), at + V(.035f, .233f, z), at + V(.105f, .18f, z - .012f) }, new[] { .008f, .011f, .009f, .003f }, 6);
            }
            Emit("Bodega_sleeping_tabby", fur, Mat("TabbyFur", new Color(.37f, .28f, .19f), .16f));
            Emit("Bodega_cat_paws_and_whiskers", cream, Mat("CatCream", new Color(.68f, .62f, .5f), .15f));
            Emit("Bodega_cat_stripes_and_closed_eyes", dark, Mat("TabbyStripes", new Color(.105f, .075f, .055f), .14f));
            Emit("Bodega_cat_nose_and_inner_ears", pink, Mat("CatNose", new Color(.47f, .26f, .23f), .22f));
        }

        static void SubwayDetails()
        {
            Replace("Benches", "Turnstile pedestals", "Turnstile arms", "Arrival board", "Entrance lamp posts", "Entrance globes");
            var wood = new PropMesh(); var iron = new PropMesh(); var steel = new PropMesh(); var black = new PropMesh(); var amber = new PropMesh(); var green = new PropMesh();
            var benches = UnityEngine.Object.FindObjectsByType<BoxCollider>(FindObjectsSortMode.None).Where(c => c.name == "Bench" && ScenePath(c.transform).StartsWith("06 The D train", StringComparison.Ordinal)).ToArray();
            foreach (var bench in benches)
            {
                Vector3 p = bench.bounds.center - Vector3.up * .5f; int side = p.z > 0 ? 1 : -1;
                for (int i = 0; i < 5; i++)
                {
                    wood.SoftBox(p + V(0, .455f + Mathf.Abs(i - 2) * .006f, (i - 2) * .087f), V(2, .055f, .075f), .009f);
                    wood.SoftBox(p + V(0, .63f + i * .078f, side * (.19f + i * .018f)), V(2, .063f, .052f), .009f);
                }
                foreach (int end in new[] { -1, 1 })
                {
                    float x = end * .86f;
                    iron.Rod(p + V(x, .06f, -.18f), p + V(x, .47f, -.15f), .035f, .025f, 8);
                    iron.Rod(p + V(x, .06f, .18f), p + V(x, .47f, .15f), .035f, .025f, 8);
                    iron.Rod(p + V(x, .46f, -side * .17f), p + V(x, .96f, side * .27f), .026f, .021f, 8);
                    iron.Tube(new[] { p + V(end * .95f, .48f, -side * .21f), p + V(end * .95f, .7f, -side * .18f), p + V(end * .95f, .74f, side * .15f), p + V(end * .95f, .69f, side * .22f) }, new[] { .02f, .023f, .023f, .02f }, 8);
                }
            }
            for (int station = 0; station < 2; station++) foreach (int side in new[] { -1, 1 })
            {
                float x = (station == 0 ? -1 : 1) * L.FareX;
                float z0 = side * (L.Trench + .35f), z1 = side * (L.Trench + 3.05f);
                for (int i = 0; i < 3; i++)
                {
                    float z = Mathf.Lerp(z0, z1, (i + .5f) / 3);
                    steel.SoftBox(V(x, L.PlatformY + .5f, z + side * .38f), V(.75f, 1, .2f), .04f);
                    black.SoftBox(V(x, L.PlatformY + 1.015f, z + side * .38f), V(.62f, .025f, .14f), .015f);
                    foreach (int incoming in new[] { -1, 1 })
                    {
                        Quaternion q = Quaternion.LookRotation(Vector3.right * incoming);
                        Vector3 at = V(x + incoming * .38f, L.PlatformY + .87f, z + side * .38f);
                        black.SoftBox(at, V(.13f, .18f, .02f), .012f, q);
                        green.SoftBox(at + Vector3.right * incoming * .014f + Vector3.up * .045f, V(.07f, .02f, .008f), .003f, q);
                        steel.SoftBox(at + Vector3.right * incoming * .016f - Vector3.up * .03f, V(.078f, .018f, .008f), .003f, q);
                    }
                    Vector3 normal = Vector3.back * side, hub = V(x, L.PlatformY + .77f, z + side * .26f);
                    steel.Rod(hub, hub + normal * .13f, .1f, .085f, 18);
                    for (int arm = 0; arm < 3; arm++)
                    {
                        float a = (30 + arm * 120) * Mathf.Deg2Rad;
                        Vector3 radial = V(Mathf.Cos(a), Mathf.Sin(a), 0);
                        steel.Tube(new[] { hub + normal * .13f + radial * .035f, hub + normal * .17f + radial * .13f, hub + normal * .43f + radial * .3f }, new[] { .021f, .021f, .018f }, 8);
                    }
                }
                Vector3 board = V((station == 0 ? -1 : 1) * (L.FareX + 2), L.DeckY - 1.1f, side * (L.Trench + .9f));
                steel.SoftBox(board, V(.085f, .44f, 1.32f), .025f);
                foreach (int face in new[] { -1, 1 })
                {
                    black.SoftBox(board + Vector3.right * face * .046f, V(.015f, .35f, 1.23f), .008f);
                    Sign("D  LOCAL", board + Vector3.right * face * .057f, Vector3.right * face, .024f, new Color(1, .55f, .12f));
                }
                foreach (float z in new[] { -.42f, .42f }) iron.Rod(board + V(0, .22f, z), V(board.x, L.DeckY, board.z + z), .012f, .012f, 6);
                float ra = (station == 0 ? -1 : 1) * (L.StairTop + .05f);
                foreach (float z in new[] { side * L.StairZ0, side * L.StairZ1 })
                {
                    Vector3 p = V(ra, L.SidewalkTop, z);
                    iron.Lathe(p, new[] { P(0, 0), P(.105f, 0), P(.105f, .12f), P(.06f, .22f), P(.045f, 2.18f), P(.14f, 2.23f), P(.145f, 2.27f) }, 18);
                    green.Ellipsoid(p + Vector3.up * 2.42f, Vector3.one * .2f, 12, 24);
                    iron.Ring(p + Vector3.up * 2.38f, Vector3.up, .196f, .009f, 24, 5);
                }
            }
            // Metal frames keep the wall ads from reading as paper floating on the tiles.
            for (int station = 0; station < 2; station++) foreach (int side in new[] { -1, 1 })
                for (float a = L.StationInner + 8.5f; a < L.StationOuter - 4; a += 9)
                {
                    Vector3 p = V((station == 0 ? -1 : 1) * a, L.PlatformY + 1.75f, side * (L.StationWall - .065f));
                    foreach (int edge in new[] { -1, 1 })
                    {
                        iron.SoftBox(p + Vector3.right * edge * 1.325f, V(.04f, 1.57f, .045f), .009f);
                        iron.SoftBox(p + Vector3.up * edge * .77f, V(2.69f, .04f, .045f), .009f);
                    }
                }
            Emit("Subway_slatted_wood_benches", wood, Mat("StationBenchWood", new Color(.4f, .255f, .12f), .32f));
            Emit("Subway_cast_frames_and_sign_hangers", iron, Mat("TransitIron", new Color(.055f, .13f, .105f), .36f, .5f));
            Emit("Subway_brushed_turnstiles_and_signs", steel, Mat("TransitSteel", new Color(.5f, .57f, .59f), .56f, .65f));
            Emit("Subway_card_readers_and_board_faces", black, Mat("TransitScreen", new Color(.025f, .035f, .035f), .4f));
            Emit("Subway_entry_globes_and_reader_indicators", green, Mat("TransitGreen", new Color(.3f, .85f, .45f), .5f, 0, new Color(.65f, 1.8f, .85f)), false);
            report.Add($"Subway: {benches.Length} slatted benches, 12 tripod turnstiles with card readers, hanging line boards, framed ads and round entrance globes.");
        }

        static void Sign(string text, Vector3 at, Vector3 outward, float size, Color color)
        {
            var go = new GameObject("Transit lettering: " + text); go.transform.SetParent(root, false);
            go.transform.position = at; go.transform.rotation = Quaternion.LookRotation(-outward);
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); var t = go.AddComponent<TextMesh>();
            t.font = font; t.fontSize = 64; t.characterSize = size; t.text = text; t.anchor = TextAnchor.MiddleCenter; t.alignment = TextAlignment.Center; t.color = color;
            var renderer = go.GetComponent<MeshRenderer>(); renderer.sharedMaterial = Original("SignText"); renderer.shadowCastingMode = ShadowCastingMode.Off;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic);
        }
    }
}
#endif
