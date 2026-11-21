#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using ProjectHollywood.Editor.FreakwoodHills;
using UnityEngine;
using UnityEngine.Rendering;
using Box = System.ValueTuple<UnityEngine.Vector3, UnityEngine.Vector3, UnityEngine.Quaternion>;

namespace ProjectHollywood.Editor.CristalLake
{
    // The camp's building kit: log walls pierced by doors and windows (both faces in log, saddle-notched corners), window
    // joinery with its collision, pine-board partitions, floors and ceilings with their collision, and the furniture of a
    // label's writing camp (studio desks and monitors, leather sofas, bunks, counters, gold and platinum records on the walls).
    public static partial class CristalLakeBuilder
    {
        /// <summary>A wall face: origin on the ground at the wall's start, along it, and the way out.</summary>
        struct Face
        {
            public Vector3 origin, along, outward;
            public Vector3 At(float u, float y, float depth = 0f) => new Vector3(origin.x, 0f, origin.z) + along * u + Vector3.up * y + outward * depth;
            public Quaternion Rot => Quaternion.LookRotation(outward, Vector3.up);
        }

        static Face South(float x0, float z0) => new Face { origin = new Vector3(x0, 0, z0), along = Vector3.right, outward = Vector3.back };
        static Face East(float x1, float z0) => new Face { origin = new Vector3(x1, 0, z0), along = Vector3.forward, outward = Vector3.right };
        static Face North(float x1, float z1) => new Face { origin = new Vector3(x1, 0, z1), along = Vector3.left, outward = Vector3.forward };
        static Face West(float x0, float z1) => new Face { origin = new Vector3(x0, 0, z1), along = Vector3.back, outward = Vector3.left };

        /// <summary>Four log walls round a rectangle (counter-clockwise: south, east, north, west), each with its openings (u from the
        /// wall's start corner: south from x0, east from z0, north from x1, west from z1). Both faces are log; corners notched.</summary>
        static void LogWalls(GeoSet walls, List<Box> boxes, float x0, float z0, float x1, float z1, float floor, float top, float t,
            Geo.Opening[] south, Geo.Opening[] east, Geo.Opening[] north, Geo.Opening[] west)
        {
            var g = walls[logWall];
            var sides = new[]
            {
                (new Vector3(x0, 0, z0 + t * .5f), new Vector3(x1, 0, z0 + t * .5f), south), (new Vector3(x1 - t * .5f, 0, z0), new Vector3(x1 - t * .5f, 0, z1), east),
                (new Vector3(x1, 0, z1 - t * .5f), new Vector3(x0, 0, z1 - t * .5f), north), (new Vector3(x0 + t * .5f, 0, z1), new Vector3(x0 + t * .5f, 0, z0), west),
            };
            foreach (var (a, b, o) in sides)
            {
                Geo.Wall(g, g, a, b, floor, top, t, o, boxes, 8, true);
                // Real round logs on the outside (the wall's texture still shows them on the inside).
                LogRounds(walls, a, b, floor, top, t, o);
            }
        }

        static void LogCorners(GeoSet set, float x0, float z0, float x1, float z1, float floor, float top)
        {
            LogCorner(set, new Vector3(x0, 0, z0), floor, top, Vector3.left, Vector3.back);
            LogCorner(set, new Vector3(x1, 0, z0), floor, top, Vector3.right, Vector3.back);
            LogCorner(set, new Vector3(x1, 0, z1), floor, top, Vector3.right, Vector3.forward);
            LogCorner(set, new Vector3(x0, 0, z1), floor, top, Vector3.left, Vector3.forward);
        }

        static Material LitBlind() => Mat("LitBlind", new Color(.78f, .66f, .50f), .22f, 0f, null, null, new Color(.42f, .27f, .12f));

        /// <summary>A window's frame, cross bars and glass in an opening (u0..u1, sill..head) set a little into the wall, with the
        /// opening's collision; <paramref name="setBack"/> into the wall from its outer face.</summary>
        static void Window(GeoSet set, Face f, float u0, float u1, float sill, float head, List<Box> boxes, float wall = .3f, bool lit = false)
        {
            float u = (u0 + u1) * .5f, w = u1 - u0, h = head - sill, d = -wall * .45f;
            var r = f.Rot;
            set[frame].RBox(f.At(u, sill + .03f, d), new Vector3(w, .06f, .1f), r);
            set[frame].RBox(f.At(u, head - .03f, d), new Vector3(w, .06f, .1f), r);
            set[frame].RBox(f.At(u0 + .03f, (sill + head) * .5f, d), new Vector3(.06f, h, .1f), r);
            set[frame].RBox(f.At(u1 - .03f, (sill + head) * .5f, d), new Vector3(.06f, h, .1f), r);
            set[frame].RBox(f.At(u, (sill + head) * .5f, d), new Vector3(.04f, h, .06f), r);
            set[frame].RBox(f.At(u, sill + h * .55f, d), new Vector3(w, .04f, .06f), r);
            // (Polish 2026-11-07: a "lit" window used to be an opaque glowing pane: from outside it hid the furnished, lamplit room
            // behind it, and from inside it was a glowing yellow slab instead of the night. Every room behind these has its own
            // lights now, so it is glass: the lamplight shows through from outside, the dark woods from inside.)
            set[lit ? Mat("RoomGlass", new Color(.55f, .58f, .58f, .13f), .95f) : glass].RBox(f.At(u, (sill + head) * .5f, d), new Vector3(w - .06f, h - .06f, .012f), r);   // clear, or the dark window glass swallowed the room light
            // Carved wood valance + angled venetian blind slats so lamplit windows read warmly from outside without forming an opaque cardboard block inside.
            if (lit)
            {
                float blind = (h - .06f) * .36f, top = head - .035f, zOff = d - .046f;
                set[frame].RBox(f.At(u, top - .022f, zOff - .004f), new Vector3(w - .04f, .05f, .034f), r);
                const int slats = 5;
                var slatRot = r * Quaternion.Euler(26f, 0f, 0f);
                for (int s = 0; s < slats; s++)
                {
                    float sy = top - .065f - s * ((blind - .08f) / Mathf.Max(1, slats - 1));
                    set[LitBlind()].RBox(f.At(u, sy, zOff), new Vector3(w - .08f, .034f, .007f), slatRot);
                }
                foreach (float cu in new[] { -.28f * (w - .1f), .28f * (w - .1f) })
                    set[frame].RBox(f.At(u + cu, top - blind * .5f, zOff), new Vector3(.012f, blind, .012f), r);
                set[frame].RBox(f.At(u, top - blind - .01f, zOff), new Vector3(w - .07f, .024f, .022f), r);
            }
            // Sill outside.
            set[planks].RBox(f.At(u, sill - .04f, .04f), new Vector3(w + .16f, .07f, .18f), r);
            boxes?.Add((f.At(u, (sill + head) * .5f, d), new Vector3(w, h, .2f), r));
        }

        /// <summary>A pine-board partition with timber wainscoting, chair rail, baseboard, crown frieze and cased doorways.</summary>
        static void Partition(GeoSet set, List<Box> boxes, Vector3 a, Vector3 b, float floor, float top, params Geo.Opening[] openings)
        {
            Geo.Wall(set[plaster], set[plaster], a, b, floor, top, .14f, openings, boxes, 6, true);
            var span = b - a; span.y = 0; float len = span.magnitude; if (len < .05f) return;
            var dir = span / len;
            var nrm = Vector3.Cross(Vector3.up, dir);
            var rot = Quaternion.LookRotation(nrm);
            var wallTrim = walnutOr();
            // Continuous crown frieze beam along the top of the partition on both faces.
            set[logEnd].RBox(new Vector3(a.x, 0, a.z) + dir * (len * .5f) + Vector3.up * (top - .08f), new Vector3(len + .02f, .16f, .21f), rot);
            // Collect solid wall segments between openings for baseboard, dado panelling and chair rail.
            var sorted = openings.OrderBy(o => o.u0).ToArray();
            var segs = new List<(float u0, float u1)>();
            float cur = 0f;
            foreach (var o in sorted)
            {
                if (o.u0 > cur + .06f) segs.Add((cur, o.u0));
                cur = Mathf.Max(cur, o.u1);
            }
            if (len > cur + .06f) segs.Add((cur, len));
            foreach (var (s0, s1) in segs)
            {
                float w = s1 - s0, mid = (s0 + s1) * .5f;
                Vector3 at = new Vector3(a.x, 0, a.z) + dir * mid;
                set[logEnd].RBox(at + Vector3.up * (floor + .065f), new Vector3(w, .13f, .19f), rot);
                set[wallTrim].RBox(at + Vector3.up * (floor + .56f), new Vector3(w, .88f, .165f), rot);
                set[logEnd].RBox(at + Vector3.up * (floor + 1.03f), new Vector3(w, .07f, .2f), rot);
                for (float u = s0 + .22f; u < s1 - .14f; u += .38f)
                    set[logEnd].RBox(new Vector3(a.x, 0, a.z) + dir * u + Vector3.up * (floor + .56f), new Vector3(.04f, .86f, .18f), rot);
            }
            // Door casings with plinth blocks and a chamfered transom header round each opening.
            foreach (var o in openings)
            {
                foreach (float u in new[] { o.u0 - .055f, o.u1 + .055f })
                {
                    set[logEnd].RBox(new Vector3(a.x, 0, a.z) + dir * u + Vector3.up * (o.sill + .08f), new Vector3(.13f, .16f, .225f), rot);
                    set[planks].RBox(new Vector3(a.x, 0, a.z) + dir * u + Vector3.up * (o.sill + (o.head - o.sill) * .5f), new Vector3(.11f, o.head - o.sill + .12f, .205f), rot);
                }
                set[logEnd].RBox(new Vector3(a.x, 0, a.z) + dir * ((o.u0 + o.u1) * .5f) + Vector3.up * (o.head + .06f), new Vector3(o.u1 - o.u0 + .34f, .12f, .225f), rot);
            }
        }

        /// <summary>A floor slab: plank top at <paramref name="y"/>, collision down into the ground.</summary>
        static void Floor(GeoSet set, List<Box> boxes, float x0, float z0, float x1, float z1, float y, Material top = null, float depth = 1.4f)
        {
            set[top ?? floorBoards].Quad(new Vector3(x0, y + .005f, z0), new Vector3(x1, y + .005f, z0), new Vector3(x1, y + .005f, z1), new Vector3(x0, y + .005f, z1), Vector3.up);
            // The slab's sides above the ground (it stands on the terrain).
            set[fieldStone].RBox(new Vector3((x0 + x1) * .5f, y - .5f, (z0 + z1) * .5f), new Vector3(x1 - x0, 1f, z1 - z0), Quaternion.identity, false, false);
            boxes.Add((new Vector3((x0 + x1) * .5f, y - depth * .5f, (z0 + z1) * .5f), new Vector3(x1 - x0, depth, z1 - z0), Quaternion.identity));
        }

        static void Ceiling(GeoSet set, List<Box> boxes, float x0, float z0, float x1, float z1, float y)
        {
            // Extend 18 cm into the outer walls so no sliver of night sky or moonlight leaks at the eaves.
            set[ceilingWood].Quad(new Vector3(x0 - .18f, y - .01f, z0 - .18f), new Vector3(x1 + .18f, y - .01f, z0 - .18f), new Vector3(x1 + .18f, y - .01f, z1 + .18f), new Vector3(x0 - .18f, y - .01f, z1 + .18f), Vector3.down);
            boxes.Add((new Vector3((x0 + x1) * .5f, y + .1f, (z0 + z1) * .5f), new Vector3(x1 - x0, .2f, z1 - z0), Quaternion.identity));
            // Perimeter crown beams hugging all four outer wall edges to finish the wall-to-ceiling seam.
            foreach (float z in new[] { z0 + .06f, z1 - .06f })
                set[logEnd].RBox(new Vector3((x0 + x1) * .5f, y - .08f, z), new Vector3(x1 - x0 + .08f, .16f, .14f), Quaternion.identity);
            foreach (float x in new[] { x0 + .06f, x1 - .06f })
                set[logEnd].RBox(new Vector3(x, y - .08f, (z0 + z1) * .5f), new Vector3(.14f, .16f, z1 - z0 + .08f), Quaternion.identity);
            // Cross beams with forged iron joist stirrups at the bearing walls.
            for (float x = x0 + 1.8f; x < x1 - .5f; x += 2.4f)
            {
                set[logEnd].RBox(new Vector3(x, y - .12f, (z0 + z1) * .5f), new Vector3(.22f, .22f, z1 - z0), Quaternion.identity);
                foreach (float z in new[] { z0 + .16f, z1 - .16f })
                    set[iron].RBox(new Vector3(x, y - .12f, z), new Vector3(.25f, .25f, .08f), Quaternion.identity);
            }
        }

        // ---------------------------------------------------------------- furniture

        static void Sofa(GeoSet set, List<Box> boxes, Vector3 foot, Vector3 facing, float length, Material upholstery, bool rounded = false)
        {
            var r = Quaternion.LookRotation(facing); var side = r * Vector3.right;
            bool soft = rounded || upholstery == leather || upholstery == whiteLeather;
            void Part(Vector3 c, Vector3 size, float chamfer, float round, float crown = 0f)
            {
                if (soft) set[upholstery].Soft(c, size, r, round, crown); else set[upholstery].Bevel(c, size, r, chamfer);
            }
            Part(foot + Vector3.up * .22f, new Vector3(length, .44f, .9f), .04f, .07f);
            Part(foot + Vector3.up * .5f - facing * .4f, new Vector3(length, .62f, .2f), .05f, .09f);
            foreach (int s in new[] { -1, 1 }) Part(foot + side * (s * (length * .5f - .1f)) + Vector3.up * .35f, new Vector3(.2f, .3f, .9f), .04f, .09f, .012f);
            for (int i = 0; i < 3; i++) Part(foot + side * ((i - 1) * length / 3.2f) + Vector3.up * .5f + facing * .05f, new Vector3(length / 3.3f, .12f, .7f), .05f, .055f, .025f);
            boxes.Add((foot + Vector3.up * .4f, new Vector3(length, .8f, .9f), r));
        }

        /// <summary>A size given in a rotation's own frame stays as it is (Geo boxes take their own rotation): a no-op for readability.</summary>
        static Vector3 Rotated(this Vector3 size, Quaternion r) => size;

        static void Table(GeoSet set, List<Box> boxes, Vector3 foot, Vector2 size, float height, Material top, Material legs, float yaw = 0f)
        {
            var r = Quaternion.Euler(0, yaw, 0);
            set[top].Bevel(foot + Vector3.up * (height - .03f), new Vector3(size.x, .06f, size.y), r, .01f);
            foreach (int sx in new[] { -1, 1 }) foreach (int sz in new[] { -1, 1 })
                set[legs].RBox(foot + r * new Vector3(sx * (size.x * .5f - .07f), (height - .06f) * .5f, sz * (size.y * .5f - .07f)), new Vector3(.06f, height - .06f, .06f), r);
            boxes?.Add((foot + Vector3.up * height * .5f, new Vector3(size.x, height, size.y), r));
        }

        static void Counter(GeoSet set, List<Box> boxes, Vector3 a, Vector3 b, float depth, Material top, Material body, float height = .92f)
        {
            var dir = b - a; float len = dir.magnitude; dir /= len; var r = Quaternion.LookRotation(Vector3.Cross(dir, Vector3.up));
            var mid = (a + b) * .5f;
            set[body].RBox(mid + Vector3.up * (height - .04f) * .5f, new Vector3(len, height - .04f, depth), Quaternion.LookRotation(Vector3.Cross(Vector3.up, dir)));
            set[top].Bevel(mid + Vector3.up * (height - .02f), new Vector3(len + .04f, .05f, depth + .04f), Quaternion.LookRotation(Vector3.Cross(Vector3.up, dir)), .01f);
            boxes.Add((mid + Vector3.up * height * .5f, new Vector3(len, height, depth), Quaternion.LookRotation(Vector3.Cross(Vector3.up, dir))));
        }

        /// <summary>A gold or platinum record in a black frame, flat on a wall face (centre, outward normal).</summary>
        static void Record(GeoSet set, Vector3 centre, Vector3 outward, bool platinumDisc, float size = .55f)
        {
            RangerAndWestPropShapes.Append(set[blackPaint], LodgePropShapes.RecordFrameAndLabel(centre, outward, size));
            RangerAndWestPropShapes.Append(set[cream], LodgePropShapes.RecordPlaque(centre, outward, size));
            RangerAndWestPropShapes.Append(set[platinumDisc ? platinum : gold], LodgePropShapes.RecordDisc(centre, outward, size));
        }

        /// <summary>A studio: the mixing desk with its faders, two monitors and the screens (the desk's front at <paramref name="foot"/>,
        /// facing the engineer's way).</summary>
        static void MixingDesk(GeoSet set, List<Box> boxes, Vector3 foot, Vector3 facing, float width = 2.2f)
        {
            var r = Quaternion.LookRotation(facing); var side = r * Vector3.right;
            var c = foot - facing * .4f;
            RangerAndWestPropShapes.Append(set[blackPaint], CabinAndStudioPropShapes.MixingDeskBase(foot, facing, width));
            var slope = r * Quaternion.Euler(-14f, 0, 0);
            var consoleGrey = Mat("ConsoleGrey", new Color(.16f, .16f, .17f), .5f, .3f);
            RangerAndWestPropShapes.Append(set[consoleGrey], CabinAndStudioPropShapes.MixingConsoleSurface(foot, facing, width));
            for (int i = 0; i < 18; i++) set[cream].RBox(c + side * ((i - 8.5f) * (width - .3f) / 18f) + Vector3.up * .87f + facing * .1f, new Vector3(.025f, .02f, .06f), slope);
            for (int i = 0; i < 18; i++) set[glowRed].RBox(c + side * ((i - 8.5f) * (width - .3f) / 18f) + Vector3.up * .9f - facing * .15f, new Vector3(.015f, .012f, .015f), slope);
            foreach (int s in new[] { -1, 1 })
                set[blackPaint].Bevel(c + side * (s * (width * .5f - .15f)) + Vector3.up * 1.12f - facing * .25f, new Vector3(.24f, .38f, .26f), r, .02f);
            RangerAndWestPropShapes.Append(set[Mat("SpeakerCone", new Color(.3f, .3f, .3f), .4f)], CabinAndStudioPropShapes.StudioMonitorsSpeakerCones(foot, facing, width));
            set[blackPaint].RBox(c + Vector3.up * 1.15f - facing * .3f, new Vector3(.9f, .52f, .04f), r);
            set[Mat("MonitorDark", new Color(.03f, .04f, .06f), .85f)].RBox(c + Vector3.up * 1.15f - facing * .278f, new Vector3(.84f, .46f, .005f), r);
            // Studio DAW track timeline & meters inside the monitor frame instead of a flat glowing slab.
            for (int lane = 0; lane < 5; lane++)
            {
                float ly = 1.02f + lane * .065f;
                float bw = .22f + ((lane * 17) % 5) * .08f;
                float bx = -.34f + bw * .5f + (lane % 2) * .12f;
                set[glowScreen].RBox(c + side * bx + Vector3.up * ly - facing * .273f, new Vector3(bw, .032f, .004f), r);
            }
            set[gold].RBox(c + Vector3.up * 1.35f - facing * .273f, new Vector3(.76f, .016f, .004f), r);
            boxes.Add((c + Vector3.up * .45f, new Vector3(width, .9f, .78f), r));
        }

        static void Bunk(GeoSet set, List<Box> boxes, Vector3 foot, Vector3 along, Material blanket)
        {
            var r = Quaternion.LookRotation(along);
            foreach (float y in new[] { .35f, 1.55f })
            {
                set[planks].RBox(foot + Vector3.up * y, new Vector3(1f, .12f, 2.05f), r);
                set[Mat("Mattress", new Color(.75f, .72f, .66f), .1f)].Soft(foot + Vector3.up * (y + .14f), new Vector3(.92f, .16f, 1.95f), r, .06f, .012f);
                set[blanket].Soft(foot + Vector3.up * (y + .23f) + along * .2f, new Vector3(.95f, .05f, 1.4f), r, .024f, .008f);
            }
            foreach (int sx in new[] { -1, 1 }) foreach (int sz in new[] { -1, 1 })
                set[logEnd].RBox(foot + r * new Vector3(sx * .5f, .95f, sz * 1.02f), new Vector3(.08f, 1.9f, .08f), r);
            boxes.Add((foot + Vector3.up * .95f, new Vector3(1.05f, 1.9f, 2.1f), r));
        }

        /// <summary>A stone fireplace on a wall (its back on the wall face, facing into the room), with a chimney breast to the ceiling.</summary>
        static void Fireplace(GeoSet set, List<Box> boxes, Vector3 foot, Vector3 facing, float ceilingY, bool lit)
        {
            var r = Quaternion.LookRotation(facing); var side = r * Vector3.right;
            set[fieldStone].Bevel(foot + Vector3.up * (ceilingY * .5f) + facing * .4f, new Vector3(2.4f, ceilingY, .8f), r, .05f);
            set[blackPaint].RBox(foot + Vector3.up * .55f + facing * .79f, new Vector3(1.1f, .8f, .02f), r);
            // Forged iron surround frame, mantel corbel brackets, twin andirons & glowing crossed firelogs.
            set[iron].RBox(foot + Vector3.up * .96f + facing * .805f, new Vector3(1.26f, .07f, .04f), r);
            foreach (int s in new[] { -1, 1 })
            {
                set[iron].RBox(foot + side * (s * .59f) + Vector3.up * .55f + facing * .805f, new Vector3(.08f, .84f, .04f), r);
                set[walnutOr()].Bevel(foot + side * (s * .82f) + Vector3.up * 1.17f + facing * .82f, new Vector3(.14f, .24f, .18f), r, .02f);
                set[iron].RBox(foot + side * (s * .28f) + Vector3.up * .18f + facing * .62f, new Vector3(.05f, .05f, .34f), r);
                set[iron].RBox(foot + side * (s * .28f) + Vector3.up * .26f + facing * .76f, new Vector3(.06f, .22f, .06f), r);
            }
            set[walnutOr()].RBox(foot + Vector3.up * 1.35f + facing * .86f, new Vector3(2.6f, .14f, .3f), r);
            set[fieldStone].RBox(foot + Vector3.up * .06f + facing * 1.1f, new Vector3(2.6f, .12f, .7f), r);
            if (lit)
            {
                var ember = Mat("Embers", new Color(1f, .45f, .15f), .2f, 0f, null, null, new Color(3f, 1f, .25f));
                set[ember].RBox(foot + Vector3.up * .2f + facing * .6f, new Vector3(.8f, .12f, .3f), r);
                foreach (int s in new[] { -1, 1 })
                    Tube(set[logBark], foot + side * (s * .38f) + Vector3.up * .23f + facing * .55f, foot - side * (s * .28f) + Vector3.up * .35f + facing * .66f, .065f, 7);
            }
            boxes.Add((foot + Vector3.up * (ceilingY * .5f) + facing * .45f, new Vector3(2.6f, ceilingY, .9f), r));
        }

        /// <summary>A camera on a tripod with its little red recording light, pointed at nothing in particular.</summary>
        static void TripodCamera(GeoSet set, Vector3 foot, float yaw)
        {
            RangerAndWestPropShapes.Append(set[blackPaint], PartyAndStudioFurnishingShapes.TripodCameraBlack(foot, yaw));
            RangerAndWestPropShapes.Append(set[glowScreen], PartyAndStudioFurnishingShapes.TripodCameraScreen(foot, yaw));
            RangerAndWestPropShapes.Append(set[glowRed], PartyAndStudioFurnishingShapes.TripodCameraRecordingLight(foot, yaw));
        }

        /// <summary>
        /// A canvas bell tent, its doorway facing <paramref name="yaw"/>: a short wall with a darker sod cloth at the foot, a roof that
        /// sags between the wall and the peak (shaded smooth), an eave valance, an A-shaped doorway two bays either side of the yaw
        /// with its flaps rolled back, guy ropes out to pegs, the centre pole with a brass finial; inside, a groundsheet, two
        /// sleeping bags with pillows and a crate. A <paramref name="lit"/> tent's canvas glows from the lantern inside.
        /// </summary>
        static void LegacyBellTent(GeoSet set, Vector3 foot, float radius, float yaw, bool lit = false)
        {
            const int seg = 24, rows = 6; const float wallH = .75f, peak = 3.1f, sag = .16f, doorTop = 1.95f;
            var fabric = Tex(WpTex + "Fabric076", "_NormalGL");
            var outer = lit ? Mat("BellTentCanvasLit", new Color(.82f, .72f, .56f), .12f, 0f, null, fabric, new Color(.34f, .19f, .07f), .45f)
                            : Mat("BellTentCanvas", new Color(.72f, .67f, .56f), .12f, 0f, null, fabric, null, .45f);
            var inner = lit ? Mat("BellTentInsideLit", new Color(.62f, .5f, .36f), .1f, 0f, null, null, new Color(.22f, .12f, .04f))
                            : Mat("BellTentInside", new Color(.46f, .41f, .32f), .1f);
            var sod = Mat("BellTentSodCloth", new Color(.2f, .22f, .16f), .25f);
            var rope = Mat("TentRope", new Color(.55f, .48f, .36f), .1f);
            float yawR = yaw * Mathf.Deg2Rad;
            Vector3 Dir(float a) => new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
            float A(int i) => i / (float)seg * Mathf.PI * 2f + yawR;     // bay i runs A(i)..A(i+1)
            bool Door(int i) { i = ((i % seg) + seg) % seg; return i < 2 || i >= seg - 2; }
            float H(float t) => wallH + (peak - wallH) * t;
            float R(float t) => Mathf.Max(.06f, radius * 1.03f * (1f - t) - sag * Mathf.Sin(Mathf.PI * t));
            Vector3 P(float a, float t) => foot + Dir(a) * R(t) + Vector3.up * H(t);
            // The surface of revolution's normal: out along the slope, up by how fast the radius shrinks.
            Vector3 N(float a, float t) => (Dir(a) * (peak - wallH) + Vector3.up * (radius * 1.03f + sag * Mathf.PI * Mathf.Cos(Mathf.PI * t))).normalized;
            void Smooth(Geo g, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 na, Vector3 nb, Vector3 nc, Vector3 nd)
            { g.TriSmooth(a, b, c, na, nb, nc); g.TriSmooth(a, c, d, na, nc, nd); }

            for (int i = 0; i < seg; i++)
            {
                float a0 = A(i), a1 = A(i + 1);
                Vector3 d0 = Dir(a0), d1 = Dir(a1);
                if (!Door(i))
                {
                    // The wall (leaning in a touch), the sod cloth at its foot, the valance hanging off the eave.
                    Vector3 b0 = foot + d0 * radius, b1 = foot + d1 * radius, t0 = foot + d0 * radius * .985f + Vector3.up * wallH, t1 = foot + d1 * radius * .985f + Vector3.up * wallH;
                    Smooth(set[outer], b0, b1, t1, t0, d0, d1, d1, d0);
                    set[inner].Quad(b0, b1, t1, t0, -(d0 + d1).normalized);
                    set[sod].Quad(b0 + d0 * .006f, b1 + d1 * .006f, b1 + d1 * .006f + Vector3.up * .14f, b0 + d0 * .006f + Vector3.up * .14f, (d0 + d1).normalized);
                    Vector3 v0 = foot + d0 * radius * 1.06f + Vector3.up * (wallH - .02f), v1 = foot + d1 * radius * 1.06f + Vector3.up * (wallH - .02f);
                    Vector3 w0 = foot + d0 * radius * 1.075f + Vector3.up * (wallH - .26f), w1 = foot + d1 * radius * 1.075f + Vector3.up * (wallH - .26f);
                    Smooth(set[outer], w0, w1, v1, v0, d0, d1, d1, d0);
                    set[inner].Quad(w0, w1, v1, v0, -(d0 + d1).normalized);
                }
                // The roof, row by row; the doorway's bays are open up to the door head.
                for (int k = 0; k < rows; k++)
                {
                    float ta = k / (float)rows, tb = (k + 1f) / rows;
                    if (Door(i) && H(tb) <= doorTop + .01f) continue;
                    Vector3 p00 = P(a0, ta), p10 = P(a1, ta), p11 = P(a1, tb), p01 = P(a0, tb);
                    Smooth(set[outer], p00, p10, p11, p01, N(a0, ta), N(a1, ta), N(a1, tb), N(a0, tb));
                    set[inner].Quad(p00, p10, p11, p01, -N((a0 + a1) * .5f, (ta + tb) * .5f));
                }
            }
            // The door flaps rolled back up each side of the doorway, and the rolled head across its top.
            int headRow = 0; while (H((headRow + 1f) / rows) <= doorTop + .01f) headRow++;
            float tHead = (headRow + 1f) / rows;
            foreach (float a in new[] { A(2), A(seg - 2) })
            {
                Tube(set[outer], foot + Dir(a) * radius + Vector3.up * .05f, foot + Dir(a) * radius * .985f + Vector3.up * wallH, .075f, 7);
                Tube(set[outer], foot + Dir(a) * radius * .985f + Vector3.up * wallH, P(a, tHead), .075f, 7);
            }
            for (int i = seg - 2; i < seg + 2; i++) Tube(set[outer], P(A(i), tHead) + Vector3.down * .05f, P(A(i + 1), tHead) + Vector3.down * .05f, .06f, 6);
            // Guy ropes from just above the eave out to pegs, every other bay away from the doorway.
            for (int i = 0; i < seg; i += 2)
            {
                if (Door(i) || Door(i - 1)) continue;
                float a = A(i);
                var from = P(a, .1f);
                var peg = foot + Dir(a) * (radius + 1.45f); peg.y = Height(peg.x, peg.z);
                Tube(set[rope], from, peg + Vector3.up * .12f, .009f, 3, false);
                set[steel].RBox(peg + Vector3.up * .06f, new Vector3(.03f, .2f, .03f), Quaternion.LookRotation(Dir(a)) * Quaternion.Euler(-25f, 0, 0));
                set[planks].RBox(Vector3.Lerp(peg + Vector3.up * .12f, from, .12f), new Vector3(.025f, .025f, .09f), Quaternion.LookRotation(from - peg));
            }
            // The pole and its finial.
            set[planks].RCylinder(foot, .05f, peak + .12f, 8);
            set[brass].RLathe(foot + Vector3.up * (peak + .1f), new[] { new Vector2(.05f, 0f), new Vector2(.075f, .05f), new Vector2(.04f, .12f), new Vector2(0f, .2f) }, 8);
            // Inside: the groundsheet, two sleeping bags along the back with pillows, a crate by the pole.
            var face = Quaternion.Euler(0f, yaw, 0f);
            set[Mat("Groundsheet", new Color(.1f, .14f, .1f), .35f)].FaceDisc(foot + Vector3.up * .025f, radius * .96f, seg, Vector3.up);
            var bags = new[] { Mat("SleepingBagRed", new Color(.42f, .07f, .06f), .45f), Mat("SleepingBagNavy", new Color(.08f, .1f, .2f), .45f) };
            for (int b = 0; b < 2; b++)
            {
                var c = foot + face * new Vector3((b - .5f) * .95f, 0f, -.85f);
                var r = face * Quaternion.Euler(0f, (b - .5f) * 14f, 0f);
                set[bags[b]].Soft(c + Vector3.up * .09f, new Vector3(.72f, .13f, 1.9f), r, .06f, .02f);
                set[bags[b]].Soft(c + Vector3.up * .15f + r * new Vector3(0f, 0f, .55f), new Vector3(.74f, .05f, .7f), r * Quaternion.Euler(4f, 0f, 0f), .024f, .01f);
                set[cream].Soft(c + Vector3.up * .16f + r * new Vector3(0f, 0f, -.8f), new Vector3(.48f, .11f, .3f), r, .05f, .02f);
            }
            // Slatted wood camp crate by the center pole topped with a framed brass/iron hurricane lantern.
            var crateC = foot + face * new Vector3(.55f, 0f, .35f);
            var crateR = face * Quaternion.Euler(0f, 20f, 0f);
            Vector3 Cr(float x, float y, float z) => crateC + crateR * new Vector3(x, y, z);
            set[frame].RBox(Cr(0f, .19f, 0f), new Vector3(.41f, .34f, .31f), crateR);
            foreach (int sx in new[] { -1, 1 }) foreach (int sz in new[] { -1, 1 })
                set[planks].RBox(Cr(sx * .205f, .195f, sz * .155f), new Vector3(.038f, .38f, .038f), crateR);
            for (int rIdx = 0; rIdx < 3; rIdx++)
            {
                float sy = .065f + rIdx * .125f;
                foreach (int sz in new[] { -1, 1 }) set[planks].RBox(Cr(0f, sy, sz * .165f), new Vector3(.44f, .078f, .022f), crateR);
                foreach (int sx in new[] { -1, 1 }) set[planks].RBox(Cr(sx * .218f, sy, 0f), new Vector3(.022f, .078f, .34f), crateR);
            }
            for (int s = -1; s <= 1; s++) set[planks].RBox(Cr(0f, .392f, s * .108f), new Vector3(.46f, .024f, .098f), crateR);
            var lanBase = Cr(0f, .405f, 0f);
            set[iron].RLathe(lanBase, new[] { new Vector2(.072f, 0f), new Vector2(.076f, .022f), new Vector2(.062f, .055f), new Vector2(.045f, .062f) }, 12);
            set[brass].RLathe(lanBase + Vector3.up * .058f, new[] { new Vector2(.048f, 0f), new Vector2(.048f, .016f) }, 12);
            set[lanternGlow].RLathe(lanBase + Vector3.up * .072f, new[] { new Vector2(.034f, 0f), new Vector2(.044f, .048f), new Vector2(.036f, .105f), new Vector2(.026f, .12f) }, 10);
            for (int w = 0; w < 4; w++)
            {
                var off = Quaternion.Euler(0f, yaw + w * 90f + 45f, 0f) * Vector3.forward * .052f;
                Tube(set[iron], lanBase + Vector3.up * .055f + off, lanBase + Vector3.up * .195f + off * .85f, .005f, 4, false);
            }
            set[iron].RLathe(lanBase + Vector3.up * .19f, new[] { new Vector2(.065f, 0f), new Vector2(.038f, .035f), new Vector2(.022f, .055f), new Vector2(0f, .062f) }, 12);
            Tube(set[brass], lanBase + Vector3.up * .24f - face * Vector3.right * .04f, lanBase + Vector3.up * .24f + face * Vector3.right * .04f, .005f, 4);
        }
    }
}
#endif
