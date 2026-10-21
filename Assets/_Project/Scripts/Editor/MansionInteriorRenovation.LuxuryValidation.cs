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

namespace ProjectHollywood.Editor
{
 public static partial class MansionInteriorRenovation
 {
  public static void ApplyModernLuxuryInteriors()
  {
   OpenPolish();if(mansion.Find(LuxuryName))throw new InvalidOperationException("Luxury pass already applied. Use ValidateLuxuryInteriors or CaptureLuxuryInteriors.");
   Directory.CreateDirectory(LuxuryOutput);LoadCollection();LuxuryMaterials();luxuryReport=new LuxuryReport();collectionReport=new CollectionReport();luxury=Group(mansion,LuxuryName);dressing=luxury;
   TailorExistingFinishes();ArchitecturalCeilingsAndLighting();FormalDiningAndArrival();LivingMediaFeature();MasterSuiteTailoring();ConservatoryDrapery();
   foreach(var r in luxury.GetComponentsInChildren<MeshRenderer>())
   {
    var materials=r.sharedMaterials;for(int i=0;i<materials.Length;i++)if(materials[i])
    {string name=materials[i].name;if(name=="DHI_fabric"||name=="DHI_linen"||name=="DHI_canvas")materials[i]=luxeFabric;else if(name=="DHI_navy")materials[i]=luxeCharcoalFabric;else if(name=="DHI_walnut"||name=="DHI_oak_joinery")materials[i]=luxeOak;else if(name=="DHI_black_metal")materials[i]=luxeBronze;}
    r.sharedMaterials=materials;
   }
   luxuryReport.changes.Add("18 rooms receive quiet inset ceilings, warm perimeter seams and local bounce lighting. Nine statement pendants replace the older pendant visuals.");
   luxuryReport.changes.Add("Heavy applied wall panels become continuous warm plaster; upholstery and rugs share a tailored neutral palette. Existing sports equipment, hiding mechanics, music equipment and exterior map remain.");
   luxuryReport.materialSources.AddRange(new[]{"Generated original abstract canvas: GrandGesture_AbstractCanvas.png","Existing generated smoked-oak albedo + Flint Wood095 normals and packed metallic/smoothness","Flint Plaster001, Fabric076, Carpet001, Porcelain001 PBR maps"});
   Physics.SyncTransforms();var scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene();EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);AssetDatabase.SaveAssets();
   File.WriteAllText(LuxuryOutput+"/luxury_changes.json",JsonUtility.ToJson(luxuryReport,true));File.WriteAllText(LuxuryOutput+"/new_collection_placements.json",JsonUtility.ToJson(collectionReport,true));
   ValidateLuxuryCurrent(false);Debug.Log("[MansionLuxury] Luxury interiors saved and all circulation/hiding checks passed.");
  }
  public static void ValidateLuxuryInteriors()
  {OpenPolish();MainFinishes();ValidateLuxuryCurrent(false);}
  public static void RefineLuxuryDetailsAndCapture()
  {
   OpenPolish();MainFinishes();luxury=mansion.Find(LuxuryName);
   // Repair the authored mesh faces without changing their asset identities.
   foreach(string path in Directory.GetFiles(LuxuryRoot+"/Meshes","*.asset"))
   {
    var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(path.Replace('\\','/'));if(!mesh)continue;
    bool ring=Path.GetFileName(path).StartsWith("Oval_");bool curtain=Path.GetFileName(path)=="Conservatory_linen_fold_panel.asset";
    if(!ring&&!curtain)continue;
    var vertices=mesh.vertices;var normals=mesh.normals;var indices=mesh.triangles;
    var cross=Vector3.Cross(vertices[indices[1]]-vertices[indices[0]],vertices[indices[2]]-vertices[indices[0]]);
    bool reverse=ring?Vector3.Dot(cross,normals[indices[0]])<0:normals[0].z<0;
    if(reverse)
    {
     for(int i=0;i<indices.Length;i+=3){int swap=indices[i+1];indices[i+1]=indices[i+2];indices[i+2]=swap;}
     mesh.triangles=indices;if(curtain)mesh.RecalculateNormals();mesh.RecalculateTangents();EditorUtility.SetDirty(mesh);
    }
   }
   var ids=new[]{"StaticMeshComponent0_5308","StaticMeshComponent0_5309","StaticMeshComponent0_5311","StaticMeshComponent0_5312"};
   var points=new[]{V(-53.65f,MainY,24.15f),V(-51.35f,MainY,24.15f),V(-53.65f,MainY,26.45f),V(-51.35f,MainY,26.45f)};
   for(int i=0;i<ids.Length;i++)
   {
    var chair=Original(ids[i]).transform;chair.localScale*=1.07f/FurnitureBounds(chair).size.y;
    RetainedChair(chair,points[i],V(points[i].x,MainY,25.3f));
   }
   RetainedChair(LuxuryObject("Dining end chair west"),V(-55.15f,MainY,25.3f),V(-52.5f,MainY,25.3f));
   RetainedChair(LuxuryObject("Dining end chair east"),V(-49.85f,MainY,25.3f),V(-52.5f,MainY,25.3f));
   Physics.SyncTransforms();var scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene();EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);AssetDatabase.SaveAssets();
   ValidateLuxuryCurrent(false);CaptureLuxuryInteriors();
  }
  static void ValidateLuxuryCurrent(bool collisionOnly,string outputRoot=null)
  {
   string reportRoot=outputRoot??LuxuryOutput;
   if(!collisionOnly)ValidateMansionClosets(reportRoot);
   ValidateMainFloor(collisionOnly,reportRoot);ValidateArcadeEscapeLoop(reportRoot);
   var checks=new MansionChecks{scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene().path};var cc=ExpansionKit.SweepCapsule();cc.skinWidth=.035f;
   var routes=new[]{
    new[]{V(-47.5f,MainY+.05f,5.1f),V(-47.5f,MainY+.05f,7.15f),V(-55.7f,MainY+.05f,7.15f),V(-55.7f,MainY+.05f,11.6f),V(-48.5f,MainY+.05f,11.6f)},
    new[]{V(-47.5f,MainY+.05f,5.1f),V(-47.5f,MainY+.05f,7.15f),V(-41.7f,MainY+.05f,7.15f),V(-41.7f,MainY+.05f,11.6f)}
   };
   try
   {
    foreach(var route in routes)
    {
     cc.enabled=false;cc.transform.position=mansion.TransformPoint(route[0]);cc.enabled=true;Physics.SyncTransforms();
     foreach(var targetSource in route.Skip(1))
     {
      var target=mansion.TransformPoint(targetSource);for(int i=0;i<700;i++){var delta=target-cc.transform.position;delta.y=0;if(delta.magnitude<.05f)break;cc.Move(Vector3.ClampMagnitude(delta,.065f)+Vector3.down*.025f);}
      float error=Vector3.ProjectOnPlane(target-cc.transform.position,Vector3.up).magnitude;checks.loop.Add(new SweepCheck{target=targetSource,reached=mansion.InverseTransformPoint(cc.transform.position),error=error,passed=error<.15f});
      if(error>=.15f){checks.failures.Add("Media wall escape route blocked toward "+targetSource+" at "+mansion.InverseTransformPoint(cc.transform.position));break;}
     }
    }
   }
   finally{UnityEngine.Object.DestroyImmediate(cc.gameObject);}
   checks.passed=checks.failures.Count==0;File.WriteAllText(reportRoot+(collisionOnly?"/master_media_routes.json":"/review_media_routes.json"),JsonUtility.ToJson(checks,true));
   if(!checks.passed)throw new InvalidOperationException(string.Join("; ",checks.failures));
  }
  public static void BakeLuxuryMasterNavigation()
  {BakeMasterCollisionNavigation();mansion=GameObject.Find(ExpansionMansion.RootName).transform;ValidateLuxuryCurrent(true);}
  public static void CaptureLuxuryInteriors()
  {
   OpenPolish();Directory.CreateDirectory(LuxuryOutput);
   File.WriteAllText(LuxuryOutput+"/after_inspection.json",JsonUtility.ToJson(InspectPolish(),true));
   LuxuryShot("after_living",V(-40.3f,-1.95f,17.2f),V(-49,-1.9f,12));
   LuxuryShot("after_media_wall",V(-48.5f,-1.95f,16.8f),V(-48.5f,-1.80f,8.5f));
   LuxuryShot("after_living_art",V(-57.3f,-1.95f,8.8f),V(-51,-1.8f,15.7f));
   LuxuryShot("after_dining",V(-46.5f,-1.95f,23.1f),V(-53.6f,-1.8f,25.7f));
   LuxuryShot("after_foyer",V(-13.7f,-1.95f,34.5f),V(-20.1f,-1.8f,31.4f));
   LuxuryShot("after_kitchen",V(-37.5f,-1.95f,37.2f),V(-37,-1.8f,42));
   LuxuryShot("after_morning",V(-25.5f,-1.95f,26.4f),V(-17.1f,-1.9f,21.2f));
   LuxuryShot("after_master",V(-45.9f,3.05f,20),V(-49.3f,2.8f,16.1f));
   LuxuryShot("after_gallery",V(-43.25f,3.05f,6.7f),V(-43.25f,3.05f,20.4f));
   LuxuryShot("after_library",V(-37.05f,3.05f,16.8f),V(-40.3f,2.8f,20));
   LuxuryShot("after_studio",V(-37.4f,3.05f,27.8f),V(-43.4f,2.8f,23.8f));
   LuxuryShot("after_conservatory",V(-35.0f,3.05f,12.2f),V(-30.6f,2.8f,7.3f));
   LuxuryShot("after_guest",V(-37.1f,3.05f,10.7f),V(-39.2f,2.8f,7.5f));
   GroundPlan("luxury_main_plan");File.Copy(MainOutput+"/luxury_main_plan.png",LuxuryOutput+"/after_main_plan.png",true);File.Delete(MainOutput+"/luxury_main_plan.png");
   Debug.Log("[MansionLuxury] Final rooms captured with their saved gameplay lighting.");
  }
 }
}
#endif
