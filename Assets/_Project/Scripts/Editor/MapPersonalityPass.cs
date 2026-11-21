#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ProjectHollywood.Gameplay;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;

namespace ProjectHollywood.Editor
{
    /// <summary>Small authored scenes on existing worktops and walls, without changing traversable geometry.</summary>
    public static class MapPersonalityPass
    {
        const string Art="Assets/_Project/Art/MapPersonality";
        const string Output="Recordings/MapPersonality_2026-11-09";
        const string RootName="District personality — authored details";
        static readonly List<string> Log=new List<string>();
        static string SceneKey;
        static Material Black,Metal,Brass,Paper,Red,Teal,Wood,Cloth,Blue,White;

        [MenuItem("ProjectHollywood/Art/Dress map personality corners")]
        public static void Build()
        {
            Directory.CreateDirectory(Art+"/Meshes");Directory.CreateDirectory(Art+"/Materials");Directory.CreateDirectory(Output+"/Backups");AssetDatabase.Refresh();
            ShaderUtil.allowAsyncCompilation=false;Prepare();Log.Clear();
            foreach(string name in new[]{"AfterParty","CristalLake","FreakwoodHills","WhiteParty"})
            {
                SceneKey=name;string path="Assets/_Project/Scenes/"+name+".unity";
                var scene=EditorSceneManager.OpenScene(path,OpenSceneMode.Single);Physics.SyncTransforms();
                string backup=Output+"/Backups/"+name+".unity";if(!File.Exists(backup))File.Copy(path,backup);
                var signature=Collision(scene);int networks=All<NetworkObject>(scene).Length;
                foreach(var old in scene.GetRootGameObjects().Where(g=>g.name==RootName))Object.DestroyImmediate(old);
                var root=new GameObject(RootName).transform;
                if(name=="AfterParty")
                {
                    Vignette(root,"DJ booth",new Vector3(4,Surface(4,52,1.8f,2.2f),52),0,DJ,
                        new Vector3(3.1f,3.0f,49.9f),new Vector3(4,2.13f,52));
                    Vignette(root,"Backstage memories",new Vector3(.35f,2.45f,53.79f),0,Backstage,
                        new Vector3(.2f,2.5f,50.4f),new Vector3(.35f,2.5f,53.79f));
                }
                if(name=="CristalLake")
                {
                    Vignette(root,"Boathouse repair bench",new Vector3(8.45f,Surface(8.45f,-47.15f,1.05f,1.5f),-47.15f),90,BoatBench,
                        new Vector3(6.65f,1.92f,-47.85f),new Vector3(8.43f,1.4f,-47.15f));
                    Vignette(root,"Boathouse key and rope rack",new Vector3(8.68f,2.13f,-49.02f),90,BoatRack,
                        new Vector3(6.2f,1.9f,-48.3f),new Vector3(8.68f,2.13f,-49.02f));
                }
                if(name=="FreakwoodHills")
                    Vignette(root,"Star Maps travel memories",new Vector3(47.78f,2.4f,-49),90,TravelWall,
                        new Vector3(44.9f,1.8f,-51.6f),new Vector3(47.6f,2.3f,-49));
                if(name=="WhiteParty")
                {
                    Vignette(root,"Laundry folding in progress",new Vector3(-29.8f,Surface(-29.8f,-16.65f,.8f,1.1f),-16.65f),0,LaundryTable,
                        new Vector3(-27.9f,1.7f,-15.6f),new Vector3(-29.8f,1.05f,-16.65f));
                    Vignette(root,"Lost sock collection",new Vector3(-33.5f,1.95f,-18.48f),180,SockRack,
                        new Vector3(-31.2f,1.7f,-16.2f),new Vector3(-33.5f,1.95f,-18.48f));
                    Vignette(root,"Pizza rush pickup",new Vector3(-20.6f,Surface(-20.6f,-18,.95f,1.2f),-18),0,Pizza,
                        new Vector3(-19.1f,1.7f,-15.9f),new Vector3(-20.6f,1.3f,-18));
                }
                if(Collision(scene)!=signature||All<NetworkObject>(scene).Length!=networks)throw new InvalidOperationException("Gameplay geometry changed: "+name);
                if(root.GetComponentsInChildren<Collider>(true).Length!=0||root.GetComponentsInChildren<NetworkObject>(true).Length!=0)throw new InvalidOperationException("Cosmetic art contains gameplay components");
                foreach(var f in root.GetComponentsInChildren<MeshFilter>())if(!f.sharedMesh||!AssetDatabase.Contains(f.sharedMesh))throw new InvalidOperationException("Unsaved personality mesh");
                Log.Add(name+": existing collider identities/transforms and network object count unchanged; "+root.GetComponentsInChildren<Renderer>().Length+" cosmetic renderers.");
                EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);AssetDatabase.SaveAssets();File.WriteAllLines(Output+"/verification.txt",Log);
            }
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        }
        static T[] All<T>(Scene s) where T:Component=>s.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<T>(true)).ToArray();
        static string Collision(Scene s)=>string.Join("\n",All<Collider>(s).Select(c=>c.GetEntityId()+":"+c.enabled+":"+c.isTrigger+":"+c.transform.position.ToString("F5")+":"+c.transform.rotation.ToString("F5")+":"+c.transform.lossyScale.ToString("F5")).OrderBy(x=>x));
        static float Surface(float x,float z,float low,float high)
        {
            var hits=Physics.RaycastAll(new Vector3(x,high+.4f,z),Vector3.down,high-low+.6f,~0,QueryTriggerInteraction.Ignore);
            var valid=hits.Where(h=>h.normal.y>.85f&&h.point.y>=low&&h.point.y<=high).OrderByDescending(h=>h.point.y).ToArray();
            if(valid.Length==0)throw new InvalidOperationException($"No existing worktop at {x},{z}");
            Log.Add($"{SceneKey}: worktop support at {x},{z}, y={valid[0].point.y:F3}, {valid[0].collider.name}");return valid[0].point.y+.008f;
        }
        static void Prepare()
        {
            Black=Mat("Rubber and powder coat",new Color(.025f,.03f,.04f),.28f);
            Metal=Mat("Brushed aluminium",new Color(.46f,.51f,.55f),.42f,.65f);
            Brass=Mat("Worn brass",new Color(.65f,.43f,.19f),.33f,.5f);
            Paper=Mat("Warm paper",new Color(.87f,.80f,.63f),.15f);
            Red=Mat("Touring red",new Color(.48f,.045f,.055f),.3f);
            Teal=Mat("Marine enamel",new Color(.025f,.29f,.29f),.42f);
            Blue=Mat("Laundry blue",new Color(.12f,.29f,.5f),.3f);
            White=Mat("Cream enamel",new Color(.86f,.87f,.8f),.45f);
            Wood=Mat("Aged timber",new Color(.38f,.24f,.12f),.25f);
            Cloth=Mat("Woven linen",new Color(.65f,.54f,.36f),.08f);
            var planks=AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/CristalLake/Generated/Materials/CL_WeatheredPlanks.mat");
            if(planks&&planks.HasProperty("_BaseMap")){Wood.SetTexture("_BaseMap",planks.GetTexture("_BaseMap"));EditorUtility.SetDirty(Wood);}
        }
        static Material Mat(string name,Color color,float smooth,float metallic=0)
        {
            string path=Art+"/Materials/"+name+".mat";var m=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(!m){m=new Material(Shader.Find("Universal Render Pipeline/Lit"));AssetDatabase.CreateAsset(m,path);}
            m.SetColor("_BaseColor",color);m.SetFloat("_Smoothness",smooth);m.SetFloat("_Metallic",metallic);m.enableInstancing=true;EditorUtility.SetDirty(m);return m;
        }
        static void Vignette(Transform parent,string name,Vector3 at,float yaw,Action<Transform> build,Vector3 eye,Vector3 target)
        {
            string key=SceneKey+"_"+name.Replace(" ","_");
            if(!File.Exists(Output+"/"+key+"_before.png"))Capture(eye,target,Output+"/"+key+"_before.png");
            var root=new GameObject(name).transform;root.SetParent(parent,false);root.SetPositionAndRotation(at,Quaternion.Euler(0,yaw,0));
            build(root);Batch(root,key);Capture(eye,target,Output+"/"+key+"_after.png");
            Log.Add(SceneKey+" / "+name+": wall/worktop scene dressed and photographed.");
        }

        static void DJ(Transform r)
        {
            foreach(float x in new[]{-.84f,.84f})
            {
                Box(r,"Turntable case",new Vector3(x,.055f,0),new Vector3(.68f,.11f,.64f),Black,.025f);
                Box(r,"Metal deck",new Vector3(x,.116f,0),new Vector3(.63f,.018f,.59f),Metal,.008f);
                Disc(r,new Vector3(x-.025f,.135f,.015f),.25f,.025f,Black);
                for(int j=0;j<4;j++)Ring(r,new Vector3(x-.025f,.15f,.015f),.12f+j*.033f,.0018f,Metal,true);
                Disc(r,new Vector3(x-.025f,.151f,.015f),.065f,.005f,x<0?Red:Teal);
                Disc(r,new Vector3(x-.025f,.160f,.015f),.012f,.015f,Brass);
                Line(r,new Vector3(x+.245f,.15f,.19f),new Vector3(x+.20f,.20f,.04f),.009f,Metal);
                Line(r,new Vector3(x+.20f,.20f,.04f),new Vector3(x+.08f,.18f,-.06f),.009f,Metal);
                Box(r,"Cartridge",new Vector3(x+.08f,.17f,-.06f),new Vector3(.035f,.025f,.06f),Red,.004f);
                Box(r,"Start button",new Vector3(x-.26f,.134f,-.23f),new Vector3(.05f,.018f,.05f),White,.005f);
                Box(r,"Pitch lane",new Vector3(x+.26f,.13f,-.12f),new Vector3(.012f,.008f,.22f),Black,.002f);
            }
            Box(r,"Mixer",new Vector3(0,.065f,.015f),new Vector3(.46f,.13f,.61f),Black,.02f);
            for(int i=0;i<4;i++)for(int j=0;j<3;j++)Disc(r,new Vector3(-.15f+i*.10f,.15f,.19f-j*.095f),.018f,.035f,j==0?Red:Metal);
            for(int i=0;i<3;i++){Box(r,"Fader track",new Vector3(-.12f+i*.12f,.135f,-.14f),new Vector3(.012f,.008f,.15f),Metal,.002f);Box(r,"Fader cap",new Vector3(-.12f+i*.12f,.15f,-.16f+i*.035f),new Vector3(.055f,.025f,.03f),White,.004f);}
            for(int i=0;i<8;i++)Box(r,"Meter segment",new Vector3(-.20f,.145f,-.12f+i*.028f),new Vector3(.018f,.009f,.014f),i<6?Teal:Red,.002f);
            Cable(r,new Vector3(-1.13f,.025f,.31f),.11f,3,Black,true);
            Cup(r,new Vector3(1.24f,0,.30f),.045f,White);
            Box(r,"Cue sheet",new Vector3(-.42f,.005f,-.30f),new Vector3(.18f,.008f,.23f),Paper,.002f);
        }
        static void Backstage(Transform r)
        {
            Box(r,"Worn bulletin backing",Vector3.zero,new Vector3(2.65f,1.15f,.075f),Black,.035f);
            Flyer(r,new Vector3(-.80f,.09f,-.06f),new Vector2(.65f,.80f),Red,"AFTER\nDARK",-7);
            Flyer(r,new Vector3(0,.01f,-.075f),new Vector2(.65f,.87f),Paper,"ONE MORE\nTAKE",4);
            Flyer(r,new Vector3(.80f,-.04f,-.09f),new Vector2(.58f,.72f),Teal,"ENCORE?",-3);
            for(int i=0;i<4;i++){Box(r,"Torn tape",new Vector3(-1.09f+i*.72f,.46f,-.12f),new Vector3(.16f,.045f,.014f),Cloth,.002f,new Vector3(0,0,i*9-12));}
            for(int i=0;i<3;i++){Disc(r,new Vector3(-1.18f+i*.11f,-.43f,-.09f),.035f,.02f,Metal,new Vector3(90,0,0));}
        }
        static void BoatBench(Transform r)
        {
            // Local x follows the workbench's long side; its narrow cross section stays clear of the oil pickup.
            Box(r,"Repair mat",new Vector3(0,.01f,0),new Vector3(.85f,.02f,.46f),Black,.015f);
            Box(r,"Portable marine radio",new Vector3(-.27f,.12f,.04f),new Vector3(.17f,.22f,.13f),Teal,.025f);
            Box(r,"Radio dial",new Vector3(-.27f,.17f,-.032f),new Vector3(.11f,.055f,.012f),Paper,.004f);
            for(int i=0;i<5;i++)Box(r,"Speaker slot",new Vector3(-.31f+i*.02f,.08f,-.034f),new Vector3(.007f,.055f,.012f),Black,.002f);
            Line(r,new Vector3(-.32f,.23f,.07f),new Vector3(-.34f,.43f,.07f),.006f,Metal);
            Disc(r,new Vector3(.17f,.08f,.02f),.09f,.16f,Wood);
            for(int i=0;i<7;i++)Ring(r,new Vector3(.17f,.025f+i*.018f,.02f),.092f,.008f,Cloth,true);
            Disc(r,new Vector3(.17f,.008f,.02f),.12f,.015f,Wood);Disc(r,new Vector3(.17f,.17f,.02f),.12f,.015f,Wood);
            Line(r,new Vector3(.04f,.024f,-.12f),new Vector3(-.10f,.024f,-.10f),.008f,Metal);
            Box(r,"Tool grip",new Vector3(-.14f,.025f,-.10f),new Vector3(.12f,.035f,.035f),Red,.01f);
            Cup(r,new Vector3(.34f,0,.12f),.045f,White);
            Box(r,"Folded lake chart",new Vector3(.02f,.027f,-.14f),new Vector3(.16f,.008f,.12f),Paper,.002f);
        }
        static void BoatRack(Transform r)
        {
            Box(r,"Slatted repair board",Vector3.zero,new Vector3(1.5f,.88f,.055f),Wood,.018f);
            for(int y=0;y<5;y++)for(int x=0;x<12;x++)Disc(r,new Vector3(-.66f+x*.12f,-.34f+y*.16f,-.034f),.008f,.008f,Black,new Vector3(90,0,0));
            Cable(r,new Vector3(-.43f,.02f,-.09f),.23f,4,Cloth,false);
            for(int i=0;i<3;i++)
            {
                float x=.02f+i*.23f;Line(r,new Vector3(x,.27f,-.04f),new Vector3(x,.27f,-.12f),.012f,Metal);
                Ring(r,new Vector3(x,.20f,-.14f),.045f,.008f,Brass,false);
                Box(r,"Numbered key tag",new Vector3(x,.09f,-.14f),new Vector3(.12f,.17f,.026f),i==0?Teal:Red,.025f);
                Type(r,(i+3).ToString("D2"),new Vector3(x,.09f,-.158f),.09f,.10f,Color.white);
                Line(r,new Vector3(x,-.05f,-.13f),new Vector3(x,-.18f,-.13f),.009f,Brass);
                Box(r,"Key teeth",new Vector3(x+.018f,-.16f,-.13f),new Vector3(.04f,.055f,.014f),Brass,.002f);
            }
        }
        static void TravelWall(Transform r)
        {
            Box(r,"Travel-memory shadowbox",Vector3.zero,new Vector3(2.0f,1.90f,.10f),Wood,.04f);
            Box(r,"Map paper",new Vector3(0,0,-.065f),new Vector3(1.86f,1.76f,.018f),Paper,.006f);
            var mapInk=Mat("Map sea",new Color(.15f,.34f,.39f),.15f);
            for(int i=0;i<6;i++)Box(r,"Street grid",new Vector3(-.60f+i*.23f,-.02f,-.083f),new Vector3(.009f,1.0f,.006f),Cloth,.001f);
            for(int i=0;i<5;i++)Box(r,"Street grid",new Vector3(0,-.47f+i*.23f,-.083f),new Vector3(1.4f,.009f,.006f),Cloth,.001f);
            var stops=new[]{new Vector3(-.60f,-.32f,-.095f),new Vector3(-.3f,.14f,-.095f),new Vector3(.03f,-.05f,-.095f),new Vector3(.38f,.37f,-.095f),new Vector3(.62f,.20f,-.095f)};
            for(int i=0;i<stops.Length;i++){Disc(r,stops[i],.03f,.025f,Red,new Vector3(90,0,0));if(i>0)Line(r,stops[i-1],stops[i],.006f,Red);}
            Box(r,"Ocean panel",new Vector3(.60f,-.30f,-.09f),new Vector3(.27f,.40f,.01f),mapInk,.01f);
            Flyer(r,new Vector3(-.47f,.27f,-.13f),new Vector2(.32f,.38f),Teal,"LA",-12);
            Flyer(r,new Vector3(.31f,-.28f,-.14f),new Vector2(.34f,.36f),Red,"NYC",8);
            Box(r,"Keepsake ledge",new Vector3(0,-.70f,-.13f),new Vector3(1.8f,.065f,.25f),Wood,.018f);
            for(int i=0;i<4;i++)
            {
                float x=-.60f+i*.38f;Disc(r,new Vector3(x,-.62f,-.17f),.075f,.10f,i%2==0?Teal:Red);
                Box(r,"Tiny keepsake skyline",new Vector3(x,-.50f,-.17f),new Vector3(.07f,.16f,.06f),Brass,.004f);
                Ring(r,new Vector3(x,-.50f,-.17f),.11f,.008f,Metal,false);
            }
        }
        static void LaundryTable(Transform r)
        {
            Basket(r,new Vector3(.37f,0,.16f));
            for(int i=0;i<3;i++)
            {
                var color=i%2==0?Blue:Cloth;Box(r,"Folded towel",new Vector3(-.31f,.035f+i*.064f,-.05f),new Vector3(.44f,.065f,.36f),color,.027f);
                for(int j=0;j<3;j++)Box(r,"Woven towel stripe",new Vector3(-.43f+j*.065f,.070f+i*.064f,-.05f),new Vector3(.018f,.003f,.33f),White,.001f);
            }
            var magazine=new GameObject("Magazine left open").transform;magazine.SetParent(r,false);magazine.localPosition=new Vector3(-.32f,.012f,.43f);magazine.localEulerAngles=new Vector3(0,8,0);
            Box(magazine,"Left page",new Vector3(-.108f,0,0),new Vector3(.21f,.014f,.28f),Paper,.003f);
            Box(magazine,"Right page",new Vector3(.108f,0,0),new Vector3(.21f,.014f,.28f),Paper,.003f);
            Box(magazine,"Binding crease",new Vector3(0,.008f,0),new Vector3(.008f,.003f,.27f),Wood,.001f);
            Box(magazine,"Magazine art panel",new Vector3(-.108f,.009f,-.035f),new Vector3(.17f,.002f,.14f),Red,.001f);
            var masthead=Type(magazine,"NIGHT SHIFT",new Vector3(.108f,.012f,-.10f),.18f,.045f,new Color(.1f,.1f,.12f));masthead.transform.localEulerAngles=new Vector3(90,0,0);
            for(int i=0;i<7;i++)Box(magazine,"Printed paragraph",new Vector3(.108f,.010f,-.04f+i*.023f),new Vector3(i==6?.09f:.17f,.002f,.004f),Black,.001f);
            Cup(r,new Vector3(.53f,0,-.28f),.045f,Red);
            Box(r,"Detergent carton",new Vector3(.37f,.16f,-.29f),new Vector3(.15f,.31f,.11f),Blue,.012f);
            Box(r,"Carton cream panel",new Vector3(.37f,.18f,-.35f),new Vector3(.13f,.12f,.008f),Paper,.001f);
        }
        static void Basket(Transform r,Vector3 at)
        {
            Box(r,"Basket base",at+Vector3.up*.025f,new Vector3(.48f,.05f,.36f),White,.022f);
            for(int y=0;y<4;y++)
            {
                float h=.06f+y*.055f;foreach(int s in new[]{-1,1}){Line(r,at+new Vector3(-.24f,h,s*.18f),at+new Vector3(.24f,h,s*.18f),.012f,White);Line(r,at+new Vector3(s*.24f,h,-.18f),at+new Vector3(s*.24f,h,.18f),.012f,White);}
            }
            for(int i=0;i<7;i++)foreach(int s in new[]{-1,1})Line(r,at+new Vector3(-.22f+i*.073f,.03f,s*.18f),at+new Vector3(-.22f+i*.073f,.25f,s*.18f),.009f,White);
            for(int i=0;i<5;i++)Box(r,"Rumpled laundry",at+new Vector3((i%3-1)*.11f,.13f+i*.02f,(i%2-.5f)*.15f),new Vector3(.22f,.08f,.19f),i%2==0?Blue:Cloth,.035f,new Vector3(i*4,i*28,0));
        }
        static void SockRack(Transform r)
        {
            Box(r,"Lost socks backboard",Vector3.zero,new Vector3(1.7f,.46f,.055f),Teal,.025f);
            for(int i=0;i<6;i++)
            {
                float x=-.67f+i*.27f;Box(r,"Wood clothes peg",new Vector3(x,.11f,-.06f),new Vector3(.04f,.13f,.05f),Wood,.006f);
                var mat=i%3==0?Red:i%3==1?Blue:Cloth;
                Box(r,"Unpaired sock leg",new Vector3(x,-.17f,-.09f),new Vector3(.12f,.38f,.05f),mat,.025f,new Vector3(0,0,i%2==0?-5:8));
                Box(r,"Sock toe",new Vector3(x+.035f,-.35f,-.10f),new Vector3(.19f,.13f,.06f),mat,.04f);
                Box(r,"Sock cuff",new Vector3(x,.015f,-.09f),new Vector3(.13f,.07f,.06f),White,.01f);
            }
        }
        static void Pizza(Transform r)
        {
            for(int i=0;i<3;i++)
            {
                var g=new GameObject("Takeaway box "+i).transform;g.SetParent(r,false);g.localPosition=new Vector3(-.06f,.043f+i*.085f,.01f);g.localEulerAngles=new Vector3(0,i*4-3,0);
                Box(g,"Corrugated box",Vector3.zero,new Vector3(.46f,.08f,.46f),Paper,.008f);
                Box(g,"Red lid stamp",new Vector3(0,.043f,0),new Vector3(.27f,.004f,.20f),Red,.012f);
                var text=Type(g,"NOT RAY'S",new Vector3(0,.047f,0),.24f,.07f,Color.white);text.transform.localEulerAngles=new Vector3(90,0,0);
                Box(g,"Box fold",new Vector3(0,0,-.235f),new Vector3(.37f,.022f,.008f),Cloth,.002f);
            }
            foreach(float x in new[]{.30f,.44f})
            {
                Disc(r,new Vector3(x,.08f,-.12f),.048f,.16f,x<.4f?Red:Paper);
                Disc(r,new Vector3(x,.17f,-.12f),.052f,.03f,Metal);
                for(int i=0;i<5;i++)Disc(r,new Vector3(x+Mathf.Cos(i*Mathf.PI*.4f)*.025f,.187f,-.12f+Mathf.Sin(i*Mathf.PI*.4f)*.025f),.004f,.002f,Black);
            }
            Box(r,"Rush ticket",new Vector3(.31f,.008f,.19f),new Vector3(.18f,.01f,.28f),White,.002f,new Vector3(0,-14,0));
            PizzaLight(r);
        }

        static bool PizzaLight(Transform r)
        {
            if(r.Find("Counter heat lamp"))return false;
            Box(r,"Heat lamp foot",new Vector3(-.39f,.025f,.21f),new Vector3(.18f,.05f,.18f),Metal,.02f);
            Line(r,new Vector3(-.39f,.05f,.21f),new Vector3(-.39f,.59f,.21f),.016f,Metal);
            Line(r,new Vector3(-.39f,.59f,.21f),new Vector3(-.08f,.59f,.21f),.016f,Metal);
            var shade=ModelKit.Lathe("MP_Pizza_heat_shade",new[]{new Vector2(.12f,-.055f),new Vector2(.12f,-.04f),new Vector2(.05f,.06f),new Vector2(0,.075f)},24);
            var enamel=Mat("Heat shade enamel",new Color(.34f,.035f,.025f),.35f);enamel.shader=Shader.Find("ProjectHollywood/Printed sign panel");enamel.SetColor("_EmissionColor",Color.black);EditorUtility.SetDirty(enamel);
            ModelKit.Part(r,"Red enamel heat shade",shade,enamel,new Vector3(-.08f,.53f,.21f));
            var glow=Mat("Warm lamp diffuser",new Color(1f,.66f,.3f),.4f);glow.shader=Shader.Find("ProjectHollywood/Printed sign panel");glow.SetColor("_EmissionColor",new Color(.35f,.14f,.035f));EditorUtility.SetDirty(glow);
            Disc(r,new Vector3(-.08f,.48f,.21f),.095f,.008f,glow);
            var g=new GameObject("Counter heat lamp");g.transform.SetParent(r,false);g.transform.localPosition=new Vector3(-.08f,.43f,.33f);
            var light=g.AddComponent<Light>();light.type=LightType.Point;light.color=new Color(1f,.70f,.40f);light.range=2.0f;light.intensity=.06f;light.shadows=LightShadows.None;
            return true;
        }
        public static void FinishLighting()
        {
            Prepare();SceneKey="WhiteParty";ShaderUtil.allowAsyncCompilation=false;
            var scene=EditorSceneManager.OpenScene("Assets/_Project/Scenes/WhiteParty.unity",OpenSceneMode.Single);
            string signature=Collision(scene);int networks=All<NetworkObject>(scene).Length;
            var root=scene.GetRootGameObjects().Single(g=>g.name==RootName).transform.Find("Pizza rush pickup");
            if(PizzaLight(root))Batch(root,"WhiteParty_Pizza_rush_pickup");
            if(Collision(scene)!=signature||All<NetworkObject>(scene).Length!=networks)throw new InvalidOperationException("Task lamp changed gameplay geometry");
            EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);AssetDatabase.SaveAssets();
            Capture(new Vector3(-19.1f,1.7f,-15.9f),new Vector3(-20.6f,1.3f,-18),Output+"/WhiteParty_Pizza_rush_pickup_after.png");
            File.AppendAllText(Output+"/verification.txt","WhiteParty: warm counter heat lamp added (2.5 m range, no shadows); collider and network checks passed.\n");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        }
        public static void RefineDetails()
        {
            Prepare();ShaderUtil.allowAsyncCompilation=false;
            foreach(string name in new[]{"FreakwoodHills","WhiteParty"})
            {
                SceneKey=name;var scene=EditorSceneManager.OpenScene("Assets/_Project/Scenes/"+name+".unity",OpenSceneMode.Single);
                string signature=Collision(scene);int networks=All<NetworkObject>(scene).Length;
                var parent=scene.GetRootGameObjects().Single(g=>g.name==RootName).transform;
                string child=name=="FreakwoodHills"?"Star Maps travel memories":"Pizza rush pickup";
                var old=parent.Find(child);Vector3 at=old.position;Object.DestroyImmediate(old.gameObject);
                if(name=="FreakwoodHills")Vignette(parent,child,new Vector3(47.78f,2.4f,-49),90,TravelWall,new Vector3(44.9f,1.8f,-51.6f),new Vector3(47.6f,2.3f,-49));
                else Vignette(parent,child,at,0,Pizza,new Vector3(-19.1f,1.7f,-15.9f),new Vector3(-20.6f,1.3f,-18));
                if(Collision(scene)!=signature||All<NetworkObject>(scene).Length!=networks)throw new InvalidOperationException("Detail refinement changed gameplay geometry");
                EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);AssetDatabase.SaveAssets();
                File.AppendAllText(Output+"/verification.txt",name+": refined wall fit / counter light; collision and network checks passed.\n");
            }
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        }
        public static void VerifySaved()
        {
            ShaderUtil.allowAsyncCompilation=false;
            foreach(string name in new[]{"AfterParty","CristalLake","FreakwoodHills","WhiteParty"})
            {
                var scene=EditorSceneManager.OpenScene("Assets/_Project/Scenes/"+name+".unity",OpenSceneMode.Single);
                var root=scene.GetRootGameObjects().Single(g=>g.name==RootName);
                int expected=name=="FreakwoodHills"?1:name=="WhiteParty"?3:2;
                if(root.transform.childCount!=expected||root.GetComponentsInChildren<Collider>(true).Length>0||root.GetComponentsInChildren<NetworkObject>(true).Length>0)throw new InvalidOperationException("Saved dressing structure is invalid: "+name);
                foreach(var renderer in root.GetComponentsInChildren<Renderer>(true))if(renderer.sharedMaterials.Any(m=>!m||!m.shader||m.shader.name.Contains("InternalError")))throw new InvalidOperationException("Invalid saved material: "+renderer.name);
                void Shot(string key,Vector3 eye,Vector3 target)=>Capture(eye,target,Output+"/"+name+"_"+key.Replace(" ","_")+"_after.png");
                if(name=="AfterParty")
                {Shot("DJ booth",new Vector3(3.1f,3,49.9f),new Vector3(4,2.13f,52));Shot("Backstage memories",new Vector3(.2f,2.5f,50.4f),new Vector3(.35f,2.5f,53.79f));}
                if(name=="CristalLake")
                {Shot("Boathouse repair bench",new Vector3(6.65f,1.92f,-47.85f),new Vector3(8.43f,1.4f,-47.15f));Shot("Boathouse key and rope rack",new Vector3(6.2f,1.9f,-48.3f),new Vector3(8.68f,2.13f,-49.02f));}
                if(name=="FreakwoodHills")Shot("Star Maps travel memories",new Vector3(44.9f,1.8f,-51.6f),new Vector3(47.6f,2.3f,-49));
                if(name=="WhiteParty")
                {Shot("Laundry folding in progress",new Vector3(-27.9f,1.7f,-15.6f),new Vector3(-29.8f,1.05f,-16.65f));Shot("Lost sock collection",new Vector3(-31.2f,1.7f,-16.2f),new Vector3(-33.5f,1.95f,-18.48f));Shot("Pizza rush pickup",new Vector3(-19.1f,1.7f,-15.9f),new Vector3(-20.6f,1.3f,-18));}
                File.AppendAllText(Output+"/verification.txt",name+": saved scene reloaded; owned dressing groups and materials valid; final views captured.\n");
            }
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        }

        static void Flyer(Transform r,Vector3 at,Vector2 size,Material material,string caption,float angle)
        {
            var g=new GameObject("Pinned keepsake "+caption).transform;g.SetParent(r,false);g.localPosition=at;g.localEulerAngles=new Vector3(0,0,angle);
            Box(g,"Paper",Vector3.zero,new Vector3(size.x,size.y,.014f),material,.003f);
            Type(g,caption,new Vector3(0,0,-.014f),size.x*.85f,size.y*.45f,material==Paper?new Color(.10f,.10f,.13f):Color.white);
            Disc(g,new Vector3(0,size.y*.40f,-.025f),.017f,.02f,Brass,new Vector3(90,0,0));
        }
        static TextMesh Type(Transform parent,string text,Vector3 at,float width,float height,Color color)
        {
            var g=new GameObject("Printed: "+text);g.transform.SetParent(parent,false);g.transform.localPosition=at;
            var tm=g.AddComponent<TextMesh>();tm.text=text;tm.font=Resources.Load<Font>("WorldTypography/BarlowCondensed-SemiBold");tm.fontSize=96;tm.characterSize=.02f;tm.anchor=TextAnchor.MiddleCenter;tm.alignment=TextAlignment.Center;tm.color=color;
            tm.font.RequestCharactersInTexture(text,96,FontStyle.Normal);var ren=g.GetComponent<MeshRenderer>();ren.sharedMaterial=WorldTypography.MaterialFor(tm.font);var b=ren.localBounds.size;if(b.x>0&&b.y>0)tm.characterSize*=Mathf.Min(width/b.x,height/b.y);g.AddComponent<WorldSignTypography>();ren.shadowCastingMode=ShadowCastingMode.Off;g.isStatic=true;return tm;
        }
        static void Cup(Transform r,Vector3 at,float radius,Material mat)
        {
            var mesh=ModelKit.Lathe("MP_Cup_"+radius.ToString("F3"),new[]{new Vector2(radius*.8f,0),new Vector2(radius,.015f),new Vector2(radius,.11f),new Vector2(radius*.84f,.115f),new Vector2(radius*.84f,.025f),new Vector2(0,.025f)},18);
            ModelKit.Part(r,"Enamel mug",mesh,mat,at);Disc(r,at+Vector3.up*.09f,radius*.82f,.006f,Black);
            var arc=ModelKit.Arc("MP_Mug_handle",.035f,.008f,-110,110,12,8);ModelKit.Part(r,"Mug handle",arc,mat,at+new Vector3(radius+.01f,.065f,0));
        }
        static void Cable(Transform r,Vector3 at,float radius,int turns,Material mat,bool horizontal)
        {for(int i=0;i<turns;i++)Ring(r,at+(horizontal?Vector3.up:Vector3.back)*i*.012f,radius+i*.009f,.008f,mat,horizontal);}
        static void Box(Transform r,string name,Vector3 at,Vector3 size,Material mat,float bevel,Vector3 euler=default)
        {var mesh=ModelKit.RoundedBox("MP_Box_"+size.x.ToString("F3")+"_"+size.y.ToString("F3")+"_"+size.z.ToString("F3")+"_"+bevel.ToString("F3"),size,bevel,2);ModelKit.Part(r,name,mesh,mat,at,euler);}
        static void Disc(Transform r,Vector3 at,float radius,float height,Material mat,Vector3 euler=default)
        {var mesh=ModelKit.Lathe("MP_Disc_"+radius.ToString("F3")+"_"+height.ToString("F3"),new[]{new Vector2(radius,0),new Vector2(radius,height)},20);ModelKit.Part(r,"Turned detail",mesh,mat,at,euler);}
        static void Ring(Transform r,Vector3 at,float radius,float tube,Material mat,bool horizontal)
        {var mesh=ModelKit.Arc("MP_Ring_"+radius.ToString("F3")+"_"+tube.ToString("F3"),radius,tube,0,360,32,8);ModelKit.Part(r,"Rolled rim",mesh,mat,at,horizontal?new Vector3(90,0,0):Vector3.zero);}
        static void Line(Transform r,Vector3 a,Vector3 b,float radius,Material mat)
        {float length=Vector3.Distance(a,b);var mesh=ModelKit.Rod("MP_Rod_"+radius.ToString("F3")+"_"+length.ToString("F3"),radius,length,8);var g=ModelKit.Part(r,"Fitting",mesh,mat,(a+b)*.5f);g.transform.localRotation=Quaternion.FromToRotation(Vector3.up,b-a);}
        static void Batch(Transform r,string key)
        {
            var parts=r.GetComponentsInChildren<MeshFilter>();foreach(var group in parts.GroupBy(f=>f.GetComponent<MeshRenderer>().sharedMaterial))
            {
                var mesh=new Mesh{name=key+"_"+group.Key.name};mesh.indexFormat=IndexFormat.UInt32;mesh.CombineMeshes(group.Select(f=>new CombineInstance{mesh=f.sharedMesh,transform=r.worldToLocalMatrix*f.transform.localToWorldMatrix}).ToArray(),true,true);
                string path=Art+"/Meshes/"+mesh.name+".asset";var saved=AssetDatabase.LoadAssetAtPath<Mesh>(path);if(saved){EditorUtility.CopySerialized(mesh,saved);Object.DestroyImmediate(mesh);}else{AssetDatabase.CreateAsset(mesh,path);saved=mesh;}
                ModelKit.Part(r,"Authored "+group.Key.name,saved,group.Key,Vector3.zero).isStatic=true;
            }
            foreach(var f in parts)Object.DestroyImmediate(f.gameObject);
        }
        static void Capture(Vector3 eye,Vector3 target,string path)
        {
            var g=new GameObject("Personality review camera");var camera=g.AddComponent<Camera>();camera.fieldOfView=58;camera.nearClipPlane=.03f;camera.farClipPlane=250;camera.clearFlags=CameraClearFlags.Skybox;camera.allowHDR=true;camera.transform.position=eye;camera.transform.LookAt(target);
            var rt=RenderTexture.GetTemporary(1440,900,24);camera.targetTexture=rt;camera.Render();camera.Render();var previous=RenderTexture.active;RenderTexture.active=rt;var im=new Texture2D(1440,900,TextureFormat.RGB24,false);im.ReadPixels(new Rect(0,0,1440,900),0,0);im.Apply();File.WriteAllBytes(path,im.EncodeToPNG());RenderTexture.active=previous;camera.targetTexture=null;RenderTexture.ReleaseTemporary(rt);Object.DestroyImmediate(im);Object.DestroyImmediate(g);
        }
    }
}
#endif
