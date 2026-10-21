#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
  [Serializable] public class RouteCheck {public string name;public bool sampled,complete,standable;public float length;public Vector3 requested,standing;}
  [Serializable] public class SweepCheck {public Vector3 target,reached;public float error;public bool passed;}
  [Serializable] public class MansionChecks {public string scene;public bool passed;public int missingMaterials,marbleFloorSlots,renderers,colliders;public List<RouteCheck> routes=new List<RouteCheck>();public List<SweepCheck> loop=new List<SweepCheck>();public List<string> failures=new List<string>();}
  static (string,Vector3)[] Destinations()=>new[]{
   ("Great hall start",V(-31,-3.59f,19)),("Original stair landing",V(-37.3f,1.43f,27.6f)),
   ("Central upper gallery",V(-43.2f,1.43f,18)),("Master bedroom",V(-46.15f,1.43f,19.5f)),
   ("Dressing and reading nook",V(-46.2f,1.43f,10.5f)),("Guest bedroom",V(-40.4f,1.43f,10.6f)),
   ("Library",V(-40.4f,1.43f,18)),("Landing study",V(-42.6f,1.43f,24.4f)),
   ("Gallery lounge",V(-34.5f,1.43f,17.8f)),("Glazed conservatory",V(-34.7f,1.53f,10.7f)),
   ("Original bathroom",V(-49.0f,1.43f,24.7f)),
   ("Music studio workstation approach",V(-41.1f,1.43f,23.15f)),
   ("Music studio record console approach",V(-42.5f,1.43f,27.5f)),
   ("Foyer shoe bench approach",V(-14.3f,-3.59f,37.1f))};
  public static void FinalizeReview()
  {
   var scene=EditorSceneManager.OpenScene(ReviewPath,OpenSceneMode.Single);mansion=GameObject.Find(ExpansionMansion.RootName).transform;work=mansion.Find(RenovationName);
   if(!work)throw new InvalidOperationException("Apply renovation first.");
   foreach(var t in work.GetComponentsInChildren<Transform>(true).Where(t=>t.name=="Furniture collision"))
   {var parent=t.parent.lossyScale;t.localScale=V(1/parent.x,1/parent.y,1/parent.z);}
   var hiding=UnityEngine.Object.FindObjectsByType<HidingSpotInteractable>(FindObjectsInactive.Include).First(h=>h.spotDisplayName.Contains("upstairs"));
   hiding.transform.SetPositionAndRotation(mansion.TransformPoint(V(-29.02f,UpperFloor,19.65f)),mansion.rotation*Quaternion.Euler(0,270,0));
   hiding.spotDisplayName="Mansion upstairs gallery armoire";hiding.name="HidingSpot_Mansion_upstairs_gallery_armoire";
   foreach(var r in mansion.GetComponentsInChildren<MeshRenderer>(true).Where(r=>r.name.Contains("Chandelier")&&LocalBounds(r,mansion).min.y>2))r.gameObject.SetActive(false);
   EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);AssetDatabase.SaveAssets();
   ValidateCurrent("review_validation.json",false);
  }
  public static void ValidateReview()
  {EditorSceneManager.OpenScene(ReviewPath,OpenSceneMode.Single);mansion=GameObject.Find(ExpansionMansion.RootName).transform;ValidateCurrent("review_validation.json",false);}
  static void ValidateCurrent(string filename,bool collisionOnly)
  {
   var check=new MansionChecks{scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene().path};
   foreach(var r in mansion.GetComponentsInChildren<MeshRenderer>())
   {
    check.renderers++;if(r.sharedMaterials.Any(m=>!m||!m.shader))check.missingMaterials++;
    var b=LocalBounds(r,mansion);if(r.name.Contains("Mansion_02_Floor")&&b.max.y<1.6f)check.marbleFloorSlots+=r.sharedMaterials.Count(m=>m&&m.name.Contains("Marble"));
   }
   check.colliders=mansion.GetComponentsInChildren<Collider>().Count(c=>c.enabled&&!c.isTrigger);
   var nav=BotNavigationWorld.BuildCollisionData();if(!nav)throw new InvalidOperationException("No collision navigation");var registration=NavMesh.AddNavMeshData(nav);
   var doors=UnityEngine.Object.FindObjectsByType<DoorInteractable>(FindObjectsInactive.Include);var rotations=doors.Select(d=>d.hingePivot.localRotation).ToArray();
   try
   {
    foreach(var d in doors)if(d.hingePivot)d.hingePivot.localRotation*=Quaternion.Euler(0,d.openAngleYaw,0);Physics.SyncTransforms();
    var from=mansion.TransformPoint(Destinations()[0].Item2);if(!NavMesh.SamplePosition(from,out var start,.7f,NavMesh.AllAreas))check.failures.Add("Great hall starting point is not navigable");
    foreach(var (name,local) in Destinations())
    {
     var requested=mansion.TransformPoint(local);var r=new RouteCheck{name=name,requested=local};
     r.sampled=NavMesh.SamplePosition(requested,out var target,.65f,NavMesh.AllAreas)&&Mathf.Abs(target.position.y-requested.y)<.45f;
     if(r.sampled){r.standing=mansion.InverseTransformPoint(target.position);r.standable=ProjectHollywood.Gameplay.GameplayPhysics.CanOccupy(target.position+Vector3.up*.03f,1.8f,.38f,null);var p=new NavMeshPath();r.complete=NavMesh.CalculatePath(start.position,target.position,NavMesh.AllAreas,p)&&p.status==NavMeshPathStatus.PathComplete;r.length=BotNavigationWorld.Length(p);}
     if(!r.sampled||!r.complete||!r.standable)check.failures.Add(name+": sampled="+r.sampled+", complete="+r.complete+", standable="+r.standable);check.routes.Add(r);
    }
    // The real player-sized CharacterController follows the closed upstairs loop through every opening.
    var cc=ExpansionKit.SweepCapsule();cc.skinWidth=.035f;var points=new[]{V(-43.25f,1.45f,17.8f),V(-39.1f,1.45f,17.8f),V(-34.5f,1.45f,17.8f),V(-32.35f,1.45f,17.8f),V(-32.35f,1.45f,14.7f),V(-32.35f,1.55f,11),V(-34.8f,1.55f,10.65f),V(-37.5f,1.45f,10.65f),V(-40.4f,1.45f,10.65f),V(-43.25f,1.45f,10.65f),V(-43.25f,1.45f,17.8f)};
    try
    {
     cc.enabled=false;cc.transform.position=mansion.TransformPoint(points[0]);cc.enabled=true;Physics.SyncTransforms();
     for(int j=1;j<points.Length;j++)
     {var target=mansion.TransformPoint(points[j]);for(int i=0;i<600;i++){var delta=target-cc.transform.position;delta.y=0;if(delta.magnitude<.07f)break;cc.Move(Vector3.ClampMagnitude(delta,.09f)+Vector3.down*.04f);}var reached=mansion.InverseTransformPoint(cc.transform.position);float error=Vector2.Distance(new Vector2(reached.x,reached.z),new Vector2(points[j].x,points[j].z));check.loop.Add(new SweepCheck{target=points[j],reached=reached,error=error,passed=error<.2f});if(error>=.2f){check.failures.Add("Loop sweep blocked before "+points[j]+" at "+reached);break;}}
    }finally{UnityEngine.Object.DestroyImmediate(cc.gameObject);}
    foreach(var h in UnityEngine.Object.FindObjectsByType<HidingSpotInteractable>(FindObjectsInactive.Include))
    {
     if(!h.name.Contains("Mansion")||!h.entryPoint)continue;var r=new RouteCheck{name=h.spotDisplayName+" exit",requested=mansion.InverseTransformPoint(h.entryPoint.position)};
     r.sampled=NavMesh.SamplePosition(h.entryPoint.position,out var target,.65f,NavMesh.AllAreas);r.standable=ProjectHollywood.Gameplay.GameplayPhysics.CanOccupy(h.entryPoint.position,1.8f,.38f,null);if(r.sampled){r.standing=mansion.InverseTransformPoint(target.position);var p=new NavMeshPath();r.complete=NavMesh.CalculatePath(start.position,target.position,NavMesh.AllAreas,p)&&p.status==NavMeshPathStatus.PathComplete;r.length=BotNavigationWorld.Length(p);}if(!r.complete||!r.standable)check.failures.Add(h.spotDisplayName+" exit blocked");check.routes.Add(r);
    }
   }
   finally{for(int i=0;i<doors.Length;i++)if(doors[i].hingePivot)doors[i].hingePivot.localRotation=rotations[i];registration.Remove();UnityEngine.Object.DestroyImmediate(nav);}
   if(check.missingMaterials>0)check.failures.Add("Missing materials: "+check.missingMaterials);if(check.marbleFloorSlots>0)check.failures.Add("Old marble floor slots: "+check.marbleFloorSlots);
   check.passed=check.failures.Count==0;File.WriteAllText(Output+"/"+filename,JsonUtility.ToJson(check,true));
   if(!check.passed)throw new InvalidOperationException("Mansion validation failed: "+string.Join("; ",check.failures));Debug.Log("[MansionRenovation] All mansion routes, hide exits, floor materials and upstairs capsule loop passed.");
  }


  static void FittedBookcase(string label,Vector3 position,float yaw,int seed)
  {
   var old=work.Find(label);if(old)UnityEngine.Object.DestroyImmediate(old.gameObject);var t=Group(work,label);t.localPosition=position;t.localRotation=Quaternion.Euler(0,yaw,0);float width=2.15f,height=2.94f;
   Box(t,"Walnut cabinet base",V(0,.32f,0),V(width,.64f,.4f),walnut,false);
   Box(t,"Bookcase back",V(0,1.78f,-.185f),V(width,2.3f,.04f),walnut,false);
   foreach(float x in new[]{-width/2+.045f,width/2-.045f})Box(t,"Carved upright",V(x,height/2,0),V(.09f,height,.44f),walnut,false);
   Box(t,"Joinery cornice",V(0,height,0),V(width+.14f,.14f,.48f),walnut,false);
   Box(t,"Bookcase central divider",V(0,1.75f,0),V(.06f,2.22f,.4f),walnut,false);
   var colors=new[]{new Color(.37f,.16f,.13f),new Color(.2f,.3f,.22f),new Color(.16f,.22f,.32f),new Color(.56f,.43f,.22f),new Color(.62f,.55f,.40f)};
   var bookMats=colors.Select((c,i)=>Solid("Library book binding "+i,c,0,.23f)).ToArray();var random=new System.Random(seed);
   for(int row=0;row<4;row++)
   {
    float shelf=.7f+row*.53f;Box(t,"Walnut shelf",V(0,shelf,0),V(width,.045f,.4f),walnut,false);
    for(int k=0;k<14;k++)
    {float x=k<7?-.95f+k*.12f:.15f+(k-7)*.12f;float h=new[]{.29f,.35f,.41f}[random.Next(3)];var book=Box(t,"Bound volume",V(x,shelf+.025f+h/2,.045f),V(.085f,h,.24f),bookMats[random.Next(bookMats.Length)],false,.5f);book.transform.localRotation=Quaternion.Euler(0,0,random.Next(-2,3));if(k%3==0)Box(t,"Gilt spine rule",V(x,shelf+.10f,.169f),V(.067f,.012f,.008f),brass,false);}
   }
   foreach(float x in new[]{-.52f,.52f})
   {Box(t,"Cabinet recessed panel",V(x,.33f,.212f),V(.82f,.43f,.018f),oak,false,1);Box(t,"Cabinet brass pull",V(x,.45f,.24f),V(.11f,.025f,.025f),brass,false);}
   var hull=Group(t,"Fitted bookcase collision");hull.localPosition=V(0,height/2,0);hull.gameObject.AddComponent<BoxCollider>().size=V(width,height,.4f);
  }
  public static void PolishConnectionsAndCapture()
  {
   var scene=EditorSceneManager.OpenScene(ReviewPath,OpenSceneMode.Single);mansion=GameObject.Find(ExpansionMansion.RootName).transform;work=mansion.Find(RenovationName);Materials();
   foreach(var mat in new[]{ivory,sage,ceiling}){mat.SetTexture("_BaseMap",null);mat.SetFloat("_BumpScale",.12f);EditorUtility.SetDirty(mat);}glow.SetColor("_EmissionColor",new Color(1,.88f,.68f)*1.1f);
   if(!work.Find("Guest and conservatory passage left"))
   {Retire("StaticMeshComponent0_4912","replaced wall-backed decorative glass doorway with a real passage");Retire("StaticMeshComponent0_4919","wall-backed decorative door, no DoorInteractable or NetworkObject");Portal(work,"Guest and conservatory passage",new Vector2(-36.35f,5.55f),new Vector2(-36.35f,13.4f),10.65f,2.4f,ivory);}
   foreach(var light in work.GetComponentsInChildren<Light>())
   {var p=mansion.InverseTransformPoint(light.transform.position);if(p.y>3){light.intensity=light.name.Contains("illumination")?3.6f:3.36f;light.range=Mathf.Min(light.range,7.6f);}}
   FittedBookcase("Library bookcase west",V(-41.53f,UpperFloor,15.45f),90,31);
   FittedBookcase("Library bookcase east",V(-37.65f,UpperFloor,20.95f),180,41);
   FittedBookcase("Landing study bookcase",V(-36.75f,UpperFloor,23.35f),270,51);
   FittedBookcase("Dressing shelf",V(-51.45f,UpperFloor,11.45f),90,61);
   var desk=work.Find("Library writing desk");var bounds=ExpansionKit.RenderBounds(desk.gameObject);float deskY=mansion.InverseTransformPoint(V(bounds.center.x,bounds.max.y,bounds.center.z)).y;
   Box(work,"Library desk closed journal",V(-39.2f,deskY+.045f,15.0f),V(.4f,.07f,.28f),Solid("Journal burgundy",new Color(.32f,.09f,.07f)),false);
   Box(work,"Library desk paper stack",V(-38.8f,deskY+.025f,15.05f),V(.24f,.03f,.33f),Solid("Ivory writing paper",new Color(.79f,.75f,.63f)),false);
   AssetDatabase.SaveAssets();EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);ValidateCurrent("review_validation.json",false);CaptureRooms();
  }


  public static void FinishLightingAndCapture()
  {
   var scene=EditorSceneManager.OpenScene(ReviewPath,OpenSceneMode.Single);mansion=GameObject.Find(ExpansionMansion.RootName).transform;work=mansion.Find(RenovationName);
   foreach(var light in work.GetComponentsInChildren<Light>(true))
   {
    var p=mansion.InverseTransformPoint(light.transform.position);
    if(light.name.Contains("pendant")&&light.name.Contains("illumination"))
    {light.type=LightType.Spot;light.transform.localRotation=Quaternion.Euler(90,0,0);light.spotAngle=120;light.innerSpotAngle=95;light.intensity=p.y>3?8.0f:9.5f;light.range=10.5f;light.shadowCustomResolution=256;light.shadowBias=.04f;light.shadowNormalBias=.12f;}
    if(light.name.Contains("Recovered chandelier")&&p.y>3)light.enabled=false;
   }
   if(!work.Find("Library desk lamp warm pool"))
   {LightAt("Library desk lamp warm pool",V(-39.6f,2.7f,15.05f),1.5f,3.6f);LightAt("Master bedside lamp warm pool",V(-50.8f,2.7f,17.15f),1.25f,3.5f);LightAt("Guest bedside lamp warm pool",V(-37.2f,2.7f,7.55f),1.25f,3.5f);}
   EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);CaptureRooms();
  }


  public static void FinishFixtures()
  {
   var scene=EditorSceneManager.OpenScene(ReviewPath,OpenSceneMode.Single);mansion=GameObject.Find(ExpansionMansion.RootName).transform;work=mansion.Find(RenovationName);brass=AssetDatabase.LoadAssetAtPath<Material>(AssetRoot+"/Materials/Aged brass.mat");
   foreach(var t in work.GetComponentsInChildren<Transform>(true).Where(t=>t.name=="Brass pendant rim").ToArray())
   {t.GetComponent<MeshRenderer>().enabled=false;var p=t.parent;foreach(float s in new[]{-1f,1f}){Box(p,"Open brass rim side",V(s*.37f,-.12f,0),V(.025f,.045f,.75f),brass,false);Box(p,"Open brass rim end",V(0,-.12f,s*.37f),V(.75f,.045f,.025f),brass,false);}}
   if(!work.Find("Gallery pendant soft bounce"))
   {LightAt("Gallery pendant soft bounce",V(-31.8f,3.3f,17.4f),1.1f,5.5f);LightAt("Library pendant soft bounce",V(-39.2f,3.4f,18),1.0f,4.8f);LightAt("Master pendant soft bounce",V(-48.5f,3.5f,17.5f),1,5.5f);LightAt("Central gallery soft bounce",V(-43.25f,3.3f,14),.7f,5);LightAt("Conservatory soft bounce",V(-32.2f,3.5f,9.8f),.7f,5.5f);}
   EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);CaptureRooms();
  }

  public static void RefineAndCapture()
  {
   var scene=EditorSceneManager.OpenScene(ReviewPath,OpenSceneMode.Single);mansion=GameObject.Find(ExpansionMansion.RootName).transform;work=mansion.Find(RenovationName);
   var shelf=work.Find("Library bookcase west");shelf.localPosition=V(-41.2f,UpperFloor,15.35f);shelf.localRotation=Quaternion.Euler(0,90,0);
   foreach(var t in work.GetComponentsInChildren<Transform>(true).Where(t=>t.name=="Furniture collision"))
   {var go=t.parent.gameObject;var bounds=ExpansionKit.RenderBounds(go);t.rotation=Quaternion.identity;t.position=bounds.center;var scale=go.transform.lossyScale;t.localScale=V(1/scale.x,1/scale.y,1/scale.z);t.GetComponent<BoxCollider>().size=V(Mathf.Max(.1f,bounds.size.x-.12f),Mathf.Max(.1f,bounds.size.y-.08f),Mathf.Max(.1f,bounds.size.z-.12f));}
   var diagnostics=new List<string>();var leaf=Original("StaticMeshComponent0_4919");var door=leaf.GetComponentInParent<DoorInteractable>();diagnostics.Add("Guest glass leaf functional="+(door?door.name:"NO")+" yaw="+(door?door.openAngleYaw:0));
   var doors=UnityEngine.Object.FindObjectsByType<DoorInteractable>(FindObjectsInactive.Include);var closed=doors.Select(d=>d.hingePivot.localRotation).ToArray();foreach(var d in doors)d.hingePivot.localRotation*=Quaternion.Euler(0,d.openAngleYaw,0);Physics.SyncTransforms();
   foreach(var c in Physics.OverlapCapsule(mansion.TransformPoint(V(-36.25f,1.9f,10.65f)),mansion.TransformPoint(V(-36.25f,2.9f,10.65f)),.38f,~0,QueryTriggerInteraction.Ignore))diagnostics.Add(c.name+" bounds="+c.bounds+" door="+c.GetComponentInParent<DoorInteractable>());
   File.WriteAllLines(Output+"/guest_door_diagnostics.txt",diagnostics);for(int i=0;i<doors.Length;i++)doors[i].hingePivot.localRotation=closed[i];
   EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
   try{ValidateCurrent("review_validation.json",false);}catch(Exception e){Debug.LogWarning(e.Message);}
   CaptureRooms();
  }

  public static void CaptureRooms()
  {
   EditorSceneManager.OpenScene(ReviewPath,OpenSceneMode.Single);var r=GameObject.Find(ExpansionMansion.RootName).transform;
   void View(string name,Vector3 from,Vector3 to)=>Shot("after_"+name,r.TransformPoint(from),r.TransformPoint(to),false);
   View("foyer",V(-18,-1.9f,28),V(-33,-1.6f,18));
   View("central_gallery",V(-43.25f,3.05f,6.7f),V(-43.25f,3.05f,20.4f));
   View("master_suite",V(-45.9f,3.05f,20.0f),V(-49.3f,2.8f,16.1f));
   View("library",V(-37.05f,3.05f,16.8f),V(-40.3f,2.8f,20.0f));
   View("gallery_lounge",V(-35.1f,3.05f,20.0f),V(-29.4f,2.8f,15.8f));
   View("conservatory",V(-35.0f,3.05f,12.2f),V(-30.6f,2.8f,7.3f));
   View("stair_overlook",V(-37.5f,3.1f,28.0f),V(-32,.4f,23.5f));
   foreach(var m in r.GetComponentsInChildren<MeshRenderer>())if(LocalBounds(m,r).min.y>4.8f)m.enabled=false;
   Shot("after_plan",r.TransformPoint(V(-40,37,17)),r.TransformPoint(V(-40,1.4f,17)),true);
   Debug.Log("[MansionRenovation] Renovated room captures complete.");
  }
  public static void BakeMasterCollisionNavigation()
  {
   const string scenePath=AssetRoot+"/Review/CollisionBake.unity";const string asset="Assets/_Project/Resources/Navigation/DetroitNeighborhood.asset";
   EditorSceneManager.OpenScene(scenePath,OpenSceneMode.Single);var data=BotNavigationWorld.BuildCollisionData();if(!data)throw new InvalidOperationException("No collision data");data.name="DetroitNeighborhood collision navigation";
   var old=AssetDatabase.LoadAssetAtPath<NavMeshData>(asset);if(old){EditorUtility.CopySerialized(data,old);UnityEngine.Object.DestroyImmediate(data);EditorUtility.SetDirty(old);}else AssetDatabase.CreateAsset(data,asset);AssetDatabase.SaveAssets();
   mansion=GameObject.Find(ExpansionMansion.RootName).transform;ValidateCurrent("master_collision_validation.json",true);Debug.Log("[MansionRenovation] Master map collision navigation rebaked.");
  }
 }
}
#endif
