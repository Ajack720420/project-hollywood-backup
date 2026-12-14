using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SlopCreator.Characters
{
    /// <summary>
    /// The facial hair a man has in his photo (Photo Match, tools/photo_match/photo_beard.py): a map over the face's part of the body
    /// texture with the hair's paint, how closely it covers the skin and how long it is. The paint goes under the decals (CharacterDecals);
    /// this grows fur shells out of the skin as far as the hair is long (Wear), and the shell shader (_PHOTO_BEARD) shows them where the map
    /// has hair, per pixel: any beard shape out of the one full beard model, which lends its area, hair texture, weights and blendshapes.
    /// </summary>
    public static class PhotoBeard
    {
        /// <summary>recipe.beard.style of a beard from a photo (not one of BeardStyles: it has no fixed zones).</summary>
        public const string Style = "photo";
        /// <summary>The model it is cut from.</summary>
        public const string ModelStyle = "full";

        // make_hair.py beard_volume / CharacterPipeline.SetShellBlend: vertex R of a shell that grows everywhere
        const float ShellBase = 0.94f, ShellSpan = 0.78f;
        const float MinCover = 0.08f, MinLength = 0.0009f; // (the shader fades hair out below 1.8 mm: paint alone)
        const float Straight = 0.007f;          // hair longer than this bends down
        const float Gap = 0.0006f;              // shells this far apart read as strands, not as dots
        const int MinShells = 8, MaxShells = 24, MaxVertices = 18000;
        const float Tile = 0.015f, Curl = 0.0004f, CurlTurn = 0.0045f; // the hair texture's size, and how hair longer than stubble winds

        const float Unmoved = 2e-5f;

        static readonly int MapId = Shader.PropertyToID("_PhotoBeardMap"), ShellCountId = Shader.PropertyToID("_ShellCount");
        const string Keyword = "_PHOTO_BEARD";

        public static bool Wanted(CharacterRecipe r) =>
            r != null && r.bodyType != "Female" && r.photoBeard != null && r.photoBeard.Has && r.beard != null && r.beard.style == Style;

        /// <summary>The photo's beard on this character: shells grown out of the skin of the full beard model's area (its base, hair texture,
        /// weights and blendshapes), as long as the hair is, plus the material that shows them where the photo has hair. False when nothing
        /// stands off the skin (stubble: paint only).</summary>
        public static bool Wear(CharacterParts parts, string slot, GameObject model, SkinnedMeshRenderer body, PhotoBeardSetting photo)
        {
            // per grown mesh (a model of several renderers got the LAST renderer's shells and lengths on all of them)
            var grown = new Dictionary<Mesh, (int shells, Shells hair)>();
            var made = parts.Attach(slot, model, src =>
            {
                var mesh = Grow(src, body, photo, out int n, out var h);
                if (mesh != null) grown[mesh] = (n, h);
                return mesh;
            });
            foreach (var smr in made)
            {
                var own = smr.GetComponent<OwnedMesh>();
                grown.TryGetValue(own.mesh, out var g);
                int shells = g.shells;
                own.hair = g.hair;
                own.map = LoadMap(photo.jpg);
                own.material = new Material(smr.sharedMaterial) { name = smr.sharedMaterial.name + " (photo)", hideFlags = HideFlags.DontSave };
                own.material.EnableKeyword(Keyword);
                own.material.SetTexture(MapId, own.map);
                own.material.SetFloat(ShellCountId, shells);
                smr.sharedMaterials = Enumerable.Repeat(own.material, smr.sharedMaterials.Length).ToArray();
                if (smr.GetComponent<BeardCards>() == null) smr.gameObject.AddComponent<BeardCards>();
            }
            return made.Count > 0;
        }

        /// <summary>Another length for the beard being worn (the creator's slider): moves its shells, nothing is built again.</summary>
        public static bool Trim(CharacterParts parts, string slot, float length)
        {
            bool done = false;
            foreach (var smr in parts.Get(slot))
            {
                if (smr == null || !smr.TryGetComponent<OwnedMesh>(out var own) || own.hair == null) continue;
                own.hair.Apply(smr.sharedMesh, length); // (with a personal face on: a copy, its vertices are the same)
                if (own.mesh != null && own.mesh != smr.sharedMesh) own.hair.Apply(own.mesh, length);
                done = true;
            }
            return done;
        }

        /// <summary>Where every shell vertex grows from, to move them when the length changes.</summary>
        public sealed class Shells
        {
            public Vector3[] point, normal;     // on the skin, body frame
            public float[] reach;               // along the hair at length 1 (m)
            public List<Vector4> map;
            public Matrix4x4 toMesh;

            public void Apply(Mesh mesh, float trim)
            {
                if (mesh == null || mesh.vertexCount != point.Length) return;
                trim = Mathf.Clamp(trim, 0f, 2f);
                var v = new Vector3[point.Length];
                for (int i = 0; i < v.Length; i++)
                {
                    float d = reach[i] * trim;
                    var lie = (normal[i] * 0.35f + Vector3.down * 0.65f).normalized;
                    v[i] = toMesh.MultiplyPoint3x4(point[i] + normal[i] * (0.00015f + Mathf.Min(d, Straight)) + lie * Mathf.Max(0f, d - Straight));
                    var m = map[i];
                    m.w = trim;
                    map[i] = m;
                }
                mesh.vertices = v;
                mesh.SetUVs(3, map);
                mesh.RecalculateBounds();
            }
        }

        static Mesh Grow(SkinnedMeshRenderer model, SkinnedMeshRenderer body, PhotoBeardSetting photo, out int shells, out Shells hair)
        {
            shells = MinShells;
            hair = null;
            var full = model != null ? model.sharedMesh : null;
            var bind = BodyBind.Of(body);
            if (full == null || !full.isReadable || bind == null || photo == null || !photo.Has) return null;
            var toBody = PersonalFace.PartToBody(model, full, body, bind);
            var maps = LoadMap(photo.jpg);
            if (toBody == null || maps == null) return null;
            try
            {
                return Build(full, toBody.Value, body, bind, maps, photo, ref shells, ref hair);
            }
            finally
            {
                Kill(maps);
            }
        }

        struct Root
        {
            public Vector3 point, normal;       // on the skin, body frame
            public Vector4 map;                 // where in the photo's map (0..1), z = strength, w = length
            public float cover, length;
        }

        static Mesh Build(Mesh full, Matrix4x4 toBody, SkinnedMeshRenderer body, BodyBind bind, Texture2D maps, PhotoBeardSetting photo, ref int shells,
            ref Shells hair)
        {
            int n = full.vertexCount;
            var p = full.vertices;
            var col = full.colors;
            if (col.Length != n) return null;
            var isBase = col.Select(c => c.g < 0.03f).ToArray();
            var bounds = new Bounds();
            bool any = false;
            for (int i = 0; i < n; i++)
            {
                if (!isBase[i]) continue;
                p[i] = toBody.MultiplyPoint3x4(p[i]);
                if (!any) bounds = new Bounds(p[i], Vector3.zero);
                else bounds.Encapsulate(p[i]);
                any = true;
            }
            if (!any) return null;
            bounds.Expand(0.03f);
            var skin = new SkinPatch(body.sharedMesh, bind, bounds);
            if (skin.Count == 0) return null;

            float strength = Mathf.Clamp01(photo.strength);
            var roots = new Root[n];
            for (int i = 0; i < n; i++)
            {
                if (!isBase[i]) continue;
                var r = new Root();
                skin.Closest(p[i], out r.point, out r.normal, out var uv);
                r.map = new Vector4((uv.x - photo.rect.x) / photo.rect.z, (uv.y - photo.rect.y) / photo.rect.w, strength, 1f);
                bool inside = r.map.x > 0f && r.map.y > 0f && r.map.x < 1f && r.map.y < 1f;
                var m = inside ? maps.GetPixelBilinear(r.map.x, r.map.y) : new Color(1f, 0f, 0f);
                r.cover = inside ? m.g * strength : -1f;
                r.length = m.b * photo.maxLength;
                roots[i] = r;
            }

            // the part of the base that has hair standing off it, and how many shells each triangle of it needs
            var src = full.triangles;
            var tris = new List<int>();
            float longest = 0f;
            for (int k = 0; k < src.Length; k += 3)
            {
                int a = src[k], b = src[k + 1], c = src[k + 2];
                if (!isBase[a] || !isBase[b] || !isBase[c]) continue;
                if (Mathf.Min(roots[a].cover, Mathf.Min(roots[b].cover, roots[c].cover)) < 0f) continue; // off the map (another part of the texture)
                if (Mathf.Max(roots[a].cover, Mathf.Max(roots[b].cover, roots[c].cover)) < MinCover) continue;
                float l = Mathf.Max(roots[a].length, Mathf.Max(roots[b].length, roots[c].length));
                if (l < MinLength) continue;
                longest = Mathf.Max(longest, l);
                tris.Add(a);
                tris.Add(b);
                tris.Add(c);
            }
            if (tris.Count == 0) return null;
            int area = tris.Distinct().Count();
            shells = Mathf.Clamp(Mathf.RoundToInt(longest / Gap), MinShells, Mathf.Clamp(MaxVertices / area, MinShells, MaxShells));

            var slot = new int[n * shells];     // vertex + 1 of (base vertex, shell)
            var order = new List<int>();        // that pair, per vertex
            var index = new List<int>();
            for (int s = 0; s < shells; s++)    // inside out: they are blended in this order
                for (int k = 0; k < tris.Count; k += 3)
                {
                    float l = Mathf.Max(roots[tris[k]].length, Mathf.Max(roots[tris[k + 1]].length, roots[tris[k + 2]].length));
                    int step = Mathf.Max(1, Mathf.FloorToInt((shells - 1) / Mathf.Max(MinShells - 1, l / Gap)));
                    if (s % step != 0 && s != shells - 1) continue; // short hair: fewer of them are as close together
                    for (int j = 0; j < 3; j++)
                    {
                        int id = tris[k + j] * shells + s;
                        if (slot[id] == 0)
                        {
                            order.Add(id);
                            slot[id] = order.Count;
                        }
                        index.Add(slot[id] - 1);
                    }
                }

            int kept = order.Count;
            hair = new Shells { point = new Vector3[kept], normal = new Vector3[kept], reach = new float[kept], map = new List<Vector4>(kept), toMesh = toBody.inverse };
            Vector3[] nrm = full.normals, outN = new Vector3[kept];
            Vector4[] tan = full.tangents, outT = new Vector4[kept];
            var bones = full.boneWeights;
            var outB = new BoneWeight[kept];
            var uv0 = full.uv;
            var outUV = new Vector2[kept];
            var outC = new Color[kept];
            for (int i = 0; i < kept; i++)
            {
                int v = order[i] / shells, s = order[i] % shells;
                var r = roots[v];
                float g = s / (shells - 1f), d = g * r.length;
                hair.point[i] = r.point;
                hair.normal[i] = r.normal;
                hair.reach[i] = d;
                outN[i] = nrm[v];
                outT[i] = tan[v];
                outB[i] = bones[v];
                float wind = Curl / Tile * Smooth(0.001f, 0.006f, d);
                float turn = 2f * Mathf.PI * (d / CurlTurn + uv0[v].x * 2.3f + uv0[v].y * 1.7f);
                outUV[i] = uv0[v] + wind * new Vector2(Mathf.Cos(turn), Mathf.Sin(turn));
                hair.map.Add(r.map);
                outC[i] = new Color(Mathf.Max(ShellBase - ShellSpan * g, 0.05f) * Smooth(0.1f, 0.6f, r.cover), g, col[v].b, 1f);
            }
            var mesh = new Mesh { name = full.name + " (photo)", hideFlags = HideFlags.DontSave };
            if (kept > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.vertices = hair.point;
            mesh.normals = outN;
            mesh.tangents = outT;
            mesh.colors = outC;
            mesh.uv = outUV;
            mesh.SetUVs(1, Enumerable.Repeat(new Vector2(1f, 1f), kept).ToList()); // zone weights (BeardCards, the shell shader): full growth
            mesh.SetUVs(2, Enumerable.Repeat(new Vector2(1f, 0f), kept).ToList());
            mesh.boneWeights = outB;
            mesh.bindposes = full.bindposes;
            mesh.subMeshCount = full.subMeshCount;
            mesh.SetTriangles(index, 0, false);
            hair.Apply(mesh, photo.length);
            var dv = new Vector3[n];
            var part = new Vector3[kept];
            var bases = tris.Distinct().ToArray();
            for (int b = 0; b < full.blendShapeCount; b++)
                for (int f = 0; f < full.GetBlendShapeFrameCount(b); f++)
                {
                    full.GetBlendShapeFrameVertices(b, f, dv, null, null);
                    float most = 0f;
                    foreach (int v in bases) most = Mathf.Max(most, dv[v].sqrMagnitude);
                    if (most < Unmoved * Unmoved) break; // a shape that does nothing here (the eyes, the ears...)
                    for (int i = 0; i < kept; i++)
                    {
                        var d = dv[order[i] / shells];
                        part[i] = d.sqrMagnitude < Unmoved * Unmoved ? Vector3.zero : d; // zeros cost nothing
                    }
                    mesh.AddBlendShapeFrame(full.GetBlendShapeName(b), full.GetBlendShapeFrameWeight(b, f), part, null, null);
                }
            return mesh;
        }

        static float Smooth(float a, float b, float x)
        {
            float t = Mathf.Clamp01((x - a) / (b - a));
            return t * t * (3f - 2f * t);
        }

        /// <summary>A map saved in a recipe (base64 JPEG), linear, or null.</summary>
        public static Texture2D LoadMap(string base64)
        {
            if (string.IsNullOrEmpty(base64)) return null;
            byte[] bytes;
            try { bytes = Convert.FromBase64String(base64); }
            catch (FormatException) { return null; }
            var tex = new Texture2D(2, 2, TextureFormat.RGB24, true, true)
            {
                name = "photo map", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, hideFlags = HideFlags.HideAndDontSave,
            };
            if (tex.LoadImage(bytes)) return tex;
            Kill(tex);
            return null;
        }

        public static void Kill(UnityEngine.Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(o);
            else UnityEngine.Object.DestroyImmediate(o);
        }

        /// <summary>The body's skin inside a box (body frame): closest point, its normal and texture coordinates.</summary>
        sealed class SkinPatch
        {
            const float Cell = 0.006f;
            readonly List<int> _tris = new List<int>();
            readonly Vector3[] _v, _n;
            readonly Vector2[] _uv;
            readonly Dictionary<Vector3Int, List<int>> _cells = new Dictionary<Vector3Int, List<int>>();

            public int Count => _tris.Count / 3;

            public SkinPatch(Mesh mesh, BodyBind bind, Bounds box)
            {
                _v = bind.Vertices;
                _uv = mesh.uv;
                _n = mesh.normals;
                for (int i = 0; i < _n.Length; i++) _n[i] = bind.meshToBody.MultiplyVector(_n[i]).normalized * 1f;
                var t = mesh.GetTriangles(0); // slot 0 = skin
                for (int k = 0; k < t.Length; k += 3)
                {
                    if (!box.Contains(_v[t[k]]) && !box.Contains(_v[t[k + 1]]) && !box.Contains(_v[t[k + 2]])) continue;
                    int id = _tris.Count / 3;
                    _tris.Add(t[k]);
                    _tris.Add(t[k + 1]);
                    _tris.Add(t[k + 2]);
                    var lo = Vector3.Min(_v[t[k]], Vector3.Min(_v[t[k + 1]], _v[t[k + 2]]));
                    var hi = Vector3.Max(_v[t[k]], Vector3.Max(_v[t[k + 1]], _v[t[k + 2]]));
                    var a = Vector3Int.FloorToInt(lo / Cell);
                    var b = Vector3Int.FloorToInt(hi / Cell);
                    for (int x = a.x; x <= b.x; x++)
                        for (int y = a.y; y <= b.y; y++)
                            for (int z = a.z; z <= b.z; z++)
                            {
                                var key = new Vector3Int(x, y, z);
                                if (!_cells.TryGetValue(key, out var list)) _cells[key] = list = new List<int>();
                                list.Add(id);
                            }
                }
            }

            public void Closest(Vector3 p, out Vector3 point, out Vector3 normal, out Vector2 uv)
            {
                point = p;
                normal = Vector3.forward;
                uv = new Vector2(-1f, -1f);
                float best = float.MaxValue;
                var c = Vector3Int.FloorToInt(p / Cell);
                for (int r = 0; r <= 4; r++)
                {
                    for (int x = -r; x <= r; x++)
                        for (int y = -r; y <= r; y++)
                            for (int z = -r; z <= r; z++)
                            {
                                if (Mathf.Max(Mathf.Abs(x), Mathf.Max(Mathf.Abs(y), Mathf.Abs(z))) != r) continue;
                                if (!_cells.TryGetValue(c + new Vector3Int(x, y, z), out var list)) continue;
                                foreach (int id in list)
                                {
                                    int ia = _tris[3 * id], ib = _tris[3 * id + 1], ic = _tris[3 * id + 2];
                                    var w = Bary(p, _v[ia], _v[ib], _v[ic]);
                                    var q = _v[ia] * w.x + _v[ib] * w.y + _v[ic] * w.z;
                                    float d = (q - p).sqrMagnitude;
                                    if (d >= best) continue;
                                    best = d;
                                    point = q;
                                    normal = (_n[ia] * w.x + _n[ib] * w.y + _n[ic] * w.z).normalized;
                                    uv = _uv[ia] * w.x + _uv[ib] * w.y + _uv[ic] * w.z;
                                }
                            }
                    if (best < r * Cell * r * Cell) return; // nothing further out can be closer
                }
            }

            /// <summary>Barycentrics of the closest point on a triangle (Ericson, Real-Time Collision Detection).</summary>
            static Vector3 Bary(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
            {
                Vector3 ab = b - a, ac = c - a, ap = p - a;
                float d1 = Vector3.Dot(ab, ap), d2 = Vector3.Dot(ac, ap);
                if (d1 <= 0f && d2 <= 0f) return new Vector3(1, 0, 0);
                var bp = p - b;
                float d3 = Vector3.Dot(ab, bp), d4 = Vector3.Dot(ac, bp);
                if (d3 >= 0f && d4 <= d3) return new Vector3(0, 1, 0);
                float vc = d1 * d4 - d3 * d2;
                if (vc <= 0f && d1 >= 0f && d3 <= 0f)
                {
                    float v = d1 / (d1 - d3);
                    return new Vector3(1 - v, v, 0);
                }
                var cp = p - c;
                float d5 = Vector3.Dot(ab, cp), d6 = Vector3.Dot(ac, cp);
                if (d6 >= 0f && d5 <= d6) return new Vector3(0, 0, 1);
                float vb = d5 * d2 - d1 * d6;
                if (vb <= 0f && d2 >= 0f && d6 <= 0f)
                {
                    float w = d2 / (d2 - d6);
                    return new Vector3(1 - w, 0, w);
                }
                float va = d3 * d6 - d5 * d4;
                if (va <= 0f && d4 - d3 >= 0f && d5 - d6 >= 0f)
                {
                    float w = (d4 - d3) / (d4 - d3 + (d5 - d6));
                    return new Vector3(0, 1 - w, w);
                }
                float sum = va + vb + vc;
                if (Mathf.Abs(sum) < 1e-20f) return new Vector3(1, 0, 0);
                return new Vector3(va, vb, vc) / sum;
            }
        }
    }

    /// <summary>What was made for one part: it goes when the part goes (a garment copy shared by the characters in the same look is
    /// given back instead: <see cref="GarmentCopies"/>).</summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public class OwnedMesh : MonoBehaviour
    {
        [NonSerialized] public Mesh mesh;
        [NonSerialized] public Material material;
        [NonSerialized] public Texture2D map;
        [NonSerialized] public PhotoBeard.Shells hair;

        void OnDestroy()
        {
            if (!GarmentCopies.Release(mesh)) PhotoBeard.Kill(mesh);
            PhotoBeard.Kill(material);
            PhotoBeard.Kill(map);
        }
    }
}
