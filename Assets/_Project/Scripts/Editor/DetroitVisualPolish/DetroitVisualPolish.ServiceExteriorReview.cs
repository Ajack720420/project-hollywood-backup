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
        public const string ExteriorOutput="Recordings/Detroit_ServiceExterior_2026-10-29";
        [Serializable] sealed class ExteriorShot {public string name;public Vector3 eye,focus;}
        [Serializable] sealed class ExteriorShots {public List<ExteriorShot> shots=new List<ExteriorShot>();}

        [MenuItem("ProjectHollywood/Detroit/Improve garage doors and commercial dumpsters")]
        public static void ImproveServiceExteriors()
        {
            Directory.CreateDirectory(ExteriorOutput);
            if(!File.Exists(ExteriorOutput+"/DetroitNeighborhood.before.unity"))File.Copy(ScenePath,ExteriorOutput+"/DetroitNeighborhood.before.unity");
            Expansion.ExpansionValidation.Run();string validation=Expansion.ExpansionBuilder.Report+"/validation.txt";
            File.Copy(validation,ExteriorOutput+"/validation-before.txt",true);
            var baseline=Failures(validation);
            if(UnityEngine.SceneManagement.SceneManager.GetActiveScene().path!=ScenePath)EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            if(!File.Exists(ExteriorOutput+"/before-renderers.tsv"))Inventory("before",ExteriorOutput);
            if(!File.Exists(ExteriorOutput+"/shots.json"))PrepareExteriorShots();
            if(!Directory.Exists(ExteriorOutput+"/inspection-before"))CaptureExteriors("before",true);
            string signature=GameplaySignature(),signs=SignContent(),lids=DumpsterLidSignature();int lights=Object.FindObjectsByType<Light>().Length;
            ApplyToOpenScene();long triangles=VisibleTriangles();int count=root.GetComponentsInChildren<MeshRenderer>().Length;
            string sourceCounts=string.Join(";",counts.OrderBy(k=>k.Key).Select(k=>$"{k.Key}:{k.Value}"));
            CheckProtected();AuditExteriors();
            ApplyToOpenScene();
            if(triangles!=VisibleTriangles()||count!=root.GetComponentsInChildren<MeshRenderer>().Length||sourceCounts!=string.Join(";",counts.OrderBy(k=>k.Key).Select(k=>$"{k.Key}:{k.Value}")))
                throw new InvalidOperationException("Service exterior repeat accumulates or loses geometry.");
            CheckProtected();AuditAssets();AuditExteriors();AuditFixtures();AuditStreetDetails();
            report.Add($"PASS stable repeat: {count} total generated renderers; {exteriorInstances} new exterior LOD groups.");
            report.Add("PASS original collision/gameplay, sign content, dumpster lid renderers/poses and authored lights preserved before save.");
            File.WriteAllLines(ExteriorOutput+"/generation-checkpoint.txt",report);
            AssetDatabase.SaveAssets();var scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene();EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
            Expansion.ExpansionValidation.Run();File.Copy(validation,ExteriorOutput+"/validation-after.txt",true);
            if(!baseline.SequenceEqual(Failures(validation)))throw new InvalidOperationException("Service exterior changed traversal findings.");
            OcclusionCullingBake.BakeDetroit();EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            CheckProtected();AuditAssets();AuditExteriors();AuditFixtures();AuditStreetDetails();AuditServiceLods();AuditServiceFence();
            Inventory("after",ExteriorOutput);CaptureExteriors("after",true);CaptureExteriors("after",false);CaptureGarageAssets();CheckProtected();
            report.Add($"PASS saved/baked gameplay signature {signature}; {lights} lights, sign content and dumpster lids unchanged.");
            report.Add($"PASS completed occlusion bake; traversal findings unchanged ({baseline.Length} existing).");
            File.WriteAllLines(ExteriorOutput+"/report.txt",report);Debug.Log("[DetroitServiceExterior] "+string.Join(" | ",report.TakeLast(9)));

            void CheckProtected()
            {
                if(signature!=GameplaySignature()||signs!=SignContent()||lids!=DumpsterLidSignature()||lights!=Object.FindObjectsByType<Light>().Length)
                    throw new InvalidOperationException("Service exterior changed gameplay, signs, lids or lights.");
            }
        }

        static string[] Failures(string path)=>File.ReadAllLines(path).Where(s=>s.StartsWith("FAIL ",StringComparison.Ordinal)).OrderBy(s=>s,StringComparer.Ordinal).ToArray();

        static string DumpsterLidSignature()=>string.Join("\n",Object.FindObjectsByType<MeshRenderer>().Where(r=>UnderDumpsterLid(r.transform)&&r.transform.root.name.StartsWith("20 Map finish",StringComparison.Ordinal))
            .OrderBy(r=>GlobalObjectId.GetGlobalObjectIdSlow(r).ToString(),StringComparer.Ordinal)
            .Select(r=>$"{GlobalObjectId.GetGlobalObjectIdSlow(r)}|{r.transform.localToWorldMatrix}|{r.enabled}|{GlobalObjectId.GetGlobalObjectIdSlow(r.GetComponent<MeshFilter>().sharedMesh)}|{string.Join(";",r.sharedMaterials.Select(m=>GlobalObjectId.GetGlobalObjectIdSlow(m).ToString()))}"));

        static IEnumerable<Transform> ExteriorSources()=>Object.FindObjectsByType<Transform>().Where(t=>DumpsterFrame(t)||
            (t.root.name!=RootName&&t.TryGetComponent<MeshFilter>(out var f)&&f.sharedMesh&&new[]{"DHB_GDoor_1_Panel","DHB_GDoor_1_Old"}.Contains(f.sharedMesh.name)))
            .OrderBy(t=>GlobalObjectId.GetGlobalObjectIdSlow(t).ToString(),StringComparer.Ordinal);

        static void PrepareExteriorShots()
        {
            var shots=new ExteriorShots();var survey=new List<string>();int index=0;bool panelBack=false,timberBack=false;
            foreach(var frame in ExteriorSources())
            {
                bool dumpster=DumpsterFrame(frame);var f=frame.GetComponent<MeshFilter>();
                bool timber=!dumpster&&f.sharedMesh.name=="DHB_GDoor_1_Old";
                string kind=dumpster?frame.name:timber?"timber_garage":"panel_garage";
                if(!dumpster&&(frame.GetComponentsInParent<Animator>().Length>0||frame.GetComponentsInParent<MonoBehaviour>().Any(b=>b&&b.GetType().Name.IndexOf("Door",StringComparison.OrdinalIgnoreCase)>=0)))
                    throw new InvalidOperationException("Garage door has an animated owner: "+PathOf(frame));
                var renderers=frame.GetComponentsInChildren<MeshRenderer>().Where(r=>!UnderDumpsterLid(r.transform)).ToArray();var bounds=LocalBounds(frame,renderers);
                survey.Add($"{PathOf(frame)} | world {frame.position:F4} | bounds {bounds.center:F4} / {bounds.size:F4}");
                string label=(++index).ToString("00")+"_"+kind;
                Add(label,dumpster?V(1.9f,1.70f,2.6f):V(.95f,1.65f,3.3f),dumpster?V(0,.80f,0):V(0,1.06f,0));
                if(dumpster)Add(label+"_rim_and_lid",V(.80f,2.05f,1.40f),V(0,1.28f,0));
                else if(timber?!timberBack:!panelBack)
                {Add(label+"_interior_face",V(-.9f,1.5f,-2.5f),V(0,1.06f,0));if(timber)timberBack=true;else panelBack=true;}
                void Add(string name,Vector3 eye,Vector3 focus)=>shots.shots.Add(new ExteriorShot{name=name,eye=frame.TransformPoint(eye),focus=frame.TransformPoint(focus)});
            }
            if(index!=11)throw new InvalidOperationException("Expected eight garage doors and three dumpsters: "+index);
            File.WriteAllText(ExteriorOutput+"/shots.json",JsonUtility.ToJson(shots,true));File.WriteAllLines(ExteriorOutput+"/survey.txt",survey);
        }

        static void AuditExteriors()
        {
            var groups=GameObject.Find(RootName).GetComponentsInChildren<LODGroup>().Where(g=>g.name.StartsWith(ExteriorPrefix,StringComparison.Ordinal)).ToArray();
            if(groups.Length!=11)throw new InvalidOperationException("Expected 11 exterior groups: "+groups.Length);
            long near=0,far=0;
            foreach(var g in groups)
            {
                var levels=g.GetLODs();
                if(levels.Length!=2||levels.Any(l=>l.renderers.Length==0||l.renderers.Any(r=>!r||!r.transform.IsChildOf(g.transform)))||levels[1].screenRelativeTransitionHeight!=0||g.fadeMode!=LODFadeMode.None)
                    throw new InvalidOperationException("Invalid exterior LOD ownership or distant shell: "+g.name);
                if(g.GetComponentsInChildren<Collider>(true).Length>0||g.GetComponentsInChildren<MonoBehaviour>(true).Length>0||g.GetComponentsInChildren<Light>(true).Length>0)
                    throw new InvalidOperationException("Exterior detail includes gameplay components.");
                long Triangles(LOD l)=>l.renderers.Sum(r=>{var mesh=r.GetComponent<MeshFilter>().sharedMesh;long n=0;for(int sub=0;sub<mesh.subMeshCount;sub++)n+=(long)mesh.GetIndexCount(sub)/3;return n;});
                near+=Triangles(levels[0]);far+=Triangles(levels[1]);
            }
            if(near>60000||far>20000)throw new InvalidOperationException($"Exterior mesh budget exceeded: {near}/{far}.");
            report.Add($"Service exteriors: {groups.Length} LOD groups; {near:N0} near / {far:N0} far triangles across map; distant door/lid backings retained.");
        }

        static void CaptureExteriors(string phase,bool inspection)
        {
            string dir=ExteriorOutput+"/"+(inspection?"inspection-":"night-")+phase;Directory.CreateDirectory(dir);
            var go=new GameObject("Temporary service exterior review camera");var cam=go.AddComponent<Camera>();
            cam.fieldOfView=59;cam.nearClipPlane=.04f;cam.farClipPlane=300;cam.allowHDR=true;cam.useOcclusionCulling=false;cam.clearFlags=CameraClearFlags.Skybox;
            var data=go.AddComponent<UniversalAdditionalCameraData>();data.renderPostProcessing=true;data.antialiasing=AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            var mode=RenderSettings.ambientMode;var ambient=RenderSettings.ambientLight;var probe=RenderSettings.ambientProbe;bool fog=RenderSettings.fog;GameObject key=null;
            if(inspection)
            {
                RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=new Color(.34f,.36f,.40f);RenderSettings.fog=false;
                var sh=new SphericalHarmonicsL2();sh.AddAmbientLight(new Color(.20f,.22f,.25f));RenderSettings.ambientProbe=sh;
                key=new GameObject("Temporary service exterior key light");var light=key.AddComponent<Light>();light.type=LightType.Directional;light.intensity=.9f;light.shadows=LightShadows.Soft;key.transform.rotation=Quaternion.Euler(46,-34,0);
                var fill=new GameObject("Temporary service exterior camera fill");fill.transform.SetParent(go.transform,false);light=fill.AddComponent<Light>();light.type=LightType.Directional;light.intensity=.38f;light.shadows=LightShadows.None;
            }
            try{foreach(var shot in JsonUtility.FromJson<ExteriorShots>(File.ReadAllText(ExteriorOutput+"/shots.json")).shots){cam.transform.position=shot.eye;cam.transform.LookAt(shot.focus);Render(cam,dir+"/"+shot.name+".png");}}
            finally{RenderSettings.ambientMode=mode;RenderSettings.ambientLight=ambient;RenderSettings.ambientProbe=probe;RenderSettings.fog=fog;if(key)Object.DestroyImmediate(key);Object.DestroyImmediate(go);}
        }

        public static void ReviewGarageMeshes()
        {
            EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);string signature=GameplaySignature();CaptureGarageAssets();
            if(signature!=GameplaySignature())throw new InvalidOperationException("Garage inspection changed gameplay.");
        }

        static void CaptureGarageAssets()
        {
            // Privacy fences conceal much of the garage front at player height. Also inspect
            // the retained original kit mesh and the replacement from the same isolated camera.
            string dir=ExteriorOutput+"/isolated-garage-comparison";Directory.CreateDirectory(dir);
            var holder=new GameObject("Temporary isolated garage inspection");var go=new GameObject("Temporary isolated garage camera");
            var cam=go.AddComponent<Camera>();cam.fieldOfView=50;cam.nearClipPlane=.04f;cam.farClipPlane=30;cam.cullingMask=1<<31;cam.clearFlags=CameraClearFlags.SolidColor;cam.backgroundColor=new Color(.13f,.15f,.17f);
            var data=go.AddComponent<UniversalAdditionalCameraData>();data.renderPostProcessing=true;
            var key=new GameObject("Temporary isolated garage light");var light=key.AddComponent<Light>();light.type=LightType.Directional;light.intensity=1.1f;key.transform.rotation=Quaternion.Euler(35,-25,0);
            var mode=RenderSettings.ambientMode;var ambient=RenderSettings.ambientLight;var probe=RenderSettings.ambientProbe;var sun=RenderSettings.sun;bool fog=RenderSettings.fog;
            RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=new Color(.30f,.32f,.34f);var sh=new SphericalHarmonicsL2();sh.AddAmbientLight(new Color(.25f,.27f,.29f));RenderSettings.ambientProbe=sh;RenderSettings.sun=light;RenderSettings.fog=false;
            var offset=Vector3.up*1000;
            try
            {
                foreach(bool timber in new[]{false,true})
                {
                    var source=ExteriorSources().First(t=>t.TryGetComponent<MeshFilter>(out var f)&&f.sharedMesh.name==(timber?"DHB_GDoor_1_Old":"DHB_GDoor_1_Panel"));
                    var group=GameObject.Find(RootName).GetComponentsInChildren<LODGroup>().Single(g=>g.name.StartsWith(ExteriorPrefix,StringComparison.Ordinal)&&(g.transform.position-source.position).sqrMagnitude<.000001f);
                    foreach(bool after in new[]{false,true})
                    {
                        var renderers=after?group.GetLODs()[0].renderers:new Renderer[]{source.GetComponent<MeshRenderer>()};
                        foreach(var r in renderers)
                        {
                            var clone=new GameObject("Isolated shared mesh");clone.layer=31;clone.transform.SetParent(holder.transform,false);
                            clone.transform.SetPositionAndRotation(r.transform.position+offset,r.transform.rotation);clone.transform.localScale=r.transform.lossyScale;
                            clone.AddComponent<MeshFilter>().sharedMesh=r.GetComponent<MeshFilter>().sharedMesh;clone.AddComponent<MeshRenderer>().sharedMaterials=r.sharedMaterials;
                        }
                        cam.transform.position=source.TransformPoint(V(.85f,1.55f,3.6f))+offset;cam.transform.LookAt(source.TransformPoint(V(0,1.065f,0))+offset);
                        key.transform.rotation=cam.transform.rotation*Quaternion.Euler(20,-30,0);
                        Render(cam,dir+"/"+(timber?"timber":"panel")+(after?"-after.png":"-before.png"));
                        foreach(Transform child in holder.transform.Cast<Transform>().ToArray())Object.DestroyImmediate(child.gameObject);
                    }
                }
            }
            finally{RenderSettings.ambientMode=mode;RenderSettings.ambientLight=ambient;RenderSettings.ambientProbe=probe;RenderSettings.sun=sun;RenderSettings.fog=fog;Object.DestroyImmediate(holder);Object.DestroyImmediate(go);Object.DestroyImmediate(key);}
        }
    }
}
#endif
