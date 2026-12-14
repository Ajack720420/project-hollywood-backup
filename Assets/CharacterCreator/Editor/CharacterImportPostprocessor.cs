using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace SlopCreator.Characters.Editor
{
    /// <summary>
    /// Every FBX/texture dropped under Assets/CharacterCreator/Characters/ is configured the same
    /// way automatically, so nobody has to click through import settings (the #1 source of
    /// "it looked fine in CC4 but broke in Unity" problems).
    /// </summary>
    public class CharacterImportPostprocessor : AssetPostprocessor
    {
        public const string Root = "Assets/CharacterCreator/Characters/";
        public const string HdriRoot = "Assets/CharacterCreator/Environment/HDRIs/";

        static bool IsOurs(string path) => path.Replace('\\', '/').StartsWith(Root);
        static bool IsHdri(string path) => path.Replace('\\', '/').StartsWith(HdriRoot);

        void OnPreprocessModel()
        {
            if (!IsOurs(assetPath)) return;
            var mi = (ModelImporter)assetImporter;
            var part = assetPath.Replace('\\', '/');
            if (part.Contains("/Hair/") || part.Contains("/Clothing/"))
            {
                ConfigurePart(mi, part.Contains("/Clothing/"));
                return;
            }

            // scale + axes: 1 unit = 1 meter, no -90 degree root rotation
            mi.globalScale = 1f;
            mi.useFileScale = true;
            mi.bakeAxisConversion = true;

            // geometry
            mi.importBlendShapes = true;
            mi.importNormals = ModelImporterNormals.Import;
            mi.importBlendShapeNormals = ModelImporterNormals.Calculate; // correct lighting on morphed faces/bodies
            // the base normals come from Blender (angle weighted): shapes calculated area + angle weighted don't match them, and with
            // ten sliders mixed the difference piled up into dark pits beside the mouth corners (38 -> 11 degrees off). Men only:
            // AngleWeighted matches Blender's base normals on both Male and Female (prevents AreaAndAngle mouth-corner pits
            // when multiple face sliders are combined; ported to Female alongside the 67 detailed face shapes on 2026-12-02).
            mi.normalCalculationMode = ModelImporterNormalCalculationMode.AngleWeighted;
            mi.importTangents = ModelImporterTangents.CalculateMikk;
            mi.isReadable = true; // creator bakes/merges meshes at runtime
            mi.skinWeights = ModelImporterSkinWeights.Custom;
            mi.maxBonesPerVertex = 4;
            mi.importVisibility = false;
            mi.importCameras = false;
            mi.importLights = false;
            mi.importConstraints = false;

            // FBX materials are only used for their NAMES: CharacterPipeline remaps each name
            // (M_Skin, M_Eyes, ...) to a URP material, so slot order can never mix them up.
            mi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;

            // rig: Humanoid with an explicit bone map (our bone names == Unity HumanBodyBones names)
            mi.importAnimation = false;
            mi.animationType = ModelImporterAnimationType.Human;
            mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            // Two-step avatar setup:
            //  step 1 (new or changed FBX): explicit bone map + empty skeleton + auto-mapping ON, so
            //          Unity builds the rest-pose skeleton from THIS file (a stale skeleton would keep
            //          an old pose/orientation). Auto-mapping also sneaks the Jaw back in.
            //  step 2 (CharacterPipeline.FinalizeAvatar): drop the Jaw (a mapped jaw hangs 10 degrees
            //          open under any clip without jaw curves), turn auto-mapping off, reimport.
            var desc = mi.humanDescription;
            string stamp = "fbx=" + FileHash(assetPath);
            bool fresh = !(mi.userData ?? "").StartsWith(stamp);
            if (fresh)
            {
                desc.human = HumanMap.Build();
                desc.skeleton = System.Array.Empty<SkeletonBone>();
                mi.autoGenerateAvatarMappingIfUnspecified = true;
                mi.userData = stamp + ";avatar=step1";
            }
            else if (desc.skeleton != null && desc.skeleton.Length > 0 &&
                     (desc.human == null || desc.human.Length == 0 || desc.human.Any(h => h.boneName.Contains("Metacarpal"))))
            {
                // Guard against Unity's auto-mapper shifting fingers onto *Metacarpal.
                desc.human = HumanMap.Build();
                mi.autoGenerateAvatarMappingIfUnspecified = false;
            }
            // where Humanoid puts a limb's roll (2026-12-08, work/anim_ready/STATUS.md): two thirds of the arm's / thigh's on the
            // UpperArm / UpperLeg (the third left on the LowerArm / LowerLeg), a third of the forearm's / shin's on the LowerArm /
            // LowerLeg (two thirds on the Hand / Foot). CharacterRig's twist bones take half back at each end (its shares 0.5), so a roll
            // turns the skin in three equal steps: shoulder, along the upper arm, elbow; elbow, along the forearm, wrist. At 0.5 / 0.5
            // with no twist bones driven, half a forearm's roll pinched the wrist and half the elbow; with the whole arm roll on the
            // UpperArm the shoulder took half (upper arm 0.90 of its width at a full roll, 0.95 now). Change CharacterRig's shares with these.
            desc.upperArmTwist = 2f / 3f;
            desc.lowerArmTwist = 1f / 3f;
            desc.upperLegTwist = 2f / 3f;
            desc.lowerLegTwist = 1f / 3f;
            desc.armStretch = 0.05f;
            desc.legStretch = 0.05f;
            desc.feetSpacing = 0f;
            desc.hasTranslationDoF = false;
            mi.humanDescription = desc;
        }

        /// <summary>Parts (hair, clothing): plain skinned meshes. They borrow the character's
        /// skeleton through CharacterParts, so no avatar of their own.</summary>
        static void ConfigurePart(ModelImporter mi, bool isClothing)
        {
            mi.globalScale = 1f;
            mi.useFileScale = true;
            mi.bakeAxisConversion = true;
            mi.importBlendShapes = true;
            mi.importNormals = ModelImporterNormals.Import; // custom normals from make_hair.py / smooth normals from make_clothing.py
            // Hair follow shapes keep custom strand normals (None); clothing morphs (BodyHeavy, etc.) recalculate smooth fold normals!
            // jewelry (rigid pieces, faceted stones) keeps its normals: its shapes only move pieces, and recalculating them smooths the facets
            mi.importBlendShapeNormals = isClothing && !IsJewelry(mi.assetPath) ? ModelImporterNormals.Calculate : ModelImporterNormals.None;
            if (isClothing)
                mi.normalCalculationMode = IsGreedyTee(mi.assetPath) ? ModelImporterNormalCalculationMode.AngleWeighted
                    : ModelImporterNormalCalculationMode.AreaAndAngleWeighted;
            mi.importTangents = ModelImporterTangents.CalculateMikk; // tangent = around the strand / along fabric weft
            mi.isReadable = true;
            mi.skinWeights = ModelImporterSkinWeights.Custom;
            mi.maxBonesPerVertex = 4;
            mi.importVisibility = false;
            mi.importCameras = false;
            mi.importLights = false;
            mi.importConstraints = false;
            mi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            mi.importAnimation = false;
            mi.animationType = ModelImporterAnimationType.Generic;
            mi.avatarSetup = ModelImporterAvatarSetup.NoAvatar;
        }

        /// <summary>Beards are blended from the inside out, fur is drawn from the outside in, see <see cref="ShellOrder"/>.</summary>
        void OnPostprocessModel(GameObject root)
        {
            if (!IsOurs(assetPath)) return;
            ShellOrder.Sort(root);
            if (assetPath.Replace('\\', '/').Contains("/Hair/")) StoreBindPositions(root);
            if (HairPushLimit.Wanted(assetPath))
                foreach (var smr in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    var report = HairPushLimit.Apply(smr.sharedMesh, smr.bones);
                    if (report != null) Debug.Log($"[HairPushLimit] {assetPath}: {report}");
                }
            // how the cloth hangs, simulated (ClothDrape): before anything below that reads the garment's shape
            if (assetPath.Replace('\\', '/').Contains("/Clothing/"))
            {
                context.DependsOnSourceAsset(ClothDrape.FileOf(assetPath));
                foreach (var smr in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    var report = ClothDrape.Apply(smr, assetPath);
                    if (report == null) continue;
                    if (report.StartsWith("ERROR")) Debug.LogError($"[ClothDrape] {assetPath}: {report}");
                    else Debug.Log($"[ClothDrape] {assetPath}: {report}");
                }
            }
            if (IsSleevedDraftedTop(assetPath))
            {
                // the sleeve's first strip folds under the yoke at the top of the armhole: normals from the outer cloth there, and
                // blend-shape normal deltas of our own instead of Unity's Calculate (ClothFoldNormals; by the armholes only)
                foreach (var smr in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    var report = ClothFoldNormals.Apply(smr.sharedMesh, smr.bones);
                    if (report != null) Debug.Log($"[ClothFoldNormals] {assetPath}: {report}");
                }
            }
            if (IsGreedyTee(assetPath)) SoftenMovingSleeveOcclusion(root);
            if (IsSkinCutJacket(assetPath))
            {
                // a dropped arm shears the side panel under it: normal-only shapes light it like the posed surface (ClothArmShade)
                foreach (var smr in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    var report = ClothArmShade.Apply(smr.sharedMesh, smr.bones);
                    if (report != null) Debug.Log($"[ClothArmShade] {assetPath}: {report}");
                }
            }
        }

        /// <summary>The jackets still cut from the body's skin (make_clothing.build_top); every other jacket is drafted.</summary>
        internal static bool IsSkinCutJacket(string path) =>
            Path.GetFileNameWithoutExtension(path ?? "").StartsWith("puffer_", System.StringComparison.Ordinal);

        /// <summary>uv channel this many holds each hair vertex's bind-pose position: the Hair shader cuts what lies under a hat by it
        /// (HatHairClip), whatever pose the head is in.</summary>
        public const int BindPositionChannel = 4;

        static void StoreBindPositions(GameObject root)
        {
            foreach (var smr in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                if (smr.sharedMesh != null) smr.sharedMesh.SetUVs(BindPositionChannel, smr.sharedMesh.vertices);
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
                if (mf.sharedMesh != null) mf.sharedMesh.SetUVs(BindPositionChannel, mf.sharedMesh.vertices);
        }

        /// <summary>Jewelry from make_clothing.py (chains, earrings, watches, bracelets, rings): rigid pieces, their faceted normals kept
        /// under the body shapes (recalculated, the stones' and links' hard facets came out smoothed on a heavy body).</summary>
        public static bool IsJewelry(string path)
        {
            var file = Path.GetFileNameWithoutExtension(path ?? "");
            return file.StartsWith("chain_") || file.StartsWith("earrings_") || file.StartsWith("watch_") || file.StartsWith("jewelry_") ||
                   file.StartsWith("bracelet_") || file.StartsWith("ring_") || file.StartsWith("rings_") || file.StartsWith("piercing_");
        }

        /// <summary>Batch: import every jewelry model again (after <see cref="IsJewelry"/> changed: the importer's blend-shape normal mode
        /// is set at import), then remake their levels of detail with <c>ClothLods.Batch -lodForce 1 -lodOnly ring_,bracelet_</c>.
        /// <code>Unity.exe -batchmode -projectPath UnityProject -executeMethod SlopCreator.Characters.Editor.CharacterImportPostprocessor.ReimportJewelryBatch</code></summary>
        public static void ReimportJewelryBatch()
        {
            int code = 0, count = 0;
            try
            {
                foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { Root.TrimEnd('/') }))
                {
                    var path = AssetDatabase.GUIDToAssetPath(guid);
                    if (!path.EndsWith(".fbx", System.StringComparison.OrdinalIgnoreCase) || !path.Contains("/Clothing/") || !IsJewelry(path)) continue;
                    AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                    Debug.Log("[Jewelry] re-imported " + path);
                    if (++count % 8 == 0) EditorUtility.UnloadUnusedAssetsImmediate();
                }
                AssetDatabase.SaveAssets();
                Debug.Log($"[Jewelry] done: {count} files");
                if (count == 0) code = 2;
            }
            catch (System.Exception e)
            {
                Debug.LogException(e);
                code = 1;
            }
            EditorApplication.Exit(code);
        }

        internal static bool IsGreedyTee(string path)
        {
            const string item = "tee_greedy_block_party";
            var name = Path.GetFileNameWithoutExtension(path);
            return name == item || name.StartsWith(item + "__", System.StringComparison.Ordinal);
        }

        /// <summary>The drafted tops with sleeves (garment_fit.GARMENTS; every fit, both bodies): their sleeve's first strip folds under
        /// the yoke at the top of the armhole (<see cref="ClothFoldNormals"/>). Keep in step with garment_fit.GARMENTS; the sleeveless
        /// ones (jersey_detroit_vs_nobody, tank_grouchy_riviera, tank_crop_ribbed) have no sleeve strip.</summary>
        static readonly string[] SleevedDraftedTops =
        {
            "tee_greedy_block_party", "tee_heavyweight_crew", "tee_chimp_head", "tee_subprime_bogo", "tee_sike_dri", "tee_al_sham_crop",
            "jersey_adios_soccer", "shirt_rickies_service", "shirt_louie_resort", "work_jacket_duck_canvas", "work_jacket_denim",
            "hoodie_subprime_box", "hoodie_heavyweight_oversized", "hoodie_sherpa_cream", "hoodie_chimp_camo_zip", "jacket_adios_track",
            "jacket_sike_windbreaker", "shirt_pinstripe_dress",
            // tools/build_graphic_tees.py: drafted oversized tees like the heavyweight crew (garment_fit.GARMENTS, one fit each)
            "tee_mack_ave_motor_club", "tee_belle_isle_yachtish", "tee_coney_endurance", "tee_313_night_shift",
        };

        internal static bool IsSleevedDraftedTop(string path)
        {
            var name = Path.GetFileNameWithoutExtension(path ?? "");
            int cut = name.IndexOf("__", System.StringComparison.Ordinal);
            return SleevedDraftedTops.Contains(cut < 0 ? name : name.Substring(0, cut));
        }

        static void SoftenMovingSleeveOcclusion(GameObject root)
        {
            foreach (var renderer in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var mesh = renderer.sharedMesh;
                if (mesh == null) continue;
                var names = Enumerable.Range(0, mesh.blendShapeCount)
                    .Select(i => CharacterBlendshapes.CleanName(mesh.GetBlendShapeName(i))).ToArray();
                if (!names.Contains(GarmentPose.LayerBend)) continue;
                var colors = mesh.colors32;
                if (colors.Length != mesh.vertexCount) continue;
                var deltas = new Vector3[colors.Length];
                var normals = new Vector3[colors.Length];
                var tangents = new Vector3[colors.Length];
                var movement = new float[colors.Length];
                foreach (string name in new[] { "ClothPoseArmLRaised", "ClothPoseArmRRaised" })
                {
                    int index = System.Array.IndexOf(names, name);
                    if (index < 0) continue;
                    mesh.GetBlendShapeFrameVertices(index, mesh.GetBlendShapeFrameCount(index) - 1, deltas, normals, tangents);
                    for (int i = 0; i < colors.Length; i++)
                        movement[i] = Mathf.Max(movement[i], deltas[i].sqrMagnitude);
                }
                // A rest-pose underarm crease opens up during elevation.
                // Retain permanent seam relief and let the posed mesh light the free sleeve.
                for (int i = 0; i < colors.Length; i++)
                {
                    float weight = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.007f*.007f, .033f*.033f, movement[i]));
                    colors[i].r = (byte)Mathf.RoundToInt(Mathf.Lerp(colors[i].r, Mathf.Max(colors[i].r, 240), weight));
                    colors[i].g = (byte)Mathf.RoundToInt(Mathf.Lerp(colors[i].g, 128, .78f*weight));
                }
                mesh.colors32 = colors;
            }
        }

        static string FileHash(string path)
        {
            using var md5 = System.Security.Cryptography.MD5.Create();
            using var stream = File.OpenRead(path);
            return System.BitConverter.ToString(md5.ComputeHash(stream)).Replace("-", "").Substring(0, 16);
        }

        void OnPostprocessTexture(Texture2D texture)
        {
            if (!IsOurs(assetPath)) return;
            var file = Path.GetFileNameWithoutExtension(assetPath).ToLowerInvariant();
            if (!SkinMapBackground.Neutral(file, out var value, out bool redOnly)) return;
            var px = texture.GetPixels32();
            if (SkinMapBackground.Fill(px, texture.width, texture.height, value, redOnly) == 0) return;
            texture.SetPixels32(px);
            texture.Apply(true); // rebuild the mips from the filled top level
        }

        void OnPreprocessTexture()
        {
            if (IsHdri(assetPath))
            {
                var hti = (TextureImporter)assetImporter;
                hti.textureType = TextureImporterType.Default;
                hti.textureShape = TextureImporterShape.TextureCube;
                hti.generateCubemap = TextureImporterGenerateCubemap.AutoCubemap;
                // blur the mips the way rough surfaces reflect (plain mips keep the softboxes' hard edges: a lamp-shaped ghost on skin)
                var hs = new TextureImporterSettings();
                hti.ReadTextureSettings(hs);
                hs.cubemapConvolution = TextureImporterCubemapConvolution.Specular;
                hti.SetTextureSettings(hs);
                hti.sRGBTexture = false;
                hti.mipmapEnabled = true;
                hti.filterMode = FilterMode.Trilinear;
                hti.maxTextureSize = 1024;
                hti.textureCompression = TextureImporterCompression.CompressedHQ;
                return;
            }
            if (!IsOurs(assetPath)) return;
            var ti = (TextureImporter)assetImporter;
            var file = Path.GetFileNameWithoutExtension(assetPath).ToLowerInvariant();
            if (file == "skin_zones")
            {
                // clothing zone numbers (BodyZoneMask): never filtered, compressed or color-converted
                ti.textureType = TextureImporterType.Default;
                ti.sRGBTexture = false;
                ti.mipmapEnabled = false;
                ti.filterMode = FilterMode.Point;
                ti.textureCompression = TextureImporterCompression.Uncompressed;
                ti.maxTextureSize = 1024;
                return;
            }
            if (file == "skin_masku" || file == "skin_masks" || file == "skin_hairdesigns")
            {
                // distances / head-space coordinates / SDF fade designs: block compression would ripple crisp edges
                ti.textureType = TextureImporterType.Default;
                ti.sRGBTexture = false;
                ti.alphaIsTransparency = false;
                ti.mipmapEnabled = true;
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.textureCompression = TextureImporterCompression.Uncompressed;
                ti.maxTextureSize = file == "skin_hairdesigns" ? 512 : 1024;
                return;
            }
            bool isClothTex = assetPath.Replace('\\', '/').Contains("/ClothTextures/");
            bool is4kFaceMap = file == "skin_detail" || file == "skin_normal" ||
                               file == "skin_maska" || file == "skin_maskb" ||
                               file == "skin_maskc" || file == "skin_maskd";
            ti.maxTextureSize = is4kFaceMap ? 4096 : (isClothTex ? 1024 : 2048);
            ti.mipmapEnabled = true;
            if (isClothTex)
            {
                ti.wrapMode = TextureWrapMode.Repeat;
                ti.filterMode = FilterMode.Trilinear;
                ti.anisoLevel = 8;
            }
            ti.textureCompression = TextureImporterCompression.CompressedHQ;
            if (file.Contains("normal") || file.EndsWith("_n"))
            {
                ti.textureType = TextureImporterType.NormalMap;
            }
            else if (file.StartsWith("haircore") || file.StartsWith("hairwave"))
            {
                // opaque strand/wave cores: gray albedo tinted in the shader; alpha = fiber direction (data)
                ti.textureType = TextureImporterType.Default;
                ti.sRGBTexture = false;
                ti.alphaIsTransparency = false;
                ti.mipMapsPreserveCoverage = false;
            }
            else if (file.StartsWith("haircard") || file.StartsWith("hairshell") || file.StartsWith("haircap") || file.StartsWith("fur_tuft"))
            {
                // alpha-tested strand/fur textures tinted in the shader: linear data; keep alpha coverage in mips
                ti.textureType = TextureImporterType.Default;
                ti.sRGBTexture = false;
                ti.alphaIsTransparency = true;
                ti.mipMapsPreserveCoverage = true;
                if (file.StartsWith("fur_tuft")) ti.wrapMode = TextureWrapMode.Clamp;
                bool fineCard = file.Contains("lash") || file.Contains("brow") || file.Contains("beard") || file.Contains("edges") || file.StartsWith("fur_tuft");
                ti.alphaTestReferenceValue = fineCard ? 0.28f : file.Contains("shell") ? 0.3f : file.Contains("cap") ? 0.25f : 0.42f;
            }
            else if (file.Contains("roughness") || file.Contains("opacity") || file.Contains("metallic") ||
                     file.Contains("mask") || file.Contains("smoothness") || file.Contains("detail") || file.Contains("noise"))
            {
                ti.textureType = TextureImporterType.Default;
                ti.sRGBTexture = false;
            }
            else if (file.Contains("brows"))
            {
                // GoE brow texture is a grayscale strand mask (white = hair) with no alpha channel
                ti.textureType = TextureImporterType.Default;
                ti.sRGBTexture = true;
                ti.alphaSource = TextureImporterAlphaSource.FromGrayScale;
                ti.alphaIsTransparency = true;
            }
            else
            {
                ti.textureType = TextureImporterType.Default;
                ti.sRGBTexture = true;
            }
        }
    }

    /// <summary>The order triangles are drawn in, put right after Unity's import shuffled them for the vertex cache.
    /// <list type="bullet">
    /// <item>Volumetric beards (material M_HairBeardShell) are alpha blended, so their shells must be drawn from the skin outward. make_hair.py
    /// stores them in that order; the shell index is in vertex color G (0 = skin .. 1 = tips).</item>
    /// <item>Fur shells (M_HairShell: afros, high-top, 3D short cuts) are alpha tested, so any order looks the same, but drawn from the
    /// outside in the inner layers fail the depth test and cost nothing. Sorted by distance from the middle of the hair.</item>
    /// </list></summary>
    public static class ShellOrder
    {
        public const string FurMaterialName = "M_HairShell";

        static IEnumerable<(Mesh mesh, int submesh)> Shells(GameObject root, string material) =>
            root.GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(r => r.sharedMesh != null).SelectMany(r =>
                Enumerable.Range(0, Mathf.Min(r.sharedMesh.subMeshCount, r.sharedMaterials.Length))
                    .Where(i => r.sharedMaterials[i] != null && r.sharedMaterials[i].name.StartsWith(material))
                    .Select(i => (r.sharedMesh, i)));

        public static void Sort(GameObject root)
        {
            foreach (var (mesh, sub) in Shells(root, BeardCards.ShellMaterialName))
            {
                var level = mesh.colors32;
                if (level.Length == 0) continue;
                var tris = mesh.GetTriangles(sub);
                Reorder(mesh, sub, tris, Enumerable.Range(0, tris.Length / 3).OrderBy(t => level[tris[t * 3]].g)); // (stable)
            }
            foreach (var (mesh, sub) in Shells(root, FurMaterialName))
            {
                var tris = mesh.GetTriangles(sub);
                var far = Distances(mesh, tris);
                Reorder(mesh, sub, tris, Enumerable.Range(0, far.Length).OrderByDescending(t => far[t]));
            }
        }

        public static bool IsSorted(GameObject root)
        {
            foreach (var (mesh, sub) in Shells(root, BeardCards.ShellMaterialName))
            {
                var level = mesh.colors32;
                var tris = mesh.GetTriangles(sub);
                for (int i = 3; i < tris.Length && level.Length > 0; i += 3)
                    if (level[tris[i]].g < level[tris[i - 3]].g) return false;
            }
            foreach (var (mesh, sub) in Shells(root, FurMaterialName))
            {
                var far = Distances(mesh, mesh.GetTriangles(sub));
                for (int i = 1; i < far.Length; i++)
                    if (far[i] > far[i - 1]) return false;
            }
            return true;
        }

        static void Reorder(Mesh mesh, int submesh, int[] tris, IEnumerable<int> order) =>
            mesh.SetTriangles(order.SelectMany(t => new[] { tris[t * 3], tris[t * 3 + 1], tris[t * 3 + 2] }).ToArray(), submesh, false);

        /// <summary>Distance of every triangle from the middle of the hair, in millionths of its size (whole numbers: repeatable).</summary>
        static long[] Distances(Mesh mesh, int[] tris)
        {
            if (tris.Length == 0) return new long[0];
            var v = mesh.vertices;
            var box = new Bounds(v[tris[0]], Vector3.zero);
            foreach (int i in tris) box.Encapsulate(v[i]);
            float unit = 1e6f / Mathf.Max(box.size.magnitude, 1e-6f);
            var far = new long[tris.Length / 3];
            for (int t = 0; t < far.Length; t++)
                far[t] = (long)((((v[tris[t * 3]] + v[tris[t * 3 + 1]] + v[tris[t * 3 + 2]]) / 3f - box.center) * unit).magnitude);
            return far;
        }
    }

    /// <summary>Skin maps baked on a black background (Blender Pass 9) keep only a narrow margin around the UV islands: in the
    /// smaller mips the black bleeds in and distant characters get dark lines along every UV seam. The background is filled
    /// with each map's neutral value before the mips are built.</summary>
    static class SkinMapBackground
    {
        const int Black = 2;

        /// <summary>Neutral value for a map (file name without extension, lower case), or false when black is already neutral.</summary>
        public static bool Neutral(string file, out Color32 value, out bool redOnly)
        {
            value = new Color32(128, 128, 128, 255); // Skin_Detail: multiplier x0.5
            redOnly = false;
            if (file == "skin_detail") return true;
            if (file != "skin_maskd") return false;
            value = new Color32(255, 0, 0, 255);     // Skin_MaskD: R = ambient occlusion (1 = open), other zones 0
            redOnly = true;
            return true;
        }

        /// <summary>Fills the black background: black pixels connected to the image border or to a large black area. Dark
        /// spots inside the islands (nostrils, mouth) stay. Returns how many pixels were filled.</summary>
        public static int Fill(Color32[] px, int w, int h, Color32 value, bool redOnly)
        {
            bool IsBlack(int i) => px[i].r <= Black && px[i].g <= Black && px[i].b <= Black;
            var mark = new bool[px.Length];
            var queue = new int[px.Length];
            int head = 0, tail = 0;
            void Seed(int i)
            {
                if (mark[i] || !IsBlack(i)) return;
                mark[i] = true;
                queue[tail++] = i;
            }
            for (int x = 0; x < w; x++)
            {
                Seed(x);
                Seed((h - 1) * w + x);
            }
            for (int y = 0; y < h; y++)
            {
                Seed(y * w);
                Seed(y * w + w - 1);
            }
            // background pockets that never reach the border: the middle of any 48 px black cross
            const int arm = 24;
            for (int y = arm; y < h - arm; y += 16)
                for (int x = arm; x < w - arm; x += 16)
                {
                    bool all = true;
                    for (int k = -arm; k <= arm && all; k += 4)
                        all = IsBlack(y * w + x + k) && IsBlack((y + k) * w + x);
                    if (all) Seed(y * w + x);
                }
            while (head < tail)
            {
                int i = queue[head++], x = i % w, y = i / w;
                if (x > 0) Seed(i - 1);
                if (x < w - 1) Seed(i + 1);
                if (y > 0) Seed(i - w);
                if (y < h - 1) Seed(i + w);
            }
            for (int k = 0; k < tail; k++)
            {
                var c = px[queue[k]];
                c.r = value.r;
                if (!redOnly)
                {
                    c.g = value.g;
                    c.b = value.b;
                }
                px[queue[k]] = c;
            }
            return tail;
        }
    }

    public static class HumanMap
    {
        /// <summary>Map every Unity humanoid bone to the bone of the same name in our skeleton.</summary>
        public static HumanBone[] Build()
        {
            var list = new List<HumanBone>();
            for (int i = 0; i < HumanTrait.BoneCount; i++)
            {
                var bone = (HumanBodyBones)i;
                if (bone == HumanBodyBones.LastBone) continue;
                // Jaw stays unmapped: Humanoid clips without jaw curves would force the mouth
                // half-open. The mouth is driven by the jawOpen blendshape instead.
                if (bone == HumanBodyBones.Jaw) continue;
                var hb = new HumanBone { humanName = HumanTrait.BoneName[i], boneName = bone.ToString() };
                hb.limit.useDefaultValues = true;
                list.Add(hb);
            }
            return list.ToArray();
        }
    }
}
