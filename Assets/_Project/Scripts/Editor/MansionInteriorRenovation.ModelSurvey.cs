#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using ProjectHollywood.Editor.Expansion;

namespace ProjectHollywood.Editor
{
 public static partial class MansionInteriorRenovation
 {
  const string ModelOutput="../Porting/MansionModelPolish20261019";
  static void OpenMaster()
  {Directory.CreateDirectory(ModelOutput);EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);mansion=GameObject.Find(ExpansionMansion.RootName).transform;work=mansion.Find(RenovationName);}
  // Inventory of every visible mansion renderer: which ones still use generated primitives.
  public static void SurveyModelPolish()
  {
   OpenMaster();var rows=new List<string>{"name\tparent\tmesh\tverts\tsize\tmin\tmaterials"};
   foreach(var r in mansion.GetComponentsInChildren<MeshRenderer>())
   {
    if(!r.enabled)continue;var f=r.GetComponent<MeshFilter>();if(!f||!f.sharedMesh)continue;var b=LocalBounds(r,mansion);
    rows.Add(r.name+"\t"+(r.transform.parent?r.transform.parent.name:"")+"\t"+(AssetDatabase.GetAssetPath(f.sharedMesh)+"#"+f.sharedMesh.name)+"\t"+f.sharedMesh.vertexCount+"\t"+f.sharedMesh.bounds.size.ToString("F3")+"\t"+b.min.ToString("F2")+"\t"+string.Join("|",r.sharedMaterials.Select(m=>m?m.name:"NULL")));
   }
   File.WriteAllLines(ModelOutput+"/survey.tsv",rows);Debug.Log("[ModelPolish] Survey rows: "+rows.Count);
  }
  // Room-scale review from the earlier passes' viewpoints, to find what still reads as blockout.
  static readonly (string label,Vector3 from,Vector3 to)[] ModelRoomViews={
   ("living",V(-48.5f,-1.95f,16.8f),V(-48.5f,-1.80f,8.5f)),("living_seating",V(-43.2f,-1.95f,9.1f),V(-48.6f,-2.5f,14.2f)),
   ("dining",V(-58.0f,-1.95f,22.7f),V(-52.0f,-2.0f,25.7f)),("foyer",V(-13.7f,-1.95f,34.5f),V(-24,-1.8f,33.5f)),
   ("kitchen",V(-30.5f,-1.95f,38.7f),V(-38,-2.1f,43)),("morning",V(-21.6f,-1.95f,17.8f),V(-14.1f,-2.3f,21.2f)),
   ("master",V(-45.9f,3.05f,20),V(-49.3f,2.8f,16.1f)),("walk_in",V(-48.2f,3.05f,12.5f),V(-45.3f,2.95f,8.5f)),
   ("walk_in_reverse",V(-46.35f,3.05f,6.6f),V(-50.9f,2.95f,11.5f)),("library",V(-37.05f,3.05f,16.8f),V(-40.3f,3.0f,20)),
   ("library_desk",V(-40.9f,3.05f,19.5f),V(-38.9f,2.9f,15.1f)),("studio",V(-42.9f,3.05f,27.0f),V(-36.7f,3.0f,23.4f)),
   ("gallery_lounge",V(-35.1f,3.05f,20),V(-29.4f,2.8f,15.8f)),("conservatory",V(-35.0f,3.05f,12.2f),V(-30.6f,2.8f,7.3f)),
   ("spa",V(-49.8f,3.05f,22.4f),V(-46.1f,3.2f,26.2f)),("guest",V(-40.8f,3.05f,12.2f),V(-39,2.8f,7.0f)),
   ("stair_hall",V(-38.1f,-1.92f,19.4f),V(-31.8f,-.65f,25.2f)),("west_reading",V(-62.5f,-1.95f,10f),V(-66.5f,-2.2f,16.5f))};
  // Per-submesh bounds and distinct height levels of recovered meshes, for faithful rebuilds.
  public static void DumpRecoveredMeshes()
  {
   OpenMaster();var lines=new List<string>();
   foreach(string id in new[]{"StaticMeshComponent0_5305","StaticMeshComponent0_4803","StaticMeshComponent0_4817","StaticMeshComponent0_4818","StaticMeshComponent0_4812","StaticMeshComponent0_4810","StaticMeshComponent0_4805","StaticMeshComponent0_5321"})
   {
    var r=Original(id);var f=r.GetComponent<MeshFilter>();var m=f.sharedMesh;var t=r.transform;
    lines.Add($"== {r.name} mesh={m.name} readable={m.isReadable} scale={t.lossyScale} rot={t.rotation.eulerAngles} colliders={string.Join(",",r.GetComponents<Collider>().Select(c=>c.GetType().Name+(c is MeshCollider mc&&mc.sharedMesh?":"+mc.sharedMesh.name:"")))} bounds={LocalBounds(r,mansion).min:F3}..{LocalBounds(r,mansion).max:F3}");
    using var data=MeshUtility.AcquireReadOnlyMeshData(m);var d=data[0];using var vs=new Unity.Collections.NativeArray<Vector3>(d.vertexCount,Unity.Collections.Allocator.Temp);d.GetVertices(vs);
    for(int s=0;s<d.subMeshCount;s++)
    {
     var desc=d.GetSubMesh(s);using var ix=new Unity.Collections.NativeArray<int>(desc.indexCount,Unity.Collections.Allocator.Temp);d.GetIndices(ix,s);
     var pts=ix.Select(i=>mansion.InverseTransformPoint(t.TransformPoint(vs[i+desc.baseVertex]))).ToArray();if(pts.Length==0)continue;
     var min=pts.Aggregate(Vector3.Min);var max=pts.Aggregate(Vector3.Max);var ys=pts.Select(p=>Mathf.Round(p.y*100)/100).Distinct().OrderBy(y=>y).ToArray();
     lines.Add($"  sub{s} {(s<r.sharedMaterials.Length&&r.sharedMaterials[s]?r.sharedMaterials[s].name:"-")} tris={desc.indexCount/3} min={min:F3} max={max:F3} levels={string.Join(" ",ys.Take(40))}");
    }
   }
   File.WriteAllLines(ModelOutput+"/recovered_meshes.txt",lines);Debug.Log("[ModelPolish] Recovered mesh dump written.");
  }
  public static void InspectRecoveredShapes()
  {
   OpenMaster();string folder=ModelOutput+"/inspect";Directory.CreateDirectory(folder);
   foreach(var (label,id) in new[]{("tub","StaticMeshComponent0_5305"),("island","StaticMeshComponent0_4803"),("range","StaticMeshComponent0_4817"),("prep","StaticMeshComponent0_4818")})
   {
    var b=Original(id).bounds;var c=b.center;float reach=b.extents.magnitude*1.5f+.6f;int i=0;
    foreach(var dir in new[]{new Vector3(1,.8f,1),new Vector3(-1,.8f,1),new Vector3(1,.8f,-1),new Vector3(-1,.8f,-1),new Vector3(0,3,.01f)})
    {
     Shot("inspect_tmp",c+dir.normalized*reach,c,true);File.Copy(Output+"/inspect_tmp.png",folder+"/"+label+"_"+(i++)+".png",true);
    }
   }
   Debug.Log("[ModelPolish] Inspection shots written.");
  }
  // How faceted a mesh's shading is: mean angle between vertex normals and their faces' normals.
  public static void MeasureFaceting()
  {
   OpenMaster();var lines=new List<string>();var seen=new HashSet<Mesh>();
   foreach(var r in mansion.GetComponentsInChildren<MeshRenderer>().Where(x=>x.enabled))
   {
    var m=r.GetComponent<MeshFilter>()?.sharedMesh;if(!m||!m.isReadable||seen.Contains(m)||m.vertexCount<300||AssetDatabase.GetAssetPath(m).Contains("MansionModelPolish"))continue;seen.Add(m);
    var v=m.vertices;var n=m.normals;var t=m.triangles;if(n.Length==0)continue;double sum=0;int count=0,flat=0;
    var posGroups=v.Select((p,i)=>(p,i)).GroupBy(x=>new Vector3Int(Mathf.RoundToInt(x.p.x*1e4f),Mathf.RoundToInt(x.p.y*1e4f),Mathf.RoundToInt(x.p.z*1e4f))).Count();
    for(int i=0;i<t.Length;i+=3){var fn=Vector3.Cross(v[t[i+1]]-v[t[i]],v[t[i+2]]-v[t[i]]).normalized;for(int k=0;k<3;k++){float a=Vector3.Angle(fn,n[t[i+k]]);sum+=a;count++;if(a<1)flat++;}}
    lines.Add($"{r.name}\t{m.name}\tverts={m.vertexCount}\tuniquePos={posGroups}\tmeanDev={sum/count:F1}\tflatCorners={(float)flat/count:P0}");
   }
   File.WriteAllLines(ModelOutput+"/faceting.tsv",lines.OrderByDescending(l=>l));Debug.Log("[ModelPolish] Faceting measured: "+lines.Count);
  }
  public static void CaptureModelRooms()
  {
   OpenMaster();string folder=ModelOutput+"/rooms";Directory.CreateDirectory(folder);var doors=Object.FindObjectsByType<ProjectHollywood.Interaction.BuiltInClosetDoor>(FindObjectsInactive.Exclude,FindObjectsSortMode.InstanceID);
   try{foreach(var d in doors)d.PreviewPose(true);foreach(var v in ModelRoomViews)ModelShot(folder+"/"+v.label+".png",mansion.TransformPoint(v.from),mansion.TransformPoint(v.to),66);}
   finally{foreach(var d in doors)d.PreviewPose(false);}
   Debug.Log("[ModelPolish] Room views captured.");
  }
 }
}
#endif
