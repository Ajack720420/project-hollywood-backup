#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Unity.Netcode;
using ProjectHollywood.Interaction;

namespace ProjectHollywood.Editor
{
 // Close-range model pass: replaces the render meshes of existing generated joinery, soft goods,
 // tables and drapery with bevelled, fitted versions. Colliders, doors, closets and network
 // identities are untouched; the pass verifies that before saving the master scene.
 public static partial class MansionInteriorRenovation
 {
  const string ModelBackup="Recordings/ModelPolishBackup_2026-10-19";
  static readonly string[] ModelMaterialRoots={"MansionRenovation20261019","MansionLuxury20261019","MansionLuxuryDetail20261019","MansionSignaturePolish20261019","MansionRoomPolish20261019"};
  [Serializable]class ModelPolishReport
  {
   public bool passed;public int smoothed,chairs,books,bevelled,soft,folded,garments,hangers,hiddenSleeves,slabs,pedestals,drapery,skipped,verticesBefore,verticesAfter,meshAssets;
   public List<string> materials=new List<string>(),contacts=new List<string>(),failures=new List<string>(),classes=new List<string>();
  }
  static ModelPolishReport modelReport;
  static readonly HashSet<MeshRenderer> modelHandled=new HashSet<MeshRenderer>();
  static readonly Dictionary<MeshRenderer,Vector3> modelSize=new Dictionary<MeshRenderer,Vector3>();
  static readonly Regex ModelSkip=new Regex("Plaster wall|ceiling|perimeter plaster|cove seam|pocket wall|Continuous plaster|closet back wall|closet side return|header$|gallery floor|Safety collision|glazing glass|floor joint|seal|threshold|reflection panel",RegexOptions.IgnoreCase);

  static string FileHash(string path){using var sha=SHA256.Create();using var s=File.OpenRead(path);return BitConverter.ToString(sha.ComputeHash(s)).Replace("-","");}
  // Re-runs start from the backed-up pre-polish scene, but never over someone else's later edits.
  static void RestoreModelBaseline()
  {
   string marker=ModelOutput+"/applied_scene_hash.txt",current=FileHash(ScenePath),baseline=FileHash(ModelBackup+"/Scenes/DetroitNeighborhood.unity");
   if(current==baseline)return;
   if(!File.Exists(marker)||File.ReadAllText(marker).Trim()!=current)throw new InvalidOperationException("Master scene changed since the model-polish backup; refusing to overwrite it.");
   File.Copy(ModelBackup+"/Scenes/DetroitNeighborhood.unity",ScenePath,true);AssetDatabase.ImportAsset(ScenePath,ImportAssetOptions.ForceUpdate);
   foreach(var root in ModelMaterialRoots)foreach(var file in Directory.GetFiles(ModelBackup+"/"+root+"/Materials","*.mat"))
   {string target="Assets/_Project/"+root+"/Materials/"+Path.GetFileName(file);File.Copy(file,target,true);AssetDatabase.ImportAsset(target,ImportAssetOptions.ForceUpdate);}
  }
  static string GameplayFingerprint()
  {
   Physics.SyncTransforms();var sb=new StringBuilder();string F(Vector3 v)=>v.ToString("F4");
   foreach(var c in mansion.GetComponentsInChildren<Collider>(true))
   {
    sb.Append(Hierarchy(c.transform,mansion)).Append('|').Append(c.GetType().Name).Append(c.enabled).Append(c.isTrigger).Append(c.gameObject.activeInHierarchy).Append(F(c.transform.position)).Append(F(c.transform.lossyScale));
    if(c is BoxCollider box)sb.Append(F(box.center)).Append(F(box.size));if(c is MeshCollider mc)sb.Append(mc.sharedMesh?mc.sharedMesh.name:"none");sb.Append('\n');
   }
   foreach(var n in UnityEngine.Object.FindObjectsByType<NetworkObject>(FindObjectsInactive.Include,FindObjectsSortMode.InstanceID))sb.Append("net ").Append(n.name).Append(F(n.transform.position)).Append('\n');
   foreach(var d in UnityEngine.Object.FindObjectsByType<DoorInteractable>(FindObjectsInactive.Include,FindObjectsSortMode.InstanceID))sb.Append("door ").Append(d.name).Append(d.openAngleYaw).Append(d.hingePivot?F(d.hingePivot.position):"-").Append(d.blockingCollider?d.blockingCollider.name:"-").Append('\n');
   foreach(var d in UnityEngine.Object.FindObjectsByType<BuiltInClosetDoor>(FindObjectsInactive.Include,FindObjectsSortMode.InstanceID))sb.Append("closet ").Append(d.name).Append(d.hidingSpot?d.hidingSpot.name:"-").Append(string.Join(",",d.leafPivots.Select(p=>p?F(p.localPosition):"-"))).Append('\n');
   foreach(var h in UnityEngine.Object.FindObjectsByType<HidingSpotInteractable>(FindObjectsInactive.Include,FindObjectsSortMode.InstanceID))sb.Append("hide ").Append(h.spotDisplayName).Append(F(h.transform.position)).Append(h.entryPoint?F(h.entryPoint.position):"-").Append(h.hiddenPoint?F(h.hiddenPoint.position):"-").Append(h.accessVolume?h.accessVolume.name:"-").Append('\n');
   return sb.ToString();
  }
  static bool IsBoxRenderer(MeshRenderer r){var f=r.GetComponent<MeshFilter>();return f&&f.sharedMesh&&AssetDatabase.GetAssetPath(f.sharedMesh).Contains("/Meshes/Box_");}
  static bool IsRoundedTop(MeshRenderer r){var f=r.GetComponent<MeshFilter>();return f&&f.sharedMesh&&AssetDatabase.GetAssetPath(f.sharedMesh).Contains("/Meshes/RoundedTop_");}
  static Vector3 BoxSize(MeshRenderer r)=>modelSize.TryGetValue(r,out var s)?s:r.GetComponent<MeshFilter>().sharedMesh.bounds.size;
  static Vector3 AbsScale(Transform t){var s=t.lossyScale;return new Vector3(Mathf.Abs(s.x),Mathf.Abs(s.y),Mathf.Abs(s.z));}
  static bool UpAligned(Transform t)=>Vector3.Dot(t.up,Vector3.up)>.999f;
  static UvRule ModelUv(Material m)
  {
   if(!m)return new UvRule(1,1,0);var bm=m.HasProperty("_BaseMap")?m.GetTexture("_BaseMap"):null;var nm=m.HasProperty("_BumpMap")?m.GetTexture("_BumpMap"):null;string s=(bm?bm.name:"")+"|"+(nm?nm.name:"");
   if(s.Contains("SmokedOakVeneer"))return new UvRule(1f,2,1);   // veneer: grain along each part's length
   if(s.Contains("SmokedOak"))return new UvRule(2,1,2);               // plank floor map keeps its original scale
   if(s.Contains("Fabric"))return new UvRule(.35f,1,2);
   if(s.Contains("Carpet"))return new UvRule(.6f,1,0);
   if(s.Contains("Porcelain"))return new UvRule(1.2f,1,1);
   if(s.Contains("Plaster"))return new UvRule(2,1,0);
   return new UvRule(1,1,0);
  }

  public static void CaptureModelPolishBefore(){OpenMaster();CaptureModelCloseups("before");Debug.Log("[ModelPolish] Before close-ups captured.");}
  public static void CaptureModelPolishAfter(){OpenMaster();CaptureModelCloseups("after");Debug.Log("[ModelPolish] After close-ups captured.");}
  // Restores the pre-polish baseline, shoots it, applies the pass and shoots the result from the same cameras.
  public static void RebuildModelPolishWithComparison(){Directory.CreateDirectory(ModelOutput);RestoreModelBaseline();OpenMaster();CaptureModelCloseups("before");ApplyModelPolish();}
  public static void ApplyModelPolish()
  {
   Directory.CreateDirectory(ModelOutput);RestoreModelBaseline();OpenMaster();var scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene();
   var before=GameplayFingerprint();
   if(AssetDatabase.IsValidFolder(ModelRoot+"/Meshes"))AssetDatabase.DeleteAsset(ModelRoot+"/Meshes");
   Directory.CreateDirectory(ModelRoot+"/Meshes");AssetDatabase.Refresh();
   modelMeshes.Clear();modelHandled.Clear();modelSize.Clear();modelReport=new ModelPolishReport();
   ModelMaterials();ModelTables();ModelContacts();ModelReplaceBoxes();ModelSlabs();ModelDrapery();ModelAutoSmooth();ModelChairs();
   var after=GameplayFingerprint();
   if(before!=after)
   {
    var a=before.Split('\n');var b=after.Split('\n');var diff=a.Except(b).Take(10).Concat(b.Except(a).Take(10));
    File.WriteAllLines(ModelOutput+"/fingerprint_diff.txt",diff);throw new InvalidOperationException("Model polish changed gameplay colliders, doors, closets or network objects; see fingerprint_diff.txt");
   }
   modelReport.meshAssets=modelMeshes.Count;modelReport.passed=modelReport.failures.Count==0;
   AssetDatabase.SaveAssets();EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
   File.WriteAllText(ModelOutput+"/applied_scene_hash.txt",FileHash(ScenePath));File.WriteAllText(ModelOutput+"/gameplay_fingerprint.txt",after);
   File.WriteAllText(ModelOutput+"/report.json",JsonUtility.ToJson(modelReport,true));
   Debug.Log($"[ModelPolish] Saved: {modelReport.bevelled} bevelled, {modelReport.soft} soft, {modelReport.folded} folded, {modelReport.garments} garments, {modelReport.slabs} slabs, {modelReport.drapery} drapery; gameplay fingerprint unchanged.");
   CaptureModelCloseups("after");
  }

  static void ModelMaterials()
  {
   const string wood="Assets/_Project/DetroitInteriorPolish/Textures/Wood095/";
   // Veneer albedo derived from Flint Wood095: large blotches flattened, grain contrast raised, no plank seams.
   const string veneerPath=ModelRoot+"/Textures/SmokedOakVeneer_BaseColor.png";var ti=(TextureImporter)AssetImporter.GetAtPath(veneerPath);
   ti.sRGBTexture=true;ti.mipmapEnabled=true;ti.wrapMode=TextureWrapMode.Repeat;ti.anisoLevel=8;ti.maxTextureSize=1024;ti.textureCompression=TextureImporterCompression.CompressedHQ;ti.SaveAndReimport();
   var plank=AssetDatabase.LoadAssetAtPath<Texture2D>(AssetRoot+"/Textures/SmokedOak_BaseColor.png");var veneer=AssetDatabase.LoadAssetAtPath<Texture2D>(veneerPath);
   var veneerNormal=AssetDatabase.LoadAssetAtPath<Texture2D>(wood+"Wood095_1K-JPG_NormalGL.jpg");var veneerGloss=AssetDatabase.LoadAssetAtPath<Texture2D>(wood+"Wood095_MetallicSmoothness.png");
   // Linear mean albedo of the plank map over the veneer map: the joinery keeps its tone.
   // Linear mean of the plank map over the veneer, lifted 1.8x so the joinery reads as mid-tone smoked oak.
   var ratio=new Color(.1948f/.6196f*1.8f,.0970f/.3597f*1.8f,.0427f/.1799f*1.8f);
   foreach(var root in ModelMaterialRoots)foreach(var file in Directory.GetFiles("Assets/_Project/"+root+"/Materials","*.mat"))
   {
    var path=file.Replace('\\','/');var m=AssetDatabase.LoadAssetAtPath<Material>(path);if(!m||m.GetTexture("_BaseMap")!=plank)continue;
    if(path.StartsWith(AssetRoot))continue; // the actual oak floor keeps its plank map
    var c=m.GetColor("_BaseColor");m.SetTexture("_BaseMap",veneer);m.SetColor("_BaseColor",new Color(c.r*ratio.r,c.g*ratio.g,c.b*ratio.b,c.a));
    if(m.IsKeywordEnabled("_EMISSION")&&m.GetTexture("_EmissionMap")==plank){var e=m.GetColor("_EmissionColor");m.SetTexture("_EmissionMap",veneer);m.SetColor("_EmissionColor",new Color(e.r*ratio.r,e.g*ratio.g,e.b*ratio.b));}
    m.SetTexture("_BumpMap",veneerNormal);m.EnableKeyword("_NORMALMAP");m.SetFloat("_BumpScale",.16f);
    m.SetTexture("_MetallicGlossMap",veneerGloss);m.EnableKeyword("_METALLICSPECGLOSSMAP");m.SetFloat("_Smoothness",Mathf.Clamp(m.GetFloat("_Smoothness"),.36f,.46f));
    EditorUtility.SetDirty(m);modelReport.materials.Add("Continuous Wood095 veneer replaces the floor-plank albedo (seams on cabinet fronts): "+m.name);
   }
   // Closet shelving was finished with the floor-plank material; it now matches its own joinery.
   var floorOak=AssetDatabase.LoadAssetAtPath<Material>(AssetRoot+"/Materials/Smoked oak • generated albedo + Flint Wood095.mat");
   var joinery=AssetDatabase.LoadAssetAtPath<Material>(SignatureRoot+"/Materials/Tailored warm oak - generated and Flint Wood095.mat");
   int slots=0;foreach(var r in mansion.GetComponentsInChildren<MeshRenderer>(true))if(r.sharedMaterial==floorOak&&(r.name=="Integrated oak shelf"||r.name=="Slim oak divider"||r.name=="Oak cabinet backing")){r.sharedMaterial=joinery;slots++;}
   modelReport.materials.Add($"{slots} closet shelves, dividers and backs moved from floor planks to tailored oak joinery.");
   // Cushion fabrics read as crumpled at close range; velvet wants a near-smooth pile, taupe a fine weave.
   foreach(var (name,bump) in new[]{("Muted bronze velvet - Flint Fabric076",.05f),("Warm taupe upholstery - Flint Fabric076",.09f)})
   {var fabric=AssetDatabase.LoadAssetAtPath<Material>(RoomRoot+"/Materials/"+name+".mat");fabric.SetFloat("_BumpScale",bump);EditorUtility.SetDirty(fabric);modelReport.materials.Add($"{name}: weave normal 0.14 -> {bump:F2}.");}
   var drape=AssetDatabase.LoadAssetAtPath<Material>(RoomRoot+"/Materials/Floor length warm linen - Flint Fabric076.mat");drape.SetFloat("_Cull",2);drape.SetFloat("_BumpScale",.20f);EditorUtility.SetDirty(drape);
   modelReport.materials.Add("Drapery linen: closed double-sided mesh now, so back-face culling is restored; weave normal 0.20 at a 0.42 m repeat.");
  }

  // Coffee tables: reveal tucked under the top and the pedestal raised to meet it, all in profiled meshes.
  static void ModelTables()
  {
   foreach(var ped in mansion.GetComponentsInChildren<MeshRenderer>().Where(r=>r.enabled&&r.name=="Tailored table recessed pedestal").ToArray())
   {
    var group=ped.transform.parent;var top=group.GetComponentsInChildren<MeshRenderer>().Single(r=>r.name=="Honed rounded table surface");var reveal=group.GetComponentsInChildren<MeshRenderer>().Single(r=>r.name=="Bronze table shadow reveal");
    var tb=LocalBounds(top,mansion);var rb=LocalBounds(reveal,mansion);float dy=tb.min.y-rb.max.y;reveal.transform.position+=Vector3.up*dy;
    var pb=LocalBounds(ped,mansion);float raise=rb.min.y+dy-pb.max.y;var size=BoxSize(ped);size.y+=raise;ped.transform.position+=Vector3.up*raise/2;modelSize[ped]=size;
    ped.GetComponent<MeshFilter>().sharedMesh=ProfiledSlabMesh(size.x,size.z,size.y,.066f,.004f,0,true,ModelUv(ped.sharedMaterial));modelHandled.Add(ped);modelReport.pedestals++;
    modelReport.contacts.Add($"{group.name}: reveal moved {dy*1000:F1} mm up to the top; pedestal raised {raise*1000:F1} mm to meet the reveal.");
   }
  }
  static float Overlap(Bounds a,Bounds b)=>Mathf.Max(0,Mathf.Min(a.max.x,b.max.x)-Mathf.Max(a.min.x,b.min.x))*Mathf.Max(0,Mathf.Min(a.max.z,b.max.z)-Mathf.Max(a.min.z,b.min.z));
  static void ModelContacts()
  {
   var all=mansion.GetComponentsInChildren<MeshRenderer>().Where(r=>r.enabled&&r.gameObject.activeInHierarchy&&r.GetComponent<MeshFilter>()&&r.GetComponent<MeshFilter>().sharedMesh).ToArray();
   bool Fixed(MeshRenderer r)=>!r.GetComponent<Collider>();
   // Supports reach the undersides of the tops they carry.
   var tops=all.Where(r=>(IsBoxRenderer(r)||IsRoundedTop(r))&&(r.name.Contains(" top")||r.name.Contains(" cap")||r.name.Contains("surface"))).ToArray();
   var supports=all.Where(r=>IsBoxRenderer(r)&&!modelHandled.Contains(r)&&Fixed(r)&&UpAligned(r.transform)&&!ModelSkip.IsMatch(r.name)&&!Regex.IsMatch(r.name,"top|cap|surface|door|pull|face|front|seam|light|reveal|flush oak drawer|lower drawer",RegexOptions.IgnoreCase)).ToArray();
   foreach(var t in tops)
   {
    var tb=LocalBounds(t,mansion);
    foreach(var s in supports)
    {
     var sb=LocalBounds(s,mansion);float area=(sb.size.x*sb.size.z);if(area<1e-5f||Overlap(tb,sb)<area*.5f)continue;
     float gap=tb.min.y-sb.max.y;if(gap<=.0005f||gap>.03f)continue;
     var size=BoxSize(s);size.y+=gap/AbsScale(s.transform).y;modelSize[s]=size;s.transform.position+=Vector3.up*gap/2;
     modelReport.contacts.Add($"{s.name} extended {gap*1000:F1} mm to meet {t.name}");
    }
   }
   // Books, journals and folded textiles sit on their shelves instead of hovering or sinking.
   var resting=all.Where(r=>r.name=="Bound volume"||r.name=="Folded linen"||r.name=="Folded-linen stacked fabric"||r.name=="Library desk closed journal"||r.name=="Library desk paper stack").ToArray();
   var restSupports=all.Where(r=>(IsBoxRenderer(r)||IsRoundedTop(r))&&!resting.Contains(r)&&!ModelSkip.IsMatch(r.name)&&!r.name.Contains("Gilt")).ToArray();
   var gilt=all.Where(r=>r.name=="Gilt spine rule").ToArray();int moved=0;float worst=0;
   foreach(var item in resting)
   {
    var ib=LocalBounds(item,mansion);float area=ib.size.x*ib.size.z;float best=float.MinValue;
    foreach(var s in restSupports){var sb=LocalBounds(s,mansion);if(sb.max.y>ib.min.y+.02f||Overlap(ib,sb)<area*.4f)continue;best=Mathf.Max(best,sb.max.y);}
    if(best==float.MinValue)continue;float gap=ib.min.y-best;if(Mathf.Abs(gap)<.0005f||gap>.06f)continue;
    float dy=best+.0003f-ib.min.y;var expanded=ib;expanded.Expand(.02f);
    foreach(var g in gilt)if(expanded.Contains(LocalBounds(g,mansion).center))g.transform.position+=Vector3.up*dy;
    item.transform.position+=Vector3.up*dy;moved++;worst=Mathf.Max(worst,Mathf.Abs(gap));
   }
   modelReport.contacts.Add($"{moved} books, journals and folded textiles seated on their supports (largest correction {worst*1000:F1} mm).");
  }

  static void ModelReplaceBoxes()
  {
   var boxes=mansion.GetComponentsInChildren<MeshRenderer>(true).Where(r=>r.enabled&&IsBoxRenderer(r)&&!modelHandled.Contains(r)).ToArray();var classes=new Dictionary<string,int>();int shirtIndex=0;
   void Count(string c){classes.TryGetValue(c,out var n);classes[c]=n+1;}
   // Book spines face the side carrying their gilt band; books without one follow their shelf.
   var gilts=mansion.GetComponentsInChildren<MeshRenderer>().Where(x=>x.enabled&&x.name=="Gilt spine rule").ToArray();var shelfSign=new Dictionary<Transform,int>();
   var paper=mansion.GetComponentsInChildren<MeshRenderer>(true).Select(x=>x.sharedMaterial).FirstOrDefault(m=>m&&m.name=="Ivory writing paper");
   int? GiltSign(MeshRenderer book,int axis){var b=book.bounds;b.Expand(.01f);foreach(var g in gilts)if(b.Contains(g.bounds.center))return book.transform.InverseTransformPoint(g.bounds.center)[axis]>=0?1:-1;return null;}
   int DepthAxis(MeshRenderer book){var w=Vector3.Scale(BoxSize(book),AbsScale(book.transform));return w.x<=w.z?2:0;}
   int SpineSign(MeshRenderer book)
   {
    var own=GiltSign(book,DepthAxis(book));if(own.HasValue)return own.Value;
    if(!shelfSign.TryGetValue(book.transform.parent,out var sign)){int vote=0;foreach(var other in book.transform.parent.GetComponentsInChildren<MeshRenderer>().Where(x=>x.name=="Bound volume"))vote+=GiltSign(other,DepthAxis(other))??0;sign=vote>=0?1:-1;shelfSign[book.transform.parent]=sign;}
    return sign;
   }
   foreach(var r in boxes)
   {
    var f=r.GetComponent<MeshFilter>();var mat=r.sharedMaterial;string mn=mat?mat.name:"";var size=BoxSize(r);var scale=AbsScale(r.transform);
    if(scale.x<1e-4f||scale.y<1e-4f||scale.z<1e-4f){modelReport.skipped++;continue;}
    var world=Vector3.Scale(size,scale);var dims=new[]{world.x,world.y,world.z}.OrderBy(x=>x).ToArray();float a=dims[0],bmid=dims[1];var rule=ModelUv(mat);int vBefore=f.sharedMesh.vertexCount;
    if(ModelSkip.IsMatch(r.name)||Regex.IsMatch(mn,"diffuser|light|glass|reflective|joints",RegexOptions.IgnoreCase)||a<.004f){modelReport.skipped++;Count("kept: architecture, glazing or light seam");continue;}
    Mesh mesh=null;
    if(r.name=="Tailored shirt sleeve"){r.enabled=false;modelReport.hiddenSleeves++;Count("sleeve folded into garment");continue;}
    if(r.name=="Bound volume"&&paper)
    {
     int depth=DepthAxis(r);mesh=BookMesh(size,scale,depth==2?0:2,depth,SpineSign(r));r.sharedMaterials=new[]{mat,paper};modelReport.books++;Count("book (boards, spine, page block)");
    }
    else if(r.name=="Hanging tailored shirt")
    {
     var rail=r.transform.parent.GetComponentsInChildren<MeshRenderer>().FirstOrDefault(x=>x.name=="Brushed clothing rail");float off=rail?rail.transform.localPosition.z-r.transform.localPosition.z:0;
     mesh=GarmentMesh(shirtIndex++%3,off);modelReport.garments++;Count("garment");
    }
    else if(r.name=="Minimal clothes hanger")
    {
     var parent=r.transform.parent;var rail=parent.GetComponentsInChildren<MeshRenderer>().First(x=>x.name=="Brushed clothing rail");var p=r.transform.localPosition;
     var shirt=parent.GetComponentsInChildren<MeshRenderer>().Where(x=>x.name=="Hanging tailored shirt").OrderBy(x=>Mathf.Abs(x.transform.localPosition.x-p.x)).First();
     mesh=HangerMesh(rail.transform.localPosition.y-p.y,rail.transform.localPosition.z-p.z,rail.GetComponent<MeshFilter>().sharedMesh.bounds.size.y/2,shirt.transform.localPosition.y+.376f-p.y);modelReport.hangers++;Count("hanger");
    }
    else if(r.name=="Folded linen"||r.name=="Folded-linen stacked fabric"){mesh=FoldedStackMesh(size,r.name=="Folded linen"?2:3,modelReport.folded%3,rule);modelReport.folded++;Count("folded textile");}
    else if(Regex.IsMatch(mn,"champagne|brass|bronze",RegexOptions.IgnoreCase))
    {
     bool rod=bmid<.03f;mesh=RoundedBoxMesh(size,scale,rod?a*.46f:Mathf.Min(.0025f,a*.3f),2,rule);modelReport.bevelled++;Count(rod?"metal rod":"metal plate");
    }
    else if(r.name.Contains("handrail")){mesh=RoundedBoxMesh(size,scale,a*.45f,4,rule);modelReport.bevelled++;Count("handrail");}
    else if(r.name.Contains("headboard panel")||r.name.Contains("acoustic absorber"))
    {
     int axis=world.x==a?0:world.y==a?1:2;mesh=RoundedBoxMesh(size,scale,Mathf.Min(a*.38f,.022f),2,rule,4,a*.16f,axis);modelReport.soft++;Count("upholstered panel");
    }
    else if(r.name.EndsWith(" rug")||r.name.EndsWith("rug bound edge")){mesh=RoundedBoxMesh(size,scale,Mathf.Min(a*.45f,.006f),2,rule);modelReport.soft++;Count("rug");}
    else if(mn.Contains("Porcelain")&&r.name.EndsWith(" honed top"))
    {
     // These slabs share the exact footprint of the cabinet below; a 6 mm overhang keeps its square edge out of the new bevel.
     var over=new Vector3(.012f/scale.x,0,.012f/scale.z);mesh=RoundedBoxMesh(size+over,scale,Mathf.Clamp(a*.2f,.0015f,.006f),2,rule);modelReport.bevelled++;Count("stone");
    }
    else if(mn.Contains("Porcelain")){float rad=Mathf.Clamp(a*.2f,.0015f,.006f);mesh=RoundedBoxMesh(size,scale,rad,2,rule);modelReport.bevelled++;Count("stone");}
    else if(Regex.IsMatch(r.name,"jamb|lintel|Skirting")){mesh=RoundedBoxMesh(size,scale,Mathf.Min(.003f,a*.3f),2,rule);modelReport.bevelled++;Count("trim");}
    else if(r.name=="Bound volume"||r.name.Contains("journal")||r.name.Contains("paper")){mesh=RoundedBoxMesh(size,scale,Mathf.Min(.002f,a*.25f),1,rule);modelReport.bevelled++;Count("book");}
    else
    {
     float rad=a<.03f?Mathf.Clamp(a*.16f,.0012f,.0035f):a<.1f?.004f:.005f;mesh=RoundedBoxMesh(size,scale,rad,rad<.0025f?1:2,rule);modelReport.bevelled++;Count("joinery");
    }
    f.sharedMesh=mesh;modelReport.verticesBefore+=vBefore;modelReport.verticesAfter+=mesh.vertexCount;
   }
   modelReport.classes=classes.OrderByDescending(k=>k.Value).Select(k=>k.Value+" "+k.Key).ToList();
  }
  static void ModelSlabs()
  {
   foreach(var r in mansion.GetComponentsInChildren<MeshRenderer>(true).Where(r=>r.enabled&&IsRoundedTop(r)).ToArray())
   {
    var f=r.GetComponent<MeshFilter>();var s=f.sharedMesh.bounds.size;bool thin=s.y<.015f;bool stone=r.sharedMaterial&&r.sharedMaterial.name.Contains("Porcelain");
    var mesh=thin?ProfiledSlabMesh(s.x,s.z,s.y,.12f,.0015f,0,true,ModelUv(r.sharedMaterial)):ProfiledSlabMesh(s.x,s.z,s.y,.12f,stone?.006f:.0045f,Mathf.Min(.012f,s.y*.3f),false,ModelUv(r.sharedMaterial));
    modelReport.verticesBefore+=f.sharedMesh.vertexCount;f.sharedMesh=mesh;modelReport.verticesAfter+=mesh.vertexCount;modelReport.slabs++;
   }
  }
  // Recovered architecture and props that were exported fully flat-shaded (pillars, arches, mouldings).
  static void ModelAutoSmooth()
  {
   var done=new Dictionary<Mesh,Mesh>();
   foreach(var r in mansion.GetComponentsInChildren<MeshRenderer>(true).Where(x=>x.enabled))
   {
    var f=r.GetComponent<MeshFilter>();var src=f?f.sharedMesh:null;string path=src?AssetDatabase.GetAssetPath(src):"";
    if(!src||!src.isReadable||src.vertexCount<100||path.StartsWith(ModelRoot)||path.Contains("/Meshes/Box_")||path.Contains("/Meshes/RoundedTop_"))continue;
    if(!done.TryGetValue(src,out var mesh))
    {
     var v=src.vertices;var n=src.normals;var t=src.triangles;if(n.Length==0){done[src]=null;continue;}int flat=0;
     for(int i=0;i<t.Length;i+=3){var fn=Vector3.Cross(v[t[i+1]]-v[t[i]],v[t[i+2]]-v[t[i]]).normalized;for(int k=0;k<3;k++)if(Vector3.Angle(fn,n[t[i+k]])<1)flat++;}
     mesh=null;
     if(flat>=t.Length*.85f)
     {
      var smooth=AutoSmoothMesh(src,35,out float changed);
      if(changed>.5f){string safe=Regex.Replace(src.name,"[^A-Za-z0-9_]","_");string key=$"Smooth_{safe}_{done.Count:D3}";mesh=ModelMesh(key,()=>smooth);modelReport.classes.Add($"auto-smoothed {src.name} (mean normal change {changed:F1} deg)");}
     }
     done[src]=mesh;
    }
    if(mesh){modelReport.verticesBefore+=src.vertexCount;f.sharedMesh=mesh;modelReport.verticesAfter+=mesh.vertexCount;modelReport.smoothed++;}
   }
  }
  // The six coordinated dining chairs share one low-poly recovered mesh; it gets one level of curved subdivision.
  static void ModelChairs()
  {
   Mesh fine=null;
   foreach(var r in mansion.GetComponentsInChildren<MeshRenderer>(true).Where(x=>x.enabled&&x.name.StartsWith("Coordinated dining chair ")))
   {
    var f=r.GetComponent<MeshFilter>();var src=f.sharedMesh;if(!src.isReadable)continue;
    if(!fine){var built=CurvedSubdivide(src);fine=ModelMesh("Chair_"+Regex.Replace(src.name,"[^A-Za-z0-9_]","_")+"_pn1",()=>built);}
    modelReport.verticesBefore+=src.vertexCount;f.sharedMesh=fine;modelReport.verticesAfter+=fine.vertexCount;modelReport.chairs++;
   }
  }
  static void ModelDrapery()
  {
   var tracks=mansion.GetComponentsInChildren<MeshRenderer>().Where(r=>r.enabled&&r.name.Contains("curtain track")).ToArray();
   foreach(var r in mansion.GetComponentsInChildren<MeshRenderer>(true).Where(r=>r.enabled&&r.GetComponent<MeshFilter>().sharedMesh&&AssetDatabase.GetAssetPath(r.GetComponent<MeshFilter>().sharedMesh).EndsWith("Conservatory_linen_fold_panel.asset")).ToArray())
   {
    var f=r.GetComponent<MeshFilter>();var old=f.sharedMesh.bounds;var center=r.bounds.center;float height=old.size.y;
    // The heading now meets the underside of its track instead of hanging below it. The length is
    // baked into the mesh: some panels carry their own collider, so their transforms stay as they are.
    var track=tracks.Where(t=>{var b=t.bounds;return center.x>b.min.x-.08f&&center.x<b.max.x+.08f&&center.z>b.min.z-.08f&&center.z<b.max.z+.08f;}).OrderBy(t=>t.bounds.min.y).FirstOrDefault();
    if(track){float bottom=r.transform.position.y;height=(track.bounds.min.y-bottom)/r.transform.lossyScale.y;modelReport.contacts.Add($"{r.name}: heading meets {track.name} ({(height-old.size.y)*r.transform.lossyScale.y*1000:F0} mm longer).");}
    else modelReport.failures.Add("No track above "+r.name);
    f.sharedMesh=DraperyMesh(old.size.x,height);
    modelReport.drapery++;
   }
  }

  // Close-up review: player eye height, 30-100 cm from each piece, actual scene lighting.
  static readonly (string label,string name,float distance)[] ModelViews={
   ("library_drawers","Library flush oak drawer front",.75f),("library_shelves","Library retained book support shelf",.7f),("library_wide","Library fine central divider",1.6f),
   ("interior_door","Flush oak door face",.8f),("door_pull","Door bronze pull",.4f),("pocket_door","Modern flush satin door slab",.8f),
   ("wardrobe_drawers","Wardrobe tailored lower drawer",.7f),("walk_in_shirts","Hanging tailored shirt",.7f),("closet_linen","Folded linen",.55f),
   ("linen_cabinet","Folded-linen stacked fabric",.7f),("coffee_table","Honed rounded table surface",.75f),("writing_desk","Library tailored oak writing surface",.6f),
   ("vanity","Vanity flush drawer face",.7f),("bedside","Master bedside cabinet flush oak drawer",.6f),("headboard","Tailored vertical headboard panel",1.4f),
   ("guest_headboard","Guest upholstered headboard panel",1.3f),("curtain_morning","Morning room floor-length linen panel",1.5f),("curtain_conservatory","Conservatory full-length linen side panel",1.5f),
   ("handrail","Continuous walnut handrail",.6f),("acoustic","Studio walnut acoustic frame",.6f),("media_flutes","Media wall fine oak flute",.7f),
   ("jamb","Library gallery entrance carved jamb",.55f),("console_top","Dressing console honed top",.55f),("dresser_top","Master suite dresser honed top",.6f),("rug_edge","Library rug bound edge",.7f),
   ("kitchen_island","StaticMeshComponent0_4803*",.8f),("kitchen_range_run","StaticMeshComponent0_4817*",.9f),("kitchen_upper","StaticMeshComponent0_4810*",1.0f),
   ("kitchen_tall","StaticMeshComponent0_4805*",.9f),("bathtub","StaticMeshComponent0_5305*",.9f),("library_books","Gilt spine rule",.5f),
   ("dining_chair","Coordinated dining chair *",.7f),("dining_table_edge","Honed stone dining surface",.7f),("great_sofa","StaticMeshComponent0_5808*",.8f),
   ("armchair","DHI_Armchair_LOD0",.8f),("three_seat_sofa","DHI_Three_Seat_Sofa_LOD0",.9f),("master_bed","DMH_Queen_Bed_V1_LOD0",1.0f),
   ("table_lamp","DHI_Table_Lamp_LOD0",.6f),("tv_console","DHI_TV_Console_LOD0",.8f),("dresser","DMH_Dresser_V1_LOD0",.8f),
   ("side_table","DHI_Side_Table_LOD0",.6f),("pillow","DMH11_Pillow_V1_LOD0",.5f),("open_bookshelf","DMH_Bookshelf_V2_LOD0",.9f),("pillar","StaticMeshComponent0_5110*",.8f),("pillar_kitchen","StaticMeshComponent0_5592*",.9f),("arch_piece","StaticMeshComponent0_4933*",.9f)};
  // Wall-mounted pieces are viewed from the room side.
  static readonly Dictionary<string,Vector3> ModelPreferred=new Dictionary<string,Vector3>{{"media_flutes",Vector3.forward},{"headboard",Vector3.right},{"guest_headboard",Vector3.forward},{"curtain_morning",Vector3.left},{"curtain_conservatory",Vector3.forward}};
  static void CaptureModelCloseups(string phase)
  {
   string folder=ModelOutput+"/"+phase;Directory.CreateDirectory(folder);var doors=UnityEngine.Object.FindObjectsByType<BuiltInClosetDoor>(FindObjectsInactive.Exclude,FindObjectsSortMode.InstanceID);
   try
   {
    foreach(var d in doors)d.PreviewPose(true);Physics.SyncTransforms();var lines=new List<string>();var cameras=new List<string>();
    // Later phases reuse the baseline cameras so every comparison is shot from the same place.
    var saved=new Dictionary<string,(Vector3 from,Vector3 look,float fov)>();string baseline=ModelOutput+"/before/cameras.txt";
    if(phase!="before"&&File.Exists(baseline))foreach(var line in File.ReadAllLines(baseline)){var p=line.Split('|');saved[p[0]]=(P3(p[1]),P3(p[2]),float.Parse(p[3],CultureInfo.InvariantCulture));}
    foreach(var view in ModelViews)
    {
     if(saved.TryGetValue(view.label,out var cam)){ModelShot(folder+"/"+view.label+".png",cam.from,cam.look,cam.fov);cameras.Add(view.label+"|"+V3(cam.from)+"|"+V3(cam.look)+"|"+cam.fov.ToString(CultureInfo.InvariantCulture));continue;}
     var r=mansion.GetComponentsInChildren<MeshRenderer>().FirstOrDefault(x=>(view.name.EndsWith("*")?x.name.StartsWith(view.name.TrimEnd('*')):x.name==view.name)&&(x.enabled||x.name=="Hanging tailored shirt"));if(!r){lines.Add(view.label+": missing");continue;}
     var b=r.bounds;var c=b.center;float ly=mansion.InverseTransformPoint(c).y;float floor=ly>=UpperFloor-.25f?UpperFloor:ly>=MainY-.25f?MainY:ly-1;float eye=mansion.TransformPoint(new Vector3(0,floor+1.6f,0)).y;
     Vector3 best=Vector3.zero;float bestScore=float.MinValue,bestFree=0;
     var dirs=ModelPreferred.TryGetValue(view.label,out var prefer)?new[]{mansion.TransformDirection(prefer)}:new[]{mansion.right,-mansion.right,mansion.forward,-mansion.forward};
     foreach(var dir0 in dirs)
     {
      var dir=new Vector3(dir0.x,0,dir0.z).normalized;float ext=Mathf.Abs(dir.x)*b.extents.x+Mathf.Abs(dir.z)*b.extents.z;var start=c+dir*(ext+.03f);
      float free=1.5f;foreach(float y in new[]{c.y,eye}){var o=new Vector3(start.x,y,start.z);if(Physics.Raycast(o,dir,out var hit,1.5f,~0,QueryTriggerInteraction.Ignore))free=Mathf.Min(free,hit.distance);}
      float face=Mathf.Abs(dir.x)>.5f?b.size.y*b.size.z:b.size.y*b.size.x;float score=Mathf.Min(free,view.distance+.25f)+Mathf.Min(face,.5f)*.3f;
      if(score>bestScore){bestScore=score;best=dir;bestFree=free;}
     }
     float ext2=Mathf.Abs(best.x)*b.extents.x+Mathf.Abs(best.z)*b.extents.z;float dist=Mathf.Min(view.distance,Mathf.Max(.3f,bestFree-.08f));
     var from=c+best*(ext2+dist);from.y=Mathf.Min(eye,Mathf.Max(c.y+.35f,eye-.9f));if(view.distance>1)from.y=eye;
     float floorWorld=mansion.TransformPoint(new Vector3(0,floor,0)).y;var look=new Vector3(c.x,Mathf.Clamp(c.y,floorWorld+.25f,floorWorld+1.75f),c.z);
     float fov=view.distance>1?62:52;ModelShot(folder+"/"+view.label+".png",from,look,fov);cameras.Add(view.label+"|"+V3(from)+"|"+V3(look)+"|"+fov.ToString(CultureInfo.InvariantCulture));lines.Add($"{view.label}: {r.name} from {mansion.InverseTransformPoint(from):F2} at {dist:F2} m");
    }
    File.WriteAllLines(folder+"/views.txt",lines);File.WriteAllLines(folder+"/cameras.txt",cameras);
   }
   finally{foreach(var d in doors)d.PreviewPose(false);}
  }
  static string V3(Vector3 v)=>string.Join(",",new[]{v.x,v.y,v.z}.Select(x=>x.ToString("R",CultureInfo.InvariantCulture)));
  static Vector3 P3(string s){var p=s.Split(',').Select(x=>float.Parse(x,CultureInfo.InvariantCulture)).ToArray();return new Vector3(p[0],p[1],p[2]);}
  static void ModelShot(string path,Vector3 from,Vector3 to,float fov)
  {
   var go=new GameObject("Model review camera");var cam=go.AddComponent<Camera>();cam.fieldOfView=fov;cam.nearClipPlane=.02f;cam.farClipPlane=150;go.transform.position=from;go.transform.LookAt(to);
   var rt=new RenderTexture(1600,900,24);var previous=RenderTexture.active;Texture2D tex=null;
   try{cam.targetTexture=rt;for(int i=0;i<3;i++)UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(cam,new UnityEngine.Rendering.RenderPipeline.StandardRequest{destination=rt});RenderTexture.active=rt;tex=new Texture2D(1600,900,TextureFormat.RGB24,false);tex.ReadPixels(new Rect(0,0,1600,900),0,0);tex.Apply();File.WriteAllBytes(path,tex.EncodeToPNG());}
   finally{cam.targetTexture=null;RenderTexture.active=previous;rt.Release();UnityEngine.Object.DestroyImmediate(rt);if(tex)UnityEngine.Object.DestroyImmediate(tex);UnityEngine.Object.DestroyImmediate(go);}
  }
 }
}
#endif
