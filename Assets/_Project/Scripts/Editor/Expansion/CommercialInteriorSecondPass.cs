#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Security.Cryptography;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Unity.Netcode;
using C=ProjectHollywood.Editor.Expansion.CommercialItemModels;
using MK=ProjectHollywood.Editor.ModelKit;
using Object=UnityEngine.Object;

namespace ProjectHollywood.Editor.Expansion
{
    public static class CommercialInteriorSecondPass
    {
        const string Root="16 Commercial interiors — cookline and retail products";
        public const string Output="Recordings/CommercialInteriors_SecondPass_2026-10-20";
        static readonly Color Ink=new Color(.045f,.065f,.075f);
        static Transform Restaurant,Store;
        static void Load()
        {
            CommercialInteriorReview.Load();Restaurant=CommercialInteriorReview.Restaurant;Store=CommercialInteriorReview.Store;Directory.CreateDirectory(Output);
        }
        [MenuItem("ProjectHollywood/Detroit expansion/Polish cookline and retail merchandise")]
        public static void ApplyAndCapture()
        {
            Load();var scene=Store.gameObject.scene;string path=ExpansionBuilder.ScenePath;
            var diskTime=File.GetLastWriteTimeUtc(path);string signature=Collision(scene);int networks=All(scene).Sum(t=>t.GetComponents<NetworkObject>().Length);
            if(!File.Exists(Output+"/before_kitchen.png"))Capture("before");
            foreach(var old in scene.GetRootGameObjects().Where(g=>g.name==Root))Object.DestroyImmediate(old);
            ColdPrepView("before");
            C.Folder(C.Art+"/Materials");C.Folder(C.Art+"/Meshes");
            string art=C.Art+"/Textures/RetailLabels_SecondPass.png";
            var importer=AssetImporter.GetAtPath(art) as TextureImporter;if(!importer)throw new FileNotFoundException(art);
            importer.maxTextureSize=2048;importer.mipmapEnabled=true;importer.wrapMode=TextureWrapMode.Clamp;importer.anisoLevel=4;importer.textureCompression=TextureImporterCompression.CompressedHQ;importer.SaveAndReimport();
            C.Mat("S2_Turquoise",new Color(.018f,.37f,.45f),.6f);
            C.Mat("S2_Mint",new Color(.58f,.79f,.65f),.24f);
            C.Mat("S2_Tomato",new Color(.5f,.035f,.012f),.37f);
            C.Mat("S2_Cooked",new Color(.14f,.065f,.028f),.3f);
            C.Mat("S2_Pickle",new Color(.23f,.32f,.035f),.45f);
            var root=new GameObject(Root).transform;
            var kitchen=C.Group(root,"Combover cookline details");kitchen.SetPositionAndRotation(Restaurant.position,Restaurant.rotation);
            var retail=C.Group(root,"Wal-Debt packaged merchandise");retail.SetPositionAndRotation(Store.position,Store.rotation);
            Cookline(kitchen);Merchandise(retail);C.BakeLabelsScoped("SecondPass_",kitchen,retail);
            Validate(root);
            if(Collision(scene)!=signature||All(scene).Sum(t=>t.GetComponents<NetworkObject>().Length)!=networks)throw new InvalidOperationException("Existing collision or network identity changed");
            if(File.GetLastWriteTimeUtc(path)!=diskTime)throw new InvalidOperationException("Saved scene changed externally; retry against latest scene");
            EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);AssetDatabase.SaveAssets();
            File.WriteAllText(Output+"/verification.txt",$"PASS: existing collider signature {signature} and network count {networks} unchanged. Added {root.GetComponentsInChildren<MeshRenderer>(true).Length} cosmetic renderers. No added collision/network objects.\n");
            VerifySavedAndCapture();
        }
        static System.Collections.Generic.IEnumerable<Transform> All(UnityEngine.SceneManagement.Scene scene)=>scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<Transform>(true));
        static string Collision(UnityEngine.SceneManagement.Scene scene)
        {
            string V(Vector3 v)=>$"{v.x:F5},{v.y:F5},{v.z:F5}";
            string P(Transform t){string p=t.name;while(t.parent){t=t.parent;p=t.name+"/"+p;}return p;}
            var rows=All(scene).SelectMany(t=>t.GetComponents<Collider>()).Select(c=>P(c.transform)+c.GetType().Name+c.enabled+c.isTrigger+V(c.transform.position)+V(c.transform.eulerAngles)+V(c.transform.lossyScale)+V(c.bounds.center)+V(c.bounds.size)).OrderBy(s=>s);
            using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(string.Join("\n",rows)))).Replace("-","");
        }
        static void Validate(Transform root)
        {
            if(root.GetComponentsInChildren<Collider>(true).Length!=0||root.GetComponentsInChildren<NetworkObject>(true).Length!=0||root.GetComponentsInChildren<TextMesh>(true).Length!=0)throw new InvalidOperationException("Only baked cosmetic art is allowed");
            foreach(var f in root.GetComponentsInChildren<MeshFilter>(true))if(!f.sharedMesh||!AssetDatabase.Contains(f.sharedMesh))throw new InvalidOperationException("Unsaved mesh: "+f.name);
            foreach(var r in root.GetComponentsInChildren<MeshRenderer>(true))if(r.sharedMaterials.Any(m=>!m||m.shader.name.Contains("InternalError")))throw new InvalidOperationException("Invalid material: "+r.name);
        }
        public static void VerifySavedAndCapture()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);Load();var root=Store.gameObject.scene.GetRootGameObjects().Single(g=>g.name==Root).transform;Validate(root);
            var report=new StringBuilder("PASS: saved level reloaded; every new mesh is persistent; all materials valid; zero added colliders, network objects, or TextMesh components.\n");
            foreach(var t in root.GetComponentsInChildren<Transform>().Where(t=>t.name.StartsWith("Stocked merchandise bay")))
            {
                var b=StorefrontBrandingAudit.LocalBounds(Store,t);float x=t.localPosition.x;
                if(b.min.x<x-.495f||b.max.x>x+.495f||b.min.z<8.6875f||b.max.z>9.7125f||b.min.y<.125f||b.max.y>2.03f)throw new InvalidOperationException("Merchandise exceeds existing fixture footprint: "+t.name+" "+b);
                report.AppendLine(t.name+" bounds "+b.center.ToString("F3")+" / "+b.size.ToString("F3"));
            }
            File.WriteAllText(Output+"/saved_scene_verification.txt",report.ToString());Capture("after");Debug.Log("[CommercialInteriorSecondPass] "+report);
        }
        static void Light(Transform p,string name,Vector3 at,float intensity,float range,Color colour)
        {ExpansionKit.Light(p,name,at,colour,intensity,range,LightType.Point,false);}
        static void Cookline(Transform p)
        {
            var prep=C.Group(p,"Cold prep pans and utensils",new Vector3(-3.3f,.912f,-13.05f),180);
            for(int i=0;i<2;i++)
            {
                var pan=C.Group(prep,"Gastronorm ingredient pan",new Vector3(-.22f+i*.38f,0,0));
                C.Box(pan,"Pan bottom",new Vector3(0,.012f,0),new Vector3(.29f,.024f,.24f),"Steel",.012f);
                foreach(int s in new[]{-1,1})
                {C.Box(pan,"Pan rim long",new Vector3(s*.145f,.037f,0),new Vector3(.014f,.07f,.25f),"Steel");C.Box(pan,"Pan rim short",new Vector3(0,.037f,s*.12f),new Vector3(.29f,.07f,.014f),"Steel");}
                for(int j=0;j<12;j++)
                {
                    float x=-.105f+(j%4)*.07f,z=-.072f+(j/4)*.065f;
                    C.Rod(pan,i==0?"Sliced pickle":"Tomato slice",new Vector3(x,.034f+(j%3)*.005f,z),i==0?.029f:.035f,.008f,i==0?"S2_Pickle":"S2_Tomato",new Vector3(0,0,(j%3)*5));
                }
                C.Box(pan,"Dated prep label",new Vector3(0,.039f,.129f),new Vector3(.13f,.038f,.002f),"Paper",.001f);
                C.Text(pan,i==0?"PICKLES  /  PREP 06:00":"TOMATO  /  PREP 06:00",new Vector3(0,.04f,.131f),.121f,.03f,Ink);
            }
            C.Rod(prep,"Portion tongs arm",new Vector3(-.1f,.085f,.08f),.003f,.25f,"Steel",new Vector3(86,0,-12));
            C.Rod(prep,"Portion tongs arm",new Vector3(-.08f,.085f,.08f),.003f,.25f,"Steel",new Vector3(86,0,12));
            C.Merge(prep,"S2_ColdPrep");
            var grill=C.Group(p,"Griddle service details",new Vector3(.8f,.914f,-15.33f));
            for(int i=0;i<4;i++)
            {
                var patty=C.Group(grill,"Griddled burger patty",new Vector3(-.28f+(i%2)*.22f,.016f,-.12f+(i/2)*.2f));
                MK.Part(patty,"Seared patty",MK.Lathe("CI_S2_SearedPatty",new[]{new Vector2(0,-.012f),new Vector2(.067f,-.012f),new Vector2(.078f,-.006f),new Vector2(.08f,.004f),new Vector2(.068f,.012f),new Vector2(0,.012f)},24),C.Colour("S2_Cooked"),Vector3.zero);
                for(int j=0;j<4;j++)C.Box(patty,"Seared grill mark",new Vector3(-.044f+j*.028f,.013f,0),new Vector3(.008f,.001f,.1f),"Black",.001f,new Vector3(0,18,0));
            }
            C.Box(grill,"Turner steel blade",new Vector3(.38f,.008f,.14f),new Vector3(.09f,.005f,.13f),"Steel",.004f);
            C.Rod(grill,"Turner handle",new Vector3(.38f,.018f,.29f),.012f,.18f,"Black",new Vector3(90,0,0));
            C.Merge(grill,"S2_GriddleDetails");
            var rack=C.Group(p,"Wall utensil and towel rail",new Vector3(2.8f,1.45f,-15.65f));
            C.Rod(rack,"Wall mounted rail",Vector3.zero,.009f,1.1f,"Steel",new Vector3(0,0,90));
            for(int i=0;i<4;i++)
            {float x=-.4f+i*.22f;C.Rod(rack,"Hanging tool grip",new Vector3(x,-.11f,.025f),.009f,.18f,"Black");C.Box(rack,"Stainless slotted spatula",new Vector3(x,-.245f,.025f),new Vector3(.085f,.1f,.005f),"Steel");for(int j=0;j<3;j++)C.Box(rack,"Spatula slot",new Vector3(x-.024f+j*.024f,-.245f,.028f),new Vector3(.006f,.068f,.001f),"Black",.001f);}
            C.Merge(rack,"S2_ToolRail");
            var shelf=C.Group(p,"Prep packaging shelf",new Vector3(4.8f,1.88f,-15.46f));
            C.Box(shelf,"Wall shelf",Vector3.zero,new Vector3(1.0f,.035f,.39f),"Steel");
            foreach(int s in new[]{-1,1})C.Box(shelf,"Shelf support",new Vector3(s*.39f,-.10f,-.12f),new Vector3(.025f,.2f,.2f),"Steel",.003f);
            for(int i=0;i<6;i++)C.Box(shelf,"Flat pack burger carton",new Vector3(-.29f,.028f+i*.014f,.02f),new Vector3(.26f,.012f,.24f),"Kraft",.002f);
            for(int i=0;i<2;i++)
            {var tub=C.Group(shelf,"Lidded dry ingredient tub",new Vector3(.05f+i*.24f,.018f,0));C.Box(tub,"Food storage tub",new Vector3(0,.11f,0),new Vector3(.21f,.22f,.23f),"White",.014f);C.Box(tub,"Snap lid",new Vector3(0,.226f,0),new Vector3(.225f,.018f,.245f),"Red",.009f);C.Text(tub,i==0?"BUNS\nFIFO":"SEASONING\nFIFO",new Vector3(0,.12f,.116f),.17f,.12f,Ink);}
            C.Merge(shelf,"S2_PrepShelf");
            var wash=C.Group(p,"Sink hygiene station",new Vector3(-7.8f,1.6f,-15.66f));
            for(int i=0;i<2;i++)
            {var unit=C.Group(wash,i==0?"Soap dispenser":"Paper towel dispenser",new Vector3(-.37f+i*.55f,0,0));C.Box(unit,"Wall dispenser housing",Vector3.zero,new Vector3(i==0?.16f:.32f,.25f,.1f),"White",.012f);C.Box(unit,"Dispenser inspection window",new Vector3(0,-.02f,.052f),new Vector3(.075f,.1f,.004f),"Black");if(i==1)C.Box(unit,"Towel tail",new Vector3(0,-.16f,.025f),new Vector3(.2f,.09f,.002f),"Paper",.001f);C.Text(unit,i==0?"SOAP":"TOWELS",new Vector3(0,.09f,.055f),.13f,.035f,Ink);}
            C.Merge(wash,"S2_Hygiene");
            var fridge=C.Group(p,"Refrigerator temperature card",new Vector3(7.62f,1.58f,-14.831f));
            C.Box(fridge,"Magnetic temperature log",Vector3.zero,new Vector3(.18f,.23f,.002f),"Paper",.001f);C.Text(fridge,"COMBOVER\nCOLD HOLD\n02 C\nCHECKED 06:00",new Vector3(0,0,.002f),.163f,.205f,Ink);
            C.Merge(fridge,"S2_FridgeCard");
            Light(p,"Cookline bounced task fill",new Vector3(1,2.1f,-14.25f),1.5f,4.3f,new Color(1,.87f,.69f));
            Light(p,"Cold prep bounced task fill",new Vector3(-3.3f,2.05f,-12.7f),1.2f,2.8f,new Color(.91f,.96f,1));
            Light(p,"Prep shelf front task fill",new Vector3(4.9f,2.25f,-14.4f),1.2f,2.7f,new Color(1,.91f,.78f));
            Light(p,"Hygiene task fill",new Vector3(-7.6f,2.15f,-14.7f),.95f,2.5f,new Color(.91f,.96f,1));
        }
        static Material Label(int cell)
        {
            var t=AssetDatabase.LoadAssetAtPath<Texture2D>(C.Art+"/Textures/RetailLabels_SecondPass.png");
            var m=C.Mat("S2_ProductLabel_"+cell,Color.white,.24f,0,t);m.SetTextureScale("_BaseMap",new Vector2(.48f,.48f));m.SetTextureOffset("_BaseMap",new Vector2((cell%2)*.5f+.01f,cell<2?.51f:.01f));EditorUtility.SetDirty(m);return m;
        }
        static void CurvedLabel(Transform p,string name,float radius,float y,float height,Material material)
        {
            string path=C.Art+"/Meshes/S2_Label_"+name+".asset";var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if(!mesh)
            {
                const int cols=20;var v=new Vector3[(cols+1)*2];var uv=new Vector2[v.Length];var tri=new int[cols*6];
                for(int row=0;row<2;row++)for(int i=0;i<=cols;i++){float u=i/(float)cols,a=(.5f-u)*2.35f;int n=row*(cols+1)+i;v[n]=new Vector3(Mathf.Sin(a)*radius,y+row*height,Mathf.Cos(a)*radius);uv[n]=new Vector2(u,row);}
                for(int i=0;i<cols;i++){int n=i*6;tri[n]=i;tri[n+1]=i+cols+1;tri[n+2]=i+1;tri[n+3]=i+1;tri[n+4]=i+cols+1;tri[n+5]=i+cols+2;}
                mesh=new Mesh{name="S2 curved printed "+name,vertices=v,uv=uv,triangles=tri};mesh.RecalculateNormals();mesh.RecalculateBounds();AssetDatabase.CreateAsset(mesh,path);
            }
            MK.Part(p,"Curved product label",mesh,material,Vector3.zero);
        }
        static void Product(Transform p,Vector3 at,int type,int variety,float yaw)
        {
            var g=C.Group(p,type==0?"Spin Doctor detergent":type==1?"Grate Value pantry can":"Clean Alibi soap carton",at,yaw);
            if(type==0)
            {
                MK.Part(g,"Molded detergent bottle",MK.Lathe("CI_S2_DetergentBottle",new[]{new Vector2(0,0),new Vector2(.052f,0),new Vector2(.061f,.025f),new Vector2(.062f,.18f),new Vector2(.041f,.225f),new Vector2(.025f,.24f),new Vector2(.025f,.255f),new Vector2(0,.255f)},20),C.Colour("S2_Turquoise"),Vector3.zero);
                MK.Part(g,"Measuring cap",MK.Lathe("CI_S2_MeasuringCap",new[]{new Vector2(0,0),new Vector2(.029f,0),new Vector2(.029f,.03f),new Vector2(.026f,.035f),new Vector2(0,.035f)},20),C.Colour("Yellow"),new Vector3(0,.245f,0));
                CurvedLabel(g,"Detergent",.063f,.044f,.135f,Label(0));
            }
            else if(type==1)
            {
                MK.Part(g,"Straight-sided rolled tin can",MK.Lathe("CI_S2_TinCan",new[]{new Vector2(0,0),new Vector2(.052f,0),new Vector2(.055f,.003f),new Vector2(.055f,.008f),new Vector2(.052f,.011f),new Vector2(.052f,.114f),new Vector2(.055f,.117f),new Vector2(.055f,.123f),new Vector2(.052f,.125f),new Vector2(0,.125f)},24),C.Colour("Steel"),Vector3.zero);
                MK.Part(g,"Stamped lid concentric groove",MK.Lathe("CI_S2_TinLidGroove",new[]{new Vector2(.039f,0),new Vector2(.041f,0)},24),C.Colour("Black"),new Vector3(0,.1253f,0));
                CurvedLabel(g,"PantryCan",.0528f,.017f,.097f,Label(variety%2==0?1:2));
            }
            else
            {
                C.Box(g,"Soap multipack carton",new Vector3(0,.085f,0),new Vector3(.128f,.17f,.078f),"S2_Mint",.004f);
                C.Face(g,"Printed soap carton",new Vector3(0,.085f,.040f),new Vector2(.124f,.162f),Label(3));
                C.Box(g,"Carton folded seam",new Vector3(0,.171f,0),new Vector3(.122f,.001f,.012f),"White",.0002f);
            }
        }
        static void Merchandise(Transform p)
        {
            float[] xs={-7,-3,1};string[] ids={"0193","0510","0626"};
            for(int type=0;type<3;type++)
            {
                var source=Store.GetComponentsInChildren<Transform>(true).Single(t=>t.name=="DSS_STOCK_Bay_"+ids[type]);
                foreach(var l in source.GetComponentsInChildren<LODGroup>(true))l.enabled=false;foreach(var r in source.GetComponentsInChildren<Renderer>(true))r.enabled=false;
                var bay=C.Group(p,"Stocked merchandise bay "+type,new Vector3(xs[type],0,9.2f));
                for(int side=-1;side<=1;side+=2)for(int level=0;level<5;level++)for(int depth=0;depth<2;depth++)for(int item=0;item<5;item++)
                {
                    var at=new Vector3(side*(.36f-depth*.135f),.127f+level*.375f,-.35f+item*.175f);
                    Product(bay,at,type,item+level,side*90);
                    if(type==1)Product(bay,at+new Vector3(0,.125f,0),type,item+level,side*90);
                }
                C.Merge(bay,"S2_Merchandise_"+type);
                Light(p,"Merchandise front bounce "+type,new Vector3(xs[type]+1.3f,1.8f,8.5f),.85f,3.2f,new Color(.87f,.94f,1));
            }
        }
        static void Capture(string prefix)
        {
            var views=new[]{("kitchen",Restaurant,new Vector3(-3.8f,1.65f,-13.2f),new Vector3(5.5f,1.15f,-14),70f),
                ("cookline",Restaurant,new Vector3(1.9f,1.8f,-13.9f),new Vector3(.7f,1,-15.3f),58f),
                ("coldprep",Restaurant,new Vector3(-4.4f,1.7f,-14.05f),new Vector3(-3.3f,1,-13.05f),53f),
                ("prepstorage",Restaurant,new Vector3(4.2f,1.7f,-13.8f),new Vector3(5.2f,1.55f,-15.4f),58f),
                ("household",Store,new Vector3(-5.3f,1.45f,8.4f),new Vector3(-7,1.1f,9.2f),53f),
                ("pantry",Store,new Vector3(-1.3f,1.45f,8.4f),new Vector3(-3,1.1f,9.2f),53f),
                ("homecare",Store,new Vector3(2.7f,1.45f,8.4f),new Vector3(1,1.1f,9.2f),53f)};
            foreach(var (name,frame,from,to,fov) in views)ExpansionCapture.View("../../../"+Output+"/"+prefix+"_"+name+".png",frame.TransformPoint(from),frame.TransformPoint(to),fov,1600,900,120);
        }
        static void ColdPrepView(string prefix)
        {ExpansionCapture.View("../../../"+Output+"/"+prefix+"_coldprep.png",Restaurant.TransformPoint(new Vector3(-4.4f,1.7f,-14.05f)),Restaurant.TransformPoint(new Vector3(-3.3f,1,-13.05f)),53,1600,900,120);}
    }
}
#endif
