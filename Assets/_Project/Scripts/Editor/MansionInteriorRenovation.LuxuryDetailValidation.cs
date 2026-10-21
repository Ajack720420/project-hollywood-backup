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
  public static void ApplyLuxuryDetails()
  {
   OpenPolish();MainFinishes();Directory.CreateDirectory(DetailOutput);
   if(mansion.Find(DetailName))throw new InvalidOperationException("Detail pass already applied; refine the saved review in place.");
   DetailMaterials();detail=Group(mansion,DetailName);DetailSpa();DetailFlushDoors();DetailGuestSuite();DetailKitchen();Physics.SyncTransforms();
   DetailReflection("Spa local reflection",V(-48.25f,UpperFloor+2.10f,25.3f),V(7.5f,4.1f,7.6f));
   DetailReflection("Kitchen local reflection",V(-37.0f,MainY+2.10f,41.2f),V(14.8f,4.1f,8.0f));
   var scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene();EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);AssetDatabase.SaveAssets();
   CaptureLuxuryDetails();MainFinishes();ValidateLuxuryCurrent(false,DetailOutput);ValidateDetailDoors();ValidateDetailCirculation(false);
   Debug.Log("[MansionLuxuryDetail] Bathroom, guest suite, furniture, doors and kitchen details saved and validated.");
  }
  public static void CaptureLuxuryDetails()
  {
   OpenPolish();Directory.CreateDirectory(DetailOutput);File.WriteAllText(DetailOutput+"/after_inspection.json",JsonUtility.ToJson(InspectPolish(),true));
   DetailShot("after_spa",V(-49.8f,3.05f,22.4f),V(-46.1f,3.2f,26.2f));
   DetailShot("after_bath",V(-45.4f,3.05f,25.9f),V(-49.2f,2.8f,27.4f));
   DetailShot("after_kitchen",V(-30.5f,-1.95f,38.7f),V(-38,-2.1f,43));
   DetailShot("after_kitchen_range",V(-35.8f,-1.95f,42.25f),V(-31.8f,-1.6f,45.4f));
   DetailShot("after_library_door",V(-38.0f,3.05f,17.9f),V(-40.2f,2.9f,21.3f));
   DetailShot("after_guest",V(-37.1f,3.05f,10.7f),V(-39.2f,2.8f,7.5f));
   DetailShot("after_master",V(-45.9f,3.05f,20),V(-49.3f,2.8f,16.1f));
   DetailShot("after_dining",V(-46.5f,-1.95f,23.1f),V(-53.6f,-1.8f,25.7f));
  }
  [Serializable]class DetailDoorResult{public bool passed;public int doors,poses,corners;public List<string> failures=new List<string>();}
  static void ValidateDetailDoors()
  {
   var report=new DetailDoorResult();
   foreach(var door in mansion.GetComponentsInChildren<DoorInteractable>())
   {
    var leaf=door.GetComponentsInChildren<Transform>(true).SingleOrDefault(t=>t.name=="Tailored flush interior door visual");if(!leaf)continue;report.doors++;
    var original=leaf.parent.GetComponent<MeshFilter>().sharedMesh.bounds;original.Expand(.002f);var rotation=door.hingePivot.localRotation;
    if(!door.blockingCollider||leaf.GetComponentsInChildren<Collider>(true).Length!=0)report.failures.Add(door.name+" changed physical leaf");
    try
    {
     foreach(float pose in new[]{0f,.5f,1f})
     {
      door.hingePivot.localRotation=rotation*Quaternion.Euler(0,door.openAngleYaw*pose,0);Physics.SyncTransforms();report.poses++;
      foreach(var f in leaf.GetComponentsInChildren<MeshFilter>())
      {
       if(f.gameObject.isStatic)report.failures.Add(f.name+" marked static on moving door");var b=f.sharedMesh.bounds;
       for(int i=0;i<8;i++)
       {
        var p=b.center+Vector3.Scale(b.extents,V((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1));var local=leaf.parent.InverseTransformPoint(f.transform.TransformPoint(p));report.corners++;
        if(!original.Contains(local))report.failures.Add(door.name+" visual extends outside retained leaf at "+pose+": "+local);
       }
      }
     }
    }
    finally{door.hingePivot.localRotation=rotation;Physics.SyncTransforms();}
   }
   report.passed=report.doors==7&&report.failures.Count==0;File.WriteAllText(DetailOutput+"/flush_door_validation.json",JsonUtility.ToJson(report,true));if(!report.passed)throw new InvalidOperationException("Flush door checks: "+string.Join("; ",report.failures));
  }
  static void ValidateDetailCirculation(bool master,string outputRoot=null)
  {
   var report=new MansionChecks{scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene().path};var nav=BotNavigationWorld.BuildCollisionData();var registration=NavMesh.AddNavMeshData(nav);
   var doors=mansion.GetComponentsInChildren<DoorInteractable>();var rotations=doors.Select(d=>d.hingePivot.localRotation).ToArray();var cc=ExpansionKit.SweepCapsule();cc.skinWidth=.035f;
   try
   {
    for(int i=0;i<doors.Length;i++)doors[i].hingePivot.localRotation=rotations[i]*Quaternion.Euler(0,doors[i].openAngleYaw,0);Physics.SyncTransforms();
    foreach(var plan in new[]{
     ("Spa vanity approach",V(-48.31f,UpperFloor+.05f,20.25f),V(-46.20f,UpperFloor+.05f,24.05f)),
     ("Spa tub approach",V(-48.31f,UpperFloor+.05f,20.25f),V(-48.1f,UpperFloor+.05f,26.20f)),
     ("Guest queen foot aisle",V(-43.25f,UpperFloor+.05f,10.65f),V(-39.05f,UpperFloor+.05f,9.0f)),
     ("Kitchen range work aisle",V(-37,MainY+.05f,42.3f),V(-31.8f,MainY+.05f,43.5f)),
     ("Kitchen preparation aisle",V(-37,MainY+.05f,42.3f),V(-39.1f,MainY+.05f,43.4f))})
    {
     var row=new RouteCheck{name=plan.Item1,requested=plan.Item3};var start=mansion.TransformPoint(plan.Item2);var target=mansion.TransformPoint(plan.Item3);
     row.sampled=NavMesh.SamplePosition(start,out var a,.6f,NavMesh.AllAreas)&&NavMesh.SamplePosition(target,out _,.6f,NavMesh.AllAreas);var path=new NavMeshPath();
     if(row.sampled&&NavMesh.SamplePosition(target,out var b,.6f,NavMesh.AllAreas))
     {
      row.standing=mansion.InverseTransformPoint(b.position);row.standable=ProjectHollywood.Gameplay.GameplayPhysics.CanOccupy(b.position+Vector3.up*.03f,1.8f,.38f,null);
      row.complete=NavMesh.CalculatePath(a.position,b.position,NavMesh.AllAreas,path)&&path.status==NavMeshPathStatus.PathComplete;row.length=BotNavigationWorld.Length(path);
      if(row.complete)
      {
       cc.enabled=false;cc.transform.position=a.position+Vector3.up*.03f;cc.enabled=true;Physics.SyncTransforms();
       foreach(var corner in path.corners.Skip(1))
       {
        for(int step=0;step<800;step++){var delta=corner-cc.transform.position;delta.y=0;if(delta.magnitude<.05f)break;cc.Move(Vector3.ClampMagnitude(delta,.065f)+Vector3.down*.025f);}
        float error=Vector3.ProjectOnPlane(corner-cc.transform.position,Vector3.up).magnitude;report.loop.Add(new SweepCheck{target=mansion.InverseTransformPoint(corner),reached=mansion.InverseTransformPoint(cc.transform.position),error=error,passed=error<.15f});
        if(error>=.15f){report.failures.Add(plan.Item1+" physical movement blocked");break;}
       }
      }
     }
     if(!row.complete||!row.standable)report.failures.Add(plan.Item1+" inaccessible");report.routes.Add(row);
    }
   }
   finally{for(int i=0;i<doors.Length;i++)doors[i].hingePivot.localRotation=rotations[i];registration.Remove();UnityEngine.Object.DestroyImmediate(nav);UnityEngine.Object.DestroyImmediate(cc.gameObject);Physics.SyncTransforms();}
   report.passed=report.failures.Count==0;File.WriteAllText((outputRoot??DetailOutput)+(master?"/master_detail_routes.json":"/review_detail_routes.json"),JsonUtility.ToJson(report,true));if(!report.passed)throw new InvalidOperationException(string.Join("; ",report.failures));
  }
  public static void BakeLuxuryDetailNavigation()
  {BakeMasterCollisionNavigation();mansion=GameObject.Find(ExpansionMansion.RootName).transform;ValidateLuxuryCurrent(true,DetailOutput);ValidateDetailCirculation(true);Debug.Log("[MansionLuxuryDetail] Full master navigation and detail routes passed.");}
 }
}
#endif
