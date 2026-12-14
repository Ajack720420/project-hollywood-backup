#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using ProjectHollywood.Audio;
using ProjectHollywood.Config;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using ProjectHollywood.Networking;
using ProjectHollywood.Player;
using ProjectHollywood.UI;

namespace ProjectHollywood.Editor
{
    public static class ProjectSetup
    {
        private const string ConfigFolder = "Assets/_Project/Config";
        private const string ResourcesFolder = "Assets/Resources";
        private const string PrefabsFolder = "Assets/_Project/Prefabs";
        private const string MaterialsFolder = "Assets/_Project/Materials";
        private const string ScenesFolder = "Assets/_Project/Scenes";

        [MenuItem("ProjectHollywood/1. Run Full Project Setup (P1-P2)")]
        public static void RunBatchSetup()
        {
            Debug.Log("[ProjectSetup] Starting idempotent batch setup...");

            EnsureFolders();
            ConfigureProjectAndPlayerSettings();
            ConfigureUrpPipeline();

            GameConfig gameConfig = AssetDatabase.LoadAssetAtPath<GameConfig>($"{ResourcesFolder}/GameConfig.asset") ?? CreateOrUpdateConfigAssets();
            GameObject playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabsFolder}/NetworkPlayer.prefab") ?? CreateOrUpdatePrefabs(gameConfig);

            if (!File.Exists($"{ScenesFolder}/Bootstrap.unity")) CreateBootstrapScene(gameConfig, playerPrefab);
            if (!File.Exists($"{ScenesFolder}/MainMenu.unity")) CreateMainMenuScene();
            if (!File.Exists($"{ScenesFolder}/NetworkTest.unity")) CreateNetworkTestScene();
            if (!File.Exists($"{ScenesFolder}/MansionCatalog.unity")) MansionBuilder.CatalogMansionMeshes();
            if (!File.Exists($"{ScenesFolder}/Mansion.unity")) CreateOrEnsureMansionScene();

            ConfigureBuildScenes();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[ProjectSetup] Batch setup completed successfully.");
        }

        [MenuItem("ProjectHollywood/2. Build Windows Standalone Development")]
        public static void BuildWindowsStandalone()
        {
            GameplayRevisionDelivery.BakeNavigation();
            string buildDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Builds", "Windows"));
            Directory.CreateDirectory(buildDir);
            string exePath = Path.Combine(buildDir, "ProjectHollywood.exe");

            string[] scenes =
            {
                $"{ScenesFolder}/Bootstrap.unity",
                $"{ScenesFolder}/MainMenu.unity",
                $"{ScenesFolder}/NetworkTest.unity",
                $"{ScenesFolder}/Mansion.unity",
                DetroitNeighborhoodBuilder.ScenePath
            };

            foreach (string scene in scenes)
            {
                if (!File.Exists(scene)) throw new InvalidOperationException($"Missing saved scene '{scene}'. Run project setup first.");
            }

            BuildPlayerOptions opts = new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = exePath,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.Development
            };

            Debug.Log($"[ProjectSetup] Building Windows x86_64 player to: {exePath}");
            BuildReport report = BuildPipeline.BuildPlayer(opts);
            BuildSummary summary = report.summary;

            Debug.Log($"[ProjectSetup] Build Result: {summary.result} | Total Size: {summary.totalSize} bytes | Errors: {summary.totalErrors} | Time: {summary.totalTime.TotalSeconds:0.1}s");
            if (summary.result != BuildResult.Succeeded)
            {
                throw new Exception($"Windows Standalone build failed with result: {summary.result}");
            }
        }

        private static void EnsureFolders()
        {
            string[] folders =
            {
                "Assets/_Project",
                ConfigFolder,
                ResourcesFolder,
                PrefabsFolder,
                MaterialsFolder,
                ScenesFolder,
                "Assets/_Project/Models",
                "Assets/_Project/Models/Mansion"
            };

            foreach (string folder in folders)
            {
                if (!AssetDatabase.IsValidFolder(folder))
                {
                    string parent = Path.GetDirectoryName(folder)?.Replace("\\", "/") ?? "Assets";
                    string name = Path.GetFileName(folder);
                    AssetDatabase.CreateFolder(parent, name);
                }
            }
        }

        private static void ConfigureProjectAndPlayerSettings()
        {
            EditorSettings.serializationMode = SerializationMode.ForceText;
            VersionControlSettings.mode = "Visible Meta Files";

            PlayerSettings.companyName = "ProjectHollywood";
            PlayerSettings.productName = "ProjectHollywood";
            PlayerSettings.bundleVersion = "0.2.0";
            PlayerSettings.runInBackground = true;
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.defaultScreenWidth = 1280;
            PlayerSettings.defaultScreenHeight = 720;
            PlayerSettings.resizableWindow = true;
        }

        private static void ConfigureUrpPipeline()
        {
            string rendererPath = $"{ConfigFolder}/ProjectHollywoodURP_Renderer.asset";
            string pipelinePath = $"{ConfigFolder}/ProjectHollywoodURP_Pipeline.asset";

            UniversalRendererData rendererData = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(rendererPath);
            if (rendererData == null)
            {
                rendererData = ScriptableObject.CreateInstance<UniversalRendererData>();
                AssetDatabase.CreateAsset(rendererData, rendererPath);
            }

            UniversalRenderPipelineAsset pipelineAsset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(pipelinePath);
            if (pipelineAsset == null)
            {
                pipelineAsset = UniversalRenderPipelineAsset.Create(rendererData);
                AssetDatabase.CreateAsset(pipelineAsset, pipelinePath);
            }

            GraphicsSettings.defaultRenderPipeline = pipelineAsset;
            QualitySettings.renderPipeline = pipelineAsset;
            EditorUtility.SetDirty(rendererData);
            EditorUtility.SetDirty(pipelineAsset);
        }

        private static GameConfig CreateOrUpdateConfigAssets()
        {
            string hunterDefPath = $"{ConfigFolder}/Hunter_PDiddy.asset";
            CharacterDefinition hunterDef = AssetDatabase.LoadAssetAtPath<CharacterDefinition>(hunterDefPath);
            if (hunterDef == null)
            {
                hunterDef = ScriptableObject.CreateInstance<CharacterDefinition>();
                AssetDatabase.CreateAsset(hunterDef, hunterDefPath);
            }
            hunterDef.characterId = "hunter_pdiddy";
            hunterDef.displayName = "P. Diddy (Hunter)";
            hunterDef.role = PlayerRole.Hunter;
            hunterDef.description = "Mansion Host Hunter persona with 25-damage melee attack, baby oil slow throwables (20s slow), 15s cloak, and 15s reveal sense.";
            hunterDef.primaryColor = new Color(0.11f, 0.11f, 0.15f, 1f);
            hunterDef.accentColor = new Color(0.92f, 0.76f, 0.22f, 1f);
            hunterDef.baseWalkSpeed = 2.16f;
            hunterDef.sprintOrFastSpeed = 5.25f;
            EditorUtility.SetDirty(hunterDef);

            string survivorDefPath = $"{ConfigFolder}/Survivor_Guest.asset";
            CharacterDefinition survivorDef = AssetDatabase.LoadAssetAtPath<CharacterDefinition>(survivorDefPath);
            if (survivorDef == null)
            {
                survivorDef = ScriptableObject.CreateInstance<CharacterDefinition>();
                AssetDatabase.CreateAsset(survivorDef, survivorDefPath);
            }
            survivorDef.characterId = "survivor_guest";
            survivorDef.displayName = "Mansion Guest (Survivor)";
            survivorDef.role = PlayerRole.Survivor;
            survivorDef.description = "Mansion Guest Survivor able to hide in wardrobes, vault obstacles, heal with medkits, and stun the Hunter for 8s with a Baseball Bat.";
            survivorDef.primaryColor = new Color(0.18f, 0.56f, 0.78f, 1f);
            survivorDef.accentColor = new Color(0.85f, 0.90f, 0.95f, 1f);
            survivorDef.baseWalkSpeed = 6.0f;
            survivorDef.sprintOrFastSpeed = 6.0f;
            survivorDef.crouchSpeed = 2.0f;
            EditorUtility.SetDirty(survivorDef);

            string resConfigPath = $"{ResourcesFolder}/GameConfig.asset";
            GameConfig config = AssetDatabase.LoadAssetAtPath<GameConfig>(resConfigPath);
            if (config == null)
            {
                config = ScriptableObject.CreateInstance<GameConfig>();
                AssetDatabase.CreateAsset(config, resConfigPath);
            }
            config.hunterDefinition = hunterDef;
            config.survivorDefinition = survivorDef;
            EditorUtility.SetDirty(config);

            // Also keep a copy in Assets/_Project/Config/GameConfig.asset for convenient inspection
            string projConfigPath = $"{ConfigFolder}/GameConfig.asset";
            if (AssetDatabase.LoadAssetAtPath<GameConfig>(projConfigPath) == null)
            {
                AssetDatabase.CopyAsset(resConfigPath, projConfigPath);
            }

            return config;
        }

        public static Material GetOrCreateUrpMaterial(string matName, Color color, float smoothness = 0.35f)
        {
            string path = $"{MaterialsFolder}/{matName}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            Shader sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            if (mat == null)
            {
                mat = new Material(sh);
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.shader = sh;
            mat.color = color;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static GameObject CreateOrUpdatePrefabs(GameConfig config)
        {
            Material hunterSuitMat = GetOrCreateUrpMaterial("M_HunterSuit", new Color(0.11f, 0.11f, 0.15f, 1f), 0.5f);
            Material hunterSkinMat = GetOrCreateUrpMaterial("M_HunterSkin", new Color(0.45f, 0.30f, 0.21f, 1f), 0.3f);
            Material goldMat = GetOrCreateUrpMaterial("M_GoldAccent", new Color(0.92f, 0.76f, 0.22f, 1f), 0.75f);
            Material survivorJacketMat = GetOrCreateUrpMaterial("M_SurvivorJacket", new Color(0.18f, 0.56f, 0.78f, 1f), 0.4f);
            Material survivorSkinMat = GetOrCreateUrpMaterial("M_SurvivorSkin", new Color(0.76f, 0.58f, 0.45f, 1f), 0.3f);
            Material woodBatMat = GetOrCreateUrpMaterial("M_BaseballBatWood", new Color(0.75f, 0.55f, 0.28f, 1f), 0.45f);
            Material beaconMat = GetOrCreateUrpMaterial("M_RevealBeacon", new Color(1f, 0.15f, 0.15f, 1f), 0.8f);

            // Create HunterVisual.prefab & SurvivorVisual.prefab
            GameObject hunterVisRoot = BuildHunterVisualObject(hunterSuitMat, hunterSkinMat, goldMat, out GameObject oilProp);
            string hunterVisPath = $"{PrefabsFolder}/HunterVisual.prefab";
            PrefabUtility.SaveAsPrefabAsset(hunterVisRoot, hunterVisPath);
            UnityEngine.Object.DestroyImmediate(hunterVisRoot);

            GameObject survivorVisRoot = BuildSurvivorVisualObject(survivorJacketMat, survivorSkinMat, woodBatMat, out GameObject batProp);
            string survivorVisPath = $"{PrefabsFolder}/SurvivorVisual.prefab";
            PrefabUtility.SaveAsPrefabAsset(survivorVisRoot, survivorVisPath);
            UnityEngine.Object.DestroyImmediate(survivorVisRoot);

            if (config != null)
            {
                if (config.hunterDefinition != null)
                {
                    config.hunterDefinition.visualPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(hunterVisPath);
                    EditorUtility.SetDirty(config.hunterDefinition);
                }
                if (config.survivorDefinition != null)
                {
                    config.survivorDefinition.visualPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(survivorVisPath);
                    EditorUtility.SetDirty(config.survivorDefinition);
                }
            }

            // Create NetworkPlayer.prefab
            GameObject playerRoot = new GameObject("NetworkPlayer");
            playerRoot.AddComponent<NetworkObject>();

            CharacterController cc = playerRoot.AddComponent<CharacterController>();
            cc.height = 1.8f;
            cc.radius = 0.38f;
            cc.center = new Vector3(0f, 0.9f, 0f);
            cc.stepOffset = 0.4f;
            cc.slopeLimit = 48f;

            NetworkPlayerCharacter npc = playerRoot.AddComponent<NetworkPlayerCharacter>();

            GameObject hv = BuildHunterVisualObject(hunterSuitMat, hunterSkinMat, goldMat, out GameObject hvOil);
            hv.transform.SetParent(playerRoot.transform, false);
            npc.hunterVisualRoot = hv;
            npc.equippedOilVisual = hvOil;

            GameObject sv = BuildSurvivorVisualObject(survivorJacketMat, survivorSkinMat, woodBatMat, out GameObject svBat);
            sv.transform.SetParent(playerRoot.transform, false);
            npc.survivorVisualRoot = sv;
            npc.equippedBatVisual = svBat;

            GameObject beacon = CreateVisualPart(playerRoot.transform, "RevealBeacon", PrimitiveType.Sphere, new Vector3(0f, 2.25f, 0f), new Vector3(0.28f, 0.28f, 0.28f), beaconMat);
            beacon.SetActive(false);
            npc.revealBeaconVisual = beacon;

            string playerPrefabPath = $"{PrefabsFolder}/NetworkPlayer.prefab";
            GameObject savedPlayerPrefab = PrefabUtility.SaveAsPrefabAsset(playerRoot, playerPrefabPath);
            UnityEngine.Object.DestroyImmediate(playerRoot);

            return savedPlayerPrefab;
        }

        private static GameObject BuildHunterVisualObject(Material suitMat, Material skinMat, Material goldMat, out GameObject weaponProp)
        {
            GameObject root = new GameObject("HunterVisual");
            CreateVisualPart(root.transform, "Torso", PrimitiveType.Capsule, new Vector3(0f, 1.05f, 0f), new Vector3(0.55f, 0.52f, 0.35f), suitMat);
            CreateVisualPart(root.transform, "Head", PrimitiveType.Sphere, new Vector3(0f, 1.72f, 0f), new Vector3(0.34f, 0.36f, 0.34f), skinMat);
            CreateVisualPart(root.transform, "Sunglasses", PrimitiveType.Cube, new Vector3(0f, 1.74f, 0.15f), new Vector3(0.28f, 0.08f, 0.08f), suitMat);
            CreateVisualPart(root.transform, "GoldChain", PrimitiveType.Cylinder, new Vector3(0f, 1.38f, 0.04f), new Vector3(0.36f, 0.03f, 0.28f), goldMat);
            weaponProp = CreateVisualPart(root.transform, "EquippedWeaponAndOil", PrimitiveType.Cylinder, new Vector3(0.36f, 1.05f, 0.32f), new Vector3(0.12f, 0.28f, 0.12f), goldMat);
            return root;
        }

        private static GameObject BuildSurvivorVisualObject(Material jacketMat, Material skinMat, Material batMat, out GameObject batProp)
        {
            GameObject root = new GameObject("SurvivorVisual");
            CreateVisualPart(root.transform, "Torso", PrimitiveType.Capsule, new Vector3(0f, 0.98f, 0f), new Vector3(0.48f, 0.48f, 0.32f), jacketMat);
            CreateVisualPart(root.transform, "Head", PrimitiveType.Sphere, new Vector3(0f, 1.62f, 0f), new Vector3(0.32f, 0.34f, 0.32f), skinMat);
            batProp = CreateVisualPart(root.transform, "EquippedBaseballBat", PrimitiveType.Cylinder, new Vector3(0.34f, 1.15f, 0.28f), new Vector3(0.08f, 0.42f, 0.08f), batMat);
            batProp.SetActive(false);
            return root;
        }

        private static GameObject CreateVisualPart(Transform parent, string name, PrimitiveType type, Vector3 pos, Vector3 scale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            Collider c = go.GetComponent<Collider>();
            if (c != null) UnityEngine.Object.DestroyImmediate(c);
            Renderer r = go.GetComponent<Renderer>();
            if (r != null && mat != null) r.sharedMaterial = mat;
            return go;
        }

        private static void CreateBootstrapScene(GameConfig config, GameObject playerPrefab)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            GameObject camGo = new GameObject("BootstrapCamera");
            camGo.tag = "MainCamera";
            Camera cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.05f, 0.06f, 0.09f, 1f);
            camGo.AddComponent<AudioListener>();

            GameObject netRoot = new GameObject("NetworkBootstrap");
            NetworkManager nm = netRoot.AddComponent<NetworkManager>();
            UnityTransport utp = netRoot.AddComponent<UnityTransport>();
            utp.SetConnectionData("127.0.0.1", 7777);

            nm.NetworkConfig = new NetworkConfig
            {
                NetworkTransport = utp,
                PlayerPrefab = playerPrefab,
                ConnectionApproval = true,
                EnableSceneManagement = true,
                TickRate = 60
            };

            SessionController sc = netRoot.AddComponent<SessionController>();
            sc.config = config;

            netRoot.AddComponent<AudioManager>();

            EditorSceneManager.SaveScene(scene, $"{ScenesFolder}/Bootstrap.unity");
        }

        private static void CreateMainMenuScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            GameObject camGo = new GameObject("MainCamera");
            camGo.tag = "MainCamera";
            Camera cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.06f, 0.07f, 0.10f, 1f);
            camGo.AddComponent<AudioListener>();

            GameObject menuCtrl = new GameObject("MainMenuController");
            menuCtrl.AddComponent<MainMenuUI>();

            EditorSceneManager.SaveScene(scene, $"{ScenesFolder}/MainMenu.unity");
        }

        public static void CreateNetworkTestScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            SetupSceneLightingAndCamera("NetworkTestCamera", new Vector3(0f, 8f, -14f));

            Material floorMat = GetOrCreateUrpMaterial("M_ArenaFloor", new Color(0.18f, 0.20f, 0.24f, 1f), 0.25f);
            Material wallMat = GetOrCreateUrpMaterial("M_ArenaWall", new Color(0.28f, 0.30f, 0.35f, 1f), 0.3f);
            Material doorMat = GetOrCreateUrpMaterial("M_WoodDoor", new Color(0.46f, 0.30f, 0.18f, 1f), 0.4f);
            Material hideMat = GetOrCreateUrpMaterial("M_WardrobeSpot", new Color(0.32f, 0.22f, 0.42f, 1f), 0.35f);
            Material vaultMat = GetOrCreateUrpMaterial("M_VaultRail", new Color(0.55f, 0.48f, 0.32f, 1f), 0.35f);

            GameObject envRoot = new GameObject("NetworkTestArena");
            CreateStaticBox(envRoot.transform, "ArenaFloor", new Vector3(0f, -0.25f, 0f), new Vector3(36f, 0.5f, 36f), floorMat);
            CreateStaticBox(envRoot.transform, "NorthWall", new Vector3(0f, 2f, 18f), new Vector3(36f, 4f, 0.6f), wallMat);
            CreateStaticBox(envRoot.transform, "SouthWall", new Vector3(0f, 2f, -18f), new Vector3(36f, 4f, 0.6f), wallMat);
            CreateStaticBox(envRoot.transform, "EastWall", new Vector3(18f, 2f, 0f), new Vector3(0.6f, 4f, 36f), wallMat);
            CreateStaticBox(envRoot.transform, "WestWall", new Vector3(-18f, 2f, 0f), new Vector3(0.6f, 4f, 36f), wallMat);

            // Central divider wall with doorway
            CreateStaticBox(envRoot.transform, "DividerLeft", new Vector3(-6.5f, 2f, 2f), new Vector3(9f, 4f, 0.5f), wallMat);
            CreateStaticBox(envRoot.transform, "DividerRight", new Vector3(6.5f, 2f, 2f), new Vector3(9f, 4f, 0.5f), wallMat);

            // Spawn MatchStateNetwork & HUD
            MatchStateNetwork matchNet = CreateSceneMatchStateAndHud(
                new[] { new Vector3(0f, 0.1f, -10f) },
                new[]
                {
                    new Vector3(-7f, 0.1f, 9f),
                    new Vector3(0f, 0.1f, 10f),
                    new Vector3(7f, 0.1f, 9f),
                    new Vector3(4f, 0.1f, 6f)
                });

            // Interactables in NetworkTest
            CreateSceneDoor(new Vector3(-1.0f, 0f, 2f), Quaternion.identity, doorMat);
            CreateSceneHidingSpot("Test Wardrobe A", new Vector3(-11f, 0f, 8f), Quaternion.Euler(0f, 90f, 0f), hideMat);
            CreateSceneHidingSpot("Test Wardrobe B", new Vector3(11f, 0f, 8f), Quaternion.Euler(0f, -90f, 0f), hideMat);
            CreateSceneVaultObstacle(new Vector3(0f, 0.55f, -3f), Quaternion.identity, vaultMat);

            // Pickups in NetworkTest
            CreateSceneItemPickup("Pickup_BabyOil_1", PickupItemType.BabyOil, new Vector3(-4f, 0.6f, -6f));
            CreateSceneItemPickup("Pickup_BaseballBat_1", PickupItemType.BaseballBat, new Vector3(-5f, 0.6f, 6f));
            CreateSceneItemPickup("Pickup_Medkit_1", PickupItemType.Medkit, new Vector3(5f, 0.6f, 6f));

            EditorSceneManager.SaveScene(scene, $"{ScenesFolder}/NetworkTest.unity");
        }

        private static void CreateOrEnsureMansionScene()
        {
            MansionBuilder.BuildMansionScene();
        }

        public static void SetupSceneLightingAndCamera(string camName, Vector3 camPos)
        {
            GameObject camGo = new GameObject(camName);
            camGo.tag = "MainCamera";
            camGo.transform.position = camPos;
            camGo.transform.rotation = Quaternion.Euler(20f, 0f, 0f);
            Camera cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.08f, 0.09f, 0.14f, 1f);
            camGo.AddComponent<AudioListener>();

            GameObject lightGo = new GameObject("Directional Light");
            lightGo.transform.rotation = Quaternion.Euler(50f, -35f, 0f);
            Light dirLight = lightGo.AddComponent<Light>();
            dirLight.type = LightType.Directional;
            dirLight.color = new Color(1.0f, 0.96f, 0.90f, 1f);
            dirLight.intensity = 1.35f;
            dirLight.shadows = LightShadows.Soft;
        }

        public static MatchStateNetwork CreateSceneMatchStateAndHud(Vector3[] hunterSpawns, Vector3[] survivorSpawns)
        {
            GameObject matchGo = new GameObject("MatchStateNetwork");
            matchGo.AddComponent<NetworkObject>();
            MatchStateNetwork matchNet = matchGo.AddComponent<MatchStateNetwork>();

            GameObject spawnsRoot = new GameObject("SpawnPoints");
            List<Transform> hTransforms = new List<Transform>();
            for (int i = 0; i < hunterSpawns.Length; i++)
            {
                GameObject sp = new GameObject($"HunterSpawn_{i + 1}");
                sp.transform.SetParent(spawnsRoot.transform, false);
                sp.transform.position = hunterSpawns[i];
                hTransforms.Add(sp.transform);
            }
            matchNet.hunterSpawnPoints = hTransforms.ToArray();

            List<Transform> sTransforms = new List<Transform>();
            for (int i = 0; i < survivorSpawns.Length; i++)
            {
                GameObject sp = new GameObject($"SurvivorSpawn_{i + 1}");
                sp.transform.SetParent(spawnsRoot.transform, false);
                sp.transform.position = survivorSpawns[i];
                sp.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
                sTransforms.Add(sp.transform);
            }
            matchNet.survivorSpawnPoints = sTransforms.ToArray();

            GameObject hudGo = new GameObject("GameplayHudController");
            hudGo.AddComponent<GameplayHudUI>();

            return matchNet;
        }

        public static GameObject CreateStaticBox(Transform parent, string name, Vector3 pos, Vector3 scale, Material mat)
        {
            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.SetParent(parent, false);
            box.transform.localPosition = pos;
            box.transform.localScale = scale;
            Renderer r = box.GetComponent<Renderer>();
            if (r != null && mat != null) r.sharedMaterial = mat;
            return box;
        }

        public static DoorInteractable CreateSceneDoor(Vector3 hingeWorldPos, Quaternion rot, Material doorMat, GameObject optionalDoorMeshAsset = null)
        {
            GameObject doorRoot = new GameObject("DoorInteractable");
            doorRoot.transform.SetPositionAndRotation(hingeWorldPos, rot);
            doorRoot.AddComponent<NetworkObject>();

            GameObject pivot = new GameObject("HingePivot");
            pivot.transform.SetParent(doorRoot.transform, false);

            GameObject leaf;
            if (optionalDoorMeshAsset != null)
            {
                leaf = (GameObject)PrefabUtility.InstantiatePrefab(optionalDoorMeshAsset, pivot.transform);
                leaf.transform.localPosition = new Vector3(0.6f, 0f, 0f);
                ApplyMaterialRecursive(leaf, doorMat);
                if (leaf.GetComponentInChildren<Collider>() == null)
                {
                    BoxCollider bc = leaf.AddComponent<BoxCollider>();
                    bc.center = new Vector3(0f, 1.1f, 0f);
                    bc.size = new Vector3(1.2f, 2.2f, 0.14f);
                }
            }
            else
            {
                leaf = CreateStaticBox(pivot.transform, "DoorLeaf", new Vector3(0.95f, 1.15f, 0f), new Vector3(1.9f, 2.3f, 0.14f), doorMat);
            }

            DoorInteractable door = doorRoot.AddComponent<DoorInteractable>();
            door.hingePivot = pivot.transform;
            door.openAngleYaw = -90f;
            door.blockingCollider = leaf.GetComponentInChildren<Collider>();
            return door;
        }

        public static HidingSpotInteractable CreateSceneHidingSpot(string label, Vector3 pos, Quaternion rot, Material mat, GameObject optionalCabinetMesh = null)
        {
            GameObject root = new GameObject($"HidingSpot_{label.Replace(" ", "_")}");
            root.transform.SetPositionAndRotation(pos, rot);
            root.AddComponent<NetworkObject>();

            if (optionalCabinetMesh != null)
            {
                GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(optionalCabinetMesh, root.transform);
                inst.transform.localPosition = Vector3.zero;
                ApplyMaterialRecursive(inst, mat);
                if (inst.GetComponentInChildren<Collider>() == null)
                {
                    BoxCollider bc = root.AddComponent<BoxCollider>();
                    bc.center = new Vector3(0f, 1.1f, 0f);
                    bc.size = new Vector3(1.4f, 2.2f, 1.0f);
                }
            }
            else
            {
                CreateStaticBox(root.transform, "WardrobeBody", new Vector3(0f, 1.15f, 0f), new Vector3(1.4f, 2.3f, 1.0f), mat);
            }

            GameObject entryPt = new GameObject("EntryPoint");
            entryPt.transform.SetParent(root.transform, false);
            entryPt.transform.localPosition = new Vector3(0f, 0.1f, 1.45f);

            GameObject hiddenPt = new GameObject("HiddenPoint");
            hiddenPt.transform.SetParent(root.transform, false);
            hiddenPt.transform.localPosition = new Vector3(0f, 0.1f, 0f);

            HidingSpotInteractable spot = root.AddComponent<HidingSpotInteractable>();
            spot.spotDisplayName = label;
            spot.entryPoint = entryPt.transform;
            spot.hiddenPoint = hiddenPt.transform;
            return spot;
        }

        public static VaultObstacle CreateSceneVaultObstacle(Vector3 pos, Quaternion rot, Material mat)
        {
            GameObject root = new GameObject("VaultObstacle");
            root.transform.SetPositionAndRotation(pos, rot);
            root.AddComponent<NetworkObject>();

            CreateStaticBox(root.transform, "VaultBar", Vector3.zero, new Vector3(2.8f, 1.05f, 0.45f), mat);
            VaultObstacle v = root.AddComponent<VaultObstacle>();
            v.vaultDistance = 2.3f;
            return v;
        }

        public static WorldItemPickup CreateSceneItemPickup(string name, PickupItemType type, Vector3 pos)
        {
            GameObject root = new GameObject(name);
            root.transform.position = pos;
            root.AddComponent<NetworkObject>();

            SphereCollider trigger = root.AddComponent<SphereCollider>();
            trigger.isTrigger = true;
            trigger.radius = 1.1f;

            GameObject visRoot = new GameObject("VisualRoot");
            visRoot.transform.SetParent(root.transform, false);

            switch (type)
            {
                case PickupItemType.BabyOil:
                    Material oilMat = GetOrCreateUrpMaterial("M_BabyOilBottle", new Color(0.95f, 0.86f, 0.26f, 1f), 0.8f);
                    CreateVisualPart(visRoot.transform, "BottleBody", PrimitiveType.Capsule, Vector3.zero, new Vector3(0.28f, 0.38f, 0.28f), oilMat);
                    break;

                case PickupItemType.BaseballBat:
                    Material batMat = GetOrCreateUrpMaterial("M_BaseballBatWood", new Color(0.75f, 0.55f, 0.28f, 1f), 0.45f);
                    GameObject bat = CreateVisualPart(visRoot.transform, "BatMesh", PrimitiveType.Cylinder, Vector3.zero, new Vector3(0.12f, 0.55f, 0.12f), batMat);
                    bat.transform.localRotation = Quaternion.Euler(0f, 0f, 35f);
                    break;

                case PickupItemType.Medkit:
                    Material medMat = GetOrCreateUrpMaterial("M_MedkitPack", new Color(0.88f, 0.18f, 0.22f, 1f), 0.5f);
                    CreateVisualPart(visRoot.transform, "MedkitBox", PrimitiveType.Cube, Vector3.zero, new Vector3(0.45f, 0.30f, 0.35f), medMat);
                    break;

                // Expansion shop items: oversized like the other pickups, with a glow ring so they read as special.
                case PickupItemType.Spatula:
                {
                    var steel = GetOrCreateUrpMaterial("M_SpatulaSteel", new Color(0.78f, 0.8f, 0.82f, 1f), 0.8f);
                    var handle = GetOrCreateUrpMaterial("M_SpatulaHandle", new Color(0.16f, 0.1f, 0.07f, 1f), 0.35f);
                    var tool = new GameObject("Spatula").transform; tool.SetParent(visRoot.transform, false); tool.localRotation = Quaternion.Euler(0f, 0f, 35f);
                    CreateVisualPart(tool, "SpatulaHandle", PrimitiveType.Cube, new Vector3(0f, -0.14f, 0f), new Vector3(0.06f, 0.36f, 0.06f), handle);
                    CreateVisualPart(tool, "SpatulaNeck", PrimitiveType.Cube, new Vector3(0f, 0.08f, 0f), new Vector3(0.035f, 0.12f, 0.02f), steel);
                    CreateVisualPart(tool, "SpatulaBlade", PrimitiveType.Cube, new Vector3(0f, 0.24f, 0f), new Vector3(0.2f, 0.22f, 0.015f), steel);
                    UniquePickupHalo(visRoot.transform, "M_SpatulaGlow", new Color(1f, 0.45f, 0.15f, 1f));
                    break;
                }

                case PickupItemType.CookingOil:
                {
                    var oil = GetOrCreateGlowMaterial("M_CookingOilBottle", new Color(0.95f, 0.66f, 0.1f, 1f), 0.9f, 0.35f);
                    var cap = GetOrCreateUrpMaterial("M_CookingOilCap", new Color(0.1f, 0.42f, 0.18f, 1f), 0.5f);
                    var label = GetOrCreateUrpMaterial("M_CookingOilLabel", new Color(0.92f, 0.9f, 0.82f, 1f), 0.3f);
                    CreateVisualPart(visRoot.transform, "OilJug", PrimitiveType.Cylinder, new Vector3(0f, -0.04f, 0f), new Vector3(0.24f, 0.2f, 0.24f), oil);
                    CreateVisualPart(visRoot.transform, "OilShoulder", PrimitiveType.Cylinder, new Vector3(0f, 0.2f, 0f), new Vector3(0.14f, 0.06f, 0.14f), oil);
                    CreateVisualPart(visRoot.transform, "OilCap", PrimitiveType.Cylinder, new Vector3(0f, 0.29f, 0f), new Vector3(0.09f, 0.035f, 0.09f), cap);
                    CreateVisualPart(visRoot.transform, "OilLabel", PrimitiveType.Cube, new Vector3(0f, -0.04f, 0.115f), new Vector3(0.16f, 0.16f, 0.02f), label);
                    UniquePickupHalo(visRoot.transform, "M_CookingOilGlow", new Color(1f, 0.75f, 0.2f, 1f));
                    break;
                }

                case PickupItemType.EnergyDrink:
                {
                    var can = GetOrCreateGlowMaterial("M_EnergyDrinkCan", new Color(0.4f, 0.95f, 0.15f, 1f), 0.7f, 0.6f);
                    var band = GetOrCreateUrpMaterial("M_EnergyDrinkBand", new Color(0.05f, 0.05f, 0.06f, 1f), 0.6f);
                    var lid = GetOrCreateUrpMaterial("M_EnergyDrinkLid", new Color(0.75f, 0.77f, 0.8f, 1f), 0.85f);
                    CreateVisualPart(visRoot.transform, "Can", PrimitiveType.Cylinder, Vector3.zero, new Vector3(0.15f, 0.17f, 0.15f), can);
                    CreateVisualPart(visRoot.transform, "CanBand", PrimitiveType.Cylinder, new Vector3(0f, 0.02f, 0f), new Vector3(0.155f, 0.04f, 0.155f), band);
                    CreateVisualPart(visRoot.transform, "CanLid", PrimitiveType.Cylinder, new Vector3(0f, 0.175f, 0f), new Vector3(0.13f, 0.008f, 0.13f), lid);
                    UniquePickupHalo(visRoot.transform, "M_EnergyDrinkGlow", new Color(0.45f, 1f, 0.2f, 1f));
                    break;
                }

                case PickupItemType.Helmet:
                {
                    var shell = GetOrCreateUrpMaterial("M_HockeyHelmetShell", new Color(0.62f, 0.07f, 0.08f, 1f), 0.65f);
                    var cage = GetOrCreateUrpMaterial("M_HockeyHelmetCage", new Color(0.85f, 0.85f, 0.82f, 1f), 0.75f);
                    CreateVisualPart(visRoot.transform, "HelmetShell", PrimitiveType.Sphere, new Vector3(0f, 0.04f, -0.02f), new Vector3(0.36f, 0.28f, 0.4f), shell);
                    CreateVisualPart(visRoot.transform, "HelmetBrim", PrimitiveType.Cube, new Vector3(0f, -0.04f, 0.13f), new Vector3(0.34f, 0.04f, 0.1f), shell);
                    for (int i = 0; i < 3; i++)
                        CreateVisualPart(visRoot.transform, "CageBar", PrimitiveType.Cube, new Vector3(0f, -0.1f - i * 0.07f, 0.2f), new Vector3(0.26f, 0.016f, 0.016f), cage);
                    foreach (float x in new[] { -0.08f, 0f, 0.08f })
                        CreateVisualPart(visRoot.transform, "CageStrut", PrimitiveType.Cube, new Vector3(x, -0.17f, 0.205f), new Vector3(0.016f, 0.2f, 0.016f), cage);
                    UniquePickupHalo(visRoot.transform, "M_HockeyHelmetGlow", new Color(0.95f, 0.25f, 0.25f, 1f));
                    break;
                }
            }

            // Modelled visuals replace the primitive stand-ins above (the shop glow ring and light are kept).
            PickupModels.Build(type, visRoot.transform);

            WorldItemPickup pickup = root.AddComponent<WorldItemPickup>();
            pickup.itemType = type;
            pickup.visualRoot = visRoot.transform;
            if (UniqueItemRules.IsUnique(type)) pickup.respawnSeconds = UniqueItemRules.RespawnSeconds;
            return pickup;
        }

        // Faint glowing floor ring under a shop item (inside the visual root, so it hides when the item is taken).
        private static void UniquePickupHalo(Transform visualRoot, string materialName, Color color)
        {
            var glow = GetOrCreateGlowMaterial(materialName, color * 0.6f, 0.2f, 1.6f);
            var ring = CreateVisualPart(visualRoot, "ShopItemGlowRing", PrimitiveType.Cylinder, new Vector3(0f, -0.62f, 0f), new Vector3(0.7f, 0.004f, 0.7f), glow);
            ring.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            // A small unshadowed glow so the item can be found in the dark shops; it goes out while the item is taken.
            var lightGo = new GameObject("ShopItemGlowLight"); lightGo.transform.SetParent(visualRoot, false); lightGo.transform.localPosition = new Vector3(0f, 0.35f, 0f);
            var glowLight = lightGo.AddComponent<Light>(); glowLight.type = LightType.Point; glowLight.color = color;
            glowLight.range = 2.4f; glowLight.intensity = 0.9f; glowLight.shadows = LightShadows.None; glowLight.renderMode = LightRenderMode.Auto;
        }

        public static Material GetOrCreateGlowMaterial(string matName, Color color, float smoothness, float glow)
        {
            var mat = GetOrCreateUrpMaterial(matName, color, smoothness);
            mat.EnableKeyword("_EMISSION");
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive; // None makes URP drop _EMISSION on save
            if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", color * glow);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        public static void ApplyMaterialRecursive(GameObject root, Material mat)
        {
            if (root == null || mat == null) return;
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Material[] mats = new Material[renderers[i].sharedMaterials.Length];
                for (int m = 0; m < mats.Length; m++) mats[m] = mat;
                renderers[i].sharedMaterials = mats;
            }
        }

        private static void ConfigureBuildScenes()
        {
            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene($"{ScenesFolder}/Bootstrap.unity", true),
                new EditorBuildSettingsScene($"{ScenesFolder}/MainMenu.unity", true),
                new EditorBuildSettingsScene($"{ScenesFolder}/NetworkTest.unity", true),
                new EditorBuildSettingsScene($"{ScenesFolder}/Mansion.unity", true),
                new EditorBuildSettingsScene(DetroitNeighborhoodBuilder.ScenePath, true),
                new EditorBuildSettingsScene(ProjectHollywood.Editor.AfterParty.AfterPartyBuilder.ScenePath, true),
                new EditorBuildSettingsScene(ProjectHollywood.Editor.WhiteParty.WhitePartyBuilder.ScenePath, true),
                new EditorBuildSettingsScene(ProjectHollywood.UI.CharacterCreatorLauncher.ScenePath, true)
            };
        }
    }
}
#endif
