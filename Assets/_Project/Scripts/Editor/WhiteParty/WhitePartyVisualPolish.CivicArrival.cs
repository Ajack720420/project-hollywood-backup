#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using ProjectHollywood.Gameplay;
using UnityEngine;
using L = ProjectHollywood.Gameplay.WhitePartyLayout;

namespace ProjectHollywood.Editor.WhiteParty
{
    public static partial class WhitePartyVisualPolish
    {
        static void CivicArrival()
        {
            Replace("Canopy posts", "Canopy roof", "Canopy valance", "Canopy bulbs", "Canopy snow", "Step and repeat", "Step and repeat frame", "Press line stanchions", "Press line ropes", "Searchlight stand", "Searchlight drum", "Searchlight lens");
            float z0 = L.StreetHalf + .35f, z1 = L.StreetFront - .2f, length = z1 - z0;
            var frame = new PropMesh(); var cloth = new PropMesh(); var underside = new PropMesh(); var snow = new PropMesh(); var wire = new PropMesh(); var bulbs = new PropMesh();
            foreach (float x in new[] { 33.6f, 36.4f }) foreach (float z in new[] { z0, z1 })
            {
                frame.Lathe(V(x, L.SidewalkTop, z), new[] { P(.11f, 0), P(.11f, .05f), P(.075f, .09f), P(.044f, .15f), P(.044f, 2.72f), P(.06f, 2.79f), P(.043f, 2.99f) }, 16);
                frame.Ellipsoid(V(x, 3.16f, z), Vector3.one * .065f, 7, 12);
                foreach (float y in new[] { .29f, 2.88f }) frame.Ring(V(x, y, z), Vector3.up, .047f, .009f, 16, 5);
            }
            Vector3 Roof(int side, float u, float v, float lift = 0) => V(35 + side * 1.54f * u,
                3.48f - .38f * u - .025f * Mathf.Sin(u * Mathf.PI) * Mathf.Sin(v * Mathf.PI * 4) + lift, z0 - .22f + (length + .44f) * v);
            foreach (int side in new[] { -1, 1 })
            {
                for (int x = 0; x < 8; x++) for (int z = 0; z < 16; z++)
                {
                    float a = x / 8f, b = (x + 1) / 8f, c = z / 16f, d = (z + 1) / 16f;
                    Vector3 p0 = Roof(side, a, c), p1 = Roof(side, a, d), p2 = Roof(side, b, d), p3 = Roof(side, b, c);
                    if (side > 0) { cloth.Quad(p0, p1, p2, p3); underside.Quad(p3, p2, p1, p0); }
                    else { cloth.Quad(p3, p2, p1, p0); underside.Quad(p0, p1, p2, p3); }
                    Vector3 lift = Vector3.up * .034f;
                    if (side > 0) snow.Quad(p0 + lift, p1 + lift, p2 + lift, p3 + lift);
                    else snow.Quad(p3 + lift, p2 + lift, p1 + lift, p0 + lift);
                }
                // The valance is a continuous sewn strip with shallow curved scallops.
                const int segments = 72;
                for (int i = 0; i < segments; i++)
                {
                    float a = i / (float)segments, b = (i + 1) / (float)segments;
                    float Bottom(float v) => 2.94f - .07f * Mathf.Abs(Mathf.Sin(v * Mathf.PI * 11));
                    Vector3 A(float v, float y) => V(35 + side * 1.545f, y, z0 - .23f + v * (length + .46f));
                    cloth.Quad(A(a, 3.1f), A(b, 3.1f), A(b, Bottom(b)), A(a, Bottom(a)));
                    cloth.Quad(A(a, Bottom(a)), A(b, Bottom(b)), A(b, 3.1f), A(a, 3.1f));
                }
                frame.Rod(V(35 + side * 1.4f, 3.08f, z0), V(35 + side * 1.4f, 3.08f, z1), .023f, .023f, 12);
                foreach (float z in new[] { z0, z1 }) frame.Rod(V(35 + side * 1.4f, 3.07f, z), V(35, 3.45f, z), .022f, .022f, 12);
            }
            foreach (float z in new[] { z0 - .245f, z1 + .245f }) cloth.SoftBox(V(35, 3.11f, z), V(3.1f, .31f, .028f), .009f);
            var lightPath = new List<Vector3>(); var lightRadii = new List<float>();
            for (int i = 0; i <= 56; i++)
            {
                float u = i / 56f; Vector3 at = V(35, 3.36f - Mathf.Sin(u * Mathf.PI) * .12f, z0 + u * length);
                lightPath.Add(at); lightRadii.Add(.006f);
                if (i % 4 == 0)
                {
                    wire.Lathe(at - Vector3.up * .023f, new[] { P(.019f, 0), P(.019f, .027f), P(.01f, .04f) }, 10);
                    bulbs.Ellipsoid(at - Vector3.up * .052f, V(.028f, .037f, .028f), 6, 10);
                }
            }
            wire.Tube(lightPath, lightRadii, 6, false);
            Emit("CV_Arrival_turned_canopy_posts_and_roof_frame", frame, Mat("CivicArrivalBrass", new Color(.62f, .45f, .22f), .62f, .7f));
            Emit("CV_Arrival_tensioned_sewn_canopy_and_valance", cloth, Mat("CivicCanopyCanvas", new Color(.82f, .81f, .74f), .16f));
            Emit("CV_Arrival_canopy_inner_lining", underside, Mat("CivicCanopyLining", new Color(.73f, .69f, .58f), .15f));
            Emit("CV_Arrival_fitted_canopy_snow", snow, Original("Snow")); Emit("CV_Arrival_canopy_cable_and_sockets", wire, Original("Iron"));
            Emit("CV_Arrival_opal_canopy_bulbs", bulbs, Mat("CivicArrivalBulbs", new Color(.95f, .79f, .5f), .4f, 0, new Color(1.4f, .9f, .37f)), false);
            CivicPressLine(); CivicSearchlights();
            foreach (var light in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (light.name == "Canopy light source") { light.intensity = 3.6f; light.color = new Color(1, .85f, .64f); }
            report.Add("Arrival: tensioned double-sided canvas canopy with sewn scalloped valance, shaped posts, roof frame, sockets, opal bulbs and fitted snow; truss-backed photo wall, grommets and turned press-line stanchions with continuous velvet ropes.");
        }

        static void CivicPressLine()
        {
            var banner = new PropMesh(); var truss = new PropMesh(); var fittings = new PropMesh(); var rope = new PropMesh();
            float foot = L.SidewalkTop;
            banner.SoftBox(V(28, (foot + .1f + 2.55f) * .5f, 12.483f), V(7.2f, 2.55f - foot - .1f, .032f), .012f);
            foreach (float x in new[] { 24.35f, 31.65f })
            {
                truss.Rod(V(x, foot + .03f, 12.52f), V(x, 2.63f, 12.52f), .035f, .035f, 14);
                foreach (float z in new[] { 12.27f, 12.81f }) truss.SoftBox(V(x, foot + .026f, z), V(.55f, .052f, .13f), .012f);
                truss.Rod(V(x, foot + .055f, 12.78f), V(x, 1.6f, 12.52f), .017f, .017f, 10);
            }
            truss.Rod(V(24.35f, 2.62f, 12.52f), V(31.65f, 2.62f, 12.52f), .035f, .035f, 14);
            for (int i = 0; i <= 15; i++)
            {
                float x = 24.48f + i * .47f;
                foreach (float y in new[] { foot + .17f, 2.49f }) fittings.Ring(V(x, y, 12.459f), Vector3.back, .014f, .0035f, 10, 4);
            }
            var stops = new List<Vector3>(); for (float x = 24.6f; x <= 31.5f; x += 1.75f) stops.Add(V(x, foot, 11));
            foreach (Vector3 p in stops)
                fittings.Lathe(p, new[] { P(.155f, 0), P(.155f, .035f), P(.085f, .075f), P(.032f, .15f), P(.027f, .83f), P(.05f, .87f), P(.04f, .95f), P(0, 1.005f) }, 20);
            for (int span = 0; span + 1 < stops.Count; span++)
            {
                var path = new List<Vector3>(); var radii = new List<float>();
                for (int i = 0; i <= 20; i++) { float u = i / 20f; path.Add(Vector3.Lerp(stops[span], stops[span + 1], u) + Vector3.up * (.93f - Mathf.Sin(u * Mathf.PI) * .16f)); radii.Add(.021f); }
                rope.Tube(path, radii, 10);
            }
            Emit("CV_Arrival_photo_backdrop_canvas", banner, Mat("CivicBackdropLinen", new Color(.88f, .86f, .8f), .17f));
            Emit("CV_Arrival_photo_backdrop_tube_frame_and_feet", truss, Original("Steel"));
            Emit("CV_Arrival_backdrop_grommets_and_turned_stanchions", fittings, Original("Brass"));
            Emit("CV_Arrival_continuous_press_velvet_ropes", rope, Mat("CivicPressVelvet", new Color(.48f, .035f, .065f), .21f));
        }

        static void CivicSearchlights()
        {
            var stands = new PropMesh(); var standsHardware = new PropMesh();
            foreach (var sweep in UnityEngine.Object.FindObjectsByType<SearchlightSweep>(FindObjectsSortMode.None).OrderBy(s => ScenePath(s.transform), StringComparer.Ordinal))
            {
                Transform head = sweep.transform; Vector3 foot = head.position - Vector3.up * .95f;
                stands.Lathe(foot, new[] { P(.49f, 0), P(.49f, .06f), P(.43f, .08f), P(.43f, .17f), P(.34f, .22f) }, 32);
                foreach (int side in new[] { -1, 1 })
                {
                    stands.SoftBox(foot + V(side * .51f, .63f, 0), V(.1f, .85f, .14f), .025f);
                    standsHardware.Rod(foot + V(side * .56f, .95f, 0), foot + V(side * .45f, .95f, 0), .075f, .075f, 20);
                }
                for (int bolt = 0; bolt < 6; bolt++)
                {
                    float a = bolt * Mathf.PI / 3; standsHardware.Lathe(foot + V(Mathf.Cos(a) * .38f, .07f, Mathf.Sin(a) * .38f), new[] { P(.023f, 0), P(.023f, .025f), P(0, .025f) }, 6);
                }
                var drum = new PropMesh(); var fittings = new PropMesh(); var lens = new PropMesh();
                drum.Lathe(V(0, -.42f, 0), new[] { P(.31f, 0), P(.38f, .05f), P(.4f, .13f), P(.4f, .69f), P(.43f, .74f), P(.43f, .8f), P(.36f, .81f), P(.36f, .76f) }, 40);
                for (int ring = 0; ring < 5; ring++) fittings.Ring(V(0, -.31f + ring * .145f, 0), Vector3.up, .402f, .011f, 40, 5);
                drum.Lathe(V(0, -.425f, 0), new[] { P(0, 0), P(.31f, 0), P(.31f, .014f), P(0, .014f) }, 32);
                lens.Lathe(V(0, .387f, 0), new[] { P(0, 0), P(.354f, 0), P(.354f, .016f), P(0, .024f) }, 40);
                for (int latch = 0; latch < 6; latch++)
                {
                    float a = latch * Mathf.PI / 3;
                    fittings.SoftBox(V(Mathf.Cos(a) * .422f, .335f, Mathf.Sin(a) * .422f), V(.035f, .1f, .045f), .009f, Quaternion.Euler(0, -a * Mathf.Rad2Deg, 0));
                }
                Emit("CV_Moving_Searchlight_rolled_drum", drum, Mat("CivicSearchlightCase", new Color(.19f, .22f, .23f), .45f, .6f), true, head, true);
                Emit("CV_Moving_Searchlight_ribs_and_latches", fittings, Original("Steel"), true, head, true);
                Emit("CV_Moving_Searchlight_fitted_lens", lens, Original("SearchlightLens"), false, head, true);
            }
            Emit("CV_Searchlight_turned_swivel_bases_and_yokes", stands, Mat("CivicSearchlightStand", new Color(.2f, .24f, .24f), .4f, .6f));
            Emit("CV_Searchlight_pivots_and_baseplate_bolts", standsHardware, Original("Steel"));
            report.Add("Two roof searchlights: rolled drums, cooling ribs, latches and fitted lenses parented to their original sweep heads; turned swivel bases, pivots and bolts. Original beams and sweep components retained.");
        }
    }
}
#endif
