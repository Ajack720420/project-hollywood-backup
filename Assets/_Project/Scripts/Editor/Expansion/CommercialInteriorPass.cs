#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using C=ProjectHollywood.Editor.Expansion.CommercialItemModels;
using MK=ProjectHollywood.Editor.ModelKit;
using Object=UnityEngine.Object;

namespace ProjectHollywood.Editor.Expansion
{
    public static class CommercialInteriorPass
    {
        public const string RootName="15 Commercial interior items — Combover and Wal-Debt";
        static readonly List<string> Log=new List<string>();
        static readonly Color Ink=new Color(.08f,.1f,.13f);
        [MenuItem("ProjectHollywood/Detroit expansion/Polish restaurant and superstore items")]
        public static void ApplyAndCapture()
        {
            CommercialInteriorReview.Load();var scene=CommercialInteriorReview.Restaurant.gameObject.scene;
            ShelfGeometry(CommercialInteriorReview.Store);
            string path=ExpansionBuilder.ScenePath;var diskTime=File.GetLastWriteTimeUtc(path);
            string backup=CommercialInteriorReview.Output+"/DetroitNeighborhood.before-items.unity";if(!File.Exists(backup))File.Copy(path,backup);
            if(!File.Exists(CommercialInteriorReview.Output+"/paired_before.txt"))
            {CommercialInteriorReview.Capture("before");File.WriteAllText(CommercialInteriorReview.Output+"/paired_before.txt","Captured from the saved scene immediately before the item pass, with the same cameras as after.\n");}
            string collisionBefore=CollisionSignature(scene);
            int networks=All(scene).Sum(t=>t.GetComponents<NetworkObject>().Length);
            foreach(var old in scene.GetRootGameObjects().Where(g=>g.name==RootName))Object.DestroyImmediate(old);
            Log.Clear();C.Folder(C.Art+"/Meshes");C.Folder(C.Art+"/Materials");ImportArt();
            var root=new GameObject(RootName).transform;
            var restaurant=C.Group(root,"Combover — service, meals and drink station");restaurant.SetPositionAndRotation(CommercialInteriorReview.Restaurant.position,CommercialInteriorReview.Restaurant.rotation);
            var store=C.Group(root,"Wal-Debt — checkout and merchandise details");store.SetPositionAndRotation(CommercialInteriorReview.Store.position,CommercialInteriorReview.Store.rotation);
            Restaurant(restaurant,CommercialInteriorReview.Restaurant);Store(store,CommercialInteriorReview.Store);
            C.BakeLabels(restaurant,store);
            if(root.GetComponentsInChildren<Collider>(true).Length>0||root.GetComponentsInChildren<NetworkObject>(true).Length>0)throw new InvalidOperationException("Item art must not add colliders/network objects");
            if(CollisionSignature(scene)!=collisionBefore)throw new InvalidOperationException("Existing collision changed; scene was not saved");
            if(All(scene).Sum(t=>t.GetComponents<NetworkObject>().Length)!=networks)throw new InvalidOperationException("Network identities changed");
            var bad=root.GetComponentsInChildren<MeshRenderer>(true).Where(r=>r.sharedMaterials.Any(m=>!m||m.shader.name.Contains("InternalError"))).ToArray();
            if(bad.Length>0)throw new InvalidOperationException("Missing or invalid item materials");
            if(File.GetLastWriteTimeUtc(path)!=diskTime)throw new InvalidOperationException("The saved scene changed on disk during this pass; not overwriting it. Retry against its latest contents.");
            Log.Add("PASS: all existing colliders, transforms, bounds, enabled/trigger states and network object count unchanged. Collision SHA256 "+collisionBefore);
            Log.Add($"New item renderers: {root.GetComponentsInChildren<MeshRenderer>(true).Length}; new colliders and network objects: 0.");
            EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);AssetDatabase.SaveAssets();
            File.WriteAllLines(CommercialInteriorReview.Output+"/verification.txt",Log);VerifySavedAndCapture();
            Debug.Log("[CommercialInteriors] "+string.Join("\n",Log));
        }
        static IEnumerable<Transform> All(UnityEngine.SceneManagement.Scene scene)=>scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<Transform>(true));
        public static void VerifySavedAndCapture()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);CommercialInteriorReview.Load();
            var scene=CommercialInteriorReview.Store.gameObject.scene;var root=scene.GetRootGameObjects().Single(g=>g.name==RootName);
            if(root.GetComponentsInChildren<Collider>(true).Length!=0||root.GetComponentsInChildren<NetworkObject>(true).Length!=0)throw new InvalidOperationException("Unexpected item collision/network object");
            if(root.GetComponentsInChildren<TextMesh>(true).Length!=0)throw new InvalidOperationException("Printed labels must be baked, depth-tested geometry");
            foreach(var f in root.GetComponentsInChildren<MeshFilter>(true))
                if(!f.sharedMesh||!AssetDatabase.Contains(f.sharedMesh))throw new InvalidOperationException("Unsaved item mesh: "+f.name);
            foreach(var r in root.GetComponentsInChildren<MeshRenderer>(true))
                if(r.sharedMaterials.Any(m=>!m||m.shader.name.Contains("InternalError")))throw new InvalidOperationException("Missing item material: "+r.name);
            var stock=root.GetComponentsInChildren<Transform>(true).Single(t=>t.name=="Breakfast bay — printed cereal cartons");
            var b=StorefrontBrandingAudit.LocalBounds(CommercialInteriorReview.Store,stock);
            if(b.min.x<-11.495f||b.max.x>-10.505f||b.min.z<8.6875f||b.max.z>9.7125f||b.min.y<.125f||b.max.y>2.03f)throw new InvalidOperationException("Breakfast products escaped the existing fixture footprint: "+b);
            string note=$"PASS: saved scene reloaded; all item meshes persist as assets; materials valid; no added colliders or network objects; no overlay TextMesh labels. Breakfast stock bounds {b.center:F3} / {b.size:F3}. Existing collision SHA256 {CollisionSignature(scene)}.\n";
            File.WriteAllText(CommercialInteriorReview.Output+"/saved_scene_verification.txt",note);
            CommercialInteriorReview.Capture("after");Closeups(CommercialInteriorReview.Restaurant,CommercialInteriorReview.Store);Debug.Log("[CommercialInteriors] "+note);
        }
        static void ImportArt()
        {
            string path=C.Art+"/Textures/GrateValue_CerealAtlas.png";var i=AssetImporter.GetAtPath(path) as TextureImporter;
            if(!i)throw new FileNotFoundException(path);i.maxTextureSize=2048;i.mipmapEnabled=true;i.wrapMode=TextureWrapMode.Clamp;i.anisoLevel=4;i.textureCompression=TextureImporterCompression.CompressedHQ;i.SaveAndReimport();
        }
        static void Hide(Transform t){foreach(var lod in t.GetComponentsInChildren<LODGroup>(true))lod.enabled=false;foreach(var r in t.GetComponentsInChildren<Renderer>(true))r.enabled=false;}
        static void Light(Transform p,string name,Vector3 at,Color colour,float intensity,float range,float angle=105)
        {ExpansionKit.Light(p,name,at,colour,intensity,range,LightType.Spot,false,angle);}
        static void Restaurant(Transform g,Transform source)
        {
            var nodes=source.GetComponentsInChildren<Transform>(true);
            foreach(var t in nodes.Where(t=>t.name.StartsWith("RI_Fast_")&&(t.name.EndsWith("_Tray")||t.name.EndsWith("_Cup")||t.name.EndsWith("_Fountain"))))Hide(t);
            var tables=nodes.Where(t=>t.name.StartsWith("RI_Fast_")&&t.name.EndsWith("_Fast_Table")).OrderBy(t=>t.name).ToArray();
            for(int i=0;i<tables.Length;i++)
            {
                var b=StorefrontBrandingAudit.LocalBounds(source,tables[i]);var at=new Vector3(b.center.x,b.max.y+.002f,b.center.z);
                if(i!=1&&i!=4)C.Meal(g,at+new Vector3(.06f,0,.02f),(i%2==0?8:-13),i);
                else C.Cup(g,at+new Vector3(-.26f,0,-.07f),22);
                C.Napkins(g,at+new Vector3(-.47f,0,.19f));
                Light(g,"Table pendant task pool",new Vector3(at.x,2.66f,at.z),new Color(1,.79f,.54f),2.3f,3.1f,80);
            }
            Fountain(g,new Vector3(-7.8f,1.014f,-2.6f));
            C.Napkins(g,new Vector3(-7.08f,1.014f,-2.53f));Condiments(g,new Vector3(-8.5f,1.014f,-2.53f));
            Light(g,"Soda counter downlight",new Vector3(-7.8f,2.78f,-2.1f),new Color(.87f,.94f,1),2,3.2f,95);
            ExpansionKit.Light(g,"Drink station reflected task fill",new Vector3(-7.8f,1.95f,-1.45f),new Color(.87f,.94f,1),.95f,2.8f);
            foreach(float x in new[]{-2f,0f,2f})
            {
                C.Box(g,"Counter toe kick",new Vector3(x,.09f,-9.79f),new Vector3(1.98f,.16f,.025f),"Black");
                for(int i=0;i<18;i++)C.Box(g,"Enamel counter face rib",new Vector3(x-.91f+i*.107f,.285f,-9.792f),new Vector3(.018f,.22f,.025f),"Red",.004f);
                C.Box(g,"Counter satin reveal",new Vector3(x,.427f,-9.788f),new Vector3(1.98f,.015f,.018f),"Steel",.004f);
            }
            Pos(g,new Vector3(-2.15f,1.015f,-10.26f));
            C.Bag(g,new Vector3(1.58f,1.015f,-10.3f),false,-8);C.Bag(g,new Vector3(2.1f,1.015f,-10.33f),false,6);
            C.Meal(g,new Vector3(.3f,1.015f,-10.29f),-4,7);
            var queue=C.Group(g,"Weighted pickup order stand",new Vector3(.95f,1.015f,-10.1f));
            C.Box(queue,"Number stand foot",new Vector3(0,.009f,0),new Vector3(.14f,.018f,.12f),"Black");C.Rod(queue,"Ticket stand mast",new Vector3(0,.15f,0),.005f,.28f,"Steel");
            C.Box(queue,"Order number card",new Vector3(0,.29f,0),new Vector3(.16f,.14f,.008f),"White");C.Text(queue,"PICKUP\n146",new Vector3(0,.29f,.005f),.14f,.115f,Ink);
            foreach(float x in new[]{-2f,1.8f})Light(g,"Service counter task light",new Vector3(x,2.55f,-9.7f),new Color(1,.84f,.63f),2.3f,3.4f,100);
            ExpansionKit.Light(g,"Service counter reflected task fill",new Vector3(-1,1.9f,-8.9f),new Color(1,.86f,.68f),1.05f,4f);
            Kitchen(g);
            Log.Add("Combover: 4 dining meals + pickup meal, six napkin dispensers, replacement post-mix fountain, pump condiments, nested cups, modelled POS/card reader/receipt printer, takeout orders, prep details and local task lighting.");
        }
        static void Fountain(Transform parent,Vector3 at)
        {
            var g=C.Group(parent,"Manufactured three-flavour fountain",at);
            C.Box(g,"Stainless post-mix base",new Vector3(0,.105f,0),new Vector3(.90f,.21f,.66f),"Steel",.02f);
            C.Box(g,"Insulated machine tower",new Vector3(0,.39f,-.17f),new Vector3(.9f,.53f,.31f),"Black",.025f);
            C.Box(g,"Red enamel drink fascia",new Vector3(0,.52f,.01f),new Vector3(.88f,.25f,.045f),"Red",.015f);
            C.Box(g,"Fountain top return",new Vector3(0,.674f,-.13f),new Vector3(.94f,.045f,.43f),"Steel",.014f);
            C.Text(g,"COMBOVER FOUNTAIN",new Vector3(0,.61f,.034f),.76f,.045f,Color.white);
            string[] flavours={"COLA","DIET REGRET","LEMON LAW"};
            for(int i=0;i<3;i++)
            {
                float x=-.28f+i*.28f;
                C.Box(g,"Inset flavour badge",new Vector3(x,.495f,.036f),new Vector3(.24f,.11f,.012f),i==2?"Yellow":"Black",.009f);
                C.Text(g,flavours[i],new Vector3(x,.495f,.043f),.215f,.065f,i==2?Ink:Color.white);
                C.Rod(g,"Dispensing nozzle",new Vector3(x,.35f,.14f),.017f,.09f,"Steel",new Vector3(90,0,0));
                C.Box(g,"Push-to-dispense paddle",new Vector3(x,.305f,.193f),new Vector3(.05f,.11f,.012f),"Black");
            }
            C.Box(g,"Recessed drip tray",new Vector3(0,.218f,.17f),new Vector3(.84f,.015f,.31f),"Black",.015f);
            for(int i=0;i<17;i++)C.Rod(g,"Removable drip grate",new Vector3(-.39f+i*.048f,.231f,.17f),.0035f,.27f,"Steel",new Vector3(90,0,0));
            C.Merge(g,"Fountain");
            var cups=C.Group(parent,"Nested clean paper cups",at+new Vector3(.65f,0,-.17f));
            for(int i=0;i<5;i++)MK.Part(cups,"Open cup rim",MK.Lathe("CI_NestedCup",new[]{new Vector2(.034f,0),new Vector2(.048f,.13f),new Vector2(.045f,.13f),new Vector2(.031f,.005f)},20),C.Colour("White"),new Vector3(0,i*.014f,0));
            C.Merge(cups,"NestedCups");
        }
        static void Condiments(Transform parent,Vector3 at)
        {
            var g=C.Group(parent,"Pump condiment caddy",at);
            C.Box(g,"Caddy tray",new Vector3(0,.009f,0),new Vector3(.3f,.018f,.18f),"Steel",.008f);
            string[] shades={"Red","Yellow","White"};
            for(int i=0;i<3;i++)
            {
                float x=-.09f+i*.09f;C.Rod(g,"Condiment reservoir",new Vector3(x,.075f,0),.034f,.13f,shades[i]);C.Rod(g,"Pump collar",new Vector3(x,.15f,0),.022f,.023f,"Black");
                C.Rod(g,"Pump stem",new Vector3(x,.18f,0),.005f,.05f,"Steel");C.Box(g,"Pump spout",new Vector3(x,.204f,.024f),new Vector3(.02f,.012f,.07f),"White");
            }
            C.Merge(g,"Condiments");
        }
        static void Pos(Transform parent,Vector3 at)
        {
            var g=C.Group(parent,"Complete ordering POS",at);
            C.Box(g,"Cash drawer",new Vector3(0,.048f,0),new Vector3(.38f,.096f,.31f),"Black",.012f);
            C.Box(g,"Drawer brushed-steel pull",new Vector3(0,.045f,.158f),new Vector3(.12f,.017f,.012f),"Steel",.003f);
            C.Box(g,"Monitor stand",new Vector3(0,.159f,-.04f),new Vector3(.055f,.13f,.05f),"Steel");
            var tablet=C.Group(g,"Tilting customer display",new Vector3(0,.29f,-.04f));tablet.localRotation=Quaternion.Euler(-12,0,0);
            C.Box(tablet,"Chamfered monitor shell",Vector3.zero,new Vector3(.34f,.235f,.035f),"Black",.014f);
            C.Box(tablet,"Recessed display glass",new Vector3(0,0,.019f),new Vector3(.305f,.198f,.003f),"Blue",.007f);
            C.Text(tablet,"COMBOVER\nTOTAL  $9.99",new Vector3(0,0,.022f),.267f,.16f,Color.white);
            var reader=C.Group(g,"Angled card reader",new Vector3(.3f,.035f,.055f));reader.localRotation=Quaternion.Euler(-45,0,0);
            C.Box(reader,"Rubber keypad housing",new Vector3(0,.08f,0),new Vector3(.11f,.18f,.028f),"Black",.014f);
            C.Box(reader,"Reader screen",new Vector3(0,.127f,.016f),new Vector3(.085f,.055f,.004f),"Blue",.003f);
            C.Text(reader,"TAP HERE",new Vector3(0,.127f,.019f),.076f,.027f,Color.white);
            for(int x=0;x<3;x++)for(int y=0;y<3;y++)C.Box(reader,"Tactile keypad key",new Vector3(-.03f+x*.03f,.038f+y*.024f,.017f),new Vector3(.021f,.015f,.006f),y==0&&x==2?"Red":"White",.003f);
            var printer=C.Group(g,"Receipt printer",new Vector3(-.32f,0,0));C.Box(printer,"Thermal printer body",new Vector3(0,.047f,0),new Vector3(.16f,.094f,.17f),"Black",.013f);
            C.Box(printer,"Paper feed slot",new Vector3(0,.083f,.087f),new Vector3(.125f,.012f,.003f),"Steel");
            C.Box(printer,"Printed curled receipt",new Vector3(0,.085f,.13f),new Vector3(.11f,.002f,.09f),"White",.001f,new Vector3(12,0,0));
            for(int i=0;i<6;i++)C.Box(printer,"Receipt print line",new Vector3(0,.087f,.105f+i*.009f),new Vector3(i==0?.055f:.085f,.001f,.002f),"Black",.0003f);
            C.Merge(g,"OrderingPOS");
        }
        static void Kitchen(Transform g)
        {
            var prep=C.Group(g,"Prep bench portioning station",new Vector3(6.4f,.91f,-15.33f));
            C.Box(prep,"HDPE chopping board",Vector3.zero,new Vector3(.48f,.016f,.31f),"White",.012f);
            for(int i=0;i<4;i++)C.Box(prep,"Board knife score",new Vector3(-.14f+i*.085f,.0082f,0),new Vector3(.001f,.0003f,.2f),"Paper",.0001f,new Vector3(0,i*7,0));
            C.Burger(prep,new Vector3(.1f,.009f,.03f));
            C.Merge(prep,"PrepBoard");
            var tickets=C.Group(g,"Kitchen ticket rail",new Vector3(3.8f,1.74f,-15.68f));
            C.Box(tickets,"Stainless ticket rail",Vector3.zero,new Vector3(1.3f,.035f,.028f),"Steel");
            for(int i=0;i<5;i++)
            {C.Box(tickets,"Paper kitchen docket",new Vector3(-.48f+i*.23f,-.085f,.018f),new Vector3(.135f,.18f,.001f),"White",.001f,new Vector3(0,0,(i%2)*-4));C.Text(tickets,"#"+(142+i)+"\nCB  FRIES",new Vector3(-.48f+i*.23f,-.08f,.02f),.12f,.12f,Ink);}
            C.Box(g,"Prep under-shelf task fixture",new Vector3(6.4f,2.55f,-15.29f),new Vector3(1.1f,.045f,.12f),"White");
            Light(g,"Prep bench practical light",new Vector3(6.4f,2.48f,-15.2f),new Color(1,.92f,.79f),1.9f,3.1f,95);
        }
        static void Store(Transform g,Transform source)
        {
            foreach(float x in new[]{-5.75f,-1.25f})
            {
                var lane=C.Group(g,"Checkout bagging and groceries",new Vector3(x,.965f,4.9f));
                C.Bag(lane,new Vector3(.13f,0,-.95f),true,8);C.Bag(lane,new Vector3(-.17f,0,-.79f),true,-5);
                C.Cereal(lane,new Vector3(-.13f,0,-.2f),x<-3?0:1,180);
                Fit("Assets/DetroitSuperstore2026/Prefabs/DSS_Grate_Value_Milk.prefab",lane,new Vector3(.13f,0,.1f),.22f,5);
                var bar=C.Group(lane,"Next customer belt divider",new Vector3(0,.025f,.43f));C.Box(bar,"Divider extrusion",Vector3.zero,new Vector3(.62f,.05f,.035f),"Blue",.006f);
                C.Text(bar,"NEXT CUSTOMER",new Vector3(0,0,.02f),.48f,.033f,Color.white);
                var reverse=C.Group(bar,"Reverse divider printing",new Vector3(0,0,-.02f),180);C.Text(reverse,"NEXT CUSTOMER",Vector3.zero,.48f,.033f,Color.white);
                var notice=C.Group(lane,"Bagging notice stand",new Vector3(.32f,0,.54f),-90);
                C.Box(notice,"Notice weighted base",new Vector3(0,.008f,0),new Vector3(.13f,.016f,.1f),"Steel");C.Rod(notice,"Notice stem",new Vector3(0,.13f,0),.004f,.25f,"Steel");
                C.Box(notice,"Blue bagging notice",new Vector3(0,.25f,0),new Vector3(.19f,.16f,.01f),"Blue");C.Text(notice,"WAL-DEBT\nBAG IT.\nOWN IT. OWE IT.",new Vector3(0,.25f,.006f),.17f,.135f,Color.white);
                Light(g,"Checkout task downlight",new Vector3(x,3.25f,4.9f),new Color(.87f,.93f,1),2.4f,4.4f,92);
                ExpansionKit.Light(g,"Checkout customer-side reflected fill",new Vector3(x,1.85f,3.0f),new Color(.88f,.94f,1),1.1f,2.8f);
            }
            float[] bays={-11,-7,-3,1};string[] labels={"01  BREAKFAST","02  HOUSEHOLD","03  PANTRY","04  HOME CARE"};
            for(int a=0;a<bays.Length;a++)
            {
                float x=bays[a];var signs=C.Group(g,"Aisle marker "+(a+1),new Vector3(x,2.22f,8.7f),180);
                C.Box(signs,"Enamel aisle marker",Vector3.zero,new Vector3(.86f,.22f,.035f),"Blue",.008f);C.Text(signs,labels[a],new Vector3(0,0,.019f),.78f,.15f,Color.white);
                C.Rod(signs,"Short fixture bracket",new Vector3(0,-.15f,-.07f),.009f,.2f,"Steel");
                var rails=C.Group(g,"Batched aisle price holders "+a);
                for(int side=-1;side<=1;side+=2)for(int level=0;level<5;level++)
                {
                    var rail=C.Group(rails,"Shelf-edge price rail",new Vector3(x+side*.498f,.107f+level*.375f,9.2f),side*90);
                    C.Box(rail,"Snap-in shelf label holder",Vector3.zero,new Vector3(.86f,.052f,.012f),"Blue",.002f);
                    for(int item=0;item<3;item++)
                    {
                        float px=-.28f+item*.28f;C.Box(rail,"Printed shelf price card",new Vector3(px,0,.008f),new Vector3(.24f,.042f,.002f),"White",.001f);
                        C.Text(rail,"$"+(1+a+level*.5f+item*.2f).ToString("0.00",System.Globalization.CultureInfo.InvariantCulture),new Vector3(px,0,.0095f),.2f,.034f,Ink);
                    }
                }
                C.Merge(rails,"AislePrices_"+a);
                Light(g,"Aisle merchandise task pool",new Vector3(x+1.75f,3.45f,9.2f),new Color(.84f,.92f,1),2.6f,4.8f,110);
            }
            // Only replace the first breakfast bay's generic stock; every shelf fixture and collider stays.
            var breakfast=source.GetComponentsInChildren<Transform>(true).Single(t=>t.name=="DSS_STOCK_Bay_0001");Hide(breakfast);
            var stock=C.Group(g,"Breakfast bay — printed cereal cartons",new Vector3(-11,0,9.2f));
            for(int side=-1;side<=1;side+=2)for(int level=0;level<5;level++)for(int depth=0;depth<2;depth++)for(int item=0;item<4;item++)
                C.Cereal(stock,new Vector3(side*(.36f-depth*.08f),.127f+level*.375f,-.33f+item*.205f),(level+item)%4,side*90);
            C.Merge(stock,"BreakfastStock");
            foreach(var t in source.GetComponentsInChildren<Transform>(true).Where(t=>t.name=="Nested shopping cart"||t.name=="Abandoned shopping cart").Take(2))
            {
                var b=StorefrontBrandingAudit.LocalBounds(source,t);C.Bag(g,new Vector3(b.center.x,.58f,b.center.z),true,17);
            }
            // Existing shipping cartons keep their body meshes; labels, packing seams and barcodes add scale.
            var shipping=C.Group(g,"Batched carton shipping details");
            foreach(var t in source.GetComponentsInChildren<Transform>(true).Where(t=>t.name.StartsWith("DRI_Stock_Carton_Placed_")).Take(12))
            {
                var b=StorefrontBrandingAudit.LocalBounds(source,t);var label=C.Group(shipping,"Shipping label and packing tape",new Vector3(b.center.x,b.center.y,b.min.z-.002f),180);
                C.Box(label,"Shipping label",Vector3.zero,new Vector3(.18f,.11f,.001f),"White",.001f);
                C.Text(label,"WAL-DEBT\nDC 313 / DETROIT",new Vector3(0,.025f,.001f),.16f,.055f,Ink);
                for(int i=0;i<24;i++)C.Box(label,"Shipping barcode",new Vector3(-.071f+i*.006f,-.027f,.0015f),new Vector3(i%3==0?.003f:.0015f,.034f,.001f),"Black",.0002f);
                C.Box(shipping,"Carton packing tape",new Vector3(b.center.x,b.max.y+.001f,b.center.z),new Vector3(.045f,.001f,b.size.z*.94f),"Paper",.0002f);
            }
            C.Merge(shipping,"ShippingDetails");
            HangingSigns(g,source);
            foreach(var rail in source.GetComponentsInChildren<Transform>(true).Where(t=>t.name.StartsWith("DRI_Clothing_Rail_Placed_")))
            {
                var b=StorefrontBrandingAudit.LocalBounds(source,rail);var flag=C.Group(g,"Apparel rail price flag",new Vector3(b.center.x,b.max.y+.09f,b.center.z),180);
                C.Box(flag,"Clamp-on price holder",Vector3.zero,new Vector3(.32f,.17f,.016f),"Blue",.005f);C.Text(flag,"EVERYDAY TEES\n$7.98",new Vector3(0,0,.009f),.285f,.135f,Color.white);
                C.Rod(flag,"Rail clamp",new Vector3(0,-.1f,0),.006f,.08f,"Steel");
            }
            var display=C.Group(g,"Apparel folding table details",new Vector3(7.1f,.758f,14.1f));
            C.Bag(display,new Vector3(.42f,0,.03f),true,-15);
            var card=C.Group(display,"Folded tee sizing card",new Vector3(.04f,.09f,.12f),180);C.Box(card,"Size card",Vector3.zero,new Vector3(.16f,.13f,.008f),"White");C.Text(card,"FRESH DEBT\nS / M / L",new Vector3(0,0,.005f),.145f,.10f,Ink);
            Light(g,"Apparel display task pool",new Vector3(7.1f,3.4f,14.1f),new Color(1,.86f,.66f),2.2f,4.3f,95);
            Log.Add("Wal-Debt: two complete bagging areas with branded handled bags, groceries and dividers; four aisle markers, forty shelf label holders with prices, printed breakfast stock, carton shipping labels/barcodes and task lighting. All stockroom/checkout/door collision retained.");
        }
        static void Fit(string path,Transform parent,Vector3 at,float height,float yaw)
        {
            var asset=AssetDatabase.LoadAssetAtPath<GameObject>(path);if(!asset)throw new FileNotFoundException(path);
            var go=(GameObject)PrefabUtility.InstantiatePrefab(asset,parent);PrefabUtility.UnpackPrefabInstance(go,PrefabUnpackMode.Completely,InteractionMode.AutomatedAction);
            foreach(var c in go.GetComponentsInChildren<Collider>(true))Object.DestroyImmediate(c);
            go.transform.localRotation=Quaternion.Euler(0,yaw,0);go.transform.localPosition=Vector3.zero;
            var b=StorefrontBrandingAudit.LocalBounds(parent,go.transform);float scale=height/Mathf.Max(.001f,b.size.y);go.transform.localScale*=scale;
            b=StorefrontBrandingAudit.LocalBounds(parent,go.transform);go.transform.localPosition+=at-new Vector3(b.center.x,b.min.y,b.center.z);
            foreach(var lod in go.GetComponentsInChildren<LODGroup>(true))lod.RecalculateBounds();
        }
        static void HangingSigns(Transform g,Transform source)
        {
            foreach(var t in source.GetComponentsInChildren<Transform>(true).Where(t=>t.name=="Checkout hanging sign"||t.name=="Grocery hanging sign"||t.name=="Home essentials hanging sign"))
            {
                var b=StorefrontBrandingAudit.LocalBounds(source,t);string text=t.name.StartsWith("Checkout")?"CHECKOUTS":t.name.StartsWith("Grocery")?"GROCERY":"HOME ESSENTIALS";
                for(int side=-1;side<=1;side+=2)
                {
                    var panel=C.Group(g,"Department sign printed face",new Vector3(b.center.x,b.center.y,b.center.z+side*(b.size.z/2+.006f)),side<0?180:0);
                    C.Box(panel,"Department sign enamel face",Vector3.zero,new Vector3(b.size.x*.95f,b.size.y*.92f,.008f),"Blue",.003f);
                    C.Text(panel,text,new Vector3(0,0,.005f),b.size.x*.87f,b.size.y*.7f,Color.white);
                }
            }
        }
        static string CollisionSignature(UnityEngine.SceneManagement.Scene scene)
        {
            string V(Vector3 v)=>$"{v.x:F5},{v.y:F5},{v.z:F5}";
            string Path(Transform t){string p=t.name;while(t.parent){t=t.parent;p=t.name+"/"+p;}return p;}
            var lines=All(scene).SelectMany(t=>t.GetComponents<Collider>()).Select(c=>Path(c.transform)+"|"+c.GetType().Name+"|"+c.enabled+"|"+c.isTrigger+"|"+V(c.transform.position)+"|"+V(c.transform.eulerAngles)+"|"+V(c.transform.lossyScale)+"|"+V(c.bounds.center)+"|"+V(c.bounds.size)).OrderBy(s=>s);
            using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(string.Join("\n",lines)))).Replace("-","");
        }
        static void ShelfGeometry(Transform store)
        {
            var fixture=store.GetComponentsInChildren<Transform>(true).First(t=>t.name=="DSS_Blue_Trim_Gondola_Placed_0001");
            var mesh=fixture.Find("Visual_LOD0").GetComponentsInChildren<MeshFilter>(true).First();
            var values=new Dictionary<int,int>();
            using(var data=UnityEditor.MeshUtility.AcquireReadOnlyMeshData(mesh.sharedMesh))
            using(var vertices=new Unity.Collections.NativeArray<Vector3>(data[0].vertexCount,Unity.Collections.Allocator.Temp))
            using(var normals=new Unity.Collections.NativeArray<Vector3>(data[0].vertexCount,Unity.Collections.Allocator.Temp))
            {
                data[0].GetVertices(vertices);data[0].GetNormals(normals);
                for(int i=0;i<vertices.Length;i++)
                {
                    if(store.InverseTransformDirection(mesh.transform.TransformDirection(normals[i])).y<.8f)continue;
                    int mm=Mathf.RoundToInt(store.InverseTransformPoint(mesh.transform.TransformPoint(vertices[i])).y*1000);
                    values.TryGetValue(mm,out int count);values[mm]=count+1;
                }
            }
            File.WriteAllLines(CommercialInteriorReview.Output+"/shelf_geometry.txt",values.OrderBy(x=>x.Key).Select(x=>$"{x.Key/1000f:F3}: {x.Value} upward-facing vertices"));
        }
        static void Closeups(Transform restaurant,Transform store)
        {
            var views=new[]{("meal",restaurant,new Vector3(4.95f,1.35f,-2.95f),new Vector3(5.8f,.85f,-4)),("fountain",restaurant,new Vector3(-6.3f,1.55f,-.6f),new Vector3(-7.8f,1.38f,-2.5f)),("pos",restaurant,new Vector3(-3.5f,1.6f,-8.6f),new Vector3(-2.1f,1.2f,-10.25f)),("breakfast",store,new Vector3(-9.2f,1.45f,8.6f),new Vector3(-11,1.1f,9.2f)),("bagging",store,new Vector3(-4.5f,1.65f,2.8f),new Vector3(-5.75f,1.05f,4.9f))};
            foreach(var (name,frame,from,to) in views)ExpansionCapture.View("../../../"+CommercialInteriorReview.Output+"/detail_"+name+".png",frame.TransformPoint(from),frame.TransformPoint(to),50,1600,900,120);
        }
    }
}
#endif
