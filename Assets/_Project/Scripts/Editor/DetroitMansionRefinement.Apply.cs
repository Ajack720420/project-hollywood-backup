#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ProjectHollywood.Editor.Expansion;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectHollywood.Editor
{
    public static partial class DetroitMansionRefinement
    {
        const string BeforeSceneBackup = AuditDir + "/DetroitNeighborhood.before-refinement.unity";
        const string ReportPath = AuditDir + "/refinement_report.txt";

        const float GroundFloorY = 0.20f;
        const float GroundWallTopY = 5.18f;
        const float GroundCeilingY = 4.68f;

        const float UpperFloorY = 5.20f;
        const float UpperWallTopY = 9.84f;
        const float UpperCeilingY = 9.48f;

        [MenuItem("Tools/Detroit/Mansion Refinement - Apply, Bake, Validate and Capture After")]
        public static void ApplyValidateAndCaptureAfter()
        {
            ApplyAllInternal(restoreFromBackup: true);

            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();

            StaticDrawMerge.Run();
            ExpansionBuilder.BakePlayerNavigation();
            OcclusionCullingBake.BakeDetroit();
            ExpansionValidation.Run();

            var report = new List<string>();
            VerifyGameplayAndSpatialClearance(report);
            File.WriteAllLines(ReportPath, report);

            var mBounds = ComputeMansionBounds();
            CaptureShots("after", mBounds);

            Debug.Log("[DetroitMansionRefinement] ApplyValidateAndCaptureAfter completed. Report: " + ReportPath);
        }

        [MenuItem("Tools/Detroit/Mansion Refinement - Apply Geometry and Lighting Only")]
        public static void ApplyAll()
        {
            ApplyAllInternal(restoreFromBackup: true);
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
        }

        static void ApplyAllInternal(bool restoreFromBackup)
        {
            if (restoreFromBackup && File.Exists(BeforeSceneBackup) && !FilesAreByteEqual(BeforeSceneBackup, ScenePath))
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                for (int attempt = 0; attempt < 6; attempt++)
                {
                    EditorUtility.UnloadUnusedAssetsImmediate();
                    AssetDatabase.ReleaseCachedFileHandles();
                    System.GC.Collect();
                    System.GC.WaitForPendingFinalizers();
                    try
                    {
                        File.Copy(BeforeSceneBackup, ScenePath, overwrite: true);
                        break;
                    }
                    catch (IOException) when (attempt < 5)
                    {
                        System.Threading.Thread.Sleep(500);
                    }
                }
                AssetDatabase.ImportAsset(ScenePath, ImportAssetOptions.ForceUpdate);
            }

            static bool FilesAreByteEqual(string pathA, string pathB)
            {
                var fiA = new FileInfo(pathA);
                var fiB = new FileInfo(pathB);
                if (!fiA.Exists || !fiB.Exists || fiA.Length != fiB.Length) return false;
                using var sA = File.Open(pathA, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                using var sB = File.Open(pathB, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                var bufA = new byte[65536];
                var bufB = new byte[65536];
                while (true)
                {
                    int rA = sA.Read(bufA, 0, bufA.Length);
                    int rB = sB.Read(bufB, 0, bufB.Length);
                    if (rA != rB) return false;
                    if (rA == 0) return true;
                    for (int i = 0; i < rA; i++)
                        if (bufA[i] != bufB[i]) return false;
                }
            }

            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

            // Re-enable merged sources & remove prior merged draw root so all existing objects are directly editable.
            foreach (var srcMr in StaticDrawMerge.Sources())
            {
                if (srcMr) srcMr.enabled = true;
            }
            var oldMerge = GameObject.Find(StaticDrawMerge.RootName);
            if (oldMerge) UnityEngine.Object.DestroyImmediate(oldMerge);

            var priorRefined = GameObject.Find(RefinedRootName);
            if (priorRefined) UnityEngine.Object.DestroyImmediate(priorRefined);

            var refinedRoot = new GameObject(RefinedRootName).transform;
            var pal = BuildPalette();

            var zones = new ArchZones(refinedRoot);
            var cleanups = new List<string>();
            RefineOverbrightSurfaceMaterials(pal, cleanups);
            CleanDefectiveAndMisplacedObjects(pal, cleanups);
            RepositionGroundFurniture(cleanups);

            BuildArchitecturalPartitionsAndArches(zones, pal, cleanups);
            BuildAllCeilings(zones, pal);

            var fixRoot = new GameObject("09 Refined Hero Fixtures").transform;
            fixRoot.SetParent(refinedRoot, false);
            UpgradeHeroFixtures(fixRoot, pal, cleanups);

            var lightRoot = new GameObject("10 Lighting Balance and Arcade Polish").transform;
            lightRoot.SetParent(refinedRoot, false);
            RefineExistingAndAddBalancedLighting(lightRoot, refinedRoot, cleanups);

            var probeRoot = new GameObject("11 Baked Architectural Reflection Probes").transform;
            probeRoot.SetParent(refinedRoot, false);
            BuildAndBakeReflectionProbes(probeRoot);

            Physics.SyncTransforms();
            EditorSceneManager.MarkSceneDirty(scene);
            Debug.Log($"[DetroitMansionRefinement] Applied edits ({cleanups.Count} logged adjustments):\n" + string.Join("\n", cleanups.Take(60)));
        }

        sealed class ArchZones
        {
            public readonly Transform SouthGallery;
            public readonly Transform FoyerSELounge;
            public readonly Transform ArcadeWest;
            public readonly Transform StairGreatRoom;
            public readonly Transform DiningKitchen;
            public readonly Transform NorthCorridorWing;
            public readonly Transform NorthConservatory;
            public readonly Transform UpperFloor;

            public ArchZones(Transform parent)
            {
                SouthGallery = CreateZone(parent, "01_Zone_SouthGallery");
                FoyerSELounge = CreateZone(parent, "02_Zone_FoyerSELounge");
                ArcadeWest = CreateZone(parent, "03_Zone_ArcadeWest");
                StairGreatRoom = CreateZone(parent, "04_Zone_StairGreatRoom");
                DiningKitchen = CreateZone(parent, "05_Zone_DiningKitchen");
                NorthCorridorWing = CreateZone(parent, "06_Zone_NorthCorridorWing");
                NorthConservatory = CreateZone(parent, "07_Zone_NorthConservatory");
                UpperFloor = CreateZone(parent, "08_Zone_UpperFloor");
            }

            static Transform CreateZone(Transform parent, string name)
            {
                var go = new GameObject(name);
                go.transform.SetParent(parent, false);
                return go.transform;
            }
        }

        static void HideVisualOnly(MeshRenderer mr)
        {
            if (!mr) return;
            if (mr.transform.childCount == 0 &&
                mr.GetComponent<Collider>() == null &&
                mr.GetComponent<Light>() == null)
            {
                mr.gameObject.SetActive(false);
            }
            else
            {
                mr.enabled = false;
                if (!PrefabUtility.IsPartOfPrefabInstance(mr))
                {
                    var mf = mr.GetComponent<MeshFilter>();
                    if (mf) mf.sharedMesh = null;
                }
            }
        }

        static bool InMansionFootprintXZ(Vector3 p)
            => p.x >= -34f && p.x <= 40f && p.z >= 84f && p.z <= 165f;

        static string GetHierarchyPath(Transform t)
        {
            var stack = new Stack<string>();
            while (t != null)
            {
                stack.Push(t.name);
                t = t.parent;
            }
            return string.Join("/", stack);
        }

        static Bounds ComputeHierarchyRenderBounds(GameObject go)
        {
            var mrs = go.GetComponentsInChildren<MeshRenderer>(includeInactive: true);
            Bounds b = default;
            bool has = false;
            foreach (var mr in mrs)
            {
                if (!mr || !mr.gameObject.activeInHierarchy) continue;
                if (!has) { b = mr.bounds; has = true; }
                else b.Encapsulate(mr.bounds);
            }
            if (!has) b = new Bounds(go.transform.position, Vector3.zero);
            return b;
        }

        static void CleanDefectiveAndMisplacedObjects(MaterialPalette pal, List<string> log)
        {
            var allTransforms = UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsSortMode.None);
            foreach (var tr in allTransforms)
            {
                if (!tr) continue;
                string n = tr.name;

                // 1) Stray rooftop seating group at (2, 140)
                if (n.StartsWith("Furnished seating group 6", StringComparison.OrdinalIgnoreCase))
                {
                    tr.gameObject.SetActive(false);
                    log.Add($"Disabled rooftop furniture: {GetHierarchyPath(tr)} @ {tr.position}");
                    continue;
                }

                // 2) Redundant SW seating group cluttering the corridor sightline
                if (n.StartsWith("Furnished seating group 2", StringComparison.OrdinalIgnoreCase))
                {
                    tr.gameObject.SetActive(false);
                    log.Add($"Disabled redundant SW corridor furniture: {GetHierarchyPath(tr)} @ {tr.position}");
                    continue;
                }
            }

            var allRenderers = UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None);
            foreach (var mr in allRenderers)
            {
                if (!mr) continue;
                string n = mr.name;
                var b = mr.bounds;
                Vector3 c = b.center;

                if (!InMansionFootprintXZ(c)) continue;

                // 3) Disable z-fighting ceiling cove emissive slits ("Warm cove seam", "Soft concealed warm light")
                if (n.IndexOf("Warm cove seam", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("Soft concealed warm light", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    HideVisualOnly(mr);
                    log.Add($"Hid emissive ceiling slit: {n} @ {c}");
                    continue;
                }

                // 4) Disable dashed z-fighting floor joint strips in upper spa bathroom
                if (n.IndexOf("Spa large-format floor joint", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    HideVisualOnly(mr);
                    log.Add($"Hid z-fighting spa floor joint: {n} @ {c}");
                    continue;
                }

                // 5) Misplaced kitchen upper cabinets sitting on 2nd floor rooms (e.g. 4813, 4815, 4816)
                if (n.IndexOf("SM_Kitchen_Top", StringComparison.OrdinalIgnoreCase) >= 0 && b.min.y > 4.5f)
                {
                    mr.gameObject.SetActive(false);
                    log.Add($"Disabled 2nd-floor kitchen cabinet: {n} @ {c}");
                    continue;
                }

                // 6) Subterranean palms/plants sitting under ground slab (y in [-4.0 .. -0.35] so club y~-7 is untouched)
                if ((n.IndexOf("SM_Veg_Plant", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     n.IndexOf("SM_Prop_PlantPot", StringComparison.OrdinalIgnoreCase) >= 0) &&
                    b.max.y < -0.15f && b.min.y > -4.5f)
                {
                    mr.gameObject.SetActive(false);
                    log.Add($"Disabled subterranean plant: {n} @ {c}");
                    continue;
                }

                // 7) Upstairs unpotted wall-clipping ivy & bushes inside mansion envelope
                if ((n.IndexOf("SM_Veg_Ivy", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     n.IndexOf("SM_Veg_Plant", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     n.IndexOf("SM_Veg_Bush", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     n.IndexOf("SM_Veg_Grass", StringComparison.OrdinalIgnoreCase) >= 0) &&
                    b.min.y > 4.5f &&
                    c.x >= -10f && c.x <= 20f && c.z >= 101f && c.z <= 138f)
                {
                    mr.gameObject.SetActive(false);
                    log.Add($"Disabled clipping upper vegetation: {n} @ {c}");
                    continue;
                }

                // 8) Lift slightly-sunken ground-floor PlantPot_01 instances whose bases dip below slab, OR disable indoor cypress/pot pairs in rooms & hallways
                bool inCourtyardOpening = b.min.y < 4.5f && c.z >= 119f && c.z <= 128f && (c.x <= -5.6f || c.x >= 17.6f);
                bool insideInteriorEnvelope = c.z >= 91.0f && c.z <= 156.0f && c.x >= -28.0f && c.x <= 36.0f && !inCourtyardOpening;

                if (n.IndexOf("SM_Structure_Pillar_01", StringComparison.OrdinalIgnoreCase) >= 0 &&
                    b.min.y > -0.5f && b.max.y < 5.5f &&
                    c.z >= 91.5f && c.z <= 156.0f && c.x >= -26.0f && c.x <= 32.0f)
                {
                    mr.gameObject.SetActive(false);
                    log.Add($"Disabled intrusive indoor classical pillar: {n} @ {c}");
                    continue;
                }

                if ((n.IndexOf("SM_Veg_Tree_Cypress", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     n.IndexOf("SM_Veg_Plant_Palm_02_b", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     n.IndexOf("SM_Structure_Base_03", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     n.IndexOf("SM_Prop_PlantPot_01", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     n.IndexOf("SM_Prop_PlantPot_02", StringComparison.OrdinalIgnoreCase) >= 0) &&
                    insideInteriorEnvelope)
                {
                    mr.gameObject.SetActive(false);
                    log.Add($"Disabled misplaced indoor plant/base: {n} @ {c}");
                    continue;
                }

                if (n.IndexOf("Kitchen range honed backsplash", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("Kitchen preparation honed backsplash", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    var mats = mr.sharedMaterials;
                    if (mats != null && mats.Length > 0)
                    {
                        var next = new Material[mats.Length];
                        for (int mi = 0; mi < mats.Length; mi++) next[mi] = pal.Travertine;
                        mr.sharedMaterials = next;
                        log.Add($"Restyled stark backsplash {n} -> Travertine @ {c}");
                    }
                }

                if (n.StartsWith("StaticMeshComponent0_4811", StringComparison.OrdinalIgnoreCase))
                {
                    mr.gameObject.SetActive(false);
                    log.Add($"Disabled isolated white upper kitchen box: {n} @ {c}");
                    continue;
                }

                if (n.IndexOf("SM_Kitchen_Top_3", StringComparison.OrdinalIgnoreCase) >= 0 &&
                    b.min.y > 1.8f && c.x > 16.0f && c.z >= 103.0f && c.z <= 120.0f)
                {
                    var mats = mr.sharedMaterials;
                    if (mats != null && mats.Length > 0)
                    {
                        var next = new Material[mats.Length];
                        for (int mi = 0; mi < mats.Length; mi++) next[mi] = pal.SatinCharcoal;
                        mr.sharedMaterials = next;
                        log.Add($"Restyled stark white kitchen upper unit {n} -> SatinCharcoal @ {c}");
                    }
                }

                if (n.IndexOf("StaticMeshComponent0_4274", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    var mats = mr.sharedMaterials;
                    if (mats != null && mats.Length > 0)
                    {
                        bool changed = false;
                        var next = new Material[mats.Length];
                        for (int mi = 0; mi < mats.Length; mi++)
                        {
                            string mn = mats[mi] ? mats[mi].name : "";
                            if (mn.IndexOf("MI_CeilingTile_Trim", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                next[mi] = pal.DarkOak;
                                changed = true;
                            }
                            else if (mn.IndexOf("MI_CeilingTile", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                next[mi] = pal.SatinCharcoal;
                                changed = true;
                            }
                            else
                            {
                                next[mi] = mats[mi];
                            }
                        }
                        if (changed)
                        {
                            mr.sharedMaterials = next;
                            log.Add($"Replaced spotted arcade ceiling tile material on {n}");
                        }
                    }
                }

                if (n.IndexOf("SM_Prop_PlantPot_01", StringComparison.OrdinalIgnoreCase) >= 0 &&
                    b.min.y < -0.05f && b.min.y > -0.75f && b.max.y > 0.4f)
                {
                    float liftY = GroundFloorY - b.min.y;
                    mr.transform.position += new Vector3(0f, liftY, 0f);
                    log.Add($"Raised sunken plant pot {n} by +{liftY:F2}m to floor");
                }
            }
        }

        static void RepositionGroundFurniture(List<string> log)
        {
            var roots = UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsSortMode.None)
                .Where(t => t && t.parent != null && t.parent.name.StartsWith("21 Room dressing", StringComparison.OrdinalIgnoreCase))
                .ToArray();

            foreach (var tr in roots)
            {
                if (!tr || !tr.gameObject.activeInHierarchy) continue;
                string n = tr.name;

                if (n.StartsWith("Furnished seating group 0", StringComparison.OrdinalIgnoreCase))
                {
                    Bounds b = ComputeHierarchyRenderBounds(tr.gameObject);
                    Vector3 delta = new Vector3(-4.2f - b.center.x, 0f, 92.6f - b.center.z);
                    tr.position += delta;
                    log.Add($"Centered South Parlor group 0 into {b.center + delta}");
                }
                else if (n.StartsWith("Furnished seating group 3", StringComparison.OrdinalIgnoreCase))
                {
                    // Square orientation cleanly to room walls and center inside SW Salon (-19.5..-11.0, 87.2..98.8)
                    tr.rotation = Quaternion.identity;
                    Bounds b = ComputeHierarchyRenderBounds(tr.gameObject);
                    Vector3 delta = new Vector3(-15.5f - b.center.x, 0f, 92.4f - b.center.z);
                    tr.position += delta;
                    log.Add($"Squared and centered SW Salon group 3 at {b.center + delta}");
                }
                else if (n.StartsWith("Furnished seating group 7", StringComparison.OrdinalIgnoreCase))
                {
                    // Tuck neatly into SW pocket of SE Lounge leaving x=20.4..23.5 N-S foyer promenade completely open
                    tr.rotation = Quaternion.Euler(0f, 90f, 0f);
                    Bounds b = ComputeHierarchyRenderBounds(tr.gameObject);
                    float targetX = 18.4f;
                    float targetZ = 98.2f;
                    Vector3 delta = new Vector3(targetX - b.center.x, 0f, targetZ - b.center.z);
                    tr.position += delta;
                    log.Add($"Tucked SE Lounge group 7 out of Foyer promenade -> ({targetX:F1}, {targetZ:F1})");
                }
            }
        }

        static void BuildArchitecturalPartitionsAndArches(ArchZones zones, MaterialPalette pal, List<string> log)
        {
            const float T = 0.20f;

            // --- SOUTH GALLERY & ENTRANCE WING ---
            // Encloses SW Salon and South Parlor while maintaining clean sightline into Morning Reception and Foyer
            BuildPartitionWall(
                zones.SouthGallery, "South_Corridor_Wall", alongX: true, fixedCoord: 98.8f,
                startCoord: -19.8f, endCoord: 16.5f, floorY: GroundFloorY, topY: GroundWallTopY, thickness: T, pal: pal,
                doors: new[] { (-16.4f, -14.1f, 2.95f), (-4.2f, -1.9f, 2.95f), (5.3f, 7.7f, 2.95f) });

            // Separates SW Sitting Salon from South Parlor with clear doorway aligned on Camera 03 West-Gallery axis
            BuildPartitionWall(
                zones.SouthGallery, "SW_Salon_Divider", alongX: false, fixedCoord: -11.0f,
                startCoord: 87.0f, endCoord: 98.8f, floorY: GroundFloorY, topY: GroundWallTopY, thickness: T, pal: pal,
                doors: (95.4f, 98.0f, 2.95f));

            // Separates Arcade Room (x < -19.8) from SW Lounge & South Gallery with generous cased archway
            BuildPartitionWall(
                zones.ArcadeWest, "SW_Arcade_West_Boundary", alongX: false, fixedCoord: -19.8f,
                startCoord: 87.0f, endCoord: 103.3f, floorY: GroundFloorY, topY: GroundWallTopY, thickness: T, pal: pal,
                doors: (95.0f, 98.4f, 2.95f));

            // Morning Reception / Foyer / SE Lounge portals
            NarrowExistingOpening(zones.SouthGallery, "Morning_West_Portal", alongX: false, fixedCoord: 2.2f, rawGapStart: 93.5f, rawGapEnd: 97.5f, desiredClearWidth: 2.3f, floorY: GroundFloorY, topY: GroundWallTopY, thickness: T, pal: pal);
            NarrowExistingOpening(zones.FoyerSELounge, "Foyer_North_Portal", alongX: true, fixedCoord: 95.8f, rawGapStart: 19.8f, rawGapEnd: 23.2f, desiredClearWidth: 2.4f, floorY: GroundFloorY, topY: GroundWallTopY, thickness: T, pal: pal);

            BuildPartitionWall(
                zones.FoyerSELounge, "SE_Lounge_North_Wall", alongX: true, fixedCoord: 103.3f,
                startCoord: 16.6f, endCoord: 24.3f, floorY: GroundFloorY, topY: GroundWallTopY, thickness: T, pal: pal,
                doors: (20.4f, 22.8f, 2.95f));

            // Preserves foyer_armoire clearance (14.8, 100.8) while framing Morning -> SE Lounge passage flush with masonry thickness
            BuildPartitionWall(
                zones.FoyerSELounge, "Morning_East_Portal", alongX: false, fixedCoord: 16.6f,
                startCoord: 97.1f, endCoord: 101.9f, floorY: GroundFloorY, topY: GroundWallTopY, thickness: 0.22f, pal: pal,
                doors: (99.4f, 101.7f, 2.95f));

            // South Corridor transverse rhythm arches
            BuildCorridorPortalArch(zones.SouthGallery, "South_Corridor_Arch_W", archSpansZ: true, archPosOnRun: -18.3f, wallMinCoord: 98.8f, wallMaxCoord: 103.0f, openingStart: 99.4f, openingEnd: 102.2f, floorY: GroundFloorY, topY: GroundWallTopY, archDepth: 0.36f, pal: pal);
            BuildCorridorPortalArch(zones.SouthGallery, "South_Corridor_Arch_C", archSpansZ: true, archPosOnRun: -7.5f, wallMinCoord: 98.8f, wallMaxCoord: 103.0f, openingStart: 99.4f, openingEnd: 102.2f, floorY: GroundFloorY, topY: GroundWallTopY, archDepth: 0.36f, pal: pal);
            BuildCorridorPortalArch(zones.SouthGallery, "South_Corridor_Arch_E", archSpansZ: true, archPosOnRun: 4.5f, wallMinCoord: 98.8f, wallMaxCoord: 103.0f, openingStart: 99.4f, openingEnd: 102.2f, floorY: GroundFloorY, topY: GroundWallTopY, archDepth: 0.36f, pal: pal);

            // --- CENTRAL STAIR HALL, GREAT ROOM & DINING / KITCHEN ---
            BuildPartitionWall(
                zones.StairGreatRoom, "Stair_Hall_South_Arch", alongX: true, fixedCoord: 103.3f,
                startCoord: 1.36f, endCoord: 9.11f, floorY: GroundFloorY, topY: GroundWallTopY, thickness: T, pal: pal,
                doors: (4.0f, 6.4f, 2.95f));

            NarrowExistingOpening(zones.StairGreatRoom, "Stair_West_South_Portal", alongX: false, fixedCoord: 1.32f, rawGapStart: 103.3f, rawGapEnd: 105.8f, desiredClearWidth: 2.1f, floorY: GroundFloorY, topY: GroundWallTopY, thickness: T, pal: pal);
            NarrowExistingOpening(zones.StairGreatRoom, "Stair_West_North_Portal", alongX: false, fixedCoord: 1.32f, rawGapStart: 111.3f, rawGapEnd: 114.0f, desiredClearWidth: 2.1f, floorY: GroundFloorY, topY: GroundWallTopY, thickness: T, pal: pal);

            BuildPartitionWall(
                zones.StairGreatRoom, "Grand_North_Stair_Gallery_Wall", alongX: true, fixedCoord: 115.4f,
                startCoord: 6.5f, endCoord: 24.3f, floorY: GroundFloorY, topY: GroundWallTopY, thickness: T, pal: pal,
                doors: new[] { (7.1f, 9.5f, 2.95f), (12.1f, 14.5f, 2.95f), (18.8f, 21.2f, 2.95f) });

            BuildPartitionWall(
                zones.DiningKitchen, "Dining_Kitchen_Separator", alongX: false, fixedCoord: 16.6f,
                startCoord: 115.4f, endCoord: 119.9f, floorY: GroundFloorY, topY: GroundWallTopY, thickness: T, pal: pal,
                doors: (116.5f, 118.8f, 2.95f));

            // Great Room cased portals (replaces raw 4m+ warehouse gaps with proportional 2.3-2.8m cased openings)
            NarrowExistingOpening(zones.StairGreatRoom, "GreatRoom_Library_South_Portal", alongX: false, fixedCoord: 6.5f, rawGapStart: 115.5f, rawGapEnd: 119.8f, desiredClearWidth: 2.3f, floorY: GroundFloorY, topY: GroundWallTopY, thickness: T, pal: pal);
            NarrowExistingOpening(zones.StairGreatRoom, "GreatRoom_Dining_Passage", alongX: false, fixedCoord: 6.5f, rawGapStart: 125.0f, rawGapEnd: 129.0f, desiredClearWidth: 2.3f, floorY: GroundFloorY, topY: GroundWallTopY, thickness: T, pal: pal);
            NarrowExistingOpening(zones.ArcadeWest, "GreatRoom_West_Arcade_Portal", alongX: false, fixedCoord: -5.5f, rawGapStart: 115.5f, rawGapEnd: 119.8f, desiredClearWidth: 2.3f, floorY: GroundFloorY, topY: GroundWallTopY, thickness: T, pal: pal);
            NarrowExistingOpening(zones.StairGreatRoom, "GreatRoom_West_North_Portal", alongX: false, fixedCoord: -5.5f, rawGapStart: 125.0f, rawGapEnd: 129.0f, desiredClearWidth: 2.3f, floorY: GroundFloorY, topY: GroundWallTopY, thickness: T, pal: pal);
            NarrowExistingOpening(zones.StairGreatRoom, "GreatRoom_South_W_Portal", alongX: true, fixedCoord: 114.0f, rawGapStart: -5.0f, rawGapEnd: -1.2f, desiredClearWidth: 2.2f, floorY: GroundFloorY, topY: GroundWallTopY, thickness: T, pal: pal);
            NarrowExistingOpening(zones.StairGreatRoom, "GreatRoom_South_E_Portal", alongX: true, fixedCoord: 114.0f, rawGapStart: 1.5f, rawGapEnd: 5.8f, desiredClearWidth: 2.2f, floorY: GroundFloorY, topY: GroundWallTopY, thickness: T, pal: pal);

            BuildPartitionWall(
                zones.StairGreatRoom, "GreatRoom_North_Wall", alongX: true, fixedCoord: 135.0f,
                startCoord: -5.4f, endCoord: 6.4f, floorY: GroundFloorY, topY: GroundWallTopY, thickness: T, pal: pal,
                doors: (-1.4f, 1.4f, 2.95f));

            NarrowExistingOpening(zones.DiningKitchen, "Dining_North_Wall_Portal", alongX: true, fixedCoord: 135.0f, rawGapStart: 10.5f, rawGapEnd: 16.0f, desiredClearWidth: 2.4f, floorY: GroundFloorY, topY: GroundWallTopY, thickness: T, pal: pal);
            NarrowExistingOpening(zones.DiningKitchen, "Spine_Dining_North_Portal", alongX: false, fixedCoord: 10.0f, rawGapStart: 125.6f, rawGapEnd: 129.4f, desiredClearWidth: 2.3f, floorY: GroundFloorY, topY: GroundWallTopY, thickness: T, pal: pal);

            // Narrow huge barren East Bedroom hall into a tailored sitting vestibule (x=24.5..29) + private sleeping sanctuary (x=29..37.6)
            BuildPartitionWall(
                zones.DiningKitchen, "East_Bedroom_Vestibule_Divider", alongX: false, fixedCoord: 29.0f,
                startCoord: 128.0f, endCoord: 135.8f, floorY: GroundFloorY, topY: GroundWallTopY, thickness: T, pal: pal,
                doors: (130.0f, 132.4f, 2.95f));

            // Central N-S Spine rhythm portal arches (between Spine walls x=6.5 and x=10.0)
            BuildCorridorPortalArch(zones.StairGreatRoom, "Central_Spine_Arch_S", archSpansZ: false, archPosOnRun: 121.5f, wallMinCoord: 6.5f, wallMaxCoord: 10.0f, openingStart: 7.1f, openingEnd: 9.4f, floorY: GroundFloorY, topY: GroundWallTopY, archDepth: 0.36f, pal: pal);
            BuildCorridorPortalArch(zones.StairGreatRoom, "Central_Spine_Arch_N", archSpansZ: false, archPosOnRun: 131.0f, wallMinCoord: 6.5f, wallMaxCoord: 10.0f, openingStart: 7.1f, openingEnd: 9.4f, floorY: GroundFloorY, topY: GroundWallTopY, archDepth: 0.36f, pal: pal);

            // --- NORTH CORRIDOR & NORTH EXTENSION ---
            BuildPartitionWall(
                zones.NorthCorridorWing, "North_Corridor_South_Wall_W", alongX: true, fixedCoord: 137.2f,
                startCoord: -9.7f, endCoord: 6.5f, floorY: GroundFloorY, topY: GroundWallTopY, thickness: T, pal: pal,
                doors: new[] { (-8.7f, -6.3f, 2.95f), (0.6f, 3.0f, 2.95f) });

            BuildPartitionWall(
                zones.NorthCorridorWing, "North_Corridor_South_Wall_E", alongX: true, fixedCoord: 137.2f,
                startCoord: 10.0f, endCoord: 16.6f, floorY: GroundFloorY, topY: GroundWallTopY, thickness: T, pal: pal,
                doors: (12.1f, 14.5f, 2.95f));

            BuildPartitionWall(
                zones.NorthCorridorWing, "North_Corridor_NE_Study_Divider", alongX: false, fixedCoord: 28.5f,
                startCoord: 135.8f, endCoord: 143.0f, floorY: GroundFloorY, topY: GroundWallTopY, thickness: T, pal: pal,
                doors: (137.3f, 140.0f, 2.95f));

            // Transverse gallery portal arches down the North Corridor (clearing Mansion west wing armoire @ (8.60, 140.30) + Dining doorway @ (12.1..14.5))
            BuildCorridorPortalArch(zones.NorthCorridorWing, "North_Corridor_Arch_W", archSpansZ: true, archPosOnRun: -3.6f, wallMinCoord: 137.2f, wallMaxCoord: 143.0f, openingStart: 137.45f, openingEnd: 140.25f, floorY: GroundFloorY, topY: GroundWallTopY, archDepth: 0.38f, pal: pal);
            BuildCorridorPortalArch(zones.NorthCorridorWing, "North_Corridor_Arch_C", archSpansZ: true, archPosOnRun: 11.1f, wallMinCoord: 137.2f, wallMaxCoord: 143.0f, openingStart: 137.35f, openingEnd: 140.65f, floorY: GroundFloorY, topY: GroundWallTopY, archDepth: 0.38f, pal: pal);
            BuildCorridorPortalArch(zones.NorthCorridorWing, "North_Corridor_Arch_E", archSpansZ: true, archPosOnRun: 19.8f, wallMinCoord: 135.8f, wallMaxCoord: 143.0f, openingStart: 137.35f, openingEnd: 140.15f, floorY: GroundFloorY, topY: GroundWallTopY, archDepth: 0.38f, pal: pal);

            // North Extension Garden Sitting Room & North Conservatory split
            BuildPartitionWall(
                zones.NorthConservatory, "North_Ext_Entrance_Portal", alongX: true, fixedCoord: 143.2f,
                startCoord: -9.9f, endCoord: 2.0f, floorY: GroundFloorY, topY: GroundWallTopY, thickness: T, pal: pal,
                doors: (-4.0f, -1.2f, 2.95f));

            BuildPartitionWall(
                zones.NorthConservatory, "North_Ext_Conservatory_Divider", alongX: true, fixedCoord: 152.0f,
                startCoord: -9.9f, endCoord: 5.5f, floorY: GroundFloorY, topY: GroundWallTopY, thickness: T, pal: pal,
                doors: (-4.2f, -0.8f, 2.95f));

            log.Add("Constructed ground-floor partition walls, cased portals, and transverse corridor arches");
        }

        static void BuildAllCeilings(ArchZones zones, MaterialPalette pal)
        {
            // --- GROUND FLOOR FULL-SPAN COFFERED CEILINGS (excluding Stairwell x=8.8..18.5,z=103..112.4 and West/East Courtyards) ---
            BuildCofferedCeiling(zones.SouthGallery, "Ceil_GF_SW_Salon", -19.8f, -11.0f, 87.2f, 98.8f, GroundCeilingY, pal, withCofferRim: true, addWarmBounce: true, bounceIntensity: 8.2f);
            BuildCofferedCeiling(zones.SouthGallery, "Ceil_GF_South_Parlor", -11.0f, 1.8f, 87.2f, 98.8f, GroundCeilingY, pal, withCofferRim: true, addWarmBounce: true, bounceIntensity: 8.0f);
            BuildCofferedCeiling(zones.SouthGallery, "Ceil_GF_Morning_Reception", 1.8f, 16.5f, 87.2f, 98.8f, GroundCeilingY, pal, withCofferRim: true, addWarmBounce: true, bounceIntensity: 7.4f);
            BuildCofferedCeiling(zones.FoyerSELounge, "Ceil_GF_Foyer_Entry", 16.6f, 24.3f, 87.2f, 95.8f, GroundCeilingY, pal, withCofferRim: true, addWarmBounce: true, bounceIntensity: 6.8f);
            BuildCofferedCeiling(zones.FoyerSELounge, "Ceil_GF_SE_Lounge", 16.6f, 24.3f, 95.8f, 103.3f, GroundCeilingY, pal, withCofferRim: true, addWarmBounce: true, bounceIntensity: 6.6f);
            BuildCofferedCeiling(zones.FoyerSELounge, "Ceil_GF_SE_Study", 24.3f, 33.8f, 87.2f, 94.2f, GroundCeilingY, pal, withCofferRim: true, addWarmBounce: true, bounceIntensity: 7.8f);
            BuildCofferedCeiling(zones.FoyerSELounge, "Ceil_GF_SE_Breakfast", 24.3f, 33.8f, 94.2f, 103.3f, GroundCeilingY, pal, withCofferRim: true, addWarmBounce: true, bounceIntensity: 7.8f);

            BuildCofferedCeiling(zones.SouthGallery, "Ceil_GF_South_Gallery_W", -19.8f, -5.5f, 98.8f, 103.3f, GroundCeilingY, pal, withCofferRim: false, addWarmBounce: true, bounceIntensity: 7.0f);
            BuildCofferedCeiling(zones.SouthGallery, "Ceil_GF_South_Gallery_C", -5.5f, 5.5f, 98.8f, 103.3f, GroundCeilingY, pal, withCofferRim: false, addWarmBounce: true, bounceIntensity: 7.0f);
            BuildCofferedCeiling(zones.SouthGallery, "Ceil_GF_South_Gallery_E", 5.5f, 16.6f, 98.8f, 103.3f, GroundCeilingY, pal, withCofferRim: false, addWarmBounce: true, bounceIntensity: 7.0f);

            BuildCofferedCeiling(zones.ArcadeWest, "Ceil_GF_SW_Corner", -29.0f, -19.8f, 87.2f, 103.3f, GroundCeilingY, pal, withCofferRim: true, addWarmBounce: true, bounceIntensity: 8.4f);
            BuildCofferedCeiling(zones.ArcadeWest, "Ceil_GF_Arcade_West", -29.0f, -19.8f, 103.3f, 119.0f, GroundCeilingY, pal, withCofferRim: true, addWarmBounce: true, bounceIntensity: 9.2f);
            BuildCofferedCeiling(zones.ArcadeWest, "Ceil_GF_Arcade_East", -19.8f, -5.5f, 103.3f, 119.0f, GroundCeilingY, pal, withCofferRim: true, addWarmBounce: true, bounceIntensity: 8.6f);
            BuildCofferedCeiling(zones.StairGreatRoom, "Ceil_GF_Central_Foyer", -5.5f, 1.32f, 103.3f, 115.4f, GroundCeilingY, pal, withCofferRim: true, addWarmBounce: true, bounceIntensity: 7.6f);
            BuildCofferedCeiling(zones.StairGreatRoom, "Ceil_GF_Lower_Stair_W", 1.32f, 8.8f, 103.3f, 115.4f, GroundCeilingY, pal, withCofferRim: true, addWarmBounce: true, bounceIntensity: 7.4f);

            // Kitchen ceiling carefully skirts Stairwell cutout (ends x=18.5, z=112.4) & East Courtyard (z>119)
            BuildCofferedCeiling(zones.DiningKitchen, "Ceil_GF_Kitchen_Main", 18.8f, 33.8f, 103.3f, 119.0f, GroundCeilingY, pal, withCofferRim: true, addWarmBounce: true, bounceIntensity: 8.6f);
            BuildCofferedCeiling(zones.DiningKitchen, "Ceil_GF_Kitchen_WestEdge", 16.6f, 18.8f, 112.4f, 119.0f, GroundCeilingY, pal, withCofferRim: false, addWarmBounce: false);

            BuildCofferedCeiling(zones.StairGreatRoom, "Ceil_GF_GreatRoom", -5.5f, 6.5f, 115.4f, 137.2f, GroundCeilingY, pal, withCofferRim: true, addWarmBounce: true, bounceIntensity: 8.2f);
            BuildCofferedCeiling(zones.StairGreatRoom, "Ceil_GF_Spine", 6.5f, 10.0f, 115.4f, 137.2f, GroundCeilingY, pal, withCofferRim: false, addWarmBounce: false);
            BuildCofferedCeiling(zones.DiningKitchen, "Ceil_GF_Dining", 10.0f, 16.6f, 115.4f, 137.2f, GroundCeilingY, pal, withCofferRim: true, addWarmBounce: true, bounceIntensity: 7.8f);

            // North wings (safely N of West Loggia z=119..128 & East Courtyard z=119..128)
            BuildCofferedCeiling(zones.ArcadeWest, "Ceil_GF_WestWing_South", -23.5f, -5.5f, 128.0f, 137.2f, GroundCeilingY, pal, withCofferRim: true, addWarmBounce: true, bounceIntensity: 8.4f);
            BuildCofferedCeiling(zones.DiningKitchen, "Ceil_GF_EastWing_Vestibule", 17.5f, 24.5f, 128.0f, 135.8f, GroundCeilingY, pal, withCofferRim: true, addWarmBounce: true, bounceIntensity: 8.0f);
            BuildCofferedCeiling(zones.DiningKitchen, "Ceil_GF_East_Bedroom", 24.5f, 37.6f, 128.0f, 135.8f, GroundCeilingY, pal, withCofferRim: true, addWarmBounce: true, bounceIntensity: 9.6f);

            BuildCofferedCeiling(zones.NorthCorridorWing, "Ceil_GF_North_Corridor_W", -14.0f, 6.5f, 137.2f, 143.2f, GroundCeilingY, pal, withCofferRim: false, addWarmBounce: true, bounceIntensity: 7.4f);
            BuildCofferedCeiling(zones.NorthCorridorWing, "Ceil_GF_North_Corridor_C", 6.5f, 28.5f, 135.8f, 143.2f, GroundCeilingY, pal, withCofferRim: false, addWarmBounce: true, bounceIntensity: 7.6f);
            BuildCofferedCeiling(zones.NorthCorridorWing, "Ceil_GF_North_Corridor_NE", 28.5f, 37.6f, 135.8f, 143.2f, GroundCeilingY, pal, withCofferRim: true, addWarmBounce: true, bounceIntensity: 7.6f);

            BuildCofferedCeiling(zones.NorthConservatory, "Ceil_GF_North_Sitting", -9.9f, 5.5f, 143.2f, 152.0f, GroundCeilingY, pal, withCofferRim: true, addWarmBounce: true, bounceIntensity: 8.8f);
            BuildCofferedCeiling(zones.NorthConservatory, "Ceil_GF_North_Conservatory", -9.9f, 5.5f, 152.0f, 161.2f, GroundCeilingY, pal, withCofferRim: true, addWarmBounce: true, bounceIntensity: 9.0f);

            // --- UPPER FLOOR COFFERED CEILINGS (y = 9.48 bottom -> flush with existing 9.48..9.84 upper walls) ---
            BuildCofferedCeiling(zones.UpperFloor, "Ceil_UF_South_West_Suite", -6.6f, 1.8f, 103.3f, 117.0f, UpperCeilingY, pal, withCofferRim: true, addWarmBounce: true, bounceIntensity: 8.6f);
            BuildCofferedCeiling(zones.UpperFloor, "Ceil_UF_Upper_Library", 1.8f, 9.3f, 103.3f, 115.5f, UpperCeilingY, pal, withCofferRim: true, addWarmBounce: true, bounceIntensity: 8.6f);
            BuildCofferedCeiling(zones.UpperFloor, "Ceil_UF_North_Stair_Landing", 9.3f, 17.5f, 111.4f, 119.5f, UpperCeilingY, pal, withCofferRim: false, addWarmBounce: true, bounceIntensity: 7.2f);
            BuildCofferedCeiling(zones.UpperFloor, "Ceil_UF_Master_West_WalkIn", -6.6f, 4.5f, 117.0f, 127.8f, UpperCeilingY, pal, withCofferRim: true, addWarmBounce: true, bounceIntensity: 8.6f);
            BuildCofferedCeiling(zones.UpperFloor, "Ceil_UF_Center_Hall", 4.5f, 11.5f, 115.5f, 127.8f, UpperCeilingY, pal, withCofferRim: false, addWarmBounce: true, bounceIntensity: 6.8f);
            BuildCofferedCeiling(zones.UpperFloor, "Ceil_UF_Spa_Bath", 11.5f, 17.5f, 119.5f, 127.8f, UpperCeilingY, pal, withCofferRim: true, addWarmBounce: true, bounceIntensity: 8.6f);
            BuildCofferedCeiling(zones.UpperFloor, "Ceil_UF_North_Gallery", -6.6f, 17.5f, 127.8f, 136.2f, UpperCeilingY, pal, withCofferRim: true, addWarmBounce: true, bounceIntensity: 8.4f);
        }

        static void UpgradeHeroFixtures(Transform root, MaterialPalette pal, List<string> log)
        {
            var mrs = UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None);

            // 1) Replace boxy SM_Prop_Bath_01 + crude stick faucets visually while keeping original colliders active
            Bounds tubBounds = default;
            bool foundTub = false;
            foreach (var mr in mrs)
            {
                if (!mr || !mr.gameObject.activeInHierarchy) continue;
                string n = mr.name;
                if (n.IndexOf("SM_Prop_Bath_01", StringComparison.OrdinalIgnoreCase) >= 0 && InMansionFootprintXZ(mr.bounds.center))
                {
                    tubBounds = mr.bounds;
                    foundTub = true;
                    HideVisualOnly(mr);
                    log.Add($"Hid boxy bathtub visual {n} @ {tubBounds.center}, size={tubBounds.size}");
                }
                else if ((n.StartsWith("StaticMeshComponent0_5321", StringComparison.OrdinalIgnoreCase) ||
                          n.StartsWith("StaticMeshComponent0_5322", StringComparison.OrdinalIgnoreCase) ||
                          n.StartsWith("StaticMeshComponent0_5328", StringComparison.OrdinalIgnoreCase)) &&
                         mr.bounds.min.y > 4.5f && InMansionFootprintXZ(mr.bounds.center))
                {
                    HideVisualOnly(mr);
                    log.Add($"Hid crude bath fixture stick {n} @ {mr.bounds.center}");
                }
            }
            if (foundTub)
            {
                BuildSculptedSoakingTub(root, tubBounds, pal);
                BuildSpaFeatureWall(root, pal);
                log.Add("Constructed sculpted travertine & ceramic soaking tub, bronze floor filler, and fluted oak spa backdrop");
            }

            // Headboard millwork feature wall for the East Bedroom sanctuary
            BuildBedHeadboardPanel(root, "East_Bedroom_Headboard_Millwork", new Vector3(37.45f, GroundFloorY, 130.86f), normalDirX: -1f, spanZ: 3.10f, pal);

            // Architectural fluted oak, travertine & warm sconce bays clearly proud of Panel_OakStile (98.685f) with zero z-fighting
            BuildArchitecturalWallBay(root, "Morning_Reception_Feature_Bay", new Vector3(12.1f, GroundFloorY, 98.60f), Vector3.back, span: 3.2f, floorY: GroundFloorY, topY: GroundWallTopY, pal: pal);
            BuildArchitecturalWallBay(root, "South_Parlor_Feature_Bay", new Vector3(-7.6f, GroundFloorY, 98.60f), Vector3.back, span: 3.2f, floorY: GroundFloorY, topY: GroundWallTopY, pal: pal);
            log.Add("Added smoked-oak headboard console in East Bedroom and fluted oak/travertine bays in Morning Reception & South Parlor");

            // 2) Add tailored fluted oak + travertine waterfall joinery around existing Kitchen Island carcass
            foreach (var mr in mrs)
            {
                if (!mr || !mr.gameObject.activeInHierarchy) continue;
                if (mr.name.IndexOf("SM_Kitchen_Island_01", StringComparison.OrdinalIgnoreCase) >= 0 && InMansionFootprintXZ(mr.bounds.center))
                {
                    var ib = mr.bounds;
                    // Inset core bounds slightly below overhanging countertop/faucet (height ~ 0.90m, core width ~ 1.15m)
                    var core = new Bounds(
                        new Vector3(ib.center.x, ib.min.y + 0.45f, ib.center.z),
                        new Vector3(Mathf.Clamp(ib.size.x * 0.62f, 0.95f, 1.32f), 0.90f, Mathf.Max(1.6f, ib.size.z - 0.16f)));
                    BuildKitchenIslandJoinery(root, core, pal);
                    log.Add($"Added tailored fluted smoked-oak & travertine waterfall island joinery around {mr.name} @ {ib.center}");
                    break;
                }
            }
        }

        static void RefineExistingAndAddBalancedLighting(Transform root, Transform refinedRoot, List<string> log)
        {
            var lights = UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None);
            var keptKeys = new List<(LightType type, Vector3 pos)>();
            int deduped = 0;
            int consolidated = 0;
            int tightened = 0;

            foreach (var l in lights)
            {
                if (!l || !l.gameObject.activeInHierarchy || l.type == LightType.Directional) continue;
                if (refinedRoot != null && l.transform.IsChildOf(refinedRoot)) continue;

                Vector3 p = l.transform.position;
                if (!InMansionFootprintXZ(p) || p.y > 10.6f) continue;

                // Seal subterranean Club/basement lights cleanly below the y=0 Mansion floor slab so zero magenta/violet/cold light bleeds upstairs
                if (p.y < -0.25f)
                {
                    float maxSubRange = Mathf.Clamp(-0.22f - p.y, 0.30f, 5.5f);
                    if (l.range > maxSubRange)
                    {
                        l.range = maxSubRange;
                        tightened++;
                    }
                    if (p.y > -0.90f && l.type == LightType.Point && l.intensity > 1.6f)
                    {
                        l.intensity = 1.6f;
                        tightened++;
                    }
                    continue;
                }

                string ln = l.name;

                // Disable redundant ambient filler bulbs and harsh stacked pendant/spotlight glare inside Mansion
                bool isRedundantFiller =
                    ln.IndexOf("Soft indirect room fill", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    ln.IndexOf("Concealed ceiling bounce", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    ln.IndexOf("Interior downward light", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    ln.IndexOf("opal pendant illumination", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    ln.IndexOf("Pendant warm pool", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    ln.IndexOf("pendant soft bounce", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    ln.IndexOf("Home gym strip light", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    ln.IndexOf("West wing hall lamp", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    ln.IndexOf("West corridor light", StringComparison.OrdinalIgnoreCase) >= 0;

                if (isRedundantFiller)
                {
                    l.enabled = false;
                    consolidated++;
                    continue;
                }

                // Deduplicate crowded legacy lights within 0.55m
                bool duplicate = false;
                foreach (var k in keptKeys)
                {
                    if (k.type == l.type && Vector3.SqrMagnitude(k.pos - p) < 0.3025f)
                    {
                        duplicate = true;
                        break;
                    }
                }
                if (duplicate)
                {
                    l.enabled = false;
                    deduped++;
                    continue;
                }
                keptKeys.Add((l.type, p));

                // Never waste mobile/shader budget or shadow casters on small interior practicals
                l.shadows = LightShadows.None;

                bool isNeon = p.x < -10f && p.z >= 102f && p.z <= 122f &&
                              (l.color.b > l.color.r * 1.15f || (l.color.r > 0.75f && l.color.g < 0.45f && l.color.b > 0.75f));
                bool isUnderCabKitchen = ln.IndexOf("under-cabinet", StringComparison.OrdinalIgnoreCase) >= 0;
                bool isAccent = ln.IndexOf("Picture", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                ln.IndexOf("Wardrobe", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                ln.IndexOf("facade", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                ln.IndexOf("Cypress", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                ln.IndexOf("bollard", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                ln.IndexOf("Club light", StringComparison.OrdinalIgnoreCase) >= 0;
                bool isPendantOrTable = ln.IndexOf("pendant", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                        ln.IndexOf("pool", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                        ln.IndexOf("table", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                        ln.IndexOf("lamp", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                        ln.IndexOf("reading", StringComparison.OrdinalIgnoreCase) >= 0;

                if (isNeon)
                {
                    l.intensity = 1.1f;
                    l.color = Color.Lerp(l.color, new Color(0.76f, 0.84f, 0.98f), 0.45f);
                    l.range = Mathf.Clamp(l.range, 3.8f, 4.6f);
                    tightened++;
                }
                else if (isUnderCabKitchen)
                {
                    l.intensity = 2.4f;
                    l.color = new Color(1.0f, 0.90f, 0.76f);
                    l.range = Mathf.Clamp(l.range, 5.2f, 6.5f);
                    tightened++;
                }
                else if (isAccent)
                {
                    // Shrink giant 13.5m picture/facade spots down to crisp local accents so they stop stealing neighbor room URP light slots or flaring arches
                    float maxAccent = ln.IndexOf("Wardrobe", StringComparison.OrdinalIgnoreCase) >= 0 ? 1.05f : 1.25f;
                    l.intensity = Mathf.Clamp(l.intensity, 0.85f, maxAccent);
                    l.range = Mathf.Clamp(l.range, 2.6f, 3.3f);
                    if (l.type == LightType.Spot)
                    {
                        l.spotAngle = Mathf.Clamp(l.spotAngle, 38f, 52f);
                        l.innerSpotAngle = l.spotAngle * 0.45f;
                    }
                    tightened++;
                }
                else if (isPendantOrTable)
                {
                    // Gentle tabletop/lamp practical pool so tables and walls near lamps never blow out white glares
                    float maxPractical = (p.y >= 1.15f && p.y <= 1.95f && l.type == LightType.Point) ? 0.24f : 0.90f;
                    l.intensity = Mathf.Clamp(l.intensity * 0.30f, 0.20f, maxPractical);
                    l.range = Mathf.Clamp(l.range, 2.6f, 4.2f);
                    if (l.type == LightType.Spot)
                    {
                        l.spotAngle = Mathf.Max(l.spotAngle, 118f);
                        l.innerSpotAngle = l.spotAngle * 0.45f;
                    }
                    tightened++;
                }
                else
                {
                    l.intensity = Mathf.Clamp(l.intensity, 1.0f, 1.65f);
                    l.range = Mathf.Clamp(l.range, 4.5f, 6.0f);
                    tightened++;
                }

                // Convert ceiling-hugging existing Point lights into downward wide SpotLights so chandeliers never paint white circles on the ceiling
                if (l.type == LightType.Point && ((p.y >= 3.70f && p.y <= 4.65f) || p.y >= 8.60f))
                {
                    l.type = LightType.Spot;
                    l.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
                    l.spotAngle = 136f;
                    l.innerSpotAngle = 52f;
                    l.intensity = Mathf.Min(l.intensity, 1.35f);
                }
                else if (l.type == LightType.Point && ((p.y >= 3.15f && p.y < 3.70f) || (p.y >= 8.20f && p.y < 8.60f)))
                {
                    l.intensity = Mathf.Min(l.intensity, 0.55f);
                }
                if (p.x >= 11.5f && p.x <= 18.0f && p.y >= 5.0f && p.z >= 118.0f && p.z <= 128.0f)
                {
                    l.intensity = Mathf.Min(l.intensity, 0.85f);
                }
            }
            log.Add($"Existing Mansion lights consolidated: disabled={consolidated}, deduped={deduped}, tightened={tightened}");

            // Curated, clean warm architectural DOWN-WASH spotlights (y~4.32m ground / y~9.12m upper) eliminate ceiling glare circles while bathing rooms evenly
            Color warmAlabaster = new Color(1.0f, 0.90f, 0.76f);

            // Stairwell warm vertical wash (lower + upper)
            AddDownSpotLight(root, "Stairwell_Lower_Wash", new Vector3(13.3f, 4.35f, 108.0f), warmAlabaster, 8.5f, 12.5f, outerAngle: 142f, innerAngle: 48f);
            AddDownSpotLight(root, "Stairwell_Upper_Wash", new Vector3(13.3f, 9.15f, 108.0f), warmAlabaster, 9.5f, 13.0f, outerAngle: 142f, innerAngle: 48f);
            AddPointLight(root, "Stairwell_AmbientGlow", new Vector3(13.3f, 5.20f, 108.0f), warmAlabaster, 1.05f, 10.0f);

            // Reception & South Parlor corner warmth
            AddDownSpotLight(root, "Morning_Reception_WarmWash", new Vector3(10.5f, 4.35f, 92.8f), warmAlabaster, 6.2f, 10.5f, outerAngle: 142f, innerAngle: 48f);
            AddDownSpotLight(root, "South_Parlor_WarmWash", new Vector3(-4.5f, 4.35f, 92.8f), warmAlabaster, 6.2f, 10.5f, outerAngle: 142f, innerAngle: 48f);

            // North Corridor clean downward washes along center axis (zero circular glare on transoms/ceilings)
            AddDownSpotLight(root, "NorthCorridor_Wash_W", new Vector3(-8.5f, 4.35f, 140.1f), warmAlabaster, 6.2f, 10.5f, outerAngle: 142f, innerAngle: 48f);
            AddDownSpotLight(root, "NorthCorridor_Wash_C", new Vector3(14.0f, 4.35f, 140.1f), warmAlabaster, 6.0f, 10.5f, outerAngle: 142f, innerAngle: 48f);
            AddDownSpotLight(root, "NorthCorridor_Wash_E", new Vector3(22.0f, 4.35f, 140.1f), warmAlabaster, 4.8f, 9.5f, outerAngle: 118f, innerAngle: 42f);

            // Arcade Room atmospheric readability (downward pools beneath low 3.4m ceiling so inner ceiling stays matte dark)
            AddDownSpotLight(root, "Arcade_West_WarmFill", new Vector3(-24.2f, 3.18f, 112.0f), warmAlabaster, 5.2f, 9.5f, outerAngle: 138f, innerAngle: 45f);
            AddDownSpotLight(root, "Arcade_PoolTable_WarmBounce", new Vector3(-15.5f, 4.25f, 112.5f), warmAlabaster, 6.4f, 10.0f, outerAngle: 138f, innerAngle: 45f);
            AddDownSpotLight(root, "Arcade_CoolRimFill", new Vector3(-21.5f, 3.18f, 104.5f), new Color(0.86f, 0.91f, 1.0f), 2.8f, 8.0f, outerAngle: 132f, innerAngle: 45f);

            // Great Room South/North bays, Dining North bay, Kitchen West & East counters
            AddDownSpotLight(root, "GreatRoom_Library_Wash_S", new Vector3(1.0f, 4.35f, 120.0f), warmAlabaster, 7.2f, 11.5f, outerAngle: 146f, innerAngle: 52f);
            AddDownSpotLight(root, "GreatRoom_North_Wash", new Vector3(0.5f, 4.35f, 131.5f), warmAlabaster, 6.2f, 11.0f, outerAngle: 142f, innerAngle: 48f);
            AddDownSpotLight(root, "Dining_North_Wash", new Vector3(13.3f, 4.35f, 129.0f), warmAlabaster, 6.8f, 10.5f, outerAngle: 142f, innerAngle: 48f);
            AddDownSpotLight(root, "Kitchen_WestCounter_Wash", new Vector3(22.5f, 4.35f, 110.5f), warmAlabaster, 7.6f, 11.0f, outerAngle: 144f, innerAngle: 50f);
            AddDownSpotLight(root, "Kitchen_EastCounter_Wash_S", new Vector3(30.4f, 4.30f, 106.5f), warmAlabaster, 7.8f, 10.5f, outerAngle: 138f, innerAngle: 46f);
            AddDownSpotLight(root, "Kitchen_EastCounter_Wash_N", new Vector3(30.4f, 4.30f, 114.2f), warmAlabaster, 7.8f, 10.5f, outerAngle: 138f, innerAngle: 46f);

            // Ground Wing Bedrooms (NW Bedroom suite & East Bedroom dressing vestibule + bed alcove)
            AddDownSpotLight(root, "NWBedroom_Alcove_Wash_E", new Vector3(-18.5f, 4.35f, 133.5f), warmAlabaster, 7.8f, 11.0f, outerAngle: 144f, innerAngle: 50f);
            AddDownSpotLight(root, "NWBedroom_Bed_Wash_W", new Vector3(-21.8f, 4.35f, 130.5f), warmAlabaster, 7.8f, 11.0f, outerAngle: 144f, innerAngle: 50f);
            AddDownSpotLight(root, "EastBedroom_Vestibule_Wash", new Vector3(26.6f, 4.35f, 132.2f), warmAlabaster, 7.4f, 10.5f, outerAngle: 142f, innerAngle: 48f);
            AddDownSpotLight(root, "EastBedroom_Bed_WarmWash", new Vector3(34.2f, 4.35f, 130.9f), warmAlabaster, 7.4f, 10.5f, outerAngle: 142f, innerAngle: 48f);

            // Upper Floor Dress Alcove, gentle Closet facing, SW Suite, North Gallery & Spa Tub
            AddDownSpotLight(root, "Upper_WalkIn_Wardrobe_N", new Vector3(-2.2f, 9.15f, 120.2f), warmAlabaster, 7.8f, 10.5f, outerAngle: 144f, innerAngle: 50f);
            AddPointLight(root, "Upper_Master_Closet_Fill", new Vector3(2.9f, 7.85f, 122.8f), warmAlabaster, 0.90f, 8.2f);
            AddDownSpotLight(root, "Upper_SW_Suite_WarmWash", new Vector3(-2.8f, 9.15f, 108.5f), warmAlabaster, 7.8f, 10.5f, outerAngle: 144f, innerAngle: 50f);
            AddDownSpotLight(root, "Upper_Library_Desk_WarmFill", new Vector3(5.8f, 9.15f, 107.6f), warmAlabaster, 7.6f, 10.5f, outerAngle: 144f, innerAngle: 50f);
            AddDownSpotLight(root, "Upper_NorthGallery_Wash_W", new Vector3(-1.5f, 9.15f, 131.8f), warmAlabaster, 7.6f, 10.5f, outerAngle: 144f, innerAngle: 50f);
            AddDownSpotLight(root, "Upper_NorthGallery_Wash_E", new Vector3(12.0f, 9.15f, 131.8f), warmAlabaster, 7.6f, 10.5f, outerAngle: 144f, innerAngle: 50f);
            AddDownSpotLight(root, "Upper_Spa_Tub_Highlight", new Vector3(15.2f, 8.20f, 123.5f), warmAlabaster, 0.95f, 5.6f, outerAngle: 76f, innerAngle: 40f);
            AddPointLight(root, "Upper_Spa_SoftAmbient", new Vector3(14.5f, 7.20f, 123.5f), warmAlabaster, 0.95f, 7.5f);

            // Subtle South Courtyard / Facade architectural uplift washes pulled out to z=81.5m so stucco wall never shows a round orb
            AddPointLight(root, "Exterior_Facade_Wash_W", new Vector3(-10.0f, 2.6f, 81.5f), warmAlabaster, 2.2f, 12.5f);
            AddPointLight(root, "Exterior_Facade_Wash_C", new Vector3(6.0f, 2.6f, 81.5f), warmAlabaster, 2.2f, 12.5f);
            AddPointLight(root, "Exterior_Facade_Wash_E", new Vector3(22.0f, 2.6f, 81.5f), warmAlabaster, 2.2f, 12.5f);
            AddPointLight(root, "Exterior_Entry_Porch_Warmth", new Vector3(19.8f, 3.2f, 83.2f), warmAlabaster, 1.5f, 9.5f);
        }

        static void RefineOverbrightSurfaceMaterials(MaterialPalette pal, List<string> log)
        {
            int tuned = 0;
            var seen = new HashSet<Material>();
            var mrs = UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None);
            foreach (var mr in mrs)
            {
                if (!mr || !InMansionFootprintXZ(mr.bounds.center)) continue;
                var mats = mr.sharedMaterials;
                if (mats == null) continue;
                foreach (var m in mats)
                {
                    if (!m || !seen.Add(m)) continue;
                    string mn = m.name;

                    bool isBrightStone =
                        mn.IndexOf("Honed ivory stone - Flint Porcelain001", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        mn.IndexOf("Honed warm limestone - Flint Porcelain001", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        mn.IndexOf("Warm honed spa stone - Flint Porcelain001", StringComparison.OrdinalIgnoreCase) >= 0;

                    if (isBrightStone)
                    {
                        Color col = mn.IndexOf("spa stone", StringComparison.OrdinalIgnoreCase) >= 0
                            ? new Color(0.64f, 0.60f, 0.54f)
                            : new Color(0.62f, 0.58f, 0.52f);
                        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", col);
                        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.22f);
                        if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", Color.black);
                        m.DisableKeyword("_EMISSION");
                        EditorUtility.SetDirty(m);
                        tuned++;
                    }
                    else if (mn.IndexOf("MI_OldBrick", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", Color.black);
                        if (m.HasProperty("_EmissionMap")) m.SetTexture("_EmissionMap", null);
                        m.DisableKeyword("_EMISSION");
                        EditorUtility.SetDirty(m);
                        tuned++;
                    }
                    else if ((mn.IndexOf("TV", StringComparison.OrdinalIgnoreCase) >= 0 ||
                              mn.IndexOf("Screen", StringComparison.OrdinalIgnoreCase) >= 0 ||
                              mn.IndexOf("Display", StringComparison.OrdinalIgnoreCase) >= 0 ||
                              mn.IndexOf("Television", StringComparison.OrdinalIgnoreCase) >= 0) &&
                             mn.IndexOf("Diffuser", StringComparison.OrdinalIgnoreCase) < 0 &&
                             !m.IsKeywordEnabled("_EMISSION") && m.HasProperty("_Smoothness"))
                    {
                        m.SetFloat("_Smoothness", Mathf.Min(m.GetFloat("_Smoothness"), 0.14f));
                        EditorUtility.SetDirty(m);
                        tuned++;
                    }
                }
            }
            if (pal.Travertine && pal.Travertine.HasProperty("_Smoothness"))
            {
                pal.Travertine.SetFloat("_Smoothness", Mathf.Min(pal.Travertine.GetFloat("_Smoothness"), 0.24f));
                EditorUtility.SetDirty(pal.Travertine);
            }
            log.Add($"Toned down overbright/emissive stone & brick surface materials ({tuned} materials updated)");
        }

        static void BuildAndBakeReflectionProbes(Transform root)
        {
            void AddBakedProbe(string name, Vector3 center, Vector3 size)
            {
                var go = new GameObject(name);
                go.transform.SetParent(root, false);
                go.transform.position = center;

                var p = go.AddComponent<ReflectionProbe>();
                p.mode = ReflectionProbeMode.Baked;
                p.refreshMode = ReflectionProbeRefreshMode.OnAwake;
                p.timeSlicingMode = ReflectionProbeTimeSlicingMode.NoTimeSlicing;
                p.size = size;
                p.boxProjection = true;
                p.resolution = 256;
                p.hdr = true;
                p.intensity = 0.55f;
                p.importance = 2;
                p.farClipPlane = 65f;

                string exrPath = $"{ProbeAssetDir}/{name}.exr";
                try
                {
                    if (Lightmapping.BakeReflectionProbe(p, exrPath))
                    {
                        AssetDatabase.ImportAsset(exrPath, ImportAssetOptions.ForceUpdate);
                        var ti = AssetImporter.GetAtPath(exrPath) as TextureImporter;
                        if (ti != null && ti.textureShape != TextureImporterShape.TextureCube)
                        {
                            ti.textureShape = TextureImporterShape.TextureCube;
                            ti.SaveAndReimport();
                        }
                        var cube = AssetDatabase.LoadAssetAtPath<Texture>(exrPath);
                        if (cube is Cubemap)
                        {
                            p.mode = ReflectionProbeMode.Custom;
                            p.customBakedTexture = cube;
                        }
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[DetroitMansionRefinement] BakeReflectionProbe warning for {name}: {ex.Message}");
                }
            }

            AddBakedProbe("Refined_Probe_Ground_South", new Vector3(4f, 2.4f, 101f), new Vector3(58f, 4.8f, 34f));
            AddBakedProbe("Refined_Probe_Ground_North", new Vector3(4f, 2.4f, 138f), new Vector3(56f, 4.8f, 48f));
            AddBakedProbe("Refined_Probe_Upper_Floor", new Vector3(5.5f, 7.3f, 120f), new Vector3(28f, 4.6f, 36f));
        }

        static Bounds ComputeMansionBounds()
        {
            var go = GameObject.Find(MansionRootName);
            Bounds b = new Bounds(new Vector3(5f, 4f, 120f), new Vector3(60f, 10f, 70f));
            if (!go) return b;
            bool has = false;
            foreach (var mr in go.GetComponentsInChildren<MeshRenderer>(includeInactive: false))
            {
                if (!mr) continue;
                if (!has) { b = mr.bounds; has = true; }
                else b.Encapsulate(mr.bounds);
            }
            return b;
        }

        static void VerifyGameplayAndSpatialClearance(List<string> report)
        {
            Physics.SyncTransforms();
            var refined = GameObject.Find(RefinedRootName);
            var refinedCols = refined ? new HashSet<Collider>(refined.GetComponentsInChildren<Collider>()) : new HashSet<Collider>();

            // Check DoorInteractables and HidingSpotInteractables aren't touched by any new wall collider
            var behaviours = UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None);
            int doorIssues = 0, hideIssues = 0;

            foreach (var mb in behaviours)
            {
                if (!mb) continue;
                string tn = mb.GetType().Name;
                if (tn == "DoorInteractable")
                {
                    Vector3 p = mb.transform.position;
                    var hits = Physics.OverlapCapsule(p + Vector3.up * 0.45f, p + Vector3.up * 1.65f, 0.45f);
                    foreach (var h in hits)
                    {
                        if (refinedCols.Contains(h))
                        {
                            doorIssues++;
                            report.Add($"[WARN] DoorInteractable overlap: {mb.name} @ {p} hits {h.name}");
                        }
                    }
                }
                else if (tn == "HidingSpotInteractable")
                {
                    Vector3 p = mb.transform.position;
                    var hits = Physics.OverlapCapsule(p + Vector3.up * 0.45f, p + Vector3.up * 1.65f, 0.40f);
                    foreach (var h in hits)
                    {
                        if (refinedCols.Contains(h))
                        {
                            hideIssues++;
                            report.Add($"[WARN] HidingSpot overlap: {mb.name} @ {p} hits {h.name}");
                        }
                    }

                    Vector3 entry = p + mb.transform.forward * 1.15f;
                    var entryHits = Physics.OverlapCapsule(entry + Vector3.up * 0.40f, entry + Vector3.up * 1.70f, 0.35f);
                    foreach (var h in entryHits)
                    {
                        if (refinedCols.Contains(h))
                        {
                            hideIssues++;
                            report.Add($"[WARN] HidingSpot entry blocked: {mb.name} @ {entry} hits {h.name}");
                        }
                    }
                }
            }

            report.Insert(0, $"=== Detroit Mansion Refinement Report ===");
            report.Insert(1, $"Doors overlapping refined colliders: {doorIssues}");
            report.Insert(2, $"Hiding spots overlapping refined colliders: {hideIssues}");
            report.Insert(3, $"Refined colliders count: {refinedCols.Count}");
        }
    }
}
#endif
