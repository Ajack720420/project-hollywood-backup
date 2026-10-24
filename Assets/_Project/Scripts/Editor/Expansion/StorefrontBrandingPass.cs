#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using static ProjectHollywood.Editor.Expansion.ExpansionKit;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor.Expansion
{
    // Applies to the saved district, without regenerating the level. All new art is non-colliding.
    public static class StorefrontBrandingPass
    {
        public const string BrandingRoot = "14 Storefront branding — Wal-Debt and Combover";
        const string Art = "Assets/_Project/StorefrontBranding";
        const string Report = StorefrontBrandingAudit.Output;
        static Material metal, red, blue, cream, gold, cool;
        static readonly List<string> Log = new List<string>();

        [MenuItem("ProjectHollywood/Detroit expansion/Polish business branding")]
        public static void ApplyAndCapture()
        {
            Directory.CreateDirectory(Report);
            // Keep the exact scene presented to this pass for recovery, including preceding user work.
            if (!File.Exists(Report+"/DetroitNeighborhood.before-branding.unity"))
                File.Copy(ExpansionBuilder.ScenePath, Report+"/DetroitNeighborhood.before-branding.unity");
            var scene = EditorSceneManager.OpenScene(ExpansionBuilder.ScenePath, OpenSceneMode.Single);
            Log.Clear();
            string before = CollisionSignature(scene);
            foreach (var old in scene.GetRootGameObjects().Where(g=>g.name == BrandingRoot)) Object.DestroyImmediate(old);
            var restaurant = scene.GetRootGameObjects().Single(g=>g.name == ExpansionRestaurant.RootName).transform;
            var store = scene.GetRootGameObjects().Single(g=>g.name == ExpansionStore.RootName).transform;
            var root = new GameObject(BrandingRoot).transform;
            var r = Group(root,"Combover Burger — brand architecture"); r.SetPositionAndRotation(restaurant.position,restaurant.rotation);
            var s = Group(root,"Wal-Debt — brand architecture"); s.SetPositionAndRotation(store.position,store.rotation);
            Materials();
            // Hide rendering only: preserve existing interaction, nav blockers, door/network identities.
            foreach(var t in scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<Transform>(true)).ToArray())
            {
                if(t.IsChildOf(root)) continue;
                if(t.name=="Wal-Debt identity sign (exterior)" || t.name=="Wal-Debt sign lettering and wash" || t.name=="COMBOVER BURGER fascia sign" ||
                   (t.IsChildOf(restaurant) && t.name=="Fascia sign wash") ||
                   (t.IsChildOf(restaurant) && (t.name=="Fast_Business_Name" || t.name.Contains("Combover_Poster") || t.name.Contains("Fast_Menu"))))
                {
                    foreach(var lod in t.GetComponentsInChildren<LODGroup>(true)) lod.enabled=false;
                    foreach(var rr in t.GetComponentsInChildren<Renderer>(true)) rr.enabled=false;
                    foreach(var light in t.GetComponentsInChildren<Light>(true)) light.enabled=false;
                    Log.Add("Replaced artwork: "+t.name);
                }
            }
            RestaurantExterior(r,restaurant);
            RestaurantInterior(r,restaurant);
            StoreExterior(s,store);
            string after = CollisionSignature(scene);
            if(before != after) throw new InvalidOperationException("Branding changed existing collision; scene was not saved.");
            if(root.GetComponentsInChildren<Collider>(true).Length != 0) throw new InvalidOperationException("Sign art must be non-colliding.");
            Log.Add("PASS: all existing collider types, enabled states, transforms, bounds and hierarchy are unchanged. SHA256 "+after);
            Log.Add("New art colliders: 0; no network objects or runtime scripts added.");
            EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
            File.WriteAllLines(Report+"/verification.txt",Log);
            Capture();
            Debug.Log("[StorefrontBranding] Saved and captured.\n"+string.Join("\n",Log));
        }

        static void Materials()
        {
            foreach(var f in new[]{Art,Art+"/Materials",Art+"/Meshes"})
                if(!AssetDatabase.IsValidFolder(f)) AssetDatabase.CreateFolder(Path.GetDirectoryName(f).Replace('\\','/'),Path.GetFileName(f));
            foreach(var guid in AssetDatabase.FindAssets("t:Texture2D",new[]{Art+"/Textures"}))
            {
                var p=AssetDatabase.GUIDToAssetPath(guid); var i=AssetImporter.GetAtPath(p) as TextureImporter;
                if(i==null)continue;
                bool change=i.maxTextureSize!=4096 || !i.mipmapEnabled || i.textureCompression!=TextureImporterCompression.CompressedHQ || i.wrapMode!=TextureWrapMode.Clamp || i.anisoLevel!=4;
                if(!change)continue;
                // BC7 keeps the printed menus and posters crisp at a quarter of uncompressed RGBA (77 MB of the match's memory before).
                i.maxTextureSize=4096; i.mipmapEnabled=true; i.textureCompression=TextureImporterCompression.CompressedHQ;
                i.wrapMode=TextureWrapMode.Clamp; i.anisoLevel=4; i.filterMode=FilterMode.Trilinear; i.SaveAndReimport();
            }
            metal=Solid("Powder coated charcoal",new Color(.035f,.041f,.049f),.32f,.65f);
            red=Solid("Oxblood enamel",new Color(.38f,.028f,.022f),.31f,.3f);
            blue=Solid("Supercenter blue enamel",new Color(.015f,.12f,.33f),.32f,.25f);
            cream=Solid("Cream ceramic",new Color(.85f,.72f,.5f),.38f,.1f);
            gold=Solid("Amber illuminated trim",new Color(.8f,.38f,.07f),.3f,.15f,new Color(1.8f,.75f,.19f));
            cool=Solid("Cool white illuminated trim",new Color(.7f,.84f,.95f),.3f,.15f,new Color(1.2f,1.5f,1.8f));
        }

        static Material Solid(string name,Color color,float smooth,float metallic,Color? emission=null)
        {
            string path=Art+"/Materials/"+name+".mat";
            var m=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(!m){m=new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m,path);}
            m.SetColor("_BaseColor",color); m.SetFloat("_Smoothness",smooth);m.SetFloat("_Metallic",metallic);
            if(emission.HasValue){m.EnableKeyword("_EMISSION");m.SetColor("_EmissionColor",emission.Value);m.globalIlluminationFlags=MaterialGlobalIlluminationFlags.RealtimeEmissive;}
            EditorUtility.SetDirty(m); return m;
        }

        static Material Print(string name,float glow)
        {
            string path=Art+"/Materials/"+name+".mat";
            var texture=AssetDatabase.LoadAssetAtPath<Texture2D>(Art+"/Textures/"+name+".png");
            if(!texture)throw new InvalidOperationException("Missing brand texture "+name);
            var m=Solid(name,Color.white,.28f,0,Color.white*glow);
            m.SetTexture("_BaseMap",texture);m.SetTexture("_EmissionMap",texture);
            m.SetFloat("_Smoothness",.08f);m.SetFloat("_SpecularHighlights",0);m.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
            m.SetFloat("_Cull",0); // Printed face is readable on the outward side; housing conceals its back.
            m.enableInstancing=true; return m;
        }

        static Transform Frame(Transform parent,string name,Vector3 p,float yaw,float w,float h,string art,float glow=.7f,Material trim=null,float depth=.16f)
        {
            var g=Group(parent,name);g.localPosition=p;g.localRotation=Quaternion.Euler(0,yaw,0);
            Block(g,"Folded aluminum cabinet",Vector3.zero,new Vector3(w+.14f,h+.14f,depth),metal,false);
            Block(g,"Enamel face surround",new Vector3(0,0,depth*.5f+.014f),new Vector3(w+.06f,h+.06f,.035f),trim??cream,false);
            Face(g,"Printed illuminated face",new Vector3(0,0,depth*.5f+.034f),w,h,Print(art,glow));
            // Fasteners and bottom drainage/return give the lightbox a manufactured scale.
            foreach(var x in new[]{-w*.5f+.05f,w*.5f-.05f})
                foreach(var y in new[]{-h*.5f+.05f,h*.5f-.05f})
                    Block(g,"Recessed retaining clip",new Vector3(x,y,depth*.5f+.04f),new Vector3(.018f,.018f,.008f),metal,false,1,0,false);
            Log.Add($"{name}: {w:F2} x {h:F2} m, {art}, emission {glow:F2}"); return g;
        }

        static Mesh Quad(float w,float h)
        {
            string path=Art+$"/Meshes/Face_{w:F3}_{h:F3}.asset";
            var m=AssetDatabase.LoadAssetAtPath<Mesh>(path); bool created=!m;
            if(created)m=new Mesh{name="Sign face"};
            m.vertices=new[]{new Vector3(-w/2,-h/2,0),new Vector3(w/2,-h/2,0),new Vector3(w/2,h/2,0),new Vector3(-w/2,h/2,0)};
            // Viewed from local +Z, camera-right points along local -X.
            m.uv=new[]{new Vector2(1,0),new Vector2(0,0),new Vector2(0,1),new Vector2(1,1)};
            m.triangles=new[]{0,1,2,0,2,3};m.normals=Enumerable.Repeat(Vector3.forward,4).ToArray();m.RecalculateBounds();
            if(created)AssetDatabase.CreateAsset(m,path);else EditorUtility.SetDirty(m);return m;
        }

        static void Face(Transform parent,string name,Vector3 p,float w,float h,Material mat)
        {
            var go=new GameObject(name);go.transform.SetParent(parent,false);go.transform.localPosition=p;
            go.AddComponent<MeshFilter>().sharedMesh=Quad(w,h);var rr=go.AddComponent<MeshRenderer>();rr.sharedMaterial=mat;
            rr.shadowCastingMode=ShadowCastingMode.Off;go.isStatic=true;
        }

        static void Badge(Transform parent,Vector3 p,float yaw,float diameter)
        {
            var g=Group(parent,"Round Combover burger medallion");g.localPosition=p;g.localRotation=Quaternion.Euler(0,yaw,0);
            var body=GameObject.CreatePrimitive(PrimitiveType.Cylinder); body.name="Spun metal medallion return";body.transform.SetParent(g,false);
            body.transform.localScale=new Vector3(diameter,.1f,diameter);body.transform.localRotation=Quaternion.Euler(90,0,0);
            Object.DestroyImmediate(body.GetComponent<Collider>());body.GetComponent<Renderer>().sharedMaterial=metal;body.isStatic=true;
            string path=Art+"/Meshes/Burger_medallion_disk.asset";var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if(!mesh)
            {
                mesh=new Mesh{name="Burger medallion disk"};var v=new List<Vector3>{Vector3.zero};var uv=new List<Vector2>{new Vector2(.5f,.5f)};var tri=new List<int>();
                for(int i=0;i<=64;i++){float a=i*Mathf.PI*2/64;v.Add(new Vector3(Mathf.Cos(a)*.5f,Mathf.Sin(a)*.5f,0));uv.Add(new Vector2(Mathf.Cos(a)*.5f+.5f,Mathf.Sin(a)*.5f+.5f));}
                for(int i=1;i<=64;i++)tri.AddRange(new[]{0,i,i+1});
                mesh.SetVertices(v);mesh.SetUVs(0,uv);mesh.SetTriangles(tri,0);mesh.RecalculateNormals();mesh.RecalculateBounds();AssetDatabase.CreateAsset(mesh,path);
            }
            var face=Group(g,"Enamel burger emblem");face.localPosition=new Vector3(0,0,.105f);face.localScale=Vector3.one*(diameter-.04f);
            face.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;var r=face.gameObject.AddComponent<MeshRenderer>();r.sharedMaterial=Print("Combover_Badge",.8f);r.shadowCastingMode=ShadowCastingMode.Off;
        }

        static void RestaurantExterior(Transform g,Transform original)
        {
            // A continuous colored fascia anchors the central lightbox; trim wraps the front corners.
            Block(g,"New red fascia cladding",new Vector3(0,3.67f,.26f),new Vector3(18.7f,1.16f,.065f),red,false);
            Block(g,"Fascia lower bronze shadow reveal",new Vector3(0,3.09f,.3f),new Vector3(18.75f,.065f,.12f),metal,false);
            Block(g,"Continuous amber fascia bead",new Vector3(0,4.23f,.3f),new Vector3(18.7f,.032f,.045f),gold,false,1,0,false);
            Frame(g,"Primary Combover illuminated cabinet",new Vector3(-.65f,4.08f,.43f),0,11.4f,1.78f,"Combover_Main",.95f,gold,.23f);
            Frame(g,"Flame grilled fascia panel",new Vector3(-7.75f,3.67f,.34f),0,2.2f,.825f,"Combover_Grilled",.55f,red,.055f);
            Frame(g,"Burgers fries shakes fascia panel",new Vector3(7.3f,3.67f,.34f),0,2.75f,1.03f,"Combover_Sides",.55f,red,.055f);
            // Projecting double-sided corner badge reads along the street as well as from the entry.
            var blade=Group(g,"Corner blade sign with wall brackets");blade.localPosition=new Vector3(-8.7f,3.45f,1.25f);
            Block(blade,"Upper steel wall bracket",new Vector3(0,.45f,-.42f),new Vector3(.075f,.075f,1.5f),metal,false);
            Block(blade,"Lower steel wall bracket",new Vector3(0,-.45f,-.42f),new Vector3(.075f,.075f,1.5f),metal,false);
            Badge(blade,new Vector3(-.04f,0,.2f),-90,1.5f);Badge(blade,new Vector3(.04f,0,.2f),90,1.5f);
            // Real light falloff on the entry and facade, restrained enough for the horror-night environment.
            foreach(float x in new[]{-6.9f,5.6f})
            {
                Block(g,"Fascia downlight housing",new Vector3(x,3.05f,.39f),new Vector3(.34f,.08f,.28f),metal,false);
                Light(g,"Warm fascia pool",new Vector3(x,2.98f,.56f),new Color(1f,.69f,.36f),1.5f,5.5f,LightType.Spot,false,90);
            }
            Light(g,"Sign reflected amber spill",new Vector3(-.7f,3.65f,1.15f),new Color(1f,.46f,.2f),.65f,5);
            Frame(g,"Welcome panel beside entrance",new Vector3(1.9f,1.7f,.2f),0,.72f,1.08f,"Combover_Poster_Meal",.3f,metal,.055f);
        }

        static void RestaurantInterior(Transform g,Transform restaurant)
        {
            var interior=Group(g,"Coordinated menus, promotions and service branding");
            var menus=restaurant.GetComponentsInChildren<Transform>(true).Where(t=>t.name.StartsWith("RI_Fast_") && t.name.EndsWith("_Fast_Menu")).OrderByDescending(t=>StorefrontBrandingAudit.LocalBounds(restaurant,t).center.x).ToArray();
            int n=0;
            foreach(var node in menus)
            {
                var b=StorefrontBrandingAudit.LocalBounds(restaurant,node);
                // Reuse the authored wall positions, with a designed landscape aspect ratio.
                float width=1.8f,height=width/1.6f;
                Frame(interior,"Backlit menu "+(n+1),new Vector3(b.center.x,2.07f,b.max.z+.065f),0,width,height,"Combover_Menu_"+((n++%3)+1).ToString("00"),.82f,metal,.075f);
            }
            foreach(var node in restaurant.GetComponentsInChildren<Transform>(true).Where(t=>t.name.StartsWith("RI_Fast_") && t.name.EndsWith("Combover_Poster")))
            {
                var b=StorefrontBrandingAudit.LocalBounds(restaurant,node);bool side=b.size.x<b.size.z;
                float width=Mathf.Clamp(side?b.size.z:b.size.x,.78f,1.18f),height=width*1.5f;
                float yaw=side?(b.center.x>0?-90:90):0;
                var p=b.center;if(side)p.x+=(b.center.x>0?-1:1)*(b.size.x*.5f+.04f);else p.z=b.max.z+.04f;
                p.y=Mathf.Max(height*.5f+.65f,p.y);
                Frame(interior,"Framed dining campaign "+node.name,p,yaw,width,height,n++%2==0?"Combover_Poster_Meal":"Combover_Poster_Brand",.25f,cream,.045f);
            }
            // Low valance and counter front graphics establish order/pickup hierarchy without adding clutter.
            Frame(interior,"Order counter brand valance",new Vector3(0,2.88f,-11.72f),0,2.0f,.333f,"Combover_Order",.55f,red,.065f);
            Frame(interior,"Pickup identification",new Vector3(3.5f,2.91f,-11.72f),0,2.1f,.35f,"Combover_Pickup",.5f,red,.045f);
            foreach(var counter in restaurant.GetComponentsInChildren<Transform>(true).Where(t=>t.name.StartsWith("RI_Fast_") && t.name.EndsWith("_Fast_Counter")))
            {
                var b=StorefrontBrandingAudit.LocalBounds(restaurant,counter);
                if(Mathf.Abs(b.center.x)<.8f)continue;
                Frame(interior,b.center.x<0?"Order counter front":"Pickup counter front",new Vector3(b.center.x,.59f,b.max.z+.018f),0,1.5f,.25f,b.center.x<0?"Combover_Order":"Combover_Pickup",.16f,red,.025f);
            }
            // Warm sconces illuminate the campaign prints and cream wall band.
            foreach(var x in new[]{-6.6f,6.5f})
            {
                Block(interior,"Campaign picture light arm",new Vector3(x,2.67f,-11.63f),new Vector3(.35f,.04f,.22f),metal,false);
                Light(interior,"Campaign warm picture light",new Vector3(x,2.62f,-11.46f),new Color(1f,.8f,.54f),.85f,3.8f,LightType.Spot,false,72,new Vector3(60,180,0));
            }
            Light(interior,"Counter menu reflected glow",new Vector3(-1,2.5f,-10.4f),new Color(1f,.85f,.63f),1.3f,5.5f);
            foreach(float x in new[]{-5.2f,5.2f})
                foreach(float z in new[]{-4.5f,-7.5f})
                {
                    Block(interior,"Dining pendant short stem",new Vector3(x,2.92f,z),new Vector3(.025f,.22f,.025f),metal,false);
                    Block(interior,"Dining pendant enamel shade",new Vector3(x,2.78f,z),new Vector3(.42f,.12f,.42f),red,false);
                    Block(interior,"Dining pendant warm diffuser",new Vector3(x,2.712f,z),new Vector3(.33f,.015f,.33f),gold,false,1,0,false);
                    Light(interior,"Warm table pool",new Vector3(x,2.68f,z),new Color(1f,.81f,.57f),1.8f,4.8f,LightType.Spot,false,100);
                }
            // Kiosk screens use a consistent welcome view while retaining the modeled cabinets.
            foreach(var kiosk in restaurant.GetComponentsInChildren<Transform>(true).Where(t=>t.name.StartsWith("RI_Fast_") && t.name.EndsWith("_Kiosk")))
            {
                var b=StorefrontBrandingAudit.LocalBounds(restaurant,kiosk);
                foreach(var rr in kiosk.GetComponentsInChildren<Renderer>(true))
                {
                    var mats=rr.sharedMaterials;
                    for(int i=0;i<mats.Length;i++) if(mats[i] && mats[i].name=="DRR_order_screen")mats[i]=Print("Combover_Kiosk",.65f);
                    rr.sharedMaterials=mats;
                }
                Log.Add($"Kiosk welcome graphics refreshed at {b.center:F2} / {b.size:F2}");
            }
            Log.Add("Restaurant menu count: "+menus.Length);
        }

        static void StoreExterior(Transform g,Transform store)
        {
            Frame(g,"Wal-Debt supercenter identity lightbox",new Vector3(-1.0f,5.2f,-.43f),180,15f,2.8125f,"WalDebt_Main",.9f,cool,.25f);
            Block(g,"Architectural blue storefront header",new Vector3(0,3.37f,-.205f),new Vector3(32.3f,.44f,.065f),blue,false);
            Block(g,"Storefront thin yellow keyline",new Vector3(0,3.61f,-.23f),new Vector3(32.3f,.04f,.045f),gold,false,1,0,false);
            foreach(var x in new[]{-11f,7f})
            {
                Frame(g,x<0?"Entrance canopy illuminated identification":"Exit canopy illuminated identification",new Vector3(x,3.02f,-2.04f),180,3.12f,.78f,x<0?"WalDebt_Entry":"WalDebt_Exit",.65f,blue,.12f);
                // Two readable surface-mounted wall lights light the door instead of a pole blocking the logo.
                Light(g,"Cool entry identity spill",new Vector3(x,2.7f,-1.6f),new Color(.65f,.82f,1f),.9f,4.5f,LightType.Spot,false,100);
            }
            Frame(g,"Supercenter department ribbon",new Vector3(-1,3.58f,-.33f),180,13.4f,.24f,"WalDebt_Departments",.35f,blue,.03f);
            Frame(g,"Wal-Debt brand promise",new Vector3(11.4f,5.25f,-.25f),180,5.6f,.7f,"WalDebt_Promise",.45f,blue,.065f);
            // Break the broad fascia into commercial-size light pools.
            foreach(float x in new[]{-14.7f,13.6f})
            {
                Block(g,"Retail wall sconce",new Vector3(x,4.9f,-.28f),new Vector3(.18f,.5f,.18f),metal,false);
                Light(g,"Retail wall wash",new Vector3(x,4.58f,-.42f),new Color(.62f,.79f,1f),1.65f,6.0f,LightType.Spot,false,65);
            }
        }

        static string CollisionSignature(UnityEngine.SceneManagement.Scene scene)
        {
            string V(Vector3 v)=>v.x.ToString("F5",CultureInfo.InvariantCulture)+","+v.y.ToString("F5",CultureInfo.InvariantCulture)+","+v.z.ToString("F5",CultureInfo.InvariantCulture);
            string PathOf(Transform t){string s=t.name;for(var p=t.parent;p;p=p.parent)s=p.name+"/"+s;return s;}
            var lines=new List<string>();
            foreach(var c in scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<Collider>(true)))
            {
                var b=c as BoxCollider;var cap=c as CapsuleCollider;var sphere=c as SphereCollider;var mesh=c as MeshCollider;
                lines.Add(PathOf(c.transform)+"|"+c.GetType().Name+"|"+c.enabled+"|"+c.isTrigger+"|"+c.gameObject.activeInHierarchy+"|"+V(c.transform.position)+"|"+V(c.transform.eulerAngles)+"|"+V(c.transform.lossyScale)+
                    (b?"|"+V(b.center)+"|"+V(b.size):cap?"|"+V(cap.center)+"|"+cap.radius+"|"+cap.height:sphere?"|"+V(sphere.center)+"|"+sphere.radius:mesh?"|"+AssetDatabase.GetAssetPath(mesh.sharedMesh):""));
            }
            lines.Sort(StringComparer.Ordinal);using(var hash=SHA256.Create())return BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(string.Join("\n",lines)))).Replace("-","");
        }

        public static void Capture()
        {
            EditorSceneManager.OpenScene(ExpansionBuilder.ScenePath,OpenSceneMode.Single);
            foreach(var (name,from,to) in StorefrontBrandingAudit.Views)
                ExpansionCapture.View("../../../"+Report+"/after_"+name+".png",from,to,62,1600,900,300);
            ExpansionCapture.View("../../../"+Report+"/after_menu_detail.png",ExpansionRestaurant.Local(-1,-7.5f,1.8f),ExpansionRestaurant.Local(-1,-12,2.2f),58,1600,900,250);
            ExpansionCapture.View("../../../"+Report+"/after_kiosks.png",ExpansionRestaurant.Local(3,-.6f,1.65f),ExpansionRestaurant.Local(.6f,-2.45f,1.35f),64,1600,900,250);
            ExpansionCapture.View("../../../"+Report+"/after_combover_close.png",new Vector3(47,2.0f,22),new Vector3(61,2.8f,22),58,1600,900,250);
        }
    }
}
#endif
