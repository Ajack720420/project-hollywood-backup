#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using ProjectHollywood.Editor.Expansion;

namespace ProjectHollywood.Editor
{
 public static partial class MansionInteriorRenovation
 {
  const string RoomRoot="Assets/_Project/MansionRoomPolish20261019";
  const string RoomOutput="../Porting/MansionRoomPolish20261019";
  const string RoomName="Mansion room polish — tailored dining, library and soft furnishings";
  static Transform roomPolish;
  static Material roomOak,roomSatin,roomFabric,roomAccent,roomDrape,roomBronze,roomGlow;
  [Serializable]class RoomReport{public bool passed;public int diningChairs,fittedBookcases,cushions,draperyPanels,newColliders;public List<string> changes=new List<string>();public List<string> failures=new List<string>();}
  static RoomReport roomReport;
  static void RoomShot(string label,Vector3 from,Vector3 to)
  {Shot("room_"+label,mansion.TransformPoint(from),mansion.TransformPoint(to),false);File.Copy(Output+"/room_"+label+".png",RoomOutput+"/"+label+".png",true);File.Delete(Output+"/room_"+label+".png");}
  static void CaptureRoomViews(string phase)
  {
   RoomShot(phase+"_dining",V(-58.0f,-1.95f,22.7f),V(-52.0f,-2.0f,25.7f));
   RoomShot(phase+"_dining_chairs",V(-52.0f,-1.95f,22.8f),V(-52.7f,-2.6f,25.4f));
   RoomShot(phase+"_library",V(-37.05f,3.05f,16.8f),V(-40.3f,3.0f,20));
   RoomShot(phase+"_library_desk",V(-40.9f,3.05f,19.5f),V(-38.9f,2.9f,15.1f));
   RoomShot(phase+"_living",V(-48.5f,-1.95f,16.8f),V(-48.5f,-1.80f,8.5f));
   RoomShot(phase+"_living_seating",V(-43.2f,-1.95f,9.1f),V(-48.6f,-2.5f,14.2f));
   RoomShot(phase+"_morning",V(-21.6f,-1.95f,17.8f),V(-14.1f,-2.3f,21.2f));
   RoomShot(phase+"_conservatory",V(-35.0f,3.05f,12.2f),V(-30.6f,2.8f,7.3f));
   RoomShot(phase+"_studio_library",V(-42.9f,3.05f,27.0f),V(-36.7f,3.0f,23.4f));
  }
  public static void SurveyRoomPolish()
  {OpenPolish();Directory.CreateDirectory(RoomOutput);File.WriteAllText(RoomOutput+"/before_inspection.json",JsonUtility.ToJson(InspectPolish(),true));CaptureRoomViews("before");Debug.Log("[MansionRoom] Current dining, library, seating and window treatments captured.");}
  public static void ApplyRoomPolish()
  {
   OpenPolish();MainFinishes();Directory.CreateDirectory(RoomOutput);if(mansion.Find(RoomName))throw new InvalidOperationException("Room polish already applied.");
   LoadCollection();collectionReport=new CollectionReport();RoomMaterials();roomPolish=Group(mansion,RoomName);dressing=roomPolish;roomReport=new RoomReport();
   RoomDiningChairs();RoomLibraries();RoomSoftFurnishings();RoomWindowTreatments();Physics.SyncTransforms();
   var scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene();EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);AssetDatabase.SaveAssets();
   File.WriteAllText(RoomOutput+"/room_changes.json",JsonUtility.ToJson(roomReport,true));File.WriteAllText(RoomOutput+"/cushion_supports.json",JsonUtility.ToJson(collectionReport,true));CaptureRoomViews("after");ValidateRoomCurrent(false);Debug.Log("[MansionRoom] Tailored rooms saved and validated.");
  }
  static void ValidateRoomCurrent(bool master)
  {
   MainFinishes();ValidateLuxuryCurrent(master,RoomOutput);ValidateDetailCirculation(master,RoomOutput);ValidateSignatureStairWalk(master,RoomOutput);
   if(!master)ValidateRoomFinishes();
  }
  public static void ValidateRoomMaster()
  {EditorSceneManager.OpenScene(AssetRoot+"/Review/CollisionBake.unity",OpenSceneMode.Single);mansion=GameObject.Find(ExpansionMansion.RootName).transform;ValidateRoomCurrent(true);Debug.Log("[MansionRoom] Master routes, amenities, stairs and hiding access passed.");}
  public static void RefineRoomPolish()
  {
   OpenPolish();RoomMaterials();roomPolish=mansion.Find(RoomName);roomReport=JsonUtility.FromJson<RoomReport>(File.ReadAllText(RoomOutput+"/room_changes.json"));
   // These upper cupboards belonged to the recovered kitchen layout and now
   // hang through the library portal, more than three metres above its floor.
   foreach(string id in new[]{"StaticMeshComponent0_4813","StaticMeshComponent0_4815"})Original(id).enabled=false;
   var chair=work.Find("Library desk chair");foreach(var r in chair.GetComponentsInChildren<MeshRenderer>())r.sharedMaterials=r.sharedMaterials.Select(m=>m.name.Contains("linen")||m.name.Contains("upholstery")?roomFabric:roomSatin).ToArray();
   RoomMorningDrapery();
   var supports=JsonUtility.FromJson<CollectionReport>(File.ReadAllText(RoomOutput+"/cushion_supports.json"));foreach(var placement in supports.placements){var b=FurnitureBounds(roomPolish.GetComponentsInChildren<Transform>().Single(t=>t.name==placement.name));placement.min=b.min;placement.max=b.max;}File.WriteAllText(RoomOutput+"/cushion_supports.json",JsonUtility.ToJson(supports,true));
   roomReport.changes.Add("Retired two orphaned overhead kitchen-cupboard visuals that projected through the library entrance; retained their out-of-reach collision and matched the existing writing chair to the fitted joinery.");
   var scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene();EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);AssetDatabase.SaveAssets();File.WriteAllText(RoomOutput+"/room_changes.json",JsonUtility.ToJson(roomReport,true));
   File.WriteAllText(RoomOutput+"/after_inspection.json",JsonUtility.ToJson(InspectPolish(),true));CaptureRoomViews("after");ValidateRoomCurrent(false);Debug.Log("[MansionRoom] Library remnants cleaned and room polish verified.");
  }
  static void ValidateRoomFinishes()
  {
   var result=JsonUtility.FromJson<RoomReport>(File.ReadAllText(RoomOutput+"/room_changes.json"));roomPolish=mansion.Find(RoomName);result.newColliders=roomPolish.GetComponentsInChildren<Collider>(true).Length;
   if(result.newColliders!=0)result.failures.Add("Visual pass added collision geometry");
   foreach(var r in roomPolish.GetComponentsInChildren<MeshRenderer>())if(r.sharedMaterials.Any(m=>!m||m.shader.name!="Universal Render Pipeline/Lit"))result.failures.Add("Missing finish on "+r.name);
   foreach(var t in roomPolish.GetComponentsInChildren<Transform>().Where(t=>t.name.StartsWith("Coordinated dining chair ")))
   {
    var target=t.name.Substring("Coordinated dining chair ".Length);var owner=LuxuryObject(target);var b=FurnitureBounds(owner);var actual=FurnitureBounds(t);
    if(actual.min.x<b.min.x-.015f||actual.max.x>b.max.x+.015f||actual.min.z<b.min.z-.015f||actual.max.z>b.max.z+.015f||actual.min.y<b.min.y-.015f||actual.max.y>b.max.y+.015f)result.failures.Add("Dining replacement exceeds retained chair footprint: "+target);
   }
   foreach(var t in roomPolish.GetComponentsInChildren<Transform>().Where(t=>t.name.EndsWith(" tailored fitted library")))
   {
    var b=FurnitureBounds(t);var old=FurnitureBounds(work.Find(t.name.Replace(" tailored fitted library","")));
    if(b.max.y>5.56f||b.min.y<UpperFloor-.01f)result.failures.Add("Library joinery outside floor/ceiling: "+t.name);
    if(b.min.x<old.min.x-.01f||b.max.x>old.max.x+.01f||b.min.z<old.min.z-.01f||b.max.z>old.max.z+.01f)result.failures.Add("Library joinery extends beyond retained footprint: "+t.name);
   }
   foreach(var r in roomPolish.GetComponentsInChildren<MeshRenderer>().Where(r=>r.name=="Morning room floor-length linen panel"))
   {var b=LocalBounds(r,mansion);if(b.min.y<MainY+.02f||b.max.y>.57f||b.min.x< -12.64f||b.max.x> -12.46f)result.failures.Add("Morning curtain outside its window recess");}
   var supports=JsonUtility.FromJson<CollectionReport>(File.ReadAllText(RoomOutput+"/cushion_supports.json"));foreach(var placement in supports.placements)if(Mathf.Abs(placement.supportGap-.002f)>.003f||placement.min==placement.max)result.failures.Add("Ungrounded cushion: "+placement.name);
   if(result.diningChairs!=6||result.fittedBookcases!=3||result.cushions!=6||result.draperyPanels!=6)result.failures.Add("Incomplete room refinements");
   foreach(string name in new[]{"Warm taupe upholstery - Flint Fabric076","Muted bronze velvet - Flint Fabric076","Floor length warm linen - Flint Fabric076"})
   {var mat=AssetDatabase.LoadAssetAtPath<Material>(RoomRoot+"/Materials/"+name+".mat");if(!mat||!mat.GetTexture("_BumpMap")||!mat.GetTexture("_MetallicGlossMap"))result.failures.Add("Missing Flint fabric PBR maps: "+name);}
   result.passed=result.failures.Count==0;File.WriteAllText(RoomOutput+"/room_finish_validation.json",JsonUtility.ToJson(result,true));if(!result.passed)throw new InvalidOperationException(string.Join("; ",result.failures));
  }
 }
}
#endif
