using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace SlopCreator.Characters
{
    /// <summary>
    /// Where a worn chain really ends up against the clothes, measured on the posed meshes as they are drawn (independent of
    /// <see cref="NecklaceFit"/>'s own solve). For every stretch of the chain (48 bins along it, like NecklaceFit) a link is "buried" when
    /// a ray from its vertices out along the skin's normal hits the top within 3.5 cm (the cloth lies over it), and its "gap" is how far
    /// the stretch's lowest point floats above the first surface under it (cloth or skin). Front = the stretch seen on the chest
    /// (within 1/6 of the chain's length of the pendant), sides = collarbones and neck sides, back = the nape (a hood may cover it).
    /// Used by the play mode tests and Editor NecklaceFitReport.
    /// </summary>
    public static class NecklaceCheck
    {
        public const int Bins = 48;
        const float UpReach = 0.035f, DownReach = 0.05f, BoxPad = 0.07f;
        const int PerBin = 48;

        public sealed class Result
        {
            public string chain = "";
            public int front, frontBuried, sides, sidesBuried, back, backBuried;
            public int pendant, pendantBuried; // sampled pendant vertices
            public float frontGap, sideGap;    // largest gap (metres) under a front / side stretch
            public float pendantTipGap = float.PositiveInfinity;
            public float pendantGap = float.PositiveInfinity;   // closest the pendant comes to the surface under it (2026-12-01)
            public readonly List<int> buried = new List<int>();

            public float FrontBuriedShare => front == 0 ? 0f : frontBuried / (float)front;
            public float SidesBuriedShare => sides == 0 ? 0f : sidesBuried / (float)sides;
            public float PendantBuriedShare => pendant == 0 ? 0f : pendantBuried / (float)pendant;

            public override string ToString()
            {
                var sb = new StringBuilder();
                sb.Append($"{chain}: buried front {frontBuried}/{front}, sides {sidesBuried}/{sides}, back {backBuried}/{back}, ");
                sb.Append($"pendant {PendantBuriedShare:P0}; gap front {frontGap * 1000f:F1} mm, sides {sideGap * 1000f:F1} mm, pendant tip {pendantTipGap * 1000f:F1} mm, pendant closest {pendantGap * 1000f:F1} mm");
                if (buried.Count > 0) sb.Append("; buried bins " + string.Join(",", buried));
                return sb.ToString();
            }
        }

        static int Bin(Vector2 fit) => fit.y < 0.5f ? Mathf.FloorToInt(Mathf.Repeat(fit.x, 1f) * Bins) % Bins : fit.y < 1.5f ? Bins : -1;

        /// <summary>One result per worn chain (empty when none is worn).</summary>
        public static List<Result> Measure(GameObject character)
        {
            var results = new List<Result>();
            if (!character.TryGetComponent<CharacterParts>(out var parts)) return results;
            var tops = new List<SkinnedMeshRenderer>();
            tops.AddRange(parts.Get(CharacterOutfit.PartSlot(ClothingSlot.Top)));
            tops.AddRange(parts.Get(CharacterOutfit.PartSlot(ClothingSlot.Outerwear)));
            tops.RemoveAll(r => r == null || !r.enabled);
            var body = BodyBind.BodyRenderer(character);
            foreach (var chain in parts.Get(CharacterOutfit.PartSlot(ClothingSlot.Neck)))
                if (chain != null && chain.enabled) results.Add(MeasureChain(chain, tops, body));
            return results;
        }

        static Result MeasureChain(SkinnedMeshRenderer chain, List<SkinnedMeshRenderer> tops, SkinnedMeshRenderer body)
        {
            var res = new Result { chain = chain.name };
            var mesh = chain.sharedMesh;
            if (mesh == null || !mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord1)) return res;
            var fit = new List<Vector2>();
            mesh.GetUVs(1, fit);

            // posed chain, and again with every lift shape raised a little: the difference is the outward (skin normal) direction
            var p0 = Baked(chain, out _);
            var lifts = new List<int>();
            for (int s = 0; s < mesh.blendShapeCount; s++)
                if (CharacterBlendshapes.CleanName(mesh.GetBlendShapeName(s)).StartsWith(NecklaceFit.Prefix, System.StringComparison.Ordinal))
                    lifts.Add(s);
            var old = new float[lifts.Count];
            for (int i = 0; i < lifts.Count; i++)
            {
                old[i] = chain.GetBlendShapeWeight(lifts[i]);
                chain.SetBlendShapeWeight(lifts[i], old[i] + 25f);
            }
            var p1 = Baked(chain, out _);
            for (int i = 0; i < lifts.Count; i++) chain.SetBlendShapeWeight(lifts[i], old[i]);
            if (p0.Length == 0 || fit.Count != p0.Length || p1.Length != p0.Length) return res; // an empty or odd chain mesh: nothing to measure

            // a few vertices per bin
            var byBin = new List<int>[Bins + 1];
            for (int b = 0; b <= Bins; b++) byBin[b] = new List<int>();
            for (int i = 0; i < p0.Length; i++)
            {
                int b = Bin(fit[i]);
                if (b >= 0) byBin[b].Add(i);
            }
            var box = new Bounds(p0[0], Vector3.zero);
            foreach (var p in p0) box.Encapsulate(p);
            box.Expand(BoxPad);

            var cloth = new List<Vector3>();
            foreach (var top in tops) Triangles(top, box, cloth);
            var under = new List<Vector3>(cloth);
            if (body != null) Triangles(body, box, under);

            // Stones on the crossbar dominate the pendant's vertex count.
            // Sample the tip separately to catch a plate tilted off the chest.
            float bottom = float.MaxValue;
            foreach (int i in byBin[Bins]) bottom = Mathf.Min(bottom, p0[i].y);
            for (int j = 0; j < byBin[Bins].Count; j += Mathf.Max(1, byBin[Bins].Count / 400))
            {
                int i = byBin[Bins][j];
                var dirIn = p0[i] - p1[i];
                if (dirIn.sqrMagnitude < 1e-12f) continue;
                float g = Hit(p0[i], dirIn.normalized, DownReach, under);
                if (g < float.MaxValue) res.pendantGap = Mathf.Min(res.pendantGap, g);
            }
            foreach (int i in byBin[Bins])
            {
                if (p0[i].y > bottom + 0.003f) continue;
                var inward = (p0[i] - p1[i]).normalized;
                float gap = Hit(p0[i], inward, DownReach, under);
                if (gap < float.MaxValue) res.pendantTipGap = Mathf.Min(res.pendantTipGap, gap);
            }
            for (int b = 0; b <= Bins; b++)
            {
                var list = byBin[b];
                if (list.Count == 0) continue;
                int step = Mathf.Max(1, list.Count / PerBin);
                int hits = 0, n = 0;
                float lowest = float.MaxValue;
                for (int j = 0; j < list.Count; j += step)
                {
                    int i = list[j];
                    var dir = p1[i] - p0[i];
                    if (dir.sqrMagnitude < 1e-12f) continue;
                    dir.Normalize();
                    n++;
                    if (Hit(p0[i] + dir * 0.0003f, dir, UpReach, cloth) < float.MaxValue) hits++;
                    if (b < Bins) lowest = Mathf.Min(lowest, Hit(p0[i], -dir, DownReach, under));
                }
                if (n == 0) continue;
                if (b == Bins)
                {
                    res.pendant = n;
                    res.pendantBuried = hits;
                    continue;
                }
                bool isBuried = hits * 2 > n;
                float t = (b + 0.5f) / Bins;
                float fromFront = Mathf.Min(t, 1f - t);
                float gap = lowest < float.MaxValue ? lowest : 0f;
                if (fromFront < 1f / 6f)
                {
                    res.front++;
                    if (isBuried) res.frontBuried++;
                    res.frontGap = Mathf.Max(res.frontGap, gap);
                }
                else if (fromFront < 1f / 3f)
                {
                    res.sides++;
                    if (isBuried) res.sidesBuried++;
                    res.sideGap = Mathf.Max(res.sideGap, gap);
                }
                else
                {
                    res.back++;
                    if (isBuried) res.backBuried++;
                }
                if (isBuried) res.buried.Add(b);
            }
            return res;
        }

        static Vector3[] Baked(SkinnedMeshRenderer r, out int[] tris)
        {
            var m = new Mesh();
            r.BakeMesh(m, true);
            var v = m.vertices;
            tris = m.triangles;
            var w = r.transform.localToWorldMatrix;
            for (int i = 0; i < v.Length; i++) v[i] = w.MultiplyPoint3x4(v[i]);
            Object.DestroyImmediate(m);
            return v;
        }

        /// <summary>World-space triangles (3 points each) of the renderer as drawn now that touch the box.</summary>
        static void Triangles(SkinnedMeshRenderer r, Bounds box, List<Vector3> into)
        {
            var v = Baked(r, out var tris);
            for (int t = 0; t + 2 < tris.Length; t += 3)
            {
                var a = v[tris[t]];
                var b = v[tris[t + 1]];
                var c = v[tris[t + 2]];
                if (!box.Contains(a) && !box.Contains(b) && !box.Contains(c)) continue;
                into.Add(a);
                into.Add(b);
                into.Add(c);
            }
        }

        /// <summary>Distance along the ray to the nearest triangle (either side) within reach, or float.MaxValue.</summary>
        static float Hit(Vector3 o, Vector3 d, float reach, List<Vector3> tris)
        {
            float best = float.MaxValue;
            for (int t = 0; t + 2 < tris.Count; t += 3)
            {
                var a = tris[t];
                var e1 = tris[t + 1] - a;
                var e2 = tris[t + 2] - a;
                var p = Vector3.Cross(d, e2);
                float det = Vector3.Dot(e1, p);
                if (Mathf.Abs(det) < 1e-12f) continue;
                float inv = 1f / det;
                var s = o - a;
                float u = Vector3.Dot(s, p) * inv;
                if (u < 0f || u > 1f) continue;
                var q = Vector3.Cross(s, e1);
                float w = Vector3.Dot(d, q) * inv;
                if (w < 0f || u + w > 1f) continue;
                float dist = Vector3.Dot(e2, q) * inv;
                if (dist > 0f && dist < reach && dist < best) best = dist;
            }
            return best;
        }
    }
}
