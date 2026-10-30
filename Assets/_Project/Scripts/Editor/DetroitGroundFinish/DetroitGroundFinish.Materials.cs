#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace ProjectHollywood.Editor.NeighborhoodArt
{
    public static partial class DetroitGroundFinish
    {
        static Material Material(string name,string shader="ProjectHollywood/Detroit Ground Surface")
        {
            if(mats.TryGetValue(name,out var cached)) return cached;
            string path=AssetRoot+"/Materials/"+Safe(name)+".mat";var m=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(!m) {m=new Material(Shader.Find(shader));AssetDatabase.CreateAsset(m,path);} else m.shader=Shader.Find(shader);
            m.name=name;m.enableInstancing=true;EditorUtility.SetDirty(m);mats[name]=m;return m;
        }
        static void FinishLawns(MeshRenderer[] all)
        {
            var record=new LawnRecords();int count=0;
            foreach(var r in all.Where(r=>r.enabled && r.bounds.size.x<110 && r.bounds.size.z<110 && r.bounds.center.y<.2f))
            {
                var original=r.sharedMaterials;if(!original.Any(m=>m && m.name.Contains("Lawn"))) continue;
                record.items.Add(new LawnRecord {renderer=GlobalObjectId.GetGlobalObjectIdSlow(r).ToString(),materials=original.Select(m=>GlobalObjectId.GetGlobalObjectIdSlow(m).ToString()).ToArray()});
                var changed=original.ToArray();
                for(int i=0;i<changed.Length;i++)
                {
                    var source=original[i];if(!source || !source.name.Contains("Lawn")) continue;
                    string key="Mown lawn "+source.name;var m=Material(key);m.CopyPropertiesFromMaterial(source);
                    // The recovered photo contains bright, oversized dead stems. Reuse the kit's quiet turf
                    // under the actual blades, in world metres so adjacent lots and shoulders share its scale.
                    m.name=key;m.SetTexture("_BaseMap",AssetDatabase.LoadAssetAtPath<Texture2D>("Packages/com.detroit.housebuilder/Kit/Textures/lawn_maintained_BaseColor.jpg"));
                    m.SetTextureScale("_BaseMap",Vector2.one);m.SetTextureOffset("_BaseMap",Vector2.zero);
                    m.SetColor("_BaseColor",new Color(1.15f,1.40f,1.08f,1));m.SetColor("_FlatColor",new Color(.075f,.130f,.035f,1).gamma);
                    m.SetFloat("_TextureContrast",.38f);m.SetFloat("_Saturation",.85f);m.SetFloat("_LawnMix",1);
                    m.SetFloat("_SoilMix",0);m.SetFloat("_Broom",0);m.SetFloat("_OcclusionStrength",.10f);
                    m.SetFloat("_Smoothness",.08f);m.SetFloat("_BumpScale",.10f);m.enableInstancing=true;changed[i]=m;EditorUtility.SetDirty(m);
                }
                r.sharedMaterials=changed;count++;
            }
            File.WriteAllText(LawnFile,JsonUtility.ToJson(record,true));report.Add($"Quiet, world-scaled turf replaces yellow photographic thatch on {count} ground renderers; original materials recorded.");
        }
        static Material PavementMaterial(bool asphalt,int variant)
        {
            string name=asphalt?"Fine aggregate asphalt":"Broom concrete "+variant;
            var m=Material(name);if(m.HasProperty("_BaseMap"))
            {
                string folder=asphalt?"Assets/_Project/EnvironmentTextures20261019/Textures/WeatheredAsphalt/WeatheredAsphalt_":"Assets/_Project/WhiteParty/Textures/Concrete001/Concrete001_1K-JPG_";
                var color=AssetDatabase.LoadAssetAtPath<Texture2D>(folder+(asphalt?"BaseColor.png":"Color.jpg"));
                var normal=AssetDatabase.LoadAssetAtPath<Texture2D>(folder+(asphalt?"NormalGL.jpg":"NormalGL.jpg"));
                if(asphalt && !normal) normal=AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/_Project/EnvironmentTextures20261019/Textures/WeatheredAsphalt/Asphalt001_1K-JPG_NormalGL.jpg");
                m.SetTexture("_BaseMap",color);m.SetTexture("_BumpMap",normal);m.SetTextureScale("_BaseMap",Vector2.one);
                float tint=.97f+variant*.015f;m.SetColor("_BaseColor",asphalt?new Color(.52f,.55f,.57f):new Color(1.06f,1.06f,1.08f)*tint);
                m.SetColor("_FlatColor",asphalt?new Color(.14f,.15f,.15f):new Color(.47f,.465f,.445f)*tint);
                m.SetFloat("_TextureContrast",asphalt?.67f:.54f);m.SetFloat("_Saturation",asphalt?.5f:.12f);
                m.SetFloat("_BumpScale",asphalt?.32f:.17f);m.SetFloat("_Smoothness",asphalt?.20f:.17f);m.SetFloat("_Broom",asphalt?0:.8f);
                m.SetFloat("_SoilMix",0);m.SetFloat("_OcclusionStrength",0);
                m.SetFloat("_LawnMix",0);
                m.SetTexture("_MetallicGlossMap",Texture2D.whiteTexture);EditorUtility.SetDirty(m);
            }
            return m;
        }
        static Material ShoulderMaterial(Material source)
        {
            var m=Material("Grounded shoulder "+source.name);
            foreach(string property in new[]{"_BaseMap","_BumpMap","_OcclusionMap","_MetallicGlossMap"}) if(source.HasProperty(property)) m.SetTexture(property,source.GetTexture(property));
            m.SetColor("_BaseColor",source.HasProperty("_BaseColor")?source.GetColor("_BaseColor"):Color.white);
            m.SetTextureScale("_BaseMap",source.GetTextureScale("_BaseMap"));m.SetTextureOffset("_BaseMap",source.GetTextureOffset("_BaseMap"));
            m.SetFloat("_BumpScale",source.HasProperty("_BumpScale")?source.GetFloat("_BumpScale"):.2f);
            m.SetFloat("_OcclusionStrength",source.HasProperty("_OcclusionStrength")?source.GetFloat("_OcclusionStrength"):0);
            m.SetFloat("_Smoothness",source.HasProperty("_Smoothness")?source.GetFloat("_Smoothness"):.16f);
            m.SetColor("_FlatColor",source.HasProperty("_FlatColor")?source.GetColor("_FlatColor"):Color.gray);
            m.SetFloat("_TextureContrast",source.HasProperty("_TextureContrast")?source.GetFloat("_TextureContrast"):1);
            m.SetFloat("_Saturation",source.HasProperty("_Saturation")?source.GetFloat("_Saturation"):1);
            m.SetFloat("_LawnMix",source.HasProperty("_LawnMix")?source.GetFloat("_LawnMix"):0);
            m.SetFloat("_Broom",0);m.SetFloat("_SoilMix",1);
            var dirt=AssetDatabase.LoadAssetAtPath<Material>("Assets/DetroitHouseBuilder/Generated/Materials/Dirt_V0.mat");
            m.SetTexture("_SoilMap",dirt.GetTexture("_BaseMap"));m.SetTexture("_SoilNormal",dirt.GetTexture("_BumpMap"));
            m.SetColor("_SoilColor",new Color(.61f,.55f,.40f));EditorUtility.SetDirty(m);return m;
        }
    }
}
#endif
