#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;
using M = ProjectHollywood.Editor.ModelKit;
using C = ProjectHollywood.Editor.Expansion.CommercialItemModels;
using K = ProjectHollywood.Editor.Expansion.ExpansionKit;

namespace ProjectHollywood.Editor.Expansion
{
    // Details live above counters, beside walls or on existing treads. No new collision sources.
    public static class ClubHospitalityPass
    {
        public const string Output="Recordings/ClubHospitality_2026-10-21";
        const string Art="Assets/_Project/ClubAccess20261021";
        const string RootName="After Hours — hospitality and detailing";
        static Transform club,source,prior,root;
        static Material black,brass,stone,oak,amber,teal,glassGreen,glassAmber,clearGlass,paper,rubber,led;
        static readonly List<string> notes=new List<string>();
        static readonly Dictionary<string,Mesh> meshCache=new Dictionary<string,Mesh>();

        public static void Apply()
        {
            notes.Clear();meshCache.Clear();Directory.CreateDirectory(Output);
            var scene=EditorSceneManager.OpenScene(ClubAccessReview.ScenePath,OpenSceneMode.Single);
            club=scene.GetRootGameObjects().Single(g=>g.name==ClubPass.RootName).transform;
            source=scene.GetRootGameObjects().Single(g=>g.name==ExpansionMansion.RootName).transform.Find("Recovered mansion pieces (source frame)");
            prior=club.Find("After Hours — entrance, stage and architectural lighting");
            if(!prior)throw new InvalidOperationException("The accepted club access pass is required first");
            if(club.Find(RootName))Object.DestroyImmediate(club.Find(RootName).gameObject);
            root=K.Group(club,RootName);
            AssetDatabase.StartAssetEditing();
            try
            {
                Materials();
                var bar=K.Group(root,"Bar — joinery, bottles and glassware");Bar(bar);C.Merge(bar,"AH2_Bar");
                var dj=K.Group(root,"DJ — decks, LED panel and suspended speakers");DJ(dj);C.Merge(dj,"AH2_DJ");
                var route=K.Group(root,"Basement route — signs and wall lights");Wayfinding(route);C.Merge(route,"AH2_Route");
                var stair=K.Group(root,"Stair tread illumination");Treads(stair);C.Merge(stair,"AH2_Treads");
                C.BakeLabelsScoped("AfterHoursHospitality_",root);
            }
            finally {AssetDatabase.StopAssetEditing();}
            foreach(var t in root.GetComponentsInChildren<Transform>())t.gameObject.isStatic=true;
            if(root.GetComponentsInChildren<Collider>(true).Length!=0)throw new InvalidOperationException("Unexpected detail collider");
            Physics.SyncTransforms();EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);AssetDatabase.SaveAssets();
            File.WriteAllLines(Output+"/changes.txt",notes);
            Debug.Log("[ClubHospitality] Saved: "+string.Join("; ",notes));
        }

        static Material Mat(string name,Color colour,float smooth=.35f,float metallic=0)
        {
            string path=Art+"/Materials/Hospitality_"+name+".mat";
            var m=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(!m){m=new Material(Shader.Find("Universal Render Pipeline/Lit"));AssetDatabase.CreateAsset(m,path);}
            m.SetColor("_BaseColor",colour);m.SetFloat("_Smoothness",smooth);m.SetFloat("_Metallic",metallic);m.enableInstancing=true;
            EditorUtility.SetDirty(m);return m;
        }
        static void Materials()
        {
            black=Mat("satin graphite",new Color(.055f,.065f,.08f),.38f,.2f);
            brass=AssetDatabase.LoadAssetAtPath<Material>(Art+"/Materials/Club brushed champagne.mat");
            stone=AssetDatabase.LoadAssetAtPath<Material>(Art+"/Materials/Club honed dark stone.mat");
            amber=AssetDatabase.LoadAssetAtPath<Material>(Art+"/Materials/Club warm route diffuser.mat");
            teal=AssetDatabase.LoadAssetAtPath<Material>(Art+"/Materials/Club teal diffuser.mat");
            oak=Mat("smoked walnut",new Color(.16f,.105f,.075f),.3f);
            glassGreen=Mat("bottle green",new Color(.035f,.12f,.08f),.83f,.18f);
            glassAmber=Mat("amber spirits",new Color(.25f,.085f,.022f),.8f,.13f);
            clearGlass=Mat("smoked glass",new Color(.32f,.41f,.44f),.9f,.18f);
            paper=Mat("warm paper",new Color(.76f,.71f,.61f),.12f);
            rubber=Mat("rubber and vinyl",new Color(.018f,.022f,.028f),.24f,.05f);
            foreach(var path in Directory.GetFiles(Art+"/Materials","AfterHours_*MarbleTile*.mat"))
            {
                var m=AssetDatabase.LoadAssetAtPath<Material>(path.Replace('\\','/'));
                m.SetFloat("_Smoothness",.32f);m.SetFloat("_Metallic",.08f);m.SetFloat("_BumpScale",.55f);EditorUtility.SetDirty(m);
            }
            led=Mat("LED display",Color.white);
            led.shader=Shader.Find("ProjectHollywood/After Hours LED wall")??throw new InvalidOperationException("LED shader missing");
            led.SetColor("_ColorA",new Color(.1f,.85f,.77f));led.SetColor("_ColorB",new Color(.65f,.25f,1));led.SetFloat("_Speed",.65f);EditorUtility.SetDirty(led);
            foreach(var l in prior.GetComponentsInChildren<Light>())
                if(l.name=="Dance floor soft violet")l.intensity=105;
        }
        static GameObject Box(Transform g,string name,Vector3 p,Vector3 size,Material mat,float round=.008f,Vector3? euler=null)
        {
            string key=$"AH2_Box_{size.x:F3}_{size.y:F3}_{size.z:F3}_{round:F3}";
            return M.Part(g,name,Cached(key,()=>M.RoundedBox(key,size,round,2)),mat,p,euler);
        }
        static GameObject Rod(Transform g,string name,Vector3 p,float radius,float length,Material mat,Vector3? euler=null)
        {
            string key=$"AH2_Rod_{radius:F3}_{length:F3}";
            return M.Part(g,name,Cached(key,()=>M.Rod(key,radius,length,16)),mat,p,euler);
        }
        static Mesh Cached(string key,Func<Mesh> create)
        {
            // Newly created assets cannot be reloaded while imports are batched. Retain the
            // first mesh so repeated parts never replace an unimported asset and invalidate it.
            if(!meshCache.TryGetValue(key,out var mesh))meshCache[key]=mesh=create();return mesh;
        }
        static void HidePrior(params string[] names)
        {
            foreach(var r in prior.GetComponentsInChildren<MeshRenderer>())if(names.Contains(r.name))r.enabled=false;
        }
        static void Bottle(Transform g,Vector3 bottom,int variant,float size=1)
        {
            var profile=new[]{new Vector2(0,0),new Vector2(.034f,0),new Vector2(.045f,.012f),new Vector2(.045f,.17f),
                new Vector2(.042f,.20f),new Vector2(.019f,.23f),new Vector2(.017f,.285f),new Vector2(.019f,.29f),new Vector2(.019f,.305f),new Vector2(0,.305f)};
            var mesh=Cached("AH2_SpiritsBottle",()=>M.Lathe("AH2_SpiritsBottle",profile,24));
            M.Part(g,"Turned spirits bottle",mesh,variant%2==0?glassGreen:glassAmber,bottom,null,Vector3.one*size);
            Box(g,"Bottle paper label",bottom+new Vector3(0,.12f,.044f)*size,new Vector3(.046f,.064f,.002f)*size,paper,.001f);
            Rod(g,"Bottle foil",bottom+Vector3.up*(.296f*size),.020f*size,.021f*size,variant%3==0?black:brass);
        }
        static void Tumbler(Transform g,Vector3 p)
        {
            var glass=Cached("AH2_HeavyTumbler",()=>M.Lathe("AH2_HeavyTumbler",new[]{new Vector2(0,0),new Vector2(.034f,0),new Vector2(.04f,.008f),new Vector2(.042f,.102f),
                new Vector2(.037f,.102f),new Vector2(.035f,.018f),new Vector2(0,.018f)},28));
            M.Part(g,"Heavy glass tumbler",glass,clearGlass,p);
            Rod(g,"Amber drink",p+Vector3.up*.038f,.034f,.035f,glassAmber);
            Box(g,"Ice cube",p+new Vector3(.008f,.062f,.004f),Vector3.one*.024f,clearGlass,.004f,new Vector3(0,25,0));
            Rod(g,"Brass coaster",p-Vector3.up*.003f,.055f,.005f,brass);
        }
        static void Bar(Transform g)
        {
            HidePrior("Lounge drinks counter top","Bottle body","Bottle neck");
            Box(g,"Rounded marble bar top",new Vector3(-63.6f,-8.87f,8.35f),new Vector3(2.45f,.08f,.8f),stone,.035f);
            // Front trim stays within the existing counter's controller skin clearance.
            for(int i=0;i<24;i++)Box(g,"Walnut front fluting",new Vector3(-64.69f+i*.095f,-9.43f,8.707f),new Vector3(.054f,.84f,.025f),oak,.008f);
            Rod(g,"Recessed brass counter rail",new Vector3(-63.6f,-9.66f,8.735f),.015f,2.13f,brass,new Vector3(0,0,90));
            for(int i=0;i<5;i++)Bottle(g,new Vector3(-64.3f+i*.32f,-8.83f,8.18f),i,.82f+(i%3)*.06f);
            Tumbler(g,new Vector3(-64.25f,-8.825f,8.56f));Tumbler(g,new Vector3(-63.94f,-8.825f,8.56f));
            Box(g,"Linen cocktail napkins",new Vector3(-63.35f,-8.812f,8.56f),new Vector3(.17f,.025f,.15f),paper,.004f);
            // Shallow shelves on the wall behind the counter; no objects stand in the lounge aisle.
            Box(g,"Bar display back panel",new Vector3(-63.6f,-8.16f,7.625f),new Vector3(2.34f,.77f,.055f),oak,.012f);
            for(int row=0;row<2;row++)
            {
                float y=-8.54f+row*.46f;
                Box(g,"Floating walnut backbar shelf",new Vector3(-63.6f,y,7.735f),new Vector3(2.32f,.045f,.24f),oak,.008f);
                Box(g,"Concealed shelf light",new Vector3(-63.6f,y-.029f,7.85f),new Vector3(2.22f,.012f,.018f),amber,.003f);
                for(int i=0;i<7;i++)Bottle(g,new Vector3(-64.5f+i*.3f,y+.024f,7.72f),i+row,.75f+((i+row)%3)*.045f);
            }
            var light=K.Light(g,"Backbar soft light",new Vector3(-63.6f,-7.65f,8.35f),new Color(1,.76f,.48f),1.2f,3.2f);
            light.renderMode=LightRenderMode.ForcePixel;
            notes.Add("Fluted walnut bar, rounded marble counter, 19 modelled bottles, two tumblers with coasters, napkins and illuminated display shelves");
        }
        static void DJ(Transform g)
        {
            HidePrior("DJ deck","Deck meter","DJ mixer","Backlit soundwave bar","DJ console stone top");
            Box(g,"Rounded DJ worktop",new Vector3(-106.3f,-8.89f,12.1f),new Vector3(1,.08f,2.25f),stone,.035f);
            for(int deck=0;deck<2;deck++)
            {
                float z=11.5f+deck*1.2f;
                Box(g,"Deck rubber foot",new Vector3(-106.3f,-8.815f,z),new Vector3(.61f,.04f,.57f),rubber,.015f);
                Box(g,"Deck chassis",new Vector3(-106.3f,-8.78f,z),new Vector3(.59f,.045f,.55f),black,.018f);
                Rod(g,"Brushed deck platter",new Vector3(-106.3f,-8.743f,z),.205f,.025f,brass);
                Rod(g,"Vinyl platter face",new Vector3(-106.3f,-8.727f,z),.187f,.01f,rubber);
                Rod(g,"Platter centre label",new Vector3(-106.3f,-8.72f,z),.057f,.004f,paper);
                Rod(g,"Deck spindle",new Vector3(-106.3f,-8.708f,z),.007f,.02f,brass);
                for(int n=0;n<4;n++)
                    Box(g,"Performance pad",new Vector3(-106.54f,-8.75f,z-.17f+n*.11f),new Vector3(.065f,.018f,.07f),n==0?teal:brass,.007f);
                Box(g,"Pitch fader track",new Vector3(-106.07f,-8.747f,z),new Vector3(.018f,.008f,.28f),rubber,.003f);
                Box(g,"Pitch fader cap",new Vector3(-106.07f,-8.734f,z+.03f),new Vector3(.055f,.017f,.026f),brass,.004f);
            }
            Box(g,"Mixer chassis",new Vector3(-106.3f,-8.783f,12.1f),new Vector3(.55f,.08f,.42f),black,.014f);
            for(int channel=0;channel<4;channel++)
            {
                float z=11.95f+channel*.10f;
                for(int row=0;row<3;row++)Rod(g,"Mixer rotary knob",new Vector3(-106.44f+row*.08f,-8.73f,z),.013f,.035f,brass);
                Box(g,"Channel fader slot",new Vector3(-106.10f,-8.739f,z),new Vector3(.16f,.008f,.013f),rubber,.002f);
                Box(g,"Channel fader",new Vector3(-106.14f+channel*.02f,-8.725f,z),new Vector3(.025f,.02f,.06f),paper,.003f);
            }
            // One normalized-UV panel supplies the slow LED levels, with no runtime controller.
            Box(g,"LED wall recessed frame",new Vector3(-108.19f,-7.67f,12.1f),new Vector3(.08f,.80f,6.48f),black,.018f);
            C.Face(g,"Slow LED level wall",new Vector3(-108.14f,-7.67f,12.1f),new Vector2(6.30f,.66f),led,new Vector3(0,90,0));
            foreach(float z in new[]{9f,15.3f})Speaker(g,new Vector3(-100.6f,-6.70f,z));
            var sign=C.Group(g,"Console engraved venue badge",new Vector3(-105.88f,-9.28f,12.1f),90);
            C.Text(sign,"AFTER HOURS",Vector3.zero,1.28f,.13f,new Color(.72f,.8f,.78f));
            notes.Add("Detailed dual decks and four-channel mixer, slow LED level wall, suspended speakers and an engraved console badge");
        }
        static void Speaker(Transform g,Vector3 p)
        {
            var s=C.Group(g,"Suspended loudspeaker",p,90);
            Box(s,"Speaker cabinet",Vector3.zero,new Vector3(.58f,1.02f,.36f),black,.035f);
            Box(s,"Fabric grille",new Vector3(0,0,.187f),new Vector3(.51f,.91f,.025f),rubber,.02f);
            var cone=Cached("AH2_SpeakerCone",()=>M.Lathe("AH2_SpeakerCone",new[]{new Vector2(0,0),new Vector2(.06f,0),new Vector2(.14f,.035f),new Vector2(.175f,.04f),
                new Vector2(.188f,.03f),new Vector2(.19f,.015f)},32));
            M.Part(s,"Woofer cone",cone,black,new Vector3(0,-.19f,.217f),new Vector3(90,0,0));
            Rod(s,"Tweeter",new Vector3(0,.25f,.215f),.072f,.018f,brass,new Vector3(90,0,0));
            Rod(s,"Ceiling suspension",new Vector3(0,.64f,0),.015f,.26f,brass);
        }
        static void Wayfinding(Transform g)
        {
            var plaque=C.Group(g,"Lower stair landing direction",new Vector3(-31,-4.8f,29.98f),180);
            Box(plaque,"Wall sign backplate",Vector3.zero,new Vector3(1.65f,.48f,.035f),black,.025f);
            Box(plaque,"Wall sign warm edge",new Vector3(0,-.215f,.025f),new Vector3(1.53f,.012f,.012f),amber,.003f);
            C.Text(plaque,"<  AFTER HOURS",new Vector3(0,.055f,.025f),1.44f,.15f,new Color(1,.83f,.56f));
            C.Text(plaque,"BASEMENT LOUNGE",new Vector3(0,-.105f,.025f),1.1f,.065f,new Color(.65f,.7f,.72f),false);
            foreach(var (p,dir) in new[]{(new Vector3(-50.7f,-8.0f,22),Vector3.forward),(new Vector3(-55.8f,-8,21.5f),Vector3.back)})
            {
                var ray=new Ray(source.TransformPoint(p),source.TransformDirection(dir));
                var hit=Physics.RaycastAll(ray,4,~0,QueryTriggerInteraction.Ignore).Where(h=>h.collider.transform.IsChildOf(club)&&h.collider.bounds.size.y>2)
                    .OrderBy(h=>h.distance).FirstOrDefault();
                if(!hit.collider)continue;
                var f=K.Group(g,"Corridor bronze light blade");f.SetPositionAndRotation(hit.point+hit.normal*.025f,Quaternion.LookRotation(hit.normal,Vector3.up));
                Box(f,"Sconce brushed backplate",Vector3.zero,new Vector3(.15f,.63f,.035f),brass,.012f);
                Box(f,"Sconce dark hood",new Vector3(0,.025f,.022f),new Vector3(.115f,.54f,.025f),black,.006f);
                Box(f,"Sconce warm diffuser",new Vector3(0,0,.038f),new Vector3(.032f,.43f,.012f),amber,.004f);
                K.Light(f,"Sconce soft wall glow",new Vector3(0,0,.15f),new Color(1,.76f,.43f),1.7f,2.8f);
            }
            notes.Add("Wall-mounted basement direction sign and corridor bronze light blades, outside the walking lane");
        }
        static void Treads(Transform g)
        {
            int count=0;
            foreach(var (id,z) in new[]{(5074,22.9f),(5076,27.7f)})
            {
                var t=source.Cast<Transform>().Single(p=>p.name.Contains("_"+id+"__"));var collider=t.GetComponent<MeshCollider>();
                var localCenter=source.InverseTransformPoint(collider.bounds.center);float span=collider.bounds.size.z;
                var levels=new Dictionary<int,List<Vector3>>();
                for(float x=localCenter.x-span*.5f;x<=localCenter.x+span*.5f;x+=.025f)
                {
                    var ray=new Ray(source.TransformPoint(new Vector3(x,0,z)),Vector3.down);
                    if(!collider.Raycast(ray,out var h,18)||h.normal.y<.95f)continue;
                    var p=source.InverseTransformPoint(h.point);int key=Mathf.RoundToInt(p.y*100);
                    if(!levels.TryGetValue(key,out var list))levels[key]=list=new List<Vector3>();list.Add(p);
                }
                var ordered=levels.Values.Where(v=>v.Count>=3).OrderBy(v=>v.Average(p=>p.x)).ToArray();
                if(ordered.Length<3)throw new InvalidOperationException("Stair tread survey failed for "+id);
                bool rising=ordered.Last().Average(v=>v.y)>ordered.First().Average(v=>v.y);
                foreach(var level in ordered)
                {
                    float x=rising?level.Min(v=>v.x)+.025f:level.Max(v=>v.x)-.025f;
                    Box(g,"Flush stair tread nosing",new Vector3(x,level.Average(v=>v.y)+.009f,z),new Vector3(.026f,.012f,1.95f),amber,.003f);count++;
                }
            }
            notes.Add(count+" illuminated nosings measured from the actual basement stair treads");
        }

        public static void CaptureAndValidate()
        {ClubAccessReview.Output=Output;ClubAccessReview.ReviewAfter();}
        public static void ValidateMaster()
        {ClubAccessReview.Output=Output;ClubAccessReview.ValidateSavedCollisionOnly();}
        public static void Compare()
        {ClubAccessReview.Output=Output;ClubAccessReview.CaptureComparison();}
    }
}
#endif
