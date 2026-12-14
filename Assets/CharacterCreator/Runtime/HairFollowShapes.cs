using System;
using System.Collections.Generic;
using UnityEngine;

namespace SlopCreator.Characters
{
    /// <summary>
    /// Ensures attached 3D hairstyle meshes (<c>Hair:*</c>) follow forehead size shapes
    /// (<c>FaceForeheadTall</c>, <c>FaceForeheadShort</c>, <c>FaceForeheadWide</c>, <c>FaceForeheadNarrow</c>)
    /// and hairline contour shapes (<c>HairlineShapeStraight</c>, <c>HairlineShapeRounded</c>,
    /// <c>HairlineShapePeak</c>, <c>HairlineShapeRecede</c>) seamlessly with zero clipping.
    ///
    /// Lazily adds missing blendshape frames to a per-renderer runtime copy only when one of those
    /// forehead or hairline-shape controls is actually non-zero, so default characters pay zero memory.
    /// Any hair FBX rebuilt with <c>make_hair.py</c> already carries the four <c>FaceForehead*</c> keys natively.
    /// </summary>
    public static class HairFollowShapes
    {
        public const string ForeheadTall = "FaceForeheadTall";
        public const string ForeheadShort = "FaceForeheadShort";
        public const string ForeheadWide = "FaceForeheadWide";
        public const string ForeheadNarrow = "FaceForeheadNarrow";

        public const string ShapeStraight = "HairlineShapeStraight";
        public const string ShapeRounded = "HairlineShapeRounded";
        public const string ShapePeak = "HairlineShapePeak";
        public const string ShapeRecede = "HairlineShapeRecede";

        static readonly string[] ForeheadKeys = { ForeheadTall, ForeheadShort, ForeheadWide, ForeheadNarrow };
        static readonly (string shapeName, string styleId)[] HairlineShapeKeys =
        {
            (ShapeStraight, HairStyles.HairlineStraight),
            (ShapeRounded, HairStyles.HairlineRounded),
            (ShapePeak, HairStyles.HairlineWidowsPeak),
            (ShapeRecede, HairStyles.HairlineReceding),
        };

        const float HairlineUnitMeters = 0.0112f; // make_hair.py HAIRLINE_UNIT

        [ExecuteAlways]
        [DisallowMultipleComponent]
        sealed class HairFollowHost : MonoBehaviour
        {
            [NonSerialized] public Mesh ownedCopy;
            [NonSerialized] public Mesh sourceMesh;

            void OnDestroy()
            {
#if UNITY_EDITOR
                if (!Application.isPlaying && UnityEditor.EditorApplication.isPlayingOrWillChangePlaymode) return;
#endif
                Release();
            }

            public void Release()
            {
                if (ownedCopy != null)
                {
                    if (Application.isPlaying) UnityEngine.Object.Destroy(ownedCopy);
                    else UnityEngine.Object.DestroyImmediate(ownedCopy);
                    ownedCopy = null;
                }
                sourceMesh = null;
            }
        }

        /// <summary>Returns true if the character currently uses a non-zero forehead size slider or non-natural hairline shape.</summary>
        public static bool NeedsFollow(CharacterBlendshapes shapes, string hairlineShape)
        {
            if (HairStyles.NormalizeHairlineShape(hairlineShape) != HairStyles.HairlineNatural) return true;
            if (shapes == null) return false;
            foreach (var k in ForeheadKeys)
                if (shapes.Get(k) > 0.001f) return true;
            return false;
        }

        /// <summary>Ensure all attached <c>Hair:*</c> renderers on <paramref name="character"/> carry follow keys for
        /// forehead height/width and hairline contour shape. Rebuilds <see cref="CharacterBlendshapes"/> if any mesh changed.</summary>
        public static void EnsureOnCharacter(GameObject character, string hairlineShape = "")
        {
            if (character == null) return;
            FarShapes.RestoreAll(character); // far copies off: this reads and copies the renderers' own meshes (FarShapes)
            var shapes = character.GetComponent<CharacterBlendshapes>();
            if (!NeedsFollow(shapes, hairlineShape)) return;

            var body = BodyBind.BodyRenderer(character);
            var bodyBind = BodyBind.Of(body);
            if (body == null || bodyBind == null || body.sharedMesh == null || !body.sharedMesh.isReadable) return;

            var parts = character.GetComponent<CharacterParts>();
            IReadOnlyList<SkinnedMeshRenderer> hairs = parts != null ? parts.Get("Hair") : null;
            if (hairs == null || hairs.Count == 0) return;

            bool anyChanged = false;
            FrameInfo frame = default;
            bool hasFrame = false;

            for (int i = 0; i < hairs.Count; i++)
            {
                var smr = hairs[i];
                if (smr == null || smr.sharedMesh == null || !smr.sharedMesh.isReadable) continue;
                var m = smr.sharedMesh;
                if (HasAllKeys(m, body.sharedMesh)) continue;

                if (!hasFrame)
                {
                    frame = MeasureFrame(character, body, bodyBind);
                    hasFrame = true;
                }
                if (AddMissingKeys(smr, body, bodyBind, frame))
                    anyChanged = true;
            }

            if (anyChanged && shapes != null)
                shapes.Build(true);
        }

        static bool HasAllKeys(Mesh hairMesh, Mesh bodyMesh)
        {
            foreach (var k in ForeheadKeys)
                if (bodyMesh.GetBlendShapeIndex(k) >= 0 && hairMesh.GetBlendShapeIndex(k) < 0)
                    return false;
            if (hairMesh.GetBlendShapeIndex(CharacterAppearance.HairlineUpShape) >= 0)
            {
                foreach (var (shapeName, _) in HairlineShapeKeys)
                    if (hairMesh.GetBlendShapeIndex(shapeName) < 0)
                        return false;
            }
            return true;
        }

        struct FrameInfo
        {
            public float eyeY, eyeZ, skullCenterX, skullCenterZ;
            public float tallMeters, shortMeters, wideMeters, narrowMeters;
        }

        static FrameInfo MeasureFrame(GameObject character, SkinnedMeshRenderer body, BodyBind bind)
        {
            var headPos = bind.Bone("Head");
            float eyeY = headPos.y + 0.056f;
            float eyeZ = headPos.z + 0.045f;
            float skullX = headPos.x;
            float skullZ = headPos.z + 0.008f;

            // Measure exact eye height/depth from the Eyes mesh in body frame when present
            foreach (var r in character.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (r.name == "Eyes" && r.sharedMesh != null && r.sharedMesh.isReadable)
                {
                    if (TryMeshToBody(r, body, bind, out var m2b))
                    {
                        var ev = r.sharedMesh.vertices;
                        if (ev.Length > 0)
                        {
                            Vector3 sum = Vector3.zero;
                            for (int i = 0; i < ev.Length; i++) sum += m2b.MultiplyPoint3x4(ev[i]);
                            var c = sum / ev.Length;
                            eyeY = c.y;
                            eyeZ = c.z;
                        }
                    }
                    break;
                }
            }

            // Read actual male/female shape magnitudes directly from Body's own blendshapes
            var bm = body.sharedMesh;
            bool female = body.name != null && character.name.IndexOf("Female", StringComparison.OrdinalIgnoreCase) >= 0;
            float tall = MeasureMaxAxis(bm, ForeheadTall, bind.meshToBody, 1, female ? 0.013f : 0.015f);
            float shrt = MeasureMaxAxis(bm, ForeheadShort, bind.meshToBody, 1, female ? 0.010f : 0.011f);
            float wide = MeasureMaxAxis(bm, ForeheadWide, bind.meshToBody, 0, female ? 0.0060f : 0.0075f);
            float narr = MeasureMaxAxis(bm, ForeheadNarrow, bind.meshToBody, 0, female ? 0.0050f : 0.0060f);

            return new FrameInfo
            {
                eyeY = eyeY,
                eyeZ = eyeZ,
                skullCenterX = skullX,
                skullCenterZ = skullZ,
                tallMeters = tall,
                shortMeters = shrt,
                wideMeters = wide,
                narrowMeters = narr,
            };
        }

        static float MeasureMaxAxis(Mesh bm, string key, Matrix4x4 meshToBody, int axis, float fallback)
        {
            int idx = bm.GetBlendShapeIndex(key);
            if (idx < 0) return fallback;
            var dv = new Vector3[bm.vertexCount];
            bm.GetBlendShapeFrameVertices(idx, 0, dv, null, null);
            float best = 0f;
            for (int i = 0; i < dv.Length; i++)
            {
                if (dv[i].sqrMagnitude < 1e-10f) continue;
                var d = meshToBody.MultiplyVector(dv[i]);
                float a = Mathf.Abs(d[axis]);
                if (a > best) best = a;
            }
            return best > 0.001f ? best : fallback;
        }

        static bool AddMissingKeys(SkinnedMeshRenderer smr, SkinnedMeshRenderer body, BodyBind bind, FrameInfo f)
        {
            if (!TryMeshToBody(smr, body, bind, out var hairToBody)) return false;
            var bodyToHair = hairToBody.inverse;

            var src = smr.sharedMesh;
            var host = smr.GetComponent<HairFollowHost>();
            Mesh target;
            if (host != null && host.ownedCopy == src)
            {
                target = src;
            }
            else
            {
                if (host == null) host = smr.gameObject.AddComponent<HairFollowHost>();
                else host.Release();
                target = UnityEngine.Object.Instantiate(src);
                target.name = src.name + " (forehead-follow)";
                target.hideFlags = HideFlags.DontSave;
                host.sourceMesh = src;
                host.ownedCopy = target;
                smr.sharedMesh = target;
            }

            var verts = target.vertices;
            int n = verts.Length;
            var bodyPts = new Vector3[n];
            for (int i = 0; i < n; i++) bodyPts[i] = hairToBody.MultiplyPoint3x4(verts[i]);

            var zero = new Vector3[n];
            var dv = new Vector3[n];
            var bodyMesh = body.sharedMesh;

            // 1. Forehead height (Tall / Short): matches face_shapes.forehead_height above brows,
            //    fades smoothly down hanging hair below the jawline so long strands glide cleanly without kinking.
            void TryAddHeight(string key, float meters)
            {
                if (bodyMesh.GetBlendShapeIndex(key) < 0 || target.GetBlendShapeIndex(key) >= 0) return;
                bool any = false;
                for (int i = 0; i < n; i++)
                {
                    var p = bodyPts[i];
                    float yRel = p.y - f.eyeY;
                    float wHead = Smoothstep(0.024f, 0.068f, yRel);
                    // Hanging hair below the scalp gently releases down toward the shoulders
                    float wHang = Smoothstep(-0.14f, 0.024f, yRel) * 0.35f * (1f - wHead);
                    float w = Mathf.Clamp01(wHead + wHang);
                    if (w < 1e-4f) { dv[i] = Vector3.zero; continue; }
                    float zFront = Smoothstep(f.eyeZ - 0.025f, f.eyeZ + 0.035f, p.z);
                    float boss = Mathf.Exp(-Mathf.Pow((yRel - 0.056f) / 0.022f, 2f)) * zFront;
                    var dBody = new Vector3(0f, meters * w, 0.08f * meters * boss);
                    dv[i] = bodyToHair.MultiplyVector(dBody);
                    any = true;
                }
                if (any) target.AddBlendShapeFrame(key, 100f, dv, zero, zero);
            }

            TryAddHeight(ForeheadTall, f.tallMeters);
            TryAddHeight(ForeheadShort, -f.shortMeters);

            // 2. Forehead width (Wide / Narrow): matches face_shapes.forehead_width across frontal corners & upper temples
            void TryAddWidth(string key, float meters)
            {
                if (bodyMesh.GetBlendShapeIndex(key) < 0 || target.GetBlendShapeIndex(key) >= 0) return;
                bool any = false;
                for (int i = 0; i < n; i++)
                {
                    var p = bodyPts[i];
                    float ax = Mathf.Abs(p.x - f.skullCenterX);
                    float yRel = p.y - f.eyeY;
                    float wX = Smoothstep(0.012f, 0.052f, ax);
                    float wZ = Smoothstep(0.014f, 0.050f, yRel);
                    float wY = Smoothstep(f.eyeZ - 0.085f, f.eyeZ + 0.005f, p.z);
                    float w = wX * wZ * wY;
                    if (w < 1e-4f) { dv[i] = Vector3.zero; continue; }
                    float sgn = p.x >= f.skullCenterX ? 1f : -1f;
                    float corner = Smoothstep(0.020f, 0.048f, ax) * (1f - Smoothstep(0.056f, 0.074f, ax))
                                 * Smoothstep(0.020f, 0.052f, yRel) * Smoothstep(f.eyeZ - 0.020f, f.eyeZ + 0.035f, p.z);
                    var dBody = new Vector3(sgn * meters * w, 0f, 0.22f * meters * corner);
                    dv[i] = bodyToHair.MultiplyVector(dBody);
                    any = true;
                }
                if (any) target.AddBlendShapeFrame(key, 100f, dv, zero, zero);
            }

            TryAddWidth(ForeheadWide, f.wideMeters);
            TryAddWidth(ForeheadNarrow, -f.narrowMeters);

            // 3. Hairline contour shapes: modulate existing HairlineUp scalp-tangent deltas by azimuth!
            int hlUp = target.GetBlendShapeIndex(CharacterAppearance.HairlineUpShape);
            if (hlUp >= 0)
            {
                Vector3[] dUp = null;
                foreach (var (shapeName, styleId) in HairlineShapeKeys)
                {
                    if (target.GetBlendShapeIndex(shapeName) >= 0) continue;
                    if (dUp == null)
                    {
                        dUp = new Vector3[n];
                        target.GetBlendShapeFrameVertices(hlUp, 0, dUp, null, null);
                    }
                    bool any = false;
                    for (int i = 0; i < n; i++)
                    {
                        if (dUp[i].sqrMagnitude < 1e-10f) { dv[i] = Vector3.zero; continue; }
                        var p = bodyPts[i];
                        float dx = p.x - f.skullCenterX;
                        float dz = p.z - f.skullCenterZ;
                        float az01 = Mathf.Abs(Mathf.Atan2(dx, dz)) / Mathf.PI;
                        float offM = HairStyles.HairlineShapeOffsetMeters(az01, styleId);
                        if (Mathf.Abs(offM) < 1e-5f) { dv[i] = Vector3.zero; continue; }
                        dv[i] = dUp[i] * (offM / HairlineUnitMeters);
                        any = true;
                    }
                    if (any) target.AddBlendShapeFrame(shapeName, 100f, dv, zero, zero);
                }
            }

            return true;
        }

        static bool TryMeshToBody(SkinnedMeshRenderer part, SkinnedMeshRenderer body, BodyBind bind, out Matrix4x4 partToBodyFrame)
        {
            partToBodyFrame = Matrix4x4.identity;
            var pb = part.sharedMesh.bindposes;
            var bb = body.sharedMesh.bindposes;
            foreach (var bone in new[] { "Head", "Neck", "UpperChest", "Chest", "Spine", "Hips" })
            {
                int pi = Array.FindIndex(part.bones, b => b != null && b.name == bone);
                int bi = Array.FindIndex(body.bones, b => b != null && b.name == bone);
                if (pi < 0 || bi < 0 || pi >= pb.Length || bi >= bb.Length) continue;
                partToBodyFrame = bind.meshToBody * (bb[bi].inverse * pb[pi]);
                return true;
            }
            return false;
        }

        static float Smoothstep(float a, float b, float x)
        {
            if (Mathf.Abs(b - a) < 1e-6f) return x >= b ? 1f : 0f;
            float t = Mathf.Clamp01((x - a) / (b - a));
            return t * t * (3f - 2f * t);
        }
    }
}
