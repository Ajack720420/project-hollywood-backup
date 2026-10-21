#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using ProjectHollywood.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectHollywood.Editor
{
    public static class WeaponPolishBuilder
    {
        const string Folder="Assets/_Project/Resources/WeaponPolish";
        const string Art="Assets/_Project/WeaponPolish/Textures";
        public const string Output="Recordings/WeaponPolish_2026-10-20";
        [MenuItem("Tools/Project Hollywood/Build polished weapon art and previews")]
        public static void BuildAndCapture(){BuildMaterials();Capture();}
        public static void BuildMaterials()
        {
            Directory.CreateDirectory(Folder);Directory.CreateDirectory(Output);AssetDatabase.Refresh();
            foreach(string file in Directory.GetFiles(Art,"*.png"))
            {
                string path=file.Replace('\\','/');
                var importer=AssetImporter.GetAtPath(path) as TextureImporter;if(importer==null)continue;
                importer.textureType=TextureImporterType.Default;importer.maxTextureSize=1024;importer.mipmapEnabled=true;
                importer.wrapMode=path.Contains("Worn")?TextureWrapMode.Repeat:TextureWrapMode.Clamp;
                importer.alphaSource=path.Contains("Splash")?TextureImporterAlphaSource.FromInput:TextureImporterAlphaSource.None;
                importer.alphaIsTransparency=path.Contains("Splash");importer.textureCompression=TextureImporterCompression.CompressedHQ;importer.anisoLevel=4;importer.SaveAndReimport();
            }
            foreach(string key in new[]{"Gunmetal","Steel","Brass","Ivory","Oil","Glass","BlueCap","Hidden","Teal","Wood","Red","Cryo","Chrono","PressureLight","Label","LabelPaper","Rubber"})
            {
                var m=Make(key,"Universal Render Pipeline/Lit");m.SetColor("_BaseColor",WeaponModelFactory.Colour(key));
                m.SetFloat("_Smoothness",key=="Oil"?.72f:key=="Steel"?.48f:key=="Rubber"?.22f:.34f);
                m.SetFloat("_Metallic",key=="Gunmetal"?.65f:key=="Steel"?.85f:key=="Brass"?.7f:0);
                if(key=="Gunmetal"){m.SetTexture("_BaseMap",AssetDatabase.LoadAssetAtPath<Texture2D>(Art+"/WornGunmetal.png"));m.SetColor("_BaseColor",Color.white);}
                if(key=="Wood"){m.SetTexture("_BaseMap",Maple());m.SetColor("_BaseColor",Color.white);}
                if(key=="Label"){m.SetTexture("_BaseMap",AssetDatabase.LoadAssetAtPath<Texture2D>(Art+"/SlippinLabel.png"));m.SetColor("_BaseColor",Color.white);m.SetFloat("_Cull",2);}
                if(key=="Oil"||key=="Glass")
                {
                    Transparent(m,false);m.SetFloat("_Cull",2);m.SetFloat("_Smoothness",key=="Glass"?.96f:.99f);
                    m.SetFloat("_BlendModePreserveSpecular",1);m.EnableKeyword("_ALPHAPREMULTIPLY_ON");m.SetFloat("_SrcBlend",(float)BlendMode.One);
                }
                if(key=="Hidden"){Transparent(m,false);m.SetFloat("_SpecularHighlights",0);m.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");}
                if(key=="Cryo"||key=="Chrono"||key=="PressureLight")
                {m.EnableKeyword("_EMISSION");m.SetColor("_EmissionColor",WeaponModelFactory.Colour(key)*1.4f);m.globalIlluminationFlags=MaterialGlobalIlluminationFlags.RealtimeEmissive;}
                EditorUtility.SetDirty(m);
            }
            Particle("Beam",Texture2D.whiteTexture,true);
            Particle("OilStream",Texture2D.whiteTexture,false);
            var coat=Make("PlayerOilCoat","Universal Render Pipeline/Complex Lit");
            coat.SetFloat("_ClearCoat",1);coat.SetFloat("_ClearCoatMask",1);coat.SetFloat("_ClearCoatSmoothness",.96f);coat.EnableKeyword("_CLEARCOAT");EditorUtility.SetDirty(coat);
            Particle("Droplet",AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/_Project/Resources/Vfx/SparkDot.png"),false);
            Particle("Mist",AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/_Project/Resources/Vfx/SmokePuff.png"),false);
            var decal=Make("OilDecal","Universal Render Pipeline/Lit");
            decal.SetTexture("_BaseMap",AssetDatabase.LoadAssetAtPath<Texture2D>(Art+"/ClearOilSplash.png"));decal.SetColor("_BaseColor",new Color(1,1,1,.58f));
            decal.SetFloat("_Metallic",0);decal.SetFloat("_Smoothness",.4f);decal.SetFloat("_SpecularHighlights",0);decal.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
            Transparent(decal,false);EditorUtility.SetDirty(decal);
            foreach(var file in Directory.GetFiles(Folder,"Shot_*.wav"))
            {
                string path=file.Replace('\\','/');
                var i=AssetImporter.GetAtPath(path) as AudioImporter;if(i==null)continue;i.forceToMono=true;
                var s=i.defaultSampleSettings;s.loadType=AudioClipLoadType.DecompressOnLoad;s.compressionFormat=AudioCompressionFormat.PCM;i.defaultSampleSettings=s;i.SaveAndReimport();
            }
            AssetDatabase.SaveAssets();Debug.Log("[WeaponPolish] Resource materials built.");
        }
        static Material Make(string key,string shaderName)
        {
            string path=Folder+"/M_"+key+".mat";var m=AssetDatabase.LoadAssetAtPath<Material>(path);var shader=Shader.Find(shaderName);
            if(!shader)throw new InvalidOperationException("Missing shader "+shaderName);
            if(!m){m=new Material(shader){name="M_"+key};AssetDatabase.CreateAsset(m,path);}else m.shader=shader;
            m.enableInstancing=true;return m;
        }
        static void Transparent(Material m,bool additive)
        {
            if(m.HasProperty("_BlendModePreserveSpecular"))m.SetFloat("_BlendModePreserveSpecular",0);
            m.DisableKeyword("_ALPHAPREMULTIPLY_ON");m.DisableKeyword("_ALPHAMODULATE_ON");
            m.SetFloat("_Surface",1);m.SetFloat("_Blend",additive?2:0);m.SetFloat("_SrcBlend",(float)BlendMode.SrcAlpha);m.SetFloat("_DstBlend",(float)(additive?BlendMode.One:BlendMode.OneMinusSrcAlpha));
            m.SetFloat("_SrcBlendAlpha",(float)BlendMode.One);m.SetFloat("_DstBlendAlpha",(float)BlendMode.OneMinusSrcAlpha);m.SetFloat("_ZWrite",0);m.SetFloat("_Cull",0);
            m.SetOverrideTag("RenderType","Transparent");m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");m.renderQueue=3000;m.SetShaderPassEnabled("ShadowCaster",false);
        }
        static void Particle(string key,Texture2D texture,bool additive)
        {
            if(!texture)throw new InvalidOperationException("Missing particle art "+key);
            var m=Make(key,"Universal Render Pipeline/Particles/Unlit");m.SetTexture("_BaseMap",texture);m.SetColor("_BaseColor",Color.white);Transparent(m,additive);EditorUtility.SetDirty(m);
        }
        static Texture2D Maple()
        {
            const string path=Art+"/MapleGrain.asset";var texture=AssetDatabase.LoadAssetAtPath<Texture2D>(path);if(texture)return texture;
            texture=new Texture2D(128,512,TextureFormat.RGB24,true){name="Maple wood grain",wrapMode=TextureWrapMode.Repeat,filterMode=FilterMode.Trilinear};
            var pixels=new Color[128*512];
            for(int y=0;y<512;y++)for(int x=0;x<128;x++)
            {
                float warp=Mathf.PerlinNoise(x*.022f,y*.009f);float grain=Mathf.Sin(x*.8f+warp*5)*.045f+Mathf.PerlinNoise(x*.21f,y*.015f)*.16f;
                pixels[y*128+x]=new Color(.53f+grain,.29f+grain*.75f,.12f+grain*.45f);
            }
            texture.SetPixels(pixels);texture.Apply();AssetDatabase.CreateAsset(texture,path);return texture;
        }
        static void Stage()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=new Color(.3f,.34f,.4f);RenderSettings.fog=false;
            var floor=GameObject.CreatePrimitive(PrimitiveType.Cube);floor.name="Studio ground";floor.transform.position=new Vector3(0,-.35f,0);floor.transform.localScale=new Vector3(20,.05f,20);
            var mat=new Material(Shader.Find("Universal Render Pipeline/Lit"));mat.color=new Color(.045f,.055f,.07f);floor.GetComponent<Renderer>().sharedMaterial=mat;
            Key("Large soft key",new Vector3(48,-25,0),1.8f,new Color(1,.91f,.78f));Key("Cool rim",new Vector3(35,135,0),.9f,new Color(.4f,.69f,1));
            var volume=new GameObject("Weapon review grade").AddComponent<UnityEngine.Rendering.Volume>();volume.isGlobal=true;
            var profile=ScriptableObject.CreateInstance<VolumeProfile>();volume.sharedProfile=profile;
            var tone=profile.Add<UnityEngine.Rendering.Universal.Tonemapping>();tone.mode.Override(UnityEngine.Rendering.Universal.TonemappingMode.ACES);
        }
        static void Key(string name,Vector3 euler,float intensity,Color colour)
        {var l=new GameObject(name).AddComponent<Light>();l.type=LightType.Directional;l.intensity=intensity;l.color=colour;l.transform.rotation=Quaternion.Euler(euler);l.shadows=LightShadows.Soft;}
        public static void Capture()
        {
            Directory.CreateDirectory(Output);
            var makers=new (string,Func<Transform> )[]{
                ("oil_gun",()=>WeaponModelFactory.OilGun(null).root),("axe",()=>WeaponModelFactory.Axe(null)),
                ("oil_bottle",()=>WeaponModelFactory.Bottle(null)),("bat",()=>WeaponModelFactory.Bat(null)),
                ("cryo_gun",()=>WeaponModelFactory.UtilityGun(null).root),("chrono_gun",()=>{var rig=WeaponModelFactory.UtilityGun(null);rig.RayColour(true);return rig.root;}),
                ("spatula",()=>WeaponModelFactory.Spatula(null)),("camera",()=>WeaponModelFactory.GadgetModel(null,Gadget.PaparazziCamera,1)),
                ("air_horn",()=>WeaponModelFactory.GadgetModel(null,Gadget.AirHorn,1)),("subpoena",()=>WeaponModelFactory.GadgetModel(null,Gadget.Subpoena,1))};
            foreach(var (name,make) in makers)
            {
                Stage();var model=make();var renderers=model.GetComponentsInChildren<Renderer>();
                var bounds=renderers[0].bounds;foreach(var r in renderers)if(r is MeshRenderer)bounds.Encapsulate(r.bounds);
                float extent=Mathf.Max(bounds.extents.x,bounds.extents.y,bounds.extents.z);
                Vector3 from=bounds.center+new Vector3(-1,.42f,1.5f).normalized*Mathf.Max(.6f,extent*4.3f);
                Render(name,from,bounds.center,36);
            }
            foreach(WeaponShotStyle style in Enum.GetValues(typeof(WeaponShotStyle)))
            {
                Stage();var start=new Vector3(-1.6f,.8f,0);var end=new Vector3(1.7f,.8f,0);
                var fx=WeaponFx.Shot(start,end,style,true);fx.SimulateForCapture(.07f);
                Render("fx_"+style,new Vector3(-.2f,2,4.5f),new Vector3(0,.7f,0),44);
            }
            Stage();var slick=new GameObject("Oil slick preview");slick.transform.position=new Vector3(0,-.305f,0);WeaponFx.Slick(slick.transform,1.4f);
            Render("oil_slick",new Vector3(-2.3f,3.1f,3.4f),Vector3.zero,45);
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/Bootstrap.unity",OpenSceneMode.Single);
            Debug.Log("[WeaponPolish] Model and FX previews captured in "+Output);
        }
        static void Render(string file,Vector3 from,Vector3 target,float fov)
        {
            var go=new GameObject("Weapon review camera");var cam=go.AddComponent<Camera>();cam.fieldOfView=fov;cam.nearClipPlane=.015f;cam.farClipPlane=100;
            cam.clearFlags=CameraClearFlags.SolidColor;cam.backgroundColor=new Color(.025f,.035f,.055f);cam.transform.position=from;cam.transform.LookAt(target);
            var data=go.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();data.renderPostProcessing=true;
            var rt=new RenderTexture(1600,900,24){antiAliasing=4};cam.targetTexture=rt;cam.Render();cam.Render();RenderTexture.active=rt;
            var png=new Texture2D(1600,900,TextureFormat.RGB24,false);png.ReadPixels(new Rect(0,0,1600,900),0,0);png.Apply();File.WriteAllBytes(Output+"/"+file+".png",png.EncodeToPNG());
            RenderTexture.active=null;cam.targetTexture=null;UnityEngine.Object.DestroyImmediate(rt);UnityEngine.Object.DestroyImmediate(png);UnityEngine.Object.DestroyImmediate(go);
        }
    }
}
#endif
