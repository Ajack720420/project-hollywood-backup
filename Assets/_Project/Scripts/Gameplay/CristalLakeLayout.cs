using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// Cristal Lake (scene CristalLake), the slasher-woods receipts map: a record label's adult writing camp round a black lake
    /// at 3 a.m., with a reality show ("Making the Brand") filming in the trees. The lake is in the middle (a yacht anchored out
    /// on it) and a lit dirt loop trail runs round it, so there is always a way round and the water is the slow, risky
    /// shortcut. The lodge and the white party are north, the four log cabin studios east, the boathouse and its dock south,
    /// the fire tower and the deep woods west; the VIP clearing (a white couch and a chandelier hung from a pine) is up in the
    /// north-west woods, the generator shed and the ranger station (the only landline) south-west, the creek and its footbridge
    /// south-east, the old camp gate (and a dead white car in the mud) on the lodge drive. A rusted camp fence with four
    /// locked gates closes it in. Everyone here is a grown-up at a label retreat: no kids, no kids' camp, anywhere.
    /// The woods are the map's rule: off the trail, roads and clearings guests slow to <see cref="WoodsGuestSpeed"/> of their
    /// pace (Diddy doesn't), so a guest can run the lit trail fast or hide in the dark and be catchable.
    /// The editor builder (CristalLakeBuilder) builds from these numbers and the match reads its landmarks from here.
    /// </summary>
    public static class CristalLakeLayout
    {
        public const string Scene = "CristalLake";

        /// <summary>A rectangle of ground, x and z in metres.</summary>
        public readonly struct Patch
        {
            public readonly float minX, minZ, maxX, maxZ;
            public Patch(float minX, float minZ, float maxX, float maxZ) { this.minX = minX; this.minZ = minZ; this.maxX = maxX; this.maxZ = maxZ; }
            public bool Contains(Vector3 p) => p.x >= minX && p.x <= maxX && p.z >= minZ && p.z <= maxZ;
            public bool Contains(Vector3 p, float margin) => p.x >= minX - margin && p.x <= maxX + margin && p.z >= minZ - margin && p.z <= maxZ + margin;
            public Vector3 Centre => new Vector3((minX + maxX) * .5f, 0f, (minZ + maxZ) * .5f);
            public Vector3 Size => new Vector3(maxX - minX, 0f, maxZ - minZ);
        }

        /// <summary>A round clearing in the woods.</summary>
        public readonly struct Clearing
        {
            public readonly string name; public readonly Vector3 centre; public readonly float radius;
            public Clearing(string name, float x, float z, float radius) { this.name = name; centre = new Vector3(x, 0f, z); this.radius = radius; }
            public bool Contains(Vector3 p, float margin = 0f) { float dx = p.x - centre.x, dz = p.z - centre.z; float r = radius + margin; return dx * dx + dz * dz <= r * r; }
        }

        // ---------------------------------------------------------------- ground plan
        /// <summary>Half size of the play area: the camp fence and its four gates stand on this line.</summary>
        public const float Fence = 105f;

        // ---------------------------------------------------------------- the lake
        /// <summary>The shoreline: an ellipse round the origin, LakeA across (x) and LakeB along (z).</summary>
        public const float LakeA = 58f, LakeB = 42f;
        /// <summary>The drawn water; the swim surface (SwimWater's top, which swimmers stand on); the lake bed in the middle.</summary>
        public const float WaterY = -.42f, SwimTop = -.62f, LakeDeep = -4.2f;
        /// <summary>How far out from the shoreline (in ellipse radii) the beach starts to fall to the water.</summary>
        public const float BeachStart = 1.07f;

        /// <summary>Ellipse radius of a point against the shoreline: under 1 is over the water.</summary>
        public static float LakeE(Vector3 p) => Mathf.Sqrt(p.x * p.x / (LakeA * LakeA) + p.z * p.z / (LakeB * LakeB));
        public static bool InLake(Vector3 p) => LakeE(p) < 1f;
        /// <summary>The point on the shoreline in the direction of <paramref name="p"/> from the lake's middle.</summary>
        public static Vector3 Shore(float degrees) { float a = degrees * Mathf.Deg2Rad; return new Vector3(Mathf.Cos(a) * LakeA, 0f, Mathf.Sin(a) * LakeB); }

        // ---------------------------------------------------------------- the loop trail
        /// <summary>The loop trail's centre line: an ellipse round the lake, TrailA across and TrailB along; TrailHalf wide each side.</summary>
        public const float TrailA = 68f, TrailB = 52f, TrailHalf = 1.7f;
        /// <summary>A point on the trail's centre line at an angle (0 = east, 90 = north) round the lake.</summary>
        public static Vector3 Trail(float degrees) { float a = degrees * Mathf.Deg2Rad; return new Vector3(Mathf.Cos(a) * TrailA, 0f, Mathf.Sin(a) * TrailB); }
        /// <summary>Roughly how far a point is from the trail's centre line (first-order distance to the ellipse).</summary>
        public static float TrailDistance(Vector3 p)
        {
            float fx = p.x / (TrailA * TrailA), fz = p.z / (TrailB * TrailB);
            float f = p.x * fx + p.z * fz - 1f;
            float g = 2f * Mathf.Sqrt(fx * fx + fz * fz);
            return g < 1e-5f ? TrailA : Mathf.Abs(f) / g;
        }
        /// <summary>The stretch of trail whose string lights are dead (degrees round the lake): the dark run past the generator side.</summary>
        public const float DeadLightsFrom = 196f, DeadLightsTo = 236f;
        /// <summary>The stretch of trail laid with the red carpet, from the party lawn west (degrees).</summary>
        public const float CarpetFrom = 98f, CarpetTo = 128f;

        // ---------------------------------------------------------------- north: the lodge and the white party
        /// <summary>The lodge (the main building): floor height, wall top, footprint (front onto the lake, south).</summary>
        public const float LodgeFloor = .3f, LodgeWallTop = 4.2f;
        public static readonly Patch Lodge = new Patch(-14f, 69f, 14f, 85f);
        /// <summary>The covered porch along the lodge's lake front.</summary>
        public static readonly Patch LodgePorch = new Patch(-16f, 65.5f, 16f, 69f);
        /// <summary>Inside the lodge: the great room in the middle, the wings either side; the hall runs north to the back door.</summary>
        public const float GreatRoomHalf = 7f, LodgeHallZ = 78f;
        /// <summary>The party lawn between the lodge and the beach, the white party's marquee on it.</summary>
        public static readonly Patch PartyLawn = new Patch(-26f, 44f, 26f, 65.5f);
        public static readonly Patch Marquee = new Patch(-11f, 54f, 11f, 62.6f);
        /// <summary>The forecourt behind the lodge and the drive up to the north gate.</summary>
        public static readonly Patch Forecourt = new Patch(-12f, 85f, 12f, 93f);
        public const float DriveHalf = 3.2f;
        /// <summary>The old camp gate: a timber arch over the drive.</summary>
        public const float CampArchZ = 99f;
        /// <summary>The dead white car, nose first in the mud off the drive, headlights on into the fog.</summary>
        public static readonly Vector3 DeadCar = new Vector3(9.5f, 0f, 97.5f);
        /// <summary>The reality show's production village north-east of the lodge: three trailers and the confession booth.</summary>
        public static readonly Patch Production = new Patch(22f, 66f, 48f, 90f);

        // ---------------------------------------------------------------- east: the writing camp's cabin studios
        /// <summary>The cabins' west (door) wall, east (back) wall, depth along z; their floor and wall top.</summary>
        public const float CabinWest = 82f, CabinEast = 91f, CabinWidth = 7f, CabinFloor = .3f, CabinWallTop = 3.1f;
        /// <summary>The cabin studios (name, centre z), north to south.</summary>
        public static readonly (string name, float z)[] Cabins =
        {
            ("THE HIT FACTORY", 27f), ("PLATINUM CABIN", 9f), ("THE VOCAL BOOTH", -9f), ("THE GHOSTWRITER", -27f),
        };
        public static Patch CabinPatch(int i) => new Patch(CabinWest, Cabins[i].z - CabinWidth * .5f, CabinEast, Cabins[i].z + CabinWidth * .5f);
        /// <summary>The camp green in front of the cabins (a fire pit in the middle).</summary>
        public static readonly Patch CampGreen = new Patch(70f, -34f, 82f, 34f);
        public static readonly Vector3 FirePit = new Vector3(76f, 0f, 0f);

        // ---------------------------------------------------------------- south: the boathouse and the dock
        public const float BoathouseFloor = .3f, BoathouseWallTop = 3.4f;
        public static readonly Patch Boathouse = new Patch(-9f, -50f, 9f, -43.5f);
        /// <summary>The dock's deck height, its walk out from the boathouse and the T at the end.</summary>
        public const float DockY = .3f;
        public static readonly Patch DockWalk = new Patch(-1.6f, -43.5f, 1.6f, -27f);
        public static readonly Patch DockHead = new Patch(-6.5f, -27f, 6.5f, -23.5f);

        // ---------------------------------------------------------------- the yacht, anchored out on the lake
        /// <summary>The yacht's middle, its length (along x) and beam, its main deck; the swim platform off the stern (west end).</summary>
        public static readonly Vector3 Yacht = new Vector3(2f, 0f, 6f);
        public const float YachtLength = 34f, YachtBeam = 8.4f, YachtDeck = 1.5f, YachtPlatform = -.32f;
        public static Vector3 OnYacht(float along, float y, float across) => Yacht + new Vector3(along, y, across);
        public static bool OnTheYacht(Vector3 p) => Mathf.Abs(p.x - Yacht.x) < YachtLength * .5f + 2.5f && Mathf.Abs(p.z - Yacht.z) < YachtBeam * .5f + .6f && p.y > YachtPlatform - .2f;

        // ---------------------------------------------------------------- west and the corners
        public static readonly Vector3 FireTower = new Vector3(-88f, 0f, -6f);
        /// <summary>The fire tower's lookout platform height.</summary>
        public const float TowerDeck = 5.4f;
        /// <summary>The ranger station (the landline), beside the boat launch road.</summary>
        public const float RangerFloor = .3f, RangerWallTop = 3f;
        public static readonly Patch RangerStation = new Patch(-46f, -82f, -36f, -74f);
        public static readonly Vector3 GeneratorShed = new Vector3(-63f, 0f, -61f);
        public static readonly Vector3 VipClearing = new Vector3(-66f, 0f, 64f);

        /// <summary>The creek: from the lake's south-east shore out under the fence, in line segments; its bed and water heights.</summary>
        public static readonly Vector3[] Creek =
        {
            new Vector3(44f, 0f, -26f), new Vector3(56f, 0f, -34f), new Vector3(66f, 0f, -48f), new Vector3(76f, 0f, -60f),
            new Vector3(88f, 0f, -70f), new Vector3(100f, 0f, -84f), new Vector3(112f, 0f, -92f),
        };
        public const float CreekHalf = 2.4f, CreekBed = -.55f, CreekWater = -.3f;

        /// <summary>The clearings in the woods (fast ground, like the trail).</summary>
        public static readonly Clearing[] Clearings =
        {
            new Clearing("THE FIRE TOWER", FireTower.x, FireTower.z, 10f),
            new Clearing("THE VIP CLEARING", VipClearing.x, VipClearing.z, 10f),
            new Clearing("THE GENERATOR SHED", GeneratorShed.x, GeneratorShed.z, 7f),
            new Clearing("THE TENTS", -82f, 26f, 8f),
        };

        /// <summary>Gate centres on the perimeter: the lodge drive (north), the service road (east), the boat launch road (south),
        /// the fire road (west).</summary>
        public static readonly Vector3[] Gates =
        {
            new Vector3(0f, 0f, Fence), new Vector3(Fence, 0f, -48f), new Vector3(-30f, 0f, -Fence), new Vector3(-Fence, 0f, 34f),
        };

        /// <summary>The dirt roads and side paths (fast ground): from each gate in to the trail, and the spurs to the clearings.</summary>
        public static readonly (Vector3 a, Vector3 b, float half)[] Roads =
        {
            (new Vector3(0f, 0f, Fence + 2f), new Vector3(0f, 0f, 85f), DriveHalf),                // the lodge drive
            (new Vector3(Fence + 2f, 0f, -48f), new Vector3(80f, 0f, -35f), 2.2f),                 // the service road to the camp green
            (new Vector3(-30f, 0f, -Fence - 2f), new Vector3(-30f, 0f, -46f), 2.4f),               // the boat launch road
            (new Vector3(-Fence - 2f, 0f, 34f), new Vector3(-54f, 0f, 34f), 2.2f),                 // the fire road
            (new Vector3(-62f, 0f, -20f), FireTower, 1.5f),                                        // the tower path
            (new Vector3(-40f, 0f, 47f), VipClearing, 1.5f),                                       // the carpet into the woods
            (new Vector3(-47f, 0f, -37f), GeneratorShed, 1.4f),                                    // the generator path
            (new Vector3(-30f, 0f, -78f), new Vector3(-36f, 0f, -78f), 1.5f),                      // the ranger station's walk
            (new Vector3(-82f, 0f, 26f), new Vector3(-82f, 0f, 34f), 1.4f),                        // the tents off the fire road
            (new Vector3(14f, 0f, 73f), new Vector3(30f, 0f, 73f), 1.8f),                          // lodge side door to the trailers
            (new Vector3(24f, 0f, 62f), new Vector3(30f, 0f, 68f), 1.8f),                          // the trailers to the party lawn
        };

        static float SegmentDistance(Vector3 p, Vector3 a, Vector3 b)
        {
            float dx = b.x - a.x, dz = b.z - a.z, len2 = dx * dx + dz * dz;
            float t = len2 < 1e-6f ? 0f : Mathf.Clamp01(((p.x - a.x) * dx + (p.z - a.z) * dz) / len2);
            float ex = p.x - (a.x + dx * t), ez = p.z - (a.z + dz * t);
            return Mathf.Sqrt(ex * ex + ez * ez);
        }

        /// <summary>How far a point is from the creek's line.</summary>
        public static float CreekDistance(Vector3 p)
        {
            float best = float.MaxValue;
            for (int i = 0; i + 1 < Creek.Length; i++) best = Mathf.Min(best, SegmentDistance(p, Creek[i], Creek[i + 1]));
            return best;
        }

        public static bool OnRoad(Vector3 p, float margin = 0f)
        {
            foreach (var r in Roads) if (SegmentDistance(p, r.a, r.b) <= r.half + margin) return true;
            return false;
        }

        // ---------------------------------------------------------------- the woods rule
        /// <summary>Guests' pace in the woods, as a share of their pace on open ground (6.0 m/s to 4.8; Diddy keeps 5.25).</summary>
        public const float WoodsGuestSpeed = .8f;

        /// <summary>Open ground: the trail, the roads and paths, the clearings and the yards round the buildings, the shore inside
        /// the trail ring, and everywhere indoors. The woods are the rest.</summary>
        public static bool OnOpenGround(Vector3 p)
        {
            if (TrailDistance(p) <= TrailHalf + .6f) return true;
            // Inside the trail's ring is the open shore down to the water.
            if (p.x * p.x / (TrailA * TrailA) + p.z * p.z / (TrailB * TrailB) < 1f) return true;
            if (OnRoad(p, .5f)) return true;
            foreach (var c in Clearings) if (c.Contains(p)) return true;
            if (PartyLawn.Contains(p, 1f) || Lodge.Contains(p, 4f) || Forecourt.Contains(p, 1f) || Production.Contains(p, 1f) || CampGreen.Contains(p, 1f)) return true;
            if (p.x > CabinWest - 1f && p.x < CabinEast + 3f && p.z > -32f && p.z < 32f) return true;
            if (RangerStation.Contains(p, 4f) || Boathouse.Contains(p, 4f)) return true;
            return false;
        }

        public static bool InWoods(Vector3 p) => !OnOpenGround(p);

        /// <summary>Indoors (and aboard): the dark doesn't slow anyone across a room.</summary>
        public static bool Indoors(Vector3 p) => InLodge(p) || InHouseBlock(p) || Boathouse.Contains(p) || OnTheYacht(p);

        /// <summary>The factor on a guest's pace where they stand: 1 on open ground, the woods pace in the woods, and the woods
        /// pace everywhere outdoors while Diddy has the power cut (GeneratorRules: nobody can see the trail).</summary>
        public static float GuestSpeedAt(Vector3 p) =>
            InWoods(p) ? WoodsGuestSpeed : GeneratorRules.PowerOut && !Indoors(p) ? GeneratorRules.DarkGuestSpeed : 1f;

        // ---------------------------------------------------------------- areas
        public static bool InLodge(Vector3 p) => Lodge.Contains(p) && p.y > LodgeFloor - .6f;
        public static int CabinAt(Vector3 p, float margin = .8f)
        {
            for (int i = 0; i < Cabins.Length; i++) if (CabinPatch(i).Contains(p, margin)) return i;
            return -1;
        }

        /// <summary>The houses with back windows and braced doors: the four cabins and the ranger station.</summary>
        public static bool InHouseBlock(Vector3 p) => CabinAt(p) >= 0 || RangerStation.Contains(p, .8f);

        /// <summary>For a house's centre, the way its back faces: the cabins east (away from the green), the ranger station west
        /// (away from its road), the lodge north (away from the lake).</summary>
        public static Vector3 HouseBack(Vector3 c)
        {
            if (CabinAt(c, 2f) >= 0) return Vector3.right;
            if (RangerStation.Contains(c, 2f)) return Vector3.left;
            return Vector3.forward;
        }

        public static string HouseName(Vector3 c)
        {
            int cabin = CabinAt(c, 2f);
            if (cabin >= 0) return Cabins[cabin].name;
            if (RangerStation.Contains(c, 2f)) return "THE RANGER STATION";
            return "THE LODGE";
        }

        public static string Area(Vector3 p)
        {
            if (InLodge(p)) return MapLandmarks.Mansion;
            if (InHouseBlock(p)) return MapLandmarks.Houses;
            return MapLandmarks.Outside;
        }

        /// <summary>For the map page: where a point is, the way a camp counsellor on the label's payroll would say it.</summary>
        public static string Phrase(Vector3 p)
        {
            if (InLodge(p)) return "in <b>THE LODGE</b>";
            int cabin = CabinAt(p, 0f);
            if (cabin >= 0) return $"in <b>{Cabins[cabin].name}</b>";
            if (RangerStation.Contains(p)) return "in <b>THE RANGER STATION</b>";
            if (Boathouse.Contains(p)) return "in <b>THE BOATHOUSE</b>";
            if (OnTheYacht(p)) return "on <b>THE YACHT</b>";
            if (DockWalk.Contains(p, .5f) || DockHead.Contains(p, .5f)) return "out on <b>THE DOCK</b>";
            if (InLake(p)) return "in <b>THE LAKE</b>";
            if (Marquee.Contains(p)) return "under <b>THE MARQUEE</b>";
            if (PartyLawn.Contains(p)) return "at <b>THE WHITE PARTY</b>";
            if (Production.Contains(p)) return "at <b>THE PRODUCTION TRAILERS</b>";
            if (CampGreen.Contains(p)) return "on <b>THE CAMP GREEN</b>";
            foreach (var c in Clearings) if (c.Contains(p)) return $"at <b>{c.name}</b>";
            if (Forecourt.Contains(p) || (Mathf.Abs(p.x) < DriveHalf + 1f && p.z > 85f)) return "on <b>THE LODGE DRIVE</b>";
            if (CreekDistance(p) < CreekHalf + 1.5f) return "down by <b>THE CREEK</b>";
            if (TrailDistance(p) <= TrailHalf + 1f) return "on <b>THE TRAIL</b>";
            if (OnOpenGround(p)) return "on <b>THE SHORE</b>";
            return "lost in <b>THE WOODS</b>";
        }

        public static MapLandmarks.Map Landmarks() => new MapLandmarks.Map
        {
            scene = Scene, displayName = "Cristal Lake", hudLabel = "CRISTAL LAKE", streetLabel = "THE TRAIL", streetPayphones = false,
            houseStreet = "THE CAMP GREEN", areaPhrase = Phrase, houseLabel = HouseName, guestSpeedAt = GuestSpeedAt,
            // The biggest map yet (210 m square, a lake in the middle): Diddy starts well clear of everyone, receipts turn up
            // a fair walk from him. Starting numbers, to be benched like the others.
            diddyStartGap = 85f, receiptDiddyGap = 38f,
            // Spread for a 210 m map (EvidencePacingRules): the first playtest (2026-11-22) had two Starlinks near each other and
            // evidence turning up back to back round the lodge, so a guest photographed a pile of it without leaving the area.
            // Waiting evidence 40 m apart, a new piece 35 m from every guest, 32 m from either Starlink; Starlinks 80 m apart
            // to start, a moved one 65 m from the other and 50 m from whoever just uploaded.
            spacing = new EvidencePacingRules.Spacing { pieceGap = 40f, guestGap = 35f, starlinkGap = 32f, starlinksApart = 80f, movedApart = 65f, fromCaller = 50f },
            // Ways round when Diddy holds the straight route: through the lodge's hall, across the camp green, out along the dock
            // (the water beside it), past the fire tower, through the VIP clearing.
            detours = new[]
            {
                new Vector3(0f, LodgeFloor, LodgeHallZ + 2.5f), new Vector3(76f, 0f, 16f), new Vector3(-84f, 0f, -14f), new Vector3(-62f, 0f, 58f),
                new Vector3(-30f, 0f, -64f),
            },
            places = new[]
            {
                ("THE LODGE", new Vector3(0f, 0f, 77f)), ("WHITE PARTY", new Vector3(0f, 0f, 59f)), ("THE YACHT", Yacht),
                ("CABIN STUDIOS", new Vector3(86f, 0f, 0f)), ("BOATHOUSE", new Vector3(0f, 0f, -47f)), ("FIRE TOWER", FireTower),
                ("VIP CLEARING", VipClearing), ("GENERATOR", GeneratorShed), ("RANGER STATION", RangerStation.Centre),
                ("THE CREEK", new Vector3(70f, 0f, -53f)), ("OLD CAMP GATE", new Vector3(0f, 0f, CampArchZ)), ("PRODUCTION", Production.Centre),
                ("THE TENTS", new Vector3(-82f, 0f, 26f)),
            },
            phones = new[]
            {
                new MapLandmarks.Spot("THE LODGE", new Vector3(3.5f, LodgeFloor, 73f)),
                new MapLandmarks.Spot("THE LODGE KITCHEN", new Vector3(10.5f, LodgeFloor, 72.5f)),
                new MapLandmarks.Spot("THE WHITE PARTY", new Vector3(-15.5f, 0f, 61f)),
                new MapLandmarks.Spot("THE PRODUCTION TRAILERS", new Vector3(35f, 0f, 78f)),
                new MapLandmarks.Spot("THE OLD CAMP GATE", new Vector3(-6.5f, 0f, 96.5f)),
                new MapLandmarks.Spot("THE CAMP GREEN", new Vector3(76f, 0f, 18f)),
                new MapLandmarks.Spot("THE CREEK BRIDGE", new Vector3(60f, 0f, -29.5f)),
                new MapLandmarks.Spot("THE BOATHOUSE", new Vector3(-5f, BoathouseFloor, -46.5f)),
                new MapLandmarks.Spot("THE DOCK", new Vector3(4f, DockY, -25.2f)),
                new MapLandmarks.Spot("THE RANGER STATION", new Vector3(-43.5f, RangerFloor, -79.5f)),
                new MapLandmarks.Spot("THE GENERATOR SHED", new Vector3(-58f, 0f, -57f)),
                new MapLandmarks.Spot("THE FIRE TOWER", new Vector3(-82f, 0f, -2f)),
                new MapLandmarks.Spot("THE VIP CLEARING", new Vector3(-60f, 0f, 67f)),
                new MapLandmarks.Spot("THE TENTS", new Vector3(-78f, 0f, 22f)),
            },
            stashes = new[]
            {
                new MapLandmarks.Spot("the great room", new Vector3(-3f, LodgeFloor, 72f)),
                new MapLandmarks.Spot("the lodge bar", new Vector3(-4.5f, LodgeFloor, 76.3f)),
                new MapLandmarks.Spot("the control room", new Vector3(-10.5f, LodgeFloor, 72f)),
                new MapLandmarks.Spot("the label office", new Vector3(-6f, LodgeFloor, 83.3f)),
                new MapLandmarks.Spot("the lodge kitchen", new Vector3(9f, LodgeFloor, 76f)),
                new MapLandmarks.Spot("the bunk room", new Vector3(8.5f, LodgeFloor, 81.5f)),
                new MapLandmarks.Spot("the porch", new Vector3(-12f, LodgeFloor, 67.2f)),
                new MapLandmarks.Spot("the marquee", new Vector3(7f, 0f, 57f)),
                new MapLandmarks.Spot("the champagne tower", new Vector3(-21f, 0f, 56.4f)),
                new MapLandmarks.Spot("the lodge drive", new Vector3(5f, 0f, 90.5f)),
                new MapLandmarks.Spot("the dead car", new Vector3(5.5f, 0f, 101f)),
                new MapLandmarks.Spot("the trailers", new Vector3(43f, 0f, 76f)),
                new MapLandmarks.Spot("the hit factory", new Vector3(88.5f, CabinFloor, 29f)),
                new MapLandmarks.Spot("platinum cabin", new Vector3(88.5f, CabinFloor, 11f)),
                new MapLandmarks.Spot("the vocal booth", new Vector3(88.5f, CabinFloor, -7f)),
                new MapLandmarks.Spot("the ghostwriter", new Vector3(88.5f, CabinFloor, -25f)),
                new MapLandmarks.Spot("the fire pit", new Vector3(74f, 0f, -4f)),
                new MapLandmarks.Spot("the creek", new Vector3(73f, 0f, -52f)),
                new MapLandmarks.Spot("the boathouse", new Vector3(5.5f, BoathouseFloor, -45.5f)),
                new MapLandmarks.Spot("end of the dock", new Vector3(-5f, DockY, -25.2f)),
                new MapLandmarks.Spot("the yacht salon", OnYacht(1.5f, YachtDeck, 0f)),
                new MapLandmarks.Spot("the yacht's bow", OnYacht(12.5f, YachtDeck, 0f)),
                new MapLandmarks.Spot("the ranger station", new Vector3(-40f, RangerFloor, -76.5f)),
                new MapLandmarks.Spot("the generator", new Vector3(-66f, 0f, -57f)),
                new MapLandmarks.Spot("the fire tower", new Vector3(-88f, TowerDeck, -6f)),
                new MapLandmarks.Spot("the tower's foot", new Vector3(-92f, 0f, -12f)),
                new MapLandmarks.Spot("the vip couch", new Vector3(-70f, 0f, 61f)),
                new MapLandmarks.Spot("the tents", new Vector3(-82f, 0f, 23f)),
                new MapLandmarks.Spot("the north woods", new Vector3(-30f, 0f, 88f)),
                new MapLandmarks.Spot("the east woods", new Vector3(62f, 0f, 62f)),
                new MapLandmarks.Spot("the south woods", new Vector3(32f, 0f, -84f)),
                new MapLandmarks.Spot("the west shore", new Vector3(-62f, 0f, -6f)),
            },
            arsenal = new[]
            {
                new MapLandmarks.Spot("THE YACHT", OnYacht(-3f, YachtDeck, .9f)),
                new MapLandmarks.Spot("THE FIRE TOWER", new Vector3(-87f, TowerDeck, -5f)),
                new MapLandmarks.Spot("THE CONTROL ROOM", new Vector3(-12.2f, LodgeFloor, 74.3f)),
                new MapLandmarks.Spot("THE PRODUCTION TRAILERS", new Vector3(44.5f, 0f, 84.5f)),
                new MapLandmarks.Spot("THE GENERATOR SHED", new Vector3(-67f, 0f, -63f)),
            },
            // Five tables, none within 40 m of another: the lodge's label office, a cabin, the VIP clearing's picnic table (the
            // contract, the gold pen and the lantern), the boathouse and the ranger station.
            dealTables = new[]
            {
                ("THE LABEL OFFICE", new Vector3(-10.5f, LodgeFloor, 81.5f), 90f),
                ("PLATINUM CABIN", new Vector3(86.5f, CabinFloor, 7f), 270f),
                ("THE VIP CLEARING", new Vector3(-62.5f, 0f, 60.5f), 0f),
                ("THE BOATHOUSE", new Vector3(5.5f, BoathouseFloor, -48f), 0f),
                ("THE RANGER STATION", new Vector3(-40f, RangerFloor, -80f), 90f),
            },
            speakers = new[]
            {
                (new Vector3(0f, 2.2f, 61.5f), 60f, 1f),               // the marquee's DJ: it carries across the water
                (new Vector3(0f, LodgeFloor + 2.5f, 73f), 30f, .7f), // the lodge's great room
                (Yacht + Vector3.up * 3f, 55f, .55f),                // the yacht, out on the lake
            },
            ambience = new[] { new Vector3(-80, 1.1f, 80), new Vector3(80, 1.1f, 70), new Vector3(-80, 1.1f, -70), new Vector3(70, 1.1f, -80) },
            houseBlock = InHouseBlock, area = Area, houseBack = HouseBack, eerieWoods = InWoods,
        };
    }
}
