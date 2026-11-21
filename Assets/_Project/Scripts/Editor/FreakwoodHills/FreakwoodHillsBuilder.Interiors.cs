#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;

namespace ProjectHollywood.Editor.FreakwoodHills
{
    // Furniture for the villas, the pool house and the guest house (2026-11-04: their rooms were still furnished with plain
    // bevelled boxes). Every piece is modelled from a few parts (seat cushions, legs, a stone top, a frame) but keeps the
    // collision box the old block had, so cover, routes and the escape windows play exactly as before; the new extras (stools,
    // a fridge, a shelf, a tub, an armchair) stand against walls or out of the doorways' lines. Coordinates are the caller's
    // (a villa's lot frame, or world for the pool house and guest house).
    public static partial class FreakwoodHillsBuilder
    {
        static Material Fabric(string name, Color color) => Mat(name, color, .22f);
        static Material Walnut => Mat("Walnut", new Color(.3f, .19f, .12f), .45f);
        static Material Brass => Mat("BrushedBrass", new Color(.78f, .62f, .34f), .55f, .85f);
        static Material Leaf => Mat("HouseplantLeaf", new Color(.16f, .34f, .14f), .35f);
        static Material Terracotta => Mat("PlanterTerracotta", new Color(.66f, .36f, .24f), .2f);
        static Material Porcelain => Mat("Porcelain", new Color(.95f, .95f, .93f), .75f);

        /// <summary>A sofa (or, narrow, an armchair) standing at c on the floor, its seat facing `facing`: a base, seat and back
        /// cushions, arms, short legs, two throw pillows. The collision box is the whole sofa, w wide and d deep.</summary>
        static void Sofa(GeoSet set, List<(Vector3, Vector3, Quaternion)> boxes, Vector3 c, Vector3 facing, float w, float d, Material fabric, Material pillow, Material legs, bool collide = true)
            => PlushSofa(set, boxes, c, facing, w, d, fabric, pillow, legs, collide);   // the modelled sofa (FreakwoodHillsBuilder.Furniture), for every room that has one

        /// <summary>A low table: a stone top on a walnut frame with a shelf under it, a stack of books and a bowl on top.</summary>
        static void CoffeeTable(GeoSet set, List<(Vector3, Vector3, Quaternion)> boxes, Vector3 c, Vector2 size, Material top)
        {
            set[top].Bevel(c + Vector3.up * .415f, new Vector3(size.x, .05f, size.y), Quaternion.identity, .012f);
            set[Walnut].Box(c + Vector3.up * .12f, new Vector3(size.x - .14f, .03f, size.y - .14f));
            foreach (int a in new[] { -1, 1 }) foreach (int b in new[] { -1, 1 })
                set[Walnut].Box(c + new Vector3(a * (size.x * .5f - .06f), .2f, b * (size.y * .5f - .06f)), new Vector3(.05f, .4f, .05f));
            var books = c + new Vector3(-size.x * .25f, .44f, 0f);
            set[rugNavy].Bevel(books + Vector3.up * .02f, new Vector3(.32f, .04f, .24f), Quaternion.Euler(0, 8f, 0), .005f);
            set[rugBurgundy].Bevel(books + Vector3.up * .06f, new Vector3(.28f, .04f, .21f), Quaternion.Euler(0, -5f, 0), .005f);
            set[Brass].Lathe(c + new Vector3(size.x * .22f, .44f, 0f), new[] { new Vector2(.05f, 0f), new Vector2(.16f, .07f), new Vector2(.17f, .08f), new Vector2(0f, .02f) }, 16, false, false);
            boxes.Add((c + Vector3.up * .22f, new Vector3(size.x, .44f, size.y), Quaternion.identity));
        }

        /// <summary>A potted plant on the floor at foot: a terracotta pot and a few leafy tiers. Collides as a small post.</summary>
        static void HousePlant(GeoSet set, List<(Vector3, Vector3, Quaternion)> boxes, Vector3 foot, float height)
        {
            set[Terracotta].Lathe(foot, new[] { new Vector2(.15f, 0f), new Vector2(.2f, .34f), new Vector2(.22f, .36f), new Vector2(.22f, .4f), new Vector2(0f, .37f) }, 14, false, false);
            set[Walnut].Cylinder(foot + Vector3.up * .37f, .02f, height * .55f, 6);
            int tiers = 4;
            for (int i = 0; i < tiers; i++)
            {
                float t = (i + 1f) / tiers, s = Mathf.Lerp(.55f, .3f, t);
                var at = foot + Vector3.up * Mathf.Lerp(.55f, height - .15f, t);
                set[Leaf].Bevel(at, new Vector3(s, s * .55f, s * .85f), Quaternion.Euler(8f * i, 37f * i, -6f * i), s * .24f);
            }
            boxes.Add((foot + Vector3.up * .5f, new Vector3(.45f, 1f, .45f), Quaternion.identity));
        }

        /// <summary>A floor lamp: a weighted brass foot, a stem and a linen shade that glows.</summary>
        static void FloorLamp(GeoSet set, List<(Vector3, Vector3, Quaternion)> boxes, Vector3 foot)
        {
            set[Brass].Lathe(foot, new[] { new Vector2(.17f, 0f), new Vector2(.17f, .025f), new Vector2(.03f, .04f), new Vector2(0f, .04f) }, 14, false, false);
            set[Brass].Cylinder(foot, .015f, 1.42f, 6);
            set[pendantGlow].Lathe(foot + Vector3.up * 1.3f, new[] { new Vector2(.2f, 0f), new Vector2(.15f, .3f) }, 14, false, false);
            boxes.Add((foot + Vector3.up * .7f, new Vector3(.3f, 1.4f, .3f), Quaternion.identity));
        }

        /// <summary>A bar stool at foot: a round leather seat on a brass stem with a foot ring.</summary>
        static void BarStool(GeoSet set, List<(Vector3, Vector3, Quaternion)> boxes, Vector3 foot, Material seat)
        {
            set[blackPaint].Lathe(foot, new[] { new Vector2(.2f, 0f), new Vector2(.2f, .015f), new Vector2(.04f, .03f), new Vector2(0f, .03f) }, 14, false, false);
            set[Brass].Cylinder(foot, .025f, .66f, 6);
            set[Brass].Annulus(foot + Vector3.up * .28f, .14f, .16f, 14);
            set[seat].Lathe(foot + Vector3.up * .66f, new[] { new Vector2(.16f, 0f), new Vector2(.19f, .04f), new Vector2(.19f, .07f), new Vector2(.15f, .1f), new Vector2(0f, .1f) }, 14, false, true);
            boxes.Add((foot + Vector3.up * .38f, new Vector3(.38f, .76f, .38f), Quaternion.identity));
        }

        /// <summary>A bed at c (on the floor) with its head towards `head`: a walnut frame, a tall upholstered headboard,
        /// the mattress, a duvet folded back, pillows and a throw. The collision box covers the bed (w x len) and the headboard.</summary>
        static void Bed(GeoSet set, List<(Vector3, Vector3, Quaternion)> boxes, Vector3 c, Vector3 head, float w, float len, Material duvet, Material board, Material throwMat)
        {
            var rot = Quaternion.LookRotation(head); var right = Vector3.Cross(Vector3.up, head).normalized;
            Vector3 P(float u, float y, float o) => c + right * u + Vector3.up * y + head * o;
            set[Walnut].Bevel(P(0, .17f, 0), new Vector3(w + .08f, .22f, len + .04f), rot, .02f);
            set[Porcelain].Bevel(P(0, .38f, 0), new Vector3(w - .04f, .22f, len - .08f), rot, .06f);
            set[duvet].Bevel(P(0, .5f, -len * .14f), new Vector3(w + .02f, .07f, len * .7f), rot, .03f);
            set[duvet].Bevel(P(0, .53f, len * .2f - .06f), new Vector3(w + .02f, .1f, .26f), rot, .045f);
            set[throwMat].Bevel(P(0, .55f, -len * .36f), new Vector3(w + .06f, .03f, .48f), rot, .012f);
            int pillows = w > 1.5f ? 2 : 1;
            for (int i = 0; i < pillows; i++)
            {
                float u = pillows == 1 ? 0f : (i == 0 ? -w * .24f : w * .24f);
                set[Porcelain].Bevel(P(u, .6f, len * .5f - .32f), new Vector3(w / pillows - .14f, .16f, .38f), rot * Quaternion.Euler(16f, 0, 0), .07f);
            }
            set[board].Bevel(P(0, .72f, len * .5f + .06f), new Vector3(w + .1f, 1.05f, .12f), rot, .06f);
            set[Brass].Box(P(0, .19f, len * .5f + .06f), new Vector3(w + .1f, .03f, .13f), rot);
            boxes.Add((P(0, .3f, .07f), new Vector3(w + .08f, .6f, len + .18f), rot));
            boxes.Add((P(0, .7f, len * .5f + .06f), new Vector3(w + .1f, 1.05f, .12f), rot));
        }

        /// <summary>A freestanding bathtub at c, long along `along`: a rounded white shell with water in it and a brass tap.</summary>
        static void Bathtub(GeoSet set, List<(Vector3, Vector3, Quaternion)> boxes, Vector3 c, Vector3 along, float len, float w)
        {
            var rot = Quaternion.LookRotation(along);
            set[Porcelain].Bevel(c + Vector3.up * .3f, new Vector3(w, .6f, len), rot, .2f);
            set[tubWater].Bevel(c + Vector3.up * .55f, new Vector3(w - .16f, .02f, len - .2f), rot, .1f);
            set[Brass].Cylinder(c + along * (len * .5f - .14f) + Vector3.up * .6f, .025f, .22f, 6);
            set[Brass].Box(c + along * (len * .5f - .2f) + Vector3.up * .8f, new Vector3(.03f, .03f, .14f), rot);
            boxes.Add((c + Vector3.up * .3f, new Vector3(w, .6f, len), rot));
        }

        /// <summary>A vanity against a wall: a walnut cabinet on a recessed plinth, a stone top, a round basin and a brass tap,
        /// a mirror over it. back is the wall face behind it (at the floor), facing into the room.</summary>
        static void Vanity(GeoSet set, Vector3 back, Vector3 facing, float w, float depth)
        {
            var rot = Quaternion.LookRotation(facing); Vector3 P(float y, float o) => back + Vector3.up * y + facing * o;
            set[blackPaint].Box(P(.06f, depth * .5f - .04f), new Vector3(w - .1f, .12f, depth - .1f), rot);
            set[Walnut].Bevel(P(.47f, depth * .5f), new Vector3(w, .7f, depth), rot, .012f);
            set[marbleFloor].Bevel(P(.84f, depth * .5f + .01f), new Vector3(w + .04f, .04f, depth + .03f), rot, .006f);
            set[Porcelain].Lathe(P(.86f, depth * .55f), new[] { new Vector2(.14f, 0f), new Vector2(.2f, .1f), new Vector2(.21f, .13f), new Vector2(.18f, .13f), new Vector2(0f, .03f) }, 16, false, false);
            set[Brass].Cylinder(P(.86f, .1f), .018f, .28f, 6);
            set[Brass].Box(P(1.13f, .18f), new Vector3(.025f, .025f, .18f), rot);
            Mirror(set, P(1.65f, 0f), facing, Mathf.Min(1.2f, w - .2f), .8f);
        }

        /// <summary>A kitchen island at c: a cabinet on a recessed kick with door lines, a thick stone top with waterfall ends.</summary>
        static void Island(GeoSet set, Vector3 c, Vector3 size, Material body, Material stone)
        {
            set[blackPaint].Box(c + Vector3.up * .05f, new Vector3(size.x - .12f, .1f, size.z - .12f));
            set[body].Bevel(c + Vector3.up * (.1f + (size.y - .16f) * .5f), new Vector3(size.x - .04f, size.y - .16f, size.z - .04f), Quaternion.identity, .01f);
            for (int i = 1; i < 4; i++) set[blackPaint].Box(c + new Vector3(-size.x * .5f + size.x * i / 4f, size.y * .5f, size.z * .5f - .015f), new Vector3(.008f, size.y - .3f, .01f));
            set[stone].Bevel(c + Vector3.up * (size.y - .03f), new Vector3(size.x + .1f, .06f, size.z + .12f), Quaternion.identity, .008f);
            foreach (int s in new[] { -1, 1 }) set[stone].Bevel(c + new Vector3(s * (size.x * .5f + .02f), size.y * .5f, 0), new Vector3(.06f, size.y, size.z + .12f), Quaternion.identity, .008f);
        }

        // ---------------------------------------------------------------- the villas' rooms

        /// <summary>The villa's ground floor, furnished (lot frame, floor at f, ceiling h over it). Keeps the old collision boxes
        /// for the sofa, the coffee table, the island, the counter, the bed and the vanity; the wardrobe is the caller's.</summary>
        static void VillaInterior(GeoSet set, List<(Vector3, Vector3, Quaternion)> boxes, bool modern, float f, float h)
        {
            var sofa = modern ? Fabric("CharcoalBoucle", new Color(.22f, .22f, .24f)) : Fabric("TerracottaLinen", new Color(.72f, .4f, .26f));
            var pillow = modern ? Fabric("MustardVelvet", new Color(.78f, .58f, .18f)) : Fabric("IndigoLinen", new Color(.18f, .24f, .42f));
            var stone = modern ? marbleFloor : Mat("Travertine counter", new Color(.86f, .8f, .7f), .45f);
            var cabinets = modern ? whitePaint : Mat("SageCabinet", new Color(.52f, .58f, .48f), .35f);

            // Living room (x 0-12, z 0-8): chandelier over the coffee table, draped side window, art & sconces along the hall wall.
            Chandelier(set, new Vector3(5.6f, f + h - .26f, 4.1f), .68f, .72f);
            Rug(set, new Vector3(5.5f, f + .013f, 4.7f), 4.4f, 3.3f, modern ? rugCream : rugBurgundy, modern ? rugNavy : rugCream, gold);
            Sofa(set, boxes, new Vector3(5.5f, f, 5.6f), Vector3.back, 3.2f, .95f, sofa, pillow, modern ? Brass : Walnut);
            CoffeeTable(set, boxes, new Vector3(5.5f, f, 3.9f), new Vector2(1.6f, .8f), stone);
            FloorLamp(set, boxes, new Vector3(3.5f, f, 6.1f));
            // Two armchairs at the table's ends, turned in; a sideboard under the canvas with a lamp and a bowl.
            Sofa(set, boxes, new Vector3(3.05f, f, 4.1f), Vector3.right, .95f, .85f, pillow, sofa, modern ? Brass : Walnut);
            Sofa(set, boxes, new Vector3(8.05f, f, 4.1f), Vector3.left, .95f, .85f, pillow, sofa, modern ? Brass : Walnut);
            var board = new Vector3(7.6f, f, 7.62f);
            set[blackPaint].Box(board + Vector3.up * .05f, new Vector3(2.1f, .1f, .36f));
            set[Walnut].Bevel(board + Vector3.up * .42f, new Vector3(2.2f, .64f, .45f), Quaternion.identity, .012f);
            for (int k = 1; k < 4; k++) set[blackPaint].Box(board + new Vector3(-1.1f + k * .55f, .42f, -.228f), new Vector3(.008f, .56f, .01f));
            set[stone].Bevel(board + Vector3.up * .755f, new Vector3(2.24f, .03f, .47f), Quaternion.identity, .005f);
            set[Brass].Lathe(board + new Vector3(-.7f, .77f, 0f), new[] { new Vector2(.08f, 0f), new Vector2(.1f, .2f), new Vector2(.03f, .34f), new Vector2(.03f, .42f) }, 12, false, false);
            set[pendantGlow].Lathe(board + new Vector3(-.7f, 1.19f, 0f), new[] { new Vector2(.17f, 0f), new Vector2(.12f, .22f) }, 12, false, false);
            set[rugBurgundy].Bevel(board + new Vector3(-.05f, .79f, 0f), new Vector3(.26f, .04f, .34f), Quaternion.Euler(0f, 8f, 0f), .005f);
            set[gold].Box(board + new Vector3(-.05f, .82f, 0f), new Vector3(.22f, .03f, .28f));
            FlowerBowl(set, board + new Vector3(.55f, .77f, 0f), modern ? rugCream : flowerWhite);
            boxes.Add((board + Vector3.up * .4f, new Vector3(2.2f, .8f, .45f), Quaternion.identity));
            HousePlant(set, boxes, new Vector3(11.35f, f, .95f), 1.7f);
            Painting(set, new Vector3(7.6f, f + 1.85f, 7.92f), Vector3.back, 1.6f, 1f, modern ? 6 : 3);
            foreach (float sx in new[] { 6.52f, 8.68f }) Sconce(set, new Vector3(sx, f + 1.85f, 7.92f), Vector3.back);
            Painting(set, new Vector3(10.35f, f + 1.85f, 7.92f), Vector3.back, .95f, 1.25f, modern ? 0 : 7);
            // Draped linen curtains & brass/iron rod framing the west living window (x .42, z 3.0..4.4).
            var curtainMat = modern ? rugCream : Fabric("VillaDrapery", new Color(.84f, .79f, .71f));
            Rod(set, modern ? blackPaint : Brass, new Vector3(.46f, f + 2.5f, 2.55f), new Vector3(.46f, f + 2.5f, 4.85f), .022f, 8);
            foreach (float cz in new[] { 2.75f, 4.65f })
                set[curtainMat].Bevel(new Vector3(.46f, f + 1.25f, cz), new Vector3(.12f, 2.46f, .38f), Quaternion.identity, .025f);

            // Kitchen (x 12-20): glowing island pendants, styled island ends clear of center pickup, kitchen runner, cookware & culinary art.
            Island(set, new Vector3(16f, f, 4f), new Vector3(3f, .92f, 1.1f), cabinets, stone);
            boxes.Add((new Vector3(16f, f + .46f, 4f), new Vector3(3f, .92f, 1.1f), Quaternion.identity));
            foreach (float x in new[] { 15f, 16f, 17f }) BarStool(set, boxes, new Vector3(x, f, 2.95f), modern ? Fabric("TanLeather", new Color(.55f, .36f, .2f)) : sofa);
            foreach (float x in new[] { 15f, 16f, 17f })
            {
                Pendant(set, new Vector3(x, f + h - .92f, 4f));
                set[pendantGlow].Blob(new Vector3(x, f + h - 1.12f, 4f), Vector3.one * .065f, 6, 10);
            }
            Rug(set, new Vector3(17.75f, f + .013f, 4.1f), 1.15f, 3.8f, modern ? rugNavy : rugBurgundy, rugCream, gold);
            // West island end: walnut cutting board, ceramic bowl of citrus & bottle; East end: espresso machine & mugs (center 16f left open for pickup).
            set[Walnut].Bevel(new Vector3(14.85f, f + .935f, 3.95f), new Vector3(.42f, .03f, .32f), Quaternion.Euler(0, 6f, 0), .006f);
            set[stone].Lathe(new Vector3(14.95f, f + .95f, 4.18f), new[] { new Vector2(.05f, 0f), new Vector2(.14f, .06f), new Vector2(.15f, .075f), new Vector2(0f, .02f) }, 12, false, false);
            set[Mat("CitrusGold", new Color(.9f, .62f, .1f), .4f)].Blob(new Vector3(14.95f, f + 1.01f, 4.18f), new Vector3(.07f, .05f, .07f), 6, 10);
            set[bottleGreen].Lathe(new Vector3(14.72f, f + .95f, 3.82f), new[] { new Vector2(.04f, 0f), new Vector2(.042f, .18f), new Vector2(.018f, .25f), new Vector2(.018f, .3f) }, 8, true, true);
            set[blackPaint].Bevel(new Vector3(17.15f, f + 1.07f, 4.08f), new Vector3(.26f, .3f, .28f), Quaternion.identity, .012f);
            set[Brass].Box(new Vector3(17.15f, f + 1.06f, 3.93f), new Vector3(.18f, .08f, .04f));
            foreach (float mz in new[] { 3.74f, 3.86f })
                set[whitePaint].Lathe(new Vector3(16.95f, f + .92f, mz), new[] { new Vector2(.038f, 0f), new Vector2(.04f, .09f) }, 10, true, true);
            set[blackPaint].Box(new Vector3(19.25f, f + .05f, 4f), new Vector3(.5f, .1f, 4.9f));
            set[cabinets].Bevel(new Vector3(19.27f, f + .5f, 4f), new Vector3(.6f, .8f, 5f), Quaternion.identity, .01f);
            for (int i = 1; i < 6; i++) set[blackPaint].Box(new Vector3(18.965f, f + .5f, 1.5f + i * 5f / 6f), new Vector3(.01f, .66f, .008f));
            for (int i = 0; i < 6; i++) set[Brass].Box(new Vector3(18.955f, f + .68f, 1.65f + i * 5f / 6f), new Vector3(.016f, .14f, .016f));
            set[stone].Bevel(new Vector3(19.25f, f + .9f, 4f), new Vector3(.68f, .05f, 5.04f), Quaternion.identity, .006f);
            // Split backsplash either side of the east kitchen window [3.0..4.4] and crisp shaker doors / pulls on upper cupboards & island.
            foreach (var (bz0, bz1) in new[] { (1.52f, 2.91f), (4.49f, 6.48f) })
                set[modern ? SubwayTile : stone].Box(new Vector3(19.585f, f + 1.3f, (bz0 + bz1) * .5f), new Vector3(.022f, .76f, bz1 - bz0));
            foreach (int i in new[] { 0, 1, 2 }) set[Brass].Box(new Vector3(16f + (i - 1) * .95f, f + .7f, 3.44f), new Vector3(.18f, .018f, .018f));
            set[darkGlass].Box(new Vector3(19.28f, f + .925f, 3.7f), new Vector3(.42f, .01f, .55f));
            set[blackPaint].Box(new Vector3(19.25f, f + .93f, 5.6f), new Vector3(.5f, .012f, .6f));
            set[Brass].Lathe(new Vector3(19.25f, f + .938f, 5.5f), new[] { new Vector2(.1f, 0f), new Vector2(.11f, .14f), new Vector2(.03f, .18f) }, 12, true, true);
            set[Brass].Cylinder(new Vector3(19.52f, f + .92f, 3.7f), .02f, .3f, 6);
            Painting(set, new Vector3(13.3f, f + 1.85f, .40f), Vector3.forward, .95f, .75f, modern ? 5 : 4);
            boxes.Add((new Vector3(19.25f, f + .46f, 4f), new Vector3(.6f, .92f, 5f), Quaternion.identity));
            foreach (var (z0, z1) in new[] { (1.5f, 2.8f), (4.6f, 6.5f) })
            {
                float cz = (z0 + z1) * .5f, span = z1 - z0;
                set[cabinets].Bevel(new Vector3(19.47f, f + 2.05f, cz), new Vector3(.35f, .75f, span), Quaternion.identity, .01f);
                int nd = span > 1.5f ? 3 : 2;
                float dw = span / nd;
                for (int d = 0; d < nd; d++)
                {
                    float dz = z0 + dw * (d + .5f);
                    set[stone].Box(new Vector3(19.29f, f + 2.05f, dz), new Vector3(.012f, .6f, dw - .1f));
                    set[cabinets].Box(new Vector3(19.285f, f + 2.05f, dz), new Vector3(.01f, .52f, dw - .16f));
                    set[Brass].Box(new Vector3(19.275f, f + 1.82f, dz + (d % 2 == 0 ? .1f : -.1f)), new Vector3(.016f, .11f, .016f));
                }
            }
            var fridge = new Vector3(19.25f, f + 1f, 7.15f);
            set[modern ? Mat("BrushedSteel", new Color(.72f, .73f, .74f), .6f, .9f) : cabinets].Bevel(fridge, new Vector3(.62f, 2f, .78f), Quaternion.identity, .02f);
            set[Brass].Box(fridge + new Vector3(-.33f, .1f, -.3f), new Vector3(.025f, .9f, .025f));
            boxes.Add((fridge, new Vector3(.62f, 2f, .78f), Quaternion.identity));

            // Bedroom (x 0-8, z 10-14): nightstand + warm bedside lamp, tufted bench, companion art & warm pendant, keeping back window [2.4..3.6] clear.
            Rug(set, new Vector3(4f, f + .013f, 12f), 2.9f, 2.5f, modern ? rugNavy : rugCream, modern ? rugCream : rugBurgundy, gold);
            Bed(set, boxes, new Vector3(4f, f, 12.3f), Vector3.forward, 1.9f, 2f, Fabric("Linen", new Color(.93f, .91f, .86f)),
                modern ? Fabric("GreyVelvet", new Color(.42f, .43f, .45f)) : Fabric("RustVelvet", new Color(.55f, .26f, .16f)), pillow);
            var nstand = new Vector3(5.45f, f, 13.35f);
            set[Walnut].Bevel(nstand + Vector3.up * .28f, new Vector3(.52f, .56f, .46f), Quaternion.identity, .012f);
            foreach (float dy in new[] { .18f, .42f }) set[Brass].Box(nstand + new Vector3(0f, dy, -.235f), new Vector3(.14f, .018f, .016f));
            set[Brass].Lathe(nstand + new Vector3(0f, .56f, 0f), new[] { new Vector2(.06f, 0f), new Vector2(.07f, .16f), new Vector2(.025f, .26f) }, 10, true, true);
            set[pendantGlow].Lathe(nstand + new Vector3(0f, .82f, 0f), new[] { new Vector2(.15f, 0f), new Vector2(.1f, .18f) }, 10, true, true);
            boxes.Add((nstand + Vector3.up * .28f, new Vector3(.52f, .56f, .46f), Quaternion.identity));
            Chandelier(set, new Vector3(4f, f + h - .2f, 12.1f), .45f, .55f);
            Painting(set, new Vector3(4.5f, f + 1.95f, 13.62f), Vector3.back, .8f, .55f, modern ? 2 : 5);
            Sconce(set, new Vector3(5.32f, f + 1.45f, 13.64f), Vector3.back);

            // The den (x 8-14): a bookcase on the bedroom wall, an armchair and a lamp facing it, a rug; the back door between.
            var shelf = new Vector3(8.3f, f + 1.05f, 12f);
            set[Walnut].Bevel(shelf, new Vector3(.4f, 2.1f, 2.6f), Quaternion.identity, .01f);
            Books(set, new Vector3(8.505f, 0, 10.8f), new Vector3(8.505f, 0, 13.2f), f + .25f, f + 1.95f, Vector3.right);
            boxes.Add((shelf, new Vector3(.4f, 2.1f, 2.6f), Quaternion.identity));
            Rug(set, new Vector3(11f, f + .013f, 12f), 2.8f, 2.4f, rugCream, rugNavy, gold);
            Sofa(set, boxes, new Vector3(13.05f, f, 12.4f), Vector3.left, 1f, .9f, pillow, sofa, Walnut);
            FloorLamp(set, boxes, new Vector3(13.45f, f, 13.4f));

            // Bathroom (x 14-20): vanity sconces, bath runner rug, heated brass towel rail, apothecary jars & flush ceiling lantern.
            Vanity(set, new Vector3(18.6f, f, 13.65f), Vector3.back, 1.6f, .6f);
            boxes.Add((new Vector3(18.6f, f + .45f, 13.35f), new Vector3(1.6f, .9f, .6f), Quaternion.identity));
            foreach (float sx in new[] { 17.64f, 19.52f }) Sconce(set, new Vector3(sx, f + 1.6f, 13.62f), Vector3.back);
            foreach (float jx in new[] { 17.98f, 18.14f })
                set[whitePaint].Lathe(new Vector3(jx, f + .92f, 13.38f), new[] { new Vector2(.045f, 0f), new Vector2(.045f, .14f), new Vector2(.025f, .17f) }, 8, true, true);
            Rug(set, new Vector3(17.2f, f + .013f, 12.1f), 2.1f, 1.05f, rugCream, pillow, gold);
            Rod(set, Brass, new Vector3(15.55f, f + 1.25f, 13.56f), new Vector3(16.25f, f + 1.25f, 13.56f), .016f, 8);
            set[whitePaint].Bevel(new Vector3(15.9f, f + 1.02f, 13.56f), new Vector3(.45f, .46f, .04f), Quaternion.identity, .012f);
            set[pendantGlow].Lathe(new Vector3(17.2f, f + h - .28f, 12.1f), new[] { new Vector2(.22f, 0f), new Vector2(.2f, .16f), new Vector2(0f, .18f) }, 14, true, true);
            Bathtub(set, boxes, new Vector3(14.7f, f, 12.45f), Vector3.forward, 1.7f, .8f);
            HousePlant(set, boxes, new Vector3(19.4f, f, 10.55f), 1.2f);
        }
    }
}
#endif
