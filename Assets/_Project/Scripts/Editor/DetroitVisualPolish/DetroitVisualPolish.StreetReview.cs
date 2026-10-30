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
        public const string StreetOutput="Recordings/Detroit_StreetProps_2026-10-29";

        public static void PreviewStreetProps()=>RunStreetProps(false);
        [MenuItem("ProjectHollywood/Detroit/Improve chairs hoops and garden cabinets")]
        public static void ImproveStreetProps()=>RunStreetProps(true);

        static void RunStreetProps(bool final)
        {
            Directory.CreateDirectory(StreetOutput);string validation=Expansion.ExpansionBuilder.Report+"/validation.txt";
            string[] baseline=Array.Empty<string>();
            if(final)
            {
                Expansion.ExpansionValidation.Run();File.Copy(validation,StreetOutput+"/validation-before.txt",true);
                baseline=File.ReadAllLines(validation).Where(s=>s.StartsWith("FAIL ",StringComparison.Ordinal)).OrderBy(s=>s).ToArray();
            }
            var scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            if(!File.Exists(StreetOutput+"/DetroitNeighborhood.before.unity")) File.Copy(ScenePath,StreetOutput+"/DetroitNeighborhood.before.unity");
            string signature=GameplaySignature();int lights=Object.FindObjectsByType<Light>().Length;
            ApplyToOpenScene();long first=VisibleTriangles();int count=root.GetComponentsInChildren<MeshRenderer>().Length;
            string sourceCounts=string.Join(";",counts.OrderBy(k=>k.Key).Select(k=>$"{k.Key}:{k.Value}"));
            if(signature!=GameplaySignature()) throw new InvalidOperationException("Street prop pass changed collision/gameplay.");
            ApplyToOpenScene();
            if(first!=VisibleTriangles()||count!=root.GetComponentsInChildren<MeshRenderer>().Length||sourceCounts!=string.Join(";",counts.OrderBy(k=>k.Key).Select(k=>$"{k.Key}:{k.Value}")))
                throw new InvalidOperationException("Street prop repeat accumulates or loses geometry.");
            if(signature!=GameplaySignature()||lights!=Object.FindObjectsByType<Light>().Length) throw new InvalidOperationException("Street prop repeat changed gameplay or lights.");
            AuditAssets();AuditStreetDetails();AssetDatabase.SaveAssets();EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
            if(final)
            {
                Expansion.ExpansionValidation.Run();File.Copy(validation,StreetOutput+"/validation-after.txt",true);
                var after=File.ReadAllLines(validation).Where(s=>s.StartsWith("FAIL ",StringComparison.Ordinal)).OrderBy(s=>s).ToArray();
                if(!baseline.SequenceEqual(after)) throw new InvalidOperationException("Street prop pass changed traversal findings.");
                OcclusionCullingBake.BakeDetroit();EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
                if(signature!=GameplaySignature()) throw new InvalidOperationException("Saved street props changed gameplay identity.");
            }
            AuditAssets();AuditServiceLods();AuditServiceFence();AuditStreetDetails();Inventory("after",StreetOutput);
            CaptureStreetProps("after",true);if(final) CaptureStreetProps("after",false);
            report.Add($"PASS stable repeat: {count} total prop renderers, {streetInstances} new close/far prop groups.");
            report.Add($"PASS gameplay/collision signature {signature}; {lights} lights unchanged.");
            if(final) report.Add($"PASS occlusion bake and unchanged traversal findings ({baseline.Length}).");
            File.WriteAllLines(StreetOutput+(final?"/report.txt":"/preview-report.txt"),report);
            Debug.Log("[DetroitStreetProps] "+string.Join(" | ",report.TakeLast(9)));
        }

        static void AuditStreetDetails()
        {
            var saved=GameObject.Find(RootName);var groups=saved.GetComponentsInChildren<LODGroup>().Where(g=>g.name.StartsWith(StreetPrefix,StringComparison.Ordinal)).ToArray();
            if(groups.Length!=21) throw new InvalidOperationException("Expected 21 new street/yard prop groups, found "+groups.Length);
            foreach(var group in groups)
            {
                var levels=group.GetLODs();
                if(levels.Length!=2||levels[0].renderers.Length==0||levels[1].renderers.Length==0||levels[0].screenRelativeTransitionHeight<=levels[1].screenRelativeTransitionHeight)
                    throw new InvalidOperationException("Invalid street prop LODs: "+group.name);
                if(group.GetComponentsInChildren<Collider>(true).Length>0||group.GetComponentsInChildren<MonoBehaviour>(true).Length>0||group.GetComponentsInChildren<Light>(true).Length>0)
                    throw new InvalidOperationException("Street decoration contains gameplay or lighting components.");
                if(levels.Any(l=>l.renderers.Any(r=>!r||!r.transform.IsChildOf(group.transform)))) throw new InvalidOperationException("Detached street prop renderer.");
            }
            long near=groups.Sum(g=>g.GetLODs()[0].renderers.Sum(r=>{var mesh=r.GetComponent<MeshFilter>().sharedMesh;long n=0;for(int sub=0;sub<mesh.subMeshCount;sub++)n+=(long)mesh.GetIndexCount(sub)/3;return n;}));
            if(near>100000) throw new InvalidOperationException("Street detail exceeded its triangle budget: "+near);
            report.Add($"Street props: {groups.Length} LOD groups; {near:N0} near-detail triangles across the entire map; distant silhouettes/culling retained.");
        }

        public static void SurveyStreetProps()
        {
            Directory.CreateDirectory(StreetOutput);EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            if(!File.Exists(StreetOutput+"/DetroitNeighborhood.before.unity")) File.Copy(ScenePath,StreetOutput+"/DetroitNeighborhood.before.unity");
            Inventory("before",StreetOutput);CaptureStreetProps("before",true);
            var rows=new List<string>();
            foreach(var r in Object.FindObjectsByType<MeshRenderer>().Where(r=>r.TryGetComponent<MeshFilter>(out var f)&&f.sharedMesh&&
                new[]{"DHB_Hoop","DHB_Toy_Ball","DHB_Chair_Plastic","DHB_Chair_Shell"}.Contains(f.sharedMesh.name)))
                rows.Add($"{PathOf(r.transform)} | {r.GetComponent<MeshFilter>().sharedMesh.name} | local {r.GetComponent<MeshFilter>().sharedMesh.bounds.center:F4} / {r.GetComponent<MeshFilter>().sharedMesh.bounds.size:F4}");
            foreach(var t in Object.FindObjectsByType<Transform>().Where(t=>t.name.StartsWith("Yard tool locker Yard_",StringComparison.Ordinal)))
                rows.Add($"{PathOf(t)} | world {t.position:F4} | local {LocalBounds(t,t.GetComponentsInChildren<MeshRenderer>()).center:F4}");
            File.WriteAllLines(StreetOutput+"/survey.txt",rows);
        }

        static void CaptureStreetProps(string phase,bool inspection)
        {
            string dir=StreetOutput+"/"+(inspection?"inspection-":"night-")+phase;Directory.CreateDirectory(dir);
            var go=new GameObject("Temporary street props inspection camera");var cam=go.AddComponent<Camera>();
            cam.fieldOfView=59;cam.nearClipPlane=.035f;cam.farClipPlane=300;cam.allowHDR=true;cam.useOcclusionCulling=false;cam.clearFlags=CameraClearFlags.Skybox;
            var data=go.AddComponent<UniversalAdditionalCameraData>();data.renderPostProcessing=true;data.antialiasing=AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            var mode=RenderSettings.ambientMode;var ambient=RenderSettings.ambientLight;bool fog=RenderSettings.fog;GameObject key=null;Light cameraFill=null;
            if(inspection)
            {
                RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=new Color(.34f,.36f,.40f);RenderSettings.fog=false;
                key=new GameObject("Temporary street prop key light");var light=key.AddComponent<Light>();light.type=LightType.Directional;light.intensity=.9f;light.shadows=LightShadows.Soft;key.transform.rotation=Quaternion.Euler(46,-34,0);
                var fill=new GameObject("Temporary street prop camera fill");fill.transform.SetParent(go.transform,false);light=fill.AddComponent<Light>();light.type=LightType.Point;light.intensity=.85f;light.range=6;light.shadows=LightShadows.None;cameraFill=light;
            }
            var shots=new List<(string,Vector3,Vector3)> {
                ("01_court_player_height",V(24.1f,1.7f,-45.8f),V(27,2.5f,-49.5f)),
                ("02_court_overview",V(17,4,-41.5f),V(27,1.6f,-48.8f)),
                ("03_backyard_chairs",V(35,1.65f,27.4f),V(36,.55f,30.6f)),
                ("04_yard_storage_player_height",V(-35.3f,1.65f,36.3f),V(-37,1.1f,33)),
            };
            var candidates=Object.FindObjectsByType<MeshFilter>().Where(f=>f.sharedMesh&&f.gameObject.scene.IsValid()).ToArray();
            foreach(var pair in new[]{("DHB_Chair_Plastic","05_moulded_chair"),("DHB_Chair_Shell","06_shell_chair"),("DHB_Hoop","07_rim_and_net"),("DHB_Toy_Ball","08_ball_seams")})
            {
                var f=candidates.Where(f=>f.sharedMesh.name==pair.Item1).OrderBy(f=>PathOf(f.transform),StringComparer.Ordinal).FirstOrDefault();if(!f) continue;
                var b=f.sharedMesh.bounds;Vector3 offset=V(.75f,.30f,1.20f);
                if(pair.Item1=="DHB_Hoop") offset=V(.85f,-.15f,1.9f);
                if(pair.Item1=="DHB_Toy_Ball") offset=V(.24f,.18f,.39f);
                shots.Add((pair.Item2,f.transform.TransformPoint(b.center+offset),f.transform.TransformPoint(b.center)));
            }
            var locker=Object.FindObjectsByType<Transform>().Where(t=>t.name.StartsWith("HidingSpot_Yard_01",StringComparison.Ordinal)).FirstOrDefault();
            if(locker)
            {
                shots.Add(("09_cabinet_front",locker.TransformPoint(V(1.6f,1.8f,2.6f)),locker.TransformPoint(V(0,1.3f,0))));
                shots.Add(("10_cabinet_back_and_roof",locker.TransformPoint(V(-1.8f,2.15f,-2.6f)),locker.TransformPoint(V(0,1.35f,0))));
            }
            try {foreach(var shot in shots){if(cameraFill) cameraFill.intensity=shot.Item1=="08_ball_seams"?.025f:.85f;cam.transform.position=shot.Item2;cam.transform.LookAt(shot.Item3);Render(cam,dir+"/"+shot.Item1+".png");}}
            finally {RenderSettings.ambientMode=mode;RenderSettings.ambientLight=ambient;RenderSettings.fog=fog;if(key)Object.DestroyImmediate(key);Object.DestroyImmediate(go);}
        }
    }
}
#endif
