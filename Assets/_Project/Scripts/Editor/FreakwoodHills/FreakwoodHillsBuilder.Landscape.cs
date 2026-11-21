#if UNITY_EDITOR
using UnityEngine;
using L = ProjectHollywood.Gameplay.FreakwoodHillsLayout;

namespace ProjectHollywood.Editor.FreakwoodHills
{
    // The hills' look, for one draw call on a phone: a colour map drawn once over the whole 920 m backdrop (summer-gold dry
    // grass, sage chaparral thick in the hollows and on the steep faces, watered green verges just past the hedge, pale fire
    // roads winding across the slopes, hollows shaded) and a tiled grass detail multiplied over it (URP Lit's detail map) so
    // the near slopes still have texture. The oaks and scrub dotted over the slopes are olive and sage, flattened canopies.
    public static partial class FreakwoodHillsBuilder
    {
        const float HillHalf = 460f;
        const int MacroSize = 1024;

        static Material HillMaterial()
        {
            var m = Mat("HillMacro", new Color(.84f, .86f, .76f), .1f, 0f, Sheet("HillMacro_v2", MacroSize, MacroSize, HillMacro, false));
            m.SetTexture("_DetailAlbedoMap", Sheet("HillDetail_v1", 512, 512, HillDetail, true));
            m.SetTextureScale("_DetailAlbedoMap", Vector2.one * (HillHalf * 2f / 6f));
            m.SetFloat("_DetailAlbedoMapScale", 1f);
            m.EnableKeyword("_DETAIL_MULX2");
            return m;
        }

        static Color[] HillMacro()
        {
            const int n = MacroSize; float step = HillHalf * 2f / n;
            var px = new Color[n * n]; var h = new float[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++) h[y * n + x] = HillHeight(-HillHalf + (x + .5f) * step, -HillHalf + (y + .5f) * step);
            float H(int x, int y) => h[Mathf.Clamp(y, 0, n - 1) * n + Mathf.Clamp(x, 0, n - 1)];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float wx = -HillHalf + (x + .5f) * step, wz = -HillHalf + (y + .5f) * step, hh = H(x, y);
                    float sx = (H(x + 2, y) - H(x - 2, y)) / (4f * step), sz = (H(x, y + 2) - H(x, y - 2)) / (4f * step);
                    float slope = Mathf.Sqrt(sx * sx + sz * sz);
                    // Positive in hollows and gullies, negative on ridges and spurs (per metre).
                    float hollow = (H(x + 6, y) + H(x - 6, y) + H(x, y + 6) + H(x, y - 6) - 4f * hh) / (36f * step * step);
                    float n1 = Mathf.PerlinNoise(wx * .011f + 5f, wz * .011f + 9f), n2 = Mathf.PerlinNoise(wx * .045f + 31f, wz * .045f + 17f);
                    float n3 = Mathf.PerlinNoise(wx * .17f + 3f, wz * .17f + 71f);
                    var straw = Color.Lerp(new Color(.72f, .58f, .36f), new Color(.54f, .42f, .25f), n2) * (.88f + .2f * n3);
                    var sage = Color.Lerp(new Color(.24f, .28f, .17f), new Color(.35f, .37f, .25f), n2) * (.85f + .25f * n3);
                    float scrub = Mathf.SmoothStep(0f, 1f, (n1 + slope * .8f + Mathf.Max(0f, hollow) * 12f - .42f) / .25f);
                    var c = Color.Lerp(straw, sage, scrub);
                    // Watered yards and verges just outside the hedge, giving way to the dry slopes.
                    float r = Mathf.Max(Mathf.Abs(wx), Mathf.Abs(wz));
                    float watered = (1f - Mathf.SmoothStep(0f, 1f, (r - L.Fence - 25f) / 45f)) * (1f - Mathf.SmoothStep(0f, 1f, (hh - 2f) / 10f));
                    c = Color.Lerp(c, Color.Lerp(new Color(.33f, .43f, .23f), new Color(.42f, .48f, .28f), n2), watered * .9f);
                    // Fire roads across the north slopes.
                    if (hh > 8f)
                        for (int k = 0; k < 2; k++)
                        {
                            float track = 150f + k * 85f + 22f * Mathf.Sin(wx * .018f + k * 1.9f) + 9f * Mathf.Sin(wx * .051f + k);
                            if (Mathf.Abs(wz - track) < .9f + n3 * .5f) c = Color.Lerp(c, new Color(.74f, .66f, .52f), .6f);
                        }
                    c *= 1f - Mathf.Clamp01(hollow * 6f) * .25f + Mathf.Clamp01(-hollow * 6f) * .06f;
                    c.a = 1f;
                    px[y * n + x] = c;
                }
            return px;
        }

        /// <summary>A copy of a photo texture with its colour turned down (0 grey .. 1 as shot), drawn once into Generated/Textures:
        /// the project's leaf and lawn photos are saturated enough that no tint can make them read as natural in full sun. A
        /// meanLuma above 0 also sets its average brightness (the plaster photo is a dingy tan that no tint can lift), and a
        /// contrast below 1 calms its blotches round that average.</summary>
        static Texture2D Desaturated(Texture source, string name, float saturation, float meanLuma = 0f, float contrast = 1f)
        {
            int size = Mathf.Clamp(source ? source.width : 1024, 256, 2048);
            return Sheet(name, size, size, () =>
            {
                var px = ReadPixels(source, size);
                float sum = 0f;
                for (int i = 0; i < px.Length; i++)
                {
                    float l = px[i].r * .3f + px[i].g * .59f + px[i].b * .11f;
                    sum += l;
                    px[i] = Color.Lerp(new Color(l, l, l), px[i], saturation); px[i].a = 1f;
                }
                if (meanLuma > 0f)
                {
                    float gain = meanLuma / Mathf.Max(.01f, sum / px.Length);
                    var middle = new Color(meanLuma, meanLuma, meanLuma);
                    for (int i = 0; i < px.Length; i++) { px[i] = Color.Lerp(middle, px[i] * gain, contrast); px[i].a = 1f; }
                }
                return px;
            }, true);
        }

        static Color[] ReadPixels(Texture source, int size)
        {
            var rt = RenderTexture.GetTemporary(size, size, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Graphics.Blit(source, rt);
            var active = RenderTexture.active; RenderTexture.active = rt;
            var read = new Texture2D(size, size, TextureFormat.RGB24, false); read.ReadPixels(new Rect(0, 0, size, size), 0, 0); read.Apply();
            RenderTexture.active = active; RenderTexture.ReleaseTemporary(rt);
            var px = read.GetPixels(); Object.DestroyImmediate(read);
            return px;
        }

        /// <summary>Grey around the middle (the detail multiplies x2): fine blades and clumps, tiling.</summary>
        static Color[] HillDetail()
        {
            const int n = 512; var px = new Color[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = x / (float)n, v = y / (float)n;
                    float clumps = Fbm(u, v, 6, 3, 401) - .5f, blades = Fbm(u * 3f % 1f, v, 48, 2, 409) - .5f, speck = Hash(x, y, 413) - .5f;
                    float g = .5f + clumps * .28f + blades * .22f + speck * .06f;
                    px[y * n + x] = new Color(g, g, g * .97f);
                }
            return px;
        }

        /// <summary>The oaks and scrub on the slopes: dark olive canopies in clusters, smaller sage mounds between.</summary>
        static void HillClumps(Transform root)
        {
            var leaves = Tex(ExtTex + "Foliage001", "_Color");
            // Keep HillOak/HillSage matte without coarse normal map on low-poly slope domes so grazing sunset sky does not form mauve rings.
            var oak = Mat("HillOak", new Color(.23f, .27f, .15f), .03f, 0f, leaves, null);
            var sage = Mat("HillSage", new Color(.33f, .36f, .23f), .03f, 0f, leaves, null);
            var clumps = new GeoSet(8f);
            for (int i = 0; i < 1600; i++)
            {
                float a = Rand(-Mathf.PI, Mathf.PI), r = Rand(95f, 340f);
                var p = new Vector3(Mathf.Sin(a) * r, 0, Mathf.Cos(a) * r);
                if (Mathf.Max(Mathf.Abs(p.x), Mathf.Abs(p.z)) < L.Fence + 12f) continue;
                p.y = HillHeight(p.x, p.z);
                if (p.y < 3f) continue;
                if (Mathf.Abs(p.x - SignCentre.x) < 58f && p.z > SignCentre.z - 45f && p.z < SignCentre.z + 10f) continue;   // the sign's face
                float cluster = Mathf.PerlinNoise(p.x * .02f + 70f, p.z * .02f + 11f);
                if (cluster < .38f) continue;
                bool isOak = cluster > .52f;
                float s = isOak ? Rand(3.5f, 7f) : Rand(1.6f, 3.2f);
                // Sink clump base to the lowest surrounding slope point so downhill rims embed in hillside instead of hovering.
                float rx = s * .8f, rz = s * .7f;
                float minY = Mathf.Min(
                    Mathf.Min(HillHeight(p.x - rx, p.z), HillHeight(p.x + rx, p.z)),
                    Mathf.Min(HillHeight(p.x, p.z - rz), HillHeight(p.x, p.z + rz)));
                float drop = Mathf.Max(0f, p.y - minY);
                float sy = s * (isOak ? .56f : .46f) + drop * .55f;
                var centre = p + Vector3.up * (s * .14f - drop * .45f);
                clumps[isOak ? oak : sage].Blob(centre, new Vector3(s, sy, s * .85f), 4, 7);
            }
            Emit(clumps, root, "Hill scrub", UnityEngine.Rendering.ShadowCastingMode.Off, false);
        }
    }
}
#endif
