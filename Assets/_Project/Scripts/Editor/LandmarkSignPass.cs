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

namespace ProjectHollywood.Editor
{
    /// <summary>Authored identities for the main arrival signs, applied to the existing saved environments.</summary>
    public static class LandmarkSignPass
    {
        const string Art = "Assets/_Project/Art/LandmarkSigns";
        const string Output = "Recordings/LandmarkSigns_2026-11-09";
        static readonly Color Cream = new Color(.98f,.89f,.68f);
        static readonly Color Gold = new Color(.76f,.48f,.18f);
        static readonly Color Mint = new Color(.42f,1f,.72f);
        static readonly Color Rose = new Color(1f,.38f,.65f);
        static string sceneKey;
        static readonly List<string> Log = new List<string>();

        [MenuItem("ProjectHollywood/Art/Build landmark sign identities")]
        public static void Build()
        {
            Directory.CreateDirectory(Output+"/Backups");
            Directory.CreateDirectory(Art+"/Meshes");Directory.CreateDirectory(Art+"/Materials");AssetDatabase.Refresh();
            ShaderUtil.allowAsyncCompilation=false; Log.Clear();
            foreach(string name in new[]{"AfterParty","CristalLake","FreakwoodHills","WhiteParty"})
            {
                sceneKey=name;
                string path="Assets/_Project/Scenes/"+name+".unity";
                var scene=EditorSceneManager.OpenScene(path,OpenSceneMode.Single);
                string backup=Output+"/Backups/"+name+".unity";if(!File.Exists(backup))File.Copy(path,backup);
                var collision=Collision(scene);int networks=All<NetworkObject>(scene).Length;
                var texts=All<TextMesh>(scene).Where(t=>!InIdentity(t.transform)).ToArray();
                if(name=="AfterParty")
                {
                    var oil=texts.Single(t=>t.text=="BABY OIL OUTLET");
                    var assembly=oil.transform.parent;
                    Work("OilOutlet",assembly.TransformPoint(new Vector3(0,9.7f,-.13f)),oil.transform.rotation,10.2f,4.1f,
                        ()=>Hide(assembly,"BABY OIL OUTLET","BUY 1,000 BOTTLES · GET 1,000 FREE","WHOLESALE  ·  CASH ONLY  ·  OPEN ALL NIGHT"),Oil,assembly);
                    var hex=texts.Single(t=>t.text=="HEXLEAF");var cabinet=hex.transform.parent;
                    Work("HexLeaf",cabinet.TransformPoint(new Vector3(0,0,.24f)),hex.transform.rotation,9.5f,1.65f,
                        ()=>{Hide(cabinet,"HEXLEAF","CANNABIS  ·  EST. 2024  ·  OPEN LATE");var old=cabinet.Find("Hex badge");if(old)foreach(var r in old.GetComponentsInChildren<Renderer>())r.enabled=false;},Hex,cabinet);
                    var stage=texts.Single(t=>t.text=="THE AFTER-PARTY");
                    Work("AfterPartyStage",stage.transform.position+stage.transform.up*-.12f-stage.transform.forward*.08f,stage.transform.rotation,8f,1.8f,
                        ()=>Hide(stage.transform.parent,"THE AFTER-PARTY","NO PHONES · NO SNITCHES · NO LEAVING"),Stage,stage.transform.parent);
                }
                if(name=="CristalLake")
                {
                    var gates=texts.Where(t=>t.text=="CRISTAL LAKE"&&t.transform.parent.name.Contains("old camp gate")).ToArray();
                    foreach(var gate in gates)
                    {
                        bool front=Vector3.Dot(gate.transform.forward,Vector3.forward)>0;
                        Work(front?"LakeArrival":"LakeDeparture",gate.transform.position-gate.transform.up*.22f-gate.transform.forward*.07f,gate.transform.rotation,7.2f,1.38f,
                            ()=>{gate.GetComponent<Renderer>().enabled=false;foreach(var t in gates[0].transform.parent.GetComponentsInChildren<TextMesh>().Where(t=>!InIdentity(t.transform)&&t!=gate&&t.text!="CRISTAL LAKE"&&Vector3.Dot(t.transform.forward,gate.transform.forward)>.9f))if(t.text.Contains("WRITING RETREAT")||t.text.Contains("NO PHONES"))t.GetComponent<Renderer>().enabled=false;},r=>Lake(r,!front),gate.transform.parent);
                    }
                    var lodge=texts.Single(t=>t.text=="CRISTAL LAKE LODGE");
                    Work("LakeLodge",lodge.transform.position-lodge.transform.forward*.05f,lodge.transform.rotation,3.3f,.72f,
                        ()=>lodge.GetComponent<Renderer>().enabled=false,Lodge,lodge.transform.parent);
                }
                if(name=="FreakwoodHills")
                {
                    var bar=texts.Single(t=>t.text=="AFTER HOURS"&&t.GetComponent<Renderer>().bounds.size.magnitude>1);
                    Work("AfterHours",bar.transform.position-bar.transform.forward*.07f,bar.transform.rotation,5.3f,1.45f,
                        ()=>bar.GetComponent<Renderer>().enabled=false,AfterHours,bar.transform.parent);
                }
                if(name=="WhiteParty")
                {
                    var title=texts.Where(t=>t.text=="WHITE PARTY").OrderByDescending(t=>t.GetComponent<Renderer>().bounds.size.magnitude).First();
                    Work("WhiteParty",title.transform.position-title.transform.forward*.08f,title.transform.rotation,4.4f,1.25f,
                        ()=>title.GetComponent<Renderer>().enabled=false,White,title.transform.parent);
                }
                if(Collision(scene)!=collision||All<NetworkObject>(scene).Length!=networks)throw new InvalidOperationException("Gameplay geometry changed in "+name);
                EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);AssetDatabase.SaveAssets();
                Log.Add(name+": existing colliders/transforms and network object count unchanged.");File.WriteAllLines(Output+"/verification.txt",Log);
            }
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        }

        static T[] All<T>(Scene s) where T:Component=>s.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<T>(true)).ToArray();
        static bool InIdentity(Transform t){for(;t;t=t.parent)if(t.name.StartsWith("Landmark identity:"))return true;return false;}
        static string Collision(Scene s)=>string.Join("\n",All<Collider>(s).Select(c=>c.GetEntityId()+":"+c.enabled+":"+c.isTrigger+":"+c.transform.position.ToString("F5")+":"+c.transform.rotation.ToString("F5")+":"+c.transform.lossyScale.ToString("F5")).OrderBy(x=>x));
        static void Hide(Transform parent,params string[] names){foreach(var t in parent.GetComponentsInChildren<TextMesh>(true))if(!InIdentity(t.transform)&&names.Contains(t.text))t.GetComponent<Renderer>().enabled=false;}

        static void Work(string key,Vector3 position,Quaternion rotation,float width,float height,Action hide,Action<Transform> design,Transform parent)
        {
            string id="Landmark identity: "+key;
            string beforePath=Output+"/"+key+"_before.png";
            if(!File.Exists(beforePath))Capture(position,rotation,width,height,beforePath);
            var old=parent.Find(id);if(old)UnityEngine.Object.DestroyImmediate(old.gameObject);
            hide();var go=new GameObject(id);var root=go.transform;root.SetParent(parent,false);root.SetPositionAndRotation(position,rotation);
            // Scene groups are authored at unit scale; keep all new dimensions in world metres.
            root.localScale=new Vector3(1/parent.lossyScale.x,1/parent.lossyScale.y,1/parent.lossyScale.z);
            design(root);Batch(root,key);
            if(go.GetComponentsInChildren<Collider>(true).Length!=0||go.GetComponentsInChildren<NetworkObject>(true).Length!=0)throw new InvalidOperationException("Cosmetic sign added gameplay components");
            Capture(position,rotation,width,height,Output+"/"+key+"_after.png");
            Capture(position+rotation*new Vector3(-width*.12f,0,-width*.18f),rotation,width*2.2f,height,Output+"/"+key+"_distance.png");
            Log.Add(sceneKey+" / "+key+": authored silhouette, emblem and lettering; close and distance captures saved.");
        }

        static Material Ink(string name,Color color)
        {
            string path=Art+"/Materials/"+name+".mat";var m=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(!m){m=new Material(Shader.Find("ProjectHollywood/Printed sign panel"));AssetDatabase.CreateAsset(m,path);}
            m.SetColor("_BaseColor",color);m.SetColor("_EmissionColor",Color.black);m.enableInstancing=true;EditorUtility.SetDirty(m);return m;
        }
        static Material Brass=>Ink("Champagne brass",Gold);
        static Material Pearl=>Ink("Warm porcelain",Cream);
        static Material Green=>Ink("Jade light",Mint);
        static Material Pink=>Ink("Rose neon",Rose);

        static void Lake(Transform r,bool departure)
        {
            Plate(r,"Lake enamel",7.15f,1.28f,new Color(.022f,.07f,.075f));
            Outline(r,7.02f,1.15f,.014f,Brass);Outline(r,6.86f,1.01f,.006f,Brass);
            Crest(r,new Vector2(-2.78f,0),.44f);
            Type(r,"CRISTAL LAKE",new Vector2(.42f,.18f),5.4f,.49f,Cream,true);
            Type(r,departure?"NO PHONES PAST THIS POINT":"A WRITING RETREAT  ·  EST. 1997",new Vector2(.42f,-.28f),5.05f,.17f,Cream,false);
            Stroke(r,new[]{new Vector2(-2.05f,-.025f),new Vector2(2.93f,-.025f)},.008f,-.055f,Brass);
        }
        static void Lodge(Transform r)
        {
            Plate(r,"Lodge enamel",3.26f,.65f,new Color(.022f,.07f,.075f));Outline(r,3.15f,.54f,.008f,Brass);
            Crest(r,new Vector2(-1.28f,0),.21f);Type(r,"CRISTAL LAKE",new Vector2(.24f,.10f),2.38f,.24f,Cream,true);
            Type(r,"THE LODGE",new Vector2(.24f,-.16f),1.95f,.11f,Cream,false);
        }
        static void Crest(Transform r,Vector2 at,float size)
        {
            Circle(r,at,size,.011f,-.065f,Brass);
            Stroke(r,new[]{at+new Vector2(-.7f,-.05f)*size,at+new Vector2(-.16f,.55f)*size,at+new Vector2(.19f,.11f)*size,at+new Vector2(.40f,.42f)*size,at+new Vector2(.72f,-.05f)*size},.015f,-.07f,Brass);
            for(int i=0;i<3;i++){var p=new List<Vector2>();for(int j=0;j<=20;j++){float x=-.65f+j*.065f;p.Add(at+new Vector2(x,-.23f-i*.17f+Mathf.Sin(x*6+i)*.035f)*size);}Stroke(r,p.ToArray(),.009f,-.07f,Brass);}
        }
        static void Hex(Transform r)
        {
            Plate(r,"HexLeaf cabinet",9.4f,1.5f,new Color(.009f,.037f,.027f));Outline(r,9.23f,1.33f,.025f,Green);
            var hex=Enumerable.Range(0,7).Select(i=>new Vector2(-3.72f+Mathf.Cos(i*Mathf.PI/3)*.56f,Mathf.Sin(i*Mathf.PI/3)*.56f)).ToArray();Stroke(r,hex,.025f,-.07f,Green);
            for(int i=-2;i<=2;i++)
            {
                float a=i*.48f;var from=new Vector2(-3.72f,-.27f);var tip=from+new Vector2(Mathf.Sin(a),Mathf.Cos(a))*(i==0?.74f:.61f);
                var mid=(from+tip)*.5f;var normal=new Vector2(-(tip-from).y,(tip-from).x).normalized*.085f;
                Polygon(r,"Leaf blade",new[]{from,mid-normal,tip,mid+normal},-.10f,.028f,Green);
            }
            Type(r,"HEXLEAF",new Vector2(.48f,.12f),6.8f,1.05f,Mint,false);
            Type(r,"CANNABIS  ·  EST. 2024  ·  OPEN LATE",new Vector2(.48f,-.48f),6.2f,.17f,new Color(.76f,.91f,.8f),false);
            Stroke(r,new[]{new Vector2(-2.6f,-.27f),new Vector2(3.65f,-.27f)},.008f,-.08f,Green);
        }
        static void Oil(Transform r)
        {
            Plate(r,"Oil brand burgundy",10.14f,3.64f,new Color(.12f,.018f,.04f));Outline(r,9.93f,3.43f,.018f,Brass);
            // An actual extruded bottle silhouette, with shoulder taper, raised label and a ribbed cap.
            var bottle=new[]{new Vector2(-.58f,-1.15f),new Vector2(.58f,-1.15f),new Vector2(.65f,-1.02f),new Vector2(.65f,.60f),new Vector2(.35f,.97f),new Vector2(.35f,1.20f),new Vector2(-.35f,1.20f),new Vector2(-.35f,.97f),new Vector2(-.65f,.60f),new Vector2(-.65f,-1.02f)};
            Polygon(r,"Bottle silhouette",bottle.Select(p=>p+new Vector2(-3.55f,-.02f)).ToArray(),-.10f,.12f,Pearl);
            Rect(r,"Copper cap",new Vector2(-3.55f,1.23f),.80f,.25f,-.14f,Brass);
            for(int i=0;i<7;i++)Stroke(r,new[]{new Vector2(-3.88f+i*.11f,1.14f),new Vector2(-3.88f+i*.11f,1.32f)},.012f,-.18f,Pearl);
            Rect(r,"Bottle label",new Vector2(-3.55f,-.04f),1.05f,1.0f,-.245f,Ink("Bottle label burgundy",new Color(.12f,.018f,.04f)));
            Type(r,"BO",new Vector2(-3.55f,.05f),.83f,.43f,Cream,true,-.27f);
            Type(r,"PURE EXCESS",new Vector2(-3.55f,-.28f),.86f,.09f,Cream,false,-.27f);
            Type(r,"BABY OIL",new Vector2(1.0f,.73f),6.9f,1.20f,Cream,false);
            Type(r,"OUTLET",new Vector2(1.0f,-.12f),6.9f,.85f,Gold,false);
            Stroke(r,new[]{new Vector2(-2.16f,-.64f),new Vector2(4.25f,-.64f)},.012f,-.08f,Brass);
            Type(r,"BUY 1,000 BOTTLES · GET 1,000 FREE",new Vector2(1f,-1.0f),6.7f,.25f,Cream,false);
            Type(r,"WHOLESALE  ·  CASH ONLY  ·  OPEN ALL NIGHT",new Vector2(1f,-1.43f),6.7f,.16f,Cream,false);
        }
        static void White(Transform r)
        {
            Plate(r,"White Party midnight",4.36f,1.18f,new Color(.025f,.023f,.04f));Outline(r,4.22f,1.04f,.012f,Pearl);
            foreach(int s in new[]{-1,1})for(int i=0;i<3;i++)
                Stroke(r,new[]{new Vector2(s*(1.68f+i*.12f),-.32f+i*.08f),new Vector2(s*(1.78f+i*.12f),0),new Vector2(s*(1.68f+i*.12f),.32f-i*.08f)},.014f,-.07f,Brass);
            Type(r,"WHITE PARTY",new Vector2(0,0),3.25f,.68f,Cream,true);
            Diamond(r,new Vector2(0,.40f),.09f,Brass);Diamond(r,new Vector2(0,-.40f),.06f,Pink);
            Stroke(r,new[]{new Vector2(-1.18f,.40f),new Vector2(-.18f,.40f)},.008f,-.07f,Brass);
            Stroke(r,new[]{new Vector2(.18f,.40f),new Vector2(1.18f,.40f)},.008f,-.07f,Brass);
        }
        static void AfterHours(Transform r)
        {
            Plate(r,"After Hours plum",5.25f,1.32f,new Color(.035f,.013f,.045f));Outline(r,5.08f,1.16f,.018f,Pink);
            var moon=Enumerable.Range(0,35).Select(i=>new Vector2(-2.06f+Mathf.Cos((45+i*8)*Mathf.Deg2Rad)*.38f,Mathf.Sin((45+i*8)*Mathf.Deg2Rad)*.38f)).ToArray();Stroke(r,moon,.035f,-.10f,Pink);
            Diamond(r,new Vector2(-1.92f,.15f),.075f,Green);
            Type(r,"AFTER HOURS",new Vector2(.35f,.10f),3.7f,.55f,Rose,false);
            Type(r,"THE CHATEAU  ·  LATE SET",new Vector2(.35f,-.36f),3.5f,.13f,new Color(.52f,.89f,.86f),false);
        }
        static void Stage(Transform r)
        {
            Plate(r,"After Party stage aubergine",7.8f,1.65f,new Color(.045f,.018f,.06f));Outline(r,7.62f,1.47f,.018f,Pink);
            Type(r,"THE AFTER-PARTY",new Vector2(.35f,.16f),6.1f,.65f,Cream,false);
            Type(r,"NO PHONES · NO SNITCHES · NO LEAVING",new Vector2(.35f,-.49f),6.2f,.19f,Rose,false);
            var bolt=new[]{new Vector2(-3.20f,.65f),new Vector2(-3.70f,-.06f),new Vector2(-3.24f,-.06f),new Vector2(-3.48f,-.65f),new Vector2(-2.82f,.18f),new Vector2(-3.28f,.18f)};
            Polygon(r,"Stage lightning",bolt,-.09f,.055f,Brass);
        }

        static void Type(Transform r,string content,Vector2 at,float width,float height,Color color,bool serif,float z=-.11f)
        {
            var go=new GameObject("Lettering: "+content);go.transform.SetParent(r,false);go.transform.localPosition=new Vector3(at.x,at.y,z);
            var text=go.AddComponent<TextMesh>();text.font=Resources.Load<Font>("WorldTypography/"+(serif?"HollywoodEstate-Bold":height<.3f?"Barlow-Medium":"BarlowCondensed-SemiBold"));
            text.text=content;text.fontSize=96;text.characterSize=.03f;text.anchor=TextAnchor.MiddleCenter;text.alignment=TextAlignment.Center;text.color=color;
            text.font.RequestCharactersInTexture(content,96,FontStyle.Normal);var renderer=go.GetComponent<MeshRenderer>();renderer.sharedMaterial=WorldTypography.MaterialFor(text.font);
            var b=renderer.localBounds.size;if(b.x>.0001f&&b.y>.0001f)text.characterSize*=Mathf.Min(width/b.x,height/b.y);
            go.AddComponent<WorldSignTypography>();renderer.shadowCastingMode=ShadowCastingMode.Off;go.isStatic=true;
        }
        static void Plate(Transform r,string name,float w,float h,Color color)
        {
            float c=Mathf.Min(h*.16f,.12f);var p=new[]{new Vector2(-w/2+c,-h/2),new Vector2(w/2-c,-h/2),new Vector2(w/2,-h/2+c),new Vector2(w/2,h/2-c),new Vector2(w/2-c,h/2),new Vector2(-w/2+c,h/2),new Vector2(-w/2,h/2-c),new Vector2(-w/2,-h/2+c)};
            Polygon(r,name,p,0,.065f,Ink(name,color));
        }
        static void Rect(Transform r,string name,Vector2 at,float w,float h,float z,Material m)=>Polygon(r,name,new[]{at+new Vector2(-w/2,-h/2),at+new Vector2(w/2,-h/2),at+new Vector2(w/2,h/2),at+new Vector2(-w/2,h/2)},z,.025f,m);
        static void Outline(Transform r,float w,float h,float radius,Material m)
        {float c=.08f;Stroke(r,new[]{new Vector2(-w/2+c,-h/2),new Vector2(w/2-c,-h/2),new Vector2(w/2,-h/2+c),new Vector2(w/2,h/2-c),new Vector2(w/2-c,h/2),new Vector2(-w/2+c,h/2),new Vector2(-w/2,h/2-c),new Vector2(-w/2,-h/2+c),new Vector2(-w/2+c,-h/2)},radius,-.055f,m);}
        static void Diamond(Transform r,Vector2 at,float size,Material m)=>Polygon(r,"Lozenge",new[]{at+Vector2.down*size,at+Vector2.right*size,at+Vector2.up*size,at+Vector2.left*size},-.075f,.025f,m);
        static void Circle(Transform r,Vector2 at,float size,float radius,float z,Material m)=>Stroke(r,Enumerable.Range(0,49).Select(i=>at+new Vector2(Mathf.Cos(i*Mathf.PI/24),Mathf.Sin(i*Mathf.PI/24))*size).ToArray(),radius,z,m);

        static void Stroke(Transform r,Vector2[] p,float radius,float z,Material mat)
        {
            var v=new List<Vector3>();var tri=new List<int>();const int sides=8;
            for(int i=0;i<p.Length;i++)
            {
                var tangent=(p[Mathf.Min(i+1,p.Length-1)]-p[Mathf.Max(0,i-1)]).normalized;var n=new Vector2(-tangent.y,tangent.x);
                for(int j=0;j<sides;j++){float a=j*Mathf.PI*2/sides;v.Add(new Vector3(p[i].x+n.x*Mathf.Cos(a)*radius,p[i].y+n.y*Mathf.Cos(a)*radius,z+Mathf.Sin(a)*radius));}
            }
            for(int i=0;i<p.Length-1;i++)for(int j=0;j<sides;j++){int a=i*sides+j,b=i*sides+(j+1)%sides,c=a+sides,d=b+sides;tri.AddRange(new[]{a,b,c,b,d,c});}
            Part(r,"Raised tubing",v,tri,mat);
        }
        // Ear clipping keeps concave brand marks (the bottle and lightning bolt) from acquiring stray triangles.
        static void Polygon(Transform r,string name,Vector2[] p,float z,float depth,Material m)
        {
            float area=0;for(int i=0;i<p.Length;i++)area+=p[i].x*p[(i+1)%p.Length].y-p[(i+1)%p.Length].x*p[i].y;
            if(area<0)p=p.Reverse().ToArray();
            var v=new List<Vector3>();var tri=new List<int>();foreach(var point in p)v.Add(new Vector3(point.x,point.y,z));foreach(var point in p)v.Add(new Vector3(point.x,point.y,z+depth));
            var ids=Enumerable.Range(0,p.Length).ToList();float Cross(Vector2 a,Vector2 b)=>a.x*b.y-a.y*b.x;
            int guard=0;
            while(ids.Count>2&&guard++<p.Length*p.Length)
            {
                bool cut=false;
                for(int i=0;i<ids.Count;i++)
                {
                    int a=ids[(i+ids.Count-1)%ids.Count],b=ids[i],c=ids[(i+1)%ids.Count];if(Cross(p[b]-p[a],p[c]-p[b])<=.000001f)continue;
                    bool inside=ids.Any(k=>k!=a&&k!=b&&k!=c&&Cross(p[b]-p[a],p[k]-p[a])>=0&&Cross(p[c]-p[b],p[k]-p[b])>=0&&Cross(p[a]-p[c],p[k]-p[c])>=0);
                    if(inside)continue;tri.AddRange(new[]{a,c,b,a+p.Length,b+p.Length,c+p.Length});ids.RemoveAt(i);cut=true;break;
                }
                if(!cut)throw new InvalidOperationException("Invalid sign polygon: "+name);
            }
            for(int i=0;i<p.Length;i++){int j=(i+1)%p.Length;tri.AddRange(new[]{i,j,j+p.Length,i,j+p.Length,i+p.Length});}
            Part(r,name,v,tri,m);
        }
        static void Part(Transform parent,string name,List<Vector3> vertices,List<int> triangles,Material mat)
        {
            var mesh=new Mesh{name=name};mesh.SetVertices(vertices);mesh.SetTriangles(triangles,0);mesh.RecalculateNormals();mesh.RecalculateBounds();
            var go=new GameObject(name,typeof(MeshFilter),typeof(MeshRenderer));go.transform.SetParent(parent,false);go.GetComponent<MeshFilter>().sharedMesh=mesh;go.GetComponent<MeshRenderer>().sharedMaterial=mat;
        }
        static void Batch(Transform root,string key)
        {
            var parts=root.GetComponentsInChildren<MeshFilter>();
            foreach(var group in parts.GroupBy(p=>p.GetComponent<MeshRenderer>().sharedMaterial))
            {
                var source=new Mesh{name="LM_"+sceneKey+"_"+key+"_"+group.Key.name};
                source.CombineMeshes(group.Select(p=>new CombineInstance{mesh=p.sharedMesh,transform=root.worldToLocalMatrix*p.transform.localToWorldMatrix}).ToArray(),true,true);
                string path=Art+"/Meshes/"+source.name+".asset";var saved=AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if(saved){EditorUtility.CopySerialized(source,saved);UnityEngine.Object.DestroyImmediate(source);}else{AssetDatabase.CreateAsset(source,path);saved=source;}
                var go=new GameObject(group.Key.name,typeof(MeshFilter),typeof(MeshRenderer));go.transform.SetParent(root,false);go.GetComponent<MeshFilter>().sharedMesh=saved;go.GetComponent<MeshRenderer>().sharedMaterial=group.Key;go.isStatic=true;
            }
            foreach(var part in parts){var mesh=part.sharedMesh;UnityEngine.Object.DestroyImmediate(part.gameObject);UnityEngine.Object.DestroyImmediate(mesh);}
        }
        static void Capture(Vector3 at,Quaternion rotation,float width,float height,string path)
        {
            var go=new GameObject("Landmark review camera");var camera=go.AddComponent<Camera>();camera.fieldOfView=48;camera.nearClipPlane=.03f;camera.farClipPlane=500;camera.allowHDR=true;
            camera.transform.SetPositionAndRotation(at-rotation*Vector3.forward*Mathf.Max(width*.82f,height*1.6f),rotation);
            camera.clearFlags=CameraClearFlags.Skybox;var target=RenderTexture.GetTemporary(1440,900,24);camera.targetTexture=target;camera.Render();
            var previous=RenderTexture.active;RenderTexture.active=target;var image=new Texture2D(1440,900,TextureFormat.RGB24,false);image.ReadPixels(new Rect(0,0,1440,900),0,0);image.Apply();File.WriteAllBytes(path,image.EncodeToPNG());
            RenderTexture.active=previous;camera.targetTexture=null;RenderTexture.ReleaseTemporary(target);UnityEngine.Object.DestroyImmediate(image);UnityEngine.Object.DestroyImmediate(go);
        }
    }
}
#endif
