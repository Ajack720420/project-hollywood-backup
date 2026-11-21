#if UNITY_EDITOR
using System.Collections.Generic;
using ProjectHollywood.Gameplay;
using UnityEngine;
using L = ProjectHollywood.Gameplay.FreakwoodHillsLayout;

namespace ProjectHollywood.Editor.FreakwoodHills
{
    // The arcade's goods and the Walk of Fame's names. Every arched window shows something (mannequins in coats, dresses and
    // hoodies, handbags, sneakers, trunks, perfume, jewellery, cakes, souvenirs) on a plinth behind the glass; the four open
    // shops get pendant lamps, wall art and lettering, and their own fittings finished (chairs and an espresso machine in the
    // café, gems on the jeweller's cases, garments on the racks, a globe and posters in the souvenir store).
    public static partial class FreakwoodHillsBuilder
    {
        // ---------------------------------------------------------------- small goods

        static void Mannequin(GeoSet set, Vector3 foot, float height, int style, Material garment, Material trouser, float yaw)
        {
            var rot = Quaternion.Euler(0, yaw, 0); float H = height;
            set[blackPaint].Lathe(foot, new[] { new Vector2(.22f, 0f), new Vector2(.22f, .025f), new Vector2(.03f, .05f), new Vector2(.03f, H * .55f), new Vector2(0f, H * .55f) }, 14, false, false);
            Vector2[] body;
            switch (style)
            {
                case 0: body = new[] { new Vector2(.25f, H * .28f), new Vector2(.2f, H * .55f), new Vector2(.2f, H * .72f), new Vector2(.14f, H * .81f), new Vector2(.05f, H * .86f) }; break;
                case 1: body = new[] { new Vector2(.32f, H * .4f), new Vector2(.12f, H * .62f), new Vector2(.17f, H * .73f), new Vector2(.12f, H * .81f), new Vector2(.05f, H * .86f) }; break;
                default: body = new[] { new Vector2(.25f, H * .5f), new Vector2(.28f, H * .72f), new Vector2(.2f, H * .8f), new Vector2(.09f, H * .86f) }; break;
            }
            set[garment].Lathe(foot, body, 14, false, true);
            if (style == 2)
            {
                foreach (int s in new[] { -1, 1 }) set[trouser].Cylinder(foot + rot * new Vector3(s * .09f, H * .06f, 0), .075f, H * .44f, 8, false, false);
                set[garment].Blob(foot + rot * new Vector3(0, H * .85f, -.08f), new Vector3(.11f, .1f, .08f), 4, 8);
            }
            set[mannequinWhite].Cylinder(foot + Vector3.up * H * .84f, .035f, H * .07f, 8, false, false);
            set[mannequinWhite].Blob(foot + Vector3.up * H * .94f, new Vector3(.085f, .11f, .09f), 6, 10);
            set[garment].Box(foot + Vector3.up * H * .79f, new Vector3(.46f, .07f, .15f), rot);
            foreach (int s in new[] { -1, 1 })
            {
                set[garment].Box(foot + rot * new Vector3(s * .26f, H * .63f, 0), new Vector3(.07f, H * .3f, .07f), rot * Quaternion.Euler(0, 0, s * 6f));
                set[mannequinWhite].Blob(foot + rot * new Vector3(s * .29f, H * .46f, 0), Vector3.one * .04f, 3, 6);
            }
        }

        static void Handbag(GeoSet set, Vector3 at, float yaw, Material body, float w = .34f)
        {
            BoutiqueGarmentShapes.Append(set[body],BoutiqueBagShapes.Body(at,yaw,w));
            BoutiqueGarmentShapes.Append(set[gold],BoutiqueBagShapes.Hardware(at,yaw,w));
        }

        static void Sneaker(GeoSet set, Vector3 at, float yaw, Material upper, float s = 1f)
        {
            var rot = Quaternion.Euler(0, yaw, 0);
            set[whitePaint].Bevel(at + rot * new Vector3(0, .035f, 0) * s, new Vector3(.11f, .07f, .3f) * s, rot, .025f * s);
            set[upper].Bevel(at + rot * new Vector3(0, .1f, -.03f) * s, new Vector3(.1f, .09f, .22f) * s, rot, .03f * s);
            set[upper].Bevel(at + rot * new Vector3(0, .075f, .1f) * s, new Vector3(.09f, .06f, .1f) * s, rot, .025f * s);
            set[blackPaint].Box(at + rot * new Vector3(0, .16f, -.1f) * s, new Vector3(.08f, .1f, .06f) * s, rot);
        }

        static void Perfume(GeoSet set, Vector3 at, float scale, float yaw, Material liquid)
        {
            var rot = Quaternion.Euler(0, yaw, 0);
            set[liquid].Bevel(at + Vector3.up * .07f * scale, new Vector3(.09f, .14f, .05f) * scale, rot, .008f * scale);
            set[gold].Box(at + Vector3.up * .165f * scale, new Vector3(.045f, .05f, .03f) * scale, rot);
        }

        static void Gem(GeoSet set, Vector3 at, float s) =>
            JewelleryCaseShapes.Append(set[gemGlint],JewelleryCaseShapes.Gem(at,s));

        static void Cake(GeoSet set, Vector3 at, float r, Material sponge, Material icing)
        {
            set[whitePaint].Lathe(at, new[] { new Vector2(r * 1.25f, 0f), new Vector2(r * 1.25f, .015f), new Vector2(.03f, .04f), new Vector2(.03f, .14f), new Vector2(r * 1.3f, .15f), new Vector2(r * 1.3f, .17f), new Vector2(0f, .17f) }, 14, false, false);
            set[sponge].Cylinder(at + Vector3.up * .17f, r, .09f, 14, true, false);
            set[icing].Cylinder(at + Vector3.up * .26f, r * .97f, .05f, 14, true, false);
            set[flowerRed].Blob(at + Vector3.up * .33f, Vector3.one * .03f, 3, 6);
        }

        static void Trunk(GeoSet set, Vector3 at, float yaw, Vector3 size)
        {
            var leather = Mat("TrunkLeather", new Color(.36f, .2f, .1f), .35f);
            BoutiqueGarmentShapes.Append(set[leather],BoutiqueTrunkShapes.Body(at,yaw,size));
            BoutiqueGarmentShapes.Append(set[gold],BoutiqueTrunkShapes.Hardware(at,yaw,size));
        }

        // ---------------------------------------------------------------- the windows

        // One arched display window of the promenade front: the shop (0..7) and its bay (0..2) pick the goods. u is the bay's centre,
        // hw its half width; the plinth (top at 0.6 m) is already in, 0.5..1.3 m behind the glass.
        static void WindowDisplay(GeoSet set, Face front, float u, float hw, int shop, int bay)
        {
            float yaw = front.Rot.eulerAngles.y, top = .6f;
            Vector3 P(float du, float y = .6f, float o = -.9f) => front.At(u + du, y, o);
            var black = Mat("GarmentBlack", new Color(.05f, .05f, .06f), .2f);
            var green = Mat("GarmentGreen", new Color(.05f, .3f, .18f), .3f);
            var red = Mat("GarmentRed", new Color(.7f, .08f, .1f), .3f);
            var grey = Mat("GarmentGrey", new Color(.36f, .37f, .4f), .3f);
            var yellow = Mat("GarmentYellow", new Color(.95f, .75f, .15f), .3f);
            var brown = Mat("GarmentBrown", new Color(.38f, .22f, .12f), .3f);
            var white = Mat("GarmentBoucle", new Color(.95f, .94f, .9f), .25f);
            var pink = Mat("CakePink", new Color(.95f, .6f, .7f), .3f);
            var chocolate = Mat("CakeChocolate", new Color(.28f, .14f, .08f), .3f);
            var cream = Mat("CakeCream", new Color(.96f, .9f, .75f), .3f);
            switch (shop * 3 + bay)
            {
                case 0: case 2:   // the café: three cakes on stands
                    Cake(set, P(-.7f), .2f, chocolate, pink); Cake(set, P(0f), .26f, cream, pink); Cake(set, P(.7f), .2f, pink, cream);
                    break;
                case 3: Mannequin(set, P(0f), 1.7f, 2, black, black, yaw); break;
                case 5: Mannequin(set, P(0f), 1.7f, 0, grey, grey, yaw); break;
                case 4:           // three pedestals of chunky sneakers
                    for (int i = -1; i <= 1; i++)
                    {
                        float lift = .3f + (i == 0 ? .3f : 0f);
                        set[whitePaint].Box(P(i * .8f, top + lift * .5f), new Vector3(.55f, lift, .5f), front.Rot);
                        Sneaker(set, P(i * .8f - .13f, top + lift), yaw, i == 0 ? red : black, 1.9f); Sneaker(set, P(i * .8f + .13f, top + lift), yaw, i == 0 ? red : black, 1.9f);
                    }
                    break;
                case 6:           // the jeweller: a gilded bust in a rope of gems
                    set[gold].Lathe(P(0f), new[] { new Vector2(.22f, 0f), new Vector2(.17f, .14f), new Vector2(.07f, .24f), new Vector2(.06f, .36f), new Vector2(0f, .36f) }, 12, false, false);
                    set[gold].Blob(P(0f, top + .5f), new Vector3(.09f, .12f, .1f), 6, 10);
                    for (int i = -3; i <= 3; i++) Gem(set, P(i * .06f, top + .26f - Mathf.Abs(i) * .012f, -.76f), .22f);
                    break;
                case 8:           // gems on black velvet and a watch
                    for (int i = -2; i <= 2; i++) Gem(set, P(i * .3f, top + .01f), .5f + (i % 2 == 0 ? .2f : 0f));
                    set[gold].Cylinder(P(0f, top + .3f), .1f, .03f, 14, true, false); set[blackPaint].Cylinder(P(0f, top + .3f), .07f, .035f, 14, true, false);
                    break;
                case 9: Mannequin(set, P(0f), 1.7f, 0, green, green, yaw); set[red].Box(P(0f, top + 1.3f), new Vector3(.4f, .05f, .21f), front.Rot); break;
                case 10: case 16:   // handbags on a stepped stand
                {
                    var a = shop == 3 ? red : black; var b = shop == 3 ? green : red;
                    set[whitePaint].Box(P(-.78f, top + .15f), new Vector3(.7f, .3f, .5f), front.Rot); set[whitePaint].Box(P(.78f, top + .15f), new Vector3(.7f, .3f, .5f), front.Rot);
                    set[whitePaint].Box(P(0f, top + .35f), new Vector3(.7f, .7f, .5f), front.Rot);
                    Handbag(set, P(0f, top + .7f), yaw, shop == 3 ? yellow : black, .6f); Handbag(set, P(-.78f, top + .3f), yaw, a, .5f); Handbag(set, P(.78f, top + .3f), yaw, b, .5f);
                    break;
                }
                case 11: Mannequin(set, P(0f), 1.7f, 1, yellow, yellow, yaw); break;
                case 12:          // luggage
                    Trunk(set, P(-.5f, top), yaw, new Vector3(.9f, .5f, .5f)); Trunk(set, P(-.5f, top + .5f), yaw, new Vector3(.6f, .35f, .4f)); Trunk(set, P(.5f, top), yaw, new Vector3(.7f, .4f, .45f));
                    break;
                case 14: Mannequin(set, P(0f), 1.7f, 1, brown, brown, yaw); break;
                case 15: Mannequin(set, P(0f), 1.7f, 2, black, black, yaw); break;
                case 17: Mannequin(set, P(0f), 1.7f, 0, white, white, yaw); break;
                case 18:          // a globe on a stand and a stack of rolled maps
                    set[brass].Cylinder(P(-.4f, top), .03f, .4f, 8); set[brass].Lathe(P(-.4f, top), new[] { new Vector2(.15f, 0f), new Vector2(.15f, .02f), new Vector2(0f, .03f) }, 12, false, false);
                    set[Mat("GlobeBlue", new Color(.1f, .35f, .7f), .5f)].Blob(P(-.4f, top + .62f), Vector3.one * .22f, 8, 14);
                    for (int i = 0; i < 4; i++) set[canvas].Cylinder(P(.5f + i * .02f, top + .04f + i * .09f), .04f, .8f, 8, true, false);
                    break;
                case 20:          // mugs, a cap and a snow globe
                    for (int i = -2; i <= 2; i++) SouvenirShapes.Append(set[i % 2 == 0 ? red : whitePaint],SouvenirShapes.Mug(P(i * .3f, top),.1f,90f));
                    set[red].Lathe(P(-.5f, top + .22f), new[] { new Vector2(.12f, 0f), new Vector2(.1f, .08f), new Vector2(0f, .12f) }, 10, false, false);
                    set[glass].Blob(P(.5f, top + .28f), Vector3.one * .1f, 6, 10);
                    break;
                case 21: case 23:   // perfume
                    for (int i = -2; i <= 2; i++) Perfume(set, P(i * .3f, top + (i == 0 ? .3f : .0f), -.9f), 1f + (i == 0 ? .6f : 0f), yaw, i % 2 == 0 ? pink : white);
                    if (shop == 7 && bay == 2) for (int i = -3; i <= 3; i++) set[whitePaint].Blob(P(i * .12f, top + .04f, -.62f), Vector3.one * .03f, 3, 6);
                    break;
                case 22: Mannequin(set, P(0f), 1.7f, 1, white, white, yaw); break;
            }
        }

        // ---------------------------------------------------------------- inside the open shops

        static void Pendant(GeoSet set, Vector3 at)
        {
            FramedPendant(set, at, ShopGround - .2f, .24f, .24f, blackPaint);
        }

        // The café's chair (FreakwoodHillsBuilder.Furniture: a round cushioned seat, splayed legs, a curved bentwood back).
        static void Chair(GeoSet set, List<(Vector3, Vector3, Quaternion)> boxes, Vector3 at, float yaw, Material seat) => CafeChair(set, boxes, at, yaw, seat);

        // A round bistro table: a marble top on an iron column. foot is on the floor.
        static void BistroTable(GeoSet set, List<(Vector3, Vector3, Quaternion)> boxes, Vector3 foot)
        {
            set[iron].Lathe(foot, new[] { new Vector2(.27f, 0f), new Vector2(.27f, .02f), new Vector2(.06f, .06f), new Vector2(.03f, .1f), new Vector2(.03f, .68f), new Vector2(.09f, .72f) }, 12, false, false);
            set[trim].Lathe(foot + Vector3.up * .72f, new[] { new Vector2(.09f, 0f), new Vector2(.42f, 0f), new Vector2(.44f, .012f), new Vector2(.44f, .03f), new Vector2(.42f, .042f), new Vector2(0f, .042f) }, 18, false, false);
            boxes.Add((foot + Vector3.up * .38f, new Vector3(.66f, .76f, .66f), Quaternion.identity));
        }

        // A shop counter: a recessed black toe, a reeded front down its long sides, a metal band and an overhanging top. foot is
        // the centre on the floor.
        static void Counter(GeoSet set, List<(Vector3, Vector3, Quaternion)> boxes, Vector3 foot, Vector3 size, Material body, Material top, Material band)
        {
            bool alongZ = size.z > size.x;
            set[blackPaint].Box(foot + Vector3.up * .05f, new Vector3(size.x - .08f, .1f, size.z - .08f));
            float bodyHeight = size.y - .1f - .09f;
            set[body].Box(foot + Vector3.up * (.1f + bodyHeight * .5f), new Vector3(size.x, bodyHeight, size.z));
            float length = alongZ ? size.z : size.x, depth = alongZ ? size.x : size.z;
            int reeds = Mathf.RoundToInt(length / .16f);
            foreach (int s in new[] { -1, 1 })
                for (int k = 0; k < reeds; k++)
                {
                    float along = (k + .5f) / reeds * length - length * .5f;
                    var at = foot + Vector3.up * (.1f + bodyHeight * .5f) + (alongZ ? new Vector3(s * (depth * .5f + .008f), 0f, along) : new Vector3(along, 0f, s * (depth * .5f + .008f)));
                    set[body].Box(at, alongZ ? new Vector3(.016f, bodyHeight, .1f) : new Vector3(.1f, bodyHeight, .016f));
                }
            set[band].Box(foot + Vector3.up * (size.y - .075f), new Vector3(size.x + .03f, .03f, size.z + .03f));
            set[top].Bevel(foot + Vector3.up * (size.y - .03f), new Vector3(size.x + .1f, .06f, size.z + .1f), Quaternion.identity, .012f);
            boxes.Add((foot + Vector3.up * size.y * .5f, size, Quaternion.identity));
        }

        // Free-standing shop shelving: a kick plate, a centre panel in the shop's colour, three shelves down each side and end
        // posts. The souvenirs go on the shelves (ShopDecor). foot is the centre on the floor, running along x.
        static void Gondola(GeoSet set, List<(Vector3, Vector3, Quaternion)> boxes, Vector3 foot, Vector3 size, Material panel)
        {
            set[blackPaint].Box(foot + Vector3.up * .06f, new Vector3(size.x, .12f, size.z));
            set[panel].Box(foot + Vector3.up * (size.y * .5f), new Vector3(size.x, size.y, .05f));
            foreach (float y in GondolaShelves) set[whitePaint].Bevel(foot + Vector3.up * y, new Vector3(size.x, .03f, size.z), Quaternion.identity, .008f);
            foreach (int s in new[] { -1, 1 }) set[blackPaint].Box(foot + new Vector3(s * size.x * .5f, size.y * .5f, 0f), new Vector3(.04f, size.y, size.z));
            boxes.Add((foot + Vector3.up * (size.y * .5f), size, Quaternion.identity));
        }

        static readonly float[] GondolaShelves = { .42f, .85f, 1.28f };

        // Wall shelving above the dado: a back panel, uprights, three shelves with a lit strip under the top one; goods(position on
        // the shelf, a running count) stands something on each bay. from/to run along the wall face, room points out into the shop.
        static void ShelfWall(GeoSet set, List<(Vector3, Vector3, Quaternion)> boxes, Vector3 from, Vector3 to, Vector3 room, Material back, Material metal, System.Action<Vector3, int> goods)
        {
            float length = (to - from).magnitude;
            var c = (from + to) * .5f; var along = (to - from) / length; var rot = Quaternion.LookRotation(room);
            int bays = Mathf.Max(1, Mathf.RoundToInt(length / 1.15f)), count = 0;
            set[back].Box(c + Vector3.up * 2.05f + room * .04f, new Vector3(length, 1.9f, .03f), rot);
            for (int k = 0; k <= bays; k++)
                set[metal].Box(from + along * (length * k / bays) + Vector3.up * 2.05f + room * .19f, new Vector3(.035f, 1.9f, .32f), rot);
            foreach (float y in new[] { 1.3f, 1.95f, 2.6f })
            {
                set[metal].Box(c + Vector3.up * y + room * .19f, new Vector3(length, .03f, .32f), rot);
                for (int k = 0; k < bays; k++) goods(from + along * (length * (k + .5f) / bays) + Vector3.up * (y + .015f) + room * .19f, count++);
            }
            set[pendantGlow].Box(c + Vector3.up * 2.57f + room * .3f, new Vector3(length - .1f, .012f, .025f), rot);
            boxes.Add((c + Vector3.up * 1.5f + room * .18f, new Vector3(length, 3f, .36f), rot));
        }

        // A plaster panel moulding round the middle of a shop's ceiling.
        static void CeilingPanel(GeoSet set, float x0, float x1, float z0, float z1)
        {
            float y = ShopGround - .2f - .035f;
            foreach (float z in new[] { z0, z1 }) set[whitePaint].Box(new Vector3((x0 + x1) * .5f, y, z), new Vector3(x1 - x0 + .12f, .07f, .12f));
            foreach (float x in new[] { x0, x1 }) set[whitePaint].Box(new Vector3(x, y, (z0 + z1) * .5f), new Vector3(.12f, .07f, z1 - z0));
        }

        // A painted dado in the shop's own colour round the sales floor: panel, rail and skirting on both party walls and the
        // back-room partition (broken at its door). A corner shop's Rodeo Drip side has windows and a door, so it stays plain.
        static void ShopWainscot(GeoSet set, int i)
        {
            var (_, sz0, sz1, _) = L.Shops[i];
            float zc = (sz0 + sz1) * .5f, front = L.ShopFront + ShopWall, back = L.SalesBack - .1f, low = sz0 + .15f, high = sz1 - .15f;
            var (panel, rail) = i switch
            {
                0 => (Mat("WainscotCafeSage", new Color(.42f, .5f, .42f), .35f), whitePaint),
                2 => (Mat("WainscotJewellerBlack", new Color(.05f, .05f, .06f), .5f), gold),
                4 => (Mat("WainscotLouisBrown", new Color(.2f, .12f, .07f), .45f), gold),
                _ => (Mat("WainscotStarMapsRed", new Color(.42f, .07f, .08f), .4f), whitePaint),
            };
            void Run(Vector3 from, Vector3 to, Vector3 room)
            {
                float length = (to - from).magnitude; if (length < .05f) return;
                var c = (from + to) * .5f; var rot = Quaternion.LookRotation(room);
                set[panel].Box(c + Vector3.up * .55f + room * .012f, new Vector3(length, 1.1f, .024f), rot);
                set[rail].Box(c + Vector3.up * 1.12f + room * .02f, new Vector3(length, .04f, .04f), rot);
                set[blackPaint].Box(c + Vector3.up * .07f + room * .02f, new Vector3(length, .14f, .04f), rot);
                // The cove cornice under the ceiling, walked so the moulding stands out into the room.
                var p0 = from + Vector3.up * (ShopGround - .4f); var p1 = to + Vector3.up * (ShopGround - .4f);
                if (Vector3.Dot(p1 - p0, new Vector3(-room.z, 0f, room.x)) < 0f) { var swap = p0; p0 = p1; p1 = swap; }
                set[whitePaint].Extrude(new[] { p0, p1 }, CoveCornice, false, true);
            }
            if (i != 0) Run(new Vector3(front, 0f, low), new Vector3(back, 0f, low), Vector3.forward);
            if (i != 4) Run(new Vector3(front, 0f, high), new Vector3(back, 0f, high), Vector3.back);
            Run(new Vector3(back, 0f, low), new Vector3(back, 0f, zc - 3.05f), Vector3.left);
            Run(new Vector3(back, 0f, zc - 1.65f), new Vector3(back, 0f, high), Vector3.left);
        }

        // The finishing touches of an open shop, after its own fittings (ShopInterior's switch).
        static void ShopDecor(GeoSet set, List<(Vector3, Vector3, Quaternion)> boxes, Transform root, int i)
        {
            var (name, sz0, sz1, _) = L.Shops[i];
            float zc = (sz0 + sz1) * .5f, wall = L.SalesBack - .1f;
            foreach (float dz in new[] { -4f, 0f, 4f }) Pendant(set, new Vector3(40.5f, ShopGround - 1.1f, zc + dz));
            foreach (float dz in new[] { -2f, 2f }) Pendant(set, new Vector3(44f, ShopGround - 1.1f, zc + dz));
            var gilt = new Color(.82f, .64f, .3f);
            float wallLow = sz0 + .15f, wallHigh = sz1 - .15f;
            ShopWainscot(set, i);
            CeilingPanel(set, L.ShopFront + 2.2f, wall - 1.8f, wallLow + 1.8f, wallHigh - 1.8f);
            switch (i)
            {
                case 0:   // the café
                {
                    var cushion = Mat("CafeChair", new Color(.2f, .45f, .3f), .3f);
                    Rug(set, new Vector3(39.3f, .02f, zc), 5.6f, 10.6f, rugCream, cushion, gold);
                    foreach (var (x, z) in new[] { (37.5f, sz0 + 2.5f), (41f, sz0 + 2.5f), (37.5f, sz1 - 2.5f), (41f, sz1 - 2.5f), (39.3f, zc) })
                    {
                        Chair(set, boxes, new Vector3(x, 0, z + .75f), 180f, cushion); Chair(set, boxes, new Vector3(x, 0, z - .75f), 0f, cushion);
                        set[bottleClear].Cylinder(new Vector3(x, .76f, z), .03f, .12f, 8, false, false);
                        set[flowerPink].Blob(new Vector3(x, .94f, z), Vector3.one * .07f, 3, 6);
                    }
                    // A brass foot-rail along the pastry counter and a back cabinet with the espresso machine on it.
                    Rod(set, gold, new Vector3(44.88f, .18f, zc + .08f), new Vector3(44.88f, .18f, zc + 5.92f), .02f, 8);
                    foreach (float rz in new[] { .25f, 3f, 5.75f })
                    {
                        set[gold].Cylinder(new Vector3(44.88f, 0f, zc + rz), .016f, .18f, 6);
                        set[gold].Box(new Vector3(44.94f, .18f, zc + rz), new Vector3(.12f, .022f, .022f));
                    }
                    CafeFixtureShapes.Append(set[whitePaint], CafeFixtureShapes.Cabinet(new Vector3(47.45f,1f,zc+5.3f)));
                    boxes.Add((new Vector3(47.45f, .5f, zc + 5.3f), new Vector3(.8f, 1f, 2.2f), Quaternion.identity));
                    CafeFixtureShapes.Append(set[chrome], CafeFixtureShapes.Machine(new Vector3(47.45f, 1f, zc + 5.3f)));
                    CafeFixtureShapes.Append(set[blackPaint], CafeFixtureShapes.WarmingTray(new Vector3(47.45f, 1f, zc + 5.3f)));
                    EspressoBar(set, new Vector3(47.45f, 1f, zc + 5.3f));
                    Cake(set, new Vector3(45.5f, 1.1f, zc + 3.6f), .22f, Mat("CakeChocolate", new Color(.28f, .14f, .08f), .3f), Mat("CakePink", new Color(.95f, .6f, .7f), .3f));
                    Cake(set, new Vector3(45.5f, 1.1f, zc + 2.2f), .26f, Mat("CakeCream", new Color(.96f, .9f, .75f), .3f), Mat("CakePink", new Color(.95f, .6f, .7f), .3f));
                    // The brass-framed chalkboard menu over the counter, flanking sconces, canvases and bay trees.
                    set[blackPaint].Bevel(new Vector3(wall - .02f, 2.55f, zc + 3f), new Vector3(.04f, 1.1f, 5.4f), Quaternion.identity, .01f);
                    foreach (float cy in new[] { 1.98f, 3.12f }) set[gold].Box(new Vector3(wall - .025f, cy, zc + 3f), new Vector3(.05f, .04f, 5.5f));
                    foreach (float cz in new[] { .27f, 5.73f }) set[gold].Box(new Vector3(wall - .025f, 2.55f, zc + cz), new Vector3(.05f, 1.18f, .04f));
                    foreach (float sz in new[] { -.05f, 6.05f }) Sconce(set, new Vector3(wall, 2.55f, zc + sz), Vector3.left);
                    SignText(root, "THE POISON IVY", new Vector3(wall - .05f, 2.8f, zc + 3f), 90f, .09f, gilt);

                    // Brass gallery picture-lights over the menu chalkboard, floating walnut back-bar shelf & counter pendants.
                    var cafeWalnut = Mat("CafeWalnut", new Color(.22f, .12f, .07f), .32f);
                    var cafeGreen = Mat("CafeSageShade", new Color(.08f, .24f, .16f), .45f);
                    var warmBulb = Mat("WarmBulbGlow", new Color(1f, .92f, .7f), .8f);
                    var syrupRed = Mat("SyrupBerry", new Color(.55f, .08f, .12f), .75f);
                    var syrupGreen = Mat("SyrupMint", new Color(.1f, .42f, .18f), .75f);
                    var syrupAmber = Mat("SyrupCaramel", new Color(.65f, .36f, .08f), .75f);
                    var creamCeramic = Mat("CafePorcelain", new Color(.94f, .92f, .86f), .65f);
                    foreach (float lz in new[] { zc + 1.55f, zc + 4.45f })
                    {
                        Rod(set, gold, new Vector3(wall - .01f, 3.22f, lz - .35f), new Vector3(wall - .18f, 3.22f, lz - .35f), .012f, 8);
                        Rod(set, gold, new Vector3(wall - .01f, 3.22f, lz + .35f), new Vector3(wall - .18f, 3.22f, lz + .35f), .012f, 8);
                        Rod(set, gold, new Vector3(wall - .18f, 3.22f, lz - .52f), new Vector3(wall - .18f, 3.22f, lz + .52f), .024f, 10);
                        set[warmBulb].Box(new Vector3(wall - .17f, 3.195f, lz), new Vector3(.02f, .014f, .92f));
                    }
                    // Walnut & brass floating back-bar shelf clear of the espresso machine at zc + 5.3f.
                    set[cafeWalnut].Bevel(new Vector3(wall - .18f, 1.62f, zc + 2.35f), new Vector3(.34f, .045f, 3.35f), Quaternion.identity, .008f);
                    Rod(set, gold, new Vector3(wall - .33f, 1.665f, zc + .72f), new Vector3(wall - .33f, 1.665f, zc + 3.98f), .009f, 8);
                    foreach (float bz in new[] { zc + .85f, zc + 2.35f, zc + 3.85f })
                    {
                        set[gold].Box(new Vector3(wall - .12f, 1.53f, bz), new Vector3(.22f, .14f, .025f));
                        set[gold].Box(new Vector3(wall - .33f, 1.645f, bz), new Vector3(.018f, .04f, .018f));
                    }
                    Material[] syrups = { syrupRed, syrupAmber, syrupGreen, syrupAmber };
                    for (int si = 0; si < syrups.Length; si++)
                    {
                        float syz = zc + .98f + si * .2f;
                        set[syrups[si]].Lathe(new Vector3(wall - .18f, 1.643f, syz), new[] { new Vector2(.036f, 0f), new Vector2(.036f, .15f), new Vector2(.015f, .19f), new Vector2(.014f, .21f) }, 10, true, true);
                        set[gold].Lathe(new Vector3(wall - .18f, 1.853f, syz), new[] { new Vector2(.012f, 0f), new Vector2(.012f, .04f), new Vector2(.022f, .045f) }, 8, true, true);
                    }
                    for (int ci = 0; ci < 3; ci++)
                    {
                        float cz = zc + 2.0f + ci * .34f;
                        set[creamCeramic].Lathe(new Vector3(wall - .18f, 1.643f, cz), new[] { new Vector2(.068f, 0f), new Vector2(.072f, .016f), new Vector2(.045f, .02f), new Vector2(.048f, .12f), new Vector2(.038f, .125f), new Vector2(.046f, .22f) }, 12, true, true);
                    }
                    foreach (float jz in new[] { zc + 3.25f, zc + 3.65f })
                    {
                        set[creamCeramic].Lathe(new Vector3(wall - .18f, 1.643f, jz), new[] { new Vector2(.068f, 0f), new Vector2(.068f, .21f) }, 12, true, true);
                        set[gold].Lathe(new Vector3(wall - .18f, 1.853f, jz), new[] { new Vector2(.074f, 0f), new Vector2(.072f, .028f), new Vector2(.02f, .045f) }, 12, true, true);
                    }
                    // Paired emerald-and-brass café counter pendants raised cleanly above the chalkboard sightline.
                    foreach (float pz in new[] { zc + 1.45f, zc + 4.55f })
                    {
                        set[gold].Box(new Vector3(45.5f, (ShopGround + 3.48f) * .5f, pz), new Vector3(.02f, ShopGround - 3.48f, .02f));
                        set[cafeGreen].Lathe(new Vector3(45.5f, 3.28f, pz), new[] { new Vector2(.22f, 0f), new Vector2(.16f, .14f), new Vector2(.05f, .21f) }, 14, true, true);
                        set[gold].Lathe(new Vector3(45.5f, 3.275f, pz), new[] { new Vector2(.228f, 0f), new Vector2(.224f, .018f) }, 14, true, true);
                        set[warmBulb].Blob(new Vector3(45.5f, 3.26f, pz), Vector3.one * .055f, 6, 10);
                    }
                    // Framed botanical-green & brass wall panelling balancing the wall space right of the back door.
                    float cPanZ = wallLow + 1.65f;
                    set[cafeGreen].Box(new Vector3(wall - .01f, 2.4f, cPanZ), new Vector3(.02f, 1.55f, 1.65f));
                    foreach (float gy in new[] { 1.62f, 3.18f }) set[gold].Box(new Vector3(wall - .022f, gy, cPanZ), new Vector3(.028f, .032f, 1.72f));
                    foreach (int e in new[] { -1, 1 }) set[gold].Box(new Vector3(wall - .022f, 2.4f, cPanZ + e * .84f), new Vector3(.028f, 1.6f, .032f));
                    SignText(root, "TODAY: PISTACHIO LATTE  $19", new Vector3(wall - .05f, 2.3f, zc + 3f), 90f, .045f, new Color(.9f, .88f, .8f));
                    foreach (var (x, cell) in new[] { (37.6f, 3), (41f, 6), (44.4f, 1) })
                    {
                        Painting(set, new Vector3(x, 2.35f, wallHigh), Vector3.back, 1.7f, 1.2f, cell);
                        if (cell != 1) Sconce(set, new Vector3(x + 1.7f, 2.2f, wallHigh), Vector3.back);
                    }
                    Topiary(set, new Vector3(36f, 0f, wallHigh - .6f), .7f);
                    boxes.Add((new Vector3(36f, .5f, wallHigh - .6f), new Vector3(.6f, 1f, .6f), Quaternion.identity));
                    break;
                }
                case 2:   // the jeweller: gems on the cases, a chandelier, framed boutique plaque & sconces
                    foreach (var (x, z, sx, sz) in new[] { (42f, sz0 + 3f, 5f, .7f), (42f, sz1 - 3f, 5f, .7f), (46f, zc, .7f, 7f) })
                        for (int k = 0; k < 7; k++)
                        {
                            float t = (k - 3f) / 3f;
                            Gem(set, new Vector3(x + (sx > sz ? t * (sx * .5f - .3f) : 0f), 1.01f, z + (sz > sx ? t * (sz * .5f - .3f) : 0f)), .6f);
                        }
                    Chandelier(set, new Vector3(42f, ShopGround - .25f, zc), .9f, .9f);
                    var iceLacquer = Mat("BlackLacquer", new Color(.02f, .02f, .025f), .65f, .1f);
                    var iceVelvet = Mat("IceVelvetDeck", new Color(.03f, .035f, .06f), .08f);
                    var iceLed = Mat("IceCaseLed", new Color(1f, .96f, .86f), .9f);
                    set[gold].Bevel(new Vector3(wall - .01f, 2.6f, zc + 3f), new Vector3(.03f, 1.02f, 3.62f), Quaternion.identity, .008f);
                    set[iceLacquer].Bevel(new Vector3(wall - .022f, 2.6f, zc + 3f), new Vector3(.025f, .92f, 3.5f), Quaternion.identity, .006f);
                    SignText(root, "I C E", new Vector3(wall - .048f, 2.6f, zc + 3f), 90f, .22f, gilt);
                    foreach (float dz in new[] { .8f, 5.2f }) Sconce(set, new Vector3(wall, 2.6f, zc + dz), Vector3.left);
                    // Gallery picture-light rail above "I C E" & flanking fluted ebony-and-gold pilasters.
                    Rod(set, gold, new Vector3(wall - .01f, 3.24f, zc + 1.85f), new Vector3(wall - .2f, 3.24f, zc + 1.85f), .012f, 8);
                    Rod(set, gold, new Vector3(wall - .01f, 3.24f, zc + 4.15f), new Vector3(wall - .2f, 3.24f, zc + 4.15f), .012f, 8);
                    Rod(set, gold, new Vector3(wall - .2f, 3.24f, zc + 1.65f), new Vector3(wall - .2f, 3.24f, zc + 4.35f), .024f, 10);
                    set[iceLed].Box(new Vector3(wall - .19f, 3.215f, zc + 3f), new Vector3(.02f, .014f, 2.5f));
                    foreach (float pilZ in new[] { zc + .32f, zc + 5.68f })
                    {
                        set[iceLacquer].Box(new Vector3(wall - .025f, 2.65f, pilZ), new Vector3(.05f, 2.95f, .18f));
                        set[gold].Box(new Vector3(wall - .03f, 1.18f, pilZ), new Vector3(.06f, .08f, .21f));
                        set[gold].Box(new Vector3(wall - .03f, 4.1f, pilZ), new Vector3(.06f, .08f, .21f));
                        set[gold].Box(new Vector3(wall - .052f, 2.64f, pilZ), new Vector3(.018f, 2.8f, .022f));
                    }
                    // Inlaid ebony-lacquer architectural gallery panels with inner brass pinstripes, diamond crest medallions & picture lights.
                    foreach (float pz in new[] { wallLow + 1.5f, wallHigh - 1.5f })
                    {
                        set[iceLacquer].Box(new Vector3(wall - .012f, 2.65f, pz), new Vector3(.024f, 1.96f, 2.16f));
                        set[gold].Box(new Vector3(wall - .02f, 3.65f, pz), new Vector3(.032f, .04f, 2.24f));
                        set[gold].Box(new Vector3(wall - .02f, 1.65f, pz), new Vector3(.032f, .04f, 2.24f));
                        foreach (int e in new[] { -1, 1 }) set[gold].Box(new Vector3(wall - .02f, 2.65f, pz + e * 1.1f), new Vector3(.032f, 2.04f, .04f));
                        foreach (float iy in new[] { 1.88f, 3.42f }) set[gold].Box(new Vector3(wall - .025f, iy, pz), new Vector3(.026f, .022f, 1.72f));
                        foreach (int e in new[] { -1, 1 }) set[gold].Box(new Vector3(wall - .025f, 2.65f, pz + e * .85f), new Vector3(.026f, 1.56f, .022f));
                        set[gold].Box(new Vector3(wall - .028f, 2.65f, pz), new Vector3(.02f, .36f, .36f), Quaternion.Euler(45f, 0f, 0f));
                        set[iceLacquer].Box(new Vector3(wall - .034f, 2.65f, pz), new Vector3(.02f, .24f, .24f), Quaternion.Euler(45f, 0f, 0f));
                        set[iceLed].Box(new Vector3(wall - .04f, 2.65f, pz), new Vector3(.018f, .1f, .1f), Quaternion.Euler(45f, 0f, 0f));
                        Rod(set, gold, new Vector3(wall - .01f, 3.76f, pz - .35f), new Vector3(wall - .14f, 3.76f, pz - .35f), .01f, 8);
                        Rod(set, gold, new Vector3(wall - .01f, 3.76f, pz + .35f), new Vector3(wall - .14f, 3.76f, pz + .35f), .01f, 8);
                        Rod(set, gold, new Vector3(wall - .14f, 3.76f, pz - .5f), new Vector3(wall - .14f, 3.76f, pz + .5f), .018f, 10);
                        set[iceLed].Box(new Vector3(wall - .13f, 3.74f, pz), new Vector3(.018f, .012f, .88f));
                    }
                    // Brushed-gold plinth toe-kicks, brass vitrine corners, warm upper LED bars & midnight-velvet display decks on all 3 cases.
                    foreach (var vc in new[] { (42f, sz0 + 3f, 5f, .7f), (42f, sz1 - 3f, 5f, .7f), (46f, zc, .7f, 7f) })
                    {
                        float vx = vc.Item1, vz = vc.Item2, vsx = vc.Item3, vsz = vc.Item4;
                        set[gold].Box(new Vector3(vx, .035f, vz), new Vector3(vsx + .035f, .07f, vsz + .035f));
                        set[iceVelvet].Box(new Vector3(vx, 1.015f, vz), new Vector3(vsx - .12f, .03f, vsz - .12f));
                        foreach (int e in new[] { -1, 1 })
                        {
                            set[gold].Box(new Vector3(vx, 1.46f, vz + e * (vsz * .5f - .03f)), new Vector3(vsx - .03f, .025f, .028f));
                            set[gold].Box(new Vector3(vx + e * (vsx * .5f - .03f), 1.46f, vz), new Vector3(.028f, .025f, vsz - .03f));
                        }
                        if (vsx > vsz) set[iceLed].Box(new Vector3(vx, 1.445f, vz), new Vector3(vsx - .16f, .016f, .04f));
                        else set[iceLed].Box(new Vector3(vx, 1.445f, vz), new Vector3(.04f, .016f, vsz - .16f));
                        foreach (int ex in new[] { -1, 1 })
                            foreach (int ez in new[] { -1, 1 })
                                set[gold].Box(new Vector3(vx + ex * (vsx * .5f - .03f), 1.23f, vz + ez * (vsz * .5f - .03f)), new Vector3(.024f, .46f, .024f));
                    }
                    // Black lacquered wall cases of stones and watch boxes down both party walls, a black rug with a gold ring.
                    foreach (var (z, room) in new[] { (wallLow, Vector3.forward), (wallHigh, Vector3.back) })
                        ShelfWall(set, boxes, new Vector3(37.2f, 0f, z), new Vector3(46.8f, 0f, z), room, iceLacquer, gold, (at, k) =>
                        {
                            if (k % 2 == 0) Gem(set, at, .5f);
                            else { set[Mat("GarmentBlack", new Color(.05f, .05f, .06f), .2f)].Bevel(at + Vector3.up * .06f, new Vector3(.2f, .12f, .16f), Quaternion.identity, .012f); set[gold].Box(at + Vector3.up * .125f, new Vector3(.08f, .01f, .08f)); }
                        });
                    RoundRug(set, new Vector3(42f, .02f, zc), 3.4f, Mat("RugBlack", new Color(.03f, .03f, .035f), .08f), gold);
                    break;
                case 4:   // Louis Vuittone Deaf: garments on the racks, luggage by the windows, framed walnut logo plaque & sconces
                {
                    var tones = new[] { Mat("GarmentRed", new Color(.7f, .08f, .1f), .3f), Mat("GarmentBoucle", new Color(.95f, .94f, .9f), .25f), Mat("GarmentBrown", new Color(.38f, .22f, .12f), .3f), Mat("GarmentYellow", new Color(.95f, .75f, .15f), .3f) };
                    // Hung across the rail on brass hangers, each coat a little shorter or longer than the next.
                    foreach (float z in new[] { sz0 + 3.5f, zc, sz1 - 3.5f })
                        for (int k = 0; k < 13; k++)
                        {
                            float x = 40.5f + (k - 6f) * .22f, length = .82f + (k * 5 % 3) * .1f;
                            BoutiqueGarmentShapes.Append(set[tones[(k + Mathf.Abs(Mathf.RoundToInt(z))) % tones.Length]],BoutiqueGarmentShapes.Coat(new Vector3(x,1.45f-length,z),length,k));
                            BoutiqueGarmentShapes.Append(set[gold],BoutiqueGarmentShapes.Hanger(new Vector3(x,1.5f,z)));
                        }
                    foreach (float z in new[] { sz0 + 1.5f, sz1 - 1.5f })
                    {
                        Trunk(set, new Vector3(37f, 0f, z), 0f, new Vector3(.55f, .6f, .9f)); boxes.Add((new Vector3(37f, .3f, z), new Vector3(.55f, .6f, .9f), Quaternion.identity));
                        Trunk(set, new Vector3(37f, .6f, z), 0f, new Vector3(.45f, .35f, .7f));
                    }
                    set[gold].Bevel(new Vector3(wall - .01f, 2.6f, zc + 3f), new Vector3(.03f, 1.02f, 3.42f), Quaternion.identity, .008f);
                    set[doorWood].Bevel(new Vector3(wall - .022f, 2.6f, zc + 3f), new Vector3(.025f, .92f, 3.3f), Quaternion.identity, .006f);
                    SignText(root, "L V D", new Vector3(wall - .048f, 2.6f, zc + 3f), 90f, .2f, gilt);
                    foreach (float dz in new[] { .9f, 5.1f }) Sconce(set, new Vector3(wall, 2.6f, zc + dz), Vector3.left);
                    // Classical wall moulding frames along the upper shop party wall.
                    for (float px = 37.5f; px <= 46.5f; px += 3f)
                    {
                        set[gold].Box(new Vector3(px, 3.65f, wallHigh - .012f), new Vector3(2.2f, .035f, .02f));
                        set[gold].Box(new Vector3(px, 1.65f, wallHigh - .012f), new Vector3(2.2f, .035f, .02f));
                        foreach (int e in new[] { -1, 1 }) set[gold].Box(new Vector3(px + e * 1.08f, 2.65f, wallHigh - .012f), new Vector3(.035f, 2.0f, .02f));
                    }
                    // Couture gallery upgrades visible in LVD: plaque light, south wall frames & handbag lights, travertine cash wrap.
                    var lvdCream = Mat("LvdTravertine", new Color(.92f, .88f, .8f), .55f);
                    var lvdLed = Mat("LvdWarmLed", new Color(1f, .94f, .76f), .85f);
                    Rod(set, gold, new Vector3(wall - .01f, 3.24f, zc + 1.9f), new Vector3(wall - .18f, 3.24f, zc + 1.9f), .012f, 8);
                    Rod(set, gold, new Vector3(wall - .01f, 3.24f, zc + 4.1f), new Vector3(wall - .18f, 3.24f, zc + 4.1f), .012f, 8);
                    Rod(set, gold, new Vector3(wall - .18f, 3.24f, zc + 1.7f), new Vector3(wall - .18f, 3.24f, zc + 4.3f), .022f, 10);
                    set[lvdLed].Box(new Vector3(wall - .17f, 3.215f, zc + 3f), new Vector3(.02f, .014f, 2.4f));
                    // Rich dark-walnut inlaid panel with cream mat border & double gold moulding over the trunks on wallLow.
                    float lvdTrX = 37.2f;
                    set[lvdCream].Box(new Vector3(lvdTrX, 2.65f, wallLow + .01f), new Vector3(2.04f, 1.9f, .02f));
                    set[doorWood].Box(new Vector3(lvdTrX, 2.65f, wallLow + .018f), new Vector3(1.52f, 1.4f, .02f));
                    foreach (float iy in new[] { 1.94f, 3.36f }) set[gold].Box(new Vector3(lvdTrX, iy, wallLow + .024f), new Vector3(1.56f, .025f, .024f));
                    foreach (int e in new[] { -1, 1 }) set[gold].Box(new Vector3(lvdTrX + e * .76f, 2.65f, wallLow + .024f), new Vector3(.025f, 1.44f, .024f));
                    foreach (float gy in new[] { 1.65f, 3.65f }) set[gold].Box(new Vector3(lvdTrX, gy, wallLow + .024f), new Vector3(2.2f, .038f, .028f));
                    foreach (int e in new[] { -1, 1 }) set[gold].Box(new Vector3(lvdTrX + e * 1.08f, 2.65f, wallLow + .024f), new Vector3(.038f, 2.04f, .028f));
                    Sconce(set, new Vector3(lvdTrX, 2.7f, wallLow), Vector3.forward);
                    // Overhead brass gallery light bar illuminating the handbag ShelfWall on wallLow.
                    for (float gx = 40.5f; gx <= 44.5f; gx += 2f)
                    {
                        Rod(set, gold, new Vector3(gx, 3.18f, wallLow + .01f), new Vector3(gx, 3.18f, wallLow + .26f), .012f, 8);
                        Rod(set, gold, new Vector3(gx - .75f, 3.18f, wallLow + .26f), new Vector3(gx + .75f, 3.18f, wallLow + .26f), .02f, 10);
                        set[lvdLed].Box(new Vector3(gx, 3.16f, wallLow + .25f), new Vector3(1.36f, .014f, .02f));
                    }
                    // Travertine countertop, brass toe-kick & rail, POS register, stacked hatboxes & twin brass counter lamps.
                    set[gold].Box(new Vector3(46f, .035f, zc + 2.5f), new Vector3(.84f, .07f, 3.04f));
                    Rod(set, gold, new Vector3(45.54f, .16f, zc + 1.08f), new Vector3(45.54f, .16f, zc + 3.92f), .015f, 8);
                    set[lvdCream].Bevel(new Vector3(46f, 1.125f, zc + 2.5f), new Vector3(.88f, .05f, 3.08f), Quaternion.identity, .008f);
                    foreach (float lz in new[] { zc + 1.32f, zc + 3.68f })
                    {
                        set[gold].Lathe(new Vector3(46f, 1.15f, lz), new[] { new Vector2(.08f, 0f), new Vector2(.08f, .028f), new Vector2(.018f, .04f), new Vector2(.016f, .29f), new Vector2(.14f, .31f), new Vector2(.12f, .4f), new Vector2(.04f, .42f) }, 14, true, true);
                        set[lvdLed].Blob(new Vector3(46f, 1.42f, lz), Vector3.one * .045f, 6, 10);
                    }
                    set[blackPaint].Bevel(new Vector3(46f, 1.24f, zc + 2.15f), new Vector3(.26f, .18f, .34f), Quaternion.identity, .01f);
                    set[gold].Box(new Vector3(45.92f, 1.17f, zc + 2.15f), new Vector3(.3f, .04f, .38f));
                    set[lvdCream].Lathe(new Vector3(46f, 1.15f, zc + 3.05f), new[] { new Vector2(.18f, 0f), new Vector2(.18f, .23f) }, 16, true, true);
                    set[gold].Lathe(new Vector3(46f, 1.34f, zc + 3.05f), new[] { new Vector2(.188f, 0f), new Vector2(.188f, .045f) }, 16, true, true);
                    set[lvdCream].Lathe(new Vector3(46f, 1.385f, zc + 3.05f), new[] { new Vector2(.13f, 0f), new Vector2(.13f, .155f) }, 16, true, true);
                    set[gold].Lathe(new Vector3(46f, 1.51f, zc + 3.05f), new[] { new Vector2(.136f, 0f), new Vector2(.136f, .035f) }, 16, true, true);
                    // Weighted walnut-and-gold base runner bars under the 3 couture clothing racks.
                    foreach (float rz in new[] { sz0 + 3.5f, zc, sz1 - 3.5f })
                    {
                        set[doorWood].Box(new Vector3(40.5f, .016f, rz), new Vector3(3.15f, .024f, .14f));
                        set[gold].Box(new Vector3(40.5f, .029f, rz), new Vector3(3.1f, .008f, .06f));
                    }
                    // Handbags in walnut wall cases, a runner down the racks, a tall mirror by the fitting rooms.
                    ShelfWall(set, boxes, new Vector3(38.6f, 0f, wallLow), new Vector3(46.2f, 0f, wallLow), Vector3.forward, doorWood, gold, (at, k) =>
                        Handbag(set, at, 0f, tones[k % tones.Length], .34f + (k % 3) * .04f));
                    Rug(set, new Vector3(40.5f, .02f, zc), 5f, 11f, Mat("RugChestnut", new Color(.24f, .14f, .08f), .06f), rugCream, gold);
                    Mirror(set, new Vector3(wall, 1.5f, zc + 5.6f), Vector3.left, 1.1f, 2.2f);
                    break;
                }
                case 6:   // Star Maps & More: souvenirs on the shelves, a globe, posters
                {
                    foreach (float z in new[] { sz0 + 4f, zc, sz1 - 4f })
                        foreach (float shelf in GondolaShelves)
                            foreach (int side in new[] { -1, 1 })
                                for (int k = 0; k < 8; k++)
                                {
                                    int mix = k + Mathf.RoundToInt(shelf * 10f) + side;
                                    var at = new Vector3(40.5f + (k - 3.5f) * .52f, shelf + .015f, z + side * .2f);
                                    if (mix % 4 == 3)
                                    {
                                        int variant = k + Mathf.RoundToInt(z) + Mathf.RoundToInt(shelf * 100f) + side;
                                        SouvenirShapes.Append(set[whitePaint],SouvenirMapShapes.Panel(at,side));
                                        SouvenirShapes.Append(set[brass],SouvenirMapShapes.Frame(at,side,variant));
                                        SouvenirShapes.Append(set[flowerRed],SouvenirMapShapes.Route(at,side,variant));
                                    }
                                    else if (mix % 4 == 2) SouvenirShapes.Append(set[brass],SouvenirShapes.Tin(at,.11f));
                                    else SouvenirShapes.Append(set[mix % 4 == 0 ? flowerRed : whitePaint],SouvenirShapes.Mug(at,.11f,0,mix % 4 == 0));
                                }
                    var starGlobe = Mat("GlobeBlue", new Color(.1f, .35f, .7f), .5f);
                    var starCrimson = Mat("StarMapsCrimson", new Color(.48f, .05f, .08f), .18f);
                    var starCarpet = Mat("StarMapsCarpet", new Color(.36f, .04f, .06f), .08f);
                    var starCream = Mat("StarMapsCream", new Color(.92f, .86f, .74f), .18f);
                    var starWalnut = Mat("StarMapsWalnut", new Color(.2f, .1f, .06f), .35f);
                    var starLed = Mat("StarMapsLed", new Color(1f, .92f, .72f), .85f);
                    set[starGlobe].Blob(new Vector3(46f, 1.38f, zc - 3f), Vector3.one * .22f, 8, 14);
                    // Turned walnut & brass meridian cradle grounding the globe to the checkout counter.
                    set[starWalnut].Lathe(new Vector3(46f, 1.1f, zc - 3f), new[] { new Vector2(.13f, 0f), new Vector2(.12f, .028f), new Vector2(.045f, .04f) }, 14, true, true);
                    set[gold].Lathe(new Vector3(46f, 1.14f, zc - 3f), new[] { new Vector2(.032f, 0f), new Vector2(.022f, .035f) }, 10, true, true);
                    Rod(set, gold, new Vector3(46f, 1.15f, zc - 3.24f), new Vector3(46f, 1.61f, zc - 2.76f), .012f, 8);
                    Rod(set, gold, new Vector3(46f, 1.62f, zc - 3f), new Vector3(46f, 1.62f, zc - 2.76f), .014f, 8);
                    Rod(set, gold, new Vector3(46f, 1.15f, zc - 3.24f), new Vector3(46f, 1.15f, zc - 3f), .014f, 8);
                    // Counter brass toe-kick, customer handbag rail, POS checkout screen & tiered souvenir map rack.
                    set[gold].Box(new Vector3(46f, .035f, zc - 3f), new Vector3(.84f, .07f, 3.04f));
                    Rod(set, gold, new Vector3(45.54f, .16f, zc - 4.42f), new Vector3(45.54f, .16f, zc - 1.58f), .015f, 8);
                    set[blackPaint].Bevel(new Vector3(46f, 1.22f, zc - 2.02f), new Vector3(.24f, .2f, .32f), Quaternion.identity, .01f);
                    set[gold].Box(new Vector3(45.92f, 1.15f, zc - 2.02f), new Vector3(.28f, .04f, .36f));
                    set[gold].Box(new Vector3(46f, 1.13f, zc - 3.92f), new Vector3(.38f, .06f, .52f));
                    for (int pi = 0; pi < 3; pi++)
                    {
                        float px = 45.88f + pi * .11f;
                        set[pi % 2 == 0 ? starCrimson : starCream].Box(new Vector3(px, 1.22f + pi * .04f, zc - 3.92f), new Vector3(.02f, .18f, .4f));
                    }
                    // Crimson & gold Hollywood aisle runner rug beneath the 3 gondolas.
                    Rug(set, new Vector3(40.5f, .01f, zc), 6.2f, Mathf.Max(8.5f, sz1 - sz0 - 4.2f), starCarpet, starCream, gold);
                    // Brass crown toppers with crimson/gold badges, plinth trim & framed Walk-of-Fame promo posters on both end-caps.
                    foreach (float gz in new[] { sz0 + 4f, zc, sz1 - 4f })
                    {
                        set[gold].Box(new Vector3(40.5f, .03f, gz), new Vector3(4.54f, .06f, .74f));
                        set[gold].Box(new Vector3(40.5f, 1.62f, gz), new Vector3(4.52f, .04f, .72f));
                        set[blackPaint].Bevel(new Vector3(40.5f, 1.74f, gz), new Vector3(3.6f, .2f, .06f), Quaternion.identity, .008f);
                        set[starCrimson].Box(new Vector3(40.5f, 1.74f, gz), new Vector3(2.4f, .13f, .07f));
                        set[gold].Box(new Vector3(40.5f, 1.74f, gz), new Vector3(1.1f, .09f, .078f));
                        set[gold].Box(new Vector3(40.5f, 1.85f, gz), new Vector3(3.64f, .028f, .08f));
                        foreach (int ex in new[] { -1, 1 })
                        {
                            float exPos = 40.5f + ex * 2.275f;
                            set[gold].Bevel(new Vector3(exPos, .94f, gz), new Vector3(.032f, .98f, .52f), Quaternion.identity, .006f);
                            set[starCream].Box(new Vector3(exPos + ex * .006f, .94f, gz), new Vector3(.025f, .88f, .44f));
                            set[starCrimson].Box(new Vector3(exPos + ex * .01f, 1.04f, gz), new Vector3(.02f, .42f, .34f));
                            set[gold].Box(new Vector3(exPos + ex * .014f, 1.04f, gz), new Vector3(.02f, .2f, .2f));
                            set[blackPaint].Box(new Vector3(exPos + ex * .01f, .68f, gz), new Vector3(.02f, .16f, .34f));
                        }
                    }
                    // Hollywood marquee header plaque & picture light on the wall above the red checkout counter.
                    float mqZ = zc - 4.6f;
                    set[gold].Bevel(new Vector3(wall - .01f, 2.75f, mqZ), new Vector3(.03f, .92f, 3.32f), Quaternion.identity, .008f);
                    set[blackPaint].Bevel(new Vector3(wall - .022f, 2.75f, mqZ), new Vector3(.025f, .82f, 3.2f), Quaternion.identity, .006f);
                    SignText(root, "STAR MAPS & MORE", new Vector3(wall - .048f, 2.75f, mqZ), 90f, .078f, gilt);
                    Rod(set, gold, new Vector3(wall - .01f, 3.3f, mqZ - .95f), new Vector3(wall - .18f, 3.3f, mqZ - .95f), .012f, 8);
                    Rod(set, gold, new Vector3(wall - .01f, 3.3f, mqZ + .95f), new Vector3(wall - .18f, 3.3f, mqZ + .95f), .012f, 8);
                    Rod(set, gold, new Vector3(wall - .18f, 3.3f, mqZ - 1.15f), new Vector3(wall - .18f, 3.3f, mqZ + 1.15f), .022f, 10);
                    set[starLed].Box(new Vector3(wall - .17f, 3.275f, mqZ), new Vector3(.02f, .014f, 2.15f));
                    Painting(set, new Vector3(wall, 2.4f, zc), Vector3.left, 1.5f, 1.5f, 0);
                    Painting(set, new Vector3(wall, 2.4f, zc + 2.5f), Vector3.left, 1.5f, 1.5f, 5);
                    Painting(set, new Vector3(wall, 2.4f, zc + 5f), Vector3.left, 1.5f, 1.5f, 7);
                    // Shelves of mugs and snow globes down one party wall, more posters down the other.
                    ShelfWall(set, boxes, new Vector3(37.2f, 0f, wallHigh), new Vector3(46.8f, 0f, wallHigh), Vector3.back, Mat("StarMapsRed", new Color(.75f, .1f, .12f), .45f), brass, (at, k) =>
                    {
                        if (k % 3 == 2) { set[glass].Blob(at + Vector3.up * .09f, Vector3.one * .08f, 4, 8); set[blackPaint].Cylinder(at, .07f, .03f, 8, true, false); }
                        else foreach (float d in new[] { -.14f, .14f }) SouvenirShapes.Append(set[k % 3 == 0 ? whitePaint : flowerRed],SouvenirShapes.Mug(at + Vector3.right * d,.1f,0,k % 3 == 1));
                    });
                    foreach (var (x, cell) in new[] { (38f, 2), (41.2f, 4), (44.4f, 6) })
                        Painting(set, new Vector3(x, 2.4f, wallLow), Vector3.forward, 1.5f, 1.5f, cell);
                    break;
                }
            }
        }

        // ---------------------------------------------------------------- the Walk of Fame's names

        // A name on every sixth star, in dark red lettering lying on the terrazzo (one row reads one way, the other the other).
        static void StarNames()
        {
            string[] names = { "THE HOST", "BABY OIL", "NO RECEIPTS", "FREAK OFF", "BLACKOUT", "WHITE SUIT", "AFTER HOURS", "VIP ONLY", "THE FEDS", "LAST CALL", "HYPE MAN", "BASS DROP",
                               "RED CARPET", "GUEST LIST", "VALET", "PAPARAZZI", "LOTION", "SECURITY", "SPRAY", "RUSH", "THE SWITCH", "SOLD OUT", "FRONT ROW", "ENCORE" };
            var root = Group(blvdRoot, "Walk of Fame names");
            var ink = new Color(.36f, .22f, .08f);   // brass lettering, inside the star
            int n = 0;
            foreach (float x in new[] { L.WalkWest + 2.2f, L.WalkEast - 2.2f })
                for (float z = -L.Fence + 1f; z < L.Fence - 1f; z += 2f)
                {
                    if (Mathf.Abs(z) < 1.2f) continue;
                    if (Mathf.RoundToInt((z + L.Fence - 1f) / 2f) % 6 != 3) continue;
                    string text = names[(n++ * 5 + (x > 28f ? 3 : 0)) % names.Length];
                    SignText(root, text, new Vector3(x, .022f, z), x < 28f ? 270f : 90f, Mathf.Min(.035f, .3f / text.Length), ink, 90f);
                }
        }
    }
}
#endif
