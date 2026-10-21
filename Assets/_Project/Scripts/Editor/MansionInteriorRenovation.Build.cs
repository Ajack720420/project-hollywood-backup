#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.AI;
using ProjectHollywood.Editor.Expansion;

namespace ProjectHollywood.Editor
{
 public static partial class MansionInteriorRenovation
 {
  const float UpperFloor=1.381624f;
  const float UpperTop=6.02f;
  const string RenovationName="Renovated mansion interior — oak, library and gallery";
  static Transform mansion,work;
  static Material oak,ivory,sage,walnut,linen,wool,brass,glass,glow,ceiling;
  static readonly List<string> changes=new List<string>();
  static readonly Dictionary<string,Mesh> boxMeshes=new Dictionary<string,Mesh>();
  static Vector3 V(float x,float y,float z)=>new Vector3(x,y,z);
  static Transform Group(Transform p,string name){var t=new GameObject(name).transform;t.SetParent(p,false);return t;}
  static void Folders(){foreach(var folder in new[]{AssetRoot,AssetRoot+"/Materials",AssetRoot+"/Meshes",AssetRoot+"/Review"})Directory.CreateDirectory(folder);AssetDatabase.Refresh();}
  static Material Surface(string name,string set,Color color,float bump=.25f,string albedo=null)
  {
   string target=AssetRoot+"/Materials/"+name+".mat";var m=AssetDatabase.LoadAssetAtPath<Material>(target);
   if(!m){m=new Material(Shader.Find("Universal Render Pipeline/Lit"));AssetDatabase.CreateAsset(m,target);}
   string folder="Assets/_Project/DetroitInteriorPolish/Textures/"+set+"/";
   string Find(string suffix)=>Directory.GetFiles(folder,"*"+suffix).FirstOrDefault();
   Texture2D Load(string p)=>string.IsNullOrEmpty(p)?null:AssetDatabase.LoadAssetAtPath<Texture2D>(p.Replace('\\','/'));
   m.SetTexture("_BaseMap",Load(albedo??Find("_Color.jpg")));m.SetColor("_BaseColor",color);
   m.SetTexture("_BumpMap",Load(Find("_NormalGL.jpg")));m.SetFloat("_BumpScale",bump);m.EnableKeyword("_NORMALMAP");
   m.SetTexture("_MetallicGlossMap",Load(Find("_MetallicSmoothness.png")));m.SetFloat("_Metallic",0);m.SetFloat("_Smoothness",.7f);m.EnableKeyword("_METALLICSPECGLOSSMAP");
   m.SetTexture("_OcclusionMap",Load(Find("_AmbientOcclusion.jpg")));m.SetFloat("_OcclusionStrength",.3f);
   m.enableInstancing=true;EditorUtility.SetDirty(m);return m;
  }
  static Material Solid(string name,Color c,float metal=0,float smooth=.25f,bool emit=false)
  {
   string target=AssetRoot+"/Materials/"+name+".mat";var m=AssetDatabase.LoadAssetAtPath<Material>(target);
   if(!m){m=new Material(Shader.Find("Universal Render Pipeline/Lit"));AssetDatabase.CreateAsset(m,target);}m.SetColor("_BaseColor",c);m.SetFloat("_Metallic",metal);m.SetFloat("_Smoothness",smooth);m.enableInstancing=true;
   if(emit){m.EnableKeyword("_EMISSION");m.SetColor("_EmissionColor",new Color(1,.72f,.38f)*1.6f);}EditorUtility.SetDirty(m);return m;
  }
  static void Materials()
  {
   var ti=(TextureImporter)AssetImporter.GetAtPath(AssetRoot+"/Textures/SmokedOak_BaseColor.png");ti.sRGBTexture=true;ti.mipmapEnabled=true;ti.wrapMode=TextureWrapMode.Repeat;ti.maxTextureSize=1024;ti.anisoLevel=8;ti.textureCompression=TextureImporterCompression.CompressedHQ;ti.SaveAndReimport();
   oak=Surface("Smoked oak • generated albedo + Flint Wood095", "Wood095",Color.white,.17f,AssetRoot+"/Textures/SmokedOak_BaseColor.png");
   ivory=Surface("Warm mineral plaster • Flint Plaster001","Plaster001",new Color(.91f,.86f,.75f),.25f);
   sage=Surface("Library olive plaster • Flint Plaster001","Plaster001",new Color(.37f,.43f,.32f),.23f);
   walnut=Surface("Walnut joinery • Flint Wood095","Wood095",new Color(.38f,.29f,.22f),.27f);
   linen=Surface("Linen upholstery • Flint Fabric076","Fabric076",new Color(.78f,.72f,.59f),.22f);
   wool=Surface("Muted moss wool • Flint Carpet001","Carpet001",new Color(.33f,.37f,.28f),.2f);
   brass=Solid("Aged brass",new Color(.48f,.34f,.15f),.72f,.38f);
   ceiling=Surface("Ceiling chalk • Flint Plaster001","Plaster001",new Color(.96f,.92f,.82f),.15f);
   glow=Solid("Warm opal diffuser",new Color(.94f,.83f,.61f),0,.25f,true);
   glass=Solid("Conservatory clear glass",new Color(.57f,.68f,.63f,.12f),0,.87f);
   glass.SetFloat("_Surface",1);glass.SetFloat("_Blend",0);glass.SetFloat("_ZWrite",0);glass.SetFloat("_SrcBlend",(float)BlendMode.SrcAlpha);glass.SetFloat("_DstBlend",(float)BlendMode.OneMinusSrcAlpha);glass.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");glass.SetOverrideTag("RenderType","Transparent");glass.renderQueue=3000;glass.SetShaderPassEnabled("ShadowCaster",false);
  }
  static Mesh BoxMesh(Vector3 size,float metres)
  {
   string key=$"{size.x:F3}_{size.y:F3}_{size.z:F3}_{metres:F2}";
   if(boxMeshes.TryGetValue(key,out var found))return found;
   string p=AssetRoot+"/Meshes/Box_"+key+".asset";var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(p);
   if(!mesh)
   {
    mesh=new Mesh{name="Metric box "+key};var h=size*.5f;var vs=new List<Vector3>();var ns=new List<Vector3>();var us=new List<Vector2>();var ts=new List<int>();
    void Face(Vector3 n,Vector3 u,Vector3 w,float a,float b)
    {int i=vs.Count;var c=Vector3.Scale(n,h);var hu=Vector3.Scale(u,h);var hw=Vector3.Scale(w,h);vs.AddRange(new[]{c-hu-hw,c+hu-hw,c+hu+hw,c-hu+hw});for(int j=0;j<4;j++)ns.Add(n);us.AddRange(new[]{Vector2.zero,new Vector2(a/metres,0),new Vector2(a/metres,b/metres),new Vector2(0,b/metres)});ts.AddRange(new[]{i,i+2,i+1,i,i+3,i+2});}
    Face(Vector3.up,Vector3.right,Vector3.forward,size.x,size.z);Face(Vector3.down,Vector3.right,Vector3.back,size.x,size.z);Face(Vector3.forward,Vector3.left,Vector3.up,size.x,size.y);Face(Vector3.back,Vector3.right,Vector3.up,size.x,size.y);Face(Vector3.right,Vector3.forward,Vector3.up,size.z,size.y);Face(Vector3.left,Vector3.back,Vector3.up,size.z,size.y);
    mesh.SetVertices(vs);mesh.SetNormals(ns);mesh.SetUVs(0,us);mesh.SetTriangles(ts,0);mesh.RecalculateBounds();mesh.RecalculateTangents();AssetDatabase.CreateAsset(mesh,p);
   }boxMeshes[key]=mesh;return mesh;
  }
  static GameObject Box(Transform p,string name,Vector3 pos,Vector3 size,Material m,bool collision=true,float tile=2)
  {var go=new GameObject(name);go.transform.SetParent(p,false);go.transform.localPosition=pos;go.AddComponent<MeshFilter>().sharedMesh=BoxMesh(size,tile);go.AddComponent<MeshRenderer>().sharedMaterial=m;if(collision)go.AddComponent<BoxCollider>().size=size;go.isStatic=true;return go;}
  static void Reproject(MeshRenderer r)
  {
   var f=r.GetComponent<MeshFilter>();var source=f.sharedMesh;string target=AssetRoot+"/Meshes/Finish_"+r.name.Replace("/","_")+".asset";
   var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(target);if(!mesh)
   {
    using var data=MeshUtility.AcquireReadOnlyMeshData(source);var d=data[0];
    using var vs=new NativeArray<Vector3>(d.vertexCount,Allocator.Temp);using var ns=new NativeArray<Vector3>(d.vertexCount,Allocator.Temp);d.GetVertices(vs);d.GetNormals(ns);
    var uv=new Vector2[d.vertexCount];
    for(int i=0;i<d.vertexCount;i++)
    {var p=mansion.InverseTransformPoint(f.transform.TransformPoint(vs[i]));var n=mansion.InverseTransformDirection(f.transform.TransformDirection(ns[i])).normalized;var a=new Vector3(Mathf.Abs(n.x),Mathf.Abs(n.y),Mathf.Abs(n.z));uv[i]=a.y>=a.x&&a.y>=a.z?new Vector2(p.x/2,p.z/2):a.x>=a.z?new Vector2(p.z/2,p.y/2):new Vector2(p.x/2,p.y/2);}
    mesh=new Mesh{name=source.name+" • mansion metric finish",indexFormat=IndexFormat.UInt32};mesh.SetVertices(vs);mesh.SetNormals(ns);mesh.uv=uv;mesh.subMeshCount=d.subMeshCount;
    for(int j=0;j<d.subMeshCount;j++){var desc=d.GetSubMesh(j);using var ix=new NativeArray<int>(desc.indexCount,Allocator.Temp);d.GetIndices(ix,j);mesh.SetIndices(ix,desc.topology,j,false);}
    mesh.RecalculateBounds();mesh.RecalculateTangents();AssetDatabase.CreateAsset(mesh,target);
   }
   f.sharedMesh=mesh; // Collision remains the recovered source mesh.
  }
  static void FinishExisting()
  {
   int floors=0,walls=0,props=0;
   foreach(var r in mansion.GetComponentsInChildren<MeshRenderer>(true))
   {
    if(!r.GetComponent<MeshFilter>())continue;var b=LocalBounds(r,mansion);var mats=r.sharedMaterials;bool changed=false,architecture=false;
    bool floor=r.name.Contains("Mansion_02_Floor")&&b.max.y<1.6f;bool stair=r.name.Contains("Mansion_02_Stairs");bool upperFacade=r.name.Contains("Mansion_02_")&&b.min.y>.9f&&b.min.y<1.6f&&b.max.y>5;
    for(int i=0;i<mats.Length;i++)
    {
     if(!mats[i])continue;var n=mats[i].name;Material replacement=null;
     if((floor||stair)&&(n.Contains("Marble")||n=="MI_Wood"||n=="MI_TileFloor1")){replacement=oak;floors++;architecture=true;}
     else if(n=="MI_Mansion_Wall_Int_01"||n=="MI_Mansion_Wall_Int_02"||n=="M_wall"||n=="M_ceiling"){replacement=ivory;walls++;architecture=true;}
     else if(upperFacade&&n=="MI_Brick_Pattern_01"){replacement=ivory;walls++;architecture=true;}
     else if((r.name.Contains("Wall_Int")||upperFacade)&&n=="MI_Trim_Wood"){replacement=walnut;architecture=true;}
     else if(r.name.Contains("Prop_Rug")&&n.StartsWith("MI_Rug")){replacement=wool;props++;architecture=true;}
     else if(r.name.Contains("Prop_Bed")&&(n=="MI_Sheet"||n=="MI_Pillow")){replacement=linen;props++;}
     else if(r.name.Contains("Prop_Sofa")&&n.StartsWith("MI_Sofa")){replacement=linen;props++;}
     if(replacement){mats[i]=replacement;changed=true;}
    }
    if(changed){r.sharedMaterials=mats;if(architecture)Reproject(r);}
   }
   changes.Add($"Existing finishes: {floors} floor/stair material slots, {walls} wall/ceiling slots, {props} rug/upholstery slots.");
  }
  static MeshRenderer Original(string id)=>mansion.GetComponentsInChildren<MeshRenderer>(true).FirstOrDefault(r=>r.name.StartsWith(id+"__"));
  static void Retire(string id,string reason)
  {var r=Original(id);if(!r)throw new InvalidOperationException("Missing original "+id);r.gameObject.SetActive(false);changes.Add("Retired "+r.name+": "+reason);}
  static void Wall(Transform parent,string name,Vector2 a,Vector2 b,Material paint,float bottom=UpperFloor,float top=UpperTop)
  {
   bool alongX=Mathf.Abs(b.x-a.x)>Mathf.Abs(b.y-a.y);float length=Vector2.Distance(a,b);if(length<.02f)return;var center=(a+b)*.5f;var t=Group(parent,name);t.localPosition=V(center.x,0,center.y);t.localRotation=Quaternion.Euler(0,alongX?0:90,0);
   Box(t,"Plaster wall",V(0,(bottom+top)*.5f,0),V(length,top-bottom,.17f),paint,true);
   float panelHeight=Mathf.Min(1.04f,top-bottom);
   Box(t,"Walnut panel backing",V(0,bottom+panelHeight*.5f,0),V(length,panelHeight,.205f),walnut,false);
   Box(t,"Skirting",V(0,bottom+.075f,0),V(length,.15f,.25f),walnut,false);
   Box(t,"Chair rail",V(0,bottom+panelHeight,0),V(length,.075f,.25f),walnut,false);
   Box(t,"Crown moulding",V(0,top-.08f,0),V(length,.16f,.28f),ceiling,false);
   int panels=Mathf.Max(1,Mathf.RoundToInt(length/1.25f));float cell=length/panels;
   for(int j=0;j<panels;j++)
   {float x=-length*.5f+cell*(j+.5f);foreach(float side in new[]{-1f,1f}){Box(t,"Recessed panel frame",V(x,bottom+.55f,side*.112f),V(cell-.14f,.71f,.025f),oak,false,1);Box(t,"Walnut inset",V(x,bottom+.55f,side*.13f),V(cell-.22f,.63f,.015f),walnut,false,1);}}
  }
  static void Portal(Transform parent,string name,Vector2 a,Vector2 b,float at,float width,Material paint)
  {
   bool alongX=Mathf.Abs(b.x-a.x)>Mathf.Abs(b.y-a.y);float lo=alongX?a.x:a.y,hi=alongX?b.x:b.y;float c=alongX?a.y:a.x;
   Vector2 P(float t)=>alongX?new Vector2(t,c):new Vector2(c,t);
   Wall(parent,name+" left",P(lo),P(at-width/2),paint);Wall(parent,name+" right",P(at+width/2),P(hi),paint);
   float header=UpperFloor+2.8f;var mid=P(at);var size=alongX?V(width,UpperTop-header,.17f):V(.17f,UpperTop-header,width);
   Box(parent,name+" header",V(mid.x,(header+UpperTop)*.5f,mid.y),size,paint,true);
   foreach(float edge in new[]{at-width/2,at+width/2}){var p=P(edge);Box(parent,name+" carved jamb",V(p.x,UpperFloor+1.4f,p.y),alongX?V(.14f,2.8f,.29f):V(.29f,2.8f,.14f),walnut,false,1);}
   Box(parent,name+" lintel",V(mid.x,header,mid.y),alongX?V(width+.3f,.16f,.29f):V(.29f,.16f,width+.3f),walnut,false,1);
   Box(parent,name+" brass reveal",V(mid.x,header-.075f,mid.y),alongX?V(width,.018f,.3f):V(.3f,.018f,width),brass,false);
  }
  static GameObject Prop(string label,string prefab,Vector3 position,float yaw=0,float desiredWidth=0)
  {
   const string dir="Assets/DetroitModularHomes2026/Generated/Prefabs/";var asset=AssetDatabase.LoadAssetAtPath<GameObject>(dir+prefab+".prefab");if(!asset)throw new InvalidOperationException("Missing "+prefab);
   var go=(GameObject)PrefabUtility.InstantiatePrefab(asset,work);PrefabUtility.UnpackPrefabInstance(go,PrefabUnpackMode.Completely,InteractionMode.AutomatedAction);go.name=label;go.transform.localPosition=position;go.transform.localRotation=Quaternion.Euler(0,yaw,0);
   var bounds=ExpansionKit.RenderBounds(go);if(desiredWidth>0){go.transform.localScale*=desiredWidth/Mathf.Max(.1f,Mathf.Max(bounds.size.x,bounds.size.z));bounds=ExpansionKit.RenderBounds(go);}
   go.transform.position+=Vector3.up*(mansion.TransformPoint(position).y-bounds.min.y);
   foreach(var t in go.GetComponentsInChildren<Transform>(true))t.gameObject.isStatic=true;
   // Keep complex visual silhouettes but use a single furniture-sized collision hull.
   foreach(var col in go.GetComponentsInChildren<Collider>())UnityEngine.Object.DestroyImmediate(col);
   bounds=ExpansionKit.RenderBounds(go);var hull=Group(go.transform,"Furniture collision");hull.rotation=Quaternion.identity;hull.position=bounds.center;var scale=go.transform.lossyScale;hull.localScale=V(1/scale.x,1/scale.y,1/scale.z);var box=hull.gameObject.AddComponent<BoxCollider>();box.size=V(Mathf.Max(.1f,bounds.size.x-.12f),Mathf.Max(.1f,bounds.size.y-.08f),Mathf.Max(.1f,bounds.size.z-.12f));
   return go;
  }
  static void Rug(string name,float x,float z,float sx,float sz,Material mat)
  {Box(work,name+" bound edge",V(x,UpperFloor+.012f,z),V(sx,.018f,sz),walnut,false,.8f);Box(work,name,V(x,UpperFloor+.024f,z),V(sx-.09f,.01f,sz-.09f),mat,false,.6f);}
  static void LightAt(string name,Vector3 p,float intensity,float range,bool shadow=false)
  {var t=Group(work,name);t.localPosition=p;var light=t.gameObject.AddComponent<Light>();light.type=LightType.Point;light.color=new Color(1,.83f,.62f);light.intensity=intensity;light.range=range;light.shadows=shadow?LightShadows.Soft:LightShadows.None;light.shadowStrength=.7f;}
  static void Pendant(string name,float x,float z,float floor=UpperFloor,float top=UpperTop)
  {
   var t=Group(work,name);t.localPosition=V(x,top-.7f,z);Box(t,"Brass suspension",V(0,.33f,0),V(.035f,.68f,.035f),brass,false);
   var shade=GameObject.CreatePrimitive(PrimitiveType.Cylinder);shade.name="Opal glass pendant";shade.transform.SetParent(t,false);shade.transform.localScale=V(.72f,.11f,.72f);shade.GetComponent<Renderer>().sharedMaterial=glow;UnityEngine.Object.DestroyImmediate(shade.GetComponent<Collider>());shade.isStatic=true;
   Box(t,"Brass pendant rim",V(0,-.12f,0),V(.75f,.045f,.75f),brass,false);
   LightAt(name+" illumination",V(x,top-.95f,z),7.5f,9.5f,true);
  }
  static void Rail(float x1,float x2,float z)
  {
   var t=Group(work,"Gallery balustrade overlooking original stair");float y=UpperFloor;
   Box(t,"Continuous walnut handrail",V((x1+x2)/2,y+1.12f,z),V(x2-x1,.1f,.12f),walnut,false);
   Box(t,"Safety collision",V((x1+x2)/2,y+.55f,z),V(x2-x1,1.12f,.12f),glass,true);
   for(float x=x1;x<=x2+.01f;x+=.65f)Box(t,"Slim brass baluster",V(x,y+.55f,z),V(.035f,1.1f,.035f),brass,false);
  }
  static void GlazedWall(string name,Vector2 a,Vector2 b)
  {
   bool alongX=Mathf.Abs(b.x-a.x)>Mathf.Abs(b.y-a.y);float length=Vector2.Distance(a,b);var mid=(a+b)*.5f;float low=2.76f,high=5.9f;
   Box(work,name+" glass",V(mid.x,(low+high)/2,mid.y),alongX?V(length,high-low,.05f):V(.05f,high-low,length),glass,true);
   int count=Mathf.CeilToInt(length/2);for(int i=0;i<=count;i++){var q=Vector2.Lerp(a,b,(float)i/count);Box(work,name+" mullion",V(q.x,(low+high)/2,q.y),V(.065f,high-low,.065f),walnut,false);}
   Box(work,name+" transom",V(mid.x,4.9f,mid.y),alongX?V(length,.07f,.07f):V(.07f,.07f,length),walnut,false);
  }
  static void Upstairs()
  {
   // Replace only the upper east partition, freeing two connections into the new gallery.
   Retire("StaticMeshComponent0_5195","two openings into the gallery");Retire("StaticMeshComponent0_4945","open connection from the gallery to the glazed reading balcony");
   foreach(string id in new[]{"StaticMeshComponent0_4806","StaticMeshComponent0_4807","StaticMeshComponent0_4808","StaticMeshComponent0_4809","StaticMeshComponent0_4819","StaticMeshComponent0_5320","StaticMeshComponent0_5817","StaticMeshComponent0_5323","StaticMeshComponent0_5324","StaticMeshComponent0_5327","StaticMeshComponent0_5316"})Retire(id,"replaced by the authored upstairs rooms and furniture");
   var bed=Original("StaticMeshComponent0_5306");bed.transform.localPosition+=V(.55f,0,3.0f);
   var art=Original("StaticMeshComponent0_5821");art.transform.localPosition+=V(0,0,1.3f);
   // The central gallery is 2.9 m wide. Every side room has a generous framed opening.
   Portal(work,"Master suite gallery entrance",new Vector2(-44.7f,5.55f),new Vector2(-44.7f,21.18f),17.8f,2.05f,ivory);
   Portal(work,"Guest room gallery entrance",new Vector2(-41.8f,5.55f),new Vector2(-41.8f,13.4f),10.65f,1.95f,ivory);
   Portal(work,"Library gallery entrance",new Vector2(-41.8f,13.4f),new Vector2(-41.8f,21.18f),17.8f,2.05f,sage);
   Portal(work,"Master dressing-room opening",new Vector2(-51.85f,13.4f),new Vector2(-44.7f,13.4f),-46.1f,1.9f,ivory);
   Wall(work,"Guest and library division",new Vector2(-41.8f,13.4f),new Vector2(-36.38f,13.4f),ivory);
   Portal(work,"Library to new gallery",new Vector2(-36.35f,13.4f),new Vector2(-36.35f,21.18f),17.8f,2.4f,sage);
   Portal(work,"Gallery to conservatory",new Vector2(-36.28f,13.4f),new Vector2(-28.38f,13.4f),-32.35f,2.6f,ivory);
   // Infill stops before the original staircase. Its flights, landings and rails are untouched.
   Box(work,"New gallery floor above the great hall",V(-32.32f,UpperFloor-.14f,17.29f),V(7.96f,.28f,7.72f),oak,true,2);
   Box(work,"New gallery ceiling",V(-32.32f,6.01f,17.29f),V(7.96f,.18f,7.72f),ceiling,true,2);
   Rail(-36.2f,-28.4f,21.05f);
   // The original 8 by 8 balcony becomes a covered, glazed reading room.
   Box(work,"Conservatory ceiling",V(-32.26f,6.01f,9.35f),V(8.1f,.18f,8.1f),ceiling,true,2);
   GlazedWall("East conservatory glazing",new Vector2(-28.23f,5.4f),new Vector2(-28.23f,13.35f));
   GlazedWall("South conservatory glazing",new Vector2(-36.25f,5.33f),new Vector2(-28.23f,5.33f));
   for(float z=6.3f;z<=20;z+=2.4f)Box(work,"Gallery ceiling joist",V(-32.3f,5.87f,z),V(8,.12f,.12f),walnut,false);
   // Quiet inset ceilings and matching coffers give each room a different scale from the gallery.
   foreach(var cell in new[]{(-48.25f,17.4f,7.1f,7.7f),(-39.1f,9.45f,5.2f,7.6f),(-39.1f,17.4f,5.2f,7.7f)})
   {Box(work,"Room plaster ceiling",V(cell.Item1,5.88f,cell.Item2),V(cell.Item3,.12f,cell.Item4),ceiling,false);for(float off=-1;off<=1;off+=1)Box(work,"Timber ceiling coffer",V(cell.Item1+off*cell.Item3/3,5.76f,cell.Item2),V(.1f,.15f,cell.Item4),walnut,false);}
   // Master suite: retained carved bed, new linen, fitted dressing room and reading nook.
   Rug("Master suite wool rug",-48.4f,17.2f,5.2f,4.4f,wool);
   Prop("Master bedside cabinet","DHI_Side_Table",V(-50.8f,UpperFloor,17.15f),0,.65f);
   Prop("Master bedside lamp","DHI_Table_Lamp",V(-50.8f,UpperFloor+.72f,17.15f),0,.4f);
   Prop("Dressing armchair","DHI_Armchair",V(-49.9f,UpperFloor,7.65f),20,1.15f);
   Prop("Dressing console","DHI_Side_Table",V(-48.2f,UpperFloor,7.8f),0,.65f);
   Prop("Dressing shelf","DMH_Bookshelf_V2",V(-50.6f,UpperFloor,11.9f),180,2.2f);
   Rug("Dressing room rug",-48.5f,9.8f,4.2f,3.1f,linen);
   // Guest room: compact bed and a second exit through the retained glass door.
   Prop("Guest room bed","DMH_Queen_Bed_V2",V(-39.05f,UpperFloor,7.5f),180,2.75f);
   Prop("Guest bedside cabinet","DHI_Side_Table",V(-37.2f,UpperFloor,7.55f),0,.65f);
   Prop("Guest bedside lamp","DHI_Table_Lamp",V(-37.2f,UpperFloor+.7f,7.55f),0,.4f);
   Rug("Guest room rug",-39.15f,10.3f,3.2f,2.3f,linen);
   // Library: deep olive walls, full-height bookshelves and a desk facing the new gallery.
   Prop("Library bookcase west","DMH_Bookshelf_V2",V(-40.6f,UpperFloor,20.3f),180,2.05f);
   Prop("Library bookcase east","DMH_Bookshelf_V2",V(-37.9f,UpperFloor,20.3f),180,2.05f);
   Prop("Library writing desk","DHI_Dining_Table",V(-39.0f,UpperFloor,15.05f),0,1.8f);
   Prop("Library desk chair","DHI_Dining_Chair",V(-39.0f,UpperFloor,16.3f),180,.68f);
   Prop("Library desk lamp","DHI_Table_Lamp",V(-39.6f,UpperFloor+.8f,15.05f),0,.38f);
   Rug("Library rug",-39.1f,17.9f,3.2f,3.6f,wool);
   // Landing study replaces the former wall of kitchen cabinets; the existing door stays operational.
   Prop("Landing study sofa","DHI_Three_Seat_Sofa",V(-40.2f,UpperFloor,27.7f),180,2.65f);
   Prop("Landing study coffee table","DHI_Coffee_Table",V(-40.3f,UpperFloor,26.0f),0,1.25f);
   Prop("Landing study bookcase","DMH_Bookshelf_V2",V(-37.2f,UpperFloor,23.1f),90,1.9f);
   Rug("Landing study rug",-40.3f,26.0f,4.7f,3.6f,linen);
   // Gallery lounge leaves the northern edge clear for the stair overlook.
   Prop("Gallery sofa","DHI_Three_Seat_Sofa",V(-29.25f,UpperFloor,17.1f),270,2.6f);
   Prop("Gallery lounge table","DHI_Coffee_Table",V(-31.0f,UpperFloor,17.1f),0,1.2f);
   Prop("Gallery reading chair","DHI_Armchair",V(-33.7f,UpperFloor,19.6f),155,1.1f);
   Rug("Gallery lounge rug",-31.5f,17.5f,4.2f,3.6f,wool);
   Prop("Conservatory chair A","DHI_Armchair",V(-30.1f,1.4876f,7.8f),225,1.15f);
   Prop("Conservatory chair B","DHI_Armchair",V(-33.2f,1.4876f,7.8f),135,1.15f);
   Prop("Conservatory round table","DHI_Side_Table",V(-31.7f,1.4876f,8.7f),0,.7f);
   Prop("Conservatory plant","DHI_Potted_Plant",V(-29.25f,1.4876f,10.5f),0,.9f);
   // Rug-free circulation protects the full 2.9 m gallery and the two cross connections.
   Pendant("Central gallery pendant A",-43.25f,9.0f);Pendant("Central gallery pendant B",-43.25f,18.2f);
   Pendant("Library pendant",-39.1f,17.6f);Pendant("Master pendant",-48.7f,18.0f);Pendant("Dressing pendant",-48.4f,9.5f);Pendant("Guest pendant",-39.2f,10.9f);
   Pendant("Landing study pendant",-40.3f,25.5f);Pendant("New gallery pendant",-32.2f,17.2f);Pendant("Conservatory pendant",-32.2f,9.8f);
   changes.Add("Upstairs: master suite + dressing nook, central gallery, guest bedroom, library, landing study, glazed conservatory and a new 61.45 m² gallery lounge. Closed loop: gallery → library → lounge → conservatory → guest room → gallery.");
  }
  static void MansionLighting()
  {
   // Each new light belongs to a visible fixture; global night settings stay authored by the map.
   foreach(var r in mansion.GetComponentsInChildren<MeshRenderer>().Where(r=>r.name.Contains("Chandelier")))
   {var p=mansion.InverseTransformPoint(r.bounds.center);LightAt("Recovered chandelier warm illumination",p-Vector3.up*.5f,7.0f,10.5f,true);}
   foreach(var plan in new[]{V(-26,0,18),V(-44,0,5),V(-54,0,20),V(-20,0,29),V(-56,0,38)})Pendant("Great hall opal pendant",plan.x,plan.z,-3.612f,.93f);
  }
  public static void ApplyReview()
  {
   Folders();var scene=EditorSceneManager.OpenScene(ReviewPath,OpenSceneMode.Single);mansion=GameObject.Find(ExpansionMansion.RootName).transform;
   if(mansion.Find(RenovationName))throw new InvalidOperationException("Renovation already applied. Restore the unmodified extracted review before rebuilding.");
   changes.Clear();Materials();FinishExisting();work=Group(mansion,RenovationName);Upstairs();MansionLighting();Physics.SyncTransforms();
   AssetDatabase.SaveAssets();EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
   File.WriteAllLines(Output+"/changes.txt",changes);Debug.Log("[MansionRenovation] Applied and saved mansion renovation.");
  }
 }
}
#endif
