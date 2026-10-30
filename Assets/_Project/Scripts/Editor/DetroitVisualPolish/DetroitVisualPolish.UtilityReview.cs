#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
        public const string UtilityOutput="Recordings/Detroit_UtilityProps_2026-10-29";

        public static void RefreshTrailerWheelFaces()
        {
            EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            string signature=GameplaySignature(),trailer=TrailerSourceSignature();
            var frame=UtilitySources().Single(t=>t.name=="Dry van trailer");materials.Clear();models.Clear();
            GetModel("Dock trailer latch hinge and wheel hardware",m=>TrailerHardware(m,frame));
            var group=GameObject.Find(RootName).GetComponentsInChildren<LODGroup>().Single(g=>g.name.StartsWith(UtilityPrefix,StringComparison.Ordinal)&&g.name.Contains("trailer"));
            group.RecalculateBounds();AuditAssets();AuditUtilities();
            AssetDatabase.SaveAssets();var scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene();EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
            OcclusionCullingBake.BakeDetroit();EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);AuditAssets();AuditUtilities();
            Inventory("after",UtilityOutput);CaptureUtilities("after",true);CaptureUtilities("after",false);CaptureTrailerComparison();
            if(signature!=GameplaySignature()||trailer!=TrailerSourceSignature())throw new InvalidOperationException("Wheel faceplate adjustment changed original gameplay or trailer data.");
            File.AppendAllText(UtilityOutput+"/report.txt","\nPASS final wheel faceplates clear the retained tyre caps; saved mesh checks, occlusion bake, original trailer and gameplay signatures preserved.\n");
            Debug.Log("[DetroitUtilityProps] Final wheel faceplates saved and reviewed.");
        }

        [MenuItem("ProjectHollywood/Detroit/Improve rooftop units bollards and trailer fittings")]
        public static void ImproveUtilityProps()
        {
            Directory.CreateDirectory(UtilityOutput);
            if(!File.Exists(UtilityOutput+"/DetroitNeighborhood.before.unity"))File.Copy(ScenePath,UtilityOutput+"/DetroitNeighborhood.before.unity");
            Expansion.ExpansionValidation.Run();string validation=Expansion.ExpansionBuilder.Report+"/validation.txt";
            File.Copy(validation,UtilityOutput+"/validation-before.txt",true);var baseline=Failures(validation);
            if(!File.Exists(UtilityOutput+"/before-renderers.tsv"))Inventory("before",UtilityOutput);
            if(!File.Exists(UtilityOutput+"/shots.json"))PrepareUtilityShots();
            if(!Directory.Exists(UtilityOutput+"/inspection-before"))CaptureUtilities("before",true);
            string signature=GameplaySignature(),signs=SignContent(),trailer=TrailerSourceSignature(),lids=DumpsterLidSignature();int lights=Object.FindObjectsByType<Light>().Length;
            ApplyToOpenScene();long triangles=VisibleTriangles();int count=root.GetComponentsInChildren<MeshRenderer>().Length;
            string sourceCounts=string.Join(";",counts.OrderBy(k=>k.Key).Select(k=>$"{k.Key}:{k.Value}"));
            CheckProtected();AuditUtilities();
            ApplyToOpenScene();
            if(triangles!=VisibleTriangles()||count!=root.GetComponentsInChildren<MeshRenderer>().Length||sourceCounts!=string.Join(";",counts.OrderBy(k=>k.Key).Select(k=>$"{k.Key}:{k.Value}")))
                throw new InvalidOperationException("Utility pass accumulates or loses geometry on repeat.");
            CheckProtected();AuditAssets();AuditUtilities();AuditExteriors();AuditFixtures();AuditStreetDetails();
            report.Add($"PASS stable repeat: {count} generated renderers; {utilityInstances} new utility detail groups.");
            report.Add("PASS original gameplay, sign content, trailer geometry/poses/materials, dumpster lids and authored lights preserved.");
            File.WriteAllLines(UtilityOutput+"/generation-checkpoint.txt",report);
            AssetDatabase.SaveAssets();var scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene();EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
            Expansion.ExpansionValidation.Run();File.Copy(validation,UtilityOutput+"/validation-after.txt",true);
            if(!baseline.SequenceEqual(Failures(validation)))throw new InvalidOperationException("Utility pass changed traversal findings.");
            OcclusionCullingBake.BakeDetroit();EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            CheckProtected();AuditAssets();AuditUtilities();AuditExteriors();AuditFixtures();AuditStreetDetails();AuditServiceLods();AuditServiceFence();
            Inventory("after",UtilityOutput);CaptureUtilities("after",true);CaptureUtilities("after",false);CaptureTrailerComparison();CheckProtected();
            report.Add($"PASS saved/baked gameplay signature {signature}; {lights} lights and protected trailer/sign/lid data unchanged.");
            report.Add($"PASS completed occlusion bake; traversal findings unchanged ({baseline.Length} existing).");
            File.WriteAllLines(UtilityOutput+"/report.txt",report);Debug.Log("[DetroitUtilityProps] "+string.Join(" | ",report.TakeLast(10)));
            void CheckProtected()
            {
                if(signature!=GameplaySignature()||signs!=SignContent()||trailer!=TrailerSourceSignature()||lids!=DumpsterLidSignature()||lights!=Object.FindObjectsByType<Light>().Length)
                    throw new InvalidOperationException("Utility pass changed gameplay, trailer, signs, lids or lights.");
            }
        }

        static string TrailerSourceSignature()=>string.Join("\n",UtilitySources().Single(t=>t.name=="Dry van trailer").GetComponentsInChildren<MeshRenderer>()
            .OrderBy(r=>GlobalObjectId.GetGlobalObjectIdSlow(r).ToString(),StringComparer.Ordinal)
            .Select(r=>$"{GlobalObjectId.GetGlobalObjectIdSlow(r)}|{r.transform.localToWorldMatrix}|{r.enabled}|{GlobalObjectId.GetGlobalObjectIdSlow(r.GetComponent<MeshFilter>().sharedMesh)}|{string.Join(";",r.sharedMaterials.Select(m=>GlobalObjectId.GetGlobalObjectIdSlow(m).ToString()))}"));

        static void PrepareUtilityShots()
        {
            var shots=new ExteriorShots();var survey=new List<string>();int index=0;bool fan=false;
            foreach(var frame in UtilitySources())
            {
                string label=(++index).ToString("00")+"_"+frame.name;
                var b=LocalBounds(frame,frame.GetComponentsInChildren<MeshRenderer>());
                survey.Add($"{PathOf(frame)} | world {frame.position:F4} | bounds {b.center:F4} / {b.size:F4}");
                if(frame.name=="Rooftop unit")
                {
                    Add(label,V(2.8f,2.6f,-3.4f),V(0,.85f,0));
                    if(!fan){Add(label+"_fan_guards",V(.65f,2.8f,-1.15f),V(0,1.48f,.1f));fan=true;}
                }
                else if(frame.name=="Dry van trailer")
                {
                    float rear=frame.Cast<Transform>().First(t=>t.name=="Swing door").localPosition.z;
                    Add(label+"_rear_hardware",V(-3.3f,1.7f,rear-4.5f),V(0,1.9f,rear));
                    var wheel=frame.Cast<Transform>().Where(t=>t.name=="Wheel"&&t.localPosition.x<0).OrderBy(t=>t.localPosition.x).ThenBy(t=>t.localPosition.z).First();
                    var focus=wheel.localPosition+V(-.14f,0,0);Add(label+"_wheel_hub",focus+V(-1.15f,.45f,-.75f),focus);
                }
                else Add(label,V(.75f,.75f,1.65f),V(0,.5f,0));
                void Add(string name,Vector3 eye,Vector3 focus)=>shots.shots.Add(new ExteriorShot{name=name,eye=frame.TransformPoint(eye),focus=frame.TransformPoint(focus)});
            }
            if(index!=13)throw new InvalidOperationException("Expected seven rooftop units, five bollards and one trailer: "+index);
            File.WriteAllText(UtilityOutput+"/shots.json",JsonUtility.ToJson(shots,true));File.WriteAllLines(UtilityOutput+"/survey.txt",survey);
        }

        static void AuditUtilities()
        {
            var groups=GameObject.Find(RootName).GetComponentsInChildren<LODGroup>().Where(g=>g.name.StartsWith(UtilityPrefix,StringComparison.Ordinal)).ToArray();
            if(groups.Length!=13)throw new InvalidOperationException("Expected 13 utility groups: "+groups.Length);
            long near=0,far=0;int accessories=0;
            foreach(var g in groups)
            {
                var levels=g.GetLODs();bool trailer=g.name.Contains("trailer");
                if(levels.Length!=(trailer?1:2)||levels.Any(l=>l.renderers.Length==0||l.renderers.Any(r=>!r||!r.transform.IsChildOf(g.transform)))||g.fadeMode!=LODFadeMode.None)
                    throw new InvalidOperationException("Invalid utility LOD ownership: "+g.name);
                if(trailer)accessories++;else if(levels[1].screenRelativeTransitionHeight!=0)throw new InvalidOperationException("Missing distant utility shell.");
                if(g.GetComponentsInChildren<Collider>(true).Length>0||g.GetComponentsInChildren<MonoBehaviour>(true).Length>0||g.GetComponentsInChildren<Light>(true).Length>0)
                    throw new InvalidOperationException("Utility decoration contains gameplay components.");
                long Triangles(LOD l)=>l.renderers.Sum(r=>{var mesh=r.GetComponent<MeshFilter>().sharedMesh;long n=0;for(int sub=0;sub<mesh.subMeshCount;sub++)n+=(long)mesh.GetIndexCount(sub)/3;return n;});
                near+=Triangles(levels[0]);if(!trailer)far+=Triangles(levels[1]);
            }
            if(accessories!=1||near>70000||far>10000)throw new InvalidOperationException($"Utility budget/group mismatch: {accessories}/{near}/{far}.");
            report.Add($"Utility props: {groups.Length} groups; {near:N0} near / {far:N0} far triangles across map; trailer additions cull near 12 m.");
        }

        static void CaptureUtilities(string phase,bool inspection)
        {
            string dir=UtilityOutput+"/"+(inspection?"inspection-":"night-")+phase;Directory.CreateDirectory(dir);
            var go=new GameObject("Temporary utility review camera");var cam=go.AddComponent<Camera>();
            cam.fieldOfView=59;cam.nearClipPlane=.04f;cam.farClipPlane=300;cam.allowHDR=true;cam.useOcclusionCulling=false;cam.clearFlags=CameraClearFlags.Skybox;
            var data=go.AddComponent<UniversalAdditionalCameraData>();data.renderPostProcessing=true;data.antialiasing=AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            var mode=RenderSettings.ambientMode;var ambient=RenderSettings.ambientLight;var probe=RenderSettings.ambientProbe;bool fog=RenderSettings.fog;GameObject key=null;
            if(inspection)
            {
                RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=new Color(.34f,.36f,.40f);RenderSettings.fog=false;
                var sh=new SphericalHarmonicsL2();sh.AddAmbientLight(new Color(.20f,.22f,.25f));RenderSettings.ambientProbe=sh;
                key=new GameObject("Temporary utility key light");var light=key.AddComponent<Light>();light.type=LightType.Directional;light.intensity=.9f;light.shadows=LightShadows.Soft;key.transform.rotation=Quaternion.Euler(46,-34,0);
                var fill=new GameObject("Temporary utility camera fill");fill.transform.SetParent(go.transform,false);light=fill.AddComponent<Light>();light.type=LightType.Directional;light.intensity=.38f;light.shadows=LightShadows.None;
            }
            try{foreach(var shot in JsonUtility.FromJson<ExteriorShots>(File.ReadAllText(UtilityOutput+"/shots.json")).shots){cam.transform.position=shot.eye;cam.transform.LookAt(shot.focus);Render(cam,dir+"/"+shot.name+".png");}}
            finally{RenderSettings.ambientMode=mode;RenderSettings.ambientLight=ambient;RenderSettings.ambientProbe=probe;RenderSettings.fog=fog;if(key)Object.DestroyImmediate(key);Object.DestroyImmediate(go);}
        }

        static void CaptureTrailerComparison()
        {
            string dir=UtilityOutput+"/isolated-trailer-comparison";Directory.CreateDirectory(dir);
            var holder=new GameObject("Temporary isolated trailer inspection");var go=new GameObject("Temporary isolated trailer camera");
            var cam=go.AddComponent<Camera>();cam.fieldOfView=59;cam.nearClipPlane=.04f;cam.farClipPlane=50;cam.cullingMask=1<<31;cam.clearFlags=CameraClearFlags.SolidColor;cam.backgroundColor=new Color(.13f,.15f,.17f);
            var data=go.AddComponent<UniversalAdditionalCameraData>();data.renderPostProcessing=true;
            var key=new GameObject("Temporary isolated trailer key");var light=key.AddComponent<Light>();light.type=LightType.Directional;light.intensity=1.1f;
            var mode=RenderSettings.ambientMode;var ambient=RenderSettings.ambientLight;var probe=RenderSettings.ambientProbe;var sun=RenderSettings.sun;bool fog=RenderSettings.fog;
            RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=new Color(.30f,.32f,.34f);var sh=new SphericalHarmonicsL2();sh.AddAmbientLight(new Color(.25f,.27f,.29f));RenderSettings.ambientProbe=sh;RenderSettings.sun=light;RenderSettings.fog=false;
            var offset=Vector3.up*1000;
            try
            {
                var frame=UtilitySources().Single(t=>t.name=="Dry van trailer");var original=frame.GetComponentsInChildren<MeshRenderer>().Cast<Renderer>().ToArray();
                var group=GameObject.Find(RootName).GetComponentsInChildren<LODGroup>().Single(g=>g.name.StartsWith(UtilityPrefix,StringComparison.Ordinal)&&g.name.Contains("trailer"));
                var shots=JsonUtility.FromJson<ExteriorShots>(File.ReadAllText(UtilityOutput+"/shots.json")).shots.Where(s=>s.name.Contains("Dry van trailer")).ToArray();
                foreach(bool after in new[]{false,true})
                {
                    foreach(var r in after?original.Concat(group.GetLODs()[0].renderers):original.AsEnumerable())
                    {
                        var clone=new GameObject("Isolated original or detail mesh");clone.layer=31;clone.transform.SetParent(holder.transform,false);
                        clone.transform.SetPositionAndRotation(r.transform.position+offset,r.transform.rotation);clone.transform.localScale=r.transform.lossyScale;
                        clone.AddComponent<MeshFilter>().sharedMesh=r.GetComponent<MeshFilter>().sharedMesh;clone.AddComponent<MeshRenderer>().sharedMaterials=r.sharedMaterials;
                    }
                    foreach(var shot in shots)
                    {
                        cam.transform.position=shot.eye+offset;cam.transform.LookAt(shot.focus+offset);key.transform.rotation=cam.transform.rotation*Quaternion.Euler(20,-30,0);
                        Render(cam,dir+"/"+shot.name+(after?"-after.png":"-before.png"));
                    }
                    foreach(Transform child in holder.transform.Cast<Transform>().ToArray())Object.DestroyImmediate(child.gameObject);
                }
            }
            finally{RenderSettings.ambientMode=mode;RenderSettings.ambientLight=ambient;RenderSettings.ambientProbe=probe;RenderSettings.sun=sun;RenderSettings.fog=fog;Object.DestroyImmediate(holder);Object.DestroyImmediate(go);Object.DestroyImmediate(key);}
        }
    }
}
#endif
