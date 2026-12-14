using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace SlopCreator.Characters.Editor
{
    /// <summary>
    /// Builds Characters/&lt;Body&gt;/Textures/Skin_MaskU.png, the default underwear until clothing is chosen. Every texel holds distances worked
    /// out on the bind pose, so the edges are clean lines at any distance and the skin shader can draw hems from them, and the briefs always
    /// reach under the crotch. (The per-vertex fields baked into Skin_MaskB/C stair-step along the triangles, and the women's one stopped
    /// above the crotch.) R = leg openings, G = top (women): 0.5 = the edge, 1 = 12 mm inside, 0 = 12 mm outside. A = waistband, the same with
    /// 36 mm. B = direction round the hips (its cosine: 1 front, 0 back).
    /// <para>The waistband is kept apart because body sliders drag the skin up and down (BodyHeavy pulls the belly 2.6 cm down and the hips up):
    /// a line fixed to the skin turns into an uneven band there. <see cref="WaistShapes"/> measures how far each body shape moves the skin at
    /// the waist, all the way round, and the shader moves the waistband back by that curve (CharacterAppearance.ApplyWaist).</para>
    /// Uncompressed at 1024: distances are smooth, and block compression would ripple the edges. Only rewritten when the result changes.
    /// </summary>
    static class UnderwearMask
    {
        public const float RangeMm = 12f, WaistRangeMm = 36f;

        /// <summary>The skin's movement the waistband does not follow: 1 = level on every body, 0 = glued to the skin. A little stays, so it
        /// still dips softly under a belly.</summary>
        const float Level = 0.70f;

        const int Size = 1024;
        const int Pad = 6; // texels grown past the UV islands, so seams never bleed skin through the fabric

        sealed class Shape
        {
            public bool female;
            public float hipY, hipX, crotchY, chestY, upperChestY, midZ;

            public float WaistY => hipY + (female ? 0.065f : 0.075f);

            static float Smooth(float a, float b, float v)
            {
                float t = Mathf.Clamp01((v - a) / (b - a));
                return t * t * (3f - 2f * t);
            }

            /// <summary>Metres below the waistband's edge (negative = above it, bare skin).</summary>
            public float Waist(Vector3 p) => WaistY - p.y;

            /// <summary>Metres inside the leg openings (negative = on the bare leg).</summary>
            public float Legs(Vector3 p)
            {
                float u = p.y - hipY, ax = Mathf.Abs(p.x);
                // a narrow gusset under the crotch, then up and out to the side seam; fuller over the seat
                float floor = crotchY - hipY;
                float gusset = female ? 0.030f : 0.036f;
                float start = floor + (female ? 0.004f : 0.002f), side = female ? 0.02f : 0f, sideX = hipX + 0.08f;
                float line;
                if (ax < gusset)
                {
                    float k = ax / gusset;
                    line = Mathf.Lerp(floor - 0.014f, start, k * k);
                }
                else
                {
                    float seat = Smooth(0.03f, -0.05f, p.z);
                    float t = Mathf.Clamp01((ax - gusset) / (sideX - gusset));
                    line = Mathf.Lerp(start, side, Mathf.Pow(t, Mathf.Lerp(female ? 1.05f : 1.2f, female ? 1.7f : 1.5f, seat)));
                }
                return (u - line) * 0.75f;
            }

            /// <summary>Metres inside the bandeau top (women).</summary>
            public float Top(Vector3 p)
            {
                if (!female) return -1f;
                float ax = Mathf.Abs(p.x);
                float low = chestY - 0.005f;
                float highFront = upperChestY - 0.035f + 0.02f * Smooth(0f, 0.08f, ax); // a soft dip in the middle
                float high = Mathf.Lerp(low + 0.075f, highFront, Smooth(-0.04f, 0.05f, p.z));
                return Mathf.Min(p.y - low, high - p.y);
            }

            /// <summary>Cosine of the direction round the hips: 1 in front, 0 at the sides, -1 behind.</summary>
            public float Direction(Vector3 p)
            {
                float z = p.z - midZ, r = Mathf.Sqrt(p.x * p.x + z * z);
                return r > 1e-5f ? z / r : 0f;
            }
        }

        static byte Encode(float metres, float rangeMm) => (byte)Mathf.RoundToInt(Mathf.Clamp01(0.5f + metres * 1000f / (2f * rangeMm)) * 255f);

        static SkinnedMeshRenderer Body(string fbxPath) => BodyBind.BodyRenderer(AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath));

        static bool IsSkin(SkinnedMeshRenderer body, int submesh) =>
            submesh < body.sharedMaterials.Length && body.sharedMaterials[submesh] != null && body.sharedMaterials[submesh].name.StartsWith("M_Skin");

        static int[] SkinVertices(SkinnedMeshRenderer body) =>
            Enumerable.Range(0, body.sharedMesh.subMeshCount).Where(s => IsSkin(body, s)).SelectMany(s => body.sharedMesh.GetTriangles(s)).Distinct().ToArray();

        static Shape ShapeOf(BodyBind bind, bool female)
        {
            var hip = bind.Bone("LeftUpperLeg");
            var s = new Shape
            {
                female = female, hipY = hip.y, hipX = Mathf.Abs(hip.x), chestY = bind.Bone("Chest").y, upperChestY = bind.Bone("UpperChest").y,
            };
            // lowest point of the body's middle between the legs
            s.crotchY = bind.Vertices.Where(p => Mathf.Abs(p.x) < 0.006f && p.y < s.hipY && p.y > s.hipY - 0.2f).Min(p => p.y);
            var ring = bind.Vertices.Where(p => Mathf.Abs(p.y - s.WaistY) < 0.015f && Mathf.Abs(p.x) < 0.03f).ToList();
            s.midZ = (ring.Min(p => p.z) + ring.Max(p => p.z)) * 0.5f;
            return s;
        }

        // ------------------------------------------------------------------ mask

        /// <summary>Writes the mask of one body next to its other skin maps (and imports it) when it changed.</summary>
        public static void Build(string fbxPath, string pngPath, bool female)
        {
            var body = Body(fbxPath);
            if (body == null) throw new Exception($"UnderwearMask: {fbxPath} has no Body mesh");
            var mesh = body.sharedMesh;
            var bind = BodyBind.Of(body);
            var uv = mesh.uv;
            var shape = ShapeOf(bind, female);

            var px = new Color32[Size * Size];
            var done = new bool[Size * Size];
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                if (!IsSkin(body, s)) continue;
                var tris = mesh.GetTriangles(s);
                for (int t = 0; t < tris.Length; t += 3)
                    Raster(shape, bind.Vertices, uv, tris[t], tris[t + 1], tris[t + 2], px, done);
            }
            Grow(px, done);

            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false, true);
            tex.SetPixels32(px);
            var png = tex.EncodeToPNG();
            UnityEngine.Object.DestroyImmediate(tex);
            if (File.Exists(pngPath) && File.ReadAllBytes(pngPath).AsSpan().SequenceEqual(png)) return;
            File.WriteAllBytes(pngPath, png);
            AssetDatabase.ImportAsset(pngPath, ImportAssetOptions.ForceUpdate);
            Debug.Log($"[SlopCreator] underwear mask written: {pngPath} (crotch {shape.crotchY:F3} m, hips {shape.hipY:F3} m)");
        }

        static void Raster(Shape shape, Vector3[] pos, Vector2[] uv, int a, int b, int c, Color32[] px, bool[] done)
        {
            Vector2 ua = uv[a] * Size, ub = uv[b] * Size, uc = uv[c] * Size;
            float area = (ub.x - ua.x) * (uc.y - ua.y) - (ub.y - ua.y) * (uc.x - ua.x);
            if (Mathf.Abs(area) < 1e-6f) return;
            int x0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(ua.x, ub.x, uc.x))), x1 = Mathf.Min(Size - 1, Mathf.CeilToInt(Mathf.Max(ua.x, ub.x, uc.x)));
            int y0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(ua.y, ub.y, uc.y))), y1 = Mathf.Min(Size - 1, Mathf.CeilToInt(Mathf.Max(ua.y, ub.y, uc.y)));
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    float qx = x + 0.5f - ua.x, qy = y + 0.5f - ua.y;
                    float wb = (qx * (uc.y - ua.y) - qy * (uc.x - ua.x)) / area;
                    float wc = ((ub.x - ua.x) * qy - (ub.y - ua.y) * qx) / area;
                    float wa = 1f - wb - wc;
                    if (wa < -0.001f || wb < -0.001f || wc < -0.001f) continue;
                    var p = pos[a] * wa + pos[b] * wb + pos[c] * wc;
                    int i = y * Size + x;
                    px[i] = new Color32(Encode(shape.Legs(p), RangeMm), Encode(shape.Top(p), RangeMm),
                        (byte)Mathf.RoundToInt((shape.Direction(p) * 0.5f + 0.5f) * 255f), Encode(shape.Waist(p), WaistRangeMm));
                    done[i] = true;
                }
        }

        static void Grow(Color32[] px, bool[] done)
        {
            var next = new bool[done.Length];
            for (int pass = 0; pass < Pad; pass++)
            {
                Array.Copy(done, next, done.Length);
                for (int y = 0; y < Size; y++)
                    for (int x = 0; x < Size; x++)
                    {
                        int i = y * Size + x;
                        if (done[i]) continue;
                        int r = 0, g = 0, b = 0, a = 0, n = 0;
                        for (int dy = -1; dy <= 1; dy++)
                            for (int dx = -1; dx <= 1; dx++)
                            {
                                int xx = x + dx, yy = y + dy;
                                if (xx < 0 || yy < 0 || xx >= Size || yy >= Size || !done[yy * Size + xx]) continue;
                                var q = px[yy * Size + xx];
                                r += q.r;
                                g += q.g;
                                b += q.b;
                                a += q.a;
                                n++;
                            }
                        if (n == 0) continue;
                        px[i] = new Color32((byte)(r / n), (byte)(g / n), (byte)(b / n), (byte)(a / n));
                        next[i] = true;
                    }
                Array.Copy(next, done, done.Length);
            }
            for (int i = 0; i < px.Length; i++)
                if (!done[i]) px[i] = new Color32(0, 0, 128, 0);
        }

        // ------------------------------------------------------------------ waistband against the body sliders

        /// <summary>How far each Body* shape (at 1) moves the skin at the waist up or down, as the curve that moves the waistband back: a
        /// polynomial of the direction round the hips, fitted to the skin that ends up at waist height (millimetres, + = up the skin).</summary>
        public static CharacterAppearance.WaistShape[] WaistShapes(string fbxPath, bool female, StringBuilder log = null)
        {
            var body = Body(fbxPath);
            var bind = BodyBind.Of(body);
            var mesh = body.sharedMesh;
            var shape = ShapeOf(bind, female);
            var skin = SkinVertices(body);
            var pos = bind.Vertices;
            var found = new List<CharacterAppearance.WaistShape>();
            var dv = new Vector3[mesh.vertexCount];
            for (int s = 0; s < mesh.blendShapeCount; s++)
            {
                string name = CharacterBlendshapes.CleanName(mesh.GetBlendShapeName(s));
                if (!name.StartsWith("Body", StringComparison.Ordinal)) continue;
                int frame = mesh.GetBlendShapeFrameCount(s) - 1;
                float scale = 100f / Mathf.Max(1e-3f, mesh.GetBlendShapeFrameWeight(s, frame));
                mesh.GetBlendShapeFrameVertices(s, frame, dv, null, null);
                var samples = new List<(float c, float mm, float w)>();
                foreach (int i in skin)
                {
                    float y = pos[i].y, dy = bind.meshToBody.MultiplyVector(dv[i]).y * scale;
                    if (Mathf.Abs(y - shape.WaistY) > 0.09f || Mathf.Abs(pos[i].x) > 0.3f) continue;
                    float off = (y + dy - shape.WaistY) / 0.014f; // the skin that is at waist height once the shape is on
                    float w = Mathf.Exp(-off * off);
                    if (w > 0.02f) samples.Add((shape.Direction(pos[i]), -dy * 1000f, w));
                }
                if (samples.Count < 24 || samples.Max(q => Mathf.Abs(q.mm)) < 0.6f) continue;
                var k = Fit(samples);
                float Curve(float c) => k[0] + c * (k[1] + c * (k[2] + c * (k[3] + c * (k[4] + c * k[5]))));
                float rms = Mathf.Sqrt(samples.Sum(q => q.w * (q.mm - Curve(q.c)) * (q.mm - Curve(q.c))) / samples.Sum(q => q.w));
                log?.AppendLine($"    {name}: skin at the waist moves {-samples.Max(q => q.mm):0.0}..{-samples.Min(q => q.mm):0.0} mm, curve within {rms:0.0} mm");
                for (int i = 0; i < k.Length; i++) k[i] *= Level;
                found.Add(new CharacterAppearance.WaistShape { shape = name, a = new Vector4(k[0], k[1], k[2], k[3]), b = new Vector2(k[4], k[5]) });
            }
            return found.ToArray();
        }

        /// <summary>Weighted least squares, polynomial of degree 5.</summary>
        static float[] Fit(List<(float c, float mm, float w)> samples)
        {
            const int n = 6;
            var m = new double[n, n + 1];
            foreach (var (c, mm, w) in samples)
            {
                var p = new double[n];
                p[0] = 1;
                for (int i = 1; i < n; i++) p[i] = p[i - 1] * c;
                for (int i = 0; i < n; i++)
                {
                    for (int j = 0; j < n; j++) m[i, j] += w * p[i] * p[j];
                    m[i, n] += w * p[i] * mm;
                }
            }
            for (int i = 0; i < n; i++) m[i, i] += 1e-3 * samples.Count; // a touch of damping: no swings where there are few vertices
            for (int i = 0; i < n; i++)
            {
                int best = Enumerable.Range(i, n - i).OrderByDescending(r => Math.Abs(m[r, i])).First();
                if (best != i)
                    for (int j = 0; j <= n; j++) (m[i, j], m[best, j]) = (m[best, j], m[i, j]);
                for (int r = 0; r < n; r++)
                {
                    if (r == i) continue;
                    double f = m[r, i] / m[i, i];
                    for (int j = i; j <= n; j++) m[r, j] -= f * m[i, j];
                }
            }
            return Enumerable.Range(0, n).Select(i => (float)(m[i, n] / m[i, i])).ToArray();
        }

        // ------------------------------------------------------------------ validation

        /// <summary>Reads the written mask at every vertex under the crotch. Null = all covered, otherwise what is wrong.</summary>
        public static string Check(string fbxPath, string pngPath, bool female)
        {
            if (!File.Exists(pngPath)) return "Skin_MaskU.png missing";
            var body = Body(fbxPath);
            if (body == null) return "no Body mesh";
            var bind = BodyBind.Of(body);
            var uv = body.sharedMesh.uv;
            var shape = ShapeOf(bind, female);
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
            tex.LoadImage(File.ReadAllBytes(pngPath));
            int bare = 0, all = 0;
            foreach (int i in SkinVertices(body))
            {
                var p = bind.Vertices[i];
                if (Mathf.Abs(p.x) > 0.012f || p.y > shape.crotchY + 0.04f || p.y < shape.crotchY - 0.001f) continue;
                all++;
                var t = tex.GetPixelBilinear(uv[i].x, uv[i].y);
                if (t.r < 0.5f || t.a < 0.5f) bare++;
            }
            UnityEngine.Object.DestroyImmediate(tex);
            return all == 0 ? "no crotch vertices found" : bare > 0 ? $"{bare} of {all} crotch vertices bare" : null;
        }

        /// <summary>How level the waistband runs on a body shape (validation report): the height of the skin the waistband's edge lies on, all
        /// the way round, in millimetres (the middle 90%: single vertices in skin folds do not count).</summary>
        public static float WaistUnevenMm(string fbxPath, bool female, CharacterAppearance.WaistShape[] curves, params (string shape, float value)[] shapes)
        {
            var body = Body(fbxPath);
            var bind = BodyBind.Of(body);
            var mesh = body.sharedMesh;
            var s = ShapeOf(bind, female);
            var moved = new Vector3[mesh.vertexCount];
            var dv = new Vector3[mesh.vertexCount];
            Vector4 a = Vector4.zero;
            Vector2 b = Vector2.zero;
            for (int i = 0; i < mesh.blendShapeCount; i++)
            {
                string name = CharacterBlendshapes.CleanName(mesh.GetBlendShapeName(i));
                foreach (var (shape, value) in shapes)
                {
                    if (name != shape) continue;
                    int frame = mesh.GetBlendShapeFrameCount(i) - 1;
                    mesh.GetBlendShapeFrameVertices(i, frame, dv, null, null);
                    float k = value * 100f / Mathf.Max(1e-3f, mesh.GetBlendShapeFrameWeight(i, frame));
                    for (int v = 0; v < dv.Length; v++) moved[v] += dv[v] * k;
                    foreach (var w in curves ?? Array.Empty<CharacterAppearance.WaistShape>())
                        if (w.shape == shape)
                        {
                            a += w.a * value;
                            b += w.b * value;
                        }
                }
            }
            var heights = new List<float>();
            foreach (int i in SkinVertices(body))
            {
                var p = bind.Vertices[i];
                if (Mathf.Abs(p.x) > 0.3f) continue;
                float c = s.Direction(p);
                float edge = s.Waist(p) * 1000f + a.x + c * (a.y + c * (a.z + c * (a.w + c * (b.x + c * b.y))));
                if (Mathf.Abs(edge) > 6f) continue; // the waistband's edge runs past here (within 6 mm; its own height is taken out below)
                heights.Add((p.y + bind.meshToBody.MultiplyVector(moved[i]).y) * 1000f + edge);
            }
            if (heights.Count < 8) return -1f;
            heights.Sort();
            return heights[(int)(heights.Count * 0.95f)] - heights[(int)(heights.Count * 0.05f)];
        }
    }
}
