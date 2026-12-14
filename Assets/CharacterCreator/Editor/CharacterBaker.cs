using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SlopCreator.CharacterCreator;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace SlopCreator.Characters.Editor
{
    /// <summary>
    /// Phase 6: bakes any <see cref="CharacterRecipe"/> into a standalone, drop-in-any-scene Unity prefab under
    /// <c>Assets/CharacterCreator/Baked/&lt;id&gt;/</c> (gitignored like all assets derived from the purchased meshes).
    /// <list type="bullet">
    /// <item>Freezes all static face, body and personal-face blendshapes into baked Mesh assets, keeping only runtime
    /// animation blendshapes (52 ARKit lip-sync shapes + optional <c>Anim*</c> expressions).</item>
    /// <item>Compensates <c>eyeBlinkLeft/Right</c> when lid-aperture shapes are baked in so blinks still close cleanly.</item>
    /// <item>Bakes every <see cref="MaterialPropertyBlock"/> override (skin tone, lips, sheen, painted hair/fades, eye iris,
    /// hair/beard tint) into dedicated Material assets and exports any active decal RenderTextures as linear PNG assets,
    /// so the baked prefab renders identically in Edit mode and Play mode with zero runtime decal-baking or MPB cost.</item>
    /// <item>Strips inactive parts and creator-only components, keeps the Humanoid <see cref="Animator"/> and
    /// <see cref="CharacterBlendshapes"/> for lip sync, and sets up a 2-level <see cref="LODGroup"/>.</item>
    /// </list>
    /// </summary>
    [InitializeOnLoad]
    public static class CharacterBaker
    {
        public const string DefaultBakedRoot = "Assets/CharacterCreator/Baked";
        const string HairLibraryPath = CharacterImportPostprocessor.Root + "HairLibrary.asset";

        static readonly HashSet<string> ArkitShapes = new HashSet<string>(StringComparer.Ordinal)
        {
            "browDownLeft", "browDownRight", "browInnerUp", "browOuterUpLeft", "browOuterUpRight",
            "cheekPuff", "cheekSquintLeft", "cheekSquintRight",
            "eyeBlinkLeft", "eyeBlinkRight", "eyeLookDownLeft", "eyeLookDownRight",
            "eyeLookInLeft", "eyeLookInRight", "eyeLookOutLeft", "eyeLookOutRight",
            "eyeLookUpLeft", "eyeLookUpRight", "eyeSquintLeft", "eyeSquintRight",
            "eyeWideLeft", "eyeWideRight",
            "jawForward", "jawLeft", "jawOpen", "jawRight",
            "mouthClose", "mouthDimpleLeft", "mouthDimpleRight", "mouthFrownLeft", "mouthFrownRight",
            "mouthFunnel", "mouthLeft", "mouthLowerDownLeft", "mouthLowerDownRight",
            "mouthPressLeft", "mouthPressRight", "mouthPucker", "mouthRight",
            "mouthRollLower", "mouthRollUpper", "mouthShrugLower", "mouthShrugUpper",
            "mouthSmileLeft", "mouthSmileRight", "mouthStretchLeft", "mouthStretchRight",
            "mouthUpperUpLeft", "mouthUpperUpRight",
            "noseSneerLeft", "noseSneerRight", "tongueOut",
        };

        public sealed class Options
        {
            public string outputRoot = DefaultBakedRoot;
            public bool keepExpressions = true;
            public bool addLodGroup = true;
        }

        public sealed class Result
        {
            public string folder;
            public string prefabPath;
            public GameObject prefab;
            public int rendererCount;
            public int staticShapesFrozen;
            public int animationShapesKept;
            public int materialCount;
            public int textureCount;
        }

        static CharacterBaker()
        {
            CharacterCreatorController.BakeHandler = recipe => Bake(recipe)?.prefabPath;
        }

        [MenuItem("Slop Creator/Bake Selected Recipe to Prefab", priority = 25)]
        public static void BakeSelectedMenu()
        {
            var ta = Selection.activeObject as TextAsset;
            if (ta == null)
            {
                EditorUtility.DisplayDialog("Bake Character Prefab",
                    "Select a character recipe .json file in Assets/CharacterCreator/Presets/ (or open Slop Creator > Character Creator Window).", "OK");
                return;
            }
            var recipes = CharacterCreatorController.ParseRecipes(ta.text);
            if (recipes.Count == 0)
            {
                EditorUtility.DisplayDialog("Bake Character Prefab", "The selected TextAsset does not contain any CharacterRecipe.", "OK");
                return;
            }
            var res = Bake(recipes[0]);
            if (res?.prefab != null)
            {
                EditorGUIUtility.PingObject(res.prefab);
                Selection.activeObject = res.prefab;
            }
        }

        /// <summary>Batch entry: -bakeRecipe &lt;json&gt; [-bakeOut &lt;assetFolder&gt;] [-bakeCompare &lt;png&gt;].</summary>
        public static void Batch()
        {
            int code = 0;
            try
            {
                var args = Environment.GetCommandLineArgs();
                string Arg(string k) { int i = Array.IndexOf(args, k); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
                string recipeFile = Arg("-bakeRecipe") ?? throw new ArgumentException("-bakeRecipe <json> missing");
                var recipes = CharacterCreatorController.ParseRecipes(File.ReadAllText(recipeFile).TrimStart('﻿'));
                if (recipes.Count == 0) throw new Exception("No recipes in " + recipeFile);
                var opts = new Options();
                var outRoot = Arg("-bakeOut");
                if (!string.IsNullOrEmpty(outRoot)) opts.outputRoot = outRoot;
                var results = new List<(CharacterRecipe recipe, Result baked)>();
                foreach (var r in recipes) results.Add((r, Bake(r, opts)));
                string comparePng = Arg("-bakeCompare");
                if (!string.IsNullOrEmpty(comparePng)) RenderComparisonSheet(results, comparePng);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                code = 1;
            }
            EditorApplication.Exit(code);
        }

        /// <summary>End-to-end automated QA: renders all 10 FemaleFaceTypes into <c>work/previews/female_face_types.png</c>
        /// AND bakes a male (beard + decals + sliders) + female (braids + female face type + decals) prefab, verifies
        /// structural invariants and live-vs-baked pixel RMS, and writes <c>work/previews/bake_verify.png</c>.</summary>
        public static void VerifyAllBatch()
        {
            int code = 0;
            try
            {
                string repoRoot = Directory.GetParent(Application.dataPath)!.Parent!.FullName;

                // 1) Render all 10 FemaleFaceTypes side-by-side (5 cols x 2 rows) for visual inspection
                var femaleRecipes = new List<CharacterRecipe>();
                foreach (var ft in CreatorCatalog.FemaleFaceTypes)
                {
                    var r = CharacterCreatorController.DefaultRecipe("Female");
                    r.id = "female_" + ft.id;
                    r.displayName = ft.label;
                    r.hair.style = "ponytail_sleek"; // pulls hair off the face so every contour, jaw, brow and cheek is clear
                    CreatorCatalog.ApplyPaintedDefaults(r.hair, r.hair.style);
                    r.shapes.RemoveAll(s => CreatorCatalog.FaceTypeShapes.Contains(s.name));
                    foreach (var kv in CreatorCatalog.FaceTypeValues(ft, "Female"))
                        if (kv.Value > 0f) r.shapes.Add(new ShapeValue { name = kv.Key, value = kv.Value });
                    femaleRecipes.Add(r);
                }
                string ftDir = Path.Combine(repoRoot, "work", "female_face_types");
                Directory.CreateDirectory(ftDir);
                for (int i = 0; i < femaleRecipes.Count; i++)
                    File.WriteAllText(Path.Combine(ftDir, $"{i:00}_{femaleRecipes[i].id}.json"), femaleRecipes[i].ToJson(true));
                // Render with PhotoMatchPreview in a 5-column face grid (3000 x 1440)
                RenderFaceTypeGrid(femaleRecipes, Path.Combine(repoRoot, "work", "previews", "female_face_types.png"), 5);

                // 2) Bake 2 rich test characters (Male with full beard + 3D waves + decals + sliders; Female with braids + sculpted face + decals)
                var lineup = PresetImport.Lineup();
                var male = CharacterCreatorController.Clone(lineup.First(r => r.id == "dre"));
                male.id = "qa_baked_dre";
                male.displayName = "Dre Baked";
                BeardStyles.ApplyTo(male.beard, "full");
                male.decals.Add(new DecalSetting { id = "script_blessed", placement = "neck_right" });
                male.decals.Add(new DecalSetting { id = "scar_brow_slash", placement = "brow_left" });

                var female = CharacterCreatorController.Clone(lineup.First(r => r.id == "kiara"));
                female.id = "qa_baked_kiara";
                female.displayName = "Kiara Baked";
                female.shapes.RemoveAll(s => CreatorCatalog.FaceTypeShapes.Contains(s.name));
                foreach (var kv in CreatorCatalog.FaceTypeValues(CreatorCatalog.FemaleFaceType("sculpted"), "Female"))
                    if (kv.Value > 0f) female.shapes.Add(new ShapeValue { name = kv.Key, value = kv.Value });
                female.decals.Add(new DecalSetting { id = "icon_undereye_stars", placement = "under_eye_left" });

                var opts = new Options { outputRoot = DefaultBakedRoot + "/_QA" };
                var bakedMale = Bake(male, opts);
                var bakedFemale = Bake(female, opts);

                VerifyBakedPrefab(bakedMale, "Male", expectDecalTexture: true);
                VerifyBakedPrefab(bakedFemale, "Female", expectDecalTexture: true);

                float rms = RenderComparisonSheet(new[] { (male, bakedMale), (female, bakedFemale) },
                    Path.Combine(repoRoot, "work", "previews", "bake_verify.png"));
                Debug.Log($"[CharacterBaker] QA max live-vs-baked RMS = {rms:0.0000}");
                if (rms > 0.025f) throw new Exception($"Live vs baked visual mismatch too high: RMS {rms:0.0000}");

                // Clean up temporary QA baked folder so Assets stays tidy
                AssetDatabase.DeleteAsset(DefaultBakedRoot + "/_QA");
                AssetDatabase.Refresh();
                Debug.Log("[CharacterBaker] VerifyAllBatch PASSED");
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                code = 1;
            }
            EditorApplication.Exit(code);
        }

        static void VerifyBakedPrefab(Result res, string bodyType, bool expectDecalTexture)
        {
            if (res == null || res.prefab == null) throw new Exception($"{bodyType}: baked prefab is null");
            var anim = res.prefab.GetComponent<Animator>();
            if (anim == null || anim.avatar == null || !anim.avatar.isHuman) throw new Exception($"{bodyType}: baked prefab lost Humanoid avatar");
            if (res.prefab.GetComponent<CharacterAppearance>() != null) throw new Exception($"{bodyType}: CharacterAppearance not stripped");
            if (res.prefab.GetComponent<CharacterDecals>() != null) throw new Exception($"{bodyType}: CharacterDecals not stripped");
            if (res.prefab.GetComponent<PersonalFace>() != null) throw new Exception($"{bodyType}: PersonalFace not stripped");
            if (res.prefab.GetComponent<LODGroup>() == null) throw new Exception($"{bodyType}: LODGroup missing");
            if (res.prefab.GetComponent<CharacterBlendshapes>() == null) throw new Exception($"{bodyType}: CharacterBlendshapes missing");
            if (res.prefab.GetComponent<CharacterRig>() == null || res.prefab.GetComponent<SlopCreator.LipSync.FaceRig>() == null)
                throw new Exception($"{bodyType}: baked prefab lost its animation rig (CharacterRig / FaceRig)");
            bool poseShapes = res.prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true).Any(r => r.sharedMesh != null &&
                Enumerable.Range(0, r.sharedMesh.blendShapeCount).Any(i => GarmentPose.Drives(CharacterBlendshapes.CleanName(r.sharedMesh.GetBlendShapeName(i)))));
            if (poseShapes && res.prefab.GetComponent<GarmentPose>() == null)
                throw new Exception($"{bodyType}: baked clothes kept their pose correctives but GarmentPose is gone");
            if (res.staticShapesFrozen <= 0) throw new Exception($"{bodyType}: expected static shapes to be frozen");
            if (expectDecalTexture && res.textureCount <= 0) throw new Exception($"{bodyType}: expected baked decal textures");
            var bodySmr = res.prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(r => r.name == "Body");
            if (bodySmr == null || bodySmr.sharedMesh == null) throw new Exception($"{bodyType}: Body SMR missing");
            int bs = bodySmr.sharedMesh.blendShapeCount;
            if (bs < 52 || bs > 90) throw new Exception($"{bodyType}: unexpected baked Body blendshape count {bs} (expected 52..90)");
            for (int i = 0; i < bs; i++)
            {
                string n = CharacterBlendshapes.CleanName(bodySmr.sharedMesh.GetBlendShapeName(i));
                if (!IsAnimationShape(n, true)) throw new Exception($"{bodyType}: static blendshape '{n}' leaked into baked Body mesh");
            }
            foreach (var smr in res.prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (smr.sharedMesh == null) throw new Exception($"{bodyType}: {smr.name} has null mesh");
                if (smr.sharedMaterials.Any(m => m == null)) throw new Exception($"{bodyType}: {smr.name} has null material");
            }
            Debug.Log($"[CharacterBaker] verified {bodyType}: {res.rendererCount} parts, Body blendshapes={bs}, frozen={res.staticShapesFrozen}, mats={res.materialCount}, tex={res.textureCount}");
        }

        static void RenderFaceTypeGrid(List<CharacterRecipe> recipes, string pngPath, int cols)
        {
            ShaderUtil.allowAsyncCompilation = false;
            if (!File.Exists(CharacterCreatorSceneBuilder.ScenePath)) CharacterCreatorSceneBuilder.Build();
            using var shadows = new CharacterPipeline.PortraitShadows(StudioRenderQuality.PortraitShadowDistance);
            var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene(CharacterCreatorSceneBuilder.ScenePath,
                UnityEditor.SceneManagement.OpenSceneMode.Single);
            var creator = Object.FindAnyObjectByType<CharacterCreatorController>();
            var studio = Object.FindAnyObjectByType<StudioCameraController>();
            var lib = AssetDatabase.LoadAssetAtPath<HairLibrary>(HairLibraryPath);
            var cam = studio.Camera;
            studio.leftInset = 0f;
            int rows = (recipes.Count + cols - 1) / cols;
            const int cw = 480, ch = 580;
            string outPath = Path.GetFullPath(pngPath);
            Directory.CreateDirectory(Path.GetDirectoryName(outPath)!);
            string tmp = Path.Combine(Path.GetDirectoryName(outPath)!, "_ft_cell.png");
            var sheet = new Texture2D(cw * cols, ch * rows, TextureFormat.RGB24, false);
            CharacterPipeline.Snap(cam, 64, 64, tmp);
            var spot = creator.characterSpot != null ? creator.characterSpot : creator.transform;
            for (int i = 0; i < recipes.Count; i++)
            {
                var r = recipes[i];
                var prefab = r.bodyType == "Female" ? creator.femalePrefab : creator.malePrefab;
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                go.transform.SetPositionAndRotation(spot.position, spot.rotation);
                CharacterRecipeApplier.Apply(go, r, lib);
                CreatorPose.Relax(go);
                studio.target = go.transform;
                studio.Reframe();
                studio.SnapTo(StudioShot.FaceCloseUp);
                studio.UpdateProjection(cw / (float)ch);
                CharacterPipeline.Snap(cam, cw, ch, tmp);
                var px = LoadPixels(tmp);
                int gx = (i % cols) * cw, gy = (rows - 1 - i / cols) * ch;
                sheet.SetPixels(gx, gy, cw, ch, px);
                Object.DestroyImmediate(go);
            }
            sheet.Apply();
            File.WriteAllBytes(outPath, sheet.EncodeToPNG());
            Object.DestroyImmediate(sheet);
            if (File.Exists(tmp)) File.Delete(tmp);
            cam.ResetProjectionMatrix();
            Debug.Log($"[CharacterBaker] wrote {outPath} ({recipes.Count} faces)");
        }

        public static bool IsAnimationShape(string cleanName, bool keepExpressions) =>
            ArkitShapes.Contains(cleanName) || (keepExpressions && cleanName.StartsWith("Anim", StringComparison.Ordinal));

        /// <summary>Shapes a baked mesh keeps (2026-12-07): face animation (ARKit, Anim*) and the cloth pose correctives GarmentPose
        /// drives from the limbs (sleeves, waistbands, seat, crouch, layered hems). Frozen at the creator's pose, a baked character's
        /// clothes tore and let the skin through in every walk.</summary>
        public static bool KeepShape(string cleanName, bool keepExpressions) =>
            IsAnimationShape(cleanName, keepExpressions) || GarmentPose.Drives(cleanName) || CharacterRig.Drives(cleanName);

        /// <summary>Bake <paramref name="recipe"/> into a standalone prefab + meshes + materials + baked decal maps.</summary>
        public static Result Bake(CharacterRecipe recipe, Options options = null)
        {
            if (recipe == null) throw new ArgumentNullException(nameof(recipe));
            options ??= new Options();
            var copy = CharacterCreatorController.Clone(recipe);
            string bodyType = copy.bodyType == "Female" ? "Female" : "Male";
            var basePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(CharacterPipeline.PrefabPath(bodyType));
            if (basePrefab == null) throw new InvalidOperationException($"Base {bodyType} prefab not found. Run tools\\build_characters.ps1 first.");
            var hairLib = AssetDatabase.LoadAssetAtPath<HairLibrary>(HairLibraryPath);

            string slug = CreatorCatalog.Slug(string.IsNullOrEmpty(copy.id) ? copy.displayName : copy.id);
            string outRoot = options.outputRoot.TrimEnd('/');
            string charDir = $"{outRoot}/{slug}";
            string meshDir = $"{charDir}/Meshes";
            string matDir = $"{charDir}/Materials";
            string texDir = $"{charDir}/Textures";

            EnsureFolderPath(outRoot);
            if (AssetDatabase.IsValidFolder(charDir)) AssetDatabase.DeleteAsset(charDir);
            EnsureFolderPath(meshDir);
            EnsureFolderPath(matDir);
            EnsureFolderPath(texDir);

            var instance = (GameObject)PrefabUtility.InstantiatePrefab(basePrefab);
            instance.name = string.IsNullOrWhiteSpace(copy.displayName) ? slug : copy.displayName.Trim();
            // NOT HideAndDontSave before Apply (2026-12-07): a DontSave object is in no scene, and CharacterDecals, PersonalFace,
            // CharacterStyle and BeardCards do nothing outside a scene (they guard prefab assets that way), so baked characters lost
            // their tattoos, photo skin, personal face, anime face and beard thinning. Hidden once the recipe is applied (below).
            // Keep temp bake rig well below the scene floor so it never flickers on screen if invoked during Play Mode.
            instance.transform.SetPositionAndRotation(new Vector3(0f, -1000f, 0f), Quaternion.identity);
            try
            {
                // Unpack so we can remove unused parts/components cleanly and save a standalone prefab.
                if (PrefabUtility.IsAnyPrefabInstanceRoot(instance))
                    PrefabUtility.UnpackPrefabInstance(instance, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);

                CharacterRecipeApplier.Apply(instance, copy, hairLib);
                // the skin under the clothes (SkinCover) is measured on worker threads in play mode: wait for it before baking the map
                if (instance.TryGetComponent<CharacterOutfit>(out var coverOutfit)) coverOutfit.FinishCover();

                // Export runtime decal RenderTextures (if any) to real linear PNG Texture2D assets before stripping CharacterDecals.
                Texture2D bakedDecalColor = null, bakedDecalRelief = null;
                int textureCount = 0;
                if (instance.TryGetComponent<CharacterDecals>(out var decals))
                {
                    if (decals.ColorMap != null)
                    {
                        bakedDecalColor = SaveRenderTexturePng(decals.ColorMap, $"{texDir}/DecalMap.png", true);
                        textureCount++;
                    }
                    if (decals.ReliefMap != null)
                    {
                        bakedDecalRelief = SaveRenderTexturePng(decals.ReliefMap, $"{texDir}/DecalRelief.png", true);
                        textureCount++;
                    }
                }
                instance.hideFlags = HideFlags.HideAndDontSave;

                // GPU strand hair is drawn by a runtime-only child from the hair meshes, whose card / tube submeshes it swaps to an
                // invisible material meanwhile. A baked prefab keeps the mesh hair: destroying the renderer puts the hair's own materials
                // back (before they are baked below) and removes its DontSave child (2026-12-07: baked strand hair came out bald).
                foreach (var c in instance.GetComponentsInChildren<HairStrandRenderer>(true)) Object.DestroyImmediate(c);

                // Remove inactive / disabled SkinnedMeshRenderers (e.g. hidden GoE Eyebrows, replaced built-in Beard).
                var allSmrs = instance.GetComponentsInChildren<SkinnedMeshRenderer>(true).ToList();
                var activeSmrs = new List<SkinnedMeshRenderer>();
                foreach (var smr in allSmrs)
                {
                    if (smr == null) continue;
                    if (!smr.enabled || !smr.gameObject.activeInHierarchy || smr.sharedMesh == null)
                    {
                        Object.DestroyImmediate(smr.gameObject);
                        continue;
                    }
                    activeSmrs.Add(smr);
                }

                int frozenTotal = 0, keptTotal = 0, matCount = 0;
                var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                foreach (var smr in activeSmrs)
                {
                    string safePart = UniqueName(SanitizeAssetName(smr.name), usedNames);
                    var (bakedMesh, frozen, kept, keptWeights) = BakeMesh(smr, options.keepExpressions);
                    bakedMesh.name = safePart;
                    AssetDatabase.CreateAsset(bakedMesh, $"{meshDir}/{safePart}.asset");
                    smr.sharedMesh = bakedMesh;
                    for (int i = 0; i < keptWeights.Count; i++)
                        smr.SetBlendShapeWeight(i, keptWeights[i]);
                    frozenTotal += frozen;
                    keptTotal += kept;

                    // Bake each material slot: read both the renderer-wide MPB (Hair/Brows/Lashes/Beard) and per-slot MPB (Body/Eyes).
                    var rendererMpb = new MaterialPropertyBlock();
                    smr.GetPropertyBlock(rendererMpb);
                    var sharedMats = smr.sharedMaterials;
                    var bakedMats = new Material[sharedMats.Length];
                    for (int slot = 0; slot < sharedMats.Length; slot++)
                    {
                        var srcMat = sharedMats[slot];
                        if (srcMat == null) continue;
                        var slotMpb = new MaterialPropertyBlock();
                        smr.GetPropertyBlock(slotMpb, slot);
                        var bakedMat = BakeMaterial(srcMat, rendererMpb, slotMpb, bakedDecalColor, bakedDecalRelief, texDir, ref textureCount);
                        string matName = $"{safePart}_m{slot}_{SanitizeAssetName(srcMat.name)}";
                        bakedMat.name = matName;
                        AssetDatabase.CreateAsset(bakedMat, $"{matDir}/{matName}.mat");
                        bakedMats[slot] = bakedMat;
                        matCount++;
                    }
                    smr.sharedMaterials = bakedMats;
                    // Clear runtime MaterialPropertyBlocks on the renderer now that overrides live in the baked Material assets.
                    smr.SetPropertyBlock(null);
                    for (int slot = 0; slot < bakedMats.Length; slot++) smr.SetPropertyBlock(null, slot);
                }

                // the weights as baked: taking the creator's components off below must not change them (CharacterStyle's OnDisable
                // takes the anime face offsets off the kept ARKit shapes)
                var bakedWeights = new List<(SkinnedMeshRenderer smr, float[] w)>();
                foreach (var smr in activeSmrs)
                {
                    if (smr == null || smr.sharedMesh == null) continue;
                    var w = new float[smr.sharedMesh.blendShapeCount];
                    for (int i = 0; i < w.Length; i++) w[i] = smr.GetBlendShapeWeight(i);
                    bakedWeights.Add((smr, w));
                }

                // Strip creator-only runtime authoring components while keeping Animator (Humanoid avatar) & CharacterBlendshapes.
                // Also the ones that would do their work again on the baked meshes (2026-12-07): CharacterStyle (the anime face and
                // offsets are frozen into the meshes and its toon values into the materials: it would add them a second time),
                // NecklaceFit (it drives the NeckLift* shapes, frozen out of the baked meshes). GarmentPose stays (2026-12-07): the
                // ClothPose* correctives it drives are kept in the baked meshes, weighted with the body values as baked.
                // CharacterOutfit stays with an outfit (HatHairClip follows the head through it), HairSway for the mesh hair,
                // CharacterRig (twist bones) and FaceRig (eye-bone turns, face clips on every part) for any animation.
                if (instance.TryGetComponent<GarmentPose>(out var garmentPose))
                    garmentPose.FreezeBody(instance.GetComponent<CharacterBlendshapes>());
                DestroyComponent<CharacterStyle>(instance);
                DestroyComponent<NecklaceFit>(instance);
                DestroyComponent<PersonalFace>(instance);
                DestroyComponent<CharacterDecals>(instance);
                DestroyComponent<CharacterAppearance>(instance);
                DestroyComponent<CharacterParts>(instance);
                DestroyComponent<ClothLod>(instance);
                FarShapes.RestoreAll(instance);
                DestroyComponent<FarShapes>(instance);
                foreach (var c in instance.GetComponentsInChildren<HairFarLodTag>(true)) Object.DestroyImmediate(c); // far hair levels: baked prefabs keep the whole mesh
                foreach (var c in instance.GetComponentsInChildren<BeardCards>(true)) Object.DestroyImmediate(c);
                foreach (var c in instance.GetComponentsInChildren<OwnedMesh>(true)) Object.DestroyImmediate(c);
                if (copy.outfit == null || copy.outfit.Count == 0)
                    DestroyComponent<CharacterOutfit>(instance);

                // Ensure CharacterBlendshapes stays on the prefab so LipSyncPlayer and runtime expressions work out of the box.
                if (instance.TryGetComponent<CharacterBlendshapes>(out var bs)) bs.Build(true);
                foreach (var (smr, w) in bakedWeights)
                    if (smr != null && smr.sharedMesh != null && smr.sharedMesh.blendShapeCount == w.Length)
                        for (int i = 0; i < w.Length; i++) smr.SetBlendShapeWeight(i, w[i]);

                // Optional 2-level LODGroup: LOD0 = full character, LOD1 = omits tiny interior/lash meshes at distance.
                if (options.addLodGroup && activeSmrs.Count > 0)
                {
                    var lodGroup = instance.TryGetComponent<LODGroup>(out var existingLod) ? existingLod : instance.AddComponent<LODGroup>();
                    var lod0 = activeSmrs.Cast<Renderer>().ToArray();
                    var lod1 = activeSmrs.Where(r => !IsCloseUpOnly(r.name)).Cast<Renderer>().ToArray();
                    if (lod1.Length == 0) lod1 = lod0;
                    lodGroup.SetLODs(new[]
                    {
                        new LOD(0.18f, lod0),
                        new LOD(0.02f, lod1),
                    });
                    lodGroup.RecalculateBounds();
                }

                // Reset to origin and normal hideFlags before saving the prefab asset.
                instance.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                instance.hideFlags = HideFlags.None;

                // Save a copy of the recipe JSON alongside the baked prefab for reference.
                string recipeAssetPath = $"{charDir}/{slug}_recipe.json";
                File.WriteAllText(Path.GetFullPath(recipeAssetPath), copy.ToJson(true));

                string prefabPath = $"{charDir}/{slug}.prefab";
                var prefab = PrefabUtility.SaveAsPrefabAsset(instance, prefabPath);
                AssetDatabase.SaveAssets();
                if (Application.isPlaying)
                {
                    // Avoid full AssetDatabase.Refresh() during Play Mode, which can trigger reimports/domain reload mid-frame.
                    AssetDatabase.ImportAsset(recipeAssetPath, ImportAssetOptions.Default);
                }
                else
                {
                    AssetDatabase.Refresh();
                }

                Debug.Log($"[CharacterBaker] baked {prefabPath}: {activeSmrs.Count} parts, {frozenTotal} static shapes frozen, " +
                          $"{keptTotal} anim shapes kept, {matCount} materials, {textureCount} baked textures");

                return new Result
                {
                    folder = charDir,
                    prefabPath = prefabPath,
                    prefab = prefab,
                    rendererCount = activeSmrs.Count,
                    staticShapesFrozen = frozenTotal,
                    animationShapesKept = keptTotal,
                    materialCount = matCount,
                    textureCount = textureCount,
                };
            }
            finally
            {
                Object.DestroyImmediate(instance);
            }
        }

        static bool IsCloseUpOnly(string partName) =>
            partName.StartsWith("Lashes:", StringComparison.Ordinal) ||
            partName == "TeethUpper" || partName == "TeethLower" || partName == "Tongue";

        static void DestroyComponent<T>(GameObject go) where T : Component
        {
            if (go.TryGetComponent<T>(out var comp)) Object.DestroyImmediate(comp);
        }

        /// <summary>Freeze static blendshapes into base vertices/normals/tangents and keep only animation blendshapes.</summary>
        static (Mesh mesh, int frozen, int kept, List<float> keptWeights) BakeMesh(SkinnedMeshRenderer smr, bool keepExpressions)
        {
            var src = smr.sharedMesh;
            int vCount = src.vertexCount;
            var verts = src.vertices;
            var norms = src.normals;
            var tangs = src.tangents;
            bool hasNorms = norms != null && norms.Length == vCount;
            bool hasTangs = tangs != null && tangs.Length == vCount;

            var dv = new Vector3[vCount];
            var dn = new Vector3[vCount];
            var dt = new Vector3[vCount];

            // Accumulate baked LidAperture deltas so we can counter-compensate eyeBlinkLeft/Right (blinks still close cleanly).
            Vector3[] lidApVert = null, lidApNorm = null, lidApTang = null;
            bool anyFrozen = false;
            int frozenCount = 0;

            for (int i = 0; i < src.blendShapeCount; i++)
            {
                string clean = CharacterBlendshapes.CleanName(src.GetBlendShapeName(i));
                if (KeepShape(clean, keepExpressions)) continue;
                frozenCount++;
                float w = smr.GetBlendShapeWeight(i) * 0.01f;
                if (Mathf.Abs(w) < 1e-5f) continue;

                int frame = src.GetBlendShapeFrameCount(i) - 1;
                if (frame < 0) continue;
                src.GetBlendShapeFrameVertices(i, frame, dv, dn, dt);
                anyFrozen = true;
                bool isLidAperture = CharacterBlendshapes.LidAperture.Contains(clean);
                if (isLidAperture && lidApVert == null)
                {
                    lidApVert = new Vector3[vCount];
                    lidApNorm = new Vector3[vCount];
                    lidApTang = new Vector3[vCount];
                }
                for (int v = 0; v < vCount; v++)
                {
                    verts[v] += dv[v] * w;
                    if (hasNorms) norms[v] += dn[v] * w;
                    if (hasTangs)
                    {
                        tangs[v].x += dt[v].x * w;
                        tangs[v].y += dt[v].y * w;
                        tangs[v].z += dt[v].z * w;
                    }
                    if (isLidAperture)
                    {
                        lidApVert[v] += dv[v] * w;
                        lidApNorm[v] += dn[v] * w;
                        lidApTang[v] += dt[v] * w;
                    }
                }
            }

            if (anyFrozen)
            {
                if (hasNorms)
                    for (int v = 0; v < vCount; v++)
                        if (norms[v].sqrMagnitude > 1e-10f) norms[v].Normalize();
                if (hasTangs)
                    for (int v = 0; v < vCount; v++)
                    {
                        var t = new Vector3(tangs[v].x, tangs[v].y, tangs[v].z);
                        if (t.sqrMagnitude > 1e-10f) t.Normalize();
                        tangs[v] = new Vector4(t.x, t.y, t.z, tangs[v].w);
                    }
            }

            var dst = new Mesh
            {
                indexFormat = src.indexFormat,
                vertices = verts,
            };
            if (hasNorms) dst.normals = norms;
            if (hasTangs) dst.tangents = tangs;
            if (src.colors != null && src.colors.Length == vCount) dst.colors = src.colors;
            for (int ch = 0; ch < 8; ch++)
            {
                var attr = VertexAttribute.TexCoord0 + ch;
                if (!src.HasVertexAttribute(attr)) continue;
                int dim = src.GetVertexAttributeDimension(attr);
                if (dim == 2)
                {
                    var uvs = new List<Vector2>();
                    src.GetUVs(ch, uvs);
                    if (uvs.Count == vCount) dst.SetUVs(ch, uvs);
                }
                else if (dim == 3)
                {
                    var uvs = new List<Vector3>();
                    src.GetUVs(ch, uvs);
                    if (uvs.Count == vCount) dst.SetUVs(ch, uvs);
                }
                else if (dim == 4)
                {
                    var uvs = new List<Vector4>();
                    src.GetUVs(ch, uvs);
                    if (uvs.Count == vCount) dst.SetUVs(ch, uvs);
                }
            }
            dst.subMeshCount = src.subMeshCount;
            for (int sub = 0; sub < src.subMeshCount; sub++)
                dst.SetTriangles(src.GetTriangles(sub), sub);
            dst.boneWeights = src.boneWeights;
            dst.bindposes = src.bindposes;

            // Keep only runtime animation blendshapes (ARKit 52 + optional Anim* expressions).
            var keptWeights = new List<float>();
            for (int i = 0; i < src.blendShapeCount; i++)
            {
                string clean = CharacterBlendshapes.CleanName(src.GetBlendShapeName(i));
                if (!KeepShape(clean, keepExpressions)) continue;
                int frames = src.GetBlendShapeFrameCount(i);
                bool compensateBlink = lidApVert != null && (clean == "eyeBlinkLeft" || clean == "eyeBlinkRight");
                for (int f = 0; f < frames; f++)
                {
                    float fw = src.GetBlendShapeFrameWeight(i, f);
                    src.GetBlendShapeFrameVertices(i, f, dv, dn, dt);
                    if (compensateBlink && f == frames - 1)
                    {
                        for (int v = 0; v < vCount; v++)
                        {
                            dv[v] -= lidApVert[v] * 0.5f;
                            dn[v] -= lidApNorm[v] * 0.5f;
                            dt[v] -= lidApTang[v] * 0.5f;
                        }
                    }
                    dst.AddBlendShapeFrame(clean, fw, dv, dn, dt);
                }
                keptWeights.Add(smr.GetBlendShapeWeight(i));
            }
            dst.RecalculateBounds();
            return (dst, frozenCount, keptWeights.Count, keptWeights);
        }

        /// <summary>Clone <paramref name="src"/> and bake every property overridden in renderer-wide or per-slot MPBs into it.</summary>
        static Material BakeMaterial(Material src, MaterialPropertyBlock rendererMpb, MaterialPropertyBlock slotMpb,
            Texture2D bakedDecalColor, Texture2D bakedDecalRelief, string texDir, ref int textureCount)
        {
            var mat = new Material(src);
            var shader = mat.shader;
            if (shader == null) return mat;

            int propCount = shader.GetPropertyCount();
            for (int i = 0; i < propCount; i++)
            {
                string name = shader.GetPropertyName(i);
                int id = Shader.PropertyToID(name);
                var type = shader.GetPropertyType(i);
                var flags = shader.GetPropertyFlags(i);

                switch (type)
                {
                    case ShaderPropertyType.Float:
                    case ShaderPropertyType.Range:
                        if (slotMpb.HasFloat(id)) mat.SetFloat(id, slotMpb.GetFloat(id));
                        else if (rendererMpb.HasFloat(id)) mat.SetFloat(id, rendererMpb.GetFloat(id));
                        break;
                    case ShaderPropertyType.Int:
                        if (slotMpb.HasInt(id)) mat.SetInt(id, slotMpb.GetInt(id));
                        else if (slotMpb.HasFloat(id)) mat.SetFloat(id, slotMpb.GetFloat(id));
                        else if (rendererMpb.HasInt(id)) mat.SetInt(id, rendererMpb.GetInt(id));
                        else if (rendererMpb.HasFloat(id)) mat.SetFloat(id, rendererMpb.GetFloat(id));
                        break;
                    case ShaderPropertyType.Vector:
                        if (slotMpb.HasVector(id)) mat.SetVector(id, slotMpb.GetVector(id));
                        else if (rendererMpb.HasVector(id)) mat.SetVector(id, rendererMpb.GetVector(id));
                        break;
                    case ShaderPropertyType.Color:
                        bool hasSlot = slotMpb.HasVector(id) || slotMpb.HasColor(id);
                        bool hasRen = rendererMpb.HasVector(id) || rendererMpb.HasColor(id);
                        if (hasSlot || hasRen)
                        {
                            // CharacterAppearance writes LINEAR float4 via MPB.SetVector (bypassing Unity's sRGB->Linear
                            // conversion). Material color properties in Linear color space convert sRGB -> Linear on upload
                            // unless marked [HDR], so store LinearToGammaSpace per channel so the GPU receives the exact
                            // same linear float4!
                            Vector4 raw = hasSlot ? slotMpb.GetVector(id) : rendererMpb.GetVector(id);
                            bool linearUpload = QualitySettings.activeColorSpace == ColorSpace.Linear && (flags & ShaderPropertyFlags.HDR) == 0;
                            var stored = linearUpload
                                ? new Color(LinToSrgb(raw.x), LinToSrgb(raw.y), LinToSrgb(raw.z), raw.w)
                                : new Color(raw.x, raw.y, raw.z, raw.w);
                            mat.SetColor(id, stored);
                        }
                        break;
                    case ShaderPropertyType.Texture:
                        Texture tex = slotMpb.HasTexture(id) ? slotMpb.GetTexture(id)
                            : rendererMpb.HasTexture(id) ? rendererMpb.GetTexture(id)
                            : mat.GetTexture(id);
                        if (name == "_DecalMap" && bakedDecalColor != null) tex = bakedDecalColor;
                        else if (name == "_DecalRelief" && bakedDecalRelief != null) tex = bakedDecalRelief;
                        else if (name == "_SkinCoverMap" && tex is Texture2D coverMap && string.IsNullOrEmpty(AssetDatabase.GetAssetPath(coverMap)))
                        {
                            // one texel per body vertex (SkinCover): exact values, no filtering, scaling, mips or compression
                            tex = SaveCoverMap(coverMap, $"{texDir}/{SanitizeAssetName(name)}.png");
                            textureCount++;
                        }
                        else if (tex is RenderTexture rt)
                        {
                            string path = $"{texDir}/{SanitizeAssetName(name)}.png";
                            tex = SaveRenderTexturePng(rt, path, true);
                            textureCount++;
                        }
                        else if (tex is Texture2D t2d && string.IsNullOrEmpty(AssetDatabase.GetAssetPath(t2d)) && t2d != Texture2D.grayTexture &&
                                 t2d != Texture2D.whiteTexture && t2d != Texture2D.blackTexture)
                        {
                            string path = $"{texDir}/{SanitizeAssetName(name)}.png";
                            tex = SaveTexture2DPng(t2d, path, true);
                            textureCount++;
                        }
                        if (tex != null) mat.SetTexture(id, tex);
                        break;
                }
            }
            // anime style: the skull centre the toon normals bend toward is a world position of this moment (CharacterStyle keeps it
            // live); a baked prefab goes elsewhere, so it keeps the plain toon normals instead
            if (mat.HasProperty("_ToonHead")) mat.SetVector("_ToonHead", Vector4.zero);
            // the outline pass is off in the shared materials (ToonOutlineGate): a baked anime look needs it on, a realistic one never
            if (ToonOutlineGate.Capable(mat))
                mat.SetShaderPassEnabled(ToonOutlineGate.PassTag, mat.HasProperty("_Toon") && mat.GetFloat("_Toon") > 0.5f);
            return mat;
        }

        /// <summary>Inverse of Unity's sRGB -> Linear conversion, safe for multiplier channels &gt; 1 (e.g. _LipUpper).</summary>
        static float LinToSrgb(float c)
        {
            if (c <= 0f) return 0f;
            if (c <= 1f) return Mathf.LinearToGammaSpace(c);
            return Mathf.Pow(c, 1f / 2.2f);
        }

        static Texture2D SaveRenderTexturePng(RenderTexture rt, string assetPath, bool linear)
        {
            var prev = RenderTexture.active;
            Texture2D cpu = null;
            try
            {
                RenderTexture.active = rt;
                cpu = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false, linear);
                cpu.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                cpu.Apply(false, false);
                RenderTexture.active = prev;
                return SaveTexture2DPng(cpu, assetPath, linear);
            }
            finally
            {
                RenderTexture.active = prev;
                if (cpu != null) Object.DestroyImmediate(cpu);
            }
        }

        /// <summary>SkinCover's per-vertex map (RG16 at runtime: R = hidden, G = moved in) as an RGBA PNG imported point-sampled,
        /// uncompressed, unscaled, no mips.</summary>
        static Texture2D SaveCoverMap(Texture2D map, string assetPath)
        {
            string full = Path.GetFullPath(assetPath);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            var src = map.GetPixelData<byte>(0);
            int bpp = map.format == TextureFormat.RG16 ? 2 : map.format == TextureFormat.RGBA32 ? 4 : 1;
            var rgba = new Texture2D(map.width, map.height, TextureFormat.RGBA32, false, true);
            var px = new Color32[map.width * map.height];
            for (int i = 0; i < px.Length && i * bpp < src.Length; i++)
            {
                byte r = src[i * bpp], g = bpp > 1 ? src[i * bpp + 1] : (byte)0;
                px[i] = new Color32(r, g, 0, 255);
            }
            rgba.SetPixels32(px);
            rgba.Apply(false, false);
            File.WriteAllBytes(full, rgba.EncodeToPNG());
            Object.DestroyImmediate(rgba);
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
            if (AssetImporter.GetAtPath(assetPath) is TextureImporter ti)
            {
                ti.textureType = TextureImporterType.Default;
                ti.sRGBTexture = false;
                ti.alphaSource = TextureImporterAlphaSource.None;
                ti.mipmapEnabled = false;
                ti.filterMode = FilterMode.Point;
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.npotScale = TextureImporterNPOTScale.None;
                ti.textureCompression = TextureImporterCompression.Uncompressed;
                ti.maxTextureSize = Mathf.NextPowerOfTwo(Mathf.Max(map.width, map.height));
                ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        }

        static Texture2D SaveTexture2DPng(Texture2D tex, string assetPath, bool linear)
        {
            string full = Path.GetFullPath(assetPath);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllBytes(full, tex.EncodeToPNG());
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
            var ti = (TextureImporter)AssetImporter.GetAtPath(assetPath);
            if (ti != null)
            {
                ti.sRGBTexture = !linear;
                ti.mipmapEnabled = true;
                ti.filterMode = FilterMode.Trilinear;
                ti.anisoLevel = 4;
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.textureCompression = TextureImporterCompression.Uncompressed;
                ti.maxTextureSize = Mathf.NextPowerOfTwo(Mathf.Max(tex.width, tex.height));
                ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        }

        /// <summary>Render live recipe (left) vs baked prefab (right) side-by-side in the studio view and log pixel RMS error.</summary>
        public static float RenderComparisonSheet(IList<(CharacterRecipe recipe, Result baked)> pairs, string pngPath)
        {
            ShaderUtil.allowAsyncCompilation = false;
            if (!File.Exists(CharacterCreatorSceneBuilder.ScenePath)) CharacterCreatorSceneBuilder.Build();
            using var shadows = new CharacterPipeline.PortraitShadows(StudioRenderQuality.PortraitShadowDistance);
            var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene(CharacterCreatorSceneBuilder.ScenePath,
                UnityEditor.SceneManagement.OpenSceneMode.Single);
            var creator = Object.FindAnyObjectByType<CharacterCreatorController>();
            var studio = Object.FindAnyObjectByType<StudioCameraController>();
            var lib = AssetDatabase.LoadAssetAtPath<HairLibrary>(HairLibraryPath);
            var cam = studio.Camera;
            studio.leftInset = 0f;

            const int cw = 600, ch = 720;
            string outPath = Path.GetFullPath(pngPath);
            Directory.CreateDirectory(Path.GetDirectoryName(outPath)!);
            string tmp = Path.Combine(Path.GetDirectoryName(outPath)!, "_bake_cmp.png");
            var sheet = new Texture2D(cw * 2, ch * Math.Max(1, pairs.Count), TextureFormat.RGB24, false);
            CharacterPipeline.Snap(cam, 64, 64, tmp);

            float maxRms = 0f;
            var spot = creator.characterSpot != null ? creator.characterSpot : creator.transform;
            for (int row = 0; row < pairs.Count; row++)
            {
                var (recipe, baked) = pairs[row];
                var basePrefab = recipe.bodyType == "Female" ? creator.femalePrefab : creator.malePrefab;
                Color[] livePx, bakedPx;

                var liveGo = (GameObject)PrefabUtility.InstantiatePrefab(basePrefab, scene);
                liveGo.transform.SetPositionAndRotation(spot.position, spot.rotation);
                // the live side in mesh hair: a baked prefab keeps the hair meshes (GPU strands are runtime-only, Bake takes them
                // off), so strands live would measure the hair mode, not the bake (waves_360: RMS 0.0232 of the 0.025 limit)
                var liveRecipe = CharacterCreatorController.Clone(recipe);
                if (liveRecipe.hair != null) liveRecipe.hair.strandMode = "legacy";
                CharacterRecipeApplier.Apply(liveGo, liveRecipe, lib);
                CreatorPose.Relax(liveGo);
                studio.target = liveGo.transform;
                studio.Reframe();
                studio.SnapTo(StudioShot.ThreeQuarterPortrait);
                studio.UpdateProjection(cw / (float)ch);
                CharacterPipeline.Snap(cam, cw, ch, tmp);
                livePx = LoadPixels(tmp);
                Object.DestroyImmediate(liveGo);

                var bakedGo = (GameObject)PrefabUtility.InstantiatePrefab(baked.prefab, scene);
                bakedGo.transform.SetPositionAndRotation(spot.position, spot.rotation);
                CreatorPose.Relax(bakedGo);
                studio.target = bakedGo.transform;
                studio.Reframe();
                studio.SnapTo(StudioShot.ThreeQuarterPortrait);
                studio.UpdateProjection(cw / (float)ch);
                CharacterPipeline.Snap(cam, cw, ch, tmp);
                bakedPx = LoadPixels(tmp);
                Object.DestroyImmediate(bakedGo);

                double sq = 0;
                for (int i = 0; i < livePx.Length; i++)
                {
                    float dr = livePx[i].r - bakedPx[i].r;
                    float dg = livePx[i].g - bakedPx[i].g;
                    float db = livePx[i].b - bakedPx[i].b;
                    sq += (dr * dr + dg * dg + db * db) / 3.0;
                }
                float rms = (float)Math.Sqrt(sq / livePx.Length);
                maxRms = Mathf.Max(maxRms, rms);
                Debug.Log($"[CharacterBaker] live vs baked '{recipe.displayName}': pixel RMS = {rms:0.0000}");

                int gy = (pairs.Count - 1 - row) * ch;
                sheet.SetPixels(0, gy, cw, ch, livePx);
                sheet.SetPixels(cw, gy, cw, ch, bakedPx);
            }

            sheet.Apply();
            File.WriteAllBytes(outPath, sheet.EncodeToPNG());
            Object.DestroyImmediate(sheet);
            if (File.Exists(tmp)) File.Delete(tmp);
            cam.ResetProjectionMatrix();
            return maxRms;
        }

        static Color[] LoadPixels(string png)
        {
            var t = new Texture2D(2, 2);
            t.LoadImage(File.ReadAllBytes(png));
            var px = t.GetPixels();
            Object.DestroyImmediate(t);
            return px;
        }

        static string SanitizeAssetName(string s)
        {
            if (string.IsNullOrEmpty(s)) return "part";
            var chars = s.Select(c => char.IsLetterOrDigit(c) || c == '_' || c == '-' ? c : '_').ToArray();
            return new string(chars).Trim('_');
        }

        static string UniqueName(string name, HashSet<string> used)
        {
            string n = string.IsNullOrEmpty(name) ? "part" : name;
            int k = 1;
            while (!used.Add(n)) n = $"{name}_{k++}";
            return n;
        }

        static void EnsureFolderPath(string assetFolder)
        {
            var parts = assetFolder.Split('/');
            string cur = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = cur + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(cur, parts[i]);
                cur = next;
            }
        }
    }
}
