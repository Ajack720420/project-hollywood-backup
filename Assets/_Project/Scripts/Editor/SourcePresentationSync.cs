#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using ProjectHollywood.Player;

namespace ProjectHollywood.Editor
{
    public static class SourcePresentationSync
    {
        static string Reports=>Path.GetFullPath("../Porting/ArtRecovery/MapAccuracy");
        [Serializable] class Data { public string map;public Lamp[] lights;public View[] cameras; }
        [Serializable] class Lamp
        {
            public string source_id,source_name,source_class,source_values_json;
            public int source_export;
            public float[] matrix,world_position,world_rotation_quat,world_scale,color;
            public float source_intensity,render_intensity,intensity_factor,range_m,inner_angle,outer_angle,temperature;
            public bool use_temperature,enabled;
            public string[] assumptions;
        }
        [Serializable] class View
        {
            public string source_id,source_name;public int source_export;
            public float[] matrix,world_position,world_rotation_quat,world_scale;
            public float horizontal_fov,source_aspect;public bool constrain_aspect;public string[] assumptions;
        }
        [Serializable] class Result
        {
            public string map,lightingLimit;
            public int lights,cameras,enabledLights;
            public float maxMatrixError,maxIntensityError,maxRangeError;
            public string[] disabledLegacyLights,failures;
        }
        static Vector3 V(float[] a)=>new Vector3(a[0],a[1],a[2]);
        static Quaternion Q(float[] a)=>new Quaternion(a[0],a[1],a[2],a[3]);
        static Matrix4x4 M(float[] a) { var m=new Matrix4x4();for(int r=0;r<4;r++)for(int c=0;c<4;c++)m[r,c]=a[r*4+c];return m; }
        static float Error(Matrix4x4 a,Matrix4x4 b) { float e=0;for(int i=0;i<16;i++)e=Mathf.Max(e,Mathf.Abs(a[i]-b[i]));return e; }
        public static void Apply()
        {
            // MainMenu is the club stage now (MainMenuStageBuilder), with no source lighting left to sync.
            foreach(string name in new[]{"Mansion"})
            {
                var data=JsonUtility.FromJson<Data>(File.ReadAllText(Path.Combine(Reports,name+"_presentation.staged.json")));
                var scene=EditorSceneManager.OpenScene("Assets/_Project/Scenes/"+name+".unity",OpenSceneMode.Single);
                var root=GameObject.Find("Original_"+name+"_Lighting");if(root==null)root=new GameObject("Original_"+name+"_Lighting");
                var disabled=new List<string>();
                foreach(var light in scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<Light>(true)))
                {
                    if(light.GetComponent<RecoveredSourceComponentInfo>()!=null)continue;
                    light.enabled=false;disabled.Add(light.name);
                }
                foreach(var source in data.lights)
                {
                    string objectName="SourceLight_"+source.source_export+"_"+source.source_name;var child=root.transform.Find(objectName);var go=child!=null?child.gameObject:new GameObject(objectName);
                    go.transform.SetParent(root.transform,false);go.transform.SetPositionAndRotation(V(source.world_position),Q(source.world_rotation_quat));go.transform.localScale=V(source.world_scale);
                    var light=go.GetComponent<Light>();if(light==null)light=go.AddComponent<Light>();
                    light.type=source.source_class=="DirectionalLightComponent"?LightType.Directional:source.source_class=="SpotLightComponent"?LightType.Spot:LightType.Point;
                    light.lightUnit=light.type==LightType.Directional?LightUnit.Lux:LightUnit.Candela;
                    light.color=new Color(source.color[0],source.color[1],source.color[2],source.color[3]);light.intensity=source.render_intensity;
                    light.range=source.range_m;light.spotAngle=Mathf.Clamp(source.outer_angle,1,179);light.innerSpotAngle=source.inner_angle;
                    light.useColorTemperature=source.use_temperature;light.colorTemperature=source.temperature;
                    // Source static lights were baked in Unreal; no equivalent
                    // baked maps were supplied to this Unity renderer.
                    light.shadows=LightShadows.None;light.lightmapBakeType=LightmapBakeType.Realtime;light.enabled=source.enabled;
                    var info=go.GetComponent<RecoveredSourceComponentInfo>();if(info==null)info=go.AddComponent<RecoveredSourceComponentInfo>();
                    info.sourceId=source.source_id;info.sourceClass=source.source_class;info.sourceName=source.source_name;info.sourceValuesJson=source.source_values_json;info.expectedMatrix=source.matrix;info.assumptions=source.assumptions;
                }
                foreach(var source in data.cameras)
                {
                    var camera=Camera.main;camera.transform.SetPositionAndRotation(V(source.world_position),Q(source.world_rotation_quat));camera.transform.localScale=V(source.world_scale);
                    camera.fieldOfView=Camera.HorizontalToVerticalFieldOfView(source.horizontal_fov,source.source_aspect);
                    var info=camera.GetComponent<RecoveredSourceComponentInfo>();if(info==null)info=camera.gameObject.AddComponent<RecoveredSourceComponentInfo>();
                    info.sourceId=source.source_id;info.sourceClass="CameraComponent";info.sourceName=source.source_name;info.expectedMatrix=source.matrix;info.assumptions=source.assumptions;
                    info.sourceValuesJson="{\"horizontalFieldOfView\":"+source.horizontal_fov+",\"aspectRatio\":"+source.source_aspect+",\"constrainAspect\":"+source.constrain_aspect.ToString().ToLowerInvariant()+"}";
                }
                EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);scene=EditorSceneManager.OpenScene(scene.path,OpenSceneMode.Single);
                var saved=scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<RecoveredSourceComponentInfo>(true)).ToDictionary(i=>i.sourceId);
                var result=new Result { map=name,lights=data.lights.Length,cameras=data.cameras.Length,disabledLegacyLights=disabled.ToArray(),lightingLimit="Source placements/serialized values; inferred native defaults and physical unit conversion documented per component. Realtime shadowless translation; original baked lightmaps, sky, exposure, indirect lighting and render algorithms remain partial." };
                var failures=new List<string>();
                foreach(var source in data.lights)
                {
                    var info=saved[source.source_id];var light=info.GetComponent<Light>();float error=Error(info.transform.localToWorldMatrix,M(source.matrix));result.maxMatrixError=Mathf.Max(result.maxMatrixError,error);
                    result.maxIntensityError=Mathf.Max(result.maxIntensityError,Mathf.Abs(light.intensity-source.render_intensity));result.maxRangeError=Mathf.Max(result.maxRangeError,Mathf.Abs(light.range-source.range_m));
                    if(light.enabled)result.enabledLights++;
                    bool coneMatches=light.type!=LightType.Spot||(Mathf.Abs(light.spotAngle-source.outer_angle)<.001f&&Mathf.Abs(light.innerSpotAngle-source.inner_angle)<.001f);
                    var expectedColor=new Color(source.color[0],source.color[1],source.color[2],source.color[3]);
                    if(error>.0002f||light.enabled!=source.enabled||Mathf.Abs(light.intensity-source.render_intensity)>.0001f||!coneMatches||(light.color-expectedColor).maxColorComponent>.0001f||light.useColorTemperature!=source.use_temperature)failures.Add(source.source_id);
                }
                foreach(var source in data.cameras) { float error=Error(saved[source.source_id].transform.localToWorldMatrix,M(source.matrix));result.maxMatrixError=Mathf.Max(result.maxMatrixError,error);if(error>.0002f)failures.Add(source.source_id); }
                result.failures=failures.ToArray();File.WriteAllText(Path.Combine(Reports,name+"_presentation_audit.json"),JsonUtility.ToJson(result,true));
                Debug.Log($"[SourcePresentation] {name}: {result.lights} source lights, {result.cameras} source cameras, {failures.Count} numeric failures.");
                if(failures.Count>0)throw new InvalidOperationException(name+" presentation source-value audit failed");
                EditorUtility.UnloadUnusedAssetsImmediate();GC.Collect();
            }
        }
    }
}
#endif
