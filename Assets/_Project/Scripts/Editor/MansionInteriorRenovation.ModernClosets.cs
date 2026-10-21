#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using ProjectHollywood.Editor.Expansion;
using ProjectHollywood.Interaction;
using UnityEditor;
using UnityEngine;

namespace ProjectHollywood.Editor
{
 public static partial class MansionInteriorRenovation
 {
  static Material closetSatin,closetMetal;
  static void ModernClosetFinishes()
  {
   MainFinishes();string path=AssetRoot+"/Materials/Closet mineral satin — Flint Plaster001.mat";
   closetSatin=AssetDatabase.LoadAssetAtPath<Material>(path);
   if(!closetSatin){closetSatin=new Material(ivory){name="Closet mineral satin — Flint Plaster001"};closetSatin.SetColor("_BaseColor",new Color(.78f,.77f,.72f));closetSatin.SetFloat("_BumpScale",.035f);closetSatin.SetFloat("_Smoothness",.48f);AssetDatabase.CreateAsset(closetSatin,path);}
   closetMetal=Solid("Closet brushed champagne",new Color(.43f,.39f,.30f),.72f,.58f);
  }
  static void PocketWallPier(Transform parent,string name,float x0,float x1,float z,float height)
  {
   if(x1-x0<.01f)return;
   foreach(float face in new[]{-1f,1f})Box(parent,name+(face>0?" room face":" closet face"),V((x0+x1)/2,height/2,z+face*.085f),V(x1-x0,height,.035f),ivory);
  }
  static BuiltInClosetDoor FlushClosetFront(HidingSpotInteractable spot,float x0,float x1,float front,float height,float opening=1.6f)
  {
   const float doorHeight=2.8f;
   var architecture=Group(spot.transform,"Full-height architectural closet wall");
   PocketWallPier(architecture,"Left pocket wall",x0,-opening/2,front,height);
   PocketWallPier(architecture,"Right pocket wall",opening/2,x1,front,height);
   Box(architecture,"Continuous plaster above opening",V(0,(height+doorHeight)/2,front),V(opening,height-doorHeight,.205f),ivory);
   // Slim reveals belong to the wall surface; the moving slabs slide into the wall cavity behind them.
   foreach(float x in new[]{-opening/2-.018f,opening/2+.018f})Box(architecture,"Flush doorway shadow reveal",V(x,doorHeight/2,front+.105f),V(.025f,doorHeight,.012f),walnut,false);
   Box(architecture,"Flush head reveal",V(0,doorHeight+.009f,front+.105f),V(opening+.06f,.018f,.012f),walnut,false);
   var frame=Group(spot.transform,"Flush satin pocket doors");frame.localPosition=V(0,0,front);
   var door=frame.gameObject.AddComponent<BuiltInClosetDoor>();door.hidingSpot=spot;door.openingWidth=opening;door.doorStyle="full-height flush satin pocket doors";door.slideLeaves=true;door.slideSpeed=1.7f;
   door.leafPivots=new Transform[2];door.closedYaw=new[]{0f,0f};door.openYaw=new[]{0f,0f};
   door.closedLocalPositions=new Vector3[2];door.openLocalPositions=new Vector3[2];
   for(int i=0;i<2;i++)
   {
    float side=i==0?-1f:1f;float width=opening/2;var leaf=Group(frame,i==0?"Left recessed sliding slab":"Right recessed sliding slab");
    var closed=V(side*width/2,0,0);door.closedLocalPositions[i]=closed;door.openLocalPositions[i]=closed+Vector3.right*side*(width+.06f);door.leafPivots[i]=leaf;
    Box(leaf,"Modern flush satin door slab",V(0,doorHeight/2,0),V(width-.018f,doorHeight-.025f,.042f),closetSatin);
    // A recessed finger pull stays inside the pocket's clearance envelope.
    Box(leaf,"Recessed champagne finger pull",V(-side*(width/2-.09f),1.25f,.023f),V(.018f,.20f,.005f),closetMetal,false);
    foreach(var t in leaf.GetComponentsInChildren<Transform>())t.gameObject.isStatic=false;
   }
   var trigger=frame.gameObject.AddComponent<BoxCollider>();trigger.isTrigger=true;trigger.center=V(0,1.3f,.15f);trigger.size=V(opening,2.6f,.35f);door.PreviewPose(false);return door;
  }
  static HidingSpotInteractable ResetArchitecturalCloset(string oldName,string label,Vector3 source,float yaw,Vector3 entry,Vector3 hidden)
  {
   var root=mansion.Find(MansionClosetsName);var spot=root.GetComponentsInChildren<HidingSpotInteractable>().Single(s=>s.spotDisplayName==oldName);
   spot.accessVolume=null;
   foreach(Transform child in spot.transform.Cast<Transform>().ToArray())if(child!=spot.entryPoint&&child!=spot.hiddenPoint)UnityEngine.Object.DestroyImmediate(child.gameObject);
   spot.transform.SetPositionAndRotation(mansion.TransformPoint(source),mansion.rotation*Quaternion.Euler(0,yaw,0));
   spot.spotDisplayName=label;spot.name="HidingSpot_Mansion_"+label.Replace(" ","_");
   spot.entryPoint.localPosition=entry;spot.hiddenPoint.localPosition=hidden;
   var trigger=spot.GetComponent<BoxCollider>();trigger.center=V(0,1.2f,0);trigger.size=V(2.3f,2.4f,4.5f);
   return spot;
  }
  static void ClosetAccess(HidingSpotInteractable spot,float x0,float x1,float back,float front)
  {
   var volume=Group(spot.transform,"Actual architectural closet interior").gameObject.AddComponent<BoxCollider>();
   volume.isTrigger=true;volume.center=V((x0+x1)/2,1.02f,(back+front)/2);volume.size=V(x1-x0,1.94f,front-back);spot.accessVolume=volume;
  }
  static void ClosetRoomShell(HidingSpotInteractable spot,float x0,float x1,float back,float front,float height)
  {
   var room=Group(spot.transform,"Closet room returns to existing walls");
   Box(room,"Full-height closet back wall",V((x0+x1)/2,height/2,back),V(x1-x0,height,.06f),ivory);
   foreach(float x in new[]{x0,x1})Box(room,"Full-height closet side return",V(x,height/2,(front+back)/2),V(.08f,height,front-back),ivory);
  }
  static void ClosetDisplayBay(Transform parent,Vector3 local,float yaw,float width,float height=2.65f)
  {
   var bay=Group(parent,"Recessed smoked oak storage bay");bay.localPosition=local;bay.localRotation=Quaternion.Euler(0,yaw,0);
   Box(bay,"Oak cabinet backing",V(0,height/2,-.23f),V(width,height,.035f),oak,false);
   foreach(float x in new[]{-width/2,width/2})Box(bay,"Slim oak divider",V(x,height/2,0),V(.035f,height,.48f),oak,false);
   foreach(float y in new[]{.12f,.47f,2.32f,height})Box(bay,"Integrated oak shelf",V(0,y,0),V(width,.035f,.48f),oak,false);
   Box(bay,"Brushed clothing rail",V(0,2.11f,.01f),V(width-.15f,.022f,.022f),closetMetal,false);
   int count=Mathf.Max(2,Mathf.FloorToInt(width/.42f));
   for(int i=0;i<count;i++)
   {
    float x=-width/2+.24f+i*(width-.48f)/(count-1);
    Box(bay,"Hanging tailored shirt",V(x,1.58f,-.02f),V(.28f,.76f,.04f),i%3==0?wool:linen,false);
    foreach(float side in new[]{-1f,1f}){var sleeve=Box(bay,"Tailored shirt sleeve",V(x+side*.18f,1.78f,-.02f),V(.12f,.28f,.04f),i%3==0?wool:linen,false);sleeve.transform.localRotation=Quaternion.Euler(0,0,side*24);}
    Box(bay,"Minimal clothes hanger",V(x,2.01f,-.02f),V(.014f,.15f,.014f),closetMetal,false);
    Box(bay,"Folded linen",V(x,.56f,0),V(.31f,.13f,.33f),linen,false);
   }
   Box(bay,"Recessed warm shelf light",V(0,2.29f,.20f),V(width-.09f,.015f,.015f),glow,false);
   var light=Group(bay,"Wardrobe integrated warm lighting").gameObject.AddComponent<Light>();light.transform.localPosition=V(0,2.15f,.28f);light.type=LightType.Point;light.color=new Color(1,.83f,.64f);light.intensity=1.1f;light.range=3;light.shadows=LightShadows.None;
  }
  public static void ReplaceWardrobesWithArchitecturalClosets()
  {
   OpenPolish();ModernClosetFinishes();mainLayout=mansion.Find(MainLayoutName);
   if(mansion.Find(MansionClosetsName).Find("Architectural closet revision complete"))throw new InvalidOperationException("Architectural closet revision already applied.");
   foreach(Transform t in work)if(t.name.StartsWith("Master dressing-room opening"))t.gameObject.SetActive(false);
   var master=ResetArchitecturalCloset("Master dressing closet","Master walk-in closet",V(-48.2f,UpperFloor,12.3f),0,V(0,.05f,2.5f),V(0,.05f,-.70f));
   FlushClosetFront(master,-3.65f,3.5f,1.1f,UpperTop-UpperFloor,1.9f);
   ClosetAccess(master,-3.50f,3.25f,-6.50f,.94f);
   // Existing chair, console, rug and dressing shelves stay in the walk-in room.
   ClosetDisplayBay(master.transform,V(3.0f,0,-2.8f),270,3.9f,2.9f);
   var art=mansion.Find(DressingName).Find("Dressing nook winter porches artwork");art.localPosition=V(-44.9f,5.22f,8.5f);
   var guest=ResetArchitecturalCloset("Guest bedroom closet","Guest wall closet",V(-39.075f,UpperFloor,12.7f),180,V(0,.05f,1.9f),V(0,.05f,0));
   FlushClosetFront(guest,-2.725f,2.725f,.70f,UpperTop-UpperFloor);
   ClosetRoomShell(guest,-2.725f,2.725f,-.57f,.70f,UpperTop-UpperFloor);
   ClosetAccess(guest,-2.57f,2.57f,-.45f,.54f);
   ClosetDisplayBay(guest.transform,V(-1.75f,0,-.28f),0,1.25f);
   ClosetDisplayBay(guest.transform,V(1.75f,0,-.28f),0,1.25f);
   var morning=ResetArchitecturalCloset("Morning room linen closet","Morning room built-in linen closet",V(-15.9f,MainY,27.7f),180,V(0,.05f,2.05f),V(0,.05f,-.05f));
   FlushClosetFront(morning,-3.8f,3.6f,1.05f,.99f-MainY);
   ClosetRoomShell(morning,-3.8f,3.6f,-.78f,1.05f,.99f-MainY);
   ClosetAccess(morning,-3.64f,3.44f,-.64f,.89f);
   ClosetDisplayBay(morning.transform,V(-2.35f,0,-.43f),0,1.7f);
   ClosetDisplayBay(morning.transform,V(2.20f,0,-.43f),0,1.7f);
   var plant=mainLayout.Find("Morning room plant");plant.localPosition+=V(0,0,-1.6f);
   var west=ResetArchitecturalCloset("West reading room storage closet","West wing built-in storage closet",V(-66.9f,MainY,16.7f),90,V(0,.05f,2.3f),V(0,.05f,-.1f));
   FlushClosetFront(west,-2.8f,2.7f,1.2f,.99f-MainY);
   ClosetRoomShell(west,-2.8f,2.7f,-1.25f,1.2f,.99f-MainY);
   ClosetAccess(west,-2.64f,2.54f,-1.09f,1.04f);
   ClosetDisplayBay(west.transform,V(0,0,-.91f),0,3.7f);
   var chair=mainLayout.Find("West reading chair B");chair.localPosition+=V(1.1f,0,-.1f);
   Group(mansion.Find(MansionClosetsName),"Architectural closet revision complete");
   SaveMainReview();ExportClosetSceneIdentities();ExportPlayableClosetPrefabs();CaptureModernArchitecturalClosets();
   ValidateMansionClosets();ValidateMainFloor(false);
  }
  static void CaptureModernArchitecturalClosets()
  {
   foreach(var spot in mansion.Find(MansionClosetsName).GetComponentsInChildren<HidingSpotInteractable>())
   {
    var door=spot.GetComponentInChildren<BuiltInClosetDoor>();string label=spot.spotDisplayName.ToLowerInvariant().Replace(" ","_");
    var from=door.transform.TransformPoint(V(-1.7f,1.65f,3.2f));var to=door.transform.TransformPoint(V(0,1.5f,0));
    if(spot.spotDisplayName=="Master walk-in closet")from=mansion.TransformPoint(V(-46.15f,3.05f,15.05f));
    void Capture(string state){Shot("modern_"+label+"_"+state,from,to,false);File.Copy(Output+"/modern_"+label+"_"+state+".png",MainOutput+"/modern_"+label+"_"+state+".png",true);}
    Capture("closed");try{door.PreviewPose(true);Capture("open");}finally{door.PreviewPose(false);}
   }
   var masterDoor=mansion.Find(MansionClosetsName).GetComponentsInChildren<HidingSpotInteractable>().Single(s=>s.spotDisplayName=="Master walk-in closet").GetComponentInChildren<BuiltInClosetDoor>();
   try{masterDoor.PreviewPose(true);GroundShot("modern_master_walk_in_interior",V(-48.2f,3.05f,12.5f),V(-45.3f,2.95f,8.5f));}finally{masterDoor.PreviewPose(false);}
  }

 }
}
#endif
