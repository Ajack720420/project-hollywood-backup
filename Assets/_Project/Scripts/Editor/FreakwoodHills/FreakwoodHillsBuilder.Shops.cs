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

        // The finishing touches of an open shop, after its own fittings (ShopInterior's switch).
        static void ShopDecor(GeoSet set, List<(Vector3, Vector3, Quaternion)> boxes, Transform root, int i)
        {
            var (name, sz0, sz1, _) = L.Shops[i];
            float zc = (sz0 + sz1) * .5f, wall = L.SalesBack - .1f;
            foreach (float dz in new[] { -4f, 0f, 4f }) Pendant(set, new Vector3(40.5f, ShopGround - 1.1f, zc + dz));
            foreach (float dz in new[] { -2f, 2f }) Pendant(set, new Vector3(44f, ShopGround - 1.1f, zc + dz));
            var gilt = new Color(.82f, .64f, .3f);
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
                    SignText(root, "TODAY: PISTACHIO LATTE  $19", new Vector3(wall - .02f, 2.5f, zc + 3f), 90f, .05f, gilt);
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
                    break;
                case 4:   // Louis Vuittone Deaf: garments on the racks, luggage by the windows, the name in gold
                {
                    var tones = new[] { Mat("GarmentRed", new Color(.7f, .08f, .1f), .3f), Mat("GarmentBoucle", new Color(.95f, .94f, .9f), .25f), Mat("GarmentBrown", new Color(.38f, .22f, .12f), .3f), Mat("GarmentYellow", new Color(.95f, .75f, .15f), .3f) };
                    foreach (float z in new[] { sz0 + 3.5f, zc, sz1 - 3.5f })
                        for (int k = 0; k < 7; k++)
                            foreach (int s in new[] { -1, 1 })
                                set[tones[(k + (s > 0 ? 2 : 0)) % tones.Length]].Bevel(new Vector3(40.5f + (k - 3) * .4f, 1.05f, z + s * .24f), new Vector3(.3f, .9f, .05f), Quaternion.identity, .015f);
                    foreach (float z in new[] { sz0 + 1.5f, sz1 - 1.5f })
                    {
                        Trunk(set, new Vector3(37f, 0f, z), 0f, new Vector3(.55f, .6f, .9f)); boxes.Add((new Vector3(37f, .3f, z), new Vector3(.55f, .6f, .9f), Quaternion.identity));
                        Trunk(set, new Vector3(37f, .6f, z), 0f, new Vector3(.45f, .35f, .7f));
                    }
                    SignText(root, "L V D", new Vector3(wall - .02f, 2.6f, zc + 3f), 90f, .2f, gilt);
                    break;
                }
                case 6:   // Star Maps & More: souvenirs on the shelves, a globe, posters
                    foreach (float z in new[] { sz0 + 4f, zc, sz1 - 4f })
                        for (int k = 0; k < 8; k++)
                            set[k % 3 == 0 ? flowerRed : k % 3 == 1 ? canvas : brass].Cylinder(new Vector3(40.5f + (k - 3.5f) * .5f, 1.6f, z), .06f, .14f, 8, true, false);
                    set[Mat("GlobeBlue", new Color(.1f, .35f, .7f), .5f)].Blob(new Vector3(46f, 1.38f, zc - 3f), Vector3.one * .22f, 8, 14);
                    Painting(set, new Vector3(wall, 2.4f, zc), Vector3.left, 1.5f, 1.5f, 0);
                    Painting(set, new Vector3(wall, 2.4f, zc + 2.5f), Vector3.left, 1.5f, 1.5f, 5);
                    Painting(set, new Vector3(wall, 2.4f, zc + 5f), Vector3.left, 1.5f, 1.5f, 7);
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
            var ink = new Color(.32f, .05f, .08f);
            int n = 0;
            foreach (float x in new[] { L.WalkWest + 2.2f, L.WalkEast - 2.2f })
                for (float z = -L.Fence + 1f; z < L.Fence - 1f; z += 2f)
                {
                    if (Mathf.Abs(z) < 1.2f) continue;
                    if (Mathf.RoundToInt((z + L.Fence - 1f) / 2f) % 6 != 3) continue;
                    string text = names[(n++ * 5 + (x > 28f ? 3 : 0)) % names.Length];
                    SignText(root, text, new Vector3(x, .022f, z), x < 28f ? 270f : 90f, Mathf.Min(.07f, .62f / text.Length), ink, 90f);
                }
        }
    }
}
#endif
