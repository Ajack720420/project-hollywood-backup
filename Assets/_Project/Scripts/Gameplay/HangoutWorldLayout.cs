using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// The hangout's OPEN WORLD (HANGOUT_OPEN_WORLD_PLAN_2026-11-16.md, version 2): its own scene, HangoutWorld. Friends start
    /// at Four Corners, a square of New York streets; the Loop, a ring road, goes round it; four long roads leave it, one to
    /// each map, each about a three-minute drive. A gate at the end of each road takes the whole party through a loading
    /// screen into that map. Every number the builder, the runtime and the tests share lives here, and it is all pure.
    /// World frame: +X east, +Z north, ground datum y = 0.
    /// </summary>
    public static class HangoutWorldLayout
    {
        public const string Scene = "HangoutWorld";
        public const string DisplayName = "Open World";

        // ---------------------------------------------------------------- the hub
        /// <summary>Four Corners: a 72 m paved square at the origin with a roundabout island in the middle.</summary>
        public const float SquareHalf = 36f, IslandRadius = 9f;
        /// <summary>The Loop: straights at z = ±LoopRadius for x in ±LoopRadius, half circles of that radius round (±LoopRadius, 0).</summary>
        public const float LoopRadius = 160f, LoopWidth = 16f, LoopShoulder = 1.5f;
        /// <summary>Avenues from the square out to the Loop, and the town sections of the roads: carriageway plus sidewalks.</summary>
        public const float AvenueWidth = 14f, Sidewalk = 4.5f;
        /// <summary>The open road: carriageway and shoulders. The last stretch into a gate narrows.</summary>
        public const float RoadWidth = 14f, Shoulder = 2f, GateRoadWidth = 10f;
        /// <summary>Ground exists this far either side of a road's centre line, and all round the Loop out to HubMargin.</summary>
        public const float CorridorHalfWidth = 350f, HubMargin = 300f;
        /// <summary>Somebody this far out from every road (or the hub) is put back inside: the edge is a berm, trees and fog.</summary>
        public const float BoundsSlack = 6f;
        /// <summary>
        /// From Four Corners to each gate, measured along the road. A perfect flat-out run takes about 2:55 (the headless test
        /// drives it); real driving, with the bends taken less than perfectly, comes in around three minutes. (The plan's
        /// starting value was 6,000 m, which a perfect run did in 2:33.)
        /// </summary>
        public const float RouteLength = 6800f;
        /// <summary>The last stretch before a gate: a slow S-bend and a straight run in.</summary>
        public const float ApproachLength = 300f, ApproachRadius = 80f;
        public const float SampleStep = 5f;
        /// <summary>A guest or a car this far below the ground datum is put back on the road (valley floors are well above it).</summary>
        public const float FallY = -80f;

        // ---------------------------------------------------------------- lands
        public enum Land : byte
        {
            Hub, Uptown, RiverFlats, PineHills, SnowyOutskirts,
            Eastside, RailYards, Farmland, OakWoods, RunDownStrip,
            Lakeside, Meadows, PineForest, Swamp,
            SunsetRow, DesertScrub, OrangeGroves, CoastalHills,
        }

        public enum Ground : byte { Grass, Dirt, Snow, Sand }
        public enum Trees : byte { None, Pine, Oak, Palm, Orange, Cypress, Mixed, Swamp }

        /// <summary>What a stretch of land looks like and how it feels to drive through.</summary>
        public sealed class LandInfo
        {
            public Land land;
            public string name;
            /// <summary>A town: sidewalks, street lamps, New York houses along both sides.</summary>
            public bool town;
            public Ground ground;
            /// <summary>Hills either side of the road, metres up and down.</summary>
            public float relief;
            public Trees trees;
            /// <summary>Trees per hectare near the road.</summary>
            public float treeDensity;
            /// <summary>Fog density and colour (neutral: the user dislikes a blue night).</summary>
            public float fog;
            public Color fogColor;
            public bool snow;
            /// <summary>Ground tint, 0..1 dry: lush green at 0, straw at 1.</summary>
            public float dry;
        }

        static LandInfo L(Land land, string name, bool town, Ground ground, float relief, Trees trees, float density, float fog, Color fogColor, bool snow = false, float dry = 0f) =>
            new LandInfo { land = land, name = name, town = town, ground = ground, relief = relief, trees = trees, treeDensity = density, fog = fog, fogColor = fogColor, snow = snow, dry = dry };

        static readonly Color NightHaze = new Color(.132f, .140f, .152f), WarmHaze = new Color(.144f, .142f, .148f), ColdHaze = new Color(.155f, .164f, .176f),
            SwampHaze = new Color(.124f, .152f, .142f), SmogHaze = new Color(.128f, .134f, .142f);

        public static readonly LandInfo[] Lands =
        {
            L(Land.Hub, "FOUR CORNERS", true, Ground.Grass, 1.5f, Trees.Mixed, 6f, .0042f, NightHaze),
            L(Land.Uptown, "UPTOWN", true, Ground.Grass, 1f, Trees.Oak, 8f, .0042f, NightHaze),
            L(Land.RiverFlats, "THE RIVER FLATS", false, Ground.Grass, 3f, Trees.Mixed, 14f, .0054f, NightHaze),
            L(Land.PineHills, "THE PINE HILLS", false, Ground.Snow, 14f, Trees.Pine, 70f, .0058f, ColdHaze, true),
            L(Land.SnowyOutskirts, "THE SNOWY OUTSKIRTS", true, Ground.Snow, 6f, Trees.Pine, 18f, .0066f, ColdHaze, true),
            L(Land.Eastside, "EASTSIDE", true, Ground.Grass, 1f, Trees.Oak, 6f, .0046f, SmogHaze, false, .25f),
            L(Land.RailYards, "THE RAIL YARDS", false, Ground.Dirt, 2f, Trees.Oak, 5f, .0054f, SmogHaze, false, .35f),
            L(Land.Farmland, "THE FARMLAND", false, Ground.Grass, 3f, Trees.Oak, 4f, .0048f, NightHaze, false, .18f),
            L(Land.OakWoods, "THE OAK WOODS", false, Ground.Grass, 8f, Trees.Oak, 78f, .0062f, NightHaze, false, .10f),
            L(Land.RunDownStrip, "THE STRIP", true, Ground.Dirt, 1f, Trees.Oak, 5f, .0054f, SmogHaze, false, .35f),
            L(Land.Lakeside, "LAKESIDE", true, Ground.Grass, 1f, Trees.Mixed, 10f, .0046f, NightHaze),
            L(Land.Meadows, "THE MEADOWS", false, Ground.Grass, 6f, Trees.Mixed, 8f, .0052f, NightHaze, false, .08f),
            L(Land.PineForest, "THE PINE FOREST", false, Ground.Grass, 10f, Trees.Pine, 88f, .0070f, SwampHaze, false, .06f),
            L(Land.Swamp, "THE SWAMP", false, Ground.Grass, 2f, Trees.Swamp, 58f, .0088f, SwampHaze, false, 0f),
            L(Land.SunsetRow, "SUNSET ROW", true, Ground.Grass, 1f, Trees.Palm, 10f, .0038f, WarmHaze, false, .22f),
            L(Land.DesertScrub, "THE DESERT", false, Ground.Sand, 18f, Trees.Cypress, 2.2f, .0036f, WarmHaze, false, .65f),
            L(Land.OrangeGroves, "THE ORANGE GROVES", false, Ground.Grass, 3f, Trees.Orange, 60f, .0042f, WarmHaze, false, .08f),
            L(Land.CoastalHills, "THE COASTAL HILLS", false, Ground.Grass, 16f, Trees.Palm, 15f, .0042f, WarmHaze, false, .38f),
        };

        public static LandInfo Info(Land land) => Lands[(int)land];

        // ---------------------------------------------------------------- the four roads
        public enum GateKind : byte { Viaduct, Underpass, CoveredBridge, Tunnel }
        public enum BridgeKind : byte { Truss, Overpass, Timber, Arch }

        /// <summary>A bridge on a road: the road runs on at its own height and the ground drops away under it.</summary>
        public readonly struct Bridge
        {
            public readonly float s, span, depth; public readonly BridgeKind kind; public readonly bool water;
            public Bridge(float s, float span, float depth, BridgeKind kind, bool water) { this.s = s; this.span = span; this.depth = depth; this.kind = kind; this.water = water; }
        }

        public sealed class Road
        {
            public int index;
            /// <summary>"THE NORTH ROAD", and the map at its end.</summary>
            public string name, mapScene, mapName, destinationLabel;
            public GateKind gate;
            /// <summary>Where the road leaves the Loop and which way it heads (degrees, 0 = north, 90 = east).</summary>
            public Vector3 start; public float startHeading;
            /// <summary>Four Corners' edge to the Loop, along the avenue.</summary>
            public float avenueLength;
            /// <summary>Centre line every SampleStep metres, ground height included, and the heading at each sample.</summary>
            public Vector3[] points; public float[] headings;
            public float length;
            /// <summary>Where each land starts along the road (metres from the Loop) and which land it is.</summary>
            public float[] landStarts; public Land[] lands;
            public Bridge bridge;
            internal (Vector3 centre, float radius)[] pads;

            public float RouteLength => avenueLength + length;
            public Vector3 End => points[points.Length - 1];
            public float EndHeading => headings[headings.Length - 1];
            public Vector3 Forward(float s) { float h = HeadingAt(s) * Mathf.Deg2Rad; return new Vector3(Mathf.Sin(h), 0f, Mathf.Cos(h)); }
            public Vector3 Right(float s) { var f = Forward(s); return new Vector3(f.z, 0f, -f.x); }

            public Vector3 PointAt(float s)
            {
                s = Mathf.Clamp(s, 0f, length);
                float f = s / SampleStep; int i = Mathf.Min(points.Length - 2, Mathf.FloorToInt(f));
                return Vector3.Lerp(points[i], points[i + 1], f - i);
            }

            public float HeadingAt(float s)
            {
                s = Mathf.Clamp(s, 0f, length);
                float f = s / SampleStep; int i = Mathf.Min(headings.Length - 2, Mathf.FloorToInt(f));
                return Mathf.LerpAngle(headings[i], headings[i + 1], f - i);
            }

            public Land LandAt(float s)
            {
                Land at = lands[0];
                for (int i = 0; i < landStarts.Length; i++) if (s >= landStarts[i]) at = lands[i];
                return at;
            }

            /// <summary>Carriageway width at s: the road narrows over the last stretch into the gate.</summary>
            public float WidthAt(float s) => Mathf.Lerp(RoadWidth, GateRoadWidth, Mathf.InverseLerp(length - ApproachLength, length - ApproachLength + 60f, s));

            /// <summary>True for the town stretches (sidewalks and lamps), and the ground there is kept flat.</summary>
            public bool TownAt(float s) => Info(LandAt(s)).town;

            /// <summary>The gate trigger: across the road at its far end. Centre, yaw (the way into the gate) and half size.</summary>
            public Vector3 GateCentre => PointAt(length - 6f) + Vector3.up * 3f;
            public Vector3 GateHalfSize => new Vector3(GateRoadWidth * .5f + 3f, 3f, 6f);

            /// <summary>The road-end lot: a paved bay beside the road just before the gate, for cars and for people coming back.</summary>
            public Vector3 LotCentre { get { float s = length - LotBack; return PointAt(s) + Right(s) * LotOffset; } }
            public float LotYaw => Mathf.Repeat(HeadingAt(length - LotBack) + 180f, 360f);
            /// <summary>Where someone coming back from the map stands: in the lot, facing back toward the hub.</summary>
            public Vector3 Arrival => LotCentre;
        }

        public const float LotBack = 110f, LotOffset = 20f, LotHalfWidth = 13f, LotHalfLength = 22f;

        public static readonly Road[] Roads = BuildRoads();

        public static Road North => Roads[0];
        public static Road East => Roads[1];
        public static Road South => Roads[2];
        public static Road West => Roads[3];

        public static Road RoadTo(string mapScene)
        {
            foreach (var r in Roads) if (r.mapScene == mapScene) return r;
            return null;
        }

        static Road[] BuildRoads()
        {
            var roads = new[]
            {
                NewRoad(0, "THE NORTH ROAD", WhitePartyLayout.Scene, "THE WHITE PARTY", "NEW YORK", GateKind.Viaduct, new Vector3(0f, 0f, LoopRadius), 0f, LoopRadius - SquareHalf, 101,
                    new[] { (Land.Uptown, 600f), (Land.RiverFlats, 900f), (Land.PineHills, 1800f), (Land.SnowyOutskirts, 1400f) }, 1, BridgeKind.Truss, true),
                NewRoad(1, "THE EAST ROAD", MapLandmarks.Scene, "DETROIT", "DETROIT", GateKind.Underpass, new Vector3(LoopRadius * 2f, 0f, 0f), 90f, LoopRadius * 2f - SquareHalf, 202,
                    new[] { (Land.Eastside, 600f), (Land.RailYards, 1300f), (Land.Farmland, 1600f), (Land.OakWoods, 1200f), (Land.RunDownStrip, 500f) }, 1, BridgeKind.Overpass, false),
                NewRoad(2, "THE SOUTH ROAD", CristalLakeLayout.Scene, "CRISTAL LAKE", "CRISTAL LAKE", GateKind.CoveredBridge, new Vector3(0f, 0f, -LoopRadius), 180f, LoopRadius - SquareHalf, 303,
                    new[] { (Land.Lakeside, 600f), (Land.Meadows, 1400f), (Land.PineForest, 1800f), (Land.Swamp, 1400f) }, 2, BridgeKind.Timber, true),
                NewRoad(3, "THE WEST ROAD", FreakwoodHillsLayout.Scene, "FREAKWOOD HILLS", "FREAKWOOD", GateKind.Tunnel, new Vector3(-LoopRadius * 2f, 0f, 0f), 270f, LoopRadius * 2f - SquareHalf, 404,
                    new[] { (Land.SunsetRow, 600f), (Land.DesertScrub, 1600f), (Land.OrangeGroves, 1300f), (Land.CoastalHills, 1600f) }, 1, BridgeKind.Arch, false),
            };
            return roads;
        }

        // A deterministic 0..1 from integers (no System.Random, so Unity and the headless tests agree to the bit).
        public static float Hash01(int a, int b, int seed = 0)
        {
            unchecked
            {
                uint h = (uint)(a * 374761393 + b * 668265263 + seed * 1442695041);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xFFFFFF) / 16777215f;
            }
        }

        static Road NewRoad(int index, string name, string scene, string mapName, string label, GateKind gate, Vector3 start, float heading, float avenue, int seed,
            (Land land, float metres)[] lands, int bridgeLand, BridgeKind bridgeKind, bool water)
        {
            var road = new Road { index = index, name = name, mapScene = scene, mapName = mapName, destinationLabel = label, gate = gate, start = start, startHeading = heading, avenueLength = avenue };
            float length = RouteLength - avenue;
            var plan = PlanRoad(length, seed);
            Trace(road, plan, heading);
            // Lands: their planned lengths scaled to the road.
            float planned = 0f; foreach (var l in lands) planned += l.metres;
            road.landStarts = new float[lands.Length]; road.lands = new Land[lands.Length];
            float at = 0f;
            for (int i = 0; i < lands.Length; i++) { road.landStarts[i] = at; road.lands[i] = lands[i].land; at += lands[i].metres * road.length / planned; }
            // The bridge: the middle of the longest straight inside its land.
            float from = road.landStarts[bridgeLand], to = bridgeLand + 1 < lands.Length ? road.landStarts[bridgeLand + 1] : road.length - ApproachLength;
            float bridgeS = BestStraight(road, plan, from + 120f, to - 120f);
            float span = bridgeKind == BridgeKind.Overpass ? 70f : bridgeKind == BridgeKind.Truss ? 120f : bridgeKind == BridgeKind.Arch ? 90f : 60f;
            float depth = bridgeKind == BridgeKind.Arch ? 22f : bridgeKind == BridgeKind.Truss ? 13f : bridgeKind == BridgeKind.Overpass ? 8f : 7f;
            road.bridge = new Bridge(bridgeS, span, depth, bridgeKind, water);
            Heights(road, seed);
            return road;
        }

        /// <summary>One piece of a road: a straight, or an arc (turn in degrees, + to the right) of a radius.</summary>
        public readonly struct Piece
        {
            public readonly float straight, turn, radius;
            public Piece(float straight, float turn, float radius) { this.straight = straight; this.turn = turn; this.radius = radius; }
            public float Length => straight + Mathf.Abs(turn) * Mathf.Deg2Rad * radius;
        }

        /// <summary>
        /// The road as straights and bends: bends at least every 900 m, radius 300-650 m, heading kept within 35 degrees of
        /// straight out (so neighbouring roads' corridors never meet), then the slow S-bend and the run into the gate.
        /// </summary>
        public static List<Piece> PlanRoad(float length, int seed)
        {
            var pieces = new List<Piece>();
            float body = length - ApproachLength;
            float heading = 0f, s = 0f;
            // Out of the Loop straight, so the town is a proper street.
            pieces.Add(new Piece(380f, 0f, 0f)); s += 380f;
            for (int i = 0; i < 40; i++)
            {
                float straight = Mathf.Lerp(160f, 560f, Hash01(i, 1, seed));
                float radius = Mathf.Lerp(320f, 650f, Hash01(i, 2, seed));
                float magnitude = Mathf.Lerp(16f, 36f, Hash01(i, 3, seed));
                float limit = s < 1500f ? 20f : 35f;
                float sign = heading > 6f ? -1f : heading < -6f ? 1f : Hash01(i, 4, seed) < .5f ? -1f : 1f;
                float turn = Mathf.Clamp(heading + sign * magnitude, -limit, limit) - heading;
                var piece = new Piece(straight, turn, radius);
                // The last free bend straightens the road out, and a straight fills what is left.
                float closing = Mathf.Abs(heading + turn) * Mathf.Deg2Rad * 420f;
                if (s + piece.Length + closing + 200f > body) break;
                pieces.Add(piece); s += piece.Length; heading += turn;
            }
            float back = -heading, backLength = Mathf.Abs(back) * Mathf.Deg2Rad * 420f;
            float fill = Mathf.Max(60f, body - s - backLength);
            // No straight longer than 900 m: split a long fill with a gentle kink each way.
            if (fill > 880f)
            {
                float half = (fill - 2f * 12f * Mathf.Deg2Rad * 600f) * .5f;
                pieces.Add(new Piece(half, 12f, 600f)); pieces.Add(new Piece(0f, -12f, 600f));
                pieces.Add(new Piece(Mathf.Max(0f, half), back, 420f));
            }
            else pieces.Add(new Piece(fill, back, 420f));
            // The approach: a slow S-bend, then a straight into the gate.
            float bend = 35f, bendLength = bend * Mathf.Deg2Rad * ApproachRadius;
            pieces.Add(new Piece(20f, bend, ApproachRadius));
            pieces.Add(new Piece(40f, -bend, ApproachRadius));
            pieces.Add(new Piece(Mathf.Max(20f, ApproachLength - 60f - 2f * bendLength), 0f, 0f));
            return pieces;
        }

        // Walks the pieces out from the road's start, sampling every SampleStep metres.
        static void Trace(Road road, List<Piece> plan, float heading)
        {
            var pts = new List<Vector3>(1300); var hs = new List<float>(1300);
            Vector3 p = road.start; float h = heading;
            pts.Add(p); hs.Add(h);
            float carry = 0f;   // distance walked since the last sample
            void Step(float metres, float turnPerMetre)
            {
                float left = metres;
                while (left > 1e-4f)
                {
                    float step = Mathf.Min(left, SampleStep - carry, .5f);
                    float mid = (h + turnPerMetre * step * .5f) * Mathf.Deg2Rad;
                    p += new Vector3(Mathf.Sin(mid), 0f, Mathf.Cos(mid)) * step;
                    h += turnPerMetre * step;
                    left -= step; carry += step;
                    if (carry >= SampleStep - 1e-4f) { pts.Add(p); hs.Add(h); carry = 0f; }
                }
            }
            foreach (var piece in plan)
            {
                Step(piece.straight, 0f);
                if (piece.radius > 0f && Mathf.Abs(piece.turn) > 0f)
                {
                    float arc = Mathf.Abs(piece.turn) * Mathf.Deg2Rad * piece.radius;
                    Step(arc, piece.turn / arc);
                }
            }
            if (carry > .5f) { pts.Add(p); hs.Add(h); }
            road.points = pts.ToArray(); road.headings = hs.ToArray();
            road.length = (road.points.Length - 1) * SampleStep;
        }

        // The longest straight stretch between two distances (where the plan has no bend), its middle.
        static float BestStraight(Road road, List<Piece> plan, float from, float to)
        {
            float s = 0f, best = (from + to) * .5f, bestLength = -1f;
            foreach (var piece in plan)
            {
                float a = Mathf.Max(s, from), b = Mathf.Min(s + piece.straight, to);
                if (b - a > bestLength) { bestLength = b - a; best = (a + b) * .5f; }
                s += piece.Length;
            }
            return best;
        }

        // The road's own rise and fall, built from its grade so the grade is bounded by construction: two long waves (under
        // 5.5% together, crests a car at 40 m/s stays down on), none leaving the Loop, none across the bridge (its deck is level)
        // and none over the last stretch into the gate.
        static void Heights(Road road, int seed)
        {
            float phaseA = Hash01(seed, 7) * 6.283f, phaseB = Hash01(seed, 8) * 6.283f;
            float y = 0f;
            road.points[0].y = 0f;
            for (int i = 1; i < road.points.Length; i++)
            {
                float mid = (i - .5f) * SampleStep;
                y += GradeAt(road, mid, phaseA, phaseB) * SampleStep;
                road.points[i].y = y;
            }
        }

        public const float MaxGrade = .06f;

        static float GradeAt(Road road, float s, float phaseA, float phaseB)
        {
            float wave = .034f * Mathf.Sin(s / 1900f * 6.283f + phaseA) + .019f * Mathf.Sin(s / 1050f * 6.283f + phaseB);
            float half = road.bridge.span * .5f;
            float mask = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(150f, 420f, s))
                * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(half + 10f, half + 160f, Mathf.Abs(s - road.bridge.s)))
                * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(road.length - 520f, road.length - ApproachLength, s)));
            return wave * mask;
        }

        // ---------------------------------------------------------------- where things are
        /// <summary>The nearest road (or hub street) to a point: which, how far along, how far off it, the road's height there.</summary>
        public struct Near
        {
            /// <summary>The road's index, or -1 for the hub's streets (the square, the avenues and the Loop).</summary>
            public int road;
            public float s, distance, y;
            /// <summary>Half the paved width there (carriageway plus shoulders or sidewalks).</summary>
            public float halfPaved;
            public Land land;
            public bool InHub => road < 0;
        }

        /// <summary>Distance from a point to the Loop's centre line (the stadium).</summary>
        public static float LoopDistance(float x, float z)
        {
            float ax = Mathf.Abs(x);
            if (ax <= LoopRadius) return Mathf.Abs(Mathf.Abs(z) - LoopRadius);
            float dx = ax - LoopRadius;
            return Mathf.Abs(Mathf.Sqrt(dx * dx + z * z) - LoopRadius);
        }

        /// <summary>True inside the Loop, or within HubMargin outside it.</summary>
        public static bool InHubZone(float x, float z)
        {
            float ax = Mathf.Abs(x);
            float outside = ax <= LoopRadius ? Mathf.Abs(z) - LoopRadius : Mathf.Sqrt((ax - LoopRadius) * (ax - LoopRadius) + z * z) - LoopRadius;
            return outside <= HubMargin;
        }

        public static bool InSquare(float x, float z) => Mathf.Abs(x) <= SquareHalf && Mathf.Abs(z) <= SquareHalf;

        static float SegmentDistance(float px, float pz, float ax, float az, float bx, float bz, out float t)
        {
            float dx = bx - ax, dz = bz - az, len2 = dx * dx + dz * dz;
            t = len2 > 1e-6f ? Mathf.Clamp01(((px - ax) * dx + (pz - az) * dz) / len2) : 0f;
            float cx = ax + dx * t - px, cz = az + dz * t - pz;
            return Mathf.Sqrt(cx * cx + cz * cz);
        }

        // A coarse grid over every road's samples, so "the nearest road" is a few cells' look, not thousands of segments.
        const float Cell = 100f;
        static Dictionary<long, List<int>> _grid;   // cell -> packed (road << 16 | sample)
        static long Key(int cx, int cz) => ((long)cx << 32) ^ (uint)cz;

        static Dictionary<long, List<int>> Grid()
        {
            if (_grid != null) return _grid;
            var grid = new Dictionary<long, List<int>>();
            for (int r = 0; r < Roads.Length; r++)
            {
                var pts = Roads[r].points;
                for (int i = 0; i < pts.Length - 1; i++)
                {
                    var a = pts[i]; var b = pts[i + 1];
                    int x0 = Mathf.FloorToInt(Mathf.Min(a.x, b.x) / Cell), x1 = Mathf.FloorToInt(Mathf.Max(a.x, b.x) / Cell);
                    int z0 = Mathf.FloorToInt(Mathf.Min(a.z, b.z) / Cell), z1 = Mathf.FloorToInt(Mathf.Max(a.z, b.z) / Cell);
                    for (int cx = x0; cx <= x1; cx++)
                        for (int cz = z0; cz <= z1; cz++)
                        {
                            long k = Key(cx, cz);
                            if (!grid.TryGetValue(k, out var list)) grid[k] = list = new List<int>(8);
                            list.Add(r << 16 | i);
                        }
                }
            }
            return _grid = grid;
        }

        /// <summary>The nearest road or hub street within <paramref name="reach"/> metres (distance = reach + 1 when none).</summary>
        public static Near Nearest(float x, float z, float reach = CorridorHalfWidth + 120f)
        {
            var near = new Near { road = -2, distance = reach + 1f };
            // The hub's streets.
            float loop = LoopDistance(x, z);
            if (loop < near.distance) near = new Near { road = -1, distance = loop, y = 0f, halfPaved = LoopWidth * .5f + LoopShoulder, land = Land.Hub };
            float square = Mathf.Max(0f, Mathf.Max(Mathf.Abs(x), Mathf.Abs(z)) - SquareHalf);
            if (square < near.distance) near = new Near { road = -1, distance = square, y = 0f, halfPaved = 0f, land = Land.Hub };
            // Avenues: (0, ±SquareHalf)..(0, ±LoopRadius) and (±SquareHalf, 0)..(±2·LoopRadius, 0).
            float avenueHalf = AvenueWidth * .5f + Sidewalk;
            float nAve = SegmentDistance(x, z, 0f, SquareHalf, 0f, LoopRadius, out _), sAve = SegmentDistance(x, z, 0f, -SquareHalf, 0f, -LoopRadius, out _);
            float eAve = SegmentDistance(x, z, SquareHalf, 0f, LoopRadius * 2f, 0f, out _), wAve = SegmentDistance(x, z, -SquareHalf, 0f, -LoopRadius * 2f, 0f, out _);
            float ave = Mathf.Min(Mathf.Min(nAve, sAve), Mathf.Min(eAve, wAve));
            if (ave < near.distance) near = new Near { road = -1, distance = ave, y = 0f, halfPaved = avenueHalf, land = Land.Hub };

            // The roads, ring by ring of grid cells until no closer segment can exist.
            var grid = Grid();
            int cx = Mathf.FloorToInt(x / Cell), cz = Mathf.FloorToInt(z / Cell);
            int rings = Mathf.CeilToInt(Mathf.Min(reach, near.distance) / Cell) + 1;
            for (int ring = 0; ring <= rings; ring++)
            {
                if ((ring - 1) * Cell > near.distance) break;
                for (int ix = -ring; ix <= ring; ix++)
                    for (int iz = -ring; iz <= ring; iz++)
                    {
                        if (Mathf.Max(Mathf.Abs(ix), Mathf.Abs(iz)) != ring) continue;
                        if (!grid.TryGetValue(Key(cx + ix, cz + iz), out var list)) continue;
                        foreach (int packed in list)
                        {
                            int r = packed >> 16, i = packed & 0xFFFF;
                            var pts = Roads[r].points;
                            var a = pts[i]; var b = pts[i + 1];
                            float d = SegmentDistance(x, z, a.x, a.z, b.x, b.z, out float t);
                            if (d >= near.distance) continue;
                            float s = (i + t) * SampleStep;
                            var road = Roads[r];
                            near = new Near
                            {
                                road = r, s = s, distance = d, y = Mathf.Lerp(a.y, b.y, t), land = road.LandAt(s),
                                halfPaved = road.WidthAt(s) * .5f + (road.TownAt(s) ? Sidewalk : Shoulder),
                            };
                        }
                    }
            }
            return near;
        }

        /// <summary>Inside the world: the hub zone, or near enough to a road.</summary>
        public static bool InWorld(float x, float z) => InHubZone(x, z) || Nearest(x, z).distance <= CorridorHalfWidth;

        /// <summary>The land a point is in (the hub inside its zone).</summary>
        public static Land LandAt(float x, float z)
        {
            if (InHubZone(x, z)) return Land.Hub;
            var near = Nearest(x, z);
            return near.road >= 0 ? near.land : Land.Hub;
        }

        // ---------------------------------------------------------------- the ground
        static float ValueNoise(float x, float z, int seed)
        {
            int ix = Mathf.FloorToInt(x), iz = Mathf.FloorToInt(z);
            float fx = x - ix, fz = z - iz;
            fx = fx * fx * (3f - 2f * fx); fz = fz * fz * (3f - 2f * fz);
            float a = Hash01(ix, iz, seed), b = Hash01(ix + 1, iz, seed), c = Hash01(ix, iz + 1, seed), d = Hash01(ix + 1, iz + 1, seed);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fz) * 2f - 1f;
        }

        /// <summary>Rolling hills, -1..1: three octaves, long wavelengths first.</summary>
        public static float Hills(float x, float z) =>
            ValueNoise(x / 260f, z / 260f, 11) * .6f + ValueNoise(x / 110f, z / 110f, 12) * .3f + ValueNoise(x / 40f, z / 40f, 13) * .1f;

        /// <summary>Relief either side of a road at s, blended across land changes so the hills never step.</summary>
        public static float ReliefAt(Road road, float s)
        {
            float relief = 0f, weight = 0f;
            for (int k = -2; k <= 2; k++)
            {
                float probe = s + k * 70f, w = 1f - Mathf.Abs(k) * .3f;
                relief += Info(road.LandAt(probe)).relief * w; weight += w;
            }
            float hub = Info(Land.Hub).relief;
            return Mathf.Lerp(hub, relief / weight, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, 400f, s)));
        }

        /// <summary>The bridge's valley under a road: how deep the ground drops at this point, 0 outside it.</summary>
        public static float ValleyDepth(Road road, float s)
        {
            var b = road.bridge;
            float half = b.span * .5f;
            float u = Mathf.Abs(s - b.s);
            if (u >= half + 30f) return 0f;
            // Steep banks under the bridge's ends, flat bottom in the middle.
            return b.depth * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(half - 18f, half + 30f, u)));
        }

        /// <summary>
        /// Ground height anywhere in the world: level with the road on the paved part, easing into the land's hills off it, a
        /// valley under each road's bridge, and a berm rising at the corridor's edge so the world's end is a hillside.
        /// </summary>
        public static float GroundHeight(float x, float z) => GroundHeight(x, z, Nearest(x, z));

        public static float GroundHeight(float x, float z, Near near)
        {
            float d = near.distance;
            if (near.road < -1) d = CorridorHalfWidth + 120f;
            float baseY = near.road >= 0 ? near.y : 0f;
            float relief = near.road >= 0 ? ReliefAt(Roads[near.road], near.s) : Info(Land.Hub).relief;
            bool hub = InHubZone(x, z);
            if (hub) relief = Info(Land.Hub).relief;
            // Towns keep their blocks flat for the houses, out to 70 m.
            bool town = near.road >= 0 ? Roads[near.road].TownAt(near.s) : hub;
            float flatTo = near.halfPaved + (town ? 46f : 3f);
            float blend = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(flatTo, flatTo + (town ? 60f : 45f), d));
            float hills = Hills(x, z) * relief;
            // Hills rise away from the road more than they dip: the road sits in a shallow valley.
            hills = hills * .75f + relief * .35f * Mathf.InverseLerp(flatTo, 240f, d);
            float edge = d;
            float berm = 34f * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(CorridorHalfWidth - 110f, CorridorHalfWidth + 10f, edge))
                + 30f * Mathf.InverseLerp(CorridorHalfWidth + 10f, CorridorHalfWidth + 120f, edge);
            float h = Mathf.Lerp(baseY - .12f, baseY + hills, blend) + berm * Mathf.Lerp(.4f, 1f, blend);
            if (near.road >= 0)
            {
                var road = Roads[near.road];
                float valley = ValleyDepth(road, near.s);
                if (valley > 0f) h = Mathf.Min(h, baseY - .12f) - valley * Mathf.Lerp(1f, .55f, Mathf.InverseLerp(120f, 300f, d));
                // The swamp: the road runs on a causeway, the ground either side sinks into pools (the builder fills them).
                float swamp = SwampWeight(road, near.s);
                if (swamp > 0f) h -= SwampDip * swamp * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(near.halfPaved + 3f, near.halfPaved + 13f, d)) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(170f, 260f, d)));
                // Level pads at each road's end: round the gate's set piece and under the lot beside the road.
                foreach (var pad in Pads(road))
                {
                    float dx = x - pad.centre.x, dz = z - pad.centre.z, r = Mathf.Sqrt(dx * dx + dz * dz);
                    if (r >= pad.radius + 45f) continue;
                    float w = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(pad.radius, pad.radius + 45f, r));
                    h = Mathf.Lerp(h, pad.centre.y - .12f, w);
                }
            }
            return h;
        }

        /// <summary>How deep the swamp's pools sink below the causeway, and the water's level below the road.</summary>
        public const float SwampDip = 1.7f, SwampWaterBelow = 1f;

        /// <summary>1 inside the swamp (eased in and out over 150 m along the road), 0 elsewhere.</summary>
        public static float SwampWeight(Road road, float s)
        {
            float w = 0f;
            for (int i = 0; i < road.lands.Length; i++)
            {
                if (road.lands[i] != Land.Swamp) continue;
                float a = road.landStarts[i], b = i + 1 < road.lands.Length ? road.landStarts[i + 1] : road.length - ApproachLength - 60f;
                w = Mathf.Max(w, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, a + 150f, s)) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(b - 150f, b, s))));
            }
            return w;
        }

        /// <summary>Level ground at a road's end: round its gate (centre at road height) and its lot.</summary>
        public static (Vector3 centre, float radius)[] Pads(Road road) => road.pads ??= new[]
        {
            (road.End, 50f),
            (new Vector3(road.LotCentre.x, road.End.y, road.LotCentre.z), 30f),
        };

        // ---------------------------------------------------------------- the places a player can be sent
        public enum Place : byte { FourCorners, NorthEnd, EastEnd, SouthEnd, WestEnd }
        public const int PlaceCount = 5;

        public static string PlaceName(Place place) => place switch
        {
            Place.FourCorners => "FOUR CORNERS",
            Place.NorthEnd => "NEW YORK GATE (NORTH ROAD)",
            Place.EastEnd => "DETROIT GATE (EAST ROAD)",
            Place.SouthEnd => "CRISTAL LAKE GATE (SOUTH ROAD)",
            Place.WestEnd => "FREAKWOOD GATE (WEST ROAD)",
            _ => "FOUR CORNERS",
        };

        /// <summary>Guest spawns at Four Corners: off the roundabout, on the square's sidewalks, facing in.</summary>
        public static readonly Vector3[] Spawns =
        {
            new Vector3(-30f, 0f, 30f), new Vector3(30f, 0f, 30f), new Vector3(30f, 0f, -30f), new Vector3(-30f, 0f, -30f),
            new Vector3(-30f, 0f, 12f), new Vector3(30f, 0f, -12f), new Vector3(12f, 0f, 30f), new Vector3(-12f, 0f, -30f),
        };

        /// <summary>Car bays at Four Corners: the square's kerbside, nose out to the avenues.</summary>
        public static readonly (Vector3 at, float yaw)[] SquareBays =
        {
            (new Vector3(-20f, 0f, 24f), 0f), (new Vector3(20f, 0f, 24f), 0f), (new Vector3(24f, 0f, -20f), 90f),
            (new Vector3(-24f, 0f, -20f), 270f), (new Vector3(20f, 0f, -24f), 180f), (new Vector3(-24f, 0f, 20f), 270f),
        };

        public static Vector3 PlaceSpot(Place place, out float yaw)
        {
            if (place == Place.FourCorners) { yaw = 135f; return Spawns[0]; }
            var road = Roads[(int)place - 1];
            yaw = road.LotYaw;
            return road.Arrival;
        }

        /// <summary>Where someone lost or fallen is put back: the nearest road's centre line (or Four Corners).</summary>
        public static Vector3 Rescue(Vector3 p, out float yaw)
        {
            var near = Nearest(p.x, p.z, 100000f);
            if (near.road < 0) return PlaceSpot(Place.FourCorners, out yaw);
            var road = Roads[near.road];
            float s = Mathf.Clamp(near.s, 10f, road.length - 10f);
            yaw = road.HeadingAt(s);
            return road.PointAt(s) + road.Right(s) * (road.WidthAt(s) * .5f + 1f);
        }

        /// <summary>A point brought back inside the world, at most this far out from its nearest road (unchanged when inside).</summary>
        public static bool ClampToWorld(Vector3 p, out Vector3 inside)
        {
            inside = p;
            if (InHubZone(p.x, p.z)) return false;
            var near = Nearest(p.x, p.z, 100000f);
            if (near.distance <= CorridorHalfWidth - BoundsSlack) return false;
            float keep = CorridorHalfWidth - BoundsSlack - 4f;
            if (near.road < 0)
            {
                // Off the hub's streets: back in toward the middle.
                var flat = new Vector3(p.x, 0f, p.z);
                inside = flat - flat.normalized * (near.distance - keep); inside.y = p.y;
                return true;
            }
            var road = Roads[near.road];
            var centre = road.PointAt(near.s);
            var away = new Vector3(p.x - centre.x, 0f, p.z - centre.z);
            inside = centre + away.normalized * keep; inside.y = p.y;
            return true;
        }

        // ---------------------------------------------------------------- the maps' exit gates
        /// <summary>
        /// Which perimeter gate in each map leads back out to the open world (map coordinates; the runtime takes the map's
        /// own gate nearest to it). The White Party's south gate (the Blvd runs on outside), Detroit's east gate on the
        /// expansion fence, Cristal Lake's lodge drive, Freakwood's Rodeo Drip.
        /// </summary>
        public static Vector3 MapExit(string scene)
        {
            if (scene == WhitePartyLayout.Scene) return new Vector3(0f, 0f, -WhitePartyLayout.Fence);
            if (scene == MapLandmarks.Scene) return new Vector3(110f, 0f, 0f);
            if (scene == CristalLakeLayout.Scene) return new Vector3(0f, 0f, CristalLakeLayout.Fence);
            if (scene == FreakwoodHillsLayout.Scene) return new Vector3(FreakwoodHillsLayout.Fence, 0f, 0f);
            return Vector3.zero;
        }

        public static bool HasExit(string scene) => RoadTo(scene) != null;

        /// <summary>The exit trigger outside a map's gate: this far out past the fence line, and its half size (across, up, out).</summary>
        public const float ExitTriggerOut = 2.5f;
        public static readonly Vector3 ExitTriggerHalf = new Vector3(6.5f, 3f, 3.5f);
        /// <summary>People arriving in a map stand this far inside its exit gate.</summary>
        public const float ArrivalInside = 11f;

        // ---------------------------------------------------------------- the minimap
        /// <summary>The square the world's map covers (min corner and side), with a margin round every road.</summary>
        public static void MapBounds(out Vector2 min, out float span)
        {
            float x0 = -LoopRadius * 2f, x1 = LoopRadius * 2f, z0 = -LoopRadius, z1 = LoopRadius;
            foreach (var r in Roads)
                foreach (var p in r.points) { x0 = Mathf.Min(x0, p.x); x1 = Mathf.Max(x1, p.x); z0 = Mathf.Min(z0, p.z); z1 = Mathf.Max(z1, p.z); }
            float margin = 400f;
            span = Mathf.Max(x1 - x0, z1 - z0) + margin * 2f;
            min = new Vector2((x0 + x1) * .5f - span * .5f, (z0 + z1) * .5f - span * .5f);
        }

        /// <summary>Labels for the world's map page.</summary>
        public static (string label, Vector3 at)[] Places()
        {
            var list = new List<(string, Vector3)> { ("FOUR CORNERS", Vector3.zero), ("THE LOOP", new Vector3(0f, 0f, -LoopRadius)) };
            foreach (var r in Roads)
            {
                list.Add((r.destinationLabel + " GATE", r.End));
                for (int i = 0; i < r.lands.Length; i++)
                {
                    float mid = i + 1 < r.lands.Length ? (r.landStarts[i] + r.landStarts[i + 1]) * .5f : (r.landStarts[i] + r.length) * .5f;
                    list.Add((Info(r.lands[i]).name, r.PointAt(mid)));
                }
            }
            return list.ToArray();
        }

        /// <summary>The open world's profile for MapLandmarks.For (not in MapLandmarks.Maps, which lists match maps).</summary>
        public static MapLandmarks.Map Landmarks()
        {
            var places = Places();
            var empty = new MapLandmarks.Spot[] { new MapLandmarks.Spot("FOUR CORNERS", Vector3.zero) };
            return new MapLandmarks.Map
            {
                scene = Scene, displayName = DisplayName, hudLabel = "OPEN WORLD", streetLabel = "THE ROAD", streetPayphones = false,
                houseStreet = "FOUR CORNERS", places = places, phones = empty, stashes = empty, arsenal = empty,
                dealTables = new[] { ("FOUR CORNERS", Vector3.zero, 0f) },
                speakers = Array.Empty<(Vector3, float, float)>(),
                ambience = new[] { new Vector3(-30f, 1.1f, 30f), new Vector3(30f, 1.1f, -30f) },
                houseBlock = p => false,
                area = p => Info(LandAt(p.x, p.z)).name,
                houseBack = c => Vector3.forward,
                diddyStartGap = 60f, receiptDiddyGap = 30f,
                areaPhrase = p => Info(LandAt(p.x, p.z)).name,
                houseLabel = p => "A HOUSE",
            };
        }

        // ---------------------------------------------------------------- checks shared by the headless tests and the editor
        /// <summary>Every layout rule from the plan (section 4.6). Empty when the layout is sound.</summary>
        public static List<string> Problems()
        {
            var problems = new List<string>();
            foreach (var r in Roads)
            {
                float route = r.RouteLength;
                if (Mathf.Abs(route - RouteLength) > RouteLength * .05f) problems.Add($"{r.name}: route {route:0} m, wanted {RouteLength:0} ±5%");
                // Curvature: heading change over 50 m. Open stretches keep a radius of at least 220 m.
                for (float s = 0f; s + 50f <= r.length; s += 10f)
                {
                    float turn = Mathf.Abs(Mathf.DeltaAngle(r.HeadingAt(s), r.HeadingAt(s + 50f))) * Mathf.Deg2Rad;
                    if (turn < 1e-4f) continue;
                    float radius = 50f / turn;
                    float limit = s + 50f >= r.length - ApproachLength ? ApproachRadius * .9f : 220f;
                    if (radius < limit) { problems.Add($"{r.name}: radius {radius:0} m at {s:0} m"); break; }
                }
                // A bend at least every 900 m.
                float straightRun = 0f;
                for (float s = 0f; s + 10f <= r.length; s += 10f)
                {
                    float turn = Mathf.Abs(Mathf.DeltaAngle(r.HeadingAt(s), r.HeadingAt(s + 10f)));
                    straightRun = turn < .05f ? straightRun + 10f : 0f;
                    if (straightRun > 900f) { problems.Add($"{r.name}: {straightRun:0} m without a bend at {s:0} m"); break; }
                }
                // Grades at most 6%.
                for (float s = 0f; s + 20f <= r.length; s += 20f)
                {
                    float grade = Mathf.Abs(r.PointAt(s + 20f).y - r.PointAt(s).y) / 20f;
                    if (grade > MaxGrade + .002f) { problems.Add($"{r.name}: grade {grade * 100f:0.0}% at {s:0} m"); break; }
                }
                if (r.bridge.span <= 0f || r.bridge.s <= 0f || r.bridge.s >= r.length) problems.Add($"{r.name}: no bridge");
                var lot = r.LotCentre;
                var near = Nearest(lot.x, lot.z);
                if (near.road != r.index || near.distance > LotOffset + 2f) problems.Add($"{r.name}: lot not beside its road");
            }
            // Corridors never overlap outside the hub zone.
            for (int a = 0; a < Roads.Length; a++)
                for (int b = a + 1; b < Roads.Length; b++)
                {
                    float closest = float.MaxValue; Vector3 where = default;
                    foreach (var p in Roads[a].points)
                    {
                        if (InHubZone(p.x, p.z)) continue;
                        foreach (var q in Roads[b].points)
                        {
                            if (InHubZone(q.x, q.z)) continue;
                            float dx = p.x - q.x, dz = p.z - q.z, d = dx * dx + dz * dz;
                            if (d < closest) { closest = d; where = p; }
                        }
                    }
                    closest = Mathf.Sqrt(closest);
                    if (closest < CorridorHalfWidth * 2f) problems.Add($"{Roads[a].name} and {Roads[b].name} corridors meet ({closest:0} m apart near {where.x:0},{where.z:0})");
                }
            foreach (var spawn in Spawns)
                if (!InSquare(spawn.x, spawn.z) || Mathf.Sqrt(spawn.x * spawn.x + spawn.z * spawn.z) < IslandRadius + 8f) problems.Add($"spawn {spawn} not on the square");
            return problems;
        }
    }
}
