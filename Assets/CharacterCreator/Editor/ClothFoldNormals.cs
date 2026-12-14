using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace SlopCreator.Characters.Editor
{
    /// <summary>
    /// Garment normals where the cloth folds back on itself at the armholes (2026-12-03 / 04; the drafted tops' dark notches at the
    /// top of the armhole seams in the body sheet's back views, work/cloth_fix/STATUS.md).
    /// The drafted sleeve's first strip (armhole loop -> first sleeve ring, garment_patterns.draft_tee) doubles back under the yoke
    /// over the top of the armhole: on the man's tee in the bind pose, on the woman's under BodyBodybuilderSize / Details, and in the
    /// heavy armpit. One vertex then carries faces facing opposite ways (150-180 deg apart), and an angle-weighted normal (Blender's
    /// at export, Unity's Calculate for the blend shapes) points out of the fold's edge, sideways or down, 60-130 deg off the cloth
    /// people see; every body shape added its own ~1-unit normal delta there.
    /// Here, at import, only BY THE ARMHOLES (see <see cref="Skeleton.ByTheArmhole"/>; never on the hood, see
    /// <see cref="HoodTrim.Channel"/>): (1) a point that folds in the bind pose gets the normal of the outer cloth: the area-weighted
    /// normal of the faces facing the same way as the whole fan's area-weighted normal (the larger side), unless that side faces INTO
    /// the body and the other side out of it (cosines with the direction from the nearest bone segment past -0.3 / +0.3, bone within
    /// 10 cm): then the other side's (on the man's Greedy tee under BodyBodybuilderSize + Details + their pair corrective 9 of 38 folded
    /// points at the armhole tops had the folded-under strip as the larger side, and the normals flipped between shapes); (2) EVERY
    /// point there, folded or not, gets as each blend-shape frame's normal delta the change of that same normal (computed on the shape's
    /// geometry, welded across UV splits) instead of Unity's. Replaced at the folding points alone (Unity's deltas one point away), the
    /// woman's Greedy tee, whose armholes fold only under the muscle shapes, got a darker line at the seam top; replaced at every point
    /// here it is as clean as with the whole Greedy tee replaced (the first version). Known and kept: the woman's Subprime and Al Sham
    /// tees get a small dark speck at the right seam top that the import doesn't have (24-62 px in a 720 x 900 view), the same either
    /// way; cause not found (work/cloth_fix/STATUS.md, try2_evidence.png).
    /// Under the arm one side of the fold is pressed against the body, so one normal serves everything people see. Collars, hoods and
    /// necklines fold where BOTH sides show (a collar's fall from outside, its stand from the front, inside the neck opening): one
    /// normal can't serve both, and Blender's out-of-the-edge normal draws that edge as a rounded roll, so they keep the import's
    /// normals and deltas, like everything away from the armholes (turned hems make their 180-deg turn over two 90-deg edges, never at
    /// one vertex).
    /// Tangent deltas stay Unity's (the cloth shader orthogonalizes the tangent against the normal).
    /// </summary>
    public static class ClothFoldNormals
    {
        /// <summary>Two faces of one vertex's fan more than 150 deg apart: the cloth folds back on itself at that vertex.</summary>
        const double FoldCos = -0.866;

        /// <summary>The direction from the nearest bone segment stands for "out of the body" only this close to the bone (m): the
        /// cloth over the shoulders, neck and arms lies 4-10 cm from it; farther out (a heavy torso's side, a bust) it doesn't.</summary>
        const double TrustBone = 0.10;

        /// <summary>A side counts as facing into / out of the body past these cosines with the bone's outward direction.</summary>
        const double FacingCos = 0.3;

        /// <summary>The armhole region, by the distance to the nearer upper-arm joint (bind pose, m): above the joint's height only the
        /// top of the armhole (its folds lie 4-10 cm from the joint; collars, stands and the neckline 13-22 cm), below it the armpit
        /// down the side (folds 14-23 cm from the joint on heavy bodies).</summary>
        const double AboveReach = 0.11, BelowReach = 0.25;

        /// <summary>Returns a one-line report, or null when the mesh has nothing to work on. <paramref name="bones"/> (the renderer's,
        /// with the mesh's bind poses) find the armholes and "out of the body" at the folds; without them nothing changes.</summary>
        public static string Apply(Mesh mesh, Transform[] bones)
        {
            if (mesh == null || mesh.vertexCount == 0) return null;
            var skel = Skeleton.Of(mesh, bones);
            if (skel == null) return $"{mesh.name}: no upper-arm, hips or neck bones with bind poses: left as imported";
            var V = mesh.vertices;
            int n = V.Length;
            var flips = new int[1];
            var tl = new List<int>();
            for (int s = 0; s < mesh.subMeshCount; s++) tl.AddRange(mesh.GetTriangles(s));
            var T = tl.ToArray();
            int nf = T.Length / 3;

            // weld the copies Unity split at UV seams (same position = same cloth point)
            var ids = new Dictionary<Vector3, int>(n);
            var weld = new int[n];
            for (int i = 0; i < n; i++)
            {
                if (!ids.TryGetValue(V[i], out int id)) { id = ids.Count; ids.Add(V[i], id); }
                weld[i] = id;
            }
            int m = ids.Count;
            var rep = new int[m];
            for (int i = n - 1; i >= 0; i--) rep[weld[i]] = i;
            var start = new int[m + 1];
            for (int f = 0; f < nf; f++)
            {
                int a = weld[T[3 * f]], b = weld[T[3 * f + 1]], c = weld[T[3 * f + 2]];
                if (a == b || b == c || a == c) continue;
                start[a + 1]++; start[b + 1]++; start[c + 1]++;
            }
            for (int g = 0; g < m; g++) start[g + 1] += start[g];
            var fan = new int[start[m]];
            var fill = (int[])start.Clone();
            for (int f = 0; f < nf; f++)
            {
                int a = weld[T[3 * f]], b = weld[T[3 * f + 1]], c = weld[T[3 * f + 2]];
                if (a == b || b == c || a == c) continue;
                fan[fill[a]++] = f; fan[fill[b]++] = f; fan[fill[c]++] = f;
            }

            // where: the armholes (bind pose), never the hood
            var hood = new bool[m];
            var tag = new List<Vector4>();
            mesh.GetUVs(HoodTrim.Channel, tag);
            if (tag.Count == n)
                for (int i = 0; i < n; i++)
                    if (tag[i].x > 0.5f) hood[weld[i]] = true;
            var region = new bool[m];
            int regionPoints = 0, hoodPoints = 0;
            for (int g = 0; g < m; g++)
            {
                if (hood[g]) { hoodPoints++; continue; }
                if (region[g] = skel.ByTheArmhole(V[rep[g]])) regionPoints++;
            }

            var cross = new double[3 * nf];
            var baseN = new double[3 * m];
            var fold = new bool[m];
            Side(V, T, nf, start, fan, m, cross, baseN, fold, rep, skel, region, flips);
            int baseFlips = flips[0];
            var foldAny = new bool[m];
            int foldOutside = 0;
            for (int g = 0; g < m; g++)
            {
                if (!fold[g]) continue;
                if (region[g]) foldAny[g] = true;
                else foldOutside++;
            }

            // (1) the bind pose: folded fans by the armholes take the outer side's normal
            var normals = mesh.normals;
            var tangents = mesh.tangents;
            int foldPoints = 0, fixedNormals = 0;
            for (int g = 0; g < m; g++) if (foldAny[g]) foldPoints++;
            for (int i = 0; i < n; i++)
            {
                int g = weld[i];
                if (!foldAny[g] || (baseN[3 * g] == 0 && baseN[3 * g + 1] == 0 && baseN[3 * g + 2] == 0)) continue;
                var nn = new Vector3((float)baseN[3 * g], (float)baseN[3 * g + 1], (float)baseN[3 * g + 2]);
                normals[i] = nn;
                fixedNormals++;
                if (tangents.Length == n)
                {
                    var t = tangents[i];
                    double d = t.x * nn.x + t.y * nn.y + t.z * nn.z;
                    double tx = t.x - d * nn.x, ty = t.y - d * nn.y, tz = t.z - d * nn.z;
                    double tlen = Math.Sqrt(tx * tx + ty * ty + tz * tz);
                    if (tlen > 1e-9) tangents[i] = new Vector4((float)(tx / tlen), (float)(ty / tlen), (float)(tz / tlen), t.w);
                }
            }
            if (fixedNormals > 0)
            {
                mesh.normals = normals;
                if (tangents.Length == n) mesh.tangents = tangents;
            }
            string where = $"{regionPoints} points by the armholes, {hoodPoints} hood points left alone";

            // (2) the blend shapes: at every point by the armholes, normal deltas = the change of the same normal on each shape's
            // geometry (the folds under any shape or pair mix are found on the way, for the report)
            int shapes = mesh.blendShapeCount;
            if (shapes == 0)
                return $"{mesh.name}: {where}; {foldPoints} fold there in the bind pose ({fixedNormals} normals set to the outer side, " +
                       $"{baseFlips} took the smaller side facing out of the body; {foldOutside} folded points elsewhere left), no blend shapes";
            var frames = new List<(string name, float weight, Vector3[] dv, Vector3[] dn, Vector3[] dt)>();
            for (int s = 0; s < shapes; s++)
            {
                string name = mesh.GetBlendShapeName(s);
                for (int k = 0; k < mesh.GetBlendShapeFrameCount(s); k++)
                {
                    var dv = new Vector3[n];
                    var dn = new Vector3[n];
                    var dt = new Vector3[n];
                    mesh.GetBlendShapeFrameVertices(s, k, dv, dn, dt);
                    frames.Add((name, mesh.GetBlendShapeFrameWeight(s, k), dv, dn, dt));
                }
            }
            // single-frame shapes by clean name, for the pair correctives
            var byName = new Dictionary<string, int>();
            for (int f = 0; f < frames.Count; f++)
            {
                var clean = CharacterBlendshapes.CleanName(frames[f].name);
                if (!byName.ContainsKey(clean)) byName.Add(clean, f);
            }
            var P = new Vector3[n];
            var sideCache = new Dictionary<int, double[]>();
            var scratchFold = new bool[m];
            double[] SideOf(params int[] parts)
            {
                for (int i = 0; i < n; i++)
                {
                    var p = V[i];
                    foreach (int f in parts) p += frames[f].dv[i];
                    P[i] = p;
                }
                var result = new double[3 * m];
                Side(P, T, nf, start, fan, m, cross, result, scratchFold, rep, skel, region, flips);
                for (int g = 0; g < m; g++)
                    if (scratchFold[g] && region[g]) foldAny[g] = true;
                return result;
            }
            double[] SideAlone(int f)
            {
                if (!sideCache.TryGetValue(f, out var s)) sideCache[f] = s = SideOf(f);
                return s;
            }

            // every frame's side normals first (that also finds the points that fold under some shape), then the deltas
            var sN = new double[frames.Count][];
            var minusA = new double[frames.Count][];
            var minusB = new double[frames.Count][];
            int pairs = 0;
            for (int f = 0; f < frames.Count; f++)
            {
                // A pair corrective (CharacterBlendshapes.PairPrefix, weight = PairWeight(a, b)) fixes the cloth for two body shapes
                // together, so its normal delta fixes the normal of that state: side(a + b + pair) - side(a) - side(b) + side(base);
                // the 1 / 1 / 1 mix then gets exactly the normal of its own geometry. Calculated on the base alone, as Unity does,
                // it added a third jump on top of the two shapes' at the fold.
                var clean = CharacterBlendshapes.CleanName(frames[f].name);
                if (clean.StartsWith(CharacterBlendshapes.PairPrefix, StringComparison.Ordinal) &&
                    clean.Substring(CharacterBlendshapes.PairPrefix.Length).Split('_') is var two && two.Length == 2 &&
                    byName.TryGetValue("Body" + two[0], out int fa) && byName.TryGetValue("Body" + two[1], out int fb))
                {
                    sN[f] = SideOf(fa, fb, f);
                    minusA[f] = SideAlone(fa);
                    minusB[f] = SideAlone(fb);
                    pairs++;
                }
                else
                    sN[f] = clean.StartsWith("Body", StringComparison.Ordinal) ? SideAlone(f) : SideOf(f);
            }
            int shapeFolds = 0;
            for (int g = 0; g < m; g++) if (foldAny[g]) shapeFolds++;

            int bigChanges = 0, replaced = 0;
            float worst = 0f;
            string worstShape = "";
            var newDn = new Vector3[frames.Count][];
            for (int f = 0; f < frames.Count; f++)
            {
                var fr = frames[f];
                var s = sN[f];
                var dn = (Vector3[])fr.dn.Clone();
                for (int i = 0; i < n; i++)
                {
                    int g = weld[i];
                    if (!region[g]) continue;
                    double dx = s[3 * g] - baseN[3 * g], dy = s[3 * g + 1] - baseN[3 * g + 1], dz = s[3 * g + 2] - baseN[3 * g + 2];
                    if (minusA[f] != null)
                    {
                        dx -= (minusA[f][3 * g] - baseN[3 * g]) + (minusB[f][3 * g] - baseN[3 * g]);
                        dy -= (minusA[f][3 * g + 1] - baseN[3 * g + 1]) + (minusB[f][3 * g + 1] - baseN[3 * g + 1]);
                        dz -= (minusA[f][3 * g + 2] - baseN[3 * g + 2]) + (minusB[f][3 * g + 2] - baseN[3 * g + 2]);
                    }
                    bool valid = (s[3 * g] != 0 || s[3 * g + 1] != 0 || s[3 * g + 2] != 0) &&
                                 (baseN[3 * g] != 0 || baseN[3 * g + 1] != 0 || baseN[3 * g + 2] != 0);
                    dn[i] = valid ? new Vector3((float)dx, (float)dy, (float)dz) : Vector3.zero;
                    replaced++;
                    float change = (dn[i] - fr.dn[i]).magnitude;
                    if (change > 0.5f) bigChanges++;
                    if (change > worst) { worst = change; worstShape = fr.name; }
                }
                newDn[f] = dn;
            }
            mesh.ClearBlendShapes();
            for (int f = 0; f < frames.Count; f++)
                mesh.AddBlendShapeFrame(frames[f].name, frames[f].weight, frames[f].dv, newDn[f], frames[f].dt);
            return $"{mesh.name}: {where}; {foldPoints} fold there in the bind pose ({fixedNormals} normals set to the outer side, " +
                   $"{baseFlips} of them the smaller side facing out of the body), {shapeFolds} under the shapes too; {foldOutside} folded " +
                   $"points elsewhere left as imported; {frames.Count} shape frames ({pairs} pair correctives, {flips[0] - baseFlips} " +
                   $"folds by the armholes over all shape geometries took the smaller side), normal deltas replaced on {replaced} " +
                   $"vertex-frames (every point by the armholes), changed by more than 0.5 on {bigChanges} (most {worst:F2}, {worstShape})";
        }

        /// <summary>Bone segments (parent joint -> joint) in the mesh's space from the bind poses, which of them are arm bones, the two
        /// upper-arm joints and the body's up (hips -> neck).</summary>
        sealed class Skeleton
        {
            public double[] seg;   // 6 doubles per segment
            public bool[] arm;     // the segment ends at an arm, hand or finger bone (shoulder joint -> upper arm and beyond)
            public Vector3 jointL, jointR, up;

            public static Skeleton Of(Mesh mesh, Transform[] bones)
            {
                if (bones == null || bones.Length == 0) return null;
                var bp = mesh.bindposes;
                if (bp == null || bp.Length != bones.Length) return null;
                var index = new Dictionary<Transform, int>();
                var byName = new Dictionary<string, int>();
                for (int i = 0; i < bones.Length; i++)
                {
                    if (bones[i] == null) continue;
                    if (!index.ContainsKey(bones[i])) index.Add(bones[i], i);
                    if (!byName.ContainsKey(bones[i].name)) byName.Add(bones[i].name, i);
                }
                Vector3 At(int i) => bp[i].inverse.GetColumn(3);
                if (!byName.TryGetValue("LeftUpperArm", out int l) || !byName.TryGetValue("RightUpperArm", out int r) ||
                    !byName.TryGetValue("Hips", out int hips) || !byName.TryGetValue("Neck", out int neck)) return null;
                var list = new List<double>();
                var arm = new List<bool>();
                for (int i = 0; i < bones.Length; i++)
                {
                    if (bones[i] == null) continue;
                    var t = bones[i].parent;
                    while (t != null && !index.ContainsKey(t)) t = t.parent;
                    if (t == null) continue;
                    Vector3 a = At(index[t]), b = At(i);
                    if ((a - b).sqrMagnitude < 1e-8f) continue;
                    list.Add(a.x); list.Add(a.y); list.Add(a.z); list.Add(b.x); list.Add(b.y); list.Add(b.z);
                    arm.Add(IsArmBone(bones[i].name));
                }
                var up = At(neck) - At(hips);
                if (list.Count == 0 || up.sqrMagnitude < 1e-6f) return null;
                return new Skeleton { seg = list.ToArray(), arm = arm.ToArray(), jointL = At(l), jointR = At(r), up = up.normalized };
            }

            /// <summary>The upper arm (from the clavicle's outer end), the forearm, the hand, the fingers and their twist / metacarpal
            /// helpers; not the clavicle's inner segment (UpperChest -> Shoulder), the neck, the spine or the legs.</summary>
            static bool IsArmBone(string name) =>
                name.Contains("UpperArm") || name.Contains("LowerArm") || name.Contains("Hand") || name.Contains("Thumb") ||
                name.Contains("Index") || name.Contains("Middle") || name.Contains("Ring") || name.Contains("Little");

            /// <summary>Nearest segment to <paramref name="p"/>: its index, distance and the vector from it to p.</summary>
            public int Nearest(Vector3 p, out double dist, out double rx, out double ry, out double rz)
            {
                double best = double.MaxValue;
                int bi = -1;
                rx = ry = rz = 0;
                for (int s = 0; s < seg.Length; s += 6)
                {
                    double ax = seg[s], ay = seg[s + 1], az = seg[s + 2];
                    double dx = seg[s + 3] - ax, dy = seg[s + 4] - ay, dz = seg[s + 5] - az;
                    double px = p.x - ax, py = p.y - ay, pz = p.z - az;
                    double L2 = dx * dx + dy * dy + dz * dz;
                    double t = L2 > 0 ? Math.Min(1.0, Math.Max(0.0, (px * dx + py * dy + pz * dz) / L2)) : 0.0;
                    double qx = px - t * dx, qy = py - t * dy, qz = pz - t * dz;
                    double d2 = qx * qx + qy * qy + qz * qz;
                    if (d2 < best) { best = d2; bi = s / 6; rx = qx; ry = qy; rz = qz; }
                }
                dist = Math.Sqrt(best);
                return bi;
            }

            /// <summary>By the armhole: nearest to an arm bone, and within <see cref="AboveReach"/> of the nearer upper-arm joint above
            /// its height (the top of the armhole) or <see cref="BelowReach"/> below it (the armpit and the side under it).</summary>
            public bool ByTheArmhole(Vector3 p)
            {
                int s = Nearest(p, out _, out _, out _, out _);
                if (s < 0 || !arm[s]) return false;
                var j = (p - jointL).sqrMagnitude <= (p - jointR).sqrMagnitude ? jointL : jointR;
                double dist = (p - j).magnitude;
                return Vector3.Dot(p - j, up) > 0f ? dist <= AboveReach : dist <= BelowReach;
            }

            /// <summary>Unit direction from the nearest bone segment to <paramref name="p"/>; false when no segment is within
            /// <see cref="TrustBone"/>.</summary>
            public bool Outward(Vector3 p, out double ux, out double uy, out double uz)
            {
                ux = uy = uz = 0;
                if (Nearest(p, out double d, out double rx, out double ry, out double rz) < 0) return false;
                if (!(d > 1e-6) || d > TrustBone) return false;
                ux = rx / d; uy = ry / d; uz = rz / d;
                return true;
            }
        }

        /// <summary>Per welded point: the area-weighted normal of the faces that face the same way as the whole fan's area-weighted
        /// normal (faces folded under it drop out, smoothly between +-0.25 of the cosine), and whether the fan folds. At a fold whose
        /// larger side faces into the body and the smaller one out of it (<see cref="Skeleton.Outward"/>), the smaller side's normal
        /// instead, counted in <paramref name="flips"/>[0] where <paramref name="region"/> is set.</summary>
        static void Side(Vector3[] P, int[] T, int nf, int[] start, int[] fan, int m, double[] c, double[] N, bool[] fold,
                         int[] rep, Skeleton skel, bool[] region, int[] flips)
        {
            for (int f = 0; f < nf; f++)
            {
                Vector3 a = P[T[3 * f]], b = P[T[3 * f + 1]], q = P[T[3 * f + 2]];
                double ux = (double)b.x - a.x, uy = (double)b.y - a.y, uz = (double)b.z - a.z;
                double vx = (double)q.x - a.x, vy = (double)q.y - a.y, vz = (double)q.z - a.z;
                c[3 * f] = uy * vz - uz * vy;
                c[3 * f + 1] = uz * vx - ux * vz;
                c[3 * f + 2] = ux * vy - uy * vx;
            }
            for (int g = 0; g < m; g++)
            {
                double sx = 0, sy = 0, sz = 0;
                for (int k = start[g]; k < start[g + 1]; k++)
                {
                    int f = fan[k];
                    sx += c[3 * f]; sy += c[3 * f + 1]; sz += c[3 * f + 2];
                }
                double sl = Math.Sqrt(sx * sx + sy * sy + sz * sz);
                double ox = 0, oy = 0, oz = 0, mx = 0, my = 0, mz = 0;
                bool folded = false;
                for (int k = start[g]; k < start[g + 1]; k++)
                {
                    int f = fan[k];
                    double fx = c[3 * f], fy = c[3 * f + 1], fz = c[3 * f + 2];
                    double fl = Math.Sqrt(fx * fx + fy * fy + fz * fz);
                    if (fl <= 0) continue;
                    double cos = sl > 0 ? (fx * sx + fy * sy + fz * sz) / (fl * sl) : 1.0;
                    double w = Math.Min(1.0, Math.Max(0.0, (cos + 0.25) / 0.5));
                    ox += w * fx; oy += w * fy; oz += w * fz;
                    mx += (1 - w) * fx; my += (1 - w) * fy; mz += (1 - w) * fz;
                    if (folded) continue;
                    for (int k2 = start[g]; k2 < k; k2++)
                    {
                        int f2 = fan[k2];
                        double gx = c[3 * f2], gy = c[3 * f2 + 1], gz = c[3 * f2 + 2];
                        double gl = Math.Sqrt(gx * gx + gy * gy + gz * gz);
                        if (gl > 0 && (fx * gx + fy * gy + fz * gz) / (fl * gl) < FoldCos) { folded = true; break; }
                    }
                }
                double ol = Math.Sqrt(ox * ox + oy * oy + oz * oz);
                double ml = Math.Sqrt(mx * mx + my * my + mz * mz);
                if (folded && region[g] && ol > 0 && ml > 0 && skel.Outward(P[rep[g]], out double ux, out double uy, out double uz) &&
                    (ox * ux + oy * uy + oz * uz) / ol < -FacingCos && (mx * ux + my * uy + mz * uz) / ml > FacingCos)
                {
                    // the larger side is the strip folded under, facing into the body: the cloth people see is the other side,
                    // weighted against that side's own normal the same way
                    ox = oy = oz = 0;
                    for (int k = start[g]; k < start[g + 1]; k++)
                    {
                        int f = fan[k];
                        double fx = c[3 * f], fy = c[3 * f + 1], fz = c[3 * f + 2];
                        double fl = Math.Sqrt(fx * fx + fy * fy + fz * fz);
                        if (fl <= 0) continue;
                        double w = Math.Min(1.0, Math.Max(0.0, ((fx * mx + fy * my + fz * mz) / (fl * ml) + 0.25) / 0.5));
                        ox += w * fx; oy += w * fy; oz += w * fz;
                    }
                    ol = Math.Sqrt(ox * ox + oy * oy + oz * oz);
                    flips[0]++;
                }
                if (ol <= 0) { ox = sx; oy = sy; oz = sz; ol = sl; }
                if (ol > 0) { N[3 * g] = ox / ol; N[3 * g + 1] = oy / ol; N[3 * g + 2] = oz / ol; }
                else { N[3 * g] = 0; N[3 * g + 1] = 0; N[3 * g + 2] = 0; }
                fold[g] = folded;
            }
        }

        /// <summary>Batch: re-import the garments this applies to (CharacterImportPostprocessor.IsSleevedDraftedTop, every fit, both
        /// bodies), one at a time, letting go of unused assets every 8 files; stops (exit 3) if drive C: falls under 5 GB free.
        /// The counts go to the log. -executeMethod SlopCreator.Characters.Editor.ClothFoldNormals.ReimportBatch</summary>
        public static void ReimportBatch()
        {
            int code = 0;
            try
            {
                int count = 0;
                foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { CharacterImportPostprocessor.Root.TrimEnd('/') }))
                {
                    var path = AssetDatabase.GUIDToAssetPath(guid);
                    if (!path.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase) || !path.Contains("/Clothing/") ||
                        !CharacterImportPostprocessor.IsSleevedDraftedTop(path)) continue;
                    var free = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(path))).AvailableFreeSpace / (1024.0 * 1024 * 1024);
                    if (free < 5.0)
                    {
                        Debug.LogError($"[ClothFoldNormals] stopped: {free:F2} GB free on the drive, after {count} files");
                        code = 3;
                        break;
                    }
                    AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                    Debug.Log("[ClothFoldNormals] re-imported " + path);
                    if (++count % 8 == 0) EditorUtility.UnloadUnusedAssetsImmediate();
                }
                AssetDatabase.SaveAssets();
                Debug.Log($"[ClothFoldNormals] done: {count} files");
                if (count == 0 && code == 0) code = 2;
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                code = 1;
            }
            EditorApplication.Exit(code);
        }
    }
}
