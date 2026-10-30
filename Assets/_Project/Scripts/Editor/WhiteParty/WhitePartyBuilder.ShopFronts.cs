#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;

namespace ProjectHollywood.Editor.WhiteParty
{
    // Shop fittings that used to be blank glowing panels: the bodega's glass-door drink coolers (backlit shelves of cans and
    // bottles), Not-Ray's menu board, and the doors on both walk-in fridges.
    public static partial class WhitePartyBuilder
    {
        /// <summary>
        /// A run of glass-door coolers along a west wall: each 1.8 m wide, its back panel at x = <paramref name="backX"/>,
        /// fronted 0.32 m into the aisle. Four shelves of drinks in brand blocks against a lit back, two doors with
        /// handles and LED edge strips, a black header with the section's name. Drawn with its own seeded random (the
        /// level's rng would shift everything built after the shops).
        /// </summary>
        static void DrinkCoolers(Transform parent, float backX, (string header, float z0)[] coolers)
        {
            var random = new System.Random(3602);
            var brands = new[]
            {
                (Mat("DrinkCola", new Color(.55f, .04f, .05f), .65f, .3f), true), (Mat("DrinkLime", new Color(.12f, .5f, .18f), .65f, .3f), true),
                (Mat("DrinkOrange", new Color(.95f, .45f, .05f), .6f), false), (Mat("DrinkBlue", new Color(.08f, .22f, .7f), .7f, .5f), true),
                (Mat("DrinkWater", new Color(.62f, .8f, .92f), .92f), false), (Mat("DrinkCiroque", new Color(.07f, .07f, .09f), .8f, .2f), false),
                (Mat("DrinkPink", new Color(.95f, .35f, .6f), .6f, .3f), true),
            };
            var stock = new Dictionary<Material, Mb>(); foreach (var (m, _) in brands) stock[m] = new Mb(1f);
            var back = new Mb(1f); var shelves = new Mb(1f); var strips = new Mb(1f); var glassMb = new Mb(1f); var frame = new Mb(1f);
            var led = new Mb(1f); var header = new Mb(1f); var caps = new Mb(1f); var grille = new Mb(1f);
            const float depth = .32f, top = 2f;
            float[] shelfY = { .48f, .85f, 1.22f, 1.59f };
            foreach (var (name, z0) in coolers)
            {
                float z1 = z0 + 1.8f, zm = (z0 + z1) * .5f;
                back.Span(new Vector3(backX, .42f, z0), new Vector3(backX + .02f, top, z1));
                grille.Span(new Vector3(backX, ShopFloor, z0), new Vector3(backX + depth, .42f, z1));
                header.Span(new Vector3(backX, top, z0), new Vector3(backX + depth, top + .28f, z1));
                SignText(parent, name, new Vector3(backX + depth + .006f, top + .14f, zm), 270f, .016f, Color.white);
                foreach (float y in shelfY)
                {
                    shelves.Span(new Vector3(backX + .02f, y - .02f, z0), new Vector3(backX + .27f, y, z1));
                    strips.Span(new Vector3(backX + .265f, y - .05f, z0 + .02f), new Vector3(backX + .275f, y, z1 - .02f));
                    // Brand blocks of 4-7 facings, one row deep at the front of the shelf.
                    int left = 0; Material brand = null; bool cans = true;
                    for (float z = z0 + .07f; z < z1 - .05f; z += .074f)
                    {
                        if (Mathf.Abs(z - zm) < .05f) continue;   // the middle mullion
                        if (left-- <= 0) { var pick = brands[random.Next(brands.Length)]; brand = pick.Item1; cans = pick.Item2; left = 3 + random.Next(4); }
                        var foot = new Vector3(backX + .16f, y, z);
                        if (cans) stock[brand].Cylinder(foot, .033f, .122f, 8);
                        else
                        {
                            stock[brand].Cylinder(foot, .036f, .17f, 8);
                            stock[brand].Cylinder(foot + Vector3.up * .17f, .016f, .065f, 6);
                            caps.Cylinder(foot + Vector3.up * .235f, .018f, .02f, 6);
                        }
                    }
                }
                // Doors: frame, mullions with LED edges, glass, handles.
                float gx = backX + depth - .03f;
                frame.Span(new Vector3(gx - .02f, .42f, z0), new Vector3(backX + depth, .48f, z1));
                frame.Span(new Vector3(gx - .02f, top - .06f, z0), new Vector3(backX + depth, top, z1));
                foreach (float z in new[] { z0, zm, z1 })
                {
                    frame.Span(new Vector3(gx - .02f, .42f, z - .03f), new Vector3(backX + depth, top, z + .03f));
                    led.Span(new Vector3(gx - .04f, .5f, z - .035f), new Vector3(gx - .02f, top - .08f, z + .035f));
                }
                glassMb.Span(new Vector3(gx, .48f, z0 + .03f), new Vector3(gx + .01f, top - .06f, z1 - .03f));
                foreach (float z in new[] { zm - .11f, zm + .11f })
                    frame.Span(new Vector3(backX + depth, 1.05f, z - .015f), new Vector3(backX + depth + .04f, 1.55f, z + .015f));
                Solid(parent, "Cooler fronts", new Vector3(backX + depth * .5f, (ShopFloor + top + .28f) * .5f, zm), new Vector3(depth, top + .28f - ShopFloor, 1.8f));
                PointLight(parent, "Cooler glow", new Vector3(backX + .7f, 1.4f, zm), new Color(.82f, .92f, 1f), .45f, 2.6f);
            }
            Merged(parent, "Cooler back lights", Mat("CoolerBacklight", new Color(.92f, .96f, 1f), .3f, 0, null, null, new Color(.3f, .34f, .38f)), back, false);
            Merged(parent, "Cooler shelves", Mat("CoolerWire", new Color(.82f, .83f, .85f), .5f, .7f), shelves, false);
            Merged(parent, "Cooler price strips", white, strips, false);
            foreach (var (m, mb) in stock) Merged(parent, "Cooler stock " + m.name, m, mb, false);
            Merged(parent, "Cooler bottle caps", Mat("BottleCaps", new Color(.85f, .85f, .82f), .5f, .6f), caps, false);
            Merged(parent, "Cooler frames", Mat("CoolerFrame", new Color(.72f, .73f, .75f), .6f, .8f), frame);
            Merged(parent, "Cooler door LEDs", Mat("CoolerLED", new Color(.9f, .97f, 1f), .5f, 0, null, null, new Color(2.2f, 2.4f, 2.6f)), led, false);
            Merged(parent, "Cooler door glass", Mat("CoolerGlass", new Color(.82f, .9f, .95f, .14f), .96f), glassMb, false);
            Merged(parent, "Cooler headers", black, header);
            Merged(parent, "Cooler kick grilles", Mat("CoolerGrille", new Color(.1f, .1f, .11f), .3f, .5f), grille);
        }

        /// <summary>
        /// The door on a walk-in fridge's face: an inset steel leaf, hinges, a long pull handle, a kick plate, and a plate
        /// saying what it is. <paramref name="foot"/> is the face's middle at the floor; <paramref name="outward"/> the yaw
        /// the face looks out along.
        /// </summary>
        static void WalkInDoor(Transform parent, Vector3 foot, float outward)
        {
            var rot = Quaternion.Euler(0, outward, 0);
            Vector3 At(float x, float y, float z) => foot + rot * new Vector3(x, y, z);
            var leaf = new Mb(1f); var metal = new Mb(1f); var plate = new Mb(1f);
            leaf.Box(At(0, 1.06f, .015f), new Vector3(1f, 2f, .03f), rot);
            metal.Box(At(0, 2.1f, .02f), new Vector3(1.12f, .06f, .04f), rot);
            foreach (float x in new[] { -.53f, .53f }) metal.Box(At(x, 1.06f, .02f), new Vector3(.06f, 2.1f, .04f), rot);
            metal.Box(At(0, .2f, .035f), new Vector3(.96f, .3f, .01f), rot);
            foreach (float y in new[] { .4f, 1.7f }) metal.Box(At(-.5f, y, .05f), new Vector3(.08f, .2f, .06f), rot);
            metal.Box(At(.38f, 1.05f, .09f), new Vector3(.04f, .42f, .04f), rot);
            foreach (float y in new[] { .86f, 1.24f }) metal.Box(At(.38f, y, .06f), new Vector3(.04f, .04f, .06f), rot);
            plate.Box(At(0, 1.62f, .035f), new Vector3(.5f, .18f, .01f), rot);
            Merged(parent, "Walk-in door", Mat("WalkInLeaf", new Color(.6f, .62f, .64f), .45f, .7f), leaf);
            Merged(parent, "Walk-in door hardware", chrome, metal);
            Merged(parent, "Walk-in door plate", Mat("PlateWhite", new Color(.92f, .92f, .9f), .4f), plate, false);
            SignText(parent, "WALK-IN COOLER\nKEEP DOOR CLOSED", At(0, 1.62f, .043f), outward + 180f, .0075f, new Color(.08f, .08f, .1f));
        }

        /// <summary>
        /// Not-Ray's backlit menu: a black board with a red header, two columns of slices and pies with their prices,
        /// hung on the back wall facing the room (+z). <paramref name="face"/> is the middle of its front face.
        /// </summary>
        static void MenuBoard(Transform parent, Vector3 face)
        {
            var board = new Mb(1f); var band = new Mb(1f); var trim = new Mb(1f);
            board.Span(face + new Vector3(-1.2f, -.55f, -.06f), face + new Vector3(1.2f, .4f, 0));
            band.Span(face + new Vector3(-1.2f, .4f, -.06f), face + new Vector3(1.2f, .62f, 0));
            trim.Span(face + new Vector3(-1.24f, -.59f, -.07f), face + new Vector3(1.24f, -.55f, .01f));
            trim.Span(face + new Vector3(-1.24f, .62f, -.07f), face + new Vector3(1.24f, .66f, .01f));
            foreach (float x in new[] { -1.24f, 1.2f }) trim.Span(face + new Vector3(x, -.59f, -.07f), face + new Vector3(x + .04f, .66f, .01f));
            Merged(parent, "Menu board", Mat("MenuSlate", new Color(.04f, .04f, .05f), .35f, 0, null, null, new Color(.05f, .04f, .03f)), board);
            Merged(parent, "Menu header", Mat("MenuRed", new Color(.7f, .06f, .05f), .4f, 0, null, null, new Color(.55f, .05f, .03f)), band);
            Merged(parent, "Menu frame", chrome, trim);
            var cream = new Color(1f, .95f, .85f); var gold_ = new Color(1f, .78f, .3f);
            SignText(parent, "NOT-RAY'S  •  SINCE WHENEVER", face + new Vector3(0, .51f, .006f), 180f, .016f, Color.white);
            var left = new[] { ("PLAIN SLICE", "1.50"), ("PEPPERONI", "2.25"), ("GRANDMA SQUARE", "3.00"), ("WHITE PIE (TONIGHT)", "3.50") };
            var right = new[] { ("WHOLE PIE", "22.00"), ("GARLIC KNOTS", "4.00"), ("BABY OIL SPECIAL", "ASK"), ("RECEIPTS", "NEVER") };
            for (int i = 0; i < 4; i++)
            {
                float y = .25f - i * .2f;
                // Facing the room (yaw 180): the reader's left is +x.
                SignText(parent, left[i].Item1, face + new Vector3(1.1f, y, .006f), 180f, .0105f, cream, TextAnchor.MiddleLeft);
                SignText(parent, left[i].Item2, face + new Vector3(.1f, y, .006f), 180f, .0105f, gold_, TextAnchor.MiddleRight);
                SignText(parent, right[i].Item1, face + new Vector3(-.1f, y, .006f), 180f, .0105f, cream, TextAnchor.MiddleLeft);
                SignText(parent, right[i].Item2, face + new Vector3(-1.1f, y, .006f), 180f, .0105f, gold_, TextAnchor.MiddleRight);
            }
            PointLight(parent, "Menu board wash", face + new Vector3(0, .9f, .7f), new Color(1f, .9f, .75f), .6f, 2.8f);
        }
    }
}
#endif
