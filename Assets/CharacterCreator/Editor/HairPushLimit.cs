using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace SlopCreator.Characters.Editor
{
    /// <summary>
    /// How far HairClothPush may carry a loc (2026-12-09, the user's windbreaker shots: a loc hooked up beside the chin). The build
    /// settles that shape over an oversized hoodie with its hood on; a few freeform locs beside the neck caught on the hood's roll and
    /// were left bunched up 12-17 cm from where they hang (most move under 3 cm). Over a jacket they stood hooked in front of the neck,
    /// and one of a woman's box braids lay bent across her throat (worse with HairCollarPush on top).
    /// At import each vertex's move is capped: up or down <see cref="Vertical"/>, sideways <see cref="Sideways"/>. A loc's rings move as
    /// one, so the tubes keep their shape; what then still lies under the jacket is taken out over it by HairClothPush's garment fit.
    /// </summary>
    public static class HairPushLimit
    {
        /// <summary>Caps (meters, at weight 1).</summary>
        public const float Vertical = 0.02f, Sideways = 0.04f, Inward = 0.01f, CollarMost = 0.07f, CollarInward = 0.03f;

        public static bool Wanted(string path) =>
            (path ?? "").Replace('\\', '/').Contains("/Hair/") && Styles.Contains(Path.GetFileNameWithoutExtension(path));

        /// <summary>Not their left / back drapes: their whole fall is settled round the hood. (2026-12-10: the last three too; over Kiara's
        /// puffer, which asks for twice the push, one knotless braid lay across her tank top and others stood out beside her ears.)</summary>
        static readonly HashSet<string> Styles = new HashSet<string> { "freeform_locs", "box_braids", "knotless_braids", "senegalese_twists", "faux_locs" };

        public static string Apply(Mesh mesh, Transform[] bones)
        {
            if (mesh == null || bones == null || !Joint(mesh, bones, "Head", out var head) || !Joint(mesh, bones, "Chest", out var chest)) return null;
            var up = head - chest;
            if (up.magnitude < 1e-6f) return null;
            // mesh units per meter (chest to head is about a quarter of a meter: tells meters from centimeters)
            float unit = up.magnitude > 5f ? 100f : 1f;
            up.Normalize();
            if (!Joint(mesh, bones, "LeftUpperArm", out var left) || !Joint(mesh, bones, "RightUpperArm", out var rightArm)) return null;
            var right = (rightArm - left).normalized;
            int n = mesh.vertexCount;
            var verts = mesh.vertices;
            var frames = new List<(string name, float weight, Vector3[] dv, Vector3[] dn, Vector3[] dt)>();
            int capped = 0;
            float most = 0f;
            int[] strand = null;
            for (int s = 0; s < mesh.blendShapeCount; s++)
            {
                string name = mesh.GetBlendShapeName(s);
                bool push = CharacterBlendshapes.CleanName(name) == HairClothPush.Shape;
                for (int f = 0; f < mesh.GetBlendShapeFrameCount(s); f++)
                {
                    Vector3[] dv = new Vector3[n], dn = new Vector3[n], dt = new Vector3[n];
                    mesh.GetBlendShapeFrameVertices(s, f, dv, dn, dt);
                    if (CharacterBlendshapes.CleanName(name) == HairClothPush.CollarShape)
                    {
                        // a strand the collar threw somewhere else entirely: leave it where it hangs (the garment fit takes it out)
                        strand ??= Strands(mesh);
                        var far = new HashSet<int>();
                        for (int i = 0; i < n; i++)
                        {
                            // or across the chest: toward its middle, or over to the other side
                            float x = Vector3.Dot(verts[i] - head, right), to = x + Vector3.Dot(dv[i], right);
                            float inward = Mathf.Abs(x) - to * Mathf.Sign(x);
                            if (dv[i].magnitude > CollarMost * unit || inward > CollarInward * unit) far.Add(strand[i]);
                        }
                        for (int i = 0; i < n; i++)
                        {
                            most = Mathf.Max(most, dv[i].magnitude);
                            if (!far.Contains(strand[i])) continue;
                            dv[i] = dn[i] = dt[i] = Vector3.zero;
                            capped++;
                        }
                    }
                    if (push)
                        for (int i = 0; i < n; i++)
                        {
                            bool tooFar = false;
                            float v = Vector3.Dot(dv[i], up);
                            var side = dv[i] - v * up;
                            // toward the middle of the throat: hardly at all (clothes are outside the hair, not across it)
                            float x = Vector3.Dot(verts[i] - head, right), inward = -Vector3.Dot(side, right) * Mathf.Sign(x);
                            if (inward > Inward * unit) { side += right * (Mathf.Sign(x) * (inward - Inward * unit)); tooFar = true; }
                            float h = side.magnitude;
                            most = Mathf.Max(most, dv[i].magnitude);
                            if (!tooFar && Mathf.Abs(v) <= Vertical * unit && h <= Sideways * unit) continue;
                            capped++;
                            v = Mathf.Clamp(v, -Vertical * unit, Vertical * unit);
                            if (h > Sideways * unit) side *= Sideways * unit / h;
                            dv[i] = side + v * up;
                        }
                    frames.Add((name, mesh.GetBlendShapeFrameWeight(s, f), dv, dn, dt));
                }
            }
            if (capped == 0) return null;
            mesh.ClearBlendShapes();
            foreach (var (name, weight, dv, dn, dt) in frames) mesh.AddBlendShapeFrame(name, weight, dv, dn, dt);
            return $"{mesh.name}: clothes push capped on {capped} of {n} vertices (the farthest moved {100f * most / unit:0.0} cm)";
        }

        /// <summary>Which strand (connected piece, UV seams joined) each vertex belongs to.</summary>
        static int[] Strands(Mesh mesh)
        {
            var v = mesh.vertices;
            var up = new int[v.Length];
            var at = new Dictionary<Vector3, int>();
            for (int i = 0; i < v.Length; i++)
            {
                up[i] = i;
                if (at.TryGetValue(v[i], out int j)) up[i] = j; else at[v[i]] = i;
            }
            int Root(int i) { while (up[i] != i) i = up[i] = up[up[i]]; return i; }
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                var t = mesh.GetTriangles(s);
                for (int k = 0; k < t.Length; k += 3)
                {
                    up[Root(t[k + 1])] = Root(t[k]);
                    up[Root(t[k + 2])] = Root(t[k]);
                }
            }
            for (int i = 0; i < up.Length; i++) up[i] = Root(i);
            return up;
        }

        static bool Joint(Mesh mesh, Transform[] bones, string name, out Vector3 at)
        {
            at = default;
            var bind = mesh.bindposes;
            for (int b = 0; b < bones.Length && b < bind.Length; b++)
                if (bones[b] != null && bones[b].name == name)
                {
                    at = bind[b].inverse.MultiplyPoint3x4(Vector3.zero);
                    return true;
                }
            return false;
        }

        /// <summary>-executeMethod SlopCreator.Characters.Editor.HairPushLimit.ReimportBatch</summary>
        public static void ReimportBatch()
        {
            int count = 0;
            foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { CharacterImportPostprocessor.Root.TrimEnd('/') }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (!Wanted(path)) continue;
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                count++;
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"[HairPushLimit] done: {count} files");
            EditorApplication.Exit(count > 0 ? 0 : 2);
        }
    }
}
