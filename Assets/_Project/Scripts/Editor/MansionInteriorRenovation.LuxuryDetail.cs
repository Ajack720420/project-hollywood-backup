#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using ProjectHollywood.Interaction;

namespace ProjectHollywood.Editor
{
 public static partial class MansionInteriorRenovation
 {
  const string DetailRoot="Assets/_Project/MansionLuxuryDetail20261019";
  const string DetailOutput="../Porting/MansionLuxuryDetail20261019";
  const string DetailName="Mansion luxury detail — spa, joinery and flush doors";
  static Transform detail;
  [Serializable]class DoorDetailSurvey{public string name,path;public Vector3 meshSize,meshCenter,scale;public string collider;}
  [Serializable]class DetailSurvey{public List<DoorDetailSurvey> doors=new List<DoorDetailSurvey>();}
  public static void SurveyLuxuryDetails()
  {
   OpenPolish();Directory.CreateDirectory(DetailOutput);File.WriteAllText(DetailOutput+"/before_inspection.json",JsonUtility.ToJson(InspectPolish(),true));
   var report=new DetailSurvey();
   foreach(var door in mansion.GetComponentsInChildren<DoorInteractable>())
   foreach(var r in door.GetComponentsInChildren<MeshRenderer>())
   {
    var mesh=r.GetComponent<MeshFilter>().sharedMesh;
    report.doors.Add(new DoorDetailSurvey{name=r.name,path=Hierarchy(r.transform,mansion),meshSize=mesh.bounds.size,meshCenter=mesh.bounds.center,scale=r.transform.lossyScale,collider=door.blockingCollider?door.blockingCollider.name:"NONE"});
   }
   File.WriteAllText(DetailOutput+"/door_survey.json",JsonUtility.ToJson(report,true));
   DetailShot("before_spa",V(-49.8f,3.05f,22.4f),V(-46.1f,3.2f,26.2f));
   DetailShot("before_bath",V(-45.4f,3.05f,25.9f),V(-49.2f,2.8f,27.4f));
   DetailShot("before_kitchen",V(-30.5f,-1.95f,38.7f),V(-38,-2.1f,43));
   DetailShot("before_library_door",V(-38.0f,3.05f,17.9f),V(-40.2f,2.9f,21.3f));
   DetailShot("before_guest",V(-37.1f,3.05f,10.7f),V(-39.2f,2.8f,7.5f));
   Debug.Log("[MansionLuxuryDetail] Current bathroom, kitchen and door survey saved.");
  }
  static void DetailShot(string label,Vector3 from,Vector3 to)
  {
   Shot("detail_"+label,mansion.TransformPoint(from),mansion.TransformPoint(to),false);
   File.Copy(Output+"/detail_"+label+".png",DetailOutput+"/"+label+".png",true);File.Delete(Output+"/detail_"+label+".png");
  }
 }
}
#endif
