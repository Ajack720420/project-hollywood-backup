#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ProjectHollywood.Editor.CristalLake;
using ProjectHollywood.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace ProjectHollywood.Editor
{
    /// <summary>
    /// Surgical in-place refinement of primitive 3D props across Cristal Lake inside their existing persisted material batches:
    /// - Ranger Station: vintage rotary desk phone, VHF base-station radio + pilot lamp, wall first-aid cabinet
    /// - Fire Tower: lookout timber chair (was a floating legless square) and shelf VHF radio
    /// - Camp Generator Shed: sound-attenuated diesel generator canopy with service doors &amp; louvers
    /// - VIP Clearing: hanging plush white fur coat draped over the pine branch (was a low-poly RBlob egg)
    /// - All 4 Studio Cabins: waisted figure-8 acoustic guitars on A-frame stands, vocal booth condenser mics &amp; shock mounts
    /// - All 5 Studios (Lodge Control Room + 4 Cabins): mixing desk rack pedestals &amp; kneeholes, console surfaces, monitor speaker cones
    /// - Lodge Label Office &amp; Bunk Room: vault safe, desktop bill counter, 8-drawer filing cabinet, tour duffel bag, hanging jackets, guitar case
    /// - All 29 Framed Gold &amp; Platinum Record Awards: shadow-box frames, circular labels, bevelled plaques, 32-sided grooved LP discs
    /// </summary>
    public static class ExistingCristalLakePropsRefinement
    {
        const string ScenePath = "Assets/_Project/Scenes/CristalLake.unity";
        const string Output = "Recordings/ExistingCristalLakeProps_2026-11-10";

        static Vector3 FindVipCoatTree(Scene scene)
        {
            var renderer = ExistingFixtureRefinement.All<MeshRenderer>(scene)
                .Single(r => r.enabled && r.gameObject.activeInHierarchy && r.sharedMaterial && r.sharedMaterial.name == "CL_WhiteFur");
            return renderer.bounds.center - new Vector3(-.95f, 1.6f, -.45f);
        }

        static List<ExistingFixtureRefinement.Plan> BuildPlans(Scene scene, Dictionary<MeshFilter, List<ExistingFixtureRefinement.Island>> cache, Vector3 coatTree)
        {
            var plans = new List<ExistingFixtureRefinement.Plan>();
            var errors = new List<string>();
            void Add(string label, string material, Bounds expected, Mesh replacement, Bounds clearance)
            {
                try
                {
                    var paddedClearance = clearance;
                    paddedClearance.Expand(.18f);
                    plans.Add(ExistingFixtureRefinement.Locate(scene, label, material, expected, replacement, cache, false, paddedClearance));
                }
                catch (Exception ex)
                {
                    string diag = $"{ex.Message} [expected=({expected.center:F3}, {expected.size:F3}), repl=({replacement.bounds.center:F3}, {replacement.bounds.size:F3}), clear=({clearance.center:F3}, {clearance.size:F3})]";
                    if (replacement) Object.DestroyImmediate(replacement);
                    errors.Add(diag);
                }
            }

            // 1. Ranger Station desk & wall props
            float rFloor = CristalLakeLayout.RangerFloor;
            Add("Ranger rotary phone", "CL_RotaryPhone",
                RangerAndWestPropShapes.RotaryPhoneExpected(rFloor),
                RangerAndWestPropShapes.RotaryPhone(rFloor),
                RangerAndWestPropShapes.RotaryPhoneClearance(rFloor));
            Add("Ranger desk radio transceiver", "CL_GalvanisedSteel",
                RangerAndWestPropShapes.RadioSetExpected(rFloor),
                RangerAndWestPropShapes.RadioTransceiver(rFloor),
                RangerAndWestPropShapes.RadioSetClearance(rFloor));
            Add("Ranger desk radio pilot indicator", "CL_RecordingLight",
                RangerAndWestPropShapes.RadioIndicatorExpected(rFloor),
                RangerAndWestPropShapes.RadioIndicator(rFloor),
                RangerAndWestPropShapes.RadioIndicatorClearance(rFloor));
            Add("Ranger first-aid cabinet", "CL_WhitePaint",
                RangerAndWestPropShapes.FirstAidExpected(rFloor),
                RangerAndWestPropShapes.FirstAidCabinet(rFloor),
                RangerAndWestPropShapes.FirstAidClearance(rFloor));

            // 2. Fire Tower lookout chair & shelf radio
            Add("Fire tower lookout chair", "CL_WeatheredPlanks",
                RangerAndWestPropShapes.FireTowerChairExpected(),
                RangerAndWestPropShapes.FireTowerChair(),
                RangerAndWestPropShapes.FireTowerChairClearance());
            Add("Fire tower shelf radio", "CL_GalvanisedSteel",
                RangerAndWestPropShapes.FireTowerRadioExpected(),
                RangerAndWestPropShapes.FireTowerRadio(),
                RangerAndWestPropShapes.FireTowerRadioClearance());

            // 3. Camp Generator diesel canopy
            Add("Camp generator canopy", "CL_GeneratorYellow",
                RangerAndWestPropShapes.CampGeneratorExpected(),
                RangerAndWestPropShapes.CampGeneratorCanopy(),
                RangerAndWestPropShapes.CampGeneratorClearance());

            // 4. VIP Clearing hanging white fur coat
            Add("VIP clearing hanging fur coat", "CL_WhiteFur",
                RangerAndWestPropShapes.VipFurCoatExpected(coatTree),
                RangerAndWestPropShapes.VipHangingFurCoat(coatTree),
                RangerAndWestPropShapes.VipFurCoatClearance(coatTree));

            // 5. All 4 Studio Cabins (guitars, vocal booth condenser mics, mixing desks, and framed records)
            float cFloor = CristalLakeLayout.CabinFloor;
            const float cWallT = .28f;
            for (int i = 0; i < CristalLakeLayout.Cabins.Length; i++)
            {
                var (cabinName, cz) = CristalLakeLayout.Cabins[i];
                float z0 = cz - CristalLakeLayout.CabinWidth * .5f;
                float z1 = cz + CristalLakeLayout.CabinWidth * .5f;

                // Acoustic guitar on stand
                var gFoot = new Vector3(82.85f, cFloor, cz + 1.45f);
                var gSearch = CabinAndStudioPropShapes.GuitarSearchBounds(gFoot);
                var gClear = CabinAndStudioPropShapes.GuitarClearanceBounds(gFoot);
                string bodyMat = i % 2 == 0 ? "CL_GuitarSunburst" : "CL_GuitarNatural";
                Add($"{cabinName} guitar body", bodyMat, gSearch, CabinAndStudioPropShapes.GuitarBody(gFoot, 100f), gClear);
                Add($"{cabinName} guitar neck & bridge", "CL_GuitarNeck", gSearch, CabinAndStudioPropShapes.GuitarNeckHeadAndBridge(gFoot, 100f), gClear);
                Add($"{cabinName} guitar stand & rosette", "CL_BlackEnamel", gSearch, CabinAndStudioPropShapes.GuitarStandAndSoundhole(gFoot, 100f), gClear);
                Add($"{cabinName} guitar strings & tuners", "CL_Chrome", gSearch, CabinAndStudioPropShapes.GuitarStringsAndHardware(gFoot, 100f), gClear);

                // Vocal booth condenser microphone & stand
                var boothAt = new Vector3(89.95f, cFloor, z0 + 1.05f);
                Add($"{cabinName} vocal booth mic stand", "CL_BlackEnamel",
                    CabinAndStudioPropShapes.VocalBoothStandExpected(boothAt),
                    CabinAndStudioPropShapes.VocalBoothStand(boothAt),
                    CabinAndStudioPropShapes.VocalBoothStandClearance(boothAt));
                Add($"{cabinName} vocal booth condenser mic", "CL_GalvanisedSteel",
                    CabinAndStudioPropShapes.VocalBoothMicExpected(boothAt),
                    CabinAndStudioPropShapes.VocalBoothMic(boothAt),
                    CabinAndStudioPropShapes.VocalBoothMicClearance(boothAt));

                // Cabin studio mixing desk, console surface & monitor speaker cones
                var deskFoot = new Vector3(87.7f, cFloor, z1 - cWallT - .82f);
                Add($"{cabinName} mixing desk base", "CL_BlackEnamel",
                    CabinAndStudioPropShapes.MixingDeskBaseExpected(deskFoot, Vector3.back, 2.2f),
                    CabinAndStudioPropShapes.MixingDeskBase(deskFoot, Vector3.back, 2.2f),
                    CabinAndStudioPropShapes.MixingDeskBaseClearance(deskFoot, Vector3.back, 2.2f));
                Add($"{cabinName} mixing console surface", "CL_ConsoleGrey",
                    CabinAndStudioPropShapes.MixingConsoleExpected(deskFoot, Vector3.back, 2.2f),
                    CabinAndStudioPropShapes.MixingConsoleSurface(deskFoot, Vector3.back, 2.2f),
                    CabinAndStudioPropShapes.MixingConsoleClearance(deskFoot, Vector3.back, 2.2f));
                Add($"{cabinName} studio monitor cones", "CL_SpeakerCone",
                    CabinAndStudioPropShapes.MixingDeskSpeakerConesExpected(deskFoot, Vector3.back, 2.2f),
                    CabinAndStudioPropShapes.StudioMonitorsSpeakerCones(deskFoot, Vector3.back, 2.2f),
                    CabinAndStudioPropShapes.MixingDeskSpeakerConesClearance(deskFoot, Vector3.back, 2.2f));

                // Cabin framed records (3 on south wall, 1 on east wall)
                foreach (var (k, rx) in new[] { (0, 83.2f), (1, 84.6f), (2, 88f) })
                    AddRecordPlans(Add, $"{cabinName} south record {k + 1}", new Vector3(rx, cFloor + 2.1f, z0 + cWallT + .02f), Vector3.forward, (k + i) % 2 == 0, .48f);
                AddRecordPlans(Add, $"{cabinName} east record", new Vector3(CristalLakeLayout.CabinEast - cWallT - .02f, cFloor + 2.1f, cz), Vector3.left, i % 2 == 1, .6f);
            }

            // 6. Lodge Label Office, Control Room, Great Room & Bunk Room props
            float lFloor = CristalLakeLayout.LodgeFloor;
            const float lWallT = .32f;
            float lz0 = CristalLakeLayout.Lodge.minZ;

            Add("Lodge Label Office vault safe", "CL_SafeGreen",
                LodgePropShapes.SafeExpected(lFloor),
                LodgePropShapes.LabelOfficeSafe(lFloor),
                LodgePropShapes.SafeClearance(lFloor));
            Add("Lodge Label Office bill counter", "CL_CounterGrey",
                LodgePropShapes.CashCounterExpected(lFloor),
                LodgePropShapes.LabelOfficeCashCounter(lFloor),
                LodgePropShapes.CashCounterClearance(lFloor));
            Add("Lodge Label Office filing cabinet", "CL_GalvanisedSteel",
                LodgePropShapes.FilingCabinetExpected(lFloor),
                LodgePropShapes.LabelOfficeFilingCabinet(lFloor),
                LodgePropShapes.FilingCabinetClearance(lFloor));

            Add("Lodge Bunk Room tour duffel bag", "CL_DuffelNavy",
                LodgePropShapes.DuffelBagExpected(lFloor),
                LodgePropShapes.BunkRoomDuffelBag(lFloor),
                LodgePropShapes.DuffelBagClearance(lFloor));
            Add("Lodge Bunk Room black hanging jacket", "CL_JacketBlack",
                LodgePropShapes.HangingJacketExpected(lFloor, 1.38f, 82.1f),
                LodgePropShapes.BunkRoomJacket(lFloor, 1.38f, 82.1f),
                LodgePropShapes.HangingJacketClearance(lFloor, 1.38f, 82.1f));
            Add("Lodge Bunk Room varsity hanging jacket", "CL_JacketVarsity",
                LodgePropShapes.HangingJacketExpected(lFloor, 1.40f, 82.6f),
                LodgePropShapes.BunkRoomJacket(lFloor, 1.40f, 82.6f),
                LodgePropShapes.HangingJacketClearance(lFloor, 1.40f, 82.6f));
            Add("Lodge Bunk Room hardshell guitar case", "CL_GuitarCase",
                LodgePropShapes.GuitarCaseExpected(lFloor),
                LodgePropShapes.BunkRoomGuitarCase(lFloor),
                LodgePropShapes.GuitarCaseClearance(lFloor));

            // Lodge Control Room mixing desk, console surface & studio monitor cones
            var crDeskFoot = new Vector3(-10.5f, lFloor, 76.6f);
            Add("Lodge Control Room mixing desk base", "CL_BlackEnamel",
                CabinAndStudioPropShapes.MixingDeskBaseExpected(crDeskFoot, Vector3.back, 3f),
                CabinAndStudioPropShapes.MixingDeskBase(crDeskFoot, Vector3.back, 3f),
                CabinAndStudioPropShapes.MixingDeskBaseClearance(crDeskFoot, Vector3.back, 3f));
            Add("Lodge Control Room mixing console surface", "CL_ConsoleGrey",
                CabinAndStudioPropShapes.MixingConsoleExpected(crDeskFoot, Vector3.back, 3f),
                CabinAndStudioPropShapes.MixingConsoleSurface(crDeskFoot, Vector3.back, 3f),
                CabinAndStudioPropShapes.MixingConsoleClearance(crDeskFoot, Vector3.back, 3f));
            Add("Lodge Control Room studio monitor cones", "CL_SpeakerCone",
                CabinAndStudioPropShapes.MixingDeskSpeakerConesExpected(crDeskFoot, Vector3.back, 3f),
                CabinAndStudioPropShapes.StudioMonitorsSpeakerCones(crDeskFoot, Vector3.back, 3f),
                CabinAndStudioPropShapes.MixingDeskSpeakerConesClearance(crDeskFoot, Vector3.back, 3f));

            // Lodge framed Gold & Platinum Records (13 awards across Great Room, Control Room, and Label Office)
            foreach (float x in new[] { -2.95f, -1.65f })
                AddRecordPlans(Add, $"Lodge Great Room south record {x:F2}", new Vector3(x, lFloor + 2.2f, lz0 + lWallT + .02f), Vector3.forward, x > -2f, .55f);
            foreach (float z in new[] { 74.5f, 76.5f })
                AddRecordPlans(Add, $"Lodge Great Room east record {z:F1}", new Vector3(6.9f - .08f, lFloor + 2f, z), Vector3.left, z > 75f, .6f);
            for (int i = 0; i < 4; i++)
                AddRecordPlans(Add, $"Lodge Control Room south record {i + 1}", new Vector3(-12.6f + i * 1.5f, lFloor + 2.3f, lz0 + lWallT + .02f), Vector3.forward, i % 2 == 0, .5f);
            foreach (float z in new[] { 74.6f, 76.6f })
                AddRecordPlans(Add, $"Lodge Control Room east record {z:F1}", new Vector3(-7.08f, lFloor + 2f, z), Vector3.left, true, .5f);
            for (int i = 0; i < 3; i++)
                AddRecordPlans(Add, $"Lodge Label Office west record {i + 1}", new Vector3(-13.82f, lFloor + 2f, 79.2f + i * 1.6f), Vector3.right, i == 1, .55f);

            if (errors.Count > 0)
            {
                foreach (var p in plans)
                    if (p.replacement) Object.DestroyImmediate(p.replacement);
                throw new InvalidOperationException($"BuildPlans failed ({errors.Count} errors):\n" + string.Join("\n", errors));
            }

            return plans;
        }

        static void AddRecordPlans(Action<string, string, Bounds, Mesh, Bounds> add, string prefix, Vector3 centre, Vector3 outward, bool platinumDisc, float size)
        {
            add(prefix + " frame & label", "CL_BlackEnamel",
                LodgePropShapes.RecordFrameExpected(centre, outward, size),
                LodgePropShapes.RecordFrameAndLabel(centre, outward, size),
                LodgePropShapes.RecordFrameClearance(centre, outward, size));
            add(prefix + " plaque", "CL_CreamPaint",
                LodgePropShapes.RecordPlaqueExpected(centre, outward, size),
                LodgePropShapes.RecordPlaque(centre, outward, size),
                LodgePropShapes.RecordPlaqueClearance(centre, outward, size));
            add(prefix + " disc", platinumDisc ? "CL_PlatinumRecord" : "CL_GoldRecord",
                LodgePropShapes.RecordDiscExpected(centre, outward, size),
                LodgePropShapes.RecordDisc(centre, outward, size),
                LodgePropShapes.RecordDiscClearance(centre, outward, size));
        }

        public static void Apply()
        {
            Directory.CreateDirectory(Output + "/Backups");
            ShaderUtil.allowAsyncCompilation = false;
            byte[] sceneBytes = File.ReadAllBytes(ScenePath);
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            string sceneBackup = Output + "/Backups/CristalLake.unity";
            if (!File.Exists(sceneBackup)) File.Copy(ScenePath, sceneBackup);

            string structure = ExistingArtRefinement.Structure(scene);
            string gameplay = ExistingArtRefinement.Gameplay(scene);
            var coatTree = FindVipCoatTree(scene);

            var cache = new Dictionary<MeshFilter, List<ExistingFixtureRefinement.Island>>();
            var plans = new List<ExistingFixtureRefinement.Plan>();
            var originals = new Dictionary<Mesh, Mesh>();
            var results = new Dictionary<Mesh, Mesh>();
            var log = new StringBuilder();

            try
            {
                plans = BuildPlans(scene, cache, coatTree);
                if (!File.Exists(Output + "/Ranger_Desk_before.png")) Capture("before", coatTree);

                foreach (var group in plans.GroupBy(p => p.filter))
                {
                    var groupPlans = group.ToArray();
                    // Verify no two plans in the same MeshFilter overlap in removed triangles.
                    var seen = new HashSet<int>();
                    foreach (var p in groupPlans)
                        foreach (int tri in p.removed)
                            if (!seen.Add(tri))
                                throw new InvalidOperationException($"Overlapping triangle selection in {group.Key.name} for {p.label}");

                    var source = group.Key.sharedMesh;
                    if (ExistingFixtureRefinement.All<MeshFilter>(scene).Count(f => f.sharedMesh == source) != 1 ||
                        ExistingFixtureRefinement.All<MeshCollider>(scene).Any(c => c.sharedMesh == source))
                        throw new InvalidOperationException("Target mesh batch is shared with other scene or physics geometry: " + source.name);

                    string path = AssetDatabase.GetAssetPath(source);
                    if (string.IsNullOrEmpty(path))
                        throw new InvalidOperationException("Target mesh is not a persisted asset: " + source.name);

                    string meshBackup = Output + "/Backups/" + AssetDatabase.AssetPathToGUID(path) + "_" + Path.GetFileName(path);
                    if (!File.Exists(meshBackup)) File.Copy(path, meshBackup);

                    var original = Object.Instantiate(source);
                    original.name = source.name;
                    originals.Add(source, original);

                    var rebuilt = ExistingFixtureRefinement.Rebuild(group.Key, groupPlans, log);
                    if (rebuilt.vertexCount >= 65535)
                        throw new InvalidOperationException($"Refined mesh {source.name} exceeds 65,535 static-batching vertex limit ({rebuilt.vertexCount})");
                    log.AppendLine($"BATCH {source.name}: {original.vertexCount} -> {rebuilt.vertexCount} vertices ({groupPlans.Length} refined fixtures).");
                    results.Add(source, rebuilt);
                }

                foreach (var pair in results)
                {
                    EditorUtility.CopySerialized(pair.Value, pair.Key);
                    EditorUtility.SetDirty(pair.Key);
                }

                if (ExistingArtRefinement.Structure(scene) != structure || ExistingArtRefinement.Gameplay(scene) != gameplay)
                    throw new InvalidOperationException("Prop refinement changed scene hierarchy or gameplay components");

                AssetDatabase.SaveAssets();
                if (!File.ReadAllBytes(ScenePath).SequenceEqual(sceneBytes))
                    throw new InvalidOperationException("CristalLake.unity file bytes changed during mesh-only refinement");

                log.AppendLine($"PASS: Updated {results.Count} persisted mesh assets ({plans.Count} fixture plans) in place. All unrelated triangles verified byte-for-byte via SHA-256. Scene hierarchy, colliders, lights, and network state unchanged.");
                File.WriteAllText(Output + "/verification.txt", log.ToString());
                Debug.Log("[ExistingCristalLakePropsRefinement] PASS: " + results.Count + " mesh assets refined.");
            }
            catch
            {
                foreach (var pair in originals)
                {
                    EditorUtility.CopySerialized(pair.Value, pair.Key);
                    EditorUtility.SetDirty(pair.Key);
                }
                AssetDatabase.SaveAssets();
                throw;
            }
            finally
            {
                foreach (var p in plans)
                    if (p.replacement) Object.DestroyImmediate(p.replacement);
                foreach (var m in originals.Values.Concat(results.Values))
                    if (m) Object.DestroyImmediate(m);
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            }
        }

        public static void VerifySaved()
        {
            ShaderUtil.allowAsyncCompilation = false;
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            string structure = ExistingArtRefinement.Structure(scene);
            string gameplay = ExistingArtRefinement.Gameplay(scene);
            var coatTree = FindVipCoatTree(scene);

            Capture("saved", coatTree);

            if (ExistingArtRefinement.Structure(scene) != structure || ExistingArtRefinement.Gameplay(scene) != gameplay)
                throw new InvalidOperationException("Saved review changed scene or gameplay state");

            File.AppendAllText(Output + "/verification.txt", "Fresh-process saved-asset render and unchanged scene/gameplay checks PASS.\n");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        static void Capture(string phase, Vector3 coatTree)
        {
            float rFloor = CristalLakeLayout.RangerFloor;
            float cFloor = CristalLakeLayout.CabinFloor;
            float lFloor = CristalLakeLayout.LodgeFloor;
            float c1z = CristalLakeLayout.Cabins[0].z; // THE HIT FACTORY (z = 27)
            float c2z = CristalLakeLayout.Cabins[1].z; // PLATINUM CABIN (z = 9)

            // 1. Ranger Station desk (rotary phone + radio transceiver) & first-aid cabinet
            ExistingArtRefinement.CaptureTo(
                new Vector3(-44.15f, rFloor + 1.28f, -80.42f),
                new Vector3(-44.20f, rFloor + .88f, -81.32f),
                $"{Output}/Ranger_Desk_{phase}.png", 50f);
            ExistingArtRefinement.CaptureTo(
                new Vector3(-44.68f, rFloor + 1.06f, -80.92f),
                new Vector3(-44.80f, rFloor + .86f, -81.31f),
                $"{Output}/Ranger_Phone_Closeup_{phase}.png", 42f);
            ExistingArtRefinement.CaptureTo(
                new Vector3(-38.20f, rFloor + 1.52f, -80.75f),
                new Vector3(-38.20f, rFloor + 1.50f, -81.64f),
                $"{Output}/Ranger_FirstAid_{phase}.png", 46f);

            // 2. Fire Tower lookout chair & shelf radio
            float deck = CristalLakeLayout.TowerDeck;
            var ft = CristalLakeLayout.FireTower;
            ExistingArtRefinement.CaptureTo(
                new Vector3(ft.x + .15f, deck + 1.15f, ft.z - .45f),
                new Vector3(ft.x - .65f, deck + .62f, ft.z + 1.35f),
                $"{Output}/FireTower_Cab_{phase}.png", 58f);

            // 3. Camp Generator canopy
            var gen = CristalLakeLayout.GeneratorShed;
            ExistingArtRefinement.CaptureTo(
                new Vector3(gen.x + 1.65f, 1.25f, gen.z - 1.25f),
                new Vector3(gen.x - .30f, .78f, gen.z),
                $"{Output}/Generator_Canopy_{phase}.png", 54f);

            // 4. VIP Clearing hanging white fur coat
            var furCenter = coatTree + new Vector3(-.95f, 1.6f, -.45f);
            ExistingArtRefinement.CaptureTo(
                furCenter + new Vector3(-.85f, .18f, -1.55f),
                furCenter + new Vector3(0f, .02f, 0f),
                $"{Output}/Vip_FurCoat_{phase}.png", 48f);

            // 5. Studio Cabins: acoustic guitar (sunburst & natural), vocal booth mic, and cabin mixing desk
            ExistingArtRefinement.CaptureTo(
                new Vector3(83.75f, cFloor + .92f, c1z + 1.15f),
                new Vector3(82.85f, cFloor + .65f, c1z + 1.45f),
                $"{Output}/Cabin1_Guitar_Sunburst_{phase}.png", 46f);
            ExistingArtRefinement.CaptureTo(
                new Vector3(83.75f, cFloor + .92f, c2z + 1.15f),
                new Vector3(82.85f, cFloor + .65f, c2z + 1.45f),
                $"{Output}/Cabin2_Guitar_Natural_{phase}.png", 46f);
            ExistingArtRefinement.CaptureTo(
                new Vector3(88.85f, cFloor + 1.52f, c1z - 2.45f),
                new Vector3(89.95f, cFloor + 1.42f, c1z - 2.45f),
                $"{Output}/Cabin1_VocalBoothMic_{phase}.png", 44f);

            // 6. Lodge Control Room mixing desk, monitors & framed records
            ExistingArtRefinement.CaptureTo(
                new Vector3(-9.10f, lFloor + 1.42f, 75.25f),
                new Vector3(-10.55f, lFloor + .88f, 76.95f),
                $"{Output}/Lodge_ControlRoom_Desk_{phase}.png", 54f);

            // 7. Lodge Label Office vault safe, bill counter & 8-drawer filing cabinet
            ExistingArtRefinement.CaptureTo(
                new Vector3(-12.35f, lFloor + 1.18f, 82.65f),
                new Vector3(-13.30f, lFloor + .75f, 84.20f),
                $"{Output}/Lodge_LabelOffice_Safe_{phase}.png", 48f);
            ExistingArtRefinement.CaptureTo(
                new Vector3(-4.20f, lFloor + 1.10f, 82.65f),
                new Vector3(-4.20f, lFloor + .70f, 84.40f),
                $"{Output}/Lodge_LabelOffice_FilingCabinet_{phase}.png", 50f);

            // 8. Lodge Bunk Room hanging jackets, hardshell guitar case & tour duffel bag
            ExistingArtRefinement.CaptureTo(
                new Vector3(4.35f, lFloor + 1.45f, 82.35f),
                new Vector3(3.21f, lFloor + 1.38f, 82.35f),
                $"{Output}/Lodge_BunkRoom_Jackets_{phase}.png", 48f);
            ExistingArtRefinement.CaptureTo(
                new Vector3(8.15f, lFloor + .85f, 83.25f),
                new Vector3(8.60f, lFloor + .55f, 84.48f),
                $"{Output}/Lodge_BunkRoom_GuitarCase_{phase}.png", 46f);
            ExistingArtRefinement.CaptureTo(
                new Vector3(11.95f, lFloor + 2.15f, 79.75f),
                new Vector3(13.20f, lFloor + 1.95f, 79.75f),
                $"{Output}/Lodge_BunkRoom_DuffelBag_{phase}.png", 44f);
            ExistingArtRefinement.CaptureTo(
                new Vector3(-2.30f, lFloor + 2.18f, 71.35f),
                new Vector3(-2.30f, lFloor + 2.18f, 70.34f),
                $"{Output}/Lodge_RecordAward_{phase}.png", 50f);
        }
    }
}
#endif
