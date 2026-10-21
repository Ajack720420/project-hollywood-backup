#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace ProjectHollywood.Editor
{
 public static partial class MansionInteriorRenovation
 {
  static Material luxePaint,luxeCeiling,luxeSatin,luxeBronze,luxeFabric,luxeCharcoalFabric,luxeRug,luxeStone,luxeOak,luxeGlow,luxeArt;
  [Serializable]public class LuxuryReport
  {
   public int materialSlots,retiredDecorativeRenderers,ceilingRooms,statementFixtures;
   public List<string> changes=new List<string>();
   public List<string> materialSources=new List<string>();
  }
  static LuxuryReport luxuryReport;
  static Material LuxuryCopy(string name,Material source,Color tint,float bump,float smooth,bool clearAlbedo=false)
  {
   string path=LuxuryRoot+"/Materials/"+name+".mat";var mat=AssetDatabase.LoadAssetAtPath<Material>(path);
   if(!mat){mat=new Material(source){name=name,enableInstancing=true};AssetDatabase.CreateAsset(mat,path);}
   mat.SetColor("_BaseColor",tint);mat.SetFloat("_BumpScale",bump);mat.SetFloat("_Smoothness",smooth);
   if(clearAlbedo)mat.SetTexture("_BaseMap",null);EditorUtility.SetDirty(mat);return mat;
  }
  static void LuxuryMaterials()
  {
   MainFinishes();Directory.CreateDirectory(LuxuryRoot+"/Materials");Directory.CreateDirectory(LuxuryRoot+"/Meshes");AssetDatabase.Refresh();
   luxePaint=LuxuryCopy("Warm gallery plaster - Flint Plaster001",ivory,new Color(.88f,.855f,.80f),.08f,.32f,true);
   luxeCeiling=LuxuryCopy("Quiet ivory ceiling - Flint Plaster001",ceiling,new Color(.96f,.94f,.89f),.035f,.25f,true);
   luxeSatin=LuxuryCopy("Charcoal satin cabinetry - Flint Plaster001",ivory,new Color(.255f,.25f,.23f),.025f,.50f,true);
   luxeFabric=LuxuryCopy("Ivory tailored upholstery - Flint Fabric076",linen,new Color(.82f,.775f,.68f),.16f,.35f,true);
   luxeFabric.SetFloat("_Cull",0);
   luxeCharcoalFabric=LuxuryCopy("Charcoal tailored upholstery - Flint Fabric076",linen,new Color(.24f,.255f,.245f),.16f,.32f,true);
   luxeRug=LuxuryCopy("Greige wool - Flint Carpet001",wool,new Color(.49f,.455f,.39f),.28f,.3f,true);
   luxeOak=LuxuryCopy("Smoked oak joinery - generated oak and Flint Wood095",oak,new Color(.69f,.59f,.47f),.12f,.48f);
   luxeBronze=LuxuryCopy("Brushed champagne accents",brass,new Color(.48f,.41f,.29f),.03f,.46f,true);
   luxeBronze.SetTexture("_MetallicGlossMap",null);luxeBronze.DisableKeyword("_METALLICSPECGLOSSMAP");luxeBronze.SetFloat("_Metallic",.72f);
   luxeStone=LuxuryCopy("Honed ivory stone - Flint Porcelain001",ivory,new Color(.77f,.745f,.69f),.09f,.50f,true);
   const string stone="Assets/_Project/DetroitInteriorPolish/Textures/Porcelain001/";
   luxeStone.SetTexture("_BumpMap",AssetDatabase.LoadAssetAtPath<Texture2D>(stone+"Porcelain001_1K-JPG_NormalGL.jpg"));luxeStone.SetTexture("_MetallicGlossMap",AssetDatabase.LoadAssetAtPath<Texture2D>(stone+"Porcelain001_MetallicSmoothness.png"));luxeStone.EnableKeyword("_NORMALMAP");luxeStone.EnableKeyword("_METALLICSPECGLOSSMAP");
   luxeGlow=LuxuryCopy("Warm architectural diffuser",glow,new Color(.92f,.84f,.69f),0,.22f,true);luxeGlow.EnableKeyword("_EMISSION");luxeGlow.SetColor("_EmissionColor",new Color(1.18f,1.01f,.75f));luxeGlow.globalIlluminationFlags=MaterialGlobalIlluminationFlags.BakedEmissive;
   const string artPath=LuxuryRoot+"/Textures/GrandGesture_AbstractCanvas.png";
   var importer=AssetImporter.GetAtPath(artPath) as TextureImporter;if(!importer)throw new FileNotFoundException(artPath);
   importer.sRGBTexture=true;importer.mipmapEnabled=true;importer.maxTextureSize=2048;importer.textureCompression=TextureImporterCompression.CompressedHQ;importer.wrapMode=TextureWrapMode.Clamp;importer.anisoLevel=4;importer.SaveAndReimport();
   luxeArt=LuxuryCopy("Grand Gesture original generated canvas",ivory,Color.white,.07f,.18f,true);luxeArt.SetTexture("_BaseMap",AssetDatabase.LoadAssetAtPath<Texture2D>(artPath));luxeArt.SetFloat("_Cull",0);
   foreach(var material in new[]{luxePaint,luxeCeiling,luxeSatin,luxeFabric,luxeCharcoalFabric,luxeRug,luxeOak,luxeBronze,luxeStone,luxeGlow,luxeArt})EditorUtility.SetDirty(material);
  }
  static bool SportsRenderer(MeshRenderer r)=>new[]{"Basketball","BasketBall","ArcadeMachine","Arcademachine","ClawMachine","AirHockey","Foosball","PoolTable","Dumbbell","Treadmill","WeightBench"}.Any(s=>r.name.IndexOf(s,StringComparison.OrdinalIgnoreCase)>=0);
  static void RetireLuxuryVisual(MeshRenderer r,string reason)
  {if(!r||!r.enabled)return;r.enabled=false;luxuryReport.retiredDecorativeRenderers++;luxuryReport.changes.Add("Replaced visual: "+r.name+" - "+reason);}
  static void TailorExistingFinishes()
  {
   foreach(var r in mansion.GetComponentsInChildren<MeshRenderer>(true))
   {
    if(SportsRenderer(r))continue;
    if(r.gameObject.activeInHierarchy&&(r.name=="Recessed panel frame"||r.name=="Walnut inset"||r.name=="Chair rail"||r.name=="Timber ceiling coffer"||r.name=="Gallery ceiling joist"||r.name=="Crown moulding"||r.name.Contains("SM_Mansion_Beam_02")))RetireLuxuryVisual(r,"clean contemporary wall or ceiling treatment");
    if(r.name=="Opal glass pendant"||r.name=="Walnut panel backing"||r.name=="Brass pendant rim"||r.name=="Brass suspension"||r.name=="Open brass rim side"||r.name=="Open brass rim end")RetireLuxuryVisual(r,"architectural pendant lighting and continuous plaster walls");
    var mats=r.sharedMaterials;bool changed=false;var box=LocalBounds(r,mansion);
    for(int i=0;i<mats.Length;i++)
    {
     if(!mats[i])continue;string name=mats[i].name;Material next=null;
     if(name.StartsWith("Warm mineral plaster")||name.StartsWith("Library olive plaster"))next=luxePaint;
     else if(name.StartsWith("Ceiling chalk")||name=="MI_Trim_Metal_Beams"&&r.name.Contains("Floor"))next=luxeCeiling;
     else if(name.StartsWith("Muted moss wool"))next=luxeRug;
     else if(name.StartsWith("Linen upholstery")||name=="DHI_linen"||name=="DHI_fabric"||name=="DHI_canvas"||name.StartsWith("MI_Sofa"))next=luxeFabric;
     else if(name=="DHI_navy")next=luxeCharcoalFabric;
     else if(name.StartsWith("Aged brass")||name=="DHI_black_metal"||name.StartsWith("Closet brushed champagne"))next=luxeBronze;
     else if(name.StartsWith("Walnut joinery"))next=r.name.Contains("wall")||r.name=="Walnut panel backing"||r.name.Contains("jamb")||r.name.Contains("lintel")||r.name=="Skirting"?luxePaint:luxeOak;
     else if(name=="DHI_walnut"||name=="DHI_oak_joinery")next=r.name.Contains("Dresser")||r.name.Contains("TV_Console")?luxeSatin:luxeOak;
     else if(name=="DHI_paint_white")next=luxePaint;
     if(r.name.Contains("SM_Kitchen")&&box.min.y<0){if(name=="MI_Trim_Wood")next=luxeSatin;else if(name.Contains("Marble"))next=luxeStone;else if(name=="MI_Chrome")next=luxeBronze;}
     if(r.name.Contains("SM_Prop_Chair_01")){if(name.StartsWith("MI_Rug"))next=luxeFabric;else if(name.StartsWith("MI_Sofa"))next=luxeSatin;}
     if(next&&mats[i]!=next){mats[i]=next;changed=true;luxuryReport.materialSlots++;}
    }
    if(changed)r.sharedMaterials=mats;
   }
   // Remove the ceiling-height board that obscured the island; its original collision remains unchanged.
   RetireLuxuryVisual(Original("StaticMeshComponent0_4804"),"open sightline over the kitchen island");
   foreach(var light in mansion.GetComponentsInChildren<Light>(true))if(light.name.IndexOf("pendant",StringComparison.OrdinalIgnoreCase)>=0&&light.name.Contains("illumination"))light.enabled=false;
  }
 }
}
#endif
