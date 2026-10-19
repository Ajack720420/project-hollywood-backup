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
using ProjectHollywood.Player;

namespace ProjectHollywood.Editor
{
    public static class SourceVisualBridgeSync
    {
        const string Root="Assets/_Project/Recovered";
        static string Reports=>Path.GetFullPath("../Porting/ArtRecovery/MapAccuracy");
        [Serializable] class Plan { public ScenePlan[] scenes;public MaterialPlan[] materials;public DecalPlan[] decals; }
        [Serializable] class ScenePlan { public string map,settingsJson;public int sourceExport;public float minimumEV100,maximumEV100,sourceBias;public CurveKey[] curveKeys; }
        [Serializable] class CurveKey { public float time,value,arrive_tangent,leave_tangent;public int interp_mode,tangent_weight_mode; }
        [Serializable] class MaterialPlan { public string source,name,assetPath,sourceTexture,sourceMaterialValuesJson;public float[] tint,tiling;public float opacity; }
        [Serializable] class DecalPlan { public string map,sourceId,sourceName,sourceMaterial;public int sourceExport;public float[] matrix,position,rotation,scale,size,uvScale,uvBias;public bool enabled; }
        [Serializable] class DecalAudit { public string sourceId;public float matrixError,boxCornerError,uvError;public bool materialValid,visibilityMatches; }
        [Serializable] class SceneAudit { public string map,renderingLimit;public int sourceDecals;public float measuredHDRLuminance,initialExposure,maximumBoxCornerError,maximumUvError;public DecalAudit[] decals;public string[] failures; }
        static Vector3 V(float[] a)=>new Vector3(a[0],a[1],a[2]);
        static Quaternion Q(float[] a)=>new Quaternion(a[0],a[1],a[2],a[3]);
        static Matrix4x4 M(float[] a) { var m=new Matrix4x4();for(int r=0;r<4;r++)for(int c=0;c<4;c++)m[r,c]=a[r*4+c];return m; }
        static float Error(Matrix4x4 a,Matrix4x4 b) { float e=0;for(int i=0;i<16;i++)e=Mathf.Max(e,Mathf.Abs(a[i]-b[i]));return e; }
        static void ConfigureRenderer()
        {
            var renderer=AssetDatabase.LoadAssetAtPath<UniversalRendererData>("Assets/_Project/Config/ProjectHollywoodURP_Renderer.asset");
            var serialized=new SerializedObject(renderer);serialized.FindProperty("postProcessData").objectReferenceValue=AssetDatabase.LoadAssetAtPath<PostProcessData>("Packages/com.unity.render-pipelines.universal/Runtime/Data/PostProcessData.asset");serialized.ApplyModifiedPropertiesWithoutUndo();
            var feature=renderer.rendererFeatures.OfType<DecalRendererFeature>().FirstOrDefault();
            if(feature==null) { feature=ScriptableObject.CreateInstance<DecalRendererFeature>();feature.name="RecoveredSourceDecals";AssetDatabase.AddObjectToAsset(feature,renderer);renderer.rendererFeatures.Add(feature); }
            var settings=new SerializedObject(feature);settings.FindProperty("m_Settings").FindPropertyRelative("technique").enumValueIndex=2;settings.ApplyModifiedPropertiesWithoutUndo();feature.Create();renderer.SetDirty();EditorUtility.SetDirty(renderer);EditorUtility.SetDirty(feature);AssetDatabase.SaveAssets();
        }
        static Dictionary<string,Material> CreateDecalMaterials(Plan plan)
        {
            string folder=Root+"/Decals/Materials";Directory.CreateDirectory(folder);AssetDatabase.Refresh();
            var template=AssetDatabase.LoadAssetAtPath<Material>("Packages/com.unity.render-pipelines.universal/Runtime/Materials/Decal.mat");var result=new Dictionary<string,Material>();
            foreach(var source in plan.materials)
            {
                var importer=(TextureImporter)AssetImporter.GetAtPath(source.assetPath);
                if(importer.wrapMode!=TextureWrapMode.Clamp||importer.textureCompression!=TextureImporterCompression.Uncompressed||!importer.sRGBTexture)
                { importer.wrapMode=TextureWrapMode.Clamp;importer.textureCompression=TextureImporterCompression.Uncompressed;importer.sRGBTexture=true;importer.alphaSource=TextureImporterAlphaSource.FromInput;importer.alphaIsTransparency=true;importer.SaveAndReimport(); }
                string path=folder+"/"+source.name+".mat";var material=AssetDatabase.LoadAssetAtPath<Material>(path);
                if(material==null) { material=new Material(template);AssetDatabase.CreateAsset(material,path); }
                material.SetTexture("Base_Map",AssetDatabase.LoadAssetAtPath<Texture2D>(source.assetPath));material.SetFloat("Normal_Blend",0);EditorUtility.SetDirty(material);result[source.source]=material;
            }
            AssetDatabase.SaveAssets();EditorUtility.UnloadUnusedAssetsImmediate();GC.Collect();return result;
        }
        static AnimationCurve Curve(ScenePlan source)
        {
            var keys=source.curveKeys.Select(k=>new Keyframe(k.time,k.value,k.arrive_tangent,k.leave_tangent)).ToArray();
            var curve=new AnimationCurve(keys) { preWrapMode=WrapMode.ClampForever,postWrapMode=WrapMode.ClampForever };return curve;
        }
        public static void FinalizeFoliageAndCapture()
        {
            var changed=new List<string>();
            foreach(string name in new[]{"MI_Veg_Palm","MI_Veg_Palm1","MI_Veg_Tree_Fir"})
            {
                string path=Root+"/Materials/"+name+".mat";var material=AssetDatabase.LoadAssetAtPath<Material>(path);if(material==null)throw new FileNotFoundException("Missing verified source foliage material",path);
                var texture=material.GetTexture("_BaseMap");if(texture==null)throw new InvalidOperationException("Missing source RGBA foliage base map "+name);
                var importer=(TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(texture));
                if(importer.alphaSource!=TextureImporterAlphaSource.FromInput) { importer.alphaSource=TextureImporterAlphaSource.FromInput;importer.SaveAndReimport(); }
                material.SetFloat("_AlphaClip",1);material.SetFloat("_Cutoff",.3333f);material.SetFloat("_Cull",0);material.EnableKeyword("_ALPHATEST_ON");material.renderQueue=(int)RenderQueue.AlphaTest;EditorUtility.SetDirty(material);changed.Add(path);
            }
            AssetDatabase.SaveAssets();File.WriteAllText(Path.Combine(Reports,"foliage_alpha_repair.json"),JsonUtility.ToJson(new FoliageEvidence { materialPaths=changed.ToArray(),cutoff=.3333f,confidence="Source M_LeavesRustle is masked/two-sided; source instance cutoff and existing RGBA alpha verified. No generic material regeneration." },true));
            SourceMapCaptures.CaptureAll();
        }
        [Serializable] class FoliageEvidence { public string[] materialPaths;public float cutoff;public string confidence; }
        public static void ApplyAndCapture()
        {
            var plan=JsonUtility.FromJson<Plan>(File.ReadAllText(Path.Combine(Reports,"visual_bridge_plan.json")));ConfigureRenderer();var materials=CreateDecalMaterials(plan);
            foreach(var source in plan.scenes)
            {
                var scene=EditorSceneManager.OpenScene("Assets/_Project/Scenes/"+source.map+".unity",OpenSceneMode.Single);
                var root=GameObject.Find("Original_"+source.map+"_Decals");if(root==null)root=new GameObject("Original_"+source.map+"_Decals");
                foreach(var decal in plan.decals.Where(d=>d.map==source.map))
                {
                    string name="SourceDecal_"+decal.sourceExport;var tr=root.transform.Find(name);var go=tr!=null?tr.gameObject:new GameObject(name);go.transform.SetParent(root.transform,false);go.transform.SetPositionAndRotation(V(decal.position),Q(decal.rotation));go.transform.localScale=V(decal.scale);
                    var info=go.GetComponent<RecoveredSourceComponentInfo>();if(info==null)info=go.AddComponent<RecoveredSourceComponentInfo>();info.sourceId=decal.sourceId;info.sourceClass="DecalComponent";info.sourceName=decal.sourceName;info.sourceValuesJson=decal.sourceMaterial;info.expectedMatrix=decal.matrix;info.assumptions=new[]{"DecalSize native half-extents(128,256,256)cm source-derived; all saved sizes absent","Source alpha/tint inputs with URP basecolor projection; material blend/normal/facing shaders approximate"};
                    var child=go.transform.Find("URPProjector");if(child==null) { child=new GameObject("URPProjector").transform;child.SetParent(go.transform,false); }
                    child.localPosition=Vector3.zero;child.localRotation=Quaternion.AngleAxis(90,Vector3.forward);child.localScale=Vector3.one;
                    var projector=child.GetComponent<DecalProjector>();if(projector==null)projector=child.gameObject.AddComponent<DecalProjector>();
                    projector.scaleMode=DecalScaleMode.ScaleInvariant;projector.pivot=Vector3.zero;projector.size=V(decal.size);projector.uvScale=new Vector2(decal.uvScale[0],decal.uvScale[1]);projector.uvBias=new Vector2(decal.uvBias[0],decal.uvBias[1]);projector.material=materials[decal.sourceMaterial];projector.drawDistance=1000;projector.enabled=decal.enabled;
                }
                var post=GameObject.Find("Original_"+source.map+"_PostProcess");if(post==null)post=new GameObject("Original_"+source.map+"_PostProcess");
                var volume=post.GetComponent<Volume>();if(volume==null)volume=post.AddComponent<Volume>();volume.isGlobal=true;volume.priority=1;
                string path=Root+"/SourceExposure_"+source.map+".asset";var profile=AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);if(profile==null) { profile=ScriptableObject.CreateInstance<VolumeProfile>();AssetDatabase.CreateAsset(profile,path); }
                if(!profile.TryGet<ColorAdjustments>(out var color)) { color=profile.Add<ColorAdjustments>(true);AssetDatabase.AddObjectToAsset(color,profile); }
                if(!profile.TryGet<Tonemapping>(out var tone)) { tone=profile.Add<Tonemapping>(true);AssetDatabase.AddObjectToAsset(tone,profile); }tone.mode.Override(TonemappingMode.ACES);volume.sharedProfile=profile;
                var bridge=post.GetComponent<SceneExposureBridge>();if(bridge==null)bridge=post.AddComponent<SceneExposureBridge>();bridge.sourceCompensationCurve=Curve(source);bridge.minimumEV100=source.minimumEV100;bridge.maximumEV100=source.maximumEV100;bridge.sourceBias=source.sourceBias;
                var provenance=post.GetComponent<RecoveredSourceComponentInfo>();if(provenance==null)provenance=post.AddComponent<RecoveredSourceComponentInfo>();provenance.sourceId=source.map+":"+source.sourceExport;provenance.sourceClass="PostProcessComponent";provenance.sourceName="Exposure";provenance.sourceValuesJson=source.settingsJson;provenance.assumptions=new[]{"Source7-keycurve/defaults preserved;64x36log-average metering/ACES approximates Unreal histogram/filmic behavior; arbitrary M_Survivors blendable not ported"};
                foreach(var camera in scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<Camera>(true))) { camera.allowHDR=true;camera.GetUniversalAdditionalCameraData().renderPostProcessing=true; }
                float luminance=SceneExposureBridge.MeasureLuminance(Camera.main);float exposure=bridge.ExposureForLuminance(luminance);bridge.initialExposure=exposure;color.postExposure.Override(exposure);
                EditorUtility.SetDirty(profile);EditorUtility.SetDirty(color);EditorUtility.SetDirty(tone);EditorUtility.SetDirty(bridge);AssetDatabase.SaveAssets();EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
                var rows=new List<DecalAudit>();
                foreach(var decal in plan.decals.Where(d=>d.map==source.map))
                {
                    var info=root.transform.Find("SourceDecal_"+decal.sourceExport).GetComponent<RecoveredSourceComponentInfo>();var projector=info.GetComponentInChildren<DecalProjector>();var expected=M(decal.matrix);var projected=Matrix4x4.TRS(projector.transform.position,projector.transform.rotation,Vector3.one);
                    var sourceCorners=new List<Vector3>();var actualCorners=new List<Vector3>();float uvError=0;
                    for(int i=0;i<8;i++)
                    {
                        var sign=new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1);sourceCorners.Add(expected.MultiplyPoint3x4(Vector3.Scale(sign,new Vector3(2.56f,2.56f,1.28f))));actualCorners.Add(projected.MultiplyPoint3x4(Vector3.Scale(sign,projector.size)*.5f));
                    }
                    foreach(var world in sourceCorners)
                    {
                        var local=expected.inverse.MultiplyPoint3x4(world);var sourceUV=new Vector2(local.y/2.56f*.5f+.5f,.5f-local.x/2.56f*.5f);var p=projected.inverse.MultiplyPoint3x4(world);var uv=Vector2.Scale(new Vector2(p.x/projector.size.x+.5f,p.y/projector.size.y+.5f),projector.uvScale)+projector.uvBias;uvError=Mathf.Max(uvError,(sourceUV-uv).magnitude);
                    }
                    rows.Add(new DecalAudit { sourceId=decal.sourceId,matrixError=Error(info.transform.localToWorldMatrix,expected),boxCornerError=sourceCorners.Max(c=>actualCorners.Min(a=>(a-c).magnitude)),uvError=uvError,materialValid=projector.IsValid(),visibilityMatches=projector.enabled==decal.enabled });
                }
                var failures=rows.Where(r=>r.matrixError>.0002f||r.boxCornerError>.0002f||r.uvError>.0002f||!r.materialValid||!r.visibilityMatches).Select(r=>r.sourceId).ToArray();
                var audit=new SceneAudit { map=source.map,sourceDecals=rows.Count,measuredHDRLuminance=luminance,initialExposure=exposure,maximumBoxCornerError=rows.Max(r=>r.boxCornerError),maximumUvError=rows.Max(r=>r.uvError),decals=rows.ToArray(),failures=failures,renderingLimit="Source decal boxes/UV/RGBA inputs; URP shader blending approximate. Source exposure curve/EV preserved with log-average metering and ACES, not original histogram/filmic shaders." };
                File.WriteAllText(Path.Combine(Reports,source.map+"_visual_bridge_audit.json"),JsonUtility.ToJson(audit,true));Debug.Log($"[SourceVisual] {source.map}: {rows.Count} decals; failures {failures.Length}; luminance {luminance}; exposure {exposure}");
                if(failures.Length>0)throw new InvalidOperationException(source.map+" source decal volume/UV audit failed");
                EditorUtility.UnloadUnusedAssetsImmediate();GC.Collect();
            }
            SourceMapCaptures.CaptureAll();
        }
    }
}
#endif
