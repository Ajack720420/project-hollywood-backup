using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SlopCreator.Characters
{
    /// <summary>
    /// The anime style's own face structure (shonen proportions), made at runtime from the character's own head: two shapes added
    /// to a copy of every mesh near the head (skin, eyes, teeth, brows, lashes, beards, hair), so they all move together.
    /// <list type="bullet">
    /// <item><c>StyleAnimeEyes</c>: big eyes, the eye region (eyeball, lids, lashes) ~1.32x wider and 1.5x taller round each eye's
    /// centre; brows stay. It is a lid-aperture shape (CharacterBlendshapes.LidAperture): it fades as the eyes close, so blinks still
    /// close the lids exactly.</item>
    /// <item><c>StyleAnimeFace</c>: a small pointed nose (pulled in toward its root, narrower, shorter), a smaller flatter mouth, a
    /// V-shaped lower jaw narrowing to a pointed, slightly longer chin. The neck, ears and the back of the head stay.</item>
    /// </list>
    /// The fields are smooth functions of the bind-pose position in the body frame (BodyBind: metres, +Y up, +Z forward), measured
    /// from landmarks found on the head itself (eye centres from the Eyes mesh, nose tip, mouth and chin from the face's midline),
    /// so they fit both bodies and any later head. Normals move with the exact Jacobian of the field. CharacterStyle wears them in
    /// the anime style (style offsets = 1) and puts the original meshes back for the realistic one.
    /// </summary>
    public static class AnimeFace
    {
        public const string FaceShape = "StyleAnimeFace", EyeShape = "StyleAnimeEyes";

        /// <summary>Landmarks of one head in the body frame.</summary>
        public sealed class Frame
        {
            public Vector3 eyeA, eyeB;   // eyeball centres
            public float eyeRadius;
            public Vector3 nose;         // nose tip
            public Vector3 mouth;        // between the lips
            public Vector3 chin;         // front of the chin
            public float eyeFrontZ;      // front of the corneas
            public float k;              // head size against the male head the numbers were set on (eye spacing / 65.5 mm)
            public Vector3 Eyes => 0.5f * (eyeA + eyeB);
            public override string ToString() =>
                $"eyes {eyeA * 1000f:F1} / {eyeB * 1000f:F1} r {eyeRadius * 1000f:F1}, nose {nose * 1000f:F1}, mouth {mouth * 1000f:F1}, chin {chin * 1000f:F1} (mm), k {k:F3}";
        }

        // ------------------------------------------------------------------ the fields

        static float Smooth(float a, float b, float x)
        {
            float t = Mathf.Clamp01((x - a) / (b - a));
            return t * t * (3f - 2f * t);
        }

        /// <summary>Big anime eyes: the eye region scaled round each eyeball's centre (more upward and downward than across).</summary>
        public static Vector3 EyeField(Frame f, Vector3 p)
        {
            float k = f.k;
            var d = Vector3.zero;
            foreach (var c in new[] { f.eyeA, f.eyeB })
            {
                var q = p - c;
                // above the eye the field ends sooner: the lids open up, the brows stay where they are
                float qy = q.y > 0f ? q.y * 1.3f : q.y;
                float dist = Mathf.Sqrt(q.x / 1.3f * (q.x / 1.3f) + qy * qy + q.z * 0.9f * (q.z * 0.9f));
                float w = 1f - Smooth(0.013f * k, 0.027f * k, dist);
                if (w <= 0f) continue;
                d += w * new Vector3(0.32f * q.x, 0.50f * q.y, 0f);
            }
            return d;
        }

        /// <summary>Shonen face: small pointed nose, smaller flatter mouth, V jaw and a pointed chin.</summary>
        public static Vector3 FaceField(Frame f, Vector3 p)
        {
            float k = f.k;
            var d = Vector3.zero;
            if ((p - f.Eyes).sqrMagnitude > 0.17f * k * (0.17f * k)) return d;

            // nose: pulled in toward its root, narrowed and shortened; nothing below the nostrils' base (the upper lip stays)
            var root = f.nose + new Vector3(0f, 0.003f, -0.020f) * k;
            var r = p - root;
            float wn = (1f - Smooth(0.016f * k, 0.030f * k, r.magnitude)) * Smooth(f.nose.y - 0.024f * k, f.nose.y - 0.012f * k, p.y);
            if (wn > 0f) d += wn * new Vector3(-0.55f * r.x, -0.25f * r.y - 0.12f * Mathf.Max(r.z, 0f), -0.50f * Mathf.Max(r.z, 0f)); // (tip down: nostrils hidden)

            // mouth: narrower and a little shorter, the lips flatter (only what is in front of the mouth's middle moves back, not the teeth)
            var mb = f.mouth - new Vector3(0f, 0f, 0.006f * k);
            var m = p - mb;
            float dm = Mathf.Sqrt(m.x / 1.7f * (m.x / 1.7f) + m.y * 1.1f * (m.y * 1.1f) + m.z * m.z);
            float wm = 1f - Smooth(0.016f * k, 0.032f * k, dm);
            if (wm > 0f) d += wm * new Vector3(-0.22f * m.x, -0.15f * m.y, -0.35f * Mathf.Max(m.z, 0f));

            // V jaw: the lower face narrows toward the midline, more and more down to the chin; the neck (well under the chin) and
            // what is behind the jaw's angle (ears, nape) stay
            float below = Smooth(f.nose.y, f.chin.y, p.y); // from the nose down: one long taper, no pinch at the mouth
            float under = Smooth(f.chin.y - 0.045f * k, f.chin.y - 0.012f * k, p.y);
            float front = Smooth(f.eyeFrontZ - 0.115f * k, f.eyeFrontZ - 0.060f * k, p.z);
            float a = 0.20f * below * under * front;
            d.x += -(p.x - f.Eyes.x) * a;

            // pointed chin, a little longer
            float wc = 1f - Smooth(0.008f * k, 0.030f * k, (p - f.chin).magnitude);
            if (wc > 0f) d += wc * new Vector3(0f, -0.005f * k, 0.0015f * k);
            return d;
        }

        // ------------------------------------------------------------------ landmarks

        static readonly Dictionary<Mesh, Frame> Frames = new();

        /// <summary>The landmarks of this character's head (cached per body mesh).</summary>
        public static Frame Measure(GameObject character)
        {
            var body = BodyBind.BodyRenderer(character);
            var bind = BodyBind.Of(body);
            if (bind == null) return null;
            if (Frames.TryGetValue(body.sharedMesh, out var known)) return known;
            var f = new Frame();
            var eyes = character.GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(r => r.name == "Eyes");
            bool fromMesh = false;
            if (eyes != null && eyes.sharedMesh != null && eyes.sharedMesh.isReadable)
            {
                var m = PersonalFace.PartToBody(eyes, eyes.sharedMesh, body, bind);
                if (m.HasValue)
                {
                    // the Eyes mesh is the front of two spheres: the middle of each side's extent, the radius from its width
                    var pts = eyes.sharedMesh.vertices.Select(v => m.Value.MultiplyPoint3x4(v)).ToArray();
                    Vector3 Centre(Func<Vector3, bool> side, out float radius, out float front)
                    {
                        var s = pts.Where(side).ToArray();
                        Vector3 lo = s[0], hi = s[0];
                        foreach (var v in s) { lo = Vector3.Min(lo, v); hi = Vector3.Max(hi, v); }
                        radius = 0.5f * (hi.x - lo.x);
                        front = hi.z;
                        return new Vector3(0.5f * (lo.x + hi.x), 0.5f * (lo.y + hi.y), hi.z - radius);
                    }
                    float midX = pts.Average(v => v.x);
                    if (pts.Any(v => v.x < midX) && pts.Any(v => v.x > midX))
                    {
                        f.eyeA = Centre(v => v.x < midX, out float ra, out float fa);
                        f.eyeB = Centre(v => v.x > midX, out float rb, out float fb);
                        f.eyeRadius = 0.5f * (ra + rb);
                        f.eyeFrontZ = Mathf.Max(fa, fb);
                        fromMesh = true;
                    }
                }
            }
            if (!fromMesh)
            {
                if (!bind.Has("LeftEye") || !bind.Has("RightEye")) return null;
                f.eyeA = bind.Bone("LeftEye");
                f.eyeB = bind.Bone("RightEye");
                f.eyeRadius = 0.0157f;
                f.eyeFrontZ = Mathf.Max(f.eyeA.z, f.eyeB.z) + f.eyeRadius;
            }
            f.k = Mathf.Clamp(Mathf.Abs(f.eyeA.x - f.eyeB.x) / 0.0655f, 0.7f, 1.4f);
            float midline = f.Eyes.x;
            var verts = bind.Vertices;

            // the face's midline profile: the most forward skin every 2 mm going down from the eyes
            const float step = 0.002f;
            int bins = 90; // 18 cm
            var front = new float[bins];
            for (int i = 0; i < bins; i++) front[i] = float.NegativeInfinity;
            foreach (var v in verts)
            {
                if (Mathf.Abs(v.x - midline) > 0.004f * f.k) continue;
                int b = Mathf.FloorToInt((f.Eyes.y - v.y) / step);
                if (b < 0 || b >= bins) continue;
                front[b] = Mathf.Max(front[b], v.z);
            }
            float Y(int b) => f.Eyes.y - (b + 0.5f) * step;
            // nose tip: the most forward point 12-50 mm under the eyes
            int nb = -1;
            for (int b = Mathf.RoundToInt(0.012f / step); b < Mathf.RoundToInt(0.050f / step); b++)
                if (nb < 0 || front[b] > front[nb]) nb = b;
            if (nb < 0 || float.IsInfinity(front[nb])) return null;
            f.nose = new Vector3(midline, Y(nb), front[nb]);
            // the chin's underside: going down, the last row whose front is still about as far out as the corneas
            int menton = nb;
            for (int b = nb + 1; b < bins; b++)
            {
                if (front[b] < f.eyeFrontZ - 0.010f * f.k) break;
                menton = b;
            }
            if (menton - nb < 10) return null; // no chin found under the nose
            int cb = Mathf.Max(nb + 1, menton - Mathf.RoundToInt(0.010f / step));
            f.chin = new Vector3(midline, Y(cb), front[cb]);
            int mb = nb + Mathf.RoundToInt(0.42f * (menton - nb));
            f.mouth = new Vector3(midline, Y(mb), front[mb]);
            Frames[body.sharedMesh] = f;
            return f;
        }

        // ------------------------------------------------------------------ meshes

        static readonly Dictionary<Mesh, Mesh> Copies = new();   // source mesh -> its copy with the two shapes
        static readonly HashSet<Mesh> Untouched = new();          // meshes the fields don't reach (no copy needed)

        public static bool Has(Mesh mesh) => mesh != null && mesh.GetBlendShapeIndex(FaceShape) >= 0;

        static Mesh Source(SkinnedMeshRenderer smr) =>
            smr.TryGetComponent<BeardCards>(out var cards) && !cards.IsShell ? cards.Source : smr.sharedMesh;

        /// <summary>Put the anime shapes on every mesh of the character that is near the head. Returns the renderers that changed
        /// mesh as (renderer, original). Copies are shared by every character with the same source mesh.</summary>
        public static List<(SkinnedMeshRenderer renderer, Mesh original)> Wear(GameObject character)
        {
            var changed = new List<(SkinnedMeshRenderer, Mesh)>();
            Sweep();
            var f = Measure(character);
            if (f == null) return changed;
            var body = BodyBind.BodyRenderer(character);
            var bind = BodyBind.Of(body);
            foreach (var smr in character.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var mesh = Source(smr);
                if (mesh == null || Has(mesh) || Untouched.Contains(mesh)) continue;
                if (!Copies.TryGetValue(mesh, out var copy) || copy == null)
                {
                    copy = mesh.isReadable ? Make(smr, mesh, smr == body, body, bind, f) : null;
                    if (copy == null)
                    {
                        Untouched.Add(mesh);
                        continue;
                    }
                    Copies[mesh] = copy;
                }
                Show(smr, copy);
                changed.Add((smr, mesh));
            }
            return changed;
        }

        /// <summary>Put the original mesh back where this renderer still shows the anime copy.</summary>
        public static void TakeOff(SkinnedMeshRenderer smr, Mesh original)
        {
            if (smr == null || original == null) return;
            var now = Source(smr);
            if (now != null && Copies.TryGetValue(original, out var copy) && now == copy) Show(smr, original);
        }

        static void Show(SkinnedMeshRenderer smr, Mesh mesh)
        {
            if (smr.TryGetComponent<BeardCards>(out var cards) && !cards.IsShell)
            {
                cards.SetSource(mesh);
                return;
            }
            var old = smr.sharedMesh;
            var weights = new float[old != null ? old.blendShapeCount : 0];
            for (int i = 0; i < weights.Length; i++) weights[i] = smr.GetBlendShapeWeight(i);
            smr.sharedMesh = mesh;
            for (int i = 0; i < mesh.blendShapeCount; i++) smr.SetBlendShapeWeight(i, i < weights.Length ? weights[i] : 0f);
        }

        /// <summary>Copies whose source mesh is gone (a personal face's copy, a removed part) go too.</summary>
        internal static void Sweep()
        {
            foreach (var key in Copies.Keys.Where(m => m == null).ToList())
            {
                var copy = Copies[key];
                Copies.Remove(key);
                Kill(copy);
            }
            Untouched.RemoveWhere(m => m == null);
            // landmarks of body meshes that are gone (a personal face's body copy each time the face changed)
            foreach (var key in Frames.Keys.Where(m => m == null).ToList()) Frames.Remove(key);
        }

        static void Kill(Mesh copy)
        {
            if (copy == null) return;
            BodyBind.Forget(copy);
            if (Application.isPlaying) UnityEngine.Object.Destroy(copy);
            else UnityEngine.Object.DestroyImmediate(copy);
        }

        /// <summary>
        /// Lets go of every anime copy no character shows now and forgets the landmarks and the "no copy needed" list (2026-12-07):
        /// the caches are keyed by the source meshes, so every hair and garment mesh an anime character ever wore stayed loaded
        /// (Resources.UnloadUnusedAssets could not free them). Called by SlopCharacters.ReleaseUnused; what is needed again is made again.
        /// </summary>
        public static void ReleaseUnused()
        {
            Sweep();
            var held = new HashSet<Mesh>();
            foreach (var smr in UnityEngine.Object.FindObjectsByType<SkinnedMeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (smr == null) continue;
                if (smr.sharedMesh != null) held.Add(smr.sharedMesh);
                if (smr.TryGetComponent<BeardCards>(out var cards) && cards.Source != null) held.Add(cards.Source);
            }
            // a personal face made on top of an anime copy puts that copy back when it goes
            foreach (var face in UnityEngine.Object.FindObjectsByType<PersonalFace>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (face != null) face.CollectHeldMeshes(held);
            foreach (var kv in Copies.ToList())
            {
                if (kv.Value != null && held.Contains(kv.Value)) continue;
                Copies.Remove(kv.Key);
                Kill(kv.Value);
            }
            Untouched.Clear();
            Frames.Clear();
        }

        static Mesh Make(SkinnedMeshRenderer smr, Mesh mesh, bool isBody, SkinnedMeshRenderer body, BodyBind bind, Frame f)
        {
            Matrix4x4 toBody;
            if (isBody) toBody = bind.meshToBody;
            else
            {
                var m = PersonalFace.PartToBody(smr, mesh, body, bind);
                if (!m.HasValue) return null;
                toBody = m.Value;
            }
            var toMesh = toBody.inverse;
            var verts = mesh.vertices;
            var normals = mesh.normals;
            bool hasNormals = normals != null && normals.Length == verts.Length;
            int n = verts.Length;
            var dFace = new Vector3[n];
            var dEye = new Vector3[n];
            var nFace = hasNormals ? new Vector3[n] : null;
            var nEye = hasNormals ? new Vector3[n] : null;
            float most = 0f;
            float reach = 0.18f * f.k;
            var eyes = f.Eyes;
            for (int i = 0; i < n; i++)
            {
                var p = toBody.MultiplyPoint3x4(verts[i]);
                if ((p - eyes).sqrMagnitude > reach * reach) continue;
                var a = FaceField(f, p);
                var b = EyeField(f, p);
                if (a.sqrMagnitude + b.sqrMagnitude < 1e-12f) continue;
                dFace[i] = toMesh.MultiplyVector(a);
                dEye[i] = toMesh.MultiplyVector(b);
                most = Mathf.Max(most, a.sqrMagnitude, b.sqrMagnitude);
                if (!hasNormals) continue;
                var nb = toBody.MultiplyVector(normals[i]).normalized;
                nFace[i] = toMesh.MultiplyVector(Moved(nb, p, q => FaceField(f, q))).normalized - normals[i].normalized;
                nEye[i] = toMesh.MultiplyVector(Moved(nb, p, q => EyeField(f, q))).normalized - normals[i].normalized;
            }
            if (most < 1e-4f * 1e-4f) return null; // less than 0.1 mm: not worth a copy
            var copy = UnityEngine.Object.Instantiate(mesh);
            copy.name = mesh.name + " (anime)";
            copy.hideFlags = HideFlags.DontSave;
            copy.AddBlendShapeFrame(FaceShape, 100f, dFace, nFace, null);
            copy.AddBlendShapeFrame(EyeShape, 100f, dEye, nEye, null);
            return copy;
        }

        /// <summary>A normal carried through the field: the inverse transpose of the field's Jacobian (central differences, 0.5 mm).</summary>
        static Vector3 Moved(Vector3 normal, Vector3 p, Func<Vector3, Vector3> field)
        {
            const float h = 0.0005f;
            var j = Matrix4x4.identity;
            for (int c = 0; c < 3; c++)
            {
                var e = Vector3.zero;
                e[c] = h;
                var col = (field(p + e) - field(p - e)) / (2f * h);
                col[c] += 1f;
                j.SetColumn(c, new Vector4(col.x, col.y, col.z, 0f));
            }
            var it = j.inverse.transpose;
            var moved = it.MultiplyVector(normal);
            return moved.sqrMagnitude > 1e-12f ? moved.normalized : normal;
        }
    }
}
