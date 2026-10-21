#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using ProjectHollywood.Editor.Expansion;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using ProjectHollywood.Player;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProjectHollywood.Editor
{
 public static partial class MansionInteriorRenovation
 {
  const string MansionClosetsName="Mansion playable closets — bedrooms and storage";
  [Serializable] public class ClosetGeometryCheck
  {
   public string name;
   public Vector3 position,entry,inside;
   public bool sharedNetworkObject,entrySupported,insideSupported,entryClear,insideClear;
   public bool doorOutsideInteraction,hideOutsideRejected,hideInsideInteraction,sideInteractionRejected;
   public bool closedBlocks,openEnters,openExits,doorSweepClear,pbrMaterials;
   public float closedError,entryError,exitError;
   public List<string> blockers=new List<string>();
  }
  [Serializable] public class ClosetGeometryReport
  {
   public bool passed;
   public List<ClosetGeometryCheck> closets=new List<ClosetGeometryCheck>();
   public List<string> failures=new List<string>();
  }

  static void MainFinishes()
  {
   ivory=ExistingMaterial("Warm mineral plaster");walnut=ExistingMaterial("Walnut joinery");
   oak=ExistingMaterial("Smoked oak");linen=ExistingMaterial("Linen upholstery");
   wool=ExistingMaterial("Muted moss wool");brass=ExistingMaterial("Aged brass");
   ceiling=ExistingMaterial("Ceiling chalk");glow=ExistingMaterial("Warm opal diffuser");
  }

  static void SaveMainReview()
  {
   Physics.SyncTransforms();var scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene();
   EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
   var closets=mansion.Find(MansionClosetsName);
   if(closets)
   {
    var validate=typeof(NetworkObject).GetMethod("OnValidate",BindingFlags.Instance|BindingFlags.NonPublic);
    foreach(var net in closets.GetComponentsInChildren<NetworkObject>()){validate.Invoke(net,null);EditorUtility.SetDirty(net);}
    EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
   }
   AssetDatabase.SaveAssets();
  }

  static bool ClosetFloor(Vector3 point)
  {
   return Physics.RaycastAll(point+Vector3.up*.15f,Vector3.down,.5f,~0,QueryTriggerInteraction.Ignore)
    .Any(hit=>hit.normal.y>.8f&&Mathf.Abs(hit.point.y-point.y)<.15f);
  }
  static float ClosetWalk(CharacterController cc,Vector3 from,Vector3 to)
  {
   cc.enabled=false;cc.transform.position=from;cc.enabled=true;Physics.SyncTransforms();
   for(int i=0;i<100;i++){var delta=to-cc.transform.position;delta.y=0;if(delta.magnitude<.035f)break;cc.Move(Vector3.ClampMagnitude(delta,.045f)+Vector3.down*.02f);}
   return Vector3.ProjectOnPlane(cc.transform.position-to,Vector3.up).magnitude;
  }
  static void ValidateMansionClosets(string outputRoot=null)
  {
   var report=new ClosetGeometryReport();var cc=ExpansionKit.SweepCapsule();cc.skinWidth=.035f;
   var actorRoot=new GameObject("Temporary closet access actor");actorRoot.AddComponent<NetworkObject>();
   Group(actorRoot.transform,"HunterVisual");Group(actorRoot.transform,"SurvivorVisual");var actor=actorRoot.AddComponent<NetworkPlayerCharacter>();
   actorRoot.transform.position=V(900,20,-700);
   try
   {
    foreach(var spot in mansion.Find(MansionClosetsName).GetComponentsInChildren<HidingSpotInteractable>())
    {
     var door=spot.GetComponentInChildren<BuiltInClosetDoor>();var row=new ClosetGeometryCheck{name=spot.spotDisplayName,position=mansion.InverseTransformPoint(spot.transform.position),entry=mansion.InverseTransformPoint(spot.entryPoint.position),inside=mansion.InverseTransformPoint(spot.hiddenPoint.position)};
     var net=spot.GetComponent<NetworkObject>();row.sharedNetworkObject=net&&door.GetComponentInParent<NetworkObject>()==net&&spot.GetComponentsInChildren<NetworkObject>(true).Length==1;
     row.entrySupported=ClosetFloor(spot.entryPoint.position);row.insideSupported=ClosetFloor(spot.hiddenPoint.position);
     row.entryClear=GameplayPhysics.CanOccupy(spot.entryPoint.position,1.8f,.38f,null);
     row.insideClear=GameplayPhysics.CanOccupy(spot.hiddenPoint.position,1.8f,.38f,null);
     actorRoot.transform.position=spot.entryPoint.position;Physics.SyncTransforms();row.doorOutsideInteraction=door.CanInteract(actor);row.hideOutsideRejected=!spot.CanInteract(actor);
     actorRoot.transform.position=spot.hiddenPoint.position;Physics.SyncTransforms();row.hideInsideInteraction=spot.CanInteract(actor);
     actorRoot.transform.position=door.transform.TransformPoint(V(door.openingWidth/2+.6f,.05f,.5f));Physics.SyncTransforms();row.sideInteractionRejected=!spot.CanInteract(actor)&&!door.CanInteract(actor);
     actorRoot.transform.position=V(900,20,-700);
     door.PreviewPose(false);Physics.SyncTransforms();row.closedError=ClosetWalk(cc,spot.entryPoint.position,spot.hiddenPoint.position);row.closedBlocks=row.closedError>.5f;
     door.PreviewPose(true);Physics.SyncTransforms();row.entryError=ClosetWalk(cc,spot.entryPoint.position,spot.hiddenPoint.position);row.openEnters=row.entryError<.1f&&Mathf.Abs(cc.transform.position.y-spot.hiddenPoint.position.y)<.15f;
     row.exitError=ClosetWalk(cc,spot.hiddenPoint.position,spot.entryPoint.position);row.openExits=row.exitError<.1f&&Mathf.Abs(cc.transform.position.y-spot.entryPoint.position.y)<.15f;
     cc.enabled=false;cc.transform.position=V(900,20,-700);
     row.doorSweepClear=true;
     for(int angle=0;angle<=90;angle+=5)
     {
      for(int i=0;i<door.leafPivots.Length;i++)
       if(door.slideLeaves)door.leafPivots[i].localPosition=Vector3.Lerp(door.closedLocalPositions[i],door.openLocalPositions[i],angle/90f);
       else door.leafPivots[i].localRotation=Quaternion.Euler(0,door.closedYaw[i]+door.openYaw[i]*angle/90f,0);
      Physics.SyncTransforms();
      foreach(var leaf in door.leafPivots)
      foreach(var c in leaf.GetComponentsInChildren<BoxCollider>())
      {
       var centre=c.transform.TransformPoint(c.center);var half=Vector3.Scale(c.size,c.transform.lossyScale)*.5f;
       foreach(var other in Physics.OverlapBox(centre,half*.97f,c.transform.rotation,~0,QueryTriggerInteraction.Ignore))
       {
        if(other==c||other.transform.IsChildOf(door.transform))continue;
        if(Physics.ComputePenetration(c,c.transform.position,c.transform.rotation,other,other.transform.position,other.transform.rotation,out _,out var distance)&&distance>.009f)
        {row.doorSweepClear=false;var label=angle+"deg: "+other.name+" penetration="+distance.ToString("F4");if(!row.blockers.Contains(label))row.blockers.Add(label);}
       }
      }
      if(!GameplayPhysics.CanOccupy(spot.entryPoint.position,1.8f,.38f,null)||!GameplayPhysics.CanOccupy(spot.hiddenPoint.position,1.8f,.38f,null))row.doorSweepClear=false;
     }
     door.PreviewPose(false);Physics.SyncTransforms();
     row.pbrMaterials=spot.GetComponentsInChildren<MeshRenderer>().All(r=>r.sharedMaterials.All(m=>m&&m.shader&&m.shader.name=="Universal Render Pipeline/Lit"))&&walnut.GetTexture("_BumpMap")&&oak.GetTexture("_BumpMap");
     var booleans=typeof(ClosetGeometryCheck).GetFields().Where(f=>f.FieldType==typeof(bool));
     foreach(var flag in booleans)if(!(bool)flag.GetValue(row))report.failures.Add(row.name+": "+flag.Name);
     report.closets.Add(row);
    }
   }
   finally{UnityEngine.Object.DestroyImmediate(cc.gameObject);UnityEngine.Object.DestroyImmediate(actorRoot);Physics.SyncTransforms();}
   report.passed=report.closets.Count==4&&report.failures.Count==0;
   File.WriteAllText((outputRoot??MainOutput)+"/closet_geometry_validation.json",JsonUtility.ToJson(report,true));
   if(!report.passed)throw new InvalidOperationException("Mansion closet validation failed: "+string.Join("; ",report.failures));
  }
  [Serializable]public class ClosetIdentity {public string name,globalId;public uint hash;}
  [Serializable]public class ClosetIdentityReport {public List<ClosetIdentity> identities=new List<ClosetIdentity>();}
  static uint NgoHash(string value)
  {
   var type=typeof(NetworkObject).Assembly.GetType("Unity.Netcode.XXHash",true);
   var method=type.GetMethod("Hash32",BindingFlags.Static|BindingFlags.Public,null,new[]{typeof(string)},null);
   return (uint)method.Invoke(null,new object[]{value});
  }
  static void ExportClosetSceneIdentities()
  {
   var report=new ClosetIdentityReport();var field=typeof(NetworkObject).GetField("GlobalObjectIdHash",BindingFlags.Instance|BindingFlags.NonPublic);
   foreach(var net in mansion.Find(MansionClosetsName).GetComponentsInChildren<NetworkObject>())
   {var id=GlobalObjectId.GetGlobalObjectIdSlow(net).ToString();var hash=(uint)field.GetValue(net);if(hash!=NgoHash(id))throw new InvalidOperationException("Saved closet NGO identity does not match Unity's GlobalObjectId: "+net.name);report.identities.Add(new ClosetIdentity{name=net.name,globalId=id,hash=hash});}
   File.WriteAllText(MainOutput+"/review_closet_network_ids.json",JsonUtility.ToJson(report,true));
  }
  public static void ValidateMansionLayoutAndHiding()
  {OpenPolish();ModernClosetFinishes();ValidateMansionClosets();ValidateMainFloor(false);ValidateArcadeEscapeLoop();ExportClosetSceneIdentities();CaptureMainFloor();CaptureModernArchitecturalClosets();}
  public static void InspectArcadeRoutesAndCapture()
  {
   OpenPolish();MainFinishes();ExportClosetSceneIdentities();
   var nav=BotNavigationWorld.BuildCollisionData();var registration=UnityEngine.AI.NavMesh.AddNavMeshData(nav);
   var doors=UnityEngine.Object.FindObjectsByType<DoorInteractable>();var rotations=doors.Select(d=>d.hingePivot.localRotation).ToArray();
   var lines=new List<string>();
   try
   {
    foreach(var door in doors)door.hingePivot.localRotation*=Quaternion.Euler(0,door.openAngleYaw,0);Physics.SyncTransforms();
    foreach(var door in doors){var p=mansion.InverseTransformPoint(door.blockingCollider.bounds.center);if(p.z<6&&p.y<0)lines.Add("Door "+door.name+" centre="+p+" hinge="+mansion.InverseTransformPoint(door.hingePivot.position));}
    UnityEngine.AI.NavMesh.SamplePosition(mansion.TransformPoint(V(-31,-3.57f,19)),out var start,.6f,UnityEngine.AI.NavMesh.AllAreas);
    foreach(var point in new[]{V(-29.8f,-3.57f,5),V(-29.8f,-3.57f,2),V(-29.8f,-3.57f,-1),V(-39.8f,-3.57f,2),V(-32,-3.57f,-16.1f),V(-39.8f,-3.57f,-4.7f)})
    {
     var p=mansion.TransformPoint(point);var sampled=UnityEngine.AI.NavMesh.SamplePosition(p,out var hit,2,UnityEngine.AI.NavMesh.AllAreas);
     var path=new UnityEngine.AI.NavMeshPath();UnityEngine.AI.NavMesh.CalculatePath(start.position,hit.position,UnityEngine.AI.NavMesh.AllAreas,path);
     lines.Add(point+" sampled="+sampled+" closest="+mansion.InverseTransformPoint(hit.position)+" status="+path.status+" path="+string.Join(" -> ",path.corners.Select(c=>mansion.InverseTransformPoint(c).ToString("F3"))));
     lines.Add("Blockers="+string.Join(" | ",Physics.OverlapCapsule(p+Vector3.up*.42f,p+Vector3.up*1.4f,.38f,~0,QueryTriggerInteraction.Ignore).Select(c=>c.name)));
    }
    var rayFrom=mansion.TransformPoint(V(-29.8f,-2.6f,19));var rayTo=mansion.TransformPoint(V(-29.8f,-2.6f,-3));
    foreach(var hit in Physics.RaycastAll(rayFrom,(rayTo-rayFrom).normalized,22,~0,QueryTriggerInteraction.Ignore))lines.Add("Passage obstruction="+hit.collider.name+" at="+mansion.InverseTransformPoint(hit.point)+" bounds="+mansion.InverseTransformPoint(hit.collider.bounds.center)+" size="+hit.collider.bounds.size);
   }
   finally{for(int i=0;i<doors.Length;i++)doors[i].hingePivot.localRotation=rotations[i];registration.Remove();UnityEngine.Object.DestroyImmediate(nav);Physics.SyncTransforms();}
   File.WriteAllLines(MainOutput+"/arcade_route_inspection.txt",lines);ExportPlayableClosetPrefabs();
   if(SystemInfo.graphicsDeviceType!=UnityEngine.Rendering.GraphicsDeviceType.Null){CaptureMainFloor();CaptureModernArchitecturalClosets();}
  }
  public static void HashFinalMansionClosetIdentities()
  {
   var report=JsonUtility.FromJson<ClosetIdentityReport>(File.ReadAllText(MainOutput+"/master_closet_network_id_requests.json"));
   foreach(var row in report.identities)row.hash=NgoHash(row.globalId);
   if(report.identities.Count!=4||report.identities.Any(r=>r.hash==0)||report.identities.Select(r=>r.hash).Distinct().Count()!=4)throw new InvalidOperationException("Invalid final closet identities.");
   File.WriteAllText(MainOutput+"/master_closet_network_ids.json",JsonUtility.ToJson(report,true));
  }
 }
}
#endif
