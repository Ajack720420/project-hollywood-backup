#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using ProjectHollywood.Editor.Expansion;
using ProjectHollywood.Gameplay;
using UnityEditor;
using UnityEngine;
using L = ProjectHollywood.Gameplay.WhitePartyLayout;

namespace ProjectHollywood.Editor.WhiteParty
{
    // Diddy's townhouse: a double-width Beaux-Arts limestone house on the north side of 360th St (x 22..48, z 13..31), the
    // White Party in full swing. Ground floor (0.9): the marble gallery with the grand stair, the NDA desk at the door,
    // the salon with the DJ and the light-up dance floor, the study (the signing table), the dining room and the catering
    // kitchen with the service stair. Upstairs (5.3): the VIP lounge with the balcony over the street, the studio, the
    // master suite and the champagne room. On the roof (9.7): the terrace with the steaming hot tub. Three ways up (the
    // grand stair, the service stair, the fire escape outside), so a chase can loop through the whole house.
    public static partial class WhitePartyBuilder
    {
        static float G => L.TownhouseGround;
        static float U => L.TownhouseUpper;
        static float R => L.TownhouseRoof;
        const float THx0 = 22f, THx1 = 48f, THz0 = 13f, THz1 = 31f, THw = .4f;
        static Material whiteLeather, whiteCloth, goldTrim, iceMat, velvet;

        static void Townhouse()
        {
            whiteLeather = Mat("WhiteLeather", new Color(.95f, .94f, .92f), .55f);
            whiteCloth = Mat("WhiteCloth", new Color(.97f, .97f, .96f), .2f);
            goldTrim = gold;
            iceMat = Mat("IceSculpture", new Color(.72f, .88f, 1f, .55f), .96f, 0, null, null, new Color(.15f, .3f, .5f));
            velvet = Mat("RedVelvet", new Color(.45f, .03f, .06f), .3f);
            var root = townhouseRoot;
            var col = Group(root, "Collision");
            float ix0 = THx0 + THw, ix1 = THx1 - THw, iz0 = THz0 + THw, iz1 = THz1 - THw;

            // ---------------- shell
            var stone = new Mb(2.4f); var rust = new Mb(1.6f);
            var front = new List<Rect>
            {
                new Rect(33.8f - THx0, G, 2.4f, 3.0f),                                    // the double front door
                new Rect(23.6f - THx0, G + .7f, 2f, 2.8f), new Rect(27.6f - THx0, G + .7f, 2f, 2.8f),
                new Rect(40.4f - THx0, G + .7f, 2f, 2.8f), new Rect(44.4f - THx0, G + .7f, 2f, 2.8f),
                new Rect(31.6f - THx0, U, 1.8f, 3f), new Rect(36.6f - THx0, U, 1.8f, 3f),   // French doors to the balcony
                new Rect(23.6f - THx0, U + .7f, 2f, 2.6f), new Rect(27.6f - THx0, U + .7f, 2f, 2.6f),
                new Rect(40.4f - THx0, U + .7f, 2f, 2.6f), new Rect(44.4f - THx0, U + .7f, 2f, 2.6f),
            };
            // The back (north) face runs west from x 48: u = 48 - x.
            var back = new List<Rect>
            {
                new Rect(THx1 - 36.2f, G, 2.4f, 2.9f),                                     // garden doors x 33.8..36.2
                new Rect(THx1 - 25.7f, G, 1.2f, 2.4f),                                     // salon garden door x 24.5..25.7
                new Rect(THx1 - 41.7f, G, 1.2f, 2.4f),                                     // kitchen door x 40.5..41.7
                new Rect(THx1 - 29.5f, G + .8f, 2.5f, 2.4f), new Rect(THx1 - 38.8f, G + .8f, 2f, 2.4f),
                new Rect(THx1 - 30f, U + .8f, 2.2f, 2.4f), new Rect(THx1 - 26f, U + .8f, 2.2f, 2.4f), new Rect(THx1 - 37f, U + .8f, 2.2f, 2.4f), new Rect(THx1 - 42f, U + .8f, 2f, 2.4f),
            };
            WallBoxes(rust, col, new Vector3(THx0, 0, THz0), Vector3.right, THx1 - THx0, THw, 0, U - .3f, front.Where(r => r.y < U - .5f).ToList(), true);
            WallBoxes(stone, col, new Vector3(THx0, 0, THz0), Vector3.right, THx1 - THx0, THw, U - .3f, R + 1.2f, front.Where(r => r.y >= U - .5f).ToList(), true);
            WallBoxes(stone, col, new Vector3(THx1, 0, THz1), Vector3.left, THx1 - THx0, THw, 0, R + 1.2f, back, true);
            // West: party wall. East: on the side passage, windows, the fire escape opening upstairs and the roof gap.
            Box(stone, col, new Vector3(THx0 + THw * .5f, (R + 1.2f) * .5f, (THz0 + THz1) * .5f), new Vector3(THw, R + 1.2f, THz1 - THz0), true);
            EastFace(stone, col);
            Merged(root, "Rusticated ground storey", FlintPbr("LimestoneRusticated", "Marble012", new Color(.78f, .75f, .68f), .35f, .9f), rust);
            Merged(root, "Limestone facade", limestone, stone);
            FacadeDetail(root);
            TownhouseDressing(root, front.Where(r => r.y < U - .5f).ToList());
            Linings(root, front, back);

            // ---------------- floors, ceilings, roof
            Solid(col, "Townhouse base", new Vector3((THx0 + THx1) * .5f, G * .5f - .1f, (THz0 + THz1) * .5f), new Vector3(THx1 - THx0 - .1f, G - .2f, THz1 - THz0 - .1f));
            var groundFloor = new Mb(2f); groundFloor.Span(new Vector3(ix0, G - .2f, iz0), new Vector3(ix1, G, iz1));
            Merged(root, "Marble floor", marble, groundFloor);
            Solid(col, "Ground floor", new Vector3((ix0 + ix1) * .5f, G - .1f, (iz0 + iz1) * .5f), new Vector3(ix1 - ix0, .2f, iz1 - iz0));
            var grandHole = new Rect(36.45f, 15.8f, 2.4f, 7.2f);
            var serviceHole = new Rect(44.4f, 25.6f, 3.2f, 5f);
            var upper = new Mb(2f); var upperCeil = new Mb(2f);
            foreach (var r in Rects(new Rect(ix0, iz0, ix1 - ix0, iz1 - iz0), new List<Rect> { grandHole, serviceHole }))
            {
                upper.Span(new Vector3(r.x, U - .3f, r.y), new Vector3(r.xMax, U, r.yMax));
                Solid(col, "Upper floor", new Vector3(r.center.x, U - .15f, r.center.y), new Vector3(r.width, .3f, r.height));
            }
            Merged(root, "Upper floor", oak, upper);
            var roof = new Mb(3f);
            foreach (var r in Rects(new Rect(THx0, THz0, THx1 - THx0, THz1 - THz0), new List<Rect> { serviceHole }))
            {
                roof.Span(new Vector3(r.x, R - .3f, r.y), new Vector3(r.xMax, R, r.yMax));
                Solid(col, "Roof", new Vector3(r.center.x, R - .15f, r.center.y), new Vector3(r.width, .3f, r.height));
            }
            Merged(root, "Roof terrace", Pbr("TerracePavers", "PavingStones122", new Color(.7f, .68f, .65f), .3f), roof);
            // Ceilings (render only, under each floor) with gilded cornice bands.
            var ceil = new Mb(2f);
            foreach (var r in Rects(new Rect(ix0, iz0, ix1 - ix0, iz1 - iz0), new List<Rect> { grandHole, serviceHole })) ceil.Span(new Vector3(r.x, U - .32f, r.y), new Vector3(r.xMax, U - .3f, r.yMax));
            foreach (var r in Rects(new Rect(ix0, iz0, ix1 - ix0, iz1 - iz0), new List<Rect> { serviceHole })) ceil.Span(new Vector3(r.x, R - .32f, r.y), new Vector3(r.xMax, R - .3f, r.yMax));
            Merged(root, "Ceilings", Mat("CeilingWhite", new Color(.96f, .95f, .92f), .25f), ceil);

            // ---------------- interior walls
            var walls = new Mb(2f); var wpaint = Mat("TownhouseWalls", new Color(.95f, .94f, .9f), .3f);
            void P(float x0, float z0, float x1, float z1, float y0, float y1, params (float a, float b)[] gaps)
            {
                bool alongX = Mathf.Abs(x1 - x0) > Mathf.Abs(z1 - z0);
                float len = alongX ? x1 - x0 : z1 - z0;
                var holes = gaps.Select(g => new Rect(g.a - (alongX ? x0 : z0), y0, g.b - g.a, 2.6f)).ToList();
                if (alongX) WallBoxes(walls, col, new Vector3(x0, 0, z0 - .06f), Vector3.right, len, .12f, y0, y1, holes, true);
                else
                {
                    // A wall along z: built with a turned frame (u runs north).
                    var cuts = new SortedSet<float> { 0, len }; foreach (var h in holes) { cuts.Add(h.x); cuts.Add(h.xMax); }
                    var list = cuts.ToList();
                    for (int i = 0; i + 1 < list.Count; i++)
                    {
                        float u0 = list[i], u1 = list[i + 1], um = (u0 + u1) * .5f;
                        bool hole = holes.Any(h => um > h.x && um < h.xMax);
                        float a = hole ? y0 + 2.6f : y0;
                        if (y1 - a < .01f) continue;
                        var c = new Vector3(x0, (a + y1) * .5f, z0 + um); var s = new Vector3(.12f, y1 - a, u1 - u0);
                        walls.Box(c, s); Solid(col, "Partition", c, s);
                    }
                }
            }
            float gy = G, gt = U - .3f, uy = U, ut = R - .3f;
            // Ground floor: salon | gallery (x 31), gallery | east wing (x 39), study | dining (z 20.5), dining | kitchen (z 24.4).
            P(31f, iz0, 31f, iz1, gy, gt, (16f, 19.5f), (26f, 27.4f));
            P(39f, iz0, 39f, iz1, gy, gt, (13.8f, 15.2f), (21.4f, 23.2f), (27.4f, 28.8f));
            P(39f, 20.5f, ix1, 20.5f, gy, gt, (43f, 44.4f));
            P(39f, 24.4f, 44.4f, 24.4f, gy, gt, (41f, 42.4f));
            // The service stairwell (x 44.4..47.6, z 24.4..30.6): its west wall, entered at the south end on every floor.
            P(44.4f, 24.4f, 44.4f, iz1, gy, gt, (24.5f, 25.6f));
            P(44.4f, 24.4f, 44.4f, iz1, gt, uy);
            P(44.4f, 24.4f, 44.4f, iz1, uy, ut, (24.5f, 25.6f));
            P(44.4f, 24.4f, 44.4f, iz1, ut, R);
            P(44.4f, 24.4f, 44.4f, iz1, R, R + 2.7f, (24.5f, 25.6f));
            P(44.4f, 24.4f, ix1, 24.4f, gy, gt);
            // Between the service stair's two flights on each floor, a thin wall.
            walls.Span(new Vector3(45.94f, G, 25.55f), new Vector3(46.06f, R, 28.65f));
            // Upstairs: lounge | suite (z 22), suite | champagne room (x 31), studio (x 39 from the front to 24.5, z 24.5).
            P(ix0, 22f, 31f, 22f, uy, ut, (28.8f, 30.2f));
            P(31f, 22f, 31f, iz1, uy, ut, (26f, 27.4f));
            P(39f, iz0, 39f, 24.5f, uy, ut, (23f, 24.4f));
            P(39f, 24.5f, 44.4f, 24.5f, uy, ut);
            P(44.4f, 24.4f, ix1, 24.4f, uy, ut, (44.5f, 47.5f));
            Merged(root, "Interior walls", wpaint, walls);
            // The bulkhead over the service stair on the roof.
            var bulk = new Mb(2f);
            bulk.Span(new Vector3(44.4f, R, 30.4f), new Vector3(47.6f, R + 2.7f, 30.6f));
            bulk.Span(new Vector3(47.4f, R, 24.4f), new Vector3(47.6f, R + 2.7f, 30.6f));
            bulk.Span(new Vector3(44.4f, R, 24.3f), new Vector3(47.6f, R + 2.7f, 24.45f));
            bulk.Span(new Vector3(44.2f, R + 2.7f, 24.2f), new Vector3(47.8f, R + 2.9f, 30.8f));
            Merged(root, "Stair bulkhead", limestone, bulk);
            Solid(col, "Bulkhead", new Vector3(46f, R + 1.35f, 30.5f), new Vector3(3.2f, 2.7f, .2f));
            Solid(col, "Bulkhead", new Vector3(47.5f, R + 1.35f, 27.5f), new Vector3(.2f, 2.7f, 6.2f));
            Solid(col, "Bulkhead", new Vector3(46f, R + 1.35f, 24.37f), new Vector3(3.2f, 2.7f, .15f));
            Solid(col, "Bulkhead roof", new Vector3(46f, R + 2.8f, 27.5f), new Vector3(3.6f, .2f, 6.6f));
            Block(snowRoot, "Bulkhead snow", new Vector3(46f, R + 2.96f, 27.5f), new Vector3(3.6f, .12f, 6.6f), snow, false, 2f, 0, false);

            // ---------------- stairs
            var stairs = new Mb(1f);
            // The grand stair: white marble, gilt railings, up the gallery's east side to the landing at z 23.
            Flight(stairs, col, new Vector3(37.65f, G, 15.8f), Vector3.forward, 2.4f, U - G, 25, .3f);
            var gilt = new Mb(1f);
            Railing(gilt, new Vector3(36.45f, G, 15.8f), new Vector3(36.45f, U, 23f), 1f, .9f, .04f, true);
            Railing(gilt, new Vector3(36.45f, U, 15.8f), new Vector3(36.45f, U, 23f), 1f, .9f, .04f, true);
            Railing(gilt, new Vector3(36.45f, U, 15.8f), new Vector3(38.85f, U, 15.8f), 1f, .9f, .04f, true);
            Solid(col, "Gallery rail", new Vector3(36.45f, U + .55f, 19.4f), new Vector3(.08f, 1.1f, 7.2f));
            Solid(col, "Gallery rail", new Vector3(37.65f, U + .55f, 15.8f), new Vector3(2.4f, 1.1f, .08f));
            var sr = new Vector3(36.45f, G, 15.8f); var st = new Vector3(36.45f, U, 23f);
            Solid(col, "Grand stair rail", (sr + st) * .5f + Vector3.up * .55f, new Vector3(.08f, 1.1f, (st - sr).magnitude), Quaternion.LookRotation((st - sr).normalized));
            // The service stair: two switchbacks.
            float y = G;
            for (int floor = 0; floor < 2; floor++)
            {
                float top = floor == 0 ? U : R, mid = (y + top) * .5f;
                var turn = Flight(stairs, col, new Vector3(46.85f, y, 25.6f), Vector3.forward, 1.3f, mid - y, 12);
                stairs.Span(new Vector3(44.5f, mid - .2f, turn.z), new Vector3(47.5f, mid, 30.5f));
                Solid(col, "Service landing", new Vector3(46f, mid - .1f, (turn.z + 30.5f) * .5f), new Vector3(3f, .2f, 30.5f - turn.z));
                Flight(stairs, col, new Vector3(45.15f, mid, turn.z), Vector3.back, 1.3f, top - mid, 12);
                Solid(col, "Service stair divider", new Vector3(46f, (y + top) * .5f, 27.1f), new Vector3(.12f, top - y, 3.1f));
                y = top;
            }
            Merged(root, "Stairs", marble, stairs);
            Merged(root, "Gilded railings", goldTrim, gilt);

            // ---------------- doors
            for (int i = 0; i < 2; i++) TownDoor(new Vector3(33.8f + i * 2.4f, G, THz0 + THw * .5f), i == 0 ? Quaternion.identity : Quaternion.Euler(0, 180, 0), 1.2f, 3f, "DHB_Door_Front_Panel6", i == 1);
            for (int i = 0; i < 2; i++) TownDoor(new Vector3(33.8f + i * 2.4f, G, THz1 - THw * .5f), i == 0 ? Quaternion.identity : Quaternion.Euler(0, 180, 0), 1.2f, 2.9f, "DHB_Door_Front_Lite9", i == 1);
            TownDoor(new Vector3(25.7f, G, THz1 - THw * .5f), Quaternion.Euler(0, 180, 0), 1.2f, 2.4f, "DHB_Door_Front_Lite9", false);
            TownDoor(new Vector3(41.7f, G, THz1 - THw * .5f), Quaternion.Euler(0, 180, 0), 1.2f, 2.4f, "DHB_Door_Rear_Panel", false);
            TownDoor(new Vector3(39f, G, 15.2f), Quaternion.Euler(0, 90, 0), 1.4f, 2.5f, "DHB_Door_Front_Panel6", false);
            TownDoor(new Vector3(30.2f, U, 22f), Quaternion.Euler(0, 180, 0), 1.4f, 2.5f, "DHB_Door_Front_Panel6", false);
            Marker("Townhouse_front_out", new Vector3(35f, G + .05f, THz0 - 1f));
            Marker("Townhouse_gallery", new Vector3(34f, G + .05f, 19f));
            Marker("Townhouse_garden_out", new Vector3(35f, .2f, THz1 + 1.2f));
            Marker("Townhouse_upstairs", new Vector3(34f, U + .05f, 24.5f));
            Marker("Townhouse_roof", new Vector3(36f, R + .05f, 22f));
            Marker("Townhouse_service_stair", new Vector3(43.4f, G + .05f, 26f));

            FrontSteps(root, col);
            FireEscapeStairs(root, col);
            Party(root, col);
            RoofTerrace(root, col);
            TownhouseLights(root);
            hunterSpawns.Add((new Vector3(35f, G + .07f, 27f), 0f));
            hunterSpawns.Add((new Vector3(34f, U + .07f, 26f), 180f));
            log.Add("Townhouse built");
        }

        /// <summary>The rectangles covering <paramref name="outer"/> with <paramref name="holes"/> cut out (x/z in a Rect's x/y).</summary>
        static List<Rect> Rects(Rect outer, List<Rect> holes)
        {
            var cuts = new SortedSet<float> { outer.x, outer.xMax };
            foreach (var h in holes) { if (h.x > outer.x && h.x < outer.xMax) cuts.Add(h.x); if (h.xMax > outer.x && h.xMax < outer.xMax) cuts.Add(h.xMax); }
            var xs = cuts.ToList(); var result = new List<Rect>();
            for (int i = 0; i + 1 < xs.Count; i++)
            {
                float x0 = xs[i], x1 = xs[i + 1], xm = (x0 + x1) * .5f;
                var spans = new List<(float a, float b)> { (outer.y, outer.yMax) };
                foreach (var h in holes.Where(h => xm > h.x && xm < h.xMax))
                {
                    var next = new List<(float, float)>();
                    foreach (var (a, b) in spans)
                    {
                        if (h.yMax <= a || h.y >= b) { next.Add((a, b)); continue; }
                        if (h.y > a) next.Add((a, h.y));
                        if (h.yMax < b) next.Add((h.yMax, b));
                    }
                    spans = next;
                }
                foreach (var (a, b) in spans) if (b - a > .01f) result.Add(new Rect(x0, a, x1 - x0, b - a));
            }
            return result;
        }

        static List<(float z0, float z1, float y0, float y1)> EastHoles => new List<(float, float, float, float)>
        {
            (15f, 16.6f, G + .8f, G + 3.2f), (22f, 23.6f, G + .8f, G + 3.2f), (17f, 18.6f, U + .8f, U + 3f), (20.6f, 21.8f, U, U + 2.4f), (27.2f, 28.6f, R, R + 1.2f),
        };

        // The inside of the outer walls, both floors: painted plaster with a white skirting, a dado rail, a gilt picture
        // rail and a crown moulding (the limestone's outside texture used to show in every room). Render only, cut round
        // every window and door.
        static void Linings(Transform root, List<Rect> front, List<Rect> back)
        {
            var plaster = new Mb(2f); var trim = new Mb(1f); var gilt = new Mb(1f);
            float len = THx1 - THx0;
            foreach (var (y0, y1) in new[] { (G, U - .32f), (U, R - .32f) })
            {
                void Bands(System.Action<Mb, float, float, float, float> wall)
                {
                    wall(plaster, y0, y1, .02f, 0f);
                    wall(trim, y0, y0 + .17f, .03f, .02f);
                    wall(trim, y0 + .95f, y0 + 1.02f, .035f, .02f);
                    wall(gilt, y1 - .44f, y1 - .4f, .025f, .02f);
                    wall(trim, y1 - .22f, y1, .12f, .02f);
                }
                Bands((mb, a, b, t, o) => WallBoxes(mb, null, new Vector3(THx0, 0, THz0), Vector3.right, len, t, a, b, front, false, THw + o));
                Bands((mb, a, b, t, o) => WallBoxes(mb, null, new Vector3(THx1, 0, THz1), Vector3.left, len, t, a, b, back, false, THw + o));
                Bands((mb, a, b, t, o) => mb.Span(new Vector3(THx0 + THw + o, a, THz0 + THw), new Vector3(THx0 + THw + o + t, b, THz1 - THw)));
                Bands((mb, a, b, t, o) => ZWall(mb, THx1 - THw - o - t, THx1 - THw - o, THz0 + THw, THz1 - THw, a, b, EastHoles));
            }
            Merged(root, "Wall linings", Mat("TownhouseWalls", new Color(.95f, .94f, .9f), .3f), plaster);
            Merged(root, "Wall mouldings", white, trim);
            Merged(root, "Gilt picture rails", goldTrim, gilt);
        }

        /// <summary>A wall running along z from x0 to x1 thick, y0..y1 high, with (z0, z1, y0, y1) holes cut out.</summary>
        static void ZWall(Mb mb, float x0, float x1, float z0, float z1, float y0, float y1, List<(float z0, float z1, float y0, float y1)> holes)
        {
            var zs = new SortedSet<float> { z0, z1 }; foreach (var h in holes) { if (h.z0 > z0 && h.z0 < z1) zs.Add(h.z0); if (h.z1 > z0 && h.z1 < z1) zs.Add(h.z1); }
            var list = zs.ToList();
            for (int i = 0; i + 1 < list.Count; i++)
            {
                float a = list[i], b = list[i + 1], zm = (a + b) * .5f;
                var spans = new List<(float lo, float hi)> { (y0, y1) };
                foreach (var h in holes.Where(h => zm > h.z0 && zm < h.z1))
                {
                    var next = new List<(float, float)>();
                    foreach (var (lo, hi) in spans)
                    {
                        if (h.y1 <= lo || h.y0 >= hi) { next.Add((lo, hi)); continue; }
                        if (h.y0 > lo) next.Add((lo, h.y0));
                        if (h.y1 < hi) next.Add((h.y1, hi));
                    }
                    spans = next;
                }
                foreach (var (lo, hi) in spans) if (hi - lo > .01f) mb.Span(new Vector3(x0, lo, a), new Vector3(x1, hi, b));
            }
        }

        static void EastFace(Mb stone, Transform col)
        {
            // Openings along z (u from THz0): study and dining windows, the studio's fire-escape door, the roof parapet gap.
            float x = THx1 - THw * .5f;
            var holes = EastHoles;
            var zs = new SortedSet<float> { THz0, THz1 }; foreach (var h in holes) { zs.Add(h.z0); zs.Add(h.z1); }
            var list = zs.ToList();
            for (int i = 0; i + 1 < list.Count; i++)
            {
                float z0 = list[i], z1 = list[i + 1], zm = (z0 + z1) * .5f;
                var spans = new List<(float a, float b)> { (0, R + 1.2f) };
                foreach (var h in holes.Where(h => zm > h.z0 && zm < h.z1))
                {
                    var next = new List<(float, float)>();
                    foreach (var (a, b) in spans)
                    {
                        if (h.y1 <= a || h.y0 >= b) { next.Add((a, b)); continue; }
                        if (h.y0 > a) next.Add((a, h.y0));
                        if (h.y1 < b) next.Add((h.y1, b));
                    }
                    spans = next;
                }
                foreach (var (a, b) in spans) if (b - a > .01f) Box(stone, col, new Vector3(x, (a + b) * .5f, zm), new Vector3(THw, b - a, z1 - z0), true);
            }
            foreach (var h in holes.Take(3)) GlazedOpening(townhouseRoot, col, new Vector3(x, h.y0, (h.z0 + h.z1) * .5f), 90f, h.z1 - h.z0, h.y1 - h.y0);
        }

        /// <summary>A tall window with a white frame, glass and solid collision, centred on its sill.</summary>
        static void GlazedOpening(Transform root, Transform col, Vector3 sill, float yaw, float width, float height)
        {
            var unit = Group(root, "Townhouse window");
            unit.position = sill; unit.rotation = Quaternion.Euler(0, yaw, 0);
            var f = new Mb(1f); var g = new Mb(1f);
            f.Box(new Vector3(-width * .5f + .05f, height * .5f, 0), new Vector3(.1f, height, .14f)); f.Box(new Vector3(width * .5f - .05f, height * .5f, 0), new Vector3(.1f, height, .14f));
            f.Box(new Vector3(0, .05f, 0), new Vector3(width, .1f, .14f)); f.Box(new Vector3(0, height - .05f, 0), new Vector3(width, .1f, .14f));
            f.Box(new Vector3(0, height * .62f, 0), new Vector3(width, .05f, .08f)); f.Box(new Vector3(0, height * .5f, 0), new Vector3(.05f, height, .08f));
            g.Box(new Vector3(0, height * .5f, .02f), new Vector3(width - .1f, height - .1f, .01f));
            Merged(unit, "Frame", white, f);
            Merged(unit, "Glass", glass, g, false);
            var c = Solid(col, "Window collision", Vector3.zero, new Vector3(width, height, .14f));
            c.transform.position = unit.TransformPoint(new Vector3(0, height * .5f, 0)); c.transform.rotation = unit.rotation;
        }

        // Cornices, the balcony, window surrounds, the parapet balustrade, the iron fence and the forecourt.
        static void FacadeDetail(Transform root)
        {
            var trim = new Mb(1f); var irn = new Mb(1f); var lights = new Mb(1f);
            var col = root.Find("Collision");
            // Cornice between the storeys and the crowning cornice.
            trim.Span(new Vector3(THx0, U - .45f, THz0 - .3f), new Vector3(THx1, U - .1f, THz0 + .1f));
            trim.Span(new Vector3(THx0, R + .7f, THz0 - .55f), new Vector3(THx1, R + 1.05f, THz0 + .1f));
            trim.Span(new Vector3(THx0, R + .45f, THz0 - .35f), new Vector3(THx1, R + .7f, THz0 + .1f));
            // Window surrounds on the front.
            foreach (float x in new[] { 24.6f, 28.6f, 41.4f, 45.4f })
            {
                trim.Span(new Vector3(x - 1.25f, G + .55f, THz0 - .12f), new Vector3(x + 1.25f, G + .7f, THz0));
                trim.Span(new Vector3(x - 1.2f, G + 3.5f, THz0 - .16f), new Vector3(x + 1.2f, G + 3.9f, THz0));
                trim.Span(new Vector3(x - 1.2f, U + 3.3f, THz0 - .16f), new Vector3(x + 1.2f, U + 3.65f, THz0));
                GlazedOpening(root, col, new Vector3(x, G + .7f, THz0 + .2f), 0, 2f, 2.8f);
                GlazedOpening(root, col, new Vector3(x, U + .7f, THz0 + .2f), 0, 2f, 2.6f);
                // White drapes drawn back inside every front window, and a warm glow.
                lights.Span(new Vector3(x - 1.05f, G + .8f, THz0 + .5f), new Vector3(x - .7f, G + 3.4f, THz0 + .6f));
                lights.Span(new Vector3(x + .7f, G + .8f, THz0 + .5f), new Vector3(x + 1.05f, G + 3.4f, THz0 + .6f));
            }
            GlazedOpening(root, col, new Vector3(28.25f, G + .8f, THz1 - .2f), 180, 2.5f, 2.4f);
            GlazedOpening(root, col, new Vector3(37.8f, G + .8f, THz1 - .2f), 180, 2f, 2.4f);
            foreach (var (x, w) in new[] { (28.9f, 2.2f), (24.9f, 2.2f), (35.9f, 2.2f), (41f, 2f) })
                GlazedOpening(root, col, new Vector3(x, U + .8f, THz1 - .2f), 180, w, 2.4f);
            Merged(root, "Window drapes", whiteCloth, lights);
            // The door surround: columns and a pediment.
            foreach (float x in new[] { 33.5f, 36.5f })
            {
                trim.Cylinder(new Vector3(x, G, THz0 - .35f), .22f, 3.4f, 14);
                trim.Span(new Vector3(x - .3f, G + 3.4f, THz0 - .6f), new Vector3(x + .3f, G + 3.6f, THz0));
            }
            trim.Span(new Vector3(33f, G + 3.6f, THz0 - .7f), new Vector3(37f, G + 4.1f, THz0));
            // The balcony across the middle bays.
            trim.Span(new Vector3(31f, U - .3f, THz0 - 1.3f), new Vector3(39f, U, THz0));
            for (float x = 31.1f; x < 39f; x += .32f) trim.Cylinder(new Vector3(x, U, THz0 - 1.2f), .06f, .85f, 8, false);
            trim.Span(new Vector3(31f, U + .85f, THz0 - 1.32f), new Vector3(39f, U + 1f, THz0 - 1.08f));
            Solid(col, "Balcony", new Vector3(35f, U - .15f, THz0 - .65f), new Vector3(8f, .3f, 1.3f));
            Solid(col, "Balcony rail", new Vector3(35f, U + .5f, THz0 - 1.2f), new Vector3(8f, 1f, .15f));
            Solid(col, "Balcony end", new Vector3(31.05f, U + .5f, THz0 - .65f), new Vector3(.1f, 1f, 1.3f));
            Solid(col, "Balcony end", new Vector3(38.95f, U + .5f, THz0 - .65f), new Vector3(.1f, 1f, 1.3f));
            // The roof parapet: a balustrade on the front, solid elsewhere (with the fire escape gap on the east).
            for (float x = THx0 + .2f; x < THx1; x += .35f) trim.Cylinder(new Vector3(x, R, THz0 + .2f), .07f, .9f, 8, false);
            trim.Span(new Vector3(THx0, R + .9f, THz0), new Vector3(THx1, R + 1.05f, THz0 + .4f));
            Solid(col, "Roof balustrade", new Vector3((THx0 + THx1) * .5f, R + .5f, THz0 + .2f), new Vector3(THx1 - THx0, 1f, .4f));
            Merged(root, "Limestone trim", FlintPbr("LimestoneTrim", "Marble012", new Color(.92f, .89f, .82f), .45f, .8f), trim);
            var crest = new Mb(1f);
            crest.Span(new Vector3(THx0, R + 1.05f, THz0 - .55f), new Vector3(THx1, R + 1.13f, THz0 + .1f));
            crest.Span(new Vector3(31f, U + 1f, THz0 - 1.32f), new Vector3(39f, U + 1.06f, THz0 - 1.08f));
            crest.Span(new Vector3(33f, G + 4.1f, THz0 - .7f), new Vector3(37f, G + 4.18f, THz0));
            Merged(snowRoot, "Townhouse cornice snow", snow, crest, false);
            // The forecourt: limestone paving and the iron fence with gilded finials.
            Block(root, "Forecourt", new Vector3(35f, L.SidewalkTop * .5f - .02f, (L.StreetFront + THz0) * .5f), new Vector3(THx1 - THx0, L.SidewalkTop + .04f, THz0 - L.StreetFront), limestone, true, 2f);
            float fz = L.StreetFront + .15f;
            Railing(irn, new Vector3(THx0 + .1f, L.SidewalkTop, fz), new Vector3(33.2f, L.SidewalkTop, fz), 1.5f, 1.2f, .035f, true);
            Railing(irn, new Vector3(36.8f, L.SidewalkTop, fz), new Vector3(THx1 - .1f, L.SidewalkTop, fz), 1.5f, 1.2f, .035f, true);
            Solid(col, "Forecourt fence", new Vector3((THx0 + 33.2f) * .5f, .8f, fz), new Vector3(33.2f - THx0, 1.6f, .1f));
            Solid(col, "Forecourt fence", new Vector3((36.8f + THx1) * .5f, .8f, fz), new Vector3(THx1 - 36.8f, 1.6f, .1f));
            foreach (float x in new[] { 33.2f, 36.8f }) irn.Box(new Vector3(x, .9f, fz), new Vector3(.35f, 1.8f, .35f));
            Merged(root, "Forecourt fence", iron, irn);
            var lamps = new Mb(1f);
            foreach (float x in new[] { 33.2f, 36.8f }) lamps.Blob(new Vector3(x, 2.05f, fz), new Vector3(.22f, .3f, .22f));
            Merged(root, "Gate lanterns", warmWindow, lamps, false);
            PointLight(night, "Townhouse porch practical", new Vector3(35f, G + 3.2f, THz0 - .8f), new Color(1f, .78f, .5f), 2.4f, 8f, true);
            PointLight(night, "Gate lantern light source", new Vector3(33.2f, 2.1f, fz - .3f), new Color(1f, .8f, .55f), 1.2f, 6f);
            PointLight(night, "Gate lantern light source", new Vector3(36.8f, 2.1f, fz - .3f), new Color(1f, .8f, .55f), 1.2f, 6f);
            // A red carpet from the gate to the door, a velvet rope either side.
            Block(root, "Red carpet", new Vector3(35f, L.SidewalkTop + .006f, (L.StreetFront + 11f) * .5f), new Vector3(1.6f, .012f, 11f - L.StreetFront), velvet, false, 1f, 0, false);
        }

        // The Beaux-Arts dressing over FacadeDetail's bands: banded rustication and a plinth on the ground storey, quoins
        // up the free corner, eared architraves and alternate pediments on consoles round the piano-nobile windows, keystones
        // below, a frieze, dentils and modillions under the crowning cornice, and consoles under the balcony. Render only.
        static void TownhouseDressing(Transform root, List<Rect> groundHoles)
        {
            var rust = new Mb(1.6f); var trim = new Mb(1f);
            var front = new FaceFrame(new Vector3(THx0, 0, THz0), Vector3.right);
            var east = new FaceFrame(new Vector3(THx1, 0, THz0), Vector3.forward);
            float len = THx1 - THx0; const float b = .015f;
            Courses(rust, front, 0f, len, .45f, U - .45f, groundHoles, .46f, .04f, .012f, .06f);
            FBox(rust, front, 0f, len, 0f, .45f, 0f, .09f, .02f);
            // Quoins on the east corner, both faces (the east face's start wraps the corner).
            for (float y = U - .3f, i = 0; y < R + .1f; y += .55f, i++)
            {
                float w = i % 2 == 0 ? .95f : .6f, yb = Mathf.Min(y + .55f, R + .2f) - .03f;
                FBox(trim, front, len - w, len, y + .03f, yb, 0f, .06f, .012f);
                FBox(trim, east, -.06f, w, y + .03f, yb, 0f, .06f, .012f);
            }
            foreach (float x in new[] { 24.6f, 28.6f, 41.4f, 45.4f })
            {
                float u = x - THx0;
                // Upstairs: architrave with ears, consoles under the hood, a pediment over the outer pair.
                foreach (int s in new[] { -1, 1 })
                {
                    FBox(trim, front, u + s * 1.06f - .08f, u + s * 1.06f + .08f, U + .7f, U + 3.3f, 0f, .07f, b);
                    FBox(trim, front, u + s * 1.12f - .1f, u + s * 1.12f + .1f, U + 2.95f, U + 3.3f, 0f, .1f, b);    // ear
                    FBox(trim, front, u + s * 1.32f - .07f, u + s * 1.32f + .07f, U + 2.85f, U + 3.65f, 0f, .2f, b); // console
                }
                if (x < 25f || x > 45f) trim.Gable(front.P(u, U + 3.65f, .1f), 2.7f, .55f, .2f, front.rot);
                else FBox(trim, front, u - 1.4f, u + 1.4f, U + 3.65f, U + 3.75f, 0f, .2f, b);
                // Downstairs: a keystone through the head band.
                FBox(trim, front, u - .17f, u + .17f, G + 3.4f, G + 4.05f, 0f, .22f, b);
            }
            // Frieze, dentils and modillions under the crowning cornice (which FacadeDetail builds from R + .45).
            FBox(trim, front, 0f, len, R - .25f, R + .05f, 0f, .04f);
            FBox(trim, front, 0f, len, R + .05f, R + .2f, 0f, .1f);
            for (float u = .1f; u < len - .1f; u += .22f) FBox(trim, front, u, u + .11f, R + .05f, R + .2f, .1f, .18f);
            FBox(trim, front, 0f, len, R + .2f, R + .45f, 0f, .18f, b);
            for (float u = .35f; u < len - .2f; u += .75f)
            {
                FBox(trim, front, u, u + .15f, R + .27f, R + .45f, .18f, .33f, b * .5f);
                FBox(trim, front, u, u + .15f, R + .2f, R + .27f, .18f, .24f, b * .5f);
            }
            // Consoles under the balcony, clear of the door's pediment.
            foreach (float x in new[] { 31.35f, 38.65f })
            {
                FBox(trim, front, x - THx0 - .12f, x - THx0 + .12f, U - .75f, U - .3f, 0f, 1.15f, b);
                FBox(trim, front, x - THx0 - .1f, x - THx0 + .1f, U - 1.35f, U - .75f, 0f, .45f, b);
            }
            Merged(root, "Rustication", FlintPbr("LimestoneRusticated", "Marble012", new Color(.78f, .75f, .68f), .35f, .9f), rust);
            Merged(root, "Carved limestone", FlintPbr("LimestoneTrim", "Marble012", new Color(.92f, .89f, .82f), .45f, .8f), trim);
        }

        static void FrontSteps(Transform root, Transform col)
        {
            var mb = new Mb(1f);
            Flight(mb, col, new Vector3(35f, L.SidewalkTop, 10.5f), Vector3.forward, 4f, G - L.SidewalkTop, 5, .32f, .2f);
            mb.Span(new Vector3(33f, L.SidewalkTop, 11.78f), new Vector3(37f, G, THz0));
            Solid(col, "Front landing", new Vector3(35f, (G + L.SidewalkTop) * .5f, (11.78f + THz0) * .5f), new Vector3(4f, G - L.SidewalkTop, THz0 - 11.78f));
            Merged(root, "Front steps", marble, mb);
            var carpet = new Mb(1f); carpet.Span(new Vector3(34.2f, G + .005f, 11.78f), new Vector3(35.8f, G + .015f, THz0));
            Merged(root, "Landing carpet", velvet, carpet, false);
        }

        static void TownDoor(Vector3 hinge, Quaternion rotation, float width, float height, string piece, bool flip)
        {
            var door = ProjectSetup.CreateSceneDoor(hinge, rotation, white); door.transform.SetParent(gameplay, true);
            var leaf = door.hingePivot.GetChild(0); leaf.localPosition = new Vector3(width * .5f, height * .5f, 0); leaf.localScale = new Vector3(width - .06f, height - .04f, .08f);
            try { DetroitHorrorPresentation.RestoreDoor(door, piece, doorPalette, width, height); }
            catch (System.Exception e) { log.Add("WARN door dressing " + piece + ": " + e.Message); }
        }

        // Down the east face over the side passage: roof -> studio landing -> the passage.
        static void FireEscapeStairs(Transform root, Transform col)
        {
            var mb = new Mb(1f); var rails = new Mb(1f); var snowy = new Mb(2f);
            float x0 = THx1, top = R, mid = U, groundY = .14f;
            // Top landing at the roof gap, x 48..49.3, z 26.6..29.
            mb.Span(new Vector3(x0, top - .08f, 26.6f), new Vector3(x0 + 1.3f, top, 29f));
            Solid(col, "Fire escape top landing", new Vector3(x0 + .65f, top - .04f, 27.8f), new Vector3(1.3f, .08f, 2.4f));
            var a = Flight(mb, col, new Vector3(x0 + .65f, mid, 19.88f), Vector3.forward, 1.2f, top - mid, 25, .28f, .08f);
            // Studio landing, x 48..50.6, z 18.6..22.
            mb.Span(new Vector3(x0, mid - .08f, 18.6f), new Vector3(x0 + 2.6f, mid, 22f));
            Solid(col, "Fire escape studio landing", new Vector3(x0 + 1.3f, mid - .04f, 20.3f), new Vector3(2.6f, .08f, 3.4f));
            Flight(mb, col, new Vector3(x0 + 1.95f, groundY, 29.84f), Vector3.back, 1.2f, mid - groundY, 29, .28f, .08f);
            Railing(rails, new Vector3(x0 + 1.3f, top, 26.6f), new Vector3(x0 + 1.3f, top, 29f), 1f, .6f, .03f, true);
            Railing(rails, new Vector3(x0 + 2.6f, mid, 18.6f), new Vector3(x0 + 2.6f, mid, 22f), 1f, .6f, .03f, true);
            Railing(rails, new Vector3(x0, mid, 18.6f), new Vector3(x0 + 2.6f, mid, 18.6f), 1f, .6f, .03f, true);
            Railing(rails, new Vector3(x0 + 1.3f, mid, 19.88f), new Vector3(x0 + 1.3f, top, 26.6f), 1f, .8f, .03f, false);
            Railing(rails, new Vector3(x0 + 2.6f, groundY, 29.84f), new Vector3(x0 + 2.6f, mid, 22f), 1f, .8f, .03f, false);
            Solid(col, "Fire escape rail", new Vector3(x0 + 1.32f, top + .5f, 27.8f), new Vector3(.06f, 1f, 2.4f));
            Solid(col, "Fire escape rail", new Vector3(x0 + 2.62f, mid + .5f, 20.3f), new Vector3(.06f, 1f, 3.4f));
            Solid(col, "Fire escape rail", new Vector3(x0 + 1.3f, mid + .5f, 18.6f), new Vector3(2.6f, 1f, .06f));
            for (int i = 0; i < 6; i++) snowy.Box(new Vector3(x0 + .65f + (i % 2) * 1.3f, (i < 3 ? top : mid) + .03f, (i < 3 ? 27f : 20f) + i * .3f), new Vector3(.9f, .05f, .5f));
            Merged(root, "Fire escape", iron, mb);
            Merged(root, "Fire escape railings", iron, rails);
            Merged(snowRoot, "Fire escape snow", snow, snowy, false);
            Marker("FireEscape_studio", new Vector3(x0 + 2.1f, mid + .05f, 19.3f));
            Marker("FireEscape_bottom", new Vector3(x0 + 1.95f, groundY + .05f, 30.4f));
        }

        // ---------------------------------------------------------------- the party

        static void Party(Transform root, Transform col)
        {
            var party = Group(root, "The White Party");
            // Salon: the light-up dance floor, the DJ booth, the bar, the lounge by the windows.
            var tilesA = new Mb(1f); var tilesB = new Mb(1f); var tilesC = new Mb(1f);
            for (int i = 0; i < 7; i++) for (int j = 0; j < 8; j++)
            {
                var c = new Vector3(23.6f + i * .9f + .45f, G + .006f, 18.6f + j * .9f + .45f);
                ((i + j) % 3 == 0 ? tilesA : (i + j) % 3 == 1 ? tilesB : tilesC).Box(c, new Vector3(.86f, .012f, .86f));
            }
            Merged(party, "Dance floor (white)", Mat("DanceWhite", new Color(.9f, .9f, .95f), .8f, 0, null, null, new Color(1.6f, 1.6f, 1.8f)), tilesA, false);
            Merged(party, "Dance floor (pink)", neonPink, tilesB, false);
            Merged(party, "Dance floor (blue)", neonBlue, tilesC, false);
            var dj = new Mb(1f);
            dj.Span(new Vector3(24.4f, G, 28.4f), new Vector3(29.2f, G + 1.1f, 29.4f));
            dj.Span(new Vector3(24f, G, 29.6f), new Vector3(29.6f, G + .3f, 30.5f));
            Merged(party, "DJ booth", Mat("DJBoothGloss", new Color(.04f, .04f, .05f), .85f, .2f), dj);
            Solid(col, "DJ booth", new Vector3(26.8f, G + .55f, 28.9f), new Vector3(4.8f, 1.1f, 1f));
            var deck = new Mb(1f); deck.Cylinder(new Vector3(25.6f, G + 1.1f, 28.9f), .18f, .04f, 18); deck.Cylinder(new Vector3(28f, G + 1.1f, 28.9f), .18f, .04f, 18);
            Merged(party, "Turntables", chrome, deck);
            foreach (float x in new[] { 23.2f, 30.4f })
            {
                var spk = new Mb(1f); spk.Span(new Vector3(x - .45f, G, 28.3f), new Vector3(x + .45f, G + 2.4f, 29.1f));
                Merged(party, "Speaker stack", black, spk);
                Solid(col, "Speaker stack", new Vector3(x, G + 1.2f, 28.7f), new Vector3(.9f, 2.4f, .8f));
                var cones = new Mb(1f); for (int k = 0; k < 3; k++) cones.Cylinder(new Vector3(x, G + .5f + k * .7f, 28.26f), .25f, .02f, 16);
                Merged(party, "Speaker cones", chrome, cones, false);
            }
            var neon = new Mb(1f); neon.Box(new Vector3(26.8f, G + 2.9f, 30.5f), new Vector3(4.4f, .55f, .05f));
            Merged(party, "WHITE PARTY neon board", Mat("NeonBoard", new Color(.05f, .05f, .07f), .5f), neon);
            SignText(party, "WHITE PARTY", new Vector3(26.8f, G + 2.9f, 30.46f), 0, .09f, new Color(1f, .5f, .92f));
            var ball = new Mb(1f); ball.Blob(new Vector3(26.8f, U - .9f, 22.2f), Vector3.one * .45f, 8, 14);
            Merged(party, "Disco ball", chrome, ball);
            var bar = new Mb(1f);
            bar.Span(new Vector3(22.5f, G, 14f), new Vector3(23.5f, G + 1.1f, 18.6f));
            bar.Span(new Vector3(22.42f, G + 1.4f, 14f), new Vector3(22.7f, G + 3.2f, 18.6f));
            Merged(party, "Bar", whiteLeather, bar);
            Solid(col, "Bar", new Vector3(23f, G + .55f, 16.3f), new Vector3(1f, 1.1f, 4.6f));
            var bottles = new Mb(1f);
            for (int i = 0; i < 18; i++) bottles.Cylinder(new Vector3(22.6f, G + 1.45f + (i / 9) * .7f, 14.3f + (i % 9) * .48f), .045f, .32f, 8);
            Merged(party, "Ciroque bottles", Mat("CiroqueBottle", new Color(.75f, .85f, 1f, .7f), .95f, 0, null, null, new Color(.1f, .2f, .5f)), bottles, false);
            ChampagneTower(party, new Vector3(23f, G + 1.1f, 18f));
            // White sofas and armchairs by the front windows (the furniture library, re-covered in white leather).
            frame = party; furniturePalette = "palette_0"; reserved.Clear();
            foreach (var (pos, yaw) in new[] { (new Vector3(26.5f, G, 14.4f), 0f), (new Vector3(29.4f, G, 16.6f), 270f), (new Vector3(43f, U, 18.9f), 180f), (new Vector3(26f, U, 14.6f), 0f), (new Vector3(33f, U, 14.6f), 0f), (new Vector3(28f, U, 19.8f), 180f) })
                Recover(Place("sofa", party.InverseTransformPoint(pos), yaw, 1, true), whiteLeather);
            foreach (var (pos, yaw) in new[] { (new Vector3(41.4f, G, 19.4f), 150f), (new Vector3(24f, U, 17.6f), 90f), (new Vector3(35.2f, U, 17.8f), 270f) })
                Recover(Place("armchair", party.InverseTransformPoint(pos), yaw, 2, true), whiteLeather);
            Place("coffee_table", party.InverseTransformPoint(new Vector3(26.5f, G, 15.6f)), 0, 0, true);
            Place("coffee_table", party.InverseTransformPoint(new Vector3(29.5f, U, 15.8f)), 0, 0, true);
            Balloons(party, new Rect(23f, 14f, 7.5f, 16f), G);
            Balloons(party, new Rect(32f, 14f, 4f, 9f), G);
            Balloons(party, new Rect(23f, 14f, 12f, 7.5f), U);
            // The gallery: the NDA desk at the door, a chandelier, flowers, the portrait over the stair.
            var nda = new Mb(1f); nda.Span(new Vector3(31.4f, G, 15.4f), new Vector3(32.6f, G + 1.05f, 16.2f));
            Merged(party, "NDA desk", whiteLeather, nda);
            Solid(col, "NDA desk", new Vector3(32f, G + .52f, 15.8f), new Vector3(1.2f, 1.05f, .8f));
            var paper = new Mb(1f); for (int i = 0; i < 5; i++) paper.Span(new Vector3(31.5f + i * .2f, G + 1.05f, 15.6f), new Vector3(31.68f + i * .2f, G + 1.12f + i * .04f, 15.9f));
            Merged(party, "Stacks of NDAs", white, paper);
            var signBoard = new Mb(1f); signBoard.Span(new Vector3(31.15f, G + 1.6f, 14.2f), new Vector3(31.2f, G + 2.4f, 15.6f));
            Merged(party, "NDA sign", black, signBoard);
            SignText(party, "ALL GUESTS\nMUST SIGN\nAN NDA", new Vector3(31.24f, G + 2f, 14.9f), 270, .028f, new Color(1f, .85f, .4f));
            var portrait = new Mb(1f); portrait.Span(new Vector3(38.8f, G + 2.6f, 20f), new Vector3(38.9f, G + 4.6f, 22.4f));
            Merged(party, "Portrait frame", goldTrim, portrait);
            var canvas = new Mb(1f); canvas.Span(new Vector3(38.75f, G + 2.75f, 20.15f), new Vector3(38.8f, G + 4.45f, 22.25f));
            Merged(party, "Portrait", Mat("PortraitDark", new Color(.12f, .08f, .06f), .5f), canvas);
            SignText(party, "DIDDY", new Vector3(38.72f, G + 3.6f, 21.2f), 90, .08f, new Color(.95f, .78f, .35f));
            Chandelier(party, new Vector3(34.5f, U - .4f, 18.5f));
            Chandelier(party, new Vector3(34.5f, U - .4f, 27f));
            IceSculpture(party, new Vector3(34.6f, G, 28.4f), 1.1f);
            // The study (the signing table stands where WhitePartyLayout puts it): bookcases, a safe, a framed contract.
            TryPlaceAt(party, "bookshelf", new Vector3(46.9f, G, 14.2f), 270); TryPlaceAt(party, "bookshelf", new Vector3(46.9f, G, 19.9f), 270);
            var safe = new Mb(1f); safe.Span(new Vector3(39.3f, G, 19.4f), new Vector3(40.3f, G + 1.3f, 20.3f));
            Merged(party, "Safe", Mat("SafeSteel", new Color(.2f, .21f, .22f), .6f, .7f), safe);
            Solid(col, "Safe", new Vector3(39.8f, G + .65f, 19.85f), new Vector3(1f, 1.3f, .9f));
            var contract = new Mb(1f); contract.Span(new Vector3(42f, G + 1.7f, 20.38f), new Vector3(43.4f, G + 2.6f, 20.44f));
            Merged(party, "Framed contract", goldTrim, contract);
            SignText(party, "360 DEAL\n— FRAMED —", new Vector3(42.7f, G + 2.15f, 20.36f), 0, .022f, new Color(.2f, .15f, .1f));
            // Dining: a long white table with a tiered cake and candelabras.
            var table = new Mb(1f); table.Span(new Vector3(40f, G + .72f, 21.6f), new Vector3(46.8f, G + .8f, 23.2f));
            Merged(party, "Dining table", whiteCloth, table);
            Solid(col, "Dining table", new Vector3(43.4f, G + .4f, 22.4f), new Vector3(6.8f, .8f, 1.6f));
            var cake = new Mb(1f); cake.Cylinder(new Vector3(43.4f, G + .8f, 22.4f), .45f, .3f, 18); cake.Cylinder(new Vector3(43.4f, G + 1.1f, 22.4f), .33f, .26f, 18); cake.Cylinder(new Vector3(43.4f, G + 1.36f, 22.4f), .2f, .22f, 18);
            Merged(party, "Tiered cake", white, cake);
            // Kitchen: crates of baby oil (a thousand bottles, by the label), champagne on ice.
            for (int i = 0; i < 4; i++)
            {
                var crate = new Mb(1f); crate.Span(new Vector3(42.5f + (i % 2) * .85f, G + (i / 2) * .5f, 29.5f), new Vector3(43.3f + (i % 2) * .85f, G + .48f + (i / 2) * .5f, 30.45f));
                Merged(party, "Baby oil crate", Mat("CrateWood", new Color(.6f, .45f, .28f), .2f), crate);
            }
            Solid(col, "Baby oil crates", new Vector3(43.35f, G + .5f, 29.97f), new Vector3(1.7f, 1f, .95f));
            SignText(party, "BABY OIL x 1000", new Vector3(43.35f, G + .75f, 29.46f), 0, .016f, new Color(.95f, .85f, .3f));
            var counter = new Mb(1f); counter.Span(new Vector3(40.6f, G, 24.55f), new Vector3(43.6f, G + .95f, 25.3f));
            Merged(party, "Kitchen counter", Mat("CounterSteel", new Color(.7f, .72f, .74f), .6f, .7f), counter);
            Solid(col, "Kitchen counter", new Vector3(42.1f, G + .47f, 24.92f), new Vector3(3f, .95f, .75f));
            // Upstairs: the VIP lounge (pool table, the bottle display), the studio, the master suite, the champagne room.
            var pool = new Mb(1f); pool.Span(new Vector3(31.6f, U + .2f, 17.5f), new Vector3(34.2f, U + .85f, 19f));
            Merged(party, "Pool table", Mat("PoolFelt", new Color(.85f, .85f, .9f), .2f), pool);
            Solid(col, "Pool table", new Vector3(32.9f, U + .45f, 18.25f), new Vector3(2.6f, .9f, 1.5f));
            var vip = new Mb(1f); vip.Box(new Vector3(22.45f, U + 2.6f, 18f), new Vector3(.05f, .6f, 2.4f));
            Merged(party, "VIP neon", neonPink, vip, false);
            SignText(party, "V.I.P.", new Vector3(22.5f, U + 2.6f, 18f), 270, .06f, Color.white);
            var desk = new Mb(1f); desk.Span(new Vector3(40.5f, U, 14f), new Vector3(44.5f, U + .95f, 15.4f));
            Merged(party, "Mixing desk", black, desk);
            Solid(col, "Mixing desk", new Vector3(42.5f, U + .47f, 14.7f), new Vector3(4f, .95f, 1.4f));
            var faders = new Mb(1f); for (int i = 0; i < 24; i++) faders.Box(new Vector3(40.8f + i * .15f, U + .97f, 14.9f), new Vector3(.05f, .03f, .2f));
            Merged(party, "Faders", Mat("FaderGlow", new Color(.3f, .9f, 1f), .5f, 0, null, null, new Color(.5f, 2f, 2.6f)), faders, false);
            var plaques = new Mb(1f); for (int i = 0; i < 4; i++) plaques.Span(new Vector3(40f + i * 1.6f, U + 1.6f, 24.36f), new Vector3(41f + i * 1.6f, U + 2.8f, 24.42f));
            Merged(party, "Platinum plaques", chrome, plaques);
            var booth = ExpansionKit.Hide(gameplay, "Studio vocal booth", new Vector3(45.8f, U, 23.2f), 270f, new Vector3(0, .08f, 1.3f), new Vector3(0, .08f, 0), new Vector3(0, 1.1f, .75f), new Vector3(1.8f, 2.2f, 1.4f));
            var bb = new Mb(1f); bb.Span(booth.transform.position + new Vector3(-.75f, 0, -1f), booth.transform.position + new Vector3(.75f, 2.4f, 1f));
            Merged(party, "Vocal booth", Mat("BoothFoam", new Color(.12f, .12f, .14f), .1f), bb);
            var bc = booth.gameObject.AddComponent<BoxCollider>(); bc.center = new Vector3(0, 1.2f, 0); bc.size = new Vector3(2f, 2.4f, 1.5f);
            Marker("LockerExit_" + booth.name, booth.entryPoint.position);
            Recover(Place("bed", party.InverseTransformPoint(new Vector3(26f, U, 29f)), 180, 2, true), whiteCloth);
            var closet = ExpansionKit.Hide(gameplay, "Master suite wardrobe of white suits", new Vector3(22.95f, U, 25.4f), 90f, new Vector3(0, .08f, 1.15f), new Vector3(0, .08f, 0), new Vector3(0, 1.1f, .6f), new Vector3(1.4f, 2.2f, 1.2f));
            var cb = new Mb(1f); cb.Span(closet.transform.position + new Vector3(-.5f, 0, -.7f), closet.transform.position + new Vector3(.4f, 2.3f, .7f));
            Merged(party, "Wardrobe of white suits", whiteLeather, cb);
            var ccol = closet.gameObject.AddComponent<BoxCollider>(); ccol.center = new Vector3(0, 1.15f, -.05f); ccol.size = new Vector3(1.4f, 2.3f, .9f);
            Marker("LockerExit_" + closet.name, closet.entryPoint.position);
            var coat = ExpansionKit.Hide(gameplay, "Cloakroom", new Vector3(31.6f, G, 29.6f), 90f, new Vector3(0, .08f, 1.2f), new Vector3(0, .08f, 0), new Vector3(0, 1.1f, .7f), new Vector3(1.6f, 2.2f, 1.2f));
            var coatMb = new Mb(1f); coatMb.Span(coat.transform.position + new Vector3(-.45f, 0, -.8f), coat.transform.position + new Vector3(.45f, 2.4f, .8f));
            Merged(party, "Coat check closet", darkWood, coatMb);
            var coatCol = coat.gameObject.AddComponent<BoxCollider>(); coatCol.center = new Vector3(0, 1.2f, 0); coatCol.size = new Vector3(1.6f, 2.4f, .9f);
            Marker("LockerExit_" + coat.name, coat.entryPoint.position);
            // Champagne room: banquettes behind a velvet rope.
            var ban = new Mb(1f); ban.Span(new Vector3(31.4f, U, 29.6f), new Vector3(43.8f, U + .45f, 30.5f)); ban.Span(new Vector3(31.4f, U + .45f, 30.2f), new Vector3(43.8f, U + 1.1f, 30.5f));
            Merged(party, "Banquettes", velvet, ban);
            Solid(col, "Banquettes", new Vector3(37.6f, U + .3f, 30f), new Vector3(12.4f, .6f, 1f));
            var ropes = new Mb(1f); foreach (float x in new[] { 33f, 36f, 39f, 42f }) ropes.Cylinder(new Vector3(x, U, 27.4f), .04f, 1f, 8);
            Merged(party, "Rope stanchions", goldTrim, ropes);
            // Supplies and the receipts' rooms.
            InteriorMarker(new Vector3(34f, G, 25f)); InteriorMarker(new Vector3(42f, G, 17f)); InteriorMarker(new Vector3(27f, U, 26f)); InteriorMarker(new Vector3(42f, U, 18f));
            Pickup("Townhouse_Baby_Oil", PickupItemType.BabyOil, new Vector3(41.4f, G + 1.08f, 24.9f));
            Pickup("Townhouse_Baby_Oil_Upstairs", PickupItemType.BabyOil, new Vector3(36f, U + .78f, 25.5f));
            Pickup("Townhouse_Energy_Drink", PickupItemType.EnergyDrink, new Vector3(23f, G + 1.2f, 15.2f));
        }

        static void TryPlaceAt(Transform parent, string category, Vector3 world, float yaw) => Place(category, parent.InverseTransformPoint(world), yaw, 0, true);

        static void Recover(GameObject go, Material mat)
        {
            if (!go) return;
            foreach (var r in go.GetComponentsInChildren<Renderer>(true)) r.sharedMaterials = Enumerable.Repeat(mat, r.sharedMaterials.Length).ToArray();
        }

        static void ChampagneTower(Transform parent, Vector3 baseCentre)
        {
            var mb = new Mb(1f);
            for (int level = 0; level < 4; level++)
            {
                int n = 4 - level; float step = .14f;
                for (int i = 0; i < n; i++) for (int j = 0; j < n; j++)
                {
                    var c = baseCentre + new Vector3((i - (n - 1) * .5f) * step, level * .13f, (j - (n - 1) * .5f) * step);
                    mb.Cylinder(c, .006f, .07f, 5, false); mb.Cylinder(c + Vector3.up * .07f, .055f, .05f, 10);
                }
            }
            Merged(parent, "Champagne tower", Mat("Champagne", new Color(1f, .9f, .6f, .6f), .95f, 0, null, null, new Color(.5f, .4f, .15f)), mb, false);
        }

        static void Balloons(Transform parent, Rect area, float floorY)
        {
            var white_ = new Mb(1f); var gold_ = new Mb(1f); var strings = new Mb(1f);
            float ceiling = floorY + 3.9f;
            for (int i = 0; i < 26; i++)
            {
                var c = new Vector3(Rand(area.x, area.xMax), ceiling - Rand(.25f, .4f), Rand(area.y, area.yMax));
                (i % 3 == 0 ? gold_ : white_).Blob(c, new Vector3(.17f, .21f, .17f), 5, 9);
                strings.Box(c + Vector3.down * .7f, new Vector3(.006f, 1f, .006f));
            }
            Merged(parent, "Balloons", Mat("BalloonWhite", new Color(.98f, .98f, 1f), .8f), white_, false);
            Merged(parent, "Gold balloons", Mat("BalloonGold", new Color(.95f, .78f, .35f), .9f, .8f), gold_, false);
            Merged(parent, "Balloon strings", white, strings, false);
        }

        static void Chandelier(Transform parent, Vector3 at)
        {
            var mb = new Mb(1f); var glow = new Mb(1f);
            mb.Cylinder(at + Vector3.up * .1f, .02f, .5f, 6, false);
            for (int ring = 0; ring < 2; ring++)
            {
                float r = .55f - ring * .22f;
                for (int i = 0; i < 10 - ring * 4; i++)
                {
                    float a = i / (10f - ring * 4) * Mathf.PI * 2f;
                    var p = at + new Vector3(Mathf.Cos(a) * r, -ring * .25f, Mathf.Sin(a) * r);
                    mb.Box(p, new Vector3(.03f, .03f, .03f));
                    glow.Blob(p + Vector3.up * .06f, new Vector3(.035f, .06f, .035f), 4, 6);
                }
            }
            for (int i = 0; i < 30; i++) glow.Blob(at + new Vector3(Rand(-.5f, .5f), Rand(-.6f, -.1f), Rand(-.5f, .5f)), Vector3.one * .03f, 3, 5);
            Merged(parent, "Chandelier", goldTrim, mb);
            Merged(parent, "Chandelier crystals", Mat("Crystal", new Color(1f, .97f, .9f), .95f, 0, null, null, new Color(2.2f, 2f, 1.6f)), glow, false);
            PointLight(parent, "Chandelier", at + Vector3.down * .3f, new Color(1f, .86f, .62f), 3f, 11f, true);
        }

        static void IceSculpture(Transform parent, Vector3 foot, float scale)
        {
            var mb = new Mb(1f); var plinth = new Mb(1f);
            plinth.Span(foot + new Vector3(-.5f, 0, -.5f), foot + new Vector3(.5f, .8f, .5f));
            var b = foot + Vector3.up * .8f;
            // A swan: body, neck in three pieces, head; wings swept up.
            mb.Blob(b + new Vector3(0, .35f, 0) * scale, new Vector3(.35f, .28f, .55f) * scale);
            mb.Box(b + new Vector3(0, .8f, .35f) * scale, new Vector3(.1f, .5f, .1f) * scale, Quaternion.Euler(-20, 0, 0));
            mb.Box(b + new Vector3(0, 1.15f, .3f) * scale, new Vector3(.09f, .35f, .09f) * scale, Quaternion.Euler(25, 0, 0));
            mb.Blob(b + new Vector3(0, 1.34f, .4f) * scale, new Vector3(.08f, .08f, .14f) * scale);
            mb.Box(b + new Vector3(-.3f, .62f, -.1f) * scale, new Vector3(.08f, .5f, .7f) * scale, Quaternion.Euler(10, 0, 35));
            mb.Box(b + new Vector3(.3f, .62f, -.1f) * scale, new Vector3(.08f, .5f, .7f) * scale, Quaternion.Euler(10, 0, -35));
            Merged(parent, "Ice swan", iceMat, mb, false);
            Merged(parent, "Ice plinth", whiteLeather, plinth);
            Solid(parent, "Ice sculpture", foot + Vector3.up * .9f, new Vector3(1f, 1.8f, 1f));
            PointLight(parent, "Ice sculpture uplight", foot + new Vector3(0, .9f, -.8f), new Color(.55f, .75f, 1f), 1.6f, 4f);
        }

        // The roof terrace: the hot tub steaming in the snow, loungers, heaters, a bar cart, fairy lights.
        static void RoofTerrace(Transform root, Transform col)
        {
            var g = Group(root, "Roof terrace");
            Block(snowRoot, "Terrace snow", new Vector3(30f, R + .03f, 22f), new Vector3(15f, .06f, 15f), snowPacked, false, 2f, 0, false);
            var tub = new Mb(1f); tub.Span(new Vector3(23.4f, R, 25.2f), new Vector3(27.6f, R + .85f, 29.6f));
            Merged(g, "Hot tub", Mat("HotTubTeak", new Color(.4f, .27f, .17f), .4f), tub);
            Solid(col, "Hot tub", new Vector3(25.5f, R + .6f, 27.4f), new Vector3(4.2f, 1.2f, 4.4f));
            var water = new Mb(1f); water.Span(new Vector3(23.6f, R + .78f, 25.4f), new Vector3(27.4f, R + .8f, 29.4f));
            Merged(g, "Hot tub water", Mat("HotTubWater", new Color(.2f, .6f, .9f, .8f), .95f, 0, null, null, new Color(.2f, .9f, 1.6f)), water, false);
            PointLight(g, "Hot tub glow", new Vector3(25.5f, R + 1.2f, 27.4f), new Color(.4f, .8f, 1f), 2f, 6f);
            Steam(g, new Vector3(25.5f, R + .85f, 27.4f), new Vector3(3.6f, .1f, 3.8f), 7f);
            for (int i = 0; i < 3; i++)
            {
                var lounger = new Mb(1f); var c = new Vector3(31f + i * 2f, R, 28.4f);
                lounger.Span(c + new Vector3(-.35f, .3f, -1f), c + new Vector3(.35f, .4f, 1f));
                lounger.Box(c + new Vector3(0, .62f, .85f), new Vector3(.7f, .1f, .6f), Quaternion.Euler(-50, 0, 0));
                Merged(g, "Lounger", whiteLeather, lounger);
                var sn = new Mb(1f); sn.Span(c + new Vector3(-.33f, .4f, -.95f), c + new Vector3(.33f, .46f, .6f));
                Merged(snowRoot, "Lounger snow", snow, sn, false);
                Solid(col, "Lounger", c + Vector3.up * .3f, new Vector3(.7f, .6f, 2f));
            }
            foreach (var at in new[] { new Vector3(29f, R, 24f), new Vector3(38.5f, R, 26f), new Vector3(33f, R, 16f) })
            {
                var heater = new Mb(1f); heater.Cylinder(at, .06f, 2.1f, 8); heater.Cylinder(at + Vector3.up * 2.1f, .4f, .06f, 14);
                Merged(g, "Patio heater", steel, heater);
                var flame = new Mb(1f); flame.Cylinder(at + Vector3.up * 1.6f, .1f, .45f, 10);
                Merged(g, "Heater flame", Mat("HeaterFlame", new Color(1f, .5f, .2f), .5f, 0, null, null, new Color(4f, 1.6f, .4f)), flame, false);
                Solid(col, "Heater", at + Vector3.up * 1f, new Vector3(.3f, 2f, .3f));
                PointLight(g, "Heater glow", at + Vector3.up * 1.7f, new Color(1f, .55f, .25f), 1.4f, 4.5f);
            }
            // Fairy lights strung across the terrace on dark festoon cables.
            var bulbs = new Mb(1f); var cables = new Mb(1f);
            for (int run = 0; run < 4; run++)
            {
                var a = new Vector3(THx0 + .3f, R + 2.6f, 14f + run * 4.5f); var bpt = new Vector3(43.8f, R + 2.6f, 14f + run * 4.5f);
                Vector3? prev = null;
                for (int i = 0; i <= 25; i++)
                {
                    float t = i / 25f;
                    var p = Vector3.Lerp(a, bpt, t) + Vector3.down * Mathf.Sin(t * Mathf.PI) * .6f;
                    if (prev.HasValue) cables.Box((prev.Value + p) * .5f, new Vector3(.014f, .014f, Vector3.Distance(prev.Value, p)), Quaternion.LookRotation(p - prev.Value));
                    bulbs.Blob(p - Vector3.up * .025f, Vector3.one * .038f, 6, 10);
                    prev = p;
                }
            }
            Merged(g, "Fairy lights", warmWindow, bulbs, false);
            Merged(g, "Light cables", iron, cables);
            var poles = new Mb(1f); for (int run = 0; run < 4; run++) { poles.Cylinder(new Vector3(THx0 + .3f, R, 14f + run * 4.5f), .03f, 2.7f, 6); poles.Cylinder(new Vector3(43.8f, R, 14f + run * 4.5f), .03f, 2.7f, 6); }
            Merged(g, "Light poles", iron, poles);
            PointLight(g, "Terrace light source", new Vector3(33f, R + 2.4f, 20f), new Color(1f, .8f, .55f), 2f, 12f, true);
            InteriorMarker(new Vector3(36f, R, 20f));
            Pickup("Roof_Medkit", PickupItemType.Medkit, new Vector3(38.5f, R + .9f, 28.6f));
        }

        static void TownhouseLights(Transform root)
        {
            PointLight(root, "Salon party light", new Vector3(26.8f, U - 1f, 22f), new Color(1f, .35f, .85f), 3.6f, 10f, true);
            PointLight(root, "Salon party light", new Vector3(26.8f, U - 1f, 16f), new Color(.4f, .6f, 1f), 2.6f, 8f);
            SpotLight(root, "DJ spot", new Vector3(26.8f, U - .5f, 27f), new Vector3(60, 180, 0), new Color(1f, .3f, .9f), 6f, 12f, 50f);
            SpotLight(root, "DJ spot", new Vector3(24f, U - .5f, 27f), new Vector3(60, 160, 0), new Color(.3f, .5f, 1f), 5f, 12f, 45f);
            PointLight(root, "Study lamp", new Vector3(43f, G + 2.6f, 17f), new Color(1f, .78f, .5f), 2f, 7f);
            // The facade lit up for the party: warm floods out in the forecourt washing up the limestone. Set back 2.4 m and
            // aimed at the first floor (hard against the wall they only grazed it and the house read black from the street).
            var fixtures = new Mb(1f);
            foreach (float x in new[] { 24.6f, 28.6f, 41.4f, 45.4f })
            {
                SpotLight(root, "Facade uplight", new Vector3(x, .35f, THz0 - 2.4f), new Vector3(-66, 0, 0), new Color(1f, .84f, .64f), 16f, 18f, 70f);
                fixtures.Box(new Vector3(x, L.SidewalkTop + .1f, THz0 - 2.45f), new Vector3(.3f, .2f, .24f), Quaternion.Euler(-30, 0, 0));
            }
            // And from across the sidewalk, floods clamped to the two street lights either side catch the upper storey.
            foreach (var (pole, aim) in new[] { (new Vector3(41.5f, 4.7f, 5.65f), new Vector3(37f, 7.6f, THz0)), (new Vector3(19.5f, 4.7f, 5.65f), new Vector3(28f, 7.6f, THz0)) })
            {
                var look = Quaternion.LookRotation(aim - pole);
                SpotLight(root, "Facade flood", pole, look.eulerAngles, new Color(1f, .88f, .72f), 26f, 22f, 46f);
                fixtures.Box(pole, new Vector3(.34f, .26f, .2f), look);
            }
            Merged(root, "Facade flood fixtures", black, fixtures);
            PointLight(root, "Dining light", new Vector3(43.4f, G + 3f, 22.4f), new Color(1f, .8f, .55f), 2.2f, 7f);
            PointLight(root, "Kitchen light", new Vector3(41.5f, G + 3.2f, 27.5f), new Color(.95f, .95f, 1f), 2.2f, 7f);
            PointLight(root, "Service stair light", new Vector3(46f, U + 2f, 27.5f), new Color(1f, .9f, .75f), 1.6f, 8f);
            PointLight(root, "Service stair light", new Vector3(46f, G + 2f, 27.5f), new Color(1f, .9f, .75f), 1.4f, 6f);
            PointLight(root, "VIP lounge light", new Vector3(28f, R - 1f, 17.5f), new Color(1f, .4f, .8f), 3f, 10f, true);
            PointLight(root, "VIP lounge light", new Vector3(34f, R - 1f, 20f), new Color(1f, .8f, .55f), 2f, 8f);
            PointLight(root, "Studio light", new Vector3(43f, R - 1f, 19f), new Color(.5f, .7f, 1f), 2.4f, 9f);
            PointLight(root, "Master suite light", new Vector3(26.5f, R - 1f, 26.5f), new Color(1f, .72f, .5f), 2.2f, 8f);
            PointLight(root, "Champagne room light", new Vector3(37.5f, R - 1f, 28f), new Color(1f, .6f, .4f), 2.2f, 9f);
            PointLight(root, "Landing light", new Vector3(34f, R - 1f, 24.5f), new Color(1f, .85f, .6f), 1.6f, 7f);
        }

        /// <summary>A rising steam plume (a particle system: soft puffs drifting up and fading).</summary>
        static void Steam(Transform parent, Vector3 at, Vector3 box, float rate, float lift = 1.1f, float size = 1.2f)
        {
            var go = new GameObject("Steam"); go.transform.SetParent(parent, false); go.transform.position = at;
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main; main.loop = true; main.startLifetime = new ParticleSystem.MinMaxCurve(2.8f, 4.2f); main.startSpeed = new ParticleSystem.MinMaxCurve(.25f, .6f);
            main.startSize = new ParticleSystem.MinMaxCurve(size * .6f, size * 1.3f); main.startColor = new Color(1f, 1f, 1f, .22f); main.maxParticles = 120; main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = -.05f * lift; main.startRotation = new ParticleSystem.MinMaxCurve(0f, 6.28f);
            var em = ps.emission; em.rateOverTime = rate;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = box;
            var vel = ps.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World; vel.x = new ParticleSystem.MinMaxCurve(.15f, .35f); vel.y = new ParticleSystem.MinMaxCurve(.3f * lift, .7f * lift); vel.z = new ParticleSystem.MinMaxCurve(-.05f, .1f);
            var sol = ps.sizeOverLifetime; sol.enabled = true; sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0, .6f, 1, 1.8f));
            var col = ps.colorOverLifetime; col.enabled = true;
            var grad = new Gradient(); grad.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) }, new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(.5f, .2f), new GradientAlphaKey(0, 1) });
            col.color = grad;
            var r = go.GetComponent<ParticleSystemRenderer>(); r.sharedMaterial = SteamMaterial(); r.renderMode = ParticleSystemRenderMode.Billboard; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        static Material steamMat;
        static Material SteamMaterial()
        {
            if (steamMat) return steamMat;
            string path = Mats + "/WP_Steam.mat";
            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            steamMat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!steamMat) { steamMat = new Material(shader); AssetDatabase.CreateAsset(steamMat, path); }
            steamMat.shader = shader;
            steamMat.SetTexture("_BaseMap", SoftDot());
            steamMat.SetColor("_BaseColor", new Color(.85f, .87f, .9f, 1f));
            steamMat.SetFloat("_Surface", 1); steamMat.SetFloat("_Blend", 0);
            steamMat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha); steamMat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            steamMat.SetFloat("_ZWrite", 0); steamMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); steamMat.renderQueue = 3000;
            EditorUtility.SetDirty(steamMat);
            return steamMat;
        }

        /// <summary>A soft round puff texture (64 px), saved once under Generated.</summary>
        static Texture2D SoftDot()
        {
            string path = AssetRoot + "/Generated/WP_SoftPuff.png";
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (tex) return tex;
            var t = new Texture2D(64, 64, TextureFormat.RGBA32, false);
            for (int y = 0; y < 64; y++) for (int x = 0; x < 64; x++)
            {
                float d = new Vector2(x - 31.5f, y - 31.5f).magnitude / 31.5f;
                float a = Mathf.Clamp01(1f - d); a = a * a * (3f - 2f * a);
                t.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
            t.Apply();
            System.IO.File.WriteAllBytes(path, t.EncodeToPNG());
            Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(path);
            if (AssetImporter.GetAtPath(path) is TextureImporter ti) { ti.alphaIsTransparency = true; ti.wrapMode = TextureWrapMode.Clamp; ti.SaveAndReimport(); }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
    }
}
#endif
