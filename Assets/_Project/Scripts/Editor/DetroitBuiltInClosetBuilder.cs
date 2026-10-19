#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using ProjectHollywood.Player;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectHollywood.Editor
{
    public static class DetroitBuiltInClosetBuilder
    {
        const string Output="../Porting/DetroitNeighborhood/BuiltInClosets/repair_v6";
        const string MeshFolder="Assets/_Project/DetroitBuiltInClosets/Meshes";
        const string Structure="Built-in architectural closet";
        const float Height=2.57f,Thickness=.13f,South=5.965f,DoorZ=6.9f;
        static readonly float[] Front={7.42f,7.40f,7.42f,7.44f,7.42f,7.43f,7.90f,7.41f};
        static readonly float[] North={7.55f,7.80f,7.32f,7.12f,7.88f,7.32f,8.30f,7.42f};
        static readonly float[] Width={1.12f,1.38f,1.06f,1.00f,1.42f,1.08f,1.20f,1.20f};
        static readonly float[] DoorCentre={6.82f,6.90f,6.60f,6.52f,6.90f,6.62f,6.70f,6.65f};
        static readonly float[] HiddenX={8.35f,8.35f,8.35f,8.35f,8.35f,8.35f,8.40f,8.35f};
        static readonly float[] EntryZ={6.82f,6.90f,6.65f,6.65f,6.90f,6.65f,6.90f,6.65f};
        static readonly string[] Style={"painted four-panel","paired painted louvred","oak two-panel","painted six-panel","paired oak panel","painted louvred","paired walnut four-panel","paired painted two-panel"};
        static readonly Dictionary<string,Mesh> meshes=new Dictionary<string,Mesh>();
        static readonly List<string> checks=new List<string>(),failures=new List<string>();
        static Transform[] Homes()=>GameObject.Find("07 Furnished households and daily life").transform.Cast<Transform>().Where(t=>t.name.StartsWith("Home ")).ToArray();
        static HidingSpotInteractable Spot(int n)=>UnityEngine.Object.FindObjectsByType<HidingSpotInteractable>().Single(s=>s.name==$"HidingSpot_House_{n:00}_utility_locker");
        static string Id(UnityEngine.Object o)=>o?GlobalObjectId.GetGlobalObjectIdSlow(o).ToString():"null";
        static string V(Vector3 v)=>v.ToString("F7");
        static string Q(Quaternion q)=>q.ToString("F7");
        static string Pose(Transform t)=>Id(t)+" "+V(t.position)+Q(t.rotation)+V(t.lossyScale)+V(t.localPosition)+Q(t.localRotation)+V(t.localScale);
        static Transform Group(Transform parent,string name){var t=new GameObject(name).transform;t.SetParent(parent,false);return t;}
        static Material Finish(string prefix,int n)=>AssetDatabase.LoadAssetAtPath<Material>($"Assets/_Project/DetroitInteriorPolish/Materials/{prefix}_Home{n:00}.mat")??throw new InvalidOperationException(prefix+" missing");
        static Material Metal=>AssetDatabase.LoadAssetAtPath<Material>("Assets/DetroitModularHomes2026/Generated/Materials/DHI_black_metal.mat");
        static void Check(bool pass,string name){checks.Add((pass?"PASS ":"FAIL ")+name);if(!pass){failures.Add(name);Debug.LogError("[BuiltInCloset] FAIL "+name);}}

        [MenuItem("ProjectHollywood/Detroit/Build Actual Wall Closets")]
        public static void ApplyAndValidate()
        {
            try
            {
                Directory.CreateDirectory(Output);Directory.CreateDirectory(MeshFolder);
                EditorSceneManager.OpenScene(DetroitNeighborhoodBuilder.ScenePath,OpenSceneMode.Single);
                if(File.Exists(Output+"/physics_before.txt"))throw new InvalidOperationException("Preserve first baseline; apply only once.");
                WriteManifests("before");
                File.WriteAllLines(Output+"/room_collision_historical_rows.txt",RoomCollisionRows().OrderBy(p=>p.Key).Select(p=>p.Value));
                var oldOwned=new List<string>();var screenOwned=new List<string>();var dresserOwned=new List<string>();var rearrangedOwned=new List<string>();var bedOwned=new List<string>();var homes=Homes();
                for(int i=0;i<8;i++)
                {
                    var spot=Spot(i+1);
                    foreach(var c in spot.GetComponentsInChildren<Collider>(true)){oldOwned.Add(Id(c));c.enabled=false;}
                    var wardrobe=spot.transform.Find("Bedroom closet cabinetry");if(wardrobe)wardrobe.gameObject.SetActive(false);
                    var screen=homes[i].GetComponentsInChildren<LODGroup>().FirstOrDefault(g=>g.name.StartsWith("screen — "));
                    if(screen){screenOwned.AddRange(screen.GetComponentsInChildren<Collider>(true).Select(Id));screen.transform.localPosition=new Vector3(6.35f,0,6.09f);}
                    if(i==6)
                    {
                        var dresser=homes[i].GetComponentsInChildren<LODGroup>().Single(g=>g.name.StartsWith("dresser — "));
                        dresserOwned.AddRange(dresser.GetComponentsInChildren<Collider>(true).Select(Id));
                        dresser.transform.localPosition=new Vector3(8.55f,0,9.10f);
                        var bed=homes[i].GetComponentsInChildren<LODGroup>().Single(g=>g.name.StartsWith("bed — "));
                        bedOwned.AddRange(bed.GetComponentsInChildren<Collider>(true).Select(Id));rearrangedOwned.AddRange(bedOwned);bed.transform.localPosition=new Vector3(6.28f,0,8.40f);bed.transform.localScale=Vector3.one*.9f;
                        var night=homes[i].GetComponentsInChildren<LODGroup>().FirstOrDefault(g=>g.name.StartsWith("nightstand — "));
                        if(night)
                        {
                            var oldNight=night.transform.position;var lamp=homes[i].GetComponentsInChildren<LODGroup>().Where(g=>g.name.StartsWith("table_lamp — ")).OrderBy(g=>(g.transform.position-oldNight).sqrMagnitude).FirstOrDefault();
                            rearrangedOwned.AddRange(night.GetComponentsInChildren<Collider>(true).Select(Id));if(lamp)rearrangedOwned.AddRange(lamp.GetComponentsInChildren<Collider>(true).Select(Id));
                            night.transform.localPosition=new Vector3(7.30f,0,9.65f);var delta=night.transform.position-oldNight;if(lamp)lamp.transform.position+=delta;
                            var polish=GameObject.Find("08 Flint interior finishes and lighting").transform.GetChild(i);var glow=polish.GetComponentsInChildren<Light>().Where(l=>l.name=="Warm table lamp glow").OrderBy(l=>(l.transform.position-oldNight).sqrMagnitude).FirstOrDefault();
                            if(glow&&(glow.transform.position-oldNight).sqrMagnitude<3f)glow.transform.position+=delta;
                        }
                    }
                    Build(homes[i],spot,i);
                }
                if(oldOwned.Count!=64)throw new InvalidOperationException("Expected exactly64superseded wardrobe colliders.");
                File.WriteAllLines(Output+"/authorized_disabled_colliders.txt",oldOwned.OrderBy(x=>x));
                File.WriteAllLines(Output+"/authorized_screen_colliders.txt",screenOwned.OrderBy(x=>x));
                File.WriteAllLines(Output+"/authorized_dresser_colliders.txt",dresserOwned.OrderBy(x=>x));
                File.WriteAllLines(Output+"/authorized_home07_rearranged_colliders.txt",rearrangedOwned.OrderBy(x=>x));
                File.WriteAllLines(Output+"/authorized_home07_bed_colliders.txt",bedOwned.OrderBy(x=>x));
                Physics.SyncTransforms();EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());AssetDatabase.SaveAssets();
                ValidateAndCaptureExisting();
            }
            catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
        }

        static void Build(Transform home,HidingSpotInteractable spot,int i)
        {
            int n=i+1;float front=Front[i],north=North[i],width=Width[i],doorZ=DoorCentre[i],low=doorZ-width/2,high=doorZ+width/2;
            var frame=Group(spot.transform,Structure);frame.SetPositionAndRotation(home.position,home.rotation);
            var wall=Finish("Flint_PaintedPlaster",n);var paint=Finish("Flint_Trim",n);var wood=Finish(i==6?"Flint_DHI_walnut":"Flint_DHI_oak_joinery",n);
            Wall(frame,"Closet full-height north return",new Vector3((front+9)/2,Height/2,north),new Vector3(9-front,Height,Thickness),wall,paint);
            Wall(frame,"Closet west wall south pier",new Vector3(front,Height/2,(South+low)/2),new Vector3(Thickness,Height,low-South),wall,paint);
            Wall(frame,"Closet west wall north pier",new Vector3(front,Height/2,(high+north)/2),new Vector3(Thickness,Height,north-high),wall,paint);
            Wall(frame,"Closet doorway lintel",new Vector3(front,(Height+2.18f)/2,doorZ),new Vector3(Thickness,Height-2.18f,width),wall,paint);
            // The modular shell has exterior openings; close the closet rear while retaining whole existing windows.
            if(i==4||i==6)
            {
                float windowLow=i==4?6.7f:7.1f,windowHigh=i==4?7.7f:8.1f;
                Wall(frame,"Closet back wall south window pier",new Vector3(8.90f,Height/2,(South+windowLow)/2),new Vector3(.10f,Height,windowLow-South),wall,paint);
                Wall(frame,"Closet back wall north window pier",new Vector3(8.90f,Height/2,(windowHigh+north)/2),new Vector3(.10f,Height,north-windowHigh),wall,paint);
                Wall(frame,"Closet wall below retained window",new Vector3(8.90f,.35f,(windowLow+windowHigh)/2),new Vector3(.10f,.70f,windowHigh-windowLow),wall,paint);
                Wall(frame,"Closet wall above retained window",new Vector3(8.90f,(2.2f+Height)/2,(windowLow+windowHigh)/2),new Vector3(.10f,Height-2.2f,windowHigh-windowLow),wall,paint);
            }
            else Wall(frame,"Closet full-height back wall",new Vector3(8.90f,Height/2,(South+north)/2),new Vector3(.10f,Height,north-South),wall,paint);
            Box(frame,"Closet floor finish",new Vector3((front+.07f+8.93f)/2,.007f,(South+north-.065f)/2),new Vector3(8.93f-front-.07f,.01f,north-.065f-South),wood);
            Box(frame,"Closet ceiling finish",new Vector3((front+.07f+8.93f)/2,2.556f,(South+north-.065f)/2),new Vector3(8.93f-front-.07f,.018f,north-.065f-South),Finish("Flint_Ceiling",n));
            foreach(float z in new[]{low-.035f,high+.035f})Box(frame,"Closet door jamb",new Vector3(front,1.09f,z),new Vector3(.13f,2.18f,.055f),paint,true);
            Box(frame,"Closet door header",new Vector3(front,2.19f,doorZ),new Vector3(.20f,.09f,width+.14f),paint,true);
            foreach(int side in new[]{-1,1})
            {
                foreach(float z in new[]{low-.06f,high+.06f})Box(frame,"Door opening architrave",new Vector3(front+side*.087f,1.1f,z),new Vector3(.035f,2.2f,.065f),paint);
                Box(frame,"Door architrave top",new Vector3(front+side*.087f,2.23f,doorZ),new Vector3(.035f,.08f,width+.19f),paint);
            }
            var inside=Group(spot.transform,"Closet physical hiding volume");inside.SetPositionAndRotation(home.position,home.rotation);
            var volume=inside.gameObject.AddComponent<BoxCollider>();volume.isTrigger=true;
            volume.center=new Vector3((front+.12f+8.86f)/2,1.02f,(South+.06f+north-.12f)/2);
            volume.size=new Vector3(8.86f-front-.12f,1.96f,north-.12f-South-.06f);
            spot.accessVolume=volume;spot.spotDisplayName=$"House {n:00} bedroom closet";
            spot.entryPoint.position=home.TransformPoint(new Vector3(6.9f,.1f,EntryZ[i]));spot.hiddenPoint.position=home.TransformPoint(new Vector3(HiddenX[i],.1f,doorZ));
            GameObject.Find($"LockerExit_House {n:00} utility locker").transform.position=spot.entryPoint.position;
            var doorFrame=Group(frame,"Physical closet door / "+Style[i]);doorFrame.localPosition=new Vector3(front+.075f,0,doorZ);doorFrame.localRotation=Quaternion.Euler(0,-90,0);
            var door=doorFrame.gameObject.AddComponent<BuiltInClosetDoor>();door.hidingSpot=spot;door.openingWidth=width;door.doorStyle=Style[i];
            bool pair=i==1||i==4||i==6||i==7;int count=pair?2:1;
            door.leafPivots=new Transform[count];door.closedYaw=new float[count];door.openYaw=new float[count];
            var doorFinish=i==2||i==4||i==6?wood:paint;
            for(int leaf=0;leaf<count;leaf++)
            {
                float leafWidth=width/count;
                var pivot=Group(doorFrame,leaf==0?"Left hinge":"Right hinge");pivot.localPosition=new Vector3(leaf==0?-width/2:width/2,0,0);
                door.leafPivots[leaf]=pivot;door.closedYaw[leaf]=leaf==0?0:180;door.openYaw[leaf]=leaf==0?90:-90;
                DoorLeaf(pivot,leafWidth,doorFinish,wood,Style[i].Contains("louvred"),i==3?3:2);
                if(pair&&leaf==0)Box(pivot,"Overlapping door meeting stop",new Vector3(leafWidth-.005f,1.075f,.055f),new Vector3(.060f,2.10f,.018f),doorFinish,true,false);
                foreach(var t in pivot.GetComponentsInChildren<Transform>())t.gameObject.isStatic=false;
            }
            door.PreviewPose(false);
            var interaction=Group(doorFrame,"Door interaction approach").gameObject.AddComponent<BoxCollider>();interaction.isTrigger=true;interaction.center=new Vector3(0,1.06f,.14f);interaction.size=new Vector3(width,2.12f,.30f);
            bool windowInside=i==4||i==6;
            Box(frame,"Upper closet shelf",windowInside?new Vector3((front+9)/2,2.35f,6.21f):new Vector3(8.70f,2.35f,(South+north)/2),windowInside?new Vector3(9-front-.12f,.055f,.46f):new Vector3(.46f,.055f,north-South-.18f),wood);
            for(int b=0;b<2;b++)Box(frame,"Stored box on shelf",windowInside?new Vector3(front+.24f+b*.36f,2.45f,6.20f):new Vector3(8.69f,2.45f,South+.25f+b*.38f),new Vector3(.27f,.15f,.26f),Finish(b==1?"Flint_DHI_linen":"Flint_DHI_counter",n));
            if(i==6){BuildHome07Clothing(frame);return;}
            var rail=GameObject.CreatePrimitive(PrimitiveType.Cylinder);rail.name="Clothes hanging rail";UnityEngine.Object.DestroyImmediate(rail.GetComponent<Collider>());rail.transform.SetParent(frame,false);
            rail.transform.localPosition=windowInside?new Vector3((front+9)/2,1.93f,6.08f):new Vector3(8.76f,1.93f,(South+north)/2);rail.transform.localRotation=windowInside?Quaternion.Euler(0,0,90):Quaternion.Euler(90,0,0);rail.transform.localScale=new Vector3(.025f,(windowInside?9-front-.12f:north-South-.25f)/2,.025f);rail.GetComponent<Renderer>().sharedMaterial=Metal;
            int clothes=windowInside?2:3;
            for(int cloth=0;cloth<clothes;cloth++)
            {
                float z=South+.30f+cloth*(north-South-.60f)/(clothes-1);float x=front+.30f+cloth*.33f;var fabric=Finish(cloth%2==0?"Flint_DHI_navy":"Flint_DHI_linen",n);
                Box(frame,"Hanging clothing body",windowInside?new Vector3(x,1.47f,6.065f):new Vector3(8.79f,1.47f,z),windowInside?new Vector3(.24f,.65f,.075f):new Vector3(.075f,.65f,.24f),fabric);
                foreach(int side in new[]{-1,1})
                {var sleeve=Box(frame,"Hanging clothing sleeve",windowInside?new Vector3(x+side*.155f,1.66f,6.065f):new Vector3(8.79f,1.66f,z+side*.155f),windowInside?new Vector3(.13f,.25f,.075f):new Vector3(.075f,.25f,.13f),fabric);sleeve.transform.localRotation=windowInside?Quaternion.Euler(0,0,side*23):Quaternion.Euler(side*23,0,0);}
                Box(frame,"Clothes hanger hook",windowInside?new Vector3(x,1.86f,6.065f):new Vector3(8.79f,1.86f,z),new Vector3(.016f,.115f,.018f),Metal);
            }
        }

        // Thin hanging fabric fits the solid rear-wall segment before the retained window.
        // Moving it behind the entire leaf sweep avoids the intermediate-angle handle intersection.
        static void BuildHome07Clothing(Transform frame)
        {
            var rail=GameObject.CreatePrimitive(PrimitiveType.Cylinder);rail.name="Clothes hanging rail";UnityEngine.Object.DestroyImmediate(rail.GetComponent<Collider>());rail.transform.SetParent(frame,false);
            rail.transform.localPosition=new Vector3(8.815f,1.93f,6.5625f);rail.transform.localRotation=Quaternion.Euler(90,0,0);rail.transform.localScale=new Vector3(.025f,1.025f/2,.025f);rail.GetComponent<Renderer>().sharedMaterial=Metal;
            for(int cloth=0;cloth<2;cloth++)
            {
                float z=cloth==0?6.30f:6.825f;var fabric=Finish(cloth==0?"Flint_DHI_navy":"Flint_DHI_linen",7);
                Box(frame,"Hanging clothing body",new Vector3(8.815f,1.47f,z),new Vector3(.035f,.65f,.24f),fabric);
                foreach(int side in new[]{-1,1})
                {
                    var sleeve=Box(frame,"Hanging clothing sleeve",new Vector3(8.815f,1.66f,z+side*.15f),new Vector3(.035f,.25f,.12f),fabric);
                    sleeve.transform.localRotation=Quaternion.Euler(side*23,0,0);
                }
                Box(frame,"Clothes hanger hook",new Vector3(8.815f,1.86f,z),new Vector3(.016f,.115f,.018f),Metal);
            }
        }

        static void DoorLeaf(Transform pivot,float width,Material finish,Material wood,bool louvred,int panels)
        {
            Box(pivot,"Solid moving closet leaf",new Vector3(width/2,1.075f,0),new Vector3(width-.025f,2.10f,.067f),louvred?wood:finish,true,false);
            foreach(int side in new[]{-1,1})
            {
                foreach(float x in new[]{.045f,width-.045f})Box(pivot,"Door stile",new Vector3(x,1.075f,side*.040f),new Vector3(.07f,2.10f,.025f),finish);
                foreach(float y in new[]{.065f,2.085f})Box(pivot,"Door top and bottom rail",new Vector3(width/2,y,side*.040f),new Vector3(width-.14f,.075f,.025f),finish);
                if(louvred)
                    for(int s=0;s<22;s++)Box(pivot,"Closet louvre",new Vector3(width/2,.15f+s*.09f,side*.045f),new Vector3(width-.16f,.050f,.03f),finish);
                else
                    for(int p=0;p<panels;p++)
                    {
                        float ph=1.90f/panels;float y=.14f+ph*(p+.5f);
                        Box(pivot,"Raised door panel",new Vector3(width/2,y,side*.043f),new Vector3(width-.22f,ph-.13f,.027f),finish);
                    }
                Box(pivot,"Door handle backplate",new Vector3(width-.13f,1.025f,side*.061f),new Vector3(.055f,.12f,.025f),Metal);
                Box(pivot,"Door handle lever",new Vector3(width-.18f,1.025f,side*.087f),new Vector3(.16f,.027f,.042f),Metal);
            }
        }

        static void Wall(Transform parent,string name,Vector3 at,Vector3 size,Material wall,Material trim)
        {
            Box(parent,name,at,size,wall,true);
            bool alongX=size.x>size.z;
            if(at.y-size.y/2<.02f)
                foreach(int side in new[]{-1,1})Box(parent,name+" baseboard",at+Vector3.up*(.065f-at.y)+(alongX?Vector3.forward:Vector3.right)*side*.079f,alongX?new Vector3(size.x,.13f,.025f):new Vector3(.025f,.13f,size.z),trim);
            if(at.y+size.y/2>2.56f)
                foreach(int side in new[]{-1,1})Box(parent,name+" ceiling cornice",at+Vector3.up*(2.535f-at.y)+(alongX?Vector3.forward:Vector3.right)*side*.079f,alongX?new Vector3(size.x,.07f,.025f):new Vector3(.025f,.07f,size.z),trim);
        }

        static GameObject Box(Transform parent,string name,Vector3 at,Vector3 size,Material material,bool solid=false,bool makeStatic=true)
        {
            var go=GameObject.CreatePrimitive(PrimitiveType.Cube);go.name=name;go.transform.SetParent(parent,false);go.transform.localPosition=at;go.transform.localScale=size;go.isStatic=makeStatic;
            if(!solid)UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
            string key="Metric_"+string.Join("_",new[]{size.x,size.y,size.z}.Select(f=>f.ToString("F4",CultureInfo.InvariantCulture).Replace('.','_')));
            if(!meshes.TryGetValue(key,out var mesh))
            {
                string path=MeshFolder+"/"+key+".asset";mesh=AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if(!mesh)
                {
                    mesh=UnityEngine.Object.Instantiate(go.GetComponent<MeshFilter>().sharedMesh);mesh.name=key;var v=mesh.vertices;var normals=mesh.normals;var uv=new Vector2[v.Length];
                    for(int j=0;j<v.Length;j++){var p=Vector3.Scale(v[j],size);var n=normals[j];uv[j]=Mathf.Abs(n.y)>.5f?new Vector2(p.x,p.z):Mathf.Abs(n.x)>.5f?new Vector2(p.z,p.y):new Vector2(p.x,p.y);}
                    mesh.uv=uv;mesh.RecalculateTangents();AssetDatabase.CreateAsset(mesh,path);
                }
                meshes[key]=mesh;
            }
            go.GetComponent<MeshFilter>().sharedMesh=mesh;go.GetComponent<Renderer>().sharedMaterial=material;return go;
        }

        public static void ValidateAndCaptureExisting()
        {
            var validationError=ValidateSavedSceneCore();
            // The historical combined entry is retained, but the bounded v7 runner uses
            // separate validation/capture processes to avoid their combined memory peak.
            try{ScheduleCaptures(validationError);}catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
        }

        static Exception ValidateSavedSceneCore()
        {
            Exception validationError=null;
            try
            {
                EditorSceneManager.OpenScene(DetroitNeighborhoodBuilder.ScenePath,OpenSceneMode.Single);
                DetroitNeighborhoodBuilder.Validate();DetroitWildernessBuilder.ValidatePerimeter();DetroitPolishBuilder.ValidateDestinations();
                DetroitHouseholdDressingBuilder.ValidateFurnishing(68);DetroitHouseholdDressingBuilder.ValidateHouseholdContents();
                // The one expressly moved dresser is an affected collider; all other historical rows remain exact.
                // Preserve the historical baseline file and derive this task's explicit expected delta separately.
                var dresserIds=new HashSet<string>(File.ReadAllLines(Output+"/authorized_dresser_colliders.txt"));
                var currentRoom=RoomCollisionRows();
                var expectedRoom=File.ReadAllLines(Output+"/room_collision_historical_rows.txt").Select(line=>
                {var id=line.Split(' ')[0];return dresserIds.Contains(id)?currentRoom[id]:line;}).OrderBy(s=>s).ToArray();
                File.WriteAllLines(Output+"/room_collision_expected_with_named_dresser_delta.txt",expectedRoom);
                string expectedHash;
                using(var hash=SHA256.Create())expectedHash=BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(string.Join("\n",expectedRoom)))).Replace("-","").ToLowerInvariant();
                File.WriteAllText(Output+"/room_collision_expected_with_named_dresser_delta.sha256",expectedHash);
                typeof(DetroitInteriorRoomLayoutBuilder).GetMethod("ValidateRooms",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,new object[]{File.ReadAllLines("../Porting/DetroitNeighborhood/InteriorLayoutFix/original_network_ids.txt"),expectedHash});
                Directory.CreateDirectory(Output+"/gates");
                foreach(string rel in new[]{"validation.txt","Wilderness/containment_validation.txt","Polish/destinations.txt","Furnishing/furniture_routes.txt","Furnishing/household_contents.txt","InteriorLayoutFix/room_layout_validation.txt"})File.Copy("../Porting/DetroitNeighborhood/"+rel,Output+"/gates/"+rel.Replace('/','_'),true);
                ValidateClosets();
            }
            catch(Exception e){validationError=e;Debug.LogException(e);}
            try{WriteManifests("after");}catch(Exception e){validationError=e;Debug.LogException(e);}
            return validationError;
        }

        static string HashFile(string path)
        {
            using(var stream=File.OpenRead(path))using(var hash=SHA256.Create())return BitConverter.ToString(hash.ComputeHash(stream)).Replace("-","").ToLowerInvariant();
        }

        static string[] NativeValidationPins()=>new[]{
            "scene "+HashFile(DetroitNeighborhoodBuilder.ScenePath),
            "builder "+HashFile("Assets/_Project/Scripts/Editor/DetroitBuiltInClosetBuilder.cs"),
            "door "+HashFile("Assets/_Project/Scripts/Interaction/BuiltInClosetDoor.cs"),
            "hiding "+HashFile("Assets/_Project/Scripts/Interaction/HidingSpotInteractable.cs"),
            "probe "+HashFile("Assets/_Project/Scripts/Networking/PortReviewProbe.cs"),
            "tests "+HashFile("Assets/_Project/Scripts/Editor/BuiltInClosetAccessTests.cs"),
            "bundle "+HashFile(Output+"/staged_bundle.json")};

        public static void ValidateOnlySaved()
        {
            try
            {
                if(File.Exists(Output+"/native_validation_pin.txt"))throw new InvalidOperationException("Preserve prior validation pins before a fresh run.");
                var error=ValidateSavedSceneCore();if(error!=null)throw new InvalidOperationException("Full native validation failed.",error);
                File.WriteAllLines(Output+"/native_validation_pin.txt",NativeValidationPins());
                Debug.Log("[DetroitBuiltInClosets] Full original and new strict native gates passed in validation-only process.");EditorApplication.Exit(0);
            }
            catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
        }

        [Serializable]sealed class NativeRunExit
        {
            public int actual_exit;
            public bool aborted;
            public string unexpected_failure;
        }

        public static void CaptureOnlyValidated()
        {
            try
            {
                var args=Environment.GetCommandLineArgs();int index=Array.IndexOf(args,"-closetValidationExit");
                if(index<0||index+1>=args.Length)throw new InvalidOperationException("Capture requires a successful owned validation exit record.");
                var exit=new NativeRunExit{actual_exit=int.MinValue,aborted=true,unexpected_failure="missing exit fields"};
                JsonUtility.FromJsonOverwrite(File.ReadAllText(args[index+1]),exit);
                if(exit==null||exit.actual_exit!=0||exit.aborted||!string.IsNullOrEmpty(exit.unexpected_failure))throw new InvalidOperationException("Validation process did not exit successfully.");
                if(!File.ReadAllLines(Output+"/native_validation_pin.txt").SequenceEqual(NativeValidationPins()))throw new InvalidOperationException("Saved scene, staged builder/runtime or bundle differs from validated pins.");
                EditorSceneManager.OpenScene(DetroitNeighborhoodBuilder.ScenePath,OpenSceneMode.Single);
                if(!File.ReadAllLines(Output+"/native_validation_pin.txt").SequenceEqual(NativeValidationPins()))throw new InvalidOperationException("Validation pins changed while opening capture scene.");
                ScheduleCaptures(null);
            }
            catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
        }

        public static void RepairHome07HingeAndValidate()
        {
            try
            {
                EditorSceneManager.OpenScene(DetroitNeighborhoodBuilder.ScenePath,OpenSceneMode.Single);
                var door=Spot(7).GetComponentInChildren<BuiltInClosetDoor>();
                door.leafPivots[0].localPosition=new Vector3(-door.openingWidth/2,0,0);door.closedYaw[0]=0;door.openYaw[0]=-90;door.PreviewPose(false);
                Physics.SyncTransforms();EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());ValidateAndCaptureExisting();
            }
            catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
        }

        // Staged v6 entry point: preserve the existing child NetworkBehaviour/NetworkObject.
        // Only its generated leaves and nine generated hanging decorations are replaced.
        public static void RepairHome07PairedAndValidate()
        {
            try
            {
                EditorSceneManager.OpenScene(DetroitNeighborhoodBuilder.ScenePath,OpenSceneMode.Single);
                var spot=Spot(7);var frame=spot.transform.Find(Structure);var door=spot.GetComponentInChildren<BuiltInClosetDoor>();
                if(!frame||!door||door.leafPivots.Length!=1||Mathf.Abs(door.openingWidth-1.20f)>.001f||Mathf.Abs(door.openYaw[0]+90)>.001f)
                    throw new InvalidOperationException("V6 repair requires the preserved v5 single outward Home07 door.");
                string doorId=Id(door),spotId=Id(spot);var left=door.leafPivots[0];
                foreach(var child in left.Cast<Transform>().ToArray())UnityEngine.Object.DestroyImmediate(child.gameObject);
                left.localPosition=new Vector3(-.60f,0,0);left.localRotation=Quaternion.identity;
                var right=Group(door.transform,"Right hinge");right.localPosition=new Vector3(.60f,0,0);right.localRotation=Quaternion.Euler(0,180,0);
                var wood=Finish("Flint_DHI_walnut",7);
                foreach(var pivot in new[]{left,right})DoorLeaf(pivot,.60f,wood,wood,false,2);
                Box(left,"Overlapping door meeting stop",new Vector3(.595f,1.075f,.055f),new Vector3(.060f,2.10f,.018f),wood,true,false);
                door.transform.localPosition=new Vector3(Front[6]+.075f,0,DoorCentre[6]);
                door.transform.name="Physical closet door / "+Style[6];door.doorStyle=Style[6];
                door.leafPivots=new[]{left,right};door.closedYaw=new[]{0f,180f};door.openYaw=new[]{90f,-90f};
                foreach(var pivot in door.leafPivots)foreach(var t in pivot.GetComponentsInChildren<Transform>())t.gameObject.isStatic=false;
                foreach(var t in frame.Cast<Transform>().Where(t=>IsHangingDecoration(t.name)).ToArray())UnityEngine.Object.DestroyImmediate(t.gameObject);
                BuildHome07Clothing(frame);door.PreviewPose(false);Physics.SyncTransforms();
                if(Id(door)!=doorId||Id(spot)!=spotId||UnityEngine.Object.FindObjectsByType<NetworkObject>().Length!=68)
                    throw new InvalidOperationException("Repair changed a retained network component identity.");
                EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());AssetDatabase.SaveAssets();
                ValidateAndCaptureExisting();
            }
            catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
        }

        static bool IsHangingDecoration(string name)=>name=="Clothes hanging rail"||name=="Hanging clothing body"||name=="Hanging clothing sleeve"||name=="Clothes hanger hook";

        static void ValidateClosets()
        {
            checks.Clear();failures.Clear();Physics.SyncTransforms();var homes=Homes();
            Check(UnityEngine.Object.FindObjectsByType<NetworkObject>().Length==68,"68originalNetworkObjects, no added/nested closet NetworkObject");
            Check(UnityEngine.Object.FindObjectsByType<DoorInteractable>().Length==33,"All33existing door interactables retained");
            Check(UnityEngine.Object.FindObjectsByType<BuiltInClosetDoor>().Length==8,"Eight additional actual closet door assemblies");
            Check(UnityEngine.Object.FindObjectsByType<BuiltInClosetDoor>().Sum(d=>d.leafPivots.Length)==12,"Twelve new moving leaves: four single and four double doors");
            var actor=new GameObject("Temporary actual F-interaction and traversal actor");
            Group(actor.transform,"HunterVisual");Group(actor.transform,"SurvivorVisual");
            var player=actor.AddComponent<NetworkPlayerCharacter>();var controller=actor.GetComponent<CharacterController>();controller.height=1.8f;controller.radius=.38f;controller.center=Vector3.up*.9f;controller.skinWidth=.04f;controller.stepOffset=.3f;
            var bestMethod=typeof(NetworkPlayerCharacter).GetMethod("FindBestInteractable",BindingFlags.Instance|BindingFlags.NonPublic);
            try
            {
                for(int i=0;i<8;i++)
                {
                    var home=homes[i];var spot=Spot(i+1);var frame=spot.transform.Find(Structure);var door=spot.GetComponentInChildren<BuiltInClosetDoor>();string label=$"Home {i+1:00} built-in closet / ";
                    door.PreviewPose(false);Physics.SyncTransforms();
                    Check(frame&&door&&spot.accessVolume&&spot.accessVolume.isTrigger,label+"architectural room, operable door and dedicated interior hiding volume");
                    Check(spot.GetComponent<NetworkObject>()&&door.GetComponentInParent<NetworkObject>()==spot.GetComponent<NetworkObject>()&&!door.GetComponent<NetworkObject>(),label+"new door behaviour belongs to retained hiding NetworkObject");
                    Check(door.leafPivots.Length==((i==1||i==4||i==6||i==7)?2:1)&&Mathf.Abs(door.openingWidth-Width[i])<.001f,label+"intended distinct opening width and single/paired style");
                    Check(spot.spotDisplayName==$"House {i+1:00} bedroom closet",label+"correct closet interaction name");
                    Check(GameplayPhysics.CanOccupy(spot.entryPoint.position,1.8f,.38f,null),label+"safe external entry/exit capsule");
                    Check(GameplayPhysics.CanOccupy(spot.hiddenPoint.position,1.8f,.38f,null),label+"actual empty standing space inside room");
                    var fullFeet=spot.hiddenPoint.position;Check(Physics.OverlapCapsule(fullFeet+Vector3.up*.42f,fullFeet+Vector3.up*1.40f,.38f,~0,QueryTriggerInteraction.Ignore).Length==0,label+"full unshrunk0.38m radius capsule clears actual interior walls");
                    Check(Supported(spot.hiddenPoint.position,home.position.y)&&Supported(spot.entryPoint.position,home.position.y),label+"interior and exit have actual floor support");
                    Check(spot.GetComponentsInChildren<Collider>(true).Where(c=>File.ReadAllLines(Output+"/authorized_disabled_colliders.txt").Contains(Id(c))).All(c=>!c.enabled),label+"superseded solid cabinet colliders disabled");
                    var north=frame.Find("Closet full-height north return").GetComponent<BoxCollider>();
                    Check(Mathf.Abs(north.transform.localPosition.y+north.transform.localScale.y/2-Height)<.001f&&Mathf.Abs(north.transform.localPosition.y-north.transform.localScale.y/2)<.001f,label+"partition is floor-to-ceiling architecture");
                    foreach(var p in new[]{new Vector3(HiddenX[i],1.0f,DoorCentre[i]),new Vector3(HiddenX[i],1.95f,DoorCentre[i])})
                        foreach(var target in new[]{new Vector3(6.8f,p.y,DoorCentre[i]),new Vector3(HiddenX[i],p.y,North[i]+.25f),new Vector3(HiddenX[i],p.y,5.7f),new Vector3(9.2f,p.y,DoorCentre[i])})
                            Check(Physics.Linecast(home.TransformPoint(p),home.TransformPoint(target),~0,QueryTriggerInteraction.Ignore),label+"closed room encloses sightline at "+p+" toward "+target);
                    var entry=spot.entryPoint.position;var hidden=spot.hiddenPoint.position;
                    float closedTravel=Travel(controller,entry,hidden);
                    float outsidePlane=Vector3.Dot(controller.transform.position-door.transform.position,door.transform.forward);
                    Check(outsidePlane>=.28f&&closedTravel<Vector3.Distance(entry,hidden)-.25f,label+"closed physical door stops actual CharacterController outside its plane ("+outsidePlane.ToString("F3")+"m)");
                    door.PreviewPose(true);Physics.SyncTransforms();
                    Check(Travel(controller,entry,hidden)>Vector3.Distance(entry,hidden)-.16f,label+"open door allows actual CharacterController into closet");
                    Check(Travel(controller,hidden,entry)>Vector3.Distance(entry,hidden)-.16f,label+"open door allows actual CharacterController back to bedroom");
                    controller.enabled=false;actor.transform.position=entry;Physics.SyncTransforms();
                    Check(!spot.CanInteract(player),label+"outside survivor cannot hide through closed/side walls");
                    Check(ReferenceEquals(bestMethod.Invoke(player,new object[]{0f}),door),label+"actual nearest F target outside is closet door");
                    actor.transform.position=hidden;Physics.SyncTransforms();
                    Check(spot.CanInteract(player),label+"survivor physically inside can hide");
                    Check(ReferenceEquals(bestMethod.Invoke(player,new object[]{0f}),spot),label+"actual nearest F target inside is hiding spot");
                    actor.transform.position=home.TransformPoint(new Vector3(8.15f,.1f,North[i]+.35f));Physics.SyncTransforms();
                    Check(!spot.CanInteract(player)&&!door.CanInteract(player),label+"side-wall approach cannot hide or operate door");
                    ValidateStandingEntrySweep(player,controller,door,bestMethod,label);
                    if(i==6)ValidateHome07Clothing(frame,door,hidden,label);
                    foreach(var p in new[]{new Vector3(6.25f,.06f,7),new Vector3(6.9f,.06f,6.95f),new Vector3(4.5f,.06f,8.7f),new Vector3(2.95f,.06f,8.5f)})Check(GameplayPhysics.CanOccupy(home.TransformPoint(p),1.8f,.38f,null),label+"bedroom/bath/rear-hall circulation at "+p);
                    if(i==6)
                    {
                        var path=new[]{new Vector3(7.42f,.1f,7.8f),new Vector3(7.42f,.1f,8.8f),new Vector3(7.85f,.1f,8.8f)};
                        foreach(var p in path)Check(GameplayPhysics.CanOccupy(home.TransformPoint(p),1.8f,.38f,null),label+"retained dresser/bedside circulation at "+p);
                        for(int k=1;k<path.Length;k++)Check(Travel(controller,home.TransformPoint(path[k-1]),home.TransformPoint(path[k]))>Vector3.Distance(path[k-1],path[k])-.08f,label+"actual retained dresser route segment "+k);
                    }
                    foreach(var wall in frame.GetComponentsInChildren<BoxCollider>().Where(c=>!c.isTrigger&&!c.GetComponentInParent<BuiltInClosetDoor>()))
                    {
                        var extents=wall.bounds.extents-Vector3.one*.003f;
                        var overlap=Physics.OverlapBox(wall.bounds.center,extents,Quaternion.identity,~0,QueryTriggerInteraction.Ignore).Where(c=>c!=wall&&c.GetComponentInParent<LODGroup>()).Select(c=>c.GetComponentInParent<LODGroup>().name).Distinct().ToArray();
                        Check(overlap.Length==0,label+"new wall/frame avoids retained furniture: "+wall.name+" "+string.Join(",",overlap));
                        Check(!Physics.OverlapBox(wall.bounds.center,extents,Quaternion.identity,~0,QueryTriggerInteraction.Ignore).Any(c=>c.name=="Window collision"),label+"new wall/frame does not cut an existing window: "+wall.name);
                    }
                    foreach(float fraction in new[]{0f,.25f,.5f,.75f,1f})
                    {
                        for(int leaf=0;leaf<door.leafPivots.Length;leaf++)door.leafPivots[leaf].localRotation=Quaternion.Euler(0,door.closedYaw[leaf]+door.openYaw[leaf]*fraction,0);
                        Physics.SyncTransforms();
                        foreach(var leaf in door.leafPivots)
                        {
                            var solid=leaf.GetComponentInChildren<BoxCollider>();var half=Vector3.Scale(solid.size,solid.transform.lossyScale)/2-Vector3.one*.004f;
                            var touches=Physics.OverlapBox(solid.transform.TransformPoint(solid.center),half,solid.transform.rotation,~0,QueryTriggerInteraction.Ignore).Where(c=>c!=solid).Select(c=>c.name).Distinct().ToArray();
                            Check(touches.Length==0,label+"moving door sweep clears walls/furniture/other leaf at "+fraction+" "+string.Join(",",touches));
                        }
                    }
                    door.PreviewPose(true);Physics.SyncTransforms();
                    Check(frame.GetComponentsInChildren<MeshRenderer>().All(r=>r.sharedMaterial&&r.sharedMaterial.shader.name=="Universal Render Pipeline/Lit"&&r.sharedMaterial.GetTexture("_BaseMap")),label+"existing PBR finish on every new architectural/door/clothing surface");
                    Check(frame.GetComponentsInChildren<MeshFilter>().All(f=>f.sharedMesh&&f.sharedMesh.tangents.Length==f.sharedMesh.vertexCount),label+"every new mesh has valid normal-map tangents");
                    var poseMethod=typeof(ProjectHollywood.Networking.PortReviewProbe).GetMethod("ResolveClosetPose",BindingFlags.Static|BindingFlags.NonPublic);
                    foreach(string point in new[]{"entry","inside","approach","side","park"})
                    {
                        try
                        {
                            var pose=(Vector3)poseMethod.Invoke(null,new object[]{door,0UL,point,actor.transform});
                            bool support=Physics.Raycast(pose+Vector3.up*.25f,Vector3.down,.75f,~0,QueryTriggerInteraction.Ignore);
                            bool clear=!Physics.OverlapCapsule(pose+Vector3.up*.42f,pose+Vector3.up*1.40f,.38f,~0,QueryTriggerInteraction.Ignore).Any(c=>!c.transform.IsChildOf(actor.transform));
                            Check(support&&clear,label+"DEV named fixture "+point+" has actual support and full0.38radius clearance");
                        }
                        catch(Exception e){Check(false,label+"DEV named fixture "+point+" / "+e.GetBaseException().Message);}
                    }
                    actor.transform.position=hidden;spot.accessVolume.enabled=false;
                    Check(!spot.CanInteract(player)&&!door.CanInteract(player),label+"disabled assigned access volume fails closed");spot.accessVolume.enabled=true;
                    spot.accessVolume.gameObject.SetActive(false);
                    Check(!spot.CanInteract(player)&&!door.CanInteract(player),label+"inactive assigned access volume fails closed");spot.accessVolume.gameObject.SetActive(true);
                    door.PreviewPose(false);Physics.SyncTransforms();
                }
                foreach(var spot in UnityEngine.Object.FindObjectsByType<HidingSpotInteractable>().Where(s=>!s.name.StartsWith("HidingSpot_House_")))
                {controller.enabled=false;actor.transform.position=spot.entryPoint.position;Physics.SyncTransforms();Check(spot.accessVolume==null&&spot.CanInteract(player),spot.name+" / original null-volume hiding access preserved");}
                var subject=Spot(1);var original=subject.accessVolume;var rotated=new GameObject("Temporary rotated/scaled exact access-volume test");
                try
                {
                    rotated.transform.position=subject.hiddenPoint.position-Vector3.up*.1f;rotated.transform.rotation=Quaternion.Euler(0,37,0);rotated.transform.localScale=new Vector3(1.2f,.9f,.7f);
                    var volume=rotated.AddComponent<BoxCollider>();volume.isTrigger=true;volume.center=Vector3.up;volume.size=new Vector3(1,2,1.4f);subject.accessVolume=volume;
                    actor.transform.position=rotated.transform.TransformPoint(new Vector3(0,.1f,0));Physics.SyncTransforms();Check(subject.CanInteract(player),"Rotated/scaled volume accepts actual collider interior");
                    actor.transform.position=rotated.transform.TransformPoint(new Vector3(.75f,.1f,0));Physics.SyncTransforms();Check(!subject.CanInteract(player),"Rotated/scaled volume rejects world-AABB-only side point");
                }
                finally{subject.accessVolume=original;UnityEngine.Object.DestroyImmediate(rotated);}
            }
            catch(Exception e){Check(false,"Native validation exception: "+e.GetBaseException().Message);throw;}
            finally{UnityEngine.Object.DestroyImmediate(actor);Physics.SyncTransforms();File.WriteAllLines(Output+"/built_in_validation.txt",checks.Concat(new[]{"Failures: "+failures.Count}));}
            checks.Add("Failures: "+failures.Count);File.WriteAllLines(Output+"/built_in_validation.txt",checks);
            if(failures.Count!=0)throw new InvalidOperationException(string.Join("; ",failures));
        }

        static void ValidateStandingEntrySweep(NetworkPlayerCharacter player,CharacterController controller,BuiltInClosetDoor door,MethodInfo bestMethod,string label)
        {
            var entry=door.hidingSpot.entryPoint.position;float maxPush=0;int firstEntryIntersection=-1;
            controller.enabled=false;player.transform.position=entry;door.PreviewPose(false);controller.enabled=true;Physics.SyncTransforms();
            try
            {
                // The caller's real controller stands at the saved gameplay entry throughout.
                // Check the fixed raw entry capsule BEFORE Move can resolve a moving leaf overlap.
                for(int step=0;step<=90;step++)
                {
                    float fraction=step/90f;
                    for(int leaf=0;leaf<door.leafPivots.Length;leaf++)door.leafPivots[leaf].localRotation=Quaternion.Euler(0,door.closedYaw[leaf]+door.openYaw[leaf]*fraction,0);
                    Physics.SyncTransforms();
                    bool intersects=Physics.OverlapCapsule(entry+Vector3.up*.42f,entry+Vector3.up*1.40f,.38f,~0,QueryTriggerInteraction.Ignore)
                        .Any(c=>door.leafPivots.Any(p=>c.transform.IsChildOf(p)));
                    if(intersects&&firstEntryIntersection<0)firstEntryIntersection=step;
                    controller.Move(Vector3.down*.007f);var delta=player.transform.position-entry;
                    maxPush=Mathf.Max(maxPush,new Vector2(delta.x,delta.z).magnitude);
                }
                for(int settle=0;settle<30;settle++)
                {
                    controller.Move(Vector3.down*.007f);var delta=player.transform.position-entry;
                    maxPush=Mathf.Max(maxPush,new Vector2(delta.x,delta.z).magnitude);
                }
                Physics.SyncTransforms();
                Check(firstEntryIntersection<0,label+"complete animated leaf sweep avoids fixed full0.38radius entry capsule (first degree "+firstEntryIntersection+")");
                Check(maxPush<=.04f,label+"active CharacterController remains at entry during complete door animation (maximum horizontal push "+maxPush.ToString("F5")+"m)");
                Check(ReferenceEquals(bestMethod.Invoke(player,new object[]{0f}),door),label+"actual nearest F target remains closet door after active entry sweep");
            }
            finally{controller.enabled=false;door.PreviewPose(true);Physics.SyncTransforms();}
        }

        static void ValidateHome07Clothing(Transform frame,BuiltInClosetDoor door,Vector3 hidden,string label)
        {
            var renderers=frame.Cast<Transform>().Where(t=>IsHangingDecoration(t.name)).Select(t=>t.GetComponent<MeshRenderer>()).ToArray();
            Check(renderers.Length==9&&renderers.All(r=>r),label+"retains nine generated clothing and rail render pieces");
            var visualColliders=new HashSet<Collider>();var intersections=new List<string>();
            try
            {
                // Mesh-local boxes follow each rotated/scaled renderer, rather than its world AABB.
                // These temporary colliders are removed before manifests/capture and never saved.
                foreach(var renderer in renderers)
                {
                    var bounds=renderer.GetComponent<MeshFilter>().sharedMesh.bounds;
                    var collider=renderer.gameObject.AddComponent<BoxCollider>();collider.center=bounds.center;collider.size=bounds.size;
                    collider.hideFlags=HideFlags.HideAndDontSave;visualColliders.Add(collider);
                    Vector3 min=Vector3.one*float.PositiveInfinity,max=Vector3.one*float.NegativeInfinity;
                    foreach(int sx in new[]{-1,1})foreach(int sy in new[]{-1,1})foreach(int sz in new[]{-1,1})
                    {
                        var p=frame.InverseTransformPoint(renderer.transform.TransformPoint(bounds.center+Vector3.Scale(bounds.extents,new Vector3(sx,sy,sz))));
                        min=Vector3.Min(min,p);max=Vector3.Max(max,p);
                    }
                    Check(min.x>=8.79f&&max.x<=8.84f&&min.z>=6.03f&&max.z<=7.09f,label+"generated hanging visual stays in solid rear-wall segment before window: "+renderer.name);
                }
                Physics.SyncTransforms();
                var hiddenHits=Physics.OverlapCapsule(hidden+Vector3.up*.42f,hidden+Vector3.up*1.40f,.38f,~0,QueryTriggerInteraction.Ignore).Where(visualColliders.Contains).Select(c=>c.name).ToArray();
                Check(hiddenHits.Length==0,label+"raw0.38radius standing capsule clears actual rotated clothing visual boxes "+string.Join(",",hiddenHits));
                var moving=door.leafPivots.SelectMany(p=>p.GetComponentsInChildren<MeshRenderer>()).ToArray();
                for(int step=0;step<=90;step++)
                {
                    float fraction=step/90f;
                    for(int leaf=0;leaf<door.leafPivots.Length;leaf++)door.leafPivots[leaf].localRotation=Quaternion.Euler(0,door.closedYaw[leaf]+door.openYaw[leaf]*fraction,0);
                    Physics.SyncTransforms();
                    foreach(var renderer in moving)
                    {
                        var bounds=renderer.GetComponent<MeshFilter>().sharedMesh.bounds;var scale=renderer.transform.lossyScale;
                        var half=Vector3.Scale(bounds.extents,new Vector3(Mathf.Abs(scale.x),Mathf.Abs(scale.y),Mathf.Abs(scale.z)));
                        foreach(var hit in Physics.OverlapBox(renderer.transform.TransformPoint(bounds.center),half,renderer.transform.rotation,~0,QueryTriggerInteraction.Ignore).Where(visualColliders.Contains))
                            if(intersections.Count<12)intersections.Add(step+"deg "+renderer.name+" / "+hit.name);
                    }
                }
                Check(intersections.Count==0,label+"all rendered leaf panels/handles/meeting stop clear rotated clothing bounds throughout full sweep "+string.Join(",",intersections));
            }
            finally
            {
                foreach(var collider in visualColliders)if(collider)UnityEngine.Object.DestroyImmediate(collider);
                door.PreviewPose(true);Physics.SyncTransforms();
            }
        }

        static bool Supported(Vector3 feet,float floor)=>Physics.Raycast(feet+Vector3.up*.2f,Vector3.down,out var hit,.55f,~0,QueryTriggerInteraction.Ignore)&&Mathf.Abs(hit.point.y-floor)<.15f;
        static float Travel(CharacterController controller,Vector3 start,Vector3 end)
        {
            controller.enabled=false;controller.transform.position=start;controller.enabled=true;Physics.SyncTransforms();
            var delta=end-start;var forward=delta.normalized;for(int step=0;step<100;step++)controller.Move(delta/100+Vector3.down*.007f);
            float result=Vector3.Dot(controller.transform.position-start,forward);controller.enabled=false;return result;
        }

        static void WriteManifests(string suffix)
        {
            var rows=UnityEngine.Object.FindObjectsByType<Collider>(FindObjectsInactive.Include).Select(c=>
            {
                string shape=c is BoxCollider b?V(b.center)+V(b.size):c is MeshCollider m?Id(m.sharedMesh)+" "+m.convex+" "+m.cookingOptions:c is SphereCollider s?V(s.center)+s.radius.ToString("R",CultureInfo.InvariantCulture):c is CapsuleCollider a?V(a.center)+a.radius.ToString("R",CultureInfo.InvariantCulture)+" "+a.height.ToString("R",CultureInfo.InvariantCulture)+" "+a.direction:c is TerrainCollider t?Id(t.terrainData):EditorJsonUtility.ToJson(c);
                return Id(c)+" "+c.GetType().Name+" "+Pose(c.transform)+" enabled="+c.enabled+" trigger="+c.isTrigger+" active="+c.gameObject.activeSelf+" layer="+c.gameObject.layer+" contact="+c.contactOffset.ToString("R",CultureInfo.InvariantCulture)+" material="+Id(c.sharedMaterial)+" "+shape;
            }).OrderBy(x=>x);
            File.WriteAllLines(Output+"/physics_"+suffix+".txt",rows);
            File.WriteAllLines(Output+"/network_"+suffix+".txt",UnityEngine.Object.FindObjectsByType<NetworkObject>().Select(n=>Id(n)+" "+Pose(n.transform)+" "+new SerializedObject(n).FindProperty("GlobalObjectIdHash").uintValue).OrderBy(x=>x));
            File.WriteAllLines(Output+"/hiding_anchors_"+suffix+".txt",UnityEngine.Object.FindObjectsByType<HidingSpotInteractable>().Select(s=>Id(s)+" "+Pose(s.transform)+" entry="+Pose(s.entryPoint)+" hidden="+Pose(s.hiddenPoint)).OrderBy(x=>x));
            File.WriteAllLines(Output+"/markers_"+suffix+".txt",UnityEngine.Object.FindObjectsByType<Transform>().Where(t=>t.name.StartsWith("LockerExit_")||t.parent&&t.parent.name=="Household access checkpoints").Select(t=>Pose(t)+" "+t.name).OrderBy(x=>x));
        }

        static Dictionary<string,string> RoomCollisionRows()
        {
            var excluded=typeof(DetroitInteriorRoomLayoutBuilder).GetMethod("Excluded",BindingFlags.Static|BindingFlags.NonPublic);
            return UnityEngine.Object.FindObjectsByType<Collider>(FindObjectsInactive.Include).Where(c=>!(bool)excluded.Invoke(null,new object[]{c})).ToDictionary(Id,c=>
            {
                string shape=c is BoxCollider b?b.center.ToString("F5")+b.size.ToString("F5"):c is MeshCollider m?Id(m.sharedMesh)+m.convex:c.GetType().Name;
                return Id(c)+" "+c.enabled+" "+c.isTrigger+" "+c.transform.position.ToString("F5")+c.transform.rotation.ToString("F5")+c.transform.lossyScale.ToString("F5")+shape;
            });
        }

        static void ScheduleCaptures(Exception validationError)
        {
            string output=Output+"/after";Directory.CreateDirectory(output);if(Directory.GetFiles(output,"*.png").Length!=0)throw new InvalidOperationException("Require fresh captures.");
            int index=0;var files=new List<string>();double next=EditorApplication.timeSinceStartup+1.5;EditorUtility.UnloadUnusedAssetsImmediate();GC.Collect();
            EditorApplication.CallbackFunction tick=null;
            tick=()=>
            {
                EditorApplication.QueuePlayerLoopUpdate();if(EditorApplication.timeSinceStartup<next)return;
                try
                {
                    var home=Homes()[index];var door=Spot(index+1).GetComponentInChildren<BuiltInClosetDoor>();
                    foreach(bool open in new[]{false,true})
                    {
                        door.PreviewPose(open);Physics.SyncTransforms();string path=output+$"/Home_{index+1:00}_Closet_"+(open?"Open":"Closed")+".png";
                        Capture(path,home.TransformPoint(new Vector3(5.90f,1.65f,EntryZ[index])),home.TransformPoint(new Vector3(Front[index]+.45f,1.28f,DoorCentre[index])));files.Add(path);
                    }
                    door.PreviewPose(false);index++;EditorUtility.UnloadUnusedAssetsImmediate();GC.Collect();
                    if(index<8){next=EditorApplication.timeSinceStartup+1;return;}
                    EditorApplication.update-=tick;
                    if(files.Count!=16||files.Distinct().Count()!=16||files.Any(p=>!File.Exists(p)||new FileInfo(p).Length==0))throw new InvalidOperationException("All16fresh views required.");
                    File.WriteAllLines(Output+"/capture_completion.txt",new[]{"Images: 16","1280x720player-height architectural closet views, closed and open","Validation failures: "+(validationError==null?"0":"see retained native failure report"),"One house per yielded editor update; camera/resources restored"}.Concat(files));
                    if(validationError!=null){Debug.LogError("[DetroitBuiltInClosets] Diagnostic captures complete; native validation FAILED.");EditorApplication.Exit(1);return;}
                    Debug.Log("[DetroitBuiltInClosets] Native gates, physical closet enclosures, real door/capsule and nearest F access passed;16fresh views complete.");EditorApplication.Exit(0);
                }
                catch(Exception e){EditorApplication.update-=tick;Debug.LogException(e);EditorApplication.Exit(1);}
            };
            EditorApplication.update+=tick;
        }
        static void Capture(string path,Vector3 at,Vector3 target)
        {
            var camera=Camera.main;var position=camera.transform.position;var rotation=camera.transform.rotation;float fov=camera.fieldOfView;var old=RenderTexture.active;var oldTarget=camera.targetTexture;var rt=new RenderTexture(1280,720,24);Texture2D pixels=null;
            try{camera.transform.position=at;camera.transform.LookAt(target);camera.fieldOfView=86;camera.targetTexture=rt;for(int i=0;i<3;i++)RenderPipeline.SubmitRenderRequest(camera,new RenderPipeline.StandardRequest{destination=rt});RenderTexture.active=rt;pixels=new Texture2D(1280,720,TextureFormat.RGB24,false);pixels.ReadPixels(new Rect(0,0,1280,720),0,0);pixels.Apply();File.WriteAllBytes(path,pixels.EncodeToPNG());}
            finally{camera.targetTexture=oldTarget;RenderTexture.active=old;if(pixels)UnityEngine.Object.DestroyImmediate(pixels);rt.Release();UnityEngine.Object.DestroyImmediate(rt);camera.transform.SetPositionAndRotation(position,rotation);camera.fieldOfView=fov;}
        }
    }
}
#endif
