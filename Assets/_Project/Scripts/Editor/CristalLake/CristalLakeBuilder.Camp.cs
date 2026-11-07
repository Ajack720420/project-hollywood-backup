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
            set[deckBoards].Box(new Vector3(x0 - .9f, floor * .5f, c), new Vector3(1.8f, floor, 3.2f));
            boxes.Add((new Vector3(x0 - .9f, floor * .5f, c), new Vector3(1.8f, floor, 3.2f), Quaternion.identity));
            foreach (int s in new[] { -1, 1 })
            {
                set[logEnd].Cylinder(new Vector3(x0 - 1.65f, floor, c + s * 1.45f), .1f, 2.55f, 7);
                boxes.Add((new Vector3(x0 - 1.65f, floor + 1.3f, c + s * 1.45f), new Vector3(.22f, 2.6f, .22f), Quaternion.identity));
            }
            ShingledPlane(set[shingle], new Vector3(x0 - 1.9f, S(2.55f), c - 1.8f), new Vector3(x0 - 1.9f, S(2.55f), c + 1.8f), new Vector3(x0, S(2.95f), c - 1.8f), new Vector3(x0, S(2.95f), c + 1.8f), new Vector3(-.3f, .95f, 0), index);
            set[ceilingWood].Quad(new Vector3(x0 - 1.9f, S(2.49f), c - 1.8f), new Vector3(x0 - 1.9f, S(2.49f), c + 1.8f), new Vector3(x0, S(2.89f), c + 1.8f), new Vector3(x0, S(2.89f), c - 1.8f), new Vector3(.3f, -.95f, 0));
            CabinExterior(set, boxes, index, x0, x1, z0, z1, c, floor, top, ridge);
            set[signBoard].Box(new Vector3(x0 - .05f, S(2.62f), c), new Vector3(.06f, .42f, 2.6f));
            SignText(house, name, new Vector3(x0 - .1f, S(2.62f), c), 270f, .045f, new Color(.92f, .82f, .58f));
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
                set[foam].Box(p, size); boxes.Add((p, size, Quaternion.identity));
            }
            set[Mat("BoothGlass", new Color(.4f, .5f, .55f, .3f), .95f)].Box(boothAt + new Vector3(-.62f, 1.5f, 0f), new Vector3(.02f, 1f, 1.1f));
            set[blackPaint].Cylinder(boothAt + Vector3.up * .05f, .02f, 1.5f, 5);
            set[steel].Box(boothAt + Vector3.up * 1.56f, new Vector3(.06f, .14f, .06f));
            // (Clear of the south window at x 85.5..86.6.)
            foreach (var (k, x) in new[] { (0, 83.2f), (1, 84.6f), (2, 88f) }) Record(set, new Vector3(x, S(2.1f), z0 + t + .02f), Vector3.forward, (k + index) % 2 == 0, .48f);
            Record(set, new Vector3(x1 - t - .02f, S(2.1f), c), Vector3.left, index % 2 == 1, .6f);
            SignText(house, index switch { 0 => "#1 SINGLE", 1 => "4X PLATINUM", 2 => "TAKE 47", _ => "WRITTEN BY: ?" }, new Vector3(x1 - t - .03f, S(1.5f), c), 90f, .03f, new Color(.95f, .85f, .55f));
            PointLight(house, name + " lamp", new Vector3(86.5f, top - .5f, c), new Color(1f, .8f, .55f), 1.1f, 7f);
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
                Rock(set[fieldStone], pit + new Vector3(Mathf.Cos(a) * 1.1f, .1f, Mathf.Sin(a) * 1.1f), new Vector3(.34f, .24f, .28f), i * 7 + 3);
            }
            boxes.Add((pit + Vector3.up * .2f, new Vector3(2.4f, .4f, 2.4f), Quaternion.identity));
            for (int i = 0; i < 4; i++) { float a = i * 47f * Mathf.Deg2Rad; Tube(set[logEnd], pit + new Vector3(Mathf.Cos(a) * .55f, .12f, Mathf.Sin(a) * .55f), pit + new Vector3(-Mathf.Cos(a) * .2f, .32f, -Mathf.Sin(a) * .2f), .07f, 6); }
            set[Mat("Embers", new Color(1f, .45f, .15f), .2f, 0f, null, null, new Color(3f, 1f, .25f))].Blob(pit + Vector3.up * .12f, new Vector3(.6f, .12f, .6f), 3, 7);
            OffGrid(PointLight(root, "Fire pit glow", pit + Vector3.up * .8f, new Color(1f, .5f, .2f), 2.4f, 11f));
            // Log benches round the pit, Adirondack chairs, a flagpole flying the label's flag.
            foreach (float deg in new[] { 30f, 150f, 210f, 330f })
            {
                float a = deg * Mathf.Deg2Rad; var p = pit + new Vector3(Mathf.Cos(a) * 3.6f, 0f, Mathf.Sin(a) * 3.6f);
                var tangent = new Vector3(-Mathf.Sin(a), 0, Mathf.Cos(a));
                // Bark round the log, cut rings at the ends (the end-grain photo stretched along it read as planks).
                Tube(set[bark], p - tangent * 1.2f + Vector3.up * .25f, p + tangent * 1.2f + Vector3.up * .25f, .22f, 9, false);
                foreach (int s in new[] { -1, 1 }) set[Mat("StumpRings", new Color(.55f, .42f, .3f), .15f)].Disc(p + tangent * (s * 1.2f) + Vector3.up * .25f, .22f, 9, tangent * s);
                set[planks].Box(p + Vector3.up * .45f, new Vector3(.32f, .03f, 2.1f), Quaternion.LookRotation(tangent));
                boxes.Add((p + Vector3.up * .25f, new Vector3(2.4f, .5f, .45f), Quaternion.LookRotation(Vector3.Cross(tangent, Vector3.up))));
            }
            var flag = new Vector3(79.5f, 0f, -18f);
            set[steel].Cylinder(flag, .06f, 8f, 8);
            boxes.Add((flag + Vector3.up * 4f, new Vector3(.2f, 8f, .2f), Quaternion.identity));
            set[Mat("LabelFlag", new Color(.06f, .06f, .07f), .3f)].Box(flag + new Vector3(0f, 7.3f, .9f), new Vector3(.02f, 1f, 1.7f));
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
            var canoe = Mat("CanoeRed", new Color(.45f, .08f, .06f), .5f);
            foreach (float x in new[] { -6f, -3.5f, 5.5f })
            {
                SmallHull(set, canoe, Mat("CanoeInside", new Color(.62f, .5f, .36f), .3f), new Vector3(x, top - .85f, (z0 + z1) * .5f), Vector3.forward, 4.8f, .85f, .38f, false);
                foreach (int s in new[] { -1, 1 }) Tube(set[Mat("GuyRope", new Color(.8f, .78f, .7f), .2f)], new Vector3(x, top - .4f, (z0 + z1) * .5f + s * 1.6f), new Vector3(x, top, (z0 + z1) * .5f + s * 1.6f), .012f, 4, false);
            }
            var jacket = Mat("LifeJacket", new Color(.95f, .35f, .05f), .35f);
            for (int i = 0; i < 6; i++) set[jacket].Bevel(new Vector3(-8.65f, S(1.5f), -49f + i * .65f), new Vector3(.12f, .55f, .45f), Quaternion.identity, .04f);
            Counter(set, boxes, new Vector3(8.45f, S(0), -49.6f), new Vector3(8.45f, S(0), -46.7f), .62f, planks, logWall);
            Hide("Boathouse life-jacket locker", new Vector3(-8.25f, floor, -45.2f), 90f, 1.05f, new Vector3(1.2f, 2.1f, 1.1f));
            set[steel].Bevel(new Vector3(-8.4f, S(1.05f), -45.2f), new Vector3(.6f, 2.1f, 1.1f), Quaternion.identity, .02f);
            boxes.Add((new Vector3(-8.4f, S(1.05f), -45.2f), new Vector3(.6f, 2.1f, 1.1f), Quaternion.identity));
            SignText(root, "BOATHOUSE", new Vector3(0f, top + .6f, z0 - .12f), 180f, .07f, new Color(.9f, .82f, .6f));
            set[signBoard].Box(new Vector3(0f, top + .6f, z0 - .06f), new Vector3(3f, .6f, .06f));
            PointLight(root, "Boathouse light", new Vector3(0f, top - .6f, -46.8f), new Color(1f, .82f, .58f), 1.2f, 8f);
            PointLight(root, "Boathouse door lamp - Wall lantern glow", new Vector3(0f, S(2.5f), z0 - .6f), new Color(1f, .8f, .5f), 1f, 7f);
            set[glowWarm].Box(new Vector3(0f, S(2.5f), z0 - .2f), new Vector3(.2f, .2f, .2f));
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
                    set[wetPlanks].Box(new Vector3((p.minX + p.maxX) * .5f, y - .04f, z + .15f), new Vector3(p.maxX - p.minX, .08f, .29f));
                set[logEnd].Box(new Vector3((p.minX + p.maxX) * .5f, y - .2f, p.minZ + .1f), new Vector3(p.maxX - p.minX, .22f, .12f));
                boxes.Add((new Vector3((p.minX + p.maxX) * .5f, y - .2f, (p.minZ + p.maxZ) * .5f), new Vector3(p.maxX - p.minX, .4f, p.maxZ - p.minZ), Quaternion.identity));
                for (float x = p.minX + .15f; x <= p.maxX; x += Mathf.Max(.5f, p.maxX - p.minX - .3f))
                    for (float z = p.minZ + .3f; z <= p.maxZ; z += 2.4f)
                        set[logEnd].Cylinder(new Vector3(x, L.LakeDeep, z), .14f, y + .35f - L.LakeDeep, 7);
            }
            // Swim steps down off the end of the dock (east), so swimmers can climb back out.
            var steps = new[] { .07f, -.16f, -.39f };
            for (int i = 0; i < steps.Length; i++)
            {
                float x = L.DockHead.maxX + .2f + i * .4f;
                var c = new Vector3(x, (steps[i] - 1.6f) * .5f, -25.25f);
                var size = new Vector3(.4f, steps[i] + 1.6f, 2.4f);
                set[wetPlanks].Box(new Vector3(x, steps[i] - .03f, -25.25f), new Vector3(.4f, .06f, 2.4f));
                boxes.Add((c, size, Quaternion.identity));
            }
            foreach (int s in new[] { -1, 1 }) Tube(set[steel], new Vector3(L.DockHead.maxX + .1f, y + .9f, -25.25f + s * 1.25f), new Vector3(L.DockHead.maxX + 1.1f, -.4f, -25.25f + s * 1.25f), .025f, 6);
            // Bollards, a lantern on a post at the end, a coil of rope, the rowboat drifting loose.
            foreach (var p in new[] { new Vector3(-6f, y, -23.8f), new Vector3(6f, y, -23.8f), new Vector3(-1.3f, y, -35f) })
                set[iron].Lathe(p, new[] { new Vector2(.12f, 0), new Vector2(.09f, .2f), new Vector2(.15f, .28f), new Vector2(.15f, .32f) }, 10);
            var lamp = new Vector3(-6.2f, y, -26.8f);
            set[logEnd].Cylinder(lamp, .08f, 2.3f, 7);
            set[lanternGlow].Box(lamp + Vector3.up * 2.4f, new Vector3(.24f, .3f, .24f));
            set[iron].Box(lamp + Vector3.up * 2.6f, new Vector3(.32f, .06f, .32f));
            boxes.Add((lamp + Vector3.up * 1.15f, new Vector3(.2f, 2.3f, .2f), Quaternion.identity));
            OffGrid(PointLight(root, "Dock lantern - Wall lantern glow", lamp + Vector3.up * 2.3f, new Color(1f, .78f, .48f), 1.5f, 10f));
            var boat = new Vector3(9.5f, L.WaterY - .05f, -18f);
            var br = Quaternion.Euler(0, 63f, 0);
            SmallHull(set, Mat("RowboatGreen", new Color(.12f, .2f, .16f), .4f), planks, boat + Vector3.down * .12f, br * Vector3.forward, 3.8f, 1.35f, .5f, true);
            set[planks].Box(boat + Vector3.up * .42f, new Vector3(1.1f, .05f, .3f), br);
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
            var root = Group(lakeRoot, "The yacht (LIQUID ASSETS)");
            var set = new GeoSet(2f); var boxes = new List<Box>();
            Vector3 Y(float along, float y, float across) => L.OnYacht(along, y, across);
            float deck = L.YachtDeck, keel = -1.6f;
            var hullWhite = Mat("YachtHull", new Color(.84f, .84f, .83f), .82f, .1f);
            // The topsides in deep gloss graphite under a white superstructure: the moon and the pink glow run along it.
            var hullDark = Mat("YachtHullGraphite", new Color(.19f, .21f, .26f), .88f, .3f);
            var portlight = Mat("YachtPortlight", new Color(1f, .74f, .5f), .9f, 0f, null, null, new Color(.95f, .5f, .2f));
            var boot = Mat("YachtBootTop", new Color(.05f, .05f, .06f), .7f);
            // The hull, lofted through stations every half metre: a soft bilge, topsides flaring a little to the sheer, the stem
            // raking up out of the water at the bow; a black boot top, a pink glow at the waterline, a chrome rub rail, the long
            // band of hull windows, the deck inside the bulwarks.
            var tint = Mat("YachtTint", new Color(.03f, .03f, .05f), .95f);
            var stations = new List<float>();
            for (float a = -17f; a < 16.99f; a += .5f) stations.Add(a);
            stations.Add(17f);
            float HalfSmooth(float along) => Mathf.Max(.04f, HullCurve(along, true));
            float SheerSmooth(float along) => HullCurve(along, false);
            float KeelAt(float along) => along < 9f ? keel : Mathf.Lerp(keel, .2f, Mathf.Pow((along - 9f) / 8f, 1.6f));
            foreach (int s in new[] { -1, 1 })
            {
                var lower = new List<Vector3[]>(); var upper = new List<Vector3[]>();
                foreach (float a in stations)
                {
                    float h = HalfSmooth(a), sh0 = SheerSmooth(a), k = KeelAt(a), wl = L.WaterY + .25f;
                    lower.Add(new[] { Y(a, k, 0f), Y(a, Mathf.Lerp(k, wl, .25f), s * h * .55f), Y(a, Mathf.Lerp(k, wl, .6f), s * h * .86f), Y(a, wl, s * h * .97f) });
                    upper.Add(new[] { Y(a, wl, s * h * .97f), Y(a, Mathf.Lerp(wl, sh0, .5f), s * h * 1f), Y(a, sh0, s * h * 1.02f) });
                }
                set[boot].Loft(lower, Y(0f, .3f, 0f));
                set[hullDark].Loft(upper, Y(0f, .3f, 0f));
                for (int i = 0; i + 1 < stations.Count; i++)
                {
                    float a = stations[i], b = stations[i + 1];
                    float ha = HalfSmooth(a) * 1.02f, hb = HalfSmooth(b) * 1.02f, sa = SheerSmooth(a), sb = SheerSmooth(b);
                    var n = new Vector3(0, 0, s);
                    // Inside the bulwark, its cap, the deck, the rub rail, the boot glow.
                    set[hullWhite].Quad(Y(a, deck, s * (ha - .15f)), Y(b, deck, s * (hb - .15f)), Y(b, sb, s * (hb - .15f)), Y(a, sa, s * (ha - .15f)), -n);
                    set[deckPlanks].Quad(Y(a, sa + .015f, s * (ha + .02f)), Y(b, sb + .015f, s * (hb + .02f)), Y(b, sb + .015f, s * (hb - .15f)), Y(a, sa + .015f, s * (ha - .15f)), Vector3.up);
                    if (s > 0) set[deckPlanks].Quad(Y(a, deck, -(ha - .15f)), Y(b, deck, -(hb - .15f)), Y(b, deck, hb - .15f), Y(a, deck, ha - .15f), Vector3.up);
                    Tube(set[chrome()], Y(a, sa - .08f, s * (ha + .03f)), Y(b, sb - .08f, s * (hb + .03f)), .04f, 5, false);
                    float wa = HalfSmooth(a) * .97f + .012f, wb = HalfSmooth(b) * .97f + .012f;
                    set[glowPink].Quad(Y(a, L.WaterY + .08f, s * wa), Y(b, L.WaterY + .08f, s * wb), Y(b, L.WaterY + .15f, s * wb), Y(a, L.WaterY + .15f, s * wa), n);
                    // Lit portlights along the guest deck: a long tinted pane every other station, a lit one inside each.
                    if (a >= -10f && b <= 7.5f && Mathf.RoundToInt((a + 17f) * 2f) % 3 == 0)
                    {
                        float b2 = a + 1.1f, hA = HalfSmooth(a) + .016f, hB = HalfSmooth(b2) + .016f;
                        float ya0 = Mathf.Lerp(L.WaterY + .25f, sa, .44f), ya1 = Mathf.Lerp(L.WaterY + .25f, sa, .62f);
                        float yb0 = Mathf.Lerp(L.WaterY + .25f, SheerSmooth(b2), .44f), yb1 = Mathf.Lerp(L.WaterY + .25f, SheerSmooth(b2), .62f);
                        set[chrome()].Quad(Y(a - .04f, ya0 - .04f, s * (hA - .004f)), Y(b2 + .04f, yb0 - .04f, s * (hB - .004f)), Y(b2 + .04f, yb1 + .04f, s * (hB - .004f)), Y(a - .04f, ya1 + .04f, s * (hA - .004f)), n);
                        set[(Mathf.RoundToInt(a * 2f) % 5 == 0) ? tint : portlight].Quad(Y(a, ya0, s * hA), Y(b2, yb0, s * hB), Y(b2, yb1, s * hB), Y(a, ya1, s * hA), n);
                    }
                    // Stanchions and a chrome rail above the bulwark.
                    if (Mathf.RoundToInt((a + 17f) * 2f) % 3 == 0 && a < 16.5f) Tube(set[chrome()], Y(a, sa, s * (ha - .07f)), Y(a, sa + .38f, s * (ha - .07f)), .02f, 4, false);
                    if (a < 16.5f) Tube(set[chrome()], Y(a, sa + .38f, s * (ha - .07f)), Y(b, sb + .38f, s * (hb - .07f)), .022f, 4, false);
                }
            }
            // The name on the bows, the anchor chain running out ahead into the water.
            foreach (int s in new[] { -1, 1 }) SignText(root, "LIQUID ASSETS", Y(12.5f, SheerSmooth(12.5f) - .45f, s * (HalfSmooth(12.5f) + .03f)), s > 0 ? 180f : 0f, .035f, new Color(.85f, .7f, .35f));
            {
                var from = Y(16.6f, SheerSmooth(16.6f) - .25f, 0f); var to = Y(20f, L.WaterY, 0f);
                for (int k = 0; k < 14; k++)
                {
                    var p = Vector3.Lerp(from, to, k / 14f) + Vector3.down * Mathf.Sin(k / 14f * Mathf.PI) * .25f;
                    var q = Vector3.Lerp(from, to, (k + .8f) / 14f) + Vector3.down * Mathf.Sin((k + .8f) / 14f * Mathf.PI) * .25f;
                    Tube(set[iron], p, q, k % 2 == 0 ? .035f : .025f, 4, false);
                }
            }
            // The transom (two halves round the stairs' opening) and the swim platform.
            foreach (int s in new[] { -1, 1 })
                set[hullDark].Quad(Y(-17f, keel, s * 1f), Y(-17f, keel, s * 3.2f), Y(-17f, 2.1f, s * 4f), Y(-17f, 2.1f, s * 1f), Vector3.left);
            set[hullDark].Quad(Y(-17f, keel, -1f), Y(-17f, keel, 1f), Y(-17f, L.YachtPlatform, 1f), Y(-17f, L.YachtPlatform, -1f), Vector3.left);
            // The transom's white cap along the top, a chrome strip under it, the underwater lights glowing pink under the stern.
            foreach (int s in new[] { -1, 1 }) set[hullWhite].Bevel(Y(-17.02f, 2.04f, s * 2.51f), new Vector3(.14f, .16f, 3.02f), Quaternion.identity, .04f);
            Tube(set[chrome()], Y(-17.06f, 1.88f, -3.95f), Y(-17.06f, 1.88f, -1.05f), .025f, 5);
            Tube(set[chrome()], Y(-17.06f, 1.88f, 1.05f), Y(-17.06f, 1.88f, 3.95f), .025f, 5);
            foreach (float z in new[] { -3.1f, -1.9f, 1.9f, 3.1f })
                set[glowPink].Bevel(Y(-17.03f, L.WaterY - .12f, z), new Vector3(.04f, .16f, .4f), Quaternion.identity, .015f);
            SignText(root, "LIQUID ASSETS", Y(-17.03f, 1.2f, 2.6f), 270f, .05f, new Color(.85f, .7f, .35f));
            SignText(root, "LIQUID ASSETS", Y(-17.03f, 1.2f, -2.6f), 270f, .05f, new Color(.85f, .7f, .35f));
            var platform = new Box(Y(-18.2f, L.YachtPlatform - .15f, 0f), new Vector3(2.4f, .3f, 7.2f), Quaternion.identity);
            // A teak swim platform with rounded corners on a graphite shelf, chrome cleats at its corners.
            set[deckPlanks].Bevel(platform.Item1 + Vector3.up * .08f, new Vector3(2.4f, .14f, 7.2f), Quaternion.identity, .06f);
            set[hullDark].Bevel(platform.Item1 - Vector3.up * .07f, new Vector3(2.3f, .16f, 7.1f), Quaternion.identity, .05f);
            boxes.Add(platform);
            foreach (int s in new[] { -1, 1 })
            {
                set[chrome()].Bevel(Y(-19.15f, L.YachtPlatform + .03f, s * 3.2f), new Vector3(.08f, .06f, .26f), Quaternion.identity, .02f);
                // The slot the stairs climb through: white walls each side and a chrome handrail up the flight.
                set[hullWhite].Quad(Y(-17f, L.YachtPlatform, s * 1f), Y(-17f + .3f * 7, L.YachtPlatform, s * 1f), Y(-17f + .3f * 7, deck, s * 1f), Y(-17f, deck, s * 1f), new Vector3(0f, 0f, -s));
                Tube(set[chrome()], Y(-17.1f, L.YachtPlatform + .95f, s * .93f), Y(-17f + .3f * 7, deck + .95f, s * .93f), .022f, 6);
                foreach (float a in new[] { -17.1f, -17f + .3f * 7 })
                    Tube(set[chrome()], Y(a, (a < -17f ? L.YachtPlatform : deck) + .02f, s * .93f), Y(a, (a < -17f ? L.YachtPlatform : deck) + .95f, s * .93f), .02f, 5, false);
            }
            // Stairs up from the platform to the aft deck through the transom.
            const int risers = 7; float rise = (deck - L.YachtPlatform) / risers;
            for (int k = 1; k <= risers; k++)
            {
                float stepTop = L.YachtPlatform + rise * k, a0 = -17f + .3f * (k - 1), a1 = a0 + .3f;
                var c = Y((a0 + a1) * .5f, (stepTop + keel) * .5f, 0f);
                var size = new Vector3(.3f, stepTop - keel, 2f);
                set[deckPlanks].Box(Y((a0 + a1) * .5f, stepTop - .03f, 0f), new Vector3(.3f, .06f, 2f));
                set[hullWhite].Box(Y(a0 + .01f, stepTop - rise * .5f, 0f), new Vector3(.02f, rise, 2f));
                boxes.Add((c, size, Quaternion.identity));
            }
            float stairEnd = -17f + .3f * risers;
            // Hull collision under the deck, in spans that follow the taper; beside the stairs to the transom.
            void Solid(float a0, float a1, float half, float z0 = float.NaN, float z1 = float.NaN)
            {
                float lo = float.IsNaN(z0) ? -half : z0, hi = float.IsNaN(z1) ? half : z1;
                boxes.Add((Y((a0 + a1) * .5f, (deck + keel) * .5f, (lo + hi) * .5f), new Vector3(a1 - a0, deck - keel, hi - lo), Quaternion.identity));
            }
            // The deck in 1 m slices, each as wide as the hull's narrower end (the bow tapers; a rectangle left holes at the rails).
            float HalfAt(float along)
            {
                for (int k = 0; k + 1 < Hull.Length; k++)
                    if (along <= Hull[k + 1].along) return Mathf.Lerp(Hull[k].half, Hull[k + 1].half, Mathf.InverseLerp(Hull[k].along, Hull[k + 1].along, along));
                return Hull[Hull.Length - 1].half;
            }
            for (float a0 = stairEnd; a0 < 16.4f; a0 += 1f)
            {
                float a1 = Mathf.Min(a0 + 1f, 16.4f);
                Solid(a0, a1, Mathf.Max(.3f, Mathf.Min(HalfAt(a0), HalfAt(a1)) - .02f));
            }
            Solid(-17f, stairEnd, 4f, 1f, 4f); Solid(-17f, stairEnd, 4f, -4f, -1f);
            // Bulwark collision along each side and across the transom either side of the stairs.
            for (int i = 0; i + 1 < Hull.Length - 1; i++)
            {
                var a = Hull[i]; var b = Hull[i + 1];
                foreach (int s in new[] { -1, 1 })
                {
                    var pa = Y(a.along, deck + .55f, s * (a.half - .08f)); var pb = Y(b.along, deck + .55f, s * (b.half - .08f));
                    var d = pb - pa; d.y = 0;
                    boxes.Add(((pa + pb) * .5f, new Vector3(.16f, 1.1f, d.magnitude + .1f), Quaternion.LookRotation(d.normalized)));
                }
            }
            foreach (int s in new[] { -1, 1 }) boxes.Add((Y(-16.95f, deck + .55f, s * 2.5f), new Vector3(.12f, 1.1f, 3f), Quaternion.identity));
            // The salon: glass sides glowing pink, an open aft door, sofas and a bar; the sky lounge and the flybridge over it.
            float sa0 = -8f, sa1 = 5f, sh = 2.55f, roof = deck + 2.45f;
            var salonGlow = Mat("SalonWindow", new Color(1f, .55f, .75f), .9f, 0f, null, null, new Color(1.4f, .5f, .85f));
            foreach (int s in new[] { -1, 1 })
            {
                set[salonGlow].Quad(Y(sa0 + .3f, deck + .8f, s * sh), Y(sa1 - .3f, deck + .8f, s * sh), Y(sa1 - .3f, roof - .25f, s * sh), Y(sa0 + .3f, roof - .25f, s * sh), new Vector3(0, 0, s));
                set[Mat("YachtTint", new Color(.03f, .03f, .05f), .95f)].Quad(Y(sa0 + .3f, deck + .8f, s * (sh - .02f)), Y(sa1 - .3f, deck + .8f, s * (sh - .02f)), Y(sa1 - .3f, roof - .25f, s * (sh - .02f)), Y(sa0 + .3f, roof - .25f, s * (sh - .02f)), new Vector3(0, 0, -s));
                set[hullWhite].Box(Y((sa0 + sa1) * .5f, deck + .4f, s * sh), new Vector3(sa1 - sa0, .8f, .1f));
                boxes.Add((Y((sa0 + sa1) * .5f, (deck + roof) * .5f, s * sh), new Vector3(sa1 - sa0, roof - deck, .12f), Quaternion.identity));
            }
            set[hullWhite].Box(Y(sa1, (deck + roof) * .5f, 0f), new Vector3(.12f, roof - deck, sh * 2f));
            boxes.Add((Y(sa1, (deck + roof) * .5f, 0f), new Vector3(.12f, roof - deck, sh * 2f), Quaternion.identity));
            foreach (int s in new[] { -1, 1 })
            {
                set[salonGlow].Box(Y(sa0, (deck + roof) * .5f + .2f, s * 1.78f), new Vector3(.06f, roof - deck - .6f, 1.55f));
                boxes.Add((Y(sa0, (deck + roof) * .5f, s * 1.78f), new Vector3(.12f, roof - deck, 1.55f), Quaternion.identity));
            }
            // The salon's roof with a rounded front, its raked windscreen; the sky lounge on top (white below, tinted glass
            // wrapping round above, raked at the front); the hardtop on raked posts, the radar arch, the masthead light.
            RoundedSlab(set[hullWhite], Y(0f, roof, 0f), sa0 - .6f, sa1 + .5f, sh + .3f, 1.4f, .18f);
            boxes.Add((Y((sa0 + sa1) * .5f, roof + .1f, 0f), new Vector3(sa1 - sa0 + 1f, .2f, sh * 2f + .6f), Quaternion.identity));
            foreach (int s in new[] { -1, 1 })
                set[tint].Quad(Y(sa1 - .05f, deck + .82f, s * (sh - .1f)), Y(sa1 + .75f, deck + .82f, s * (sh - .35f)), Y(sa1 - .2f, roof - .02f, s * (sh - .05f)), Y(sa1 - .35f, roof - .02f, s * (sh - .05f)), new Vector3(.5f, .2f, s).normalized);
            set[tint].Quad(Y(sa1 + .75f, deck + .82f, -(sh - .35f)), Y(sa1 + .75f, deck + .82f, sh - .35f), Y(sa1 - .2f, roof - .02f, sh - .05f), Y(sa1 - .2f, roof - .02f, -(sh - .05f)), new Vector3(1f, .9f, 0f));
            set[hullWhite].Quad(Y(sa1 + .75f, deck + .82f, -(sh - .35f)), Y(sa1 + .75f, deck + .82f, sh - .35f), Y(sa1 + .75f, deck, sh - .35f), Y(sa1 + .75f, deck, -(sh - .35f)), Vector3.right);
            float ly0 = roof + .18f, ly1 = roof + 1.65f;
            Frustum(set[hullWhite], Y(0f, ly0, 0f), -4.8f, 2.4f, 2.5f, -4.6f, 1.6f, 2.4f, .55f);
            Frustum(set[tint], Y(0f, ly0 + .55f, 0f), -4.6f, 1.6f, 2.4f, -4.3f, .7f, 2.25f, ly1 - ly0 - .55f);
            RoundedSlab(set[hullWhite], Y(0f, ly1, 0f), -4.5f, .9f, 2.3f, .9f, .1f);
            float top = ly1 + 1.25f;
            foreach (int s in new[] { -1, 1 })
            {
                Tube(set[chrome()], Y(-4.1f, ly1 + .1f, s * 2.1f), Y(-3.7f, top, s * 2.05f), .05f, 6);
                Tube(set[chrome()], Y(.4f, ly1 + .1f, s * 2.1f), Y(1.1f, top, s * 2.05f), .05f, 6);
                // The radar arch: a leg each side raking aft from the sky lounge to the crossbar.
                Tube(set[hullWhite], Y(-2.6f, ly1 + .1f, s * 2f), Y(-3.3f, top + 1.1f, s * 1.3f), .12f, 7);
            }
            RoundedSlab(set[hullWhite], Y(0f, top, 0f), -4.2f, 1.8f, 2.45f, 1.1f, .12f);
            Tube(set[hullWhite], Y(-3.3f, top + 1.1f, -1.3f), Y(-3.3f, top + 1.1f, 1.3f), .13f, 8);
            set[hullWhite].Lathe(Y(-3.3f, top + 1.2f, 0f), new[] { new Vector2(.42f, 0f), new Vector2(.45f, .12f), new Vector2(.3f, .3f), new Vector2(0f, .36f) }, 12);
            foreach (int s in new[] { -1, 1 }) set[chrome()].Cylinder(Y(-3.3f, top + 1.2f, s * 1f), .02f, 1.2f, 5);
            set[glowWarm].Box(Y(-3.3f, top + 2.45f, 1f), Vector3.one * .1f);
            Sofa(set, boxes, Y(-2.5f, deck, 2.03f), Vector3.back, 3.4f, whiteLeather);
            Sofa(set, boxes, Y(-2.5f, deck, -2.03f), Vector3.forward, 3.4f, whiteLeather);
            Counter(set, boxes, Y(4.3f, deck, -1.7f), Y(4.3f, deck, 1.7f), .6f, Mat("YachtBarTop", new Color(.9f, .88f, .85f), .9f), blackPaint);
            set[rugRed].Quad(Y(-5f, deck + .01f, -1.6f), Y(1f, deck + .01f, -1.6f), Y(1f, deck + .01f, 1.6f), Y(-5f, deck + .01f, 1.6f), Vector3.up);
            // The aft deck: a curved settee round a table, champagne on ice; a sunpad on the foredeck.
            Sofa(set, boxes, Y(-13.5f, deck, 3.2f), Vector3.back, 3f, whiteLeather);
            Table(set, boxes, Y(-11.2f, deck, 2.1f), new Vector2(1.2f, .8f), .5f, Mat("YachtBarTop", new Color(.9f, .88f, .85f), .9f), chrome());
            // Low enough to step up on: the bow beyond it must stay walkable.
            set[Mat("SunPad", new Color(.92f, .9f, .86f), .3f)].Bevel(Y(9f, deck + .14f, 0f), new Vector3(3f, .28f, 3.4f), Quaternion.identity, .1f);
            boxes.Add((Y(9f, deck + .14f, 0f), new Vector3(3f, .28f, 3.4f), Quaternion.identity));
            // The yacht runs on its own generator: Diddy's power cut leaves it lit out on the water.
            OffGrid(PointLight(root, "Yacht salon light", Y(-1.5f, roof - .5f, 0f), new Color(1f, .45f, .75f), 1.8f, 9f));
            OffGrid(PointLight(root, "Yacht aft deck light", Y(-12f, deck + 2.2f, 0f), new Color(1f, .82f, .65f), 1.2f, 8f));
            OffGrid(PointLight(root, "Yacht hull glow", Y(2f, L.WaterY + .3f, 0f), new Color(1f, .35f, .7f), 2.4f, 14f));
            Emit(set, root, "Yacht");
            Colliders(root, "Yacht", boxes);
        }
    }
}
#endif
