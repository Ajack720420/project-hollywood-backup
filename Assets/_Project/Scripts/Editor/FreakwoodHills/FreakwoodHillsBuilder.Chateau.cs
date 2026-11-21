#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using L = ProjectHollywood.Gameplay.FreakwoodHillsLayout;

namespace ProjectHollywood.Editor.FreakwoodHills
{
    // The château's outside: the reference picture's house, made consistent. It is a five-part French classical composition,
    // symmetrical about the estate's axis, in cut limestone under slate:
    //   - a central pavilion (15 m) standing 2.5 m proud of both fronts, with a giant arched window over the garden door (the
    //     grand hall's chandelier hangs behind it), four giant engaged columns, a pediment with an oculus, and the tallest roof;
    //   - two wings (10.5 m, three bays each) with arched French doors below and French windows on Juliet balconies above,
    //     under mansards with a stone-framed dormer over every bay;
    //   - two end pavilions (7 m) a metre proud, each with one big arched window, a pedimented window over it, a steep hip roof
    //     and a tall chimney.
    // Quoins at every outside corner, a plinth course, a band at the upper floor, the main cornice round the whole house, and a
    // lantern on every pier. The entrance (north) front repeats the bays round a columned portico with a balcony on top. It
    // all stands on a rusticated podium 1.2 m up: the garden terrace in front with three flights down to the pool garden, a
    // walk round both ends, and stairs at the entrance and the two front corners.
    // Château-local coordinates: x across from the axis, z north from the wings' garden front (FreakwoodHillsLayout.Chateau).
    public static partial class FreakwoodHillsBuilder
    {
        const float WallT = .5f;
        // Floor and wall heights (world y).
        const float Ffl = L.Podium, Upper = L.UpperFloor, EaveWall = L.Eaves, CorniceTop = L.Eaves + .9f;
        /// <summary>The podium's extent (château-local): the terrace runs 12 m out in front of the garden facade.</summary>
        const float PodiumHalf = 28f, PodiumSouth = -12f, PodiumNorth = 23.5f;

        static Vector3 C(float x, float y, float z) => L.Chateau(x, y, z);

        /// <summary>The outer face's outline, walked counter-clockwise seen from above (x east, z north) so "out" is on the right.</summary>
        static readonly Vector2[] Outline =
        {
            new Vector2(-25f, -1f), new Vector2(-18f, -1f), new Vector2(-18f, 0f), new Vector2(-7.5f, 0f), new Vector2(-7.5f, -2.5f),
            new Vector2(7.5f, -2.5f), new Vector2(7.5f, 0f), new Vector2(18f, 0f), new Vector2(18f, -1f), new Vector2(25f, -1f),
            new Vector2(25f, 21f), new Vector2(18f, 21f), new Vector2(18f, 20f), new Vector2(7.5f, 20f), new Vector2(7.5f, 22.5f),
            new Vector2(-7.5f, 22.5f), new Vector2(-7.5f, 20f), new Vector2(-18f, 20f), new Vector2(-18f, 21f), new Vector2(-25f, 21f),
        };

        /// <summary>An opening on one of the outline's faces, by where it centres along the face (local x or z) and its kind.</summary>
        struct Hole
        {
            public float centre, width, sill, spring;   // spring = head for square openings
            public bool arched, door, fixedGlass;
            public string name;
        }

        static readonly List<(Vector3 hinge, Vector3 along, float width, float height, Vector3 swing, string name, Vector3 outside)> chateauDoors =
            new List<(Vector3, Vector3, float, float, Vector3, string, Vector3)>();

        static void Chateau()
        {
            chateauDoors.Clear();
            var shell = new GeoSet(2.4f);
            var boxes = new List<(Vector3, Vector3, Quaternion)>();
            Podium(shell, boxes);
            // The outer walls are their own renderer: HouseLayout reads the house's box from it (braced doors, the lockdown).
            var wallSet = new GeoSet(2.4f);
            OuterWalls(wallSet, boxes);
            EmitHouse(wallSet, Group(Group(lots, "FH_Lot_Chateau"), "HOUSE"), "Chateau walls");
            Mouldings(shell);
            GardenFront(shell, boxes);
            TerraceDressing(shell, boxes);
            EntranceFront(shell, boxes);
            EndFaces(shell, boxes);
            var stone = Emit(shell, chateauRoot, "Chateau shell");
            var roofs = new GeoSet(2.4f);
            Roofs(roofs);
            Emit(roofs, chateauRoot, "Chateau roofs");
            Colliders(chateauRoot, "Chateau shell", boxes);
            foreach (var d in chateauDoors) Door("Chateau door " + d.name, d.hinge, d.along, d.width, d.height, d.swing, true, "chateau_" + d.name.Replace(' ', '_'), d.outside);
            log.Add($"Chateau shell: {stone.Count} renderers, {chateauDoors.Count} outside doors");
        }

        // ---------------------------------------------------------------- the podium and its stairs

        static void Podium(GeoSet set, List<(Vector3, Vector3, Quaternion)> boxes)
        {
            float x0 = -PodiumHalf, x1 = PodiumHalf, z0 = PodiumSouth, z1 = PodiumNorth;
            // The solid podium with its rusticated faces; travertine on top round the house (the rooms have their own floors).
            set[rustic].Span(C(x0, 0f, z0), C(x1, Ffl - .04f, z1), false, false);
            boxes.Add((C(0, Ffl * .5f, (z0 + z1) * .5f), new Vector3(x1 - x0, Ffl, z1 - z0), Quaternion.identity));
            // The portico's floor in front of the entrance.
            set[rustic].Span(C(-6f, 0f, z1), C(6f, Ffl - .04f, 27.5f), false, false);
            boxes.Add((C(0, Ffl * .5f, (z1 + 27.5f) * .5f), new Vector3(12f, Ffl, 27.5f - z1), Quaternion.identity));
            // Coping round the podium's edge (a moulded lip), and the paving.
            var lip = new[] { new Vector2(0f, 0f), new Vector2(.06f, .02f), new Vector2(.09f, .07f), new Vector2(.09f, .12f), new Vector2(0f, .14f) };
            set[trim].Extrude(new[] { C(x0, Ffl - .14f, z0), C(x1, Ffl - .14f, z0), C(x1, Ffl - .14f, z1), C(6f, Ffl - .14f, z1), C(6f, Ffl - .14f, 27.5f),
                C(-6f, Ffl - .14f, 27.5f), C(-6f, Ffl - .14f, z1), C(x0, Ffl - .14f, z1) }, lip, true);
            var paving = set[travertine];
            void Pave(float a0, float b0, float a1, float b1) => paving.Quad(C(a0, Ffl, b0), C(a1, Ffl, b0), C(a1, Ffl, b1), C(a0, Ffl, b1), Vector3.up);
            Pave(x0, z0, x1, -2.5f); Pave(x0, -2.5f, -25f, z1); Pave(25f, -2.5f, x1, z1); Pave(-25f, 21f, 25f, z1); Pave(-6f, z1, 6f, 27.5f);
            Pave(-25f, -2.5f, -7.5f, -1f); Pave(7.5f, -2.5f, 25f, -1f); Pave(-18f, -1f, -7.5f, 0f); Pave(7.5f, -1f, 18f, 0f);
            Pave(-18f, 20f, -7.5f, 21f); Pave(7.5f, 20f, 18f, 21f);

            // Flights: the grand stair and the two side flights down the garden end (south), the portico's (north), and one
            // off each front corner (east and west).
            Flight(set, boxes, C(0f, 0f, z0), Vector3.back, 14f, 8, .6f, true);
            foreach (int s in new[] { -1, 1 }) Flight(set, boxes, C(s * 24.5f, 0f, z0), Vector3.back, 4f, 8, .5f, true);
            Flight(set, boxes, C(0f, 0f, 27.5f), Vector3.forward, 10f, 8, .45f, true);
            foreach (int s in new[] { -1, 1 }) Flight(set, boxes, C(s * x1, 0f, 19f), new Vector3(s, 0, 0), 4f, 8, .45f, true, false);

            // The terrace balustrade, broken at each flight; urns on the pedestals beside the flights.
            var tops = new List<Vector3>();
            tops.AddRange(Balustrade(set, C(x0 + .2f, 0, z0 + .2f), C(-26.7f, 0, z0 + .2f), Ffl, 1f, boxes));
            tops.AddRange(Balustrade(set, C(-22.3f, 0, z0 + .2f), C(-7.2f, 0, z0 + .2f), Ffl, 1f, boxes));
            tops.AddRange(Balustrade(set, C(7.2f, 0, z0 + .2f), C(22.3f, 0, z0 + .2f), Ffl, 1f, boxes));
            tops.AddRange(Balustrade(set, C(26.7f, 0, z0 + .2f), C(x1 - .2f, 0, z0 + .2f), Ffl, 1f, boxes));
            foreach (int s in new[] { -1, 1 })
            {
                tops.AddRange(Balustrade(set, C(s * (x1 - .2f), 0, z0 + .2f), C(s * (x1 - .2f), 0, 16.8f), Ffl, 1f, boxes));
                tops.AddRange(Balustrade(set, C(s * (x1 - .2f), 0, 21.2f), C(s * (x1 - .2f), 0, z1 - .2f), Ffl, 1f, boxes));
                tops.AddRange(Balustrade(set, C(s * (x1 - .2f), 0, z1 - .2f), C(s * 6.2f, 0, z1 - .2f), Ffl, 1f, boxes));
                tops.AddRange(Balustrade(set, C(s * 5.8f, 0, z1 + .2f), C(s * 5.8f, 0, 27.3f), Ffl, 1f, boxes));
            }
            foreach (var t in tops.Where((_, i) => i % 2 == 0))
                FreakwoodHillsLuxuryShapes.MediciUrn(set, t, .75f, trim, mulch, hedge, flowerWhite);
        }

        /// <summary>
        /// A flight of steps down from the podium (its top edge centred on <paramref name="top"/>, going <paramref name="down"/>),
        /// with solid stone cheeks and big planters at the foot. Each step is a box with collision.
        /// </summary>
        static void Flight(GeoSet set, List<(Vector3, Vector3, Quaternion)> boxes, Vector3 top, Vector3 down, float width, int risers, float tread, bool cheeks, bool planters = true)
        {
            down.y = 0; down.Normalize();
            var side = Vector3.Cross(Vector3.up, down);
            var rot = Quaternion.LookRotation(down);
            float rise = Ffl / risers;
            for (int i = 0; i < risers; i++)
            {
                float h = Ffl - rise * (i + 1) + rise;   // this step's top
                float y = h - rise;
                // Each step reaches back under the one above it (solid stair).
                var c = new Vector3(top.x, 0, top.z) + down * (tread * (i + .5f));
                set[trim].Bevel(c + Vector3.up * (h * .5f), new Vector3(width, h, tread + .02f), rot, .015f);
                boxes.Add((c + Vector3.up * (h * .5f), new Vector3(width, h, tread), rot));
            }
            if (!cheeks) return;
            float run = tread * risers;
            foreach (int s in new[] { -1, 1 })
            {
                var c0 = new Vector3(top.x, 0, top.z) + side * (s * (width * .5f + .25f));
                // A sloped cheek wall stepping down with the flight, then a planter at its foot.
                for (int i = 0; i < risers; i++)
                {
                    float h = Ffl - rise * i + .55f;
                    var c = c0 + down * (tread * (i + .5f));
                    set[rustic].Box(c + Vector3.up * (h * .5f), new Vector3(.5f, h, tread + .01f), rot);
                }
                boxes.Add((c0 + down * (run * .5f) + Vector3.up * .9f, new Vector3(.5f, 1.8f, run), rot));
                set[trim].Bevel(c0 + down * (run * .5f) + Vector3.up * (Ffl * .5f + .62f), new Vector3(.6f, .1f, Mathf.Sqrt(run * run + Ffl * Ffl)),
                    rot * Quaternion.Euler(Mathf.Atan2(Ffl, run) * Mathf.Rad2Deg, 0, 0), .02f);
                if (!planters) continue;
                var foot = c0 + down * (run + .55f);
                Planter(set, foot, 1.1f, .75f, flowerWhite, .5f);
                boxes.Add((foot + Vector3.up * .4f, new Vector3(1.1f, .8f, 1.1f), rot));
            }
        }

        // ---------------------------------------------------------------- the outer walls

        static void OuterWalls(GeoSet set, List<(Vector3, Vector3, Quaternion)> boxes)
        {
            int n = Outline.Length;
            for (int i = 0; i < n; i++)
            {
                var a = Outline[i]; var b = Outline[(i + 1) % n];
                var holes = HolesFor(a, b);
                var (s, e, dir) = Centreline(i);
                var openings = holes.Select(h =>
                {
                    float u = Vector3.Dot(FacePoint(a, b, h.centre) - s, dir);
                    return h.arched ? Geo.Opening.Arch(u - h.width * .5f, u + h.width * .5f, h.sill, h.spring) : Geo.Opening.Square(u - h.width * .5f, u + h.width * .5f, h.sill, h.spring);
                }).ToList();
                Geo.Wall(set[limestone], set[plaster], s, e, Ffl, EaveWall, WallT, openings, boxes, 12);
            }
        }

        /// <summary>Edge i's wall centreline (half a wall inside the outer face, run on half a wall past each corner) and its direction.</summary>
        static (Vector3 start, Vector3 end, Vector3 dir) Centreline(int i)
        {
            int n = Outline.Length;
            Vector2 Inward(Vector2 a, Vector2 b) { var d = (b - a).normalized; return new Vector2(-d.y, d.x); }
            var p0 = Outline[i]; var p1 = Outline[(i + 1) % n];
            var prev = Outline[(i - 1 + n) % n]; var next = Outline[(i + 2) % n];
            var nIn = Inward(p0, p1);
            var a = p0 + (Inward(prev, p0) + nIn) * (WallT * .5f);
            var b = p1 + (nIn + Inward(p1, next)) * (WallT * .5f);
            var d2 = (b - a).normalized;
            a -= d2 * (WallT * .5f); b += d2 * (WallT * .5f);
            var s = C(a.x, 0, a.y); var e = C(b.x, 0, b.y);
            var dir = e - s; dir.y = 0; dir.Normalize();
            return (s, e, dir);
        }

        /// <summary>The point on face a→b at local coordinate c along it (x for faces running east-west, z for north-south).</summary>
        static Vector3 FacePoint(Vector2 a, Vector2 b, float c) =>
            Mathf.Abs(b.x - a.x) > Mathf.Abs(b.y - a.y) ? C(c, 0, a.y) : C(a.x, 0, c);

        static Face FaceOf(Vector2 a, Vector2 b)
        {
            var d = (b - a).normalized;
            var origin = C(a.x, 0, a.y);
            var along = new Vector3(d.x, 0, d.y);
            return new Face { origin = origin, along = along, outward = Vector3.Cross(Vector3.up, along) };
        }

        // Bay rhythm (local x): wings at 9.25 / 12.75 / 16.25 (mirrored), end pavilions at 21.5, the central pavilion's side bays
        // at 5.1 and its middle on the axis.
        static readonly float[] WingBays = { 9.25f, 12.75f, 16.25f };
        const float PavilionSideBay = 5.45f, EndBay = 21.5f;
        const float BigArchHalf = 2.3f, BigArchSpring = 7.55f;

        static List<Hole> HolesFor(Vector2 a, Vector2 b)
        {
            var list = new List<Hole>();
            bool eastWest = Mathf.Abs(b.x - a.x) > Mathf.Abs(b.y - a.y);
            float lo = Mathf.Min(a.x, b.x), hi = Mathf.Max(a.x, b.x);
            if (eastWest)
            {
                bool garden = a.y < 10f;
                float z = a.y;
                bool pavilion = Mathf.Abs(z - (garden ? -2.5f : 22.5f)) < .01f, wing = Mathf.Abs(z - (garden ? 0f : 20f)) < .01f, end = Mathf.Abs(z - (garden ? -1f : 21f)) < .01f;
                void Bay(float x, Hole ground, Hole upper)
                {
                    if (x <= lo || x >= hi) return;
                    ground.centre = x; upper.centre = x; list.Add(ground); list.Add(upper);
                }
                if (pavilion)
                {
                    // The middle: the giant arch on the garden front, the entrance door under the portico on the north.
                    if (garden) list.Add(new Hole { centre = 0f, width = BigArchHalf * 2f, sill = Ffl, spring = BigArchSpring, arched = true, name = "garden hall" });
                    else
                    {
                        list.Add(new Hole { centre = 0f, width = 2.4f, sill = Ffl, spring = Ffl + 3.4f, arched = true, door = true, name = "front" });
                        list.Add(new Hole { centre = 0f, width = 1.6f, sill = Upper + .05f, spring = Upper + 2.7f, fixedGlass = true, name = "portico window" });
                    }
                    foreach (int s in new[] { -1, 1 })
                        Bay(s * PavilionSideBay, new Hole { width = 1.5f, sill = Ffl + .5f, spring = Ffl + 3.1f, arched = true, fixedGlass = true },
                            new Hole { width = 1.3f, sill = Upper + .1f, spring = Upper + 2.6f, fixedGlass = true });
                }
                if (wing)
                    foreach (int s in new[] { -1, 1 })
                        foreach (float bx in WingBays)
                        {
                            bool door = garden && Mathf.Abs(bx - 12.75f) < .01f;
                            Bay(s * bx, new Hole { width = 1.7f, sill = garden ? Ffl : Ffl + .45f, spring = Ffl + 3.25f, arched = true, door = door, fixedGlass = !door, name = door ? (s < 0 ? "ballroom" : "salon") : null },
                                new Hole { width = 1.4f, sill = Upper + .05f, spring = Upper + 2.75f, fixedGlass = true });
                        }
                if (end)
                    foreach (int s in new[] { -1, 1 })
                        Bay(s * EndBay, new Hole { width = 2.4f, sill = Ffl + .45f, spring = Ffl + 3.35f, arched = true, fixedGlass = true },
                            new Hole { width = 1.6f, sill = Upper + .05f, spring = Upper + 2.8f, fixedGlass = true });
            }
            else
            {
                // The end pavilions' east and west faces: three bays, the middle one the corridor's side door.
                float x = a.x;
                if (Mathf.Abs(Mathf.Abs(x) - 25f) < .01f)
                    foreach (float z in new[] { 3.5f, 12.35f, 17.5f })
                    {
                        bool door = Mathf.Abs(z - 12.35f) < .01f;
                        list.Add(new Hole { centre = z, width = door ? 1.4f : 1.5f, sill = door ? Ffl : Ffl + .55f, spring = Ffl + 3.1f, arched = true, door = door, fixedGlass = !door, name = door ? (x < 0 ? "west side" : "east side") : null });
                        list.Add(new Hole { centre = z, width = 1.3f, sill = Upper + .5f, spring = Upper + 2.6f, fixedGlass = true });
                    }
            }
            return list;
        }

        // ---------------------------------------------------------------- facade dressing

        static IEnumerable<(Vector2 a, Vector2 b)> Edges() { for (int i = 0; i < Outline.Length; i++) yield return (Outline[i], Outline[(i + 1) % Outline.Length]); }

        static void Mouldings(GeoSet set)
        {
            // Plinth, the band at the upper floor and the main cornice round the whole outline.
            var path = Outline.Select(p => C(p.x, 0, p.y)).ToArray();
            Vector3[] At(float y) => path.Select(p => p + Vector3.up * y).ToArray();
            set[trim].Extrude(At(Ffl), PlinthCourse, true);
            set[trim].Extrude(At(Upper - .2f), StringCourse, true);
            set[trim].Extrude(At(EaveWall), MainCornice, true);
            // A frieze band under the cornice.
            set[trim].Extrude(At(EaveWall - .55f), new[] { new Vector2(0f, 0f), new Vector2(.03f, .01f), new Vector2(.03f, .1f), new Vector2(0f, .12f) }, true);
            // Quoins on every outside (convex) corner.
            int n = Outline.Length;
            for (int i = 0; i < n; i++)
            {
                var prev = Outline[(i - 1 + n) % n]; var p = Outline[i]; var next = Outline[(i + 1) % n];
                var dIn = (p - prev).normalized; var dOut = (next - p).normalized;
                float turn = dIn.x * dOut.y - dIn.y * dOut.x;   // > 0: a left turn = a convex corner walking counter-clockwise
                if (turn <= 0f) continue;
                var faceIn = new Vector3(dIn.y, 0, -dIn.x); var faceOut = new Vector3(dOut.y, 0, -dOut.x);
                Quoins(set, C(p.x, 0, p.y), faceIn, faceOut, Ffl + .67f, EaveWall - .55f);
            }
        }

        static void GardenFront(GeoSet set, List<(Vector3, Vector3, Quaternion)> boxes)
        {
            var pav = FaceOf(new Vector2(-7.5f, -2.5f), new Vector2(7.5f, -2.5f));
            // The giant arch: a deep surround of voussoirs, the glazed screen with the garden door at its foot, the
            // transoms and a fan of bars in its head; a gilded cartouche at the keystone.
            ArchSurround(set, pav, 7.5f - BigArchHalf, 7.5f + BigArchHalf, Ffl, BigArchSpring, .42f, .1f);
            GiantScreen(set, pav, boxes);
            // Four giant engaged columns on pedestals, with a block of entablature over each.
            foreach (float x in new[] { -3.35f, 3.35f })
            {
                var foot = C(x, Ffl, -2.5f - .26f);
                set[trim].Bevel(foot + Vector3.up * .45f, new Vector3(1.05f, .9f, .95f), Quaternion.identity, .03f);
                Column(set, foot + Vector3.up * .9f, EaveWall - Ffl - .9f, .36f);
                set[trim].Bevel(C(x, EaveWall - .27f, -2.5f - .3f), new Vector3(1.1f, .55f, .62f), Quaternion.identity, .02f);
                boxes.Add((foot + Vector3.up * 2f, new Vector3(1f, 4f, .9f), Quaternion.identity));
            }
            PavilionBays(set, pav, true, boxes);
            WingAndEndBays(set, true, boxes);
            Pediment(set, -2.5f, true);
        }

        static void EntranceFront(GeoSet set, List<(Vector3, Vector3, Quaternion)> boxes)
        {
            var pav = FaceOf(new Vector2(7.5f, 22.5f), new Vector2(-7.5f, 22.5f));
            // The front door: a stone arch, the panelled door under a fanlight.
            ArchSurround(set, pav, 6.3f, 8.7f, Ffl, Ffl + 3.4f, .36f, .08f);
            Fanlight(set, pav, 7.5f, 2.4f, Ffl + 2.75f, Ffl + 3.4f, boxes);
            chateauDoors.Add((C(1.2f, Ffl, 22.35f), Vector3.left, 2.4f, 2.75f, Vector3.back, "front", Vector3.forward));
            SquareSurround(set, pav, 6.7f, 8.3f, Upper + .05f, Upper + 2.7f, true);
            Joinery(set, pav, 6.7f, 8.3f, Upper + .05f, Upper + 2.7f, false);
            WindowBlock(pav, 7.5f, 1.6f, Upper + .05f, Upper + 2.7f, boxes);
            // The portico: four columns and two pilasters, an entablature, and a balustraded balcony on top.
            float zf = 27.05f;
            foreach (float x in new[] { -4.6f, -1.6f, 1.6f, 4.6f })
            {
                Column(set, C(x, Ffl, zf), 4.3f, .3f);
                boxes.Add((C(x, Ffl + 2.2f, zf), new Vector3(.62f, 4.4f, .62f), Quaternion.identity));
            }
            foreach (int s in new[] { -1, 1 }) Pilaster(set, C(s * 4.6f, Ffl, 22.5f), Vector3.forward, .55f, 4.3f, .12f);
            var entablature = new[] { C(5.4f, Ffl + 4.3f, 22.5f), C(5.4f, Ffl + 4.3f, zf + .45f), C(-5.4f, Ffl + 4.3f, zf + .45f), C(-5.4f, Ffl + 4.3f, 22.5f) };
            set[trim].Extrude(entablature, new[] { new Vector2(0f, 0f), new Vector2(.02f, 0f), new Vector2(.02f, .22f), new Vector2(.05f, .24f), new Vector2(.05f, .42f),
                new Vector2(.12f, .45f), new Vector2(.28f, .5f), new Vector2(.32f, .55f), new Vector2(.32f, .66f), new Vector2(.36f, .7f), new Vector2(0f, .72f) }, false, true);
            set[trim].Span(C(-5.4f, Ffl + 4.3f, 22.5f), C(5.4f, Upper - .02f, zf + .45f), false, true);
            set[travertine].Quad(C(-5.4f, Upper, 22.5f), C(5.4f, Upper, 22.5f), C(5.4f, Upper, zf + .45f), C(-5.4f, Upper, zf + .45f), Vector3.up);
            set[ceiling].Quad(C(-5.4f, Ffl + 4.29f, 22.5f), C(5.4f, Ffl + 4.29f, 22.5f), C(5.4f, Ffl + 4.29f, zf + .45f), C(-5.4f, Ffl + 4.29f, zf + .45f), Vector3.down);
            Balustrade(set, C(-5.2f, 0, zf + .3f), C(5.2f, 0, zf + .3f), Upper, .95f);
            foreach (int s in new[] { -1, 1 }) Balustrade(set, C(s * 5.2f, 0, zf + .3f), C(s * 5.2f, 0, 22.7f), Upper, .95f, null, 4.2f, false);
            Lantern(set, C(0f, Ffl + 4.05f, zf - 1.5f), 1.3f);
            // Red velvet & gold-bordered VIP arrival carpet runner across the portico & down the north entrance stair, with urns & brass stanchions.
            var vipRed = Mat("EntranceRunnerRed", new Color(.58f, .07f, .11f), .18f);
            set[gold].Box(C(0f, Ffl + .006f, 25.025f), new Vector3(2.44f, .012f, 4.95f));
            set[vipRed].Box(C(0f, Ffl + .012f, 25.025f), new Vector3(2.26f, .014f, 4.95f));
            float nRise = Ffl / 8f, nTread = .45f;
            for (int i = 0; i < 8; i++)
            {
                float h = Ffl - nRise * i, cz = 27.5f + nTread * (i + .5f);
                set[gold].Box(C(0f, h + .006f, cz), new Vector3(2.44f, .012f, nTread + .02f));
                set[vipRed].Box(C(0f, h + .012f, cz), new Vector3(2.26f, .014f, nTread + .02f));
                set[vipRed].Box(C(0f, h - nRise * .5f, 27.5f + nTread * (i + 1f) + .012f), new Vector3(2.26f, nRise + .01f, .016f));
                Rod(set, gold, C(-1.2f, h + .018f, 27.5f + nTread * i + .02f), C(1.2f, h + .018f, 27.5f + nTread * i + .02f), .012f, 6);
            }
            foreach (int s in new[] { -1, 1 })
            {
                FreakwoodHillsLuxuryShapes.MediciUrn(set, C(s * 2.0f, Ffl, 22.95f), .8f, trim, mulch, hedge, flowerWhite);
                FreakwoodHillsLuxuryShapes.MediciUrn(set, C(s * 3.1f, Ffl, 26.8f), .75f, trim, mulch, hedge, flowerPink);
                foreach (float sz in new[] { 24.4f, 26.9f })
                    set[gold].Lathe(C(s * 1.45f, Ffl, sz), new[] { new Vector2(.13f, 0f), new Vector2(.024f, .05f), new Vector2(.024f, .9f), new Vector2(.055f, .96f), new Vector2(0f, 1.0f) }, 10, false, false);
                Rod(set, vipRed, C(s * 1.45f, Ffl + .84f, 24.4f), C(s * 1.45f, Ffl + .84f, 26.9f), .024f, 8);
            }
            PavilionBays(set, pav, false, boxes);
            WingAndEndBays(set, false, boxes);
            Pediment(set, 22.5f, false);
        }

        static void EndFaces(GeoSet set, List<(Vector3, Vector3, Quaternion)> boxes)
        {
            foreach (int s in new[] { -1, 1 })
            {
                // Walked counter-clockwise: the east face goes north, the west face south.
                var face = s > 0 ? FaceOf(new Vector2(25f, -1f), new Vector2(25f, 21f)) : FaceOf(new Vector2(-25f, 21f), new Vector2(-25f, -1f));
                foreach (float z in new[] { 3.5f, 12.35f, 17.5f })
                {
                    float u = s > 0 ? z + 1f : 21f - z;
                    bool door = Mathf.Abs(z - 12.35f) < .01f;
                    float w = door ? 1.4f : 1.5f, sill = door ? Ffl : Ffl + .55f;
                    ArchSurround(set, face, u - w * .5f, u + w * .5f, sill, Ffl + 3.1f, .28f, .06f);
                    if (door)
                    {
                        Fanlight(set, face, u, w, Ffl + 2.5f, Ffl + 3.1f, boxes);
                        var hinge = face.At(u - w * .5f, Ffl) - face.outward * .15f;
                        chateauDoors.Add((hinge, face.along, w, 2.5f, -face.outward, s > 0 ? "east side" : "west side", face.outward));
                    }
                    else { Joinery(set, face, u - w * .5f, u + w * .5f, sill, Ffl + 3.1f + w * .5f, true); WindowBlock(face, u, w, sill, Ffl + 3.1f + w * .5f, boxes); }
                    SquareSurround(set, face, u - .65f, u + .65f, Upper + .5f, Upper + 2.6f, true);
                    Joinery(set, face, u - .65f, u + .65f, Upper + .5f, Upper + 2.6f, false);
                    WindowBlock(face, u, 1.3f, Upper + .5f, Upper + 2.6f, boxes);
                }
                foreach (float z in new[] { 8f, 15f }) Lantern(set, (s > 0 ? C(25f, Ffl + 2.9f, z) : C(-25f, Ffl + 2.9f, z)) + new Vector3(s * .28f, 0, 0), 1f, new Vector3(s, 0, 0));
            }
        }

        // The central pavilion's two side bays: an arched window below, a balconied French window above, pilasters at the corners.
        static void PavilionBays(GeoSet set, Face pav, bool garden, List<(Vector3, Vector3, Quaternion)> boxes)
        {
            foreach (int s in new[] { -1, 1 })
            {
                float x = s * PavilionSideBay;
                float u = garden ? x + 7.5f : 7.5f - x;
                ArchSurround(set, pav, u - .75f, u + .75f, Ffl + .5f, Ffl + 3.1f, .3f, .07f);
                Joinery(set, pav, u - .75f, u + .75f, Ffl + .5f, Ffl + 3.85f, true);
                WindowBlock(pav, u, 1.5f, Ffl + .5f, Ffl + 3.85f, boxes);
                SquareSurround(set, pav, u - .65f, u + .65f, Upper + .1f, Upper + 2.6f, true);
                Joinery(set, pav, u - .65f, u + .65f, Upper + .1f, Upper + 2.6f, false);
                WindowBlock(pav, u, 1.3f, Upper + .1f, Upper + 2.6f, boxes);
                JulietBalcony(set, pav, u - .65f, u + .65f, Upper + .1f);
                Pilaster(set, pav.At(s > 0 ? .4f : 14.6f, Ffl + .67f), pav.outward, .6f, EaveWall - Ffl - 1.22f);
                Lantern(set, pav.At(u + (s > 0 ? 1.45f : -1.45f) * (garden ? 1f : -1f), Ffl + 2.9f, .28f), 1f, pav.outward);
            }
        }

        static void WingAndEndBays(GeoSet set, bool garden, List<(Vector3, Vector3, Quaternion)> boxes)
        {
            foreach (int s in new[] { -1, 1 })
            {
                var wing = garden ? (s < 0 ? FaceOf(new Vector2(-18f, 0f), new Vector2(-7.5f, 0f)) : FaceOf(new Vector2(7.5f, 0f), new Vector2(18f, 0f)))
                              : (s < 0 ? FaceOf(new Vector2(-7.5f, 20f), new Vector2(-18f, 20f)) : FaceOf(new Vector2(18f, 20f), new Vector2(7.5f, 20f)));
                foreach (float bx in WingBays)
                {
                    float x = s * bx;
                    float u = Vector3.Dot(C(x, 0, 0) - new Vector3(wing.origin.x, 0, wing.origin.z), wing.along);
                    bool door = garden && Mathf.Abs(bx - 12.75f) < .01f;
                    float sill = garden ? Ffl : Ffl + .45f;
                    ArchSurround(set, wing, u - .85f, u + .85f, sill, Ffl + 3.25f, .3f, .07f);
                    if (door)
                    {
                        Fanlight(set, wing, u, 1.7f, Ffl + 2.7f, Ffl + 3.25f, boxes);
                        var hinge = wing.At(u - .85f, Ffl) - wing.outward * .15f;
                        chateauDoors.Add((hinge, wing.along, 1.7f, 2.7f, -wing.outward, s < 0 ? "ballroom" : "salon", wing.outward));
                    }
                    else { Joinery(set, wing, u - .85f, u + .85f, sill, Ffl + 3.25f + .85f, true); WindowBlock(wing, u, 1.7f, sill, Ffl + 4.1f, boxes); }
                    // Upstairs: a French window on a Juliet balcony under a hood.
                    SquareSurround(set, wing, u - .7f, u + .7f, Upper + .05f, Upper + 2.75f, true);
                    Joinery(set, wing, u - .7f, u + .7f, Upper + .05f, Upper + 2.75f, false);
                    WindowBlock(wing, u, 1.4f, Upper + .05f, Upper + 2.75f, boxes);
                    JulietBalcony(set, wing, u - .7f, u + .7f, Upper + .05f);
                }
                // Lanterns on the piers between the wing's bays.
                foreach (float px in new[] { 11f, 14.5f })
                {
                    float u = Vector3.Dot(C(s * px, 0, 0) - new Vector3(wing.origin.x, 0, wing.origin.z), wing.along);
                    Lantern(set, wing.At(u, Ffl + 2.9f, .28f), 1f, wing.outward);
                }
                // The end pavilion's bay.
                var end = garden ? (s < 0 ? FaceOf(new Vector2(-25f, -1f), new Vector2(-18f, -1f)) : FaceOf(new Vector2(18f, -1f), new Vector2(25f, -1f)))
                                 : (s < 0 ? FaceOf(new Vector2(-18f, 21f), new Vector2(-25f, 21f)) : FaceOf(new Vector2(25f, 21f), new Vector2(18f, 21f)));
                float eu = Vector3.Dot(C(s * EndBay, 0, 0) - new Vector3(end.origin.x, 0, end.origin.z), end.along);
                ArchSurround(set, end, eu - 1.2f, eu + 1.2f, Ffl + .45f, Ffl + 3.35f, .38f, .08f);
                Joinery(set, end, eu - 1.2f, eu + 1.2f, Ffl + .45f, Ffl + 3.35f + 1.2f, true, .16f, 5);
                WindowBlock(end, eu, 2.4f, Ffl + .45f, Ffl + 4.55f, boxes);
                SquareSurround(set, end, eu - .8f, eu + .8f, Upper + .05f, Upper + 2.8f, false);
                Joinery(set, end, eu - .8f, eu + .8f, Upper + .05f, Upper + 2.8f, false);
                WindowBlock(end, eu, 1.6f, Upper + .05f, Upper + 2.8f, boxes);
                JulietBalcony(set, end, eu - .8f, eu + .8f, Upper + .05f, .55f);
                // A segmental-looking pediment hood: a low gable over the upper window.
                set[trim].Gable(end.At(eu, Upper + 3.05f, .12f), 2.3f, .55f, .24f, end.Rot);
                set[trim].Bevel(end.At(eu, Upper + 3.0f, .12f), new Vector3(2.4f, .1f, .26f), end.Rot, .015f);
            }
        }

        /// <summary>Glass (and the fixed panels round a door's head) block the way: one box filling the opening.</summary>
        static void WindowBlock(Face f, float u, float width, float sill, float head, List<(Vector3, Vector3, Quaternion)> boxes) =>
            boxes.Add((f.At(u, (sill + head) * .5f, -WallT * .5f), new Vector3(width, head - sill, WallT * .6f), f.Rot));

        /// <summary>The fixed glazing over a door (from the door's head up into the arch) and its collision.</summary>
        static void Fanlight(GeoSet set, Face f, float u, float width, float doorHead, float spring, List<(Vector3, Vector3, Quaternion)> boxes)
        {
            Joinery(set, f, u - width * .5f, u + width * .5f, doorHead, spring + width * .5f, true, .16f, 1, false);
            // A door frame down to the floor round the leaf.
            var fm = set[frame];
            foreach (int s in new[] { -1, 1 }) fm.Box(f.At(u + s * (width * .5f - .035f), (Ffl + doorHead) * .5f, -.16f), new Vector3(.07f, doorHead - Ffl, .12f), f.Rot);
            boxes.Add((f.At(u, (doorHead + spring + width * .3f) * .5f, -WallT * .5f), new Vector3(width, spring + width * .3f - doorHead, WallT * .6f), f.Rot));
        }

        // The giant arch's screen: a grid of glazing (six lites wide, two-thirds glass) with a door in the middle at the foot.
        static void GiantScreen(GeoSet set, Face pav, List<(Vector3, Vector3, Quaternion)> boxes)
        {
            float u0 = 7.5f - BigArchHalf, u1 = 7.5f + BigArchHalf, cu = 7.5f, r = BigArchHalf;
            const float doorW = 1.6f, doorH = 3.0f;
            float o = -.2f;
            var fm = set[frame];
            // Mullions all the way up to the spring, transoms every 1.5 m, the door's frame.
            foreach (float u in new[] { u0 + .04f, u1 - .04f, cu - doorW * .5f - .04f, cu + doorW * .5f + .04f })
                fm.Box(pav.At(u, (Ffl + BigArchSpring) * .5f, o), new Vector3(.09f, BigArchSpring - Ffl, .12f), pav.Rot);
            foreach (float u in new[] { cu - 1.55f, cu + 1.55f })
                fm.Box(pav.At(u, (Ffl + BigArchSpring) * .5f, o), new Vector3(.05f, BigArchSpring - Ffl, .08f), pav.Rot);
            for (float y = Ffl + doorH; y < BigArchSpring + .01f; y += 1.5f) fm.Box(pav.At(cu, y, o), new Vector3(u1 - u0, .08f, .12f), pav.Rot);
            fm.Box(pav.At(cu, (Ffl + doorH) * .5f + .2f, o), new Vector3(.05f, doorH - .4f, .06f), pav.Rot);
            // The arch head: a ring frame, radial bars, an inner ring.
            for (int i = 0; i < 16; i++)
            {
                float a0 = Mathf.PI * i / 16f, a1 = Mathf.PI * (i + 1) / 16f, am = (a0 + a1) * .5f;
                var radial = pav.along * Mathf.Cos(am) + Vector3.up * Mathf.Sin(am);
                float chord = 2f * r * Mathf.Sin((a1 - a0) * .5f) + .01f;
                fm.Box(pav.At(cu + Mathf.Cos(am) * (r - .05f), BigArchSpring + Mathf.Sin(am) * (r - .05f), o), new Vector3(chord, .1f, .12f), Quaternion.LookRotation(pav.outward, radial));
                fm.Box(pav.At(cu + Mathf.Cos(am) * r * .45f, BigArchSpring + Mathf.Sin(am) * r * .45f, o), new Vector3(chord * .45f, .05f, .07f), Quaternion.LookRotation(pav.outward, radial));
            }
            for (int k = 1; k < 6; k++)
            {
                float a = Mathf.PI * k / 6f;
                var radial = pav.along * Mathf.Cos(a) + Vector3.up * Mathf.Sin(a);
                fm.Box(pav.At(cu + Mathf.Cos(a) * r * .72f, BigArchSpring + Mathf.Sin(a) * r * .72f, o), new Vector3(.05f, r * .55f, .07f), Quaternion.LookRotation(pav.outward, radial));
            }
            // Glass over all of it except the door.
            var pane = new List<Vector3> { pav.At(u0, Ffl, o - .01f), pav.At(cu - doorW * .5f, Ffl, o - .01f), pav.At(cu - doorW * .5f, Ffl + doorH, o - .01f),
                pav.At(cu + doorW * .5f, Ffl + doorH, o - .01f), pav.At(cu + doorW * .5f, Ffl, o - .01f), pav.At(u1, Ffl, o - .01f), pav.At(u1, BigArchSpring, o - .01f) };
            for (int i = 1; i < 20; i++) { float a = Mathf.PI * i / 20f; pane.Add(pav.At(cu + Mathf.Cos(a) * r, BigArchSpring + Mathf.Sin(a) * r, o - .01f)); }
            pane.Add(pav.At(u0, BigArchSpring, o - .01f));
            GlassPolygon(set[glass], pane, pav.outward);
            // Collision: the screen either side of the door and over it.
            foreach (int s in new[] { -1, 1 })
            {
                float a = cu + s * (doorW * .5f + .05f), b = s < 0 ? u0 : u1;
                boxes.Add((pav.At((a + b) * .5f, (Ffl + BigArchSpring) * .5f, -WallT * .5f), new Vector3(Mathf.Abs(b - a), BigArchSpring - Ffl, WallT * .6f), pav.Rot));
            }
            boxes.Add((pav.At(cu, (Ffl + doorH + BigArchSpring + r) * .5f, -WallT * .5f), new Vector3(doorW + .1f, BigArchSpring + r - Ffl - doorH, WallT * .6f), pav.Rot));
            // The door itself, hinged on the west jamb, swinging in.
            chateauDoors.Add((pav.At(cu - doorW * .5f, Ffl, -.15f), pav.along, doorW, doorH, -pav.outward, "garden hall", pav.outward));
            // A gilded cartouche over the keystone.
            set[gold].Lathe(pav.At(cu, BigArchSpring + r + .65f, .2f) - Vector3.up * .3f, new[] { new Vector2(.2f, 0f), new Vector2(.32f, .2f), new Vector2(.3f, .45f), new Vector2(.12f, .6f), new Vector2(0f, .62f) }, 10, false, true);
        }

        /// <summary>A flat glass pane of any outline in a vertical plane (the giant screen with the door cut out of it).</summary>
        static void GlassPolygon(Geo g, List<Vector3> points, Vector3 normal)
        {
            var along = Vector3.Cross(normal, Vector3.up).normalized;
            var origin = points[0];
            var outline = points.Select(p => new Vector2(Vector3.Dot(p - origin, along), p.y - origin.y)).ToList();
            g.Shape(origin, along, Vector3.up, outline, normal);
        }

        /// <summary>The central pavilion's pediment over its middle (garden or entrance front): raking cornices, a tympanum with an
        /// oculus, acroteria with urns.</summary>
        static void Pediment(GeoSet set, float z, bool garden)
        {
            var outward = garden ? Vector3.back : Vector3.forward;
            var rot = Quaternion.LookRotation(outward);
            float half = 5.6f, height = 2.7f, baseY = CorniceTop - .05f;
            var mid = C(0f, baseY, z) + outward * .1f;
            // The tympanum (recessed) and the raking cornices (a thicker, deeper gable in front of it, hollow in the middle).
            set[limestone].Gable(mid - outward * .25f, half * 2f, height, .7f, rot);
            foreach (int s in new[] { -1, 1 })
            {
                var lo = mid + Vector3.Cross(Vector3.up, outward) * (s * half);
                var hi = mid + Vector3.up * height;
                var along = (hi - lo); float len = along.magnitude;
                // A band 0.38 m deep on the face (across the rake) and 0.6 m out of the wall, running up the rake.
                set[trim].Bevel((lo + hi) * .5f + outward * .2f + Vector3.up * .12f, new Vector3(.38f, .6f, len + .5f), Quaternion.LookRotation(along / len, outward), .04f);
            }
            set[trim].Bevel(mid + outward * .15f + Vector3.up * .1f, new Vector3(half * 2f + .4f, .25f, .6f), rot, .03f);
            // The oculus: a stone ring with glass.
            var oc = mid + Vector3.up * 1.05f + outward * .12f;
            for (int i = 0; i < 12; i++)
            {
                float a = i * Mathf.PI * 2f / 12f;
                var radial = Vector3.Cross(Vector3.up, outward) * Mathf.Cos(a) + Vector3.up * Mathf.Sin(a);
                set[trim].Bevel(oc + radial * .62f, new Vector3(.36f, .2f, .14f), Quaternion.LookRotation(outward, radial), .015f);
            }
            set[darkGlass].Disc(oc - outward * .05f, .55f, 16, outward);
            for (int k = 0; k < 6; k++)
            {
                float a = k * Mathf.PI / 3f;
                var dir = Vector3.Cross(Vector3.up, outward) * Mathf.Cos(a) + Vector3.up * Mathf.Sin(a);
                set[gold].Box(oc - outward * .032f + dir * .26f, new Vector3(.028f, .5f, .025f), Quaternion.LookRotation(outward, dir));
            }
            set[gold].Disc(oc - outward * .025f, .12f, 12, outward);
            // Urns on the corners and the apex.
            foreach (int s in new[] { -1, 1 }) Urn(set[trim], mid + Vector3.Cross(Vector3.up, outward) * (s * half) + Vector3.up * .25f, .9f);
            set[trim].Bevel(mid + Vector3.up * (height + .1f), new Vector3(.6f, .3f, .6f), rot, .03f);
            Urn(set[trim], mid + Vector3.up * (height + .25f), 1f);
        }

        // ---------------------------------------------------------------- roofs, dormers and chimneys

        static void Roofs(GeoSet set)
        {
            float eave = CorniceTop - .08f;
            // The wings: mansards (the hip ends tuck into the pavilions' roofs).
            foreach (int s in new[] { -1, 1 })
            {
                float x0 = s < 0 ? -18f : 7.5f, x1 = s < 0 ? -7.5f : 18f;
                var a = C(x0, 0, 0); var b = C(x1, 0, 20f);
                set[slate].Mansard(Mathf.Min(a.x, b.x), a.z, Mathf.Max(a.x, b.x), b.z, eave, .25f, 3.4f, 2.6f, .32f, out float ridge);
                foreach (float bx in WingBays)
                {
                    Dormer(set, C(s * bx, 0, 0), Vector3.back, eave);
                    Dormer(set, C(s * bx, 0, 20f), Vector3.forward, eave);
                }
            }
            // The end pavilions: steep hip roofs with a dormer on the garden and entrance ends, and the chimneys.
            foreach (int s in new[] { -1, 1 })
            {
                var a = C(s < 0 ? -25f : 18f, 0, -1f); var b = C(s < 0 ? -18f : 25f, 0, 21f);
                float top = set[slate].HipRoof(a.x, a.z, b.x, b.z, eave, .3f, 1.55f, set[trim]);
                Ridge(set, new Vector3((a.x + b.x) * .5f, top, a.z + 3.8f), new Vector3((a.x + b.x) * .5f, top, b.z - 3.8f));
                Dormer(set, C(s * EndBay, 0, -1f), Vector3.back, eave, true);
                Dormer(set, C(s * EndBay, 0, 21f), Vector3.forward, eave, true);
                Chimney(set, C(s * EndBay, 0, 10f), top + 2.6f);
                Chimney(set, C(s * 9.6f, 0, 14.5f), CorniceTop + 7.6f);
            }
            // The central pavilion: the tallest roof, a steep hip with a short ridge, iron cresting along the ridge.
            {
                var a = C(-7.5f, 0, -2.5f); var b = C(7.5f, 0, 22.5f);
                float top = set[slate].HipRoof(a.x, a.z, b.x, b.z, eave, .3f, 1.2f, set[trim]);
                var r0 = new Vector3((a.x + b.x) * .5f, top, a.z + 7.8f); var r1 = new Vector3((a.x + b.x) * .5f, top, b.z - 7.8f);
                Ridge(set, r0, r1);
                for (float t = 0f; t <= 1.001f; t += 1f / 14f)
                {
                    var p = Vector3.Lerp(r0, r1, t);
                    set[iron].Box(p + Vector3.up * .45f, new Vector3(.03f, .7f, .03f));
                    set[gold].Lathe(p + Vector3.up * .8f, new[] { new Vector2(.05f, 0f), new Vector2(.07f, .08f), new Vector2(0f, .2f) }, 6, false, false);
                }
                set[iron].Box((r0 + r1) * .5f + Vector3.up * .75f, new Vector3(.04f, .04f, (r1 - r0).magnitude));
                set[iron].Box((r0 + r1) * .5f + Vector3.up * .2f, new Vector3(.04f, .04f, (r1 - r0).magnitude));
            }
        }

        /// <summary>Lead-capped hip ridge between two points.</summary>
        static void Ridge(GeoSet set, Vector3 a, Vector3 b)
        {
            var d = b - a; float len = d.magnitude; if (len < .05f) return;
            set[lead].Bevel((a + b) * .5f + Vector3.up * .06f, new Vector3(.22f, .14f, len + .2f), Quaternion.LookRotation(d / len), .04f);
        }

        /// <summary>
        /// A dormer standing on the cornice in front of a roof slope: a stone front with an arched window between two little
        /// pilasters, a pediment (triangular, or a round hood on the end pavilions), slate cheeks and a little slate roof running
        /// back into the slope.
        /// </summary>
        static void Dormer(GeoSet set, Vector3 wallPoint, Vector3 outward, float eave, bool round = false, float scale = 1f)
        {
            float w = 1.6f * scale, h = 2.3f * scale, depth = 1.6f;
            var inward = -outward; var along = Vector3.Cross(Vector3.up, outward);
            var rot = Quaternion.LookRotation(outward);
            var front = new Vector3(wallPoint.x, eave, wallPoint.z) + inward * .2f;
            // Cheeks and back (slate), the front (stone, with the window hole as a frame of four pieces).
            set[slate].Box(front + inward * (depth * .5f) + Vector3.up * (h * .5f), new Vector3(w - .1f, h, depth), rot);
            float ww = .95f * scale, wh = 1.55f * scale, sill = .25f;
            set[limestone].Box(front + Vector3.up * (sill * .5f) + outward * .02f, new Vector3(w, sill, .2f), rot);
            foreach (int s in new[] { -1, 1 })
            {
                set[limestone].Box(front + along * (s * (ww * .5f + (w - ww) * .25f)) + Vector3.up * (h * .5f) + outward * .02f, new Vector3((w - ww) * .5f, h, .2f), rot);
                set[trim].Bevel(front + along * (s * (w * .5f - .07f)) + Vector3.up * (h * .5f) + outward * .1f, new Vector3(.16f, h, .12f), rot, .015f);
            }
            float spring = sill + wh - ww * .5f;
            set[limestone].Box(front + Vector3.up * ((spring + ww * .5f + h) * .5f) + outward * .02f, new Vector3(ww, h - spring - ww * .5f + .02f, .2f), rot);
            var f = new Face { origin = front + outward * .02f - along * 0f, along = along, outward = outward };
            Joinery(set, f, -ww * .5f, ww * .5f, eave + sill, eave + sill + wh, true, .08f, 2);
            ArchSurround(set, f, -ww * .5f, ww * .5f, eave + sill, eave + spring, .16f, .05f, true);
            // The pediment and the roof.
            set[trim].Bevel(front + Vector3.up * (h + .06f) + outward * .08f, new Vector3(w + .25f, .12f, .32f), rot, .02f);
            if (round)
            {
                // A round hood: a half-disc slab in stone.
                var hood = new List<Vector2>(); for (int i = 0; i <= 12; i++) { float a = Mathf.PI * i / 12f; hood.Add(new Vector2(Mathf.Cos(a) * (w * .55f), Mathf.Sin(a) * (w * .38f))); }
                set[trim].Slab(front + Vector3.up * (h + .12f) - outward * .1f, -along, Vector3.up, outward, .38f, hood);
                set[slate].Gable(front + inward * (depth * .5f) + Vector3.up * (h + .12f), w * 1.05f, w * .4f, depth, rot, false);
            }
            else
            {
                set[trim].Gable(front + Vector3.up * (h + .12f) + outward * .06f, w + .25f, .65f * scale, .34f, rot);
                set[slate].Gable(front + inward * (depth * .5f + .1f) + Vector3.up * (h + .12f), w + .1f, .6f * scale, depth, rot, false);
            }
        }

        /// <summary>A tall limestone chimney stack: a moulded cap in two steps and four clay pots.</summary>
        static void Chimney(GeoSet set, Vector3 foot, float topY, float baseY = CorniceTop + 1f)
        {
            var c = new Vector3(foot.x, 0, foot.z);
            set[limestone].Box(c + Vector3.up * ((baseY + topY) * .5f), new Vector3(1.3f, topY - baseY, 2.6f));
            set[trim].Bevel(c + Vector3.up * (topY - .9f), new Vector3(1.42f, .12f, 2.72f), Quaternion.identity, .02f);
            set[trim].Bevel(c + Vector3.up * (topY + .1f), new Vector3(1.55f, .2f, 2.85f), Quaternion.identity, .03f);
            set[trim].Bevel(c + Vector3.up * (topY + .28f), new Vector3(1.4f, .16f, 2.7f), Quaternion.identity, .025f);
            var pot = Mat("ChimneyPotTerracotta", new Color(.72f, .36f, .24f), .3f);
            for (int i = 0; i < 4; i++)
                set[pot].Lathe(c + new Vector3(0, topY + .36f, -.95f + i * .63f), new[] { new Vector2(.16f, 0f), new Vector2(.13f, .4f), new Vector2(.15f, .46f), new Vector2(.15f, .52f), new Vector2(0f, .52f) }, 10, false, false);
        }
    }
}
#endif
