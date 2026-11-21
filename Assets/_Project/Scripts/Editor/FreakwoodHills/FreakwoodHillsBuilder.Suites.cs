#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;

namespace ProjectHollywood.Editor.FreakwoodHills
{
    // 2026-11-04, second furniture pass: the château's working rooms (the kitchen, the studio, the spa and the dressing room)
    // were still blocks with a texture on them. Each is dressed here from modelled parts and keeps the collision boxes the old
    // blocks had (the callers keep their own boxes.Add). All positions are château-local through C(x, y, z), y absolute.
    public static partial class FreakwoodHillsBuilder
    {
        static Material Copper => Mat("CopperPot", new Color(.72f, .38f, .2f), .55f, .9f);

        /// <summary>White subway tile: 15 x 7.5 cm bricks drawn once (one texture repeat is 2.4 m, the château's UV tile).</summary>
        static Material SubwayTile => Mat("SubwayTile", new Color(1f, 1f, 1f), .72f, 0f, Sheet("SubwayTile_v1", 512, 512, SubwayPixels, true));

        static Color[] SubwayPixels()
        {
            const int w = 512, h = 512, course = 16, brick = 32;   // 32 courses of 16 px, 16 bricks of 32 px per repeat
            var px = new Color[w * h];
            var tile = new Color(.94f, .94f, .91f); var grout = new Color(.62f, .62f, .6f);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int row = y / course, shift = (row % 2) * (brick / 2);
                    bool seam = y % course == 0 || (x + shift) % brick == 0;
                    float noise = Mathf.PerlinNoise(x * .21f + row * 3.1f, y * .21f) * .035f;
                    px[y * w + x] = seam ? grout : tile * (.97f + noise);
                }
            return px;
        }

        // ---------------------------------------------------------------- the kitchen

        /// <summary>
        /// The kitchen's fittings (east pavilion, ground floor): shaker doors on the wall cupboards, a tiled splashback, burners and
        /// an oven door on the range, a chimney on the hood, double-door fridge handles, stools at the island, a copper pot rack
        /// and the small things that live on a counter. All visual: the callers' counters, cupboards and fridge keep their boxes.
        /// </summary>
        static void KitchenDressing(GeoSet set, List<(Vector3, Vector3, Quaternion)> boxes)
        {
            var navy = Mat("KitchenBlue", new Color(.09f, .13f, .2f), .45f);
            var shaker = Mat("KitchenShaker", new Color(.12f, .17f, .26f), .4f);
            // The wall cupboards (x 24.12..24.48): shaker doors with brass bar pulls, either side of the hood.
            foreach (float zc in new[] { 2.6f, 7.4f })
            {
                int doors = 5; float dw = 3.5f / doors;
                for (int i = 0; i < doors; i++)
                {
                    float z = zc - 1.75f + dw * (i + .5f);
                    set[shaker].Bevel(C(24.108f, Ffl + 2.1f, z), new Vector3(.02f, .74f, dw - .035f), Quaternion.identity, .006f);
                    set[navy].Box(C(24.1f, Ffl + 2.1f, z), new Vector3(.012f, .56f, dw - .17f));
                    set[Brass].Box(C(24.096f, Ffl + 1.82f, z + (i % 2 == 0 ? .12f : -.12f)), new Vector3(.014f, .1f, .014f));
                }
                set[Brass].Bevel(C(24.105f, Ffl + 2.518f, zc), new Vector3(.036f, .036f, 3.54f), Quaternion.identity, .006f);
                set[pendantGlow].Box(C(24.22f, Ffl + 1.692f, zc), new Vector3(.06f, .016f, 3.36f));
            }
            // The splashback: subway tile up the wall between the counter and the cupboards.
            set[SubwayTile].Box(C(24.485f, Ffl + 1.3f, 5f), new Vector3(.03f, .8f, 7f));
            // The range in the east counter: four burners with iron grates, five knobs, a glass oven door with a chrome handle.
            foreach (float dx in new[] { -.13f, .13f }) foreach (float dz in new[] { -.22f, .22f })
            {
                var at = C(24.2f + dx, Ffl + .945f, 5f + dz);
                set[iron].Lathe(at, new[] { new Vector2(.085f, 0f), new Vector2(.085f, .008f), new Vector2(.06f, .012f), new Vector2(.03f, .012f) }, 14, false, false);
                set[iron].Box(at + Vector3.up * .014f, new Vector3(.15f, .01f, .012f));
                set[iron].Box(at + Vector3.up * .014f, new Vector3(.012f, .01f, .15f));
            }
            set[blackPaint].Bevel(C(23.895f, Ffl + .42f, 5f), new Vector3(.014f, .5f, .66f), Quaternion.identity, .006f);
            set[Silver].Box(C(23.9f, Ffl + .42f, 5f), new Vector3(.012f, .38f, .54f));
            Rod(set, chrome, C(23.87f, Ffl + .72f, 4.62f), C(23.87f, Ffl + .72f, 5.38f), .011f, 6);
            for (int k = 0; k < 5; k++) Rod(set, blackPaint, C(23.9f, Ffl + .83f, 4.66f + k * .17f), C(23.878f, Ffl + .83f, 4.66f + k * .17f), .014f, 8);
            // The hood's chimney, brass strapping and ceiling collar over the range.
            float chimneyBottom = Ffl + 2.5f, chimneyTop = Upper - .22f;
            var steelHood = Mat("BrushedSteelHood", new Color(.62f, .63f, .65f), .38f, .55f);
            set[steelHood].Bevel(C(24.33f, (chimneyBottom + chimneyTop) * .5f, 5f), new Vector3(.28f, chimneyTop - chimneyBottom, .48f), Quaternion.identity, .012f);
            set[Brass].Bevel(C(24.33f, chimneyTop - .025f, 5f), new Vector3(.32f, .05f, .52f), Quaternion.identity, .008f);
            set[Brass].Bevel(C(24.33f, chimneyBottom + .03f, 5f), new Vector3(.31f, .04f, .51f), Quaternion.identity, .006f);
            foreach (float dz in new[] { -.21f, .21f })
                set[Brass].Box(C(24.185f, (chimneyBottom + chimneyTop) * .5f, 5f + dz), new Vector3(.02f, chimneyTop - chimneyBottom - .06f, .024f));
            // Lower kitchen cabinets & island articulation: shaker door panels, brass pulls, and warm walnut toe-kick plinths.
            set[Walnut].Box(C(21.5f, Ffl + .045f, 5f), new Vector3(1.32f, .09f, 4.12f));
            foreach (int sx in new[] { -1, 1 })
                for (int i = 0; i < 6; i++)
                {
                    float z = 3.25f + i * .7f;
                    set[shaker].Bevel(C(21.5f + sx * .708f, Ffl + .48f, z), new Vector3(.018f, .66f, .64f), Quaternion.identity, .005f);
                    set[Brass].Box(C(21.5f + sx * .722f, Ffl + .68f, z + (i % 2 == 0 ? .18f : -.18f)), new Vector3(.014f, .12f, .014f));
                }
            foreach (int sz in new[] { -1, 1 })
            {
                set[shaker].Bevel(C(21.5f, Ffl + .48f, 5f + sz * 2.108f), new Vector3(1.26f, .66f, .018f), Quaternion.identity, .005f);
                set[Brass].Box(C(21.5f, Ffl + .78f, 5f + sz * 2.12f), new Vector3(1.1f, .016f, .016f));
            }
            set[Walnut].Box(C(24.22f, Ffl + .045f, 5f), new Vector3(.52f, .09f, 6.92f));
            for (int i = 0; i < 9; i++)
            {
                float z = 1.9f + i * .77f;
                if (Mathf.Abs(z - 5f) < .5f) continue;
                set[shaker].Bevel(C(23.892f, Ffl + .48f, z), new Vector3(.018f, .66f, .68f), Quaternion.identity, .005f);
                set[Brass].Box(C(23.878f, Ffl + .68f, z + (i % 2 == 0 ? .18f : -.18f)), new Vector3(.014f, .12f, .014f));
            }
            set[Walnut].Box(C(21.5f, Ffl + .045f, -.22f), new Vector3(5.32f, .09f, .52f));
            for (int i = 0; i < 7; i++)
            {
                float x = 19.25f + i * .75f;
                set[shaker].Bevel(C(x, Ffl + .48f, .108f), new Vector3(.66f, .66f, .018f), Quaternion.identity, .005f);
                set[Brass].Box(C(x + (i % 2 == 0 ? .18f : -.18f), Ffl + .68f, .122f), new Vector3(.014f, .12f, .014f));
            }
            // The fridge (x 23.64..24.46, z 8.9..9.8): a freezer drawer, double doors, tall handles.
            set[blackPaint].Box(C(23.636f, Ffl + .72f, 9.35f), new Vector3(.006f, .008f, .9f));
            set[blackPaint].Box(C(23.636f, Ffl + 1.42f, 9.35f), new Vector3(.006f, 1.4f, .008f));
            set[chrome].Box(C(23.62f, Ffl + .46f, 9.35f), new Vector3(.03f, .03f, .55f));
            foreach (float z in new[] { 9.2f, 9.5f }) set[chrome].Box(C(23.62f, Ffl + 1.55f, z), new Vector3(.03f, .7f, .03f));
            set[screenGlow].Box(C(23.633f, Ffl + 1.7f, 9.65f), new Vector3(.01f, .14f, .1f));
            // Three leather stools along the island's west side.
            var seat = Leather;
            foreach (float z in new[] { 3.5f, 4.5f, 5.5f }) ClubStool(set, C(20.38f, Ffl, z), seat);
            // The copper pot rack over the island, hung by two chains from the ceiling, with three pots and a ladle.
            float rackY = Ffl + 2.62f;
            Rod(set, Brass, C(21.5f, rackY, 4.35f), C(21.5f, rackY, 5.65f), .014f, 6);
            foreach (float z in new[] { 4.35f, 5.65f }) set[blackPaint].Box(C(21.5f, (rackY + chimneyTop) * .5f, z), new Vector3(.012f, chimneyTop - rackY, .012f));
            for (int k = 0; k < 3; k++)
            {
                float z = 4.5f + k * .5f; float r = .09f + k * .015f;
                set[Brass].Box(C(21.5f, rackY - .06f, z), new Vector3(.01f, .12f, .01f));
                set[Copper].Lathe(C(21.5f, rackY - .26f, z), new[] { new Vector2(r * .85f, 0f), new Vector2(r, .02f), new Vector2(r, .14f), new Vector2(r * 1.04f, .15f), new Vector2(r * .9f, .15f) }, 14, false, true);
                set[Copper].Box(C(21.5f + r + .06f, rackY - .17f, z), new Vector3(.14f, .016f, .022f));
            }
            // On the east counter: a wooden fruit bowl with apples, a board with a knife block, a kettle.
            var wood = Walnut;
            set[wood].Lathe(C(24.2f, Ffl + .92f, 2.4f), new[] { new Vector2(.06f, 0f), new Vector2(.15f, .06f), new Vector2(.19f, .11f), new Vector2(.17f, .11f), new Vector2(.0f, .02f) }, 14, false, false);
            var apple = Mat("AppleRed", new Color(.62f, .08f, .06f), .6f);
            for (int k = 0; k < 4; k++) set[apple].Blob(C(24.2f + Mathf.Cos(k * 1.7f) * .07f, Ffl + 1.04f + (k == 3 ? .05f : 0f), 2.4f + Mathf.Sin(k * 1.7f) * .07f), Vector3.one * .045f, 4, 8);
            set[wood].Bevel(C(24.2f, Ffl + .935f, 7.8f), new Vector3(.3f, .025f, .42f), Quaternion.identity, .008f);
            set[wood].Bevel(C(24.28f, Ffl + 1.04f, 7.35f), new Vector3(.1f, .22f, .1f), Quaternion.Euler(0, 0, 8f), .01f);
            set[chrome].Lathe(C(24.25f, Ffl + .92f, 1.8f), new[] { new Vector2(.09f, 0f), new Vector2(.11f, .08f), new Vector2(.07f, .2f), new Vector2(.035f, .22f) }, 12, true, false);
            set[blackPaint].Box(C(24.25f, Ffl + 1.16f, 1.8f), new Vector3(.03f, .03f, .03f));
            // Kitchen finishing pass: glowing island pendant bulbs, woven runner, styled island center & north end, pantry wall art & sconces.
            foreach (float z in new[] { 3.8f, 6.2f })
                set[pendantGlow].Blob(C(21.5f, Ffl + 2.38f, z), Vector3.one * .065f, 6, 8);
            Rug(set, C(22.9f, Ffl + .025f, 5f), 1.15f, 4.4f, Mat("KitchenJute", new Color(.74f, .67f, .55f), .2f), navy, Brass);
            set[wood].Bevel(C(21.5f, Ffl + .938f, 4.9f), new Vector3(.42f, .032f, .58f), Quaternion.identity, .008f);
            set[Copper].Cylinder(C(21.35f, Ffl + .955f, 5.02f), .075f, .09f, 12);
            set[bottleGreen].Lathe(C(21.65f, Ffl + .955f, 4.78f), new[] { new Vector2(.035f, 0f), new Vector2(.038f, .16f), new Vector2(.016f, .23f) }, 8, false, true);
            set[Copper].Bevel(C(21.6f, Ffl + 1.07f, 6.8f), new Vector3(.24f, .28f, .28f), Quaternion.identity, .018f);
            foreach (float dz in new[] { -.18f, .18f }) set[Porcelain].Cylinder(C(21.3f, Ffl + .925f, 6.85f + dz), .042f, .09f, 10);
            Painting(set, C(18.5f, Ffl + 2.15f, 4.5f), Vector3.right, 1.35f, .95f, 2);
            foreach (float sz in new[] { 3.35f, 5.65f }) Sconce(set, C(18.5f, Ffl + 2.15f, sz), Vector3.right);
            Sconce(set, C(22.9f, Ffl + 2.2f, 11f), Vector3.back);
        }

        // ---------------------------------------------------------------- the studio

        /// <summary>
        /// The recording studio (upstairs east front room): the mixing desk's top (a stage of fader strips with caps, knobs and a
        /// level meter bridge), monitor speakers on stands, acoustic foam on the west wall, an outboard rack with lights, a sofa
        /// and an ON AIR sign. The desk keeps the caller's collision box.
        /// </summary>
        static void StudioDressing(GeoSet set, List<(Vector3, Vector3, Quaternion)> boxes, Transform root)
        {
            var lacquer = Mat("BlackLacquer", new Color(.02f, .02f, .025f), .65f, .1f);
            // The desk (3.2 x 1.1, top at Upper + .9): wooden end cheeks, a padded arm rest in front, 32 channel strips.
            var desk = C(12.75f, Upper, 16.2f);
            foreach (int s in new[] { -1, 1 }) set[Walnut].Bevel(desk + new Vector3(s * 1.66f, .46f, 0f), new Vector3(.12f, .92f, 1.14f), Quaternion.identity, .02f);
            set[Leather].Bevel(desk + new Vector3(0f, .93f, -.62f), new Vector3(3.2f, .06f, .14f), Quaternion.identity, .03f);
            var caps = new[] { Mat("FaderRed", new Color(.7f, .1f, .1f), .4f), Mat("FaderBlue", new Color(.1f, .25f, .7f), .4f), Mat("FaderGrey", new Color(.6f, .6f, .62f), .4f) };
            var ledGreen = Mat("MeterGreen", new Color(.05f, .2f, .08f), .4f, 0f, null, null, new Color(.1f, 1.4f, .3f));
            var ledAmber = Mat("MeterAmber", new Color(.2f, .14f, .02f), .4f, 0f, null, null, new Color(1.6f, 1f, .1f));
            var ledRed = Mat("MeterRed", new Color(.2f, .03f, .03f), .4f, 0f, null, null, new Color(1.8f, .12f, .1f));
            for (int i = 0; i < 32; i++)
            {
                float x = -1.4f + i * .0903f;
                set[blackPaint].Box(desk + new Vector3(x, .905f, -.3f), new Vector3(.012f, .003f, .3f));
                set[caps[i % 3]].Box(desk + new Vector3(x, .914f, -.3f + Mathf.Sin(i * 1.7f) * .09f), new Vector3(.032f, .014f, .05f));
                set[caps[(i + 1) % 3]].Cylinder(desk + new Vector3(x, .9f, -.07f), .012f, .014f, 8);
                set[caps[(i + 2) % 3]].Cylinder(desk + new Vector3(x, .9f, .05f), .012f, .014f, 8);
                int lit = 2 + (i * 5) % 6;
                for (int k = 0; k < 6; k++)
                    set[k < lit ? (k < 3 ? ledGreen : k < 5 ? ledAmber : ledRed) : blackPaint].Box(desk + new Vector3(x, .905f + k * .009f, .19f + k * .03f), new Vector3(.02f, .004f, .02f));
            }
            // Studio monitors on stands either side of the desk, aimed at the mixing position (south).
            foreach (float x in new[] { 10.35f, 15.15f })
            {
                var foot = C(x, Upper, 16.9f);
                set[blackPaint].Lathe(foot, new[] { new Vector2(.2f, 0f), new Vector2(.2f, .02f), new Vector2(.03f, .04f), new Vector2(.03f, 1.0f) }, 10, true, false);
                StageSpeaker(set, new List<(Vector3, Vector3, Quaternion)>(), foot + Vector3.up * 1.02f, Vector3.back, .34f, .5f, .3f);
            }
            // Acoustic foam on the west wall (x 7.5): two rows of squares in charcoal and teal, a bass trap in the north corner.
            var foamA = Mat("FoamCharcoal", new Color(.07f, .07f, .09f), .05f); var foamB = Mat("FoamTeal", new Color(.05f, .22f, .26f), .05f);
            for (int col = 0; col < 6; col++) for (int row = 0; row < 2; row++)
                    set[(col + row) % 2 == 0 ? foamA : foamB].Bevel(C(7.55f, Upper + 1.5f + row * .75f, 14.4f + col * .78f), new Vector3(.06f, .7f, .7f), Quaternion.identity, .02f);
            set[foamA].Bevel(C(7.7f, Upper + 1.6f, 19.2f), new Vector3(.4f, 3.2f, .4f), Quaternion.identity, .06f);
            // The outboard rack in the north-west corner: a black cabinet with rows of glowing units, and its warm exhaust slots.
            var rack = C(8.5f, Upper, 19.2f);
            set[lacquer].Bevel(rack + Vector3.up * .95f, new Vector3(.6f, 1.9f, .6f), Quaternion.identity, .02f);
            boxes.Add((rack + Vector3.up * .95f, new Vector3(.6f, 1.9f, .6f), Quaternion.identity));
            for (int k = 0; k < 9; k++)
            {
                set[Silver].Box(rack + new Vector3(.302f, .22f + k * .18f, 0f), new Vector3(.006f, .12f, .5f));
                set[k % 3 == 0 ? ledGreen : k % 3 == 1 ? ledAmber : screenGlow].Box(rack + new Vector3(.307f, .22f + k * .18f, .17f), new Vector3(.006f, .02f, .12f));
            }
            // A sofa for the clients against the east wall, coffee table, rug, producer chair, gold records, booth slats + mic stand, ON AIR lightbox.
            Rug(set, C(12.75f, Upper + .025f, 15.6f), 5f, 3.2f, Mat("StudioNavy", new Color(.12f, .16f, .26f), .2f), gold, Mat("StudioCream", new Color(.86f, .83f, .76f), .2f));
            DeskChair(set, C(12.75f, Upper, 14.9f), Vector3.forward, Leather);
            PlushSofa(set, boxes, C(17.3f, Upper, 15.9f), Vector3.left, 2.2f, .95f, Mat("StudioGrey", new Color(.2f, .21f, .24f), .22f), caps[1], Walnut);
            CoffeeTable(set, boxes, C(15.95f, Upper, 15.9f), new Vector2(.68f, 1.25f), Walnut);
            FloorLamp(set, boxes, C(17.3f, Upper, 17.4f));
            Chandelier(set, C(12.75f, EaveWall - .26f, 16.2f), .52f, .62f);
            // Vocal booth frame around StudioFoam: walnut slats, gold rim, warm strip & chrome condenser mic boom.
            for (int k = 0; k < 7; k++)
                set[Walnut].Box(C(15.72f + k * .26f, Upper + 1.2f, 18.08f), new Vector3(.04f, 2.34f, .03f));
            set[gold].Box(C(16.5f, Upper + 2.41f, 18.14f), new Vector3(2.04f, .035f, .24f));
            set[pendantGlow].Box(C(16.5f, Upper + 2.36f, 18.08f), new Vector3(1.88f, .02f, .03f));
            set[chrome].Cylinder(C(16.5f, Upper, 17.55f), .16f, .025f, 12);
            set[chrome].Cylinder(C(16.5f, Upper + .02f, 17.55f), .016f, 1.38f, 8);
            Rod(set, chrome, C(16.5f, Upper + 1.4f, 17.55f), C(16.5f, Upper + 1.56f, 17.85f), .012f, 6);
            set[Brass].Cylinder(C(16.5f, Upper + 1.52f, 17.85f), .032f, .11f, 10);
            set[blackPaint].Cylinder(C(16.5f, Upper + 1.56f, 17.75f), .06f, .012f, 12);
            // Framed Gold & Platinum record plaques + brass sconces on east & south panels.
            for (int r = 0; r < 2; r++)
            {
                float pz = 15.2f + r * 1.4f;
                set[lacquer].Bevel(C(17.98f, Upper + 2.05f, pz), new Vector3(.03f, .76f, .62f), Quaternion.identity, .008f);
                set[gold].Bevel(C(17.96f, Upper + 2.05f, pz), new Vector3(.02f, .66f, .52f), Quaternion.identity, .006f);
                set[r == 0 ? gold : chrome].Box(C(17.95f, Upper + 2.12f, pz), new Vector3(.018f, .36f, .36f));
            }
            foreach (float sz in new[] { 14.4f, 17.4f }) Sconce(set, C(18f, Upper + 2.05f, sz), Vector3.left);
            Painting(set, C(15.6f, Upper + 2.05f, 13.7f), Vector3.forward, 1.35f, .95f, 5);
            foreach (float sx in new[] { 14.5f, 16.7f }) Sconce(set, C(sx, Upper + 2.05f, 13.7f), Vector3.forward);
            // Framed black-and-brass lightbox behind the ON AIR sign.
            set[gold].Bevel(C(7.52f, Upper + 3.05f, 17.2f), new Vector3(.04f, .48f, 2.48f), Quaternion.identity, .01f);
            set[lacquer].Bevel(C(7.535f, Upper + 3.05f, 17.2f), new Vector3(.04f, .40f, 2.38f), Quaternion.identity, .01f);
            SignText(root, "ON AIR", C(7.56f, Upper + 3.05f, 17.2f), 270f, .1f, new Color(1f, .15f, .12f));
        }

        // ---------------------------------------------------------------- the spa

        /// <summary>
        /// The spa (upstairs east pavilion): a porcelain rim round the sunken tub with a spout and candles, a stack of towels, a
        /// vanity with a basin under a tiled wall, a teak bench by the west wall, plants. The caller keeps the tub deck's box and the
        /// vanity's box.
        /// </summary>
        static void SpaDressing(GeoSet set, List<(Vector3, Vector3, Quaternion)> boxes)
        {
            // The tub: a warm stone plinth skirt at the floor and a porcelain rim round the deck; spa runner in front.
            set[trim].Bevel(C(21.5f, Upper + .06f, 4f), new Vector3(2.84f, .12f, 1.84f), Quaternion.identity, .015f);
            Rug(set, C(21.5f, Upper + .028f, 6.2f), 3.4f, 1.8f, Cream, Mat("SpaSage", new Color(.48f, .58f, .52f), .2f), gold);
            float y = Upper + .625f;
            foreach (float z in new[] { 3.25f, 4.75f }) set[Porcelain].Bevel(C(21.5f, y, z), new Vector3(2.62f, .05f, .12f), Quaternion.identity, .02f);
            foreach (float x in new[] { 20.24f, 22.76f }) set[Porcelain].Bevel(C(x, y, 4f), new Vector3(.12f, .05f, 1.62f), Quaternion.identity, .02f);
            // A floor-standing brass filler on the deck: a tall pipe, a curved spout over the water, two cross handles.
            set[Brass].Cylinder(C(21.5f, Upper + .6f, 3.05f), .02f, .62f, 8);
            Rod(set, Brass, C(21.5f, Upper + 1.22f, 3.05f), C(21.5f, Upper + 1.22f, 3.5f), .016f, 8);
            Rod(set, Brass, C(21.5f, Upper + 1.2f, 3.5f), C(21.5f, Upper + 1.14f, 3.52f), .014f, 8);
            foreach (int s in new[] { -1, 1 }) Rod(set, Brass, C(21.5f + s * .05f, Upper + .85f, 3.05f), C(21.5f + s * .14f, Upper + .85f, 3.05f), .012f, 6);
            // Candles in glass jars along the deck's corners, towels folded at its end.
            foreach (var (x, z) in new[] { (20.45f, 3.4f), (20.45f, 4.6f), (22.55f, 4.6f), (22.55f, 3.4f) })
            {
                set[bottleClear].Lathe(C(x, Upper + .6f, z), new[] { new Vector2(.04f, 0f), new Vector2(.044f, .09f), new Vector2(.038f, .09f) }, 10, false, true);
                set[Cream].Cylinder(C(x, Upper + .605f, z), .03f, .075f, 8);
                set[pendantGlow].Lathe(C(x, Upper + .68f, z), new[] { new Vector2(.01f, 0f), new Vector2(.012f, .02f), new Vector2(0f, .045f) }, 6, false, false);
            }
            for (int k = 0; k < 4; k++) set[k % 2 == 0 ? Cream : Porcelain].Bevel(C(22.3f, Upper + .63f + k * .055f, 3.5f), new Vector3(.34f, .05f, .26f), Quaternion.Euler(0, k * 5f, 0), .018f);
            // The vanity along the east wall (x 24.5): basin, tap and mirror, closed four-sided framed subway tile backsplash and sconces.
            Vanity(set, C(24.5f, Upper, 8f), Vector3.left, 2.4f, .6f);
            set[SubwayTile].Box(C(24.485f, Upper + 1.71f, 8f), new Vector3(.03f, 1.70f, 3.4f));
            foreach (float ty in new[] { Upper + .87f, Upper + 2.56f })
                set[trim].Bevel(C(24.47f, ty, 8f), new Vector3(.05f, .06f, 3.52f), Quaternion.identity, .01f);
            foreach (float z in new[] { 6.27f, 9.73f })
                set[trim].Bevel(C(24.47f, Upper + 1.715f, z), new Vector3(.05f, 1.72f, .06f), Quaternion.identity, .01f);
            foreach (float z in new[] { 7.05f, 8.95f })
            {
                set[Brass].Bevel(C(24.465f, Upper + 1.65f, z), new Vector3(.04f, .14f, .09f), Quaternion.identity, .008f);
                set[Brass].Box(C(24.41f, Upper + 1.63f, z), new Vector3(.09f, .018f, .018f));
                set[pendantGlow].Cylinder(C(24.38f, Upper + 1.68f, z), .045f, .16f, 10);
            }
            foreach (int k in new[] { -1, 0, 1 })
                set[Brass].Box(C(23.89f, Upper + .68f, 8f + k * .74f), new Vector3(.018f, .016f, .16f));
            // A teak slatted bench against the west wall, a rolled towel and corner plants kept well clear of the doorway camera.
            var teak = teakOrWood();
            for (int s = 0; s < 6; s++) set[teak].Bevel(C(18.8f, Upper + .44f, 1.3f + s * .3f), new Vector3(.46f, .045f, .26f), Quaternion.identity, .01f);
            foreach (float z in new[] { 1.45f, 3.05f }) set[teak].Box(C(18.8f, Upper + .21f, z), new Vector3(.4f, .42f, .06f));
            set[Cream].Bevel(C(18.8f, Upper + .52f, 2.6f), new Vector3(.3f, .1f, .4f), Quaternion.Euler(0, 6f, 0), .04f);
            boxes.Add((C(18.8f, Upper + .25f, 2.2f), new Vector3(.46f, .5f, 1.9f), Quaternion.identity));
            HousePlant(set, boxes, C(18.9f, Upper, .55f), 1.15f);
            HousePlant(set, boxes, C(23.75f, Upper, .45f), 1.25f);
            // Spa finishing pass: overhead crystal chandelier, west wall art & brass towel rails clear of doorway casing, stocked vanity.
            Chandelier(set, C(21.5f, EaveWall - .26f, 5.2f), .52f, .65f);
            foreach (var (tz, mat) in new[] { (5.05f, Cream), (5.90f, Mat("SpaSage", new Color(.48f, .58f, .52f), .2f)) })
            {
                Rod(set, Brass, C(18.54f, Upper + 1.32f, tz - .32f), C(18.54f, Upper + 1.32f, tz + .32f), .016f, 8);
                set[mat].Bevel(C(18.56f, Upper + 1.06f, tz), new Vector3(.045f, .48f, .44f), Quaternion.identity, .012f);
            }
            Painting(set, C(18.5f, Upper + 2.08f, 7.35f), Vector3.right, 1.25f, .95f, 6);
            Painting(set, C(18.5f, Upper + 2.08f, 9.25f), Vector3.right, 1.25f, .95f, 1);
            foreach (float sz in new[] { 6.45f, 8.3f, 10.15f }) Sconce(set, C(18.5f, Upper + 2.08f, sz), Vector3.right);
            set[Walnut].Bevel(C(24.15f, Upper + .89f, 7.25f), new Vector3(.26f, .02f, .38f), Quaternion.identity, .005f);
            set[Brass].Cylinder(C(24.18f, Upper + .9f, 7.16f), .03f, .14f, 8);
            set[Brass].Cylinder(C(24.12f, Upper + .9f, 7.34f), .026f, .11f, 8);
            set[Porcelain].Bevel(C(24.22f, Upper + .91f, 6.95f), new Vector3(.22f, .04f, .24f), Quaternion.identity, .01f);
        }

        // ---------------------------------------------------------------- the dressing room

        /// <summary>
        /// The dressing room (upstairs west front room): the central rack (the caller's 4.0 x 1.8 x 0.4 cover box) as a walnut
        /// wardrobe unit with drawers, brass pulls, a back panel and chrome rails the garments hang from, hangers over each coat,
        /// a full-length mirror, two velvet ottomans and a gilt frame on the trophy plinth.
        /// </summary>
        static void DressingRoomDressing(GeoSet set, List<(Vector3, Vector3, Quaternion)> boxes)
        {
            var unit = C(-12.75f, Upper, 16.6f);
            set[Walnut].Bevel(unit + new Vector3(0f, .27f, 0f), new Vector3(4f, .54f, .4f), Quaternion.identity, .015f);
            for (int i = 0; i < 8; i++)
                foreach (int s in new[] { -1, 1 })
                {
                    float x = -1.75f + i * .5f;
                    set[Mat("DrawerFront", new Color(.34f, .21f, .13f), .5f)].Bevel(unit + new Vector3(x, .27f, s * .205f), new Vector3(.46f, .46f, .014f), Quaternion.identity, .006f);
                    set[Brass].Box(unit + new Vector3(x, .38f, s * .22f), new Vector3(.12f, .014f, .014f));
                }
            set[Walnut].Box(unit + new Vector3(0f, 1.2f, 0f), new Vector3(3.9f, 1.2f, .04f));
            foreach (int s in new[] { -1, 1 }) set[Walnut].Bevel(unit + new Vector3(s * 1.98f, .9f, 0f), new Vector3(.05f, 1.8f, .4f), Quaternion.identity, .01f);
            set[trim].Bevel(unit + new Vector3(0f, 1.79f, 0f), new Vector3(4.04f, .05f, .44f), Quaternion.identity, .01f);
            foreach (int s in new[] { -1, 1 })
            {
                Rod(set, chrome, unit + new Vector3(-1.9f, 1.57f, s * .23f), unit + new Vector3(1.9f, 1.57f, s * .23f), .012f, 6);
                set[Walnut].Box(unit + new Vector3(0f, 1.74f, s * .2f), new Vector3(3.9f, .03f, .06f));
                // A hanger over each coat on this side (the garments are ChateauDecor's: 10 a side from x -14.5, every .36).
                for (int i = 0; i < 10; i++) set[Brass].Box(C(-14.5f + i * .36f, Upper + 1.56f, 16.6f + s * .23f), new Vector3(.32f, .014f, .014f));
            }
            boxes.Add((unit + Vector3.up * .9f, new Vector3(4f, 1.8f, .4f), Quaternion.identity));
            // The full-length mirror on the east wall, and two velvet ottomans.
            Mirror(set, C(-7.5f, Upper + 1.3f, 16.6f), Vector3.left, 1.1f, 2.1f);
            var velvet = Mat("RoseVelvet", new Color(.62f, .16f, .22f), .3f);
            foreach (float z in new[] { 15.7f, 17.6f })
            {
                var o = C(-9.4f, Upper, z);
                set[velvet].Lathe(o + Vector3.up * .08f, new[] { new Vector2(.4f, 0f), new Vector2(.44f, .12f), new Vector2(.4f, .26f), new Vector2(.2f, .3f), new Vector2(0f, .3f) }, 16, true, false);
                foreach (int a in new[] { -1, 1 }) foreach (int b in new[] { -1, 1 }) set[Brass].Cylinder(o + new Vector3(a * .26f, 0f, b * .26f), .022f, .1f, 6);
                boxes.Add((o + Vector3.up * .22f, new Vector3(.9f, .44f, .9f), Quaternion.identity));
            }
            // The trophy plinth (x -15.5, z 18.4): a gilt rim round its top, where the helmet sits.
            set[gold].Bevel(C(-15.5f, Upper + .92f, 18.4f), new Vector3(.68f, .035f, .68f), Quaternion.identity, .01f);
            set[gold].Bevel(C(-15.5f, Upper + .04f, 18.4f), new Vector3(.66f, .08f, .66f), Quaternion.identity, .01f);
            // Dressing room boutique upgrade: area rug, twin chandeliers, mirror flanking sconces, console vitrines, couture canvases & hatboxes.
            Rug(set, C(-12.75f, Upper + .025f, 16.6f), 6.4f, 4.4f, Cream, velvet, gold);
            foreach (float cx in new[] { -10.5f, -14.8f }) Chandelier(set, C(cx, EaveWall - .26f, 16.6f), .48f, .62f);
            foreach (float sz in new[] { 15.65f, 17.55f }) Sconce(set, C(-7.5f, Upper + 1.65f, sz), Vector3.left);
            foreach (var (vz, col) in new[] { (14.55f, velvet), (18.65f, gold) })
            {
                set[Walnut].Bevel(C(-7.8f, Upper + .4f, vz), new Vector3(.45f, .8f, 1.05f), Quaternion.identity, .012f);
                set[trim].Bevel(C(-7.8f, Upper + .815f, vz), new Vector3(.47f, .03f, 1.09f), Quaternion.identity, .006f);
                boxes.Add((C(-7.8f, Upper + .42f, vz), new Vector3(.46f, .84f, 1.06f), Quaternion.identity));
                set[col].Cylinder(C(-7.8f, Upper + .83f, vz - .24f), .13f, .14f, 12);
                set[Cream].Bevel(C(-7.8f, Upper + .91f, vz + .24f), new Vector3(.2f, .16f, .24f), Quaternion.identity, .015f);
            }
            for (int i = 0; i < 3; i++)
                Painting(set, C(-18f, Upper + 2.1f, 14.95f + i * 1.65f), Vector3.right, 1.15f, 1.35f, (i * 2 + 1) % 8);
            foreach (float sz in new[] { 14.1f, 15.78f, 17.42f, 19.1f }) Sconce(set, C(-18f, Upper + 2.1f, sz), Vector3.right);
            foreach (float hx in new[] { -14.1f, -11.4f })
            {
                set[velvet].Cylinder(C(hx, Upper + 1.815f, 16.6f), .16f, .12f, 12);
                set[Cream].Cylinder(C(hx, Upper + 1.935f, 16.6f), .12f, .09f, 12);
            }
        }
    }
}
#endif
