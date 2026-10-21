#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using ProjectHollywood.Editor.Expansion;

namespace ProjectHollywood.Editor
{
 public static partial class MansionInteriorRenovation
 {
  public const string ScenePath="Assets/_Project/Scenes/DetroitNeighborhood.unity";
  public const string Output="../Porting/MansionRenovation20261019";
  [Serializable] public class Piece {public string name,path,mesh;public Vector3 localPosition,localMin,localMax;public string[] materials;public bool active;}
  [Serializable] public class SurveyData {public List<Piece> pieces=new List<Piece>();}
  static string Hierarchy(Transform t,Transform stop) {string n=t.name;while(t.parent&&t.parent!=stop){t=t.parent;n=t.name+"/"+n;}return n;}
  public static void Survey()
  {
   Directory.CreateDirectory(Output);EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
   var root=GameObject.Find(ExpansionMansion.RootName).transform;var data=new SurveyData();
   foreach(var r in root.GetComponentsInChildren<MeshRenderer>(true))
   {
    var mf=r.GetComponent<MeshFilter>();if(!mf||!mf.sharedMesh)continue;
    var min=new Vector3(float.MaxValue,float.MaxValue,float.MaxValue);var max=-min;var b=mf.sharedMesh.bounds;
    for(int i=0;i<8;i++){var p=root.InverseTransformPoint(mf.transform.TransformPoint(b.center+Vector3.Scale(b.extents,new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1))));min=Vector3.Min(min,p);max=Vector3.Max(max,p);}
    data.pieces.Add(new Piece{name=r.name,path=Hierarchy(r.transform,root),mesh=AssetDatabase.GetAssetPath(mf.sharedMesh),localPosition=root.InverseTransformPoint(r.transform.position),localMin=min,localMax=max,materials=r.sharedMaterials.Select(m=>m?AssetDatabase.GetAssetPath(m):"NULL").ToArray(),active=r.gameObject.activeInHierarchy});
   }
   File.WriteAllText(Output+"/survey.json",JsonUtility.ToJson(data,true));
   var samples=new List<string>{"x,z,floorY,ceilingY,collider"};Physics.SyncTransforms();
   for(float x=-80;x<=-12;x+=2)for(float z=-16;z<=48;z+=2)
   {
    var world=root.TransformPoint(new Vector3(x,2,z));var hits=Physics.RaycastAll(world,Vector3.down,16,~0,QueryTriggerInteraction.Ignore).Where(h=>h.normal.y>.7f&&h.collider.transform.IsChildOf(root)).OrderBy(h=>h.distance).ToArray();
    if(hits.Length==0)continue;var floor=root.InverseTransformPoint(hits[0].point);float ceil=99;
    if(Physics.Raycast(root.TransformPoint(floor+Vector3.up*.08f),Vector3.up,out var top,12,~0,QueryTriggerInteraction.Ignore))ceil=root.InverseTransformPoint(top.point).y;
    samples.Add($"{x},{z},{floor.y:F3},{ceil:F3},{hits[0].collider.name}");
   }
   File.WriteAllLines(Output+"/floor_samples.csv",samples);
   // Diagnostic renders use the current scene lighting, then a neutral inspection light.
   if(SystemInfo.graphicsDeviceType!=GraphicsDeviceType.Null) Capture("before");Debug.Log("[MansionRenovation] Survey complete: "+data.pieces.Count+" renderers.");
  }

  const string AssetRoot="Assets/_Project/MansionRenovation20261019";
  const string ReviewPath=AssetRoot+"/Review/MansionReview.unity";
  static Bounds LocalBounds(MeshRenderer r,Transform root)
  {
   var f=r.GetComponent<MeshFilter>();var b=f.sharedMesh.bounds;var min=Vector3.one*float.MaxValue;var max=-min;
   for(int i=0;i<8;i++){var p=root.InverseTransformPoint(f.transform.TransformPoint(b.center+Vector3.Scale(b.extents,new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1))));min=Vector3.Min(min,p);max=Vector3.Max(max,p);}var o=new Bounds();o.SetMinMax(min,max);return o;
  }
  public static void PrepareBeforeReview()
  {
   Directory.CreateDirectory(Output);EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
   var root=GameObject.Find(ExpansionMansion.RootName).transform;
   var rows=new List<string>{"x,z,floorY,collider"};Physics.SyncTransforms();
   for(float x=-37;x<=-28;x+=.5f)for(float z=13;z<=30;z+=.5f)
   {var hits=Physics.RaycastAll(root.TransformPoint(new Vector3(x,1.9f,z)),Vector3.down,8,~0,QueryTriggerInteraction.Ignore).Where(h=>h.normal.y>.7f).OrderBy(h=>h.distance).ToArray();if(hits.Length>0) rows.Add($"{x},{z},{root.InverseTransformPoint(hits[0].point).y:F3},{hits[0].collider.name}");}
   File.WriteAllLines(Output+"/stair_samples.csv",rows);
   var doors=root.GetComponentsInChildren<ProjectHollywood.Interaction.DoorInteractable>();
   File.WriteAllLines(Output+"/doors_before.txt",doors.Select(d=>$"{d.name}|{root.InverseTransformPoint(d.transform.position)}|{d.openAngleYaw}"));
   MakeReview();
  }
  static void MakeReview()
  {
   var scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene();var root=GameObject.Find(ExpansionMansion.RootName).transform;
   // Review copies include the mansion's actual gameplay furniture and the saved lighting settings.
   foreach(var h in UnityEngine.Object.FindObjectsByType<ProjectHollywood.Interaction.HidingSpotInteractable>(FindObjectsInactive.Include))
    if(h.name.Contains("Mansion")) h.transform.SetParent(root,true);
   foreach(var go in scene.GetRootGameObjects())
   {if(go==root.gameObject)continue;var l=go.GetComponent<Light>();var v=go.GetComponent<UnityEngine.Rendering.Volume>();if(l&&l.type==LightType.Directional||v&&v.isGlobal)continue;UnityEngine.Object.DestroyImmediate(go);}
   Directory.CreateDirectory(AssetRoot+"/Review");AssetDatabase.Refresh();EditorSceneManager.SaveScene(scene,ReviewPath);
  }
  public static void CaptureReview()
  {
   EditorSceneManager.OpenScene(ReviewPath,OpenSceneMode.Single);Capture("review");
   var root=GameObject.Find(ExpansionMansion.RootName).transform;
   foreach(var r in root.GetComponentsInChildren<MeshRenderer>()) if(LocalBounds(r,root).min.y>4.8f)r.enabled=false;
   Shot("review_plan",root.TransformPoint(new Vector3(-40,45,17)),root.TransformPoint(new Vector3(-40,1.4f,17)),true);
   Debug.Log("[MansionRenovation] Review captures complete.");
  }

  static void Capture(string phase)
  {
   var root=GameObject.Find(ExpansionMansion.RootName).transform;
   Shot(phase+"_foyer",root.TransformPoint(new Vector3(-18,-1.9f,28)),root.TransformPoint(new Vector3(-33,-1.6f,18)),false);
   Shot(phase+"_upper",root.TransformPoint(new Vector3(-39,3.1f,13)),root.TransformPoint(new Vector3(-49,2.8f,22)),false);
   Shot(phase+"_upper_inspection",root.TransformPoint(new Vector3(-39,3.1f,13)),root.TransformPoint(new Vector3(-49,2.8f,22)),true);
  }
  static void Shot(string name,Vector3 from,Vector3 to,bool inspection)
  {
   var go=new GameObject("Renovation review camera");var cam=go.AddComponent<Camera>();cam.fieldOfView=72;cam.nearClipPlane=.05f;cam.farClipPlane=180;go.transform.position=from;go.transform.LookAt(to);
   Light key=null;var ambient=RenderSettings.ambientLight;var mode=RenderSettings.ambientMode;bool fog=RenderSettings.fog;
   if(inspection){RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=new Color(.6f,.6f,.6f);RenderSettings.fog=false;key=new GameObject("Review light").AddComponent<Light>();key.type=LightType.Point;key.transform.position=from;key.range=50;key.intensity=5;key.shadows=LightShadows.None;}
   var rt=new RenderTexture(1280,720,24);var previous=RenderTexture.active;Texture2D tex=null;
   try {cam.targetTexture=rt;for(int i=0;i<3;i++)RenderPipeline.SubmitRenderRequest(cam,new RenderPipeline.StandardRequest{destination=rt});RenderTexture.active=rt;tex=new Texture2D(1280,720,TextureFormat.RGB24,false);tex.ReadPixels(new Rect(0,0,1280,720),0,0);tex.Apply();File.WriteAllBytes(Output+"/"+name+".png",tex.EncodeToPNG());}
   finally {cam.targetTexture=null;RenderTexture.active=previous;rt.Release();UnityEngine.Object.DestroyImmediate(rt);if(tex)UnityEngine.Object.DestroyImmediate(tex);UnityEngine.Object.DestroyImmediate(go);if(key)UnityEngine.Object.DestroyImmediate(key.gameObject);RenderSettings.ambientLight=ambient;RenderSettings.ambientMode=mode;RenderSettings.fog=fog;}
  }
 }
}
#endif
