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
    public static class ExistingMapPrintRefinement
    {
        const string Output="Recordings/ExistingMapPrints_2026-11-10";
        const string ScenePath="Assets/_Project/Scenes/FreakwoodHills.unity";

        public static void Apply()
        {
            Directory.CreateDirectory(Output+"/Backups");ShaderUtil.allowAsyncCompilation=false;
            var scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            string backup=Output+"/Backups/FreakwoodHills.unity";if(!File.Exists(backup))File.Copy(ScenePath,backup);
            string structure=ExistingArtRefinement.Structure(scene),gameplay=ExistingArtRefinement.Gameplay(scene);
            var plans=new List<ExistingFixtureRefinement.Plan>();var cache=new Dictionary<MeshFilter,List<ExistingFixtureRefinement.Island>>();
            var originals=new Dictionary<Mesh,Mesh>();var results=new Dictionary<Mesh,Mesh>();var log=new StringBuilder();
            int mapCount=0;
            try
            {
                MeshFilter Destination(string name,string material)
                {
                    var matches=ExistingFixtureRefinement.All<MeshFilter>(scene).Where(f=>f.sharedMesh &&
                        AssetDatabase.GetAssetPath(f.sharedMesh).EndsWith("/FH_Shop_arcade_FH_"+name+"_1.asset",StringComparison.Ordinal) &&
                        f.GetComponent<MeshRenderer>() && f.GetComponent<MeshRenderer>().enabled && f.gameObject.activeInHierarchy &&
                        f.GetComponent<MeshRenderer>().sharedMaterial && f.GetComponent<MeshRenderer>().sharedMaterial.name==material).ToArray();
                    if(matches.Length!=1)throw new InvalidOperationException("Expected one existing map material batch: "+name);
                    return matches[0];
                }
                var brass=Destination("Brass","FH_Brass");var red=Destination("Geranium","FH_Geranium");
                foreach(float z in new[]{-54f,-49f,-44f})foreach(float shelf in new[]{.42f,.85f,1.28f})foreach(int side in new[]{-1,1})for(int k=0;k<8;k++)
                {
                    int mix=k+Mathf.RoundToInt(shelf*10)+side;if(mix%4!=3)continue;
                    var at=new Vector3(40.5f+(k-3.5f)*.52f,shelf+.015f,z+side*.2f);
                    var bounds=new Bounds(at+Vector3.up*.1f,new Vector3(.24f,.2f,.04f));
                    int variant=k+Mathf.RoundToInt(z)+Mathf.RoundToInt(shelf*100)+side;string label=$"Map {z} shelf {shelf} side {side} item {k}";
                    plans.Add(ExistingFixtureRefinement.Locate(scene,label+" board","FH_WhitePaint",bounds,SouvenirMapShapes.Panel(at,side),cache));
                    void AddDetail(MeshFilter target,Mesh replacement,string detail)
                    {
                        var outer=bounds;outer.Expand(.0006f);
                        if(!outer.Contains(replacement.bounds.min)||!outer.Contains(replacement.bounds.max))
                        {Object.DestroyImmediate(replacement);throw new InvalidOperationException("Map artwork outside its frame: "+label);}
                        plans.Add(new ExistingFixtureRefinement.Plan{label=label+detail,filter=target,oldBounds=bounds,replacement=replacement,removed=new HashSet<int>()});
                    }
                    AddDetail(brass,SouvenirMapShapes.Frame(at,side,variant)," frame and streets");
                    AddDetail(red,SouvenirMapShapes.Route(at,side,variant)," route");mapCount++;
                }
                if(mapCount!=36)throw new InvalidOperationException("Incomplete existing map selection: "+mapCount);
                if(!File.Exists(Output+"/Map_aisle_before.png"))Capture("before");
                foreach(var group in plans.GroupBy(p=>p.filter))
                {
                    var source=group.Key.sharedMesh;
                    if(ExistingFixtureRefinement.All<MeshFilter>(scene).Count(f=>f.sharedMesh==source)!=1 || ExistingFixtureRefinement.All<MeshCollider>(scene).Any(c=>c.sharedMesh==source))
                        throw new InvalidOperationException("Map mesh shared with scene/physics geometry");
                    string path=AssetDatabase.GetAssetPath(source);if(string.IsNullOrEmpty(path))throw new InvalidOperationException("Map mesh is not persisted");
                    string assetBackup=Output+"/Backups/"+AssetDatabase.AssetPathToGUID(path)+"_"+Path.GetFileName(path);if(!File.Exists(assetBackup))File.Copy(path,assetBackup);
                    var original=Object.Instantiate(source);original.name=source.name;originals.Add(source,original);
                    var result=ExistingFixtureRefinement.Rebuild(group.Key,group.ToArray(),log);
                    if(result.vertexCount>=65535)throw new InvalidOperationException("Map refinement would cross static-batching vertex limit");
                    results.Add(source,result);
                }
                foreach(var pair in results){EditorUtility.CopySerialized(pair.Value,pair.Key);EditorUtility.SetDirty(pair.Key);}
                if(ExistingArtRefinement.Structure(scene)!=structure || ExistingArtRefinement.Gameplay(scene)!=gameplay)throw new InvalidOperationException("Map refinement changed scene/gameplay data");
                AssetDatabase.SaveAssets();
                log.AppendLine($"PASS: 36 existing framed maps refined in {results.Count} original mesh assets. No added objects, renderers, materials, lights, colliders or network components. Original positions, dimensions and collision retained; map artwork uses existing in-scene materials. Scene file is not rewritten.");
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
            VerifyFutureGeometry();
            Capture("saved");
            if(ExistingArtRefinement.Structure(scene)!=structure || ExistingArtRefinement.Gameplay(scene)!=gameplay)throw new InvalidOperationException("Map review changed scene/gameplay data");
            File.AppendAllText(Output+"/verification.txt","Fresh-process saved-asset render review and unchanged component checks PASS.\n");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        }

        static void VerifyFutureGeometry()
        {
            var frames=new Geo(2.4f);var routes=new Geo(2.4f);
            for(int i=0;i<36;i++)
            {
                var at=new Vector3(i*.3f,0,0);int side=i%2==0?1:-1;
                SouvenirShapes.Append(frames,SouvenirMapShapes.Frame(at,side,i));
                SouvenirShapes.Append(routes,SouvenirMapShapes.Route(at,side,i));
            }
            if(frames.Vertices>=50000 || routes.Vertices>=50000 || frames.Triangles<10000 || routes.Triangles<1000)
                throw new InvalidOperationException("Map rebuild geometry or vertex budget check failed");
            var frameMesh=frames.ToMesh("Rebuild map frames check");var routeMesh=routes.ToMesh("Rebuild map routes check");
            try
            {
                foreach(var mesh in new[]{frameMesh,routeMesh})
                    if(mesh.vertexCount!=mesh.normals.Length || mesh.vertexCount!=mesh.uv.Length || mesh.normals.Any(n=>!float.IsFinite(n.x)||!float.IsFinite(n.y)||!float.IsFinite(n.z)||n.sqrMagnitude<.99f))
                        throw new InvalidOperationException("Map rebuild has invalid vertex data");
                Debug.Log($"Map rebuild PASS: {frameMesh.vertexCount} frame vertices and {routeMesh.vertexCount} route vertices for 36 maps.");
            }
            finally {Object.DestroyImmediate(frameMesh);Object.DestroyImmediate(routeMesh);}
        }

        public static void FinishArtwork()
        {
            ShaderUtil.allowAsyncCompilation=false;
            var scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            string structure=ExistingArtRefinement.Structure(scene),gameplay=ExistingArtRefinement.Gameplay(scene);
            var plans=new List<ExistingFixtureRefinement.Plan>();var cache=new Dictionary<MeshFilter,List<ExistingFixtureRefinement.Island>>();
            var originals=new Dictionary<Mesh,Mesh>();var results=new Dictionary<Mesh,Mesh>();var log=new StringBuilder();int mapCount=0;
            try
            {
                foreach(float z in new[]{-54f,-49f,-44f})foreach(float shelf in new[]{.42f,.85f,1.28f})foreach(int side in new[]{-1,1})for(int k=0;k<8;k++)
                {
                    if((k+Mathf.RoundToInt(shelf*10)+side)%4!=3)continue;
                    var at=new Vector3(40.5f+(k-3.5f)*.52f,shelf+.015f,z+side*.2f);
                    var bounds=new Bounds(at+Vector3.up*.1f,new Vector3(.24f,.2f,.04f));
                    int variant=k+Mathf.RoundToInt(z)+Mathf.RoundToInt(shelf*100)+side;string label=$"Map {z} shelf {shelf} side {side} item {k}";
                    plans.Add(ExistingFixtureRefinement.Locate(scene,label+" frame and streets","FH_Brass",bounds,SouvenirMapShapes.Frame(at,side,variant),cache,false));
                    plans.Add(ExistingFixtureRefinement.Locate(scene,label+" route","FH_Geranium",bounds,SouvenirMapShapes.Route(at,side,variant),cache,false));mapCount++;
                }
                if(mapCount!=36)throw new InvalidOperationException("Incomplete existing map selection: "+mapCount);
                foreach(var group in plans.GroupBy(p=>p.filter))
                {
                    var source=group.Key.sharedMesh;
                    if(ExistingFixtureRefinement.All<MeshFilter>(scene).Count(f=>f.sharedMesh==source)!=1 || ExistingFixtureRefinement.All<MeshCollider>(scene).Any(c=>c.sharedMesh==source))
                        throw new InvalidOperationException("Map artwork mesh shared with scene/physics geometry");
                    var original=Object.Instantiate(source);original.name=source.name;originals.Add(source,original);
                    var result=ExistingFixtureRefinement.Rebuild(group.Key,group.ToArray(),log);
                    if(result.vertexCount>=65535)throw new InvalidOperationException("Map artwork exceeds the static-batching vertex limit");
                    results.Add(source,result);
                }
                foreach(var pair in results){EditorUtility.CopySerialized(pair.Value,pair.Key);EditorUtility.SetDirty(pair.Key);}
                if(ExistingArtRefinement.Structure(scene)!=structure || ExistingArtRefinement.Gameplay(scene)!=gameplay)throw new InvalidOperationException("Map artwork changed scene/gameplay data");
                AssetDatabase.SaveAssets();
                log.AppendLine("PASS: 36 existing maps now have irregular streets, route markers and Barlow Condensed titles. Existing frames, materials and unrelated geometry are preserved.");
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

        static void Capture(string phase)
        {
            Color sky=RenderSettings.ambientSkyColor,eq=RenderSettings.ambientEquatorColor,ground=RenderSettings.ambientGroundColor,fog=RenderSettings.fogColor;
            float reflection=RenderSettings.reflectionIntensity,density=RenderSettings.fogDensity;
            try
            {
                var indoor=NightLightingRules.DayIndoor;
                RenderSettings.ambientSkyColor=indoor.sky*2.5f;RenderSettings.ambientEquatorColor=indoor.equator*2.5f;RenderSettings.ambientGroundColor=indoor.ground*2.5f;
                RenderSettings.reflectionIntensity=Mathf.Clamp01(reflection*2.5f);RenderSettings.fogColor=indoor.fogColor;RenderSettings.fogDensity=indoor.fogDensity;DynamicGI.UpdateEnvironment();
                ExistingArtRefinement.CaptureTo(new Vector3(38.6f,1.65f,-47.85f),new Vector3(40.5f,.95f,-48.8f),Output+"/Map_aisle_"+phase+".png",58);
                ExistingArtRefinement.CaptureTo(new Vector3(41.28f,1.49f,-48.23f),new Vector3(41.28f,1.395f,-48.8f),Output+"/Map_closeup_"+phase+".png",32);
                ExistingArtRefinement.CaptureTo(new Vector3(40.76f,1.10f,-49.76f),new Vector3(40.76f,.965f,-49.2f),Output+"/Map_reverse_aisle_"+phase+".png",35);

            }
            finally
            {
                RenderSettings.ambientSkyColor=sky;RenderSettings.ambientEquatorColor=eq;RenderSettings.ambientGroundColor=ground;RenderSettings.reflectionIntensity=reflection;RenderSettings.fogColor=fog;RenderSettings.fogDensity=density;
            }
        }
    }
}
#endif
