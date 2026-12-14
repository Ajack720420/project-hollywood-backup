using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace SlopCreator.Characters.Editor
{
    /// <summary>
    /// Shading under a dropped arm on the skin-cut jackets (2026-12-07: the puffer's glossy "ball" below the armpit in the sprint,
    /// work/jacket_fix). The side panel about 20 cm under the shoulder is weighted between arm and torso, so it shears as the arm
    /// comes down from the T-pose, and skinning only turns each bind normal with its blended bones. With the arms down the lit normals
    /// there were 60-75 degrees off the surface they light (4 degrees in the bind pose).
    /// Here, at import, the bind mesh is posed with both arms <see cref="Drop"/> degrees down by the same skinning math, and where the
    /// skinned normal misses that posed surface's own, a normal-only blend shape per side (<see cref="GarmentPose.ArmShade"/>) turns
    /// the bind normal so that the skinned one lands on it. Positions are untouched. GarmentPose fades the shapes in as an arm drops
    /// and out when it reaches far forward or back, where this pose's answer is wrong.
    /// </summary>
    public static class ClothArmShade
    {
        const float Drop = 70f;

        /// <summary>The underarm: within the radius of a point this far below, and out from, the upper-arm joint (bind pose, m).</summary>
        const float RegionDown = 0.17f, RegionOut = 0.02f, RegionRadius = 0.20f;

        /// <summary>Not corrected where the skinned normal misses by less than the first (degrees), fully from the second on.</summary>
        const float ErrorNone = 25f, ErrorFull = 50f;

        /// <summary>The correction fades out between these arm-bone weights: cloth that mostly moves with the arm (the sleeve's
        /// underside) also twists with it, which one pose can't know; corrected, it flashed in the sprint's back swing (its normals
        /// went from 40-70 to 95-115 degrees off). The side panel with the ball has weights of 0.02-0.3.</summary>
        const float SleeveFrom = 0.5f, SleeveTo = 0.8f;

        /// <summary>Adds the two shapes to <paramref name="mesh"/>; returns a line for the log, or null when there is nothing to do.
        /// <paramref name="bones"/> are the renderer's, in the order of the mesh's bind poses.</summary>
        public static string Apply(Mesh mesh, Transform[] bones)
        {
            if (mesh == null || mesh.vertexCount == 0 || bones == null) return null;
            var bindposes = mesh.bindposes;
            if (bindposes.Length != bones.Length) return $"{mesh.name}: bones and bind poses differ, left as imported";
            int Find(string name)
            {
                for (int b = 0; b < bones.Length; b++)
                    if (bones[b] != null && bones[b].name == name) return b;
                return -1;
            }
            int hips = Find("Hips"), neck = Find("Neck");
            int[] upper = { Find("LeftUpperArm"), Find("RightUpperArm") }, lower = { Find("LeftLowerArm"), Find("RightLowerArm") };
            if (hips < 0 || neck < 0 || upper[0] < 0 || upper[1] < 0 || lower[0] < 0 || lower[1] < 0)
                return $"{mesh.name}: no spine or arm bones, left as imported";
            var verts = mesh.vertices;
            var normals = mesh.normals;
            var tangents = mesh.tangents;
            var weights = mesh.boneWeights;
            int n = verts.Length;
            if (normals.Length != n || weights.Length != n) return $"{mesh.name}: no normals or bone weights, left as imported";

            Vector3 At(int b) => bindposes[b].inverse.GetColumn(3);
            Vector3 up = (At(neck) - At(hips)).normalized, right = (At(upper[1]) - At(upper[0])).normalized;
            var outward = new[] { -right, right };

            // the pose: both arms (and everything on them) turned down about their shoulder joints
            var pose = new Matrix4x4[bones.Length];
            for (int b = 0; b < pose.Length; b++) pose[b] = Matrix4x4.identity;
            for (int side = 0; side < 2; side++)
            {
                var joint = At(upper[side]);
                var arm = (At(lower[side]) - joint).normalized;
                var down = Mathf.Cos(Drop * Mathf.Deg2Rad) * outward[side] - Mathf.Sin(Drop * Mathf.Deg2Rad) * up;
                var turn = Matrix4x4.Translate(joint) * Matrix4x4.Rotate(Quaternion.FromToRotation(arm, down)) * Matrix4x4.Translate(-joint);
                for (int b = 0; b < pose.Length; b++)
                    if (bones[b] != null && bones[b].IsChildOf(bones[upper[side]])) pose[b] = turn;
            }

            var onArm = new bool[bones.Length];
            for (int b = 0; b < bones.Length; b++)
                onArm[b] = bones[b] != null && (bones[b].IsChildOf(bones[upper[0]]) || bones[b].IsChildOf(bones[upper[1]]));
            var blend = new Matrix4x4[n];
            var posed = new Vector3[n];   // millimetres: Vector3.normalized is zero for the area vectors of triangles measured in metres
            var sleeve = new float[n];    // how far a vertex's correction is faded out for moving with the arm
            for (int i = 0; i < n; i++)
            {
                var w = weights[i];
                float arm = (onArm[w.boneIndex0] ? w.weight0 : 0f) + (onArm[w.boneIndex1] ? w.weight1 : 0f) +
                            (onArm[w.boneIndex2] ? w.weight2 : 0f) + (onArm[w.boneIndex3] ? w.weight3 : 0f);
                float s = Mathf.Clamp01((arm - SleeveFrom) / (SleeveTo - SleeveFrom));
                sleeve[i] = s * s * (3f - 2f * s);
                var m = new Matrix4x4();
                Add(ref m, pose[w.boneIndex0], w.weight0);
                Add(ref m, pose[w.boneIndex1], w.weight1);
                Add(ref m, pose[w.boneIndex2], w.weight2);
                Add(ref m, pose[w.boneIndex3], w.weight3);
                blend[i] = m;
                posed[i] = m.MultiplyPoint3x4(verts[i]) * 1000f;
            }

            // the posed surface's own normal at every cloth point (the copies Unity split at UV seams are one point)
            var ids = new Dictionary<Vector3, int>(n);
            var weld = new int[n];
            for (int i = 0; i < n; i++)
                if (!ids.TryGetValue(verts[i], out weld[i])) ids.Add(verts[i], weld[i] = i);
            var tris = mesh.triangles;
            var surface = new Vector3[n];
            for (int t = 0; t + 2 < tris.Length; t += 3)
            {
                var area = Vector3.Cross(posed[tris[t + 1]] - posed[tris[t]], posed[tris[t + 2]] - posed[tris[t]]);
                for (int k = 0; k < 3; k++) surface[weld[tris[t + k]]] += area;
            }

            var hood = new List<Vector4>();
            mesh.GetUVs(HoodTrim.Channel, hood);

            var report = new List<string>();
            var shapes = new List<(string name, Vector3[] dn, Vector3[] dt)>();
            var middle = (At(upper[0]) + At(upper[1])) * 0.5f;
            int corrected = 0;
            for (int side = 0; side < 2; side++)
            {
                var centre = At(upper[side]) - up * RegionDown + outward[side] * RegionOut;
                var region = new bool[n];
                var amount = new float[n];
                for (int i = 0; i < n; i++)
                {
                    region[i] = Vector3.Dot(verts[i] - middle, outward[side]) > 0f && (verts[i] - centre).sqrMagnitude < RegionRadius * RegionRadius &&
                                (hood.Count != n || hood[i].x <= 0.5f);
                    if (!region[i]) continue;
                    float miss = Vector3.Angle(blend[i].MultiplyVector(normals[i]), surface[weld[i]]);
                    float t = Mathf.Clamp01((miss - ErrorNone) / (ErrorFull - ErrorNone));
                    amount[i] = t * t * (3f - 2f * t);
                }
                Spread(amount, region, tris, weld);
                for (int i = 0; i < n; i++) amount[i] *= 1f - sleeve[i];

                var dn = new Vector3[n];
                var dt = new Vector3[n];
                var before = new List<float>();
                var after = new List<float>();
                for (int i = 0; i < n; i++)
                {
                    if (amount[i] <= 0.001f || surface[weld[i]].sqrMagnitude < 1e-6f) continue;
                    var wanted = blend[i].inverse.MultiplyVector(surface[weld[i]].normalized).normalized;
                    var turned = Vector3.Slerp(normals[i], wanted, amount[i]).normalized;
                    dn[i] = turned - normals[i];
                    if (tangents.Length == n)
                    {
                        Vector3 tangent = tangents[i];
                        dt[i] = Quaternion.FromToRotation(normals[i], turned) * tangent - tangent;
                    }
                    corrected++;
                    if (amount[i] < 0.5f) continue;
                    before.Add(Vector3.Angle(blend[i].MultiplyVector(normals[i]), surface[weld[i]]));
                    after.Add(Vector3.Angle(blend[i].MultiplyVector(turned), surface[weld[i]]));
                }
                shapes.Add((GarmentPose.ArmShade[side], dn, dt));
                before.Sort();
                after.Sort();
                report.Add(before.Count == 0
                    ? $"{(side == 0 ? "left" : "right")}: nothing to correct"
                    : $"{(side == 0 ? "left" : "right")}: {before.Count} points, lit normal off the surface {before[before.Count / 2]:0} -> " +
                      $"{after[after.Count / 2]:0} deg (median, arms {Drop:0} down)");
            }
            if (corrected == 0) return null;
            var still = new Vector3[n];
            foreach (var (name, dn, dt) in shapes) mesh.AddBlendShapeFrame(name, 100f, still, dn, dt);
            return $"{mesh.name}: " + string.Join("; ", report);
        }

        static void Add(ref Matrix4x4 sum, Matrix4x4 m, float weight)
        {
            if (weight == 0f) return;
            for (int k = 0; k < 16; k++) sum[k] += m[k] * weight;
        }

        /// <summary>Spreads the amount a few points into the cloth around it (x0.9 a step, inside the region), so the correction fades
        /// out instead of stopping at an edge.</summary>
        static void Spread(float[] amount, bool[] region, int[] tris, int[] weld)
        {
            int n = amount.Length;
            for (int pass = 0; pass < 3; pass++)
            {
                var sum = new float[n];
                var count = new int[n];
                for (int t = 0; t + 2 < tris.Length; t += 3)
                    for (int k = 0; k < 3; k++)
                    {
                        int at = weld[tris[t + k]];
                        sum[at] += amount[tris[t + (k + 1) % 3]] + amount[tris[t + (k + 2) % 3]];
                        count[at] += 2;
                    }
                for (int i = 0; i < n; i++)
                    if (region[i] && count[weld[i]] > 0) amount[i] = Mathf.Max(amount[i], 0.9f * sum[weld[i]] / count[weld[i]]);
            }
        }

        /// <summary>Batch: re-import the jackets this applies to (CharacterImportPostprocessor.IsSkinCutJacket, both bodies).
        /// -executeMethod SlopCreator.Characters.Editor.ClothArmShade.ReimportBatch</summary>
        public static void ReimportBatch()
        {
            int code = 0;
            try
            {
                int count = 0;
                foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { CharacterImportPostprocessor.Root.TrimEnd('/') }))
                {
                    var path = AssetDatabase.GUIDToAssetPath(guid);
                    if (!path.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase) || !CharacterImportPostprocessor.IsSkinCutJacket(path)) continue;
                    AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                    var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                    foreach (var smr in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    {
                        var mesh = smr.sharedMesh;
                        foreach (var name in GarmentPose.ArmShade)
                        {
                            int k = mesh.GetBlendShapeIndex(name);
                            if (k < 0) continue;
                            // read back what Unity kept: a normal-only frame must still carry its deltas
                            var dv = new Vector3[mesh.vertexCount];
                            var dn = new Vector3[mesh.vertexCount];
                            mesh.GetBlendShapeFrameVertices(k, 0, dv, dn, null);
                            int kept = 0;
                            foreach (var d in dn) if (d.sqrMagnitude > 1e-8f) kept++;
                            Debug.Log($"[ClothArmShade] {Path.GetFileName(path)} {smr.name} {name}: {kept} normal deltas kept");
                        }
                    }
                    count++;
                }
                AssetDatabase.SaveAssets();
                Debug.Log($"[ClothArmShade] done: {count} files");
                if (count == 0) code = 2;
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
