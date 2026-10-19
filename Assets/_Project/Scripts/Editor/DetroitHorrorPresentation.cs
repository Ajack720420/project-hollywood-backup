#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DetroitHouseBuilder;
using DetroitHouseBuilder.Editor;
using ProjectHollywood.Interaction;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using ProjectHollywood.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor
{
    [InitializeOnLoad]
    public static class DetroitHorrorPresentation
    {
        const string AssetsRoot = "Assets/_Project/DetroitHorror";
        public const string Evidence = "Recordings/HorrorRevision";
        const string NightRoot = "09 Night atmosphere and practical lights";
        const string ReviewKey = "DetroitHorror.Review";
        static readonly StoryStyle[] Styles = { StoryStyle.Foursquare, StoryStyle.SideGableBungalow, StoryStyle.CraftsmanFrame, StoryStyle.WorkerCottage,
            StoryStyle.Colonial, StoryStyle.FrontGableBungalow, StoryStyle.TwoFlat, StoryStyle.BrickAndSiding };
        static DetroitHorrorPresentation()
        {
            EditorApplication.playModeStateChanged += state => {
                if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(ReviewKey, false)) return;
                SessionState.SetBool(ReviewKey, false);
                new GameObject("Night presentation review only").AddComponent<NightReview>();
            };
        }
        public static PropertySpec LotSpec(int index) => new PropertySpec {
            style=Styles[index],lotWidth=18,lotDepth=30,houseWidth=9,houseDepth=10,frontSetback=7,sideSetback=3,
            garage=GarageType.OneCar,garageAccess=GarageAccess.Alley,fenceCoverage=FenceCoverage.None,frontHedge=HedgeChoice.None,
            vegetation=VegetationDensity.Light,condition=index%3==0?PropertyCondition.Aged:PropertyCondition.WellMaintained,
            backyard=BackyardPreset.Minimal,security=SecurityChoice.None,chimney=ChimneyChoice.None
        };
        internal static PropertyPlan Plan(int index, KitCatalog catalog, MaterialLibrary library) => PropertyPlanner.Plan(LotSpec(index),
            new SeedSet {master=41020+index*137},new SectionLocks(),null,catalog,library,null,new List<ValidationIssue>());

        [MenuItem("ProjectHollywood/Detroit/Restore Designed Doors and Apply Horror Night %#F8")]
        public static void ApplyAndCapture()
        {
            Directory.CreateDirectory(Evidence);
            var scene=EditorSceneManager.OpenScene(DetroitNeighborhoodBuilder.ScenePath);
            if(!File.Exists(Evidence+"/before_door.png"))CaptureViews("before");
            var catalog=AssetDatabase.LoadAssetAtPath<KitCatalog>(KitCatalogBuilder.CatalogPath);
            var library=AssetDatabase.LoadAssetAtPath<MaterialLibrary>(MaterialLibraryBuilder.LibraryPath);
            var lots=GameObject.Find("02 Modular Detroit lots").transform;
            var doors=Object.FindObjectsByType<DoorInteractable>().Where(d=>d.transform.parent && d.transform.parent.name=="03 Networked gameplay").ToArray();
            int networkCount=Object.FindObjectsByType<Unity.Netcode.NetworkObject>().Length;
            var lines=new List<string>();
            foreach (Transform lot in lots)
            {
                int index=int.Parse(lot.name.Substring(4,2))-1;
                var plan=Plan(index,catalog,library);var h=plan.house;var home=lot.Find("HOUSE");
                foreach(var door in doors.Where(d=>d.transform.parent && d.transform.parent.name=="03 Networked gameplay" && NearestLot(d.transform.position,lots)==lot))
                {
                    float width=door.hingePivot.GetChild(0).localScale.x+.06f;
                    float height=door.hingePivot.GetChild(0).localScale.y+.04f;
                    Vector3 local=home.InverseTransformPoint(door.transform.position+door.transform.right*width*.5f);
                    float[] distances={Mathf.Abs(local.z),Mathf.Abs(local.z-h.depth),Mathf.Abs(local.x),Mathf.Abs(local.x-h.width)};
                    int facade=Array.IndexOf(distances,distances.Min());
                    string piece=facade==0?h.frontDoor:facade==1?h.rearDoor:h.sideDoor;
                    if(string.IsNullOrEmpty(piece))piece="DHB_Door_Rear_Panel";
                    RestoreDoor(door,piece,plan.palette,width,height);
                    lines.Add(lot.name+" | "+piece+" | width="+width.ToString("F2")+" | "+door.transform.position);
                }
            }
            ApplyNightLighting();
            if(networkCount!=Object.FindObjectsByType<Unity.Netcode.NetworkObject>().Length)throw new InvalidOperationException("Door restoration changed network identities.");
            ValidateDoors(lines);
            var failures=new List<string>();DetroitNeighborhoodBuilder.ValidateDoorTraversal(doors,failures);
            lines.Add("Physical CharacterController traversal: "+(doors.Length*2-failures.Count)+"/"+(doors.Length*2)+" directions passed.");
            lines.AddRange(failures);File.WriteAllLines(Evidence+"/door_validation.txt",lines);
            if(failures.Count>0)throw new InvalidOperationException("Original-door traversal failed: "+string.Join("; ",failures));
            AssetDatabase.SaveAssets();EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
            CaptureViews("after");
            File.WriteAllLines(Evidence+"/door_validation.txt",lines);
            File.WriteAllText(Evidence+"/applied.txt","Restored "+doors.Length+" original kit doors; network count preserved: "+networkCount+".\nNight fog density="+RenderSettings.fogDensity);
            Debug.Log("[DetroitHorror] Original designed doors restored; night and fog saved. "+doors.Length+" doors validated.");
        }
        static Transform NearestLot(Vector3 p,Transform lots) => lots.Cast<Transform>().OrderBy(l=>Vector3.Distance(l.TransformPoint(new Vector3(9,0,12)),p)).First();

        public static void RestoreDoor(DoorInteractable door,string pieceId,MaterialPalette palette,float width,float height)
        {
            KitCatalogBuilder.EnsureFolder(AssetsRoot+"/Doors");
            var catalog=AssetDatabase.LoadAssetAtPath<KitCatalog>(KitCatalogBuilder.CatalogPath);
            var library=AssetDatabase.LoadAssetAtPath<MaterialLibrary>(MaterialLibraryBuilder.LibraryPath);
            var piece=catalog.Get(pieceId);if(piece==null||!piece.lods[0])throw new InvalidOperationException("Original door mesh missing: "+pieceId);
            var materials=new MaterialResolver(library,palette,catalog).ResolveAll(piece.SlotsForLod(0));
            var pivot=door.hingePivot;
            var carrier=pivot.GetChild(0); // Keep the authoritative collision leaf and its validated dimensions.
            carrier.gameObject.isStatic=false;
            foreach(var renderer in carrier.GetComponentsInChildren<Renderer>())Object.DestroyImmediate(renderer);
            foreach(var filter in carrier.GetComponentsInChildren<MeshFilter>())Object.DestroyImmediate(filter);
            foreach(Transform child in pivot.Cast<Transform>().Where(t=>t!=carrier).ToArray())Object.DestroyImmediate(child.gameObject);
            var oldFrame=door.transform.Find("Original designed door frame");if(oldFrame)Object.DestroyImmediate(oldFrame.gameObject);
            float[] opening=piece.MetaFloats("ro");float sx=width/(opening.Length>0?opening[0]:1),sy=height/(opening.Length>1?opening[1]:2.2f);
            int hardware=Array.IndexOf(piece.SlotsForLod(0),"M_Metal_Brass");
            bool hingeRight=false;
            if(hardware>=0){var indices=piece.lods[0].GetTriangles(hardware);var vertices=piece.lods[0].vertices;hingeRight=indices.Length>0&&indices.Average(i=>vertices[i].x)<0;}
            pivot.localPosition=hingeRight?Vector3.right*width:Vector3.zero;
            carrier.localPosition=new Vector3((hingeRight?-.5f:.5f)*width,carrier.localPosition.y,0);
            door.openAngleYaw=hingeRight?90:-90;
            Mesh frame=DoorPart(piece,false),leaf=DoorPart(piece,true);
            AddPart("Original designed door frame",door.transform,frame,materials,new Vector3(width*.5f,0,0),new Vector3(sx,sy,1),true);
            AddPart("Original designed door leaf — "+pieceId,pivot,leaf,materials,new Vector3((hingeRight?-.5f:.5f)*width,0,0),new Vector3(sx,sy,1),false);
            foreach(var renderer in door.GetComponentsInChildren<MeshRenderer>())renderer.shadowCastingMode=ShadowCastingMode.On;
        }
        static Mesh DoorPart(KitPiece piece,bool leaf)
        {
            string path=AssetsRoot+"/Doors/"+piece.id+(leaf?"_Leaf":"_Frame")+".asset";
            var existing=AssetDatabase.LoadAssetAtPath<Mesh>(path);if(existing)return existing;
            var source=piece.lods[0];var mesh=Object.Instantiate(source);mesh.name=piece.id+(leaf?"_MovingLeaf":"_FixedFrame");
            // Kit pieces face out; the gameplay hinge's +Z points into the home. Mirror depth while keeping the latch opposite the hinge.
            var vertices=mesh.vertices;for(int i=0;i<vertices.Length;i++)vertices[i].z=-vertices[i].z;mesh.vertices=vertices;
            var normals=mesh.normals;for(int i=0;i<normals.Length;i++)normals[i].z=-normals[i].z;mesh.normals=normals;
            var tangents=mesh.tangents;for(int i=0;i<tangents.Length;i++){tangents[i].z=-tangents[i].z;tangents[i].w=-tangents[i].w;}mesh.tangents=tangents;
            var slots=piece.SlotsForLod(0);
            for(int sub=0;sub<mesh.subMeshCount;sub++)
            {
                bool fixedFrame=slots[sub]=="R_Trim"||slots[sub]=="M_Aluminum_Mill";
                var triangles=fixedFrame!=leaf?source.GetTriangles(sub):Array.Empty<int>();
                for(int i=0;i<triangles.Length;i+=3){int t=triangles[i];triangles[i]=triangles[i+2];triangles[i+2]=t;}
                mesh.SetTriangles(triangles,sub);
            }
            mesh.RecalculateBounds();AssetDatabase.CreateAsset(mesh,path);return mesh;
        }
        static void AddPart(string name,Transform parent,Mesh mesh,Material[] materials,Vector3 position,Vector3 scale,bool stationary)
        {
            var go=new GameObject(name);go.transform.SetParent(parent,false);go.transform.localPosition=position;go.transform.localScale=scale;
            go.AddComponent<MeshFilter>().sharedMesh=mesh;go.AddComponent<MeshRenderer>().sharedMaterials=materials;go.isStatic=stationary;
        }

        public static void ApplyNightLighting()
        {
            KitCatalogBuilder.EnsureFolder(AssetsRoot);
            var old=GameObject.Find(NightRoot);if(old)Object.DestroyImmediate(old);
            var root=new GameObject(NightRoot).transform;
            var sky=AssetDatabase.LoadAssetAtPath<Material>(AssetsRoot+"/OvercastNightSky.mat");
            if(!sky){sky=new Material(Shader.Find("ProjectHollywood/Detroit overcast night"));AssetDatabase.CreateAsset(sky,AssetsRoot+"/OvercastNightSky.mat");}
            sky.SetColor("_Zenith",new Color(.075f,.11f,.18f));sky.SetColor("_Horizon",new Color(.14f,.18f,.23f));
            RenderSettings.skybox=sky;RenderSettings.ambientMode=AmbientMode.Trilight;
            RenderSettings.ambientSkyColor=new Color(.16f,.21f,.31f);RenderSettings.ambientEquatorColor=new Color(.08f,.115f,.17f);RenderSettings.ambientGroundColor=new Color(.04f,.05f,.065f);
            RenderSettings.ambientIntensity=1;RenderSettings.reflectionIntensity=.14f;
            RenderSettings.fog=true;RenderSettings.fogMode=FogMode.ExponentialSquared;RenderSettings.fogDensity=.026f;
            RenderSettings.fogColor=new Color(.12f,.16f,.21f);RenderSettings.fogStartDistance=8;RenderSettings.fogEndDistance=75;
            var moon=RenderSettings.sun;if(!moon)moon=Object.FindObjectsByType<Light>().First(l=>l.type==LightType.Directional);
            moon.transform.rotation=Quaternion.Euler(32,-38,0);moon.color=new Color(.62f,.74f,1f);moon.intensity=.4f;moon.shadows=LightShadows.Soft;moon.shadowStrength=.85f;
            sky.SetVector("_MoonDirection",-moon.transform.forward);EditorUtility.SetDirty(sky);
            foreach(var light in Object.FindObjectsByType<Light>())
            {
                if(light.name=="Light source") {light.color=new Color(1,.63f,.31f);light.intensity=6f;light.range=14;light.shadows=LightShadows.Soft;light.shadowStrength=.7f;DetroitHorrorPolishBuilder.ShadowTier(light,1);}
                else if(light.name.StartsWith("Interior downward light")){light.intensity=1.1f;light.color=new Color(1,.78f,.56f);}
                else if(light.name=="Warm interior light"){light.intensity=.06f;}
                else if(light.name=="Warm table lamp glow"){light.intensity=.35f;light.color=new Color(1,.62f,.3f);light.range=3;}
            }
            var glow=AssetDatabase.LoadAssetAtPath<Material>(AssetsRoot+"/LampGlow.mat");
            if(!glow){glow=new Material(Shader.Find("Universal Render Pipeline/Lit"));AssetDatabase.CreateAsset(glow,AssetsRoot+"/LampGlow.mat");}
            glow.color=new Color(.55f,.28f,.06f);glow.EnableKeyword("_EMISSION");glow.SetColor("_EmissionColor",new Color(1,.49f,.13f)*3.5f);EditorUtility.SetDirty(glow);
            foreach(var fixture in Object.FindObjectsByType<MeshRenderer>().Where(r=>r.name=="Lamp head"))fixture.sharedMaterial=glow;
            var lots=GameObject.Find("02 Modular Detroit lots");
            if(lots)foreach(Transform lot in lots.transform)
            {
                var front=Object.FindObjectsByType<DoorInteractable>().Where(d=>d.transform.parent&&d.transform.parent.name=="03 Networked gameplay"&&NearestLot(d.transform.position,lots.transform)==lot)
                    .OrderBy(d=>lot.InverseTransformPoint(d.transform.position).z).First();
                var fixture=lot.GetComponentsInChildren<Transform>().FirstOrDefault(t=>t.name=="DHB_Light_Porch");
                var go=new GameObject(lot.name+" porch practical");go.transform.SetParent(root,false);
                go.transform.position=fixture?fixture.position+fixture.forward*.55f:front.transform.position+front.transform.right*.6f-front.transform.forward*.8f+Vector3.up*2.15f;
                var light=go.AddComponent<Light>();light.type=LightType.Point;light.color=new Color(1,.66f,.38f);light.intensity=.9f;light.range=4.5f;light.shadows=LightShadows.Soft;DetroitHorrorPolishBuilder.ShadowTier(light,0);light.shadowBias=.03f;light.shadowNormalBias=.12f;
            }
            var profile=AssetDatabase.LoadAssetAtPath<VolumeProfile>(AssetsRoot+"/NightGrade.asset");
            if(!profile){profile=ScriptableObject.CreateInstance<VolumeProfile>();AssetDatabase.CreateAsset(profile,AssetsRoot+"/NightGrade.asset");}
            T Effect<T>() where T:VolumeComponent {if(!profile.TryGet<T>(out var e)){e=profile.Add<T>(true);AssetDatabase.AddObjectToAsset(e,profile);}return e;}
            var color=Effect<ColorAdjustments>();color.postExposure.Override(.7f);color.contrast.Override(8);color.saturation.Override(-18);
            var tone=Effect<Tonemapping>();tone.mode.Override(TonemappingMode.ACES);
            var vignette=Effect<Vignette>();vignette.intensity.Override(.23f);vignette.smoothness.Override(.5f);
            var bloom=Effect<Bloom>();bloom.intensity.Override(.12f);bloom.threshold.Override(1.2f);bloom.scatter.Override(.6f);
            var volume=root.gameObject.AddComponent<Volume>();volume.isGlobal=true;volume.priority=100;volume.sharedProfile=profile;EditorUtility.SetDirty(profile);
            foreach(var bridge in Object.FindObjectsByType<SceneExposureBridge>()){bridge.automatic=false;bridge.initialExposure=0;}
            foreach(var camera in Object.FindObjectsByType<Camera>())ConfigureCamera(camera);
            DetroitHorrorPolishBuilder.Dress(root);
            DynamicGI.UpdateEnvironment();
            Directory.CreateDirectory(Evidence);File.WriteAllLines(Evidence+"/light_inventory.txt",Object.FindObjectsByType<Light>().Select(l=>l.name+" "+l.transform.position+" intensity="+l.intensity));
        }
        static void ConfigureCamera(Camera camera)
        {
            camera.clearFlags=CameraClearFlags.Skybox;camera.backgroundColor=RenderSettings.fogColor;camera.allowHDR=true;
            var data=camera.GetComponent<UniversalAdditionalCameraData>();if(!data)data=camera.gameObject.AddComponent<UniversalAdditionalCameraData>();data.renderPostProcessing=true;data.requiresDepthTexture=true;
        }
        static void ValidateDoors(List<string> lines)
        {
            Physics.SyncTransforms();int passed=0;
            foreach(var door in Object.FindObjectsByType<DoorInteractable>().Where(d=>d.transform.Find("Original designed door frame")))
            {
                var frame=door.transform.Find("Original designed door frame");var leaf=door.hingePivot.Cast<Transform>().FirstOrDefault(t=>t.name.StartsWith("Original designed door leaf"));
                if(!frame||!leaf||!door.blockingCollider)throw new InvalidOperationException("Incomplete authored door "+door.transform.position);
                Vector3 framePoint=frame.TransformPoint(Vector3.right*.3f),leafPoint=leaf.TransformPoint(Vector3.right*.3f);
                var rotation=door.hingePivot.localRotation;door.hingePivot.localRotation=Quaternion.Euler(0,door.openAngleYaw,0);Physics.SyncTransforms();
                if(Vector3.Distance(framePoint,frame.TransformPoint(Vector3.right*.3f))>.001f||Vector3.Distance(leafPoint,leaf.TransformPoint(Vector3.right*.3f))<.1f)throw new InvalidOperationException("Frame/leaf hinge regression");
                door.hingePivot.localRotation=rotation;Physics.SyncTransforms();passed++;
            }
            lines.Add("PASS: "+passed+" fixed frames, moving detailed leaves and original blocking colliders. Network identities retained.");
        }
        public static void CaptureViews(string prefix,string outputDirectory=Evidence)
        {
            Directory.CreateDirectory(outputDirectory);
            var door=Object.FindObjectsByType<DoorInteractable>().OrderBy(d=>Vector3.Distance(d.transform.position,new Vector3(-30,1,15))).First();
            float width=door.hingePivot.GetChild(0).localScale.x+.06f;
            Vector3 target=door.transform.position+door.transform.right*(width*.5f)+Vector3.up*1.15f;
            Capture(prefix+"_door",target-door.transform.forward*3.8f+door.transform.right*.65f+Vector3.up*.25f,target,outputDirectory);
            var craftsman=Object.FindObjectsByType<DoorInteractable>().FirstOrDefault(d=>d.GetComponentsInChildren<MeshFilter>().Any(f=>f.sharedMesh&&f.sharedMesh.name.Contains("Front_Craftsman")));
            if(craftsman){var point=craftsman.transform.position+craftsman.transform.right*.6f+Vector3.up*1.1f;Capture(prefix+"_craftsman_door",point-craftsman.transform.forward*2.8f+craftsman.transform.right*.4f,point,outputDirectory);}
            Capture(prefix+"_street",new Vector3(-40,1.8f,2.6f),new Vector3(-1,2,0),outputDirectory);
            Capture(prefix+"_yard",new Vector3(-31,1.9f,36),new Vector3(-8,1.6f,36),outputDirectory);
            Capture(prefix+"_interior",new Vector3(-14.8f,2.65f,19.5f),new Vector3(-10.8f,2.1f,24.5f),outputDirectory);
        }
        internal static void Capture(string name,Vector3 position,Vector3 target,string outputDirectory=Evidence)
        {
            var go=new GameObject("Temporary horror review camera");var camera=go.AddComponent<Camera>();camera.transform.position=position;camera.transform.LookAt(target);camera.fieldOfView=64;camera.nearClipPlane=.05f;ConfigureCamera(camera);
            var rt=new RenderTexture(1600,900,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);var previous=RenderTexture.active;var image=new Texture2D(1600,900,TextureFormat.RGB24,false);
            try { for(int i=0;i<3;i++)RenderPipeline.SubmitRenderRequest(camera,new RenderPipeline.StandardRequest{destination=rt});RenderTexture.active=rt;image.ReadPixels(new Rect(0,0,1600,900),0,0);image.Apply();File.WriteAllBytes(outputDirectory+"/"+name+".png",image.EncodeToPNG()); }
            finally {RenderTexture.active=previous;Object.DestroyImmediate(image);Object.DestroyImmediate(rt);Object.DestroyImmediate(go);}
        }
        [MenuItem("ProjectHollywood/Detroit/Review Horror Night in Game %#F7")]
        public static void StartReview()
        {
            if(EditorApplication.isPlaying)return;
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/Bootstrap.unity");
            var game=EditorWindow.GetWindow(typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView"));game.maximized=true;game.Focus();
            SessionState.SetBool(ReviewKey,true);EditorApplication.isPlaying=true;
        }
        private sealed class NightReview:MonoBehaviour
        {
            void Awake(){DontDestroyOnLoad(gameObject);}
            IEnumerator Start()
            {
                const string reviewOutput=DetroitHorrorPolishBuilder.Evidence;
                Directory.CreateDirectory(reviewOutput);
                Application.runInBackground=true;PlayerMenuUI.AllowUnfocusedReviewInput=true;
                yield return new WaitUntil(()=>SessionController.Instance);
                yield return new WaitForSecondsRealtime(2);
                SessionController.Instance.preferredRole=PlayerRole.Hunter;
                var host=SessionController.Instance.StartLocalHostAsync("127.0.0.1",7895,"DetroitNeighborhood");while(!host.IsCompleted)yield return null;
                yield return new WaitUntil(()=>NetworkPlayerCharacter.LocalPlayer&&MatchStateNetwork.Instance&&MatchStateNetwork.Instance.IsSpawned);
                var actor=NetworkPlayerCharacter.LocalPlayer;var match=MatchStateNetwork.Instance;
                var bot=match.SpawnBotSurvivorServer();bot.GetComponent<SurvivorTactics>().enabled=false;
                actor.SetLobbyReadyRpc(true);match.RequestAdvanceRoundOrEndServerRpc();yield return null;match.RequestAdvanceRoundOrEndServerRpc();
                yield return new WaitUntil(()=>match.Phase.Value==MatchPhase.Playing);
                actor.GetComponent<HunterBotController>().enabled=false;
                foreach(var camera in Camera.allCameras)ConfigureCamera(camera);
                var door=Object.FindObjectsByType<DoorInteractable>().OrderBy(d=>Vector3.Distance(d.transform.position,new Vector3(-30,1,15))).First();
                actor.TeleportServer(door.transform.position+door.transform.right*.6f-door.transform.forward*1.4f+Vector3.up*.06f,door.transform.eulerAngles.y);
                yield return new WaitForSecondsRealtime(8);ScreenCapture.CaptureScreenshot(reviewOutput+"/game_closed_door.png");
                door.InteractServer(actor);yield return new WaitForSecondsRealtime(2);ScreenCapture.CaptureScreenshot(reviewOutput+"/game_open_door.png");
                yield return new WaitForSecondsRealtime(1);door.InteractServer(actor);yield return new WaitForSecondsRealtime(2);
                actor.TeleportServer(new Vector3(-37,.15f,1),90);yield return new WaitForSecondsRealtime(3);ScreenCapture.CaptureScreenshot(reviewOutput+"/game_night_street.png");
                yield return new WaitForSecondsRealtime(4);ScreenCapture.CaptureScreenshot(reviewOutput+"/game_mist_later.png");
                var mist=Object.FindObjectsByType<MeshRenderer>().Where(r=>r.name.StartsWith("Drifting ground mist")).ToArray();
                var performance=new List<string>();
                foreach(bool enabled in new[]{true,false})
                {
                    foreach(var renderer in mist)renderer.enabled=enabled;
                    yield return new WaitForSecondsRealtime(1);
                    var samples=new List<float>();float until=Time.realtimeSinceStartup+4;
                    while(Time.realtimeSinceStartup<until){yield return null;if(Time.unscaledDeltaTime<.25f)samples.Add(Time.unscaledDeltaTime*1000);}
                    samples.Sort();
                    if(samples.Count>0)performance.Add("Unity Editor, native Game view, local host, mist "+(enabled?"ON":"OFF")+": median "+samples[samples.Count/2].ToString("F2")+" ms; p95 "+samples[Mathf.Min(samples.Count-1,(int)(samples.Count*.95f))].ToString("F2")+" ms; "+samples.Count+" frames.");
                    ScreenCapture.CaptureScreenshot(reviewOutput+"/game_mist_"+(enabled?"on":"off")+".png");yield return new WaitForEndOfFrame();
                }
                foreach(var renderer in mist)renderer.enabled=true;
                File.WriteAllLines(reviewOutput+"/frame_timing.txt",performance);
                File.WriteAllText(reviewOutput+"/game_review_ready.txt","Playing DetroitNeighborhood: night/fog, detailed door toggled open and closed.\n"+RenderSettings.fogMode+" "+RenderSettings.fogDensity+"\nMist visible with depth occlusion; "+mist.Length+" outdoor volumes restored after timing check.");
            }
        }
    }
}
#endif
