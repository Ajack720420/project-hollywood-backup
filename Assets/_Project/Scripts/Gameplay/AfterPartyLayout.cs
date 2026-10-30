using UnityEngine;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// The After-Party map (scene AfterParty), the second receipts level: Diddy's party moved to a Detroit corner after the
    /// first one got raided. Hexleaf Ave runs east-west through the middle (z = 0); north of it are Bad Boy Salvage (the
    /// scrapyard, west), the party lot with the stage (middle) and the HexLeaf dispensary (east); south of it Freak St runs
    /// down to the woods with three houses on each side, the community garden behind the west houses and the courts behind
    /// the east ones. A wooded strip and the security fence close it in, with a locked gate at each end of both streets.
    /// The editor builder (AfterPartyBuilder) builds from these numbers and the match reads its landmarks from here.
    /// </summary>
    public static class AfterPartyLayout
    {
        public const string Scene = "AfterParty";

        /// <summary>A rectangle of ground, x and z in metres.</summary>
        public readonly struct Patch
        {
            public readonly float minX, minZ, maxX, maxZ;
            public Patch(float minX, float minZ, float maxX, float maxZ) { this.minX = minX; this.minZ = minZ; this.maxX = maxX; this.maxZ = maxZ; }
            public bool Contains(Vector3 p) => p.x >= minX && p.x <= maxX && p.z >= minZ && p.z <= maxZ;
            public Vector3 Centre => new Vector3((minX + maxX) * .5f, 0f, (minZ + maxZ) * .5f);
            public Vector3 Size => new Vector3(maxX - minX, 0f, maxZ - minZ);
        }

        // Ground plan.
        public const float Fence = 80f;          // the security fence's half size
        public const float Woods = 64f;          // where the wooded strip starts
        public const float AveHalfWidth = 5.5f;  // Hexleaf Ave's carriageway
        public const float Sidewalk = 2.5f;
        public const float FreakHalfWidth = 5.4f;// Freak St's carriageway (the lots bring their own curb, tree lawn and sidewalk)
        public const float AlleyX = 41.5f;       // the rear alleys behind the Freak St houses
        public const float AlleyHalfWidth = 2.5f;

        // Freak St lots: 18 m along the street, 30 m deep, fronts on the sidewalk's edge.
        public const float LotWidth = 18f, LotDepth = 30f;
        public static readonly float LotFrontX = FreakHalfWidth + 3.6f;
        // The lots' south edges, north to south.
        public static readonly float[] LotSouth = { -26.5f, -44.5f, -62.5f };

        // The dispensary: the model's storefront corner (its local origin), turned so the storefront faces the Ave.
        public static readonly Vector3 DispensaryOrigin = new Vector3(22f, 0f, 14f);
        public const float DispensaryYaw = 180f;
        /// <summary>A point in the dispensary model's own frame (x -26..0, z -24..0, storefront at z = 0) in the world.</summary>
        public static Vector3 Dispensary(float x, float y, float z) => DispensaryOrigin + new Vector3(-x, y, -z);

        // Bad Boy Salvage and the party lot (north of the Ave).
        public static readonly Patch SalvageYard = new Patch(-60f, 10f, -12f, 60f);
        public static readonly Patch PartyLotArea = new Patch(-9f, 10f, 19f, 60f);
        public static readonly Patch GardenArea = new Patch(-60f, -60f, -43f, -9f);
        public static readonly Patch CourtsArea = new Patch(43f, -60f, 60f, -9f);

        /// <summary>Gate centres on the fence: both ends of Hexleaf Ave, the bottom of Freak St, behind the party lot.</summary>
        public static readonly Vector3[] Gates =
        {
            new Vector3(-Fence, 0f, 0f), new Vector3(Fence, 0f, 0f), new Vector3(0f, 0f, -Fence), new Vector3(4f, 0f, Fence),
        };

        /// <summary>The Freak St houses (|x| under the alleys, south of the Ave's sidewalk).</summary>
        public static bool InHouseBlock(Vector3 p) => Mathf.Abs(p.x) < AlleyX - AlleyHalfWidth && p.z < -(AveHalfWidth + Sidewalk) && p.z > -Woods;

        public static string Area(Vector3 p)
        {
            if (InHouseBlock(p)) return MapLandmarks.Houses;
            if (p.x > DispensaryOrigin.x - 1f && p.x < DispensaryOrigin.x + 27f && p.z > DispensaryOrigin.z - 1f && p.z < DispensaryOrigin.z + 25f) return MapLandmarks.Dispensary;
            if (SalvageYard.Contains(p)) return MapLandmarks.Salvage;
            if (PartyLotArea.Contains(p)) return MapLandmarks.PartyLot;
            return MapLandmarks.Outside;
        }

        public static MapLandmarks.Map Landmarks() => new MapLandmarks.Map
        {
            scene = Scene, displayName = "The After-Party", hudLabel = "AFTER-PARTY", streetLabel = "HEXLEAF AVE", streetPayphones = false, houseStreet = "FREAK ST",
            // A 160 m lot with open sight lines: with Detroit's 45 m start gap and receipts placed anywhere, Diddy met his
            // first guest ~40 s in (Detroit ~70-140 s) and won 5 of 6 bot matches, mostly in round 1.
            diddyStartGap = 75f, receiptDiddyGap = 35f,
            places = new[]
            {
                ("HEXLEAF AVE", new Vector3(-30f, 0f, 0f)), ("FREAK ST", new Vector3(0f, 0f, -34f)), ("HEXLEAF", new Vector3(35f, 0f, 27f)),
                ("BAD BOY SALVAGE", new Vector3(-36f, 0f, 36f)), ("THE PARTY LOT", new Vector3(5f, 0f, 36f)),
                ("THE COURTS", new Vector3(52f, 0f, -36f)), ("COMMUNITY GARDEN", new Vector3(-52f, 0f, -36f)),
            },
            phones = new[]
            {
                new MapLandmarks.Spot("THE PARTY LOT", new Vector3(3f, 0f, 30f)),
                new MapLandmarks.Spot("HEXLEAF SALES FLOOR", Dispensary(-15.5f, 0f, -10.3f)),
                new MapLandmarks.Spot("THE LOADING DOCK", new Vector3(35f, 0f, 44f)),
                new MapLandmarks.Spot("BAD BOY SALVAGE", new Vector3(-30f, 0f, 22f)),
                new MapLandmarks.Spot("THE CRANE", new Vector3(-47f, 0f, 50f)),
                new MapLandmarks.Spot("FREAK ST CUL-DE-SAC", new Vector3(0f, 0f, -55f)),
                new MapLandmarks.Spot("THE COURTS", new Vector3(52f, 0f, -26f)),
                new MapLandmarks.Spot("THE COMMUNITY GARDEN", new Vector3(-52f, 0f, -34f)),
                new MapLandmarks.Spot("THE PARTY HOUSE YARD", new Vector3(33f, 0f, -17.5f)),
            },
            stashes = new[]
            {
                new MapLandmarks.Spot("hexleaf lobby", Dispensary(-4.5f, 0f, -3.5f)),
                new MapLandmarks.Spot("hexleaf sales floor", Dispensary(-18f, 0f, -4f)),
                new MapLandmarks.Spot("hexleaf pickup counter", Dispensary(-12f, 0f, -3.5f)),
                new MapLandmarks.Spot("hexleaf west aisle", Dispensary(-23.5f, 0f, -9.5f)),
                new MapLandmarks.Spot("hexleaf vault", Dispensary(-21.5f, 0f, -21f)),
                new MapLandmarks.Spot("hexleaf back office", Dispensary(-5f, 0f, -19.2f)),
                new MapLandmarks.Spot("hexleaf break room", Dispensary(-4.5f, 0f, -22.4f)),
                new MapLandmarks.Spot("hexleaf stock room", Dispensary(-12.5f, 0f, -20f)),
                new MapLandmarks.Spot("loading dock", new Vector3(40f, 0f, 44f)),
                new MapLandmarks.Spot("hexleaf parking", new Vector3(54f, 0f, 26f)),
                new MapLandmarks.Spot("salvage office", new Vector3(-22f, 0f, 46f)),
                new MapLandmarks.Spot("container maze", new Vector3(-40f, 0f, 33f)),
                new MapLandmarks.Spot("crushed cars", new Vector3(-53f, 0f, 20f)),
                new MapLandmarks.Spot("tire stacks", new Vector3(-26f, 0f, 55f)),
                new MapLandmarks.Spot("party stage", new Vector3(5f, 1f, 50.5f)),
                new MapLandmarks.Spot("food truck", new Vector3(-4f, 0f, 21f)),
                new MapLandmarks.Spot("the courts", new Vector3(50f, 0f, -45f)),
                new MapLandmarks.Spot("the bleachers", new Vector3(58f, 0f, -36f)),
                new MapLandmarks.Spot("the garden shed", new Vector3(-50f, 0f, -50f)),
                new MapLandmarks.Spot("compost bins", new Vector3(-56f, 0f, -18f)),
                new MapLandmarks.Spot("west woods", new Vector3(-70f, 0f, 30f)),
                new MapLandmarks.Spot("east woods", new Vector3(70f, 0f, -30f)),
                new MapLandmarks.Spot("north woods", new Vector3(-20f, 0f, 70f)),
                new MapLandmarks.Spot("south woods", new Vector3(25f, 0f, -70f)),
            },
            arsenal = new[]
            {
                new MapLandmarks.Spot("THE HEXLEAF VAULT", Dispensary(-20.5f, 0f, -19.5f)),
                new MapLandmarks.Spot("BAD BOY SALVAGE OFFICE", new Vector3(-22f, 0f, 44f)),
                new MapLandmarks.Spot("THE PARTY STAGE", new Vector3(7.5f, 1f, 52f)),
                new MapLandmarks.Spot("THE GARDEN SHED", new Vector3(-51f, 0f, -48f)),
                new MapLandmarks.Spot("THE COURTS", new Vector3(54f, 0f, -50f)),
            },
            // One signing table per corner. With two more by the party lot (the stage, the loading dock) a table was always
            // a short carry away: the first guest down went to the table and signed in 11 of 12 bot matches, and the traitor
            // then took the rest apart. Now the deal is a real carry, as on Detroit.
            dealTables = new[]
            {
                ("HEXLEAF SALES FLOOR", Dispensary(-20f, 0f, -7f), 90f),
                ("BAD BOY SALVAGE YARD", new Vector3(-31.6f, 0f, 45.6f), 90f),
                ("THE COURTS", new Vector3(50f, 0f, -38f), 270f),
                ("THE COMMUNITY GARDEN", new Vector3(-50f, 0f, -25f), 90f),
            },
            speakers = new[]
            {
                (new Vector3(4f, 2.2f, 52f), 58f, 1f),          // the party stage
                (Dispensary(-15f, 3f, -8f), 34f, .7f),           // the dispensary's sales floor
                (new Vector3(21f, 2f, -17.5f), 30f, .65f),       // the party house
            },
            ambience = new[] { new Vector3(-70, 1.1f, -45), new Vector3(70, 1.1f, 45), new Vector3(-40, 1.1f, 70), new Vector3(40, 1.1f, -70) },
            houseBlock = InHouseBlock, area = Area,
            // Freak St runs north-south down the middle of the houses: their backs face away from it.
            houseBack = c => new Vector3(c.x >= 0f ? 1f : -1f, 0f, 0f),
        };
    }
}
