#if UNITY_EDITOR
using System.Collections.Generic;
using ProjectHollywood.Editor.FreakwoodHills;
using UnityEngine;
using L = ProjectHollywood.Gameplay.CristalLakeLayout;
using Box = System.ValueTuple<UnityEngine.Vector3, UnityEngine.Vector3, UnityEngine.Quaternion>;

namespace ProjectHollywood.Editor.CristalLake
{
    // The lodge's kitchen (east front: x 7..13.68, z 69.32..78) and bunk room (east back: x 3..13.68, z 78..84.68) past the
    // basics. Kitchen: sage cabinets over the back counter, a black range under a steel hood, the sink under the window, open
    // shelves, pendants over the island, the party's catering (a tiered cake, champagne on ice, pizza boxes), a knife block
    // with one knife missing (it's in the cutting board). Bunk room: pillows and a duffel on the bunks, a footlocker, a
    // nightstand and lamp, a braided rug, the writer's desk under the north window (laptop, notebook, crumpled pages), a
    // corkboard of hook ideas, coat hooks with jackets, a guitar case. Doors, the kitchen opening, spawns and markers stay clear.
    public static partial class CristalLakeBuilder
    {
        static void LodgeKitchenAndBunks(GeoSet set, List<Box> boxes, Transform house)
        {
            float floor = L.LodgeFloor, top = L.LodgeWallTop;
            float S(float y) => floor + y;
            float bench = S(.925f);   // the counters' top
            var sage = Mat("KitchenCabinet", new Color(.3f, .37f, .31f), .35f);
            var cardboard = Mat("Cardboard", new Color(.55f, .42f, .27f), .15f);

            // ---------------------------------------------------------------- the kitchen
            // Upper cabinets on the hall wall either side of the hood, slate tile backsplash, crown molding and door seams.
            float backZ = L.LodgeHallZ - .07f;
            var slateBacksplash = Mat("KitchenBacksplash", new Color(.22f, .24f, .25f), .38f, .05f, Tex(WpTex + "Cobblestone001", "_Color"), null);
            set[slateBacksplash].RBox(new Vector3(10.6f, S(1.32f), backZ - .015f), new Vector3(4.8f, .68f, .025f));
            set[slateBacksplash].RBox(new Vector3(13.66f, S(1.22f), 75.5f), new Vector3(.025f, .46f, 3.8f));
            foreach (var (xa, xb) in new[] { (8.3f, 9.9f), (11.3f, 12.9f) })
            {
                set[sage].Bevel(new Vector3((xa + xb) * .5f, S(1.9f), backZ - .17f), new Vector3(xb - xa, .7f, .34f), Quaternion.identity, .015f);
                set[walnutOr()].RBox(new Vector3((xa + xb) * .5f, S(2.275f), backZ - .18f), new Vector3(xb - xa + .04f, .05f, .37f));
                for (float x = xa; x <= xb + .01f; x += .4f)
                {
                    set[blackPaint].RBox(new Vector3(x, S(1.9f), backZ - .342f), new Vector3(.008f, .66f, .004f));
                    if (x + .2f < xb) set[chrome()].RBox(new Vector3(x + .2f + (Mathf.RoundToInt((x - xa) / .4f) % 2 == 0 ? .14f : -.14f), S(1.65f), backZ - .35f), new Vector3(.015f, .1f, .015f));
                }
            }
            for (float x = 8.6f; x < 12.9f; x += .5f)
            {
                if (Mathf.Abs(x - 10.6f) < .5f) continue;   // the range
                set[blackPaint].RBox(new Vector3(x, S(.45f), 77.035f), new Vector3(.008f, .78f, .004f));
                set[chrome()].RBox(new Vector3(x + .25f, S(.78f), 77.02f), new Vector3(.12f, .015f, .015f));
            }
            // Matching cabinet seams & chrome pulls along the white East sink-wing counter + recessed toe-kick base.
            for (float z = 73.75f; z <= 76.95f; z += .55f)
            {
                set[blackPaint].RBox(new Vector3(13.076f, S(.45f), z), new Vector3(.004f, .78f, .008f));
                if (z + .275f < 77.2f) set[chrome()].RBox(new Vector3(13.06f, S(.74f), z + .275f), new Vector3(.015f, .015f, .12f));
            }
            set[blackPaint].RBox(new Vector3(13.078f, S(.045f), 75.5f), new Vector3(.01f, .09f, 3.82f));
            // The range: a black enamel body, four burners under cast grates, the oven door with a window, knobs, a pot.
            var range = new Vector3(10.6f, floor, 77.34f);
            RangerAndWestPropShapes.Append(set[blackPaint], LodgeKitchenAndRoomPropShapes.KitchenRangeBodyBlack(floor));
            set[glass].RBox(range + new Vector3(0f, .42f, -.335f), new Vector3(.5f, .26f, .01f));
            RangerAndWestPropShapes.Append(set[chrome()], LodgeKitchenAndRoomPropShapes.KitchenRangeHardwareChrome(floor));
            RangerAndWestPropShapes.Append(set[iron], LodgeKitchenAndRoomPropShapes.KitchenRangeBurnersIron(floor));
            RangerAndWestPropShapes.Append(set[steel], LodgeKitchenAndRoomPropShapes.KitchenStockpotSteel(floor));
            // The hood and its flue up to the ceiling, a warm strip light under it.
            set[steel].Bevel(new Vector3(10.6f, S(1.78f), backZ - .26f), new Vector3(.9f, .14f, .52f), Quaternion.identity, .02f);
            set[steel].RBox(new Vector3(10.6f, S(1.98f), backZ - .2f), new Vector3(.6f, .26f, .4f));
            set[steel].RBox(new Vector3(10.6f, (S(2.1f) + top) * .5f, backZ - .16f), new Vector3(.32f, top - S(2.1f), .3f));
            set[glowWarm].RBox(new Vector3(10.6f, S(1.705f), backZ - .3f), new Vector3(.5f, .01f, .06f));
            // The sink under the east window: a steel basin let into the counter, a gooseneck tap.
            RangerAndWestPropShapes.Append(set[steel], LodgeKitchenAndRoomPropShapes.KitchenSinkRimSteel(bench));
            RangerAndWestPropShapes.Append(set[Mat("SinkBasin", new Color(.25f, .26f, .27f), .8f, .7f)], LodgeKitchenAndRoomPropShapes.KitchenSinkBasin(bench));
            RangerAndWestPropShapes.Append(set[chrome()], LodgeKitchenAndRoomPropShapes.KitchenFaucetChrome(bench));
            // A knife block on the east counter with one slot empty; the missing knife stuck in the island's cutting board.
            var block = new Vector3(13.35f, bench, 74.05f);
            set[planks].RBox(block + new Vector3(0f, .13f, 0f), new Vector3(.14f, .26f, .2f), Quaternion.Euler(0f, 0f, -18f));
            for (int k = 0; k < 4; k++)
                set[blackPaint].RBox(block + new Vector3(-.05f, .3f, -.07f + k * .047f), new Vector3(.03f, .1f, .022f), Quaternion.Euler(0f, 0f, -18f));
            // The island: a cutting board with the knife in it, a three-tier cake, champagne on ice.
            float isl = bench;
            set[planks].Bevel(new Vector3(10.25f, isl + .015f, 74.65f), new Vector3(.5f, .03f, .32f), Quaternion.Euler(0f, 8f, 0f), .01f);
            set[blackPaint].RBox(new Vector3(10.25f, isl + .1f, 74.65f), new Vector3(.025f, .1f, .03f), Quaternion.Euler(0f, 8f, 16f));
            set[chrome()].RBox(new Vector3(10.23f, isl + .04f, 74.65f), new Vector3(.004f, .06f, .05f), Quaternion.Euler(0f, 8f, 16f));
            var cake = new Vector3(9.35f, isl, 74.45f);
            set[chrome()].RLathe(cake, new[] { new Vector2(.07f, 0f), new Vector2(.03f, .05f), new Vector2(.03f, .09f), new Vector2(.22f, .1f), new Vector2(.22f, .11f) }, 14);
            var icing = Mat("CakeIcing", new Color(.95f, .93f, .9f), .45f);
            float cy = isl + .11f;
            foreach (var (rad, h) in new[] { (.2f, .12f), (.15f, .1f), (.1f, .09f) })
            {
                set[icing].RCylinder(cake + Vector3.up * (cy - isl), rad, h, 16, true);
                set[gold].RLathe(cake + Vector3.up * (cy - isl), new[] { new Vector2(rad + .004f, 0f), new Vector2(rad + .004f, .015f) }, 16, false);
                cy += h;
            }
            set[gold].RBox(new Vector3(cake.x, cy + .06f, cake.z), new Vector3(.08f, .12f, .01f));
            var tub = new Vector3(10.65f, isl, 74.3f);
            set[chrome()].RLathe(tub, new[] { new Vector2(.16f, 0f), new Vector2(.2f, .2f), new Vector2(.19f, .2f) }, 12, false);
            set[Mat("Ice", new Color(.8f, .85f, .9f), .9f)].FaceDisc(tub + Vector3.up * .16f, .18f, 12, Vector3.up);
            for (int k = 0; k < 3; k++)
            {
                var b = tub + new Vector3(-.07f + k * .07f, .05f, (k % 2) * .05f - .02f);
                set[Mat("ChampagneGreen", new Color(.06f, .14f, .08f), .9f)].RCylinder(b, .038f, .3f, 6);
                set[gold].RCylinder(b + Vector3.up * .3f, .016f, .07f, 6);
            }
            // The back counter: a coffee machine, a stack of pizza boxes, a microwave.
            RangerAndWestPropShapes.Append(set[blackPaint], LodgeKitchenAndRoomPropShapes.CoffeeMakerBlack(bench));
            RangerAndWestPropShapes.Append(set[glass], LodgeKitchenAndRoomPropShapes.CoffeeCarafeGlass(bench));
            for (int k = 0; k < 4; k++)
                set[cardboard].Bevel(new Vector3(9.35f, bench + .025f + k * .052f, 77.38f), new Vector3(.42f, .05f, .42f), Quaternion.Euler(0f, (k * 7) % 11 - 5f, 0f), .006f);
            RangerAndWestPropShapes.Append(set[whitePaint], LodgeKitchenAndRoomPropShapes.MicrowaveWhite(bench));
            set[glass].RBox(new Vector3(12.39f, bench + .15f, 77.235f), new Vector3(.3f, .2f, .005f));
            set[glowScreen].RBox(new Vector3(12.63f, bench + .22f, 77.235f), new Vector3(.07f, .03f, .004f));
            // Open shelves on the great-room wall: plates, jars, mugs.
            float shelfX = 7.07f;
            foreach (float y in new[] { S(1.45f), S(1.85f) })
            {
                set[planks].RBox(new Vector3(shelfX + .13f, y, 75.9f), new Vector3(.26f, .035f, 3.2f));
                foreach (float z in new[] { 74.6f, 77.2f }) set[iron].RBox(new Vector3(shelfX + .06f, y - .07f, z), new Vector3(.12f, .12f, .02f));
            }
            for (int k = 0; k < 6; k++) set[cream].RCylinder(new Vector3(shelfX + .14f, S(1.47f) + k * .016f, 74.75f), .11f, .012f, 12);
            for (int k = 0; k < 5; k++)
            {
                var j = new Vector3(shelfX + .13f, S(1.47f), 75.55f + k * .22f);
                set[glass].RCylinder(j, .055f, .16f, 8);
                set[Mat("JarContents", new Color(.5f, .32f, .12f), .3f)].RCylinder(j + Vector3.up * .005f, .05f, .09f + (k % 3) * .02f, 8);
                set[iron].RCylinder(j + Vector3.up * .16f, .057f, .02f, 8);
            }
            for (int k = 0; k < 4; k++) set[k % 2 == 0 ? cream : Mat("MugRed", new Color(.45f, .06f, .05f), .5f)].RCylinder(new Vector3(shelfX + .13f, S(1.87f), 75.0f + k * .3f), .045f, .1f, 8);
            // Pendants over the island.
            foreach (float x in new[] { 9.4f, 10.7f })
            {
                var p = new Vector3(x, S(2.35f), 74.5f);
                set[iron].RCylinder(p, .006f, top - p.y, 4);
                set[blackPaint].RLathe(p + Vector3.down * .2f, new[] { new Vector2(.2f, 0f), new Vector2(.06f, .2f), new Vector2(.03f, .22f) }, 12, false);
                set[glowWarm].RBox(p + Vector3.down * .16f, new Vector3(.06f, .07f, .06f));
            }
            // The fridge's french doors, handles and magnets; a bin by the back counter; a runner along the sink side.
            set[blackPaint].RBox(new Vector3(7.75f, S(1.05f), 70.077f), new Vector3(.006f, 1.9f, .004f));
            set[blackPaint].RBox(new Vector3(7.75f, S(.62f), 70.077f), new Vector3(.78f, .006f, .004f));
            foreach (float x in new[] { 7.7f, 7.8f }) Tube(set[chrome()], new Vector3(x, S(.9f), 70.12f), new Vector3(x, S(1.6f), 70.12f), .012f, 5);
            for (int k = 0; k < 4; k++) set[new[] { glowRed, gold, cream, rugRed }[k]].RBox(new Vector3(7.45f + (k % 2) * .14f, S(1.45f) + (k / 2) * .16f, 70.08f), new Vector3(.08f, k == 2 ? .12f : .05f, .008f));
            var bin = new Vector3(7.5f, floor, 77.5f);
            set[steel].RCylinder(bin, .19f, .62f, 12);
            set[blackPaint].RCylinder(bin + Vector3.up * .62f, .195f, .03f, 12);
            boxes.Add((bin + Vector3.up * .32f, new Vector3(.4f, .65f, .4f), Quaternion.identity));
            set[Mat("KitchenRunner", new Color(.25f, .16f, .1f), .05f, 0f, Tex(WpTex + "Carpet001", "_Color"), null)].Rug(12.15f, 73.9f, 12.95f, 76.9f, floor);

            // ---------------------------------------------------------------- the bunk room
            var pillow = Mat("Pillow", new Color(.86f, .84f, .78f), .1f);
            foreach (float y in new[] { .35f, 1.55f })
            {
                set[pillow].Soft(new Vector3(13.25f, S(y + .27f), 80.95f), new Vector3(.62f, .12f, .36f), .055f, .025f);
                set[pillow].Soft(new Vector3(12.2f, S(y + .27f), 83.75f), new Vector3(.36f, .12f, .62f), .055f, .025f);
            }
            RangerAndWestPropShapes.Append(set[Mat("DuffelNavy", new Color(.08f, .1f, .2f), .35f)], LodgePropShapes.BunkRoomDuffelBag(floor));
            set[Mat("SneakerWhite", new Color(.85f, .85f, .82f), .3f)].Soft(new Vector3(12.45f, S(.05f), 79.9f), new Vector3(.11f, .1f, .28f), Quaternion.Euler(0f, 8f, 0f), .035f, .01f);
            set[Mat("SneakerWhite", new Color(.85f, .85f, .82f), .3f)].Soft(new Vector3(12.3f, S(.05f), 79.85f), new Vector3(.11f, .1f, .28f), Quaternion.Euler(0f, -5f, 0f), .035f, .01f);
            // A footlocker at the foot of the east bunk.
            var locker = new Vector3(13.2f, floor, 78.82f);
            RangerAndWestPropShapes.Append(set[Mat("FootlockerGreen", new Color(.16f, .22f, .14f), .4f)], LodgeKitchenAndRoomPropShapes.BunkRoomFootlockerGreen(floor));
            RangerAndWestPropShapes.Append(set[brass], LodgeKitchenAndRoomPropShapes.BunkRoomFootlockerBrass(floor));
            boxes.Add((locker + Vector3.up * .22f, new Vector3(.8f, .44f, .44f), Quaternion.identity));
            // A nightstand in the north-east corner with a lamp and a paperback.
            var stand = new Vector3(13.15f, floor, 84.25f);
            set[planks].Bevel(stand + Vector3.up * .28f, new Vector3(.45f, .56f, .4f), Quaternion.identity, .015f);
            set[chrome()].RBox(stand + new Vector3(0f, .42f, -.205f), new Vector3(.1f, .015f, .015f));
            set[brass].RCylinder(stand + Vector3.up * .56f, .06f, .02f, 8);
            set[brass].RCylinder(stand + Vector3.up * .58f, .01f, .22f, 5);
            set[Mat("LampShade", new Color(.85f, .75f, .58f), .2f, 0f, null, null, new Color(.55f, .38f, .18f))].RLathe(stand + Vector3.up * .74f, new[] { new Vector2(.13f, 0f), new Vector2(.09f, .16f) }, 12, false, false);
            set[glowWarm].RBox(stand + Vector3.up * .8f, new Vector3(.04f, .05f, .04f));
            set[Mat("BookRed", new Color(.35f, .06f, .05f), .3f)].RBox(stand + new Vector3(-.1f, .575f, .05f), new Vector3(.12f, .025f, .18f), Quaternion.Euler(0f, 20f, 0f));
            boxes.Add((stand + Vector3.up * .3f, new Vector3(.45f, .6f, .4f), Quaternion.identity));
            // A braided rag rug: an oval of narrow, muted bands (wide high-contrast rings read as a dartboard), woven texture.
            var rugC = new Vector3(7.4f, S(.01f), 81.7f);
            var rings = new[] { Flint(Mat("RagRugRust", new Color(.34f, .21f, .15f), .05f), "Fabric076", albedo: false, tiling: 6f, normalScale: .8f),
                Flint(Mat("RagRugCream", new Color(.42f, .37f, .3f), .05f), "Fabric076", albedo: false, tiling: 6f, normalScale: .8f),
                Flint(Mat("RagRugBlue", new Color(.25f, .27f, .31f), .05f), "Fabric076", albedo: false, tiling: 6f, normalScale: .8f) };
            for (int k = 0; k < 13; k++)
            {
                float a = 1.38f - k * .1f, b = a * .7f, y = k * .0012f; var g = set[rings[new[] { 0, 1, 2, 1 }[k % 4]]];
                for (int i = 0; i < 36; i++)
                {
                    float t0 = i / 36f * Mathf.PI * 2f, t1 = (i + 1) / 36f * Mathf.PI * 2f;
                    g.Tri(rugC + Vector3.up * y, rugC + new Vector3(Mathf.Cos(t0) * a, y, Mathf.Sin(t0) * b), rugC + new Vector3(Mathf.Cos(t1) * a, y, Mathf.Sin(t1) * b), Vector3.up);
                }
            }
            // The writer's desk under the north window: a laptop open on a half-written verse, a notebook, a mug, crumpled pages.
            var desk = new Vector3(9.7f, floor, 84.38f);
            Table(set, boxes, desk, new Vector2(1.3f, .55f), .76f, planks, logEnd);
            float dy = S(.76f);
            RangerAndWestPropShapes.Append(set[steel], LodgeKitchenAndRoomPropShapes.BunkRoomLaptopSteel(dy));
            set[glowScreen].RBox(new Vector3(9.7f, dy + .13f, 84.422f), new Vector3(.31f, .2f, .004f), Quaternion.Euler(-12f, 0f, 0f));
            set[cream].RBox(new Vector3(9.25f, dy + .006f, 84.3f), new Vector3(.2f, .012f, .28f), Quaternion.Euler(0f, -12f, 0f));
            Tube(set[gold], new Vector3(9.2f, dy + .016f, 84.22f), new Vector3(9.28f, dy + .016f, 84.36f), .005f, 4);
            set[Mat("MugRed", new Color(.45f, .06f, .05f), .5f)].RCylinder(new Vector3(10.2f, dy, 84.25f), .045f, .1f, 8);
            var paper = Mat("CrumpledPaper", new Color(.88f, .87f, .82f), .2f);
            foreach (var p in new[] { new Vector3(10.05f, dy + .035f, 84.5f), new Vector3(9.3f, S(.04f), 83.85f), new Vector3(8.9f, S(.04f), 84.2f), new Vector3(10.25f, S(.04f), 83.7f) })
                set[paper].RBlob(p, new Vector3(.045f, .04f, .045f), 3, 6);
            // A plain chair pulled out from the desk.
            var chair = new Vector3(9.7f, floor, 83.72f);
            WoodChair(set, boxes, chair, 10f);
            // A corkboard of hook ideas on the north wall, red pins.
            float wallN = 84.68f - .02f;
            set[Flint(Mat("Cork", new Color(.9f, .82f, .72f), .1f), "AIGenCork001", tiling: 3f)].RBox(new Vector3(7.6f, S(1.7f), wallN), new Vector3(1.3f, .8f, .03f));
            set[frame].RBox(new Vector3(7.6f, S(1.7f), wallN + .003f), new Vector3(1.36f, .86f, .025f));
            for (int k = 0; k < 6; k++)
            {
                var at = new Vector3(7.12f + (k % 3) * .45f + (k * 37 % 7) * .01f, S(1.86f) - (k / 3) * .34f, wallN - .02f);
                set[cream].RBox(at, new Vector3(.26f, .3f, .003f), Quaternion.Euler(0f, 0f, (k * 23 % 9) - 4f));
                set[glowRed].RCylinder(at + new Vector3(0f, .12f, -.004f), .01f, .01f, 5);
            }
            set[signBoard].RBox(new Vector3(7.6f, S(2.24f), wallN + .002f), new Vector3(.92f, .2f, .03f));
            set[brass].RBox(new Vector3(7.6f, S(2.345f), wallN - .006f), new Vector3(.94f, .018f, .035f));
            SignText(house, "HOOK IDEAS", new Vector3(7.6f, S(2.24f), wallN - .018f), 0f, .018f, new Color(.96f, .86f, .58f));
            // Coat hooks on the west wall with two jackets and a cap.
            float wallW = 3.07f;
            set[planks].RBox(new Vector3(wallW + .02f, S(1.75f), 82.6f), new Vector3(.03f, .1f, 1.3f));
            for (int k = 0; k < 3; k++) Tube(set[iron], new Vector3(wallW + .03f, S(1.73f), 82.1f + k * .5f), new Vector3(wallW + .12f, S(1.78f), 82.1f + k * .5f), .01f, 4);
            RangerAndWestPropShapes.Append(set[Mat("JacketBlack", new Color(.04f, .04f, .05f), .4f)], LodgePropShapes.BunkRoomJacket(floor, 1.38f, 82.1f));
            RangerAndWestPropShapes.Append(set[Mat("JacketVarsity", new Color(.4f, .07f, .08f), .3f)], LodgePropShapes.BunkRoomJacket(floor, 1.4f, 82.6f));
            set[blackPaint].RBlob(new Vector3(wallW + .14f, S(1.72f), 83.1f), new Vector3(.09f, .06f, .1f), 3, 8);
            // A guitar case leaning in the corner by the desk.
            var gcase = new Vector3(8.6f, floor, 84.48f);
            var lean = Quaternion.Euler(-10f, 0f, 6f);
            RangerAndWestPropShapes.Append(set[Mat("GuitarCase", new Color(.06f, .06f, .065f), .5f)], LodgePropShapes.BunkRoomGuitarCase(floor));
            set[chrome()].RBox(gcase + lean * new Vector3(0f, .6f, -.07f), new Vector3(.12f, .02f, .02f), lean);
            boxes.Add((gcase + Vector3.up * .5f, new Vector3(.42f, 1f, .2f), Quaternion.identity));
            // Barn dome shade fixture and ceiling rose round the bunk room pendant so it no longer reads as a bare floating bulb.
            var bulb = new Vector3(8.5f, top - .6f, 81.5f);
            set[iron].RCylinder(new Vector3(8.5f, top - .04f, 81.5f), .07f, .03f, 10);
            set[iron].RCylinder(bulb + Vector3.up * .06f, .008f, .54f, 6);
            set[iron].RLathe(bulb + Vector3.up * .01f, new[] { new Vector2(.24f, -.03f), new Vector2(.18f, .04f), new Vector2(.05f, .11f), new Vector2(.03f, .13f) }, 14, false);
            set[glowWarm].RLathe(bulb - Vector3.up * .04f, new[] { new Vector2(.01f, 0f), new Vector2(.045f, .04f), new Vector2(.03f, .09f), new Vector2(.015f, .1f) }, 8);
            // Walnut bunk headboard rail panelling on the east wall behind the vertical bunk.
            set[walnutOr()].RBox(new Vector3(13.65f, S(1.1f), 80.3f), new Vector3(.04f, 1.5f, 2.25f));
        }
    }
}
#endif
