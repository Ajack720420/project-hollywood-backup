#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using ProjectHollywood.Gameplay;
using UnityEngine;
using UnityEngine.Rendering;
using L = ProjectHollywood.Gameplay.FreakwoodHillsLayout;

namespace ProjectHollywood.Editor.FreakwoodHills
{
    // The château's entrance side and the estate's north: the motor court round a big tiered fountain (supercars parked on
    // it), the carriage garage east of it (two open bays with cars inside, a closed one, the chauffeur's office), the gatehouse
    // at the north gate, the guest house west (a house: a living room, a bedroom with a wardrobe, a bathroom, back windows),
    // and past the west hedge the tennis court behind its green windscreens with its little pavilion.
    public static partial class FreakwoodHillsBuilder
    {
        static void Estate()
        {
            var set = new GeoSet(2.4f);
            var boxes = new List<(Vector3, Vector3, Quaternion)>();
            MotorCourt(set, boxes);
            Garage(set, boxes);
            Gatehouse(set, boxes);
            Tennis(set, boxes);
            Emit(set, estateRoot, "Estate north");
            Colliders(estateRoot, "Estate north", boxes);
            GuestHouse();
        }

        static void MotorCourt(GeoSet set, List<(Vector3, Vector3, Quaternion)> boxes)
        {
            var m = L.MotorCourt;
            Surface(set, paver, m.minX, m.minZ, m.maxX, L.Fence + 3f, .012f);
            Surface(set, paver, L.ChateauX - 5f, L.Fence - 1f, L.ChateauX + 5f, L.Fence + 8f, .013f);
            // The fountain: a wide basin with a moulded rim, three tiers rising from a pedestal, water in each.
            var f = L.Fountain; float r = L.FountainRadius;
            set[trim].Lathe(f, new[] { new Vector2(r, 0f), new Vector2(r, .5f), new Vector2(r + .18f, .56f), new Vector2(r + .18f, .66f), new Vector2(r - .4f, .66f), new Vector2(r - .4f, .35f) }, 40, false, false);
            set[fountainWater].Disc(f + Vector3.up * .46f, r - .38f, 40, Vector3.up);
            set[trim].Lathe(f + Vector3.up * .35f, new[] { new Vector2(.9f, 0f), new Vector2(.55f, .4f), new Vector2(.45f, 1.5f), new Vector2(2.3f, 1.75f), new Vector2(2.3f, 1.88f), new Vector2(.35f, 1.95f),
                new Vector2(.3f, 2.9f), new Vector2(1.3f, 3.1f), new Vector2(1.3f, 3.2f), new Vector2(.22f, 3.25f), new Vector2(.2f, 3.9f), new Vector2(.6f, 4.05f), new Vector2(.6f, 4.12f),
                new Vector2(.12f, 4.15f), new Vector2(.1f, 4.6f), new Vector2(0f, 4.75f) }, 24, false, false);
            set[fountainWater].Disc(f + Vector3.up * 2.12f, 2.25f, 24, Vector3.up);
            set[fountainWater].Disc(f + Vector3.up * 3.47f, 1.25f, 20, Vector3.up);
            set[gold].Lathe(f + Vector3.up * 5.05f, new[] { new Vector2(.15f, 0f), new Vector2(.24f, .25f), new Vector2(.1f, .55f), new Vector2(0f, .7f) }, 10, false, false);
            FreakwoodHillsLuxuryShapes.FountainCascades(set, f, fountainWater, gold);
            boxes.Add((f + Vector3.up * .6f, new Vector3(r * 1.8f, 1.2f, r * 1.8f), Quaternion.identity));
            boxes.Add((f + Vector3.up * .6f, new Vector3(r * 1.8f, 1.2f, r * 1.8f), Quaternion.Euler(0, 45f, 0)));
            // Clipped box and cypress at the court's four corners, with lamp standards.
            // Shift the northeast pair east of the gatehouse (maxX = 1.5) and north of the garage (maxZ = 72) so both clear the roof and gatehouse NPC.
            foreach (var (x, z) in new[] { (m.minX + 3f, m.minZ + 3f), (m.maxX - 3f, m.minZ + 3f), (m.minX + 3f, 76f), (4.8f, 76f) })
            {
                set[hedge].Bevel(new Vector3(x, .5f, z), new Vector3(3.2f, 1f, 3.2f), Quaternion.identity, .2f);
                boxes.Add((new Vector3(x, .5f, z), new Vector3(3.2f, 1f, 3.2f), Quaternion.identity));
                LampStandard(set, new Vector3(x + (x < L.ChateauX ? 2.2f : -2.2f), 0, z), boxes);
            }
            int c = 0;
            foreach (var (at, yaw) in new[] { (new Vector3(L.ChateauX - 9.5f, 0, 64f), 160f), (new Vector3(L.ChateauX + 11.5f, 0, 69.5f), 20f), (new Vector3(L.ChateauX + 8.5f, 0, 63f), 200f) })
                Car(estateRoot, new[] { "vette", "benz", "orangemusclecar" }[c++], at, yaw, 4.6f);
            YardMarker(new Vector3(L.ChateauX - 8f, 0, 74.5f));
            Pickup("MotorCourt_Oil", PickupItemType.BabyOil, new Vector3(L.ChateauX + 6f, .23f, 68f));
        }

        /// <summary>A black lamp standard with a lantern head (Beverly Hills' ornate double heads are a detail pass).</summary>
        static void LampStandard(GeoSet set, Vector3 foot, List<(Vector3, Vector3, Quaternion)> boxes, float height = 4.2f)
        {
            set[blackPaint].Lathe(foot, new[] { new Vector2(.24f, 0f), new Vector2(.24f, .3f), new Vector2(.16f, .4f), new Vector2(.11f, .6f), new Vector2(.08f, 1.2f), new Vector2(.07f, height - .2f),
                new Vector2(.1f, height - .1f), new Vector2(.1f, height) }, 10, false, false);
            Lantern(set, foot + Vector3.up * (height + .3f), 1.2f);
            boxes?.Add((foot + Vector3.up * 1.5f, new Vector3(.3f, 3f, .3f), Quaternion.identity));
        }

        // ---------------------------------------------------------------- the garage

        static void Garage(GeoSet set, List<(Vector3, Vector3, Quaternion)> boxes)
        {
            var g = L.Garage; float x0 = g.minX, x1 = g.maxX, z0 = g.minZ, z1 = g.maxZ, h = 4.6f, t = .45f;
            var walls = new List<(Vector3, Vector3, Geo.Opening[])>
            {
                (new Vector3(x0, 0, z0 + t * .5f), new Vector3(x1, 0, z0 + t * .5f), new[] { Geo.Opening.Arch(5f, 6.4f, 1f, 2.6f), Geo.Opening.Arch(10f, 11.4f, 1f, 2.6f) }),
                (new Vector3(x1 - t * .5f, 0, z0), new Vector3(x1 - t * .5f, 0, z1), new[] { Geo.Opening.Arch(4.2f, 5.6f, 1.1f, 2.7f), Geo.Opening.Arch(8.4f, 9.8f, 1.1f, 2.7f) }),
                (new Vector3(x1, 0, z1 - t * .5f), new Vector3(x0, 0, z1 - t * .5f), new[] { Geo.Opening.Arch(5.6f, 7f, 1f, 2.6f), Geo.Opening.Arch(10.6f, 12f, 1f, 2.6f) }),
                // The front onto the court: three carriage arches (u along the face from its south end).
                (new Vector3(x0 + t * .5f, 0, z1), new Vector3(x0 + t * .5f, 0, z0), new[] { Geo.Opening.Arch(1.9f, 4.9f, 0f, 2.8f), Geo.Opening.Arch(5.5f, 8.5f, 0f, 2.8f), Geo.Opening.Arch(9.1f, 12.1f, 0f, 2.8f) }),
            };
            foreach (var (a, b, o) in walls) Geo.Wall(set[limestone], set[plaster], a, b, 0f, h, t, o, boxes, 10, true);
            // Window joinery and carriage-door surrounds; the middle arch is shut by a panelled door, the others are open.
            var front = new Face { origin = new Vector3(x0, 0, z1), along = Vector3.back, outward = Vector3.left };
            foreach (float u in new[] { 3.4f, 7f, 10.6f }) ArchSurround(set, front, u - 1.5f, u + 1.5f, 0f, 2.8f, .32f, .07f);
            var doorPanel = set[Mat("CarriageDoorGreen", new Color(.1f, .2f, .16f), .45f)];
            doorPanel.Box(front.At(7f, 1.4f, -.2f), new Vector3(3f, 2.8f, .08f), front.Rot);
            for (int i = 0; i < 4; i++) doorPanel.Bevel(front.At(5.95f + i * .7f, 1.0f, -.14f), new Vector3(.55f, 1.7f, .05f), front.Rot, .01f);
            // Upper glazed carriage transom + brass rails & ring handles on the center carriage door.
            set[darkGlass].Box(front.At(7f, 2.38f, -.15f), new Vector3(2.68f, .52f, .04f), front.Rot);
            set[whitePaint].Box(front.At(7f, 2.08f, -.13f), new Vector3(2.85f, .06f, .06f), front.Rot);
            for (int m = -1; m <= 1; m++) set[whitePaint].Box(front.At(7f + m * .7f, 2.38f, -.13f), new Vector3(.04f, .54f, .06f), front.Rot);
            foreach (int hs in new[] { -1, 1 }) set[Brass].Lathe(front.At(7f + hs * .16f, 1.15f, -.11f), new[] { new Vector2(.055f, 0f), new Vector2(.06f, .025f), new Vector2(.02f, .04f), new Vector2(0f, .04f) }, 10, false, false);
            // Stone apron bridging the motor court into the open bays, pier coach lanterns, and flanking corner urns.
            Surface(set, paver, x0 - 1.05f, z0, x0 + t, z1, .016f);
            foreach (float lu in new[] { 5.2f, 8.8f })
            {
                set[blackPaint].Box(front.At(lu, 2.38f, .08f), new Vector3(.08f, .12f, .16f), front.Rot);
                Lantern(set, front.At(lu, 2.35f, .24f), .95f, Vector3.left);
            }
            foreach (float pz in new[] { z0 + .55f, z1 - .55f })
            {
                Planter(set, new Vector3(x0 - .52f, 0f, pz), .72f, .55f, flowerWhite, .4f);
                boxes.Add((new Vector3(x0 - .52f, .45f, pz), new Vector3(.72f, .9f, .72f), Quaternion.identity));
            }
            boxes.Add((front.At(7f, 2f, -.2f), new Vector3(3f, 4f, .3f), front.Rot));
            foreach (var (face, us) in new[]
            {
                (new Face { origin = new Vector3(x0, 0, z0), along = Vector3.right, outward = Vector3.back }, new[] { 5.7f, 10.7f }),
                (new Face { origin = new Vector3(x1, 0, z0), along = Vector3.forward, outward = Vector3.right }, new[] { 4.9f, 9.1f }),
                (new Face { origin = new Vector3(x1, 0, z1), along = Vector3.left, outward = Vector3.forward }, new[] { 6.3f, 11.3f }),
            })
                foreach (float u in us)
                {
                    Joinery(set, face, u - .7f, u + .7f, 1f, 3.3f, true, .12f, 3);
                    boxes.Add((face.At(u, 2.1f, -.22f), new Vector3(1.4f, 2.4f, .3f), face.Rot));
                }
            Quoins(set, new Vector3(x0, 0, z0), Vector3.left, Vector3.back, .1f, h - .2f);
            Quoins(set, new Vector3(x1, 0, z0), Vector3.back, Vector3.right, .1f, h - .2f);
            Quoins(set, new Vector3(x1, 0, z1), Vector3.right, Vector3.forward, .1f, h - .2f);
            Quoins(set, new Vector3(x0, 0, z1), Vector3.forward, Vector3.left, .1f, h - .2f);
            var perimeter = new[] { new Vector3(x0, h, z0), new Vector3(x1, h, z0), new Vector3(x1, h, z1), new Vector3(x0, h, z1) };
            set[trim].Extrude(perimeter, MainCornice.Select(p => p * .6f).ToArray(), true);
            set[slate].Mansard(x0, z0, x1, z1, h + .5f, .2f, 2.4f, 2.6f, .3f, out _);
            Dormer(set, new Vector3(x0, 0, (z0 + z1) * .5f), Vector3.left, h + .5f, false, .85f);
            // Inside: patterned concrete bay floor, rubber wheel stops, steel ceiling beams, enamel pendants, tool wall & tire rack.
            Surface(set, concrete, x0 + t, z0 + t, x1 - t, z1 - t, .015f);
            var bayBorder = Mat("GarageEpoxySlate", new Color(.22f, .24f, .26f), .5f);
            var tireRubber = Mat("GarageTire", new Color(.06f, .06f, .07f), .18f);
            foreach (float bz in new[] { 61.6f, 68.4f })
            {
                Surface(set, bayBorder, x0 + t + .35f, bz - 1.55f, 11.8f, bz - 1.43f, .018f);
                Surface(set, bayBorder, x0 + t + .35f, bz + 1.43f, 11.8f, bz + 1.55f, .018f);
                set[tireRubber].Bevel(new Vector3(11.35f, .05f, bz), new Vector3(.22f, .1f, 2.1f), Quaternion.identity, .02f);
                set[gold].Box(new Vector3(11.24f, .065f, bz), new Vector3(.02f, .04f, 1.9f));
            }
            set[ceiling].Quad(new Vector3(x0, h - .02f, z0), new Vector3(x1, h - .02f, z0), new Vector3(x1, h - .02f, z1), new Vector3(x0, h - .02f, z1), Vector3.down);
            foreach (float bx in new[] { 6.6f, 10.6f, 14.6f }) set[iron].Bevel(new Vector3(bx, h - .14f, (z0 + z1) * .5f), new Vector3(.18f, .22f, z1 - z0 - t * 2f), Quaternion.identity, .015f);
            foreach (float px in new[] { 7.4f, 12.2f })
                foreach (float pz in new[] { 61.6f, 68.4f })
                {
                    set[iron].Cylinder(new Vector3(px, h - .62f, pz), .018f, .6f, 6);
                    set[blackPaint].Lathe(new Vector3(px, h - .84f, pz), new[] { new Vector2(.28f, 0f), new Vector2(.22f, .1f), new Vector2(.08f, .2f), new Vector2(0f, .22f) }, 14, false, false);
                    set[pendantGlow].Blob(new Vector3(px, h - .83f, pz), new Vector3(.08f, .09f, .08f), 6, 8);
                }
            boxes.Add((new Vector3((x0 + x1) * .5f, h + .1f, (z0 + z1) * .5f), new Vector3(x1 - x0, .2f, z1 - z0), Quaternion.identity));
            Geo.Wall(set[plaster], set[plaster], new Vector3(15.5f, 0, z0 + t), new Vector3(15.5f, 0, z1 - t), 0f, h, .2f, new[] { Geo.Opening.Square(7.2f, 8.6f, 0f, 2.3f) }, boxes, 8);
            // Wainscot & dado on the main bay partition (split around doorway z 65.65..67.05), plus a collector tool chest, cabinets & tire rack.
            foreach (var (wa, wb) in new[] { (z0 + t, 65.5f), (67.2f, z1 - t) })
            {
                float len = wb - wa, zc = (wa + wb) * .5f;
                set[bayBorder].Box(new Vector3(15.385f, .52f, zc), new Vector3(.03f, 1.04f, len));
                set[Walnut].Box(new Vector3(15.375f, 1.05f, zc), new Vector3(.045f, .06f, len));
                set[whitePaint].Box(new Vector3(15.38f, h - .14f, zc), new Vector3(.06f, .18f, len));
            }
            var redSteel = Mat("ToolLockerRed", new Color(.62f, .08f, .07f), .45f, .3f);
            set[redSteel].Bevel(new Vector3(15.04f, .5f, 61.9f), new Vector3(.64f, 1f, 3.2f), Quaternion.identity, .02f);
            set[chrome].Box(new Vector3(15.04f, 1.02f, 61.9f), new Vector3(.68f, .04f, 3.24f));
            for (int r = 0; r < 4; r++)
                foreach (float dz in new[] { -.95f, 0f, .95f })
                    set[chrome].Box(new Vector3(14.70f, .2f + r * .22f, 61.9f + dz), new Vector3(.03f, .025f, .72f));
            set[blackPaint].Bevel(new Vector3(15.16f, 1.68f, 61.9f), new Vector3(.28f, .9f, 2.8f), Quaternion.identity, .015f);
            for (int u = 0; u < 3; u++) set[redSteel].Bevel(new Vector3(15.14f, 2.48f, 60.9f + u * 1.0f), new Vector3(.36f, .64f, .94f), Quaternion.identity, .015f);
            boxes.Add((new Vector3(15.04f, .52f, 61.9f), new Vector3(.68f, 1.04f, 3.24f), Quaternion.identity));
            Sconce(set, new Vector3(15.39f, 2.25f, 60.15f), Vector3.left);
            Sconce(set, new Vector3(15.39f, 2.25f, 63.65f), Vector3.left);
            Painting(set, new Vector3(15.39f, 2.35f, 69.3f), Vector3.left, 1.55f, 1.05f, 4);
            // Wall-mounted steel tire rack on the north partition bay with 4 stacked alloy-rimmed spare tires.
            set[iron].Box(new Vector3(15.08f, .72f, 69.3f), new Vector3(.56f, .05f, 2.1f));
            for (int ti = 0; ti < 4; ti++)
            {
                var tc = new Vector3(15.08f, 1.06f, 68.58f + ti * .48f);
                set[tireRubber].Cylinder(tc + Vector3.back * .14f, .33f, .28f, 14, true, false);
                set[chrome].Cylinder(tc + Vector3.back * .14f, .19f, .30f, 10, true, false);
            }
            Car(estateRoot, "vette", new Vector3(8.5f, 0, 61.6f), 90f, 4.4f);
            Car(estateRoot, "benz", new Vector3(8.5f, 0, 68.4f), 90f, 4.6f);
            set[Mat("Workbench", new Color(.3f, .3f, .32f), .4f, .3f)].Bevel(new Vector3(18.6f, .45f, 60.2f), new Vector3(1.6f, .9f, .7f), Quaternion.identity, .02f);
            set[Walnut].Box(new Vector3(18.6f, .92f, 60.2f), new Vector3(1.64f, .05f, .74f));
            set[redSteel].Bevel(new Vector3(18.15f, 1.06f, 60.2f), new Vector3(.42f, .24f, .22f), Quaternion.identity, .01f);
            boxes.Add((new Vector3(18.6f, .45f, 60.2f), new Vector3(1.6f, .9f, .7f), Quaternion.identity));
            var locker = Hide("Garage tool locker", new Vector3(19.2f, 0, 70.9f), 270f, 1.05f, new Vector3(1.3f, 2.1f, 1.1f));
            set[redSteel].Bevel(new Vector3(19.35f, 1f, 70.9f), new Vector3(.6f, 2f, 1.2f), Quaternion.identity, .02f);
            for (int r = 0; r < 6; r++) set[chrome].Box(new Vector3(19.04f, .22f + r * .3f, 70.9f), new Vector3(.025f, .025f, .95f));
            boxes.Add((new Vector3(19.35f, 1f, 70.9f), new Vector3(.6f, 2f, 1.2f), Quaternion.identity));
            InteriorMarker(new Vector3(12f, .02f, 65f));
            PointLight(estateRoot, "Garage light", new Vector3(10f, h - .4f, 65f), new Color(.95f, .97f, 1f), 1.6f, 11f);
            PointLight(estateRoot, "Garage tool bay light", new Vector3(13.8f, h - .5f, 63f), new Color(1f, .92f, .8f), .95f, 7f);
            Marker("Garage_inside", new Vector3(11f, .1f, 65f));
        }

        static void Gatehouse(GeoSet set, List<(Vector3, Vector3, Quaternion)> boxes)
        {
            var g = L.Gatehouse; float h = 3.2f;
            var c = g.Centre; var size = g.Size;
            set[limestone].Box(new Vector3(c.x, h * .5f, c.z), new Vector3(size.x, h, size.z));
            boxes.Add((new Vector3(c.x, h * .5f, c.z), new Vector3(size.x, h, size.z), Quaternion.identity));
            Quoins(set, new Vector3(g.minX, 0, g.minZ), Vector3.left, Vector3.back, .1f, h - .1f);
            Quoins(set, new Vector3(g.maxX, 0, g.minZ), Vector3.back, Vector3.right, .1f, h - .1f);
            set[trim].Extrude(new[] { new Vector3(g.minX, h, g.minZ), new Vector3(g.maxX, h, g.minZ), new Vector3(g.maxX, h, g.maxZ), new Vector3(g.minX, h, g.maxZ) }, HoodCornice, true);
            float top = set[slate].HipRoof(g.minX, g.minZ, g.maxX, g.maxZ, h + .2f, .2f, 1.1f, set[trim]);
            set[gold].Lathe(new Vector3(c.x, top - .05f, c.z), new[] { new Vector2(.12f, 0f), new Vector2(.06f, .3f), new Vector2(0f, .6f) }, 6, false, false);
            var west = new Face { origin = new Vector3(g.minX, 0, g.maxZ), along = Vector3.back, outward = Vector3.left };
            Joinery(set, west, 1.2f, 3.4f, 1f, 2.3f, false, .1f, 2);
            SquareSurround(set, west, 1.2f, 3.4f, 1f, 2.3f, true, .2f, .05f);
            var south = new Face { origin = new Vector3(g.minX, 0, g.minZ), along = Vector3.right, outward = Vector3.back };
            set[doorWood].Box(south.At(2.5f, 1.1f, .02f), new Vector3(1f, 2.2f, .06f), south.Rot);
            SquareSurround(set, south, 2f, 3f, .05f, 2.2f, false, .18f, .05f);
            Lantern(set, south.At(1.4f, 2.3f, .25f), .9f, Vector3.back);
        }

        // ---------------------------------------------------------------- the tennis court

        static void Tennis(GeoSet set, List<(Vector3, Vector3, Quaternion)> boxes)
        {
            var t = L.Tennis; var c = t.Centre;
            Surface(set, tennisGreen, t.minX, t.minZ, t.maxX, t.maxZ, .015f);
            float hw = 10.97f * .5f, hl = 23.77f * .5f, sw = 8.23f * .5f, svc = 6.4f;
            Surface(set, tennisBlue, c.x - hw, c.z - hl, c.x + hw, c.z + hl, .02f);
            void Line(float x0, float z0, float x1, float z1) => Surface(set, courtLine, x0, z0, x1, z1, .025f);
            const float lw = .05f;
            foreach (int s in new[] { -1, 1 })
            {
                Line(c.x - hw, c.z + s * hl - lw, c.x + hw, c.z + s * hl + lw);
                Line(c.x + s * hw - lw, c.z - hl, c.x + s * hw + lw, c.z + hl);
                Line(c.x + s * sw - lw, c.z - hl, c.x + s * sw + lw, c.z + hl);
                Line(c.x - sw, c.z + s * svc - lw, c.x + sw, c.z + s * svc + lw);
            }
            Line(c.x - lw, c.z - svc, c.x + lw, c.z + svc);
            // The net and its posts (a low wall you go round).
            var netMat = Mat("TennisNet", new Color(.05f, .05f, .06f), .2f);
            FreakwoodHillsLuxuryShapes.LuxuryTennisNet(set, c, hw, netMat, whitePaint, blackPaint, brass);
            FreakwoodHillsLuxuryShapes.TennisUmpireChair(set, new Vector3(c.x + hw + 1.65f, 0f, c.z), tennisGreen, whitePaint, teakOrWood(), windscreen);
            boxes.Add((new Vector3(c.x, .55f, c.z), new Vector3((hw + .9f) * 2f, 1.1f, .1f), Quaternion.identity));
            // The fence with its windscreens (it blocks the view in and out), gates east and south.
            void FenceRun(Vector3 a, Vector3 b, params (float, float)[] gaps)
            {
                var d = b - a; float len = d.magnitude; d /= len; var rot = Quaternion.LookRotation(d);
                float cursor = 0f;
                foreach (var (g0, g1) in gaps.OrderBy(g => g.Item1).Append((len, len)))
                {
                    if (g0 - cursor > .3f)
                    {
                        var p0 = a + d * cursor; var p1 = a + d * g0; var mid = (p0 + p1) * .5f; float l = g0 - cursor;
                        set[windscreen].Box(mid + Vector3.up * 1.4f, new Vector3(.03f, 2.4f, l), rot);
                        set[blackPaint].Box(mid + Vector3.up * 3.05f, new Vector3(.05f, .05f, l), rot);
                        for (float u = 0f; u <= l + .01f; u += 3f) set[blackPaint].Cylinder(p0 + d * Mathf.Min(u, l), .04f, 3.1f, 6);
                        boxes.Add((mid + Vector3.up * 1.55f, new Vector3(.1f, 3.1f, l), rot));
                    }
                    cursor = g1;
                }
            }
            FenceRun(new Vector3(t.minX, 0, t.minZ), new Vector3(t.maxX, 0, t.minZ), (14.5f, 17f));
            FenceRun(new Vector3(t.maxX, 0, t.minZ), new Vector3(t.maxX, 0, t.maxZ), (14f, 16.5f));
            FenceRun(new Vector3(t.maxX, 0, t.maxZ), new Vector3(t.minX, 0, t.maxZ));
            FenceRun(new Vector3(t.minX, 0, t.maxZ), new Vector3(t.minX, 0, t.minZ));
            // The pavilion between the court and the estate hedge: a slate roof on four posts, coffered beams, coach lanterns & bench suite.
            float px0 = -53.2f, px1 = -48f, pz0 = 65.5f, pz1 = 74.5f;
            Surface(set, travertine, px0, pz0, px1, pz1, .02f);
            Surface(set, matFloorBand(set), px0 + .35f, pz0 + .35f, px1 - .35f, pz1 - .35f, .022f);
            foreach (float x in new[] { px0 + .3f, px1 - .3f }) foreach (float z in new[] { pz0 + .3f, pz1 - .3f })
                {
                    set[trim].Bevel(new Vector3(x, .11f, z), new Vector3(.42f, .22f, .42f), Quaternion.identity, .02f);
                    Column(set, new Vector3(x, .22f, z), 2.58f, .14f, whitePaint);
                    set[trim].Bevel(new Vector3(x, 2.74f, z), new Vector3(.4f, .12f, .4f), Quaternion.identity, .015f);
                    boxes.Add((new Vector3(x, 1.4f, z), new Vector3(.32f, 2.8f, .32f), Quaternion.identity));
                }
            // Court-facing column coach lanterns + suspended pavilion lantern chandelier + coffered ceiling beams.
            foreach (float z in new[] { pz0 + .3f, pz1 - .3f })
            {
                set[blackPaint].Box(new Vector3(px1 - .08f, 2.15f, z), new Vector3(.22f, .06f, .06f));
                Lantern(set, new Vector3(px1 + .06f, 2.02f, z), .8f, Vector3.right);
            }
            set[whitePaint].Span(new Vector3(px0, 2.8f, pz0), new Vector3(px1, 3.1f, pz1), true, true);
            foreach (float bz in new[] { pz0 + 2.2f, (pz0 + pz1) * .5f, pz1 - 2.2f })
                set[teakOrWood()].Bevel(new Vector3((px0 + px1) * .5f, 2.73f, bz), new Vector3(px1 - px0 - .5f, .14f, .16f), Quaternion.identity, .01f);
            Rod(set, Brass, new Vector3((px0 + px1) * .5f, 2.8f, (pz0 + pz1) * .5f), new Vector3((px0 + px1) * .5f, 2.38f, (pz0 + pz1) * .5f), .016f, 6);
            Lantern(set, new Vector3((px0 + px1) * .5f, 2.28f, (pz0 + pz1) * .5f), 1.15f);
            set[slate].HipRoof(px0, pz0, px1, pz1, 3.1f, .25f, .6f, set[whitePaint]);
            // Upgraded slatted pavilion bench with armrests, folded court towels, round teak refreshment table & ball hopper.
            float benchZ = (pz0 + pz1) * .5f;
            set[teakOrWood()].Bevel(new Vector3(px0 + .6f, .44f, benchZ), new Vector3(.54f, .08f, 4f), Quaternion.identity, .02f);
            set[teakOrWood()].Bevel(new Vector3(px0 + .36f, .76f, benchZ), new Vector3(.08f, .56f, 4f), Quaternion.identity, .02f);
            foreach (float lz in new[] { benchZ - 1.85f, benchZ, benchZ + 1.85f })
                set[teakOrWood()].Bevel(new Vector3(px0 + .6f, .32f, lz), new Vector3(.52f, .64f, .09f), Quaternion.identity, .015f);
            foreach (float tz in new[] { benchZ - 1.1f, benchZ + 1.1f })
            {
                set[Mat("CourtTowelNavy", new Color(.14f, .22f, .38f), .2f)].Bevel(new Vector3(px0 + .62f, .52f, tz), new Vector3(.36f, .07f, .54f), Quaternion.identity, .015f);
                set[Mat("LoungerCushion", new Color(.97f, .96f, .93f), .15f)].Bevel(new Vector3(px0 + .62f, .59f, tz), new Vector3(.32f, .06f, .48f), Quaternion.identity, .015f);
            }
            boxes.Add((new Vector3(px0 + .6f, .35f, benchZ), new Vector3(.56f, .7f, 4f), Quaternion.identity));
            var pavTbl = new Vector3(px0 + 1.65f, 0f, benchZ);
            set[teakOrWood()].Lathe(pavTbl, new[] { new Vector2(.28f, 0f), new Vector2(.06f, .06f), new Vector2(.05f, .58f), new Vector2(.46f, .62f), new Vector2(.46f, .66f), new Vector2(0f, .66f) }, 14, false, false);
            set[chrome].Lathe(pavTbl + Vector3.up * .66f, new[] { new Vector2(.09f, 0f), new Vector2(.11f, .22f), new Vector2(.08f, .24f) }, 12, false, true);
            foreach (float dx in new[] { -.16f, .16f }) set[bottleClear].Cylinder(pavTbl + new Vector3(dx, .66f, .14f), .035f, .11f, 8);
            boxes.Add((pavTbl + Vector3.up * .35f, new Vector3(.92f, .7f, .92f), Quaternion.identity));
            // Court sidelines: west player benches + coolers, east scoreboard beside umpire chair, east gate planters.
            foreach (int bs in new[] { -1, 1 })
            {
                var pBench = new Vector3(c.x - hw - 1.65f, 0f, c.z + bs * 2.5f);
                set[teakOrWood()].Bevel(pBench + Vector3.up * .44f, new Vector3(.48f, .07f, 2.2f), Quaternion.identity, .015f);
                foreach (float dz in new[] { -.92f, .92f }) set[teakOrWood()].Box(pBench + new Vector3(0f, .22f, dz), new Vector3(.42f, .44f, .08f));
                set[Mat("CoolerBlue", new Color(.14f, .38f, .62f), .35f)].Bevel(pBench + new Vector3(0f, .22f, bs * 1.45f), new Vector3(.4f, .44f, .52f), Quaternion.identity, .02f);
                set[whitePaint].Bevel(pBench + new Vector3(0f, .46f, bs * 1.45f), new Vector3(.42f, .05f, .54f), Quaternion.identity, .01f);
                boxes.Add((pBench + Vector3.up * .25f, new Vector3(.5f, .5f, 3.0f), Quaternion.identity));
            }
            var sb = new Vector3(c.x + hw + 1.65f, 0f, c.z + 1.55f);
            set[blackPaint].Cylinder(sb, .035f, 1.85f, 8);
            set[tennisGreen].Bevel(sb + Vector3.up * 1.55f, new Vector3(.08f, .62f, .96f), Quaternion.identity, .015f);
            set[whitePaint].Box(sb + Vector3.up * 1.62f, new Vector3(.1f, .2f, .8f));
            foreach (float gz in new[] { t.minZ + 13.4f, t.minZ + 17.1f })
                Planter(set, new Vector3(t.maxX + .65f, 0f, gz), .68f, .5f, flowerWhite, .38f);
            YardMarker(new Vector3(c.x + 3f, 0, t.minZ + 2f));
            Pickup("Tennis_Bat", PickupItemType.BaseballBat, new Vector3(px1 - .8f, .50f, pz0 + 1f));
            Marker("Tennis_court", new Vector3(c.x - 4f, .1f, c.z + 6f));
        }

        static Material matFloorBand(GeoSet _) => Mat("PavilionBorder", new Color(.72f, .67f, .58f), .25f);

        static Material teakOrWood() => Mat("Teak", new Color(.5f, .33f, .2f), .4f);

        // ---------------------------------------------------------------- the guest house (a house)

        static void GuestHouse()
        {
            var b = L.GuestHouse; float x0 = b.minX, x1 = b.maxX, z0 = b.minZ, z1 = b.maxZ, floor = .3f, wallTop = 4f, t = .4f;
            var lot = Group(lots, "FH_Lot_GuestHouse");
            var house = Group(lot, "HOUSE");
            var set = new GeoSet(2.4f); var walls = new GeoSet(2.4f);
            var boxes = new List<(Vector3, Vector3, Quaternion)>();
            set[rustic].Span(new Vector3(x0 - .2f, 0, z0 - .2f), new Vector3(x1 + .2f, floor, z1 + .2f), true, false);
            boxes.Add((new Vector3((x0 + x1) * .5f, floor * .5f, (z0 + z1) * .5f), new Vector3(x1 - x0 + .4f, floor, z1 - z0 + .4f), Quaternion.identity));
            // Front door on the east (the court), windows all round; the two on the west face are the back windows.
            var w = new List<(Vector3, Vector3, Geo.Opening[])>
            {
                (new Vector3(x0, 0, z0 + t * .5f), new Vector3(x1, 0, z0 + t * .5f), new[] { Geo.Opening.Square(2.4f, 3.6f, floor + .9f, floor + 2.3f), Geo.Opening.Square(8f, 9.4f, floor + .9f, floor + 2.3f) }),
                (new Vector3(x1 - t * .5f, 0, z0), new Vector3(x1 - t * .5f, 0, z1), new[] { Geo.Opening.Square(2.2f, 3.6f, floor + .9f, floor + 2.3f), Geo.Opening.Arch(5.3f, 6.7f, floor, floor + 2.4f), Geo.Opening.Square(8.4f, 9.8f, floor + .9f, floor + 2.3f) }),
                (new Vector3(x1, 0, z1 - t * .5f), new Vector3(x0, 0, z1 - t * .5f), new[] { Geo.Opening.Square(2.4f, 3.8f, floor + .9f, floor + 2.3f), Geo.Opening.Square(8.4f, 9.8f, floor + .9f, floor + 2.3f) }),
                (new Vector3(x0 + t * .5f, 0, z1), new Vector3(x0 + t * .5f, 0, z0), new[] { Geo.Opening.Square(2.6f, 3.9f, floor + .9f, floor + 2.3f), Geo.Opening.Square(8.4f, 9.7f, floor + .9f, floor + 2.3f) }),
            };
            foreach (var (a, bb, o) in w) Geo.Wall(walls[limestone], walls[plaster], a, bb, floor, wallTop, t, o, boxes, 10, true);
            // Joinery and stone surrounds.
            var faces = new[]
            {
                (new Face { origin = new Vector3(x0, 0, z0), along = Vector3.right, outward = Vector3.back }, new[] { 3f, 8.7f }),
                (new Face { origin = new Vector3(x1, 0, z0), along = Vector3.forward, outward = Vector3.right }, new[] { 2.9f, 9.1f }),
                (new Face { origin = new Vector3(x1, 0, z1), along = Vector3.left, outward = Vector3.forward }, new[] { 3.1f, 9.1f }),
            };
            foreach (var (face, us) in faces)
                foreach (float u in us)
                {
                    Joinery(set, face, u - .65f, u + .65f, floor + .9f, floor + 2.3f, false, .12f, 2);
                    SquareSurround(set, face, u - .65f, u + .65f, floor + .9f, floor + 2.3f, true, .2f, .05f);
                    boxes.Add((face.At(u, floor + 1.6f, -.2f), new Vector3(1.3f, 1.4f, .3f), face.Rot));
                }
            var westFace = new Face { origin = new Vector3(x0, 0, z1), along = Vector3.back, outward = Vector3.left };
            var windowsRoot = Group(house, "WINDOWS");
            int unit = 0;
            foreach (float u in new[] { 3.25f, 9.05f })
            {
                var g = new GeoSet(1f);
                Joinery(g, westFace, u - .65f, u + .65f, floor + .9f, floor + 2.3f, false, .12f, 2);
                SquareSurround(set, westFace, u - .65f, u + .65f, floor + .9f, floor + 2.3f, true, .2f, .05f);
                Emit(g, Group(Group(windowsRoot, "Window " + ++unit), "LOD0"), "Guest house window " + unit);
                boxes.Add((westFace.At(u, floor + 1.6f, -.2f), new Vector3(1.3f, 1.4f, .3f), westFace.Rot));
            }
            var eastFace = new Face { origin = new Vector3(x1, 0, z0), along = Vector3.forward, outward = Vector3.right };
            ArchSurround(set, eastFace, 5.3f, 6.7f, floor, floor + 2.4f, .26f, .06f);
            Fanlight(set, eastFace, 6f, 1.4f, floor + 2.3f, floor + 2.4f, boxes);
            Door("Guest house front door", eastFace.At(5.3f, floor, -.12f), Vector3.forward, 1.4f, 2.3f, Vector3.left, false, "guesthouse_front", Vector3.right);
            // Steps up to the door, quoins, cornice, mansard with a dormer over the door.
            set[trim].Bevel(eastFace.At(6f, floor * .5f, .45f), new Vector3(2f, floor, .9f), eastFace.Rot, .02f);
            Quoins(set, new Vector3(x0, 0, z0), Vector3.left, Vector3.back, floor, wallTop);
            Quoins(set, new Vector3(x1, 0, z0), Vector3.back, Vector3.right, floor, wallTop);
            Quoins(set, new Vector3(x1, 0, z1), Vector3.right, Vector3.forward, floor, wallTop);
            Quoins(set, new Vector3(x0, 0, z1), Vector3.forward, Vector3.left, floor, wallTop);
            set[trim].Extrude(new[] { new Vector3(x0, wallTop, z0), new Vector3(x1, wallTop, z0), new Vector3(x1, wallTop, z1), new Vector3(x0, wallTop, z1) }, MainCornice.Select(p => p * .55f).ToArray(), true);
            set[slate].Mansard(x0, z0, x1, z1, wallTop + .45f, .2f, 2.2f, 2.6f, .3f, out _);
            Dormer(set, new Vector3(x1, 0, (z0 + z1) * .5f), Vector3.right, wallTop + .45f, true, .8f);
            Chimney(set, new Vector3(x0 + 3f, 0, z1 - 2.5f), wallTop + 4.8f, wallTop + 1f);
            // Inside: partitions (living room east, bedroom north-west, bathroom south-west) + cased openings, trim & beams.
            var partNS = new[] { Geo.Opening.Square(1.6f, 3f, floor, floor + 2.2f), Geo.Opening.Square(7.6f, 9f, floor, floor + 2.2f) };
            Geo.Wall(set[plaster], set[plaster], new Vector3(-37f, 0, z0 + t), new Vector3(-37f, 0, z1 - t), floor, wallTop, .15f, partNS, boxes, 8);
            Geo.Wall(set[plaster], set[plaster], new Vector3(x0 + t, 0, 66f), new Vector3(-37f, 0, 66f), floor, wallTop, .15f, new Geo.Opening[0], boxes, 8);
            foreach (var (a, bb, o) in w)
                TrimInteriorWall(set, a, bb, floor, wallTop, t, whitePaint, null, whitePaint, +1, true, true, true, o);
            TrimInteriorWall(set, new Vector3(-37f, 0, z0 + t), new Vector3(-37f, 0, z1 - t), floor, wallTop, .15f, whitePaint, null, whitePaint, 0, true, true, true, partNS);
            TrimInteriorWall(set, new Vector3(x0 + t, 0, 66f), new Vector3(-37f, 0, 66f), floor, wallTop, .15f, whitePaint, null, whitePaint, 0, true, true, true);
            CeilingBeams(set, Walnut, new Vector3(-36.9f, 0f, z0 + t), new Vector3(x1 - t, 0f, z1 - t), wallTop - .02f, 2, 1, .15f, .12f);
            CeilingBeams(set, Walnut, new Vector3(x0 + t, 0f, 66.1f), new Vector3(-37.1f, 0f, z1 - t), wallTop - .02f, 1, 1, .14f, .11f);
            Surface(set, oak, x0 + t, z0 + t, x1 - t, z1 - t, floor + .012f);
            set[ceiling].Quad(new Vector3(x0, wallTop - .02f, z0), new Vector3(x1, wallTop - .02f, z0), new Vector3(x1, wallTop - .02f, z1), new Vector3(x0, wallTop - .02f, z1), Vector3.down);
            boxes.Add((new Vector3((x0 + x1) * .5f, wallTop + .1f, (z0 + z1) * .5f), new Vector3(x1 - x0, .2f, z1 - z0), Quaternion.identity));
            var ivory = Mat("IvoryUpholstery", new Color(.9f, .87f, .8f), .25f);
            var sage = Fabric("SageLinen", new Color(.5f, .58f, .46f));
            Rug(set, new Vector3(-34f, floor + .013f, 68.2f), 3.4f, 2.6f, rugCream, sage, gold);
            Sofa(set, boxes, new Vector3(-34f, floor, 69.5f), Vector3.back, 2.6f, .9f, ivory, sage, Walnut);
            CoffeeTable(set, boxes, new Vector3(-34f, floor, 68.05f), new Vector2(1.3f, .65f), marbleFloor);
            Bed(set, boxes, new Vector3(-40f, floor, 69.2f), Vector3.forward, 1.92f, 2.1f, ivory, sage, Fabric("OatThrow", new Color(.8f, .72f, .58f)));
            var wardrobe = Hide("Guest house wardrobe", new Vector3(-37.4f, floor, 70.2f), 270f, 1.05f, new Vector3(1.3f, 2.1f, 1.1f));
            set[whitePaint].Bevel(new Vector3(-37.4f, floor + 1.1f, 70.2f), new Vector3(.6f, 2.2f, 1.3f), Quaternion.identity, .02f);
            boxes.Add((new Vector3(-37.4f, floor + 1.1f, 70.2f), new Vector3(.6f, 2.2f, 1.3f), Quaternion.identity));
            GuestHouseExtras(set, boxes, floor);
            InteriorMarker(new Vector3(-34f, floor, 63.5f));
            guestSpawns.Add(new Vector3(-34.2f, floor + .08f, 65.5f));
            // On the bathroom's vanity (it used to hang over the bare floor), at the end away from the basin.
            Pickup("GuestHouse_Medkit", PickupItemType.Medkit, new Vector3(-40.55f, floor + .92f, 65.62f));
            DownSpotLight(house, "Guest house living light", new Vector3(-34.5f, wallTop - .15f, 66.5f), new Color(1f, .88f, .7f), 2f, 9f, 146f);
            DownSpotLight(house, "Guest house bedroom light", new Vector3(-39.8f, wallTop - .15f, 68.8f), new Color(1f, .88f, .7f), 1.4f, 7f, 144f);
            PointLight(house, "Guest house bounce", new Vector3(-35f, floor + 1.6f, 66f), new Color(1f, .88f, .7f), .38f, 8f);
            EmitHouse(walls, house, "Guest house walls");
            Emit(set, house, "Guest house");
            Colliders(house, "Guest house", boxes);
            house.gameObject.AddComponent<ProjectHollywood.Audio.IndoorShelter>();
        }
    }
}
#endif
