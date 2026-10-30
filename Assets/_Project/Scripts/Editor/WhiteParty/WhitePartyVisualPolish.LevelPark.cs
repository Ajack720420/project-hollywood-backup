#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using L = ProjectHollywood.Gameplay.WhitePartyLayout;

namespace ProjectHollywood.Editor.WhiteParty
{
    public static partial class WhitePartyVisualPolish
    {
        static void LevelRinkAndRental()
        {
            Replace("Rink boards", "Rink caps", "Rink edge snow", "Skate hut", "Skate racks", "Hut roof snow", "Lockers", "Sign text: SKATE RENTAL");
            var white = new PropMesh(); var blue = new PropMesh(); var hardware = new PropMesh(); var snow = new PropMesh(); var scuffs = new PropMesh();
            void Board(Vector3 a, Vector3 b)
            {
                Vector3 along = (b - a).normalized, normal = Vector3.Cross(Vector3.up, along);
                Quaternion q = Quaternion.LookRotation(normal); float length = Vector3.Distance(a, b);
                int panels = Mathf.CeilToInt(length / 1.7f); float width = length / panels;
                for (int i = 0; i < panels; i++)
                {
                    Vector3 p = a + along * ((i + .5f) * width);
                    white.SoftBox(p + Vector3.up * .69f, V(width - .014f, 1.02f, .115f), .023f, q);
                    blue.SoftBox(p + Vector3.up * .27f, V(width - .014f, .16f, .135f), .012f, q);
                    blue.SoftBox(p + Vector3.up * 1.22f, V(width + .006f, .085f, .21f), .023f, q);
                    snow.SoftBox(p + Vector3.up * 1.28f, V(width - .035f, .045f, .17f), .018f, q);
                    foreach (int side in new[] { -1, 1 }) foreach (float y in new[] { .46f, 1.05f })
                        hardware.Ellipsoid(p + along * (side * (width * .5f - .075f)) + Vector3.up * y + normal * .065f, V(.014f, .014f, .009f), 4, 6, q);
                }
                foreach (var p in new[] { a, b }) hardware.SoftBox(p + Vector3.up * .7f, V(.085f, 1.08f, .17f), .012f, q);
            }
            var rink = L.Rink;
            Board(V(rink.minX, 0, rink.minZ), V(rink.maxX, 0, rink.minZ)); Board(V(rink.maxX, 0, rink.maxZ), V(rink.minX, 0, rink.maxZ));
            foreach (float x in new[] { rink.minX, rink.maxX })
            { Board(V(x, 0, rink.minZ), V(x, 0, -40)); Board(V(x, 0, -38), V(x, 0, rink.maxZ)); }
            // Hairline skating arcs sit on the existing ice, with no opaque painted rectangle over its surface.
            for (int i = 0; i < 32; i++)
            {
                Vector3 c = V(R(32, 50), .183f, R(-44, -34)); float radius = R(.4f, 1.9f), begin = R(0, 6.28f);
                var points = new List<Vector3>(); var radii = new List<float>();
                for (int j = 0; j <= 12; j++) { float a = begin + j * .08f; points.Add(c + V(Mathf.Cos(a) * radius, 0, Mathf.Sin(a) * radius)); radii.Add(.0028f); }
                scuffs.Tube(points, radii, 4, false);
            }
            Emit("LP_Rink_jointed_polymer_boards", white, Mat("RinkPorcelain", new Color(.77f, .81f, .78f), .5f));
            Emit("LP_Rink_blue_coping_and_kickplates", blue, Original("RinkBlue"));
            Emit("LP_Rink_seams_and_fasteners", hardware, Original("Steel"));
            Emit("LP_Rink_fitted_snow", snow, Original("Snow"));
            Emit("LP_Rink_skating_scuffs", scuffs, Mat("IceScuff", new Color(.74f, .84f, .86f), .34f), false);
            var floodCases = new PropMesh(); var floodGlass = new PropMesh();
            foreach (var fixture in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None).Where(l => l.name == "Rink floodlight"))
            {
                Vector3 p = fixture.transform.position; Quaternion q = fixture.transform.rotation;
                floodCases.SoftBox(p - q * Vector3.forward * .085f, V(.54f, .34f, .2f), .035f, q);
                floodGlass.SoftBox(p + q * Vector3.forward * .023f, V(.46f, .26f, .018f), .018f, q);
                for (int fin = 0; fin < 6; fin++) floodCases.SoftBox(p + q * V(-.2f + fin * .08f, 0, -.2f), V(.015f, .29f, .08f), .006f, q);
                foreach (int side in new[] { -1, 1 }) floodCases.Rod(p + q * V(side * .29f, -.1f, -.02f), p + q * V(side * .29f, -.27f, -.09f), .022f);
            }
            Emit("LP_Rink_floodlight_housings_and_cooling_fins", floodCases, Mat("RinkFloodCase", new Color(.1f, .12f, .13f), .35f, .55f));
            Emit("LP_Rink_floodlight_lenses", floodGlass, Mat("RinkFloodLens", new Color(.78f, .85f, .86f), .7f, 0, new Color(.8f, .94f, 1f)), false);

            var timber = new PropMesh(); var red = new PropMesh(); var cream = new PropMesh(); var roof = new PropMesh(); var metal = new PropMesh(); var interior = new PropMesh();
            var boots = new PropMesh(); var laces = new PropMesh(); var blades = new PropMesh(); var light = new PropMesh(); var hutSnow = new PropMesh();
            // Seven-metre hut faces west; keep the middle 2.2-metre walk-in opening and the existing hiding locker.
            // In this frame x runs toward -z and depth runs east. Use world coordinates for the wall boards.
            for (float y = .27f; y < 2.97f; y += .16f)
            {
                red.SoftBox(V(55.5f, y, -41.99f), V(4, .17f, .065f), .012f);
                red.SoftBox(V(55.5f, y, -35.01f), V(4, .17f, .065f), .012f);
                red.SoftBox(V(57.49f, y, -38.5f), V(.065f, .17f, 7), .012f);
                if (y < 1.08f || y > 2.3f)
                {
                    if (y > 2.3f) red.SoftBox(V(53.49f, y, -38.5f), V(.065f, .17f, 7), .012f);
                    else foreach (var span in new[] { (a: -42f, b: -39.6f), (a: -37.4f, b: -35f) })
                        red.SoftBox(V(53.49f, y, (span.a + span.b) * .5f), V(.065f, .17f, span.b - span.a), .012f);
                }
            }
            foreach (float x in new[] { 53.49f, 57.49f }) foreach (float z in new[] { -41.99f, -35.01f })
                cream.SoftBox(V(x, 1.63f, z), V(.14f, 2.98f, .14f), .016f);
            foreach (var span in new[] { (a: -42f, b: -39.6f), (a: -37.4f, b: -35f) })
            {
                cream.SoftBox(V(53.41f, 1.12f, (span.a + span.b) * .5f), V(.38f, .1f, span.b - span.a), .023f);
                cream.SoftBox(V(53.41f, 2.31f, (span.a + span.b) * .5f), V(.2f, .1f, span.b - span.a), .016f);
            }
            foreach (float z in new[] { -39.6f, -37.4f }) cream.SoftBox(V(53.42f, 1.67f, z), V(.18f, 1.23f, .12f), .015f);
            // Standing-seam pitched roof and fascia, rather than the old flat red slab.
            foreach (int side in new[] { -1, 1 })
            {
                Quaternion q = Quaternion.Euler(0, 0, -side * 15);
                Vector3 c = V(55.5f + side * 1.15f, 3.26f, -38.5f);
                roof.SoftBox(c, V(2.42f, .065f, 7.5f), .02f, q);
                hutSnow.SoftBox(c + Vector3.up * .06f, V(2.35f, .06f, 7.42f), .026f, q);
                for (float z = -42.1f; z < -34.9f; z += .42f)
                    metal.Rod(V(55.5f, 3.6f, z), V(55.5f + side * 2.3f, 2.98f, z), .012f, .012f, 5);
            }
            metal.Rod(V(55.5f, 3.61f, -42.3f), V(55.5f, 3.61f, -34.7f), .048f, .048f, 10);
            foreach (float z in new[] { -42.01f, -34.99f })
                red.Triangle(V(53.3f, 2.98f, z), V(57.7f, 2.98f, z), V(55.5f, 3.58f, z), true);
            foreach (float x in new[] { 53.18f, 57.82f }) cream.SoftBox(V(x, 2.98f, -38.5f), V(.12f, .19f, 7.6f), .016f);
            Sign("SKATE RENTAL", V(53.435f, 2.65f, -38.5f), Vector3.left, .035f, new Color(.94f, .87f, .68f));
            // Open rack: steel uprights and shelves, individual paired skate boots, laces and profiled runners.
            foreach (float z in new[] { -41.6f, -39.2f }) metal.SoftBox(V(57.06f, 1.14f, z), V(.055f, 2, .055f), .01f);
            foreach (float y in new[] { .48f, 1.02f, 1.56f })
            {
                interior.SoftBox(V(57.03f, y, -40.4f), V(.62f, .045f, 2.5f), .012f);
                for (int pair = 0; pair < 5; pair++) foreach (float side in new[] { -.08f, .08f })
                {
                    Vector3 p = V(56.96f, y + .065f, -41.35f + pair * .47f + side);
                    boots.SoftBox(p + V(-.075f, .07f, 0), V(.33f, .13f, .125f), .045f);
                    boots.SoftBox(p + V(.035f, .2f, 0), V(.15f, .28f, .13f), .035f);
                    blades.Rod(p + V(-.24f, -.025f, 0), p + V(.15f, -.025f, 0), .009f, .009f, 5);
                    foreach (float x in new[] { -.11f, .08f }) blades.Rod(p + V(x, -.025f, 0), p + V(x, .025f, 0), .01f);
                    for (int lace = 0; lace < 4; lace++)
                        laces.Rod(p + V(-.05f + lace * .03f, .14f + lace * .037f, -.04f), p + V(-.025f + lace * .03f, .14f + lace * .037f, .04f), .004f, .004f, 4);
                }
            }
            // Rental locker carcass, separate vented leaves, number plates and pull handles.
            var locker = new PropMesh(); var dark = new PropMesh();
            locker.SoftBox(V(57, 1.14f, -36.4f), V(.62f, 2, 1.3f), .025f);
            for (int door = 0; door < 2; door++)
            {
                float z = -36.72f + door * .65f;
                locker.SoftBox(V(56.67f, 1.14f, z), V(.035f, 1.92f, .61f), .012f);
                dark.SoftBox(V(56.645f, 1.15f, z + .3f), V(.008f, 1.9f, .009f), .002f);
                for (int slit = 0; slit < 5; slit++) dark.SoftBox(V(56.642f, 1.75f - slit * .055f, z), V(.008f, .018f, .35f), .005f);
                metal.Rod(V(56.62f, .99f, z + .18f), V(56.62f, 1.22f, z + .18f), .012f);
                Sign((door + 1).ToString("00"), V(56.638f, 1.43f, z), Vector3.left, .012f, new Color(.86f, .84f, .72f));
            }
            // Warm glass globe with a shade enclosing the existing rental light.
            metal.Lathe(V(55.5f, 2.67f, -38.5f), new[] { P(.18f, 0), P(.24f, .08f), P(.12f, .15f), P(.045f, .16f) }, 18);
            light.Ellipsoid(V(55.5f, 2.62f, -38.5f), V(.11f, .09f, .11f), 8, 16);
            Emit("LP_Rental_red_clapboard", red, Mat("RentalPaintRed", new Color(.4f, .1f, .065f), .25f, 0, null, Original("Teak")));
            Emit("LP_Rental_ivory_trim", cream, Mat("RentalIvory", new Color(.77f, .7f, .53f), .3f));
            Emit("LP_Rental_standing_seam_roof", roof, Mat("RentalRoofGreen", new Color(.09f, .2f, .16f), .4f, .35f));
            Emit("LP_Rental_roof_snow", hutSnow, Original("Snow")); Emit("LP_Rental_hardware_and_racks", metal, Original("Steel"));
            Emit("LP_Rental_shelves", interior, Original("Teak")); Emit("LP_Rental_skate_leather", boots, Mat("RentalSkateLeather", new Color(.58f, .52f, .4f), .32f));
            Emit("LP_Rental_skate_laces", laces, Original("Cream")); Emit("LP_Rental_skate_runners", blades, Original("Chrome"));
            Emit("LP_Rental_vented_lockers", locker, Mat("RentalLockerGreen", new Color(.16f, .25f, .2f), .38f, .45f));
            Emit("LP_Rental_vent_slots", dark, Original("Black")); Emit("LP_Rental_pendant_glass", light, Mat("RentalGlassGlow", new Color(.9f, .77f, .49f), .6f, 0, new Color(.8f, .6f, .3f)), false);
            foreach (var existing in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (existing.name == "Skate hut bulb") { existing.intensity = 2.4f; existing.transform.position = V(55.5f, 2.35f, -38.5f); }
            report.Add("Rink/rental: jointed boards, coping, kickplates, bolts and skate scuffs; clapboard hut, standing-seam roof, open racks with 30 individual laced skates, vented lockers and pendant fixture.");
        }

        static void LevelPlayground()
        {
            Replace("Playground steel", "Playground red", "Playground snow");
            var tubes = new PropMesh(); var metal = new PropMesh(); var rubber = new PropMesh(); var red = new PropMesh(); var snow = new PropMesh();
            var o = V(56, .14f, -28);
            foreach (float x in new[] { 0f, 4f })
            {
                foreach (int side in new[] { -1, 1 })
                {
                    tubes.Rod(o + V(x, .04f, side * 1.18f), o + V(x, 2.45f, 0), .055f, .055f, 12);
                    metal.SoftBox(o + V(x, .045f, side * 1.18f), V(.23f, .055f, .23f), .022f);
                    foreach (float dx in new[] { -.075f, .075f }) metal.Ellipsoid(o + V(x + dx, .08f, side * 1.18f), V(.018f, .014f, .018f), 4, 6);
                }
                tubes.Rod(o + V(x, 1.35f, -.53f), o + V(x, 1.35f, .53f), .028f, .028f, 8);
                metal.Ring(o + V(x, 2.43f, 0), Vector3.right, .075f, .018f, 12, 5);
            }
            tubes.Rod(o + V(-.12f, 2.45f, 0), o + V(4.12f, 2.45f, 0), .062f, .062f, 14);
            snow.Rod(o + V(0, 2.51f, 0), o + V(4, 2.51f, 0), .025f, .025f, 8);
            foreach (float x in new[] { 1.2f, 2.8f })
            {
                rubber.SoftBox(o + V(x, .79f, 0), V(.64f, .08f, .29f), .04f);
                foreach (int side in new[] { -1, 1 })
                {
                    metal.Ring(o + V(x + side * .25f, 2.4f, 0), Vector3.forward, .045f, .011f, 10, 5);
                    for (int link = 0; link < 24; link++)
                        metal.Ring(o + V(x + side * .25f, .86f + link * .064f, 0), link % 2 == 0 ? Vector3.right : Vector3.forward, .031f, .006f, 8, 4);
                }
            }
            // Open support frame and a formed slide pan with two rolled safety edges.
            var s = o + V(8, 0, 2);
            foreach (float x in new[] { -.48f, .48f }) foreach (float z in new[] { -.48f, .48f }) tubes.Rod(s + V(x, 0, z), s + V(x, 1.62f, z), .042f, .042f, 10);
            metal.SoftBox(s + V(0, 1.59f, 0), V(1.12f, .08f, 1.12f), .022f);
            foreach (float x in new[] { -.48f, .48f })
            {
                tubes.Rod(s + V(x, .1f, -.95f), s + V(x, 1.94f, -.45f), .028f, .028f, 10);
                tubes.Tube(new[] { s + V(x, 1.65f, -.2f), s + V(x, 2.04f, -.2f), s + V(x, 2.1f, .24f), s + V(x, 1.7f, .58f) }, new[] { .027f, .027f, .027f, .027f }, 10);
            }
            for (int rung = 0; rung < 7; rung++) tubes.Rod(s + V(-.48f, .18f + rung * .21f, -.92f + rung * .065f), s + V(.48f, .18f + rung * .21f, -.92f + rung * .065f), .024f, .024f, 8);
            var path = new List<Vector3>();
            for (int i = 0; i <= 16; i++)
            {
                float u = i / 16f, z = .4f + u * 3.05f, y = 1.6f - 1.36f * (u * u * (3 - 2 * u)); path.Add(s + V(0, y, z));
                if (i == 0) continue;
                Vector3 a = path[i - 1], b = path[i], left = Vector3.left * .41f;
                red.Triangle(a + left, b + left, a - left, true); red.Triangle(a - left, b + left, b - left, true);
            }
            foreach (int side in new[] { -1, 1 }) tubes.Tube(path.Select(p => p + V(side * .43f, .09f, 0)).ToArray(), path.Select(_ => .045f).ToArray(), 10);
            // Triangulated geodesic dome with visible hubs instead of eight disconnected straight posts.
            Vector3 dome = o + V(4, 0, 8);
            for (int ring = 0; ring < 2; ring++)
                for (int i = 0; i < 10; i++)
                {
                    float a = i * Mathf.PI / 5 + ring * Mathf.PI / 10, c = (i + 1) * Mathf.PI / 5 + ring * Mathf.PI / 10;
                    float radius = ring == 0 ? 1.38f : .99f, y = ring == 0 ? .18f : 1.3f;
                    Vector3 p = dome + V(Mathf.Cos(a) * radius, y, Mathf.Sin(a) * radius);
                    Vector3 next = dome + V(Mathf.Cos(c) * radius, y, Mathf.Sin(c) * radius);
                    tubes.Rod(p, next, .028f, .028f, 8); metal.Ellipsoid(p, Vector3.one * .055f, 5, 8);
                    if (ring == 0)
                        foreach (float shift in new[] { -Mathf.PI / 10, Mathf.PI / 10 }) tubes.Rod(p, dome + V(Mathf.Cos(a + shift) * .99f, 1.3f, Mathf.Sin(a + shift) * .99f), .028f, .028f, 8);
                    else tubes.Rod(p, dome + Vector3.up * 1.96f, .028f, .028f, 8);
                }
            Emit("LP_Playground_tubular_frames", tubes, Mat("PlaygroundEnamelTeal", new Color(.075f, .32f, .3f), .38f, .25f));
            Emit("LP_Playground_chain_links_and_fittings", metal, Original("Steel"));
            Emit("LP_Playground_moulded_swing_seats", rubber, Mat("PlaygroundSeatRubber", new Color(.055f, .065f, .075f), .22f));
            Emit("LP_Playground_formed_slide", red, Mat("PlaygroundSlideRed", new Color(.51f, .12f, .085f), .48f));
            Emit("LP_Playground_selective_snow", snow, Original("Snow"));
            report.Add("Playground: tubular A-frames and footplates, linked swing chains, rounded seats, open ladder and curved slide with rolled edges, triangulated climbing dome and joint hubs.");
        }
    }
}
#endif
