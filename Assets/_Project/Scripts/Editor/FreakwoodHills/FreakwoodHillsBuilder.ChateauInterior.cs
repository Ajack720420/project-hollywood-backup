#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using ProjectHollywood.Editor.Expansion;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using UnityEngine;
using UnityEngine.Rendering;
using L = ProjectHollywood.Gameplay.FreakwoodHillsLayout;

namespace ProjectHollywood.Editor.FreakwoodHills
{
    // Inside the château, laid out for chases with loops on both floors (château-local coordinates):
    //   Ground: the grand hall (double height under the giant window, with twin stairs up its side walls to a gallery over the
    //   vestibule and the front door); each wing a corridor (z 11.2..13.5) from the hall to the side door, the garden room
    //   south of it (the salon east, the ballroom west) and a front room north (the dining room east, the library west);
    //   each end pavilion the kitchen (east) or the bar (west) and a service stair.
    //   Upper: the gallery and the wing corridors again; the master suite and the studio east with the spa, the guest suite and
    //   the dressing room west with the cinema; the service stairs come up beside the corridors.
    // So a chase can go round: hall -> grand stair -> gallery -> corridor -> service stair -> corridor -> hall, on either side,
    // or out of any garden door and back in by another.
    public static partial class FreakwoodHillsBuilder
    {
        const float CorrS = 11.1f, CorrN = 13.6f;   // corridor walls' centrelines (clear 11.2..13.5)

        static void ChateauInterior()
        {
            var set = new GeoSet(2.4f);
            var boxes = new List<(Vector3, Vector3, Quaternion)>();
            var root = Group(interiorRoot, "Chateau interior");
            FloorsAndCeilings(set, boxes);
            BearingWalls(set, boxes);
            CorridorWalls(set, boxes);
            GrandStairs(set, boxes);
            StairSpandrels(set);
            foreach (int s in new[] { -1, 1 }) ServiceStair(set, boxes, s);
            Rooms(set, boxes, root);
            Emit(set, root, "Chateau interior");
            Colliders(root, "Chateau interior", boxes);
            ChateauGameplay(root);
            ChateauLights(root);
        }

        // ---------------------------------------------------------------- floors

        static void FloorsAndCeilings(GeoSet set, List<(Vector3, Vector3, Quaternion)> boxes)
        {
            float f = Ffl + .015f;
            void Floor(Material m, float x0, float z0, float x1, float z1, float y) => set[m].Quad(C(x0, y, z0), C(x1, y, z0), C(x1, y, z1), C(x0, y, z1), Vector3.up);
            void Ceil(float x0, float z0, float x1, float z1, float y) => set[ceiling].Quad(C(x0, y, z0), C(x1, y, z0), C(x1, y, z1), C(x0, y, z1), Vector3.down);
            // Ground floor: marble in the hall, the corridors and the kitchen; oak parquet in the rooms.
            Floor(marbleFloor, -7f, -2f, 7f, 22f, f);
            foreach (int s in new[] { -1, 1 })
            {
                float a = s * 7.5f, b = s * 24.5f;
                Floor(marbleFloor, Mathf.Min(a, b), CorrS + .1f, Mathf.Max(a, b), CorrN - .1f, f);
                Floor(oak, Mathf.Min(s * 7.5f, s * 18f), .5f, Mathf.Max(s * 7.5f, s * 18f), CorrS - .1f, f);
                Floor(oak, Mathf.Min(s * 7.5f, s * 18f), CorrN + .1f, Mathf.Max(s * 7.5f, s * 18f), 19.5f, f);
                Floor(s > 0 ? marbleFloor : oak, Mathf.Min(s * 18.5f, s * 24.5f), -.5f, Mathf.Max(s * 18.5f, s * 24.5f), CorrS - .1f, f);
                Floor(marbleFloor, Mathf.Min(s * 18.5f, s * 24.5f), CorrN + .1f, Mathf.Max(s * 18.5f, s * 24.5f), 20.5f, f);
            }
            // The upper floor: a slab over everything but the hall's double-height part and the service stairs' wells.
            float slabTop = Upper, slab = .22f;
            void Slab(float x0, float z0, float x1, float z1, Material finish)
            {
                boxes.Add((C((x0 + x1) * .5f, slabTop - slab * .5f, (z0 + z1) * .5f), new Vector3(x1 - x0, slab, z1 - z0), Quaternion.identity));
                Floor(finish, x0, z0, x1, z1, slabTop + .01f);
                Ceil(x0, z0, x1, z1, slabTop - slab);
                // The slab's edge where it is open (the gallery, the stair wells).
                set[trim].Span(C(x0, slabTop - slab, z0), C(x1, slabTop, z1), false, false);
            }
            Slab(-7f, CorrS + .1f, 7f, 22f, marbleFloor);                       // the gallery over the vestibule
            foreach (int s in new[] { -1, 1 })
            {
                float a = s * 7f, b = s * 18.5f, c = s * 24.5f;
                Slab(Mathf.Min(a, b), .25f, Mathf.Max(a, b), 19.75f, carpet);
                Slab(Mathf.Min(b, c), -.75f, Mathf.Max(b, c), CorrN + .5f, s > 0 ? marbleFloor : carpet);
            }
            // Ceilings over the upper floor (and the hall), with collision so the indoor light probe finds a roof over the rooms.
            foreach (var (x0, z0, x1, z1) in new[] { (-7f, -2f, 7f, 22f), (-24.5f, -.5f, -7f, 20.5f), (7f, -.5f, 24.5f, 20.5f) })
            {
                Ceil(x0, z0, x1, z1, EaveWall - .25f);
                boxes.Add((C((x0 + x1) * .5f, EaveWall - .15f, (z0 + z1) * .5f), new Vector3(x1 - x0, .2f, z1 - z0), Quaternion.identity));
            }
            // A coffered band round the hall's ceiling and a ceiling rose for the chandelier.
            // Walked clockwise, so the cove stands out into the room.
            set[trim].Extrude(new[] { C(-7f, EaveWall - .55f, -2f), C(-7f, EaveWall - .55f, 22f), C(7f, EaveWall - .55f, 22f), C(7f, EaveWall - .55f, -2f) }, new[] { new Vector2(0f, 0f), new Vector2(.04f, .02f), new Vector2(.12f, .12f), new Vector2(.3f, .26f), new Vector2(.3f, .3f), new Vector2(0f, .3f) }, true);
            set[gold].Lathe(C(0f, EaveWall - .55f, 5f), new[] { new Vector2(.9f, 0f), new Vector2(.7f, .2f), new Vector2(0f, .3f) }, 16, false, true);
        }

        // ---------------------------------------------------------------- walls

        static void Partition(GeoSet set, List<(Vector3, Vector3, Quaternion)> boxes, Vector2 a, Vector2 b, float y0, float y1, float t, params Geo.Opening[] openings)
        {
            Geo.Wall(set[plaster], set[plaster], C(a.x, 0, a.y), C(b.x, 0, b.y), y0, y1, t, openings, boxes, 10);
            // Skirting, a painted panel and a dado rail on both sides.
            var panel = Mat("Wainscot", new Color(.86f, .84f, .79f), .35f);
            var d = (b - a).normalized; var n = new Vector3(-d.y, 0, d.x);
            float len = (b - a).magnitude;
            var mid = C((a.x + b.x) * .5f, y0 + .07f, (a.y + b.y) * .5f);
            var rot = Quaternion.LookRotation(n);
            foreach (int s in new[] { -1, 1 })
            {
                // Broken at the openings that reach the floor.
                float cursor = 0f;
                foreach (var o in openings.Where(o => o.sill <= y0 + .05f).OrderBy(o => o.u0).Append(Geo.Opening.Square(len, len, y0, y0)))
                {
                    if (o.u0 - cursor > .05f)
                    {
                        var at = C(a.x, 0, a.y) + new Vector3(d.x, 0, d.y) * ((cursor + o.u0) * .5f);
                        set[panel].Box(at + Vector3.up * (y0 + .55f) + n * s * (t * .5f + .008f), new Vector3(o.u0 - cursor, 1.1f, .016f), rot);
                        set[whitePaint].Box(at + Vector3.up * (y0 + .07f) + n * s * (t * .5f + .018f), new Vector3(o.u0 - cursor, .14f, .036f), rot);
                        set[whitePaint].Box(at + Vector3.up * (y0 + 1.12f) + n * s * (t * .5f + .018f), new Vector3(o.u0 - cursor, .05f, .036f), rot);
                    }
                    cursor = o.u1;
                }
            }
            // A cove cornice under the ceiling on both faces, each walked so the moulding stands out into its own room.
            foreach (int s in new[] { -1, 1 })
            {
                var face = n * s;
                var p0 = C(a.x, y1 - .2f, a.y) + face * (t * .5f); var p1 = C(b.x, y1 - .2f, b.y) + face * (t * .5f);
                if (Vector3.Dot(p1 - p0, new Vector3(-face.z, 0f, face.x)) < 0f) { var swap = p0; p0 = p1; p1 = swap; }
                set[whitePaint].Extrude(new[] { p0, p1 }, CoveCornice, false, true);
            }
        }

        static readonly Vector2[] CoveCornice =
        {
            new Vector2(0f, 0f), new Vector2(.025f, 0f), new Vector2(.045f, .03f), new Vector2(.1f, .09f), new Vector2(.15f, .15f), new Vector2(.17f, .2f), new Vector2(0f, .2f),
        };

        /// <summary>An opening along a partition from (x or z) c0 to c1, given the partition's start coordinate.</summary>
        static Geo.Opening Through(float start, float c0, float c1, float y0, float head, bool arched = false) =>
            arched ? Geo.Opening.Arch(Mathf.Min(Mathf.Abs(c0 - start), Mathf.Abs(c1 - start)), Mathf.Max(Mathf.Abs(c0 - start), Mathf.Abs(c1 - start)), y0, head)
                   : Geo.Opening.Square(Mathf.Min(Mathf.Abs(c0 - start), Mathf.Abs(c1 - start)), Mathf.Max(Mathf.Abs(c0 - start), Mathf.Abs(c1 - start)), y0, head);

        static void BearingWalls(GeoSet set, List<(Vector3, Vector3, Quaternion)> boxes)
        {
            foreach (int s in new[] { -1, 1 })
            {
                // The hall's side walls (x = 7.25), both floors: the corridor arches.
                float x = s * 7.25f;
                Partition(set, boxes, new Vector2(x, .25f), new Vector2(x, 19.75f), Ffl, Upper - .22f, .5f, Through(.25f, CorrS + .1f, CorrN - .1f, Ffl, Ffl + 2.6f, true));
                Partition(set, boxes, new Vector2(x, .25f), new Vector2(x, 19.75f), Upper, EaveWall - .25f, .5f, Through(.25f, CorrS + .1f, CorrN - .1f, Upper, Upper + 2.2f, true));
                // The wings' end walls against the pavilions (x = 18.25): the corridor, and a door between the garden rooms.
                x = s * 18.25f;
                Partition(set, boxes, new Vector2(x, .25f), new Vector2(x, 19.75f), Ffl, Upper - .22f, .5f,
                    Through(.25f, CorrS + .1f, CorrN - .1f, Ffl, Ffl + 2.6f, true), Through(.25f, 3f, s > 0 ? 4.4f : 6f, Ffl, Ffl + 2.5f));
                Partition(set, boxes, new Vector2(x, .25f), new Vector2(x, 19.75f), Upper, EaveWall - .25f, .5f,
                    Through(.25f, CorrS + .1f, CorrN - .1f, Upper, Upper + 2.2f, true), Through(.25f, 3f, 4.4f, Upper, Upper + 2.3f));
            }
        }

        static void CorridorWalls(GeoSet set, List<(Vector3, Vector3, Quaternion)> boxes)
        {
            foreach (int s in new[] { -1, 1 })
            {
                foreach (var (y0, y1, upper) in new[] { (Ffl, Upper - .22f, false), (Upper, EaveWall - .25f, true) })
                {
                    float h = upper ? Upper + 2.3f : Ffl + 2.5f;
                    // Wing part (x 7.5..18): the garden room's door and the front room's door.
                    float w0 = s * 7.5f, w1 = s * 18f;
                    var garden = upper ? Through(w0, s * 12.05f, s * 13.45f, y0, h) : s > 0 ? Through(w0, s * 12.05f, s * 13.45f, y0, h) : Through(w0, s * 11.6f, s * 14f, y0, Ffl + 2.8f, false);
                    Partition(set, boxes, new Vector2(w0, CorrS), new Vector2(w1, CorrS), y0, y1, .2f, garden);
                    Partition(set, boxes, new Vector2(w0, CorrN), new Vector2(w1, CorrN), y0, y1, .2f, Through(w0, s * 12.05f, s * 13.45f, y0, h));
                    // Pavilion part (x 18.5..24.5): the kitchen/bar/spa/cinema door, and the stair hall's wide opening.
                    float p0 = s * 18.5f, p1 = s * 24.5f;
                    Partition(set, boxes, new Vector2(p0, CorrS), new Vector2(p1, CorrS), y0, y1, .2f, Through(p0, s * 20.8f, s * 22.2f, y0, h));
                    Partition(set, boxes, new Vector2(p0, CorrN), new Vector2(p1, CorrN), y0, y1, .2f, Through(p0, s * 19f, s * 24f, y0, upper ? Upper + 2.6f : Ffl + 2.9f));
                }
            }
        }

        // ---------------------------------------------------------------- stairs

        // The grand hall's twin stairs: up each side wall from the garden end, 15 risers, a landing, 15 more to the gallery's edge
        // (5 m in 11.2 m); solid stone under them, a turned balustrade on the open side.
        static void GrandStairs(GeoSet set, List<(Vector3, Vector3, Quaternion)> boxes)
        {
            const int perFlight = 15; const float tread = .34f, landing = 1f;
            float rise = (Upper - Ffl) / (perFlight * 2);
            foreach (int s in new[] { -1, 1 })
            {
                float x0 = s * 4.8f, x1 = s * 7f, xc = (x0 + x1) * .5f, w = Mathf.Abs(x1 - x0);
                float z = 0f, y = Ffl;
                var railFoot = new List<Vector3>();
                for (int i = 0; i < perFlight * 2; i++)
                {
                    if (i == perFlight)
                    {
                        // The landing.
                        set[marbleFloor].Bevel(C(xc, (Ffl + y) * .5f, z + landing * .5f), new Vector3(w, y - Ffl, landing), Quaternion.identity, .01f);
                        boxes.Add((C(xc, (Ffl + y) * .5f, z + landing * .5f), new Vector3(w, y - Ffl, landing), Quaternion.identity));
                        railFoot.Add(C(x0, y, z + landing * .5f));
                        z += landing;
                    }
                    y += rise;
                    var c = C(xc, (Ffl + y) * .5f, z + tread * .5f);
                    set[marbleFloor].Bevel(c, new Vector3(w, y - Ffl, tread + .01f), Quaternion.identity, .008f);
                    boxes.Add((c, new Vector3(w, y - Ffl, tread), Quaternion.identity));
                    // A turned baluster on every tread, by the open edge.
                    Baluster(set[trim], C(x0 + s * .08f, y, z + tread * .5f), .82f);
                    z += tread;
                }
                // The handrail in two sloped runs and the newel posts.
                foreach (var (za, ya, zb, yb) in new[] { (0f, Ffl, perFlight * tread, Ffl + perFlight * rise), (perFlight * tread + landing, Ffl + perFlight * rise, perFlight * tread * 2 + landing, Upper) })
                {
                    var a = C(x0 + s * .08f, ya + .95f, za); var b = C(x0 + s * .08f, yb + .95f, zb);
                    var d = b - a;
                    set[doorWood].Bevel((a + b) * .5f, new Vector3(.09f, .08f, d.magnitude), Quaternion.LookRotation(d.normalized), .02f);
                }
                foreach (var (zz, yy) in new[] { (0f, Ffl), (perFlight * tread, Ffl + perFlight * rise), (perFlight * tread + landing, Ffl + perFlight * rise) })
                {
                    set[trim].Bevel(C(x0 + s * .08f, yy + .6f, zz + .1f), new Vector3(.22f, 1.2f, .22f), Quaternion.identity, .02f);
                    Urn(set[gold], C(x0 + s * .08f, yy + 1.2f, zz + .1f), .35f);
                }
                // Collision along the open side (the rail), so nobody steps off the flight sideways halfway up.
                float run = perFlight * tread * 2 + landing;
                boxes.Add((C(x0 + s * .08f, Ffl + (Upper - Ffl) * .5f + .5f, run * .5f), new Vector3(.1f, Upper - Ffl + 1f, run - 1.2f), Quaternion.identity));
            }
            // The gallery's balustrade over the hall, between the stairs' tops.
            Balustrade(set, C(-4.8f, 0, CorrS + .12f), C(4.8f, 0, CorrS + .12f), Upper, 1f, boxes, 3.2f);
        }

        // A U-shaped service stair in each end pavilion's front corner: up the hall side of the stair well to a half landing,
        // back along the outer wall to the upper floor beside the corridor. Solid underneath; a closet in the well between.
        static void ServiceStair(GeoSet set, List<(Vector3, Vector3, Quaternion)> boxes, int s)
        {
            const int perFlight = 15; const float tread = .3f;
            float rise = (Upper - Ffl) / (perFlight * 2);
            float fa0 = s * 18.7f, fa1 = s * 20.5f, fb0 = s * 22.5f, fb1 = s * 24.3f;
            float z0 = 14.1f, zl = z0 + perFlight * tread;   // flight one's foot, the landing's front edge (18.6)
            float y = Ffl;
            for (int i = 0; i < perFlight; i++)
            {
                y += rise;
                var c = C((fa0 + fa1) * .5f, (Ffl + y) * .5f, z0 + tread * (i + .5f));
                set[marbleFloor].Bevel(c, new Vector3(Mathf.Abs(fa1 - fa0), y - Ffl, tread + .01f), Quaternion.identity, .006f);
                boxes.Add((c, new Vector3(Mathf.Abs(fa1 - fa0), y - Ffl, tread), Quaternion.identity));
            }
            float yl = y;
            var lc = C((fa0 + fb1) * .5f, (Ffl + yl) * .5f, (zl + 20.5f) * .5f);
            set[marbleFloor].Bevel(lc, new Vector3(Mathf.Abs(fb1 - fa0), yl - Ffl, 20.5f - zl), Quaternion.identity, .01f);
            boxes.Add((lc, new Vector3(Mathf.Abs(fb1 - fa0), yl - Ffl, 20.5f - zl), Quaternion.identity));
            for (int i = 0; i < perFlight; i++)
            {
                y += rise;
                var c = C((fb0 + fb1) * .5f, (Ffl + y) * .5f, zl - tread * (i + .5f));
                set[marbleFloor].Bevel(c, new Vector3(Mathf.Abs(fb1 - fb0), y - Ffl, tread + .01f), Quaternion.identity, .006f);
                boxes.Add((c, new Vector3(Mathf.Abs(fb1 - fb0), y - Ffl, tread), Quaternion.identity));
            }
            // The well between the flights is a closet under the stairs, up to the landing.
            float wx0 = s * 20.5f, wx1 = s * 22.5f;
            set[plaster].Span(C(Mathf.Min(wx0, wx1), Ffl, z0 + 1.3f), C(Mathf.Max(wx0, wx1), yl, zl), true, false);
            boxes.Add((C((wx0 + wx1) * .5f, (Ffl + yl) * .5f, (z0 + 1.3f + zl) * .5f), new Vector3(2f, yl - Ffl, zl - z0 - 1.3f), Quaternion.identity));
            var closet = Hide(s > 0 ? "Chateau east stair cupboard" : "Chateau west stair cupboard", C((wx0 + wx1) * .5f, Ffl, z0 + 1.3f), 180f, 1.0f, new Vector3(1.6f, 2.1f, 1.2f));
            set[doorWood].Bevel(C((wx0 + wx1) * .5f, Ffl + 1.05f, z0 + 1.28f), new Vector3(1.3f, 2.1f, .05f), Quaternion.identity, .01f);
            // The upper floor's rail round the well (beside flight two's top).
            Balustrade(set, C(fa0 - s * .1f, 0, z0), C(fb0, 0, z0), Upper, 1f, boxes, 3f, false);
            foreach (float x in new[] { fa1 + s * .05f, fb0 - s * .05f })
                boxes.Add((C(x, (Ffl + yl) * .5f + .6f, (z0 + zl) * .5f), new Vector3(.08f, yl - Ffl + 1.2f, zl - z0), Quaternion.identity));
        }

        // ---------------------------------------------------------------- rooms and furniture

        static void Rooms(GeoSet set, List<(Vector3, Vector3, Quaternion)> boxes, Transform root)
        {
            var velvet = Mat("RoseVelvet", new Color(.62f, .16f, .22f), .3f);
            var ivory = Mat("IvoryUpholstery", new Color(.9f, .87f, .8f), .25f);
            var blackLacquer = Mat("BlackLacquer", new Color(.02f, .02f, .025f), .65f, .1f);
            var marbleTop = trim;
            void Solid(Material m, Vector3 c, Vector3 size, float chamfer = .03f, float yaw = 0f)
            {
                set[m].Bevel(c, size, Quaternion.Euler(0, yaw, 0), chamfer);
                boxes.Add((c, size, Quaternion.Euler(0, yaw, 0)));
            }
            void Sofa(Vector3 c, float length, float yaw, Material m)
            {
                var r = Quaternion.Euler(0, yaw, 0);
                Solid(m, c + Vector3.up * .22f, new Vector3(length, .44f, .95f), .06f, yaw);
                set[m].Bevel(c + r * new Vector3(0, .62f, .38f), new Vector3(length, .5f, .22f), r, .06f);
                foreach (int k in new[] { -1, 1 }) set[m].Bevel(c + r * new Vector3(k * (length * .5f - .1f), .52f, 0), new Vector3(.2f, .32f, .95f), r, .05f);
            }
            void Table(Vector3 c, Vector3 size, Material top, Material legs, float yaw = 0f)
            {
                var r = Quaternion.Euler(0, yaw, 0);
                Solid(top, c + Vector3.up * (size.y - .03f), new Vector3(size.x, .06f, size.z), .01f, yaw);
                foreach (int a in new[] { -1, 1 }) foreach (int b in new[] { -1, 1 })
                    set[legs].Box(c + r * new Vector3(a * (size.x * .5f - .08f), (size.y - .06f) * .5f, b * (size.z * .5f - .08f)), new Vector3(.06f, size.y - .06f, .06f), r);
            }

            // The grand hall: a round marble table under the chandelier, benches by the walls.
            set[marbleTop].Lathe(C(0f, Ffl, 5f), new[] { new Vector2(.5f, 0f), new Vector2(.3f, .15f), new Vector2(.22f, .7f), new Vector2(1.1f, .74f), new Vector2(1.1f, .82f), new Vector2(0f, .82f) }, 20, false, false);
            boxes.Add((C(0f, Ffl + .41f, 5f), new Vector3(1.6f, .82f, 1.6f), Quaternion.identity));
            Chandelier(set, C(0f, EaveWall - .6f, 5f), 1.3f, 3.4f);
            Chandelier(set, C(0f, Upper - .25f, 17f), .7f, 1.1f);

            // The salon (east garden room): sofas round a low table, a grand piano by the window.
            Sofa(C(13f, Ffl, 3.2f), 3f, 0f, ivory); Sofa(C(13f, Ffl, 8.2f), 3f, 180f, ivory);
            Table(C(13f, Ffl, 5.7f), new Vector3(1.6f, .42f, .9f), marbleTop, gold);
            set[blackLacquer].Bevel(C(9.6f, Ffl + .85f, 7.6f), new Vector3(1.55f, .3f, 2.1f), Quaternion.identity, .1f);
            boxes.Add((C(9.6f, Ffl + .5f, 7.6f), new Vector3(1.55f, 1f, 2.1f), Quaternion.identity));
            foreach (var (a, b) in new[] { (-.6f, -.85f), (.6f, -.85f), (0f, .85f) }) set[blackLacquer].Box(C(9.6f + a, Ffl + .35f, 7.6f + b), new Vector3(.1f, .7f, .1f));
            // The piano's lid propped open, its keys, and a bench.
            set[blackLacquer].Bevel(C(9.05f, Ffl + 1.42f, 7.75f), new Vector3(1.5f, .03f, 1.8f), Quaternion.Euler(0f, 0f, 32f), .01f);
            set[blackLacquer].Box(C(9.95f, Ffl + 1.25f, 7.75f), new Vector3(.02f, .55f, .02f));
            set[whitePaint].Box(C(9.6f, Ffl + 1.015f, 6.65f), new Vector3(1.3f, .03f, .16f));
            for (int k = 0; k < 18; k++) if (k % 7 != 2 && k % 7 != 6) set[blackPaint].Box(C(9.6f + (k - 8.5f) * .07f, Ffl + 1.035f, 6.69f), new Vector3(.035f, .02f, .09f));
            Solid(blackLacquer, C(9.6f, Ffl + .25f, 6f), new Vector3(.8f, .5f, .32f), .02f);
            // The dining room: a long table with chairs, a sideboard.
            Table(C(12.75f, Ffl, 16.6f), new Vector3(1.3f, .76f, 5.2f), doorWood, doorWood, 90f);
            for (int i = -2; i <= 2; i++) foreach (int k in new[] { -1, 1 })
                {
                    var c = C(12.75f + i * 1.0f, Ffl, 16.6f + k * .95f);
                    set[velvet].Bevel(c + Vector3.up * .45f, new Vector3(.48f, .08f, .48f), Quaternion.identity, .02f);
                    set[doorWood].Box(c + Vector3.up * .78f + new Vector3(0, 0, k * .22f), new Vector3(.46f, .6f, .05f));
                    boxes.Add((c + Vector3.up * .45f, new Vector3(.48f, .9f, .48f), Quaternion.identity));
                }
            Solid(doorWood, C(12.75f, Ffl + .45f, 19.2f), new Vector3(3f, .9f, .5f));
            // The kitchen: an island and counters along the walls.
            var kitchenBlue = Mat("KitchenBlue", new Color(.09f, .13f, .2f), .45f);
            Counter(set, boxes, C(21.5f, Ffl, 5f), new Vector3(1.4f, .92f, 4.2f), kitchenBlue, marbleTop, brass);
            Counter(set, boxes, C(24.2f, Ffl, 5f), new Vector3(.6f, .92f, 7f), kitchenBlue, marbleTop, brass);
            Counter(set, boxes, C(21.5f, Ffl, -.2f), new Vector3(5.4f, .92f, .6f), kitchenBlue, marbleTop, brass);
            var pantry = Hide("Chateau kitchen pantry", C(19.1f, Ffl, 9.6f), 90f, 1.05f, new Vector3(1.3f, 2.1f, 1.1f));
            set[whitePaint].Bevel(C(19.1f, Ffl + 1.1f, 9.6f), new Vector3(.6f, 2.2f, 1.3f), Quaternion.identity, .02f);
            boxes.Add((C(19.1f, Ffl + 1.1f, 9.6f), new Vector3(.6f, 2.2f, 1.3f), Quaternion.identity));

            // The ballroom (west garden room): a DJ booth, a sunken dance floor look, speaker stacks.
            set[blackLacquer].Box(C(-13f, Ffl + .02f, 5.5f), new Vector3(6f, .02f, 6f));
            Solid(blackLacquer, C(-8.4f, Ffl + .55f, 5.5f), new Vector3(.9f, 1.1f, 2.8f), .04f);
            foreach (int k in new[] { -1, 1 }) Solid(blackLacquer, C(-8.1f, Ffl + .9f, 5.5f + k * 2.4f), new Vector3(.8f, 1.8f, .9f), .04f);
            // The library: shelves along the walls, the desk, the deal table in front of it (MapLandmarks), and the bookcase
            // that swings open (a hiding spot).
            var shelfMat = Mat("LibraryShelves", new Color(.24f, .15f, .09f), .45f);
            Solid(shelfMat, C(-12.75f, Ffl + 1.6f, 19.2f), new Vector3(9.6f, 3.2f, .5f), .02f);
            Solid(shelfMat, C(-17.7f, Ffl + 1.6f, 16.6f), new Vector3(.5f, 3.2f, 5f), .02f);
            boxes.Add((C(-15.5f, Ffl + .4f, 16.8f), new Vector3(2f, .8f, 1f), Quaternion.identity));   // the desk (ChateauDecor dresses it)
            var bookcase = Hide("Chateau library bookcase", C(-8.25f, Ffl, 17.4f), 270f, 1.0f, new Vector3(1.4f, 2.2f, 1.1f));
            set[shelfMat].Bevel(C(-7.95f, Ffl + 1.2f, 17.4f), new Vector3(.4f, 2.4f, 1.3f), Quaternion.identity, .02f);
            boxes.Add((C(-7.95f, Ffl + 1.2f, 17.4f), new Vector3(.4f, 2.4f, 1.3f), Quaternion.identity));
            // The bar (west pavilion): a long counter and stools, a back bar.
            Counter(set, boxes, C(-21.5f, Ffl, 6f), new Vector3(4.5f, 1.1f, .7f), Mat("BarFront", new Color(.16f, .09f, .06f), .45f), blackLacquer, gold);
            Solid(shelfMat, C(-21.5f, Ffl + 1.2f, 9.6f), new Vector3(5f, 2.4f, .5f), .02f);
            for (int i = -2; i <= 2; i++)
            {
                var stool = C(-21.5f + i * .85f, Ffl, 5.2f);
                set[iron].Lathe(stool, new[] { new Vector2(.2f, 0f), new Vector2(.2f, .02f), new Vector2(.035f, .05f), new Vector2(.035f, .68f) }, 10, false, false);
                set[velvet].Lathe(stool + Vector3.up * .68f, new[] { new Vector2(.05f, 0f), new Vector2(.19f, .02f), new Vector2(.21f, .06f), new Vector2(.18f, .1f), new Vector2(0f, .12f) }, 12, false, false);
            }

            // Upstairs. The master suite: the bed, the walk-in wardrobe (hiding spot), a chaise.
            Solid(ivory, C(13f, Upper + .3f, 3f), new Vector3(2.4f, .6f, 2.3f), .08f);
            set[velvet].Bevel(C(13f, Upper + 1.1f, 1.95f), new Vector3(2.6f, 1.6f, .2f), Quaternion.identity, .06f);
            var wardrobe = Hide("Chateau master wardrobe", C(17.4f, Upper, 8.8f), 270f, 1.05f, new Vector3(1.3f, 2.1f, 1.1f));
            Solid(whitePaint, C(17.65f, Upper + 1.15f, 8.8f), new Vector3(.6f, 2.3f, 1.5f), .02f);
            set[gold].Box(C(17.33f, Upper + 1.1f, 8.6f), new Vector3(.03f, .4f, .03f)); set[gold].Box(C(17.33f, Upper + 1.1f, 9f), new Vector3(.03f, .4f, .03f));
            // The studio: the mixing desk and the vocal booth.
            Solid(blackLacquer, C(12.75f, Upper + .45f, 16.2f), new Vector3(3.2f, .9f, 1.1f), .03f);
            Solid(Mat("StudioFoam", new Color(.08f, .08f, .1f), .05f), C(16.5f, Upper + 1.2f, 18.2f), new Vector3(2f, 2.4f, .2f), .02f);
            // The spa: a sunken tub look and a vanity.
            Solid(marbleTop, C(21.5f, Upper + .3f, 4f), new Vector3(2.6f, .6f, 1.6f), .1f);
            Solid(marbleTop, C(24.1f, Upper + .45f, 8f), new Vector3(.7f, .9f, 2.4f), .02f);
            // The guest suite: bed and an armoire (hiding spot).
            Solid(ivory, C(-13f, Upper + .3f, 3f), new Vector3(2.2f, .6f, 2.2f), .08f);
            var armoire = Hide("Chateau guest armoire", C(-8.05f, Upper, 8.6f), 270f, 1.05f, new Vector3(1.3f, 2.1f, 1.1f));
            Solid(doorWood, C(-7.8f, Upper + 1.15f, 8.6f), new Vector3(.6f, 2.3f, 1.4f), .02f);
            // The dressing room: racks down the middle (cover), a trophy cabinet, the helmet's plinth (on the floor, its shell came
            // down through the library's ceiling).
            Solid(blackLacquer, C(-15.5f, Upper + .45f, 18.4f), new Vector3(.6f, .9f, .6f), .02f);
            Solid(gold, C(-12.75f, Upper + .9f, 16.6f), new Vector3(4f, 1.8f, .4f), .02f);
            // The cinema: rows of recliners and the screen with its curtain (a hiding spot behind it).
            for (int row = 0; row < 3; row++)
                Solid(velvet, C(-21.5f, Upper + .35f, 3.2f + row * 2.2f), new Vector3(3.4f, .7f, .9f), .08f);
            set[Mat("CinemaScreen", new Color(.9f, .9f, .92f), .1f)].Box(C(-21.5f, Upper + 2f, -.35f), new Vector3(4.8f, 2.6f, .04f));
            var curtain = Hide("Chateau cinema curtain", C(-23.6f, Upper, .4f), 90f, 1.0f, new Vector3(1.3f, 2.1f, 1.1f));
            set[velvet].Bevel(C(-23.9f, Upper + 1.5f, .4f), new Vector3(.25f, 3f, 1.4f), Quaternion.identity, .05f);
            boxes.Add((C(-24.1f, Upper + 1.5f, .4f), new Vector3(.2f, 3f, 1.4f), Quaternion.identity));
            ChateauDecor(set, boxes, root);
        }

        /// <summary>A crystal chandelier: a gilded frame of rings and arms, prisms in glowing glass.</summary>
        static void Chandelier(GeoSet set, Vector3 top, float radius, float drop)
        {
            var crystal = Mat("ChandelierCrystal", new Color(1f, .96f, .88f), .9f, 0f, null, null, new Color(1.8f, 1.5f, 1.05f));
            set[gold].Box(top - Vector3.up * (drop * .3f), new Vector3(.04f, drop * .6f, .04f));
            for (int ring = 0; ring < 3; ring++)
            {
                float r = radius * (1f - ring * .3f), y = -drop * (.6f + ring * .14f);
                int arms = 10 - ring * 2;
                for (int i = 0; i < arms; i++)
                {
                    float a = i * Mathf.PI * 2f / arms + ring * .3f;
                    var p = top + new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r);
                    set[gold].Box((top + Vector3.up * y + p) * .5f, new Vector3(.03f, .03f, r), Quaternion.LookRotation(new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a))));
                    set[crystal].Lathe(p, new[] { new Vector2(.05f, 0f), new Vector2(.07f, .08f), new Vector2(.02f, .2f), new Vector2(0f, .22f) }, 6, false, true);
                    set[crystal].Lathe(p - Vector3.up * .28f, new[] { new Vector2(0f, 0f), new Vector2(.04f, .1f), new Vector2(0f, .22f) }, 4, false, false);
                }
            }
            set[crystal].Lathe(top - Vector3.up * drop, new[] { new Vector2(0f, 0f), new Vector2(.25f, .3f), new Vector2(.35f, .7f), new Vector2(0f, .9f) }, 12, false, false);
        }

        // ---------------------------------------------------------------- doors, hiding spots, receipts, supplies, spawns

        static void ChateauGameplay(Transform root)
        {
            // Interior doors on the rooms people go to ground in: the dining room, the library, the kitchen, and upstairs the
            // master suite, the studio, the spa, the guest suite, the dressing room, the cinema. The corridors' other openings
            // stay open (they are the loops).
            foreach (int s in new[] { -1, 1 })
            {
                foreach (var (y, upper) in new[] { (Ffl, false), (Upper, true) })
                {
                    float h = upper ? 2.3f : 2.5f;
                    // Front room off the corridor's north wall.
                    Door(InteriorDoorName(s, upper, "front"), C(s * 12.05f, y, CorrN), new Vector3(s, 0, 0), 1.4f, h, Vector3.forward, false);
                    // Pavilion room off the corridor's south wall.
                    Door(InteriorDoorName(s, upper, "pavilion"), C(s * 20.8f, y, CorrS), new Vector3(s, 0, 0), 1.4f, h, Vector3.back, false);
                    // Garden room upstairs (the suites).
                    if (upper) Door(InteriorDoorName(s, true, "garden"), C(s * 12.05f, y, CorrS), new Vector3(s, 0, 0), 1.4f, h, Vector3.back, false);
                }
            }
            // Receipts: the rooms off the corridors (the match uses up to sixteen interiors on the whole map).
            foreach (var p in new[] { C(13f, Ffl, 9.6f), C(15.5f, Ffl, 18.6f), C(-15.8f, Ffl, 15.2f), C(21.5f, Ffl, 9.5f), C(15.5f, Upper, 6f), C(10f, Upper, 18.6f) })
                InteriorMarker(FreeFloor(p + Vector3.up * .02f));
            YardMarker(C(-20f, Ffl, -6f)); YardMarker(C(20f, Ffl, 22.4f));
            // Supplies.
            Pickup("Chateau_Bar_EnergyDrink", PickupItemType.EnergyDrink, C(-22.8f, Ffl + 1.18f, 6f));
            Pickup("Chateau_Spa_Medkit", PickupItemType.Medkit, C(24.1f, Upper + .95f, 8.4f));
            Pickup("Chateau_Kitchen_Bat", PickupItemType.BaseballBat, C(21.5f, Ffl + 1f, 3.6f));
            Pickup("Chateau_Salon_BabyOil", PickupItemType.BabyOil, C(13f, Ffl + .5f, 5.7f));
            Pickup("Chateau_Dressing_Helmet", PickupItemType.Helmet, C(-15.5f, Upper + 1.06f, 18.4f));
            // Diddy's CCTV desk in the library.
            ExpansionKit.Station(gameplay, "Chateau library CCTV", C(-15.5f, Ffl, 15.6f), 0f, HunterStation.SecurityMonitors);
            // Diddy holds court in the grand hall.
            hunterSpawns.Add((C(0f, Ffl + .08f, 1.5f), 180f));
            Marker("Chateau_gallery", C(0f, Upper + .1f, 17f)); Marker("Chateau_east_stair_top", C(21.5f, Upper + .1f, 12.3f)); Marker("Chateau_west_stair_top", C(-21.5f, Upper + .1f, 12.3f));
            Marker("Chateau_cinema", C(-21.5f, Upper + .1f, 9.5f)); Marker("Chateau_studio", C(10f, Upper + .1f, 17.5f));
        }

        static string InteriorDoorName(int s, bool upper, string which)
        {
            string side = s > 0 ? "east" : "west";
            if (!upper) return which == "front" ? (s > 0 ? "Chateau dining room door" : "Chateau library door") : (s > 0 ? "Chateau kitchen door" : "Chateau bar door");
            return which == "front" ? (s > 0 ? "Chateau studio door" : "Chateau dressing room door") : which == "pavilion" ? (s > 0 ? "Chateau spa door" : "Chateau cinema door") : (s > 0 ? "Chateau master suite door" : "Chateau guest suite door");
        }

        static void ChateauLights(Transform root)
        {
            var warm = new Color(1f, .86f, .66f);
            PointLight(root, "Chandelier glow", C(0f, EaveWall - 3.6f, 5f), warm, 3.2f, 16f);
            PointLight(root, "Gallery chandelier", C(0f, Upper - 1.2f, 17f), warm, 1.6f, 9f);
            foreach (int s in new[] { -1, 1 })
            {
                PointLight(root, "Room light garden", C(s * 12.75f, Ffl + 3.6f, 5.5f), warm, 1.6f, 10f);
                PointLight(root, "Room light front", C(s * 12.75f, Ffl + 3.4f, 16.6f), warm, 1.4f, 8f);
                PointLight(root, "Corridor light", C(s * 16f, Ffl + 3.2f, 12.35f), warm, 1.1f, 9f);
                PointLight(root, "Pavilion light", C(s * 21.5f, Ffl + 3.4f, 5f), warm, 1.5f, 9f);
                PointLight(root, "Upper corridor light", C(s * 16f, Upper + 2.6f, 12.35f), warm, 1f, 9f);
                PointLight(root, "Upper room light", C(s * 13f, Upper + 2.8f, 5f), warm, 1.3f, 9f);
                PointLight(root, "Upper pavilion light", C(s * 21.5f, Upper + 2.8f, 5f), s < 0 ? new Color(.55f, .45f, 1f) : warm, 1.2f, 8f);
            }
            PointLight(root, "Ballroom party wash", C(-12.75f, Ffl + 3.4f, 4f), new Color(1f, .35f, .85f), 2f, 9f);
        }
    }
}
#endif
