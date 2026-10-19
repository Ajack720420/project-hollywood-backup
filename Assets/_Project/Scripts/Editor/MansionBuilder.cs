#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using ProjectHollywood.Gameplay;
using ProjectHollywood.Interaction;
using ProjectHollywood.Networking;

namespace ProjectHollywood.Editor
{
    [Serializable]
    public class MeshCatalogEntry
    {
        public string assetPath;
        public string meshName;
        public Vector3 worldBoundsCenter;
        public Vector3 worldBoundsSize;
        public int vertexCount;
        public int subMeshCount;
    }

    [Serializable]
    public class MeshCatalogReport
    {
        public int totalModels;
        public List<MeshCatalogEntry> entries = new List<MeshCatalogEntry>();
    }

    /// <summary>
    /// Ensures all Mansion FBX files under Assets/_Project/Models/Mansion import at 1:1 meter scale
    /// (overriding the 0.01 cm file scale header verified during the P3 pilot import) with MeshColliders.
    /// </summary>
    public class MansionModelPostprocessor : AssetPostprocessor
    {
        private void OnPreprocessModel()
        {
            if (!assetPath.StartsWith("Assets/_Project/Models/Mansion", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            ModelImporter importer = (ModelImporter)assetImporter;
            importer.useFileScale = false;
            importer.globalScale = 1.0f;
            importer.addCollider = true;
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
        }
    }

    public static class MansionBuilder
    {
        private const string ModelsRoot = "Assets/_Project/Models/Mansion";
        private const string ScenesFolder = "Assets/_Project/Scenes";

        [MenuItem("ProjectHollywood/3. Catalog & Build Playable Mansion (P3)")]
        public static void CatalogAndBuildMansion()
        {
            CatalogMansionMeshes();
            BuildMansionScene();
        }

        public static void CatalogMansionMeshes()
        {
            AssetDatabase.Refresh();
            string[] guids = AssetDatabase.FindAssets("t:Model", new[] { ModelsRoot });
            MeshCatalogReport report = new MeshCatalogReport
            {
                totalModels = guids.Length
            };

            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                ModelImporter importer = AssetImporter.GetAtPath(path) as ModelImporter;
                if (importer != null && (importer.useFileScale || !importer.addCollider || Mathf.Abs(importer.globalScale - 1.0f) > 0.001f))
                {
                    importer.useFileScale = false;
                    importer.globalScale = 1.0f;
                    importer.addCollider = true;
                    importer.materialImportMode = ModelImporterMaterialImportMode.None;
                    importer.SaveAndReimport();
                }

                GameObject modelPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (modelPrefab == null) continue;

                MeshFilter mf = modelPrefab.GetComponentInChildren<MeshFilter>();
                Renderer rend = modelPrefab.GetComponentInChildren<Renderer>();
                if (mf != null && mf.sharedMesh != null)
                {
                    Mesh m = mf.sharedMesh;
                    Bounds wb = rend != null ? rend.bounds : m.bounds;
                    var entry = new MeshCatalogEntry
                    {
                        assetPath = path,
                        meshName = m.name,
                        worldBoundsCenter = wb.center,
                        worldBoundsSize = wb.size,
                        vertexCount = m.vertexCount,
                        subMeshCount = m.subMeshCount
                    };
                    report.entries.Add(entry);
                }
            }

            string catalogPath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "Porting", "mansion_mesh_catalog.json"));
            File.WriteAllText(catalogPath, JsonUtility.ToJson(report, true));
            Debug.Log($"[MansionBuilder] Cataloged {report.entries.Count} Mansion FBX models to {catalogPath}");

            BuildMansionCatalogScene(guids);
        }

        public static void BuildMansionCatalogScene(string[] modelGuids)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            ProjectSetup.SetupSceneLightingAndCamera("CatalogCamera", new Vector3(55f, 35f, -45f));

            Material floorMat = ProjectSetup.GetOrCreateUrpMaterial("M_ArenaFloor", new Color(0.18f, 0.20f, 0.24f, 1f), 0.25f);
            Material modelMat = ProjectSetup.GetOrCreateUrpMaterial("M_MansionPlasterWall", new Color(0.88f, 0.85f, 0.78f, 1f), 0.35f);
            Material refMat = ProjectSetup.GetOrCreateUrpMaterial("M_GoldAccent", new Color(0.92f, 0.76f, 0.22f, 1f), 0.75f);

            GameObject root = new GameObject("MansionCatalog_144_Models");
            ProjectSetup.CreateStaticBox(root.transform, "CatalogGroundPlane", new Vector3(55f, -0.25f, 55f), new Vector3(160f, 0.5f, 160f), floorMat);

            // 1.8m Player Scale Reference and 1.0m Cube Reference at Origin
            GameObject refRoot = new GameObject("ScaleReference_Origin");
            refRoot.transform.SetParent(root.transform, false);
            ProjectSetup.CreateStaticBox(refRoot.transform, "RefCube_1m", new Vector3(-4f, 0.5f, 0f), Vector3.one, refMat);
            GameObject refPlayer = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            refPlayer.name = "RefPlayer_1_8m";
            refPlayer.transform.SetParent(refRoot.transform, false);
            refPlayer.transform.position = new Vector3(-2f, 0.9f, 0f);
            refPlayer.transform.localScale = new Vector3(0.75f, 0.9f, 0.75f);

            int cols = 12;
            float spacing = 10f;
            for (int i = 0; i < modelGuids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(modelGuids[i]);
                GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (asset == null) continue;

                int row = i / cols;
                int col = i % cols;
                Vector3 pos = new Vector3(col * spacing, 0f, row * spacing);

                GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(asset, root.transform);
                inst.name = $"{i + 1:000}_{Path.GetFileNameWithoutExtension(path)}";
                inst.transform.position = pos;
                ProjectSetup.ApplyMaterialRecursive(inst, modelMat);
            }

            EditorSceneManager.SaveScene(scene, $"{ScenesFolder}/MansionCatalog.unity");
            Debug.Log($"[MansionBuilder] Saved MansionCatalog.unity with {modelGuids.Length} FBX models.");
        }

        public static void BuildMansionScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            ProjectSetup.SetupSceneLightingAndCamera("MansionMainCamera", new Vector3(0f, 12f, -24f));

            // Create URP Material Palette for the Mansion
            Material marbleFloorMat = ProjectSetup.GetOrCreateUrpMaterial("M_MansionMarbleFloor", new Color(0.84f, 0.81f, 0.76f, 1f), 0.65f);
            Material upperWoodMat = ProjectSetup.GetOrCreateUrpMaterial("M_MansionUpperWood", new Color(0.42f, 0.28f, 0.18f, 1f), 0.50f);
            Material plasterWallMat = ProjectSetup.GetOrCreateUrpMaterial("M_MansionPlasterWall", new Color(0.90f, 0.88f, 0.83f, 1f), 0.30f);
            Material darkTrimMat = ProjectSetup.GetOrCreateUrpMaterial("M_MansionDarkTrim", new Color(0.18f, 0.18f, 0.22f, 1f), 0.55f);
            Material woodDoorMat = ProjectSetup.GetOrCreateUrpMaterial("M_WoodDoor", new Color(0.46f, 0.30f, 0.18f, 1f), 0.45f);
            Material wardrobeMat = ProjectSetup.GetOrCreateUrpMaterial("M_WardrobeMahogany", new Color(0.34f, 0.20f, 0.14f, 1f), 0.50f);
            Material sofaLeatherMat = ProjectSetup.GetOrCreateUrpMaterial("M_SofaCreamLeather", new Color(0.88f, 0.84f, 0.76f, 1f), 0.45f);
            Material goldChandelierMat = ProjectSetup.GetOrCreateUrpMaterial("M_ChandelierGold", new Color(0.94f, 0.78f, 0.26f, 1f), 0.80f);
            Material poolWaterMat = ProjectSetup.GetOrCreateUrpMaterial("M_PoolWater", new Color(0.16f, 0.68f, 0.86f, 1f), 0.85f);
            Material foliageMat = ProjectSetup.GetOrCreateUrpMaterial("M_FoliageGreen", new Color(0.18f, 0.48f, 0.22f, 1f), 0.25f);
            Material grassMat = ProjectSetup.GetOrCreateUrpMaterial("M_LawnGrass", new Color(0.20f, 0.38f, 0.18f, 1f), 0.15f);
            Material vaultMat = ProjectSetup.GetOrCreateUrpMaterial("M_VaultRail", new Color(0.62f, 0.50f, 0.30f, 1f), 0.45f);

            GameObject mansionRoot = new GameObject("MansionEnvironment");
            GameObject structRoot = new GameObject("Architecture_Structure");
            structRoot.transform.SetParent(mansionRoot.transform, false);
            GameObject fbxShellRoot = new GameObject("Imported_FBX_Mansion_Assets");
            fbxShellRoot.transform.SetParent(mansionRoot.transform, false);
            GameObject propsRoot = new GameObject("Interior_And_Garden_Props");
            propsRoot.transform.SetParent(mansionRoot.transform, false);
            GameObject lightsRoot = new GameObject("Interior_Lights");
            lightsRoot.transform.SetParent(mansionRoot.transform, false);

            // =========================================================================
            // 1. TWO-FLOOR PLAYABLE ARCHITECTURE (Ground Y=0, Upper Y=5.0m)
            //    Footprint: 44m (X: -22 to +22) x 36m (Z: -18 to +18)
            //    Two full staircases (West Foyer Stairs & East Gallery Stairs) creating
            //    continuous horizontal and vertical pursuit loops.
            // =========================================================================

            // Exterior Lawn & Ground Floor Slab
            ProjectSetup.CreateStaticBox(structRoot.transform, "ExteriorGroundLawn", new Vector3(0f, -0.35f, 0f), new Vector3(64f, 0.5f, 56f), grassMat);
            ProjectSetup.CreateStaticBox(structRoot.transform, "GroundFloorMarbleSlab", new Vector3(0f, -0.20f, 0f), new Vector3(44f, 0.4f, 36f), marbleFloorMat);

            // Outer Perimeter Walls (Height 10m covering both floors)
            ProjectSetup.CreateStaticBox(structRoot.transform, "PerimeterWall_South", new Vector3(0f, 5f, -18f), new Vector3(44f, 10f, 0.6f), plasterWallMat);
            ProjectSetup.CreateStaticBox(structRoot.transform, "PerimeterWall_North", new Vector3(0f, 5f, 18f), new Vector3(44f, 10f, 0.6f), plasterWallMat);
            ProjectSetup.CreateStaticBox(structRoot.transform, "PerimeterWall_West", new Vector3(-22f, 5f, 0f), new Vector3(0.6f, 10f, 36f), plasterWallMat);
            ProjectSetup.CreateStaticBox(structRoot.transform, "PerimeterWall_East", new Vector3(22f, 5f, 0f), new Vector3(0.6f, 10f, 36f), plasterWallMat);

            // Ground Floor Interior Room Partitions (with doorway openings for circulation loops)
            // West Wing (VIP Lounge: X = -22 to -7) divider at X = -7
            ProjectSetup.CreateStaticBox(structRoot.transform, "GF_Wall_WestLounge_S", new Vector3(-7f, 2.5f, -13.5f), new Vector3(0.4f, 5f, 9f), plasterWallMat);
            ProjectSetup.CreateStaticBox(structRoot.transform, "GF_Wall_WestLounge_M", new Vector3(-7f, 2.5f, -1.5f), new Vector3(0.4f, 5f, 9f), plasterWallMat);
            ProjectSetup.CreateStaticBox(structRoot.transform, "GF_Wall_WestLounge_N", new Vector3(-7f, 2.5f, 11.5f), new Vector3(0.4f, 5f, 11f), plasterWallMat);

            // East Wing (Dining & Kitchen: X = +7 to +22) divider at X = +7
            ProjectSetup.CreateStaticBox(structRoot.transform, "GF_Wall_EastKitchen_S", new Vector3(7f, 2.5f, -13.5f), new Vector3(0.4f, 5f, 9f), plasterWallMat);
            ProjectSetup.CreateStaticBox(structRoot.transform, "GF_Wall_EastKitchen_M", new Vector3(7f, 2.5f, -1.5f), new Vector3(0.4f, 5f, 9f), plasterWallMat);
            ProjectSetup.CreateStaticBox(structRoot.transform, "GF_Wall_EastKitchen_N", new Vector3(7f, 2.5f, 11.5f), new Vector3(0.4f, 5f, 11f), plasterWallMat);

            // North Courtyard Partition (Z = +6) with central and side openings
            ProjectSetup.CreateStaticBox(structRoot.transform, "GF_Wall_NorthTerrace_W", new Vector3(-16f, 2.5f, 6f), new Vector3(8f, 5f, 0.4f), plasterWallMat);
            ProjectSetup.CreateStaticBox(structRoot.transform, "GF_Wall_NorthTerrace_C", new Vector3(0f, 2.5f, 6f), new Vector3(8f, 5f, 0.4f), plasterWallMat);
            ProjectSetup.CreateStaticBox(structRoot.transform, "GF_Wall_NorthTerrace_E", new Vector3(16f, 2.5f, 6f), new Vector3(8f, 5f, 0.4f), plasterWallMat);

            // Upper Floor (Y = 5.0m) Mezzanine & Wing Slabs (leaving central atrium open & stairwells open)
            ProjectSetup.CreateStaticBox(structRoot.transform, "UF_Slab_WestMasterSuite", new Vector3(-15.5f, 4.85f, 0f), new Vector3(13f, 0.35f, 35.4f), upperWoodMat);
            ProjectSetup.CreateStaticBox(structRoot.transform, "UF_Slab_EastStudySuite", new Vector3(15.5f, 4.85f, 0f), new Vector3(13f, 0.35f, 35.4f), upperWoodMat);
            ProjectSetup.CreateStaticBox(structRoot.transform, "UF_Slab_SouthBridge", new Vector3(0f, 4.85f, -13.5f), new Vector3(18f, 0.35f, 8.5f), upperWoodMat);
            ProjectSetup.CreateStaticBox(structRoot.transform, "UF_Slab_NorthBridge", new Vector3(0f, 4.85f, 12.0f), new Vector3(18f, 0.35f, 11.5f), upperWoodMat);

            // Walkable Twin Staircases (Ground Y=0 -> Upper Y=5.0m)
            // Staircase 1: West Atrium Staircase (X = -6.5, Z = -8.5 to +1.5)
            BuildWalkableStaircase(structRoot.transform, "Staircase_West", new Vector3(-6.2f, 0f, -8.5f), new Vector3(-6.2f, 5.0f, 1.5f), 2.8f, 20, marbleFloorMat);
            // Staircase 2: East Atrium Staircase (X = +6.5, Z = -8.5 to +1.5)
            BuildWalkableStaircase(structRoot.transform, "Staircase_East", new Vector3(6.2f, 0f, -8.5f), new Vector3(6.2f, 5.0f, 1.5f), 2.8f, 20, marbleFloorMat);

            // Upper Floor Suite Partitions with Doorways
            ProjectSetup.CreateStaticBox(structRoot.transform, "UF_Wall_WestSuite_S", new Vector3(-9f, 7.5f, -11f), new Vector3(0.4f, 5f, 12f), plasterWallMat);
            ProjectSetup.CreateStaticBox(structRoot.transform, "UF_Wall_WestSuite_N", new Vector3(-9f, 7.5f, 8f), new Vector3(0.4f, 5f, 14f), plasterWallMat);
            ProjectSetup.CreateStaticBox(structRoot.transform, "UF_Wall_EastSuite_S", new Vector3(9f, 7.5f, -11f), new Vector3(0.4f, 5f, 12f), plasterWallMat);
            ProjectSetup.CreateStaticBox(structRoot.transform, "UF_Wall_EastSuite_N", new Vector3(9f, 7.5f, 8f), new Vector3(0.4f, 5f, 14f), plasterWallMat);

            // Guardrails around Upper Atrium Overlook
            ProjectSetup.CreateStaticBox(structRoot.transform, "UF_Rail_SouthOverlook", new Vector3(0f, 5.55f, -9.2f), new Vector3(10f, 1.1f, 0.25f), darkTrimMat);
            ProjectSetup.CreateStaticBox(structRoot.transform, "UF_Rail_NorthOverlook", new Vector3(0f, 5.55f, 6.2f), new Vector3(10f, 1.1f, 0.25f), darkTrimMat);

            // =========================================================================
            // 2. PLACE IMPORTED MANSION FBX ARCHITECTURAL & PROP MODELS
            // =========================================================================
            PlaceMansionFbxModels(fbxShellRoot.transform, propsRoot.transform,
                marbleFloorMat, plasterWallMat, darkTrimMat, sofaLeatherMat,
                upperWoodMat, goldChandelierMat, poolWaterMat, foliageMat);

            // Warm interior lighting across Foyer, Wings, Pool Courtyard, and Upper Suites
            CreatePointLight(lightsRoot.transform, "Light_FoyerChandelier", new Vector3(0f, 7.8f, -2f), new Color(1.0f, 0.92f, 0.76f), 3.2f, 24f);
            CreatePointLight(lightsRoot.transform, "Light_WestLounge", new Vector3(-14f, 4.0f, -4f), new Color(0.95f, 0.85f, 0.72f), 2.2f, 18f);
            CreatePointLight(lightsRoot.transform, "Light_EastKitchen", new Vector3(14f, 4.0f, -4f), new Color(0.95f, 0.95f, 1.0f), 2.2f, 18f);
            CreatePointLight(lightsRoot.transform, "Light_NorthPool", new Vector3(0f, 5.5f, 12f), new Color(0.65f, 0.90f, 1.0f), 2.5f, 22f);
            CreatePointLight(lightsRoot.transform, "Light_UpperMaster", new Vector3(-15f, 8.8f, 0f), new Color(1.0f, 0.88f, 0.74f), 2.2f, 18f);
            CreatePointLight(lightsRoot.transform, "Light_UpperStudy", new Vector3(15f, 8.8f, 0f), new Color(1.0f, 0.88f, 0.74f), 2.2f, 18f);

            // =========================================================================
            // 3. SPAWN POINTS, DOORS, HIDING SPOTS, VAULTS, AND ITEM PICKUPS
            // =========================================================================
            Vector3[] hunterSpawns =
            {
                new Vector3(0f, 0.15f, -14f),     // Grand Foyer Entrance (Bp_KillerStart_C_1)
                new Vector3(0f, 0.15f, 14f),      // North Pool Courtyard (Bp_KillerStart_C_4)
                new Vector3(0f, 5.15f, -12f)      // Upper Mezzanine Overlook (Bp_KillerStart_C_6)
            };

            Vector3[] survivorSpawns =
            {
                new Vector3(-14f, 0.15f, -12f),   // West VIP Lounge South
                new Vector3(-14f, 0.15f, 11f),    // West Terrace
                new Vector3(17f, 0.15f, -13f),    // East Dining Room: clear of the imported dining table
                new Vector3(14f, 0.15f, 11f),     // East Pool Terrace
                new Vector3(-15f, 5.15f, -10f),   // Upper Master Suite South
                new Vector3(-15f, 5.15f, 10f),    // Upper Master Dressing Room
                new Vector3(15f, 5.15f, -10f),    // Upper Study South
                new Vector3(15f, 5.15f, 10f)      // Upper Gallery North
            };

            ProjectSetup.CreateSceneMatchStateAndHud(hunterSpawns, survivorSpawns);

            GameObject doorMesh = LoadMansionFbx("SM_Int_Door_01");
            GameObject cabinetMesh1 = LoadMansionFbx("SM_Kitchen_Tall_01");
            GameObject cabinetMesh2 = LoadMansionFbx("SM_Kitchen_Tall_02");

            // 8 Host-Authoritative Doors (Bp_Door)
            ProjectSetup.CreateSceneDoor(new Vector3(-7f, 0f, -8.5f), Quaternion.Euler(0f, 90f, 0f), woodDoorMat, doorMesh);
            ProjectSetup.CreateSceneDoor(new Vector3(-7f, 0f, 4.5f), Quaternion.Euler(0f, 90f, 0f), woodDoorMat, doorMesh);
            ProjectSetup.CreateSceneDoor(new Vector3(7f, 0f, -8.5f), Quaternion.Euler(0f, 90f, 0f), woodDoorMat, doorMesh);
            ProjectSetup.CreateSceneDoor(new Vector3(7f, 0f, 4.5f), Quaternion.Euler(0f, 90f, 0f), woodDoorMat, doorMesh);
            ProjectSetup.CreateSceneDoor(new Vector3(-5.5f, 0f, 6f), Quaternion.identity, woodDoorMat, doorMesh);
            ProjectSetup.CreateSceneDoor(new Vector3(4.5f, 0f, 6f), Quaternion.identity, woodDoorMat, doorMesh);
            ProjectSetup.CreateSceneDoor(new Vector3(-9f, 5.0f, -2.5f), Quaternion.Euler(0f, 90f, 0f), woodDoorMat, doorMesh);
            ProjectSetup.CreateSceneDoor(new Vector3(9f, 5.0f, -2.5f), Quaternion.Euler(0f, 90f, 0f), woodDoorMat, doorMesh);

            // 8 Host-Authoritative Hiding Spots (Bp_Hidden) across Ground & Upper Floors
            ProjectSetup.CreateSceneHidingSpot("Foyer Coat Wardrobe", new Vector3(-4.5f, 0f, -16.5f), Quaternion.identity, wardrobeMat, cabinetMesh1);
            ProjectSetup.CreateSceneHidingSpot("VIP Lounge Closet", new Vector3(-20.2f, 0f, -6f), Quaternion.Euler(0f, 90f, 0f), wardrobeMat, cabinetMesh2);
            ProjectSetup.CreateSceneHidingSpot("Cinema Corner Armoire", new Vector3(-20.2f, 0f, 3f), Quaternion.Euler(0f, 90f, 0f), wardrobeMat, cabinetMesh1);
            ProjectSetup.CreateSceneHidingSpot("Chef Pantry Locker", new Vector3(20.2f, 0f, -6f), Quaternion.Euler(0f, -90f, 0f), wardrobeMat, cabinetMesh2);
            ProjectSetup.CreateSceneHidingSpot("Poolside Cabana Closet", new Vector3(-19.5f, 0f, 15.8f), Quaternion.Euler(0f, 180f, 0f), wardrobeMat, cabinetMesh1);
            ProjectSetup.CreateSceneHidingSpot("Master Suite Wardrobe", new Vector3(-20.2f, 5.0f, -4f), Quaternion.Euler(0f, 90f, 0f), wardrobeMat, cabinetMesh2);
            ProjectSetup.CreateSceneHidingSpot("Dressing Room Closet", new Vector3(-20.2f, 5.0f, 9f), Quaternion.Euler(0f, 90f, 0f), wardrobeMat, cabinetMesh1);
            ProjectSetup.CreateSceneHidingSpot("Executive Study Armoire", new Vector3(20.2f, 5.0f, 4f), Quaternion.Euler(0f, -90f, 0f), wardrobeMat, cabinetMesh2);

            // 4 Host-Validated Vault Obstacles (Bp_Survivor vaulting)
            ProjectSetup.CreateSceneVaultObstacle(new Vector3(0f, 0.55f, -5.5f), Quaternion.identity, vaultMat);
            ProjectSetup.CreateSceneVaultObstacle(new Vector3(-14f, 0.55f, -1.5f), Quaternion.identity, vaultMat);
            ProjectSetup.CreateSceneVaultObstacle(new Vector3(14f, 0.55f, -1.5f), Quaternion.identity, vaultMat);
            ProjectSetup.CreateSceneVaultObstacle(new Vector3(0f, 5.55f, 10.5f), Quaternion.Euler(0f, 90f, 0f), vaultMat);

            // 5 Baseball Bat Pickups (matching 5 Bp_BaseballLocation_C in Mansion.inspect.json)
            ProjectSetup.CreateSceneItemPickup("Mansion_Bat_1", PickupItemType.BaseballBat, new Vector3(-12f, 0.65f, -9f));
            ProjectSetup.CreateSceneItemPickup("Mansion_Bat_2", PickupItemType.BaseballBat, new Vector3(12f, 0.65f, -9f));
            ProjectSetup.CreateSceneItemPickup("Mansion_Bat_3", PickupItemType.BaseballBat, new Vector3(0f, 0.65f, 9.5f));
            ProjectSetup.CreateSceneItemPickup("Mansion_Bat_4", PickupItemType.BaseballBat, new Vector3(-14f, 5.65f, 2f));
            ProjectSetup.CreateSceneItemPickup("Mansion_Bat_5", PickupItemType.BaseballBat, new Vector3(14f, 5.65f, 2f));

            // 5 Baby Oil Pickups (Bp_BabyOilPickup)
            ProjectSetup.CreateSceneItemPickup("Mansion_BabyOil_1", PickupItemType.BabyOil, new Vector3(3.5f, 0.65f, -11f));
            ProjectSetup.CreateSceneItemPickup("Mansion_BabyOil_2", PickupItemType.BabyOil, new Vector3(-16f, 0.65f, -3f));
            ProjectSetup.CreateSceneItemPickup("Mansion_BabyOil_3", PickupItemType.BabyOil, new Vector3(16f, 0.65f, -3f));
            ProjectSetup.CreateSceneItemPickup("Mansion_BabyOil_4", PickupItemType.BabyOil, new Vector3(6f, 0.65f, 13f));
            ProjectSetup.CreateSceneItemPickup("Mansion_BabyOil_5", PickupItemType.BabyOil, new Vector3(0f, 5.65f, -13f));

            // 4 MedKit Pickups
            ProjectSetup.CreateSceneItemPickup("Mansion_Medkit_1", PickupItemType.Medkit, new Vector3(-17f, 0.65f, 10f));
            ProjectSetup.CreateSceneItemPickup("Mansion_Medkit_2", PickupItemType.Medkit, new Vector3(17f, 0.65f, 10f));
            ProjectSetup.CreateSceneItemPickup("Mansion_Medkit_3", PickupItemType.Medkit, new Vector3(-16f, 5.65f, -12f));
            ProjectSetup.CreateSceneItemPickup("Mansion_Medkit_4", PickupItemType.Medkit, new Vector3(16f, 5.65f, -12f));

            EditorSceneManager.SaveScene(scene, $"{ScenesFolder}/Mansion.unity");
            Debug.Log("[MansionBuilder] Saved complete two-floor playable Mansion.unity scene.");
        }

        private static void BuildWalkableStaircase(Transform parent, string name, Vector3 bottomPos, Vector3 topPos, float width, int stepCount, Material mat)
        {
            GameObject stairRoot = new GameObject(name);
            stairRoot.transform.SetParent(parent, false);

            // Smooth sloped ramp collider so CharacterController climbs effortlessly at any speed
            Vector3 mid = (bottomPos + topPos) * 0.5f;
            float totalLen = Vector3.Distance(bottomPos, topPos);
            Vector3 dir = (topPos - bottomPos).normalized;

            GameObject ramp = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ramp.name = "WalkableRampCollider";
            ramp.transform.SetParent(stairRoot.transform, false);
            ramp.transform.position = mid - Vector3.up * 0.1f;
            ramp.transform.rotation = Quaternion.LookRotation(dir, Vector3.up);
            ramp.transform.localScale = new Vector3(width, 0.25f, totalLen + 0.4f);
            Renderer rampRend = ramp.GetComponent<Renderer>();
            if (rampRend != null) rampRend.enabled = false;

            // Visible architectural steps
            float stepHeight = (topPos.y - bottomPos.y) / stepCount;
            for (int i = 0; i < stepCount; i++)
            {
                float t = (i + 0.5f) / stepCount;
                Vector3 stepPos = Vector3.Lerp(bottomPos, topPos, t);
                stepPos.y = bottomPos.y + (i + 0.5f) * stepHeight;

                GameObject step = GameObject.CreatePrimitive(PrimitiveType.Cube);
                step.name = $"Step_{i + 1}";
                step.transform.SetParent(stairRoot.transform, false);
                step.transform.position = stepPos;
                step.transform.localScale = new Vector3(width, stepHeight, (totalLen / stepCount) * 1.05f);
                Collider c = step.GetComponent<Collider>();
                if (c != null) UnityEngine.Object.DestroyImmediate(c);
                Renderer r = step.GetComponent<Renderer>();
                if (r != null && mat != null) r.sharedMaterial = mat;
            }
        }

        private static void PlaceMansionFbxModels(
            Transform shellRoot,
            Transform propsRoot,
            Material marbleMat,
            Material wallMat,
            Material trimMat,
            Material sofaMat,
            Material woodMat,
            Material goldMat,
            Material waterMat,
            Material foliageMat)
        {
            // Place architectural FBX facades, pillars, stairs, and roof pieces
            SpawnFbxInstance(shellRoot, "SM_Mansion_01_Pillar_01", new Vector3(-4.5f, 0f, -10f), Quaternion.identity, Vector3.one, marbleMat);
            SpawnFbxInstance(shellRoot, "SM_Mansion_01_Pillar_01", new Vector3(4.5f, 0f, -10f), Quaternion.identity, Vector3.one, marbleMat);
            SpawnFbxInstance(shellRoot, "SM_Mansion_01_Pillar_01", new Vector3(-4.5f, 0f, 3f), Quaternion.identity, Vector3.one, marbleMat);
            SpawnFbxInstance(shellRoot, "SM_Mansion_01_Pillar_01", new Vector3(4.5f, 0f, 3f), Quaternion.identity, Vector3.one, marbleMat);
            SpawnFbxInstance(shellRoot, "SM_Structure_Pillar_01", new Vector3(-11f, 0f, 12f), Quaternion.identity, Vector3.one, marbleMat);
            SpawnFbxInstance(shellRoot, "SM_Structure_Pillar_01", new Vector3(11f, 0f, 12f), Quaternion.identity, Vector3.one, marbleMat);

            // Chandelier in Foyer
            SpawnFbxInstance(propsRoot, "SM_Prop_Light_Chandelier_1", new Vector3(0f, 8.2f, -2f), Quaternion.identity, Vector3.one, goldMat, false);

            // West VIP Lounge & Media Room Props
            SpawnFbxInstance(propsRoot, "SM_Prop_Sofa_01", new Vector3(-15f, 0f, -6f), Quaternion.identity, Vector3.one * 0.75f, sofaMat);
            SpawnFbxInstance(propsRoot, "SM_Prop_Sofa_02", new Vector3(-15f, 0f, 2f), Quaternion.Euler(0f, 180f, 0f), Vector3.one * 0.75f, sofaMat);
            SpawnFbxInstance(propsRoot, "SM_Prop_Table_01", new Vector3(-15f, 0f, -4f), Quaternion.identity, Vector3.one * 0.75f, woodMat);
            SpawnFbxInstance(propsRoot, "SM_Prop_TV", new Vector3(-21.2f, 1.1f, -4f), Quaternion.Euler(0f, 90f, 0f), Vector3.one, trimMat);
            SpawnFbxInstance(propsRoot, "SM_Prop_Rug_01", new Vector3(-15f, 0.02f, -4f), Quaternion.identity, Vector3.one, sofaMat, false);
            SpawnFbxInstance(propsRoot, "SM_Prop_PlantPot_01", new Vector3(-9f, 0f, -16f), Quaternion.identity, Vector3.one, foliageMat);

            // East Dining Hall & Kitchen Props
            SpawnFbxInstance(propsRoot, "SM_Kitchen_Island_01", new Vector3(14f, 0f, -4f), Quaternion.identity, Vector3.one, marbleMat);
            SpawnFbxInstance(propsRoot, "SM_Kitchen_Fridge", new Vector3(20.5f, 0f, -2f), Quaternion.Euler(0f, -90f, 0f), Vector3.one, trimMat);
            SpawnFbxInstance(propsRoot, "SM_Prop_Table_02", new Vector3(14f, 0f, -12f), Quaternion.identity, Vector3.one, woodMat);
            SpawnFbxInstance(propsRoot, "SM_Prop_Chair_01", new Vector3(12.5f, 0f, -12f), Quaternion.Euler(0f, 90f, 0f), Vector3.one, sofaMat);
            SpawnFbxInstance(propsRoot, "SM_Prop_Chair_01", new Vector3(15.5f, 0f, -12f), Quaternion.Euler(0f, -90f, 0f), Vector3.one, sofaMat);

            // North Garden Pool & Courtyard Props
            SpawnFbxInstance(propsRoot, "SM_Garden_Pool_01", new Vector3(0f, 0.02f, 13f), Quaternion.identity, Vector3.one, waterMat, false);
            SpawnFbxInstance(propsRoot, "SM_Prop_Pergola_01", new Vector3(-14f, 0f, 13f), Quaternion.identity, Vector3.one, woodMat);
            SpawnFbxInstance(propsRoot, "SM_Prop_Parasol_01", new Vector3(12f, 0f, 13f), Quaternion.identity, Vector3.one, sofaMat);
            SpawnFbxInstance(propsRoot, "SM_Veg_PalmTree_01", new Vector3(-18f, 0f, 15f), Quaternion.identity, Vector3.one, foliageMat);
            SpawnFbxInstance(propsRoot, "SM_Veg_PalmTree_02", new Vector3(18f, 0f, 15f), Quaternion.identity, Vector3.one, foliageMat);
            SpawnFbxInstance(propsRoot, "SM_Veg_Hedge_01", new Vector3(0f, 0f, 17f), Quaternion.identity, Vector3.one, foliageMat);

            // Upper Floor Master Suite & Executive Study Props
            SpawnFbxInstance(propsRoot, "SM_Prop_Bed_01", new Vector3(-16f, 5.0f, -6f), Quaternion.Euler(0f, 90f, 0f), Vector3.one * 0.85f, sofaMat);
            SpawnFbxInstance(propsRoot, "SM_Prop_Bath_01", new Vector3(-16f, 5.0f, 13f), Quaternion.identity, Vector3.one, marbleMat);
            SpawnFbxInstance(propsRoot, "SM_Prop_Sofa_03", new Vector3(15f, 5.0f, -6f), Quaternion.Euler(0f, -90f, 0f), Vector3.one * 0.8f, sofaMat);
            SpawnFbxInstance(propsRoot, "SM_Prop_Light_Tall", new Vector3(19f, 5.0f, -14f), Quaternion.identity, Vector3.one, goldMat);
        }

        private static GameObject LoadMansionFbx(string partialName)
        {
            string[] guids = AssetDatabase.FindAssets($"{partialName} t:Model", new[] { ModelsRoot });
            if (guids != null && guids.Length > 0)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[0]);
                return AssetDatabase.LoadAssetAtPath<GameObject>(path);
            }
            return null;
        }

        private static GameObject SpawnFbxInstance(Transform parent, string fbxName, Vector3 pos, Quaternion rot, Vector3 scale, Material mat, bool keepCollider = true)
        {
            GameObject asset = LoadMansionFbx(fbxName);
            if (asset == null) return null;

            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(asset, parent);
            inst.name = fbxName;
            inst.transform.SetPositionAndRotation(pos, rot);
            inst.transform.localScale = scale;

            ProjectSetup.ApplyMaterialRecursive(inst, mat);

            if (!keepCollider)
            {
                Collider[] cols = inst.GetComponentsInChildren<Collider>(true);
                for (int i = 0; i < cols.Length; i++)
                {
                    UnityEngine.Object.DestroyImmediate(cols[i]);
                }
            }
            return inst;
        }

        private static void CreatePointLight(Transform parent, string name, Vector3 pos, Color color, float intensity, float range)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            Light l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = color;
            l.intensity = intensity;
            l.range = range;
            l.shadows = LightShadows.None;
        }
    }
}
#endif
