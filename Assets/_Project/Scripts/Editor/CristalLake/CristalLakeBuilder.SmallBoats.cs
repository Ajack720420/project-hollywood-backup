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
        const string BoatReview = "Recordings/SmallBoatShape_2026-11-09";
        static Material BoatCoating(string name, Color color) => YachtPbr(name, color, "MarineCoating", .75f);
        static Material CanoeLining() => Flint(Mat("CanoeInside",new Color(.62f,.5f,.36f),.3f),"Wood095",albedo:false,tiling:2,normalScale:.18f,contrast:.2f,occlusion:.2f);
        static float BoatKeel(float t,float depth) => Mathf.Pow(Mathf.Abs(t-.5f)*2,2)*depth*.48f;
        static float RackBoatHeight(int level) => .585f+level*.6f-BoatKeel(.5f+1.2f/3.4f,.3f);

        static void BoatSection(float t,float beam,float depth,bool square,out float width,out float sheer,out float keel)
        {
            float w=Mathf.Sin(t*Mathf.PI);if(square&&t<.5f)w=Mathf.Max(w,.62f);
            width=Mathf.Max(.055f,Mathf.Pow(Mathf.Max(w,.02f),.6f)*beam*.5f);
            float lift=square&&t<.5f ? .15f : .45f;
            sheer=depth+Mathf.Pow(Mathf.Abs(t-.5f)*2,3)*depth*lift;keel=BoatKeel(t,depth);
        }

        static Vector2 BoatPoint(float t,float angle,float beam,float depth,bool square,bool inner)
        {
            BoatSection(t,beam,depth,square,out float w,out float sheer,out float keel);
            float c=Mathf.Cos(angle),x=Mathf.Sin(angle)*w,y=Mathf.Lerp(keel,sheer,1-c);
            if(inner)
            {
                float thick=Mathf.Min(.025f,beam*.028f);x*=Mathf.Max(.4f,1-thick/w);
                float endWidth=square&&t<.5f ? .035f : .075f;
                float endLift=Mathf.Exp(-Mathf.Pow(Mathf.Min(t,1-t)/endWidth,2));
                y=Mathf.Lerp(y+thick*c*c,sheer-thick*c*c,endLift);
            }
            return new Vector2(x,y);
        }

        static void BoatPatch(Geo g,List<Vector3[]> rows,bool inward)
        {
            int nr=rows.Count,nc=rows[0].Length;var normals=new Vector3[nr,nc];var u=new float[nr,nc];var v=new float[nr,nc];
            for(int r=0;r<nr;r++)for(int c=0;c<nc;c++)
            {u[r,c]=r==0?0:u[r-1,c]+Vector3.Distance(rows[r][c],rows[r-1][c]);v[r,c]=c==0?0:v[r,c-1]+Vector3.Distance(rows[r][c],rows[r][c-1]);}
            for(int r=0;r+1<nr;r++)for(int c=0;c+1<nc;c++)
            {
                var n=Vector3.Cross(rows[r][c+1]-rows[r][c],rows[r+1][c]-rows[r][c]);if(inward)n=-n;
                normals[r,c]+=n;normals[r,c+1]+=n;normals[r+1,c]+=n;normals[r+1,c+1]+=n;
            }
            for(int r=0;r+1<nr;r++)for(int c=0;c+1<nc;c++)
            {
                Vector2 U(int a,int b)=>new Vector2(u[a,b],v[a,b])/g.tile;
                g.TriSmoothUV(rows[r][c],rows[r][c+1],rows[r+1][c+1],normals[r,c],normals[r,c+1],normals[r+1,c+1],U(r,c),U(r,c+1),U(r+1,c+1));
                g.TriSmoothUV(rows[r][c],rows[r+1][c+1],rows[r+1][c],normals[r,c],normals[r+1,c+1],normals[r+1,c],U(r,c),U(r+1,c+1),U(r+1,c));
            }
        }

        static void BoatShell(Geo outer,Geo inner,Vector3 centre,Vector3 along,float length,float beam,float depth,bool square,
            out List<Vector3[]> outside,out List<Vector3[]> inside)
        {
            along.y=0;along.Normalize();var side=Vector3.Cross(Vector3.up,along);
            const int stations=25,half=8;outside=new List<Vector3[]>();inside=new List<Vector3[]>();
            for(int r=0;r<stations;r++)
            {
                float t=r/(float)(stations-1);var row=new Vector3[half*2+1];var lining=new Vector3[row.Length];
                for(int c=-half;c<=half;c++)
                {
                    float a=c/(float)half*Mathf.PI*.5f;var p=BoatPoint(t,a,beam,depth,square,false);var q=BoatPoint(t,a,beam,depth,square,true);
                    row[c+half]=centre+along*((t-.5f)*length)+side*p.x+Vector3.up*p.y;
                    lining[c+half]=centre+along*((t-.5f)*length)+side*q.x+Vector3.up*q.y;
                }
                outside.Add(row);inside.Add(lining);
            }
            BoatPatch(outer,outside,false);BoatPatch(inner,inside,true);
            for(int r=0;r+1<stations;r++)foreach(int c in new[]{0,half*2})
                outer.Quad(outside[r][c],outside[r+1][c],inside[r+1][c],inside[r][c],Vector3.up);
            foreach(int end in new[]{0,stations-1})for(int c=0;c<half*2;c++)
                inner.Quad(outside[end][c],inside[end][c],inside[end][c+1],outside[end][c+1],along*(end==0?-1:1));
        }

        static void BoatRail(Geo g,IList<Vector3> path,float radius)
        {
            const int sides=8;var points=new Vector3[path.Count,sides+1];var normals=new Vector3[path.Count,sides+1];var uv=new Vector2[path.Count,sides+1];float run=0;
            for(int r=0;r<path.Count;r++)
            {
                if(r>0)run+=Vector3.Distance(path[r],path[r-1]);
                var tangent=(path[Mathf.Min(path.Count-1,r+1)]-path[Mathf.Max(0,r-1)]).normalized;
                var across=Vector3.Cross(tangent,Vector3.up).normalized;var up=Vector3.Cross(across,tangent).normalized;
                for(int c=0;c<=sides;c++)
                {
                    float a=(c%sides)*Mathf.PI*2/sides;var n=across*Mathf.Cos(a)+up*Mathf.Sin(a);
                    points[r,c]=path[r]+n*radius;normals[r,c]=n;uv[r,c]=new Vector2(run,c*Mathf.PI*2*radius/sides)/g.tile;
                }
            }
            for(int r=0;r+1<path.Count;r++)for(int c=0;c<sides;c++)
            {
                g.TriSmoothUV(points[r,c],points[r+1,c],points[r+1,c+1],normals[r,c],normals[r+1,c],normals[r+1,c+1],uv[r,c],uv[r+1,c],uv[r+1,c+1]);
                g.TriSmoothUV(points[r,c],points[r+1,c+1],points[r,c+1],normals[r,c],normals[r+1,c+1],normals[r,c+1],uv[r,c],uv[r+1,c+1],uv[r,c+1]);
            }
            foreach(int end in new[]{0,path.Count-1})
            {
                var ring=new List<Vector3>();for(int c=0;c<sides;c++)ring.Add(points[end,c]);
                var normal=end==0?(path[0]-path[1]).normalized:(path[end]-path[end-1]).normalized;g.Poly(normal,ring);
            }
        }

        static float BoatSeatHalfWidth(float t,float beam,float depth,bool square,out float seatY)
        {
            BoatSection(t,beam,depth,square,out _,out float sheer,out _);seatY=sheer-depth*.23f;
            float lo=0,hi=Mathf.PI*.5f;for(int i=0;i<20;i++){float mid=(lo+hi)*.5f;if(BoatPoint(t,mid,beam,depth,square,true).y<seatY)lo=mid;else hi=mid;}
            return BoatPoint(t,(lo+hi)*.5f,beam,depth,square,true).x+.006f;
        }

        static void BoatThwart(Geo g,Vector3 centre,Vector3 along,float length,float beam,float depth,bool square,float t)
        {
            along.y=0;along.Normalize();var rotation=Quaternion.LookRotation(along);
            float half=BoatSeatHalfWidth(t,beam,depth,square,out float y);var top=centre+along*((t-.5f)*length)+Vector3.up*y;
            // Author in the board's frame so the existing wood grain follows its length across the boat.
            var local=new Geo(g.tile);SeatingBoard(local,Vector3.zero,Quaternion.identity,half*2,.22f,.035f,.04f);var mesh=local.ToMesh("Thwart");
            var v=mesh.vertices;var n=mesh.normals;var uv=mesh.uv;var triangles=mesh.triangles;
            for(int i=0;i<triangles.Length;i+=3)
            {
                int a=triangles[i],b=triangles[i+1],c=triangles[i+2];
                g.TriSmoothUV(top+rotation*v[a],top+rotation*v[b],top+rotation*v[c],rotation*n[a],rotation*n[b],rotation*n[c],uv[a],uv[b],uv[c]);
            }
            Object.DestroyImmediate(mesh);
        }

        static void SmallHull(GeoSet set,Material outside,Material inside,Vector3 centre,Vector3 along,float length,float beam,float depth,bool squareStern)
        {
            BoatShell(set[outside],set[inside],centre,along,length,beam,depth,squareStern,out var outer,out _);
            var side=Vector3.Cross(Vector3.up,along.normalized);
            foreach(int sign in new[]{-1,1})
            {
                int c=sign<0?0:outer[0].Length-1;
                BoatRail(set[planks],outer.Select(row=>row[c]-side*(sign*.008f)+Vector3.up*.004f).ToArray(),.022f);
            }
            foreach(float t in new[]{.32f,.7f})BoatThwart(set[planks],centre,along,length,beam,depth,squareStern,t);
        }

        sealed class SmallBoatSpec
        {
            public string name,root;public Material outside,inside;public Vector3 oldCentre,centre,along;public float length,beam,depth;public bool square;public int rack=-1;
        }

        static string BoatTriangleKey(Vector3 a,Vector3 b,Vector3 c)
        {
            string P(Vector3 p)=>Mathf.RoundToInt(p.x*10000)+","+Mathf.RoundToInt(p.y*10000)+","+Mathf.RoundToInt(p.z*10000);
            var values=new[]{P(a),P(b),P(c)};Array.Sort(values,StringComparer.Ordinal);return string.Join("|",values);
        }

        static Mesh ReplaceSmallBoatParts(Mesh source,Mesh legacy,Mesh replacement,List<string> report)
        {
            var keys=new HashSet<string>();int expected=0;
            if(legacy){var p=legacy.vertices;var t=legacy.triangles;expected=t.Length/3;for(int i=0;i<t.Length;i+=3)keys.Add(BoatTriangleKey(p[t[i]],p[t[i+1]],p[t[i+2]]));}
            var v=source.vertices;var n=source.normals;var uv=source.uv;var triangles=source.triangles;var output=new List<int>();int removed=0;
            for(int i=0;i<triangles.Length;i+=3)
            {if(keys.Contains(BoatTriangleKey(v[triangles[i]],v[triangles[i+1]],v[triangles[i+2]])))removed++;else{output.Add(triangles[i]);output.Add(triangles[i+1]);output.Add(triangles[i+2]);}}
            if(removed!=expected)throw new InvalidOperationException($"{source.name}: matched {removed}/{expected} original boat triangles; refusing partial edit");
            var positions=v.ToList();var normals=n.ToList();var textures=uv.ToList();
            if(replacement){int start=positions.Count;positions.AddRange(replacement.vertices);normals.AddRange(replacement.normals);textures.AddRange(replacement.uv);output.AddRange(replacement.triangles.Select(i=>i+start));}
            var result=new Mesh{name=source.name+"_BoatPolish",indexFormat=IndexFormat.UInt32};result.SetVertices(positions);result.SetNormals(normals);result.SetUVs(0,textures);result.SetTriangles(output,0);result.RecalculateTangents();result.RecalculateBounds();
            report.Add($"{source.name}: replaced exactly {removed} original boat triangles; retained all {triangles.Length/3-removed} other triangles");return result;
        }

        static void AuditSmallBoat(SmallBoatSpec boat,List<string> report)
        {
            var shell=new Geo();BoatShell(shell,shell,boat.centre,boat.along,boat.length,boat.beam,boat.depth,boat.square,out _,out _);var mesh=shell.ToMesh(boat.name);
            ValidateClosedSkiMesh(mesh,boat.name);
            var probe=new GameObject("Temporary boat geometry audit");
            try
            {
                var collider=probe.AddComponent<MeshCollider>();collider.sharedMesh=mesh;var side=Vector3.Cross(Vector3.up,boat.along.normalized);
                foreach(float t in boat.square?new[]{.32f,.5f,.7f}:new[]{.32f,.7f})
                {
                    float half=BoatSeatHalfWidth(t,boat.beam,boat.depth,boat.square,out float y);var middle=boat.centre+boat.along*((t-.5f)*boat.length)+Vector3.up*(y-.015f);
                    foreach(int sign in new[]{-1,1})if(!collider.Raycast(new Ray(middle,side*sign),out var hit,boat.beam)||Mathf.Abs(hit.distance-half)>.08f)throw new InvalidOperationException("Unsupported boat seat "+boat.name);
                }
                if(boat.rack>=0)foreach(int sign in new[]{-1,1})
                {
                    float shelf=.58f+boat.rack*.6f;var point=new Vector3(boat.centre.x,shelf-.1f,boat.centre.z+sign*1.2f);
                    if(!collider.Raycast(new Ray(point,Vector3.up),out var hit,.5f)||Mathf.Abs(hit.point.y-shelf-.005f)>.015f)throw new InvalidOperationException("Boat is not seated on rack "+boat.name);
                }
            }
            finally{Object.DestroyImmediate(probe);Object.DestroyImmediate(mesh);}
            report.Add(boat.name+": PASS closed shell with consistent facing; seats meet inner walls"+(boat.rack>=0?"; both rack contacts verified":""));
        }

        static string ConfigureRowboatWaterMask(Material lake)
        {
            const int width=128,height=256;const float length=3.8f,beam=1.35f;
            var centre=new Vector3(9.5f,L.WaterY-.05f-.12f,-18);var along=Quaternion.Euler(0,63,0)*Vector3.forward;var side=Vector3.Cross(Vector3.up,along);
            var shell=new Geo();BoatShell(shell,shell,centre,along,length,beam,.5f,true,out _,out _);var mesh=shell.ToMesh("Rowboat water exclusion source");
            var probe=new GameObject("Temporary dry-interior raster audit");var pixels=new byte[width*height];int dry=0;bool backfaces=Physics.queriesHitBackfaces;
            try
            {
                Physics.queriesHitBackfaces=false;var collider=probe.AddComponent<MeshCollider>();collider.sharedMesh=mesh;
                for(int y=0;y<height;y++)for(int x=0;x<width;x++)
                {
                    var point=centre+side*(((x+.5f)/width-.5f)*beam)+along*(((y+.5f)/height-.5f)*length);point.y=L.WaterY+.002f;
                    // An inward-facing floor below the water plane identifies dry cavity, not the water outside the hull.
                    if(collider.Raycast(new Ray(point,Vector3.down),out _,1f)){pixels[y*width+x]=255;dry++;}
                }
            }
            finally{Physics.queriesHitBackfaces=backfaces;Object.DestroyImmediate(probe);Object.DestroyImmediate(mesh);}
            if(dry<1000||dry>width*height*.8f||pixels[(height/2)*width+width/2]!=255||pixels[0]!=0)
                throw new InvalidOperationException("Invalid rowboat water-exclusion mask: "+dry);
            var mask=new Texture2D(width,height,TextureFormat.R8,false,true){name="CL_RowboatDryMask",wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear};
            mask.SetPixelData(pixels,0);mask.Apply(false,false);
            string path=Textures+"/CL_RowboatDryMask.asset";var saved=AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if(saved){EditorUtility.CopySerialized(mask,saved);Object.DestroyImmediate(mask);EditorUtility.SetDirty(saved);}else{saved=mask;AssetDatabase.CreateAsset(saved,path);}
            AssetDatabase.SaveAssetIfDirty(saved);AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport|ImportAssetOptions.ForceUpdate);
            saved=AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if(!saved||!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(saved,out string maskGuid,out long maskId)||maskId==0)
                throw new InvalidOperationException("Dry boat mask has no persistent asset identity");
            lake.SetTexture("_DryBoatMask",saved);lake.SetVector("_DryBoatBounds",new Vector4(centre.x,centre.z,beam,length));
            lake.SetVector("_DryBoatAxes",new Vector4(side.x,side.z,along.x,along.z));EditorUtility.SetDirty(lake);
            AssetDatabase.SaveAssetIfDirty(lake);
            return $"PASS dry rowboat interior: {dry} occupied mask texels, 32 KiB linear data mask; surrounding lake unchanged";
        }

        [MenuItem("ProjectHollywood/Cristal Lake/Refine existing small boats")]
        public static void RefineExistingSmallBoats()
        {
            if(!Application.isBatchMode&&!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())return;
            var scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);ResetState();flintDone.Clear();Directory.CreateDirectory(BoatReview);
            Material Shared(string name)=>Existing(Mats+"/CL_"+name+".mat");
            logEnd=Shared("LogEnds");planks=Shared("WeatheredPlanks");blackPaint=Shared("BlackEnamel");var canoe=BoatCoating("CanoeRed",new Color(.45f,.08f,.06f));var lining=CanoeLining();
            var specs=new List<SmallBoatSpec>();float z=(L.Boathouse.minZ+L.Boathouse.maxZ)*.5f;
            foreach(float x in new[]{-6f,-3.5f,5.5f}){var p=new Vector3(x,L.BoathouseWallTop-.85f,z);specs.Add(new SmallBoatSpec{name="Hanging canoe "+x,root="Boathouse",outside=canoe,inside=lining,oldCentre=p,centre=p,along=Vector3.forward,length=4.8f,beam=.85f,depth=.38f});}
            var rack=new Vector3(L.Boathouse.maxX+1.7f,0,z);rack.y=Height(rack.x,rack.z);var paints=new[]{BoatCoating("KayakYellow",new Color(.85f,.62f,.05f)),BoatCoating("KayakBlue",new Color(.06f,.22f,.5f))};
            for(int k=0;k<2;k++)specs.Add(new SmallBoatSpec{name="Rack boat "+k,root="Boathouse",outside=paints[k],inside=blackPaint,oldCentre=rack+Vector3.up*(.66f+k*.6f),centre=rack+Vector3.up*RackBoatHeight(k),along=Vector3.forward,length=3.4f,beam=.6f,depth=.3f,rack=k});
            var boat=new Vector3(9.5f,L.WaterY-.05f,-18);var rotation=Quaternion.Euler(0,63,0);specs.Add(new SmallBoatSpec{name="Floating rowboat",root="Dock",outside=BoatCoating("RowboatGreen",new Color(.12f,.2f,.16f)),inside=planks,oldCentre=boat+Vector3.down*.12f,centre=boat+Vector3.down*.12f,along=rotation*Vector3.forward,length=3.8f,beam=1.35f,depth=.5f,square=true});
            var report=new List<string>();foreach(var spec in specs)AuditSmallBoat(spec,report);
            foreach(string root in new[]{"Boathouse","Dock"})
            {
                var oldSet=new GeoSet(root=="Dock"?2:2.24f);var newSet=new GeoSet(oldSet.tile);
                foreach(var spec in specs.Where(s=>s.root==root))
                {
                    LegacySmallHull(oldSet,spec.outside,spec.inside,spec.oldCentre,spec.along,spec.length,spec.beam,spec.depth,spec.square);
                    SmallHull(newSet,spec.outside,spec.inside,spec.centre,spec.along,spec.length,spec.beam,spec.depth,spec.square);
                    if(spec.square){oldSet[planks].RBox(boat+Vector3.up*.42f,new Vector3(1.1f,.05f,.3f),rotation);BoatThwart(newSet[planks],spec.centre,spec.along,spec.length,spec.beam,spec.depth,true,.5f);}
                }
                foreach(var material in oldSet.parts.Keys.Union(newSet.parts.Keys).ToArray())
                {
                    var filter=GameObject.Find(root+" - "+material.name.Replace("CL_",""))?.GetComponent<MeshFilter>()??throw new InvalidOperationException("Existing boat material renderer missing: "+material.name);
                    string originalPath=AssetDatabase.GetAssetPath(filter.sharedMesh).Replace("_BoatPolish.asset",".asset");var original=AssetDatabase.LoadAssetAtPath<Mesh>(originalPath);
                    var legacy=oldSet.parts.TryGetValue(material,out var oldGeo)?oldGeo.ToMesh("Original boat parts"):null;var replacement=newSet.parts.TryGetValue(material,out var newGeo)?newGeo.ToMesh("Refined boat parts"):null;
                    var result=ReplaceSmallBoatParts(original,legacy,replacement,report);if(legacy)Object.DestroyImmediate(legacy);if(replacement)Object.DestroyImmediate(replacement);
                    if(result.uv.Length!=result.vertexCount||result.tangents.Length!=result.vertexCount)throw new InvalidOperationException("Missing boat UVs/tangents");
                    string path=originalPath.Replace(".asset","_BoatPolish.asset");var saved=AssetDatabase.LoadAssetAtPath<Mesh>(path);
                    if(saved){EditorUtility.CopySerialized(result,saved);Object.DestroyImmediate(result);EditorUtility.SetDirty(saved);}else{saved=result;AssetDatabase.CreateAsset(saved,path);}filter.sharedMesh=saved;
                }
            }
            report.Add(ConfigureRowboatWaterMask(Shared("LakeWater")));
            AssetDatabase.SaveAssets();EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);File.WriteAllLines(BoatReview+"/geometry-validation.txt",report);Debug.Log("[SmallBoats] Refined six existing boats; original non-boat geometry preserved.");
        }

        public static void ReviewSmallBoats()
        {
            int failures=CristalLakeValidation.Run();File.Copy(Output+"/validation.txt",BoatReview+"/scene-validation.txt",true);if(failures>0)throw new InvalidOperationException("Scene validation failures: "+failures);
            ProjectHollywood.Editor.OcclusionCullingBake.BakeCristalLake();CristalLakeValidation.Capture();
        }

        public static void RepairBoatWaterAndReview()
        {
            EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            string path=Mats+"/CL_LakeWater.mat";var lake=AssetDatabase.LoadAssetAtPath<Material>(path);
            string report=ConfigureRowboatWaterMask(lake);AssetDatabase.SaveAssets();
            AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport|ImportAssetOptions.ForceUpdate);
            lake=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(!lake.GetTexture("_DryBoatMask"))throw new InvalidOperationException("Dry boat mask reference was lost on material reload");
            File.AppendAllText(BoatReview+"/geometry-validation.txt",Environment.NewLine+report+Environment.NewLine+"PASS water-mask reference survives material reload"+Environment.NewLine);
            int failures=CristalLakeValidation.Run();File.Copy(Output+"/validation.txt",BoatReview+"/scene-validation.txt",true);
            if(failures>0)throw new InvalidOperationException("Scene validation failures: "+failures);
            CristalLakeValidation.Capture();
        }
    }
}
#endif
