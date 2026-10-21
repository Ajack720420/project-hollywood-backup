#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using ProjectHollywood.Editor.Expansion;
using ProjectHollywood.Interaction;

namespace ProjectHollywood.Editor
{
 // Mansion estate exterior revamp (world coordinates, metres; the mansion faces south onto the forecourt).
 // Motor court with fountain, piers and lanterns; brick-and-iron estate wall in place of the chain-link
 // compound fence; resort pool with spillover spa, grotto and waterfall, fire lounge and loungers; cypress
 // screens, foundation hedges and architectural lighting. Re-runs restore the pre-exterior backup first.
 public static partial class MansionInteriorRenovation
 {
  const string ExtName="11 Mansion estate exterior — motor court, pool, grotto and gardens";
  const string ExtBackup="Recordings/ExteriorBackup_2026-10-19";
  [Serializable]class ExteriorReport{public bool passed;public int tiles,lights,hulls,retiredObjects,hiddenRenderers,wallBays,piers,plants,hedges,uplights,groundTrianglesCut;public List<string> notes=new List<string>(),failures=new List<string>();}
  static ExteriorReport extReport;
  static Texture2D Generated(string file)
  {
   string path=ExtRoot+"/Textures/Generated/"+file;var ti=(TextureImporter)AssetImporter.GetAtPath(path);
   if(ti.alphaIsTransparency!=true||ti.anisoLevel!=4){ti.sRGBTexture=true;ti.alphaIsTransparency=true;ti.mipmapEnabled=true;ti.wrapMode=TextureWrapMode.Repeat;ti.anisoLevel=4;ti.textureCompression=TextureImporterCompression.CompressedHQ;ti.SaveAndReimport();}
   return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
  }
  static Material mFallsCurtain,mPaver,mLimestone,mTravertine,mWalk,mPoolTile,mWaterline,mBrick,mRock,mRock2,mHedge,mIron,mTeak,mGraphite,mCushion,mAccent,mGranite,mGlowWarm,mGlowPool,mFireBed,mFlame,mWater,mFalls,mSoil;
  // Pool and grotto plan.
  const float PX0=53.6f,PX1=61.6f,PZ0=84f,PZ1=108f,SpaX=57.6f,SpaZ=81.95f,SpaR=1.86f;

  static void RestoreExteriorBaseline()
  {
   string marker=ExteriorOutput+"/applied_scene_hash.txt",current=FileHash(ScenePath),baseline=FileHash(ExtBackup+"/Scenes/DetroitNeighborhood.unity");
   if(current==baseline)return;
   if(!File.Exists(marker)||File.ReadAllText(marker).Trim()!=current)throw new InvalidOperationException("Master scene changed since the exterior backup; refusing to overwrite it.");
   File.Copy(ExtBackup+"/Scenes/DetroitNeighborhood.unity",ScenePath,true);AssetDatabase.ImportAsset(ScenePath,ImportAssetOptions.ForceUpdate);
  }
  public static void BuildMansionExterior()
  {
   Directory.CreateDirectory(ExteriorOutput);RestoreExteriorBaseline();OpenMaster();var scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene();
   foreach(var folder in new[]{ExtRoot+"/Materials",ExtRoot+"/Meshes"})Directory.CreateDirectory(folder);
   if(AssetDatabase.IsValidFolder(ExtRoot+"/Meshes"))AssetDatabase.DeleteAsset(ExtRoot+"/Meshes");Directory.CreateDirectory(ExtRoot+"/Meshes");AssetDatabase.Refresh();
   modelMeshes.Clear();extMats.Clear();extReport=new ExteriorReport();
   string before=ExteriorGameplayPrint();
   UnityEngine.Random.InitState(1019);extLeaf=null;ExteriorMaterials();ext=new GameObject(ExtName).transform;LoadVegetation();
   try
   {
    RetireCompound();ShellReskin();MotorCourt();FacadeLighting();PoolResort();ResortExtras();Grotto();EstateWall();Gardens();GardenLamps();CutGroundUnderPool();
   }
   finally{if(vegHolder)UnityEngine.Object.DestroyImmediate(vegHolder.gameObject);}
   AnimateEstate();Physics.SyncTransforms();
   string after=ExteriorGameplayPrint();if(before!=after)extReport.failures.Add("Network objects, doors, hiding spots or pickups changed");
   foreach(var (label,p) in new[]{("forecourt bot destination",new Vector3(10,.05f,50)),("forecourt capture",new Vector3(20,.1f,46)),("east garden bot destination",new Vector3(48,.05f,96)),("Yard_13",new Vector3(8,.1f,50)),("Yard_15",new Vector3(-38,.1f,100))})
    if(Physics.CheckCapsule(p+Vector3.up*.45f,p+Vector3.up*1.5f,.4f,~0,QueryTriggerInteraction.Ignore))extReport.failures.Add("Blocked: "+label);
   extReport.lights=ext.GetComponentsInChildren<Light>().Length;extReport.hulls=ext.GetComponentsInChildren<Collider>().Length;
   EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);AssetDatabase.SaveAssets();
   File.WriteAllText(ExteriorOutput+"/applied_scene_hash.txt",FileHash(ScenePath));
   ExteriorNavigation();
   extReport.passed=extReport.failures.Count==0;File.WriteAllText(ExteriorOutput+"/report.json",JsonUtility.ToJson(extReport,true));
   OpenMaster();CaptureExterior("after");
   Debug.Log($"[Exterior] Built: {extReport.tiles} paving tiles, {extReport.lights} lights, {extReport.hulls} colliders, {extReport.plants} plants, {extReport.wallBays} wall bays; failures {extReport.failures.Count}.");
   if(!extReport.passed)throw new InvalidOperationException(string.Join("; ",extReport.failures));
  }
  static string ExteriorGameplayPrint()
  {
   var lines=new List<string>();
   foreach(var n in UnityEngine.Object.FindObjectsByType<Unity.Netcode.NetworkObject>(FindObjectsInactive.Include,FindObjectsSortMode.InstanceID))lines.Add(n.name+n.transform.position.ToString("F3")+n.gameObject.activeSelf);
   foreach(var h in UnityEngine.Object.FindObjectsByType<HidingSpotInteractable>(FindObjectsInactive.Include,FindObjectsSortMode.InstanceID))lines.Add(h.name+h.transform.position.ToString("F3"));
   foreach(var t in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include,FindObjectsSortMode.InstanceID).Where(t=>t.name.StartsWith("Yard_")||t.name.StartsWith("Interior_")||t.name.Contains("Spawn")))lines.Add(t.name+t.position.ToString("F3"));
   lines.Sort(StringComparer.Ordinal);return string.Join("\n",lines);
  }

  static void ExteriorMaterials()
  {
   mPaver=ExtMat("Detroit brick pavers - Flint PavingStones122","PavingStones122",new Color(.86f,.78f,.72f),.55f,.22f);
   mLimestone=ExtMat("Honed limestone - Flint Marble012","Marble012",new Color(.93f,.9f,.83f),.25f,.32f);
   mTravertine=ExtMat("Travertine pool deck - Flint Tiles139","Tiles139",new Color(1f,.97f,.92f),.35f,.28f);
   mWalk=ExtMat("Limestone garden walk - Flint Tiles141","Tiles141",new Color(.9f,.88f,.84f),.35f,.28f);
   mPoolTile=ExtMat("Pool mosaic - Flint Tiles002","Tiles002",new Color(.5f,.84f,.88f),.3f,.72f);
   mWaterline=ExtMat("Pool waterline glass mosaic - Flint Tiles002","Tiles002",new Color(.09f,.26f,.4f),.3f,.85f);
   mBrick=ExtMat("Detroit estate brick - Flint Bricks002","Bricks002",new Color(.58f,.32f,.25f),.85f,.12f);
   mRock=ExtMat("Grotto layered stone - Flint Rock022","Rock022",new Color(.82f,.76f,.68f),.9f,.22f);
   mRock2=ExtMat("Grotto rubble stone - Flint Rocks010","Rocks010",new Color(.85f,.8f,.72f),.8f,.2f);
   mHedge=ExtMat("Clipped boxwood - Flint Foliage001 normal","Foliage001",new Color(.55f,.6f,.55f),1.0f,.12f);mHedge.SetTexture("_BaseMap",Generated("Boxwood_BaseColor.png"));mHedge.SetTexture("_MetallicGlossMap",null);mHedge.DisableKeyword("_METALLICSPECGLOSSMAP");EditorUtility.SetDirty(mHedge);
   mIron=ExtSolid("Satin black iron",new Color(.035f,.035f,.037f),.55f,.42f);
   mGraphite=ExtSolid("Powder-coated graphite",new Color(.09f,.095f,.1f),.3f,.35f);
   mTeak=ExtMat("Outdoor teak - oak veneer and Flint Wood095",null,new Color(.76f,.7f,.7f),.3f,.3f);
   mTeak.SetTexture("_BaseMap",AssetDatabase.LoadAssetAtPath<Texture2D>(ModelRoot+"/Textures/SmokedOakVeneer_BaseColor.png"));
   mTeak.SetTexture("_BumpMap",AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/_Project/DetroitInteriorPolish/Textures/Wood095/Wood095_1K-JPG_NormalGL.jpg"));mTeak.EnableKeyword("_NORMALMAP");EditorUtility.SetDirty(mTeak);
   mCushion=AssetDatabase.LoadAssetAtPath<Material>(LuxuryRoot+"/Materials/Ivory tailored upholstery - Flint Fabric076.mat");
   mAccent=AssetDatabase.LoadAssetAtPath<Material>(RoomRoot+"/Materials/Muted bronze velvet - Flint Fabric076.mat");
   mGranite=ExtMat("Honed black granite - Flint Marble012","Marble012",new Color(.1f,.1f,.1f),.2f,.6f);
   mSoil=ExtMat("Planter bark mulch - Flint Rocks010","Rocks010",new Color(.34f,.25f,.18f),.9f,.08f);
   mGlowWarm=ExtSolid("Lantern warm glow",new Color(1f,.78f,.5f),0,.2f,new Color(1.7f,1.05f,.48f));
   mGlowPool=ExtSolid("Pool light glow",new Color(.7f,.95f,1f),0,.6f,new Color(.8f,2.6f,3.4f));
   mFireBed=ExtSolid("Fire glass bed",new Color(.05f,.03f,.02f),.1f,.9f,new Color(1.6f,.45f,.08f));
   // Flames: unlit additive particle shading, so every card glows from either side with no sorting artefacts.
   var flameTex=Generated("Flame.png");string flamePath=ExtRoot+"/Materials/Fire flame additive.mat";mFlame=AssetDatabase.LoadAssetAtPath<Material>(flamePath);
   if(!mFlame){mFlame=new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));AssetDatabase.CreateAsset(mFlame,flamePath);}
   mFlame.SetTexture("_BaseMap",flameTex);mFlame.SetColor("_BaseColor",new Color(2.2f,1.25f,.6f,1f));
   mFlame.SetFloat("_Surface",1);mFlame.SetFloat("_Blend",2);mFlame.SetFloat("_Cull",0);mFlame.SetFloat("_ZWrite",0);
   mFlame.SetFloat("_SrcBlend",(float)BlendMode.SrcAlpha);mFlame.SetFloat("_DstBlend",(float)BlendMode.One);
   mFlame.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");mFlame.EnableKeyword("_ALPHAMODULATE_ON");mFlame.DisableKeyword("_ALPHAMODULATE_ON");
   mFlame.renderQueue=3100;mFlame.SetOverrideTag("RenderType","Transparent");mFlame.SetShaderPassEnabled("ShadowCaster",false);EditorUtility.SetDirty(mFlame);
   mWater=Transparent(ExtMat("Pool water - Flint Ice003 normal","Ice003",new Color(.05f,.42f,.52f),.4f,.96f,false),.58f,false);
   mWater.EnableKeyword("_EMISSION");mWater.globalIlluminationFlags=MaterialGlobalIlluminationFlags.RealtimeEmissive;mWater.SetColor("_EmissionColor",new Color(.006f,.05f,.075f));mWater.SetTextureScale("_BumpMap",Vector2.one);EditorUtility.SetDirty(mWater);
   // Falling water: streaked alpha (edge-faded for sheets, wrapping for the fountain curtains) over the Flint Ice003 normal.
   Material Fall(string name,string tex,float alpha)
   {
    var m=Transparent(ExtMat(name,"Ice003",new Color(.86f,.96f,1f),.5f,.92f,false),alpha,false);var t=Generated(tex);
    m.SetTexture("_BaseMap",t);m.EnableKeyword("_EMISSION");m.globalIlluminationFlags=MaterialGlobalIlluminationFlags.RealtimeEmissive;m.SetTexture("_EmissionMap",t);m.SetColor("_EmissionColor",new Color(.16f,.3f,.38f));EditorUtility.SetDirty(m);return m;
   }
   mFalls=Fall("Falling water sheet - streaks and Flint Ice003","WaterSheet_Streaks.png",.85f);mFallsCurtain=Fall("Fountain water curtain - streaks and Flint Ice003","WaterCurtain_Streaks.png",.75f);
  }

  // ---------- Building shell re-skin ----------
  // The recovered shell keeps its geometry and collision; render-only copies get world-aligned metre
  // UVs so brick courses, stone and grain run continuously across pieces, then take Flint finishes.
  static void ShellReskin()
  {
   var brick=ExtMat("Detroit facade brick - Flint Bricks002","Bricks002",new Color(.62f,.35f,.27f),.85f,.12f);brick.SetTextureScale("_BaseMap",new Vector2(1f,1.31f));
   var ledge=ExtMat("Ledgestone feature cladding - Flint Rock022","Rock022",new Color(.8f,.75f,.68f),.9f,.22f);ledge.SetTextureScale("_BaseMap",new Vector2(.5f,.5f));
   var metal=ExtSolid("Dark bronze anodised aluminium",new Color(.075f,.066f,.058f),.65f,.5f);
   var roof=ExtMat("Charcoal standing seam - Flint SheetMetal002","SheetMetal002",new Color(.17f,.18f,.19f),.6f,.42f);roof.SetFloat("_Metallic",.55f);roof.SetTextureScale("_BaseMap",new Vector2(.5f,.5f));
   Material Teak(string name,Texture2D tex,Vector2 tiling)
   {var m=ExtMat(name,null,new Color(.8f,.72f,.72f),.3f,.36f);m.SetTexture("_BaseMap",tex);m.SetTexture("_BumpMap",AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/_Project/DetroitInteriorPolish/Textures/Wood095/Wood095_1K-JPG_NormalGL.jpg"));m.EnableKeyword("_NORMALMAP");m.SetTextureScale("_BaseMap",tiling);EditorUtility.SetDirty(m);return m;}
   var teakH=Teak("Facade teak louvres - oak veneer",AssetDatabase.LoadAssetAtPath<Texture2D>(ModelRoot+"/Textures/SmokedOakVeneer_BaseColor.png"),new Vector2(1,2));
   var teakV=Teak("Facade teak fins - oak veneer vertical grain",Generated("OakVeneer_Vertical.png"),new Vector2(2,1));
   var map=new Dictionary<string,Material>{{"MI_Brick",brick},{"MI_Brick_Pattern_01",ledge},{"MI_Trim_Metal_Beams",metal},{"MI_Roof",roof}};
   int renderers=0,slots=0;
   foreach(var r in mansion.GetComponentsInChildren<MeshRenderer>(true))
   {
    var mats=r.sharedMaterials;bool hit=false;var b=r.bounds;bool tall=b.size.y>Mathf.Max(b.size.x,b.size.z);
    for(int i=0;i<mats.Length;i++){if(!mats[i])continue;string n=mats[i].name;
     if(map.TryGetValue(n,out var m)){mats[i]=m;hit=true;slots++;}else if(n=="MI_Trim_Wood"){mats[i]=tall?teakV:teakH;hit=true;slots++;}}
    if(!hit)continue;
    var f=r.GetComponent<MeshFilter>();if(!f||!f.sharedMesh||!f.sharedMesh.isReadable)continue;
    var src=f.sharedMesh;var t=r.transform;
    var mesh=ExtMesh($"Shell_{renderers:D3}_{System.Text.RegularExpressions.Regex.Replace(src.name,"[^A-Za-z0-9_]","_")}",()=>
    {
     var m=UnityEngine.Object.Instantiate(src);var v=m.vertices;var n=m.normals;var uv=new Vector2[v.Length];
     for(int i=0;i<v.Length;i++)
     {
      var p=t.TransformPoint(v[i]);var nn=n.Length>i?t.TransformDirection(n[i]):Vector3.up;var a=new Vector3(Mathf.Abs(nn.x),Mathf.Abs(nn.y),Mathf.Abs(nn.z));
      uv[i]=a.y>=a.x&&a.y>=a.z?new Vector2(p.x,p.z):a.x>=a.z?new Vector2(p.z,p.y):new Vector2(p.x,p.y);
     }
     m.uv=uv;return m;
    });
    f.sharedMesh=mesh;r.sharedMaterials=mats;renderers++;
   }
   extReport.notes.Add($"Building shell: {renderers} recovered pieces ({slots} material slots) re-skinned with Detroit brick, ledgestone feature cladding, dark-bronze anodised trims, teak fins/louvres and a charcoal standing-seam roof; collision meshes untouched.");
  }
  // Water textures flow and fire flickers at runtime (client-side visuals only).
  static void AnimateEstate()
  {
   int water=0,fire=0;
   foreach(var r in ext.GetComponentsInChildren<MeshRenderer>())
   {
    Vector2? flow=r.name switch{"Pool water"=>new Vector2(.012f,.02f),"Spillover spa — water"=>new Vector2(.03f,.025f),"Fountain water"=>new Vector2(.02f,.02f),
     "Grotto waterfall"=>new Vector2(0,-.9f),"Grotto side cascade"=>new Vector2(0,-1.1f),"Spillover spa — spill sheet"=>new Vector2(0,-.8f),"Fountain falling water"=>new Vector2(0,-.7f),_=>null};
    if(flow.HasValue){var a=r.gameObject.AddComponent<ProjectHollywood.Gameplay.EstateAmbientMotion>();a.kind=ProjectHollywood.Gameplay.EstateAmbientMotion.Kind.WaterFlow;a.flow=flow.Value;r.gameObject.isStatic=false;water++;continue;}
    if(r.name=="Fire flames"||r.name=="Fire bowl flames")
    {
     var a=r.gameObject.AddComponent<ProjectHollywood.Gameplay.EstateAmbientMotion>();a.kind=ProjectHollywood.Gameplay.EstateAmbientMotion.Kind.FireFlicker;r.gameObject.isStatic=false;
     a.lights=ext.GetComponentsInChildren<Light>().Where(l=>(l.name=="Fire table glow"||l.name=="Fire bowl glow")&&Vector3.Distance(l.transform.position,r.transform.position)<1.6f).ToArray();fire++;
    }
   }
   extReport.notes.Add($"Ambient motion: {water} flowing water surfaces and {fire} flickering fires (EstateAmbientMotion, visual only).");
  }
  // ---------- Retire the compound look (visuals only unless the piece is pure decoration) ----------
  static bool OnMansionLine(Bounds b)
  {
   var c=b.center;
   return Mathf.Abs(c.x-66)<.8f&&c.z>39.5f&&c.z<142.8f||Mathf.Abs(c.z-142)<.8f&&c.x>-44.8f&&c.x<66.8f||Mathf.Abs(c.x+44)<.8f&&c.z>71.5f&&c.z<142.8f;
  }
  static void RetireCompound()
  {
   var fence=new[]{"Chain link bay","Tall steel post","Anti-climb angled arm","Top security wire","Concrete plinth"};
   foreach(var r in UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude,FindObjectsSortMode.InstanceID))
   {
    if(!r.enabled||r.transform.IsChildOf(ext))continue;var b=r.bounds;var c=new Vector2(b.center.x,b.center.z);
    bool hide=fence.Contains(r.name)&&OnMansionLine(b)
     ||new[]{"Mansion east garden walk","Mansion rear walk","Mansion west garden walk","Mansion forecourt"}.Contains(r.name)
     ||(r.name=="DHB_Shrub_Overgrown"||r.name.StartsWith("Grass patch"))&&c.x>-46&&c.x<68&&c.y>50&&c.y<145
     ||(r.name=="Garden footpath"||r.name=="Alley trail approach 1")&&c.y>44;
    if(hide){r.enabled=false;extReport.hiddenRenderers++;}
   }
   // Pure decoration on the forecourt (no gameplay components): removed so the motor court reads cleanly.
   var forecourt=Rect.MinMaxRect(-36,43.5f,42,58);
   foreach(var t in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude,FindObjectsSortMode.InstanceID))
   {
    if(!new[]{"DHB_Table_Picnic","DHB_Garden_Raised","DHB_Planter_Flowers","DHB_HoseReel","Forecourt planter","DHB_Shrub_Yew_M"}.Contains(t.name))continue;
    if(!forecourt.Contains(new Vector2(t.position.x,t.position.z))||t.GetComponentInChildren<Unity.Netcode.NetworkObject>(true))continue;
    t.gameObject.SetActive(false);extReport.retiredObjects++;
   }
   extReport.notes.Add($"Retired the compound look: {extReport.hiddenRenderers} fence, walk and weed visuals hidden (their colliders kept), {extReport.retiredObjects} picnic/raised-bed/planter decorations removed from the forecourt.");
  }

  // ---------- Motor court ----------
  static void MotorCourt()
  {
   var g=Group(ext,"Motor court — brick pavers, limestone banding, fountain and entry piers");
   var paver=new UvRule(2f,2,0);var stone=new UvRule(1.6f,1,0);
   Pave(g,"Motor court brick pavers",Rect.MinMaxRect(-31.4f,44.6f,39.4f,57f),.022f,mPaver,paver);
   Pave(g,"Motor court limestone band",Rect.MinMaxRect(-32f,44f,40f,44.6f),.024f,mLimestone,stone);
   Pave(g,"Motor court limestone band",Rect.MinMaxRect(-32f,44.6f,-31.4f,57f),.024f,mLimestone,stone);
   Pave(g,"Motor court limestone band",Rect.MinMaxRect(39.4f,44.6f,40f,57f),.024f,mLimestone,stone);
   extReport.tiles+=g.childCount;
   var centre=new Vector3(-6,0,49.8f);
   Place(g,"Fountain limestone medallion",Lathe("Medallion",new[]{new Vector2(3.35f,.026f),new Vector2(2.4f,.026f)},64,stone),mLimestone,centre,0,false);
   var (body,water,falls)=Fountain(2.4f);
   Place(g,"Tiered limestone fountain",body,mLimestone,centre);Place(g,"Fountain water",water,mWater,centre,0,false);Place(g,"Fountain falling water",falls,mFallsCurtain,centre,0,false);
   Hull(g,"Fountain collision",centre+Vector3.up*.45f,new Vector3(5.0f,.9f,5.0f));
   foreach(var a in new[]{45f,225f}){var d=Quaternion.Euler(0,a,0)*Vector3.forward;ExtLight(g,"Fountain basin uplight",centre+d*1.6f+Vector3.up*.45f,new Color(.85f,.95f,1f),2.2f,5,(-d*.35f+Vector3.up),70);}
   // Two cars in the drive, repainted in deep clearcoats (cloned from the street's own SUV and sedan).
   foreach(var (model,pos,yaw,paint) in new[]{("DHB_Car_SUV",new Vector3(27.5f,0,50.6f),90f,ExtSolid("Gloss black clearcoat",new Color(.012f,.012f,.014f),.55f,.93f)),("DHB_Car_Sedan",new Vector3(-21.5f,0,50.3f),270f,ExtSolid("Burgundy clearcoat",new Color(.2f,.018f,.03f),.5f,.9f))})
   {
    var src=UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude,FindObjectsSortMode.InstanceID).FirstOrDefault(t=>t.name==model&&!t.IsChildOf(ext));if(!src){extReport.notes.Add("Missing car template "+model);continue;}
    var car=UnityEngine.Object.Instantiate(src.gameObject,g);car.name=model+" (estate)";car.transform.SetPositionAndRotation(pos,Quaternion.Euler(0,yaw,0));
    foreach(var r in car.GetComponentsInChildren<MeshRenderer>()){var mats=r.sharedMaterials;for(int i=0;i<mats.Length;i++)if(mats[i]&&mats[i].name.StartsWith("CarPaint"))mats[i]=paint;r.sharedMaterials=mats;}
   }
   // Entry piers frame the corners and the walk from the street, each with a lantern.
   foreach(var x in new[]{-31.7f,-3.0f,3.0f,39.7f})
   {
    var p=new Vector3(x,0,44.35f);Place(g,"Entry pier with lantern",Pier(2.6f,true),new[]{mBrick,mLimestone,mIron,mGlowWarm},p);Hull(g,"Entry pier collision",p+Vector3.up*1.3f,new Vector3(.86f,2.6f,.86f));
    ExtLight(g,"Entry pier lantern",p+Vector3.up*2.95f,Warm2700,1.4f,6);extReport.piers++;
   }
  }
  // Foundation hedges, door topiaries and wall-washing uplights found by probing the actual facade.
  static void FacadeLighting()
  {
   var g=Group(ext,"Facade — foundation planting and architectural uplighting");
   var doors=UnityEngine.Object.FindObjectsByType<DoorInteractable>(FindObjectsInactive.Include,FindObjectsSortMode.InstanceID).Select(d=>d.transform.position).ToArray();
   bool NearDoor(Vector3 p)=>doors.Any(d=>Vector2.Distance(new Vector2(d.x,d.z),new Vector2(p.x,p.z))<2.6f);
   (bool ok,Vector3 point,Vector3 normal) Probe(Vector3 from,Vector3 dir,float max)
   {
    if(!Physics.Raycast(from,dir,out var hit,max,~0,QueryTriggerInteraction.Ignore))return(false,default,default);
    bool isMansion=hit.collider.transform.IsChildOf(mansion)&&!hit.collider.GetComponentInParent<DoorInteractable>();return(isMansion,hit.point,hit.normal);
   }
   int uplights=0,hedges=0;var hedgeMesh=new Dictionary<float,Mesh>();
   void Side(string label,Func<float,Vector3> start,Vector3 dir,float from,float to,bool planting)
   {
    var run=new List<Vector3>();float lastLight=-99;int fixtures=0;
    void Flush()
    {
     if(planting&&run.Count>=4)
     {
      var a=run.First();var b=run.Last();float len=Vector3.Distance(a,b)+.5f;if(len>=1.8f)
      {
       var mid=(a+b)/2-dir*.85f;mid.y=0;float yaw=Mathf.Atan2(dir.x,dir.z)*Mathf.Rad2Deg;
       Place(g,label+" clipped boxwood",HedgeMesh(new Vector3(len,.85f,.8f),hedges),new[]{mHedge,LeafMaterial()},mid,yaw);hedges++;
      }
     }
     run.Clear();
    }
    for(float s=from;s<=to;s+=.5f)
    {
     var p=Probe(start(s),dir,18);
     if(!p.ok||NearDoor(p.point)||run.Count>0&&Mathf.Abs(Vector3.Dot(p.point-run.Last(),dir))>.3f){Flush();if(!p.ok||NearDoor(p.point))continue;}
     run.Add(p.point);
     if(s-lastLight>=7f)
     {
      // Every fixture glows; only every other one (south front) or every third (sides) carries a real light.
      lastLight=s;var foot=p.point-dir*.32f;foot.y=0;Place(g,label+" uplight fixture",Uplight(),new[]{mIron,mGlowWarm},foot,0,false);
      if(fixtures++%(planting?2:3)==0){ExtLight(g,label+" facade wash",foot+Vector3.up*.12f,Warm2700,3.0f,9f,(Vector3.up*4+dir).normalized,52);uplights++;}
     }
    }
    Flush();
   }
   Side("South facade",s=>new Vector3(s,1.0f,44.7f),Vector3.forward,-31f,39f,true);
   Side("East facade",s=>new Vector3(45.6f,1.0f,s),Vector3.left,58f,130f,false);
   Side("West facade",s=>new Vector3(-35.6f,1.0f,s),Vector3.right,58f,130f,false);
   Side("Rear facade",s=>new Vector3(s,1.0f,132.6f),Vector3.back,-31f,38f,false);
   // Topiary in graphite planters flanking each ground-floor door on the south front.
   foreach(var d in doors.Where(d=>d.z<60&&d.z>54&&d.y<1.5f))
    foreach(float side in new[]{-1.9f,1.9f})
    {
     var p=new Vector3(d.x+side,0,d.z-1.3f);if(Physics.CheckBox(p+Vector3.up*.6f,new Vector3(.45f,.5f,.45f),Quaternion.identity,~0,QueryTriggerInteraction.Ignore))continue;
     Place(g,"Door topiary planter",CubePlanter(.9f,.85f,false),new[]{mGraphite,mSoil},p);Place(g,"Door topiary ball",TopiaryBall(.45f,hedges++),new[]{mHedge,LeafMaterial()},p+Vector3.up*1.25f);
     Hull(g,"Door planter collision",p+Vector3.up*.43f,new Vector3(.9f,.86f,.9f));
    }
   extReport.uplights+=uplights;extReport.hedges+=hedges;extReport.notes.Add($"Facade: {hedges} foundation hedges/topiaries and {uplights} wall-wash uplights placed by probing the real facade and skipping doors.");
  }

  // ---------- Pool resort ----------
  static void PoolResort()
  {
   var g=Group(ext,"Pool resort — travertine deck, pool, spillover spa, loungers and fire lounge");
   var trav=new UvRule(3.6f,1,0);
   foreach(var r in new[]{Rect.MinMaxRect(50f,70.5f,65.6f,83.5f),Rect.MinMaxRect(50f,108.5f,65.6f,123.5f),Rect.MinMaxRect(50f,83.5f,53.1f,108.5f),Rect.MinMaxRect(62.1f,83.5f,65.6f,108.5f)})Pave(g,"Travertine pool deck",r,.022f,mTravertine,trav);
   Pave(g,"Limestone garden walk",Rect.MinMaxRect(46f,44f,50f,133f),.014f,mWalk,new UvRule(2.4f,1,0));
   foreach(var r in new[]{Rect.MinMaxRect(53.1f,83.5f,62.1f,84.03f),Rect.MinMaxRect(53.1f,107.97f,62.1f,108.5f),Rect.MinMaxRect(53.1f,84.03f,53.63f,107.97f),Rect.MinMaxRect(61.57f,84.03f,62.1f,107.97f)})
   {var b=new MeshBuild();Box(b,new Vector3(r.width,.07f,r.height),Vector3.zero,.025f,new UvRule(1.6f,1,1));Place(g,"Limestone bullnose coping",ExtMesh($"Coping_{r.width:F2}_{r.height:F2}",()=>b.ToMesh()),mLimestone,new Vector3(r.center.x,.01f,r.center.y),0,false);}
   extReport.tiles+=g.childCount;
   var pc=new Vector3((PX0+PX1)/2,0,(PZ0+PZ1)/2);
   // Continuous LED reveal tucked under the coping overhang, just above the waterline.
   foreach(var (c,size) in new[]{(new Vector3(pc.x,-.035f,PZ0+.012f),new Vector3(PX1-PX0-.04f,.018f,.012f)),(new Vector3(PX0+.012f,-.035f,(PZ0+103f)/2),new Vector3(.012f,.018f,103f-PZ0-.04f)),(new Vector3(PX1-.012f,-.035f,(PZ0+103f)/2),new Vector3(.012f,.018f,103f-PZ0-.04f))})
   {var b=new MeshBuild();Box(b,size,Vector3.zero,.004f,new UvRule(1,1,0),null,1);Place(g,"Pool LED coping reveal",ExtMesh($"Led_{size.x:F2}_{size.z:F2}",()=>b.ToMesh()),mGlowPool,c,0,false);}
   Place(g,"Pool shell — mosaic and waterline",PoolShell(PX1-PX0,PZ1-PZ0,1.1f,1.9f,pc),new[]{mWaterline,mPoolTile},pc,0,false);
   Place(g,"Pool water",WaterPlane("Pool",PX1-PX0,PZ1-PZ0,pc),mWater,pc+Vector3.up*-.07f,0,false);
   Hull(g,"Pool collision",pc+Vector3.up*.5f,new Vector3(PX1-PX0,1.2f,PZ1-PZ0));
   foreach(var p in new[]{new Vector3(55f,-.55f,90),new Vector3(60.2f,-.55f,90),new Vector3(55f,-.75f,101),new Vector3(60.2f,-.75f,101)})ExtLight(g,"Pool underwater light",p,PoolCyan,2.4f,6.5f);
   // Spillover spa at the shallow end.
   var spaC=new Vector3(SpaX,0,SpaZ);var (body,shell,spaWater,spill)=Spa(SpaR,.47f);
   Place(g,"Spillover spa — limestone drum",body,mLimestone,spaC);Place(g,"Spillover spa — tiled shell",shell,mPoolTile,spaC,0,false);
   Place(g,"Spillover spa — water",spaWater,mWater,spaC,0,false);Place(g,"Spillover spa — spill sheet",spill,mFalls,spaC,0,false);
   Hull(g,"Spa collision",spaC+Vector3.up*.3f,new Vector3(SpaR*2,.62f,SpaR*2));ExtLight(g,"Spa underwater light",spaC+Vector3.up*.05f,PoolCyan,1.6f,3.5f);
   // Loungers and umbrellas along both long sides.
   foreach(var (x,yaw) in new[]{(51.55f,0f),(63.6f,180f)})
   {
    foreach(float z in new[]{88f,91f,94f,97f})
    {
     var p=new Vector3(x,.022f,z);Place(g,"Teak chaise longue",Lounger(),new[]{mTeak,mCushion},p,yaw);Hull(g,"Chaise collision",p+Vector3.up*.3f,new Vector3(2.0f,.6f,.74f),yaw);
    }
    foreach(float z in new[]{89.5f,95.5f}){var p=new Vector3(x<57?50.55f:64.95f,.022f,z);Place(g,"Market umbrella",Umbrella(),new[]{mLimestone,mIron,mCushion},p);Hull(g,"Umbrella pole collision",p+Vector3.up*1.2f,new Vector3(.3f,2.4f,.3f));}
   }
   // Palms in limestone planters at the deck corners.
   foreach(var p in new[]{new Vector3(51.4f,0,80.6f),new Vector3(63.8f,0,80.6f),new Vector3(51.6f,0,101.6f),new Vector3(63.6f,0,101.6f)})
   {
    Place(g,"Palm planter",CubePlanter(1.5f,.55f,true),new[]{mLimestone,mSoil},p);Hull(g,"Palm planter collision",p+Vector3.up*.28f,new Vector3(1.5f,.56f,1.5f));
    Veg("SM_Veg_PalmTree_03",g,p+Vector3.up*.53f,7.6f,0,UnityEngine.Random.Range(0,360f));ExtLight(g,"Palm uplight",p+new Vector3(0,.7f,0),Warm3000,1.8f,8,Vector3.up,35);
   }
   // Fire lounge under a black-steel pergola.
   var fl=new Vector3(SpaX,.022f,75.4f);
   Place(g,"Black steel pergola with oak slats",Pergola(9.6f,6.6f,2.85f),new[]{mIron,mTeak},fl,0,false);
   foreach(float x in new[]{-4.8f,4.8f})foreach(float z in new[]{-3.3f,3.3f})Hull(g,"Pergola post collision",fl+new Vector3(x,1.42f,z),new Vector3(.16f,2.85f,.16f));
   var (fb,bed,flames)=FireTable(2.4f,1.0f);var ft=fl+new Vector3(0,0,.2f);
   Place(g,"Linear fire table",fb,mGranite,ft);Place(g,"Fire glass bed",bed,mFireBed,ft,0,false);Place(g,"Fire flames",flames,mFlame,ft,0,false);Hull(g,"Fire table collision",ft+Vector3.up*.2f,new Vector3(2.4f,.4f,1.0f));
   ExtLight(g,"Fire table glow",ft+Vector3.up*.75f,new Color(1f,.55f,.22f),2.4f,6.5f);
   foreach(var (pos,len,yaw) in new[]{(fl+new Vector3(0,0,-2.1f),3.2f,0f),(fl+new Vector3(-3.0f,0,.5f),2.6f,90f),(fl+new Vector3(3.0f,0,.5f),2.6f,-90f)})
   {Place(g,"Teak outdoor sofa",OutdoorSofa(len),new[]{mTeak,mCushion,mAccent},pos,yaw);Hull(g,"Sofa collision",pos+Vector3.up*.4f,new Vector3(len,.8f,.92f),yaw);}
   foreach(float x in new[]{-2.4f,2.4f})ExtLight(g,"Pergola downlight",fl+new Vector3(x,2.7f,0),Warm3000,1.5f,4.5f,Vector3.down,110);
   extReport.notes.Add("Pool resort: 8 x 24 m mosaic pool (1.1-1.9 m) with glass waterline, raised spillover spa, 8 teak chaises, 4 umbrellas, 4 palms, fire table with three sofas under a steel-and-oak pergola.");
  }
  // ---------- Fire bowls, outdoor bar and the address monument ----------
  static void ResortExtras()
  {
   var g=Group(ext,"Resort extras — fire bowls, outdoor bar and grill, address monument");
   var copper=ExtSolid("Aged copper",new Color(.42f,.24f,.15f),.8f,.45f);var steel=ExtSolid("Brushed stainless",new Color(.62f,.63f,.64f),.9f,.55f);
   var stone=new UvRule(1.2f,1,0);
   var bowl=Lathe("FireBowl",new[]{new Vector2(.16f,0),new Vector2(.5f,.16f),new Vector2(.58f,.26f),new Vector2(.58f,.26f),new Vector2(.52f,.27f),new Vector2(.52f,.27f),new Vector2(.15f,.12f),new Vector2(0,.11f)},48,new UvRule(1,1,0));
   // Ring of soft flame cards over a dark fire-glass bed sunk in the bowl.
   var bowlFlames=ExtMesh("BowlFlames_v3",()=>
   {
    // Ten single flame cards: an outer ring facing around the bowl and a taller inner trio.
    var b=new MeshBuild();var rnd=new System.Random(23);
    for(int i=0;i<10;i++)
    {
     bool inner=i>=7;float a=inner?(i-7)*2.1f+.4f:i*Mathf.PI*2/7;float rad=inner?.06f:.2f;
     float h=(inner?.5f:.32f)+(float)rnd.NextDouble()*.18f,w=(inner?.24f:.18f)+(float)rnd.NextDouble()*.05f;
     var c=new Vector3(Mathf.Cos(a)*rad,.22f,Mathf.Sin(a)*rad);var q=Quaternion.Euler(0,-a*Mathf.Rad2Deg+(inner?40:90),0);var n=q*Vector3.forward;int s0=b.v.Count;
     b.Add(c+q*new Vector3(-w/2,0,0),n,new Vector2(0,0));b.Add(c+q*new Vector3(w/2,0,0),n,new Vector2(1,0));b.Add(c+q*new Vector3(w/2,h,0),n,new Vector2(1,1));b.Add(c+q*new Vector3(-w/2,h,0),n,new Vector2(0,1));b.Quad(s0,s0+1,s0+2,s0+3);
    }
    return b.ToMesh();
   });
   var glassBed=Lathe("BowlGlassBed",new[]{new Vector2(.5f,.22f),new Vector2(.3f,.25f),new Vector2(0,.26f)},32,new UvRule(.5f,1,0));
   foreach(var p in new[]{new Vector3(52.0f,.022f,85.6f),new Vector3(63.2f,.022f,85.6f)})
   {
    // Turned limestone column: base torus, tapered shaft, capital, flat top that the bowl sits on.
    var column=Lathe("FirePedestal_v2",new[]{new Vector2(.29f,0),new Vector2(.29f,.05f),new Vector2(.29f,.05f),new Vector2(.27f,.075f),new Vector2(.25f,.1f),new Vector2(.25f,.1f),new Vector2(.21f,.13f),new Vector2(.185f,.72f),new Vector2(.205f,.76f),new Vector2(.205f,.76f),new Vector2(.26f,.8f),new Vector2(.3f,.84f),new Vector2(.3f,.88f),new Vector2(.3f,.88f),new Vector2(0,.88f)},48,stone);
    Place(g,"Fire bowl limestone pedestal",column,mLimestone,p);Place(g,"Copper fire bowl",bowl,copper,p+Vector3.up*.88f);
    Place(g,"Fire bowl glass bed",glassBed,mFireBed,p+Vector3.up*.88f,0,false);Place(g,"Fire bowl flames",bowlFlames,mFlame,p+Vector3.up*.88f,30,false);Hull(g,"Fire bowl collision",p+Vector3.up*.6f,new Vector3(.62f,1.2f,.62f));
    ExtLight(g,"Fire bowl glow",p+Vector3.up*1.5f,new Color(1f,.55f,.22f),1.8f,5.5f);
   }
   // Outdoor bar and grill on the lawn between the east facade and the pool walk.
   var bar=new Vector3(43.6f,0,78f);
   if(!Physics.CheckBox(bar+Vector3.up*1.2f,new Vector3(1.0f,1.0f,2.4f),Quaternion.identity,~0,QueryTriggerInteraction.Ignore))
   {
    var body=new MeshBuild();var top=new MeshBuild();var grill=new MeshBuild();
    Box(body,new Vector3(3.6f,.88f,.86f),new Vector3(0,.44f,-.12f),.012f,new UvRule(1,2,1));Box(top,new Vector3(3.76f,.05f,1.24f),new Vector3(0,.905f,0),.015f,new UvRule(1.2f,1,1));
    Box(grill,new Vector3(.82f,.08f,.56f),new Vector3(-.8f,.97f,-.18f),.012f,new UvRule(1,1,0));Box(grill,new Vector3(.82f,.42f,.06f),new Vector3(-.8f,1.18f,-.44f),.012f,new UvRule(1,1,0),Quaternion.Euler(-20,0,0));
    Place(g,"Outdoor bar and grill island",Combine(body,top,grill),new[]{mTeak,mGranite,steel},bar,90);Hull(g,"Bar island collision",bar+Vector3.up*.5f,new Vector3(3.76f,1.0f,1.24f),90);
    var stool=Lathe("BarStool",new[]{new Vector2(.22f,0),new Vector2(.22f,.03f),new Vector2(.04f,.05f),new Vector2(.03f,.66f),new Vector2(.2f,.68f),new Vector2(.21f,.74f),new Vector2(0,.76f)},24,new UvRule(1,1,0));
    foreach(float dz in new[]{-1.2f,-.4f,.4f,1.2f}){var sp=bar+new Vector3(.95f,0,dz);Place(g,"Bar stool",stool,mIron,sp);Hull(g,"Bar stool collision",sp+Vector3.up*.38f,new Vector3(.44f,.76f,.44f));}
    Place(g,"Bar pergola",Pergola(3.4f,4.6f,2.8f),new[]{mIron,mTeak},bar+new Vector3(.2f,0,0),0,false);
    foreach(float x in new[]{-1.7f,1.7f})foreach(float z in new[]{-2.3f,2.3f})Hull(g,"Bar pergola post collision",bar+new Vector3(.2f+x,1.4f,z),new Vector3(.16f,2.8f,.16f));
    foreach(float dz in new[]{-1f,1f})ExtLight(g,"Bar pendant wash",bar+new Vector3(0,2.6f,dz),Warm3000,1.4f,4.2f,Vector3.down,100);
    extReport.notes.Add("Outdoor bar: teak-clad island with black granite counter, built-in grill, four stools under its own steel-and-oak pergola.");
   }
   else extReport.notes.Add("Outdoor bar skipped: the lawn beside the east facade was not clear.");
   // Address monument at the motor court entry: black granite on a limestone plinth with brass lettering.
   var mon=new Vector3(-16f,0,44.95f);var mb=new MeshBuild();var ms=new MeshBuild();
   Box(ms,new Vector3(3.6f,.25f,.62f),new Vector3(0,.125f,0),.02f,stone);Box(mb,new Vector3(3.3f,1.0f,.36f),new Vector3(0,.75f,0),.02f,new UvRule(1.2f,1,1));
   Place(g,"Address monument",Combine(ms,mb),new[]{mLimestone,mGranite},mon);Hull(g,"Monument collision",mon+Vector3.up*.62f,new Vector3(3.6f,1.25f,.62f));
   var font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");var sign=ExtMat("Brass monument lettering",null,Color.white,0,.5f);
   sign.shader=Shader.Find("ProjectHollywood/World sign text");sign.mainTexture=font.material.mainTexture;sign.color=Color.white;EditorUtility.SetDirty(sign);
   foreach(var (text,y,size) in new[]{("THE MANSION",.86f,.034f),("EIGHT MILE ESTATE",.52f,.016f)})
   {
    var t=new GameObject("Monument lettering: "+text);t.transform.SetParent(g,false);t.transform.position=mon+new Vector3(0,y,-.185f);
    var tm=t.AddComponent<TextMesh>();tm.text=text;tm.font=font;tm.fontSize=96;tm.characterSize=size;tm.anchor=TextAnchor.MiddleCenter;tm.alignment=TextAlignment.Center;tm.color=new Color(.86f,.7f,.42f);
    var tr=t.GetComponent<MeshRenderer>();tr.sharedMaterial=sign;tr.shadowCastingMode=ShadowCastingMode.Off;t.isStatic=true;
   }
   foreach(float x in new[]{-1.1f,1.1f}){var lp=mon+new Vector3(x,0,-.9f);Place(g,"Monument uplight fixture",Uplight(),new[]{mIron,mGlowWarm},lp,0,false);ExtLight(g,"Monument wash",lp+Vector3.up*.1f,Warm2700,1.6f,4,(Vector3.up*2+Vector3.forward).normalized,50);}
  }
  // ---------- Grotto ----------
  static void Grotto()
  {
   var g=Group(ext,"Grotto — rock arch, cave and waterfall over the deep end");
   var rocks=new List<(Vector3 c,Vector3 s,int seed)>
   {
    (new Vector3(52.9f,.9f,104.6f),new Vector3(3.2f,2.3f,3.0f),1),(new Vector3(53.3f,2.5f,105.3f),new Vector3(2.8f,2.0f,2.7f),2),(new Vector3(52.6f,.9f,108.9f),new Vector3(3.4f,2.5f,3.8f),3),
    (new Vector3(53.0f,2.9f,109.4f),new Vector3(2.9f,2.2f,3.1f),4),(new Vector3(53.7f,4.1f,107.1f),new Vector3(2.5f,1.6f,2.6f),5),(new Vector3(54.8f,.15f,103.2f),new Vector3(1.4f,.8f,1.2f),6),
    (new Vector3(57.6f,3.65f,104.0f),new Vector3(4.8f,1.5f,2.4f),7),(new Vector3(56.0f,4.35f,105.5f),new Vector3(3.0f,1.6f,3.0f),8),(new Vector3(59.2f,4.4f,105.8f),new Vector3(3.0f,1.5f,3.0f),9),
    (new Vector3(57.6f,5.0f,107.6f),new Vector3(4.0f,1.6f,3.6f),10),(new Vector3(57.6f,1.5f,110.9f),new Vector3(6.2f,3.4f,2.6f),11),(new Vector3(57.6f,3.6f,111.2f),new Vector3(5.0f,2.4f,2.6f),12),
    (new Vector3(57.6f,5.55f,109.6f),new Vector3(3.2f,1.3f,3.0f),13),(new Vector3(54.6f,4.7f,110.6f),new Vector3(2.4f,1.4f,2.4f),14),(new Vector3(60.6f,4.7f,110.8f),new Vector3(2.4f,1.4f,2.4f),15),
    (new Vector3(55.2f,.4f,112.9f),new Vector3(2.4f,1.3f,1.8f),16),(new Vector3(60.0f,.35f,113.0f),new Vector3(2.6f,1.2f,1.8f),17)
   };
   foreach(var r in rocks.ToArray().Where(r=>r.seed<=6))rocks.Add((new Vector3(2*SpaX-r.c.x,r.c.y,r.c.z+(r.seed%2==0?.2f:-.15f)),new Vector3(r.s.z,r.s.y,r.s.x),r.seed+20));
   foreach(var (c,s,seed) in rocks){var go=Place(g,"Grotto boulder",Boulder(seed,s),seed%3==0?mRock2:mRock,c,seed*37%360);}
   Hull(g,"Grotto west mass collision",new Vector3(53.25f,2.5f,107.6f),new Vector3(4.1f,5,10.4f));Hull(g,"Grotto east mass collision",new Vector3(61.95f,2.5f,107.6f),new Vector3(4.1f,5,10.4f));
   Hull(g,"Grotto back collision",new Vector3(57.6f,2.5f,111.4f),new Vector3(4.6f,5,2.8f));
   Place(g,"Grotto waterfall",FallSheet(3.4f,3.1f,-.07f,.4f),mFalls,new Vector3(57.6f,0,103.05f),180,false);
   Place(g,"Grotto side cascade",FallSheet(.9f,2.1f,-.07f,.25f),mFalls,new Vector3(61.0f,0,103.4f),200,false);
   ExtLight(g,"Grotto cave amber glow",new Vector3(57.6f,1.2f,106.6f),new Color(1f,.62f,.32f),2.6f,5.5f);
   ExtLight(g,"Waterfall backlight",new Vector3(57.6f,.35f,104.1f),PoolCyan,2.2f,4.5f);
   ExtLight(g,"Grotto face wash",new Vector3(57.6f,.6f,99.5f),Warm3000,2.0f,9,(Vector3.forward*2+Vector3.up).normalized,55);
   foreach(var (p,h) in new[]{(new Vector3(52.8f,4.55f,108.6f),1.8f),(new Vector3(62.4f,4.55f,108.4f),1.8f),(new Vector3(57.6f,5.65f,108.4f),2.2f)})Veg("SM_Veg_Plant_Palm_02_b",g,p,h,1.6f,UnityEngine.Random.Range(0,360f));
   foreach(var p in new[]{new Vector3(54.3f,3.3f,104.4f),new Vector3(60.9f,3.3f,104.6f),new Vector3(53.0f,3.9f,110.6f),new Vector3(62.2f,3.9f,110.4f)})Veg("SM_Veg_Plant_Fern_01",g,p,.8f,1.4f,UnityEngine.Random.Range(0,360f));
   extReport.notes.Add($"Grotto: {rocks.Count} sculpted boulders form an arch and cave over the deep end with a 3.4 m waterfall, side cascade, amber cave glow and planting on top.");
  }
  // ---------- Estate wall ----------
  static void EstateWall()
  {
   var g=Group(ext,"Estate wall — brick piers, limestone coping and iron railings");
   foreach(var (a,b) in new[]{(new Vector2(66,40),new Vector2(66,142)),(new Vector2(66,142),new Vector2(-44,142)),(new Vector2(-44,142),new Vector2(-44,72))})
   {
    float len=Vector2.Distance(a,b);int n=Mathf.CeilToInt(len/6);float bay=len/n;var dir=(b-a).normalized;float yaw=-Mathf.Atan2(dir.y,dir.x)*Mathf.Rad2Deg;
    var inward=new Vector3(-dir.y,0,dir.x);if(Vector3.Dot(inward,new Vector3(10,0,92)-new Vector3(a.x,0,a.y))<0)inward=-inward;
    for(int i=0;i<=n;i++)
    {
     var p2=a+dir*bay*i;var p=new Vector3(p2.x,0,p2.y);bool lantern=i%2==0;
     Place(g,"Estate wall pier",Pier(2.75f,lantern),new[]{mBrick,mLimestone,mIron,mGlowWarm},p,yaw);extReport.piers++;
     if(lantern&&i%6==0)ExtLight(g,"Estate wall lantern",p+Vector3.up*3.1f+inward*.35f,Warm2700,1.1f,6);
     if(i<n){var m=a+dir*bay*(i+.5f);Place(g,"Estate wall bay",WallBay(bay-.72f),new[]{mBrick,mLimestone,mIron},new Vector3(m.x,0,m.y),yaw);extReport.wallBays++;}
    }
   }
   extReport.notes.Add($"Estate wall: {extReport.wallBays} brick-and-iron bays replace the chain-link compound fence visuals on the mansion's three sides; the fence's continuous collision is unchanged.");
  }
  // ---------- Gardens ----------
  static void Gardens()
  {
   var g=Group(ext,"Gardens — limestone walks, cypress screens and lighting");
   Pave(g,"Limestone garden walk",Rect.MinMaxRect(-40f,56f,-36f,137f),.014f,mWalk,new UvRule(2.4f,1,0));
   Pave(g,"Limestone garden walk",Rect.MinMaxRect(-36f,133f,50f,137f),.014f,mWalk,new UvRule(2.4f,1,0));
   extReport.tiles+=g.childCount;
   var rnd=new System.Random(11);int count=0;
   void Cypress(Vector3 p)
   {
    if(Physics.CheckCapsule(p+Vector3.up*.5f,p+Vector3.up*2,.5f,~0,QueryTriggerInteraction.Ignore))return;
    // No trunk collision: the screens hug the estate wall, and extra sources there tipped the collision
    // navmesh's region split so the upstairs spa bathroom lost its connection (verified by bisection).
    Veg("SM_Veg_Tree_Cypress",g,p,6.2f+(float)rnd.NextDouble()*1.2f,1.0f,(float)rnd.NextDouble()*360);count++;
    if(count%2==0){Place(g,"Cypress uplight fixture",Uplight(),new[]{mIron,mGlowWarm},p+new Vector3(0,0,0)+Vector3.back*.0f,0,false);}
    if(count%6==0)ExtLight(g,"Cypress uplight",p+Vector3.up*.15f,Warm3000,1.6f,8,Vector3.up,30);
   }
   for(float z=46;z<=139;z+=4.6f)if(Mathf.Abs(z-89.5f)>1.8f&&Mathf.Abs(z-95.5f)>1.8f)Cypress(new Vector3(65.25f,0,z));
   for(float x=-41;x<=63;x+=4.6f)Cypress(new Vector3(x,0,140.9f));
   for(float z=75;z<=137;z+=4.6f)Cypress(new Vector3(-42.85f,0,z));
   // Low path bollards along the walks.
   int b=0;
   foreach(var p in Enumerable.Range(0,11).Select(i=>new Vector3(45.75f,0,52+i*8)).Concat(Enumerable.Range(0,10).Select(i=>new Vector3(-36f+i*8.6f,0,132.75f))).Concat(Enumerable.Range(0,9).Select(i=>new Vector3(-35.75f,0,62+i*8.5f))))
   {
    if(Physics.CheckBox(p+Vector3.up*.4f,new Vector3(.12f,.35f,.12f),Quaternion.identity,~0,QueryTriggerInteraction.Ignore))continue;
    Place(g,"Path bollard",Bollard(),new[]{mIron,mGlowWarm},p,0,false);if(b++%3==0)ExtLight(g,"Path bollard light",p+Vector3.up*.6f,Warm2700,.7f,3.6f);
   }
   extReport.plants+=count;extReport.notes.Add($"Gardens: {count} Italian cypress in screening rows along the estate wall, limestone walks and {b} path bollards.");
  }
  // The expansion's sodium street lamps inside the grounds become carriage lanterns (poles keep their collision).
  static void GardenLamps()
  {
   var g=Group(ext,"Carriage lanterns replacing garden street lamps");int n=0;
   foreach(var lamp in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude,FindObjectsSortMode.InstanceID).Where(t=>t.name=="Street lamp"&&t.parent&&t.parent.name.StartsWith("Exterior lamps")).ToArray())
   {
    var p=lamp.position;bool grounds=p.z>44.5f&&p.z<142&&p.x>-44&&p.x<66;if(!grounds)continue;
    foreach(var r in lamp.GetComponentsInChildren<MeshRenderer>())r.enabled=false;
    foreach(var l in lamp.GetComponentsInChildren<Light>()){l.color=Warm2700;l.intensity=Mathf.Min(l.intensity,2.2f);l.transform.position=new Vector3(p.x,3.25f,p.z);}
    Place(g,"Carriage lantern post",LanternPost(2.9f),new[]{mIron,mGlowWarm},new Vector3(p.x,0,p.z));n++;
   }
   extReport.notes.Add($"{n} garden street lamps re-dressed as black carriage lanterns with 2700 K light.");
  }
  // The woodland ground is both render and collision: only a render copy loses the cells over the pool.
  static void CutGroundUnderPool()
  {
   var ground=GameObject.Find(ExpansionSite.PerimeterRoot+"/Rolling forest ground with dirt loop");if(!ground){extReport.failures.Add("Ground missing");return;}
   var f=ground.GetComponent<MeshFilter>();var src=f.sharedMesh;var hole=Rect.MinMaxRect(PX0-.05f,PZ0-.05f,PX1+.05f,PZ1+.05f);int cut=0;
   var mesh=ExtMesh("Ground_PoolCut",()=>
   {
    var m=UnityEngine.Object.Instantiate(src);var v=m.vertices;
    for(int s=0;s<m.subMeshCount;s++)
    {
     var t=m.GetTriangles(s);var keep=new List<int>(t.Length);
     for(int i=0;i<t.Length;i+=3)
     {
      float x0=Mathf.Min(v[t[i]].x,Mathf.Min(v[t[i+1]].x,v[t[i+2]].x)),x1=Mathf.Max(v[t[i]].x,Mathf.Max(v[t[i+1]].x,v[t[i+2]].x));
      float z0=Mathf.Min(v[t[i]].z,Mathf.Min(v[t[i+1]].z,v[t[i+2]].z)),z1=Mathf.Max(v[t[i]].z,Mathf.Max(v[t[i+1]].z,v[t[i+2]].z));
      if(Rect.MinMaxRect(x0,z0,x1,z1).Overlaps(hole)){cut++;continue;}keep.Add(t[i]);keep.Add(t[i+1]);keep.Add(t[i+2]);
     }
     m.SetTriangles(keep,s);
    }
    return m;
   });
   f.sharedMesh=mesh;extReport.groundTrianglesCut=cut;
  }
  static void ExteriorNavigation()
  {
   ExpansionBuilder.BakePlayerNavigation();
   OpenMaster();var data=ProjectHollywood.Player.BotNavigationWorld.BuildCollisionData();var reg=NavMesh.AddNavMeshData(data);
   try
   {
    var stops=new[]{("forecourt",new Vector3(10,0,50)),("east garden walk",new Vector3(48,0,96)),("pool deck east",new Vector3(64.6f,0,100)),("fire lounge",new Vector3(57.6f,0,71.6f)),("rear walk",new Vector3(0,0,135)),("west walk",new Vector3(-38,0,100)),("garden link",new Vector3(62,0,40))};
    for(int i=0;i<stops.Length;i++)for(int j=i+1;j<stops.Length;j++)
    {
     if(!NavMesh.SamplePosition(stops[i].Item2,out var a,1.5f,NavMesh.AllAreas)||!NavMesh.SamplePosition(stops[j].Item2,out var b,1.5f,NavMesh.AllAreas)){extReport.failures.Add($"Not navigable: {stops[i].Item1} or {stops[j].Item1}");continue;}
     var path=new NavMeshPath();if(!NavMesh.CalculatePath(a.position,b.position,NavMesh.AllAreas,path)||path.status!=NavMeshPathStatus.PathComplete)extReport.failures.Add($"No complete path {stops[i].Item1} -> {stops[j].Item1}");
    }
   }
   finally{NavMesh.RemoveNavMeshData(reg);}
   extReport.notes.Add("Player navigation rebaked from collision; all pairs of forecourt, garden walks, pool deck, fire lounge, rear walk and garden link connect.");
  }

  // ---------- Original estate vegetation (palms, cypress, ferns) from Mansion.unity ----------
  static Transform vegHolder;static readonly Dictionary<string,GameObject> vegTemplates=new Dictionary<string,GameObject>();
  static void LoadVegetation()
  {
   vegTemplates.Clear();vegHolder=new GameObject("Vegetation templates").transform;vegHolder.gameObject.SetActive(false);
   var source=EditorSceneManager.OpenScene("Assets/_Project/Scenes/Mansion.unity",OpenSceneMode.Additive);
   try
   {
    var env=source.GetRootGameObjects().First(go=>go.name=="Original_Mansion_Environment").transform;
    foreach(var key in new[]{"SM_Veg_Tree_Cypress","SM_Veg_PalmTree_03","SM_Veg_Plant_Palm_02_b","SM_Veg_Plant_Fern_01"})
    {
     var piece=env.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(m=>m.sharedMesh&&m.sharedMesh.name.StartsWith(key));if(!piece)throw new InvalidOperationException("Missing estate vegetation "+key);
     var copy=new GameObject(key);copy.transform.SetParent(vegHolder,false);copy.transform.rotation=piece.transform.rotation;copy.transform.localScale=piece.transform.lossyScale;
     copy.AddComponent<MeshFilter>().sharedMesh=piece.sharedMesh;copy.AddComponent<MeshRenderer>().sharedMaterials=piece.GetComponent<MeshRenderer>().sharedMaterials;vegTemplates[key]=copy;
    }
   }
   finally{EditorSceneManager.CloseScene(source,true);}
   UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(vegHolder.gameObject,UnityEngine.SceneManagement.SceneManager.GetActiveScene());
  }
  static GameObject Veg(string key,Transform parent,Vector3 ground,float height,float width,float yaw)
  {
   // A yaw-only parent carries the fitting scale, so width scaling never shears the source rotation.
   var t=vegTemplates[key];var holder=new GameObject(key.Replace("SM_Veg_","Estate ").Replace("_"," ")).transform;holder.SetParent(parent,false);holder.rotation=Quaternion.Euler(0,yaw,0);
   var go=UnityEngine.Object.Instantiate(t,holder);go.name=t.name;go.SetActive(true);go.transform.rotation=holder.rotation*t.transform.rotation;go.transform.localScale=t.transform.localScale;go.transform.localPosition=Vector3.zero;
   var b=go.GetComponent<Renderer>().bounds;float s=height/Mathf.Max(.01f,b.size.y);float k=1;
   if(width>0){float w=Mathf.Max(b.size.x,b.size.z)*s;if(w>width*1.3f)k=width*1.2f/w;}
   holder.localScale=new Vector3(s*k,s,s*k);b=go.GetComponent<Renderer>().bounds;
   // Ground on the trunk: drooping fronds reach lower than the trunk base, so the trunk/bark submesh
   // (when there is one) sets both the anchor point and the height; otherwise the whole mesh does.
   var mesh=go.GetComponent<MeshFilter>().sharedMesh;var anchor=new Vector3(b.center.x,b.min.y,b.center.z);
   var mats=go.GetComponent<MeshRenderer>().sharedMaterials;int trunk=Array.FindIndex(mats,m=>m&&(m.name.Contains("Trunk")||m.name.Contains("Bark")));
   using(var data=MeshUtility.AcquireReadOnlyMeshData(mesh))
   {
    var d=data[0];using var verts=new Unity.Collections.NativeArray<Vector3>(d.vertexCount,Unity.Collections.Allocator.Temp);d.GetVertices(verts);
    IEnumerable<Vector3> pts=verts;
    if(trunk>=0&&trunk<d.subMeshCount){var sm=d.GetSubMesh(trunk);using var ix=new Unity.Collections.NativeArray<int>(sm.indexCount,Unity.Collections.Allocator.Temp);d.GetIndices(ix,trunk);pts=ix.Select(i=>verts[i+sm.baseVertex]).ToArray();}
    var world=pts.Select(x=>go.transform.TransformPoint(x)).ToArray();float minY=world.Min(x=>x.y);var low=world.Where(x=>x.y<minY+.3f).ToArray();
    anchor=new Vector3(low.Average(x=>x.x),minY,low.Average(x=>x.z));
   }
   holder.position+=new Vector3(ground.x-anchor.x,ground.y-anchor.y-.05f,ground.z-anchor.z);holder.gameObject.isStatic=true;go.isStatic=true;extReport.plants++;return go;
  }
 }
}
#endif
