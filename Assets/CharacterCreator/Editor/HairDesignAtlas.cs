using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace SlopCreator.Characters.Editor
{
    /// <summary>
    /// Generates Characters/Shared/Textures/Skin_HairDesigns.png: a 2x2 crisp anti-aliased SDF mask atlas
    /// of shaved barbershop fade designs placed on the side of the head by <c>SlopCreator/Skin</c>:
    /// <list type="bullet">
    /// <item>(0,0) id 1 = <c>one_line</c>: single crisp angled barbershop razor slit</item>
    /// <item>(1,0) id 2 = <c>two_lines</c>: twin parallel angled slits (classic Detroit fade lines)</item>
    /// <item>(0,1) id 3 = <c>lightning</c>: sharp zigzag lightning bolt</item>
    /// <item>(1,1) id 4 = <c>swoosh</c>: sleek tapered curved arc sweeping back behind the temple</item>
    /// </list>
    /// </summary>
    static class HairDesignAtlas
    {
        const int Size = 512;
        const int Cell = Size / 2;

        public const string AssetPath = CharacterImportPostprocessor.Root + "Shared/Textures/Skin_HairDesigns.png";

        public static Texture2D Build()
        {
            var dir = Path.GetDirectoryName(AssetPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);

            var px = new Color32[Size * Size];
            for (int y = 0; y < Size; y++)
            {
                int cy = y / Cell; // 0 = bottom row (ids 1, 2), 1 = top row (ids 3, 4)
                float v = (y % Cell + 0.5f) / Cell;
                for (int x = 0; x < Size; x++)
                {
                    int cx = x / Cell;
                    float u = (x % Cell + 0.5f) / Cell;
                    int id = cy * 2 + cx + 1;
                    float mask = EvalDesign(id, u, v);
                    byte b = (byte)Mathf.RoundToInt(Mathf.Clamp01(mask) * 255f);
                    px[y * Size + x] = new Color32(b, b, b, 255);
                }
            }

            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false, true);
            tex.SetPixels32(px);
            var png = tex.EncodeToPNG();
            UnityEngine.Object.DestroyImmediate(tex);
            if (!File.Exists(AssetPath) || !File.ReadAllBytes(AssetPath).AsSpan().SequenceEqual(png))
            {
                File.WriteAllBytes(AssetPath, png);
                AssetDatabase.ImportAsset(AssetPath, ImportAssetOptions.ForceUpdate);
                Debug.Log("[SlopCreator] wrote shaved fade design atlas: " + AssetPath);
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(AssetPath);
        }

        static float EvalDesign(int id, float u, float v)
        {
            var p = new Vector2(u, v);
            float aa = 0.016f;
            switch (id)
            {
                case 1: // one_line: single crisp angled razor slit, subtly tapered at ends
                {
                    float d = TaperedSegment(p, new Vector2(0.24f, 0.72f), new Vector2(0.76f, 0.28f), 0.036f, 0.014f);
                    return SmoothEdge(d, aa);
                }
                case 2: // two_lines: classic twin parallel angled razor slits (second slightly shorter)
                {
                    float d1 = TaperedSegment(p, new Vector2(0.18f, 0.76f), new Vector2(0.72f, 0.28f), 0.032f, 0.012f);
                    float d2 = TaperedSegment(p, new Vector2(0.32f, 0.80f), new Vector2(0.82f, 0.36f), 0.028f, 0.010f);
                    return SmoothEdge(Mathf.Min(d1, d2), aa);
                }
                case 3: // lightning: crisp 3-segment zigzag bolt
                {
                    float d1 = TaperedSegment(p, new Vector2(0.20f, 0.82f), new Vector2(0.56f, 0.54f), 0.032f, 0.026f);
                    float d2 = TaperedSegment(p, new Vector2(0.56f, 0.54f), new Vector2(0.38f, 0.50f), 0.028f, 0.028f);
                    float d3 = TaperedSegment(p, new Vector2(0.38f, 0.50f), new Vector2(0.80f, 0.18f), 0.030f, 0.010f);
                    return SmoothEdge(Mathf.Min(d1, Mathf.Min(d2, d3)), aa);
                }
                case 4: // swoosh: sleek curved swept arc (quadratic Bezier sampled closely)
                {
                    var a = new Vector2(0.14f, 0.64f);
                    var b = new Vector2(0.36f, 0.24f);
                    var c = new Vector2(0.88f, 0.58f);
                    float best = float.MaxValue;
                    const int steps = 28;
                    Vector2 prev = a;
                    for (int i = 1; i <= steps; i++)
                    {
                        float t = i / (float)steps;
                        float u1 = 1f - t;
                        var cur = u1 * u1 * a + 2f * u1 * t * b + t * t * c;
                        // thick at the lower belly, razor-fine taper to both tips
                        float w0 = Mathf.Lerp(0.010f, 0.042f, Mathf.Sin((i - 1) / (float)steps * Mathf.PI));
                        float w1 = Mathf.Lerp(0.010f, 0.042f, Mathf.Sin(t * Mathf.PI));
                        best = Mathf.Min(best, TaperedSegment(p, prev, cur, 0.5f * (w0 + w1), 0.5f * (w0 + w1)));
                        prev = cur;
                    }
                    return SmoothEdge(best, aa);
                }
                default:
                    return 0f;
            }
        }

        static float TaperedSegment(Vector2 p, Vector2 a, Vector2 b, float rMid, float rEnd)
        {
            Vector2 pa = p - a, ba = b - a;
            float h = Mathf.Clamp01(Vector2.Dot(pa, ba) / Mathf.Max(Vector2.Dot(ba, ba), 1e-6f));
            float r = Mathf.Lerp(rEnd, rMid, Mathf.Sin(h * Mathf.PI));
            return (pa - ba * h).magnitude - r;
        }

        static float SmoothEdge(float sdf, float aa)
        {
            float t = Mathf.Clamp01((-sdf + aa) / (2f * aa));
            return t * t * (3f - 2f * t);
        }
    }
}
