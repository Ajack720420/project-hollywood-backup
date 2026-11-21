#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectHollywood.Editor.FreakwoodHills
{
    // 2026-11-04 polish pass, from the review shots: the grand stairs' open sides showed the floor's marble tiles on the treads'
    // cut ends; the master and guest suites were a bed in an empty room and the gallery a runner on a bare floor; mirrors were
    // chrome, so indoors they showed the sky (blue screens on the walls); the guest house had an empty bathroom (its medkit
    // spinning over bare boards) and a bare front half; the pool house had a sofa; the garden terrace was 50 m of empty paving;
    // and the sky had no birds in it. Everything here is dressing: a piece that blocks a player adds its box to the caller's list,
    // and stands clear of the doors' swings, the hiding spots' entry points, the escape windows and the receipt markers.
    public static partial class FreakwoodHillsBuilder
    {
        // ---------------------------------------------------------------- the grand stairs' open sides

        /// <summary>A closed string over each grand stair's open side (the flights as GrandStairs builds them: 15 risers, a 1 m
        /// landing, 15 more): a plaster spandrel from the floor to just over the nosings, capped with a stone moulding the
        /// balusters stand on, a stone skirting, and three panels framed in stone.</summary>
        static void StairSpandrels(GeoSet set)
        {
            const int perFlight = 15; const float tread = .34f, landing = 1f;
            float rise = (Upper - Ffl) / (perFlight * 2), slope = rise / tread;
            float zl = perFlight * tread, z2 = zl + landing, run = z2 + perFlight * tread;
            // The string's top: .1 over the nosing line, level across the landing and over the top tread.
            float Top(float z) => z <= zl ? Ffl + rise + z * slope + .1f
                                : z <= z2 ? Ffl + (perFlight + 1) * rise + .1f
                                : Mathf.Min(Upper + .1f, Ffl + (perFlight + 1) * rise + (z - z2) * slope + .1f);
            var panel = Mat("Wainscot", new Color(.86f, .84f, .79f), .35f);
            // The capping (x = out of the face, y = up from the string's top): a rounded nosing, a fillet, and a flat top running back
            // under the balusters (they stand 8 cm in from the treads' ends).
            var cap = new[] { new Vector2(0f, -.16f), new Vector2(.025f, -.15f), new Vector2(.045f, -.12f), new Vector2(.05f, -.07f), new Vector2(.03f, -.03f), new Vector2(.035f, 0f), new Vector2(-.13f, 0f) };
            var stations = new[] { 0f, zl, z2, run - tread, run };
            foreach (int s in new[] { -1, 1 })
            {
                var n = new Vector3(-s, 0f, 0f);   // out of the stair, into the hall
                float face = s * 4.77f;            // 3 cm proud of the treads' ends (x = s * 4.8)
                var outline = new List<Vector2> { new Vector2(0f, Ffl), new Vector2(run, Ffl) };
                for (int i = stations.Length - 1; i >= 0; i--) outline.Add(new Vector2(stations[i], Top(stations[i]) - .12f));
                set[plaster].Shape(C(face, 0f, 0f), Vector3.forward, Vector3.up, outline, n);
                // Extrude puts "out" on the right of travel: up the stair for the west one, down it for the east.
                var path = new List<Vector3>();
                foreach (float z in stations) path.Add(C(face, Top(z), z));
                if (s > 0) path.Reverse();
                set[trim].Extrude(path, cap, false);
                set[trim].Bevel(C(face, Ffl + .09f, run * .5f) + n * .012f, new Vector3(.03f, .18f, run), Quaternion.identity, .008f);
                // Panels: a painted field framed in stone, under the string's line.
                foreach (var (za, zb) in new[] { (2.25f, 5.85f), (6.35f, 8.6f), (8.85f, 10.95f) })
                {
                    float y0 = Ffl + .42f;
                    var pts = new List<Vector2> { new Vector2(za, y0), new Vector2(zb, y0) };
                    var tops = new List<float> { zb };
                    foreach (float k in new[] { z2, zl }) if (k > za && k < zb) tops.Add(k);
                    tops.Add(za);
                    foreach (float z in tops) pts.Add(new Vector2(z, Top(z) - .45f));
                    set[panel].Shape(C(face, 0f, 0f) + n * .006f, Vector3.forward, Vector3.up, pts, n);
                    for (int i = 0; i < pts.Count; i++)
                    {
                        var p = pts[i]; var q = pts[(i + 1) % pts.Count];
                        var a = C(face, p.y, p.x) + n * .018f; var b = C(face, q.y, q.x) + n * .018f;
                        var d = b - a; float len = d.magnitude; if (len < .05f) continue; d /= len;
                        set[trim].Bevel((a + b) * .5f, new Vector3(.03f, .06f, len + .06f), Quaternion.LookRotation(d, Vector3.Cross(n, d)), .01f);
                    }
                }
            }
        }

        // ---------------------------------------------------------------- the suites and the gallery

        /// <summary>Upstairs in the château (called at the end of ChateauDecor): the master suite (east) and the guest suite (west)
        /// get a sitting corner, a chest of drawers under a mirror, a bench at the bed's foot, plants and canvases; the gallery
        /// consoles, benches and palms.</summary>
        static void ChateauPolish(GeoSet set, List<(Vector3, Vector3, Quaternion)> boxes)
        {
            var velvet = Mat("RoseVelvet", new Color(.62f, .16f, .22f), .3f);
            var ivory = Mat("IvoryUpholstery", new Color(.9f, .87f, .8f), .25f);
            float y = Upper;
            void Bench(Vector3 foot, float length, Material seat)
            {
                set[seat].Bevel(foot + Vector3.up * .36f, new Vector3(length, .14f, .44f), Quaternion.identity, .05f);
                for (int r = -1; r <= 1; r++) set[gold].Box(foot + new Vector3(r * (length * .25f), .432f, 0f), new Vector3(.018f, .01f, .4f));
                foreach (int end in new[] { -1, 1 })
                {
                    set[ivory].Bevel(foot + new Vector3(end * (length * .5f - .11f), .48f, 0f), new Vector3(.13f, .13f, .38f), Quaternion.identity, .045f);
                    set[gold].Box(foot + new Vector3(end * (length * .5f - .08f), .18f, 0f), new Vector3(.04f, .04f, .32f));
                }
                set[gold].Box(foot + Vector3.up * .16f, new Vector3(length - .18f, .035f, .035f));
                foreach (int a in new[] { -1, 1 }) foreach (int b in new[] { -1, 1 })
                    set[gold].Box(foot + new Vector3(a * (length * .5f - .08f), .15f, b * .16f), new Vector3(.04f, .3f, .04f));
                boxes.Add((foot + Vector3.up * .22f, new Vector3(length, .45f, .44f), Quaternion.identity));
            }
            foreach (int s in new[] { -1, 1 })
            {
                bool master = s > 0;
                var fabric = master ? ivory : velvet; var accent = master ? velvet : ivory;
                // The sitting corner against the room's west wall (no doors in it): a sofa looking east over a low table, two
                // armchairs turned in, a rug, a lamp, a canvas over the sofa. The corridor door's swing (x 12.05..13.45) is clear.
                float wall = master ? 7.5f : -18f;
                Rug(set, C(wall + 1.85f, y + .03f, 8.3f), 3.4f, 3.2f, master ? rugNavy : rugCream, master ? rugCream : rugNavy, gold);
                Sofa(set, boxes, C(wall + .5f, y, 8.3f), Vector3.right, 2.3f, .9f, fabric, accent, gold);
                CoffeeTable(set, boxes, C(wall + 1.75f, y, 8.3f), new Vector2(.7f, 1.2f), trim);
                foreach (float dz in new[] { -.95f, .95f }) Sofa(set, boxes, C(wall + 3f, y, 8.3f + dz), Vector3.left, .9f, .85f, accent, fabric, gold);
                FloorLamp(set, boxes, C(wall + .35f, y, 6.7f));
                Painting(set, C(wall, y + 1.95f, 8.3f), Vector3.right, 1.9f, 1.15f, master ? 3 : 6);
                HousePlant(set, boxes, C(wall + .45f, y, 10.55f), 1.7f);
                // A chest of drawers on the corridor wall, away from the door and the wardrobe's (armoire's) front, a mirror over it.
                float dx = master ? 15.3f : -9.9f;
                var chest = C(dx, y, 10.73f);
                set[blackPaint].Box(chest + Vector3.up * .025f, new Vector3(1.7f, .05f, .4f));
                set[doorWood].Bevel(chest + Vector3.up * .43f, new Vector3(1.8f, .78f, .48f), Quaternion.identity, .015f);
                for (int k = 1; k < 3; k++) set[blackPaint].Box(chest + new Vector3(0f, .04f + k * .26f, -.243f), new Vector3(1.7f, .008f, .01f));
                for (int k = 0; k < 3; k++) foreach (int a in new[] { -1, 1 }) set[gold].Box(chest + new Vector3(a * .45f, .17f + k * .26f, -.25f), new Vector3(.16f, .02f, .02f));
                set[trim].Bevel(chest + Vector3.up * .84f, new Vector3(1.86f, .04f, .52f), Quaternion.identity, .008f);
                boxes.Add((chest + Vector3.up * .43f, new Vector3(1.8f, .86f, .48f), Quaternion.identity));
                Mirror(set, C(dx, y + 1.72f, 11f), Vector3.back, 1.1f, .85f);
                FlowerBowl(set, chest + new Vector3(.5f, .86f, 0f), master ? flowerWhite : flowerPink);
                set[gold].Cylinder(chest + new Vector3(-.55f, .86f, 0f), .05f, .3f, 8);
                set[pendantGlow].Lathe(chest + new Vector3(-.55f, 1.16f, 0f), new[] { new Vector2(.14f, 0f), new Vector2(.1f, .2f) }, 10, false, false);
                // The bench at the bed's foot; a plant in the other corner; a canvas on the wall facing the sitting corner; chandeliers, sconces & south drapes.
                Bench(C(s * 13f, y, 4.75f), 1.5f, accent);
                HousePlant(set, boxes, C(master ? 17.55f : -8f, y, 10.55f), 1.5f);
                Painting(set, C(master ? 18f : -7.5f, y + 1.9f, master ? 6.6f : 5.4f), Vector3.left, 1.3f, 1f, master ? 2 : 4);
                Chandelier(set, C(s * 13f, EaveWall - .26f, 5.2f), .68f, .78f);
                foreach (float sz in new[] { 7.05f, 9.55f }) Sconce(set, C(wall, y + 1.95f, sz), Vector3.right);
                foreach (float sx in new[] { dx - .85f, dx + .85f }) Sconce(set, C(sx, y + 1.72f, 11f), Vector3.back);
                float endZ = master ? 6.6f : 5.4f;
                foreach (float sz in new[] { endZ - .92f, endZ + .92f }) Sconce(set, C(master ? 18f : -7.5f, y + 1.9f, sz), Vector3.left);
                foreach (float bx in new[] { 9.25f, 12.75f, 16.25f })
                {
                    float wx = s * bx;
                    Rod(set, Brass, C(wx - 1.05f, y + 2.95f, .62f), C(wx + 1.05f, y + 2.95f, .62f), .022f, 8);
                    foreach (int d in new[] { -1, 1 })
                        set[fabric].Bevel(C(wx + d * .88f, y + 1.48f, .62f), new Vector3(.32f, 2.92f, .12f), Quaternion.identity, .025f);
                }
            }

            // The gallery over the vestibule: a marble console under a canvas on each side wall, two velvet benches on the runner
            // looking out over the hall, palms in the corners by the front window. The way from the stairs' tops to the corridor
            // arches (z 11.2..13.5) and the gallery's checkpoint (z 17) stay clear.
            foreach (int s in new[] { -1, 1 })
            {
                var wallFacing = s > 0 ? Vector3.left : Vector3.right;
                var console = C(s * 6.79f, y, 17.8f);
                set[marbleFloor].Bevel(console + Vector3.up * .84f, new Vector3(.42f, .06f, 1.6f), Quaternion.identity, .015f);
                foreach (float dz in new[] { -.68f, .68f }) set[gold].Box(console + new Vector3(0f, .405f, dz), new Vector3(.06f, .81f, .06f));
                set[gold].Box(console + new Vector3(0f, .16f, 0f), new Vector3(.05f, .04f, 1.36f));
                boxes.Add((console + Vector3.up * .45f, new Vector3(.42f, .9f, 1.6f), Quaternion.identity));
                Urn(set[trim], console + new Vector3(0f, .87f, -.5f), .5f); Urn(set[trim], console + new Vector3(0f, .87f, .5f), .5f);
                set[gold].Bevel(console + new Vector3(0f, .88f, 0f), new Vector3(.26f, .02f, .42f), Quaternion.identity, .005f);
                set[ivory].Bevel(console + new Vector3(0f, .915f, 0f), new Vector3(.2f, .05f, .28f), Quaternion.identity, .005f);
                set[velvet].Bevel(console + new Vector3(0f, .96f, 0f), new Vector3(.17f, .04f, .24f), Quaternion.Euler(0f, 12f, 0f), .005f);
                Painting(set, C(s * 7f, y + 2.15f, 17.8f), wallFacing, 1.9f, 1.25f, s > 0 ? 7 : 0);
                foreach (float sz in new[] { 16.5f, 19.1f }) Sconce(set, C(s * 7f, y + 2.15f, sz), wallFacing);
                // Flanking gallery paintings in the empty south wall bays + brass picture lights.
                Painting(set, C(s * 7f, y + 2.05f, 15.0f), wallFacing, 1.15f, 1.45f, s > 0 ? 2 : 5);
                Rod(set, Brass, C(s * 7f, y + 2.9f, 15.0f), C(s * 6.82f, y + 2.94f, 15.0f), .012f, 6);
                set[Brass].Bevel(C(s * 6.8f, y + 2.94f, 15.0f), new Vector3(.07f, .045f, .55f), Quaternion.identity, .01f);
                set[pendantGlow].Box(C(s * 6.8f, y + 2.915f, 15.0f), new Vector3(.04f, .01f, .48f));
                // Pedestals with brass sculptural orbs flanking the corners of the gallery balustrade opening.
                var ped = C(s * 6.55f, y, 13.8f);
                set[marbleFloor].Bevel(ped + Vector3.up * .55f, new Vector3(.42f, 1.1f, .42f), Quaternion.identity, .02f);
                set[gold].Lathe(ped + Vector3.up * 1.1f, new[] { new Vector2(.14f, 0f), new Vector2(.08f, .1f), new Vector2(.16f, .24f), new Vector2(.1f, .38f), new Vector2(0f, .4f) }, 12, false, false);
                boxes.Add((ped + Vector3.up * .55f, new Vector3(.44f, 1.1f, .44f), Quaternion.identity));
                Bench(C(s * 2.6f, y, 15.4f), 1.5f, velvet);
                HousePlant(set, boxes, C(s * 6.45f, y, 21.45f), 1.9f);
            }
        }

        // ---------------------------------------------------------------- the garden terrace

        /// <summary>The garden terrace in front of the château (château-local, in its shell set): clipped cones in stone pots on the
        /// wings' piers and either side of the end pavilions' bays (under the lanterns, out of the doors and windows), a table
        /// for four under a parasol in front of each wing, tabletop service sets, and carved stone terrace benches along the balustrade.</summary>
        static void TerraceDressing(GeoSet set, List<(Vector3, Vector3, Quaternion)> boxes)
        {
            void Pot(Vector3 foot) { Topiary(set, foot, .8f, true); boxes.Add((foot + Vector3.up * .8f, new Vector3(.7f, 1.6f, .7f), Quaternion.identity)); }
            var cushion = Mat("LoungerCushion", new Color(.97f, .96f, .93f), .15f);
            foreach (int s in new[] { -1, 1 })
            {
                foreach (float x in new[] { 11f, 14.5f }) Pot(C(s * x, Ffl, -.5f));
                foreach (float x in new[] { 19.35f, 23.65f }) Pot(C(s * x, Ffl, -1.5f));
                var table = C(s * 13.5f, Ffl, -6.6f);
                BistroTable(set, boxes, table);
                // Tabletop service: silver champagne bucket, bottle, two crystal goblets & tabletop brass hurricane lantern.
                set[chrome].Lathe(table + new Vector3(.18f, .76f, .1f), new[] { new Vector2(.07f, 0f), new Vector2(.095f, .19f), new Vector2(.09f, .19f) }, 12, false, true);
                set[bottleGreen].Cylinder(table + new Vector3(.18f, .86f, .1f), .036f, .24f, 8);
                foreach (var gx in new[] { -.22f, -.1f })
                    set[bottleClear].Lathe(table + new Vector3(gx, .76f, -.16f), new[] { new Vector2(.032f, 0f), new Vector2(.008f, .02f), new Vector2(.008f, .07f), new Vector2(.04f, .13f), new Vector2(0f, .13f) }, 8, false, true);
                set[gold].Cylinder(table + new Vector3(-.18f, .76f, .16f), .055f, .03f, 8);
                set[pendantGlow].Cylinder(table + new Vector3(-.18f, .79f, .16f), .04f, .12f, 8);
                for (int k = 0; k < 4; k++)
                {
                    var d = Quaternion.Euler(0f, 45f + k * 90f, 0f) * Vector3.forward;
                    BistroChair(set, boxes, table + d * .72f, -d);
                }
                set[teakOrWood()].Cylinder(table, .035f, 2.5f, 8);
                set[cushion].Lathe(table + Vector3.up * 2.1f, new[] { new Vector2(1.45f, 0f), new Vector2(1.45f, .02f), new Vector2(1.4f, .2f), new Vector2(.05f, .55f), new Vector2(0f, .58f) }, 8, false, true, twist: Mathf.PI / 8f);
                set[teakOrWood()].Cylinder(table + Vector3.up * 2.6f, .05f, .1f, 8);
                // Carved limestone terrace benches tucked neatly along the south balustrade piers facing the château facade.
                foreach (float bx in new[] { 10.6f, 18.0f })
                {
                    var tb = C(s * bx, Ffl, -9.5f);
                    set[trim].Bevel(tb + Vector3.up * .44f, new Vector3(1.85f, .08f, .52f), Quaternion.identity, .02f);
                    foreach (int sx in new[] { -1, 1 }) set[trim].Bevel(tb + new Vector3(sx * .7f, .22f, 0f), new Vector3(.18f, .44f, .44f), Quaternion.identity, .02f);
                    set[cushion].Bevel(tb + Vector3.up * .51f, new Vector3(1.75f, .06f, .46f), Quaternion.identity, .015f);
                    boxes.Add((tb + Vector3.up * .26f, new Vector3(1.85f, .52f, .52f), Quaternion.identity));
                }
            }
        }

        /// <summary>A wrought-iron café chair with a cushion, at foot, its seat facing `facing`.</summary>
        static void BistroChair(GeoSet set, List<(Vector3, Vector3, Quaternion)> boxes, Vector3 foot, Vector3 facing)
        {
            var rot = Quaternion.LookRotation(facing);
            Vector3 P(float x, float y, float z) => foot + rot * new Vector3(x, y, z);
            var cushion = Mat("LoungerCushion", new Color(.97f, .96f, .93f), .15f);
            foreach (int a in new[] { -1, 1 }) foreach (int b in new[] { -1, 1 }) set[iron].Box(P(a * .18f, .22f, b * .18f), new Vector3(.025f, .44f, .025f), rot);
            set[iron].Bevel(P(0f, .45f, 0f), new Vector3(.42f, .025f, .42f), rot, .008f);
            set[cushion].Bevel(P(0f, .485f, .01f), new Vector3(.38f, .045f, .38f), rot, .015f);
            foreach (int a in new[] { -1, 1 }) set[iron].Box(P(a * .18f, .7f, -.2f), new Vector3(.025f, .5f, .025f), rot);
            set[iron].Bevel(P(0f, .86f, -.205f), new Vector3(.4f, .14f, .02f), rot, .006f);
            boxes.Add((foot + Vector3.up * .45f, new Vector3(.46f, .9f, .46f), rot));
        }

        // ---------------------------------------------------------------- the guest house and the pool house

        /// <summary>The guest house (world coordinates, floor at `floor`): the bathroom gets a vanity (the medkit sits on it), a tub
        /// and a plant, with the line from its door to the west (escape) window clear; the bedroom a rug, a nightstand and lamp on
        /// the window side (the wardrobe's front stays clear), a canvas and a sconce; the living room a console between its two
        /// doorways under a canvas, a reading chair, a lamp, a table for two in the corner and a plant.</summary>
        static void GuestHouseExtras(GeoSet set, List<(Vector3, Vector3, Quaternion)> boxes, float floor)
        {
            var sage = Fabric("SageLinen", new Color(.5f, .58f, .46f));
            var ivory = Mat("IvoryUpholstery", new Color(.9f, .87f, .8f), .25f);
            Vanity(set, new Vector3(-40f, floor, 65.925f), Vector3.back, 1.8f, .55f);
            boxes.Add((new Vector3(-40f, floor + .45f, 65.65f), new Vector3(1.8f, .9f, .55f), Quaternion.identity));
            Bathtub(set, boxes, new Vector3(-41.55f, floor, 61.05f), Vector3.right, 1.7f, .8f);
            HousePlant(set, boxes, new Vector3(-42.15f, floor, 65.45f), 1.3f);

            Rug(set, new Vector3(-40f, floor + .013f, 68.7f), 2.9f, 2.7f, rugCream, sage, gold);
            var stand = new Vector3(-41.33f, floor, 70.05f);
            set[Walnut].Bevel(stand + Vector3.up * .27f, new Vector3(.5f, .54f, .42f), Quaternion.identity, .015f);
            set[Brass].Cylinder(stand + Vector3.up * .54f, .05f, .22f, 8);
            set[pendantGlow].Lathe(stand + Vector3.up * .76f, new[] { new Vector2(.11f, 0f), new Vector2(.15f, .17f) }, 10, false, false);
            boxes.Add((stand + Vector3.up * .27f, new Vector3(.5f, .54f, .42f), Quaternion.identity));
            Painting(set, new Vector3(-40f, floor + 2.05f, 71.6f), Vector3.back, 1.3f, .8f, 5);
            Sconce(set, new Vector3(-38.55f, floor + 1.5f, 71.6f), Vector3.back);
            // Guest house bath upgrades: vanity sconces, sage bath runner, towel rail & warm lantern pendant.
            foreach (float sx in new[] { -41.06f, -38.94f }) Sconce(set, new Vector3(sx, floor + 1.6f, 65.9f), Vector3.back);
            Rug(set, new Vector3(-40.15f, floor + .013f, 62.9f), 2.1f, 1.05f, ivory, sage, gold);
            Rod(set, Brass, new Vector3(-42.58f, floor + 1.28f, 64.18f), new Vector3(-42.58f, floor + 1.28f, 64.78f), .016f, 8);
            set[sage].Bevel(new Vector3(-42.56f, floor + 1.04f, 64.48f), new Vector3(.04f, .46f, .40f), Quaternion.identity, .012f);
            Chandelier(set, new Vector3(-40.1f, floor + 3.6f, 63.2f), .38f, .5f);

            // (Phone draws: each material a house's set adds is one more draw wherever the house is in view, so the extras reuse the
            // set's own: walnut, brass, the window frames' bronze, marble, the rugs' and the sofa's fabrics; new to it are only the
            // canvas, the mirror, the tub's water, the lamps' glow and the plants.)
            var console = new Vector3(-36.7f, floor, 66.1f);
            set[frame].Box(console + Vector3.up * .05f, new Vector3(.36f, .1f, 1.9f));
            set[Walnut].Bevel(console + Vector3.up * .45f, new Vector3(.45f, .7f, 2f), Quaternion.identity, .012f);
            for (int k = 1; k < 4; k++) set[frame].Box(console + new Vector3(.228f, .45f, -1f + k * .5f), new Vector3(.01f, .6f, .008f));
            set[marbleFloor].Bevel(console + Vector3.up * .815f, new Vector3(.47f, .03f, 2.04f), Quaternion.identity, .005f);
            set[rugNavy].Bevel(console + new Vector3(0f, .85f, .5f), new Vector3(.24f, .04f, .32f), Quaternion.Euler(0f, 6f, 0f), .005f);
            set[rugBurgundy].Bevel(console + new Vector3(0f, .89f, .5f), new Vector3(.21f, .04f, .28f), Quaternion.Euler(0f, -4f, 0f), .005f);
            set[Brass].Lathe(console + new Vector3(0f, .83f, -.6f), new[] { new Vector2(.08f, 0f), new Vector2(.1f, .2f), new Vector2(.03f, .34f), new Vector2(.03f, .42f) }, 12, false, false);
            set[pendantGlow].Lathe(console + new Vector3(0f, 1.25f, -.6f), new[] { new Vector2(.17f, 0f), new Vector2(.12f, .22f) }, 12, false, false);
            boxes.Add((console + Vector3.up * .41f, new Vector3(.45f, .82f, 2f), Quaternion.identity));
            Painting(set, new Vector3(-36.925f, floor + 1.95f, 66.1f), Vector3.right, 1.5f, 1f, 1);
            foreach (float sz in new[] { 65.05f, 67.15f }) Sconce(set, new Vector3(-36.925f, floor + 1.95f, sz), Vector3.right);
            Painting(set, new Vector3(-32.25f, floor + 2.22f, 71.6f), Vector3.back, 1.1f, .82f, 3);
            Chandelier(set, new Vector3(-34.4f, floor + 3.65f, 67.6f), .58f, .68f);
            Sofa(set, boxes, new Vector3(-32.25f, floor, 68f), Vector3.left, .9f, .85f, sage, ivory, Walnut);
            FloorLamp(set, boxes, new Vector3(-32.25f, floor, 69.95f));
            HousePlant(set, boxes, new Vector3(-31.9f, floor, 71.15f), 1.6f);
            // A walnut table for two in the south-east corner, sage seats, plus ceramic centerpiece pitcher.
            var table = new Vector3(-32.45f, floor, 61.3f);
            set[Walnut].Bevel(table + Vector3.up * .74f, new Vector3(.8f, .04f, .8f), Quaternion.identity, .01f);
            set[ivory].Lathe(table + Vector3.up * .76f, new[] { new Vector2(.06f, 0f), new Vector2(.08f, .1f), new Vector2(.04f, .2f), new Vector2(.055f, .24f) }, 10, true, true);
            foreach (int a in new[] { -1, 1 }) foreach (int b in new[] { -1, 1 }) set[Walnut].Box(table + new Vector3(a * .34f, .36f, b * .34f), new Vector3(.05f, .72f, .05f));
            boxes.Add((table + Vector3.up * .38f, new Vector3(.8f, .76f, .8f), Quaternion.identity));
            WoodChair(set, boxes, new Vector3(-33.2f, floor, 61.3f), Vector3.right, sage);
            WoodChair(set, boxes, new Vector3(-32.45f, floor, 62.05f), Vector3.back, sage);
        }

        /// <summary>A walnut dining chair with an upholstered seat, at foot, facing `facing` (walnut and one fabric only).</summary>
        static void WoodChair(GeoSet set, List<(Vector3, Vector3, Quaternion)> boxes, Vector3 foot, Vector3 facing, Material seat)
        {
            var rot = Quaternion.LookRotation(facing);
            Vector3 P(float x, float y, float z) => foot + rot * new Vector3(x, y, z);
            foreach (int a in new[] { -1, 1 }) foreach (int b in new[] { -1, 1 }) set[Walnut].Box(P(a * .18f, .22f, b * .18f), new Vector3(.04f, .44f, .04f), rot);
            set[seat].Bevel(P(0f, .47f, .01f), new Vector3(.44f, .07f, .44f), rot, .02f);
            foreach (int a in new[] { -1, 1 }) set[Walnut].Box(P(a * .18f, .7f, -.2f), new Vector3(.04f, .5f, .04f), rot);
            set[Walnut].Bevel(P(0f, .86f, -.2f), new Vector3(.42f, .16f, .03f), rot, .008f);
            boxes.Add((foot + Vector3.up * .45f, new Vector3(.46f, .9f, .46f), rot));
        }

        /// <summary>The pool house (world coordinates): in the lounge a bar cabinet with bottles under the north window, a canvas on
        /// the partition and a plant; in the changing room a towel cabinet on the south wall (the medkit sits on it) and a slatted
        /// bench on the partition. Its doors, the partition's doorway, the west (escape) windows and the marker stay clear. Like
        /// the guest house's extras, mostly the set's own materials (walnut, travertine, bronze, the sofa's stripe and ivory).</summary>
        static void PoolHouseExtras(GeoSet set, List<(Vector3, Vector3, Quaternion)> boxes, float z0, float z1, float floor)
        {
            float px0 = ProjectHollywood.Gameplay.FreakwoodHillsLayout.PoolHouse.minX;
            var stone = Mat("Travertine counter", new Color(.86f, .8f, .7f), .45f);
            var stripe = Fabric("PoolStripe", new Color(.2f, .52f, .62f));
            var ivory = Mat("IvoryUpholstery", new Color(.9f, .87f, .8f), .25f);
            var bar = new Vector3(-37.1f, floor, z1 - .4f - .225f);
            set[frame].Box(bar + Vector3.up * .05f, new Vector3(1.5f, .1f, .36f));
            set[Walnut].Bevel(bar + Vector3.up * .45f, new Vector3(1.6f, .7f, .45f), Quaternion.identity, .012f);
            set[frame].Box(bar + new Vector3(0f, .45f, -.228f), new Vector3(.008f, .6f, .01f));
            set[stone].Bevel(bar + Vector3.up * .815f, new Vector3(1.64f, .03f, .47f), Quaternion.identity, .005f);
            for (int i = 0; i < 5; i++)
            {
                float h = .26f + (i * 3 % 4) * .03f;
                set[i % 2 == 0 ? bottleAmber : bottleGreen].Lathe(bar + new Vector3(-.65f + i * .13f, .83f, .05f), new[] { new Vector2(.04f, 0f), new Vector2(.045f, h * .6f), new Vector2(.02f, h * .78f), new Vector2(.02f, h), new Vector2(0f, h) }, 8, false, false);
            }
            set[Brass].Lathe(bar + new Vector3(.45f, .83f, 0f), new[] { new Vector2(.05f, 0f), new Vector2(.18f, .07f), new Vector2(.19f, .08f), new Vector2(0f, .02f) }, 16, false, false);
            set[Brass].Lathe(bar + new Vector3(.18f, .83f, -.04f), new[] { new Vector2(.06f, 0f), new Vector2(.065f, .17f), new Vector2(.04f, .21f) }, 10, true, true);
            boxes.Add((bar + Vector3.up * .41f, new Vector3(1.6f, .82f, .45f), Quaternion.identity));
            Painting(set, new Vector3(-37.6f, floor + 1.75f, -3.425f), Vector3.forward, 1.5f, .95f, 4);
            // Coastal gallery canvases & sconces on the north lounge wall panels, plus warm ceiling chandelier.
            foreach (var (ax, seed) in new[] { (px0 + 1.50f, 7), (px0 + 3.40f, 5) })
                Painting(set, new Vector3(ax, floor + 2.1f, z1 - .42f), Vector3.back, 1.25f, 1.05f, seed);
            foreach (float sx in new[] { px0 + .65f, px0 + 2.45f, -38.30f, -35.85f })
                Sconce(set, new Vector3(sx, floor + 1.95f, z1 - .42f), Vector3.back);
            Chandelier(set, new Vector3(px0 + 3.1f, 4.05f, -1.0f), .52f, .62f);
            HousePlant(set, boxes, new Vector3(-34.85f, floor, .15f), 1.6f);

            var towels = new Vector3(-38.5f, floor, z0 + .4f + .225f);
            set[frame].Box(towels + Vector3.up * .04f, new Vector3(1.3f, .08f, .36f));
            set[Walnut].Bevel(towels + Vector3.up * .45f, new Vector3(1.4f, .74f, .45f), Quaternion.identity, .012f);
            set[frame].Box(towels + new Vector3(0f, .45f, .228f), new Vector3(.008f, .6f, .01f));
            set[stone].Bevel(towels + Vector3.up * .835f, new Vector3(1.44f, .03f, .47f), Quaternion.identity, .005f);
            for (int k = 0; k < 3; k++) set[k == 1 ? stripe : ivory].Bevel(towels + new Vector3(-.47f, .88f + k * .065f, 0f), new Vector3(.34f, .06f, .3f), Quaternion.Euler(0f, k * 4f - 4f, 0f), .025f);
            set[stripe].Bevel(towels + new Vector3(.47f, .88f, 0f), new Vector3(.34f, .06f, .3f), Quaternion.Euler(0f, 6f, 0f), .025f);
            boxes.Add((towels + Vector3.up * .43f, new Vector3(1.4f, .86f, .45f), Quaternion.identity));
            var bench = new Vector3(-37.5f, floor, -3.575f - .22f);
            for (int k = -1; k <= 1; k++) set[Walnut].Bevel(bench + new Vector3(0f, .44f, k * .135f), new Vector3(1.6f, .04f, .11f), Quaternion.identity, .008f);
            foreach (int a in new[] { -1, 1 }) set[Walnut].Bevel(bench + new Vector3(a * .7f, .21f, 0f), new Vector3(.06f, .42f, .38f), Quaternion.identity, .008f);
            boxes.Add((bench + Vector3.up * .23f, new Vector3(1.6f, .46f, .42f), Quaternion.identity));
            // Pool house changing room: striped coastal runner rug, partition art, sconces & flush ceiling lantern.
            Rug(set, new Vector3(px0 + 3.05f, floor + .013f, z0 + 2.35f), 2.1f, 2.3f, ivory, stripe, gold);
            Painting(set, new Vector3(-37.5f, floor + 1.95f, -3.59f), Vector3.back, 1.45f, .95f, 2);
            foreach (float sx in new[] { -38.55f, -36.45f }) Sconce(set, new Vector3(sx, floor + 1.95f, -3.59f), Vector3.back);
            set[pendantGlow].Lathe(new Vector3(px0 + 3.05f, 3.92f, z0 + 2.35f), new[] { new Vector2(.22f, 0f), new Vector2(.2f, .16f), new Vector2(0f, .18f) }, 14, true, true);
        }

        // ---------------------------------------------------------------- mirrors

        /// <summary>A mirror's glass: a quad mapped once over the drawn room reflection (MirrorRoom), facing `facing`.</summary>
        static void MirrorGlassFace(GeoSet set, Vector3 centre, Vector3 facing, float w, float h)
        {
            var right = Vector3.Cross(facing, Vector3.up).normalized;
            var rx = right * w * .5f; var ry = Vector3.up * h * .5f;
            set[mirrorGlass].QuadUV(centre - rx - ry, centre + rx - ry, centre + rx + ry, centre - rx + ry,
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f), facing);
        }

        /// <summary>What a mirror shows indoors, soft: the room behind you (a warm wall, the dado and the darker furniture band
        /// under it), a window across the room with its bars, faint sheen streaks. A chrome mirror showed the reflection probe's
        /// sky instead, a blue screen on every wall.</summary>
        static Color[] MirrorRoom()
        {
            const int w = 256, h = 512;
            var px = new Color[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float u = (x + .5f) / w, v = (y + .5f) / h;
                    var c = Color.Lerp(new Color(.5f, .47f, .42f), new Color(.63f, .59f, .53f), Mathf.SmoothStep(.3f, 1f, v));
                    if (v < .34f) c = Color.Lerp(new Color(.29f, .24f, .2f), new Color(.43f, .4f, .36f), v / .34f);
                    c = Color.Lerp(c, new Color(.75f, .72f, .66f), Mathf.Clamp01(1f - Mathf.Abs(v - .345f) / .008f));
                    float window = SoftBox(u, v, .58f, .86f, .42f, .88f);
                    bool bars = Mathf.Abs(u - .72f) < .006f || Mathf.Abs(v - .65f) < .005f;
                    c = Color.Lerp(c, bars ? new Color(.26f, .23f, .2f) : new Color(.86f, .88f, .87f), window * .85f);
                    float d = u + v * .45f;
                    c += Color.white * (.05f * Mathf.Exp(-Mathf.Pow((d - .5f) / .05f, 2f)) + .03f * Mathf.Exp(-Mathf.Pow((d - .68f) / .025f, 2f)));
                    c *= new Color(.95f, .97f, 1f);
                    c.a = 1f;
                    px[y * w + x] = c;
                }
            return px;
        }

        // ---------------------------------------------------------------- birds

        /// <summary>Flocks wheeling over the map in daylight: one mesh of every bird (9 triangles each) that the Daytime birds shader
        /// flies round its orbit off the shared clock, so they cost one draw call and no script. Gulls soar over the château and
        /// Bel Air, crows flap over the boulevard, a pair of hawks circles high over the hills, pigeons over the maze and tent.</summary>
        static void BirdFlocks()
        {
            // Low enough to be seen from the player's camera (it looks about level, so up to some 30 degrees): a bird 30 m up shows
            // from 50 m away. Seen from below against a bright sky every bird is a silhouette, so even the gulls are a dark grey
            // (a light grey gull vanished into the clouds and the haze in the review shots).
            var flocks = new (Vector3 centre, float radius, float omega, int count, float scale, Color shade, float flap, float beat)[]
            {
                (new Vector3(-10f, 30f, 34f), 22f, .3f, 5, 1.4f, new Color(.16f, .16f, .17f), .25f, 9f),
                (new Vector3(34f, 24f, 6f), 26f, -.34f, 4, 1f, new Color(.05f, .05f, .06f), .85f, 18f),
                (new Vector3(70f, 60f, 150f), 40f, .17f, 2, 1.8f, new Color(.12f, .09f, .07f), .1f, 7f),
                (new Vector3(-14f, 18f, -36f), 13f, .55f, 7, .7f, new Color(.2f, .2f, .22f), .9f, 24f),
                (new Vector3(-78f, 30f, 4f), 28f, -.26f, 4, 1.4f, new Color(.16f, .16f, .17f), .25f, 9f),
            };
            // One bird, flat, in its own frame (x across the wings, z nose to tail), as triangles: the body, the tail, the inner
            // wings and the swept-back tips (the shader lifts the outer wing most as it flaps).
            var right = new[]
            {
                new Vector2(.04f, .1f), new Vector2(.32f, .06f), new Vector2(.32f, -.1f),
                new Vector2(.04f, .1f), new Vector2(.32f, -.1f), new Vector2(.04f, -.1f),
                new Vector2(.32f, .06f), new Vector2(.66f, -.16f), new Vector2(.32f, -.1f),
            };
            var middle = new[]
            {
                new Vector2(0f, .32f), new Vector2(.06f, .02f), new Vector2(0f, -.3f),
                new Vector2(0f, .32f), new Vector2(0f, -.3f), new Vector2(-.06f, .02f),
                new Vector2(0f, -.22f), new Vector2(.1f, -.42f), new Vector2(-.1f, -.42f),
            };
            var shape = new List<Vector2>(middle);
            foreach (int side in new[] { 1, -1 }) foreach (var p in right) shape.Add(new Vector2(p.x * side, p.y));

            var verts = new List<Vector3>(); var colors = new List<Color>(); var tris = new List<int>();
            var flapUv = new List<Vector2>(); var orbitUv = new List<Vector2>(); var centreUv = new List<Vector2>(); var heightUv = new List<Vector2>();
            var random = new System.Random(4711);
            float R(float a, float b) => a + (float)random.NextDouble() * (b - a);
            Vector3 min = Vector3.one * float.MaxValue, max = Vector3.one * float.MinValue;
            int birds = 0;
            foreach (var f in flocks)
            {
                float lead = R(0f, Mathf.PI * 2f);
                for (int i = 0; i < f.count; i++)
                {
                    // A loose group: spread over a third of the circle, each on its own slightly different ring and height.
                    float phase = lead + i * (2.1f / f.count) + R(-.12f, .12f);
                    float radius = f.radius * R(.85f, 1.15f), height = f.centre.y + R(-3f, 3f), omega = f.omega * R(.93f, 1.07f);
                    var centre = new Vector2(f.centre.x + R(-2f, 2f), f.centre.z + R(-2f, 2f));
                    float scale = f.scale * R(.9f, 1.1f), tone = R(.9f, 1.1f);
                    var shade = new Color(f.shade.r * tone, f.shade.g * tone, f.shade.b * tone, 1f);
                    foreach (var p in shape)
                    {
                        tris.Add(verts.Count);
                        verts.Add(new Vector3(p.x * scale, 0f, p.y * scale));
                        colors.Add(shade);
                        flapUv.Add(new Vector2(f.flap, f.beat * R(.9f, 1.1f)));
                        orbitUv.Add(new Vector2(phase, radius));
                        centreUv.Add(centre);
                        heightUv.Add(new Vector2(height, omega));
                    }
                    float reach = radius * 1.12f + 2f;
                    min = Vector3.Min(min, new Vector3(centre.x - reach, height - 4f, centre.y - reach));
                    max = Vector3.Max(max, new Vector3(centre.x + reach, height + 4f, centre.y + reach));
                    birds++;
                }
            }
            var mesh = new Mesh();
            mesh.SetVertices(verts); mesh.SetColors(colors);
            mesh.SetUVs(0, flapUv); mesh.SetUVs(1, orbitUv); mesh.SetUVs(2, centreUv); mesh.SetUVs(3, heightUv);
            mesh.SetTriangles(tris, 0);
            // The vertices sit round the origin; the birds fly anywhere on their orbits, so the bounds are the orbits'.
            mesh.bounds = new Bounds((min + max) * .5f, max - min);
            var go = new GameObject("Daytime birds"); go.transform.SetParent(day, false);
            go.AddComponent<MeshFilter>().sharedMesh = Queue(mesh, "Daytime birds");
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = ShaderMaterial("DaytimeBirds", "ProjectHollywood/Daytime birds");
            r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; r.allowOcclusionWhenDynamic = false;
            r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            log.Add($"daytime birds: {birds} in {flocks.Length} flocks, {tris.Count / 3} triangles, one draw");
        }
    }
}
#endif
