#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DetroitHouseBuilder;
using DetroitHouseBuilder.Editor;
using ProjectHollywood.Interaction;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;

namespace ProjectHollywood.Editor
{
    /// <summary>Saved, deterministic scenery and physical containment for the Detroit map.</summary>
    public static class DetroitWildernessBuilder
    {
        const string RootName="05 Woodland buffer and security perimeter";
        const string AssetsRoot="Assets/_Project/DetroitWilderness";
        const string Evidence="../Porting/DetroitNeighborhood/Wilderness";
        const float Fence=72f;
        static KitSpawner kit;
        static MaterialLibrary library;
        static System.Random random;
        static Material steel,cement,rockMaterial,yellow;
        static int grassCount,trees,shrubs,rocks;
        static float groundingError;

        [MenuItem("ProjectHollywood/Detroit/Add Woodland and Security Fence")]
        public static void ApplyAndValidate()
        {
            if(!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())return;
            var scene=EditorSceneManager.OpenScene(DetroitNeighborhoodBuilder.ScenePath,OpenSceneMode.Single);
            AddToOpenScene();AssetDatabase.SaveAssets();EditorSceneManager.SaveScene(scene);
            DetroitNeighborhoodBuilder.Validate();ValidatePerimeter();Capture();
            Debug.Log("[DetroitWilderness] Saved woodland, containment checks and renders complete.");
        }

        public static void AddToOpenScene()
        {
            if(UnityEngine.SceneManagement.SceneManager.GetActiveScene().path!=DetroitNeighborhoodBuilder.ScenePath && GameObject.Find("02 Modular Detroit lots")==null)
                throw new InvalidOperationException("Open the Detroit neighborhood first.");
            KitCatalogBuilder.EnsureFolder(AssetsRoot);Directory.CreateDirectory(Evidence);
            var existing=GameObject.Find(RootName);if(existing!=null)UnityEngine.Object.DestroyImmediate(existing);
            var infra=GameObject.Find("01 Street and perimeter").transform;
            foreach(Transform c in infra.Cast<Transform>().ToArray())
                if(c.name=="Perimeter north south"||c.name=="Perimeter east west")UnityEngine.Object.DestroyImmediate(c.gameObject);
            var root=Group(null,RootName);
            random=new System.Random(462901);trees=shrubs=rocks=grassCount=0;groundingError=0;
            var catalog=AssetDatabase.LoadAssetAtPath<KitCatalog>(KitCatalogBuilder.CatalogPath);
            library=AssetDatabase.LoadAssetAtPath<MaterialLibrary>(MaterialLibraryBuilder.LibraryPath);
            if(catalog==null||library==null)throw new InvalidOperationException("Detroit kit data missing.");
            var palette=new MaterialPalette();palette.Set("R_FenceMetal","Metal_Galvanized",0);palette.Set("R_ChainLink","ChainLink_Galv",0);
            kit=new KitSpawner(catalog,new MaterialResolver(library,palette,catalog));
            steel=Material("Steel",new Color(.22f,.27f,.26f),.35f);
            cement=Material("Footing",new Color(.28f,.29f,.26f),.12f);
            rockMaterial=Material("MossyStone",new Color(.28f,.30f,.24f),.06f);
            yellow=Material("WarningYellow",new Color(.8f,.55f,.09f),.15f);
            Terrain(root);
            Perimeter(Group(root,"Security fence — continuous collision"));
            Vegetation(root);
            ForestGrass(root);
            TrailMarkers(root);
            Atmosphere();
            if(kit.Missing.Count>0)throw new InvalidOperationException("Missing woodland kit pieces: "+string.Join(",",kit.Missing));
            File.WriteAllText(Evidence+"/generation.json",JsonUtility.ToJson(new GenerationReport{seed=462901,trees=trees,shrubs=shrubs,rocks=rocks,grassClumps=grassCount,maxGroundingError=groundingError,fenceSize=Fence*2,fenceHeight=6.6f},true));
            Debug.Log($"[DetroitWilderness] {trees} trees, {shrubs} shrubs, {rocks} rock/log cover, {grassCount} batched grass clumps.");
        }

        [Serializable] class GenerationReport {public int seed,trees,shrubs,rocks,grassClumps;public float maxGroundingError,fenceSize,fenceHeight;}
        static Transform Group(Transform parent,string name){var t=new GameObject(name).transform;t.SetParent(parent,false);return t;}
        static float Rand(float a,float b)=>(float)(a+random.NextDouble()*(b-a));
        static float Radius(float x,float z)=>Mathf.Max(Mathf.Abs(x),Mathf.Abs(z));
        static float TrailDistance(float x,float z)
        {
            // Round the loop corners and meander gently while retaining the tested access spokes.
            var q=new Vector2(Mathf.Abs(x)-52,Mathf.Abs(z)-52);
            float rounded=new Vector2(Mathf.Max(q.x,0),Mathf.Max(q.y,0)).magnitude+Mathf.Min(Mathf.Max(q.x,q.y),0)-6;
            float ring=Mathf.Abs(rounded+Mathf.Sin(x*.16f+z*.13f)*.7f);
            float spoke=Mathf.Min(Mathf.Abs(x),Mathf.Abs(z));
            return Mathf.Min(ring,spoke);
        }
        static float Height(float x,float z)
        {
            float x0=Mathf.Floor(x/2)*2,z0=Mathf.Floor(z/2)*2,u=(x-x0)/2,v=(z-z0)/2;
            float a=RawHeight(x0,z0),b=RawHeight(x0+2,z0),c=RawHeight(x0,z0+2),d=RawHeight(x0+2,z0+2);
            return u+v<=1 ? a+(b-a)*u+(c-a)*v : d+(c-d)*(1-u)+(b-d)*(1-v);
        }
        static float RawHeight(float x,float z)
        {
            // Level the small recreation pad where the neighborhood meets the woodland.
            if(x>=20 && x<=34 && z>=-51 && z<=-44)return -.035f;
            float r=Radius(x,z);
            float n=Mathf.PerlinNoise(x*.038f+17,z*.038f+41);
            if(r<72)
                return -.035f+Mathf.SmoothStep(0,1,(r-49)/5)*Mathf.SmoothStep(0,1,(68-r)/5)
                    *Mathf.SmoothStep(0,1,(TrailDistance(x,z)-1.2f)/2.5f)*(.3f+n*1.6f);
            return -.035f+Mathf.SmoothStep(0,1,(r-76)/20)*(2+n*7);
        }
        static Material Material(string label,Color color,float smoothness)
        {
            string path=AssetsRoot+"/"+label+".mat";var m=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(m==null){m=new Material(Shader.Find("Universal Render Pipeline/Lit"));AssetDatabase.CreateAsset(m,path);}
            m.color=color;m.SetFloat("_Smoothness",smoothness);m.enableInstancing=true;EditorUtility.SetDirty(m);return m;
        }
        static Mesh SaveMesh(Mesh mesh,string name)
        {
            string path=AssetsRoot+"/"+name+".asset";var old=AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if(old==null){mesh.name=name;AssetDatabase.CreateAsset(mesh,path);return mesh;}
            EditorUtility.CopySerialized(mesh,old);old.name=name;EditorUtility.SetDirty(old);UnityEngine.Object.DestroyImmediate(mesh);return old;
        }
        static GameObject Box(Transform parent,string name,Vector3 pos,Vector3 scale,Material mat,bool collision=true)
        {
            var go=ProjectSetup.CreateStaticBox(parent,name,pos,scale,mat);go.isStatic=true;
            if(!collision)UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());return go;
        }

        static void Terrain(Transform root)
        {
            const int cells=120;const float spacing=2;const float half=120;
            var vertices=new Vector3[(cells+1)*(cells+1)];var uv=new Vector2[vertices.Length];
            var green=new List<int>();var dirt=new List<int>();
            for(int z=0;z<=cells;z++)for(int x=0;x<=cells;x++)
            {
                int i=z*(cells+1)+x;float px=x*spacing-half,pz=z*spacing-half;
                vertices[i]=new Vector3(px,Height(px,pz),pz);uv[i]=new Vector2(px/4,pz/4);
            }
            for(int z=0;z<cells;z++)for(int x=0;x<cells;x++)
            {
                float px=(x+.5f)*spacing-half,pz=(z+.5f)*spacing-half;
                if(Radius(px,pz)<49)continue;
                var list=Radius(px,pz)<71 && TrailDistance(px,pz)<1.8f?dirt:green;
                int a=z*(cells+1)+x,b=a+1,c=a+cells+1,d=c+1;
                list.AddRange(new[]{a,c,b,b,c,d});
            }
            var mesh=new Mesh{vertices=vertices,uv=uv,subMeshCount=2};mesh.SetTriangles(green,0);mesh.SetTriangles(dirt,1);mesh.RecalculateNormals();mesh.RecalculateBounds();
            var t=Group(root,"Rolling forest ground with dirt loop");var saved=SaveMesh(mesh,"WoodlandGround");
            t.gameObject.AddComponent<MeshFilter>().sharedMesh=saved;
            t.gameObject.AddComponent<MeshRenderer>().sharedMaterials=new[]{library.Get("Lawn_Patchy"),library.Get("Dirt")};
            t.gameObject.AddComponent<MeshCollider>().sharedMesh=saved;t.gameObject.isStatic=true;
        }

        static void Perimeter(Transform root)
        {
            for(int side=0;side<4;side++)
            {
                var edge=Group(root,"Fence side "+side);
                Vector3 a,b;
                if(side==0){a=new Vector3(-Fence,0,-Fence);b=new Vector3(Fence,0,-Fence);}
                else if(side==1){a=new Vector3(Fence,0,-Fence);b=new Vector3(Fence,0,Fence);}
                else if(side==2){a=new Vector3(Fence,0,Fence);b=new Vector3(-Fence,0,Fence);}
                else{a=new Vector3(-Fence,0,Fence);b=new Vector3(-Fence,0,-Fence);}
                var direction=(b-a).normalized;var inward=Vector3.Cross(direction,Vector3.up);
                var rotation=Quaternion.LookRotation(Vector3.Cross(direction,Vector3.up));
                var boundary=Group(edge,"Solid continuous boundary");boundary.position=(a+b)*.5f+Vector3.up*3.05f;boundary.rotation=rotation;
                var collider=boundary.gameObject.AddComponent<BoxCollider>();collider.size=new Vector3(144.4f,6.8f,.3f);
                var footing=Box(edge,"Concrete plinth",(a+b)*.5f+Vector3.up*.12f,new Vector3(144.3f,.34f,.45f),cement,false);footing.transform.rotation=rotation;
                for(int bay=0;bay<48;bay++)
                {
                    Vector3 center=a+direction*(bay*3+1.5f);
                    for(int tier=0;tier<3;tier++)kit.Spawn("DHB_Fence_Chain_Bay_H183",edge,center+Vector3.up*(.25f+tier*1.83f),rotation,null,null,"Chain link bay",false);
                    Vector3 post=a+direction*(bay*3);
                    var pole=Box(edge,"Tall steel post",post+Vector3.up*3.03f,new Vector3(.12f,6.15f,.12f),steel,false);
                    pole.transform.rotation=rotation;
                    Beam(edge,"Anti-climb angled arm",post+Vector3.up*6.05f,post+Vector3.up*6.6f+inward*.55f,.055f,steel);
                }
                for(int strand=0;strand<3;strand++)
                {
                    Vector3 offset=Vector3.up*(6.15f+strand*.2f)+inward*(.1f+strand*.2f);
                    Beam(edge,"Top security wire",a+offset,b+offset,.018f,steel);
                }
                // The road-end gates are visibly locked and share the continuous blocking collider.
                if(side==1||side==3)
                {
                    var center=(a+b)*.5f;
                    for(int s=-1;s<=1;s+=2)Beam(edge,"Locked gate frame",center+direction*(s*4.5f),center+direction*(s*4.5f)+Vector3.up*5.8f,.2f,steel);
                    Beam(edge,"Gate cross beam",center-direction*4.5f+Vector3.up*5.8f,center+direction*4.5f+Vector3.up*5.8f,.2f,steel);
                    var sign=Box(edge,"Locked access warning plate",center+Vector3.up*2.1f+inward*.15f,new Vector3(2,.65f,.06f),yellow,false);sign.transform.rotation=rotation;
                    for(int stripe=0;stripe<5;stripe++)
                    {
                        var bar=Box(sign.transform,"Hazard stripe",new Vector3(-.4f+stripe*.2f,0,.6f),new Vector3(.07f,.9f,.05f),steel,false);
                        bar.transform.localRotation=Quaternion.Euler(0,0,-25);
                    }
                }
            }
        }
        static void Beam(Transform root,string name,Vector3 a,Vector3 b,float thickness,Material mat)
        {
            var go=Box(root,name,(a+b)*.5f,new Vector3(thickness,(b-a).magnitude,thickness),mat,false);
            go.transform.rotation=Quaternion.FromToRotation(Vector3.up,(b-a).normalized);
        }

        static GameObject Plant(string id,Transform parent,float x,float z,float scale,bool collision)
        {
            var go=kit.Spawn(id,parent,new Vector3(x,Height(x,z),z),Quaternion.Euler(0,Rand(0,360),0),Vector3.one*scale,null,null,collision);
            Ground(go,Height(x,z));return go;
        }
        static void Ground(GameObject go,float surface)
        {
            var renderers=go.GetComponentsInChildren<Renderer>();
            if(renderers.Length==0)throw new InvalidOperationException("Vegetation has no renderer: "+go.name);
            float bottom=renderers.Min(r=>r.bounds.min.y);
            go.transform.position+=Vector3.up*(surface-bottom-.018f);
            float error=Mathf.Abs(renderers.Min(r=>r.bounds.min.y)-(surface-.018f));groundingError=Mathf.Max(groundingError,error);
        }

        static void Vegetation(Transform root)
        {
            var inner=Group(root,"Playable woods — trunk collision and cover");
            var outer=Group(root,"Distant woodland beyond the fence");
            var occupied=new List<Vector2>();
            for(int attempt=0;attempt<8000 && trees<370;attempt++)
            {
                bool outside=trees>=130;float x=Rand(-111,111),z=Rand(-111,111),r=Radius(x,z);
                if(outside ? r<80||r>111 : r<51||r>65.5f)continue;
                if(!outside && TrailDistance(x,z)<3.4f)continue;
                if(occupied.Any(p=>(p-new Vector2(x,z)).sqrMagnitude<(outside?16:15)))continue;
                if(random.NextDouble()>Mathf.Lerp(.4f,1,Mathf.PerlinNoise(x*.07f+5,z*.07f+8)))continue;
                string id=trees%4==0?"DHB_Tree_Street_Maple":trees%4==1?"DHB_Tree_Spruce":trees%4==2?"DHB_Tree_Street_Locust":"DHB_Tree_Volunteer";
                Plant(id,outside?outer:inner,x,z,Rand(.8f,1.35f),!outside);occupied.Add(new Vector2(x,z));trees++;
            }
            for(int attempt=0;attempt<3500 && shrubs<200;attempt++)
            {
                float x=Rand(-68,68),z=Rand(-68,68);
                if(Radius(x,z)<50.3f||TrailDistance(x,z)<2.1f)continue;
                Plant(shrubs%3==0?"DHB_Shrub_Juniper":shrubs%3==1?"DHB_Shrub_Overgrown":"DHB_Shrub_Yew_M",inner,x,z,Rand(.55f,1.05f),false);shrubs++;
            }
            var mesh=RockMesh();
            for(int attempt=0;attempt<2000 && rocks<42;attempt++)
            {
                float x=Rand(-66,66),z=Rand(-66,66),path=TrailDistance(x,z);
                if(Radius(x,z)<51 || path<2.4f || path>5.5f)continue;
                var go=Group(inner,"Mossy boulder cover").gameObject;go.transform.position=new Vector3(x,Height(x,z),z);
                go.transform.rotation=Quaternion.Euler(Rand(-12,12),Rand(0,360),Rand(-9,9));go.transform.localScale=new Vector3(Rand(1.2f,2.8f),Rand(.7f,1.5f),Rand(1.2f,2.5f));
                go.AddComponent<MeshFilter>().sharedMesh=mesh;go.AddComponent<MeshRenderer>().sharedMaterial=rockMaterial;go.AddComponent<MeshCollider>().sharedMesh=mesh;
                Ground(go,Height(x,z));go.transform.position-=Vector3.up*.18f;go.isStatic=true;rocks++;
            }
        }
        static Mesh RockMesh()
        {
            var sphere=GameObject.CreatePrimitive(PrimitiveType.Sphere);var mesh=UnityEngine.Object.Instantiate(sphere.GetComponent<MeshFilter>().sharedMesh);UnityEngine.Object.DestroyImmediate(sphere);
            var v=mesh.vertices;
            for(int i=0;i<v.Length;i++)v[i]*=.8f+.35f*Mathf.PerlinNoise(v[i].x*4+v[i].y*2+5,v[i].z*5+13);
            mesh.vertices=v;mesh.RecalculateNormals();mesh.RecalculateBounds();return SaveMesh(mesh,"SharedBoulder");
        }

        class GrassBatch { public Material material;public readonly List<CombineInstance> instances=new List<CombineInstance>(); }
        static void ForestGrass(Transform root)
        {
            var layer=Group(root,"Forest floor — batched grass without collision");
            var prototypes=new[]{"DHB_Grass_Clump_A","DHB_Grass_Clump_B","DHB_Weeds_A"}.Select(id=>kit.Spawn(id,null,Vector3.zero,Quaternion.identity,null,null,null,false)).ToArray();
            var batches=new Dictionary<string,GrassBatch>();
            try
            {
                for(float z=-69;z<69;z+=.64f)for(float x=-69;x<69;x+=.64f)
                {
                    float px=x+Rand(-.25f,.25f),pz=z+Rand(-.25f,.25f),r=Radius(px,pz),path=TrailDistance(px,pz);
                    if(r<49.8f||r>68.5f||path<1.9f)continue;
                    if(px>21.3f && px<32.7f && pz>-50.5f && pz<-44.3f)continue;
                    if(Mathf.Abs(Height(px+.4f,pz)-Height(px-.4f,pz))>.45f || Mathf.Abs(Height(px,pz+.4f)-Height(px,pz-.4f))>.45f)continue;
                    float fade=Mathf.Clamp01((path-1.9f)/1.5f)*Mathf.Clamp01((r-49.8f)/2)*Mathf.Clamp01((68.5f-r)/2);
                    float density=Mathf.Lerp(.6f,1,Mathf.PerlinNoise(px*.13f+1,pz*.13f+5));
                    if(random.NextDouble()>fade*density)continue;
                    int variant=random.NextDouble()<.1?2:random.Next(2);var proto=prototypes[variant];
                    proto.transform.SetPositionAndRotation(new Vector3(px,Height(px,pz),pz),Quaternion.Euler(0,Rand(0,360),0));
                    proto.transform.localScale=Vector3.one*(variant==2?Rand(.6f,.95f):Rand(1.45f,1.9f));
                    Ground(proto,Height(px,pz));
                    foreach(var filter in proto.GetComponentsInChildren<MeshFilter>())
                    {
                        if(filter.name.StartsWith("LOD") && filter.name!="LOD0")continue;
                        var materials=filter.GetComponent<MeshRenderer>().sharedMaterials;
                        for(int sub=0;sub<filter.sharedMesh.subMeshCount;sub++)
                        {
                            var mat=materials[sub];string key=$"{Mathf.FloorToInt(px/12)}_{Mathf.FloorToInt(pz/12)}_{mat.name}";
                            if(!batches.TryGetValue(key,out var batch)){batch=new GrassBatch{material=mat};batches.Add(key,batch);}
                            batch.instances.Add(new CombineInstance{mesh=filter.sharedMesh,subMeshIndex=sub,transform=filter.transform.localToWorldMatrix});
                        }
                    }
                    grassCount++;
                }
                foreach(var pair in batches)
                {
                    var combined=new Mesh{indexFormat=IndexFormat.UInt32};combined.CombineMeshes(pair.Value.instances.ToArray(),true,true);combined.RecalculateBounds();
                    var go=Group(layer,"Grass patch "+pair.Key).gameObject;
                    go.AddComponent<MeshFilter>().sharedMesh=SaveMesh(combined,"Grass_"+pair.Key);
                    var renderer=go.AddComponent<MeshRenderer>();renderer.sharedMaterial=pair.Value.material;renderer.shadowCastingMode=ShadowCastingMode.Off;go.isStatic=true;
                }
            }
            finally{foreach(var proto in prototypes)UnityEngine.Object.DestroyImmediate(proto);}
        }

        static void TrailMarkers(Transform root)
        {
            var checkpoints=Group(root,"Woodland traversal checkpoints");
            for(int side=0;side<4;side++)for(int s=-48;s<=48;s+=12)
            {
                Vector3 p=side==0?new Vector3(s,0,58):side==1?new Vector3(58,0,s):side==2?new Vector3(s,0,-58):new Vector3(-58,0,s);
                p.y=Height(p.x,p.z)+.09f;Group(checkpoints,"Trail "+side+" "+s).position=p;
            }
            for(int i=0;i<4;i++)
            {
                var angle=i*Mathf.PI*.5f;var p=new Vector3(Mathf.Cos(angle)*49,0,Mathf.Sin(angle)*49);
                // Small weathered trail posts identify the transitions without blocking the paths.
                var off=i%2==0?Vector3.forward*2.8f:Vector3.right*2.8f;
                Box(root,"Trail waymarker",p+off+Vector3.up*.65f,new Vector3(.15f,1.3f,.15f),library.Get("Wood_Weathered"));
                Box(root,"Trail blaze",p+off+Vector3.up*1.1f,new Vector3(.17f,.14f,.17f),yellow,false);
            }
        }
        static void Atmosphere()
        {
            DetroitHorrorPresentation.ApplyNightLighting();
        }

        public static void ValidatePerimeter()
        {
            EditorSceneManager.OpenScene(DetroitNeighborhoodBuilder.ScenePath,OpenSceneMode.Single);Physics.SyncTransforms();
            var fence=GameObject.Find(RootName).transform.Find("Security fence — continuous collision");
            var lines=new List<string>();int failed=0;
            void Check(bool pass,string name){lines.Add((pass?"PASS ":"FAIL ")+name);if(!pass)failed++;}
            Check(fence.GetComponentsInChildren<VaultObstacle>().Length==0,"Fence has no vault interaction");
            for(int side=0;side<4;side++)for(float s=-72;s<=72;s+=1.5f)foreach(float y in new[]{.1f,1.3f,3.2f,5.8f})
            {
                Vector3 normal=side==0?Vector3.forward:side==1?Vector3.right:side==2?Vector3.back:Vector3.left;
                Vector3 tangent=new Vector3(normal.z,0,normal.x);Vector3 p=normal*Fence+tangent*s+Vector3.up*y;
                bool blocked=Physics.RaycastAll(p-normal*1.5f,normal,3,~0,QueryTriggerInteraction.Ignore).Any(h=>h.transform.IsChildOf(fence));
                Check(blocked,$"Fence side {side} seam {s:F1} height {y:F1}");
            }
            var capsule=new GameObject("Temporary maximum-jump boundary test");var cc=capsule.AddComponent<CharacterController>();
            cc.height=1.8f;cc.radius=.38f;cc.center=Vector3.up*.9f;cc.stepOffset=.4f;cc.skinWidth=.08f;
            try
            {
                for(int side=0;side<4;side++)for(int s=-69;s<=69;s+=6)
                {
                    Vector3 normal=side==0?Vector3.forward:side==1?Vector3.right:side==2?Vector3.back:Vector3.left;
                    Vector3 tangent=new Vector3(normal.z,0,normal.x);Vector3 start=normal*(Fence-1.2f)+tangent*s;
                    start.y=Height(start.x,start.z)+.08f;cc.enabled=false;capsule.transform.position=start;cc.enabled=true;Physics.SyncTransforms();
                    float velocity=Mathf.Sqrt(2*22*1.25f);bool escaped=false;
                    for(int frame=0;frame<100;frame++){velocity-=22*.02f;cc.Move(normal*.12f+Vector3.up*(velocity*.02f));if(Vector3.Dot(capsule.transform.position,normal)>Fence)escaped=true;}
                    Check(!escaped,$"Maximum jump sprint blocked side {side} at {s}");
                }
                foreach(int x in new[]{-1,1})foreach(int z in new[]{-1,1})
                {
                    var normal=new Vector3(x,0,z).normalized;cc.enabled=false;capsule.transform.position=new Vector3(x*70.8f,.08f,z*70.8f);cc.enabled=true;Physics.SyncTransforms();
                    float velocity=Mathf.Sqrt(2*22*1.25f);bool escaped=false;
                    for(int frame=0;frame<100;frame++){velocity-=22*.02f;cc.Move(normal*.12f+Vector3.up*(velocity*.02f));if(Mathf.Abs(capsule.transform.position.x)>Fence||Mathf.Abs(capsule.transform.position.z)>Fence)escaped=true;}
                    Check(!escaped,$"Corner maximum jump blocked {x},{z}");
                }
            }
            finally{UnityEngine.Object.DestroyImmediate(capsule);}
            var grass=GameObject.Find("Forest floor — batched grass without collision");
            Check(grass.GetComponentsInChildren<Collider>().Length==0,"Grass does not block movement");
            ValidatePaths(Check);
            Check(UnityEngine.Object.FindObjectsByType<MeshFilter>().All(m=>m.sharedMesh!=null),"Saved meshes survive reload");
            Check(UnityEngine.Object.FindObjectsByType<MeshRenderer>().All(r=>r.sharedMaterials.All(m=>m!=null && m.shader!=null && !m.shader.name.Contains("InternalError"))),"Saved materials resolve");
            lines.Add("Failures: "+failed);Directory.CreateDirectory(Evidence);File.WriteAllLines(Evidence+"/containment_validation.txt",lines);
            if(failed>0)throw new InvalidOperationException("Woodland/fence validation failed: "+string.Join(";",lines.Where(l=>l.StartsWith("FAIL"))));
            Debug.Log($"[DetroitWilderness] All {lines.Count-1} containment/traversal checks PASS.");
        }
        static void ValidatePaths(Action<bool,string> check)
        {
            var doors=UnityEngine.Object.FindObjectsByType<DoorInteractable>();var disabled=new List<Collider>();
            foreach(var d in doors)foreach(var c in d.GetComponentsInChildren<Collider>())if(c.enabled){c.enabled=false;disabled.Add(c);}Physics.SyncTransforms();
            var sources=new List<NavMeshBuildSource>();var bounds=new Bounds(Vector3.zero,new Vector3(160,45,160));
            NavMeshBuilder.CollectSources(bounds,~0,NavMeshCollectGeometry.PhysicsColliders,0,new List<NavMeshBuildMarkup>(),sources);
            sources.RemoveAll(s=>s.component is Collider c && (!c.enabled||c.isTrigger));
            var settings=NavMesh.GetSettingsByID(0);settings.agentRadius=.38f;settings.agentHeight=1.8f;settings.agentClimb=.4f;settings.overrideVoxelSize=true;settings.voxelSize=.1f;
            var data=NavMeshBuilder.BuildNavMeshData(settings,sources,bounds,Vector3.zero,Quaternion.identity);var handle=NavMesh.AddNavMeshData(data);
            try
            {
                bool originOk=NavMesh.SamplePosition(new Vector3(0,.1f,0),out var origin,1,NavMesh.AllAreas);check(originOk,"Street navigation origin");
                foreach(Transform marker in GameObject.Find("Woodland traversal checkpoints").transform)
                {
                    var path=new NavMeshPath();bool found=NavMesh.SamplePosition(marker.position,out var end,.6f,NavMesh.AllAreas);
                    check(found && NavMesh.CalculatePath(origin.position,end.position,NavMesh.AllAreas,path)&&path.status==NavMeshPathStatus.PathComplete,"Street connects to "+marker.name);
                }
                foreach(var p in new[]{new Vector3(76,0,0),new Vector3(-76,0,0),new Vector3(0,0,76),new Vector3(0,0,-76)})
                {
                    var path=new NavMeshPath();bool found=NavMesh.SamplePosition(p,out var end,1,NavMesh.AllAreas);
                    bool complete=found&&NavMesh.CalculatePath(origin.position,end.position,NavMesh.AllAreas,path)&&path.status==NavMeshPathStatus.PathComplete;
                    check(found&&!complete,"No walkable escape to "+p);
                }
            }
            finally{handle.Remove();UnityEngine.Object.DestroyImmediate(data);foreach(var c in disabled)c.enabled=true;}
        }

        public static void Capture()
        {
            EditorSceneManager.OpenScene(DetroitNeighborhoodBuilder.ScenePath,OpenSceneMode.Single);Directory.CreateDirectory(Evidence);
            Shot("01_WoodlandOverview",new Vector3(-80,140,-95),new Vector3(0,0,0),53);
            Shot("02_ForestTrail",new Vector3(-2,1.8f,54),new Vector3(18,2,59));
            Shot("03_GrassAndRockEdge",new Vector3(54,1.5f,50),new Vector3(61,1,56));
            Shot("04_SecurityFence",new Vector3(64,1.8f,-8),new Vector3(72,3,16));
            Shot("05_PolishedStreet",new Vector3(-37,1.8f,-2),new Vector3(16,2,9));
        }
        static void Shot(string name,Vector3 pos,Vector3 target,float fieldOfView=67)
        {
            var cam=Camera.main;cam.transform.position=pos;cam.transform.LookAt(target);cam.fieldOfView=fieldOfView;cam.farClipPlane=350;
            var rt=new RenderTexture(1600,900,24);var old=RenderTexture.active;cam.targetTexture=rt;
            for(int i=0;i<3;i++)RenderPipeline.SubmitRenderRequest(cam,new RenderPipeline.StandardRequest{destination=rt});
            RenderTexture.active=rt;var tex=new Texture2D(1600,900,TextureFormat.RGB24,false);tex.ReadPixels(new Rect(0,0,1600,900),0,0);tex.Apply();File.WriteAllBytes(Evidence+"/"+name+".png",tex.EncodeToPNG());
            cam.targetTexture=null;RenderTexture.active=old;rt.Release();UnityEngine.Object.DestroyImmediate(rt);UnityEngine.Object.DestroyImmediate(tex);
        }
    }
}
#endif
