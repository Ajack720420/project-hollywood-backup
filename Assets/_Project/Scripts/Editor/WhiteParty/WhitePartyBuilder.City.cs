#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using ProjectHollywood.Editor.Expansion;
using ProjectHollywood.Gameplay;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using L = ProjectHollywood.Gameplay.WhitePartyLayout;

namespace ProjectHollywood.Editor.WhiteParty
{
    // The city all round the block (walk-ups, pre-war apartment houses, water towers, lit windows), the police line with
    // its four locked gates where the streets leave the map, the street furniture and the snow dressing, the gameplay
    // layer, and the snowy night.
    public static partial class WhitePartyBuilder
    {
        // Footprints (x0, z0, x1, z1), heights and facades of the buildings that wall the play area in or line the
        // streets beyond the gates.
        static readonly (float x0, float z0, float x1, float z1, float h, int facade)[] CityBlocks =
        {
            // West side, north and south of 360th St (behind the side alleys).
            (-86f, 9.5f, -66f, 30f, 18f, 0), (-86f, 30f, -66f, 55f, 24f, 1), (-86f, 55f, -66f, 88f, 15f, 2),
            (-86f, -30f, -66f, -9.5f, 20f, 2), (-86f, -55f, -66f, -30f, 14f, 0), (-86f, -88f, -66f, -55f, 26f, 1),
            // North, behind the cage and the vacant lot; north of the mews garages.
            (-66f, 72f, -38f, 88f, 22f, 0), (-38f, 72f, -11.5f, 88f, 17f, 1), (11.5f, 76f, 40f, 90f, 25f, 2), (40f, 76f, 66f, 90f, 19f, 0), (66f, 52f, 86f, 90f, 21f, 1),
            // The Albemarle (east of the townhouse) and the corner building.
            (52f, 9.5f, 72f, 52f, 28f, 1), (72f, 9.5f, 90f, 30f, 22f, 0), (72f, 30f, 90f, 52f, 16f, 2),
            // East and south of the park, south of the site.
            (74f, -30f, 92f, -9.5f, 19f, 2), (74f, -60f, 92f, -30f, 30f, 1), (74f, -90f, 92f, -60f, 17f, 0),
            (11.5f, -92f, 40f, -74f, 24f, 0), (40f, -92f, 74f, -74f, 18f, 1), (-66f, -90f, -38f, -72f, 16f, 2), (-38f, -90f, -11.5f, -72f, 21f, 0),
            // Along 360th St beyond the gates, and the Blvd beyond its gates.
            (-112f, 9.5f, -86f, 30f, 20f, 1), (-112f, -30f, -86f, -9.5f, 16f, 0), (90f, 9.5f, 112f, 30f, 18f, 2), (92f, -30f, 112f, -9.5f, 23f, 1),
            (-30f, 88f, -11.5f, 112f, 21f, 2), (11.5f, 90f, 30f, 112f, 18f, 1), (-30f, -112f, -11.5f, -90f, 19f, 1), (11.5f, -112f, 30f, -92f, 24f, 2),
        };

        static void City()
        {
            var facades = new[] { facadeBrick, facadeStone, facadeDark };
            var bodies = facades.Select(_ => new Mb(12f)).ToArray();
            var roofs = new Mb(3f); var parapets = new Mb(1f); var snowy = new Mb(3f);
            var col = Group(cityRoot, "Collision");
            int towers = 0, block = 0;
            foreach (var (x0, z0, x1, z1, h, f) in CityBlocks)
            {
                // The faces the play area sees are real facades (Architecture); the body box is set in behind them, and keeps
                // the old painted texture only on the backs nobody gets near.
                var sides = DetailedSides(x0, z0, x1, z1, h);
                const float inset = .3f;
                bodies[f].Span(new Vector3(x0 + (sides[3] ? inset : 0), 0, z0 + (sides[0] ? inset : 0)), new Vector3(x1 - (sides[1] ? inset : 0), h, z1 - (sides[2] ? inset : 0)));
                CityFacades(cityRoot, block++, x0, z0, x1, z1, h, f, sides);
                roofs.Span(new Vector3(x0 + .3f, h, z0 + .3f), new Vector3(x1 - .3f, h + .05f, z1 - .3f));
                snowy.Span(new Vector3(x0 + .4f, h + .05f, z0 + .4f), new Vector3(x1 - .4f, h + .14f, z1 - .4f));
                parapets.Span(new Vector3(x0, h, z0), new Vector3(x1, h + .9f, z0 + .3f)); parapets.Span(new Vector3(x0, h, z1 - .3f), new Vector3(x1, h + .9f, z1));
                parapets.Span(new Vector3(x0, h, z0), new Vector3(x0 + .3f, h + .9f, z1)); parapets.Span(new Vector3(x1 - .3f, h, z0), new Vector3(x1, h + .9f, z1));
                Solid(col, "City building", new Vector3((x0 + x1) * .5f, h * .5f, (z0 + z1) * .5f), new Vector3(x1 - x0, h, z1 - z0));
                if ((towers++ % 3) == 0) WaterTower(new Vector3((x0 + x1) * .5f + 2f, h, (z0 + z1) * .5f - 1f));
                // The roofline: a stair bulkhead and a chimney stack break each block's silhouette.
                var bulk = new Vector3(x0 + 2.4f + (block % 2) * 1.5f, h, z0 + (z1 - z0) * (block % 3 == 0 ? .3f : .66f));
                parapets.Span(bulk + new Vector3(-1.6f, 0, -1.4f), bulk + new Vector3(1.6f, 2.7f, 1.4f));
                snowy.Span(bulk + new Vector3(-1.5f, 2.7f, -1.3f), bulk + new Vector3(1.5f, 2.8f, 1.3f));
                var stack = new Vector3(x1 - 1.4f, h, z1 - 1.6f - (block % 4));
                parapets.Span(stack + new Vector3(-.5f, 0, -.7f), stack + new Vector3(.5f, 3.4f, .7f));
            }
            for (int i = 0; i < facades.Length; i++) Merged(cityRoot, "City facades " + i, facades[i], bodies[i]);
            Merged(cityRoot, "City roofs", rooftop, roofs);
            Merged(cityRoot, "City parapets", brick, parapets);
            Merged(snowRoot, "City roof snow", snow, snowy, false);
            log.Add($"Modelled facades (city and walk-ups): {archWindows} windows, {archTris:N0} triangles");
            // The corner building north-east of the crossing (a liquor store with its gate pulled down).
            var corner = new L.Patch(L.BlvdFront, L.StreetFront, 22f, 30f);
            var holes = new Faces();
            var root = Walkup("Corner building", corner, holes, facadeDark, cityRoot);
            var shutter = new Mb(.3f);
            shutter.Span(new Vector3(corner.minX + 1f, .1f, corner.minZ - .05f), new Vector3(corner.maxX - 1f, 3.3f, corner.minZ));
            shutter.Span(new Vector3(corner.minX - .05f, .1f, corner.minZ + 1f), new Vector3(corner.minX, 3.3f, corner.maxZ - 6f));
            Merged(root, "Roll-down gates", graffiti, shutter);
            SignBand(root, "CIROQUE  WINES & LIQUORS", new Vector3(corner.Centre.x, 3.65f, corner.minZ - .12f), Vector3.back, corner.Size.x - .6f, Mat("SignNavy", new Color(.05f, .07f, .2f), .3f), new Color(.9f, .85f, .5f), .042f);
            SignText(root, "CLOSED FOR THE PARTY", new Vector3(corner.Centre.x, 2.4f, corner.minZ - .08f), 0, .03f, Color.white);
            FireEscape(root, new Vector3(corner.minX, 0, corner.Centre.z), Vector3.left, 3.2f, ShopCeiling + 1.2f, ShopTop - 1f);
            // Generic shop signs on the buildings beyond the gates.
            foreach (var (text, at, yaw) in new[]
            {
                ("CHECK CASHING", new Vector3(-80f, 3.5f, 9.4f), 180f), ("CHINESE TAKE OUT", new Vector3(-80f, 3.5f, -9.4f), 0f), ("NAIL SALON", new Vector3(80f, 3.5f, 9.4f), 180f),
                ("LAUNDRY • TAILOR", new Vector3(98f, 3.5f, -9.4f), 0f), ("DELI • 24 HRS", new Vector3(11.4f, 3.5f, 95f), 90f), ("PHARMACY", new Vector3(-11.4f, 3.5f, -95f), 270f),
            })
            {
                var g = Group(cityRoot, "Shop sign");
                SignBand(g, text, at, Quaternion.Euler(0, yaw, 0) * Vector3.back, 7f, Mat("SignBand" + (text.Length % 3), new Color(.08f + text.Length % 3 * .1f, .06f, .12f), .3f), new Color(1f, .9f, .55f), .05f);
            }
            log.Add($"City: {CityBlocks.Length} buildings");
        }

        /// <summary>A band round a footprint from y0 to y1, standing <paramref name="proud"/> out from the walls.</summary>
        static void Ring(Mb mb, float x0, float z0, float x1, float z1, float y0, float y1, float proud)
        {
            mb.Span(new Vector3(x0 - proud, y0, z0 - proud), new Vector3(x1 + proud, y1, z0));
            mb.Span(new Vector3(x0 - proud, y0, z1), new Vector3(x1 + proud, y1, z1 + proud));
            mb.Span(new Vector3(x0 - proud, y0, z0), new Vector3(x0, y1, z1));
            mb.Span(new Vector3(x1, y0, z0), new Vector3(x1 + proud, y1, z1));
        }

        static void WaterTower(Vector3 roofCentre)
        {
            var legs = new Mb(1f); var tank = new Mb(1f); var cap = new Mb(1f);
            foreach (var o in new[] { new Vector3(-1.2f, 0, -1.2f), new Vector3(1.2f, 0, -1.2f), new Vector3(-1.2f, 0, 1.2f), new Vector3(1.2f, 0, 1.2f) }) legs.Cylinder(roofCentre + o, .1f, 3f, 6);
            tank.Cylinder(roofCentre + Vector3.up * 3f, 1.7f, 3.6f, 16);
            cap.Blob(roofCentre + Vector3.up * 6.6f, new Vector3(1.85f, .9f, 1.85f), 4, 16);
            Merged(cityRoot, "Water tower legs", iron, legs);
            Merged(cityRoot, "Water tower", Mat("TowerCedar", new Color(.33f, .23f, .16f), .2f), tank);
            Merged(snowRoot, "Water tower snow", snow, cap, false);
        }

        // ---------------------------------------------------------------- the police line

        static void Perimeter()
        {
            var fence = Group(perimeter, "Police line — continuous collision");
            float F = L.Fence;
            var sides = new[] { (new Vector3(-F, 0, -F), new Vector3(F, 0, -F)), (new Vector3(F, 0, -F), new Vector3(F, 0, F)), (new Vector3(F, 0, F), new Vector3(-F, 0, F)), (new Vector3(-F, 0, F), new Vector3(-F, 0, -F)) };
            for (int s = 0; s < 4; s++)
            {
                var (a, b) = sides[s]; var edge = Group(fence, "Line side " + s);
                var dir = (b - a).normalized; var inward = Vector3.Cross(dir, Vector3.up);
                var wall = Group(edge, "Solid continuous boundary"); wall.position = (a + b) * .5f + Vector3.up * 3.05f; wall.rotation = Quaternion.LookRotation(inward);
                wall.gameObject.AddComponent<BoxCollider>().size = new Vector3((b - a).magnitude + .4f, 6.8f, .3f);
            }
            var yellow = Mat("WarningYellow", new Color(.8f, .55f, .09f), .15f);
            var blue = Mat("PoliceBlue", new Color(.1f, .2f, .55f), .3f);
            foreach (var gate in L.Gates)
            {
                var g = Group(fence, "Raid gate " + gate);
                var inward = -gate; inward.y = 0; inward.Normalize();
                var along = Vector3.Cross(Vector3.up, inward);
                foreach (int s in new[] { -1, 1 }) Beam(g, "Locked gate frame", gate + along * (s * 4.5f), gate + along * (s * 4.5f) + Vector3.up * 5.2f, .22f, steel);
                Beam(g, "Gate cross beam", gate - along * 4.5f + Vector3.up * 5.2f, gate + along * 4.5f + Vector3.up * 5.2f, .2f, steel);
                var rot = Quaternion.LookRotation(inward);
                foreach (int s in new[] { -1, 1 })
                    kit.Spawn("DHB_Gate_Chain_Drive_W180_H183", g, gate + along * (s * 2.2f) + inward * .05f, rot, new Vector3(2.4f, 1.15f, 1f), null, "Locked gate leaf", false);
                var plate = Block(g, "Locked access warning plate", gate + Vector3.up * 2.1f + inward * .2f, new Vector3(2f, .65f, .06f), yellow, false, 1f);
                plate.transform.rotation = rot;
                SignText(g, "ROAD CLOSED", gate + Vector3.up * 2.1f + inward * .24f, rot.eulerAngles.y + 180f, .03f, Color.black);
                // Chain link from the gate posts out to the building lines.
                float reach = Mathf.Abs(gate.x) > 1f ? L.StreetFront : L.BlvdFront;
                foreach (int s in new[] { -1, 1 })
                {
                    var from = gate + along * (s * 4.6f); var to = gate + along * (s * (reach + .4f));
                    var d = to - from; float len = d.magnitude; int bays = Mathf.Max(1, Mathf.RoundToInt(len / 3f));
                    for (int i = 0; i < bays; i++)
                        for (int tier = 0; tier < 2; tier++)
                            kit.Spawn("DHB_Fence_Chain_Bay_H183", g, from + d * ((i + .5f) / bays) + Vector3.up * (.1f + tier * 1.83f), rot, new Vector3(len / bays / 3f, 1f, 1f), null, "Chain link bay", false);
                }
                // Outside: blue police sawhorses, a cruiser with its light bar going, the street running on into the snow.
                var horses = new Mb(1f);
                for (float u = -reach + .6f; u < reach; u += 2.6f)
                {
                    var c = gate - inward * 2.2f + along * u;
                    horses.Box(c + Vector3.up * .95f, new Vector3(2.2f, .22f, .06f), Quaternion.LookRotation(inward));
                    foreach (int e in new[] { -1, 1 }) horses.Box(c + along * (e * .95f) + Vector3.up * .48f, new Vector3(.06f, .95f, .5f), Quaternion.LookRotation(inward));
                }
                Merged(g, "Police sawhorses", blue, horses);
                var cruiser = Car(g, "benz", gate - inward * 6f + along * 2.5f, Quaternion.LookRotation(along).eulerAngles.y, 4.8f);
                if (cruiser)
                {
                    var bar = new Mb(1f); var b = LocalBounds(cruiser);
                    bar.Box(cruiser.TransformPoint(new Vector3(-.35f, b.max.y + .08f, 0)), new Vector3(.6f, .14f, .25f), cruiser.rotation);
                    Merged(g, "Light bar red", Mat("LightbarRed", new Color(1f, .1f, .1f), .5f, 0, null, null, new Color(6f, .3f, .3f)), bar, false);
                    var bar2 = new Mb(1f); bar2.Box(cruiser.TransformPoint(new Vector3(.35f, b.max.y + .08f, 0)), new Vector3(.6f, .14f, .25f), cruiser.rotation);
                    Merged(g, "Light bar blue", Mat("LightbarBlue", new Color(.2f, .3f, 1f), .5f, 0, null, null, new Color(.4f, .8f, 6f)), bar2, false);
                    PointLight(g, "Cruiser lights", cruiser.position + Vector3.up * 2.2f, new Color(.6f, .3f, 1f), 2.4f, 12f);
                }
                Marker("Gate_" + gate, gate + inward * 3f + Vector3.up * .1f);
            }
        }

        static void Beam(Transform parent, string name, Vector3 a, Vector3 b, float thickness, Material mat, bool collide = false)
        {
            var go = ProjectSetup.CreateStaticBox(parent, name, (a + b) * .5f, new Vector3(thickness, (b - a).magnitude, thickness), mat);
            go.transform.rotation = Quaternion.FromToRotation(Vector3.up, (b - a).normalized); go.isStatic = true;
            if (!collide) Object.DestroyImmediate(go.GetComponent<Collider>());
        }

        // ---------------------------------------------------------------- street furniture and snow

        static void StreetDressing()
        {
            var root = dressing; var col = Group(root, "Collision");
            float sh = L.StreetHalf, bh = L.BlvdHalf;
            // Street lights along both streets (cobra heads over the road).
            var poles = new Mb(1f); var heads = new Mb(1f);
            void Lamp(Vector3 foot, Vector3 outOver)
            {
                poles.Cylinder(foot, .09f, 6.2f, 8);
                var arm = foot + Vector3.up * 6.1f; var tip = arm + outOver * 1.6f;
                poles.Box((arm + tip) * .5f, new Vector3(.08f, .08f, 1.6f), Quaternion.LookRotation(outOver));
                heads.Box(tip + Vector3.down * .08f, new Vector3(.35f, .14f, .7f), Quaternion.LookRotation(outOver));
                PointLight(night, "Light source", tip + Vector3.down * .25f, new Color(1f, .72f, .4f), 2.6f, 15f, false);
                Solid(col, "Lamp post", foot + Vector3.up * 3f, new Vector3(.2f, 6f, .2f));
            }
            foreach (int s in new[] { -1, 1 })
                for (float x = -66f; x <= 66f; x += 16.5f)
                {
                    if (Mathf.Abs(x) < 14f) continue;
                    float off = s > 0 ? 3f : -3f;
                    var foot = new Vector3(x + off, L.SidewalkTop, s * (sh + .45f));
                    if (s > 0 && Mathf.Abs(foot.x - 35f) < 4f) foot.x += 5.5f;   // not in front of the townhouse gate
                    if (Mathf.Abs(Mathf.Abs(foot.x) - 17.5f) < 6f && Mathf.Abs(foot.z) > 6f && Mathf.Abs(foot.z) < 8.6f) continue;   // stairwells
                    Lamp(foot, new Vector3(0, 0, -s));
                }
            foreach (int e in new[] { -1, 1 })
                for (float z = -66f; z <= 66f; z += 16.5f)
                {
                    if (Mathf.Abs(z) < 14f) continue;
                    Lamp(new Vector3(e * (bh + .45f), L.SidewalkTop, z + e * 3f), new Vector3(-e, 0, 0));
                }
            Merged(root, "Street light poles", Mat("LampGrey", new Color(.3f, .32f, .33f), .4f, .5f), poles);
            Merged(root, "Street light heads", Mat("LampHead", new Color(.9f, .7f, .4f), .6f, 0, null, null, new Color(3f, 2f, 1f)), heads, false);
            // Traffic signals and street-name blades at the four corners.
            var sig = new Mb(1f); var red = new Mb(1f); var grn = new Mb(1f);
            foreach (int ex in new[] { -1, 1 }) foreach (int ez in new[] { -1, 1 })
            {
                var foot = new Vector3(ex * (bh + .5f), L.SidewalkTop, ez * (sh + .5f));
                sig.Cylinder(foot, .1f, 4.6f, 8);
                Solid(col, "Signal pole", foot + Vector3.up * 2.3f, new Vector3(.22f, 4.6f, .22f));
                var headA = foot + new Vector3(0, 3.6f, -ez * .25f); var headB = foot + new Vector3(-ex * .25f, 3.6f, 0);
                sig.Span(headA + new Vector3(-.17f, -.5f, -.12f), headA + new Vector3(.17f, .5f, .12f));
                sig.Span(headB + new Vector3(-.12f, -.5f, -.17f), headB + new Vector3(.12f, .5f, .17f));
                red.Blob(headA + new Vector3(0, .3f, -ez * .13f), Vector3.one * .1f, 3, 6);    // 360th St traffic: red
                grn.Blob(headB + new Vector3(-ex * .13f, -.3f, 0), Vector3.one * .1f, 3, 6);   // the Blvd: green
                var bladeA = foot + Vector3.up * 3.1f + new Vector3(ex * .6f, 0, 0); var bladeB = foot + Vector3.up * 2.85f + new Vector3(0, 0, ez * .6f);
                var blades = new Mb(1f); blades.Box(bladeA, new Vector3(1.2f, .22f, .02f)); blades.Box(bladeB, new Vector3(.02f, .22f, 1.2f));
                Merged(root, "Street blades", Mat("StreetBladeGreen", new Color(.05f, .35f, .18f), .5f), blades);
                SignText(root, "W 360 ST", bladeA + new Vector3(0, 0, -.02f), 0, .02f, Color.white); SignText(root, "W 360 ST", bladeA + new Vector3(0, 0, .02f), 180, .02f, Color.white);
                SignText(root, "BAD BOY BLVD", bladeB + new Vector3(.02f, 0, 0), 270, .016f, Color.white); SignText(root, "BAD BOY BLVD", bladeB + new Vector3(-.02f, 0, 0), 90, .016f, Color.white);
            }
            Merged(root, "Traffic signals", Mat("SignalYellow", new Color(.75f, .6f, .1f), .4f), sig);
            Merged(root, "Signal red", Mat("SignalRed", new Color(1f, .1f, .08f), .5f, 0, null, null, new Color(4f, .2f, .15f)), red, false);
            Merged(root, "Signal green", Mat("SignalGreen", new Color(.1f, 1f, .5f), .5f, 0, null, null, new Color(.2f, 3.5f, 1.4f)), grn, false);
            // Parked cars under snow along the kerbs, with mounds of ploughed snow between them.
            var models = new[] { "benz", "greensuv", "jeep", "orangemusclecar", "vette", "greensuv" };
            int m = 0; var mounds = new Mb(2f);
            foreach (int s in new[] { -1, 1 })
                foreach (int e in new[] { -1, 1 })
                {
                    for (float a = 27f; a < 64f; a += 6.4f)
                    {
                        if (s > 0 && e > 0 && a < 48f) { rng.NextDouble(); continue; }   // the townhouse's arrival kerb (Arrival)
                        if (rng.NextDouble() < .22) { mounds.Blob(new Vector3(e * (a + 2f), 0, s * (sh - 1f)), new Vector3(2.4f, .7f, .8f), 4, 10); Solid(col, "Snow mound", new Vector3(e * (a + 2f), .35f, s * (sh - 1f)), new Vector3(3.6f, .7f, 1.2f)); continue; }
                        Car(root, models[m++ % models.Length], new Vector3(e * a, 0, s * (sh - 1.15f)), s > 0 ? 270 : 90, 4.6f);
                        mounds.Blob(new Vector3(e * (a + 3.2f), 0, s * (sh - .7f)), new Vector3(.9f, .55f, .6f), 4, 8);
                    }
                    for (float a = 27f; a < 64f; a += 6.6f)
                    {
                        if (rng.NextDouble() < .25) { mounds.Blob(new Vector3(e * (bh - 1f), 0, s * (a + 2f)), new Vector3(.8f, .7f, 2.4f), 4, 10); Solid(col, "Snow mound", new Vector3(e * (bh - 1f), .35f, s * (a + 2f)), new Vector3(1.2f, .7f, 3.6f)); continue; }
                        Car(root, models[m++ % models.Length], new Vector3(e * (bh - 1.15f), 0, s * a), e > 0 ? 0 : 180, 4.6f);
                        mounds.Blob(new Vector3(e * (bh - .7f), 0, s * (a + 3.2f)), new Vector3(.6f, .55f, .9f), 4, 8);
                    }
                }
            Merged(snowRoot, "Ploughed snow", snowDirty, mounds);
            Arrival(root, col);
            // Hydrants, newspaper boxes, trash cans, a mailbox, the bus shelter, the newsstand, the food cart.
            foreach (var at in new[] { new Vector3(-30f, L.SidewalkTop, 5.5f), new Vector3(40f, L.SidewalkTop, -5.5f), new Vector3(7.6f, L.SidewalkTop, 30f), new Vector3(-7.6f, L.SidewalkTop, -44f), new Vector3(-54f, L.SidewalkTop, -5.5f), new Vector3(58f, L.SidewalkTop, 5.5f) })
                Flintprop("fire-hydrant", root, at, Rand(0, 360), 1f, true);
            foreach (var at in new[] { new Vector3(-9.2f, L.SidewalkTop, 12.5f), new Vector3(9.2f, L.SidewalkTop, -13f), new Vector3(-40f, L.SidewalkTop, -8.9f) })
                Flintprop("newspaper-box", root, at, at.x < 0 ? 90 : 270, 1f, true);
            foreach (var at in new[] { new Vector3(-12f, L.SidewalkTop, 9f), new Vector3(9.5f, L.SidewalkTop, 22f), new Vector3(-9.6f, L.SidewalkTop, -22f), new Vector3(30f, L.SidewalkTop, -9f), new Vector3(-48f, L.SidewalkTop, 9f) })
                Flintprop("trash-can", root, at, Rand(0, 360), 1f, true);
            Flintprop("bus-stop-shelter", root, new Vector3(9.6f, L.SidewalkTop, -32f), 270, 1f, true);
            Flintprop("food-cart", root, new Vector3(9.3f, L.SidewalkTop, -17f), 270, 1f, true);
            var mail = new Mb(1f); mail.Span(new Vector3(-10.9f, L.SidewalkTop, 24f), new Vector3(-10.3f, 1.3f, 24.5f)); mail.Blob(new Vector3(-10.6f, 1.3f, 24.25f), new Vector3(.3f, .12f, .25f), 3, 8);
            Merged(root, "Mailbox", Mat("MailBlue", new Color(.08f, .18f, .5f), .45f, .3f), mail);
            Solid(col, "Mailbox", new Vector3(-10.6f, .7f, 24.25f), new Vector3(.6f, 1.3f, .5f));
            Newsstand(root, col, new Vector3(9.4f, L.SidewalkTop, 16f));
            TrashBags(root, new Vector3(-36f, L.SidewalkTop, 5.8f), 7); TrashBags(root, new Vector3(26f, L.SidewalkTop, -5.8f), 6); TrashBags(root, new Vector3(-7.8f, L.SidewalkTop, 34f), 5); TrashBags(root, new Vector3(60f, L.SidewalkTop, -5.8f), 5);
            // Con Ed steam stacks in the road, and wisps from the manholes.
            foreach (var at in new[] { new Vector3(-40f, 0, -1.4f), new Vector3(1.4f, 0, -40f), new Vector3(1.4f, 0, 44f) }) SteamStack(root, col, at);
            foreach (var at in new[] { new Vector3(-22f, 0, 1.5f), new Vector3(20f, 0, -1.5f), new Vector3(-2.5f, 0, 22f) })
            {
                var cover = new Mb(1f); cover.Cylinder(at, .45f, .02f, 16);
                Merged(root, "Manhole", iron, cover);
                Steam(root, at, new Vector3(.6f, .05f, .6f), 4f, 1f, .9f);
            }
            SidewalkShed(root, col);
            HolidayLights(root);
            // Drifts against the building lines and in the corners, sprinkled with salt-grey.
            var drifts = new Mb(2f);
            foreach (var (a, b) in new[] { (new Vector3(-60f, 0, 9.3f), new Vector3(-24f, 0, 9.3f)), (new Vector3(-55f, 0, -9.3f), new Vector3(-37f, 0, -9.3f)), (new Vector3(53f, 0, 9.3f), new Vector3(70f, 0, 9.3f)) })
                for (float t = 0; t < 1f; t += .08f) drifts.Blob(Vector3.Lerp(a, b, t) + new Vector3(Rand(-.5f, .5f), L.SidewalkTop, 0), new Vector3(Rand(.8f, 1.5f), Rand(.15f, .3f), .35f), 3, 8);
            Merged(snowRoot, "Sidewalk drifts", snow, drifts, false);
        }

        static void Newsstand(Transform root, Transform col, Vector3 at)
        {
            var body = new Mb(1f); body.Span(at + new Vector3(-1.1f, 0, -1.4f), at + new Vector3(1.1f, 2.6f, 1.4f));
            Merged(root, "Newsstand", Mat("NewsstandGreen", new Color(.08f, .25f, .15f), .4f, .3f), body);
            Solid(col, "Newsstand", at + Vector3.up * 1.3f, new Vector3(2.2f, 2.6f, 2.8f));
            var front = new Mb(1f); front.Span(at + new Vector3(-1.12f, .9f, -1.2f), at + new Vector3(-1.1f, 2f, 1.2f));
            Merged(root, "Newsstand magazines", Mat("Magazines", Color.white, .5f, 0, Tex("Realistic/realistic_billboard.png"), null, new Color(.25f, .25f, .25f), Tex("Realistic/realistic_billboard.png")), front, false);
            SignText(root, "NEWS • LOTTO • BABY OIL", at + new Vector3(-1.13f, 2.35f, 0), 90, .018f, new Color(1f, .9f, .5f));
            var snowTop = new Mb(1f); snowTop.Span(at + new Vector3(-1.1f, 2.6f, -1.4f), at + new Vector3(1.1f, 2.7f, 1.4f));
            Merged(snowRoot, "Newsstand snow", snow, snowTop, false);
            PointLight(root, "Newsstand light source", at + new Vector3(-1.5f, 2.3f, 0), new Color(1f, .9f, .7f), 1.3f, 5f);
        }

        static void SteamStack(Transform root, Transform col, Vector3 at)
        {
            var white_ = new Mb(1f); var orange_ = new Mb(1f);
            for (int i = 0; i < 6; i++) (i % 2 == 0 ? orange_ : white_).Cylinder(at + Vector3.up * (i * .4f), .36f, .4f, 14, i == 5);
            Merged(root, "Steam stack stripes", Mat("StackOrange", new Color(1f, .4f, .05f), .45f), orange_);
            Merged(root, "Steam stack white", white, white_);
            Solid(col, "Steam stack", at + Vector3.up * 1.2f, new Vector3(.75f, 2.4f, .75f));
            Steam(root, at + Vector3.up * 2.45f, new Vector3(.5f, .05f, .5f), 14f, 2.2f, 1.6f);
            PointLight(root, "Steam stack lamp", at + Vector3.up * 2.6f, new Color(1f, .5f, .2f), .9f, 4f);
        }

        // Scaffolding over the Albemarle's sidewalk: green posts, a plywood deck you walk under, lights.
        static void SidewalkShed(Transform root, Transform col)
        {
            float x0 = 53f, x1 = 71f, z0 = L.StreetHalf + .35f, z1 = L.StreetFront - .15f, h = 3.1f;
            var posts = new Mb(1f); var deck = new Mb(2.4f);
            for (float x = x0; x <= x1 + .1f; x += 3f) { posts.Span(new Vector3(x - .06f, L.SidewalkTop, z0 - .06f), new Vector3(x + .06f, h, z0 + .06f)); posts.Span(new Vector3(x - .06f, L.SidewalkTop, z1 - .06f), new Vector3(x + .06f, h, z1 + .06f)); Solid(col, "Shed post", new Vector3(x, h * .5f, z0), new Vector3(.14f, h, .14f)); }
            deck.Span(new Vector3(x0 - .2f, h, z0 - .3f), new Vector3(x1 + .2f, h + .25f, z1 + .1f));
            deck.Span(new Vector3(x0 - .2f, h + .25f, z0 - .3f), new Vector3(x1 + .2f, h + 1.25f, z0 - .25f));
            Merged(root, "Shed posts", Mat("ShedGreen", new Color(.06f, .28f, .14f), .4f), posts);
            Merged(root, "Shed deck", Mat("ShedPlywood", new Color(.12f, .3f, .17f), .3f), deck);
            Solid(col, "Shed deck", new Vector3((x0 + x1) * .5f, h + .12f, (z0 + z1) * .5f), new Vector3(x1 - x0 + .4f, .25f, z1 - z0 + .4f));
            Block(snowRoot, "Shed snow", new Vector3((x0 + x1) * .5f, h + .32f, (z0 + z1) * .5f), new Vector3(x1 - x0, .12f, z1 - z0), snow, false, 2f, 0, false);
            for (float x = x0 + 3f; x < x1; x += 6f) PointLight(root, "Shed light source", new Vector3(x, h - .2f, (z0 + z1) * .5f), new Color(1f, .85f, .6f), 1.4f, 5f);
            SignText(root, "POST NO BILLS", new Vector3((x0 + x1) * .5f, h + .75f, z0 - .32f), 0, .04f, Color.white);
        }

        static void HolidayLights(Transform root)
        {
            var bulbs = new Mb(1f); var red = new Mb(1f);
            foreach (float x in new[] { -58f, -44f, -30f, 30f, 44f })
            {
                var a = new Vector3(x, 6.4f, -L.StreetFront + .3f); var b = new Vector3(x, 6.4f, L.StreetFront - .3f);
                for (float t = 0; t <= 1f; t += .03f) (Mathf.RoundToInt(t * 33) % 3 == 0 ? red : bulbs).Blob(Vector3.Lerp(a, b, t) + Vector3.down * Mathf.Sin(t * Mathf.PI) * 1.2f, Vector3.one * .07f, 3, 5);
            }
            foreach (float z in new[] { -58f, -44f, 30f, 44f, 58f })
            {
                var a = new Vector3(-L.BlvdFront + .3f, 6.4f, z); var b = new Vector3(L.BlvdFront - .3f, 6.4f, z);
                for (float t = 0; t <= 1f; t += .025f) (Mathf.RoundToInt(t * 40) % 3 == 0 ? red : bulbs).Blob(Vector3.Lerp(a, b, t) + Vector3.down * Mathf.Sin(t * Mathf.PI) * 1.4f, Vector3.one * .07f, 3, 5);
            }
            Merged(root, "Holiday lights", warmWindow, bulbs, false);
            Merged(root, "Holiday lights (red)", Mat("TreeRed", new Color(1f, .15f, .15f), .6f, 0, null, null, new Color(4f, .4f, .4f)), red, false);
        }

        // ---------------------------------------------------------------- gameplay layer, lighting

        static void GameplayLayer()
        {
            var guests = guestSpawns.Select(FreeFloor).ToList();
            var match = ProjectSetup.CreateSceneMatchStateAndHud(hunterSpawns.Select(h => FreeFloor(h.at)).ToArray(), guests.ToArray());
            for (int i = 0; i < match.hunterSpawnPoints.Length; i++) match.hunterSpawnPoints[i].rotation = Quaternion.Euler(0, hunterSpawns[i].yaw, 0);
            foreach (var s in match.hunterSpawnPoints.Concat(match.survivorSpawnPoints)) Marker("Spawn_" + s.name, s.position);
            Pickup("Street_Oil_West", PickupItemType.BabyOil, new Vector3(-50f, .9f, 8.6f));
            Pickup("Street_Oil_East", PickupItemType.BabyOil, new Vector3(50f, .9f, -8.6f));
            Pickup("Subway_Medkit_West", PickupItemType.Medkit, new Vector3(-L.StationX - 6f, L.PlatformY + .8f, -(L.StationWall - .6f)));
            Pickup("Subway_Bat_East", PickupItemType.BaseballBat, new Vector3(L.StationX + 4f, L.PlatformY + .8f, L.StationWall - .6f));
            // Street checkpoints the validation walks to.
            foreach (var (name, at) in new[]
            {
                ("Street_W", new Vector3(-60f, .1f, 0f)), ("Street_E", new Vector3(60f, .1f, 0f)), ("Blvd_N", new Vector3(0f, .1f, 60f)), ("Blvd_S", new Vector3(0f, .1f, -60f)),
                ("Crossing", new Vector3(0f, .1f, 0f)), ("Sidewalk_NW", new Vector3(-40f, .2f, 7f)), ("Sidewalk_SE", new Vector3(40f, .2f, -7f)),
                ("Platform_W_N", L.Platform(0, 1, 0f) + Vector3.up * .05f), ("Platform_W_S", L.Platform(0, -1, 0f) + Vector3.up * .05f),
                ("Platform_E_N", L.Platform(1, 1, 0f) + Vector3.up * .05f), ("Platform_E_S", L.Platform(1, -1, 0f) + Vector3.up * .05f),
                ("Alley_W_N", new Vector3(-63.5f, .2f, 30f)), ("Alley_W_S", new Vector3(-62f, .2f, -30f)), ("Lane_N", new Vector3(-40f, .2f, 40f)), ("Lane_S", new Vector3(-40f, .2f, -40f)),
            })
                Marker(name, at);
        }

        // A snowy New York night: the sky is a low orange-grey ceiling lit by the city, everything is softened by falling
        // snow, and the snow throws the street light back up (brighter ambient from below than Detroit's).
        static void Lighting()
        {
            ProjectSetup.SetupSceneLightingAndCamera("White Party overview camera", new Vector3(-70, 55, -80));
            var camera = Camera.main; camera.transform.LookAt(Vector3.zero); camera.farClipPlane = 260;
            var moon = GameObject.Find("Directional Light").GetComponent<Light>();
            moon.name = "Moonlight"; moon.transform.SetParent(night, true);
            RenderSettings.sun = moon;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(.24f, .22f, .28f); RenderSettings.ambientEquatorColor = new Color(.16f, .15f, .19f); RenderSettings.ambientGroundColor = new Color(.16f, .16f, .19f);
            RenderSettings.ambientIntensity = 1; RenderSettings.reflectionIntensity = .2f;
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.ExponentialSquared; RenderSettings.fogDensity = .03f;
            RenderSettings.fogColor = new Color(.27f, .24f, .27f);
            moon.transform.rotation = Quaternion.Euler(55, -30, 0); moon.color = new Color(.72f, .78f, .95f); moon.intensity = .28f;
            moon.shadows = LightShadows.Soft; moon.shadowStrength = .7f;
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>("Assets/_Project/DetroitHorror/NightGrade.asset");
            if (profile) { var volume = night.gameObject.AddComponent<Volume>(); volume.isGlobal = true; volume.priority = 100; volume.sharedProfile = profile; }
            camera.clearFlags = CameraClearFlags.Skybox; camera.backgroundColor = RenderSettings.fogColor; camera.allowHDR = true;
            if (!camera.TryGetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>(out var data))
                data = camera.gameObject.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            data.renderPostProcessing = true; data.requiresDepthTexture = true;
            SnowSky();
            var snowfall = new GameObject("Snowfall"); snowfall.transform.SetParent(night, false);
            snowfall.AddComponent<SnowfallPresenter>();
        }

        static void SnowSky()
        {
            var source = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/DetroitHorror/OvercastNightSky.mat");
            if (!source) return;
            string path = Mats + "/WP_SnowNightSky.mat";
            var sky = AssetDatabase.LoadAssetAtPath<Material>(path);
            // Every property set directly (CopyPropertiesFromMaterial from the Detroit sky stopped later sets saving).
            if (!sky) { sky = new Material(source); AssetDatabase.CreateAsset(sky, path); } else sky.shader = source.shader;
            sky.SetColor("_Zenith", new Color(.06f, .05f, .07f)); sky.SetColor("_Horizon", new Color(.25f, .2f, .22f));
            sky.SetColor("_GlowColor", new Color(.42f, .24f, .14f)); sky.SetFloat("_GlowHeight", 30f); sky.SetVector("_GlowDirection", new Vector4(0, 0, -1, 0));
            sky.SetFloat("_CloudCover", .98f); sky.SetColor("_CloudColor", new Color(.22f, .17f, .17f)); sky.SetFloat("_CloudSpeed", .004f);
            sky.SetFloat("_Stars", 0f); sky.SetFloat("_MoonBrightness", .15f); sky.SetFloat("_MoonSize", 1.5f);
            sky.SetFloat("_RidgeHeight", 0f); sky.SetFloat("_RidgePeak", 0f); sky.SetFloat("_RidgeLights", 0f);
            sky.SetVector("_MoonDirection", RenderSettings.sun ? -RenderSettings.sun.transform.forward : source.GetVector("_MoonDirection"));
            EditorUtility.SetDirty(sky);
            RenderSettings.skybox = sky;
        }
    }
}
#endif
