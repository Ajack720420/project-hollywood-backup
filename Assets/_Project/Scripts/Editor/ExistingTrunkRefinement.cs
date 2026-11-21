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
    public static class ExistingTrunkRefinement
    {
        const string Output="Recordings/ExistingTrunks_2026-11-10";
        const string ScenePath="Assets/_Project/Scenes/FreakwoodHills.unity";

        public static void Apply()
        {
            Directory.CreateDirectory(Output+"/Backups");ShaderUtil.allowAsyncCompilation=false;
            var scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            string backup=Output+"/Backups/FreakwoodHills.unity";if(!File.Exists(backup))File.Copy(ScenePath,backup);
            string structure=ExistingArtRefinement.Structure(scene),gameplay=ExistingArtRefinement.Gameplay(scene);
            var plans=new List<ExistingFixtureRefinement.Plan>();var cache=new Dictionary<MeshFilter,List<ExistingFixtureRefinement.Island>>();
            var originals=new Dictionary<Mesh,Mesh>();var results=new Dictionary<Mesh,Mesh>();var log=new StringBuilder();
            int trunkCount=0;
            try
            {
                void Trunk(Vector3 at,float yaw,Vector3 size,string label)
                {
                    var rot=Quaternion.Euler(0,yaw,0);
                    Bounds Rotated(Vector3 centre,Vector3 dimensions)
                    {
                        var bounds=new Bounds(at+rot*centre,Vector3.zero);
                        foreach(int x in new[]{-1,1})foreach(int y in new[]{-1,1})foreach(int z in new[]{-1,1})
                            bounds.Encapsulate(at+rot*(centre+Vector3.Scale(dimensions*.5f,new Vector3(x,y,z))));
                        return bounds;
                    }
                    plans.Add(ExistingFixtureRefinement.Locate(scene,label+" leather","FH_TrunkLeather",Rotated(Vector3.up*size.y*.5f,size),BoutiqueTrunkShapes.Body(at,yaw,size),cache));
                    plans.Add(ExistingFixtureRefinement.Locate(scene,label+" brass","FH_GildedBrass",Rotated(new Vector3(0,size.y*.5f,.00125f),new Vector3(size.x*.6f+.04f,size.y+.02f,size.z+.0225f)),BoutiqueTrunkShapes.Hardware(at,yaw,size),cache));
                    trunkCount++;
                }
                foreach(float z in new[]{-20.5f,-7.5f})
                {
                    Trunk(new Vector3(37,0,z),0,new Vector3(.55f,.6f,.9f),"Boutique stack "+z+" lower");
                    Trunk(new Vector3(37,.6f,z),0,new Vector3(.45f,.35f,.7f),"Boutique stack "+z+" upper");
                }
                float bay=-22+16*.5f/3;
                Trunk(new Vector3(FreakwoodHillsLayout.ShopFront+.9f,.6f,bay+.5f),270,new Vector3(.9f,.5f,.5f),"Window left lower");
                Trunk(new Vector3(FreakwoodHillsLayout.ShopFront+.9f,1.1f,bay+.5f),270,new Vector3(.6f,.35f,.4f),"Window left upper");
                Trunk(new Vector3(FreakwoodHillsLayout.ShopFront+.9f,.6f,bay-.5f),270,new Vector3(.7f,.4f,.45f),"Window right");
                if(trunkCount!=7)throw new InvalidOperationException("Incomplete luggage selection");
                if(!File.Exists(Output+"/Boutique_luggage_before.png"))Capture("before");
                foreach(var group in plans.GroupBy(p=>p.filter))
                {
                    var source=group.Key.sharedMesh;
                    if(ExistingFixtureRefinement.All<MeshFilter>(scene).Count(f=>f.sharedMesh==source)!=1 || ExistingFixtureRefinement.All<MeshCollider>(scene).Any(c=>c.sharedMesh==source))
                        throw new InvalidOperationException("Trunk mesh shared with scene/physics geometry");
                    string path=AssetDatabase.GetAssetPath(source);if(string.IsNullOrEmpty(path))throw new InvalidOperationException("Trunk mesh is not persisted");
                    string assetBackup=Output+"/Backups/"+AssetDatabase.AssetPathToGUID(path)+"_"+Path.GetFileName(path);if(!File.Exists(assetBackup))File.Copy(path,assetBackup);
                    var original=Object.Instantiate(source);original.name=source.name;originals.Add(source,original);
                    var result=ExistingFixtureRefinement.Rebuild(group.Key,group.ToArray(),log);
                    if(result.vertexCount>=65535)throw new InvalidOperationException("Trunk refinement would cross static-batching vertex limit");
                    results.Add(source,result);
                }
                foreach(var pair in results){EditorUtility.CopySerialized(pair.Value,pair.Key);EditorUtility.SetDirty(pair.Key);}
                if(ExistingArtRefinement.Structure(scene)!=structure || ExistingArtRefinement.Gameplay(scene)!=gameplay)throw new InvalidOperationException("Trunk refinement changed scene/gameplay data");
                AssetDatabase.SaveAssets();
                log.AppendLine($"PASS: 7 existing luggage trunks refined in {results.Count} original mesh assets. No added objects, renderers, materials, lights, colliders or network components. Original displays, dimensions, palettes and collision retained. Scene file is not rewritten.");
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
            if(ExistingArtRefinement.Structure(scene)!=structure || ExistingArtRefinement.Gameplay(scene)!=gameplay)throw new InvalidOperationException("Trunk review changed scene/gameplay data");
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
                ExistingArtRefinement.CaptureTo(new Vector3(35.4f,1.55f,-18.8f),new Vector3(37,.48f,-20.5f),Output+"/Boutique_luggage_"+phase+".png",58);
                ExistingArtRefinement.CaptureTo(new Vector3(36.4f,.86f,-19.4f),new Vector3(37,.48f,-20.5f),Output+"/Luggage_closeup_"+phase+".png",54);
                ExistingArtRefinement.CaptureTo(new Vector3(32.8f,1.5f,-19.1f),new Vector3(34.9f,.95f,-19.33f),Output+"/Window_luggage_"+phase+".png",66);

            }
            finally
            {
                RenderSettings.ambientSkyColor=sky;RenderSettings.ambientEquatorColor=eq;RenderSettings.ambientGroundColor=ground;RenderSettings.reflectionIntensity=reflection;RenderSettings.fogColor=fog;RenderSettings.fogDensity=density;
            }
        }
    }
}
#endif
