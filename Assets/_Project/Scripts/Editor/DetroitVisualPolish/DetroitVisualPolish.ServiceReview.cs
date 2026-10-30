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
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor.NeighborhoodArt
{
    public static partial class DetroitVisualPolish
    {
        public const string ServiceOutput = "Recordings/Detroit_ServiceYards_2026-10-29";
        const string ServicePrefix = "ND_Service_LOD";

        public static void SurveyService()
        {
            var scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            Directory.CreateDirectory(ServiceOutput);
            if(!File.Exists(ServiceOutput+"/DetroitNeighborhood.before.unity")) File.Copy(ScenePath,ServiceOutput+"/DetroitNeighborhood.before.unity");
            Inventory("before",ServiceOutput);
            var rows=new List<string>();
            foreach(var group in ServiceGroups())
            {
                var lods=group.GetLODs();var b=LocalBounds(group.transform,lods[0].renderers);
                rows.Add($"{PathOf(group.transform)} | local bounds {b.center:F4} / {b.size:F4} | world {group.transform.position:F3} | yaw {group.transform.eulerAngles.y:F1}");
                rows.Add("  "+string.Join("; ",lods.Select(l=>$"{l.screenRelativeTransitionHeight:F3}: {string.Join(",",l.renderers.Where(r=>r).Select(r=>r.GetComponent<MeshFilter>()?.sharedMesh?.name))}")));
            }
            File.WriteAllLines(ServiceOutput+"/lod-survey.txt",rows);
            CaptureService("before",true);
        }

        public static void PreviewService()=>ApplyService(false);

        public static void RefreshServiceBefore()
        {
            const string temporary="Assets/_Project/Scenes/__DetroitServiceReviewBefore.unity";
            if(File.Exists(temporary)) throw new InvalidOperationException("Temporary review scene path is already occupied.");
            try
            {
                File.Copy(ServiceOutput+"/DetroitNeighborhood.before.unity",temporary);
                AssetDatabase.ImportAsset(temporary,ImportAssetOptions.ForceSynchronousImport);
                EditorSceneManager.OpenScene(temporary,OpenSceneMode.Single);CaptureService("before",true);
            }
            finally
            {
                EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
                AssetDatabase.DeleteAsset(temporary);
            }
        }

        [MenuItem("ProjectHollywood/Detroit/Improve workshops and security fence")]
        public static void ApplyServiceAndVerify()=>ApplyService(true);

        static void ApplyService(bool final)
        {
            Directory.CreateDirectory(ServiceOutput);
            var baseline=Array.Empty<string>();
            string validationPath=Expansion.ExpansionBuilder.Report+"/validation.txt";
            if(final)
            {
                Expansion.ExpansionValidation.Run();File.Copy(validationPath,ServiceOutput+"/validation-before.txt",true);
                baseline=File.ReadAllLines(validationPath).Where(l=>l.StartsWith("FAIL ",StringComparison.Ordinal)).OrderBy(l=>l).ToArray();
            }
            var scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            if(!File.Exists(ServiceOutput+"/DetroitNeighborhood.before.unity")) File.Copy(ScenePath,ServiceOutput+"/DetroitNeighborhood.before.unity");
            string signature=GameplaySignature();long before=VisibleTriangles();
            if(File.Exists(ServiceOutput+"/before-roots.txt"))
                before=long.Parse(File.ReadAllLines(ServiceOutput+"/before-roots.txt").Last(l=>l.StartsWith("Visible triangles ",StringComparison.Ordinal)).Split(' ').Last().Replace(",",""));
            int lights=Object.FindObjectsByType<Light>().Length;
            ApplyToOpenScene();long first=VisibleTriangles();int parts=ServiceDetailCount();
            var firstCounts=string.Join(";",counts.OrderBy(k=>k.Key).Select(k=>$"{k.Key}:{k.Value}"));
            if(signature!=GameplaySignature()) throw new InvalidOperationException("Service-yard pass changed gameplay or collision.");
            ApplyToOpenScene();
            if(first!=VisibleTriangles() || parts!=ServiceDetailCount() || firstCounts!=string.Join(";",counts.OrderBy(k=>k.Key).Select(k=>$"{k.Key}:{k.Value}")))
                throw new InvalidOperationException($"Service-yard repeat changed: {first}->{VisibleTriangles()} triangles, {parts}->{ServiceDetailCount()} renderers.");
            if(signature!=GameplaySignature() || lights!=Object.FindObjectsByType<Light>().Length)
                throw new InvalidOperationException("Service-yard repeat changed gameplay or lights.");
            AssetDatabase.SaveAssets();EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
            if(final)
            {
                Expansion.ExpansionValidation.Run();File.Copy(validationPath,ServiceOutput+"/validation-after.txt",true);
                var after=File.ReadAllLines(validationPath).Where(l=>l.StartsWith("FAIL ",StringComparison.Ordinal)).OrderBy(l=>l).ToArray();
                if(!baseline.SequenceEqual(after)) throw new InvalidOperationException("Service-yard traversal differs from baseline.");
                OcclusionCullingBake.BakeDetroit();EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
                if(signature!=GameplaySignature()) throw new InvalidOperationException("Saved service-yard gameplay signature changed.");
            }
            AuditAssets();AuditServiceLods();AuditServiceFence();Inventory("after",ServiceOutput);
            CaptureService("after",true);if(final) CaptureService("after",false);
            report.Add($"PASS repeated application: {ServiceDetailCount()} attached detail renderers; {GameObject.Find(RootName).GetComponentsInChildren<MeshRenderer>().Length} spatial batches.");
            report.Add($"Visible triangles {VisibleTriangles():N0}; change since this pass {VisibleTriangles()-before:+#,0;-#,0;0}; lights unchanged {lights}.");
            report.Add("PASS collision and serialized gameplay preserved: "+signature);
            if(final) report.Add($"PASS occlusion bake and unchanged traversal baseline ({baseline.Length} existing validation failures).");
            File.WriteAllLines(ServiceOutput+(final?"/report.txt":"/preview-report.txt"),report);
            Debug.Log("[DetroitServiceYards] Complete: "+string.Join(" | ",report));
        }

        static int ServiceDetailCount()=>Object.FindObjectsByType<MeshRenderer>().Count(r=>IsServiceDetail(r.transform));

        static void AuditServiceFence()
        {
            var parts=Object.FindObjectsByType<Transform>().Where(t=>t.name==ServicePartPrefix).ToArray();
            if(parts.Length!=192) throw new InvalidOperationException("Expected 192 individually attached fence replacements, found "+parts.Length);
            foreach(var part in parts)
            {
                if(part.root.name!="05 Woodland buffer and security perimeter" || !part.parent || part.parent.GetComponent<MeshRenderer>().enabled)
                    throw new InvalidOperationException("Fence detail detached from its original perimeter owner.");
                foreach(var r in part.GetComponentsInChildren<MeshRenderer>())
                    if(r.bounds.size.x>1 || r.bounds.size.z>1) throw new InvalidOperationException("Fence piece too broad for raid gate clearing.");
                if(part.GetComponentsInChildren<Collider>(true).Length!=0 || part.GetComponentsInChildren<MonoBehaviour>(true).Length!=0)
                    throw new InvalidOperationException("Fence detail contains gameplay components.");
            }
        }

        static IEnumerable<LODGroup> ServiceGroups() => Object.FindObjectsByType<LODGroup>()
            .Where(g=>PathOf(g.transform).Contains("/Outdoor household story") && !g.name.StartsWith(ServicePrefix,StringComparison.Ordinal))
            .OrderBy(g=>PathOf(g.transform),StringComparer.Ordinal);

        static Bounds LocalBounds(Transform frame,IEnumerable<Renderer> renderers)
        {
            bool first=true; Bounds b=default;
            foreach(var r in renderers.Where(r=>r))
            {
                var f=r.GetComponent<MeshFilter>();if(!f || !f.sharedMesh) continue;
                var bb=f.sharedMesh.bounds;
                for(int i=0;i<8;i++)
                {
                    var p=frame.InverseTransformPoint(r.transform.TransformPoint(bb.center+Vector3.Scale(bb.extents,V((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1))));
                    if(first) {b=new Bounds(p,Vector3.zero);first=false;} else b.Encapsulate(p);
                }
            }
            return b;
        }

        static void CaptureService(string phase,bool inspection)
        {
            string dir=ServiceOutput+"/"+(inspection?"inspection-":"night-")+phase;Directory.CreateDirectory(dir);
            var go=new GameObject("Temporary Detroit service-yard review camera");var cam=go.AddComponent<Camera>();
            cam.fieldOfView=59;cam.nearClipPlane=.045f;cam.farClipPlane=300;cam.allowHDR=true;cam.useOcclusionCulling=false;
            cam.clearFlags=CameraClearFlags.Skybox;
            var data=go.AddComponent<UniversalAdditionalCameraData>();data.renderPostProcessing=true;data.antialiasing=AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            var mode=RenderSettings.ambientMode;var ambient=RenderSettings.ambientLight;bool fog=RenderSettings.fog;GameObject key=null;
            if(inspection)
            {
                RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=new Color(.34f,.36f,.40f);RenderSettings.fog=false;
                key=new GameObject("Temporary neutral service-yard inspection light");var light=key.AddComponent<Light>();
                light.type=LightType.Directional;light.intensity=.9f;light.shadows=LightShadows.Soft;key.transform.rotation=Quaternion.Euler(46,-34,0);
                var fill=new GameObject("Temporary camera inspection fill");fill.transform.SetParent(go.transform,false);
                var fillLight=fill.AddComponent<Light>();fillLight.type=LightType.Point;fillLight.intensity=1.1f;fillLight.range=6;fillLight.shadows=LightShadows.None;
            }
            var shots=new List<(string,Vector3,Vector3)> {
                ("01_workshop_yard",V(17,1.8f,-30),V(12,.85f,-35.0f)),
                ("02_garden_yard",V(-23,1.8f,25),V(-26,.6f,29)),
                ("03_rear_walk",V(9,1.8f,-41.5f),V(18,1.6f,-37)),
                ("04_south_perimeter",V(24,2.1f,-66),V(10,3,-71)),
                ("05_west_perimeter",V(-68,2,-14),V(-72,3,0)),
                ("06_west_trail_marker",V(-46,1.5f,1.3f),V(-49,.9f,2.8f)),
            };
            foreach(var pair in new[]{("air_compressor","07_compressor"),("workbench","08_workbench"),("tool_cabinet","09_tool_chest"),("floor_jack","10_floor_jack"),("tire_stack","11_tire_stack"),("utility_sink","12_utility_sink"),("laundry_basket","13_laundry_basket"),("ironing_board","14_ironing_board"),("garage_sign","15_garage_notice")})
            {
                var g=ServiceGroups().FirstOrDefault(g=>g.name.StartsWith(pair.Item1+" ",StringComparison.Ordinal));if(!g) continue;
                var lods=g.GetLODs();var b=LocalBounds(g.transform,lods[0].renderers);
                // Fix the shot to the original LOD footprint even when a new vise or fitting extends above it.
                if(File.Exists(ServiceLodFile))
                {
                    string id=GlobalObjectId.GetGlobalObjectIdSlow(g).ToString();
                    var original=JsonUtility.FromJson<LodRecordList>(File.ReadAllText(ServiceLodFile)).groups.FirstOrDefault(r=>r.group==id);
                    if(original!=null) b=LocalBounds(g.transform,original.levels[0].renderers.Select(Resolve<Renderer>));
                }
                float distance=Mathf.Max(1.0f,Mathf.Max(b.size.x,b.size.z)*1.25f);
                var from=b.center+V(b.size.x*.65f,Mathf.Max(.48f,b.size.y*.65f),distance);
                if(pair.Item1=="floor_jack") from=b.center+V(-.8f,.95f,-.95f);
                shots.Add((pair.Item2,g.transform.TransformPoint(from),g.transform.TransformPoint(b.center)));
                if(pair.Item1=="workbench")
                    shots.Add(("16_north_workshop_ensemble",g.transform.TransformPoint(b.center+V(1.8f,1.2f,3.3f)),g.transform.TransformPoint(b.center+V(0,.05f,0))));
            }
            try
            {
                foreach(var shot in shots) {cam.transform.position=shot.Item2;cam.transform.LookAt(shot.Item3);Render(cam,dir+"/"+shot.Item1+".png");}
            }
            finally
            {
                RenderSettings.ambientMode=mode;RenderSettings.ambientLight=ambient;RenderSettings.fog=fog;
                if(key) Object.DestroyImmediate(key);Object.DestroyImmediate(go);
            }
            Debug.Log("[DetroitServiceYards] Captured "+dir);
        }
    }
}
#endif
