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

        /// <summary>Name of the phone spot nearest <paramref name="p"/> (for announcements and the HUD).</summary>
        public static string PhoneLabel(Vector3 p)
        {
            string best = "THE BLOCK"; float bestDistance = 12f;
            foreach (var phone in Phones)
            {
                float d = Vector2.Distance(new Vector2(p.x, p.z), new Vector2(phone.position.x, phone.position.z));
                if (d < bestDistance && Mathf.Abs(p.y - phone.position.y) < 3f) { bestDistance = d; best = phone.label; }
            }
            return best.StartsWith("THE BLOCK") ? "THE BLOCK" : best;
        }

        public static bool OnTheStreet(Vector3 p) => PhoneLabel(p) == "THE BLOCK";
        public const string Houses = "HOUSES", WalDebt = "WAL-DEBT", Combover = "COMBOVER", Mansion = "MANSION", Club = "CLUB", Outside = "OUTSIDE";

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
    }
}
