#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace ProjectHollywood.Editor
{
 public static partial class MansionInteriorRenovation
 {
  static Transform LuxuryObject(string label)=>mansion.GetComponentsInChildren<Transform>(true).Single(t=>t.name==label);
  static GameObject LuxuryCollected(string label,string id,Vector3 position,float yaw=0,bool collision=false)
  {return Collected("Luxury interiors",label,id,position,yaw,0,collision);}
  static void FitVisual(Transform item,Vector3 center,float floor,Vector3 size)
  {
   var b=FurnitureBounds(item);float sx=size.x/b.size.x,sy=size.y/b.size.y,sz=size.z/b.size.z;
   bool turned=Mathf.Abs(Vector3.Dot(item.right,mansion.right))<.5f;
   item.localScale=Vector3.Scale(item.localScale,turned?V(sz,sy,sx):V(sx,sy,sz));b=FurnitureBounds(item);
   item.position+=mansion.TransformVector(V(center.x-b.center.x,floor-b.min.y,center.z-b.center.z));
  }
  static void RetainedChair(Transform chair,Vector3 sourceCenter,Vector3 tableCenter)
  {
   var back=HeadboardPoint(chair)-FurnitureBounds(chair).center;back.y=0;var desired=sourceCenter-tableCenter;desired.y=0;
   desired=Mathf.Abs(desired.x)>Mathf.Abs(desired.z)*1.5f?V(Mathf.Sign(desired.x),0,0):V(0,0,Mathf.Sign(desired.z));
   if(back.sqrMagnitude>.005f)chair.rotation=Quaternion.AngleAxis(Vector3.SignedAngle(back,desired,Vector3.up),Vector3.up)*chair.rotation;
   var b=FurnitureBounds(chair);chair.position+=mansion.TransformVector(V(sourceCenter.x-b.center.x,MainY+.005f-b.min.y,sourceCenter.z-b.center.z));
   foreach(var hull in chair.GetComponentsInChildren<Transform>().Where(t=>t.name=="Furniture collision"))
   {var bounds=ProjectHollywood.Editor.Expansion.ExpansionKit.RenderBounds(chair.gameObject);hull.rotation=Quaternion.identity;hull.position=bounds.center;var scale=chair.lossyScale;hull.localScale=V(1/scale.x,1/scale.y,1/scale.z);hull.GetComponent<BoxCollider>().size=bounds.size-V(.08f,.05f,.08f);}
  }
  static void FormalDiningAndArrival()
  {
   var oldTable=Original("StaticMeshComponent0_5326");RetireLuxuryVisual(oldTable,"proper-height six-seat stone dining table");foreach(var c in oldTable.GetComponents<Collider>())c.enabled=false;
   var table=LuxuryCollected("Formal dining tailored table","DHI_Dining_Table",V(-52.5f,MainY,25.3f)).transform;
   FitVisual(table,V(-52.5f,0,25.3f),MainY+.005f,V(3.8f,.74f,1.25f));foreach(var r in table.GetComponentsInChildren<MeshRenderer>())r.sharedMaterial=luxeSatin;
   Box(luxury,"Honed stone dining surface",V(-52.5f,MainY+.765f,25.3f),V(3.9f,.04f,1.33f),luxeStone,false);
   // Keep the collision in mansion coordinates, independent of the model's fitted scale.
   var tableHull=Group(luxury,"Formal dining table collision");tableHull.localPosition=V(-52.5f,MainY+.375f,25.3f);tableHull.gameObject.AddComponent<BoxCollider>().size=V(3.8f,.75f,1.25f);
   // The six existing chairs remain; their seats now line up with the table edges.
   var center=V(-52.5f,MainY,25.3f);
   var chairIds=new[]{"StaticMeshComponent0_5308","StaticMeshComponent0_5309","StaticMeshComponent0_5311","StaticMeshComponent0_5312"};
   var chairPoints=new[]{V(-53.65f,MainY,24.15f),V(-51.35f,MainY,24.15f),V(-53.65f,MainY,26.45f),V(-51.35f,MainY,26.45f)};
   for(int i=0;i<chairIds.Length;i++)RetainedChair(Original(chairIds[i]).transform,chairPoints[i],center);
   RetainedChair(LuxuryObject("Dining end chair west"),V(-55.15f,MainY,25.3f),center);RetainedChair(LuxuryObject("Dining end chair east"),V(-49.85f,MainY,25.3f),center);
   RetireLuxuryVisual(Original("StaticMeshComponent0_5319"),"tailored rectangular dining rug");
   Box(luxury,"Formal dining greige rug",V(-52.5f,MainY+.022f,25.3f),V(8.5f,.012f,5.05f),luxeRug,false,.6f);
   var books=LuxuryObject("Foyer table books");books.position+=mansion.TransformVector(V(-52.95f-FurnitureBounds(books).center.x,0,25.3f-FurnitureBounds(books).center.z));SeatOn(books,table);
   var tea=LuxuryObject("Foyer ceramic tea setting");tea.position+=mansion.TransformVector(V(-51.9f-FurnitureBounds(tea).center.x,0,25.3f-FurnitureBounds(tea).center.z));SeatOn(tea,table);
   foreach(var item in new[]{books,tea})item.position+=Vector3.up*(MainY+.788f-FurnitureBounds(item).min.y);
   // A new slim console occupies the wall beside the foyer opening, clear of the route through it.
   var console=LuxuryCollected("Arrival honed console","DMH_Dresser_V1",V(-20.18f,MainY,30.2f),90).transform;FitVisual(console,V(-20.18f,0,30.2f),MainY+.005f,V(.50f,.88f,1.8f));AddCollectedHull(console.gameObject);
   foreach(var r in console.GetComponentsInChildren<MeshRenderer>())r.sharedMaterial=luxeSatin;
   Box(luxury,"Arrival console stone top",V(-20.18f,MainY+.90f,30.2f),V(.56f,.035f,1.88f),luxeStone,false);
   CollectedArt("Arrival","Arrival oversized workshop artwork","DMH6_Wall_Art_Workshop_Ink_V2",V(-20.64f,MainY+2.2f,30.2f),90,1.8f);
   var sculpture=Group(luxury,"Arrival bronze art object");sculpture.localPosition=V(-20.16f,MainY+.935f,30.2f);
   Box(sculpture,"Sculpture stone base",V(0,.025f,0),V(.27f,.05f,.44f),luxeStone,false);
   var loop=Oval(sculpture,"Sculptural bronze loop",V(0,.34f,0),.32f,.52f,luxeBronze,.026f);loop.localRotation=Quaternion.Euler(73,25,0);
   luxuryReport.changes.Add("Formal dining: proper-height stone table, six retained chairs aligned around it, rectangular wool rug; foyer: slim console and bronze sculpture.");
  }
  static void LivingMediaFeature()
  {
   // A floating media wall keeps the south opening usable via two passages behind and beside it.
   Box(luxury,"Living floating honed media wall",V(-48.5f,MainY+1.575f,8.0f),V(6.15f,3.15f,.16f),luxeStone,true);
   foreach(float side in new[]{-1f,1f})for(int i=0;i<6;i++)
    Box(luxury,"Media wall fine oak flute",V(-48.5f+side*(2.58f+i*.065f),MainY+1.575f,8.105f),V(.026f,3.15f,.055f),luxeOak,false);
   Box(luxury,"Media wall floating bronze reveal",V(-48.5f,MainY+.10f,8.105f),V(6.05f,.025f,.025f),luxeBronze,false);
   foreach(string name in new[]{"Living room media console","Living room television"})LuxuryObject(name).position+=mansion.TransformVector(V(0,0,1.2f));
   OriginalCanvas(luxury,"Grand Gesture living room artwork",V(-55.3f,MainY+2.25f,18.35f),180,4.8f,3.2f);
   var artLight=LuxuryLight(luxury,"Living canvas picture wash",V(-55.3f,MainY+3.65f,16.75f),10,4,true);artLight.transform.LookAt(mansion.TransformPoint(V(-55.3f,MainY+2.2f,18.35f)));artLight.spotAngle=75;artLight.innerSpotAngle=45;
   luxuryReport.changes.Add("Living room: honed stone media feature, fine oak flutes, relocated retained console/TV, large original abstract canvas; south entrance stays connected around the feature.");
  }
  static void MasterSuiteTailoring()
  {
   var original=Original("StaticMeshComponent0_5306");var target=LocalBounds(original,mansion);RetireLuxuryVisual(original,"contemporary king bed and padded feature headboard");
   var bed=LuxuryCollected("Master contemporary king bed","DMH_Queen_Bed_V1",V(target.center.x,UpperFloor,target.center.z)).transform;
   var back=HeadboardPoint(bed)-FurnitureBounds(bed).center;back.y=0;if(back.sqrMagnitude>.01f)bed.localRotation*=Quaternion.Euler(0,Vector3.SignedAngle(back,Vector3.left,Vector3.up),0);
   bed.localRotation=Quaternion.Euler(0,Mathf.Round(bed.localEulerAngles.y/90)*90,0);FitVisual(bed,target.center,UpperFloor+.005f,V(3.65f,1.40f,2.95f));
   foreach(var r in bed.GetComponentsInChildren<MeshRenderer>())r.sharedMaterials=r.sharedMaterials.Select(m=>m.name=="DHI_linen"?luxeFabric:m.name=="DHI_navy"?luxeCharcoalFabric:luxeOak).ToArray();
   RetireLuxuryVisual(Original("StaticMeshComponent0_5821"),"padded full-width master headboard feature");
   var wall=Group(luxury,"Master upholstered feature wall");
   for(int i=0;i<9;i++)Box(wall,"Tailored vertical headboard panel",V(-51.89f,UpperFloor+1.30f,14.35f+i*.64f),V(.10f,2.6f,.62f),luxeFabric,false);
   foreach(float z in new[]{14.02f,20.12f})Box(wall,"Recessed headboard warm seam",V(-51.82f,UpperFloor+1.30f,z),V(.02f,2.62f,.025f),luxeGlow,false);
   LuxuryLight(wall,"Headboard indirect warmth",V(-51.4f,UpperFloor+2.40f,17.05f),1.5f,4);
   luxuryReport.changes.Add("Master suite: clean-lined king bed fitted within the original bed footprint, padded wall headboard, warm seam lighting and tailored bedding.");
  }
  static void ConservatoryDrapery()
  {
   foreach(float x in new[]{-35.55f,-29.0f})
   {
    float height=4.0f,width=1.0f;const int folds=32;var vertices=new Vector3[(folds+1)*2];var uv=new Vector2[vertices.Length];var triangles=new int[folds*6];int at=0;
    for(int i=0;i<=folds;i++){float t=(float)i/folds;float wave=Mathf.Cos(t*Mathf.PI*10)*.055f;vertices[i*2]=V((t-.5f)*width,0,wave);vertices[i*2+1]=V((t-.5f)*width,height,wave);uv[i*2]=new Vector2(t,0);uv[i*2+1]=new Vector2(t,height/width);}
    for(int i=0;i<folds;i++){int a=i*2;triangles[at++]=a;triangles[at++]=a+2;triangles[at++]=a+1;triangles[at++]=a+2;triangles[at++]=a+3;triangles[at++]=a+1;}
    string path=LuxuryRoot+"/Meshes/Conservatory_linen_fold_panel.asset";var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(path);if(!mesh){mesh=new Mesh{name="Floor-length linen folds",vertices=vertices,uv=uv,triangles=triangles};mesh.RecalculateNormals();mesh.RecalculateTangents();mesh.RecalculateBounds();AssetDatabase.CreateAsset(mesh,path);}
    var panel=Group(luxury,"Conservatory full-length linen side panel");panel.localPosition=V(x,1.54f,5.60f);panel.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;panel.gameObject.AddComponent<MeshRenderer>().sharedMaterial=luxeFabric;var hull=panel.gameObject.AddComponent<BoxCollider>();hull.center=V(0,height/2,0);hull.size=V(width,height,.12f);panel.gameObject.isStatic=true;
    Box(luxury,"Conservatory bronze curtain rail",V(x,5.57f,5.60f),V(1.2f,.025f,.025f),luxeBronze,false);
   }
  }
 }
}
#endif
