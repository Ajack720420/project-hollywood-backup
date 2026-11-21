using UnityEngine;
using W = ProjectHollywood.Gameplay.HangoutWorldLayout;

namespace ProjectHollywood.Gameplay
{
    /// <summary>
    /// The open world's map picture (minimap and the MAP page): drawn from HangoutWorldLayout, not photographed from above
    /// (the world is kilometres across and has no navmesh to frame it by). The builder saves it as
    /// Resources/HangoutWorld/WorldMap so a phone loads a compressed texture; drawing it at runtime is the fallback.
    /// It covers <see cref="W.MapBounds"/>.
    /// </summary>
    public static class WorldMapTexture
    {
        public const string ResourcePath = "HangoutWorld/WorldMap";
        public const int Size = 2048;
        private static Texture2D _cached;

        /// <summary>The saved picture, or one drawn now.</summary>
        public static Texture2D Get()
        {
            if (_cached != null) return _cached;
            _cached = Resources.Load<Texture2D>(ResourcePath);
            if (_cached == null) { _cached = Draw(Size); _cached.Apply(true, true); }
            return _cached;
        }

        static readonly Color32 Back = new Color32(14, 16, 18, 255), RoadEdge = new Color32(30, 32, 34, 255), Road = new Color32(214, 208, 192, 255),
            Loop = new Color32(236, 226, 196, 255), Square = new Color32(190, 182, 164, 255), Gate = new Color32(255, 214, 96, 255);

        /// <summary>The land's colour on the map: dark, muted, readable under white roads.</summary>
        public static Color32 LandColor(W.Land land)
        {
            var info = W.Info(land);
            if (info.snow) return new Color32(70, 74, 80, 255);
            if (info.town) return new Color32(52, 50, 48, 255);
            switch (info.ground)
            {
                case W.Ground.Sand: return new Color32(78, 64, 44, 255);
                case W.Ground.Dirt: return new Color32(50, 48, 36, 255);
                default: return info.trees == W.Trees.Pine || info.treeDensity > 40f ? new Color32(28, 46, 32, 255) : new Color32(40, 56, 34, 255);
            }
        }

        /// <summary>Draws the picture: corridors tinted by land, then the roads, the Loop, the square and the gates. Not applied.</summary>
        public static Texture2D Draw(int size)
        {
            W.MapBounds(out var min, out float span);
            float ppm = size / span;
            var pixels = new Color32[size * size];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = Back;

            Vector2 Px(Vector3 p) => new Vector2((p.x - min.x) * ppm, (p.z - min.y) * ppm);
            void Disc(Vector2 c, float radius, Color32 color, float alpha = 1f)
            {
                int x0 = Mathf.Max(0, Mathf.FloorToInt(c.x - radius)), x1 = Mathf.Min(size - 1, Mathf.CeilToInt(c.x + radius));
                int y0 = Mathf.Max(0, Mathf.FloorToInt(c.y - radius)), y1 = Mathf.Min(size - 1, Mathf.CeilToInt(c.y + radius));
                float r2 = radius * radius;
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        float dx = x + .5f - c.x, dy = y + .5f - c.y;
                        if (dx * dx + dy * dy > r2) continue;
                        int k = y * size + x;
                        pixels[k] = alpha >= 1f ? color : Color32.Lerp(pixels[k], color, alpha);
                    }
            }
            void Line(Vector3 a, Vector3 b, float radius, Color32 color)
            {
                var pa = Px(a); var pb = Px(b);
                int steps = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(pa, pb) / Mathf.Max(.5f, radius * .6f)));
                for (int i = 0; i <= steps; i++) Disc(Vector2.Lerp(pa, pb, i / (float)steps), radius, color);
            }

            // The hub's ground and every corridor, coloured by its land.
            float corridor = W.CorridorHalfWidth * ppm * .92f;
            for (float a = 0f; a < 360f; a += 4f)
            {
                float r = a * Mathf.Deg2Rad;
                var p = new Vector3(Mathf.Sin(r) * (W.LoopRadius * 2f), 0f, Mathf.Cos(r) * W.LoopRadius);
                Disc(Px(p), corridor, LandColor(W.Land.Hub));
            }
            Disc(Px(Vector3.zero), (W.LoopRadius + W.HubMargin * .6f) * ppm, LandColor(W.Land.Hub));
            foreach (var road in W.Roads)
                for (float s = 0f; s <= road.length; s += 30f)
                    Disc(Px(road.PointAt(s)), corridor, LandColor(road.LandAt(s)));

            // Streets: the roads (with a dark edge so they read on any land), the avenues, the Loop, the square.
            float roadRadius = Mathf.Max(1.6f, 9f * ppm), edge = roadRadius + 1.2f;
            foreach (var road in W.Roads)
                for (int i = 0; i + 1 < road.points.Length; i += 2) Line(road.points[i], road.points[Mathf.Min(i + 2, road.points.Length - 1)], edge, RoadEdge);
            foreach (var road in W.Roads)
                for (int i = 0; i + 1 < road.points.Length; i += 2) Line(road.points[i], road.points[Mathf.Min(i + 2, road.points.Length - 1)], roadRadius, Road);
            Line(new Vector3(0f, 0f, W.SquareHalf), new Vector3(0f, 0f, W.LoopRadius), roadRadius, Road);
            Line(new Vector3(0f, 0f, -W.SquareHalf), new Vector3(0f, 0f, -W.LoopRadius), roadRadius, Road);
            Line(new Vector3(W.SquareHalf, 0f, 0f), new Vector3(W.LoopRadius * 2f, 0f, 0f), roadRadius, Road);
            Line(new Vector3(-W.SquareHalf, 0f, 0f), new Vector3(-W.LoopRadius * 2f, 0f, 0f), roadRadius, Road);
            Vector3 prev = default;
            for (int k = 0; k <= 180; k++)
            {
                float t = k / 180f * 4f;   // two straights and two half circles
                Vector3 p = LoopPoint(t);
                if (k > 0) Line(prev, p, roadRadius * 1.15f, Loop);
                prev = p;
            }
            var sq = W.SquareHalf * ppm; var centre = Px(Vector3.zero);
            for (float y = -sq; y <= sq; y += 1f) for (float x = -sq; x <= sq; x += 1f) Disc(centre + new Vector2(x, y), .8f, Square);
            foreach (var road in W.Roads) Disc(Px(road.End), Mathf.Max(5f, 26f * ppm), Gate);

            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true) { name = "Open world map", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 2 };
            texture.SetPixels32(pixels);
            return texture;
        }

        /// <summary>A point round the Loop's centre line, t in 0..4: north straight, east half circle, south straight, west half circle.</summary>
        public static Vector3 LoopPoint(float t)
        {
            float R = W.LoopRadius;
            if (t < 1f) return new Vector3(Mathf.Lerp(-R, R, t), 0f, R);
            if (t < 2f) { float a = (t - 1f) * Mathf.PI; return new Vector3(R + Mathf.Sin(a) * R, 0f, Mathf.Cos(a) * R); }
            if (t < 3f) return new Vector3(Mathf.Lerp(R, -R, t - 2f), 0f, -R);
            float b = (t - 3f) * Mathf.PI; return new Vector3(-R - Mathf.Sin(b) * R, 0f, -Mathf.Cos(b) * R);
        }
    }
}
