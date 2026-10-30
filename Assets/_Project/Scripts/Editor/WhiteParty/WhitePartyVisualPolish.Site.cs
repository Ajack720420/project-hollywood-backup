#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ProjectHollywood.Editor.WhiteParty
{
    public static partial class WhitePartyVisualPolish
    {
        static void ConstructionProps()
        {
            Replace("Shipping container", "Container snow", "Porta-john", "Porta-john snow", "Cinder blocks", "Light tower");
            var blue = new PropMesh(); var rust = new PropMesh(); var green = new PropMesh(); var steel = new PropMesh(); var dark = new PropMesh(); var snow = new PropMesh();
            var plastic = new PropMesh(); var roof = new PropMesh(); var concrete = new PropMesh(); var wood = new PropMesh(); var yellow = new PropMesh(); var lights = new PropMesh();
            var containers = new[] { (at: V(-30, .14f, -66.5f), yaw: 0f, mesh: blue), (at: V(-21, .14f, -66.5f), yaw: 0f, mesh: rust),
                (at: V(-17, .14f, -59), yaw: 90f, mesh: green), (at: V(-21, 2.73f, -66.5f), yaw: 0f, mesh: blue) };
            foreach (var item in containers)
            {
                Vector3 at = item.at; Quaternion q = Quaternion.Euler(0, item.yaw, 0);
                Vector3 W(float x, float y, float z) => at + q * V(x, y, z);
                item.mesh.SoftBox(W(0, 1.295f, 0), V(6.06f, 2.59f, 2.44f), .025f, q);
                foreach (int side in new[] { -1, 1 })
                {
                    for (int rib = 0; rib < 24; rib++) item.mesh.SoftBox(W(-2.83f + rib * .246f, 1.295f, side * 1.233f), V(.067f, 2.29f, .038f), .006f, q);
                    item.mesh.SoftBox(W(0, .1f, side * 1.22f), V(6.03f, .13f, .09f), .006f, q);
                    item.mesh.SoftBox(W(0, 2.48f, side * 1.22f), V(6.03f, .13f, .09f), .006f, q);
                    foreach (int end in new[] { -1, 1 })
                    {
                        item.mesh.SoftBox(W(end * 2.97f, 1.295f, side * 1.19f), V(.13f, 2.59f, .14f), .009f, q);
                        foreach (float y in new[] { .08f, 2.51f })
                        {
                            steel.SoftBox(W(end * 2.98f, y, side * 1.18f), V(.14f, .13f, .15f), .014f, q);
                            dark.SoftBox(W(end * 2.98f, y, side * 1.26f), V(.065f, .042f, .006f), .004f, q);
                        }
                    }
                    Sign("360  /  STORAGE", W(1.78f, 1.91f, side * 1.26f), q * Vector3.forward * side, .026f, new Color(.83f, .83f, .72f));
                }
                // Four locking rods, separate door leaves, hinges and lever handles at the accessible end.
                foreach (int leaf in new[] { -1, 1 })
                {
                    dark.SoftBox(W(3.044f, 1.295f, leaf * .584f), V(.023f, 2.36f, 1.13f), .007f, q);
                    item.mesh.SoftBox(W(3.06f, 1.295f, leaf * .584f), V(.025f, 2.29f, 1.075f), .007f, q);
                    foreach (float z in new[] { leaf * .28f, leaf * .88f })
                    {
                        steel.Rod(W(3.106f, .18f, z), W(3.106f, 2.4f, z), .021f, .021f, 8);
                        foreach (float y in new[] { .3f, 1.95f, 2.32f }) steel.SoftBox(W(3.115f, y, z), V(.045f, .06f, .07f), .006f, q);
                        steel.Rod(W(3.155f, 1.08f, z), W(3.155f, 1.08f, z + leaf * .17f), .018f, .018f, 7);
                    }
                    foreach (float y in new[] { .4f, 1.28f, 2.18f }) steel.Rod(W(3.097f, y - .07f, leaf * 1.11f), W(3.097f, y + .07f, leaf * 1.11f), .028f, .028f, 8);
                    yellow.SoftBox(W(3.081f, .59f, leaf * .57f), V(.005f, .23f, .18f), .001f, q);
                }
                for (int j = 0; j < 21; j++) item.mesh.SoftBox(W(-2.8f + j * .28f, 2.6f, 0), V(.065f, .035f, 2.26f), .005f, q);
                snow.SoftBox(W(0, 2.65f, 0), V(5.94f, .085f, 2.31f), .035f, q);
            }
            foreach (float x in new[] { -18.2f, -16.8f })
            {
                Vector3 at = V(x, .14f, -50);
                plastic.SoftBox(at + Vector3.up * 1.12f, V(1.18f, 2.24f, 1.18f), .09f);
                dark.SoftBox(at + Vector3.up * .055f, V(1.2f, .11f, 1.2f), .03f);
                roof.Ellipsoid(at + Vector3.up * 2.27f, V(.59f, .13f, .59f), 6, 16);
                dark.SoftBox(at + V(0, 1.13f, .594f), V(1.04f, 1.99f, .025f), .048f);
                plastic.SoftBox(at + V(0, 1.13f, .613f), V(.99f, 1.93f, .03f), .045f);
                for (int j = 0; j < 4; j++) dark.SoftBox(at + V(0, 1.94f + j * .045f, .636f), V(.57f, .014f, .008f), .003f);
                foreach (int side in new[] { -1, 1 }) for (int rib = 0; rib < 4; rib++)
                    plastic.SoftBox(at + V(side * .594f, .9f + rib * .29f, 0), V(.032f, .045f, .93f), .008f);
                foreach (float y in new[] { .35f, 1.15f, 1.95f }) steel.Rod(at + V(-.47f, y - .045f, .654f), at + V(-.47f, y + .045f, .654f), .017f, .017f, 7);
                steel.Tube(new[] { at + V(.37f, 1.09f, .638f), at + V(.37f, 1.09f, .695f), at + V(.37f, 1.26f, .695f), at + V(.37f, 1.26f, .638f) }, new[] { .013f, .016f, .016f, .013f }, 8);
                roof.SoftBox(at + V(.32f, 1.39f, .64f), V(.105f, .043f, .013f), .006f);
                Sign("WC", at + V(0, 1.67f, .639f), Vector3.forward, .045f, new Color(.88f, .88f, .78f));
                snow.Ellipsoid(at + Vector3.up * 2.365f, V(.49f, .045f, .49f), 5, 14);
            }
            foreach (var at in new[] { V(-36, .14f, -66), V(-26, .14f, -51) })
            {
                foreach (float x in new[] { .09f, .6f, 1.11f }) wood.SoftBox(at + V(x, .065f, .5f), V(.085f, .13f, 1), .005f);
                for (int j = 0; j < 7; j++) wood.SoftBox(at + V(.09f + j * .17f, .142f, .5f), V(.145f, .025f, .98f), .004f);
                for (int course = 0; course < 4; course++)
                    for (int row = 0; row < 2; row++) for (int col = 0; col < 2; col++)
                    {
                        Vector3 p = at + V(.325f + col * .55f, .16f + course * .195f, .27f + row * .44f);
                        Quaternion q = Quaternion.Euler(0, (course + row) % 2 * 180, 0);
                        foreach (int side in new[] { -1, 1 })
                        {
                            concrete.SoftBox(p + q * V(0, .095f, side * .18f), V(.52f, .19f, .045f), .006f, q);
                            concrete.SoftBox(p + q * V(side * .2375f, .095f, 0), V(.045f, .19f, .315f), .006f, q);
                        }
                        concrete.SoftBox(p + V(0, .095f, 0), V(.04f, .19f, .315f), .006f);
                    }
            }
            foreach (var at in new[] { V(-56, .14f, -50), V(-16, .14f, -68) })
            {
                yellow.SoftBox(at + Vector3.up * .65f, V(.92f, 1.05f, .86f), .06f);
                foreach (int side in new[] { -1, 1 })
                {
                    Quaternion axle = Quaternion.FromToRotation(Vector3.up, Vector3.right);
                    dark.Lathe(at + V(side * .5f, .26f, .16f), new[] { P(.14f, -.06f), P(.23f, -.04f), P(.24f, .045f), P(.16f, .06f) }, 20, axle);
                    steel.Rod(at + V(side * .5f, .26f, .16f), at + V(side * .565f, .26f, .16f), .075f, .075f, 12);
                    steel.Rod(at + V(side * .43f, .3f, -.34f), at + V(side * .55f, .07f, -.48f), .024f, .024f, 8);
                }
                for (int j = 0; j < 6; j++) dark.SoftBox(at + V(-.27f + j * .1f, .7f, -.436f), V(.035f, .31f, .006f), .003f);
                foreach (var segment in new[] { (y: 1.15f, h: 2.7f, r: .075f), (y: 3.7f, h: 1.8f, r: .059f), (y: 5.35f, h: 1.45f, r: .043f) })
                    steel.Rod(at + Vector3.up * segment.y, at + Vector3.up * (segment.y + segment.h), segment.r, segment.r, 12);
                foreach (float y in new[] { 1.2f, 3.8f, 5.45f }) dark.Ring(at + Vector3.up * y, Vector3.up, y < 2 ? .085f : .064f, .012f, 14, 5);
                Vector3 direction = V(-36, 0, -60) - at; direction.y = 0;
                Quaternion q = Quaternion.LookRotation(direction.normalized + Vector3.down * .7f);
                steel.Rod(at + Vector3.up * 6.8f - q * Vector3.right * .65f, at + Vector3.up * 6.8f + q * Vector3.right * .65f, .025f, .025f, 8);
                foreach (int side in new[] { -1, 1 })
                {
                    Vector3 p = at + Vector3.up * 6.8f + q * Vector3.right * side * .35f;
                    dark.SoftBox(p, V(.56f, .37f, .2f), .035f, q);
                    steel.SoftBox(p + q * Vector3.forward * .104f, V(.5f, .31f, .02f), .014f, q);
                    for (int row = 0; row < 3; row++) for (int col = 0; col < 4; col++)
                        lights.SoftBox(p + q * V(-.168f + col * .112f, -.085f + row * .085f, .12f), V(.082f, .062f, .008f), .006f, q);
                }
            }
            // Reuse the old office exterior practical as a physically mounted forecourt work light.
            // Its previous six-metre radius left the north-facing doors and masonry entirely in shadow.
            Vector3 wallLamp = V(-20, 3.4f, -47.2f);
            Vector3 look = V(-22.6f, 1, -50.8f); Quaternion wallQ = Quaternion.LookRotation(look - wallLamp);
            steel.Rod(V(-20, 2.05f, -47.2f), wallLamp, .025f, .025f, 8);
            dark.SoftBox(wallLamp, V(.52f, .32f, .16f), .025f, wallQ);
            lights.SoftBox(wallLamp + wallQ * Vector3.forward * .085f, V(.43f, .23f, .012f), .008f, wallQ);
            foreach (var light in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
            {
                if (light.name == "Trailer light source")
                {
                    light.type = LightType.Spot; light.transform.position = wallLamp; light.transform.rotation = wallQ;
                    light.spotAngle = 110; light.innerSpotAngle = 78; light.intensity = 22; light.range = 16; light.color = new Color(.85f, .91f, 1);
                }
                else if (light.name == "Site floodlight") { light.intensity = 12; light.spotAngle = 84; light.innerSpotAngle = 64; }
            }
            Emit("Site_corrugated_blue_containers", blue, Mat("ContainerBluePaint", new Color(.12f, .24f, .38f), .35f, .25f));
            Emit("Site_corrugated_oxide_containers", rust, Mat("ContainerOxidePaint", new Color(.45f, .19f, .09f), .28f, .2f));
            Emit("Site_corrugated_green_containers", green, Mat("ContainerGreenPaint", new Color(.12f, .3f, .22f), .32f, .25f));
            Emit("Site_door_hardware_and_telescopic_masts", steel, Mat("SiteGalvanised", new Color(.4f, .45f, .46f), .45f, .6f));
            Emit("Site_rubber_recesses_and_wheels", dark, Mat("SiteRubber", new Color(.035f, .045f, .043f), .2f));
            Emit("Site_portable_toilet_mouldings", plastic, Mat("SiteMouldedBlue", new Color(.12f, .32f, .44f), .43f));
            Emit("Site_portable_toilet_roofs", roof, Mat("SiteRoofIvory", new Color(.75f, .77f, .71f), .34f));
            Emit("Site_hollow_masonry_blocks", concrete, Mat("CinderConcrete", new Color(.53f, .52f, .47f), .16f, 0, null, Original("Concrete")));
            Emit("Site_open_timber_pallets", wood, Mat("PalletPine", new Color(.49f, .36f, .2f), .2f, 0, null, Original("Teak")));
            Emit("Site_light_cart_bodywork_and_warning_plates", yellow, Mat("EquipmentOchre", new Color(.75f, .52f, .08f), .37f, .25f));
            Emit("Site_segmented_floodlight_lenses", lights, Mat("WorkLightLens", new Color(.93f, .9f, .72f), .45f, 0, new Color(1.5f, 1.4f, .95f)), false);
            Emit("Site_rounded_roof_snow", snow, Original("Snow"));
            report.Add("Construction site: corrugated containers with locking doors and corner castings, moulded portable toilets, hollow masonry on open pallets and wheeled telescopic light carts.");
        }
    }
}
#endif
