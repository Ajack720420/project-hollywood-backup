#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;
using L = ProjectHollywood.Gameplay.FreakwoodHillsLayout;

namespace ProjectHollywood.Editor.FreakwoodHills
{
    // 2026-11-04: the four open shops' back rooms (x 48..56) were empty grey boxes with a block for a desk and a block for shelves.
    // StockroomDressing fits one out: steel racks with cartons, staff lockers, a real desk with a chair and laptop, pallets, a water
    // cooler, a whiteboard and clock, an exit sign and extinguisher by the alley door, strip lights, and (the jeweller's) a vault door
    // on the safe room. The callers keep the old desk and shelf collision boxes; the new pieces add their own.
    public static partial class FreakwoodHillsBuilder
    {
        static Material Cardboard => Mat("Cardboard", new Color(.6f, .45f, .28f), .12f);
        static Material PackTape => Mat("PackTape", new Color(.78f, .66f, .42f), .3f);
        static Material RackBlue => Mat("RackBlue", new Color(.14f, .26f, .46f), .4f, .5f);
        static Material LockerGrey => Mat("LockerGrey", new Color(.42f, .46f, .5f), .45f, .4f);

        /// <summary>A cardboard carton at c (its centre) with a strip of tape across the top.</summary>
        static void Carton(GeoSet set, Vector3 c, Vector3 size, float yaw = 0f)
        {
            var rot = Quaternion.Euler(0, yaw, 0);
            set[Cardboard].Bevel(c, size, rot, .012f);
            set[PackTape].Box(c + Vector3.up * (size.y * .5f + .001f), new Vector3(size.x * .16f, .003f, size.z * .98f), rot);
        }

        /// <summary>
        /// A steel rack at foot (centre of its base on the floor) of `length` along z and .6 deep: four uprights, five shelves and
        /// cartons of mixed sizes on the lower ones. No collision of its own (the caller adds its box).
        /// </summary>
        static void SteelRack(GeoSet set, Vector3 foot, float length, int seed)
        {
            float h = 2.2f;
            foreach (int a in new[] { -1, 1 }) foreach (int b in new[] { -1, 1 })
                set[RackBlue].Box(foot + new Vector3(a * .28f, h * .5f, b * (length * .5f - .03f)), new Vector3(.05f, h, .05f));
            for (int s = 0; s < 5; s++)
            {
                float y = .15f + s * .5f;
                set[Silver].Box(foot + new Vector3(0f, y, 0f), new Vector3(.58f, .03f, length - .04f));
                if (s > 3) continue;
                int boxes = Mathf.RoundToInt(length / .62f);
                for (int k = 0; k < boxes; k++)
                {
                    float u = (k + .5f) / boxes * (length - .1f) - (length - .1f) * .5f;
                    float hh = .22f + ((seed + k * 3 + s * 5) % 4) * .06f, ww = .5f - ((seed + k) % 3) * .05f;
                    Carton(set, foot + new Vector3(0f, y + .015f + hh * .5f, u), new Vector3(ww, hh, length / boxes - .06f), ((seed + k) % 5 - 2) * 3f);
                }
            }
        }

        static void Pallet(GeoSet set, Vector3 foot, int stack, int seed)
        {
            var wood = Mat("PalletWood", new Color(.55f, .4f, .24f), .1f);
            foreach (float x in new[] { -.5f, 0f, .5f }) set[wood].Box(foot + new Vector3(x, .06f, 0f), new Vector3(.1f, .12f, 1.2f));
            for (int k = 0; k < 6; k++) set[wood].Box(foot + new Vector3(0f, .135f, -.55f + k * .22f), new Vector3(1.2f, .03f, .14f));
            for (int s = 0; s < stack; s++)
                for (int a = 0; a < 2; a++)
                    for (int b = 0; b < 2; b++)
                        Carton(set, foot + new Vector3(-.29f + a * .58f, .15f + .2f + s * .4f, -.29f + b * .58f), new Vector3(.54f, .38f, .54f), ((seed + a + b * 2 + s) % 4 - 1.5f) * 2f);
        }

        /// <summary>The whole stockroom for open shop i (an index into FreakwoodHillsLayout.Shops).</summary>
        static void StockroomDressing(GeoSet set, List<(Vector3, Vector3, Quaternion)> boxes, Transform root, int i)
        {
            var (name, sz0, sz1, _) = L.Shops[i];
            float zc = (sz0 + sz1) * .5f;
            // The old shelf block (x 55.2, sz0 + 3, 3 long) becomes a rack, and two more join it; one on the north side too.
            SteelRack(set, new Vector3(55.2f, 0f, sz0 + 3f), 3f, i);
            SteelRack(set, new Vector3(55.2f, 0f, sz0 + 6.2f), 2.4f, i + 2);
            boxes.Add((new Vector3(55.2f, 1.1f, sz0 + 6.2f), new Vector3(.6f, 2.2f, 2.4f), Quaternion.identity));
            SteelRack(set, new Vector3(55.2f, 0f, sz1 - 3f), 3f, i + 4);
            boxes.Add((new Vector3(55.2f, 1.1f, sz1 - 3f), new Vector3(.6f, 2.2f, 3f), Quaternion.identity));
            // Staff lockers along the south party wall: five, with vents, number plates and handles.
            for (int k = 0; k < 5; k++)
            {
                var at = new Vector3(50.4f + k * .5f, 0f, sz0 + .5f);
                set[LockerGrey].Bevel(at + Vector3.up * .95f, new Vector3(.48f, 1.9f, .5f), Quaternion.identity, .01f);
                set[blackPaint].Box(at + new Vector3(0f, 1.62f, .252f), new Vector3(.3f, .12f, .006f));
                set[blackPaint].Box(at + new Vector3(0f, 1.0f, .252f), new Vector3(.006f, 1.5f, .006f) * 1f);
                set[Silver].Box(at + new Vector3(.12f, 1.0f, .262f), new Vector3(.02f, .12f, .02f));
            }
            boxes.Add((new Vector3(51.4f, .95f, sz0 + .5f), new Vector3(2.5f, 1.9f, .5f), Quaternion.identity));
            // The desk (the caller's 1.8 x .8 x .9 box at x 53.2, zc - 1.5): a top, a drawer pedestal, a modesty panel, a chair, a laptop.
            var desk = new Vector3(53.2f, 0f, zc - 1.5f);
            set[doorWood].Bevel(desk + Vector3.up * .77f, new Vector3(1.8f, .05f, .9f), Quaternion.identity, .012f);
            set[doorWood].Bevel(desk + new Vector3(-.65f, .37f, 0f), new Vector3(.5f, .74f, .84f), Quaternion.identity, .01f);
            set[doorWood].Box(desk + new Vector3(.4f, .37f, .38f), new Vector3(.9f, .7f, .03f));
            for (int d = 0; d < 3; d++)
            {
                set[blackPaint].Box(desk + new Vector3(-.65f, .15f + d * .23f, -.421f), new Vector3(.44f, .006f, .004f));
                set[Silver].Box(desk + new Vector3(-.65f, .22f + d * .23f, -.428f), new Vector3(.14f, .018f, .018f));
            }
            DeskChair(set, desk + new Vector3(.2f, 0f, -.95f), Vector3.forward, Mat("StockroomChair", new Color(.1f, .1f, .12f), .3f));
            set[Silver].Bevel(desk + new Vector3(.2f, .81f, .02f), new Vector3(.34f, .015f, .24f), Quaternion.identity, .006f);
            set[blackPaint].Bevel(desk + new Vector3(.2f, .92f, .13f), new Vector3(.34f, .21f, .01f), Quaternion.Euler(-16f, 0, 0), .004f);
            set[screenGlow].Box(desk + new Vector3(.2f, .92f, .122f), new Vector3(.3f, .17f, .004f), Quaternion.Euler(-16f, 0, 0));
            set[Cream].Box(desk + new Vector3(-.2f, .8f, -.05f), new Vector3(.22f, .02f, .3f), Quaternion.Euler(0, 12f, 0));
            set[Porcelain].Lathe(desk + new Vector3(.62f, .795f, -.2f), new[] { new Vector2(.035f, 0f), new Vector2(.04f, .09f), new Vector2(.036f, .09f) }, 8, false, true);
            BankersLamp(set, desk + new Vector3(.7f, .795f, .3f), Vector3.back);
            // Pallets of cartons and a filing cabinet and a water cooler.
            Pallet(set, new Vector3(51.2f, 0f, zc + 6.8f), 3, i);   // (clear of the deal table's booth at x 52, zc + 4.5)
            boxes.Add((new Vector3(51.2f, .8f, zc + 6.8f), new Vector3(1.2f, 1.6f, 1.2f), Quaternion.identity));
            Pallet(set, new Vector3(50.6f, 0f, zc - 5.6f), 2, i + 1);
            boxes.Add((new Vector3(50.6f, .5f, zc - 5.6f), new Vector3(1.2f, 1f, 1.2f), Quaternion.identity));
            var cabinet = new Vector3(48.5f, 0f, zc + 5.2f);
            set[LockerGrey].Bevel(cabinet + Vector3.up * .66f, new Vector3(.5f, 1.32f, .6f), Quaternion.identity, .012f);
            for (int d = 0; d < 4; d++)
            {
                set[blackPaint].Box(cabinet + new Vector3(.254f, .2f + d * .3f, 0f), new Vector3(.006f, .005f, .5f));
                set[Silver].Box(cabinet + new Vector3(.262f, .3f + d * .3f, 0f), new Vector3(.02f, .02f, .16f));
            }
            boxes.Add((cabinet + Vector3.up * .66f, new Vector3(.5f, 1.32f, .6f), Quaternion.identity));
            var cooler = new Vector3(48.5f, 0f, zc + 6.4f);
            set[Porcelain].Bevel(cooler + Vector3.up * .5f, new Vector3(.34f, 1f, .34f), Quaternion.identity, .03f);
            set[Mat("WaterBlue", new Color(.5f, .75f, .95f, .6f), .9f)].Lathe(cooler + Vector3.up * 1.0f, new[] { new Vector2(.12f, 0f), new Vector2(.14f, .12f), new Vector2(.12f, .3f), new Vector2(.05f, .36f) }, 12, true, false);
            set[blackPaint].Box(cooler + new Vector3(.18f, .78f, 0f), new Vector3(.02f, .06f, .08f));
            boxes.Add((cooler + Vector3.up * .7f, new Vector3(.38f, 1.4f, .38f), Quaternion.identity));
            // The west partition (x 48.1, facing east): a whiteboard with a frame and a clock above the filing cabinet.
            set[whitePaint].Bevel(new Vector3(48.14f, 1.9f, zc + 2.6f), new Vector3(.03f, 1.1f, 1.9f), Quaternion.identity, .006f);
            set[Silver].Box(new Vector3(48.16f, 1.34f, zc + 2.6f), new Vector3(.04f, .02f, 1.9f));
            foreach (int k in new[] { 0, 1, 2 }) set[k == 0 ? ledRedMat : k == 1 ? RackBlue : blackPaint].Box(new Vector3(48.16f, 2.1f - k * .22f, zc + 2.1f + k * .3f), new Vector3(.006f, .02f, .8f - k * .15f));
            set[whitePaint].Lathe(new Vector3(48.12f, 3.5f, zc + 2.6f), new[] { new Vector2(.22f, 0f), new Vector2(.22f, .03f) }, 16, true, false);
            // Strip lights in industrial steel troffer housings, framed illuminated EXIT box, safety tool board, dado rail & ceiling C-beam frieze.
            var tube = Mat("StripLight", new Color(.9f, .95f, 1f), .5f, 0f, null, null, new Color(1.5f, 1.55f, 1.6f));
            var beamSteel = Mat("StockroomBeam", new Color(.14f, .15f, .17f), .5f, .35f);
            var corkBoard = Mat("StockroomCork", new Color(.58f, .42f, .24f), .1f);
            var matCharcoal = Mat("DeskMatRubber", new Color(.06f, .06f, .07f), .15f);
            foreach (var (x, z) in new[] { (50.8f, zc - 3.5f), (50.8f, zc + 3.5f), (53.6f, zc - 3.5f), (53.6f, zc + 3.5f) })
            {
                set[tube].Box(new Vector3(x, ShopGround - .26f, z), new Vector3(.12f, .04f, 1.6f));
                set[Silver].Box(new Vector3(x, ShopGround - .22f, z), new Vector3(.24f, .025f, 1.66f));
                set[beamSteel].Box(new Vector3(x, ShopGround - .205f, z), new Vector3(.26f, .016f, 1.68f));
                foreach (float dz in new[] { -.65f, .65f })
                    set[beamSteel].Box(new Vector3(x, (ShopGround - .2f + ShopGround) * .5f, z + dz), new Vector3(.02f, .2f, .02f));
            }
            // Perimeter dark-steel ceiling C-beam cornice & south-wall industrial steel bumper dado around lockers.
            float wz = sz0 + (i == 0 ? .48f : .28f);
            set[beamSteel].Box(new Vector3(55.44f, ShopGround - .18f, zc), new Vector3(.08f, .14f, sz1 - sz0 - .3f));
            foreach (float pz in new[] { wz, sz1 - .28f })
                set[beamSteel].Box(new Vector3(51.8f, ShopGround - .18f, pz), new Vector3(7.3f, .14f, .08f));
            set[beamSteel].Box(new Vector3(54.05f, 1.15f, wz), new Vector3(2.7f, .065f, .04f));
            set[beamSteel].Box(new Vector3(49.1f, 1.15f, wz), new Vector3(1.8f, .065f, .04f));
            // Framed cork bulletin schedule & safety notice board mounted cleanly above the 5 staff lockers.
            set[beamSteel].Bevel(new Vector3(51.4f, 2.75f, wz), new Vector3(1.9f, .98f, .03f), Quaternion.identity, .006f);
            set[corkBoard].Box(new Vector3(51.4f, 2.75f, wz + .016f), new Vector3(1.78f, .86f, .015f));
            set[Cream].Box(new Vector3(50.95f, 2.86f, wz + .028f), new Vector3(.34f, .44f, .008f));
            set[whitePaint].Box(new Vector3(51.45f, 2.78f, wz + .028f), new Vector3(.42f, .52f, .008f));
            set[RackBlue].Box(new Vector3(51.98f, 2.9f, wz + .028f), new Vector3(.3f, .22f, .008f));
            // Wall-mounted steel EXIT housing backing + emergency extinguisher safety sign plaque on east wall.
            set[beamSteel].Bevel(new Vector3(55.48f, 2.6f, zc + .65f), new Vector3(.06f, .38f, .82f), Quaternion.identity, .008f);
            SignText(root, "EXIT", new Vector3(55.44f, 2.6f, zc + .65f), 90f, .09f, new Color(.3f, 1f, .45f));
            set[Mat("Extinguisher", new Color(.75f, .05f, .05f), .5f)].Lathe(new Vector3(55.42f, .95f, zc - 1.3f), new[] { new Vector2(.06f, 0f), new Vector2(.07f, .05f), new Vector2(.07f, .4f), new Vector2(.03f, .46f), new Vector2(.02f, .52f) }, 10, true, false);
            set[blackPaint].Box(new Vector3(55.42f, 1.5f, zc - 1.3f), new Vector3(.05f, .08f, .06f));
            set[beamSteel].Box(new Vector3(55.45f, 1.98f, zc - 1.3f), new Vector3(.025f, .5f, .42f));
            set[Cream].Box(new Vector3(55.435f, 1.98f, zc - 1.3f), new Vector3(.018f, .42f, .34f));
            set[ledRedMat].Box(new Vector3(55.425f, 2.08f, zc - 1.3f), new Vector3(.012f, .12f, .24f));
            // Anti-fatigue desk floor mat + desk blotter & paperwork trays on the stockroom desk.
            set[matCharcoal].Bevel(desk + new Vector3(.05f, .008f, -.25f), new Vector3(1.85f, .016f, 1.55f), Quaternion.identity, .006f);
            set[blackPaint].Box(desk + new Vector3(.1f, .8f, -.05f), new Vector3(.68f, .008f, .42f));
            set[Silver].Box(desk + new Vector3(-.6f, .82f, .18f), new Vector3(.28f, .05f, .34f));
            set[Cream].Box(desk + new Vector3(-.6f, .86f, .18f), new Vector3(.22f, .03f, .28f));
            var yellow = Mat("SafetyYellow", new Color(.9f, .72f, .05f), .3f);
            foreach (float dz in new[] { -1.1f, 1.1f }) set[yellow].Box(new Vector3(54.7f, .014f, zc + .65f + dz), new Vector3(1.9f, .004f, .08f));
            foreach (float dx in new[] { -.95f, .95f }) set[yellow].Box(new Vector3(54.7f + dx, .014f, zc + .65f), new Vector3(.08f, .004f, 2.2f));
            // Steel electrical breaker cabinet on south wall + overhead galvanized conduit pipework & stainless coffee/prep bench on west wall.
            set[beamSteel].Bevel(new Vector3(54.35f, 1.65f, wz), new Vector3(.56f, .78f, .12f), Quaternion.identity, .01f);
            set[yellow].Box(new Vector3(54.35f, 1.82f, wz + .065f), new Vector3(.22f, .14f, .006f));
            Rod(set, Silver, new Vector3(50.2f, 2.68f, wz - .02f), new Vector3(55.45f, 2.68f, wz - .02f), .024f, 8);
            Rod(set, Silver, new Vector3(54.35f, 2.04f, wz), new Vector3(54.35f, 2.68f, wz - .02f), .02f, 8);
            Rod(set, Silver, new Vector3(55.46f, 2.78f, wz - .02f), new Vector3(55.46f, 2.78f, sz1 - .26f), .024f, 8);
            var prep = new Vector3(48.46f, 0f, zc - 5.2f);
            set[Silver].Bevel(prep + Vector3.up * .84f, new Vector3(.55f, .04f, 1.0f), Quaternion.identity, .008f);
            foreach (float lz in new[] { -.42f, .42f })
                foreach (float lx in new[] { -.22f, .22f })
                    set[Silver].Cylinder(prep + new Vector3(lx, 0f, lz), .022f, .84f, 6);
            set[blackPaint].Bevel(prep + new Vector3(-.08f, 1.04f, -.22f), new Vector3(.28f, .36f, .32f), Quaternion.identity, .01f);
            set[Silver].Cylinder(prep + new Vector3(.02f, .96f, -.22f), .075f, .16f, 8);
            set[doorWood].Bevel(new Vector3(48.13f, 1.75f, zc - 5.2f), new Vector3(.025f, .55f, .72f), Quaternion.identity, .006f);
            set[whitePaint].Box(new Vector3(48.148f, 1.75f, zc - 5.2f), new Vector3(.008f, .44f, .58f));
            boxes.Add((prep + Vector3.up * .45f, new Vector3(.58f, .9f, 1.04f), Quaternion.identity));
            // The safe room's vault door (the jeweller's), or shaker doors on the stock cupboard (the others), on the 48.85 block's east face.
            var front = new Vector3(49.16f, 0f, sz1 - 1.1f);
            if (i == 2)
            {
                var steel = Mat("VaultSteel", new Color(.55f, .57f, .6f), .65f, .8f);
                Rod(set, steel, front + new Vector3(0f, 1.1f, 0f), front + new Vector3(.12f, 1.1f, 0f), .6f, 24);
                Rod(set, Silver, front + new Vector3(.12f, 1.1f, 0f), front + new Vector3(.16f, 1.1f, 0f), .46f, 24);
                Rod(set, steel, front + new Vector3(.16f, 1.1f, 0f), front + new Vector3(.2f, 1.1f, 0f), .1f, 12);
                for (int k = 0; k < 3; k++)
                {
                    float a = k * 120f * Mathf.Deg2Rad;
                    set[Silver].Box(front + new Vector3(.2f, 1.1f + Mathf.Sin(a) * .15f, Mathf.Cos(a) * .15f), new Vector3(.03f, .3f, .03f), Quaternion.Euler(k * 120f, 0, 0));
                }
                foreach (float dy in new[] { -.35f, 0f, .35f }) set[Silver].Box(front + new Vector3(.02f, 1.1f + dy, -.62f), new Vector3(.05f, .12f, .05f));
            }
            else
            {
                foreach (int s in new[] { -1, 1 })
                {
                    set[whitePaint].Bevel(front + new Vector3(.012f, 1.1f, s * .34f), new Vector3(.024f, 2.0f, .62f), Quaternion.identity, .008f);
                    set[LockerGrey].Box(front + new Vector3(.026f, 1.1f, s * .34f), new Vector3(.006f, 1.8f, .46f));
                    set[Silver].Box(front + new Vector3(.034f, 1.1f, s * .06f), new Vector3(.02f, .24f, .02f));
                }
            }
        }

        static Material ledRedMat => Mat("MarkerRed", new Color(.7f, .1f, .1f), .3f);
    }
}
#endif
