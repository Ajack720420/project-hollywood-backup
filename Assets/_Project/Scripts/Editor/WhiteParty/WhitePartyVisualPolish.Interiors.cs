#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using L = ProjectHollywood.Gameplay.WhitePartyLayout;

namespace ProjectHollywood.Editor.WhiteParty
{
    public static partial class WhitePartyVisualPolish
    {
        static void IceSwans()
        {
            Replace("Ice swan", "Ice plinth");
            var ice = new PropMesh(); var carved = new PropMesh(); var plinth = new PropMesh(); var trim = new PropMesh();
            foreach (var item in new[] { (foot: V(34.6f, L.TownhouseGround, 28.4f), scale: 1.1f), (foot: V(31, .14f, 33.2f), scale: 1.5f) })
            {
                Vector3 foot = item.foot; float s = item.scale;
                // Seat the swan belly flush onto the marble plinth top (y = foot + 0.768) so it never hovers.
                Vector3 b = foot + Vector3.up * (.765f - .05f * s);
                plinth.SoftBox(foot + Vector3.up * .39f, V(.95f, .76f, .95f), .05f);
                trim.SoftBox(foot + Vector3.up * .075f, V(1, .045f, 1), .015f);
                trim.SoftBox(foot + Vector3.up * .75f, V(.99f, .035f, .99f), .014f);
                ice.Ellipsoid(b + V(0, .32f, -.04f) * s, V(.3f, .27f, .5f) * s, 12, 22);
                Vector3[] neck = { V(0, .35f, .23f), V(0, .45f, .37f), V(0, .6f, .43f), V(0, .77f, .4f), V(0, .94f, .29f), V(0, 1.09f, .23f), V(0, 1.23f, .26f), V(0, 1.31f, .36f), V(0, 1.32f, .46f) };
                float[] radii = { .115f, .105f, .087f, .073f, .062f, .058f, .057f, .064f, .065f };
                ice.Tube(neck.Select(p => b + p * s).ToArray(), radii.Select(r => r * s).ToArray(), 14);
                ice.Ellipsoid(b + V(0, 1.32f, .48f) * s, V(.085f, .079f, .135f) * s, 10, 18);
                carved.Rod(b + V(0, 1.306f, .57f) * s, b + V(0, 1.29f, .74f) * s, .047f * s, .006f * s, 10);
                foreach (int side in new[] { -1, 1 })
                {
                    ice.Ellipsoid(b + V(side * .28f, .6f, -.12f) * s, V(.095f, .37f, .34f) * s, 10, 18, Quaternion.Euler(10, 0, -side * 32));
                    for (int f = 0; f < 7; f++)
                    {
                        Vector3 from = b + V(side * .23f, .48f, .1f - f * .065f) * s;
                        Vector3 to = b + V(side * (.57f + f * .023f), .99f - f * .033f, .07f - f * .11f) * s;
                        ice.Tube(new[] { from, Vector3.Lerp(from, to, .6f) + Vector3.up * .06f * s, to }, new[] { .065f * s, .052f * s, .006f * s }, 9);
                        carved.Rod(Vector3.Lerp(from, to, .3f) + V(side * .045f, .015f, 0) * s, to, .009f * s, .002f * s, 5);
                    }
                }
                ice.Tube(new[] { b + V(0, .3f, -.35f) * s, b + V(0, .42f, -.57f) * s, b + V(0, .57f, -.66f) * s }, new[] { .16f * s, .09f * s, .004f * s }, 12);
            }
            Emit("Ice_swans_sculpted", ice, Mat("CarvedGlacier", new Color(.62f, .82f, .94f, .88f), .95f, .02f, new Color(.035f, .055f, .075f)));
            Emit("Ice_swans_feather_incisions", carved, Mat("IceEdges", new Color(.3f, .55f, .7f), .9f, .15f));
            Emit("Ice_swans_bevelled_plinths", plinth, Mat("PlinthMarble", new Color(.86f, .88f, .87f), .7f, 0, null, Original("Marble")));
            Emit("Ice_swans_brass_plinth_reveals", trim, Mat("SatinBrass", new Color(.7f, .48f, .2f), .62f, .7f));
            report.Add("Two ice swans: continuous S-curved necks, sculpted feather fans, tails, beaks and bevelled marble plinths.");
        }

        static void PartyEquipment()
        {
            Replace("Speaker stack", "Speaker cones", "DJ booth", "Turntables");
            float g = L.TownhouseGround;
            var black = new PropMesh(); var rubber = new PropMesh(); var cones = new PropMesh(); var metal = new PropMesh(); var brass = new PropMesh(); var leds = new PropMesh();
            Quaternion face = Quaternion.FromToRotation(Vector3.up, Vector3.back);
            foreach (float x in new[] { 23.2f, 30.4f })
            {
                black.SoftBox(V(x, g + 1.2f, 28.7f), V(.9f, 2.4f, .8f), .055f);
                rubber.SoftBox(V(x, g + 1.2f, 28.287f), V(.8f, 2.27f, .035f), .035f);
                for (int k = 0; k < 3; k++)
                {
                    Vector3 c = V(x, g + .47f + k * .7f, 28.257f);
                    cones.Lathe(c, new[] { P(0, -.033f), P(.075f, -.033f), P(.185f, 0), P(.211f, .008f), P(.23f, .008f) }, 28, face);
                    rubber.Ring(c + Vector3.back * .008f, Vector3.back, .213f, .02f, 28, 7);
                    metal.Ring(c, Vector3.back, .242f, .009f, 28, 5);
                    rubber.Ellipsoid(c + Vector3.back * .012f, V(.078f, .03f, .078f), 7, 14, face);
                    for (int screw = 0; screw < 6; screw++)
                    {
                        float a = screw * Mathf.PI / 3;
                        metal.Rod(c + V(Mathf.Cos(a) * .243f, Mathf.Sin(a) * .243f, -.003f), c + V(Mathf.Cos(a) * .243f, Mathf.Sin(a) * .243f, -.012f), .009f, .009f, 6);
                    }
                }
                foreach (int side in new[] { -1, 1 })
                {
                    black.SoftBox(V(x + side * .455f, g + 1.25f, 28.7f), V(.02f, .28f, .18f), .025f);
                    metal.Rod(V(x + side * .473f, g + 1.16f, 28.7f), V(x + side * .473f, g + 1.34f, 28.7f), .018f, .018f, 7);
                    rubber.SoftBox(V(x + side * .24f, g + .12f, 28.248f), V(.23f, .1f, .02f), .035f);
                }
                brass.SoftBox(V(x, g + 2.29f, 28.245f), V(.16f, .045f, .008f), .006f);
            }
            black.SoftBox(V(26.8f, g + .53f, 28.9f), V(4.8f, 1.06f, 1), .045f);
            metal.SoftBox(V(26.8f, g + 1.105f, 28.9f), V(4.94f, .09f, 1.06f), .025f);
            black.SoftBox(V(26.8f, g + .15f, 30.05f), V(5.6f, .3f, .9f), .025f);
            for (int j = 0; j < 25; j++)
                brass.SoftBox(V(24.48f + j * .193f, g + .53f, 28.391f), V(.016f, .83f, .018f), .004f);
            brass.SoftBox(V(26.8f, g + .99f, 28.38f), V(4.65f, .022f, .025f), .006f);
            foreach (float x in new[] { 25.6f, 28f })
            {
                black.SoftBox(V(x, g + 1.19f, 28.9f), V(.85f, .09f, .68f), .025f);
                Vector3 c = V(x - .065f, g + 1.24f, 28.9f);
                metal.Lathe(c, new[] { P(0, 0), P(.265f, 0), P(.265f, .024f), P(0, .024f) }, 32);
                rubber.Lathe(c + Vector3.up * .026f, new[] { P(0, 0), P(.245f, 0), P(.245f, .008f), P(0, .008f) }, 32);
                foreach (float radius in new[] { .17f, .2f, .227f }) metal.Ring(c + Vector3.up * .035f, Vector3.up, radius, .002f, 32, 4);
                brass.Lathe(c + Vector3.up * .036f, new[] { P(0, 0), P(.055f, 0), P(.055f, .003f), P(0, .003f) }, 18);
                metal.Rod(c + Vector3.up * .035f, c + Vector3.up * .055f, .006f, .006f, 8);
                metal.Tube(new[] { V(x + .27f, g + 1.25f, 29.08f), V(x + .27f, g + 1.33f, 29.08f), V(x + .18f, g + 1.33f, 28.75f), V(x + .11f, g + 1.29f, 28.71f) }, new[] { .013f, .013f, .01f, .012f }, 7);
                leds.SoftBox(V(x - .31f, g + 1.243f, 28.65f), V(.05f, .008f, .045f), .006f);
            }
            black.SoftBox(V(26.8f, g + 1.2f, 28.9f), V(1, .13f, .7f), .02f);
            for (int channel = 0; channel < 5; channel++)
            {
                float x = 26.44f + channel * .18f;
                for (int j = 0; j < 3; j++)
                {
                    metal.Rod(V(x, g + 1.27f, 29.1f - j * .1f), V(x, g + 1.31f, 29.1f - j * .1f), .023f, .02f, 10);
                    leds.SoftBox(V(x + .04f, g + 1.271f, 29.1f - j * .1f), V(.012f, .004f, .03f), .002f);
                }
                metal.SoftBox(V(x, g + 1.274f, 28.72f), V(.015f, .006f, .2f), .003f);
                brass.SoftBox(V(x, g + 1.285f, 28.69f + channel * .018f), V(.06f, .02f, .028f), .006f);
            }
            Emit("DJ_speaker_cabinets_and_decks", black, Mat("AudioBlack", new Color(.055f, .06f, .07f), .3f));
            Emit("DJ_woofer_surrounds_and_vinyl", rubber, Mat("SpeakerRubber", new Color(.027f, .033f, .04f), .18f));
            Emit("DJ_recessed_driver_cones", cones, Mat("SpeakerPaper", new Color(.15f, .17f, .18f), .22f));
            Emit("DJ_machined_hardware", metal, Mat("BrushedAudioMetal", new Color(.44f, .49f, .52f), .58f, .65f));
            Emit("DJ_brass_fluting_and_controls", brass, Mat("AudioBrass", new Color(.62f, .42f, .18f), .6f, .7f));
            Emit("DJ_console_status_lights", leds, Mat("ConsoleLED", new Color(.12f, .7f, .62f), .5f, 0, new Color(.04f, .6f, .45f)), false);
            // Preserve the colour pattern but stop the floor bleaching out the nearby prop silhouettes.
            foreach (var r in sources.Where(r => r.name.StartsWith("Dance floor (", StringComparison.Ordinal)))
            {
                Color tint = r.name.Contains("pink") ? new Color(.42f, .12f, .3f) : r.name.Contains("blue") ? new Color(.12f, .25f, .44f) : new Color(.65f, .67f, .72f);
                r.sharedMaterial = Mat(r.name.Contains("pink") ? "DanceRose" : r.name.Contains("blue") ? "DanceBlue" : "DancePearl", tint, .68f, .12f, tint * .42f);
            }
            // The original DJ spots faced away from the booth. Reuse them to reveal the modelled fronts.
            foreach (var light in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None).Where(l => l.name == "DJ spot"))
            {
                bool key = light.transform.position.x > 25;
                light.transform.position = key ? V(26.8f, g + 2.5f, 24.5f) : V(24, g + 3.6f, 26);
                light.transform.LookAt(V(26.8f, g + 1.05f, 28.8f));
                light.spotAngle = 88;
                light.intensity = key ? 24 : 14;
                light.color = key ? new Color(1, .81f, .67f) : new Color(.52f, .65f, 1);
            }
            report.Add("DJ booth: fluted brass front, turntables, mixer controls and correctly facing recessed speaker drivers; floor glare reduced.");
        }

        static void Laundry()
        {
            Replace("Machines", "Dryer doors", "Industrial dryer", "Dryer drum door", "Plastic chairs", "Folding tables");
            var enamel = new PropMesh(); var steel = new PropMesh(); var dark = new PropMesh(); var drums = new PropMesh(); var glass = new PropMesh(); var leds = new PropMesh(); var chairs = new PropMesh(); var tubes = new PropMesh();
            var p = L.Laundromat; int count = 0;
            for (float z = -17.6f; z < -11; z += .85f)
            {
                enamel.SoftBox(V(p.maxX - .7f, .58f, z), V(.8f, .94f, .76f), .035f);
                enamel.SoftBox(V(p.minX + .725f, 1.155f, z), V(.85f, 2.09f, .76f), .035f);
                dark.SoftBox(V(p.maxX - .7f, .16f, z), V(.79f, .1f, .74f), .015f);
                dark.SoftBox(V(p.minX + .725f, .16f, z), V(.84f, .1f, .74f), .015f);
                MachineFront(steel, dark, drums, glass, leds, V(p.maxX - 1.11f, .55f, z), Vector3.left, .255f, false);
                MachineFront(steel, dark, drums, glass, leds, V(p.minX + 1.16f, .65f, z), Vector3.right, .28f, true);
                MachineFront(steel, dark, drums, glass, leds, V(p.minX + 1.16f, 1.65f, z), Vector3.right, .28f, true);
                count += 3;
            }
            Vector3 industrial = V(-33.8f, .11f, -19.8f);
            steel.SoftBox(industrial + V(-.05f, 1.1f, 0), V(1.4f, 2.2f, 1.2f), .045f);
            MachineFront(steel, dark, drums, glass, leds, industrial + V(.66f, .98f, 0), Vector3.right, .45f, true);
            enamel.SoftBox(V(-29.8f, .885f, -14.95f), V(1.6f, .07f, 4.9f), .025f);
            foreach (float x in new[] { -30.4f, -29.2f }) foreach (float z in new[] { -17.1f, -12.8f })
            {
                steel.Rod(V(x, .11f, z), V(x, .85f, z), .035f, .03f, 8);
                steel.SoftBox(V(x, .125f, z), V(.13f, .03f, .13f), .012f);
            }
            foreach (float x in new[] { -30.4f, -29.2f }) steel.Rod(V(x, .3f, -17.1f), V(x, .3f, -12.8f), .023f, .023f, 7);
            for (float z = -12; z > -17.5f; z -= 1.2f)
            {
                chairs.SoftBox(V(-32, .445f, z), V(.42f, .06f, .45f), .028f);
                chairs.SoftBox(V(-32.22f, .7f, z), V(.065f, .46f, .44f), .03f, Quaternion.Euler(0, 0, -8));
                foreach (int x in new[] { -1, 1 }) foreach (int s in new[] { -1, 1 })
                    steel.Rod(V(-32 + x * .19f, .11f, z + s * .2f), V(-32 + x * .15f, .42f, z + s * .16f), .016f, .016f, 7);
            }
            foreach (float z in new[] { -13f, -18f })
            {
                steel.SoftBox(V(-29.8f, 3.98f, z), V(1.35f, .07f, .22f), .02f);
                foreach (float side in new[] { -.065f, .065f })
                    tubes.Rod(V(-30.38f, 3.93f, z + side), V(-29.22f, 3.93f, z + side), .022f, .022f, 8);
            }
            foreach (var light in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None).Where(l => l.name == "Laundromat fluorescent"))
            {
                light.color = new Color(.88f, .94f, 1); light.intensity = light.transform.position.z > -15 ? 4.8f : 3.6f; light.range = 11;
            }
            Emit("Laundry_rounded_enamel_cabinets", enamel, Mat("ApplianceEnamel", new Color(.78f, .81f, .78f), .5f));
            Emit("Laundry_stainless_rims_and_frames", steel, Mat("ApplianceSteel", new Color(.59f, .65f, .68f), .62f, .65f));
            Emit("Laundry_gaskets_and_control_panels", dark, Mat("ApplianceGasket", new Color(.035f, .045f, .052f), .3f));
            Emit("Laundry_recessed_drum_faces", drums, Mat("DrumSteel", new Color(.24f, .3f, .33f), .62f, .7f));
            Emit("Laundry_convex_door_glass", glass, Mat("PortholeGlass", new Color(.12f, .27f, .31f, .5f), .94f), false);
            Emit("Laundry_digital_displays", leds, Mat("LaundryDisplay", new Color(.08f, .62f, .48f), .5f, 0, new Color(.035f, .45f, .27f)), false);
            Emit("Laundry_moulded_waiting_chairs", chairs, Mat("MouldedChair", new Color(.77f, .28f, .065f), .45f));
            Emit("Laundry_fluorescent_tubes", tubes, Mat("FluorescentDiffuser", new Color(.87f, .94f, 1), .4f, 0, new Color(1.4f, 1.65f, 1.8f)), false);
            report.Add($"{count} front-load appliances plus the hiding dryer: round glass portholes, drums, seals, handles and controls; tables and chairs have legs.");
        }

        static void MachineFront(PropMesh steel, PropMesh dark, PropMesh drum, PropMesh glass, PropMesh led, Vector3 at, Vector3 normal, float radius, bool dryer)
        {
            Quaternion face = Quaternion.FromToRotation(Vector3.up, normal), q = Quaternion.LookRotation(normal);
            steel.Lathe(at, new[] { P(radius - .02f, -.005f), P(radius + .035f, 0), P(radius + .04f, .025f), P(radius + .025f, .055f), P(radius - .025f, .052f) }, 28, face);
            dark.Ring(at + normal * .038f, normal, radius - .026f, .018f, 28, 7);
            drum.Lathe(at - normal * .004f, new[] { P(0, 0), P(radius - .06f, 0), P(radius - .045f, .015f), P(radius - .04f, .03f) }, 28, face);
            for (int i = 0; i < 12; i++)
            {
                float a = i * Mathf.PI / 6;
                Vector3 p = at + q * V(Mathf.Cos(a) * radius * .6f, Mathf.Sin(a) * radius * .6f, .006f);
                dark.Ellipsoid(p, V(.011f, .004f, .011f), 4, 6, face);
            }
            glass.Ellipsoid(at + normal * .042f, V(radius - .042f, .035f, radius - .042f), 8, 24, face);
            Vector3 panel = at + Vector3.up * (radius + .105f);
            dark.SoftBox(panel + normal * .008f, V(radius * 2.3f, .13f, .025f), .012f, q);
            Vector3 display = panel + q * V(-radius * .28f, 0, .026f);
            led.SoftBox(display, V(.105f, .038f, .004f), .004f, q);
            steel.Rod(panel + q * V(radius * .75f, 0, .025f), panel + q * V(radius * .75f, 0, .055f), .029f, .025f, 14);
            for (int j = 0; j < 3; j++) led.SoftBox(panel + q * V(radius * .2f + j * .035f, -.025f, .026f), V(.009f, .008f, .004f), .002f, q);
            Vector3 c = at + q * V(radius * .87f, 0, .06f);
            steel.Tube(new[] { c + Vector3.up * .09f, c + normal * .045f + Vector3.up * .065f, c + normal * .045f - Vector3.up * .065f, c - Vector3.up * .09f }, new[] { .016f, .018f, .018f, .016f }, 7);
            if (dryer) for (int j = 0; j < 5; j++)
                dark.SoftBox(at + q * V((j - 2) * .065f, -radius - .09f, .008f), V(.034f, .045f, .006f), .008f, q);
        }

        static void Champagne()
        {
            Replace("Champagne tower");
            var crystal = new PropMesh(); var rims = new PropMesh(); var wine = new PropMesh();
            Vector3 b = V(23, L.TownhouseGround + 1.1f, 18);
            for (int level = 0; level < 4; level++)
            {
                int count = 4 - level;
                for (int i = 0; i < count; i++) for (int j = 0; j < count; j++)
                {
                    Vector3 at = b + V((i - (count - 1) * .5f) * .145f, level * .155f, (j - (count - 1) * .5f) * .145f);
                    crystal.Lathe(at, new[] { P(0, 0), P(.044f, .002f), P(.045f, .006f), P(.012f, .012f), P(.006f, .025f), P(.006f, .083f), P(.018f, .091f), P(.042f, .106f), P(.057f, .13f), P(.061f, .153f), P(.058f, .153f), P(.054f, .132f), P(.037f, .111f), P(.013f, .099f), P(0, .098f) }, 18);
                    rims.Ring(at + Vector3.up * .153f, Vector3.up, .0595f, .002f, 18, 5);
                    wine.Lathe(at, new[] { P(0, .101f), P(.036f, .114f), P(.052f, .135f), P(0, .135f) }, 18);
                }
            }
            Emit("Champagne_coupe_crystal", crystal, Mat("CoupeCrystal", new Color(.82f, .91f, .95f, .3f), .96f), false);
            Emit("Champagne_fine_glass_rims", rims, Mat("CoupeRim", new Color(.8f, .85f, .83f), .9f, .15f));
            Emit("Champagne_in_the_bowls", wine, Mat("ChampagneWine", new Color(.82f, .62f, .24f, .65f), .85f), false);
            report.Add("Champagne tower: stemmed open coupe bowls, fine rims and separate champagne surfaces.");
        }
    }
}
#endif
