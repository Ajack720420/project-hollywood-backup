#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Unity.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Detroit.ModularHomes;
using ProjectHollywood.Editor.Expansion;
using ProjectHollywood.Interaction;

namespace ProjectHollywood.Editor
{
 public static partial class MansionInteriorRenovation
 {
  const string CollectionRoot="Assets/_Project/MansionCollection20261019";
  const string CollectionOutput="../Porting/MansionCollectionDressing20261019";
  const string HouseholdRoot="Assets/DetroitModularHomes2026";
  const string DressingName="Mansion collected interiors — Detroit household collection";
  static CatalogFile collection;
  static Transform dressing;
  static readonly Dictionary<string,Material> collectionMaterials=new Dictionary<string,Material>();
  [Serializable] public class CollectedPlacement {public string name,id,room;public Vector3 min,max;public bool collision;public float supportGap;}
  [Serializable] public class CollectionReport {public string source="D:/DETROIT_INTERIORS_UNITY/01_Household_Items/Detroit_Household_Complete.unitypackage";public List<CollectedPlacement> placements=new List<CollectedPlacement>();public List<string> notes=new List<string>();public int missingMaterials;}
  static CollectionReport collectionReport;

  static void LoadCollection()
  {
   Directory.CreateDirectory(CollectionOutput);Directory.CreateDirectory(CollectionRoot+"/Prefabs");Directory.CreateDirectory(CollectionRoot+"/Materials");
   collection=JsonUtility.FromJson<CatalogFile>(File.ReadAllText(CollectionRoot+"/Data/CollectionCatalog.json"));
  }
  static Material CollectionMaterial(string name)
  {
   name=name.Replace(" (Instance)","");if(collectionMaterials.TryGetValue(name,out var cached))return cached;
   var existing=AssetDatabase.LoadAssetAtPath<Material>(HouseholdRoot+"/Generated/Materials/"+name+".mat");if(existing){collectionMaterials[name]=existing;return existing;}
   var spec=collection.materials.FirstOrDefault(s=>s.name==name);if(spec==null)throw new InvalidOperationException("Unmapped collection material "+name);
   string target=CollectionRoot+"/Materials/"+name+".mat";var mat=AssetDatabase.LoadAssetAtPath<Material>(target);
   if(!mat){mat=new Material(Shader.Find("Universal Render Pipeline/Lit")){name=name,enableInstancing=true};AssetDatabase.CreateAsset(mat,target);}
   Texture2D Tex(string file,bool normal=false,bool linear=false)
   {
    if(string.IsNullOrEmpty(file))return null;string p=HouseholdRoot+"/Textures/"+file;var importer=AssetImporter.GetAtPath(p) as TextureImporter;if(importer==null)throw new FileNotFoundException(p);
    var type=normal?TextureImporterType.NormalMap:TextureImporterType.Default;
    if(importer.textureType!=type||importer.sRGBTexture==linear||importer.maxTextureSize>1024){importer.textureType=type;importer.sRGBTexture=!linear&&!normal;importer.maxTextureSize=1024;importer.mipmapEnabled=true;importer.SaveAndReimport();}
    return AssetDatabase.LoadAssetAtPath<Texture2D>(p);
   }
   var color=spec.color!=null&&spec.color.Length>=3?new Color(spec.color[0],spec.color[1],spec.color[2],spec.color.Length>3?spec.color[3]:1):Color.white;
   mat.SetColor("_BaseColor",string.IsNullOrEmpty(spec.base_color)?color:Color.white);mat.SetTexture("_BaseMap",Tex(spec.base_color));mat.SetTexture("_BumpMap",Tex(spec.normal,true,true));mat.SetTexture("_MetallicGlossMap",Tex(spec.metallic_smoothness,false,true));mat.SetTexture("_OcclusionMap",Tex(spec.ao,false,true));
   mat.SetFloat("_BumpScale",spec.normal_strength>0?spec.normal_strength:.45f);mat.SetFloat("_Metallic",spec.metallic);mat.SetFloat("_Smoothness",string.IsNullOrEmpty(spec.metallic_smoothness)?1-spec.roughness:1);
   if(!string.IsNullOrEmpty(spec.normal))mat.EnableKeyword("_NORMALMAP");if(!string.IsNullOrEmpty(spec.metallic_smoothness))mat.EnableKeyword("_METALLICSPECGLOSSMAP");if(!string.IsNullOrEmpty(spec.ao))mat.EnableKeyword("_OCCLUSIONMAP");
   if(spec.emission_strength>0){mat.EnableKeyword("_EMISSION");mat.globalIlluminationFlags=MaterialGlobalIlluminationFlags.BakedEmissive;mat.SetColor("_EmissionColor",new Color(1,.88f,.72f)*spec.emission_strength);}
   EditorUtility.SetDirty(mat);collectionMaterials[name]=mat;return mat;
  }
  static string CollectionPrefabPath(string id)
  {
   string p=CollectionRoot+"/Prefabs/"+id+".prefab";return File.Exists(p)?p:HouseholdRoot+"/Generated/Prefabs/"+id+".prefab";
  }
  public static void BuildCollectedAssetsAndSurvey()
  {
   LoadCollection();AssetDatabase.Refresh();int built=0;
   foreach(var item in collection.items)
   {
    if(File.Exists(CollectionPrefabPath(item.id)))continue;
    var root=new GameObject(item.id);
    try
    {
     var lods=new List<LOD>();Vector3 pivot=default;
     for(int level=0;level<item.lods.Length;level++)
     {
      var model=AssetDatabase.LoadAssetAtPath<GameObject>(HouseholdRoot+"/"+item.lods[level].file);if(!model)throw new FileNotFoundException(item.lods[level].file);
      var instance=(GameObject)PrefabUtility.InstantiatePrefab(model);instance.transform.SetParent(root.transform,false);PrefabUtility.UnpackPrefabInstance(instance,PrefabUnpackMode.Completely,InteractionMode.AutomatedAction);
      // The importer's own group would switch the same renderers as the root group below (SharedLodGroupFix).
      foreach(var imported in instance.GetComponentsInChildren<LODGroup>(true))UnityEngine.Object.DestroyImmediate(imported);
      var wanted=instance.GetComponentsInChildren<Transform>(true).FirstOrDefault(t=>t.name==item.lods[level].node);if(!wanted)throw new InvalidOperationException("Missing mesh "+item.lods[level].node);
      foreach(var f in instance.GetComponentsInChildren<MeshFilter>(true))if(f&&f.transform!=wanted&&!f.transform.IsChildOf(wanted))UnityEngine.Object.DestroyImmediate(f.gameObject);
      instance.name="Visual_LOD"+level;var bounds=ExpansionKit.RenderBounds(instance);
      if(level==0){pivot=V(bounds.center.x,item.mount=="wall"?bounds.center.y:bounds.min.y,bounds.center.z);if(bounds.size.magnitude>8||bounds.size.magnitude<.02f)throw new InvalidOperationException("Unexpected model scale: "+item.id+" "+bounds.size);}
      instance.transform.localPosition-=pivot;
      foreach(var r in instance.GetComponentsInChildren<MeshRenderer>())r.sharedMaterials=r.sharedMaterials.Select(m=>CollectionMaterial(m.name)).ToArray();
      lods.Add(new LOD(level==0?.30f:level==1?.12f:.015f,instance.GetComponentsInChildren<Renderer>()));
     }
     var group=root.AddComponent<LODGroup>();group.SetLODs(lods.ToArray());group.RecalculateBounds();PrefabUtility.SaveAsPrefabAsset(root,CollectionRoot+"/Prefabs/"+item.id+".prefab");built++;
    }
    finally{UnityEngine.Object.DestroyImmediate(root);}
   }
   AssetDatabase.SaveAssets();OpenPolish();
   File.WriteAllLines(CollectionOutput+"/door_positions.txt",mansion.GetComponentsInChildren<DoorInteractable>().Select(d=>$"{d.name}|{mansion.InverseTransformPoint(d.transform.position)}"));
   var survey=InspectPolish();File.WriteAllText(CollectionOutput+"/before_inspection.json",JsonUtility.ToJson(survey,true));
   File.WriteAllLines(CollectionOutput+"/ground_furnishings.txt",survey.pieces.Where(p=>p.active&&p.min.y<0&&!p.name.Contains("Mansion_02_")&&p.max.y> -3.5f&&p.max.y<.8f).Select(p=>$"{p.name}|{p.min}|{p.max}"));
   Debug.Log($"[MansionCollection] Selected {collection.items.Length} collection options; created {built} additional reusable prefabs. No source library prefabs overwritten.");
  }

  static GameObject Collected(string room,string label,string id,Vector3 position,float yaw=0,float width=0,bool collision=false)
  {
   var asset=AssetDatabase.LoadAssetAtPath<GameObject>(CollectionPrefabPath(id));if(!asset)throw new InvalidOperationException("Missing selected collection option "+id);
   var go=(GameObject)PrefabUtility.InstantiatePrefab(asset,dressing);PrefabUtility.UnpackPrefabInstance(go,PrefabUnpackMode.Completely,InteractionMode.AutomatedAction);go.name=label;go.transform.localPosition=position;go.transform.localRotation=Quaternion.Euler(0,yaw,0);
   var b=FurnitureBounds(go.transform);if(width>0){go.transform.localScale*=width/Mathf.Max(b.size.x,b.size.z);b=FurnitureBounds(go.transform);}
   go.transform.position+=Vector3.up*(position.y-b.min.y);foreach(var c in go.GetComponentsInChildren<Collider>(true))UnityEngine.Object.DestroyImmediate(c);
   foreach(var t in go.GetComponentsInChildren<Transform>(true))t.gameObject.isStatic=true;
   if(collision)AddCollectedHull(go);
   collectionReport.placements.Add(new CollectedPlacement{name=label,id=id,room=room,collision=collision});return go;
  }
  static void AddCollectedHull(GameObject go)
  {
   var bounds=ExpansionKit.RenderBounds(go);var hull=Group(go.transform,"Furniture collision");hull.rotation=Quaternion.identity;hull.position=bounds.center;var scale=go.transform.lossyScale;hull.localScale=V(1/scale.x,1/scale.y,1/scale.z);hull.gameObject.AddComponent<BoxCollider>().size=V(Mathf.Max(.10f,bounds.size.x-.08f),Mathf.Max(.10f,bounds.size.y-.05f),Mathf.Max(.10f,bounds.size.z-.08f));
  }
  static GameObject OnCollectedSurface(string room,string label,string id,Transform support,float x,float z,float width=0,float yaw=0)
  {
   var b=FurnitureBounds(support);var item=Collected(room,label,id,V(x,b.max.y+.003f,z),yaw,width);var placed=FurnitureBounds(item.transform);
   if(placed.size.x>b.size.x-.02f||placed.size.z>b.size.z-.02f)throw new InvalidOperationException(label+" is larger than support "+support.name);
   var delta=V(Mathf.Clamp(placed.center.x,b.min.x+.01f+placed.extents.x,b.max.x-.01f-placed.extents.x)-placed.center.x,0,Mathf.Clamp(placed.center.z,b.min.z+.01f+placed.extents.z,b.max.z-.01f-placed.extents.z)-placed.center.z);item.transform.position+=mansion.TransformVector(delta);placed=FurnitureBounds(item.transform);
   if(placed.min.x<b.min.x-.025f||placed.max.x>b.max.x+.025f||placed.min.z<b.min.z-.025f||placed.max.z>b.max.z+.025f)throw new InvalidOperationException(label+" overhangs support "+support.name);
   collectionReport.placements.Last().supportGap=placed.min.y-b.max.y;return item;
  }
  static GameObject CollectedArt(string room,string label,string id,Vector3 center,float yaw,float width)
  {
   var item=Collected(room,label,id,center,yaw,width);var b=FurnitureBounds(item.transform);item.transform.position+=mansion.TransformVector(center-b.center);return item;
  }
  static void Cushion(string label,Transform seat,float x,float z,float yaw)
  {
   var item=Collected("Upstairs seating",label,"DMH11_Pillow_V1",V(x,UpperFloor+.51f,z),yaw,.43f);item.transform.localRotation*=Quaternion.Euler(55,0,0);
   var from=mansion.TransformPoint(V(x,UpperFloor+.86f,z));float best=float.MinValue;
   var lod=seat.GetComponent<LODGroup>();var renderers=lod?lod.GetLODs()[0].renderers:seat.GetComponentsInChildren<Renderer>();
   foreach(var r in renderers)
   {
    var filter=r.GetComponent<MeshFilter>();if(!filter||!filter.sharedMesh)continue;var col=r.gameObject.AddComponent<MeshCollider>();col.sharedMesh=filter.sharedMesh;
    if(col.Raycast(new Ray(from,Vector3.down),out var hit,1.0f))best=Mathf.Max(best,mansion.InverseTransformPoint(hit.point).y);UnityEngine.Object.DestroyImmediate(col);
   }
   if(best==float.MinValue)throw new InvalidOperationException("No seat under "+label);
   item.transform.position+=Vector3.up*(best+.002f-FurnitureBounds(item.transform).min.y);
   foreach(var r in item.GetComponentsInChildren<MeshRenderer>())r.sharedMaterial=ExistingMaterial("Linen upholstery");
  }
  static Material AcousticFabric()
  {
   string p=CollectionRoot+"/Materials/Studio acoustic wool.mat";var material=AssetDatabase.LoadAssetAtPath<Material>(p);
   if(!material){material=new Material(ExistingMaterial("Muted moss wool")){name="Studio acoustic wool"};material.SetColor("_BaseColor",new Color(.095f,.13f,.14f));AssetDatabase.CreateAsset(material,p);}return material;
  }
  static void StudioDisplay(GameObject monitor)
  {
   // A static, authored multitrack display makes the supplied computer read as a production workstation.
   Directory.CreateDirectory(CollectionRoot+"/Textures");string texPath=CollectionRoot+"/Textures/StudioMultitrack.png";
   if(!File.Exists(texPath))
   {
    var tex=new Texture2D(1024,512,TextureFormat.RGB24,false);var pixels=Enumerable.Repeat(new Color32(16,22,28,255),1024*512).ToArray();
    void Rect(int x,int y,int w,int h,Color32 color){for(int row=Mathf.Max(0,y);row<Mathf.Min(512,y+h);row++)for(int col=Mathf.Max(0,x);col<Mathf.Min(1024,x+w);col++)pixels[row*1024+col]=color;}
    Rect(0,470,1024,42,new Color32(31,42,49,255));Rect(16,482,24,18,new Color32(105,190,166,255));Rect(50,482,24,18,new Color32(213,101,83,255));Rect(92,482,200,18,new Color32(47,63,72,255));
    var colors=new[]{new Color32(63,137,164,255),new Color32(70,159,133,255),new Color32(169,117,74,255),new Color32(119,102,167,255),new Color32(174,91,110,255),new Color32(70,141,139,255)};
    for(int i=0;i<6;i++)
    {
     int y=168+i*47;Rect(12,y,132,39,new Color32(37,48,56,255));Rect(18,y+8,7,24,colors[i]);Rect(34,y+23,92,5,new Color32(115,133,144,255));Rect(34,y+11,60,4,new Color32(66,86,97,255));
     Rect(155,y,752,39,new Color32(24,32,40,255));for(int beat=0;beat<16;beat++)Rect(156+beat*47,y,1,39,new Color32(47,61,69,255));
     for(int clip=0;clip<3;clip++){int start=170+clip*239;Rect(start,y+5,210,29,new Color32((byte)(colors[i].r/3),(byte)(colors[i].g/3),(byte)(colors[i].b/3),255));for(int k=0;k<202;k++){float v=Mathf.Abs(Mathf.Sin((k+i*9)*.39f)*Mathf.Cos(k*.071f+i));int h=2+(int)(v*22);Rect(start+4+k,y+19-h/2,1,h,colors[i]);}}
    }
    Rect(0,0,1024,146,new Color32(22,30,36,255));for(int channel=0;channel<12;channel++){int x=28+channel*70;Rect(x,18,42,107,new Color32(34,44,52,255));Rect(x+8,32,8,55+channel%4*8,new Color32(71,174,132,255));Rect(x+23,32,8,45+channel%3*9,new Color32(84,187,142,255));Rect(x-2,26+channel%4*12,46,7,new Color32(153,167,172,255));}Rect(614,157,2,304,new Color32(231,188,104,255));
    tex.SetPixels32(pixels);tex.Apply();File.WriteAllBytes(texPath,tex.EncodeToPNG());UnityEngine.Object.DestroyImmediate(tex);AssetDatabase.ImportAsset(texPath,ImportAssetOptions.ForceSynchronousImport);
    var importer=(TextureImporter)AssetImporter.GetAtPath(texPath);importer.sRGBTexture=true;importer.wrapMode=TextureWrapMode.Clamp;importer.maxTextureSize=1024;importer.mipmapEnabled=true;importer.SaveAndReimport();
   }
   string matPath=CollectionRoot+"/Materials/Studio production display.mat";var material=AssetDatabase.LoadAssetAtPath<Material>(matPath);if(!material){material=new Material(Shader.Find("Universal Render Pipeline/Lit")){name="Studio production display"};AssetDatabase.CreateAsset(material,matPath);}
   var image=AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);material.SetTexture("_BaseMap",image);material.SetColor("_BaseColor",Color.white);material.SetTexture("_EmissionMap",image);material.SetColor("_EmissionColor",Color.white*.85f);material.globalIlluminationFlags=MaterialGlobalIlluminationFlags.BakedEmissive;material.EnableKeyword("_EMISSION");material.SetFloat("_Smoothness",.25f);EditorUtility.SetDirty(material);
   int count=0;foreach(var r in monitor.GetComponentsInChildren<MeshRenderer>()){var mats=r.sharedMaterials;for(int i=0;i<mats.Length;i++)if(mats[i]&&(mats[i].name=="DHI_screen"||mats[i].name=="DHI3_CRT_Glass")){mats[i]=material;count++;}r.sharedMaterials=mats;}if(count==0)throw new InvalidOperationException("No studio monitor screen material");
  }
  static void CollectionLight(string label,GameObject lamp,float intensity=1.1f,float range=3.6f)
  {
   foreach(var r in lamp.GetComponentsInChildren<MeshRenderer>())
   {var mats=r.sharedMaterials;for(int i=0;i<mats.Length;i++)if(mats[i]&&mats[i].name=="DHI_lamp")mats[i]=ExistingMaterial("Warm opal diffuser");r.sharedMaterials=mats;}
   var b=FurnitureBounds(lamp.transform);var t=Group(lamp.transform,label);t.position=mansion.TransformPoint(V(b.center.x,b.max.y-.27f,b.center.z));var light=t.gameObject.AddComponent<Light>();light.type=LightType.Point;light.color=new Color(1,.84f,.68f);light.intensity=intensity;light.range=range;light.shadows=LightShadows.None;
  }
  static void MusicStudio()
  {
   const string room="Upstairs music studio";
   var desk=Collected(room,"Studio production workstation","DMH124_Home_Desk_V1",V(-43.65f,UpperFloor,23.15f),90,1.85f,true).transform;
   var top=FurnitureBounds(desk);float mid=top.center.z;
   var monitor=OnCollectedSurface(room,"Studio computer display","DMH128_Desktop_Monitor",desk,-43.78f,mid,.65f,90);StudioDisplay(monitor);
   OnCollectedSurface(room,"Studio keyboard","DMH128_Keyboard",desk,-43.34f,mid,.48f,90);
   OnCollectedSurface(room,"Studio mouse","DMH128_Mouse",desk,-43.34f,mid-.43f,.11f,90);
   OnCollectedSurface(room,"Studio left monitor speaker","DMH131_Timber_Bookshelf_Speaker",desk,-43.78f,mid-.70f,.28f,100);
   OnCollectedSurface(room,"Studio right monitor speaker","DMH131_Timber_Bookshelf_Speaker",desk,-43.78f,mid+.70f,.28f,80);
   Collected(room,"Studio computer tower","DMH128_Computer_Tower_V1",V(-43.65f,UpperFloor,24.51f),90,.38f,true);
   Collected(room,"Studio task chair","DMH125_Home_Chair_V1",V(-42.22f,UpperFloor,23.15f),270,.76f,true);
   var cabinet=Collected(room,"Studio record console","DMH_Dresser_V1",V(-43.65f,UpperFloor,27.5f),90,1.65f,true).transform;
   OnCollectedSurface(room,"Studio vinyl record player","DMH4_Turntable_V1",cabinet,-43.65f,27.64f,.54f,90);
   OnCollectedSurface(room,"Studio liner-note books","DHI_Books_Set",cabinet,-43.65f,26.93f,.28f,90);
   var panelMat=AcousticFabric();var frame=ExistingMaterial("Walnut joinery");
   foreach(float z in new[]{22.25f,23.15f,24.05f,26.85f,27.65f})
   {
    Box(dressing,"Studio walnut acoustic frame",V(-44.51f,3.53f,z),V(.13f,1.72f,.66f),frame,false);
    Box(dressing,"Studio fabric acoustic absorber",V(-44.425f,3.53f,z),V(.075f,1.59f,.53f),panelMat,false,.4f);
   }
   CollectedArt(room,"Studio Detroit workshop print","DMH6_Wall_Art_Workshop_Ink_V1",V(-39.6f,3.5f,29.12f),180,1.25f);
   var lamp=Collected(room,"Studio sofa reading lamp","DMH_Floor_Lamp_V2",V(-38.28f,UpperFloor,27.9f),180,.65f,true);CollectionLight("Studio listening lamp warm pool",lamp,1.25f,4.2f);
   Cushion("Studio sofa linen cushion A",work.Find("Landing study sofa"),-40.95f,27.67f,180);
   Cushion("Studio sofa linen cushion B",work.Find("Landing study sofa"),-39.48f,27.67f,180);
   OnCollectedSurface(room,"Studio coffee table books","DHI_Books_Set",work.Find("Landing study coffee table"),-40.57f,26.0f,.38f,12);
   OnCollectedSurface(room,"Studio coffee cup and saucer","DHI_Dishes_And_Mug",work.Find("Landing study coffee table"),-40.03f,26.02f,.30f,-8);
   collectionReport.notes.Add("Existing upstairs landing study furnished as a home music-production studio: computer, paired nearfield speakers, task chair, record console, acoustic panels and sofa listening area. No microphone or musical-instrument assets were found in the collection; no audio-production gameplay is implied.");
  }
  public static void DressMansionFromCollection()
  {
   LoadCollection();OpenPolish();if(mansion.Find(DressingName))throw new InvalidOperationException("Collection dressing is already applied; refine it in place.");
   collectionReport=new CollectionReport();dressing=Group(mansion,DressingName);walnut=ExistingMaterial("Walnut joinery");linen=ExistingMaterial("Linen upholstery");
   MusicStudio();
   // Keep the existing room layouts; use their bare surfaces for small lived-in arrangements.
   var galleryTable=work.Find("Gallery lounge table");OnCollectedSurface("Gallery lounge","Gallery coffee table book collection","DHI_Books_Set",galleryTable,-31.25f,17.1f,.38f,8);OnCollectedSurface("Gallery lounge","Gallery cup and saucer","DHI_Dishes_And_Mug",galleryTable,-30.7f,17.1f,.28f,-12);
   Cushion("Gallery sofa linen cushion A",work.Find("Gallery sofa"),-29.26f,16.35f,270);Cushion("Gallery sofa linen cushion B",work.Find("Gallery sofa"),-29.26f,17.85f,270);
   var galleryLamp=Collected("Gallery lounge","Gallery reading floor lamp","DHI_Floor_Lamp",V(-34.75f,UpperFloor,19.8f),10,.52f,true);CollectionLight("Gallery reading lamp warm pool",galleryLamp);
   CollectedArt("Gallery lounge","Gallery river industry artwork","DMH6_Wall_Art_River_Industry_V1",V(-36.16f,3.6f,20.0f),90,1.15f);
   var dresser=Collected("Guest room","Guest room dresser","DMH_Dresser_V1",V(-41.25f,UpperFloor,7.65f),90,1.35f,true).transform;
   OnCollectedSurface("Guest room","Guest room reading books","DHI_Books_Set",dresser,-41.25f,7.4f,.32f,90);
   CollectedArt("Guest room","Guest room dahlia still life","DMH6_Wall_Art_Dahlia_Still_Life_V1",V(-41.63f,3.4f,7.65f),90,1.05f);
   Collected("Guest room","Guest woven laundry basket","DMH3_Laundry_Basket_V2",V(-40.8f,UpperFloor,6.0f),-15,.53f);
   OnCollectedSurface("Conservatory","Conservatory tea setting","DHI_Dishes_And_Mug",work.Find("Conservatory round table"),-31.7f,8.7f,.36f,15);
   OnCollectedSurface("Dressing nook","Dressing table home telephone","DMH129_Cordless_Dock_Phone",work.Find("Dressing console"),-48.2f,7.8f,.19f,20);
   Collected("Dressing nook","Dressing room linen basket","DMH3_Laundry_Basket_V2",V(-50.7f,UpperFloor,8.1f),10,.52f);
   CollectedArt("Dressing nook","Dressing nook winter porches artwork","DMH6_Wall_Art_Winter_Porches_V1",V(-49.7f,3.45f,5.62f),0,1.2f);
   Collected("Master suite","Master suite dresser","DMH_Dresser_V1",V(-49.6f,UpperFloor,20.75f),180,1.6f,true);
   var masterDresser=dressing.Find("Master suite dresser");OnCollectedSurface("Master suite","Master dresser books","DHI_Books_Set",masterDresser,-49.95f,20.75f,.42f,15);OnCollectedSurface("Master suite","Master dresser telephone","DMH129_Cordless_Dock_Phone",masterDresser,-49.13f,20.75f,.19f,180);
   CollectedArt("Master suite","Master suite river artwork","DMH6_Wall_Art_River_Industry_V1",V(-49.6f,3.75f,21.05f),180,1.25f);
   CollectedArt("Central gallery","Central gallery dahlia painting","DMH6_Wall_Art_Dahlia_Still_Life_V1",V(-44.52f,3.45f,8.8f),90,1.1f);
   CollectedArt("Central gallery","Central gallery winter porches painting","DMH6_Wall_Art_Winter_Porches_V1",V(-44.52f,3.45f,11.3f),90,1.1f);
   CollectedArt("Library","Library workshop framed print","DMH6_Wall_Art_Workshop_Ink_V1",V(-39.6f,3.75f,13.57f),0,1.2f);
   OnCollectedSurface("Ground floor foyer","Foyer table books","DHI_Books_Set",Original("StaticMeshComponent0_5326").transform,-16.8f,23.2f,.58f,12);
   OnCollectedSurface("Ground floor foyer","Foyer ceramic tea setting","DHI_Dishes_And_Mug",Original("StaticMeshComponent0_5326").transform,-16.0f,23.7f,.45f,-15);
   OnCollectedSurface("Ground floor sitting room","Sitting room coffee table books","DHI_Books_Set",Original("StaticMeshComponent0_5810").transform,-31.85f,40.0f,.38f,-10);
   OnCollectedSurface("Ground floor sitting room","Sitting room cup and saucer","DHI_Dishes_And_Mug",Original("StaticMeshComponent0_5810").transform,-31.32f,40.24f,.30f,12);
   Collected("Ground floor foyer","Foyer bentwood coat stand","DMH7_Coat_Stand_V1",V(-13.3f,-3.612f,35.4f),270,.62f,true);
   Collected("Ground floor foyer","Foyer oak shoe bench","DMH7_Shoe_Rack_V1",V(-13.3f,-3.612f,37.1f),270,1.1f,true);
   Physics.SyncTransforms();
   foreach(var placed in collectionReport.placements){var item=dressing.Find(placed.name);var b=FurnitureBounds(item);placed.min=b.min;placed.max=b.max;collectionReport.missingMaterials+=item.GetComponentsInChildren<MeshRenderer>(true).Count(r=>r.sharedMaterials.Any(m=>!m||!m.shader));}
   if(collectionReport.missingMaterials>0)throw new InvalidOperationException("Missing collection materials");
   EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());EditorSceneManager.SaveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene());AssetDatabase.SaveAssets();
   File.WriteAllText(CollectionOutput+"/placement_report.json",JsonUtility.ToJson(collectionReport,true));File.WriteAllText(CollectionOutput+"/after_inspection.json",JsonUtility.ToJson(InspectPolish(),true));
   ValidateCurrent("collection_review_validation.json",false);File.Copy(Output+"/collection_review_validation.json",CollectionOutput+"/review_validation.json",true);File.Delete(Output+"/collection_review_validation.json");CaptureCollectedInterior();
   Debug.Log($"[MansionCollection] Furnished mansion with {collectionReport.placements.Count} collection instances, plus ten acoustic frame/absorber pieces. All mansion routes passed.");
  }
  static void CollectionShot(string name,Vector3 from,Vector3 to,bool inspection=false)
  {Shot("collection_"+name,mansion.TransformPoint(from),mansion.TransformPoint(to),inspection);File.Copy(Output+"/collection_"+name+".png",CollectionOutput+"/"+name+".png",true);File.Delete(Output+"/collection_"+name+".png");}
  static void CaptureCollectedInterior()
  {
   CollectionShot("music_studio",V(-37.55f,3.05f,24.2f),V(-43.4f,2.8f,24.2f));
   CollectionShot("music_studio_desk",V(-41.3f,3.0f,21.9f),V(-43.55f,2.7f,23.35f));
   CollectionShot("music_studio_sofa",V(-42.7f,3.05f,24.9f),V(-40.4f,2.9f,28.1f));
   CollectionShot("gallery_lounge",V(-35.1f,3.05f,20),V(-29.4f,2.8f,15.8f));
   CollectionShot("guest_room",V(-40.8f,3.05f,12.2f),V(-39,2.8f,7.0f));
   CollectionShot("master_suite",V(-45.9f,3.05f,20),V(-49.3f,2.8f,16.1f));
   CollectionShot("central_gallery",V(-43.25f,3.05f,6.7f),V(-43.25f,3.05f,20.4f));
   CollectionShot("conservatory",V(-35,3.05f,12.2f),V(-30.6f,2.8f,7.3f));
   CollectionShot("library",V(-37.05f,3.05f,16.8f),V(-40.3f,2.8f,20));
   CollectionShot("music_studio_inspection",V(-37.55f,3.05f,24.2f),V(-43.4f,2.8f,24.2f),true);
   CollectionShot("foyer_entry",V(-18.8f,-1.95f,33.8f),V(-13.2f,-2.3f,36.1f));
   CollectionShot("foyer_table",V(-20.2f,-1.9f,26.8f),V(-16.5f,-2.5f,23.5f));
  }
  public static void BakeCollectedMasterNavigation()
  {Directory.CreateDirectory(CollectionOutput);BakeMasterCollisionNavigation();File.Copy(Output+"/master_collision_validation.json",CollectionOutput+"/master_collision_validation.json",true);}

  static void FitStudioScreenUV(GameObject monitor,Material screen)
  {
   Directory.CreateDirectory(CollectionRoot+"/Meshes");int level=0;
   foreach(var filter in monitor.GetComponentsInChildren<MeshFilter>(true))
   {
    var renderer=filter.GetComponent<MeshRenderer>();if(!renderer||!renderer.sharedMaterials.Contains(screen))continue;
    string p=CollectionRoot+"/Meshes/StudioMonitor_LOD"+(level++)+".asset";var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(p);
    if(!mesh)
    {
     using var data=MeshUtility.AcquireReadOnlyMeshData(filter.sharedMesh);var d=data[0];using var vs=new NativeArray<Vector3>(d.vertexCount,Allocator.Temp);using var ns=new NativeArray<Vector3>(d.vertexCount,Allocator.Temp);using var originalUV=new NativeArray<Vector2>(d.vertexCount,Allocator.Temp);d.GetVertices(vs);d.GetNormals(ns);d.GetUVs(0,originalUV);var uv=originalUV.ToArray();
     var indices=new List<int>();for(int sub=0;sub<d.subMeshCount;sub++)if(renderer.sharedMaterials[sub]==screen){using var ix=new NativeArray<int>(d.GetSubMesh(sub).indexCount,Allocator.Temp);d.GetIndices(ix,sub);indices.AddRange(ix.ToArray());}
     var distinct=indices.Distinct().ToArray();var points=distinct.Select(i=>monitor.transform.InverseTransformPoint(filter.transform.TransformPoint(vs[i]))).ToArray();float x0=points.Min(v=>v.x),x1=points.Max(v=>v.x),y0=points.Min(v=>v.y),y1=points.Max(v=>v.y);
     for(int i=0;i<distinct.Length;i++)uv[distinct[i]]=new Vector2((x1-points[i].x)/Mathf.Max(.001f,x1-x0),(points[i].y-y0)/Mathf.Max(.001f,y1-y0));
     mesh=new Mesh{name="Studio monitor screen metric UV LOD"+(level-1),indexFormat=IndexFormat.UInt32};mesh.SetVertices(vs);mesh.SetNormals(ns);mesh.uv=uv;mesh.subMeshCount=d.subMeshCount;
     for(int sub=0;sub<d.subMeshCount;sub++){using var ix=new NativeArray<int>(d.GetSubMesh(sub).indexCount,Allocator.Temp);d.GetIndices(ix,sub);mesh.SetIndices(ix,d.GetSubMesh(sub).topology,sub,false);}mesh.RecalculateBounds();mesh.RecalculateTangents();AssetDatabase.CreateAsset(mesh,p);
    }
    filter.sharedMesh=mesh;
   }
  }
  public static void RefineCollectedInteriorAndCapture()
  {
   LoadCollection();OpenPolish();dressing=mansion.Find(DressingName);if(!dressing)throw new InvalidOperationException("Dress mansion first.");collectionReport=JsonUtility.FromJson<CollectionReport>(File.ReadAllText(CollectionOutput+"/placement_report.json"));
   var floorLamp=dressing.Find("Gallery reading floor lamp");floorLamp.localPosition=V(-34.8f,floorLamp.localPosition.y,18.85f);
   var coat=dressing.Find("Foyer bentwood coat stand");coat.localPosition=V(-13.3f,coat.localPosition.y,36.0f);
   var wood=ExistingMaterial("Walnut joinery");var metal=ExistingMaterial("Aged brass");
   foreach(var name in new[]{"Studio record console","Guest room dresser","Master suite dresser"})foreach(var r in dressing.Find(name).GetComponentsInChildren<MeshRenderer>(true))
   {var mats=r.sharedMaterials;for(int i=0;i<mats.Length;i++){if(mats[i]&&mats[i].name=="DHI_paint_white")mats[i]=wood;else if(mats[i]&&mats[i].name=="DHI_chrome")mats[i]=metal;}r.sharedMaterials=mats;}
   var fabric=AcousticFabric();fabric.SetColor("_BaseColor",new Color(.22f,.28f,.285f));fabric.SetFloat("_BumpScale",.25f);EditorUtility.SetDirty(fabric);
   var monitor=dressing.Find("Studio computer display");var screen=AssetDatabase.LoadAssetAtPath<Material>(CollectionRoot+"/Materials/Studio production display.mat");FitStudioScreenUV(monitor.gameObject,screen);
   if(!monitor.Find("Studio display spill")){var spill=Group(monitor,"Studio display spill");var bounds=FurnitureBounds(monitor);spill.position=mansion.TransformPoint(V(bounds.center.x+.22f,bounds.center.y,bounds.center.z));var light=spill.gameObject.AddComponent<Light>();light.type=LightType.Point;light.color=new Color(.65f,.82f,1);light.intensity=.45f;light.range=2.8f;light.shadows=LightShadows.None;}
   Physics.SyncTransforms();foreach(var placed in collectionReport.placements){var b=FurnitureBounds(dressing.Find(placed.name));placed.min=b.min;placed.max=b.max;}
   var scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene();EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);AssetDatabase.SaveAssets();
   File.WriteAllText(CollectionOutput+"/placement_report.json",JsonUtility.ToJson(collectionReport,true));File.WriteAllText(CollectionOutput+"/after_inspection.json",JsonUtility.ToJson(InspectPolish(),true));ValidateCurrent("collection_review_validation.json",false);File.Copy(Output+"/collection_review_validation.json",CollectionOutput+"/review_validation.json",true);File.Delete(Output+"/collection_review_validation.json");CaptureCollectedInterior();
   CollectionShot("master_dresser",V(-46.1f,3.05f,18.9f),V(-49.8f,2.8f,20.65f));
   CollectionShot("dressing_nook",V(-45.8f,3.05f,11.8f),V(-49.5f,2.8f,7.1f));
   Debug.Log("[MansionCollection] Screen UVs, furniture finish, lamp placement and acoustic fabric refined; traversal checks passed.");
  }
  public static void FinishCollectionArtwork()
  {
   LoadCollection();OpenPolish();dressing=mansion.Find(DressingName);collectionReport=JsonUtility.FromJson<CollectionReport>(File.ReadAllText(CollectionOutput+"/placement_report.json"));
   void Relocate(string label,Vector3 center,float yaw)
   {var item=dressing.Find(label);item.localRotation=Quaternion.Euler(0,yaw,0);var b=FurnitureBounds(item);item.position+=mansion.TransformVector(center-b.center);}
   Relocate("Studio Detroit workshop print",V(-42.4f,3.5f,21.55f),0);
   Relocate("Dressing nook winter porches artwork",V(-44.9f,3.45f,8.5f),270);
   Physics.SyncTransforms();var mounted=new List<string>();
   foreach(var item in collectionReport.placements.Where(p=>p.id.Contains("Wall_Art")))
   {
    var t=dressing.Find(item.name);var b=FurnitureBounds(t);var front=t.forward;var localFront=mansion.InverseTransformDirection(front);var origin=mansion.TransformPoint(b.center)+front*.15f;
    var hits=Physics.RaycastAll(origin,-front,1.1f,~0,QueryTriggerInteraction.Ignore).Where(h=>h.collider.transform.IsChildOf(mansion)&&!h.collider.transform.IsChildOf(dressing)&&h.collider.bounds.size.y>2.7f&&Vector3.Dot(h.normal,front)>.65f).OrderBy(h=>h.distance).ToArray();
    if(hits.Length==0)throw new InvalidOperationException("Artwork has no solid backing: "+item.name);
    float half=Vector3.Dot(b.extents,V(Mathf.Abs(localFront.x),Mathf.Abs(localFront.y),Mathf.Abs(localFront.z)));var target=hits[0].point+front*(half+.012f);t.position+=target-mansion.TransformPoint(b.center);mounted.Add(item.name+" | "+hits[0].collider.name+" | 12 mm backing clearance");
   }
   var material=AssetDatabase.LoadAssetAtPath<Material>(CollectionRoot+"/Materials/Studio production display.mat");material.SetColor("_EmissionColor",Color.white*.55f);EditorUtility.SetDirty(material);
   var monitor=dressing.Find("Studio computer display");var light=monitor.Find("Studio display spill").GetComponent<Light>();light.intensity=.05f;light.range=2;var mb=FurnitureBounds(monitor);light.transform.position=mansion.TransformPoint(V(mb.center.x+.35f,mb.center.y,mb.center.z));
   foreach(var placed in collectionReport.placements){var b=FurnitureBounds(dressing.Find(placed.name));placed.min=b.min;placed.max=b.max;}
   File.WriteAllLines(CollectionOutput+"/artwork_mounts.txt",mounted);File.WriteAllText(CollectionOutput+"/placement_report.json",JsonUtility.ToJson(collectionReport,true));File.WriteAllText(CollectionOutput+"/after_inspection.json",JsonUtility.ToJson(InspectPolish(),true));
   var scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene();EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);AssetDatabase.SaveAssets();CaptureCollectedInterior();CollectionShot("dressing_nook",V(-50.4f,3.05f,12.7f),V(-45.2f,3.0f,8.4f));
   Debug.Log("[MansionCollection] All eight collected pictures mounted against solid walls; studio display brightness balanced. Visual-only finishing pass.");
  }
 }
}
#endif
