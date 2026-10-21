#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.AI;
using ProjectHollywood.Interaction;
using ProjectHollywood.Player;
using ProjectHollywood.Editor.Expansion;
namespace ProjectHollywood.Editor
{
 public static partial class MansionInteriorRenovation
 {
  const string MainOutput="../Porting/MansionMainFloor20261019";
  const float MainY=-3.612f;
  const string MainLayoutName="Main floor redesign — arrival, living, dining and family rooms";
  static Transform mainLayout;
  [Serializable] public class MainFloorMove {public string label;public string[] objects;public Vector3 from,to;public float yaw,scale;}
  [Serializable] public class MainFloorReport {public List<MainFloorMove> moves=new List<MainFloorMove>();public List<string> preserved=new List<string>();public int originalActiveRenderers;public int retainedActiveRenderers;}
  static MainFloorReport mainReport;
  static void MainWall(string name,Vector2 a,Vector2 b)
  {Wall(mainLayout,name,a,b,ivory,MainY,.99f);}
  static void MainPortal(string name,Vector2 a,Vector2 b,float at,float width)
  {
   bool alongX=Mathf.Abs(b.x-a.x)>Mathf.Abs(b.y-a.y);float lo=alongX?a.x:a.y,hi=alongX?b.x:b.y,c=alongX?a.y:a.x;
   Vector2 P(float t)=>alongX?new Vector2(t,c):new Vector2(c,t);
   MainWall(name+" left",P(lo),P(at-width/2));MainWall(name+" right",P(at+width/2),P(hi));var mid=P(at);float header=MainY+2.95f;
   Box(mainLayout,name+" plaster header",V(mid.x,(header+.99f)/2,mid.y),alongX?V(width,.99f-header,.17f):V(.17f,.99f-header,width),ivory,true);
   foreach(float end in new[]{at-width/2,at+width/2}){var p=P(end);Box(mainLayout,name+" walnut jamb",V(p.x,MainY+1.475f,p.y),alongX?V(.13f,2.95f,.28f):V(.28f,2.95f,.13f),walnut,false);}
   Box(mainLayout,name+" walnut lintel",V(mid.x,header,mid.y),alongX?V(width+.24f,.14f,.28f):V(.28f,.14f,width+.24f),walnut,false);
  }
  static Transform MainBundle(string label,string[] ids,string[] collectedNames,Vector3 from,Vector3 to,float yaw=0,float scale=1)
  {
   var group=Group(mainLayout,label);group.position=mansion.TransformPoint(from);group.rotation=mansion.rotation;var names=new List<string>();
   foreach(var id in ids){var r=Original(id);if(!r)throw new InvalidOperationException("Missing retained furniture "+id);r.transform.SetParent(group,true);names.Add(r.name);}
   var collectionRoot=mansion.Find(DressingName);foreach(var name in collectedNames){var t=collectionRoot.Find(name);if(!t)throw new InvalidOperationException("Missing collected piece "+name);t.SetParent(group,true);names.Add(name);}
   group.localScale=Vector3.one*scale;group.rotation=mansion.rotation*Quaternion.Euler(0,yaw,0);group.position=mansion.TransformPoint(to);mainReport.moves.Add(new MainFloorMove{label=label,objects=names.ToArray(),from=from,to=to,yaw=yaw,scale=scale});return group;
  }
  static void GroundRug(string name,float x,float z,float width,float depth)
  {Box(mainLayout,name+" bound edge",V(x,MainY+.013f,z),V(width,.018f,depth),walnut,false);Box(mainLayout,name,V(x,MainY+.025f,z),V(width-.08f,.01f,depth-.08f),wool,false,.6f);}
  static void MoveGroundPendant(float x,float z,float tx,float tz)
  {foreach(Transform t in work)if(t.name.StartsWith("Great hall opal pendant")&&Vector2.Distance(new Vector2(t.localPosition.x,t.localPosition.z),new Vector2(x,z))<.15f)t.localPosition=V(tx,t.localPosition.y,tz);}
  static GameObject MainProp(string room,string label,string id,float x,float z,float yaw,float width,bool collision=true)=>Collected(room,label,id,V(x,MainY,z),yaw,width,collision);
  static void MainLightFixture(string label,float x,float z,float intensity=6)
  {
   var oldWork=work;work=mainLayout;Pendant(label,x,z,MainY,.99f);work=oldWork;var light=mainLayout.Find(label+" illumination").GetComponent<Light>();light.type=LightType.Spot;light.transform.localRotation=Quaternion.Euler(90,0,0);light.spotAngle=115;light.innerSpotAngle=80;light.intensity=intensity;light.range=9.5f;light.shadows=LightShadows.None;
  }
  public static void RedesignMainFloor()
  {
   Directory.CreateDirectory(MainOutput);LoadCollection();OpenPolish();if(mansion.Find(MainLayoutName))throw new InvalidOperationException("Main floor redesign already applied.");
   var originalRenderers=mansion.GetComponentsInChildren<MeshRenderer>(true).ToArray();var active=originalRenderers.Where(r=>r.gameObject.activeInHierarchy&&r.enabled).ToArray();mainReport=new MainFloorReport{originalActiveRenderers=active.Length};collectionReport=new CollectionReport();
   ivory=ExistingMaterial("Warm mineral plaster");walnut=ExistingMaterial("Walnut joinery");oak=ExistingMaterial("Smoked oak");wool=ExistingMaterial("Muted moss wool");brass=ExistingMaterial("Aged brass");ceiling=ExistingMaterial("Ceiling chalk");glow=ExistingMaterial("Warm opal diffuser");
   mainLayout=Group(mansion,MainLayoutName);dressing=mainLayout;
   // A generous east/west gallery at z=20 connects the stair, dining room, living room and fitness wing.
   MainPortal("Living room east entrance",new Vector2(-39,6.5f),new Vector2(-39,18.5f),11.6f,3.6f);
   MainPortal("Living room west entrance",new Vector2(-60,6.5f),new Vector2(-60,18.5f),14.0f,3.6f);
   MainPortal("Living room south games connection",new Vector2(-60,6.5f),new Vector2(-39,6.5f),-47.5f,4.2f);
   MainPortal("Living room north gallery connection",new Vector2(-60,18.5f),new Vector2(-39,18.5f),-48.5f,4.4f);
   MainPortal("Dining room south gallery entrance",new Vector2(-60,22),new Vector2(-45,22),-52.5f,3.8f);
   MainPortal("Dining room kitchen-side entrance",new Vector2(-45,22),new Vector2(-45,28.6f),25.3f,3.2f);
   MainPortal("Dining room west wing entrance",new Vector2(-60,22),new Vector2(-60,28.6f),25.3f,3.2f);
   MainWall("Dining room courtyard backing",new Vector2(-60,28.6f),new Vector2(-45,28.6f));
   MainPortal("Arrival hall carved entrance",new Vector2(-20.8f,28.6f),new Vector2(-20.8f,37.8f),33.5f,3.4f);
   MainPortal("Morning room to arrival gallery",new Vector2(-27.8f,28.6f),new Vector2(-12.1f,28.6f),-24,3.8f);
   MainPortal("Morning room south entrance",new Vector2(-27.8f,14.2f),new Vector2(-12.1f,14.2f),-20.5f,4.0f);
   MainPortal("Kitchen framed entrance",new Vector2(-44.1f,36.3f),new Vector2(-28.4f,36.3f),-37.5f,4.0f);
   // Repurpose the oversized foyer table and all four chairs as the formal dining ensemble.
   var dining=MainBundle("Retained formal dining ensemble",new[]{"StaticMeshComponent0_5308","StaticMeshComponent0_5309","StaticMeshComponent0_5311","StaticMeshComponent0_5312","StaticMeshComponent0_5326"},new[]{"Foyer table books","Foyer ceramic tea setting"},V(-16.43f,MainY,23.22f),V(-52.5f,MainY,25.3f),0,.75f);
   var diningBounds=FurnitureBounds(dining);dining.position+=Vector3.up*(MainY+.005f-diningBounds.min.y);
   var oldRug=Original("StaticMeshComponent0_5319");var rugGroup=MainBundle("Retained dining wool rug",new[]{"StaticMeshComponent0_5319"},Array.Empty<string>(),V(-16.43f,MainY,23.22f),V(-52.5f,MainY,25.3f),0,.65f);var rugBounds=FurnitureBounds(rugGroup);rugGroup.position+=Vector3.up*(MainY+.002f-rugBounds.min.y);
   MainBundle("Retained great room sectional and table",new[]{"StaticMeshComponent0_5808","StaticMeshComponent0_5810"},new[]{"Sitting room coffee table books","Sitting room cup and saucer"},V(-31.4f,MainY,39.1f),V(-48.5f,MainY,14.0f),180);
   MainBundle("Retained kitchen island and canopy",new[]{"StaticMeshComponent0_4803","StaticMeshComponent0_4804"},Array.Empty<string>(),V(-42.76f,MainY,39.87f),V(-37.0f,MainY,40.2f),90);
   GroundRug("Great room conversation rug",-48.5f,12.9f,10.5f,8.5f);GroundRug("Morning room seating rug",-19.7f,21.0f,8.3f,7.3f);GroundRug("West reading lounge rug",-64.7f,12,6.2f,8.0f);
   var tvConsole=MainProp("Central living room","Living room media console","DHI_TV_Console",-48.5f,7.45f,0,2.4f).transform;
   OnCollectedSurface("Central living room","Living room television","DHI_Television",tvConsole,-48.5f,7.45f,1.85f);
   MainProp("Central living room","Living room conversation chair A","DHI_Armchair",-44.2f,10.0f,310,1.15f);MainProp("Central living room","Living room conversation chair B","DHI_Armchair",-52.8f,9.8f,45,1.15f);
   var livingLamp=MainProp("Central living room","Living room floor lamp","DHI_Floor_Lamp",-53.7f,14.6f,15,.55f);CollectionLight("Living room reading pool",livingLamp,1.2f,4.5f);
   MainProp("Central living room","Living room potted plant","DHI_Potted_Plant",-40.2f,16.8f,15,1.05f,false);
   MainProp("Dining room","Dining end chair west","DHI_Dining_Chair",-56.1f,25.3f,90,.72f);MainProp("Dining room","Dining end chair east","DHI_Dining_Chair",-48.9f,25.3f,270,.72f);
   var sideboard=MainProp("Dining room","Dining room serving sideboard","DMH_Dresser_V1",-52.5f,28.05f,180,2.0f).transform;OnCollectedSurface("Dining room","Dining sideboard tableware","DHI_Dishes_And_Mug",sideboard,-52.1f,28.05f,.45f,180);OnCollectedSurface("Dining room","Dining sideboard books","DHI_Books_Set",sideboard,-53.1f,28.05f,.40f,10);
   CollectedArt("Dining room","Dining room river painting","DMH6_Wall_Art_River_Industry_V1",V(-52.5f,-1.0f,28.43f),180,1.5f);
   MainProp("Dining room","Dining room corner plant","DHI_Potted_Plant",-58.9f,23.15f,0,.85f,false);
   MainProp("East morning room","Morning room sofa","DHI_Three_Seat_Sofa",-14.2f,21.2f,270,2.9f);
   var morningTable=MainProp("East morning room","Morning room coffee table","DHI_Coffee_Table",-18.2f,21.2f,0,1.45f).transform;OnCollectedSurface("East morning room","Morning room books","DHI_Books_Set",morningTable,-18.5f,21.2f,.40f,8);OnCollectedSurface("East morning room","Morning room tea setting","DHI_Dishes_And_Mug",morningTable,-17.85f,21.2f,.32f,-12);
   MainProp("East morning room","Morning room armchair A","DHI_Armchair",-21.4f,18.5f,35,1.2f);MainProp("East morning room","Morning room armchair B","DHI_Armchair",-21.4f,24.5f,135,1.2f);MainProp("East morning room","Morning room plant","DHI_Potted_Plant",-13.6f,26.9f,0,.9f,false);
   MainProp("West reading lounge","West reading chair A","DHI_Armchair",-65.2f,10.0f,30,1.15f);MainProp("West reading lounge","West reading chair B","DHI_Armchair",-65.2f,14.8f,150,1.15f);
   var westTable=MainProp("West reading lounge","West reading table","DHI_Side_Table",-64.7f,12.4f,0,.75f).transform;OnCollectedSurface("West reading lounge","West reading books","DHI_Books_Set",westTable,-64.7f,12.4f,.40f,0);
   MainProp("West reading lounge","West reading bookcase","DMH_Bookshelf_V2",-67.0f,12.4f,90,2.0f);
   // Reuse the current practical fixtures over their new activity centers.
   MoveGroundPendant(-44,5,-48.5f,12.5f);MoveGroundPendant(-54,20,-52.5f,25.3f);MoveGroundPendant(-20,29,-16.5f,33.5f);
   MainLightFixture("Morning room opal pendant",-19.5f,21.2f,7);MainLightFixture("West reading opal pendant",-64.7f,12.4f,6);MainLightFixture("Kitchen island opal pendant",-37,40.2f,7);
   foreach(var r in mainLayout.GetComponentsInChildren<MeshRenderer>(true))if(r.name=="Recessed panel frame")r.sharedMaterial=walnut;
   foreach(var r in mainLayout.GetComponentsInChildren<MeshRenderer>(true)){var mats=r.sharedMaterials;for(int i=0;i<mats.Length;i++){if(mats[i]&&mats[i].name=="DHI_paint_white")mats[i]=walnut;}r.sharedMaterials=mats;}
   mainReport.retainedActiveRenderers=active.Count(r=>r&&r.gameObject.activeInHierarchy&&r.enabled);if(mainReport.retainedActiveRenderers!=active.Length)throw new InvalidOperationException("An existing furnishing or amenity was removed or disabled.");
   mainReport.preserved.AddRange(new[]{"All original active mansion renderers retained","Basketball machines, hoops, balls and scoreboards retained in place","Complete arcade, pool, air hockey, foosball and gym equipment retained","All existing main-floor annex seating, breakfast furniture and kitchen fixtures retained","Upstairs architecture, furnishings and music studio retained","Original doors, stairs and network identities retained"});
   Physics.SyncTransforms();var scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene();EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);AssetDatabase.SaveAssets();File.WriteAllText(MainOutput+"/layout_report.json",JsonUtility.ToJson(mainReport,true));File.WriteAllText(MainOutput+"/added_furnishings.json",JsonUtility.ToJson(collectionReport,true));
   ValidateMainFloor(false);CaptureMainFloor();Debug.Log("[MansionMainFloor] Main floor redesigned; all original amenities retained.");
  }
  static (string,Vector3)[] MainDestinations()=>new[]{("Arrival vestibule",V(-16.5f,-3.57f,33.5f)),("Arrival gallery",V(-24,-3.57f,33.5f)),("East morning room",V(-23.8f,-3.57f,21.1f)),("Kitchen entrance",V(-37.5f,-3.57f,37.2f)),("Kitchen island work aisle",V(-37,-3.57f,42.3f)),("Breakfast room",V(-23.8f,-3.57f,37.3f)),("Living east entrance",V(-40,-3.57f,11.6f)),("Living room seating approach",V(-48.5f,-3.57f,10.5f)),("Living west entrance",V(-61,-3.57f,14)),("Dining south entrance",V(-52.5f,-3.57f,22.7f)),("Dining east entrance",V(-45.8f,-3.57f,25.3f)),("Dining west entrance",V(-59.2f,-3.57f,25.3f)),("West reading lounge",V(-62.4f,-3.57f,12.4f)),("Gym entry",V(-66,-3.57f,28.7f)),("Gym workout aisle",V(-72.2f,-3.57f,25.5f)),("Arcade north escape passage",V(-29.8f,-3.57f,2.0f)),("Arcade basketball approach",V(-32,-3.57f,-16.1f)),("Arcade pool approach",V(-39.8f,-3.57f,-4.7f)),("West lower sitting room",V(-64,-3.57f,-5.5f)),("Rear west lounge",V(-57.3f,-3.57f,37.5f))};
  static void ValidateMainFloor(bool collisionOnly,string outputRoot=null)
  {
   string reportRoot=outputRoot??MainOutput;string existingFile=outputRoot==null?"main_floor_existing_routes.json":"luxury_existing_routes.json";ValidateCurrent(existingFile,collisionOnly);File.Copy(Output+"/"+existingFile,reportRoot+(collisionOnly?"/master_existing_validation.json":"/review_existing_validation.json"),true);
   var report=new MansionChecks{scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene().path};var nav=BotNavigationWorld.BuildCollisionData();var registration=NavMesh.AddNavMeshData(nav);var doors=UnityEngine.Object.FindObjectsByType<DoorInteractable>(FindObjectsInactive.Include);var rotations=doors.Select(d=>d.hingePivot.localRotation).ToArray();
   try{
    foreach(var door in doors)door.hingePivot.localRotation*=Quaternion.Euler(0,door.openAngleYaw,0);Physics.SyncTransforms();NavMesh.SamplePosition(mansion.TransformPoint(V(-31,-3.57f,19)),out var start,.6f,NavMesh.AllAreas);
    foreach(var (name,point) in MainDestinations()){var requested=mansion.TransformPoint(point);var r=new RouteCheck{name=name,requested=point};r.sampled=NavMesh.SamplePosition(requested,out var hit,.6f,NavMesh.AllAreas)&&Mathf.Abs(hit.position.y-requested.y)<.35f;if(r.sampled){r.standing=mansion.InverseTransformPoint(hit.position);r.standable=ProjectHollywood.Gameplay.GameplayPhysics.CanOccupy(hit.position+Vector3.up*.03f,1.8f,.38f,null);var path=new NavMeshPath();r.complete=NavMesh.CalculatePath(start.position,hit.position,NavMesh.AllAreas,path)&&path.status==NavMeshPathStatus.PathComplete;r.length=BotNavigationWorld.Length(path);}if(!r.complete||!r.standable)report.failures.Add(name+" inaccessible");report.routes.Add(r);}
    var points=new[]{V(-31,-3.57f,19.3f),V(-37.5f,-3.57f,19.3f),V(-37.5f,-3.57f,11.6f),V(-41,-3.57f,11.6f),V(-57,-3.57f,11.6f),V(-57,-3.57f,14),V(-62,-3.57f,14),V(-62,-3.57f,19.3f),V(-43,-3.57f,19.3f),V(-31,-3.57f,19.3f)};var cc=ExpansionKit.SweepCapsule();cc.skinWidth=.035f;
    try{cc.enabled=false;cc.transform.position=mansion.TransformPoint(points[0]);cc.enabled=true;for(int j=1;j<points.Length;j++){var target=mansion.TransformPoint(points[j]);for(int i=0;i<700;i++){var delta=target-cc.transform.position;delta.y=0;if(delta.magnitude<.07f)break;cc.Move(Vector3.ClampMagnitude(delta,.09f)+Vector3.down*.04f);}var reached=mansion.InverseTransformPoint(cc.transform.position);float error=Vector2.Distance(new Vector2(reached.x,reached.z),new Vector2(points[j].x,points[j].z));report.loop.Add(new SweepCheck{target=points[j],reached=reached,error=error,passed=error<.2f});if(error>=.2f){report.failures.Add("Main loop blocked before "+points[j]+" at "+reached);break;}}}finally{UnityEngine.Object.DestroyImmediate(cc.gameObject);}
   }finally{for(int i=0;i<doors.Length;i++)doors[i].hingePivot.localRotation=rotations[i];registration.Remove();UnityEngine.Object.DestroyImmediate(nav);}
   report.passed=report.failures.Count==0;File.WriteAllText(reportRoot+(collisionOnly?"/master_main_floor_validation.json":"/review_main_floor_validation.json"),JsonUtility.ToJson(report,true));if(!report.passed)throw new InvalidOperationException(string.Join("; ",report.failures));
  }
  static void CaptureMainFloor()
  {GroundPlan("after_plan");GroundShot("after_arrival",V(-13.7f,-1.95f,34.5f),V(-24,-1.8f,33.5f));GroundShot("after_living",V(-40.3f,-1.95f,17.2f),V(-49,-1.9f,12.0f));GroundShot("after_dining",V(-46.5f,-1.95f,23.1f),V(-53.6f,-1.8f,25.7f));GroundShot("after_morning_room",V(-25.5f,-1.95f,26.4f),V(-17.1f,-1.9f,21.2f));GroundShot("after_kitchen",V(-37.5f,-1.95f,34.5f),V(-37,-1.8f,41.5f));GroundShot("after_west_reading",V(-61.5f,-1.95f,17.5f),V(-65,-1.9f,11.5f));}
  public static void BakeRedesignedMainFloorNavigation()
  {BakeMasterCollisionNavigation();mansion=GameObject.Find(ExpansionMansion.RootName).transform;ValidateMainFloor(true);ValidateArcadeEscapeLoop();}
  public static void DiagnoseMainFloor()
  {
   OpenPolish();Physics.SyncTransforms();var rows=new List<string>();foreach(var point in new[]{V(-59.2f,MainY,25.3f),V(-45,MainY,-10.5f),V(-35.1f,MainY,20),V(-35.1f,MainY,19.3f)})
   {var p=mansion.TransformPoint(point);rows.Add(point.ToString()+" => "+string.Join(" | ",Physics.OverlapCapsule(p+Vector3.up*.42f,p+Vector3.up*1.4f,.38f,~0,QueryTriggerInteraction.Ignore).Select(c=>c.name+" "+mansion.InverseTransformPoint(c.bounds.center)+" "+c.bounds.size)));}
   File.WriteAllLines(MainOutput+"/layout_blocker_diagnostics.txt",rows);CaptureMainFloor();
  }
  static void GroundShot(string name,Vector3 from,Vector3 to,bool inspection=false)
  {Shot("ground_"+name,mansion.TransformPoint(from),mansion.TransformPoint(to),inspection);File.Copy(Output+"/ground_"+name+".png",MainOutput+"/"+name+".png",true);File.Delete(Output+"/ground_"+name+".png");}
  static void GroundPlan(string name)
  {
   var disabled=new List<MeshRenderer>();foreach(var r in mansion.GetComponentsInChildren<MeshRenderer>()){var b=LocalBounds(r,mansion);if(r.enabled&&(b.min.y>-.7f||b.size.y>6&&b.max.y>2)){r.enabled=false;disabled.Add(r);}}
   var go=new GameObject("Temporary main floor survey camera");var camera=go.AddComponent<Camera>();camera.orthographic=true;camera.orthographicSize=35;camera.nearClipPlane=.1f;camera.farClipPlane=100;camera.transform.position=mansion.TransformPoint(V(-47,36,13));camera.transform.rotation=Quaternion.LookRotation(Vector3.down,mansion.forward);
   var previous=RenderTexture.active;var rt=new RenderTexture(1800,1450,24);var tex=new Texture2D(1800,1450,TextureFormat.RGB24,false);var ambient=RenderSettings.ambientLight;var mode=RenderSettings.ambientMode;
   var key=new GameObject("Temporary survey lighting").AddComponent<Light>();key.type=LightType.Directional;key.intensity=1.4f;key.transform.rotation=Quaternion.Euler(70,15,0);key.shadows=LightShadows.None;
   try{RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=new Color(.65f,.65f,.65f);camera.targetTexture=rt;RenderPipeline.SubmitRenderRequest(camera,new RenderPipeline.StandardRequest{destination=rt});RenderTexture.active=rt;tex.ReadPixels(new Rect(0,0,1800,1450),0,0);tex.Apply();File.WriteAllBytes(MainOutput+"/"+name+".png",tex.EncodeToPNG());}
   finally{RenderSettings.ambientLight=ambient;RenderSettings.ambientMode=mode;RenderTexture.active=previous;camera.targetTexture=null;rt.Release();UnityEngine.Object.DestroyImmediate(rt);UnityEngine.Object.DestroyImmediate(tex);UnityEngine.Object.DestroyImmediate(key.gameObject);UnityEngine.Object.DestroyImmediate(go);foreach(var r in disabled)r.enabled=true;}
  }
  public static void SurveyMainFloor()
  {
   Directory.CreateDirectory(MainOutput);OpenPolish();var report=InspectPolish();File.WriteAllText(MainOutput+"/before_inspection.json",JsonUtility.ToJson(report,true));
   File.WriteAllLines(MainOutput+"/ground_inventory.tsv",new[]{"name\tpath\tmin\tmax"}.Concat(report.pieces.Where(p=>p.active&&p.max.y>MainY&&p.min.y<-.3f).Select(p=>$"{p.name}\t{p.path}\t{p.min}\t{p.max}")));
   var rows=new List<string>{"x,z,floor,collider"};Physics.SyncTransforms();for(float x=-82;x<-12;x+=1)for(float z=-18;z<46;z+=1){var hits=Physics.RaycastAll(mansion.TransformPoint(V(x,-2.35f,z)),Vector3.down,2.1f,~0,QueryTriggerInteraction.Ignore).Where(h=>h.normal.y>.8f&&h.collider.transform.IsChildOf(mansion)).OrderBy(h=>h.distance).ToArray();if(hits.Length>0)rows.Add($"{x},{z},{mansion.InverseTransformPoint(hits[0].point).y:F3},{hits[0].collider.name}");}File.WriteAllLines(MainOutput+"/ground_floor_samples.csv",rows);
   GroundPlan("before_plan");GroundShot("before_foyer",V(-14,-1.95f,34),V(-29,-1.9f,23));GroundShot("before_great_room",V(-27,-1.95f,10),V(-49,-1.8f,15));GroundShot("before_kitchen",V(-28,-1.95f,34),V(-41,-1.8f,41));GroundShot("before_west",V(-58,-1.95f,18),V(-67,-1.8f,27));Debug.Log("[MansionMainFloor] Existing main floor inventoried and captured.");
  }
 }
}
#endif
