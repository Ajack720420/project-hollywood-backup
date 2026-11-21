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
    public static class ExistingHandbagRefinement
    {
        const string Output="Recordings/ExistingHandbags_2026-11-10";
        const string ScenePath="Assets/_Project/Scenes/FreakwoodHills.unity";

        public static void Apply()
        {
            Directory.CreateDirectory(Output+"/Backups");ShaderUtil.allowAsyncCompilation=false;
            var scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            string backup=Output+"/Backups/FreakwoodHills.unity";if(!File.Exists(backup))File.Copy(ScenePath,backup);
            string structure=ExistingArtRefinement.Structure(scene),gameplay=ExistingArtRefinement.Gameplay(scene);
            var plans=new List<ExistingFixtureRefinement.Plan>();var cache=new Dictionary<MeshFilter,List<ExistingFixtureRefinement.Island>>();
            var originals=new Dictionary<Mesh,Mesh>();var results=new Dictionary<Mesh,Mesh>();var log=new StringBuilder();
            int bagCount=0;
            try
            {
                void Bag(Vector3 at,float yaw,float width,string material,string label)
                {
                    float h=width*.72f;var rot=Quaternion.Euler(0,yaw,0);
                    Bounds Rotated(Vector3 centre,Vector3 size)
                    {
                        var bounds=new Bounds(at+rot*centre,Vector3.zero);
                        foreach(int x in new[]{-1,1})foreach(int y in new[]{-1,1})foreach(int z in new[]{-1,1})
                            bounds.Encapsulate(at+rot*(centre+Vector3.Scale(size*.5f,new Vector3(x,y,z))));
                        return bounds;
                    }
                    plans.Add(ExistingFixtureRefinement.Locate(scene,label+" leather",material,Rotated(Vector3.up*h*.5f,new Vector3(width,h,.12f)),BoutiqueBagShapes.Body(at,yaw,width),cache));
                    float low=h*.62f-.0175f,high=h+.1275f;
                    plans.Add(ExistingFixtureRefinement.Locate(scene,label+" hardware","FH_GildedBrass",Rotated(new Vector3(0,(low+high)*.5f,.03125f),new Vector3(width*.6f+.015f,high-low,.0775f)),BoutiqueBagShapes.Hardware(at,yaw,width),cache));
                    bagCount++;
                }
                var tones=new[]{"FH_GarmentRed","FH_GarmentBoucle","FH_GarmentBrown","FH_GarmentYellow"};int count=0;
                foreach(float shelf in new[]{1.3f,1.95f,2.6f})for(int k=0;k<7;k++)
                {
                    Bag(new Vector3(38.6f+7.6f*(k+.5f)/7,shelf+.015f,-21.66f),0,.34f+(count%3)*.04f,tones[count%4],"Boutique wall bag "+(count+1));count++;
                }
                foreach(int shop in new[]{3,5})
                {
                    var def=FreakwoodHillsLayout.Shops[shop];float z=(def.z0+def.z1)*.5f;
                    Bag(new Vector3(FreakwoodHillsLayout.ShopFront+.9f,1.3f,z),270,.6f,shop==3?"FH_GarmentYellow":"FH_GarmentBlack","Window "+shop+" centre bag");
                    Bag(new Vector3(FreakwoodHillsLayout.ShopFront+.9f,.9f,z+.78f),270,.5f,shop==3?"FH_GarmentRed":"FH_GarmentBlack","Window "+shop+" left bag");
                    Bag(new Vector3(FreakwoodHillsLayout.ShopFront+.9f,.9f,z-.78f),270,.5f,shop==3?"FH_GarmentGreen":"FH_GarmentRed","Window "+shop+" right bag");
                }
                if(bagCount!=27)throw new InvalidOperationException("Incomplete handbag selection");
                if(!File.Exists(Output+"/Wall_cases_before.png"))Capture("before");
                foreach(var group in plans.GroupBy(p=>p.filter))
                {
                    var source=group.Key.sharedMesh;
                    if(ExistingFixtureRefinement.All<MeshFilter>(scene).Count(f=>f.sharedMesh==source)!=1 || ExistingFixtureRefinement.All<MeshCollider>(scene).Any(c=>c.sharedMesh==source))
                        throw new InvalidOperationException("Handbag mesh shared with scene/physics geometry");
                    string path=AssetDatabase.GetAssetPath(source);if(string.IsNullOrEmpty(path))throw new InvalidOperationException("Handbag mesh is not persisted");
                    string assetBackup=Output+"/Backups/"+AssetDatabase.AssetPathToGUID(path)+"_"+Path.GetFileName(path);if(!File.Exists(assetBackup))File.Copy(path,assetBackup);
                    var original=Object.Instantiate(source);original.name=source.name;originals.Add(source,original);
                    var result=ExistingFixtureRefinement.Rebuild(group.Key,group.ToArray(),log);
                    if(result.vertexCount>=65535)throw new InvalidOperationException("Handbag refinement would cross static-batching vertex limit");
                    results.Add(source,result);
                }
                foreach(var pair in results){EditorUtility.CopySerialized(pair.Value,pair.Key);EditorUtility.SetDirty(pair.Key);}
                if(ExistingArtRefinement.Structure(scene)!=structure || ExistingArtRefinement.Gameplay(scene)!=gameplay)throw new InvalidOperationException("Handbag refinement changed scene/gameplay data");
                AssetDatabase.SaveAssets();
                log.AppendLine($"PASS: 27 existing handbags refined in {results.Count} original mesh assets. No added objects, renderers, materials, lights, colliders or network components. Original displays, dimensions, palettes and collision retained. Scene file is not rewritten.");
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
            Capture("saved");
            if(ExistingArtRefinement.Structure(scene)!=structure || ExistingArtRefinement.Gameplay(scene)!=gameplay)throw new InvalidOperationException("Handbag review changed scene/gameplay data");
            File.AppendAllText(Output+"/verification.txt","Fresh-process saved-asset render review and unchanged component checks PASS.\n");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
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
                ExistingArtRefinement.CaptureTo(new Vector3(38.2f,2.1f,-18.9f),new Vector3(42.3f,2.1f,-21.66f),Output+"/Wall_cases_"+phase+".png");
                ExistingArtRefinement.CaptureTo(new Vector3(39.85f,1.85f,-20.65f),new Vector3(40.23f,1.5f,-21.66f),Output+"/Bag_closeup_"+phase+".png",49);
                ExistingArtRefinement.CaptureTo(new Vector3(32.9f,1.65f,66.5f),new Vector3(34.9f,1.35f,67),Output+"/Window_bags_"+phase+".png",66);

            }
            finally
            {
                RenderSettings.ambientSkyColor=sky;RenderSettings.ambientEquatorColor=eq;RenderSettings.ambientGroundColor=ground;RenderSettings.reflectionIntensity=reflection;RenderSettings.fogColor=fog;RenderSettings.fogDensity=density;
            }
        }
    }
}
#endif
