#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace ProjectHollywood.Editor
{
 public static partial class MansionInteriorRenovation
 {
  static Material RoomMaterial(string name,string source,Color color,float smooth)
  {
   string path=RoomRoot+"/Materials/"+name+".mat";var mat=AssetDatabase.LoadAssetAtPath<Material>(path);
   if(!mat){var original=AssetDatabase.LoadAssetAtPath<Material>(source);if(!original)throw new InvalidOperationException(source);mat=new Material(original){name=name,enableInstancing=true};AssetDatabase.CreateAsset(mat,path);}
   mat.SetColor("_BaseColor",color);mat.SetFloat("_Smoothness",smooth);mat.SetFloat("_BumpScale",.14f);EditorUtility.SetDirty(mat);return mat;
  }
  static void RoomMaterials()
  {
   Directory.CreateDirectory(RoomRoot+"/Materials");Directory.CreateDirectory(RoomRoot+"/Meshes");AssetDatabase.Refresh();
   roomOak=RoomMaterial("Fitted library warm oak - generated and Flint Wood095",SignatureRoot+"/Materials/Tailored warm oak - generated and Flint Wood095.mat",new Color(.80f,.72f,.59f),.35f);
   roomSatin=RoomMaterial("Fitted library graphite - Flint Plaster001",SignatureRoot+"/Materials/Graphite fitted joinery - Flint Plaster001.mat",new Color(.16f,.18f,.175f),.32f);
   roomFabric=RoomMaterial("Warm taupe upholstery - Flint Fabric076",LuxuryRoot+"/Materials/Ivory tailored upholstery - Flint Fabric076.mat",new Color(.68f,.60f,.48f),.27f);
   roomAccent=RoomMaterial("Muted bronze velvet - Flint Fabric076",LuxuryRoot+"/Materials/Charcoal tailored upholstery - Flint Fabric076.mat",new Color(.31f,.23f,.14f),.28f);
   roomDrape=RoomMaterial("Floor length warm linen - Flint Fabric076",LuxuryRoot+"/Materials/Ivory tailored upholstery - Flint Fabric076.mat",new Color(.79f,.75f,.65f),.22f);roomDrape.SetFloat("_Cull",0);
   roomBronze=AssetDatabase.LoadAssetAtPath<Material>(LuxuryRoot+"/Materials/Brushed champagne accents.mat");roomGlow=AssetDatabase.LoadAssetAtPath<Material>(SignatureRoot+"/Materials/Soft concealed warm light.mat");
  }
  static void RoomDiningChairs()
  {
   var source=Original("StaticMeshComponent0_5308");var mesh=source.GetComponent<MeshFilter>().sharedMesh;var originalRotation=source.transform.rotation;var originalScale=source.transform.lossyScale;
   var owners=new[]{source.transform,Original("StaticMeshComponent0_5309").transform,Original("StaticMeshComponent0_5311").transform,Original("StaticMeshComponent0_5312").transform,LuxuryObject("Dining end chair west"),LuxuryObject("Dining end chair east")};
   foreach(var owner in owners)
   {
    var target=FurnitureBounds(owner);var t=Group(roomPolish,"Coordinated dining chair "+owner.name);t.rotation=originalRotation;t.localScale=originalScale;t.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
    t.gameObject.AddComponent<MeshRenderer>().sharedMaterials=source.sharedMaterials.Select(m=>m.name.Contains("upholstery")?roomFabric:roomSatin).ToArray();
    var back=HeadboardPoint(t)-FurnitureBounds(t).center;back.y=0;var desired=target.center-V(-52.5f,target.center.y,25.3f);desired=Mathf.Abs(desired.x)>Mathf.Abs(desired.z)*1.5f?V(Mathf.Sign(desired.x),0,0):V(0,0,Mathf.Sign(desired.z));
    if(back.sqrMagnitude>.001f)t.rotation=Quaternion.AngleAxis(Vector3.SignedAngle(back,desired,Vector3.up),Vector3.up)*t.rotation;
    FitVisual(t,target.center,target.min.y,V(target.size.x-.012f,target.size.y,target.size.z-.012f));t.gameObject.isStatic=true;
    foreach(var r in owner.GetComponentsInChildren<MeshRenderer>(true))r.enabled=false;roomReport.diningChairs++;
   }
   roomReport.changes.Add("Six existing dining seats share the same curved upholstered design, warm taupe Flint fabric and graphite frame; each replacement stays inside its original chair bounds.");
  }
  static void RoomLibraries()
  {
   foreach(string label in new[]{"Library bookcase west","Library bookcase east","Landing study bookcase"})
   {
    var old=work.Find(label);var fresh=Group(roomPolish,label+" tailored fitted library");fresh.position=old.position;fresh.rotation=old.rotation;
    foreach(var r in old.GetComponentsInChildren<MeshRenderer>(true))
    {
     if(r.name=="Bound volume")continue;if(r.name=="Gilt spine rule"){r.sharedMaterial=roomBronze;continue;}r.enabled=false;
    }
    const float width=2.15f,depth=.40f,height=4.13f;
    Box(fresh,"Library continuous graphite backing",V(0,height/2,-.185f),V(width,height,.035f),roomSatin,false);
    foreach(float x in new[]{-width/2+.02f,width/2-.02f})Box(fresh,"Library fine oak full-height return",V(x,height/2,0),V(.04f,height,depth),roomOak,false);
    Box(fresh,"Library recessed graphite plinth",V(0,.055f,-.02f),V(width-.09f,.11f,.34f),roomSatin,false);
    Box(fresh,"Library flush lower cabinet",V(0,.38f,0),V(width-.08f,.54f,.38f),roomSatin,false);
    foreach(float x in new[]{-.535f,.535f})
    {Box(fresh,"Library flush oak drawer front",V(x,.38f,.205f),V(1.048f,.53f,.018f),roomOak,false);Box(fresh,"Library recessed champagne pull",V(x,.58f,.218f),V(.38f,.012f,.008f),roomBronze,false);}
    for(int row=0;row<4;row++)
    {
     float y=.7f+row*.53f;Box(fresh,"Library retained book support shelf",V(0,y,0),V(width-.06f,.045f,depth),roomOak,false);
     Box(fresh,"Library concealed shelf light",V(0,y+.49f,.12f),V(width-.14f,.008f,.008f),roomGlow,false);
    }
    Box(fresh,"Library fine central divider",V(0,1.75f,0),V(.028f,2.22f,.4f),roomOak,false);
    Box(fresh,"Library top display shelf",V(0,2.82f,0),V(width-.06f,.028f,depth),roomOak,false);
    Box(fresh,"Library flush upper cupboard",V(0,3.485f,0),V(width-.08f,1.25f,.38f),roomSatin,false);
    foreach(float x in new[]{-.535f,.535f})Box(fresh,"Library full-height upper oak door",V(x,3.485f,.205f),V(1.048f,1.22f,.018f),roomOak,false);
    Box(fresh,"Library ceiling scribe",V(0,height-.013f,0),V(width,.026f,depth),roomOak,false);
    var light=LuxuryLight(fresh,label+" soft joinery wash",Vector3.zero,.38f,2.5f);light.transform.localPosition=V(0,2.5f,.67f);roomReport.fittedBookcases++;
   }
   // Keep the writing surface and all desk objects at their current heights.
   var desk=work.Find("Library writing desk");var b=FurnitureBounds(desk);foreach(var r in desk.GetComponentsInChildren<MeshRenderer>(true))r.enabled=false;
   SignatureTop(roomPolish,"Library tailored oak writing surface",V(b.center.x,b.max.y-.021f,b.center.z),b.size.x,b.size.z,.042f,roomOak);
   foreach(float side in new[]{-1f,1f})Box(roomPolish,"Library slim graphite desk support",V(b.center.x+side*(b.extents.x-.12f),b.min.y+(b.size.y-.045f)/2,b.center.z),V(.065f,b.size.y-.045f,b.size.z*.74f),roomSatin,false);
   roomReport.changes.Add("The library and studio bookcases become ceiling-height fitted oak joinery with flush lower drawers, upper storage, thin shelves and concealed light seams. Existing books and collision footprints stay in place; the writing desk receives a rounded oak surface and slim supports.");
  }
  static void RoomSeatCushion(string label,Transform seat,float x,float z,float yaw,float floor,Material finish)
  {
   var item=Collected("Existing lounge seating",label,"DMH11_Pillow_V1",V(x,floor+.5f,z),yaw,.43f);item.transform.localRotation*=Quaternion.Euler(55,0,0);
   var from=mansion.TransformPoint(V(x,floor+.85f,z));float best=float.MinValue;var lod=seat.GetComponent<LODGroup>();var renderers=lod?lod.GetLODs()[0].renderers:seat.GetComponentsInChildren<Renderer>();
   foreach(var r in renderers)
   {
    var f=r.GetComponent<MeshFilter>();if(!f||!f.sharedMesh)continue;var collider=r.gameObject.AddComponent<MeshCollider>();collider.sharedMesh=f.sharedMesh;
    if(collider.Raycast(new Ray(from,Vector3.down),out var hit,1.0f))best=Mathf.Max(best,mansion.InverseTransformPoint(hit.point).y);UnityEngine.Object.DestroyImmediate(collider);
   }
   if(best<floor+.2f||best>floor+.83f)throw new InvalidOperationException("No usable seating surface under "+label+": "+best);
   item.transform.position+=Vector3.up*(best+.002f-FurnitureBounds(item.transform).min.y);var placed=FurnitureBounds(item.transform);var support=FurnitureBounds(seat);
   if(placed.min.x<support.min.x-.02f||placed.max.x>support.max.x+.02f||placed.min.z<support.min.z-.02f||placed.max.z>support.max.z+.02f)throw new InvalidOperationException("Cushion extends beyond retained sofa footprint: "+label);
   var placement=collectionReport.placements.Last();placement.min=placed.min;placement.max=placed.max;placement.supportGap=placed.min.y-best;foreach(var r in item.GetComponentsInChildren<MeshRenderer>())r.sharedMaterial=finish;roomReport.cushions++;
  }
  static void RoomSoftFurnishings()
  {
   var sofa=Original("StaticMeshComponent0_5808").transform;
   RoomSeatCushion("Great room tailored cushion A",sofa,-49.8f,15.10f,180,MainY,roomAccent);
   RoomSeatCushion("Great room tailored cushion B",sofa,-47.2f,15.10f,180,MainY,roomFabric);
   RoomSeatCushion("Great room tailored cushion C",sofa,-50.85f,13.35f,90,MainY,roomFabric);
   RoomSeatCushion("Great room tailored cushion D",sofa,-46.15f,13.35f,270,MainY,roomAccent);
   var morning=LuxuryObject("Morning room sofa");RoomSeatCushion("Morning sofa tailored cushion A",morning,-14.15f,20.30f,270,MainY,roomAccent);RoomSeatCushion("Morning sofa tailored cushion B",morning,-14.15f,22.10f,270,MainY,roomFabric);
   foreach(var r in mansion.GetComponentsInChildren<MeshRenderer>().Where(r=>r.transform.IsChildOf(mansion.Find(DressingName))&&(r.transform.parent&&r.transform.parent.name.Contains("linen cushion")||r.name.Contains("Pillow"))))
   {if(r.sharedMaterials.Any(m=>m&&m.name.StartsWith("Ivory tailored")))r.sharedMaterial=roomFabric;}
   roomReport.changes.Add("The existing great-room sectional and morning sofa receive six grounded cushions in muted bronze and taupe Flint fabric, adding softer contrast to the retained neutral seating.");
  }
  static void RoomWindowTreatments()
  {
   var old=mansion.Find(LuxuryName);foreach(var r in old.GetComponentsInChildren<MeshRenderer>().Where(r=>r.name=="Conservatory full-length linen side panel"))r.sharedMaterial=roomDrape;
   foreach(var r in old.GetComponentsInChildren<MeshRenderer>().Where(r=>r.name=="Conservatory bronze curtain rail"))r.enabled=false;
   var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(LuxuryRoot+"/Meshes/Conservatory_linen_fold_panel.asset");
   foreach(float z in new[]{6.05f,12.62f})
   {
    var t=Group(roomPolish,"Conservatory east floor-length linen panel");t.localPosition=V(-28.50f,1.54f,z);t.localRotation=Quaternion.Euler(0,-90,0);t.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;t.gameObject.AddComponent<MeshRenderer>().sharedMaterial=roomDrape;t.gameObject.isStatic=true;roomReport.draperyPanels++;
   }
   Box(roomPolish,"South recessed continuous curtain track",V(-32.25f,5.57f,5.60f),V(7.25f,.022f,.025f),roomBronze,false);
   Box(roomPolish,"East recessed continuous curtain track",V(-28.50f,5.57f,9.35f),V(.025f,.022f,7.25f),roomBronze,false);
   roomReport.changes.Add("Conservatory drapery continues around the existing corner glazing with two floor-length east panels and continuous slim tracks; the south panels share warm linen with Flint PBR maps.");
   RoomMorningDrapery();
  }
  static void RoomMorningDrapery()
  {
   if(roomPolish.GetComponentsInChildren<Transform>().Any(t=>t.name=="Morning room floor-length linen panel"))return;
   var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(LuxuryRoot+"/Meshes/Conservatory_linen_fold_panel.asset");
   foreach(float z in new[]{15.10f,19.60f,23.10f,27.70f})
   {
    var t=Group(roomPolish,"Morning room floor-length linen panel");t.localPosition=V(-12.55f,MainY+.035f,z);t.localRotation=Quaternion.Euler(0,-90,0);t.localScale=V(1.12f,1.03f,1);t.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;t.gameObject.AddComponent<MeshRenderer>().sharedMaterial=roomDrape;t.gameObject.isStatic=true;roomReport.draperyPanels++;
   }
   Box(roomPolish,"Morning room recessed continuous curtain track",V(-12.55f,.595f,21.4f),V(.025f,.022f,13.8f),roomBronze,false);
   roomReport.changes.Add("Morning room: four warm linen panels follow the existing tall window wall, with a slim continuous ceiling track; the retained sofa and rear circulation lane stay clear.");
  }
 }
}
#endif
