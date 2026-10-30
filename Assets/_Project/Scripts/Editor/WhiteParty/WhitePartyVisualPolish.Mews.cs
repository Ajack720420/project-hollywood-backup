#if UNITY_EDITOR
using UnityEngine;
using L = ProjectHollywood.Gameplay.WhitePartyLayout;

namespace ProjectHollywood.Editor.WhiteParty
{
    public static partial class WhitePartyVisualPolish
    {
        static void MewsGarages()
        {
            Replace("Garage doors", "Carriage lamps", "Workbench");
            var grey = new PropMesh(); var green = new PropMesh(); var blue = new PropMesh();
            var steel = new PropMesh(); var dark = new PropMesh(); var stone = new PropMesh();
            var lamp = new PropMesh(); var glass = new PropMesh(); var snow = new PropMesh();
            float z = L.Mews.maxZ; int door = 0;
            foreach (var span in new[] { (min: 11.5f, max: 40f), (min: 52f, max: 66f) })
                for (float x = span.min + 1.2f; x + 3 < span.max; x += 4.4f)
                {
                    float centre = x + 1.5f;
                    var paint = door % 3 == 0 ? blue : door % 3 == 1 ? grey : green;
                    dark.SoftBox(V(centre, 1.33f, z - .067f), V(3.12f, 2.66f, .035f), .012f);
                    paint.SoftBox(V(centre, 1.32f, z - .104f), V(2.94f, 2.56f, .045f), .01f);
                    // Interlocking rolled slats have an exposed bead and a narrow recessed lower lip.
                    for (int slat = 0; slat < 21; slat++)
                    {
                        float y = .1f + slat * .12f;
                        paint.SoftBox(V(centre, y + .043f, z - .135f), V(2.92f, .079f, .032f), .009f);
                        steel.Rod(V(x + .06f, y + .086f, z - .151f), V(x + 2.94f, y + .086f, z - .151f), .008f, .008f, 6);
                    }
                    foreach (int side in new[] { -1, 1 })
                    {
                        steel.SoftBox(V(centre + side * 1.53f, 1.34f, z - .135f), V(.085f, 2.68f, .13f), .014f);
                        stone.SoftBox(V(centre + side * 1.66f, 1.47f, z - .08f), V(.19f, 2.94f, .17f), .014f);
                        for (int bolt = 0; bolt < 5; bolt++) steel.Rod(V(centre + side * 1.53f, .23f + bolt * .54f, z - .205f), V(centre + side * 1.53f, .23f + bolt * .54f, z - .22f), .016f, .016f, 6);
                    }
                    stone.SoftBox(V(centre, 2.96f, z - .09f), V(3.55f, .2f, .2f), .022f);
                    steel.SoftBox(V(centre, 2.74f, z - .15f), V(3.22f, .19f, .23f), .035f);
                    steel.SoftBox(V(centre, .065f, z - .155f), V(2.96f, .08f, .075f), .012f);
                    dark.SoftBox(V(centre, .77f, z - .17f), V(.38f, .19f, .026f), .014f);
                    steel.Tube(new[] { V(centre - .13f, .76f, z - .19f), V(centre - .13f, .76f, z - .24f), V(centre + .13f, .76f, z - .24f), V(centre + .13f, .76f, z - .19f) }, new[] { .014f, .014f, .014f, .014f }, 8);
                    steel.SoftBox(V(centre, .62f, z - .187f), V(.034f, .044f, .018f), .006f);
                    dark.SoftBox(V(centre, 1.69f, z - .171f), V(.92f, .37f, .014f), .007f);
                    Sign("NO PARKING", V(centre, 1.735f, z - .184f), Vector3.back, .013f, new Color(.89f, .86f, .72f));
                    Sign("24 HOUR ACCESS", V(centre, 1.62f, z - .184f), Vector3.back, .008f, new Color(.72f, .72f, .64f));
                    Sign((101 + door).ToString(), V(centre, 3.24f, z - .025f), Vector3.back, .022f, new Color(.85f, .83f, .7f));
                    snow.Ellipsoid(V(centre, 3.085f, z - .09f), V(1.58f, .042f, .12f), 5, 18);
                    door++;
                }
            foreach (float x in new[] { 18f, 30f, 56f })
            {
                Vector3 p = V(x, L.SidewalkTop, z - .4f);
                lamp.Lathe(p, new[] { P(.17f, 0), P(.17f, .055f), P(.13f, .1f), P(.1f, .21f), P(.075f, .25f), P(.055f, .65f), P(.043f, 2.79f), P(.09f, 2.85f), P(.09f, 2.9f), P(.14f, 2.96f) }, 20);
                lamp.Lathe(p, new[] { P(.22f, 2.98f), P(.15f, 2.88f), P(.12f, 2.87f) }, 6);
                glass.Lathe(p, new[] { P(.14f, 2.98f), P(.205f, 3.36f) }, 6);
                for (int i = 0; i < 6; i++)
                {
                    float a = i * Mathf.PI / 3;
                    Vector3 radial = V(Mathf.Cos(a), 0, Mathf.Sin(a));
                    lamp.Rod(p + radial * .15f + Vector3.up * 2.98f, p + radial * .215f + Vector3.up * 3.38f, .013f, .013f, 6);
                }
                lamp.Lathe(p, new[] { P(.25f, 3.38f), P(.25f, 3.41f), P(.1f, 3.54f), P(.055f, 3.56f), P(.055f, 3.62f), P(0, 3.68f) }, 6);
                snow.Ellipsoid(p + Vector3.up * 3.57f, V(.115f, .025f, .12f), 5, 12);
                foreach (int s in new[] { -1, 1 })
                    lamp.Tube(new[] { p + V(0, 2.73f, 0), p + V(s * .19f, 2.83f, 0), p + V(s * .23f, 2.96f, 0) }, new[] { .018f, .017f, .012f }, 7);
            }
            foreach (var light in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
            {
                if (light.name == "Mews light source")
                {
                    Vector3 p = light.transform.position; p.y = L.SidewalkTop + 3.18f; p.z = z - .75f;
                    light.transform.position = p; light.intensity = 2.4f; light.range = 10;
                }
            }
            Emit("Mews_blue_rolled_shutters", blue, Mat("MewsSlateBlue", new Color(.24f, .31f, .35f), .33f, .25f));
            Emit("Mews_grey_rolled_shutters", grey, Mat("MewsWarmGrey", new Color(.36f, .35f, .31f), .33f, .25f));
            Emit("Mews_green_rolled_shutters", green, Mat("MewsSageGreen", new Color(.24f, .3f, .24f), .33f, .25f));
            Emit("Mews_shutter_tracks_beads_and_handles", steel, Mat("MewsGalvanised", new Color(.42f, .43f, .4f), .44f, .5f));
            Emit("Mews_stone_door_surrounds", stone, Mat("MewsLintelStone", new Color(.42f, .4f, .34f), .18f, 0, null, Original("Limestone")));
            Emit("Mews_shutter_reveals_and_signs", dark, Mat("MewsDarkSigns", new Color(.035f, .045f, .043f), .24f));
            Emit("Mews_cast_carriage_lanterns", lamp, Mat("MewsBlackenedBronze", new Color(.13f, .12f, .085f), .4f, .5f));
            Emit("Mews_warm_lantern_glass", glass, Mat("MewsAmberGlass", new Color(.045f, .035f, .02f), .5f, 0, new Color(.55f, .32f, .12f)), false);
            Emit("Mews_snow_on_lintels", snow, Original("Snow"));
            GarageWorkbench();
            report.Add($"Mews: {door} rolled garage shutters with tracks, pull handles, locks and numbered stone surrounds; three cast carriage lanterns and a fitted workshop.");
        }

        static void GarageWorkbench()
        {
            var cabinet = new PropMesh(); var dark = new PropMesh(); var steel = new PropMesh();
            var timber = new PropMesh(); var tools = new PropMesh(); var lightLens = new PropMesh();
            // The original solid workbench collision remains. The collectible bat's centre space is clear.
            Vector3 at = V(40.73f, .13f, 62.5f);
            cabinet.SoftBox(at + Vector3.up * .43f, V(.69f, .8f, 2.94f), .03f);
            dark.SoftBox(at + Vector3.up * .07f, V(.6f, .14f, 2.83f), .015f);
            timber.SoftBox(at + Vector3.up * .85f, V(.77f, .12f, 3.04f), .025f);
            for (int bank = 0; bank < 2; bank++) for (int row = 0; row < 4; row++)
            {
                float z = -.73f + bank * 1.46f, y = .26f + row * .156f;
                dark.SoftBox(at + V(.352f, y, z), V(.02f, .144f, 1.4f), .008f);
                cabinet.SoftBox(at + V(.369f, y, z), V(.025f, .126f, 1.36f), .008f);
                steel.Rod(at + V(.397f, y + .015f, z - .3f), at + V(.397f, y + .015f, z + .3f), .012f, .012f, 8);
            }
            Vector3 peg = V(40.315f, 1.77f, 62.5f);
            dark.SoftBox(peg, V(.04f, 1.17f, 2.83f), .01f);
            cabinet.SoftBox(peg + Vector3.right * .025f, V(.016f, 1.08f, 2.74f), .006f);
            for (int row = 0; row < 6; row++) for (int col = 0; col < 16; col++)
                dark.Rod(peg + V(.036f, -.44f + row * .17f, -1.27f + col * .17f), peg + V(.04f, -.44f + row * .17f, -1.27f + col * .17f), .012f, .012f, 6);
            // Ring-ended spanners and a hammer hang from small hooks on the tool board.
            for (int i = 0; i < 5; i++)
            {
                Vector3 p = peg + V(.09f, .22f - i * .025f, -1.03f + i * .32f);
                steel.Rod(p + V(-.05f, 0, 0), p, .009f, .009f, 6);
                tools.Ring(p, Vector3.right, .04f + i * .003f, .011f, 14, 5);
                tools.SoftBox(p + V(0, -.16f - i * .013f, 0), V(.016f, .24f + i * .026f, .027f), .005f);
                tools.Ring(p + V(0, -.31f - i * .026f, 0), Vector3.right, .035f + i * .003f, .012f, 14, 5);
            }
            timber.Rod(peg + V(.1f, -.3f, .75f), peg + V(.1f, .19f, .75f), .024f, .021f, 10);
            tools.SoftBox(peg + V(.1f, .21f, .75f), V(.065f, .085f, .22f), .015f);
            // Bench vice, leaving the pickup near z=62.4 unobstructed.
            Vector3 vice = at + V(.19f, .95f, 1.12f);
            dark.SoftBox(vice, V(.28f, .1f, .3f), .025f);
            foreach (int side in new[] { -1, 1 })
            {
                dark.SoftBox(vice + V(0, .11f, side * .12f), V(.29f, .19f, .085f), .018f);
                tools.SoftBox(vice + V(0, .2f, side * .09f), V(.29f, .035f, .04f), .005f);
            }
            tools.Rod(vice + V(.21f, .06f, 0), vice + V(-.2f, .06f, 0), .025f, .025f, 10);
            tools.Rod(vice + V(.22f, -.06f, 0), vice + V(.22f, .19f, 0), .01f, .01f, 8);
            Vector3 fixture = V(41.1f, 2.7f, 62.5f);
            foreach (float z in new[] { 61.4f, 63.6f })
                steel.Tube(new[] { V(40.32f, 2.45f, z), V(40.55f, 2.7f, z), V(41.1f, 2.7f, z) }, new[] { .022f, .022f, .022f }, 8);
            steel.SoftBox(fixture, V(.4f, .1f, 2.8f), .025f);
            foreach (int side in new[] { -1, 1 })
                lightLens.SoftBox(fixture + V(side * .12f, -.065f, 0), V(.065f, .055f, 2.55f), .02f);
            foreach (var light in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (light.name == "Garage strip light")
                {
                    light.transform.position = fixture + Vector3.down * .18f;
                    light.type = LightType.Point; light.intensity = 2.5f; light.range = 8;
                }
            Emit("Garage_workshop_drawer_cabinet_and_board", cabinet, Mat("WorkshopEnamel", new Color(.2f, .28f, .31f), .35f, .3f));
            Emit("Garage_workshop_reveals_and_vice", dark, Mat("WorkshopIron", new Color(.07f, .08f, .075f), .32f, .5f));
            Emit("Garage_workshop_brushed_handles_and_fixture", steel, Mat("WorkshopBrushedSteel", new Color(.48f, .49f, .46f), .45f, .65f));
            Emit("Garage_workshop_beech_top", timber, Mat("WorkshopBeech", new Color(.51f, .36f, .2f), .25f, 0, null, Original("Teak")));
            Emit("Garage_workshop_spanners_hammer_and_vice_jaws", tools, Mat("WorkshopToolSteel", new Color(.55f, .57f, .54f), .6f, .75f));
            Emit("Garage_workshop_twin_strip_diffusers", lightLens, Mat("WorkshopDiffuser", new Color(.87f, .92f, .93f), .5f, 0, new Color(1.1f, 1.2f, 1.2f)), false);
        }
    }
}
#endif
