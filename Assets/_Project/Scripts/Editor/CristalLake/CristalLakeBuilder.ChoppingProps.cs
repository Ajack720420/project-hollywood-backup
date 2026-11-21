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
using L = ProjectHollywood.Gameplay.CristalLakeLayout;

namespace ProjectHollywood.Editor.CristalLake
{
    public static partial class CristalLakeBuilder
    {
        const string ChoppingReview = "Recordings/ChoppingProps_2026-11-09";
        const int ChoppingSides = 32;

        static void ChoppingWoodSurface(Material material, float gloss)
        {
            if (flintDone.Contains(material)) return;
            if (material.name == "CL_StumpMid") material.SetColor("_BaseColor",new Color(.45f,.374f,.294f));
            material.SetFloat("_Smoothness",gloss); material.SetFloat("_Metallic",0);
            Flint(material,"Wood095",albedo:false,tiling:5,normalScale:.12f,contrast:.15f,occlusion:.15f);
        }

        static float StumpOutline(float a, int seed) => 1 + .026f * Mathf.Sin(a * 3 + seed * .63f) + .012f * Mathf.Sin(a * 7 + seed);
        static Vector3 StumpCutPoint(Vector3 foot, float radius, float height, int seed, float a, float t)
        {
            float ripple = .007f * Mathf.Sin(a * 9 + t * 8 + seed) * t * (1 - t);
            var p = foot + new Vector3(.018f * radius,0,-.025f * radius) * (1 - t)
                + new Vector3(Mathf.Cos(a),0,Mathf.Sin(a)) * (radius * (StumpOutline(a,seed) * t + ripple));
            p.y += height - .003f * Mathf.SmoothStep(0,1,Mathf.InverseLerp(.9f,1,t)) * (.5f + .5f * Mathf.Sin(a * 5 + seed));
            return p;
        }

        static void StumpCutRing(Geo g, Vector3 foot, float radius, float height, int seed, float inner, float outer)
        {
            Vector2 U(Vector3 p) => new Vector2(p.x - foot.x,p.z - foot.z) / g.tile;
            for (int i = 0; i < ChoppingSides; i++)
            {
                float a = i * Mathf.PI * 2 / ChoppingSides,b = ((i + 1) % ChoppingSides) * Mathf.PI * 2 / ChoppingSides;
                var p = StumpCutPoint(foot,radius,height,seed,a,inner); var q = StumpCutPoint(foot,radius,height,seed,b,inner);
                var r = StumpCutPoint(foot,radius,height,seed,b,outer); var s = StumpCutPoint(foot,radius,height,seed,a,outer);
                if (inner > 0) g.TriSmoothUV(p,q,r,Vector3.up,Vector3.up,Vector3.up,U(p),U(q),U(r));
                g.TriSmoothUV(p,r,s,Vector3.up,Vector3.up,Vector3.up,U(p),U(r),U(s));
            }
        }

        static void ChoppingStumpGeometry(Geo side, Geo face, Geo rings, Geo rim, Vector3 foot, float baseRadius, float radius, float height, int seed)
        {
            float[] levels = { -.09f,.035f,.14f,height * .62f,height - .014f,height };
            float[] widths = { baseRadius,baseRadius * .96f,Mathf.Lerp(baseRadius,radius,.65f),radius * 1.015f,radius * 1.006f,radius };
            var p = new Vector3[levels.Length,ChoppingSides]; var n = new Vector3[levels.Length,ChoppingSides];
            for (int row = 0; row < levels.Length; row++) for (int i = 0; i < ChoppingSides; i++)
            {
                float a = i * Mathf.PI * 2 / ChoppingSides;
                p[row,i] = foot + new Vector3(Mathf.Cos(a),0,Mathf.Sin(a)) * (widths[row] * StumpOutline(a,seed));
                p[row,i].y = row == 0 ? Height(p[row,i].x,p[row,i].z) - .09f : foot.y + levels[row];
                if (row == levels.Length - 1) p[row,i] = StumpCutPoint(foot,radius,height,seed,a,1);
            }
            for (int row = 0; row < levels.Length; row++) for (int i = 0; i < ChoppingSides; i++)
            {
                var around = p[row,(i + 1) % ChoppingSides] - p[row,(i + ChoppingSides - 1) % ChoppingSides];
                var up = p[Math.Min(levels.Length - 1,row + 1),i] - p[Math.Max(0,row - 1),i];
                n[row,i] = Vector3.Cross(up,around).normalized;
            }
            for (int row = 0; row + 1 < levels.Length; row++) for (int i = 0; i < ChoppingSides; i++)
            {
                int j = (i + 1) % ChoppingSides;
                Vector2 U(int r,int c,int unwrap) => new Vector2(unwrap * Mathf.PI * 2 * radius / ChoppingSides,p[r,c].y - foot.y) / side.tile;
                side.TriSmoothUV(p[row,i],p[row + 1,i],p[row + 1,j],n[row,i],n[row + 1,i],n[row + 1,j],U(row,i,i),U(row + 1,i,i),U(row + 1,j,i + 1));
                side.TriSmoothUV(p[row,i],p[row + 1,j],p[row,j],n[row,i],n[row + 1,j],n[row,j],U(row,i,i),U(row + 1,j,i + 1),U(row,j,i + 1));
            }
            var bottom = new List<Vector3>(); for (int i = 0; i < ChoppingSides; i++) bottom.Add(p[0,i]); side.Poly(Vector3.down,bottom);
            float previous = 0;
            for (int i = 0; i < 14; i++)
            {
                float r = .07f + i * .055f;
                StumpCutRing(face,foot,radius,height,seed,previous,r - .005f);
                StumpCutRing(rings,foot,radius,height,seed,r - .005f,r + .005f); previous = r + .005f;
            }
            StumpCutRing(face,foot,radius,height,seed,previous,.96f);
            StumpCutRing(rim,foot,radius,height,seed,.96f,1);
        }

        static void ChoppingStump(GeoSet set, Vector3 foot, float baseRadius, float radius, float height, Material barkMaterial, int seed, bool forEmission = true)
        {
            ChoppingWoodSurface(stumpRings,.15f); ChoppingWoodSurface(stumpMid,.14f); ChoppingWoodSurface(stumpHeart,.12f);
            var side = new Geo(set.tile);
            ChoppingStumpGeometry(side,set[stumpRings],set[stumpMid],set[stumpHeart],foot,baseRadius,radius,height,seed);
            // Emit transposes horizontal-log UVs. Counteract it for these upright additions to that same material group.
            if (forEmission && barkMaterial.name == "CL_LogBark") side.SwapUvAxes();
            StorageCopy(set[barkMaterial],side,Vector3.zero,Quaternion.identity,Vector3.one);
        }

        static void ChoppingLoft(Geo g, IList<Vector3[]> rows)
        {
            int count = rows[0].Length - 1; var normals = new Vector3[rows.Count,count];
            var u = new float[rows.Count,count]; var v = new float[rows.Count,count + 1];
            for (int r = 0; r < rows.Count; r++)
            {
                var centre = rows[r].Take(count).Aggregate(Vector3.zero,(a,b) => a + b) / count;
                for (int c = 0; c < count; c++)
                {
                    var along = rows[Math.Min(rows.Count - 1,r + 1)][c] - rows[Math.Max(0,r - 1)][c];
                    var around = rows[r][(c + 1) % count] - rows[r][(c + count - 1) % count];
                    var n = Vector3.Cross(along,around).normalized;
                    if (Vector3.Dot(n,rows[r][c] - centre) < 0) n = -n; normals[r,c] = n;
                    if (r > 0) u[r,c] = u[r - 1,c] + Vector3.Distance(rows[r][c],rows[r - 1][c]);
                    v[r,c + 1] = v[r,c] + Vector3.Distance(rows[r][c],rows[r][c + 1]);
                }
            }
            for (int r = 0; r + 1 < rows.Count; r++) for (int c = 0; c < count; c++)
            {
                int next = (c + 1) % count;
                Vector2 U(int row,int at,int unwrap) => new Vector2(u[row,at],v[row,unwrap]) / g.tile;
                g.TriSmoothUV(rows[r][c],rows[r + 1][c],rows[r + 1][c + 1],normals[r,c],normals[r + 1,c],normals[r + 1,next],U(r,c,c),U(r + 1,c,c),U(r + 1,next,c + 1));
                g.TriSmoothUV(rows[r][c],rows[r + 1][c + 1],rows[r][c + 1],normals[r,c],normals[r + 1,next],normals[r,next],U(r,c,c),U(r + 1,next,c + 1),U(r,next,c + 1));
            }
        }

        static void ChoppingAxeParts(out Geo metal, out Geo handle, out Geo stain, float length, bool bloody)
        {
            metal = new Geo(2); handle = new Geo(2); stain = new Geo(2);
            var sections = new[] { new Vector3(.034f,.096f,.085f),new Vector3(.04f,.11f,.055f),
                new Vector3(.038f,.112f,0),new Vector3(.024f,.15f,-.085f),new Vector3(.007f,.184f,-.153f),new Vector3(.004f,.19f,-.182f) };
            var headRows = sections.Select((s,row) => {
                var ring = SeatingOutline(s.x,s.y,Mathf.Min(.009f,s.x * .4f)).Select(v =>
                    new Vector3(v.x,v.y,s.z + (row == sections.Length - 1 ? .024f * Mathf.Pow(v.y / (s.y * .5f),2) : 0))).ToList();
                ring.Add(ring[0]); return ring.ToArray();
            }).ToArray();
            ChoppingLoft(metal,headRows);
            foreach (int end in new[] { 0,headRows.Length - 1 })
            {
                var ring = headRows[end]; var centre = ring.Take(ring.Length - 1).Aggregate(Vector3.zero,(a,b) => a + b) / (ring.Length - 1);
                for (int i = 0; i + 1 < ring.Length; i++) metal.Tri(centre,ring[i],ring[i + 1],end == 0 ? Vector3.forward : Vector3.back);
            }
            var shaft = new[] { new Vector3(-.055f,0,.021f),new Vector3(.04f,-.003f,.017f),new Vector3(.18f,-.005f,.016f),
                new Vector3(.43f,-.025f,.017f),new Vector3(.68f,-.065f,.022f),new Vector3(.77f,-.07f,.025f),new Vector3(.8f,-.065f,.02f) };
            var handleRows = shaft.Select(s => {
                var row = new Vector3[17];
                for (int i = 0; i <= 16; i++) { float a = (i % 16) * Mathf.PI * 2 / 16; row[i] = new Vector3(Mathf.Cos(a) * s.z,s.x * length / .8f,s.y + Mathf.Sin(a) * s.z * 1.25f); }
                return row;
            }).ToArray();
            ChoppingLoft(handle,handleRows);
            handle.Poly(Vector3.down,handleRows[0].Take(16).ToArray()); handle.Poly(Vector3.up,handleRows[handleRows.Length - 1].Take(16).ToArray());
            if (!bloody) return;
            var mesh = metal.ToMesh("Axe stain projection"); var v = mesh.vertices; var n = mesh.normals; var uv = mesh.uv; var t = mesh.triangles;
            for (int i = 0; i < t.Length; i += 3)
            {
                int a = t[i],b = t[i + 1],c = t[i + 2]; var centre = (v[a] + v[b] + v[c]) / 3; var normal = (n[a] + n[b] + n[c]).normalized;
                if (centre.z > -.085f || centre.y > .045f || Mathf.Abs(normal.x) < .6f) continue;
                stain.TriSmoothUV(v[a] + n[a] * .0006f,v[b] + n[b] * .0006f,v[c] + n[c] * .0006f,n[a],n[b],n[c],uv[a],uv[b],uv[c]);
            }
            Object.DestroyImmediate(mesh);
        }

        static void ChoppingAxe(GeoSet set, Vector3 head, Quaternion rotation, float length, bool bloody = false)
        {
            ChoppingAxeParts(out var metal,out var handle,out var stain,length,bloody);
            StorageCopy(set[steel],metal,head,rotation,Vector3.one); StorageCopy(set[planks],handle,head,rotation,Vector3.one);
            if (bloody) StorageCopy(set[Mat("Blood",new Color(.22f,.01f,.02f),.7f)],stain,head,rotation,Vector3.one);
        }

        sealed class ChoppingSpec
        {
            public string root,label; public Vector3 foot,head; public Quaternion rotation; public Material side;
            public float baseRadius,radius,height,length; public int seed; public bool axe,bloody,cheese;
        }

        static void LegacyChopping(GeoSet set, ChoppingSpec s)
        {
            if (s.bloody)
            {
                set[logEnd].RLathe(s.foot,new[] { new Vector2(.42f,0),new Vector2(.36f,.12f),new Vector2(.33f,.5f) },11);
                EndGrain(set,s.foot + Vector3.up * .5f,.33f,14,Vector3.up);
                set[steel].RBox(s.head,s.bloody ? new Vector3(.03f,.14f,.26f) : new Vector3(.03f,.14f,.22f),s.rotation);
                var head = s.foot + Vector3.up * .55f;
                var blood = Mat("Blood",new Color(.22f,.01f,.02f),.7f);
                set[blood].RBox(head + s.rotation * new Vector3(0,.07f,.04f),new Vector3(.034f,.06f,.2f),s.rotation);
                Tube(set[planks],head + s.rotation * new Vector3(0,.05f,0),head + s.rotation * new Vector3(0,.85f,-.08f),.025f,6);
                set[blood].FaceDisc(s.foot + Vector3.up * .505f + TrailTangent(58) * .12f,.1f,8,Vector3.up);
            }
            else if (s.cheese) set[logEnd].RLathe(s.foot,new[] { new Vector2(.34f,0),new Vector2(.3f,.45f) },10);
            else
            {
                set[logEnd].RLathe(s.foot,new[] { new Vector2(.3f,0),new Vector2(.28f,.48f) },9);
                EndGrain(set,s.foot + Vector3.up * .481f,.28f,12,Vector3.up);
                set[steel].RBox(s.head,new Vector3(.03f,.14f,.22f),s.rotation);
                Tube(set[planks],s.head,s.head + s.rotation * new Vector3(0,.75f,-.06f),.022f,6);
            }
        }

        static void AuditChopping(ChoppingSpec s, List<string> report)
        {
            var stump = new Geo(2); ChoppingStumpGeometry(stump,stump,stump,stump,s.foot,s.baseRadius,s.radius,s.height,s.seed);
            var mesh = stump.ToMesh("Closed stump audit"); var probe = new GameObject("Temporary chopping model audit");
            try
            {
                ValidateClosedSkiMesh(mesh,s.label + " stump");
                var collider = probe.AddComponent<MeshCollider>(); collider.sharedMesh = mesh;
                foreach (var offset in new[] { Vector3.zero,Vector3.right * .2f,Vector3.left * .2f,Vector3.forward * .2f,Vector3.back * .2f })
                    if (!collider.Raycast(new Ray(s.foot + offset + Vector3.up * (s.height + .1f),Vector3.down),out var hit,.2f)
                        || Mathf.Abs(hit.point.y - (s.foot.y + s.height)) > .0035f) throw new InvalidOperationException(s.label + " top cannot support its existing items");
                var vertices = mesh.vertices;
                foreach (var p in vertices.Where(v => v.y < s.foot.y - .05f))
                    if (p.y > Height(p.x,p.z) - .06f) throw new InvalidOperationException(s.label + " base is not buried");
                if (s.axe)
                {
                    ChoppingAxeParts(out var head,out var haft,out _,s.length,s.bloody);
                    var headMesh = head.ToMesh("Axe head audit"); var handleMesh = haft.ToMesh("Axe handle audit");
                    try
                    {
                        ValidateClosedSkiMesh(headMesh,s.label + " axe head"); ValidateClosedSkiMesh(handleMesh,s.label + " axe handle");
                        collider.sharedMesh = headMesh;
                        foreach (float y in new[] { -.04f,.02f })
                            if (!collider.Raycast(new Ray(new Vector3(.1f,y,0),Vector3.left),out _, .2f)) throw new InvalidOperationException(s.label + " handle misses the head eye");
                        var edge = s.head + s.rotation * new Vector3(0,-.09f,-.17f);
                        if (edge.y >= s.foot.y + s.height - .02f) throw new InvalidOperationException(s.label + " axe is not embedded in its block");
                    }
                    finally { Object.DestroyImmediate(headMesh); Object.DestroyImmediate(handleMesh); }
                }
                report.Add(s.label + ": PASS closed stump, soil burial and five top-support rays" + (s.axe ? "; closed head/handle, joined eye and blade embedded in wood" : ""));
            }
            finally { Object.DestroyImmediate(probe); Object.DestroyImmediate(mesh); }
        }

        [MenuItem("ProjectHollywood/Cristal Lake/Refine existing chopping props")]
        public static void RefineChoppingProps()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var scene = EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single); ResetState(); flintDone.Clear(); Directory.CreateDirectory(ChoppingReview);
            foreach (string path in AssetDatabase.FindAssets("t:Material",new[] { Mats }).Select(AssetDatabase.GUIDToAssetPath))
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>(path); if (m.name.StartsWith("CL_",StringComparison.Ordinal)) matCache[m.name.Substring(3)] = m;
            }
            Material Shared(string name) => Existing(Mats + "/CL_" + name + ".mat");
            logEnd = Shared("LogEnds"); bark = Shared("PineBark"); logBark = Shared("LogBark"); steel = Shared("GalvanisedSteel"); planks = Shared("WeatheredPlanks");
            stumpRings = Shared("StumpRings"); stumpMid = Shared("StumpMid"); stumpHeart = Shared("StumpHeart");
            var p = OnGround(L.Trail(58) + TrailNormal(58) * (L.TrailHalf + 1.4f));
            var tilt = Quaternion.LookRotation(TrailTangent(58)) * Quaternion.Euler(-25,0,0);
            var specs = new List<ChoppingSpec> {
                new ChoppingSpec { root="Loop trail",label="Trail axe block",foot=p,baseRadius=.42f,radius=.33f,height=.5f,side=bark,seed=17,axe=true,bloody=true,length=.85f,rotation=tilt,head=p + Vector3.up * .55f + tilt * Vector3.up * .02f },
                new ChoppingSpec { root="Loop trail",label="Cheesecake stump",foot=OnGround(new Vector3(58,0,64)),baseRadius=.34f,radius=.3f,height=.45f,side=bark,seed=23,cheese=true }
            };
            for (int i = 0; i < L.Cabins.Length; i++)
            {
                var foot = new Vector3(87.5f,0,L.Cabins[i].z - L.CabinWidth * .5f - 1);
                specs.Add(new ChoppingSpec { root=L.Cabins[i].name,label="Cabin " + (i + 1) + " chopping block",foot=foot,
                    baseRadius=.3f,radius=.28f,height=.481f,side=logBark,seed=31 + i,axe=true,length=.75f,
                    rotation=Quaternion.Euler(-24,35 + i * 20,0),head=foot + Vector3.up * .53f });
            }
            var report = new List<string>(); foreach (var spec in specs) AuditChopping(spec,report);
            foreach (string root in specs.Select(s => s.root).Distinct())
            {
                var before = new GeoSet(root == "Loop trail" ? 2 : 2.24f); var after = new GeoSet(before.tile);
                foreach (var spec in specs.Where(s => s.root == root))
                {
                    LegacyChopping(before,spec);
                    ChoppingStump(after,spec.foot,spec.baseRadius,spec.radius,spec.height,spec.side,spec.seed,false);
                    if (spec.axe) ChoppingAxe(after,spec.head,spec.rotation,spec.length,spec.bloody);
                    if (spec.bloody) after[Shared("Blood")].FaceDisc(spec.foot + Vector3.up * .5008f + TrailTangent(58) * .12f,.1f,8,Vector3.up);
                }
                foreach (var material in before.parts.Keys.Union(after.parts.Keys))
                {
                    var filter = GameObject.Find(root + " - " + material.name.Replace("CL_",""))?.GetComponent<MeshFilter>()
                        ?? throw new InvalidOperationException("Existing chopping renderer missing: " + root + " / " + material.name);
                    string originalPath = AssetDatabase.GetAssetPath(filter.sharedMesh).Replace("_ChoppingPolish.asset",".asset");
                    var source = AssetDatabase.LoadAssetAtPath<Mesh>(originalPath);
                    var legacy = before.parts.TryGetValue(material,out var old) ? old.ToMesh("Original chopping parts") : null;
                    var replacement = after.parts.TryGetValue(material,out var next) ? next.ToMesh("Refined chopping parts") : null;
                    var result = ReplaceSmallBoatParts(source,legacy,replacement,report); result.name = source.name + "_ChoppingPolish";
                    if (legacy) Object.DestroyImmediate(legacy); if (replacement) Object.DestroyImmediate(replacement);
                    if (result.uv.Length != result.vertexCount || result.tangents.Length != result.vertexCount) throw new InvalidOperationException("Missing chopping UVs/tangents");
                    string path = originalPath.Replace(".asset","_ChoppingPolish.asset"); var saved = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                    if (saved) { EditorUtility.CopySerialized(result,saved); Object.DestroyImmediate(result); EditorUtility.SetDirty(saved); }
                    else { saved = result; AssetDatabase.CreateAsset(saved,path); } filter.sharedMesh = saved;
                }
            }
            AssetDatabase.SaveAssets(); EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
            File.WriteAllLines(ChoppingReview + "/geometry-validation.txt",report);
            Debug.Log("[ChoppingProps] Refined six existing stump props and five axes; other geometry and scene components preserved.");
        }

        public static void ReviewChoppingProps()
        {
            int failures = CristalLakeValidation.Run(); File.Copy(Output + "/validation.txt",ChoppingReview + "/scene-validation.txt",true);
            if (failures > 0) throw new InvalidOperationException("Scene validation failures: " + failures);
            ProjectHollywood.Editor.OcclusionCullingBake.BakeCristalLake(); CristalLakeValidation.Capture();
        }
    }
}
#endif
