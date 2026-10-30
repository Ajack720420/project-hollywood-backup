#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using ProjectHollywood.Player;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor
{
    // The four Character Creator 4 survivors (Assets/_Project/Characters/CC4/<Key>): import settings, materials, and a
    // survey of their rigs. Each export is a CC3+ skeleton with three LOD meshes, one combined material per LOD; the base
    // colour and normal maps were embedded in the FBX and are extracted beside the metallic/smoothness and AO maps.
    public static class CC4Survivors
    {
        public const string Root = "Assets/_Project/Characters/CC4";
        public static readonly (string key, string display)[] Looks =
            { ("MalikRetailStaff", "Malik (Retail)"), ("MalikShopper", "Malik (Shopper)"), ("Nia", "Nia Long"), ("IceSpice", "Ice Spice") };   // people get them in this order, then bots
        public const string Report = "Recordings/CC4Survivors_2026-10-21";

        public static string ModelPath(string key) => key switch
        {
            "MalikRetailStaff" => "Assets/_Project/Characters/NpcCast/Source/Malik_RetailStaff_LODGroup/Malik_RetailStaff_LODGroup.fbx",
            "MalikShopper" => "Assets/_Project/Characters/NpcCast/Source/Malik_Shopper_LODGroup/Malik_Shopper_LODGroup.fbx",
            _ => $"{Root}/{key}/{key}.fbx",
        };

        public static string TexturePath(string key, int lod, string map)
        {
            string source = key switch
            {
                "MalikRetailStaff" => "Malik_RetailStaff_LODGroup",
                "MalikShopper" => "Malik_Shopper_LODGroup",
                _ => null,
            };
            if (source == null) return $"{Root}/{key}/Textures/{key}_LOD{lod}_{map}.png";
            return $"Assets/_Project/Characters/NpcCast/Source/{source}/Textures/remesh_8_combined_Remeshed_LOD{lod}_{map}.png";
        }

        // ---------------------------------------------------------------- import

        public static void Import()
        {
            AssetDatabase.Refresh();
            foreach (var (key, _) in Looks)
            {
                var model = (ModelImporter)AssetImporter.GetAtPath(ModelPath(key));
                model.animationType = ModelImporterAnimationType.Generic;
                model.avatarSetup = ModelImporterAvatarSetup.NoAvatar;
                model.importAnimation = false;
                bool embeddedLodGroup = key == "MalikRetailStaff" || key == "MalikShopper";
                model.materialImportMode = embeddedLodGroup ? ModelImporterMaterialImportMode.ImportViaMaterialDescription : ModelImporterMaterialImportMode.None;
                if (embeddedLodGroup) model.materialLocation = ModelImporterMaterialLocation.External;
                model.importBlendShapes = false;   // the remeshed LODs carry no expressions the game drives
                model.importCameras = model.importLights = false;
                model.optimizeGameObjects = false;
                model.SaveAndReimport();
                for (int lod = 0; lod < 3; lod++)
                {
                    Texture(key, lod, "Diffuse", srgb: true, normal: false);
                    Texture(key, lod, "Normal", srgb: false, normal: true);
                    Texture(key, lod, "MetallicAlpha", srgb: false, normal: false);
                    Texture(key, lod, "ao", srgb: false, normal: false);
                }
            }
            AssetDatabase.Refresh();
            Debug.Log("[CC4] import settings applied");
        }

        private static void Texture(string key, int lod, string map, bool srgb, bool normal)
        {
            string path = TexturePath(key, lod, map);
            // Diffuse and normal maps for the two original LODGroup exports are embedded in their FBXs.
            if (!(AssetImporter.GetAtPath(path) is TextureImporter t))
            {
                if ((key == "MalikRetailStaff" || key == "MalikShopper") && (map == "Diffuse" || map == "Normal")) return;
                Debug.LogWarning("[CC4] missing " + path); return;
            }
            t.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            t.sRGBTexture = srgb; t.mipmapEnabled = true; t.maxTextureSize = 1024;
            t.textureCompression = TextureImporterCompression.CompressedHQ; t.anisoLevel = 2;
            t.SaveAndReimport();
        }

        private static Texture2D TextureFor(string key, int lod, string map)
        {
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(TexturePath(key, lod, map));
            if (texture) return texture;
            if (key != "MalikRetailStaff" && key != "MalikShopper") return null;
            // The LODGroup exports embed diffuse and normal images. Keep those textures on the source FBX and use the
            // imported subassets directly instead of writing duplicate PNGs into the project.
            string prefix = $"remesh_8_combined_Remeshed_LOD{lod}_{map}";
            string modelDirectory = System.IO.Path.GetDirectoryName(ModelPath(key)).Replace('\\', '/');
            string modelName = System.IO.Path.GetFileNameWithoutExtension(ModelPath(key));
            var extracted = AssetDatabase.LoadAssetAtPath<Texture2D>($"{modelDirectory}/{modelName}.fbm/{prefix}.png");
            if (extracted) return extracted;
            return AssetDatabase.LoadAllAssetsAtPath(ModelPath(key)).OfType<Texture2D>()
                .FirstOrDefault(t => string.Equals(t.name, prefix, StringComparison.OrdinalIgnoreCase) || t.name.StartsWith(prefix + "_", StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>URP Lit material for one LOD: base colour, normal, metallic/smoothness and occlusion.</summary>
        public static Material MaterialFor(string key, int lod)
        {
            string dir = $"{Root}/{key}/Materials"; Directory.CreateDirectory(dir);
            Directory.CreateDirectory($"{Root}/{key}");
            string path = $"{dir}/{key}_LOD{lod}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null) { mat = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(mat, path); }
            mat.SetTexture("_BaseMap", TextureFor(key, lod, "Diffuse"));
            mat.SetColor("_BaseColor", Color.white);
            var normal = TextureFor(key, lod, "Normal");
            mat.SetTexture("_BumpMap", normal); mat.SetFloat("_BumpScale", 1f);
            if (normal) mat.EnableKeyword("_NORMALMAP");
            var metal = TextureFor(key, lod, "MetallicAlpha");
            mat.SetTexture("_MetallicGlossMap", metal); mat.SetFloat("_Smoothness", .85f); mat.SetFloat("_SmoothnessTextureChannel", 0);
            if (metal) mat.EnableKeyword("_METALLICSPECGLOSSMAP");
            var ao = TextureFor(key, lod, "ao");
            mat.SetTexture("_OcclusionMap", ao); mat.SetFloat("_OcclusionStrength", .8f);
            if (ao) mat.EnableKeyword("_OCCLUSIONMAP");
            mat.SetFloat("_EnvironmentReflections", 1f); mat.SetFloat("_SpecularHighlights", 1f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        // ---------------------------------------------------------------- rigs, packs, shared visual

        // CC3+ bone -> the name the game's rigs, motion packs and presentations use. Unlisted CC bones (twist, toes,
        // CC_Base_Pelvis under the hip, face) keep their names and follow their parents at the character's rest pose.
        public static Dictionary<string, string> BoneNames()
        {
            var map = new Dictionary<string, string>
            {
                ["CC_Base_Hip"] = "pelvis", ["CC_Base_Waist"] = "spine_01", ["CC_Base_Spine01"] = "spine_02", ["CC_Base_Spine02"] = "spine_03",
                ["CC_Base_NeckTwist01"] = "neck_01", ["CC_Base_Head"] = "head",
            };
            foreach (var (cc, s) in new[] { ("L", "l"), ("R", "r") })
            {
                map[$"CC_Base_{cc}_Clavicle"] = "clavicle_" + s; map[$"CC_Base_{cc}_Upperarm"] = "upperarm_" + s;
                map[$"CC_Base_{cc}_Forearm"] = "lowerarm_" + s; map[$"CC_Base_{cc}_Hand"] = "hand_" + s;
                foreach (var (finger, ue) in new[] { ("Thumb", "thumb"), ("Index", "index"), ("Mid", "middle"), ("Ring", "ring"), ("Pinky", "pinky") })
                    for (int i = 1; i <= 3; i++) map[$"CC_Base_{cc}_{finger}{i}"] = $"{ue}_0{i}_{s}";
                map[$"CC_Base_{cc}_Thigh"] = "thigh_" + s; map[$"CC_Base_{cc}_Calf"] = "calf_" + s;
                map[$"CC_Base_{cc}_Foot"] = "foot_" + s; map[$"CC_Base_{cc}_ToeBase"] = "ball_" + s;
            }
            return map;
        }

        public static string RigPath(string key) => $"{Root}/{key}/{key}_Rig.prefab";
        public static string PackName(string key) => "CC4" + key;
        public const string VisualPath = Root + "/CC4SurvivorVisual.prefab";
        const string PlayerPath = "Assets/_Project/Prefabs/NetworkPlayer.prefab";

        private static void Rename(GameObject root)
        {
            var map = BoneNames();
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (map.TryGetValue(t.name, out var ue)) t.name = ue;
        }

        private static int LodOf(string rendererName) => rendererName.EndsWith("LOD2") ? 2 : rendererName.EndsWith("LOD1") ? 1 : 0;

        /// <summary>One prefab per character with the game's bone names and its materials: the target the motion bake reads.</summary>
        public static void BuildRigs()
        {
            foreach (var (key, _) in Looks)
            {
                var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath(key)));
                PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                go.name = key + "_Rig"; Rename(go);
                foreach (var smr in go.GetComponentsInChildren<SkinnedMeshRenderer>(true)) smr.sharedMaterial = MaterialFor(key, LodOf(smr.name));
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(RigPath(key)));
                PrefabUtility.SaveAsPrefabAsset(go, RigPath(key)); Object.DestroyImmediate(go);
            }
            AssetDatabase.SaveAssets(); AssetDatabase.Refresh();
            Debug.Log("[CC4] rig prefabs written");
        }

        public static void Bake() =>
            MotionBake.BakeRigs(Looks.Select(l => new MotionBake.RigSpec { name = PackName(l.key), modelPath = RigPath(l.key) }).ToArray());

        /// <summary>
        /// The shared survivor visual: the union skeleton (Jalen's, which has every bone the others have) with all four
        /// characters' LOD meshes skinned to it, each character's rest pose recorded, a LODGroup and hand/head sockets.
        /// </summary>
        public static void BuildVisual()
        {
            var log = new StringBuilder();
            var root = new GameObject("SurvivorVisual");
            // The retired Aubree and Jalen bodies remain available as ambient NPCs; the first playable male now provides
            // the shared CC3+ skeleton for this selectable visual.
            var baseModel = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath("Jalen")));
            var skeleton = baseModel.transform.Find("root"); skeleton.SetParent(root.transform, false);
            Object.DestroyImmediate(baseModel);
            var byCc = new Dictionary<string, Transform>();
            foreach (var t in skeleton.GetComponentsInChildren<Transform>(true)) if (!byCc.ContainsKey(t.name)) byCc[t.name] = t;
            var bones = byCc.Values.ToArray();
            var looks = new List<SurvivorLooks.Look>();
            foreach (var (key, display) in Looks)
            {
                var inst = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath(key)));
                var own = new Dictionary<string, Transform>();
                foreach (var t in inst.GetComponentsInChildren<Transform>(true)) if (!own.ContainsKey(t.name)) own[t.name] = t;
                var look = new SurvivorLooks.Look
                {
                    key = key, displayName = display, pack = PackName(key),
                    restPositions = new Vector3[bones.Length], restRotations = new Quaternion[bones.Length], restScales = new Vector3[bones.Length], hasRest = new bool[bones.Length],
                };
                int matched = 0;
                for (int b = 0; b < bones.Length; b++)
                {
                    look.restRotations[b] = Quaternion.identity; look.restScales[b] = Vector3.one;
                    if (!own.TryGetValue(bones[b].name, out var t)) continue;
                    look.hasRest[b] = true; matched++;
                    look.restPositions[b] = t.localPosition; look.restRotations[b] = t.localRotation; look.restScales[b] = t.localScale;
                }
                look.group = new GameObject("Look_" + key); look.group.transform.SetParent(root.transform, false);
                var lods = new List<Renderer>[] { new List<Renderer>(), new List<Renderer>(), new List<Renderer>() };
                foreach (var source in inst.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    int lod = LodOf(source.name);
                    var go = new GameObject($"{key} LOD{lod}"); go.transform.SetParent(look.group.transform, false);
                    var r = go.AddComponent<SkinnedMeshRenderer>();
                    r.sharedMesh = source.sharedMesh;
                    r.bones = source.bones.Select(b => byCc[b.name]).ToArray();
                    r.rootBone = byCc[source.rootBone.name];
                    r.localBounds = source.localBounds; r.updateWhenOffscreen = false; r.quality = SkinQuality.Auto;
                    r.sharedMaterial = MaterialFor(key, lod);
                    lods[lod].Add(r);
                }
                look.lod0 = lods[0].ToArray(); look.lod1 = lods[1].ToArray(); look.lod2 = lods[2].ToArray();
                log.AppendLine($"{key}: {matched}/{bones.Length} bones with a rest pose, LOD renderers {look.lod0.Length}/{look.lod1.Length}/{look.lod2.Length}");
                looks.Add(look);
                Object.DestroyImmediate(inst);
            }
            Rename(root);
            var component = root.AddComponent<SurvivorLooks>();
            component.bones = bones; component.looks = looks.ToArray();
            component.lodGroup = root.AddComponent<LODGroup>();
            component.lodGroup.fadeMode = LODFadeMode.None;
            component.Apply(0, true);

            // Hand and head sockets: rotate the CC bone axes onto the old survivor's, so held items keep their tuning.
            AddSockets(root, component, log);
            component.Apply(0, true);
            PrefabUtility.SaveAsPrefabAsset(root, VisualPath);
            Object.DestroyImmediate(root);
            AssetDatabase.SaveAssets();
            Directory.CreateDirectory(Report);
            File.WriteAllText($"{Report}/build_visual.txt", log.ToString());
            Debug.Log("[CC4] shared visual written\n" + log);
        }

        private static void AddSockets(GameObject root, SurvivorLooks looks, StringBuilder log)
        {
            Motion.MotionPack.ClearCache();
            var original = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Recovered/Models/OriginalSurvivor.phmesh"));
            var originalPack = Motion.MotionPack.Load("Survivor"); var ccPack = Motion.MotionPack.Load(looks.PackName);
            var originalRig = Motion.MotionRigBinding.Bind(original, originalPack); var ccRig = Motion.MotionRigBinding.Bind(root, ccPack);
            if (originalRig == null || ccRig == null) throw new InvalidOperationException($"socket pose: bind failed (original {originalRig != null}, cc {ccRig != null})");
            originalRig.ApplyClip(originalPack.Get("idle"), 0f); ccRig.ApplyClip(ccPack.Get("idle"), 0f);
            Dictionary<string, Transform> Index(GameObject go)
            {
                var d = new Dictionary<string, Transform>();
                foreach (var t in go.GetComponentsInChildren<Transform>(true)) if (!d.ContainsKey(t.name)) d[t.name] = t;
                return d;
            }
            var o = Index(original); var c = Index(root);
            Quaternion fo = MotionBake.Frame(o), fc = MotionBake.Frame(c);
            foreach (var (bone, socket) in new[] { ("hand_r", "grip_r"), ("hand_l", "grip_l"), ("head", "head_socket") })
            {
                // Same pose, same body frame: the socket's world rotation matches the old bone's.
                Quaternion correction = Quaternion.Inverse(c[bone].rotation) * fc * Quaternion.Inverse(fo) * o[bone].rotation;
                var s = new GameObject(socket).transform; s.SetParent(c[bone], false); s.localRotation = correction;
                log.AppendLine($"socket {socket} under {bone}: {correction.eulerAngles:F1}");
            }
            Object.DestroyImmediate(original);
        }

        /// <summary>Swaps the player prefab's survivor body for the shared CC4 visual (backup kept in the report folder).</summary>
        public static void InstallInPlayer()
        {
            Directory.CreateDirectory(Report);
            string backup = $"{Report}/NetworkPlayer.before-cc4.prefab";
            if (!File.Exists(backup)) File.Copy(PlayerPath, backup);
            var log = new StringBuilder();
            var player = PrefabUtility.LoadPrefabContents(PlayerPath);
            try
            {
                var controller = player.GetComponent<Player.NetworkPlayerCharacter>();
                var old = controller.survivorVisualRoot;
                if (old.GetComponent<SurvivorLooks>()) { log.AppendLine("already installed"); return; }
                var modelParts = new HashSet<string>();
                var reference = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Recovered/Models/OriginalSurvivor.phmesh"));
                foreach (Transform child in reference.transform) modelParts.Add(child.name);
                Object.DestroyImmediate(reference);
                var visual = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(VisualPath), player.transform);
                visual.name = "SurvivorVisual";
                visual.transform.localPosition = old.transform.localPosition; visual.transform.localRotation = Quaternion.identity; visual.transform.localScale = Vector3.one;
                visual.transform.SetSiblingIndex(old.transform.GetSiblingIndex());
                foreach (var child in old.transform.Cast<Transform>().ToList())
                {
                    if (modelParts.Contains(child.name)) continue;
                    log.AppendLine("kept " + child.name);
                    child.SetParent(visual.transform, false);
                }
                controller.survivorVisualRoot = visual;
                Object.DestroyImmediate(old);
                PrefabUtility.SaveAsPrefabAsset(player, PlayerPath);
                log.AppendLine("installed CC4 survivor visual");
            }
            finally { PrefabUtility.UnloadPrefabContents(player); File.WriteAllText($"{Report}/install.txt", log.ToString()); Debug.Log("[CC4] " + log); }
        }

        /// <summary>
        /// Review sheet: the old survivor and the four CC4 looks side by side in the same baked poses, each holding the
        /// bat exactly the way YNArsenalPresentation does (grip socket on the CC4 rigs, hand_r on the old one).
        /// </summary>
        public static void Preview()
        {
            Directory.CreateDirectory(Report);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat; RenderSettings.ambientLight = new Color(.5f, .52f, .56f);
            var sun = new GameObject("Sun").AddComponent<Light>(); sun.type = LightType.Directional; sun.intensity = 1.25f; sun.transform.rotation = Quaternion.Euler(30, 150, 0);
            var floor = GameObject.CreatePrimitive(PrimitiveType.Plane); floor.transform.localScale = new Vector3(2, 1, 1);
            var actors = new List<(Transform actor, GameObject visual, Motion.MotionRigBinding rig, Motion.MotionPack pack, Transform hand, Transform bat)>();
            Motion.MotionPack.ClearCache();
            for (int i = 0; i < 5; i++)
            {
                var actor = new GameObject("Actor " + i).transform; actor.position = new Vector3((i - 2) * 1.5f, 0, 0);
                GameObject visual; string pack; Transform hand;
                if (i == 0)
                {
                    visual = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Recovered/Models/OriginalSurvivor.phmesh"), actor, false);
                    visual.transform.localRotation = Quaternion.Euler(0, -90, 0); pack = "Survivor";
                    hand = visual.GetComponentsInChildren<Transform>(true).First(t => t.name == "hand_r");
                }
                else
                {
                    visual = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(VisualPath), actor, false);
                    var looks = visual.GetComponent<SurvivorLooks>(); looks.Apply(i - 1, true); pack = looks.PackName;
                    hand = visual.GetComponentsInChildren<Transform>(true).First(t => t.name == "grip_r");
                }
                var p = Motion.MotionPack.Load(pack);
                var rig = Motion.MotionRigBinding.Bind(visual, p);
                var bat = Gameplay.WeaponModelFactory.Bat(visual.transform);
                actors.Add((actor, visual, rig, p, hand, bat));
            }
            var shots = new List<string>(); var lean = new StringBuilder();
            float Lean(Transform root)
            {
                Transform head = null, pelvis = null;
                foreach (var t in root.GetComponentsInChildren<Transform>(true)) { if (t.name == "head" && !head) head = t; if (t.name == "pelvis" && !pelvis) pelvis = t; }
                return head && pelvis ? Vector3.Angle(Vector3.up, head.position - pelvis.position) : -1;
            }
            foreach (var (key, phase) in new[] { ("idle", .3f), ("run_f", .25f), ("bat_swing", .42f), ("interact_door", .5f), ("crouch_f", .3f) })
            {
                lean.Append($"{key,-14}");
                foreach (var a in actors)
                {
                    var clip = a.pack.Get(key); if (clip == null || a.rig == null) { lean.Append(" missing"); continue; }
                    a.rig.ApplyClip(clip, clip.duration * phase);
                    Gameplay.WeaponGrip.Follow(a.bat, a.hand, a.actor, new Vector3(.32f, 1.1f, .3f), Vector3.zero, new Vector3(0, 90, -90), .8f);
                    lean.Append($" {Lean(a.visual.transform),6:F1}");
                }
                lean.AppendLine();
                foreach (var (view, from) in new[] { ("front", new Vector3(1.5f, 1.4f, 7.5f)), ("side", new Vector3(8.5f, 1.3f, 2.2f)) })
                {
                    var camGo = new GameObject("Camera"); var cam = camGo.AddComponent<Camera>(); cam.fieldOfView = 32; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(.16f, .17f, .2f);
                    camGo.transform.position = from; camGo.transform.LookAt(new Vector3(0, .95f, 0));
                    var rt = new RenderTexture(1600, 800, 24) { antiAliasing = 4 }; cam.targetTexture = rt; cam.Render();
                    RenderTexture.active = rt; var tex = new Texture2D(1600, 800, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1600, 800), 0, 0); tex.Apply();
                    string file = $"{Report}/pose_{key}_{view}.png"; File.WriteAllBytes(file, tex.EncodeToPNG()); shots.Add(file);
                    RenderTexture.active = null; Object.DestroyImmediate(camGo); Object.DestroyImmediate(rt); Object.DestroyImmediate(tex);
                }
            }
            // Ground truth: the source skeleton playing the same clips at the same moments.
            var source = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(MotionImportSettings.SourceFolder + "tpose.fbx"));
            lean.Append("source        ");
            foreach (var (key, phase) in new[] { ("idle", .3f), ("run_f", .25f), ("bat_swing", .42f), ("interact_door", .5f), ("crouch_f", .3f) })
            {
                var manifest = JsonUtility.FromJson<MotionBake.Manifest>(File.ReadAllText(MotionBake.ManifestPath));
                var entry = manifest.clips.First(c => c.key == key);
                var clip = AssetDatabase.LoadAllAssetsAtPath(MotionImportSettings.SourceFolder + key + ".fbx").OfType<AnimationClip>().First(c => !c.name.StartsWith("__preview__"));
                float end = entry.trimEnd > 0 ? Mathf.Min(entry.trimEnd, clip.length) : clip.length;
                clip.SampleAnimation(source, entry.trimStart + (end - entry.trimStart) * phase);
                lean.Append($" {key}={Lean(source.transform):F1}");
            }
            Object.DestroyImmediate(source);
            File.WriteAllText($"{Report}/lean.txt", "lean of head over pelvis (deg): old survivor, Malik Retail, Malik Shopper, Nia, IceSpice\n" + lean);
            Debug.Log("[CC4] preview: " + string.Join(", ", shots) + "\n" + lean);
        }

        // ---------------------------------------------------------------- hockey helmet fit

        /// <summary>
        /// Measures every look's head on its LOD0 mesh (the vertices skinned to the head and the face bones under it, read
        /// in the head bone's own space through the bind pose) and stores where the hockey helmet sits on it: rim at the
        /// brow (just above the eyes), dome clear of the skull and hair by a finger's width, skirt clear of the ears and nape.
        /// </summary>
        public static void FitHelmets()
        {
            // The meshes are not CPU-readable in the game; open them up just for the measurement.
            var opened = new List<ModelImporter>();
            foreach (var (key, _) in Looks)
            {
                var importer = (ModelImporter)AssetImporter.GetAtPath(ModelPath(key));
                if (importer.isReadable) continue;
                importer.isReadable = true; importer.SaveAndReimport(); opened.Add(importer);
            }
            var log = new StringBuilder();
            try
            {
                var root = PrefabUtility.LoadPrefabContents(VisualPath);
                try
                {
                    var looks = root.GetComponent<SurvivorLooks>();
                    for (int i = 0; i < looks.Count; i++) { looks.Apply(i, true); FitHelmet(root.transform, looks, looks.looks[i], log); }
                    looks.Apply(0, true);
                    PrefabUtility.SaveAsPrefabAsset(root, VisualPath);
                }
                finally { PrefabUtility.UnloadPrefabContents(root); }
            }
            finally { foreach (var importer in opened) { importer.isReadable = false; importer.SaveAndReimport(); } }
            Directory.CreateDirectory(Report);
            File.WriteAllText($"{Report}/helmet_fit.txt", log.ToString());
            Debug.Log("[CC4] helmets fitted\n" + log);
        }

        private static void FitHelmet(Transform root, SurvivorLooks looks, SurvivorLooks.Look look, StringBuilder log)
        {
            var skin = look.lod0.OfType<SkinnedMeshRenderer>().Where(r => r.sharedMesh).OrderByDescending(r => r.sharedMesh.vertexCount).First();
            var head = looks.HeadBone;
            int headIndex = Array.IndexOf(skin.bones, head);
            if (headIndex < 0) throw new InvalidOperationException($"{look.key}: the mesh is not skinned to the head");
            var onHead = skin.bones.Select(b => b && b.IsChildOf(head)).ToArray();
            var mesh = skin.sharedMesh; var vertices = mesh.vertices; var weights = mesh.boneWeights; var bind = mesh.bindposes[headIndex];

            // The helmet's frame (x across, y up, z to the front) is the body's at rest, seen from the head bone.
            Vector3 up = head.InverseTransformDirection(root.up).normalized;
            Vector3 forward = Vector3.ProjectOnPlane(head.InverseTransformDirection(root.forward), up).normalized;
            var frame = Quaternion.LookRotation(forward, up); var toFrame = Quaternion.Inverse(frame);
            float metres = head.lossyScale.x;
            Vector3 InFrame(Vector3 headSpace) => toFrame * headSpace * metres;

            var points = new List<Vector3>();
            for (int v = 0; v < vertices.Length; v++)
            {
                var w = weights[v];
                float share = (onHead[w.boneIndex0] ? w.weight0 : 0) + (onHead[w.boneIndex1] ? w.weight1 : 0) + (onHead[w.boneIndex2] ? w.weight2 : 0) + (onHead[w.boneIndex3] ? w.weight3 : 0);
                if (share >= .5f) points.Add(InFrame(bind.MultiplyPoint3x4(vertices[v])));
            }
            float top = points.Max(p => p.y);
            // The brow line: a little above the eyes, or a hand's width under the crown on a head without eye bones.
            var eyes = head.GetComponentsInChildren<Transform>(true).Where(t => t.name == "CC_Base_L_Eye" || t.name == "CC_Base_R_Eye").ToList();
            float brow = eyes.Count > 0 ? eyes.Average(e => InFrame(head.InverseTransformPoint(e.position)).y) + .032f : top - .105f;
            brow = Mathf.Clamp(brow, top - .14f, top - .07f);

            // A first guess from the extents: the forehead above the brow, the sides and back down to the skirt.
            var crown = points.Where(p => p.y >= brow).ToList();
            var band = points.Where(p => p.y >= brow - .07f).ToList();
            float front = crown.Max(p => p.z), back = band.Min(p => p.z), left = band.Min(p => p.x), right = band.Max(p => p.x);
            var centre = new Vector3((left + right) * .5f, brow, (front + back) * .5f);
            var radii = new Vector3((right - left) * .5f, top - brow, (front - back) * .5f);
            // Then grow it, one axis at a time and only where something pokes through, until the head is inside: the dome
            // above the brow (a superellipse, as UniqueItemPresentation draws it) and the tucked skirt below it.
            float Outside(Vector3 p, out bool upward)
            {
                var q = p - centre; float nx = q.x / radii.x, ny = q.y / radii.y, nz = q.z / radii.z, h = Mathf.Sqrt(nx * nx + nz * nz);
                upward = false;
                if (q.y >= 0f)
                {
                    float across = Mathf.Pow(h, 2f / .85f), up = Mathf.Pow(ny, 2f / 1.15f);
                    upward = up > across; return across + up;
                }
                float below = -q.y;
                if (below > Gameplay.UniqueItemPresentation.HelmetSkirt(Mathf.Atan2(q.x, q.z))) return 0f;
                float allowed = Gameplay.UniqueItemPresentation.HelmetTuck(below);
                return h * h / (allowed * allowed);
            }
            int grown = 0;
            for (; grown < 600; grown++)
            {
                float worst = 1.0005f; Vector3 worstPoint = default; bool worstUp = false;
                foreach (var p in band) { float f = Outside(p, out bool upward); if (f > worst) { worst = f; worstPoint = p; worstUp = upward; } }
                if (worstPoint == default) break;
                var d = worstPoint - centre;
                if (worstUp) radii.y *= 1.005f;
                else
                {
                    float sx = d.x * d.x / (radii.x * radii.x), sz = d.z * d.z / (radii.z * radii.z), total = Mathf.Max(1e-6f, sx + sz);
                    radii.x *= 1f + .01f * sx / total; radii.z *= 1f + .01f * sz / total;
                }
            }
            float grow = grown;
            const float clearance = .007f;
            radii += Vector3.one * (clearance + Gameplay.UniqueItemPresentation.HelmetThickness);

            look.helmetCentre = frame * centre / metres; look.helmetRotation = frame; look.helmetRadii = radii;
            log.AppendLine($"{look.key}: {points.Count} head vertices, crown {top:F3} brow {brow:F3} ({eyes.Count} eye bones), {grow:0} growth steps, " +
                $"radii {radii.x:F3}/{radii.y:F3}/{radii.z:F3} m, centre {look.helmetCentre:F3} (head space)");
        }

        /// <summary>Review sheet: every look wearing the fitted helmet, close up from the front, side and three-quarter
        /// back, in the idle and the sprint pose (the shell must turn and nod with the head).</summary>
        public static void HelmetPreview()
        {
            Directory.CreateDirectory(Report);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat; RenderSettings.ambientLight = new Color(.5f, .52f, .56f);
            var sun = new GameObject("Sun").AddComponent<Light>(); sun.type = LightType.Directional; sun.intensity = 1.25f; sun.transform.rotation = Quaternion.Euler(30, 150, 0);
            var shell = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = new Color(.55f, .05f, .06f) }; shell.SetFloat("_Smoothness", .78f);
            var rim = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = new Color(.04f, .04f, .045f) }; rim.SetFloat("_Smoothness", .35f);
            Motion.MotionPack.ClearCache();
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(VisualPath);
            int count = prefab.GetComponent<SurvivorLooks>().Count;
            var actors = new List<(GameObject visual, Motion.MotionRigBinding rig, Motion.MotionPack pack, Transform head)>();
            for (int i = 0; i < count; i++)
            {
                var visual = Object.Instantiate(prefab); visual.transform.position = new Vector3((i - (count - 1) * .5f) * 1.2f, 0, 0);
                var looks = visual.GetComponent<SurvivorLooks>(); looks.Apply(i, true);
                var look = looks.Active; var head = looks.HeadBone;
                var helmet = new GameObject("Helmet", typeof(MeshFilter), typeof(MeshRenderer));
                helmet.GetComponent<MeshFilter>().sharedMesh = Gameplay.UniqueItemPresentation.HelmetMesh(look.helmetRadii);
                helmet.GetComponent<MeshRenderer>().sharedMaterials = new[] { shell, rim };
                helmet.transform.SetParent(head, false); helmet.transform.localPosition = look.helmetCentre; helmet.transform.localRotation = look.helmetRotation;
                helmet.transform.localScale = Vector3.one / head.lossyScale.x;
                var pack = Motion.MotionPack.Load(looks.PackName);
                actors.Add((visual, Motion.MotionRigBinding.Bind(visual, pack), pack, head));
            }
            var shots = new List<string>(); var baked = new List<Object>();
            foreach (var (key, phase) in new[] { ("idle", .3f), ("sprint_f", .25f), ("crouch_f", .3f) })
            {
                foreach (var b in baked) Object.DestroyImmediate(b);
                baked.Clear();
                foreach (var a in actors)
                {
                    var clip = a.pack.Get(key) ?? a.pack.Get("run_f"); if (clip != null && a.rig != null) a.rig.ApplyClip(clip, clip.duration * phase);
                    // Edit mode does not re-skin before a manual render: bake the posed body into plain meshes instead.
                    var looks = a.visual.GetComponent<SurvivorLooks>(); if (looks.lodGroup) looks.lodGroup.enabled = false;
                    foreach (var skin in a.visual.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    {
                        bool show = looks.Active.lod0.Contains(skin); skin.enabled = false;
                        if (!show) continue;
                        var mesh = new Mesh(); skin.BakeMesh(mesh, true);
                        var go = new GameObject("Baked " + skin.name, typeof(MeshFilter), typeof(MeshRenderer));
                        go.transform.SetPositionAndRotation(skin.transform.position, skin.transform.rotation);
                        go.GetComponent<MeshFilter>().sharedMesh = mesh; go.GetComponent<MeshRenderer>().sharedMaterials = skin.sharedMaterials;
                        baked.Add(go); baked.Add(mesh);
                    }
                }
                for (int i = 0; i < actors.Count; i++)
                {
                    var tiles = new List<Texture2D>();
                    foreach (var yaw in new[] { 0f, 90f, 150f })
                    {
                        Vector3 headPos = actors[i].head.position + Vector3.up * .08f;
                        var camGo = new GameObject("Camera"); var cam = camGo.AddComponent<Camera>(); cam.fieldOfView = 24; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(.16f, .17f, .2f);
                        cam.nearClipPlane = .05f;
                        camGo.transform.position = headPos + Quaternion.Euler(0, yaw, 0) * Vector3.forward * 1.35f + Vector3.up * .05f; camGo.transform.LookAt(headPos);
                        var rt = new RenderTexture(420, 420, 24) { antiAliasing = 4 }; cam.targetTexture = rt; cam.Render();
                        RenderTexture.active = rt; var tex = new Texture2D(420, 420, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 420, 420), 0, 0); tex.Apply();
                        RenderTexture.active = null; Object.DestroyImmediate(camGo); Object.DestroyImmediate(rt); tiles.Add(tex);
                    }
                    var sheet = new Texture2D(420 * tiles.Count, 420, TextureFormat.RGB24, false);
                    for (int t = 0; t < tiles.Count; t++) { sheet.SetPixels(t * 420, 0, 420, 420, tiles[t].GetPixels()); Object.DestroyImmediate(tiles[t]); }
                    sheet.Apply();
                    string file = $"{Report}/helmet_{i}_{key}.png"; File.WriteAllBytes(file, sheet.EncodeToPNG()); shots.Add(file); Object.DestroyImmediate(sheet);
                }
            }
            Debug.Log("[CC4] helmet preview: " + string.Join(", ", shots));
        }

        public static void All()
        {
            Import(); BuildRigs(); Bake(); BuildVisual(); FitHelmets(); InstallInPlayer();
        }

        // ---------------------------------------------------------------- survey

        private static string Path(Transform t, Transform root) { var s = t.name; while (t.parent && t != root) { t = t.parent; if (t == root) break; s = t.name + "/" + s; } return s; }

        public static void Survey()
        {
            Directory.CreateDirectory(Report);
            var log = new StringBuilder();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var sets = new Dictionary<string, HashSet<string>>();
            var pack = Motion.MotionPack.Load("Survivor");
            log.AppendLine("Survivor pack bones: " + (pack == null ? "none" : string.Join(" ", pack.bones)));
            var survivor = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Recovered/Models/OriginalSurvivor.phmesh");
            if (survivor)
            {
                var s = Object.Instantiate(survivor);
                log.AppendLine("Original survivor bones: " + string.Join(" ", s.GetComponentsInChildren<Transform>(true).Select(t => t.name)));
                var hand = s.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "hand_r");
                if (hand) log.AppendLine($"  original hand_r axes at rest: right {hand.right:F2} up {hand.up:F2} forward {hand.forward:F2}");
                Object.DestroyImmediate(s);
            }
            float x = 0;
            foreach (var (key, display) in Looks)
            {
                var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath(key));
                if (!model) { log.AppendLine($"== {key}: MODEL MISSING"); continue; }
                var go = Object.Instantiate(model); go.name = key; go.transform.position = new Vector3(x, 0, 0); x += 1.2f;
                var all = go.GetComponentsInChildren<Transform>(true);
                sets[key] = new HashSet<string>(all.Select(t => t.name));
                log.AppendLine($"== {key} ({display}): {all.Length} transforms; root children: {string.Join(", ", go.transform.Cast<Transform>().Select(c => c.name))}");
                var smrs = go.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                int lod = 0;
                foreach (var smr in smrs.OrderBy(r => r.name))
                {
                    var mesh = smr.sharedMesh;
                    log.AppendLine($"  renderer {smr.name}: verts {mesh.vertexCount}, tris {mesh.triangles.Length / 3}, bones {smr.bones.Length}, root {smr.rootBone?.name}, submeshes {mesh.subMeshCount}");
                    smr.sharedMaterial = MaterialFor(key, Mathf.Clamp(lod++, 0, 2));
                }
                foreach (var mr in go.GetComponentsInChildren<MeshRenderer>(true)) log.AppendLine($"  static renderer {mr.name}");
                var lod0 = smrs.OrderBy(r => r.name).FirstOrDefault();
                foreach (var smr in smrs) if (smr != lod0) smr.enabled = false;
                if (lod0)
                {
                    var baked = new Mesh(); lod0.BakeMesh(baked, true);
                    var b = new Bounds(); bool first = true;
                    foreach (var v in baked.vertices) { var w = lod0.transform.TransformPoint(v); if (first) { b = new Bounds(w, Vector3.zero); first = false; } else b.Encapsulate(w); }
                    log.AppendLine($"  LOD0 world bounds min {b.min:F3} max {b.max:F3} height {b.size.y:F3}");
                }
                Transform Find(string n) => all.FirstOrDefault(t => t.name == n);
                var heel = Find("CC_Base_L_Foot"); var toe = Find("CC_Base_L_ToeBase"); var head = Find("CC_Base_Head"); var hip = Find("CC_Base_Hip");
                if (heel && toe) log.AppendLine($"  facing (toe - heel) {(toe.position - heel.position).normalized:F2}");
                if (hip && head) log.AppendLine($"  hip {hip.position:F3} head {head.position:F3}; hip path {Path(hip, go.transform)}");
                var handR = Find("CC_Base_R_Hand");
                if (handR) log.AppendLine($"  CC_Base_R_Hand axes at rest: right {handR.right:F2} up {handR.up:F2} forward {handR.forward:F2}");
                foreach (var t in all) if (t.parent && t.parent.name == "CC_Base_Hip" || t.parent && t.parent.name == "CC_Base_Spine02" || t.parent && t.parent.name == "CC_Base_Pelvis")
                    log.AppendLine($"    {t.parent.name} -> {t.name}");
            }
            var union = new HashSet<string>(sets.Values.SelectMany(s => s));
            foreach (var pair in sets)
            {
                var missing = union.Except(pair.Value).Where(n => n.StartsWith("CC_")).ToList();
                log.AppendLine($"{pair.Key} lacks {missing.Count} CC bones of the union: {string.Join(" ", missing.Take(40))}");
            }
            // Front view of all four, LOD0 with their materials.
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat; RenderSettings.ambientLight = new Color(.55f, .56f, .6f);
            var sun = new GameObject("Sun").AddComponent<Light>(); sun.type = LightType.Directional; sun.intensity = 1.2f; sun.transform.rotation = Quaternion.Euler(35, 160, 0);
            foreach (var (name, from) in new[] { ("front", new Vector3(1.8f, 1.1f, 4.6f)), ("back", new Vector3(1.8f, 1.1f, -4.6f)) })
            {
                var camGo = new GameObject("Camera"); var cam = camGo.AddComponent<Camera>(); cam.fieldOfView = 34; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(.16f, .17f, .2f);
                camGo.transform.position = from; camGo.transform.LookAt(new Vector3(1.8f, .9f, 0));
                var rt = new RenderTexture(1600, 900, 24) { antiAliasing = 4 }; cam.targetTexture = rt; cam.Render();
                RenderTexture.active = rt; var tex = new Texture2D(1600, 900, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0); tex.Apply();
                File.WriteAllBytes($"{Report}/lineup_{name}.png", tex.EncodeToPNG()); RenderTexture.active = null;
            }
            AssetDatabase.SaveAssets();
            File.WriteAllText($"{Report}/survey.txt", log.ToString());
            Debug.Log("[CC4] survey written");
        }
    }
}
#endif
