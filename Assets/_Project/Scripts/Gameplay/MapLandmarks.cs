using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// The places on the Detroit map worth playing for: where the Feds' tip-line phones can be set up, where receipts get
    /// stashed and where the freeze ray and time gun can be found. Before these, every receipt was carried to two payphones
    /// in the middle of the street, so the mansion, the stores and the pool were only ever run past. Positions are floor
    /// points measured in the scene (Recordings/GameFlow_2026-10-21/map_survey.txt); the match checks each against the
    /// navmesh before using it, so a spot a level change made unreachable just drops out.
    /// </summary>
    public static class MapLandmarks
    {
        public const string Scene = "DetroitNeighborhood";

        public readonly struct Spot
        {
            public readonly string label; public readonly Vector3 position;
            public Spot(string label, Vector3 position) { this.label = label; this.position = position; }
        }

        // Tip-line phones. Two are live at a time; a phone that took a leak is burned and the line moves to another one.
        public static readonly Spot[] Phones =
        {
            new Spot("THE BLOCK (WEST)", new Vector3(-13f, 0f, 7.3f)),
            new Spot("THE BLOCK (EAST)", new Vector3(13f, 0f, -6.4f)),
            new Spot("THE MANSION ARCADE", new Vector3(-20.5f, .3f, 108.5f)),
            new Spot("THE MANSION GYM", new Vector3(12f, .3f, 146f)),
            new Spot("THE MANSION UPSTAIRS", new Vector3(0f, 5.3f, 119f)),
            new Spot("THE POOL CABANA", new Vector3(57.6f, .05f, 103.5f)),
            new Spot("THE EAST GARDEN", new Vector3(48f, .05f, 126f)),
            new Spot("WAL-DEBT CHECKOUT", new Vector3(63.5f, .05f, -24f)),
            new Spot("COMBOVER BURGER", new Vector3(67.5f, .05f, 23f)),
            new Spot("THE CLUB", new Vector3(0f, -6.09f, 150f)),
        };

        // Receipt stashes in the rooms people should be playing in (on top of the map's own house markers).
        public static readonly Spot[] Stashes =
        {
            new Spot("arcade", new Vector3(-15f, .3f, 109f)), new Spot("arcade bar", new Vector3(-26f, .3f, 108f)),
            new Spot("library", new Vector3(7f, 5.3f, 114f)), new Spot("master suite", new Vector3(6f, 5.3f, 123f)),
            new Spot("studio", new Vector3(13f, 5.3f, 119.5f)), new Spot("spa bathroom", new Vector3(13.4f, 5.3f, 123f)),
            new Spot("gym", new Vector3(12f, .3f, 150f)), new Spot("west wing", new Vector3(5f, .3f, 139f)),
            new Spot("cinema", new Vector3(27.6f, .3f, 93.8f)), new Spot("mansion kitchen", new Vector3(21.5f, .3f, 115.5f)),
            new Spot("lounge", new Vector3(-21f, .3f, 123.4f)),
            new Spot("pool deck", new Vector3(57.8f, .05f, 109f)), new Spot("pool steps", new Vector3(51.6f, .05f, 123.9f)),
            new Spot("pool far deck", new Vector3(61.7f, .05f, 147.9f)), new Spot("pool side", new Vector3(63.9f, .05f, 128f)),
            new Spot("pool bar", new Vector3(44.6f, .05f, 108f)),
            new Spot("wal-debt pharmacy", new Vector3(74.8f, .05f, -25f)), new Spot("wal-debt stockroom", new Vector3(82.4f, .05f, -21f)),
            new Spot("wal-debt checkout", new Vector3(63.5f, .05f, -21.5f)), new Spot("wal-debt coolers", new Vector3(72f, .05f, -17f)),
            new Spot("wal-debt security", new Vector3(86.2f, .05f, -41f)),
            new Spot("combover kitchen", new Vector3(75f, .05f, 24f)), new Spot("combover dining", new Vector3(67.5f, .05f, 23f)),
            new Spot("combover alley", new Vector3(72f, .05f, 12f)),
            new Spot("east garden", new Vector3(48f, .05f, 126f)), new Spot("forecourt", new Vector3(8f, .05f, 80f)),
            new Spot("west lawn", new Vector3(-38f, .05f, 130f)),
            // The underground club (ClubPass), reached through the mansion's lower level.
            new Spot("club dance floor", new Vector3(0.2f, -7.12f, 167f)), new Spot("club north booths", new Vector3(18f, -6.18f, 153f)),
            new Spot("club south booths", new Vector3(-18f, -6.18f, 153f)), new Spot("club corridor", new Vector3(10f, -5.99f, 128f)),
        };

        // Where the freeze ray and the time gun turn up (one of each on the map at a time).
        public static readonly Spot[] Arsenal =
        {
            new Spot("THE MANSION ARCADE", new Vector3(-24f, .3f, 110f)),
            new Spot("THE MANSION GYM", new Vector3(14f, .3f, 152f)),
            new Spot("WAL-DEBT SECURITY", new Vector3(86f, .05f, -40f)),
            new Spot("THE POOL CABANA", new Vector3(57f, .05f, 106f)),
            new Spot("THE MANSION UPSTAIRS", new Vector3(5f, 5.3f, 116f)),
            new Spot("THE CLUB", new Vector3(0f, -7.12f, 165f)),
        };

        // Signing tables around the estate: floor points with the desk and chair clear of every prop and both sides on the
        // navmesh (found by the DealCapture survey; each is checked against the navmesh again at match start). Yaw is the
        // way the seated guest faces, across the desk toward whoever comes for them. None in the middle of the block: "THE
        // BLOCK PARTY" at (0, .08, 0) was always a short carry from where guests go down, so the first one down signed and
        // the traitor took the rest apart (Diddy won 8 of 8 bot matches); as on the After-Party, the deal is a real carry.
        public static readonly (string label, Vector3 position, float yaw)[] DealTables =
        {
            ("THE MANSION OFFICE", new Vector3(8.35f, 5.21f, 115.38f), 180f),
            ("THE CLUB VIP BOOTH", new Vector3(16.75f, -6.21f, 151f), 180f),
            ("THE ARCADE", new Vector3(-24.75f, .23f, 107.3f), 90f),
            ("THE POOL CABANA", new Vector3(54.35f, -.03f, 103.63f), 270f),
            ("WAL-DEBT SECURITY", new Vector3(84f, .02f, -38f), 0f),
            ("COMBOVER BACK OFFICE", new Vector3(74.38f, .04f, 21.65f), 270f),
            ("THE FORECOURT FOUNTAIN", new Vector3(-6.75f, -.03f, 76.53f), 90f),
            ("THE WEST LAWN", new Vector3(-36f, .01f, 128f), 90f),
        };

        /// <summary>Name of the phone spot nearest <paramref name="p"/> (for announcements and the HUD).</summary>
        public static string PhoneLabel(Vector3 p) => NearestLabel(Phones, p, "THE BLOCK");

        private static string NearestLabel(Spot[] phones, Vector3 p, string street)
        {
            string best = street; float bestDistance = 12f;
            foreach (var phone in phones)
            {
                float d = Vector2.Distance(new Vector2(p.x, p.z), new Vector2(phone.position.x, phone.position.z));
                if (d < bestDistance && Mathf.Abs(p.y - phone.position.y) < 3f) { bestDistance = d; best = phone.label; }
            }
            return best.StartsWith(street) ? street : best;
        }

        public static bool OnTheStreet(Vector3 p) => PhoneLabel(p) == "THE BLOCK";

        /// <summary>A rich-text phrase without its tags (announcements are plain text).</summary>
        public static string Plain(string richText) => string.IsNullOrEmpty(richText) ? richText : System.Text.RegularExpressions.Regex.Replace(richText, "<[^>]*>", "");
        public const string Houses = "HOUSES", WalDebt = "WAL-DEBT", Combover = "COMBOVER", Mansion = "MANSION", Club = "CLUB", Outside = "OUTSIDE";
        public const string Dispensary = "DISPENSARY", Salvage = "SALVAGE", PartyLot = "PARTY LOT";
        public const string Subway = "SUBWAY", Shops = "SHOPS", ParkArea = "PARK";

        /// <summary>Which part of the map a point is in, from its rough bounds (the stash and phone surveys).</summary>
        public static string Area(Vector3 p)
        {
            if (p.y < -3f) return Club;
            if (InStreetBlock(p)) return Houses;
            if (p.x > 52f && p.x < 98f && p.z > -52f && p.z < -8f) return WalDebt;
            if (p.x > 52f && p.x < 92f && p.z > 4f && p.z < 36f) return Combover;
            if (p.x > -45f && p.x < 40f && p.z > 85f && p.z < 165f) return Mansion;
            return Outside;
        }

        /// <summary>The original eight-house block around Eight Mile Court.</summary>
        public static bool InStreetBlock(Vector3 p) => Mathf.Abs(p.x) < 45f && Mathf.Abs(p.z) < 40f;

        // ---------- Maps ----------

        /// <summary>
        /// One receipts map's landmarks: where its tip-line phones, receipt stashes, arsenal caches, signing tables and party
        /// speakers are, and how its parts are named. Detroit's data is the static fields above; other maps bring their own.
        /// </summary>
        public sealed class Map
        {
            public string scene, displayName, hudLabel;
            /// <summary>What a point away from every phone is called ("THE BLOCK").</summary>
            public string streetLabel;
            /// <summary>Detroit's two payphones on the block's sidewalks are always on offer.</summary>
            public bool streetPayphones;
            /// <summary>What the houses' street is called on the map page ("THE BLOCK", "FREAK ST").</summary>
            public string houseStreet;
            /// <summary>Places named on the full-screen map (label, x, z).</summary>
            public (string label, Vector3 at)[] places;
            public Spot[] phones, stashes, arsenal;
            public (string label, Vector3 position, float yaw)[] dealTables;
            public (Vector3 at, float range, float volume)[] speakers;
            /// <summary>Where the night insects chirp (four woodland clusters).</summary>
            public Vector3[] ambience;
            public System.Func<Vector3, bool> houseBlock;
            public System.Func<Vector3, string> area;
            /// <summary>For a house's centre, the direction its back faces (away from its street).</summary>
            public System.Func<Vector3, Vector3> houseBack;
            /// <summary>Balance for a small map: Diddy starts at least this far from every guest (the furthest spot there is
            /// when none is that far), and receipts turn up at least this far from him. 0 keeps the defaults (Detroit).</summary>
            public float diddyStartGap, receiptDiddyGap;
            /// <summary>How far apart evidence, guests and Starlinks are kept (EvidencePacingRules); null is the compact maps' default.</summary>
            public EvidencePacingRules.Spacing? spacing;
            public EvidencePacingRules.Spacing Spacing => spacing ?? EvidencePacingRules.Default;
            /// <summary>A winter map: snow falls, breath steams, and no insects sing in the cold.</summary>
            public bool winter;
            /// <summary>How the map page says where a point is ("in <b>THE BODEGA</b>"); null uses the shared phrases.</summary>
            public System.Func<Vector3, string> areaPhrase;
            /// <summary>What announcements call a house, from its centre ("THE GUEST HOUSE"); null counts them along the street.</summary>
            public System.Func<Vector3, string> houseLabel;
            /// <summary>A daytime map: the sun is up, so nothing chirps like a summer night (NightAmbienceDirector).</summary>
            public bool daylight;
            /// <summary>Deep woods that sound alive at night (Cristal Lake): where a stick can snap or a trunk creak somewhere off
            /// in the dark round the listener, and the insects there fall silent as Diddy closes in (NightAmbienceDirector). Null
            /// on maps without woods.</summary>
            public System.Func<Vector3, bool> eerieWoods;
            /// <summary>
            /// Places worth going out of the way through when Diddy holds the direct route to a goal (the White Party's
            /// subway back entrances): bot guests weigh "via here" against the straight way (SurvivorTactics).
            /// </summary>
            public Vector3[] detours = System.Array.Empty<Vector3>();

            /// <summary>
            /// A guest's pace where they stand, as a share of their pace on open ground (Cristal Lake's woods slow guests and not
            /// Diddy); null is 1 everywhere. Read from the position alone, so the owner's prediction and the host agree.
            /// </summary>
            public System.Func<Vector3, float> guestSpeedAt;
            public float GuestSpeedAt(Vector3 p) => guestSpeedAt == null ? 1f : guestSpeedAt(p);

            public string PhoneLabel(Vector3 p) => NearestLabel(phones, p, streetLabel);

            /// <summary>
            /// Where a point is, the way the map page and the announcements say it ("in <b>THE LODGE</b>"): the map's own
            /// phrase when it has one, else the shared phrases by area. Rich text; <see cref="Plain"/> strips the tags.
            /// </summary>
            public string Where(Vector3 p)
            {
                if (areaPhrase != null) return areaPhrase(p);
                switch (Area(p))
                {
                    case Club: return "down in <b>THE CLUB</b>, under the mansion";
                    case Houses: return $"on <b>{houseStreet}</b>";
                    case Dispensary: return "in <b>HEXLEAF</b>, the dispensary";
                    case Salvage: return "in <b>BAD BOY SALVAGE</b>";
                    case PartyLot: return "at <b>THE PARTY LOT</b>";
                    case WalDebt: return "in <b>WAL-DEBT</b>";
                    case Combover: return "at <b>COMBOVER BURGER</b>";
                    case Mansion: return p.y > 3f ? "upstairs in <b>THE MANSION</b>" : "at <b>THE MANSION</b>";
                    default: return "outside, on the grounds";
                }
            }
            public bool OnTheStreet(Vector3 p) => streetPayphones && PhoneLabel(p) == streetLabel;
            public bool InHouseBlock(Vector3 p) => houseBlock(p);
            public string Area(Vector3 p) => area(p);
            public Vector3 HouseBack(Vector3 centre) => houseBack(centre);
        }

        public static readonly Map Detroit = new Map
        {
            scene = Scene, displayName = "Detroit Neighborhood", hudLabel = "NEIGHBORHOOD", streetLabel = "THE BLOCK", streetPayphones = true, houseStreet = "THE BLOCK",
            places = new[]
            {
                ("THE BLOCK", new Vector3(-2f, 0f, 22f)), ("WAL-DEBT", new Vector3(76f, 0f, -30f)), ("COMBOVER BURGER", new Vector3(72f, 0f, 28f)),
                ("THE MANSION", new Vector3(0f, 0f, 104f)), ("POOL", new Vector3(57f, 0f, 133f)), ("THE CLUB (BELOW)", new Vector3(0f, 0f, 160f)),
            },
            phones = Phones, stashes = Stashes, arsenal = Arsenal, dealTables = DealTables,
            speakers = new[]
            {
                (new Vector3(.2f, -5.4f, 167f), 52f, 1f),    // the club's dance floor
                (new Vector3(-21f, 1.8f, 120f), 40f, .75f),  // the mansion lounge
                (new Vector3(44.6f, 1.4f, 108f), 36f, .65f), // the pool bar
            },
            ambience = new[] { new Vector3(-54, 1.1f, -39), new Vector3(54, 1.1f, 39), new Vector3(-33, 1.1f, 55), new Vector3(33, 1.1f, -55) },
            houseBlock = InStreetBlock, area = Area,
            // The street runs east-west through the middle of the block: the back is away from it.
            houseBack = c => new Vector3(0f, 0f, c.z >= 0f ? 1f : -1f),
        };

        public static readonly Map AfterParty = AfterPartyLayout.Landmarks();
        public static readonly Map WhiteParty = WhitePartyLayout.Landmarks();
        public static readonly Map FreakwoodHills = FreakwoodHillsLayout.Landmarks();
        public static readonly Map CristalLake = CristalLakeLayout.Landmarks();

        public static readonly Map[] Maps = { Detroit, AfterParty, WhiteParty, FreakwoodHills, CristalLake };

        /// <summary>The receipts map a scene is, or null for maps without landmarks (the Mansion, the test arena).</summary>
        /// <summary>The hangout's open world: a profile of its own, deliberately not in <see cref="Maps"/> (match maps only).</summary>
        public static readonly Map OpenWorld = HangoutWorldLayout.Landmarks();

        public static Map For(string scene)
        {
            foreach (var map in Maps) if (map.scene == scene) return map;
            if (scene == HangoutWorldLayout.Scene) return OpenWorld;
            return null;
        }

        /// <summary>The active scene's name (kept by MapLandmarksScene at run time).</summary>
        public static string ActiveScene;
        /// <summary>The landmarks of the map being played; Detroit's anywhere else, as before there were other maps.</summary>
        public static Map Current => For(ActiveScene) ?? Detroit;
    }
}
