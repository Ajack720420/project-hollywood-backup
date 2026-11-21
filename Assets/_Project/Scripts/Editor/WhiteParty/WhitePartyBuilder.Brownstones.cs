#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using Detroit.ModularHomes;
using DetroitHouseBuilder;
using ProjectHollywood.Editor.Expansion;
using ProjectHollywood.Gameplay;
using UnityEditor;
using UnityEngine;
using L = ProjectHollywood.Gameplay.WhitePartyLayout;

namespace ProjectHollywood.Editor.WhiteParty
{
    // The brownstones on 360th St: four on the north side, two on the south. Each is a four-storey row house with a
    // stoop, an iron-railed front yard and a big cornice. The parlour floor (up the stoop) is playable: a hall, the front
    // parlour with its marble fireplace, a kitchen at the back with the door down to the garden, and the back bedroom with
    // the wardrobe to hide in; its back windows are the ones a guest dives out of (HouseLayout reads these lots exactly as
    // it reads Detroit's: HOUSE / WALLS / Walls and HOUSE / WINDOWS / unit / LOD0). Upstairs is lived in but not open.
    // House frame: origin at the facade's left end as seen from the street, +x along the facade, +z into the house.
    public static partial class WhitePartyBuilder
    {
        const float HouseW = 9.5f, HouseD = 11f, Wall = .3f, CeilingY = 4.6f, RoofY = 11f;
        static float PF => L.ParlourFloor;
        static readonly string[] BrownstoneNames = { "The Okafor brownstone", "The rooming house", "The Feldman place", "The corner brownstone", "The Delgado brownstone", "The landlord's house" };

        static HomeKitCatalog homes;
        static Transform frame;
        static string furniturePalette;
        static readonly Dictionary<GameObject, FurnitureOption> placedFurniture = new Dictionary<GameObject, FurnitureOption>();
        static readonly List<Vector3> reserved = new List<Vector3>();
        static int omitted;
        static MaterialPalette doorPalette;
        static readonly HashSet<string> Solid_ = new HashSet<string>
        {
            "sofa", "armchair", "ottoman", "coffee_table", "side_table", "tv_console", "refrigerator", "range_stove", "base_cabinet", "sink_cabinet",
            "dining_table", "dining_chair", "bed", "nightstand", "dresser", "vanity", "toilet", "bathtub", "washer", "dryer", "desk", "bookshelf",
            "storage_box", "plant", "floor_lamp", "television", "shoe_rack", "coat_stand",
        };

        static void Brownstones()
        {
            homes = AssetDatabase.LoadAssetAtPath<HomeKitCatalog>(DetroitHouseholdLibraryBuilder.LibraryPath)
                ?? throw new InvalidOperationException("Neighbourhood furniture library missing: " + DetroitHouseholdLibraryBuilder.LibraryPath);
            doorPalette = new MaterialPalette();
            int index = 0;
            foreach (var (x0, x1) in L.NorthRow) Brownstone(index++, x0, x1, true);
            foreach (var (x0, x1) in L.SouthRow) Brownstone(index++, x0, x1, false);
            Gardens();
            log.Add($"Brownstones: {index}, furniture placed {placedFurniture.Count}, omitted {omitted}");
        }

        static void Brownstone(int index, float x0, float x1, bool north)
        {
            var lot = new GameObject($"WhiteParty_Lot_{index + 1:00}_{BrownstoneNames[index].Replace(' ', '_')}").transform;
            lot.SetParent(lots, false);
            if (north) lot.SetPositionAndRotation(new Vector3(x0, 0, L.RowFront), Quaternion.identity);
            else lot.SetPositionAndRotation(new Vector3(x1, 0, -L.RowFront), Quaternion.Euler(0, 180, 0));
            var house = Group(lot, "HOUSE");
            var wallsGroup = Group(house, "WALLS");
            var windows = Group(house, "WINDOWS");
            var col = Group(house, "Collision");
            var shell = new Mb(2.4f); var base_ = new Mb(1f); var lining = new Mb(2f); var trimMb = new Mb(1f); var ironMb = new Mb(1f);
            // No two neighbours alike: brownstone, the darker chocolate stone, a rosier one, and one in red brick.
            var tint = index == 4 ? brick : index % 3 == 1 ? brownstoneDark : index == 2 ? FlintPbr("BrownstoneRose", "Concrete035", new Color(.62f, .4f, .31f), .5f, 1.1f) : brownstone;

            // Openings on the parlour floor (u along the wall from the frame's left, v height).
            var frontHoles = new List<Rect> { new Rect(.75f, PF, 1.2f, 3.0f), new Rect(3.6f, PF + .6f, 1.4f, 2.4f), new Rect(6.8f, PF + .6f, 1.4f, 2.4f) };
            var backHoles = new List<Rect> { new Rect(1.8f, PF, 1.2f, 2.3f), new Rect(3.6f, PF + .9f, 1.0f, 1.6f), new Rect(5.7f, PF + .85f, 1.2f, 1.8f), new Rect(7.7f, PF + .85f, 1.2f, 1.8f) };
            // Upstairs windows, three per floor each side.
            foreach (float fy in new[] { CeilingY, CeilingY + 3.2f })
                foreach (float u in new[] { 1f, 4.15f, 7.3f })
                {
                    frontHoles.Add(new Rect(u, fy + .75f, 1.2f, 1.95f)); backHoles.Add(new Rect(u, fy + .8f, 1.2f, 1.8f));
                }
            // The fake garden level under the stoop: two barred windows.
            var gardenHoles = new List<Rect> { new Rect(3.6f, .25f, 1.4f, .7f), new Rect(6.8f, .25f, 1.4f, .7f) };
            WallBoxes(shell, col, new Vector3(0, 0, 0), Vector3.right, HouseW, Wall, PF, RoofY, frontHoles, true);
            WallBoxes(shell, col, new Vector3(HouseW, 0, HouseD), Vector3.left, HouseW, Wall, 0, RoofY, MirrorHoles(backHoles, HouseW), true);
            WallBoxes(base_, col, new Vector3(0, 0, 0), Vector3.right, HouseW, Wall, 0, PF, gardenHoles, true);
            // Party walls (solid) left and right.
            Box(shell, col, new Vector3(Wall * .5f, RoofY * .5f, HouseD * .5f), new Vector3(Wall, RoofY, HouseD), true);
            Box(shell, col, new Vector3(HouseW - Wall * .5f, RoofY * .5f, HouseD * .5f), new Vector3(Wall, RoofY, HouseD), true);
            // Base under the parlour floor: solid (the garden level isn't open).
            Solid(col, "House base", new Vector3(HouseW * .5f, PF * .5f - .05f, HouseD * .5f), new Vector3(HouseW - .1f, PF - .1f, HouseD - .1f));
            var wallsGo = Merged(wallsGroup, "Walls", tint, shell);
            var front = new FaceFrame(Vector3.zero, Vector3.right);
            Courses(base_, front, 0f, HouseW, .02f, PF - .14f, gardenHoles, .38f, .04f, .012f);
            Merged(house, "Rusticated base", brownstoneDark, base_);
            BrownstoneDressing(house, index, tint, front);
            // Garden-level windows: dark with bars.
            foreach (var h in gardenHoles)
            {
                var g = new Mb(1f); g.Span(new Vector3(h.x, h.y, .2f), new Vector3(h.xMax, h.yMax, .22f));
                Merged(house, "Garden level window", glassDark, g, false);
                var bars = new Mb(1f); for (float u = h.x + .12f; u < h.xMax; u += .16f) bars.Span(new Vector3(u - .012f, h.y, .05f), new Vector3(u + .012f, h.yMax, .08f));
                Merged(house, "Window bars", iron, bars);
            }

            // Floor, ceiling, roof, cornice.
            var floorBlock = Block(house, "Parlour floor", new Vector3(HouseW * .5f, PF - .1f, HouseD * .5f), new Vector3(HouseW - Wall * 2, .2f, HouseD - Wall * 2), oak, true, 2f);
            Block(house, "Parlour ceiling", new Vector3(HouseW * .5f, CeilingY - .05f, HouseD * .5f), new Vector3(HouseW - Wall * 2, .1f, HouseD - Wall * 2), plaster, true, 2f, 0, false);
            Block(house, "Upper floors (closed)", new Vector3(HouseW * .5f, (CeilingY + RoofY) * .5f, HouseD * .5f), new Vector3(HouseW - Wall * 2 - .1f, RoofY - CeilingY - .3f, HouseD - Wall * 2 - .1f), black, false, 2f, 0, false);
            Block(house, "Roof", new Vector3(HouseW * .5f, RoofY + .1f, HouseD * .5f), new Vector3(HouseW, .2f, HouseD), rooftop, true, 3f);
            Block(snowRoot, "Roof snow", lot.TransformPoint(new Vector3(HouseW * .5f, RoofY + .26f, HouseD * .5f)), new Vector3(HouseW - .4f, .12f, HouseD - .4f), snow, false, 3f, lot.eulerAngles.y, false);
            // The galvanised-iron cornice: frieze, bed mould, dentils, scrolled modillions, corona and cyma (Architecture).
            var corniceSnow = new Mb(2f);
            Cornice(trimMb, corniceSnow, front, 0f, HouseW, RoofY + .7f, .85f, true, false, .02f, false);   // butts its neighbours'
            trimMb.Box(new Vector3(HouseW * .5f, RoofY + .45f, HouseD), new Vector3(HouseW, .5f, .3f));
            ArchitectureMaterials();
            Merged(house, "Cornice", archCorniceIron, trimMb);
            Merged(house, "Cornice snow", snow, corniceSnow, false);
            // A chimney stack or two.
            var chimney = new Mb(1f); chimney.Box(new Vector3(HouseW - 1.2f, RoofY + 1f, HouseD * .55f), new Vector3(.9f, 1.6f, .7f));
            if (index % 2 == 0) chimney.Box(new Vector3(1.4f, RoofY + .8f, HouseD * .3f), new Vector3(.7f, 1.2f, .7f));
            Merged(house, "Chimney", brick, chimney);

            // Window units: frames, sashes, sills and lintels; the parlour floor's are HouseLayout's window units.
            int unit = 0;
            foreach (var h in frontHoles.Skip(1)) WindowUnit(h.y < CeilingY ? windows : house, $"Window {unit++}", new Vector3(h.center.x, h.y, 0), 0f, h.width, h.height, h.y >= CeilingY && Chance(.55), col, h.y < CeilingY);
            foreach (var h in backHoles.Where(h => h.height < 2.25f || h.y > PF + .1f))
                WindowUnit(h.y < CeilingY ? windows : house, $"Window {unit++}", new Vector3(h.center.x, h.y, HouseD), 180f, h.width, h.height, h.y >= CeilingY && Chance(.45), col, h.y < CeilingY);

            // Interior: lining, partitions, furniture, lights.
            frame = Group(interiorRoot, $"Brownstone {index + 1:00} — {BrownstoneNames[index]}");
            frame.SetPositionAndRotation(lot.TransformPoint(new Vector3(0, PF, 0)), lot.rotation);
            var linFront = new List<Rect>(); foreach (var h in frontHoles.Where(r => r.y < CeilingY)) linFront.Add(new Rect(h.x, h.y - PF, h.width, h.height));
            var linBack = new List<Rect>(); foreach (var h in MirrorHoles(backHoles, HouseW).Where(r => r.y < CeilingY)) linBack.Add(new Rect(h.x, h.y - PF, h.width, h.height));
            var lin = new Mb(2f);
            WallBoxes(lin, null, new Vector3(Wall, 0, Wall), Vector3.right, HouseW - Wall * 2, .02f, 0, CeilingY - PF, Shift(linFront, -Wall), false, .012f);
            WallBoxes(lin, null, new Vector3(HouseW - Wall, 0, HouseD - Wall), Vector3.left, HouseW - Wall * 2, .02f, 0, CeilingY - PF, Shift(linBack, -Wall), false, .012f);
            lin.Box(new Vector3(Wall + .022f, (CeilingY - PF) * .5f, HouseD * .5f), new Vector3(.02f, CeilingY - PF, HouseD - Wall * 2));
            lin.Box(new Vector3(HouseW - Wall - .022f, (CeilingY - PF) * .5f, HouseD * .5f), new Vector3(.02f, CeilingY - PF, HouseD - Wall * 2));
            var paint = index % 2 == 0 ? Mat("ParlourPaint", new Color(.72f, .66f, .56f), .12f) : Mat("ParlourPaintGreen", new Color(.46f, .52f, .44f), .12f);
            Merged(frame, "Interior wall lining", paint, lin);
            Partitions(paint);
            Fireplace();

            // Doors: front (up the stoop) and back (down to the garden).
            var frontHinge = lot.TransformPoint(new Vector3(.75f, PF, Wall * .5f));
            Door(frontHinge, lot.rotation, 1.2f, 2.4f, index % 2 == 0 ? "DHB_Door_Front_Oval" : "DHB_Door_Front_Panel6");
            var backHinge = lot.TransformPoint(new Vector3(3f, PF, HouseD - Wall * .5f));
            Door(backHinge, lot.rotation * Quaternion.Euler(0, 180, 0), 1.2f, 2.3f, "DHB_Door_Rear_Panel");
            reserved.Clear();
            foreach (var p in new[] { new Vector3(1.35f, 0, .9f), new Vector3(1.35f, 0, 1.7f), new Vector3(2.4f, 0, HouseD - Wall - .8f), new Vector3(2.4f, 0, HouseD - Wall - 1.6f),
                                      new Vector3(7f, 0, 5.7f), new Vector3(7f, 0, 4.9f), new Vector3(7f, 0, 7.1f), new Vector3(2.3f, 0, 5.7f), new Vector3(2.3f, 0, 7.1f), new Vector3(1.3f, 0, 3.6f) })
                reserved.Add(frame.TransformPoint(p));
            Marker($"DoorInside_{index + 1}_front", frame.TransformPoint(new Vector3(1.35f, .06f, 1.1f)));
            Marker($"DoorOutside_{index + 1}_front", lot.TransformPoint(new Vector3(1.35f, PF + .06f, -.8f)));
            Marker($"DoorInside_{index + 1}_back", frame.TransformPoint(new Vector3(2.4f, .06f, HouseD - Wall - 1f)));
            Marker($"DoorOutside_{index + 1}_back", lot.TransformPoint(new Vector3(2.4f, PF + .06f, HouseD + .9f)));
            PointLight(night, $"Brownstone {index + 1} porch practical", lot.TransformPoint(new Vector3(2.4f, PF + 2.7f, -.35f)), new Color(1f, .7f, .42f), 1.5f, 5.5f, true);

            Physics.SyncTransforms();
            furniturePalette = "palette_" + index;
            Wardrobe(index);
            Physics.SyncTransforms();
            Furnish(index);
            RoomLights(index);
            InteriorMarker(frame.TransformPoint(new Vector3(5.4f, 0, 5.2f)));
            if (guestSpawns.Count < 4 && index % 2 == 0) guestSpawns.Add(frame.TransformPoint(new Vector3(5.4f, .07f, 5.2f)));
            Pickup($"Brownstone_{index + 1}_Supply", index % 2 == 0 ? PickupItemType.Medkit : PickupItemType.BaseballBat, frame.TransformPoint(new Vector3(3.2f, .9f, 8.6f)));

            Stoop(lot, index);
            BackDeck(lot, index);
            FrontYard(lot, index, north);
            log.Add($"Brownstone {index + 1} {BrownstoneNames[index]} at {lot.position}");
        }

        // The front's carved stone: a water table at the parlour floor and a sill course over it (both stopped at the door),
        // the entrance surround (pilasters, a frieze and a hood on scrolled consoles), and a flat pilaster strip at the
        // party line so each house reads as its own. Built in the lot's frame, render only.
        static void BrownstoneDressing(Transform house, int index, Material tint, in FaceFrame f)
        {
            var carved = new Mb(1f); var strip = new Mb(2.4f);
            const float door0 = .75f, door1 = 1.95f, b = .015f;
            foreach (var (y0, y1, proud) in new[] { (PF - .14f, PF + .06f, .11f), (CeilingY + .2f, CeilingY + .38f, .07f) })
            {
                var spans = CutSpans(new List<(float a, float b)> { (0f, HouseW) }, y0 < PF + .5f ? door0 - .28f : 0f, y0 < PF + .5f ? door1 + .28f : 0f);
                foreach (var (a, c) in spans) if (c - a > .1f) Course(carved, f, a, c, y0, y1, 0f, proud, b);
            }
            // The entrance: pilasters, frieze, a hood on consoles.
            float top = PF + 3f;
            foreach (float u in new[] { door0 - .24f, door1 })
            {
                FBox(carved, f, u, u + .24f, PF, top, 0f, .1f, b);
                FBox(carved, f, u - .03f, u + .27f, PF, PF + .3f, 0f, .14f, b);               // plinth
                FBox(carved, f, u - .03f, u + .27f, top - .22f, top, 0f, .14f, b);           // capital
                FBox(carved, f, u + .04f, u + .2f, top - .02f, top + .46f, .02f, .32f, b);   // console
                FBox(carved, f, u + .06f, u + .18f, top - .36f, top - .02f, .02f, .18f, b);  // its scroll
            }
            FBox(carved, f, door0 - .3f, door1 + .3f, top, top + .3f, 0f, .12f, b);           // frieze
            FBox(carved, f, door0 - .42f, door1 + .42f, top + .3f, top + .46f, 0f, .4f, b);   // hood
            FBox(carved, f, door0 - .48f, door1 + .48f, top + .46f, top + .56f, 0f, .46f, b * 2f);
            // The party line.
            FBox(strip, f, 0f, .22f, PF + .06f, RoofY - .2f, 0f, .045f);
            if (index == L.NorthRow.Length - 1 || index == L.NorthRow.Length + L.SouthRow.Length - 1) FBox(strip, f, HouseW - .22f, HouseW, PF + .06f, RoofY - .2f, 0f, .045f);
            Merged(house, "Carved stone", tint == brick ? brownstoneDark : tint == brownstoneDark ? FlintPbr("BrownstoneTrimDark", "Concrete035", new Color(.3f, .2f, .16f), .5f, 1.1f) : brownstoneDark, carved);
            Merged(house, "Party pilasters", tint, strip);
        }

        static List<Rect> MirrorHoles(List<Rect> holes, float width) => holes.Select(h => new Rect(width - h.xMax, h.y, h.width, h.height)).ToList();
        static List<Rect> Shift(List<Rect> holes, float du) => holes.Select(h => new Rect(h.x + du, h.y, h.width, h.height)).ToList();

        static void Box(Mb mb, Transform col, Vector3 c, Vector3 size, bool collide)
        {
            mb.Box(c, size);
            if (collide && col) Solid(col, "Wall", c, size);
        }

        /// <summary>
        /// A straight wall in a frame: from <paramref name="start"/> along <paramref name="along"/> (±x) for <paramref name="length"/>,
        /// <paramref name="thickness"/> deep (into +z when along is +x), from y0 to y1, with rectangular holes (u from the start,
        /// v height). Sliced into strips at the holes' edges; each strip's solid spans become boxes (and colliders).
        /// </summary>
        static void WallBoxes(Mb mb, Transform col, Vector3 start, Vector3 along, float length, float thickness, float y0, float y1, List<Rect> holes, bool collide, float offset = 0f)
        {
            var cuts = new SortedSet<float> { 0f, length };
            foreach (var h in holes) { if (h.x > 0 && h.x < length) cuts.Add(h.x); if (h.xMax > 0 && h.xMax < length) cuts.Add(h.xMax); }
            var list = cuts.ToList();
            Vector3 inward = along.x > 0 ? Vector3.forward : Vector3.back;
            for (int i = 0; i + 1 < list.Count; i++)
            {
                float u0 = list[i], u1 = list[i + 1], um = (u0 + u1) * .5f;
                var spans = new List<(float a, float b)> { (y0, y1) };
                foreach (var h in holes.Where(h => um > h.x && um < h.xMax))
                {
                    var next = new List<(float, float)>();
                    foreach (var (a, b) in spans)
                    {
                        if (h.yMax <= a || h.y >= b) { next.Add((a, b)); continue; }
                        if (h.y > a) next.Add((a, h.y));
                        if (h.yMax < b) next.Add((h.yMax, b));
                    }
                    spans = next;
                }
                foreach (var (a, b) in spans)
                {
                    if (b - a < .01f) continue;
                    var c = start + along * um + inward * (thickness * .5f + offset) + Vector3.up * ((a + b) * .5f);
                    Box(mb, collide ? col : null, c, new Vector3(u1 - u0, b - a, thickness), collide);
                }
            }
        }

        /// <summary>A window unit (frame, sash bars, glass, stone sill and lintel) at the bottom middle of its opening on a facade.</summary>
        static void WindowUnit(Transform parent, string name, Vector3 bottomMiddle, float yaw, float width, float height, bool lit, Transform col, bool parlour)
        {
            var unit = Group(parent, name);
            unit.localPosition = bottomMiddle; unit.localRotation = Quaternion.Euler(0, yaw, 0);
            var lod = Group(unit, "LOD0");
            var frameMb = new Mb(1f); var glassMb = new Mb(1f); var stone = new Mb(1f);
            // Set 17 cm back in the 30 cm wall, so the reveal shows round every window.
            float f = .07f, fz = .17f;
            frameMb.Box(new Vector3(-width * .5f + f * .5f, height * .5f, fz), new Vector3(f, height, .1f));
            frameMb.Box(new Vector3(width * .5f - f * .5f, height * .5f, fz), new Vector3(f, height, .1f));
            frameMb.Box(new Vector3(0, f * .5f, fz), new Vector3(width, f, .1f));
            frameMb.Box(new Vector3(0, height - f * .5f, fz), new Vector3(width, f, .1f));
            frameMb.Box(new Vector3(0, height * .5f, fz - .01f), new Vector3(width, .05f, .08f));   // meeting rail
            frameMb.Box(new Vector3(0, height * .5f, fz), new Vector3(.04f, height, .06f));        // muntin
            glassMb.Box(new Vector3(0, height * .5f, fz + .02f), new Vector3(width - f, height - f, .01f));
            // Carved brownstone: a moulded sill on corbels, an eared architrave, and over the parlour floor a hood on
            // scrolled consoles; upstairs a lintel with a keystone (outward is -z here).
            const float b = .015f;
            stone.Bevel(new Vector3(0, -.05f, -.06f), new Vector3(width + .3f, .1f, .26f), b);
            foreach (int s in new[] { -1, 1 }) stone.Bevel(new Vector3(s * (width * .5f + .05f), -.17f, -.04f), new Vector3(.12f, .16f, .14f), b * .5f);
            foreach (int s in new[] { -1, 1 }) stone.Bevel(new Vector3(s * (width * .5f + .06f), height * .5f, -.02f), new Vector3(.12f, height, .06f), b * .5f);
            if (parlour)
            {
                stone.Bevel(new Vector3(0, height + .12f, -.03f), new Vector3(width + .3f, .24f, .1f), b);
                stone.Bevel(new Vector3(0, height + .3f, -.1f), new Vector3(width + .56f, .12f, .24f), b);
                stone.Bevel(new Vector3(0, height + .38f, -.13f), new Vector3(width + .66f, .06f, .3f), b);
                foreach (int s in new[] { -1, 1 }) stone.Bevel(new Vector3(s * (width * .5f + .2f), height + .02f, -.08f), new Vector3(.1f, .46f, .16f), b * .5f);
            }
            else
            {
                stone.Bevel(new Vector3(0, height + .14f, -.04f), new Vector3(width + .36f, .28f, .14f), b);
                stone.Bevel(new Vector3(0, height + .16f, -.07f), new Vector3(.22f, .4f, .16f), b);
            }
            Merged(lod, "Frame", cream, frameMb);
            Merged(lod, "Glass", glass, glassMb, false);
            Merged(lod, "Sill and lintel", brownstoneDark, stone);
            var sillSnow = new Mb(1f); sillSnow.Box(new Vector3(0, .008f, -.05f), new Vector3(width + .16f, .028f, .13f));
            Merged(unit, "Sill snow", Mat("SillSnow", new Color(.64f, .68f, .73f), .18f), sillSnow, false);
            if (lit)
            {
                var room = new Mb(1f); room.Box(new Vector3(0, height * .55f, .9f), new Vector3(width + .4f, height * .9f, .02f));
                Merged(unit, "Lit room", Chance(.5) ? warmWindow : Mat("WarmWindowDim", new Color(.7f, .5f, .35f), .9f, 0, null, null, new Color(.9f, .55f, .3f)), room, false);
            }
            else if (!parlour)
            {
                var dark = new Mb(1f); dark.Box(new Vector3(0, height * .5f, .5f), new Vector3(width + .2f, height, .02f));
                Merged(unit, "Dark room", black, dark, false);
            }
            if (parlour && col)
            {
                var c = Solid(col, "Window collision", Vector3.zero, new Vector3(width, height, .14f));
                c.transform.position = unit.TransformPoint(new Vector3(0, height * .5f, .14f)); c.transform.rotation = unit.rotation;
            }
        }

        static void Door(Vector3 hinge, Quaternion rotation, float width, float height, string piece)
        {
            var door = ProjectSetup.CreateSceneDoor(hinge, rotation, wood); door.transform.SetParent(gameplay, true);
            var leaf = door.hingePivot.GetChild(0); leaf.localPosition = new Vector3(width * .5f, height * .5f, 0); leaf.localScale = new Vector3(width - .06f, height - .04f, .08f);
            try { DetroitHorrorPresentation.RestoreDoor(door, piece, doorPalette, width, height); }
            catch (Exception e) { log.Add("WARN door dressing " + piece + ": " + e.Message); }
        }

        // The stoop: seven steps up to the parlour door between heavy brownstone cheek walls with iron railings.
        static void Stoop(Transform lot, int index)
        {
            var steps = new Mb(1f); var cheeks = new Mb(1.2f); var rail = new Mb(1f); var snowMb = new Mb(2f);
            var col = lot.Find("HOUSE/Collision");
            float x = 1.35f, w = 1.7f, landing = 1.1f, rise = PF - L.SidewalkTop;
            int risers = 7; float tread = .3f, run = (risers - 1) * tread;
            var foot = new Vector3(x, L.SidewalkTop, -(landing + run));
            // Built in the lot's frame: a temporary transform-free builder, then merged under the lot.
            Flight(steps, col, foot, Vector3.forward, w, rise, risers, tread, .3f);
            steps.Span(new Vector3(x - w * .5f, L.SidewalkTop, -landing), new Vector3(x + w * .5f, PF, 0));
            Solid(col, "Stoop landing", new Vector3(x, (PF + L.SidewalkTop) * .5f, -landing * .5f), new Vector3(w, PF - L.SidewalkTop, landing));
            foreach (int s in new[] { -1, 1 })
            {
                float cx = x + s * (w * .5f + .2f);
                cheeks.Span(new Vector3(cx - .2f, 0, -(landing + run) - .1f), new Vector3(cx + .2f, PF + .3f, 0));
                Solid(col, "Stoop cheek wall", new Vector3(cx, (PF + .3f) * .5f, -(landing + run) * .5f), new Vector3(.4f, PF + .3f, landing + run + .2f));
                Railing(rail, new Vector3(cx, PF + .3f, -landing), new Vector3(cx, .45f, -(landing + run)), .85f, .6f, .035f, true);
                Railing(rail, new Vector3(cx, PF + .3f, 0), new Vector3(cx, PF + .3f, -landing), .85f, .55f, .035f, true);
                rail.Cylinder(new Vector3(cx, .4f, -(landing + run) - .05f), .07f, 1.2f, 10);
                snowMb.Box(new Vector3(cx, PF + .34f, -(landing + run) * .5f), new Vector3(.38f, .06f, landing + run));
            }
            // Snow drifted against the sides of each tread.
            for (int i = 0; i < risers - 1; i++) snowMb.Box(new Vector3(x + (i % 2 == 0 ? -.55f : .55f), L.SidewalkTop + (i + 1) * rise / risers + .02f, -(landing + run) + (i + .5f) * tread), new Vector3(.45f, .05f, .26f));
            var g = Group(lot, "Stoop");
            Merged(g, "Steps", brownstoneDark, steps);
            Merged(g, "Cheek walls", brownstone, cheeks);
            Merged(g, "Stoop railings", iron, rail);
            Merged(g, "Stoop snow", snow, snowMb, false);
        }

        // Out the back door: an iron deck and a straight stair down into the garden.
        static void BackDeck(Transform lot, int index)
        {
            var deck = new Mb(1f); var steps = new Mb(1f);
            var col = lot.Find("HOUSE/Collision");
            float cx = 2.4f, w = 1.6f, depth = 1.5f;
            deck.Span(new Vector3(cx - w * .5f - .4f, PF - .12f, HouseD), new Vector3(cx + w * .5f + .4f, PF, HouseD + depth));
            Solid(col, "Back deck", new Vector3(cx, PF - .06f, HouseD + depth * .5f), new Vector3(w + .8f, .12f, depth));
            int risers = 7; float rise = PF - .15f;
            var foot = new Vector3(cx, .15f, HouseD + depth + (risers - 1) * .28f);
            Flight(steps, col, foot, Vector3.back, w, rise, risers);
            var rail = new Mb(1f);
            Railing(rail, new Vector3(cx - w * .5f - .4f, PF, HouseD), new Vector3(cx - w * .5f - .4f, PF, HouseD + depth), 1f, .5f, .03f, true);
            Railing(rail, new Vector3(cx + w * .5f + .4f, PF, HouseD), new Vector3(cx + w * .5f + .4f, PF, HouseD + depth), 1f, .5f, .03f, true);
            Solid(col, "Deck rail", new Vector3(cx - w * .5f - .4f, PF + .55f, HouseD + depth * .5f), new Vector3(.08f, 1.1f, depth));
            Solid(col, "Deck rail", new Vector3(cx + w * .5f + .4f, PF + .55f, HouseD + depth * .5f), new Vector3(.08f, 1.1f, depth));
            var g = Group(lot, "Back deck");
            Merged(g, "Deck", iron, deck);
            Merged(g, "Garden stair", iron, steps);
            Merged(g, "Deck railings", iron, rail);
            PointLight(night, "Rear entrance practical", lot.TransformPoint(new Vector3(cx + 1.1f, PF + 2.5f, HouseD + .35f)), new Color(1f, .72f, .45f), 1.2f, 5f);
        }

        // Between the sidewalk and the facade: paving, an iron fence with a gate gap at the stoop, snow-covered planting.
        static void FrontYard(Transform lot, int index, bool north)
        {
            float depth = L.RowFront - L.StreetFront;
            var g = Group(lot, "Front yard");
            var col = lot.Find("HOUSE/Collision");
            var pave = new Mb(2f); var fence = new Mb(1f); var drift = new Mb(2f);
            pave.Span(new Vector3(0, -.03f, -depth), new Vector3(HouseW, L.SidewalkTop, 0));
            Merged(g, "Front yard paving", sidewalk, pave, false);
            Solid(col, "Front yard", new Vector3(HouseW * .5f, (L.SidewalkTop - .03f) * .5f, -depth * .5f), new Vector3(HouseW, L.SidewalkTop + .03f, depth));
            float z = -depth + .12f, gate0 = .35f, gate1 = 2.4f;
            Railing(fence, new Vector3(gate1, L.SidewalkTop, z), new Vector3(HouseW - .05f, L.SidewalkTop, z), .95f, .9f, .03f, true);
            Railing(fence, new Vector3(.05f, L.SidewalkTop, z), new Vector3(gate0, L.SidewalkTop, z), .95f, .9f, .03f, true);
            Solid(col, "Front yard fence", new Vector3((gate1 + HouseW) * .5f, L.SidewalkTop + .5f, z), new Vector3(HouseW - gate1, 1f, .1f));
            Railing(fence, new Vector3(HouseW - .05f, L.SidewalkTop, z), new Vector3(HouseW - .05f, L.SidewalkTop, -.3f), .95f, .9f, .03f, true);
            Merged(g, "Front fence", iron, fence);
            // The planting bed beside the stoop under a drift, a bare little tree in some.
            drift.Blob(new Vector3(6f, .2f, -depth * .5f), new Vector3(2.4f, .35f, depth * .4f));
            Merged(g, "Snow drift", snow, drift);
            Solid(col, "Planting bed", new Vector3(6f, .3f, -depth * .5f), new Vector3(4.4f, .6f, depth * .65f));
            if (index % 2 == 1) kit.Spawn("DHB_Shrub_Juniper", g, new Vector3(7.6f, .1f, -depth * .5f), Quaternion.identity, Vector3.one * .9f, null, null, false);
            Flintprop("trash-can", g, lot.TransformPoint(new Vector3(HouseW - .6f, L.SidewalkTop, -depth + .6f)), Rand(0, 360), 1f, true);
        }

        // ---------------------------------------------------------------- rooms

        static void Partitions(Material paint)
        {
            const float h = 3.3f, t = .1f;
            void W(string name, float x0, float z0, float x1, float z1)
            {
                var c = new Vector3((x0 + x1) * .5f, h * .5f, (z0 + z1) * .5f);
                var size = new Vector3(Mathf.Max(t, Mathf.Abs(x1 - x0)), h, Mathf.Max(t, Mathf.Abs(z1 - z0)));
                Block(frame, name, c, size, paint, true, 2f);
                Block(frame, name + " skirting", c + new Vector3(0, -h * .5f + .06f, 0), size + new Vector3(size.x > t ? 0 : .03f, -h + .12f, size.z > t ? 0 : .03f), darkWood, false, 1f, 0, false);
            }
            // Hall beside the front parlour.
            W("Hall partition", 2.05f, Wall, 2.05f, 2.55f);
            // Across the back: openings into the kitchen (x .95..3.65) and the bedroom (x 6.35..7.65).
            W("Rear partition", Wall, 6.4f, .95f, 6.4f);
            W("Rear partition", 3.65f, 6.4f, 6.35f, 6.4f);
            W("Rear partition", 7.65f, 6.4f, HouseW - Wall, 6.4f);
            // Kitchen / bedroom.
            W("Bedroom partition", 4.9f, 6.4f, 4.9f, HouseD - Wall);
            Block(frame, "Bedroom door casing", new Vector3(7f, 2.3f, 6.4f), new Vector3(1.4f, .12f, .16f), darkWood, false, 1f);
        }

        static void Fireplace()
        {
            var marbleMb = new Mb(1f); var dark = new Mb(1f);
            float x = HouseW - Wall - .25f, z = 3f;
            marbleMb.Box(new Vector3(x, .62f, z - .75f), new Vector3(.4f, 1.24f, .28f));
            marbleMb.Box(new Vector3(x, .62f, z + .75f), new Vector3(.4f, 1.24f, .28f));
            marbleMb.Box(new Vector3(x - .03f, 1.32f, z), new Vector3(.5f, .16f, 1.95f));
            marbleMb.Box(new Vector3(x, 1.12f, z), new Vector3(.4f, .2f, 1.3f));
            dark.Box(new Vector3(x + .05f, .5f, z), new Vector3(.3f, 1f, 1.25f));
            // Built in the frame's own space (merged under it at identity).
            Merged(frame, "Marble mantel", marble, marbleMb);
            Merged(frame, "Firebox", black, dark);
            Solid(frame, "Fireplace", new Vector3(x, .7f, z), new Vector3(.5f, 1.4f, 1.95f));
            PointLight(frame, "Fireplace glow", frame.TransformPoint(new Vector3(x - .3f, .45f, z)), new Color(1f, .5f, .2f), 1.6f, 4.5f);
            reserved.Add(frame.TransformPoint(new Vector3(x - .8f, 0, z)));
        }

        static bool ReservedNear(Bounds b)
        {
            foreach (var p in reserved)
            {
                if (Mathf.Abs(p.y - b.min.y) > 2.3f) continue;
                var nearest = b.ClosestPoint(new Vector3(p.x, b.center.y, p.z)); var off = nearest - p; off.y = 0;
                if (off.sqrMagnitude < .72f * .72f) return true;
            }
            return false;
        }

        static GameObject Place(string category, Vector3 local, float yaw = 0, int variant = 0, bool check = true, Transform into = null)
        {
            var parent = into ? into : frame;
            var options = homes.furniture.Where(x => x.category == category).ToArray();
            if (options.Length == 0) { log.Add("No furniture in category " + category); return null; }
            var item = options[Math.Abs(variant) % options.Length];
            var go = (GameObject)PrefabUtility.InstantiatePrefab(item.prefab, parent);
            go.name = category + " — " + item.name; go.transform.localPosition = local; go.transform.localRotation = Quaternion.Euler(0, yaw, 0);
            homes.ApplyPalette(go, furniturePalette);
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.isStatic = true;
            var colliders = go.GetComponentsInChildren<Collider>(true); foreach (var c in colliders) c.enabled = false;
            Physics.SyncTransforms();
            var group = go.GetComponent<LODGroup>(); var renderers = group ? group.GetLODs()[0].renderers : go.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0 || !renderers[0]) { UnityEngine.Object.DestroyImmediate(go); return null; }
            var b = renderers[0].bounds; foreach (var r in renderers) if (r) b.Encapsulate(r.bounds);
            bool solid = Solid_.Contains(category);
            bool blocked = check && ReservedNear(b);
            if (check && solid && !blocked)
            {
                var half = Vector3.Max(b.extents - Vector3.one * .045f, Vector3.one * .025f);
                blocked = Physics.OverlapBox(b.center, half, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore).Any(c => !c.transform.IsChildOf(go.transform));
            }
            if (blocked) { omitted++; UnityEngine.Object.DestroyImmediate(go); return null; }
            foreach (var c in colliders) c.enabled = solid;
            if (solid && colliders.Length == 0)
            {
                var box = go.AddComponent<BoxCollider>(); var lb = LocalBounds(go.transform); box.center = lb.center; box.size = lb.size;
            }
            placedFurniture[go] = item;
            return go;
        }

        static GameObject TryPlace(string category, int variant, params Vector4[] poses)
        {
            foreach (var p in poses) { var go = Place(category, new Vector3(p.x, p.y, p.z), p.w, variant); if (go) return go; }
            return null;
        }

        static void OnTop(GameObject support, string category, Vector2 offset = default, int variant = 0)
        {
            if (!support || !placedFurniture.TryGetValue(support, out var item)) return;
            var local = frame.InverseTransformPoint(support.transform.TransformPoint(new Vector3(offset.x, item.SurfaceHeight + .008f, offset.y)));
            Place(category, local, support.transform.localEulerAngles.y, variant, false);
        }

        // Parlour floor plan (frame: x 0.3..9.2, z 0.3..10.7): hall x < 2.05 at the front, front parlour x > 2.05 z < 6.4,
        // kitchen x < 4.9 z > 6.4 (back door at x 7.1 from the frame's left... mirrored into the back wall), bedroom x > 4.9.
        static void Furnish(int index)
        {
            Place("rug", new Vector3(5.6f, .013f, 2.4f), 90, index, false);
            var sofa = TryPlace("sofa", index, new Vector4(5.6f, 0, .95f, 0), new Vector4(3.1f, 0, 2.4f, 90));
            var coffee = TryPlace("coffee_table", index, new Vector4(5.6f, 0, 2.25f, 0), new Vector4(4.3f, 0, 2.4f, 90));
            OnTop(coffee, index % 2 == 0 ? "books" : "tableware", new Vector2(-.08f, .03f));
            TryPlace("armchair", index, new Vector4(8.2f, 0, 2.6f, 270), new Vector4(3.3f, 0, 3.9f, 120));
            var console = TryPlace("tv_console", 0, new Vector4(5.6f, 0, 3.75f, 180), new Vector4(8.8f, 0, 2.4f, 270));
            OnTop(console, "television", Vector2.zero, index);
            TryPlace("bookshelf", index, new Vector4(2.5f, 0, .55f, 0), new Vector4(8.8f, 0, 5.6f, 270));
            Place("floor_lamp", new Vector3(8.6f, 0, .8f));
            TryPlace("plant", index * 31, new Vector4(2.5f, 0, 5.9f, 0), new Vector4(8.7f, 0, 6f, 0));
            TryPlace("coat_stand", 0, new Vector4(.7f, 0, 2.4f, 0), new Vector4(1.6f, 0, 3.6f, 0));
            TryPlace("shoe_rack", 0, new Vector4(.6f, 0, 3.2f, 90));
            Place("wall_art", new Vector3(2.1f, 1.7f, 1.5f), 90, index, false);
            Place("wall_clock", new Vector3(HouseW - Wall - .05f, 2.3f, 4.8f), 270, 0, false);

            // Kitchen (x .3..4.9, z 6.4..10.7). The back door is at frame x 6.5..7.7? No: the back wall's holes are mirrored,
            // so the door opening is x HouseW-3.0..HouseW-1.8 = 6.5..7.7 in the frame... which is the bedroom side. The
            // kitchen therefore runs along the left wall and the door opens from the bedroom side passage.
            TryPlace("refrigerator", index, new Vector4(.65f, 0, 7.1f, 90));
            var range = Place("range_stove", new Vector3(.62f, 0, 8f), 90);
            var sink = Place("sink_cabinet", new Vector3(.56f, 0, 8.8f), 90);
            var counter = Place("base_cabinet", new Vector3(.56f, 0, 9.5f), 90);
            OnTop(counter, index % 3 == 0 ? "coffee_maker" : index % 3 == 1 ? "kettle" : "toaster", new Vector2(-.08f, 0));
            OnTop(range, "cookware");
            Place("wall_cabinet", new Vector3(.23f, 1.93f, 8.8f), 90, 0, false);
            var table = TryPlace("dining_table", index, new Vector4(2.9f, 0, 8.6f, 90), new Vector4(3f, 0, 8.4f, 0));
            if (table)
            {
                Place("dining_chair", new Vector3(2.9f, 0, 7.6f), 0, index);
                Place("dining_chair", new Vector3(2.9f, 0, 9.6f), 180, index + 1);
                OnTop(table, "tableware", new Vector2(.2f, .04f));
                Place("pendant_light", new Vector3(2.9f, 2.1f, 8.6f), 0, 0, false);
            }

            // Bedroom (x 4.9..9.2): the bed against the right wall; the wardrobe is placed first (Wardrobe).
            var bed = TryPlace("bed", index, new Vector4(7.9f, 0, 9.4f, 180), new Vector4(8.2f, 0, 8.4f, 270));
            if (bed)
            {
                var night = TryPlace("nightstand", index, new Vector4(6.6f, 0, 10.2f, 180), new Vector4(8.9f, 0, 7f, 270));
                OnTop(night, "table_lamp", Vector2.zero, index);
            }
            TryPlace("dresser", index, new Vector4(8.9f, 0, 7.2f, 270), new Vector4(5.4f, 0, 9.9f, 90));
            Place("wall_art", new Vector3(5f, 1.7f, 8.5f), 90, index + 3, false);
        }

        // The bedroom wardrobe guests hide in, entered from the bedroom.
        static void Wardrobe(int index)
        {
            var oakMat = Mat("WardrobeOak", new Color(.42f, .29f, .18f), .35f);
            var poses = new[] { (new Vector3(5.65f, 0, 6.8f), 0f), (new Vector3(5.3f, 0, 7.9f), 90f), (new Vector3(8.75f, 0, 6.95f), 270f), (new Vector3(5.3f, 0, 9.9f), 90f) };
            foreach (var (local, yaw) in poses)
            {
                var world = frame.TransformPoint(local); var rot = frame.rotation * Quaternion.Euler(0, yaw, 0);
                var entry = world + rot * Vector3.forward * 1.05f;
                Physics.SyncTransforms();
                bool bodyClear = !Physics.CheckBox(world + Vector3.up * 1.1f, new Vector3(.58f, 1f, .3f), rot, ~0, QueryTriggerInteraction.Ignore);
                bool entryClear = GameplayPhysics.CanOccupy(entry + Vector3.up * .05f, 1.8f, .4f, null);
                var span = rot * new Vector3(1.4f, 2f, .8f);
                bool byDoor = ReservedNear(new Bounds(world + Vector3.up * 1f, new Vector3(Mathf.Abs(span.x) + .6f, 2f, Mathf.Abs(span.z) + .6f)));
                if (!bodyClear || !entryClear || byDoor) { log.Add($"  wardrobe house {index + 1} pose {local}: body {bodyClear} entry {entryClear} byDoor {byDoor}"); continue; }
                var spot = ExpansionKit.Hide(gameplay, $"{BrownstoneNames[index]} wardrobe", world, rot.eulerAngles.y, new Vector3(0, .08f, 1.05f), new Vector3(0, .08f, 0),
                    new Vector3(0, 1.05f, .55f), new Vector3(1.3f, 2.1f, 1.1f));
                var body = ModelKit.Part(spot.transform, "Wardrobe body", ModelKit.RoundedBox("WP_WardrobeBody", new Vector3(1.22f, 2.12f, .6f), .025f), oakMat, new Vector3(0, 1.06f, 0));
                body.AddComponent<BoxCollider>();
                foreach (int s in new[] { -1, 1 })
                {
                    ModelKit.Part(spot.transform, "Wardrobe door", ModelKit.RoundedBox("WP_WardrobeDoor", new Vector3(.59f, 1.96f, .03f), .01f), oakMat, new Vector3(s * .3f, 1.08f, .31f));
                    ModelKit.Part(spot.transform, "Wardrobe handle", ModelKit.Rod("WP_WardrobeHandle", .012f, .22f), brass, new Vector3(s * .04f, 1.12f, .34f));
                }
                ModelKit.Part(spot.transform, "Crown", ModelKit.RoundedBox("WP_WardrobeCrown", new Vector3(1.3f, .07f, .66f), .02f), oakMat, new Vector3(0, 2.15f, 0));
                Marker("LockerExit_" + spot.name, spot.entryPoint.position);
                reserved.Add(spot.entryPoint.position);
                return;
            }
            log.Add($"WARN no clear wardrobe pose in brownstone {index + 1}");
        }

        static void RoomLights(int index)
        {
            var warm = new Color(1f, .78f, .55f);
            PointLight(frame, "Interior downward light parlour", frame.TransformPoint(new Vector3(5.6f, 3.1f, 3.2f)), warm, 3.4f, 9f, true);
            PointLight(frame, "Interior downward light hall", frame.TransformPoint(new Vector3(1.2f, 3.1f, 3f)), warm, 1.4f, 5f);
            PointLight(frame, "Interior downward light kitchen", frame.TransformPoint(new Vector3(2.5f, 3.1f, 8.5f)), warm, 2f, 6.5f);
            PointLight(frame, "Interior downward light bedroom", frame.TransformPoint(new Vector3(7f, 3.1f, 8.5f)), index % 2 == 0 ? warm : new Color(.75f, .7f, 1f), 1.7f, 6f);
        }

        // ---------------------------------------------------------------- gardens, the lane and the alleys

        static void Gardens()
        {
            var root = Group(dressing, "Brownstone gardens");
            foreach (bool north in new[] { true, false })
            {
                var row = north ? L.NorthRow : L.SouthRow;
                float s = north ? 1f : -1f;
                float z0 = L.RowFront + HouseD, z1 = L.GardenEnd;
                for (int i = 0; i < row.Length; i++)
                {
                    var (x0, x1) = row[i];
                    int index = (north ? 0 : L.NorthRow.Length) + i;
                    // Snow over the whole garden.
                    Block(root, "Garden snow", new Vector3((x0 + x1) * .5f, .07f, s * (z0 + z1) * .5f), new Vector3(x1 - x0, .14f, z1 - z0), snow, true, 3f);
                    // The fence along the lane, with a gate gap toward the house's left.
                    float gz = s * (z1 - .1f), g0 = x0 + 2f, g1 = x0 + 3.3f;
                    WoodFence(root, new Vector3(x0, 0, gz), new Vector3(g0, 0, gz));
                    WoodFence(root, new Vector3(g1, 0, gz), new Vector3(x1, 0, gz));
                    // Fences between neighbours: solid, with a low brick section guests can hop.
                    if (i < row.Length - 1)
                    {
                        float fx = x1, mid = s * (z0 + z1) * .5f;
                        WoodFence(root, new Vector3(fx, 0, s * (z0 + 3.4f)), new Vector3(fx, 0, mid - s * 1.6f));
                        WoodFence(root, new Vector3(fx, 0, mid + s * 1.6f), new Vector3(fx, 0, s * (z1 - .1f)));
                        var c = new Vector3(fx, .53f, mid);
                        var vault = ProjectSetup.CreateSceneVaultObstacle(c, Quaternion.Euler(0, 90, 0), brick);
                        vault.transform.SetParent(gameplay, true);
                        UnityEngine.Object.DestroyImmediate(vault.transform.GetChild(0).gameObject);
                        Block(vault.transform, "Low garden wall", Vector3.zero, new Vector3(3.2f, 1.05f, .4f), brick);
                        Marker($"VaultLanding_{index}_-1", new Vector3(fx - 1.5f, .2f, mid)); Marker($"VaultLanding_{index}_1", new Vector3(fx + 1.5f, .2f, mid));
                        var cap = new Mb(1f); cap.Box(new Vector3(fx, 1.1f, mid), new Vector3(.45f, .08f, 3.2f));
                        Merged(root, "Wall snow cap", snow, cap, false);
                    }
                    // A shed to hide in, a patio set under snow, a bare tree.
                    GardenShed(root, index, new Vector3(x1 - 1.5f, .14f, s * (z1 - 2.6f)), 270f);
                    var tableAt = new Vector3((x0 + x1) * .5f + 1.2f, .14f, s * (z0 + 6.5f));
                    var table = new Mb(1f); table.Cylinder(tableAt, .05f, .72f, 8); table.Cylinder(tableAt + Vector3.up * .72f, .55f, .04f, 14);
                    Merged(root, "Patio table", iron, table);
                    var tsnow = new Mb(1f); tsnow.Cylinder(tableAt + Vector3.up * .76f, .54f, .07f, 14);
                    Merged(root, "Patio table snow", snow, tsnow, false);
                    Solid(root, "Patio table", tableAt + Vector3.up * .4f, new Vector3(1f, .8f, 1f));
                    if (i % 2 == 0) BareTree(root, new Vector3(x0 + 6.5f, .1f, s * (z1 - 4.5f)), Rand(5.5f, 7.5f));
                    YardMarker(new Vector3(x0 + 4.5f, .14f, s * (z0 + 8f)));
                }
                // The lane behind the gardens and the side lot at the west end.
                float laneZ = s * (L.GardenEnd + L.LaneEnd) * .5f;
                Block(streets, "Back lane", new Vector3(-38.75f, .02f, laneZ), new Vector3(54.5f, .14f, L.LaneEnd - L.GardenEnd), slush, true, 3f);
                Block(snowRoot, "Back lane drift", new Vector3(-38.75f, .1f, s * (L.LaneEnd - .7f)), new Vector3(54.5f, .3f, 1.2f), snow, true, 3f);
                float sideX0 = -66f, sideX1 = north ? L.NorthRow[0].x0 : L.SouthRow[0].x0;
                BlockAroundExits(streets, "Side alley", sideX0, north ? L.StreetFront : -L.LaneEnd, sideX1, north ? L.LaneEnd : -L.StreetFront, .02f, .14f, slush, 3f);
            }
        }

        static void WoodFence(Transform parent, Vector3 a, Vector3 b, float height = 1.85f)
        {
            var d = b - a; float len = d.magnitude; if (len < .1f) return;
            var mb = new Mb(1f); var rot = Quaternion.LookRotation(d / len);
            for (float u = .07f; u < len; u += .15f) mb.Box(a + d / len * u + Vector3.up * height * .5f, new Vector3(.025f, height, .14f), rot);
            mb.Box((a + b) * .5f + Vector3.up * .5f, new Vector3(.05f, .09f, len), rot);
            mb.Box((a + b) * .5f + Vector3.up * (height - .3f), new Vector3(.05f, .09f, len), rot);
            Merged(parent, "Wood fence", Mat("FenceBoards", new Color(.36f, .27f, .2f), .2f), mb);
            var cap = new Mb(1f); cap.Box((a + b) * .5f + Vector3.up * (height + .03f), new Vector3(.08f, .05f, len), rot);
            Merged(parent, "Fence snow", snow, cap, false);
            Solid(parent, "Wood fence", (a + b) * .5f + Vector3.up * height * .5f, new Vector3(.12f, height, len), rot);
        }

        static void GardenShed(Transform parent, int index, Vector3 at, float yaw)
        {
            var spot = ExpansionKit.Hide(gameplay, $"{BrownstoneNames[index]} garden shed", at, yaw, new Vector3(0, .2f, 1.45f), new Vector3(0, .2f, 0), new Vector3(0, 1.1f, .85f), new Vector3(1.9f, 2.2f, 1.4f));
            var shed = kit.Spawn("DHB_Shed_Metal", spot.transform, Vector3.zero, Quaternion.identity, null, null, "Garden shed", false);
            if (shed)
            {
                var b = LocalBounds(spot.transform);
                float s = Mathf.Min(1.8f / Mathf.Max(.01f, b.size.x), 1.3f / Mathf.Max(.01f, b.size.z));
                shed.transform.localScale = Vector3.one * Mathf.Clamp(s, .6f, 1.4f);
            }
            else Block(spot.transform, "Shed body", new Vector3(0, 1f, 0), new Vector3(1.8f, 2f, 1.3f), steel, false, 1f);
            var box = spot.gameObject.AddComponent<BoxCollider>(); box.center = new Vector3(0, 1f, 0); box.size = new Vector3(1.8f, 2f, 1.3f);
            Block(spot.transform, "Shed roof snow", new Vector3(0, 2.08f, 0), new Vector3(1.9f, .12f, 1.4f), snow, false, 2f, 0, false);
            Marker("LockerExit_" + spot.name, spot.entryPoint.position);
        }

        /// <summary>A bare winter tree: trunk and forking branches with snow along the tops.</summary>
        static void BareTree(Transform parent, Vector3 foot, float height)
        {
            var bark = new Mb(1f); var snowy = new Mb(1f);
            var g = Group(parent, "Bare tree");
            bark.Cylinder(foot, .16f, height * .45f, 8);
            Branches(bark, snowy, foot + Vector3.up * height * .45f, Vector3.up, height * .55f, .13f, 3);
            Merged(g, "Bark", Pbr("Bark", "Bark001", new Color(.42f, .38f, .35f), .1f), bark);
            Merged(g, "Branch snow", snow, snowy, false);
            Solid(g, "Trunk", foot + Vector3.up * 1.2f, new Vector3(.36f, 2.4f, .36f));
        }

        static void Branches(Mb bark, Mb snowy, Vector3 from, Vector3 dir, float length, float radius, int depth)
        {
            int forks = depth == 3 ? 4 : 3;
            for (int i = 0; i < forks; i++)
            {
                var d = Quaternion.Euler(Rand(18f, 42f), i * (360f / forks) + Rand(-25f, 25f), 0) * dir;
                d = Vector3.Lerp(d, Vector3.up, .35f).normalized;
                float len = length * Rand(.45f, .7f);
                var to = from + d * len;
                var rot = Quaternion.LookRotation(d) * Quaternion.Euler(90, 0, 0);
                bark.Box((from + to) * .5f, new Vector3(radius * 1.6f, len, radius * 1.6f), rot);
                if (depth <= 2) snowy.Box((from + to) * .5f + Vector3.up * radius * .9f, new Vector3(radius * 1.7f, len * .9f, radius * .6f), rot);
                if (depth > 1) Branches(bark, snowy, to, d, len, radius * .6f, depth - 1);
            }
        }
    }
}
#endif
