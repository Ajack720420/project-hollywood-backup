#if UNITY_EDITOR
using System;
using System.IO;
using ProjectHollywood.Editor.FreakwoodHills;
using UnityEditor;
using UnityEngine;

namespace ProjectHollywood.Editor.CristalLake
{
    // Upright trunks and horizontal logs use the existing natural bark PBR set. The older drawing helpers retain
    // the shared periodic noise used by canvas and other generated surface patterns.
    public static partial class CristalLakeBuilder
    {
        // Reuse the project's natural bark PBR set. The former procedural fissures read as black painted outlines.
        static Material NaturalPineBark() => NaturalBarkMaterial("PineBark", new Color(.9f, .88f, .84f));

        static Material NaturalBarkMaterial(string materialName, Color tint)
        {
            Texture2D Map(string name) => AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/_Project/DetroitTreeQuality/Textures/Bark_" + name + ".png")
                ?? throw new InvalidOperationException("Missing natural bark map " + name);
            var m = Mat(materialName, tint, 1f, 0f, Map("BaseColor"), Map("NormalGL"));
            // Geo's trunk UVs are in world metres / 2: one repeat per 1.25 metres, roughly 8-15 cm bark plates.
            m.SetTextureScale("_BaseMap", new Vector2(1.6f, 1.6f));
            m.SetTextureScale("_MainTex", new Vector2(1.6f, 1.6f));
            m.SetFloat("_BumpScale", .45f);
            m.SetTexture("_MetallicGlossMap", Map("MetallicSmoothness")); m.EnableKeyword("_METALLICSPECGLOSSMAP");
            m.SetFloat("_SmoothnessTextureChannel", 0); m.DisableKeyword("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A");
            m.SetTexture("_OcclusionMap", Map("Occlusion")); m.SetFloat("_OcclusionStrength", .35f); m.EnableKeyword("_OCCLUSIONMAP");
            EditorUtility.SetDirty(m);
            return m;
        }

        const int BarkSize = 512;
        static float[] barkHeight; static Color[] barkAlbedo;

        /// <summary>Tileable value noise: <paramref name="fx"/> x <paramref name="fy"/> lattice cells across the tile, smoothed.</summary>
        static float PNoise(float u, float v, int fx, int fy, int seed)
        {
            float x = u * fx, y = v * fy; int ix = Mathf.FloorToInt(x), iy = Mathf.FloorToInt(y);
            float tx = x - ix, ty = y - iy; tx = tx * tx * (3f - 2f * tx); ty = ty * ty * (3f - 2f * ty);
            float H(int a, int b) => Hash(((a % fx) + fx) % fx, ((b % fy) + fy) % fy, seed);
            float lo = Mathf.Lerp(H(ix, iy), H(ix + 1, iy), tx), hi = Mathf.Lerp(H(ix, iy + 1), H(ix + 1, iy + 1), tx);
            return Mathf.Lerp(lo, hi, ty);
        }

        // (v3, 2026-11-09, user: the bark "looks off". The v2 plates were Voronoi cells, rounded and outlined all round like a giraffe
        // or cobbles. Pine bark is long ridges split by deep fissures that wander up the trunk, merge and fork: drawn here as
        // the contour of a noise stretched up the trunk, its distance made even by the noise's gradient so every fissure is the
        // same width, a second shallower set of splits, rough faces grey with redder patches. Prototyped in numpy first.)
        static void DrawBark()
        {
            if (barkHeight != null) return;
            const int n = BarkSize;
            var n1 = new float[n * n]; var n2 = new float[n * n]; var wus = new float[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = x / (float)n, v = y / (float)n;
                    float wu = u + (PNoise(u, v, 4, 5, 1) - .5f) * .04f + (PNoise(u, v, 11, 14, 2) - .5f) * .018f;
                    int i = y * n + x; wus[i] = wu;
                    n1[i] = PNoise(wu, v, 12, 2, 3) * .6f + PNoise(wu, v, 24, 4, 13) * .4f;
                    n2[i] = PNoise(wu, v, 30, 6, 4);
                }
            // Pixels from the contour n = .5 (the fissure's centre line): |n - .5| over the gradient's length, wrapping at the edges.
            float Dist(float[] f, int x, int y)
            {
                float gx = (f[y * n + (x + 1) % n] - f[y * n + (x + n - 1) % n]) * .5f, gy = (f[((y + 1) % n) * n + x] - f[((y + n - 1) % n) * n + x]) * .5f;
                return Mathf.Abs(f[y * n + x] - .5f) / (Mathf.Sqrt(gx * gx + gy * gy) + 1e-6f);
            }
            barkHeight = new float[n * n]; barkAlbedo = new Color[n * n];
            var dark = new Color(.02f, .018f, .016f); var grey = new Color(.26f, .22f, .19f); var red = new Color(.36f, .24f, .17f);
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    int i = y * n + x; float u = x / (float)n, v = y / (float)n;
                    float r1 = Mathf.Clamp01((Dist(n1, x, y) - 2f) / 16f), main = r1 * r1 * (3f - 2f * r1);
                    float r2 = Mathf.Clamp01((Dist(n2, x, y) - 1f) / 6f), split = 1f - .45f * (1f - r2 * r2 * (3f - 2f * r2));
                    float ridge = main * split;
                    float rough = PNoise(u, v, 60, 36, 8) * .5f + PNoise(u, v, 130, 80, 9) * .3f + PNoise(u, v, 260, 160, 10) * .2f;
                    float fibre = PNoise(u, v, 220, 16, 7) - .5f;
                    barkHeight[i] = ridge * (.65f + .35f * rough) + fibre * .03f;
                    float warm = Mathf.Clamp01((PNoise(wus[i], v, 18, 8, 11) - .5f) * 3f) * .8f;
                    var face = Color.Lerp(grey, red, warm) * (.55f + .7f * rough) * (.85f + .2f * (fibre + .5f));
                    var c = Color.Lerp(dark, face, ridge) * .75f;
                    barkAlbedo[i] = new Color(Mathf.Pow(Mathf.Clamp01(c.r), 1f / 2.2f), Mathf.Pow(Mathf.Clamp01(c.g), 1f / 2.2f), Mathf.Pow(Mathf.Clamp01(c.b), 1f / 2.2f), 1f);
                }
        }

        static Color[] BarkAlbedoPixels() { DrawBark(); return barkAlbedo; }

        // Logs lying down (benches, woodpiles, fallen trunks and branches) take the bark turned a quarter: their UVs run along
        // the log, so the upright trunk bark put its plates across them in stripes.
        static Material logBark;
        static T[] Transposed<T>(T[] a) { const int n = BarkSize; var r = new T[n * n]; for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) r[y * n + x] = a[x * n + y]; return r; }
        static Color[] LogBarkAlbedoPixels() { DrawBark(); return Transposed(barkAlbedo); }
        static Color[] LogBarkNormalPixels() { DrawBark(); return NormalsFrom(Transposed(barkHeight)); }

        static Color[] BarkNormalPixels() { DrawBark(); return NormalsFrom(barkHeight); }

        static Color[] NormalsFrom(float[] height)
        {
            const int n = BarkSize; const float k = 5f;
            float H(int x, int y) => height[((y % n + n) % n) * n + (x % n + n) % n];
            var px = new Color[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    var nrm = new Vector3((H(x - 1, y) - H(x + 1, y)) * k, (H(x, y - 1) - H(x, y + 1)) * k, 1f).normalized;
                    px[y * n + x] = new Color(nrm.x * .5f + .5f, nrm.y * .5f + .5f, nrm.z * .5f + .5f, 1f);
                }
            return px;
        }

        /// <summary>A tangent-space normal map drawn once into Generated/Textures and imported as a normal map.</summary>
        static Texture2D NormalSheet(string name, int w, int h, Func<Color[]> draw)
        {
            string path = Textures + "/CL_" + name + ".png";
            if (!File.Exists(path))
            {
                var tex = new Texture2D(w, h, TextureFormat.RGB24, false, true);
                tex.SetPixels(draw()); File.WriteAllBytes(path, tex.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(path);
            }
            if (AssetImporter.GetAtPath(path) is TextureImporter ti && (ti.textureType != TextureImporterType.NormalMap || ti.wrapMode != TextureWrapMode.Repeat || ti.anisoLevel != 4))
            {
                ti.textureType = TextureImporterType.NormalMap; ti.wrapMode = TextureWrapMode.Repeat; ti.mipmapEnabled = true; ti.anisoLevel = 4;
                ti.textureCompression = TextureImporterCompression.CompressedHQ; ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        /// <summary>A champagne flute: a clear foot and stem, the bowl full of champagne (the old ones were plain cylinders).</summary>
        static void Flute(GeoSet set, Vector3 foot)
        {
            set[Mat("CoupeGlass", new Color(.8f, .84f, .82f), .95f, .1f)].RLathe(foot, new[] { new Vector2(.03f, 0f), new Vector2(.026f, .005f), new Vector2(.005f, .011f), new Vector2(.005f, .088f) }, 8, false);
            set[Mat("Flute", new Color(.9f, .85f, .55f, .55f), .95f)].RLathe(foot + Vector3.up * .088f, new[] { new Vector2(.006f, 0f), new Vector2(.019f, .012f), new Vector2(.024f, .07f), new Vector2(.026f, .14f) }, 8, true);
        }
    }
}
#endif
