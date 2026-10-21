#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using ProjectHollywood.Editor.Expansion;

namespace ProjectHollywood.Editor
{
 // Survey and review captures for the mansion exterior revamp (world coordinates; the mansion faces south).
 public static partial class MansionInteriorRenovation
 {
  const string ExteriorOutput="../Porting/MansionExterior20261019";
  static readonly (string label,Vector3 from,Vector3 to)[] ExteriorViews={
   ("aerial_south",new Vector3(4,42,8),new Vector3(4,0,88)),("aerial_east",new Vector3(92,48,92),new Vector3(4,0,92)),
   ("aerial_west",new Vector3(-80,40,60),new Vector3(4,0,100)),("aerial_rear",new Vector3(10,40,175),new Vector3(4,0,95)),
   ("street_approach",new Vector3(4,1.7f,30),new Vector3(4,7,80)),("forecourt_west",new Vector3(-24,1.7f,47),new Vector3(14,4,62)),
   ("forecourt_east",new Vector3(36,1.7f,47),new Vector3(0,4,62)),("east_garden",new Vector3(55,1.7f,48),new Vector3(45,3,120)),
   ("east_garden_mid",new Vector3(57,1.7f,95),new Vector3(30,4,95)),("rear_lawn",new Vector3(58,1.7f,138),new Vector3(-30,3,133)),
   ("rear_lawn_west",new Vector3(-40,1.7f,139),new Vector3(30,3,132)),("west_garden",new Vector3(-40,1.7f,140),new Vector3(-36,3,60)),
   ("pool_from_lounge",new Vector3(57.6f,1.7f,71.2f),new Vector3(57.6f,.5f,100)),("pool_grotto",new Vector3(57.6f,1.7f,91),new Vector3(57.6f,1.8f,105)),
   ("grotto_side",new Vector3(64.6f,1.7f,97),new Vector3(57.6f,1.4f,106)),("spa_close",new Vector3(61,1.6f,78.4f),new Vector3(57.6f,.3f,82.2f)),
   ("fire_lounge",new Vector3(63.2f,1.7f,70.6f),new Vector3(57.6f,.5f,75.8f)),("loungers",new Vector3(50.6f,1.7f,84.5f),new Vector3(52.5f,.3f,95)),
   ("fountain",new Vector3(-6,1.7f,44.6f),new Vector3(-6,1.1f,50)),("motor_court",new Vector3(32,1.7f,45),new Vector3(-10,2,55)),
   ("estate_wall",new Vector3(61.5f,1.6f,58),new Vector3(66,1.6f,64)),("entry_piers",new Vector3(4,1.7f,38.5f),new Vector3(4,2,47)),("outdoor_bar",new Vector3(48.2f,1.7f,72.5f),new Vector3(43.6f,1,78)),("monument",new Vector3(-16,1.7f,40.2f),new Vector3(-16,.8f,45))};
  public static void SurveyExterior()
  {
   OpenMaster();Directory.CreateDirectory(ExteriorOutput);var rows=new List<string>{"root\tname\tmesh\tmin\tmax\tcollider\tmaterials"};
   var site=new Rect(-46,40,114,104);
   foreach(var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude,FindObjectsSortMode.InstanceID))
   {
    if(!r.enabled)continue;var b=r.bounds;if(!site.Contains(new Vector2(b.center.x,b.center.z)))continue;
    var top=r.transform;while(top.parent)top=top.parent;var f=r.GetComponent<MeshFilter>();
    rows.Add($"{top.name}\t{r.name}\t{(f&&f.sharedMesh?f.sharedMesh.name:"-")}\t{b.min:F2}\t{b.max:F2}\t{(r.GetComponent<Collider>()?r.GetComponent<Collider>().GetType().Name:"-")}\t{string.Join("|",r.sharedMaterials.Select(m=>m?m.name:"NULL"))}");
   }
   File.WriteAllLines(ExteriorOutput+"/exterior_survey.tsv",rows);
   var gameplay=new List<string>();
   foreach(var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include,FindObjectsSortMode.InstanceID))
    if(site.Contains(new Vector2(t.position.x,t.position.z))&&(t.name.StartsWith("Yard_")||t.name.Contains("Spawn")||t.name.StartsWith("HidingSpot")||t.name.StartsWith("Interior_")||t.GetComponent<Unity.Netcode.NetworkObject>()))
     gameplay.Add($"{t.name}\t{t.position:F2}\t{string.Join(",",t.GetComponents<Component>().Select(c=>c.GetType().Name))}");
   File.WriteAllLines(ExteriorOutput+"/exterior_gameplay.tsv",gameplay);
   CaptureExterior("before");Debug.Log($"[Exterior] Survey: {rows.Count} renderers, {gameplay.Count} gameplay objects.");
  }
  static void CaptureExterior(string phase)
  {
   string folder=ExteriorOutput+"/"+phase;Directory.CreateDirectory(folder);
   foreach(var v in ExteriorViews)ModelShot(folder+"/"+v.label+".png",v.from,v.to,v.from.y>10?55:68);
   ModelShot(folder+"/plan_top.png",new Vector3(10,150,92),new Vector3(10,0,92.01f),55);
  }
  public static void DiagnoseBathReachVariants()
  {
   var lines=new List<string>();
   foreach(var variant in new[]{"Cypress trunk collision","Chaise collision","Umbrella pole collision","Pergola post collision","Bar stool collision"})
   {
    OpenMaster();var root=GameObject.Find(ExtName);
    foreach(var c in root.GetComponentsInChildren<Collider>())if(c.name==variant)c.enabled=false;
    lines.Add("without "+variant);
    Physics.SyncTransforms();var data=ProjectHollywood.Player.BotNavigationWorld.BuildCollisionData();var reg=UnityEngine.AI.NavMesh.AddNavMeshData(data);
    var spawn=GameObject.Find("HunterSpawn_1");UnityEngine.AI.NavMesh.SamplePosition(spawn.transform.position,out var a,2,UnityEngine.AI.NavMesh.AllAreas);
    var to=mansion.TransformPoint(new Vector3(-46,1.4f,26));UnityEngine.AI.NavMesh.SamplePosition(to,out var b,2,UnityEngine.AI.NavMesh.AllAreas);
    var path=new UnityEngine.AI.NavMeshPath();UnityEngine.AI.NavMesh.CalculatePath(a.position,b.position,UnityEngine.AI.NavMesh.AllAreas,path);
    lines.Add($"{variant}: {path.status} end {(path.corners.Length>0?path.corners.Last().ToString("F2"):"-")} navBounds {data.sourceBounds}");
    UnityEngine.AI.NavMesh.RemoveNavMeshData(reg);
   }
   File.WriteAllLines(ExteriorOutput+"/bath_variants.txt",lines);Debug.Log("[Exterior] Bath variants written.");
  }
  public static void DiagnoseBathReach()
  {
   OpenMaster();var data=ProjectHollywood.Player.BotNavigationWorld.BuildCollisionData();var reg=UnityEngine.AI.NavMesh.AddNavMeshData(data);var lines=new List<string>();
   try
   {
    var spawn=GameObject.Find("HunterSpawn_1")??Object.FindObjectsByType<Transform>(FindObjectsInactive.Include,FindObjectsSortMode.InstanceID).First(t=>t.name.StartsWith("HunterSpawn"))?.gameObject;
    var to=mansion.TransformPoint(new Vector3(-46,1.4f,26));lines.Add($"spawn {spawn.name} {spawn.transform.position} target {to}");
    foreach(float r in new[]{.5f,1f,2f,4f}){bool ok=UnityEngine.AI.NavMesh.SamplePosition(to,out var hit,r,UnityEngine.AI.NavMesh.AllAreas);lines.Add($"sample r{r}: {ok} {(ok?hit.position.ToString("F2"):"")}");}
    UnityEngine.AI.NavMesh.SamplePosition(spawn.transform.position,out var a,2,UnityEngine.AI.NavMesh.AllAreas);
    foreach(var probe in new[]{to,mansion.TransformPoint(new Vector3(-43.2f,1.43f,18)),mansion.TransformPoint(new Vector3(-37.3f,1.43f,27.6f)),mansion.TransformPoint(new Vector3(-49.0f,1.43f,24.7f))})
    {
     if(!UnityEngine.AI.NavMesh.SamplePosition(probe,out var b,2,UnityEngine.AI.NavMesh.AllAreas)){lines.Add($"probe {probe:F1}: no nav");continue;}
     var path=new UnityEngine.AI.NavMeshPath();UnityEngine.AI.NavMesh.CalculatePath(a.position,b.position,UnityEngine.AI.NavMesh.AllAreas,path);
     lines.Add($"probe {probe:F1} nav {b.position:F2}: {path.status} corners {path.corners.Length} end {(path.corners.Length>0?path.corners.Last().ToString("F2"):"-")}");
    }
   }
   finally{UnityEngine.AI.NavMesh.RemoveNavMeshData(reg);}
   File.WriteAllLines(ExteriorOutput+"/bath_diagnosis.txt",lines);Debug.Log("[Exterior] Bath diagnosis written.");
  }
  // False-colour map of the shell's original materials (in memory only; the scene is not saved).
  public static void FalseColorFacade()
  {
   OpenMaster();var palette=new Dictionary<string,Color>{{"MI_Mansion_01",Color.red},{"MI_Brick_Pattern_01",Color.green},{"MI_Brick",new Color(0,.5f,0)},{"MI_Trim_Metal_Beams",Color.blue},{"MI_Roof",Color.yellow},{"MI_Glass_Base_2",Color.cyan},{"MI_Trim_Wood",Color.magenta},{"MI_Chrome",new Color(1,.5f,0)},{"MI_Wood",new Color(.5f,0,1)},{"MI_Wall_01a",new Color(1,.7f,.7f)},{"MI_OldBrick",new Color(.4f,.3f,0)}};
   var unlit=palette.ToDictionary(k=>k.Key,k=>{var m=new Material(Shader.Find("Universal Render Pipeline/Unlit"));m.SetColor("_BaseColor",k.Value);return m;});
   var other=new Material(Shader.Find("Universal Render Pipeline/Unlit"));other.SetColor("_BaseColor",new Color(.25f,.25f,.25f));var counts=new Dictionary<string,int>();
   foreach(var r in mansion.GetComponentsInChildren<MeshRenderer>())
   {
    var mats=r.sharedMaterials;for(int i=0;i<mats.Length;i++){string n=mats[i]?mats[i].name:"";if(unlit.TryGetValue(n,out var u)){mats[i]=u;counts[n]=counts.TryGetValue(n,out var c)?c+1:1;}else mats[i]=other;}r.sharedMaterials=mats;
   }
   foreach(var r in GameObject.Find(ExtName).GetComponentsInChildren<Renderer>())r.enabled=false;
   string folder=ExteriorOutput+"/falsecolor";Directory.CreateDirectory(folder);
   foreach(var v in ExteriorViews.Where(v=>new[]{"forecourt_west","forecourt_east","east_garden_mid","rear_lawn","west_garden","aerial_south","aerial_east","aerial_rear","fountain","outdoor_bar"}.Contains(v.label)))ModelShot(folder+"/"+v.label+".png",v.from,v.to,v.from.y>10?55:68);
   File.WriteAllLines(folder+"/counts.txt",counts.Select(k=>k.Key+" "+k.Value));Debug.Log("[Exterior] False colour written.");
  }
  public static void SurveyCars()
  {
   OpenMaster();var lines=new List<string>();
   foreach(var name in new[]{"DHB_Car_SUV","DHB_Car_Sedan"})
   {
    var car=Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude,FindObjectsSortMode.InstanceID).First(t=>t.name==name);
    lines.Add($"== {name} at {car.position} rot {car.eulerAngles} scale {car.lossyScale} bounds {ExpansionKit.RenderBounds(car.gameObject).size} colliders {string.Join(",",car.GetComponentsInChildren<Collider>().Select(c=>c.GetType().Name+":"+c.name))} net {car.GetComponentInChildren<Unity.Netcode.NetworkObject>()!=null}");
    foreach(var r in car.GetComponentsInChildren<MeshRenderer>())lines.Add($"  {r.name}: {string.Join(" | ",r.sharedMaterials.Select(m=>m?m.name+" "+m.GetColor("_BaseColor"):"null"))}");
   }
   File.WriteAllLines(ExteriorOutput+"/cars.txt",lines);Debug.Log("[Exterior] Cars surveyed.");
  }
  // Player-height close-ups (0.6-1.5 m) of each exterior piece; the same cameras are reused for comparisons.
  static readonly (string label,Vector3 from,Vector3 to)[] ExteriorCloseViews={
   ("hedge",new Vector3(-12,1.6f,52.4f),new Vector3(-12,.5f,54.4f)),("pier_lantern",new Vector3(-31.7f,1.7f,42.6f),new Vector3(-31.7f,2.4f,44.35f)),
   ("wall_bay",new Vector3(63.8f,1.6f,58),new Vector3(66,1.4f,60)),("lantern_post",new Vector3(4,1.7f,47.2f),new Vector3(4,2.6f,45.2f)),
   ("bollard",new Vector3(44.6f,1.4f,59),new Vector3(45.75f,.4f,60)),("fountain_rim",new Vector3(-6,1.5f,46.4f),new Vector3(-6,.5f,48.2f)),
   ("fountain_bowl",new Vector3(-4.6f,1.7f,47.4f),new Vector3(-6,1.3f,49.8f)),("pool_corner",new Vector3(52.2f,1.5f,82.4f),new Vector3(54.2f,-.2f,85)),
   ("pool_steps",new Vector3(54.4f,1.6f,83.2f),new Vector3(54.8f,-.6f,85.5f)),("spa_rim",new Vector3(60.4f,1.5f,79.6f),new Vector3(58.6f,.4f,81.4f)),
   ("grotto_rocks",new Vector3(55.5f,1.6f,100.6f),new Vector3(53.5f,1.4f,104)),("waterfall",new Vector3(57.6f,1.6f,100.4f),new Vector3(57.6f,1.2f,103)),
   ("lounger",new Vector3(52.8f,1.5f,86.6f),new Vector3(51.6f,.4f,88)),("umbrella",new Vector3(52.4f,1.6f,90.8f),new Vector3(50.6f,2.2f,89.5f)),
   ("sofa",new Vector3(58.6f,1.5f,75.6f),new Vector3(57.6f,.5f,73.4f)),("fire_table",new Vector3(59.4f,1.4f,76.8f),new Vector3(57.6f,.4f,75.6f)),
   ("fire_bowl",new Vector3(53.2f,1.6f,86.6f),new Vector3(52,1.0f,85.6f)),("pergola_joint",new Vector3(53.6f,1.6f,73.4f),new Vector3(52.8f,2.8f,72.1f)),
   ("bar_island",new Vector3(45.6f,1.6f,76.6f),new Vector3(43.6f,.9f,78)),("monument",new Vector3(-15.2f,1.5f,43.4f),new Vector3(-16,.8f,44.95f)),
   ("motor_pavers",new Vector3(10,1.6f,46),new Vector3(10,0,47.6f)),("deck_tiles",new Vector3(58,1.6f,113),new Vector3(58,0,115)),
   ("walk_tiles",new Vector3(48,1.6f,100),new Vector3(48,0,102)),("cypress_base",new Vector3(63.6f,1.6f,118),new Vector3(65.25f,1.2f,120)),
   ("palm_planter",new Vector3(53.2f,1.6f,79.6f),new Vector3(51.4f,.6f,80.6f)),("facade_uplight",new Vector3(-2,1.6f,52),new Vector3(-2,1.2f,55))};
  public static void CaptureExteriorCloseups(string phase)
  {
   OpenMaster();string folder=ExteriorOutput+"/close_"+phase;Directory.CreateDirectory(folder);
   foreach(var v in ExteriorCloseViews)ModelShot(folder+"/"+v.label+".png",v.from,v.to,60);
   string insp=folder+"_neutral";Directory.CreateDirectory(insp);
   foreach(var v in ExteriorCloseViews){Shot("exterior_tmp",v.from,v.to,true);File.Copy(Output+"/exterior_tmp.png",insp+"/"+v.label+".png",true);}
   Debug.Log("[Exterior] Close-ups written: "+phase);
  }
  public static void CaptureExteriorCloseupsBefore()=>CaptureExteriorCloseups("before");
  public static void CaptureExteriorCloseupsAfter()=>CaptureExteriorCloseups("after");
  public static void DiagnoseLantern()
  {
   OpenMaster();var lines=new List<string>();var p=new Vector3(4,3,45.2f);
   foreach(var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude,FindObjectsSortMode.InstanceID))
    if(r.enabled&&r.bounds.SqrDistance(p)<.6f)lines.Add($"{r.GetType().Name} {r.name} parent {(r.transform.parent?r.transform.parent.name:"-")} bounds {r.bounds.min:F2}..{r.bounds.max:F2} mats {string.Join(",",r.sharedMaterials.Select(m=>m?m.name+"/"+m.shader.name:"null"))}");
   foreach(var l in Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude,FindObjectsSortMode.InstanceID))if(Vector3.Distance(l.transform.position,p)<2)lines.Add($"light {l.name} {l.type} {l.intensity} {l.transform.position:F2} shadows {l.shadows} cookie {l.cookie}");
   lines.Add($"fog {RenderSettings.fog} mode {RenderSettings.fogMode} density {RenderSettings.fogDensity} start {RenderSettings.fogStartDistance} end {RenderSettings.fogEndDistance} color {RenderSettings.fogColor}");
   var post=Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude,FindObjectsSortMode.InstanceID).First(r=>r.name=="Carriage lantern post"&&r.bounds.SqrDistance(p)<.6f);
   var m=post.GetComponent<MeshFilter>().sharedMesh;for(int s=0;s<m.subMeshCount;s++){var sm=m.GetSubMesh(s);lines.Add($"submesh {s} indices {sm.indexCount} bounds {sm.bounds.min:F2}..{sm.bounds.max:F2}");}
   var magenta=new Material(Shader.Find("Universal Render Pipeline/Unlit"));magenta.SetColor("_BaseColor",Color.magenta);var mats=post.sharedMaterials;mats[1]=magenta;post.sharedMaterials=mats;
   ModelShot(ExteriorOutput+"/lantern_debug.png",new Vector3(4,1.7f,47.2f),new Vector3(4,2.6f,45.2f),60);
   File.WriteAllLines(ExteriorOutput+"/lantern.txt",lines);Debug.Log("[Exterior] Lantern diagnosed.");
  }
  public static void DiagnosePalms()
  {
   OpenMaster();var lines=new List<string>();
   foreach(var r in GameObject.Find(ExtName).GetComponentsInChildren<MeshRenderer>().Where(x=>x.name.StartsWith("SM_Veg_PalmTree")))
   {
    var mesh=r.GetComponent<MeshFilter>().sharedMesh;var b=r.bounds;
    using var data=MeshUtility.AcquireReadOnlyMeshData(mesh);using var v=new Unity.Collections.NativeArray<Vector3>(data[0].vertexCount,Unity.Collections.Allocator.Temp);data[0].GetVertices(v);
    var w=v.Select(x=>r.transform.TransformPoint(x)).ToArray();var low=w.Where(x=>x.y<b.min.y+.4f).ToArray();var mid=w.Where(x=>x.y>b.min.y+1f&&x.y<b.min.y+1.6f).ToArray();
    lines.Add($"{r.transform.parent.name} holder {r.transform.parent.position:F2} bounds {b.min:F2}..{b.max:F2} low n={low.Length} avg {(low.Length>0?new Vector3(low.Average(x=>x.x),low.Average(x=>x.y),low.Average(x=>x.z)).ToString("F2"):"-")} trunk1m n={mid.Length} avg {(mid.Length>0?new Vector3(mid.Average(x=>x.x),0,mid.Average(x=>x.z)).ToString("F2"):"-")} submeshes {mesh.subMeshCount} mats {string.Join(",",r.sharedMaterials.Select(m=>m.name))}");
   }
   File.WriteAllLines(ExteriorOutput+"/palms.txt",lines);Debug.Log("[Exterior] Palms diagnosed.");
  }
  public static void CaptureExteriorAfter(){OpenMaster();CaptureExterior("after");Debug.Log("[Exterior] After captures written.");}
  public static void CaptureExteriorInspection()
  {
   OpenMaster();string folder=ExteriorOutput+"/inspection";Directory.CreateDirectory(folder);
   foreach(var v in ExteriorViews){Shot("exterior_tmp",v.from,v.to,true);File.Copy(Output+"/exterior_tmp.png",folder+"/"+v.label+".png",true);}
   Debug.Log("[Exterior] Inspection captures written.");
  }
 }
}
#endif
