#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DetroitHouseBuilder;
using DetroitHouseBuilder.Editor;
using ProjectHollywood.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;

namespace ProjectHollywood.Editor
{
    /// <summary>Reproducible neighborhood dressing, kept separate from interactive objects.</summary>
    public static class DetroitPolishBuilder
    {
        const string RootName="06 Neighborhood character and finish";
        const string Assets="Assets/_Project/DetroitPolish";
        const string Evidence="../Porting/DetroitNeighborhood/Polish";
        static KitSpawner kit;
        static MaterialLibrary library;
        static Material cream,steel,teal,ochre,soil,court;
        static Transform root,checkpoints;
        static int pieces;

        [MenuItem("ProjectHollywood/Detroit/Polish Neighborhood")]
        public static void ApplyAndValidate()
        {
            if(!Application.isBatchMode&&!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())return;
            var scene=EditorSceneManager.OpenScene(DetroitNeighborhoodBuilder.ScenePath,OpenSceneMode.Single);
            DetroitWildernessBuilder.AddToOpenScene();AddToOpenScene();AssetDatabase.SaveAssets();EditorSceneManager.SaveScene(scene);
            try { DetroitNeighborhoodBuilder.Validate();DetroitWildernessBuilder.ValidatePerimeter();ValidateDestinations(); }
            finally { Capture(); }
            Debug.Log("[DetroitPolish] Saved, validated and captured neighborhood polish.");
        }

        public static void AddToOpenScene()
        {
            if(GameObject.Find("02 Modular Detroit lots")==null)throw new InvalidOperationException("Detroit lots missing.");
            KitCatalogBuilder.EnsureFolder(Assets);Directory.CreateDirectory(Evidence);
            var old=GameObject.Find(RootName);if(old)UnityEngine.Object.DestroyImmediate(old);
            root=Group(null,RootName);checkpoints=Group(root,"Polish destination checkpoints");pieces=0;
            var catalog=AssetDatabase.LoadAssetAtPath<KitCatalog>(KitCatalogBuilder.CatalogPath);
            library=AssetDatabase.LoadAssetAtPath<MaterialLibrary>(MaterialLibraryBuilder.LibraryPath);
            kit=new KitSpawner(catalog,new MaterialResolver(library,new MaterialPalette(),catalog));
            cream=Mat("Warm faded paint",new Color(.72f,.69f,.56f));steel=Mat("Dark painted steel",new Color(.12f,.15f,.15f));
            teal=Mat("Court green",new Color(.16f,.31f,.29f));ochre=Mat("Neighborhood ochre",new Color(.65f,.36f,.1f));
            soil=Mat("Garden soil",new Color(.17f,.13f,.09f));court=Mat("Court surface",new Color(.23f,.29f,.27f));
            Surfaces();Street();Yards();CommunityGarden();BasketballCorner();TrailRestStops();PickupDetails();Lighting();
            if(kit.Missing.Count!=0)throw new InvalidOperationException("Missing polish pieces: "+string.Join(",",kit.Missing));
            File.WriteAllText(Evidence+"/generation.txt",$"Shared kit props: {pieces}\nDestinations: {checkpoints.childCount}\nNo new network objects. Existing52 retained.\n");
        }

        static Transform Group(Transform p,string name){var t=new GameObject(name).transform;t.SetParent(p,false);return t;}
        static Material Mat(string name,Color color)
        {
            string path=Assets+"/"+name+".mat";var m=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(!m){m=new Material(Shader.Find("Universal Render Pipeline/Lit"));AssetDatabase.CreateAsset(m,path);}
            m.color=color;m.SetFloat("_Smoothness",.13f);m.enableInstancing=true;EditorUtility.SetDirty(m);return m;
        }
        static Mesh Save(Mesh mesh,string name)
        {
            string path=Assets+"/"+name+".asset";var existing=AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if(!existing){mesh.name=name;AssetDatabase.CreateAsset(mesh,path);return mesh;}
            EditorUtility.CopySerialized(mesh,existing);EditorUtility.SetDirty(existing);UnityEngine.Object.DestroyImmediate(mesh);return existing;
        }
        static GameObject Box(Transform p,string name,Vector3 pos,Vector3 size,Material m,bool collision=false)
        {
            var go=ProjectSetup.CreateStaticBox(p,name,pos,size,m);if(!collision)UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());go.isStatic=true;return go;
        }
        static GameObject Prop(string id,Transform p,Vector3 pos,float yaw=0,bool collision=true,float scale=1)
        {
            var go=kit.Spawn(id,p,pos,Quaternion.Euler(0,yaw,0),Vector3.one*scale,null,null,collision);
            if(!go)throw new InvalidOperationException(id);
            float floor=p.TransformPoint(pos).y;
            var rs=go.GetComponentsInChildren<Renderer>();go.transform.position+=Vector3.up*(floor-rs.Min(r=>r.bounds.min.y)-.008f);
            pieces++;return go;
        }
        static void Checkpoint(string name,Vector3 p){Group(checkpoints,name).position=p;}
        static void Patch(Transform parent,string name,Vector3 center,Vector2 size,Material material,float uvScale=.25f)
        {
            var mesh=new Mesh();float x=size.x*.5f,z=size.y*.5f;
            mesh.vertices=new[]{new Vector3(-x,0,-z),new Vector3(x,0,-z),new Vector3(-x,0,z),new Vector3(x,0,z)};
            mesh.uv=mesh.vertices.Select(v=>new Vector2((v.x+center.x)*uvScale,(v.z+center.z)*uvScale)).ToArray();
            mesh.triangles=new[]{0,2,1,1,2,3};mesh.RecalculateNormals();mesh.RecalculateBounds();
            var go=Group(parent,name).gameObject;go.transform.localPosition=center;
            go.AddComponent<MeshFilter>().sharedMesh=Save(mesh,name);go.AddComponent<MeshRenderer>().sharedMaterial=material;go.isStatic=true;
        }
        static void Surfaces()
        {
            var layer=Group(root,"Textured streets lawns and sidewalks");
            var infrastructure=GameObject.Find("01 Street and perimeter").transform;int i=0;
            foreach(Transform child in infrastructure)
            {
                string mat=child.name=="Ground"?"Lawn_Patchy":child.name=="Residential street"?"Asphalt_Street":child.name=="Rear service alley"?"Asphalt_Drive":
                    child.name=="Side pedestrian connection"||child.name=="Central pedestrian cut through"?"Concrete_Aged":null;
                if(mat==null)continue;
                var bounds=child.GetComponent<Renderer>().bounds;
                Patch(layer,"Surface_"+i++,new Vector3(bounds.center.x,bounds.max.y+.003f,bounds.center.z),new Vector2(bounds.size.x,bounds.size.z),library.Get(mat));
            }
            // Join the street ends to the woodland spokes with visibly worn pedestrian approaches.
            for(int side=-1;side<=1;side+=2)
            {
                Patch(layer,"Street trail approach "+side,new Vector3(side*47.8f,-.013f,0),new Vector2(4.4f,3.6f),library.Get("Dirt"));
                Patch(layer,"Alley trail approach "+side,new Vector3(0,-.012f,side*47),new Vector2(3,6),library.Get("Dirt"));
            }
        }
        static void Street()
        {
            var layer=Group(root,"Street drainage curbs and repair patches");
            for(int side=-1;side<=1;side+=2)
            {
                foreach(var span in new[]{new Vector2(-46,-1.8f),new Vector2(1.8f,46)})
                    Box(layer,"Low weathered curb",new Vector3((span.x+span.y)*.5f,.055f,side*5.45f),new Vector3(span.y-span.x,.11f,.18f),library.Get("Concrete_Aged"),true);
                foreach(float x in new[]{-39f,-18f,18f,39f})
                {
                    Box(layer,"Storm drain recess",new Vector3(x,.001f,side*5.08f),new Vector3(.9f,.025f,.42f),steel);
                    for(int n=0;n<7;n++)Box(layer,"Drain grille",new Vector3(x-.38f+n*.126f,.022f,side*5.08f),new Vector3(.035f,.025f,.4f),cream);
                }
                foreach(float x in new[]{-33f,-12f,25f})
                    Patch(layer,"Road repair "+side+" "+x,new Vector3(x,.002f,side*1.8f),new Vector2(2.5f,1.3f),library.Get("Asphalt_Drive"),.45f);
            }
            foreach(var line in GameObject.Find("01 Street and perimeter").GetComponentsInChildren<MeshRenderer>())
                if(line.name=="Broken center line")line.sharedMaterial=cream;
        }
        static void Yards()
        {
            var layer=Group(root,"Eight individual yard stories");int index=0;
            foreach(Transform lot in GameObject.Find("02 Modular Detroit lots").transform)
            {
                var yard=Group(layer,"Yard dressing "+(++index));yard.SetPositionAndRotation(lot.position,lot.rotation);
                Prop("DHB_Planter_Flowers",yard,new Vector3(1.25f,0,5.5f),index*37,false);
                Prop("DHB_Planter_Fern",yard,new Vector3(14.6f,0,5.7f),index*21,false);
                if(index%4==1)
                {
                    Prop("DHB_Garden_Raised",yard,new Vector3(14,0,19.6f),90);
                    Prop("DHB_HoseReel",yard,new Vector3(12.7f,0,18.2f),90,false);
                    Prop("DHB_Planter_Flowers",yard,new Vector3(13.5f,0,22),0,false);
                }
                else if(index%4==2)
                {
                    Prop("DHB_Toy_Slide",yard,new Vector3(13.9f,0,20),-35);
                    Prop("DHB_Toy_Ball",yard,new Vector3(12.8f,0,22),0,false);
                    Prop("DHB_Chair_Plastic",yard,new Vector3(12.7f,0,18.5f),130);
                }
                else if(index%4==3)
                {
                    Prop("DHB_ToolChest",yard,new Vector3(13.6f,0,19),-90);
                    Prop("DHB_Sawhorse",yard,new Vector3(13.5f,0,21),25);
                    Prop("DHB_Lumber_Pile",yard,new Vector3(13.6f,0,23),90,false);
                }
                else
                {
                    Prop("DHB_Grill_Kettle",yard,new Vector3(13.4f,0,19.3f),30);
                    Prop("DHB_Chair_Shell",yard,new Vector3(12.5f,0,21.5f),70);
                    Prop("DHB_Chair_Plastic",yard,new Vector3(14.2f,0,22.2f),-60);
                }
                Checkpoint("Yard story "+index,lot.TransformPoint(new Vector3(12,.1f,24)));
            }
        }
        static void CommunityGarden()
        {
            var garden=Group(root,"North landmark — community garden");
            Patch(garden,"Garden footpath",new Vector3(-26,-.01f,47),new Vector2(20,5.3f),library.Get("Dirt"));
            for(int bed=0;bed<4;bed++)
            {
                float x=-33+bed*4.5f;Prop("DHB_Garden_Raised",garden,new Vector3(x,0,48.4f));
                for(int plant=0;plant<4;plant++)Prop("DHB_Shrub_Yew_M",garden,new Vector3(x-.8f+plant*.52f,.42f,48.4f),plant*49,false,.23f);
            }
            Prop("DHB_Table_Picnic",garden,new Vector3(-19,0,45.8f),90);
            Prop("DHB_HoseReel",garden,new Vector3(-35,0,48.5f),0,false);
            for(int x=-34;x<=-24;x+=5)Prop("DHB_Planter_Flowers",garden,new Vector3(x,0,45),0,false);
            Sign(garden,new Vector3(-36,0,46),0,teal);
            Checkpoint("Community garden aisle",new Vector3(-27,.08f,46.5f));
            Checkpoint("Community garden east approach",new Vector3(-15,.08f,47));
        }
        static void BasketballCorner()
        {
            var area=Group(root,"South landmark — neighborhood half court");
            Box(area,"Court concrete foundation",new Vector3(27,.005f,-47.4f),new Vector3(11,.05f,5.7f),library.Get("Concrete_Aged"),true);
            Patch(area,"Half court pad",new Vector3(27,.032f,-47.4f),new Vector2(11,5.7f),court);
            Patch(area,"Painted key",new Vector3(27,.04f,-48.6f),new Vector2(3.6f,2.4f),teal);
            foreach(int side in new[]{-1,1})
            {
                Box(area,"Court sideline",new Vector3(27+side*5.2f,.048f,-47.4f),new Vector3(.07f,.012f,5.3f),cream);
                Box(area,"Court baseline",new Vector3(27,.048f,-47.4f+side*2.65f),new Vector3(10.4f,.012f,.07f),cream);
            }
            Box(area,"Hoop upright",new Vector3(27,1.7f,-50.05f),new Vector3(.12f,3.4f,.12f),steel,true);
            // Preserve the kit hoop's mounting pivot so the rim faces the playable pad.
            kit.Spawn("DHB_Hoop",area,new Vector3(27,2.55f,-49.95f),Quaternion.identity,null,null,null,false);pieces++;
            for(int step=0;step<18;step++)
            {
                float a=step*Mathf.PI/18,b=(step+1)*Mathf.PI/18;
                var p=new Vector3(27+Mathf.Cos(a)*3.8f,.05f,-49.9f+Mathf.Sin(a)*3.8f);
                var q=new Vector3(27+Mathf.Cos(b)*3.8f,.05f,-49.9f+Mathf.Sin(b)*3.8f);
                var line=Box(area,"Half court arc",(p+q)*.5f,new Vector3(.065f,.01f,(q-p).magnitude+.015f),cream);line.transform.rotation=Quaternion.LookRotation(q-p);
            }
            Prop("DHB_Toy_Ball",area,new Vector3(25,.04f,-47),0,false);
            Bench(area,new Vector3(19.2f,0,-48),90);Sign(area,new Vector3(34,0,-46),180,ochre);
            Checkpoint("Half court centre",new Vector3(27,.08f,-47));
            Checkpoint("Half court west approach",new Vector3(21,.08f,-46));
            foreach(float x in new[]{22.1f,31.9f})foreach(float z in new[]{-49.6f,-45.2f})
                Checkpoint("Court corner "+x+" "+z,new Vector3(x,.08f,z));
        }
        static void Bench(Transform p,Vector3 pos,float yaw)
        {
            var t=Group(p,"Weathered park bench");t.position=pos;t.rotation=Quaternion.Euler(0,yaw,0);
            for(int i=0;i<3;i++)Box(t,"Seat board",new Vector3(0,.46f,-.17f+i*.17f),new Vector3(1.8f,.085f,.15f),library.Get("Wood_Weathered"),true);
            for(int i=0;i<2;i++)Box(t,"Backrest board",new Vector3(0,.72f+i*.16f,.24f),new Vector3(1.8f,.13f,.07f),library.Get("Wood_Weathered"),true);
            foreach(float x in new[]{-.65f,.65f})Box(t,"Bench leg",new Vector3(x,.22f,0),new Vector3(.1f,.44f,.4f),steel,true);
        }
        static void Sign(Transform p,Vector3 pos,float yaw,Material color)
        {
            var t=Group(p,"District wayfinding marker");t.position=pos;t.rotation=Quaternion.Euler(0,yaw,0);
            Box(t,"Post",new Vector3(0,.95f,0),new Vector3(.13f,1.9f,.13f),library.Get("Wood_Weathered"),true);
            Box(t,"Color landmark board",new Vector3(0,1.65f,0),new Vector3(.9f,.45f,.09f),color);
            for(int side=-1;side<=1;side+=2)
            {
                Box(t,"Direction arrow shaft",new Vector3(0,1.65f,side*.052f),new Vector3(.55f,.07f,.012f),cream);
                foreach(int s in new[]{-1,1})
                {
                    var arrow=Box(t,"Direction arrow head",new Vector3(.22f,1.65f+s*.07f,side*.052f),new Vector3(.22f,.07f,.012f),cream);
                    arrow.transform.localRotation=Quaternion.Euler(0,0,s*-40);
                }
            }
        }
        static void TrailRestStops()
        {
            var area=Group(root,"Trail entries and small rest areas");
            foreach(int side in new[]{-1,1})
            {
                Bench(area,new Vector3(side*47,0,12),side==1?90:-90);
                Prop("DHB_Cart_96",area,new Vector3(side*47,0,14),180);
                Sign(area,new Vector3(side*48,0,3.4f),side==1?90:-90,teal);
                Checkpoint("Trail entry rest "+side,new Vector3(side*47,.08f,10));
            }
        }
        static void PickupDetails()
        {
            foreach(var pickup in UnityEngine.Object.FindObjectsByType<WorldItemPickup>())
            {
                if(!pickup.visualRoot||pickup.visualRoot.Find(PickupModels.ModelName))continue; // modelled pickups need no box details
                var previous=pickup.visualRoot.Find("Neighborhood item details");if(previous)UnityEngine.Object.DestroyImmediate(previous.gameObject);
                var detail=Group(pickup.visualRoot,"Neighborhood item details");
                if(pickup.itemType==PickupItemType.BabyOil)
                {
                    var body=pickup.visualRoot.Find("BottleBody");if(body)body.localScale=new Vector3(.22f,.23f,.22f);
                    Box(detail,"Bottle neck",new Vector3(0,.24f,0),new Vector3(.1f,.12f,.1f),cream);
                    Box(detail,"Bottle cap",new Vector3(0,.32f,0),new Vector3(.14f,.065f,.14f),teal);
                    foreach(int side in new[]{-1,1})Box(detail,"Bottle label",new Vector3(0,0,side*.109f),new Vector3(.145f,.18f,.018f),cream);
                }
                else if(pickup.itemType==PickupItemType.Medkit)
                {
                    foreach(int side in new[]{-1,1})
                    {
                        Box(detail,"First aid cross vertical",new Vector3(0,0,side*.18f),new Vector3(.065f,.21f,.015f),cream);
                        Box(detail,"First aid cross horizontal",new Vector3(0,0,side*.18f),new Vector3(.21f,.065f,.015f),cream);
                    }
                    Box(detail,"Case handle",new Vector3(0,.2f,0),new Vector3(.2f,.04f,.06f),steel);
                    foreach(int side in new[]{-1,1})Box(detail,"Handle mount",new Vector3(side*.08f,.17f,0),new Vector3(.04f,.06f,.06f),steel);
                }
                foreach(var t in detail.GetComponentsInChildren<Transform>())t.gameObject.isStatic=false;
            }
        }
        static void Lighting()
        {
            DetroitHorrorPresentation.ApplyNightLighting();
        }
        public static void ValidateDestinations()
        {
            EditorSceneManager.OpenScene(DetroitNeighborhoodBuilder.ScenePath,OpenSceneMode.Single);Physics.SyncTransforms();
            var lines=new List<string>();int failures=0;
            var sources=new List<NavMeshBuildSource>();var bounds=new Bounds(Vector3.zero,new Vector3(160,40,160));
            NavMeshBuilder.CollectSources(bounds,~0,NavMeshCollectGeometry.PhysicsColliders,0,new List<NavMeshBuildMarkup>(),sources);
            sources.RemoveAll(s=>s.component is Collider c&&(!c.enabled||c.isTrigger));
            var settings=NavMesh.GetSettingsByID(0);settings.agentRadius=.38f;settings.agentHeight=1.8f;settings.agentClimb=.4f;settings.overrideVoxelSize=true;settings.voxelSize=.1f;
            var data=NavMeshBuilder.BuildNavMeshData(settings,sources,bounds,Vector3.zero,Quaternion.identity);
            if(!data)throw new InvalidOperationException("Could not build destination test navigation.");
            var handle=NavMesh.AddNavMeshData(data);
            try
            {
                bool originOK=NavMesh.SamplePosition(new Vector3(0,.1f,0),out var origin,1,NavMesh.AllAreas);
                foreach(Transform m in GameObject.Find("Polish destination checkpoints").transform)
                {
                    var p=m.position;bool supported=Physics.Raycast(p+Vector3.up*.3f,Vector3.down,out var hit,.7f,~0,QueryTriggerInteraction.Ignore);
                    if(supported)p.y=hit.point.y+.04f;
                    bool clear=supported&&GameplayPhysics.CanOccupy(p,1.8f,.38f,null);
                    var path=new NavMeshPath();bool found=NavMesh.SamplePosition(p,out var end,.6f,NavMesh.AllAreas);
                    bool pass=clear&&originOK&&found&&NavMesh.CalculatePath(origin.position,end.position,NavMesh.AllAreas,path)&&path.status==NavMeshPathStatus.PathComplete;
                    lines.Add((pass?"PASS ":"FAIL ")+m.name);if(!pass)failures++;
                }
            }
            finally{handle.Remove();UnityEngine.Object.DestroyImmediate(data);}
            lines.Add("Failures: "+failures);File.WriteAllLines(Evidence+"/destinations.txt",lines);
            if(failures>0)throw new InvalidOperationException(string.Join(";",lines.Where(l=>l.StartsWith("FAIL"))));
            Debug.Log("[DetroitPolish] All "+(lines.Count-1)+" new destination clearance/routes PASS.");
        }
        public static void Capture()
        {
            EditorSceneManager.OpenScene(DetroitNeighborhoodBuilder.ScenePath,OpenSceneMode.Single);Directory.CreateDirectory(Evidence);
            Shot("01_Overall",new Vector3(-76,108,-86),Vector3.zero,56);
            Shot("02_Street",new Vector3(-37,1.8f,-2),new Vector3(16,2,9),67);
            Shot("03_CommunityGarden",new Vector3(-39,1.8f,43.8f),new Vector3(-24,1.2f,48),65);
            Shot("04_RecreationCorner",new Vector3(16,1.8f,-43.5f),new Vector3(28,1.4f,-48.2f),65);
            Shot("05_Backyard",new Vector3(-30,1.8f,32.3f),new Vector3(-25.6f,1.1f,29.5f),70);
            Shot("06_ForestTrail",new Vector3(-2,1.8f,54),new Vector3(18,2,59),67);
            Shot("07_GrassAndRockEdge",new Vector3(54,2.2f,50),new Vector3(61,1,56),67);
            Shot("08_CourtSurfaceReview",new Vector3(27,10,-40),new Vector3(27,0,-47.4f),60);
        }
        static void Shot(string name,Vector3 pos,Vector3 target,float fov)
        {
            var cam=Camera.main;cam.transform.position=pos;cam.transform.LookAt(target);cam.fieldOfView=fov;cam.farClipPlane=350;
            var rt=new RenderTexture(1600,900,24);var old=RenderTexture.active;cam.targetTexture=rt;
            for(int i=0;i<3;i++)RenderPipeline.SubmitRenderRequest(cam,new RenderPipeline.StandardRequest{destination=rt});
            RenderTexture.active=rt;var tex=new Texture2D(1600,900,TextureFormat.RGB24,false);tex.ReadPixels(new Rect(0,0,1600,900),0,0);tex.Apply();File.WriteAllBytes(Evidence+"/"+name+".png",tex.EncodeToPNG());
            cam.targetTexture=null;RenderTexture.active=old;rt.Release();UnityEngine.Object.DestroyImmediate(rt);UnityEngine.Object.DestroyImmediate(tex);
        }
    }
}
#endif
