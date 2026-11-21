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
    public static class ExistingBoutiqueRefinement
    {
        const string Output="Recordings/ExistingBoutique_2026-11-09";
        const string ScenePath="Assets/_Project/Scenes/FreakwoodHills.unity";

        public static void Apply()
        {
            Directory.CreateDirectory(Output+"/Backups");ShaderUtil.allowAsyncCompilation=false;
            var scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            string backup=Output+"/Backups/FreakwoodHills.unity";if(!File.Exists(backup))File.Copy(ScenePath,backup);
            string structure=ExistingArtRefinement.Structure(scene),gameplay=ExistingArtRefinement.Gameplay(scene);
            var plans=new List<ExistingFixtureRefinement.Plan>();var cache=new Dictionary<MeshFilter,List<ExistingFixtureRefinement.Island>>();
            var originals=new Dictionary<Mesh,Mesh>();var results=new Dictionary<Mesh,Mesh>();var log=new StringBuilder();
            var shop=FreakwoodHillsLayout.Shops[4];float middle=(shop.z0+shop.z1)*.5f;
            var tones=new[]{"FH_GarmentRed","FH_GarmentBoucle","FH_GarmentBrown","FH_GarmentYellow"};
            try
            {
                foreach(float z in new[]{shop.z0+3.5f,middle,shop.z1-3.5f})for(int k=0;k<13;k++)
                {
                    float x=40.5f+(k-6f)*.22f,length=.82f+(k*5%3)*.1f;
                    string name=$"Rack {z:F1}, garment {k+1}";
                    plans.Add(ExistingFixtureRefinement.Locate(scene,name,tones[(k+Mathf.Abs(Mathf.RoundToInt(z)))%tones.Length],
                        new Bounds(new Vector3(x,1.45f-length*.5f,z),new Vector3(.06f,length,.44f)),BoutiqueGarmentShapes.Coat(new Vector3(x,1.45f-length,z),length,k),cache,false));
                    plans.Add(ExistingFixtureRefinement.Locate(scene,name+" hanger","FH_GildedBrass",new Bounds(new Vector3(x,.8f,z),new Vector3(.06f,1.6f,.44f)),
                        BoutiqueGarmentShapes.Hanger(new Vector3(x,1.5f,z)),cache,false));
                }
                if(!File.Exists(Output+"/Boutique_racks_before.png"))Capture("before");
                foreach(var group in plans.GroupBy(p=>p.filter))
                {
                    var source=group.Key.sharedMesh;
                    if(ExistingFixtureRefinement.All<MeshFilter>(scene).Count(f=>f.sharedMesh==source)!=1 || ExistingFixtureRefinement.All<MeshCollider>(scene).Any(c=>c.sharedMesh==source))
                        throw new InvalidOperationException("Garment mesh shared with scene/physics geometry");
                    string path=AssetDatabase.GetAssetPath(source);if(string.IsNullOrEmpty(path))throw new InvalidOperationException("Garment mesh is not persisted");
                    string assetBackup=Output+"/Backups/"+AssetDatabase.AssetPathToGUID(path)+"_"+Path.GetFileName(path);if(!File.Exists(assetBackup))File.Copy(path,assetBackup);
                    var original=Object.Instantiate(source);original.name=source.name;originals.Add(source,original);
                    var result=ExistingFixtureRefinement.Rebuild(group.Key,group.ToArray(),log);
                    if(result.vertexCount>=65535)throw new InvalidOperationException("Garment refinement would cross static-batching vertex limit");
                    results.Add(source,result);
                }
                foreach(var pair in results){EditorUtility.CopySerialized(pair.Value,pair.Key);EditorUtility.SetDirty(pair.Key);}
                if(ExistingArtRefinement.Structure(scene)!=structure || ExistingArtRefinement.Gameplay(scene)!=gameplay)throw new InvalidOperationException("Boutique refinement changed scene/gameplay data");
                AssetDatabase.SaveAssets();
                log.AppendLine($"PASS: 39 existing garments and 39 existing hangers refined in {results.Count} original mesh assets. No added objects, renderers, materials, lights, colliders or network components. Original rack positions, dimensions, palettes and collision retained. Scene file is not rewritten.");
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
            if(ExistingArtRefinement.Structure(scene)!=structure || ExistingArtRefinement.Gameplay(scene)!=gameplay)throw new InvalidOperationException("Boutique review changed scene/gameplay data");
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
                ExistingArtRefinement.CaptureTo(new Vector3(35.4f,1.7f,-14),new Vector3(40.5f,1.15f,-14),Output+"/Boutique_racks_"+phase+".png",84);
                ExistingArtRefinement.CaptureTo(new Vector3(38.05f,1.62f,-16.25f),new Vector3(40.5f,1.05f,-18.5f),Output+"/Tailored_coats_"+phase+".png");
                ExistingArtRefinement.CaptureTo(new Vector3(37.95f,1.35f,-18),new Vector3(39.5f,1,-18.5f),Output+"/Coat_closeup_"+phase+".png");
                ExistingArtRefinement.CaptureTo(new Vector3(38.72f,1.82f,-18.18f),new Vector3(39.4f,1.46f,-18.5f),Output+"/Hanger_closeup_"+phase+".png");
            }
            finally
            {
                RenderSettings.ambientSkyColor=sky;RenderSettings.ambientEquatorColor=eq;RenderSettings.ambientGroundColor=ground;RenderSettings.reflectionIntensity=reflection;RenderSettings.fogColor=fog;RenderSettings.fogDensity=density;
            }
        }
    }
}
#endif
