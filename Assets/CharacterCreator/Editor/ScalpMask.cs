using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace SlopCreator.Characters.Editor
{
    /// <summary>
    /// Writes Characters/&lt;Body&gt;/Textures/Skin_MaskS.png, head-space scalp geometry coordinates rasterized from
    /// the bind pose (like <see cref="UnderwearMask"/>, zero Blender dependency, continuous across UV seams):
    /// <list type="bullet">
    /// <item>R = signed head X in [-0.12, +0.12] m (+ = character's right, - = character's left; 0.5 = midline)</item>
    /// <item>G = height above eye centre in [-0.10, +0.16] m (0 = 10 cm below eye, 1 = 16 cm above eye)</item>
    /// <item>B = symmetric azimuth around head axis in [0, 1] (0 = front midline, 0.5 = ear, 1 = back nape)</item>
    /// <item>A = signed head Z depth from skull centre in [-0.13, +0.13] m (+ = front/forehead, - = back/occiput)</item>
    /// </list>
    /// Drives per-azimuth fade shapes (even / drop / burst / temp taper), crisp squared temple line-ups,
    /// razor hard parts, 720 swirl waves, and shaved fade designs in <c>SlopCreator/Skin</c>.
    /// </summary>
    static class ScalpMask
    {
        const int Size = 1024;
        const int Pad = 6;
        const float HalfX = 0.12f;
        const float MinY = -0.10f, SpanY = 0.26f;
        const float HalfZ = 0.13f;

        public static string PathFor(string characterFolder) => characterFolder + "Textures/Skin_MaskS.png";

        static SkinnedMeshRenderer Body(string fbxPath) =>
            BodyBind.BodyRenderer(AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath));

        static bool IsSkin(SkinnedMeshRenderer body, int submesh) =>
            submesh < body.sharedMaterials.Length && body.sharedMaterials[submesh] != null &&
            body.sharedMaterials[submesh].name.StartsWith("M_Skin", StringComparison.Ordinal);

        readonly struct HeadFrame
        {
            public readonly float eyeY, midZ, neckY;

            public HeadFrame(BodyBind bind)
            {
                float headY = bind.Bone("Head").y;
                neckY = bind.Has("Neck") ? bind.Bone("Neck").y : headY - 0.08f;
                eyeY = bind.Has("LeftEye") && bind.Has("RightEye")
                    ? 0.5f * (bind.Bone("LeftEye").y + bind.Bone("RightEye").y)
                    : headY + 0.060f;
                float minZ = float.MaxValue, maxZ = float.MinValue;
                foreach (var p in bind.Vertices)
                {
                    if (p.y > eyeY && Mathf.Abs(p.x) < 0.14f)
                    {
                        if (p.z < minZ) minZ = p.z;
                        if (p.z > maxZ) maxZ = p.z;
                    }
                }
                midZ = minZ < maxZ ? 0.5f * (minZ + maxZ) : bind.Bone("Head").z;
            }

            public Color32 Sample(Vector3 p)
            {
                if (p.y < neckY - 0.04f) return new Color32(128, 0, 0, 128);
                float sx = Mathf.Clamp01(0.5f + p.x / (2f * HalfX));
                float sy = Mathf.Clamp01((p.y - eyeY - MinY) / SpanY);
                float dz = p.z - midZ;
                float az = Mathf.Atan2(Mathf.Abs(p.x), dz) / Mathf.PI; // 0 = front (+Z), 0.5 = ear (+-X), 1 = back (-Z)
                float sz = Mathf.Clamp01(0.5f + dz / (2f * HalfZ));
                return new Color32(
                    (byte)Mathf.RoundToInt(sx * 255f),
                    (byte)Mathf.RoundToInt(sy * 255f),
                    (byte)Mathf.RoundToInt(Mathf.Clamp01(az) * 255f),
                    (byte)Mathf.RoundToInt(sz * 255f));
            }
        }

        public static Texture2D Build(string fbxPath, string pngPath)
        {
            var body = Body(fbxPath);
            if (body == null) throw new Exception($"ScalpMask: {fbxPath} has no Body mesh");
            var mesh = body.sharedMesh;
            var bind = BodyBind.Of(body);
            var uv = mesh.uv;
            var frame = new HeadFrame(bind);

            var px = new Color32[Size * Size];
            var done = new bool[Size * Size];
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                if (!IsSkin(body, s)) continue;
                var tris = mesh.GetTriangles(s);
                for (int t = 0; t < tris.Length; t += 3)
                    Raster(frame, bind.Vertices, uv, tris[t], tris[t + 1], tris[t + 2], px, done);
            }
            Grow(px, done);

            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false, true);
            tex.SetPixels32(px);
            var png = tex.EncodeToPNG();
            UnityEngine.Object.DestroyImmediate(tex);
            if (!File.Exists(pngPath) || !File.ReadAllBytes(pngPath).AsSpan().SequenceEqual(png))
            {
                File.WriteAllBytes(pngPath, png);
                AssetDatabase.ImportAsset(pngPath, ImportAssetOptions.ForceUpdate);
                Debug.Log($"[SlopCreator] scalp geometry mask written: {pngPath} (eyeY {frame.eyeY:F3} m, midZ {frame.midZ:F3} m)");
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(pngPath);
        }

        static void Raster(HeadFrame frame, Vector3[] pos, Vector2[] uv, int a, int b, int c, Color32[] px, bool[] done)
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
                    int i = y * Size + x;
                    px[i] = frame.Sample(pos[a] * wa + pos[b] * wb + pos[c] * wc);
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
                                r += q.r; g += q.g; b += q.b; a += q.a; n++;
                            }
                        if (n == 0) continue;
                        px[i] = new Color32((byte)(r / n), (byte)(g / n), (byte)(b / n), (byte)(a / n));
                        next[i] = true;
                    }
                Array.Copy(next, done, done.Length);
            }
            for (int i = 0; i < px.Length; i++)
                if (!done[i]) px[i] = new Color32(128, 0, 0, 128);
        }

        /// <summary>Validation: checks forehead azimuth (~0), ear azimuth (~0.5) and nape azimuth (~1).</summary>
        public static string Check(string fbxPath, string pngPath, out string summary)
        {
            summary = "";
            if (!File.Exists(pngPath)) return "Skin_MaskS.png missing";
            var body = Body(fbxPath);
            if (body == null) return "no Body mesh";
            var bind = BodyBind.Of(body);
            var frame = new HeadFrame(bind);
            var uv = body.sharedMesh.uv;
            var pos = bind.Vertices;
            var skin = Enumerable.Range(0, body.sharedMesh.subMeshCount).Where(s => IsSkin(body, s))
                .SelectMany(s => body.sharedMesh.GetTriangles(s)).Distinct().ToArray();
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
            tex.LoadImage(File.ReadAllBytes(pngPath));
            Color At(Vector3 target)
            {
                int best = skin[0];
                float bd = float.MaxValue;
                foreach (int i in skin)
                {
                    float d = (pos[i] - target).sqrMagnitude;
                    if (d < bd) { bd = d; best = i; }
                }
                return tex.GetPixelBilinear(uv[best].x, uv[best].y);
            }
            var front = At(new Vector3(0f, frame.eyeY + 0.065f, frame.midZ + 0.12f));
            var side = At(new Vector3(-0.09f, frame.eyeY + 0.035f, frame.midZ));
            var back = At(new Vector3(0f, frame.eyeY + 0.01f, frame.midZ - 0.12f));
            UnityEngine.Object.DestroyImmediate(tex);
            summary = $"az front={front.b:0.00} side={side.b:0.00} back={back.b:0.00}";
            if (front.b > 0.12f || side.b < 0.35f || side.b > 0.65f || back.b < 0.88f)
                return "scalp azimuth out of range (" + summary + ")";
            return null;
        }
    }
}
