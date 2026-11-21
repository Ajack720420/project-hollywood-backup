#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ProjectHollywood.Editor.FreakwoodHills;
using ProjectHollywood.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;

namespace ProjectHollywood.Editor
{
    public static class ExistingSouvenirRefinement
    {
        const string Output="Recordings/ExistingSouvenirs_2026-11-10";
        const string ScenePath="Assets/_Project/Scenes/FreakwoodHills.unity";

        public static void Apply()
        {
            Directory.CreateDirectory(Output+"/Backups");ShaderUtil.allowAsyncCompilation=false;
            var scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            string backup=Output+"/Backups/FreakwoodHills.unity";if(!File.Exists(backup))File.Copy(ScenePath,backup);
            string structure=ExistingArtRefinement.Structure(scene),gameplay=ExistingArtRefinement.Gameplay(scene);
            var plans=new List<ExistingFixtureRefinement.Plan>();var cache=new Dictionary<MeshFilter,List<ExistingFixtureRefinement.Island>>();
            var originals=new Dictionary<Mesh,Mesh>();var results=new Dictionary<Mesh,Mesh>();var log=new StringBuilder();
            int mugs=0,tins=0;
            try
            {
                void Goods(Vector3 at,float height,string material,int sides,bool tin,float yaw,string label)
                {
                    float x0=-.05f,x1=.05f,z=.05f;
                    if(sides==7){x0=-.05f*Mathf.Cos(Mathf.PI/7);z=.05f*Mathf.Sin(3*Mathf.PI/7);}
                    if(sides==10)z=.05f*Mathf.Sin(2*Mathf.PI/5);
                    var existing=new Bounds(at+new Vector3((x0+x1)*.5f,height*.5f,0),new Vector3(x1-x0,height,2*z));
                    var clearance=new Bounds(at+Vector3.up*height*.5f,yaw==0?new Vector3(.16f,height,.11f):new Vector3(.11f,height,.16f));
                    Mesh replacement=tin?SouvenirShapes.Tin(at,height):SouvenirShapes.Mug(at,height,yaw);
                    plans.Add(ExistingFixtureRefinement.Locate(scene,label,material,existing,replacement,cache,true,clearance));
                    if(tin)tins++;else mugs++;
                }
                foreach(float z in new[]{-54f,-49f,-44f})foreach(float shelf in new[]{.42f,.85f,1.28f})foreach(int side in new[]{-1,1})for(int k=0;k<8;k++)
                {
                    int mix=k+Mathf.RoundToInt(shelf*10)+side,kind=mix%4;if(kind==3)continue;
                    var at=new Vector3(40.5f+(k-3.5f)*.52f,shelf+.015f,z+side*.2f);
                    Goods(at,.11f,kind==0?"FH_Geranium":kind==1?"FH_TentCanvas":"FH_Brass",7,kind==2,0,$"Gondola {z} shelf {shelf} side {side} item {k}");
                }
                int count=0;foreach(float shelf in new[]{1.3f,1.95f,2.6f})for(int k=0;k<8;k++,count++)
                {
                    if(count%3==2)continue;var center=new Vector3(37.2f+9.6f*(k+.5f)/8,shelf+.015f,-40.34f);
                    foreach(float d in new[]{-.14f,.14f})Goods(center+Vector3.right*d,.1f,count%3==0?"FH_TentCanvas":"FH_Geranium",8,false,0,$"Wall bay {count} mug {d}");
                }
                for(int i=-2;i<=2;i++)Goods(new Vector3(FreakwoodHillsLayout.ShopFront+.9f,.6f,-43-i*.3f),.1f,i%2==0?"FH_GarmentRed":"FH_WhitePaint",10,false,90,$"Window mug {i}");
                if(mugs!=109 || tins!=36)throw new InvalidOperationException($"Incomplete souvenir selection: {mugs} mugs, {tins} tins");
                if(!File.Exists(Output+"/Souvenir_aisle_before.png"))Capture("before");
                foreach(var group in plans.GroupBy(p=>p.filter))
                {
                    var source=group.Key.sharedMesh;
                    if(ExistingFixtureRefinement.All<MeshFilter>(scene).Count(f=>f.sharedMesh==source)!=1 || ExistingFixtureRefinement.All<MeshCollider>(scene).Any(c=>c.sharedMesh==source))
                        throw new InvalidOperationException("Souvenir mesh shared with scene/physics geometry");
                    string path=AssetDatabase.GetAssetPath(source);if(string.IsNullOrEmpty(path))throw new InvalidOperationException("Souvenir mesh is not persisted");
                    string assetBackup=Output+"/Backups/"+AssetDatabase.AssetPathToGUID(path)+"_"+Path.GetFileName(path);if(!File.Exists(assetBackup))File.Copy(path,assetBackup);
                    var original=Object.Instantiate(source);original.name=source.name;originals.Add(source,original);
                    var result=ExistingFixtureRefinement.Rebuild(group.Key,group.ToArray(),log);
                    if(result.vertexCount>=65535)throw new InvalidOperationException("Souvenir refinement would cross static-batching vertex limit");
                    results.Add(source,result);
                }
                foreach(var pair in results){EditorUtility.CopySerialized(pair.Value,pair.Key);EditorUtility.SetDirty(pair.Key);}
                if(ExistingArtRefinement.Structure(scene)!=structure || ExistingArtRefinement.Gameplay(scene)!=gameplay)throw new InvalidOperationException("Souvenir refinement changed scene/gameplay data");
                AssetDatabase.SaveAssets();
                log.AppendLine($"PASS: 109 existing mugs and 36 tins refined in {results.Count} original mesh assets. No added objects, renderers, materials, lights, colliders or network components. Original shelf positions, colours, materials and collision retained; mug handles fit within verified shelf clearance. Scene file is not rewritten.");
                File.WriteAllText(Output+"/verification.txt",log.ToString());
            }
            catch
            {
                foreach(var pair in originals){EditorUtility.CopySerialized(pair.Value,pair.Key);EditorUtility.SetDirty(pair.Key);}AssetDatabase.SaveAssets();throw;
            }
            finally
            {
                foreach(var plan in plans)if(plan.replacement)Object.DestroyImmediate(plan.replacement);
                foreach(var mesh in originals.Values.Concat(results.Values))Object.DestroyImmediate(mesh);
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            }
        }

        public static void VerifySaved()
        {
            ShaderUtil.allowAsyncCompilation=false;
            var scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            string structure=ExistingArtRefinement.Structure(scene),gameplay=ExistingArtRefinement.Gameplay(scene);
            VerifyRebuildGeometry();
            Capture("saved");
            if(ExistingArtRefinement.Structure(scene)!=structure || ExistingArtRefinement.Gameplay(scene)!=gameplay)throw new InvalidOperationException("Souvenir review changed scene/gameplay data");
            File.AppendAllText(Output+"/verification.txt","Fresh-process saved-asset render review and unchanged component checks PASS.\n");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        }

        public static void FinishMugMaterials()
        {
            ShaderUtil.allowAsyncCompilation=false;
            var scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            string structure=ExistingArtRefinement.Structure(scene),gameplay=ExistingArtRefinement.Gameplay(scene);
            var plans=new List<ExistingFixtureRefinement.Plan>();var cache=new Dictionary<MeshFilter,List<ExistingFixtureRefinement.Island>>();
            var originals=new Dictionary<Mesh,Mesh>();var results=new Dictionary<Mesh,Mesh>();var log=new StringBuilder();
            try
            {
                MeshFilter Destination(string name)
                {
                    var matches=ExistingFixtureRefinement.All<MeshFilter>(scene).Where(f=>f.sharedMesh &&
                        AssetDatabase.GetAssetPath(f.sharedMesh).EndsWith("/FH_Shop_arcade_FH_"+name+"_1.asset",StringComparison.Ordinal) &&
                        f.GetComponent<MeshRenderer>() && f.GetComponent<MeshRenderer>().enabled && f.gameObject.activeInHierarchy).ToArray();
                    if(matches.Length!=1)throw new InvalidOperationException("Expected one existing destination mesh: "+name);
                    return matches[0];
                }
                var red=Destination("GarmentRed");var white=Destination("WhitePaint");int count=0;
                void Transfer(Vector3 at,float height,bool isRed,string label)
                {
                    var region=new Bounds(at+Vector3.up*height*.5f,new Vector3(.16f,height,.11f));
                    var empty=new Mesh{name="Removed existing mug",bounds=new Bounds(at,Vector3.zero)};
                    ExistingFixtureRefinement.Plan removal;
                    try { removal=ExistingFixtureRefinement.Locate(scene,label+" old finish",isRed?"FH_Geranium":"FH_TentCanvas",region,empty,cache,false); }
                    catch {Object.DestroyImmediate(empty);throw;}
                    plans.Add(removal);
                    plans.Add(new ExistingFixtureRefinement.Plan{label=label+" ceramic finish",filter=isRed?red:white,oldBounds=region,
                        replacement=SouvenirShapes.Mug(at,height),counterClearance=true,removed=new HashSet<int>()});
                    count++;
                }
                foreach(float z in new[]{-54f,-49f,-44f})foreach(float shelf in new[]{.42f,.85f,1.28f})foreach(int side in new[]{-1,1})for(int k=0;k<8;k++)
                {
                    int kind=(k+Mathf.RoundToInt(shelf*10)+side)%4;if(kind!=0 && kind!=1)continue;
                    Transfer(new Vector3(40.5f+(k-3.5f)*.52f,shelf+.015f,z+side*.2f),.11f,kind==0,$"Gondola {z} shelf {shelf} side {side} item {k}");
                }
                int bay=0;foreach(float shelf in new[]{1.3f,1.95f,2.6f})for(int k=0;k<8;k++,bay++)
                {
                    if(bay%3==2)continue;var center=new Vector3(37.2f+9.6f*(k+.5f)/8,shelf+.015f,-40.34f);
                    foreach(float d in new[]{-.14f,.14f})Transfer(center+Vector3.right*d,.1f,bay%3==1,$"Wall bay {bay} mug {d}");
                }
                if(count!=104)throw new InvalidOperationException("Incomplete souvenir finish selection: "+count);
                foreach(var group in plans.GroupBy(p=>p.filter))
                {
                    var source=group.Key.sharedMesh;
                    if(ExistingFixtureRefinement.All<MeshFilter>(scene).Count(f=>f.sharedMesh==source)!=1 || ExistingFixtureRefinement.All<MeshCollider>(scene).Any(c=>c.sharedMesh==source))
                        throw new InvalidOperationException("Mug finish mesh shared with scene or physics geometry");
                    var original=Object.Instantiate(source);original.name=source.name;originals.Add(source,original);
                    var result=ExistingFixtureRefinement.Rebuild(group.Key,group.ToArray(),log);
                    if(result.vertexCount>=65535)throw new InvalidOperationException("Mug finish exceeds the static-batching vertex limit");
                    results.Add(source,result);
                }
                foreach(var pair in results){EditorUtility.CopySerialized(pair.Value,pair.Key);EditorUtility.SetDirty(pair.Key);}
                if(ExistingArtRefinement.Structure(scene)!=structure || ExistingArtRefinement.Gameplay(scene)!=gameplay)throw new InvalidOperationException("Mug finish changed scene/gameplay data");
                AssetDatabase.SaveAssets();
                log.AppendLine("PASS: 104 existing shelf mugs now use existing smooth red and white materials; five window mugs already used those materials. No added objects, renderers, materials, lights, colliders or network components. Unrelated geometry preserved.");
                File.WriteAllText(Output+"/finish-verification.txt",log.ToString());
            }
            catch
            {
                foreach(var pair in originals){EditorUtility.CopySerialized(pair.Value,pair.Key);EditorUtility.SetDirty(pair.Key);}AssetDatabase.SaveAssets();throw;
            }
            finally
            {
                foreach(var plan in plans)if(plan.replacement)Object.DestroyImmediate(plan.replacement);
                foreach(var mesh in originals.Values.Concat(results.Values))Object.DestroyImmediate(mesh);
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            }
        }

        public static void RestoreRedMugVisibility()
        {
            ShaderUtil.allowAsyncCompilation=false;
            var scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            string structure=ExistingArtRefinement.Structure(scene),gameplay=ExistingArtRefinement.Gameplay(scene);
            var plans=new List<ExistingFixtureRefinement.Plan>();var cache=new Dictionary<MeshFilter,List<ExistingFixtureRefinement.Island>>();
            var originals=new Dictionary<Mesh,Mesh>();var results=new Dictionary<Mesh,Mesh>();var log=new StringBuilder();
            try
            {
                var matches=ExistingFixtureRefinement.All<MeshFilter>(scene).Where(f=>f.sharedMesh &&
                    AssetDatabase.GetAssetPath(f.sharedMesh).EndsWith("/FH_Shop_arcade_FH_Geranium_1.asset",StringComparison.Ordinal) &&
                    f.GetComponent<MeshRenderer>() && f.GetComponent<MeshRenderer>().enabled && f.gameObject.activeInHierarchy).ToArray();
                if(matches.Length!=1)throw new InvalidOperationException("Expected the original red souvenir renderer");
                var destination=matches[0];int count=0;
                void Transfer(Vector3 at,float height,string label)
                {
                    var region=new Bounds(at+Vector3.up*height*.5f,new Vector3(.16f,height,.11f));
                    var empty=new Mesh{name="Transferred red mug",bounds=new Bounds(at,Vector3.zero)};
                    ExistingFixtureRefinement.Plan removal;
                    try { removal=ExistingFixtureRefinement.Locate(scene,label+" transferred mesh","FH_GarmentRed",region,empty,cache,false); }
                    catch {Object.DestroyImmediate(empty);throw;}
                    plans.Add(removal);
                    plans.Add(new ExistingFixtureRefinement.Plan{label=label+" original visible renderer",filter=destination,oldBounds=region,
                        replacement=SouvenirShapes.Mug(at,height,0,true),counterClearance=true,removed=new HashSet<int>()});
                    count++;
                }
                foreach(float z in new[]{-54f,-49f,-44f})foreach(float shelf in new[]{.42f,.85f,1.28f})foreach(int side in new[]{-1,1})for(int k=0;k<8;k++)
                {
                    if((k+Mathf.RoundToInt(shelf*10)+side)%4!=0)continue;
                    Transfer(new Vector3(40.5f+(k-3.5f)*.52f,shelf+.015f,z+side*.2f),.11f,$"Gondola {z} shelf {shelf} side {side} item {k}");
                }
                int bay=0;foreach(float shelf in new[]{1.3f,1.95f,2.6f})for(int k=0;k<8;k++,bay++)
                {
                    if(bay%3!=1)continue;var center=new Vector3(37.2f+9.6f*(k+.5f)/8,shelf+.015f,-40.34f);
                    foreach(float d in new[]{-.14f,.14f})Transfer(center+Vector3.right*d,.1f,$"Wall bay {bay} mug {d}");
                }
                if(count!=52)throw new InvalidOperationException("Incomplete red mug selection: "+count);
                foreach(var group in plans.GroupBy(p=>p.filter))
                {
                    var source=group.Key.sharedMesh;
                    if(ExistingFixtureRefinement.All<MeshFilter>(scene).Count(f=>f.sharedMesh==source)!=1 || ExistingFixtureRefinement.All<MeshCollider>(scene).Any(c=>c.sharedMesh==source))
                        throw new InvalidOperationException("Red mug mesh shared with scene or physics geometry");
                    var original=Object.Instantiate(source);original.name=source.name;originals.Add(source,original);
                    var result=ExistingFixtureRefinement.Rebuild(group.Key,group.ToArray(),log);
                    if(result.vertexCount>=65535)throw new InvalidOperationException("Red mugs exceed the static-batching vertex limit");
                    results.Add(source,result);
                }
                foreach(var pair in results){EditorUtility.CopySerialized(pair.Value,pair.Key);EditorUtility.SetDirty(pair.Key);}
                if(ExistingArtRefinement.Structure(scene)!=structure || ExistingArtRefinement.Gameplay(scene)!=gameplay)throw new InvalidOperationException("Red mug correction changed scene/gameplay data");
                AssetDatabase.SaveAssets();
                log.AppendLine("PASS: 52 red mugs restored to their original visible renderer with locally smoothed UVs; shared flower material and all unrelated geometry remain unchanged.");
                File.WriteAllText(Output+"/red-visibility-verification.txt",log.ToString());
            }
            catch
            {
                foreach(var pair in originals){EditorUtility.CopySerialized(pair.Value,pair.Key);EditorUtility.SetDirty(pair.Key);}AssetDatabase.SaveAssets();throw;
            }
            finally
            {
                foreach(var plan in plans)if(plan.replacement)Object.DestroyImmediate(plan.replacement);
                foreach(var mesh in originals.Values.Concat(results.Values))Object.DestroyImmediate(mesh);
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            }
        }

        static void VerifyRebuildGeometry()
        {
            // A single colour fills 52 existing shelf positions. Check the generator keeps those
            // repeated models below the 16-bit vertex limit and preserves useful geometry.
            var mugs=new Geo(2.4f);var tins=new Geo(2.4f);
            for(int i=0;i<52;i++)SouvenirShapes.Append(mugs,SouvenirShapes.Mug(new Vector3(i*.3f,0,0),.11f,0,i%2==0));
            for(int i=0;i<36;i++)SouvenirShapes.Append(tins,SouvenirShapes.Tin(new Vector3(i*.3f,0,0),.11f));
            if(mugs.Vertices>=50000 || tins.Vertices>=50000 || mugs.Triangles<10000 || tins.Triangles<5000)
                throw new InvalidOperationException("Souvenir generator vertex budget or geometry check failed");
            var mugMesh=mugs.ToMesh("Rebuild mug check");var tinMesh=tins.ToMesh("Rebuild tin check");
            try
            {
                foreach(var mesh in new[]{mugMesh,tinMesh})
                    if(mesh.vertexCount!=mesh.normals.Length || mesh.vertexCount!=mesh.uv.Length || mesh.normals.Any(n=>!float.IsFinite(n.x)||!float.IsFinite(n.y)||!float.IsFinite(n.z)||n.sqrMagnitude<.99f))
                        throw new InvalidOperationException("Souvenir rebuild has incomplete or invalid vertex data");
                Debug.Log($"Souvenir rebuild PASS: {mugMesh.vertexCount} vertices for 52 mugs, {tinMesh.vertexCount} vertices for 36 tins.");
            }
            finally {Object.DestroyImmediate(mugMesh);Object.DestroyImmediate(tinMesh);}
        }

        static void Capture(string phase)
        {
            Color sky=RenderSettings.ambientSkyColor,eq=RenderSettings.ambientEquatorColor,ground=RenderSettings.ambientGroundColor,fog=RenderSettings.fogColor;
            float reflection=RenderSettings.reflectionIntensity,density=RenderSettings.fogDensity;
            try
            {
                var indoor=NightLightingRules.DayIndoor;
                RenderSettings.ambientSkyColor=indoor.sky*2.5f;RenderSettings.ambientEquatorColor=indoor.equator*2.5f;RenderSettings.ambientGroundColor=indoor.ground*2.5f;
                RenderSettings.reflectionIntensity=Mathf.Clamp01(reflection*2.5f);RenderSettings.fogColor=indoor.fogColor;RenderSettings.fogDensity=indoor.fogDensity;DynamicGI.UpdateEnvironment();
                ExistingArtRefinement.CaptureTo(new Vector3(38.6f,1.65f,-47.85f),new Vector3(40.5f,.95f,-48.8f),Output+"/Souvenir_aisle_"+phase+".png",58);
                ExistingArtRefinement.CaptureTo(new Vector3(40.12f,1.57f,-48.18f),new Vector3(40.24f,1.35f,-48.8f),Output+"/Mugs_closeup_"+phase+".png",42);
                ExistingArtRefinement.CaptureTo(new Vector3(40f,2f,-42f),new Vector3(41.3f,1.9f,-40.34f),Output+"/Wall_goods_"+phase+".png",58);
                ExistingArtRefinement.CaptureTo(new Vector3(32.9f,1.25f,-43),new Vector3(34.9f,.65f,-43),Output+"/Window_mugs_"+phase+".png",60);

            }
            finally
            {
                RenderSettings.ambientSkyColor=sky;RenderSettings.ambientEquatorColor=eq;RenderSettings.ambientGroundColor=ground;RenderSettings.reflectionIntensity=reflection;RenderSettings.fogColor=fog;RenderSettings.fogDensity=density;
            }
        }
    }
}
#endif
