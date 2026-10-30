#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;
using L = ProjectHollywood.Gameplay.WhitePartyLayout;

namespace ProjectHollywood.Editor.WhiteParty
{
    public static partial class WhitePartyVisualPolish
    {
        static void SidewalkScaffolding()
        {
            Replace("Shed posts");
            var green = new PropMesh(); var steel = new PropMesh(); var dark = new PropMesh();
            var wood = new PropMesh(); var lens = new PropMesh();
            float z0 = L.StreetHalf + .35f, z1 = L.StreetFront - .15f, h = 3.1f;
            foreach (float z in new[] { z0, z1 })
            {
                for (float x = 53; x <= 71.1f; x += 3)
                {
                    Vector3 p = V(x, L.SidewalkTop, z);
                    steel.SoftBox(p + Vector3.up * .025f, V(.26f, .05f, .26f), .008f);
                    green.SoftBox(V(x, 1.64f, z), V(.11f, 2.96f, .11f), .012f);
                    steel.Rod(p + Vector3.up * .05f, p + Vector3.up * .3f, .045f, .045f, 10);
                    foreach (int side in new[] { -1, 1 })
                    {
                        steel.Rod(p + V(side * .08f, .05f, -.08f), p + V(side * .08f, .072f, -.08f), .018f, .018f, 6);
                        steel.Rod(p + V(side * .08f, .05f, .08f), p + V(side * .08f, .072f, .08f), .018f, .018f, 6);
                        // Short knee braces stay above head height and leave all original routes open.
                        if (x + side * .58f >= 53 && x + side * .58f <= 71)
                            steel.Rod(V(x, 2.42f, z), V(x + side * .58f, 3.02f, z), .022f, .022f, 8);
                    }
                    foreach (float y in new[] { .49f, 2.42f, 2.96f })
                    {
                        steel.SoftBox(V(x, y, z), V(.147f, .06f, .147f), .009f);
                        dark.Rod(V(x, y, z - .074f), V(x, y, z - .09f), .018f, .018f, 6);
                    }
                }
                // Web and flanges of the load-bearing ledger, rather than a single square beam.
                steel.SoftBox(V(62, 2.94f, z), V(18.25f, .17f, .045f), .006f);
                foreach (float y in new[] { 2.845f, 3.04f }) steel.SoftBox(V(62, y, z), V(18.25f, .035f, .19f), .006f);
            }
            for (float x = 53; x <= 71.1f; x += 3)
            {
                steel.SoftBox(V(x, 3.02f, (z0 + z1) * .5f), V(.11f, .1f, z1 - z0 + .2f), .01f);
                green.SoftBox(V(x, 3.72f, z0 - .315f), V(.065f, .9f, .055f), .007f);
                foreach (float y in new[] { 3.36f, 4.08f })
                    steel.Rod(V(x, y, z0 - .35f), V(x, y, z0 - .365f), .018f, .018f, 6);
            }
            for (int plank = 0; plank < 19; plank++)
                wood.SoftBox(V(53.02f + plank * .995f, 3.075f, (z0 + z1) * .5f), V(.975f, .035f, z1 - z0), .005f);
            foreach (float x in new[] { 56f, 62f, 68f })
            {
                Vector3 p = V(x, h - .2f, (z0 + z1) * .5f);
                dark.SoftBox(p + Vector3.up * .045f, V(.65f, .09f, .2f), .025f);
                lens.SoftBox(p + Vector3.down * .02f, V(.53f, .055f, .13f), .018f);
                foreach (float k in new[] { -.24f, -.08f, .08f, .24f })
                    steel.Tube(new[] { p + V(k, .005f, -.11f), p + V(k, -.067f, -.09f), p + V(k, -.067f, .09f), p + V(k, .005f, .11f) }, new[] { .008f, .008f, .008f, .008f }, 5);
            }
            Emit("Sidewalk_shed_green_steel_posts_and_battens", green, Mat("ShedPaintedGreen", new Color(.07f, .27f, .16f), .3f, .3f));
            Emit("Sidewalk_shed_galvanised_bracing_and_fittings", steel, Mat("ShedGalvanisedFittings", new Color(.42f, .45f, .4f), .4f, .6f));
            Emit("Sidewalk_shed_fixture_cases_and_bolts", dark, Mat("ShedDarkFittings", new Color(.055f, .07f, .06f), .28f, .3f));
            Emit("Sidewalk_shed_planked_soffit", wood, Mat("ShedSoffitTimber", new Color(.35f, .29f, .17f), .2f, 0, null, Original("Teak")));
            Emit("Sidewalk_shed_caged_light_diffusers", lens, Mat("ShedWarmDiffuser", new Color(.91f, .81f, .6f), .35f, 0, new Color(1.1f, .84f, .43f)), false);
            StreetLightCables();
            report.Add("Sidewalk shed: steel ledgers and flanges, baseplates, clamps, high knee braces, timber soffit, caged practicals; overhead holiday bulbs now hang from continuous cables and sockets.");
        }

        static void StreetLightCables()
        {
            var cable = new PropMesh(); var sockets = new PropMesh();
            void Span(Vector3 a, Vector3 b, float sag, float spacing)
            {
                var path = new List<Vector3>(); var radii = new List<float>();
                for (int i = 0; i <= 48; i++)
                {
                    float t = i / 48f;
                    path.Add(Vector3.Lerp(a, b, t) + Vector3.down * (Mathf.Sin(t * Mathf.PI) * sag - .065f)); radii.Add(.009f);
                }
                cable.Tube(path, radii, 5, false);
                for (float t = 0; t <= 1; t += spacing)
                {
                    Vector3 p = Vector3.Lerp(a, b, t) + Vector3.down * Mathf.Sin(t * Mathf.PI) * sag;
                    sockets.Rod(p + Vector3.up * .08f, p + Vector3.up * .035f, .028f, .028f, 7);
                }
            }
            foreach (float x in new[] { -58f, -44f, -30f, 30f, 44f })
                Span(V(x, 6.4f, -L.StreetFront + .3f), V(x, 6.4f, L.StreetFront - .3f), 1.2f, .03f);
            foreach (float z in new[] { -58f, -44f, 30f, 44f, 58f })
                Span(V(-L.BlvdFront + .3f, 6.4f, z), V(L.BlvdFront - .3f, 6.4f, z), 1.4f, .025f);
            Emit("Street_festoon_light_cables", cable, Mat("FestoonCable", new Color(.035f, .045f, .04f), .23f));
            Emit("Street_festoon_light_sockets", sockets, Mat("FestoonSockets", new Color(.095f, .12f, .09f), .26f));
        }
    }
}
#endif
