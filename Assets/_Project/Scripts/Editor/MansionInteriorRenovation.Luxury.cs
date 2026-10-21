#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace ProjectHollywood.Editor
{
 public static partial class MansionInteriorRenovation
 {
  const string LuxuryRoot="Assets/_Project/MansionLuxury20261019";
  const string LuxuryOutput="../Porting/MansionLuxury20261019";
  const string LuxuryName="Mansion modern luxury — tailored interiors and lighting";
  static Transform luxury;
  public static void SurveyLuxuryInteriors()
  {
   OpenPolish();Directory.CreateDirectory(LuxuryOutput);
   File.WriteAllText(LuxuryOutput+"/before_inspection.json",JsonUtility.ToJson(InspectPolish(),true));
   File.WriteAllLines(LuxuryOutput+"/all_material_slots.tsv",new[]{"object\tpath\tmaterials\tmin\tmax"}.Concat(mansion.GetComponentsInChildren<MeshRenderer>(true).Where(r=>r.enabled&&r.gameObject.activeInHierarchy).Select(r=>r.name+"\t"+Hierarchy(r.transform,mansion)+"\t"+string.Join(" | ",r.sharedMaterials.Select(m=>m?m.name:"NULL"))+"\t"+LocalBounds(r,mansion).min+"\t"+LocalBounds(r,mansion).max)));
   LuxuryShot("before_living",V(-40.3f,-1.95f,17.2f),V(-49,-1.9f,12));
   LuxuryShot("before_dining",V(-46.5f,-1.95f,23.1f),V(-53.6f,-1.8f,25.7f));
   LuxuryShot("before_foyer",V(-13.7f,-1.95f,34.5f),V(-24,-1.8f,33.5f));
   LuxuryShot("before_kitchen",V(-37.5f,-1.95f,37.2f),V(-37,-1.8f,42));
   LuxuryShot("before_master",V(-45.9f,3.05f,20),V(-49.3f,2.8f,16.1f));
   LuxuryShot("before_gallery",V(-43.25f,3.05f,6.7f),V(-43.25f,3.05f,20.4f));
   LuxuryShot("before_library",V(-37.05f,3.05f,16.8f),V(-40.3f,2.8f,20));
   LuxuryShot("before_studio",V(-37.4f,3.05f,27.8f),V(-43.4f,2.8f,23.8f));
   LuxuryShot("before_lower_lounge",V(-31,-8.55f,19),V(-40,-8.4f,20));
   Debug.Log("[MansionLuxury] Baseline interior and finish survey captured.");
  }
  static void LuxuryShot(string label,Vector3 from,Vector3 to,bool inspection=false)
  {
   Shot("luxury_"+label,mansion.TransformPoint(from),mansion.TransformPoint(to),inspection);
   File.Copy(Output+"/luxury_"+label+".png",LuxuryOutput+"/"+label+".png",true);
   File.Delete(Output+"/luxury_"+label+".png");
  }
 }
}
#endif
