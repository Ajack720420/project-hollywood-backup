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

        /// <summary>A window's frame, cross bars and glass in an opening (u0..u1, sill..head) set a little into the wall, with the
        /// opening's collision; <paramref name="setBack"/> into the wall from its outer face.</summary>
        static void Window(GeoSet set, Face f, float u0, float u1, float sill, float head, List<Box> boxes, float wall = .3f, bool lit = false)
        {
            float u = (u0 + u1) * .5f, w = u1 - u0, h = head - sill, d = -wall * .45f;
            var r = f.Rot;
            set[frame].Box(f.At(u, sill + .03f, d), new Vector3(w, .06f, .1f), r);
            set[frame].Box(f.At(u, head - .03f, d), new Vector3(w, .06f, .1f), r);
            set[frame].Box(f.At(u0 + .03f, (sill + head) * .5f, d), new Vector3(.06f, h, .1f), r);
            set[frame].Box(f.At(u1 - .03f, (sill + head) * .5f, d), new Vector3(.06f, h, .1f), r);
            set[frame].Box(f.At(u, (sill + head) * .5f, d), new Vector3(.04f, h, .06f), r);
            set[frame].Box(f.At(u, sill + h * .55f, d), new Vector3(w, .04f, .06f), r);
            set[lit ? Mat("LitWindow", new Color(1f, .72f, .42f), .9f, 0f, null, null, new Color(1.6f, .95f, .45f)) : glass].Box(f.At(u, (sill + head) * .5f, d), new Vector3(w - .06f, h - .06f, .012f), r);
            // Sill outside.
            set[planks].Box(f.At(u, sill - .04f, .04f), new Vector3(w + .16f, .07f, .18f), r);
            boxes?.Add((f.At(u, (sill + head) * .5f, d), new Vector3(w, h, .2f), r));
        }

        /// <summary>A pine-board partition from a to b with doorway openings (u from a).</summary>
        static void Partition(GeoSet set, List<Box> boxes, Vector3 a, Vector3 b, float floor, float top, params Geo.Opening[] openings)
        {
            Geo.Wall(set[plaster], set[plaster], a, b, floor, top, .14f, openings, boxes, 6, true);
            // Door casings round each opening.
            var dir = (b - a); dir.y = 0; dir.Normalize(); var rot = Quaternion.LookRotation(Vector3.Cross(Vector3.up, dir));
            foreach (var o in openings)
            {
                foreach (float u in new[] { o.u0 - .05f, o.u1 + .05f })
                    set[planks].Box(new Vector3(a.x, 0, a.z) + dir * u + Vector3.up * (o.sill + (o.head - o.sill) * .5f), new Vector3(.1f, o.head - o.sill + .1f, .2f), rot);
                set[planks].Box(new Vector3(a.x, 0, a.z) + dir * ((o.u0 + o.u1) * .5f) + Vector3.up * (o.head + .05f), new Vector3(o.u1 - o.u0 + .3f, .1f, .2f), rot);
            }
        }

        /// <summary>A floor slab: plank top at <paramref name="y"/>, collision down into the ground.</summary>
        static void Floor(GeoSet set, List<Box> boxes, float x0, float z0, float x1, float z1, float y, Material top = null, float depth = 1.4f)
        {
            set[top ?? floorBoards].Quad(new Vector3(x0, y + .005f, z0), new Vector3(x1, y + .005f, z0), new Vector3(x1, y + .005f, z1), new Vector3(x0, y + .005f, z1), Vector3.up);
            // The slab's sides above the ground (it stands on the terrain).
            set[fieldStone].Box(new Vector3((x0 + x1) * .5f, y - .5f, (z0 + z1) * .5f), new Vector3(x1 - x0, 1f, z1 - z0), Quaternion.identity, false, false);
            boxes.Add((new Vector3((x0 + x1) * .5f, y - depth * .5f, (z0 + z1) * .5f), new Vector3(x1 - x0, depth, z1 - z0), Quaternion.identity));
        }

        static void Ceiling(GeoSet set, List<Box> boxes, float x0, float z0, float x1, float z1, float y)
        {
            set[ceilingWood].Quad(new Vector3(x0, y - .01f, z0), new Vector3(x1, y - .01f, z0), new Vector3(x1, y - .01f, z1), new Vector3(x0, y - .01f, z1), Vector3.down);
            boxes.Add((new Vector3((x0 + x1) * .5f, y + .1f, (z0 + z1) * .5f), new Vector3(x1 - x0, .2f, z1 - z0), Quaternion.identity));
            // Beams across.
            for (float x = x0 + 1.8f; x < x1 - .5f; x += 2.4f) set[logEnd].Box(new Vector3(x, y - .12f, (z0 + z1) * .5f), new Vector3(.22f, .22f, z1 - z0), Quaternion.identity);
        }

        // ---------------------------------------------------------------- furniture

        static void Sofa(GeoSet set, List<Box> boxes, Vector3 foot, Vector3 facing, float length, Material upholstery)
        {
            var r = Quaternion.LookRotation(facing); var side = r * Vector3.right;
            set[upholstery].Bevel(foot + Vector3.up * .22f, new Vector3(length, .44f, .9f).Rotated(r), r, .04f);
            set[upholstery].Bevel(foot + Vector3.up * .5f - facing * .4f, new Vector3(length, .62f, .2f).Rotated(r), r, .05f);
            foreach (int s in new[] { -1, 1 }) set[upholstery].Bevel(foot + side * (s * (length * .5f - .1f)) + Vector3.up * .35f, new Vector3(.2f, .3f, .9f).Rotated(r), r, .04f);
            for (int i = 0; i < 3; i++) set[upholstery].Bevel(foot + side * ((i - 1) * length / 3.2f) + Vector3.up * .5f + facing * .05f, new Vector3(length / 3.3f, .12f, .7f).Rotated(r), r, .05f);
            boxes.Add((foot + Vector3.up * .4f, new Vector3(length, .8f, .9f), r));
        }

        /// <summary>A size given in a rotation's own frame stays as it is (Geo boxes take their own rotation): a no-op for readability.</summary>
        static Vector3 Rotated(this Vector3 size, Quaternion r) => size;

        static void Table(GeoSet set, List<Box> boxes, Vector3 foot, Vector2 size, float height, Material top, Material legs, float yaw = 0f)
        {
            var r = Quaternion.Euler(0, yaw, 0);
            set[top].Bevel(foot + Vector3.up * (height - .03f), new Vector3(size.x, .06f, size.y), r, .01f);
            foreach (int sx in new[] { -1, 1 }) foreach (int sz in new[] { -1, 1 })
                set[legs].Box(foot + r * new Vector3(sx * (size.x * .5f - .07f), (height - .06f) * .5f, sz * (size.y * .5f - .07f)), new Vector3(.06f, height - .06f, .06f), r);
            boxes?.Add((foot + Vector3.up * height * .5f, new Vector3(size.x, height, size.y), r));
        }

        static void Counter(GeoSet set, List<Box> boxes, Vector3 a, Vector3 b, float depth, Material top, Material body, float height = .92f)
        {
            var dir = b - a; float len = dir.magnitude; dir /= len; var r = Quaternion.LookRotation(Vector3.Cross(dir, Vector3.up));
            var mid = (a + b) * .5f;
            set[body].Box(mid + Vector3.up * (height - .04f) * .5f, new Vector3(len, height - .04f, depth), Quaternion.LookRotation(Vector3.Cross(Vector3.up, dir)));
            set[top].Bevel(mid + Vector3.up * (height - .02f), new Vector3(len + .04f, .05f, depth + .04f), Quaternion.LookRotation(Vector3.Cross(Vector3.up, dir)), .01f);
            boxes.Add((mid + Vector3.up * height * .5f, new Vector3(len, height, depth), Quaternion.LookRotation(Vector3.Cross(Vector3.up, dir))));
        }

        /// <summary>A gold or platinum record in a black frame, flat on a wall face (centre, outward normal).</summary>
        static void Record(GeoSet set, Vector3 centre, Vector3 outward, bool platinumDisc, float size = .55f)
        {
            var r = Quaternion.LookRotation(outward);
            set[blackPaint].Box(centre, new Vector3(size, size * 1.25f, .035f), r);
            set[cream].Box(centre + outward * .019f + r * Vector3.up * (-size * .5f), new Vector3(size * .7f, size * .1f, .004f), r);
            // The disc: a flat 12-sided plate (Geo disc faced outward).
            var g = set[platinumDisc ? platinum : gold];
            var c = centre + outward * .02f + r * Vector3.up * (size * .08f);
            var right = r * Vector3.right; var up = r * Vector3.up; float rad = size * .36f;
            for (int i = 0; i < 12; i++)
            {
                float a0 = i / 12f * Mathf.PI * 2f, a1 = (i + 1) / 12f * Mathf.PI * 2f;
                g.Tri(c, c + (right * Mathf.Cos(a0) + up * Mathf.Sin(a0)) * rad, c + (right * Mathf.Cos(a1) + up * Mathf.Sin(a1)) * rad, outward);
            }
            set[blackPaint].Box(c + outward * .003f, new Vector3(rad * .35f, rad * .35f, .003f), r);
        }

        /// <summary>A studio: the mixing desk with its faders, two monitors and the screens (the desk's front at <paramref name="foot"/>,
        /// facing the engineer's way).</summary>
        static void MixingDesk(GeoSet set, List<Box> boxes, Vector3 foot, Vector3 facing, float width = 2.2f)
        {
            var r = Quaternion.LookRotation(facing); var side = r * Vector3.right;
            var c = foot - facing * .4f;
            set[blackPaint].Box(c + Vector3.up * .4f, new Vector3(width, .8f, .75f), r);
            var slope = r * Quaternion.Euler(-14f, 0, 0);
            set[Mat("ConsoleGrey", new Color(.16f, .16f, .17f), .5f, .3f)].Box(c + Vector3.up * .83f, new Vector3(width - .05f, .06f, .72f), slope);
            for (int i = 0; i < 18; i++) set[cream].Box(c + side * ((i - 8.5f) * (width - .3f) / 18f) + Vector3.up * .87f + facing * .1f, new Vector3(.025f, .02f, .06f), slope);
            for (int i = 0; i < 18; i++) set[glowRed].Box(c + side * ((i - 8.5f) * (width - .3f) / 18f) + Vector3.up * .9f - facing * .15f, new Vector3(.015f, .012f, .015f), slope);
            foreach (int s in new[] { -1, 1 })
            {
                set[blackPaint].Bevel(c + side * (s * (width * .5f - .15f)) + Vector3.up * 1.12f - facing * .25f, new Vector3(.24f, .38f, .26f), r, .02f);
                set[Mat("SpeakerCone", new Color(.3f, .3f, .3f), .4f)].Box(c + side * (s * (width * .5f - .15f)) + Vector3.up * 1.08f - facing * .115f, new Vector3(.16f, .16f, .01f), r);
            }
            set[blackPaint].Box(c + Vector3.up * 1.15f - facing * .3f, new Vector3(.9f, .52f, .04f), r);
            set[glowScreen].Box(c + Vector3.up * 1.15f - facing * .275f, new Vector3(.84f, .46f, .005f), r);
            boxes.Add((c + Vector3.up * .45f, new Vector3(width, .9f, .78f), r));
        }

        static void Bunk(GeoSet set, List<Box> boxes, Vector3 foot, Vector3 along, Material blanket)
        {
            var r = Quaternion.LookRotation(along);
            foreach (float y in new[] { .35f, 1.55f })
            {
                set[planks].Box(foot + Vector3.up * y, new Vector3(1f, .12f, 2.05f), r);
                set[Mat("Mattress", new Color(.75f, .72f, .66f), .1f)].Bevel(foot + Vector3.up * (y + .14f), new Vector3(.92f, .16f, 1.95f), r, .04f);
                set[blanket].Bevel(foot + Vector3.up * (y + .23f) + along * .2f, new Vector3(.95f, .05f, 1.4f), r, .02f);
            }
            foreach (int sx in new[] { -1, 1 }) foreach (int sz in new[] { -1, 1 })
                set[logEnd].Box(foot + r * new Vector3(sx * .5f, .95f, sz * 1.02f), new Vector3(.08f, 1.9f, .08f), r);
            boxes.Add((foot + Vector3.up * .95f, new Vector3(1.05f, 1.9f, 2.1f), r));
        }

        /// <summary>A stone fireplace on a wall (its back on the wall face, facing into the room), with a chimney breast to the ceiling.</summary>
        static void Fireplace(GeoSet set, List<Box> boxes, Vector3 foot, Vector3 facing, float ceilingY, bool lit)
        {
            var r = Quaternion.LookRotation(facing); var side = r * Vector3.right;
            set[fieldStone].Bevel(foot + Vector3.up * (ceilingY * .5f) + facing * .4f, new Vector3(2.4f, ceilingY, .8f), r, .05f);
            set[blackPaint].Box(foot + Vector3.up * .55f + facing * .79f, new Vector3(1.1f, .8f, .02f), r);
            set[planks].Box(foot + Vector3.up * 1.35f + facing * .86f, new Vector3(2.6f, .14f, .3f), r);
            set[fieldStone].Box(foot + Vector3.up * .06f + facing * 1.1f, new Vector3(2.6f, .12f, .7f), r);
            if (lit) set[Mat("Embers", new Color(1f, .45f, .15f), .2f, 0f, null, null, new Color(3f, 1f, .25f))].Box(foot + Vector3.up * .2f + facing * .6f, new Vector3(.8f, .12f, .3f), r);
            boxes.Add((foot + Vector3.up * (ceilingY * .5f) + facing * .45f, new Vector3(2.6f, ceilingY, .9f), r));
        }

        /// <summary>A camera on a tripod with its little red recording light, pointed at nothing in particular.</summary>
        static void TripodCamera(GeoSet set, Vector3 foot, float yaw)
        {
            var r = Quaternion.Euler(0, yaw, 0);
            for (int i = 0; i < 3; i++)
            {
                var leg = r * Quaternion.Euler(0, i * 120f, 0) * Vector3.forward * .42f;
                Tube(set[blackPaint], foot + leg, foot + Vector3.up * 1.35f, .018f, 5, false);
            }
            set[blackPaint].Bevel(foot + Vector3.up * 1.5f, new Vector3(.18f, .22f, .42f), r, .02f);
            set[blackPaint].Box(foot + Vector3.up * 1.52f + r * Vector3.forward * .27f, new Vector3(.12f, .12f, .14f), r);
            set[glowScreen].Box(foot + Vector3.up * 1.52f + r * Vector3.forward * .345f, new Vector3(.09f, .09f, .005f), r);
            set[glowRed].Box(foot + Vector3.up * 1.64f + r * Vector3.forward * .15f, new Vector3(.03f, .03f, .03f), r);
        }

        /// <summary>
        /// A canvas bell tent, its doorway facing <paramref name="yaw"/>: a short wall with a darker sod cloth at the foot, a roof that
        /// sags between the wall and the peak (shaded smooth), an eave valance, an A-shaped doorway two bays either side of the yaw
        /// with its flaps rolled back, guy ropes out to pegs, the centre pole with a brass finial; inside, a groundsheet, two
        /// sleeping bags with pillows and a crate. A <paramref name="lit"/> tent's canvas glows from the lantern inside.
        /// </summary>
        static void BellTent(GeoSet set, Vector3 foot, float radius, float yaw, bool lit = false)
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
                set[steel].Box(peg + Vector3.up * .06f, new Vector3(.03f, .2f, .03f), Quaternion.LookRotation(Dir(a)) * Quaternion.Euler(-25f, 0, 0));
                set[planks].Box(Vector3.Lerp(peg + Vector3.up * .12f, from, .12f), new Vector3(.025f, .025f, .09f), Quaternion.LookRotation(from - peg));
            }
            // The pole and its finial.
            set[planks].Cylinder(foot, .05f, peak + .12f, 8);
            set[brass].Lathe(foot + Vector3.up * (peak + .1f), new[] { new Vector2(.05f, 0f), new Vector2(.075f, .05f), new Vector2(.04f, .12f), new Vector2(0f, .2f) }, 8);
            // Inside: the groundsheet, two sleeping bags along the back with pillows, a crate by the pole.
            var face = Quaternion.Euler(0f, yaw, 0f);
            set[Mat("Groundsheet", new Color(.1f, .14f, .1f), .35f)].Disc(foot + Vector3.up * .025f, radius * .96f, seg, Vector3.up);
            var bags = new[] { Mat("SleepingBagRed", new Color(.42f, .07f, .06f), .45f), Mat("SleepingBagNavy", new Color(.08f, .1f, .2f), .45f) };
            for (int b = 0; b < 2; b++)
            {
                var c = foot + face * new Vector3((b - .5f) * .95f, 0f, -.85f);
                var r = face * Quaternion.Euler(0f, (b - .5f) * 14f, 0f);
                set[bags[b]].Bevel(c + Vector3.up * .09f, new Vector3(.72f, .13f, 1.9f), r, .05f);
                set[bags[b]].Bevel(c + Vector3.up * .15f + r * new Vector3(0f, 0f, .55f), new Vector3(.74f, .05f, .7f), r * Quaternion.Euler(4f, 0f, 0f), .025f);
                set[cream].Blob(c + Vector3.up * .17f + r * new Vector3(0f, 0f, -.8f), new Vector3(.25f, .07f, .16f), 3, 8);
            }
            set[planks].Bevel(foot + face * new Vector3(.55f, .2f, .35f), new Vector3(.45f, .4f, .35f), face * Quaternion.Euler(0f, 20f, 0f), .02f);
            set[lanternGlow].Box(foot + face * new Vector3(.55f, .52f, .35f), new Vector3(.1f, .16f, .1f), face);
            set[iron].Box(foot + face * new Vector3(.55f, .62f, .35f), new Vector3(.14f, .03f, .14f), face);
        }
    }
}
#endif
