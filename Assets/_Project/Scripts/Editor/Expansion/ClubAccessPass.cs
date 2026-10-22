#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;
using C = ProjectHollywood.Editor.Expansion.CommercialItemModels;
using K = ProjectHollywood.Editor.Expansion.ExpansionKit;

namespace ProjectHollywood.Editor.Expansion
{
    // A scoped, repeatable improvement of the recovered venue. Never rebuilds the district.
    public static class ClubAccessPass
    {
        const string Art = "Assets/_Project/ClubAccess20261021";
        const string PolishName = "After Hours — entrance, stage and architectural lighting";
        static Transform club, frame, pieces, finish;
        static Material graphite, bronze, stone, violet, amber, teal;
        static readonly List<string> changes = new List<string>();

        public static void Apply()
        {
            changes.Clear();
            var scene = EditorSceneManager.OpenScene(ClubAccessReview.ScenePath, OpenSceneMode.Single);
            club = scene.GetRootGameObjects().Single(g => g.name == ClubPass.RootName).transform;
            frame = scene.GetRootGameObjects().Single(g => g.name == ExpansionMansion.RootName).transform.Find("Recovered mansion pieces (source frame)");
            pieces = club.Find("Club pieces (source frame)");
            var old = club.Find(PolishName); if (old) Object.DestroyImmediate(old.gameObject);
            finish = K.Group(club, PolishName);
            C.Folder(Art + "/Materials"); C.Folder(Art + "/Meshes");
            AssetDatabase.StartAssetEditing();
            try
            {
                Materials();
                Entrance();
                Stage();
                Bar();
                Lighting();
                C.BakeLabelsScoped("AfterHours_", finish);
            }
            finally { AssetDatabase.StopAssetEditing(); }
            Physics.SyncTransforms();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
            Directory.CreateDirectory(ClubAccessReview.Output);
            File.WriteAllLines(ClubAccessReview.Output + "/changes.txt", changes);
            Debug.Log("[ClubAccess] Saved: " + string.Join("; ", changes));
        }

        static Material Mat(string name, Color colour, float smoothness = .3f, float metallic = 0, Color? emission = null)
        {
            string path = Art + "/Materials/" + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!m) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
            m.shader=Shader.Find(emission.HasValue?"Universal Render Pipeline/Unlit":"Universal Render Pipeline/Lit");
            m.SetColor("_BaseColor", emission??colour);
            if(m.HasProperty("_Smoothness"))m.SetFloat("_Smoothness", smoothness);
            if(m.HasProperty("_Metallic"))m.SetFloat("_Metallic", metallic); m.enableInstancing = true;
            if (emission.HasValue) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", emission.Value); }
            EditorUtility.SetDirty(m); return m;
        }

        static void Materials()
        {
            graphite = Mat("Club graphite", new Color(.09f,.10f,.12f), .38f, .25f);
            bronze = Mat("Club brushed champagne", new Color(.48f,.31f,.13f), .5f, .72f);
            stone = Mat("Club honed dark stone", new Color(.09f,.11f,.14f), .65f, .12f);
            violet = Mat("Club violet diffuser",new Color(.56f,.32f,.86f),.45f,0,new Color(1.8f,.55f,3.7f));
            teal = Mat("Club teal diffuser",new Color(.3f,.85f,.78f),.45f,0,new Color(.25f,2.1f,1.7f));
            amber = Mat("Club warm route diffuser",new Color(1,.76f,.4f),.45f,0,new Color(2.2f,1.25f,.45f));
            var replacements = new Dictionary<Material,Material>();
            foreach (var r in pieces.GetComponentsInChildren<MeshRenderer>())
            {
                var mats = r.sharedMaterials;
                for (int i=0;i<mats.Length;i++)
                {
                    var source=mats[i]; if(!source)continue;
                    if (source.name.StartsWith("AfterHours ")) continue;
                    if (!replacements.TryGetValue(source,out var copy))
                    {
                        string path=Art+"/Materials/AfterHours_"+source.name+".mat";
                        copy=AssetDatabase.LoadAssetAtPath<Material>(path);
                        if(!copy) {copy=new Material(source);AssetDatabase.CreateAsset(copy,path);}
                        else EditorUtility.CopySerialized(source,copy);
                        copy.name="AfterHours "+source.name; copy.enableInstancing=true;
                        string n=source.name.ToLowerInvariant();
                        if(n.Contains("carpet")) {copy.SetColor("_BaseColor",new Color(.23f,.22f,.3f));copy.SetFloat("_Smoothness",.15f);}
                        else if(n.Contains("leather")||n.Contains("curtain")) {copy.SetColor("_BaseColor",new Color(.32f,.18f,.27f));copy.SetFloat("_Smoothness",.28f);}
                        else if(n.Contains("wood")) {copy.SetColor("_BaseColor",new Color(.31f,.27f,.28f));copy.SetFloat("_Smoothness",.38f);}
                        else if(n.Contains("chrome")) {copy.SetColor("_BaseColor",new Color(.55f,.39f,.2f));copy.SetFloat("_Metallic",.7f);copy.SetFloat("_Smoothness",.55f);}
                        else if(n.Contains("sofa")) {copy.SetColor("_BaseColor",new Color(.36f,.31f,.42f));copy.SetFloat("_Smoothness",.2f);}
                        else if(n.Contains("light")) {copy.EnableKeyword("_EMISSION");copy.SetColor("_EmissionColor",new Color(1.4f,.8f,.3f));}
                        EditorUtility.SetDirty(copy);replacements.Add(source,copy);
                    }
                    mats[i]=copy;
                }
                r.sharedMaterials=mats;
            }
            var marble=pieces.GetComponentsInChildren<MeshRenderer>().SelectMany(r=>r.sharedMaterials).First(m=>m&&m.name.Contains("MarbleTile"));
            stone.CopyPropertiesFromMaterial(marble);stone.SetColor("_BaseColor",new Color(.3f,.32f,.36f));stone.SetFloat("_Smoothness",.55f);stone.SetFloat("_Metallic",.08f);EditorUtility.SetDirty(stone);
            changes.Add($"{replacements.Count} venue-only materials: smoked wood, wine upholstery, brushed brass and warmer practical strips");
        }

        static Transform Piece(int sourceId) => pieces.Cast<Transform>().Single(t=>t.name.Contains("_"+sourceId+"__"));
        static GameObject Block(string name, Vector3 p, Vector3 size, Material mat, bool collision=false) => K.Block(finish,name,p,size,mat,collision,1);

        static void Entrance()
        {
            var seal=frame.parent.GetComponentsInChildren<Transform>(true).FirstOrDefault(t=>t.name=="Lower level seal where the excluded club corridor joined");
            if(seal)seal.gameObject.SetActive(false);
            // These 2.14 m decorative pillar caps left just 57 cm between them at the stair mouth.
            foreach(int id in new[]{4106,4107})
            {
                var p=Piece(id);var scale=p.localScale;
                // Preserve the height and source axis convention (the recovered pieces use Y-up).
                scale.x=Mathf.Sign(scale.x)*.58f;scale.z=Mathf.Sign(scale.z)*.58f;p.localScale=scale;
            }
            // The curved corridor's north wall enclosed the basement landing on the wrong side.
            // Cut a real 3.2 m wide, 3 m high opening; retain the wall outside it with exact UVs/submeshes.
            var wall=Piece(4229);var filter=wall.GetComponent<MeshFilter>();var renderer=wall.GetComponent<MeshRenderer>();
            var mesh=DoorOpening(filter,frame,-45.4f,-42.2f,-6.8f);
            var portal=new GameObject("Curved corridor wall with basement opening");portal.transform.SetParent(finish,false);
            portal.AddComponent<MeshFilter>().sharedMesh=mesh;portal.AddComponent<MeshRenderer>().sharedMaterials=renderer.sharedMaterials;
            portal.AddComponent<MeshCollider>().sharedMesh=mesh;portal.isStatic=true;
            renderer.enabled=false;foreach(var c in wall.GetComponents<Collider>())c.enabled=false;
            Block("Flush basement to lounge threshold",new Vector3(-43.8f,-9.94f,25.6f),new Vector3(3.2f,.16f,3),stone,true);
            Block("Basement entrance canopy",new Vector3(-43.8f,-6.53f,27.12f),new Vector3(3.5f,.52f,.16f),graphite);
            Block("Entrance warm light line",new Vector3(-43.8f,-6.80f,27.23f),new Vector3(3.3f,.035f,.035f),amber);
            Sign("Basement entrance lettering",new Vector3(-43.8f,-6.50f,27.215f),0,"AFTER HOURS",2.8f,.24f,new Color(1,.84f,.55f));
            Sign("Club exit direction",new Vector3(-43.8f,-6.5f,27.025f),180,"MANSION  /  STAIRS",2.55f,.22f,new Color(.55f,1,.86f));
            // Drapes are fabric; keep their appearance while preventing invisible triangle snags.
            int drapes=0;
            foreach(var f in pieces.GetComponentsInChildren<MeshFilter>().Where(f=>f.sharedMesh&&f.sharedMesh.name.Contains("Curtain")))
            {
                foreach(var c in f.GetComponents<Collider>()) {c.enabled=false;drapes++;}
                if(f.sharedMesh.name.Contains("Curtain_Closed"))
                {
                    var edge=f.sharedMesh.bounds.min;var before=f.transform.TransformPoint(edge);
                    var scale=f.transform.localScale;scale.x=Mathf.Sign(scale.x)*.18f;f.transform.localScale=scale;
                    f.transform.position+=before-f.transform.TransformPoint(edge);
                }
            }
            changes.Add($"Opened a physical 3.2 m basement doorway, flush threshold, widened stair columns and softened {drapes} fabric colliders");
        }

        static void Sign(string name,Vector3 at,float yaw,string text,float width,float height,Color colour)
        {
            var g=C.Group(finish,name,at,yaw);C.Text(g,text,Vector3.zero,width,height,colour);
        }

        static void Stage()
        {
            // Retire the source seating cluster inside the new working DJ area. Keeping it here
            // traps the space behind the console even when its front looks clear.
            foreach(int id in new[]{4164,4175,4186,4194,4195})Piece(id).gameObject.SetActive(false);
            // All new ceiling work has at least 3.8 m of floor clearance.
            foreach(float z in new[]{8.6f,15.8f})
            {
                Block("Suspended dance halo graphite",new Vector3(-91.4f,-6.63f,z),new Vector3(12.4f,.11f,.12f),graphite);
                Block("Suspended dance halo violet",new Vector3(-91.4f,-6.70f,z),new Vector3(12.25f,.035f,.065f),violet);
                Block("Dance floor inset edge",new Vector3(-91.4f,-10.975f,z),new Vector3(12.4f,.014f,.025f),violet);
            }
            foreach(float x in new[]{-97.6f,-85.2f})
            {
                Block("Suspended halo end",new Vector3(x,-6.63f,12.2f),new Vector3(.12f,.11f,7.2f),graphite);
                Block("Suspended halo end diffuser",new Vector3(x,-6.7f,12.2f),new Vector3(.065f,.035f,7.2f),violet);
                Block("Dance floor inset edge",new Vector3(x,-10.975f,12.2f),new Vector3(.025f,.014f,7.2f),violet);
                foreach(float z in new[]{8.6f,15.8f})Block("Halo suspension rod",new Vector3(x,-6.05f,z),new Vector3(.016f,1.1f,.016f),bronze);
            }
            Block("DJ console base",new Vector3(-106.3f,-9.44f,12.1f),new Vector3(.8f,1.02f,2.1f),graphite,true);
            Block("DJ console stone top",new Vector3(-106.3f,-8.89f,12.1f),new Vector3(1f,.08f,2.25f),stone);
            Block("DJ console teal line",new Vector3(-105.88f,-9.00f,12.1f),new Vector3(.025f,.04f,2f),teal);
            Block("DJ backdrop",new Vector3(-108.28f,-7.2f,12.1f),new Vector3(.08f,1.95f,7.3f),graphite);
            for(int i=0;i<17;i++)
            {
                float h=.35f+Mathf.Sin(i*.82f)*.2f+(i%3)*.17f;
                Block("Backlit soundwave bar",new Vector3(-108.21f,-7.68f+h*.5f,8.75f+i*.42f),new Vector3(.025f,h,.055f),i%4==0?teal:violet);
            }
            Sign("Stage venue lettering",new Vector3(-108.18f,-6.72f,12.1f),90,"AFTER HOURS",6.4f,.55f,new Color(.72f,.53f,1));
            // Decks, mixer and recessed screen stay on the console, outside all circulation lanes.
            for(int i=0;i<2;i++)
            {
                float z=11.50f+i*1.2f;
                Block("DJ deck",new Vector3(-106.3f,-8.815f,z),new Vector3(.62f,.07f,.6f),graphite);
                for(int k=0;k<7;k++)Block("Deck meter",new Vector3(-106.0f,-8.775f,z-.21f+k*.07f),new Vector3(.025f,.012f,.04f),k%2==0?teal:amber);
            }
            Block("DJ mixer",new Vector3(-106.3f,-8.815f,12.1f),new Vector3(.52f,.07f,.4f),bronze);
            changes.Add("DJ stage, backlit soundwave feature, suspended violet halo and flush dance-floor edge lighting");
        }

        static void Bar()
        {
            // A small drinks counter inside the existing columns; the lounge floor and main doors stay clear.
            Block("Lounge drinks counter body",new Vector3(-63.6f,-9.43f,8.35f),new Vector3(2.3f,1.04f,.68f),graphite,true);
            Block("Lounge drinks counter top",new Vector3(-63.6f,-8.87f,8.35f),new Vector3(2.45f,.08f,.8f),stone);
            Block("Lounge drinks counter light",new Vector3(-63.6f,-9.06f,8.71f),new Vector3(2.2f,.035f,.025f),amber);
            for(int i=0;i<5;i++)
            {
                Block("Bottle body",new Vector3(-64.3f+i*.32f,-8.66f,8.2f),new Vector3(.09f,.28f,.09f),i%2==0?bronze:teal);
                Block("Bottle neck",new Vector3(-64.3f+i*.32f,-8.48f,8.2f),new Vector3(.04f,.09f,.04f),graphite);
            }
            Sign("Lounge drinks lettering",new Vector3(-63.6f,-7.6f,7.64f),0,"THE LOUNGE",2.5f,.3f,new Color(1,.82f,.53f));
            changes.Add("Compact stone-topped lounge bar within the existing column bay");
        }

        static void Lighting()
        {
            foreach(var l in club.Find("Club lights (source frame)").GetComponentsInChildren<Light>())
            {l.intensity=3f;l.range=Mathf.Min(l.range,6);l.shadows=LightShadows.None;}
            foreach(var p in new[]{new Vector3(-43.8f,-6.1f,26.8f),new Vector3(-48,-6.0f,23.6f),new Vector3(-54,-6.0f,21.5f),new Vector3(-62.5f,-6,22.5f)})
                K.Light(finish,"Warm entrance downlight",p,new Color(1,.78f,.5f),100,8,LightType.Spot,false,112);
            foreach(float x in new[]{-87.5f,-94.8f})
                K.Light(finish,"Dance floor soft violet",new Vector3(x,-6.8f,12.2f),new Color(.6f,.57f,1),140,9,LightType.Spot,false,115);
            K.Light(finish,"DJ soft teal",new Vector3(-104.8f,-6.7f,12.1f),new Color(.3f,.8f,.85f),100,8,LightType.Spot,false,115);
            foreach(var p in new[]{new Vector3(-81,-7.25f,-6),new Vector3(-81,-7.25f,30),new Vector3(-94,-7.9f,1.3f),new Vector3(-94,-7.9f,23),new Vector3(-73,-7.15f,12),new Vector3(-63.7f,-7.0f,12)})
                K.Light(finish,"Lounge warm downlight",p,new Color(1,.73f,.45f),75,7,LightType.Spot,false,110);
            foreach(var p in new[]{new Vector3(-43.8f,-7.1f,26.5f),new Vector3(-52,-7.3f,22.5f),new Vector3(-63.5f,-7.5f,10.8f),
                new Vector3(-81,-8,-5),new Vector3(-81,-8,30),new Vector3(-94,-8.5f,1),new Vector3(-94,-8.5f,23)})
                K.Light(finish,"Soft warm wall and seating fill",p,new Color(1,.78f,.58f),10,6.5f);
            K.Light(finish,"DJ console face fill",new Vector3(-104.3f,-7.7f,12.1f),new Color(.45f,.82f,1),12,6.5f);
            K.Light(finish,"Dance floor edge fill",new Vector3(-91.5f,-8.1f,12.2f),new Color(.64f,.53f,1),8,10);
            foreach(var l in finish.GetComponentsInChildren<Light>())l.renderMode=LightRenderMode.ForcePixel;
            // Direction markers above floor level at the curved corridor's two ends.
            Sign("Return to mansion",new Vector3(-58.2f,-6.5f,22.1f),270,"MANSION  >",1.65f,.2f,new Color(.55f,1,.86f));
            changes.Add("13 downlights and 9 soft fills separate warm circulation, violet dance floor and teal DJ stage");
        }

        struct Vertex
        {
            public Vector3 p,n;public Vector2 uv;
            public static Vertex Mix(Vertex a,Vertex b,float t)=>new Vertex{p=Vector3.LerpUnclamped(a.p,b.p,t),n=Vector3.LerpUnclamped(a.n,b.n,t).normalized,uv=Vector2.LerpUnclamped(a.uv,b.uv,t)};
        }
        static List<Vertex> Half(List<Vertex> polygon,Func<Vertex,float> distance,bool inside)
        {
            var result=new List<Vertex>(); if(polygon.Count==0)return result;
            var prev=polygon[polygon.Count-1];float pd=distance(prev);bool pin=inside?pd>=0:pd<=0;
            foreach(var next in polygon)
            {
                float nd=distance(next);bool nin=inside?nd>=0:nd<=0;
                if(pin!=nin)result.Add(Vertex.Mix(prev,next,pd/(pd-nd)));
                if(nin)result.Add(next);prev=next;pd=nd;pin=nin;
            }
            return result;
        }
        static Mesh DoorOpening(MeshFilter filter,Transform relative,float minX,float maxX,float top)
        {
            var source=filter.sharedMesh;
            using var data=MeshUtility.AcquireReadOnlyMeshData(source);var read=data[0];
            using var pos=new NativeArray<Vector3>(read.vertexCount,Allocator.Temp);read.GetVertices(pos);
            using var normal=new NativeArray<Vector3>(read.vertexCount,Allocator.Temp);read.GetNormals(normal);
            using var uv=new NativeArray<Vector2>(read.vertexCount,Allocator.Temp);read.GetUVs(0,uv);
            var matrix=relative.worldToLocalMatrix*filter.transform.localToWorldMatrix;
            var normalMatrix=matrix.inverse.transpose;
            var vertices=new List<Vector3>();var normals=new List<Vector3>();var uvs=new List<Vector2>();
            var triangles=new List<int>[read.subMeshCount];
            void Add(List<Vertex> polygon,List<int> indices)
            {
                if(polygon.Count<3)return;int start=vertices.Count;
                foreach(var v in polygon){vertices.Add(v.p);normals.Add(v.n);uvs.Add(v.uv);}
                for(int k=1;k<polygon.Count-1;k++)indices.AddRange(new[]{start,start+k,start+k+1});
            }
            for(int sub=0;sub<read.subMeshCount;sub++)
            {
                triangles[sub]=new List<int>();var sm=read.GetSubMesh(sub);
                using var ids=new NativeArray<int>(sm.indexCount,Allocator.Temp);read.GetIndices(ids,sub);
                for(int i=0;i<ids.Length;i+=3)
                {
                    var remaining=new List<Vertex>();
                    for(int j=0;j<3;j++){int k=ids[i+j];remaining.Add(new Vertex{p=matrix.MultiplyPoint3x4(pos[k]),n=normalMatrix.MultiplyVector(normal[k]).normalized,uv=uv[k]});}
                    foreach(Func<Vertex,float> plane in new Func<Vertex,float>[] {v=>v.p.x-minX,v=>maxX-v.p.x,v=>top-v.p.y})
                    {Add(Half(remaining,plane,false),triangles[sub]);remaining=Half(remaining,plane,true);if(remaining.Count==0)break;}
                }
            }
            var mesh=new Mesh{name="Curved basement entrance",indexFormat=IndexFormat.UInt32};mesh.SetVertices(vertices);mesh.SetNormals(normals);mesh.SetUVs(0,uvs);mesh.subMeshCount=triangles.Length;
            for(int i=0;i<triangles.Length;i++)mesh.SetTriangles(triangles[i],i,false);
            mesh.RecalculateTangents();mesh.RecalculateBounds();
            string path=Art+"/Meshes/CurvedBasementEntrance.asset";var saved=AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if(saved){EditorUtility.CopySerialized(mesh,saved);Object.DestroyImmediate(mesh);EditorUtility.SetDirty(saved);return saved;}
            AssetDatabase.CreateAsset(mesh,path);return mesh;
        }
    }
}
#endif
