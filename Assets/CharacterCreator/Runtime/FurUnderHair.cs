using System.Collections.Generic;
using UnityEngine;

namespace SlopCreator.Characters
{
    /// <summary>
    /// A fur ruff under long hair (2026-12-02; the long puffer's ruff wraps the neck ~10 cm out and sat ON the braids at the nape). Lifted
    /// over it by HairHoodPush the hair stepped out 10 cm in a hard kink behind the neck. Real braids press a ruff down: behind the neck the
    /// fur is pushed toward the jacket here, keeping <see cref="FurKeep"/> of what stands more than <see cref="FurBase"/> off the skin,
    /// fading to the full ruff in front of the neck (no cut ends: the ring stays whole), and the hair lifts over a little more than that
    /// (HairClothPush: <see cref="LiftFor"/>). The fur is pressed BELOW the hair's lift: pressed to the same height, its tips came through
    /// between the strands at the top of the ruff, where the hood model lifts the hair least (~3 cm at the lift a 10 cm ruff gets), and at the top of the ruff the hair lies on the nape.
    /// Straight behind the neck (within <see cref="Strip"/> of the middle) the fur is not drawn at all, like a hood under long hair
    /// (HoodTrim): even pressed flat it showed as tan slivers through the gaps between braids and cards, and the hair covers that strip
    /// in every view. Fur = the submeshes whose material name contains "Fur". Measured once per mesh, in the bind pose and body frame;
    /// vertices and the fur's triangles only (skinning and shape keys unchanged).
    /// </summary>
    public static class FurUnderHair
    {
        /// <summary>The hair's lift over a pressed ruff: off the skin (m) it always clears, and the share of the rest of the ruff.</summary>
        public const float Base = 0.04f, Keep = 0.25f;
        /// <summary>The fur itself behind the neck: off the skin (m) that stays, and the share of the rest kept. Nearly flat: at the top of
        /// the ruff the hair lies ~1 cm off the nape, and fur left at 2 cm + 15 % still came through it there.</summary>
        public const float FurBase = 0.005f, FurKeep = 0.10f;

        /// <summary>Half width (m) of the strip behind the neck where the fur is left out, and how far behind the neck's axis it starts.</summary>
        public const float Strip = 0.065f, StripBehind = 0.03f;

        static readonly Dictionary<Mesh, (Vector3[] verts, bool[] drop)> Moved = new Dictionary<Mesh, (Vector3[], bool[])>();

        /// <summary>How far the hair is lifted over a ruff that stood <paramref name="standOff"/> off the skin once it is pressed.</summary>
        public static float LiftFor(float standOff) => standOff <= Base ? standOff : Base + Keep * (standOff - Base);

        static float FurPressed(float d) => d <= FurBase ? d : FurBase + FurKeep * (d - FurBase);

        /// <summary>A copy of <paramref name="basis"/> (the worn mesh or a trimmed copy of it: same vertices) with the fur pressed behind the
        /// neck, or null when the piece has no fur or can't be measured. The caller owns the copy.</summary>
        public static Mesh Pressed(SkinnedMeshRenderer src, Mesh basis, SkinnedMeshRenderer body, BodyBind bind)
        {
            var mesh = src != null ? src.sharedMesh : null;
            if (mesh == null || basis == null || body == null || bind == null || !mesh.isReadable || !HairClothPush.HasFur(src) ||
                basis.vertexCount != mesh.vertexCount) return null;
            if (!Moved.TryGetValue(mesh, out var moved))
            {
                var toBody = PersonalFace.PartToBody(src, mesh, body, bind);
                if (!toBody.HasValue) return null;
                var verts = Press(mesh, src.sharedMaterials, toBody.Value, bind, out var drop, out int count, out float most, out int dropped);
                Debug.Log($"[FurUnderHair] {mesh.name}: {count} fur vertices pressed behind the neck (up to {most * 100f:0.0} cm), " +
                          $"{dropped} left out behind it");
                Moved[mesh] = moved = (verts, drop);
            }
            if (moved.verts == null) return null;
            var copy = Object.Instantiate(basis);
            copy.name = basis.name + " (fur under the hair)";
            copy.hideFlags = HideFlags.DontSave;
            copy.vertices = moved.verts;
            var mats = src.sharedMaterials;
            for (int s = 0; s < copy.subMeshCount && s < mats.Length; s++)
            {
                if (mats[s] == null || !mats[s].name.Contains("Fur")) continue;
                var tris = copy.GetTriangles(s);
                var keep = new List<int>(tris.Length);
                for (int t = 0; t + 2 < tris.Length; t += 3)
                    if (!(moved.drop[tris[t]] && moved.drop[tris[t + 1]] && moved.drop[tris[t + 2]]))
                    {
                        keep.Add(tris[t]);
                        keep.Add(tris[t + 1]);
                        keep.Add(tris[t + 2]);
                    }
                if (keep.Count != tris.Length) copy.SetTriangles(keep, s, false);
            }
            copy.RecalculateBounds();
            return copy;
        }

        static Vector3[] Press(Mesh mesh, Material[] mats, Matrix4x4 toBody, BodyBind bind, out bool[] drop, out int count, out float most,
                               out int dropped)
        {
            count = dropped = 0;
            most = 0f;
            drop = new bool[mesh.vertexCount];
            var fur = new HashSet<int>();
            for (int s = 0; s < mesh.subMeshCount && s < mats.Length; s++)
                if (mats[s] != null && mats[s].name.Contains("Fur"))
                    foreach (int t in mesh.GetTriangles(s)) fur.Add(t);
            if (fur.Count == 0) return null;
            var neck = bind.Bone("Neck");
            var grid = new Dictionary<Vector3Int, List<Vector3>>();
            foreach (var v in bind.Vertices)
            {
                if (v.y < neck.y - 0.30f || v.y > neck.y + 0.20f || Mathf.Abs(v.x - neck.x) > 0.35f) continue;
                var key = HairClothPush.Key(v);
                if (!grid.TryGetValue(key, out var list)) grid[key] = list = new List<Vector3>();
                list.Add(v);
            }
            var verts = mesh.vertices;
            var fromBody = toBody.inverse;
            foreach (int i in fur)
            {
                var p = toBody.MultiplyPoint3x4(verts[i]);
                if (p.z < neck.z - StripBehind && Mathf.Abs(p.x - neck.x) < Strip && !drop[i])
                {
                    drop[i] = true;
                    dropped++;
                }
                // behind the neck fully, fading out by 4 cm in front of it (the ring stays whole round the throat)
                float behind = Mathf.Clamp01((neck.z + 0.04f - p.z) / 0.05f);
                if (behind <= 0f) continue;
                float d = HairClothPush.Nearest(grid, p, out var skin);
                if (d <= FurBase || (skin - p).sqrMagnitude < 1e-12f) continue;
                float target = Mathf.Lerp(d, FurPressed(d), behind * behind * (3f - 2f * behind));
                var q = skin + (p - skin) / d * target;
                most = Mathf.Max(most, d - target);
                verts[i] = fromBody.MultiplyPoint3x4(q);
                count++;
            }
            return verts;
        }
    }
}
