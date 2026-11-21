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
            // Extend through doorway thresholds and corridor walls so the hollow podium never reveals green grass at door bottoms.
            Floor(marbleFloor, -7.5f, -2f, 7.5f, 22f, f);
            foreach (int s in new[] { -1, 1 })
            {
                float wx0 = Mathf.Min(s * 7.25f, s * 18.25f), wx1 = Mathf.Max(s * 7.25f, s * 18.25f);
                float px0 = Mathf.Min(s * 18.25f, s * 24.5f), px1 = Mathf.Max(s * 18.25f, s * 24.5f);
                float cx0 = Mathf.Min(s * 7f, s * 24.5f), cx1 = Mathf.Max(s * 7f, s * 24.5f);
                Floor(oak, wx0, .25f, wx1, CorrS, f);
                Floor(oak, wx0, CorrN, wx1, 19.75f, f);
                Floor(s > 0 ? marbleFloor : oak, px0, -.5f, px1, CorrS, f);
                Floor(marbleFloor, px0, CorrN, px1, 20.5f, f);
                Floor(marbleFloor, cx0, CorrS - .12f, cx1, CorrN + .12f, f + .002f);
                // Crisp stone doorway saddles under corridor/wing doors.
                foreach (float z in new[] { CorrS, CorrN })
                    set[trim].Bevel(C(s * 12.75f, f + .005f, z), new Vector3(1.5f, .01f, .24f), Quaternion.identity, .003f);
                set[trim].Bevel(C(s * 21.5f, f + .005f, CorrS), new Vector3(1.5f, .01f, .24f), Quaternion.identity, .003f);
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
            // A coffered band round the hall's ceiling, transverse coffer ribs, and a ceiling rose for the chandelier.
            // Walked clockwise, so the cove stands out into the room.
            set[trim].Extrude(new[] { C(-7f, EaveWall - .55f, -2f), C(-7f, EaveWall - .55f, 22f), C(7f, EaveWall - .55f, 22f), C(7f, EaveWall - .55f, -2f) }, new[] { new Vector2(0f, 0f), new Vector2(.04f, .02f), new Vector2(.12f, .12f), new Vector2(.3f, .26f), new Vector2(.3f, .3f), new Vector2(0f, .3f) }, true);
            set[gold].Lathe(C(0f, EaveWall - .55f, 5f), new[] { new Vector2(.9f, 0f), new Vector2(.7f, .2f), new Vector2(0f, .3f) }, 16, false, true);
            CeilingBeams(set, whitePaint, new Vector3(-6.9f, 0f, -1.9f), new Vector3(6.9f, 0f, 21.9f), EaveWall - .25f, 5, 2, .22f, .18f, true);
            CeilingBeams(set, whitePaint, new Vector3(-6.9f, 0f, CorrS + .2f), new Vector3(6.9f, 0f, 21.8f), slabTop - slab, 2, 2, .18f, .12f, true);
            foreach (int s in new[] { -1, 1 })
            {
                float wx0 = s > 0 ? 7.5f : -18f, wx1 = s > 0 ? 18f : -7.5f;
                float px0 = s > 0 ? 18.5f : -24.5f, px1 = s > 0 ? 24.5f : -18.5f;
                foreach (float cy in new[] { slabTop - slab, EaveWall - .25f })
                {
                    CeilingBeams(set, whitePaint, new Vector3(wx0, 0f, .4f), new Vector3(wx1, 0f, CorrS - .15f), cy, 2, 2, .15f, .11f, true);
                    CeilingBeams(set, whitePaint, new Vector3(wx0, 0f, CorrN + .15f), new Vector3(wx1, 0f, 19.6f), cy, 1, 2, .15f, .11f, true);
                    CeilingBeams(set, whitePaint, new Vector3(px0, 0f, -.4f), new Vector3(px1, 0f, CorrS - .15f), cy, 2, 1, .15f, .11f, true);
                    // Transverse coffer ribs down the long wing & pavilion corridors so corridor ceilings match the rooms.
                    CeilingBeams(set, whitePaint, new Vector3(wx0, 0f, CorrS + .1f), new Vector3(wx1, 0f, CorrN - .1f), cy, 3, 0, .14f, .1f, true);
                    CeilingBeams(set, whitePaint, new Vector3(px0, 0f, CorrS + .1f), new Vector3(px1, 0f, CorrN - .1f), cy, 1, 0, .14f, .1f, true);
                }
            }
            PerimeterInteriorTrim(set);
        }

        static void PerimeterInteriorTrim(GeoSet set)
        {
            var panel = Mat("Wainscot", new Color(.86f, .84f, .79f), .35f);
            for (int i = 0; i < Outline.Length; i++)
            {
                var a = Outline[i]; var b = Outline[(i + 1) % Outline.Length];
                var (s, e, dir) = Centreline(i);
                var holes = HolesFor(a, b);
                Geo.Opening ToOp(Hole h)
                {
                    float u = Vector3.Dot(FacePoint(a, b, h.centre) - s, dir);
                    return h.arched ? Geo.Opening.Arch(u - h.width * .5f, u + h.width * .5f, h.sill, h.spring) : Geo.Opening.Square(u - h.width * .5f, u + h.width * .5f, h.sill, h.spring);
                }
                var groundOps = holes.Where(h => h.sill < Upper - .4f).Select(ToOp).ToArray();
                var upperOps = holes.Where(h => h.spring + (h.arched ? h.width * .5f : 0f) > Upper + .2f).Select(h =>
                {
                    float u = Vector3.Dot(FacePoint(a, b, h.centre) - s, dir);
                    float sill = Mathf.Max(Upper, h.sill), head = Mathf.Max(sill + .2f, h.spring);
                    return h.arched && h.sill >= Upper ? Geo.Opening.Arch(u - h.width * .5f, u + h.width * .5f, sill, head) : Geo.Opening.Square(u - h.width * .5f, u + h.width * .5f, sill, head);
                }).ToArray();
                TrimInteriorWall(set, s, e, Ffl, Upper - .22f, WallT, whitePaint, panel, whitePaint, +1, true, true, true, groundOps);
                TrimInteriorWall(set, s, e, Upper, EaveWall - .25f, WallT, whitePaint, panel, whitePaint, +1, true, true, true, upperOps);
            }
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
            // Raised panels above the dado and casings round the doors, so a plain plastered wall reads as a panelled one.
            WallPanels(set, a, b, y0, y1, t, openings);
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

            // The grand hall: a round marble table under the chandelier, benches by the walls.
            set[marbleTop].Lathe(C(0f, Ffl, 5f), new[] { new Vector2(.5f, 0f), new Vector2(.3f, .15f), new Vector2(.22f, .7f), new Vector2(1.1f, .74f), new Vector2(1.1f, .82f), new Vector2(0f, .82f) }, 20, false, false);
            boxes.Add((C(0f, Ffl + .41f, 5f), new Vector3(1.6f, .82f, 1.6f), Quaternion.identity));
            Chandelier(set, C(0f, EaveWall - .6f, 5f), 1.3f, 3.4f);
            Chandelier(set, C(0f, Upper - .25f, 17f), .7f, 1.1f);

            // The salon (east garden room): two deep sofas and a velvet armchair round a stone coffee table, the grand piano by the window.
            PlushSofa(set, boxes, C(13f, Ffl, 3.2f), Vector3.forward, 3f, 1.05f, ivory, velvet, gold);
            PlushSofa(set, boxes, C(13f, Ffl, 8.2f), Vector3.back, 3f, 1.05f, ivory, velvet, gold);
            PlushSofa(set, boxes, C(16.7f, Ffl, 5.7f), Vector3.left, .95f, .95f, velvet, ivory, gold);
            CoffeeTable(set, boxes, C(13f, Ffl, 5.7f), new Vector2(1.5f, .8f), marbleTop);
            GrandPiano(set, boxes, C(9.6f, Ffl, 7.6f), 0f);
            // The dining room: a long table with a runner, place settings and candles, upholstered chairs, a sideboard.
            DiningTable(set, boxes, C(12.75f, Ffl, 16.6f), 5.2f, 1.3f, doorWood);
            for (int i = -2; i <= 2; i++) foreach (int k in new[] { -1, 1 })
                {
                    DiningChair(set, boxes, C(12.75f + i * 1.0f, Ffl, 16.6f + k * .95f), new Vector3(0, 0, -k), velvet, doorWood);
                    PlaceSetting(set, C(12.75f + i * 1.0f, Ffl + .766f, 16.6f + k * .44f), new Vector3(0, 0, -k));
                }
            Candelabra(set, C(11.2f, Ffl + .766f, 16.6f)); Candelabra(set, C(14.3f, Ffl + .766f, 16.6f));
            Sideboard(set, boxes, C(12.75f, Ffl, 19.2f), 3f, .5f, doorWood);
            // The kitchen: an island and counters along the walls.
            var kitchenBlue = Mat("KitchenBlue", new Color(.09f, .13f, .2f), .45f);
            Counter(set, boxes, C(21.5f, Ffl, 5f), new Vector3(1.4f, .92f, 4.2f), kitchenBlue, marbleTop, brass);
            Counter(set, boxes, C(24.2f, Ffl, 5f), new Vector3(.6f, .92f, 7f), kitchenBlue, marbleTop, brass);
            Counter(set, boxes, C(21.5f, Ffl, -.2f), new Vector3(5.4f, .92f, .6f), kitchenBlue, marbleTop, brass);
            var pantry = Hide("Chateau kitchen pantry", C(19.1f, Ffl, 9.6f), 90f, 1.05f, new Vector3(1.3f, 2.1f, 1.1f));
            set[whitePaint].Bevel(C(19.1f, Ffl + 1.1f, 9.6f), new Vector3(.6f, 2.2f, 1.3f), Quaternion.identity, .02f);
            boxes.Add((C(19.1f, Ffl + 1.1f, 9.6f), new Vector3(.6f, 2.2f, 1.3f), Quaternion.identity));

            // The ballroom (west garden room): a DJ booth, slatted walnut acoustic backdrop, sunken dance floor look, speaker stacks.
            set[blackLacquer].Box(C(-13f, Ffl + .02f, 5.5f), new Vector3(6f, .02f, 6f));
            DanceFloor(set, C(-13f, Ffl + .034f, 5.5f), 5.8f, 11);
            set[blackLacquer].Box(C(-7.67f, Ffl + 1.85f, 5.5f), new Vector3(.04f, 3.1f, 4.4f));
            set[gold].Box(C(-7.69f, Ffl + 3.42f, 5.5f), new Vector3(.06f, .06f, 4.52f));
            set[gold].Box(C(-7.69f, Ffl + .28f, 5.5f), new Vector3(.06f, .05f, 4.52f));
            for (float sz = 3.45f; sz <= 7.56f; sz += .22f)
                set[Walnut].Box(C(-7.70f, Ffl + 1.85f, sz), new Vector3(.03f, 3.04f, .09f));
            DjBooth(set, boxes, C(-8.4f, Ffl, 5.5f), Vector3.left, 2.8f, .9f, 1.1f);
            foreach (int k in new[] { -1, 1 }) StageSpeaker(set, boxes, C(-8.1f, Ffl, 5.5f + k * 2.4f), Vector3.left, .9f, 1.8f, .8f);
            // The library: shelves along the walls, the desk, the deal table in front of it (MapLandmarks), and the bookcase
            // that swings open (a hiding spot).
            var shelfMat = Mat("LibraryShelves", new Color(.24f, .15f, .09f), .45f);
            Solid(shelfMat, C(-12.75f, Ffl + 1.6f, 19.2f), new Vector3(9.6f, 3.2f, .5f), .02f);
            Solid(shelfMat, C(-17.7f, Ffl + 1.6f, 16.6f), new Vector3(.5f, 3.2f, 5f), .02f);
            boxes.Add((C(-15.5f, Ffl + .4f, 16.8f), new Vector3(2f, .8f, 1f), Quaternion.identity));   // the desk (ChateauDecor dresses it)
            var bookcase = Hide("Chateau library bookcase", C(-8.25f, Ffl, 17.4f), 270f, 1.0f, new Vector3(1.4f, 2.2f, 1.1f));
            set[shelfMat].Bevel(C(-7.95f, Ffl + 1.2f, 17.4f), new Vector3(.4f, 2.4f, 1.3f), Quaternion.identity, .02f);
            set[shelfMat].Bevel(C(-7.99f, Ffl + 2.42f, 17.4f), new Vector3(.48f, .1f, 1.4f), Quaternion.identity, .015f);
            foreach (float sz in new[] { -0.58f, 0f, 0.58f }) set[doorWood].Bevel(C(-8.155f, Ffl + 1.2f, 17.4f + sz), new Vector3(.05f, 2.36f, .09f), Quaternion.identity, .008f);
            set[doorWood].Bevel(C(-8.155f, Ffl + .8f, 17.4f), new Vector3(.05f, .08f, 1.26f), Quaternion.identity, .008f);
            foreach (float ds in new[] { -.29f, .29f })
            {
                set[doorWood].Bevel(C(-8.15f, Ffl + .4f, 17.4f + ds), new Vector3(.04f, .64f, .44f), Quaternion.identity, .008f);
                set[gold].Box(C(-8.18f, Ffl + .62f, 17.4f + ds * .4f), new Vector3(.02f, .08f, .02f));
            }
            Books(set, C(-8.165f, Ffl + .88f, 16.88f), C(-8.165f, Ffl + .88f, 17.92f), Ffl + .88f, Ffl + 2.32f, Vector3.left);
            boxes.Add((C(-7.95f, Ffl + 1.2f, 17.4f), new Vector3(.4f, 2.4f, 1.3f), Quaternion.identity));
            // The bar (west pavilion): a long counter and stools, a back bar.
            Counter(set, boxes, C(-21.5f, Ffl, 6f), new Vector3(4.5f, 1.1f, .7f), Mat("BarFront", new Color(.16f, .09f, .06f), .45f), blackLacquer, gold);
            Solid(shelfMat, C(-21.5f, Ffl + 1.2f, 9.6f), new Vector3(5f, 2.4f, .5f), .02f);
            for (int i = -2; i <= 2; i++) ClubStool(set, C(-21.5f + i * .85f, Ffl, 5.2f), velvet);
            // A brass foot rail along the bar, and a row of tumblers, an ice bucket and a lime dish on the counter.
            Rod(set, Brass, C(-23.6f, Ffl + .2f, 5.5f), C(-19.4f, Ffl + .2f, 5.5f), .022f, 8);
            foreach (float x in new[] { -23.6f, -19.4f }) set[Brass].Cylinder(C(x, Ffl, 5.5f), .02f, .22f, 6);
            for (int i = 0; i < 7; i++)
                set[bottleClear].Lathe(C(-22.9f + i * .32f, Ffl + 1.1f, 6.18f), new[] { new Vector2(.03f, 0f), new Vector2(.036f, .09f), new Vector2(.031f, .09f) }, 10, false, true);
            set[chrome].Lathe(C(-20.2f, Ffl + 1.1f, 6.05f), new[] { new Vector2(.09f, 0f), new Vector2(.115f, .22f), new Vector2(.11f, .22f) }, 14, false, true);
            set[Mat("LimeGreen", new Color(.45f, .65f, .12f), .5f)].Blob(C(-23.3f, Ffl + 1.14f, 5.9f), new Vector3(.05f, .03f, .05f), 4, 8);

            // Upstairs. The master suite: the bed, the walk-in wardrobe (hiding spot), a chaise.
            ChateauBed(set, boxes, C(13f, Upper, 3f), 2.4f, ivory, velvet, rugBurgundy);
            var wardrobe = Hide("Chateau master wardrobe", C(17.4f, Upper, 8.8f), 270f, 1.05f, new Vector3(1.3f, 2.1f, 1.1f));
            Solid(whitePaint, C(17.65f, Upper + 1.15f, 8.8f), new Vector3(.6f, 2.3f, 1.5f), .02f);
            set[gold].Box(C(17.33f, Upper + 1.1f, 8.6f), new Vector3(.03f, .4f, .03f)); set[gold].Box(C(17.33f, Upper + 1.1f, 9f), new Vector3(.03f, .4f, .03f));
            // The studio: the mixing desk and the vocal booth.
            Solid(blackLacquer, C(12.75f, Upper + .45f, 16.2f), new Vector3(3.2f, .9f, 1.1f), .03f);
            Solid(Mat("StudioFoam", new Color(.08f, .08f, .1f), .05f), C(16.5f, Upper + 1.2f, 18.2f), new Vector3(2f, 2.4f, .2f), .02f);
            // The spa: a sunken tub look and a vanity.
            Solid(marbleTop, C(21.5f, Upper + .3f, 4f), new Vector3(2.6f, .6f, 1.6f), .1f);
            boxes.Add((C(24.1f, Upper + .45f, 8f), new Vector3(.7f, .9f, 2.4f), Quaternion.identity));   // the vanity (SpaDressing models it)
            // The guest suite: bed and an armoire (hiding spot).
            ChateauBed(set, boxes, C(-13f, Upper, 3f), 2.2f, rugNavy, ivory, rugCream);
            var armoire = Hide("Chateau guest armoire", C(-8.05f, Upper, 8.6f), 270f, 1.05f, new Vector3(1.3f, 2.1f, 1.1f));
            Solid(doorWood, C(-7.8f, Upper + 1.15f, 8.6f), new Vector3(.6f, 2.3f, 1.4f), .02f);
            // The dressing room: racks down the middle (cover), a trophy cabinet, the helmet's plinth (on the floor, its shell came
            // down through the library's ceiling).
            Solid(blackLacquer, C(-15.5f, Upper + .45f, 18.4f), new Vector3(.6f, .9f, .6f), .02f);
            // (the rack unit is modelled, with its own box, in DressingRoomDressing)
            // The cinema: rows of recliners and the screen with its curtain (a hiding spot behind it).
            for (int row = 0; row < 3; row++)
            {
                var rowAt = C(-21.5f, Upper, 3.2f + row * 2.2f);
                boxes.Add((rowAt + Vector3.up * .35f, new Vector3(3.4f, .7f, .9f), Quaternion.identity));
                foreach (int s in new[] { -1, 0, 1 }) Recliner(set, rowAt + Vector3.right * (s * 1.12f), Vector3.back, velvet);
            }
            set[gold].Bevel(C(-21.5f, Upper + 2f, -.385f), new Vector3(5.2f, 3f, .04f), Quaternion.identity, .018f);
            set[blackLacquer].Box(C(-21.5f, Upper + 2f, -.37f), new Vector3(5.05f, 2.85f, .06f));
            set[Mat("CinemaScreen", new Color(.9f, .9f, .92f), .1f)].Box(C(-21.5f, Upper + 2f, -.35f), new Vector3(4.8f, 2.6f, .04f));
            // Velvet stage console apron, warm valance cove glow, crimson acoustic wall panels, sconces, carpet & ceiling chandeliers.
            var cinemaGlow = Mat("CinemaCoveGlow", new Color(1f, .86f, .62f), .9f, 0f, null, null, new Color(1.8f, 1.35f, .7f));
            set[velvet].Bevel(C(-21.5f, Upper + .34f, -.24f), new Vector3(5.1f, .68f, .34f), Quaternion.identity, .02f);
            set[gold].Box(C(-21.5f, Upper + .68f, -.22f), new Vector3(5.14f, .035f, .38f));
            set[blackLacquer].Bevel(C(-21.5f, Upper + .42f, -.14f), new Vector3(1.1f, .24f, .24f), Quaternion.identity, .01f);
            set[cinemaGlow].Box(C(-21.5f, Upper + 3.31f, -.1f), new Vector3(5.6f, .022f, .04f));
            Rug(set, C(-21.5f, Upper + .013f, 4.4f), 4.2f, 6.6f, velvet, Mat("CinemaCream", new Color(.9f, .85f, .76f), .1f), gold);
            foreach (float cz in new[] { 2.4f, 5.8f }) Chandelier(set, C(-21.5f, EaveWall - .26f, cz), .45f, .55f);
            foreach (float sx in new[] { -24.22f, -18.78f })
            {
                Vector3 nrm = sx < -21.5f ? Vector3.right : Vector3.left;
                foreach (float pz in new[] { 1.05f, 2.15f })
                {
                    set[velvet].Box(C(sx, Upper + 2.42f, pz), new Vector3(.024f, 1.62f, .82f));
                    set[gold].Box(C(sx + nrm.x * .006f, Upper + 2.42f, pz), new Vector3(.018f, 1.68f, .88f));
                    set[velvet].Box(C(sx + nrm.x * .012f, Upper + 2.42f, pz), new Vector3(.014f, 1.54f, .76f));
                }
                Sconce(set, C(sx, Upper + 2.35f, 1.6f), nrm);
            }
            set[velvet].Box(C(-24.22f, Upper + 2.42f, 5.8f), new Vector3(.024f, 1.62f, 1.15f));
            Sconce(set, C(-24.22f, Upper + 2.35f, 5.1f), Vector3.right);
            var curtain = Hide("Chateau cinema curtain", C(-23.6f, Upper, .4f), 90f, 1.0f, new Vector3(1.3f, 2.1f, 1.1f));
            Rod(set, Brass, C(-24.65f, Upper + 3.52f, -.12f), C(-18.35f, Upper + 3.52f, -.12f), .03f, 8);
            set[velvet].Bevel(C(-21.5f, Upper + 3.44f, -.12f), new Vector3(6.2f, .24f, .18f), Quaternion.identity, .03f);
            set[gold].Box(C(-21.5f, Upper + 3.33f, -.03f), new Vector3(6.22f, .03f, .03f));
            foreach (int s in new[] { -1, 1 })
                for (int f = 0; f < 4; f++)
                    set[velvet].Cylinder(C(-21.5f + s * (2.68f + f * .18f), Upper, -.16f), .12f, 3.48f, 10);
            boxes.Add((C(-24.1f, Upper + 1.5f, .4f), new Vector3(.2f, 3f, 1.4f), Quaternion.identity));
            ChateauDecor(set, boxes, root);
        }

        /// <summary>A crystal chandelier: a gilded frame of rings and arms, prisms in glowing glass.</summary>
        static void Chandelier(GeoSet set, Vector3 top, float radius, float drop)
        {
            var crystal = Mat("ChandelierCrystal", new Color(1f, .96f, .88f), .9f, 0f, null, null, new Color(1.45f, 1.2f, .82f));
            set[gold].Cylinder(top - Vector3.up * (drop * .88f), .028f, drop * .88f, 8);
            for (int ring = 0; ring < 3; ring++)
            {
                float r = radius * (1f - ring * .28f), y = -drop * (.58f + ring * .15f);
                int arms = 10 - ring * 2;
                set[gold].Annulus(top + Vector3.up * y, Mathf.Max(.04f, r - .03f), r + .02f, 20);
                for (int i = 0; i < arms; i++)
                {
                    float a = i * Mathf.PI * 2f / arms + ring * .3f;
                    var p = top + new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r);
                    set[gold].Box((top + Vector3.up * y + p) * .5f, new Vector3(.026f, .026f, r), Quaternion.LookRotation(new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a))));
                    set[crystal].Lathe(p, new[] { new Vector2(.045f, 0f), new Vector2(.06f, .08f), new Vector2(.02f, .18f), new Vector2(0f, .2f) }, 6, false, true);
                    set[crystal].Lathe(p - Vector3.up * .24f, new[] { new Vector2(0f, 0f), new Vector2(.036f, .09f), new Vector2(0f, .19f) }, 4, false, false);
                }
            }
            // Lower crystal finial drop hanging cleanly beneath the bottom tier.
            set[crystal].Lathe(top - Vector3.up * (drop + .28f), new[] { new Vector2(0f, 0f), new Vector2(.14f, .14f), new Vector2(.16f, .24f), new Vector2(0f, .34f) }, 12, false, false);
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
            DownSpotLight(root, "Chandelier glow", C(0f, EaveWall - 3.2f, 5f), warm, 3.8f, 16f, 150f);
            PointLight(root, "Chandelier bounce", C(0f, Ffl + 3.2f, 5f), warm, .65f, 13f);
            DownSpotLight(root, "Gallery chandelier", C(0f, Upper - .45f, 17f), warm, 1.8f, 9f, 145f);
            DownSpotLight(root, "Gallery upper light", C(0f, EaveWall - .45f, 17f), warm, 1.8f, 10f, 145f);
            foreach (int s in new[] { -1, 1 })
            {
                DownSpotLight(root, "Room light garden", C(s * 12.75f, Upper - .38f, 5.5f), warm, 2.2f, 10f, 146f);
                PointLight(root, "Room fill garden", C(s * 12.75f, Ffl + 1.8f, 5.5f), warm, .45f, 9f);
                DownSpotLight(root, "Room light front", C(s * 12.75f, Upper - .38f, 16.6f), warm, 1.9f, 8.5f, 145f);
                DownSpotLight(root, "Corridor light", C(s * 16f, Upper - .35f, 12.35f), warm, 1.5f, 9f, 142f);
                DownSpotLight(root, "Pavilion light", C(s * 21.5f, Upper - .38f, 5f), warm, 2f, 9f, 145f);
                DownSpotLight(root, "Upper corridor light", C(s * 16f, EaveWall - .38f, 12.35f), warm, 1.35f, 9f, 142f);
                DownSpotLight(root, "Upper room light", C(s * 13f, EaveWall - .38f, 5f), warm, 1.8f, 9f, 145f);
                PointLight(root, "Upper room fill", C(s * 13f, Upper + 1.6f, 5f), warm, .4f, 8f);
                DownSpotLight(root, "Upper pavilion light", C(s * 21.5f, EaveWall - .38f, 5f), s < 0 ? new Color(.55f, .45f, 1f) : warm, 1.65f, 8.5f, 144f);
            }
            DownSpotLight(root, "Ballroom party wash", C(-12.75f, Upper - .42f, 4f), new Color(1f, .35f, .85f), 2.4f, 9f, 145f);
        }
    }
}
#endif
