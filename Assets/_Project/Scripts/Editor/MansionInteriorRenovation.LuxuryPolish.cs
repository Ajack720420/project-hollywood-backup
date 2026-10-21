#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProjectHollywood.Editor
{
 public static partial class MansionInteriorRenovation
 {
  public static void PolishLuxuryLightingAndProportions()
  {
   OpenPolish();MainFinishes();luxury=mansion.Find(LuxuryName);
   foreach(var r in mansion.GetComponentsInChildren<MeshRenderer>(true))
    if(r.name=="Walnut panel backing"||r.name=="Opal glass pendant")r.enabled=false;
   // A small local indirect term belongs only to the new interior finishes. The
   // exterior sky, ambient settings and materials remain authored for night play.
   foreach(var entry in new[]{("Warm gallery plaster - Flint Plaster001",.060f),("Quiet ivory ceiling - Flint Plaster001",.040f),("Honed ivory stone - Flint Porcelain001",.025f)})
   {
    var mat=AssetDatabase.LoadAssetAtPath<Material>(LuxuryRoot+"/Materials/"+entry.Item1+".mat");
    mat.EnableKeyword("_EMISSION");mat.SetColor("_EmissionColor",new Color(1,.91f,.75f)*entry.Item2);mat.globalIlluminationFlags=MaterialGlobalIlluminationFlags.BakedEmissive;EditorUtility.SetDirty(mat);
   }
   var art=AssetDatabase.LoadAssetAtPath<Material>(LuxuryRoot+"/Materials/Grand Gesture original generated canvas.mat");art.EnableKeyword("_EMISSION");art.SetTexture("_EmissionMap",art.GetTexture("_BaseMap"));art.SetColor("_EmissionColor",Color.white*.16f);art.globalIlluminationFlags=MaterialGlobalIlluminationFlags.BakedEmissive;EditorUtility.SetDirty(art);
   foreach(var light in mansion.GetComponentsInChildren<Light>())
   {
    if(light.transform.IsChildOf(luxury)||light.type!=LightType.Point)continue;var p=mansion.InverseTransformPoint(light.transform.position);
    if(p.x>-22&&p.x<-11&&p.z>28&&p.z<38&&p.y<1){light.intensity=Mathf.Min(light.intensity,.7f);light.range=Mathf.Min(light.range,6.5f);}
   }
   foreach(var light in luxury.GetComponentsInChildren<Light>())
   {
    if(light.name=="Concealed ceiling bounce")
    {
     var surface=light.transform.parent.GetComponentsInChildren<MeshRenderer>().Single(r=>r.name=="Quiet plaster ceiling");var b=LocalBounds(surface,mansion);
     var p=b.center;p.y=b.min.y-1.72f;light.transform.localPosition=p;light.intensity=Mathf.Min(b.size.x,b.size.z)<4?.38f:1.20f;light.range=9;
     if(Mathf.Max(b.size.x,b.size.z)>12)
     {
      light.intensity=.65f;
      foreach(float side in new[]{-1f,1f})
      {
       string label=side<0?"Soft indirect room fill A":"Soft indirect room fill B";var child=light.transform.parent.Find(label);Light fill;
       if(child)fill=child.GetComponent<Light>();else fill=LuxuryLight(light.transform.parent,label,Vector3.zero,1.05f,8.5f);
       var offset=b.size.x>b.size.z?V(side*b.size.x*.24f,0,0):V(0,0,side*b.size.z*.24f);fill.transform.localPosition=p+offset;fill.intensity=1.05f;fill.range=8.5f;
      }
     }
    }
    if(light.name=="Pendant warm pool"){light.intensity=4.8f;light.spotAngle=135;light.innerSpotAngle=105;}
    if(light.name=="Headboard indirect warmth"){light.transform.localPosition=V(-49.7f,UpperFloor+2.7f,17.05f);light.intensity=.60f;light.range=5.5f;}
    if(light.name=="Living canvas picture wash")
    {light.transform.localPosition=V(-55.3f,MainY+3.65f,14.4f);light.transform.LookAt(mansion.TransformPoint(V(-55.3f,MainY+2.2f,18.35f)));light.intensity=2.5f;light.range=6;light.spotAngle=130;light.innerSpotAngle=95;}
   }
   var console=LuxuryObject("Living room media console");FitVisual(console,V(-48.5f,0,8.65f),MainY+.005f,V(3.6f,.68f,.55f));
   foreach(var hull in console.GetComponentsInChildren<Transform>().Where(t=>t.name=="Furniture collision"))
   {
    var bounds=ProjectHollywood.Editor.Expansion.ExpansionKit.RenderBounds(console.gameObject);hull.rotation=Quaternion.identity;hull.position=bounds.center;var scale=console.lossyScale;hull.localScale=V(1/scale.x,1/scale.y,1/scale.z);hull.GetComponent<BoxCollider>().size=bounds.size-V(.08f,.05f,.08f);
   }
   var tv=LuxuryObject("Living room television");tv.localScale*=3.25f/FurnitureBounds(tv).size.x;var tb=FurnitureBounds(tv);tv.position+=mansion.TransformVector(V(-48.5f-tb.center.x,MainY+.688f-tb.min.y,8.65f-tb.center.z));
   foreach(string name in new[]{"Dining end chair west","Dining end chair east"})
   {var chair=LuxuryObject(name);var point=FurnitureBounds(chair).center;chair.localScale*=1.07f/FurnitureBounds(chair).size.y;RetainedChair(chair,point,V(-52.5f,MainY,25.3f));}
   Physics.SyncTransforms();var scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene();EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);AssetDatabase.SaveAssets();
   File.WriteAllText(LuxuryOutput+"/lighting_refinement.json",JsonUtility.ToJson(new LuxuryLightingResult{savedLights=luxury.GetComponentsInChildren<Light>().Length,mediaWidth=FurnitureBounds(tv).size.x,mediaConsoleWidth=FurnitureBounds(console).size.x},true));
   ValidateLuxuryCurrent(false);CaptureLuxuryInteriors();
  }
  [Serializable]class LuxuryLightingResult{public int savedLights;public float mediaWidth,mediaConsoleWidth;}
 }
}
#endif
