using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace SlopCreator.Characters.Editor
{
    /// <summary>
    /// Writes Characters/&lt;Body&gt;/Textures/Skin_Zones.png, the clothing zone of every skin texel (R = (zone + 1) * 16, 0 = never hidden),
    /// worked out from the bind pose by BodyZones. The skin shader reads it per vertex to leave out what clothing covers.
    /// G = the texel's detail scale x <see cref="DensityStep"/>: how many times more skin one UV unit covers in its UV island than on the
    /// face. GoE gives the face ~2.7x the texels per centimetre of the body (face ~780 mm per UV unit, torso, arms and legs ~2090), so pores,
    /// skin lines and tone breakup tiled in UV space came out 2.7x coarser on the body: smooth clay next to a detailed face. The skin
    /// shader multiplies its tiled detail by this scale. One value per island (its median), so a pattern is never stretched inside one.
    /// </summary>
    static class BodyZoneMask
    {
        const int Size = 1024, Pad = 6, Step = 16;
        /// <summary>Detail scale 1 = G 64 (up to 4x fits); SkinInput.hlsl DetailScale reads it back.</summary>
        public const float DensityStep = 64f;

        public static string PathFor(string characterFolder) => characterFolder + "Textures/Skin_Zones.png";

        static SkinnedMeshRenderer Body(string fbxPath) =>
            BodyBind.BodyRenderer(AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath));

        static bool IsSkin(SkinnedMeshRenderer body, int submesh) =>
            submesh < body.sharedMaterials.Length && body.sharedMaterials[submesh] != null && body.sharedMaterials[submesh].name.StartsWith("M_Skin");

        public static Texture2D Build(string fbxPath, string pngPath)
        {
            var body = Body(fbxPath);
            if (body == null) throw new Exception($"BodyZoneMask: {fbxPath} has no Body mesh");
            var bind = BodyBind.Of(body);
            var zones = new BodyZones(bind);
            var mesh = body.sharedMesh;
            var uv = mesh.uv;
            var pos = bind.Vertices;
            var px = new byte[Size * Size];
            var scale = new byte[Size * Size];
            var done = new bool[Size * Size];
            var skinTris = Enumerable.Range(0, mesh.subMeshCount).Where(s => IsSkin(body, s)).SelectMany(s => mesh.GetTriangles(s)).ToArray();
            var detail = DetailScales(pos, uv, skinTris, out _);
            for (int t = 0; t < skinTris.Length; t += 3)
                Raster(zones, pos, uv, skinTris[t], skinTris[t + 1], skinTris[t + 2], (byte)Mathf.Clamp(Mathf.RoundToInt(detail[t / 3] * DensityStep), 1, 255), px, scale, done);
            Grow(px, scale, done);

            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false, true);
            tex.SetPixels32(px.Select((v, i) => new Color32(v, scale[i], v, 255)).ToArray());
            var png = tex.EncodeToPNG();
            UnityEngine.Object.DestroyImmediate(tex);
            if (!File.Exists(pngPath) || !File.ReadAllBytes(pngPath).AsSpan().SequenceEqual(png))
            {
                File.WriteAllBytes(pngPath, png);
                AssetDatabase.ImportAsset(pngPath, ImportAssetOptions.ForceUpdate);
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(pngPath);
        }

        static byte Encode(BodyZone z) => (byte)(z == BodyZone.None ? 0 : (BodyZones.Index(z) + 1) * Step);

        /// <summary>Detail scale per triangle: the UV island's median mm per UV unit over the face's. Islands = triangles joined through
        /// shared vertices (the import splits vertices at UV seams). The face is the densest island holding at least 2% of the skin
        /// (smaller dense islands, like the groin's, would set the scale by a scrap). Also gives the island medians, largest first.</summary>
        public static float[] DetailScales(Vector3[] pos, Vector2[] uv, int[] tris, out List<(float area, float mmPerUv)> islands)
        {
            int n = tris.Length / 3;
            var parent = Enumerable.Range(0, pos.Length).ToArray();
            int Find(int i) { while (parent[i] != i) i = parent[i] = parent[parent[i]]; return i; }
            for (int t = 0; t < tris.Length; t += 3)
            {
                parent[Find(tris[t + 1])] = Find(tris[t]);
                parent[Find(tris[t + 2])] = Find(tris[t]);
            }
            var area = new float[n];
            var density = new float[n];
            var byIsland = new Dictionary<int, List<int>>();
            for (int k = 0; k < n; k++)
            {
                int a = tris[3 * k], b = tris[3 * k + 1], c = tris[3 * k + 2];
                area[k] = Vector3.Cross(pos[b] - pos[a], pos[c] - pos[a]).magnitude * 0.5f;
                float uvArea = Mathf.Abs((uv[b].x - uv[a].x) * (uv[c].y - uv[a].y) - (uv[b].y - uv[a].y) * (uv[c].x - uv[a].x)) * 0.5f;
                density[k] = uvArea > 1e-12f ? Mathf.Sqrt(area[k] / uvArea) * 1000f : 0f;
                int root = Find(a);
                if (!byIsland.TryGetValue(root, out var list)) byIsland[root] = list = new List<int>();
                list.Add(k);
            }
            float total = area.Sum();
            var median = new Dictionary<int, float>();
            foreach (var kv in byIsland)
            {
                var sorted = kv.Value.Where(k => density[k] > 0f).OrderBy(k => density[k]).ToList();
                float half = sorted.Sum(k => area[k]) * 0.5f, run = 0f;
                median[kv.Key] = sorted.Count == 0 ? 0f : density[sorted.Last()];
                foreach (int k in sorted)
                    if ((run += area[k]) >= half) { median[kv.Key] = density[k]; break; }
            }
            islands = byIsland.Select(kv => (kv.Value.Sum(k => area[k]), median[kv.Key])).OrderByDescending(x => x.Item1).ToList();
            var big = byIsland.Where(kv => kv.Value.Sum(k => area[k]) >= 0.02f * total && median[kv.Key] > 0f).Select(kv => median[kv.Key]).ToList();
            float face = big.Count > 0 ? big.Min() : 1f;
            var scales = new float[n];
            foreach (var kv in byIsland)
                foreach (int k in kv.Value)
                    scales[k] = Mathf.Max(1f, median[kv.Key] / face);
            return scales;
        }

        static void Raster(BodyZones zones, Vector3[] pos, Vector2[] uv, int a, int b, int c, byte scale, byte[] px, byte[] scaleMap, bool[] done)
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
                    px[i] = Encode(zones.At(pos[a] * wa + pos[b] * wb + pos[c] * wc));
                    scaleMap[i] = scale;
                    done[i] = true;
                }
        }

        static void Grow(byte[] px, byte[] scale, bool[] done)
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
                        for (int k = 0; k < 4; k++)
                        {
                            int xx = x + (k == 0 ? 1 : k == 1 ? -1 : 0), yy = y + (k == 2 ? 1 : k == 3 ? -1 : 0);
                            if (xx < 0 || yy < 0 || xx >= Size || yy >= Size || !done[yy * Size + xx]) continue;
                            px[i] = px[yy * Size + xx];
                            scale[i] = scale[yy * Size + xx];
                            next[i] = true;
                            break;
                        }
                    }
                Array.Copy(next, done, done.Length);
            }
        }

        /// <summary>Validation: every zone exists on the body and is about as big on the left as on the right, and the head and hands
        /// are never in one. Null = fine.</summary>
        public static string Check(string fbxPath, string pngPath, out string summary)
        {
            summary = "";
            var body = Body(fbxPath);
            if (body == null) return "no Body mesh";
            if (!File.Exists(pngPath)) return "Skin_Zones.png missing";
            var bind = BodyBind.Of(body);
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
            tex.LoadImage(File.ReadAllBytes(pngPath));
            var px = tex.GetPixels32();
            int w = tex.width, h = tex.height;
            UnityEngine.Object.DestroyImmediate(tex);
            var uv = body.sharedMesh.uv;
            var pos = bind.Vertices;
            var left = new int[BodyZones.All.Length];
            var right = new int[BodyZones.All.Length];
            float headY = bind.Bone("Head").y, handX = bind.Bone("RightHand").x;
            int wrong = 0;
            var skin = Enumerable.Range(0, body.sharedMesh.subMeshCount).Where(s => IsSkin(body, s))
                .SelectMany(s => body.sharedMesh.GetTriangles(s)).Distinct();
            foreach (int i in skin)
            {
                int x = Mathf.Clamp((int)(uv[i].x * w), 0, w - 1), y = Mathf.Clamp((int)(uv[i].y * h), 0, h - 1);
                int zone = Mathf.RoundToInt(px[y * w + x].r / (float)Step) - 1;
                if (zone < 0) continue;
                // past the wrist only the hand's own zone (gloves, 2026-11-27); the head never
                bool pastWrist = Mathf.Abs(pos[i].x) > handX + 0.01f;
                if (zone >= left.Length || pos[i].y > headY + 0.01f ||
                    (pastWrist && BodyZones.All[zone] != BodyZone.Hands) || (!pastWrist && BodyZones.All[zone] == BodyZone.Hands)) { wrong++; continue; }
                if (pos[i].x > 0f) right[zone]++; else left[zone]++;
            }
            summary = string.Join(", ", BodyZones.All.Select((z, i) => $"{z} {left[i] + right[i]}"));
            for (int i = 0; i < left.Length; i++)
                if (left[i] + right[i] == 0) return $"zone {BodyZones.All[i]} is empty";
                else if (Mathf.Min(left[i], right[i]) < 0.7f * Mathf.Max(left[i], right[i])) return $"zone {BodyZones.All[i]} is lopsided ({left[i]} left, {right[i]} right)";
            if (wrong > 0) return $"{wrong} head or hand vertices are in a zone";

            // detail scale (G): 1 on the face, the body's islands about as many times coarser in UV as they really are
            float ScaleAt(Vector3 p) // a skin point of the bind pose -> the scale stored under the nearest skin vertex
            {
                int best = -1;
                float d = float.MaxValue;
                foreach (int i in Enumerable.Range(0, body.sharedMesh.subMeshCount).Where(s => IsSkin(body, s)).SelectMany(s => body.sharedMesh.GetTriangles(s)))
                {
                    float e = (pos[i] - p).sqrMagnitude;
                    if (e < d) { d = e; best = i; }
                }
                int x = Mathf.Clamp((int)(uv[best].x * w), 0, w - 1), y = Mathf.Clamp((int)(uv[best].y * h), 0, h - 1);
                return px[y * w + x].g / DensityStep;
            }
            var head = bind.Bone("Head");
            float faceScale = ScaleAt(head + new Vector3(0.035f, 0.07f, 0.11f)); // in front of the cheek
            float chest = ScaleAt(bind.Bone("Chest") + new Vector3(0.08f, 0.0f, 0.12f));
            float thigh = ScaleAt(bind.Bone("RightUpperLeg") + new Vector3(0.02f, -0.15f, 0.09f));
            summary += $"; detail scale face {faceScale:0.00}, chest {chest:0.00}, thigh {thigh:0.00}";
            if (Mathf.Abs(faceScale - 1f) > 0.03f) return $"detail scale on the face is {faceScale:0.00} (must be 1: the face look was tuned at 1)";
            if (chest < 2f || thigh < 2f) return $"detail scale on the body is {chest:0.00} / {thigh:0.00} (expected ~2.7: GoE's body has ~2.7x fewer texels per cm)";
            return null;
        }
    }
}
