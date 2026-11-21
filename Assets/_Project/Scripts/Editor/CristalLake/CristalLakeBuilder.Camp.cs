#if UNITY_EDITOR
using System.Collections.Generic;
using ProjectHollywood.Editor.FreakwoodHills;
using ProjectHollywood.Gameplay;
using UnityEngine;
using UnityEngine.Rendering;
using L = ProjectHollywood.Gameplay.CristalLakeLayout;
using Box = System.ValueTuple<UnityEngine.Vector3, UnityEngine.Vector3, UnityEngine.Quaternion>;

namespace ProjectHollywood.Editor.CristalLake
{
    // The writing camp: four log cabin studios on the east green (each a house with back windows and a braced door, a mixing
    // desk, a couch, a vocal booth to hide in, gold records on every wall), the fire pit; the boathouse and its dock out over
    // the water (swim steps at the end); and the yacht anchored out on the lake, reached only by swimming.
    public static partial class CristalLakeBuilder
    {
        static void Cabins()
        {
            for (int i = 0; i < L.Cabins.Length; i++) Cabin(i);
            CampGreen();
        }

        static void Cabin(int index)
        {
            var (name, c) = L.Cabins[index];
            float x0 = L.CabinWest, x1 = L.CabinEast, z0 = c - L.CabinWidth * .5f, z1 = c + L.CabinWidth * .5f, floor = L.CabinFloor, top = L.CabinWallTop, t = .28f;
            var lot = Group(lots, "CL_Lot_Cabin_" + (index + 1));
            var house = Group(lot, "HOUSE");
            var set = new GeoSet(2.24f); var walls = new GeoSet(2.24f); var boxes = new List<Box>();
            float S(float y) => floor + y;
            var south = new[] { Geo.Opening.Square(3.5f, 4.6f, S(.95f), S(2.1f)) };
            var east = new[] { Geo.Opening.Square(1.2f, 2.2f, S(.95f), S(2.1f)), Geo.Opening.Square(4.8f, 5.8f, S(.95f), S(2.1f)) };
            var north = new[] { Geo.Opening.Square(5.6f, 6.7f, S(.95f), S(2.1f)) };
            var west = new[] { Geo.Opening.Square(.9f, 1.7f, S(1f), S(2f)), Geo.Opening.Square(2.8f, 4.2f, floor, S(2.25f)), Geo.Opening.Square(5.3f, 6.1f, S(1f), S(2f)) };
            LogWalls(walls, boxes, x0, z0, x1, z1, floor, top, t, south, east, north, west);
            LogCorners(set, x0, z0, x1, z1, floor, top);
            var fS = South(x0, z0); var fE = East(x1, z0); var fN = North(x1, z1); var fW = West(x0, z1);
            foreach (var o in south) Window(set, fS, o.u0, o.u1, o.sill, o.head, boxes, t, index % 2 == 0);
            foreach (var o in north) Window(set, fN, o.u0, o.u1, o.sill, o.head, boxes, t);
            Window(set, fW, west[0].u0, west[0].u1, west[0].sill, west[0].head, boxes, t, true);
            Window(set, fW, west[2].u0, west[2].u1, west[2].sill, west[2].head, boxes, t);
            var windowsRoot = Group(house, "WINDOWS"); int unit = 0;
            foreach (var o in east)
            {
                var g = new GeoSet(1f);
                Window(g, fE, o.u0, o.u1, o.sill, o.head, boxes, t);
                Emit(g, Group(Group(windowsRoot, "Window " + ++unit), "LOD0"), name + " back window " + unit);
            }
            Door(name + " door", fW.At(2.8f, floor, -.1f), Vector3.back, 1.4f, 2.2f, Vector3.right, "cabin" + (index + 1), Vector3.left);
            Floor(set, boxes, x0, z0, x1, z1, floor);
            Ceiling(set, boxes, x0 + t, z0 + t, x1 - t, z1 - t, top);
            float ridge = GableRoof(set, x0, z0, x1, z1, top + .02f, 34f, .7f, true, shingle, logWall);
            // The porch: a step, two posts, a lean-to over the door; the cabin's name on a board.
            set[deckBoards].RBox(new Vector3(x0 - .9f, floor * .5f, c), new Vector3(1.8f, floor, 3.2f));
            boxes.Add((new Vector3(x0 - .9f, floor * .5f, c), new Vector3(1.8f, floor, 3.2f), Quaternion.identity));
            foreach (int s in new[] { -1, 1 })
            {
                set[logEnd].RCylinder(new Vector3(x0 - 1.65f, floor, c + s * 1.45f), .1f, 2.55f, 7);
                boxes.Add((new Vector3(x0 - 1.65f, floor + 1.3f, c + s * 1.45f), new Vector3(.22f, 2.6f, .22f), Quaternion.identity));
            }
            ShingledPlane(set[shingle], new Vector3(x0 - 1.9f, S(2.55f), c - 1.8f), new Vector3(x0 - 1.9f, S(2.55f), c + 1.8f), new Vector3(x0, S(2.95f), c - 1.8f), new Vector3(x0, S(2.95f), c + 1.8f), new Vector3(-.3f, .95f, 0), index);
            RoofEdge(set, new Vector3(x0 - 1.9f, S(2.55f), c - 1.8f), new Vector3(x0 - 1.9f, S(2.55f), c + 1.8f), Vector3.left, .14f);
            foreach (int s in new[] { -1, 1 }) RoofEdge(set, new Vector3(x0 - 1.9f, S(2.55f), c + s * 1.8f), new Vector3(x0, S(2.95f), c + s * 1.8f), new Vector3(0f, 0f, s), .14f);
            set[ceilingWood].Quad(new Vector3(x0 - 1.9f, S(2.49f), c - 1.8f), new Vector3(x0 - 1.9f, S(2.49f), c + 1.8f), new Vector3(x0, S(2.89f), c + 1.8f), new Vector3(x0, S(2.89f), c - 1.8f), new Vector3(.3f, -.95f, 0));
            CabinExterior(set, boxes, index, x0, x1, z0, z1, c, floor, top, ridge);
            // Mount the cabin nameplate cleanly proud on the outer porch fascia so the porch post & roof never slice it in half.
            set[signBoard].RBox(new Vector3(x0 - 1.92f, S(2.58f), c), new Vector3(.06f, .42f, 2.75f));
            foreach (int sy in new[] { -1, 1 }) set[brass].RBox(new Vector3(x0 - 1.95f, S(2.58f) + sy * .205f, c), new Vector3(.025f, .02f, 2.78f));
            foreach (int sz in new[] { -1, 1 }) set[iron].RBox(new Vector3(x0 - 1.78f, S(2.58f), c + sz * .95f), new Vector3(.26f, .04f, .04f));
            SignText(house, name, new Vector3(x0 - 1.97f, S(2.58f), c), 90f, .042f, new Color(.94f, .84f, .6f));
            PointLight(house, name + " porch light", new Vector3(x0 - 1.15f, S(2.38f), c), new Color(1f, .82f, .54f), .72f, 6f);
            // Inside: the couch and the desk on the north wall, the vocal booth in the south-east corner, records all round.
            Sofa(set, boxes, new Vector3(84.4f, floor, z1 - t - .48f), Vector3.back, 2.2f, index % 2 == 0 ? leather : whiteLeather);
            MixingDesk(set, boxes, new Vector3(87.7f, floor, z1 - t - .82f), Vector3.back, 2.2f);
            var boothAt = new Vector3(89.95f, floor, z0 + 1.05f);
            Hide(name + " vocal booth", boothAt, 270f, 1.1f, new Vector3(1.3f, 2.1f, 1.3f));
            var foam = Mat("AcousticFoam", new Color(.08f, .08f, .09f), .05f);
            // Three padded walls and a lid; the open (glazed) front faces into the room (west).
            foreach (var (o, size) in new[] { (new Vector3(.62f, 1.2f, 0f), new Vector3(.06f, 2.3f, 1.3f)), (new Vector3(0f, 1.2f, .62f), new Vector3(1.3f, 2.3f, .06f)), (new Vector3(0f, 1.2f, -.62f), new Vector3(1.3f, 2.3f, .06f)), (new Vector3(0f, 2.32f, 0f), new Vector3(1.3f, .06f, 1.3f)) })
            {
                var p = boothAt + o;
                set[foam].RBox(p, size); boxes.Add((p, size, Quaternion.identity));
            }
            // Timber doorframe around the glazed booth front, red REC indicator, oak acoustic trim & warm interior studio lamp.
            set[Mat("BoothGlass", new Color(.4f, .5f, .55f, .3f), .95f)].RBox(boothAt + new Vector3(-.62f, 1.5f, 0f), new Vector3(.02f, 1f, 1.1f));
            foreach (int sz in new[] { -1, 1 }) set[walnutOr()].RBox(boothAt + new Vector3(-.62f, 1.18f, sz * .58f), new Vector3(.09f, 2.28f, .07f));
            set[walnutOr()].RBox(boothAt + new Vector3(-.62f, 2.3f, 0f), new Vector3(.09f, .09f, 1.24f));
            set[glowRed].RBox(boothAt + new Vector3(-.66f, 2.24f, 0f), new Vector3(.02f, .06f, .18f));
            set[planks].RBox(boothAt + new Vector3(-.66f, .5f, 0f), new Vector3(.04f, .96f, 1.12f));
            OffGrid(PointLight(house, name + " booth amber", boothAt + new Vector3(.05f, 1.85f, 0f), new Color(1f, .55f, .32f), .45f, 2.4f));
            RangerAndWestPropShapes.Append(set[blackPaint], CabinAndStudioPropShapes.VocalBoothStand(boothAt));
            RangerAndWestPropShapes.Append(set[steel], CabinAndStudioPropShapes.VocalBoothMic(boothAt));
            // (Clear of the south window at x 85.5..86.6.)
            foreach (var (k, x) in new[] { (0, 83.2f), (1, 84.6f), (2, 88f) }) Record(set, new Vector3(x, S(2.1f), z0 + t + .02f), Vector3.forward, (k + index) % 2 == 0, .48f);
            Record(set, new Vector3(x1 - t - .02f, S(2.1f), c), Vector3.left, index % 2 == 1, .6f);
            // Solid walnut + brass plaque backing the milestone wall title so lettering never floats raw across logs.
            set[signBoard].RBox(new Vector3(x1 - t - .015f, S(1.5f), c), new Vector3(.03f, .28f, 1.55f));
            foreach (int sy in new[] { -1, 1 }) set[brass].RBox(new Vector3(x1 - t - .01f, S(1.5f) + sy * .135f, c), new Vector3(.035f, .018f, 1.58f));
            SignText(house, index switch { 0 => "#1 SINGLE", 1 => "4X PLATINUM", 2 => "TAKE 47", _ => "WRITTEN BY: ?" }, new Vector3(x1 - t - .038f, S(1.5f), c), 90f, .026f, new Color(.95f, .85f, .55f));
            // Wrought-iron ceiling fixture housing the cabin's main light.
            set[iron].RCylinder(new Vector3(86.5f, top - .55f, c), .016f, .55f, 6);
            set[iron].RLathe(new Vector3(86.5f, top - .62f, c), new[] { new Vector2(.26f, -.02f), new Vector2(.2f, .05f), new Vector2(.06f, .12f) }, 14, false);
            PointLight(house, name + " lamp", new Vector3(86.5f, top - .74f, c), new Color(1f, .8f, .55f), 1.15f, 7.5f);
            InteriorMarker(new Vector3(84.2f, floor, c - 2f));
            guestSpawns.Add(new Vector3(86f, floor + .08f, c + .4f));
            if (index == 0) Pickup("Cabin_Medkit", PickupItemType.Medkit, new Vector3(83.3f, S(.06f), z0 + .6f));
            if (index == 2) Pickup("Cabin_Bat", PickupItemType.BaseballBat, new Vector3(83.3f, S(.06f), z1 - .6f));
            if (index == 3) Pickup("Cabin_Helmet", PickupItemType.Helmet, new Vector3(83.3f, S(.06f), z0 + .6f));
            CabinDressing(set, boxes, house, name, index, c);
            EmitHouse(walls, house, name + " walls");
            Emit(set, house, name);
            Colliders(house, name, boxes);
            house.gameObject.AddComponent<ProjectHollywood.Audio.IndoorShelter>();
            KeepClear(new L.Patch(x0 - 3f, z0 - 1.5f, x1 + 1.5f, z1 + 1.5f), 0f);
        }

        static void CampGreen()
        {
            var root = Group(campRoot, "The camp green");
            var set = new GeoSet(1.5f); var boxes = new List<Box>();
            var pit = L.FirePit;
            for (int i = 0; i < 14; i++)
            {
                float a = i / 14f * Mathf.PI * 2f;
                Rock(set[FireRingStone()], pit + new Vector3(Mathf.Cos(a) * 1.1f, .1f, Mathf.Sin(a) * 1.1f), new Vector3(.34f, .24f, .28f), i * 7 + 3);
            }
            boxes.Add((pit + Vector3.up * .2f, new Vector3(2.4f, .4f, 2.4f), Quaternion.identity));
            for (int i = 0; i < 4; i++) { float a = i * 47f * Mathf.Deg2Rad; Tube(set[logBark], pit + new Vector3(Mathf.Cos(a) * .55f, .12f, Mathf.Sin(a) * .55f), pit + new Vector3(-Mathf.Cos(a) * .22f, .34f, -Mathf.Sin(a) * .22f), .07f, 7); }
            set[Mat("AshBed", new Color(.08f, .07f, .07f), .08f)].RBlob(pit + Vector3.up * .07f, new Vector3(.62f, .07f, .62f), 2, 10);
            var embers = Mat("Embers", new Color(.85f, .28f, .06f), .2f, 0f, null, null, new Color(1.15f, .28f, .05f));
            set[embers].RBlob(pit + Vector3.up * .12f, new Vector3(.38f, .07f, .38f), 3, 7);
            for (int k = 0; k < 5; k++) { float a = k * 72f * Mathf.Deg2Rad; set[embers].RBlob(pit + new Vector3(Mathf.Cos(a) * .34f, .1f, Mathf.Sin(a) * .34f), new Vector3(.12f, .05f, .1f), 2, 5); }
            OffGrid(PointLight(root, "Fire pit glow", pit + Vector3.up * .8f, new Color(1f, .5f, .2f), 1.85f, 11f));
            // Log benches round the pit, Adirondack chairs, a flagpole flying the label's flag.
            foreach (float deg in new[] { 30f, 150f, 210f, 330f })
            {
                float a = deg * Mathf.Deg2Rad; var p = pit + new Vector3(Mathf.Cos(a) * 3.6f, 0f, Mathf.Sin(a) * 3.6f);
                var tangent = new Vector3(-Mathf.Sin(a), 0, Mathf.Cos(a));
                // Bark round the log, cut rings at the ends (the end-grain photo stretched along it read as planks).
                // (Polish: the ends were 9-sided pale discs on a 12-sided log; now 14 sides with the bark eased over a sawn rim.)
                Tube(set[logBark], p - tangent * 1.17f + Vector3.up * .25f, p + tangent * 1.17f + Vector3.up * .25f, .22f, 14, false);
                foreach (int s in new[] { -1, 1 })
                {
                    var end = p + tangent * (s * 1.17f) + Vector3.up * .25f; var dir = tangent * s;
                    AxisLathe(set[logBark], end, dir, new[] { new Vector2(.22f, 0f), new Vector2(.214f, .021f), new Vector2(.195f, .03f) }, 14);
                    EndGrain(set, end + dir * .03f, .195f, 14, dir);
                }
                set[planks].RBox(p + Vector3.up * .45f, new Vector3(.32f, .03f, 2.1f), Quaternion.LookRotation(tangent));
                boxes.Add((p + Vector3.up * .25f, new Vector3(2.4f, .5f, .45f), Quaternion.LookRotation(Vector3.Cross(tangent, Vector3.up))));
            }
            var flag = new Vector3(79.5f, 0f, -18f);
            set[steel].RCylinder(flag, .06f, 8f, 8);
            boxes.Add((flag + Vector3.up * 4f, new Vector3(.2f, 8f, .2f), Quaternion.identity));
            set[Mat("LabelFlag", new Color(.06f, .06f, .07f), .3f)].RBox(flag + new Vector3(0f, 7.3f, .9f), new Vector3(.02f, 1f, 1.7f));
            SignText(root, "CL", flag + new Vector3(.03f, 7.3f, .9f), 270f, .1f, new Color(.95f, .8f, .4f));
            SignText(root, "CL", flag + new Vector3(-.03f, 7.3f, .9f), 90f, .1f, new Color(.95f, .8f, .4f));
            YardMarker(new Vector3(74f, 0f, 6f)); YardMarker(new Vector3(78f, 0f, -26f)); YardMarker(new Vector3(74f, 0f, 28f));
            guestSpawns.Add(new Vector3(73.5f, .1f, -8f));
            CampGreenDressing(set, boxes);
            Emit(set, root, "Camp green");
            Colliders(root, "Camp green", boxes);
            KeepClear(pit, 5f); KeepClear(flag, 1.5f);
        }

        // ---------------------------------------------------------------- the boathouse and the dock

        static void Boathouse()
        {
            var b = L.Boathouse; float x0 = b.minX, x1 = b.maxX, z0 = b.minZ, z1 = b.maxZ, floor = L.BoathouseFloor, top = L.BoathouseWallTop, t = .26f;
            var root = Group(campRoot, "The boathouse");
            var set = new GeoSet(2.24f); var boxes = new List<Box>();
            float S(float y) => floor + y;
            var south = new[] { Geo.Opening.Square(3f, 4.4f, floor, S(2.25f)), Geo.Opening.Square(7f, 8.4f, S(.95f), S(2.1f)), Geo.Opening.Square(12.6f, 14f, floor, S(2.25f)), Geo.Opening.Square(15.6f, 16.8f, S(.95f), S(2.1f)) };
            var east = new[] { Geo.Opening.Square(2.6f, 3.8f, S(.95f), S(2.1f)) };
            var north = new[] { Geo.Opening.Square(2f, 3.2f, S(.95f), S(2.1f)), Geo.Opening.Square(7.4f, 10.6f, floor, S(2.6f)), Geo.Opening.Square(14.8f, 16f, S(.95f), S(2.1f)) };
            var west = new[] { Geo.Opening.Square(2.6f, 3.8f, S(.95f), S(2.1f)) };
            var walls = new GeoSet(2.24f);
            LogWalls(walls, boxes, x0, z0, x1, z1, floor, top, t, south, east, north, west);
            LogCorners(set, x0, z0, x1, z1, floor, top);
            var fS = South(x0, z0); var fE = East(x1, z0); var fN = North(x1, z1); var fW = West(x0, z1);
            Window(set, fS, 7f, 8.4f, S(.95f), S(2.1f), boxes, t, true); Window(set, fS, 15.6f, 16.8f, S(.95f), S(2.1f), boxes, t);
            Window(set, fE, 2.6f, 3.8f, S(.95f), S(2.1f), boxes, t); Window(set, fW, 2.6f, 3.8f, S(.95f), S(2.1f), boxes, t);
            Window(set, fN, 2f, 3.2f, S(.95f), S(2.1f), boxes, t); Window(set, fN, 14.8f, 16f, S(.95f), S(2.1f), boxes, t);
            Door("Boathouse west door", fS.At(3f, floor, -.1f), Vector3.right, 1.4f, 2.2f, Vector3.forward, "boathouse_west", Vector3.back);
            Door("Boathouse east door", fS.At(12.6f, floor, -.1f), Vector3.right, 1.4f, 2.2f, Vector3.forward, "boathouse_east", Vector3.back);
            Floor(set, boxes, x0, z0, x1, z1, floor);
            Ceiling(set, boxes, x0 + t, z0 + t, x1 - t, z1 - t, top);
            float ridge = GableRoof(set, x0, z0, x1, z1, top + .02f, 30f, .8f, true, shingle, logWall);
            // Canoes hung from the beams, life jackets on pegs, a workbench, a life-jacket locker to hide in.
            var canoe = BoatCoating("CanoeRed", new Color(.45f, .08f, .06f));
            foreach (float x in new[] { -6f, -3.5f, 5.5f })
            {
                SmallHull(set, canoe, CanoeLining(), new Vector3(x, top - .85f, (z0 + z1) * .5f), Vector3.forward, 4.8f, .85f, .38f, false);
                foreach (int s in new[] { -1, 1 }) Tube(set[Mat("GuyRope", new Color(.8f, .78f, .7f), .2f)], new Vector3(x, top - .4f, (z0 + z1) * .5f + s * 1.6f), new Vector3(x, top, (z0 + z1) * .5f + s * 1.6f), .012f, 4, false);
            }
            // Sculpted orange buoyancy PFDs along the solid south-west log bay on a brass-hooked oak peg rail (clear of window & locker).
            var jacket = Mat("LifeJacket", new Color(.94f, .34f, .05f), .38f);
            set[planks].Bevel(new Vector3(-8.71f, S(1.88f), -48.6f), new Vector3(.045f, .1f, 1.95f), Quaternion.identity, .008f);
            for (int i = 0; i < 4; i++)
            {
                float jz = -49.32f + i * .48f;
                set[brass].RCylinder(new Vector3(-8.70f, S(1.88f), jz), .022f, .025f, 8);
                Tube(set[iron], new Vector3(-8.69f, S(1.88f), jz), new Vector3(-8.61f, S(1.93f), jz), .011f, 5);
                // Back float panel + twin chest float panels leaving a real U-neck collar cutout + curved shoulder straps over hook.
                set[jacket].Soft(new Vector3(-8.68f, S(1.53f), jz), new Vector3(.055f, .44f, .39f), Quaternion.identity, .024f);
                set[jacket].Soft(new Vector3(-8.62f, S(1.42f), jz), new Vector3(.075f, .22f, .41f), Quaternion.identity, .028f);
                foreach (int sz in new[] { -1, 1 })
                {
                    set[jacket].Soft(new Vector3(-8.615f, S(1.63f), jz + sz * .115f), new Vector3(.08f, .23f, .165f), Quaternion.identity, .03f);
                    set[jacket].Soft(new Vector3(-8.635f, S(1.81f), jz + sz * .11f), new Vector3(.05f, .16f, .095f), Quaternion.Euler(0f, 0f, 8f), .018f);
                }
                set[jacket].Soft(new Vector3(-8.62f, S(1.89f), jz), new Vector3(.06f, .055f, .24f), Quaternion.identity, .016f);
                // Center zip seam and twin dark nylon webbing waist straps + brass buckle clasps.
                set[blackPaint].RBox(new Vector3(-8.578f, S(1.51f), jz), new Vector3(.01f, .38f, .018f));
                foreach (float sy in new[] { 1.38f, 1.5f })
                {
                    set[blackPaint].RBox(new Vector3(-8.612f, S(sy), jz), new Vector3(.088f, .03f, .425f));
                    set[brass].RBox(new Vector3(-8.566f, S(sy), jz), new Vector3(.016f, .042f, .052f));
                }
            }
            Counter(set, boxes, new Vector3(8.45f, S(0), -49.6f), new Vector3(8.45f, S(0), -46.7f), .62f, planks, logWall);
            Hide("Boathouse life-jacket locker", new Vector3(-8.25f, floor, -45.2f), 90f, 1.05f, new Vector3(1.2f, 2.1f, 1.1f));
            set[steel].Bevel(new Vector3(-8.4f, S(1.05f), -45.2f), new Vector3(.6f, 2.1f, 1.1f), Quaternion.identity, .02f);
            boxes.Add((new Vector3(-8.4f, S(1.05f), -45.2f), new Vector3(.6f, 2.1f, 1.1f), Quaternion.identity));
            set[signBoard].RBox(new Vector3(0f, top + .06f, z0 - .87f), new Vector3(3.15f, .56f, .06f));
            foreach (int sy in new[] { -1, 1 }) set[brass].RBox(new Vector3(0f, top + .06f + sy * .275f, z0 - .89f), new Vector3(3.18f, .03f, .04f));
            SignText(root, "BOATHOUSE", new Vector3(0f, top + .06f, z0 - .92f), 0f, .068f, new Color(.94f, .86f, .64f));
            // Lake-side dock boat-slip framing, matching brass-trimmed BOATHOUSE placard on outer eave fascia, and twin lanterns lighting the dock entry.
            foreach (int sx in new[] { -1, 1 }) set[planks].RBox(new Vector3(sx * 1.66f, floor + 1.3f, z1 - .08f), new Vector3(.14f, 2.6f, .34f));
            set[planks].RBox(new Vector3(0f, S(2.68f), z1 - .08f), new Vector3(3.5f, .18f, .36f));
            set[signBoard].RBox(new Vector3(0f, top + .06f, z1 + .87f), new Vector3(3.15f, .56f, .06f));
            foreach (int sy in new[] { -1, 1 }) set[brass].RBox(new Vector3(0f, top + .06f + sy * .275f, z1 + .89f), new Vector3(3.18f, .03f, .04f));
            SignText(root, "BOATHOUSE", new Vector3(0f, top + .06f, z1 + .92f), 180f, .068f, new Color(.94f, .86f, .64f));
            foreach (float sx in new[] { -1, 1 }) WallLantern(set, North(x1, z1), (x1 - 0f) + sx * 2.25f, S(2.35f));
            PointLight(root, "Boathouse lake slip light - Wall lantern glow", new Vector3(0f, S(2.55f), z1 + 1.05f), new Color(1f, .82f, .54f), 1.35f, 8.5f);
            // Physical barn-pendant overhead fixture inside the boathouse + exterior wall sconce lighting the east kayak rack.
            Tube(set[iron], new Vector3(0f, top, -46.8f), new Vector3(0f, top - .38f, -46.8f), .012f, 5);
            set[iron].RLathe(new Vector3(0f, top - .44f, -46.8f), new[] { new Vector2(.24f, 0f), new Vector2(.08f, .08f), new Vector2(.04f, .11f) }, 12, false, true);
            Bulb(set, glowWarm, new Vector3(0f, top - .44f, -46.8f), 1.25f);
            PointLight(root, "Boathouse light", new Vector3(0f, top - .65f, -46.8f), new Color(1f, .82f, .58f), 1.75f, 10.5f);
            PointLight(root, "Boathouse door lamp - Wall lantern glow", new Vector3(0f, top + .1f, z0 - .8f), new Color(1f, .8f, .5f), 1.15f, 7.5f);
            WallLantern(set, South(x0, z0), -x0, S(2.34f));
            WallLantern(set, fE, 3.25f, S(2.35f));
            PointLight(root, "Boathouse kayak rack light - Wall lantern glow", new Vector3(x1 + 1.05f, S(2.3f), (z0 + z1) * .5f), new Color(1f, .82f, .54f), 1.15f, 7.5f);
            InteriorMarker(new Vector3(-2.5f, floor, -48.6f));
            guestSpawns.Add(new Vector3(-6.5f, floor + .08f, -47.5f));
            Pickup("Boathouse_CookingOil", PickupItemType.CookingOil, new Vector3(8.45f, S(.98f), -48.2f));
            BoathouseDressing(set, boxes, root, ridge);
            Emit(walls, root, "Boathouse walls");
            Emit(set, root, "Boathouse");
            Colliders(root, "Boathouse", boxes);
            root.gameObject.AddComponent<ProjectHollywood.Audio.IndoorShelter>();
            KeepClear(new L.Patch(x0 - 2f, z0 - 2.5f, x1 + 2f, z1), 0f);
            Dock();
        }

        static void Dock()
        {
            var root = Group(campRoot, "The dock");
            var set = new GeoSet(2f); var boxes = new List<Box>();
            float y = L.DockY;
            foreach (var p in new[] { L.DockWalk, L.DockHead })
            {
                for (float z = p.minZ; z < p.maxZ - .01f; z += .32f)
                    set[wetPlanks].RBox(new Vector3((p.minX + p.maxX) * .5f, y - .04f, z + .15f), new Vector3(p.maxX - p.minX, .08f, .29f));
                set[logEnd].RBox(new Vector3((p.minX + p.maxX) * .5f, y - .2f, p.minZ + .1f), new Vector3(p.maxX - p.minX, .22f, .12f));
                boxes.Add((new Vector3((p.minX + p.maxX) * .5f, y - .2f, (p.minZ + p.maxZ) * .5f), new Vector3(p.maxX - p.minX, .4f, p.maxZ - p.minZ), Quaternion.identity));
                for (float x = p.minX + .15f; x <= p.maxX; x += Mathf.Max(.5f, p.maxX - p.minX - .3f))
                    for (float z = p.minZ + .3f; z <= p.maxZ; z += 2.4f)
                        set[logEnd].RCylinder(new Vector3(x, L.LakeDeep, z), .14f, y + .35f - L.LakeDeep, 7);
            }
            // Swim steps down off the end of the dock (east), so swimmers can climb back out.
            var steps = new[] { .07f, -.16f, -.39f };
            for (int i = 0; i < steps.Length; i++)
            {
                float x = L.DockHead.maxX + .2f + i * .4f;
                var c = new Vector3(x, (steps[i] - 1.6f) * .5f, -25.25f);
                var size = new Vector3(.4f, steps[i] + 1.6f, 2.4f);
                set[wetPlanks].RBox(new Vector3(x, steps[i] - .03f, -25.25f), new Vector3(.4f, .06f, 2.4f));
                boxes.Add((c, size, Quaternion.identity));
            }
            foreach (int s in new[] { -1, 1 }) Tube(set[steel], new Vector3(L.DockHead.maxX + .1f, y + .9f, -25.25f + s * 1.25f), new Vector3(L.DockHead.maxX + 1.1f, -.4f, -25.25f + s * 1.25f), .025f, 6);
            // Bollards, a lantern on a post at the end, a coil of rope, the rowboat drifting loose.
            foreach (var p in new[] { new Vector3(-6f, y, -23.8f), new Vector3(6f, y, -23.8f), new Vector3(-1.3f, y, -35f) })
                set[iron].RLathe(p, new[] { new Vector2(.12f, 0), new Vector2(.09f, .2f), new Vector2(.15f, .28f), new Vector2(.15f, .32f) }, 10);
            var lamp = new Vector3(-6.2f, y, -26.8f);
            set[logEnd].RCylinder(lamp, .08f, 2.3f, 7);
            HangingLantern(set, lamp + Vector3.up * 2.82f, lanternGlow);
            boxes.Add((lamp + Vector3.up * 1.15f, new Vector3(.2f, 2.3f, .2f), Quaternion.identity));
            OffGrid(PointLight(root, "Dock lantern - Wall lantern glow", lamp + Vector3.up * 2.3f, new Color(1f, .78f, .48f), 1.5f, 10f));
            var boat = new Vector3(9.5f, L.WaterY - .05f, -18f);
            var br = Quaternion.Euler(0, 63f, 0);
            SmallHull(set, BoatCoating("RowboatGreen", new Color(.12f, .2f, .16f)), planks, boat + Vector3.down * .12f, br * Vector3.forward, 3.8f, 1.35f, .5f, true);
            BoatThwart(set[planks], boat + Vector3.down * .12f, br * Vector3.forward, 3.8f, 1.35f, .5f, true, .5f);
            Tube(set[planks], boat + br * new Vector3(-.5f, .45f, .4f), boat + br * new Vector3(-1.7f, .1f, 1.4f), .03f, 5);
            DockDressing(set, boxes, root);
            Emit(set, root, "Dock");
            Colliders(root, "Dock", boxes);
            YardMarker(new Vector3(0f, y, -31f));
        }

        // ---------------------------------------------------------------- the yacht

        // Along (x) from the stern (-17) to the bow (+17), across (z): the hull's half beam at each section and the sheer.
        static readonly (float along, float half, float sheer)[] Hull =
        {
            (-17f, 4f, 2.1f), (-12f, 4.2f, 2.2f), (-2f, 4.2f, 2.25f), (6f, 3.9f, 2.4f), (11f, 3f, 2.65f), (15f, 1.4f, 2.9f), (17f, .06f, 3.05f),
        };

        static void Yacht()
        {
            PrepareYachtMaps();
            var root = Group(lakeRoot, "The yacht (LIQUID ASSETS)");
            var set = new GeoSet(2f); var boxes = new List<Box>();
            Vector3 Y(float along, float y, float across) => L.OnYacht(along, y, across);
            Vector3 H(float along, float y, float across) => YachtHullPoint(along, y, across);
            float deck = L.YachtDeck, keel = -1.6f;
            var hullWhite = YachtPbr("YachtHull", new Color(.78f, .8f, .79f), "MarineCoating");
            var yachtChrome = YachtPbr("YachtStainless", new Color(.65f, .68f, .71f), "Stainless", .78f);
            var yachtTeak = YachtPbr("YachtTeak", new Color(.74f, .76f, .77f), "YachtTeak");
            var yachtLeather = Flint(Mat("YachtIvoryLeather", new Color(.78f, .78f, .75f), .3f), "AIGenLeather001", albedo: false, tiling: 6f, normalScale: .1f, contrast: .2f, occlusion: .1f);
            var yachtFabric = Flint(Mat("YachtNavyFabric", new Color(.12f, .18f, .24f), .15f), "Fabric076", albedo: false, tiling: 5f, normalScale: .25f, contrast: .5f);
            var yachtRug = Flint(Mat("YachtWovenRug", new Color(.11f, .16f, .2f), .12f), "Fabric076", albedo: false, tiling: 3.5f, normalScale: .4f, contrast: .5f);
            var yachtCounter = YachtPbr("YachtBarTop", new Color(.73f, .73f, .68f), "MarineCoating", .85f);
            var waterline = Mat("YachtWaterline", new Color(.16f, .2f, .22f), .65f, 0f, null, null, new Color(.16f, .23f, .24f));
            var gasket = Mat("YachtGasket", new Color(.018f, .023f, .027f), .28f);
            // The topsides in deep gloss graphite under a white superstructure: the moon and the pink glow run along it.
            var hullDark = YachtPbr("YachtHullGraphite", new Color(.105f, .135f, .17f), "MarineCoating");
            var portlight = Mat("YachtPortlight", new Color(.32f, .23f, .14f), .88f, 0f, null, null, new Color(.28f, .17f, .075f));
            var portlightDim = Mat("YachtPortlightDim", new Color(.22f, .17f, .1f), .88f, 0f, null, null, new Color(.13f, .075f, .03f));
            var portlightGlass = YachtGlass("YachtPortlightGlass", .2f);
            var boot = YachtPbr("YachtBootTop", new Color(.025f, .035f, .042f), "MarineCoating", .45f);
            var bootStripe = YachtPbr("YachtBootStripe", new Color(.36f, .4f, .42f), "MarineCoating", .75f);
            // The hull, lofted through stations every half metre: a soft bilge, topsides flaring a little to the sheer, the stem
            // raking up out of the water at the bow; a black boot top, a pink glow at the waterline, a chrome rub rail, the long
            // band of hull windows, the deck inside the bulwarks.
            var tint = Mat("YachtTint", new Color(.03f, .03f, .05f), .95f);
            var windscreen = YachtGlass("YachtWindscreen", .38f);
            var stations = new List<float>();
            for (float a = -17f; a < 16.99f; a += .5f) stations.Add(a);
            stations.Add(-14.9f); stations.Sort(); // exact landing edge of the seven 30 cm treads
            stations.Add(17f);
            float HalfSmooth(float along) => YachtHalf(along);
            float SheerSmooth(float along) => HullCurve(along, false);
            // The forefoot stays below the waterline, including the last station: no inverted bilge at the stem.
            float KeelAt(float along) => YachtKeel(along);
            foreach (int s in new[] { -1, 1 })
            {
                var lower = new List<Vector3[]>(); var upper = new List<Vector3[]>();
                var band = new List<Vector3[]>(); var aboveBand = new List<Vector3[]>();
                foreach (float a in stations)
                {
                    float h = HalfSmooth(a), sh0 = SheerSmooth(a), k = KeelAt(a), wl = L.WaterY + .25f;
                    lower.Add(new[] { H(a, k, 0f), H(a, Mathf.Lerp(k, wl, .25f), s * h * .55f), H(a, Mathf.Lerp(k, wl, .6f), s * h * .86f), YachtHullSurface(a, YachtStripeBottom, s) });
                    band.Add(new[] { YachtHullSurface(a, YachtStripeBottom, s), YachtHullSurface(a, YachtStripeTop, s) });
                    aboveBand.Add(new[] { YachtHullSurface(a, YachtStripeTop, s), H(a, wl, s * h * .97f) });
                    var row = new Vector3[13];
                    for (int j = 0; j <= 12; j++) row[j] = YachtHullSurface(a, Mathf.Lerp(wl, sh0, j / 12f), s);
                    upper.Add(row);
                }
                set[boot].Loft(lower, Y(0f, .3f, 0f));
                set[bootStripe].Loft(band, Y(0f, .3f, 0f));
                set[boot].Loft(aboveBand, Y(0f, .3f, 0f));
                set[hullDark].Loft(upper, Y(0f, .3f, 0f));
                for (int i = 0; i + 1 < stations.Count; i++)
                {
                    float a = stations[i], b = stations[i + 1];
                    float ha = HalfSmooth(a) * 1.02f, hb = HalfSmooth(b) * 1.02f, sa = SheerSmooth(a), sb = SheerSmooth(b);
                    float ia = YachtInsideBeam(ha), ib = YachtInsideBeam(hb);
                    var n = new Vector3(0, 0, s);
                    // Inside the bulwark, its cap, the deck, the rub rail, the boot glow.
                    YachtSkinPanel(set[hullWhite], H(a, deck, s * ia), H(b, deck, s * ib), H(b, sb, s * ib), H(a, sa, s * ia), -n);
                    set[yachtTeak].Quad(H(a, sa + .015f, s * (ha + .02f)), H(b, sb + .015f, s * (hb + .02f)), H(b, sb + .015f, s * ib), H(a, sa + .015f, s * ia), Vector3.up);
                    if (s > 0)
                    {
                        // Keep the real stairwell open above the treads; the former full-width deck covered it.
                        if (b <= -14.9f + .001f)
                            foreach (int side in new[] { -1, 1 })
                                set[yachtTeak].Quad(H(a, deck, side), H(b, deck, side), H(b, deck, side * ib), H(a, deck, side * ia), Vector3.up);
                        else set[yachtTeak].Quad(H(a, deck, -ia), H(b, deck, -ib), H(b, deck, ib), H(a, deck, ia), Vector3.up);
                    }
                    Tube(set[yachtChrome], H(a, sa - .08f, s * (ha + .03f)), H(b, sb - .08f, s * (hb + .03f)), .035f, 8, false);
                    // Lit portlights along the guest deck: a long tinted pane every other station, a lit one inside each.
                    if (a >= -10f && b <= 7.5f && Mathf.RoundToInt((a + 17f) * 2f) % 3 == 0)
                    {
                        // Follow the flared topside at BOTH window heights; a constant z buried the upper edge in the hull.
                        float b2 = a + 1.1f;
                        float ya0 = Mathf.Lerp(L.WaterY + .25f, sa, .44f), ya1 = Mathf.Lerp(L.WaterY + .25f, sa, .62f);
                        float yb0 = Mathf.Lerp(L.WaterY + .25f, SheerSmooth(b2), .44f), yb1 = Mathf.Lerp(L.WaterY + .25f, SheerSmooth(b2), .62f);
                        float hA0 = YachtBeamAtHeight(a, ya0) + .028f, hB0 = YachtBeamAtHeight(b2, yb0) + .028f;
                        float hA1 = YachtBeamAtHeight(a, ya1) + .028f, hB1 = YachtBeamAtHeight(b2, yb1) + .028f;
                        set[gasket].Quad(Y(a - .04f, ya0 - .04f, s * (hA0 - .01f)), Y(b2 + .04f, yb0 - .04f, s * (hB0 - .01f)), Y(b2 + .04f, yb1 + .04f, s * (hB1 - .01f)), Y(a - .04f, ya1 + .04f, s * (hA1 - .01f)), n);
                        int cabin = Mathf.RoundToInt((a + 9.5f) / 1.5f);
                        var cabinMaterial = cabin % 5 == 3 ? tint : cabin % 3 == 1 ? portlightDim : portlight;
                        set[cabinMaterial].Quad(Y(a, ya0, s * hA0), Y(b2, yb0, s * hB0), Y(b2, yb1, s * hB1), Y(a, ya1, s * hA1), n);
                        set[portlightGlass].Quad(Y(a, ya0, s * (hA0 + .004f)), Y(b2, yb0, s * (hB0 + .004f)), Y(b2, yb1, s * (hB1 + .004f)), Y(a, ya1, s * (hA1 + .004f)), n);
                        // Stainless hull portlight centre mullion & eyebrow drip rail.
                        float am = (a + b2) * .5f, ym0 = (ya0 + yb0) * .5f, ym1 = (ya1 + yb1) * .5f, hm0 = (hA0 + hB0) * .5f + .008f, hm1 = (hA1 + hB1) * .5f + .008f;
                        Tube(set[yachtChrome], Y(am, ym0, s * hm0), Y(am, ym1, s * hm1), .016f, 5, false);
                        Tube(set[yachtChrome], Y(a - .02f, ya1 + .02f, s * (hA1 + .01f)), Y(b2 + .02f, yb1 + .02f, s * (hB1 + .01f)), .015f, 5, false);
                    }
                    // Stanchions and a chrome rail above the bulwark.
                    if (Mathf.RoundToInt((a + 17f) * 2f) % 3 == 0 && a < 16.5f) Tube(set[yachtChrome], Y(a, sa, s * (ha - .07f)), Y(a, sa + .38f, s * (ha - .07f)), .02f, 8, false);
                    if (a < 16.5f) Tube(set[yachtChrome], Y(a, sa + .38f, s * (ha - .07f)), Y(b, sb + .38f, s * (hb - .07f)), .022f, 8, false);
                }
            }
            YachtStem(set, hullDark, boot, bootStripe);
            YachtHullLettering(root);
            YachtGroundTackle(set, boxes, yachtChrome, iron, gasket, deck);
            // The transom (two halves round the stairs' opening) and the swim platform.
            // (Polish 2026-11-08: the halves were flat slabs whose bottom corners ran straight out to the keel's depth, a plate
            // hanging out below where the hull curves up. Now each traces the hull's own section at the stern, the same points the
            // hull loft uses, out from the stairs' opening; the panel under the opening follows the bottom to the keel.)
            {
                float sa = -17f, th = HalfSmooth(sa), tsh = SheerSmooth(sa), tk = KeelAt(sa), twl = L.WaterY + .25f;
                var section = new List<Vector2> { new Vector2(0f, tk), new Vector2(th * .55f, Mathf.Lerp(tk, twl, .25f)), new Vector2(th * .86f, Mathf.Lerp(tk, twl, .6f)) };
                for (int j = 0; j <= 12; j++) { float sy = Mathf.Lerp(twl, tsh, j / 12f); section.Add(new Vector2(YachtBeamAtHeight(sa, sy), sy)); }
                float gapY = Mathf.Lerp(section[0].y, section[1].y, 1f / section[1].x);   // the bottom where the opening's edge meets it
                foreach (int s in new[] { -1, 1 })
                {
                    var pts = new List<Vector3> { Y(sa, gapY, s * 1f) };
                    for (int k = 1; k < section.Count; k++) pts.Add(Y(sa, section[k].y, s * section[k].x));
                    pts.Add(Y(sa, tsh, s * 1f));
                    set[hullDark].Poly(Vector3.left, pts);
                }
                set[hullDark].Poly(Vector3.left, new List<Vector3> { Y(sa, tk, 0f), Y(sa, gapY, 1f), Y(sa, L.YachtPlatform, 1f), Y(sa, L.YachtPlatform, -1f), Y(sa, gapY, -1f) });
            }
            // The transom's white cap along the top, a chrome strip under it, the underwater lights glowing pink under the stern.
            foreach (int s in new[] { -1, 1 })
            {
                set[hullWhite].Bevel(Y(-17.02f, 2.04f, s * 2.51f), new Vector3(.14f, .16f, 3.02f), Quaternion.identity, .04f);
                // The outer hull face is one-sided; the aft deck also needs the transom's inner liner.
                set[hullWhite].Quad(Y(-16.94f, deck, s), Y(-16.94f, deck, s * 4.02f),
                    Y(-16.94f, 2.1f, s * 4.02f), Y(-16.94f, 2.1f, s), Vector3.right);
            }
            Tube(set[yachtChrome], Y(-17.06f, 1.88f, -3.95f), Y(-17.06f, 1.88f, -1.05f), .025f, 5);
            Tube(set[yachtChrome], Y(-17.06f, 1.88f, 1.05f), Y(-17.06f, 1.88f, 3.95f), .025f, 5);
            foreach (float z in new[] { -3.1f, -1.9f, 1.9f, 3.1f })
                set[waterline].Bevel(Y(-17.03f, L.WaterY - .12f, z), new Vector3(.04f, .16f, .4f), Quaternion.identity, .015f);
            SignText(root, "LIQUID ASSETS", Y(-17.085f, 1.65f, 2.6f), 90f, .047f, new Color(.85f, .7f, .35f));
            SignText(root, "CRISTAL LAKE", Y(-17.085f, 1.45f, 2.6f), 90f, .022f, new Color(.57f, .61f, .63f));
            // A teak swim platform with rounded corners on a graphite shelf, chrome cleats at its corners.
            // (Polish 2026-11-08: a square-cornered block; now the teak and the shelf under it sweep round at the aft corners, and
            // a chrome boarding ladder folds down into the water at the back, where swimmers come aboard.)
            set[yachtTeak].RSlab(Y(0f, L.YachtPlatform - .14f, 0f), Vector3.right, Vector3.forward, Vector3.up, .14f, YachtPlatformOutline(-19.4f, 3.6f, 1f));
            set[hullDark].RSlab(Y(0f, L.YachtPlatform - .3f, 0f), Vector3.right, Vector3.forward, Vector3.up, .16f, YachtPlatformOutline(-19.32f, 3.52f, .95f));
            YachtPlatformCollision(boxes);
            YachtPlatformFinish(set, yachtChrome, gasket);
            YachtBoardingLadder(set, yachtChrome, gasket);
            foreach (int s in new[] { -1, 1 })
            {
                // The slot the stairs climb through: white walls each side and a chrome handrail up the flight.
                set[hullWhite].Quad(Y(-17f, L.YachtPlatform, s * 1f), Y(-17f + .3f * 7, L.YachtPlatform, s * 1f), Y(-17f + .3f * 7, deck, s * 1f), Y(-17f, deck, s * 1f), new Vector3(0f, 0f, -s));
                Tube(set[yachtChrome], Y(-17.1f, L.YachtPlatform + .95f, s * .93f), Y(-17f + .3f * 7, deck + .95f, s * .93f), .022f, 10);
                foreach (float a in new[] { -17.1f, -17f + .3f * 7 })
                    Tube(set[yachtChrome], Y(a, (a < -17f ? L.YachtPlatform : deck) + .02f, s * .93f), Y(a, (a < -17f ? L.YachtPlatform : deck) + .95f, s * .93f), .02f, 10, false);
            }
            // Stairs up from the platform to the aft deck through the transom.
            const int risers = 7; float rise = (deck - L.YachtPlatform) / risers;
            for (int k = 1; k <= risers; k++)
            {
                float stepTop = L.YachtPlatform + rise * k, a0 = -17f + .3f * (k - 1), a1 = a0 + .3f;
                var c = Y((a0 + a1) * .5f, (stepTop + keel) * .5f, 0f);
                var size = new Vector3(.3f, stepTop - keel, 2f);
                set[yachtTeak].RBox(Y((a0 + a1) * .5f, stepTop - .03f, 0f), new Vector3(.3f, .06f, 2f));
                set[hullWhite].RBox(Y(a0 + .01f, stepTop - rise * .5f, 0f), new Vector3(.02f, rise, 2f));
                boxes.Add((c, size, Quaternion.identity));
            }
            float stairEnd = -17f + .3f * risers;
            // Hull collision under the deck, in spans that follow the taper; beside the stairs to the transom.
            void Solid(float a0, float a1, float half, float z0 = float.NaN, float z1 = float.NaN)
            {
                float lo = float.IsNaN(z0) ? -half : z0, hi = float.IsNaN(z1) ? half : z1;
                float x0 = YachtDeckAlong(a0), x1 = YachtDeckAlong(a1);
                boxes.Add((Y((x0 + x1) * .5f, (deck + keel) * .5f, (lo + hi) * .5f), new Vector3(x1 - x0, deck - keel, hi - lo), Quaternion.identity));
            }
            // The deck in 1 m slices, each as wide as the hull's narrower end (the bow tapers; a rectangle left holes at the rails).
            float HalfAt(float along)
            {
                for (int k = 0; k + 1 < Hull.Length; k++)
                    if (along <= Hull[k + 1].along) return Mathf.Lerp(Hull[k].half, Hull[k + 1].half, Mathf.InverseLerp(Hull[k].along, Hull[k + 1].along, along));
                return Hull[Hull.Length - 1].half;
            }
            for (float a0 = stairEnd; a0 < 9f; a0 += 1f)
            {
                float a1 = Mathf.Min(a0 + 1f, 9f);
                Solid(a0, a1, Mathf.Max(.3f, Mathf.Min(HalfAt(a0), HalfAt(a1)) - .02f));
            }
            for (float a0 = 9f; a0 < 16.999f;)
            {
                float a1 = Mathf.Min(a0 + (a0 < 16.5f ? .5f : .25f), 17f);
                float half = Mathf.Max(.02f, Mathf.Min(YachtInsideBeam(HalfSmooth(a0) * 1.02f), YachtInsideBeam(HalfSmooth(a1) * 1.02f)) - .015f);
                Solid(a0, a1, half); a0 = a1;
            }
            Solid(-17f, stairEnd, 4f, 1f, 4f); Solid(-17f, stairEnd, 4f, -4f, -1f);
            // Bulwark collision along each side and across the transom either side of the stairs.
            var wallStations = new List<float>();
            foreach (var h in Hull) if (h.along < 9f) wallStations.Add(h.along);
            for (float a = 9; a < 17; a += .5f) wallStations.Add(a);
            wallStations.Add(17);
            for (int i = 0; i + 1 < wallStations.Count; i++)
            {
                float a = wallStations[i], b = wallStations[i + 1];
                foreach (int s in new[] { -1, 1 })
                {
                    var pa = H(a, deck, s * Mathf.Max(.02f, YachtInsideBeam(HalfSmooth(a) * 1.02f) - .02f)) + Vector3.up * .55f;
                    var pb = H(b, deck, s * Mathf.Max(.02f, YachtInsideBeam(HalfSmooth(b) * 1.02f) - .02f)) + Vector3.up * .55f;
                    var d = pb - pa; d.y = 0;
                    boxes.Add(((pa + pb) * .5f, new Vector3(.16f, 1.1f, d.magnitude + .1f), Quaternion.LookRotation(d.normalized)));
                }
            }
            foreach (int s in new[] { -1, 1 }) boxes.Add((Y(-16.95f, deck + .55f, s * 2.5f), new Vector3(.12f, 1.1f, 3f), Quaternion.identity));
            // The salon: transparent framed glass, an open aft door, sofas and a bar; the sky lounge and flybridge over it.
            float sa0 = -8f, sa1 = 5f, sh = 2.55f, roof = deck + 2.45f;
            var salonGlass = YachtGlass();
            // Raked glazing with a white header and forward wedge. Real cabin lights illuminate the furniture behind it;
            // there is no luminous flat backing sheet hiding the interior.
            foreach (int s in new[] { -1, 1 })
            {
                var n = new Vector3(0, 0, s);
                float wy0 = deck + .8f, wy1 = roof - .3f, wa0 = sa0 + .3f, wa1 = sa1 - .3f, rake = 1.1f;
                List<Vector3> Window(float z) => new List<Vector3> { Y(wa0, wy0, z), Y(wa1, wy0, z), Y(wa1 - rake, wy1, z), Y(wa0, wy1, z) };
                set[salonGlass].Poly(n, Window(s * (sh + .006f)));
                set[hullWhite].RBox(Y((sa0 + sa1) * .5f, deck + .4f, s * sh), new Vector3(sa1 - sa0, .8f, .1f));
                // The white header band under the roof, and the wedge of bodywork ahead of the raked front edge.
                set[hullWhite].RBox(Y((sa0 + sa1) * .5f, (wy1 + roof) * .5f, s * sh), new Vector3(sa1 - sa0, roof - wy1, .1f));
                set[hullWhite].Poly(n, new List<Vector3> { Y(wa1, wy0, s * (sh + .05f)), Y(sa1, wy0, s * (sh + .05f)), Y(sa1, wy1, s * (sh + .05f)), Y(wa1 - rake, wy1, s * (sh + .05f)) });
                set[hullWhite].Poly(-n, new List<Vector3> { Y(wa1, wy0, s * (sh - .05f)), Y(sa1, wy0, s * (sh - .05f)), Y(sa1, wy1, s * (sh - .05f)), Y(wa1 - rake, wy1, s * (sh - .05f)) });
                set[hullWhite].Poly(n, new List<Vector3> { Y(sa0, wy0, s * (sh + .05f)), Y(wa0, wy0, s * (sh + .05f)), Y(wa0, wy1, s * (sh + .05f)), Y(sa0, wy1, s * (sh + .05f)) });
                // A chrome strip along the window's foot, the line a motor yacht's eye follows.
                Tube(set[yachtChrome], Y(wa0, wy0 + .01f, s * (sh + .06f)), Y(wa1, wy0 + .01f, s * (sh + .06f)), .018f, 5);
                boxes.Add((Y((sa0 + sa1) * .5f, (deck + roof) * .5f, s * sh), new Vector3(sa1 - sa0, roof - deck, .12f), Quaternion.identity));
            }
            // The windscreen has a low knee wall behind it, rather than a solid wall through its upper half.
            set[hullWhite].RBox(Y(sa1, deck + .41f, 0f), new Vector3(.12f, .82f, sh * 2f));
            boxes.Add((Y(sa1, (deck + roof) * .5f, 0f), new Vector3(.12f, roof - deck, sh * 2f), Quaternion.identity));
            // The salon's inside finish: walnut wainscot and bulkhead with a chrome cap rail, frames dividing the long tinted
            // windows, a cream leather headliner under the roof (it was all bare white fibreglass).
            var walnutPanel = walnutOr();
            var headliner = Flint(Mat("YachtHeadliner", new Color(.8f, .8f, .77f), .15f), "AIGenLeather001", albedo: false, tiling: 6f, normalScale: .07f, contrast: .15f, occlusion: .1f);
            foreach (int s in new[] { -1, 1 })
            {
                set[walnutPanel].RBox(Y((sa0 + sa1) * .5f, deck + .41f, s * (sh - .075f)), new Vector3(sa1 - sa0 - .25f, .8f, .03f));
                set[yachtChrome].RBox(Y((sa0 + sa1) * .5f, deck + .82f, s * (sh - .08f)), new Vector3(sa1 - sa0 - .25f, .025f, .05f));
                for (int k = 0; k <= 6; k++)
                    set[yachtChrome].RBox(Y(sa0 + .3f + k * (sa1 - sa0 - .6f) / 6f, (deck + .8f + roof - .25f) * .5f, s * (sh - .045f)), new Vector3(.05f, roof - .25f - deck - .8f, .03f));
            }
            set[walnutPanel].RBox(Y(sa1 - .075f, deck + .41f, 0f), new Vector3(.03f, .8f, sh * 2f - .2f));
            set[headliner].Quad(Y(sa0, roof - .195f, -(sh - .06f)), Y(sa1, roof - .195f, -(sh - .06f)), Y(sa1, roof - .195f, sh - .06f), Y(sa0, roof - .195f, sh - .06f), Vector3.down);
            foreach (int s in new[] { -1, 1 })
            {
                float z0 = s * 1.005f, z1 = s * 2.555f;
                set[salonGlass].Quad(Y(sa0, deck + .15f, z0), Y(sa0, deck + .15f, z1), Y(sa0, roof - .28f, z1), Y(sa0, roof - .28f, z0), Vector3.left);
                set[hullWhite].Bevel(Y(sa0, deck + .075f, s * 1.78f), new Vector3(.1f, .15f, 1.55f), Quaternion.identity, .02f);
                set[gasket].Bevel(Y(sa0 - .025f, (deck + roof - .28f) * .5f, s * 1.02f), new Vector3(.065f, roof - deck - .28f, .05f), Quaternion.identity, .014f);
                boxes.Add((Y(sa0, (deck + roof) * .5f, s * 1.78f), new Vector3(.12f, roof - deck, 1.55f), Quaternion.identity));
            }
            set[hullWhite].Bevel(Y(sa0, roof - .235f, 0), new Vector3(.14f, .09f, sh * 2f), Quaternion.identity, .025f);
            // The salon's roof with a rounded front, its raked windscreen; the sky lounge on top (white below, tinted glass
            // wrapping round above, raked at the front); the hardtop on raked posts, the radar arch, the masthead light.
            RoundedSlab(set[hullWhite], Y(0f, roof, 0f), sa0 - .6f, sa1 + .5f, sh + .3f, 1.4f, .18f);
            boxes.Add((Y((sa0 + sa1) * .5f, roof + .1f, 0f), new Vector3(sa1 - sa0 + 1f, .2f, sh * 2f + .6f), Quaternion.identity));
            foreach (int s in new[] { -1, 1 })
            {
                set[windscreen].Quad(Y(sa1 - .05f, deck + .82f, s * (sh - .1f)), Y(sa1 + .75f, deck + .82f, s * (sh - .35f)), Y(sa1 - .2f, roof - .02f, s * (sh - .05f)), Y(sa1 - .35f, roof - .02f, s * (sh - .05f)), new Vector3(.5f, .2f, s).normalized);
                set[hullWhite].Quad(Y(sa1, deck, s * sh), Y(sa1 + .75f, deck, s * (sh - .35f)), Y(sa1 + .75f, deck + .82f, s * (sh - .35f)), Y(sa1, deck + .82f, s * sh), new Vector3(.4f, 0f, s));
            }
            YachtFrontGlazing(set, windscreen, gasket, sa1, deck, roof, sh);
            set[hullWhite].Quad(Y(sa1 + .75f, deck + .82f, -(sh - .35f)), Y(sa1 + .75f, deck + .82f, sh - .35f), Y(sa1 + .75f, deck, sh - .35f), Y(sa1 + .75f, deck, -(sh - .35f)), Vector3.right);
            float ly0 = roof + .18f, ly1 = roof + 1.65f;
            YachtFlybridgeCoaming(set[hullWhite], Y(0f, ly0, 0f));
            // The upper lounge uses the same reflective, transparent glazing.
            YachtUpperGlazing(set[salonGlass], Y(0f, ly0 + .55f, 0f), ly1 - ly0 - .55f);
            YachtFlybridge(set, hullWhite, yachtChrome, yachtTeak, yachtLeather, gasket, ly0, ly1);
            float top = ly1 + 1.25f;
            foreach (int s in new[] { -1, 1 })
            {
                Tube(set[yachtChrome], Y(-4.1f, ly0 + .14f, s * 2.1f), Y(-3.7f, top, s * 2.05f), .045f, 10);
                Tube(set[yachtChrome], Y(.4f, ly0 + .14f, s * 2.1f), Y(1.1f, top, s * 2.05f), .045f, 10);
                // The radar arch: a leg each side raking aft from the sky lounge to the crossbar.
                // Each leg a streamlined fairing, an oval long fore-and-aft tapering as it climbs (it was a thin round pole).
                {
                    Vector3 l0 = Y(-2.6f, ly0 + .14f, s * 2f), l1 = Y(-3.3f, top + 1.1f, s * 1.3f);
                    var rows = new List<Vector3[]>();
                    for (int k = 0; k <= 6; k++)
                    {
                        float tt = k / 6f, la = Mathf.Lerp(.42f, .2f, tt), wa = Mathf.Lerp(.11f, .08f, tt); var c = Vector3.Lerp(l0, l1, tt);
                        var ring = new Vector3[11];
                        for (int j = 0; j <= 10; j++) { float an = j / 10f * Mathf.PI * 2f; ring[j] = c + new Vector3(Mathf.Cos(an) * la, 0f, Mathf.Sin(an) * wa); }
                        rows.Add(ring);
                    }
                    set[hullWhite].Loft(rows, Vector3.Lerp(l0, l1, .5f));
                }
            }
            // The existing stepped hardtop is one continuous shell, without intersecting internal slab faces.
            YachtHardtop(set[hullWhite], Y(0f, top, 0f));
            foreach (float a in new[] { -3f, -.6f }) foreach (int s in new[] { -1, 1 }) set[glowWarm].FaceDisc(Y(a, top - .167f, s * 1.2f), .05f, 10, Vector3.down);
            Tube(set[hullWhite], Y(-3.3f, top + 1.1f, -1.3f), Y(-3.3f, top + 1.1f, 1.3f), .13f, 8);
            set[hullWhite].RLathe(Y(-3.3f, top + 1.2f, 0f), new[] { new Vector2(.42f, 0f), new Vector2(.45f, .12f), new Vector2(.3f, .3f), new Vector2(0f, .36f) }, 12);
            foreach (int s in new[] { -1, 1 })
            {
                set[yachtChrome].RCylinder(Y(-3.3f, top + 1.2f, s * 1f), .025f, .14f, 10);
                Tube(set[hullWhite], Y(-3.3f, top + 1.34f, s * 1f), Y(-3.48f, top + 2.6f, s * 1.08f), .009f, 8);
            }
            set[glowWarm].RBox(Y(-3.3f, top + 2.45f, 1f), Vector3.one * .1f);
            Sofa(set, boxes, Y(-2.5f, deck, 2.03f), Vector3.back, 3.4f, yachtLeather, rounded: true);
            Sofa(set, boxes, Y(-2.5f, deck, -2.03f), Vector3.forward, 3.4f, yachtLeather, rounded: true);
            YachtSofaDetails(set, Y(-2.5f, deck, 2.03f), Vector3.back, 3.4f, yachtLeather, yachtFabric);
            YachtSofaDetails(set, Y(-2.5f, deck, -2.03f), Vector3.forward, 3.4f, yachtLeather, yachtFabric);
            Counter(set, boxes, Y(4.3f, deck, -1.7f), Y(4.3f, deck, 1.7f), .6f, yachtCounter, blackPaint);
            YachtCabinetDetails(set, yachtChrome, deck);
            { var ra = Y(-5f, deck, -1.6f); var rb = Y(1f, deck, 1.6f); set.FramedRug(ra.x, ra.z, rb.x, rb.z, deck, yachtRug, Mat("YachtRugBorder", new Color(.78f, .74f, .66f), .08f)); }
            // The aft deck: a curved settee round a table, champagne on ice; a sunpad on the foredeck.
            Sofa(set, boxes, Y(-13.5f, deck, 3.2f), Vector3.back, 3f, yachtLeather, rounded: true);
            YachtSofaDetails(set, Y(-13.5f, deck, 3.2f), Vector3.back, 3f, yachtLeather, yachtFabric);
            YachtAftTable(set, boxes, Y(-13.3f, deck, 1.75f), yachtCounter, yachtChrome, gasket);
            // Low enough to step up on: the bow beyond it must stay walkable.
            YachtSunpad(set, yachtLeather, deck);
            boxes.Add((Y(9f, deck + .14f, 0f), new Vector3(3f, .28f, 3.4f), Quaternion.identity));
            // The yacht runs on its own generator: Diddy's power cut leaves it lit out on the water.
            foreach (float a in new[] { -5.5f, -1f, 3f })
            {
                var lamp = OffGrid(PointLight(root, "Yacht warm cabin downlight", Y(a, roof - .25f, 0f), new Color(1f, .87f, .73f), .85f, 4.6f));
                lamp.type = LightType.Spot; lamp.spotAngle = 115f; lamp.innerSpotAngle = 80f;
                lamp.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            }
            OffGrid(PointLight(root, "Yacht soft cabin bounce", Y(-1.5f, deck + 1.1f, 0f), new Color(1f, .96f, .9f), .55f, 5.5f));
            OffGrid(PointLight(root, "Yacht aft deck light", Y(-12f, deck + 2.2f, 0f), new Color(1f, .87f, .74f), .6f, 7f));
            OffGrid(PointLight(root, "Yacht flybridge ceiling light", Y(-1.5f, top - .35f, 0f), new Color(1f, .8f, .61f), .65f, 3.6f));
            YachtFittings(set, root, hullDark, yachtChrome, gasket, deck, roof);
            YachtCourtesyLights(set, root, gasket, hullWhite, deck);
            YachtNavigationHardware(set, yachtChrome, gasket, roof);
            Emit(set, root, "Yacht");
            Colliders(root, "Yacht", boxes);
            YachtReflection(root);
        }
    }
}
#endif
