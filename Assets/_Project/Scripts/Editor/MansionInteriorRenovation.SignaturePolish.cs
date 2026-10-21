#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Unity.Collections;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using ProjectHollywood.Interaction;

namespace ProjectHollywood.Editor
{
 public static partial class MansionInteriorRenovation
 {
  const string SignatureRoot="Assets/_Project/MansionSignaturePolish20261019";
  const string SignatureOutput="../Porting/MansionSignaturePolish20261019";
  const string SignatureName="Mansion signature polish — stair hall, walk-in and lounges";
  static Transform signature;
  [Serializable]class TreadPlane{public string stair;public float y;public Vector3 min,max;}
  [Serializable]class SignatureSurvey{public List<TreadPlane> treads=new List<TreadPlane>();}
  static List<TreadPlane> SignatureTreads(MeshRenderer r)
  {
   var planes=new Dictionary<int,TreadPlane>();var filter=r.GetComponent<MeshFilter>();using var data=MeshUtility.AcquireReadOnlyMeshData(filter.sharedMesh);using var vertices=new NativeArray<Vector3>(data[0].vertexCount,Allocator.Temp);data[0].GetVertices(vertices);
   bool small=data[0].indexFormat==IndexFormat.UInt16;var shortIndices=small?data[0].GetIndexData<ushort>():default;var wideIndices=small?default:data[0].GetIndexData<int>();
   for(int sub=0;sub<data[0].subMeshCount;sub++)
   {
    var desc=data[0].GetSubMesh(sub);if(desc.topology!=MeshTopology.Triangles)continue;
    for(int index=desc.indexStart;index<desc.indexStart+desc.indexCount;index+=3)
    {
     int A=(small?shortIndices[index]:wideIndices[index])+desc.baseVertex,B=(small?shortIndices[index+1]:wideIndices[index+1])+desc.baseVertex,C=(small?shortIndices[index+2]:wideIndices[index+2])+desc.baseVertex;
     var a=mansion.InverseTransformPoint(filter.transform.TransformPoint(vertices[A]));var b=mansion.InverseTransformPoint(filter.transform.TransformPoint(vertices[B]));var c=mansion.InverseTransformPoint(filter.transform.TransformPoint(vertices[C]));
     var normal=Vector3.Cross(b-a,c-a);if(normal.sqrMagnitude<.00001f||normal.normalized.y<.99f)continue;float y=(a.y+b.y+c.y)/3;
     if(y<MainY-.025f||y>UpperFloor+.035f||Mathf.Max(a.y,Mathf.Max(b.y,c.y))-Mathf.Min(a.y,Mathf.Min(b.y,c.y))>.006f)continue;
     int key=Mathf.RoundToInt(y*1000);if(!planes.TryGetValue(key,out var plane)){plane=new TreadPlane{stair=r.name,y=y,min=Vector3.one*float.MaxValue,max=Vector3.one*float.MinValue};planes[key]=plane;}
     plane.min=Vector3.Min(plane.min,Vector3.Min(a,Vector3.Min(b,c)));plane.max=Vector3.Max(plane.max,Vector3.Max(a,Vector3.Max(b,c)));
    }
   }
   return planes.Values.Where(p=>Mathf.Max(p.max.x-p.min.x,p.max.z-p.min.z)>1.0f&&Mathf.Min(p.max.x-p.min.x,p.max.z-p.min.z)>.08f).OrderBy(p=>p.y).ToList();
  }
  public static void SurveySignatureInteriors()
  {
   OpenPolish();Directory.CreateDirectory(SignatureOutput);File.WriteAllText(SignatureOutput+"/before_inspection.json",JsonUtility.ToJson(InspectPolish(),true));
   var survey=new SignatureSurvey();foreach(string id in new[]{"StaticMeshComponent0_5073","StaticMeshComponent0_5075"})survey.treads.AddRange(SignatureTreads(Original(id)));
   File.WriteAllText(SignatureOutput+"/stair_treads.json",JsonUtility.ToJson(survey,true));CaptureSignatureViews("before");Debug.Log("[MansionSignature] Saved current stairs, walk-in and lounge survey.");
  }
  static void SignatureShot(string label,Vector3 from,Vector3 to)
  {Shot("signature_"+label,mansion.TransformPoint(from),mansion.TransformPoint(to),false);File.Copy(Output+"/signature_"+label+".png",SignatureOutput+"/"+label+".png",true);File.Delete(Output+"/signature_"+label+".png");}
  static void CaptureSignatureViews(string phase)
  {
   SignatureShot(phase+"_stair_hall",V(-38.1f,-1.92f,19.4f),V(-31.8f,-.65f,25.2f));
   SignatureShot(phase+"_stair_landing",V(-37.9f,3.05f,27.5f),V(-31.2f,1.45f,24.0f));
   SignatureShot(phase+"_gallery_lounge",V(-35.1f,3.05f,20),V(-29.4f,2.8f,15.8f));
   SignatureShot(phase+"_conservatory",V(-35.0f,3.05f,12.2f),V(-30.6f,2.8f,7.3f));
   SignatureShot(phase+"_walk_in",V(-48.2f,3.05f,12.5f),V(-45.3f,2.95f,8.5f));
   SignatureShot(phase+"_walk_in_reverse",V(-46.35f,3.05f,6.6f),V(-50.9f,2.95f,11.5f));
   SignatureShot(phase+"_living",V(-48.5f,-1.95f,16.8f),V(-48.5f,-1.80f,8.5f));
   SignatureShot(phase+"_morning",V(-25.5f,-1.95f,26.4f),V(-17.1f,-1.9f,21.2f));
   SignatureShot(phase+"_morning_seating",V(-15.6f,-1.95f,17.0f),V(-19.6f,-2.05f,22.0f));
  }
 }
}
#endif
