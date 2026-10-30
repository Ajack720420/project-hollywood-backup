#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using L = ProjectHollywood.Gameplay.WhitePartyLayout;

namespace ProjectHollywood.Editor.WhiteParty
{
    public static partial class WhitePartyVisualPolish
    {
        static void ParkPavilion()
        {
            Replace("Bandstand deck", "Bandstand columns", "Bandstand roof", "Bandstand snow");
            Vector3 at = V(58, .14f, -60);
            var timber = new PropMesh(); var cream = new PropMesh(); var roof = new PropMesh(); var trim = new PropMesh(); var snow = new PropMesh(); var lamp = new PropMesh();
            timber.SoftBox(at + Vector3.up * .21f, V(7.98f, .42f, 7.98f), .025f);
            for (int i = 0; i < 32; i++) timber.SoftBox(at + V(-3.86f + i * .249f, .44f, 0), V(.237f, .04f, 7.96f), .004f);
            // Keep the original column footprint and the opening above the approach steps.
            foreach (var p in new[] { V(-3.7f, 0, -3.7f), V(0, 0, -3.7f), V(3.7f, 0, -3.7f), V(-3.7f, 0, 0), V(3.7f, 0, 0), V(-3.7f, 0, 3.7f), V(3.7f, 0, 3.7f) })
            {
                Vector3 c = at + p;
                cream.Lathe(c, new[] { P(0, .46f), P(.17f, .46f), P(.17f, .54f), P(.13f, .6f), P(.11f, .72f), P(.095f, 3.32f), P(.135f, 3.4f), P(.17f, 3.48f), P(.17f, 3.59f), P(.1f, 3.65f) }, 18);
                foreach (float y in new[] { .6f, 3.42f }) trim.Ring(c + Vector3.up * y, Vector3.up, .13f, .014f, 18, 5);
                for (int flute = 0; flute < 8; flute++)
                {
                    float a = flute * Mathf.PI / 4;
                    cream.Rod(c + V(Mathf.Cos(a) * .108f, .77f, Mathf.Sin(a) * .108f), c + V(Mathf.Cos(a) * .096f, 3.29f, Mathf.Sin(a) * .096f), .007f, .006f, 5);
                }
                // Curved knee brackets under the eaves, along both axes of the column.
                foreach (var dir in new[] { Vector3.right, Vector3.forward }) foreach (int s in new[] { -1, 1 })
                    cream.Tube(new[] { c + Vector3.up * 3.06f, c + dir * s * .12f + Vector3.up * 3.13f, c + dir * s * .25f + Vector3.up * 3.4f, c + dir * s * .49f + Vector3.up * 3.56f }, new[] { .027f, .025f, .021f, .018f }, 7);
            }
            foreach (var side in new[] { (a: V(-4, .46f, -4), b: V(4, .46f, -4)), (a: V(-4, .46f, -4), b: V(-4, .46f, 4)), (a: V(4, .46f, -4), b: V(4, .46f, 4)) })
            {
                cream.Rod(at + side.a + Vector3.up * .12f, at + side.b + Vector3.up * .12f, .025f, .025f, 8);
                cream.Rod(at + side.a + Vector3.up * .85f, at + side.b + Vector3.up * .85f, .036f, .036f, 10);
                for (int j = 0; j <= 28; j++)
                {
                    Vector3 p = at + Vector3.Lerp(side.a, side.b, j / 28f);
                    cream.Rod(p + Vector3.up * .12f, p + Vector3.up * .85f, .012f, .012f, 6);
                    if (j % 4 == 0) trim.Ellipsoid(p + Vector3.up * .93f, Vector3.one * .044f, 5, 8);
                }
            }
            cream.SoftBox(at + Vector3.up * 3.61f, V(8.7f, .13f, 8.7f), .035f);
            // A standing-seam hipped roof, with a gentle flare at the eaves and a small ventilated cupola.
            var profile = new[] { P(4.43f, 3.66f), P(4.38f, 3.78f), P(3.65f, 4.02f), P(2.4f, 4.48f), P(.35f, 4.98f) };
            for (int ring = 0; ring < profile.Length - 1; ring++)
            {
                var low = SquareRing(at, profile[ring].x, profile[ring].y);
                var high = SquareRing(at, profile[ring + 1].x, profile[ring + 1].y);
                for (int side = 0; side < 4; side++)
                {
                    int next = (side + 1) % 4;
                    roof.Triangle(low[side], high[next], high[side], true);
                    roof.Triangle(low[side], low[next], high[next], true);
                    for (int seam = 0; seam <= 8; seam++)
                    {
                        float u = seam / 8f;
                        trim.Rod(Vector3.Lerp(low[side], low[next], u) + Vector3.up * .014f, Vector3.Lerp(high[side], high[next], u) + Vector3.up * .014f, .009f, .007f, 5);
                    }
                    if (ring > 1 && side % 2 == 0)
                        snow.Triangle(Vector3.Lerp(low[side], low[next], .06f) + Vector3.up * .028f, high[next] + Vector3.up * .028f, high[side] + Vector3.up * .028f, true);
                }
            }
            roof.SoftBox(at + Vector3.up * 5.1f, V(.7f, .27f, .7f), .025f);
            for (int i = 0; i < 4; i++)
            {
                Quaternion q = Quaternion.Euler(0, i * 90, 0);
                for (int j = 0; j < 3; j++) trim.SoftBox(at + q * V(0, 5.02f + j * .07f, .361f), V(.5f, .018f, .025f), .004f, q);
            }
            roof.Lathe(at, new[] { P(.61f, 5.24f), P(.62f, 5.29f), P(.07f, 5.54f), P(0, 5.56f) }, 8, Quaternion.Euler(0, 22.5f, 0));
            trim.Lathe(at, new[] { P(.04f, 5.53f), P(.04f, 5.66f), P(.07f, 5.69f), P(0, 5.79f) }, 12);
            trim.Rod(at + Vector3.up * 3.2f, at + Vector3.up * 3.58f, .018f, .018f, 8);
            trim.Lathe(at, new[] { P(.2f, 3.19f), P(.23f, 3.24f), P(.12f, 3.34f), P(0, 3.37f) }, 20);
            lamp.Ellipsoid(at + Vector3.up * 3.05f, V(.14f, .17f, .14f), 9, 18);
            foreach (var light in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None).Where(l => l.name == "Bandstand light source"))
            { light.transform.position = at + Vector3.up * 3.05f; light.intensity = 3.1f; light.range = 10; }
            Emit("Pavilion_planked_deck_and_skirt", timber, Mat("PavilionTimber", new Color(.48f, .35f, .22f), .3f, 0, null, Original("BandstandWood")));
            Emit("Pavilion_turned_columns_and_balustrade", cream, Mat("PavilionIvory", new Color(.78f, .77f, .68f), .3f));
            Emit("Pavilion_hipped_copper_roof", roof, Mat("PatinatedCopper", new Color(.12f, .26f, .2f), .36f, .35f));
            Emit("Pavilion_seams_brackets_and_finials", trim, Mat("PavilionBronze", new Color(.3f, .34f, .25f), .45f, .5f));
            Emit("Pavilion_roof_snow", snow, Original("Snow"));
            Emit("Pavilion_hanging_lantern", lamp, Mat("PavilionLantern", new Color(1, .85f, .58f), .4f, 0, new Color(1.4f, .9f, .35f)), false);
            report.Add("St. Nick bandstand: standing-seam hipped roof and cupola, turned fluted columns, curved brackets, balustrade, plank deck and hanging lantern.");
        }

        static Vector3[] SquareRing(Vector3 at, float half, float height) => new[]
        { at + V(half, height, half), at + V(-half, height, half), at + V(-half, height, -half), at + V(half, height, -half) };

        static void CageEquipment()
        {
            Replace("Hoop", "Rim", "Court lines", "Bleachers", "Bleacher snow");
            var metal = new PropMesh(); var board = new PropMesh(); var paint = new PropMesh(); var orange = new PropMesh(); var rope = new PropMesh(); var seats = new PropMesh(); var snow = new PropMesh();
            var court = L.Cage;
            foreach (int side in new[] { -1, 1 })
            {
                Vector3 at = V(side < 0 ? court.minX + 1 : court.maxX - 1, .16f, court.Centre.z);
                Vector3 inward = Vector3.right * -side; Quaternion face = Quaternion.LookRotation(inward);
                metal.Rod(at, at + Vector3.up * 3.43f, .095f, .085f, 14);
                metal.SoftBox(at + Vector3.up * .035f, V(.27f, .07f, .27f), .012f);
                Vector3 backboard = at + Vector3.up * 3.425f + inward * .2f;
                board.SoftBox(backboard, V(1.8f, 1.05f, .08f), .025f, face);
                foreach (int sign in new[] { -1, 1 })
                {
                    metal.SoftBox(backboard + face * V(sign * .89f, 0, 0), V(.027f, 1.05f, .09f), .005f, face);
                    metal.SoftBox(backboard + face * V(0, sign * .515f, 0), V(1.8f, .027f, .09f), .005f, face);
                    paint.SoftBox(backboard + face * V(sign * .29f, -.17f, .043f), V(.025f, .43f, .003f), .001f, face);
                    paint.SoftBox(backboard + face * V(0, -.17f + sign * .205f, .043f), V(.6f, .025f, .003f), .001f, face);
                }
                Vector3 rim = at + inward * .55f + Vector3.up * 3.05f;
                orange.Ring(rim, Vector3.up, .23f, .014f, 32, 7);
                orange.SoftBox(at + inward * .3f + Vector3.up * 3.04f, V(.25f, .08f, .12f), .006f, face);
                for (int strand = 0; strand < 12; strand++) foreach (int weave in new[] { -1, 1 })
                {
                    var points = new List<Vector3>(); var radii = new List<float>();
                    for (int knot = 0; knot < 4; knot++)
                    {
                        float angle = strand * Mathf.PI / 6 + (knot % 2) * Mathf.PI / 12 * weave, r = .225f - knot * .027f;
                        points.Add(rim + V(Mathf.Cos(angle) * r, -.02f - knot * .13f, Mathf.Sin(angle) * r)); radii.Add(.0035f);
                    }
                    rope.Tube(points, radii, 4, false);
                }
                rope.Ring(rim - Vector3.up * .41f, Vector3.up, .145f, .0035f, 24, 4);
                Vector3 end = V(side < 0 ? court.minX + 1.5f : court.maxX - 1.5f, .186f, court.Centre.z);
                ArcMark(paint, end, 6.3f, .075f, side < 0 ? -90 : 90, side < 0 ? 90 : 270, 56);
                Vector3 foul = end + inward * 5.2f;
                ArcMark(paint, foul, 1.8f, .075f, 0, 360, 48);
                foreach (int z in new[] { -1, 1 }) LineMark(paint, end + Vector3.forward * z * 2.45f, foul + Vector3.forward * z * 2.45f, .075f);
                LineMark(paint, foul - Vector3.forward * 2.45f, foul + Vector3.forward * 2.45f, .075f);
            }
            Vector3 centre = V(court.Centre.x, .186f, court.Centre.z);
            ArcMark(paint, centre, 1.75f, .075f, 0, 360, 48);
            LineMark(paint, V(centre.x, centre.y, court.minZ + 1.5f), V(centre.x, centre.y, court.maxZ - 1.5f), .08f);
            foreach (float z in new[] { court.minZ + 1.5f, court.maxZ - 1.5f }) LineMark(paint, V(court.minX + 1.5f, .186f, z), V(court.maxX - 1.5f, .186f, z), .08f);
            foreach (float x in new[] { court.minX + 1.5f, court.maxX - 1.5f }) LineMark(paint, V(x, .186f, court.minZ + 1.5f), V(x, .186f, court.maxZ - 1.5f), .08f);
            for (int row = 0; row < 4; row++)
            {
                float top = .16f + (row + 1) * .42f, z = court.maxZ - 1.35f - (3 - row) * .7f;
                for (int plank = 0; plank < 3; plank++) seats.SoftBox(V(-22.4f, top - .035f, z + (plank - 1) * .13f), V(11.14f, .07f, .115f), .009f);
                seats.SoftBox(V(-22.4f, top - .36f, z - .29f), V(11.14f, .035f, .2f), .005f);
                if (row % 2 == 1) snow.Ellipsoid(V(-22.4f, top + .01f, z), V(5.4f, .035f, .17f), 4, 18);
                foreach (float x in new[] { -27.6f, -25f, -22.4f, -19.8f, -17.2f })
                {
                    metal.Rod(V(x, .18f, z + .13f), V(x, top - .07f, z + .13f), .03f, .027f, 7);
                    if (row > 0) metal.Rod(V(x, .18f, court.maxZ - 3.5f), V(x, top - .1f, z + .13f), .024f, .024f, 7);
                }
            }
            Emit("Cage_hoop_posts_and_bleacher_supports", metal, Mat("CourtGalvanised", new Color(.32f, .38f, .4f), .45f, .55f));
            Emit("Cage_enamel_backboards", board, Mat("BackboardIvory", new Color(.75f, .77f, .72f), .3f, 0, new Color(.028f, .031f, .034f)));
            Emit("Cage_court_and_backboard_markings", paint, Mat("CourtPaint", new Color(.76f, .75f, .63f), .22f), false);
            Emit("Cage_real_basketball_rims", orange, Mat("RimEnamel", new Color(.81f, .22f, .035f), .4f, .25f));
            Emit("Cage_woven_hoop_nets", rope, Mat("HoopCord", new Color(.65f, .63f, .53f), .15f, 0, new Color(.035f, .033f, .027f)));
            Emit("Cage_extruded_aluminium_seating", seats, Mat("BleacherAluminium", new Color(.48f, .53f, .54f), .5f, .55f));
            Emit("Cage_bleacher_snow", snow, Original("Snow"));
            report.Add("The Cage: proper backboards, circular rims and woven nets, complete court paint, plus open aluminium bleachers and bracing.");
        }

        static void LineMark(PropMesh mesh, Vector3 a, Vector3 b, float width)
        {
            Vector3 side = Vector3.Cross(Vector3.up, (b - a).normalized) * width * .5f;
            GroundQuad(mesh, a - side, a + side, b + side, b - side);
        }

        static void ArcMark(PropMesh mesh, Vector3 centre, float radius, float width, float start, float end, int steps)
        {
            for (int i = 0; i < steps; i++)
            {
                float a = Mathf.Lerp(start, end, i / (float)steps) * Mathf.Deg2Rad, b = Mathf.Lerp(start, end, (i + 1f) / steps) * Mathf.Deg2Rad;
                Vector3 da = V(Mathf.Cos(a), 0, Mathf.Sin(a)), db = V(Mathf.Cos(b), 0, Mathf.Sin(b));
                GroundQuad(mesh, centre + da * (radius - width * .5f), centre + db * (radius - width * .5f), centre + db * (radius + width * .5f), centre + da * (radius + width * .5f));
            }
        }
    }
}
#endif
