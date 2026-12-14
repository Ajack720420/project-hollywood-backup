#if UNITY_EDITOR
using UnityEngine;

namespace ProjectHollywood.Editor.RoadNetwork
{
    // The plan of Detroit's streets, as one signed-distance shape (metres, x east, z north; negative is on the road), and
    // the road's height. Everything DetroitRoadNetwork builds, cuts or clears is measured from here.
    //   Main     Eight Mile Court: gate to gate along z = 0, and on up the hills outside both gates
    //   West     the loop's west side, on the line of the old dirt trail (x -58)
    //   AlleyN/S the two rear alleys, now reaching the west road and the commercial spur
    //   Spur     the commercial street (x 54)
    //   LaneN/S  the service lanes off the spur to the loading court
    //   Drive    the mansion's private drive off the north alley
    public static class DetroitRoadLayout
    {
        public enum Road { Main, West, AlleyN, AlleyS, Spur, LaneN, LaneS, Drive, Corner }

        public const float WestGate = -72f, EastGate = 110f;
        public const float MainHalf = 5.4f, GateHalf = 4.1f;          // the gate frames stand at z +-4.5
        public const float WestX = -58f, WestHalf = 3.3f, AlleyZ = 41.5f, AlleyHalf = 2.5f, SpurX = 54f, SpurHalf = 4f;
        public const float WestEnd = -128.5f, EastEnd = 168.5f;       // past both crests, out of sight
        public const float RoadTop = -.002f, AlleyTop = .031f, DriveTop = -.008f;

        // Inner corners of the junctions: the point, which way the rounded corner opens, its radius. Each patch reaches a metre
        // into both roads, so the distance stays smooth right up to where its arc meets the straight edges.
        static readonly (float x, float z, float sx, float sz, float r)[] Corners =
        {
            (-61.3f, 5.4f, -1, 1, 4f), (-61.3f, -5.4f, -1, -1, 4f), (-54.7f, 5.4f, 1, 1, 4f), (-54.7f, -5.4f, 1, -1, 4f),
            (-54.7f, 39f, 1, -1, 2.5f), (-54.7f, -39f, 1, 1, 2.5f),
            (50f, 39f, -1, -1, 2.5f), (50f, -39f, -1, 1, 2.5f), (50f, -44f, -1, -1, 2.5f),
            (50f, 5.4f, -1, 1, 3f), (50f, -5.4f, -1, -1, 3f), (58f, 5.4f, 1, 1, 2.6f), (58f, -5.4f, 1, -1, 2.6f),
            (58f, 33f, 1, -1, 1.6f), (58f, 39.5f, 1, 1, 2.5f), (58f, -48f, 1, 1, 1.6f),
        };

        static float Box(float x, float z, float x0, float x1, float z0, float z1)
        {
            float qx = Mathf.Max(x0 - x, x - x1), qz = Mathf.Max(z0 - z, z - z1);
            return new Vector2(Mathf.Max(qx, 0), Mathf.Max(qz, 0)).magnitude + Mathf.Min(Mathf.Max(qx, qz), 0);
        }

        // A straight road with rounded ends.
        static float Capsule(float x, float z, float cx, float z0, float z1, float r) =>
            new Vector2(x - cx, z - Mathf.Clamp(z, z0 + r, z1 - r)).magnitude - r;

        public static float MainHalfAt(float x)
        {
            float gate = x < 0 ? -WestGate : EastGate;
            return Mathf.Lerp(MainHalf, GateHalf, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(gate - 6.5f, gate - 1.5f, Mathf.Abs(x))));
        }

        public static float Distance(Road road, float x, float z)
        {
            switch (road)
            {
                case Road.Main: { float h = MainHalfAt(x); return Box(x, z, WestEnd, EastEnd, -h, h); }
                case Road.West: return Capsule(x, z, WestX, -44f, 44f, WestHalf);
                case Road.AlleyN: return Box(x, z, WestX, SpurX, AlleyZ - AlleyHalf, AlleyZ + AlleyHalf);
                case Road.AlleyS: return Box(x, z, WestX, SpurX, -AlleyZ - AlleyHalf, -AlleyZ + AlleyHalf);
                // Rounded at both outer corners: 4 m in the south, 2 m in the north, where the lane's own rounding takes over.
                case Road.Spur: { float r = z > -6f ? 2f : 4f; return Box(x, z, SpurX - SpurHalf + r, SpurX + SpurHalf - r, -56f + r, 44f - r) - r; }
                case Road.LaneN: return Box(x, z, SpurX, 89f, 33f, 39.5f);
                case Road.LaneS: return Box(x, z, SpurX, 89f, -56f, -48f);
                case Road.Drive: return Box(x, z, -2.47f, 2.47f, 42f, 74f);
                default:
                {
                    float best = 1e6f;
                    foreach (var c in Corners)
                    {
                        float u = c.sx * (x - c.x), v = c.sz * (z - c.z);
                        if (u < -3 || v < -3 || u > c.r + 12 || v > c.r + 12) continue;
                        float d = Mathf.Max(c.r - new Vector2(u - c.r, v - c.r).magnitude, Mathf.Max(u - c.r, v - c.r), Mathf.Max(-u - 1f, -v - 1f));
                        best = Mathf.Min(best, d);
                    }
                    return best;
                }
            }
        }

        /// <summary>Which rounded corner a point belongs to.</summary>
        public static int CornerAt(Vector2 p)
        {
            int best = 0; float nearest = 1e6f;
            for (int i = 0; i < Corners.Length; i++)
            {
                var c = Corners[i]; float d = (p - new Vector2(c.x + c.sx * c.r * .4f, c.z + c.sz * c.r * .4f)).sqrMagnitude;
                if (d < nearest) { nearest = d; best = i; }
            }
            return best;
        }

        /// <summary>Distance to the nearest road edge, negative on the road.</summary>
        public static float Distance(float x, float z) => Distance(x, z, out _);
        public static float Distance(Vector2 p) => Distance(p.x, p.y, out _);

        public static float Distance(float x, float z, out Road nearest)
        {
            float best = 1e6f; nearest = Road.Main;
            for (var r = Road.Main; r <= Road.Corner; r++)
            {
                float d = Distance(r, x, z);
                if (d < best - 1e-4f) { best = d; nearest = r; }
            }
            return best;
        }

        /// <summary>Away from the road, along the ground.</summary>
        public static Vector2 Outward(Vector2 p)
        {
            const float e = .02f;
            var g = new Vector2(Distance(p.x + e, p.y) - Distance(p.x - e, p.y), Distance(p.x, p.y + e) - Distance(p.x, p.y - e));
            return g.sqrMagnitude > 1e-12f ? g.normalized : Vector2.up;
        }

        // Outside the gates the main road runs level past where the Feds' van parks (7.6 m out), then climbs through a
        // cutting and over a crest, so nobody inside the fence sees where it stops.
        public static float Hill(float x)
        {
            if (x < -86f) return x > -111f ? 2.75f * Mathf.SmoothStep(0, 1, (-86f - x) / 25f) : 2.75f - 1.9f * Mathf.SmoothStep(0, 1, (-111f - x) / 17f);
            if (x > 124f) return x < 146f ? 3.1f * Mathf.SmoothStep(0, 1, (x - 124f) / 22f) : 3.1f - 1.7f * Mathf.SmoothStep(0, 1, (x - 146f) / 20f);
            return 0;
        }

        /// <summary>The road surface. The alleys keep the height they always had (their garage aprons meet it).</summary>
        public static float Height(float x, float z)
        {
            float y = RoadTop + Hill(x), az = Mathf.Abs(z), ax = Mathf.Abs(x);
            if (az > 38.9f && az < 44.1f && ax < 48.5f) y = Mathf.Lerp(AlleyTop, y, Mathf.SmoothStep(0, 1, (ax - 45.5f) / 2f));
            else if (z >= 44.1f && ax < 3f) y = Mathf.Lerp(AlleyTop, DriveTop, Mathf.SmoothStep(0, 1, (z - 44.1f) / 2.4f));
            return y;
        }

        /// <summary>Curb height at a road edge: NaN where the old street's own curb stands, 0 for none (alleys, lanes, the
        /// dirt trail's mouths), otherwise metres above the road. .009 is a flush concrete gutter (car park, loading court).</summary>
        public static float Curb(Vector2 p)
        {
            float x = p.x, z = p.y, az = Mathf.Abs(z);
            const float full = .11f, shop = .035f, flush = .009f, ramp = .012f;
            if (az < 10.5f && Distance(Road.Main, x, z) < 4.2f && !(x > 49.9f && x < 58.1f && az > 8.6f))
            {
                if (x > -46f && x < 46f) return float.NaN;
                if (x < -46f) return full;
                if (x <= 54f) return az > 7.4f && az < 9.1f ? ramp : full;      // the street sidewalk crosses the spur here
                if (x < 61f) return shop;
                return x < 107.4f ? flush : full;
            }
            if (x < -51.5f)
            {
                if (az > 43.3f && x > -60f) return 0;                            // the dirt trail carries on from both corners
                return x < -52.2f ? full : 0;
            }
            if (x < 50.3f && x > 46.8f)
            {
                if (az < 39.2f && x > 47.4f) return az > 7.4f && az < 9.1f ? ramp : full;
                if (z < -43.8f) return x > 47.4f ? full : 0;
                return 0;                                                        // alley edges, and the garden walk's mouth
            }
            if (x >= 50.3f)
            {
                if (z < -50f) return x < 88.4f && z < -53f ? full : 0;           // round the south corner and along the lane's verge
                if (x < 60.6f && z > 39.4f) return full;                         // round the north corner
                if (x < 59.8f && z > -49.7f && z < 33.1f) return shop;           // the shop sidewalk
            }
            return 0;
        }
    }
}
#endif
