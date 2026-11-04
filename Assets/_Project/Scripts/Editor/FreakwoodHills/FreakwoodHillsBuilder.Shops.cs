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
            var rot = Quaternion.Euler(0, yaw, 0); float h = w * .72f;
            set[body].Bevel(at + Vector3.up * h * .5f, new Vector3(w, h, .12f), rot, .03f);
            foreach (int s in new[] { -1, 1 }) set[gold].Box(at + rot * new Vector3(s * w * .3f, h + .06f, 0), new Vector3(.015f, .12f, .015f), rot);
            set[gold].Box(at + rot * new Vector3(0, h + .12f, 0), new Vector3(w * .6f, .015f, .015f), rot);
            set[gold].Box(at + rot * new Vector3(0, h * .62f, .065f), new Vector3(.05f, .035f, .01f), rot);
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
            set[gemGlint].Lathe(at, new[] { new Vector2(.0001f, 0f), new Vector2(.35f * s, .12f * s), new Vector2(.45f * s, .2f * s), new Vector2(.0f, .55f * s) }, 6, false, false);

        static void Cake(GeoSet set, Vector3 at, float r, Material sponge, Material icing)
        {
            set[whitePaint].Lathe(at, new[] { new Vector2(r * 1.25f, 0f), new Vector2(r * 1.25f, .015f), new Vector2(.03f, .04f), new Vector2(.03f, .14f), new Vector2(r * 1.3f, .15f), new Vector2(r * 1.3f, .17f), new Vector2(0f, .17f) }, 14, false, false);
            set[sponge].Cylinder(at + Vector3.up * .17f, r, .09f, 14, true, false);
            set[icing].Cylinder(at + Vector3.up * .26f, r * .97f, .05f, 14, true, false);
            set[flowerRed].Blob(at + Vector3.up * .33f, Vector3.one * .03f, 3, 6);
        }

        static void Trunk(GeoSet set, Vector3 at, float yaw, Vector3 size)
        {
            var rot = Quaternion.Euler(0, yaw, 0);
            var leather = Mat("TrunkLeather", new Color(.36f, .2f, .1f), .35f);
            set[leather].Bevel(at + Vector3.up * size.y * .5f, size, rot, .03f);
            foreach (float k in new[] { -.3f, .3f }) set[gold].Box(at + rot * new Vector3(k * size.x, size.y * .5f, 0), new Vector3(.04f, size.y + .02f, size.z + .02f), rot);
            set[gold].Box(at + rot * new Vector3(0, size.y * .72f, size.z * .5f + .005f), new Vector3(.06f, .08f, .015f), rot);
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
                    for (int i = -2; i <= 2; i++) set[i % 2 == 0 ? red : whitePaint].Cylinder(P(i * .3f, top), .05f, .1f, 10, false, false);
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
            set[blackPaint].Box(at + Vector3.up * .45f, new Vector3(.012f, .9f, .012f));
            set[pendantGlow].Lathe(at, new[] { new Vector2(.25f, 0f), new Vector2(.2f, .12f), new Vector2(.05f, .26f), new Vector2(0f, .26f) }, 12, false, true);
        }

        static void Chair(GeoSet set, List<(Vector3, Vector3, Quaternion)> boxes, Vector3 at, float yaw, Material seat)
        {
            var rot = Quaternion.Euler(0, yaw, 0);
            set[seat].Bevel(at + Vector3.up * .45f, new Vector3(.42f, .05f, .42f) * 1f, rot, .015f);
            set[seat].Bevel(at + rot * new Vector3(0, .72f, -.19f), new Vector3(.42f, .42f, .04f), rot, .015f);
            foreach (int a in new[] { -1, 1 }) foreach (int b in new[] { -1, 1 })
                set[blackPaint].Box(at + rot * new Vector3(a * .18f, .22f, b * .18f), new Vector3(.03f, .44f, .03f), rot);
            boxes.Add((at + Vector3.up * .45f, new Vector3(.42f, .9f, .42f), rot));
        }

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
                    foreach (var (x, z) in new[] { (37.5f, sz0 + 2.5f), (41f, sz0 + 2.5f), (37.5f, sz1 - 2.5f), (41f, sz1 - 2.5f), (39.3f, zc) })
                    {
                        Chair(set, boxes, new Vector3(x, 0, z + .75f), 180f, cushion); Chair(set, boxes, new Vector3(x, 0, z - .75f), 0f, cushion);
                        set[bottleClear].Cylinder(new Vector3(x, .76f, z), .03f, .12f, 8, false, false);
                        set[flowerPink].Blob(new Vector3(x, .94f, z), Vector3.one * .07f, 3, 6);
                    }
                    // A back counter along the partition with the espresso machine on it.
                    set[whitePaint].Bevel(new Vector3(47.45f, .5f, zc + 5.3f), new Vector3(.8f, 1f, 2.2f), Quaternion.identity, .03f);
                    boxes.Add((new Vector3(47.45f, .5f, zc + 5.3f), new Vector3(.8f, 1f, 2.2f), Quaternion.identity));
                    set[chrome].Bevel(new Vector3(47.45f, 1.25f, zc + 5.3f), new Vector3(.5f, .4f, .6f), Quaternion.identity, .03f);
                    set[blackPaint].Box(new Vector3(47.45f, 1.5f, zc + 5.3f), new Vector3(.4f, .1f, .5f));
                    Cake(set, new Vector3(45.5f, 1.1f, zc + 3.6f), .22f, Mat("CakeChocolate", new Color(.28f, .14f, .08f), .3f), Mat("CakePink", new Color(.95f, .6f, .7f), .3f));
                    Cake(set, new Vector3(45.5f, 1.1f, zc + 2.2f), .26f, Mat("CakeCream", new Color(.96f, .9f, .75f), .3f), Mat("CakePink", new Color(.95f, .6f, .7f), .3f));
                    // The chalkboard over the counter, canvases and sconces on the party wall, bay trees either side of the door.
                    set[blackPaint].Bevel(new Vector3(wall - .02f, 2.55f, zc + 3f), new Vector3(.04f, 1.1f, 5.4f), Quaternion.identity, .01f);
                    set[gold].Box(new Vector3(wall - .025f, 3.12f, zc + 3f), new Vector3(.05f, .04f, 5.5f));
                    SignText(root, "THE POISON IVY", new Vector3(wall - .05f, 2.8f, zc + 3f), 90f, .09f, gilt);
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
                case 2:   // the jeweller: gems on the cases, a chandelier, the name in gold on the wall
                    foreach (var (x, z, sx, sz) in new[] { (42f, sz0 + 3f, 5f, .7f), (42f, sz1 - 3f, 5f, .7f), (46f, zc, .7f, 7f) })
                        for (int k = 0; k < 7; k++)
                        {
                            float t = (k - 3f) / 3f;
                            Gem(set, new Vector3(x + (sx > sz ? t * (sx * .5f - .3f) : 0f), 1.01f, z + (sz > sx ? t * (sz * .5f - .3f) : 0f)), .6f);
                        }
                    Chandelier(set, new Vector3(42f, ShopGround - .25f, zc), .9f, .9f);
                    SignText(root, "I C E", new Vector3(wall - .02f, 2.6f, zc + 3f), 90f, .22f, gilt);
                    // Black lacquered wall cases of stones and watch boxes down both party walls, a black rug with a gold ring.
                    foreach (var (z, room) in new[] { (wallLow, Vector3.forward), (wallHigh, Vector3.back) })
                        ShelfWall(set, boxes, new Vector3(37.2f, 0f, z), new Vector3(46.8f, 0f, z), room, Mat("BlackLacquer", new Color(.02f, .02f, .025f), .65f, .1f), gold, (at, k) =>
                        {
                            if (k % 2 == 0) Gem(set, at, .5f);
                            else { set[Mat("GarmentBlack", new Color(.05f, .05f, .06f), .2f)].Bevel(at + Vector3.up * .06f, new Vector3(.2f, .12f, .16f), Quaternion.identity, .012f); set[gold].Box(at + Vector3.up * .125f, new Vector3(.08f, .01f, .08f)); }
                        });
                    RoundRug(set, new Vector3(42f, .02f, zc), 3.4f, Mat("RugBlack", new Color(.03f, .03f, .035f), .08f), gold);
                    break;
                case 4:   // Louis Vuittone Deaf: garments on the racks, luggage by the windows, the name in gold
                {
                    var tones = new[] { Mat("GarmentRed", new Color(.7f, .08f, .1f), .3f), Mat("GarmentBoucle", new Color(.95f, .94f, .9f), .25f), Mat("GarmentBrown", new Color(.38f, .22f, .12f), .3f), Mat("GarmentYellow", new Color(.95f, .75f, .15f), .3f) };
                    // Hung across the rail on brass hangers, each coat a little shorter or longer than the next.
                    foreach (float z in new[] { sz0 + 3.5f, zc, sz1 - 3.5f })
                        for (int k = 0; k < 13; k++)
                        {
                            float x = 40.5f + (k - 6f) * .22f, length = .82f + (k * 5 % 3) * .1f;
                            set[tones[(k + Mathf.Abs(Mathf.RoundToInt(z))) % tones.Length]].Bevel(new Vector3(x, 1.45f - length * .5f, z), new Vector3(.06f, length, .44f), Quaternion.identity, .018f);
                            set[gold].Box(new Vector3(x, 1.5f, z), new Vector3(.012f, .09f, .012f));
                        }
                    foreach (float z in new[] { sz0 + 1.5f, sz1 - 1.5f })
                    {
                        Trunk(set, new Vector3(37f, 0f, z), 0f, new Vector3(.55f, .6f, .9f)); boxes.Add((new Vector3(37f, .3f, z), new Vector3(.55f, .6f, .9f), Quaternion.identity));
                        Trunk(set, new Vector3(37f, .6f, z), 0f, new Vector3(.45f, .35f, .7f));
                    }
                    SignText(root, "L V D", new Vector3(wall - .02f, 2.6f, zc + 3f), 90f, .2f, gilt);
                    // Handbags in walnut wall cases, a runner down the racks, a tall mirror by the fitting rooms.
                    ShelfWall(set, boxes, new Vector3(38.6f, 0f, wallLow), new Vector3(46.2f, 0f, wallLow), Vector3.forward, doorWood, gold, (at, k) =>
                        Handbag(set, at, 0f, tones[k % tones.Length], .34f + (k % 3) * .04f));
                    Rug(set, new Vector3(40.5f, .02f, zc), 5f, 11f, Mat("RugChestnut", new Color(.24f, .14f, .08f), .06f), rugCream, gold);
                    Mirror(set, new Vector3(wall, 1.5f, zc + 5.6f), Vector3.left, 1.1f, 2.2f);
                    break;
                }
                case 6:   // Star Maps & More: souvenirs on the shelves, a globe, posters
                    foreach (float z in new[] { sz0 + 4f, zc, sz1 - 4f })
                        foreach (float shelf in GondolaShelves)
                            foreach (int side in new[] { -1, 1 })
                                for (int k = 0; k < 8; k++)
                                {
                                    int mix = k + Mathf.RoundToInt(shelf * 10f) + side;
                                    var at = new Vector3(40.5f + (k - 3.5f) * .52f, shelf + .015f, z + side * .2f);
                                    if (mix % 4 == 3) set[whitePaint].Bevel(at + Vector3.up * .1f, new Vector3(.24f, .2f, .04f), Quaternion.identity, .006f);   // framed maps
                                    else set[mix % 4 == 0 ? flowerRed : mix % 4 == 1 ? canvas : brass].Cylinder(at, .05f, .11f, 7, true, false);   // mugs and tins
                                }
                    set[Mat("GlobeBlue", new Color(.1f, .35f, .7f), .5f)].Blob(new Vector3(46f, 1.38f, zc - 3f), Vector3.one * .22f, 8, 14);
                    Painting(set, new Vector3(wall, 2.4f, zc), Vector3.left, 1.5f, 1.5f, 0);
                    Painting(set, new Vector3(wall, 2.4f, zc + 2.5f), Vector3.left, 1.5f, 1.5f, 5);
                    Painting(set, new Vector3(wall, 2.4f, zc + 5f), Vector3.left, 1.5f, 1.5f, 7);
                    // Shelves of mugs and snow globes down one party wall, more posters down the other.
                    ShelfWall(set, boxes, new Vector3(37.2f, 0f, wallHigh), new Vector3(46.8f, 0f, wallHigh), Vector3.back, Mat("StarMapsRed", new Color(.75f, .1f, .12f), .45f), brass, (at, k) =>
                    {
                        if (k % 3 == 2) { set[glass].Blob(at + Vector3.up * .09f, Vector3.one * .08f, 4, 8); set[blackPaint].Cylinder(at, .07f, .03f, 8, true, false); }
                        else foreach (float d in new[] { -.14f, .14f }) set[k % 3 == 0 ? canvas : flowerRed].Cylinder(at + Vector3.right * d, .05f, .1f, 8, true, false);
                    });
                    foreach (var (x, cell) in new[] { (38f, 2), (41.2f, 4), (44.4f, 6) })
                        Painting(set, new Vector3(x, 2.4f, wallLow), Vector3.forward, 1.5f, 1.5f, cell);
                    break;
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
