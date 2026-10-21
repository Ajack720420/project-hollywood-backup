#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using ProjectHollywood.Interaction;

namespace ProjectHollywood.Editor
{
 public static partial class MansionInteriorRenovation
 {
  static Material detailStone,detailCeramic,detailSlate,detailBone,detailOak,detailBronze,detailMirror,detailGrout;
  static Material DetailMaterial(string label,string source,Color color,float bump,float smooth,bool clear=false)
  {
   string path=DetailRoot+"/Materials/"+label+".mat";var mat=AssetDatabase.LoadAssetAtPath<Material>(path);
   if(!mat){var original=AssetDatabase.LoadAssetAtPath<Material>(LuxuryRoot+"/Materials/"+source+".mat");if(!original)throw new InvalidOperationException(source);mat=new Material(original){name=label,enableInstancing=true};AssetDatabase.CreateAsset(mat,path);}
   mat.SetColor("_BaseColor",color);mat.SetFloat("_BumpScale",bump);mat.SetFloat("_Smoothness",smooth);if(clear)mat.SetTexture("_BaseMap",null);EditorUtility.SetDirty(mat);return mat;
  }
  static void DetailMaterials()
  {
   Directory.CreateDirectory(DetailRoot+"/Materials");Directory.CreateDirectory(DetailRoot+"/Reflections");AssetDatabase.Refresh();
   detailStone=DetailMaterial("Warm honed spa stone - Flint Porcelain001","Honed ivory stone - Flint Porcelain001",new Color(.76f,.72f,.65f),.11f,.38f,true);
   detailCeramic=DetailMaterial("Soft white ceramic - Flint Porcelain001","Honed ivory stone - Flint Porcelain001",new Color(.91f,.90f,.86f),.025f,.62f,true);
   detailSlate=DetailMaterial("Graphite tailored joinery - Flint Plaster001","Charcoal satin cabinetry - Flint Plaster001",new Color(.25f,.265f,.255f),.025f,.40f,true);
   detailBone=DetailMaterial("Warm ivory satin joinery - Flint Plaster001","Warm gallery plaster - Flint Plaster001",new Color(.80f,.77f,.70f),.025f,.46f,true);
   detailOak=DetailMaterial("Tailored oak door grain - generated and Flint Wood095","Smoked oak joinery - generated oak and Flint Wood095",new Color(.62f,.56f,.47f),.10f,.40f);
   detailBronze=AssetDatabase.LoadAssetAtPath<Material>(LuxuryRoot+"/Materials/Brushed champagne accents.mat");
   detailGrout=DetailMaterial("Quiet warm stone joints - Flint Plaster001","Charcoal satin cabinetry - Flint Plaster001",new Color(.30f,.29f,.265f),.03f,.25f,true);
   detailMirror=DetailMaterial("Spa reflective wall panels","Brushed champagne accents",new Color(.78f,.80f,.79f),0,.96f,true);
   detailMirror.SetFloat("_Metallic",1);detailMirror.SetTexture("_MetallicGlossMap",null);detailMirror.DisableKeyword("_METALLICSPECGLOSSMAP");detailMirror.SetTexture("_BumpMap",null);detailMirror.DisableKeyword("_NORMALMAP");
   luxeCeiling=AssetDatabase.LoadAssetAtPath<Material>(LuxuryRoot+"/Materials/Quiet ivory ceiling - Flint Plaster001.mat");
   luxeGlow=AssetDatabase.LoadAssetAtPath<Material>(LuxuryRoot+"/Materials/Warm architectural diffuser.mat");
   luxeFabric=AssetDatabase.LoadAssetAtPath<Material>(LuxuryRoot+"/Materials/Ivory tailored upholstery - Flint Fabric076.mat");
   luxeCharcoalFabric=AssetDatabase.LoadAssetAtPath<Material>(LuxuryRoot+"/Materials/Charcoal tailored upholstery - Flint Fabric076.mat");
  }
  static void PaintDetail(Transform root,Material material)
  {foreach(var r in root.GetComponentsInChildren<MeshRenderer>(true))r.sharedMaterials=r.sharedMaterials.Select(_=>material).ToArray();}
  static void HideDetailVisual(Transform root)
  {foreach(var r in root.GetComponentsInChildren<MeshRenderer>(true))r.enabled=false;}
  static void DetailSpa()
  {
   var floor=Original("StaticMeshComponent0_4950");floor.sharedMaterials=floor.sharedMaterials.Select(m=>m.name.StartsWith("Smoked oak")?detailStone:m).ToArray();
   for(int i=1;i<5;i++)
   {
    Box(detail,"Spa large-format floor joint",V(-52.0f+i*1.49f,UpperFloor+.0025f,25.325f),V(.003f,.001f,7.65f),detailGrout,false);
    Box(detail,"Spa large-format floor joint",V(-48.275f,UpperFloor+.0025f,21.5f+i*1.53f),V(7.45f,.001f,.003f),detailGrout,false);
   }
   var tub=Original("StaticMeshComponent0_5305");tub.sharedMaterials=tub.sharedMaterials.Select(m=>m.name.Contains("Marble")?detailStone:detailCeramic).ToArray();
   Original("StaticMeshComponent0_5328").sharedMaterial=detailCeramic;
   foreach(string id in new[]{"StaticMeshComponent0_5321","StaticMeshComponent0_5322"})Original(id).sharedMaterial=detailCeramic;
   // The old overhead kitchen unit belongs to this bathroom. Only its visual is retired.
   Original("StaticMeshComponent0_4816").enabled=false;
   var dividingWall=Original("StaticMeshComponent0_5196");dividingWall.sharedMaterials=dividingWall.sharedMaterials.Select(m=>m.name=="MI_Mansion_01"||m.name.StartsWith("Smoked oak")?AssetDatabase.LoadAssetAtPath<Material>(LuxuryRoot+"/Materials/Warm gallery plaster - Flint Plaster001.mat"):m).ToArray();
   Box(detail,"Spa floating vanity carcass",V(-44.99f,UpperFloor+.467f,24.05f),V(.77f,.45f,3.20f),detailSlate,true);
   Box(detail,"Spa honed vanity top",V(-45.00f,UpperFloor+.708f,24.05f),V(.82f,.032f,3.24f),detailStone,false);
   foreach(float z in new[]{22.86f,23.65f,24.45f,25.24f})
   {
    Box(detail,"Vanity flush drawer face",V(-45.387f,UpperFloor+.467f,z),V(.025f,.418f,.765f),detailOak,false);
    Box(detail,"Vanity recessed bronze pull",V(-45.405f,UpperFloor+.647f,z),V(.018f,.012f,.51f),detailBronze,false);
   }
   Box(detail,"Vanity concealed warm seam",V(-45.30f,UpperFloor+.247f,24.05f),V(.025f,.012f,3.10f),luxeGlow,false);
   foreach(float z in new[]{23.31f,24.75f})
   {
    Box(detail,"Spa slim bronze mirror frame",V(-44.595f,UpperFloor+2.275f,z),V(.065f,1.65f,1.22f),detailBronze,false);
    Box(detail,"Spa reflection panel",V(-44.634f,UpperFloor+2.275f,z),V(.015f,1.58f,1.15f),detailMirror,false);
   }
   foreach(float z in new[]{22.58f,24.03f,25.48f})
   {
    Box(detail,"Spa slender bronze sconce",V(-44.68f,UpperFloor+2.275f,z),V(.08f,.90f,.045f),detailBronze,false);
    Box(detail,"Spa opal sconce diffuser",V(-44.726f,UpperFloor+2.275f,z),V(.018f,.82f,.026f),luxeGlow,false);
   }
   var saved=luxury;luxury=detail;luxuryReport=new LuxuryReport();QuietCeiling("Spa bathroom",-52.0f,-44.55f,21.5f,29.15f,5.69f);luxury=saved;
   var bounce=detail.Find("Spa bathroom architectural ceiling").GetComponentInChildren<Light>();bounce.transform.localPosition=V(-48.25f,UpperFloor+2.55f,25.2f);bounce.intensity=1.25f;bounce.range=7;
   var light=LuxuryLight(detail,"Spa vanity soft wash",V(-46.15f,UpperFloor+2.65f,24.05f),1.30f,5);light.color=new Color(1,.91f,.79f);
   var down=LuxuryLight(detail,"Spa tub recessed pool",V(-48.1f,5.28f,27.4f),5,6,true);down.spotAngle=120;down.innerSpotAngle=85;
   Box(detail,"Spa tub wall honed slab",V(-48.05f,UpperFloor+1.90f,29.20f),V(4.0f,3.8f,.045f),detailStone,false);
   foreach(float x in new[]{-50.08f,-46.02f})Box(detail,"Spa slab bronze reveal",V(x,UpperFloor+1.90f,29.164f),V(.014f,3.8f,.014f),detailBronze,false);
  }
  static void DetailFlushDoors()
  {
   foreach(var door in mansion.GetComponentsInChildren<DoorInteractable>())
   foreach(var r in door.GetComponentsInChildren<MeshRenderer>().Where(r=>r.name.Contains("SM_Mansion_01_Int_Door_01")).ToArray())
   {
    var b=r.GetComponent<MeshFilter>().sharedMesh.bounds;var root=Group(r.transform,"Tailored flush interior door visual");r.enabled=false;
    Box(root,"Flush door shadow edge",b.center,V(.070f,b.size.y-.014f,b.size.z-.014f),detailSlate,false);
    Box(root,"Flush oak door face",b.center,V(.074f,b.size.y-.042f,b.size.z-.042f),detailOak,false,1.5f);
    foreach(float side in new[]{-1f,1f})
    {
     Box(root,"Door fine bronze inlay",V(b.center.x+side*.039f,b.center.y,b.max.z-.20f),V(.003f,b.size.y-.065f,.006f),detailBronze,false);
     Box(root,"Door bronze pull",V(b.center.x+side*.081f,b.min.y+1.15f,b.max.z-.14f),V(.022f,.36f,.022f),detailBronze,false);
     foreach(float y in new[]{1.015f,1.285f})Box(root,"Door pull stand-off",V(b.center.x+side*.056f,b.min.y+y,b.max.z-.14f),V(.050f,.018f,.018f),detailBronze,false);
    }
    foreach(var t in root.GetComponentsInChildren<Transform>(true))t.gameObject.isStatic=false;
   }
  }
  static void DetailBedside(string name,bool facesX)
  {
   var item=LuxuryObject(name);var b=FurnitureBounds(item);HideDetailVisual(item);
   Box(detail,name+" tailored drawer body",V(b.center.x,b.min.y+.465f,b.center.z),V(b.size.x-.035f,.50f,b.size.z-.035f),detailSlate,false);
   Box(detail,name+" honed stone cap",V(b.center.x,b.max.y-.016f,b.center.z),V(b.size.x,.032f,b.size.z),detailStone,false);
   float front=facesX?b.max.x+.002f:b.max.z+.002f;
   foreach(float y in new[]{b.min.y+.335f,b.min.y+.59f})
   {
    var p=V(facesX?front:b.center.x,y,facesX?b.center.z:front);
    Box(detail,name+" flush oak drawer",p,facesX?V(.018f,.235f,b.size.z-.05f):V(b.size.x-.05f,.235f,.018f),detailOak,false);
    p+=facesX?V(.012f,.06f,0):V(0,.06f,.012f);Box(detail,name+" bronze drawer pull",p,facesX?V(.02f,.012f,.29f):V(.29f,.012f,.02f),detailBronze,false);
   }
  }
  static void DetailGuestSuite()
  {
   var bed=LuxuryObject("Guest room bed");HideDetailVisual(bed);LoadCollection();dressing=detail;collectionReport=new CollectionReport();
   var replacement=Collected("Guest suite","Guest contemporary queen bed","DMH_Queen_Bed_V1",V(-39.05f,UpperFloor,6.98f),180).transform;
   var back=HeadboardPoint(replacement)-FurnitureBounds(replacement).center;back.y=0;replacement.rotation=Quaternion.AngleAxis(Vector3.SignedAngle(back,Vector3.back,Vector3.up),Vector3.up)*replacement.rotation;
   FitVisual(replacement,V(-39.05f,0,6.98f),UpperFloor+.005f,V(1.80f,1.24f,2.40f));
   foreach(var r in replacement.GetComponentsInChildren<MeshRenderer>())r.sharedMaterials=r.sharedMaterials.Select(m=>m.name=="DHI_linen"?luxeFabric:m.name=="DHI_navy"?luxeCharcoalFabric:detailOak).ToArray();
   var hull=bed.GetComponentsInChildren<BoxCollider>().Single();hull.transform.rotation=mansion.rotation;hull.transform.position=mansion.TransformPoint(V(-39.05f,UpperFloor+.39f,6.98f));var scale=bed.lossyScale;hull.transform.localScale=V(1/scale.x,1/scale.y,1/scale.z);hull.center=Vector3.zero;hull.size=V(1.72f,.78f,2.32f);
   var cabinet=LuxuryObject("Guest bedside cabinet");var lamp=LuxuryObject("Guest bedside lamp");foreach(var t in new[]{cabinet,lamp})t.position+=mansion.TransformVector(V(.30f,0,0));
   DetailBedside("Guest bedside cabinet",false);DetailBedside("Master bedside cabinet",true);
   Box(detail,"Guest tailored headboard shadow",V(-39.05f,UpperFloor+.72f,5.725f),V(2.40f,1.44f,.065f),detailSlate,false);
   for(int i=0;i<6;i++)Box(detail,"Guest upholstered headboard panel",V(-40.05f+i*.40f,UpperFloor+.72f,5.765f),V(.385f,1.40f,.045f),luxeFabric,false);
   foreach(var light in mansion.GetComponentsInChildren<Light>())if(light.name=="Master bedside lamp warm pool"||light.name=="Guest bedside lamp warm pool")light.intensity=.42f;
   foreach(string name in new[]{"Master suite dresser","Guest room dresser","Dining room serving sideboard"})
   {
    var item=LuxuryObject(name);var b=FurnitureBounds(item);
    foreach(var r in item.GetComponentsInChildren<MeshRenderer>())r.sharedMaterials=r.sharedMaterials.Select(m=>m.name.StartsWith("Smoked oak")?detailSlate:m).ToArray();
    Box(detail,name+" honed top",V(b.center.x,b.max.y-.012f,b.center.z),V(b.size.x,.024f,b.size.z),detailStone,false);
   }
  }
  static void DetailKitchen()
  {
   foreach(string id in new[]{"StaticMeshComponent0_4810","StaticMeshComponent0_4814"})
   {var r=Original(id);r.transform.position+=Vector3.down*.75f;r.sharedMaterials=r.sharedMaterials.Select(m=>m.name.Contains("satin cabinetry")?detailBone:m).ToArray();}
   Original("StaticMeshComponent0_4802").transform.position+=Vector3.down*.75f;
   var upper=Original("StaticMeshComponent0_4811");var ub=LocalBounds(upper,mansion);FitVisual(upper.transform,ub.center,ub.min.y,V(ub.size.x,1.10f,ub.size.z));upper.sharedMaterials=upper.sharedMaterials.Select(m=>m.name.Contains("satin cabinetry")?detailBone:m).ToArray();
   Box(detail,"Kitchen range honed backsplash",V(-31.68f,MainY+1.85f,45.55f),V(4.87f,1.50f,.045f),detailStone,false);
   Box(detail,"Kitchen preparation honed backsplash",V(-38.76f,MainY+1.85f,45.50f),V(2.52f,1.50f,.045f),detailStone,false);
   Box(detail,"Kitchen preparation bronze reveal",V(-38.76f,MainY+2.60f,45.465f),V(2.52f,.014f,.014f),detailBronze,false);
   foreach(var plan in new[]{V(-30.45f,MainY+2.64f,44.72f),V(-32.79f,MainY+2.64f,44.72f)})
   {
    Box(detail,"Kitchen under-cabinet linear diffuser",plan,V(2.20f,.018f,.035f),luxeGlow,false);
    var light=LuxuryLight(detail,"Kitchen under-cabinet task pool",plan-Vector3.up*.06f,1.6f,3.4f,true);light.spotAngle=120;light.innerSpotAngle=85;
   }
  }
  static void DetailReflection(string label,Vector3 position,Vector3 size)
  {
   var t=Group(detail,label);t.localPosition=position;var probe=t.gameObject.AddComponent<ReflectionProbe>();probe.mode=ReflectionProbeMode.Baked;probe.resolution=128;probe.size=size;probe.center=Vector3.zero;probe.boxProjection=true;probe.blendDistance=.5f;probe.intensity=.8f;probe.nearClipPlane=.10f;probe.farClipPlane=120;probe.clearFlags=ReflectionProbeClearFlags.Skybox;probe.cullingMask=~0;
   RebakeDetailReflection(probe);
  }
  static void RebakeDetailReflection(ReflectionProbe probe)
  {
   string path=DetailRoot+"/Reflections/"+probe.name.Replace(" ","_")+".exr";probe.mode=ReflectionProbeMode.Baked;
   if(!Lightmapping.BakeReflectionProbe(probe,path))throw new InvalidOperationException("Reflection capture failed: "+probe.name);
   AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);probe.customBakedTexture=AssetDatabase.LoadAssetAtPath<Cubemap>(path);probe.mode=ReflectionProbeMode.Custom;
   if(!probe.customBakedTexture)throw new InvalidOperationException("Missing reflection texture: "+path);
  }
 }
}
#endif
