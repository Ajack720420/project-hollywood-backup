#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectHollywood.Editor
{
 public static partial class MansionInteriorRenovation
 {
  public static void RefineLuxuryDetails()
  {
   OpenPolish();DetailMaterials();detail=mansion.Find(DetailName);
   if(!detail.Find("Shared-wall acoustic depth refined"))
   {
    foreach(var r in mansion.GetComponentsInChildren<MeshRenderer>(true).Where(r=>r.name=="Studio walnut acoustic frame"||r.name=="Studio fabric acoustic absorber"))r.transform.position+=mansion.TransformVector(V(.15f,0,0));
    Group(detail,"Shared-wall acoustic depth refined");
   }
   foreach(Transform t in detail)
   {
    if(t.name=="Guest upholstered headboard panel")t.localPosition=V(t.localPosition.x,t.localPosition.y,5.95f);
    if(t.name=="Guest tailored headboard shadow")t.localPosition=V(t.localPosition.x,t.localPosition.y,5.91f);
   }
   detailOak.SetColor("_BaseColor",new Color(.85f,.78f,.66f));detailOak.EnableKeyword("_EMISSION");detailOak.SetTexture("_EmissionMap",detailOak.GetTexture("_BaseMap"));detailOak.SetColor("_EmissionColor",new Color(.07f,.063f,.050f));detailOak.globalIlluminationFlags=MaterialGlobalIlluminationFlags.BakedEmissive;EditorUtility.SetDirty(detailOak);
   foreach(var light in detail.GetComponentsInChildren<Light>().Where(l=>l.name=="Kitchen under-cabinet task pool"))
   {
    var p=mansion.InverseTransformPoint(light.transform.position);p.z=43.65f;light.transform.position=mansion.TransformPoint(p);light.transform.LookAt(mansion.TransformPoint(V(p.x,MainY+1.15f,45.1f)));light.intensity=.95f;light.range=4;
   }
   var hoodMat=DetailMaterial("Kitchen brushed graphite hood","Charcoal satin cabinetry - Flint Plaster001",new Color(.32f,.335f,.33f),.025f,.32f,true);hoodMat.SetFloat("_Metallic",.25f);EditorUtility.SetDirty(hoodMat);
   var hood=Original("StaticMeshComponent0_4802");hood.sharedMaterials=hood.sharedMaterials.Select(m=>m.name.Contains("champagne")?hoodMat:m).ToArray();
   foreach(var probe in detail.GetComponentsInChildren<ReflectionProbe>())RebakeDetailReflection(probe);
   var scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene();EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);AssetDatabase.SaveAssets();
   // Reload before checking: a transient bakedTexture is insufficient for the
   // scoped scene merge; both room captures must survive as explicit assets.
   OpenPolish();detail=mansion.Find(DetailName);var probes=detail.GetComponentsInChildren<ReflectionProbe>();
   bool pbr=new[]{detailStone,detailCeramic,detailSlate,detailBone,detailOak}.All(m=>m&&m.shader.name=="Universal Render Pipeline/Lit"&&m.GetTexture("_BumpMap"));
   bool reflections=probes.Length==2&&probes.All(p=>p.mode==ReflectionProbeMode.Custom&&p.customBakedTexture is Cubemap&&p.customBakedTexture.width==128);
   File.WriteAllText(DetailOutput+"/detail_finish_validation.json",JsonUtility.ToJson(new DetailFinishResult{passed=pbr&&reflections,pbrMapsRetained=pbr,persistentLocalReflections=reflections,reflectionCount=probes.Length},true));
   if(!pbr||!reflections)throw new InvalidOperationException("Detail material or reflection resource did not survive reload.");
   CaptureLuxuryDetails();Debug.Log("[MansionLuxuryDetail] Wall bleed, headboard placement, task lighting and persistent reflections refined.");
  }
  [Serializable]class DetailFinishResult{public bool passed,pbrMapsRetained,persistentLocalReflections;public int reflectionCount;}
  public static void FinishDetailReflectivePanels()
  {
   OpenPolish();detail=mansion.Find(DetailName);var probe=detail.GetComponentsInChildren<ReflectionProbe>().Single(p=>p.name=="Spa local reflection");
   var mat=AssetDatabase.LoadAssetAtPath<Material>(DetailRoot+"/Materials/Spa reflective wall panels.mat");
   var shader=AssetDatabase.LoadAssetAtPath<Shader>(DetailRoot+"/Shaders/CapturedInteriorReflection.shader");if(!shader||ShaderUtil.ShaderHasError(shader))throw new InvalidOperationException("Captured room shader failed to compile.");
   mat.shader=shader;mat.SetTexture("_EnvironmentCube",probe.customBakedTexture);mat.SetVector("_EnvironmentCube_HDR",probe.textureHDRDecodeValues);mat.SetVector("_ProbePosition",probe.transform.position);mat.SetVector("_ProbeBoxMin",probe.bounds.min);mat.SetVector("_ProbeBoxMax",probe.bounds.max);mat.SetColor("_ReflectionTint",new Color(.94f,.95f,.94f));mat.SetFloat("_ReflectionStrength",1.20f);mat.SetFloat("_ReflectionBlur",.5f);EditorUtility.SetDirty(mat);AssetDatabase.SaveAssets();
   CaptureLuxuryDetails();Debug.Log("[MansionLuxuryDetail] Captured reflective panels rendered directly from their persisted room cubemap.");
  }
 }
}
#endif
