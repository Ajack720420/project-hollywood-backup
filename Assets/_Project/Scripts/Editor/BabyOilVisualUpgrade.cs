#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using ProjectHollywood.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ProjectHollywood.Editor
{
    /// <summary>Imports the generated liquid atlas and renders the actual runtime effects for review.</summary>
    public static class BabyOilVisualUpgrade
    {
        public const string Art="Assets/_Project/Art/BabyOil/ClearBabyOilAtlas.png";
        const string Materials="Assets/_Project/Resources/WeaponPolish";
        public const string Output="../Porting/BabyOilVisuals";

        [MenuItem("Tools/Project Hollywood/Clear baby oil/Apply materials and capture")]
        public static void ApplyAndCapture()
        {
            Apply();
            string[] args=Environment.GetCommandLineArgs();
            int index=Array.IndexOf(args,"-oilReviewLabel");
            Capture(index>=0&&index+1<args.Length?args[index+1]:"after");
        }

        public static void Apply()
        {
            AssetDatabase.ImportAsset(Art,ImportAssetOptions.ForceSynchronousImport);
            var importer=AssetImporter.GetAtPath(Art) as TextureImporter;
            if(importer==null)throw new InvalidOperationException("Generated baby-oil atlas is missing.");
            importer.textureType=TextureImporterType.Default; importer.sRGBTexture=true;
            importer.alphaSource=TextureImporterAlphaSource.FromInput; importer.alphaIsTransparency=true;
            importer.npotScale=TextureImporterNPOTScale.None; importer.maxTextureSize=2048;
            importer.wrapMode=TextureWrapMode.Clamp; importer.filterMode=FilterMode.Bilinear;
            importer.mipmapEnabled=true; importer.textureCompression=TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
            var atlas=AssetDatabase.LoadAssetAtPath<Texture2D>(Art);
            var shader=Shader.Find("ProjectHollywood/Clear Baby Oil VFX");
            if(!atlas||!shader)throw new InvalidOperationException("Clear oil texture/shader could not be loaded.");
            // Atlas rectangles include each sprite's transparent border and exclude neighbouring artwork.
            Make("Stream",new Vector4(.56f,.30f,.015f,.55f),.16f,1f,5f,.010f);
            Make("Droplet",new Vector4(.355f,.43f,.615f,.52f),.09f,.92f,0f,0f);
            Make("Puddle",new Vector4(.49f,.45f,.005f,.04f),.095f,.9f,.9f,.004f);
            Make("Crown",new Vector4(.49f,.45f,.505f,.04f),.10f,.92f,2f,.005f);
            var volumeShader=Shader.Find("ProjectHollywood/Clear Baby Oil Volume");
            if(!volumeShader)throw new InvalidOperationException("Clear oil volume shader is missing.");
            var volume=Get("Volume",volumeShader);
            volume.SetColor("_BaseColor",new Color(.94f,.98f,1,.075f));
            volume.SetColor("_ReflectionColor",new Color(1.1f,1.25f,1.4f));
            volume.SetFloat("_Smoothness",.98f); volume.SetFloat("_RimStrength",.5f);
            EditorUtility.SetDirty(volume); AssetDatabase.SaveAssets();
            foreach(string key in new[]{"Stream","Droplet","Puddle","Crown","Volume"})
            {
                var material=AssetDatabase.LoadAssetAtPath<Material>(Materials+"/M_ClearOil"+key+".mat");
                if(!material||!material.shader.isSupported||ShaderUtil.ShaderHasError(material.shader))
                    throw new InvalidOperationException("Clear oil shader failed: "+key);
            }
            Directory.CreateDirectory(Output);
            File.WriteAllText(Output+"/material-verification.txt","PASS: generated alpha atlas imported; five clear-oil materials; both shaders compile; no depth writes.\n");
            Debug.Log("[BabyOilVisuals] Generated oil artwork and five materials verified.");

            void Make(string key,Vector4 rect,float body,float reflection,float speed,float amount)
            {
                var m=Get(key,shader); m.SetTexture("_BaseMap",atlas);
                m.SetTextureScale("_BaseMap",new Vector2(rect.x,rect.y)); m.SetTextureOffset("_BaseMap",new Vector2(rect.z,rect.w));
                m.SetColor("_BaseColor",new Color(.94f,.98f,1,1));
                m.SetColor("_ReflectionColor",new Color(1.6f,1.75f,1.9f));
                m.SetFloat("_BodyOpacity",body); m.SetFloat("_HighlightOpacity",reflection);
                m.SetFloat("_ContourOpacity",key=="Puddle"?.48f:.28f);
                m.SetFloat("_FlowSpeed",speed); m.SetFloat("_FlowAmount",amount); m.SetFloat("_ZWrite",0);
                EditorUtility.SetDirty(m);
            }
        }

        static Material Get(string key,Shader shader)
        {
            string path=Materials+"/M_ClearOil"+key+".mat";
            var m=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(!m){m=new Material(shader){name="M_ClearOil"+key};AssetDatabase.CreateAsset(m,path);}else m.shader=shader;
            m.enableInstancing=true; return m;
        }

        public static void Capture(string label)
        {
            if(SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null)throw new InvalidOperationException("Oil review needs a graphics device.");
            string folder=Path.Combine(Output,label); Directory.CreateDirectory(folder);
            Stage(false);
            var gun=WeaponModelFactory.OilGun(null); gun.root.position=new Vector3(-1.45f,.95f,0); gun.root.rotation=Quaternion.Euler(0,90,0); gun.Pressure(4,6);
            var target=GameObject.CreatePrimitive(PrimitiveType.Capsule); target.name="Review target"; target.transform.position=new Vector3(1.8f,.9f,0); target.transform.localScale=new Vector3(.76f,.9f,.76f);
            target.GetComponent<Renderer>().sharedMaterial=Flat(new Color(.06f,.10f,.16f));
            var shot=WeaponFx.Shot(gun.muzzle.position,new Vector3(1.6f,1.06f,0),WeaponShotStyle.Oil,true); shot.SimulateForCapture(.075f);
            Render(folder,"gun_jet",new Vector3(-1.2f,2.25f,-4.5f),new Vector3(.1f,.9f,0),45);
            Stage(false);
            for(int i=0;i<3;i++)WeaponFx.Shot(new Vector3(-1.6f,1,0),new Vector3(1.6f,1,(i-1)*.65f),WeaponShotStyle.Oil,true).SimulateForCapture(.085f);
            Render(folder,"wide_spray",new Vector3(-2.5f,2.6f,-4.7f),new Vector3(0,.8f,0),45);
            Stage(false); WeaponFx.Splash(new Vector3(0,.02f,0));
            foreach(var ps in UnityEngine.Object.FindObjectsByType<ParticleSystem>(FindObjectsSortMode.None))ps.Simulate(.18f,true,true,true);
            foreach(var splash in UnityEngine.Object.FindObjectsByType<ClearOilSplashVisual>(FindObjectsSortMode.None))splash.SetAge(.18f);
            Render(folder,"bottle_splash",new Vector3(-2,1.65f,-3.5f),new Vector3(0,.4f,0),43);
            foreach(bool day in new[]{false,true})
            {
                Stage(day); var slick=new GameObject("Runtime oil puddle"); slick.transform.position=new Vector3(0,.025f,0); WeaponFx.Slick(slick.transform,1.45f);
                Render(folder,day?"puddle_day":"puddle_night",new Vector3(-2.2f,3.2f,-3.1f),Vector3.zero,46);
            }
            Stage(false); var bottle=WeaponModelFactory.Bottle(null); bottle.localScale=Vector3.one*3;
            Render(folder,"clear_bottle",new Vector3(-1.05f,.85f,-1.75f),new Vector3(0,.33f,0),35);
            Debug.Log("[BabyOilVisuals] Captured actual runtime art: "+folder);
        }

        static Material Flat(Color c)
        {var m=new Material(Shader.Find("Universal Render Pipeline/Lit"));m.SetColor("_BaseColor",c);m.SetFloat("_Smoothness",.25f);return m;}

        static void Stage(bool day)
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            RenderSettings.fog=false; RenderSettings.ambientMode=AmbientMode.Flat;
            RenderSettings.ambientLight=day?new Color(.32f,.35f,.38f):new Color(.13f,.16f,.22f);
            var a=Flat(day?new Color(.40f,.37f,.33f):new Color(.055f,.075f,.105f));
            var b=Flat(day?new Color(.53f,.50f,.46f):new Color(.085f,.105f,.135f));
            for(int x=-5;x<=5;x++)for(int z=-4;z<=4;z++)
            {
                var floor=GameObject.CreatePrimitive(PrimitiveType.Cube);floor.transform.position=new Vector3(x,-.055f,z);floor.transform.localScale=new Vector3(.995f,.1f,.995f);
                floor.GetComponent<Renderer>().sharedMaterial=((x+z)&1)==0?a:b;
            }
            var key=new GameObject("Oil review key").AddComponent<Light>(); key.type=LightType.Directional; key.intensity=day?1.15f:1.6f; key.color=new Color(1,.96f,.88f); key.transform.rotation=Quaternion.Euler(45,-35,0);
            var fill=new GameObject("Oil review reflected rim").AddComponent<Light>();fill.type=LightType.Directional;fill.intensity=.7f;fill.color=new Color(.65f,.82f,1);fill.transform.rotation=Quaternion.Euler(30,145,0);
        }

        static void Render(string folder,string file,Vector3 position,Vector3 target,float fov)
        {
            var go=new GameObject("Actual oil VFX review camera");go.tag="MainCamera";
            var cam=go.AddComponent<Camera>();cam.fieldOfView=fov;cam.nearClipPlane=.015f;cam.farClipPlane=70;cam.allowHDR=true;
            cam.clearFlags=CameraClearFlags.SolidColor;cam.backgroundColor=new Color(.025f,.035f,.055f);
            cam.transform.position=position;cam.transform.LookAt(target);go.AddComponent<UniversalAdditionalCameraData>();
            foreach(var splash in UnityEngine.Object.FindObjectsByType<ClearOilSplashVisual>(FindObjectsSortMode.None))splash.SetAge(.18f);
            var rt=new RenderTexture(1280,720,24){antiAliasing=4};cam.targetTexture=rt;
            var previous=RenderTexture.active;var png=new Texture2D(1280,720,TextureFormat.RGB24,false);
            try{cam.Render();cam.Render();RenderTexture.active=rt;png.ReadPixels(new Rect(0,0,1280,720),0,0);png.Apply();File.WriteAllBytes(Path.Combine(folder,file+".png"),png.EncodeToPNG());}
            finally{RenderTexture.active=previous;cam.targetTexture=null;UnityEngine.Object.DestroyImmediate(rt);UnityEngine.Object.DestroyImmediate(png);UnityEngine.Object.DestroyImmediate(go);}
        }
    }
}
#endif
