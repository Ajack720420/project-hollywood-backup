#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using ProjectHollywood.Config;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;

namespace ProjectHollywood.Editor.NeighborhoodArt
{
    public static class GrassOptimizationReview
    {
        public const string Output="Recordings/Detroit_GrassMobile_2026-10-29";
        [Serializable] sealed class Inventory
        {public int renderers,meshes,readableMeshes;public long vertices,triangles,gpuBytes,cpuMeshBytesEstimate;}
        [Serializable] sealed class ViewCost {public string view;public int draws;public long triangles;}
        [Serializable] sealed class Tier
        {public string name;public float nearMetres,fadeStartMetres,cullMetres;public ViewCost[] estimatedGrassGeometry;}
        [Serializable] sealed class Report
        {
            public string sceneSHA256,gameplaySignature,measurement;
            public bool sourceSceneUnchanged,gameplayUnchanged,packedMeshesValidated,qualitySwitchesValidated,shadersPassed;
            public Inventory desktopBefore,mobileBuild;public GrassMobileBuildProcessor.ProcessingStats processing;
            public Tier[] tiers;
        }
        static readonly (string name,Vector3 eye,Vector3 target)[] Shots={
            ("01_driveway",new Vector3(-21.8f,1.65f,16),new Vector3(-23.3f,.10f,20.4f)),
            ("02_blades_close",new Vector3(-21.2f,.40f,16.4f),new Vector3(-21,.10f,17.4f)),
            ("03_backyard_overview",new Vector3(-20,12,15),new Vector3(-28,0,26)),
            ("04_street",new Vector3(-24,1.7f,-2.5f),new Vector3(10,1,0)),
            ("05_woodland",new Vector3(54,1.5f,50),new Vector3(61,1,56)),
        };

        [MenuItem("ProjectHollywood/Detroit/Verify grass mobile optimization")]
        public static void Run()
        {
            Directory.CreateDirectory(Output);string scenePath=DetroitVisualPolish.ScenePath;
            if(!File.Exists(Output+"/DetroitNeighborhood.before.unity")) File.Copy(scenePath,Output+"/DetroitNeighborhood.before.unity");
            string hash=Hash(scenePath);var scene=EditorSceneManager.OpenScene(scenePath,OpenSceneMode.Single);
            string signature=DetroitVisualPolish.GameplaySignature();var report=new Report{sceneSHA256=hash,gameplaySignature=signature,
                measurement="Mesh/vertex-buffer counts and conservative frustum + native LOD geometry estimates at 60 degrees and lodBias 1; no occlusion. Editor D3D11 captures. These are not Android GPU timings or device FPS."};
            float bias=QualitySettings.lodBias;var originals=new Dictionary<Material,Material>();var tiers=new List<Tier>();
            try
            {
                QualitySettings.lodBias=1;report.desktopBefore=Count(scene);
                tiers.Add(Measure(scene,"before",false,1));
                GrassMobileBuildProcessor.PrepareMaterials();report.processing=GrassMobileBuildProcessor.Process(scene);
                report.mobileBuild=Count(scene);report.gameplayUnchanged=signature==DetroitVisualPolish.GameplaySignature();
                if(!report.gameplayUnchanged) throw new InvalidOperationException("Mobile grass changed gameplay or collision.");
                foreach(var root in scene.GetRootGameObjects()) foreach(var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
                {
                    var source=renderer.sharedMaterial;if(!source||!source.HasProperty("_GrassFadeEnd")) continue;
                    if(!originals.TryGetValue(source,out var copy)) originals[source]=copy=new Material(source);
                    renderer.sharedMaterial=copy;
                }
                foreach(var mesh in PatchMeshes(scene))
                    if(mesh.isReadable||mesh.vertexBufferCount!=1||mesh.GetVertexBufferStride(0)!=20||mesh.HasVertexAttribute(VertexAttribute.Normal))
                        throw new InvalidOperationException("Mobile grass retained a CPU copy or unpacked attributes: "+mesh.name);
                report.packedMeshesValidated=true;
                foreach(int tier in new[]{0,1,2})
                {
                    foreach(var material in originals.Values) GrassQualityController.ConfigureMaterial(material,tier);
                    tiers.Add(Measure(scene,"android_"+new[]{"low","medium","high"}[tier],true,tier));
                }
                // Quality changes and FOV/bias changes must be reversible, rather than losing a
                // near renderer or accidentally disabling distance culling after a settings change.
                foreach(var group in PatchGroups(scene))
                {
                    foreach(int tier in new[]{0,2,1,0})
                    {
                        GrassQualityController.Configure(group,true,tier,90,2);
                        var levels=group.GetLODs();
                        if(levels.Length!=1||levels.Any(l=>l.renderers.Length==0)||group.fadeMode!=LODFadeMode.None)
                            throw new InvalidOperationException("Mobile grass LOD quality switch failed: "+group.name);
                    }
                }
                report.qualitySwitchesValidated=true;
                var shader=Shader.Find("ProjectHollywood/Mobile Lawn Blades");
                var errors=ShaderUtil.GetShaderMessages(shader).Where(m=>m.severity==UnityEditor.Rendering.ShaderCompilerMessageSeverity.Error).ToArray();
                if(errors.Length>0) throw new InvalidOperationException(string.Join("\n",errors.Select(e=>e.message)));
                report.shadersPassed=true;
            }
            finally
            {
                foreach(var material in originals.Values) if(material) Object.DestroyImmediate(material);
                // Build processing is exercised only in this unsaved scene. No packed mesh, stripped
                // LOD or preview material is ever written into the desktop source scene.
                EditorSceneManager.OpenScene(scenePath,OpenSceneMode.Single);QualitySettings.lodBias=bias;
            }
            report.sourceSceneUnchanged=Hash(scenePath)==hash;if(!report.sourceSceneUnchanged) throw new InvalidOperationException("Preview wrote the source scene.");
            report.tiers=tiers.ToArray();File.WriteAllText(Output+"/report.json",JsonUtility.ToJson(report,true));
            Debug.Log($"[GrassOptimization] PASS: source scene and gameplay unchanged; GPU mesh bytes {report.desktopBefore.gpuBytes:N0} -> {report.mobileBuild.gpuBytes:N0}; packed, unreadable mobile meshes; Low/Medium/High and FOV/bias switches verified.");
        }

        static string Hash(string path){using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-","").ToLowerInvariant();}
        static LODGroup[] PatchGroups(Scene scene)=>scene.GetRootGameObjects().SelectMany(r=>r.GetComponentsInChildren<LODGroup>(true)).Where(g=>GrassQualityController.IsPatch(g.name)).ToArray();
        static MeshRenderer[] PatchRenderers(Scene scene)=>scene.GetRootGameObjects().SelectMany(r=>r.GetComponentsInChildren<MeshRenderer>(true))
            .Where(r=>r.enabled&&(r.name.StartsWith("Grass patch ",StringComparison.Ordinal)||r.GetComponentInParent<LODGroup>() is LODGroup group&&GrassQualityController.IsPatch(group.name))).ToArray();
        static Mesh[] PatchMeshes(Scene scene)=>PatchRenderers(scene).Select(r=>r.GetComponent<MeshFilter>().sharedMesh).Where(m=>m).Distinct().ToArray();
        static Inventory Count(Scene scene)
        {
            var renderers=PatchRenderers(scene);var meshes=PatchMeshes(scene);var result=new Inventory{renderers=renderers.Length,meshes=meshes.Length};
            foreach(var mesh in meshes)
            {
                result.vertices+=mesh.vertexCount;long bytes=0;
                for(int stream=0;stream<mesh.vertexBufferCount;stream++) bytes+=(long)mesh.vertexCount*mesh.GetVertexBufferStride(stream);
                for(int sub=0;sub<mesh.subMeshCount;sub++) {result.triangles+=(long)mesh.GetIndexCount(sub)/3;bytes+=(long)mesh.GetIndexCount(sub)*(mesh.indexFormat==IndexFormat.UInt16?2:4);}
                result.gpuBytes+=bytes;if(mesh.isReadable){result.readableMeshes++;result.cpuMeshBytesEstimate+=bytes;}
            }
            return result;
        }
        static Tier Measure(Scene scene,string name,bool mobile,int tier)
        {
            if(name!="before") foreach(var group in PatchGroups(scene)) GrassQualityController.Configure(group,mobile,tier,60,1);
            var profile=GrassQualityRules.Profile(mobile,tier);var result=new Tier{name=name,nearMetres=profile.near,fadeStartMetres=profile.fade,cullMetres=profile.distance};
            string folder=Output+"/"+name;Directory.CreateDirectory(folder);
            var go=new GameObject("Temporary grass optimization camera");var cam=go.AddComponent<Camera>();cam.fieldOfView=60;cam.nearClipPlane=.035f;cam.farClipPlane=300;cam.aspect=16f/9;
            cam.allowHDR=true;cam.useOcclusionCulling=false;cam.clearFlags=CameraClearFlags.Skybox;
            var data=go.AddComponent<UniversalAdditionalCameraData>();data.renderPostProcessing=true;data.antialiasing=AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            var ambient=RenderSettings.ambientLight;var mode=RenderSettings.ambientMode;bool fog=RenderSettings.fog;
            var key=new GameObject("Temporary grass inspection light");var light=key.AddComponent<Light>();light.type=LightType.Directional;light.intensity=.9f;light.shadows=LightShadows.Soft;key.transform.rotation=Quaternion.Euler(46,-34,0);
            RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=new Color(.34f,.36f,.40f);RenderSettings.fog=false;
            var views=new List<ViewCost>();
            try
            {
                foreach(var shot in Shots)
                {
                    cam.transform.position=shot.eye;cam.transform.LookAt(shot.target);
                    var planes=GeometryUtility.CalculateFrustumPlanes(cam);var selected=new HashSet<Renderer>();
                    foreach(var renderer in PatchRenderers(scene)) if(!renderer.GetComponentInParent<LODGroup>()) selected.Add(renderer);
                    foreach(var group in PatchGroups(scene))
                    {
                        float distance=Vector3.Distance(cam.transform.position,group.transform.TransformPoint(group.localReferencePoint));
                        float size=group.size/(2*Mathf.Max(.001f,distance)*Mathf.Tan(cam.fieldOfView*Mathf.Deg2Rad*.5f));
                        foreach(var level in group.GetLODs()) if(size>=level.screenRelativeTransitionHeight) {foreach(var r in level.renderers) if(r) selected.Add(r);break;}
                    }
                    var view=new ViewCost{view=shot.name};
                    foreach(var renderer in selected.OfType<MeshRenderer>())
                    {
                        if(!renderer.enabled||!GeometryUtility.TestPlanesAABB(planes,renderer.bounds)) continue;
                        var mesh=renderer.GetComponent<MeshFilter>().sharedMesh;view.draws++;
                        for(int sub=0;sub<mesh.subMeshCount;sub++) view.triangles+=(long)mesh.GetIndexCount(sub)/3;
                    }
                    views.Add(view);DetroitVisualPolish.Render(cam,folder+"/"+shot.name+".png");
                }
            }
            finally {Object.DestroyImmediate(go);Object.DestroyImmediate(key);RenderSettings.ambientMode=mode;RenderSettings.ambientLight=ambient;RenderSettings.fog=fog;}
            result.estimatedGrassGeometry=views.ToArray();return result;
        }
    }
}
#endif
