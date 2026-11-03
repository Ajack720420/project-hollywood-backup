using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// Freakwood Hills (scene FreakwoodHills), the Los Angeles receipts map: Diddy's party at his Beverly Hills chateau on a
    /// sunny afternoon, with the FREAKWOOD sign on the hills behind. The chateau stands north of the middle on a raised
    /// terrace (its axis is x = ChateauX): a grand stair comes down its garden front to the pool, its entrance front looks
    /// onto the motor court and the estate gates. East of the estate the Walk of Fame (a pedestrian promenade of pink stars)
    /// runs the length of the map in front of the shop arcade, cut in two by Rodeo Drip, the short street out to the east
    /// gate. West is Bel Air Ln: two villas on a cul-de-sac, the tennis court and the guest house. South of the pool garden
    /// are the hedge maze and the party tent, with Palm Dr coming in from the south gate. A clipped privacy hedge with a
    /// locked iron gate on each side closes it in. The editor builder (FreakwoodHillsBuilder) builds from these numbers and the
    /// match reads its landmarks from here.
    /// </summary>
    public static class FreakwoodHillsLayout
    {
        public const string Scene = "FreakwoodHills";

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

        // ---------------------------------------------------------------- ground plan
        /// <summary>Half size of the play area: the perimeter hedge and its four gates stand on this line.</summary>
        public const float Fence = 80f;
        /// <summary>The estate's axis: the chateau, the grand stair, the pool, the motor court and both estate gates.</summary>
        public const float ChateauX = -12f;

        // ---------------------------------------------------------------- the chateau
        /// <summary>The wings' garden (south) and entrance (north) facades; the central pavilion stands 2.5 m proud of both,
        /// the end pavilions 1 m.</summary>
        public const float GardenFront = 30f, EntranceFront = 50f;
        /// <summary>Half widths (from the axis) of the central pavilion, the wings' far ends and the end pavilions' outer faces.</summary>
        public const float PavilionHalf = 7.5f, WingEnd = 18f, HouseHalf = 25f;
        public const float PavilionProud = 2.5f, EndProud = 1f;
        /// <summary>Floor heights: the terrace and the ground floor sit on a 1.2 m podium; the upper floor; the eaves.</summary>
        public const float Podium = 1.2f, UpperFloor = 6.2f, Eaves = 10.6f;
        /// <summary>Inside the wings: the garden rooms run to CorridorSouth, the corridor to CorridorNorth (chateau-local z).</summary>
        public const float CorridorSouth = 11f, CorridorNorth = 13.5f;

        /// <summary>A point in the chateau's own frame (x across from the axis, z north from the garden front) in the world.</summary>
        public static Vector3 Chateau(float x, float y, float z) => new Vector3(ChateauX + x, y, GardenFront + z);
        /// <summary>The house itself, portico included.</summary>
        public static readonly Patch House = new Patch(ChateauX - HouseHalf, GardenFront - PavilionProud, ChateauX + HouseHalf, EntranceFront + PavilionProud + 5f);
        /// <summary>The podium the house stands on (the garden terrace in front, a walk round the sides and the entrance front).</summary>
        public static readonly Patch Terrace = new Patch(ChateauX - HouseHalf - 4f, 18f, ChateauX + HouseHalf + 4f, EntranceFront + PavilionProud);
        /// <summary>The grand stair down the middle of the garden terrace (its foot at the south end).</summary>
        public const float GrandStairHalf = 7f, GrandStairFoot = 13.2f;

        // ---------------------------------------------------------------- the pool garden and the south
        public static readonly Patch PoolGarden = new Patch(-45f, -12f, 22f, 18f);
        public static readonly Patch Pool = new Patch(ChateauX - 12f, -2f, ChateauX + 12f, 10f);
        /// <summary>The swimmable water's surface (SwimWater) and the pool floor's deep end.</summary>
        public const float WaterTop = -.25f, PoolDeep = -2.2f;
        /// <summary>The pool house (changing rooms and a bar), west of the pool; its back faces the west hedge.</summary>
        public static readonly Patch PoolHouse = new Patch(-43f, -9f, -31f, 1f);
        /// <summary>The open pool bar pavilion east of the pool.</summary>
        public static readonly Patch PoolBar = new Patch(8f, -9f, 18f, -1f);
        public static readonly Patch Maze = new Patch(-44f, -50f, -18f, -20f);
        public static readonly Patch Tent = new Patch(-4f, -46f, 20f, -22f);
        /// <summary>Palm Dr: in from the south gate to the valet drop-off.</summary>
        public static readonly Patch PalmDrive = new Patch(ChateauX - 5f, -Fence, ChateauX + 5f, -52f);
        public static readonly Patch ValetLot = new Patch(-44f, -78f, -19f, -55f);
        public static readonly Patch Catering = new Patch(-4f, -78f, 20f, -52f);

        // ---------------------------------------------------------------- north: the entrance side
        public static readonly Patch MotorCourt = new Patch(-30f, EntranceFront + PavilionProud, 2f, Fence);
        public static readonly Vector3 Fountain = new Vector3(ChateauX, 0f, 69f);
        public const float FountainRadius = 4.5f;
        public static readonly Patch Garage = new Patch(3f, 58f, 20f, 72f);
        public static readonly Patch GuestHouse = new Patch(-43f, 60f, -31f, 72f);
        public static readonly Patch Gatehouse = new Patch(-3.5f, 74f, 1.5f, 78.5f);

        // ---------------------------------------------------------------- west: Bel Air Ln
        /// <summary>Bel Air Ln's carriageway half width (about z = 0) and its sidewalks.</summary>
        public const float LaneHalf = 4.5f, LaneWalk = 2.5f;
        public static readonly Vector3 CulDeSac = new Vector3(-56f, 0f, 0f);
        public const float CulDeSacRadius = 8.5f;
        /// <summary>The villas: the Spanish one north of the lane, the modern one south of it (house footprints).</summary>
        public static readonly Patch NorthVilla = new Patch(-74f, 16f, -54f, 30f);
        public static readonly Patch SouthVilla = new Patch(-74f, -30f, -54f, -16f);
        public static readonly Patch NorthVillaLot = new Patch(-80f, LaneHalf + LaneWalk, -48f, 42f);
        public static readonly Patch SouthVillaLot = new Patch(-80f, -60f, -48f, -(LaneHalf + LaneWalk));
        public static readonly Patch Tennis = new Patch(-76f, 46f, -54f, 78f);
        /// <summary>The estate's west boundary hedge (gaps at the cul-de-sac and the tennis court).</summary>
        public const float EstateWest = -46f;

        // ---------------------------------------------------------------- east: the Walk of Fame and the shops
        /// <summary>The promenade (pink stars on black terrazzo) between the estate's east hedge and the shop fronts.</summary>
        public const float WalkWest = 22f, WalkEast = 34f;
        /// <summary>Shop fronts, the back of the shops, the service alley's far side; the back lot runs on to the fence.</summary>
        public const float ShopFront = WalkEast, ShopBack = 56f, AlleyEast = 62f;
        /// <summary>Rodeo Drip, the cross street out to the east gate (z), with its sidewalks.</summary>
        public const float CrossHalf = 6f, CrossRoadHalf = 4f;
        /// <summary>The shop row: name, its z span along the promenade, and whether you can go in.</summary>
        public static readonly (string name, float z0, float z1, bool open)[] Shops =
        {
            ("THE POISON IVY", 6f, 22f, true),
            ("BALENCIAGOAT", 22f, 40f, false),
            ("ICE BY DIDDY", 40f, 58f, true),
            ("GUCCI GANG", 58f, 76f, false),
            ("LOUIS VUITTONE DEAF", -22f, -6f, true),
            ("PRADA-NOIA", -40f, -22f, false),
            ("STAR MAPS & MORE", -58f, -40f, true),
            ("CHANEL NO. 5-0", -76f, -58f, false),
        };
        /// <summary>Inside a shop that is open: the sales floor runs to SalesBack, the back of house to ShopBack.</summary>
        public const float SalesBack = 48f;
        public static Patch ShopPatch(int i) => new Patch(ShopFront, Shops[i].z0, ShopBack, Shops[i].z1);

        /// <summary>Gate centres on the perimeter: Bel Air Ln (west), Rodeo Drip (east), Palm Dr (south), the estate gates (north).</summary>
        public static readonly Vector3[] Gates =
        {
            new Vector3(-Fence, 0f, 0f), new Vector3(Fence, 0f, 0f), new Vector3(ChateauX, 0f, -Fence), new Vector3(ChateauX, 0f, Fence),
        };

        // ---------------------------------------------------------------- areas
        public static bool InChateau(Vector3 p) => House.Contains(p) && p.y > Podium - .6f;
        public static bool InShop(Vector3 p)
        {
            if (p.x < ShopFront || p.x > ShopBack) return false;
            foreach (var s in Shops) if (s.open && p.z > s.z0 && p.z < s.z1) return true;
            return false;
        }

        /// <summary>The houses with back windows and braced doors: the two villas, the guest house and the pool house.</summary>
        public static bool InHouseBlock(Vector3 p) =>
            NorthVilla.Contains(p, .8f) || SouthVilla.Contains(p, .8f) || GuestHouse.Contains(p, .8f) || PoolHouse.Contains(p, .8f);

        /// <summary>For a house's centre, the way its back faces: the villas away from the lane, the guest house away from the
        /// motor court, the pool house away from the pool.</summary>
        public static Vector3 HouseBack(Vector3 c)
        {
            if (GuestHouse.Contains(c, 2f) || PoolHouse.Contains(c, 2f)) return Vector3.left;
            return c.z >= 0f ? Vector3.forward : Vector3.back;
        }

        public static string HouseName(Vector3 c) =>
            NorthVilla.Contains(c, 2f) ? "CASA FREAKWOOD" : SouthVilla.Contains(c, 2f) ? "THE GLASS HOUSE" : GuestHouse.Contains(c, 2f) ? "THE GUEST HOUSE" :
            PoolHouse.Contains(c, 2f) ? "THE POOL HOUSE" : "THE CHATEAU";

        public static string Area(Vector3 p)
        {
            if (InChateau(p)) return MapLandmarks.Mansion;
            if (InHouseBlock(p)) return MapLandmarks.Houses;
            if (InShop(p)) return MapLandmarks.Shops;
            return MapLandmarks.Outside;
        }

        /// <summary>For the map page: where a point is, the way a Beverly Hills realtor would say it.</summary>
        public static string Phrase(Vector3 p)
        {
            if (InChateau(p)) return p.y > UpperFloor - .5f ? "upstairs in <b>THE CHATEAU</b>" : "in <b>THE CHATEAU</b>";
            for (int i = 0; i < Shops.Length; i++)
                if (Shops[i].open && ShopPatch(i).Contains(p)) return $"in <b>{Shops[i].name}</b>";
            if (InHouseBlock(p)) return $"in <b>{HouseName(p)}</b>";
            if (Pool.Contains(p, 1f)) return "in <b>THE POOL</b>";
            if (PoolGarden.Contains(p)) return "by <b>THE POOL</b>";
            if (Terrace.Contains(p)) return "on <b>THE TERRACE</b>";
            if (Maze.Contains(p)) return "lost in <b>THE HEDGE MAZE</b>";
            if (Tent.Contains(p)) return "in <b>THE PARTY TENT</b>";
            if (MotorCourt.Contains(p)) return "in <b>THE MOTOR COURT</b>";
            if (Garage.Contains(p)) return "in <b>THE GARAGE</b>";
            if (Tennis.Contains(p)) return "on <b>THE TENNIS COURT</b>";
            if (p.x > WalkWest && p.x < WalkEast) return "on <b>THE WALK OF FAME</b>";
            if (p.x > WalkEast && Mathf.Abs(p.z) < CrossHalf) return "on <b>RODEO DRIP</b>";
            if (p.x > ShopBack) return "behind <b>THE SHOPS</b>";
            if (p.x < EstateWest && Mathf.Abs(p.z) < LaneHalf + LaneWalk + 1f) return "on <b>BEL AIR LN</b>";
            if (PalmDrive.Contains(p)) return "on <b>PALM DR</b>";
            return p.x < EstateWest ? "up in <b>BEL AIR</b>" : "on <b>THE ESTATE</b>";
        }

        public static MapLandmarks.Map Landmarks() => new MapLandmarks.Map
        {
            scene = Scene, displayName = "Freakwood Hills", hudLabel = "FREAKWOOD HILLS", streetLabel = "THE WALK OF FAME", streetPayphones = false,
            houseStreet = "BEL AIR LN", areaPhrase = Phrase, houseLabel = HouseName, daylight = true,
            // A 160 m square in broad daylight with long open lawns: Diddy starts well away from everyone and receipts don't
            // turn up on his doorstep. 70 / 32 gave the AI Diddy 6 of 6 bot matches, all inside 5 minutes (Detroit's kills
            // came a fifth later on the same code), so the gaps went out to 80 / 38 (2026-11-03 bench).
            diddyStartGap = 80f, receiptDiddyGap = 38f,
            // Ways round when Diddy holds the straight route (bot guests weigh "via here", SurvivorTactics): through the
            // chateau's hall, along the service alley behind the shops, through the maze and under the party tent.
            detours = new[]
            {
                Chateau(1.5f, Podium, 4f), new Vector3(59f, 0f, 40f), new Vector3(59f, 0f, -40f),
                new Vector3((Maze.minX + Maze.maxX) * .5f, 0f, (Maze.minZ + Maze.maxZ) * .5f), new Vector3((Tent.minX + Tent.maxX) * .5f, 0f, (Tent.minZ + Tent.maxZ) * .5f),
            },
            places = new[]
            {
                ("THE CHATEAU", Chateau(0f, 0f, 10f)), ("THE POOL", new Vector3(ChateauX, 0f, 4f)), ("MOTOR COURT", new Vector3(ChateauX, 0f, 68f)),
                ("WALK OF FAME", new Vector3(28f, 0f, 30f)), ("RODEO DRIP", new Vector3(66f, 0f, 0f)), ("BEL AIR LN", new Vector3(-66f, 0f, 0f)),
                ("TENNIS COURT", Tennis.Centre), ("HEDGE MAZE", Maze.Centre), ("PARTY TENT", Tent.Centre), ("PALM DR", new Vector3(ChateauX, 0f, -66f)),
                ("THE POISON IVY", new Vector3(45f, 0f, 14f)), ("STAR MAPS", new Vector3(45f, 0f, -49f)),
            },
            phones = new[]
            {
                new MapLandmarks.Spot("THE GATEHOUSE", new Vector3(-1f, 0f, 72.5f)),
                new MapLandmarks.Spot("THE GRAND HALL", Chateau(-3.2f, Podium, 15.5f)),
                new MapLandmarks.Spot("THE MASTER SUITE", Chateau(15.8f, UpperFloor, 2.6f)),
                new MapLandmarks.Spot("THE POOL BAR", new Vector3(13f, 0f, -10.6f)),
                new MapLandmarks.Spot("THE POOL HOUSE", new Vector3(-37f, 0f, 2.6f)),
                new MapLandmarks.Spot("THE HEDGE MAZE", new Vector3(-31f, 0f, -33f)),
                new MapLandmarks.Spot("THE PARTY TENT", new Vector3(1.5f, 0f, -24.5f)),
                new MapLandmarks.Spot("THE POISON IVY", new Vector3(43.5f, 0f, 9f)),
                new MapLandmarks.Spot("ICE BY DIDDY", new Vector3(44f, 0f, 49f)),
                new MapLandmarks.Spot("STAR MAPS & MORE", new Vector3(44f, 0f, -49f)),
                new MapLandmarks.Spot("THE VALET STAND", new Vector3(68f, 0f, 5f)),
                new MapLandmarks.Spot("BEL AIR CUL-DE-SAC", new Vector3(-50f, 0f, 6.5f)),
                new MapLandmarks.Spot("THE TENNIS COURT", new Vector3(-52f, 0f, 50f)),
            },
            stashes = new[]
            {
                new MapLandmarks.Spot("grand hall", Chateau(3f, Podium, 4f)),
                new MapLandmarks.Spot("the salon", Chateau(13f, Podium, 5f)),
                new MapLandmarks.Spot("dining room", Chateau(16.5f, Podium, 18.6f)),
                new MapLandmarks.Spot("the kitchen", Chateau(21.5f, Podium, 6f)),
                new MapLandmarks.Spot("the ballroom", Chateau(-13f, Podium, 5f)),
                new MapLandmarks.Spot("the library", Chateau(-13f, Podium, 17f)),
                new MapLandmarks.Spot("the bar", Chateau(-21.5f, Podium, 5f)),
                new MapLandmarks.Spot("the gallery", Chateau(0f, UpperFloor, 17f)),
                new MapLandmarks.Spot("the studio", Chateau(13f, UpperFloor, 17f)),
                new MapLandmarks.Spot("the spa", Chateau(21.5f, UpperFloor, 5f)),
                new MapLandmarks.Spot("guest suite", Chateau(-13f, UpperFloor, 5f)),
                new MapLandmarks.Spot("the cinema", Chateau(-21.5f, UpperFloor, 5f)),
                new MapLandmarks.Spot("pool deck", new Vector3(ChateauX - 14f, 0f, 12.5f)),
                new MapLandmarks.Spot("pool loungers", new Vector3(ChateauX + 4f, 0f, -5.5f)),
                new MapLandmarks.Spot("the garages", new Vector3(11.5f, 0f, 65f)),
                new MapLandmarks.Spot("motor court", new Vector3(-24f, 0f, 64f)),
                new MapLandmarks.Spot("guest house", new Vector3(-34.5f, 0f, 63f)),
                new MapLandmarks.Spot("the tennis court", new Vector3(-65f, 0f, 62f)),
                new MapLandmarks.Spot("casa freakwood", new Vector3(-64f, .45f, 23f)),
                new MapLandmarks.Spot("the glass house", new Vector3(-64f, .45f, -23f)),
                new MapLandmarks.Spot("villa pool", new Vector3(-63f, 0f, -42f)),
                new MapLandmarks.Spot("the maze", new Vector3(-24f, 0f, -45f)),
                new MapLandmarks.Spot("party tent", new Vector3(12f, 0f, -40f)),
                new MapLandmarks.Spot("valet lot", new Vector3(-30f, 0f, -66f)),
                new MapLandmarks.Spot("catering trucks", new Vector3(8f, 0f, -64f)),
                new MapLandmarks.Spot("the poison ivy", new Vector3(42f, 0f, 16f)),
                new MapLandmarks.Spot("ice by diddy", new Vector3(52f, 0f, 46f)),
                new MapLandmarks.Spot("louis vuittone deaf", new Vector3(42f, 0f, -14f)),
                new MapLandmarks.Spot("star maps", new Vector3(52f, 0f, -52f)),
                new MapLandmarks.Spot("the back lot", new Vector3(70f, 0f, 36f)),
                new MapLandmarks.Spot("loading dock", new Vector3(70f, 0f, -40f)),
            },
            arsenal = new[]
            {
                new MapLandmarks.Spot("THE STUDIO", Chateau(16f, UpperFloor, 18f)),
                new MapLandmarks.Spot("THE GARAGE", new Vector3(16f, 0f, 69f)),
                new MapLandmarks.Spot("THE MAZE GAZEBO", new Vector3(-31f, 0f, -37f)),
                new MapLandmarks.Spot("ICE BY DIDDY'S VAULT", new Vector3(53f, 0f, 54f)),
                new MapLandmarks.Spot("THE GLASS HOUSE", new Vector3(-60f, .45f, -24.5f)),
            },
            // A table in each corner and one in the chateau's library, none within 40 m of another: with only the corner four,
            // guests downed round the pool or the house would be out of carrying reach and finished on the spot (as on the White
            // Party's streets); closer together, every guest down gets tabled (the After-Party's first build).
            dealTables = new[]
            {
                ("THE CHATEAU LIBRARY", Chateau(-12.5f, Podium, 17.5f), 90f),
                ("THE TENNIS COURT", new Vector3(-73f, 0f, 58f), 90f),
                ("ICE BY DIDDY", new Vector3(52f, 0f, 43.5f), 270f),
                ("STAR MAPS & MORE", new Vector3(52f, 0f, -44.5f), 270f),
                ("THE VALET LOT", new Vector3(-36f, 0f, -72f), 90f),
            },
            speakers = new[]
            {
                (new Vector3(8f, 2.2f, -40f), 52f, 1f),                 // the party tent's DJ
                (Chateau(-13f, Podium + 2.5f, 5f), 34f, .75f),          // the ballroom
                (new Vector3(ChateauX, 1.4f, 4f), 36f, .7f),            // round the pool
            },
            ambience = new[] { new Vector3(-66, 1.1f, 66), new Vector3(66, 1.1f, 66), new Vector3(-66, 1.1f, -66), new Vector3(66, 1.1f, -66) },
            houseBlock = InHouseBlock, area = Area, houseBack = HouseBack,
        };
    }
}
