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
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;

namespace ProjectHollywood.Editor
{
    /// <summary>Replaces only the lodge bar's existing bottle geometry in its material batches.</summary>
    public static class ExistingLodgeBottlesRefinement
    {
        const string ScenePath="Assets/_Project/Scenes/CristalLake.unity";
        const string Output="Recordings/ExistingLodgeBottles_2026-11-10";
        static readonly string[] Materials={"CL_Bottles","CL_BottleAmber","CL_BottleClear","CL_ChampagneGold"};

        static (List<ExistingFixtureRefinement.Plan> plans,Dictionary<MeshFilter,Mesh> results,string log) Prepare(Scene scene)
        {
            var plans=new List<ExistingFixtureRefinement.Plan>();var cache=new Dictionary<MeshFilter,List<ExistingFixtureRefinement.Island>>();
            var results=new Dictionary<MeshFilter,Mesh>();var log=new StringBuilder();
            void Add(Vector3 foot,float radius,float height,int kind,string label)
            {
                var replacement=LodgeBottleShapes.Bottle(foot,radius,height,kind);
                try
                {
                    var bounds=new Bounds(foot+Vector3.up*(height*.5f),new Vector3(radius*2,height,radius*2));
                    var plan=ExistingFixtureRefinement.Locate(scene,label,Materials[kind],bounds,replacement,cache,false);
                    if(plan.filter.name!="Lodge - "+Materials[kind].Substring(3))throw new InvalidOperationException("Unexpected bottle batch: "+plan.filter.name);
                    plans.Add(plan);
                }
                catch{Object.DestroyImmediate(replacement);throw;}
            }
            try
            {
                float wallZ=CristalLakeLayout.LodgeHallZ-.075f;
                for(int shelf=0;shelf<3;shelf++)for(int k=0;k<13;k++)
                {
                    float y=CristalLakeLayout.LodgeFloor+1.3f+shelf*.45f,x=-6.5f+k*.33f+((k*7+shelf*3)%5)*.02f;
                    float h=.24f+((k+shelf)%3)*.05f;int kind=(k*3+shelf)%4;
                    Add(new Vector3(x,y+.02f,wallZ-.12f),.038f,h+.08f,kind,"Shelf bottle "+shelf+"/"+k);
                }
                for(int i=0;i<9;i++)Add(new Vector3(-6.3f+i*.45f,CristalLakeLayout.LodgeFloor+1.05f,77.45f),.04f,.3f,0,"Counter bottle "+i);
                for(int i=0;i<4;i++)Add(new Vector3(-5.8f+i*.9f,CristalLakeLayout.LodgeFloor+1.05f,77.2f),.045f,.34f,3,"Champagne bottle "+i);
                if(plans.Count!=52)throw new InvalidOperationException("Unexpected lodge bottle count");
                foreach(var group in plans.GroupBy(p=>p.filter))
                {
                    var source=group.Key.sharedMesh;
                    if(ExistingFixtureRefinement.All<MeshFilter>(scene).Count(f=>f.sharedMesh==source)!=1 || ExistingFixtureRefinement.All<MeshCollider>(scene).Any(c=>c.sharedMesh==source))
                        throw new InvalidOperationException("Bottle mesh is shared with other scene or physics geometry");
                    var starts=group.SelectMany(p=>p.removed).ToArray();
                    if(starts.Length!=starts.Distinct().Count())throw new InvalidOperationException("Bottle selections overlap");
                    var result=ExistingFixtureRefinement.Rebuild(group.Key,group.ToArray(),log);
                    if(result.vertexCount>=65535)throw new InvalidOperationException("Bottle batch exceeds the static-batching vertex limit");
                    results.Add(group.Key,result);
                }
                if(results.Count!=4)throw new InvalidOperationException("Unexpected lodge bottle batches");
                return(plans,results,log.ToString());
            }
            catch
            {
                foreach(var plan in plans)if(plan.replacement)Object.DestroyImmediate(plan.replacement);
                foreach(var mesh in results.Values)if(mesh)Object.DestroyImmediate(mesh);throw;
            }
        }

        public static void Preview()
        {
            Directory.CreateDirectory(Output);ShaderUtil.allowAsyncCompilation=false;
            var scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            string structure=ExistingArtRefinement.Structure(scene),gameplay=ExistingArtRefinement.Gameplay(scene);
            var prepared=Prepare(scene);var originals=prepared.results.Keys.ToDictionary(f=>f,f=>f.sharedMesh);
            try
            {
                Capture("before");foreach(var pair in prepared.results)pair.Key.sharedMesh=pair.Value;Capture("preview");
            }
            finally
            {
                foreach(var pair in originals)pair.Key.sharedMesh=pair.Value;
                foreach(var plan in prepared.plans)Object.DestroyImmediate(plan.replacement);
                foreach(var mesh in prepared.results.Values)Object.DestroyImmediate(mesh);
                if(ExistingArtRefinement.Structure(scene)!=structure || ExistingArtRefinement.Gameplay(scene)!=gameplay)throw new InvalidOperationException("Bottle preview changed scene/gameplay components");
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            }
        }

        public static void ApplyAndVerify()
        {
            Directory.CreateDirectory(Output+"/Backups");ShaderUtil.allowAsyncCompilation=false;
            byte[] sceneBytes=File.ReadAllBytes(ScenePath);var scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            string structure=ExistingArtRefinement.Structure(scene),gameplay=ExistingArtRefinement.Gameplay(scene);
            var prepared=Prepare(scene);var originals=new Dictionary<Mesh,Mesh>();
            var checks=new List<(string name,string path,string guid,int vertices)>();
            try
            {
                foreach(var pair in prepared.results)
                {
                    var source=pair.Key.sharedMesh;string path=AssetDatabase.GetAssetPath(source),guid=AssetDatabase.AssetPathToGUID(path);
                    if(string.IsNullOrEmpty(path) || string.IsNullOrEmpty(guid))throw new InvalidOperationException("Bottle mesh is not persisted");
                    string backup=Output+"/Backups/"+guid+"_"+Path.GetFileName(path);if(!File.Exists(backup))File.Copy(path,backup);
                    var original=Object.Instantiate(source);original.name=source.name;originals.Add(source,original);
                    checks.Add((pair.Key.name,path,guid,pair.Value.vertexCount));
                }
                foreach(var pair in prepared.results){var source=pair.Key.sharedMesh;EditorUtility.CopySerialized(pair.Value,source);EditorUtility.SetDirty(source);}
                if(ExistingArtRefinement.Structure(scene)!=structure || ExistingArtRefinement.Gameplay(scene)!=gameplay)
                    throw new InvalidOperationException("Bottle refinement changed scene/gameplay components");
                AssetDatabase.SaveAssets();EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
                if(!File.ReadAllBytes(ScenePath).SequenceEqual(sceneBytes))throw new InvalidOperationException("Bottle refinement changed the scene file");
                var saved=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
                foreach(var item in checks)
                {
                    var filter=ExistingFixtureRefinement.All<MeshFilter>(saved).Single(f=>f.name==item.name && f.gameObject.activeInHierarchy);
                    if(!filter.sharedMesh || AssetDatabase.GetAssetPath(filter.sharedMesh)!=item.path || AssetDatabase.AssetPathToGUID(item.path)!=item.guid || filter.sharedMesh.vertexCount!=item.vertices)
                        throw new InvalidOperationException("Saved bottle batch is incorrect: "+item.name);
                }
                if(ExistingArtRefinement.Structure(saved)!=structure || ExistingArtRefinement.Gameplay(saved)!=gameplay)
                    throw new InvalidOperationException("Saved bottle refinement changed scene/gameplay components");
                Capture("saved");ReviewSign(saved);
                if(ExistingArtRefinement.Structure(saved)!=structure || ExistingArtRefinement.Gameplay(saved)!=gameplay || !File.ReadAllBytes(ScenePath).SequenceEqual(sceneBytes))
                    throw new InvalidOperationException("Bottle review changed scene/gameplay components");
                File.WriteAllLines(Output+"/mesh-references.txt",checks.Select(c=>c.guid+" "+c.path+" "+c.vertices));
                File.WriteAllText(Output+"/verification.txt",prepared.log+"PASS: 52 existing bottles refined in four original mesh assets. Unrelated geometry, scene file, objects, materials, lights, colliders and network components are unchanged. Saved scene reload and visual capture passed.\n");
            }
            catch
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
                foreach(var pair in originals){EditorUtility.CopySerialized(pair.Value,pair.Key);EditorUtility.SetDirty(pair.Key);}AssetDatabase.SaveAssets();throw;
            }
            finally
            {
                foreach(var plan in prepared.plans)Object.DestroyImmediate(plan.replacement);
                foreach(var mesh in prepared.results.Values.Concat(originals.Values))Object.DestroyImmediate(mesh);
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            }
        }

        static void ReviewSign(Scene scene)
        {
            var text=ExistingFixtureRefinement.All<TextMesh>(scene).Single(t=>t.text=="OPEN BAR" && Vector3.Distance(t.transform.position,new Vector3(-4.5f,3.4f,77.895f))<.1f);
            var backing=ExistingFixtureRefinement.All<MeshRenderer>(scene).Single(r=>r.name=="Lodge - BlackEnamel" && r.gameObject.activeInHierarchy);
            var rotation=text.transform.localRotation;bool backingEnabled=backing.enabled;
            void Shot(string suffix)=>ExistingArtRefinement.CaptureTo(new Vector3(-4.5f,3.4f,75.9f),new Vector3(-4.5f,3.4f,77.895f),Output+"/sign_"+suffix+".png",40);
            try
            {
                Shot("original");text.transform.localRotation=rotation*Quaternion.Euler(0,180,0);Shot("flipped");backing.enabled=false;Shot("flipped_no_backing");
            }
            finally{text.transform.localRotation=rotation;backing.enabled=backingEnabled;}
        }

        public static void PreviewSignFits()
        {
            ShaderUtil.allowAsyncCompilation=false;var scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            string structure=ExistingArtRefinement.Structure(scene),gameplay=ExistingArtRefinement.Gameplay(scene);
            var text=ExistingFixtureRefinement.All<TextMesh>(scene).Single(t=>t.text=="OPEN BAR" && Vector3.Distance(t.transform.position,new Vector3(-4.5f,3.4f,77.895f))<.1f);
            var renderer=text.GetComponent<MeshRenderer>();var rotation=text.transform.localRotation;var font=text.font;var material=renderer.sharedMaterial;float characterSize=text.characterSize;
            var log=new StringBuilder();
            void Shot(string suffix)=>ExistingArtRefinement.CaptureTo(new Vector3(-4.5f,3.4f,75.9f),new Vector3(-4.5f,3.4f,77.895f),Output+"/sign_"+suffix+".png",40);
            void Candidate(string name,Font face)
            {
                if(!face)throw new InvalidOperationException("Missing sign font: "+name);
                text.font=face;text.characterSize=characterSize;face.RequestCharactersInTexture(text.text,text.fontSize,text.fontStyle);
                renderer.sharedMaterial=WorldTypography.MaterialFor(face);Shot(name+"_unfitted");
                var size=renderer.bounds.size;if(size.x<.001f || size.y<.001f)throw new InvalidOperationException("Sign bounds are unavailable");
                text.characterSize=characterSize*Mathf.Min(1.62f/size.x,.28f/size.y);Shot(name+"_fitted");
                log.AppendLine(name+"|"+face.name+"|"+text.characterSize.ToString("R",System.Globalization.CultureInfo.InvariantCulture)+"|"+renderer.bounds.size);
            }
            try
            {
                text.transform.localRotation=rotation*Quaternion.Euler(0,180,0);
                Candidate("estate",font);Candidate("condensed",Resources.Load<Font>("WorldTypography/BarlowCondensed-SemiBold"));
                File.WriteAllText(Output+"/sign-fit-preview.txt",log.ToString());
            }
            finally
            {
                text.transform.localRotation=rotation;text.font=font;text.characterSize=characterSize;renderer.sharedMaterial=material;
                if(ExistingArtRefinement.Structure(scene)!=structure || ExistingArtRefinement.Gameplay(scene)!=gameplay)throw new InvalidOperationException("Sign preview changed scene/gameplay components");
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            }
        }

        public static void VerifySignSaved()
        {
            ShaderUtil.allowAsyncCompilation=false;var scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            string structure=ExistingArtRefinement.Structure(scene),gameplay=ExistingArtRefinement.Gameplay(scene);
            var text=ExistingFixtureRefinement.All<TextMesh>(scene).Single(t=>t.text=="OPEN BAR" && Vector3.Distance(t.transform.position,new Vector3(-4.5f,3.4f,77.895f))<.1f);
            if(Quaternion.Angle(text.transform.rotation,Quaternion.identity)>.01f || Mathf.Abs(text.characterSize-.0235215034f)>.00001f || !text.font || text.font.name!="HollywoodEstate-Bold")
                throw new InvalidOperationException("Saved bar sign is incorrect");
            try
            {
                CaptureSignLowMemory();
                var bounds=text.GetComponent<MeshRenderer>().bounds;
                if(bounds.min.x< -5.45f || bounds.max.x> -3.55f || bounds.min.y<3.19f || bounds.max.y>3.61f)
                    throw new InvalidOperationException("Saved bar lettering exceeds its existing backing");
                if(ExistingArtRefinement.Structure(scene)!=structure || ExistingArtRefinement.Gameplay(scene)!=gameplay)
                    throw new InvalidOperationException("Sign review changed scene/gameplay components");
                File.WriteAllText(Output+"/sign-verification.txt","PASS: The existing OPEN BAR lettering faces the room and fits within its original backing. Scene/gameplay components and surrounding fixtures remain unchanged; the saved scene rendered successfully at reduced resolution.\n");
            }
            finally{EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);}
        }

        static void CaptureSignLowMemory()
        {
            const int width=720,height=450;var go=new GameObject("Temporary sign review camera");var camera=go.AddComponent<Camera>();
            camera.enabled=false;camera.allowHDR=false;camera.allowMSAA=false;camera.fieldOfView=40;camera.nearClipPlane=.03f;camera.farClipPlane=250;
            camera.clearFlags=CameraClearFlags.Skybox;camera.transform.position=new Vector3(-4.5f,3.4f,75.9f);camera.transform.LookAt(new Vector3(-4.5f,3.4f,77.895f));
            go.AddComponent<UniversalAdditionalCameraData>().renderPostProcessing=false;
            var target=RenderTexture.GetTemporary(width,height,16,RenderTextureFormat.ARGB32);var previous=RenderTexture.active;Texture2D image=null;
            try
            {
                camera.targetTexture=target;var request=new RenderPipeline.StandardRequest{destination=target};
                if(RenderPipeline.SupportsRenderRequest(camera,request))RenderPipeline.SubmitRenderRequest(camera,request);else camera.Render();
                RenderTexture.active=target;image=new Texture2D(width,height,TextureFormat.RGB24,false);image.ReadPixels(new Rect(0,0,width,height),0,0);image.Apply();
                int pink=image.GetPixels32().Count(c=>c.r>90 && c.b>40 && c.r>c.g*1.2f && c.b>c.g*1.1f);
                if(pink<100)throw new InvalidOperationException("Saved sign render did not contain visible lettering");
                File.WriteAllBytes(Output+"/sign_saved_light.png",image.EncodeToPNG());
            }
            finally
            {
                if(image)Object.DestroyImmediate(image);RenderTexture.active=previous;camera.targetTexture=null;RenderTexture.ReleaseTemporary(target);Object.DestroyImmediate(go);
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
                ExistingArtRefinement.CaptureTo(new Vector3(-4.4f,2.65f,76.15f),new Vector3(-4.4f,2.68f,77.8f),Output+"/bottles_"+phase+".png",42);
                ExistingArtRefinement.CaptureTo(new Vector3(-4.5f,2f,73.7f),new Vector3(-4.5f,2.25f,77.8f),Output+"/bar_"+phase+".png",52);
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
