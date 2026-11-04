#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace ProjectHollywood.Editor.FreakwoodHills
{
    // Textures the project's Flint sets don't have, drawn once into FreakwoodHills/Generated/Textures (kept on re-runs): cut
    // limestone ashlar (the château's walls and podium), French roof slate, the Walk of Fame's black terrazzo and its pink
    // stars. Each repeats every 2.4 m, the château's GeoSet tile, so courses and joints line up from wall to wall.
    public static partial class FreakwoodHillsBuilder
    {
        const int TexSize = 1024;

        // ---------------------------------------------------------------- noise

        static float Hash(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 2147483647);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xFFFFFF) / 16777215f;
            }
        }

        // Value noise that wraps every `period` cells, so the textures tile.
        static float Noise(float x, float y, int period, int seed)
        {
            int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
            float fx = x - x0, fy = y - y0;
            fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
            int Wrap(int v) => ((v % period) + period) % period;
            float a = Hash(Wrap(x0), Wrap(y0), seed), b = Hash(Wrap(x0 + 1), Wrap(y0), seed);
            float c = Hash(Wrap(x0), Wrap(y0 + 1), seed), d = Hash(Wrap(x0 + 1), Wrap(y0 + 1), seed);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
        }

        /// <summary>Tiling fbm over the unit square (u, v in 0..1), base frequency `cells`.</summary>
        static float Fbm(float u, float v, int cells, int octaves, int seed)
        {
            float sum = 0, amp = .5f, norm = 0; int period = cells;
            for (int o = 0; o < octaves; o++)
            {
                sum += Noise(u * period, v * period, period, seed + o * 17) * amp; norm += amp;
                period *= 2; amp *= .5f;
            }
            return sum / norm;
        }

        static (Texture2D albedo, Texture2D normal) Generated(string name, Func<(Color[] albedo, float[] height, float strength)> draw)
        {
            string a = Textures + "/FH_" + name + "_Color.png", n = Textures + "/FH_" + name + "_Normal.png";
            if (!File.Exists(a) || !File.Exists(n))
            {
                var (albedo, height, strength) = draw();
                var tex = new Texture2D(TexSize, TexSize, TextureFormat.RGB24, false);
                tex.SetPixels(albedo); File.WriteAllBytes(a, tex.EncodeToPNG());
                if (height != null)
                {
                    var normals = new Color[TexSize * TexSize];
                    for (int y = 0; y < TexSize; y++)
                        for (int x = 0; x < TexSize; x++)
                        {
                            float hx = height[y * TexSize + (x + 1) % TexSize] - height[y * TexSize + (x - 1 + TexSize) % TexSize];
                            float hy = height[((y + 1) % TexSize) * TexSize + x] - height[((y - 1 + TexSize) % TexSize) * TexSize + x];
                            var nn = new Vector3(-hx * strength, -hy * strength, 1f).normalized;
                            normals[y * TexSize + x] = new Color(nn.x * .5f + .5f, nn.y * .5f + .5f, nn.z * .5f + .5f);
                        }
                    tex.SetPixels(normals); File.WriteAllBytes(n, tex.EncodeToPNG());
                }
                UnityEngine.Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(a); if (height != null) AssetDatabase.ImportAsset(n);
            }
            Configure(a, false);
            if (File.Exists(n)) Configure(n, true);
            return (AssetDatabase.LoadAssetAtPath<Texture2D>(a), File.Exists(n) ? AssetDatabase.LoadAssetAtPath<Texture2D>(n) : null);
        }

        static void Configure(string path, bool normal)
        {
            if (!(AssetImporter.GetAtPath(path) is TextureImporter ti)) return;
            bool change = ti.wrapMode != TextureWrapMode.Repeat || ti.maxTextureSize != 1024 || ti.anisoLevel != 4 || ti.filterMode != FilterMode.Trilinear ||
                          (normal && ti.textureType != TextureImporterType.NormalMap) || ti.textureCompression != TextureImporterCompression.CompressedHQ;
            if (!change) return;
            // Trilinear: with bilinear, one mip's end shows as a hard line across a wall or a hedge seen at a low angle.
            ti.wrapMode = TextureWrapMode.Repeat; ti.maxTextureSize = 1024; ti.anisoLevel = 4; ti.mipmapEnabled = true; ti.filterMode = FilterMode.Trilinear;
            ti.textureCompression = TextureImporterCompression.CompressedHQ;
            if (normal) ti.textureType = TextureImporterType.NormalMap;
            ti.SaveAndReimport();
        }

        // ---------------------------------------------------------------- water

        // Short crossing ripples: ridged noise, its domain warped so that it runs in curves, over a finer chop.
        static (Texture2D albedo, Texture2D normal) WaterRipples() => Generated("WaterRipples_v1", () =>
        {
            var albedo = new Color[TexSize * TexSize]; var height = new float[TexSize * TexSize];
            for (int y = 0; y < TexSize; y++)
                for (int x = 0; x < TexSize; x++)
                {
                    float u = x / (float)TexSize, v = y / (float)TexSize;
                    float wu = Mathf.Repeat(u + (Fbm(u, v, 4, 2, 611) - .5f) * .14f, 1f), wv = Mathf.Repeat(v + (Fbm(u, v, 4, 2, 617) - .5f) * .14f, 1f);
                    float ridge = 1f - Mathf.Abs(Fbm(wu, wv, 9, 2, 623) * 2f - 1f);
                    height[y * TexSize + x] = ridge * ridge * .7f + Fbm(wu, wv, 28, 2, 631) * .3f;
                    albedo[y * TexSize + x] = Color.gray;
                }
            return (albedo, height, 28f);
        });

        // ---------------------------------------------------------------- marble tile

        // Polished 60 cm tiles (four to the 2.4 m tile): the marble photo calmed down, each tile cut from its own part of it and
        // laid its own way round, a touch lighter or darker than its neighbours, with a fine dark joint.
        static (Texture2D albedo, Texture2D normal) MarbleTileTextures() => Generated("MarbleTile_v1", () =>
        {
            var source = ReadPixels(Tex(ExtTex + "Marble012", "_Color"), TexSize);
            float mean = 0f;
            foreach (var c in source) mean += c.r * .3f + c.g * .59f + c.b * .11f;
            mean /= source.Length;
            var albedo = new Color[source.Length]; var height = new float[source.Length];
            const int tiles = 4, joint = 2;
            int cell = TexSize / tiles;
            for (int y = 0; y < TexSize; y++)
                for (int x = 0; x < TexSize; x++)
                {
                    int cx = x / cell, cy = y / cell, dx = x % cell, dy = y % cell;
                    bool turned = Hash(cx, cy, 507) > .5f;
                    int sx = ((int)(Hash(cx, cy, 501) * TexSize) + (turned ? dy : dx)) % TexSize, sy = ((int)(Hash(cx, cy, 503) * TexSize) + (turned ? dx : dy)) % TexSize;
                    var c = source[sy * TexSize + sx];
                    float l = c.r * .3f + c.g * .59f + c.b * .11f;
                    float tone = .8f + (Hash(cx, cy, 509) - .5f) * .05f + (l - mean) * .55f;
                    var col = Color.Lerp(new Color(tone, tone, tone), c * (tone / Mathf.Max(.02f, l)), .4f);
                    bool seam = dx < joint || dy < joint;
                    if (seam) col *= .55f;
                    col.a = 1f;
                    albedo[y * TexSize + x] = col; height[y * TexSize + x] = seam ? 0f : 1f;
                }
            return (albedo, height, .8f);
        });

        // ---------------------------------------------------------------- limestone ashlar

        // Courses 0.6 m tall, blocks 1.2 m long in running bond (four courses and two blocks a tile): each block a touch lighter
        // or warmer than its neighbours, with a fine fossil-and-grain mottle, and thin V-cut joints that catch a shadow.
        static (Texture2D albedo, Texture2D normal) AshlarTextures() => Generated("Ashlar", () =>
        {
            var albedo = new Color[TexSize * TexSize]; var height = new float[TexSize * TexSize];
            const int courses = 4, blocks = 2;
            float jointHalf = 2.2f / TexSize;   // about 5 mm
            for (int y = 0; y < TexSize; y++)
                for (int x = 0; x < TexSize; x++)
                {
                    float u = x / (float)TexSize, v = y / (float)TexSize;
                    int course = Mathf.FloorToInt(v * courses);
                    float cu = u * blocks + (course % 2) * .5f;
                    int block = Mathf.FloorToInt(cu);
                    float fu = cu - block, fv = v * courses - course;
                    // Distance to the nearest joint, in tile units.
                    float dJoint = Mathf.Min(Mathf.Min(fu, 1 - fu) / blocks, Mathf.Min(fv, 1 - fv) / courses);
                    float groove = Mathf.Clamp01(1f - dJoint / jointHalf);
                    float grain = Fbm(u, v, 16, 5, 11) - .5f;
                    float speck = Fbm(u, v, 96, 2, 23);
                    float tint = (Hash(block % blocks, course, 5) - .5f) * .07f;
                    float warm = (Hash(block % blocks, course, 9) - .5f) * .04f;
                    // Edges of each block weather a little darker (the arrises).
                    float edge = Mathf.Clamp01(1f - dJoint / (jointHalf * 6f)) * .05f;
                    float b = .93f + tint + grain * .07f - edge - (speck > .82f ? .05f : 0f);
                    b = Mathf.Lerp(b, .7f, groove * .8f);
                    albedo[y * TexSize + x] = new Color(b + warm, b, b - warm * .6f);
                    height[y * TexSize + x] = -groove * 1.4f + grain * .25f + speck * .05f;
                }
            return (albedo, height, 2.2f);
        });

        // ---------------------------------------------------------------- roof slate

        // Courses of slates 0.2 m to the weather (twelve a tile), 0.3 m wide (eight a row), each row half a slate along: each
        // slate a slightly different blue-grey, thicker at its tail, with a shadow under its edge and a hairline between slates.
        static (Texture2D albedo, Texture2D normal) SlateTextures() => Generated("Slate", () =>
        {
            var albedo = new Color[TexSize * TexSize]; var height = new float[TexSize * TexSize];
            const int courses = 12, perRow = 8;
            for (int y = 0; y < TexSize; y++)
                for (int x = 0; x < TexSize; x++)
                {
                    float u = x / (float)TexSize, v = y / (float)TexSize;
                    // v runs up the slope: the tail (bottom edge) of each course is at its low v.
                    int course = Mathf.FloorToInt(v * courses);
                    float fv = v * courses - course;
                    float cu = u * perRow + (course % 2) * .5f;
                    int slate = Mathf.FloorToInt(cu);
                    float fu = cu - slate;
                    float gap = Mathf.Clamp01(1f - Mathf.Min(fu, 1 - fu) * TexSize / perRow / 2f);
                    float shade = (Hash(slate % perRow, course, 31) - .5f) * .16f;
                    float hue = (Hash(slate % perRow, course, 37) - .5f) * .05f;
                    float grain = Fbm(u, v, 24, 4, 41) - .5f;
                    // Thicker toward the tail; the tail edge throws a dark line on the course below.
                    float under = Mathf.Clamp01(1f - fv / .07f);
                    float b = .55f + shade + grain * .08f - under * .22f - gap * .3f;
                    albedo[y * TexSize + x] = new Color(b - hue * .5f, b, b + hue + .03f);
                    height[y * TexSize + x] = (1f - fv) * .6f - gap * .5f + grain * .12f;
                }
            return (albedo, height, 3f);
        });

        // ---------------------------------------------------------------- the Walk of Fame

        static (Texture2D terrazzo, Texture2D star) TerrazzoTextures()
        {
            var tz = Generated("TerrazzoV2", () =>
            {
                var albedo = new Color[TexSize * TexSize];
                for (int i = 0; i < albedo.Length; i++) albedo[i] = TerrazzoAt(i % TexSize, i / TexSize);
                return (albedo, null, 0f);
            });
            // The star square: 1 m (the whole texture), a coral-pink terrazzo star edged in brass, a brass medallion in the
            // middle, on black terrazzo with a brass strip round the square.
            var st = Generated("StarV2", () =>
            {
                var albedo = new Color[TexSize * TexSize];
                var pink = new Color(.93f, .5f, .55f); var brassC = new Color(.86f, .66f, .33f);
                for (int y = 0; y < TexSize; y++)
                    for (int x = 0; x < TexSize; x++)
                    {
                        float u = x / (float)TexSize - .5f, v = y / (float)TexSize - .5f;
                        var c = TerrazzoAt(x, y);
                        float edge = Mathf.Max(Mathf.Abs(u), Mathf.Abs(v));
                        if (edge > .485f) c = brassC * (.85f + Hash(x, y, 3) * .15f);
                        float d = StarDistance(new Vector2(u, -v) * 2.2f);
                        if (d < 0f) c = pink * (.9f + Hash(x, y, 7) * .14f) + (Hash(x, y, 13) > .97f ? new Color(.12f, .12f, .12f) : Color.clear);
                        if (Mathf.Abs(d) < .012f) c = brassC;
                        float r = new Vector2(u, v).magnitude;
                        if (r < .085f) c = brassC * (r < .07f ? .92f : .75f);
                        albedo[y * TexSize + x] = c;
                    }
                return (albedo, null, 0f);
            });
            return (tz.albedo, st.albedo);
        }

        static Color TerrazzoAt(int x, int y)
        {
            float u = x / (float)TexSize, v = y / (float)TexSize;
            // Polished charcoal with a soft cloud in it, and fine, low-contrast chips (the first draw's big bright chips read as
            // gravel from standing height).
            float baseTone = .1f + (Fbm(u, v, 8, 3, 51) - .5f) * .035f;
            var c = new Color(baseTone, baseTone, baseTone * 1.04f);
            // Chips: a cell grid with one chip of random size and colour in most cells.
            const int cells = 260;
            float cx = u * cells, cy = v * cells; int ix = Mathf.FloorToInt(cx), iy = Mathf.FloorToInt(cy);
            for (int oy = -1; oy <= 1; oy++)
                for (int ox = -1; ox <= 1; ox++)
                {
                    int gx = ((ix + ox) % cells + cells) % cells, gy = ((iy + oy) % cells + cells) % cells;
                    float px = ix + ox + Hash(gx, gy, 61), py = iy + oy + Hash(gx, gy, 67);
                    float size = .1f + Hash(gx, gy, 71) * .3f;
                    if (new Vector2(cx - px, cy - py).sqrMagnitude > size * size) continue;
                    float kind = Hash(gx, gy, 73);
                    if (kind < .38f) c = new Color(.5f, .5f, .49f) * (.85f + Hash(gx, gy, 79) * .2f);
                    else if (kind < .7f) c = new Color(.22f, .22f, .23f);
                    else if (kind < .75f) c = new Color(.6f, .48f, .28f);
                }
            return c;
        }

        /// <summary>Signed distance (negative inside) to a five-pointed star of outer radius 1, point up.</summary>
        static float StarDistance(Vector2 p)
        {
            const float outer = 1f, inner = .4f;
            float a = Mathf.Atan2(p.x, p.y);   // 0 at the top point
            float seg = Mathf.PI * 2f / 5f;
            float m = Mathf.Repeat(a + seg * .5f, seg) - seg * .5f;   // -seg/2..seg/2 about a point
            var q = new Vector2(Mathf.Sin(Mathf.Abs(m)), Mathf.Cos(m)) * p.magnitude;
            // The edge from the point (0, outer) to the inner corner at half a segment.
            var tip = new Vector2(0, outer); var corner = new Vector2(Mathf.Sin(seg * .5f), Mathf.Cos(seg * .5f)) * inner;
            var e = corner - tip; var w = q - tip;
            float t = Mathf.Clamp01(Vector2.Dot(w, e) / e.sqrMagnitude);
            float dist = (w - e * t).magnitude;
            float side = e.x * w.y - e.y * w.x;
            return side > 0 ? dist * .45f : -dist * .45f;
        }
    }
}
#endif
