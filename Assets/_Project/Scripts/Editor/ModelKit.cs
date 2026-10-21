#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace ProjectHollywood.Editor
{
    // Small procedural modelling kit for props that used to be Unity primitives: lathe-turned bodies, rounded
    // (bevelled) boxes and swept tubes, saved as mesh assets so scenes reference real geometry.
    public static class ModelKit
    {
        public const string MeshFolder = "Assets/_Project/Art/PropModels/Meshes";
        public const string MaterialFolder = "Assets/_Project/Art/PropModels/Materials";

        static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder)) return;
            EnsureFolder(Path.GetDirectoryName(folder).Replace('\\', '/'));
            AssetDatabase.CreateFolder(Path.GetDirectoryName(folder).Replace('\\', '/'), Path.GetFileName(folder));
        }

        // Saves (or refills) a mesh asset by name, so re-runs keep the same asset and scene references.
        static Mesh Save(string name, List<Vector3> v, List<Vector3> n, List<Vector2> uv, List<int> tri)
        {
            EnsureFolder(MeshFolder);
            string path = MeshFolder + "/" + name + ".asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            bool created = !mesh;
            if (created) mesh = new Mesh();
            mesh.Clear();
            mesh.name = name;
            mesh.indexFormat = v.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, uv); mesh.SetTriangles(tri, 0);
            mesh.RecalculateTangents(); mesh.RecalculateBounds();
            if (created) AssetDatabase.CreateAsset(mesh, path); else EditorUtility.SetDirty(mesh);
            return mesh;
        }

        // Surface of revolution around +Y. profile = (radius, height) from bottom to top; repeat a point to get a
        // hard edge there. Closed with flat caps where the profile ends off-axis.
        public static Mesh Lathe(string name, Vector2[] profile, int segments = 32)
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            int rings = profile.Length;
            var len = new float[rings];
            for (int i = 1; i < rings; i++) len[i] = len[i - 1] + Vector2.Distance(profile[i], profile[i - 1]);
            float total = Mathf.Max(1e-4f, len[rings - 1]);
            for (int i = 0; i < rings; i++)
            {
                // Profile tangent: a repeated point starts or ends a segment (hard edge), otherwise central difference.
                Vector2 a, b;
                if (i > 0 && profile[i - 1] == profile[i]) { a = profile[i]; b = profile[Mathf.Min(i + 1, rings - 1)]; }
                else if (i < rings - 1 && profile[i + 1] == profile[i]) { a = profile[Mathf.Max(i - 1, 0)]; b = profile[i]; }
                else { a = profile[Mathf.Max(i - 1, 0)]; b = profile[Mathf.Min(i + 1, rings - 1)]; }
                var t = (b - a).normalized; var pn = new Vector2(t.y, -t.x);
                for (int s = 0; s <= segments; s++)
                {
                    float ang = s * Mathf.PI * 2 / segments; float c = Mathf.Cos(ang), sn = Mathf.Sin(ang);
                    v.Add(new Vector3(profile[i].x * c, profile[i].y, profile[i].x * sn));
                    n.Add(new Vector3(pn.x * c, pn.y, pn.x * sn).normalized);
                    uv.Add(new Vector2((float)s / segments, len[i] / total));
                }
            }
            int stride = segments + 1;
            for (int i = 0; i < rings - 1; i++)
            {
                if (profile[i] == profile[i + 1]) continue;
                for (int s = 0; s < segments; s++)
                {
                    int a0 = i * stride + s, a1 = a0 + 1, b0 = a0 + stride, b1 = b0 + 1;
                    tri.AddRange(new[] { a0, b0, a1, a1, b0, b1 });
                }
            }
            void Cap(Vector2 p, float ny)
            {
                if (p.x < 1e-4f) return;
                int centre = v.Count; v.Add(new Vector3(0, p.y, 0)); n.Add(new Vector3(0, ny, 0)); uv.Add(new Vector2(.5f, .5f));
                int start = v.Count;
                for (int s = 0; s <= segments; s++)
                {
                    float ang = s * Mathf.PI * 2 / segments;
                    v.Add(new Vector3(p.x * Mathf.Cos(ang), p.y, p.x * Mathf.Sin(ang))); n.Add(new Vector3(0, ny, 0));
                    uv.Add(new Vector2(.5f + .5f * Mathf.Cos(ang), .5f + .5f * Mathf.Sin(ang)));
                }
                for (int s = 0; s < segments; s++)
                    if (ny > 0) tri.AddRange(new[] { centre, start + s + 1, start + s }); else tri.AddRange(new[] { centre, start + s, start + s + 1 });
            }
            Cap(profile[0], -1); Cap(profile[rings - 1], 1);
            return Save(name, v, n, uv, tri);
        }

        // Box with every edge and corner rounded to radius r (a rounded cube built face by face).
        public static Mesh RoundedBox(string name, Vector3 size, float r, int bevelSegments = 4)
        {
            var h = size * .5f; r = Mathf.Min(r, h.x * .98f, h.y * .98f, h.z * .98f);
            var inner = h - Vector3.one * r;
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            float[] Samples(float half)
            {
                var list = new List<float>();
                for (int k = 0; k <= bevelSegments; k++) list.Add(-half + r * (1 - Mathf.Cos(k * Mathf.PI * .5f / bevelSegments)));
                for (int k = bevelSegments; k >= 0; k--) list.Add(half - r * (1 - Mathf.Cos(k * Mathf.PI * .5f / bevelSegments)));
                var unique = new List<float>(); foreach (var x in list) if (unique.Count == 0 || Mathf.Abs(x - unique[unique.Count - 1]) > 1e-5f) unique.Add(x);
                return unique.ToArray();
            }
            var sx = Samples(h.x); var sy = Samples(h.y); var sz = Samples(h.z);
            void Face(Vector3 normal, Vector3 uAxis, Vector3 vAxis, float[] us, float[] vs, float faceHalf)
            {
                int start = v.Count;
                foreach (var b in vs)
                    foreach (var a in us)
                    {
                        var p = normal * faceHalf + uAxis * a + vAxis * b;
                        var c = new Vector3(Mathf.Clamp(p.x, -inner.x, inner.x), Mathf.Clamp(p.y, -inner.y, inner.y), Mathf.Clamp(p.z, -inner.z, inner.z));
                        var off = p - c; var nn = off.sqrMagnitude > 1e-10f ? off.normalized : normal;
                        v.Add(c + nn * r); n.Add(nn);
                        uv.Add(new Vector2(Vector3.Dot(p, uAxis), Vector3.Dot(p, vAxis)));
                    }
                int w = us.Length;
                for (int j = 0; j < vs.Length - 1; j++)
                    for (int i = 0; i < w - 1; i++)
                    {
                        int a0 = start + j * w + i, a1 = a0 + 1, b0 = a0 + w, b1 = b0 + 1;
                        var fn = Vector3.Cross(v[b0] - v[a0], v[a1] - v[a0]);
                        if (Vector3.Dot(fn, normal) >= 0) tri.AddRange(new[] { a0, b0, a1, a1, b0, b1 });
                        else tri.AddRange(new[] { a0, a1, b0, a1, b1, b0 });
                    }
            }
            Face(Vector3.right, Vector3.forward, Vector3.up, sz, sy, h.x); Face(Vector3.left, Vector3.forward, Vector3.up, sz, sy, h.x);
            Face(Vector3.up, Vector3.right, Vector3.forward, sx, sz, h.y); Face(Vector3.down, Vector3.right, Vector3.forward, sx, sz, h.y);
            Face(Vector3.forward, Vector3.right, Vector3.up, sx, sy, h.z); Face(Vector3.back, Vector3.right, Vector3.up, sx, sy, h.z);
            return Save(name, v, n, uv, tri);
        }

        // Tube swept along a circular arc in the XY plane (centre at origin): handles, rims, cage bars.
        public static Mesh Arc(string name, float bendRadius, float tubeRadius, float fromDeg, float toDeg, int along = 16, int around = 10)
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            for (int i = 0; i <= along; i++)
            {
                float a = Mathf.Deg2Rad * Mathf.Lerp(fromDeg, toDeg, (float)i / along);
                var centre = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0) * bendRadius; var outward = centre.normalized;
                for (int j = 0; j <= around; j++)
                {
                    float b = j * Mathf.PI * 2 / around;
                    var nn = outward * Mathf.Cos(b) + Vector3.forward * Mathf.Sin(b);
                    v.Add(centre + nn * tubeRadius); n.Add(nn); uv.Add(new Vector2((float)i / along, (float)j / around));
                }
            }
            int stride = around + 1;
            for (int i = 0; i < along; i++)
                for (int j = 0; j < around; j++)
                {
                    int a0 = i * stride + j, a1 = a0 + 1, b0 = a0 + stride, b1 = b0 + 1;
                    tri.AddRange(new[] { a0, b0, a1, a1, b0, b1 });
                }
            return Save(name, v, n, uv, tri);
        }

        // Straight rod of given radius and length along +Y, centred, with rounded ends.
        public static Mesh Rod(string name, float radius, float length, int segments = 12)
        {
            float h = length * .5f, e = Mathf.Min(radius, h);
            return Lathe(name, new[] {
                new Vector2(0, -h), new Vector2(e * .7f, -h + e * .3f), new Vector2(radius, -h + e),
                new Vector2(radius, h - e), new Vector2(e * .7f, h - e * .3f), new Vector2(0, h) }, segments);
        }

        public static GameObject Part(Transform parent, string name, Mesh mesh, Material material, Vector3 localPosition, Vector3? euler = null, Vector3? scale = null, bool shadows = true)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localRotation = Quaternion.Euler(euler ?? Vector3.zero);
            go.transform.localScale = scale ?? Vector3.one;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = material;
            if (!shadows) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }

        public static Material Mat(string name, Color color, float smoothness, float metallic = 0, Texture texture = null, Vector2? tiling = null, Color? emission = null)
        {
            EnsureFolder(MaterialFolder);
            string path = MaterialFolder + "/" + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
            m.SetColor("_BaseColor", color); m.SetFloat("_Smoothness", smoothness); m.SetFloat("_Metallic", metallic);
            m.SetTexture("_BaseMap", texture); m.mainTextureScale = tiling ?? Vector2.one;
            if (emission.HasValue)
            {
                m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", emission.Value);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            else { m.DisableKeyword("_EMISSION"); m.SetColor("_EmissionColor", Color.black); }
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        public static Texture LibraryTexture(string material)
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>("Assets/DetroitHouseBuilder/Generated/Materials/" + material + ".mat");
            return m && m.HasProperty("_BaseMap") ? m.GetTexture("_BaseMap") : null;
        }
    }
}
#endif
