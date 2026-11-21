#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ProjectHollywood.Editor.FreakwoodHills;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using L = ProjectHollywood.Gameplay.CristalLakeLayout;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor.CristalLake
{
    public static partial class CristalLakeBuilder
    {
        const string SkiReview = "Recordings/JetSkiShape_2026-11-09";
        static readonly float[] SkiZ = { -1.45f, -1.3f, -.95f, -.5f, 0, .45f, .9f, 1.25f, 1.45f, 1.55f };
        // Half-beam, keel, side chine, shoulder height: a planing hull with a narrow raised bow.
        static readonly Vector4[] SkiSections = {
            new Vector4(.38f, -.17f, .07f, .15f), new Vector4(.46f, -.19f, .08f, .19f),
            new Vector4(.50f, -.20f, .09f, .22f), new Vector4(.52f, -.18f, .10f, .23f),
            new Vector4(.50f, -.15f, .12f, .26f), new Vector4(.46f, -.10f, .18f, .37f),
            new Vector4(.37f, 0, .27f, .42f), new Vector4(.25f, .12f, .32f, .43f),
            new Vector4(.12f, .22f, .34f, .40f), new Vector4(.06f, .30f, .34f, .36f) };

        static Vector4 SkiSection(float z)
        {
            int at = 0; while (at + 2 < SkiZ.Length && z > SkiZ[at + 1]) at++;
            float t = Mathf.Clamp01((z - SkiZ[at]) / (SkiZ[at + 1] - SkiZ[at]));
            var a = SkiSections[Mathf.Max(0, at - 1)]; var b = SkiSections[at];
            var c = SkiSections[at + 1]; var d = SkiSections[Mathf.Min(SkiZ.Length - 1, at + 2)];
            var value = .5f * ((2 * b) + (-a + c) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (-a + 3 * b - 3 * c + d) * t * t * t);
            value.x = Mathf.Max(.012f, value.x); return value;
        }

        static Vector2[] SkiCrossSection(float z)
        {
            var s = SkiSection(z);
            float saddle = .11f * Mathf.Exp(-Mathf.Pow((z + .4f) / .8f, 4));
            float hood = .15f * Mathf.Exp(-Mathf.Pow((z - .4f) / .45f, 2));
            float crown = s.w + Mathf.Max(saddle, hood), hump = Mathf.Max(s.w - .015f, crown - .035f);
            var profile = new[] { new Vector2(0, s.y), new Vector2(-s.x * .72f, Mathf.Lerp(s.y, s.z, .22f)),
                new Vector2(-s.x, s.z), new Vector2(-s.x * .96f, s.w), new Vector2(-s.x * .8f, s.w - saddle * (.07f / .11f)),
                new Vector2(-s.x * .58f, s.w - saddle * (.07f / .11f)),
                new Vector2(-s.x * .4f, hump), new Vector2(0, crown), new Vector2(s.x * .4f, hump),
                new Vector2(s.x * .58f, s.w - saddle * (.07f / .11f)), new Vector2(s.x * .8f, s.w - saddle * (.07f / .11f)),
                new Vector2(s.x * .96f, s.w), new Vector2(s.x, s.z),
                new Vector2(s.x * .72f, Mathf.Lerp(s.y, s.z, .22f)), new Vector2(0, s.y) };
            // Roll the molded edges into 15 mm fillets; keep the keel and saddle's centre contact point exact.
            var rounded = new List<Vector2> { profile[0] };
            for (int i=1;i+1<profile.Length;i++)
            {
                if (i==(profile.Length-1)/2) { rounded.Add(profile[i]); continue; }
                var before=profile[i-1]-profile[i];var after=profile[i+1]-profile[i];
                float distance=Mathf.Min(.015f,Mathf.Min(before.magnitude,after.magnitude)*.18f);
                var a=profile[i]+before.normalized*distance;var b=profile[i]+after.normalized*distance;
                rounded.Add(a);rounded.Add(a*.25f+profile[i]*.5f+b*.25f);rounded.Add(b);
            }
            rounded.Add(profile[0]);return rounded.ToArray();
        }

        static float SkiCrown(float z) { var cross = SkiCrossSection(z); return cross[(cross.Length - 1) / 2].y; }

        // A closed section has a known winding. Orient by that winding, rather than by a single interior point:
        // an interior point on the centreline is outside a recessed footwell and would reverse its outer wall.
        static void SkiLoft(Geo g, List<Vector3[]> rows, bool reverse, bool chines)
        {
            int nr = rows.Count, nc = rows[0].Length;
            var smooth = new Vector3[nr,nc]; var strip = new Vector3[nr,nc-1];
            var u = new float[nr,nc]; var v = new float[nr,nc];
            for (int r=0;r<nr;r++) for (int c=0;c<nc;c++)
            {
                u[r,c] = r==0 ? 0 : u[r-1,c]+Vector3.Distance(rows[r][c],rows[r-1][c]);
                v[r,c] = c==0 ? 0 : v[r,c-1]+Vector3.Distance(rows[r][c],rows[r][c-1]);
            }
            for (int r=0;r+1<nr;r++) for (int c=0;c+1<nc;c++)
            {
                var normal = Vector3.Cross(rows[r+1][c]-rows[r][c], rows[r][c+1]-rows[r][c]);
                if (reverse) normal = -normal;
                strip[r,c]+=normal;strip[r+1,c]+=normal;
                smooth[r,c]+=normal;smooth[r,c+1]+=normal;smooth[r+1,c]+=normal;smooth[r+1,c+1]+=normal;
            }
            for (int r=0;r<nr;r++) { var seam = smooth[r,0]+smooth[r,nc-1];smooth[r,0]=seam;smooth[r,nc-1]=seam; }
            for (int r=0;r+1<nr;r++) for (int c=0;c+1<nc;c++)
            {
                Vector3 N(int a,int b) => chines ? strip[a,c].normalized : smooth[a,b].normalized;
                Vector2 U(int a,int b) => new Vector2(u[a,b],v[a,b])/g.tile;
                g.TriSmoothUV(rows[r][c],rows[r+1][c],rows[r+1][c+1],N(r,c),N(r+1,c),N(r+1,c+1),U(r,c),U(r+1,c),U(r+1,c+1));
                g.TriSmoothUV(rows[r][c],rows[r+1][c+1],rows[r][c+1],N(r,c),N(r+1,c+1),N(r,c+1),U(r,c),U(r+1,c+1),U(r,c+1));
            }
        }

        static void JetSkiGeometry(GeoSet set, Vector3 origin, Quaternion rotation)
        {
            Vector3 P(float x, float y, float z) => origin + rotation * new Vector3(x, y, z);
            var white = YachtPbr("JetSkiWhite", new Color(.74f, .76f, .76f), "MarineCoating", .85f);
            var seat = Flint(Mat("SeatBlack", new Color(.035f, .035f, .037f), .3f), "AIGenLeather001",
                albedo: false, tiling: 6, normalScale: .13f, contrast: .2f, occlusion: .15f);
            var rows = new List<Vector3[]>();
            for (int i = 0; i <= 36; i++)
            {
                float z = Mathf.Lerp(SkiZ[0], SkiZ[SkiZ.Length - 1], i / 36f);
                rows.Add(SkiCrossSection(z).Select(p => P(p.x, p.y, z)).ToArray());
            }
            SkiLoft(set[white], rows, false, false);
            foreach (int end in new[] { 0, 36 })
            {
                float z = end == 0 ? SkiZ[0] : SkiZ[SkiZ.Length - 1];
                var section = SkiCrossSection(z); var outline = section.Take(section.Length-1).ToArray();
                set[white].Shape(P(0, 0, z), rotation * Vector3.right, rotation * Vector3.up, outline,
                    rotation * (end == 0 ? Vector3.back : Vector3.forward));
            }
            // Reshape the existing accent strip into narrow side seams rather than a glowing slab through the hull.
            foreach (int side in new[] { -1, 1 })
            {
                var band = new List<Vector3[]>();
                for (int i = 0; i <= 32; i++)
                {
                    float z = Mathf.Lerp(-1.35f, 1.47f, i / 32f); var s = SkiSection(z);
                    band.Add(new[] { P(side * (s.x + .004f), s.z - .012f, z), P(side * (s.x + .004f), s.z + .012f, z) });
                }
                set[glowPink].Loft(band, P(0, .03f, 0));
            }
            var saddleSections = new[] { new Vector4(-1.12f, .015f, .40f, .015f), new Vector4(-1.04f, .10f, .415f, .05f),
                new Vector4(-.9f, .19f, .42f, .07f), new Vector4(-.55f, .22f, .415f, .065f),
                new Vector4(-.1f, .18f, .405f, .06f), new Vector4(.16f, .09f, .40f, .045f), new Vector4(.24f, .015f, .40f, .015f) };
            var seatRows = new List<Vector3[]>();
            foreach (var s in saddleSections)
            {
                var ring = new Vector3[17];
                float underside = SkiCrown(s.x) - .008f;
                for (int i = 0; i <= 16; i++) { float a = (i % 16) * Mathf.PI * 2 / 16; ring[i] = P(Mathf.Cos(a) * s.y, underside + s.w * (1 + Mathf.Sin(a)), s.x); }
                seatRows.Add(ring);
            }
            SkiLoft(set[seat], seatRows, true, false);
            set[seat].Poly(rotation * Vector3.back, seatRows[0].Take(16).ToArray());
            set[seat].Poly(rotation * Vector3.forward, seatRows[seatRows.Count - 1].Take(16).ToArray());
            // Existing steering housing becomes a raked pedestal that meets the bar and hood.
            var controlRows = new List<Vector3[]>();
            foreach (var s in new[] { new Vector4(.42f, .30f, .13f, .11f), new Vector4(.625f, .46f, .18f, .085f) })
                controlRows.Add(new[] { P(-s.z,s.x,s.y-s.w), P(s.z,s.x,s.y-s.w), P(s.z,s.x,s.y+s.w), P(-s.z,s.x,s.y+s.w), P(-s.z,s.x,s.y-s.w) });
            SkiLoft(set[blackPaint], controlRows, false, true);
            set[blackPaint].Poly(rotation * Vector3.down, controlRows[0].Take(4).ToArray());
            set[blackPaint].Poly(rotation * Vector3.up, controlRows[1].Take(4).ToArray());
            Vector3 Bar(float t) => P(.32f * t, .64f - .045f * t * t, .46f - .11f * t * t);
            for (int i = 0; i < 16; i++) Tube(set[chrome()], Bar(-1 + i / 8f), Bar(-1 + (i + 1) / 8f), .016f, 10, false);
            var glassRotation = rotation * Quaternion.Euler(-35, 0, 0);
            var glassOutline = new List<Vector2> { new Vector2(-.22f, 0), new Vector2(.22f, 0), new Vector2(.22f, .10f) };
            for (int i = 1; i <= 12; i++) { float x = Mathf.Lerp(.22f, -.22f, i / 12f); glassOutline.Add(new Vector2(x, .18f - .08f * Mathf.Pow(x / .22f, 2))); }
            var normal = glassRotation * Vector3.forward;
            set[tint()].RSlab(P(0, .50f, .71f) - normal * .006f, glassRotation * Vector3.right, glassRotation * Vector3.up, normal, .012f, glassOutline);
        }

        static void ValidateClosedSkiMesh(Mesh mesh, string label = "Jet ski")
        {
            var vertices = mesh.vertices; var triangles = mesh.triangles;
            var points = new Dictionary<(int,int,int),int>(); var weld = new int[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
            {
                var p = vertices[i]; var key = (Mathf.RoundToInt(p.x * 10000), Mathf.RoundToInt(p.y * 10000), Mathf.RoundToInt(p.z * 10000));
                if (!points.TryGetValue(key, out int at)) { at = points.Count; points.Add(key, at); } weld[i] = at;
            }
            var edges = new Dictionary<(int,int),int>(); var directions = new Dictionary<(int,int),int>();
            for (int i = 0; i < triangles.Length; i += 3)
                for (int k = 0; k < 3; k++)
                {
                    int a = weld[triangles[i+k]], b = weld[triangles[i+(k+1)%3]];
                    var edge = (Mathf.Min(a,b), Mathf.Max(a,b)); edges.TryGetValue(edge,out int count); edges[edge] = count+1;
                    directions.TryGetValue(edge,out int direction);directions[edge]=direction+(a<b ? 1 : -1);
                }
            if (edges.Any(e => e.Value != 2)) throw new InvalidOperationException(label + " hull has open/nonmanifold edges: " + edges.Count(e => e.Value != 2));
            if (directions.Any(e=>e.Value!=0)) throw new InvalidOperationException(label + " surface has reversed faces: "+directions.Count(e=>e.Value!=0));
        }

        static void ValidateSkiHull(Mesh mesh)
        {
            ValidateClosedSkiMesh(mesh);
            if (SkiSection(1.45f).x >= SkiSection(0).x * .4f) throw new InvalidOperationException("Jet ski bow does not taper");
            var probe = new GameObject("Temporary jet-ski contact audit");
            try
            {
                var collider = probe.AddComponent<MeshCollider>(); collider.sharedMesh = mesh;
                var origin = new Vector3(-7.9f, L.WaterY + .12f, -25.2f); var rotation = Quaternion.Euler(0,8,0);
                foreach (float z in new[] { -1.12f, -1.04f, -.9f, -.55f, -.1f, .16f, .24f })
                {
                    var underside = origin + rotation * new Vector3(0,SkiCrown(z)-.008f,z);
                    if (!collider.Raycast(new Ray(underside + Vector3.up * .4f, Vector3.down),out var hit,.8f) ||
                        Mathf.Abs(underside.y-hit.point.y)>.025f) throw new InvalidOperationException("Jet ski saddle lacks deck contact at " + z);
                }
            }
            finally { Object.DestroyImmediate(probe); }
        }

        [MenuItem("ProjectHollywood/Cristal Lake/Sculpt existing jet ski")]
        public static void SculptExistingJetSki()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single); ResetState(); flintDone.Clear();
            Directory.CreateDirectory(SkiReview);
            Material Shared(string name) => Existing(Mats + "/CL_" + name + ".mat");
            blackPaint = Shared("BlackEnamel"); glowPink = Shared("YachtPink"); chromeMat = Shared("Chrome"); tintMat = Shared("YachtTint");
            var origin = new Vector3(-7.9f, L.WaterY + .12f, -25.2f); var rotation = Quaternion.Euler(0,8,0);
            var set = new GeoSet(2.24f); JetSkiGeometry(set, origin, rotation); var report = new List<string>();
            bool Inside(Vector3 p) { p = Quaternion.Inverse(rotation) * (p - origin); return Mathf.Abs(p.x) < .7f && p.y > -.45f && p.y < .9f && p.z > -1.7f && p.z < 1.75f; }
            foreach (var pair in set.parts)
            {
                string name = pair.Key.name.Replace("CL_", "");
                var filter = GameObject.Find("Dock - " + name)?.GetComponent<MeshFilter>() ?? throw new InvalidOperationException("Existing jet ski material renderer missing: " + name);
                string originalPath = AssetDatabase.GetAssetPath(filter.sharedMesh).Replace("_Sculpted.asset", ".asset");
                var original = AssetDatabase.LoadAssetAtPath<Mesh>(originalPath); var shape = pair.Value.ToMesh(original.name + "_Sculpted");
                if (name == "JetSkiWhite") { ValidateSkiHull(shape); report.Add("PASS closed manifold hull, tapered bow, seven saddle-to-deck contact checks, UVs/tangents"); }
                if (name == "SeatBlack") { ValidateClosedSkiMesh(shape); report.Add("PASS closed saddle with consistent outward faces"); }
                Mesh result = shape;
                if (name == "BlackEnamel")
                {
                    var v = original.vertices; var n = original.normals; var u = original.uv; var t = original.triangles; var kept = new List<int>(); int removed = 0;
                    for (int i=0;i<t.Length;i+=3) { if (Inside(v[t[i]]) && Inside(v[t[i+1]]) && Inside(v[t[i+2]])) removed++; else { kept.Add(t[i]);kept.Add(t[i+1]);kept.Add(t[i+2]); } }
                    if (removed != 44) throw new InvalidOperationException("Jet ski steering edit would affect unexpected geometry: " + removed);
                    int start = v.Length; kept.AddRange(shape.triangles.Select(i=>i+start));
                    result = new Mesh { name = original.name + "_Sculpted", indexFormat = IndexFormat.UInt32 };
                    result.SetVertices(v.Concat(shape.vertices).ToList()); result.SetNormals(n.Concat(shape.normals).ToList());
                    result.SetUVs(0,u.Concat(shape.uv).ToList()); result.SetTriangles(kept,0); result.RecalculateTangents(); result.RecalculateBounds(); Object.DestroyImmediate(shape);
                    report.Add("PASS steering housing replaced; all " + (t.Length/3-removed) + " other dock enamel triangles preserved");
                }
                else if (!original.vertices.All(Inside)) throw new InvalidOperationException("Unexpected non-jet-ski geometry in " + name);
                if (result.uv.Length != result.vertexCount || result.tangents.Length != result.vertexCount) throw new InvalidOperationException("Jet ski UVs/tangents missing");
                string path = originalPath.Replace(".asset", "_Sculpted.asset"); var saved = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if (saved) { EditorUtility.CopySerialized(result,saved); Object.DestroyImmediate(result); EditorUtility.SetDirty(saved); }
                else { saved = result; AssetDatabase.CreateAsset(saved,path); }
                filter.sharedMesh = saved; report.Add(name + ": PASS existing renderer reshaped, original asset retained");
            }
            foreach (string name in new[] { "JetSkiWhite", "SeatBlack" })
            {
                var material = Shared(name);
                if (!material.GetTexture("_BumpMap") || !material.GetTexture("_MetallicGlossMap")) throw new InvalidOperationException("Jet ski PBR maps missing: " + name);
            }
            AssetDatabase.SaveAssets(); EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
            File.WriteAllLines(SkiReview + "/geometry-validation.txt",report);
            Debug.Log("[JetSki] Sculpted the six existing jet-ski material meshes; scene objects and collision preserved.");
        }

        public static void ReviewJetSki()
        {
            int failures = CristalLakeValidation.Run(); File.Copy(Output + "/validation.txt", SkiReview + "/scene-validation.txt", true);
            if (failures > 0) throw new InvalidOperationException("Scene validation failures: " + failures);
            ProjectHollywood.Editor.OcclusionCullingBake.BakeCristalLake();
            CristalLakeValidation.Capture();
        }
    }
}
#endif
