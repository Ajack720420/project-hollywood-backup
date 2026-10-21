#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using ProjectHollywood.Editor.Expansion;
using ProjectHollywood.Interaction;
using ProjectHollywood.Player;

namespace ProjectHollywood.Editor
{
 public static partial class MansionInteriorRenovation
 {
  public static void ConnectArcadeEscapeAndValidate()
  {
   OpenPolish();MainFinishes();mainLayout=mansion.Find(MainLayoutName);
   if(mainLayout.Find("Arcade north escape outer wall left"))throw new InvalidOperationException("Arcade escape connection already exists.");
   var originalWall=Original("StaticMeshComponent0_5203");originalWall.gameObject.SetActive(false);
   MainPortal("Arcade north escape outer wall",new Vector2(-31.96f,3.67f),new Vector2(-27.89f,3.67f),-29.8f,2.0f);
   // The north-east aisle is already clear behind this opening; retain the complete arcade shell.
   foreach(float x in new[]{-30.84f,-28.76f})Box(mainLayout,"Arcade inner passage walnut jamb",V(x,MainY+1.25f,.61f),V(.08f,2.5f,.20f),walnut,false);
   Box(mainLayout,"Arcade inner passage lintel",V(-29.8f,MainY+2.52f,.61f),V(2.16f,.10f,.20f),walnut,false);
   Box(mainLayout,"Arcade passage level threshold",V(-29.8f,MainY+.016f,2.1f),V(2.0f,.032f,3.4f),oak,true);
   var oldWork=work;work=mainLayout;LightAt("Arcade escape passage practical",V(-29.8f,-1.20f,2.0f),1.5f,4.0f);work=oldWork;
   SaveMainReview();ValidateMansionClosets();ValidateMainFloor(false);ValidateArcadeEscapeLoop();ExportClosetSceneIdentities();
   CaptureMainFloor();CaptureModernArchitecturalClosets();GroundShot("after_arcade_escape",V(-29.8f,-1.95f,5.5f),V(-29.8f,-1.95f,-3));
   GroundShot("after_basketball",V(-34.8f,-1.95f,-12),V(-29.9f,-1.9f,-17));
   ExportPlayableClosetPrefabs();
  }
  static void ExportPlayableClosetPrefabs()
  {
   string folder=AssetRoot+"/Review/PlayableClosets";Directory.CreateDirectory(folder);AssetDatabase.Refresh();
   foreach(var old in new[]{"Master_dressing_closet","Guest_bedroom_closet","Morning_room_linen_closet","West_reading_room_storage_closet"})AssetDatabase.DeleteAsset(folder+"/"+old+".prefab");
   foreach(var spot in mansion.Find(MansionClosetsName).GetComponentsInChildren<HidingSpotInteractable>())PrefabUtility.SaveAsPrefabAsset(spot.gameObject,folder+"/"+spot.spotDisplayName.Replace(" ","_")+".prefab");
   AssetDatabase.SaveAssets();
  }
  public static void CompleteArcadeNorthConnection()
  {
   OpenPolish();ModernClosetFinishes();mainLayout=mansion.Find(MainLayoutName);
   if(mainLayout.Find("Arcade approach gallery opening left"))throw new InvalidOperationException("Gallery opening already completed.");
   Original("StaticMeshComponent0_4926").gameObject.SetActive(false);
   MainPortal("Arcade approach gallery opening",new Vector2(-36.3f,13.32f),new Vector2(-27.9f,13.32f),-29.8f,2.0f);
   var floor=mainLayout.Find("Arcade passage level threshold");floor.localPosition=V(-29.8f,MainY+.016f,.2f);var size=V(2,.032f,7.2f);floor.GetComponent<MeshFilter>().sharedMesh=BoxMesh(size,2);floor.GetComponent<BoxCollider>().size=size;
   SaveMainReview();ValidateMansionClosets();ValidateMainFloor(false);ValidateArcadeEscapeLoop();ExportClosetSceneIdentities();ExportPlayableClosetPrefabs();
   CaptureMainFloor();CaptureModernArchitecturalClosets();
   GroundShot("after_arcade_escape",V(-29.8f,-1.95f,16),V(-29.8f,-1.95f,-3));
   GroundShot("after_basketball",V(-34.8f,-1.95f,-12),V(-29.9f,-1.9f,-17));
  }
  [Serializable]class ArcadeLoopReport {public bool passed;public List<RouteCheck> routes=new List<RouteCheck>();public List<SweepCheck> corners=new List<SweepCheck>();public List<string> failures=new List<string>();}
  static void ValidateArcadeEscapeLoop(string outputRoot=null)
  {
   var report=new ArcadeLoopReport();var nav=BotNavigationWorld.BuildCollisionData();var registration=NavMesh.AddNavMeshData(nav);
   var doors=UnityEngine.Object.FindObjectsByType<DoorInteractable>();var rotations=doors.Select(d=>d.hingePivot.localRotation).ToArray();var cc=ExpansionKit.SweepCapsule();cc.skinWidth=.035f;
   try
   {
    foreach(var d in doors)d.hingePivot.localRotation*=Quaternion.Euler(0,d.openAngleYaw,0);Physics.SyncTransforms();
    var stops=new[]{V(-29.8f,-3.56f,5.1f),V(-32,-3.56f,-16.1f),V(-26.4f,-3.56f,-13.4f),V(-29.8f,-3.56f,5.1f)};
    cc.enabled=false;cc.transform.position=mansion.TransformPoint(stops[0]);cc.enabled=true;Physics.SyncTransforms();
    for(int i=1;i<stops.Length;i++)
    {
     var requested=mansion.TransformPoint(stops[i]);var route=new RouteCheck{name="Arcade escape loop leg "+i,requested=stops[i]};
     route.sampled=NavMesh.SamplePosition(requested,out var end,.5f,NavMesh.AllAreas);NavMesh.SamplePosition(cc.transform.position,out var from,.5f,NavMesh.AllAreas);
     var path=new NavMeshPath();route.complete=route.sampled&&NavMesh.CalculatePath(from.position,end.position,NavMesh.AllAreas,path)&&path.status==NavMeshPathStatus.PathComplete;route.length=BotNavigationWorld.Length(path);
     if(route.complete)
     {
      foreach(var corner in path.corners.Skip(1))
      {
       for(int step=0;step<900;step++){var delta=corner-cc.transform.position;delta.y=0;if(delta.magnitude<.04f)break;cc.Move(Vector3.ClampMagnitude(delta,.055f)+Vector3.down*.025f);}
       var error=Vector3.ProjectOnPlane(corner-cc.transform.position,Vector3.up).magnitude;report.corners.Add(new SweepCheck{target=mansion.InverseTransformPoint(corner),reached=mansion.InverseTransformPoint(cc.transform.position),error=error,passed=error<.15f});
       if(error>=.15f){report.failures.Add("Physical arcade route blocked at "+mansion.InverseTransformPoint(cc.transform.position)+" toward "+mansion.InverseTransformPoint(corner));break;}
      }
     }
     route.standable=Vector3.ProjectOnPlane(cc.transform.position-requested,Vector3.up).magnitude<.15f;
     report.routes.Add(route);if(!route.complete||!route.standable)report.failures.Add(route.name+" failed");if(report.failures.Count>0)break;
    }
   }
   finally{UnityEngine.Object.DestroyImmediate(cc.gameObject);for(int i=0;i<doors.Length;i++)doors[i].hingePivot.localRotation=rotations[i];registration.Remove();UnityEngine.Object.DestroyImmediate(nav);Physics.SyncTransforms();}
   report.passed=report.failures.Count==0;File.WriteAllText((outputRoot??MainOutput)+(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name=="CollisionBake"?"/master_arcade_escape_loop_validation.json":"/arcade_escape_loop_validation.json"),JsonUtility.ToJson(report,true));if(!report.passed)throw new InvalidOperationException(string.Join("; ",report.failures));
  }
 }
}
#endif
