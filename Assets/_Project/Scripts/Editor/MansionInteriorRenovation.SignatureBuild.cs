#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using ProjectHollywood.Interaction;

namespace ProjectHollywood.Editor
{
 public static partial class MansionInteriorRenovation
 {
  static Material signatureStone,signatureOak,signatureSatin,signatureLinen,signatureGlow,signaturePaint,signatureBronze;
  [Serializable]class SignatureChangeReport{public int treadInlays,integratedRiserLights,tailoredTables,fittedHideFronts;public List<string> changes=new List<string>();}
  static SignatureChangeReport signatureChanges;
  static Material SignatureMaterial(string name,string source,Color color,float smooth,float emission=0)
  {
   string path=SignatureRoot+"/Materials/"+name+".mat";var mat=AssetDatabase.LoadAssetAtPath<Material>(path);
   if(!mat){var original=AssetDatabase.LoadAssetAtPath<Material>(source);if(!original)throw new InvalidOperationException(source);mat=new Material(original){name=name,enableInstancing=true};AssetDatabase.CreateAsset(mat,path);}
   mat.SetColor("_BaseColor",color);mat.SetFloat("_Smoothness",smooth);mat.SetFloat("_BumpScale",.10f);
   if(emission>0){mat.EnableKeyword("_EMISSION");mat.SetColor("_EmissionColor",color*emission);mat.globalIlluminationFlags=MaterialGlobalIlluminationFlags.BakedEmissive;}
   EditorUtility.SetDirty(mat);return mat;
  }
  static void SignatureMaterials()
  {
   Directory.CreateDirectory(SignatureRoot+"/Materials");Directory.CreateDirectory(SignatureRoot+"/Meshes");AssetDatabase.Refresh();
   signatureStone=SignatureMaterial("Honed warm limestone - Flint Porcelain001",DetailRoot+"/Materials/Warm honed spa stone - Flint Porcelain001.mat",new Color(.72f,.69f,.62f),.38f,.04f);
   signatureOak=SignatureMaterial("Tailored warm oak - generated and Flint Wood095",LuxuryRoot+"/Materials/Smoked oak joinery - generated oak and Flint Wood095.mat",new Color(.82f,.73f,.60f),.40f,.025f);signatureOak.SetTexture("_EmissionMap",signatureOak.GetTexture("_BaseMap"));
   signatureSatin=SignatureMaterial("Graphite fitted joinery - Flint Plaster001",DetailRoot+"/Materials/Graphite tailored joinery - Flint Plaster001.mat",new Color(.26f,.28f,.275f),.38f);
   signatureLinen=SignatureMaterial("Warm ivory folded fabric - Flint Fabric076",LuxuryRoot+"/Materials/Ivory tailored upholstery - Flint Fabric076.mat",new Color(.80f,.77f,.69f),.3f);
   signatureGlow=SignatureMaterial("Soft concealed warm light",LuxuryRoot+"/Materials/Warm architectural diffuser.mat",new Color(.85f,.70f,.46f),.2f,.70f);
   signaturePaint=AssetDatabase.LoadAssetAtPath<Material>(LuxuryRoot+"/Materials/Warm gallery plaster - Flint Plaster001.mat");signatureBronze=AssetDatabase.LoadAssetAtPath<Material>(LuxuryRoot+"/Materials/Brushed champagne accents.mat");
  }
  static Mesh RoundedSignatureTop(float width,float depth,float height,float radius)
  {
   string name=$"RoundedTop_{width:F3}_{depth:F3}_{height:F3}";string path=SignatureRoot+"/Meshes/"+name+".asset";var existing=AssetDatabase.LoadAssetAtPath<Mesh>(path);if(existing)return existing;
   const int cornerSteps=8,count=36;var outline=new Vector3[count];int at=0;radius=Mathf.Min(radius,Mathf.Min(width,depth)*.42f);
   for(int corner=0;corner<4;corner++)for(int step=0;step<=cornerSteps;step++)
   {
    float angle=(corner*90f+step*90f/cornerSteps)*Mathf.Deg2Rad;float cx=corner==0||corner==3?width/2-radius:-width/2+radius;float cz=corner<2?depth/2-radius:-depth/2+radius;
    outline[at++]=V(cx+Mathf.Cos(angle)*radius,0,cz+Mathf.Sin(angle)*radius);
   }
   var vertices=new List<Vector3>();var uv=new List<Vector2>();var triangles=new List<int>();
   for(int ring=0;ring<4;ring++)foreach(var p in outline){vertices.Add(p+Vector3.up*(ring%2==0?-height/2:height/2));uv.Add(new Vector2(p.x+.5f,p.z+.5f));}
   int bottomCenter=vertices.Count;vertices.Add(Vector3.down*height/2);uv.Add(Vector2.one*.5f);int topCenter=vertices.Count;vertices.Add(Vector3.up*height/2);uv.Add(Vector2.one*.5f);
   for(int i=0;i<count;i++){int next=(i+1)%count;triangles.AddRange(new[]{i,count+i,next,next,count+i,count+next,bottomCenter,count*2+i,count*2+next,topCenter,count*3+next,count*3+i});}
   var mesh=new Mesh{name=name};mesh.SetVertices(vertices);mesh.SetUVs(0,uv);mesh.SetTriangles(triangles,0);mesh.RecalculateNormals();mesh.RecalculateTangents();mesh.RecalculateBounds();AssetDatabase.CreateAsset(mesh,path);return mesh;
  }
  static Transform SignatureTop(Transform parent,string label,Vector3 center,float width,float depth,float height,Material material)
  {var t=Group(parent,label);t.localPosition=center;t.gameObject.AddComponent<MeshFilter>().sharedMesh=RoundedSignatureTop(width,depth,height,.12f);t.gameObject.AddComponent<MeshRenderer>().sharedMaterial=material;t.gameObject.isStatic=true;return t;}
  static void SignatureStairHall()
  {
   foreach(string id in new[]{"StaticMeshComponent0_5073","StaticMeshComponent0_5075"})
   {
    var r=Original(id);var mats=r.sharedMaterials;mats[0]=signatureSatin;r.sharedMaterials=mats;var planes=SignatureTreads(r);
    for(int i=0;i<planes.Count;i++)
    {
     var p=planes[i];bool ascendingPositive=id.EndsWith("5073");float x=ascendingPositive?p.min.x+.027f:p.max.x-.027f;float z=(p.min.z+p.max.z)/2;
     Box(signature,"Stair recessed champagne nosing",V(x,p.y+.0015f,z),V(.018f,.003f,p.max.z-p.min.z-.22f),signatureBronze,false);signatureChanges.treadInlays++;
     if(i%3==1){x=ascendingPositive?p.min.x-.0005f:p.max.x+.0005f;Box(signature,"Stair concealed riser diffuser",V(x,p.y-.055f,z),V(.003f,.012f,1.65f),signatureGlow,false);signatureChanges.integratedRiserLights++;}
    }
   }
   foreach(string id in new[]{"StaticMeshComponent0_5107","StaticMeshComponent0_5108","StaticMeshComponent0_5109","StaticMeshComponent0_5110"})
   {var r=Original(id);r.sharedMaterials=r.sharedMaterials.Select(m=>m.name=="MI_Trim_Metal_Beams"?signaturePaint:m.name=="MI_Chrome"?signatureBronze:m).ToArray();}
   var previous=luxury;luxury=signature;luxuryReport=new LuxuryReport();luxeCeiling=AssetDatabase.LoadAssetAtPath<Material>(LuxuryRoot+"/Materials/Quiet ivory ceiling - Flint Plaster001.mat");luxeGlow=signatureGlow;
   QuietCeiling("Stair hall",-36.3f,-28.4f,21.35f,29.15f,5.69f);luxury=previous;
   var cove=signature.Find("Stair hall architectural ceiling").GetComponentInChildren<Light>();cove.transform.localPosition=V(-32.3f,3.9f,25.25f);cove.intensity=.95f;cove.range=7;
   var fixture=Group(signature,"Stair hall graduated halo cluster");
   for(int i=0;i<3;i++)
   {
    float y=4.85f-i*.63f,x=-30.45f+i*.14f,z=25.2f+i*.14f,w=1.55f-i*.31f;
    Oval(fixture,"Graduated bronze stair halo",V(x,y,z),w,w*.68f,signatureBronze,.025f);Oval(fixture,"Graduated soft halo diffuser",V(x,y-.021f,z),w-.055f,w*.68f-.055f,signatureGlow,.01f);
    Box(fixture,"Fine stair halo suspension",V(x,(y+5.62f)/2,z),V(.009f,5.62f-y,.009f),signatureBronze,false);
   }
   LuxuryLight(signature,"Upper stair landing warm pool",V(-34.6f,4.9f,27.7f),5,8,true);
   LuxuryLight(signature,"Lower stair tread soft fill",V(-34.5f,-.1f,22.7f),.75f,5);
   signatureChanges.changes.Add("Stairs: 28 bronze nosings and sparse integrated riser seams follow the actual tread mesh; heavy marble-pattern trim becomes plaster and graphite, with a graduated halo fixture and lighter ceiling.");
  }
  static void SignatureWalkIn()
  {
   var master=mansion.Find(MansionClosetsName).GetComponentsInChildren<HidingSpotInteractable>().Single(s=>s.spotDisplayName=="Master walk-in closet");var bay=master.GetComponentsInChildren<Transform>().Single(t=>t.name=="Recessed smoked oak storage bay");
   foreach(var r in bay.GetComponentsInChildren<MeshRenderer>())if(r.sharedMaterial.name.StartsWith("Smoked oak"))r.sharedMaterial=r.name=="Oak cabinet backing"?signatureSatin:signatureOak;
   foreach(var light in mansion.GetComponentsInChildren<Light>().Where(l=>l.name=="Wardrobe integrated warm lighting"))
   {light.type=LightType.Spot;light.transform.localRotation=Quaternion.Euler(90,0,0);light.intensity=.55f;light.range=3.4f;light.spotAngle=145;light.innerSpotAngle=115;}
   foreach(var t in bay.GetComponentsInChildren<Transform>().Where(t=>t.name=="Folded linen"))t.localPosition=V(t.localPosition.x,2.40f,-.02f);
   var extension=Group(bay,"Fitted wardrobe upper storage and drawers");
   Box(extension,"Wardrobe full-height upper carcass",V(0,3.51f,0),V(3.90f,1.22f,.48f),signatureSatin,false);
   for(int i=0;i<3;i++)
   {
    float x=-1.30f+i*1.30f;Box(extension,"Wardrobe flush upper door",V(x,3.51f,.249f),V(1.28f,1.20f,.018f),signatureOak,false);
    Box(extension,"Wardrobe upper recessed pull",V(x,2.99f,.263f),V(.48f,.012f,.012f),signatureBronze,false);
    foreach(float y in new[]{.27f,.65f}){Box(extension,"Wardrobe tailored lower drawer",V(x,y,.249f),V(1.28f,.35f,.018f),signatureOak,false);Box(extension,"Wardrobe lower recessed pull",V(x,y+.115f,.263f),V(.54f,.01f,.012f),signatureBronze,false);}
   }
   foreach(float x in new[]{-1.88f,1.88f})Box(extension,"Wardrobe vertical concealed seam",V(x,1.57f,.213f),V(.008f,1.39f,.008f),signatureGlow,false);
   var shelf=work.Find("Dressing shelf");var b=FurnitureBounds(shelf);foreach(var r in shelf.GetComponentsInChildren<MeshRenderer>(true))r.enabled=false;
   var cabinet=Group(signature,"Walk-in fitted folded-linen cabinet");float h=4.12f,back=b.min.x+.025f,front=b.max.x-.045f,z=b.center.z,width=b.size.z-.14f;
   Box(cabinet,"Folded-linen full-height backing",V(back,UpperFloor+h/2,z),V(.03f,h,width),signatureSatin,false);
   foreach(float end in new[]{z-width/2,z+width/2})Box(cabinet,"Folded-linen full-height return",V((back+front)/2,UpperFloor+h/2,end),V(front-back,h,.028f),signatureOak,false);
   foreach(float y in new[]{.12f,.70f,1.45f,2.20f,2.95f,4.10f})Box(cabinet,"Folded-linen fitted shelf",V((back+front)/2,UpperFloor+y,z),V(front-back,.026f,width),signatureOak,false);
   foreach(float level in new[]{.82f,1.57f,2.32f})foreach(float offset in new[]{-.59f,.10f,.59f})
    Box(cabinet,"Folded-linen stacked fabric",V((back+front)/2+.015f,UpperFloor+level,z+offset),V((front-back)*.80f,.13f,.42f),signatureLinen,false,.45f);
   Box(cabinet,"Folded-linen flush upper cabinet",V(front,UpperFloor+3.52f,z),V(.022f,1.12f,width-.035f),signatureOak,false);
   Box(cabinet,"Folded-linen concealed shelf seam",V(front-.025f,UpperFloor+2.92f,z),V(.01f,.008f,width-.08f),signatureGlow,false);
   var console=work.Find("Dressing console");var cb=FurnitureBounds(console);foreach(var r in console.GetComponentsInChildren<MeshRenderer>())r.enabled=false;
   Box(signature,"Dressing console tailored body",V(cb.center.x,UpperFloor+.44f,cb.center.z),V(cb.size.x-.02f,.62f,cb.size.z-.02f),signatureSatin,false);
   SignatureTop(signature,"Dressing console honed top",V(cb.center.x,cb.max.y-.018f,cb.center.z),cb.size.x,cb.size.z,.036f,signatureStone);
   signatureChanges.changes.Add("Walk-in: wardrobe joinery continues to the ceiling with flush upper storage and drawers; the old bookcase becomes matching folded-linen cabinetry. Existing access, pocket doors, chair, rug and telephone remain.");
  }
  static void SignatureHiddenFronts()
  {
   var hides=UnityEngine.Object.FindObjectsByType<HidingSpotInteractable>(FindObjectsInactive.Include).Where(s=>s.spotDisplayName.StartsWith("Mansion")&&!s.accessVolume).ToArray();
   foreach(var spot in hides)
   {
    foreach(var r in spot.GetComponentsInChildren<MeshRenderer>(true))if(r.name.StartsWith("Armoire"))r.enabled=false;
    var facade=Group(spot.transform,"Full-height fitted hiding front");float floor=mansion.InverseTransformPoint(spot.transform.position).y;float top=(floor>0?5.54f:.61f)-floor;
    Box(facade,"Fitted hiding full-height carcass",V(0,top/2,0),V(1.36f,top,.66f),signatureSatin,false);
    for(int side=-1;side<=1;side+=2)
    {
     Box(facade,"Fitted hiding flush oak face",V(side*.337f,1.34f,.339f),V(.660f,2.64f,.016f),signatureOak,false);
     Box(facade,"Fitted hiding recessed bronze pull",V(side*.050f,1.27f,.352f),V(.012f,.32f,.006f),signatureBronze,false);
     Box(facade,"Fitted hiding flush upper panel",V(side*.337f,(2.69f+top)/2,.339f),V(.660f,top-2.71f,.016f),signatureSatin,false);
    }
    Box(facade,"Fitted hiding ceiling scribe",V(0,top-.012f,0),V(1.40f,.024f,.68f),signaturePaint,false);
    foreach(var t in facade.GetComponentsInChildren<Transform>(true))t.gameObject.isStatic=false;
    signatureChanges.fittedHideFronts++;
   }
   signatureChanges.changes.Add("The four legacy hiding-unit visuals lose their ornate crowns and raised panels, gaining full-height fitted fronts; their existing interaction scripts, volumes, entry points and physical carcasses remain.");
  }
  static void SignatureTable(Transform item,string label)
  {
   var b=FurnitureBounds(item);foreach(var r in item.GetComponentsInChildren<MeshRenderer>(true))r.enabled=false;
   float height=b.size.y;var group=Group(signature,label+" tailored table");
   SignatureTop(group,"Honed rounded table surface",V(b.center.x,b.max.y-.021f,b.center.z),b.size.x,b.size.z,.042f,signatureStone);
   SignatureTop(group,"Bronze table shadow reveal",V(b.center.x,b.max.y-.047f,b.center.z),b.size.x-.035f,b.size.z-.035f,.008f,signatureBronze);
   Box(group,"Tailored table recessed pedestal",V(b.center.x,b.min.y+(height-.060f)/2,b.center.z),V(b.size.x*.55f,height-.060f,b.size.z*.55f),signatureSatin,false);
   signatureChanges.tailoredTables++;
  }
  static void SignatureLounges()
  {
   SignatureTable(work.Find("Gallery lounge table"),"Gallery lounge");SignatureTable(work.Find("Landing study coffee table"),"Studio listening room");
   SignatureTable(LuxuryObject("Morning room coffee table"),"Morning room");SignatureTable(Original("StaticMeshComponent0_5810").transform,"Great room");
   foreach(string id in new[]{"StaticMeshComponent0_5590","StaticMeshComponent0_5591","StaticMeshComponent0_5592"})Original(id).sharedMaterial=signatureStone;
   signatureChanges.changes.Add("Existing coffee tables receive rounded honed tops, narrow bronze reveals and recessed graphite bases in their current footprints; retained books and ceramics stay on the original support planes. Three main-room columns share the honed finish.");
  }
 }
}
#endif
