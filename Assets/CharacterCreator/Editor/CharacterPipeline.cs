using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SlopCreator.CharacterCreator;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace SlopCreator.Characters.Editor
{
    /// <summary>
    /// Builds materials + prefabs for every exported character, validates the import (Humanoid
    /// avatar, facing, jaw, blendshapes, shaders) and renders preview screenshots.
    /// Batch: Unity.exe -batchmode -projectPath UnityProject -executeMethod SlopCreator.Characters.Editor.CharacterPipeline.Batch
    /// </summary>
    public static class CharacterPipeline
    {
        const string Root = CharacterImportPostprocessor.Root;
        const string SharedTex = Root + "Shared/Textures/";
        const string HairTex = Root + "Shared/Hair/";
        const string HairMatDir = Root + "Shared/HairMaterials";
        internal const string HairLibraryPath = Root + "HairLibrary.asset";
        const string PresetsDir = "Assets/CharacterCreator/Presets";

        static string ProjectRoot => Directory.GetParent(Application.dataPath)!.FullName;
        static string RepoRoot => Directory.GetParent(ProjectRoot)!.FullName;
        static string ReportDir => Path.Combine(RepoRoot, "work", "reports");
        static string PreviewDir => Path.Combine(RepoRoot, "work", "previews");

        // ------------------------------------------------------------------ entry points

        [MenuItem("Slop Creator/Rebuild Characters")]
        public static void RebuildAllMenu()
        {
            var names = CharacterNames();
            var decals = ArtLibraries.BuildDecals();
            ClothMaterials.Apply(names);
            var clothing = ArtLibraries.BuildClothing();
            foreach (var n in names) BuildCharacter(n);
            var hair = BuildHair(names);
            ReloadLibraries(ref decals, ref clothing);
            FinishPrefabs(names);
            PresetImport.Import(hair, decals, clothing);
            PackageExport.WriteDatabase();   // games' SlopCharacters read the preset list from it: a new preset file goes in now
            AssetDatabase.SaveAssets();
            Debug.Log("[SlopCreator] characters rebuilt");
        }

        [MenuItem("Slop Creator/Validate + Render Previews")]
        public static void ValidateMenu()
        {
            var names = CharacterNames();
            var lib = AssetDatabase.LoadAssetAtPath<HairLibrary>(HairLibraryPath);
            WriteReport(names, lib);
            RenderPreviews(names, lib);
        }

        public static void Batch() => EditorApplication.Exit(RunUnityStep());

        /// <summary>Batch: the Unity step on the assets already in the project (nothing is copied from Exports and Blender
        /// never runs, unlike build_characters.ps1), then the creator scene rebuilt with the current studio lighting and its
        /// own camera view rendered without the UI into work/previews/unity_creator_studio.png.
        /// <code>Unity.exe -batchmode -projectPath UnityProject -executeMethod SlopCreator.Characters.Editor.CharacterPipeline.RefreshBatch -logFile &lt;log&gt;</code></summary>
        public static void RefreshBatch()
        {
            int code = RunUnityStep();
            try
            {
                CharacterCreatorSceneBuilder.Build();
                if (Want("studio")) CharacterCreatorSceneBuilder.RenderStudioShots(Path.Combine(PreviewDir, "unity_creator_studio.png"), "dre", "kiara", "tay");
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                if (code == 0) code = 1;
            }
            EditorApplication.Exit(code);
        }

        /// <summary>Batch: the hair library and its model index (HairModels: Characters/Resources/SlopHair) built again, then the validation
        /// report; nothing else is rebuilt (2026-12-04, work/hair_memory). For a change to how hair models are found, on a machine where
        /// the full Unity step would not fit in memory.
        /// <code>Unity.exe -batchmode -projectPath UnityProject -executeMethod SlopCreator.Characters.Editor.CharacterPipeline.HairIndexBatch -logFile &lt;log&gt;</code></summary>
        public static void HairIndexBatch()
        {
            int code;
            try
            {
                Directory.CreateDirectory(ReportDir);
                var names = CharacterNames();
                BuildHair(names);
                var lib = AssetDatabase.LoadAssetAtPath<HairLibrary>(HairLibraryPath); // BuildHair unloads unused assets on the way
                code = WriteReport(names, lib) ? 0 : 2;
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                code = 1;
            }
            EditorApplication.Exit(code);
        }

        /// <summary>Batch: the clothing library and its model index (ClothingModels: Characters/Resources/SlopClothing) built again, then the
        /// validation report; nothing else is rebuilt (2026-12-04, work/clothing_memory). BuildHair does not run (it re-imports 55 hair files
        /// on every run, minutes and disk), so the hair index stays as the last Unity step left it.
        /// <code>Unity.exe -batchmode -projectPath UnityProject -executeMethod SlopCreator.Characters.Editor.CharacterPipeline.ClothingIndexBatch -logFile &lt;log&gt;</code></summary>
        public static void ClothingIndexBatch()
        {
            int code;
            try
            {
                Directory.CreateDirectory(ReportDir);
                var names = CharacterNames();
                // M_Cloth_* by name first, as every other entry point does (2026-12-09: the new jeans were indexed without it and
                // kept the FBX's own materials: no denim shader, the pocket-shadow strips drawn white)
                ClothMaterials.Apply(names);
                ArtLibraries.BuildClothing();
                var lib = AssetDatabase.LoadAssetAtPath<HairLibrary>(HairLibraryPath);
                code = WriteReport(names, lib) ? 0 : 2;
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                code = 1;
            }
            EditorApplication.Exit(code);
        }

        /// <summary>Capture the creator's arm and hip flexion poses for Blender's garment bake.</summary>
        public static void GarmentFixtureBatch()
        {
            int code = 0;
            try
            {
                Directory.CreateDirectory(ReportDir);
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                GarmentFitSheets.ExportFixtures(scene, AssetDatabase.LoadAssetAtPath<HairLibrary>(HairLibraryPath), ReportDir);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                code = 1;
            }
            EditorApplication.Exit(code);
        }

        /// <summary>Refresh clothing against the existing body prefabs and render only the fit sheets.</summary>
        public static void GarmentFitBatch()
        {
            int code;
            try
            {
                Directory.CreateDirectory(ReportDir);
                Directory.CreateDirectory(PreviewDir);
                EnsureRenderSettings();
                var names = CharacterNames();
                ClothMaterials.Apply(names);
                ArtLibraries.BuildClothing();
                code = Arg("-garmentCompareOnly") != null || WriteReport(names, AssetDatabase.LoadAssetAtPath<HairLibrary>(HairLibraryPath)) ? 0 : 2;
                using (new PortraitShadows(12f))
                {
                    ShaderUtil.allowAsyncCompilation = false;
                    var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                    var hair = AssetDatabase.LoadAssetAtPath<HairLibrary>(HairLibraryPath);
                    var rig = SetupStudio(scene);
                    var camera = MakeCamera();
                    ApplyLightingPreset(rig, camera, "studio");
                    if (Want("garment_fit")) GarmentFitSheets.Turnarounds(scene, camera, hair, Path.Combine(PreviewDir, "unity_garment_fit.png"));
                    if (Want("garment_profiles")) GarmentFitSheets.Profiles(scene, camera, hair, Path.Combine(PreviewDir, "unity_garment_profiles.png"));
                    if (Want("garment_motion")) GarmentFitSheets.Motion(scene, camera, hair, Path.Combine(PreviewDir, "unity_garment_motion.png"));
                    if (Want("garment_layering")) GarmentFitSheets.Layering(scene, camera, hair, Path.Combine(PreviewDir, "unity_garment_layering.png"));
                    if (Want("garment_deformation")) GarmentFitSheets.Deformation(scene, camera, hair, Path.Combine(PreviewDir, "unity_garment_deformation.png"));
                    if (Want("garment_shoulders")) GarmentFitSheets.Shoulders(scene, camera, hair, Path.Combine(PreviewDir, "unity_garment_shoulders.png"));
                    if (Want("garment_construction")) GarmentFitSheets.Construction(scene, camera, hair, Path.Combine(PreviewDir, "unity_garment_construction.png"));
                    if (Want("garment_waistbands")) GarmentFitSheets.ConstructionWaistbands(scene, camera, hair, Path.Combine(PreviewDir, "unity_garment_waistbands.png"));
                    if (Want("garment_panel_details")) GarmentFitSheets.PanelDetails(scene, camera, hair, Path.Combine(PreviewDir, "unity_garment_panel_details.png"));
                    if (Want("garment_sleeve_shadows")) GarmentFitSheets.SleeveShadows(scene, camera, hair, Path.Combine(PreviewDir, "unity_garment_sleeve_shadows.png"));
                    if (Want("garment_run_arm_probe")) GarmentFitSheets.RunArmProbe(scene, camera, hair, Path.Combine(PreviewDir, "unity_garment_run_arm_probe.png"));
                    if (Want("garment_transitions")) GarmentFitSheets.Transitions(scene, camera, hair,
                        Path.Combine(PreviewDir, Arg("-garmentTransitionOut") ?? "garment_transitions"), Arg("-garmentTransitionClips"));
                    if (Want("summer")) DecalSheets.Summer(scene, camera, hair, Path.Combine(PreviewDir, "unity_summer.png"));
                }
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                code = 1;
            }
            EditorApplication.Exit(code);
        }

        /// <summary>Body sheets only, on the prefabs already in the project (nothing imported or saved): the body build sheet
        /// (work/previews/unity_body_types.png), or with <c>-bodySpec a.json;b.json [-bodyOut out.png]</c> any grids of bodies (BodySheets.FromSpec;
        /// each PNG lands next to its spec).</summary>
        public static void BodySheetBatch()
        {
            int code = 0;
            try
            {
                Directory.CreateDirectory(PreviewDir);
                EnsureRenderSettings();
                using (new PortraitShadows(12f))
                {
                    ShaderUtil.allowAsyncCompilation = false;
                    var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                    var hair = AssetDatabase.LoadAssetAtPath<HairLibrary>(HairLibraryPath); // after NewScene (it unloads unused assets)
                    var rig = SetupStudio(scene);
                    var camera = MakeCamera();
                    ApplyLightingPreset(rig, camera, "studio");
                    var specs = (Arg("-bodySpec") ?? "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
                    foreach (var spec in specs) // each into -bodyOut (one spec) or a PNG next to it
                        BodySheets.FromSpec(scene, camera, hair, spec, specs.Length == 1 && !string.IsNullOrEmpty(Arg("-bodyOut")) ? Arg("-bodyOut") : Path.ChangeExtension(spec, ".png"));
                    if (specs.Length == 0 || Arg("-previews") != null && Want("bodies")) // (-previews bodies: the build sheet too)
                        BodySheets.Types(scene, camera, hair, Path.Combine(PreviewDir, "unity_body_types.png"));
                }
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                code = 1;
            }
            EditorApplication.Exit(code);
        }

        /// <summary>Import, materials, prefabs, hair library, validation report, previews. 0 = PASS, 2 = validation
        /// failed, 1 = exception.</summary>
        static int RunUnityStep()
        {
            int code = 0;
            try
            {
                Directory.CreateDirectory(ReportDir);
                Directory.CreateDirectory(PreviewDir);
                Debug.Log("[SlopCreator] " + EnsureRenderSettings());
                EnsureHdris();
                var names = CharacterNames();
                bool reimport = Arg("-noReimport") == null; // look-dev loops skip the forced model re-import
                var decals = ArtLibraries.BuildDecals();
                ClothMaterials.Apply(names); // M_Cloth_* by name, before the library picks the models up
                var clothing = ArtLibraries.BuildClothing();
                foreach (var n in names)
                {
                    if (reimport) AssetDatabase.ImportAsset(FbxPath(n), ImportAssetOptions.ForceUpdate);
                    BuildCharacter(n);
                }
                var lib = BuildHair(names);
                ReloadLibraries(ref decals, ref clothing);
                FinishPrefabs(names);
                PresetImport.Import(lib, decals, clothing);
                PackageExport.WriteDatabase();   // games' SlopCharacters read the preset list from it: a new preset file goes in now
                AssetDatabase.SaveAssets();
                if (!WriteReport(names, lib)) code = 2;
                RenderPreviews(names, lib);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                code = 1;
            }
            return code;
        }

        /// <summary>Command line value after a flag ("" for a flag with no value, null when absent).</summary>
        static string Arg(string name)
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, name);
            return i < 0 ? null : i + 1 < args.Length && !args[i + 1].StartsWith("-") ? args[i + 1] : "";
        }

        /// <summary>Batch look-dev loops can render only some sheets: <c>-previews faces,eyes,realism</c> (names: lineup, faces,
        /// eyes, lookdev, tones, hair, anime_hair, beards, realism, decals, zones, presets, haircolors, underwear, bodies, lips, clothing, clothing_macro, accessories, thumbs, studio). Without the flag every
        /// sheet is rendered.</summary>
        static bool Want(string sheet)
        {
            var only = Arg("-previews");
            return string.IsNullOrEmpty(only) ? sheet != "hands" && sheet != "hats" && sheet != "extras" && sheet != "sneakers"
                : only.Split(',').Contains(sheet);   // quick subsets: only when asked
        }

        // ------------------------------------------------------------------ render settings

        /// <summary>Soft hair, beard and fur edges use alpha-to-coverage, which does nothing without MSAA: the URP asset of
        /// the active (PC) quality level renders 4x. Mobile keeps its own settings (the hair shader dithers there).</summary>
        static string EnsureRenderSettings()
        {
            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (urp == null) return "URP asset: none active";
            if (urp.msaaSampleCount < 4)
            {
                urp.msaaSampleCount = 4;
                EditorUtility.SetDirty(urp);
                AssetDatabase.SaveAssets();
            }
            string included = EnsureAlwaysIncluded(RuntimeOnlyShaders);
            return $"URP asset {urp.name}: MSAA {urp.msaaSampleCount}x (alpha-to-coverage active); {included}";
        }

        /// <summary>Shaders the game reaches only through Shader.Find (no material asset uses them). A player build strips
        /// those unless they are in Graphics Settings > Always Included Shaders (CharacterOutfit's no-show sock, HairStrandRenderer's
        /// strand materials).</summary>
        internal static readonly string[] RuntimeOnlyShaders = { "SlopCreator/Invisible", "SlopCreator/HairStrand" };

        internal static string EnsureAlwaysIncluded(string[] names)
        {
            var settings = new SerializedObject(GraphicsSettings.GetGraphicsSettings());
            var list = settings.FindProperty("m_AlwaysIncludedShaders");
            var missing = new List<string>();
            foreach (var name in names)
            {
                var shader = Shader.Find(name);
                if (shader == null) { missing.Add(name + " (not found)"); continue; }
                bool has = false;
                for (int i = 0; i < list.arraySize && !has; i++) has = list.GetArrayElementAtIndex(i).objectReferenceValue == shader;
                if (has) continue;
                list.InsertArrayElementAtIndex(list.arraySize);
                list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = shader;
                missing.Add(name + " (added)");
            }
            if (settings.hasModifiedProperties)
            {
                settings.ApplyModifiedPropertiesWithoutUndo();
                AssetDatabase.SaveAssets();
            }
            return "always-included shaders: " + (missing.Count == 0 ? "OK" : string.Join(", ", missing));
        }

        /// <summary>HDRIs imported before their mips were convolved come in again (see CharacterImportPostprocessor).</summary>
        static void EnsureHdris()
        {
            foreach (var guid in AssetDatabase.FindAssets("t:Texture", new[] { CharacterImportPostprocessor.HdriRoot.TrimEnd('/') }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (!(AssetImporter.GetAtPath(path) is TextureImporter ti)) continue;
                var s = new TextureImporterSettings();
                ti.ReadTextureSettings(s);
                if (s.cubemapConvolution == TextureImporterCubemapConvolution.Specular) continue;
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                Debug.Log("[SlopCreator] HDRI re-imported with specular convolution: " + path);
            }
        }

        /// <summary>Portrait shadows: with the project's 50 m shadow distance one shadow texel covers about 6 mm of face (noses,
        /// lids, lips and braids cast mush). A short distance makes it about 1 mm. Restores the asset when disposed.</summary>
        internal sealed class PortraitShadows : IDisposable
        {
            readonly UniversalRenderPipelineAsset _urp;
            readonly float _distance;

            public PortraitShadows(float distance)
            {
                _urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
                if (_urp == null) return;
                _distance = _urp.shadowDistance;
                _urp.shadowDistance = distance;
            }

            public void Dispose()
            {
                if (_urp != null) _urp.shadowDistance = _distance;
            }
        }

        // ------------------------------------------------------------------ paths

        static List<string> CharacterNames()
        {
            var full = Path.Combine(ProjectRoot, Root);
            if (!Directory.Exists(full)) return new List<string>();
            return Directory.GetDirectories(full)
                .Select(Path.GetFileName)
                .Where(n => File.Exists(Path.Combine(full, n!, n + ".fbx")))
                .ToList()!;
        }

        static string Folder(string n) => Root + n + "/";
        static string FbxPath(string n) => Folder(n) + n + ".fbx";
        public static string PrefabPath(string n) => Folder(n) + n + "_Character.prefab";
        static string UnderwearPath(string n) => Folder(n) + "Textures/Skin_MaskU.png";
        static Texture2D Tex(string n, string file) => AssetDatabase.LoadAssetAtPath<Texture2D>(Folder(n) + "Textures/" + file);
        static Texture2D Shared(string file) => AssetDatabase.LoadAssetAtPath<Texture2D>(SharedTex + file);

        // ------------------------------------------------------------------ materials

        static Material GetMaterial(string path, string shaderName)
        {
            var shader = Shader.Find(shaderName);
            if (shader == null) throw new Exception($"Shader not found: {shaderName}");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(shader);
                AssetDatabase.CreateAsset(m, path);
            }
            m.shader = shader;
            return m;
        }

        static Material LitMaterial(string path)
        {
            var m = GetMaterial(path, "Universal Render Pipeline/Lit");
            m.shaderKeywords = Array.Empty<string>();
            m.SetFloat("_Metallic", 0f);
            m.SetFloat("_Surface", 0f);
            m.SetFloat("_AlphaClip", 0f);
            m.SetFloat("_ZWrite", 1f);
            m.SetFloat("_Cull", 2f);
            m.SetFloat("_SrcBlend", (float)BlendMode.One);
            m.SetFloat("_DstBlend", (float)BlendMode.Zero);
            m.SetOverrideTag("RenderType", "Opaque");
            m.renderQueue = (int)RenderQueue.Geometry;
            return m;
        }

        static void SetTex(Material m, string prop, Texture tex, string keyword = null)
        {
            m.SetTexture(prop, tex);
            if (tex != null && keyword != null) m.EnableKeyword(keyword);
        }

        /// <summary>Clear glass that keeps only its specular highlights (premultiplied alpha + preserve specular).</summary>
        static void MakeGlass(Material m)
        {
            MakeTransparent(m);
            m.SetFloat("_BlendModePreserveSpecular", 1f);
            m.SetFloat("_SrcBlend", (float)BlendMode.One);
            m.EnableKeyword("_ALPHAPREMULTIPLY_ON");
            m.SetFloat("_EnvironmentReflections", 0f);
            m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
        }

        static void MakeTransparent(Material m)
        {
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)RenderQueue.Transparent;
        }

        static void MakeCutout(Material m, float cutoff)
        {
            m.SetFloat("_AlphaClip", 1f);
            m.SetFloat("_Cutoff", cutoff);
            m.EnableKeyword("_ALPHATEST_ON");
            m.SetOverrideTag("RenderType", "TransparentCutout");
            m.renderQueue = (int)RenderQueue.AlphaTest;
        }

        /// <summary>Avatar step 2 (see CharacterImportPostprocessor): drop the Jaw from the Humanoid map
        /// and freeze the mapping, keeping the skeleton Unity generated from the current FBX.</summary>
        static void FinalizeAvatar(string n)
        {
            var mi = (ModelImporter)AssetImporter.GetAtPath(FbxPath(n));
            var desc = mi.humanDescription;
            bool hasMetacarpal = desc.human != null && desc.human.Any(h => h.boneName.Contains("Metacarpal"));
            bool needsStep1 = mi.userData != null && mi.userData.Contains("avatar=step1");
            if (!needsStep1 && !hasMetacarpal) return;
            string jaw = HumanTrait.BoneName[(int)HumanBodyBones.Jaw];
            desc.human = HumanMap.Build().Where(h => h.humanName != jaw).ToArray();
            mi.humanDescription = desc;
            mi.autoGenerateAvatarMappingIfUnspecified = false;
            mi.userData = (mi.userData ?? "").Replace("avatar=step1", "avatar=final");
            mi.SaveAndReimport();
            Debug.Log($"[SlopCreator] {n}: avatar finalized ({desc.human.Length} bones, skeleton {desc.skeleton.Length}, jaw removed)");
        }

        public static void BuildCharacter(string n)
        {
            FinalizeAvatar(n);
            var matDir = Folder(n) + "Materials";
            if (!AssetDatabase.IsValidFolder(matDir)) AssetDatabase.CreateFolder(Folder(n).TrimEnd('/'), "Materials");
            var skinBase = Tex(n, "Skin_BaseColor.png");

            // skin: tone-driven SlopCreator/Skin (per-character values come from CharacterAppearance)
            var skin = GetMaterial(matDir + "/M_Skin.mat", "SlopCreator/Skin");
            skin.SetTexture("_BaseMap", Tex(n, "Skin_Detail.png"));
            skin.SetTexture("_BumpMap", Tex(n, "Skin_Normal.png"));
            skin.SetTexture("_MaskA", Tex(n, "Skin_MaskA.png"));
            skin.SetTexture("_MaskB", Tex(n, "Skin_MaskB.png"));
            skin.SetTexture("_MaskC", Tex(n, "Skin_MaskC.png"));
            skin.SetTexture("_MaskD", Tex(n, "Skin_MaskD.png"));
            UnderwearMask.Build(FbxPath(n), UnderwearPath(n), n == "Female");
            var underwear = Tex(n, "Skin_MaskU.png");
            skin.SetTexture("_MaskU", underwear);
            skin.SetFloat("_HasMaskU", underwear != null ? 1f : 0f);
            var scalpMask = ScalpMask.Build(FbxPath(n), ScalpMask.PathFor(Folder(n)));
            skin.SetTexture("_MaskS", scalpMask);
            skin.SetFloat("_HasMaskS", scalpMask != null ? 1f : 0f);
            skin.SetTexture("_HairDesignMap", HairDesignAtlas.Build());
            skin.SetTexture("_ZoneMap", BodyZoneMask.Build(FbxPath(n), BodyZoneMask.PathFor(Folder(n))));
            skin.SetFloat("_HasDetailScale", 1f); // G = the UV island's detail scale: the body's pores, lines and tone at the face's real size
            skin.SetFloat("_BodyMottle", 0.5f);
            skin.SetFloat("_BodySheen", n != "Female" ? 0.15f : 0.25f); // men 0.35 read as wet (their T-zone film is stronger)
            skin.SetTexture("_PoreNormal", Shared("Skin_Micro_N.png"));
            skin.SetTexture("_LipNormal", Shared("Skin_Lip_N.png"));
            skin.SetTexture("_PalmNormal", Shared("Skin_Palm_N.png"));
            skin.SetTexture("_SkinMicro", Shared("Skin_MicroMask.png"));
            skin.SetTexture("_HairNoise", Shared("Hair_Noise.png"));
            // material-level defaults (per-character values come from CharacterAppearance).
            // Real photographic micro relief (cheek, lips, palm), AO, velvety satin dual-lobe T-zone sheen
            // and curvature-aware pre-integrated SSS keep the skin organic like the look-dev photos.
            // Living-skin pass: fine skin-line relief plus single visible pores (men a bit coarser), dry matte cheeks against
            // a pore-broken T-zone film, three-scale pigment breakup, periorbital depth, vascular warmth, beard feathering.
            // Keep the relief low: the photographic map's slopes are steep (median 16 degrees), and under a raking key light
            // anything near 1 turns skin into elephant hide, the coarse layer first.
            // Male realism pass (2026-11-24, skin look-dev in the creator studio at 2x): men keep their fine pores until ~23
            // texels per pixel (_PoreFarFade 0.18; at 0.33 they were gone at portrait distance and the skin read as clay),
            // a finer, softer coarse layer (x10: at x6 / 0.55 it became lumpy orange peel), stronger tone breakup, and a
            // sebum lobe that reads (sheen formulas in CharacterAppearance). Women: see below (2026-11-30).
            bool male = n != "Female";
            skin.SetFloat("_SSSWrap", 0.38f);
            skin.SetFloat("_SSSStrength", 0.52f);
            skin.SetFloat("_OilSpecStrength", 0.28f);
            skin.SetFloat("_OilSpecSmoothness", male ? 0.72f : 0.66f);
            // men 0.22 -> 0.30 (2026-11-25): the look-dev photos' lower lips all carry a wet highlight, ours read as dry peach
            skin.SetFloat("_LipGloss", male ? 0.30f : 0.42f);   // women 0.56 -> 0.42 (2026-11-30): the gloss read as pale grey-lilac lips
            skin.SetFloat("_PoreScale", 22f);
            // Women (2026-11-30, the user: Kiara's skin "was off"): the values before the male pass left women airbrushed clay (pores gone
            // at portrait distance, a third of the men's tone breakup, half the pigment zones). Look-dev -skinVariants on Kiara at 2x
            // (work/female_face/skin_var_crop.png): between the old values and the men's, finer skin lines than the men's.
            skin.SetFloat("_PoreStrength", male ? 0.90f : 0.72f);
            skin.SetFloat("_PoreFarFade", male ? 0.18f : 0.22f);
            skin.SetFloat("_PoreDots", male ? 0.70f : 0.55f);
            skin.SetFloat("_MicroScale", 10f);
            skin.SetFloat("_MicroStrength", male ? 0.35f : 0.24f);
            skin.SetFloat("_Mottle", male ? 0.13f : 0.09f);
            skin.SetFloat("_MicroMottle", male ? 0.11f : 0.08f);
            skin.SetFloat("_OrbitalDepth", male ? 0.40f : 0.30f);
            skin.SetFloat("_Vascular", 0.55f);
            skin.SetFloat("_DryMatte", male ? 0.75f : 0.65f);
            skin.SetFloat("_PoreOilBreakup", 0.75f);
            skin.SetFloat("_BeardFeather", male ? 0.4f : 0f);
            skin.SetFloat("_Pigment", male ? 0.95f : 0.80f);
            skin.SetFloat("_AOStrength", 0.95f);
            skin.SetFloat("_SpecOcclusion", 0.90f);
            skin.SetFloat("_GrazingScale", male ? 0.20f : 0.17f);
            skin.SetFloat("_HairTiling", 16f); // follicles 0.5-0.8 mm apart: the grain still reads in a portrait shot
            skin.SetFloat("_FadeSoftness", 0.25f);
            skin.SetFloat("_DetailStrength", 1.15f);
            skin.SetFloat("_LipStrength", 0.72f);
            skin.SetFloat("_SpecularScale", male ? 0.95f : 0.88f); // skin F0 ~0.03

            // tear meniscus / inner eye corner: wet Fresnel waterline strip (no pale Caucasian skin texture!)
            var corner = GetMaterial(matDir + "/M_EyeCorner.mat", "SlopCreator/EyeTear");
            corner.SetColor("_BaseColor", new Color(0.16f, 0.055f, 0.05f, 0.14f));
            corner.SetFloat("_Smoothness", 0.97f);
            corner.SetFloat("_F0", 0.032f);
            corner.SetFloat("_SpecStrength", 1.8f);
            corner.SetFloat("_EnvStrength", 0.5f);
            corner.SetFloat("_PocketDepth", 0.5f);  // deeper, warmer caruncle / corner fold
            corner.renderQueue = (int)RenderQueue.Transparent + 1;

            // eyeball: real macro iris photography + parallax refraction, subtle caustic, true pitch-black pupil, lid shadow
            var eyes = GetMaterial(matDir + "/M_Eyes.mat", "SlopCreator/Eye");
            eyes.shaderKeywords = Array.Empty<string>();
            eyes.SetTexture("_BaseMap", Tex(n, "EyeColor_DarkBrown.png") ?? Tex(n, "Eyes_Brown.png"));
            eyes.SetVector("_IrisParams", new Vector4(0.7474f, 0.2485f, 0.1777f, 0.062f));
            // mm per UV unit on both islands, measured from the mesh: they meet at 8.8 mm (109 on the back one restarted the
            // socket shading at 5.6 mm there, which drew a hard ring across the white of the eye)
            eyes.SetVector("_EyeLayout", new Vector4(0.75f, 0.75f, 38.3f, 171.0f));
            eyes.SetFloat("_Refraction", 0.042f);
            eyes.SetFloat("_ConcaveStrength", 0.60f);
            eyes.SetFloat("_CausticStrength", 0.20f);
            eyes.SetFloat("_IrisBrightness", 1.9f);
            // brown irises read orange-chestnut (linear R/G ~2.8 in the studio against ~2.2 in the look-dev photos and the selfie):
            // 0.92 -> 0.75 (2026-11-25)
            eyes.SetFloat("_IrisSaturation", 0.75f);
            eyes.SetFloat("_LimbusDarken", 0.36f);
            // Warm ivory sclera seated in the socket: the upper-lid shadow follows the lid's arc and ends in a dark contact band
            // under the lid line, the corners lose ambient light to the socket, and fine veinlets run in from the corners.
            // Eye realism pass (2026-11-25): the whites were about half as bright (against the cheek, same light) as in the look-dev
            // photos (concept/aaa/sheets/lookdev_studio.png: sclera/cheek luminance 2.8 at the default tone, ours 1.1-1.4) and in a
            // real selfie (x2.0): the texture already bakes lid shading in, and the tint, both lid shadows, the socket and the
            // ambient occlusion stacked on top of it (dead, beige eyes). The hue already matched: brighter, same color.
            eyes.SetColor("_ScleraTint", new Color(0.98f, 0.94f, 0.90f, 1f));
            // (the texture's white is ~sRGB 160 beside the iris: it bakes lid shading that the shadows below apply again)
            eyes.SetFloat("_ScleraBrightness", 1.4f);
            eyes.SetFloat("_ScleraSSS", 0.30f);
            eyes.SetFloat("_CornerRedness", 0.36f);
            eyes.SetFloat("_UpperLidShadow", 0.55f);
            eyes.SetFloat("_UpperLidStart", 0.4f);
            eyes.SetFloat("_UpperLidEnd", 3.6f);
            eyes.SetFloat("_LowerLidShadow", 0.40f);
            eyes.SetFloat("_SocketAO", 0.35f);
            eyes.SetFloat("_LidContact", 0.45f);
            eyes.SetFloat("_LidLineMm", 4.2f);
            eyes.SetFloat("_LidArc", 0.018f);
            eyes.SetFloat("_CornerAO", 0.40f);
            eyes.SetFloat("_ScleraAO", 0.30f);
            eyes.SetTexture("_VeinNoise", Shared("Hair_Noise.png"));
            eyes.SetFloat("_VeinStrength", 0.3f);
            eyes.renderQueue = (int)RenderQueue.Geometry;

            // cornea: crystal-clear optical tear film with crisp pinpoint studio/HDRI catchlights
            var cornea = GetMaterial(matDir + "/M_Cornea.mat", "SlopCreator/Cornea");
            cornea.SetFloat("_Smoothness", 0.990f);
            cornea.SetFloat("_F0", 0.028f);
            cornea.SetFloat("_DirectSpec", 1.85f);
            cornea.SetFloat("_EnvReflection", 0.95f);
            cornea.SetFloat("_LidFade", 0.75f);
            // only bright HDRI features become catchlights; the dim surroundings stay a faint dark mirror (no milky iris)
            cornea.SetFloat("_CatchKeyLow", 0.45f);
            cornea.SetFloat("_CatchKeyHigh", 1.6f);
            cornea.SetFloat("_DimReflection", 0.12f);
            cornea.SetVector("_CorneaLayout", new Vector4(0.2341f, 0.7741f, 0.0268f, 45f)); // measured from the mesh
            cornea.SetFloat("_CatchSize", 0.045f);
            cornea.renderQueue = (int)RenderQueue.Transparent;

            // teeth, gums, tongue: dedicated SlopCreator/Mouth URP shader when Mouth_Mask.png is baked from the
            // AAA dental arches (make_teeth.py + bake_skin_maps.py), with dual-lobe wet enamel specular, incisal
            // translucency, subsurface-scattered stippled gingiva, skin-tone gingival melanin and oral cavity AO.
            var mouthBase = Tex(n, "Mouth_BaseColor.png");
            var mouthNormal = Tex(n, "Mouth_Normal.png");
            var mouthMask = Tex(n, "Mouth_Mask.png");
            Material mouth;
            if (mouthBase != null && mouthMask != null && Shader.Find("SlopCreator/Mouth") != null)
            {
                mouth = GetMaterial(matDir + "/M_Mouth.mat", "SlopCreator/Mouth");
                mouth.shaderKeywords = Array.Empty<string>();
                SetTex(mouth, "_BaseMap", mouthBase);
                SetTex(mouth, "_BumpMap", mouthNormal, "_NORMALMAP");
                mouth.SetTexture("_MaskMap", mouthMask);
                mouth.SetFloat("_BumpScale", 0.55f);
                mouth.SetFloat("_TeethBrightness", 0.98f);
                mouth.SetFloat("_EnamelSmoothness", 0.80f);
                mouth.SetFloat("_CoatSmoothness", 0.91f);
                mouth.SetFloat("_CoatStrength", 0.48f);
                mouth.SetFloat("_EnamelSSS", 0.28f);
                mouth.SetFloat("_IncisalTranslucency", 0.28f);
                mouth.SetFloat("_GumSmoothness", 0.56f);
                mouth.SetFloat("_GumSSS", 0.50f);
                mouth.SetFloat("_GumMelanin", 0.55f);
                mouth.SetFloat("_CreviceAO", 0.72f);
                mouth.SetFloat("_CavityDarken", 0.92f);
                mouth.SetFloat("_OralAmbientScale", 0.54f);
                mouth.SetFloat("_EnvSpecStrength", 0.36f);
            }
            else
            {
                mouth = LitMaterial(matDir + "/M_Mouth.mat");
                if (mouthBase != null)
                {
                    SetTex(mouth, "_BaseMap", mouthBase);
                    SetTex(mouth, "_BumpMap", mouthNormal, "_NORMALMAP");
                    mouth.SetFloat("_BumpScale", 1f);
                    mouth.SetFloat("_Smoothness", 0.55f);
                }
                else
                {
                    SetTex(mouth, "_BaseMap", skinBase);
                    mouth.SetTexture("_BumpMap", null);
                    mouth.SetFloat("_Smoothness", 0.6f);
                }
            }
            mouth.SetColor("_BaseColor", Color.white);

            // brows: the hair shader (soft alpha-to-coverage strand edges, hair highlights, tinted with the
            // recipe's hair color by CharacterAppearance). The male GoE brow cards are ragged clumps that read
            // as black blobs with a hard cutoff: a higher cutoff keeps only the strands.
            var brows = GetMaterial(matDir + "/M_Brows.mat", "SlopCreator/Hair");
            brows.shaderKeywords = Array.Empty<string>();
            brows.SetTexture("_BaseMap", Tex(n, "Brows.png"));
            brows.SetTexture("_BumpMap", null);
            brows.SetFloat("_AlphaClip", 1f);
            brows.EnableKeyword("_ALPHATEST_ON");
            brows.SetFloat("_Cutoff", n == "Male" ? 0.75f : 0.4f);
            brows.SetFloat("_ShellStep", 0f);
            brows.SetFloat("_Cull", (float)CullMode.Off);
            brows.SetFloat("_SpecStrength1", 0.06f);
            brows.SetFloat("_SpecStrength2", 0.08f);
            brows.SetFloat("_SpecExp1", 60f);
            brows.SetFloat("_SpecExp2", 20f);
            brows.SetFloat("_ColorBoost", 1.5f);
            brows.SetFloat("_RootDarken", 0f);      // brow meshes carry no root->tip data
            brows.SetFloat("_StrandVariation", 0f);
            brows.SetFloat("_FlowTilt", 0f);
            brows.SetFloat("_EdgeSoftness", 2.0f);  // feathered strand edges (dithered without MSAA)
            brows.SetFloat("_SpecBreakup", 0.6f);   // scattered glints, no sheen across the brow
            SetHairBlend(brows, 0f, RenderQueue.AlphaTest);

            foreach (var m in new[] { skin, corner, eyes, cornea, mouth, brows }) EditorUtility.SetDirty(m);
            AssetDatabase.SaveAssets();

            // FBX material names -> our materials (by name, so slot order can never mix them up)
            var mi = (ModelImporter)AssetImporter.GetAtPath(FbxPath(n));
            var remaps = new Dictionary<string, Material>
            {
                ["M_Skin"] = skin, ["M_EyeCorner"] = corner, ["M_Eyes"] = eyes,
                ["M_Cornea"] = cornea, ["M_Mouth"] = mouth, ["M_Brows"] = brows,
            };
            bool changed = false;
            var existing = mi.GetExternalObjectMap();
            foreach (var kv in remaps)
            {
                var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), kv.Key);
                if (!existing.TryGetValue(id, out var cur) || cur != kv.Value)
                {
                    mi.AddRemap(id, kv.Value);
                    changed = true;
                }
            }
            if (changed) mi.SaveAndReimport();

            // prefab variant: blendshape controller + appearance
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(FbxPath(n));
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(model);
            if (!inst.GetComponent<CharacterBlendshapes>()) inst.AddComponent<CharacterBlendshapes>();
            var look = inst.GetComponent<CharacterAppearance>() ?? inst.AddComponent<CharacterAppearance>();
            look.eyeTextures = AssetDatabase.FindAssets("EyeColor_ t:Texture2D", new[] { Folder(n) + "Textures" })
                .Select(g => AssetDatabase.LoadAssetAtPath<Texture2D>(AssetDatabase.GUIDToAssetPath(g)))
                .Where(t => t != null).OrderBy(t => t.name).ToArray();
            look.waistShapes = UnderwearMask.WaistShapes(FbxPath(n), n == "Female");
            look.maleSkin = n != "Female";
            if (!inst.TryGetComponent<CharacterDecals>(out var skinDecals)) skinDecals = inst.AddComponent<CharacterDecals>();
            skinDecals.library = AssetDatabase.LoadAssetAtPath<SkinDecalLibrary>(ArtLibraries.DecalLibraryPath);
            if (!inst.TryGetComponent<CharacterOutfit>(out var outfit)) outfit = inst.AddComponent<CharacterOutfit>();
            outfit.library = AssetDatabase.LoadAssetAtPath<ClothingLibrary>(ArtLibraries.ClothingLibraryPath);
            // a person's own face from Photo Match (the bodies that have control points for it)
            var rig = AssetDatabase.LoadAssetAtPath<TextAsset>(Folder(n) + n + "_personal_face.json");
            if (rig != null)
            {
                if (!inst.TryGetComponent<PersonalFace>(out var personal)) personal = inst.AddComponent<PersonalFace>();
                personal.rigFile = rig;
            }
            // animation (2026-12-07, work/anim_ready/STATUS.md): twist bones, eye-bone turns as shapes, face clips on every part
            if (!inst.TryGetComponent<CharacterRig>(out _)) inst.AddComponent<CharacterRig>();
            if (!inst.TryGetComponent<SlopCreator.LipSync.FaceRig>(out _)) inst.AddComponent<SlopCreator.LipSync.FaceRig>();
            // culling bounds that hold the body, eyes, teeth and tongue in any pose (2026-12-08, PartBounds): the import's bind-pose
            // boxes, all rooted at the Hips, lost the eyes and teeth when the character bent over and the hands when the arms went up
            foreach (var r in inst.GetComponentsInChildren<SkinnedMeshRenderer>(true)) PartBounds.Fit(r);
            var animator = inst.GetComponent<Animator>();
            if (animator) animator.applyRootMotion = false;
            PrefabUtility.SaveAsPrefabAsset(inst, PrefabPath(n));
            UnityEngine.Object.DestroyImmediate(inst);
        }

        // ------------------------------------------------------------------ hair

        static Texture2D HairTexture(string file) => AssetDatabase.LoadAssetAtPath<Texture2D>(HairTex + file);

        /// <summary>Hair/beard_&lt;style&gt;.fbx = a volumetric beard model, listed in HairLibrary.beards.</summary>
        const string BeardModelPrefix = "beard_";

        [Serializable] class StyleMeta { public string style; public string label; public float paintedDensity = 1f; public string drape; public string[] drapes; }
        [Serializable] class StyleMetaList { public List<StyleMeta> styles = new List<StyleMeta>(); }

        /// <summary>blendGain &gt; 0: thin cards that lie on the skin (brows, lashes, laid edges) are alpha blended, so hair thinner
        /// than a pixel stays soft on any device. 0: alpha tested (alpha-to-coverage with MSAA, dithered without).</summary>
        static void SetHairBlend(Material m, float blendGain, RenderQueue queue, int queueOffset = 0)
        {
            bool blend = blendGain > 0f;
            m.SetFloat("_HairBlend", blend ? 1f : 0f);
            if (blend) m.EnableKeyword("_HAIR_BLEND"); else m.DisableKeyword("_HAIR_BLEND");
            m.SetFloat("_BlendGain", blend ? blendGain : 1.4f);
            m.SetFloat("_SrcBlend", (float)(blend ? BlendMode.SrcAlpha : BlendMode.One));
            m.SetFloat("_DstBlend", (float)(blend ? BlendMode.OneMinusSrcAlpha : BlendMode.Zero));
            m.SetFloat("_ZWriteMode", blend ? 0f : 1f);
            m.SetFloat("_AlphaToMask", blend ? 0f : 1f);
            m.SetOverrideTag("RenderType", blend ? "Transparent" : "TransparentCutout");
            m.renderQueue = (int)queue + queueOffset;
        }

        /// <summary>Volumetric beards: the shells are blended from the inside out (they are stored in that order) and write depth,
        /// so the beard feathers softly and never shows its far side through. Drawn after the skin and the sky, before the brows.
        /// base / span = how make_hair.py writes a shell's level into vertex R: base - span * G (G = 0 skin .. 1 tips), shells = how many.</summary>
        static void SetShellBlend(Material m, float shellBase, float shellSpan, int shells)
        {
            m.SetFloat("_ShellBlend", 1f);
            m.EnableKeyword("_SHELL_BLEND");
            m.SetFloat("_ShellBase", shellBase);
            m.SetFloat("_ShellSpan", shellSpan);
            m.SetFloat("_ShellCount", shells);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWriteMode", 1f);
            m.SetFloat("_AlphaToMask", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.renderQueue = (int)RenderQueue.Transparent - 30;
            EditorUtility.SetDirty(m);
        }

        // Hair is drawn before the skin, from the outside in: what it covers fails the depth test and is never shaded (the skin shader is
        // expensive, and so are ten layers of fur). Alpha-to-coverage does not mind the order: the depth test decides per sample.
        const int DrawStrands = -40, DrawCards = -30, DrawShells = -25, DrawUnder = -20; // added to RenderQueue.Geometry

        /// <summary>Average gray of a hair texture where it covers: the whole map for opaque cores (their alpha is data), the texels over the
        /// cutoff for alpha-tested cards and shells, weighted by alpha for blended cards. Light hair is normalized with it (_TexMean).</summary>
        static float HairTextureMean(string tex, bool alphaClip, float cutoff, bool blended)
        {
            string file = Path.Combine(ProjectRoot, HairTex + tex + ".png");
            if (!File.Exists(file)) return 0.6f;
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
            t.LoadImage(File.ReadAllBytes(file));
            double sum = 0, weight = 0;
            foreach (var px in t.GetPixels32())
            {
                double a = px.a / 255.0, w = !alphaClip ? 1.0 : blended ? a : a >= cutoff ? 1.0 : 0.0;
                sum += w * px.r / 255.0;
                weight += w;
            }
            UnityEngine.Object.DestroyImmediate(t);
            return weight > 0 ? (float)(sum / weight) : 0.6f;
        }

        /// <param name="edgeSoftness">alpha-test edge ramp in pixels (alpha-to-coverage with MSAA, dithered without)</param>
        /// <param name="specBreakup">fine hair / fur: highlights become scattered strand glints, no glancing sheen</param>
        /// <param name="ambientSheen">scattered reflection of the surrounding light: black hair keeps its form in the shade</param>
        /// <param name="drawOrder">opaque and alpha-tested hair: when it is drawn (DrawStrands .. DrawUnder); blended: added to the transparent queue</param>
        /// <param name="lightMatch">light hair: 1 = the strands average exactly the chosen color (brows stay a little deeper, lashes dark)</param>
        /// <param name="lightContrast">light hair: how much of the texture's light and dark stays (fur shells little: it reads as noise)</param>
        static Material HairMaterial(string name, string tex, bool alphaClip, CullMode cull, float cutoff,
            float spec1, float spec2, float exp1, float exp2, float shellStep = 0f, float shellAO = 0f, float shiftNoise = 0.2f,
            float flowTilt = 0f, float edgeSoftness = 1f, float specBreakup = 0f, float ambientSheen = 0.03f, float blendGain = 0f,
            int drawOrder = 0, float tipFade = 0.3f, float lightMatch = 1f, float lightContrast = 0.6f, bool allowTipDye = true,
            float colorBoost = 1.7f)
        {
            var m = GetMaterial($"{HairMatDir}/{name}.mat", "SlopCreator/Hair");
            m.SetFloat("_EdgeSoftness", edgeSoftness);
            m.SetFloat("_SpecBreakup", specBreakup);
            m.SetFloat("_AmbientSheen", ambientSheen);
            m.SetFloat("_TipFade", tipFade);
            m.SetFloat("_AllowTipDye", allowTipDye ? 1f : 0f);
            m.SetTexture("_BaseMap", HairTexture(tex + ".png"));
            m.SetTexture("_BumpMap", HairTexture(tex + "_N.png"));
            m.SetFloat("_AlphaClip", alphaClip ? 1f : 0f);
            if (alphaClip) m.EnableKeyword("_ALPHATEST_ON"); else m.DisableKeyword("_ALPHATEST_ON");
            m.SetFloat("_Cutoff", cutoff);
            m.SetFloat("_Cull", (float)cull);
            m.SetFloat("_SpecStrength1", spec1);
            m.SetFloat("_SpecStrength2", spec2);
            m.SetFloat("_SpecExp1", exp1);
            m.SetFloat("_SpecExp2", exp2);
            m.SetFloat("_ShellStep", shellStep);
            m.SetFloat("_ShellAO", shellAO);
            m.SetFloat("_ShiftNoise", shiftNoise);
            m.SetFloat("_FlowTilt", flowTilt);
            m.SetFloat("_ColorBoost", colorBoost);
            m.SetFloat("_TexMean", HairTextureMean(tex, alphaClip, cutoff, blendGain > 0f));
            m.SetFloat("_LightMatch", lightMatch);
            m.SetFloat("_LightContrast", lightContrast);
            m.SetFloat("_ShellBlend", 0f);
            m.DisableKeyword("_SHELL_BLEND");
            SetHairBlend(m, blendGain, blendGain > 0f ? RenderQueue.Transparent : RenderQueue.Geometry, drawOrder);
            if (!alphaClip) m.SetFloat("_AlphaToMask", 0f); // opaque cores: alpha is data, and coverage from alpha would cost the early depth test
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>Notes for the validation report: hair FBX materials this pipeline did not know by name (a newer Blender
        /// pass) and what they were remapped to.</summary>
        static readonly List<string> HairMaterialNotes = new List<string>();

        /// <summary>Future-proofing: an FBX material name this pipeline does not know yet (say a new material from a later
        /// Blender pass) would import as a plain embedded material and render as gray plastic. Remap it to the closest
        /// SlopCreator/Hair material by its name and note it for the report, so new styles never render broken.</summary>
        static void RemapUnknownHairMaterials(string path, Dictionary<string, Material> mats)
        {
            var embedded = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Material>().Select(m => m.name).Distinct().ToList();
            if (embedded.Count == 0) return;
            var mi = (ModelImporter)AssetImporter.GetAtPath(path);
            bool changed = false;
            foreach (var name in embedded)
            {
                if (mats.ContainsKey(name)) continue;
                if (!name.StartsWith("M_Hair", StringComparison.OrdinalIgnoreCase))
                {
                    HairMaterialNotes.Add($"{Path.GetFileName(path)}: material '{name}' is not a hair material (left as imported)");
                    continue;
                }
                var fallback = FallbackHairMaterial(name, mats);
                mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), name), fallback);
                HairMaterialNotes.Add($"{Path.GetFileName(path)}: unknown material '{name}' -> {fallback.name} (add it to BuildHair)");
                changed = true;
            }
            if (changed) mi.SaveAndReimport();
        }

        static Material FallbackHairMaterial(string name, Dictionary<string, Material> mats)
        {
            string n = name.ToLowerInvariant();
            string pick =
                n.Contains("beard") ? (n.Contains("shell") ? "M_HairBeardShell" : "M_HairBeard")
                : n.Contains("brow") ? "M_HairBrows"
                : n.Contains("lash") ? "M_HairLashes"
                : n.Contains("edge") ? "M_HairEdges"
                : n.Contains("tie") ? "M_HairTie"
                : n.Contains("braid") ? "M_HairCore_Braids"
                : n.Contains("loc") ? "M_HairCore_Locs"
                : n.Contains("twist") ? "M_HairCore_Twists"
                : n.Contains("wave") ? "M_HairWave"
                : n.Contains("cap") ? "M_HairCap"
                : n.Contains("wavywet") ? "M_HairCards_WavyWet"
                : n.Contains("wet") ? "M_HairCards_Wet"
                : n.Contains("coil") ? "M_HairCards_Coily"
                : n.Contains("curl") ? "M_HairCards_Curly"
                : n.Contains("wav") ? "M_HairCards_Wavy"
                : n.Contains("card") || n.Contains("straight") ? "M_HairCards"
                : n.Contains("fuzz") || n.Contains("frizz") ? "M_HairFuzz"
                : n.Contains("anime") ? "M_HairAnime"
                : n.Contains("core") ? "M_HairPuffCore"
                : "M_HairShell"; // short cuts / waves / shells: coily fur shells read right on every short volume
            return mats[pick];
        }

        /// <summary>Hair materials (shared by every body), material remaps for each hairstyle FBX,
        /// and the HairLibrary the creator uses to look styles up by name and body type.</summary>
        /// <summary>BuildHair lets go of unused assets (memory): the decal and clothing libraries built before it are loaded again from disk
        /// (their builders saved them).</summary>
        static void ReloadLibraries(ref SkinDecalLibrary decals, ref ClothingLibrary clothing)
        {
            decals = AssetDatabase.LoadAssetAtPath<SkinDecalLibrary>(ArtLibraries.DecalLibraryPath);
            clothing = AssetDatabase.LoadAssetAtPath<ClothingLibrary>(ArtLibraries.ClothingLibraryPath);
            if (decals == null || decals.entries.Count == 0) Debug.LogWarning("[SlopCreator] the decal library is empty after the hair step");
            if (clothing == null) Debug.LogWarning("[SlopCreator] the clothing library is missing after the hair step");
        }

        public static HairLibrary BuildHair(List<string> bodies)
        {
            HairMaterialNotes.Clear();
            // hair imported before the hat cut (2026-11-26) has no bind-pose positions yet: import it again once
            // (one mesh at a time, let go every few files: with the drape variants ~200 hair files held at once ran the 14 GB machine out
            // of memory here, 2026-12-02). Letting go unloads EVERY asset nothing in the scene holds, the libraries the caller keeps in
            // locals included (the decal and clothing libraries went "null" and the preset import gave nobody tattoos or an outfit):
            // save first so nothing dirty is lost, and callers load what they hold again afterwards (ReloadLibraries)
            AssetDatabase.SaveAssets();
            int looked = 0;
            foreach (var body in bodies)
                foreach (var path in AssetDatabase.FindAssets("t:Model", new[] { Root + body + "/Hair" }).Select(AssetDatabase.GUIDToAssetPath))
                {
                    var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                    bool stale = mesh != null && !mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord4);
                    mesh = null;
                    if (stale) AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                    if (++looked % 8 == 0) EditorUtility.UnloadUnusedAssetsImmediate();
                }
            EditorUtility.UnloadUnusedAssetsImmediate();
            if (!AssetDatabase.IsValidFolder(HairMatDir)) AssetDatabase.CreateFolder(Root + "Shared", "HairMaterials");
            var tie = LitMaterial(HairMatDir + "/M_HairTie.mat");
            tie.SetColor("_BaseColor", new Color(0.035f, 0.033f, 0.035f));
            tie.SetFloat("_Smoothness", 0.55f);
            EditorUtility.SetDirty(tie);
            // Black hair reads as black with narrow highlights. Broad lobes (low exponents) coat every strand
            // in gray sheen: that made the braids look silver in the first renders. Braids, twists and locs
            // also tilt the highlight with the fiber direction stored in their texture alpha (_FlowTilt).
            // Strengths belong to light intensities around 1 and the real hair albedo (CharacterAppearance.SetLinear).
            var mats = new Dictionary<string, Material>
            {
                // braids: synthetic braiding hair; fibers lean ~45 deg per plait column -> subtle tight chevron glints (not silver)
                ["M_HairCore_Braids"] = HairMaterial("M_HairCore_Braids", "HairCore_Braids", false, CullMode.Back, 0.4f, 0.22f, 0.18f, 260f, 70f, shiftNoise: 0.28f, flowTilt: 0.8f, specBreakup: 0.55f, ambientSheen: 0.012f,
                    drawOrder: DrawStrands, lightContrast: 0.8f),
                // locs: matted (random fiber directions), matte
                ["M_HairCore_Locs"] = HairMaterial("M_HairCore_Locs", "HairCore_Locs", false, CullMode.Back, 0.4f, 0.05f, 0.06f, 90f, 24f, shiftNoise: 0.4f, flowTilt: 0.9f, ambientSheen: 0.016f,
                    drawOrder: DrawStrands, lightContrast: 0.9f),
                // the frizz halo around each freeform loc (make_hair.py LOC_SHELLS): coily fur shells, sparser outward, with the soft
                // broad gray-brown sheen real 4C frizz has (the core under it stays dark and matte); without it locs read as wig ropes
                ["M_HairLocFrizz"] = HairMaterial("M_HairLocFrizz", "HairShell_Coily", true, CullMode.Back, 0.24f, 0.11f, 0.11f, 38f, 9f, 0.62f, 0.9f,
                    edgeSoftness: 2.2f, specBreakup: 0.8f, ambientSheen: 0.06f, drawOrder: DrawShells, lightContrast: 0.5f),
                // two-strand twists: fibers follow the twist helix (~55 deg)
                ["M_HairCore_Twists"] = HairMaterial("M_HairCore_Twists", "HairCore_Twists", false, CullMode.Back, 0.4f, 0.18f, 0.15f, 220f, 55f, shiftNoise: 0.25f, flowTilt: -0.95f, specBreakup: 0.45f, ambientSheen: 0.016f,
                    drawOrder: DrawStrands, lightContrast: 0.8f),
                ["M_HairFuzz"] = HairMaterial("M_HairFuzz", "HairCard_Frizzy", true, CullMode.Off, 0.5f, 0.03f, 0.05f, 45f, 14f,
                    edgeSoftness: 1.8f, specBreakup: 0.6f, ambientSheen: 0.018f, drawOrder: DrawCards),
                // sleek ponytail + combed caps: straight hair with controlled lustrous black sheen
                ["M_HairCards"] = HairMaterial("M_HairCards", "HairCard_Straight", true, CullMode.Off, 0.25f, 0.15f, 0.12f, 180f, 60f, shiftNoise: 0.5f,
                    edgeSoftness: 1.4f, specBreakup: 0.5f, ambientSheen: 0.012f, drawOrder: DrawCards, lightContrast: 0.9f),
                // StrandKit 2C wavy / 3B curly / 4A coily cards (the extra styles of 2026-12-01: loose waves, curls, coils on the
                // afros and tapered cuts). The tighter the curl, the more the strands point every way: broader, broken, weaker
                // highlights (a straight-hair lobe on coils reads as plastic)
                ["M_HairCards_Wavy"] = HairMaterial("M_HairCards_Wavy", "HairCard_Wavy", true, CullMode.Off, 0.25f, 0.13f, 0.11f, 140f, 48f, shiftNoise: 0.55f,
                    edgeSoftness: 1.5f, specBreakup: 0.6f, ambientSheen: 0.014f, drawOrder: DrawCards, lightContrast: 0.9f),
                ["M_HairCards_Curly"] = HairMaterial("M_HairCards_Curly", "HairCard_Curly", true, CullMode.Off, 0.25f, 0.15f, 0.12f, 110f, 34f, shiftNoise: 0.6f,
                    edgeSoftness: 1.6f, specBreakup: 0.75f, ambientSheen: 0.016f, drawOrder: DrawCards, lightContrast: 0.85f),
                ["M_HairCards_Coily"] = HairMaterial("M_HairCards_Coily", "HairCard_Coily", true, CullMode.Off, 0.28f, 0.08f, 0.08f, 60f, 18f, shiftNoise: 0.6f,
                    edgeSoftness: 1.8f, specBreakup: 0.8f, ambientSheen: 0.02f, drawOrder: DrawCards, lightContrast: 0.7f),
                // Wet activator-gloss curls (jheri_curl, 3B) and glossy S-curl waves (s_curl, 2C): sharp specular wet shine, rich dark base
                ["M_HairCards_Wet"] = HairMaterial("M_HairCards_Wet", "HairCard_Curly", true, CullMode.Off, 0.24f, 0.34f, 0.22f, 260f, 82f, shiftNoise: 0.35f,
                    edgeSoftness: 1.5f, specBreakup: 0.25f, ambientSheen: 0.024f, drawOrder: DrawCards, lightContrast: 0.85f, colorBoost: 1.55f),
                ["M_HairCards_WavyWet"] = HairMaterial("M_HairCards_WavyWet", "HairCard_Wavy", true, CullMode.Off, 0.24f, 0.32f, 0.20f, 240f, 76f, shiftNoise: 0.35f,
                    edgeSoftness: 1.5f, specBreakup: 0.25f, ambientSheen: 0.022f, drawOrder: DrawCards, lightContrast: 0.85f, colorBoost: 1.55f),
                // combed caps (puff, ponytail) and the 3D short cuts' fade edge: the hairline thins out softly into the skin
                ["M_HairCap"] = HairMaterial("M_HairCap", "HairCap_Sleek", true, CullMode.Back, 0.25f, 0.24f, 0.20f, 170f, 46f, 0.8f, 0f, 0.3f,
                    edgeSoftness: 2.0f, specBreakup: 0.3f, ambientSheen: 0.012f, drawOrder: DrawUnder, lightContrast: 1.3f, allowTipDye: false),
                // slicked, gelled caps of the extra updos (bun_high, space_buns, man_bun, ponytail_low, bantu_knots: make_hair hair_extra.py,
                // HairCap_Slick): fine streaks, nearly opaque, a narrow highlight that runs along the comb lines; HairCap_Sleek's broad
                // bands read as gray camo blotches over a whole slicked head
                ["M_HairCapSlick"] = HairMaterial("M_HairCapSlick", "HairCap_Slick", true, CullMode.Back, 0.25f, 0.20f, 0.15f, 220f, 60f, 0.8f, 0f, 0.3f,
                    edgeSoftness: 2.0f, specBreakup: 0.25f, ambientSheen: 0.010f, drawOrder: DrawUnder, lightContrast: 0.7f, allowTipDye: false),
                // brushed 360 waves (Pass 9 waves_360): sculpted wave core under velvety shells; vertex R fades it out before the taper
                ["M_HairWave"] = HairMaterial("M_HairWave", "HairWave_360", true, CullMode.Back, 0.25f, 0.11f, 0.10f, 150f, 40f, shellStep: 0.8f, shiftNoise: 0.25f,
                    edgeSoftness: 2.0f, specBreakup: 0.35f, ambientSheen: 0.014f, drawOrder: DrawUnder, lightContrast: 0.6f, allowTipDye: false),
                ["M_HairPuffCore"] = HairMaterial("M_HairPuffCore", "HairShell_Coily", false, CullMode.Back, 0.4f, 0.04f, 0.07f, 45f, 14f, ambientSheen: 0.02f,
                    drawOrder: DrawUnder, lightContrast: 0.5f, allowTipDye: false),
                // coily fur shells (afros, high-top, and the Pass 9 3D short cuts): self-shadowed, matte, feathered tips
                ["M_HairShell"] = HairMaterial("M_HairShell", "HairShell_Coily", true, CullMode.Back, 0.22f, 0.04f, 0.07f, 45f, 14f, 0.55f, 1f,
                    edgeSoftness: 2.2f, specBreakup: 0.7f, ambientSheen: 0.022f, drawOrder: DrawShells, lightContrast: 0.45f, allowTipDye: false),
                // generated brows, lashes and laid edges lie on the skin: alpha blended (soft at any size, no stipple, no hard
                // rim); shellStep feathers brow heads / baby lashes via vertex R. Lashes draw after the cornea and tear film.
                ["M_HairBrows"] = HairMaterial("M_HairBrows", "HairCard_Brow", true, CullMode.Off, 0.32f, 0.04f, 0.05f, 85f, 24f, shellStep: 0.25f,
                    edgeSoftness: 2.2f, specBreakup: 0.6f, ambientSheen: 0.010f, blendGain: 1.75f, drawOrder: -20, tipFade: 0.25f, lightMatch: 0.6f, allowTipDye: false),
                ["M_HairBeard"] = HairMaterial("M_HairBeard", "HairCard_Beard", true, CullMode.Off, 0.28f, 0.06f, 0.10f, 85f, 24f,
                    edgeSoftness: 1.8f, specBreakup: 0.6f, ambientSheen: 0.024f, drawOrder: DrawCards, allowTipDye: false),
                ["M_HairLashes"] = HairMaterial("M_HairLashes", "HairCard_Lash", true, CullMode.Off, 0.28f, 0.04f, 0.05f, 100f, 28f, shellStep: 0.35f,
                    edgeSoftness: 2.0f, specBreakup: 0.5f, ambientSheen: 0.008f, blendGain: 1.45f, drawOrder: 5, tipFade: 0.6f, lightMatch: 0f, allowTipDye: false),
                ["M_HairEdges"] = HairMaterial("M_HairEdges", "HairCard_Edges", true, CullMode.Off, 0.22f, 0.22f, 0.14f, 190f, 44f, shellStep: 0.22f,
                    edgeSoftness: 2.0f, specBreakup: 0.3f, ambientSheen: 0.010f, blendGain: 1.4f, drawOrder: -15, allowTipDye: false),
                // volumetric beards (beard.fbx + Hair/beard_<style>.fbx, tools/blender_scripts/beards.py): fur shells over the painted
                // stubble. Since 2026-12-07 (work/beards/STATUS.md) the shells are combed along the beard's growth and their UVs follow
                // it, so HairShell_BeardFine is straight fine hairs along v (the old HairShell_Beard4C Voronoi curls read as pubic fuzz)
                // and the highlight runs along the hair. A steep cutoff step clears the outer shells into a soft silhouette, broken
                // narrow highlights keep black beard hair from going silver or plastic.
                ["M_HairBeardShell"] = HairMaterial("M_HairBeardShell",
                    HairTexture("HairShell_BeardFine.png") != null ? "HairShell_BeardFine"
                    : HairTexture("HairShell_Beard4C.png") != null ? "HairShell_Beard4C" : "HairShell_Coily",
                    true, CullMode.Back, 0.16f, 0.12f, 0.15f, 110f, 30f, shellStep: 0.74f, shellAO: 0.7f, shiftNoise: 0.35f,
                    // light beards keep most of the texture: a beard is read by its fibers (0.45 flattened white beards into paint).
                    // Black beards read by their sheen along the hair: at 0.07 / 0.11 a full beard was a flat black pelt
                    edgeSoftness: 1.6f, specBreakup: 0.6f, ambientSheen: 0.06f, lightMatch: 0.8f, lightContrast: 1.0f, allowTipDye: false),
                // the natural coily beard (beard_full_coily): tight coils seen from above, matte, broader broken highlights
                ["M_HairBeardShellCoily"] = HairMaterial("M_HairBeardShellCoily",
                    HairTexture("HairShell_BeardCoily.png") != null ? "HairShell_BeardCoily" : "HairShell_Coily",
                    true, CullMode.Back, 0.16f, 0.05f, 0.10f, 50f, 16f, shellStep: 0.74f, shellAO: 0.8f,
                    edgeSoftness: 1.8f, specBreakup: 0.85f, ambientSheen: 0.05f, lightMatch: 0.8f, lightContrast: 0.9f, allowTipDye: false),
                // sculpted shonen anime hair clumps (anime_hair.py): opaque welded manifold locks with smooth toon shading,
                // crisp angel-ring highlight band along UV v, and inverted-hull ink outlines in Anime style mode
                ["M_HairAnime"] = HairMaterial("M_HairAnime", "HairCore_Anime", false, CullMode.Back, 0.4f, 0.16f, 0.12f, 200f, 48f,
                    shiftNoise: 0.16f, ambientSheen: 0.015f, drawOrder: DrawStrands, lightContrast: 0.45f),
                ["M_HairTie"] = tie,
            };
            SetShellBlend(mats["M_HairBeardShell"], 0.94f, 0.78f, 10); // the constants of beards.py (vertex R = (0.94 - 0.78 G) x border)
            SetShellBlend(mats["M_HairBeardShellCoily"], 0.94f, 0.78f, 10);
            AssetDatabase.SaveAssets();

            var lib = AssetDatabase.LoadAssetAtPath<HairLibrary>(HairLibraryPath);
            if (lib == null)
            {
                lib = ScriptableObject.CreateInstance<HairLibrary>();
                AssetDatabase.CreateAsset(lib, HairLibraryPath);
            }
            lib.entries.Clear();
            lib.beards ??= new List<HairLibrary.Entry>();
            lib.beards.Clear();
            lib.drapeVariants ??= new List<HairLibrary.Entry>();
            lib.drapeVariants.Clear();
            foreach (var body in bodies)
            {
                var dir = Folder(body) + "Hair";
                if (!AssetDatabase.IsValidFolder(dir)) continue;
                // labels + painted-scalp density per style, written by make_hair.py
                var metaFile = Path.Combine(ProjectRoot, dir, "styles.json");
                var meta = File.Exists(metaFile)
                    ? JsonUtility.FromJson<StyleMetaList>(File.ReadAllText(metaFile)).styles.ToDictionary(s => s.style)
                    : new Dictionary<string, StyleMeta>();
                foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { dir }))
                {
                    var path = AssetDatabase.GUIDToAssetPath(guid);
                    var mi = (ModelImporter)AssetImporter.GetAtPath(path);
                    bool changed = false;
                    var existing = mi.GetExternalObjectMap();
                    foreach (var kv in mats)
                    {
                        var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), kv.Key);
                        if (!existing.TryGetValue(id, out var cur) || cur != kv.Value)
                        {
                            mi.AddRemap(id, kv.Value);
                            changed = true;
                        }
                    }
                    if (changed) mi.SaveAndReimport();
                    RemapUnknownHairMaterials(path, mats);
                    // beards and fur imported before their shells were sorted (or while their material was still unknown) come in again
                    var imported = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                    if (imported != null && !ShellOrder.IsSorted(imported)) AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                    else HairModels.Unload(imported);   // one model's meshes in memory at a time (the library only names them now)
                    var style = Path.GetFileNameWithoutExtension(path);
                    if (style == "brows" || style == "beard" || style == "lashes") continue; // part of the body (FinishPrefabs), not a hairstyle
                    meta.TryGetValue(style, out var m);
                    if (style.StartsWith(BeardModelPrefix, StringComparison.Ordinal))
                    {
                        // volumetric beards (beard_full / beard_goatee / beard_chinstrap): facial hair the recipe's
                        // beard.style picks (CharacterRecipeApplier.ApplyBeardStyle), never a scalp hairstyle
                        var beardStyle = style.Substring(BeardModelPrefix.Length);
                        lib.beards.Add(new HairLibrary.Entry
                        {
                            style = beardStyle,
                            label = m?.label ?? BeardStyles.Label(beardStyle),
                            paintedDensity = 1f,
                            bodyType = body,
                            resource = HairModels.Index(path, body),
                        });
                        continue;
                    }
                    // a style worn another way (hair_drape.py): <style>__<drape>.fbx
                    int cut = style.IndexOf("__", StringComparison.Ordinal);
                    if (cut > 0)
                    {
                        lib.drapeVariants.Add(new HairLibrary.Entry
                        {
                            style = style.Substring(0, cut),
                            drape = style.Substring(cut + 2),
                            label = style,
                            bodyType = body,
                            resource = HairModels.Index(path, body),
                        });
                        continue;
                    }
                    lib.entries.Add(new HairLibrary.Entry
                    {
                        style = style,
                        label = m?.label ?? style,
                        paintedDensity = m?.paintedDensity ?? 1f,
                        bodyType = body,
                        resource = HairModels.Index(path, body),
                        drape = m?.drape ?? "",
                    });
                }
            }
            // every drape a style can be worn in on its body: its own, the variants imported, and the mirror of a one-shoulder drape
            foreach (var e in lib.entries)
            {
                e.drapes = new List<string>();
                if (string.IsNullOrEmpty(e.drape)) continue;
                e.drapes.Add(e.drape);
                var have = lib.drapeVariants.Where(v => v.style == e.style && v.bodyType == e.bodyType && v.HasModel).Select(v => v.drape).ToList();
                foreach (var (id, _) in HairDrapes.All)
                {
                    if (e.drapes.Contains(id)) continue;
                    var opposite = HairDrapes.Opposite(id);
                    if (have.Contains(id) || (opposite != null && (have.Contains(opposite) || e.drape == opposite))) e.drapes.Add(id);
                }
            }
            EditorUtility.SetDirty(lib);
            int pruned = HairModels.Prune(lib);   // the HairModel of a file no longer in Hair/
            AssetDatabase.SaveAssets();
            if (pruned > 0) Debug.Log($"[SlopCreator] hair models: {pruned} stale HairModel assets removed");
            Debug.Log(HairFarLodBuilder.EnsureAll()); // far levels of the heavy hair meshes (FarShapes), made again only for changed files
            Debug.Log($"[SlopCreator] hair drapes: {string.Join(", ", lib.entries.Where(e => e.drapes.Count > 1).Select(e => $"{e.bodyType}/{e.style} {string.Join("|", e.drapes)}"))}");
            Debug.Log($"[SlopCreator] hair library: {lib.entries.Count} styles ({string.Join(", ", lib.Styles)}), " +
                      $"{lib.beards.Count} beard models ({string.Join(", ", lib.beards.Select(b => b.bodyType + "/" + b.style))})");
            return lib;
        }

        /// <summary>Parts that belong to the body itself and need the hair materials first (made by make_hair.py):
        /// generated brows (Hair/brows.fbx) replace the GoE "Eyebrows" where those render badly, and the beard
        /// cards (Hair/beard.fbx) get a BeardCards component that shows the recipe's facial hair.</summary>
        static void FinishPrefabs(List<string> bodies)
        {
            foreach (var body in bodies)
            {
                var browModel = AssetDatabase.LoadAssetAtPath<GameObject>(Folder(body) + "Hair/brows.fbx");
                var beardModel = AssetDatabase.LoadAssetAtPath<GameObject>(Folder(body) + "Hair/beard.fbx");
                var lashModel = AssetDatabase.LoadAssetAtPath<GameObject>(Folder(body) + "Hair/lashes.fbx");
                if (browModel == null && beardModel == null && lashModel == null) continue;
                var root = PrefabUtility.LoadPrefabContents(PrefabPath(body));
                var parts = root.GetComponent<CharacterParts>() ?? root.AddComponent<CharacterParts>();
                foreach (Transform child in root.transform.Cast<Transform>().ToList())
                    if (child.name.StartsWith("Brows:") || child.name.StartsWith("Beard:") || child.name.StartsWith("Lashes:"))
                        UnityEngine.Object.DestroyImmediate(child.gameObject);
                if (lashModel != null) parts.Attach("Lashes", lashModel); // GoE ships no eyelashes at all
                if (browModel != null)
                {
                    parts.Attach("Brows", browModel);
                    var goeBrows = root.transform.Find("Eyebrows");
                    if (goeBrows != null) goeBrows.gameObject.SetActive(false);
                }
                if (beardModel != null)
                    foreach (var smr in parts.Attach("Beard", beardModel))
                        smr.gameObject.AddComponent<BeardCards>();
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath(body));
                PrefabUtility.UnloadPrefabContents(root);
                Debug.Log($"[SlopCreator] {body}: generated parts attached (lashes: {lashModel != null}, brows: {browModel != null}, beard: {beardModel != null})");
            }
        }

        // ------------------------------------------------------------------ validation

        static void RelaxedPose(GameObject go) => CreatorPose.Relax(go);

        /// <summary>The animation rig works on this prefab (2026-12-07, work/anim_ready/STATUS.md): a rolled hand and upper arm move
        /// their twist bones, an eye bone turned by look-at IK becomes the eye-look shapes (past their range: the bone turned about the
        /// eyeball's own centre), and a face clip's value on the Body reaches the teeth.</summary>
        static bool AnimationRigReport(GameObject go, Animator anim, StringBuilder sb)
        {
            Transform B(HumanBodyBones b) => anim != null && anim.isHuman ? anim.GetBoneTransform(b) : null;
            var rig = go.GetComponent<CharacterRig>();
            var face = go.GetComponent<SlopCreator.LipSync.FaceRig>();
            var parts = new List<string>();
            bool ok = rig != null && face != null;
            if (rig == null) parts.Add("CharacterRig MISSING");
            if (face == null) parts.Add("FaceRig MISSING");

            // twist: the hand rolled 80 degrees about the forearm, the upper arm 60 about itself
            var upper = B(HumanBodyBones.LeftUpperArm);
            var lower = B(HumanBodyBones.LeftLowerArm);
            var hand = B(HumanBodyBones.LeftHand);
            if (rig != null && upper && lower && hand)
            {
                int bones = rig.TwistBoneCount;
                // what the pose itself gives (the creator's arms-down pose rolls the upper arm ~16 deg): the rolls below add to it
                rig.FinishPose();
                float wrist0 = rig.TwistAngle("LeftLowerArmTwist"), shoulder0 = rig.TwistAngle("LeftUpperArmTwist");
                var upperRot = upper.rotation;
                var handRot = hand.rotation;
                hand.rotation = Quaternion.AngleAxis(80f, (hand.position - lower.position).normalized) * handRot;
                upper.rotation = Quaternion.AngleAxis(60f, (lower.position - upper.position).normalized) * upperRot;
                rig.FinishPose();
                float wrist = Mathf.DeltaAngle(wrist0, rig.TwistAngle("LeftLowerArmTwist"));
                float shoulder = Mathf.DeltaAngle(shoulder0, rig.TwistAngle("LeftUpperArmTwist"));
                upper.rotation = upperRot;
                hand.rotation = handRot;
                rig.FinishPose();
                // the twist bones take their share (CharacterRig, 0.5), the avatar the rest (CharacterImportPostprocessor: 2/3, 1/3, 2/3, 1/3)
                var hd = anim.avatar != null ? anim.avatar.humanDescription : default;
                bool avatarOk = anim.avatar != null && Mathf.Abs(hd.upperArmTwist - 2f / 3f) < 0.01f && Mathf.Abs(hd.lowerArmTwist - 1f / 3f) < 0.01f &&
                                Mathf.Abs(hd.upperLegTwist - 2f / 3f) < 0.01f && Mathf.Abs(hd.lowerLegTwist - 1f / 3f) < 0.01f;
                bool twistOk = bones == 8 && Mathf.Abs(wrist - 80f * rig.lowerArmTwist) < 1f && Mathf.Abs(shoulder + 60f * rig.upperArmTwist) < 1f &&
                               Mathf.Abs(wrist) > 20f && avatarOk;
                ok &= twistOk;
                parts.Add($"twist bones {bones}/8 (hand rolled 80 deg -> wrist twist {wrist:+0.0;-0.0} = {rig.lowerArmTwist:0.00} of it, upper arm " +
                          $"rolled 60 -> shoulder end {shoulder:+0.0;-0.0} = {rig.upperArmTwist:0.00} of it, on top of the pose's own {wrist0:0.0} / " +
                          $"{shoulder0:0.0}); avatar twist {hd.upperArmTwist:0.00} / {hd.lowerArmTwist:0.00} / {hd.upperLegTwist:0.00} / " +
                          $"{hd.lowerLegTwist:0.00}{(avatarOk ? "" : " (want 0.67 / 0.33 / 0.67 / 0.33)")}");
            }

            // eyes: the left eye bone turned 0.6 and 1.6 of its shapes' range toward the character's right
            var eye = B(HumanBodyBones.LeftEye);
            if (face != null && eye)
            {
                bool ready = face.EyesReady;
                if (!ready)
                {
                    ok = false;
                    parts.Add("eye bones to shapes NOT READY (eye bones, bind poses or the Eyes mesh not found)");
                }
                else
                {
                    var rot = eye.localRotation;
                    var pos = eye.localPosition;
                    float per = face.LookDegrees(0);   // eyeLookInLeft = the left eye toward the right
                    var centre = face.EyeCentreWorld(0);
                    float boneOff = (centre - eye.position).magnitude * 1000f;
                    var up = go.transform.up;
                    eye.rotation = Quaternion.AngleAxis(0.6f * per, up) * eye.rotation;
                    face.FinishPose();
                    var g1 = face.GazeLeft;
                    bool atRest = Quaternion.Angle(eye.localRotation, rot) < 0.01f && (eye.localPosition - pos).magnitude < 1e-6f;
                    eye.localRotation = rot;
                    eye.localPosition = pos;
                    eye.rotation = Quaternion.AngleAxis(1.6f * per, up) * eye.rotation;
                    face.FinishPose();
                    var g2 = face.GazeLeft;
                    var rem = face.RemainderLeft;
                    float centreMove = (face.EyeCentreWorld(0) - centre).magnitude * 1000f;
                    eye.localRotation = rot;
                    eye.localPosition = pos;
                    face.FinishPose();
                    bool eyeOk = Mathf.Abs(g1.x - 0.6f) < 0.05f && Mathf.Abs(g1.y) < 0.05f && atRest && Mathf.Abs(g2.x - 1f) < 1e-4f &&
                                 Mathf.Abs(rem.x - 0.6f * per) < 0.6f && centreMove < 0.05f;
                    ok &= eyeOk;
                    parts.Add($"eye bone turned 0.6 of the shapes' {per:0.0} deg -> gaze {g1.x:0.00} / {g1.y:0.00}, bone back at bind {atRest}; 1.6 -> " +
                              $"gaze {g2.x:0.00} + {rem.x:0.0} deg on the bone, eyeball centre moved {centreMove:0.000} mm (centre {boneOff:0.0} mm " +
                              "from the bone's pivot)");
                }
            }

            // a face clip animates the Body only: the teeth follow
            if (face != null)
            {
                int synced = face.SyncedShapeCount;
                var body = BodyBind.BodyRenderer(go);
                var teeth = go.GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(r => r.name == "TeethLower");
                int bi = body ? body.sharedMesh.GetBlendShapeIndex("jawOpen") : -1;
                int ti = teeth ? teeth.sharedMesh.GetBlendShapeIndex("jawOpen") : -1;
                if (bi >= 0 && ti >= 0)
                {
                    float was = body.GetBlendShapeWeight(bi), teethWas = teeth.GetBlendShapeWeight(ti);
                    body.SetBlendShapeWeight(bi, 70f);
                    face.FinishPose();
                    float got = teeth.GetBlendShapeWeight(ti);
                    body.SetBlendShapeWeight(bi, was);
                    face.FinishPose();
                    bool syncOk = synced > 0 && Mathf.Abs(got - 70f) < 0.01f && Mathf.Abs(teeth.GetBlendShapeWeight(ti) - teethWas) < 0.01f;
                    ok &= syncOk;
                    parts.Add($"face shapes copied from the Body to the parts {synced}, Body jawOpen 70 -> TeethLower {got:0.0}");
                }
                else
                {
                    ok = false;
                    parts.Add("jawOpen missing on the Body or TeethLower");
                }
            }
            // culling bounds (PartBounds): every renderer's box holds it in any pose its bones can take
            {
                int fitted = 0, total = 0;
                var short_ = new List<string>();
                foreach (var r in go.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    if (r.sharedMesh == null) continue;
                    total++;
                    float need = PartBounds.HalfSize(r);
                    var lb = r.localBounds;
                    float have = Mathf.Min(lb.extents.x - Mathf.Abs(lb.center.x), Mathf.Min(lb.extents.y - Mathf.Abs(lb.center.y), lb.extents.z - Mathf.Abs(lb.center.z)));
                    if (need > 0f && have >= need - 1e-4f) fitted++;
                    else if (need > 0f) short_.Add($"{r.name} {have * 100f:0} of {need * 100f:0} cm");
                }
                bool boundsOk = short_.Count == 0;
                ok &= boundsOk;
                parts.Add($"culling bounds hold any pose on {fitted} of {total} renderers" + (boundsOk ? "" : " (SHORT: " + string.Join(", ", short_) + ")"));
            }
            sb.AppendLine($"Animation rig: {(ok ? "OK" : "FAIL")} | " + string.Join(" | ", parts));
            return ok;
        }

        static bool WriteReport(List<string> names, HairLibrary hairLib = null)
        {
            var sb = new StringBuilder();
            bool ok = true;
            sb.AppendLine($"Unity {Application.unityVersion} | pipeline: {GraphicsSettings.currentRenderPipeline?.GetType().Name ?? "BUILT-IN"} | {DateTime.Now}");
            sb.AppendLine(EnsureRenderSettings());
            // the anime outline pass is off in every material asset (ToonOutlineGate): URP draws it for realistic characters too
            var outlines = ToonOutlinePasses.Sweep();
            bool outlinesOk = outlines.materials > 0 && outlines.stillOn == 0;
            sb.AppendLine($"Toon outline pass: {(outlinesOk ? "OK" : "FAIL")} ({outlines.materials} materials with it, {outlines.stillOn} still on, " +
                          $"{outlines.turnedOff} turned off by this run, {outlines.held} held by anime characters)");
            ok &= outlinesOk;

            foreach (var shaderName in new[] { "SlopCreator/Skin", "SlopCreator/Hair", "SlopCreator/Eye", "SlopCreator/Cornea", "SlopCreator/EyeTear", "SlopCreator/Mouth", "Hidden/SlopCreator/DecalBake",
                                               "SlopCreator/Cloth", "SlopCreator/HairStrand", "SlopCreator/Gem", "SlopCreator/Lens", "SlopCreator/Invisible" })
            {
                var sh = Shader.Find(shaderName);
                bool shOk = sh != null && sh.isSupported && !ShaderUtil.ShaderHasError(sh);
                var messages = sh != null ? ShaderUtil.GetShaderMessages(sh) : Array.Empty<ShaderMessage>();
                int warnings = messages.Count(m => m.severity == UnityEditor.Rendering.ShaderCompilerMessageSeverity.Warning);
                sb.AppendLine($"{shaderName} shader: {(sh == null ? "MISSING" : shOk ? "OK" : "ERRORS")}{(warnings > 0 ? $" ({warnings} warnings)" : "")}");
                foreach (var msg in messages)
                    sb.AppendLine($"  shader {msg.severity}: {msg.message} (line {msg.line}, {msg.file})");
                ok &= shOk;
            }

            if (hairLib != null)
            {
                sb.AppendLine($"=== Hair: {hairLib.entries.Count} styles ===");
                foreach (var e in hairLib.entries)
                {
                    var model = e.Model;   // loads it through its HairModel: a style whose path leads nowhere reads NO MESH here
                    var smrs = model != null ? model.GetComponentsInChildren<SkinnedMeshRenderer>(true) : Array.Empty<SkinnedMeshRenderer>();
                    bool entryOk = smrs.Length > 0 && smrs.All(s => s.sharedMesh != null && s.sharedMaterials.All(m => m != null && !m.shader.name.Contains("Error")));
                    var info = smrs.Length > 0
                        ? $"verts={smrs[0].sharedMesh.vertexCount} shapes={smrs[0].sharedMesh.blendShapeCount} bones={smrs[0].bones.Count(b => b != null)}/{smrs[0].bones.Length} mats={string.Join(",", smrs[0].sharedMaterials.Select(m => m ? m.name : "null"))}"
                        : "NO MESH";
                    var scalp = HairStyles.Scalp(e.style, e.paintedDensity);
                    string scalpInfo = Mathf.Approximately(scalp.paintedDensity, e.paintedDensity) && scalp.part <= 0f
                        ? $"painted scalp x{e.paintedDensity:0.##}"
                        : $"painted scalp x{e.paintedDensity:0.##} -> x{scalp.paintedDensity:0.##}{(scalp.part > 0f ? $", parted scalp {scalp.part:0.##}" : "")}" +
                          $"{(scalp.sleek > 0f ? $", slicked bases {scalp.sleek:0.##}" : "")}{(scalp.partLine > 0f ? ", centre part" : "")} (Unity rule)";
                    sb.AppendLine($"  {e.bodyType}/{e.style} (\"{e.label}\", {scalpInfo}): {(entryOk ? "OK" : "BROKEN")} {info}");
                    ok &= entryOk;
                    HairModels.Unload(model);   // one style's meshes at a time
                }
                // Pass 9 readiness: 3D short cuts show up here once synced; until then the creator paints their stand-in
                foreach (var cut in HairStyles.ShortCuts)
                {
                    var have = hairLib.entries.Where(x => x.style == cut.id && x.HasModel).Select(x => x.bodyType).ToList();
                    sb.AppendLine($"  3D short cut {cut.id}: {(have.Count > 0 ? "imported for " + string.Join(", ", have) : "not imported yet (painted stand-in)")}");
                }
                foreach (var note in HairMaterialNotes) sb.AppendLine("  WARN " + note);
                // volumetric beards (Passes 6-8): none yet is fine; once they exist every material must be one of ours
                var beards = hairLib.beards ?? new List<HairLibrary.Entry>();
                sb.AppendLine($"=== Beard models (volumetric): {beards.Count} ===");
                foreach (var e in beards)
                {
                    var model = e.Model;
                    var smrs = model != null ? model.GetComponentsInChildren<SkinnedMeshRenderer>(true) : Array.Empty<SkinnedMeshRenderer>();
                    var mats = smrs.SelectMany(s => s.sharedMaterials).ToList();
                    bool ours = mats.Count > 0 && mats.All(m => m != null && AssetDatabase.GetAssetPath(m).StartsWith(HairMatDir));
                    bool shell = mats.Any(m => m != null && m.name == BeardCards.ShellMaterialName);
                    bool inOrder = model != null && ShellOrder.IsSorted(model);
                    bool entryOk = smrs.Length > 0 && smrs.All(s => s.sharedMesh != null) && ours && inOrder &&
                                   mats.All(m => m != null && !m.shader.name.Contains("Error"));
                    var info = smrs.Length > 0
                        ? $"verts={smrs.Sum(s => s.sharedMesh != null ? s.sharedMesh.vertexCount : 0)} shapes={smrs[0].sharedMesh?.blendShapeCount ?? 0} " +
                          $"bones={smrs[0].bones.Count(b => b != null)}/{smrs[0].bones.Length} mats={string.Join(",", mats.Select(m => m ? m.name : "null"))}"
                        : "NO MESH";
                    string why = !inOrder ? " (shells out of order: blending would hide the inner hair)"
                               : !ours ? " (a material is not one of Shared/HairMaterials: the FBX material should be named M_HairBeardShell)"
                               : !shell ? " (no M_HairBeardShell material: shown as strand cards, not as a shell)" : "";
                    sb.AppendLine($"  {e.bodyType}/beard_{e.style} (\"{e.label}\"): {(entryOk ? "OK" : "BROKEN")} {info}{why}");
                    ok &= entryOk;
                }
                foreach (var s in BeardStyles.All.Where(s => s.density > 0.45f))
                    if (!beards.Any(b => b.style == s.id && b.HasModel))
                        sb.AppendLine($"  beard_{s.id}.fbx: not imported yet (painted stubble + strand cards / built-in beard)");
                // hair models load on demand (2026-12-04, work/hair_memory/STATUS.md): no hairstyle model may be referenced by the library
                // or the character database, or a game loads every style with them (5.9 GB); the body's own parts (brows, lashes, the
                // built-in beard) belong to the prefabs. And every entry's path must lead to its model (checked without loading it)
                var eager = HairModels.LoadedWithLibrary(HairLibraryPath);
                var lost = hairLib.entries.Concat(hairLib.drapeVariants ?? new List<HairLibrary.Entry>()).Concat(beards)
                    .Where(e => !HairModels.Exists(e.resource))
                    .Select(e => $"{e.bodyType}/{e.style}" + (string.IsNullOrEmpty(e.resource) ? " (no path)" : " -> " + e.resource))
                    .ToList();
                bool onDemand = eager.Count == 0 && lost.Count == 0;
                sb.AppendLine($"Hair models load on demand: {(onDemand ? "OK" : "FAIL")} ({eager.Count} hairstyle models load with the library " +
                              $"or the database{(eager.Count > 0 ? ": " + string.Join(", ", eager.Take(5)) : "")}; {lost.Count} entries whose model " +
                              $"is not where their path says{(lost.Count > 0 ? ": " + string.Join(", ", lost.Take(5)) : "")})");
                ok &= onDemand;
            }

            foreach (var n in names)
            {
                sb.AppendLine($"=== {n} ===");
                var avatar = AssetDatabase.LoadAllAssetsAtPath(FbxPath(n)).OfType<Avatar>().FirstOrDefault();
                bool avOk = avatar != null && avatar.isValid && avatar.isHuman;
                ok &= avOk;
                sb.AppendLine($"Avatar: {(avatar == null ? "MISSING" : $"valid={avatar.isValid} human={avatar.isHuman}")}");

                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath(n));
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                go.transform.position = Vector3.zero;
                var anim = go.GetComponent<Animator>();
                Transform B(HumanBodyBones b) => anim != null && anim.isHuman ? anim.GetBoneTransform(b) : null;
                var hips = B(HumanBodyBones.Hips);
                var head = B(HumanBodyBones.Head);
                var lh = B(HumanBodyBones.LeftHand);
                var rh = B(HumanBodyBones.RightHand);
                var lf = B(HumanBodyBones.LeftFoot);
                var le = B(HumanBodyBones.LeftEye);
                var re = B(HumanBodyBones.RightEye);
                if (hips && head && lh && rh && lf && le && re)
                {
                    sb.AppendLine($"Hips y={hips.position.y:F3}  Head y={head.position.y:F3}  LeftFoot y={lf.position.y:F3}");
                    float faceZ = ((le.position + re.position) * 0.5f - head.position).z;
                    bool facesPlusZ = faceZ > 0;
                    var right = Vector3.Cross(Vector3.up, new Vector3(0, 0, Mathf.Sign(faceZ)));
                    bool mirrored = Vector3.Dot(rh.position - lh.position, right) < 0;
                    sb.AppendLine($"Facing {(facesPlusZ ? "+Z (Unity forward) OK" : "-Z (BACKWARDS)")} | mirrored={mirrored}");
                    ok &= facesPlusZ && !mirrored;
                }
                int unmapped = 0;
                if (anim != null && anim.isHuman)
                    for (int i = 0; i < (int)HumanBodyBones.LastBone; i++)
                    {
                        var hb = (HumanBodyBones)i;
                        if (hb == HumanBodyBones.Jaw) continue;
                        if (anim.GetBoneTransform(hb) == null) { unmapped++; sb.AppendLine($"  unmapped: {hb}"); }
                    }
                sb.AppendLine($"Humanoid bones resolved: {(int)HumanBodyBones.LastBone - 1 - unmapped}/{(int)HumanBodyBones.LastBone - 1} (Jaw left to blendshapes)");
                ok &= unmapped == 0;

                // the jaw must stay out of the Humanoid (a mapped jaw hangs open under clips)
                var jawT = go.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name == "Jaw");
                if (anim != null && anim.isHuman && jawT != null && head != null)
                {
                    bool jawMapped = anim.GetBoneTransform(HumanBodyBones.Jaw) != null;
                    var before = Quaternion.Inverse(head.rotation) * jawT.rotation;
                    RelaxedPose(go);
                    var after = Quaternion.Inverse(head.rotation) * jawT.rotation;
                    float jawMove = Quaternion.Angle(before, after);
                    sb.AppendLine($"Jaw humanoid-mapped={jawMapped} (must be False) | moved by a Humanoid pose: {jawMove:F2} deg (must be 0)");
                    ok &= !jawMapped && jawMove < 0.5f;
                }

                ok &= AnimationRigReport(go, anim, sb);

                foreach (var smr in go.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    var mesh = smr.sharedMesh;
                    var mats = string.Join(",", smr.sharedMaterials.Select(m => m ? $"{m.name}<{m.shader.name}>" : "null"));
                    sb.AppendLine($"  {smr.name,-11} verts={mesh.vertexCount,6} bones={smr.bones.Length,3} shapes={mesh.blendShapeCount,3} mats=[{mats}]");
                    if (smr.sharedMaterials.Any(m => m == null || m.shader == null || m.shader.name.Contains("Error"))) ok = false;
                }
                var bs = go.GetComponent<CharacterBlendshapes>();
                bs.Build(true);
                foreach (var key in new[] { "jawOpen", "eyeBlinkLeft", "FaceBlackFace", "FaceMasculineSculpt", "FaceChiseledModel", "FaceSculptedNose", "BodyHeavy", "mouthSmileLeft" })
                {
                    bool has = bs.Has(key);
                    ok &= has;
                    if (!has) sb.AppendLine($"  shape '{key}': MISSING");
                }
                var look = go.GetComponent<CharacterAppearance>();
                sb.AppendLine($"Appearance: {(look ? $"OK, {look.eyeTextures.Length} eye colors" : "MISSING")}");
                ok &= look != null && look.eyeTextures.Length > 0;
                string bare = UnderwearMask.Check(FbxPath(n), UnderwearPath(n), n == "Female");
                sb.AppendLine($"Default underwear: {(bare == null ? "OK, covers the crotch" : "BROKEN, " + bare)}");
                ok &= bare == null;
                if (look != null)
                {
                    float Uneven(params (string, float)[] shapes) => UnderwearMask.WaistUnevenMm(FbxPath(n), n == "Female", look.waistShapes, shapes);
                    float plain = Uneven(), heavy = Uneven(("BodyHeavy", 1f)), big = Uneven(("BodyHeavy", 0.5f), ("BodyBodybuilderSize", 0.5f)),
                          pregnant = Uneven(("BodyPregnant", 0.8f)), wideHips = Uneven(("BodyBigHips", 0.6f), ("BodyAssLarge", 0.6f));
                    float glued = UnderwearMask.WaistUnevenMm(FbxPath(n), n == "Female", null, ("BodyHeavy", 1f));
                    bool level = heavy >= 0f && heavy < Mathf.Max(20f, 0.75f * glued) && look.waistShapes.Length > 0;
                    sb.AppendLine($"Waistband: {(level ? "OK" : "BROKEN")}, uneven by {plain:0.0} mm (default), {heavy:0.0} (BodyHeavy 1; {glued:0.0} if it stuck to the skin), " +
                                  $"{big:0.0} (heavy + muscle), {pregnant:0.0} (belly), {wideHips:0.0} (hips); {look.waistShapes.Length} body shapes");
                    ok &= level;
                }
                {
                    string builds = CheckBodyTypes(bs, n);
                    sb.AppendLine($"Body types: {(builds == null ? "OK, " + string.Join(", ", CreatorCatalog.BodyTypes.Select(t => t.id)) : "BROKEN, " + builds)}");
                    ok &= builds == null;
                }
                string zones = BodyZoneMask.Check(FbxPath(n), BodyZoneMask.PathFor(Folder(n)), out var zoneSummary);
                sb.AppendLine($"Clothing zones: {(zones == null ? "OK" : "BROKEN, " + zones)} (vertices: {zoneSummary})");
                ok &= zones == null;
                string scalp = ScalpMask.Check(FbxPath(n), ScalpMask.PathFor(Folder(n)), out var scalpSummary);
                sb.AppendLine($"Scalp geometry mask: {(scalp == null ? "OK" : "BROKEN, " + scalp)} ({scalpSummary})");
                ok &= scalp == null;
                string spots = CheckDecalSpots(go);
                sb.AppendLine($"Decal spots: {(spots == null ? $"OK, {DecalPlacements.All.Length}" : "BROKEN, " + spots)}");
                ok &= spots == null;
                {
                    // an old rig only switches personal faces off (and says so here): rebuild the Photo Match model after a head change
                    if (!go.TryGetComponent<PersonalFace>(out var personal))
                        sb.AppendLine($"Personal face: no control points yet (tools/photo_match/build_model.py --body {n}, then build_characters.ps1 -SkipBlender)");
                    else
                    {
                        string face = personal.SelfCheck(out var faceSummary);
                        bool stale = face != null && PersonalFace.CheckHead(personal.CurrentRig, BodyBind.Of(go)) != null;
                        sb.AppendLine($"Personal face: {(face == null ? "OK" : stale ? "WARN, " + face : "BROKEN, " + face)} ({faceSummary})");
                        ok &= face == null || stale;
                    }
                }
                bool mouthMaps = Tex(n, "Mouth_BaseColor.png") != null;
                bool mouthMaskTex = Tex(n, "Mouth_Mask.png") != null;
                sb.AppendLine("Mouth (M_Mouth): " + (mouthMaps
                    ? (mouthMaskTex ? "AAA SlopCreator/Mouth, Mouth_BaseColor + Mouth_Mask" : "photoreal maps, Mouth_BaseColor")
                      + (Tex(n, "Mouth_Normal.png") != null ? " + Mouth_Normal" : " (no Mouth_Normal.png)")
                    : "GoE skin atlas (no Mouth_BaseColor.png yet)"));
                UnityEngine.Object.DestroyImmediate(go);
            }
            ok &= ReportPresets(sb, hairLib);
            sb.AppendLine(ok ? "RESULT: PASS" : "RESULT: FAIL");
            File.WriteAllText(Path.Combine(ReportDir, "unity_validation.txt"), sb.ToString());
            Debug.Log(sb.ToString());
            return ok;
        }

        /// <summary>Every decal spot must find skin: a spot that misses the body puts its tattoo nowhere.</summary>
        static string CheckDecalSpots(GameObject go)
        {
            var bind = BodyBind.Of(go);
            if (bind == null) return "no Body mesh";
            foreach (var spot in DecalPlacements.All)
                foreach (var f in spot.Frames(bind))
                {
                    var onSkin = f.center + f.normal * f.radius;
                    float nearest = bind.Vertices.Min(p => (p - onSkin).sqrMagnitude);
                    if (float.IsNaN(nearest) || nearest > 0.02f * 0.02f) return $"{spot.id} is {Mathf.Sqrt(nearest) * 100f:0.0} cm off the skin";
                }
            return null;
        }

        static bool ReportPresets(StringBuilder sb, HairLibrary hairLib)
        {
            bool ok = true;
            var decals = AssetDatabase.LoadAssetAtPath<SkinDecalLibrary>(ArtLibraries.DecalLibraryPath);
            var clothing = AssetDatabase.LoadAssetAtPath<ClothingLibrary>(ArtLibraries.ClothingLibraryPath);
            sb.AppendLine($"=== Skin decals: {(decals != null ? decals.entries.Count : 0)} | clothing: {(clothing != null ? clothing.items.Count : 0)} pieces, " +
                          $"{(clothing != null ? clothing.items.Count(i => i.HasModel("Male") || i.HasModel("Female")) : 0)} with a model ===");
            foreach (var note in ClothMaterials.Notes) sb.AppendLine("  WARN " + note);
            if (clothing != null)
            {
                var seatBottoms = clothing.items.Select(i => i.waistLayerBottom).Where(id => !string.IsNullOrEmpty(id)).ToHashSet();
                int lodSets = 0, lodBare = 0;
                var lodProblems = new List<string>();
                foreach (var item in clothing.items)
                {
                    int maxTriangles = 0;
                    // one model at a time by its path (ClothingModels), its meshes let go after: all of them at once are ~3 GB
                    foreach (var resource in ClothingModels.Paths(item).Distinct())
                    {
                        var model = ClothingLibrary.LoadModel(resource);
                        if (model == null) continue; // reported by "Clothing models load on demand" below
                        foreach (var smr in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                        {
                            if (smr.sharedMaterials.Any(m => m == null || m.shader == null || m.shader.name.Contains("Error")))
                            {
                                sb.AppendLine($"  clothing {item.id} ({model.name}): BROKEN shader");
                                ok = false;
                            }
                            // every garment material is one of the shared M_Cloth_* assets (ClothMaterials remaps them by name); a garment
                            // still on its FBX's own materials draws with none of the cloth shader (2026-12-09: the jeans' fly and pocket
                            // strips came out white and validation passed)
                            var stray = smr.sharedMaterials.Where(m => m != null && !AssetDatabase.GetAssetPath(m).StartsWith(ClothMaterials.Dir))
                                                           .Select(m => m.name).Distinct().ToList();
                            if (stray.Count > 0)
                            {
                                sb.AppendLine($"  clothing {item.id} ({model.name}): materials not remapped to {ClothMaterials.Dir}: {string.Join(", ", stray)}");
                                ok = false;
                            }
                            if (item.colorways.Any(c => c.print != null) &&
                                !smr.sharedMesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord1))
                            {
                                sb.AppendLine($"  clothing {item.id} ({model.name}): missing print UVs");
                                ok = false;
                            }
                            if (item.slot == ClothingSlot.Neck)
                            {
                                // a chain lies on the skin and is lifted over the worn top by NecklaceFit: it needs its lift shapes + "Fit" UVs
                                var mesh = smr.sharedMesh;
                                var names = new HashSet<string>(Enumerable.Range(0, mesh.blendShapeCount).Select(i =>
                                    CharacterBlendshapes.CleanName(mesh.GetBlendShapeName(i))));
                                bool lifts = Enumerable.Range(0, NecklaceFit.Count).All(k => names.Contains(NecklaceFit.Shape(k))) &&
                                             names.Contains(NecklaceFit.PendantShape);
                                if (!lifts || !mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord1))
                                {
                                    sb.AppendLine($"  clothing {model.name}: necklace without its lift shapes or fit UVs");
                                    ok = false;
                                }
                            }
                            if (!string.IsNullOrEmpty(item.defaultFit))
                            {
                                var mesh = smr.sharedMesh;
                                int triangles = Enumerable.Range(0, mesh.subMeshCount).Sum(i => (int)mesh.GetIndexCount(i) / 3);
                                maxTriangles = Math.Max(maxTriangles, triangles);
                                var shapeNames = new HashSet<string>(Enumerable.Range(0, mesh.blendShapeCount).Select(i =>
                                    CharacterBlendshapes.CleanName(mesh.GetBlendShapeName(i))));
                                if (!shapeNames.IsSupersetOf(new[] { "ClothPoseSeat", GarmentPose.Crouch }))
                                {
                                    sb.AppendLine($"  clothing {model.name}: missing baked pose correction");
                                    ok = false;
                                }
                                if (!string.IsNullOrEmpty(item.waistLayerBottom) &&
                                    !shapeNames.IsSupersetOf(new[] { GarmentPose.LayerWaist, GarmentPose.LayerWaistHeavy,
                                                                    GarmentPose.LayerWaistWide, GarmentPose.LayerWaistHeavyWide,
                                                                    GarmentPose.LayerWaistSkinny, GarmentPose.LayerWaistSkinnyWide,
                                                                    GarmentPose.LayerSeat, GarmentPose.LayerSeatHeavy,
                                                                    GarmentPose.LayerSeatCurve,
                                                                    GarmentPose.LayerCrouch, GarmentPose.LayerCrouchHeavy,
                                                                    "ClothLayerStrideL", "ClothLayerStrideR",
                                                                    "ClothPoseArmLDropped", "ClothPoseArmRDropped" }))
                                {
                                    sb.AppendLine($"  clothing {model.name}: missing baked layers over {item.waistLayerBottom}");
                                    ok = false;
                                }
                                if (seatBottoms.Contains(item.id) &&
                                    !shapeNames.IsSupersetOf(new[] { GarmentPose.SeatSupport, GarmentPose.SeatSupportHeavy, GarmentPose.SeatCurve }))
                                {
                                    sb.AppendLine($"  clothing {model.name}: missing seat support shapes");
                                    ok = false;
                                }
                            }
                        }
                        if (ClothLod.Eligible(item.slot))
                            ClothLods.Check(Resources.Load<ClothingModel>(resource), model, ClothLods.MinVerticesFor(item.slot), resource, lodProblems, ref lodSets, ref lodBare);
                        HairModels.Unload(model);
                    }
                    if (!string.IsNullOrEmpty(item.defaultFit))
                        sb.AppendLine($"  fit {item.id}: Male {item.AvailableFits("Male").Count()}, Female {item.AvailableFits("Female").Count()} cuts, up to {maxTriangles} triangles");
                }
                // clothing models load on demand (2026-12-04, work/clothing_memory/STATUS.md): no garment model may be referenced by the
                // library, the body prefabs or the character database (each body prefab loaded all 289 with the library, 2.7 GB), and
                // every piece's path must lead to its model (checked without loading it)
                var eagerCloth = ClothingModels.LoadedWithLibrary(ArtLibraries.ClothingLibraryPath, new[] { "Male", "Female" }.Select(PrefabPath));
                var lostCloth = clothing.items.SelectMany(i => ClothingModels.Paths(i).Where(r => !ClothingModels.Exists(r)).Select(r => $"{i.id} -> {r}")).ToList();
                bool clothOnDemand = eagerCloth.Count == 0 && lostCloth.Count == 0;
                sb.AppendLine($"Clothing models load on demand: {(clothOnDemand ? "OK" : "FAIL")} ({eagerCloth.Count} garment models load with the library, " +
                              $"the body prefabs or the database{(eagerCloth.Count > 0 ? ": " + string.Join(", ", eagerCloth.Take(5)) : "")}; " +
                              $"{ClothingModels.Paths(clothing).Count()} paths, {lostCloth.Count} not leading to a model" +
                              $"{(lostCloth.Count > 0 ? ": " + string.Join(", ", lostCloth.Take(5)) : "")})");
                ok &= clothOnDemand;
                // levels of detail (2026-12-06): every heavy shoe / jewelry renderer has them, same shapes in the same order, fewer vertices
                bool lodsOk = lodProblems.Count == 0 && lodSets > 0;
                sb.AppendLine($"Clothing levels of detail: {(lodsOk ? "OK" : "FAIL")} ({lodSets} renderers with levels, {lodBare} heavy ones without, " +
                              $"{lodProblems.Count} problems{(lodProblems.Count > 0 ? ": " + string.Join("; ", lodProblems.Take(5)) : "")}; {ClothLods.Report()})");
                ok &= lodsOk;
            }
            foreach (var e in decals != null ? decals.entries : new List<SkinDecalLibrary.Entry>())
                if (e.albedo == null || DecalPlacements.Find(e.placement) == null)
                {
                    sb.AppendLine($"  decal {e.id}: BROKEN ({(e.albedo == null ? "no art" : $"no spot '{e.placement}'")})");
                    ok = false;
                }
            var presets = PresetImport.All();
            sb.AppendLine($"=== Presets: {presets.Count} ===");
            sb.AppendLine("  builds: " + string.Join(", ", CreatorCatalog.BodyTypes.Select(t => $"{presets.Count(p => BuildOf(p.recipe) == t.id)} {t.id}")));
            foreach (var group in presets.GroupBy(p => p.file))
                sb.AppendLine($"  {group.Key}: {group.Count()} ({group.Count(p => p.recipe.bodyType == "Male")} men, {group.Count(p => p.recipe.bodyType == "Female")} women, " +
                              $"{group.Count(p => p.recipe.decals.Count > 0)} with decals)");
            foreach (var (file, r) in presets)
            {
                var bad = PresetImport.Check(r, AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath(r.bodyType)), hairLib, decals, clothing);
                if (bad.Count == 0) continue;
                sb.AppendLine($"  {file}/{r.id}: INVALID: {string.Join("; ", bad)}");
                ok = false;
            }
            foreach (var twin in presets.GroupBy(p => p.recipe.id).Where(g => g.Count() > 1))
            {
                sb.AppendLine($"  id '{twin.Key}' is used {twin.Count()} times ({string.Join(", ", twin.Select(p => p.file))})");
                ok = false;
            }
            return ok;
        }

        /// <summary>The recipe's build, or (older recipes) the one its body sliders read as.</summary>
        static string BuildOf(CharacterRecipe r) =>
            CreatorCatalog.BodyTypeById(r.build) != null ? r.build
                : CreatorCatalog.ClassifyBuild(s => r.shapes.FirstOrDefault(x => x.name == s)?.value ?? 0f, r.bodyType);

        /// <summary>The Body tab's builds on this body (null = fine): every build slider exists, each type sits inside the realistic
        /// limits, never sets both sides of the weight slider, and reads as itself along its whole fine-tune range.</summary>
        static string CheckBodyTypes(CharacterBlendshapes shapes, string body)
        {
            var problems = new List<string>();
            foreach (var s in CreatorCatalog.BodyTypeShapes)
                if (!shapes.Has(s)) problems.Add($"no {s}");
            foreach (var t in CreatorCatalog.BodyTypes)
                for (float at = -1f; at <= 1.001f; at += 0.25f)
                {
                    var v = CreatorCatalog.BodyTypeAt(t, body, at);
                    float Get(string s) => v.TryGetValue(s, out var x) ? x : 0f;
                    if (Get("BodyHeavy") > 0f && Get("BodyEmaciated") > 0f) problems.Add($"{t.id} at {at:0.##}: heavy and skinny at once");
                    foreach (var kv in v)
                        if (kv.Value > CreatorCatalog.BodyRoom(kv.Key, Get, body) + 1e-4f) problems.Add($"{t.id} at {at:0.##}: {kv.Key} {kv.Value:0.###} past its limit");
                    string reads = CreatorCatalog.ClassifyBuild(Get, body);
                    if (reads != t.id) problems.Add($"{t.id} at {at:0.##} reads as {reads}");
                }
            return problems.Count == 0 ? null : string.Join("; ", problems.Distinct().Take(6));
        }

        // ------------------------------------------------------------------ previews

        /// <summary>The concept lineup: the previews' standard cast (every preset: PresetImport.All).</summary>
        public static List<CharacterRecipe> LoadPresets() => PresetImport.Lineup();

        internal static void Snap(Camera cam, int w, int h, string file)
        {
            // batch renders happen inside one frame: force skinned meshes to re-skin for every shot
            foreach (var smr in UnityEngine.Object.FindObjectsByType<SkinnedMeshRenderer>(FindObjectsInactive.Exclude))
                smr.forceMatrixRecalculationPerRender = true;
            // the game's own 4x MSAA: 8x would show hair and beard edges smoother than players get them
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
            cam.targetTexture = rt;
            cam.Render();
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            cam.targetTexture = null;
            File.WriteAllBytes(Path.Combine(PreviewDir, file), tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            rt.Release();
            UnityEngine.Object.DestroyImmediate(rt);
            Debug.Log("[SlopCreator] wrote preview " + file);
        }

        static Light AddLight(string name, Color color, float intensity, Vector3 euler, bool shadows)
        {
            var l = new GameObject(name).AddComponent<Light>();
            l.type = LightType.Directional;
            l.color = color;
            l.intensity = intensity;
            l.shadows = shadows ? LightShadows.Soft : LightShadows.None;
            l.transform.rotation = Quaternion.Euler(euler);
            return l;
        }

        /// <summary>The 3-point studio rig (also used by CharacterCreatorSceneBuilder, so the creator matches the previews).</summary>
        internal struct LookDevRig
        {
            public Light key, fill, rim;
            public Volume volume;
        }

        static Cubemap LoadHdri(string name)
        {
            var path = CharacterImportPostprocessor.HdriRoot + name + ".exr";
            return AssetDatabase.LoadAssetAtPath<Cubemap>(path);
        }

        internal static void ApplyLightingPreset(LookDevRig rig, Camera cam, string preset)
        {
            string hdriName = preset == "overcast" ? "urban_street_01_2k"
                            : preset == "night"    ? "shanghai_bund_2k"
                            : "studio_small_08_2k";
            var cube = LoadHdri(hdriName);
            if (cube != null)
            {
                RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
                RenderSettings.customReflectionTexture = cube;
                // Keep reflectionIntensity moderate so unclipped studio HDRI softboxes don't turn matte skin glossy
                RenderSettings.reflectionIntensity = preset == "night" ? 0.35f : 0.26f;
            }
            else
            {
                RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
            }

            // Levels are matched to concept/aaa/sheets/lookdev_*.png with real skin albedo. Colors here are sRGB (Unity turns
            // light and ambient colors linear), so an ambient of 0.45 is about 0.17 of light.
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.sun = rig.key; // the key is always the shadow-casting main light, however bright the rim is
            if (preset == "overcast")
            {
                RenderSettings.ambientSkyColor = new Color(0.83f, 0.855f, 0.89f);
                RenderSettings.ambientEquatorColor = new Color(0.75f, 0.745f, 0.735f);
                RenderSettings.ambientGroundColor = new Color(0.45f, 0.43f, 0.41f);
                rig.key.color = new Color(0.96f, 0.98f, 1.0f);  rig.key.intensity = 0.42f; rig.key.transform.rotation = Quaternion.Euler(46f, 160f, 0f);
                rig.fill.color = new Color(0.92f, 0.95f, 1.0f); rig.fill.intensity = 0.14f; rig.fill.transform.rotation = Quaternion.Euler(20f, 225f, 0f);
                rig.rim.color = new Color(0.90f, 0.94f, 1.0f);  rig.rim.intensity = 0.35f; rig.rim.transform.rotation = Quaternion.Euler(24f, -18f, 0f);
                if (cam != null) cam.backgroundColor = new Color(0.48f, 0.50f, 0.53f);
            }
            else if (preset == "night")
            {
                RenderSettings.ambientSkyColor = new Color(0.17f, 0.23f, 0.36f);
                RenderSettings.ambientEquatorColor = new Color(0.27f, 0.21f, 0.20f);
                RenderSettings.ambientGroundColor = new Color(0.16f, 0.12f, 0.10f);
                // Warm orange sodium streetlight overhead + crisp cool blue neon fill on the shadow cheek
                rig.key.color = new Color(1.0f, 0.68f, 0.38f);   rig.key.intensity = 0.95f; rig.key.transform.rotation = Quaternion.Euler(44f, 148f, 0f);
                rig.fill.color = new Color(0.36f, 0.62f, 1.0f);  rig.fill.intensity = 0.28f; rig.fill.transform.rotation = Quaternion.Euler(8f, 256f, 0f);
                rig.rim.color = new Color(0.40f, 0.72f, 1.0f);   rig.rim.intensity = 0.85f; rig.rim.transform.rotation = Quaternion.Euler(16f, -26f, 0f);
                if (cam != null) cam.backgroundColor = new Color(0.06f, 0.08f, 0.12f);
            }
            else // "studio": sculptural Rembrandt portrait light. A higher key (40 degrees up, 48 degrees to the character's
                 // left) carves the brow ridge, eye sockets, cheekbones, nasolabial planes and jaw; a soft, slightly cool, low
                 // fill lifts the shadow side (about 1:3); a clean rim from behind separates hair, head and shoulders. Ambient
                 // stays low: a strong flat ambient is what washed the face out and made it read gamey.
            {
                RenderSettings.ambientSkyColor = new Color(0.45f, 0.465f, 0.49f);
                RenderSettings.ambientEquatorColor = new Color(0.42f, 0.405f, 0.39f);
                RenderSettings.ambientGroundColor = new Color(0.30f, 0.29f, 0.28f);
                rig.key.color = new Color(1.0f, 0.955f, 0.90f);   rig.key.intensity = 0.80f; rig.key.transform.rotation = Quaternion.Euler(40f, 132f, 0f);
                rig.fill.color = new Color(0.93f, 0.955f, 1.0f);  rig.fill.intensity = 0.26f; rig.fill.transform.rotation = Quaternion.Euler(10f, 232f, 0f);
                rig.rim.color = new Color(0.92f, 0.95f, 1.0f);    rig.rim.intensity = 1.0f; rig.rim.transform.rotation = Quaternion.Euler(26f, -25f, 0f);
                if (cam != null) cam.backgroundColor = new Color(0.36f, 0.37f, 0.39f);
            }
        }

        internal static LookDevRig SetupStudio(Scene scene)
        {
            var rig = new LookDevRig
            {
                key = AddLight("Key", new Color(1f, 0.95f, 0.88f), 1.60f, new Vector3(28f, 148f, 0f), true),
                fill = AddLight("Fill", new Color(0.92f, 0.94f, 1f), 0.70f, new Vector3(12f, 218f, 0f), false),
                rim = AddLight("Rim", new Color(0.90f, 0.94f, 1f), 0.60f, new Vector3(18f, -26f, 0f), false),
            };

            var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
            floor.name = "Floor";
            floor.transform.localScale = Vector3.one * 3f;
            var floorMat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            floorMat.SetColor("_BaseColor", new Color(0.30f, 0.30f, 0.31f));
            floorMat.SetFloat("_Smoothness", 0.04f);
            floorMat.SetFloat("_EnvironmentReflections", 0f);
            floorMat.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            floor.GetComponent<MeshRenderer>().sharedMaterial = floorMat;

            // Neutral filmic grading preserves true warm cocoa/umber hue & dark shadow legibility without
            // ACES's dark-toe crush & orange saturation shift on deep skin tones.
            var volGo = new GameObject("Post");
            var vol = volGo.AddComponent<Volume>();
            vol.isGlobal = true;
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            var tm = profile.Add<Tonemapping>(true);
            tm.mode.Override(TonemappingMode.Neutral);
            var ca = profile.Add<ColorAdjustments>(true);
            ca.postExposure.Override(0.28f);
            ca.contrast.Override(3f);
            ca.saturation.Override(2f);
            var bloom = profile.Add<Bloom>(true);
            bloom.intensity.Override(0.08f);
            bloom.threshold.Override(1.30f);
            var vig = profile.Add<Vignette>(true);
            vig.intensity.Override(0.14f);
            vig.smoothness.Override(0.45f);
            vol.sharedProfile = profile;
            rig.volume = vol;

            ApplyLightingPreset(rig, null, "studio");
            return rig;
        }

        internal static Camera MakeCamera()
        {
            var cam = new GameObject("Preview Camera").AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.42f, 0.43f, 0.45f);
            cam.nearClipPlane = 0.05f;
            var data = cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            return cam;
        }

        static Texture2D ReadPng(string file)
        {
            var t = new Texture2D(2, 2);
            t.LoadImage(File.ReadAllBytes(Path.Combine(PreviewDir, file)));
            return t;
        }

        /// <summary>Every hairstyle on one body: a grid of up to 6 styles per block, each block a front
        /// three-quarter row above a back row (styles in alphabetical order).</summary>
        /// <summary>Hair QA sheet: every style of the body (or only <c>-hairStyles a,b,c</c>), one camera per row of each block
        /// (<c>-hairViews front34,back,side,front,top</c>; default front three-quarter over back).</summary>
        static void RenderHairSheet(Scene scene, Camera cam, string body, HairLibrary lib)
        {
            var onlyBody = Arg("-hairBody");
            if (!string.IsNullOrEmpty(onlyBody) && !string.Equals(onlyBody, body, StringComparison.OrdinalIgnoreCase)) return;
            var rawOnly = Arg("-hairStyles")?.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries).Select(s => s.Trim()).ToList();
            List<string> specs;
            if (rawOnly != null && rawOnly.Count > 0)
            {
                var meshSet = lib.entries.Where(e => e.bodyType == body).Select(e => e.style).ToHashSet();
                specs = rawOnly.Where(spec =>
                {
                    string baseStyle = spec.Split('+')[0];
                    return meshSet.Contains(baseStyle) || CreatorCatalog.Painted(baseStyle) != null;
                }).ToList();
            }
            else
            {
                specs = lib.entries.Where(e => e.bodyType == body).Select(e => e.style).OrderBy(s => s).ToList();
            }
            if (specs.Count == 0) return;
            var views = (Arg("-hairViews") ?? "front34,back").Split(',').Select(v => v.Trim()).Where(v => v.Length > 0).ToList();
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath(body));
            int cw = 420, ch = 520, cols = Mathf.Min(6, specs.Count), nv = views.Count;
            int blocks = (specs.Count + cols - 1) / cols;
            var sheet = new Texture2D(cw * cols, ch * nv * blocks, TextureFormat.RGB24, false);
            sheet.SetPixels(Enumerable.Repeat(new Color(0.25f, 0.25f, 0.26f), sheet.width * sheet.height).ToArray());
            for (int i = 0; i < specs.Count; i++)
            {
                int col = i % cols, block = i / cols;
                var tokens = specs[i].Split('+');
                string styleId = tokens[0];
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                go.transform.position = new Vector3(60, 0, 0);
                bool isAnime = HairStyles.IsAnimeStyle(styleId);
                var r = new CharacterRecipe
                {
                    bodyType = body, skinTone = 0.7f, undertone = 0.3f,
                    style = isAnime ? ArtStyles.Anime : ArtStyles.Realistic,
                    hair = new HairSettings
                    {
                        style = styleId, density = 1f, fadeHeight = 0.2f, fadeMin = 0.6f, lineUp = 0.9f,
                        color = isAnime ? (styleId == "anime_wild_flare" ? "#E8BC2E" : "#1B243B") : "#1c1714",
                    },
                };
                CreatorCatalog.ApplyPaintedDefaults(r.hair, styleId); // the scalp the creator gives this style
                // Optional QA modifiers in -hairStyles: style+part:left+design:two_lines+tip:#CFAE7C:0.4+lu:0.1+shape:burst+col:#8A6142
                for (int ti = 1; ti < tokens.Length; ti++)
                {
                    var kv = tokens[ti].Split(':');
                    if (kv.Length < 2) continue;
                    var inv = System.Globalization.CultureInfo.InvariantCulture;
                    switch (kv[0])
                    {
                        case "part": r.hair.hardPart = kv[1]; break;
                        case "design": r.hair.design = kv[1]; break;
                        case "shape": r.hair.fadeShape = kv[1]; break;
                        case "col": r.hair.color = kv[1]; break;
                        case "lu": if (float.TryParse(kv[1], System.Globalization.NumberStyles.Float, inv, out var lu)) r.hair.lineUp = lu; break;
                        case "tip":
                            r.hair.tipColor = kv[1];
                            r.hair.tipLength = kv.Length >= 3 && float.TryParse(kv[2], System.Globalization.NumberStyles.Float, inv, out var tl) ? tl : 0.42f;
                            break;
                        // hair-fit QA (2026-12-02): drape:back|front|left|right, wear:<item id>|<item id> (clothes), build:heavy, sk:BodySuperBreast=0.8
                        case "drape": r.hair.drape = kv[1]; break;
                        case "wear":
                            // id or id@colorway (2026-12-06, work/jacket_fix: the creator's Matte Black puffer)
                            foreach (var id in kv[1].Split('|'))
                                if (id.Length > 0)
                                {
                                    var at = id.Split('@');
                                    r.outfit.Add(new OutfitSetting { id = at[0], colorway = at.Length > 1 ? at[1] : "" });
                                }
                            break;
                        case "build":
                            if (CreatorCatalog.BodyTypeById(kv[1]) is { } bt)
                                foreach (var b in CreatorCatalog.BodyTypeValues(bt, body))
                                    if (b.Value > 0f) r.shapes.Add(new ShapeValue { name = b.Key, value = b.Value });
                            break;
                        case "sk":
                            var nv2 = kv[1].Split('=');
                            if (nv2.Length == 2 && float.TryParse(nv2[1], System.Globalization.NumberStyles.Float, inv, out var sv))
                                r.shapes.Add(new ShapeValue { name = nv2[0], value = sv });
                            break;
                    }
                }
                r.shapes.Add(new ShapeValue { name = "FaceBlackFace", value = 0.6f });
                r.shapes.Add(new ShapeValue { name = "FaceBrowDown", value = body == "Male" ? MaleLook.BrowDown : FemaleLook.BrowDown });
                r.shapes.Add(new ShapeValue { name = "eyeBlinkLeft", value = body == "Male" ? MaleLook.Blink : FemaleLook.Blink });
                r.shapes.Add(new ShapeValue { name = "eyeBlinkRight", value = body == "Male" ? MaleLook.Blink : FemaleLook.Blink });
                r.shapes.Add(new ShapeValue { name = "eyeSquintLeft", value = body == "Male" ? MaleLook.Squint : FemaleLook.Squint });
                r.shapes.Add(new ShapeValue { name = "eyeSquintRight", value = body == "Male" ? MaleLook.Squint : FemaleLook.Squint });
                CharacterRecipeApplier.Apply(go, r, lib);
                RelaxedPose(go);
                var head = go.GetComponent<Animator>().GetBoneTransform(HumanBodyBones.Head);
                // front34: front three-quarter, framed from the shoulders up to a high puff; back: from behind, framed lower so
                // mid-back braids fit; side: profile; front: straight on (bangs, face framing); top: from above and behind (parts, rows)
                for (int vi = 0; vi < nv; vi++)
                {
                    var (aim, offset, fov) = views[vi] switch
                    {
                        "back" => (new Vector3(0, -0.06f, 0), new Vector3(-0.3f, 0.08f, -1.35f), 34f),
                        "side" => (new Vector3(0, 0.02f, 0), new Vector3(1.3f, 0.06f, 0.05f), 30f),
                        "front" => (new Vector3(0, 0.05f, 0), new Vector3(0f, 0.04f, 1.3f), 30f),
                        "top" => (new Vector3(0, 0.08f, -0.02f), new Vector3(0.15f, 0.95f, -0.75f), 22f),
                        // close-ups of the head (hairline, parts, strand detail)
                        "head34" => (new Vector3(0, 0.10f, 0), new Vector3(0.36f, 0.05f, 0.60f), 29f),
                        "headside" => (new Vector3(0, 0.09f, 0), new Vector3(0.66f, 0.04f, 0.04f), 28f),
                        "headback" => (new Vector3(0, 0.05f, 0), new Vector3(-0.22f, 0.22f, -0.58f), 28f),
                        // close-ups of the neck (2026-12-06, work/jacket_fix): a jacket's collar, its front ends, hair over it
                        "neck" => (new Vector3(0, -0.12f, 0.04f), new Vector3(0.08f, 0.05f, 0.62f), 24f),
                        "neck34" => (new Vector3(0, -0.11f, 0.01f), new Vector3(0.40f, 0.07f, 0.48f), 26f),
                        "neckside" => (new Vector3(0, -0.10f, -0.03f), new Vector3(0.64f, 0.04f, -0.08f), 26f),
                        "neckback" => (new Vector3(0, -0.11f, -0.05f), new Vector3(-0.16f, 0.10f, -0.62f), 26f),
                        _ => (new Vector3(0, 0.09f, 0), new Vector3(0.62f, 0.05f, 1.2f), 32f),
                    };
                    var target = head.position + aim;
                    cam.fieldOfView = fov;
                    cam.transform.position = target + offset;
                    cam.transform.LookAt(target);
                    Snap(cam, cw, ch, "_hair.png");
                    var cell = ReadPng("_hair.png");
                    sheet.SetPixels(col * cw, (blocks - 1 - block) * nv * ch + (nv - 1 - vi) * ch, cw, ch, cell.GetPixels());
                    UnityEngine.Object.DestroyImmediate(cell);
                }
                UnityEngine.Object.DestroyImmediate(go);
            }
            sheet.Apply();
            var outName = Arg("-hairOut") ?? $"unity_hair_{body.ToLowerInvariant()}{(rawOnly != null ? "_sel" : "")}.png";
            File.WriteAllBytes(Path.Combine(PreviewDir, outName), sheet.EncodeToPNG());
            File.Delete(Path.Combine(PreviewDir, "_hair.png"));
            Debug.Log($"[SlopCreator] hair sheet {body} ({outName}): {string.Join(", ", specs)}");
        }

        /// <summary>Dedicated shonen anime hairstyles QA sheet on one body rendered in Anime style mode
        /// (cel shading, angel-ring hair highlights, inverted-hull ink outlines): front 3/4 row above back row.</summary>
        static void RenderAnimeHairSheet(Scene scene, Camera cam, string body, HairLibrary lib)
        {
            var imported = lib.entries.Where(e => e.bodyType == body && HairStyles.IsAnimeStyle(e.style))
                .Select(e => e.style).ToHashSet();
            var styles = HairStyles.AnimeStyles.Select(s => s.id).Where(imported.Contains).ToList();
            foreach (var extra in imported.Where(s => !styles.Contains(s)).OrderBy(s => s)) styles.Add(extra);
            if (styles.Count == 0) return;
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath(body));
            var palette = new Dictionary<string, string>
            {
                ["anime_spiky_hero"] = "#182034",
                ["anime_wild_flare"] = "#E8BC2E",
                ["anime_swept_rival"] = "#141828",
                ["anime_wolf_shag"] = "#D6DCE8",
                ["anime_high_tail"] = "#A8202C",
                ["anime_loc_spikes"] = "#1C1822",
                ["anime_spiky"] = "#2454A8",
            };
            int cw = 420, ch = 520, cols = Mathf.Min(6, styles.Count);
            int blocks = (styles.Count + cols - 1) / cols;
            var sheet = new Texture2D(cw * cols, ch * 2 * blocks, TextureFormat.RGB24, false);
            sheet.SetPixels(Enumerable.Repeat(new Color(0.24f, 0.25f, 0.28f), sheet.width * sheet.height).ToArray());
            for (int i = 0; i < styles.Count; i++)
            {
                int col = i % cols, block = i / cols;
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                go.transform.position = new Vector3(60, 0, 0);
                string hex = palette.TryGetValue(styles[i], out var c) ? c : "#1B243B";
                var r = new CharacterRecipe
                {
                    bodyType = body, skinTone = 0.65f, undertone = 0.3f,
                    style = ArtStyles.Anime,
                    hair = new HairSettings { style = styles[i], density = 1f, fadeHeight = 0.22f, fadeMin = 0.45f, lineUp = 0.9f, color = hex },
                };
                CreatorCatalog.ApplyPaintedDefaults(r.hair, styles[i]);
                r.shapes.Add(new ShapeValue { name = "FaceBlackFace", value = 0.45f });
                r.shapes.Add(new ShapeValue { name = "FaceBrowDown", value = body == "Male" ? MaleLook.BrowDown : 0.25f });
                CharacterRecipeApplier.Apply(go, r, lib);
                RelaxedPose(go);
                var head = go.GetComponent<Animator>().GetBoneTransform(HumanBodyBones.Head);
                foreach (var (row, aim, offset, fov) in new[]
                {
                    (1, new Vector3(0, 0.11f, 0), new Vector3(0.68f, 0.06f, 1.32f), 34f),
                    (0, new Vector3(0, 0.06f, 0), new Vector3(-0.36f, 0.09f, -1.42f), 35f),
                })
                {
                    var target = head.position + aim;
                    cam.fieldOfView = fov;
                    cam.transform.position = target + offset;
                    cam.transform.LookAt(target);
                    Snap(cam, cw, ch, "_anime_hair.png");
                    var cell = ReadPng("_anime_hair.png");
                    sheet.SetPixels(col * cw, (blocks - 1 - block) * 2 * ch + row * ch, cw, ch, cell.GetPixels());
                    UnityEngine.Object.DestroyImmediate(cell);
                }
                UnityEngine.Object.DestroyImmediate(go);
            }
            sheet.Apply();
            File.WriteAllBytes(Path.Combine(PreviewDir, $"unity_anime_hair_{body.ToLowerInvariant()}.png"), sheet.EncodeToPNG());
            File.Delete(Path.Combine(PreviewDir, "_anime_hair.png"));
            Debug.Log($"[SlopCreator] anime hair sheet {body}: {string.Join(", ", styles)}");
        }

        /// <summary>Every facial hair style (BeardStyles.All, left to right) on the body's first preset face: front
        /// three-quarter row above a profile row. Styles with a volumetric beard model show it; the others show the
        /// painted stubble + strand cards. Bodies with no facial hair parts at all are skipped (returns false).</summary>
        static bool RenderBeardSheet(Scene scene, Camera cam, string body, HairLibrary lib, List<CharacterRecipe> presets, string outPath)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath(body));
            if (prefab == null) return false;
            bool cards = prefab.GetComponentsInChildren<BeardCards>(true).Length > 0;
            bool shells = lib != null && lib.beards != null && lib.beards.Any(b => b.bodyType == body && b.HasModel);
            if (!cards && !shells) return false;
            var source = presets?.FirstOrDefault(p => p.bodyType == body) ?? new CharacterRecipe { bodyType = body };
            var styles = BeardStyles.All;
            int cw = 360, ch = 420;
            var sheet = new Texture2D(cw * styles.Length, ch * 2, TextureFormat.RGB24, false);
            string tmp = Path.Combine(Path.GetDirectoryName(outPath)!, "_beard.png");
            for (int i = 0; i < styles.Length; i++)
            {
                var r = CharacterRecipe.FromJson(source.ToJson(false));
                BeardStyles.ApplyTo(r.beard, styles[i].id);
                r.beard.color = r.hair != null && !string.IsNullOrEmpty(r.hair.color) ? r.hair.color : "#141110";
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                go.transform.position = new Vector3(90, 0, 0);
                CharacterRecipeApplier.Apply(go, r, lib);
                RelaxedPose(go);
                var head = go.GetComponent<Animator>().GetBoneTransform(HumanBodyBones.Head);
                // lower face: between the nose and the chin, a little in front of the head bone
                var target = head.position + new Vector3(0f, 0.02f, 0.04f) * go.transform.localScale.y;
                foreach (var (row, offset) in new[] { (1, new Vector3(-0.36f, 0.03f, 0.62f)), (0, new Vector3(-0.72f, 0.02f, 0.04f)) })
                {
                    cam.fieldOfView = 20f;
                    cam.transform.position = target + offset;
                    cam.transform.LookAt(target);
                    Snap(cam, cw, ch, tmp);
                    var cell = new Texture2D(2, 2);
                    cell.LoadImage(File.ReadAllBytes(tmp));
                    sheet.SetPixels(i * cw, row * ch, cw, ch, cell.GetPixels());
                    UnityEngine.Object.DestroyImmediate(cell);
                }
                UnityEngine.Object.DestroyImmediate(go);
            }
            sheet.Apply();
            File.WriteAllBytes(outPath, sheet.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(sheet);
            File.Delete(tmp);
            var withModel = styles.Where(s => lib != null && lib.FindBeard(s.id, body)?.HasModel == true).Select(s => s.id).ToList();
            Debug.Log($"[SlopCreator] beard sheet {body}: {string.Join(", ", styles.Select(s => s.id))} " +
                      $"(volumetric: {(withModel.Count > 0 ? string.Join(", ", withModel) : "none yet")}) -> {outPath}");
            return true;
        }

        /// <summary>Only the facial hair sheet, into any PNG path (no other previews, nothing saved). Used to check
        /// the beard code without a full pipeline run: CharacterCreatorSceneBuilder.Batch -ccBeardSheet &lt;png&gt;.</summary>
        public static void RenderBeardPreview(string pngPath)
        {
            ShaderUtil.allowAsyncCompilation = false;
            using var shadows = new PortraitShadows(12f);
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(pngPath))!);
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var lib = AssetDatabase.LoadAssetAtPath<HairLibrary>(HairLibraryPath); // after NewScene (it unloads unused assets)
            var rig = SetupStudio(scene);
            var cam = MakeCamera();
            ApplyLightingPreset(rig, cam, "studio");
            cam.transform.position = new Vector3(0, 1.0f, 6f);
            cam.transform.LookAt(new Vector3(0, 0.95f, 0));
            Snap(cam, 64, 64, Path.GetFullPath(pngPath) + ".warmup.png");
            File.Delete(Path.GetFullPath(pngPath) + ".warmup.png");
            var presets = LoadPresets();
            foreach (var body in CharacterNames())
            {
                var path = CharacterNames().Count > 1
                    ? Path.Combine(Path.GetDirectoryName(Path.GetFullPath(pngPath))!, Path.GetFileNameWithoutExtension(pngPath) + "_" + body.ToLowerInvariant() + ".png")
                    : Path.GetFullPath(pngPath);
                RenderBeardSheet(scene, cam, body, lib, presets, path);
            }
        }

        static void RenderPreviews(List<string> names, HairLibrary hairLib = null)
        {
            using (new PortraitShadows(12f)) RenderPreviewSheets(names, hairLib);
        }

        static void RenderPreviewSheets(List<string> names, HairLibrary hairLib)
        {
            ShaderUtil.allowAsyncCompilation = false; // first frames would otherwise use placeholder shaders
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            // a Single-mode scene change unloads unused assets, which kills the HairLibrary reference
            // we were handed (it then compares == null and every character renders bald): re-load it
            var reloaded = AssetDatabase.LoadAssetAtPath<HairLibrary>(HairLibraryPath);
            if (reloaded != null) hairLib = reloaded;
            Debug.Log($"[SlopCreator] previews: hair library {(hairLib != null ? $"{hairLib.entries.Count} entries" : "NONE")}");
            var rig = SetupStudio(scene);
            var cam = MakeCamera();
            ApplyLightingPreset(rig, cam, "studio");

            var presets = LoadPresets();
            var spawned = new List<(CharacterRecipe recipe, GameObject go)>();
            float spacing = 0.78f;
            for (int i = 0; i < presets.Count; i++)
            {
                var r = presets[i];
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath(r.bodyType));
                if (prefab == null) { Debug.LogWarning($"[SlopCreator] no prefab for body type {r.bodyType}"); continue; }
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                go.name = r.displayName;
                // the camera looks down -Z, so +X is screen-left: preset order reads left to right
                go.transform.position = new Vector3(((presets.Count - 1) * 0.5f - i) * spacing, 0, 0);
                CharacterRecipeApplier.Apply(go, r, hairLib);
                RelaxedPose(go);
                var hairParts = go.GetComponent<CharacterParts>()?.Get("Hair");
                Debug.Log($"[SlopCreator] {r.displayName}: hair '{r.hair?.style}' -> {(hairParts == null ? 0 : hairParts.Count)} mesh part(s)");
                spawned.Add((r, go));
            }

            // warm-up so every shader variant is compiled before the real shots
            cam.transform.position = new Vector3(0, 1.0f, 6f);
            cam.transform.LookAt(new Vector3(0, 0.95f, 0));
            Snap(cam, 64, 64, "_warmup.png");

            // full lineup (like concept/01_lineup)
            cam.fieldOfView = 24f;
            float width = Mathf.Max(1, spawned.Count) * spacing + 0.6f;
            float dist = width * 0.5f / Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad * 1.6f);
            cam.transform.position = new Vector3(0, 1.0f, Mathf.Max(6f, dist));
            cam.transform.LookAt(new Vector3(0, 0.92f, 0));
            if (Want("lineup")) Snap(cam, 1680, 940, "unity_lineup.png");

            // face grid 2x2 (like concept/02_faces): first two men + first two women
            var faceOrder = spawned.Where(s => s.recipe.bodyType == "Male").Take(2)
                .Zip(spawned.Where(s => s.recipe.bodyType == "Female").Take(2), (m, f) => new[] { m, f })
                .SelectMany(p => p).ToList();
            int fw = 840, fh = 470;
            var grid = new Texture2D(fw * 2, fh * 2, TextureFormat.RGB24, false);
            for (int i = 0; i < faceOrder.Count && i < 4 && Want("faces"); i++)
            {
                var (recipe, go) = faceOrder[i];
                foreach (var s in spawned) s.go.SetActive(s.go == go);
                var head = go.GetComponent<Animator>().GetBoneTransform(HumanBodyBones.Head);
                var target = head.position + new Vector3(0, 0.075f * go.transform.localScale.y, 0);
                cam.fieldOfView = 17f;
                cam.transform.position = target + new Vector3(0.18f, 0.02f, 0.78f);
                cam.transform.LookAt(target);
                string tmp = $"_face_{i}.png";
                Snap(cam, fw, fh, tmp);
                var cell = new Texture2D(2, 2);
                cell.LoadImage(File.ReadAllBytes(Path.Combine(PreviewDir, tmp)));
                int gx = (i % 2) * fw, gy = (1 - i / 2) * fh;
                grid.SetPixels(gx, gy, fw, fh, cell.GetPixels());
                UnityEngine.Object.DestroyImmediate(cell);
                File.Delete(Path.Combine(PreviewDir, tmp));
                Debug.Log($"[SlopCreator] face {i}: {recipe.displayName}");
            }
            grid.Apply();
            if (Want("faces")) File.WriteAllBytes(Path.Combine(PreviewDir, "unity_faces.png"), grid.EncodeToPNG());

            // tight eye/brow/nose closeup grid (2x2): verifies lid shadow, iris caustic, cornea catchlights, tear line
            int ew = 640, eh = 280;
            var eyeGrid = new Texture2D(ew * 2, eh * 2, TextureFormat.RGB24, false);
            for (int i = 0; i < faceOrder.Count && i < 4 && Want("eyes"); i++)
            {
                var (recipe, go) = faceOrder[i];
                foreach (var s in spawned) s.go.SetActive(s.go == go);
                var anim = go.GetComponent<Animator>();
                var le = anim.GetBoneTransform(HumanBodyBones.LeftEye);
                var re = anim.GetBoneTransform(HumanBodyBones.RightEye);
                var head = anim.GetBoneTransform(HumanBodyBones.Head);
                var eyeMid = (le != null && re != null) ? (le.position + re.position) * 0.5f : head.position + new Vector3(0, 0.08f, 0.07f);
                cam.fieldOfView = 11f;
                cam.transform.position = eyeMid + new Vector3(0.05f, 0.005f, 0.44f);
                cam.transform.LookAt(eyeMid);
                string tmp = $"_eye_{i}.png";
                Snap(cam, ew, eh, tmp);
                var cell = ReadPng(tmp);
                int gx = (i % 2) * ew, gy = (1 - i / 2) * eh;
                eyeGrid.SetPixels(gx, gy, ew, eh, cell.GetPixels());
                UnityEngine.Object.DestroyImmediate(cell);
                File.Delete(Path.Combine(PreviewDir, tmp));
            }
            eyeGrid.Apply();
            if (Want("eyes")) File.WriteAllBytes(Path.Combine(PreviewDir, "unity_eyes_closeup.png"), eyeGrid.EncodeToPNG());
            Debug.Log("[SlopCreator] wrote unity_eyes_closeup.png");

            // multi-lighting HDRI look-dev grid (3 columns = Studio, Overcast Street, Night Street; 2 rows = Male, Female)
            var lookdevChars = new[] { faceOrder.FirstOrDefault(s => s.recipe.bodyType == "Male"), faceOrder.FirstOrDefault(s => s.recipe.bodyType == "Female") }
                .Where(s => s.go != null).ToList();
            var lightingPresets = new[] { "studio", "overcast", "night" };
            if (lookdevChars.Count > 0 && Want("lookdev"))
            {
                int lw = 560, lh = 560;
                var ldSheet = new Texture2D(lw * lightingPresets.Length, lh * lookdevChars.Count, TextureFormat.RGB24, false);
                for (int row = 0; row < lookdevChars.Count; row++)
                {
                    var (recipe, go) = lookdevChars[row];
                    foreach (var s in spawned) s.go.SetActive(s.go == go);
                    var head = go.GetComponent<Animator>().GetBoneTransform(HumanBodyBones.Head);
                    var target = head.position + new Vector3(0, 0.072f * go.transform.localScale.y, 0);
                    cam.fieldOfView = 18f;
                    cam.transform.position = target + new Vector3(0.18f, 0.02f, 0.78f);
                    cam.transform.LookAt(target);
                    for (int col = 0; col < lightingPresets.Length; col++)
                    {
                        ApplyLightingPreset(rig, cam, lightingPresets[col]);
                        string tmp = $"_ld_{row}_{col}.png";
                        Snap(cam, lw, lh, tmp);
                        var cell = ReadPng(tmp);
                        ldSheet.SetPixels(col * lw, (lookdevChars.Count - 1 - row) * lh, lw, lh, cell.GetPixels());
                        UnityEngine.Object.DestroyImmediate(cell);
                        File.Delete(Path.Combine(PreviewDir, tmp));
                    }
                }
                ApplyLightingPreset(rig, cam, "studio");
                ldSheet.Apply();
                File.WriteAllBytes(Path.Combine(PreviewDir, "unity_lookdev.png"), ldSheet.EncodeToPNG());
                Debug.Log("[SlopCreator] wrote unity_lookdev.png (studio / overcast / night)");
            }
            foreach (var s in spawned) s.go.SetActive(true);

            // skin tone ramp: the same male face at 8 tones (checks the tone slider end to end)
            var maleRecipe = presets.FirstOrDefault(p => p.bodyType == "Male");
            if (maleRecipe != null && Want("tones"))
            {
                foreach (var s in spawned) s.go.SetActive(false);
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath("Male"));
                var ramp = new Texture2D(8 * 260, 340, TextureFormat.RGB24, false);
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                go.transform.position = new Vector3(30, 0, 0);
                CharacterRecipeApplier.Apply(go, maleRecipe);
                RelaxedPose(go);
                var look = go.GetComponent<CharacterAppearance>();
                var head = go.GetComponent<Animator>().GetBoneTransform(HumanBodyBones.Head);
                for (int i = 0; i < 8; i++)
                {
                    look.skinTone = i / 7f;
                    look.Apply();
                    var target = head.position + new Vector3(0, 0.06f * go.transform.localScale.y, 0);
                    cam.fieldOfView = 20f;
                    cam.transform.position = target + new Vector3(0.05f, 0.0f, 0.85f);
                    cam.transform.LookAt(target);
                    Snap(cam, 260, 340, "_tone.png");
                    var cell = new Texture2D(2, 2);
                    cell.LoadImage(File.ReadAllBytes(Path.Combine(PreviewDir, "_tone.png")));
                    ramp.SetPixels(i * 260, 0, 260, 340, cell.GetPixels());
                    UnityEngine.Object.DestroyImmediate(cell);
                }
                ramp.Apply();
                File.WriteAllBytes(Path.Combine(PreviewDir, "unity_tone_ramp.png"), ramp.EncodeToPNG());
                File.Delete(Path.Combine(PreviewDir, "_tone.png"));
                UnityEngine.Object.DestroyImmediate(go);
            }

            if (hairLib != null)
            {
                foreach (var s in spawned) s.go.SetActive(false);
                foreach (var body in names)
                    if (Want("hair")) RenderHairSheet(scene, cam, body, hairLib);
                foreach (var body in names)
                    if (Want("anime_hair")) RenderAnimeHairSheet(scene, cam, body, hairLib);
                // facial hair styles (painted stubble, strand cards, volumetric beard shells from Passes 6-8)
                foreach (var body in names)
                {
                    if (!Want("beards")) continue;
                    try
                    {
                        RenderBeardSheet(scene, cam, body, hairLib, presets, Path.Combine(PreviewDir, $"unity_beards_{body.ToLowerInvariant()}.png"));
                    }
                    catch (Exception e)
                    {
                        Debug.LogError($"[SlopCreator] beard sheet {body} failed: {e}");
                    }
                }
            }

            // realism close-ups: parted braid scalp, braid hairline, male skin, eyes, shaving shadow + beard edges
            foreach (var s in spawned) s.go.SetActive(false);
            try
            {
                if (Want("realism")) RenderRealismSheet(scene, cam, hairLib, presets, Path.Combine(PreviewDir, "unity_realism.png"));
            }
            catch (Exception e)
            {
                Debug.LogError($"[SlopCreator] realism sheet failed: {e}");
            }

            foreach (var (sheetName, render) in new (string, Action)[]
            {
                ("decals", () => DecalSheets.Decals(scene, cam, hairLib, Path.Combine(PreviewDir, "unity_decals.png"))),
                ("zones", () => DecalSheets.Zones(scene, cam, hairLib, Path.Combine(PreviewDir, "unity_zones.png"))),
                ("presets", () => DecalSheets.Presets(scene, cam, hairLib, PreviewDir)),
                ("haircolors", () => LookSheets.HairColors(scene, cam, hairLib, Path.Combine(PreviewDir, "unity_hair_colors.png"))),
                ("underwear", () => LookSheets.Underwear(scene, cam, hairLib, Path.Combine(PreviewDir, "unity_underwear.png"))),
                ("bodies", () => BodySheets.Types(scene, cam, hairLib, Path.Combine(PreviewDir, "unity_body_types.png"))),
                ("lips", () => LookSheets.Lips(scene, cam, hairLib, Path.Combine(PreviewDir, "unity_lips.png"))),
                ("clothing", () => DecalSheets.Clothing(scene, cam, hairLib, Path.Combine(PreviewDir, "unity_clothing.png"))),
                ("garment_fit", () => GarmentFitSheets.Turnarounds(scene, cam, hairLib, Path.Combine(PreviewDir, "unity_garment_fit.png"))),
                ("garment_profiles", () => GarmentFitSheets.Profiles(scene, cam, hairLib, Path.Combine(PreviewDir, "unity_garment_profiles.png"))),
                ("garment_motion", () => GarmentFitSheets.Motion(scene, cam, hairLib, Path.Combine(PreviewDir, "unity_garment_motion.png"))),
                ("garment_layering", () => GarmentFitSheets.Layering(scene, cam, hairLib, Path.Combine(PreviewDir, "unity_garment_layering.png"))),
                ("garment_deformation", () => GarmentFitSheets.Deformation(scene, cam, hairLib, Path.Combine(PreviewDir, "unity_garment_deformation.png"))),
                ("garment_shoulders", () => GarmentFitSheets.Shoulders(scene, cam, hairLib, Path.Combine(PreviewDir, "unity_garment_shoulders.png"))),
                ("summer", () => DecalSheets.Summer(scene, cam, hairLib, Path.Combine(PreviewDir, "unity_summer.png"))),
                ("summer_fit", () => DecalSheets.Summer(scene, cam, hairLib, Path.Combine(PreviewDir, "unity_summer_fit.png"), true)),
                ("streetwear", () => DecalSheets.SpringStreetwear(scene, cam, hairLib, Path.Combine(PreviewDir, "unity_streetwear_spring.png"))),
                ("streetwear_macro", () => DecalSheets.SpringStreetwearMacro(scene, cam, hairLib, Path.Combine(PreviewDir, "unity_streetwear_spring_macro.png"))),
                ("clothing_macro", () => DecalSheets.ClothingMacro(scene, cam, hairLib, Path.Combine(PreviewDir, "unity_clothing_macro.png"))),
                ("accessories", () => DecalSheets.Accessories(scene, cam, hairLib, Path.Combine(PreviewDir, "unity_accessories.png"))),
                ("hands", () => DecalSheets.Accessories(scene, cam, hairLib, Path.Combine(PreviewDir, "unity_hands.png"), handsOnly: true)),
                ("hats", () => DecalSheets.Accessories(scene, cam, hairLib, Path.Combine(PreviewDir, "unity_hats.png"), hatsOnly: true)),
                ("extras", () => DecalSheets.Accessories(scene, cam, hairLib, Path.Combine(PreviewDir, "unity_extras.png"), extrasOnly: true)),
                ("sneakers", () => DecalSheets.Sneakers(scene, cam, hairLib, Path.Combine(PreviewDir, "unity_sneakers.png"))),
                ("thumbs", () => StyleThumbnails.Render(cam, names, hairLib)),
            })
            {
                if (!Want(sheetName) || hairLib == null) continue;
                try
                {
                    render();
                }
                catch (Exception e)
                {
                    Debug.LogError($"[SlopCreator] {sheetName} sheet failed: {e}");
                }
            }

            var scenesDir = "Assets/CharacterCreator/Scenes";
            if (!AssetDatabase.IsValidFolder(scenesDir)) AssetDatabase.CreateFolder("Assets/CharacterCreator", "Scenes");
            foreach (var s in spawned) s.go.SetActive(true);
            EditorSceneManager.SaveScene(scene, scenesDir + "/CharacterPreview.unity");
        }

        /// <summary>Realism close-ups (3 x 2, top row first): the parted braid scalp from above, the braid hairline at 3/4,
        /// male cheek skin at close range, male eyes, then the same man with a goatee (shaved cheeks: shaving shadow) and
        /// a full beard (the beard's edge into the skin). Uses the first female preset with a parted style and the first
        /// male preset; the beard cells show the 3D beard models when they are imported, else cards + paint.</summary>
        static void RenderRealismSheet(Scene scene, Camera cam, HairLibrary lib, List<CharacterRecipe> presets, string outPath)
        {
            var female = presets.FirstOrDefault(p => p.bodyType == "Female" && HairStyles.IsParted(p.hair?.style))
                         ?? presets.FirstOrDefault(p => p.bodyType == "Female");
            var male = presets.FirstOrDefault(p => p.bodyType == "Male");
            if (female == null || male == null) return;
            CharacterRecipe With(CharacterRecipe source, string beard)
            {
                var r = CharacterRecipe.FromJson(source.ToJson(false));
                if (beard != null)
                {
                    BeardStyles.ApplyTo(r.beard, beard);
                    r.beard.color = r.hair != null && !string.IsNullOrEmpty(r.hair.color) ? r.hair.color : "#141110";
                }
                return r;
            }
            // (recipe, look-at offset from the head bone, camera offset from the look-at point, field of view)
            var cells = new (CharacterRecipe recipe, Vector3 aim, Vector3 offset, float fov, bool eyes)[]
            {
                (With(female, null), new Vector3(0f, 0.165f, 0.03f), new Vector3(0.05f, 0.30f, 0.33f), 24f, false),
                (With(female, null), new Vector3(0f, 0.10f, 0.01f), new Vector3(0.26f, 0.05f, 0.62f), 20f, false),
                (With(male, null), new Vector3(0f, 0.05f, 0.04f), new Vector3(-0.24f, 0.01f, 0.40f), 20f, false),
                (With(male, null), Vector3.zero, new Vector3(-0.03f, 0.005f, 0.40f), 12f, true),
                (With(male, "goatee"), new Vector3(0f, 0.02f, 0.05f), new Vector3(-0.30f, 0.0f, 0.40f), 19f, false),
                (With(male, "full"), new Vector3(0f, 0.02f, 0.05f), new Vector3(-0.30f, 0.0f, 0.40f), 19f, false),
            };
            int cw = 640, ch = 640, cols = 3, rows = 2;
            var sheet = new Texture2D(cw * cols, ch * rows, TextureFormat.RGB24, false);
            string tmp = Path.Combine(Path.GetDirectoryName(outPath)!, "_realism.png");
            for (int i = 0; i < cells.Length; i++)
            {
                var c = cells[i];
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath(c.recipe.bodyType));
                if (prefab == null) continue;
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                go.transform.position = new Vector3(120, 0, 0);
                CharacterRecipeApplier.Apply(go, c.recipe, lib);
                RelaxedPose(go);
                var anim = go.GetComponent<Animator>();
                var head = anim.GetBoneTransform(HumanBodyBones.Head);
                Vector3 target = head.position + c.aim * go.transform.localScale.y;
                if (c.eyes)
                {
                    var le = anim.GetBoneTransform(HumanBodyBones.LeftEye);
                    var re = anim.GetBoneTransform(HumanBodyBones.RightEye);
                    if (le != null && re != null) target = (le.position + re.position) * 0.5f;
                }
                cam.fieldOfView = c.fov;
                cam.transform.position = target + c.offset;
                cam.transform.LookAt(target);
                Snap(cam, cw, ch, tmp);
                var cell = new Texture2D(2, 2);
                cell.LoadImage(File.ReadAllBytes(tmp));
                sheet.SetPixels((i % cols) * cw, (rows - 1 - i / cols) * ch, cw, ch, cell.GetPixels());
                UnityEngine.Object.DestroyImmediate(cell);
                UnityEngine.Object.DestroyImmediate(go);
            }
            sheet.Apply();
            File.WriteAllBytes(outPath, sheet.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(sheet);
            File.Delete(tmp);
            Debug.Log($"[SlopCreator] wrote {Path.GetFileName(outPath)} ({female.displayName}: {female.hair?.style}; {male.displayName}: skin, eyes, goatee, full beard)");
        }
    }
}
