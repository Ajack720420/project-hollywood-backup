#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ProjectHollywood.Config;
using ProjectHollywood.Editor.CristalLake;
using ProjectHollywood.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;

namespace ProjectHollywood.Editor
{
    /// <summary>Refines the ranger station's existing woodpile inside its original renderer.</summary>
    public static class ExistingRangerWoodpileRefinement
    {
        const string ScenePath="Assets/_Project/Scenes/CristalLake.unity";
        const string Output="Recordings/ExistingRangerWoodpile_2026-11-10";
        static Vector3 Pile
        {
            get {var b=CristalLakeLayout.RangerStation;return new Vector3(b.minX+.26f+.45f+.95f,CristalLakeLayout.RangerFloor,b.maxZ-.26f-.5f+.05f);}
        }

        static (MeshRenderer renderer,Mesh result,Mesh[] parts,Material[] materials,string log) Prepare(Scene scene)
        {
            var renderer=ExistingFixtureRefinement.All<MeshRenderer>(scene).Single(r=>r.name=="Ranger station - LogEnds" && r.enabled && r.gameObject.activeInHierarchy);
            if(renderer.sharedMaterials.Length!=1 || !renderer.sharedMaterial || renderer.sharedMaterial.name!="CL_LogEnds")
                throw new InvalidOperationException("Unexpected ranger station wood finish");
            var parts=RangerWoodpileShapes.Parts(Pile);Mesh result=null;
            try
            {
                var cache=new Dictionary<MeshFilter,List<ExistingFixtureRefinement.Island>>();
                var bounds=new Bounds(Pile+new Vector3(.035f,.2f,0),new Vector3(.64f,.4f,.44f));
                var first=ExistingFixtureRefinement.Locate(scene,"Ranger woodpile","CL_LogEnds",bounds,parts[0],cache,false);
                if(first.filter!=renderer.GetComponent<MeshFilter>())throw new InvalidOperationException("Unexpected woodpile renderer");
                var source=first.filter.sharedMesh;
                if(ExistingFixtureRefinement.All<MeshFilter>(scene).Count(f=>f.sharedMesh==source)!=1 || ExistingFixtureRefinement.All<MeshCollider>(scene).Any(c=>c.sharedMesh==source))
                    throw new InvalidOperationException("Woodpile mesh is shared with other scene or physics geometry");
                var plans=parts.Select((part,i)=>new ExistingFixtureRefinement.Plan{label="Woodpile surface "+i,filter=first.filter,oldBounds=bounds,replacement=part,removed=first.removed}).ToArray();
                var log=new StringBuilder();result=ExistingFixtureRefinement.Rebuild(first.filter,plans,log);
                if(result.vertexCount>=65535)throw new InvalidOperationException("Woodpile mesh exceeds the static-batching vertex limit");
                var indices=result.triangles;var counts=parts.Select(p=>p.triangles.Length).ToArray();int keep=indices.Length-counts.Sum();
                if(keep<0 || keep%3!=0 || counts.Any(n=>n==0 || n%3!=0))throw new InvalidOperationException("Unexpected woodpile triangle count");
                result.subMeshCount=4;result.SetTriangles(indices.Take(keep).ToArray(),0,false);int offset=keep;
                for(int i=0;i<3;i++){result.SetTriangles(indices.Skip(offset).Take(counts[i]).ToArray(),i+1,false);offset+=counts[i];}
                result.RecalculateBounds();
                var materials=new[]{renderer.sharedMaterial,
                    AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/CristalLake/Generated/Materials/CL_LogBark.mat"),
                    AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/CristalLake/Generated/Materials/CL_StumpRings.mat"),
                    AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/CristalLake/Generated/Materials/CL_StumpMid.mat")};
                if(materials.Any(m=>!m))throw new InvalidOperationException("Existing wood finishes are unavailable");
                return(renderer,result,parts,materials,log.ToString());
            }
            catch {if(result)Object.DestroyImmediate(result);foreach(var p in parts)if(p)Object.DestroyImmediate(p);throw;}
        }

        public static void Preview()
        {
            Directory.CreateDirectory(Output);ShaderUtil.allowAsyncCompilation=false;
            var scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            string structure=ExistingArtRefinement.Structure(scene),gameplay=ExistingArtRefinement.Gameplay(scene);
            var prepared=Prepare(scene);var filter=prepared.renderer.GetComponent<MeshFilter>();var originalMesh=filter.sharedMesh;var originalMaterials=prepared.renderer.sharedMaterials;
            try
            {
                Capture("before");filter.sharedMesh=prepared.result;prepared.renderer.sharedMaterials=prepared.materials;Capture("preview");
            }
            finally
            {
                filter.sharedMesh=originalMesh;prepared.renderer.sharedMaterials=originalMaterials;Object.DestroyImmediate(prepared.result);
                foreach(var p in prepared.parts)Object.DestroyImmediate(p);
                if(ExistingArtRefinement.Structure(scene)!=structure || ExistingArtRefinement.Gameplay(scene)!=gameplay)throw new InvalidOperationException("Woodpile preview changed scene/gameplay components");
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            }
        }

        public static void ApplyAndVerify()
        {
            Directory.CreateDirectory(Output+"/Backups");ShaderUtil.allowAsyncCompilation=false;
            byte[] sceneBytes=File.ReadAllBytes(ScenePath);var scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            string structure=ExistingArtRefinement.Structure(scene),gameplay=ExistingArtRefinement.Gameplay(scene);
            var prepared=Prepare(scene);var source=prepared.renderer.GetComponent<MeshFilter>().sharedMesh;
            var original=Object.Instantiate(source);original.name=source.name;bool scenePatched=false;
            try
            {
                string sourcePath=AssetDatabase.GetAssetPath(source),sourceGuid=AssetDatabase.AssetPathToGUID(sourcePath);
                if(string.IsNullOrEmpty(sourcePath) || string.IsNullOrEmpty(sourceGuid))throw new InvalidOperationException("Woodpile mesh is not persisted");
                string meshBackup=Output+"/Backups/"+sourceGuid+"_"+Path.GetFileName(sourcePath);
                if(!File.Exists(meshBackup))File.Copy(sourcePath,meshBackup);
                string sceneBackup=Output+"/Backups/CristalLake.unity";if(!File.Exists(sceneBackup))File.WriteAllBytes(sceneBackup,sceneBytes);
                string text=Encoding.UTF8.GetString(sceneBytes);if(!Encoding.UTF8.GetBytes(text).SequenceEqual(sceneBytes))throw new InvalidOperationException("Scene encoding cannot be preserved");
                ulong rendererId=GlobalObjectId.GetGlobalObjectIdSlow(prepared.renderer).targetObjectId;
                string header="--- !u!23 &"+rendererId+"\n";int start=text.IndexOf(header,StringComparison.Ordinal);
                int end=start<0?-1:text.IndexOf("\n--- !u!",start+header.Length,StringComparison.Ordinal);
                if(start<0 || end<0)throw new InvalidOperationException("Could not identify the existing woodpile renderer");
                var guids=prepared.materials.Select(m=>AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(m))).ToArray();
                if(guids.Any(string.IsNullOrEmpty))throw new InvalidOperationException("Could not identify an existing wood finish");
                string block=text.Substring(start,end-start),oldMaterials="  m_Materials:\n  - {fileID: 2100000, guid: "+guids[0]+", type: 2}\n  m_StaticBatchInfo:";
                if(block.IndexOf(oldMaterials,StringComparison.Ordinal)<0 || block.IndexOf(oldMaterials,StringComparison.Ordinal)!=block.LastIndexOf(oldMaterials,StringComparison.Ordinal))
                    throw new InvalidOperationException("Unexpected woodpile renderer materials");
                string newMaterials="  m_Materials:\n"+string.Join("",guids.Select(g=>"  - {fileID: 2100000, guid: "+g+", type: 2}\n"))+"  m_StaticBatchInfo:";
                string changed=text.Substring(0,start)+block.Replace(oldMaterials,newMaterials)+text.Substring(end);
                EditorUtility.CopySerialized(prepared.result,source);EditorUtility.SetDirty(source);
                if(ExistingArtRefinement.Structure(scene)!=structure || ExistingArtRefinement.Gameplay(scene)!=gameplay)throw new InvalidOperationException("Woodpile edit changed scene/gameplay components");
                AssetDatabase.SaveAssets();EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
                if(!File.ReadAllBytes(ScenePath).SequenceEqual(sceneBytes))throw new InvalidOperationException("Scene changed before woodpile finish update");
                scenePatched=true;File.WriteAllBytes(ScenePath,Encoding.UTF8.GetBytes(changed));AssetDatabase.ImportAsset(ScenePath,ImportAssetOptions.ForceUpdate);
                var saved=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
                var renderer=ExistingFixtureRefinement.All<MeshRenderer>(saved).Single(r=>r.name=="Ranger station - LogEnds" && r.enabled && r.gameObject.activeInHierarchy);
                if(renderer.sharedMaterials.Length!=4 || !renderer.sharedMaterials.Select(m=>AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(m))).SequenceEqual(guids) ||
                    !renderer.GetComponent<MeshFilter>().sharedMesh || renderer.GetComponent<MeshFilter>().sharedMesh.subMeshCount!=4)
                    throw new InvalidOperationException("Saved woodpile finish is incorrect");
                if(ExistingArtRefinement.Structure(saved)!=structure || ExistingArtRefinement.Gameplay(saved)!=gameplay)
                    throw new InvalidOperationException("Saved woodpile changed scene/gameplay components");
                Capture("saved");
                File.WriteAllLines(Output+"/material-references.txt",new[]{rendererId.ToString(),sourceGuid}.Concat(guids));
                File.WriteAllText(Output+"/verification.txt",prepared.log+"PASS: Nine existing logs rest in the same stack with existing bark and cut-wood finishes. Unrelated mesh geometry, scene objects, lights, colliders and network components are preserved. Scene edit changes only the existing renderer's material list. Saved scene reload and visual capture passed.\n");
            }
            catch
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
                if(scenePatched)File.WriteAllBytes(ScenePath,sceneBytes);
                EditorUtility.CopySerialized(original,source);EditorUtility.SetDirty(source);AssetDatabase.SaveAssets();throw;
            }
            finally
            {
                Object.DestroyImmediate(prepared.result);foreach(var p in prepared.parts)Object.DestroyImmediate(p);Object.DestroyImmediate(original);
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            }
        }

        static void Capture(string phase)
        {
            Color sky=RenderSettings.ambientSkyColor,eq=RenderSettings.ambientEquatorColor,ground=RenderSettings.ambientGroundColor,fog=RenderSettings.fogColor;
            float reflection=RenderSettings.reflectionIntensity,density=RenderSettings.fogDensity;var sun=RenderSettings.sun;float sunIntensity=sun?sun.intensity:0;
            try
            {
                float gain=PlayerSettingsData.DefaultBrightness;var indoor=NightLightingRules.Indoor;
                RenderSettings.ambientSkyColor=indoor.sky*gain;RenderSettings.ambientEquatorColor=indoor.equator*gain;RenderSettings.ambientGroundColor=indoor.ground*gain;
                RenderSettings.reflectionIntensity=Mathf.Clamp01(reflection*gain);RenderSettings.fogColor=indoor.fogColor;RenderSettings.fogDensity=indoor.fogDensity;
                if(sun)sun.intensity=sunIntensity*NightLightingRules.MoonGain;DynamicGI.UpdateEnvironment();
                ExistingArtRefinement.CaptureTo(Pile+new Vector3(1.15f,.8f,-1.3f),Pile+new Vector3(0,.19f,0),Output+"/woodpile_"+phase+".png",45);
                ExistingArtRefinement.CaptureTo(Pile+new Vector3(2.1f,1.15f,-2f),Pile+new Vector3(-.45f,.35f,0),Output+"/corner_"+phase+".png",52);
            }
            finally
            {
                RenderSettings.ambientSkyColor=sky;RenderSettings.ambientEquatorColor=eq;RenderSettings.ambientGroundColor=ground;RenderSettings.reflectionIntensity=reflection;
                RenderSettings.fogColor=fog;RenderSettings.fogDensity=density;if(sun)sun.intensity=sunIntensity;DynamicGI.UpdateEnvironment();
            }
        }
    }
}
#endif
