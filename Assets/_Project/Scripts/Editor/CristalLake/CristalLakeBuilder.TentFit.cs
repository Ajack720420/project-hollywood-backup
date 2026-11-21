#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ProjectHollywood.Editor.FreakwoodHills;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor.CristalLake
{
    public static partial class CristalLakeBuilder
    {
        const string TentReview = "Recordings/TentFit_2026-11-09";
        const int TentSegments = 72;
        const float TentWallHeight = .75f, TentPeak = 3.1f, TentDoorHead = 1.95f;
        static readonly float[] TentRoofRows = { 0, .08f, .16f, .25f, .34f, .43f,
            (TentDoorHead - TentWallHeight) / (TentPeak - TentWallHeight), .6f, .7f, .8f, .89f, .95f, 1 };

        static bool TentCloth(Material m) => m.name.StartsWith("CL_BellTent", StringComparison.Ordinal);
        static bool TentDoorBay(int i) => i < TentSegments / 12 || i >= TentSegments * 11 / 12;
        static Vector3 TentDirection(float a) => new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a));
        static float TentRoofRadius(float radius, float t) => Mathf.Max(.06f, radius * 1.03f * (1 - t) - .16f * Mathf.Sin(Mathf.PI * t));

        static Vector3 TentRoofPoint(Vector3 foot, float radius, float yaw, float angle, float t)
        {
            float panel = Mathf.Repeat((angle - yaw * Mathf.Deg2Rad) * 12 / Mathf.PI, 1);
            float fold = -.016f * Mathf.Pow(Mathf.Sin(panel * Mathf.PI), 2) * Mathf.Sin(t * Mathf.PI);
            return foot + TentDirection(angle) * (TentRoofRadius(radius, t) + fold)
                + Vector3.up * Mathf.Lerp(TentWallHeight, TentPeak, t);
        }

        static Vector3 TentWallPoint(Vector3 foot, float radius, float yaw, float angle, float t)
        {
            var dir = TentDirection(angle); var basePoint = foot + dir * radius;
            basePoint.y = Height(basePoint.x, basePoint.z) - .025f;
            var eave = TentRoofPoint(foot, radius, yaw, angle, 0);
            if (t <= 0) return basePoint;
            if (t >= 1) return eave;
            float panel = Mathf.Repeat((angle - yaw * Mathf.Deg2Rad) * 12 / Mathf.PI, 1);
            return Vector3.Lerp(basePoint, eave, t) - dir * (.012f * Mathf.Pow(Mathf.Sin(panel * Mathf.PI), 2) * Mathf.Sin(t * Mathf.PI));
        }

        // One sewn sheet, with shared shading across adjacent panels and a 2 mm closed edge at every exposed boundary.
        sealed class TentSheet
        {
            readonly List<Vector3> points = new List<Vector3>(), normals = new List<Vector3>();
            readonly Dictionary<(int,int,int),int> lookup = new Dictionary<(int,int,int),int>();
            readonly List<(int a,int b,int c,Vector2 ua,Vector2 ub,Vector2 uc)> faces = new List<(int,int,int,Vector2,Vector2,Vector2)>();
            readonly Dictionary<(int,int),(int count,int a,int b)> edges = new Dictionary<(int,int),(int,int,int)>();

            int Vertex(Vector3 p)
            {
                var key = (Mathf.RoundToInt(p.x * 10000), Mathf.RoundToInt(p.y * 10000), Mathf.RoundToInt(p.z * 10000));
                if (!lookup.TryGetValue(key, out int i)) { i = points.Count; lookup.Add(key, i); points.Add(p); normals.Add(Vector3.zero); }
                return i;
            }
            public void Tri(Vector3 pa, Vector3 pb, Vector3 pc, Vector2 ua, Vector2 ub, Vector2 uc, Vector3 outward)
            {
                if (Vector3.Dot(Vector3.Cross(pb - pa, pc - pa), outward) < 0) { (pb,pc) = (pc,pb); (ub,uc) = (uc,ub); }
                int a = Vertex(pa), b = Vertex(pb), c = Vertex(pc);
                var n = Vector3.Cross(pb - pa, pc - pa); if (n.sqrMagnitude < 1e-14f) throw new InvalidOperationException("Degenerate tent panel");
                normals[a] += n; normals[b] += n; normals[c] += n; faces.Add((a,b,c,ua,ub,uc));
                foreach (var pair in new[] { (a,b), (b,c), (c,a) })
                {
                    var key = (Mathf.Min(pair.Item1,pair.Item2),Mathf.Max(pair.Item1,pair.Item2));
                    edges.TryGetValue(key,out var edge); edges[key] = (edge.count + 1,pair.Item1,pair.Item2);
                }
            }
            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud, Vector3 outward)
            { Tri(a,b,c,ua,ub,uc,outward); Tri(a,c,d,ua,uc,ud,outward); }

            public void Emit(Geo outer, Geo inner)
            {
                if (edges.Any(e => e.Value.count > 2)) throw new InvalidOperationException("Tent sheet has overlapping panel edges");
                for (int i = 0; i < normals.Count; i++) normals[i] = normals[i].normalized;
                Vector3 P(int i, float side) => points[i] + normals[i] * (side * .001f);
                foreach (var f in faces)
                {
                    outer.TriSmoothUV(P(f.a,1),P(f.b,1),P(f.c,1),normals[f.a],normals[f.b],normals[f.c],f.ua,f.ub,f.uc);
                    inner.TriSmoothUV(P(f.a,-1),P(f.c,-1),P(f.b,-1),-normals[f.a],-normals[f.c],-normals[f.b],f.ua,f.uc,f.ub);
                }
                foreach (var edge in edges.Values.Where(e => e.count == 1))
                {
                    int a = edge.a,b = edge.b;
                    var n = Vector3.Cross(points[b] - points[a], normals[a] + normals[b]).normalized;
                    outer.Quad(P(a,1),P(a,-1),P(b,-1),P(b,1),n);
                }
            }
        }

        static void TentRolledEdge(Geo g, IList<Vector3> path, float radius)
        {
            const int sides = 10; var p = new Vector3[path.Count,sides]; var n = new Vector3[path.Count,sides];
            var run = new float[path.Count];
            for (int r = 0; r < path.Count; r++)
            {
                var tangent = (path[Math.Min(path.Count - 1,r + 1)] - path[Math.Max(0,r - 1)]).normalized;
                var reference = Mathf.Abs(tangent.y) > .9f ? Vector3.forward : Vector3.up;
                var across = Vector3.Cross(tangent,reference).normalized; var up = Vector3.Cross(across,tangent).normalized;
                if (r > 0) run[r] = run[r - 1] + Vector3.Distance(path[r],path[r - 1]);
                for (int c = 0; c < sides; c++)
                {
                    float a = c * Mathf.PI * 2 / sides;
                    n[r,c] = across * Mathf.Cos(a) + up * Mathf.Sin(a); p[r,c] = path[r] + n[r,c] * radius;
                }
            }
            for (int r = 0; r + 1 < path.Count; r++) for (int c = 0; c < sides; c++)
            {
                int d = (c + 1) % sides;
                Vector2 U(int row, int col) => new Vector2(run[row],col * Mathf.PI * 2 * radius / sides) / g.tile;
                g.TriSmoothUV(p[r,c],p[r + 1,c],p[r + 1,d],n[r,c],n[r + 1,c],n[r + 1,d],U(r,c),U(r + 1,c),U(r + 1,c + 1));
                g.TriSmoothUV(p[r,c],p[r + 1,d],p[r,d],n[r,c],n[r + 1,d],n[r,d],U(r,c),U(r + 1,c + 1),U(r,c + 1));
            }
            foreach (int r in new[] { 0,path.Count - 1 })
            {
                var ring = new List<Vector3>(); for (int c = 0; c < sides; c++) ring.Add(p[r,c]);
                g.Poly(r == 0 ? path[0] - path[1] : path[r] - path[r - 1],ring);
            }
        }

        static void TentCanvasGeometry(Geo outer, Geo inner, Geo sod, Vector3 foot, float radius, float yaw)
        {
            var main = new TentSheet(); var valance = new TentSheet(); var skirt = new TentSheet();
            float Angle(int i) => yaw * Mathf.Deg2Rad + (i % TentSegments) * Mathf.PI * 2 / TentSegments;
            Vector2 U(float i,float v) => new Vector2(i * Mathf.PI * 2 * radius / TentSegments,v) / outer.tile;
            float meridian = Mathf.Sqrt(radius * radius + Mathf.Pow(TentPeak - TentWallHeight,2));
            for (int i = 0; i < TentSegments; i++)
            {
                float a = Angle(i), b = Angle(i + 1); var outward = TentDirection((a + (i == TentSegments - 1 ? b + Mathf.PI * 2 : b)) * .5f);
                if (!TentDoorBay(i))
                {
                    for (int row = 0; row < 4; row++)
                    {
                        float t0 = row / 4f,t1 = (row + 1f) / 4;
                        main.Quad(TentWallPoint(foot,radius,yaw,a,t0),TentWallPoint(foot,radius,yaw,b,t0),
                            TentWallPoint(foot,radius,yaw,b,t1),TentWallPoint(foot,radius,yaw,a,t1),
                            U(i,t0 * TentWallHeight),U(i + 1,t0 * TentWallHeight),U(i + 1,t1 * TentWallHeight),U(i,t1 * TentWallHeight),outward);
                    }
                    Vector3 V(float angle,float t)
                    {
                        float panel = Mathf.Repeat((angle - yaw * Mathf.Deg2Rad) * 12 / Mathf.PI,1);
                        return foot + TentDirection(angle) * (TentRoofRadius(radius,0) + .003f + .035f * t)
                            + Vector3.up * (TentWallHeight - .002f - t * (.235f + .018f * Mathf.Pow(Mathf.Sin(panel * Mathf.PI),2)));
                    }
                    for (int row = 0; row < 3; row++)
                    {
                        float t0 = row / 3f,t1 = (row + 1f) / 3;
                        valance.Quad(V(a,t0),V(b,t0),V(b,t1),V(a,t1),U(i,-t0 * .24f),U(i + 1,-t0 * .24f),U(i + 1,-t1 * .24f),U(i,-t1 * .24f),outward);
                    }
                    Vector3 S(float angle,float t)
                    {
                        var dir = TentDirection(angle); var q = foot + dir * (radius + .025f);
                        q.y = Height(q.x,q.z) + Mathf.Lerp(-.04f,.14f,t);
                        var lower = TentWallPoint(foot,radius,yaw,angle,0);
                        float wallT = Mathf.Clamp01((q.y - lower.y) / (foot.y + TentWallHeight - lower.y));
                        var wall = TentWallPoint(foot,radius,yaw,angle,wallT);
                        var outside = wall + dir * (.0025f + .026f * (1 - t));
                        q.x = outside.x; q.z = outside.z; return q;
                    }
                    skirt.Quad(S(a,0),S(b,0),S(b,1),S(a,1),U(i,0),U(i + 1,0),U(i + 1,.18f),U(i,.18f),outward);
                }
                for (int row = 0; row + 1 < TentRoofRows.Length; row++)
                {
                    float t0 = TentRoofRows[row], t1 = TentRoofRows[row + 1];
                    if (TentDoorBay(i) && Mathf.Lerp(TentWallHeight,TentPeak,t1) <= TentDoorHead + .0001f) continue;
                    main.Quad(TentRoofPoint(foot,radius,yaw,a,t0),TentRoofPoint(foot,radius,yaw,b,t0),
                        TentRoofPoint(foot,radius,yaw,b,t1),TentRoofPoint(foot,radius,yaw,a,t1),
                        U(i,TentWallHeight + meridian * t0),U(i + 1,TentWallHeight + meridian * t0),
                        U(i + 1,TentWallHeight + meridian * t1),U(i,TentWallHeight + meridian * t1),outward + Vector3.up);
                }
                main.Tri(TentRoofPoint(foot,radius,yaw,a,1),TentRoofPoint(foot,radius,yaw,b,1),foot + Vector3.up * TentPeak,
                    U(i,TentWallHeight + meridian),U(i + 1,TentWallHeight + meridian),U(i + .5f,TentWallHeight + meridian + .06f),Vector3.up);
            }
            main.Emit(outer,inner); valance.Emit(outer,inner); skirt.Emit(sod,sod);
            float head = (TentDoorHead - TentWallHeight) / (TentPeak - TentWallHeight);
            foreach (int i in new[] { TentSegments / 12,TentSegments * 11 / 12 })
            {
                float a = Angle(i); var path = new List<Vector3>();
                for (int row = 0; row <= 4; row++) path.Add(TentWallPoint(foot,radius,yaw,a,row / 4f));
                foreach (float t in TentRoofRows.Where(t => t > 0 && t <= head + .0001f)) path.Add(TentRoofPoint(foot,radius,yaw,a,t));
                TentRolledEdge(outer,path,.045f);
            }
            var header = new List<Vector3>();
            for (int i = -TentSegments / 12; i <= TentSegments / 12; i++)
                header.Add(TentRoofPoint(foot,radius,yaw,yaw * Mathf.Deg2Rad + i * Mathf.PI * 2 / TentSegments,head));
            TentRolledEdge(outer,header,.034f);
        }

        static void TentFabric(Material m)
        {
            const string folder = "Assets/_Project/DetroitInteriorPolish/Textures/Fabric076/";
            var normal = AssetDatabase.LoadAssetAtPath<Texture2D>(folder + "Fabric076_1K-JPG_NormalGL.jpg");
            var mask = AssetDatabase.LoadAssetAtPath<Texture2D>(folder + "Fabric076_MetallicSmoothness.png");
            if (!normal || !mask) throw new InvalidOperationException("Existing woven-fabric PBR maps are missing");
            m.SetTexture("_BumpMap",normal); m.SetFloat("_BumpScale",.2f); m.EnableKeyword("_NORMALMAP");
            m.SetTexture("_MetallicGlossMap",mask); m.SetFloat("_Smoothness",.65f); m.SetFloat("_SmoothnessTextureChannel",0);
            m.SetFloat("_Metallic",0); m.EnableKeyword("_METALLICSPECGLOSSMAP"); m.SetTextureScale("_BaseMap",new Vector2(3,3));
            if (m.name == "CL_BellTentCanvasLit")
            {
                m.SetColor("_BaseColor",new Color(.72f,.67f,.56f));
                m.SetColor("_EmissionColor",new Color(.12f,.068f,.025f));
            }
            if (m.name == "CL_BellTentInsideLit") m.SetColor("_EmissionColor",new Color(.1f,.055f,.02f));
            EditorUtility.SetDirty(m);
        }

        static void BellTent(GeoSet set, Vector3 foot, float radius, float yaw, bool lit = false)
        {
            var legacy = new GeoSet(set.tile); LegacyBellTent(legacy,foot,radius,yaw,lit);
            foreach (var part in legacy.parts.Where(p => !TentCloth(p.Key)))
                StorageCopy(set[part.Key],part.Value,Vector3.zero,Quaternion.identity,Vector3.one);
            var outer = Existing(Mats + "/CL_BellTentCanvas" + (lit ? "Lit" : "") + ".mat");
            var inner = Existing(Mats + "/CL_BellTentInside" + (lit ? "Lit" : "") + ".mat");
            var sod = Existing(Mats + "/CL_BellTentSodCloth.mat");
            TentCanvasGeometry(set[outer],set[inner],set[sod],foot,radius,yaw);
            TentFabric(outer); TentFabric(inner); TentFabric(sod);
        }

        static void AuditTent(Vector3 foot, float radius, float yaw, List<string> report)
        {
            var geometry = new Geo(1.5f); TentCanvasGeometry(geometry,geometry,geometry,foot,radius,yaw);
            var mesh = geometry.ToMesh("Tent closed cloth audit"); var probe = new GameObject("Temporary tent seam audit");
            try
            {
                ValidateClosedSkiMesh(mesh,"Tent " + foot.x);
                var collider = probe.AddComponent<MeshCollider>(); collider.sharedMesh = mesh;
                for (int i = 6; i <= 66; i += 3)
                {
                    float angle = yaw * Mathf.Deg2Rad + i * Mathf.PI * 2 / TentSegments; var dir = TentDirection(angle);
                    foreach (float h in new[] { .74f,.75f,.76f })
                        if (!collider.Raycast(new Ray(foot + dir * 3 + Vector3.up * h,-dir),out _,1.5f))
                            throw new InvalidOperationException("Tent eave seam is open at " + i + ", height " + h);
                    var bottom = TentWallPoint(foot,radius,yaw,angle,0);
                    if (bottom.y > Height(bottom.x,bottom.z) - .015f) throw new InvalidOperationException("Tent wall floats above soil");
                    var anchor = TentRoofPoint(foot,radius,yaw,angle,.1f);
                    var original = foot + dir * TentRoofRadius(radius,.1f) + Vector3.up * Mathf.Lerp(TentWallHeight,TentPeak,.1f);
                    if (Vector3.Distance(anchor,original) > .003f) throw new InvalidOperationException("Tent guy-line attachment moved");
                }
                var entrance = TentDirection(yaw * Mathf.Deg2Rad);
                foreach (float h in new[] { .4f,1,1.8f })
                    if (collider.Raycast(new Ray(foot + entrance * 3 + Vector3.up * h,-entrance),out _,2.8f))
                        throw new InvalidOperationException("Tent entrance is blocked at " + h);
                if (!collider.Raycast(new Ray(foot + entrance * 3 + Vector3.up * TentDoorHead,-entrance),out _,2.5f))
                    throw new InvalidOperationException("Tent header binding is missing");
                report.Add($"Tent at {foot}: PASS closed cloth, consistent facing, 63 eave contact rays, open doorway, ground burial and unchanged guy-line attachments");
            }
            finally { Object.DestroyImmediate(probe); Object.DestroyImmediate(mesh); }
        }

        [MenuItem("ProjectHollywood/Cristal Lake/Refine existing tent canvas")]
        public static void RefineTentCanvas()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var scene = EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single); ResetState(); Directory.CreateDirectory(TentReview);
            // Preserve every existing non-canvas material while reproducing the old triangle fingerprints.
            foreach (string path in AssetDatabase.FindAssets("t:Material",new[] { Mats }).Select(AssetDatabase.GUIDToAssetPath))
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>(path); if (m.name.StartsWith("CL_",StringComparison.Ordinal)) matCache[m.name.Substring(3)] = m;
            }
            Material Shared(string name) => Existing(Mats + "/CL_" + name + ".mat");
            steel = Shared("GalvanisedSteel"); planks = Shared("WeatheredPlanks"); brass = Shared("Brass");
            cream = Shared("CreamPaint"); lanternGlow = Shared("LanternFlame"); iron = Shared("BlackIron");
            var before = new GeoSet(1.5f); var after = new GeoSet(1.5f); var report = new List<string>();
            foreach (var spec in new (float x,float z,float yaw,bool lit)[] { (-86.5f,29.5f,135f,false),(-78f,30.5f,210f,true),(-87.5f,21f,60f,false) })
            {
                var foot = new Vector3(spec.x,Height(spec.x,spec.z),spec.z);
                LegacyBellTent(before,foot,2.2f,spec.yaw,spec.lit); BellTent(after,foot,2.2f,spec.yaw,spec.lit); AuditTent(foot,2.2f,spec.yaw,report);
            }
            foreach (var material in before.parts.Keys.Where(TentCloth))
            {
                var filter = GameObject.Find("Tents - " + material.name.Replace("CL_",""))?.GetComponent<MeshFilter>()
                    ?? throw new InvalidOperationException("Existing tent renderer missing: " + material.name);
                string originalPath = AssetDatabase.GetAssetPath(filter.sharedMesh).Replace("_TentFit.asset",".asset");
                var source = AssetDatabase.LoadAssetAtPath<Mesh>(originalPath); var legacy = before[material].ToMesh("Original tent canvas");
                var replacement = after[material].ToMesh("Fitted tent canvas");
                var result = ReplaceSmallBoatParts(source,legacy,replacement,report); result.name = source.name + "_TentFit";
                Object.DestroyImmediate(legacy); Object.DestroyImmediate(replacement);
                if (result.uv.Length != result.vertexCount || result.tangents.Length != result.vertexCount) throw new InvalidOperationException("Missing tent UVs/tangents");
                string path = originalPath.Replace(".asset","_TentFit.asset"); var saved = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if (saved) { EditorUtility.CopySerialized(result,saved); Object.DestroyImmediate(result); EditorUtility.SetDirty(saved); }
                else { saved = result; AssetDatabase.CreateAsset(saved,path); } filter.sharedMesh = saved;
            }
            AssetDatabase.SaveAssets(); EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
            File.WriteAllLines(TentReview + "/geometry-validation.txt",report);
            Debug.Log("[TentFit] Refined the canvas of three existing bell tents; existing contents, ropes, poles and collisions retained.");
        }

        public static void ReviewTentCanvas()
        {
            int failures = CristalLakeValidation.Run(); File.Copy(Output + "/validation.txt",TentReview + "/scene-validation.txt",true);
            if (failures > 0) throw new InvalidOperationException("Scene validation failures: " + failures);
            var skirts = GameObject.Find("Tents - BellTentSodCloth").GetComponent<MeshFilter>().sharedMesh;
            var vertices = skirts.vertices; int checkedVertices = 0;
            var tents = new (Vector3 foot,float yaw)[] {
                (new Vector3(-86.5f,Height(-86.5f,29.5f),29.5f),135),
                (new Vector3(-78,Height(-78,30.5f),30.5f),210),
                (new Vector3(-87.5f,Height(-87.5f,21),21),60) };
            foreach (int index in skirts.triangles.Distinct())
            {
                var p = vertices[index];
                var tent = tents.OrderBy(t => Vector3.ProjectOnPlane(p - t.foot,Vector3.up).sqrMagnitude).First();
                float angle = Mathf.Atan2(p.x - tent.foot.x,p.z - tent.foot.z);
                var lower = TentWallPoint(tent.foot,2.2f,tent.yaw,angle,0);
                float t = Mathf.Clamp01((p.y - lower.y) / (tent.foot.y + TentWallHeight - lower.y));
                var wall = TentWallPoint(tent.foot,2.2f,tent.yaw,angle,t);
                float r = Vector3.ProjectOnPlane(p - tent.foot,Vector3.up).magnitude;
                float wallRadius = Vector3.ProjectOnPlane(wall - tent.foot,Vector3.up).magnitude;
                if (r < wallRadius + .0003f) throw new InvalidOperationException("Saved tent skirt cuts into the inner wall");
                checkedVertices++;
            }
            File.AppendAllText(TentReview + "/geometry-validation.txt",$"PASS saved ground skirts: all {checkedVertices} referenced vertices remain outside the canvas wall\n");
            ProjectHollywood.Editor.OcclusionCullingBake.BakeCristalLake(); CristalLakeValidation.Capture();
        }
    }
}
#endif
