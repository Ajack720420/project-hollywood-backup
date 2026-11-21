#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using ProjectHollywood.Editor.FreakwoodHills;
using ProjectHollywood.Gameplay;
using UnityEngine;
using UnityEngine.Rendering;
using L = ProjectHollywood.Gameplay.CristalLakeLayout;
using Box = System.ValueTuple<UnityEngine.Vector3, UnityEngine.Vector3, UnityEngine.Quaternion>;

namespace ProjectHollywood.Editor.CristalLake
{
    // The north shore: the lodge (great room, studio control room, label office, kitchen, bunk room, the hall out to the drive),
    // its lake porch, the white party's marquee on the lawn below it, the lodge drive with the old camp gate and the dead white
    // car, the reality show's production village, and the porta-potties.
    public static partial class CristalLakeBuilder
    {
        static void Lodge()
        {
            var b = L.Lodge; float x0 = b.minX, x1 = b.maxX, z0 = b.minZ, z1 = b.maxZ, floor = L.LodgeFloor, top = L.LodgeWallTop, t = .32f;
            float hallZ = L.LodgeHallZ;
            var lot = Group(lots, "CL_Lot_Lodge");
            var house = Group(lot, "HOUSE");
            var set = new GeoSet(2.24f); var walls = new GeoSet(2.24f);
            var boxes = new List<Box>();
            float S(float y) => floor + y;
            // Outer walls: the front onto the porch (south), the kitchen's side door (east), the hall's back door (north).
            var south = new[]
            {
                Geo.Opening.Square(3.6f, 5.6f, S(.85f), S(2.45f)), Geo.Opening.Square(8.4f, 10.4f, S(.85f), S(2.45f)),
                Geo.Opening.Square(13.3f, 14.7f, floor, S(2.35f)),
                Geo.Opening.Square(17.6f, 19.6f, S(.85f), S(2.45f)), Geo.Opening.Square(22.4f, 24.4f, S(.85f), S(2.45f)),
            };
            var east = new[] { Geo.Opening.Square(2.6f, 4f, floor, S(2.3f)), Geo.Opening.Square(6.2f, 7.6f, S(.9f), S(2.3f)), Geo.Opening.Square(11.6f, 13f, S(.9f), S(2.3f)) };
            var north = new[] { Geo.Opening.Square(3.6f, 5f, S(.9f), S(2.3f)), Geo.Opening.Square(13.3f, 14.7f, floor, S(2.35f)), Geo.Opening.Square(23f, 24.4f, S(.9f), S(2.3f)) };
            var west = new[] { Geo.Opening.Square(2.6f, 4f, S(.9f), S(2.3f)), Geo.Opening.Square(10.4f, 11.8f, S(.9f), S(2.3f)) };
            LogWalls(walls, boxes, x0, z0, x1, z1, floor, top, t, south, east, north, west);
            LogCorners(set, x0, z0, x1, z1, floor, top);
            var fS = South(x0, z0); var fE = East(x1, z0); var fN = North(x1, z1); var fW = West(x0, z1);
            foreach (var o in south.Where(o => o.sill > floor + .1f)) Window(set, fS, o.u0, o.u1, o.sill, o.head, boxes, t, true);
            foreach (var o in east.Where(o => o.sill > floor + .1f)) Window(set, fE, o.u0, o.u1, o.sill, o.head, boxes, t, true);
            foreach (var o in west) Window(set, fW, o.u0, o.u1, o.sill, o.head, boxes, t);
            // The north windows are the back windows the escape planner can open (HOUSE/WINDOWS units).
            var windowsRoot = Group(house, "WINDOWS"); int unit = 0;
            foreach (var o in north.Where(o => o.sill > floor + .1f))
            {
                var g = new GeoSet(1f);
                Window(g, fN, o.u0, o.u1, o.sill, o.head, boxes, t);
                Emit(g, Group(Group(windowsRoot, "Window " + ++unit), "LOD0"), "Lodge back window " + unit);
            }
            Door("Lodge front door", fS.At(13.3f, floor, -.1f), Vector3.right, 1.4f, 2.3f, Vector3.forward, "lodge_front", Vector3.back, true);
            Door("Lodge back door", fN.At(13.3f, floor, -.1f), Vector3.left, 1.4f, 2.3f, Vector3.back, "lodge_back", Vector3.forward);
            Door("Lodge kitchen door", fE.At(2.6f, floor, -.1f), Vector3.forward, 1.4f, 2.3f, Vector3.left, "lodge_kitchen", Vector3.right);
            Floor(set, boxes, x0, z0, x1, z1, floor);
            Ceiling(set, boxes, x0 + t, z0 + t, x1 - t, z1 - t, top);
            // Partitions: control room | great room | kitchen across the front, the office | hall | bunk room across the back.
            Partition(set, boxes, new Vector3(-7f, 0, z0 + t), new Vector3(-7f, 0, hallZ), floor, top, Geo.Opening.Square(4.6f, 6f, floor, S(2.2f)));
            Partition(set, boxes, new Vector3(7f, 0, z0 + t), new Vector3(7f, 0, hallZ), floor, top, Geo.Opening.Square(1.2f, 4.6f, floor, S(2.3f)));
            Partition(set, boxes, new Vector3(x0 + t, 0, hallZ), new Vector3(x1 - t, 0, hallZ), floor, top, Geo.Opening.Square(11.7f - 0f, 15.7f, floor, S(2.6f)));
            Partition(set, boxes, new Vector3(-3f, 0, hallZ), new Vector3(-3f, 0, z1 - t), floor, top, Geo.Opening.Square(2.3f, 3.7f, floor, S(2.2f)));
            Partition(set, boxes, new Vector3(3f, 0, hallZ), new Vector3(3f, 0, z1 - t), floor, top, Geo.Opening.Square(2.3f, 3.7f, floor, S(2.2f)));
            // Roof: a steep cedar gable along the length, a stone chimney through it.
            float ridge = GableRoof(set, x0, z0, x1, z1, top + .02f, 36f, .9f, true, shingle, logWall);
            set[fieldStone].Bevel(new Vector3(-6.6f, (ridge + 1f) * .5f + 2f, 72.4f), new Vector3(1.5f, ridge - 2f, 1.4f), Quaternion.identity, .06f);

            // The great room: fireplace on the control room wall, leather sofas round a rug, the bar along the back.
            Fireplace(set, boxes, new Vector3(-6.93f, floor, 72.2f), Vector3.right, top, true);
            set.FramedRug(-5.6f, 70.6f, .2f, 74.6f, floor, rugRed, walnutOr());
            Sofa(set, boxes, new Vector3(-3.2f, floor, 70.5f), Vector3.forward, 2.6f, leather);
            Sofa(set, boxes, new Vector3(1.2f, floor, 75.1f), Vector3.back, 2.4f, whiteLeather);
            Table(set, boxes, new Vector3(-3.2f, floor, 72.6f), new Vector2(1.3f, .7f), .42f, planks, logEnd);
            Counter(set, boxes, new Vector3(-6.7f, S(0), 77.3f), new Vector3(-2.2f, S(0), 77.3f), .62f, planks, logWall, 1.05f);
            for (int i = 0; i < 9; i++) LodgeBottleShapes.Append(set[Mat("Bottles", new Color(.15f, .35f, .2f), .85f)],new Vector3(-6.3f+i*.45f,S(1.05f),77.45f),.04f,.3f,0);
            var champagne = Mat("ChampagneGold", new Color(.85f, .7f, .35f), .8f, .6f);
            for (int i = 0; i < 4; i++) LodgeBottleShapes.Append(set[champagne],new Vector3(-5.8f+i*.9f,S(1.05f),77.2f),.045f,.34f,3);
            // (Between the front window and the door, not over the glass.)
            foreach (float x in new[] { -2.95f, -1.65f }) Record(set, new Vector3(x, S(2.2f), z0 + t + .02f), Vector3.forward, x > -2f);
            foreach (float z in new[] { 74.5f, 76.5f }) Record(set, new Vector3(6.9f - .08f, S(2f), z), Vector3.left, z > 75f, .6f);
            // The piano, the back bar, the lamps, the mantel, the wagon-wheel chandelier; the control room and office dressing.
            LodgeInterior(set, boxes, house);
            LodgeKitchenAndBunks(set, boxes, house);
            PointLight(house, "Lodge great room light", new Vector3(0f, top - 1.1f, 73f), new Color(1f, .78f, .52f), 4.2f, 13f);   // (polish 2026-11-07: rooms were a dim brown cave, all +35%; +25% again after the scary grade)
            OffGrid(PointLight(house, "Lodge fire glow", new Vector3(-5.6f, S(.6f), 72.2f), new Color(1f, .5f, .2f), 1.2f, 6f));

            // The control room (west front): the desk on the back wall, a couch on the west wall, records everywhere.
            MixingDesk(set, boxes, new Vector3(-10.5f, floor, 76.6f), Vector3.back, 3f);
            Sofa(set, boxes, new Vector3(-13.25f, floor, 71.6f), Vector3.right, 2.4f, leather);
            for (int i = 0; i < 4; i++) Record(set, new Vector3(-12.6f + i * 1.5f, S(2.3f), z0 + t + .02f), Vector3.forward, i % 2 == 0, .5f);
            // Both partition records placed on solid wall bays clear of the Great Room doorway (73.92..75.32).
            foreach (float z in new[] { 71.8f, 76.6f }) Record(set, new Vector3(-7.08f, S(2f), z), Vector3.left, true, .5f);
            var foam = Mat("AcousticFoam", new Color(.08f, .08f, .09f), .05f);
            set[planks].RBox(new Vector3(-13.86f, S(1.95f), 74.3f), new Vector3(.03f, 1.55f, 2.3f));
            for (int i = 0; i < 6; i++) set[foam].RBox(new Vector3(-13.82f, S(1.6f + (i % 2) * .7f), 73.6f + (i / 2) * .7f), new Vector3(.06f, .6f, .6f));
            // Linear matte-black studio ceiling rail over the control room light.
            set[blackPaint].RBox(new Vector3(-10.5f, top - .18f, 73.5f), new Vector3(1.8f, .06f, .12f));
            set[iron].RCylinder(new Vector3(-11.2f, top - .18f, 73.5f), .015f, .18f, 6);
            set[iron].RCylinder(new Vector3(-9.8f, top - .18f, 73.5f), .015f, .18f, 6);
            PointLight(house, "Lodge control room light", new Vector3(-10.5f, top - .85f, 73.5f), new Color(.65f, .76f, 1f), 2.35f, 8.5f);

            // The label office (west back): the deal is signed at the table the match sets here; a safe, a filing cabinet, framed contracts.
            RangerAndWestPropShapes.Append(set[Mat("SafeGreen", new Color(.1f, .14f, .12f), .5f, .5f)], LodgePropShapes.LabelOfficeSafe(floor));
            boxes.Add((new Vector3(-13.4f, S(.55f), 84.2f), new Vector3(.8f, 1.1f, .8f), Quaternion.identity));
            RangerAndWestPropShapes.Append(set[steel], LodgePropShapes.LabelOfficeFilingCabinet(floor));
            boxes.Add((new Vector3(-4.2f, S(.7f), 84.4f), new Vector3(1.6f, 1.4f, .55f), Quaternion.identity));
            // Place framed records clear of the Label Office west window opening (z 81.0..82.4).
            foreach (var (rz, plat) in new[] { (79.15f, false), (80.15f, true), (83.4f, false) }) Record(set, new Vector3(-13.82f, S(2f), rz), Vector3.right, plat, .55f);
            set[signBoard].RBox(new Vector3(-8.5f, S(2.65f), 84.66f), new Vector3(2.8f, .44f, .04f));
            foreach (int sy in new[] { -1, 1 }) set[brass].RBox(new Vector3(-8.5f, S(2.65f) + sy * .21f, 84.64f), new Vector3(2.84f, .025f, .05f));
            SignText(house, "MAKE THE BRAND", new Vector3(-8.5f, S(2.65f), 84.62f), 0f, .04f, new Color(.9f, .75f, .4f));
            // Brass drum chandelier with ceiling canopy, spoke spider & bottom frosted diffuser so it casts warm downward light cleanly.
            var officeHub = new Vector3(-9f, top - .72f, 81.5f);
            set[brass].RCylinder(new Vector3(-9f, top - .03f, 81.5f), .11f, .03f, 12);
            set[iron].RCylinder(officeHub, .018f, .72f, 6);
            set[brass].RLathe(new Vector3(-9f, top - .82f, 81.5f), new[] { new Vector2(.34f, 0f), new Vector2(.3f, .24f) }, 16, false);
            for (int k = 0; k < 4; k++)
            {
                float a = k * Mathf.PI * .5f;
                Tube(set[brass], officeHub, officeHub + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * .3f, .008f, 4, false);
            }
            var drumDiffuser = Mat("OfficeDrumDiffuser", new Color(1f, .92f, .76f), .3f, 0f, null, null, new Color(.95f, .68f, .36f));
            set[drumDiffuser].FaceDisc(new Vector3(-9f, top - .805f, 81.5f), .31f, 16, Vector3.down);
            PointLight(house, "Lodge office lamp", new Vector3(-9f, top - 1.02f, 81.5f), new Color(1f, .82f, .58f), 2.5f, 9.5f);

            // The kitchen (east front): counters on two walls, an island; the bunk room (east back) with two bunks and a wardrobe.
            Counter(set, boxes, new Vector3(13.4f, S(0), 73.6f), new Vector3(13.4f, S(0), 77.4f), .64f, steel, whitePaint);
            Counter(set, boxes, new Vector3(8.2f, S(0), 77.35f), new Vector3(13f, S(0), 77.35f), .62f, steel, whitePaint);
            Counter(set, boxes, new Vector3(8.9f, S(0), 74.5f), new Vector3(11.1f, S(0), 74.5f), .9f, planks, logWall);
            set[steel].Bevel(new Vector3(7.75f, S(1f), 69.7f), new Vector3(.8f, 2f, .75f), Quaternion.identity, .03f);
            boxes.Add((new Vector3(7.75f, S(1f), 69.7f), new Vector3(.8f, 2f, .75f), Quaternion.identity));
            PointLight(house, "Lodge kitchen light", new Vector3(10.5f, top - .6f, 73.5f), new Color(1f, .9f, .75f), 2.6f, 8.5f);
            var blanket = Mat("WoolBlanket", new Color(.42f, .12f, .1f), .1f);
            Bunk(set, boxes, new Vector3(13.25f, floor, 80.3f), Vector3.forward, blanket);
            Bunk(set, boxes, new Vector3(11.6f, floor, 83.75f), Vector3.right, blanket);
            var wardrobe = Hide("Lodge bunk room wardrobe", new Vector3(4.05f, floor, 84.15f), 180f, 1.05f, new Vector3(1.3f, 2.1f, 1.1f));
            set[planks].Bevel(new Vector3(4.05f, S(1.1f), 84.25f), new Vector3(1.3f, 2.2f, .7f), Quaternion.identity, .02f);
            boxes.Add((new Vector3(4.05f, S(1.1f), 84.25f), new Vector3(1.3f, 2.2f, .7f), Quaternion.identity));
            PointLight(house, "Lodge bunk room light", new Vector3(8.5f, top - .6f, 81.5f), new Color(1f, .82f, .6f), 2.4f, 8.5f);

            // The hall: a coat closet to hide in, boots, the reality show's poster.
            Hide("Lodge hall coat closet", new Vector3(2.15f, floor, 84.2f), 180f, 1.05f, new Vector3(1.2f, 2.1f, 1.1f));
            set[planks].Bevel(new Vector3(2.15f, S(1.1f), 84.3f), new Vector3(1.2f, 2.2f, .65f), Quaternion.identity, .02f);
            boxes.Add((new Vector3(2.15f, S(1.1f), 84.3f), new Vector3(1.2f, 2.2f, .65f), Quaternion.identity));
            // Placed centered on the solid north hall pier (z = 83.27), clear of the office doorway, backed by a framed title plaque.
            set[signBoard].RBox(new Vector3(-2.905f, S(1.85f), 83.27f), new Vector3(.03f, .62f, 2.05f));
            foreach (int sy in new[] { -1, 1 }) set[brass].RBox(new Vector3(-2.895f, S(1.85f) + sy * .3f, 83.27f), new Vector3(.04f, .025f, 2.08f));
            SignText(house, "MAKING THE BRAND\nSEASON 1: CRISTAL LAKE", new Vector3(-2.88f, S(1.85f), 83.27f), 270f, .026f, new Color(.95f, .9f, .8f));
            set[iron].RCylinder(new Vector3(0f, top - .48f, 81.5f), .016f, .48f, 6);
            set[brass].RLathe(new Vector3(0f, top - .58f, 81.5f), new[] { new Vector2(.22f, 0f), new Vector2(.08f, .12f) }, 12, false);
            PointLight(house, "Lodge hall light", new Vector3(0f, top - .7f, 81.5f), new Color(1f, .82f, .6f), 1.4f, 5.5f);

            // Receipt spots, guests' starts, a pickup.
            InteriorMarker(new Vector3(2.5f, floor, 71f)); InteriorMarker(new Vector3(-10f, floor, 71.2f)); InteriorMarker(new Vector3(-7f, floor, 82.5f));
            InteriorMarker(new Vector3(9f, floor, 71f)); InteriorMarker(new Vector3(8f, floor, 83.6f));
            guestSpawns.Add(new Vector3(3f, floor + .08f, 76f)); guestSpawns.Add(new Vector3(-10f, floor + .08f, 73.5f)); guestSpawns.Add(new Vector3(7.5f, floor + .08f, 80.5f));
            Pickup("Lodge_Medkit", PickupItemType.Medkit, new Vector3(12.9f, S(.95f), 76.4f));
            Pickup("Lodge_Bat", PickupItemType.BaseballBat, new Vector3(-13.4f, S(1.14f), 84.2f));

            // The porch: a deck along the front, posts, a rail with a gap for the steps, a shed roof.
            var porch = L.LodgePorch;
            Floor(set, boxes, porch.minX, porch.minZ, porch.maxX, z0, floor, deckBoards, 1.2f);
            set[deckBoards].RBox(new Vector3(0f, floor * .5f, porch.minZ - .35f), new Vector3(6f, floor * .5f, .7f));
            boxes.Add((new Vector3(0f, floor * .25f, porch.minZ - .35f), new Vector3(6f, floor * .5f, .7f), Quaternion.identity));
            float roofLow = 3.3f, roofHigh = top + .2f, postZ = porch.minZ + .25f;
            // Posts in pairs either side of the steps (the entry gable stands in front of the middle pair).
            var porchPosts = new[] { -15.6f, -11.5f, -7.4f, -3.3f, 3.3f, 7.4f, 11.5f, 15.6f };
            foreach (float x in porchPosts)
            {
                set[logEnd].RCylinder(new Vector3(x, floor, postZ), .14f, roofLow - floor, 8);
                boxes.Add((new Vector3(x, (floor + roofLow) * .5f, postZ), new Vector3(.3f, roofLow - floor, .3f), Quaternion.identity));
            }
            ShingledPlane(set[shingle], new Vector3(porch.minX - .4f, roofLow, porch.minZ - .4f), new Vector3(porch.maxX + .4f, roofLow, porch.minZ - .4f), new Vector3(porch.minX - .4f, roofHigh, z0), new Vector3(porch.maxX + .4f, roofHigh, z0), new Vector3(0, .95f, -.3f), 5);
            RoofEdge(set, new Vector3(porch.minX - .4f, roofLow, porch.minZ - .4f), new Vector3(porch.maxX + .4f, roofLow, porch.minZ - .4f), Vector3.back);
            RoofEdge(set, new Vector3(porch.minX - .4f, roofLow, porch.minZ - .4f), new Vector3(porch.minX - .4f, roofHigh, z0), Vector3.left);
            RoofEdge(set, new Vector3(porch.maxX + .4f, roofLow, porch.minZ - .4f), new Vector3(porch.maxX + .4f, roofHigh, z0), Vector3.right);
            set[ceilingWood].Quad(new Vector3(porch.minX - .4f, roofLow - .08f, porch.minZ - .4f), new Vector3(porch.maxX + .4f, roofLow - .08f, porch.minZ - .4f), new Vector3(porch.maxX + .4f, roofHigh - .08f, z0), new Vector3(porch.minX - .4f, roofHigh - .08f, z0), new Vector3(0, -.95f, .3f));
            foreach (var (ra, rb) in new[] { (porch.minX + .3f, -3.3f), (3.3f, porch.maxX - .3f) })
                TwigRail(set, boxes, new Vector3(ra, 0f, postZ), new Vector3(rb, 0f, postZ), floor);
            foreach (float x in new[] { porch.minX + .25f, porch.maxX - .25f })
                TwigRail(set, boxes, new Vector3(x, 0f, postZ), new Vector3(x, 0f, z0 - .15f), floor);
            foreach (float x in new[] { -12f, -6.5f, 6.5f, 12f }) Sofa(set, boxes, new Vector3(x, floor, z0 - .7f), Vector3.back, 1.8f, Flint(Mat("RockerWood", new Color(.37f, .33f, .3f), .3f), "Wood095"));
            // The festoon under the porch eave: a wire scalloped between hooks every 1.4 m, a bulb at each low point.
            for (float x = porch.minX; x + 1.4f <= porch.maxX + .1f; x += 1.4f)
            {
                var sag = Sag(new Vector3(x, roofLow - .2f, porch.minZ - .2f), new Vector3(x + 1.4f, roofLow - .2f, porch.minZ - .2f), .06f, 6);
                for (int k = 0; k + 1 < sag.Count; k++) Tube(set[blackPaint], sag[k], sag[k + 1], .006f, 3, false);
                Bulb(set, glowWarm, sag[sag.Count / 2] + Vector3.down * .005f);
            }
            PointLight(house, "Lodge porch practical", new Vector3(0f, roofLow - .4f, 66.8f), new Color(1f, .8f, .5f), 1.4f, 10f);
            // The entry gable over the steps, the porch beam and braces, lanterns, shutters, dormers, the chimney crown.
            LodgeExterior(set, boxes, house, ridge, roofLow, roofHigh, porchPosts);

            EmitHouse(walls, house, "Lodge walls");
            Emit(set, house, "Lodge");
            Colliders(house, "Lodge", boxes);
            house.gameObject.AddComponent<ProjectHollywood.Audio.IndoorShelter>();
            KeepClear(new L.Patch(b.minX - 2.5f, porch.minZ - 2f, b.maxX + 2.5f, b.maxZ + 2.5f), 0f);
        }

        /// <summary>A house's outer walls with the outside renderer named "Walls" under HOUSE/WALLS (HouseLayout's box).</summary>
        static void EmitHouse(GeoSet walls, Transform house, string name)
        {
            var wallsRoot = Group(house, "WALLS");
            foreach (var go in Emit(walls, wallsRoot, name))
                if (go.GetComponent<MeshRenderer>().sharedMaterial == logWall) go.name = "Walls";
        }

        // ---------------------------------------------------------------- the white party on the lawn

        static void PartyLawn()
        {
            var root = Group(lodgeRoot, "The white party");
            var set = new GeoSet(1.5f); var boxes = new List<Box>();
            var m = L.Marquee; float eave = 3.1f, peak = 5.6f;
            // The marquee: white canvas on poles, open sides, a peaked roof in three bays, festoon bulbs under it.
            for (float x = m.minX; x <= m.maxX + .01f; x += (m.maxX - m.minX) / 3f)
                foreach (float z in new[] { m.minZ, m.maxZ })
                {
                    var foot = new Vector3(x, Height(x, z), z);
                    set[whitePaint].RCylinder(foot, .07f, eave - foot.y, 8);
                    boxes.Add((new Vector3(x, eave * .5f, z), new Vector3(.2f, eave, .2f), Quaternion.identity));
                    // Guy ropes out to pegs (shorter on the lodge side so pegs stay well clear of the porch steps).
                    var peg = foot + new Vector3(0, 0, z < 0 || z == m.minZ ? -1.4f : 1f);
                    Tube(set[Mat("GuyRope", new Color(.8f, .78f, .7f), .2f)], foot + Vector3.up * (eave - .2f), peg, .01f, 4, false);
                }
            float zm = (m.minZ + m.maxZ) * .5f;
            for (int bay = 0; bay < 3; bay++)
            {
                float bx0 = m.minX + bay * (m.maxX - m.minX) / 3f, bx1 = bx0 + (m.maxX - m.minX) / 3f, bxm = (bx0 + bx1) * .5f;
                // (The canopy itself is PartyDressing's tension peak.)
                set[whitePaint].RCylinder(new Vector3(bxm, 0f, zm), .1f, peak, 8);
                boxes.Add((new Vector3(bxm, peak * .5f, zm), new Vector3(.24f, peak, .24f), Quaternion.identity));
            }
            // Canopies, scalloped valances, drapes, chandeliers, the balloon arch, roses, the step-and-repeat's truss and ropes.
            PartyDressing(set, boxes, eave, peak);
            foreach (float z in new[] { m.minZ + 1.2f, zm, m.maxZ - 1.2f })
            {
                var sag = Sag(new Vector3(m.minX + .3f, eave - .1f, z), new Vector3(m.maxX - .3f, eave - .1f, z), .35f, 26);
                for (int k = 0; k + 1 < sag.Count; k++) Tube(set[blackPaint], sag[k], sag[k + 1], .006f, 3, false);
                foreach (var p in sag) Bulb(set, glowWarm, p, 1.15f);
            }
            // The dance floor (black and white), the DJ on the lodge side facing the lake, white lounge sets.
            var white = Mat("DanceWhite", new Color(.9f, .9f, .88f), .85f); var black = Mat("DanceBlack", new Color(.03f, .03f, .035f), .9f);
            for (int i = 0; i < 8; i++)
                for (int j = 0; j < 4; j++)
                {
                    float x = -4f + i, z = 56.6f + j;
                    set[(i + j) % 2 == 0 ? white : black].Quad(new Vector3(x, .04f, z), new Vector3(x + 1, .04f, z), new Vector3(x + 1, .04f, z + 1), new Vector3(x, .04f, z + 1), Vector3.up);
                }
            // Flush timber/brass dance floor apron curb round all four edges so it meets the lawn cleanly.
            foreach (int sz in new[] { -1, 1 })
                set[blackPaint].RBox(new Vector3(0f, .025f, sz < 0 ? 56.52f : 60.68f), new Vector3(8.32f, .05f, .16f));
            foreach (int sx in new[] { -1, 1 })
                set[blackPaint].RBox(new Vector3(sx * 4.08f, .025f, 58.6f), new Vector3(.16f, .05f, 4.32f));
            RangerAndWestPropShapes.Append(set[blackPaint], PartyAndStudioFurnishingShapes.WhitePartyDjBoothAndPaStacks());
            // Gold trim frame, bay dividers & warm toe-kick accent on the DJ booth front fascia + focused booth light so the console reads cleanly.
            foreach (int sy in new[] { -1, 1 }) set[gold].RBox(new Vector3(0f, .55f + sy * .42f, 61.49f), new Vector3(2.35f, .025f, .02f));
            foreach (float gx in new[] { -1.16f, -.38f, .38f, 1.16f }) set[gold].RBox(new Vector3(gx, .55f, 61.49f), new Vector3(.025f, .84f, .02f));
            set[glowWarm].RBox(new Vector3(0f, .06f, 61.49f), new Vector3(2.26f, .016f, .016f));
            PointLight(root, "DJ console light", new Vector3(0f, 1.95f, 61.75f), new Color(1f, .82f, .58f), .78f, 4.5f);
            boxes.Add((new Vector3(0f, .55f, 61.9f), new Vector3(2.6f, 1.1f, .8f), Quaternion.identity));
            RangerAndWestPropShapes.Append(set[glowScreen], PartyAndStudioFurnishingShapes.WhitePartyDjScreens());
            RangerAndWestPropShapes.Append(set[Mat("Decks", new Color(.12f, .12f, .13f), .6f, .3f)], PartyAndStudioFurnishingShapes.WhitePartyDjDecks());
            foreach (int s in new[] { -1, 1 })
                boxes.Add((new Vector3(s * 2.4f, .8f, 62.2f), new Vector3(.8f, 1.6f, .7f), Quaternion.identity));
            foreach (var (x, z, yaw) in new[] { (-8.6f, 57.5f, 90f), (8.6f, 57.5f, 270f), (-8.6f, 61f, 90f) })
            {
                Sofa(set, boxes, new Vector3(x, 0f, z), Quaternion.Euler(0, yaw, 0) * Vector3.forward, 2.2f, whiteLeather);
                Table(set, boxes, new Vector3(x + (yaw == 90f ? 1.3f : -1.3f), 0f, z), new Vector2(.6f, .6f), .42f, white, whitePaint);
            }
            foreach (var p in new[] { new Vector3(-6f, 0, 63.6f), new Vector3(6f, 0, 63.6f) })
            {
                set[whitePaint].RCylinder(p, .05f, 1.05f, 8); set[white].RCylinder(p + Vector3.up * 1.05f, .3f, .03f, 12);
                boxes.Add((p + Vector3.up * .55f, new Vector3(.35f, 1.1f, .35f), Quaternion.identity));
            }
            // The champagne tower on its table at the lawn's west end, and the matte-charcoal & gold step-and-repeat for photos.
            Table(set, boxes, new Vector3(-21f, Height(-21f, 58.5f), 58.5f), new Vector2(2f, 1f), .8f, white, whitePaint);
            for (int tier = 0; tier < 5; tier++)
                for (int k = 0; k < 5 - tier; k++)
                    Flute(set, new Vector3(-21f - (4 - tier) * .1f + k * .2f, .8f + tier * .232f, 58.5f));
            var srRot = Quaternion.Euler(0, 20f, 0); float srY = Height(18f, 59.5f);
            var srMat = Mat("StepRepeatMatte", new Color(.08f, .08f, .1f), .08f);
            set[srMat].RBox(new Vector3(18f, srY + 1.44f, 59.5f), new Vector3(4.36f, 2.52f, .06f), srRot);
            foreach (int sy in new[] { -1, 1 }) set[gold].RBox(new Vector3(18f, srY + 1.44f + sy * 1.24f, 59.5f), new Vector3(4.4f, .04f, .085f), srRot);
            foreach (int sx in new[] { -1, 1 }) set[gold].RBox(new Vector3(18f, srY + 1.44f, 59.5f) + srRot * new Vector3(sx * 2.18f, 0f, 0f), new Vector3(.04f, 2.52f, .085f), srRot);
            boxes.Add((new Vector3(18f, srY + 1.35f, 59.5f), new Vector3(4.4f, 2.6f, .2f), srRot));
            for (int i = 0; i < 5; i++) for (int j = 0; j < 3; j++) SignText(root, "MAKE THE BRAND", new Vector3(18f, srY + .68f + j * .76f, 59.5f) + srRot * new Vector3(-1.56f + i * .78f, 0, -.045f), 200f, .016f, new Color(.94f, .8f, .42f));
            PointLight(root, "Step and repeat light", new Vector3(18f, srY + 2.65f, 59.5f) + srRot * new Vector3(0f, 0f, -.55f), new Color(1f, .88f, .68f), .9f, 5.5f);
            // Balanced warm chandelier lights inside each bay's fixture (prevents a bright hotspot burned onto the white canopy).
            PointLight(root, "Marquee light west", new Vector3(-7.3f, eave + .25f, zm), new Color(1f, .82f, .6f), 1.05f, 10.5f);
            PointLight(root, "Marquee light centre", new Vector3(0f, eave + .25f, zm), new Color(1f, .82f, .6f), 1.05f, 10.5f);
            PointLight(root, "Marquee light east", new Vector3(7.3f, eave + .25f, zm), new Color(1f, .82f, .6f), 1.05f, 10.5f);
            PointLight(root, "Champagne tower light", new Vector3(-21f, 2.4f, 57.5f), new Color(1f, .85f, .62f), 1.2f, 7f);
            YardMarker(new Vector3(-6f, 0f, 58f)); YardMarker(new Vector3(-23f, 0f, 62.5f)); YardMarker(new Vector3(20f, 0f, 55f));
            guestSpawns.Add(new Vector3(6f, .1f, 58.5f)); guestSpawns.Add(new Vector3(-14f, .1f, 59f));
            Pickup("Marquee_BabyOil", PickupItemType.BabyOil, new Vector3(-8.6f + 1.3f, .5f, 57.5f));
            Emit(set, root, "White party");
            Colliders(root, "White party", boxes);
            KeepClear(L.PartyLawn, 0f);
        }

        // ---------------------------------------------------------------- the lodge drive, the old camp gate, the dead white car

        static void Drive()
        {
            var root = Group(lodgeRoot, "The lodge drive and the old camp gate");
            var set = new GeoSet(2f); var boxes = new List<Box>();
            // The arch: two log posts and a crossbeam with the camp's old name burnt into a board, faded under the label's banner.
            float z = L.CampArchZ, half = L.DriveHalf + 1.2f;
            foreach (int s in new[] { -1, 1 })
            {
                var foot = new Vector3(s * half, Height(s * half, z) - .3f, z);
                set[bark].RCylinder(foot, .24f, 6.2f, 14);
                boxes.Add((foot + Vector3.up * 3.2f, new Vector3(.5f, 6.4f, .5f), Quaternion.identity));
                // Grounded side buttress brace resting on its own fieldstone plinth + overhead knee brace to the beam.
                var anchor = new Vector3(s * (half + 1.55f), Height(s * (half + 1.55f), z), z);
                set[fieldStone].Bevel(anchor + Vector3.up * .2f, new Vector3(.62f, .52f, .62f), Quaternion.identity, .05f);
                boxes.Add((anchor + Vector3.up * .2f, new Vector3(.62f, .52f, .62f), Quaternion.identity));
                Tube(set[bark], anchor + Vector3.up * .4f, foot + Vector3.up * 4.45f, .12f, 7);
                Tube(set[bark], foot + Vector3.up * 3.95f, new Vector3(s * (half - 1.35f), 5.38f, z), .1f, 7);
            }
            Tube(set[logBark], new Vector3(-half - .6f, 5.4f, z), new Vector3(half + .6f, 5.4f, z), .2f, 14, false);
            foreach (int s in new[] { -1, 1 }) EndGrain(set, new Vector3(s * (half + .6f), 5.4f, z), .2f, 14, new Vector3(s, 0f, 0f));
            set[signBoard].RBox(new Vector3(0f, 4.5f, z), new Vector3(half * 1.7f, 1.1f, .1f));
            foreach (int sy in new[] { -1, 1 }) set[brass].RBox(new Vector3(0f, 4.5f + sy * .56f, z), new Vector3(half * 1.72f, .04f, .13f));
            foreach (int s in new[] { -1, 1 }) Tube(set[iron], new Vector3(s * half * .7f, 5.2f, z), new Vector3(s * half * .7f, 5.05f, z), .015f, 4);
            SignText(root, "CRISTAL LAKE", new Vector3(0f, 4.72f, z - .07f), 0f, .11f, new Color(.86f, .78f, .58f));
            SignText(root, "A WRITING RETREAT  ·  EST. 1997", new Vector3(0f, 4.22f, z - .07f), 0f, .045f, new Color(.78f, .7f, .52f));
            SignText(root, "CRISTAL LAKE", new Vector3(0f, 4.72f, z + .07f), 180f, .11f, new Color(.86f, .78f, .58f));
            SignText(root, "NO PHONES PAST THIS POINT", new Vector3(0f, 4.22f, z + .07f), 180f, .045f, new Color(.78f, .7f, .52f));
            ArchDressing(set, boxes, root, z, half);
            // The dead white car: nose down in the mud off the drive, doors open, headlights still on into the fog. Its own make.
            var car = L.DeadCar; float carYaw = 212f;
            var r = Quaternion.Euler(-4f, carYaw, 3f);
            var cbase = new Vector3(car.x, Height(car.x, car.z) - .12f, car.z);
            // (Polish: it was showroom-clean gloss. Weathered: a duller white, and Flint's rust surface under the paint for pitting and
            // patchy gloss, so it reads as a car left out in the woods.)
            var paint = Flint(Mat("PearlWhitePaint", new Color(.7f, .7f, .67f), .55f, .2f), "Rust001", albedo: false, tiling: 1.5f, normalScale: .5f, contrast: 1.6f);
            var tyre = Mat("Tyre", new Color(.03f, .03f, .03f), .2f);
            Vector3 C(float x, float y, float zz) => cbase + r * new Vector3(x, y, zz);
            DeadCar(set, cbase, r, paint, tyre);
            boxes.Add((C(0, .75f, 0), new Vector3(2.1f, 1.5f, 5.3f), r));
            SignText(root, "MAYBANK", C(0, .9f, -2.68f), carYaw + 180f, .025f, new Color(.7f, .7f, .7f));
            var lamps = Group(root, "Dead car headlights");
            foreach (int s in new[] { -1, 1 }) OffGrid(SpotLight(lamps, "Headlight", C(s * .72f, .72f, 2.8f), r * Vector3.forward + Vector3.down * .05f, new Color(.95f, .92f, .82f), 3.2f, 26f, 38f));
            // The drive's last stretch: wheel ruts, a fallen NO TRESPASSING sign.
            set[signBoard].RBox(new Vector3(-5.6f, .1f, 102.5f), new Vector3(1.2f, .06f, .8f), Quaternion.Euler(0, 30f, 0));
            SignText(root, "PRIVATE\nNO TRESPASSING", new Vector3(-5.6f, .14f, 102.5f), 30f, .03f, new Color(.85f, .2f, .15f), 90f);
            YardMarker(new Vector3(6f, 0f, 101.5f)); YardMarker(new Vector3(-8f, 0f, 90f));
            // A mud puddle round the car.
            Emit(set, root, "Lodge drive");
            Colliders(root, "Lodge drive", boxes);
            KeepClear(car, 4.5f); KeepClear(new Vector3(0f, 0f, z), half + 1.5f);
            KeepClear(L.Forecourt, 1f);
        }

        /// <summary>
        /// The dead car: a long sedan of the camp's own make, drawn from its side profile (hood, raked windscreen, roof, trunk,
        /// wheel arches) extruded across; a glass cabin with its pillars, a chrome grille and trim, wheels with rims, the two
        /// front doors hanging open. Car space: x across, y up, z forward.
        /// </summary>
        static void DeadCar(GeoSet set, Vector3 cbase, Quaternion r, Material paint, Material tyre)
        {
            Vector3 C(float x, float y, float z) => cbase + r * new Vector3(x, y, z);
            Vector3 fwd = r * Vector3.forward, up = r * Vector3.up, right = r * Vector3.right;
            const float halfW = .93f;
            var body = new List<Vector2> { new Vector2(-2.6f, .3f) };
            void Arch(float zc) { for (int i = 0; i <= 6; i++) { float th = Mathf.PI - i * Mathf.PI / 6f; body.Add(new Vector2(zc + Mathf.Cos(th) * .44f, .34f + Mathf.Sin(th) * .44f)); } }
            Arch(-1.65f); Arch(1.6f);
            body.AddRange(new[] { new Vector2(2.6f, .3f), new Vector2(2.7f, .5f), new Vector2(2.64f, .78f), new Vector2(1.9f, .9f), new Vector2(1f, .98f),
                new Vector2(-1.75f, 1f), new Vector2(-2.55f, .95f), new Vector2(-2.72f, .62f) });
            set[paint].RSlab(C(-halfW, 0f, 0f), fwd, up, right, halfW * 2f, body);
            var glassMat = Mat("CarGlass", new Color(.03f, .04f, .05f), .95f);
            var cabin = new List<Vector2> { new Vector2(1f, .97f), new Vector2(.25f, 1.42f), new Vector2(-.95f, 1.44f), new Vector2(-1.75f, .99f) };
            set[glassMat].RSlab(C(-halfW + .16f, 0f, 0f), fwd, up, right, (halfW - .16f) * 2f, cabin);
            var roof = new List<Vector2> { new Vector2(.32f, 1.4f), new Vector2(.22f, 1.46f), new Vector2(-.97f, 1.48f), new Vector2(-1.05f, 1.41f) };
            set[paint].RSlab(C(-halfW + .2f, 0f, 0f), fwd, up, right, (halfW - .2f) * 2f, roof);
            foreach (int s in new[] { -1, 1 })
            {
                float x = s * (halfW - .17f);
                Tube(set[paint], C(x, .98f, 1f), C(x, 1.43f, .25f), .045f, 5);
                Tube(set[paint], C(x, .99f, -.3f), C(x, 1.44f, -.3f), .05f, 5);
                Tube(set[paint], C(x, 1.44f, -.95f), C(x, .99f, -1.75f), .07f, 5);
                // Chrome along the belt line, a dark rocker, the door seams.
                Tube(set[chrome()], C(s * (halfW + .01f), .97f, 1.9f), C(s * (halfW + .01f), .99f, -2.5f), .015f, 4, false);
                set[blackPaint].RBox(C(s * (halfW + .005f), .36f, 0f), new Vector3(.02f, .1f, 2.3f), r);
                foreach (float z in new[] { 1.02f, -.3f, -1.6f }) set[blackPaint].RBox(C(s * (halfW + .006f), .66f, z), new Vector3(.01f, .62f, .012f), r);
                // Wheels: tyre, rim, hub.
                foreach (float z in new[] { 1.6f, -1.65f })
                {
                    var hub = C(s * .84f, .34f, z); var axis = right * s;
                    AxisLathe(set[tyre], hub, axis, new[] { new Vector2(.2f, -.13f), new Vector2(.3f, -.14f), new Vector2(.335f, -.11f), new Vector2(.345f, -.04f), new Vector2(.345f, .04f), new Vector2(.335f, .11f), new Vector2(.3f, .135f), new Vector2(.225f, .13f) }, 22);
                    AxisLathe(set[chrome()], hub, axis, new[] { new Vector2(.225f, .13f), new Vector2(.205f, .115f), new Vector2(.13f, .095f), new Vector2(.06f, .11f), new Vector2(.035f, .125f), new Vector2(0f, .128f) }, 22);
                    for (int k = 0; k < 5; k++)
                    {
                        var q = Quaternion.AngleAxis(k * 72f, axis);
                        set[blackPaint].RBox(hub + axis * .104f + q * (up * .155f), new Vector3(.045f, .07f, .012f), Quaternion.LookRotation(axis, q * up));
                    }
                }
                // Headlights (recessed chrome bezel + warm sealed-beam lens), tail lights, a mirror.
                var headlightLens = Mat("HeadlightLens", new Color(.98f, .92f, .76f), .85f, 0f, null, null, new Color(1.25f, 1.05f, .7f));
                set[blackPaint].RBox(C(s * .62f, .72f, 2.65f), new Vector3(.42f, .18f, .05f), r);
                set[chrome()].RBox(C(s * .62f, .72f, 2.66f), new Vector3(.39f, .155f, .04f), r);
                set[headlightLens].Bevel(C(s * .62f, .72f, 2.675f), new Vector3(.34f, .115f, .03f), r, .015f);
                set[glowRed].Bevel(C(s * .7f, .8f, -2.69f), new Vector3(.34f, .1f, .04f), r, .02f);
                set[paint].Bevel(C(s * (halfW + .08f), 1.04f, .85f), new Vector3(.14f, .1f, .2f), r, .03f);
                // The front door hangs open on its hinge at the windscreen's foot.
                var hinge = C(s * halfW, 0f, .98f);
                var dr = r * Quaternion.Euler(0f, s * 58f, 0f);
                var door = new List<Vector2> { new Vector2(0f, .34f), new Vector2(0f, .97f), new Vector2(-1.25f, .99f), new Vector2(-1.25f, .36f) };
                set[paint].RSlab(hinge, dr * Vector3.forward, up, dr * Vector3.right * s, .07f, door);
                var frame = new List<Vector2> { new Vector2(0f, .97f), new Vector2(-.7f, 1.4f), new Vector2(-1.22f, 1.4f), new Vector2(-1.22f, .99f) };
                Tube(set[chrome()], hinge + dr * (Vector3.forward * 0f) + up * .97f, hinge + dr * (Vector3.forward * -.7f) + up * 1.38f, .015f, 4, false);
                Tube(set[chrome()], hinge + dr * (Vector3.forward * -.7f) + up * 1.38f, hinge + dr * (Vector3.forward * -1.22f) + up * 1.38f, .015f, 4, false);
            }
            // The grille, its slats, a chrome bar under it and the bumpers.
            set[chrome()].RBox(C(0f, .62f, 2.69f), new Vector3(.95f, .3f, .03f), r);
            for (int i = 0; i < 6; i++) set[blackPaint].RBox(C(0f, .5f + i * .045f, 2.705f), new Vector3(.9f, .018f, .01f), r);
            set[chrome()].RBox(C(0f, .42f, 2.72f), new Vector3(1.75f, .08f, .06f), r);
            set[chrome()].RBox(C(0f, .5f, -2.74f), new Vector3(1.7f, .08f, .06f), r);
        }

        static Material chromeMat;
        static Material chrome() => chromeMat ? chromeMat : chromeMat = Mat("Chrome", new Color(.78f, .8f, .82f), .88f, 1f);

        // ---------------------------------------------------------------- the reality show's production village

        static void Production()
        {
            var root = Group(lodgeRoot, "Making the Brand production village");
            var set = new GeoSet(2f); var boxes = new List<Box>();
            // Satin cream fibreglass (the old sheet-metal photo read as bright noise at night); seams and a rub rail are modelled.
            var trailerWhite = Flint(Mat("TrailerWhite", new Color(.47f, .455f, .42f), .42f, .05f), "Plastic016A", albedo: false, tiling: 2f, normalScale: .6f);
            void Trailer(Vector3 c, float yaw, string label)
            {
                var r = Quaternion.Euler(0, yaw, 0);
                c.y = Height(c.x, c.z);
                TrailerBody(set, c, r, trailerWhite);
                // Framed entrance placard + awning bulkhead lamp so trailer names & entries read clearly at night.
                var aluTrim = Mat("TrailerAlu", new Color(.6f, .61f, .62f), .6f, .8f);
                set[signBoard].RBox(c + r * new Vector3(1.48f, 2.45f, -2.15f), new Vector3(.03f, .34f, 1.25f), r);
                foreach (int sy in new[] { -1, 1 }) set[aluTrim].RBox(c + r * new Vector3(1.49f, 2.45f + sy * .165f, -2.15f), new Vector3(.035f, .02f, 1.27f), r);
                SignText(root, label, c + r * new Vector3(1.51f, 2.45f, -2.15f), yaw + 270f, .028f, new Color(.94f, .86f, .64f));
                set[iron].RBox(c + r * new Vector3(1.5f, 2.75f, -1f), new Vector3(.08f, .06f, .24f), r);
                set[glowWarm].RBox(c + r * new Vector3(1.55f, 2.74f, -1f), new Vector3(.04f, .05f, .18f), r);
                PointLight(root, label + " awning light", c + r * new Vector3(2.1f, 2.6f, -1f), new Color(1f, .84f, .6f), .95f, 6.5f);
                boxes.Add((c + Vector3.up * 1.6f, new Vector3(3.1f, 3.2f, 11.1f), r));
                KeepClear(c, 6.5f);
            }
            Trailer(new Vector3(33f, 0f, 82.5f), 90f, "TALENT");
            Trailer(new Vector3(40f, 0f, 72.5f), 90f, "VIDEO VILLAGE");
            Trailer(new Vector3(27f, 0f, 88.2f), 90f, "HAIR & MAKEUP");
            // The confession booth: a framed dark booth with crimson curtain, glowing red neon edge strips, step deck & interior booth light.
            var boothAt = new Vector3(25.5f, Height(25.5f, 76f), 76f);
            var booth = Hide("Confession booth", boothAt, 90f, 1.1f, new Vector3(1.4f, 2.2f, 1.4f));
            var br = Quaternion.Euler(0, 90f, 0);
            set[deckBoards].RBox(boothAt + Vector3.up * .035f, new Vector3(1.62f, .07f, 1.62f), br);
            foreach (var (o, sz) in new[] { (new Vector3(0, 1.2f, -.7f), new Vector3(1.5f, 2.4f, .06f)), (new Vector3(-.72f, 1.2f, 0), new Vector3(.06f, 2.4f, 1.4f)), (new Vector3(.72f, 1.2f, 0), new Vector3(.06f, 2.4f, 1.4f)), (new Vector3(0, 2.42f, 0), new Vector3(1.5f, .06f, 1.5f)) })
            {
                set[blackPaint].RBox(boothAt + br * o, sz, br);
                boxes.Add((boothAt + br * o, sz, br));
            }
            foreach (int sx in new[] { -1, 1 })
            {
                set[walnutOr()].RBox(boothAt + br * new Vector3(sx * .74f, 1.22f, .7f), new Vector3(.08f, 2.44f, .08f), br);
                set[glowRed].RBox(boothAt + br * new Vector3(sx * .68f, 1.25f, .73f), new Vector3(.02f, 1.95f, .02f), br);
            }
            set[Mat("BoothCurtain", new Color(.36f, .03f, .05f), .25f)].RBox(boothAt + br * new Vector3(.4f, 1.2f, .7f), new Vector3(.6f, 2.3f, .03f), br);
            set[glowRed].RBox(boothAt + br * new Vector3(0, 2.25f, .72f), new Vector3(.12f, .06f, .02f), br);
            var confessionalSign = SignText(root, "CONFESSIONAL", boothAt + br * new Vector3(0, 2.62f, .76f), 270f, .04f, new Color(.98f, .18f, .14f));
            confessionalSign.characterSize = .0134f; // Fit the existing signboard.
            set[signBoard].RBox(boothAt + br * new Vector3(0, 2.62f, .74f), new Vector3(1.44f, .32f, .035f), br);
            foreach (int sy in new[] { -1, 1 }) set[brass].RBox(boothAt + br * new Vector3(0, 2.62f + sy * .155f, .745f), new Vector3(1.46f, .02f, .04f), br);
            OffGrid(PointLight(root, "Confession booth light", boothAt + br * new Vector3(-.15f, 1.9f, .18f), new Color(.96f, .28f, .24f), .95f, 4.8f));
            // Director's chairs, light stands, cable runs, a craft-services table, cameras pointed at the woods.
            RangerAndWestPropShapes.Append(set[planks], PartyAndStudioFurnishingShapes.DirectorsChairsPlanks());
            RangerAndWestPropShapes.Append(set[blackPaint], PartyAndStudioFurnishingShapes.DirectorsChairsBlack());
            for (int i = 0; i < 3; i++)
            {
                var p = new Vector3(36f + i * 1.2f, 0f, 77.2f); p.y = Height(p.x, p.z);
                boxes.Add((p + Vector3.up * .5f, new Vector3(.6f, 1f, .6f), Quaternion.identity));
            }
            Table(set, boxes, new Vector3(45f, Height(45f, 76f), 76f), new Vector2(2f, .8f), .78f, whitePaint, steel, 90f);
            TripodCamera(set, new Vector3(30f, Height(30f, 70f), 70f), 220f);
            TripodCamera(set, new Vector3(46f, Height(46f, 86f), 86f), 40f);
            foreach (var p in new[] { new Vector3(37f, 0, 66.8f), new Vector3(47f, 0, 88.5f) })
            {
                var f = new Vector3(p.x, Height(p.x, p.z), p.z);
                set[blackPaint].RCylinder(f, .03f, 2.6f, 6);
                set[Mat("LedPanel", new Color(.9f, .95f, 1f), .5f, 0f, null, null, new Color(2.2f, 2.4f, 2.8f))].RBox(f + Vector3.up * 2.7f, new Vector3(.6f, .4f, .05f), Quaternion.Euler(20f, p.z < 80f ? 200f : 30f, 0));
                OffGrid(SpotLight(root, "Work light", f + Vector3.up * 2.7f, Quaternion.Euler(20f, p.z < 80f ? 200f : 30f, 0) * Vector3.forward + Vector3.down * .3f, new Color(.85f, .9f, 1f), 2.6f, 18f, 70f));
            }
            YardMarker(new Vector3(36f, 0f, 76f)); YardMarker(new Vector3(30f, 0f, 92f));
            guestSpawns.Add(new Vector3(42f, 0f, 78f));
            Pickup("Production_EnergyDrink", PickupItemType.EnergyDrink, new Vector3(45f, Height(45f, 76f) + .82f, 76.2f));
            PortaPotty(root, set, new Vector3(23.5f, 0f, 70.5f), 270f);
            PortaPotty(root, set, new Vector3(-29.5f, 0f, 61f), 90f);
            PortaPotty(root, set, new Vector3(14.5f, 0f, -55.5f), 0f);
            ProductionDressing(set, boxes, root);
            Emit(set, root, "Production village");
            Colliders(root, "Production village", boxes);
        }

        /// <summary>
        /// A production trailer (trailer space: x across, the door side +x; y up; z along, the hitch at +z): a rounded body drawn
        /// from its side profile, a stripe, windows in frames (one lit), the door with its fold-down steps, wheels under fenders,
        /// the A-frame hitch and its jack, the roof air-conditioner, an awning over the door.
        /// </summary>
        static void TrailerBody(GeoSet set, Vector3 c, Quaternion r, Material skin)
        {
            Vector3 T(float x, float y, float z) => c + r * new Vector3(x, y, z);
            Vector3 fwd = r * Vector3.forward, right = r * Vector3.right;
            const float halfW = 1.45f, z0 = -5.5f, z1 = 5.5f, y0 = .65f, y1 = 3.25f, round = .42f;
            var outline = new List<Vector2>();
            void Corner(float cz, float cy, float from)
            {
                for (int i = 0; i <= 4; i++) { float th = (from + i * 22.5f) * Mathf.Deg2Rad; outline.Add(new Vector2(cz + Mathf.Cos(th) * round, cy + Mathf.Sin(th) * round)); }
            }
            Corner(z0 + round, y0 + round, 180f); Corner(z1 - round, y0 + round, 270f); Corner(z1 - round, y1 - round, 0f); Corner(z0 + round, y1 - round, 90f);
            set[skin].RSlab(T(-halfW, 0f, 0f), fwd, Vector3.up, right, halfW * 2f, outline);
            var stripe = Mat("TrailerStripe", new Color(.32f, .05f, .07f), .5f);
            set[stripe].RSlab(T(-halfW - .01f, 0f, 0f), fwd, Vector3.up, right, halfW * 2f + .02f,
                new[] { new Vector2(z0 + .05f, 1.55f), new Vector2(z1 - .05f, 1.55f), new Vector2(z1 - .05f, 1.72f), new Vector2(z0 + .05f, 1.72f) });
            // Panel seams down both sides and across the roof, a chrome rub rail, a grimy skirt along the bottom.
            var seam = Mat("TrailerSeam", new Color(.22f, .21f, .2f), .3f);
            var grime = Mat("TrailerGrime", new Color(.3f, .27f, .23f), .25f);
            foreach (int s in new[] { -1, 1 })
            {
                for (float z = z0 + 1.1f; z < z1 - .5f; z += 1.22f)
                    set[seam].RBox(T(s * (halfW + .006f), (y0 + y1) * .5f, z), new Vector3(.012f, y1 - y0 - round * 2f, .025f), r);
                Tube(set[chrome()], T(s * (halfW + .02f), 1.2f, z0 + .2f), T(s * (halfW + .02f), 1.2f, z1 - .2f), .022f, 5);
                set[grime].RBox(T(s * (halfW + .004f), y0 + .2f, 0f), new Vector3(.01f, .32f, z1 - z0 - round * 2f), r);
            }
            for (float z = z0 + 1.1f; z < z1 - .5f; z += 1.22f)
                set[seam].RBox(T(0f, y1 + .006f, z), new Vector3(halfW * 2f - round * 2f, .012f, .025f), r);
            var lit = Mat("LitWindow", new Color(.95f, .68f, .38f), .85f, 0f, null, null, new Color(.75f, .46f, .2f));
            var alu = Mat("TrailerAlu", new Color(.6f, .61f, .62f), .6f, .8f);
            foreach (int s in new[] { -1, 1 })
                foreach (float z in new[] { -3.6f, .9f, 3.6f })
                {
                    bool glow = s > 0 && z > 3f;
                    set[blackPaint].RBox(T(s * (halfW + .004f), 2.3f, z), new Vector3(.02f, .78f, 1.26f), r);
                    set[glow ? lit : glass].RBox(T(s * (halfW + .012f), 2.3f, z), new Vector3(.02f, .72f, 1.2f), r);
                    if (glow) for (int k = -2; k <= 2; k++) set[cream].RBox(T(s * (halfW + .022f), 2.3f + k * .11f, z), new Vector3(.006f, .025f, 1.16f), r);
                    float o = s * (halfW + .024f);
                    foreach (int v in new[] { -1, 1 })
                    {
                        set[alu].RBox(T(o, 2.3f + v * .385f, z), new Vector3(.03f, .05f, 1.3f), r);
                        set[alu].RBox(T(o, 2.3f, z + v * .625f), new Vector3(.03f, .82f, .05f), r);
                    }
                    set[alu].RBox(T(s * (halfW + .02f), 2.3f, z + .05f), new Vector3(.024f, .72f, .035f), r);
                    set[alu].RBox(T(s * (halfW + .036f), 2.73f, z), new Vector3(.055f, .025f, 1.38f), r);
                }
            // End-cap red reflector strips so parked trailer ends read with depth.
            foreach (int sz in new[] { -1, 1 })
                foreach (int sx in new[] { -1, 1 })
                    set[glowRed].RBox(T(sx * 1.1f, .95f, sz > 0 ? z1 + .01f : z0 - .01f), new Vector3(.24f, .06f, .02f), r);
            // The door, the steps folded down, twin stair handrails.
            set[Mat("TrailerDoor", new Color(.55f, .56f, .58f), .45f, .2f)].RBox(T(halfW + .015f, 1.65f, -1f), new Vector3(.025f, 1.95f, .85f), r);
            set[glass].RBox(T(halfW + .03f, 2.3f, -1f), new Vector3(.01f, .45f, .5f), r);
            foreach (int sz in new[] { -1, 1 }) Tube(set[chrome()], T(halfW + .08f, 1.15f, -1f + sz * .48f), T(halfW + .08f, 2.08f, -1f + sz * .48f), .018f, 4);
            for (int k = 0; k < 2; k++) set[steel].RBox(T(halfW + .25f + k * .25f, .55f - k * .22f, -1f), new Vector3(.3f, .04f, .7f), r);
            // Chassis, fenders and wheels.
            set[blackPaint].RBox(T(0f, .5f, 0f), new Vector3(2.5f, .2f, 10.6f), r);
            var tyre = Mat("Tyre", new Color(.03f, .03f, .03f), .2f);
            foreach (float z in new[] { -1.15f, 1.15f })
                foreach (int s in new[] { -1, 1 })
                {
                    Tube(set[tyre], T(s * 1.12f, .38f, z), T(s * 1.38f, .38f, z), .36f, 12);
                    set[chrome()].RBox(T(s * 1.39f, .38f, z), new Vector3(.01f, .28f, .28f), r);
                }
            // The A-frame hitch with its jack.
            foreach (int s in new[] { -1, 1 }) Tube(set[blackPaint], T(s * .9f, .55f, z1 - .1f), T(0f, .5f, z1 + 1.6f), .06f, 5);
            set[blackPaint].RBox(T(0f, .5f, z1 + 1.7f), new Vector3(.18f, .12f, .3f), r);
            Tube(set[steel], T(0f, .1f, z1 + 1.2f), T(0f, .75f, z1 + 1.2f), .05f, 6);
            set[steel].RBox(T(0f, .06f, z1 + 1.2f), new Vector3(.25f, .04f, .25f), r);
            // The roof air-conditioner, a vent.
            set[whitePaint].Bevel(T(0f, y1 + .15f, 1.5f), new Vector3(.8f, .3f, 1.05f), r, .06f);
            for (int k = 0; k < 6; k++) set[blackPaint].RBox(T(.41f, y1 + .15f, 1.12f + k * .15f), new Vector3(.01f, .2f, .04f), r);
            set[whitePaint].Bevel(T(0f, y1 + .06f, -3f), new Vector3(.45f, .12f, .45f), r, .03f);
            // The awning over the door, rolled out on two poles.
            var awning = Mat("AwningStripe", new Color(.18f, .2f, .26f), .2f, 0f, null, Tex(WpTex + "Fabric076", "_NormalGL"), null, .4f);
            Vector3 a0 = T(halfW + .05f, 2.95f, -3.2f), a1 = T(halfW + .05f, 2.95f, 1.6f), b0 = T(halfW + 2.2f, 2.45f, -3.2f), b1 = T(halfW + 2.2f, 2.45f, 1.6f);
            set[awning].Quad(a0, a1, b1, b0, (r * new Vector3(.2f, 1f, 0f)).normalized);
            set[awning].Quad(a0, a1, b1, b0, (r * new Vector3(-.2f, -1f, 0f)).normalized);
            foreach (float z in new[] { -3.1f, 1.5f }) Tube(set[steel], T(halfW + 2.15f, 0f, z), T(halfW + 2.15f, 2.45f, z), .025f, 5);
        }

        /// <summary>A porta-potty (a hiding spot): a plastic box with a door facing <paramref name="yaw"/>, a vent, the brand stencilled on.</summary>
        static void PortaPotty(Transform root, GeoSet set, Vector3 at, float yaw)
        {
            at.y = Height(at.x, at.z);
            var r = Quaternion.Euler(0, yaw, 0);
            var shell = Mat("PortaPottyBlue", new Color(.1f, .2f, .4f), .4f);
            var boxes = new List<Box>();
            foreach (var (o, sz) in new[] { (new Vector3(0, 1.15f, -.6f), new Vector3(1.2f, 2.3f, .06f)), (new Vector3(-.6f, 1.15f, 0), new Vector3(.06f, 2.3f, 1.2f)), (new Vector3(.6f, 1.15f, 0), new Vector3(.06f, 2.3f, 1.2f)), (new Vector3(0, 2.32f, 0), new Vector3(1.26f, .1f, 1.26f)), (new Vector3(0, .05f, 0), new Vector3(1.2f, .1f, 1.2f)) })
            {
                set[shell].RBox(at + r * o, sz, r);
                boxes.Add((at + r * o, sz, r));
            }
            set[Mat("PortaPottyDoor", new Color(.85f, .85f, .8f), .4f)].RBox(at + r * new Vector3(0, 1.1f, .6f), new Vector3(1.05f, 2.05f, .05f), r);
            set[Mat("PortaPottyRoof", new Color(.82f, .82f, .78f), .45f)].RLathe(at + Vector3.up * 2.36f, new[] { new Vector2(.72f, 0f), new Vector2(.6f, .12f), new Vector2(.3f, .22f), new Vector2(0f, .25f) }, 12);
            Tube(set[blackPaint], at + r * new Vector3(-.4f, 2.2f, -.45f), at + r * new Vector3(-.4f, 2.85f, -.45f), .05f, 6);
            set[blackPaint].RLathe(at + r * new Vector3(-.4f, 2.85f, -.45f), new[] { new Vector2(.1f, 0f), new Vector2(0f, .08f) }, 6);
            foreach (float y in new[] { .6f, 1.6f }) set[blackPaint].RBox(at + r * new Vector3(.5f, y, .625f), new Vector3(.08f, .14f, .02f), r);
            SignText(root, "DOOKIE\nSTATION", at + r * new Vector3(0, 1.75f, .64f), yaw + 180f, .03f, new Color(.1f, .1f, .1f));
            Hide("Porta-potty " + at.x.ToString("0"), at + Vector3.up * .1f, yaw, 1.15f, new Vector3(1.1f, 2.1f, 1.2f));
            Colliders(root, "Porta-potty", boxes);
            KeepClear(at, 2.2f);
        }
    }
}
#endif
