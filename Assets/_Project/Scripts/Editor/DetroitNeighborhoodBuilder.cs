#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DetroitHouseBuilder;
using DetroitHouseBuilder.Editor;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using ProjectHollywood.Networking;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectHollywood.Editor
{
    /// <summary>Deterministic, baked DHB lots with a separately authored gameplay layer.</summary>
    public static class DetroitNeighborhoodBuilder
    {
        public const string ScenePath = "Assets/_Project/Scenes/DetroitNeighborhood.unity";
        const string Output = "../Porting/DetroitNeighborhood";
        static Material asphalt, concrete, grass, wood, plaster, metal, paint;
        static Transform routes, gameplay;
        static readonly List<string> checks = new List<string>();

        public static void BuildAndCapture() { try { Build(); } finally { if(File.Exists(ScenePath)) Capture(); } }

        [MenuItem("ProjectHollywood/Detroit/Build Modular Neighborhood")]
        public static void Build()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Directory.CreateDirectory(Output);
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            if ((AssetDatabase.LoadAssetAtPath<KitCatalog>(KitCatalogBuilder.CatalogPath)==null ||
                 AssetDatabase.LoadAssetAtPath<MaterialLibrary>(MaterialLibraryBuilder.LibraryPath)==null) && !DhbEditor.SetupKit())
                throw new InvalidOperationException("Detroit kit setup failed.");
            asphalt = Mat("Asphalt", new Color(.115f,.13f,.14f));
            concrete = Mat("Concrete", new Color(.52f,.52f,.47f));
            grass = Mat("Ground", new Color(.22f,.27f,.13f));
            wood = Mat("Timber", new Color(.25f,.17f,.11f));
            plaster = Mat("Plaster", new Color(.66f,.64f,.55f));
            metal = Mat("Locker", new Color(.12f,.24f,.23f));
            paint = Mat("Markings", new Color(.86f,.73f,.38f));
            var root = Group(null, "Detroit Neighborhood — Eight Mile Court");
            var infrastructure = Group(root, "01 Street and perimeter");
            var lots = Group(root, "02 Modular Detroit lots");
            gameplay = Group(root, "03 Networked gameplay");
            routes = Group(root, "04 Traversal checkpoints");
            Box(infrastructure,"Ground",new Vector3(0,-.22f,0),new Vector3(100,.4f,100),grass);
            Box(infrastructure,"Residential street",new Vector3(0,-.055f,0),new Vector3(92,.1f,10.8f),asphalt);
            foreach (int side in new[]{-1,1})
            {
                Box(infrastructure,"Rear service alley",new Vector3(0,-.015f,side*41.5f),new Vector3(91,.09f,5),asphalt);
                Box(infrastructure,"Side pedestrian connection",new Vector3(side*44,0,0),new Vector3(3,.12f,88),concrete);
                Box(infrastructure,"Perimeter north south",new Vector3(0,2,side*47),new Vector3(96,4,.35f),wood);
                Box(infrastructure,"Perimeter east west",new Vector3(side*48,2,0),new Vector3(.35f,4,94),wood);
            }
            Box(infrastructure,"Central pedestrian cut through",new Vector3(0,.01f,0),new Vector3(2,.12f,88),concrete);
            for(int x=-40;x<=40;x+=7)
                Box(infrastructure,"Broken center line",new Vector3(x,.005f,0),new Vector3(3,.018f,.12f),paint);
            for(int z=-4;z<=4;z+=2)
                Box(infrastructure,"Crosswalk",new Vector3(0,.017f,z),new Vector3(2.4f,.025f,.65f),concrete);

            var styles = new[]{StoryStyle.Foursquare,StoryStyle.SideGableBungalow,StoryStyle.CraftsmanFrame,StoryStyle.WorkerCottage,
                StoryStyle.Colonial,StoryStyle.FrontGableBungalow,StoryStyle.TwoFlat,StoryStyle.BrickAndSiding};
            var interiors = new List<Vector3>();
            for(int row=0;row<2;row++) for(int col=0;col<4;col++)
            {
                int index=row*4+col;
                float x=new[]{-40f,-20f,2f,22f}[col];
                var go=new GameObject($"Lot_{index+1:00}_{styles[index]}");
                go.transform.SetParent(lots,false);
                go.transform.SetPositionAndRotation(new Vector3(row==0?x:x+18,0,row==0?9:-9),Quaternion.Euler(0,row==0?0:180,0));
                var p=go.AddComponent<DetroitProperty>();
                DhbEditor.EnsureData(p);
                p.seeds.master=41020+index*137;
                p.spec=new PropertySpec {style=styles[index],lotWidth=18,lotDepth=30,houseWidth=9,houseDepth=10,
                    frontSetback=7,sideSetback=3,garage=GarageType.OneCar,garageAccess=GarageAccess.Alley,
                    fenceCoverage=FenceCoverage.None,frontHedge=HedgeChoice.None,vegetation=VegetationDensity.Light,
                    condition=index%3==0?PropertyCondition.Aged:PropertyCondition.WellMaintained,
                    backyard=BackyardPreset.Minimal,security=SecurityChoice.None,chimney=ChimneyChoice.None};
                p.Generate();
                if(!p.plan.valid || p.ErrorCount>0 || p.missingPieces.Count>0)
                    throw new InvalidOperationException(go.name+": "+string.Join(";",p.issues.Select(i=>i.message)));
                var h=p.plan.house;
                foreach(var entrance in h.openings.Where(o=>o.kind==OpeningKind.Door && o.level==0)) entrance.width=Mathf.Max(1.2f,entrance.width);
                // Add a genuine second ground-floor escape before rebuilding the shell.
                h.openings.RemoveAll(o=>o.facade==Facade.Rear && o.level==0 && o.U1>h.width*.5f-.8f && o.U0<h.width*.5f+.8f);
                h.openings.Add(new Opening {facade=Facade.Rear,kind=OpeningKind.Door,family="DOOR_REAR",
                    u=h.width*.5f,sill=h.ffl,width=1.35f,height=2.2f,level=0,room="rear"});
                PropertyBuilder.DestroyWithMeshes(go.transform.Find("HOUSE").gameObject);
                var house=Group(go.transform,"HOUSE");house.localPosition=new Vector3(h.x,0,h.z);
                HouseBuilder.Build(house,h,new KitSpawner(p.catalog,new MaterialResolver(p.materials,p.plan.palette,p.catalog)),p.plan.palette);
                AdaptGroundFloor(p,house);
                var spawn=house.TransformPoint(new Vector3(h.width*.5f,h.ffl+.08f,h.depth*.5f));
                interiors.Add(spawn);
                Marker($"Interior_{index+1}",spawn);
                var doorData=new List<Tuple<Vector3,Quaternion,float,float,string,MaterialPalette>>();
                foreach(var op in h.openings.Where(o=>o.kind==OpeningKind.Door && o.level==0 && o.InMainWall))
                {
                    FacadePose(h,op,out var center,out var along,out var outward);
                    string designedDoor=op.family=="DOOR_FRONT"?h.frontDoor:op.family=="DOOR_SIDE"?h.sideDoor:h.rearDoor;
                    doorData.Add(Tuple.Create(house.TransformPoint(center-along*op.width*.5f),house.rotation*Quaternion.LookRotation(Vector3.Cross(along,Vector3.up)),op.width,op.height,designedDoor??"DHB_Door_Rear_Panel",p.plan.palette));
                    Marker($"DoorInside_{index+1}_{op.family}",house.TransformPoint(center-outward*.8f+Vector3.up*.07f));
                    Marker($"DoorOutside_{index+1}_{op.family}",house.TransformPoint(center+outward*.8f+Vector3.up*.07f));
                }
                Vector3 locker=house.TransformPoint(new Vector3(h.width-1.25f,h.ffl,h.depth*.65f));
                Quaternion lockerRot=house.rotation*Quaternion.Euler(0,-90,0);
                Vector3 yardLocker=go.transform.TransformPoint(new Vector3(3,0,24));
                Quaternion yardRot=go.transform.rotation;
                var kit=new KitSpawner(p.catalog,new MaterialResolver(p.materials,p.plan.palette,p.catalog));
                kit.Spawn("DHB_Table_Picnic",go.transform,new Vector3(6,0,24),Quaternion.identity);
                kit.Spawn("DHB_Cart_96",go.transform,new Vector3(16,0,20),Quaternion.identity);
                // Privacy screens break sight lines but leave open ends to every yard.
                Box(go.transform,"Backyard privacy screen",new Vector3(9,1.05f,20.5f),new Vector3(5,2.1f,.16f),wood);
                for(int slat=0;slat<25;slat++)
                    Box(go.transform,"Fence slat",new Vector3(6.6f+slat*.2f,1.05f,20.38f),new Vector3(.17f,2.1f,.06f),wood);
                Box(go.transform,"Low garden wall",new Vector3(8,.46f,27),new Vector3(3,.92f,.4f),concrete);
                var lotPosition=go.transform.position;var lotRotation=go.transform.rotation;
                string path=PropertyBaker.Bake(p,false);
                UnityEngine.Object.DestroyImmediate(go);
                var baked=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(path),lots);
                baked.transform.SetPositionAndRotation(lotPosition,lotRotation);
                foreach(var data in doorData) Door(data.Item1,data.Item2,data.Item3,data.Item4,data.Item5,data.Item6);
                Locker($"House {index+1:00} utility locker",locker,lockerRot);
                Locker($"Yard {index+1:00} tool locker",yardLocker,yardRot);
                var vault=ProjectSetup.CreateSceneVaultObstacle(baked.transform.TransformPoint(new Vector3(8,.53f,27)),baked.transform.rotation,concrete);
                vault.transform.SetParent(gameplay,true);
                // The low wall is the visible obstacle; remove the factory's duplicate bar collider.
                UnityEngine.Object.DestroyImmediate(vault.transform.GetChild(0).gameObject);
                Box(vault.transform,"Vaultable garden wall",Vector3.zero,new Vector3(3,1.05f,.4f),concrete);
                var oldWall=baked.transform.Find("Low garden wall");if(oldWall!=null)UnityEngine.Object.DestroyImmediate(oldWall.gameObject);
                for(int sign=-1;sign<=1;sign+=2) Marker($"VaultLanding_{index}_{sign}",baked.transform.TransformPoint(new Vector3(8,.08f,27+sign*1.5f)));
                Marker($"Yard_{index+1}",baked.transform.TransformPoint(new Vector3(5,.08f,22)));
                ProjectSetup.CreateSceneItemPickup($"Lot_{index+1}_Supply",index%2==0?PickupItemType.Medkit:PickupItemType.BaseballBat,spawn+Vector3.up*.6f).transform.SetParent(gameplay,true);
                // Street cars and lamps use the plugin's shared meshes and materials.
                kit.Spawn(index%2==0?"DHB_Car_Sedan":"DHB_Car_SUV",infrastructure,new Vector3(x+8,0,row==0?3.7f:-3.7f),Quaternion.Euler(0,90,0));
                Lamp(infrastructure,new Vector3(x+2,0,row==0?5.8f:-5.8f));
                Debug.Log($"[Detroit] Baked playable lot {index+1}: {path}");
            }
            var match=ProjectSetup.CreateSceneMatchStateAndHud(new[]{new Vector3(-43,.15f,0),new Vector3(43,.15f,0)},
                new[]{interiors[1],interiors[3],interiors[4],interiors[6]});
            foreach(var s in match.hunterSpawnPoints.Concat(match.survivorSpawnPoints)) Marker("Spawn_"+s.name,s.position);
            foreach(int side in new[]{-1,1}) foreach(int x in new[]{-42,-21,0,21,42})
                Marker("Alley_"+x+"_"+side,new Vector3(x,.13f,side*42));
            ProjectSetup.CreateSceneItemPickup("Street_Oil_West",PickupItemType.BabyOil,new Vector3(-29,.7f,1.5f)).transform.SetParent(gameplay,true);
            ProjectSetup.CreateSceneItemPickup("Street_Oil_East",PickupItemType.BabyOil,new Vector3(29,.7f,-1.5f)).transform.SetParent(gameplay,true);
            SetupLighting();
            Sign(infrastructure,"EIGHT MILE CT",new Vector3(-42,2.7f,5.7f),Quaternion.Euler(0,180,0));
            Sign(infrastructure,"SERVICE ALLEY",new Vector3(0,2.6f,43.8f),Quaternion.Euler(0,180,0));
            DetroitWildernessBuilder.AddToOpenScene();
            DetroitPolishBuilder.AddToOpenScene();
            AssetDatabase.SaveAssets();
            EditorSceneManager.SaveScene(scene,ScenePath);
            var scenes=EditorBuildSettings.scenes.ToList();
            if(!scenes.Any(s=>s.path==ScenePath)) scenes.Add(new EditorBuildSettingsScene(ScenePath,true));
            EditorBuildSettings.scenes=scenes.ToArray();
            Validate();
            Debug.Log("[Detroit] Neighborhood saved and validated.");
        }

        static Material Mat(string name,Color color)=>ProjectSetup.GetOrCreateUrpMaterial("M_Detroit_"+name,color,.18f);
        static Transform Group(Transform parent,string name){var t=new GameObject(name).transform;t.SetParent(parent,false);return t;}
        static GameObject Box(Transform p,string n,Vector3 v,Vector3 s,Material m)=>ProjectSetup.CreateStaticBox(p,n,v,s,m);
        static void Marker(string name,Vector3 pos){var t=Group(routes,name);t.position=pos;}

        static void AdaptGroundFloor(DetroitProperty p,Transform house)
        {
            var h=p.plan.house;
            // Replace the kit's whole-house blocking box with two-sided wall collision.
            foreach(var c in house.Find("WALLS").GetComponents<Collider>())UnityEngine.Object.DestroyImmediate(c);
            var walls=house.Find("WALLS/Walls");
            var src=walls.GetComponent<MeshFilter>().sharedMesh;
            var collision=UnityEngine.Object.Instantiate(src);collision.name="DHBProc_PlayableWallCollision";
            var tris=src.triangles;var two=new int[tris.Length*2];Array.Copy(tris,two,tris.Length);
            for(int i=0;i<tris.Length;i+=3){two[tris.Length+i]=tris[i+2];two[tris.Length+i+1]=tris[i+1];two[tris.Length+i+2]=tris[i];}
            collision.subMeshCount=1;collision.triangles=two;
            walls.gameObject.AddComponent<MeshCollider>().sharedMesh=collision;
            // Inward-facing plaster liner shares the facade's real openings.
            var lining=Group(house,"Interior wall lining");
            var inner=UnityEngine.Object.Instantiate(src);inner.name="DHBProc_InteriorWalls";
            for(int i=0;i<tris.Length;i+=3){int a=tris[i];tris[i]=tris[i+2];tris[i+2]=a;}
            inner.subMeshCount=1;inner.triangles=tris;inner.RecalculateNormals();
            lining.gameObject.AddComponent<MeshFilter>().sharedMesh=inner;
            lining.gameObject.AddComponent<MeshRenderer>().sharedMaterial=plaster;
            var backdrops=house.Find("WINDOWS/Interiors");if(backdrops!=null)UnityEngine.Object.DestroyImmediate(backdrops.gameObject);
            foreach(Transform child in house.Find("DOORS").Cast<Transform>().ToArray())
                if(child.localPosition.y<h.ffl+1)UnityEngine.Object.DestroyImmediate(child.gameObject);
            // Keep glazing solid; only marked doors are traversal openings.
            foreach(var op in h.openings.Where(o=>o.level==0 && o.kind!=OpeningKind.Door && o.InMainWall))
            {
                FacadePose(h,op,out var center,out var along,out var outward);
                var panel=Group(house,"Window collision");panel.localPosition=center+Vector3.up*(op.height*.5f);
                panel.localRotation=Quaternion.LookRotation(outward);
                var c=panel.gameObject.AddComponent<BoxCollider>();c.size=new Vector3(op.width,op.height,.12f);
            }
            Box(house,"Ground floor",new Vector3(h.width*.5f,h.ffl-.12f,h.depth*.5f),new Vector3(h.width,.24f,h.depth),wood);
            float ceiling=h.ffl+2.65f;
            Box(house,"Ground floor ceiling",new Vector3(h.width*.5f,ceiling,h.depth*.5f),new Vector3(h.width,.16f,h.depth),plaster);
            // A central island provides a two-sided chase loop without blocking front/side/rear doors.
            Box(house,"Room divider",new Vector3(h.width*.5f,h.ffl+1.2f,h.depth*.66f),new Vector3(.18f,2.4f,2.2f),plaster);
            Box(house,"Kitchen cabinet",new Vector3(1.0f,h.ffl+.48f,h.depth*.55f),new Vector3(1.15f,.96f,2),wood);
            Box(house,"Kitchen counter",new Vector3(1.0f,h.ffl+1.01f,h.depth*.55f),new Vector3(1.25f,.12f,2.1f),concrete);
            Box(house,"Sofa base",new Vector3(2,h.ffl+.3f,3),new Vector3(2.4f,.6f,.85f),metal);
            Box(house,"Sofa back",new Vector3(2,h.ffl+.67f,3.3f),new Vector3(2.4f,.74f,.2f),metal);
            Box(house,"Rug",new Vector3(h.width*.5f,h.ffl+.008f,3),new Vector3(3,.015f,2.4f),concrete);
            foreach(var op in h.openings.Where(o=>o.kind==OpeningKind.Door && o.level==0 && o.InMainWall))
            {
                FacadePose(h,op,out var center,out var along,out var outward);
                // Supplemental wide treads ensure every exit meets the controller's step height.
                for(int step=0;step<Mathf.CeilToInt(op.sill/.16f);step++)
                {
                    float top=Mathf.Max(.06f,op.sill-step*.16f);
                    float distance=step==0?.5f:.6f+step*.3f;
                    var stair=Box(house,"Accessible doorway tread",center+outward*distance,new Vector3(Mathf.Max(op.width+ .4f,1.4f),top,step==0?1f:.6f),concrete);
                    stair.transform.localPosition=new Vector3(stair.transform.localPosition.x,top*.5f,stair.transform.localPosition.z);
                    stair.transform.localRotation=Quaternion.LookRotation(outward);
                }
            }
            var light=Group(house,"Warm interior light");light.localPosition=new Vector3(h.width*.5f,h.ffl+2.3f,h.depth*.5f);
            var l=light.gameObject.AddComponent<Light>();l.type=LightType.Point;l.color=new Color(1,.8f,.55f);l.intensity=.45f;l.range=9;
        }

        static void FacadePose(HousePlan h,Opening op,out Vector3 p,out Vector3 u,out Vector3 n)
        {
            switch(op.facade)
            {
                case Facade.Front:p=new Vector3(op.u,op.sill,0);u=Vector3.right;n=Vector3.back;break;
                case Facade.Rear:p=new Vector3(h.width-op.u,op.sill,h.depth);u=Vector3.left;n=Vector3.forward;break;
                case Facade.Left:p=new Vector3(0,op.sill,h.depth-op.u);u=Vector3.back;n=Vector3.left;break;
                default:p=new Vector3(h.width,op.sill,op.u);u=Vector3.forward;n=Vector3.right;break;
            }
        }

        static void Door(Vector3 pos,Quaternion rot,float width,float height,string designedDoor,MaterialPalette palette)
        {
            var door=ProjectSetup.CreateSceneDoor(pos,rot,wood);door.transform.SetParent(gameplay,true);
            var leaf=door.hingePivot.GetChild(0);leaf.localPosition=new Vector3(width*.5f,height*.5f,0);leaf.localScale=new Vector3(width-.06f,height-.04f,.08f);
            DetroitHorrorPresentation.RestoreDoor(door,designedDoor,palette,width,height);
        }

        static void Locker(string label,Vector3 pos,Quaternion rot)
        {
            var spot=ProjectSetup.CreateSceneHidingSpot(label,pos,rot,metal);spot.transform.SetParent(gameplay,true);
            Box(spot.transform,"Locker door",new Vector3(0,1.15f,.515f),new Vector3(1.28f,2.14f,.035f),metal);
            Box(spot.transform,"Handle",new Vector3(.42f,1.1f,.57f),new Vector3(.05f,.22f,.06f),concrete);
            for(int i=0;i<5;i++)Box(spot.transform,"Louver",new Vector3(0,1.65f+i*.07f,.55f),new Vector3(.7f,.025f,.03f),wood);
            Marker("LockerExit_"+label,spot.entryPoint.position);
        }

        static void Lamp(Transform parent,Vector3 pos)
        {
            var t=Group(parent,"Street lamp");t.position=pos;
            Box(t,"Pole",new Vector3(0,2.5f,0),new Vector3(.13f,5,.13f),metal);
            Box(t,"Lamp head",new Vector3(0,5,0),new Vector3(.55f,.15f,.65f),concrete);
            var l=t.gameObject.AddComponent<Light>();l.type=LightType.Point;l.color=new Color(1,.72f,.38f);l.range=9;l.intensity=1.2f;
            // Light sits at the fixture, while the pole remains at grade.
            var fixture=Group(t,"Light source");fixture.localPosition=Vector3.up*4.8f;
            UnityEngine.Object.DestroyImmediate(l);var lamp=fixture.gameObject.AddComponent<Light>();lamp.type=LightType.Point;lamp.range=10;lamp.intensity=1.2f;lamp.color=new Color(1,.72f,.38f);
        }

        static void Sign(Transform parent,string text,Vector3 pos,Quaternion rot)
        {
            var t=Group(parent,text);t.SetPositionAndRotation(pos,rot);
            Box(t,"Sign plate",Vector3.zero,new Vector3(3.5f,.5f,.08f),metal);
            // A physical marker; avoid Unity's default overlay-font material showing through houses.
            Box(t,"Reflective route stripe",new Vector3(0,0,-.046f),new Vector3(2.8f,.08f,.015f),concrete);
        }

        static void SetupLighting()
        {
            ProjectSetup.SetupSceneLightingAndCamera("Neighborhood overview camera",new Vector3(-57,49,-62));
            Camera.main.transform.LookAt(new Vector3(0,0,0));Camera.main.farClipPlane=220;
            RenderSettings.sun=GameObject.Find("Directional Light").GetComponent<Light>();
            DetroitHorrorPresentation.ApplyNightLighting();
        }

        [MenuItem("ProjectHollywood/Detroit/Validate Saved Neighborhood")]
        public static void Validate()
        {
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);Physics.SyncTransforms();checks.Clear();
            var markers=GameObject.Find("04 Traversal checkpoints").transform;
            var doors=UnityEngine.Object.FindObjectsByType<DoorInteractable>(FindObjectsSortMode.None);
            var disabled=new List<Collider>();
            foreach(var door in doors)foreach(var col in door.GetComponentsInChildren<Collider>()){if(col.enabled){disabled.Add(col);col.enabled=false;}}
            Physics.SyncTransforms();
            var failures=new List<string>();
            foreach(Transform marker in markers)
            {
                var point=marker.position;
                // Probe the actual supporting surface (door stoops may be stepped).
                bool support=Physics.Raycast(point+Vector3.up*.25f,Vector3.down,out var hit,.7f,~0,QueryTriggerInteraction.Ignore);
                if(support)point.y=hit.point.y+.04f;
                bool clear=support&&GameplayPhysics.CanOccupy(point,1.8f,.38f,null);
                string line=marker.name+": "+(clear?"PASS":"FAIL")+" at "+point.ToString("F3");
                checks.Add(line);if(!clear)failures.Add(line);
            }
            ValidateConnections(markers,failures);
            foreach(var col in disabled)col.enabled=true;
            ValidateDoorTraversal(doors,failures);
            var meshFilters=UnityEngine.Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None);
            int missing=meshFilters.Count(f=>f.sharedMesh==null);
            int badMaterials=UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None).Count(r=>r.sharedMaterials.Any(m=>m==null||m.shader==null||m.shader.name.Contains("InternalError")));
            if(missing>0||badMaterials>0)failures.Add($"Missing meshes {missing}, invalid materials {badMaterials}");
            var net=UnityEngine.Object.FindObjectsByType<NetworkObject>(FindObjectsSortMode.None);
            checks.Insert(0,$"Lots: 8; meshes: {meshFilters.Length}; network objects: {net.Length}; doors: {doors.Length}; hiding spots: {UnityEngine.Object.FindObjectsByType<HidingSpotInteractable>(FindObjectsSortMode.None).Length}; vaults: {UnityEngine.Object.FindObjectsByType<VaultObstacle>(FindObjectsSortMode.None).Length}");
            checks.Add("Failures: "+failures.Count);Directory.CreateDirectory(Output);File.WriteAllLines(Output+"/validation.txt",checks);
            if(failures.Count>0)throw new InvalidOperationException("Neighborhood validation: "+string.Join("; ",failures));
            Debug.Log("[Detroit] Saved-scene validation PASS: "+checks[0]);
        }

        public static void Capture()
        {
            EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);Directory.CreateDirectory(Output);
            var cam=Camera.main;
            CaptureAt(cam,"01_Overview",new Vector3(-57,49,-62),new Vector3(0,0,0));
            CaptureAt(cam,"02_Street",new Vector3(-37,1.8f,-2),new Vector3(16,2,9));
            CaptureAt(cam,"03_Backyards",new Vector3(-38,2,39),new Vector3(-13,2,26));
            var marker=GameObject.Find("Interior_1").transform;
            CaptureAt(cam,"04_Interior",marker.position+new Vector3(-2,1.5f,-2),marker.position+new Vector3(3,1,2));
        }

        public static void PolishSavedAndCapture()
        {
            var scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
            foreach(var text in UnityEngine.Object.FindObjectsByType<TextMesh>())UnityEngine.Object.DestroyImmediate(text.gameObject);
            foreach(var light in UnityEngine.Object.FindObjectsByType<Light>())if(light.name=="Warm interior light")light.intensity=.45f;
            EditorSceneManager.SaveScene(scene);Capture();
        }

        static void ValidateConnections(Transform markers,List<string> failures)
        {
            var sources=new List<UnityEngine.AI.NavMeshBuildSource>();
            UnityEngine.AI.NavMeshBuilder.CollectSources(new Bounds(Vector3.zero,new Vector3(100,40,100)),~0,
                UnityEngine.AI.NavMeshCollectGeometry.PhysicsColliders,0,new List<UnityEngine.AI.NavMeshBuildMarkup>(),sources);
            sources.RemoveAll(s=>s.component is Collider c && (!c.enabled || c.isTrigger));
            var settings=UnityEngine.AI.NavMesh.GetSettingsByID(0);settings.agentRadius=.38f;settings.agentHeight=1.8f;
            settings.agentClimb=.3f;settings.agentSlope=45;settings.overrideVoxelSize=true;settings.voxelSize=.065f;
            var data=UnityEngine.AI.NavMeshBuilder.BuildNavMeshData(settings,sources,new Bounds(Vector3.zero,new Vector3(100,40,100)),Vector3.zero,Quaternion.identity);
            if(data==null)throw new InvalidOperationException("Could not build traversal verification mesh.");
            var handle=UnityEngine.AI.NavMesh.AddNavMeshData(data);
            try
            {
                var start=GameObject.Find("HunterSpawn_1").transform.position;
                if(!UnityEngine.AI.NavMesh.SamplePosition(start,out var origin,1,UnityEngine.AI.NavMesh.AllAreas))throw new InvalidOperationException("Hunter spawn off navigation surface.");
                foreach(Transform marker in markers)
                {
                    var path=new UnityEngine.AI.NavMeshPath();
                    bool connected=UnityEngine.AI.NavMesh.SamplePosition(marker.position,out var hit,.6f,UnityEngine.AI.NavMesh.AllAreas)
                        && UnityEngine.AI.NavMesh.CalculatePath(origin.position,hit.position,UnityEngine.AI.NavMesh.AllAreas,path)
                        && path.status==UnityEngine.AI.NavMeshPathStatus.PathComplete;
                    string line="Route "+marker.name+": "+(connected?"PASS":"FAIL");checks.Add(line);if(!connected)failures.Add(line);
                }
            }
            finally{handle.Remove();UnityEngine.Object.DestroyImmediate(data);}
        }

        internal static void ValidateDoorTraversal(DoorInteractable[] doors,List<string> failures)
        {
            var actor=new GameObject("Temporary traversal capsule");
            var controller=actor.AddComponent<CharacterController>();controller.height=1.8f;controller.radius=.38f;
            controller.center=new Vector3(0,.9f,0);controller.stepOffset=.4f;controller.skinWidth=.08f;
            try
            {
                foreach(var door in doors)
                {
                    var closed=door.hingePivot.localRotation;
                    float width=door.hingePivot.GetChild(0).localScale.x+.06f;
                    var center=door.transform.position+door.transform.right*(width*.5f);
                    door.hingePivot.localRotation=Quaternion.Euler(0,door.openAngleYaw,0);
                    foreach(int direction in new[]{-1,1})
                    {
                        controller.enabled=false;
                        actor.transform.position=center+door.transform.forward*(direction*1.1f)+Vector3.up*.08f;
                        controller.enabled=true;Physics.SyncTransforms();
                        for(int step=0;step<50;step++)controller.Move(-door.transform.forward*(direction*.055f)+Vector3.down*.03f);
                        float crossed=Vector3.Dot(actor.transform.position-center,-door.transform.forward*direction);
                        bool pass=crossed>.65f;
                        string line=$"Controller door at {center:F2}, direction {direction}: {(pass?"PASS":"FAIL")} ({crossed:F2} m)";
                        checks.Add(line);if(!pass)failures.Add(line);
                    }
                    door.hingePivot.localRotation=closed;
                }
            }
            finally{UnityEngine.Object.DestroyImmediate(actor);Physics.SyncTransforms();}
        }

        static void CaptureAt(Camera cam,string name,Vector3 pos,Vector3 target)
        {
            cam.transform.position=pos;cam.transform.LookAt(target);cam.fieldOfView=65;
            var rt=new RenderTexture(1600,900,24);var old=RenderTexture.active;cam.targetTexture=rt;
            for(int i=0;i<3;i++)RenderPipeline.SubmitRenderRequest(cam,new RenderPipeline.StandardRequest{destination=rt});
            RenderTexture.active=rt;var image=new Texture2D(1600,900,TextureFormat.RGB24,false);image.ReadPixels(new Rect(0,0,1600,900),0,0);image.Apply();
            File.WriteAllBytes(Output+"/"+name+".png",image.EncodeToPNG());
            cam.targetTexture=null;RenderTexture.active=old;rt.Release();UnityEngine.Object.DestroyImmediate(rt);UnityEngine.Object.DestroyImmediate(image);
        }
    }
}
#endif
