#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Detroit.ModularHomes;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

namespace ProjectHollywood.Editor
{
    /// <summary>Saved, shared furniture with stable collision on every network peer.</summary>
    public static class DetroitHouseholdDressingBuilder
    {
        const string RootName="07 Furnished households and daily life";
        const string Output="../Porting/DetroitNeighborhood/Furnishing";
        const string Generated="Assets/DetroitModularHomes2026/Generated";
        static HomeKitCatalog library;
        static Transform root,frame,markers;
        static string palette;
        static int placed,skipped;
        static readonly List<string> log=new List<string>();
        static readonly Dictionary<GameObject,FurnitureOption> placedOptions=new Dictionary<GameObject,FurnitureOption>();
        static readonly HashSet<string> Solid=new HashSet<string>{"sofa","armchair","ottoman","coffee_table","side_table","tv_console","refrigerator","range_stove","base_cabinet","sink_cabinet","dining_table","dining_chair","bed","nightstand","dresser","screen","vanity","toilet","bathtub","washer","dryer","desk","desk_chair","workbench","tool_cabinet","tire_stack","air_compressor","water_heater","utility_sink","bookshelf","ironing_board","shoe_rack","floor_jack","coat_stand","storage_box","plant","floor_lamp","hamper","laundry_basket","vacuum","television"};

        [MenuItem("ProjectHollywood/Detroit/Household/Furnish Saved Neighborhood")]
        public static void ApplyAndValidate()
        {
            Directory.CreateDirectory(Output);
            string backup=Output+"/DetroitNeighborhood.before-furnishing.unity";
            if(!File.Exists(backup))File.Copy(DetroitNeighborhoodBuilder.ScenePath,backup);
            var scene=EditorSceneManager.OpenScene(DetroitNeighborhoodBuilder.ScenePath,OpenSceneMode.Single);
            library=AssetDatabase.LoadAssetAtPath<HomeKitCatalog>(DetroitHouseholdLibraryBuilder.LibraryPath);
            if(!library)throw new InvalidOperationException("Build the selected household library first.");
            AddToOpenScene();AssetDatabase.SaveAssets();EditorSceneManager.SaveScene(scene);
            try
            {
                DetroitNeighborhoodBuilder.Validate();DetroitWildernessBuilder.ValidatePerimeter();DetroitPolishBuilder.ValidateDestinations();
                ValidateFurnishing();ValidateHouseholdContents();
            }
            finally{Capture();}
            Debug.Log("[DetroitHousehold] Furnished neighborhood saved and all route/door/fence checks passed.");
        }

        public static void AddToOpenSceneIfAvailable()
        {
            library=AssetDatabase.LoadAssetAtPath<HomeKitCatalog>(DetroitHouseholdLibraryBuilder.LibraryPath);
            if(library&&library.furniture.Length>8)AddToOpenScene();
        }
        static Transform Group(Transform parent,string name)
        {var go=new GameObject(name);go.transform.SetParent(parent,false);return go.transform;}
        static void AddToOpenScene()
        {
            var lots=GameObject.Find("02 Modular Detroit lots");if(!lots)throw new InvalidOperationException("Saved Detroit lots are missing.");
            var old=GameObject.Find(RootName);if(old)UnityEngine.Object.DestroyImmediate(old);
            root=Group(null,RootName);markers=Group(root,"Household access checkpoints");placed=skipped=0;log.Clear();placedOptions.Clear();
            int index=0;
            foreach(Transform lot in lots.transform)
            {
                index++;var house=lot.Find("HOUSE");if(!house)throw new InvalidOperationException("HOUSE missing in "+lot.name);
                if(PrefabUtility.IsPartOfPrefabInstance(lot.gameObject))PrefabUtility.UnpackPrefabInstance(lot.gameObject,PrefabUnpackMode.OutermostRoot,InteractionMode.AutomatedAction);
                house=lot.Find("HOUSE");var floor=house.Find("Ground floor");float y=floor.localPosition.y+floor.localScale.y*.5f;
                foreach(string name in new[]{"Kitchen cabinet","Kitchen counter","Sofa base","Sofa back","Rug"})
                {var placeholder=house.Find(name);if(placeholder)UnityEngine.Object.DestroyImmediate(placeholder.gameObject);}
                frame=Group(root,$"Home {index:00} — "+new[]{"Westside family","Grandma's oak","Rental and study","Shift worker","Music collector","Young household","Workshop home","Sage garden home"}[index-1]);
                frame.SetPositionAndRotation(house.TransformPoint(new Vector3(0,y,0)),house.rotation);palette="palette_"+(index-1);
                Surface(frame,"Timber floor finish",new Vector3(4.5f,.004f,5),new Vector2(8.8f,9.8f),Material("DHI_oak"),.65f);
                Surface(frame,"Kitchen tile finish",new Vector3(.85f,.008f,5.9f),new Vector2(1.5f,3.3f),Material("DHI_tile"),.4f);
                Surface(frame,"Bathroom tile finish",new Vector3(1.85f,.009f,8.9f),new Vector2(3.2f,1.9f),Material("DHI_bath_tile"),.35f);
                Access(frame,"Kitchen work aisle",new Vector3(1.9f,.04f,6));
                Access(frame,"Living room aisle",new Vector3(3.7f,.04f,2.7f));
                Access(frame,"Dining approach",new Vector3(5.5f,.04f,4.25f));
                Access(frame,"Bedroom approach",new Vector3(6.05f,.04f,6.45f));
                Access(frame,"Bathroom entrance",new Vector3(2.95f,.04f,7.8f));
                Access(frame,"Bathroom standing space",new Vector3(2.7f,.04f,8.5f));
                FurnishHome(index);
                Outdoor(lot,index);
            }
            Physics.SyncTransforms();
            log.Insert(0,$"Households: {index}; placed pieces: {placed}; omitted optional/obstructed candidates: {skipped}; NetworkObjects: {UnityEngine.Object.FindObjectsByType<NetworkObject>().Length}");
            File.WriteAllLines(Output+"/placements.txt",log);
        }

        static Material Material(string name)
        {
            var mat=AssetDatabase.LoadAssetAtPath<Material>(Generated+"/Materials/"+name+".mat");
            if(!mat)throw new InvalidOperationException("Missing selected household material "+name);return mat;
        }
        static Bounds Bounds(GameObject go)
        {
            var group=go.GetComponent<LODGroup>();var renderers=group?group.GetLODs()[0].renderers:go.GetComponentsInChildren<Renderer>();
            var b=renderers[0].bounds;foreach(var r in renderers)b.Encapsulate(r.bounds);return b;
        }
        static FurnitureOption Option(string category,int variant=0)
        {
            var options=library.furniture.Where(x=>x.category==category).ToArray();
            if(options.Length==0)throw new InvalidOperationException("No selected option in "+category);return options[Math.Abs(variant)%options.Length];
        }
        static bool Reserved(Bounds bounds)
        {
            foreach(Transform checkpoint in GameObject.Find("04 Traversal checkpoints").transform)
            {
                if(!(checkpoint.name.StartsWith("Interior_")||checkpoint.name.StartsWith("DoorInside_")||checkpoint.name.StartsWith("DoorOutside_")||checkpoint.name.StartsWith("LockerExit_")||checkpoint.name.StartsWith("Spawn_")))continue;
                var p=checkpoint.position;if(Mathf.Abs(p.y-bounds.min.y)>2.3f)continue;
                var nearest=bounds.ClosestPoint(new Vector3(p.x,bounds.center.y,p.z));var offset=nearest-p;offset.y=0;
                float radius=checkpoint.name.StartsWith("Door")?.85f:.7f;if(offset.sqrMagnitude<radius*radius)return true;
            }
            if(markers)foreach(Transform checkpoint in markers)
            {
                var p=checkpoint.position;if(Mathf.Abs(p.y-bounds.min.y)>2.3f)continue;
                var nearest=bounds.ClosestPoint(new Vector3(p.x,bounds.center.y,p.z));var offset=nearest-p;offset.y=0;
                float radius=checkpoint.name.Contains("Shed side door")?.8f:.43f;
                if(offset.sqrMagnitude<radius*radius)return true;
            }
            return false;
        }
        static GameObject Place(string category,Vector3 position,float yaw=0,int variant=0,bool required=false,bool check=true,Transform parent=null)
        {
            var item=Option(category,variant);var go=(GameObject)PrefabUtility.InstantiatePrefab(item.prefab,parent?parent:frame);
            go.name=category+" — "+item.name;go.transform.localPosition=position;go.transform.localRotation=Quaternion.Euler(0,yaw,0);
            library.ApplyPalette(go,palette);foreach(var t in go.GetComponentsInChildren<Transform>(true))t.gameObject.isStatic=true;
            var colliders=go.GetComponentsInChildren<Collider>(true);foreach(var c in colliders)c.enabled=false;
            Physics.SyncTransforms();var bounds=Bounds(go);
            bool solid=Solid.Contains(category);
            bool obstructed=check&&Reserved(bounds);
            string reason=obstructed?"reserved approach":"";
            if(check&&solid&&!obstructed)
            {
                var half=bounds.extents-new Vector3(.045f,.045f,.045f);half=Vector3.Max(half,Vector3.one*.025f);
                var blocking=Physics.OverlapBox(bounds.center,half,Quaternion.identity,~0,QueryTriggerInteraction.Ignore).Where(c=>!c.transform.IsChildOf(go.transform)).ToArray();
                obstructed=blocking.Length>0;reason=string.Join(",",blocking.Select(c=>c.transform.parent.name+"/"+c.name).Distinct());
            }
            if(obstructed)
            {
                skipped++;log.Add("OMIT "+frame.name+" "+category+" at "+position+": "+reason);
                UnityEngine.Object.DestroyImmediate(go);if(required)throw new InvalidOperationException("Required furniture obstructs route: "+category);return null;
            }
            foreach(var c in colliders)c.enabled=solid;
            placedOptions[go]=item;placed++;return go;
        }
        static GameObject TryPoses(string category,int variant,params Vector4[] poses)
        {
            foreach(var p in poses){var go=Place(category,new Vector3(p.x,p.y,p.z),p.w,variant);if(go)return go;}
            log.Add("NO FIT "+frame.name+" "+category);return null;
        }
        static void OnTop(GameObject support,string category,Vector2 offset=default,int variant=0,float yaw=0)
        {
            if(!support)return;
            var surface=placedOptions[support].SurfaceHeight;
            var p=frame.InverseTransformPoint(support.transform.TransformPoint(new Vector3(offset.x,surface+.008f,offset.y)));
            if(placedOptions[support].supportHeight<=0)
            {
                Physics.SyncTransforms();var bounds=Bounds(support);var world=frame.TransformPoint(p);
                var hits=Physics.RaycastAll(new Vector3(world.x,bounds.max.y+.12f,world.z),Vector3.down,bounds.size.y+.3f,~0,QueryTriggerInteraction.Ignore)
                    .Where(h=>h.transform.IsChildOf(support.transform)).OrderBy(h=>h.distance).ToArray();
                if(hits.Length>0)p=frame.InverseTransformPoint(hits[0].point+Vector3.up*.008f);
            }
            Place(category,p,support.transform.localEulerAngles.y+yaw,variant,false,false);
        }
        static void Wall(string category,Vector3 center,float yaw=0,int variant=0)
        {
            var item=Option(category,variant);
            var windows=GameObject.Find("02 Modular Detroit lots").GetComponentsInChildren<Collider>().Where(x=>x.name=="Window collision");
            var world=frame.TransformPoint(center);
            var rotation=frame.rotation*Quaternion.Euler(0,yaw,0);var half=new Vector3(item.width,item.height,item.depth)*.5f;
            var a=rotation*Vector3.right*half.x;var b=rotation*Vector3.up*half.y;var d=rotation*Vector3.forward*half.z;
            var extents=new Vector3(Mathf.Abs(a.x)+Mathf.Abs(b.x)+Mathf.Abs(d.x),Mathf.Abs(a.y)+Mathf.Abs(b.y)+Mathf.Abs(d.y),Mathf.Abs(a.z)+Mathf.Abs(b.z)+Mathf.Abs(d.z));
            var artBounds=new Bounds(world,extents*2);
            if(windows.Any(c=>{var window=c.bounds;window.Expand(.22f);return window.Intersects(artBounds);})){skipped++;return;}
            if(category=="wall_art"||category=="wall_clock"||category=="mirror")
            {
                // Check the actual opaque supporting surface, including corners. Some source
                // glazing extends past its collision proxy and must not receive a floating frame.
                var normal=rotation*Vector3.forward;var right=rotation*Vector3.right;
                foreach(var offset in new[]{Vector2.zero,new Vector2(-.42f,-.42f),new Vector2(.42f,-.42f),new Vector2(-.42f,.42f),new Vector2(.42f,.42f)})
                {
                    var probe=world+right*(item.width*offset.x)+Vector3.up*(item.height*offset.y)+normal*.12f;
                    if(!Physics.Raycast(probe,-normal,out var hit,.5f,~0,QueryTriggerInteraction.Ignore)||hit.collider.name=="Window collision")
                    {skipped++;return;}
                }
            }
            Place(category,center,yaw,variant,false,false);
        }
        static void FurnishHome(int index)
        {
            var sofa=TryPoses("sofa",index,new Vector4(2.0f,0,1.0f,0),new Vector4(.85f,0,2.4f,90),new Vector4(2.1f,0,3.75f,180));
            float sofaYaw=sofa?sofa.transform.localEulerAngles.y:0;
            Place("rug",new Vector3(2.1f,.013f,2.6f),index%2*90,0,false,false);
            var coffee=sofaYaw>45&&sofaYaw<135?TryPoses("coffee_table",index,new Vector4(2.1f,0,2.4f,90),new Vector4(2.1f,0,2.6f,90)):
                TryPoses("coffee_table",index,new Vector4(2.15f,0,2.65f,0),new Vector4(2.3f,0,3.0f,90));
            OnTop(coffee,index%2==0?"books":"tableware",new Vector2(-.08f,.03f));
            var console=sofaYaw>135&&sofaYaw<225?TryPoses("tv_console",0,new Vector4(2.15f,0,.4f,0),new Vector4(.4f,0,3.9f,90)):
                sofaYaw>45&&sofaYaw<135?TryPoses("tv_console",0,new Vector4(3.0f,0,2.4f,270),new Vector4(2.15f,0,4,180)):
                TryPoses("tv_console",0,new Vector4(2.15f,0,4.0f,180),new Vector4(.4f,0,3.9f,90));
            OnTop(console,"television",new Vector2(index%2==0?-.3f:0,0),index);
            if(index%2==0)OnTop(console,"fan",new Vector2(.6f,.02f));
            Place("floor_lamp",new Vector3(.45f,0,1.3f));
            var side=TryPoses("side_table",0,new Vector4(3.5f,0,.65f,0),new Vector4(.45f,0,3.65f,0));
            OnTop(side,index==5?"turntable":"table_lamp",Vector2.zero,index);
            if(index==5)OnTop(console,"speaker",new Vector2(.6f,0),1);
            if(index%3==0)Place("ottoman",new Vector3(3.1f,0,3.8f));
            Wall("wall_art",new Vector3(.1f,1.65f,2.8f),90,index);
            Wall("wall_clock",new Vector3(.1f,2.1f,4.0f),90);
            var fridge=TryPoses("refrigerator",index,new Vector4(.65f,0,4.65f,90),new Vector4(.65f,0,7.2f,90));
            var range=Place("range_stove",new Vector3(.65f,0,5.55f),90);
            var sink=Place("sink_cabinet",new Vector3(.58f,0,6.35f),90);
            bool rearFridge=fridge&&fridge.transform.localPosition.z>7;
            var counter=rearFridge?Place("base_cabinet",new Vector3(1.5f,0,7.1f),180):Place("base_cabinet",new Vector3(.58f,0,7.05f),90);
            OnTop(counter,index%3==0?"coffee_maker":index%3==1?"kettle":"toaster",new Vector2(-.08f,0));
            OnTop(counter,"cereal",new Vector2(.19f,.07f));OnTop(range,"cookware");
            if(!rearFridge)Wall("wall_cabinet",new Vector3(.23f,1.93f,7.05f),90);
            Wall("range_hood",new Vector3(.3f,1.85f,5.55f),90);
            Wall("light_switch",new Vector3(.11f,1.18f,3.65f),90);
            Wall("wall_outlet",new Vector3(.1f,1.13f,7.05f),90);
            var table=TryPoses("dining_table",index,new Vector4(6.6f,0,2.25f,0),new Vector4(6.8f,0,2.9f,90));
            if(table)
            {
                Place("dining_chair",new Vector3(6.6f,0,1.28f),0,index);
                Place("dining_chair",new Vector3(6.6f,0,3.27f),180,index+1);
                Place("dining_chair",new Vector3(7.85f,0,2.25f),270,index);
                OnTop(table,"tableware",new Vector2(.36f,.04f));
                Place("pendant_light",new Vector3(6.6f,1.78f,2.25f),0,0,false,false);
            }
            var washer=Place("washer",new Vector3(8.42f,0,4.3f),270);
            Place("dryer",new Vector3(8.42f,0,5.05f),270);
            if(index%2==0)OnTop(washer,"laundry_basket");
            Place("hamper",new Vector3(7.25f,0,4.9f),12);
            Place("coat_stand",new Vector3(8.5f,0,.7f));
            Place("shoe_rack",new Vector3(8.45f,0,1.6f),270);
            Place("bookshelf",new Vector3(7.6f,0,.4f));
            Place("dresser",new Vector3(8.55f,0,8.85f),270);
            var bed=TryPoses("bed",index,new Vector4(6.2f,0,8.4f,180),new Vector4(6.75f,0,8.4f,180),new Vector4(7.0f,0,8.25f,180));
            GameObject night=null;
            if(bed)
            {
                var bedAt=bed.transform.localPosition;float sideOffset=placedOptions[bed].width*.5f+.34f;
                night=TryPoses("nightstand",index,new Vector4(bedAt.x+sideOffset,0,8.85f,180),new Vector4(bedAt.x-sideOffset,0,8.85f,180));
            }
            OnTop(night,"table_lamp",Vector2.zero,index);
            Place("screen",new Vector3(5.1f,0,8.0f),90);
            Wall("wall_art",new Vector3(4.63f,1.7f,6.6f),90,index+1);
            Place("toilet",new Vector3(2.0f,0,9.25f),180);
            var vanity=Place("vanity",new Vector3(2.95f,0,9.4f),180);
            Place("bathtub",new Vector3(.75f,0,8.9f),90);
            Wall("mirror",new Vector3(2.95f,1.85f,9.89f),180);
            OnTop(vanity,"toiletries",new Vector2(.18f,0));
            Wall("towel_rail_and_towel",new Vector3(.12f,1.3f,7.9f),90);
            if(index%2==1)Place("cleaning_accessory",new Vector3(1.5f,0,9.5f),0,0,false,false);
            Partition(new Vector3(1.28f,1.12f,7.75f),new Vector3(2.15f,2.24f,.1f));
            Partition(new Vector3(3.6f,1.12f,8.85f),new Vector3(.1f,2.24f,2.1f));
            var bathLight=Group(frame,"Soft bathroom fill");bathLight.localPosition=new Vector3(1.9f,2.3f,8.8f);
            var light=bathLight.gameObject.AddComponent<Light>();light.type=LightType.Point;light.range=3.4f;light.intensity=.25f;light.color=new Color(1,.88f,.7f);light.shadows=LightShadows.None;
            if(index==3||index==4||index==7)
            {
                var desk=Place("desk",new Vector3(6.2f,0,5.3f));
                OnTop(desk,"computer_monitor",new Vector2(0,.12f));OnTop(desk,"computer_keyboard",new Vector2(-.08f,-.15f));
                OnTop(desk,"computer_mouse",new Vector2(.3f,-.15f));OnTop(desk,"speaker",new Vector2(-.44f,.12f));
                Place("computer_tower",new Vector3(6.85f,0,5.25f),0,0,false,false);
                Place("desk_chair",new Vector3(6.2f,0,4.45f));
            }
            Place("plant",new Vector3(7.9f,0,3.65f),index*31);
        }

        static void Partition(Vector3 position,Vector3 size)
        {
            var world=frame.TransformPoint(position);var b=new Bounds(world,new Vector3(size.x,size.y,size.z));
            if(Reserved(b)){skipped++;return;}
            var go=ProjectSetup.CreateStaticBox(frame,"Bathroom privacy partition",position,size,Material("DHI_plaster"));go.isStatic=true;
        }
        static void Outdoor(Transform lot,int index)
        {
            var indoor=frame;
            frame=Group(root,"Outdoor household story "+index);frame.SetPositionAndRotation(lot.position,lot.rotation);
            var garage=lot.Find("GARAGE");float left=14,near=23.2f;
            if(garage)
            {
                var collision=garage.Find("GarageBody").GetComponents<BoxCollider>().OrderBy(c=>c.center.y).FirstOrDefault();
                if(collision){var local=lot.InverseTransformPoint(collision.bounds.center);left=local.x-collision.bounds.extents.x;near=local.z-collision.bounds.extents.z;}
                var service=garage.GetComponentsInChildren<Transform>(true).FirstOrDefault(t=>t.name=="DHB_Door_Service");
                if(!service)throw new InvalidOperationException("Decorative shed service-door reference missing in "+lot.name);
                var doorRenderers=service.GetComponentsInChildren<Renderer>();var doorBounds=doorRenderers[0].bounds;
                foreach(var r in doorRenderers)doorBounds.Encapsulate(r.bounds);
                var atDoor=frame.InverseTransformPoint(doorBounds.center);atDoor.x=left-.9f;atDoor.y=.08f;
                Access(frame,"Shed side door approach",atDoor);
            }
            Access(frame,"Yard work approach",new Vector3(left-2.5f,.08f,near+1));
            Place("storage_box",new Vector3(4.3f,0,5.9f),index*11);
            if(index%2==0)Place("storage_box",new Vector3(4.85f,0,6.1f),-17,1);
            Place("plant",new Vector3(12.9f,0,5.8f),index*29);
            if(index%3==1)
            {
                var bench=Place("workbench",new Vector3(left-.85f,0,near+1.55f),270);
                OnTop(bench,"storage_box",new Vector2(-.45f,0));OnTop(bench,"telephone",new Vector2(.5f,0));
                Place("tool_cabinet",new Vector3(left-.85f,0,near+3.2f),270);
                Place("tire_stack",new Vector3(left-3.4f,0,near+3.7f),0);
                Place("air_compressor",new Vector3(left-3.0f,0,near+2.2f),35);
                Place("floor_jack",new Vector3(left-2.1f,0,near+3.3f),70);
                Wall("garage_sign",new Vector3(left-.045f,1.4f,near+1.55f),270);
            }
            else if(index%3==2)
            {
                Place("storage_box",new Vector3(left-2.1f,0,near+1.7f),-10);
                Place("storage_box",new Vector3(left-2.1f,0,near+2.5f),8,1);
                Place("laundry_basket",new Vector3(left-2.7f,0,near+3.1f));
                Place("ironing_board",new Vector3(left-.8f,0,near+1.6f),90);
            }
            else
            {
                var work=Place("workbench",new Vector3(left-.85f,0,near+1.55f),270);
                OnTop(work,"plant",new Vector2(-.45f,0));OnTop(work,"storage_box",new Vector2(.45f,0),1);
                Place("utility_sink",new Vector3(left-.85f,0,near+3.2f),270);
                Place("cleaning_accessory",new Vector3(left-1.6f,0,near+3.3f),20,0,false,false);
            }
            frame=indoor;
        }
        static void Access(Transform space,string name,Vector3 p){var marker=Group(markers,space.name+" / "+name);marker.position=space.TransformPoint(p);}
        static void Surface(Transform parent,string name,Vector3 center,Vector2 size,Material material,float tile)
        {
            var mesh=new Mesh();mesh.vertices=new[]{new Vector3(-size.x/2,0,-size.y/2),new Vector3(size.x/2,0,-size.y/2),new Vector3(-size.x/2,0,size.y/2),new Vector3(size.x/2,0,size.y/2)};
            mesh.uv=new[]{Vector2.zero,new Vector2(size.x/tile,0),new Vector2(0,size.y/tile),size/tile};mesh.triangles=new[]{0,2,1,1,2,3};mesh.RecalculateNormals();mesh.RecalculateBounds();
            string path=Generated+"/"+parent.name.Split('—')[0].Trim().Replace(' ','_')+"_"+name.Replace(' ','_')+".asset";
            var saved=AssetDatabase.LoadAssetAtPath<Mesh>(path);if(saved){EditorUtility.CopySerialized(mesh,saved);UnityEngine.Object.DestroyImmediate(mesh);mesh=saved;EditorUtility.SetDirty(saved);}else AssetDatabase.CreateAsset(mesh,path);
            var go=Group(parent,name).gameObject;go.transform.localPosition=center;go.AddComponent<MeshFilter>().sharedMesh=mesh;go.AddComponent<MeshRenderer>().sharedMaterial=material;go.isStatic=true;
        }

        public static void ValidateFurnishing() => ValidateFurnishing(52);
        public static void ValidateFurnishing(int expectedNetworkObjects)
        {
            Physics.SyncTransforms();var lines=new List<string>();var failures=new List<string>();
            var checkpoints=GameObject.Find("Household access checkpoints").transform;
            var doors=UnityEngine.Object.FindObjectsByType<DoorInteractable>();var disabled=new List<Collider>();
            foreach(var door in doors)foreach(var collider in door.GetComponentsInChildren<Collider>())if(collider.enabled){disabled.Add(collider);collider.enabled=false;}
            Physics.SyncTransforms();var sources=new List<NavMeshBuildSource>();var bounds=new Bounds(Vector3.zero,new Vector3(160,40,160));
            NavMeshBuilder.CollectSources(bounds,~0,NavMeshCollectGeometry.PhysicsColliders,0,new List<NavMeshBuildMarkup>(),sources);sources.RemoveAll(s=>s.component is Collider c&&(!c.enabled||c.isTrigger));
            var settings=NavMesh.GetSettingsByID(0);settings.agentRadius=.38f;settings.agentHeight=1.8f;settings.agentClimb=.4f;settings.overrideVoxelSize=true;settings.voxelSize=.065f;
            var data=NavMeshBuilder.BuildNavMeshData(settings,sources,bounds,Vector3.zero,Quaternion.identity);var handle=NavMesh.AddNavMeshData(data);
            try
            {
                bool start=NavMesh.SamplePosition(new Vector3(0,.1f,0),out var origin,1,NavMesh.AllAreas);
                foreach(Transform marker in checkpoints)
                {
                    var p=marker.position;bool supported=Physics.Raycast(p+Vector3.up*.25f,Vector3.down,out var hit,.7f,~0,QueryTriggerInteraction.Ignore);
                    bool floorLevel=supported&&Mathf.Abs(hit.point.y-marker.position.y)<.25f;if(supported)p.y=hit.point.y+.04f;
                    var path=new NavMeshPath();bool pass=floorLevel&&GameplayPhysics.CanOccupy(p,1.8f,.38f,null)&&start&&NavMesh.SamplePosition(p,out var end,.45f,NavMesh.AllAreas)&&NavMesh.CalculatePath(origin.position,end.position,NavMesh.AllAreas,path)&&path.status==NavMeshPathStatus.PathComplete;
                    string line=(pass?"PASS ":"FAIL ")+marker.name+" at "+p.ToString("F3");lines.Add(line);if(!pass)failures.Add(line);
                }
            }
            finally{handle.Remove();UnityEngine.Object.DestroyImmediate(data);foreach(var c in disabled)c.enabled=true;Physics.SyncTransforms();}
            if(UnityEngine.Object.FindObjectsByType<NetworkObject>().Length!=expectedNetworkObjects)failures.Add($"Expected {expectedNetworkObjects} network objects.");
            lines.Add("Failures: "+failures.Count);File.WriteAllLines(Output+"/furniture_routes.txt",lines);
            if(failures.Count>0)throw new InvalidOperationException(string.Join("; ",failures));
            Debug.Log("[DetroitHousehold] "+(lines.Count-1)+" furnished-room/yard access checks PASS.");
        }
        public static void ValidateHouseholdContents()
        {
            var furnished=GameObject.Find(RootName).transform;var lines=new List<string>();var failures=new List<string>();
            int pieces=0,solidPieces=0,triangles=0;
            foreach(Transform space in furnished)
            {
                var props=space.GetComponentsInChildren<LODGroup>(true);if(props.Length==0)continue;
                var categories=props.Select(p=>p.name.Split(new[]{" — "},StringSplitOptions.None)[0]).ToArray();
                if(space.name.StartsWith("Home "))
                {
                    var required=new[]{"sofa","coffee_table","tv_console","refrigerator","range_stove","sink_cabinet","base_cabinet","dining_table","bed","nightstand","dresser","toilet","vanity","bathtub","washer","dryer"};
                    var missing=required.Except(categories).ToArray();bool pass=missing.Length==0;
                    string line=(pass?"PASS ":"FAIL ")+space.name+": "+props.Length+" pieces; missing core furnishings="+string.Join(",",missing);
                    lines.Add(line);if(!pass)failures.Add(line);
                }
                foreach(var prop in props)
                {
                    pieces++;var category=prop.name.Split(new[]{" — "},StringSplitOptions.None)[0];
                    var levels=prop.GetLODs();triangles+=levels[0].renderers.Sum(r=>r.GetComponent<MeshFilter>().sharedMesh.triangles.Length/3);
                    if(Solid.Contains(category))
                    {
                        solidPieces++;var colliders=prop.GetComponentsInChildren<Collider>(true);
                        bool pass=colliders.Length>0&&colliders.All(c=>c.enabled&&c.transform.parent.name=="Persistent_Collision");
                        string line=(pass?"PASS ":"FAIL ")+"persistent physical collision / "+space.name+" / "+prop.name;
                        lines.Add(line);if(!pass)failures.Add(line);
                    }
                }
            }
            lines.Insert(0,$"Saved furniture pieces: {pieces}; physically solid pieces: {solidPieces}; full-detail triangles if every piece were visible: {triangles}; palettes: 8");
            lines.Add("Failures: "+failures.Count);File.WriteAllLines(Output+"/household_contents.txt",lines);
            if(failures.Count>0)throw new InvalidOperationException(string.Join("; ",failures));
            Debug.Log("[DetroitHousehold] Contents/collision PASS: "+pieces+" pieces, "+solidPieces+" with persistent physical collision.");
        }
        public static void Capture()
        {
            EditorSceneManager.OpenScene(DetroitNeighborhoodBuilder.ScenePath,OpenSceneMode.Single);var camera=Camera.main;
            var homes=GameObject.Find(RootName).transform.Cast<Transform>().Where(t=>t.name.StartsWith("Home ")).ToArray();
            foreach(int index in Enumerable.Range(0,8))
            {
                var h=homes[index];DetroitHouseholdLibraryBuilder.Capture(camera,Output+$"/visuals/Home_{index+1:00}_LivingKitchen.png",h.TransformPoint(new Vector3(4.2f,1.7f,1.0f)),h.TransformPoint(new Vector3(1.6f,1.0f,4.4f)),83);
                DetroitHouseholdLibraryBuilder.Capture(camera,Output+$"/visuals/Home_{index+1:00}_BedroomBath.png",h.TransformPoint(new Vector3(4.7f,1.65f,6.3f)),h.TransformPoint(new Vector3(6.8f,.8f,8.6f)),73);
            }
            foreach(int index in new[]{0,4})
            {var h=homes[index];DetroitHouseholdLibraryBuilder.Capture(camera,Output+$"/visuals/Home_{index+1:00}_Bathroom.png",h.TransformPoint(new Vector3(2.95f,1.6f,8.1f)),h.TransformPoint(new Vector3(.85f,.9f,9.25f)),76);}
            var dining=homes[3];DetroitHouseholdLibraryBuilder.Capture(camera,Output+"/visuals/10_DiningAndLaundry.png",dining.TransformPoint(new Vector3(4.2f,1.7f,1)),dining.TransformPoint(new Vector3(7.0f,1,3.7f)),80);
            var study=homes[2];DetroitHouseholdLibraryBuilder.Capture(camera,Output+"/visuals/11_StudyCorner.png",study.TransformPoint(new Vector3(4.9f,1.65f,3.7f)),study.TransformPoint(new Vector3(6.35f,1,5.3f)),72);
            var kitchen=homes[6];DetroitHouseholdLibraryBuilder.Capture(camera,Output+"/visuals/12_AlternateKitchen.png",kitchen.TransformPoint(new Vector3(2.7f,1.65f,4.1f)),kitchen.TransformPoint(new Vector3(.9f,1,6.7f)),73);
            var lots=GameObject.Find("02 Modular Detroit lots").transform;
            for(int index=1;index<=3;index++)
            {
                var yard=GameObject.Find("Outdoor household story "+index).transform;var garage=lots.GetChild(index-1).Find("GARAGE");
                var collision=garage.Find("GarageBody").GetComponents<BoxCollider>().OrderBy(c=>c.center.y).First();
                var local=yard.InverseTransformPoint(collision.bounds.center);float left=local.x-collision.bounds.extents.x,near=local.z-collision.bounds.extents.z;
                string image=index==1?"09_YardWorkshop":index==2?"13_MovingAndLaundryYard":"14_PottingYard";
                DetroitHouseholdLibraryBuilder.Capture(camera,Output+"/visuals/"+image+".png",yard.TransformPoint(new Vector3(left-5.4f,1.7f,near+.3f)),yard.TransformPoint(new Vector3(left-.8f,.8f,near+2.9f)),76);
            }
            var front=GameObject.Find("Outdoor household story 1").transform;
            DetroitHouseholdLibraryBuilder.Capture(camera,Output+"/visuals/15_FrontYardDailyLife.png",front.TransformPoint(new Vector3(4,1.65f,1.8f)),front.TransformPoint(new Vector3(6,1,7)),72);
        }
    }
}
#endif
