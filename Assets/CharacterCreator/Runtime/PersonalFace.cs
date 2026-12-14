using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SlopCreator.Characters
{
    /// <summary>
    /// A person's own face shape on top of the sliders (Photo Match part E): a smooth motion of the head measured in a photo by
    /// tools/photo_match/personal_fit.py. It is a sum of Gaussian bumps, one per control point of the tracked face, so any mesh can
    /// be moved by looking at where its vertices are in the bind pose: skin, brows, lashes, beards and hair move together, the
    /// eyeballs move as one piece with their lid rims, and the lids slide over the eyeballs.
    /// The math is the same as tools/photo_match/personal_field.py (change both together; the validation report compares them).
    /// It becomes two blendshapes on a copy of every mesh it moves, so it costs memory only on characters that have one (player,
    /// story characters), and works with every slider, expression and lip sync: <see cref="Shape"/>, and <see cref="LidShape"/>,
    /// the part that opens or closes the lids (it fades out while eyeBlink closes them: CharacterBlendshapes.LidAperture).
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public class PersonalFace : MonoBehaviour
    {
        public const string Shape = "FacePersonal", LidShape = "FacePersonalLids";

        [Tooltip("Control points of this head: Characters/<Body>/<Body>_personal_face.json, written by tools/photo_match/build_model.py")]
        public TextAsset rigFile;

        [SerializeField] PersonalFaceSetting worn = new PersonalFaceSetting();
        // what the copies replaced (kept so a saved scene finds its way back to the imported meshes)
        [SerializeField] List<Kept> kept = new List<Kept>();

        [Serializable]
        struct Kept
        {
            public SkinnedMeshRenderer renderer;
            public Mesh original;
            [NonSerialized] public Mesh copy;
        }

        Rig _rig;
        TextAsset _rigFrom;
        string _built = "";
        readonly HashSet<SkinnedMeshRenderer> _still = new HashSet<SkinnedMeshRenderer>(); // looked at, the face does not move them

        /// <summary>The meshes this face shows or will put back (its copies and what they replaced).</summary>
        internal void CollectHeldMeshes(HashSet<Mesh> into)
        {
            foreach (var k in kept)
            {
                if (k.original != null) into.Add(k.original);
                if (k.copy != null) into.Add(k.copy);
            }
        }

        /// <summary>Why the recipe's personal face is not shown (another head, no rig), or null.</summary>
        public string Problem { get; private set; }
        public PersonalFaceSetting Worn => worn;
        /// <summary>True when the character shows a personal face (at whatever strength).</summary>
        public bool Active => _built.Length > 0;

        // ------------------------------------------------------------------ rig

        /// <summary>The control points in the body frame (BodyBind: meters, +X = the character's right, +Y up, +Z forward).</summary>
        public sealed class Rig
        {
            public string id, body;
            public Vector3[] centres;
            public float[] sigmas;
            public Vector3[] eye = new Vector3[2];   // left (the character's own), right
            public float[] eyeRadius = new float[2];
            public Vector3[] samples;                // head vertices of the head the rig was made for
            public Vector3[] testCoefs, testPoints, testMotion, testLids; // reference values from personal_field.py
            public string testCoefsText;
            public Bounds reach;

            [Serializable]
            class File
            {
                public string id = "", body = "";
                public float[] centres, sigmas, eyes, samples, testPoints, testMotion, testLids;
                public string testCoefs = "";
            }

            public static Rig Parse(string json)
            {
                var f = JsonUtility.FromJson<File>(json);
                if (f?.centres == null || f.sigmas == null || f.eyes == null || f.sigmas.Length == 0 ||
                    f.centres.Length != 3 * f.sigmas.Length || f.eyes.Length != 8)
                    return null;
                var r = new Rig { id = f.id, body = f.body, centres = Points(f.centres), sigmas = f.sigmas, samples = Points(f.samples) };
                for (int e = 0; e < 2; e++)
                {
                    r.eye[e] = FromBlender(f.eyes[4 * e], f.eyes[4 * e + 1], f.eyes[4 * e + 2]);
                    r.eyeRadius[e] = f.eyes[4 * e + 3];
                }
                r.reach = new Bounds(r.centres[0], Vector3.zero);
                foreach (var c in r.centres) r.reach.Encapsulate(c);
                r.reach.Expand(2f * 4f * r.sigmas.Max());
                if (!string.IsNullOrEmpty(f.testCoefs))
                {
                    r.testCoefsText = f.testCoefs;
                    r.testCoefs = Decode(f.testCoefs);
                    r.testPoints = Points(f.testPoints);
                    r.testMotion = Points(f.testMotion);
                    r.testLids = Points(f.testLids);
                }
                return r;
            }

            static Vector3[] Points(float[] v)
            {
                if (v == null) return Array.Empty<Vector3>();
                var p = new Vector3[v.Length / 3];
                for (int i = 0; i < p.Length; i++) p[i] = FromBlender(v[3 * i], v[3 * i + 1], v[3 * i + 2]);
                return p;
            }

            /// <summary>Blender world (+X = the character's left, face toward -Y, Z up) -> body frame. Also for motions.</summary>
            public static Vector3 FromBlender(float x, float y, float z) => new Vector3(-x, z, -y);

            /// <summary>Coefficients as saved in recipes: base64 of little-endian int16, 0.01 mm, Blender axes.</summary>
            public static Vector3[] Decode(string base64)
            {
                if (string.IsNullOrEmpty(base64)) return null;
                byte[] b;
                try { b = Convert.FromBase64String(base64); }
                catch (FormatException) { return null; }
                var c = new Vector3[b.Length / 6];
                short At(int i) => (short)(b[2 * i] | (b[2 * i + 1] << 8));
                for (int i = 0; i < c.Length; i++) c[i] = FromBlender(At(3 * i) * 1e-5f, At(3 * i + 1) * 1e-5f, At(3 * i + 2) * 1e-5f);
                return c;
            }

            public Vector3 Evaluate(Vector3 p, Vector3[] coefs)
            {
                if (!reach.Contains(p)) return Vector3.zero;
                Vector3 d = Vector3.zero;
                for (int k = 0; k < centres.Length; k++)
                {
                    float a = (p - centres[k]).sqrMagnitude / (2f * sigmas[k] * sigmas[k]);
                    if (a < 14f) d += coefs[k] * Mathf.Exp(-a);
                }
                return d;
            }

            /// <summary>Motion of skin vertices (body frame): all of it, the part that opens or closes the lids, and how far each
            /// eyeball moves. Vertices must be unique positions (the eyeball motion averages over the lid rim).</summary>
            public void Deform(Vector3[] p, float[] headWeight, Vector3[] coefs, out Vector3[] motion, out Vector3[] lids, out Vector3[] eyeMotion)
            {
                motion = new Vector3[p.Length];
                lids = new Vector3[p.Length];
                eyeMotion = new Vector3[2];
                for (int i = 0; i < p.Length; i++)
                {
                    float w = Mathf.Clamp01(headWeight[i] * 1.5f);
                    if (w > 0f) motion[i] = Evaluate(p[i], coefs) * w;
                }
                for (int e = 0; e < 2; e++)
                {
                    var c = eye[e];
                    float r = eyeRadius[e];
                    float side = e == 0 ? -1f : 1f; // left = -X
                    Vector3 sum = Vector3.zero;
                    int n = 0;
                    for (int i = 0; i < p.Length; i++)
                    {
                        if (p[i].z <= c.z || (p[i] - c).sqrMagnitude > (r + 0.003f) * (r + 0.003f)) continue;
                        if (Mathf.Abs((p[i] - c).magnitude - r) >= 0.003f) continue;
                        sum += motion[i];
                        n++;
                    }
                    var t = n > 0 ? sum / n : Vector3.zero;
                    eyeMotion[e] = t;
                    for (int i = 0; i < p.Length; i++)
                    {
                        var v = p[i] - c;
                        if (v.sqrMagnitude > 0.03f * 0.03f) continue;
                        float dist = v.magnitude, off = Mathf.Abs(dist - r);
                        if (off < 0.002f)
                        {
                            // skin on the eyeball slides over it
                            var q = p[i] + motion[i] - (c + t);
                            var onBall = q * (dist / Mathf.Max(q.magnitude, 1e-6f));
                            motion[i] = Vector3.Lerp(c + t + onBall - p[i], motion[i], Smooth(0.0008f, 0.002f, off));
                        }
                        if (p[i].z > c.z - 0.004f && p[i].x * side > 0f)
                            lids[i] += (motion[i] - t) * (1f - Smooth(0.003f, 0.006f, off));
                    }
                }
            }

            static float Smooth(float a, float b, float x)
            {
                float t = Mathf.Clamp01((x - a) / (b - a));
                return t * t * (3f - 2f * t);
            }
        }

        public Rig CurrentRig
        {
            get
            {
                if (rigFile == null) return null;
                if (_rig == null || _rigFrom != rigFile)
                {
                    _rig = Rig.Parse(rigFile.text);
                    _rigFrom = rigFile;
                }
                return _rig;
            }
        }

        /// <summary>Null when the imported head is the one the rig was made for, else what differs.</summary>
        public static string CheckHead(Rig rig, BodyBind bind)
        {
            if (rig == null) return "no control points (run tools/photo_match/build_model.py --body Male|Female, then build_characters.ps1 -SkipBlender)";
            if (bind == null) return "no body mesh";
            float worst = 0f;
            foreach (var s in rig.samples)
            {
                float best = float.MaxValue;
                foreach (var v in bind.Vertices) best = Mathf.Min(best, (v - s).sqrMagnitude);
                worst = Mathf.Max(worst, Mathf.Sqrt(best));
            }
            return worst < 0.0002f ? null : $"the head has changed since the control points were made ({worst * 1000f:0.0} mm): rebuild the Photo Match model";
        }

        // ------------------------------------------------------------------ lifecycle

        void OnEnable()
        {
            if (!gameObject.scene.IsValid()) return;
            // a scene saved with a personal face comes back without the copies
            foreach (var k in kept)
                if (k.renderer != null && k.renderer.sharedMesh == null && k.original != null) k.renderer.sharedMesh = k.original;
            if (worn != null && worn.Has && _built.Length == 0) Refresh();
        }

        void OnDestroy()
        {
            foreach (var k in kept) Discard(k.copy);
            kept.Clear();
        }

        // ------------------------------------------------------------------ apply

        /// <summary>Show this personal face (null or empty: none). Returns false when it can't be shown (<see cref="Problem"/>).</summary>
        public bool Apply(PersonalFaceSetting setting)
        {
            worn = setting != null ? setting.Clone() : new PersonalFaceSetting();
            return Refresh();
        }

        public void SetStrength(float strength)
        {
            worn.strength = Mathf.Clamp01(strength);
            if (!Active || !TryGetComponent<CharacterBlendshapes>(out var shapes)) return;
            shapes.Set(Shape, worn.strength);
            shapes.Set(LidShape, worn.strength);
        }

        bool Refresh()
        {
            Problem = null;
            if (!gameObject.scene.IsValid()) return false; // never touch prefab assets
            if (!worn.Has)
            {
                Clear();
                return true;
            }
            var rig = CurrentRig;
            string key = worn.head + worn.coefs;
            if (key != _built) Clear();
            if (_built.Length == 0)
            {
                var body = BodyBind.BodyRenderer(gameObject);
                var bind = BodyBind.Of(body);
                var coefs = Rig.Decode(worn.coefs);
                Problem = rig != null && rig.id != worn.head
                    ? "this personal face was made for an older head: run Photo Match again"
                    : CheckHead(rig, bind);
                if (Problem == null && (coefs == null || coefs.Length != rig.centres.Length)) Problem = "the personal face data is damaged";
                if (Problem != null)
                {
                    Debug.LogWarning($"[PersonalFace] {name}: {Problem}");
                    return false;
                }
                _built = key;
                Build(GetComponentsInChildren<SkinnedMeshRenderer>(true));
            }
            SetStrength(worn.strength);
            return true;
        }

        /// <summary>New parts were attached (hair, beard): move them with the face too. Called by CharacterParts.</summary>
        public void Adopt(IEnumerable<SkinnedMeshRenderer> parts)
        {
            if (!Active) return;
            kept.RemoveAll(k =>
            {
                if (k.renderer != null) return false;
                Discard(k.copy);
                return true;
            });
            _still.RemoveWhere(r => r == null);
            Build(parts);
        }

        /// <summary>Parts being removed (CharacterParts.Remove): their copies go now. In play mode the part itself is destroyed at the
        /// end of the frame, so Adopt (same frame) still saw it alive and kept its copy (10-50 MB for hair) until the next attach.</summary>
        public void Forget(IEnumerable<SkinnedMeshRenderer> gone)
        {
            foreach (var r in gone)
            {
                if (r == null) continue;
                _still.Remove(r);
                kept.RemoveAll(k =>
                {
                    if (k.renderer != r) return false;
                    Discard(k.copy);
                    return true;
                });
            }
            _still.RemoveWhere(r => r == null);
        }

        /// <summary>Parts that are shown now and weren't before (the built-in beard). Called after the look was applied.</summary>
        public void AdoptShown()
        {
            if (Active) Adopt(GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(r => r.enabled && r.gameObject.activeInHierarchy));
        }

        void Clear()
        {
            bool any = kept.Count > 0;
            foreach (var k in kept)
            {
                if (k.renderer != null && k.original != null) Show(k.renderer, k.original);
                Discard(k.copy);
            }
            kept.Clear();
            _still.Clear();
            _built = "";
            if (any && TryGetComponent<CharacterBlendshapes>(out var shapes)) shapes.Build(true);
        }

        void Build(IEnumerable<SkinnedMeshRenderer> renderers)
        {
            var body = BodyBind.BodyRenderer(gameObject);
            // hidden parts wait (AdoptShown): copies are heavy
            var todo = renderers.Where(r => r != null && (r == body || (r.enabled && r.gameObject.activeInHierarchy)) &&
                !_still.Contains(r) && kept.All(k => k.renderer != r)).ToList();
            if (todo.Count == 0) return;
            FarShapes.RestoreAll(gameObject); // far copies off: this reads and copies the renderers' own meshes (FarShapes)
            var rig = CurrentRig;
            var coefs = Rig.Decode(worn.coefs);
            var bind = BodyBind.Of(body);
            var skin = Skin.Of(body, bind, rig, coefs);
            foreach (var smr in todo)
            {
                var mesh = Source(smr);
                var copy = mesh == null || !mesh.isReadable ? null
                    : smr == body ? BodyCopy(mesh, bind, skin) : PartCopy(smr, mesh, body, bind, rig, coefs, skin);
                if (copy == null)
                {
                    _still.Add(smr);
                    continue;
                }
                kept.Add(new Kept { renderer = smr, original = mesh, copy = copy });
                Show(smr, copy);
            }
            if (TryGetComponent<CharacterBlendshapes>(out var shapes)) shapes.Build(true); // finds the new shapes, re-applies the weights
        }

        static Mesh Source(SkinnedMeshRenderer smr) =>
            smr == null ? null : smr.TryGetComponent<BeardCards>(out var cards) && !cards.IsShell ? cards.Source : smr.sharedMesh;

        static void Show(SkinnedMeshRenderer smr, Mesh mesh)
        {
            if (smr.TryGetComponent<BeardCards>(out var cards) && !cards.IsShell)
            {
                cards.SetSource(mesh); // the cards show their own cut of it
                return;
            }
            var old = smr.sharedMesh;
            var weights = new float[old != null ? old.blendShapeCount : 0];
            for (int i = 0; i < weights.Length; i++) weights[i] = smr.GetBlendShapeWeight(i);
            smr.sharedMesh = mesh;
            for (int i = 0; i < mesh.blendShapeCount; i++) smr.SetBlendShapeWeight(i, i < weights.Length ? weights[i] : 0f);
        }

        static void Discard(Mesh mesh)
        {
            if (mesh == null) return;
            BodyBind.Forget(mesh);
            if (Application.isPlaying) Destroy(mesh);
            else DestroyImmediate(mesh);
        }

        // ------------------------------------------------------------------ the meshes

        /// <summary>How the head's skin moves: one entry per different vertex position near the face.</summary>
        sealed class Skin
        {
            public int[] weld;                 // Body vertex -> entry, -1 = too far away to move
            public int[] smooth;               // Body vertex -> shared normal (UV copies of one vertex; not skin that only touches it)
            public int smoothCount;
            public Vector3[] points, motion, lids, eyeMotion;

            public static Skin Of(SkinnedMeshRenderer body, BodyBind bind, Rig rig, Vector3[] coefs)
            {
                var mesh = body.sharedMesh;
                var verts = bind.Vertices;
                var head = HeadWeight(mesh, body.bones);
                var s = new Skin { weld = new int[verts.Length] };
                var ids = new Dictionary<Vector3Int, int>();
                var points = new List<Vector3>();
                var weights = new List<float>();
                for (int i = 0; i < verts.Length; i++)
                {
                    s.weld[i] = -1;
                    if (!rig.reach.Contains(verts[i])) continue;
                    var key = Vector3Int.RoundToInt(verts[i] * 1e6f);
                    if (!ids.TryGetValue(key, out int id))
                    {
                        ids[key] = id = points.Count;
                        points.Add(verts[i]);
                        weights.Add(head[i]);
                    }
                    s.weld[i] = id;
                }
                // the two sides of the nose's septum, the lips and the lids share positions but not normals: shade them apart
                var normals = mesh.normals;
                var groups = new Dictionary<(int, Vector3Int), int>();
                s.smooth = new int[verts.Length];
                for (int i = 0; i < verts.Length; i++)
                {
                    if (s.weld[i] < 0) continue;
                    var key = (s.weld[i], Vector3Int.RoundToInt(normals[i] * 50f));
                    if (!groups.TryGetValue(key, out int g)) groups[key] = g = groups.Count;
                    s.smooth[i] = g;
                }
                s.smoothCount = groups.Count;
                s.points = points.ToArray();
                rig.Deform(s.points, weights.ToArray(), coefs, out s.motion, out s.lids, out s.eyeMotion);
                return s;
            }
        }

        static readonly HashSet<string> HeadBones = new HashSet<string> { "Head", "Jaw", "LeftEye", "RightEye" };

        /// <summary>How much each vertex is skinned to the head, 0..1.</summary>
        public static float[] HeadWeight(Mesh mesh, Transform[] bones)
        {
            var head = bones.Select(b => b != null && HeadBones.Contains(b.name)).ToArray();
            var counts = mesh.GetBonesPerVertex();
            var all = mesh.GetAllBoneWeights();
            var w = new float[mesh.vertexCount];
            int at = 0;
            for (int i = 0; i < counts.Length; i++)
                for (int j = 0; j < counts[i]; j++, at++)
                    if (all[at].boneIndex < head.Length && head[all[at].boneIndex]) w[i] += all[at].weight;
            return w;
        }

        static Mesh BodyCopy(Mesh mesh, BodyBind bind, Skin skin)
        {
            int n = mesh.vertexCount;
            var toMesh = bind.meshToBody.inverse;
            var open = new Vector3[skin.points.Length]; // the motion with the lids left where the eyeball takes them
            for (int i = 0; i < open.Length; i++) open[i] = skin.motion[i] - skin.lids[i];
            var n0 = Normals(mesh, skin, null);
            var n1 = Normals(mesh, skin, open);
            var n2 = Normals(mesh, skin, skin.motion);
            // the mesh's own normals say which way is out, whatever the triangle winding
            var own = mesh.normals;
            float agree = 0f;
            for (int i = 0; i < n; i += 3)
                if (skin.weld[i] >= 0) agree += Vector3.Dot(n0[skin.smooth[i]], bind.meshToBody.MultiplyVector(own[i]));
            float outward = agree < 0f ? -Scale(bind) : Scale(bind);
            var dv = new Vector3[n];
            var dn = new Vector3[n];
            var lv = new Vector3[n];
            var ln = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                int id = skin.weld[i];
                if (id < 0) continue;
                dv[i] = toMesh.MultiplyVector(open[id]);
                lv[i] = toMesh.MultiplyVector(skin.lids[id]);
                int g = skin.smooth[i];
                // folded or degenerate skin (inside the nostrils) has no usable normal of its own: leave its shading alone
                if (Vector3.Dot(n0[g] * outward, bind.meshToBody.MultiplyVector(own[i])) < 0.8f * Scale(bind) * Scale(bind)) continue;
                dn[i] = toMesh.MultiplyVector(n1[g] - n0[g]) * outward;
                ln[i] = toMesh.MultiplyVector(n2[g] - n1[g]) * outward;
            }
            var copy = Copy(mesh);
            copy.AddBlendShapeFrame(Shape, 100f, dv, dn, null);
            copy.AddBlendShapeFrame(LidShape, 100f, lv, ln, null);
            return copy;
        }

        /// <summary>Meters per mesh unit (normals are directions: their change must not be scaled).</summary>
        static float Scale(BodyBind bind) => Mathf.Pow(Mathf.Abs(bind.meshToBody.determinant), 1f / 3f);

        /// <summary>Angle-weighted normals of the smooth groups (body frame), moved by d or as they are.</summary>
        static Vector3[] Normals(Mesh mesh, Skin skin, Vector3[] d)
        {
            var sum = new Vector3[skin.smoothCount];
            // in millimeters: Unity's normalized gives zero for anything shorter than 1e-5, and skin triangles are 2 mm
            Vector3 P(int id) => (d != null ? skin.points[id] + d[id] : skin.points[id]) * 1000f;
            for (int sm = 0; sm < mesh.subMeshCount; sm++)
            {
                var tris = mesh.GetTriangles(sm);
                for (int t = 0; t < tris.Length; t += 3)
                {
                    int a = skin.weld[tris[t]], b = skin.weld[tris[t + 1]], c = skin.weld[tris[t + 2]];
                    if (a < 0 || b < 0 || c < 0 || a == b || b == c || a == c) continue;
                    Vector3 pa = P(a), pb = P(b), pc = P(c);
                    var nrm = Vector3.Cross(pb - pa, pc - pa);
                    float area = nrm.magnitude;
                    if (area < 1e-6f) continue;
                    nrm /= area;
                    sum[skin.smooth[tris[t]]] += nrm * Vector3.Angle(pb - pa, pc - pa);
                    sum[skin.smooth[tris[t + 1]]] += nrm * Vector3.Angle(pa - pb, pc - pb);
                    sum[skin.smooth[tris[t + 2]]] += nrm * Vector3.Angle(pa - pc, pb - pc);
                }
            }
            for (int i = 0; i < sum.Length; i++) sum[i] = sum[i].normalized;
            return sum;
        }

        static Mesh PartCopy(SkinnedMeshRenderer smr, Mesh mesh, SkinnedMeshRenderer body, BodyBind bind, Rig rig, Vector3[] coefs, Skin skin)
        {
            var toBody = PartToBody(smr, mesh, body, bind);
            if (toBody == null) return null;
            var m = toBody.Value;
            var p = mesh.vertices;
            for (int i = 0; i < p.Length; i++) p[i] = m.MultiplyPoint3x4(p[i]);
            var d = new Vector3[p.Length];
            Vector3[] lid = null;
            string part = smr.name;
            if (part == "Eyes")
            {
                for (int i = 0; i < p.Length; i++) d[i] = skin.eyeMotion[p[i].x < 0f ? 0 : 1];
            }
            else if (part.StartsWith("Teeth", StringComparison.Ordinal) || part == "Tongue")
            {
                var mean = Vector3.zero;
                foreach (var q in p) mean += rig.Evaluate(q, coefs);
                mean /= Mathf.Max(1, p.Length);
                for (int i = 0; i < d.Length; i++) d[i] = mean;
            }
            else if (part.StartsWith("Lashes", StringComparison.Ordinal))
            {
                lid = new Vector3[p.Length];
                WithTheLids(p, skin, d, lid, rig);
            }
            else
            {
                var head = HeadWeight(mesh, smr.bones);
                for (int i = 0; i < p.Length; i++)
                {
                    float w = Mathf.Clamp01(head[i] * 1.5f);
                    if (w > 0f) d[i] = rig.Evaluate(p[i], coefs) * w;
                }
            }
            float most = 0f;
            foreach (var v in d) most = Mathf.Max(most, v.sqrMagnitude);
            // less than 0.1 mm (hair, which is heavy and never fits that tightly: 0.8 mm): not worth a copy
            float worth = part.StartsWith("Hair:", StringComparison.Ordinal) ? 8e-4f : 1e-4f;
            if (most < worth * worth) return null;
            var toMesh = m.inverse;
            for (int i = 0; i < d.Length; i++)
            {
                if (lid != null)
                {
                    d[i] -= lid[i];
                    lid[i] = toMesh.MultiplyVector(lid[i]);
                }
                d[i] = toMesh.MultiplyVector(d[i]);
            }
            var copy = Copy(mesh);
            copy.AddBlendShapeFrame(Shape, 100f, d, null, null);
            if (lid != null) copy.AddBlendShapeFrame(LidShape, 100f, lid, null, null);
            return copy;
        }

        /// <summary>Lashes: carried by the four nearest skin points around the eye.</summary>
        static void WithTheLids(Vector3[] p, Skin skin, Vector3[] d, Vector3[] lid, Rig rig)
        {
            var near = Enumerable.Range(0, skin.points.Length)
                .Where(i => (skin.points[i] - rig.eye[0]).sqrMagnitude < 0.04f * 0.04f || (skin.points[i] - rig.eye[1]).sqrMagnitude < 0.04f * 0.04f).ToArray();
            if (near.Length < 4) return;
            var best = new int[4];
            var dist = new float[4];
            for (int i = 0; i < p.Length; i++)
            {
                for (int j = 0; j < 4; j++) dist[j] = float.MaxValue;
                foreach (int s in near)
                {
                    float q = (skin.points[s] - p[i]).sqrMagnitude;
                    for (int j = 0; j < 4; j++)
                        if (q < dist[j])
                        {
                            for (int l = 3; l > j; l--) { dist[l] = dist[l - 1]; best[l] = best[l - 1]; }
                            dist[j] = q;
                            best[j] = s;
                            break;
                        }
                }
                float sum = 0f;
                for (int j = 0; j < 4; j++)
                {
                    float w = 1f / Mathf.Pow(Mathf.Sqrt(dist[j]) + 2e-4f, 2f);
                    sum += w;
                    d[i] += skin.motion[best[j]] * w;
                    lid[i] += skin.lids[best[j]] * w;
                }
                d[i] /= sum;
                lid[i] /= sum;
            }
        }

        /// <summary>Mesh space of a part -> body frame, through a bone both meshes are skinned to (one bind pose for all).</summary>
        internal static Matrix4x4? PartToBody(SkinnedMeshRenderer smr, Mesh mesh, SkinnedMeshRenderer body, BodyBind bind)
        {
            var bodyBinds = body.sharedMesh.bindposes;
            var binds = mesh.bindposes;
            var bodyBones = new Dictionary<string, int>();
            for (int i = 0; i < body.bones.Length && i < bodyBinds.Length; i++)
                if (body.bones[i] != null) bodyBones[body.bones[i].name] = i;
            int At(Func<string, bool> ok) => Array.FindIndex(smr.bones, b => b != null && bodyBones.ContainsKey(b.name) && ok(b.name));
            int j = At(b => b == "Head");
            if (j < 0) j = At(HeadBones.Contains);
            if (j < 0) j = At(_ => true);
            if (j < 0 || j >= binds.Length) return null;
            return bind.meshToBody * bodyBinds[bodyBones[smr.bones[j].name]].inverse * binds[j];
        }

        static Mesh Copy(Mesh mesh)
        {
            var copy = Instantiate(mesh);
            copy.name = mesh.name + " (personal)";
            copy.hideFlags = HideFlags.DontSave;
            return copy;
        }

        // ------------------------------------------------------------------ check (validation report)

        /// <summary>Compare this component's math with the reference values written by personal_field.py, on the Body mesh.
        /// Returns null when they agree, else what is wrong; the summary has the numbers.</summary>
        public string SelfCheck(out string summary)
        {
            summary = "";
            var rig = CurrentRig;
            var body = BodyBind.BodyRenderer(gameObject);
            var bind = BodyBind.Of(body);
            string head = CheckHead(rig, bind);
            if (head != null) return head;
            if (rig.testCoefs == null || rig.testCoefs.Length != rig.centres.Length) return "the rig has no reference values: rebuild the Photo Match model";
            var skin = Skin.Of(body, bind, rig, rig.testCoefs);
            float worst = 0f, worstLid = 0f, most = 0f;
            for (int i = 0; i < rig.testPoints.Length; i++)
            {
                int at = 0;
                float best = float.MaxValue;
                for (int s = 0; s < skin.points.Length; s++)
                {
                    float q = (skin.points[s] - rig.testPoints[i]).sqrMagnitude;
                    if (q < best) { best = q; at = s; }
                }
                worst = Mathf.Max(worst, (skin.motion[at] - rig.testMotion[i]).magnitude);
                worstLid = Mathf.Max(worstLid, (skin.lids[at] - rig.testLids[i]).magnitude);
                most = Mathf.Max(most, rig.testMotion[i].magnitude);
            }
            // nothing below the head may move (the neck seam), and a blink must close: with the lid part faded out, the lids ride on the eyeball
            float neck = 0f;
            var weights = HeadWeight(body.sharedMesh, body.bones);
            for (int i = 0; i < skin.weld.Length; i++)
                if (skin.weld[i] >= 0 && weights[i] <= 0f) neck = Mathf.Max(neck, skin.motion[skin.weld[i]].magnitude);
            float lidGap = 0f;
            for (int e = 0; e < 2; e++)
                for (int s = 0; s < skin.points.Length; s++)
                {
                    var v = skin.points[s] - rig.eye[e];
                    if (v.z <= 0f || Mathf.Abs(v.magnitude - rig.eyeRadius[e]) > 0.002f) continue;
                    lidGap = Mathf.Max(lidGap, (skin.motion[s] - skin.lids[s] - skin.eyeMotion[e]).magnitude);
                }
            summary = $"{rig.centres.Length} points, rig {rig.id}; against personal_field.py: {worst * 1000f:0.000} mm (lids {worstLid * 1000f:0.000} mm) of up to " +
                      $"{most * 1000f:0.0} mm; neck {neck * 1000f:0.000} mm; closed lids off the eyeball's motion {lidGap * 1000f:0.000} mm";
            if (worst > 0.0001f || worstLid > 0.0001f) return "the C# field differs from personal_field.py";
            if (neck > 1e-5f) return "it moves the neck";
            return lidGap > 0.0003f ? "a blink would not close" : null;
        }
    }
}
