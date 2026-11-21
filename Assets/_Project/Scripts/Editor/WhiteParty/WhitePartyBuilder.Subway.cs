#if UNITY_EDITOR
using System.Collections.Generic;
using ProjectHollywood.Editor.Expansion;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using UnityEditor;
using UnityEngine;
using L = ProjectHollywood.Gameplay.WhitePartyLayout;

namespace ProjectHollywood.Editor.WhiteParty
{
    // The D train under W 360th St. Two stations with side platforms (westbound trains on the north track, eastbound on
    // the south), each reached by a stair from one corner of the crossing per platform, with a fare line (turnstiles guests
    // hop, an emergency gate anyone can open) and a footbridge over the tracks at the far end. The tunnel between them runs
    // under the Blvd with a catwalk along each wall; the signal room opens off the north one. Past the platform ends the
    // tracks run on into the dark (the trains come from there), closed to people by an invisible end of the line.
    public static partial class WhitePartyBuilder
    {
        // Stair geometry: two flights of 17 risers with a landing, from the sidewalk down to the platform.
        const int FlightRisers = 17;
        const float Tread = .28f, StairLanding = 1.3f;
        static float StairRun => (FlightRisers - 1) * Tread;
        /// <summary>
        /// |x| where the open stairwell ends and the stair carries on under the sidewalk: past the landing and the top of
        /// the lower flight. (Open only over the upper flight, the street deck's edge sat a hand's width over the head of
        /// anyone walking down past it: a controller steps forward before it drops, and every bot going down stuck there.)
        /// </summary>
        static float StairOpenEnd => L.StairTop + StairRun + StairLanding + .6f;
        static float StairBottomX => L.StairTop + 2 * StairRun + StairLanding;

        static Material platformConcrete, trackBallast, tunnelConcrete, columnPaint, benchWood;

        static void Subway()
        {
            platformConcrete = Pbr("PlatformConcrete", "Concrete001", new Color(.55f, .54f, .52f), .45f);
            trackBallast = Mat("TrackBed", new Color(.16f, .15f, .14f), .2f, 0, AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/_Project/AfterParty/Textures/Ground068/Ground068_1K-JPG_Color.jpg"));
            tunnelConcrete = Pbr("TunnelConcrete", "Concrete001", new Color(.32f, .31f, .3f), .25f);
            columnPaint = Mat("ColumnPaint", new Color(.12f, .22f, .16f), .4f, .35f);
            benchWood = Mat("BenchWood", new Color(.5f, .34f, .2f), .45f);

            var tiles = new Mb(1.2f); var floors = new Mb(2f); var bed = new Mb(2f); var dark = new Mb(2f); var steelMb = new Mb(1f);
            var edge = new Mb(1f); var paintMb = new Mb(1f); var woodMb = new Mb(1f); var lamps = new Mb(1f); var stairsMb = new Mb(1f);
            var col = Group(subway, "Collision");
            float P = L.PlatformY, T = L.TrackY, D = L.DeckY;

            // Track bed: one strip the whole length of the line, a little past the city's edge each way.
            float lineEnd = 112f;
            bed.Span(new Vector3(-lineEnd, T - .5f, -L.Trench), new Vector3(lineEnd, T, L.Trench));
            Solid(col, "Track bed", new Vector3(0, T - .25f, 0), new Vector3(lineEnd * 2, .5f, L.Trench * 2));
            Rails(lineEnd);

            for (int station = 0; station < 2; station++) Station(station, tiles, floors, dark, steelMb, edge, paintMb, woodMb, lamps, stairsMb, col);
            Tunnel(tiles, floors, dark, steelMb, edge, lamps, col);
            foreach (int e in new[] { -1, 1 })
            {
                // The dark beyond each platform end: plain concrete tunnel the trains vanish into.
                float a = L.StationOuter, b = lineEnd;
                foreach (int s in new[] { -1, 1 })
                    dark.Span(new Vector3(Mathf.Min(e * a, e * b), T - .5f, s > 0 ? L.Trench : -L.Trench - .5f), new Vector3(Mathf.Max(e * a, e * b), D, s > 0 ? L.Trench + .5f : -L.Trench));
                Solid(col, "Tunnel wall beyond the platforms", new Vector3(e * (a + b) * .5f, (T + D) * .5f, L.Trench + .25f), new Vector3(b - a, D - T, .5f));
                Solid(col, "Tunnel wall beyond the platforms", new Vector3(e * (a + b) * .5f, (T + D) * .5f, -L.Trench - .25f), new Vector3(b - a, D - T, .5f));
                // People can't follow the trains out of the map (they pass straight through: they have no collision).
                Solid(col, "End of the line (people only)", new Vector3(e * L.TrackEnd, (T + D) * .5f, 0), new Vector3(.4f, D - T, L.Trench * 2));
                // A red signal and a NO TRESPASSING plate where the platform ends.
                for (int s = -1; s <= 1; s += 2)
                {
                    var red = Mat("SignalRed", new Color(1f, .1f, .08f), .5f, 0, null, null, new Color(4f, .2f, .15f));
                    var post = new Mb(1f); post.Box(new Vector3(e * (L.StationOuter + 1.2f), T + 1.6f, s * (L.Trench - .25f)), new Vector3(.25f, 3.2f, .25f));
                    Merged(subway, "Signal post", black, post);
                    var lamp = new Mb(1f); lamp.Blob(new Vector3(e * (L.StationOuter + 1.2f), T + 2.9f, s * (L.Trench - .4f)), Vector3.one * .1f);
                    Merged(subway, "Signal aspect", red, lamp, false);
                }
            }

            Merged(subway, "Station tile walls", subwayTile, tiles);
            Merged(subway, "Platforms and catwalks", platformConcrete, floors);
            Merged(subway, "Track bed", trackBallast, bed, false);
            Merged(subway, "Tunnel concrete", tunnelConcrete, dark);
            Merged(subway, "Columns and steel", columnPaint, steelMb);
            Merged(subway, "Platform edge strips", yellowLine, edge, false);
            Merged(subway, "Signs and trim", black, paintMb);
            Merged(subway, "Benches", benchWood, woodMb);
            Merged(subway, "Fluorescent tubes", Mat("Fluorescent", new Color(.95f, .97f, 1f), .6f, 0, null, null, new Color(2.6f, 2.7f, 2.8f)), lamps, false);
            Merged(subway, "Stairs", platformConcrete, stairsMb);
            Trains();
            log.Add("Subway: two stations, tunnel, four corner stairs");
        }

        static float SX(int station, float abs) => station == 0 ? -abs : abs;

        static void Station(int station, Mb tiles, Mb floors, Mb dark, Mb steelMb, Mb edge, Mb paintMb, Mb woodMb, Mb lamps, Mb stairsMb, Transform col)
        {
            float P = L.PlatformY, T = L.TrackY, D = L.DeckY, inner = L.StationInner, outer = L.StationOuter;
            float x0 = Mathf.Min(SX(station, inner - .5f), SX(station, outer)), x1 = Mathf.Max(SX(station, inner - .5f), SX(station, outer));
            var root = Group(subway, L.StationNames[station] + " station");
            string name = L.StationNames[station];
            foreach (int side in new[] { 1, -1 })
            {
                // The platform: solid from the track bed up, its face is the trench wall.
                float za = side > 0 ? L.Trench : -L.StationWall, zb = side > 0 ? L.StationWall : -L.Trench;
                floors.Span(new Vector3(x0, T, za), new Vector3(x1, P, zb));
                Solid(col, "Platform", new Vector3((x0 + x1) * .5f, (T + P) * .5f, (za + zb) * .5f), new Vector3(x1 - x0, P - T, zb - za));
                edge.Span(new Vector3(x0, P, side > 0 ? L.Trench : -L.Trench - .6f), new Vector3(x1, P + .006f, side > 0 ? L.Trench + .6f : -L.Trench));
                // Back wall: white tile with a band carrying the station's name every few metres.
                float wz0 = side > 0 ? L.StationWall : -L.StationWall - .4f, wz1 = wz0 + .4f;
                // Where a street exit leaves the footbridge, the wall has a doorway at deck height (StreetExit).
                var wallPieces = HasStreetExit(station, side)
                    ? new[] { (inner, L.BridgeX - L.BridgeHalf, D), (L.BridgeX + L.BridgeHalf, outer, D), (L.BridgeX - L.BridgeHalf, L.BridgeX + L.BridgeHalf, L.BridgeDeck) }
                    : new[] { (inner, outer, D) };
                foreach (var (a, b, wallTop) in wallPieces)
                {
                    tiles.Span(new Vector3(Mathf.Min(SX(station, a), SX(station, b)), P, wz0), new Vector3(Mathf.Max(SX(station, a), SX(station, b)), wallTop, wz1));
                    Solid(col, "Station wall", new Vector3(SX(station, (a + b) * .5f), (P + wallTop) * .5f, (wz0 + wz1) * .5f), new Vector3(b - a, wallTop - P, .4f));
                }
                float face = side > 0 ? L.StationWall - .01f : -L.StationWall + .01f, yaw = side > 0 ? 0f : 180f;
                for (float a = inner + 4f; a < outer - 2f; a += 9f)
                {
                    var c = new Vector3(SX(station, a), P + 2.2f, face);
                    paintMb.Box(c + new Vector3(0, 0, side * -.005f), new Vector3(3.4f, .62f, .02f));
                    SignText(root, name, c + new Vector3(0, 0, side * -.03f), yaw, .07f, new Color(.95f, .93f, .86f));
                }
                // Columns along the platform, and a tile band under the ceiling.
                for (float a = inner + 3f; a < outer - 1f; a += 4.6f)
                {
                    if (Mathf.Abs(a - L.FareX) < 2.2f) continue; // Keep turnstile vault landings clear.
                    var foot = new Vector3(SX(station, a), P, side * (L.Trench + 1.5f));
                    steelMb.Box(foot + Vector3.up * ((D - P) * .5f), new Vector3(.32f, D - P, .32f));
                    steelMb.Box(foot + Vector3.up * .15f, new Vector3(.42f, .3f, .42f));
                    Solid(col, "Platform column", foot + Vector3.up * ((D - P) * .5f), new Vector3(.32f, D - P, .32f));
                    // A bench between every other pair.
                    if (Mathf.RoundToInt((a - inner) / 4.6f) % 2 == 1 && a + 2.3f > L.FareX + 3.5f && a + 2.3f < L.BridgeX - 6f)
                    {
                        var seat = new Vector3(SX(station, a + 2.3f), P, side * (L.StationWall - .55f));
                        woodMb.Box(seat + Vector3.up * .45f, new Vector3(2f, .08f, .45f));
                        woodMb.Box(seat + new Vector3(0, .8f, side * .2f), new Vector3(2f, .45f, .06f));
                        steelMb.Box(seat + new Vector3(-.85f, .22f, 0), new Vector3(.06f, .44f, .4f)); steelMb.Box(seat + new Vector3(.85f, .22f, 0), new Vector3(.06f, .44f, .4f));
                        Solid(col, "Bench", seat + Vector3.up * .5f, new Vector3(2f, 1f, .5f));
                    }
                    // Fluorescent tubes hung over the platform.
                    lamps.Box(new Vector3(SX(station, a + 2.3f), D - .45f, side * (L.Trench + 2.4f)), new Vector3(2.2f, .08f, .14f));
                    paintMb.Box(new Vector3(SX(station, a + 2.3f), D - .4f, side * (L.Trench + 2.4f)), new Vector3(2.3f, .06f, .24f));
                }
                for (float a = inner + 4f; a < outer; a += 6.9f)
                    PointLight(root, "Station fluorescent", new Vector3(SX(station, a), D - .7f, side * (L.Trench + 2.2f)), new Color(.86f, .93f, 1f), 5f, 13f, a < inner + 6f);
                // The platform's outer end wall.
                tiles.Span(new Vector3(Mathf.Min(SX(station, outer), SX(station, outer + .4f)), P, za), new Vector3(Mathf.Max(SX(station, outer), SX(station, outer + .4f)), D, zb));
                Solid(col, "Platform end wall", new Vector3(SX(station, outer + .2f), (P + D) * .5f, (za + zb) * .5f), new Vector3(.4f, D - P, zb - za));
                // The inner end: wall between the catwalk and the stairwell, and outside the stairwell.
                float sz0 = side * L.Catwalk, sz1 = side * L.StairZ0, sz2 = side * L.StairZ1, sz3 = side * (L.StationWall + .4f);
                foreach (var (p, q) in new[] { (sz0, sz1), (sz2, sz3) })
                {
                    tiles.Span(new Vector3(Mathf.Min(SX(station, inner - .4f), SX(station, inner)), P, Mathf.Min(p, q)), new Vector3(Mathf.Max(SX(station, inner - .4f), SX(station, inner)), D, Mathf.Max(p, q)));
                    Solid(col, "Station inner end", new Vector3(SX(station, inner - .2f), (P + D) * .5f, (p + q) * .5f), new Vector3(.4f, D - P, Mathf.Abs(q - p)));
                }
                CornerStair(station, side, tiles, stairsMb, steelMb, col, root);
                if (HasStreetExit(station, side)) StreetExit(station, side, tiles, stairsMb, col, root);
                FareLine(station, side, root, steelMb, paintMb, col);
                // Hanging direction signs.
                var dirSign = new Vector3(SX(station, L.FareX + 4f), D - .75f, side * (L.Trench + 2f));
                paintMb.Box(dirSign, new Vector3(.05f, .5f, 3.2f));
                bool westbound = side > 0;
                string to = westbound ? (station == 0 ? "LAST STOP — EVERYBODY OFF" : "D  TO BABY OIL AV") : (station == 0 ? "D  TO PARTY PL" : "LAST STOP — EVERYBODY OFF");
                SignText(root, to, dirSign + new Vector3(-.03f, 0, 0), 90f, .022f, Color.white);
                SignText(root, to, dirSign + new Vector3(.03f, 0, 0), 270f, .022f, Color.white);
            }
            Footbridge(station, root, stairsMb, steelMb, tiles, col);
            TokenBooth(station, root);
            PlatformDressing(station, root);
            // Track-level walls between the platform faces aren't needed: the platform blocks reach the bed.
            // Under the stations the trench gets a centre row of steel columns between the tracks.
            for (float a = inner + 2f; a < outer; a += 4.6f)
            {
                steelMb.Box(new Vector3(SX(station, a), (T + D) * .5f, 0), new Vector3(.3f, D - T, .3f));
                Solid(col, "Track column", new Vector3(SX(station, a), (T + D) * .5f, 0), new Vector3(.3f, D - T, .3f));
            }
            InteriorMarker(L.Platform(station, station == 0 ? -1 : 1, -9f));
        }

        // From the sidewalk at the corner down to the platform's inner end: an open stairwell with green railings and the
        // two globe lamps, then the lower flight under the sidewalk.
        static void CornerStair(int station, int side, Mb tiles, Mb stairsMb, Mb steelMb, Transform col, Transform root)
        {
            float P = L.PlatformY, D = L.DeckY, top = L.SidewalkTop;
            float zc = side * (L.StairZ0 + L.StairZ1) * .5f, width = L.StairZ1 - L.StairZ0;
            Vector3 upDir = new Vector3(station == 0 ? 1f : -1f, 0, 0);     // toward the crossing
            float rise = top - P;
            float half = rise * .5f;
            // Lower flight: foot at the bottom, going up toward the crossing.
            var foot = new Vector3(SX(station, StairBottomX), P, zc);
            var landing = Flight(stairsMb, col, foot, upDir, width, half, FlightRisers);
            stairsMb.Span(new Vector3(Mathf.Min(landing.x, landing.x + upDir.x * StairLanding), landing.y - .3f, zc - width * .5f), new Vector3(Mathf.Max(landing.x, landing.x + upDir.x * StairLanding), landing.y, zc + width * .5f));
            Solid(col, "Stair landing", new Vector3(landing.x + upDir.x * StairLanding * .5f, landing.y - .15f, zc), new Vector3(StairLanding + .3f, .3f, width));
            var upperFoot = landing + upDir * StairLanding;
            var topEdge = Flight(stairsMb, col, upperFoot, upDir, width, rise - half, FlightRisers);
            // Walls either side of the stair passage (tile), from the stair's underside to the deck or the street.
            float zIn = side * L.StairZ0, zOut = side * L.StairZ1;
            float xa = SX(station, L.StairTop), xb = SX(station, L.StationInner);
            float minX = Mathf.Min(xa, xb), maxX = Mathf.Max(xa, xb);
            foreach (float z in new[] { zIn, zOut })
            {
                float zz0 = z > 0 ? (z == zIn ? z - .5f : z) : (z == zIn ? z : z - .5f), zz1 = zz0 + .5f;
                tiles.Span(new Vector3(minX, P - .2f, zz0), new Vector3(maxX, D, zz1));
                Solid(col, "Stair passage wall", new Vector3((minX + maxX) * .5f, (P + D) * .5f, (zz0 + zz1) * .5f), new Vector3(maxX - minX, D - P + .4f, .5f));
            }
            // Under the open stairwell the street-level railing; under the sidewalk the passage ceiling is the deck.
            var rail = new Mb(1f);
            float open = SX(station, StairOpenEnd);
            float ra = SX(station, L.StairTop + .05f);
            Railing(rail, new Vector3(ra, top, zIn), new Vector3(open, top, zIn), 1.05f, 1.1f, .05f, true);
            Railing(rail, new Vector3(ra, top, zOut), new Vector3(open, top, zOut), 1.05f, 1.1f, .05f, true);
            Railing(rail, new Vector3(open, top, zIn), new Vector3(open, top, zOut), 1.05f, 1.1f, .05f, true);
            Merged(root, "Stairwell railings", green, rail);
            foreach (float z in new[] { zIn, zOut })
                Solid(col, "Stairwell railing", new Vector3((ra + open) * .5f, top + .6f, z), new Vector3(Mathf.Abs(open - ra), 1.2f, .12f));
            Solid(col, "Stairwell railing", new Vector3(open, top + .6f, zc), new Vector3(.12f, 1.2f, width));
            // The globes on their posts at the mouth of the stair: green for a 24-hour entrance.
            var globePosts = new Mb(1f); var globes = new Mb(1f);
            foreach (float z in new[] { zIn, zOut })
            {
                var post = new Vector3(ra, top, z);
                globePosts.Cylinder(post, .045f, 2.2f, 8);
                globes.Blob(post + Vector3.up * 2.42f, Vector3.one * .2f);
            }
            Merged(root, "Entrance lamp posts", green, globePosts);
            Merged(root, "Entrance globes", Mat("GlobeGreen", new Color(.3f, 1f, .45f), .7f, 0, null, null, new Color(1.2f, 3.2f, 1.5f)), globes, false);
            PointLight(root, "Subway globe practical", new Vector3(ra, top + 2.4f, zc), new Color(.5f, 1f, .6f), 1.5f, 6f);
            // The sign over the mouth: the line bullet and the station.
            var signAt = new Vector3(open, top + 1.35f, zc);
            var plate = new Mb(1f); plate.Box(signAt, new Vector3(.06f, .42f, width + .1f));
            Merged(root, "Entrance sign plate", black, plate);
            float facing = station == 0 ? 270f : 90f;
            SignText(root, "D  " + L.StationNames[station], signAt + new Vector3(station == 0 ? .04f : -.04f, 0, 0), facing, .028f, Color.white);
            // Down the stairwell: lamps over the lower flight.
            PointLight(root, "Stair fluorescent", new Vector3(SX(station, StairOpenEnd + 1.2f), D - .5f, zc), new Color(.85f, .92f, 1f), 1.6f, 7f);
            Marker($"Stair_{L.StationNames[station].Replace(' ', '_')}_{(side > 0 ? "N" : "S")}", new Vector3(SX(station, L.StairTop - 1f), top + .02f, zc));
        }

        // Across each platform at FareX: two turnstile banks guests hop (a vault) and an emergency gate (a door).
        static void FareLine(int station, int side, Transform root, Mb steelMb, Mb paintMb, Transform col)
        {
            float P = L.PlatformY, x = SX(station, L.FareX);
            float zEdge = side * L.Trench, zWall = side * L.StationWall;
            // A fixed barrier from the platform edge to the turnstiles.
            float zt0 = side * (L.Trench + .35f), zt1 = side * (L.Trench + 3.05f), zg1 = side * (L.StationWall - .1f);
            var bars = new Mb(1f);
            Railing(bars, new Vector3(x, P, zEdge), new Vector3(x, P, zt0), 1.6f, .3f, .04f, true);
            Solid(col, "Fare line barrier", new Vector3(x, P + .9f, (zEdge + zt0) * .5f), new Vector3(.12f, 1.8f, Mathf.Abs(zt0 - zEdge)));
            Merged(root, "Fare line bars", steel, bars);
            // The turnstile bank (VaultObstacle: guests hop it, Diddy can't).
            var mid = new Vector3(x, P, (zt0 + zt1) * .5f);
            var vault = ProjectSetup.CreateSceneVaultObstacle(mid + Vector3.up * .5f, Quaternion.Euler(0, 90, 0), steel);
            vault.transform.SetParent(gameplay, true);
            Object.DestroyImmediate(vault.transform.GetChild(0).gameObject);
            vault.name = "Turnstiles " + L.StationNames[station] + (side > 0 ? " north" : " south");
            var vc = vault.gameObject.AddComponent<BoxCollider>(); vc.size = new Vector3(Mathf.Abs(zt1 - zt0), 1f, .5f);
            var mb = new Mb(1f); var arms = new Mb(1f);
            for (int i = 0; i < 3; i++)
            {
                float z = zt0 + (zt1 - zt0) * (i + .5f) / 3f;
                mb.Box(new Vector3(x, P + .5f, z + side * .38f), new Vector3(.75f, 1f, .2f));
                arms.Cylinder(new Vector3(x, P + .78f, z), .12f, .08f, 10);
                arms.Box(new Vector3(x - .22f, P + .85f, z), new Vector3(.45f, .04f, .04f), Quaternion.Euler(0, 0, -20));
                arms.Box(new Vector3(x + .22f, P + .85f, z), new Vector3(.45f, .04f, .04f), Quaternion.Euler(0, 0, 20));
            }
            Merged(root, "Turnstile pedestals", steel, mb);
            Merged(root, "Turnstile arms", chrome, arms);
            Marker($"Fare_{station}_{side}_paid", new Vector3(SX(station, L.FareX + 2.4f), P + .05f, side * (L.Trench + 2.4f)));
            Marker($"Fare_{station}_{side}_free", new Vector3(SX(station, L.FareX - 1.6f), P + .05f, side * (L.Trench + 1.7f)));
            // The emergency gate (bars, chest high and then some: nobody hops it).
            float gw = Mathf.Abs(zg1 - zt1);
            var hinge = new Vector3(x, P, zg1);
            var rot = Quaternion.LookRotation(new Vector3(station == 0 ? 1 : -1, 0, 0));
            var leaf = new GameObject("Emergency gate leaf");
            var gmb = new Mb(1f);
            Railing(gmb, Vector3.zero, new Vector3(0, 0, -side * (gw - .06f)), 1.55f, .5f, .04f, true);
            var leafMesh = gmb.ToMesh("WP_EmergencyGateLeaf");
            leaf.AddComponent<MeshFilter>().sharedMesh = SaveMesh(leafMesh, "WP_EmergencyGateLeaf");
            leaf.AddComponent<MeshRenderer>().sharedMaterial = steel;
            // In the hinge frame the leaf runs along +X.
            var door = ExpansionKit.Door(gameplay, "Emergency gate " + L.StationNames[station] + (side > 0 ? " north" : " south"), hinge, Quaternion.LookRotation(new Vector3(side, 0, 0)), leaf,
                new Vector3(gw * .5f, .85f, 0), new Vector3(gw - .06f, 1.7f, .1f), side > 0 ? 90f : -90f);
            leaf.transform.localPosition = Vector3.zero; leaf.transform.localRotation = Quaternion.Inverse(door.transform.rotation);
            foreach (var t in leaf.GetComponentsInChildren<Transform>(true)) t.gameObject.isStatic = false;
            Solid(col, "Gate post", new Vector3(x, P + .85f, zg1 + side * .05f), new Vector3(.1f, 1.7f, .1f));
        }

        // The token booth beside the fare line (it is a hiding spot: the clerk's long gone to the party).
        static void TokenBooth(int station, Transform root)
        {
            float P = L.PlatformY;
            foreach (int side in new[] { 1, -1 })
            {
                var c = new Vector3(SX(station, L.FareX - 2.6f), P, side * (L.StationWall - .75f));
                var spot = ExpansionKit.Hide(gameplay, $"{L.StationNames[station]} token booth {(side > 0 ? "north" : "south")}", c, side > 0 ? 180f : 0f,
                    new Vector3(0, .08f, 1.25f), new Vector3(0, .08f, 0), new Vector3(0, 1.1f, .7f), new Vector3(1.8f, 2.2f, 1.2f));
                var body = new Mb(1f); var win = new Mb(1f);
                body.Box(new Vector3(0, .5f, 0), new Vector3(1.9f, 1f, 1.3f));
                body.Box(new Vector3(0, 2.25f, 0), new Vector3(1.95f, .3f, 1.35f));
                win.Box(new Vector3(0, 1.55f, 0), new Vector3(1.85f, 1.1f, 1.25f));
                Merged(spot.transform, "Booth body", steel, body);
                Merged(spot.transform, "Booth glass", Mat("BoothGlass", new Color(.75f, .85f, .7f, .35f), .95f), win, false);
                var box = spot.gameObject.AddComponent<BoxCollider>(); box.center = new Vector3(0, 1.2f, 0); box.size = new Vector3(1.9f, 2.4f, 1.3f);
                SignText(spot.transform, "TOKENS", spot.transform.TransformPoint(new Vector3(0, 2.25f, .69f)), spot.transform.eulerAngles.y + 180f, .025f, new Color(1f, .85f, .4f));
                PointLight(root, "Token booth lamp", spot.transform.TransformPoint(new Vector3(0, 2f, 0)), new Color(1f, .9f, .7f), 1.2f, 4f);
                Marker("LockerExit_" + spot.name, spot.entryPoint.position);
            }
        }

        // Over the tracks at the far end: a stair up from each platform's back half and a deck across both trenches.
        static void Footbridge(int station, Transform root, Mb stairsMb, Mb steelMb, Mb tiles, Transform col)
        {
            float P = L.PlatformY, deck = L.BridgeDeck, bx = L.BridgeX, bh = L.BridgeHalf;
            int risers = 16; float rise = deck - P;
            var outward = new Vector3(station == 0 ? -1 : 1, 0, 0);
            float bridgeNear = bx - bh;   // |x| where the stairs arrive on the deck
            float run = (risers - 1) * Tread;
            float z0 = L.StairZ0 + .1f, z1 = L.StationWall - .05f, w = z1 - z0;
            var mb = new Mb(1f);
            foreach (int side in new[] { 1, -1 })
            {
                var foot = new Vector3(SX(station, bridgeNear - run), P, side * (z0 + z1) * .5f);
                Flight(stairsMb, col, foot, outward, w, rise, risers);
                // Stair handrails on the platform side.
                Railing(mb, new Vector3(SX(station, bridgeNear - run), P, side * z0) , new Vector3(SX(station, bridgeNear), deck, side * z0), 1f, 1.2f, .04f, false);
                Solid(col, "Bridge stair rail", (new Vector3(SX(station, bridgeNear - run), P, side * z0) + new Vector3(SX(station, bridgeNear), deck, side * z0)) * .5f + Vector3.up * .6f,
                    new Vector3(.1f, 1f, Mathf.Sqrt(run * run + rise * rise)), Quaternion.LookRotation(new Vector3(outward.x * run, rise, 0).normalized));
            }
            // The deck from wall to wall, with railings both sides.
            float xa = SX(station, bx - bh), xb = SX(station, bx + bh);
            var dmin = new Vector3(Mathf.Min(xa, xb), deck - .22f, -L.StationWall); var dmax = new Vector3(Mathf.Max(xa, xb), deck, L.StationWall);
            stairsMb.Span(dmin, dmax);
            Solid(col, "Footbridge deck", (dmin + dmax) * .5f, dmax - dmin);
            foreach (float x in new[] { xa, xb })
            {
                float zs = x == xa ? z0 : -z0;
                // The near rail runs between the two stair heads; the far rail the whole width.
                if (x == xa)
                {
                    Railing(mb, new Vector3(x, deck, -z0), new Vector3(x, deck, z0), 1.05f, 1.2f, .04f, true);
                    Solid(col, "Footbridge rail", new Vector3(x, deck + .55f, 0), new Vector3(.1f, 1.1f, z0 * 2));
                }
                else
                {
                    Railing(mb, new Vector3(x, deck, -L.StationWall), new Vector3(x, deck, L.StationWall), 1.05f, 1.2f, .04f, true);
                    Solid(col, "Footbridge rail", new Vector3(x, deck + .55f, 0), new Vector3(.1f, 1.1f, L.StationWall * 2));
                }
            }
            // Girders under the deck over the trench.
            steelMb.Span(new Vector3(Mathf.Min(xa, xb), deck - .4f, -L.Trench), new Vector3(Mathf.Min(xa, xb) + .25f, deck - .2f, L.Trench));
            steelMb.Span(new Vector3(Mathf.Max(xa, xb) - .25f, deck - .4f, -L.Trench), new Vector3(Mathf.Max(xa, xb), deck - .2f, L.Trench));
            Merged(root, "Footbridge railings", steel, mb);
            PointLight(root, "Footbridge fluorescent", new Vector3(SX(station, bx), L.DeckY - .3f, 0), new Color(.86f, .93f, 1f), 1.8f, 7f);
            Marker($"Bridge_{station}", new Vector3(SX(station, bx), deck + .05f, 0));
        }

        static void PlatformDressing(int station, Transform root)
        {
            float P = L.PlatformY;
            // A vending machine and trash cans, ads on the walls between the name bands.
            var vend = Flintprop("vending-machine", root, new Vector3(SX(station, L.FareX + 8.5f), P, L.StationWall - .5f), 180, 1f, true);
            Flintprop("trash-can", root, new Vector3(SX(station, L.FareX + 12f), P, -(L.StationWall - .45f)), 0, 1f, true);
            Flintprop("trash-can", root, new Vector3(SX(station, L.FareX + 21f), P, L.StationWall - .45f), 0, 1f, true);
            var ad = Mat("SubwayAd", Color.white, .6f, 0, Tex("Realistic/realistic_billboard.png"), null, new Color(.35f, .35f, .35f), Tex("Realistic/realistic_billboard.png"));
            var ads = new Mb(1f);
            foreach (int side in new[] { 1, -1 })
                for (float a = L.StationInner + 8.5f; a < L.StationOuter - 4f; a += 9f)
                    ads.Box(new Vector3(SX(station, a), P + 1.75f, side * (L.StationWall - .03f)), new Vector3(2.6f, 1.5f, .04f));
            var adsGo = Merged(root, "Platform ads", ad, ads, false);
            // The "train approaching" style info screen by the fare line.
            foreach (int side in new[] { 1, -1 })
            {
                var c = new Vector3(SX(station, L.FareX + 2f), L.DeckY - 1.1f, side * (L.Trench + .9f));
                var screen = new Mb(1f); screen.Box(c, new Vector3(.08f, .4f, 1.2f));
                Merged(root, "Arrival board", black, screen);
            }
            // Puddles of meltwater dripping from the stairwells.
            var wet = Mat("Meltwater", new Color(.2f, .22f, .25f, .55f), .95f);
            var puddles = new Mb(1f);
            foreach (int side in new[] { 1, -1 }) puddles.Top(new Vector3(SX(station, L.StationInner + 1.5f), P + .008f, side * (L.StairZ0 + .9f)), new Vector2(2.2f, 1.3f));
            Merged(root, "Meltwater", wet, puddles, false);
        }

        // Between the stations under the Blvd: the trench, a catwalk along each wall, steel down the middle, refuge niches,
        // and the signal room off the north catwalk.
        static void Tunnel(Mb tiles, Mb floors, Mb dark, Mb steelMb, Mb edge, Mb lamps, Transform col)
        {
            float P = L.PlatformY, T = L.TrackY, D = L.DeckY, half = L.StationInner;
            foreach (int side in new[] { 1, -1 })
            {
                float za = side > 0 ? L.Trench : -L.Catwalk, zb = side > 0 ? L.Catwalk : -L.Trench;
                floors.Span(new Vector3(-half, T, za), new Vector3(half, P, zb));
                Solid(col, "Catwalk", new Vector3(0, (T + P) * .5f, (za + zb) * .5f), new Vector3(half * 2, P - T, zb - za));
                edge.Span(new Vector3(-half, P, side > 0 ? L.Trench : -L.Trench - .3f), new Vector3(half, P + .006f, side > 0 ? L.Trench + .3f : -L.Trench));
                // The wall: concrete, the stair passages' inner walls behind it near the stations.
                float wz0 = side > 0 ? L.Catwalk : -L.Catwalk - .9f, wz1 = wz0 + .9f;
                // Leave the signal room's doorway (north side, x -0.7..0.7).
                if (side > 0)
                {
                    dark.Span(new Vector3(-half, P, wz0), new Vector3(-.7f, D, wz1)); dark.Span(new Vector3(.7f, P, wz0), new Vector3(half, D, wz1));
                    dark.Span(new Vector3(-.7f, P + 2.2f, wz0), new Vector3(.7f, D, wz1));
                    Solid(col, "Tunnel wall", new Vector3((-half - .7f) * .5f, (P + D) * .5f, (wz0 + wz1) * .5f), new Vector3(half - .7f, D - P, .9f));
                    Solid(col, "Tunnel wall", new Vector3((half + .7f) * .5f, (P + D) * .5f, (wz0 + wz1) * .5f), new Vector3(half - .7f, D - P, .9f));
                    Solid(col, "Tunnel wall over the signal room door", new Vector3(0, (P + 2.2f + D) * .5f, (wz0 + wz1) * .5f), new Vector3(1.4f, D - P - 2.2f, .9f));
                }
                else
                {
                    dark.Span(new Vector3(-half, P, wz0), new Vector3(half, D, wz1));
                    Solid(col, "Tunnel wall", new Vector3(0, (P + D) * .5f, (wz0 + wz1) * .5f), new Vector3(half * 2, D - P, .9f));
                }
                // Caged work lights along the wall, a blue light at the emergency phone.
                for (float x = -half + 4f; x < half; x += 8f)
                {
                    lamps.Box(new Vector3(x, D - .6f, side * (L.Catwalk - .15f)), new Vector3(.25f, .12f, .12f));
                    PointLight(subway, "Tunnel work light", new Vector3(x, D - .8f, side * (L.Catwalk - .4f)), new Color(1f, .82f, .55f), 1.1f, 7.5f);
                }
            }
            // Steel columns between the tracks.
            for (float x = -half + 2.5f; x < half; x += 5f)
            {
                steelMb.Box(new Vector3(x, (T + D) * .5f, 0), new Vector3(.3f, D - T, .3f));
                Solid(col, "Tunnel column", new Vector3(x, (T + D) * .5f, 0), new Vector3(.3f, D - T, .3f));
            }
            var blue = Mat("EmergencyBlue", new Color(.2f, .4f, 1f), .5f, 0, null, null, new Color(.6f, 1.2f, 4f));
            var b = new Mb(1f); b.Blob(new Vector3(-8f, D - .9f, -(L.Catwalk - .2f)), Vector3.one * .12f);
            Merged(subway, "Emergency phone light", blue, b, false);
            PointLight(subway, "Emergency phone blue", new Vector3(-8f, D - 1f, -(L.Catwalk - .5f)), new Color(.3f, .5f, 1f), 1f, 5f);
            SignalRoom(col);
            foreach (int side in new[] { 1, -1 }) Marker("Tunnel_" + (side > 0 ? "N" : "S"), new Vector3(0, P + .05f, side * (L.Trench + .7f)));
        }

        // Off the north catwalk under the crossing: relay racks, a desk, a locker to hide in. The arsenal cache and a stash.
        static void SignalRoom(Transform col)
        {
            float P = L.PlatformY;
            var room = Group(subway, "Signal room");
            float z0 = L.Catwalk + .9f, z1 = z0 + 3.2f, x0 = -2f, x1 = 2f, h = 2.7f;
            var walls = new Mb(2f);
            walls.Span(new Vector3(x0 - .3f, P - .2f, z0), new Vector3(x1 + .3f, P, z1 + .3f));
            walls.Span(new Vector3(x0 - .3f, P, z0), new Vector3(x0, P + h, z1 + .3f)); walls.Span(new Vector3(x1, P, z0), new Vector3(x1 + .3f, P + h, z1 + .3f));
            walls.Span(new Vector3(x0, P, z1), new Vector3(x1, P + h, z1 + .3f)); walls.Span(new Vector3(x0 - .3f, P + h, z0), new Vector3(x1 + .3f, P + h + .2f, z1 + .3f));
            // The short passage through the tunnel wall.
            walls.Span(new Vector3(-.7f - .3f, P, L.Catwalk), new Vector3(-.7f, P + 2.2f, z0)); walls.Span(new Vector3(.7f, P, L.Catwalk), new Vector3(.7f + .3f, P + 2.2f, z0));
            Merged(room, "Signal room walls", tunnelConcrete, walls);
            Solid(col, "Signal room floor", new Vector3(0, P - .1f, (L.Catwalk + z1) * .5f), new Vector3(x1 - x0 + .6f, .2f, z1 - L.Catwalk + .3f));
            Solid(col, "Signal room wall", new Vector3(x0 - .15f, P + h * .5f, (z0 + z1) * .5f), new Vector3(.3f, h, z1 - z0 + .3f));
            Solid(col, "Signal room wall", new Vector3(x1 + .15f, P + h * .5f, (z0 + z1) * .5f), new Vector3(.3f, h, z1 - z0 + .3f));
            Solid(col, "Signal room wall", new Vector3(0, P + h * .5f, z1 + .15f), new Vector3(x1 - x0, h, .3f));
            Solid(col, "Signal room ceiling", new Vector3(0, P + h + .1f, (z0 + z1) * .5f), new Vector3(x1 - x0 + .6f, .2f, z1 - z0 + .3f));
            Solid(col, "Signal room passage", new Vector3(-.85f, P + 1.1f, (L.Catwalk + z0) * .5f), new Vector3(.3f, 2.2f, z0 - L.Catwalk));
            Solid(col, "Signal room passage", new Vector3(.85f, P + 1.1f, (L.Catwalk + z0) * .5f), new Vector3(.3f, 2.2f, z0 - L.Catwalk));
            var racks = new Mb(1f);
            racks.Span(new Vector3(x0 + .1f, P, z1 - .6f), new Vector3(x0 + 1.4f, P + 2f, z1 - .05f));
            racks.Span(new Vector3(x1 - 1.1f, P, z0 + .3f), new Vector3(x1 - .1f, P + .78f, z0 + 1.1f));
            Merged(room, "Relay racks and desk", steel, racks);
            Solid(col, "Relay racks", new Vector3(x0 + .75f, P + 1f, z1 - .33f), new Vector3(1.3f, 2f, .55f));
            Solid(col, "Desk", new Vector3(x1 - .6f, P + .39f, z0 + .7f), new Vector3(1f, .78f, .8f));
            var leds = new Mb(1f);
            for (int i = 0; i < 18; i++) leds.Box(new Vector3(x0 + .25f + (i % 6) * .2f, P + .6f + (i / 6) * .45f, z1 - .62f), new Vector3(.05f, .05f, .02f));
            Merged(room, "Relay lamps", Mat("RelayLed", new Color(1f, .3f, .2f), .5f, 0, null, null, new Color(3f, .6f, .3f)), leds, false);
            PointLight(room, "Signal room bulb", new Vector3(0, P + h - .3f, (z0 + z1) * .5f), new Color(1f, .85f, .6f), 1.4f, 5f, true);
            var locker = ExpansionKit.Hide(gameplay, "Signal room locker", new Vector3(x1 - .45f, P, z1 - .4f), 180f, new Vector3(0, .08f, 1.05f), new Vector3(0, .08f, 0), new Vector3(0, 1.05f, .55f), new Vector3(1.1f, 2.1f, 1f));
            var lb = new Mb(1f); lb.Span(locker.transform.position + new Vector3(-.45f, 0, -.3f), locker.transform.position + new Vector3(.45f, 2f, .3f));
            Merged(room, "Locker", Mat("LockerGreen", new Color(.25f, .35f, .3f), .4f, .5f), lb);
            var lc = locker.gameObject.AddComponent<BoxCollider>(); lc.center = new Vector3(0, 1f, 0); lc.size = new Vector3(.9f, 2f, .6f);
            Marker("LockerExit_" + locker.name, locker.entryPoint.position);
            InteriorMarker(new Vector3(-.6f, P, z0 + 1.2f));
        }

        // Running rails, the third rail under its cover, and sleepers, for the whole line.
        static void Rails(float end)
        {
            var rails = new Mb(1f); var ties = new Mb(1f); var third = new Mb(1f);
            float T = L.TrackY;
            foreach (int track in new[] { 1, -1 })
            {
                float z = track * L.TrackZ;
                foreach (float g in new[] { -.72f, .72f }) rails.Span(new Vector3(-end, T, z + g - .04f), new Vector3(end, T + .16f, z + g + .04f));
                float tz = z + track * 1.25f;
                third.Span(new Vector3(-end, T, tz - .05f), new Vector3(end, T + .25f, tz + .05f));
                third.Span(new Vector3(-end, T + .25f, tz - .14f), new Vector3(end, T + .29f, tz + .14f));
                for (float x = -end; x < end; x += .75f) ties.Span(new Vector3(x - .11f, T - .02f, z - 1.25f), new Vector3(x + .11f, T + .08f, z + 1.25f));
            }
            Merged(subway, "Running rails", chrome, rails);
            Merged(subway, "Sleepers", darkWood, ties, false);
            Merged(subway, "Third rail", Mat("ThirdRailCover", new Color(.85f, .7f, .2f), .3f), third);
        }

        // ---------------------------------------------------------------- trains

        // Two trains of three cars (one per track), moved at run time by SubwayTrainPresenter from the timetable. Built at
        // the origin facing +x; the presenter places each car.
        static void Trains()
        {
            var root = Group(subway, "Trains");
            var presenter = root.gameObject.AddComponent<SubwayTrainPresenter>();
            var cars = new List<Transform>(); var doors = new List<Transform>(); var lights = new List<Light>(); doorSlides.Clear();
            for (int train = 0; train < 2; train++)
            {
                int direction = train == 0 ? 1 : -1;
                var t = Group(root, direction > 0 ? "Eastbound D train" : "Westbound D train");
                for (int car = 0; car < SubwayRules.Cars; car++)
                {
                    bool leading = car == 0, trailing = car == SubwayRules.Cars - 1;
                    var c = Car(t, $"Car {car + 1}", leading, trailing, direction, doors, train, car);
                    cars.Add(c);
                }
                // Headlights on the leading car.
                var head = new GameObject("Headlight").AddComponent<Light>();
                head.transform.SetParent(cars[cars.Count - SubwayRules.Cars], false);
                head.type = LightType.Spot; head.color = new Color(1f, .95f, .82f); head.intensity = 9f; head.range = 45f; head.spotAngle = 55f; head.innerSpotAngle = 25f;
                head.transform.localPosition = new Vector3(0, 1.3f, SubwayRules.CarLength * .5f + .1f); head.transform.localRotation = Quaternion.identity;
                head.shadows = LightShadows.None; lights.Add(head);
                var cab = new GameObject("Car interior light").AddComponent<Light>();
                cab.transform.SetParent(cars[cars.Count - 2], false); cab.type = LightType.Point; cab.color = new Color(.92f, .96f, 1f); cab.intensity = 2.2f; cab.range = 12f;
                cab.transform.localPosition = new Vector3(0, 3.1f, 0); lights.Add(cab);
            }
            presenter.cars = cars.ToArray(); presenter.doorLeaves = doors.ToArray(); presenter.doorSlides = doorSlides.ToArray(); presenter.lights = lights.ToArray();
            presenter.doorRest = doors.ConvertAll(d => d.localPosition).ToArray();
            foreach (var tr in root.GetComponentsInChildren<Transform>(true)) tr.gameObject.isStatic = false;
            // Parked out of sight until the presenter runs.
            foreach (var c in cars) c.position = new Vector3(0, -40f, 0);
        }

        static readonly List<Vector3> doorSlides = new List<Vector3>();

        static Transform Car(Transform parent, string name, bool leading, bool trailing, int direction, List<Transform> doors, int trainIndex, int carIndex)
        {
            // Car frame: +z along the car (its nose for the leading car), x across, y up from the track bed... the presenter
            // turns +z to the direction of travel and puts y = 0 on the rail tops.
            var car = Group(parent, name);
            float len = SubwayRules.CarLength, w = SubwayRules.CarWidth, floor = L.PlatformY + .05f - L.TrackY, roof = SubwayRules.CarHeight;
            var shell = new Mb(3.4f); var dark = new Mb(1f); var glow = new Mb(1f); var seats = new Mb(1f); var floorMb = new Mb(2f); var trim = new Mb(1f); var panes = new Mb(1f);
            // Sides with window bands and door gaps; built as panels so the doorways are open when the doors slide away.
            float[] doorAt = { -len * .5f + 2.6f, -1.6f, 1.6f, len * .5f - 2.6f };
            float doorW = 1.3f;
            // The platform is always on the car's +x side (the presenter turns +z to the way the train runs, and trains
            // keep right): those doors open; the far side's doors are drawn shut into the body.
            foreach (int s in new[] { -1, 1 })
            {
                float x = s * (w * .5f - .03f);
                float z = -len * .5f;
                if (s < 0)
                {
                    Panel(shell, panes, x, z, len * .5f, floor, roof, s);
                    foreach (float d in doorAt) trim.Box(new Vector3(x - .03f, (floor + roof - .5f) * .5f, d), new Vector3(.03f, roof - floor - .5f, .03f));
                    continue;
                }
                foreach (float d in doorAt)
                {
                    float a = d - doorW * .5f;
                    if (a > z) Panel(shell, panes, x, z, a, floor, roof, s);
                    z = d + doorW * .5f;
                    // The door frame (dark rubber) and the leaves (two per door, sliding apart).
                    trim.Box(new Vector3(x, (floor + roof - .5f) * .5f, d - doorW * .5f - .04f), new Vector3(.08f, roof - floor - .5f, .08f));
                    trim.Box(new Vector3(x, (floor + roof - .5f) * .5f, d + doorW * .5f + .04f), new Vector3(.08f, roof - floor - .5f, .08f));
                    shell.Box(new Vector3(x, roof - .25f, d), new Vector3(.08f, .5f, doorW + .1f));
                    foreach (int half in new[] { -1, 1 })
                    {
                        var leaf = Group(car, $"Door {s} {d:F1} {half}");
                        leaf.localPosition = new Vector3(x, 0, d + half * doorW * .25f);
                        var lm = new Mb(3.4f);
                        lm.Box(new Vector3(0, (floor + roof - .5f) * .5f, 0), new Vector3(.06f, roof - floor - .5f, doorW * .5f - .02f));
                        Merged(leaf, "Leaf", trainSide, lm);
                        doors.Add(leaf);
                        doorSlides.Add(new Vector3(0, 0, half * (doorW * .5f - .05f)));
                    }
                    // Where people step aboard (SubwayDoor): a trigger at the doorway on the platform side.
                    var way = Group(car, $"Doorway {d:F1}");
                    way.localPosition = new Vector3(w * .5f + .05f, floor + 1f, d);
                    var trigger = way.gameObject.AddComponent<BoxCollider>(); trigger.isTrigger = true; trigger.center = new Vector3(.3f, 0, 0); trigger.size = new Vector3(.9f, 2.1f, doorW);
                    var sd = way.gameObject.AddComponent<SubwayDoor>(); sd.train = trainIndex; sd.car = carIndex;
                }
                if (z < len * .5f) Panel(shell, panes, x, z, len * .5f, floor, roof, s);
            }
            // Ends (with a gangway door), roof, skirt, bogies.
            foreach (int e in new[] { -1, 1 })
            {
                bool cab = (e > 0 && leading) || (e < 0 && trailing);
                shell.Box(new Vector3(0, (floor + roof) * .5f, e * (len * .5f - .03f)), new Vector3(w, roof - floor, .06f));
                if (cab)
                {
                    // The cab end: a window, the headlights / tail lights, the D bullet over a destination sign.
                    dark.Box(new Vector3(-.6f, floor + 1.7f, e * len * .5f), new Vector3(.9f, .9f, .04f));
                    dark.Box(new Vector3(.75f, floor + 1.75f, e * len * .5f), new Vector3(.7f, .2f, .04f));
                    var lamp = Mat(e > 0 ? "TrainHeadlamp" : "TrainTailLamp", e > 0 ? new Color(1f, .97f, .85f) : new Color(1f, .1f, .08f), .7f, 0, null, null,
                        e > 0 ? new Color(6f, 5.6f, 4.6f) : new Color(4f, .3f, .2f));
                    var lm = new Mb(1f);
                    lm.Blob(new Vector3(-1.05f, floor + .5f, e * (len * .5f + .02f)), new Vector3(.13f, .13f, .05f));
                    lm.Blob(new Vector3(1.05f, floor + .5f, e * (len * .5f + .02f)), new Vector3(.13f, .13f, .05f));
                    Merged(car, "Cab lamps", lamp, lm, false);
                    var bullet = new Mb(1f); bullet.Blob(new Vector3(.75f, floor + 2.35f, e * (len * .5f + .02f)), new Vector3(.22f, .22f, .03f));
                    Merged(car, "D bullet", orange, bullet, false);
                    var sign = SignText(car, "D", car.TransformPoint(new Vector3(.75f, floor + 2.35f, e * (len * .5f + .05f))), e > 0 ? 180f : 0f, .05f, Color.white);
                    sign.transform.SetParent(car, true);
                }
                else trim.Box(new Vector3(0, (floor + roof) * .5f, e * (len * .5f + .2f)), new Vector3(1.2f, roof - floor - .2f, .4f));   // gangway bellows
            }
            dark.Box(new Vector3(0, roof + .05f, 0), new Vector3(w - .1f, .12f, len - .1f));
            dark.Box(new Vector3(0, floor - .35f, 0), new Vector3(w - .2f, .5f, len - .4f));
            foreach (int e in new[] { -1, 1 })
            {
                dark.Box(new Vector3(0, .45f, e * (len * .5f - 2.2f)), new Vector3(2.2f, .55f, 2.4f));
                foreach (float wz in new[] { -.7f, .7f }) foreach (int s in new[] { -1, 1 })
                    dark.Cylinder(new Vector3(s * .72f, .43f, e * (len * .5f - 2.2f) + wz), .4f, .1f, 12);
            }
            // Inside: floor, longitudinal orange-and-yellow seats, poles, ceiling lights.
            floorMb.Box(new Vector3(0, floor - .02f, 0), new Vector3(w - .12f, .04f, len - .12f));
            foreach (int s in new[] { -1, 1 })
            {
                float z = -len * .5f + .3f;
                foreach (float d in doorAt)
                {
                    float a = d - doorW * .5f - .25f;
                    if (a - z > .8f) { seats.Box(new Vector3(s * (w * .5f - .32f), floor + .45f, (z + a) * .5f), new Vector3(.48f, .1f, a - z)); seats.Box(new Vector3(s * (w * .5f - .1f), floor + .75f, (z + a) * .5f), new Vector3(.08f, .55f, a - z)); }
                    z = d + doorW * .5f + .25f;
                }
            }
            for (float z = -len * .5f + 1f; z < len * .5f; z += 2.1f) trim.Cylinder(new Vector3(0, floor, z), .025f, roof - floor - .3f, 6, false);
            glow.Box(new Vector3(-.6f, roof - .25f, 0), new Vector3(.12f, .03f, len - 1f)); glow.Box(new Vector3(.6f, roof - .25f, 0), new Vector3(.12f, .03f, len - 1f));
            Merged(car, "Body", trainSide, shell);
            Merged(car, "Underframe and roof", Mat("TrainDark", new Color(.08f, .08f, .09f), .35f, .4f), dark);
            // The windows are glass with the car's light in it (opaque glowing panes read as white cards from the platform).
            Merged(car, "Windows", Mat("TrainWindowGlass", new Color(.62f, .72f, .78f, .3f), .96f, 0, null, null, new Color(.16f, .18f, .2f)), panes, false);
            Merged(car, "Ceiling lamps", Mat("TrainInteriorGlow", new Color(.95f, .98f, 1f), .8f, 0, null, null, new Color(.85f, .9f, .95f)), glow, false);
            Merged(car, "Seats", Mat("TrainSeats", new Color(1f, .62f, .1f), .55f), seats);
            Merged(car, "Floor", trainFloor, floorMb, false);
            Merged(car, "Trim and poles", chrome, trim);
            return car;
        }

        // A side panel between doors: steel below and above, a window band in the middle.
        static void Panel(Mb shell, Mb panes, float x, float z0, float z1, float floor, float roof, int side)
        {
            float winBottom = floor + 1.05f, winTop = floor + 2.05f;
            shell.Span(new Vector3(x - .04f, floor - .2f, z0), new Vector3(x + .04f, winBottom, z1));
            shell.Span(new Vector3(x - .04f, winTop, z0), new Vector3(x + .04f, roof, z1));
            if (z1 - z0 > .9f)
            {
                panes.Span(new Vector3(x - .02f, winBottom, z0 + .2f), new Vector3(x + .02f, winTop, z1 - .2f));
                shell.Span(new Vector3(x - .045f, winBottom, z0), new Vector3(x + .045f, winTop, z0 + .2f));
                shell.Span(new Vector3(x - .045f, winBottom, z1 - .2f), new Vector3(x + .045f, winTop, z1));
            }
            else shell.Span(new Vector3(x - .04f, winBottom, z0), new Vector3(x + .04f, winTop, z1));
        }
    }
}
#endif
