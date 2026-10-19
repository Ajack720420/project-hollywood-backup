using UnityEditor;
using UnityEngine;

namespace DetroitHouseBuilder.Editor
{
    /// <summary>
    /// Import settings for the Blender kit (Packages/com.detroit.housebuilder/Kit): meshes keep
    /// their metric UVs and Blender normals, get lightmap UVs, and ignore FBX materials (the
    /// material library is assigned by slot name). Texture types follow the file suffixes.
    /// </summary>
    public class KitImportSettings : AssetPostprocessor
    {
        public const string KitRoot = "Packages/com.detroit.housebuilder/Kit/";

        static bool InKit(string path) => path.Replace('\\', '/').StartsWith(KitRoot);

        /// <summary>Bump when the rules below change: Unity then reimports every asset they apply to.</summary>
        public override uint GetVersion() => 2;

        void OnPreprocessModel()
        {
            if (!InKit(assetPath)) return;
            var mi = (ModelImporter)assetImporter;
            mi.globalScale = 1f;
            mi.useFileScale = true;
            mi.bakeAxisConversion = false;
            mi.materialImportMode = ModelImporterMaterialImportMode.None;
            mi.importNormals = ModelImporterNormals.Import;
            mi.importTangents = ModelImporterTangents.CalculateMikk;
            mi.generateSecondaryUV = true;
            mi.secondaryUVHardAngle = 88f;
            mi.secondaryUVPackMargin = 4f;
            mi.isReadable = false;
            mi.meshCompression = ModelImporterMeshCompression.Off;
            mi.importAnimation = false;
            mi.animationType = ModelImporterAnimationType.None;
            mi.importCameras = false;
            mi.importLights = false;
            mi.importBlendShapes = false;
            mi.importVisibility = false;
            mi.addCollider = false;
            mi.optimizeMeshPolygons = true;
            mi.optimizeMeshVertices = true;
            mi.weldVertices = true;
        }

        void OnPreprocessTexture()
        {
            if (!InKit(assetPath)) return;
            var ti = (TextureImporter)assetImporter;
            string file = System.IO.Path.GetFileNameWithoutExtension(assetPath);
            // surfaces seen up close keep their 2048 sources (brick, stone, roofing, cladding)
            bool closeUp = file.StartsWith("brick_") || file.StartsWith("shingle_") || file.StartsWith("siding") || file.StartsWith("shakes")
                        || file.StartsWith("limestone_") || file.StartsWith("stone_");
            ti.maxTextureSize = closeUp ? 2048 : 1024;
            ti.textureCompression = TextureImporterCompression.Compressed;
            ti.mipmapEnabled = true;
            ti.anisoLevel = closeUp ? 8 : 4;       // brick and roofing are seen at grazing angles
            if (file.EndsWith("_Normal"))
            {
                ti.textureType = TextureImporterType.NormalMap;
            }
            else if (file.EndsWith("_Mask") || file.StartsWith("macro_"))
            {
                // masks are data; the macro variation is a x2 detail map that must stay linear (0.5 = neutral)
                ti.textureType = TextureImporterType.Default;
                ti.sRGBTexture = false;
            }
            else
            {
                ti.textureType = TextureImporterType.Default;
                ti.sRGBTexture = true;
                bool card = file.StartsWith("leaves_") || file.StartsWith("grass_card") || file.StartsWith("weeds_card") || file.StartsWith("flowers_card");
                if (card)
                {
                    // alpha-tested cards keep their silhouette coverage down the mip chain
                    ti.alphaIsTransparency = true;
                    ti.mipMapsPreserveCoverage = true;
                    ti.alphaTestReferenceValue = 0.45f;
                }
                else if (file.StartsWith("chain_link"))
                {
                    // alpha-blended wire mesh: plain averaged mips fade it to the right see-through haze
                    ti.alphaIsTransparency = true;
                    ti.mipMapsPreserveCoverage = false;
                }
            }
            if (file.StartsWith("interior_") || file.StartsWith("leaves_") || file.StartsWith("grass_card") || file.StartsWith("weeds_card") || file.StartsWith("flowers_card"))
                ti.wrapMode = TextureWrapMode.Clamp;
            if (file.StartsWith("grime_"))
            {
                // weathering decals: fade to nothing at their ends (v), splash-back repeats along the wall (u)
                ti.wrapModeU = TextureWrapMode.Repeat;
                ti.wrapModeV = TextureWrapMode.Clamp;
                ti.alphaIsTransparency = true;
            }
        }
    }
}
