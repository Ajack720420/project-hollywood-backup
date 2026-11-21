#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;

namespace ProjectHollywood.Editor
{
    /// <summary>Renders the recently corrected signs from their player-facing side.</summary>
    public static class ExistingSignVisualAudit
    {
        const string ScenePath="Assets/_Project/Scenes/CristalLake.unity";
        const string Output="Recordings/ExistingSignVisualAudit_2026-11-10";
        struct Spec
        {
            public string key,text;public Vector3 pos,side;public float width,height,boardY,drop;public bool indoor;
            public Spec(string key,string text,Vector3 pos,Vector3 side,float width,float height,float boardY,float drop,bool indoor)
            {this.key=key;this.text=text;this.pos=pos;this.side=side;this.width=width;this.height=height;this.boardY=boardY;this.drop=drop;this.indoor=indoor;}
        }
        static readonly Spec[] Signs={
            new Spec("on_air","ON AIR",new Vector3(-7.14f,2.85f,74.62f),Vector3.left,.44f,.14f,2.85f,.50f,true),
            new Spec("make_the_brand","MAKE THE BRAND",new Vector3(-8.5f,2.9f,84.62f),Vector3.back,0,0,2.9f,.65f,true),
            new Spec("hook_ideas","HOOK IDEAS",new Vector3(7.6f,2.5f,84.63f),Vector3.back,0,0,2.5f,.50f,true),
            new Spec("safety_poster","ONLY YOU\nCAN PREVENT\nLEAKS",new Vector3(-36.29f,1.95f,-76.5f),Vector3.left,.55f,.8f,1.9f,.25f,true),
            new Spec("trail_map","CRISTAL LAKE\nTRAIL MAP",new Vector3(-43.4f,2.4f,-74.3f),Vector3.back,2.2f,1.4f,2f,.45f,true),
            new Spec("lookout","LOOKOUT\nREPORT ALL LEAKS",new Vector3(-88f,6.7f,-4.11f),Vector3.back,1.4f,1f,6.7f,.30f,true),
            new Spec("ghostwriter","THE GHOSTWRITER",new Vector3(81.9f,2.92f,-27f),Vector3.left,2.6f,.42f,2.92f,1.1f,false),
            new Spec("platinum","PLATINUM CABIN",new Vector3(81.9f,2.92f,9f),Vector3.left,2.6f,.42f,2.92f,1.1f,false),
            new Spec("vocal_booth","THE VOCAL BOOTH",new Vector3(81.9f,2.92f,-9f),Vector3.left,2.6f,.42f,2.92f,1.1f,false),
            new Spec("hit_factory","THE HIT FACTORY",new Vector3(81.9f,2.92f,27f),Vector3.left,2.6f,.42f,2.92f,1.1f,false),
            new Spec("ranger_station","RANGER STATION",new Vector3(-35.9f,2.85f,-78f),Vector3.right,2.6f,.4f,2.85f,.9f,false),
            new Spec("boathouse","BOATHOUSE",new Vector3(0,4f,-50.12f),Vector3.back,3f,.6f,4f,1.2f,false),
            new Spec("generator","IF THE LIGHTS GO OUT\nRUN",new Vector3(-60.34f,2f,-61f),Vector3.right,1.4f,.5f,2f,.3f,false),
            new Spec("lifeguard","NO LIFEGUARD\nON DUTY",new Vector3(-6.08f,2.15f,-26.8f),Vector3.right,.8f,.36f,2.15f,.35f,false),
            new Spec("confessional","CONFESSIONAL",new Vector3(26.26f,2.62f,76f),Vector3.right,1.4f,.3f,2.62f,.7f,false)
        };
        [Serializable] sealed class Entry
        {
            public string key,text,error;public bool facing,visible,fits;public int changedPixels;public float textWidth,textHeight,panelWidth,panelHeight;
        }
        [Serializable] sealed class Report {public string scene;public List<Entry> signs=new List<Entry>();}

        public static void Run()
        {
            Directory.CreateDirectory(Output);ShaderUtil.allowAsyncCompilation=false;byte[] sceneBytes=File.ReadAllBytes(ScenePath);
            var scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            string structure=ExistingArtRefinement.Structure(scene),gameplay=ExistingArtRefinement.Gameplay(scene);
            var texts=ExistingFixtureRefinement.All<TextMesh>(scene);
            var resolved=Signs.Select(s=>texts.Single(t=>t.text==s.text && Vector3.Distance(t.transform.position,s.pos)<.1f)).ToArray();
            foreach(var text in resolved)if(text.font)text.font.RequestCharactersInTexture(text.text,text.fontSize,text.fontStyle);
            Color sky=RenderSettings.ambientSkyColor,eq=RenderSettings.ambientEquatorColor,ground=RenderSettings.ambientGroundColor,fog=RenderSettings.fogColor;
            float reflection=RenderSettings.reflectionIntensity,density=RenderSettings.fogDensity;var sun=RenderSettings.sun;float sunIntensity=sun?sun.intensity:0;
            const int width=960,height=600;var go=new GameObject("Temporary existing sign audit camera");var camera=go.AddComponent<Camera>();
            camera.enabled=false;camera.allowHDR=true;camera.allowMSAA=false;camera.fieldOfView=42;camera.nearClipPlane=.03f;camera.farClipPlane=250;
            camera.clearFlags=CameraClearFlags.Skybox;go.AddComponent<UniversalAdditionalCameraData>().renderPostProcessing=true;
            var target=RenderTexture.GetTemporary(width,height,24,RenderTextureFormat.ARGB32);var previous=RenderTexture.active;var report=new Report{scene=ScenePath};
            Color32[] Render(string path)
            {
                camera.targetTexture=target;var request=new RenderPipeline.StandardRequest{destination=target};
                for(int frame=0;frame<2;frame++)if(RenderPipeline.SupportsRenderRequest(camera,request))RenderPipeline.SubmitRenderRequest(camera,request);else camera.Render();
                RenderTexture.active=target;var image=new Texture2D(width,height,TextureFormat.RGB24,false);
                try{image.ReadPixels(new Rect(0,0,width,height),0,0);image.Apply();var pixels=image.GetPixels32();if(path!=null)File.WriteAllBytes(path,image.EncodeToPNG());return pixels;}
                finally{Object.DestroyImmediate(image);}
            }
            try
            {
                bool? indoorState=null;
                for(int i=0;i<Signs.Length;i++)
                {
                    var spec=Signs[i];var text=resolved[i];var renderer=text.GetComponent<MeshRenderer>();var entry=new Entry{key=spec.key,text=spec.text,panelWidth=spec.width,panelHeight=spec.height};report.signs.Add(entry);
                    try
                    {
                        if(indoorState!=spec.indoor)
                        {
                            indoorState=spec.indoor;
                            if(spec.indoor)
                            {
                                float gain=PlayerSettingsData.DefaultBrightness;var indoor=NightLightingRules.Indoor;
                                RenderSettings.ambientSkyColor=indoor.sky*gain;RenderSettings.ambientEquatorColor=indoor.equator*gain;RenderSettings.ambientGroundColor=indoor.ground*gain;
                                RenderSettings.reflectionIntensity=Mathf.Clamp01(reflection*gain);RenderSettings.fogColor=indoor.fogColor;RenderSettings.fogDensity=indoor.fogDensity;
                                if(sun)sun.intensity=sunIntensity*NightLightingRules.MoonGain;
                            }
                            else
                            {
                                RenderSettings.ambientSkyColor=sky;RenderSettings.ambientEquatorColor=eq;RenderSettings.ambientGroundColor=ground;RenderSettings.reflectionIntensity=reflection;
                                RenderSettings.fogColor=fog;RenderSettings.fogDensity=density;if(sun)sun.intensity=sunIntensity;
                            }
                            DynamicGI.UpdateEnvironment();
                        }
                        if(!renderer || !renderer.enabled || !text.gameObject.activeInHierarchy || !text.font)throw new InvalidOperationException("Sign is not active or has no font");
                        entry.facing=Vector3.Dot(-text.transform.forward,spec.side)>.99f;
                        float distance=spec.width>0?Mathf.Max(.85f,spec.width*1.15f):(spec.key=="make_the_brand"?3f:2.1f);
                        camera.transform.position=spec.pos+spec.side*distance+Vector3.down*spec.drop;camera.transform.LookAt(spec.pos);
                        var visiblePixels=Render(Output+"/"+spec.key+".png");var bounds=renderer.bounds;
                        entry.textWidth=Mathf.Abs(spec.side.x)>.5f?bounds.size.z:bounds.size.x;entry.textHeight=bounds.size.y;
                        float horizontal=Mathf.Abs(spec.side.x)>.5f?bounds.center.z:bounds.center.x;float center=Mathf.Abs(spec.side.x)>.5f?spec.pos.z:spec.pos.x;
                        entry.fits=spec.width<=0 || (horizontal-entry.textWidth*.5f>=center-spec.width*.5f-.005f && horizontal+entry.textWidth*.5f<=center+spec.width*.5f+.005f &&
                            bounds.min.y>=spec.boardY-spec.height*.5f-.005f && bounds.max.y<=spec.boardY+spec.height*.5f+.005f);
                        bool enabled=renderer.enabled;Color32[] without;
                        try{renderer.enabled=false;without=Render(null);}finally{renderer.enabled=enabled;}
                        var corners=new[]{bounds.min,bounds.max,new Vector3(bounds.min.x,bounds.min.y,bounds.max.z),new Vector3(bounds.min.x,bounds.max.y,bounds.min.z),
                            new Vector3(bounds.min.x,bounds.max.y,bounds.max.z),new Vector3(bounds.max.x,bounds.min.y,bounds.min.z),new Vector3(bounds.max.x,bounds.min.y,bounds.max.z),new Vector3(bounds.max.x,bounds.max.y,bounds.min.z)};
                        var projected=corners.Select(camera.WorldToScreenPoint).ToArray();int x0=Mathf.Clamp(Mathf.FloorToInt(projected.Min(p=>p.x))-4,0,width-1),x1=Mathf.Clamp(Mathf.CeilToInt(projected.Max(p=>p.x))+4,0,width-1);
                        int y0=Mathf.Clamp(Mathf.FloorToInt(projected.Min(p=>p.y))-4,0,height-1),y1=Mathf.Clamp(Mathf.CeilToInt(projected.Max(p=>p.y))+4,0,height-1);
                        for(int y=y0;y<=y1;y++)for(int x=x0;x<=x1;x++){int n=y*width+x;var a=visiblePixels[n];var b=without[n];if(Mathf.Abs(a.r-b.r)+Mathf.Abs(a.g-b.g)+Mathf.Abs(a.b-b.b)>24)entry.changedPixels++;}
                        entry.visible=entry.changedPixels>=20;
                    }
                    catch(Exception ex){entry.error=ex.ToString();}
                }
                File.WriteAllText(Output+"/audit.json",JsonUtility.ToJson(report,true));
            }
            finally
            {
                RenderSettings.ambientSkyColor=sky;RenderSettings.ambientEquatorColor=eq;RenderSettings.ambientGroundColor=ground;RenderSettings.reflectionIntensity=reflection;
                RenderSettings.fogColor=fog;RenderSettings.fogDensity=density;if(sun)sun.intensity=sunIntensity;DynamicGI.UpdateEnvironment();
                RenderTexture.active=previous;camera.targetTexture=null;RenderTexture.ReleaseTemporary(target);Object.DestroyImmediate(go);
                if(ExistingArtRefinement.Structure(scene)!=structure || ExistingArtRefinement.Gameplay(scene)!=gameplay || !File.ReadAllBytes(ScenePath).SequenceEqual(sceneBytes))
                    throw new InvalidOperationException("Sign audit changed scene/gameplay components");
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            }
        }

        public static void PreviewReadability()
        {
            ShaderUtil.allowAsyncCompilation=false;var scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            string structure=ExistingArtRefinement.Structure(scene),gameplay=ExistingArtRefinement.Gameplay(scene);
            Color sky=RenderSettings.ambientSkyColor,eq=RenderSettings.ambientEquatorColor,ground=RenderSettings.ambientGroundColor,fog=RenderSettings.fogColor;
            float reflection=RenderSettings.reflectionIntensity,density=RenderSettings.fogDensity;var sun=RenderSettings.sun;float sunIntensity=sun?sun.intensity:0;
            var log=new System.Text.StringBuilder();
            try
            {
                foreach(string key in new[]{"lookout","ranger_station"})
                {
                    var spec=Signs.Single(s=>s.key==key);var text=ExistingFixtureRefinement.All<TextMesh>(scene).Single(t=>t.text==spec.text && Vector3.Distance(t.transform.position,spec.pos)<.1f);
                    var position=text.transform.localPosition;float size=text.characterSize;
                    try
                    {
                        if(spec.indoor)
                        {
                            float gain=PlayerSettingsData.DefaultBrightness;var indoor=NightLightingRules.Indoor;
                            RenderSettings.ambientSkyColor=indoor.sky*gain;RenderSettings.ambientEquatorColor=indoor.equator*gain;RenderSettings.ambientGroundColor=indoor.ground*gain;
                            RenderSettings.reflectionIntensity=Mathf.Clamp01(reflection*gain);RenderSettings.fogColor=indoor.fogColor;RenderSettings.fogDensity=indoor.fogDensity;
                            if(sun)sun.intensity=sunIntensity*NightLightingRules.MoonGain;
                        }
                        else
                        {
                            RenderSettings.ambientSkyColor=sky;RenderSettings.ambientEquatorColor=eq;RenderSettings.ambientGroundColor=ground;RenderSettings.reflectionIntensity=reflection;
                            RenderSettings.fogColor=fog;RenderSettings.fogDensity=density;if(sun)sun.intensity=sunIntensity;
                        }
                        DynamicGI.UpdateEnvironment();
                        if(key=="lookout"){text.transform.localPosition=position+Vector3.left*.05f;text.characterSize=.0125f;}
                        else{text.transform.localPosition=position+Vector3.up*.035f;text.characterSize=.0238f;}
                        float distance=Mathf.Max(.85f,spec.width*1.15f);Vector3 eye=spec.pos+spec.side*distance+Vector3.down*spec.drop;
                        ExistingArtRefinement.CaptureTo(eye,spec.pos,Output+"/"+key+"_readability_preview.png",42);
                        log.AppendLine(key+"|"+text.transform.localPosition.ToString("F6")+"|"+text.characterSize.ToString("R",System.Globalization.CultureInfo.InvariantCulture)+"|"+text.GetComponent<MeshRenderer>().bounds);
                    }
                    finally{text.transform.localPosition=position;text.characterSize=size;}
                }
                foreach(var style in new[]{
                    (key:"hit_factory",font:"BarlowCondensed-SemiBold",size:.027929688f,color:new Color(1f,.70f,.27f)),
                    (key:"platinum",font:"HollywoodEstate-Bold",size:.0215f,color:new Color(.82f,.90f,1f)),
                    (key:"vocal_booth",font:"BarlowCondensed-SemiBold",size:.027929688f,color:new Color(1f,.62f,.60f)),
                    (key:"ghostwriter",font:"HollywoodEstate-Bold",size:.019f,color:new Color(.93f,.86f,.72f))})
                {
                    var spec=Signs.Single(s=>s.key==style.key);var text=ExistingFixtureRefinement.All<TextMesh>(scene).Single(t=>t.text==spec.text && Vector3.Distance(t.transform.position,spec.pos)<.1f);
                    var renderer=text.GetComponent<MeshRenderer>();var oldFont=text.font;var oldMaterial=renderer.sharedMaterial;var oldColor=text.color;float oldSize=text.characterSize;
                    try
                    {
                        var face=Resources.Load<Font>("WorldTypography/"+style.font);if(!face)throw new InvalidOperationException("Missing existing nameplate font");
                        text.font=face;text.characterSize=style.size;text.color=style.color;face.RequestCharactersInTexture(text.text,text.fontSize,text.fontStyle);
                        renderer.sharedMaterial=WorldTypography.MaterialFor(face);
                        float distance=Mathf.Max(.85f,spec.width*1.15f);Vector3 eye=spec.pos+spec.side*distance+Vector3.down*spec.drop;
                        ExistingArtRefinement.CaptureTo(eye,spec.pos,Output+"/"+style.key+"_style_preview.png",42);
                        Color32 c=style.color;uint rgba=(uint)(c.r|(c.g<<8)|(c.b<<16)|(c.a<<24));
                        log.AppendLine(style.key+"|"+face.name+"|"+style.size.ToString("R",System.Globalization.CultureInfo.InvariantCulture)+"|"+rgba+"|"+renderer.bounds);
                    }
                    finally{text.font=oldFont;text.characterSize=oldSize;text.color=oldColor;renderer.sharedMaterial=oldMaterial;}
                }
                File.WriteAllText(Output+"/readability-preview.txt",log.ToString());
            }
            finally
            {
                RenderSettings.ambientSkyColor=sky;RenderSettings.ambientEquatorColor=eq;RenderSettings.ambientGroundColor=ground;RenderSettings.reflectionIntensity=reflection;
                RenderSettings.fogColor=fog;RenderSettings.fogDensity=density;if(sun)sun.intensity=sunIntensity;DynamicGI.UpdateEnvironment();
                if(ExistingArtRefinement.Structure(scene)!=structure || ExistingArtRefinement.Gameplay(scene)!=gameplay)throw new InvalidOperationException("Readability preview changed scene/gameplay components");
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            }
        }
    }
}
#endif
