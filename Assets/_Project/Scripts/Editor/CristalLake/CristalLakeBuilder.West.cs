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
    // Out in the woods: the fire tower (a climb to a lookout cab, the stairs a dead end with Diddy at the bottom), the ranger
    // station with the camp's only landline, the generator shed on the dark side of the lake, the VIP clearing (a white leather
    // couch, a crystal chandelier hung from a pine, the picnic table with a contract, a gold pen and a lantern), the guests'
    // bell tents, and the footbridge where the trail crosses the creek.
    public static partial class CristalLakeBuilder
    {
        static void Ramp(GeoSet set, List<Box> boxes, Vector3 foot, Vector3 top, float width)
        {
            var run = top - foot; var flat = new Vector3(run.x, 0, run.z); float length = run.magnitude;
            var rot = Quaternion.LookRotation(run.normalized, Vector3.up);
            var up = rot * Vector3.up;
            boxes.Add(((foot + top) * .5f - up * .1f, new Vector3(width, .2f, length), rot));
            int steps = Mathf.Max(2, Mathf.RoundToInt(run.y / .24f));
            var dir = flat.normalized; float tread = flat.magnitude / steps, riser = run.y / steps;
            var yaw = Quaternion.LookRotation(dir);
            for (int i = 0; i < steps; i++)
            {
                var c = foot + dir * (tread * (i + .5f)) + Vector3.up * (riser * (i + 1) - .03f);
                set[planks].Box(c, new Vector3(width, .06f, tread + .02f), yaw);
            }
            foreach (int s in new[] { -1, 1 })
            {
                var side = Vector3.Cross(Vector3.up, dir) * (s * width * .5f);
                Tube(set[steel], foot + side + Vector3.up * .1f, top + side + Vector3.up * .1f, .05f, 6);
                Tube(set[steel], foot + side + Vector3.up * 1f, top + side + Vector3.up * 1f, .025f, 6);
            }
        }

        static void FireTower()
        {
            var root = Group(westRoot, "The fire tower");
            var set = new GeoSet(1.5f); var boxes = new List<Box>();
            var c = L.FireTower; float deck = L.TowerDeck, cab = deck + 2.5f;
            float dx0 = c.x - 2f, dx1 = c.x + 2f, dz0 = c.z - 2f, dz1 = c.z + 2f;
            // Four steel legs splayed out to the ground, braced.
            var feet = new List<Vector3>(); var tops = new List<Vector3>();
            foreach (int sx in new[] { -1, 1 }) foreach (int sz in new[] { -1, 1 })
                {
                    var f = new Vector3(c.x + sx * 2.7f, -.2f, c.z + sz * 2.7f); var tp = new Vector3(c.x + sx * 1.9f, deck, c.z + sz * 1.9f);
                    feet.Add(f); tops.Add(tp);
                    Tube(set[steel], f, tp, .09f, 6);
                    set[fieldStone].Box(f + Vector3.up * .2f, new Vector3(.7f, .5f, .7f));
                    boxes.Add((f + Vector3.up * 1.1f, new Vector3(.5f, 2.2f, .5f), Quaternion.identity));
                }
            for (int i = 0; i < 4; i++)
            {
                int j = new[] { 1, 3, 0, 2 }[i];
                for (float t = 0f; t < .99f; t += .5f)
                {
                    var a0 = Vector3.Lerp(feet[i], tops[i], t); var a1 = Vector3.Lerp(feet[i], tops[i], t + .5f);
                    var b0 = Vector3.Lerp(feet[j], tops[j], t); var b1 = Vector3.Lerp(feet[j], tops[j], t + .5f);
                    Tube(set[steel], a0, b1, .03f, 4); Tube(set[steel], b0, a1, .03f, 4); Tube(set[steel], a1, b1, .04f, 4);
                }
            }
            // Two flights up the south side with a landing between, a landing onto the deck.
            float sz0 = dz0 - 1.75f, sz1 = dz0 - .65f, szm = (sz0 + sz1) * .5f;
            var aFoot = new Vector3(c.x - 10f, 0f, szm); var aTop = new Vector3(c.x - 5.6f, deck * .5f, szm);
            var bFoot = new Vector3(c.x - 4.4f, deck * .5f, szm); var bTop = new Vector3(c.x, deck, szm);
            Ramp(set, boxes, aFoot, aTop, 1.1f); Ramp(set, boxes, bFoot, bTop, 1.1f);
            set[planks].Box(new Vector3(c.x - 5f, deck * .5f - .05f, szm), new Vector3(1.2f, .1f, 1.1f));
            boxes.Add((new Vector3(c.x - 5f, deck * .5f - .1f, szm), new Vector3(1.2f, .2f, 1.1f), Quaternion.identity));
            set[planks].Box(new Vector3(c.x + 1f, deck - .05f, (sz0 + dz0) * .5f), new Vector3(2f, .1f, dz0 - sz0));
            boxes.Add((new Vector3(c.x + 1f, deck - .1f, (sz0 + dz0) * .5f), new Vector3(2f, .2f, dz0 - sz0), Quaternion.identity));
            boxes.Add((new Vector3(c.x + 2.05f, deck + .55f, (sz0 + dz0) * .5f), new Vector3(.1f, 1.1f, dz0 - sz0), Quaternion.identity));
            boxes.Add((new Vector3(c.x + 1f, deck + .55f, sz0 - .05f), new Vector3(2f, 1.1f, .1f), Quaternion.identity));
            // The deck and the cab: half walls of boards with windows over, a pyramid roof, a gap where the landing comes in.
            set[planks].Span(new Vector3(dx0, deck - .1f, dz0), new Vector3(dx1, deck, dz1));
            boxes.Add((new Vector3(c.x, deck - .1f, c.z), new Vector3(4f, .2f, 4f), Quaternion.identity));
            var board = Mat("TowerBoards", new Color(.55f, .45f, .35f), .25f, 0f, Tex(WpTex + "WoodFloor054", "_Color"), null);
            void HalfWall(Vector3 a, Vector3 b)
            {
                var mid = (a + b) * .5f; var d = b - a; float len = d.magnitude; var rot = Quaternion.LookRotation(Vector3.Cross(d.normalized, Vector3.up));
                set[board].Box(mid + Vector3.up * (deck + .5f), new Vector3(len, 1f, .06f), rot);
                set[glass].Box(mid + Vector3.up * (deck + 1.6f), new Vector3(len, 1.1f, .02f), rot);
                boxes.Add((mid + Vector3.up * (deck + .55f), new Vector3(len, 1.1f, .12f), rot));
            }
            HalfWall(new Vector3(dx0, 0, dz1), new Vector3(dx1, 0, dz1));
            HalfWall(new Vector3(dx0, 0, dz0), new Vector3(dx0, 0, dz1));
            HalfWall(new Vector3(dx1, 0, dz0), new Vector3(dx1, 0, dz1));
            HalfWall(new Vector3(dx0, 0, dz0), new Vector3(c.x, 0, dz0));
            foreach (int sx in new[] { -1, 1 }) foreach (int sz in new[] { -1, 1 }) set[board].Box(new Vector3(c.x + sx * 1.97f, (deck + cab) * .5f, c.z + sz * 1.97f), new Vector3(.08f, cab - deck, .08f));
            var apex = new Vector3(c.x, cab + 1.6f, c.z);
            var eaves = new[] { new Vector3(dx0 - .4f, cab, dz0 - .4f), new Vector3(dx1 + .4f, cab, dz0 - .4f), new Vector3(dx1 + .4f, cab, dz1 + .4f), new Vector3(dx0 - .4f, cab, dz1 + .4f) };
            for (int i = 0; i < 4; i++)
            {
                var p = eaves[i]; var q = eaves[(i + 1) % 4]; var n = Vector3.Cross(q - p, apex - p).normalized; if (n.y < 0) n = -n;
                set[shingle].Tri(p, q, apex, n); set[ceilingWood].Tri(p, q, apex, -n);
            }
            // A lantern up in the cab (a landmark from across the lake), a chair, a map pinned on a board.
            set[lanternGlow].Box(new Vector3(c.x, cab - .3f, c.z), new Vector3(.18f, .26f, .18f));
            OffGrid(PointLight(root, "Fire tower lantern - Wall lantern glow", new Vector3(c.x, cab - .4f, c.z), new Color(1f, .78f, .48f), 1.4f, 10f));
            set[planks].Box(new Vector3(c.x - 1.3f, deck + .45f, c.z + 1.3f), new Vector3(.45f, .05f, .45f));
            set[signBoard].Box(new Vector3(c.x, deck + 1.3f, dz1 - .08f), new Vector3(1.4f, 1f, .04f));
            SignText(root, "LOOKOUT\nREPORT ALL LEAKS", new Vector3(c.x, deck + 1.3f, dz1 - .11f), 180f, .03f, new Color(.95f, .9f, .8f));
            var sign = new Vector3(c.x + 4.8f, 0f, c.z + 3f);
            set[signBoard].Box(sign + Vector3.up * 1.6f, new Vector3(1.8f, 1.1f, .08f), Quaternion.Euler(0, 70f, 0));
            foreach (int s in new[] { -1, 1 }) set[logEnd].Cylinder(sign + Quaternion.Euler(0, 70f, 0) * new Vector3(s * .7f, 0, 0), .06f, 1.2f, 6);
            SignText(root, "VIBE DANGER TODAY\nEXTREME", sign + Vector3.up * 1.6f + Quaternion.Euler(0, 70f, 0) * new Vector3(0, 0, -.05f), 70f, .04f, new Color(.95f, .45f, .1f));
            YardMarker(new Vector3(c.x + 5f, 0f, c.z - 5.5f)); YardMarker(new Vector3(c.x - 3.5f, 0f, c.z + 6.5f));
            Pickup("FireTower_Bat", PickupItemType.BaseballBat, new Vector3(c.x + 1f, .1f, c.z + 3.6f));
            // Window frames, shutters, roof hardware, the firefinder, the hoist, the stair-foot light.
            FireTowerDressing(set, boxes, root);
            Emit(set, root, "Fire tower");
            Colliders(root, "Fire tower", boxes);
            KeepClear(c, 7f); KeepClear(new Vector3(c.x - 6f, 0, szm), 5f);
        }

        static void RangerStation()
        {
            var b = L.RangerStation; float x0 = b.minX, x1 = b.maxX, z0 = b.minZ, z1 = b.maxZ, floor = L.RangerFloor, top = L.RangerWallTop, t = .26f;
            var lot = Group(lots, "CL_Lot_RangerStation");
            var house = Group(lot, "HOUSE");
            var set = new GeoSet(2.24f); var walls = new GeoSet(2.24f); var boxes = new List<Box>();
            float S(float y) => floor + y;
            var south = new[] { Geo.Opening.Square(4f, 5.2f, S(.95f), S(2.1f)) };
            var east = new[] { Geo.Opening.Square(1f, 2f, S(.95f), S(2.1f)), Geo.Opening.Square(3.3f, 4.7f, floor, S(2.2f)), Geo.Opening.Square(6f, 7f, S(.95f), S(2.1f)) };
            var north = new[] { Geo.Opening.Square(4.4f, 5.6f, S(.95f), S(2.1f)) };
            var west = new[] { Geo.Opening.Square(1.5f, 2.6f, S(.95f), S(2.1f)), Geo.Opening.Square(5.4f, 6.5f, S(.95f), S(2.1f)) };
            LogWalls(walls, boxes, x0, z0, x1, z1, floor, top, t, south, east, north, west);
            LogCorners(set, x0, z0, x1, z1, floor, top);
            var fS = South(x0, z0); var fE = East(x1, z0); var fN = North(x1, z1); var fW = West(x0, z1);
            Window(set, fS, 4f, 5.2f, S(.95f), S(2.1f), boxes, t); Window(set, fN, 4.4f, 5.6f, S(.95f), S(2.1f), boxes, t);
            Window(set, fE, 1f, 2f, S(.95f), S(2.1f), boxes, t, true); Window(set, fE, 6f, 7f, S(.95f), S(2.1f), boxes, t);
            var windowsRoot = Group(house, "WINDOWS"); int unit = 0;
            foreach (var o in west)
            {
                var g = new GeoSet(1f); Window(g, fW, o.u0, o.u1, o.sill, o.head, boxes, t);
                Emit(g, Group(Group(windowsRoot, "Window " + ++unit), "LOD0"), "Ranger station back window " + unit);
            }
            Door("Ranger station door", fE.At(3.3f, floor, -.1f), Vector3.forward, 1.4f, 2.2f, Vector3.left, "ranger", Vector3.right);
            Floor(set, boxes, x0, z0, x1, z1, floor);
            Ceiling(set, boxes, x0 + t, z0 + t, x1 - t, z1 - t, top);
            GableRoof(set, x0, z0, x1, z1, top + .02f, 30f, .7f, false, shingle, logWall);
            // The porch, a flagpole, the sign.
            set[planks].Box(new Vector3(x1 + .8f, floor * .5f, -78f), new Vector3(1.6f, floor, 4f));
            boxes.Add((new Vector3(x1 + .8f, floor * .5f, -78f), new Vector3(1.6f, floor, 4f), Quaternion.identity));
            set[signBoard].Box(new Vector3(x1 + .05f, S(2.55f), -78f), new Vector3(.06f, .4f, 2.6f));
            SignText(house, "RANGER STATION", new Vector3(x1 + .1f, S(2.55f), -78f), 90f, .045f, new Color(.92f, .82f, .58f));
            // Inside: the desk with the only landline (an old rotary phone), radio sets, the cot, a locker, the map of the lake.
            Table(set, boxes, new Vector3(-44.2f, floor, -81.35f), new Vector2(2f, .7f), .76f, planks, steel);
            var phoneMat = Mat("RotaryPhone", new Color(.5f, .05f, .05f), .6f);
            set[phoneMat].Bevel(new Vector3(-44.8f, S(.82f), -81.3f), new Vector3(.24f, .1f, .2f), Quaternion.identity, .03f);
            set[phoneMat].Bevel(new Vector3(-44.8f, S(.92f), -81.3f), new Vector3(.26f, .06f, .07f), Quaternion.identity, .02f);
            set[steel].Bevel(new Vector3(-43.6f, S(.95f), -81.35f), new Vector3(.6f, .35f, .4f), Quaternion.identity, .02f);
            set[glowRed].Box(new Vector3(-43.4f, S(1f), -81.14f), Vector3.one * .03f);
            set[Mat("CotCanvas", new Color(.3f, .32f, .22f), .2f)].Box(new Vector3(-45.25f, S(.4f), -78f), new Vector3(.8f, .1f, 2f));
            boxes.Add((new Vector3(-45.25f, S(.25f), -78f), new Vector3(.85f, .5f, 2.05f), Quaternion.identity));
            Hide("Ranger station gear locker", new Vector3(-36.9f, floor, -74.85f), 180f, 1.05f, new Vector3(1.2f, 2.1f, 1.1f));
            set[steel].Bevel(new Vector3(-36.9f, S(1.05f), -74.6f), new Vector3(1.1f, 2.1f, .6f), Quaternion.identity, .02f);
            boxes.Add((new Vector3(-36.9f, S(1.05f), -74.6f), new Vector3(1.1f, 2.1f, .6f), Quaternion.identity));
            set[cream].Box(new Vector3(-43.4f, S(1.7f), z1 - t - .02f), new Vector3(2.2f, 1.4f, .02f));   // (off the north window at x -41.6..-40.4)
            SignText(house, "CRISTAL LAKE\nTRAIL MAP", new Vector3(-43.4f, S(2.1f), z1 - t - .04f), 180f, .03f, new Color(.2f, .15f, .1f));
            PointLight(house, "Ranger station light", new Vector3(-41f, top - .5f, -78f), new Color(1f, .86f, .65f), 1.1f, 8f);
            PointLight(house, "Ranger station porch practical", new Vector3(x1 + .6f, S(2.4f), -78f), new Color(1f, .8f, .5f), 1f, 7f);
            set[glowWarm].Box(new Vector3(x1 + .12f, S(2.4f), -79.6f), Vector3.one * .16f);
            InteriorMarker(new Vector3(-38.5f, floor, -76f));
            guestSpawns.Add(new Vector3(-41.5f, floor + .08f, -76.8f));
            RangerDressing(set, boxes, house);
            EmitHouse(walls, house, "Ranger station walls");
            Emit(set, house, "Ranger station");
            Colliders(house, "Ranger station", boxes);
            house.gameObject.AddComponent<ProjectHollywood.Audio.IndoorShelter>();
            KeepClear(new L.Patch(x0 - 1.5f, z0 - 1.5f, x1 + 2.5f, z1 + 1.5f), 0f);
        }

        static void GeneratorShed()
        {
            var root = Group(westRoot, "The generator shed");
            var set = new GeoSet(1.5f); var boxes = new List<Box>();
            var c = L.GeneratorShed; float x0 = c.x - 2f, x1 = c.x + 2f, z0 = c.z - 1.5f, z1 = c.z + 1.5f;
            var tin = Mat("CorrugatedTin", new Color(.6f, .5f, .42f), .35f, .3f, Tex(WpTex + "Rust001", "_Color"), Tex(WpTex + "Rust001", "_NormalGL"));
            var galv = Mat("GalvanisedTin", new Color(.78f, .79f, .77f), .42f, .2f, Tex(WpTex + "Steel001", "_Color"), null);
            set[Mat("ShedSlab", new Color(.4f, .4f, .38f), .2f)].Span(new Vector3(x0 - .2f, -.2f, z0 - .2f), new Vector3(x1 + .6f, .08f, z1 + .2f));
            foreach (var (a, b2) in new[] { (new Vector3(x0, 0, z1), new Vector3(x0, 0, z0)), (new Vector3(x0, 0, z0), new Vector3(x1, 0, z0)), (new Vector3(x1, 0, z1), new Vector3(x0, 0, z1)) })
            {
                var mid = (a + b2) * .5f; var d = b2 - a; var rot = Quaternion.LookRotation(Vector3.Cross(d.normalized, Vector3.up));
                // Corrugated galvanised sheet (ribs you can see the moon run down), rust creeping up from the slab.
                var outward = rot * Vector3.forward; if (Vector3.Dot(outward, mid - c) < 0f) outward = -outward;
                Corrugated(set[galv], a + outward * .02f, b2 + outward * .02f, .04f, 2.7f, outward);
                Corrugated(set[rust], a + outward * .03f, b2 + outward * .03f, .04f, .38f, outward);
                set[galv].Quad(a - outward * .03f + Vector3.up * .04f, b2 - outward * .03f + Vector3.up * .04f, b2 - outward * .03f + Vector3.up * 2.7f, a - outward * .03f + Vector3.up * 2.7f, -outward);
                boxes.Add((mid + Vector3.up * 1.35f, new Vector3(d.magnitude, 2.7f, .12f), rot));
            }
            // The roof: rusted corrugated sheet falling to the open front, ribs running down the slope, a timber purlin under each end.
            {
                var rows = new List<Vector3[]>();
                for (float z = z0 - .3f; z <= z1 + .3f + .001f; z += .032f)
                {
                    float rib = Mathf.Sin((z - z0) / .19f * Mathf.PI * 2f) * .022f;
                    rows.Add(new[] { new Vector3(x0 - .3f, 2.85f + rib, z), new Vector3(x1 + .6f, 2.45f + rib, z) });
                }
                set[tin].Loft(rows, new Vector3(c.x, 0f, c.z));
                set[tin].Quad(new Vector3(x0 - .3f, 2.83f, z0 - .3f), new Vector3(x1 + .6f, 2.43f, z0 - .3f), new Vector3(x1 + .6f, 2.43f, z1 + .3f), new Vector3(x0 - .3f, 2.83f, z1 + .3f), Vector3.down);
                foreach (float x in new[] { x0 + .1f, c.x, x1 + .45f })
                    set[planks].Box(new Vector3(x, 2.85f - (x - x0 + .3f) / (x1 - x0 + .9f) * .4f - .1f, c.z), new Vector3(.1f, .14f, z1 - z0 + .5f));
            }
            foreach (int s in new[] { -1, 1 }) set[steel].Cylinder(new Vector3(x1 + .5f, 0f, c.z + s * 1.4f), .05f, 2.45f, 6);
            // The generator itself: a big yellow diesel set with a dead control panel, the fuel tank, the cable run out to the trail.
            var yellow = Mat("GeneratorYellow", new Color(.75f, .55f, .1f), .45f, .2f);
            set[yellow].Bevel(new Vector3(c.x - .3f, .75f, c.z), new Vector3(2.4f, 1.4f, 1.2f), Quaternion.identity, .06f);
            set[blackPaint].Box(new Vector3(c.x + .92f, .95f, c.z), new Vector3(.04f, .6f, .8f));
            for (int i = 0; i < 3; i++) set[i == 0 ? glowRed : glowDead].Box(new Vector3(c.x + .95f, 1.1f, c.z - .25f + i * .25f), Vector3.one * .05f);
            set[steel].Cylinder(new Vector3(c.x - 1.2f, 1.45f, c.z + .3f), .08f, 1.2f, 6);
            boxes.Add((new Vector3(c.x - .3f, .75f, c.z), new Vector3(2.4f, 1.5f, 1.2f), Quaternion.identity));
            // A skid base, the radiator grille at the far end, a rusted exhaust stack with its rain cap, the fuel cap, the panel's dials.
            set[blackPaint].Box(new Vector3(c.x - .3f, .06f, c.z), new Vector3(2.6f, .12f, 1.3f));
            for (int k = 0; k < 8; k++) set[blackPaint].Box(new Vector3(c.x - 1.515f, .35f + k * .11f, c.z), new Vector3(.02f, .05f, 1f));
            Tube(set[rust], new Vector3(c.x - .9f, 1.45f, c.z - .3f), new Vector3(c.x - .9f, 2.25f, c.z - .3f), .06f, 7);
            set[rust].Box(new Vector3(c.x - .9f, 2.29f, c.z - .3f), new Vector3(.17f, .015f, .17f), Quaternion.Euler(0f, 0f, 22f));
            set[blackPaint].Cylinder(new Vector3(c.x + .2f, 1.45f, c.z + .35f), .07f, .07f, 8);
            for (int k = 0; k < 3; k++) set[cream].Disc(new Vector3(c.x + .945f, 1.25f, c.z - .25f + k * .25f), .06f, 10, Vector3.right);
            foreach (float y in new[] { .4f, 1.05f }) set[blackPaint].Box(new Vector3(c.x - .3f, y, c.z + .605f), new Vector3(2.2f, .025f, .01f));
            SignText(root, "DANGER\nHIGH VOLTAGE", new Vector3(c.x - .3f, .8f, c.z + .62f), 180f, .02f, new Color(.08f, .08f, .08f));
            var cable = Mat("Cable", new Color(.02f, .02f, .02f), .3f);
            var from = new Vector3(c.x + 1f, .05f, c.z + .3f); var to = new Vector3(-47f, 0f, -37f);
            for (int i = 0; i < 24; i++)
            {
                float t0 = i / 24f, t1 = (i + 1) / 24f;
                var p0 = Vector3.Lerp(from, to, t0) + Vector3.right * Mathf.Sin(t0 * 9f) * .4f; var p1 = Vector3.Lerp(from, to, t1) + Vector3.right * Mathf.Sin(t1 * 9f) * .4f;
                p0.y = Height(p0.x, p0.z) + .04f; p1.y = Height(p1.x, p1.z) + .04f;
                Tube(set[cable], p0, p1, .025f, 4, false);
            }
            foreach (var p in new[] { new Vector3(c.x + 1.6f, 0f, c.z + 2.1f), new Vector3(c.x + 2f, 0f, c.z + 2.4f), new Vector3(c.x - 2.6f, 0f, c.z + 2f) })
            {
                set[Mat("FuelCanRed", new Color(.6f, .06f, .04f), .4f)].Bevel(p + Vector3.up * .25f, new Vector3(.35f, .5f, .2f), Quaternion.Euler(0, p.x * 40f, 0), .03f);
                boxes.Add((p + Vector3.up * .25f, new Vector3(.4f, .5f, .3f), Quaternion.identity));
            }
            set[signBoard].Box(new Vector3(x1 + .62f, 2f, c.z), new Vector3(.04f, .5f, 1.4f));
            SignText(root, "IF THE LIGHTS GO OUT\nRUN", new Vector3(x1 + .66f, 2f, c.z), 90f, .03f, new Color(.95f, .9f, .2f));
            // A bulb in a wire cage on a short drop, a shelf of jerry cans and a toolbox along the back wall, oil drums out back.
            set[glowWarm].Box(new Vector3(c.x, 2.3f, c.z), Vector3.one * .08f);
            set[iron].Cylinder(new Vector3(c.x, 2.38f, c.z), .008f, .25f, 4);
            for (int k = 0; k < 6; k++) { float a = k / 6f * Mathf.PI * 2f; Tube(set[iron], new Vector3(c.x + Mathf.Cos(a) * .07f, 2.22f, c.z + Mathf.Sin(a) * .07f), new Vector3(c.x + Mathf.Cos(a) * .07f, 2.38f, c.z + Mathf.Sin(a) * .07f), .005f, 3, false); }
            set[iron].Disc(new Vector3(c.x, 2.385f, c.z), .09f, 8, Vector3.down);
            set[planks].Box(new Vector3(c.x - .3f, 1.75f, z1 - .2f), new Vector3(3f, .05f, .32f));
            foreach (int s in new[] { -1, 1 }) set[iron].Box(new Vector3(c.x - .3f + s * 1.3f, 1.62f, z1 - .1f), new Vector3(.04f, .22f, .2f));
            var can = Mat("FuelCanRed", new Color(.6f, .06f, .04f), .4f);
            for (int k = 0; k < 3; k++) set[can].Bevel(new Vector3(c.x - 1.4f + k * .38f, 1.95f, z1 - .2f), new Vector3(.3f, .36f, .16f), Quaternion.identity, .025f);
            set[Mat("ToolboxBlue", new Color(.06f, .12f, .32f), .5f, .3f)].Bevel(new Vector3(c.x + .65f, 1.87f, z1 - .2f), new Vector3(.55f, .2f, .24f), Quaternion.identity, .02f);
            var drum = Mat("OilDrum", new Color(.14f, .22f, .16f), .45f, .3f, Tex(WpTex + "Rust001", "_Color"), null);
            foreach (var d in new[] { new Vector3(x0 - .6f, 0f, z0 - .55f), new Vector3(x0 - .55f, 0f, z0 + .15f), new Vector3(x0 - 1.15f, 0f, z0 - .2f) })
            {
                var f = new Vector3(d.x, Height(d.x, d.z) - .02f, d.z);
                set[drum].Cylinder(f, .29f, .88f, 12, true);
                foreach (float y in new[] { .29f, .59f }) set[drum].Cylinder(f + Vector3.up * y, .3f, .03f, 12, false);
                set[iron].Disc(f + Vector3.up * .885f, .2f, 10, Vector3.up);
                boxes.Add((f + Vector3.up * .45f, new Vector3(.6f, .9f, .6f), Quaternion.identity));
            }
            PointLight(root, "Generator shed bulb - Path bollard light", new Vector3(c.x + .6f, 2.3f, c.z), new Color(.9f, .85f, .7f), .8f, 6f);
            YardMarker(new Vector3(c.x + 4f, 0f, c.z - 3.5f));
            Emit(set, root, "Generator shed");
            Colliders(root, "Generator shed", boxes);
            KeepClear(c, 5f);
            // The generator Diddy cuts and guests crank (GeneratorInteractable, GeneratorRules): stand at the control panel.
            var gen = new GameObject("Camp generator (GeneratorInteractable)");
            gen.transform.SetParent(gameplay, false);
            gen.transform.position = new Vector3(c.x + .3f, 0f, c.z);
            gen.AddComponent<Unity.Netcode.NetworkObject>();
            var use = new GameObject("Use point").transform; use.SetParent(gen.transform, false);
            use.position = Settle(new Vector3(c.x + 1.65f, 0f, c.z), .04f);
            var trigger = gen.AddComponent<BoxCollider>(); trigger.isTrigger = true;
            trigger.center = gen.transform.InverseTransformPoint(use.position) + Vector3.up * 1f; trigger.size = new Vector3(1.8f, 2f, 2.4f);
            var generator = gen.AddComponent<ProjectHollywood.Interaction.GeneratorInteractable>();
            generator.usePoint = use;
            Marker("Generator_use", use.position + Vector3.up * .04f);
        }

        /// <summary>A sheet of corrugated metal from a to b (ground points), y0..y1 high, its ribs running up and bulging along
        /// <paramref name="outward"/>; lofted so the ribs shade round.</summary>
        static void Corrugated(Geo g, Vector3 a, Vector3 b, float y0, float y1, Vector3 outward)
        {
            var d = b - a; d.y = 0f; float len = d.magnitude; var dir = d / len;
            var rows = new List<Vector3[]>();
            int n = Mathf.Max(2, Mathf.CeilToInt(len / .032f));
            for (int i = 0; i <= n; i++)
            {
                float u = len * i / n;
                var p = new Vector3(a.x, 0f, a.z) + dir * u + outward * (Mathf.Sin(u / .19f * Mathf.PI * 2f) * .022f);
                rows.Add(new[] { p + Vector3.up * y0, p + Vector3.up * y1 });
            }
            g.Loft(rows, new Vector3(a.x, 0f, a.z) + dir * (len * .5f) - outward * 3f + Vector3.up * ((y0 + y1) * .5f));
        }

        static void VipClearing()
        {
            var root = Group(westRoot, "The VIP clearing");
            var set = new GeoSet(1.5f); var boxes = new List<Box>();
            var c = L.VipClearing;
            float G(float x, float z) => Height(x, z);
            // The white leather couch, a rug under it, side tables, champagne on ice.
            var couch = new Vector3(-71f, G(-71f, 64.5f), 64.5f);
            Sofa(set, boxes, couch, Quaternion.Euler(0, 110f, 0) * Vector3.forward, 3f, whiteLeather);
            set[Mat("WhiteFurRug", new Color(.85f, .84f, .8f), .1f)].Blob(couch + Quaternion.Euler(0, 110f, 0) * Vector3.forward * 1.5f + Vector3.up * .01f, new Vector3(1.6f, .02f, 1.1f), 2, 10);
            var bucket = couch + Quaternion.Euler(0, 110f, 0) * new Vector3(2f, 0, .4f);
            set[logEnd].Cylinder(bucket, .32f, .5f, 9);
            set[chrome()].Lathe(bucket + Vector3.up * .5f, new[] { new Vector2(.11f, 0), new Vector2(.14f, .24f) }, 10);
            set[Mat("ChampagneGreen", new Color(.06f, .14f, .08f), .9f)].Cylinder(bucket + Vector3.up * .55f, .04f, .36f, 6);
            boxes.Add((bucket + Vector3.up * .3f, new Vector3(.6f, .6f, .6f), Quaternion.identity));
            // The big pine, its branch out over the couch, the chandelier hung from it on a chain.
            var pine = new Vector3(-70.5f, G(-70.5f, 69f), 69f);
            Pine(set, pine, 19f, 4.2f, .45f, 77);
            boxes.Add((pine + Vector3.up * 2f, new Vector3(.9f, 4f, .9f), Quaternion.identity));
            var branchEnd = new Vector3(-69f, pine.y + 6f, 65f);
            Tube(set[bark], pine + Vector3.up * 6.6f, branchEnd, .14f, 7);
            var hang = new Vector3(branchEnd.x - .2f, pine.y + 3.4f, branchEnd.z + .2f);
            Tube(set[brass], branchEnd, hang + Vector3.up * .5f, .012f, 4, false);
            var crystal = Mat("Crystal", new Color(1f, .95f, .85f), .95f, 0f, null, null, new Color(2.6f, 2.2f, 1.6f));
            for (int tier = 0; tier < 3; tier++)
            {
                float r = .65f - tier * .18f, y = tier * .3f;
                set[brass].Lathe(hang + Vector3.up * (y - .02f), new[] { new Vector2(r, 0), new Vector2(r, .04f) }, 14);
                for (int k = 0; k < 10 - tier * 2; k++)
                {
                    float a = k / (10f - tier * 2f) * Mathf.PI * 2f;
                    set[crystal].Box(hang + new Vector3(Mathf.Cos(a) * r, y - .12f, Mathf.Sin(a) * r), new Vector3(.04f, .16f, .04f), Quaternion.Euler(0, a * Mathf.Rad2Deg, 0));
                    set[glowWarm].Box(hang + new Vector3(Mathf.Cos(a) * r, y + .08f, Mathf.Sin(a) * r), new Vector3(.03f, .08f, .03f));
                }
            }
            PointLight(root, "Chandelier", hang + Vector3.up * .2f, new Color(1f, .86f, .65f), 1.9f, 13f, true);
            // The picnic table from the poster: a contract, a gold pen, a lit lantern.
            var picnic = new Vector3(-72f, G(-72f, 58.5f), 58.5f);
            var pr = Quaternion.Euler(0, 20f, 0);
            set[planks].Box(picnic + Vector3.up * .76f, new Vector3(1.9f, .06f, .8f), pr);
            foreach (int s in new[] { -1, 1 }) set[planks].Box(picnic + pr * new Vector3(0, .45f, s * .62f), new Vector3(1.9f, .05f, .26f), pr);
            foreach (int s in new[] { -1, 1 }) foreach (int q in new[] { -1, 1 }) Tube(set[planks], picnic + pr * new Vector3(s * .75f, 0, q * .7f), picnic + pr * new Vector3(s * .75f, .76f, 0), .04f, 4, false);
            boxes.Add((picnic + Vector3.up * .45f, new Vector3(1.9f, .9f, 1.6f), pr));
            set[Mat("ContractPaper", new Color(.92f, .9f, .84f), .2f)].Box(picnic + pr * new Vector3(-.2f, .8f, 0), new Vector3(.3f, .005f, .4f), pr * Quaternion.Euler(0, 8f, 0));
            SignText(root, "RECORDING\nAGREEMENT", picnic + pr * new Vector3(-.2f, .806f, .05f), 20f, .008f, new Color(.1f, .1f, .1f), 90f);
            Tube(set[gold], picnic + pr * new Vector3(.05f, .81f, -.1f), picnic + pr * new Vector3(.12f, .81f, .05f), .006f, 5);
            var lantern = picnic + pr * new Vector3(.55f, .79f, 0);
            set[iron].Box(lantern + Vector3.up * .02f, new Vector3(.16f, .04f, .16f)); set[lanternGlow].Box(lantern + Vector3.up * .14f, new Vector3(.11f, .18f, .11f)); set[iron].Box(lantern + Vector3.up * .26f, new Vector3(.16f, .04f, .16f));
            OffGrid(PointLight(root, "Picnic lantern", lantern + Vector3.up * .3f, new Color(1f, .75f, .45f), .9f, 6f));
            // A white fur coat hanging on a branch, the camera on its tripod pointed at nothing.
            var coatTree = new Vector3(-57.5f, G(-57.5f, 70.5f), 70.5f);
            Pine(set, coatTree, 15f, 3.4f, .32f, 31);
            boxes.Add((coatTree + Vector3.up * 2f, new Vector3(.7f, 4f, .7f), Quaternion.identity));
            Tube(set[bark], coatTree + Vector3.up * 2.2f, coatTree + new Vector3(-1.1f, 2.3f, -.5f), .05f, 5);
            set[Mat("WhiteFur", new Color(.88f, .87f, .84f), .1f)].Blob(coatTree + new Vector3(-.95f, 1.6f, -.45f), new Vector3(.55f, .75f, .25f), 3, 8);
            TripodCamera(set, new Vector3(-61f, G(-61f, 71f), 71f), 40f);
            YardMarker(new Vector3(-63f, 0f, 66f)); YardMarker(new Vector3(-68f, 0f, 58f));
            guestSpawns.Add(new Vector3(-65f, .1f, 63f));
            Pickup("Vip_EnergyDrink", PickupItemType.EnergyDrink, bucket + Vector3.up * .62f + Vector3.right * .3f);
            Emit(set, root, "VIP clearing");
            Colliders(root, "VIP clearing", boxes);
            KeepClear(c, L.Clearings[1].radius - 1.5f);
        }

        static void Tents()
        {
            var root = Group(westRoot, "The tents");
            var set = new GeoSet(1.5f); var boxes = new List<Box>();
            var spots = new[] { (new Vector3(-86.5f, 0, 29.5f), 135f, true), (new Vector3(-78f, 0, 30.5f), 210f, false), (new Vector3(-87.5f, 0, 21f), 60f, true) };
            foreach (var (p0, yaw, hide) in spots)
            {
                var p = new Vector3(p0.x, Height(p0.x, p0.z), p0.z);
                // The tent nobody hides in has its lantern lit: the canvas glows from inside (lanterns ride out a power cut).
                BellTent(set, p, 2.2f, yaw, !hide);
                if (!hide) OffGrid(PointLight(root, "Bell tent lantern", p + Quaternion.Euler(0f, yaw, 0f) * new Vector3(.55f, .75f, .35f), new Color(1f, .72f, .42f), .7f, 4.5f));
                // Collision round the wall, open at the door flap.
                for (int i = 1; i < 7; i++)
                {
                    float a = ((i - .5f) / 7f * 360f + yaw) * Mathf.Deg2Rad, a1 = ((i + .5f) / 7f * 360f + yaw) * Mathf.Deg2Rad;
                    var q0 = p + new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a)) * 2.15f; var q1 = p + new Vector3(Mathf.Sin(a1), 0, Mathf.Cos(a1)) * 2.15f;
                    var d = q1 - q0; boxes.Add(((q0 + q1) * .5f + Vector3.up * .9f, new Vector3(.1f, 1.8f, d.magnitude), Quaternion.LookRotation(d.normalized)));
                }
                boxes.Add((p + Vector3.up * 1.5f, new Vector3(.12f, 3f, .12f), Quaternion.identity));
                if (hide) Hide("Bell tent " + p.x.ToString("0"), p + Quaternion.Euler(0, yaw + 180f, 0) * Vector3.forward * .9f, yaw, 3.5f, new Vector3(1.4f, 2f, 1.6f));
                KeepClear(p, 3.4f);
            }
            var fire = new Vector3(-82f, Height(-82f, 26f), 26f);
            for (int i = 0; i < 10; i++) { float a = i / 10f * Mathf.PI * 2f; Rock(set[fieldStone], fire + new Vector3(Mathf.Cos(a) * .7f, .08f, Mathf.Sin(a) * .7f), new Vector3(.25f, .17f, .21f), i * 11 + 5); }
            set[Mat("Ash", new Color(.08f, .08f, .08f), .1f)].Disc(fire + Vector3.up * .03f, .55f, 10, Vector3.up);
            boxes.Add((fire + Vector3.up * .15f, new Vector3(1.6f, .3f, 1.6f), Quaternion.identity));
            var pole = new Vector3(-80f, Height(-80f, 25f), 24.4f);
            set[logEnd].Cylinder(pole, .06f, 2.4f, 6); set[lanternGlow].Box(pole + Vector3.up * 2.3f + Vector3.right * .2f, new Vector3(.14f, .2f, .14f));
            boxes.Add((pole + Vector3.up * 1.2f, new Vector3(.15f, 2.4f, .15f), Quaternion.identity));
            OffGrid(PointLight(root, "Tent lantern - Wall lantern glow", pole + Vector3.up * 2.2f + Vector3.right * .2f, new Color(1f, .76f, .46f), 1.1f, 9f));
            YardMarker(new Vector3(-84f, 0f, 25.5f));
            guestSpawns.Add(new Vector3(-80.5f, .1f, 27.5f));
            Emit(set, root, "Tents");
            Colliders(root, "Tents", boxes);
            KeepClear(fire, 2f);
        }

        /// <summary>The footbridge where the trail crosses the creek: a level plank deck on log stringers with ramps at each end and
        /// log rails; and where the creek runs out under the fence, a rusted culvert grate.</summary>
        static void CreekBridge()
        {
            var root = Group(westRoot, "The creek footbridge");
            var set = new GeoSet(1.5f); var boxes = new List<Box>();
            // Where the trail crosses the creek: the trail angle whose point is nearest the creek line.
            float best = float.MaxValue, at = 0f;
            for (float a = -60f; a <= -20f; a += .25f) { float d = L.CreekDistance(L.Trail(a)); if (d < best) { best = d; at = a; } }
            var c = L.Trail(at);
            float ar = at * Mathf.Deg2Rad;
            var dir = new Vector3(-L.TrailA * Mathf.Sin(ar), 0, L.TrailB * Mathf.Cos(ar)).normalized;
            var rot = Quaternion.LookRotation(dir); var side = rot * Vector3.right;
            const float half = 4f, ramp = 2.2f, width = 2.6f, deckY = .32f;
            for (float u = -half; u < half; u += .28f) set[planks].Box(c + dir * (u + .14f) + Vector3.up * (deckY - .04f), new Vector3(width, .08f, .25f), rot);
            boxes.Add((c + Vector3.up * (deckY - .15f), new Vector3(width, .3f, half * 2f), rot));
            foreach (int s in new[] { -1, 1 })
            {
                var e0 = c + dir * (s * half); var e1 = c + dir * (s * (half + ramp));
                e0.y = deckY; e1.y = Height(e1.x, e1.z) + .03f;
                var mid = (e0 + e1) * .5f; var slope = Quaternion.LookRotation((e1 - e0).normalized);
                set[planks].Box(mid, new Vector3(width, .08f, (e1 - e0).magnitude), slope);
                boxes.Add((mid - slope * Vector3.up * .1f, new Vector3(width, .2f, (e1 - e0).magnitude), slope));
                // Stringers, rails, posts.
                Tube(set[logEnd], c + side * (s * width * .45f) + Vector3.up * .12f - dir * (half + ramp), c + side * (s * width * .45f) + Vector3.up * .12f + dir * (half + ramp), .14f, 7);
                var r0 = c + side * (s * width * .52f) - dir * half; var r1 = c + side * (s * width * .52f) + dir * half;
                Tube(set[logEnd], r0 + Vector3.up * 1.15f, r1 + Vector3.up * 1.15f, .08f, 7);
                for (float u = -half; u <= half + .01f; u += 2f) set[logEnd].Cylinder(c + side * (s * width * .52f) + dir * u + Vector3.up * (deckY - .1f), .08f, 1.15f - deckY + .2f, 6);
                boxes.Add(((r0 + r1) * .5f + Vector3.up * .75f, new Vector3(.14f, 1f, half * 2f), rot));
            }
            Marker("Bridge_mid", c + Vector3.up * (deckY + .08f));
            // The culvert where the creek leaves through the fence.
            var exit = new Vector3(L.Fence - .6f, L.CreekBed, -87.5f);
            for (int i = 0; i < 9; i++) set[rust].Box(exit + new Vector3(0, .7f, -1.8f + i * .45f), new Vector3(.06f, 1.4f, .06f));
            set[rust].Box(exit + Vector3.up * 1.42f, new Vector3(.12f, .1f, 3.8f));
            Emit(set, root, "Creek footbridge");
            Colliders(root, "Creek footbridge", boxes);
            KeepClear(c, half + ramp + 1.5f);
            log.Add($"creek bridge at trail angle {at:F1} ({c.x:F1}, {c.z:F1}), {best:F2} m off the creek line");
        }
    }
}
#endif
