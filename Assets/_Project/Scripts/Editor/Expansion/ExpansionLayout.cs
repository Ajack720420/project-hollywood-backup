#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;

namespace ProjectHollywood.Editor.Expansion
{
    // World-space plan of the expanded Detroit district (metres, Y up, +X east, +Z north).
    // The original neighborhood occupies |x|,|z| < 46 with its woodland ring and fence at +/-72.
    public static class ExpansionLayout
    {
        public static Rect R(float x0, float z0, float x1, float z1) => Rect.MinMaxRect(x0, z0, x1, z1);

        // Continuous perimeter, counter-clockwise from above so Cross(direction, up) points inside.
        // The south (z=-72, x<=72) and west (x=-72) runs of the original fence are retained.
        public static readonly Vector2[] Perimeter =
        {
            new Vector2(-72, -72), new Vector2(110, -72), new Vector2(110, 40), new Vector2(66, 40),
            new Vector2(66, 142), new Vector2(-44, 142), new Vector2(-44, 72), new Vector2(-72, 72)
        };
        // New fence runs. The east gate run is centred on the gate so the raid breach can split it.
        public static readonly (Vector2 a, Vector2 b, bool gate)[] NewFence =
        {
            (new Vector2(72, -72), new Vector2(110, -72), false),
            (new Vector2(110, -72), new Vector2(110, -20), false),
            (new Vector2(110, -20), new Vector2(110, 20), true),
            (new Vector2(110, 20), new Vector2(110, 40), false),
            (new Vector2(110, 40), new Vector2(66, 40), false),
            (new Vector2(66, 40), new Vector2(66, 142), false),
            (new Vector2(66, 142), new Vector2(-44, 142), false),
            (new Vector2(-44, 142), new Vector2(-44, 72), false),
            (new Vector2(-44, 72), new Vector2(-72, 72), false),
        };

        // Original mansion: source (Mansion.unity) -> Detroit. Yaw 90 turns the source east front to face the hub (south).
        public const float MansionYaw = 90;
        public static readonly Vector3 MansionOffset = new Vector3(-12, 3.815f, 45);
        public static Vector3 MansionPoint(Vector3 source) => Quaternion.Euler(0, MansionYaw, 0) * source + MansionOffset;
        // Source envelope of the actual mansion building and its interior (excludes estate terrace, garden, club, gym).
        public static readonly Bounds MansionSourceEnvelope = new Bounds(new Vector3(-48, -2, 15.5f), new Vector3(78, 26, 74));
        public static readonly Rect MansionFootprint = R(-32, 55, 39, 131);

        // Commercial spur.
        public static readonly Rect SpurRoad = R(50, -50, 58, 44);
        public static readonly Rect StreetExtension = R(46, -5.4f, 58, 5.4f);
        public static readonly Rect Parking = R(58, -12, 89, 10);
        public static readonly Rect ShopSidewalk = R(58, -48, 61, 32);
        public static readonly Rect RestaurantAlley = R(61, 10, 81, 14);
        public static readonly Rect ServiceCourt = R(89, -56, 108, 39);
        public static readonly Rect SouthLane = R(58, -56, 89, -48);
        public static readonly Rect NorthLane = R(58, 33, 89, 39.5f);
        public static readonly Rect NorthAlleyLink = R(45.5f, 39, 58, 44);
        public static readonly Rect SouthAlleyLink = R(45.5f, -44, 58, -39);
        public static readonly Rect RestaurantLot = R(61, 14, 79, 32);
        public static readonly Rect StoreLot = R(61, -46, 89, -14);

        // Mansion grounds.
        public static readonly Rect MansionForecourt = R(-32, 44, 40, 57f);
        public static readonly Rect MansionEastGarden = R(39, 44, 65, 141);
        public static readonly Rect MansionWestGarden = R(-43, 56, -32, 141);
        public static readonly Rect MansionRearLawn = R(-43, 131, 65, 141);
        public static readonly Rect GardenLink = R(58, 32, 66, 44);

        // Ground flattened to the street datum (plus a soft blend outside each rectangle).
        public static IEnumerable<Rect> FlatZones()
        {
            yield return SpurRoad; yield return StreetExtension; yield return Parking; yield return ShopSidewalk;
            yield return RestaurantAlley; yield return ServiceCourt; yield return SouthLane; yield return NorthLane;
            yield return NorthAlleyLink; yield return SouthAlleyLink; yield return RestaurantLot; yield return StoreLot;
            yield return MansionForecourt; yield return MansionFootprint; yield return GardenLink;
            yield return R(39, 44, 65, 141); yield return R(-43, 56, -32, 141); yield return R(-43, 131, 65, 141);
        }

        // Areas where woodland trees, shrubs, rocks and grass clumps are removed (buildings, paving and lanes).
        public static IEnumerable<Rect> ClearZones()
        {
            yield return Grow(SpurRoad, 1.5f); yield return Grow(StreetExtension, 1); yield return Grow(Parking, 1.5f); yield return ShopSidewalk;
            yield return Grow(RestaurantAlley, 1); yield return Grow(ServiceCourt, 1.5f); yield return Grow(SouthLane, 1.5f); yield return Grow(NorthLane, 1.5f);
            yield return Grow(NorthAlleyLink, 1); yield return Grow(SouthAlleyLink, 1); yield return Grow(RestaurantLot, 2); yield return Grow(StoreLot, 2);
            yield return Grow(MansionForecourt, 1.5f); yield return Grow(MansionFootprint, 3); yield return Grow(GardenLink, 1.5f);
        }

        public static Rect Grow(Rect r, float m) => Rect.MinMaxRect(r.xMin - m, r.yMin - m, r.xMax + m, r.yMax + m);

        public static bool InsidePerimeter(Vector2 p, float margin = 0)
        {
            bool inside = false;
            for (int i = 0, j = Perimeter.Length - 1; i < Perimeter.Length; j = i++)
            {
                var a = Perimeter[i]; var b = Perimeter[j];
                if ((a.y > p.y) != (b.y > p.y) && p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x) inside = !inside;
            }
            if (margin == 0) return inside;
            float d = DistanceToPerimeter(p);
            return inside ? d >= margin : margin < 0 && d <= -margin;
        }

        public static float DistanceToPerimeter(Vector2 p)
        {
            float best = float.MaxValue;
            for (int i = 0; i < Perimeter.Length; i++)
            {
                var a = Perimeter[i]; var b = Perimeter[(i + 1) % Perimeter.Length];
                var ab = b - a; float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
                best = Mathf.Min(best, Vector2.Distance(p, a + ab * t));
            }
            return best;
        }

        // Signed: negative inside the perimeter.
        public static float SignedPerimeterDistance(Vector2 p) => InsidePerimeter(p) ? -DistanceToPerimeter(p) : DistanceToPerimeter(p);

        public static float RectDistance(Rect r, Vector2 p)
        {
            float dx = Mathf.Max(r.xMin - p.x, 0, p.x - r.xMax), dz = Mathf.Max(r.yMin - p.y, 0, p.y - r.yMax);
            return Mathf.Sqrt(dx * dx + dz * dz);
        }
    }
}
#endif
