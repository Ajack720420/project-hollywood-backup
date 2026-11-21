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
    /// Wave 2 surgical in-place refinement of primitive 3D props across Cristal Lake inside their existing persisted material batches:
    /// - White Party Marquee: 3-bay slatted DJ booth facade, dual-CDJ + 4-channel club mixer console, angled laptop &amp; dual stacked PA speaker arrays
    /// - All 5 Studio Synthesizers (Lodge Control Room + 4 Cabins): double-braced X-stands, 61 individually sculpted keys, pitch/mod wheels &amp; rotary pots
    /// - All 5 Studio Producer Chairs (Lodge Control Room + 4 Cabins): 5-star caster bases, gas-lift bellows, structural loop armrests &amp; segmented leather cushions
    /// - Lodge Control Room: telescoping studio boom microphone stand with counterweight, elastic shock mount &amp; gooseneck pop filter
    /// - All 3 Reality-Show Broadcast Tripod Cameras (VIP Clearing + Production Village): dual-tube tripods, fluid heads, telephoto lens barrels, matte boxes &amp; LCD monitors
    /// - Production Village: 3 folding wooden director's chairs with scissor X-frames, dowel rails &amp; slung canvas seats/backs
    /// - Lodge Great Room: 36-key sculpted ivory grand piano keybed &amp; 4 swivel bar stools with 360-degree circular footrest rings
    /// - Lodge Kitchen: 4-burner pro range with cast-iron spider grates, stainless stockpot, drip coffee maker + glass carafe, microwave &amp; double-bowl sink + gooseneck faucet
    /// - Lodge Bunk Room &amp; Ranger Station: open unibody aluminum laptop, brass-bound camp footlocker &amp; mortise-and-tenon timber desk chairs
    /// </summary>
    public static class ExistingCristalLakeWave2Refinement
    {
        const string ScenePath = "Assets/_Project/Scenes/CristalLake.unity";
        const string Output = "Recordings/ExistingCristalLakeWave2_2026-11-10";

        static List<ExistingFixtureRefinement.Plan> BuildPlans(Scene scene, Dictionary<MeshFilter, List<ExistingFixtureRefinement.Island>> cache)
        {
            var plans = new List<ExistingFixtureRefinement.Plan>();
            var errors = new List<string>();
            void Add(string label, string material, Bounds expected, Mesh replacement, Bounds clearance)
            {
                try
                {
                    var paddedClearance = clearance;
                    paddedClearance.Expand(.16f);
                    plans.Add(ExistingFixtureRefinement.Locate(scene, label, material, expected, replacement, cache, false, paddedClearance));
                }
                catch (Exception ex)
                {
                    string diag = $"{ex.Message} [expected=({expected.center:F3}, {expected.size:F3}), repl=({replacement.bounds.center:F3}, {replacement.bounds.size:F3}), clear=({clearance.center:F3}, {clearance.size:F3})]";
                    if (replacement) Object.DestroyImmediate(replacement);
                    errors.Add(diag);
                }
            }

            float rFloor = CristalLakeLayout.RangerFloor;
            float cFloor = CristalLakeLayout.CabinFloor;
            float lFloor = CristalLakeLayout.LodgeFloor;

            // 1. White Party Marquee DJ booth, dual-CDJ + club mixer console, angled laptop & dual PA speaker stacks
            Add("White party DJ booth & PA stacks", "CL_BlackEnamel",
                PartyAndStudioFurnishingShapes.WhitePartyDjAndPaBlackExpected(),
                PartyAndStudioFurnishingShapes.WhitePartyDjBoothAndPaStacks(),
                PartyAndStudioFurnishingShapes.WhitePartyDjAndPaBlackClearance());
            Add("White party DJ decks & mixer", "CL_Decks",
                PartyAndStudioFurnishingShapes.WhitePartyDecksExpected(),
                PartyAndStudioFurnishingShapes.WhitePartyDjDecks(),
                PartyAndStudioFurnishingShapes.WhitePartyDecksClearance());
            Add("White party DJ screens & laptop", "CL_ScreenGlow",
                PartyAndStudioFurnishingShapes.WhitePartyScreensExpected(),
                PartyAndStudioFurnishingShapes.WhitePartyDjScreens(),
                PartyAndStudioFurnishingShapes.WhitePartyScreensClearance());

            // 2. Lodge Control Room synthesizer, producer chair & studio boom mic stand
            var lodgeSynthFoot = new Vector3(-13.15f, lFloor, 75.6f);
            AddSynthPlans(Add, "Lodge control room", lodgeSynthFoot, Vector3.right);

            var lodgeChairFoot = new Vector3(-10.5f, lFloor, 75.7f);
            AddProducerChairPlans(Add, "Lodge control room", lodgeChairFoot, 0f);

            var lodgeMicFoot = new Vector3(-9f, lFloor, 72.4f);
            const float lodgeMicYaw = 200f;
            Add("Lodge control room boom mic stand", "CL_BlackEnamel",
                PartyAndStudioFurnishingShapes.ControlRoomMicStandBlackExpected(lodgeMicFoot),
                PartyAndStudioFurnishingShapes.ControlRoomMicStandBlack(lodgeMicFoot, lodgeMicYaw),
                PartyAndStudioFurnishingShapes.ControlRoomMicStandBlackClearance(lodgeMicFoot));
            Add("Lodge control room boom mic body", "CL_Chrome",
                PartyAndStudioFurnishingShapes.ControlRoomMicChromeExpected(lodgeMicFoot, lodgeMicYaw),
                PartyAndStudioFurnishingShapes.ControlRoomMicChrome(lodgeMicFoot, lodgeMicYaw),
                PartyAndStudioFurnishingShapes.ControlRoomMicChromeClearance(lodgeMicFoot, lodgeMicYaw));
            Add("Lodge control room boom mic grille", "CL_MicGrille",
                PartyAndStudioFurnishingShapes.ControlRoomMicGrilleExpected(lodgeMicFoot, lodgeMicYaw),
                PartyAndStudioFurnishingShapes.ControlRoomMicGrille(lodgeMicFoot, lodgeMicYaw),
                PartyAndStudioFurnishingShapes.ControlRoomMicGrilleClearance(lodgeMicFoot, lodgeMicYaw));

            // 3. All 4 Studio Cabins: synthesizers on X-stands & producer chairs
            for (int i = 0; i < CristalLakeLayout.Cabins.Length; i++)
            {
                var (cabinName, cz) = CristalLakeLayout.Cabins[i];
                AddSynthPlans(Add, cabinName, new Vector3(90.25f, cFloor, cz), Vector3.left);
                AddProducerChairPlans(Add, cabinName, new Vector3(87.7f, cFloor, cz + 1.7f), 185f);
            }

            // 4. All 3 Reality-Show Broadcast Tripod Cameras (VIP Clearing + Production Village)
            AddTripodCameraPlans(Add, "VIP clearing", new Vector3(-61f, CristalLakeBuilder.Height(-61f, 71f), 71f), 40f);
            AddTripodCameraPlans(Add, "Production village west", new Vector3(30f, CristalLakeBuilder.Height(30f, 70f), 70f), 220f);
            AddTripodCameraPlans(Add, "Production village east", new Vector3(46f, CristalLakeBuilder.Height(46f, 86f), 86f), 40f);

            // 5. Production Village 3 Folding Director's Chairs
            Add("Production village director's chairs frame", "CL_WeatheredPlanks",
                PartyAndStudioFurnishingShapes.DirectorsChairsPlanksExpected(),
                PartyAndStudioFurnishingShapes.DirectorsChairsPlanks(),
                PartyAndStudioFurnishingShapes.DirectorsChairsPlanksClearance());
            Add("Production village director's chairs canvas", "CL_BlackEnamel",
                PartyAndStudioFurnishingShapes.DirectorsChairsBlackExpected(),
                PartyAndStudioFurnishingShapes.DirectorsChairsBlack(),
                PartyAndStudioFurnishingShapes.DirectorsChairsBlackClearance());

            // 6. Lodge Great Room Grand Piano Ivory Keybed & 4 Swivel Bar Stools
            Add("Lodge grand piano ivory keybed", "CL_Ivory",
                LodgeKitchenAndRoomPropShapes.GrandPianoIvoryExpected(lFloor),
                LodgeKitchenAndRoomPropShapes.GrandPianoIvoryKeys(new Vector3(4.6f, lFloor, 74.55f), 0f),
                LodgeKitchenAndRoomPropShapes.GrandPianoIvoryClearance(lFloor));
            Add("Lodge bar stools steel bases", "CL_GalvanisedSteel",
                LodgeKitchenAndRoomPropShapes.BarStoolsSteelExpected(lFloor),
                LodgeKitchenAndRoomPropShapes.BarStoolsSteelBase(lFloor),
                LodgeKitchenAndRoomPropShapes.BarStoolsSteelClearance(lFloor));
            Add("Lodge bar stools chrome columns & footrests", "CL_Chrome",
                LodgeKitchenAndRoomPropShapes.BarStoolsChromeExpected(lFloor),
                LodgeKitchenAndRoomPropShapes.BarStoolsChromeColumnAndFootrest(lFloor),
                LodgeKitchenAndRoomPropShapes.BarStoolsChromeClearance(lFloor));
            Add("Lodge bar stools leather cushions", "CL_StoolLeather",
                LodgeKitchenAndRoomPropShapes.BarStoolsLeatherExpected(lFloor),
                LodgeKitchenAndRoomPropShapes.BarStoolsLeatherCushion(lFloor),
                LodgeKitchenAndRoomPropShapes.BarStoolsLeatherClearance(lFloor));

            // 7. Lodge Kitchen Pro Range, Spider Grates, Stockpot, Drip Coffee Maker, Carafe, Microwave, Double-Bowl Sink & Gooseneck Faucet
            float bench = lFloor + .92f;
            Add("Lodge kitchen pro range body", "CL_BlackEnamel",
                LodgeKitchenAndRoomPropShapes.KitchenRangeBlackExpected(lFloor),
                LodgeKitchenAndRoomPropShapes.KitchenRangeBodyBlack(lFloor),
                LodgeKitchenAndRoomPropShapes.KitchenRangeBlackClearance(lFloor));
            Add("Lodge kitchen pro range handles & knobs", "CL_Chrome",
                LodgeKitchenAndRoomPropShapes.KitchenRangeChromeExpected(lFloor),
                LodgeKitchenAndRoomPropShapes.KitchenRangeHardwareChrome(lFloor),
                LodgeKitchenAndRoomPropShapes.KitchenRangeChromeClearance(lFloor));
            Add("Lodge kitchen pro range spider grates", "CL_BlackIron",
                LodgeKitchenAndRoomPropShapes.KitchenRangeIronExpected(lFloor),
                LodgeKitchenAndRoomPropShapes.KitchenRangeBurnersIron(lFloor),
                LodgeKitchenAndRoomPropShapes.KitchenRangeIronClearance(lFloor));
            Add("Lodge kitchen stainless stockpot", "CL_GalvanisedSteel",
                LodgeKitchenAndRoomPropShapes.KitchenStockpotExpected(lFloor),
                LodgeKitchenAndRoomPropShapes.KitchenStockpotSteel(lFloor),
                LodgeKitchenAndRoomPropShapes.KitchenStockpotClearance(lFloor));

            Add("Lodge kitchen drip coffee maker", "CL_BlackEnamel",
                LodgeKitchenAndRoomPropShapes.CoffeeMakerBlackExpected(bench),
                LodgeKitchenAndRoomPropShapes.CoffeeMakerBlack(bench),
                LodgeKitchenAndRoomPropShapes.CoffeeMakerBlackClearance(bench));
            Add("Lodge kitchen glass coffee carafe", "CL_WindowGlass",
                LodgeKitchenAndRoomPropShapes.CoffeeCarafeGlassExpected(bench),
                LodgeKitchenAndRoomPropShapes.CoffeeCarafeGlass(bench),
                LodgeKitchenAndRoomPropShapes.CoffeeCarafeGlassClearance(bench));

            Add("Lodge kitchen countertop microwave", "CL_WhitePaint",
                LodgeKitchenAndRoomPropShapes.MicrowaveWhiteExpected(bench),
                LodgeKitchenAndRoomPropShapes.MicrowaveWhite(bench),
                LodgeKitchenAndRoomPropShapes.MicrowaveWhiteClearance(bench));

            Add("Lodge kitchen double-bowl sink rim", "CL_GalvanisedSteel",
                LodgeKitchenAndRoomPropShapes.KitchenSinkSteelExpected(bench),
                LodgeKitchenAndRoomPropShapes.KitchenSinkRimSteel(bench),
                LodgeKitchenAndRoomPropShapes.KitchenSinkSteelClearance(bench));
            Add("Lodge kitchen double-bowl sink basins", "CL_SinkBasin",
                LodgeKitchenAndRoomPropShapes.KitchenSinkBasinExpected(bench),
                LodgeKitchenAndRoomPropShapes.KitchenSinkBasin(bench),
                LodgeKitchenAndRoomPropShapes.KitchenSinkBasinClearance(bench));
            Add("Lodge kitchen gooseneck faucet & drains", "CL_Chrome",
                LodgeKitchenAndRoomPropShapes.KitchenSinkChromeExpected(bench),
                LodgeKitchenAndRoomPropShapes.KitchenFaucetChrome(bench),
                LodgeKitchenAndRoomPropShapes.KitchenSinkChromeClearance(bench));

            // 8. Lodge Bunk Room Laptop, Camp Footlocker & Timber Desk Chairs (Bunk Room + Ranger Station)
            float dy = lFloor + .76f;
            Add("Lodge bunk room unibody laptop", "CL_GalvanisedSteel",
                LodgeKitchenAndRoomPropShapes.BunkRoomLaptopSteelExpected(dy),
                LodgeKitchenAndRoomPropShapes.BunkRoomLaptopSteel(dy),
                LodgeKitchenAndRoomPropShapes.BunkRoomLaptopSteelClearance(dy));
            Add("Lodge bunk room footlocker trunk", "CL_FootlockerGreen",
                LodgeKitchenAndRoomPropShapes.BunkRoomFootlockerGreenExpected(lFloor),
                LodgeKitchenAndRoomPropShapes.BunkRoomFootlockerGreen(lFloor),
                LodgeKitchenAndRoomPropShapes.BunkRoomFootlockerGreenClearance(lFloor));
            Add("Lodge bunk room footlocker brass hardware", "CL_Brass",
                LodgeKitchenAndRoomPropShapes.BunkRoomFootlockerBrassExpected(lFloor),
                LodgeKitchenAndRoomPropShapes.BunkRoomFootlockerBrass(lFloor),
                LodgeKitchenAndRoomPropShapes.BunkRoomFootlockerBrassClearance(lFloor));

            AddWoodChairPlans(Add, "Lodge bunk room", new Vector3(9.7f, lFloor, 83.72f), 10f);
            var rangerChairFoot = new Vector3(-44.2f, rFloor, -80.55f);
            Add("Ranger station timber desk chair planks", "CL_WeatheredPlanks",
                LodgeKitchenAndRoomPropShapes.WoodChairPlanksExpected(rangerChairFoot),
                LodgeKitchenAndRoomPropShapes.WoodChairPlanks(rangerChairFoot, 180f),
                LodgeKitchenAndRoomPropShapes.WoodChairPlanksClearance(rangerChairFoot));

            if (errors.Count > 0)
            {
                foreach (var p in plans)
                    if (p.replacement) Object.DestroyImmediate(p.replacement);
                throw new InvalidOperationException("Wave 2 plan location errors:\n" + string.Join("\n", errors));
            }

            return plans;
        }

        static void AddSynthPlans(Action<string, string, Bounds, Mesh, Bounds> add, string prefix, Vector3 foot, Vector3 toward)
        {
            add(prefix + " synth chassis", "CL_SynthGrey",
                PartyAndStudioFurnishingShapes.SynthGreyExpected(foot, toward),
                PartyAndStudioFurnishingShapes.SynthChassisGrey(foot, toward),
                PartyAndStudioFurnishingShapes.SynthGreyClearance(foot, toward));
            add(prefix + " synth natural keys", "CL_CreamPaint",
                PartyAndStudioFurnishingShapes.SynthCreamExpected(foot, toward),
                PartyAndStudioFurnishingShapes.SynthNaturalKeysCream(foot, toward),
                PartyAndStudioFurnishingShapes.SynthCreamClearance(foot, toward));
            add(prefix + " synth X-stand & sharp keys", "CL_BlackEnamel",
                PartyAndStudioFurnishingShapes.SynthBlackExpected(foot, toward),
                PartyAndStudioFurnishingShapes.SynthStandAndBlackKeys(foot, toward),
                PartyAndStudioFurnishingShapes.SynthBlackClearance(foot, toward));
        }

        static void AddProducerChairPlans(Action<string, string, Bounds, Mesh, Bounds> add, string prefix, Vector3 foot, float yaw)
        {
            add(prefix + " producer chair chrome", "CL_Chrome",
                PartyAndStudioFurnishingShapes.ProducerChairChromeExpected(foot),
                PartyAndStudioFurnishingShapes.ProducerChairChrome(foot, yaw),
                PartyAndStudioFurnishingShapes.ProducerChairChromeClearance(foot));
            add(prefix + " producer chair casters & arms", "CL_BlackEnamel",
                PartyAndStudioFurnishingShapes.ProducerChairBlackExpected(foot),
                PartyAndStudioFurnishingShapes.ProducerChairBlack(foot, yaw),
                PartyAndStudioFurnishingShapes.ProducerChairBlackClearance(foot));
            add(prefix + " producer chair leather", "CL_ChairLeather",
                PartyAndStudioFurnishingShapes.ProducerChairLeatherExpected(foot),
                PartyAndStudioFurnishingShapes.ProducerChairLeather(foot, yaw),
                PartyAndStudioFurnishingShapes.ProducerChairLeatherClearance(foot));
        }

        static void AddTripodCameraPlans(Action<string, string, Bounds, Mesh, Bounds> add, string prefix, Vector3 foot, float yaw)
        {
            add(prefix + " tripod camera body & legs", "CL_BlackEnamel",
                PartyAndStudioFurnishingShapes.TripodCameraBlackExpected(foot),
                PartyAndStudioFurnishingShapes.TripodCameraBlack(foot, yaw),
                PartyAndStudioFurnishingShapes.TripodCameraBlackClearance(foot));
            add(prefix + " tripod camera lens & LCD", "CL_ScreenGlow",
                PartyAndStudioFurnishingShapes.TripodCameraScreenExpected(foot, yaw),
                PartyAndStudioFurnishingShapes.TripodCameraScreen(foot, yaw),
                PartyAndStudioFurnishingShapes.TripodCameraScreenClearance(foot));
            add(prefix + " tripod camera tally lamp", "CL_RecordingLight",
                PartyAndStudioFurnishingShapes.TripodCameraRedExpected(foot, yaw),
                PartyAndStudioFurnishingShapes.TripodCameraRecordingLight(foot, yaw),
                PartyAndStudioFurnishingShapes.TripodCameraRedClearance(foot));
        }

        static void AddWoodChairPlans(Action<string, string, Bounds, Mesh, Bounds> add, string prefix, Vector3 foot, float yaw)
        {
            add(prefix + " timber desk chair planks", "CL_WeatheredPlanks",
                LodgeKitchenAndRoomPropShapes.WoodChairPlanksExpected(foot),
                LodgeKitchenAndRoomPropShapes.WoodChairPlanks(foot, yaw),
                LodgeKitchenAndRoomPropShapes.WoodChairPlanksClearance(foot));
            add(prefix + " timber desk chair legs", "CL_LogEnds",
                LodgeKitchenAndRoomPropShapes.WoodChairLegsExpected(foot),
                LodgeKitchenAndRoomPropShapes.WoodChairLegsAndStretchers(foot, yaw),
                LodgeKitchenAndRoomPropShapes.WoodChairLegsClearance(foot));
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

            var cache = new Dictionary<MeshFilter, List<ExistingFixtureRefinement.Island>>();
            var plans = new List<ExistingFixtureRefinement.Plan>();
            var originals = new Dictionary<Mesh, Mesh>();
            var results = new Dictionary<Mesh, Mesh>();
            var log = new StringBuilder();

            try
            {
                plans = BuildPlans(scene, cache);
                if (!File.Exists(Output + "/WhiteParty_DjBooth_before.png")) Capture("before");

                foreach (var group in plans.GroupBy(p => p.filter))
                {
                    var groupPlans = group.ToArray();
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
                    throw new InvalidOperationException("Wave 2 prop refinement changed scene hierarchy or gameplay components");

                AssetDatabase.SaveAssets();
                if (!File.ReadAllBytes(ScenePath).SequenceEqual(sceneBytes))
                    throw new InvalidOperationException("CristalLake.unity file bytes changed during mesh-only refinement");

                log.AppendLine($"PASS: Updated {results.Count} persisted mesh assets ({plans.Count} fixture plans) in place. All unrelated triangles verified byte-for-byte via SHA-256. Scene hierarchy, colliders, lights, and network state unchanged.");
                File.WriteAllText(Output + "/verification.txt", log.ToString());
                Debug.Log("[ExistingCristalLakeWave2Refinement] PASS: " + results.Count + " mesh assets refined.");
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

            Capture("saved");

            if (ExistingArtRefinement.Structure(scene) != structure || ExistingArtRefinement.Gameplay(scene) != gameplay)
                throw new InvalidOperationException("Saved review changed scene or gameplay state");

            File.AppendAllText(Output + "/verification.txt", "Fresh-process saved-asset render and unchanged scene/gameplay checks PASS.\n");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        static void Capture(string phase)
        {
            float rFloor = CristalLakeLayout.RangerFloor;
            float cFloor = CristalLakeLayout.CabinFloor;
            float lFloor = CristalLakeLayout.LodgeFloor;
            float c1z = CristalLakeLayout.Cabins[0].z; // THE HIT FACTORY (z = 27)

            // 1. White Party Marquee: DJ booth facade, dual-CDJ + mixer console, laptop & dual PA stacks
            ExistingArtRefinement.CaptureTo(
                new Vector3(-1.15f, 1.48f, 59.85f),
                new Vector3(.10f, .82f, 61.95f),
                $"{Output}/WhiteParty_DjBooth_{phase}.png", 54f);
            ExistingArtRefinement.CaptureTo(
                new Vector3(-.15f, 1.62f, 62.65f),
                new Vector3(.15f, 1.12f, 61.80f),
                $"{Output}/WhiteParty_DjDecks_Closeup_{phase}.png", 48f);

            // 2. Lodge Control Room: synthesizer on X-stand, producer chair & studio boom mic stand
            ExistingArtRefinement.CaptureTo(
                new Vector3(-11.45f, lFloor + 1.32f, 74.35f),
                new Vector3(-13.05f, lFloor + .72f, 75.60f),
                $"{Output}/Lodge_ControlRoom_Synth_{phase}.png", 48f);
            ExistingArtRefinement.CaptureTo(
                new Vector3(-9.15f, lFloor + 1.18f, 74.60f),
                new Vector3(-10.50f, lFloor + .68f, 75.70f),
                $"{Output}/Lodge_ControlRoom_ProducerChair_{phase}.png", 46f);
            ExistingArtRefinement.CaptureTo(
                new Vector3(-10.25f, lFloor + 1.48f, 71.35f),
                new Vector3(-9.05f, lFloor + 1.05f, 72.30f),
                $"{Output}/Lodge_ControlRoom_BoomMic_{phase}.png", 48f);

            // 3. Studio Cabin: synthesizer & producer chair
            ExistingArtRefinement.CaptureTo(
                new Vector3(88.65f, cFloor + 1.32f, c1z + 1.25f),
                new Vector3(90.15f, cFloor + .72f, c1z + .10f),
                $"{Output}/Cabin1_Synth_And_Chair_{phase}.png", 52f);

            // 4. Production Village: broadcast tripod camera & folding director's chairs
            float camY = CristalLakeBuilder.Height(30f, 70f);
            ExistingArtRefinement.CaptureTo(
                new Vector3(28.65f, camY + 1.55f, 68.85f),
                new Vector3(30.0f, camY + 1.15f, 70.0f),
                $"{Output}/ProdVillage_TripodCamera_{phase}.png", 46f);
            float dirY = CristalLakeBuilder.Height(37.2f, 77.2f);
            ExistingArtRefinement.CaptureTo(
                new Vector3(36.35f, dirY + 1.25f, 75.25f),
                new Vector3(37.20f, dirY + .52f, 77.20f),
                $"{Output}/ProdVillage_DirectorsChairs_{phase}.png", 48f);

            // 5. Lodge Great Room: grand piano keybed & 4 swivel bar stools
            ExistingArtRefinement.CaptureTo(
                new Vector3(3.85f, lFloor + 1.22f, 73.55f),
                new Vector3(4.60f, lFloor + .80f, 74.45f),
                $"{Output}/Lodge_GrandPiano_Keys_{phase}.png", 44f);
            ExistingArtRefinement.CaptureTo(
                new Vector3(-6.85f, lFloor + 1.15f, 75.05f),
                new Vector3(-4.50f, lFloor + .52f, 76.50f),
                $"{Output}/Lodge_BarStools_{phase}.png", 50f);

            // 6. Lodge Kitchen: pro range + spider grates + stockpot, drip coffee maker + carafe, microwave & sink + gooseneck faucet
            ExistingArtRefinement.CaptureTo(
                new Vector3(9.45f, lFloor + 1.52f, 75.85f),
                new Vector3(10.55f, lFloor + .78f, 77.30f),
                $"{Output}/Lodge_Kitchen_RangeAndStockpot_{phase}.png", 48f);
            ExistingArtRefinement.CaptureTo(
                new Vector3(7.95f, lFloor + 1.38f, 76.55f),
                new Vector3(8.55f, lFloor + 1.08f, 77.40f),
                $"{Output}/Lodge_Kitchen_CoffeeMaker_{phase}.png", 42f);
            ExistingArtRefinement.CaptureTo(
                new Vector3(11.95f, lFloor + 1.48f, 76.10f),
                new Vector3(13.05f, lFloor + 1.05f, 76.55f),
                $"{Output}/Lodge_Kitchen_SinkAndMicrowave_{phase}.png", 52f);

            // 7. Lodge Bunk Room & Ranger Station: writer's laptop, timber desk chairs & camp footlocker
            ExistingArtRefinement.CaptureTo(
                new Vector3(8.65f, lFloor + 1.25f, 82.85f),
                new Vector3(9.70f, lFloor + .72f, 84.05f),
                $"{Output}/Lodge_BunkRoom_LaptopAndChair_{phase}.png", 48f);
            ExistingArtRefinement.CaptureTo(
                new Vector3(11.65f, lFloor + .92f, 78.45f),
                new Vector3(13.20f, lFloor + .22f, 78.82f),
                $"{Output}/Lodge_BunkRoom_Footlocker_{phase}.png", 46f);
            ExistingArtRefinement.CaptureTo(
                new Vector3(-43.15f, rFloor + 1.18f, -79.55f),
                new Vector3(-44.20f, rFloor + .58f, -80.85f),
                $"{Output}/Ranger_DeskChair_{phase}.png", 48f);
        }
    }
}
#endif
