#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using ProjectHollywood.Editor.Expansion;
namespace ProjectHollywood.Editor
{
 public static partial class MansionInteriorRenovation
 {
  const string PolishOutput="../Porting/MansionInteriorPolish20261019";
  [Serializable] public class PolishPiece {public string name,path,mesh;public string[] materials;public Vector3 position,min,max,scale;public bool active,enabled;}
  [Serializable] public class PolishLight {public string name,type;public Vector3 position,direction;public Color color;public float intensity,range;public bool enabled;}
  [Serializable] public class PolishInspection {public int transforms,components,renderers,colliders;public List<PolishPiece> pieces=new List<PolishPiece>();public List<PolishPiece> furniture=new List<PolishPiece>();public List<PolishLight> lights=new List<PolishLight>();public List<string> materials=new List<string>();}
  static void OpenPolish()
  {Directory.CreateDirectory(PolishOutput);EditorSceneManager.OpenScene(ReviewPath,OpenSceneMode.Single);mansion=GameObject.Find(ExpansionMansion.RootName).transform;work=mansion.Find(RenovationName);}
  static PolishInspection InspectPolish()
  {
   var report=new PolishInspection();report.transforms=UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include).Length;report.components=UnityEngine.Object.FindObjectsByType<Component>(FindObjectsInactive.Include).Length;
   foreach(var r in mansion.GetComponentsInChildren<MeshRenderer>(true))
   {if(!r.GetComponent<MeshFilter>())continue;var b=LocalBounds(r,mansion);report.pieces.Add(new PolishPiece{name=r.name,path=Hierarchy(r.transform,mansion),mesh=AssetDatabase.GetAssetPath(r.GetComponent<MeshFilter>().sharedMesh),position=mansion.InverseTransformPoint(r.transform.position),min=b.min,max=b.max,scale=r.transform.localScale,active=r.gameObject.activeInHierarchy,enabled=r.enabled,materials=r.sharedMaterials.Select(m=>m?AssetDatabase.GetAssetPath(m):"NULL").ToArray()});}
   foreach(Transform t in work)
   {var rs=t.GetComponentsInChildren<MeshRenderer>(true);if(rs.Length==0)continue;Bounds bounds=default;bool first=true;foreach(var r in rs){if(!r.GetComponent<MeshFilter>())continue;var b=LocalBounds(r,mansion);if(first){bounds=b;first=false;}else bounds.Encapsulate(b);}report.furniture.Add(new PolishPiece{name=t.name,position=t.localPosition,scale=t.localScale,min=bounds.min,max=bounds.max,active=t.gameObject.activeInHierarchy});}
   foreach(var l in mansion.GetComponentsInChildren<Light>(true))report.lights.Add(new PolishLight{name=l.name,type=l.type.ToString(),position=mansion.InverseTransformPoint(l.transform.position),direction=mansion.InverseTransformDirection(l.transform.forward),color=l.color,intensity=l.intensity,range=l.range,enabled=l.enabled&&l.gameObject.activeInHierarchy});
   foreach(var mat in mansion.GetComponentsInChildren<MeshRenderer>(true).SelectMany(r=>r.sharedMaterials).Where(m=>m).Distinct().Where(m=>AssetDatabase.GetAssetPath(m).StartsWith(AssetRoot)))report.materials.Add(mat.name+" | "+mat.shader.name+" | "+mat.globalIlluminationFlags+" | "+string.Join(",",mat.shaderKeywords)+" | emission="+mat.GetColor("_EmissionColor"));
   report.renderers=report.pieces.Count;report.colliders=mansion.GetComponentsInChildren<Collider>(true).Length;return report;
  }
  static void PolishShot(string name,Vector3 from,Vector3 to,bool inspection=false)
  {Shot("polish_"+name,mansion.TransformPoint(from),mansion.TransformPoint(to),inspection);File.Copy(Output+"/polish_"+name+".png",PolishOutput+"/"+name+".png",true);File.Delete(Output+"/polish_"+name+".png");}
  static void CapturePolish(string prefix)
  {
   PolishShot(prefix+"_foyer",V(-18,-1.9f,28),V(-33,-1.6f,18));
   PolishShot(prefix+"_central_gallery",V(-43.25f,3.05f,6.7f),V(-43.25f,3.05f,20.4f));
   PolishShot(prefix+"_master_suite",V(-45.9f,3.05f,20),V(-49.3f,2.8f,16.1f));
   PolishShot(prefix+"_library",V(-37.05f,3.05f,16.8f),V(-40.3f,2.8f,20));
   PolishShot(prefix+"_gallery_lounge",V(-35.1f,3.05f,20),V(-29.4f,2.8f,15.8f));
   PolishShot(prefix+"_conservatory",V(-35,3.05f,12.2f),V(-30.6f,2.8f,7.3f));
   PolishShot(prefix+"_stair_overlook",V(-37.5f,3.1f,28),V(-32,.4f,23.5f));
   PolishShot(prefix+"_foyer_inspection",V(-18,-1.9f,28),V(-33,-1.6f,18),true);
  }

  static Material ExistingMaterial(string prefix)
  {var p=Directory.GetFiles(AssetRoot+"/Materials","*.mat").First(p=>Path.GetFileName(p).StartsWith(prefix));return AssetDatabase.LoadAssetAtPath<Material>(p.Replace('\\','/'));}
  static Bounds FurnitureBounds(Transform t)
  {Bounds result=default;bool first=true;foreach(var r in t.GetComponentsInChildren<MeshRenderer>(true)){if(!r.GetComponent<MeshFilter>())continue;var b=LocalBounds(r,mansion);if(first){result=b;first=false;}else result.Encapsulate(b);}return result;}
  static void MoveFurniture(Transform t,Vector3 position)
  {var delta=position-t.localPosition;t.position+=mansion.TransformVector(delta);}
  static void SeatOn(Transform item,Transform support,float gap=.002f)
  {var itemBounds=FurnitureBounds(item);var top=FurnitureBounds(support).max.y;item.position+=Vector3.up*(top+gap-itemBounds.min.y);}
  static void RefitFurnitureHulls()
  {foreach(var t in work.GetComponentsInChildren<Transform>(true).Where(t=>t.name=="Furniture collision")){var go=t.parent.gameObject;var bounds=ExpansionKit.RenderBounds(go);t.rotation=Quaternion.identity;t.position=bounds.center;var scale=go.transform.lossyScale;t.localScale=V(1/scale.x,1/scale.y,1/scale.z);t.GetComponent<BoxCollider>().size=V(Mathf.Max(.1f,bounds.size.x-.12f),Mathf.Max(.1f,bounds.size.y-.08f),Mathf.Max(.1f,bounds.size.z-.12f));}}
  static Vector3 HeadboardPoint(Transform bed)
  {
   var f=bed.GetComponentsInChildren<MeshFilter>(true).OrderByDescending(f=>f.sharedMesh.vertexCount).First();using var data=MeshUtility.AcquireReadOnlyMeshData(f.sharedMesh);using var vs=new NativeArray<Vector3>(data[0].vertexCount,Allocator.Temp);data[0].GetVertices(vs);float max=float.MinValue;foreach(var v in vs)max=Mathf.Max(max,f.transform.TransformPoint(v).y);Vector3 sum=default;int count=0;foreach(var v in vs){var p=f.transform.TransformPoint(v);if(p.y>max-.15f){sum+=mansion.InverseTransformPoint(p);count++;}}return sum/Mathf.Max(1,count);
  }
  public static void ApplyInteriorPolish()
  {
   OpenPolish();var scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene();var before=InspectPolish();var changes=new List<string>();
   walnut=ExistingMaterial("Walnut joinery");oak=ExistingMaterial("Smoked oak");ivory=ExistingMaterial("Warm mineral plaster");sage=ExistingMaterial("Library olive plaster");linen=ExistingMaterial("Linen upholstery");wool=ExistingMaterial("Muted moss wool");brass=ExistingMaterial("Aged brass");glow=ExistingMaterial("Warm opal diffuser");ceiling=ExistingMaterial("Ceiling chalk");
   // Keep the existing Flint micro-normal/roughness maps while removing the oversized striped albedo.
   linen.SetTexture("_BaseMap",null);linen.SetColor("_BaseColor",new Color(.67f,.62f,.51f));linen.SetFloat("_BumpScale",.16f);linen.SetFloat("_Smoothness",.45f);
   wool.SetTexture("_BaseMap",null);wool.SetColor("_BaseColor",new Color(.20f,.235f,.19f));wool.SetFloat("_BumpScale",.22f);wool.SetFloat("_Smoothness",.42f);
   walnut.SetColor("_BaseColor",new Color(.46f,.37f,.29f));walnut.SetFloat("_Smoothness",.58f);walnut.SetFloat("_BumpScale",.19f);
   oak.SetFloat("_Smoothness",.53f);oak.SetFloat("_BumpScale",.12f);
   ivory.SetColor("_BaseColor",new Color(.84f,.82f,.75f));ceiling.SetColor("_BaseColor",new Color(.90f,.88f,.81f));
   brass.SetColor("_BaseColor",new Color(.48f,.38f,.23f));brass.SetFloat("_Metallic",.52f);brass.SetFloat("_Smoothness",.30f);
   // URP validates emission from the AnyEmissive flags, not from the color alone.
   glow.SetColor("_BaseColor",new Color(.93f,.87f,.74f));glow.SetColor("_EmissionColor",new Color(1.8f,1.53f,1.12f,1));glow.globalIlluminationFlags=MaterialGlobalIlluminationFlags.BakedEmissive;glow.EnableKeyword("_EMISSION");
   foreach(var mat in new[]{walnut,oak,ivory,linen,wool,brass,glow,ceiling})EditorUtility.SetDirty(mat);
   changes.Add("Refined existing Flint-backed oak, walnut, linen, wool, plaster and brass finishes; corrected the opal material's disabled emission.");
   int panelFrames=0,armoireSlots=0,stairSlots=0,ceilingTrims=0;
   foreach(var r in mansion.GetComponentsInChildren<MeshRenderer>(true))
   {
    if(r.name=="Recessed panel frame"||r.name=="Cabinet recessed panel"){r.sharedMaterial=walnut;panelFrames++;}
    var mats=r.sharedMaterials;bool dirty=false;
    for(int i=0;i<mats.Length;i++)
    {
     if(!mats[i])continue;var n=mats[i].name;
     if(r.name.StartsWith("Armoire")&&n=="Wood_StainedDark_V0"){mats[i]=walnut;dirty=true;armoireSlots++;}
     if(r.name.StartsWith("Armoire")&&n=="Metal_Brass_V0"){mats[i]=brass;dirty=true;}
     if(r.name.Contains("Mansion_02_Stairs")&&n=="MI_Chrome"){mats[i]=walnut;dirty=true;stairSlots++;}
     if(r.name.Contains("Mansion_Glass_Panel")&&n=="MI_Chrome"){mats[i]=brass;dirty=true;}
     if(r.name.StartsWith("DHI_Table_Lamp")){if(n=="DHI_lamp"){mats[i]=glow;dirty=true;}else if(n=="DHI_linen"){mats[i]=linen;dirty=true;}else if(n=="DHI_chrome"){mats[i]=brass;dirty=true;}}
    }
    if(dirty)r.sharedMaterials=mats;
    if(r.name.Contains("SM_Mansion_Beam_02")&&r.GetComponent<MeshFilter>())
    {
     var b=LocalBounds(r,mansion);float top=b.max.y<2?.99f:6.02f;r.transform.position+=Vector3.up*(top-b.max.y);
     mats=r.sharedMaterials;for(int i=0;i<mats.Length;i++){if(!mats[i])continue;if(mats[i].name=="MI_Light2")mats[i]=glow;else if(mats[i].name=="MI_Mansion_01")mats[i]=walnut;else if(mats[i]==ivory)mats[i]=ceiling;}r.sharedMaterials=mats;ceilingTrims++;
    }
   }
   changes.Add($"Unified {panelFrames} panel frames, {armoireSlots} armoire wood slots and {stairSlots} stair trim slots. Seated {ceilingTrims} existing ceiling trims below the ceiling to remove the intersecting surfaces.");
   // Ground existing furnishings and center the existing picture over the headboard.
   var bed=Original("StaticMeshComponent0_5306");var bedBounds=LocalBounds(bed,mansion);bed.transform.position+=mansion.TransformVector(V(-.85f,UpperFloor+.002f-bedBounds.min.y,0));bedBounds=LocalBounds(bed,mansion);
   var cabinet=work.Find("Master bedside cabinet");var lamp=work.Find("Master bedside lamp");MoveFurniture(cabinet,V(-51.05f,UpperFloor,19.05f));MoveFurniture(lamp,V(-51.05f,lamp.localPosition.y,19.05f));SeatOn(lamp,cabinet);
   var art=Original("StaticMeshComponent0_5821");var artBounds=LocalBounds(art,mansion);art.transform.position+=mansion.TransformVector(V(0,bedBounds.max.y+.30f-artBounds.min.y,bedBounds.center.z-artBounds.center.z));
   foreach(string n in new[]{"Master suite wool rug","Master suite wool rug bound edge"})work.Find(n).localPosition+=V(-.5f,0,-.15f);
   var guest=work.Find("Guest room bed");var head=HeadboardPoint(guest);var guestBounds=FurnitureBounds(guest);if(head.z>guestBounds.center.z)guest.localRotation*=Quaternion.Euler(0,180,0);guestBounds=FurnitureBounds(guest);guest.position+=mansion.TransformVector(V(-39.05f-guestBounds.center.x,UpperFloor+.001f-guestBounds.min.y,5.78f-guestBounds.min.z));
   var guestCabinet=work.Find("Guest bedside cabinet");var guestLamp=work.Find("Guest bedside lamp");MoveFurniture(guestCabinet,V(-37.9f,UpperFloor,6.4f));MoveFurniture(guestLamp,V(-37.9f,guestLamp.localPosition.y,6.4f));SeatOn(guestLamp,guestCabinet);
   foreach(string n in new[]{"Guest room rug","Guest room rug bound edge"})work.Find(n).localPosition+=V(.1f,0,-1.35f);
   var desk=work.Find("Library writing desk");SeatOn(work.Find("Library desk lamp"),desk);SeatOn(work.Find("Library desk closed journal"),desk);SeatOn(work.Find("Library desk paper stack"),desk);
   RefitFurnitureHulls();
   changes.Add("Corrected bed-to-wall spacing; moved the existing bedside cabinets outside the bed footprints; seated lamps, journal and paper on their supports; aligned existing rugs and artwork.");
   foreach(var l in mansion.GetComponentsInChildren<Light>(true))
   {
    if(l.name.Contains("pendant")&&l.name.Contains("illumination"))
    {bool hall=l.name.Contains("Central gallery");bool ground=l.name.Contains("Great hall");l.spotAngle=hall?95:110;l.innerSpotAngle=hall?65:78;l.intensity=hall?5.2f:ground?8.5f:7.0f;l.range=hall?8.2f:9.5f;l.color=new Color(1,.87f,.72f);l.shadowBias=.035f;l.shadowNormalBias=.10f;}
    if(l.name=="Central gallery soft bounce"){l.intensity=.9f;l.range=5.2f;l.color=new Color(1,.88f,.75f);}
    if(l.name=="Master bedside lamp warm pool")l.transform.position=mansion.TransformPoint(V(-51.05f,FurnitureBounds(lamp).min.y+.48f,19.05f));
    if(l.name=="Guest bedside lamp warm pool")l.transform.position=mansion.TransformPoint(V(-37.9f,FurnitureBounds(guestLamp).min.y+.48f,6.4f));
    if(l.name=="Library desk lamp warm pool"){var item=work.Find("Library desk lamp");l.transform.position=mansion.TransformPoint(V(item.localPosition.x,FurnitureBounds(item).min.y+.45f,item.localPosition.z));}
    if(l.name=="Stairwell landing light"){l.intensity=2.9f;l.color=new Color(1,.84f,.65f);}
    if(l.name=="Upstairs hall lamp"){l.intensity=1.55f;l.range=8.5f;l.color=new Color(1,.86f,.7f);}
   }
   changes.Add("Retuned existing spotlights, bounce lights and table-lamp light positions for softer wall highlights and clearer stair treads. No light objects were added.");
   Physics.SyncTransforms();var after=InspectPolish();
   if(before.transforms!=after.transforms||before.renderers!=after.renderers||before.colliders!=after.colliders||before.components!=after.components)throw new InvalidOperationException("Polish changed the object/component inventory.");
   File.WriteAllText(PolishOutput+"/after_inspection.json",JsonUtility.ToJson(after,true));File.WriteAllLines(PolishOutput+"/changes.txt",changes);AssetDatabase.SaveAssets();EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
   ValidateCurrent("polish_validation.json",false);File.Copy(Output+"/polish_validation.json",PolishOutput+"/polish_validation.json",true);File.Delete(Output+"/polish_validation.json");
   CapturePolish("after");Debug.Log("[MansionPolish] Existing interior polished; object inventory unchanged, traversal checks passed.");
  }

  public static void InspectAndCapturePolishBefore()
  {OpenPolish();File.WriteAllText(PolishOutput+"/before_inspection.json",JsonUtility.ToJson(InspectPolish(),true));CapturePolish("before");Debug.Log("[MansionPolish] Existing interior inspected and captured.");}

  public static void FinishExistingFurniturePolish()
  {
   OpenPolish();var before=InspectPolish();var wood=ExistingMaterial("Walnut joinery");var metal=ExistingMaterial("Aged brass");int woodSlots=0,metalSlots=0;
   // The four gameplay armoires live under their own root in the master scene.
   foreach(var r in UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include,FindObjectsSortMode.None).Where(r=>r.name.StartsWith("Armoire")))
   {
    var mats=r.sharedMaterials;bool changed=false;
    for(int i=0;i<mats.Length;i++)
    {
     if(!mats[i])continue;
     if(mats[i].name=="Wood_StainedDark_V0"){mats[i]=wood;woodSlots++;changed=true;}
     else if(mats[i].name=="Metal_Brass_V0"){mats[i]=metal;metalSlots++;changed=true;}
    }
    if(changed)r.sharedMaterials=mats;
   }
   var after=InspectPolish();if(before.transforms!=after.transforms||before.components!=after.components||before.renderers!=after.renderers||before.colliders!=after.colliders)throw new InvalidOperationException("Furniture finish changed the inventory.");
   var scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene();EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
   File.WriteAllText(PolishOutput+"/after_inspection.json",JsonUtility.ToJson(after,true));File.AppendAllText(PolishOutput+"/changes.txt",$"Matched {woodSlots} existing armoire wood slots and {metalSlots} existing brass slots to the room finishes; all gameplay objects/components retained.\n");
   PolishShot("after_foyer",V(-18,-1.9f,28),V(-33,-1.6f,18));
   PolishShot("after_foyer_inspection",V(-18,-1.9f,28),V(-33,-1.6f,18),true);
   PolishShot("after_gallery_lounge",V(-35.1f,3.05f,20),V(-29.4f,2.8f,15.8f));
   PolishShot("after_guest_room",V(-40.8f,3.05f,12.2f),V(-39,2.8f,7.0f));
   Debug.Log($"[MansionPolish] Existing armoire finishes matched: {woodSlots} wood slots, {metalSlots} brass slots. Inventory unchanged.");
  }

  public static void BakePolishedMasterNavigation()
  {
   Directory.CreateDirectory(PolishOutput);var report=Output+"/master_collision_validation.json";var prior=PolishOutput+"/prior_master_collision_validation.json";
   if(File.Exists(report)&&!File.Exists(prior))File.Copy(report,prior);
   BakeMasterCollisionNavigation();File.Copy(report,PolishOutput+"/master_collision_validation.json",true);
  }
 }
}
#endif
