#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectHollywood.Editor
{
    /// <summary>Dress the existing indoor hiding spots without changing gameplay or physics.</summary>
    public static class DetroitBedroomClosetBuilder
    {
        const string Output = "../Porting/DetroitNeighborhood/Closets";
        const string MeshFolder = "Assets/_Project/DetroitBedroomClosets/Meshes";
        const string VisualName = "Bedroom closet cabinetry";
        static readonly Dictionary<string, Mesh> meshes = new Dictionary<string, Mesh>();
        static readonly List<string> checks = new List<string>(), failures = new List<string>();
        static Transform[] Homes() => GameObject.Find("07 Furnished households and daily life").transform.Cast<Transform>().Where(t => t.name.StartsWith("Home ")).ToArray();
        static HidingSpotInteractable Spot(int number) => UnityEngine.Object.FindObjectsByType<HidingSpotInteractable>().Single(s => s.spotDisplayName == $"House {number:00} utility locker");
        static string Id(UnityEngine.Object obj) => obj ? GlobalObjectId.GetGlobalObjectIdSlow(obj).ToString() : "null";
        static string V(Vector3 p) => p.ToString("F7");
        static string Q(Quaternion p) => p.ToString("F7");
        static string Pose(Transform t) => Id(t)+" "+V(t.position)+Q(t.rotation)+V(t.lossyScale)+V(t.localPosition)+Q(t.localRotation)+V(t.localScale);
        static Material Finish(string prefix, int home) => AssetDatabase.LoadAssetAtPath<Material>($"Assets/_Project/DetroitInteriorPolish/Materials/{prefix}_Home{home:00}.mat") ?? throw new InvalidOperationException("Missing existing Flint finish "+prefix);

        [MenuItem("ProjectHollywood/Detroit/Dress Existing Bedroom Hiding Closets")]
        public static void ApplyAndValidate()
        {
            try
            {
                Directory.CreateDirectory(Output);
                Directory.CreateDirectory(MeshFolder);
                EditorSceneManager.OpenScene(DetroitNeighborhoodBuilder.ScenePath, OpenSceneMode.Single);
                if (File.Exists(Output+"/scene_physics_before.txt")) throw new InvalidOperationException("Keep the initial manifest; use ValidateAndCaptureExisting for subsequent read-only runs.");
                WriteManifests("before");
                meshes.Clear();
                for (int i=1;i<=8;i++) Dress(Spot(i),i);
                Physics.SyncTransforms();
                EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
                AssetDatabase.SaveAssets();
                ValidateAndCaptureExisting();
            }
            catch(Exception e) { Debug.LogException(e);EditorApplication.Exit(1); }
        }

        public static void ValidateAndCaptureExisting()
        {
            try
            {
                EditorSceneManager.OpenScene(DetroitNeighborhoodBuilder.ScenePath, OpenSceneMode.Single);
                DetroitNeighborhoodBuilder.Validate();
                DetroitWildernessBuilder.ValidatePerimeter();
                DetroitPolishBuilder.ValidateDestinations();
                DetroitHouseholdDressingBuilder.ValidateFurnishing(68);
                DetroitHouseholdDressingBuilder.ValidateHouseholdContents();
                // Reuse the exact existing room gate, without modifying its code or capture outputs.
                var gate=typeof(DetroitInteriorRoomLayoutBuilder).GetMethod("ValidateRooms",BindingFlags.Static|BindingFlags.NonPublic);
                if(gate==null)throw new InvalidOperationException("Existing room gate unavailable.");
                gate.Invoke(null,new object[]{File.ReadAllLines("../Porting/DetroitNeighborhood/InteriorLayoutFix/original_network_ids.txt"),File.ReadAllText("../Porting/DetroitNeighborhood/InteriorLayoutFix/preserved_collision_before.sha256").Trim()});
                CopyGateReports();
                WriteManifests("after");
                ValidateClosets();
                ScheduleCaptures();
            }
            catch(Exception e) { Debug.LogException(e);EditorApplication.Exit(1); }
        }

        public static void RepairPresentationAndValidate()
        {
            try
            {
                EditorSceneManager.OpenScene(DetroitNeighborhoodBuilder.ScenePath,OpenSceneMode.Single);
                for(int i=1;i<=8;i++)
                {
                    var spot=Spot(i);var visuals=spot.transform.Find(VisualName);
                    if(!visuals)throw new InvalidOperationException("Existing new cabinetry is required for the presentation repair.");
                    // Earlier neighborhood dressing added a door, pull and louvres in front of the body.
                    // Disable their rendering only; retain every existing collider and transform.
                    foreach(var renderer in spot.GetComponentsInChildren<MeshRenderer>())
                        if(!renderer.transform.IsChildOf(visuals))renderer.enabled=false;
                }
                EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
                ValidateAndCaptureExisting();
            }
            catch(Exception e) { Debug.LogException(e);EditorApplication.Exit(1); }
        }

        static void Dress(HidingSpotInteractable spot,int home)
        {
            var body=spot.transform.Find("WardrobeBody");
            if(!body || !body.GetComponent<BoxCollider>())throw new InvalidOperationException("Original hiding body collider missing.");
            var old=spot.transform.Find(VisualName);if(old)UnityEngine.Object.DestroyImmediate(old.gameObject);
            foreach(var renderer in spot.GetComponentsInChildren<MeshRenderer>())renderer.enabled=false;
            var root=new GameObject(VisualName).transform;root.SetParent(spot.transform,false);
            var paint=Finish("Flint_Trim",home);
            var wood=Finish(home%3==0?"Flint_DHI_walnut":"Flint_DHI_oak_joinery",home);
            var metal=AssetDatabase.LoadAssetAtPath<Material>("Assets/DetroitModularHomes2026/Generated/Materials/DHI_black_metal.mat");
            if(!metal)throw new InvalidOperationException("Existing black metal finish missing.");
            // All dressing stays within the original 1.4 x2.3 x1.0m solid body.
            Box(root,"Left painted case",new Vector3(-.668f,1.15f,0),new Vector3(.064f,2.3f,1),paint);
            Box(root,"Right painted case",new Vector3(.668f,1.15f,0),new Vector3(.064f,2.3f,1),paint);
            Box(root,"Back panel",new Vector3(0,1.15f,-.474f),new Vector3(1.272f,2.3f,.052f),wood);
            Box(root,"Crown",new Vector3(0,2.265f,0),new Vector3(1.4f,.07f,1),paint);
            Box(root,"Crown lower molding",new Vector3(0,2.206f,.456f),new Vector3(1.272f,.048f,.068f),paint);
            Box(root,"Recessed toe kick",new Vector3(0,.055f,-.015f),new Vector3(1.272f,.11f,.94f),wood);
            for(int door=0;door<2;door++)
            {
                float x=door==0?-.322f:.322f;
                string side=door==0?"Left":"Right";
                var leaf=new GameObject(side+" paneled closet door").transform;leaf.SetParent(root,false);
                leaf.localPosition=new Vector3(x,0,0);
                Box(leaf,"Recessed wood door",new Vector3(0,1.151f,.414f),new Vector3(.626f,2.086f,.044f),wood);
                foreach(int edge in new[]{-1,1})
                    Box(leaf,edge<0?"Left painted stile":"Right painted stile",new Vector3(edge*.285f,1.151f,.454f),new Vector3(.056f,2.086f,.052f),paint);
                foreach(float y in new[]{.136f,1.29f,2.166f})
                    Box(leaf,"Painted door rail",new Vector3(0,y,.454f),new Vector3(.514f,.056f,.052f),paint);
                // Upper louvres read as a ventilated hiding closet from player height.
                for(int slat=0;slat<9;slat++)
                    Box(leaf,"Upper ventilation louvre "+(slat+1),new Vector3(0,1.40f+slat*.078f,.455f),new Vector3(.504f,.043f,.045f),paint);
                foreach(float y in new[]{.21f,1.215f})
                    Box(leaf,"Lower panel bead",new Vector3(0,y,.446f),new Vector3(.472f,.018f,.02f),paint);
                foreach(int edge in new[]{-1,1})
                    Box(leaf,"Lower vertical panel bead",new Vector3(edge*.23f,.7125f,.446f),new Vector3(.018f,1.023f,.02f),paint);
                float pull=door==0?.222f:-.222f;
                foreach(float y in new[]{1.015f,1.195f})
                    Box(leaf,"Pull fixing",new Vector3(pull,y,.482f),new Vector3(.024f,.032f,.036f),metal);
                Box(leaf,"Black vertical pull",new Vector3(pull,1.105f,.49f),new Vector3(.021f,.21f,.02f),metal);
            }
        }

        static void Box(Transform parent,string name,Vector3 at,Vector3 size,Material finish)
        {
            var obj=GameObject.CreatePrimitive(PrimitiveType.Cube);obj.name=name;
            UnityEngine.Object.DestroyImmediate(obj.GetComponent<Collider>());
            obj.transform.SetParent(parent,false);obj.transform.localPosition=at;obj.transform.localScale=size;obj.isStatic=true;
            var key="ClosetCube_"+string.Join("_",new[]{size.x,size.y,size.z}.Select(x=>x.ToString("F4",CultureInfo.InvariantCulture).Replace('.','_')));
            if(!meshes.TryGetValue(key,out var mesh))
            {
                string path=MeshFolder+"/"+key+".asset";
                mesh=AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if(!mesh)
                {
                    mesh=UnityEngine.Object.Instantiate(obj.GetComponent<MeshFilter>().sharedMesh);
                    mesh.name=key;var uv=new Vector2[mesh.vertexCount];var vertices=mesh.vertices;var normals=mesh.normals;
                    for(int j=0;j<vertices.Length;j++)
                    { var p=Vector3.Scale(vertices[j],size);var n=normals[j];uv[j]=Mathf.Abs(n.y)>.5f?new Vector2(p.x,p.z):Mathf.Abs(n.x)>.5f?new Vector2(p.z,p.y):new Vector2(p.x,p.y); }
                    mesh.uv=uv;mesh.RecalculateTangents();AssetDatabase.CreateAsset(mesh,path);
                }
                meshes[key]=mesh;
            }
            obj.GetComponent<MeshFilter>().sharedMesh=mesh;obj.GetComponent<Renderer>().sharedMaterial=finish;
        }

        static void WriteManifests(string suffix)
        {
            var colliders=UnityEngine.Object.FindObjectsByType<Collider>(FindObjectsInactive.Include).Select(c=>
            {
                string shape=c is BoxCollider b?V(b.center)+V(b.size):c is MeshCollider m?Id(m.sharedMesh)+" "+m.convex+" "+m.cookingOptions:
                    c is SphereCollider s?V(s.center)+s.radius.ToString("R",CultureInfo.InvariantCulture):
                    c is CapsuleCollider a?V(a.center)+a.radius.ToString("R",CultureInfo.InvariantCulture)+" "+a.height.ToString("R",CultureInfo.InvariantCulture)+" "+a.direction:
                    c is TerrainCollider terrain?Id(terrain.terrainData):EditorJsonUtility.ToJson(c);
                return Id(c)+" "+c.GetType().FullName+" "+Pose(c.transform)+" "+c.enabled+" "+c.isTrigger+" "+c.gameObject.activeSelf+" "+c.gameObject.layer+" "+c.contactOffset.ToString("R",CultureInfo.InvariantCulture)+" "+Id(c.sharedMaterial)+" "+shape;
            }).OrderBy(x=>x).ToArray();
            File.WriteAllLines(Output+"/scene_physics_"+suffix+".txt",colliders);
            File.WriteAllLines(Output+"/network_"+suffix+".txt",UnityEngine.Object.FindObjectsByType<NetworkObject>(FindObjectsInactive.Include).Select(n=>Id(n)+" "+Pose(n.transform)+" "+new SerializedObject(n).FindProperty("GlobalObjectIdHash").uintValue).OrderBy(x=>x));
            File.WriteAllLines(Output+"/hiding_"+suffix+".txt",UnityEngine.Object.FindObjectsByType<HidingSpotInteractable>(FindObjectsInactive.Include).Select(s=>Id(s)+" "+s.spotDisplayName+" "+s.enabled+" "+Pose(s.transform)+" entry "+Pose(s.entryPoint)+" hidden "+Pose(s.hiddenPoint)).OrderBy(x=>x));
            var markers=GameObject.Find("Household access checkpoints").transform.Cast<Transform>().Select(t=>Pose(t)+" "+t.name).ToList();
            foreach(var t in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include).Where(t=>t.name.StartsWith("LockerExit_")))markers.Add(Pose(t)+" "+t.name);
            File.WriteAllLines(Output+"/access_markers_"+suffix+".txt",markers.OrderBy(x=>x));
        }
        static void Check(bool pass,string name) { checks.Add((pass?"PASS ":"FAIL ")+name);if(!pass)failures.Add(name); }

        static void ValidateClosets()
        {
            checks.Clear();failures.Clear();Physics.SyncTransforms();
            foreach(string manifest in new[]{"scene_physics","network","hiding","access_markers"})
                Check(File.ReadAllText(Output+"/"+manifest+"_before.txt")==File.ReadAllText(Output+"/"+manifest+"_after.txt"),manifest+" retained exactly, including every original identity/transform/shape/flag");
            Check(UnityEngine.Object.FindObjectsByType<HidingSpotInteractable>().Length==16,"All16indoor/outdoor hiding components retained");
            var homes=Homes();
            for(int i=0;i<8;i++)
            {
                var spot=Spot(i+1);var home=homes[i];var body=spot.transform.Find("WardrobeBody");var visuals=spot.transform.Find(VisualName);
                string label=$"Home {i+1:00} bedroom closet / ";
                Check(body&&body.GetComponent<BoxCollider>()&&body.GetComponent<BoxCollider>().enabled&&!body.GetComponent<BoxCollider>().isTrigger,label+"original solid body remains enabled");
                Check(body&&!body.GetComponent<Renderer>().enabled,label+"plain green body renderer replaced");
                Check(spot.GetComponentsInChildren<MeshRenderer>().Where(r=>!r.transform.IsChildOf(visuals)).All(r=>!r.enabled),label+"all superseded locker door/handle/louvre renderers disabled so new doors remain visible");
                Check(visuals&&visuals.GetComponentsInChildren<Collider>().Length==0,label+"new cabinetry adds no collider");
                Check(visuals&&visuals.GetComponentsInChildren<NetworkObject>().Length==0&&visuals.GetComponentInParent<HidingSpotInteractable>()==spot,label+"all new parts belong to original hiding interaction");
                Check(visuals&&visuals.Find("Left paneled closet door")&&visuals.Find("Right paneled closet door"),label+"recognizable twin paneled/louvred doors with pulls");
                Check((home.InverseTransformPoint(spot.transform.position)-new Vector3(8.35f,0,6.95f)).magnitude<.005f,label+"closet remains inside enclosed bedroom");
                var entry=spot.entryPoint.position;
                Check(GameplayPhysics.CanOccupy(entry,1.8f,.38f,null),label+"entry and primary safe exit support full standing capsule");
                Check(Physics.Raycast(entry+Vector3.up*.2f,Vector3.down,out var floor,.55f,~0,QueryTriggerInteraction.Ignore)&&Mathf.Abs(floor.point.y-home.position.y)<.15f,label+"entry has real floor support");
                Check(Vector3.Distance(entry,spot.transform.position)<3.2f,label+"entry stays in server interaction reach");
                Check(Vector3.Distance(entry,spot.transform.position)<(GameConfig.Instance?GameConfig.Instance.interactDistance:2.6f),label+"entry stays in actual player interaction distance");
                Check(GameplayPhysics.HasLineOfSight(entry+Vector3.up*.9f,body.GetComponent<Collider>().ClosestPoint(entry+Vector3.up*.9f),null,spot.transform),label+"runtime eye-to-collider interaction line remains clear");
                var eye=entry+Vector3.up*1.55f;var target=spot.transform.position+Vector3.up*1.15f;
                Check(Physics.Raycast(eye,(target-eye).normalized,out var hit,3.2f,~0,QueryTriggerInteraction.Ignore)&&hit.collider.GetComponentInParent<HidingSpotInteractable>()==spot,label+"interaction ray reaches this closet's original collider");
                foreach(float t in new[]{0f,.25f,.5f,.75f,1f})
                {
                    var p=Vector3.Lerp(home.TransformPoint(new Vector3(6.05f,.1f,6.95f)),entry,t);
                    Check(GameplayPhysics.CanOccupy(p,1.8f,.38f,null),label+"bedroom-to-closet approach capsule "+t);
                }
                var renderers=visuals.GetComponentsInChildren<MeshRenderer>();
                Check(renderers.All(r=>r.enabled&&r.sharedMaterial&&r.sharedMaterial.shader.name=="Universal Render Pipeline/Lit"&&r.sharedMaterial.GetTexture("_BaseMap")),label+"existing PBR textures/shaders valid on every panel and pull");
                Check(renderers.All(r=>r.GetComponent<MeshFilter>().sharedMesh.tangents.Length>0),label+"normal mapping has valid mesh tangents");
                bool contained=true;
                foreach(var r in renderers)
                    foreach(var p in r.GetComponent<MeshFilter>().sharedMesh.vertices)
                    { var local=spot.transform.InverseTransformPoint(r.transform.TransformPoint(p));if(Mathf.Abs(local.x)>.7001f||local.y<-.0001f||local.y>2.3001f||Mathf.Abs(local.z)>.5001f)contained=false; }
                Check(contained,label+"all cabinetry stays within exact original body volume");
            }
            checks.Add("Failures: "+failures.Count);File.WriteAllLines(Output+"/closet_validation.txt",checks);
            if(failures.Count!=0)throw new InvalidOperationException(string.Join("; ",failures));
        }

        static void CopyGateReports()
        {
            Directory.CreateDirectory(Output+"/gates");
            foreach(string rel in new[]{"validation.txt","Wilderness/containment_validation.txt","Polish/destinations.txt","Furnishing/furniture_routes.txt","Furnishing/household_contents.txt","InteriorLayoutFix/room_layout_validation.txt"})
                File.Copy("../Porting/DetroitNeighborhood/"+rel,Output+"/gates/"+rel.Replace('/','_'),true);
        }

        static void ScheduleCaptures()
        {
            string folder=Output+"/after";Directory.CreateDirectory(folder);
            if(Directory.GetFiles(folder,"*.png").Length!=0)throw new InvalidOperationException("Require fresh capture directory.");
            int home=0;var files=new List<string>();double next=EditorApplication.timeSinceStartup+1.5;
            EditorUtility.UnloadUnusedAssetsImmediate();GC.Collect();
            EditorApplication.CallbackFunction tick=null;
            tick=()=>
            {
                EditorApplication.QueuePlayerLoopUpdate();if(EditorApplication.timeSinceStartup<next)return;
                try
                {
                    var h=Homes()[home];string path=folder+$"/Home_{home+1:00}_BedroomCloset.png";
                    Capture(path,h.TransformPoint(new Vector3(6.05f,1.65f,6.95f)),h.TransformPoint(new Vector3(8.35f,1.22f,6.95f)));
                    files.Add(path);home++;EditorUtility.UnloadUnusedAssetsImmediate();GC.Collect();
                    if(home<8){next=EditorApplication.timeSinceStartup+1;return;}
                    EditorApplication.update-=tick;
                    if(files.Count!=8||files.Distinct().Count()!=8||files.Any(p=>!File.Exists(p)||new FileInfo(p).Length==0))throw new InvalidOperationException("All eight fresh closet views required.");
                    File.WriteAllLines(Output+"/capture_completion.txt",new[]{"Images: 8","1280x720 player-height saved-scene views","Validation failures: 0","One view per actual editor frame; original camera restored"}.Concat(files));
                    Debug.Log("[DetroitBedroomClosets] All existing3065native gates and closet invariants/access/PBR passed;8fresh views completed.");
                    EditorApplication.Exit(0);
                }
                catch(Exception e){EditorApplication.update-=tick;Debug.LogException(e);EditorApplication.Exit(1);}
            };
            EditorApplication.update+=tick;
        }

        static void Capture(string path,Vector3 at,Vector3 target)
        {
            const int width=1280,height=720;
            var camera=Camera.main;var position=camera.transform.position;var rotation=camera.transform.rotation;float fov=camera.fieldOfView;
            var previous=RenderTexture.active;var oldTarget=camera.targetTexture;var buffer=new RenderTexture(width,height,24);Texture2D pixels=null;
            try
            {
                camera.transform.position=at;camera.transform.LookAt(target);camera.fieldOfView=66;camera.targetTexture=buffer;
                for(int frame=0;frame<3;frame++)RenderPipeline.SubmitRenderRequest(camera,new RenderPipeline.StandardRequest{destination=buffer});
                RenderTexture.active=buffer;pixels=new Texture2D(width,height,TextureFormat.RGB24,false);pixels.ReadPixels(new Rect(0,0,width,height),0,0);pixels.Apply();File.WriteAllBytes(path,pixels.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture=oldTarget;RenderTexture.active=previous;if(pixels)UnityEngine.Object.DestroyImmediate(pixels);buffer.Release();UnityEngine.Object.DestroyImmediate(buffer);
                camera.transform.SetPositionAndRotation(position,rotation);camera.fieldOfView=fov;
            }
        }
    }
}
#endif
