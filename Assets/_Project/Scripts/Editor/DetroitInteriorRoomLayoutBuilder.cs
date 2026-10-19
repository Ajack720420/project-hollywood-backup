#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectHollywood.Editor
{
    /// <summary>Enclose the furnished bedrooms and bathrooms while retaining the exterior shell and rear hallway.</summary>
    public static class DetroitInteriorRoomLayoutBuilder
    {
        const string Output = "../Porting/DetroitNeighborhood/InteriorLayoutFix";
        const string Assets = "Assets/_Project/DetroitInteriorLayout";
        const string RootName = "09 Enclosed bedrooms and bathrooms";
        const float WallHeight = 2.57f, WallThickness = .13f;
        static readonly List<string> checks = new List<string>();
        static readonly List<string> failures = new List<string>();
        static readonly Dictionary<string,Mesh> meshCache = new Dictionary<string,Mesh>();

        static Transform[] Homes() => GameObject.Find("07 Furnished households and daily life").transform.Cast<Transform>().Where(t => t.name.StartsWith("Home ")).ToArray();
        static Transform Group(Transform parent, string name)
        {
            var result = new GameObject(name).transform;
            result.SetParent(parent, false);
            return result;
        }
        static Material Finish(string prefix, int home) => AssetDatabase.LoadAssetAtPath<Material>($"Assets/_Project/DetroitInteriorPolish/Materials/{prefix}_Home{home:00}.mat") ?? throw new InvalidOperationException("Missing existing Flint finish " + prefix);
        static string ObjectId(UnityEngine.Object value) => GlobalObjectId.GetGlobalObjectIdSlow(value).ToString();

        [MenuItem("ProjectHollywood/Detroit/Correct Bedroom And Bathroom Layouts")]
        public static void ApplyAndValidate()
        {
            Directory.CreateDirectory(Output);
            Directory.CreateDirectory(Assets + "/Meshes");
            var backup = Output + "/DetroitNeighborhood.before-room-layout.unity";
            if (!File.Exists(backup)) File.Copy(DetroitNeighborhoodBuilder.ScenePath, backup);
            var scene = EditorSceneManager.OpenScene(DetroitNeighborhoodBuilder.ScenePath, OpenSceneMode.Single);
            var old = GameObject.Find(RootName);
            var originalNetwork = UnityEngine.Object.FindObjectsByType<NetworkObject>().Where(n => !old || !n.transform.IsChildOf(old.transform)).Select(ObjectId).OrderBy(x => x).ToArray();
            if (originalNetwork.Length != 52) throw new InvalidOperationException("Expected the original 52 scene network objects.");
            var originalCollision = PreservedCollisionSignature();
            File.WriteAllLines(Output + "/original_network_ids.txt", originalNetwork);
            File.WriteAllText(Output + "/preserved_collision_before.sha256", originalCollision);
            if (old) UnityEngine.Object.DestroyImmediate(old);
            var root = Group(null, RootName);
            meshCache.Clear();
            var homes = Homes();
            var lots = GameObject.Find("02 Modular Detroit lots").transform;
            for (int i = 0; i < homes.Length; i++)
            {
                var home = homes[i];
                var house = lots.GetChild(i).Find("HOUSE");
                var divider = house.Find("Room divider");
                if (divider) UnityEngine.Object.DestroyImmediate(divider.gameObject);
                foreach (var partition in home.Cast<Transform>().Where(t => t.name == "Bathroom privacy partition").ToArray()) UnityEngine.Object.DestroyImmediate(partition.gameObject);
                var layer = Group(root, $"Home {i+1:00} enclosed rooms");
                layer.SetPositionAndRotation(home.position, home.rotation);
                EncloseRooms(layer, i+1);
                ArrangeBedroom(home, layer, i+1);
                UpdateBathroom(home, i+1);
            }
            Physics.SyncTransforms();
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Exception error = null;
            try
            {
                DetroitNeighborhoodBuilder.Validate();
                DetroitWildernessBuilder.ValidatePerimeter();
                DetroitPolishBuilder.ValidateDestinations();
                DetroitHouseholdDressingBuilder.ValidateFurnishing(68);
                DetroitHouseholdDressingBuilder.ValidateHouseholdContents();
                ValidateRooms(originalNetwork, originalCollision);
            }
            catch (Exception e) { error = e; Debug.LogException(e); }
            ScheduleCaptures(error);
        }

        public static void ValidateAndCaptureExisting()
        {
            EditorSceneManager.OpenScene(DetroitNeighborhoodBuilder.ScenePath, OpenSceneMode.Single);
            Exception error = null;
            try
            {
                DetroitNeighborhoodBuilder.Validate();DetroitWildernessBuilder.ValidatePerimeter();DetroitPolishBuilder.ValidateDestinations();
                DetroitHouseholdDressingBuilder.ValidateFurnishing(68);DetroitHouseholdDressingBuilder.ValidateHouseholdContents();
                ValidateRooms(File.ReadAllLines(Output+"/original_network_ids.txt"),File.ReadAllText(Output+"/preserved_collision_before.sha256").Trim());
            }
            catch(Exception e){error=e;Debug.LogException(e);}
            ScheduleCaptures(error);
        }

        static void EncloseRooms(Transform layer, int home)
        {
            var wall = Finish("Flint_PaintedPlaster", home);
            var trim = Finish("Flint_Trim", home);
            // The rear door occupies x=3.825..5.175. These walls retain its full opening and a 1.67 m hall.
            Wall(layer, "Bedroom front wall", new Vector3(7.15f, WallHeight/2, 5.9f), new Vector3(3.5f, WallHeight, WallThickness), wall, trim);
            Wall(layer, "Bedroom west wall front pier", new Vector3(5.4f, WallHeight/2, 6.075f), new Vector3(WallThickness, WallHeight, .35f), wall, trim);
            Wall(layer, "Bedroom west wall rear", new Vector3(5.4f, WallHeight/2, 8.75f), new Vector3(WallThickness, WallHeight, 2.3f), wall, trim);
            Wall(layer, "Bedroom door lintel", new Vector3(5.4f, (WallHeight+2.2f)/2, 6.925f), new Vector3(WallThickness, WallHeight-2.2f, 1.35f), wall, trim);
            Door(layer, "Bedroom door", new Vector3(5.4f,0,6.335f), -90, 1.2f, 90, trim);
            Wall(layer, "Bathroom front wall", new Vector3(1.225f, WallHeight/2, 7.75f), new Vector3(2.25f, WallHeight, WallThickness), wall, trim);
            Wall(layer, "Bathroom return wall", new Vector3(3.6f, WallHeight/2, 8.825f), new Vector3(WallThickness, WallHeight, 2.15f), wall, trim);
            Wall(layer, "Bathroom door lintel", new Vector3(2.975f, (WallHeight+2.2f)/2, 7.75f), new Vector3(1.25f, WallHeight-2.2f, WallThickness), wall, trim);
            Door(layer, "Bathroom door", new Vector3(2.41f,0,7.75f), 0, 1.08f, -90, trim);
        }

        static GameObject Box(Transform parent, string name, Vector3 at, Vector3 size, Material mat, bool solid = true)
        {
            var go = ProjectSetup.CreateStaticBox(parent, name, at, size, mat);
            if (!solid) UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
            go.isStatic = true;
            var key = $"MetricCube_{size.x:F4}_{size.y:F4}_{size.z:F4}".Replace('.', '_');
            if (!meshCache.TryGetValue(key, out var mesh))
            {
                string path = Assets + "/Meshes/" + key + ".asset";
                mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if (!mesh)
                {
                    mesh = UnityEngine.Object.Instantiate(go.GetComponent<MeshFilter>().sharedMesh);
                    var vertices = mesh.vertices; var normals = mesh.normals; var uv = new Vector2[vertices.Length];
                    for (int i = 0; i < vertices.Length; i++)
                    {
                        var p = Vector3.Scale(vertices[i], size); var n = normals[i];
                        uv[i] = Mathf.Abs(n.y) > .5f ? new Vector2(p.x,p.z) : Mathf.Abs(n.x) > .5f ? new Vector2(p.z,p.y) : new Vector2(p.x,p.y);
                    }
                    mesh.name = key; mesh.uv = uv; mesh.RecalculateTangents();
                    AssetDatabase.CreateAsset(mesh, path);
                }
                meshCache[key] = mesh;
            }
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            return go;
        }
        static void Wall(Transform layer, string name, Vector3 at, Vector3 size, Material wall, Material trim)
        {
            Box(layer, name, at, size, wall);
            bool alongX = size.x > size.z;
            foreach (int side in new[]{-1,1})
            {
                var offset = alongX ? Vector3.forward * side * (size.z/2+.014f) : Vector3.right * side * (size.x/2+.014f);
                if (at.y-size.y/2 < .01f) Box(layer, name + " skirting " + side, at + offset + Vector3.up*(.065f-at.y), alongX ? new Vector3(size.x,.13f,.025f) : new Vector3(.025f,.13f,size.z), trim, false);
                if (at.y+size.y/2 > WallHeight-.01f) Box(layer, name + " ceiling trim " + side, at + offset + Vector3.up*(WallHeight-.035f-at.y), alongX ? new Vector3(size.x,.07f,.025f) : new Vector3(.025f,.07f,size.z), trim, false);
            }
        }
        static void Door(Transform layer, string name, Vector3 hinge, float yaw, float width, float angle, Material mat)
        {
            var door = ProjectSetup.CreateSceneDoor(layer.TransformPoint(hinge), layer.rotation*Quaternion.Euler(0,yaw,0), mat);
            door.name = layer.name + " / " + name; door.transform.SetParent(layer, true); door.openAngleYaw = angle;
            var leaf = door.hingePivot.GetChild(0);
            leaf.localPosition = new Vector3(width/2,1.085f,0); leaf.localScale = new Vector3(width-.03f,2.12f,.075f);
            var wood = AssetDatabase.LoadAssetAtPath<Material>("Assets/DetroitModularHomes2026/Generated/Materials/DHI_black_metal.mat");
            Box(door.transform, "Left door jamb", new Vector3(-.045f,1.1f,0), new Vector3(.07f,2.2f,.18f), mat);
            Box(door.transform, "Right door jamb", new Vector3(width+.045f,1.1f,0), new Vector3(.07f,2.2f,.18f), mat);
            Box(door.transform, "Door architrave header", new Vector3(width/2,2.2f,0), new Vector3(width+.16f,.08f,.18f), mat);
            foreach (int face in new[]{-1,1})
            {
                foreach (float y in new[]{.58f,1.57f}) Box(door.hingePivot, "Door raised panel", new Vector3(width/2,y,face*.044f), new Vector3(width*.70f,.74f,.012f), mat, false);
                Box(door.hingePivot, "Door handle escutcheon", new Vector3(width-.13f,1.03f,face*.057f), new Vector3(.055f,.12f,.025f), wood, false);
                Box(door.hingePivot, "Door lever", new Vector3(width-.18f,1.03f,face*.09f), new Vector3(.15f,.026f,.045f), wood, false);
            }
            foreach (var t in door.hingePivot.GetComponentsInChildren<Transform>()) t.gameObject.isStatic = false;
        }

        static LODGroup Furniture(Transform home, string category) => home.GetComponentsInChildren<LODGroup>().FirstOrDefault(g => g.name.StartsWith(category+" — "));
        static void ArrangeBedroom(Transform home, Transform layer, int number)
        {
            var bed = Furniture(home,"bed") ?? throw new InvalidOperationException("Bedroom bed missing");
            bed.transform.localPosition = new Vector3(6.45f,0,8.65f); bed.transform.localRotation = Quaternion.Euler(0,180,0);
            Physics.SyncTransforms();
            var night = Furniture(home,"nightstand");
            if (night)
            {
                var old = night.transform.position;
                var oldLamp = home.GetComponentsInChildren<LODGroup>().Where(g => g.name.StartsWith("table_lamp — ")).OrderBy(g => (g.transform.position-old).sqrMagnitude).FirstOrDefault();
                var bounds = VisualBounds(bed);
                float width = Mathf.Abs(home.InverseTransformPoint(bounds.max).x-home.InverseTransformPoint(bounds.min).x);
                night.transform.localPosition = new Vector3(6.45f+width/2+.34f,0,9.15f);
                var delta = night.transform.position-old;
                if (oldLamp && Vector3.Distance(oldLamp.transform.position, old) < 1.5f) oldLamp.transform.position += delta;
                var polish = GameObject.Find("08 Flint interior finishes and lighting").transform.GetChild(number-1);
                var light = polish.GetComponentsInChildren<Light>().Where(l => l.name == "Warm table lamp glow" && Vector3.Distance(l.transform.position,old) < 1.8f).OrderBy(l => (l.transform.position-old).sqrMagnitude).FirstOrDefault();
                if (light) light.transform.position += delta;
            }
            var screen = Furniture(home,"screen");
            if (screen) { screen.transform.localPosition = new Vector3(7.1f,0,6.09f); screen.transform.localRotation = Quaternion.identity; }
            foreach (var art in home.GetComponentsInChildren<LODGroup>().Where(g => g.name.StartsWith("wall_art — ") && Mathf.Abs(g.transform.localPosition.x-4.63f)<.25f).ToArray())
            { art.transform.localPosition = new Vector3(7.1f,1.65f,5.815f); art.transform.localRotation = Quaternion.Euler(0,180,0); }
            var locker = UnityEngine.Object.FindObjectsByType<HidingSpotInteractable>().Single(s => s.spotDisplayName == $"House {number:00} utility locker");
            locker.transform.position = home.TransformPoint(new Vector3(8.35f,0,6.95f));
            var marker = GameObject.Find($"LockerExit_House {number:00} utility locker"); marker.transform.position = locker.entryPoint.position;
            foreach (Transform markerTransform in GameObject.Find("Household access checkpoints").transform)
            {
                if (markerTransform.name == home.name + " / Bedroom approach") markerTransform.position = home.TransformPoint(new Vector3(6.25f,.04f,7));
            }
        }
        static void UpdateBathroom(Transform home, int number)
        {
            var vanity=Furniture(home,"vanity");
            if(vanity)
            {
                var delta=home.TransformPoint(new Vector3(2.95f,0,9.55f))-vanity.transform.position;
                vanity.transform.position+=delta;
                foreach(var toiletries in home.GetComponentsInChildren<LODGroup>().Where(g=>g.name.StartsWith("toiletries — ")))toiletries.transform.position+=delta;
            }
            foreach (var towel in home.GetComponentsInChildren<LODGroup>().Where(g => g.name.StartsWith("towel_rail_and_towel — ")))
                towel.transform.localPosition = new Vector3(.12f,1.3f,8.45f);
            foreach (Transform marker in GameObject.Find("Household access checkpoints").transform)
                if (marker.name == home.name + " / Bathroom standing space") marker.position = home.TransformPoint(new Vector3(2.95f,.04f,8.5f));
            var polish = GameObject.Find("08 Flint interior finishes and lighting").transform.GetChild(number-1);
            foreach (Transform item in polish)
            {
                var p = item.localPosition;
                if (item.name == "Bathroom inner tile front") p.z=7.822f;
                else if (item.name == "Bathroom inner tile return") p.x=3.527f;
                else if (item.name == "Bathroom tile cap front") p.z=7.822f;
                else if (item.name == "Bathroom tile cap return") p.x=3.525f;
                item.localPosition=p;
            }
        }
        static Bounds VisualBounds(LODGroup item)
        {
            var renderers=item.GetLODs()[0].renderers;var bounds=renderers[0].bounds;
            foreach(var r in renderers) bounds.Encapsulate(r.bounds);
            return bounds;
        }

        static bool Excluded(Collider c)
        {
            if (c.name == "Room divider" || c.name == "Bathroom privacy partition") return true;
            var root = GameObject.Find(RootName); if(root && c.transform.IsChildOf(root.transform)) return true;
            var spot = c.GetComponentInParent<HidingSpotInteractable>(); if(spot && spot.spotDisplayName.StartsWith("House "))return true;
            var lod = c.GetComponentInParent<LODGroup>();
            return lod && new[]{"bed — ","nightstand — ","table_lamp — ","screen — ","wall_art — ","towel_rail_and_towel — ","vanity — ","toiletries — "}.Any(prefix => lod.name.StartsWith(prefix));
        }
        static string PreservedCollisionSignature()
        {
            var rows = UnityEngine.Object.FindObjectsByType<Collider>(FindObjectsInactive.Include).Where(c => !Excluded(c)).Select(c =>
            {
                string shape = c is BoxCollider b ? b.center.ToString("F5")+b.size.ToString("F5") : c is MeshCollider m ? ObjectId(m.sharedMesh)+m.convex : c.GetType().Name;
                return ObjectId(c)+" "+c.enabled+" "+c.isTrigger+" "+c.transform.position.ToString("F5")+c.transform.rotation.ToString("F5")+c.transform.lossyScale.ToString("F5")+shape;
            }).OrderBy(x => x);
            using(var hash=SHA256.Create())return BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(string.Join("\n",rows)))).Replace("-","").ToLowerInvariant();
        }
        static void Check(bool pass, string name) {checks.Add((pass?"PASS ":"FAIL ")+name);if(!pass) failures.Add(name);}
        static bool EnclosureBlocks(Transform layer, Vector3 from, Vector3 to)
        {
            var delta=to-from;
            return Physics.RaycastAll(from,delta.normalized,delta.magnitude-.04f,~0,QueryTriggerInteraction.Ignore).Any(hit => hit.transform.IsChildOf(layer));
        }
        static void ValidateRooms(string[] originals, string originalCollision)
        {
            checks.Clear(); failures.Clear(); Physics.SyncTransforms();
            string after=PreservedCollisionSignature();File.WriteAllText(Output+"/preserved_collision_after.sha256",after);
            Check(originalCollision==after,"All unaffected exterior, furniture, door, fence, route and scenery colliders retained exactly");
            var network=UnityEngine.Object.FindObjectsByType<NetworkObject>();
            Check(originals.All(id => network.Any(n => ObjectId(n)==id)),"All original 52 network object identities retained");
            Check(network.Length==68,"68 scene network objects: original52 plus16 operable room doors");
            var hashes=network.Select(n=>new SerializedObject(n).FindProperty("GlobalObjectIdHash").uintValue).ToArray();
            Check(hashes.All(h=>h!=0)&&hashes.Distinct().Count()==68,"Every scene network object has a nonzero unique saved identity hash");
            Check(GameObject.Find("07 Furnished households and daily life").GetComponentsInChildren<LODGroup>().Length==416,"All416furniture instances retained");
            var root=GameObject.Find(RootName).transform;var homes=Homes();
            for(int i=0;i<homes.Length;i++)
            {
                var home=homes[i];var layer=root.GetChild(i);var bed=Furniture(home,"bed");var toilet=Furniture(home,"toilet");
                Check(!GameObject.Find("02 Modular Detroit lots").transform.GetChild(i).Find("HOUSE/Room divider"),home.name+" / obsolete freestanding divider removed");
                Check(layer.GetComponentsInChildren<DoorInteractable>().Length==2,home.name+" / bedroom and bathroom have operable doors");
                foreach(var door in layer.GetComponentsInChildren<DoorInteractable>())
                {
                    var leaf=door.hingePivot.GetChild(0);
                    var center=door.transform.position+door.transform.right*leaf.localPosition.x;
                    var rotation=door.hingePivot.localRotation;
                    Check(Physics.RaycastAll(center+door.transform.forward*.6f+Vector3.up, -door.transform.forward,1.2f,~0,QueryTriggerInteraction.Ignore).Any(hit=>hit.collider==door.blockingCollider),door.name+" / closed leaf blocks passage");
                    door.hingePivot.localRotation=Quaternion.Euler(0,door.openAngleYaw,0);Physics.SyncTransforms();
                    foreach(int side in new[]{-1,1})Check(GameplayPhysics.CanOccupy(center+door.transform.forward*(side*.8f)+Vector3.up*.06f,1.8f,.38f,null),door.name+" / open doorway approach capsule "+side);
                    door.hingePivot.localRotation=rotation;Physics.SyncTransforms();
                }
                foreach(var eye in new[]{new Vector3(4.2f,1.65f,1),new Vector3(2.1f,1.65f,2.6f),new Vector3(6.6f,1.65f,2.25f),new Vector3(2.05f,1.65f,6),new Vector3(4.5f,1.65f,7)})
                {
                    foreach(float height in new[]{.5f,.9f,1.15f})
                    {
                        var target=bed.transform.position+Vector3.up*height;
                        Check(EnclosureBlocks(layer,home.TransformPoint(eye),target),home.name+" / closed bedroom blocks bed sightline from "+eye+" at "+height);
                    }
                    Check(EnclosureBlocks(layer,home.TransformPoint(eye),toilet.transform.position+Vector3.up*.65f),home.name+" / closed bathroom blocks toilet sightline from "+eye);
                }
                foreach(var p in new[]{new Vector3(6.25f,.06f,7),new Vector3(6.9f,.06f,6.95f),new Vector3(2.95f,.06f,8.5f),new Vector3(4.5f,.06f,8.7f)})
                    Check(GameplayPhysics.CanOccupy(home.TransformPoint(p),1.8f,.38f,null),home.name+" / full-height player standing clearance at "+p);
                foreach(var wall in layer.GetComponentsInChildren<BoxCollider>().Where(c=>!c.GetComponentInParent<DoorInteractable>()))
                {
                    var overlapping=Physics.OverlapBox(wall.bounds.center,wall.bounds.extents-Vector3.one*.004f,Quaternion.identity,~0,QueryTriggerInteraction.Ignore)
                        .Where(c=>c!=wall&&c.enabled&&c.GetComponentInParent<LODGroup>()).Select(c=>c.GetComponentInParent<LODGroup>().name).Distinct().ToArray();
                    Check(overlapping.Length==0,home.name+" / room wall avoids furniture: "+wall.name+" "+string.Join(",",overlapping));
                }
            }
            foreach(var renderer in root.GetComponentsInChildren<MeshRenderer>())
                Check(renderer.sharedMaterial&&renderer.sharedMaterial.shader.name=="Universal Render Pipeline/Lit",renderer.name+" / existing URP finish valid");
            checks.Add("Failures: "+failures.Count);File.WriteAllLines(Output+"/room_layout_validation.txt",checks);
            if(failures.Count>0)throw new InvalidOperationException(string.Join("; ",failures));
        }

        static void ScheduleCaptures(Exception validationError)
        {
            var output=Output+"/after";
            if(Directory.Exists(output)&&Directory.GetFiles(output,"*.png").Length!=0)
                throw new InvalidOperationException("Capture output must be fresh; preserve prior images before this run.");
            int homeIndex=0;var completed=new List<string>();
            EditorUtility.UnloadUnusedAssetsImmediate();GC.Collect();
            double next=EditorApplication.timeSinceStartup+1.5;
            EditorApplication.CallbackFunction tick=null;
            tick=()=>
            {
                EditorApplication.QueuePlayerLoopUpdate();if(EditorApplication.timeSinceStartup<next)return;
                try
                {
                    completed.AddRange(CaptureHome(homeIndex++));
                    EditorUtility.UnloadUnusedAssetsImmediate();GC.Collect();
                    // Real editor/player frames retire render requests and deferred GPU resources between houses.
                    if(homeIndex<8){next=EditorApplication.timeSinceStartup+1;return;}
                    EditorApplication.update-=tick;
                    if(validationError!=null){EditorApplication.Exit(1);return;}
                    if(completed.Count!=32||completed.Distinct().Count()!=32||completed.Any(p=>!File.Exists(p)||new FileInfo(p).Length==0)||Directory.GetFiles(output,"*.png").Length!=32)
                        throw new InvalidOperationException("All32fresh saved-scene captures are required.");
                    File.WriteAllLines(Output+"/capture_completion.txt",new[]{"Images: 32","Resolution: 1280x720 (unchanged16:9camera position/target/FOV)","Validation failures: 0","One house per editor update, with real frame cleanup between houses"}.Concat(completed));
                    File.WriteAllText(Output+"/applied.txt","Eight enclosed bedrooms and bathrooms; 16 functional room doors; 416 furniture instances retained.\nOriginal52network identities retained;68total with room doors.\nCentral rear hall1.67m clear; front/rear exits preserved.\n32fresh1280x720saved-scene player-height captures completed across editor frames.\n");
                    Debug.Log("[DetroitRoomLayout] Saved enclosed rooms, door/access/contents/visibility gates and 32 captures PASS.");
                    EditorApplication.Exit(0);
                }
                catch(Exception e){EditorApplication.update-=tick;Debug.LogException(e);EditorApplication.Exit(1);}
            };
            EditorApplication.update+=tick;
        }
        static string[] CaptureHome(int index)
        {
            var camera=Camera.main;var position=camera.transform.position;var rotation=camera.transform.rotation;float fov=camera.fieldOfView;
            var files=new List<string>();
            try
            {
                var h=Homes()[index];string prefix=Output+$"/after/Home_{index+1:00}_";
                files.Add(CaptureAt(camera,prefix+"LivingKitchen.png",h.TransformPoint(new Vector3(4.2f,1.7f,1)),h.TransformPoint(new Vector3(1.6f,1,4.4f)),83));
                files.Add(CaptureAt(camera,prefix+"Bedroom.png",h.TransformPoint(new Vector3(6.8f,1.65f,7)),h.TransformPoint(new Vector3(6.6f,1,8.8f)),79));
                files.Add(CaptureAt(camera,prefix+"Bathroom.png",h.TransformPoint(new Vector3(2.95f,1.65f,8.3f)),h.TransformPoint(new Vector3(1.1f,.95f,9.05f)),79));
                files.Add(CaptureAt(camera,prefix+"HallAndBedroomDoor.png",h.TransformPoint(new Vector3(4.3f,1.65f,5.7f)),h.TransformPoint(new Vector3(5.4f,1.25f,7.1f)),80));
                return files.ToArray();
            }
            finally{camera.transform.SetPositionAndRotation(position,rotation);camera.fieldOfView=fov;}
        }
        static string CaptureAt(Camera camera,string path,Vector3 at,Vector3 target,float fov)
        {
            const int width=1280,height=720;
            Directory.CreateDirectory(Path.GetDirectoryName(path));camera.transform.position=at;camera.transform.LookAt(target);camera.fieldOfView=fov;
            var buffer=new RenderTexture(width,height,24);var old=RenderTexture.active;var oldTarget=camera.targetTexture;Texture2D pixels=null;
            try
            {
                camera.targetTexture=buffer;
                for(int frame=0;frame<3;frame++)RenderPipeline.SubmitRenderRequest(camera,new RenderPipeline.StandardRequest{destination=buffer});
                RenderTexture.active=buffer;pixels=new Texture2D(width,height,TextureFormat.RGB24,false);
                pixels.ReadPixels(new Rect(0,0,width,height),0,0);pixels.Apply();File.WriteAllBytes(path,pixels.EncodeToPNG());return path;
            }
            finally
            {
                camera.targetTexture=oldTarget;RenderTexture.active=old;if(pixels)UnityEngine.Object.DestroyImmediate(pixels);
                buffer.Release();UnityEngine.Object.DestroyImmediate(buffer);
            }
        }
    }
}
#endif
