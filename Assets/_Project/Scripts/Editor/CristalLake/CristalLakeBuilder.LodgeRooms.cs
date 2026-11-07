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
            // Upper cabinets on the hall wall either side of the hood, door seams and pulls; seams on the base run below.
            float backZ = L.LodgeHallZ - .07f;
            foreach (var (xa, xb) in new[] { (8.3f, 9.9f), (11.3f, 12.9f) })
            {
                set[sage].Bevel(new Vector3((xa + xb) * .5f, S(1.9f), backZ - .17f), new Vector3(xb - xa, .7f, .34f), Quaternion.identity, .015f);
                for (float x = xa; x <= xb + .01f; x += .4f)
                {
                    set[blackPaint].Box(new Vector3(x, S(1.9f), backZ - .342f), new Vector3(.008f, .66f, .004f));
                    if (x + .2f < xb) set[chrome()].Box(new Vector3(x + .2f + (Mathf.RoundToInt((x - xa) / .4f) % 2 == 0 ? .14f : -.14f), S(1.65f), backZ - .35f), new Vector3(.015f, .1f, .015f));
                }
            }
            for (float x = 8.6f; x < 12.9f; x += .5f)
            {
                if (Mathf.Abs(x - 10.6f) < .5f) continue;   // the range
                set[blackPaint].Box(new Vector3(x, S(.45f), 77.035f), new Vector3(.008f, .78f, .004f));
                set[chrome()].Box(new Vector3(x + .25f, S(.78f), 77.02f), new Vector3(.12f, .015f, .015f));
            }
            // The range: a black enamel body, four burners under cast grates, the oven door with a window, knobs, a pot.
            var range = new Vector3(10.6f, floor, 77.34f);
            set[blackPaint].Bevel(range + Vector3.up * .46f, new Vector3(.78f, .92f, .66f), Quaternion.identity, .015f);
            set[glass].Box(range + new Vector3(0f, .42f, -.335f), new Vector3(.5f, .26f, .01f));
            Tube(set[chrome()], range + new Vector3(-.3f, .66f, -.37f), range + new Vector3(.3f, .66f, -.37f), .012f, 5);
            for (int k = 0; k < 4; k++) set[chrome()].Cylinder(range + new Vector3(-.27f + k * .18f, .82f, -.34f), .02f, .02f, 6);
            foreach (var (bx, bz) in new[] { (-.2f, -.15f), (.2f, -.15f), (-.2f, .15f), (.2f, .15f) })
            {
                set[iron].Cylinder(range + new Vector3(bx, .925f, bz), .09f, .01f, 10);
                set[iron].Box(range + new Vector3(bx, .945f, bz), new Vector3(.24f, .012f, .02f));
                set[iron].Box(range + new Vector3(bx, .945f, bz), new Vector3(.02f, .012f, .24f));
            }
            set[steel].Lathe(range + new Vector3(-.2f, .95f, .15f), new[] { new Vector2(.12f, 0f), new Vector2(.13f, .17f), new Vector2(.125f, .17f) }, 12, false);
            set[steel].Lathe(range + new Vector3(-.2f, 1.12f, .15f), new[] { new Vector2(.135f, 0f), new Vector2(.05f, .04f), new Vector2(.02f, .07f) }, 12);
            // The hood and its flue up to the ceiling, a warm strip light under it.
            set[steel].Bevel(new Vector3(10.6f, S(1.78f), backZ - .26f), new Vector3(.9f, .14f, .52f), Quaternion.identity, .02f);
            set[steel].Box(new Vector3(10.6f, S(1.98f), backZ - .2f), new Vector3(.6f, .26f, .4f));
            set[steel].Box(new Vector3(10.6f, (S(2.1f) + top) * .5f, backZ - .16f), new Vector3(.32f, top - S(2.1f), .3f));
            set[glowWarm].Box(new Vector3(10.6f, S(1.705f), backZ - .3f), new Vector3(.5f, .01f, .06f));
            // The sink under the east window: a steel basin let into the counter, a gooseneck tap.
            var sink = new Vector3(13.37f, bench, 75.9f);
            set[steel].Box(sink + Vector3.up * .004f, new Vector3(.5f, .008f, .7f));
            set[Mat("SinkBasin", new Color(.25f, .26f, .27f), .8f, .7f)].Box(sink + Vector3.up * .006f, new Vector3(.4f, .004f, .56f));
            set[chrome()].Cylinder(sink + new Vector3(.2f, 0f, 0f), .02f, .3f, 6);
            Tube(set[chrome()], sink + new Vector3(.2f, .3f, 0f), sink + new Vector3(.05f, .36f, 0f), .015f, 5);
            Tube(set[chrome()], sink + new Vector3(.05f, .36f, 0f), sink + new Vector3(-.02f, .24f, 0f), .015f, 5);
            // A knife block on the east counter with one slot empty; the missing knife stuck in the island's cutting board.
            var block = new Vector3(13.35f, bench, 74.05f);
            set[planks].Box(block + new Vector3(0f, .13f, 0f), new Vector3(.14f, .26f, .2f), Quaternion.Euler(0f, 0f, -18f));
            for (int k = 0; k < 4; k++)
                set[blackPaint].Box(block + new Vector3(-.05f, .3f, -.07f + k * .047f), new Vector3(.03f, .1f, .022f), Quaternion.Euler(0f, 0f, -18f));
            // The island: a cutting board with the knife in it, a three-tier cake, champagne on ice.
            float isl = bench;
            set[planks].Bevel(new Vector3(10.25f, isl + .015f, 74.65f), new Vector3(.5f, .03f, .32f), Quaternion.Euler(0f, 8f, 0f), .01f);
            set[blackPaint].Box(new Vector3(10.25f, isl + .1f, 74.65f), new Vector3(.025f, .1f, .03f), Quaternion.Euler(0f, 8f, 16f));
            set[chrome()].Box(new Vector3(10.23f, isl + .04f, 74.65f), new Vector3(.004f, .06f, .05f), Quaternion.Euler(0f, 8f, 16f));
            var cake = new Vector3(9.35f, isl, 74.45f);
            set[chrome()].Lathe(cake, new[] { new Vector2(.07f, 0f), new Vector2(.03f, .05f), new Vector2(.03f, .09f), new Vector2(.22f, .1f), new Vector2(.22f, .11f) }, 14);
            var icing = Mat("CakeIcing", new Color(.95f, .93f, .9f), .45f);
            float cy = isl + .11f;
            foreach (var (rad, h) in new[] { (.2f, .12f), (.15f, .1f), (.1f, .09f) })
            {
                set[icing].Cylinder(cake + Vector3.up * (cy - isl), rad, h, 16, true);
                set[gold].Lathe(cake + Vector3.up * (cy - isl), new[] { new Vector2(rad + .004f, 0f), new Vector2(rad + .004f, .015f) }, 16, false);
                cy += h;
            }
            set[gold].Box(new Vector3(cake.x, cy + .06f, cake.z), new Vector3(.08f, .12f, .01f));
            var tub = new Vector3(10.65f, isl, 74.3f);
            set[chrome()].Lathe(tub, new[] { new Vector2(.16f, 0f), new Vector2(.2f, .2f), new Vector2(.19f, .2f) }, 12, false);
            set[Mat("Ice", new Color(.8f, .85f, .9f), .9f)].Disc(tub + Vector3.up * .16f, .18f, 12, Vector3.up);
            for (int k = 0; k < 3; k++)
            {
                var b = tub + new Vector3(-.07f + k * .07f, .05f, (k % 2) * .05f - .02f);
                set[Mat("ChampagneGreen", new Color(.06f, .14f, .08f), .9f)].Cylinder(b, .038f, .3f, 6);
                set[gold].Cylinder(b + Vector3.up * .3f, .016f, .07f, 6);
            }
            // The back counter: a coffee machine, a stack of pizza boxes, a microwave.
            set[blackPaint].Bevel(new Vector3(8.55f, bench + .18f, 77.45f), new Vector3(.26f, .36f, .3f), Quaternion.identity, .02f);
            set[glass].Lathe(new Vector3(8.55f, bench, 77.36f), new[] { new Vector2(.06f, 0f), new Vector2(.07f, .1f), new Vector2(.05f, .14f) }, 10, false);
            for (int k = 0; k < 4; k++)
                set[cardboard].Bevel(new Vector3(9.35f, bench + .025f + k * .052f, 77.38f), new Vector3(.42f, .05f, .42f), Quaternion.Euler(0f, (k * 7) % 11 - 5f, 0f), .006f);
            set[whitePaint].Bevel(new Vector3(12.45f, bench + .15f, 77.42f), new Vector3(.5f, .3f, .36f), Quaternion.identity, .02f);
            set[glass].Box(new Vector3(12.39f, bench + .15f, 77.235f), new Vector3(.3f, .2f, .005f));
            set[glowScreen].Box(new Vector3(12.63f, bench + .22f, 77.235f), new Vector3(.07f, .03f, .004f));
            // Open shelves on the great-room wall: plates, jars, mugs.
            float shelfX = 7.07f;
            foreach (float y in new[] { S(1.45f), S(1.85f) })
            {
                set[planks].Box(new Vector3(shelfX + .13f, y, 75.9f), new Vector3(.26f, .035f, 3.2f));
                foreach (float z in new[] { 74.6f, 77.2f }) set[iron].Box(new Vector3(shelfX + .06f, y - .07f, z), new Vector3(.12f, .12f, .02f));
            }
            for (int k = 0; k < 6; k++) set[cream].Cylinder(new Vector3(shelfX + .14f, S(1.47f) + k * .016f, 74.75f), .11f, .012f, 12);
            for (int k = 0; k < 5; k++)
            {
                var j = new Vector3(shelfX + .13f, S(1.47f), 75.55f + k * .22f);
                set[glass].Cylinder(j, .055f, .16f, 8);
                set[Mat("JarContents", new Color(.5f, .32f, .12f), .3f)].Cylinder(j + Vector3.up * .005f, .05f, .09f + (k % 3) * .02f, 8);
                set[iron].Cylinder(j + Vector3.up * .16f, .057f, .02f, 8);
            }
            for (int k = 0; k < 4; k++) set[k % 2 == 0 ? cream : Mat("MugRed", new Color(.45f, .06f, .05f), .5f)].Cylinder(new Vector3(shelfX + .13f, S(1.87f), 75.0f + k * .3f), .045f, .1f, 8);
            // Pendants over the island.
            foreach (float x in new[] { 9.4f, 10.7f })
            {
                var p = new Vector3(x, S(2.35f), 74.5f);
                set[iron].Cylinder(p, .006f, top - p.y, 4);
                set[blackPaint].Lathe(p + Vector3.down * .2f, new[] { new Vector2(.2f, 0f), new Vector2(.06f, .2f), new Vector2(.03f, .22f) }, 12, false);
                set[glowWarm].Box(p + Vector3.down * .16f, new Vector3(.06f, .07f, .06f));
            }
            // The fridge's french doors, handles and magnets; a bin by the back counter; a runner along the sink side.
            set[blackPaint].Box(new Vector3(7.75f, S(1.05f), 70.077f), new Vector3(.006f, 1.9f, .004f));
            set[blackPaint].Box(new Vector3(7.75f, S(.62f), 70.077f), new Vector3(.78f, .006f, .004f));
            foreach (float x in new[] { 7.7f, 7.8f }) Tube(set[chrome()], new Vector3(x, S(.9f), 70.12f), new Vector3(x, S(1.6f), 70.12f), .012f, 5);
            for (int k = 0; k < 4; k++) set[new[] { glowRed, gold, cream, rugRed }[k]].Box(new Vector3(7.45f + (k % 2) * .14f, S(1.45f) + (k / 2) * .16f, 70.08f), new Vector3(.08f, k == 2 ? .12f : .05f, .008f));
            var bin = new Vector3(7.5f, floor, 77.5f);
            set[steel].Cylinder(bin, .19f, .62f, 12);
            set[blackPaint].Cylinder(bin + Vector3.up * .62f, .195f, .03f, 12);
            boxes.Add((bin + Vector3.up * .32f, new Vector3(.4f, .65f, .4f), Quaternion.identity));
            set[Mat("KitchenRunner", new Color(.25f, .16f, .1f), .05f, 0f, Tex(WpTex + "Carpet001", "_Color"), null)].Quad(
                new Vector3(12.15f, S(.012f), 73.9f), new Vector3(12.95f, S(.012f), 73.9f), new Vector3(12.95f, S(.012f), 76.9f), new Vector3(12.15f, S(.012f), 76.9f), Vector3.up);

            // ---------------------------------------------------------------- the bunk room
            var pillow = Mat("Pillow", new Color(.86f, .84f, .78f), .1f);
            foreach (float y in new[] { .35f, 1.55f })
            {
                set[pillow].Blob(new Vector3(13.25f, S(y + .28f), 80.95f), new Vector3(.32f, .07f, .18f), 3, 8);
                set[pillow].Blob(new Vector3(12.2f, S(y + .28f), 83.75f), new Vector3(.18f, .07f, .32f), 3, 8);
            }
            set[Mat("DuffelNavy", new Color(.08f, .1f, .2f), .35f)].Blob(new Vector3(13.2f, S(1.55f + .4f), 79.75f), new Vector3(.22f, .16f, .38f), 3, 10);
            set[Mat("SneakerWhite", new Color(.85f, .85f, .82f), .3f)].Bevel(new Vector3(12.45f, S(.05f), 79.9f), new Vector3(.11f, .1f, .28f), Quaternion.Euler(0f, 8f, 0f), .03f);
            set[Mat("SneakerWhite", new Color(.85f, .85f, .82f), .3f)].Bevel(new Vector3(12.3f, S(.05f), 79.85f), new Vector3(.11f, .1f, .28f), Quaternion.Euler(0f, -5f, 0f), .03f);
            // A footlocker at the foot of the east bunk.
            var locker = new Vector3(13.2f, floor, 78.82f);
            set[Mat("FootlockerGreen", new Color(.16f, .22f, .14f), .4f)].Bevel(locker + Vector3.up * .22f, new Vector3(.8f, .44f, .44f), Quaternion.identity, .02f);
            foreach (float x in new[] { -.3f, .3f }) set[brass].Box(locker + new Vector3(x, .22f, -.225f), new Vector3(.05f, .44f, .01f));
            set[brass].Box(locker + new Vector3(0f, .38f, -.226f), new Vector3(.08f, .06f, .01f));
            boxes.Add((locker + Vector3.up * .22f, new Vector3(.8f, .44f, .44f), Quaternion.identity));
            // A nightstand in the north-east corner with a lamp and a paperback.
            var stand = new Vector3(13.15f, floor, 84.25f);
            set[planks].Bevel(stand + Vector3.up * .28f, new Vector3(.45f, .56f, .4f), Quaternion.identity, .015f);
            set[chrome()].Box(stand + new Vector3(0f, .42f, -.205f), new Vector3(.1f, .015f, .015f));
            set[brass].Cylinder(stand + Vector3.up * .56f, .06f, .02f, 8);
            set[brass].Cylinder(stand + Vector3.up * .58f, .01f, .22f, 5);
            set[Mat("LampShade", new Color(.85f, .75f, .58f), .2f, 0f, null, null, new Color(.55f, .38f, .18f))].Lathe(stand + Vector3.up * .74f, new[] { new Vector2(.13f, 0f), new Vector2(.09f, .16f) }, 12, false, false);
            set[glowWarm].Box(stand + Vector3.up * .8f, new Vector3(.04f, .05f, .04f));
            set[Mat("BookRed", new Color(.35f, .06f, .05f), .3f)].Box(stand + new Vector3(-.1f, .575f, .05f), new Vector3(.12f, .025f, .18f), Quaternion.Euler(0f, 20f, 0f));
            boxes.Add((stand + Vector3.up * .3f, new Vector3(.45f, .6f, .4f), Quaternion.identity));
            // A braided rag rug in rings.
            var rugC = new Vector3(7.4f, S(.01f), 81.7f);
            var rings = new[] { Mat("RagRugRust", new Color(.36f, .2f, .13f), .05f), Mat("RagRugCream", new Color(.52f, .46f, .36f), .05f), Mat("RagRugBlue", new Color(.22f, .25f, .32f), .05f) };
            for (int k = 0; k < 9; k++) set[rings[(k * 2) % 3]].Disc(rugC + Vector3.up * (k * .0015f), 1.35f - k * .145f, 24, Vector3.up);
            // The writer's desk under the north window: a laptop open on a half-written verse, a notebook, a mug, crumpled pages.
            var desk = new Vector3(9.7f, floor, 84.38f);
            Table(set, boxes, desk, new Vector2(1.3f, .55f), .76f, planks, logEnd);
            float dy = S(.76f);
            set[steel].Box(new Vector3(9.7f, dy + .01f, 84.3f), new Vector3(.34f, .02f, .24f));
            set[steel].Box(new Vector3(9.7f, dy + .13f, 84.43f), new Vector3(.34f, .23f, .012f), Quaternion.Euler(-12f, 0f, 0f));
            set[glowScreen].Box(new Vector3(9.7f, dy + .13f, 84.422f), new Vector3(.31f, .2f, .004f), Quaternion.Euler(-12f, 0f, 0f));
            set[cream].Box(new Vector3(9.25f, dy + .006f, 84.3f), new Vector3(.2f, .012f, .28f), Quaternion.Euler(0f, -12f, 0f));
            Tube(set[gold], new Vector3(9.2f, dy + .016f, 84.22f), new Vector3(9.28f, dy + .016f, 84.36f), .005f, 4);
            set[Mat("MugRed", new Color(.45f, .06f, .05f), .5f)].Cylinder(new Vector3(10.2f, dy, 84.25f), .045f, .1f, 8);
            var paper = Mat("CrumpledPaper", new Color(.88f, .87f, .82f), .2f);
            foreach (var p in new[] { new Vector3(10.05f, dy + .035f, 84.5f), new Vector3(9.3f, S(.04f), 83.85f), new Vector3(8.9f, S(.04f), 84.2f), new Vector3(10.25f, S(.04f), 83.7f) })
                set[paper].Blob(p, new Vector3(.045f, .04f, .045f), 3, 6);
            // A plain chair pulled out from the desk.
            var chair = new Vector3(9.7f, floor, 83.72f);
            set[planks].Box(chair + Vector3.up * .45f, new Vector3(.42f, .04f, .4f), Quaternion.Euler(0f, 10f, 0f));
            foreach (int sx in new[] { -1, 1 }) foreach (int sz in new[] { -1, 1 }) set[logEnd].Box(chair + Quaternion.Euler(0f, 10f, 0f) * new Vector3(sx * .18f, .22f, sz * .17f), new Vector3(.035f, .45f, .035f), Quaternion.Euler(0f, 10f, 0f));
            set[planks].Box(chair + Quaternion.Euler(0f, 10f, 0f) * new Vector3(0f, .75f, -.19f), new Vector3(.42f, .5f, .03f), Quaternion.Euler(0f, 10f, 0f));
            boxes.Add((chair + Vector3.up * .45f, new Vector3(.45f, .9f, .45f), Quaternion.Euler(0f, 10f, 0f)));
            // A corkboard of hook ideas on the north wall, red pins.
            float wallN = 84.68f - .02f;
            set[Flint(Mat("Cork", new Color(.9f, .82f, .72f), .1f), "AIGenCork001", tiling: 3f)].Box(new Vector3(7.6f, S(1.7f), wallN), new Vector3(1.3f, .8f, .03f));
            set[frame].Box(new Vector3(7.6f, S(1.7f), wallN + .003f), new Vector3(1.36f, .86f, .025f));
            for (int k = 0; k < 6; k++)
            {
                var at = new Vector3(7.12f + (k % 3) * .45f + (k * 37 % 7) * .01f, S(1.86f) - (k / 3) * .34f, wallN - .02f);
                set[cream].Box(at, new Vector3(.26f, .3f, .003f), Quaternion.Euler(0f, 0f, (k * 23 % 9) - 4f));
                set[glowRed].Cylinder(at + new Vector3(0f, .12f, -.004f), .01f, .01f, 5);
            }
            SignText(house, "HOOK IDEAS", new Vector3(7.6f, S(2.2f), wallN - .03f), 180f, .022f, new Color(.95f, .9f, .8f));
            // Coat hooks on the west wall with two jackets and a cap.
            float wallW = 3.07f;
            set[planks].Box(new Vector3(wallW + .02f, S(1.75f), 82.6f), new Vector3(.03f, .1f, 1.3f));
            for (int k = 0; k < 3; k++) Tube(set[iron], new Vector3(wallW + .03f, S(1.73f), 82.1f + k * .5f), new Vector3(wallW + .12f, S(1.78f), 82.1f + k * .5f), .01f, 4);
            set[Mat("JacketBlack", new Color(.04f, .04f, .05f), .4f)].Blob(new Vector3(wallW + .14f, S(1.38f), 82.1f), new Vector3(.12f, .38f, .22f), 3, 8);
            set[Mat("JacketVarsity", new Color(.4f, .07f, .08f), .3f)].Blob(new Vector3(wallW + .14f, S(1.4f), 82.6f), new Vector3(.12f, .36f, .22f), 3, 8);
            set[blackPaint].Blob(new Vector3(wallW + .14f, S(1.72f), 83.1f), new Vector3(.09f, .06f, .1f), 3, 8);
            // A guitar case leaning in the corner by the desk.
            var gcase = new Vector3(8.6f, floor, 84.48f);
            var lean = Quaternion.Euler(-10f, 0f, 6f);
            set[Mat("GuitarCase", new Color(.06f, .06f, .065f), .5f)].Bevel(gcase + lean * new Vector3(0f, .32f, 0f), new Vector3(.4f, .62f, .13f), lean, .06f);
            set[Mat("GuitarCase", new Color(.06f, .06f, .065f), .5f)].Bevel(gcase + lean * new Vector3(0f, .85f, 0f), new Vector3(.18f, .5f, .1f), lean, .04f);
            set[chrome()].Box(gcase + lean * new Vector3(0f, .6f, -.07f), new Vector3(.12f, .02f, .02f), lean);
            boxes.Add((gcase + Vector3.up * .5f, new Vector3(.42f, 1f, .2f), Quaternion.identity));
            // A bare bulb on a cord over the room (the room's light hangs here).
            var bulb = new Vector3(8.5f, top - .6f, 81.5f);
            set[iron].Cylinder(bulb + Vector3.up * .06f, .005f, .54f, 4);
            set[glowWarm].Lathe(bulb - Vector3.up * .04f, new[] { new Vector2(.01f, 0f), new Vector2(.045f, .04f), new Vector2(.03f, .09f), new Vector2(.015f, .1f) }, 8);
        }
    }
}
#endif
