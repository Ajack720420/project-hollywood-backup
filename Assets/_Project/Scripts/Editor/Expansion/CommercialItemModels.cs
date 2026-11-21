#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using MK=ProjectHollywood.Editor.ModelKit;

namespace ProjectHollywood.Editor.Expansion
{
    // Authored in metres, saved as real mesh/material assets. All props are cosmetic and non-colliding.
    public static class CommercialItemModels
    {
        public const string Art="Assets/_Project/CommercialInteriors";
        static readonly Dictionary<string,Material> Materials=new Dictionary<string,Material>();
        static readonly Dictionary<TextMesh,Vector2> LabelSizes=new Dictionary<TextMesh,Vector2>();
        public static void Folder(string path)
        {if(AssetDatabase.IsValidFolder(path))return;string parent=System.IO.Path.GetDirectoryName(path).Replace('\\','/');Folder(parent);AssetDatabase.CreateFolder(parent,System.IO.Path.GetFileName(path));}
        public static Transform Group(Transform parent,string name,Vector3 p=default,float yaw=0)
        {var t=new GameObject(name).transform;t.SetParent(parent,false);t.localPosition=p;t.localRotation=Quaternion.Euler(0,yaw,0);t.gameObject.isStatic=true;return t;}
        public static Material Mat(string key,Color colour,float smooth=.32f,float metal=0,Texture texture=null,Color? emission=null)
        {
            if(Materials.TryGetValue(key,out var cached)&&cached)return cached;
            Folder(Art+"/Materials");
            string path=Art+"/Materials/"+key+".mat";var m=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(!m){m=new Material(Shader.Find("Universal Render Pipeline/Lit")){name=key};AssetDatabase.CreateAsset(m,path);}
            m.SetColor("_BaseColor",colour);m.SetFloat("_Smoothness",smooth);m.SetFloat("_Metallic",metal);m.SetTexture("_BaseMap",texture);m.enableInstancing=true;
            if(emission.HasValue){m.EnableKeyword("_EMISSION");m.SetColor("_EmissionColor",emission.Value);}else{m.DisableKeyword("_EMISSION");m.SetColor("_EmissionColor",Color.black);}
            EditorUtility.SetDirty(m);Materials[key]=m;return m;
        }
        public static Material Colour(string key)
        {
            switch(key)
            {
                case "Steel":return Mat(key,new Color(.56f,.59f,.61f),.44f,.42f);
                case "Black":return Mat(key,new Color(.035f,.041f,.046f),.3f);
                case "White":return Mat(key,new Color(.9f,.88f,.81f),.22f);
                case "Red":return Mat(key,new Color(.45f,.035f,.023f),.36f);
                case "Blue":return Mat(key,new Color(.018f,.13f,.34f),.4f);
                case "Yellow":return Mat(key,new Color(.95f,.65f,.08f),.3f);
                case "Kraft":return Mat(key,new Color(.53f,.35f,.19f),.17f);
                case "Paper":return Mat(key,new Color(.83f,.77f,.63f),.16f);
                case "Fries":return Mat(key,new Color(.82f,.49f,.12f),.28f);
                case "Cheese":return Mat(key,new Color(.95f,.52f,.025f),.38f);
                case "Lettuce":return Mat(key,new Color(.18f,.39f,.035f),.33f);
                case "Seeds":return Mat(key,new Color(.85f,.76f,.48f),.2f);
                default:return Mat(key,Color.gray);
            }
        }
        public static GameObject Box(Transform p,string name,Vector3 at,Vector3 size,string colour,float bevel=.005f,Vector3 euler=default)
        {string id=$"CI_Box_{size.x:F3}_{size.y:F3}_{size.z:F3}_{bevel:F3}";return MK.Part(p,name,MK.RoundedBox(id,size,bevel,2),Colour(colour),at,euler);}
        public static GameObject Rod(Transform p,string name,Vector3 at,float radius,float length,string colour,Vector3 euler=default)
        {return MK.Part(p,name,MK.Rod($"CI_Rod_{radius:F3}_{length:F3}",radius,length,12),Colour(colour),at,euler);}
        public static void Text(Transform parent,string value,Vector3 at,float width,float height,Color colour,bool bold=true)
        {
            var t=Group(parent,"Printed: "+value,at);t.localRotation=Quaternion.Euler(0,180,0);
            var font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");font.RequestCharactersInTexture(value,96,bold?FontStyle.Bold:FontStyle.Normal);
            var tm=t.gameObject.AddComponent<TextMesh>();tm.font=font;tm.text=value;tm.fontSize=96;tm.characterSize=.02f;tm.fontStyle=bold?FontStyle.Bold:FontStyle.Normal;
            tm.anchor=TextAnchor.MiddleCenter;tm.alignment=TextAlignment.Center;tm.color=colour;
            LabelSizes[tm]=new Vector2(width,height);
            var r=tm.GetComponent<MeshRenderer>();r.sharedMaterial=font.material;r.shadowCastingMode=ShadowCastingMode.Off;r.receiveShadows=false;
            var b=r.localBounds.size;if(b.x>.001f&&b.y>.001f)tm.characterSize*=Mathf.Min(width/b.x,height/b.y);
            ProjectHollywood.Gameplay.WorldTypography.Apply(tm);
        }
        public static void Face(Transform parent,string name,Vector3 p,Vector2 size,Material material,Vector3 euler=default)
        {
            var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(Art+"/Meshes/PrintedFace.asset");
            if(!mesh)
            {
                mesh=new Mesh{name="Printed face"};mesh.vertices=new[]{new Vector3(-.5f,-.5f,0),new Vector3(.5f,-.5f,0),new Vector3(.5f,.5f,0),new Vector3(-.5f,.5f,0)};
                mesh.uv=new[]{new Vector2(1,0),new Vector2(0,0),new Vector2(0,1),new Vector2(1,1)};mesh.triangles=new[]{0,1,2,0,2,3};mesh.RecalculateNormals();mesh.RecalculateBounds();
                Folder(Art+"/Meshes");AssetDatabase.CreateAsset(mesh,Art+"/Meshes/PrintedFace.asset");
            }
            MK.Part(parent,name,mesh,material,p,euler,new Vector3(size.x,size.y,1),false);
        }
        static Material Print(string name,string path,float glow=0)
        {
            var tex=AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if(!tex&&System.IO.File.Exists(path)){AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport|ImportAssetOptions.ForceUpdate);tex=AssetDatabase.LoadAssetAtPath<Texture2D>(path);}
            if(!tex)throw new System.IO.FileNotFoundException(path);
            var m=Mat(name,Color.white,.12f,0,tex,glow>0?Color.white*glow:(Color?)null);if(glow>0)m.SetTexture("_EmissionMap",tex);return m;
        }
        public static void Badge(Transform p,Vector3 at,float diameter)
        {Face(p,"Printed Combover packaging mark",at,Vector2.one*diameter,Print("Combover packaging","Assets/_Project/StorefrontBranding/Textures/Combover_Badge.png"));}
        public static void RetailMark(Transform p,Vector3 at,float width,bool reverse=false)
        {Face(p,"Wal-Debt bag printing",at,new Vector2(width,width/5.33f),Print("WalDebt package mark","Assets/_Project/StorefrontBranding/Textures/WalDebt_Main.png"),reverse?new Vector3(0,180,0):Vector3.zero);}
        public static Transform Cup(Transform p,Vector3 at,float yaw=0)
        {
            var g=Group(p,"Combover lidded paper cup",at,yaw);
            MK.Part(g,"Rolled paper cup",MK.Lathe("CI_PaperCup",new[]{new Vector2(0,0),new Vector2(.033f,0),new Vector2(.036f,.008f),new Vector2(.048f,.135f),new Vector2(.05f,.144f),new Vector2(0,.144f)},24),Colour("White"),Vector3.zero);
            Rod(g,"Red cup base band",new Vector3(0,.024f,0),.039f,.018f,"Red");Rod(g,"Snap-on lid",new Vector3(0,.147f,0),.052f,.012f,"White");
            Rod(g,"Straw",new Vector3(.012f,.202f,0),.003f,.1f,"Red",new Vector3(0,0,-8));
            var vertices=new List<Vector3>();var uv=new List<Vector2>();var triangles=new List<int>();const int cols=20;
            for(int row=0;row<2;row++)for(int i=0;i<=cols;i++)
            {float u=i/(float)cols,a=(.5f-u)*1.65f,r=row==0?.041f:.047f;vertices.Add(new Vector3(Mathf.Sin(a)*r,.054f+row*.064f,Mathf.Cos(a)*r));uv.Add(new Vector2(u,row));}
            for(int i=0;i<cols;i++)triangles.AddRange(new[]{i,i+cols+1,i+1,i+1,i+cols+1,i+cols+2});
            var curved=SaveMesh("CI_CurvedCupPrint",vertices,triangles);curved.SetUVs(0,uv);EditorUtility.SetDirty(curved);
            MK.Part(g,"Printed tapered paper sleeve",curved,Print("Combover packaging","Assets/_Project/StorefrontBranding/Textures/Combover_Badge.png"),Vector3.zero);return g;
        }
        public static void Napkins(Transform p,Vector3 at)
        {
            var g=Group(p,"Folded napkins and dispenser",at);
            Box(g,"Rubber-footed napkin dispenser",new Vector3(0,.065f,0),new Vector3(.13f,.13f,.105f),"Steel",.014f);
            Box(g,"Napkin opening",new Vector3(0,.075f,.054f),new Vector3(.102f,.057f,.005f),"Black");
            for(int i=0;i<4;i++)Box(g,"Exposed folded napkin",new Vector3(0,.073f+i*.006f,.058f+i*.001f),new Vector3(.085f,.005f,.006f),"Paper",.001f);
        }
        public static void Fries(Transform p,Vector3 at,int seed)
        {
            var g=Group(p,"Open branded fries carton",at,-6);var random=new System.Random(seed);
            Box(g,"Carton base",new Vector3(0,.006f,0),new Vector3(.085f,.012f,.05f),"Red",.003f);
            Box(g,"Carton front",new Vector3(0,.039f,.027f),new Vector3(.1f,.065f,.002f),"Red",.002f);
            Box(g,"Carton back",new Vector3(0,.05f,-.028f),new Vector3(.1f,.09f,.002f),"Red",.002f);
            foreach(int s in new[]{-1,1})Box(g,"Folded carton side",new Vector3(s*.05f,.047f,0),new Vector3(.002f,.08f,.055f),"Red",.001f);
            Badge(g,new Vector3(0,.04f,.0285f),.042f);
            for(int i=0;i<19;i++)
            {
                float h=.065f+(float)random.NextDouble()*.045f;
                Box(g,"Individual golden fry",new Vector3(((i%5)-2)*.016f,.022f+h*.5f,(i/5-1.5f)*.013f),new Vector3(.012f,h,.011f),"Fries",.002f,new Vector3((float)random.NextDouble()*12-6,0,(float)random.NextDouble()*16-8));
            }
        }
        static Material Food(string part,int cell,Color tint)
        {
            var m=Print(part,Art+"/Textures/RestaurantFood_Source.png");m.SetColor("_BaseColor",tint);m.mainTextureScale=Vector2.one*.46f;m.mainTextureOffset=new Vector2((cell%2)*.5f+.02f,(cell/2)*.5f+.02f);return m;
        }
        public static void Burger(Transform parent,Vector3 at)
        {
            var g=Group(parent,"Layered sesame cheeseburger",at);
            MK.Part(g,"Toasted bottom bun",MK.Lathe("CI_BurgerBottom",new[]{new Vector2(0,0),new Vector2(.05f,0),new Vector2(.061f,.012f),new Vector2(.061f,.022f),new Vector2(0,.025f)},32),Food("Toasted brioche",2,Color.white),Vector3.zero);
            MK.Part(g,"Chargrilled beef patty",MK.Lathe("CI_Patty",new[]{new Vector2(0,0),new Vector2(.059f,0),new Vector2(.065f,.006f),new Vector2(.063f,.019f),new Vector2(0,.021f)},28),Food("Beef patty",1,new Color(.35f,.25f,.2f)),new Vector3(0,.025f,0));
            Box(g,"Melted cheese slice",new Vector3(0,.048f,0),new Vector3(.112f,.004f,.11f),"Cheese",.006f,new Vector3(0,22,0));
            var lettuce=new List<Vector3>();var triangles=new List<int>();lettuce.Add(new Vector3(0,.054f,0));
            for(int i=0;i<49;i++){float a=i*Mathf.PI*2/48;float r=.064f+Mathf.Sin(a*9)*.006f;lettuce.Add(new Vector3(Mathf.Cos(a)*r,.054f+Mathf.Sin(a*7)*.005f,Mathf.Sin(a)*r));if(i>0)triangles.AddRange(new[]{0,i+1,i});}
            var leaf=SaveMesh("CI_RuffledLettuce",lettuce,triangles);var mat=Colour("Lettuce");mat.SetFloat("_Cull",0);MK.Part(g,"Ruffled lettuce",leaf,mat,Vector3.zero);
            MK.Part(g,"Sesame bun crown",MK.Lathe("CI_BunCrown",new[]{new Vector2(0,0),new Vector2(.06f,0),new Vector2(.064f,.011f),new Vector2(.059f,.027f),new Vector2(.044f,.043f),new Vector2(.021f,.051f),new Vector2(0,.053f)},32),Food("Toasted brioche",2,Color.white),new Vector3(0,.055f,0));
            for(int i=0;i<22;i++)
            {
                float a=i*2.399963f,r=Mathf.Sqrt((i+.5f)/22)*.047f,y=.055f+.053f-.024f*(r/.047f)*(r/.047f);
                var seed=Rod(g,"Sesame seed",new Vector3(Mathf.Cos(a)*r,y,Mathf.Sin(a)*r),.0014f,.0045f,"Seeds",new Vector3(70,i*37,0));seed.transform.localScale=new Vector3(1,1,.48f);
            }
        }
        static Mesh SaveMesh(string name,List<Vector3> v,List<int> tri)
        {
            Folder(Art+"/Meshes");string path=Art+"/Meshes/"+name+".asset";
            var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(path);bool create=!mesh;if(create)mesh=new Mesh{name=name};mesh.Clear();mesh.SetVertices(v);mesh.SetTriangles(tri,0);mesh.uv=v.Select(p=>new Vector2(p.x,p.z)).ToArray();mesh.RecalculateNormals();mesh.RecalculateBounds();
            if(create)AssetDatabase.CreateAsset(mesh,path);else EditorUtility.SetDirty(mesh);return mesh;
        }
        public static Transform Meal(Transform p,Vector3 at,float yaw,int variant)
        {
            var g=Group(p,"Combover meal tray "+variant,at,yaw);
            Box(g,"Moulded tray well",new Vector3(0,.007f,0),new Vector3(.44f,.014f,.31f),"Black",.022f);
            foreach(int s in new[]{-1,1})
            {
                Box(g,"Raised tray end",new Vector3(s*.22f,.016f,0),new Vector3(.009f,.025f,.31f),"Black",.004f);
                Box(g,"Raised tray lip",new Vector3(0,.016f,s*.155f),new Vector3(.44f,.025f,.009f),"Black",.004f);
            }
            Box(g,"Greaseproof liner",new Vector3(0,.015f,0),new Vector3(.41f,.001f,.28f),"Paper",.003f);
            for(int x=-2;x<=2;x++)for(int z=-1;z<=1;z++)Face(g,"Small liner burger print",new Vector3(x*.071f,.016f,z*.085f),Vector2.one*.035f,Print("Combover packaging","Assets/_Project/StorefrontBranding/Textures/Combover_Badge.png"),new Vector3(-90,0,0));
            if(variant!=2)Burger(g,new Vector3(-.08f,.018f,-.005f));
            Fries(g,new Vector3(.09f,.018f,.02f),variant+37);Cup(g,new Vector3(.15f,.018f,-.085f),-15);
            Box(g,"Folded paper napkin",new Vector3(-.12f,.02f,.095f),new Vector3(.105f,.003f,.07f),"White",.001f,new Vector3(0,-8,0));
            Merge(g,"Meal_"+variant);return g;
        }
        public static Transform Bag(Transform parent,Vector3 at,bool retail=false,float yaw=0)
        {
            var g=Group(parent,retail?"Wal-Debt handled paper bag":"Combover folded takeout bag",at,yaw);float h=retail?.31f:.23f,w=retail?.26f:.19f,d=retail?.15f:.11f;
            Box(g,"Front paper panel",new Vector3(0,h/2,d/2),new Vector3(w,h,.002f),"Kraft",.002f);
            Box(g,"Back paper panel",new Vector3(0,h/2,-d/2),new Vector3(w,h,.002f),"Kraft",.002f);
            foreach(int s in new[]{-1,1}){Box(g,"Side gusset",new Vector3(s*w/2,h/2,0),new Vector3(.002f,h,d),"Paper",.001f);Box(g,"Folded seam",new Vector3(s*(w/2-.008f),h/2,d/2+.001f),new Vector3(.006f,h,.002f),"Paper",.001f);}
            Box(g,"Bag bottom",new Vector3(0,.002f,0),new Vector3(w,.004f,d),"Kraft");
            if(retail)
            {
                foreach(int s in new[]{-1,1})MK.Part(g,"Twisted paper handle",MK.Arc("CI_PaperHandle",.055f,.004f,0,180,16,6),Colour("Paper"),new Vector3(0,h,s*d*.4f));
                RetailMark(g,new Vector3(0,h*.6f,d/2+.002f),w*.85f);
                RetailMark(g,new Vector3(0,h*.6f,-d/2-.002f),w*.85f,true);
            }
            else
            {
                Box(g,"Folded bag closure",new Vector3(0,h-.015f,0),new Vector3(w,.03f,d*.8f),"Kraft",.004f);Badge(g,new Vector3(0,h*.52f,d/2+.002f),.1f);
                Box(g,"Order receipt",new Vector3(w*.28f,h*.76f,d/2+.003f),new Vector3(.045f,.08f,.001f),"White",.001f,new Vector3(0,0,-5));
            }
            Merge(g,retail?"RetailBag":"TakeoutBag");return g;
        }
        public static void Cereal(Transform p,Vector3 at,int flavour,float yaw=0)
        {
            var g=Group(p,"Grate Value cereal carton "+flavour,at,yaw);string[] colours={"Blue","Yellow","Kraft","Red"};
            Box(g,"Printed folded carton",new Vector3(0,.135f,0),new Vector3(.18f,.27f,.065f),colours[flavour%4],.002f);
            var m=Print("Cereal front "+flavour,Art+"/Textures/GrateValue_CerealAtlas.png");m.mainTextureScale=Vector2.one*.48f;m.mainTextureOffset=new Vector2((flavour%2)*.5f+.01f,(flavour<2?.5f:0)+.01f);
            Face(g,"Cereal package front",new Vector3(0,.135f,.033f),new Vector2(.176f,.266f),m);
            Box(g,"Folded top seam",new Vector3(0,.27f,0),new Vector3(.176f,.002f,.06f),"Paper",.001f);
        }
        public static void Merge(Transform g,string key)
        {
            var parts=g.GetComponentsInChildren<MeshFilter>().Where(f=>f.GetComponent<MeshRenderer>()&&f.sharedMesh).ToArray();
            foreach(var group in parts.GroupBy(f=>f.GetComponent<MeshRenderer>().sharedMaterial))
            {
                var combine=group.Select(f=>new CombineInstance{mesh=f.sharedMesh,transform=g.worldToLocalMatrix*f.transform.localToWorldMatrix}).ToArray();
                var mesh=new Mesh{name="CI_"+key+"_"+group.Key.name};mesh.indexFormat=IndexFormat.UInt32;mesh.CombineMeshes(combine,true,true);mesh.RecalculateBounds();
                string path=Art+"/Meshes/"+mesh.name+".asset";var old=AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if(old){UpdateMesh(old,mesh);Object.DestroyImmediate(mesh);mesh=old;}else AssetDatabase.CreateAsset(mesh,path);
                foreach(var f in group)Object.DestroyImmediate(f.gameObject);
                MK.Part(g,"Batched "+group.Key.name,mesh,group.Key,Vector3.zero);
            }
        }
        public static void BakeLabels(params Transform[] frames)
        { BakeLabelsScoped("",frames); }
        public static void BakeLabelsScoped(string scope,params Transform[] frames)
        {
            var texts=frames.SelectMany(f=>f.GetComponentsInChildren<TextMesh>(true)).ToArray();
            var font=Resources.Load<Font>("WorldTypography/Barlow-Medium") ?? Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            foreach(var text in texts){text.font=font;text.fontStyle=FontStyle.Normal;}
            foreach(var style in texts.GroupBy(t=>t.fontStyle))font.RequestCharactersInTexture(new string(string.Join("",style.Select(t=>t.text)).Where(c=>c!='\n'&&c!='\r').Distinct().ToArray()),96,style.Key);
            // Freeze the glyph atlas and geometry: no dynamic font atlas rebuilds or overlay text at runtime.
            var source=font.material.mainTexture;var rt=RenderTexture.GetTemporary(source.width,source.height,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear);
            Graphics.Blit(source,rt);var oldRt=RenderTexture.active;RenderTexture.active=rt;
            var texture=new Texture2D(source.width,source.height,TextureFormat.RGBA32,false,true){name="Commercial label glyphs",filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp};
            texture.ReadPixels(new Rect(0,0,source.width,source.height),0,0);texture.Apply();RenderTexture.active=oldRt;RenderTexture.ReleaseTemporary(rt);
            string atlasPath=Art+"/Meshes/"+scope+"PrintedGlyphAtlas.asset";var atlas=AssetDatabase.LoadAssetAtPath<Texture2D>(atlasPath);
            if(atlas){atlas.Reinitialize(texture.width,texture.height,TextureFormat.RGBA32,false);atlas.SetPixels32(texture.GetPixels32());atlas.Apply();Object.DestroyImmediate(texture);EditorUtility.SetDirty(atlas);}else{AssetDatabase.CreateAsset(texture,atlasPath);atlas=texture;}
            var shader=Shader.Find("ProjectHollywood/Printed Item Text");if(!shader)throw new System.InvalidOperationException("Missing printed label shader");
            string materialPath=Art+"/Materials/"+scope+"PrintedGlyphs.mat";var material=AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if(!material){material=new Material(shader);AssetDatabase.CreateAsset(material,materialPath);}else material.shader=shader;
            material.SetTexture("_MainTex",atlas);material.enableInstancing=true;EditorUtility.SetDirty(material);
            foreach(var frame in frames)
            {
                var vertices=new List<Vector3>();var uvs=new List<Vector2>();var colours=new List<Color>();var triangles=new List<int>();
                foreach(var text in frame.GetComponentsInChildren<TextMesh>(true))
                {
                    var points=new List<Vector3>();var coords=new List<Vector2>();var indices=new List<int>();var lines=text.text.Split('\n');
                    for(int line=0;line<lines.Length;line++)
                    {
                        float x=0,y=-line*108;foreach(char c in lines[line])if(font.GetCharacterInfo(c,out var glyph,96,text.fontStyle))x-=glyph.advance*.5f;
                        foreach(char ch in lines[line])
                        {
                            if(!font.GetCharacterInfo(ch,out var info,96,text.fontStyle))continue;
                            int n=points.Count;
                            points.AddRange(new[]{new Vector3(x+info.minX,y+info.minY,0),new Vector3(x+info.maxX,y+info.minY,0),new Vector3(x+info.maxX,y+info.maxY,0),new Vector3(x+info.minX,y+info.maxY,0)});
                            coords.AddRange(new[]{info.uvBottomLeft,info.uvBottomRight,info.uvTopRight,info.uvTopLeft});indices.AddRange(new[]{n,n+2,n+1,n,n+3,n+2});x+=info.advance;
                        }
                    }
                    if(points.Count==0)continue;
                    var bounds=new Bounds(points[0],Vector3.zero);foreach(var point in points)bounds.Encapsulate(point);
                    var size=LabelSizes[text];float scale=Mathf.Min(size.x/Mathf.Max(.001f,bounds.size.x),size.y/Mathf.Max(.001f,bounds.size.y));
                    var matrix=frame.worldToLocalMatrix*text.transform.localToWorldMatrix;int start=vertices.Count;
                    vertices.AddRange(points.Select(p=>matrix.MultiplyPoint3x4((p-bounds.center)*scale)));uvs.AddRange(coords);colours.AddRange(points.Select(p=>text.color));triangles.AddRange(indices.Select(i=>i+start));
                    Object.DestroyImmediate(text.gameObject);
                }
                var mesh=new Mesh{name="CI_"+scope+(frame==frames[0]?"Restaurant":"Store")+"_PrintedLabels",indexFormat=IndexFormat.UInt32};mesh.SetVertices(vertices);mesh.SetUVs(0,uvs);mesh.SetColors(colours);mesh.SetTriangles(triangles,0);mesh.RecalculateNormals();mesh.RecalculateBounds();
                string path=Art+"/Meshes/"+mesh.name+".asset";var old=AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if(old){UpdateMesh(old,mesh);Object.DestroyImmediate(mesh);mesh=old;}else AssetDatabase.CreateAsset(mesh,path);
                MK.Part(frame,"Batched physical printed labels",mesh,material,Vector3.zero,null,null,false);
            }
            LabelSizes.Clear();
        }
        static void UpdateMesh(Mesh target,Mesh source)
        {
            target.Clear();target.indexFormat=source.indexFormat;target.vertices=source.vertices;target.uv=source.uv;
            target.normals=source.normals;target.tangents=source.tangents;target.colors=source.colors;target.triangles=source.triangles;
            target.RecalculateBounds();target.UploadMeshData(false);EditorUtility.SetDirty(target);
        }
    }
}
#endif
