using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// The White Party (scene WhiteParty), the third receipts map: Diddy's winter party at his uptown New York townhouse,
    /// in a snowstorm. W 360th St runs east-west through the middle (z = 0) and Bad Boy Blvd north-south (x = 0); the four
    /// blocks around the crossing are the brownstone row and the corner bodega (north-west), Diddy's townhouse with its
    /// winter garden and the mews (north-east), Not-Ray's Pizza, the laundromat, two more brownstones and the construction
    /// site (south-west) and St. Nick Park with its ice rink (south-east). Under 360th St the D train runs between two
    /// stations, BABY OIL AV (west) and PARTY PL (east), joined by a tunnel under the Blvd; a stair goes down at each corner
    /// of the crossing. Locked police gates close both ends of both streets.
    /// The editor builder (WhitePartyBuilder) builds from these numbers and the match reads its landmarks from here.
    /// </summary>
    public static class WhitePartyLayout
    {
        public const string Scene = "WhiteParty";

        /// <summary>A rectangle of ground, x and z in metres.</summary>
        public readonly struct Patch
        {
            public readonly float minX, minZ, maxX, maxZ;
            public Patch(float minX, float minZ, float maxX, float maxZ) { this.minX = minX; this.minZ = minZ; this.maxX = maxX; this.maxZ = maxZ; }
            public bool Contains(Vector3 p) => p.x >= minX && p.x <= maxX && p.z >= minZ && p.z <= maxZ;
            public Vector3 Centre => new Vector3((minX + maxX) * .5f, 0f, (minZ + maxZ) * .5f);
            public Vector3 Size => new Vector3(maxX - minX, 0f, maxZ - minZ);
        }

        // ---------------------------------------------------------------- ground plan
        /// <summary>Half size of the play area: the police gates stand on this line.</summary>
        public const float Fence = 72f;
        public const float StreetHalf = 5f, Walk = 4.5f;   // W 360th St's carriageway and both streets' sidewalks
        public const float BlvdHalf = 7f;                   // Bad Boy Blvd's carriageway
        public const float StreetFront = StreetHalf + Walk; // the building line along 360th St (|z|)
        public const float BlvdFront = BlvdHalf + Walk;     // the building line along the Blvd (|x|)
        public const float SidewalkTop = .11f;

        // ---------------------------------------------------------------- the subway (under 360th St)
        /// <summary>Underside of the street deck (station and tunnel ceilings), platform tops and the track bed.</summary>
        public const float DeckY = -.8f, PlatformY = -6f, TrackY = -7.1f;
        /// <summary>The tracks' centre lines (|z|), the trench's half width, the stations' and the tunnel's walls.</summary>
        public const float TrackZ = 2.6f, Trench = 4.2f, StationWall = 8.6f, Catwalk = 5.6f;
        /// <summary>Station middles (|x|) and their half length: BABY OIL AV is x -67..-23, PARTY PL 23..67.</summary>
        public const float StationX = 45f, StationHalf = 22f;
        public static float StationInner => StationX - StationHalf;   // 23: where the tunnel starts
        public static float StationOuter => StationX + StationHalf;   // 67: the end walls (the dark beyond)
        /// <summary>The corner stairs: they leave the sidewalk at |x| = StairTop and come down along it to the station's inner
        /// end; the stairwell is z StairZ0..StairZ1 on either sidewalk.</summary>
        public const float StairTop = 12.5f, StairZ0 = 6.5f, StairZ1 = 8.4f;
        /// <summary>The fare line across each platform (|x|): turnstiles guests hop, an emergency gate Diddy has to open.</summary>
        public const float FareX = 29f;
        /// <summary>The footbridge over the tracks at each station's outer end (its middle |x|, half width, deck top).</summary>
        public const float BridgeX = 62.4f, BridgeHalf = 1.05f, BridgeDeck = -3.1f;
        /// <summary>Invisible end of the line in the trench (|x|): the trains run on into the dark, people can't.</summary>
        public const float TrackEnd = 70f;
        /// <summary>The stations' back entrances (station, platform side): the footbridge carries on through the station wall
        /// and up a stair to the street by the police line. BABY OIL AV's come up in both side alleys by the west gate,
        /// PARTY PL's in the park corner by the east gate (the Albemarle stands over its north side).</summary>
        public static readonly (int station, int side)[] BackEntrances = { (0, 1), (0, -1), (1, -1) };
        /// <summary>|z| of a back entrance's first riser: its landing runs from the station wall to here at deck height, out
        /// from under the street deck (whose edge is at StreetFront) before the stair starts to climb.</summary>
        public const float BackEntranceFootZ = 10.6f;
        /// <summary>Its risers (0.28 m treads, about 39 degrees: steeper, a guest walking down floats off the steps and meets
        /// the street deck's edge before the landing) and the |z| where it comes out at street level.</summary>
        public const int BackEntranceRisers = 14;
        public static float BackEntranceTopZ => BackEntranceFootZ + (BackEntranceRisers - 1) * .28f;
        public static Vector3 BackEntranceLanding(int station, int side) =>
            new Vector3(station == 0 ? -BridgeX : BridgeX, BridgeDeck, side * (StationWall + BackEntranceFootZ) * .5f);
        private static Vector3[] BackEntranceLandings()
        {
            var at = new Vector3[BackEntrances.Length];
            for (int i = 0; i < at.Length; i++) at[i] = BackEntranceLanding(BackEntrances[i].station, BackEntrances[i].side);
            return at;
        }

        public static readonly string[] StationNames = { "BABY OIL AV", "PARTY PL" };
        /// <summary>0 = BABY OIL AV (west), 1 = PARTY PL (east).</summary>
        public static int StationAt(float x) => x < 0f ? 0 : 1;
        public static bool InSubway(Vector3 p) => p.y < -1.2f && Mathf.Abs(p.x) < TrackEnd + 2f && Mathf.Abs(p.z) < StationWall + 1f;

        // ---------------------------------------------------------------- buildings
        // Brownstones: 9.5 m wide, 11 m deep, set back behind stoops; gardens behind them, a lane behind the gardens.
        public static readonly (float x0, float x1)[] NorthRow = { (-61f, -51.5f), (-51.5f, -42f), (-42f, -32.5f), (-32.5f, -23f) };
        public static readonly (float x0, float x1)[] SouthRow = { (-55.5f, -46f), (-46f, -36.5f) };
        public const float RowFront = 13f, RowDepth = 11f, GardenEnd = 38f, LaneEnd = 42.5f;
        /// <summary>The playable parlour floor's height (seven steps up the stoop).</summary>
        public const float ParlourFloor = 1.2f;

        public static readonly Patch Bodega = new Patch(-23f, 9.5f, -11.5f, 24f);
        public static readonly Patch Pizza = new Patch(-23f, -22f, -11.5f, -9.5f);
        public static readonly Patch Laundromat = new Patch(-36.5f, -21f, -23f, -9.5f);
        /// <summary>Diddy's townhouse: limestone, two floors and a roof terrace; the front is set back behind its railings.</summary>
        public static readonly Patch Townhouse = new Patch(22f, 13f, 48f, 31f);
        public const float TownhouseGround = .9f, TownhouseUpper = 5.3f, TownhouseRoof = 9.7f;
        public static readonly Patch WinterGarden = new Patch(22f, 31f, 52f, 52f);
        public static readonly Patch Mews = new Patch(11.5f, 52f, 66f, 60f);
        public static readonly Patch Park = new Patch(BlvdFront, -Fence, Fence, -StreetFront);
        public static readonly Patch Rink = new Patch(30f, -46f, 52f, -32f);
        public static readonly Patch Cage = new Patch(-50f, 47f, -16f, 68f);
        public static readonly Patch Site = new Patch(-61f, -70f, -14f, -47f);

        /// <summary>Gate centres on the police line: both ends of 360th St and of the Blvd (on the axes, so "inward" is true).</summary>
        public static readonly Vector3[] Gates =
        {
            new Vector3(-Fence, 0f, 0f), new Vector3(Fence, 0f, 0f), new Vector3(0f, 0f, -Fence), new Vector3(0f, 0f, Fence),
        };

        /// <summary>The brownstones (both rows), not their gardens.</summary>
        public static bool InHouseBlock(Vector3 p) =>
            p.y > -1f && ((p.x > -62f && p.x < -22.5f && p.z > RowFront - 1.5f && p.z < RowFront + RowDepth + .8f) ||
                          (p.x > -56.5f && p.x < -36f && p.z < -(RowFront - 1.5f) && p.z > -(RowFront + RowDepth + .8f)));

        public static string Area(Vector3 p)
        {
            if (InSubway(p)) return MapLandmarks.Subway;
            if (InHouseBlock(p)) return MapLandmarks.Houses;
            if (Townhouse.Contains(p)) return MapLandmarks.Mansion;
            if (Bodega.Contains(p) || Pizza.Contains(p) || Laundromat.Contains(p)) return MapLandmarks.Shops;
            if (Park.Contains(p)) return MapLandmarks.ParkArea;
            return MapLandmarks.Outside;
        }

        /// <summary>For the map page: where a point is, said the way a New Yorker would.</summary>
        public static string Phrase(Vector3 p)
        {
            if (InSubway(p)) return $"down in the subway at <b>{StationNames[StationAt(p.x)]}</b>" + (Mathf.Abs(p.x) < StationInner ? ", in the tunnel" : "");
            if (InHouseBlock(p)) return "in a <b>360TH ST BROWNSTONE</b>";
            if (Townhouse.Contains(p)) return p.y > TownhouseRoof - .5f ? "on <b>THE TOWNHOUSE ROOF</b>" : p.y > TownhouseUpper - .5f ? "upstairs in <b>THE TOWNHOUSE</b>" : "in <b>DIDDY'S TOWNHOUSE</b>";
            if (WinterGarden.Contains(p)) return "in <b>THE WINTER GARDEN</b>";
            if (Bodega.Contains(p)) return "in <b>THE BODEGA</b>";
            if (Pizza.Contains(p)) return "in <b>NOT-RAY'S PIZZA</b>";
            if (Laundromat.Contains(p)) return "in <b>SUDS &amp; NDAS</b>";
            if (Rink.Contains(p)) return "on <b>THE RINK</b>";
            if (Park.Contains(p)) return "in <b>ST. NICK PARK</b>";
            if (Cage.Contains(p)) return "at <b>THE CAGE</b>";
            if (Site.Contains(p)) return "on <b>THE CONSTRUCTION SITE</b>";
            if (Mews.Contains(p) || p.z > Mews.minZ && p.x > 0f) return "in <b>THE MEWS</b>";
            return Mathf.Abs(p.z) < StreetFront ? "out on <b>W 360TH ST</b>" : Mathf.Abs(p.x) < BlvdFront ? "out on <b>BAD BOY BLVD</b>" : "out in the snow";
        }

        // A platform point: station 0/1, side +1 north (westbound) / -1 south (eastbound), x offset from the station middle
        // toward the tunnel (+) or the dark (-).
        public static Vector3 Platform(int station, int side, float alongTowardTunnel, float back = 2.2f)
        {
            float sx = station == 0 ? -StationX : StationX, inward = station == 0 ? 1f : -1f;
            return new Vector3(sx + inward * alongTowardTunnel, PlatformY, side * (Trench + back));
        }

        public static MapLandmarks.Map Landmarks() => new MapLandmarks.Map
        {
            scene = Scene, displayName = "The White Party, NYC", hudLabel = "WHITE PARTY", streetLabel = "W 360TH ST", streetPayphones = false,
            houseStreet = "W 360TH ST", winter = true, areaPhrase = Phrase,
            // With Diddy standing in 360th St between the guests and the west or east gate, the way round is underground.
            detours = BackEntranceLandings(),
            // A 144 m square with a tunnel under it: Diddy starts away from everyone and receipts don't turn up on his doorstep.
            // Once guests stopped sticking on the subway stairs, 70 / 34 gave them 6 of 8 bot matches and 55 / 24 gave Diddy
            // 7 of 8, 62 / 29 gave the guests 7 of 10 and 58 / 26 gave Diddy 8 of 10; 60 / 27 came out
            // about even (guests 6 of 10, 4 of 8 against the AI Diddy). The response is steep (2026-10-27 bench).
            diddyStartGap = 60f, receiptDiddyGap = 27f,
            places = new[]
            {
                ("W 360TH ST", new Vector3(-44f, 0f, 0f)), ("BAD BOY BLVD", new Vector3(0f, 0f, 36f)), ("THE TOWNHOUSE", new Vector3(35f, 0f, 22f)),
                ("WINTER GARDEN", new Vector3(37f, 0f, 42f)), ("THE BODEGA", new Vector3(-17f, 0f, 17f)), ("NOT-RAY'S PIZZA", new Vector3(-17f, 0f, -16f)),
                ("SUDS & NDAS", new Vector3(-30f, 0f, -15f)), ("ST. NICK PARK", new Vector3(44f, 0f, -52f)), ("THE CAGE", new Vector3(-33f, 0f, 58f)),
                ("CONSTRUCTION", new Vector3(-38f, 0f, -58f)), ("THE MEWS", new Vector3(40f, 0f, 56f)), ("D TRAIN (BELOW)", new Vector3(0f, 0f, -3f)),
            },
            phones = new[]
            {
                new MapLandmarks.Spot("THE BODEGA", new Vector3(-12.9f, 0f, 19.2f)),
                new MapLandmarks.Spot("NOT-RAY'S PIZZA", new Vector3(-20.3f, 0f, -11.4f)),
                new MapLandmarks.Spot("SUDS & NDAS", new Vector3(-34.6f, 0f, -12.2f)),
                new MapLandmarks.Spot("BABY OIL AV STATION", Platform(0, 1, -6f, 2.6f)),
                new MapLandmarks.Spot("PARTY PL STATION", Platform(1, -1, -6f, 2.6f)),
                new MapLandmarks.Spot("THE WINTER GARDEN", new Vector3(26.5f, 0f, 47.5f)),
                new MapLandmarks.Spot("THE RINK", new Vector3(26.5f, 0f, -39f)),
                new MapLandmarks.Spot("THE BANDSTAND", new Vector3(64.5f, 0f, -53.5f)),
                new MapLandmarks.Spot("THE CAGE", new Vector3(-48f, 0f, 50f)),
                new MapLandmarks.Spot("THE CONSTRUCTION SITE", new Vector3(-55.6f, 0f, -51.4f)),
                new MapLandmarks.Spot("THE MEWS", new Vector3(62f, 0f, 56f)),
            },
            stashes = new[]
            {
                new MapLandmarks.Spot("bodega counter", new Vector3(-15.7f, 0f, 12.4f)),
                new MapLandmarks.Spot("bodega stock room", new Vector3(-16f, 0f, 22.4f)),
                new MapLandmarks.Spot("bodega yard", new Vector3(-20f, 0f, 33f)),
                new MapLandmarks.Spot("pizza counter", new Vector3(-15f, 0f, -18.6f)),
                new MapLandmarks.Spot("laundromat folding table", new Vector3(-28.5f, 0f, -15.5f)),
                new MapLandmarks.Spot("laundromat back room", new Vector3(-28f, 0f, -19.7f)),
                new MapLandmarks.Spot("townhouse foyer", new Vector3(35f, TownhouseGround, 16f)),
                new MapLandmarks.Spot("townhouse kitchen", new Vector3(44.5f, TownhouseGround, 27f)),
                new MapLandmarks.Spot("townhouse lounge", new Vector3(28f, TownhouseUpper, 17f)),
                new MapLandmarks.Spot("master suite", new Vector3(43f, TownhouseUpper, 27f)),
                new MapLandmarks.Spot("townhouse roof", new Vector3(31f, TownhouseRoof, 20f)),
                new MapLandmarks.Spot("winter garden bar", new Vector3(46f, 0f, 46f)),
                new MapLandmarks.Spot("pool house", new Vector3(30f, 0f, 49f)),
                new MapLandmarks.Spot("the mews", new Vector3(28f, 0f, 56f)),
                new MapLandmarks.Spot("the garage", new Vector3(48f, 0f, 63f)),
                new MapLandmarks.Spot("baby oil av platform", Platform(0, -1, 4f)),
                new MapLandmarks.Spot("baby oil av bridge end", Platform(0, 1, -12f, 1.2f)),
                new MapLandmarks.Spot("party pl platform", Platform(1, 1, 3f)),
                new MapLandmarks.Spot("party pl bridge end", Platform(1, -1, -12f, 1.2f)),
                new MapLandmarks.Spot("signal room", new Vector3(0f, PlatformY, 7.3f)),
                new MapLandmarks.Spot("skate hut", new Vector3(54f, 0f, -40f)),
                new MapLandmarks.Spot("the statue", new Vector3(19f, 0f, -18f)),
                new MapLandmarks.Spot("the playground", new Vector3(62f, 0f, -22f)),
                new MapLandmarks.Spot("the cage bleachers", new Vector3(-20f, 0f, 58f)),
                new MapLandmarks.Spot("site trailer", new Vector3(-24.9f, 0f, -56.8f)),
                new MapLandmarks.Spot("the scaffold", new Vector3(-48f, 0f, -62f)),
                new MapLandmarks.Spot("west alley", new Vector3(-63.5f, 0f, 30f)),
                new MapLandmarks.Spot("back lane", new Vector3(-40f, 0f, -41f)),
            },
            arsenal = new[]
            {
                new MapLandmarks.Spot("THE TOWNHOUSE ROOF", new Vector3(40f, TownhouseRoof, 27f)),
                new MapLandmarks.Spot("THE SIGNAL ROOM", new Vector3(-.8f, PlatformY, 7.6f)),
                new MapLandmarks.Spot("THE SITE TRAILER", new Vector3(-22.6f, .38f, -61.2f)),
                new MapLandmarks.Spot("THE SKATE HUT", new Vector3(54f, 0f, -38f)),
                new MapLandmarks.Spot("DIDDY'S GARAGE", new Vector3(46f, 0f, 64f)),
            },
            // One signing table per corner of the map, and one on a platform at each station: with only the corner four,
            // every guest knocked down in the streets or the subway was out of carrying reach, so they were all finished
            // on the spot (0 tablings in 6 bot matches, Diddy 5 of 6) and the rescue game never happened.
            dealTables = new[]
            {
                ("BABY OIL AV PLATFORM", Platform(0, 1, -6.3f, 2.4f), 180f),
                ("PARTY PL PLATFORM", Platform(1, -1, -6.3f, 2.4f), 0f),
                ("THE TOWNHOUSE STUDY", new Vector3(44f, TownhouseGround, 17.5f), 270f),
                ("THE CAGE", new Vector3(-38f, 0f, 62f), 90f),
                ("THE SITE TRAILER", new Vector3(-27.4f, .38f, -60.4f), 90f),
                ("THE BANDSTAND", new Vector3(58f, .6f, -60.5f), 270f),
            },
            speakers = new[]
            {
                (new Vector3(30f, TownhouseGround + 2f, 22f), 44f, 1f),     // the townhouse salon's DJ
                (new Vector3(38f, 2f, 44f), 34f, .75f),                     // the winter garden
                (new Vector3(-17f, 2f, 18f), 18f, .35f),                    // the bodega's radio
            },
            ambience = new[] { new Vector3(-60, 1.1f, 60), new Vector3(60, 1.1f, -60), new Vector3(-60, 1.1f, -60), new Vector3(60, 1.1f, 60) },
            houseBlock = InHouseBlock, area = Area,
            // 360th St runs east-west between the two rows: the backs face away from it.
            houseBack = c => new Vector3(0f, 0f, c.z >= 0f ? 1f : -1f),
        };
    }
}
