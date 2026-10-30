#if UNITY_EDITOR
using UnityEngine;
using L = ProjectHollywood.Gameplay.WhitePartyLayout;

namespace ProjectHollywood.Editor.WhiteParty
{
    public static partial class WhitePartyVisualPolish
    {
        static void StreetKiosk()
        {
            Replace("Newsstand", "Newsstand magazines", "Newsstand snow", "Sign text: NEWS • LOTTO • BABY OIL");
            Vector3 at = V(9.4f, L.SidewalkTop, 16);
            var green = new PropMesh(); var trim = new PropMesh(); var recess = new PropMesh();
            var brass = new PropMesh(); var paper = new PropMesh(); var ink = new PropMesh();
            var red = new PropMesh(); var blue = new PropMesh(); var gold = new PropMesh();
            var lens = new PropMesh(); var snow = new PropMesh();
            // The service face looks toward the boulevard (-X). Real reveals and shelves give the
            // magazine display depth while keeping the original solid kiosk footprint.
            green.SoftBox(at + V(0, .39f, 0), V(2.18f, .78f, 2.76f), .035f);
            green.SoftBox(at + V(1.01f, 1.64f, 0), V(.16f, 1.76f, 2.76f), .02f);
            foreach (int s in new[] { -1, 1 })
            {
                green.SoftBox(at + V(0, 1.64f, s * 1.32f), V(2.12f, 1.76f, .12f), .015f);
                trim.SoftBox(at + V(-1.11f, 1.49f, s * 1.265f), V(.075f, 1.35f, .085f), .012f);
                trim.SoftBox(at + V(0, .11f, s * 1.355f), V(2.2f, .15f, .045f), .009f);
            }
            recess.SoftBox(at + V(-.88f, 1.49f, 0), V(.07f, 1.32f, 2.48f), .005f);
            green.SoftBox(at + V(-1.05f, 2.36f, 0), V(.16f, .43f, 2.77f), .025f);
            foreach (float y in new[] { .81f, 2.15f, 2.58f })
                trim.SoftBox(at + V(-1.14f, y, 0), V(.11f, .065f, 2.83f), .012f);
            trim.SoftBox(at + V(0, 2.64f, 0), V(2.36f, .13f, 2.96f), .045f);
            trim.SoftBox(at + V(0, 2.74f, 0), V(2.19f, .08f, 2.79f), .025f);
            // Small raised ribs on the metal cap, with irregular thin snow instead of a white block.
            for (float z = -1.15f; z < 1.3f; z += .38f)
                trim.Rod(at + V(-1.08f, 2.79f, z), at + V(1.08f, 2.79f, z), .014f, .014f, 6);
            snow.Ellipsoid(at + V(.12f, 2.81f, .1f), V(1.03f, .065f, 1.29f), 6, 20);
            snow.Ellipsoid(at + V(-.48f, 2.79f, -.96f), V(.46f, .047f, .36f), 5, 14);
            // Three banks of individual folded magazines; covers are code-native graphics.
            for (int row = 0; row < 3; row++)
            {
                float y = 1.05f + row * .39f;
                trim.SoftBox(at + V(-1.05f, y - .155f, 0), V(.31f, .025f, 2.45f), .006f);
                brass.Rod(at + V(-1.21f, y - .07f, -1.2f), at + V(-1.21f, y - .07f, 1.2f), .012f, .012f, 6);
                for (int col = 0; col < 6; col++)
                {
                    float z = -1.025f + col * .41f;
                    Vector3 p = at + V(-1.115f, y + .035f, z);
                    paper.SoftBox(p, V(.055f, .33f, .35f), .005f);
                    var cover = (row + col) % 3 == 0 ? red : (row + col) % 3 == 1 ? blue : gold;
                    cover.SoftBox(p + V(-.031f, 0, 0), V(.008f, .314f, .335f), .003f);
                    paper.SoftBox(p + V(-.038f, .111f, 0), V(.006f, .033f, .286f), .002f);
                    ink.SoftBox(p + V(-.038f, -.015f, -.045f), V(.006f, .117f, .151f), .003f);
                    if ((row + col) % 3 == 0)
                    {
                        paper.Ellipsoid(p + V(-.043f, .014f, -.045f), V(.003f, .026f, .024f), 6, 12);
                        paper.Ellipsoid(p + V(-.043f, -.038f, -.045f), V(.003f, .031f, .047f), 6, 12);
                    }
                    else if ((row + col) % 3 == 1)
                    {
                        for (int tower = 0; tower < 4; tower++)
                        {
                            float height = .037f + ((tower + row) % 3) * .018f;
                            paper.SoftBox(p + V(-.043f, -.07f + height * .5f, -.097f + tower * .035f), V(.004f, height, .025f), .001f);
                        }
                    }
                    else
                    {
                        paper.Ring(p + V(-.043f, -.014f, -.045f), Vector3.left, .043f, .005f, 16, 4);
                        paper.Rod(p + V(-.043f, -.056f, -.045f), p + V(-.043f, .028f, -.045f), .003f, .003f, 4);
                        paper.Rod(p + V(-.043f, -.014f, -.087f), p + V(-.043f, -.014f, -.003f), .003f, .003f, 4);
                    }
                    for (int line = 0; line < 4; line++)
                        paper.SoftBox(p + V(-.043f, .041f - line * .021f, .091f), V(.004f, .006f, .083f - (line % 2) * .018f), .001f);
                    paper.SoftBox(p + V(-.042f, -.107f, .014f), V(.004f, .009f, .245f), .001f);
                    paper.SoftBox(p + V(-.042f, -.127f, -.025f), V(.004f, .007f, .17f), .001f);
                }
            }
            // Plinth panels, corner rivets, a side service door and louvred ventilation.
            foreach (float z in new[] { -.84f, 0, .84f })
            {
                trim.SoftBox(at + V(-1.102f, .39f, z), V(.025f, .53f, .73f), .018f);
                green.SoftBox(at + V(-1.12f, .39f, z), V(.014f, .46f, .66f), .013f);
            }
            recess.SoftBox(at + V(.06f, 1.17f, -1.389f), V(.97f, 1.92f, .019f), .015f);
            green.SoftBox(at + V(.06f, 1.17f, -1.407f), V(.9f, 1.85f, .022f), .018f);
            brass.SoftBox(at + V(-.26f, 1.11f, -1.427f), V(.03f, .19f, .035f), .008f);
            for (int i = 0; i < 6; i++) trim.SoftBox(at + V(.12f, 1.62f + i * .055f, -1.427f), V(.6f, .028f, .032f), .006f);
            trim.SoftBox(at + V(-1.205f, 2.145f, 0), V(.18f, .07f, 2.35f), .01f);
            lens.SoftBox(at + V(-1.215f, 2.104f, 0), V(.14f, .012f, 2.2f), .004f);
            Sign("NEWS • LOTTO", at + V(-1.142f, 2.38f, 0), Vector3.left, .032f, new Color(1, .87f, .54f));
            var titles = new[] { "CITY", "WEEKEND", "SPORT", "STYLE", "NIGHTS", "STREETS" };
            for (int i = 0; i < titles.Length; i++)
                Sign(titles[i], at + V(-1.162f, 1.942f, -1.025f + i * .41f), Vector3.left, titles[i].Length > 5 ? .007f : .009f, Color.white);
            Sign("BABY OIL • OPEN LATE", at + V(-1.145f, .39f, 0), Vector3.left, .015f, new Color(.91f, .88f, .7f));
            foreach (var light in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (light.name == "Newsstand light source")
                {
                    light.transform.position = at + V(-1.42f, 2.06f, 0);
                    light.intensity = .85f; light.range = 5; light.color = new Color(1, .86f, .64f);
                }
            Emit("Kiosk_enamel_cabinet_and_service_door", green, Mat("KioskBottleGreen", new Color(.055f, .22f, .16f), .35f, .25f));
            Emit("Kiosk_rolled_roof_frames_and_shelves", trim, Mat("KioskDarkGreenTrim", new Color(.095f, .14f, .12f), .42f, .45f));
            Emit("Kiosk_recessed_display", recess, Mat("KioskRecess", new Color(.026f, .038f, .033f), .19f));
            Emit("Kiosk_brass_rails_and_hardware", brass, Mat("KioskAgedBrass", new Color(.54f, .4f, .18f), .45f, .65f));
            Emit("Kiosk_magazine_paper_and_print", paper, Mat("KioskNewsprint", new Color(.82f, .79f, .67f), .2f));
            Emit("Kiosk_cover_ink", ink, Mat("KioskInk", new Color(.055f, .075f, .09f), .2f));
            Emit("Kiosk_red_magazines", red, Mat("MagazineOxblood", new Color(.62f, .1f, .075f), .3f));
            Emit("Kiosk_blue_magazines", blue, Mat("MagazineOcean", new Color(.075f, .32f, .42f), .3f));
            Emit("Kiosk_gold_magazines", gold, Mat("MagazineOchre", new Color(.78f, .51f, .14f), .3f));
            Emit("Kiosk_under_canopy_light", lens, Mat("KioskWarmDiffuser", new Color(.38f, .3f, .2f), .4f, 0, new Color(1, .7f, .32f)), false);
            Emit("Kiosk_windblown_roof_snow", snow, Original("Snow"));
            report.Add("Street kiosk: recessed three-tier magazine racks, 18 printed covers, panelled enamel cabinet, service door, louvres, rolled roof and a fitted practical light.");
        }

        static void StreetUtilities()
        {
            Replace("Mailbox", "Steam stack stripes", "Steam stack white", "Manhole");
            var blue = new PropMesh(); var dark = new PropMesh(); var steel = new PropMesh();
            var paper = new PropMesh(); var snow = new PropMesh(); var white = new PropMesh();
            var orange = new PropMesh(); var amber = new PropMesh(); var iron = new PropMesh();
            Vector3 mail = V(-10.6f, L.SidewalkTop, 24.25f);
            blue.SoftBox(mail + Vector3.up * .8f, V(.6f, .72f, .5f), .025f);
            blue.Lathe(mail + Vector3.up * 1.16f,
                new[] { P(0, -.25f), P(.28f, -.25f), P(.3f, -.22f), P(.3f, .22f), P(.28f, .25f), P(0, .25f) },
                32, Quaternion.FromToRotation(Vector3.up, Vector3.forward));
            foreach (int x in new[] { -1, 1 }) foreach (int z in new[] { -1, 1 })
            {
                blue.SoftBox(mail + V(x * .235f, .23f, z * .185f), V(.075f, .46f, .075f), .014f);
                dark.SoftBox(mail + V(x * .235f, .025f, z * .185f), V(.12f, .05f, .12f), .009f);
            }
            dark.SoftBox(mail + V(.296f, 1.23f, 0), V(.027f, .11f, .39f), .012f);
            blue.SoftBox(mail + V(.32f, 1.17f, 0), V(.065f, .035f, .44f), .01f, Quaternion.Euler(0, 0, -12));
            steel.Rod(mail + V(.338f, 1.23f, -.11f), mail + V(.338f, 1.23f, .11f), .012f, .012f, 8);
            paper.SoftBox(mail + V(.309f, .85f, 0), V(.012f, .26f, .35f), .005f);
            blue.SoftBox(mail + V(.317f, .85f, 0), V(.006f, .018f, .28f), .002f);
            for (int i = 0; i < 4; i++) blue.SoftBox(mail + V(.317f, .78f + i * .025f, .018f), V(.006f, .007f, .24f - i * .022f), .001f);
            snow.Ellipsoid(mail + Vector3.up * 1.455f, V(.19f, .035f, .24f), 6, 18);
            Sign("POST", mail + V(.311f, 1.03f, 0), Vector3.right, .012f, new Color(.85f, .88f, .92f));
            foreach (var at in new[] { V(-40, 0, -1.4f), V(1.4f, 0, -40), V(1.4f, 0, 44) })
            {
                iron.Lathe(at, new[] { P(.3f, 0), P(.43f, 0), P(.43f, .07f), P(.355f, .13f) }, 32);
                for (int band = 0; band < 6; band++)
                {
                    float y = band * .4f;
                    (band % 2 == 0 ? orange : white).Lathe(at,
                        new[] { P(.345f, y + .015f), P(.355f, y + .03f), P(.355f, y + .375f), P(.345f, y + .395f) }, 32);
                    steel.Ring(at + Vector3.up * y, Vector3.up, .352f, .012f, 32, 5);
                    foreach (float a in new[] { .2f, 2.294f, 4.389f })
                    {
                        Vector3 outwards = V(Mathf.Cos(a), 0, Mathf.Sin(a));
                        steel.SoftBox(at + outwards * .358f + Vector3.up * (y + .025f), V(.026f, .07f, .06f), .004f, Quaternion.LookRotation(outwards));
                    }
                }
                // Return down the inside: this is an open pipe, not a capped cylinder.
                steel.Lathe(at, new[] { P(.345f, 2.39f), P(.369f, 2.4f), P(.369f, 2.43f), P(.306f, 2.43f), P(.306f, 2.35f) }, 32);
                dark.Lathe(at, new[] { P(.306f, 2.4f), P(.306f, 1.95f) }, 32);
                dark.Lathe(at, new[] { P(.306f, 1.95f), P(0, 1.95f) }, 32);
                steel.Rod(at + V(.25f, 1.8f, 0), at + V(.51f, 1.8f, 0), .022f, .022f, 8);
                dark.Lathe(at + V(.51f, 1.8f, 0), new[] { P(0, 0), P(.09f, 0), P(.09f, .05f) }, 16);
                amber.Lathe(at + V(.51f, 1.85f, 0), new[] { P(.08f, 0), P(.08f, .1f), P(.06f, .15f), P(0, .16f) }, 20);
            }
            foreach (var light in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (light.name == "Steam stack lamp")
                {
                    Vector3 p = light.transform.position; p.y = 1.94f;
                    // Regeneration must not accumulate the offset on an already improved source.
                    p.x = Mathf.Abs(p.z + 1.4f) < .2f ? -39.49f : 1.91f;
                    light.transform.position = p; light.intensity = .12f; light.range = 2.5f;
                }
            foreach (var at in new[] { V(-22, 0, 1.5f), V(20, 0, -1.5f), V(-2.5f, 0, 22) })
            {
                iron.Lathe(at, new[] { P(0, .008f), P(.455f, .008f), P(.455f, .02f), P(0, .02f) }, 40);
                steel.Ring(at + Vector3.up * .023f, Vector3.up, .421f, .01f, 40, 5);
                for (int row = -5; row <= 5; row++)
                {
                    float z = row * .062f, half = Mathf.Sqrt(.38f * .38f - z * z);
                    iron.Rod(at + V(-half, .026f, z), at + V(half, .026f, z), .006f, .006f, 5);
                    iron.Rod(at + V(z, .027f, -half), at + V(z, .027f, half), .006f, .006f, 5);
                }
                foreach (int side in new[] { -1, 1 }) dark.SoftBox(at + V(side * .345f, .028f, 0), V(.04f, .005f, .085f), .002f);
            }
            Emit("Street_collection_mailbox", blue, Mat("MailboxPostalBlue", new Color(.12f, .25f, .45f), .39f, .3f));
            Emit("Street_utility_recesses", dark, Mat("UtilityRecess", new Color(.025f, .028f, .03f), .2f));
            Emit("Street_pipe_seams_and_hardware", steel, Mat("UtilityGalvanised", new Color(.43f, .44f, .4f), .42f, .5f));
            Emit("Street_mail_collection_plate", paper, Mat("CollectionPlate", new Color(.74f, .78f, .75f), .2f));
            Emit("Street_mailbox_snow", snow, Original("Snow"));
            Emit("Street_steam_pipe_white_enamel", white, Mat("SteamIvory", new Color(.76f, .73f, .62f), .27f, .15f));
            Emit("Street_steam_pipe_orange_enamel", orange, Mat("SteamOrange", new Color(.92f, .26f, .035f), .31f, .15f));
            Emit("Street_steam_warning_beacons", amber, Mat("UtilityAmberLens", new Color(.12f, .06f, .008f), .6f, 0, new Color(1.2f, .34f, .015f)), false);
            Emit("Street_cast_manhole_grids_and_pipe_feet", iron, Mat("UtilityCastIron", new Color(.13f, .135f, .12f), .32f, .5f));
            report.Add("Street utilities: arched collection mailbox with chute and legs, open steam pipes with rolled seams and warning beacons, cast-grid manhole covers.");
        }
    }
}
#endif
