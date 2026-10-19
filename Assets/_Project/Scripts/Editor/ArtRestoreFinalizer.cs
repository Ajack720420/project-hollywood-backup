#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Unity.Netcode;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;

namespace ProjectHollywood.Editor
{
    public static class ArtRestoreFinalizer
    {
        public static void ApplyAndBuild() { Apply(); ProjectSetup.BuildWindowsStandalone(); }

        public static void UseConservativeRecoveredMaterials()
        {
            var pipeline=AssetDatabase.LoadAssetAtPath<UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset>("Assets/_Project/Config/ProjectHollywoodURP_Pipeline.asset");
            pipeline.useSRPBatcher=false;EditorUtility.SetDirty(pipeline);
            UnityEngine.Rendering.GraphicsSettings.useScriptableRenderPipelineBatching=false;
            foreach(var guid in AssetDatabase.FindAssets("t:Material",new[]{"Assets/_Project/Recovered/Materials"}))
            {
                var material=AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
                if(material.shader.name!="Universal Render Pipeline/Lit")continue;
                material.SetTexture("_BumpMap",null);material.DisableKeyword("_NORMALMAP");
                material.SetFloat("_Metallic",0);material.SetFloat("_Smoothness",.25f);
                material.SetFloat("_EnvironmentReflections",0);material.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
                EditorUtility.SetDirty(material);
            }
            AssetDatabase.SaveAssets();
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/MainMenu.unity",OpenSceneMode.Single);
            var actor=UnityEngine.Object.FindFirstObjectByType<RecoveredCharacterAnimation>();actor.idle.SampleAnimation(actor.gameObject,0f);
            for(int frame=0;frame<3;frame++)Preview(Camera.main,"Menu_environment_preview");
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/Mansion.unity",OpenSceneMode.Single);
            for(int frame=0;frame<3;frame++)Preview(Camera.main,"Mansion_environment_preview");
            Debug.Log("[ArtRepair] Conservative source diffuse URP Lit; normal maps and SRP batcher disabled pending shader/render-state parity.");
        }

        public static void RepairSavedPresentation()
        {
            ArtRestore.CreateMaterials();AssetDatabase.SaveAssets();
            var mansion=EditorSceneManager.OpenScene("Assets/_Project/Scenes/Mansion.unity",OpenSceneMode.Single);Physics.SyncTransforms();
            ArtRestore.UpdateSavedMaterialBindings("Mansion");
            var match=UnityEngine.Object.FindFirstObjectByType<MatchStateNetwork>();
            var fallback=match.hunterSpawnPoints[2].position;
            for(int i=0;i<2;i++)match.hunterSpawnPoints[i].position=fallback+Vector3.forward*(i+1);
            foreach(var spawn in match.hunterSpawnPoints.Concat(match.survivorSpawnPoints))
            {
                var before=spawn.position;spawn.position=ArtRestore.SafeFloor(before);
                if(!Physics.Raycast(spawn.position+Vector3.up*.05f,Vector3.down,.3f,~0,QueryTriggerInteraction.Ignore))throw new InvalidOperationException("Unsupported repaired spawn "+spawn.name);
                Debug.Log("[ArtRepair] "+spawn.name+" "+before.ToString("F4")+" -> "+spawn.position.ToString("F4"));
            }
            foreach(var spot in UnityEngine.Object.FindObjectsByType<HidingSpotInteractable>())
            {
                var before=spot.entryPoint.position;spot.entryPoint.position=ArtRestore.SafeFloor(before);
                Debug.Log("[ArtRepair] Hiding exit "+before.ToString("F4")+" -> "+spot.entryPoint.position.ToString("F4"));
            }
            EditorSceneManager.SaveScene(mansion);
            var menu=EditorSceneManager.OpenScene("Assets/_Project/Scenes/MainMenu.unity",OpenSceneMode.Single);
            ArtRestore.UpdateSavedMaterialBindings("MainMenu");
            var actor=UnityEngine.Object.FindFirstObjectByType<RecoveredCharacterAnimation>();
            foreach(var material in actor.GetComponent<SkinnedMeshRenderer>().sharedMaterials)
            {
                if(material.GetFloat("_Surface")>0)continue;
                material.SetFloat("_BumpScale",1f);material.SetFloat("_Smoothness",.35f);
                material.SetFloat("_EnvironmentReflections",1);material.DisableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
                EditorUtility.SetDirty(material);
            }
            actor.idle.SampleAnimation(actor.gameObject,0f);
            var key=GameObject.Find("MenuKey").GetComponent<Light>();key.intensity=3.25f;key.range=7f;
            var fill=GameObject.Find("MenuCharacterFill");if(fill!=null)UnityEngine.Object.DestroyImmediate(fill);
            EditorSceneManager.SaveScene(menu);AssetDatabase.SaveAssets();Preview(Camera.main,"Menu_environment_preview");
            Debug.Log("[ArtRepair] Source material bindings applied; unsafe hunter starts use interior fallback; supported hiding exits retained.");
        }

        public static void InspectSavedArt()
        {
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/MainMenu.unity", OpenSceneMode.Single);
            var actor = UnityEngine.Object.FindFirstObjectByType<RecoveredCharacterAnimation>();
            foreach (var mat in actor.GetComponent<SkinnedMeshRenderer>().sharedMaterials)
                Debug.Log("[ArtDiagnostic] " + mat.name + " base=" + AssetDatabase.GetAssetPath(mat.GetTexture("_BaseMap")) + " metallic=" + mat.GetFloat("_Metallic"));
            var source = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/_Project/Recovered/Textures/BasicAsymmetricalMultiplayer/Model/Std_Skin_Head_Diffuse.png");
            var rt = RenderTexture.GetTemporary(512,512,0,RenderTextureFormat.ARGB32);
            var previous = RenderTexture.active; Graphics.Blit(source,rt); RenderTexture.active=rt;
            var image = new Texture2D(512,512,TextureFormat.RGB24,false);image.ReadPixels(new Rect(0,0,512,512),0,0);image.Apply();
            File.WriteAllBytes(Path.GetFullPath("../Porting/ArtRecovery/ImportedHeadDiffuse.png"),image.EncodeToPNG());
            RenderTexture.active=previous;RenderTexture.ReleaseTemporary(rt);UnityEngine.Object.DestroyImmediate(image);
            foreach(var renderer in UnityEngine.Object.FindObjectsByType<Renderer>().Where(r=>r.gameObject.scene==menuScene()&&r.name.Contains("LargeWall")).Take(3))
                Debug.Log("[MaterialBinding] "+renderer.name+" "+string.Join(";",renderer.sharedMaterials.Select(m=>m.name+"="+AssetDatabase.GetAssetPath(m.GetTexture("_BaseMap")))));
            foreach(var path in new[]{"BasicAsymmetricalMultiplayer/Model/Fit_shirts_Diffuse","DekogonGym/Textures/TX_Painted_Cinderblock_01a_ALB"})
                DumpTexture(AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/_Project/Recovered/Textures/"+path+".png"),Path.GetFileName(path));
            bool batching=UnityEngine.Rendering.GraphicsSettings.useScriptableRenderPipelineBatching;
            UnityEngine.Rendering.GraphicsSettings.useScriptableRenderPipelineBatching=false;
            Preview(Camera.main,"Menu_no_batching_diagnostic");
            var clones=new System.Collections.Generic.List<Material>();
            foreach(var renderer in UnityEngine.Object.FindObjectsByType<Renderer>().Where(r=>r.gameObject.scene==menuScene()))
            {
                renderer.sharedMaterials=renderer.sharedMaterials.Select(original=>
                {
                    var clone=new Material(Shader.Find("Universal Render Pipeline/Unlit"));
                    clone.SetTexture("_BaseMap",original.GetTexture("_BaseMap"));clone.SetColor("_BaseColor",Color.white);clones.Add(clone);return clone;
                }).ToArray();
            }
            Preview(Camera.main,"Menu_unlit_diagnostic");
            UnityEngine.Rendering.GraphicsSettings.useScriptableRenderPipelineBatching=batching;
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/Mansion.unity", OpenSceneMode.Single); Physics.SyncTransforms();
            var match=UnityEngine.Object.FindFirstObjectByType<MatchStateNetwork>();
            foreach(var spawn in match.hunterSpawnPoints.Concat(match.survivorSpawnPoints))
            {
                bool supported=Physics.Raycast(spawn.position+Vector3.up*.05f,Vector3.down,out var support,.3f,~0,QueryTriggerInteraction.Ignore);
                var hits=Physics.RaycastAll(spawn.position+Vector3.up*3,Vector3.down,15,~0,QueryTriggerInteraction.Ignore).OrderBy(h=>h.distance);
                Debug.Log("[ArtDiagnostic] " + spawn.name + " world="+spawn.position.ToString("F4")+" supported="+supported+" hits="+string.Join("; ",hits.Select(h=>h.collider.name+" y="+h.point.y.ToString("F4")+" normal="+h.normal.y.ToString("F3"))));
            }
        }

        private static UnityEngine.SceneManagement.Scene menuScene()=>UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        private static void DumpTexture(Texture2D source,string name)
        {
            var rt=RenderTexture.GetTemporary(512,512,0);var previous=RenderTexture.active;Graphics.Blit(source,rt);RenderTexture.active=rt;
            var image=new Texture2D(512,512,TextureFormat.RGB24,false);image.ReadPixels(new Rect(0,0,512,512),0,0);image.Apply();
            File.WriteAllBytes(Path.GetFullPath("../Porting/ArtRecovery/Imported_"+name+".png"),image.EncodeToPNG());
            RenderTexture.active=previous;RenderTexture.ReleaseTemporary(rt);UnityEngine.Object.DestroyImmediate(image);
        }

        // Final presentation adjustments operate on the saved scene. Avoid a
        // costly full reimport of recovered meshes for a pose/light edit.
        public static void UpdateMenuAndBuild()
        {
            var menu = EditorSceneManager.OpenScene("Assets/_Project/Scenes/MainMenu.unity", OpenSceneMode.Single);
            var actor = UnityEngine.Object.FindFirstObjectByType<RecoveredCharacterAnimation>();
            if (actor == null || actor.idle == null) throw new InvalidOperationException("Recovered menu hunter/idle is missing");
            actor.idle.SampleAnimation(actor.gameObject, 0f);
            var key = GameObject.Find("MenuKey").GetComponent<Light>();
            key.intensity = 3.25f; key.range = 7f;
            EditorSceneManager.SaveScene(menu);
            Preview(Camera.main, "Menu_environment_preview");
            AssetDatabase.SaveAssets();
            Debug.Log("[ArtRestoreFinalizer] Saved source idle menu pose and adjusted menu light; no mesh reimport requested.");
            ProjectSetup.BuildWindowsStandalone();
        }

        public static void Apply()
        {
            const string path="Assets/_Project/Prefabs/NetworkPlayer.prefab";
            var prefab=PrefabUtility.LoadPrefabContents(path);
            try
            {
                var player=prefab.GetComponent<NetworkPlayerCharacter>();
                player.hunterVisualRoot.transform.localRotation=Quaternion.Euler(0,-90,0);
                player.survivorVisualRoot.transform.localRotation=Quaternion.Euler(0,-90,0);
                PrefabUtility.SaveAsPrefabAsset(prefab,path);
            }
            finally { PrefabUtility.UnloadPrefabContents(prefab); }
            foreach(string visual in new[]{"HunterVisual","SurvivorVisual"})
            {
                string vp="Assets/_Project/Prefabs/"+visual+".prefab";var go=PrefabUtility.LoadPrefabContents(vp);
                go.transform.localRotation=Quaternion.Euler(0,-90,0);PrefabUtility.SaveAsPrefabAsset(go,vp);PrefabUtility.UnloadPrefabContents(go);
            }
            var menu=EditorSceneManager.OpenScene("Assets/_Project/Scenes/MainMenu.unity",OpenSceneMode.Single);
            ApplySky();
            var actor=UnityEngine.Object.FindFirstObjectByType<RecoveredCharacterAnimation>();
            Vector3 aim=actor.transform.position+Vector3.up*.95f;var camera=Camera.main;
            camera.transform.position=aim+actor.transform.right*4.4f+Vector3.up*.15f;camera.transform.LookAt(aim);camera.transform.Translate(Vector3.left*.9f,Space.Self);
            var light=GameObject.Find("MenuKey");if(light!=null)light.transform.position=aim+actor.transform.right*2+Vector3.up;
            EditorSceneManager.SaveScene(menu);Preview(camera,"Menu_environment_preview");

            var mansion=EditorSceneManager.OpenScene("Assets/_Project/Scenes/Mansion.unity",OpenSceneMode.Single);
            ApplySky();
            int doors=0;
            foreach(var model in UnityEngine.Object.FindObjectsByType<RecoveredModelInfo>())
            {
                if(model.GetComponentInParent<DoorInteractable>()!=null)continue;
                string name=model.name.ToLowerInvariant();var mf=model.GetComponent<MeshFilter>();
                if(!name.Contains("door")||name.Contains("frame")||mf==null)continue;
                Bounds b=mf.sharedMesh.bounds;
                if(b.size.y<1.4f||b.size.y>4f||Mathf.Min(b.size.x,b.size.z)>.65f||Mathf.Max(b.size.x,b.size.z)>3.5f)continue;
                var root=new GameObject("RecoveredDoor_"+model.name);root.transform.SetParent(model.transform.parent,false);
                root.transform.SetPositionAndRotation(model.transform.position,model.transform.rotation);root.transform.localScale=model.transform.localScale;
                root.AddComponent<NetworkObject>();var pivot=new GameObject("HingePivot").transform;pivot.SetParent(root.transform,false);
                Vector3 hinge=b.size.x>b.size.z?new Vector3(b.min.x,0,b.center.z):new Vector3(b.center.x,0,b.min.z);
                pivot.localPosition=hinge;model.transform.SetParent(pivot,false);model.transform.localPosition=-hinge;model.transform.localRotation=Quaternion.identity;model.transform.localScale=Vector3.one;
                model.gameObject.isStatic=false;root.isStatic=false;
                var door=root.AddComponent<DoorInteractable>();door.hingePivot=pivot;door.blockingCollider=model.GetComponent<Collider>();door.openAngleYaw=-90;doors++;
            }
            Physics.SyncTransforms();var match=UnityEngine.Object.FindFirstObjectByType<MatchStateNetwork>();
            foreach(var spawn in match.hunterSpawnPoints.Concat(match.survivorSpawnPoints))
                if(!GameplayPhysics.CanOccupy(spawn.position,1.8f,.38f,null))throw new InvalidOperationException("Door conversion obstructed "+spawn.name);
            EditorSceneManager.SaveScene(mansion);Preview(Camera.main,"Mansion_environment_preview");AssetDatabase.SaveAssets();
            File.WriteAllText(Path.GetFullPath("../Porting/ArtRecovery/presentation_fixes.txt"),"Corrected native character facing; front-facing menu camera; source PNG BGRA channel conversion; converted "+doors+" source door leaves to host-authoritative interactions.\n");
            Debug.Log("[ArtRestoreFinalizer] Presentation corrected; source doors converted: "+doors);
        }

        private static void ApplySky()
        {
            const string path="Assets/_Project/Recovered/Materials/Unity_ReconstructedSky.mat";
            var sky=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(sky==null)
            {
                sky=new Material(Shader.Find("Skybox/Procedural"));sky.SetColor("_SkyTint",new Color(.36f,.43f,.55f));sky.SetColor("_GroundColor",new Color(.23f,.24f,.25f));
                sky.SetFloat("_AtmosphereThickness",1.1f);sky.SetFloat("_Exposure",1f);AssetDatabase.CreateAsset(sky,path);
            }
            RenderSettings.skybox=sky;RenderSettings.sun=UnityEngine.Object.FindObjectsByType<Light>().FirstOrDefault(l=>l.type==LightType.Directional);
            foreach(var camera in UnityEngine.Object.FindObjectsByType<Camera>())camera.clearFlags=CameraClearFlags.Skybox;
        }

        private static void Preview(Camera camera,string filename)
        {
            var rt=new RenderTexture(1280,720,24);var old=RenderTexture.active;UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(camera,new UnityEngine.Rendering.RenderPipeline.StandardRequest{destination=rt});RenderTexture.active=rt;
            var tex=new Texture2D(1280,720,TextureFormat.RGB24,false);tex.ReadPixels(new Rect(0,0,1280,720),0,0);tex.Apply();
            File.WriteAllBytes(Path.GetFullPath("../Porting/ArtRecovery/"+filename+".png"),tex.EncodeToPNG());camera.targetTexture=null;RenderTexture.active=old;
            UnityEngine.Object.DestroyImmediate(tex);rt.Release();UnityEngine.Object.DestroyImmediate(rt);
        }
    }
}
#endif
