#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using ProjectHollywood.Gameplay;
using UnityEngine;
using UnityEngine.Rendering;
using L = ProjectHollywood.Gameplay.FreakwoodHillsLayout;

namespace ProjectHollywood.Editor.FreakwoodHills
{
    // East of the estate, the right-hand side of the reference picture: the Walk of Fame, a pedestrian promenade of black
    // terrazzo with two rows of pink stars, palms in stone planters and black lamp standards down its middle (things to run
    // round and break the long view), and the shop arcade facing it: a two-storey limestone block either side of Rodeo Drip,
    // arched display windows under black awnings, iron balconettes and flower boxes upstairs, a balustraded parapet. Four of
    // the shops open (the café, the jeweller, a boutique, the souvenir store), each with a back room and a door to the alley;
    // the rest show their windows. Behind them the service alley and the back lots; Rodeo Drip runs out to the east gate.
    public static partial class FreakwoodHillsBuilder
    {
        const float ShopGround = 5.2f, ShopTop = 9.4f, ShopWall = .5f;

        static void Boulevard()
        {
            var set = new GeoSet(2.4f); var boxes = new List<(Vector3, Vector3, Quaternion)>();
            Promenade(set, boxes);
            RodeoDrip(set, boxes);
            AlleyAndLots(set, boxes);
            Emit(set, blvdRoot, "Walk of Fame and Rodeo Drip");
            Colliders(blvdRoot, "Walk of Fame and Rodeo Drip", boxes);
            StarNames();
            ShopBlock(6f, 76f);
            ShopBlock(-76f, -6f);
        }

        // ---------------------------------------------------------------- the promenade

        static void Promenade(GeoSet set, List<(Vector3, Vector3, Quaternion)> boxes)
        {
            float x0 = L.WalkWest, x1 = L.WalkEast, zEnd = L.Fence + 3f;
            Surface(set, terrazzo, x0, -zEnd, x1, zEnd, .012f);
            // A brass strip at each edge, and the stars in two rows a little in from the edges, every two metres.
            foreach (float x in new[] { x0 + .15f, x1 - .15f }) Surface(set, brass, x - .03f, -zEnd, x + .03f, zEnd, .014f);
            var starSet = set[star];
            foreach (float x in new[] { x0 + 2.2f, x1 - 2.2f })
                for (float z = -L.Fence + 1f; z < L.Fence - 1f; z += 2f)
                {
                    if (Mathf.Abs(z) < 1.2f) continue;
                    starSet.QuadUV(new Vector3(x - .5f, .016f, z - .5f), new Vector3(x + .5f, .016f, z - .5f), new Vector3(x + .5f, .016f, z + .5f), new Vector3(x - .5f, .016f, z + .5f),
                        new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1), Vector3.up);
                }
            // Down the middle: palms in bevelled granite/limestone planters with cast-iron tree grates, lamp standards and benches.
            float xm = (x0 + x1) * .5f;
            for (float z = -72f; z <= 72f; z += 13f)
            {
                if (Mathf.Abs(z) < 7f) continue;
                var pc = new Vector3(xm, 0, z);
                set[trim].Bevel(pc + Vector3.up * .11f, new Vector3(2.08f, .22f, 2.08f), Quaternion.identity, .04f);
                set[iron].Box(pc + Vector3.up * .225f, new Vector3(1.8f, .02f, 1.8f));
                foreach (float g in new[] { -.64f, -.32f, .32f, .64f })
                {
                    set[mulch].Box(pc + new Vector3(g, .236f, 0f), new Vector3(.08f, .008f, 1.6f));
                    set[mulch].Box(pc + new Vector3(0f, .236f, g), new Vector3(1.6f, .008f, .08f));
                }
                set[brass].Cylinder(pc + Vector3.up * .22f, .44f, .04f, 16);
                // Four manicured floral corner medallions nestled on the tree grate corners.
                foreach (int cx in new[] { -1, 1 })
                    foreach (int cz in new[] { -1, 1 })
                    {
                        var fl = pc + new Vector3(cx * .74f, .24f, cz * .74f);
                        set[hedge].Blob(fl + Vector3.up * .1f, new Vector3(.26f, .18f, .26f), 2, 4);
                        set[(cx + cz == 0) ? flowerPink : flowerWhite].Blob(fl + Vector3.up * .19f, new Vector3(.18f, .1f, .18f), 2, 4);
                    }
                boxes.Add((new Vector3(xm, .3f, z), new Vector3(1.9f, .6f, 1.9f), Quaternion.identity));
                boxes.Add((new Vector3(xm, .3f, z), new Vector3(1.9f, .6f, 1.9f), Quaternion.Euler(0, 45f, 0)));
                Palm(blvdRoot, new Vector3(xm, .23f, z), Rand(15f, 19f), true);
                float lz = z + 6.5f;
                if (lz < 74f && Mathf.Abs(lz) > 7f)
                {
                    DoubleLamp(set, new Vector3(xm, 0, lz), boxes);
                    if (Mathf.RoundToInt(lz) % 2 == 0) TrashBin(set, boxes, new Vector3(xm, 0, lz + 1f));
                    foreach (int s in new[] { -1, 1 })
                    {
                        var bench = new Vector3(xm + s * 1.6f, 0, lz + s * 2.4f);
                        FreakwoodHillsLuxuryShapes.LuxuryBench(set, bench, s, teakOrWood(), iron, brass);
                        boxes.Add((bench + Vector3.up * .4f, new Vector3(.55f, .8f, 1.8f), Quaternion.identity));
                    }
                }
            }
            YardMarker(new Vector3(xm - 2f, 0, 33f)); YardMarker(new Vector3(xm + 2f, 0, -30f));
            Pickup("Walk_Oil", PickupItemType.BabyOil, new Vector3(xm + 1.4f, .23f, 46f));
            Pickup("Walk_Bat", PickupItemType.BaseballBat, new Vector3(xm - 1.4f, .50f, -56f));
        }

        /// <summary>A black cast-iron lamp standard with two lantern heads on a scrolled crossarm (Beverly Hills' street lamps).</summary>
        static void DoubleLamp(GeoSet set, Vector3 foot, List<(Vector3, Vector3, Quaternion)> boxes)
        {
            FreakwoodHillsLuxuryShapes.LuxuryDoubleLamp(set, foot, blackPaint, brass, glass, lanternGlow);
            boxes.Add((foot + Vector3.up * 1.5f, new Vector3(.4f, 3f, .4f), Quaternion.identity));
        }

        // ---------------------------------------------------------------- Rodeo Drip, the alley, the back lots

        static void RodeoDrip(GeoSet set, List<(Vector3, Vector3, Quaternion)> boxes)
        {
            float x0 = L.WalkEast, x1 = L.Fence + 3f, road = L.CrossRoadHalf, half = L.CrossHalf;
            Surface(set, asphalt, x0, -road, x1, road, .01f);
            for (float x = x0 + 3f; x < x1 - 2f; x += 6f) Surface(set, roadPaint, x, -.06f, x + 3f, .06f, .015f);
            foreach (int s in new[] { -1, 1 })
            {
                set[concrete].Span(new Vector3(L.ShopBack + 6f, 0, s > 0 ? road : -half), new Vector3(x1, .12f, s > 0 ? half : -road), true, false);
                set[curb].Box(new Vector3((L.ShopBack + 6f + x1) * .5f, .065f, s * (road + .06f)), new Vector3(x1 - L.ShopBack - 6f, .13f, .12f));
                boxes.Add((new Vector3((L.ShopBack + 6f + x1) * .5f, .06f, s * (road + 1f)), new Vector3(x1 - L.ShopBack - 6f, .12f, 2f), Quaternion.identity));
                // Between the shops the sidewalk is the arcade's terrazzo carried round the corner.
                Surface(set, terrazzo, x0, s > 0 ? road : -half, L.ShopBack + 6f, s > 0 ? half : -road, .013f);
            }
            int m = 0;
            foreach (var (x, s) in new[] { (40f, 1), (46f, -1), (52f, 1), (66f, -1), (72f, 1), (75f, -1) })
                Car(blvdRoot, CarModels[m++ % CarModels.Length], new Vector3(x, 0, s * (road - 1.2f)), s > 0 ? 270f : 90f, 4.6f);
            // The valet stand: a podium under a little striped canopy on the north sidewalk.
            var stand = new Vector3(70.5f, 0, 5f);
            set[blackPaint].Bevel(stand + Vector3.up * .55f, new Vector3(.7f, 1.1f, .55f), Quaternion.identity, .03f);
            set[gold].Box(stand + Vector3.up * 1.12f, new Vector3(.75f, .04f, .6f));
            foreach (int a in new[] { -1, 1 })
                foreach (int b in new[] { -1, 1 })
                    set[blackPaint].Box(stand + new Vector3(a * .52f, 1.2f, b * .42f), new Vector3(.04f, 2.4f, .04f));
            set[canvas].HipRoof(stand.x - .68f, stand.z - .56f, stand.x + .68f, stand.z + .56f, 2.4f, .06f, .4f);
            set[gold].Box(stand + Vector3.up * 2.38f, new Vector3(1.4f, .04f, 1.16f));
            boxes.Add((stand + Vector3.up * .55f, new Vector3(.7f, 1.1f, .55f), Quaternion.identity));
            // Brass & black-lacquer storefront display easels and flanking bay topiary urns outside open shops' display bays.
            foreach (var s in L.Shops)
            {
                if (!s.open) continue;
                float zBay = s.z0 + 2.1f;
                var easel = new Vector3(L.ShopFront - .78f, 0f, zBay);
                set[gold].Box(easel + new Vector3(-.12f, .66f, 0f), new Vector3(.03f, 1.32f, .03f));
                set[gold].Box(easel + new Vector3(.12f, .66f, 0f), new Vector3(.03f, 1.32f, .03f));
                set[gold].Bevel(easel + new Vector3(-.04f, .92f, 0f), new Vector3(.04f, .72f, .52f), Quaternion.Euler(0, 0, -14f), .008f);
                set[signBlack].Box(easel + new Vector3(-.065f, .92f, 0f), new Vector3(.01f, .62f, .42f), Quaternion.Euler(0, 0, -14f));
                var urnAt = new Vector3(L.ShopFront - .65f, 0f, s.z1 - 2.0f);
                set[trim].Lathe(urnAt, new[] { new Vector2(.18f, 0f), new Vector2(.12f, .12f), new Vector2(.24f, .44f), new Vector2(.28f, .5f), new Vector2(0f, .5f) }, 10, false, false);
                set[hedge].Blob(urnAt + Vector3.up * .82f, new Vector3(.42f, .52f, .42f), 2, 4);
                boxes.Add((urnAt + Vector3.up * .5f, new Vector3(.5f, 1f, .5f), Quaternion.identity));
            }
            Marker("Rodeo_Drip_east", new Vector3(76f, .1f, 0f));
        }

        static void AlleyAndLots(GeoSet set, List<(Vector3, Vector3, Quaternion)> boxes)
        {
            float a0 = L.ShopBack, a1 = L.AlleyEast, zEnd = L.Fence - 1.6f;
            Surface(set, asphalt, a0, -zEnd, a1, zEnd, .011f);
            Surface(set, asphalt, a1, -zEnd, L.Fence - 1.5f, -L.CrossHalf, .01f);
            Surface(set, asphalt, a1, L.CrossHalf, L.Fence - 1.5f, zEnd, .01f);
            // Parking bays and cars in the back lots, a loading dock and dumpsters along the alley.
            int m = 2;
            foreach (int s in new[] { -1, 1 })
            {
                for (float z = 12f; z < 72f; z += 3.2f)
                {
                    Surface(set, roadPaint, 74f, s * z - .05f, 78f, s * z + .05f, .016f);
                    if (((int)(z / 3.2f)) % 3 == 1) Car(blvdRoot, CarModels[m++ % CarModels.Length], new Vector3(75.8f, 0, s * (z + 1.6f)), 270f, 4.4f);
                }
                var dock = new Vector3(67.5f, 0, s * 40f);
                set[concrete].Bevel(dock + Vector3.up * .6f, new Vector3(5f, 1.2f, 9f), Quaternion.identity, .03f);
                boxes.Add((dock + Vector3.up * .6f, new Vector3(5f, 1.2f, 9f), Quaternion.identity));
                Car(blvdRoot, "truck", dock + new Vector3(-5.2f, 0, s * -1f), 0f, 7.2f);
                foreach (float z in new[] { 20f, 52f, 66f })
                {
                    var c = new Vector3(a0 + 1.6f, 0, s * z);
                    set[Mat("DumpsterGreen", new Color(.12f, .3f, .2f), .4f, .2f)].Bevel(c + Vector3.up * .7f, new Vector3(1.6f, 1.4f, 2.4f), Quaternion.identity, .04f);
                    boxes.Add((c + Vector3.up * .7f, new Vector3(1.6f, 1.4f, 2.4f), Quaternion.identity));
                }
            }
            YardMarker(new Vector3(70f, 0, 36f)); YardMarker(new Vector3(70f, 0, -60f));
            Marker("Alley_north", new Vector3(59f, .1f, 45f)); Marker("Alley_south", new Vector3(59f, .1f, -45f));
        }

        // ---------------------------------------------------------------- the shop arcade

        // One block of the arcade between z0 and z1 (it runs from the promenade at x 34 to the alley at x 56).
        static void ShopBlock(float z0, float z1)
        {
            var root = Group(blvdRoot, $"Shop arcade {z0:0}..{z1:0}");
            var set = new GeoSet(2.4f); var boxes = new List<(Vector3, Vector3, Quaternion)>();
            float x0 = L.ShopFront, x1 = L.ShopBack, t = ShopWall;
            var shops = Enumerable.Range(0, L.Shops.Length).Where(i => L.Shops[i].z0 >= z0 - .1f && L.Shops[i].z1 <= z1 + .1f).ToList();
            bool northBlock = z0 > 0f;
            // The promenade front (x 34, walked south), with three arches a bay: the middle one the door when the shop is open.
            var frontOpenings = new List<Geo.Opening>(); var upperOpenings = new List<Geo.Opening>();
            var bays = new List<(int shop, float zc, bool door, int bay)>();
            foreach (int i in shops)
            {
                var (name, sz0, sz1, open) = L.Shops[i];
                float w = sz1 - sz0;
                for (int k = 0; k < 3; k++)
                {
                    float zc = sz0 + w * (k + .5f) / 3f;
                    bool door = open && k == 1;
                    float u = z1 - zc, hw = door ? 1.1f : 1.3f;
                    frontOpenings.Add(Geo.Opening.Arch(u - hw, u + hw, door ? 0f : .55f, 3.6f));
                    upperOpenings.Add(Geo.Opening.Square(u - .75f, u + .75f, ShopGround + .5f, ShopGround + 3f));
                    bays.Add((i, zc, door, k));
                }
            }
            var openingsAll = frontOpenings.Concat(upperOpenings).ToList();
            Geo.Wall(set[limestone], set[plaster], new Vector3(x0 + t * .5f, 0, z1), new Vector3(x0 + t * .5f, 0, z0), 0f, ShopTop, t, openingsAll, boxes, 12, true);
            // The back to the alley (x 56, walked north): a service door per open shop, small windows upstairs.
            var backOpenings = new List<Geo.Opening>();
            foreach (int i in shops)
            {
                var (_, sz0, sz1, open) = L.Shops[i];
                float zc = (sz0 + sz1) * .5f;
                if (open) backOpenings.Add(Geo.Opening.Square(zc - z0 - .65f, zc - z0 + .65f, 0f, 2.3f));
                backOpenings.Add(Geo.Opening.Square(zc - z0 + 2.5f, zc - z0 + 3.5f, ShopGround + 1f, ShopGround + 2.4f));
            }
            Geo.Wall(set[stucco], set[plaster], new Vector3(x1 - t * .5f, 0, z0), new Vector3(x1 - t * .5f, 0, z1), 0f, ShopTop, t, backOpenings, boxes, 8, true);
            // The ends: the one on Rodeo Drip gets two windows and a side door into the corner shop; the far end is blank.
            float cornerZ = northBlock ? z0 : z1, farZ = northBlock ? z1 : z0;
            // (Both windows stay in front of the open shop's back-room partition at x 48.)
            var cornerOpenings = new[] { Geo.Opening.Arch(3f, 5.4f, .55f, 3.6f), Geo.Opening.Arch(8f, 9.4f, 0f, 2.6f), Geo.Opening.Arch(10.6f, 13f, .55f, 3.6f),
                Geo.Opening.Square(3.4f, 5f, ShopGround + .5f, ShopGround + 3f), Geo.Opening.Square(11f, 12.6f, ShopGround + .5f, ShopGround + 3f) };
            if (northBlock)
            {
                Geo.Wall(set[limestone], set[plaster], new Vector3(x0, 0, cornerZ + t * .5f), new Vector3(x1, 0, cornerZ + t * .5f), 0f, ShopTop, t, cornerOpenings, boxes, 12, true);
                Geo.Wall(set[limestone], set[plaster], new Vector3(x1, 0, farZ - t * .5f), new Vector3(x0, 0, farZ - t * .5f), 0f, ShopTop, t, new Geo.Opening[0], boxes, 8, true);
            }
            else
            {
                Geo.Wall(set[limestone], set[plaster], new Vector3(x1, 0, cornerZ - t * .5f), new Vector3(x0, 0, cornerZ - t * .5f), 0f, ShopTop, t,
                    cornerOpenings.Select(o => o.arched ? Geo.Opening.Arch(22f - o.u1, 22f - o.u0, o.sill, o.spring) : Geo.Opening.Square(22f - o.u1, 22f - o.u0, o.sill, o.head)).ToArray(), boxes, 12, true);
                Geo.Wall(set[limestone], set[plaster], new Vector3(x0, 0, farZ + t * .5f), new Vector3(x1, 0, farZ + t * .5f), 0f, ShopTop, t, new Geo.Opening[0], boxes, 8, true);
            }
            // Party walls between the shops (full height) and the ceiling of the ground floor.
            foreach (int i in shops.Skip(1))
                Geo.Wall(set[plaster], set[plaster], new Vector3(x0 + t, 0, L.Shops[i].z0), new Vector3(x1 - t, 0, L.Shops[i].z0), 0f, ShopGround, .3f, new Geo.Opening[0], boxes, 8);
            set[ceiling].Quad(new Vector3(x0, ShopGround - .2f, z0), new Vector3(x1, ShopGround - .2f, z0), new Vector3(x1, ShopGround - .2f, z1), new Vector3(x0, ShopGround - .2f, z1), Vector3.down);
            // Its top too: from the sun's side a downward face isn't in the shadow map, and the sun came in at the upstairs windows
            // and burned patches on the shop walls straight through the ceiling.
            set[ceiling].Quad(new Vector3(x0, ShopGround - .19f, z0), new Vector3(x1, ShopGround - .19f, z0), new Vector3(x1, ShopGround - .19f, z1), new Vector3(x0, ShopGround - .19f, z1), Vector3.up);
            boxes.Add((new Vector3((x0 + x1) * .5f, ShopGround - .1f, (z0 + z1) * .5f), new Vector3(x1 - x0, .2f, z1 - z0), Quaternion.identity));

            // Dressing the front: pilasters at the bay ends, a frieze with each shop's name, arches with keystones and joinery,
            // awnings, balconettes and flower boxes upstairs, the cornice and the balustraded parapet.
            var front = new Face { origin = new Vector3(x0, 0, z1), along = Vector3.back, outward = Vector3.left };
            foreach (int i in shops)
            {
                foreach (float z in new[] { L.Shops[i].z0, L.Shops[i].z1 })
                    if (z > z0 + .5f && z < z1 - .5f || true) Pilaster(set, front.At(z1 - z, 0f), Vector3.left, .7f, ShopTop - .6f, .16f);
                float zc = (L.Shops[i].z0 + L.Shops[i].z1) * .5f;
                float plaqueLen = Mathf.Max(2f, L.Shops[i].z1 - L.Shops[i].z0 - 2.4f);
                set[brass].Bevel(new Vector3(x0 - .175f, ShopGround - .55f, zc), new Vector3(.04f, .72f, plaqueLen + .14f), Quaternion.identity, .008f);
                set[blackPaint].Bevel(new Vector3(x0 - .195f, ShopGround - .55f, zc), new Vector3(.03f, .62f, plaqueLen), Quaternion.identity, .006f);
                var sign = SignText(root, L.Shops[i].name, new Vector3(x0 - .235f, ShopGround - .55f, zc), 90f, Mathf.Min(.075f, (L.Shops[i].z1 - L.Shops[i].z0 - 4f) / (L.Shops[i].name.Length * 3.9f)), new Color(.88f, .7f, .34f));
            }
            set[trim].Box(new Vector3(x0 - .08f, ShopGround - .55f, (z0 + z1) * .5f), new Vector3(.16f, .9f, z1 - z0));
            var awningSet = set[awning];
            foreach (var (shop, zc, door, bay) in bays)
            {
                float u = z1 - zc, hw = door ? 1.1f : 1.3f;
                ArchSurround(set, front, u - hw, u + hw, door ? 0f : .55f, 3.6f, .3f, .07f);
                if (door) { Fanlight(set, front, u, hw * 2f, 2.7f, 3.6f, boxes); }
                else
                {
                    Joinery(set, front, u - hw, u + hw, .55f, 3.6f + hw, true, .18f, 1);
                    WindowBlock(front, u, hw * 2f, .55f, 3.6f + hw, boxes);
                    // A lit display behind the glass: a plinth, and a backdrop where the shop is shut (in an open shop the back
                    // of it would be a blank panel standing on the sales floor).
                    if (!L.Shops[shop].open)
                        set[Mat("DisplayBackdrop", new Color(.92f, .88f, .82f), .2f, 0f, null, null, new Color(.35f, .32f, .28f))].Box(front.At(u, 2.4f, -1.4f), new Vector3(hw * 2f + .4f, 3.6f, .05f), front.Rot);
                    set[blackPaint].Box(front.At(u, .3f, -.9f), new Vector3(hw * 2f, .6f, .8f), front.Rot);
                    WindowDisplay(set, front, u, hw, shop, bay);
                }
                // A sloped awning with side cheeks, brass tension tie-rods, and a brass valance trim bar over the arch.
                var top = front.At(u, 4.55f, .02f); var outEdge = front.At(u, 3.75f, 1.35f);
                var mid = (top + outEdge) * .5f;
                awningSet.Box(mid, new Vector3(hw * 2f + .5f, .04f, (outEdge - top).magnitude), Quaternion.LookRotation(outEdge - top, Vector3.up));
                awningSet.Box(front.At(u, 3.6f, 1.36f), new Vector3(hw * 2f + .5f, .3f, .03f), front.Rot);
                set[brass].Box(front.At(u, 3.45f, 1.37f), new Vector3(hw * 2f + .52f, .028f, .04f), front.Rot);
                foreach (int s in new[] { -1, 1 })
                {
                    awningSet.Shape(front.At(u + s * (hw + .25f), 0f, 0f), front.outward, Vector3.up, new[] { new Vector2(0f, 4.55f), new Vector2(1.35f, 3.75f), new Vector2(1.35f, 3.45f), new Vector2(0f, 3.75f) }, front.along * s);
                    Rod(set, brass, front.At(u + s * (hw + .14f), 3.32f, .02f), front.At(u + s * (hw + .14f), 3.74f, 1.32f), .012f, 6);
                }
                // Upstairs: a window with a hood, an iron balconette, a box of pink bougainvillea.
                SquareSurround(set, front, u - .75f, u + .75f, ShopGround + .5f, ShopGround + 3f, true, .2f, .05f);
                Joinery(set, front, u - .75f, u + .75f, ShopGround + .5f, ShopGround + 3f, false, .14f, 3);
                JulietBalcony(set, front, u - .75f, u + .75f, ShopGround + .5f, .35f);
                FlowerShrub(set, front.At(u, ShopGround + .55f, .16f), new Vector3(.14f, .26f, .62f), flowerPink, 6);
            }
            var cornice = new[] { new Vector3(x0, ShopTop - .55f, z0), new Vector3(x1, ShopTop - .55f, z0), new Vector3(x1, ShopTop - .55f, z1), new Vector3(x0, ShopTop - .55f, z1) };
            set[trim].Extrude(cornice, MainCornice.Select(p => p * .62f).ToArray(), true);
            set[trim].Extrude(cornice.Select(c => c + Vector3.down * (ShopTop - ShopGround - .05f)).ToArray(), StringCourse, true);
            foreach (var tops in new[] { Balustrade(set, new Vector3(x0 + .3f, 0, z1), new Vector3(x0 + .3f, 0, z0), ShopTop, .9f, null, 4f) })
                foreach (var p in tops.Where((_, k) => k % 3 == 0)) Urn(set[trim], p, .55f);
            set[Mat("RoofMembrane", new Color(.42f, .42f, .41f), .5f)].Quad(new Vector3(x0, ShopTop, z0), new Vector3(x1, ShopTop, z0), new Vector3(x1, ShopTop, z1), new Vector3(x0, ShopTop, z1), Vector3.up);
            // Air handlers and their ducts on the flat roof, in a row down its middle.
            for (float z = z0 + 9f; z < z1 - 6f; z += 14f)
            {
                set[lead].Bevel(new Vector3(x0 + 13f, ShopTop + .5f, z), new Vector3(2.4f, 1f, 1.8f), Quaternion.identity, .04f);
                set[iron].Box(new Vector3(x0 + 13f, ShopTop + 1.03f, z), new Vector3(1.1f, .06f, 1.1f));
                set[lead].Box(new Vector3(x0 + 7f, ShopTop + .2f, z), new Vector3(10f, .34f, .34f));
            }
            foreach (var z in new[] { z0, z1 })
                Quoins(set, new Vector3(x0, 0, z), Vector3.left, z == z0 ? Vector3.back : Vector3.forward, .2f, ShopTop - .6f);

            // The open shops' insides.
            foreach (int i in shops.Where(i => L.Shops[i].open)) ShopInterior(set, boxes, root, i, front, z1);
            // The corner shop's side door onto Rodeo Drip.
            int corner = shops.OrderBy(i => Mathf.Abs((northBlock ? L.Shops[i].z0 : L.Shops[i].z1) - cornerZ)).First();
            var sideFace = northBlock ? new Face { origin = new Vector3(x0, 0, cornerZ), along = Vector3.right, outward = Vector3.back }
                                      : new Face { origin = new Vector3(x1, 0, cornerZ), along = Vector3.left, outward = Vector3.forward };
            float su = northBlock ? 8.7f : 22f - 8.7f;
            foreach (var o in cornerOpenings)
            {
                float u = (o.u0 + o.u1) * .5f; if (!northBlock) u = 22f - u;
                if (o.sill < .1f) { Fanlight(set, sideFace, u, o.u1 - o.u0, 2.25f, o.spring, boxes); }
                else ArchOrSquare(set, sideFace, o, u, boxes);
                // Side awnings over ground-floor Rodeo Drip arches matching the Walk of Fame front facade.
                if (o.arched)
                {
                    float w = o.u1 - o.u0;
                    var top = sideFace.At(u, 4.55f, .02f); var outEdge = sideFace.At(u, 3.75f, 1.25f);
                    awningSet.Box((top + outEdge) * .5f, new Vector3(w + .4f, .04f, (outEdge - top).magnitude), Quaternion.LookRotation(outEdge - top, Vector3.up));
                    awningSet.Box(sideFace.At(u, 3.6f, 1.26f), new Vector3(w + .4f, .28f, .03f), sideFace.Rot);
                    set[brass].Box(sideFace.At(u, 3.46f, 1.27f), new Vector3(w + .42f, .028f, .04f), sideFace.Rot);
                    foreach (int s in new[] { -1, 1 })
                        Rod(set, brass, sideFace.At(u + s * (w * .5f + .1f), 3.32f, .02f), sideFace.At(u + s * (w * .5f + .1f), 3.74f, 1.22f), .012f, 6);
                }
                // Interior boutique window displays directly behind the arched Rodeo Drip glazing (both corner shops are open).
                if (o.sill > .1f && L.Shops[corner].open)
                {
                    set[blackPaint].Bevel(sideFace.At(u, .3f, -.9f), new Vector3(2.2f, .6f, .76f), sideFace.Rot, .02f);
                    boxes.Add((sideFace.At(u, .3f, -.9f), new Vector3(2.2f, .6f, .76f), sideFace.Rot));
                    int bay = o.u0 < 6f ? 0 : 2;
                    WindowDisplay(set, sideFace, u, 1.15f, corner, bay);
                }
            }
            if (L.Shops[corner].open)
                Door(L.Shops[corner].name + " side door", sideFace.At(su - .7f, 0f, -.2f), sideFace.along, 1.4f, 2.25f, -sideFace.outward, true, "shop_side_" + corner, sideFace.outward);
            Emit(set, root, "Shop arcade");
            Colliders(root, "Shop arcade", boxes);
        }

        static void ArchOrSquare(GeoSet set, Face f, Geo.Opening o, float u, List<(Vector3, Vector3, Quaternion)> boxes)
        {
            float w = o.u1 - o.u0;
            if (o.arched)
            {
                ArchSurround(set, f, u - w * .5f, u + w * .5f, o.sill, o.spring, .28f, .06f);
                Joinery(set, f, u - w * .5f, u + w * .5f, o.sill, o.spring + w * .5f, true, .16f, 1);
                WindowBlock(f, u, w, o.sill, o.spring + w * .5f, boxes);
            }
            else
            {
                SquareSurround(set, f, u - w * .5f, u + w * .5f, o.sill, o.head, true, .2f, .05f);
                Joinery(set, f, u - w * .5f, u + w * .5f, o.sill, o.head, false, .14f, 3);
                WindowBlock(f, u, w, o.sill, o.head, boxes);
            }
        }

        // An open shop: the front door, the sales floor's fittings, a partition to the back room with a door, the back door to
        // the alley; a receipt, a hiding spot (fitting room, safe room, stock cupboard), the signing table where the layout
        // puts one.
        static void ShopInterior(GeoSet set, List<(Vector3, Vector3, Quaternion)> boxes, Transform root, int i, Face front, float z1)
        {
            var (name, sz0, sz1, _) = L.Shops[i];
            float zc = (sz0 + sz1) * .5f, x0 = L.ShopFront, x1 = L.ShopBack, xb = L.SalesBack, w = sz1 - sz0;
            string key = name.Split(' ')[0].ToLowerInvariant().Replace("-", "");
            Surface(set, i == 0 ? Mat("CafeTiles", new Color(.95f, .95f, .93f), .4f, 0f, Tex(ExtTex + "Tiles141", "_Color"), Tex(ExtTex + "Tiles141", "_NormalGL")) : marbleFloor,
                x0 + .5f, sz0 + .15f, x1 - .5f, sz1 - .15f, .012f);
            // The front door in the middle arch.
            float u = z1 - zc;
            Door(name + " front door", front.At(u + 1.1f, 0f, -.2f), front.along * -1f, 2.2f, 2.7f, Vector3.right, true, "shop_front_" + key, Vector3.left);
            // The back room: a partition with a door, the back door out to the alley, plus interior trim & coffered ceiling.
            var shopBackPart = new[] { Geo.Opening.Square(w * .5f - 3.2f, w * .5f - 1.8f, 0f, 2.3f) };
            Geo.Wall(set[plaster], set[plaster], new Vector3(xb, 0, sz0 + .15f), new Vector3(xb, 0, sz1 - .15f), 0f, ShopGround - .2f, .2f, shopBackPart, boxes, 8);
            var shopTrimMat = i == 0 ? Mat("CafeCounter", new Color(.3f, .4f, .33f), .4f) : i == 4 ? Walnut : whitePaint;
            TrimInteriorWall(set, new Vector3(xb, 0, sz0 + .15f), new Vector3(xb, 0, sz1 - .15f), 0f, ShopGround - .2f, .2f, shopTrimMat, null, whitePaint, 0, false, false, true, shopBackPart);
            TrimInteriorWall(set, new Vector3(x0 + .35f, 0, sz0 + .15f), new Vector3(x1 - .35f, 0, sz0 + .15f), 0f, ShopGround - .2f, .3f, shopTrimMat, null, whitePaint, +1, false, false, true);
            TrimInteriorWall(set, new Vector3(x1 - .35f, 0, sz1 - .15f), new Vector3(x0 + .35f, 0, sz1 - .15f), 0f, ShopGround - .2f, .3f, shopTrimMat, null, whitePaint, +1, false, false, true);
            CeilingBeams(set, whitePaint, new Vector3(x0 + .4f, 0f, sz0 + .15f), new Vector3(xb - .15f, 0f, sz1 - .15f), ShopGround - .2f, 2, 1, .16f, .11f);
            Door(name + " back room door", new Vector3(xb, 0f, sz0 + .15f + w * .5f - 3.2f), Vector3.forward, 1.4f, 2.3f, Vector3.right, false);
            Door(name + " alley door", new Vector3(x1 - .2f, 0f, zc + .65f), Vector3.back, 1.3f, 2.25f, Vector3.left, false, "shop_back_" + key, Vector3.right);
            void Solid(Material m, Vector3 c, Vector3 size, float ch = .03f) { set[m].Bevel(c, size, Quaternion.identity, ch); boxes.Add((c, size, Quaternion.identity)); }
            var glassCase = Mat("ShowcaseGlass", new Color(.8f, .9f, .92f, .25f), .95f);
            switch (i)
            {
                case 0:   // The Poison Ivy: café tables, the pastry counter, the patio out front behind a white picket fence.
                    Counter(set, boxes, new Vector3(45.5f, 0f, zc + 3f), new Vector3(1f, 1.1f, 6f), Mat("CafeCounter", new Color(.3f, .4f, .33f), .4f), trim, brass);
                    set[glassCase].Box(new Vector3(45.5f, 1.35f, zc + 3f), new Vector3(.9f, .5f, 5.8f));
                    foreach (var (x, z) in new[] { (37.5f, sz0 + 2.5f), (41f, sz0 + 2.5f), (37.5f, sz1 - 2.5f), (41f, sz1 - 2.5f), (39.3f, zc) })
                        BistroTable(set, boxes, new Vector3(x, 0f, z));
                    var picket = Mat("PicketWhite", new Color(.96f, .96f, .95f), .4f);
                    // The patio: a narrow strip against the front behind a picket fence, clear of the promenade's palms.
                    float fx = L.WalkEast - 2.4f;
                    for (float z = sz0 + 1.5f; z <= sz1 - 1.5f; z += .14f) if (Mathf.Abs(z - zc) > 1.4f) set[picket].Box(new Vector3(fx, .45f, z), new Vector3(.05f, .9f, .08f));
                    foreach (int s in new[] { -1, 1 })
                        boxes.Add((new Vector3(fx, .45f, zc + s * (1.4f + (w * .5f - 2.9f) * .5f)), new Vector3(.1f, .9f, w * .5f - 2.9f), Quaternion.identity));
                    foreach (float z in new[] { sz0 + 4f, sz1 - 4f })
                    {
                        BistroTable(set, boxes, new Vector3(L.WalkEast - 1.2f, 0f, z));
                        set[canvas].Lathe(new Vector3(L.WalkEast - 1.2f, 2.2f, z), new[] { new Vector2(1.2f, 0f), new Vector2(1.2f, .02f), new Vector2(.05f, .5f), new Vector2(0f, .52f) }, 8, false, true);
                        set[whitePaint].Cylinder(new Vector3(L.WalkEast - 1.2f, 0, z), .035f, 2.7f, 6);
                    }
                    break;
                case 2:   // Ice by Diddy: glass jewellery cases in a U, the vault behind.
                    foreach (var (x, z, sx, sz) in new[] { (42f, sz0 + 3f, 5f, .7f), (42f, sz1 - 3f, 5f, .7f), (46f, zc, .7f, 7f) })
                    {
                        var foot=new Vector3(x,0,z);
                        JewelleryCaseShapes.Append(set[blackPaint],JewelleryCaseShapes.Body(foot,sx,sz));
                        JewelleryCaseShapes.Append(set[glassCase],JewelleryCaseShapes.Glass(foot,sx,sz));
                        boxes.Add((new Vector3(x,.5f,z),new Vector3(sx,1,sz),Quaternion.identity));
                    }
                    break;
                case 4:   // Louis Vuittone Deaf: clothing racks across the floor, fitting rooms (a hiding spot), the cash desk.
                    foreach (float z in new[] { sz0 + 3.5f, zc, sz1 - 3.5f })
                    {
                        // A brass rail on two uprights and feet (ShopDecor hangs the garments on it).
                        set[gold].Box(new Vector3(40.5f, 1.55f, z), new Vector3(3.2f, .03f, .03f));
                        foreach (int s in new[] { -1, 1 })
                        {
                            set[gold].Box(new Vector3(40.5f + s * 1.58f, .78f, z), new Vector3(.03f, 1.56f, .03f));
                            set[gold].Box(new Vector3(40.5f + s * 1.58f, .015f, z), new Vector3(.05f, .03f, .5f));
                        }
                        boxes.Add((new Vector3(40.5f, .8f, z), new Vector3(3.2f, 1.6f, .5f), Quaternion.identity));
                    }
                    Counter(set, boxes, new Vector3(46f, 0f, zc + 2.5f), new Vector3(.8f, 1.1f, 3f), Mat("TrunkLeather", new Color(.36f, .2f, .1f), .35f), blackPaint, gold);
                    var fitting = Hide(name + " fitting room", new Vector3(47.2f, 0f, sz0 + 1.3f), 270f, 1.05f, new Vector3(1.3f, 2.1f, 1.1f));
                    var fitCurtain = Mat("CurtainBlack", new Color(.04f, .04f, .045f), .25f);
                    Rod(set, gold, new Vector3(46.85f, 2.34f, sz0 + .55f), new Vector3(46.85f, 2.34f, sz0 + 2.05f), .024f, 8);
                    Rod(set, gold, new Vector3(46.85f, 2.34f, sz0 + 2.05f), new Vector3(47.8f, 2.34f, sz0 + 2.05f), .024f, 8);
                    set[fitCurtain].Bevel(new Vector3(46.85f, 2.24f, sz0 + 1.3f), new Vector3(.1f, .18f, 1.54f), Quaternion.identity, .02f);
                    for (int fc = 0; fc < 8; fc++)
                        set[fitCurtain].Cylinder(new Vector3(46.85f, 0f, sz0 + .64f + fc * .185f), .095f, 2.32f, 10);
                    for (int fr = 0; fr < 5; fr++)
                        set[fitCurtain].Cylinder(new Vector3(46.96f + fr * .185f, 0f, sz0 + 2.03f), .095f, 2.32f, 10);
                    boxes.Add((new Vector3(47.4f, 1.15f, sz0 + 1.3f), new Vector3(.8f, 2.3f, 1.4f), Quaternion.identity));
                    break;
                case 6:   // Star Maps & More: shelves of souvenirs in aisles, the counter, cardboard cut-outs.
                    foreach (float z in new[] { sz0 + 4f, zc, sz1 - 4f })
                        Gondola(set, boxes, new Vector3(40.5f, 0f, z), new Vector3(4.5f, 1.6f, .7f), Mat("StarMapsRed", new Color(.75f, .1f, .12f), .45f));
                    Counter(set, boxes, new Vector3(46f, 0f, zc - 3f), new Vector3(.8f, 1.1f, 3f), Mat("StarMapsRed", new Color(.75f, .1f, .12f), .45f), blackPaint, gold);
                    break;
            }
            // The back room: a desk, shelving, and a cupboard to hide in (the jeweller's safe room instead).
            boxes.Add((new Vector3(53.2f, .4f, zc - 1.5f), new Vector3(1.8f, .8f, .9f), Quaternion.identity));   // the desk (StockroomDressing models it)
            boxes.Add((new Vector3(55.2f, 1.1f, sz0 + 3f), new Vector3(.6f, 2.2f, 3f), Quaternion.identity));   // the first rack (StockroomDressing)
            var cupboard = Hide(name + (i == 2 ? " safe room" : " stock cupboard"), new Vector3(49.1f, 0f, sz1 - 1.1f), 90f, 1.05f, new Vector3(1.3f, 2.1f, 1.1f));
            Solid(i == 2 ? Mat("VaultSteel", new Color(.55f, .57f, .6f), .65f, .8f) : whitePaint, new Vector3(48.85f, 1.1f, sz1 - 1.1f), new Vector3(.6f, 2.2f, 1.4f), .02f);
            InteriorMarker(new Vector3(41f, .02f, zc - (i == 4 ? 5.5f : 2f)));
            if (i == 6 || i == 4) guestSpawns.Add(new Vector3(51f, .1f, zc + 2f));
            Pickup(key + "_Supply", i == 2 ? PickupItemType.Helmet : i == 0 ? PickupItemType.EnergyDrink : PickupItemType.Medkit, new Vector3(53.2f, .95f, zc - 1.5f));
            // Downward spotlights under the ceiling eliminate circular ceiling glare while lighting counters cleanly.
            DownSpotLight(root, name + " shop light", new Vector3(41f, ShopGround - .32f, zc), new Color(1f, .93f, .8f), 2.8f, 13f, 148f);
            PointLight(root, name + " shop bounce", new Vector3(41.5f, 1.6f, zc), new Color(1f, .93f, .82f), .45f, 10f);
            DownSpotLight(root, name + " back room light", new Vector3(52f, ShopGround - .32f, zc), new Color(.95f, .97f, 1f), 1.5f, 8f, 146f);
            StockroomDressing(set, boxes, root, i);
            ShopDecor(set, boxes, root, i);
        }
    }
}
#endif
