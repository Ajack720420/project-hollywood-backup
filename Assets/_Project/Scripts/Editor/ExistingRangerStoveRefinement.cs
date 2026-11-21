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
    /// <summary>Refines the ranger station's existing stove inside its original material batch.</summary>
    public static class ExistingRangerStoveRefinement
    {
        const string ScenePath="Assets/_Project/Scenes/CristalLake.unity";
        const string Output="Recordings/ExistingRangerStove_2026-11-10";
        static Vector3 Foot
        {
            get {var b=CristalLakeLayout.RangerStation;return new Vector3(b.minX+.26f+.45f,CristalLakeLayout.RangerFloor,b.maxZ-.26f-.5f);}
        }

        public static void Apply()
        {
            Directory.CreateDirectory(Output+"/Backups");ShaderUtil.allowAsyncCompilation=false;
            var scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            string backup=Output+"/Backups/CristalLake.unity";if(!File.Exists(backup))File.Copy(ScenePath,backup);
            string structure=ExistingArtRefinement.Structure(scene),gameplay=ExistingArtRefinement.Gameplay(scene);
            var replacement=RangerStoveShapes.Stove(Foot);Mesh original=null,result=null,source=null;
            try
            {
                var bounds=new Bounds(Foot+Vector3.up*.345f,new Vector3(.7f,.69f,.6f));
                var cache=new Dictionary<MeshFilter,List<ExistingFixtureRefinement.Island>>();
                var plan=ExistingFixtureRefinement.Locate(scene,"Ranger station wood stove","CL_BlackIron",bounds,replacement,cache);
                source=plan.filter.sharedMesh;
                if(ExistingFixtureRefinement.All<MeshFilter>(scene).Count(f=>f.sharedMesh==source)!=1 || ExistingFixtureRefinement.All<MeshCollider>(scene).Any(c=>c.sharedMesh==source))
                    throw new InvalidOperationException("Stove batch is shared with unrelated scene or physics geometry");
                string path=AssetDatabase.GetAssetPath(source);if(string.IsNullOrEmpty(path))throw new InvalidOperationException("Stove mesh is not persisted");
                string meshBackup=Output+"/Backups/"+AssetDatabase.AssetPathToGUID(path)+"_"+Path.GetFileName(path);if(!File.Exists(meshBackup))File.Copy(path,meshBackup);
                if(!File.Exists(Output+"/Stove_closeup_before.png"))Capture("before");
                original=Object.Instantiate(source);original.name=source.name;var log=new StringBuilder();
                result=ExistingFixtureRefinement.Rebuild(plan.filter,new[]{plan},log);
                if(result.vertexCount>=65535)throw new InvalidOperationException("Stove refinement exceeds the static-batching vertex limit");
                EditorUtility.CopySerialized(result,source);EditorUtility.SetDirty(source);
                if(ExistingArtRefinement.Structure(scene)!=structure || ExistingArtRefinement.Gameplay(scene)!=gameplay)
                    throw new InvalidOperationException("Stove refinement changed scene/gameplay components");
                AssetDatabase.SaveAssets();
                log.AppendLine("PASS: Existing stove housing refined around the original ember panel. Original pipe, coffee pot, fire, light, collider, scene objects and network components retained; scene file is not rewritten.");
                File.WriteAllText(Output+"/verification.txt",log.ToString());
            }
            catch
            {
                if(source && original){EditorUtility.CopySerialized(original,source);EditorUtility.SetDirty(source);AssetDatabase.SaveAssets();}throw;
            }
            finally
            {
                if(replacement)Object.DestroyImmediate(replacement);if(original)Object.DestroyImmediate(original);if(result)Object.DestroyImmediate(result);
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            }
        }

        public static void VerifySaved()
        {
            ShaderUtil.allowAsyncCompilation=false;
            var scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            string structure=ExistingArtRefinement.Structure(scene),gameplay=ExistingArtRefinement.Gameplay(scene);
            var fire=ExistingFixtureRefinement.All<MeshRenderer>(scene).Single(r=>r.name=="Ranger station - Embers" && r.enabled && r.gameObject.activeInHierarchy);
            if(!fire.sharedMaterial || fire.sharedMaterial.name!="CL_RangerStoveFire")throw new InvalidOperationException("Saved stove fire finish is incorrect");
            Capture("saved");
            if(ExistingArtRefinement.Structure(scene)!=structure || ExistingArtRefinement.Gameplay(scene)!=gameplay)
                throw new InvalidOperationException("Stove review changed scene/gameplay components");
            File.AppendAllText(Output+"/verification.txt","Fresh-process saved-asset render and unchanged scene/gameplay checks PASS.\n");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        }

        public static void FinishFire()
        {
            ShaderUtil.allowAsyncCompilation=false;
            byte[] sceneBytes=File.ReadAllBytes(ScenePath);var scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            string structure=ExistingArtRefinement.Structure(scene),gameplay=ExistingArtRefinement.Gameplay(scene);
            var renderer=ExistingFixtureRefinement.All<MeshRenderer>(scene).Single(r=>r.name=="Ranger station - Embers" && r.enabled && r.gameObject.activeInHierarchy);
            var warm=AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/CristalLake/Generated/Materials/CL_SkyLoungeGlow.mat");
            if(!warm || !renderer.sharedMaterial || renderer.sharedMaterial.name!="CL_Embers")throw new InvalidOperationException("Unexpected existing stove fire finish");
            string oldGuid=AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(renderer.sharedMaterial));
            string newGuid=AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(warm));
            ulong rendererId=GlobalObjectId.GetGlobalObjectIdSlow(renderer).targetObjectId;
            var plans=new List<ExistingFixtureRefinement.Plan>();var cache=new Dictionary<MeshFilter,List<ExistingFixtureRefinement.Island>>();
            var originals=new Dictionary<Mesh,Mesh>();var results=new Dictionary<Mesh,Mesh>();var log=new StringBuilder();bool scenePatched=false;
            try
            {
                plans.Add(ExistingFixtureRefinement.Locate(scene,"Stove housing and fuel","CL_BlackIron",new Bounds(Foot+Vector3.up*.345f,new Vector3(.7f,.69f,.6f)),RangerStoveShapes.Stove(Foot),cache));
                plans.Add(ExistingFixtureRefinement.Locate(scene,"Stove fire","CL_Embers",new Bounds(Foot+new Vector3(.312f,.32f,0),new Vector3(.005f,.14f,.26f)),RangerStoveShapes.Fire(Foot),cache));
                foreach(var group in plans.GroupBy(p=>p.filter))
                {
                    var source=group.Key.sharedMesh;
                    if(ExistingFixtureRefinement.All<MeshFilter>(scene).Count(f=>f.sharedMesh==source)!=1 || ExistingFixtureRefinement.All<MeshCollider>(scene).Any(c=>c.sharedMesh==source))
                        throw new InvalidOperationException("Stove fire batch is shared with unrelated scene or physics geometry");
                    string path=AssetDatabase.GetAssetPath(source),backup=Output+"/Backups/"+AssetDatabase.AssetPathToGUID(path)+"_"+Path.GetFileName(path);
                    if(!File.Exists(backup))File.Copy(path,backup);
                    var original=Object.Instantiate(source);original.name=source.name;originals.Add(source,original);
                    var result=ExistingFixtureRefinement.Rebuild(group.Key,group.ToArray(),log);
                    if(result.vertexCount>=65535)throw new InvalidOperationException("Stove fire refinement exceeds the static-batching vertex limit");
                    results.Add(source,result);
                }
                string text=Encoding.UTF8.GetString(sceneBytes);if(!Encoding.UTF8.GetBytes(text).SequenceEqual(sceneBytes))throw new InvalidOperationException("Scene encoding cannot be preserved");
                string header="--- !u!23 &"+rendererId+"\n";int start=text.IndexOf(header,StringComparison.Ordinal);
                int end=start<0?-1:text.IndexOf("\n--- !u!",start+header.Length,StringComparison.Ordinal);
                if(start<0 || end<0)throw new InvalidOperationException("Could not identify the existing fire renderer in the scene");
                string block=text.Substring(start,end-start),oldToken="guid: "+oldGuid+", type: 2";
                if(block.IndexOf(oldToken,StringComparison.Ordinal)<0 || block.IndexOf(oldToken,StringComparison.Ordinal)!=block.LastIndexOf(oldToken,StringComparison.Ordinal))
                    throw new InvalidOperationException("Unexpected fire material reference");
                string changed=text.Substring(0,start)+block.Replace(oldToken,"guid: "+newGuid+", type: 2")+text.Substring(end);
                foreach(var pair in results){EditorUtility.CopySerialized(pair.Value,pair.Key);EditorUtility.SetDirty(pair.Key);}
                if(ExistingArtRefinement.Structure(scene)!=structure || ExistingArtRefinement.Gameplay(scene)!=gameplay)
                    throw new InvalidOperationException("Stove fire refinement changed scene/gameplay components");
                AssetDatabase.SaveAssets();EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
                if(!File.ReadAllBytes(ScenePath).SequenceEqual(sceneBytes))throw new InvalidOperationException("Scene changed before fire finish update");
                scenePatched=true;File.WriteAllBytes(ScenePath,Encoding.UTF8.GetBytes(changed));
                File.WriteAllLines(Output+"/fire-material-reference.txt",new[]{rendererId.ToString(),oldGuid,newGuid});
                log.AppendLine("PASS: Existing fire reshaped with dark fuel and an existing warm material; shared campfire material and all lights remain unchanged. Scene edit is one existing renderer material reference.");
                File.WriteAllText(Output+"/fire-verification.txt",log.ToString());
            }
            catch
            {
                if(scenePatched)File.WriteAllBytes(ScenePath,sceneBytes);
                foreach(var pair in originals){EditorUtility.CopySerialized(pair.Value,pair.Key);EditorUtility.SetDirty(pair.Key);}AssetDatabase.SaveAssets();throw;
            }
            finally
            {
                foreach(var plan in plans)if(plan.replacement)Object.DestroyImmediate(plan.replacement);
                foreach(var mesh in originals.Values.Concat(results.Values))Object.DestroyImmediate(mesh);
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            }
        }

        public static void FinishFlameShape()
        {
            ShaderUtil.allowAsyncCompilation=false;
            var scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            string structure=ExistingArtRefinement.Structure(scene),gameplay=ExistingArtRefinement.Gameplay(scene);
            var replacement=RangerStoveShapes.Fire(Foot);Mesh source=null,original=null,result=null;
            try
            {
                var bounds=new Bounds(Foot+new Vector3(.312f,.32f,0),new Vector3(.005f,.14f,.26f));
                var cache=new Dictionary<MeshFilter,List<ExistingFixtureRefinement.Island>>();
                var plan=ExistingFixtureRefinement.Locate(scene,"Layered stove flames","CL_SkyLoungeGlow",bounds,replacement,cache,false);
                source=plan.filter.sharedMesh;
                if(ExistingFixtureRefinement.All<MeshFilter>(scene).Count(f=>f.sharedMesh==source)!=1 || ExistingFixtureRefinement.All<MeshCollider>(scene).Any(c=>c.sharedMesh==source))
                    throw new InvalidOperationException("Stove flame mesh is shared with other scene or physics geometry");
                original=Object.Instantiate(source);original.name=source.name;var log=new StringBuilder();
                result=ExistingFixtureRefinement.Rebuild(plan.filter,new[]{plan},log);
                if(result.vertexCount>=65535)throw new InvalidOperationException("Stove flames exceed the static-batching vertex limit");
                EditorUtility.CopySerialized(result,source);EditorUtility.SetDirty(source);
                if(ExistingArtRefinement.Structure(scene)!=structure || ExistingArtRefinement.Gameplay(scene)!=gameplay)
                    throw new InvalidOperationException("Stove flame refinement changed scene/gameplay components");
                AssetDatabase.SaveAssets();log.AppendLine("PASS: Existing flame has curved layers within the original fire window; scene, light, collision and unrelated geometry are unchanged.");
                File.WriteAllText(Output+"/flame-verification.txt",log.ToString());
            }
            catch
            {
                if(source && original){EditorUtility.CopySerialized(original,source);EditorUtility.SetDirty(source);AssetDatabase.SaveAssets();}throw;
            }
            finally
            {
                if(replacement)Object.DestroyImmediate(replacement);if(original)Object.DestroyImmediate(original);if(result)Object.DestroyImmediate(result);
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            }
        }

        public static void FinishFireShader()
        {
            ShaderUtil.allowAsyncCompilation=false;
            byte[] sceneBytes=File.ReadAllBytes(ScenePath);var scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            string structure=ExistingArtRefinement.Structure(scene),gameplay=ExistingArtRefinement.Gameplay(scene);
            var renderer=ExistingFixtureRefinement.All<MeshRenderer>(scene).Single(r=>r.name=="Ranger station - Embers" && r.enabled && r.gameObject.activeInHierarchy);
            if(!renderer.sharedMaterial || renderer.sharedMaterial.name!="CL_SkyLoungeGlow")throw new InvalidOperationException("Unexpected existing stove fire finish");
            if(AssetDatabase.LoadAssetAtPath<Material>(RangerStoveShapes.FireMaterialPath))throw new InvalidOperationException("Stove fire material already exists");
            string oldGuid=AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(renderer.sharedMaterial));
            ulong rendererId=GlobalObjectId.GetGlobalObjectIdSlow(renderer).targetObjectId;
            var replacement=RangerStoveShapes.Fire(Foot);Mesh source=null,original=null,result=null;bool created=false,scenePatched=false;
            try
            {
                var cache=new Dictionary<MeshFilter,List<ExistingFixtureRefinement.Island>>();
                var bounds=new Bounds(Foot+new Vector3(.312f,.32f,0),new Vector3(.005f,.14f,.26f));
                var plan=ExistingFixtureRefinement.Locate(scene,"Stove fire surface","CL_SkyLoungeGlow",bounds,replacement,cache,false);
                if(plan.filter!=renderer.GetComponent<MeshFilter>())throw new InvalidOperationException("Unexpected stove fire mesh");
                source=plan.filter.sharedMesh;
                if(ExistingFixtureRefinement.All<MeshFilter>(scene).Count(f=>f.sharedMesh==source)!=1 || ExistingFixtureRefinement.All<MeshCollider>(scene).Any(c=>c.sharedMesh==source))
                    throw new InvalidOperationException("Stove fire mesh is shared with other scene or physics geometry");
                original=Object.Instantiate(source);original.name=source.name;var log=new StringBuilder();
                result=ExistingFixtureRefinement.Rebuild(plan.filter,new[]{plan},log);
                if(result.vertexCount>=65535)throw new InvalidOperationException("Stove fire exceeds the static-batching vertex limit");
                string text=Encoding.UTF8.GetString(sceneBytes);if(!Encoding.UTF8.GetBytes(text).SequenceEqual(sceneBytes))throw new InvalidOperationException("Scene encoding cannot be preserved");
                string header="--- !u!23 &"+rendererId+"\n";int start=text.IndexOf(header,StringComparison.Ordinal);
                int end=start<0?-1:text.IndexOf("\n--- !u!",start+header.Length,StringComparison.Ordinal);
                if(start<0 || end<0)throw new InvalidOperationException("Could not identify the existing fire renderer in the scene");
                string block=text.Substring(start,end-start),oldToken="guid: "+oldGuid+", type: 2";
                if(block.IndexOf(oldToken,StringComparison.Ordinal)<0 || block.IndexOf(oldToken,StringComparison.Ordinal)!=block.LastIndexOf(oldToken,StringComparison.Ordinal))
                    throw new InvalidOperationException("Unexpected fire material reference");
                created=true;var material=RangerStoveShapes.FireMaterial();
                string newGuid=AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(material));
                if(string.IsNullOrEmpty(newGuid) || newGuid==oldGuid)throw new InvalidOperationException("Could not identify the new fire finish");
                string changed=text.Substring(0,start)+block.Replace(oldToken,"guid: "+newGuid+", type: 2")+text.Substring(end);
                EditorUtility.CopySerialized(result,source);EditorUtility.SetDirty(source);
                if(ExistingArtRefinement.Structure(scene)!=structure || ExistingArtRefinement.Gameplay(scene)!=gameplay)
                    throw new InvalidOperationException("Stove fire refinement changed scene/gameplay components");
                AssetDatabase.SaveAssets();EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
                if(!File.ReadAllBytes(ScenePath).SequenceEqual(sceneBytes))throw new InvalidOperationException("Scene changed before fire finish update");
                scenePatched=true;File.WriteAllBytes(ScenePath,Encoding.UTF8.GetBytes(changed));
                File.WriteAllLines(Output+"/shader-material-reference.txt",new[]{rendererId.ToString(),oldGuid,newGuid});
                log.AppendLine("PASS: Existing fire surface and renderer refined with a flickering warm finish. Scene edit is one renderer material reference; shared campfire materials, lights, collision and gameplay components are unchanged.");
                File.WriteAllText(Output+"/shader-verification.txt",log.ToString());
            }
            catch
            {
                if(scenePatched)File.WriteAllBytes(ScenePath,sceneBytes);
                if(source && original){EditorUtility.CopySerialized(original,source);EditorUtility.SetDirty(source);AssetDatabase.SaveAssets();}
                if(created)AssetDatabase.DeleteAsset(RangerStoveShapes.FireMaterialPath);
                throw;
            }
            finally
            {
                if(replacement)Object.DestroyImmediate(replacement);if(original)Object.DestroyImmediate(original);if(result)Object.DestroyImmediate(result);
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            }
        }

        public static void ReviewFireFinishes()
        {
            ShaderUtil.allowAsyncCompilation=false;
            var scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            string structure=ExistingArtRefinement.Structure(scene),gameplay=ExistingArtRefinement.Gameplay(scene);
            var renderer=ExistingFixtureRefinement.All<MeshRenderer>(scene).Single(r=>r.name=="Ranger station - Embers" && r.enabled && r.gameObject.activeInHierarchy);
            var original=renderer.sharedMaterial;
            try
            {
                foreach(var item in new[]{("SkyLoungeGlow","fire_soft"),("YachtPortlight","fire_warm"),("LampShade","fire_bright")})
                {
                    var candidate=AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/CristalLake/Generated/Materials/CL_"+item.Item1+".mat");
                    if(!candidate)throw new InvalidOperationException("Missing existing warm finish: "+item.Item1);
                    renderer.sharedMaterial=candidate;Capture(item.Item2);
                }
            }
            finally
            {
                renderer.sharedMaterial=original;
                if(ExistingArtRefinement.Structure(scene)!=structure || ExistingArtRefinement.Gameplay(scene)!=gameplay)
                    throw new InvalidOperationException("Fire finish review changed scene/gameplay components");
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            }
        }

        public static void ReviewFireShader()
        {
            ShaderUtil.allowAsyncCompilation=false;
            var scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            string structure=ExistingArtRefinement.Structure(scene),gameplay=ExistingArtRefinement.Gameplay(scene);
            var renderer=ExistingFixtureRefinement.All<MeshRenderer>(scene).Single(r=>r.name=="Ranger station - Embers" && r.enabled && r.gameObject.activeInHierarchy);
            var filter=renderer.GetComponent<MeshFilter>();var originalMaterial=renderer.sharedMaterial;var originalMesh=filter.sharedMesh;
            var shader=AssetDatabase.LoadAssetAtPath<Shader>(RangerStoveShapes.FireShaderPath);
            if(!shader || !shader.isSupported)throw new InvalidOperationException("Ranger stove fire shader is unavailable");
            var material=new Material(shader);var mesh=RangerStoveShapes.Fire(Foot);
            try {renderer.sharedMaterial=material;filter.sharedMesh=mesh;Capture("fire_shader_preview");}
            finally
            {
                renderer.sharedMaterial=originalMaterial;filter.sharedMesh=originalMesh;Object.DestroyImmediate(material);Object.DestroyImmediate(mesh);
                if(ExistingArtRefinement.Structure(scene)!=structure || ExistingArtRefinement.Gameplay(scene)!=gameplay)
                    throw new InvalidOperationException("Fire shader review changed scene/gameplay components");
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
                ExistingArtRefinement.CaptureTo(Foot+new Vector3(1.75f,1.1f,-1.6f),Foot+new Vector3(.1f,.4f,0),Output+"/Ranger_stove_"+phase+".png",55);
                ExistingArtRefinement.CaptureTo(Foot+new Vector3(1.1f,.67f,-.6f),Foot+new Vector3(.14f,.39f,0),Output+"/Stove_closeup_"+phase+".png",48);
                ExistingArtRefinement.CaptureTo(new Vector3(-42.5f,2f,-77.2f),Foot+new Vector3(0,.5f,0),Output+"/Ranger_room_"+phase+".png",58);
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
