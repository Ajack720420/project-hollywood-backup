using UnityEngine;

namespace SlopCreator.Characters
{
    /// <summary>
    /// Culling bounds that hold a skinned mesh in ANY pose its bones can take (2026-12-08, work/anim_ready/STATUS.md).
    /// A SkinnedMeshRenderer is culled by <see cref="SkinnedMeshRenderer.localBounds"/>, a box in its root bone's space that Unity never
    /// updates by itself (updateWhenOffscreen off, as everywhere here). The bodies' eyes, teeth and tongue are rooted at the Hips with a
    /// box round the head as it stands in the bind pose, the shoes, the beard shell and the chain with a box round where they were in the
    /// T-pose: bent over, the eyes were 66 cm outside their box and the teeth 56, crouched the shoes 82, so a camera framing the face or
    /// the feet culled them (work/anim_ready/probe/probe.txt, part D).
    /// Here the box is a cube round the root bone. A vertex skinned to bone b lies at most (the length of the bone chain from the root to
    /// b) + (its distance from b in the bind pose) + (how far the blend shapes can move it) from the root, whatever the joints do (bones
    /// only turn; the 5 % arm / leg stretch Humanoid allows is in the margin), and a blend of such points no farther than the farthest.
    /// The per-mesh part (per bone, the farthest vertex skinned to it) is measured once per mesh (<see cref="Cache"/>); fitting a renderer
    /// only walks the bone chains.
    /// </summary>
    public static class PartBounds
    {
        /// <summary>Added to the reach (metres): offsets the shaders add (hair sway, the cloth keep-out) and rounding.</summary>
        public const float Margin = 0.08f;

        /// <summary>Humanoid's arm / leg stretch (CharacterImportPostprocessor: 0.05) and a little more.</summary>
        public const float Stretch = 1.06f;

        // per mesh (by EntityId: a cache keyed by the mesh would hold it): for every bone, the farthest a vertex skinned to it lies from it
        // in the bind pose plus how far the blend shapes can move that vertex (mesh units)
        static readonly LruCache<EntityId, float[]> Cache = new LruCache<EntityId, float[]>(512);

        /// <summary>Give <paramref name="smr"/> a cube round its root bone that holds it in every pose. False (bounds unchanged) when the
        /// mesh can't be read or a bone doesn't share an ancestor with the root.</summary>
        public static bool Fit(SkinnedMeshRenderer smr, float margin = Margin)
        {
            float half = HalfSize(smr, margin);
            if (half <= 0f) return false;
            smr.localBounds = new Bounds(Vector3.zero, new Vector3(2f * half, 2f * half, 2f * half));
            return true;
        }

        /// <summary>Half the size of that cube in the root bone's space (0 when it can't be worked out).</summary>
        public static float HalfSize(SkinnedMeshRenderer smr, float margin = Margin)
        {
            if (smr == null) return 0f;
            var mesh = smr.sharedMesh;
            var root = smr.rootBone != null ? smr.rootBone : smr.transform;
            var bones = smr.bones;
            if (mesh == null || bones == null || bones.Length == 0) return 0f;
            var far = Farthest(mesh, bones.Length);
            if (far == null) return 0f;
            float reach = 0f;
            for (int i = 0; i < far.Length; i++)
            {
                if (far[i] < 0f) continue;             // no vertex skinned to it
                if (bones[i] == null) return 0f;
                float chain = Chain(root, bones[i]);
                if (chain < 0f) return 0f;
                reach = Mathf.Max(reach, chain + far[i] * Scale(bones[i]));
            }
            float rootScale = Mathf.Max(1e-6f, Scale(root));
            return (reach * Stretch + margin) / rootScale;
        }

        /// <summary>For every bone the farthest a vertex skinned to it lies from it in the bind pose, plus the most the blend shapes can
        /// move that vertex (every shape at its largest frame; shapes driven past 1, the hair's clothing pushes, at 3). -1 = no vertex.</summary>
        static float[] Farthest(Mesh mesh, int boneCount)
        {
            var key = AssetKey.Of(mesh);
            if (Cache.TryGetValue(key, out var hit) && hit.Length == boneCount) return hit;
            if (!mesh.isReadable) return null;
            var binds = mesh.bindposes;
            if (binds.Length != boneCount) return null;
            var verts = mesh.vertices;
            int n = verts.Length;
            if (n == 0) return null;

            // how far the shapes can move each vertex (mesh units)
            var shape = new float[n];
            int shapes = mesh.blendShapeCount;
            if (shapes > 0)
            {
                var dv = new Vector3[n];
                var most = new float[n];
                for (int s = 0; s < shapes; s++)
                {
                    float w = mesh.GetBlendShapeName(s).Contains("Push") ? 3f : 1f;
                    int frames = mesh.GetBlendShapeFrameCount(s);
                    System.Array.Clear(most, 0, n);
                    for (int f = 0; f < frames; f++)
                    {
                        mesh.GetBlendShapeFrameVertices(s, f, dv, null, null);
                        for (int v = 0; v < n; v++)
                        {
                            float m = dv[v].sqrMagnitude;
                            if (m > 0f) most[v] = Mathf.Max(most[v], Mathf.Sqrt(m));
                        }
                    }
                    for (int v = 0; v < n; v++) shape[v] += w * most[v];
                }
            }

            var far = new float[boneCount];
            for (int i = 0; i < boneCount; i++) far[i] = -1f;
            var bindScale = new float[boneCount];
            for (int i = 0; i < boneCount; i++) bindScale[i] = MatrixScale(binds[i]);
            var perVertex = mesh.GetBonesPerVertex();
            var weights = mesh.GetAllBoneWeights();
            int k = 0;
            for (int v = 0; v < n && v < perVertex.Length; v++)
            {
                int c = perVertex[v];
                for (int j = 0; j < c; j++, k++)
                {
                    var bw = weights[k];
                    if (bw.weight <= 0f || bw.boneIndex < 0 || bw.boneIndex >= boneCount) continue;
                    int b = bw.boneIndex;
                    float d = binds[b].MultiplyPoint3x4(verts[v]).magnitude + shape[v] * bindScale[b];
                    if (d > far[b]) far[b] = d;
                }
            }
            Cache[key] = far;
            return far;
        }

        /// <summary>Length of the bone chain from <paramref name="root"/> to <paramref name="bone"/> (up to their common ancestor and down;
        /// the distances between joints, which turning them never changes). -1 when they share no ancestor.</summary>
        public static float Chain(Transform root, Transform bone)
        {
            if (root == bone) return 0f;
            // root's ancestors with their distance from root
            float up = 0f;
            for (var t = root; t != null; t = t.parent)
            {
                // is t an ancestor of bone (or bone itself)?
                float down = 0f;
                for (var u = bone; u != null; u = u.parent)
                {
                    if (u == t) return up + down;
                    if (u.parent != null) down += (u.position - u.parent.position).magnitude;
                }
                if (t.parent != null) up += (t.position - t.parent.position).magnitude;
            }
            return -1f;
        }

        static float Scale(Transform t)
        {
            var m = t.localToWorldMatrix;
            return MatrixScale(m);
        }

        static float MatrixScale(Matrix4x4 m) =>
            Mathf.Max(((Vector3)m.GetColumn(0)).magnitude, Mathf.Max(((Vector3)m.GetColumn(1)).magnitude, ((Vector3)m.GetColumn(2)).magnitude));

        /// <summary>Forget what was measured (tests; a mesh changed in place).</summary>
        public static void Clear() => Cache.Clear();
    }
}
