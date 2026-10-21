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
  public static void ApplySignaturePolish()
  {
   OpenPolish();MainFinishes();Directory.CreateDirectory(SignatureOutput);if(mansion.Find(SignatureName))throw new InvalidOperationException("Signature polish already applied.");
   SignatureMaterials();signature=Group(mansion,SignatureName);signatureChanges=new SignatureChangeReport();
   SignatureStairHall();SignatureWalkIn();SignatureHiddenFronts();SignatureLounges();Physics.SyncTransforms();
   foreach(var r in signature.GetComponentsInChildren<MeshRenderer>())if(r.name=="Continuous walnut handrail")r.sharedMaterial=signatureSatin;
   var scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene();EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);AssetDatabase.SaveAssets();
   File.WriteAllText(SignatureOutput+"/signature_changes.json",JsonUtility.ToJson(signatureChanges,true));CaptureSignaturePolish();ValidateSignatureCurrent(false);
   Debug.Log("[MansionSignature] Signature stair, fitted storage and lounge polish saved and validated.");
  }
  public static void CaptureSignaturePolish()
  {OpenPolish();Directory.CreateDirectory(SignatureOutput);File.WriteAllText(SignatureOutput+"/after_inspection.json",JsonUtility.ToJson(InspectPolish(),true));CaptureSignatureViews("after");}
  static void ValidateSignatureCurrent(bool collisionOnly)
  {
   MainFinishes();ValidateLuxuryCurrent(collisionOnly,SignatureOutput);ValidateDetailCirculation(collisionOnly,SignatureOutput);
   if(!collisionOnly)ValidateSignatureFinishes();ValidateSignatureStairWalk(collisionOnly);
  }
  [Serializable]class SignatureFinishResult{public bool passed;public int newColliders,hiddenFronts,treadInlays;public List<string> failures=new List<string>();}
  static void ValidateSignatureFinishes()
  {
   var report=new SignatureFinishResult();signature=mansion.Find(SignatureName);report.newColliders=signature.GetComponentsInChildren<Collider>(true).Length;
   if(report.newColliders!=0)report.failures.Add("Unexpected new collider in visual polish");
   var frontRoots=UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include,FindObjectsSortMode.None).Where(t=>t.name=="Full-height fitted hiding front").ToArray();report.hiddenFronts=frontRoots.Length;
   foreach(var root in frontRoots)
   {
    var spot=root.GetComponentInParent<HidingSpotInteractable>();if(!spot||spot.accessVolume)report.failures.Add("Invalid legacy hide owner");
    if(root.GetComponentsInChildren<Collider>(true).Length>0)report.failures.Add("Legacy hide physical shape changed");
    foreach(var r in root.GetComponentsInChildren<MeshRenderer>())
    {
     var b=LocalBounds(r,root);if(b.min.x<-.705f||b.max.x>.705f||b.min.z<-.345f||b.max.z>.365f)report.failures.Add("Fitted hiding front overhangs its retained footprint: "+r.name);
    }
   }
   report.treadInlays=signature.GetComponentsInChildren<MeshRenderer>().Count(r=>r.name=="Stair recessed champagne nosing");
   foreach(var r in signature.GetComponentsInChildren<MeshRenderer>())if(r.sharedMaterials.Any(m=>!m||m.shader.name!="Universal Render Pipeline/Lit"))report.failures.Add("Missing or wrong finish: "+r.name);
   if(report.hiddenFronts!=4||report.treadInlays!=28)report.failures.Add("Incomplete hiding fronts or stair nosings");
   report.passed=report.failures.Count==0;File.WriteAllText(SignatureOutput+"/signature_finish_validation.json",JsonUtility.ToJson(report,true));if(!report.passed)throw new InvalidOperationException(string.Join("; ",report.failures));
  }
  static void ValidateSignatureStairWalk(bool master,string outputRoot=null)
  {
   var report=new MansionChecks{scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene().path};var nav=BotNavigationWorld.BuildCollisionData();var registration=NavMesh.AddNavMeshData(nav);var cc=ExpansionKit.SweepCapsule();cc.skinWidth=.035f;
   try
   {
    var source=mansion.TransformPoint(V(-37.5f,MainY+.05f,19.3f));var target=mansion.TransformPoint(V(-37.3f,UpperFloor+.05f,27.6f));var path=new NavMeshPath();
    bool sampled=NavMesh.SamplePosition(source,out var a,.65f,NavMesh.AllAreas)&&NavMesh.SamplePosition(target,out _,.65f,NavMesh.AllAreas);
    if(!sampled||!NavMesh.SamplePosition(target,out var b,.65f,NavMesh.AllAreas)||!NavMesh.CalculatePath(a.position,b.position,NavMesh.AllAreas,path)||path.status!=NavMeshPathStatus.PathComplete)report.failures.Add("No complete stair route");
    else
    {
     report.routes.Add(new RouteCheck{name="Main floor to upper stair landing",sampled=true,complete=true,standable=true,length=BotNavigationWorld.Length(path),requested=V(-37.3f,UpperFloor+.05f,27.6f),standing=mansion.InverseTransformPoint(b.position)});
     foreach(var points in new[]{path.corners,path.corners.Reverse().ToArray()})
     {
      cc.enabled=false;cc.transform.position=points[0]+Vector3.up*.04f;cc.enabled=true;Physics.SyncTransforms();
      for(int cornerIndex=1;cornerIndex<points.Length;cornerIndex++)
      {
       var corner=points[cornerIndex];
       for(int i=0;i<1000;i++){var delta=corner-cc.transform.position;delta.y=0;if(delta.magnitude<.05f)break;cc.Move(Vector3.ClampMagnitude(delta,.055f)+Vector3.down*.035f);}
       for(int settle=0;settle<24&&!cc.isGrounded;settle++)cc.Move(Vector3.down*.035f);
       // Navigation corners approximate sloped steps. Require real ground contact
       // and allow the controller's authored step height at intermediate corners;
       // the final landing must still match its actual floor within 18 cm.
       float horizontal=Vector3.ProjectOnPlane(corner-cc.transform.position,Vector3.up).magnitude;float height=Mathf.Abs(corner.y-cc.transform.position.y);
       float heightLimit=cornerIndex==points.Length-1?.18f:cc.stepOffset+.01f;bool passed=horizontal<.16f&&height<heightLimit&&cc.isGrounded;
       report.loop.Add(new SweepCheck{target=mansion.InverseTransformPoint(corner),reached=mansion.InverseTransformPoint(cc.transform.position),error=Mathf.Max(horizontal,height),passed=passed});
       if(!passed){report.failures.Add("Stair sweep stopped at "+mansion.InverseTransformPoint(cc.transform.position)+" toward "+mansion.InverseTransformPoint(corner)+" grounded="+cc.isGrounded+" height="+height+" limit="+heightLimit);break;}
      }
     }
    }
   }
   finally{registration.Remove();UnityEngine.Object.DestroyImmediate(nav);UnityEngine.Object.DestroyImmediate(cc.gameObject);Physics.SyncTransforms();}
   report.passed=report.failures.Count==0;File.WriteAllText((outputRoot??SignatureOutput)+(master?"/master_stair_walk.json":"/review_stair_walk.json"),JsonUtility.ToJson(report,true));if(!report.passed)throw new InvalidOperationException(string.Join("; ",report.failures));
  }
  public static void ValidateSignatureMaster()
  {EditorSceneManager.OpenScene(AssetRoot+"/Review/CollisionBake.unity",OpenSceneMode.Single);mansion=GameObject.Find(ExpansionMansion.RootName).transform;ValidateSignatureCurrent(true);Debug.Log("[MansionSignature] Full master circulation and both stair directions passed.");}
  public static void InspectSignatureStairMotion()
  {OpenPolish();ValidateSignatureStairWalk(false);Debug.Log("[MansionSignature] Ascending and descending physical stair motion passed.");}
  public static void RefineSignaturePolish()
  {
   OpenPolish();SignatureMaterials();signature=mansion.Find(SignatureName);
   foreach(var root in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include,FindObjectsSortMode.None).Where(t=>t.name=="Full-height fitted hiding front"))
   foreach(var r in root.GetComponentsInChildren<MeshRenderer>())if(r.name=="Fitted hiding full-height carcass"||r.name=="Fitted hiding flush upper panel")r.sharedMaterial=signaturePaint;
   var master=mansion.Find(MansionClosetsName).GetComponentsInChildren<HidingSpotInteractable>().Single(s=>s.spotDisplayName=="Master walk-in closet");
   var bay=master.GetComponentsInChildren<Transform>().Single(t=>t.name=="Recessed smoked oak storage bay");var light=bay.GetComponentInChildren<Light>();light.transform.localPosition=V(0,2.85f,.90f);light.intensity=1.15f;light.spotAngle=155;light.innerSpotAngle=130;light.range=4.5f;
   var dressingLight=mansion.GetComponentsInChildren<Light>().Single(l=>l.name=="Dressing room recessed downlight");dressingLight.intensity=4;dressingLight.spotAngle=135;dressingLight.innerSpotAngle=105;
   // The previous fixture grazed the retained column. Center it over the
   // coffee table and remove the close point-light hotspot on the column.
   var luxuryRoot=mansion.Find(LuxuryName);luxuryRoot.Find("Morning room statement pendant").localPosition=V(1.30f,0,-.30f);
   foreach(var morningLight in mansion.GetComponentsInChildren<Light>().Where(l=>l.name=="Morning pendant soft bounce"))
   {morningLight.transform.position=mansion.TransformPoint(V(-18.2f,-.7f,20.9f));morningLight.intensity=.38f;}
   var morningBounce=luxuryRoot.Find("Morning room architectural ceiling").GetComponentsInChildren<Light>().Single(l=>l.name=="Concealed ceiling bounce");morningBounce.transform.localPosition=V(-18.2f,-.9875f,21.8f);morningBounce.intensity=.45f;
   var scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene();EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);AssetDatabase.SaveAssets();
   CaptureSignaturePolish();ValidateSignatureCurrent(false);Debug.Log("[MansionSignature] Fitted wall fronts, softer wardrobe lighting and current circulation validated.");
  }
 }
}
#endif
