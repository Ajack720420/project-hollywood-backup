#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using ProjectHollywood.Config;
using ProjectHollywood.Editor.AfterParty;
using ProjectHollywood.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;

namespace ProjectHollywood.Editor
{
    /// <summary>Refines the existing speaker cabinets and woofers without changing gameplay components.</summary>
    public static class ExistingAfterPartySpeakerRefinement
    {
        const string ScenePath="Assets/_Project/Scenes/AfterParty.unity";
        const string Output="Recordings/ExistingAfterPartySpeakers_2026-11-10";

        static string Hash(string text)
        {
            using(var sha=SHA256.Create())return Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(text)));
        }

        static void ValidateMesh(Mesh mesh,Bounds expected,string label,bool allowSmaller=false)
        {
            var clearance=expected;clearance.Expand(.0004f);
            if(allowSmaller ? !clearance.Contains(mesh.bounds.min) || !clearance.Contains(mesh.bounds.max)
                : Vector3.Distance(mesh.bounds.center,expected.center)>.0002f || Vector3.Distance(mesh.bounds.size,expected.size)>.0002f)
                throw new InvalidOperationException(label+" changed the existing footprint");
            if(mesh.vertexCount>=65535 || mesh.normals.Length!=mesh.vertexCount || mesh.uv.Length!=mesh.vertexCount ||
                mesh.normals.Any(n=>!float.IsFinite(n.x)||!float.IsFinite(n.y)||!float.IsFinite(n.z)||n.sqrMagnitude<.99f))
                throw new InvalidOperationException(label+" has invalid geometry");
        }

        public static void Apply()
        {
            Directory.CreateDirectory(Output+"/Backups");ShaderUtil.allowAsyncCompilation=false;
            byte[] originalScene=File.ReadAllBytes(ScenePath);string sceneBackup=Output+"/Backups/AfterParty.unity";
            if(!File.Exists(sceneBackup))File.WriteAllBytes(sceneBackup,originalScene);
            var scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            string structure=Hash(ExistingArtRefinement.Structure(scene)),gameplay=Hash(ExistingArtRefinement.Gameplay(scene));
            var all=ExistingFixtureRefinement.All<MeshFilter>(scene);
            var cabinets=all.Where(f=>f.name=="Speaker cabinet" && f.gameObject.activeInHierarchy && f.GetComponent<MeshRenderer>() && f.GetComponent<MeshRenderer>().enabled).ToArray();
            var woofers=all.Where(f=>f.name=="Woofer" && f.gameObject.activeInHierarchy && f.GetComponent<MeshRenderer>() && f.GetComponent<MeshRenderer>().enabled).ToArray();
            if(cabinets.Length!=26 || woofers.Length!=52)throw new InvalidOperationException($"Unexpected speaker inventory: {cabinets.Length} cabinets, {woofers.Length} woofers");
            var oldCabinet=cabinets.Select(f=>f.sharedMesh).Distinct().Single();var oldWoofer=woofers.Select(f=>f.sharedMesh).Distinct().Single();
            if(all.Count(f=>f.sharedMesh==oldCabinet)!=26 || all.Count(f=>f.sharedMesh==oldWoofer)!=52 ||
                ExistingFixtureRefinement.All<MeshCollider>(scene).Any(c=>c.sharedMesh==oldCabinet || c.sharedMesh==oldWoofer))
                throw new InvalidOperationException("Speaker meshes are shared with unrelated scene or physics geometry");
            if(AssetDatabase.GetAssetPath(oldWoofer)!=AfterPartySpeakerShapes.WooferPath || AssetDatabase.LoadAssetAtPath<Mesh>(AfterPartySpeakerShapes.CabinetPath))
                throw new InvalidOperationException("Unexpected speaker asset state");
            foreach(var filter in cabinets)
                if(!filter.GetComponent<BoxCollider>() || filter.GetComponent<MeshRenderer>().sharedMaterial.name!="AP_SpeakerCab")throw new InvalidOperationException("Unexpected cabinet component or material");
            foreach(var filter in woofers)
                if(filter.GetComponent<MeshRenderer>().sharedMaterial.name!="AP_SpeakerCone")throw new InvalidOperationException("Unexpected woofer material");
            string oldCabinetPath=AssetDatabase.GetAssetPath(oldCabinet),oldGuid=AssetDatabase.AssetPathToGUID(oldCabinetPath);
            string wooferBackup=Output+"/Backups/AP_Woofer.asset";if(!File.Exists(wooferBackup))File.Copy(AfterPartySpeakerShapes.WooferPath,wooferBackup);
            var oldWooferCopy=Object.Instantiate(oldWoofer);oldWooferCopy.name=oldWoofer.name;
            Mesh newCabinet=null,newWoofer=null;bool created=false,scenePatched=false;
            try
            {
                newCabinet=AfterPartySpeakerShapes.Cabinet();newWoofer=AfterPartySpeakerShapes.Woofer();
                ValidateMesh(newCabinet,oldCabinet.bounds,"Speaker cabinet");ValidateMesh(newWoofer,oldWoofer.bounds,"Woofer",true);
                Capture("before");
                if(!File.ReadAllBytes(ScenePath).SequenceEqual(originalScene))throw new InvalidOperationException("Scene changed during speaker refinement");
                string text=Encoding.UTF8.GetString(originalScene);if(!Encoding.UTF8.GetBytes(text).SequenceEqual(originalScene))throw new InvalidOperationException("Scene encoding cannot be preserved");
                string oldToken="guid: "+oldGuid+", type: 2";
                int references=(text.Length-text.Replace(oldToken,"").Length)/oldToken.Length;
                if(references!=26)throw new InvalidOperationException("Expected precisely 26 cabinet references in the saved scene");
                AssetDatabase.CreateAsset(newCabinet,AfterPartySpeakerShapes.CabinetPath);created=true;newCabinet=null;
                EditorUtility.CopySerialized(newWoofer,oldWoofer);EditorUtility.SetDirty(oldWoofer);AssetDatabase.SaveAssets();
                string newGuid=AssetDatabase.AssetPathToGUID(AfterPartySpeakerShapes.CabinetPath);
                if(string.IsNullOrEmpty(newGuid)||newGuid==oldGuid)throw new InvalidOperationException("Invalid refined cabinet identity");
                if(Hash(ExistingArtRefinement.Structure(scene))!=structure || Hash(ExistingArtRefinement.Gameplay(scene))!=gameplay)
                    throw new InvalidOperationException("Speaker refinement changed scene/gameplay components");
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
                if(!File.ReadAllBytes(ScenePath).SequenceEqual(originalScene))throw new InvalidOperationException("Scene changed before cabinet references were updated");
                string changed=text.Replace(oldToken,"guid: "+newGuid+", type: 2");
                scenePatched=true;File.WriteAllBytes(ScenePath,Encoding.UTF8.GetBytes(changed));
                File.WriteAllLines(Output+"/baseline-hashes.txt",new[]{structure,gameplay,oldGuid,newGuid});
                File.WriteAllText(Output+"/verification.txt",$"PASS: 26 existing cabinet mesh references updated; 52 existing woofers refined in their original shared mesh. Original box colliders, transforms, renderers, materials, lights and network components unchanged. The old shared block mesh is untouched. Scene edit is exactly 26 mesh GUID substitutions ({oldGuid} -> {newGuid}).\n");
            }
            catch
            {
                if(scenePatched)File.WriteAllBytes(ScenePath,originalScene);
                EditorUtility.CopySerialized(oldWooferCopy,oldWoofer);EditorUtility.SetDirty(oldWoofer);AssetDatabase.SaveAssets();
                if(created)AssetDatabase.DeleteAsset(AfterPartySpeakerShapes.CabinetPath);
                throw;
            }
            finally
            {
                if(newCabinet)Object.DestroyImmediate(newCabinet);if(newWoofer)Object.DestroyImmediate(newWoofer);Object.DestroyImmediate(oldWooferCopy);
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            }
        }

        public static void VerifySaved()
        {
            ShaderUtil.allowAsyncCompilation=false;
            var baseline=File.ReadAllLines(Output+"/baseline-hashes.txt");
            var scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            if(Hash(ExistingArtRefinement.Structure(scene))!=baseline[0] || Hash(ExistingArtRefinement.Gameplay(scene))!=baseline[1])
                throw new InvalidOperationException("Saved speaker refinement changed scene/gameplay components");
            var all=ExistingFixtureRefinement.All<MeshFilter>(scene);
            var cabinets=all.Where(f=>f.name=="Speaker cabinet").ToArray();var woofers=all.Where(f=>f.name=="Woofer").ToArray();
            if(cabinets.Length!=26 || woofers.Length!=52 || cabinets.Any(f=>AssetDatabase.GetAssetPath(f.sharedMesh)!=AfterPartySpeakerShapes.CabinetPath) ||
                woofers.Any(f=>AssetDatabase.GetAssetPath(f.sharedMesh)!=AfterPartySpeakerShapes.WooferPath))
                throw new InvalidOperationException("Saved speaker mesh references are incomplete");
            ValidateMesh(cabinets[0].sharedMesh,new Bounds(Vector3.zero,new Vector3(1,1.08f,.8f)),"Saved cabinet");
            ValidateMesh(woofers[0].sharedMesh,new Bounds(new Vector3(0,.04f,0),new Vector3(.432f,.08f,.432f)),"Saved woofer");
            Capture("saved");
            if(Hash(ExistingArtRefinement.Structure(scene))!=baseline[0] || Hash(ExistingArtRefinement.Gameplay(scene))!=baseline[1])
                throw new InvalidOperationException("Speaker review changed scene/gameplay components");
            File.AppendAllText(Output+"/verification.txt","Fresh-process saved-asset render, reference, collider and network checks PASS.\n");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        }

        public static void ReviewFinishes()
        {
            ShaderUtil.allowAsyncCompilation=false;
            var scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            string structure=Hash(ExistingArtRefinement.Structure(scene)),gameplay=Hash(ExistingArtRefinement.Gameplay(scene));
            var cabinet=AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/AfterParty/Generated/Materials/AP_SpeakerCab.mat");
            var cone=AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/AfterParty/Generated/Materials/AP_SpeakerCone.mat");
            if(!cabinet || !cone)throw new InvalidOperationException("Missing original speaker finishes");
            var materials=new[]{cabinet,cone};var baseColors=materials.Select(m=>m.GetColor("_BaseColor")).ToArray();
            var colors=materials.Select(m=>m.GetColor("_Color")).ToArray();var smoothness=materials.Select(m=>m.GetFloat("_Smoothness")).ToArray();
            var metallic=materials.Select(m=>m.GetFloat("_Metallic")).ToArray();
            void Set(Material m,Color color,float smooth,float metal)
            {m.SetColor("_BaseColor",color);m.SetColor("_Color",color);m.SetFloat("_Smoothness",smooth);m.SetFloat("_Metallic",metal);}
            try
            {
                Set(cabinet,new Color(.085f,.09f,.105f),.30f,0);Set(cone,new Color(.22f,.225f,.24f),.40f,.10f);Capture("finish_balanced");
                Set(cabinet,new Color(.13f,.14f,.16f),.28f,0);Set(cone,new Color(.32f,.33f,.36f),.36f,.05f);Capture("finish_lighter");
            }
            finally
            {
                for(int i=0;i<materials.Length;i++)
                {materials[i].SetColor("_BaseColor",baseColors[i]);materials[i].SetColor("_Color",colors[i]);materials[i].SetFloat("_Smoothness",smoothness[i]);materials[i].SetFloat("_Metallic",metallic[i]);}
                if(Hash(ExistingArtRefinement.Structure(scene))!=structure || Hash(ExistingArtRefinement.Gameplay(scene))!=gameplay)
                    throw new InvalidOperationException("Speaker finish review changed scene/gameplay data");
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            }
        }

        public static void FinishMaterials()
        {
            ShaderUtil.allowAsyncCompilation=false;
            var scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            string structure=Hash(ExistingArtRefinement.Structure(scene)),gameplay=Hash(ExistingArtRefinement.Gameplay(scene));
            var cabinet=AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/AfterParty/Generated/Materials/AP_SpeakerCab.mat");
            var cone=AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/AfterParty/Generated/Materials/AP_SpeakerCone.mat");
            if(!cabinet || !cone)throw new InvalidOperationException("Missing original speaker finishes");
            var materials=new[]{cabinet,cone};var baseColors=materials.Select(m=>m.GetColor("_BaseColor")).ToArray();
            var colors=materials.Select(m=>m.GetColor("_Color")).ToArray();var smoothness=materials.Select(m=>m.GetFloat("_Smoothness")).ToArray();
            var metallic=materials.Select(m=>m.GetFloat("_Metallic")).ToArray();
            try
            {
                foreach(var material in materials)
                {
                    string path=AssetDatabase.GetAssetPath(material),backup=Output+"/Backups/"+material.name+".mat";
                    if(!File.Exists(backup))File.Copy(path,backup);
                }
                void Set(Material m,Color color,float smooth,float metal)
                {m.SetColor("_BaseColor",color);m.SetColor("_Color",color);m.SetFloat("_Smoothness",smooth);m.SetFloat("_Metallic",metal);EditorUtility.SetDirty(m);}
                Set(cabinet,new Color(.11f,.12f,.14f),.30f,0);Set(cone,new Color(.28f,.29f,.31f),.38f,.08f);
                if(Hash(ExistingArtRefinement.Structure(scene))!=structure || Hash(ExistingArtRefinement.Gameplay(scene))!=gameplay)
                    throw new InvalidOperationException("Speaker finishes changed scene/gameplay components");
                AssetDatabase.SaveAssets();
                File.AppendAllText(Output+"/verification.txt","Existing cabinet and cone finishes adjusted for night readability; no lights or scene components changed.\n");
            }
            catch
            {
                for(int i=0;i<materials.Length;i++)
                {materials[i].SetColor("_BaseColor",baseColors[i]);materials[i].SetColor("_Color",colors[i]);materials[i].SetFloat("_Smoothness",smoothness[i]);materials[i].SetFloat("_Metallic",metallic[i]);EditorUtility.SetDirty(materials[i]);}
                AssetDatabase.SaveAssets();throw;
            }
            finally {EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);}
        }

        public static void FinishWooferSpacing()
        {
            ShaderUtil.allowAsyncCompilation=false;
            var baseline=File.ReadAllLines(Output+"/baseline-hashes.txt");
            var scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            if(Hash(ExistingArtRefinement.Structure(scene))!=baseline[0] || Hash(ExistingArtRefinement.Gameplay(scene))!=baseline[1])
                throw new InvalidOperationException("Unexpected scene/gameplay changes before spacing refinement");
            var source=AssetDatabase.LoadAssetAtPath<Mesh>(AfterPartySpeakerShapes.WooferPath);
            var filters=ExistingFixtureRefinement.All<MeshFilter>(scene);
            if(!source || filters.Count(f=>f.sharedMesh==source)!=52 || ExistingFixtureRefinement.All<MeshCollider>(scene).Any(c=>c.sharedMesh==source))
                throw new InvalidOperationException("Unexpected shared woofer geometry");
            var original=Object.Instantiate(source);original.name=source.name;var result=AfterPartySpeakerShapes.Woofer();
            try
            {
                ValidateMesh(result,source.bounds,"Separated woofer",true);
                ValidateMesh(result,new Bounds(new Vector3(0,.04f,0),new Vector3(.432f,.08f,.432f)),"Separated woofer");
                if(result.bounds.size.x>=.44f)throw new InvalidOperationException("Paired woofers still overlap");
                EditorUtility.CopySerialized(result,source);EditorUtility.SetDirty(source);
                if(Hash(ExistingArtRefinement.Structure(scene))!=baseline[0] || Hash(ExistingArtRefinement.Gameplay(scene))!=baseline[1])
                    throw new InvalidOperationException("Woofer spacing changed scene/gameplay data");
                AssetDatabase.SaveAssets();
                File.AppendAllText(Output+"/verification.txt","Paired woofer faces separated inside their original clearance; all 52 original transforms and collision remain unchanged.\n");
            }
            catch
            {
                EditorUtility.CopySerialized(original,source);EditorUtility.SetDirty(source);AssetDatabase.SaveAssets();throw;
            }
            finally {Object.DestroyImmediate(original);Object.DestroyImmediate(result);EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);}
        }

        static void Capture(string phase)
        {
            Color sky=RenderSettings.ambientSkyColor,eq=RenderSettings.ambientEquatorColor,ground=RenderSettings.ambientGroundColor;
            float reflection=RenderSettings.reflectionIntensity;var sun=RenderSettings.sun;float sunIntensity=sun?sun.intensity:0;
            try
            {
                float gain=PlayerSettingsData.DefaultBrightness;var outdoor=NightLightingRules.OutdoorAmbient;
                RenderSettings.ambientSkyColor=sky*(gain*outdoor.x);RenderSettings.ambientEquatorColor=eq*(gain*outdoor.y);RenderSettings.ambientGroundColor=ground*(gain*outdoor.z);
                RenderSettings.reflectionIntensity=Mathf.Clamp01(reflection*gain);if(sun)sun.intensity=sunIntensity*NightLightingRules.MoonGain;DynamicGI.UpdateEnvironment();
                ExistingArtRefinement.CaptureTo(new Vector3(1.8f,2.2f,46.4f),new Vector3(.2f,2,49.1f),Output+"/Stage_stack_"+phase+".png",48);
                ExistingArtRefinement.CaptureTo(new Vector3(.20f,2.65f,47.65f),new Vector3(.20f,2.65f,48.65f),Output+"/Speaker_closeup_"+phase+".png",55);
                ExistingArtRefinement.CaptureTo(new Vector3(10.5f,1.7f,35f),new Vector3(10.5f,1.2f,39f),Output+"/Speaker_wall_"+phase+".png",58);
            }
            finally
            {
                RenderSettings.ambientSkyColor=sky;RenderSettings.ambientEquatorColor=eq;RenderSettings.ambientGroundColor=ground;
                RenderSettings.reflectionIntensity=reflection;if(sun)sun.intensity=sunIntensity;DynamicGI.UpdateEnvironment();
            }
        }
    }
}
#endif
