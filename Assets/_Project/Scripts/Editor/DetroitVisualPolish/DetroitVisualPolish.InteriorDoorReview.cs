#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ProjectHollywood.Interaction;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object=UnityEngine.Object;

namespace ProjectHollywood.Editor.NeighborhoodArt
{
    public static partial class DetroitVisualPolish
    {
        public const string InteriorDoorOutput="Recordings/Detroit_InteriorDoors_2026-10-29";
        [Serializable] sealed class InteriorDoorShot {public string name,door;public Vector3 eye,focus;public float fov;public bool open;}
        [Serializable] sealed class InteriorDoorShots {public List<InteriorDoorShot> shots=new List<InteriorDoorShot>();}

        // Rebuild the two shared meshes after adjusting panel clearance around the handle roses.
        // These moving renderers are excluded from baked occlusion, and no scene records change.
        public static void RefineInteriorDoorPanelFit()
        {
            EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            string signature=GameplaySignature(),signs=SignContent();int lights=Object.FindObjectsByType<Light>().Length;
            materials.Clear();models.Clear();
            GetModel("Profiled bathroom door furniture",m=>InteriorDoorFurniture(m,true));
            GetModel("Profiled bedroom door furniture",m=>InteriorDoorFurniture(m,false));
            report.Clear();AuditInteriorDoorDetails(true);AssetDatabase.SaveAssets();
            Inventory("after",InteriorDoorOutput);CaptureInteriorDoors("after",true);CaptureInteriorDoors("after",false);
            if(signature!=GameplaySignature()||signs!=SignContent()||lights!=Object.FindObjectsByType<Light>().Length)
                throw new InvalidOperationException("Door panel fit review changed protected source state.");
            report.Add("PASS shared panel meshes narrowed to leave twelve millimetres clear of both handle roses; scene records unchanged.");
            File.AppendAllLines(InteriorDoorOutput+"/report.txt",report);
            Debug.Log("[DetroitInteriorDoors] "+string.Join(" | ",report));
        }

        [MenuItem("ProjectHollywood/Detroit/Improve moving bedroom and bathroom doors")]
        public static void ImproveInteriorDoors()
        {
            Directory.CreateDirectory(InteriorDoorOutput);
            if(!File.Exists(InteriorDoorOutput+"/DetroitNeighborhood.before.unity"))File.Copy(ScenePath,InteriorDoorOutput+"/DetroitNeighborhood.before.unity");
            Expansion.ExpansionValidation.Run();string validation=Expansion.ExpansionBuilder.Report+"/validation.txt";
            File.Copy(validation,InteriorDoorOutput+"/validation-before.txt",true);var baseline=Failures(validation);
            if(!File.Exists(InteriorDoorOutput+"/before-renderers.tsv"))Inventory("before",InteriorDoorOutput);
            if(!File.Exists(InteriorDoorOutput+"/shots.json"))PrepareInteriorDoorShots();
            if(!Directory.Exists(InteriorDoorOutput+"/inspection-before"))CaptureInteriorDoors("before",true);
            string signature=GameplaySignature(),signs=SignContent();int lights=Object.FindObjectsByType<Light>().Length;
            report.Clear();ApplyInteriorDoorDetails();AuditInteriorDoorDetails(true);
            long first=VisibleTriangles();int nodes=Object.FindObjectsByType<MeshRenderer>().Length;
            CheckProtected();ApplyInteriorDoorDetails();AuditInteriorDoorDetails(true);
            if(first!=VisibleTriangles()||nodes!=Object.FindObjectsByType<MeshRenderer>().Length)throw new InvalidOperationException("Interior door repeat accumulates or loses geometry.");
            CheckProtected();report.Add("PASS stable repeat: sixteen moving door detail groups, original cores and distant decoration retained.");
            report.Add("PASS collision, interaction/network components, authored signs and lights unchanged before save.");
            File.WriteAllLines(InteriorDoorOutput+"/generation-checkpoint.txt",report);
            AssetDatabase.SaveAssets();var scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene();EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
            Expansion.ExpansionValidation.Run();File.Copy(validation,InteriorDoorOutput+"/validation-after.txt",true);
            if(!baseline.SequenceEqual(Failures(validation)))throw new InvalidOperationException("Interior door pass changed traversal findings.");
            OcclusionCullingBake.BakeDetroit();EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            CheckProtected();AuditInteriorDoorDetails(true);CheckProtected();
            Inventory("after",InteriorDoorOutput);CaptureInteriorDoors("after",true);CaptureInteriorDoors("after",false);CheckProtected();
            report.Add($"PASS saved/baked gameplay signature {signature}; all original interaction components and {lights} lights unchanged.");
            report.Add($"PASS completed occlusion bake; traversal findings unchanged ({baseline.Length} existing).");
            File.WriteAllLines(InteriorDoorOutput+"/report.txt",report);Debug.Log("[DetroitInteriorDoors] "+string.Join(" | ",report));
            void CheckProtected()
            {
                if(signature!=GameplaySignature()||signs!=SignContent()||lights!=Object.FindObjectsByType<Light>().Length)
                    throw new InvalidOperationException("Interior door pass changed gameplay, source poses, signs or lights.");
            }
        }

        static void PrepareInteriorDoorShots()
        {
            Physics.SyncTransforms();var shots=new InteriorDoorShots();int index=0;bool bedroom=false,bathroom=false;
            foreach(var door in InteriorDoors())
            {
                var leaf=door.hingePivot.Find("DoorLeaf");bool bath=door.name.Contains("Bathroom door");string kind=bath?"bathroom":"bedroom";
                string label=(++index).ToString("00")+"_"+kind,id=GlobalObjectId.GetGlobalObjectIdSlow(door).ToString();var focus=leaf.position+Vector3.up*.03f;
                foreach(int side in new[]{-1,1})
                {
                    var normal=leaf.forward*side;var ray=focus+Vector3.up*.50f+normal*.15f;
                    float distance=2.15f;
                    foreach(var hit in Physics.RaycastAll(ray,normal,2.1f,~0,QueryTriggerInteraction.Ignore))
                        if(!hit.collider.transform.IsChildOf(door.transform))distance=Mathf.Min(distance,Mathf.Max(.75f,hit.distance));
                    shots.shots.Add(new InteriorDoorShot{name=label+(side>0?"_face_A":"_face_B"),door=id,eye=focus+Vector3.up*.50f+normal*distance,focus=focus,
                        fov=Mathf.Clamp(2*Mathf.Atan(1.28f/distance)*Mathf.Rad2Deg,58,105)});
                }
                if(bath?!bathroom:!bedroom)
                {
                    float width=bath?1.05f:1.17f;var handle=leaf.position+leaf.rotation*V(width*.5f-.115f,-.055f,.045f);
                    shots.shots.Add(new InteriorDoorShot{name=label+"_lever_close",door=id,eye=handle+leaf.rotation*V(-.12f,.08f,.65f),focus=handle,fov=52});
                    shots.shots.Add(new InteriorDoorShot{name=label+"_open",door=id,eye=door.hingePivot.position+door.transform.rotation*V(.55f,1.65f,1.8f),
                        focus=door.hingePivot.position+Vector3.up*1.05f,fov=75,open=true});
                    if(bath)bathroom=true;else bedroom=true;
                }
            }
            if(index!=16)throw new InvalidOperationException("Interior door camera source count changed.");
            File.WriteAllText(InteriorDoorOutput+"/shots.json",JsonUtility.ToJson(shots,true));
        }

        static void CaptureInteriorDoors(string phase,bool inspection)
        {
            string dir=InteriorDoorOutput+"/"+(inspection?"inspection-":"night-")+phase;Directory.CreateDirectory(dir);
            var go=new GameObject("Temporary interior door review camera");var cam=go.AddComponent<Camera>();
            cam.nearClipPlane=.035f;cam.farClipPlane=100;cam.allowHDR=true;cam.useOcclusionCulling=false;cam.clearFlags=CameraClearFlags.Skybox;
            var data=go.AddComponent<UniversalAdditionalCameraData>();data.renderPostProcessing=true;data.antialiasing=AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            var mode=RenderSettings.ambientMode;var ambient=RenderSettings.ambientLight;var probe=RenderSettings.ambientProbe;var sun=RenderSettings.sun;bool fog=RenderSettings.fog;GameObject key=null;
            if(inspection)
            {
                RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=new Color(.30f,.32f,.34f);RenderSettings.fog=false;
                var sh=new SphericalHarmonicsL2();sh.AddAmbientLight(new Color(.20f,.22f,.24f));RenderSettings.ambientProbe=sh;
                key=new GameObject("Temporary interior door key");var light=key.AddComponent<Light>();light.type=LightType.Directional;light.intensity=.85f;light.shadows=LightShadows.Soft;light.shadowBias=.02f;light.shadowNormalBias=.015f;RenderSettings.sun=light;
            }
            var groups=InteriorDoors().Select(d=>d.hingePivot.GetComponent<LODGroup>()).Where(g=>g).ToArray();foreach(var g in groups)g.ForceLOD(0);
            try
            {
                foreach(var shot in JsonUtility.FromJson<InteriorDoorShots>(File.ReadAllText(InteriorDoorOutput+"/shots.json")).shots)
                {
                    var door=Resolve<DoorInteractable>(shot.door);var rotation=door.hingePivot.localRotation;
                    try
                    {
                        if(shot.open){door.hingePivot.localRotation=rotation*Quaternion.Euler(0,door.openAngleYaw,0);Physics.SyncTransforms();}
                        cam.fieldOfView=shot.fov;cam.transform.position=shot.eye;cam.transform.LookAt(shot.focus);if(key)key.transform.rotation=cam.transform.rotation*Quaternion.Euler(20,-25,0);
                        Render(cam,dir+"/"+shot.name+".png");
                    }
                    finally{door.hingePivot.localRotation=rotation;Physics.SyncTransforms();}
                }
            }
            finally
            {
                foreach(var g in groups)g.ForceLOD(-1);RenderSettings.ambientMode=mode;RenderSettings.ambientLight=ambient;RenderSettings.ambientProbe=probe;RenderSettings.sun=sun;RenderSettings.fog=fog;
                if(key)Object.DestroyImmediate(key);Object.DestroyImmediate(go);
            }
        }
    }
}
#endif
