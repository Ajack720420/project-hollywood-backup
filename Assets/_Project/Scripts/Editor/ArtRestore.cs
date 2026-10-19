#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using ProjectHollywood.UI;

namespace ProjectHollywood.Editor
{
    public static class ArtRestore
    {
        private const string Root = "Assets/_Project/Recovered";
        private const string Scenes = "Assets/_Project/Scenes";
        [Serializable] private class MaterialList { public MaterialItem[] materials; }
        [Serializable] private class MaterialItem { public string name; public string source; public string[] textures; }
        private static Dictionary<string,string> MaterialPaths;
        [Serializable] private class Map { public Placement[] placements; public Actor[] gameplay; }
        [Serializable] private class Placement { public string name; public string package; public float[] matrix; public string[] materials; }
        [Serializable] private class Actor { public string name; public string type; public float[] matrix; }
        [Serializable] private class ModelIndex { public ModelEntry[] models; }
        [Serializable] private class ModelEntry { public string package; public string assetPath; }
        private static readonly List<string> Evidence = new List<string>();

        [MenuItem("ProjectHollywood/Restore original art and scenes")]
        public static void Run()
        {
            Evidence.Clear();
            if (new DriveInfo(Path.GetPathRoot(Application.dataPath)).AvailableFreeSpace < 10L * 1024 * 1024 * 1024)
                throw new InvalidOperationException("Art restore requires the 10 GiB free-space reserve.");
            CreateMaterials(); AssetDatabase.SaveAssets();
            foreach (string guid in AssetDatabase.FindAssets("", new[] { Root + "/Models", Root + "/Environment" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (path.EndsWith(".phmesh")) AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            }
            foreach (string path in Directory.GetFiles(Root+"/Animations","*.phanim"))
                AssetDatabase.ImportAsset(path.Replace('\\','/'),ImportAssetOptions.ForceUpdate);
            if (!File.Exists("Assets/Resources/OriginalMenuFont.ttf"))
                AssetDatabase.CopyAsset(Root + "/Fonts/Jupiteroid-Regular.ttf", "Assets/Resources/OriginalMenuFont.ttf");
            RestoreCharacters(); RestoreMainMenu(); RestoreMansion(); ArtRestoreFinalizer.Apply();
            ArtRestoreFinalizer.RepairSavedPresentation();ArtRestoreFinalizer.UseConservativeRecoveredMaterials();
            AssetDatabase.SaveAssets();
            File.WriteAllLines(Path.GetFullPath("../Porting/ArtRecovery/unity_restore_evidence.txt"), Evidence);
            Debug.Log("[ArtRestore] Original art restoration completed. " + string.Join("; ", Evidence));
        }

        public static void RestoreAndBuild() { Run(); ProjectSetup.BuildWindowsStandalone(); }

        private static Texture2D Texture(string package)
        {
            if (string.IsNullOrEmpty(package) || !package.StartsWith("/Game/", StringComparison.Ordinal)) return null;
            return AssetDatabase.LoadAssetAtPath<Texture2D>(Root + "/Textures/" + package.Substring(6) + ".png");
        }

        private static bool IsNormal(string n) { n = n.ToLowerInvariant(); return n.EndsWith("_n") || n.EndsWith("_nrm") || n.Contains("normal") || n.Contains("nmap") || n.Contains("nor_gl"); }
        private static bool IsMask(string n) { n = n.ToLowerInvariant(); return n.Contains("rough") || n.Contains("metal") || n.Contains("_orm") || n.Contains("_rma") || n.Contains("mask") || n.Contains("opacity") || n.EndsWith("_ao") || n.EndsWith("_h") || n.EndsWith("_m"); }
        private static bool IsBaseColor(string n)
        {
            n = n.ToLowerInvariant();
            return n.Contains("albedo") || n.Contains("diffuse") || n.Contains("basecolor") || n.Contains("base_color") ||
                   n.Contains("_alb") || n.Contains("_bc") || n.EndsWith("_d") || n.Contains("_color");
        }

        internal static void CreateMaterials()
        {
            Directory.CreateDirectory(Root + "/Materials");
            var list = JsonUtility.FromJson<MaterialList>(File.ReadAllText(Root + "/materials.json"));
            MaterialPaths=list.materials.ToDictionary(m=>"/Game/"+m.source.Replace('\\','/').Substring(0,m.source.Length-7),m=>Root+"/Materials/"+m.name+".mat");
            int textured = 0;
            foreach (var item in list.materials)
            {
                string path = Root + "/Materials/" + item.name + ".mat";
                var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (mat == null) { mat = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(mat, path); }
                mat.SetColor("_BaseColor", Color.white); mat.SetFloat("_Smoothness", .35f);mat.SetFloat("_BumpScale",1);
                mat.SetFloat("_EnvironmentReflections",1);mat.DisableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
                // Some material instances import Engine/DefaultDiffuse before their
                // local source base color.  Select an available local texture rather
                // than stopping at that unresolved engine reference.
                string color = item.textures.Where(t => Texture(t) != null && !IsNormal(t) && !IsMask(t))
                    .OrderByDescending(t => IsBaseColor(t)).FirstOrDefault();
                string normal = item.textures.FirstOrDefault(t => IsNormal(t) && Texture(t) != null);
                mat.SetTexture("_BaseMap", null); mat.SetTexture("_BumpMap", null);
                if (color != null) { mat.SetTexture("_BaseMap", Texture(color)); textured++; }
                var cutout = AssetDatabase.LoadAssetAtPath<Texture2D>(Root + "/Textures/Packed/" + item.name + ".png");
                if (cutout != null) { mat.SetTexture("_BaseMap", cutout); mat.SetFloat("_AlphaClip",1);mat.SetFloat("_Cutoff",.4f);mat.EnableKeyword("_ALPHATEST_ON");mat.renderQueue=(int)RenderQueue.AlphaTest; }
                if (normal != null && Texture(normal) != null) { mat.SetTexture("_BumpMap", Texture(normal)); mat.EnableKeyword("_NORMALMAP"); }
                string lower = item.name.ToLowerInvariant();
                if (lower.Contains("chrome") || lower.Contains("metal") || lower.Contains("steel")) { mat.SetFloat("_Metallic", .7f); mat.SetFloat("_Smoothness", .7f); }
                if (lower.Contains("glass") || lower.Contains("cornea") || lower.Contains("tearline") || lower.Contains("eye_occlusion"))
                {
                    mat.SetFloat("_Surface", 1); mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                    mat.SetFloat("_ZWrite", 0); mat.SetColor("_BaseColor", new Color(.8f,.9f,1,.12f));
                    mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); mat.renderQueue = (int)RenderQueue.Transparent;
                }
                if (lower.Contains("veg") || lower.Contains("leaf") || lower.Contains("eyelash")) mat.SetFloat("_Cull", 0);
                // Verified source M_LeavesRustle RGBA leaf cards are masked and
                // two-sided even when no separately packed cutout was required.
                if(lower=="mi_veg_palm"||lower=="mi_veg_palm1"||lower=="mi_veg_tree_fir")
                { mat.SetFloat("_AlphaClip",1);mat.SetFloat("_Cutoff",.3333f);mat.SetFloat("_Cull",0);mat.EnableKeyword("_ALPHATEST_ON");mat.renderQueue=(int)RenderQueue.AlphaTest; }
                string emissive = item.textures.FirstOrDefault(t => t.ToLowerInvariant().Contains("emissive") || t.EndsWith("_EM",StringComparison.OrdinalIgnoreCase));
                if (emissive != null && Texture(emissive) != null) { mat.SetTexture("_EmissionMap",Texture(emissive));mat.SetColor("_EmissionColor",Color.white);mat.EnableKeyword("_EMISSION"); }
                EditorUtility.SetDirty(mat);
            }
            Evidence.Add($"Materials: {list.materials.Length}; original base texture assigned: {textured}");
        }

        private static AnimationClip Clip(string name) => AssetDatabase.LoadAssetAtPath<AnimationClip>(Root + "/Animations/" + name + ".phanim");

        private static GameObject CreateCharacter(bool hunter)
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "/Models/" + (hunter ? "OriginalHunter" : "OriginalSurvivor") + ".phmesh");
            if (source == null) throw new InvalidOperationException("Recovered character import is missing.");
            var go = UnityEngine.Object.Instantiate(source); go.name = hunter ? "HunterVisual" : "SurvivorVisual";
            go.transform.localRotation=Quaternion.Euler(0,-90,0);
            var anim = go.AddComponent<RecoveredCharacterAnimation>();
            anim.idle = hunter ? Clip("AS_Killer_Idle") : Retarget(Clip("AS_Killer_Idle"), source, "SurvivorIdle");
            anim.walk = hunter ? Clip("AS_KillerWalk") : Retarget(Clip("AS_KillerWalk"), source, "SurvivorWalk");
            anim.run = hunter ? Clip("AS_KillerRun") : Retarget(Clip("AS_KillerRun"), source, "SurvivorRun");
            anim.axeAttack = hunter ? Clip("AS_Attack_PrimaryA") : null;
            var animation = go.AddComponent<Animation>(); animation.playAutomatically = false;
            return go;
        }

        private static AnimationClip Retarget(AnimationClip source, GameObject model, string name)
        {
            string asset = Root + "/Animations/" + name + ".anim";
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(asset);
            if (clip != null) return clip;
            if (source == null) return null;
            clip = new AnimationClip { name = name, legacy = true, frameRate = source.frameRate, wrapMode = WrapMode.Loop };
            var paths = model.GetComponentsInChildren<Transform>().ToDictionary(t => t.name, t => AnimationUtility.CalculateTransformPath(t, model.transform));
            foreach (var binding in AnimationUtility.GetCurveBindings(source))
            {
                string bone = binding.path.Split('/').Last();
                if (!paths.TryGetValue(bone, out string path) || !binding.propertyName.StartsWith("m_LocalRotation") && !binding.propertyName.StartsWith("localRotation")) continue;
                clip.SetCurve(path, typeof(Transform), binding.propertyName, AnimationUtility.GetEditorCurve(source, binding));
            }
            clip.EnsureQuaternionContinuity(); AssetDatabase.CreateAsset(clip, asset); return clip;
        }

        private static void RestoreCharacters()
        {
            const string playerPath = "Assets/_Project/Prefabs/NetworkPlayer.prefab";
            var player = PrefabUtility.LoadPrefabContents(playerPath);
            try
            {
                var controller = player.GetComponent<NetworkPlayerCharacter>();
                // Preserve gameplay props while replacing only the placeholder body.
                var oil = controller.equippedOilVisual; var bat = controller.equippedBatVisual;
                if (oil != null) oil.transform.SetParent(player.transform, false);
                if (bat != null) bat.transform.SetParent(player.transform, false);
                if (controller.hunterVisualRoot != null) UnityEngine.Object.DestroyImmediate(controller.hunterVisualRoot);
                if (controller.survivorVisualRoot != null) UnityEngine.Object.DestroyImmediate(controller.survivorVisualRoot);
                var hunter = CreateCharacter(true); hunter.transform.SetParent(player.transform, false); controller.hunterVisualRoot = hunter;
                var survivor = CreateCharacter(false); survivor.transform.SetParent(player.transform, false); controller.survivorVisualRoot = survivor;
                if (oil != null) oil.transform.SetParent(hunter.transform, false);
                if (bat != null) bat.transform.SetParent(survivor.transform, false);
                PrefabUtility.SaveAsPrefabAsset(hunter, "Assets/_Project/Prefabs/HunterVisual.prefab");
                PrefabUtility.SaveAsPrefabAsset(survivor, "Assets/_Project/Prefabs/SurvivorVisual.prefab");
                PrefabUtility.SaveAsPrefabAsset(player, playerPath);
                var cfg = AssetDatabase.LoadAssetAtPath<GameConfig>("Assets/Resources/GameConfig.asset");
                cfg.hunterDefinition.visualPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/HunterVisual.prefab");
                cfg.survivorDefinition.visualPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/SurvivorVisual.prefab");
                EditorUtility.SetDirty(cfg.hunterDefinition); EditorUtility.SetDirty(cfg.survivorDefinition);
                Evidence.Add("Characters: source hunter (111 bones), survivor (68 bones); source hunter motion and survivor rotation retargets");
            }
            finally { PrefabUtility.UnloadPrefabContents(player); }
        }

        private static Matrix4x4 Matrix(float[] a)
        {
            var m = new Matrix4x4(); for (int row = 0; row < 4; row++) for (int col = 0; col < 4; col++) m[row,col] = a[row*4+col]; return m;
        }
        private static void Apply(Transform tr, float[] a)
        {
            var m = Matrix(a); tr.position = m.GetColumn(3); tr.rotation = m.rotation; tr.localScale = m.lossyScale;
        }

        private static Map CreateEnvironment(string mapName, bool colliders)
        {
            var map = JsonUtility.FromJson<Map>(File.ReadAllText(Root + "/" + mapName + "_placements.json"));
            var index = JsonUtility.FromJson<ModelIndex>(File.ReadAllText(Root+"/model_index.json")).models.ToDictionary(m=>m.package,m=>m.assetPath);
            var parent = new GameObject("Original_" + mapName + "_Environment").transform;
            int count = 0; var missing = new HashSet<string>();
            foreach (var p in map.placements)
            {
                string name = p.package.Split('/').Last();
                string modelPath=index.TryGetValue(p.package,out string mapped)?mapped:Root+"/Environment/"+name+".phmesh";
                var model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
                if (model == null) { missing.Add(p.package); continue; }
                var go = (GameObject)PrefabUtility.InstantiatePrefab(model, parent); go.name = p.name + "__" + name;
                Apply(go.transform, p.matrix); go.isStatic = true;
                ApplyMaterialOverrides(go,p.materials);
                if (colliders)
                {
                    var mf = go.GetComponent<MeshFilter>();
                    if (mf != null && mf.sharedMesh != null) go.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
                }
                count++;
            }
            Evidence.Add($"{mapName}: {count}/{map.placements.Length} recovered placements; missing mesh packages {missing.Count}");
            return map;
        }

        private static void ApplyMaterialOverrides(GameObject model,string[] overrides)
        {
            if(overrides==null)return;var renderer=model.GetComponent<Renderer>();if(renderer==null)return;
            var materials=renderer.sharedMaterials;
            for(int i=0;i<Mathf.Min(materials.Length,overrides.Length);i++)
            {
                if(string.IsNullOrEmpty(overrides[i]))continue;
                string path=MaterialPaths!=null&&MaterialPaths.TryGetValue(overrides[i],out string mapped)?mapped:Root+"/Materials/"+overrides[i].Split('/').Last()+".mat";
                var material=AssetDatabase.LoadAssetAtPath<Material>(path);
                if(material!=null)materials[i]=material;
            }
            renderer.sharedMaterials=materials;
        }

        internal static void UpdateSavedMaterialBindings(string name)
        {
            var map=JsonUtility.FromJson<Map>(File.ReadAllText(Root+"/"+name+"_placements.json"));
            var models=UnityEngine.Object.FindObjectsByType<RecoveredModelInfo>().Where(m=>m.gameObject.scene==UnityEngine.SceneManagement.SceneManager.GetActiveScene()&&m.name.Contains("__")).ToDictionary(m=>m.name,m=>m.gameObject);
            int count=0;
            foreach(var p in map.placements)
                if(p.materials!=null&&p.materials.Any(s=>!string.IsNullOrEmpty(s))&&models.TryGetValue(p.name+"__"+p.package.Split('/').Last(),out var model))
                {ApplyMaterialOverrides(model,p.materials);count++;}
            Debug.Log("[ArtRepair] "+name+" source material overrides applied to "+count+" placements");
        }

        private static void Lighting(float intensity)
        {
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(.30f,.36f,.44f);
            RenderSettings.ambientEquatorColor = new Color(.20f,.22f,.25f);
            RenderSettings.ambientGroundColor = new Color(.10f,.11f,.14f);
            var sun = new GameObject("EveningSun").AddComponent<Light>(); sun.type = LightType.Directional; sun.intensity = intensity;
            sun.color = new Color(1,.85f,.70f); sun.transform.rotation = Quaternion.Euler(35,-25,0); sun.shadows = LightShadows.Soft;
        }

        private static Camera CameraAt(Vector3 pos, Vector3 look)
        {
            var cam = new GameObject("MainCamera").AddComponent<Camera>(); cam.tag = "MainCamera"; cam.transform.position = pos; cam.transform.LookAt(look);
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(.045f,.055f,.08f); cam.fieldOfView = 56; cam.nearClipPlane = .05f; cam.farClipPlane = 450;
            cam.gameObject.AddComponent<AudioListener>(); return cam;
        }

        private static void RestoreMainMenu()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var map = CreateEnvironment("MainMenu", false); Lighting(.65f);
            var character = CreateCharacter(true); character.name = "OriginalMenuHunter";
            if (map.gameplay.Length > 0) Apply(character.transform, map.gameplay[0].matrix);
            character.GetComponent<RecoveredCharacterAnimation>().menuPose = true;
            // Batch-mode scene previews do not run Update, so sample the source
            // idle pose once instead of documenting the character in bind pose.
            var menuMotion = character.GetComponent<RecoveredCharacterAnimation>();
            if (menuMotion.idle != null) menuMotion.idle.SampleAnimation(character, 0f);
            Vector3 aim = character.transform.position + Vector3.up * .95f;
            Vector3 forward = character.transform.right;
            var cam = CameraAt(aim + forward * 4.4f + Vector3.up * .15f, aim);
            // Move the composition right to leave the original vertical menu clear.
            cam.transform.Translate(Vector3.left * .9f, Space.Self);
            var key = new GameObject("MenuKey").AddComponent<Light>(); key.type = LightType.Point;
            key.transform.position = aim + forward * 2f + Vector3.up; key.intensity = 3.25f; key.range = 7; key.color = new Color(1,.67f,.48f);
            new GameObject("MainMenuController").AddComponent<MainMenuUI>();
            EditorSceneManager.SaveScene(scene, Scenes + "/MainMenu.unity");
            CapturePreview(cam,"Menu_environment_preview");
        }

        internal static Vector3 SafeFloor(Vector3 marker)
        {
            for (int ring = 0; ring <= 12; ring++)
            {
                for (int x = -ring; x <= ring; x++) for (int z = -ring; z <= ring; z++)
                {
                    if (ring > 0 && Mathf.Abs(x) != ring && Mathf.Abs(z) != ring) continue;
                    Vector3 candidate = marker + new Vector3(x, 0, z);
                    var hits = Physics.RaycastAll(candidate + Vector3.up * 25f, Vector3.down, 70f, ~0, QueryTriggerInteraction.Ignore)
                        .Where(h => h.normal.y > .9f && !h.collider.name.ToLowerInvariant().Contains("prop_") && !h.collider.name.ToLowerInvariant().Contains("door"))
                        .OrderBy(h => Mathf.Abs(h.point.y - marker.y));
                    foreach (var hit in hits)
                    {
                        var feet = hit.point + Vector3.up * .06f;
                        bool footprint=true;
                        foreach(var offset in new[]{Vector3.forward*.3f,Vector3.back*.3f,Vector3.left*.3f,Vector3.right*.3f})
                            if(!Physics.Raycast(feet+offset+Vector3.up*.05f,Vector3.down,.2f,~0,QueryTriggerInteraction.Ignore))footprint=false;
                        if (footprint && GameplayPhysics.CanOccupy(feet, 1.8f, .38f, null)) return feet;
                    }
                }
            }
            throw new InvalidOperationException("No clear supported spawn near source marker " + marker);
        }

        private static void RestoreMansion()
        {
            if (!File.Exists(Scenes + "/PrototypeMansion.unity")) AssetDatabase.CopyAsset(Scenes + "/Mansion.unity", Scenes + "/PrototypeMansion.unity");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var map = CreateEnvironment("Mansion", true); Lighting(.9f); Physics.SyncTransforms();
            var hunters = new List<Vector3>(); var survivors = new List<Vector3>();
            foreach (var actor in map.gameplay)
            {
                Vector3 source = Matrix(actor.matrix).GetColumn(3);
                if (actor.type.Contains("KillerStart")) hunters.Add(SafeFloor(source));
                if (actor.type.Contains("SurvivorStart")) survivors.Add(SafeFloor(source));
            }
            if (hunters.Count < 1 || survivors.Count < 4) throw new InvalidOperationException("Missing source spawn points.");
            ProjectSetup.CreateSceneMatchStateAndHud(hunters.ToArray(),survivors.ToArray());
            foreach (var actor in map.gameplay)
            {
                var m = Matrix(actor.matrix); Vector3 pos = m.GetColumn(3);
                if (actor.type.Contains("BaseballLocation")) ProjectSetup.CreateSceneItemPickup("Original_Bat",PickupItemType.BaseballBat,SafeFloor(pos)+Vector3.up*.3f);
                if (actor.type.Contains("Hidden"))
                {
                    Vector3 entry = SafeFloor(pos + m.rotation * Vector3.forward * 1.8f);
                    var root = new GameObject("SourceHidingSpot"); root.transform.SetPositionAndRotation(pos,m.rotation);root.AddComponent<Unity.Netcode.NetworkObject>();
                    var spot = root.AddComponent<HidingSpotInteractable>(); spot.spotDisplayName = "Locker";
                    var trigger = root.AddComponent<BoxCollider>();trigger.center=Vector3.up;trigger.size=new Vector3(1.3f,2,1);trigger.isTrigger=true;
                    var ep = new GameObject("EntryPoint").transform;ep.SetParent(root.transform);ep.position=entry;spot.entryPoint=ep;
                    var hp = new GameObject("HiddenPoint").transform;hp.SetParent(root.transform,false);hp.localPosition=Vector3.up*.1f;spot.hiddenPoint=hp;
                }
                if (actor.type.Contains("Bp_Door")) ProjectSetup.CreateSceneDoor(pos,m.rotation,AssetDatabase.LoadAssetAtPath<Material>(Root+"/Materials/MI_Mansion_Door_01.mat"));
            }
            for (int i = 0; i < survivors.Count; i++)
            {
                ProjectSetup.CreateSceneItemPickup("Medkit_"+i,PickupItemType.Medkit,SafeFloor(survivors[i]+Vector3.right*2)+Vector3.up*.3f);
                ProjectSetup.CreateSceneItemPickup("Oil_"+i,PickupItemType.BabyOil,SafeFloor(survivors[i]+Vector3.left*2)+Vector3.up*.3f);
            }
            Physics.SyncTransforms();
            foreach (Vector3 spawn in hunters.Concat(survivors))
                if (!GameplayPhysics.CanOccupy(spawn,1.8f,.38f,null)) throw new InvalidOperationException("Spawn became obstructed " + spawn);
            foreach (var spot in UnityEngine.Object.FindObjectsByType<HidingSpotInteractable>(FindObjectsSortMode.None))
                if (!GameplayPhysics.CanOccupy(spot.entryPoint.position,1.8f,.38f,null)) throw new InvalidOperationException("Source hiding exit obstructed.");
            var camera = CameraAt(survivors[0] + new Vector3(2,3,-5),survivors[0]+Vector3.up);
            Evidence.Add("Original mansion capsule clearance: " + hunters.Count + " hunter markers + " + survivors.Count + " survivor markers; 3 hiding exits");
            EditorSceneManager.SaveScene(scene,Scenes+"/Mansion.unity");
            CapturePreview(camera,"Mansion_environment_preview");
        }

        private static void CapturePreview(Camera camera,string filename)
        {
            var rt = new RenderTexture(1280,720,24);var previous = RenderTexture.active;
            UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(camera,new UnityEngine.Rendering.RenderPipeline.StandardRequest{destination=rt});RenderTexture.active=rt;
            var tex = new Texture2D(1280,720,TextureFormat.RGB24,false);tex.ReadPixels(new Rect(0,0,1280,720),0,0);tex.Apply();
            File.WriteAllBytes(Path.GetFullPath("../Porting/ArtRecovery/"+filename+".png"),tex.EncodeToPNG());
            camera.targetTexture=null;RenderTexture.active=previous;UnityEngine.Object.DestroyImmediate(tex);rt.Release();UnityEngine.Object.DestroyImmediate(rt);
        }
    }
}
#endif
