#if UNITY_EDITOR
using System;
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
        public const string StaffOutput="Recordings/Detroit_StaffFacilities_2026-10-29";

        public static void FinishStaffFacilities()
        {
            EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            string signature=GameplaySignature(),signs=SignContent();int lights=Object.FindObjectsByType<Light>().Length;
            materials.Clear();models.Clear();
            foreach(var frame in StaffSources().Where(t=>t.name=="Break counter"||t.name=="Mop bucket and wringer"))
            {
                var sources=frame.GetComponentsInChildren<MeshRenderer>().Where(r=>r.GetComponent<MeshFilter>()&&!r.GetComponent<TextMesh>()).ToArray();
                var high=GetModel("Staff detailed "+frame.name,m=>{m.fittingBounds=LocalBounds(frame,sources);if(frame.name=="Break counter")StaffCounter(m,sources);else StaffMopBucket(m);});
                var group=GameObject.Find(RootName).GetComponentsInChildren<LODGroup>().Single(g=>g.name.StartsWith(StaffPrefix,StringComparison.Ordinal)&&g.name.EndsWith(frame.name,StringComparison.Ordinal));
                var near=group.GetLODs()[0].renderers;if(near.Length!=high.baked.Count)throw new InvalidOperationException("Staff material part arrangement changed.");
                for(int i=0;i<near.Length;i++)
                {
                    near[i].GetComponent<MeshFilter>().sharedMesh=high.baked[i].mesh;
                    near[i].sharedMaterial=frame.name=="Break counter"&&high.baked[i].material==Dark?StaffPolymer:high.baked[i].material;
                }
                group.RecalculateBounds();
            }
            report.Clear();AuditStaffFacilities();AuditInteriorDoorDetails(true);CheckProtected();
            AssetDatabase.SaveAssets();var scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene();EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
            OcclusionCullingBake.BakeDetroit();EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            AuditStaffFacilities();CheckProtected();Inventory("after",StaffOutput);CaptureStaffFacilities("after",true);CaptureStaffFacilities("after",false);CheckProtected();
            report.Add("PASS final caster supports, microwave feet and brewing nozzle saved; charcoal appliance finish preserves the original batch count. Saved gameplay, authored signs and lights unchanged; occlusion rebaked.");
            File.AppendAllLines(StaffOutput+"/report.txt",report);Debug.Log("[DetroitStaffFacilities] "+string.Join(" | ",report));
            void CheckProtected(){if(signature!=GameplaySignature()||signs!=SignContent()||lights!=Object.FindObjectsByType<Light>().Length)throw new InvalidOperationException("Staff finish changed protected source state.");}
        }

        [MenuItem("ProjectHollywood/Detroit/Improve staff break room and cleaning props")]
        public static void ImproveStaffFacilities()
        {
            Directory.CreateDirectory(StaffOutput);
            if(!File.Exists(StaffOutput+"/DetroitNeighborhood.before.unity"))File.Copy(ScenePath,StaffOutput+"/DetroitNeighborhood.before.unity");
            Expansion.ExpansionValidation.Run();string validation=Expansion.ExpansionBuilder.Report+"/validation.txt";
            File.Copy(validation,StaffOutput+"/validation-before.txt",true);var baseline=Failures(validation);
            if(!File.Exists(StaffOutput+"/before-renderers.tsv"))Inventory("before",StaffOutput);
            if(!Directory.Exists(StaffOutput+"/inspection-before"))CaptureStaffFacilities("before",true);
            string signature=GameplaySignature(),signs=SignContent(),trailer=TrailerSourceSignature(),lids=DumpsterLidSignature();int lights=Object.FindObjectsByType<Light>().Length;
            ApplyToOpenScene();long triangles=VisibleTriangles();int nodes=root.GetComponentsInChildren<MeshRenderer>().Length;
            CheckProtected();AuditStaffFacilities();
            ApplyToOpenScene();
            if(triangles!=VisibleTriangles()||nodes!=root.GetComponentsInChildren<MeshRenderer>().Length)throw new InvalidOperationException("Staff detail repeat accumulates or loses geometry.");
            CheckProtected();AuditAssets();AuditStaffFacilities();AuditInteriorDoorDetails(true);
            report.Add("PASS stable repeat: six staff facility detail groups, original distant appearances retained.");
            report.Add("PASS original collision, interaction/network components, signs, trailer, dumpster lids and authored lights preserved.");
            File.WriteAllLines(StaffOutput+"/generation-checkpoint.txt",report);
            AssetDatabase.SaveAssets();var scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene();EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
            Expansion.ExpansionValidation.Run();File.Copy(validation,StaffOutput+"/validation-after.txt",true);
            if(!baseline.SequenceEqual(Failures(validation)))throw new InvalidOperationException("Staff facility pass changed traversal findings.");
            OcclusionCullingBake.BakeDetroit();EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            CheckProtected();AuditAssets();AuditStaffFacilities();AuditInteriorDoorDetails(true);CheckProtected();
            Inventory("after",StaffOutput);CaptureStaffFacilities("after",true);CaptureStaffFacilities("after",false);CheckProtected();
            report.Add($"PASS saved/baked gameplay signature {signature}; all original interaction components and {lights} lights unchanged.");
            report.Add($"PASS completed occlusion bake; traversal findings unchanged ({baseline.Length} existing).");
            File.WriteAllLines(StaffOutput+"/report.txt",report);Debug.Log("[DetroitStaffFacilities] "+string.Join(" | ",report.TakeLast(10)));
            void CheckProtected()
            {
                if(signature!=GameplaySignature()||signs!=SignContent()||trailer!=TrailerSourceSignature()||lids!=DumpsterLidSignature()||lights!=Object.FindObjectsByType<Light>().Length)
                    throw new InvalidOperationException("Staff facility pass changed protected source state.");
            }
        }

        static void AuditStaffFacilities()
        {
            var groups=GameObject.Find(RootName).GetComponentsInChildren<LODGroup>().Where(g=>g.name.StartsWith(StaffPrefix,StringComparison.Ordinal)).ToArray();
            if(groups.Length!=6)throw new InvalidOperationException("Expected six staff detail groups.");
            long near=0,far=0;int renders=0;
            foreach(var group in groups)
            {
                var levels=group.GetLODs();
                if(levels.Length!=2||levels[1].screenRelativeTransitionHeight!=0||group.fadeMode!=LODFadeMode.None)throw new InvalidOperationException("Staff distant appearance missing.");
                if(group.GetComponentsInChildren<Collider>(true).Length>0||group.GetComponentsInChildren<MonoBehaviour>(true).Length>0||group.GetComponentsInChildren<Light>(true).Length>0)
                    throw new InvalidOperationException("Staff decoration contains gameplay components.");
                for(int level=0;level<2;level++)foreach(var r in levels[level].renderers)
                {
                    if(!r||!r.transform.IsChildOf(group.transform)||!r.enabled||!r.sharedMaterial||r.sharedMaterial.shader.name.Contains("InternalError"))throw new InvalidOperationException("Missing staff renderer or material.");
                    var mesh=r.GetComponent<MeshFilter>().sharedMesh;
                    if(!mesh||mesh.vertexCount==0)throw new InvalidOperationException("Missing staff mesh.");
                    foreach(var n in mesh.normals)if(!float.IsFinite(n.x)||!float.IsFinite(n.y)||!float.IsFinite(n.z)||n.sqrMagnitude<.25f)throw new InvalidOperationException("Invalid staff normal: "+mesh.name);
                    foreach(var p in mesh.vertices)if(!float.IsFinite(p.x)||!float.IsFinite(p.y)||!float.IsFinite(p.z))throw new InvalidOperationException("Invalid staff vertex.");
                    long triangles=0;for(int s=0;s<mesh.subMeshCount;s++)triangles+=(long)mesh.GetIndexCount(s)/3;
                    if(level==0){near+=triangles;renders++;}else far+=triangles;
                }
            }
            if(near>60000||far>6000||renders>40)throw new InvalidOperationException($"Staff budget exceeded: {near}/{far}/{renders}.");
            report.Add($"Staff facilities: six groups; {renders} near material batches; {near:N0} near / {far:N0} original distant triangles; approximately twelve-metre detail switch.");
        }

        static void CaptureStaffFacilities(string phase,bool inspection)
        {
            string dir=StaffOutput+"/"+(inspection?"inspection-":"night-")+phase;Directory.CreateDirectory(dir);
            var go=new GameObject("Temporary staff facilities review camera");var cam=go.AddComponent<Camera>();
            cam.fieldOfView=55;cam.nearClipPlane=.035f;cam.farClipPlane=120;cam.allowHDR=true;cam.useOcclusionCulling=false;
            var data=go.AddComponent<UniversalAdditionalCameraData>();data.renderPostProcessing=true;data.antialiasing=AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            var mode=RenderSettings.ambientMode;var ambient=RenderSettings.ambientLight;var probe=RenderSettings.ambientProbe;var sun=RenderSettings.sun;bool fog=RenderSettings.fog;GameObject key=null;
            if(inspection)
            {
                RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=new Color(.30f,.32f,.34f);RenderSettings.fog=false;
                var sh=new SphericalHarmonicsL2();sh.AddAmbientLight(new Color(.20f,.22f,.24f));RenderSettings.ambientProbe=sh;
                key=new GameObject("Temporary staff facilities key");var light=key.AddComponent<Light>();light.type=LightType.Directional;light.intensity=.9f;light.shadows=LightShadows.Soft;light.shadowBias=.02f;light.shadowNormalBias=.015f;RenderSettings.sun=light;
            }
            var groups=GameObject.Find(RootName).GetComponentsInChildren<LODGroup>().Where(g=>g.name.StartsWith(StaffPrefix,StringComparison.Ordinal)).ToArray();foreach(var g in groups)g.ForceLOD(0);
            var shots=new[]{
                ("01_break_counter","Break counter",V(.10f,1.50f,-1.90f),V(0,.78f,0)),
                ("02_appliances","Break counter",V(-.15f,1.40f,-.95f),V(-.20f,1.10f,-.02f)),
                ("03_coffee_and_mugs","Break counter",V(.68f,1.43f,-.70f),V(.44f,1.08f,-.04f)),
                ("04_mop_bucket","Mop bucket and wringer",V(-.65f,1.10f,1.05f),V(0,.48f,0)),
                ("05_hand_truck","Hand truck",V(.60f,.98f,1.20f),V(0,.61f,0)),
                ("06_extinguisher","Fire extinguisher",V(.18f,.15f,1.0f),V(0,.04f,.08f)),
                ("07_first_aid","First aid box",V(.18f,.12f,.85f),V(0,0,.06f)),
                ("08_time_clock","Time clock and card rack",V(.18f,.15f,1.15f),V(0,-.20f,.05f))};
            try
            {
                foreach(var shot in shots)
                {
                    var frame=StaffSources().Single(t=>t.name==shot.Item2);cam.transform.position=frame.TransformPoint(shot.Item3);cam.transform.LookAt(frame.TransformPoint(shot.Item4));
                    if(key)key.transform.rotation=cam.transform.rotation*Quaternion.Euler(20,-25,0);Render(cam,dir+"/"+shot.Item1+".png");
                }
                if(phase=="after"&&inspection)
                {
                    foreach(var g in groups)g.ForceLOD(1);var frame=StaffSources().Single(t=>t.name=="Break counter");
                    cam.transform.position=frame.TransformPoint(shots[0].Item3);cam.transform.LookAt(frame.TransformPoint(shots[0].Item4));if(key)key.transform.rotation=cam.transform.rotation*Quaternion.Euler(20,-25,0);
                    Render(cam,dir+"/09_original_distant_counter.png");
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
